using System.Text;
using Dapper;
using EducationExam.Application.Abstractions;
using EducationExam.Domain.Entities;
using EducationExam.Domain.Enums;
using Microsoft.Data.SqlClient;

namespace EducationExam.Infrastructure.Persistence.Repositories;

public sealed class CategoryRepository(ISqlConnectionFactory db) : ICategoryRepository
{
    public async Task<IReadOnlyList<Category>> GetAllAsync(CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        return (await c.QueryAsync<Category>(new CommandDefinition(
            "SELECT Id, ParentId, Name, SortOrder, IsActive, CreatedAt, UpdatedAt FROM dbo.Categories",
            cancellationToken: ct))).AsList();
    }

    public async Task<IReadOnlyList<CategoryQuestionCount>> GetQuestionCountsAsync(CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        return (await c.QueryAsync<CategoryQuestionCount>(new CommandDefinition(
            """
            SELECT CategoryId, COUNT(*) AS Total, SUM(CASE WHEN Status = 2 THEN 1 ELSE 0 END) AS Published
            FROM dbo.Questions WHERE Status <> 3
            GROUP BY CategoryId
            """, cancellationToken: ct))).AsList();
    }

    public async Task<int?> CreateAsync(Category category, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        try
        {
            return await c.ExecuteScalarAsync<int>(new CommandDefinition(
                """
                INSERT INTO dbo.Categories (ParentId, Name, SortOrder, IsActive, CreatedAt)
                OUTPUT INSERTED.Id VALUES (@ParentId, @Name, @SortOrder, @IsActive, @CreatedAt)
                """, category, cancellationToken: ct));
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627)
        {
            return null;
        }
    }

    public async Task<bool> UpdateAsync(Category category, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        try
        {
            await c.ExecuteAsync(new CommandDefinition(
                """
                UPDATE dbo.Categories
                SET ParentId = @ParentId, Name = @Name, SortOrder = @SortOrder, IsActive = @IsActive, UpdatedAt = @UpdatedAt
                WHERE Id = @Id
                """, category, cancellationToken: ct));
            return true;
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627)
        {
            return false;
        }
    }

    public async Task<bool> HasChildrenAsync(int id, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        return await c.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.Categories WHERE ParentId = @id) THEN 1 ELSE 0 END AS BIT)",
            new { id }, cancellationToken: ct));
    }

    public async Task<bool> HasQuestionsAsync(int id, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        return await c.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.Questions WHERE CategoryId = @id) THEN 1 ELSE 0 END AS BIT)",
            new { id }, cancellationToken: ct));
    }

    public async Task<bool> IsUsedByMockTemplateAsync(int id, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        return await c.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.MockTemplateSections WHERE CategoryId = @id) THEN 1 ELSE 0 END AS BIT)",
            new { id }, cancellationToken: ct));
    }
    public async Task DeleteAsync(int id, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        await c.ExecuteAsync(new CommandDefinition("DELETE FROM dbo.Categories WHERE Id = @id", new { id }, cancellationToken: ct));
    }
}

public sealed class DifficultyRepository(ISqlConnectionFactory db) : IDifficultyRepository
{
    public async Task<IReadOnlyList<DifficultyLevel>> GetAllAsync(CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        return (await c.QueryAsync<DifficultyLevel>(new CommandDefinition(
            "SELECT Id, Name, Points, SortOrder FROM dbo.DifficultyLevels", cancellationToken: ct))).AsList();
    }

    public async Task<bool> UpdateAsync(byte id, string name, decimal points, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        return await c.ExecuteAsync(new CommandDefinition(
            "UPDATE dbo.DifficultyLevels SET Name = @name, Points = @points WHERE Id = @id",
            new { id, name, points }, cancellationToken: ct)) > 0;
    }
}

public sealed class QuestionRepository(ISqlConnectionFactory db) : IQuestionRepository
{
    private const string Columns =
        "q.Id, q.CategoryId, q.DifficultyId, q.Text, q.OptionA, q.OptionB, q.OptionC, q.OptionD, q.OptionE, q.CorrectOption, " +
        "q.Explanation, q.ImagePath, q.Status, q.Source, q.AiProviderId, q.CreatedByUserId, q.ApprovedByUserId, q.ApprovedAt, " +
        "q.CreatedAt, q.UpdatedAt";

