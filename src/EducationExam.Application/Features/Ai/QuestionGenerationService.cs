using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using EducationExam.Application.Abstractions;
using EducationExam.Application.Abstractions.Security;
using EducationExam.Application.Abstractions.Time;
using EducationExam.Application.Common;
using EducationExam.Application.Features.Categories;
using EducationExam.Application.Features.Questions;
using EducationExam.Domain.Enums;
using FluentValidation;
using Microsoft.Extensions.Logging;

namespace EducationExam.Application.Features.Ai;

/// <summary>Topic: optional focus (e.g. "Newton'un hareket yasaları").</summary>
public sealed record GenerateQuestionsRequest(int CategoryId, byte DifficultyId, int Count, string? Topic);

public sealed record AiAttempt(string Provider, string Model, bool Success, string? Error, int ElapsedMs);

public sealed record GenerateQuestionsResult(
    string? Provider, int Requested, int Received, int Created, int Skipped, IReadOnlyList<ImportIssue> Issues, IReadOnlyList<AiAttempt> Attempts);

public interface IQuestionGenerationService
{
    Task<Result<GenerateQuestionsResult>> GenerateAsync(GenerateQuestionsRequest request, CancellationToken ct);
}

public sealed class GenerateQuestionsRequestValidator : AbstractValidator<GenerateQuestionsRequest>
{
    public GenerateQuestionsRequestValidator()
    {
        RuleFor(x => x.Count).InclusiveBetween(1, QuestionGenerationService.MaxCount)
            .WithMessage($"Soru adedi 1-{QuestionGenerationService.MaxCount} arasında olmalıdır.");
        RuleFor(x => x.Topic!).MaximumLength(200).WithMessage("Konu en fazla 200 karakter olabilir.")
            .When(x => x.Topic is not null);
    }
}

