using System.Globalization;
using EducationExam.Application.Abstractions;
using EducationExam.Application.Abstractions.Time;
using EducationExam.Application.Common;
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

public enum SettingValueType { Integer, Decimal }

/// <summary>Code-side definition of an editable setting: type, allowed range and default. The DB holds only values.</summary>
public sealed record SettingDefinition(
    string Key, string Group, string Label, SettingValueType Type, decimal Min, decimal Max, decimal Default, string? Unit);

public static class SettingDefinitions
{
    public static readonly IReadOnlyList<SettingDefinition> All =
    [
        new(SettingKeys.ExamQuestionCount, "Sınav", "Soru sayısı", SettingValueType.Integer, 1, 100, 20, "soru"),
        new(SettingKeys.ExamDurationMinutes, "Sınav", "Sınav süresi", SettingValueType.Integer, 1, 600, 60, "dakika"),
        new(SettingKeys.WrongPenaltyRatio, "Puanlama", "Yanlış cevap ceza oranı", SettingValueType.Decimal, 0, 1, 0.25m, null),
        new(SettingKeys.MaxImageSizeKb, "Yükleme", "En büyük görsel boyutu", SettingValueType.Integer, 100, 9 * 1024, 5120, "KB"),
        new(SettingKeys.MaxImageWidth, "Yükleme", "En büyük görsel genişliği", SettingValueType.Integer, 200, 4000, 1200, "px"),
    ];

    public static readonly IReadOnlyDictionary<string, SettingDefinition> ByKey =
        All.ToDictionary(d => d.Key, StringComparer.OrdinalIgnoreCase);
}

public sealed record ExamSettings(int QuestionCount, int DurationMinutes, decimal WrongPenaltyRatio);

public sealed record UploadSettings(int MaxImageSizeKb, int MaxImageWidth);

public sealed record SettingResponse(
    string Key, string Group, string Label, string? Description, SettingValueType Type,
    string Value, decimal Min, decimal Max, string? Unit, DateTime? UpdatedAt);

/// <summary>Key/value pairs to update; values are invariant-culture numbers ("0.25").</summary>
public sealed record UpdateSettingsRequest(IReadOnlyDictionary<string, string>? Values);

public interface ISettingsService
{
    Task<ExamSettings> GetExamSettingsAsync(CancellationToken ct);
    Task<UploadSettings> GetUploadSettingsAsync(CancellationToken ct);
    Task<IReadOnlyList<SettingResponse>> ListAsync(CancellationToken ct);
    Task<Result<IReadOnlyList<SettingResponse>>> UpdateAsync(UpdateSettingsRequest request, CancellationToken ct);
    void Invalidate();
}

/// <summary>Reads dbo.Settings (cached). Falls back to defaults when a value is missing or invalid.</summary>
public sealed class SettingsService(ISettingsRepository settings, IMemoryCache cache, IClock clock) : ISettingsService
{
    private const string CacheKey = "settings:all";

    public async Task<ExamSettings> GetExamSettingsAsync(CancellationToken ct)
    {
        var all = await GetAllAsync(ct);
        return new ExamSettings(
            (int)Get(all, SettingKeys.ExamQuestionCount),
            (int)Get(all, SettingKeys.ExamDurationMinutes),
            Get(all, SettingKeys.WrongPenaltyRatio));
    }

    public async Task<UploadSettings> GetUploadSettingsAsync(CancellationToken ct)
    {
        var all = await GetAllAsync(ct);
        return new UploadSettings((int)Get(all, SettingKeys.MaxImageSizeKb), (int)Get(all, SettingKeys.MaxImageWidth));
    }

    public async Task<IReadOnlyList<SettingResponse>> ListAsync(CancellationToken ct)
    {
        var rows = (await settings.GetDetailsAsync(ct)).ToDictionary(r => r.Key, StringComparer.OrdinalIgnoreCase);
        return SettingDefinitions.All.Select(d =>
        {
            rows.TryGetValue(d.Key, out var row);
            var value = row is not null && TryParse(d, row.Value, out var v) ? v : d.Default;
            return new SettingResponse(d.Key, d.Group, d.Label, row?.Description, d.Type,
                Format(d, value), d.Min, d.Max, d.Unit, row?.UpdatedAt);
        }).ToList();
    }

    public async Task<Result<IReadOnlyList<SettingResponse>>> UpdateAsync(UpdateSettingsRequest request, CancellationToken ct)
    {
        if (request.Values is null || request.Values.Count == 0)
            return Error.Validation(new Dictionary<string, string[]> { ["Values"] = ["Güncellenecek ayar gönderilmedi."] });

        var errors = new Dictionary<string, string[]>();
        var parsed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, raw) in request.Values)
        {
            if (!SettingDefinitions.ByKey.TryGetValue(key ?? string.Empty, out var def))
            {
                errors[key ?? string.Empty] = ["Tanımsız ayar."];
                continue;
            }
            if (!TryParse(def, raw, out var value))
            {
                errors[def.Key] = [def.Type == SettingValueType.Integer
                    ? $"{def.Label} tam sayı olmalıdır ({Format(def, def.Min)} - {Format(def, def.Max)})."
                    : $"{def.Label} {Format(def, def.Min)} ile {Format(def, def.Max)} arasında bir sayı olmalıdır (ör. 0.25)."];
                continue;
            }
            parsed[def.Key] = Format(def, value);
        }
        if (errors.Count > 0) return Error.Validation(errors);

        await settings.UpsertAsync(parsed, clock.Now, ct);
        Invalidate();
        return Result<IReadOnlyList<SettingResponse>>.Success(await ListAsync(ct));
    }

    public void Invalidate() => cache.Remove(CacheKey);

    private async Task<IReadOnlyDictionary<string, string>> GetAllAsync(CancellationToken ct) =>
        (await cache.GetOrCreateAsync(CacheKey, async e =>
        {
            e.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
            e.Size = 1;
            return await settings.GetAllAsync(ct);
        }))!;

    private static decimal Get(IReadOnlyDictionary<string, string> all, string key)
    {
        var def = SettingDefinitions.ByKey[key];
        return all.TryGetValue(key, out var raw) && TryParse(def, raw, out var v) ? v : def.Default;
    }

    /// <summary>Parses with invariant culture and enforces type and range.</summary>
    private static bool TryParse(SettingDefinition def, string? raw, out decimal value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var ok = def.Type == SettingValueType.Integer
            ? int.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) && (value = i) == i
            : decimal.TryParse(raw.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value)
              && decimal.Round(value, 3) == value;
        return ok && value >= def.Min && value <= def.Max;
    }

    private static string Format(SettingDefinition def, decimal value) =>
        def.Type == SettingValueType.Integer
            ? ((int)value).ToString(CultureInfo.InvariantCulture)
            : value.ToString("0.###", CultureInfo.InvariantCulture);
}
