using EducationExam.Domain.Enums;

namespace EducationExam.Domain.Entities;

public sealed class AiProvider
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public AiProviderType ProviderType { get; set; }
    public string Model { get; set; } = string.Empty;
    public string? BaseUrl { get; set; }
    public string? ApiKeyEncrypted { get; set; }
    public bool SupportsImage { get; set; }
    public int Priority { get; set; }
    public bool IsActive { get; set; }
    public DateTime? LastUsedAt { get; set; }
    public string? LastError { get; set; }
    public DateTime? LastErrorAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}