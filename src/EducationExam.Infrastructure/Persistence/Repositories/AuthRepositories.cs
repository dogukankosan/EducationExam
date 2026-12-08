using Dapper;
using EducationExam.Application.Abstractions;
using EducationExam.Domain.Entities;
using EducationExam.Domain.Enums;
using Microsoft.Data.SqlClient;

namespace EducationExam.Infrastructure.Persistence.Repositories;

public sealed class UserRepository(ISqlConnectionFactory db) : IUserRepository
{
    private const string Columns =
        "Id, UserName, FullName, PasswordHash, Role, IsActive, MustChangePassword, Theme, AvatarPath, SecurityStamp, " +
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

    public async Task<(IReadOnlyList<User> Items, int Total)> SearchAsync(
        string? search, UserRole? role, bool? isActive, int page, int pageSize, CancellationToken ct)
    {
        const string where =
            """
            WHERE (@search IS NULL OR UserName LIKE @userNamePrefix ESCAPE '\' OR FullName LIKE @fullNameContains ESCAPE '\')
              AND (@role IS NULL OR Role = @role)
              AND (@isActive IS NULL OR IsActive = @isActive)
            """;

        var escaped = search is null ? null : SqlParams.EscapeLike(search);
        var args = new
        {
            search,
            userNamePrefix = SqlParams.Varchar(escaped is null ? null : escaped.ToLowerInvariant() + "%", 102),
            fullNameContains = escaped is null ? null : "%" + escaped + "%",
            role = (byte?)role,
            isActive,
            offset = (page - 1) * pageSize,
            pageSize
        };

        await using var c = await db.OpenAsync(ct);
        using var multi = await c.QueryMultipleAsync(new CommandDefinition(
            $"""
            SELECT COUNT(*) FROM dbo.Users {where} OPTION (RECOMPILE);
            SELECT {Columns} FROM dbo.Users {where}
            ORDER BY UserName OFFSET @offset ROWS FETCH NEXT @pageSize ROWS ONLY OPTION (RECOMPILE);
            """,
            args, cancellationToken: ct));

        var total = await multi.ReadSingleAsync<int>();
        var items = (await multi.ReadAsync<User>()).AsList();
        return (items, total);
    }

    public async Task<int?> CreateAsync(User user, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        try
        {
            return await c.ExecuteScalarAsync<int>(new CommandDefinition(
                """
                INSERT INTO dbo.Users (UserName, FullName, PasswordHash, Role, IsActive, MustChangePassword, Theme, CreatedAt)
                OUTPUT INSERTED.Id
                VALUES (@UserName, @FullName, @PasswordHash, @Role, @IsActive, @MustChangePassword, @Theme, @CreatedAt)
                """,
                new
                {
                    UserName = SqlParams.Varchar(user.UserName, 50),
                    user.FullName,
                    PasswordHash = SqlParams.Varchar(user.PasswordHash, 256),
                    Role = (byte)user.Role,
                    user.IsActive,
                    user.MustChangePassword,
                    Theme = (byte)user.Theme,
                    user.CreatedAt
                },
                cancellationToken: ct));
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627)
        {
            return null; // unique index UX_Users_UserName
        }
    }

    public async Task UpdateAsync(int id, string fullName, UserRole role, bool isActive, bool rotateSecurityStamp, DateTime now, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        await c.ExecuteAsync(new CommandDefinition(
            """
            UPDATE dbo.Users
            SET FullName = @fullName, Role = @role, IsActive = @isActive, UpdatedAt = @now,
                SecurityStamp = CASE WHEN @rotate = 1 THEN NEWID() ELSE SecurityStamp END
            WHERE Id = @id
            """,
            new { id, fullName, role = (byte)role, isActive, rotate = rotateSecurityStamp, now }, cancellationToken: ct));
    }

    public async Task ResetPasswordAsync(int id, string passwordHash, bool mustChangePassword, DateTime now, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        await c.ExecuteAsync(new CommandDefinition(
            """
            UPDATE dbo.Users
            SET PasswordHash = @passwordHash, MustChangePassword = @mustChangePassword, SecurityStamp = NEWID(),
                FailedLoginCount = 0, LockoutEnd = NULL, UpdatedAt = @now
            WHERE Id = @id
            """,
            new { id, passwordHash = SqlParams.Varchar(passwordHash, 256), mustChangePassword, now }, cancellationToken: ct));
    }

    public async Task UnlockAsync(int id, DateTime now, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        await c.ExecuteAsync(new CommandDefinition(
            "UPDATE dbo.Users SET FailedLoginCount = 0, LockoutEnd = NULL, UpdatedAt = @now WHERE Id = @id",
            new { id, now }, cancellationToken: ct));
    }

    public async Task UpdateAvatarPathAsync(int id, string? avatarPath, DateTime now, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        await c.ExecuteAsync(new CommandDefinition(
            "UPDATE dbo.Users SET AvatarPath = @avatarPath, UpdatedAt = @now WHERE Id = @id",
            new { id, avatarPath = SqlParams.Varchar(avatarPath, 200), now }, cancellationToken: ct));
    }

    public async Task UpdateThemeAsync(int id, ThemePreference theme, DateTime now, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        await c.ExecuteAsync(new CommandDefinition(
            "UPDATE dbo.Users SET Theme = @theme, UpdatedAt = @now WHERE Id = @id",
            new { id, theme = (byte)theme, now }, cancellationToken: ct));
    }

    public async Task<int> CountActiveAdminsAsync(int excludeUserId, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        return await c.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(*) FROM dbo.Users WHERE Role = @role AND IsActive = 1 AND Id <> @excludeUserId",
            new { role = (byte)UserRole.Admin, excludeUserId }, cancellationToken: ct));
    }

    private sealed class SessionRow
    {
        public bool IsActive { get; set; }
        public Guid SecurityStamp { get; set; }
    }

    public async Task<short?> RegisterLoginAttemptAsync(int id, DateTime now, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        // Atomic increment: parallel guesses each get a distinct attempt number (no lost updates).
        return await c.ExecuteScalarAsync<short?>(new CommandDefinition(
            """
            UPDATE dbo.Users
            SET FailedLoginCount = FailedLoginCount + 1
            OUTPUT INSERTED.FailedLoginCount
            WHERE Id = @id AND (LockoutEnd IS NULL OR LockoutEnd <= @now)
            """,
            new { id, now }, cancellationToken: ct));
    }

    public async Task LockOutAsync(int id, DateTime lockoutEnd, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        await c.ExecuteAsync(new CommandDefinition(
            "UPDATE dbo.Users SET FailedLoginCount = 0, LockoutEnd = @lockoutEnd WHERE Id = @id",
            new { id, lockoutEnd }, cancellationToken: ct));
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
    public async Task<IReadOnlyCollection<ApiClientKey>> GetActiveKeysAsync(CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        var rows = await c.QueryAsync<ApiClientKey>(new CommandDefinition(
            "SELECT KeyHash, IsTrustedProxy FROM dbo.ApiClients WHERE IsActive = 1", cancellationToken: ct));
        return rows.AsList();
    }
}

internal static class SqlParams
{
    /// <summary>VARCHAR parameter: avoids NVARCHAR→VARCHAR implicit conversion (keeps index seeks).</summary>
    public static DbString Varchar(string? value, int length) =>
        new() { Value = value, IsAnsi = true, Length = length, IsFixedLength = false };

    public static DbString Char(string? value) =>
        new() { Value = value, IsAnsi = true, Length = 1, IsFixedLength = true };

    /// <summary>Escapes LIKE wildcards (used with ESCAPE '\').</summary>
    public static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_").Replace("[", "\\[");
}