    public async Task<(IReadOnlyList<QuestionListRow> Items, int Total)> SearchAsync(QuestionSearch s, CancellationToken ct)
    {
        // Only the filters actually used are added, so SQL Server gets a precise plan per shape.
        var where = new StringBuilder("WHERE 1 = 1");
        var p = new DynamicParameters();
        if (s.Status is { } status) { where.Append(" AND q.Status = @status"); p.Add("status", (byte)status); }
        if (s.CategoryIds is { Count: > 0 } ids) { where.Append(" AND q.CategoryId IN @categoryIds"); p.Add("categoryIds", ids); }
        if (s.DifficultyId is { } diff) { where.Append(" AND q.DifficultyId = @difficultyId"); p.Add("difficultyId", diff); }
        if (s.Source is { } source) { where.Append(" AND q.Source = @source"); p.Add("source", (byte)source); }
        if (s.Search is { } search)
        {
            where.Append(" AND q.Text LIKE @search ESCAPE '\\'");
            p.Add("search", "%" + SqlParams.EscapeLike(search) + "%");
        }
        p.Add("offset", (s.Page - 1) * s.PageSize);
        p.Add("pageSize", s.PageSize);

        await using var c = await db.OpenAsync(ct);
        using var multi = await c.QueryMultipleAsync(new CommandDefinition(
            $"""
            SELECT COUNT(*) FROM dbo.Questions q {where};
            SELECT q.Id, q.CategoryId, q.DifficultyId, LEFT(q.Text, 200) AS Text, q.Status, q.Source,
                   CAST(CASE WHEN q.ImagePath IS NULL THEN 0 ELSE 1 END AS BIT) AS HasImage, q.CreatedAt
            FROM dbo.Questions q {where}
            ORDER BY q.Id DESC OFFSET @offset ROWS FETCH NEXT @pageSize ROWS ONLY;
            """, p, cancellationToken: ct));

        var total = await multi.ReadSingleAsync<int>();
        var items = (await multi.ReadAsync<QuestionListRow>()).AsList();
        return (items, total);
    }

    public async Task<QuestionDetailRow?> GetAsync(int id, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        var rows = await c.QueryAsync<Question, string, string?, QuestionDetailRow>(new CommandDefinition(
            $"""
            SELECT {Columns}, cu.UserName AS CreatedBy, au.UserName AS ApprovedBy
            FROM dbo.Questions q
            JOIN dbo.Users cu ON cu.Id = q.CreatedByUserId
            LEFT JOIN dbo.Users au ON au.Id = q.ApprovedByUserId
            WHERE q.Id = @id
            """, new { id }, cancellationToken: ct),
            (q, createdBy, approvedBy) => new QuestionDetailRow(q, createdBy, approvedBy),
            splitOn: "CreatedBy,ApprovedBy");
        return rows.SingleOrDefault();
    }

    public async Task<Question?> GetEntityAsync(int id, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        return await c.QuerySingleOrDefaultAsync<Question>(new CommandDefinition(
            $"SELECT {Columns} FROM dbo.Questions q WHERE q.Id = @id", new { id }, cancellationToken: ct));
    }

    public async Task<IReadOnlyCollection<byte[]>> FindExistingTextHashesAsync(
        IReadOnlyCollection<byte[]> hashes, int? excludeId, CancellationToken ct)
    {
        if (hashes.Count == 0)
            return [];

        await using var c = await db.OpenAsync(ct);
        return (await c.QueryAsync<byte[]>(new CommandDefinition(
            """
            SELECT DISTINCT TextHash FROM dbo.Questions
            WHERE TextHash IN @hashes AND Status <> 3 AND (@excludeId IS NULL OR Id <> @excludeId)
            """, new { hashes, excludeId }, cancellationToken: ct))).AsList();
    }

    public async Task<int> CreateAsync(Question question, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        return await c.ExecuteScalarAsync<int>(new CommandDefinition(InsertSql, ToParams(question), cancellationToken: ct));
    }

