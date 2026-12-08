using Serilog;
using Serilog.Configuration;

namespace EducationExam.Api.Logging;

/// <summary>
/// Logs go to SQL Server (dbo.Logs). If the database write fails, events fall back to rolling files in {app}/Logs.
/// </summary>
public static class SerilogSetup
{
    private const string OutputTemplate =
        "{LogTime:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {CorrelationId} {Message:lj}{NewLine}{Exception}";

    private static string FallbackLogPath => Path.Combine(AppContext.BaseDirectory, "Logs", "log-.txt");

    /// <summary>Logger used before the host is built (startup failures only).</summary>
    public static Serilog.Core.Logger CreateBootstrapLogger() =>
        new LoggerConfiguration()
            .MinimumLevel.Information()
            .Enrich.With<TurkeyTimeEnricher>()
            .WriteTo.Console()
            .WriteTo.File(FallbackLogPath, rollingInterval: RollingInterval.Day, outputTemplate: OutputTemplate)
            .CreateLogger();

    public static void Configure(LoggerConfiguration logger, IConfiguration configuration, IHostEnvironment environment)
    {
        var connectionString = configuration.GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("Connection string 'Default' is not configured (appsettings.Production.json on the server, user-secrets in development).");

        logger
            .ReadFrom.Configuration(configuration) // minimum levels only (Serilog:MinimumLevel)
            .Enrich.FromLogContext()
            .Enrich.With<TurkeyTimeEnricher>()
            .WriteTo.Sink(
                new SqlServerLogSink(connectionString, configuration["Logging:SqlTableName"] ?? "dbo.Logs", CreateFileLogger()),
                new BatchingOptions
                {
                    BatchSizeLimit = 100,
                    BufferingTimeLimit = TimeSpan.FromSeconds(2),
                    QueueLimit = 10_000,
                    EagerlyEmitFirstEvent = true
                });

        if (environment.IsDevelopment())
            logger.WriteTo.Console(outputTemplate: OutputTemplate);
    }

    private static Serilog.Core.Logger CreateFileLogger() =>
        new LoggerConfiguration()
            .MinimumLevel.Verbose() // filtering already done by the main pipeline
            .Enrich.With<TurkeyTimeEnricher>()
            .WriteTo.File(
                FallbackLogPath,
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 30,
                fileSizeLimitBytes: 50 * 1024 * 1024,
                rollOnFileSizeLimit: true,
                outputTemplate: OutputTemplate)
            .CreateLogger();
}
