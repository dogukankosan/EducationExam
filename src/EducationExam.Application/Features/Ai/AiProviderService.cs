using EducationExam.Application.Abstractions;
using EducationExam.Application.Abstractions.Security;
using EducationExam.Application.Abstractions.Time;
using EducationExam.Application.Common;
using EducationExam.Domain.Entities;
using EducationExam.Domain.Enums;
using FluentValidation;
using Microsoft.Extensions.Logging;

namespace EducationExam.Application.Features.Ai;

/// <summary>Default endpoint, a suggested model and where to get a key. Models change often; admin can edit them.</summary>
public sealed record AiProviderPreset(AiProviderType Type, string DisplayName, string BaseUrl, string SuggestedModel, string KeyUrl);

public static class AiProviderPresets
{
    public static readonly IReadOnlyList<AiProviderPreset> All =
    [
        new(AiProviderType.Gemini, "Google Gemini", "https://generativelanguage.googleapis.com/v1beta/openai/", "gemini-2.5-flash", "https://aistudio.google.com/apikey"),
        new(AiProviderType.Groq, "Groq", "https://api.groq.com/openai/v1/", "llama-3.3-70b-versatile", "https://console.groq.com/keys"),
        new(AiProviderType.OpenRouter, "OpenRouter", "https://openrouter.ai/api/v1/", "meta-llama/llama-3.3-70b-instruct:free", "https://openrouter.ai/settings/keys"),
        new(AiProviderType.Mistral, "Mistral", "https://api.mistral.ai/v1/", "mistral-small-latest", "https://console.mistral.ai/api-keys"),
        new(AiProviderType.Cerebras, "Cerebras", "https://api.cerebras.ai/v1/", "llama-3.3-70b", "https://cloud.cerebras.ai/"),
    ];

    public static AiProviderPreset For(AiProviderType type) => All.First(p => p.Type == type);

    public static string EffectiveBaseUrl(AiProvider p) =>
        string.IsNullOrWhiteSpace(p.BaseUrl) ? For(p.ProviderType).BaseUrl : p.BaseUrl;
}

public sealed record AiProviderDto(
    int Id, string Name, AiProviderType ProviderType, string Model, string BaseUrl, bool IsCustomBaseUrl,
    bool HasApiKey, string? ApiKeyHint, int Priority, bool IsActive,
    DateTime? LastUsedAt, string? LastError, DateTime? LastErrorAt, DateTime CreatedAt, DateTime? UpdatedAt);

/// <summary>ApiKey: required on create; on update null/empty keeps the stored key. BaseUrl null = preset default.</summary>
public sealed record SaveAiProviderRequest(
    string Name, AiProviderType ProviderType, string Model, string? BaseUrl, string? ApiKey, int Priority, bool IsActive);

public sealed record AiProviderTestResult(bool Success, string Message, int ElapsedMs);

public interface IAiProviderService
{
    Task<IReadOnlyList<AiProviderDto>> ListAsync(CancellationToken ct);
    Task<Result<AiProviderDto>> CreateAsync(SaveAiProviderRequest request, CancellationToken ct);
    Task<Result<AiProviderDto>> UpdateAsync(int id, SaveAiProviderRequest request, CancellationToken ct);
    Task<Result> DeleteAsync(int id, CancellationToken ct);
    Task<Result<AiProviderTestResult>> TestAsync(int id, CancellationToken ct);
}

public sealed class SaveAiProviderRequestValidator : AbstractValidator<SaveAiProviderRequest>
{
    public SaveAiProviderRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Ad zorunludur.")
            .Length(2, 100).WithMessage("Ad 2-100 karakter olmalıdır.");
        RuleFor(x => x.ProviderType).IsInEnum().WithMessage("Geçersiz sağlayıcı türü.");
        RuleFor(x => x.Model).NotEmpty().WithMessage("Model zorunludur.")
            .MaximumLength(100).WithMessage("Model en fazla 100 karakter olabilir.")
            .Matches(@"^[A-Za-z0-9._:/@\-]+$").WithMessage("Model adı geçersiz karakter içeriyor.");
        RuleFor(x => x.BaseUrl!)
            .MaximumLength(300).WithMessage("Adres en fazla 300 karakter olabilir.")
            .Must(u => Uri.TryCreate(u, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
                       && string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.UserInfo))
            .WithMessage("Adres https ile başlayan geçerli bir URL olmalıdır.")
            .When(x => !string.IsNullOrWhiteSpace(x.BaseUrl));
        RuleFor(x => x.ApiKey!)
            .Length(10, 500).WithMessage("API anahtarı 10-500 karakter olmalıdır.")
            .Must(k => !k.Any(char.IsWhiteSpace)).WithMessage("API anahtarı boşluk içeremez.")
            .When(x => !string.IsNullOrEmpty(x.ApiKey));
        RuleFor(x => x.Priority).InclusiveBetween(0, 1000).WithMessage("Öncelik 0-1000 arasında olmalıdır.");
    }
}

