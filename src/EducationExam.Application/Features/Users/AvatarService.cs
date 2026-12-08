using EducationExam.Application.Abstractions;
using EducationExam.Application.Abstractions.Time;
using EducationExam.Application.Common;
using EducationExam.Application.Features.Settings;
using Microsoft.Extensions.Logging;

namespace EducationExam.Application.Features.Users;

public sealed record AvatarDto(string? AvatarUrl);

public interface IAvatarService
{
    /// <summary>Sets the current user's profile picture.</summary>
    Task<Result<AvatarDto>> UploadMineAsync(Stream content, long length, CancellationToken ct);

    Task<Result> RemoveMineAsync(CancellationToken ct);

    /// <summary>Admin: removes another user's picture (e.g. inappropriate content).</summary>
    Task<Result> RemoveAsync(int userId, CancellationToken ct);
}

/// <summary>Avatars: center-cropped square, max 256 px, WebP, stored under Uploads/Images/Avatars/yyyy/MM.</summary>
public sealed class AvatarService(
    IUserRepository users,
    IImageProcessor imageProcessor,
    IFileStorage storage,
    ISettingsService settingsService,
    ICurrentUser currentUser,
    IClock clock,
    ILogger<AvatarService> logger) : IAvatarService
{
    public const int Size = 256;

    private static readonly Error UserNotFound = Error.NotFound("Kullanıcı bulunamadı.");
    private static readonly Error SessionExpired = Error.Unauthorized("Oturumunuzun süresi doldu. Lütfen tekrar giriş yapın.");

    public async Task<Result<AvatarDto>> UploadMineAsync(Stream content, long length, CancellationToken ct)
    {
        if (currentUser.UserId is not { } userId)
            return SessionExpired;
        var user = await users.GetByIdAsync(userId, ct);
        if (user is null)
            return UserNotFound;

        var limits = await settingsService.GetUploadSettingsAsync(ct);
        var upload = await ImageUploads.ReadAsync(content, length, limits.MaxImageSizeKb, ct);
        if (!upload.IsSuccess)
            return upload.Error!;

        var (image, error) = imageProcessor.ProcessSquare(upload.Value, Size);
        if (image is null)
        {
            logger.LogWarning("Rejected avatar upload for user {UserId}: {Error}", userId, error);
            return ImageUploads.ProcessError(error);
        }

        var now = clock.Now;
        var relativePath = await storage.SaveAsync(
            $"Images/Avatars/{now:yyyy}/{now:MM}", $"{Guid.NewGuid():N}{image.Extension}", image.Data, ct);

        try
        {
            await users.UpdateAvatarPathAsync(userId, relativePath, now, ct);
        }
        catch
        {
            storage.Delete(relativePath); // no orphan file when the DB update fails
            throw;
        }

        storage.Delete(user.AvatarPath);
        logger.LogInformation("User {UserId} set avatar {Path} ({Size} KB)", userId, relativePath, image.Data.Length / 1024);
        return new AvatarDto(ImageUploads.Url(relativePath));
    }

    public async Task<Result> RemoveMineAsync(CancellationToken ct) =>
        currentUser.UserId is { } userId ? await RemoveCoreAsync(userId, ct) : SessionExpired;

    public async Task<Result> RemoveAsync(int userId, CancellationToken ct)
    {
        var result = await RemoveCoreAsync(userId, ct);
        if (result.IsSuccess)
            logger.LogInformation("Admin {AdminId} removed avatar of user {UserId}", currentUser.UserId, userId);
        return result;
    }

    private async Task<Result> RemoveCoreAsync(int userId, CancellationToken ct)
    {
        var user = await users.GetByIdAsync(userId, ct);
        if (user is null)
            return UserNotFound;
        if (user.AvatarPath is null)
            return Result.Success();

        await users.UpdateAvatarPathAsync(userId, null, clock.Now, ct);
        storage.Delete(user.AvatarPath);
        return Result.Success();
    }
}
