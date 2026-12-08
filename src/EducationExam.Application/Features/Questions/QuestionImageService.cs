using EducationExam.Application.Abstractions;
using EducationExam.Application.Abstractions.Time;
using EducationExam.Application.Common;
using EducationExam.Application.Features.Settings;
using Microsoft.Extensions.Logging;

namespace EducationExam.Application.Features.Questions;

public sealed record QuestionImageDto(string ImageUrl, int Width, int Height, int SizeKb);

public interface IQuestionImageService
{
    Task<Result<QuestionImageDto>> UploadAsync(int questionId, Stream content, long length, CancellationToken ct);
    Task<Result> RemoveAsync(int questionId, CancellationToken ct);
}

/// <summary>Question images: validated by content, resized, converted to WebP, stored under Uploads/Images/Questions/yyyy/MM.</summary>
public sealed class QuestionImageService(
    IQuestionRepository questions,
    IImageProcessor imageProcessor,
    IFileStorage storage,
    ISettingsService settingsService,
    ICurrentUser currentUser,
    IClock clock,
    ILogger<QuestionImageService> logger) : IQuestionImageService
{
    private static readonly Error NotFound = Error.NotFound("Soru bulunamadı.");

    public async Task<Result<QuestionImageDto>> UploadAsync(int questionId, Stream content, long length, CancellationToken ct)
    {
        var question = await questions.GetEntityAsync(questionId, ct);
        if (question is null)
            return NotFound;

        var limits = await settingsService.GetUploadSettingsAsync(ct);
        var upload = await ImageUploads.ReadAsync(content, length, limits.MaxImageSizeKb, ct);
        if (!upload.IsSuccess)
            return upload.Error!;

        var (image, error) = imageProcessor.Process(upload.Value, limits.MaxImageWidth);
        if (image is null)
        {
            logger.LogWarning("Rejected image upload for question {QuestionId}: {Error}", questionId, error);
            return ImageUploads.ProcessError(error);
        }

        var now = clock.Now;
        var relativePath = await storage.SaveAsync(
            $"Images/Questions/{now:yyyy}/{now:MM}", $"{Guid.NewGuid():N}{image.Extension}", image.Data, ct);

        try
        {
            await questions.UpdateImagePathAsync(questionId, relativePath, now, ct);
        }
        catch
        {
            storage.Delete(relativePath); // no orphan file when the DB update fails
            throw;
        }

        storage.Delete(question.ImagePath); // replaced image
        logger.LogInformation("Admin {AdminId} set image of question {QuestionId}: {Path} ({Width}x{Height}, {Size} KB)",
            currentUser.UserId, questionId, relativePath, image.Width, image.Height, image.Data.Length / 1024);

        return new QuestionImageDto(ImageUploads.Url(relativePath)!, image.Width, image.Height, (int)Math.Ceiling(image.Data.Length / 1024.0));
    }

    public async Task<Result> RemoveAsync(int questionId, CancellationToken ct)
    {
        var question = await questions.GetEntityAsync(questionId, ct);
        if (question is null)
            return NotFound;
        if (question.ImagePath is null)
            return Result.Success();

        await questions.UpdateImagePathAsync(questionId, null, clock.Now, ct);
        storage.Delete(question.ImagePath);
        logger.LogInformation("Admin {AdminId} removed image of question {QuestionId}", currentUser.UserId, questionId);
        return Result.Success();
    }
}