public sealed class AiProviderService(
    IAiProviderRepository providers,
    IAiChatClient chatClient,
    IEncryptionService encryption,
    IClock clock,
    IValidator<SaveAiProviderRequest> validator,
    ILogger<AiProviderService> logger) : IAiProviderService
{
    private static readonly Error NotFound = Error.NotFound("Yapay zeka sağlayıcısı bulunamadı.");
    private static readonly Error DuplicateName = Error.Conflict("Bu adla bir sağlayıcı zaten var.");

    public async Task<IReadOnlyList<AiProviderDto>> ListAsync(CancellationToken ct) =>
        (await providers.GetAllAsync(ct)).Select(ToDto).ToList();

    public async Task<Result<AiProviderDto>> CreateAsync(SaveAiProviderRequest request, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(request.ApiKey))
            return Error.Validation(new Dictionary<string, string[]> { ["ApiKey"] = ["API anahtarı zorunludur."] });
        if (await validator.ValidateToErrorAsync(request, ct) is { } error)
            return error;

        var provider = Apply(request, new AiProvider { CreatedAt = clock.Now });
        var id = await providers.CreateAsync(provider, ct);
        if (id is null) return DuplicateName;

        provider.Id = id.Value;
        logger.LogInformation("AI provider {ProviderId} ({ProviderType}) created", id, provider.ProviderType);
        return ToDto(provider);
    }

    public async Task<Result<AiProviderDto>> UpdateAsync(int id, SaveAiProviderRequest request, CancellationToken ct)
    {
        if (await validator.ValidateToErrorAsync(request, ct) is { } error)
            return error;

        var provider = await providers.GetAsync(id, ct);
        if (provider is null) return NotFound;

        Apply(request, provider);
        provider.UpdatedAt = clock.Now;
        if (!await providers.UpdateAsync(provider, ct)) return DuplicateName;

        logger.LogInformation("AI provider {ProviderId} updated (key changed: {KeyChanged})", id, !string.IsNullOrEmpty(request.ApiKey));
        return ToDto(provider);
    }

    public async Task<Result> DeleteAsync(int id, CancellationToken ct)
    {
        if (await providers.GetAsync(id, ct) is null) return NotFound;
        if (await providers.IsUsedByQuestionsAsync(id, ct))
            return Error.Conflict("Bu sağlayıcıyla üretilmiş sorular var. Silmek yerine pasif yapın.");

        await providers.DeleteAsync(id, ct);
        logger.LogInformation("AI provider {ProviderId} deleted", id);
        return Result.Success();
    }

    public async Task<Result<AiProviderTestResult>> TestAsync(int id, CancellationToken ct)
    {
        var provider = await providers.GetAsync(id, ct);
        if (provider is null) return NotFound;
        if (string.IsNullOrEmpty(provider.ApiKeyEncrypted))
            return Error.Validation(new Dictionary<string, string[]> { ["ApiKey"] = ["API anahtarı tanımlı değil."] });

        var result = await chatClient.CompleteAsync(new AiChatRequest(
            AiProviderPresets.EffectiveBaseUrl(provider), encryption.Decrypt(provider.ApiKeyEncrypted), provider.Model,
            "Kısa cevap ver.", "Sadece 'Tamam' yaz.", JsonMode: false, Temperature: 0), ct);

        var now = clock.Now;
        if (result.Success) await providers.RecordSuccessAsync(id, now, ct);
        else await providers.RecordFailureAsync(id, result.Error!, now, ct);

        var message = result.Success
            ? $"Bağlantı başarılı. Model yanıtı: {Truncate(result.Content?.Trim(), 100)}"
            : result.Error!;
        return new AiProviderTestResult(result.Success, message, (int)result.Elapsed.TotalMilliseconds);
    }

    private AiProvider Apply(SaveAiProviderRequest r, AiProvider p)
    {
        p.Name = r.Name.Trim();
        p.ProviderType = r.ProviderType;
        p.Model = r.Model.Trim();
        var baseUrl = r.BaseUrl?.Trim();
        p.BaseUrl = string.IsNullOrEmpty(baseUrl) ? null : baseUrl.EndsWith('/') ? baseUrl : baseUrl + "/";
        if (!string.IsNullOrEmpty(r.ApiKey)) p.ApiKeyEncrypted = encryption.Encrypt(r.ApiKey);
        p.Priority = r.Priority;
        p.IsActive = r.IsActive;
        return p;
    }

    private AiProviderDto ToDto(AiProvider p)
    {
        string? hint = null;
        if (!string.IsNullOrEmpty(p.ApiKeyEncrypted))
        {
            try
            {
                var key = encryption.Decrypt(p.ApiKeyEncrypted);
                hint = "••••" + key[^Math.Min(4, key.Length)..];
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "AI provider {ProviderId} key cannot be decrypted (encryption key changed?)", p.Id);
                hint = "çözülemedi";
            }
        }

        return new AiProviderDto(p.Id, p.Name, p.ProviderType, p.Model, AiProviderPresets.EffectiveBaseUrl(p), p.BaseUrl is not null,
            hint is not null, hint, p.Priority, p.IsActive, p.LastUsedAt, p.LastError, p.LastErrorAt, p.CreatedAt, p.UpdatedAt);
    }

    internal static string? Truncate(string? s, int max) => s is null || s.Length <= max ? s : s[..max] + "…";
}
