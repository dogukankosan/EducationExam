using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using EducationExam.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace EducationExam.Infrastructure.Ai;

/// <summary>
/// POST {baseUrl}chat/completions with a Bearer key. Works for Gemini (OpenAI endpoint), Groq and OpenRouter.
/// Never throws for provider errors; returns a short, key-free error message instead.
/// </summary>
public sealed class OpenAiCompatibleChatClient(HttpClient http, ILogger<OpenAiCompatibleChatClient> logger) : IAiChatClient
{
    public async Task<AiChatResult> CompleteAsync(AiChatRequest request, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var (status, body) = await SendAsync(request, request.JsonMode, ct);

            // Some models reject response_format; retry once without it (the prompt still asks for JSON).
            if (status == HttpStatusCode.BadRequest && request.JsonMode && body.Contains("response_format", StringComparison.OrdinalIgnoreCase))
                (status, body) = await SendAsync(request, false, ct);

            if ((int)status is < 200 or > 299)
                return Fail(Describe(status, body, request.ApiKey), sw);

            var (content, finishReason) = ExtractContent(body);
            return content is null
                ? Fail("Sağlayıcı boş veya beklenmeyen bir yanıt döndürdü." + (finishReason is null ? "" : $" (finish_reason: {finishReason})"), sw)
                : new AiChatResult(true, content, null, sw.Elapsed, finishReason);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return Fail("Sağlayıcı zamanında yanıt vermedi (zaman aşımı).", sw);
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "AI request to {Host} failed", SafeHost(request.BaseUrl));
            return Fail("Sağlayıcıya bağlanılamadı.", sw);
        }
    }

    private async Task<(HttpStatusCode Status, string Body)> SendAsync(AiChatRequest r, bool jsonMode, CancellationToken ct)
    {
        var payload = new JsonObject
        {
            ["model"] = r.Model,
            ["temperature"] = r.Temperature,
            ["messages"] = new JsonArray
            {
                new JsonObject { ["role"] = "system", ["content"] = r.SystemPrompt },
                new JsonObject { ["role"] = "user", ["content"] = r.UserPrompt }
            }
        };
        if (jsonMode) payload["response_format"] = new JsonObject { ["type"] = "json_object" };

        using var msg = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(r.BaseUrl), "chat/completions"))
        {
            Content = JsonContent.Create(payload)
        };
        msg.Headers.Authorization = new AuthenticationHeaderValue("Bearer", r.ApiKey);
        // OpenRouter attribution headers (optional, harmless elsewhere).
        msg.Headers.TryAddWithoutValidation("X-Title", "EducationExam");

        using var resp = await http.SendAsync(msg, ct);
        return (resp.StatusCode, await resp.Content.ReadAsStringAsync(ct));
    }

    private static (string? Content, string? FinishReason) ExtractContent(string body)
    {
        try
        {
            var choice = JsonNode.Parse(body)?["choices"]?[0];
            var content = choice?["message"]?["content"];
            var finish = choice?["finish_reason"];
            return (
                content?.GetValueKind() == JsonValueKind.String ? content.GetValue<string>() : null,
                finish?.GetValueKind() == JsonValueKind.String ? finish.GetValue<string>() : null);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return (null, null);
        }
    }

    private static string Describe(HttpStatusCode status, string body, string apiKey)
    {
        var reason = status switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "API anahtarı geçersiz veya yetkisiz",
            HttpStatusCode.TooManyRequests => "Kota veya istek limiti doldu",
            HttpStatusCode.NotFound => "Model veya adres bulunamadı",
            HttpStatusCode.PaymentRequired => "Ücretli plan veya kredi gerekiyor",
            HttpStatusCode.BadRequest => "İstek reddedildi",
            _ when (int)status >= 500 => "Sağlayıcı tarafında hata",
            _ => "Beklenmeyen yanıt"
        };

        string? detail = null;
        try
        {
            var node = JsonNode.Parse(body);
            var error = node is JsonArray arr ? arr.FirstOrDefault()?["error"] : node?["error"];
            detail = error?.GetValueKind() == JsonValueKind.String ? error.GetValue<string>() : error?["message"]?.GetValue<string>();
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException) { }

        var message = $"{reason} (HTTP {(int)status})";
        if (!string.IsNullOrWhiteSpace(detail))
        {
            detail = detail.Replace(apiKey, "***", StringComparison.Ordinal).ReplaceLineEndings(" ");
            message += ": " + (detail.Length > 300 ? detail[..300] + "…" : detail);
        }
        return message;
    }

    private static AiChatResult Fail(string error, Stopwatch sw) => new(false, null, error, sw.Elapsed);

    private static string SafeHost(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host : "?";
}
