using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace Sunmeat.Pulse;

/// <summary>SQLite database settings. Schema creation and retention are opt-in.</summary>
public sealed class PulseSqliteOptions
{
    /// <summary>SQL identifier of the log table.</summary>
    public string Table { get; set; } = "pulse_events";
    /// <summary>Creates the table and a timestamp index if missing.</summary>
    public bool CreateTable { get; set; }
    /// <summary>Optional maximum age of stored events in days.</summary>
    public int? RetentionDays { get; set; }
    /// <summary>Provider timeout in seconds.</summary>
    public int TimeoutSeconds { get; set; } = 5;

    internal PulseSqliteOptions Freeze() => (PulseSqliteOptions)MemberwiseClone();
}

/// <summary>Registers a transactional SQLite destination.</summary>
public static class PulseSqliteExtensions
{
    /// <summary>Logs to a SQLite file. Explicitly enable schema creation for a new database.</summary>
    public static PulseSinkOptions SQLite(this PulseDestinations destinations, string file,
        Action<PulseSqliteOptions>? configure = null, Action<PulseSinkOptions>? delivery = null)
    {
        ArgumentNullException.ThrowIfNull(destinations);
        ArgumentException.ThrowIfNullOrWhiteSpace(file);
        var options = new PulseSqliteOptions();
        configure?.Invoke(options);
        var settings = options.Freeze();
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = file,
            Mode = settings.CreateTable ? SqliteOpenMode.ReadWriteCreate : SqliteOpenMode.ReadWrite,
            DefaultTimeout = settings.TimeoutSeconds,
            Pooling = true
        };
        return destinations.Sink("SQLite", () => new SqliteSink(builder.ConnectionString, settings), delivery);
    }
}

internal sealed partial class SqliteSink : IPulseSink
{
    private readonly string connectionString;
    private readonly PulseSqliteOptions settings;
    private readonly string table;
    private SqliteConnection? connection;
    private DateTimeOffset nextCleanup;

    [GeneratedRegex(@"\A[A-Za-z_][A-Za-z0-9_]{0,62}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Identifier();

    public SqliteSink(string connectionString, PulseSqliteOptions settings)
    {
        if (!Identifier().IsMatch(settings.Table) || settings.RetentionDays is < 1 or > 36_500 ||
            settings.TimeoutSeconds is < 1 or > 300)
            throw new ArgumentException("Invalid SQLite destination configuration.");
        this.connectionString = connectionString;
        this.settings = settings;
        table = "\"" + settings.Table + "\"";
    }

    public async ValueTask InitializeAsync(CancellationToken cancellationToken)
    {
        await using var candidate = NewConnection();
        await candidate.OpenAsync(cancellationToken).ConfigureAwait(false);
        if (settings.CreateTable)
        {
            using var command = candidate.CreateCommand();
            command.CommandText = $"""
                CREATE TABLE IF NOT EXISTS {table} (
                    id TEXT PRIMARY KEY, timestamp TEXT NOT NULL, level TEXT NOT NULL, message TEXT NOT NULL,
                    message_template TEXT NOT NULL, category TEXT, application TEXT, environment TEXT, machine_name TEXT,
                    process_id INTEGER NOT NULL, thread_id INTEGER NOT NULL, exception_type TEXT, exception_message TEXT,
                    stack_trace TEXT, trace_id TEXT, span_id TEXT, correlation_id TEXT, properties TEXT NOT NULL, event_json TEXT NOT NULL
                );
                CREATE INDEX IF NOT EXISTS "{settings.Table}_timestamp" ON {table} (timestamp);
                """;
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public ValueTask WriteAsync(PulseEvent logEvent, CancellationToken cancellationToken) => WriteBatchAsync([logEvent], cancellationToken);

    public async ValueTask WriteBatchAsync(IReadOnlyList<PulseEvent> events, CancellationToken cancellationToken)
    {
        try
        {
            if (connection is null)
            {
                connection = NewConnection();
                await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            }

            using var transaction = connection.BeginTransaction();
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = $"""
                INSERT INTO {table}(id,timestamp,level,message,message_template,category,application,environment,machine_name,
                    process_id,thread_id,exception_type,exception_message,stack_trace,trace_id,span_id,correlation_id,properties,event_json)
                VALUES ($id,$timestamp,$level,$message,$template,$category,$application,$environment,$machine,
                    $pid,$tid,$exType,$exMessage,$stack,$trace,$span,$correlation,$properties,$json)
                ON CONFLICT(id) DO NOTHING;
                """;
            string[] names = ["id", "timestamp", "level", "message", "template", "category", "application", "environment", "machine",
                "pid", "tid", "exType", "exMessage", "stack", "trace", "span", "correlation", "properties", "json"];
            foreach (var name in names)
                command.Parameters.AddWithValue("$" + name, DBNull.Value);
            command.Prepare();
            foreach (var item in events)
            {
                var json = PulseEventJson.Serialize(item);
                using var document = System.Text.Json.JsonDocument.Parse(json);
                object?[] values =
                [
                    item.Id.ToString("D"), item.Timestamp.UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
                    item.Level.ToString(), item.Message, item.MessageTemplate, item.Category, item.Application,
                    item.Environment, item.MachineName, item.ProcessId, item.ThreadId, item.Exception?.Type,
                    item.Exception?.Message, item.Exception?.StackTrace, item.TraceId, item.SpanId, item.CorrelationId,
                    document.RootElement.GetProperty("properties").GetRawText(), json
                ];
                for (var i = 0; i < values.Length; i++)
                    command.Parameters[i].Value = values[i] ?? DBNull.Value;
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            var now = DateTimeOffset.UtcNow;
            var cleanup = settings.RetentionDays is not null && now >= nextCleanup;
            if (cleanup)
            {
                using var delete = connection.CreateCommand();
                delete.Transaction = transaction;
                delete.CommandText = $"DELETE FROM {table} WHERE timestamp < $cutoff";
                delete.Parameters.AddWithValue("$cutoff", now.AddDays(-settings.RetentionDays!.Value).UtcDateTime.ToString("O", CultureInfo.InvariantCulture));
                await delete.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
            transaction.Commit();
            if (cleanup)
                nextCleanup = now.AddHours(1);
        }
        catch (SqliteException)
        {
            await DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private SqliteConnection NewConnection() => new(connectionString);

    public async ValueTask DisposeAsync()
    {
        if (connection is not null)
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            connection = null;
        }
    }
}
