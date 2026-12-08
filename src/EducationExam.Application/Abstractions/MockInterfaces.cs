namespace EducationExam.Application.Abstractions;

public sealed class MockTemplate
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public short DurationMinutes { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public List<MockTemplateSection> Sections { get; set; } = [];
}

public sealed class MockTemplateSection
{
    public byte SortOrder { get; set; }
    public string Name { get; set; } = string.Empty;
    public int CategoryId { get; set; }
    public byte QuestionCount { get; set; }
}

public interface IMockTemplateRepository
{
    Task<IReadOnlyList<MockTemplate>> GetAllAsync(bool activeOnly, CancellationToken ct);
    Task<MockTemplate?> GetAsync(int id, CancellationToken ct);

    /// <summary>Returns null when another template has the same name.</summary>
    Task<int?> CreateAsync(MockTemplate template, CancellationToken ct);

    /// <summary>Replaces the header and all sections. Returns false when another template has the same name.</summary>
    Task<bool> UpdateAsync(MockTemplate template, CancellationToken ct);

    /// <summary>Deletes the template, or only deactivates it when exams reference it (history keeps its link).</summary>
    Task<bool> DeleteOrDeactivateAsync(int id, DateTime now, CancellationToken ct);
}
