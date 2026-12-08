using System.Security.Cryptography;
using System.Text;
using EducationExam.Application.Abstractions;
using EducationExam.Application.Abstractions.Security;
using Microsoft.Extensions.Caching.Memory;

namespace EducationExam.Infrastructure.Security;

/// <summary>
/// Checks user active state + security stamp on each request, cached for 2 minutes.
/// Changes made by this instance (deactivate, password change) call <see cref="Invalidate"/> for immediate effect.
/// </summary>
public sealed class UserSessionValidator(IUserRepository users, IMemoryCache cache) : IUserSessionValidator
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(2);

    public async Task<bool> IsValidAsync(int userId, Guid securityStamp, CancellationToken ct)
    {
        var info = await cache.GetOrCreateAsync(CacheKey(userId), async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheDuration;
            entry.Size = 1;
            return await users.GetSessionInfoAsync(userId, ct);
        });

        return info is { IsActive: true } && info.Value.SecurityStamp == securityStamp;
    }

    public void Invalidate(int userId) => cache.Remove(CacheKey(userId));

    private static string CacheKey(int userId) => $"session:{userId}";
}

public enum ApiKeyCheck { Invalid, Valid, ValidTrustedProxy }

public interface IApiKeyValidator
{
    Task<ApiKeyCheck> ValidateAsync(string? rawKey, CancellationToken ct);
}

/// <summary>Validates X-Api-Key against hashed keys in dbo.ApiClients (cached 5 minutes).</summary>
public sealed class ApiKeyValidator(IApiClientRepository clients, IMemoryCache cache) : IApiKeyValidator
{
    private const string CacheKey = "api-client-keys";

    public async Task<ApiKeyCheck> ValidateAsync(string? rawKey, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(rawKey) || rawKey.Length > 200)
            return ApiKeyCheck.Invalid;

        var keys = await cache.GetOrCreateAsync(CacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5);
            entry.Size = 1;
            var list = await clients.GetActiveKeysAsync(ct);
            return list.ToDictionary(k => Convert.ToHexString(k.KeyHash), k => k.IsTrustedProxy, StringComparer.Ordinal);
        });

        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawKey)));
        return !keys!.TryGetValue(hash, out var trusted) ? ApiKeyCheck.Invalid
            : trusted ? ApiKeyCheck.ValidTrustedProxy : ApiKeyCheck.Valid;
    }
}