    public async Task<int> CreateManyAsync(IReadOnlyList<Question> questions, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        var count = await c.ExecuteAsync(new CommandDefinition(
            InsertSql.Replace("OUTPUT INSERTED.Id", string.Empty), questions.Select(ToParams).ToList(), tx, cancellationToken: ct));
        await tx.CommitAsync(ct);
        return count;
    }

    public async Task UpdateAsync(Question q, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        await c.ExecuteAsync(new CommandDefinition(
            """
            UPDATE dbo.Questions
            SET CategoryId = @CategoryId, DifficultyId = @DifficultyId, Text = @Text,
                OptionA = @OptionA, OptionB = @OptionB, OptionC = @OptionC, OptionD = @OptionD, OptionE = @OptionE,
                CorrectOption = @CorrectOption, Explanation = @Explanation, UpdatedAt = @UpdatedAt
            WHERE Id = @Id
            """,
            new
            {
                q.Id, q.CategoryId, q.DifficultyId, q.Text, q.OptionA, q.OptionB, q.OptionC, q.OptionD, q.OptionE,
                CorrectOption = SqlParams.Char(q.CorrectOption), q.Explanation, q.UpdatedAt
            }, cancellationToken: ct));
    }

    public async Task<int> SetStatusAsync(IReadOnlyCollection<int> ids, QuestionStatus status, int userId, DateTime now, CancellationToken ct)
    {
        if (ids.Count == 0)
            return 0;

        await using var c = await db.OpenAsync(ct);
        return await c.ExecuteAsync(new CommandDefinition(
            """
            UPDATE dbo.Questions
            SET Status = @status, UpdatedAt = @now,
                ApprovedByUserId = CASE WHEN @status = 2 THEN @userId ELSE ApprovedByUserId END,
                ApprovedAt = CASE WHEN @status = 2 THEN @now ELSE ApprovedAt END
            WHERE Id IN @ids AND Status <> @status
            """, new { ids, status = (byte)status, userId, now }, cancellationToken: ct));
    }

    public async Task UpdateImagePathAsync(int id, string? imagePath, DateTime now, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        await c.ExecuteAsync(new CommandDefinition(
            "UPDATE dbo.Questions SET ImagePath = @imagePath, UpdatedAt = @now WHERE Id = @id",
            new { id, imagePath, now }, cancellationToken: ct));
    }

    public async Task<bool> IsUsedInExamsAsync(int id, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        return await c.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.ExamQuestions WHERE QuestionId = @id) THEN 1 ELSE 0 END AS BIT)",
            new { id }, cancellationToken: ct));
    }

    public async Task DeleteAsync(int id, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        await c.ExecuteAsync(new CommandDefinition("DELETE FROM dbo.Questions WHERE Id = @id", new { id }, cancellationToken: ct));
    }

    private const string InsertSql =
        """
        INSERT INTO dbo.Questions
            (CategoryId, DifficultyId, Text, OptionA, OptionB, OptionC, OptionD, OptionE, CorrectOption, Explanation,
             ImagePath, Status, Source, AiProviderId, CreatedByUserId, ApprovedByUserId, ApprovedAt, CreatedAt)
        OUTPUT INSERTED.Id
        VALUES
            (@CategoryId, @DifficultyId, @Text, @OptionA, @OptionB, @OptionC, @OptionD, @OptionE, @CorrectOption, @Explanation,
             @ImagePath, @Status, @Source, @AiProviderId, @CreatedByUserId, @ApprovedByUserId, @ApprovedAt, @CreatedAt)
        """;

    private static object ToParams(Question q) => new
    {
        q.CategoryId, q.DifficultyId, q.Text, q.OptionA, q.OptionB, q.OptionC, q.OptionD, q.OptionE,
        CorrectOption = SqlParams.Char(q.CorrectOption), q.Explanation, q.ImagePath,
        Status = (byte)q.Status, Source = (byte)q.Source, q.AiProviderId,
        q.CreatedByUserId, q.ApprovedByUserId, q.ApprovedAt, q.CreatedAt
    };
}
