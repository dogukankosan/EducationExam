using EducationExam.Domain.Entities;

namespace EducationExam.Application.Abstractions.Security;

public sealed record AccessToken(string Token, DateTimeOffset ExpiresAt);

public sealed record GeneratedRefreshToken(string RawToken, byte[] Hash);

public interface ITokenService
{
    AccessToken CreateAccessToken(User user);
    GeneratedRefreshToken GenerateRefreshToken();
    byte[] HashToken(string rawToken);
}

/// <summary>AES-GCM encryption for critical data stored in the database (e.g. AI API keys).</summary>
public interface IEncryptionService
{
    string Encrypt(string plainText);
    string Decrypt(string cipherText);
}

/// <summary>Validates that a token's user is still active and its security stamp is current (cached).</summary>
public interface IUserSessionValidator
{
    Task<bool> IsValidAsync(int userId, Guid securityStamp, CancellationToken ct);
    void Invalidate(int userId);
}
