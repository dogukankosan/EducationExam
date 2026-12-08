using System.Globalization;
using EducationExam.Application.Abstractions;
using Microsoft.Extensions.Caching.Memory;

namespace EducationExam.Application.Features.Settings;

public static class SettingKeys
{
    public const string ExamQuestionCount = "Exam.QuestionCount";
    public const string ExamDurationMinutes = "Exam.DurationMinutes";
    public const string WrongPenaltyRatio = "Scoring.WrongPenaltyRatio";
    public const string MaxImageSizeKb = "Upload.MaxImageSizeKb";
    public const string MaxImageWidth = "Upload.MaxImageWidth";
}

public sealed record ExamSettings(int QuestionCount, int DurationMinutes, decimal WrongPenaltyRatio);

public sealed record UploadSettings(int MaxImageSizeKb, int MaxImageWidth);

public interface ISettingsService
{
    Task<ExamSettings> GetExamSettingsAsync(CancellationToken ct);
    Task<UploadSettings> GetUploadSettingsAsync(CancellationToken ct);
    void Invalidate();
}

/// <summary>Reads dbo.Settings (cached). Falls back to safe defaults when a value is missing or invalid.</summary>
public sealed class SettingsService(ISettingsRepository settings, IMemoryCache cache) : ISettingsService
{
    private const string CacheKey = "settings:all";

    public async Task<ExamSettings> GetExamSettingsAsync(CancellationToken ct)
    {
        var all = await GetAllAsync(ct);
        return new ExamSettings(
            Math.Clamp(GetInt(all, SettingKeys.ExamQuestionCount, 20), 1, 100),
            Math.Clamp(GetInt(all, SettingKeys.ExamDurationMinutes, 60), 1, 600),
            Math.Clamp(GetDecimal(all, SettingKeys.WrongPenaltyRatio, 0.25m), 0m, 1m));
    }

    public async Task<UploadSettings> GetUploadSettingsAsync(CancellationToken ct)
    {
        var all = await GetAllAsync(ct);
        return new UploadSettings(
            Math.Clamp(GetInt(all, SettingKeys.MaxImageSizeKb, 5120), 100, 9 * 1024),
            Math.Clamp(GetInt(all, SettingKeys.MaxImageWidth, 1200), 200, 4000));
    }

    public void Invalidate() => cache.Remove(CacheKey);

    private async Task<IReadOnlyDictionary<string, string>> GetAllAsync(CancellationToken ct) =>
        (await cache.GetOrCreateAsync(CacheKey, async e =>
        {
            e.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
            e.Size = 1;
            return await settings.GetAllAsync(ct);
        }))!;

    private static int GetInt(IReadOnlyDictionary<string, string> all, string key, int fallback) =>
        all.TryGetValue(key, out var v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) ? i : fallback;

    private static decimal GetDecimal(IReadOnlyDictionary<string, string> all, string key, decimal fallback) =>
        all.TryGetValue(key, out var v) && decimal.TryParse(v, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : fallback;
}
