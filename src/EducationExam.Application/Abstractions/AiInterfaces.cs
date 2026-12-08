using EducationExam.Domain.Entities;

namespace EducationExam.Application.Abstractions;

public interface IAiProviderRepository
{
    Task<IReadOnlyList<AiProvider>> GetAllAsync(CancellationToken ct);
    Task<AiProvider?> GetAsync(int id, CancellationToken ct);

    /// <summary>Returns null when the name is already taken.</summary>
    Task<int?> CreateAsync(AiProvider provider, CancellationToken ct);

    /// <summary>Returns false when the name is already taken.</summary>
    Task<bool> UpdateAsync(AiProvider provider, CancellationToken ct);

    Task<bool> IsUsedByQuestionsAsync(int id, CancellationToken ct);
    Task DeleteAsync(int id, CancellationToken ct);
    Task RecordSuccessAsync(int id, DateTime now, CancellationToken ct);
    Task RecordFailureAsync(int id, string error, DateTime now, CancellationToken ct);
}

public sealed record AiChatRequest(
    string BaseUrl, string ApiKey, string Model, string SystemPrompt, string UserPrompt, bool JsonMode, double Temperature);

/// <summary>Error is a short, key-free message safe to store and show to admins.</summary>
public sealed record AiChatResult(bool Success, string? Content, string? Error, TimeSpan Elapsed);

/// <summary>OpenAI-compatible chat completions client (Gemini, Groq, OpenRouter, Mistral, Cerebras).</summary>
public interface IAiChatClient
{
    Task<AiChatResult> CompleteAsync(AiChatRequest request, CancellationToken ct);
}
