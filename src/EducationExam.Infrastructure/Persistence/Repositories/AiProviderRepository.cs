using Dapper;
using EducationExam.Application.Abstractions;
using EducationExam.Domain.Entities;
using Microsoft.Data.SqlClient;

namespace EducationExam.Infrastructure.Persistence.Repositories;

public sealed class AiProviderRepository(ISqlConnectionFactory db) : IAiProviderRepository
{
    private const string Select =
        """
        SELECT Id, Name, ProviderType, Model, BaseUrl, ApiKeyEncrypted, SupportsImage, Priority, IsActive,
               LastUsedAt, LastError, LastErrorAt, CreatedAt, UpdatedAt
        FROM dbo.AiProviders
        """;

    public async Task<IReadOnlyList<AiProvider>> GetAllAsync(CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        return (await c.QueryAsync<AiProvider>(new CommandDefinition(Select + " ORDER BY Priority, Id", cancellationToken: ct))).AsList();
    }

    public async Task<AiProvider?> GetAsync(int id, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        return await c.QuerySingleOrDefaultAsync<AiProvider>(new CommandDefinition(Select + " WHERE Id = @id", new { id }, cancellationToken: ct));
    }

    public async Task<int?> CreateAsync(AiProvider p, CancellationToken ct)
    {
        const string sql =
            """
            INSERT INTO dbo.AiProviders (Name, ProviderType, Model, BaseUrl, ApiKeyEncrypted, SupportsImage, Priority, IsActive, CreatedAt)
            OUTPUT INSERTED.Id
            VALUES (@Name, @ProviderType, @Model, @BaseUrl, @ApiKeyEncrypted, 0, @Priority, @IsActive, @CreatedAt);
            """;
        await using var c = await db.OpenAsync(ct);
        try
        {
            return await c.ExecuteScalarAsync<int>(new CommandDefinition(sql, Params(p), cancellationToken: ct));
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627)
        {
            return null;
        }
    }

    public async Task<bool> UpdateAsync(AiProvider p, CancellationToken ct)
    {
        const string sql =
            """
            UPDATE dbo.AiProviders
            SET Name = @Name, ProviderType = @ProviderType, Model = @Model, BaseUrl = @BaseUrl, ApiKeyEncrypted = @ApiKeyEncrypted,
                Priority = @Priority, IsActive = @IsActive, UpdatedAt = @UpdatedAt
            WHERE Id = @Id;
            """;
        await using var c = await db.OpenAsync(ct);
        try
        {
            await c.ExecuteAsync(new CommandDefinition(sql, Params(p), cancellationToken: ct));
            return true;
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627)
        {
            return false;
        }
    }

    public async Task<bool> IsUsedByQuestionsAsync(int id, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        return await c.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT CASE WHEN EXISTS (SELECT 1 FROM dbo.Questions WHERE AiProviderId = @id) THEN 1 ELSE 0 END", new { id }, cancellationToken: ct));
    }

    public async Task DeleteAsync(int id, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        await c.ExecuteAsync(new CommandDefinition("DELETE FROM dbo.AiProviders WHERE Id = @id", new { id }, cancellationToken: ct));
    }

    public async Task RecordSuccessAsync(int id, DateTime now, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        await c.ExecuteAsync(new CommandDefinition(
            "UPDATE dbo.AiProviders SET LastUsedAt = @now WHERE Id = @id", new { id, now }, cancellationToken: ct));
    }

    public async Task RecordFailureAsync(int id, string error, DateTime now, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        await c.ExecuteAsync(new CommandDefinition(
            "UPDATE dbo.AiProviders SET LastError = @error, LastErrorAt = @now WHERE Id = @id",
            new { id, error = error.Length > 500 ? error[..500] : error, now }, cancellationToken: ct));
    }

    private static object Params(AiProvider p) => new
    {
        p.Id, p.Name, ProviderType = (byte)p.ProviderType,
        Model = SqlParams.Varchar(p.Model, 100), BaseUrl = SqlParams.Varchar(p.BaseUrl, 300),
        p.ApiKeyEncrypted, p.Priority, p.IsActive, p.CreatedAt, p.UpdatedAt
    };
}
