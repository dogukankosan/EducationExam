using EducationExam.Application.Abstractions;
using EducationExam.Application.Abstractions.Security;
using EducationExam.Application.Abstractions.Time;
using EducationExam.Application.Common;
using EducationExam.Domain.Entities;
using FluentValidation;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EducationExam.Application.Features.Auth;

public interface IAuthService
{
    Task<Result<AuthResult>> LoginAsync(LoginRequest request, CancellationToken ct);
    Task<Result<AuthResult>> RefreshAsync(string? refreshToken, CancellationToken ct);
    Task LogoutAsync(string? refreshToken, CancellationToken ct);
    Task<Result<CurrentUserDto>> GetCurrentUserAsync(CancellationToken ct);
    Task<Result> ChangePasswordAsync(ChangePasswordRequest request, CancellationToken ct);
}

public sealed class AuthService(
    IUserRepository users,
    IRefreshTokenRepository refreshTokens,
    IPasswordHasher passwordHasher,
    ITokenService tokenService,
    IUserSessionValidator sessionValidator,
    ICurrentUser currentUser,
    IClock clock,
    IValidator<LoginRequest> loginValidator,
    IValidator<ChangePasswordRequest> changePasswordValidator,
    IOptions<AuthOptions> options,
    ILogger<AuthService> logger) : IAuthService
{
    private const string InvalidCredentials = "Kullanıcı adı veya şifre hatalı.";
    private const string InvalidSession = "Oturumunuzun süresi doldu. Lütfen tekrar giriş yapın.";

    // Used when the user does not exist so response time does not reveal valid user names.
    private static string? _dummyHash;

    private readonly AuthOptions _options = options.Value;

    private Error LockedOut(int userId, DateTime lockoutEnd, DateTime now)
    {
        var minutes = Math.Max(1, (int)Math.Ceiling((lockoutEnd - now).TotalMinutes));
        logger.LogWarning("Login blocked: user {UserId} is locked out until {LockoutEnd}", userId, lockoutEnd);
        return Error.Locked($"Çok fazla hatalı deneme yapıldı. {minutes} dakika sonra tekrar deneyin.");
    }

    public async Task<Result<AuthResult>> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        if (await loginValidator.ValidateToErrorAsync(request, ct) is { } validationError)
            return validationError;

        var userName = request.UserName.Trim().ToLowerInvariant();
        var user = await users.GetByUserNameAsync(userName, ct);
        var now = clock.Now;

        if (user is null)
        {
            _dummyHash ??= passwordHasher.Hash(Guid.NewGuid().ToString());
            passwordHasher.Verify(request.Password, _dummyHash);
            logger.LogWarning("Login failed: unknown user {UserName}", userName);
            return Error.Unauthorized(InvalidCredentials);
        }

        if (user.LockoutEnd is { } lockoutEnd && lockoutEnd > now)
            return LockedOut(user.Id, lockoutEnd, now);

        // Reserve the attempt before the (slow) password check, so parallel guesses cannot exceed the limit.
        var attempt = await users.RegisterLoginAttemptAsync(user.Id, now, ct);
        if (attempt is null)
            return LockedOut(user.Id, now.AddMinutes(_options.LockoutMinutes), now);

        var newLockout = now.AddMinutes(_options.LockoutMinutes);
        if (attempt > _options.MaxFailedLogins)
        {
            // Over the limit while earlier attempts are still being checked: lock without checking the password.
            await users.LockOutAsync(user.Id, newLockout, ct);
            return LockedOut(user.Id, newLockout, now);
        }

        if (!passwordHasher.Verify(request.Password, user.PasswordHash))
        {
            if (attempt < _options.MaxFailedLogins)
            {
                logger.LogWarning("Login failed: wrong password for user {UserId} (attempt {Attempt})", user.Id, attempt);
                return Error.Unauthorized(InvalidCredentials);
            }

            await users.LockOutAsync(user.Id, newLockout, ct);
            return LockedOut(user.Id, newLockout, now);
        }

        // Checked only after a correct password so account state is not revealed to guessers.
        if (!user.IsActive)
        {
            logger.LogWarning("Login blocked: user {UserId} is inactive", user.Id);
            return Error.Forbidden("Hesabınız pasif durumdadır. Yöneticinizle iletişime geçin.");
        }

        await users.RecordSuccessfulLoginAsync(user.Id, now, ct);

        var refresh = tokenService.GenerateRefreshToken();
        var refreshEntity = NewRefreshToken(user.Id, refresh.Hash, now);
        await refreshTokens.AddAsync(refreshEntity, ct);

        logger.LogInformation("User {UserId} logged in", user.Id);
        return BuildAuthResult(user, refresh.RawToken, refreshEntity.ExpiresAt);
    }

    public async Task<Result<AuthResult>> RefreshAsync(string? refreshToken, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(refreshToken) || refreshToken.Length > 200)
            return Error.Unauthorized(InvalidSession);

        var now = clock.Now;
        var stored = await refreshTokens.GetByHashAsync(tokenService.HashToken(refreshToken), ct);
        if (stored is null)
            return Error.Unauthorized(InvalidSession);

        if (stored.RevokedAt is not null)
        {
            // A revoked token was presented again: possible theft. Revoke the whole session family.
            await refreshTokens.RevokeAllForUserAsync(stored.UserId, now, ct);
            logger.LogWarning("Refresh token reuse detected for user {UserId}; all sessions revoked", stored.UserId);
            return Error.Unauthorized(InvalidSession);
        }

        if (stored.ExpiresAt <= now)
            return Error.Unauthorized(InvalidSession);

        var user = await users.GetByIdAsync(stored.UserId, ct);
        if (user is null || !user.IsActive)
        {
            await refreshTokens.RevokeAllForUserAsync(stored.UserId, now, ct);
            return Error.Unauthorized(InvalidSession);
        }

        var refresh = tokenService.GenerateRefreshToken();
        var newEntity = NewRefreshToken(user.Id, refresh.Hash, now);
        if (!await refreshTokens.RotateAsync(stored.Id, newEntity, now, ct))
        {
            logger.LogWarning("Concurrent refresh rejected for user {UserId}", user.Id);
            return Error.Unauthorized(InvalidSession);
        }

        return BuildAuthResult(user, refresh.RawToken, newEntity.ExpiresAt);
    }

    public async Task LogoutAsync(string? refreshToken, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(refreshToken) || refreshToken.Length > 200)
            return;

        var stored = await refreshTokens.GetByHashAsync(tokenService.HashToken(refreshToken), ct);
        if (stored is null || stored.RevokedAt is not null)
            return;

        // Only the owner (or an unauthenticated logout with the token itself) may revoke it.
        if (currentUser.UserId is { } uid && uid != stored.UserId)
            return;

        await refreshTokens.RevokeAsync(stored.Id, clock.Now, ct);
        logger.LogInformation("User {UserId} logged out", stored.UserId);
    }

    public async Task<Result<CurrentUserDto>> GetCurrentUserAsync(CancellationToken ct)
    {
        if (currentUser.UserId is not { } userId)
            return Error.Unauthorized(InvalidSession);

        var user = await users.GetByIdAsync(userId, ct);
        return user is null ? Error.Unauthorized(InvalidSession) : ToDto(user);
    }

    public async Task<Result> ChangePasswordAsync(ChangePasswordRequest request, CancellationToken ct)
    {
        if (currentUser.UserId is not { } userId)
            return Error.Unauthorized(InvalidSession);

        if (await changePasswordValidator.ValidateToErrorAsync(request, ct) is { } validationError)
            return validationError;

        var user = await users.GetByIdAsync(userId, ct);
        if (user is null)
            return Error.Unauthorized(InvalidSession);

        if (!passwordHasher.Verify(request.CurrentPassword, user.PasswordHash))
        {
            logger.LogWarning("Change password failed: wrong current password for user {UserId}", userId);
            return Error.Validation(new Dictionary<string, string[]>
            {
                [nameof(ChangePasswordRequest.CurrentPassword)] = ["Mevcut şifre hatalı."]
            });
        }

        var now = clock.Now;
        await users.UpdatePasswordAsync(userId, passwordHasher.Hash(request.NewPassword), now, ct);
        await refreshTokens.RevokeAllForUserAsync(userId, now, ct);
        sessionValidator.Invalidate(userId);

        logger.LogInformation("User {UserId} changed password; all sessions revoked", userId);
        return Result.Success();
    }

    private RefreshToken NewRefreshToken(int userId, byte[] hash, DateTime now) => new()
    {
        UserId = userId,
        TokenHash = hash,
        CreatedAt = now,
        ExpiresAt = now.AddDays(_options.RefreshTokenDays),
        CreatedByIp = currentUser.IpAddress
    };

    private AuthResult BuildAuthResult(User user, string rawRefreshToken, DateTime refreshExpiresAt)
    {
        var access = tokenService.CreateAccessToken(user);
        var refreshExpires = new DateTimeOffset(refreshExpiresAt, clock.TimeZone.GetUtcOffset(refreshExpiresAt));
        return new AuthResult(access.Token, access.ExpiresAt, rawRefreshToken, refreshExpires, ToDto(user));
    }

    private static CurrentUserDto ToDto(User user) =>
        new(user.Id, user.UserName, user.FullName, user.Role.ToString(), user.Theme.ToString(), user.MustChangePassword, ImageUploads.Url(user.AvatarPath));
}
