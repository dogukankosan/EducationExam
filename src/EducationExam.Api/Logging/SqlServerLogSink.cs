using System.Data;
using EducationExam.Infrastructure.Time;
using Microsoft.Data.SqlClient;
using Serilog.Core;
using Serilog.Debugging;
using Serilog.Events;
using Serilog.Formatting.Json;

namespace EducationExam.Api.Logging;

/// <summary>
/// Batched sink that bulk-inserts into dbo.Logs. When the database write fails, the same batch is written
/// to the fallback sink (rolling file) and the database is skipped for <see cref="CircuitBreakDuration"/>
/// so logging never blocks requests on connection timeouts.
/// </summary>
public sealed class SqlServerLogSink : IBatchedLogEventSink, IDisposable
{
    private static readonly TimeSpan CircuitBreakDuration = TimeSpan.FromSeconds(30);

    private static readonly HashSet<string> ColumnProperties =
        ["CorrelationId", "UserId", "RequestPath", "ClientIp", TurkeyTimeEnricher.PropertyName];

    private readonly string _connectionString;
    private readonly string _tableName;
    private readonly Logger _fallback;
    private readonly JsonValueFormatter _jsonFormatter = new(typeTagName: null);
    private DateTimeOffset _skipDatabaseUntil = DateTimeOffset.MinValue;

    public SqlServerLogSink(string connectionString, string tableName, Logger fallback)
    {
        var builder = new SqlConnectionStringBuilder(connectionString) { ConnectTimeout = 5 };
        _connectionString = builder.ConnectionString;
        _tableName = tableName;
        _fallback = fallback;
    }

    public async Task EmitBatchAsync(IReadOnlyCollection<LogEvent> batch)
    {
        if (DateTimeOffset.UtcNow < _skipDatabaseUntil)
        {
            WriteToFallback(batch);
            return;
        }

        try
        {
            await using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();

            using var bulkCopy = new SqlBulkCopy(connection)
            {
                DestinationTableName = _tableName,
                BulkCopyTimeout = 10
            };
            var table = CreateTable(batch);
            foreach (DataColumn column in table.Columns)
                bulkCopy.ColumnMappings.Add(column.ColumnName, column.ColumnName);

            await bulkCopy.WriteToServerAsync(table);
        }
        catch (Exception ex)
        {
            _skipDatabaseUntil = DateTimeOffset.UtcNow.Add(CircuitBreakDuration);
            SelfLog.WriteLine("SQL log write failed, {0} events written to fallback file: {1}", batch.Count, ex);
            _fallback.Error(ex, "Database log write failed; {Count} events redirected to file", batch.Count);
            WriteToFallback(batch);
        }
    }

    public Task OnEmptyBatchAsync() => Task.CompletedTask;

    public void Dispose() => _fallback.Dispose();

    private void WriteToFallback(IEnumerable<LogEvent> batch)
    {
        foreach (var logEvent in batch)
            _fallback.Write(logEvent);
    }

    private DataTable CreateTable(IReadOnlyCollection<LogEvent> batch)
    {
        var table = new DataTable();
        table.Columns.Add("TimeStamp", typeof(DateTimeOffset));
        table.Columns.Add("Level", typeof(string));
        table.Columns.Add("Message", typeof(string));
        table.Columns.Add("MessageTemplate", typeof(string));
        table.Columns.Add("Exception", typeof(string));
        table.Columns.Add("Properties", typeof(string));
        table.Columns.Add("CorrelationId", typeof(string));
        table.Columns.Add("UserId", typeof(int));
        table.Columns.Add("RequestPath", typeof(string));
        table.Columns.Add("ClientIp", typeof(string));

        foreach (var e in batch)
        {
            table.Rows.Add(
                TimeZoneInfo.ConvertTime(e.Timestamp, TurkeyClock.Zone),
                e.Level.ToString(),
                e.RenderMessage(),
                e.MessageTemplate.Text,
                (object?)e.Exception?.ToString() ?? DBNull.Value,
                FormatProperties(e),
                (object?)Truncate(GetString(e, "CorrelationId"), 64) ?? DBNull.Value,
                (object?)GetInt(e, "UserId") ?? DBNull.Value,
                (object?)Truncate(GetString(e, "RequestPath"), 400) ?? DBNull.Value,
                (object?)Truncate(GetString(e, "ClientIp"), 45) ?? DBNull.Value);
        }

        return table;
    }

    private string? FormatProperties(LogEvent e)
    {
        var properties = e.Properties.Where(p => !ColumnProperties.Contains(p.Key)).ToList();
        if (properties.Count == 0)
            return null;

        using var writer = new StringWriter();
        writer.Write('{');
        var first = true;
        foreach (var (key, value) in properties)
        {
            if (!first) writer.Write(',');
            first = false;
            JsonValueFormatter.WriteQuotedJsonString(key, writer);
            writer.Write(':');
            _jsonFormatter.Format(value, writer);
        }
        writer.Write('}');
        return writer.ToString();
    }

    private static string? GetString(LogEvent e, string name) =>
        e.Properties.TryGetValue(name, out var value) && value is ScalarValue { Value: not null } scalar
            ? scalar.Value.ToString()
            : null;

    private static int? GetInt(LogEvent e, string name) =>
        e.Properties.TryGetValue(name, out var value) && value is ScalarValue { Value: { } raw }
            ? raw switch
            {
                int i => i,
                long l when l is >= int.MinValue and <= int.MaxValue => (int)l,
                string s when int.TryParse(s, out var parsed) => parsed,
                _ => null
            }
            : null;

    private static string? Truncate(string? value, int maxLength) =>
        value is null || value.Length <= maxLength ? value : value[..maxLength];
}
