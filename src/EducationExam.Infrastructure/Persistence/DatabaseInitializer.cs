using Dapper;
using DbUp;
using DbUp.Engine.Output;
using EducationExam.Application.Abstractions.Security;
using EducationExam.Application.Abstractions.Time;
using EducationExam.Domain.Enums;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace EducationExam.Infrastructure.Persistence;

/// <summary>
/// Creates the database (Turkish collation, RCSI), applies pending migrations and seeds the first admin.
/// </summary>
public sealed class DatabaseInitializer(
    ISqlConnectionFactory connectionFactory,
    IPasswordHasher passwordHasher,
    IClock clock,
    IConfiguration configuration,
    ILogger<DatabaseInitializer> logger)
{
    private const string Collation = "Turkish_100_CI_AS";

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await EnsureDatabaseAsync(cancellationToken);
            RunMigrations();
            await SeedAdminAsync(cancellationToken);
            await SeedWebApiClientAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogCritical(ex, "Database initialization failed");
            throw;
        }
    }

    private async Task EnsureDatabaseAsync(CancellationToken cancellationToken)
    {
        var builder = new SqlConnectionStringBuilder(connectionFactory.ConnectionString);
        var databaseName = builder.InitialCatalog;
        if (string.IsNullOrWhiteSpace(databaseName))
            throw new InvalidOperationException("Connection string must contain a database name.");

        builder.InitialCatalog = "master";
        await using var master = new SqlConnection(builder.ConnectionString);
        await master.OpenAsync(cancellationToken);

        var exists = await master.ExecuteScalarAsync<int?>(
            new CommandDefinition("SELECT database_id FROM sys.databases WHERE name = @name",
                new { name = databaseName }, cancellationToken: cancellationToken));
        if (exists is not null)
            return;

        var quoted = new SqlCommandBuilder().QuoteIdentifier(databaseName);
        await master.ExecuteAsync(new CommandDefinition(
            $"CREATE DATABASE {quoted} COLLATE {Collation}; " +
            $"ALTER DATABASE {quoted} SET READ_COMMITTED_SNAPSHOT ON; " +
            $"ALTER DATABASE {quoted} SET ALLOW_SNAPSHOT_ISOLATION ON;",
            cancellationToken: cancellationToken));

        logger.LogInformation("Database {Database} created", databaseName);
    }

    private void RunMigrations()
    {
        var upgrader = DeployChanges.To
            .SqlDatabase(connectionFactory.ConnectionString)
            .WithScriptsEmbeddedInAssembly(typeof(DatabaseInitializer).Assembly,
                name => name.Contains(".Migrations.", StringComparison.Ordinal))
            .WithTransactionPerScript()
            .LogTo(new DbUpLogger(logger))
            .Build();

        if (!upgrader.IsUpgradeRequired())
            return;

        var result = upgrader.PerformUpgrade();
        if (!result.Successful)
            throw new InvalidOperationException($"Migration failed: {result.ErrorScript?.Name}", result.Error);
    }

    private async Task SeedAdminAsync(CancellationToken cancellationToken)
    {
        await using var connection = await connectionFactory.OpenAsync(cancellationToken);

        var adminExists = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.Users WHERE Role = @role) THEN 1 ELSE 0 END AS BIT)",
            new { role = (byte)UserRole.Admin }, cancellationToken: cancellationToken));
        if (adminExists)
            return;

        var userName = configuration["Seed:AdminUserName"];
        var password = configuration["Seed:AdminPassword"];
        if (string.IsNullOrWhiteSpace(userName) || string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning("No admin user exists and Seed:AdminUserName / Seed:AdminPassword are not configured");
            return;
        }

        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO dbo.Users (UserName, FullName, PasswordHash, Role, CreatedAt)
            VALUES (@userName, @fullName, @passwordHash, @role, @createdAt)
            """,
            new
            {
                userName = new DbString { Value = userName.Trim().ToLowerInvariant(), IsAnsi = true, Length = 50 },
                fullName = "Yönetici",
                passwordHash = passwordHasher.Hash(password),
                role = (byte)UserRole.Admin,
                createdAt = clock.Now
            },
            cancellationToken: cancellationToken));

        logger.LogInformation("Initial admin user {UserName} created", userName);
    }

    private async Task SeedWebApiClientAsync(CancellationToken cancellationToken)
    {
        var rawKey = configuration["Seed:WebApiKey"];
        if (string.IsNullOrWhiteSpace(rawKey))
        {
            logger.LogWarning("Seed:WebApiKey is not configured; web client API key not seeded");
            return;
        }

        var keyHash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(rawKey));
        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        var inserted = await connection.ExecuteAsync(new CommandDefinition(
            """
            IF NOT EXISTS (SELECT 1 FROM dbo.ApiClients WHERE Name = @name)
                INSERT INTO dbo.ApiClients (Name, KeyHash, IsTrustedProxy, CreatedAt) VALUES (@name, @keyHash, 1, @createdAt)
            """,
            new { name = "Web", keyHash, createdAt = clock.Now }, cancellationToken: cancellationToken));

        if (inserted > 0)
            logger.LogInformation("Web API client seeded");
    }

    private sealed class DbUpLogger(ILogger logger) : IUpgradeLog
    {
        public void LogTrace(string format, params object[] args) => logger.LogTrace(format, args);
        public void LogDebug(string format, params object[] args) => logger.LogDebug(format, args);
        public void LogInformation(string format, params object[] args) => logger.LogInformation(format, args);
        public void LogWarning(string format, params object[] args) => logger.LogWarning(format, args);
        public void LogError(string format, params object[] args) => logger.LogError(format, args);
        public void LogError(Exception ex, string format, params object[] args) => logger.LogError(ex, format, args);
    }
}
