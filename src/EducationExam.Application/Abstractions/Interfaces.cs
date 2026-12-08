using EducationExam.Domain.Entities;

namespace EducationExam.Application.Abstractions;

/// <summary>Authenticated caller. Identity always comes from the validated token, never from request data.</summary>
public interface ICurrentUser
{
    int? UserId { get; }
    bool IsAdmin { get; }
    string? IpAddress { get; }
}

public interface IUserRepository
{
    Task<User?> GetByIdAsync(int id, CancellationToken ct);
    Task<User?> GetByUserNameAsync(string userName, CancellationToken ct);

    /// <summary>Returns IsActive and SecurityStamp only (used on every authenticated request, cached).</summary>
    Task<(bool IsActive, Guid SecurityStamp)?> GetSessionInfoAsync(int id, CancellationToken ct);

    Task RecordFailedLoginAsync(int id, short failedCount, DateTime? lockoutEnd, DateTime now, CancellationToken ct);
    Task RecordSuccessfulLoginAsync(int id, DateTime now, CancellationToken ct);

    /// <summary>Updates password and rotates the security stamp (invalidates existing access tokens).</summary>
    Task UpdatePasswordAsync(int id, string passwordHash, DateTime now, CancellationToken ct);
}

public interface IRefreshTokenRepository
{
    Task<RefreshToken?> GetByHashAsync(byte[] tokenHash, CancellationToken ct);
    Task<long> AddAsync(RefreshToken token, CancellationToken ct);

    /// <summary>Atomically revokes <paramref name="oldTokenId"/> (only if still active) and stores the new token.
    /// Returns false when the old token was already revoked (concurrent use / replay).</summary>
    Task<bool> RotateAsync(long oldTokenId, RefreshToken newToken, DateTime now, CancellationToken ct);

    Task RevokeAsync(long tokenId, DateTime now, CancellationToken ct);
    Task RevokeAllForUserAsync(int userId, DateTime now, CancellationToken ct);
}

public interface IApiClientRepository
{
    Task<IReadOnlyCollection<byte[]>> GetActiveKeyHashesAsync(CancellationToken ct);
}
