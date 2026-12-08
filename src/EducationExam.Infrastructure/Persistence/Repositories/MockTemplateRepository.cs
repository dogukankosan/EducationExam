using System.Data;
using Dapper;
using EducationExam.Application.Abstractions;
using Microsoft.Data.SqlClient;

namespace EducationExam.Infrastructure.Persistence.Repositories;

public sealed class MockTemplateRepository(ISqlConnectionFactory db) : IMockTemplateRepository
{
    private const string HeaderColumns = "Id, Name, Description, DurationMinutes, IsActive, CreatedAt, UpdatedAt";

    public async Task<IReadOnlyList<MockTemplate>> GetAllAsync(bool activeOnly, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        using var multi = await c.QueryMultipleAsync(new CommandDefinition(
            $"""
            SELECT {HeaderColumns} FROM dbo.MockTemplates WHERE (@activeOnly = 0 OR IsActive = 1) ORDER BY Name;
            SELECT s.TemplateId, s.SortOrder, s.Name, s.CategoryId, s.QuestionCount
            FROM dbo.MockTemplateSections s
            JOIN dbo.MockTemplates t ON t.Id = s.TemplateId
            WHERE (@activeOnly = 0 OR t.IsActive = 1)
            ORDER BY s.TemplateId, s.SortOrder;
            """, new { activeOnly }, cancellationToken: ct));
        var templates = (await multi.ReadAsync<MockTemplate>()).ToList();
        var sections = (await multi.ReadAsync<SectionRow>()).ToLookup(s => s.TemplateId);
        foreach (var t in templates)
            t.Sections = sections[t.Id].Select(ToSection).ToList();
        return templates;
    }

    public async Task<MockTemplate?> GetAsync(int id, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        using var multi = await c.QueryMultipleAsync(new CommandDefinition(
            $"""
            SELECT {HeaderColumns} FROM dbo.MockTemplates WHERE Id = @id;
            SELECT TemplateId, SortOrder, Name, CategoryId, QuestionCount FROM dbo.MockTemplateSections WHERE TemplateId = @id ORDER BY SortOrder;
            """, new { id }, cancellationToken: ct));
        var template = await multi.ReadSingleOrDefaultAsync<MockTemplate>();
        if (template is not null)
            template.Sections = (await multi.ReadAsync<SectionRow>()).Select(ToSection).ToList();
        return template;
    }

    public async Task<int?> CreateAsync(MockTemplate template, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        try
        {
            var id = await c.ExecuteScalarAsync<int>(new CommandDefinition(
                """
                INSERT INTO dbo.MockTemplates (Name, Description, DurationMinutes, IsActive, CreatedAt)
                OUTPUT INSERTED.Id VALUES (@Name, @Description, @DurationMinutes, @IsActive, @CreatedAt)
                """, template, tx, cancellationToken: ct));
            await InsertSectionsAsync(c, tx, id, template.Sections, ct);
            await tx.CommitAsync(ct);
            return id;
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627)
        {
            await tx.RollbackAsync(ct);
            return null;
        }
    }

    public async Task<bool> UpdateAsync(MockTemplate template, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        try
        {
            await c.ExecuteAsync(new CommandDefinition(
                """
                UPDATE dbo.MockTemplates
                SET Name = @Name, Description = @Description, DurationMinutes = @DurationMinutes, IsActive = @IsActive, UpdatedAt = @UpdatedAt
                WHERE Id = @Id;
                DELETE FROM dbo.MockTemplateSections WHERE TemplateId = @Id;
                """, template, tx, cancellationToken: ct));
            await InsertSectionsAsync(c, tx, template.Id, template.Sections, ct);
            await tx.CommitAsync(ct);
            return true;
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627)
        {
            await tx.RollbackAsync(ct);
            return false;
        }
    }

    public async Task<bool> DeleteOrDeactivateAsync(int id, DateTime now, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        return await c.ExecuteScalarAsync<bool>(new CommandDefinition(
            """
            IF EXISTS (SELECT 1 FROM dbo.Exams WHERE MockTemplateId = @id)
            BEGIN
                UPDATE dbo.MockTemplates SET IsActive = 0, UpdatedAt = @now WHERE Id = @id;
                SELECT CAST(0 AS BIT);
            END
            ELSE
            BEGIN
                DELETE FROM dbo.MockTemplates WHERE Id = @id;
                SELECT CAST(1 AS BIT);
            END
            """, new { id, now }, cancellationToken: ct));
    }

    private static Task InsertSectionsAsync(IDbConnection c, IDbTransaction tx, int templateId, IEnumerable<MockTemplateSection> sections, CancellationToken ct) =>
        c.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO dbo.MockTemplateSections (TemplateId, SortOrder, Name, CategoryId, QuestionCount)
            VALUES (@TemplateId, @SortOrder, @Name, @CategoryId, @QuestionCount)
            """,
            sections.Select(s => new { TemplateId = templateId, s.SortOrder, s.Name, s.CategoryId, s.QuestionCount }),
            tx, cancellationToken: ct));

    private static MockTemplateSection ToSection(SectionRow r) =>
        new() { SortOrder = r.SortOrder, Name = r.Name, CategoryId = r.CategoryId, QuestionCount = r.QuestionCount };

    private sealed class SectionRow
    {
        public int TemplateId { get; set; }
        public byte SortOrder { get; set; }
        public string Name { get; set; } = string.Empty;
        public int CategoryId { get; set; }
        public byte QuestionCount { get; set; }
    }
}
