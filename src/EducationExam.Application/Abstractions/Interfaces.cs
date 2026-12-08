using EducationExam.Domain.Entities;
using EducationExam.Domain.Enums;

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

    /// <summary>
    /// Atomically counts a login attempt before the password is checked. Returns the new attempt count,
    /// or null when the account is currently locked out.
    /// </summary>
    Task<short?> RegisterLoginAttemptAsync(int id, DateTime now, CancellationToken ct);

    /// <summary>Locks the account until <paramref name="lockoutEnd"/> and resets the attempt counter.</summary>
    Task LockOutAsync(int id, DateTime lockoutEnd, CancellationToken ct);
    Task RecordSuccessfulLoginAsync(int id, DateTime now, CancellationToken ct);

    /// <summary>Updates password and rotates the security stamp (invalidates existing access tokens).</summary>
    Task UpdatePasswordAsync(int id, string passwordHash, DateTime now, CancellationToken ct);

    Task<(IReadOnlyList<User> Items, int Total)> SearchAsync(
        string? search, UserRole? role, bool? isActive, int page, int pageSize, CancellationToken ct);

    /// <summary>Returns the new id, or null when the user name already exists.</summary>
    Task<int?> CreateAsync(User user, CancellationToken ct);

    Task UpdateAsync(int id, string fullName, UserRole role, bool isActive, bool rotateSecurityStamp, DateTime now, CancellationToken ct);
    Task ResetPasswordAsync(int id, string passwordHash, bool mustChangePassword, DateTime now, CancellationToken ct);
    Task UnlockAsync(int id, DateTime now, CancellationToken ct);
    Task UpdateAvatarPathAsync(int id, string? avatarPath, DateTime now, CancellationToken ct);
    Task UpdateThemeAsync(int id, ThemePreference theme, DateTime now, CancellationToken ct);
    Task<int> CountActiveAdminsAsync(int excludeUserId, CancellationToken ct);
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
    Task<IReadOnlyCollection<ApiClientKey>> GetActiveKeysAsync(CancellationToken ct);
}

public sealed record ApiClientKey(byte[] KeyHash, bool IsTrustedProxy);