/// <summary>
/// Generates draft questions with the active providers in priority order (lower number first); on failure the next one is tried.
/// Output goes through the same validation and duplicate checks as JSON import and needs admin approval.
/// </summary>
public sealed partial class QuestionGenerationService(
    IAiProviderRepository providers,
    IAiChatClient chatClient,
    IEncryptionService encryption,
    ICategoryService categoryService,
    IQuestionService questionService,
    IClock clock,
    IValidator<GenerateQuestionsRequest> validator,
    ILogger<QuestionGenerationService> logger) : IQuestionGenerationService
{
    public const int MaxCount = 10;

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public async Task<Result<GenerateQuestionsResult>> GenerateAsync(GenerateQuestionsRequest request, CancellationToken ct)
    {
        if (await validator.ValidateToErrorAsync(request, ct) is { } error)
            return error;

        var index = await categoryService.GetIndexAsync(ct);
        if (!index.Exists(request.CategoryId))
            return Error.Validation(new Dictionary<string, string[]> { ["CategoryId"] = ["Kategori bulunamadı."] });
        var difficulties = await categoryService.GetDifficultyMapAsync(ct);
        if (!difficulties.TryGetValue(request.DifficultyId, out var difficulty))
            return Error.Validation(new Dictionary<string, string[]> { ["DifficultyId"] = ["Zorluk seviyesi bulunamadı."] });

        var candidates = (await providers.GetAllAsync(ct))
            .Where(p => p.IsActive && !string.IsNullOrEmpty(p.ApiKeyEncrypted))
            .OrderBy(p => p.Priority).ThenBy(p => p.Id)
            .ToList();
        if (candidates.Count == 0)
            return Error.Conflict("Aktif ve API anahtarı tanımlı bir yapay zeka sağlayıcısı yok.");

        var categoryPath = index.PathOf(request.CategoryId);
        var systemPrompt = BuildSystemPrompt();
        var userPrompt = BuildUserPrompt(categoryPath, difficulty.Name, difficulty.SortOrder, request.Count, CleanTopic(request.Topic));
        var attempts = new List<AiAttempt>();

        foreach (var provider in candidates)
        {
            string apiKey;
            try { apiKey = encryption.Decrypt(provider.ApiKeyEncrypted!); }
            catch (Exception ex)
            {
                logger.LogError(ex, "AI provider {ProviderId} key cannot be decrypted", provider.Id);
                attempts.Add(new AiAttempt(provider.Name, provider.Model, false, "API anahtarı çözülemedi.", 0));
                continue;
            }

            var chat = await chatClient.CompleteAsync(new AiChatRequest(
                AiProviderPresets.EffectiveBaseUrl(provider), apiKey, provider.Model, systemPrompt, userPrompt,
                JsonMode: true, Temperature: 0.8), ct);

            var items = chat.Success ? Parse(chat.Content) : null;
            var failure = !chat.Success ? chat.Error : DescribeParseFailure(items, chat.FinishReason);
            var now = clock.Now;
            if (failure is not null)
            {
                await providers.RecordFailureAsync(provider.Id, failure, now, ct);
                attempts.Add(new AiAttempt(provider.Name, provider.Model, false, failure, (int)chat.Elapsed.TotalMilliseconds));
                if (chat.Success)
                    // Keep the start of the raw answer so format problems can be diagnosed from dbo.Logs.
                    logger.LogWarning("AI generation failed with provider {ProviderId}: {Error} | finish_reason={FinishReason} | length={Length} | content={Content}",
                        provider.Id, failure, chat.FinishReason, chat.Content?.Length ?? 0, Snippet(chat.Content));
                else
                    logger.LogWarning("AI generation failed with provider {ProviderId}: {Error}", provider.Id, failure);
                continue;
            }

            await providers.RecordSuccessAsync(provider.Id, now, ct);
            attempts.Add(new AiAttempt(provider.Name, provider.Model, true, null, (int)chat.Elapsed.TotalMilliseconds));

            var importItems = items!.Take(request.Count)
                .Select(q => ToImportItem(q, request.CategoryId, request.DifficultyId))
                .ToList();
            var imported = await questionService.ImportDraftsAsync(importItems, QuestionSource.Ai, provider.Id, ct);

            logger.LogInformation("AI provider {ProviderId} generated {Received} questions for category {CategoryId}, {Created} saved as draft",
                provider.Id, importItems.Count, request.CategoryId, imported.Imported);
            return new GenerateQuestionsResult(provider.Name, request.Count, importItems.Count, imported.Imported,
                imported.Skipped, imported.Issues, attempts);
        }

        return new GenerateQuestionsResult(null, request.Count, 0, 0, 0, [], attempts);
    }

    private static string BuildSystemPrompt() =>
        """
        Sen Türkiye'de MSÜ ve KPSS sınavlarına hazırlanan öğrenciler için çoktan seçmeli soru yazan deneyimli bir öğretmensin.
        ÖSYM'nin çıkmış sorularını veya başka kaynaklardaki soruları kopyalama; aynı tarz ve düzeyde ÖZGÜN sorular yaz.
        Bilgilerin doğru ve güncel olmasına çok dikkat et; emin olmadığın bilgiyle soru yazma.
        Yanıtı yalnızca geçerli JSON olarak ver, başka hiçbir metin ekleme.
        """;

    private static string BuildUserPrompt(string categoryPath, string difficultyName, int difficultyRank, int count, string? topic)
    {
        var level = difficultyRank switch
        {
            1 => "temel bilgi ve doğrudan hatırlama gerektiren",
            2 => "kavramayı ve bir-iki adımlı akıl yürütmeyi gerektiren",
            _ => "çok adımlı akıl yürütme, yorum veya ayrıntılı bilgi gerektiren"
        };
        var topicLine = topic is null ? "" : $"\nKonu odağı: {topic}";

        return $$"""
            Kategori: {{categoryPath}}
            Zorluk: {{difficultyName}} ({{level}} sorular){{topicLine}}
            Adet: {{count}}

            Kurallar:
            - Her soruda A, B, C, D, E olmak üzere 5 şık ve yalnızca 1 doğru cevap olsun.
            - Şıklar birbirinden farklı, makul ve kısa olsun; "Hepsi", "Hiçbiri", "A ve B" gibi şıklar kullanma.
            - Doğru cevabın harfi sorular arasında dengeli dağılsın.
            - Görsel, tablo veya grafik gerektiren soru yazma.
            - Açıklama, doğru cevabın neden doğru olduğunu 1-3 cümleyle anlatsın.
            - Türkçe yazım ve noktalama kurallarına uy. Soru metni en fazla 1500, her şık en fazla 300 karakter olsun.
            - Sorular birbirini tekrar etmesin.

            Yanıt biçimi (yalnızca bu JSON):
            {"questions":[{"text":"...","options":{"A":"...","B":"...","C":"...","D":"...","E":"..."},"correctOption":"A","explanation":"..."}]}
            """;
    }

    private static string? CleanTopic(string? topic)
    {
        if (string.IsNullOrWhiteSpace(topic)) return null;
        var cleaned = WhitespaceRegex().Replace(topic, " ").Replace("\"", "'").Trim();
        return cleaned.Length == 0 ? null : cleaned;
    }

    internal static string? DescribeParseFailure(IReadOnlyList<GeneratedQuestion>? items, string? finishReason) => items switch
    {
        null when string.Equals(finishReason, "length", StringComparison.OrdinalIgnoreCase)
            => "Yanıt yarıda kesildi (model çıktı sınırına ulaştı); daha az soru isteyin.",
        null => "Yanıt beklenen JSON biçiminde değil.",
        { Count: 0 } => "Model hiç soru döndürmedi (boş liste veya tanınmayan alanlar).",
        _ => null
    };

    private static string Snippet(string? content) =>
        content is null ? "" : (content.Length > 600 ? content[..600] + "…" : content).ReplaceLineEndings(" ");

    /// <summary>
    /// Accepts {"questions":[...]} (or another single array property), a bare array or a single question object,
    /// optionally wrapped in markdown fences or extra text. Options may be an object (A–E) or an array of 5 strings.
    /// Malformed items are skipped instead of failing the whole answer. Returns null when no JSON can be read.
    /// </summary>
    internal static IReadOnlyList<GeneratedQuestion>? Parse(string? content)
    {
        if (string.IsNullOrWhiteSpace(content)) return null;
        var start = content.IndexOfAny(['{', '[']);
        var end = Math.Max(content.LastIndexOf('}'), content.LastIndexOf(']'));
        if (start < 0 || end <= start) return null;

        JsonNode? root;
        try
        {
            root = JsonNode.Parse(content[start..(end + 1)], documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true });
        }
        catch (JsonException)
        {
            return null;
        }

        var array = root switch
        {
            JsonArray a => a,
            JsonObject o when o.Any(p => p.Key.Equals("questions", StringComparison.OrdinalIgnoreCase))
                => o.First(p => p.Key.Equals("questions", StringComparison.OrdinalIgnoreCase)).Value as JsonArray,
            JsonObject o when o.ContainsKey("text") || o.ContainsKey("Text") => new JsonArray(o.DeepClone()),
            JsonObject o => o.Select(p => p.Value).OfType<JsonArray>().FirstOrDefault(),
            _ => null
        };
        if (array is null) return [];

        var result = new List<GeneratedQuestion>(array.Count);
        foreach (var node in array.OfType<JsonObject>())
        {
            try
            {
                var item = (JsonObject)node.DeepClone();
                var optionsKey = item.Select(p => p.Key).FirstOrDefault(k => k.Equals("options", StringComparison.OrdinalIgnoreCase));
                if (optionsKey is not null && item[optionsKey] is JsonArray opts)
                {
                    var map = new JsonObject();
                    for (var i = 0; i < Math.Min(opts.Count, 5); i++)
                        map[((char)('A' + i)).ToString()] = opts[i]?.DeepClone();
                    item[optionsKey] = map;
                }
                if (item.Deserialize<GeneratedQuestion>(JsonOptions) is { } q)
                    result.Add(q);
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException)
            {
                // Skip this item; the rest may still be usable.
            }
        }
        return result;
    }

    /// <summary>
    /// Models favour certain letters for the correct answer, so options are shuffled server-side
    /// unless an option refers to other options by letter.
    /// </summary>
    internal static QuestionImportItem ToImportItem(GeneratedQuestion q, int categoryId, byte difficultyId)
    {
        var o = q.Options;
        var options = new[] { o?.A, o?.B, o?.C, o?.D, o?.E };
        var correct = q.CorrectOption?.Trim().ToUpperInvariant();
        var correctIndex = correct is { Length: 1 } ? correct[0] - 'A' : -1;

        if (correctIndex is >= 0 and < 5 && options.All(x => !string.IsNullOrWhiteSpace(x) && !LetterReferenceRegex().IsMatch(x!)))
        {
            var order = Enumerable.Range(0, 5).ToArray();
            Random.Shared.Shuffle(order);
            options = order.Select(i => options[i]).ToArray();
            correct = ((char)('A' + Array.IndexOf(order, correctIndex))).ToString();
        }

        return new QuestionImportItem(null, categoryId, null, difficultyId, q.Text,
            new QuestionImportOptions(options[0], options[1], options[2], options[3], options[4]), correct, q.Explanation);
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    [GeneratedRegex(@"\b[A-E]\s*(ve|veya|,)\s*[A-E]\b|\b(hepsi|hiçbiri)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LetterReferenceRegex();

    internal sealed class GeneratedQuestion
    {
        public string? Text { get; set; }
        public GeneratedOptions? Options { get; set; }
        public string? CorrectOption { get; set; }
        public string? Explanation { get; set; }
    }

    internal sealed class GeneratedOptions
    {
        public string? A { get; set; }
        public string? B { get; set; }
        public string? C { get; set; }
        public string? D { get; set; }
        public string? E { get; set; }
    }
}
