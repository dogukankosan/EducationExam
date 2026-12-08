using System.Net.Http.Json;
using System.Text;
using System.Threading.Channels;

namespace EducationExam.Web.Logging;

/// <summary>
/// Sends the Web server's own warnings/errors to the API (POST api/client-logs → dbo.Logs).
/// Non-blocking: entries go to a bounded queue; if the API cannot be reached they are appended to {app}/Logs/web-*.txt.
/// </summary>
public static class ApiLogging
{
    public const string ClientName = "api-logs";

    public static WebApplicationBuilder AddApiLogging(this WebApplicationBuilder builder)
    {
        var queue = new ApiLogQueue();
        builder.Services.AddSingleton(queue);
        builder.Logging.AddProvider(new ApiLoggerProvider(queue));
        builder.Services.AddHttpClient(ClientName, c =>
        {
            c.BaseAddress = new Uri(builder.Configuration["Api:BaseUrl"]!.TrimEnd('/') + "/");
            c.DefaultRequestHeaders.Add("X-Api-Key", builder.Configuration["Api:Key"]);
            c.Timeout = TimeSpan.FromSeconds(10);
        });
        builder.Services.AddHostedService<ApiLogSender>();
        return builder;
    }
}

public sealed record WebLogEntry(string Level, string Message, string? Stack, DateTimeOffset At);

public sealed class ApiLogQueue
{
    private readonly Channel<WebLogEntry> _channel = Channel.CreateBounded<WebLogEntry>(
        new BoundedChannelOptions(1000) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });

    public void Add(WebLogEntry entry) => _channel.Writer.TryWrite(entry);
    public ChannelReader<WebLogEntry> Reader => _channel.Reader;
}

public sealed class ApiLoggerProvider(ApiLogQueue queue) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) =>
        // Never report the sender's own HTTP traffic (would loop when the API is down).
        categoryName.StartsWith("System.Net.Http.HttpClient." + ApiLogging.ClientName, StringComparison.Ordinal)
        || categoryName == typeof(ApiLogSender).FullName
            ? Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance
            : new ApiLogger(categoryName, queue);

    public void Dispose() { }

    private sealed class ApiLogger(string category, ApiLogQueue queue) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning && logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            queue.Add(new WebLogEntry(
                logLevel == LogLevel.Warning ? "warning" : "error",
                $"[{category}] {formatter(state, exception)}",
                exception?.ToString(),
                DateTimeOffset.Now));
        }
    }
}

public sealed class ApiLogSender(ApiLogQueue queue, IHttpClientFactory httpClientFactory) : BackgroundService
{
    private const int BatchSize = 20;
    private static readonly string LogDir = Path.Combine(AppContext.BaseDirectory, "Logs");

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        PruneOldFiles();
        var batch = new List<WebLogEntry>(BatchSize);
        try
        {
            while (await queue.Reader.WaitToReadAsync(stoppingToken))
            {
                await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken); // let a burst collect into one request
                while (batch.Count < BatchSize && queue.Reader.TryRead(out var e))
                    batch.Add(e);
                await SendAsync(batch, stoppingToken);
                batch.Clear();
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutdown: keep whatever is still queued.
            while (queue.Reader.TryRead(out var e)) batch.Add(e);
            WriteToFile(batch);
        }
    }

    private async Task SendAsync(List<WebLogEntry> batch, CancellationToken ct)
    {
        try
        {
            var body = new
            {
                entries = batch.Select(e => new { source = "web", level = e.Level, message = e.Message, stack = e.Stack })
            };
            using var response = await httpClientFactory.CreateClient(ApiLogging.ClientName).PostAsJsonAsync("api/client-logs", body, ct);
            if (response.IsSuccessStatusCode) return;
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            // API unreachable: fall through to the file.
        }
        WriteToFile(batch);
    }

    private static void WriteToFile(List<WebLogEntry> batch)
    {
        if (batch.Count == 0) return;
        try
        {
            Directory.CreateDirectory(LogDir);
            var sb = new StringBuilder();
            foreach (var e in batch)
            {
                sb.Append(e.At.ToString("yyyy-MM-dd HH:mm:ss.fff zzz")).Append(" [").Append(e.Level.ToUpperInvariant()).Append("] ").AppendLine(e.Message);
                if (e.Stack is not null) sb.AppendLine(e.Stack);
            }
            File.AppendAllText(Path.Combine(LogDir, $"web-{DateTime.Now:yyyyMMdd}.txt"), sb.ToString());
        }
        catch
        {
            // Nowhere left to log; never crash the site over it.
        }
    }

    private static void PruneOldFiles()
    {
        try
        {
            if (!Directory.Exists(LogDir)) return;
            foreach (var f in Directory.EnumerateFiles(LogDir, "web-*.txt"))
                if (File.GetLastWriteTime(f) < DateTime.Now.AddDays(-30))
                    File.Delete(f);
        }
        catch
        {
            // ignore
        }
    }
}
