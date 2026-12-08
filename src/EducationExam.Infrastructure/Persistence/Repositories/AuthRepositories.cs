using Dapper;
using EducationExam.Application.Abstractions;
using EducationExam.Domain.Entities;

namespace EducationExam.Infrastructure.Persistence.Repositories;

public sealed class UserRepository(ISqlConnectionFactory db) : IUserRepository
{
    private const string Columns =
        "Id, UserName, FullName, PasswordHash, Role, IsActive, MustChangePassword, Theme, SecurityStamp, " +
        "FailedLoginCount, LockoutEnd, LastLoginAt, CreatedAt, UpdatedAt";

    public async Task<User?> GetByIdAsync(int id, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        return await c.QuerySingleOrDefaultAsync<User>(new CommandDefinition(
            $"SELECT {Columns} FROM dbo.Users WHERE Id = @id", new { id }, cancellationToken: ct));
    }

    public async Task<User?> GetByUserNameAsync(string userName, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        return await c.QuerySingleOrDefaultAsync<User>(new CommandDefinition(
            $"SELECT {Columns} FROM dbo.Users WHERE UserName = @userName",
            new { userName = SqlParams.Varchar(userName, 50) }, cancellationToken: ct));
    }

    public async Task<(bool IsActive, Guid SecurityStamp)?> GetSessionInfoAsync(int id, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        var row = await c.QuerySingleOrDefaultAsync<SessionRow>(new CommandDefinition(
            "SELECT IsActive, SecurityStamp FROM dbo.Users WHERE Id = @id", new { id }, cancellationToken: ct));
        return row is null ? null : (row.IsActive, row.SecurityStamp);
    }

    private sealed class SessionRow
    {
        public bool IsActive { get; set; }
        public Guid SecurityStamp { get; set; }
    }

    public async Task RecordFailedLoginAsync(int id, short failedCount, DateTime? lockoutEnd, DateTime now, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        await c.ExecuteAsync(new CommandDefinition(
            """
            UPDATE dbo.Users
            SET FailedLoginCount = @failedCount,
                LockoutEnd = COALESCE(@lockoutEnd, LockoutEnd)
            WHERE Id = @id
            """,
            new { id, failedCount, lockoutEnd }, cancellationToken: ct));
    }

    public async Task RecordSuccessfulLoginAsync(int id, DateTime now, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        await c.ExecuteAsync(new CommandDefinition(
            "UPDATE dbo.Users SET FailedLoginCount = 0, LockoutEnd = NULL, LastLoginAt = @now WHERE Id = @id",
            new { id, now }, cancellationToken: ct));
    }

    public async Task UpdatePasswordAsync(int id, string passwordHash, DateTime now, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        await c.ExecuteAsync(new CommandDefinition(
            """
            UPDATE dbo.Users
            SET PasswordHash = @passwordHash, MustChangePassword = 0, SecurityStamp = NEWID(), UpdatedAt = @now
            WHERE Id = @id
            """,
            new { id, passwordHash = SqlParams.Varchar(passwordHash, 256), now }, cancellationToken: ct));
    }
}

public sealed class RefreshTokenRepository(ISqlConnectionFactory db) : IRefreshTokenRepository
{
    public async Task<RefreshToken?> GetByHashAsync(byte[] tokenHash, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        return await c.QuerySingleOrDefaultAsync<RefreshToken>(new CommandDefinition(
            """
            SELECT Id, UserId, TokenHash, ExpiresAt, CreatedAt, CreatedByIp, RevokedAt, ReplacedByTokenId
            FROM dbo.RefreshTokens WHERE TokenHash = @tokenHash
            """,
            new { tokenHash }, cancellationToken: ct));
    }

    public async Task<long> AddAsync(RefreshToken token, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        return await c.ExecuteScalarAsync<long>(new CommandDefinition(InsertSql, ToParams(token), cancellationToken: ct));
    }

    public async Task<bool> RotateAsync(long oldTokenId, RefreshToken newToken, DateTime now, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        await using var tx = await c.BeginTransactionAsync(ct);

        var revoked = await c.ExecuteAsync(new CommandDefinition(
            "UPDATE dbo.RefreshTokens SET RevokedAt = @now WHERE Id = @oldTokenId AND RevokedAt IS NULL",
            new { oldTokenId, now }, tx, cancellationToken: ct));
        if (revoked == 0)
        {
            await tx.RollbackAsync(ct);
            return false;
        }

        var newId = await c.ExecuteScalarAsync<long>(new CommandDefinition(InsertSql, ToParams(newToken), tx, cancellationToken: ct));
        await c.ExecuteAsync(new CommandDefinition(
            "UPDATE dbo.RefreshTokens SET ReplacedByTokenId = @newId WHERE Id = @oldTokenId",
            new { newId, oldTokenId }, tx, cancellationToken: ct));

        await tx.CommitAsync(ct);
        return true;
    }

    public async Task RevokeAsync(long tokenId, DateTime now, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        await c.ExecuteAsync(new CommandDefinition(
            "UPDATE dbo.RefreshTokens SET RevokedAt = @now WHERE Id = @tokenId AND RevokedAt IS NULL",
            new { tokenId, now }, cancellationToken: ct));
    }

    public async Task RevokeAllForUserAsync(int userId, DateTime now, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        await c.ExecuteAsync(new CommandDefinition(
            "UPDATE dbo.RefreshTokens SET RevokedAt = @now WHERE UserId = @userId AND RevokedAt IS NULL",
            new { userId, now }, cancellationToken: ct));
    }

    private const string InsertSql =
        """
        INSERT INTO dbo.RefreshTokens (UserId, TokenHash, ExpiresAt, CreatedAt, CreatedByIp)
        OUTPUT INSERTED.Id
        VALUES (@UserId, @TokenHash, @ExpiresAt, @CreatedAt, @CreatedByIp)
        """;

    private static object ToParams(RefreshToken t) => new
    {
        t.UserId,
        t.TokenHash,
        t.ExpiresAt,
        t.CreatedAt,
        CreatedByIp = SqlParams.Varchar(t.CreatedByIp, 45)
    };
}

public sealed class ApiClientRepository(ISqlConnectionFactory db) : IApiClientRepository
{
    public async Task<IReadOnlyCollection<byte[]>> GetActiveKeyHashesAsync(CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        var rows = await c.QueryAsync<byte[]>(new CommandDefinition(
            "SELECT KeyHash FROM dbo.ApiClients WHERE IsActive = 1", cancellationToken: ct));
        return rows.AsList();
    }
}

internal static class SqlParams
{
    /// <summary>VARCHAR parameter: avoids NVARCHAR→VARCHAR implicit conversion (keeps index seeks).</summary>
    public static DbString Varchar(string? value, int length) =>
        new() { Value = value, IsAnsi = true, Length = length, IsFixedLength = false };
}
