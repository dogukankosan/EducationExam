using EducationExam.Application.Abstractions;
using EducationExam.Application.Abstractions.Security;
using EducationExam.Application.Abstractions.Time;
using EducationExam.Application.Common;
using EducationExam.Domain.Entities;
using EducationExam.Domain.Enums;
using FluentValidation;
using Microsoft.Extensions.Logging;

namespace EducationExam.Application.Features.Users;

/// <summary>Admin user management. Authorization (AdminOnly) is enforced at the API; self-protection rules here.</summary>
public interface IUserService
{
    Task<PagedResult<UserListItemDto>> ListAsync(UserListQuery query, CancellationToken ct);
    Task<Result<UserDetailDto>> GetAsync(int id, CancellationToken ct);
    Task<Result<UserDetailDto>> CreateAsync(CreateUserRequest request, CancellationToken ct);
    Task<Result<UserDetailDto>> UpdateAsync(int id, UpdateUserRequest request, CancellationToken ct);
    Task<Result> ResetPasswordAsync(int id, ResetPasswordRequest request, CancellationToken ct);
    Task<Result> UnlockAsync(int id, CancellationToken ct);
    Task<Result> UpdateMyThemeAsync(UpdateThemeRequest request, CancellationToken ct);
}

public sealed class UserService(
    IUserRepository users,
    IRefreshTokenRepository refreshTokens,
    IPasswordHasher passwordHasher,
    IUserSessionValidator sessionValidator,
    ICurrentUser currentUser,
    IClock clock,
    IValidator<CreateUserRequest> createValidator,
    IValidator<UpdateUserRequest> updateValidator,
    IValidator<ResetPasswordRequest> resetValidator,
    IValidator<UpdateThemeRequest> themeValidator,
    ILogger<UserService> logger) : IUserService
{
    private static readonly Error UserNotFound = Error.NotFound("Kullanıcı bulunamadı.");

    public async Task<PagedResult<UserListItemDto>> ListAsync(UserListQuery query, CancellationToken ct)
    {
        var (page, pageSize) = Paging.Normalize(query.Page, query.PageSize);
        var search = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim();
        if (search is { Length: > 100 })
            search = search[..100];

        var (items, total) = await users.SearchAsync(search, query.Role, query.IsActive, page, pageSize, ct);
        var now = clock.Now;
        var dtos = items.Select(u => new UserListItemDto(
            u.Id, u.UserName, u.FullName, u.Role.ToString(), u.IsActive, IsLocked(u, now), u.LastLoginAt, u.CreatedAt, ImageUploads.Url(u.AvatarPath))).ToList();

        return new PagedResult<UserListItemDto>(dtos, total, page, pageSize);
    }

    public async Task<Result<UserDetailDto>> GetAsync(int id, CancellationToken ct)
    {
        var user = await users.GetByIdAsync(id, ct);
        return user is null ? UserNotFound : ToDetail(user);
    }

    public async Task<Result<UserDetailDto>> CreateAsync(CreateUserRequest request, CancellationToken ct)
    {
        if (await createValidator.ValidateToErrorAsync(request, ct) is { } validationError)
            return validationError;

        var now = clock.Now;
        var user = new User
        {
            UserName = request.UserName.Trim().ToLowerInvariant(),
            FullName = request.FullName.Trim(),
            PasswordHash = passwordHasher.Hash(request.Password),
            Role = request.Role,
            IsActive = true,
            MustChangePassword = request.MustChangePassword,
            Theme = ThemePreference.Light,
            CreatedAt = now
        };

        var id = await users.CreateAsync(user, ct);
        if (id is null)
            return Error.Conflict("Bu kullanıcı adı zaten kullanılıyor.");

        logger.LogInformation("Admin {AdminId} created user {TargetUserId} ({UserName}) with role {Role}",
            currentUser.UserId, id, user.UserName, user.Role);

        return (await GetAsync(id.Value, ct));
    }

    public async Task<Result<UserDetailDto>> UpdateAsync(int id, UpdateUserRequest request, CancellationToken ct)
    {
        if (await updateValidator.ValidateToErrorAsync(request, ct) is { } validationError)
            return validationError;

        var user = await users.GetByIdAsync(id, ct);
        if (user is null)
            return UserNotFound;

        var isSelf = currentUser.UserId == id;
        if (isSelf && !request.IsActive)
            return Error.Conflict("Kendi hesabınızı pasife alamazsınız.");
        if (isSelf && request.Role != UserRole.Admin)
            return Error.Conflict("Kendi yönetici yetkinizi kaldıramazsınız.");

        var losesAdmin = user.Role == UserRole.Admin && user.IsActive && (request.Role != UserRole.Admin || !request.IsActive);
        if (losesAdmin && await users.CountActiveAdminsAsync(excludeUserId: id, ct) == 0)
            return Error.Conflict("Sistemde en az bir aktif yönetici bulunmalıdır.");

        // Role or status change invalidates existing tokens immediately (new security stamp).
        var securityChanged = user.Role != request.Role || user.IsActive != request.IsActive;
        var now = clock.Now;

        await users.UpdateAsync(id, request.FullName.Trim(), request.Role, request.IsActive, securityChanged, now, ct);
        if (securityChanged)
        {
            if (!request.IsActive)
                await refreshTokens.RevokeAllForUserAsync(id, now, ct);
            sessionValidator.Invalidate(id);
        }

        logger.LogInformation(
            "Admin {AdminId} updated user {TargetUserId}: role {OldRole}->{NewRole}, active {OldActive}->{NewActive}",
            currentUser.UserId, id, user.Role, request.Role, user.IsActive, request.IsActive);

        return await GetAsync(id, ct);
    }

    public async Task<Result> ResetPasswordAsync(int id, ResetPasswordRequest request, CancellationToken ct)
    {
        if (await resetValidator.ValidateToErrorAsync(request, ct) is { } validationError)
            return validationError;

        if (await users.GetByIdAsync(id, ct) is null)
            return UserNotFound;

        var now = clock.Now;
        await users.ResetPasswordAsync(id, passwordHasher.Hash(request.NewPassword), request.MustChangePassword, now, ct);
        await refreshTokens.RevokeAllForUserAsync(id, now, ct);
        sessionValidator.Invalidate(id);

        logger.LogInformation("Admin {AdminId} reset password of user {TargetUserId}", currentUser.UserId, id);
        return Result.Success();
    }

    public async Task<Result> UnlockAsync(int id, CancellationToken ct)
    {
        if (await users.GetByIdAsync(id, ct) is null)
            return UserNotFound;

        await users.UnlockAsync(id, clock.Now, ct);
        logger.LogInformation("Admin {AdminId} unlocked user {TargetUserId}", currentUser.UserId, id);
        return Result.Success();
    }

    public async Task<Result> UpdateMyThemeAsync(UpdateThemeRequest request, CancellationToken ct)
    {
        if (currentUser.UserId is not { } userId)
            return Error.Unauthorized("Oturumunuzun süresi doldu. Lütfen tekrar giriş yapın.");

        if (await themeValidator.ValidateToErrorAsync(request, ct) is { } validationError)
            return validationError;

        await users.UpdateThemeAsync(userId, request.Theme, clock.Now, ct);
        return Result.Success();
    }

    private bool IsLocked(User u, DateTime now) => u.LockoutEnd is { } end && end > now;

    private UserDetailDto ToDetail(User u) => new(
        u.Id, u.UserName, u.FullName, u.Role.ToString(), u.IsActive, u.MustChangePassword, u.Theme.ToString(),
        u.FailedLoginCount, u.LockoutEnd, IsLocked(u, clock.Now), u.LastLoginAt, u.CreatedAt, u.UpdatedAt, ImageUploads.Url(u.AvatarPath));
}
