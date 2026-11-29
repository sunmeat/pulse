using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Xml;

namespace Sunmeat.Pulse;

/// <summary>Formats recognized by file sinks and exports.</summary>
public enum PulseFileFormat
{
    /// <summary>Single-line human-readable records.</summary>
    Text,
    /// <summary>One structured JSON event per line.</summary>
    JsonLines,
    /// <summary>A JSON array of structured events.</summary>
    Json,
    /// <summary>An XML document.</summary>
    Xml,
    /// <summary>A YAML sequence of event mappings.</summary>
    Yaml,
    /// <summary>CSV with HTML-independent spreadsheet escaping.</summary>
    Csv,
    /// <summary>Tab-separated values.</summary>
    Tsv,
    /// <summary>Autonomous searchable HTML report.</summary>
    Html,
    /// <summary>A readable Markdown table.</summary>
    Markdown,
    /// <summary>A TOML document with event tables.</summary>
    Toml,
    /// <summary>A standard CBOR array of structured events.</summary>
    Cbor
}

/// <summary>Time boundaries for append-file rotation. All boundaries are UTC.</summary>
public enum RollingInterval
{
    /// <summary>Disables time-based rotation.</summary>
    None,
    /// <summary>Rotates hourly.</summary>
    Hour,
    /// <summary>Rotates daily.</summary>
    Day,
    /// <summary>Rotates weekly using ISO week numbering.</summary>
    Week,
    /// <summary>Rotates monthly.</summary>
    Month,
    /// <summary>Starts a new file when a destination is opened.</summary>
    Startup
}

/// <summary>Options for file rotation, retention, and document snapshots.</summary>
public sealed class PulseFileOptions
{
    /// <summary>Time boundary used for append-file rotation.</summary>
    public RollingInterval Rolling { get; set; }
    /// <summary>Maximum encoded segment size, including the header if present.</summary>
    public long? MaxFileSize { get; set; }
    /// <summary>Maximum count of this destination's retained segments, including the active file.</summary>
    public int? MaxFileCount { get; set; }
    /// <summary>Maximum total bytes retained, except for the active file.</summary>
    public long? MaxStorageBytes { get; set; }
    /// <summary>Maximum age in days of closed segments.</summary>
    public int? RetentionDays { get; set; }
    /// <summary>Gzip-compresses segments after rotation.</summary>
    public bool CompressArchives { get; set; }
    /// <summary>Includes the process ID in the file name.</summary>
    public bool UseProcessId { get; set; }
    /// <summary>Rotates before events that match this condition.</summary>
    public Func<PulseEvent, bool>? RollWhen { get; set; }
    /// <summary>Optional directory boundary. Symbolic-link paths are rejected inside this boundary.</summary>
    public string? AllowedDirectory { get; set; }
    /// <summary>Resource limits and language of document snapshots.</summary>
    public PulseExportOptions Export { get; set; } = new();

    internal PulseFileOptions Freeze() => (PulseFileOptions)MemberwiseClone();
}

/// <summary>Bounds and language for document exports.</summary>
public sealed record PulseExportOptions
{
    /// <summary>Maximum number of events materialized by an export.</summary>
    public int MaxEvents { get; init; } = 10_000;
    /// <summary>Maximum total characters read for an export.</summary>
    public long MaxInputCharacters { get; init; } = 16 * 1024 * 1024;
    /// <summary>Maximum characters in a single JSON Lines record.</summary>
    public int MaxLineCharacters { get; init; } = 1024 * 1024;
    /// <summary>Uses Ukrainian report labels.</summary>
    public bool Ukrainian { get; init; }

    internal void Validate()
    {
        if (MaxEvents is < 1 or > 1_000_000 || MaxInputCharacters < 1 ||
            MaxLineCharacters is < 1 or > 32 * 1024 * 1024)
            throw new ArgumentException("Invalid log export limits.");
    }
}

public static partial class Pulse
{
    /// <summary>Streams structured events from a UTF-8 JSON Lines file.</summary>
    public static IEnumerable<PulseEvent> Read(string path, int maxLineCharacters = 1024 * 1024)
    {
        ValidateLineLimit(maxLineCharacters);
        using var reader = PulseFiles.OpenReader(path);
        var line = new StringBuilder(Math.Min(512, maxLineCharacters));
        while (reader.Read() is var next && next != -1)
        {
            if (next == '\n')
            {
                if (line.Length != 0)
                {
                    var item = ParseLine(line);
                    if (item is not null)
                        yield return item;
                }
            }
            else
            {
                Append(line, (char)next, maxLineCharacters);
            }
        }
        if (ParseLine(line) is { } tail)
            yield return tail;
    }

    /// <summary>Asynchronously streams structured events from a UTF-8 JSON Lines file.</summary>
    public static async IAsyncEnumerable<PulseEvent> ReadAsync(string path,
        [EnumeratorCancellation] CancellationToken cancellationToken = default, int maxLineCharacters = 1024 * 1024)
    {
        await foreach (var item in ReadLines(path, maxLineCharacters, null, cancellationToken).ConfigureAwait(false))
            yield return item;
    }

    /// <summary>Exports a structured JSON Lines source to a supported format using atomic file replacement.</summary>
    public static Task ExportAsync(string source, string destination, PulseExportOptions? options = null,
        CancellationToken cancellationToken = default) =>
        ExportAsync(source, destination, PulseFiles.FormatFromPath(destination), options, cancellationToken);

    /// <summary>Exports a structured JSON Lines source to an explicit destination format.</summary>
    public static async Task ExportAsync(string source, string destination, PulseFileFormat format,
        PulseExportOptions? options = null, CancellationToken cancellationToken = default)
    {
        options ??= new();
        options.Validate();
        if (!Enum.IsDefined(format))
            throw new ArgumentOutOfRangeException(nameof(format));
        if (string.Equals(Path.GetFullPath(source), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Log source and export destination must differ.");

        var events = new List<PulseEvent>();
        await foreach (var item in ReadLines(source, options.MaxLineCharacters, options.MaxInputCharacters, cancellationToken).ConfigureAwait(false))
        {
            if (events.Count >= options.MaxEvents)
                throw new InvalidDataException("The event count exceeds the export limit.");
            events.Add(item);
        }
        await PulseFiles.WriteDocument(destination, format, events, options, cancellationToken).ConfigureAwait(false);
    }

    private static async IAsyncEnumerable<PulseEvent> ReadLines(string path, int limit, long? totalLimit,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ValidateLineLimit(limit);
        using var reader = PulseFiles.OpenReader(path);
        var buffer = new char[8192];
        var line = new StringBuilder(Math.Min(512, limit));
        long seen = 0;
        int read;
        while ((read = await reader.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) != 0)
        {
            seen += read;
            if (totalLimit is { } maximum && seen > maximum)
                throw new InvalidDataException("The input exceeds the export character limit.");
            for (var i = 0; i < read; ++i)
            {
                if (buffer[i] == '\n')
                {
                    if (ParseLine(line) is { } item)
                        yield return item;
                }
                else
                {
                    Append(line, buffer[i], limit);
                }
            }
        }
        if (ParseLine(line) is { } tail)
            yield return tail;
    }

    private static PulseEvent? ParseLine(StringBuilder line)
    {
        if (line.Length == 0)
            return null;
        var text = line.ToString();
        line.Clear();
        return string.IsNullOrWhiteSpace(text) ? null : PulseEventJson.Deserialize(text);
    }

    private static void Append(StringBuilder line, char character, int limit)
    {
        if (line.Length >= limit)
            throw new InvalidDataException("A log line exceeds the character limit.");
        line.Append(character);
    }

    private static void ValidateLineLimit(int limit)
    {
        if (limit is < 1 or > 32 * 1024 * 1024)
            throw new ArgumentOutOfRangeException(nameof(limit));
    }
}

internal static class PulseFiles
{
    internal static readonly UTF8Encoding Utf8 = new(false, true);
    internal static readonly string[] Columns = ["Timestamp", "Level", "Category", "Message", "TraceId", "Properties", "Exception"];

    internal static StreamReader OpenReader(string path) => new(new FileStream(path, FileMode.Open, FileAccess.Read,
        FileShare.ReadWrite | FileShare.Delete, 8192, FileOptions.SequentialScan | FileOptions.Asynchronous), Utf8);

    public static PulseFileFormat FormatFromPath(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".log" or ".txt" => PulseFileFormat.Text,
            ".jsonl" or ".ndjson" => PulseFileFormat.JsonLines,
            ".json" => PulseFileFormat.Json,
            ".xml" => PulseFileFormat.Xml,
            ".yaml" or ".yml" => PulseFileFormat.Yaml,
            ".csv" => PulseFileFormat.Csv,
            ".tsv" => PulseFileFormat.Tsv,
            ".html" or ".htm" => PulseFileFormat.Html,
            ".md" => PulseFileFormat.Markdown,
            ".toml" => PulseFileFormat.Toml,
            ".cbor" => PulseFileFormat.Cbor,
            _ => throw new ArgumentException("Unsupported log file extension. Supply a format explicitly.", nameof(path))
        };
    }

    public static bool IsAppend(PulseFileFormat format) =>
        format is PulseFileFormat.Text or PulseFileFormat.JsonLines or PulseFileFormat.Csv or PulseFileFormat.Tsv;

    public static string Header(PulseFileFormat format) => format switch
    {
        PulseFileFormat.Csv => string.Join(',', Columns) + "\n",
        PulseFileFormat.Tsv => string.Join('\t', Columns) + "\n",
        _ => ""
    };

    public static string Record(PulseFileFormat format, PulseEvent item) => format switch
    {
        PulseFileFormat.Text => Terminal.Plain(item) + "\n",
        PulseFileFormat.JsonLines => PulseEventJson.Serialize(item) + "\n",
        PulseFileFormat.Csv => string.Join(',', Cells(item).Select(Csv)) + "\n",
        PulseFileFormat.Tsv => string.Join('\t', Cells(item).Select(cell => Terminal.SingleLine(Neutralize(cell)))) + "\n",
        _ => throw new ArgumentOutOfRangeException(nameof(format))
    };

    public static async Task WriteDocument(string path, PulseFileFormat format, IReadOnlyList<PulseEvent> events,
        PulseExportOptions options, CancellationToken token)
    {
        var destination = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(destination)!;
        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, ".pulse-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 8192, FileOptions.Asynchronous))
            {
                if (format == PulseFileFormat.Cbor)
                {
                    await output.WriteAsync(AdditionalFormats.Cbor(events), token).ConfigureAwait(false);
                }
                else
                {
                    await WriteText(output, format, events, options, token).ConfigureAwait(false);
                }
            }
            token.ThrowIfCancellationRequested();
            File.Move(temporary, destination, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }

    private static async Task WriteText(Stream output, PulseFileFormat format, IReadOnlyList<PulseEvent> events,
        PulseExportOptions options, CancellationToken token)
    {
        await using var writer = new StreamWriter(output, Utf8, 8192, leaveOpen: true) { NewLine = "\n" };
        if (IsAppend(format))
        {
            await writer.WriteAsync(Header(format).AsMemory(), token).ConfigureAwait(false);
            foreach (var item in events)
                await writer.WriteAsync(Record(format, item).AsMemory(), token).ConfigureAwait(false);
        }
        else
        {
            await WriteWhole(writer, format, events, options, token).ConfigureAwait(false);
        }
        await writer.FlushAsync(token).ConfigureAwait(false);
    }

    private static async Task WriteWhole(StreamWriter writer, PulseFileFormat format, IReadOnlyList<PulseEvent> events,
        PulseExportOptions options, CancellationToken token)
    {
        switch (format)
        {
            case PulseFileFormat.Json:
                await writer.WriteLineAsync("[".AsMemory(), token).ConfigureAwait(false);
                for (var i = 0; i < events.Count; i++)
                    await writer.WriteLineAsync(("  " + PulseEventJson.Serialize(events[i]) + (i + 1 < events.Count ? "," : "")).AsMemory(), token).ConfigureAwait(false);
                await writer.WriteLineAsync("]".AsMemory(), token).ConfigureAwait(false);
                break;
            case PulseFileFormat.Xml:
                using (var xml = XmlWriter.Create(writer, new XmlWriterSettings { Async = true, Indent = true }))
                {
                    await xml.WriteStartDocumentAsync().ConfigureAwait(false);
                    await xml.WriteStartElementAsync(null, "pulseEvents", null).ConfigureAwait(false);
                    foreach (var item in events)
                    {
                        token.ThrowIfCancellationRequested();
                        using var eventJson = JsonDocument.Parse(PulseEventJson.Serialize(item));
                        await xml.WriteStartElementAsync(null, "event", null).ConfigureAwait(false);
                        foreach (var property in eventJson.RootElement.EnumerateObject())
                        {
                            var value = property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString()! : property.Value.GetRawText();
                            await xml.WriteElementStringAsync(null, property.Name, null, XmlText(value)).ConfigureAwait(false);
                        }
                        await xml.WriteEndElementAsync().ConfigureAwait(false);
                    }
                    await xml.WriteEndElementAsync().ConfigureAwait(false);
                    await xml.WriteEndDocumentAsync().ConfigureAwait(false);
                }
                break;
            case PulseFileFormat.Yaml:
                await writer.WriteLineAsync((events.Count == 0 ? "--- []" : "---").AsMemory(), token).ConfigureAwait(false);
                foreach (var item in events)
                    await writer.WriteLineAsync(("- " + PulseEventJson.Serialize(item)).AsMemory(), token).ConfigureAwait(false);
                break;
            case PulseFileFormat.Markdown:
                await writer.WriteLineAsync("| Timestamp | Level | Category | Message |".AsMemory(), token).ConfigureAwait(false);
                await writer.WriteLineAsync("| --- | --- | --- | --- |".AsMemory(), token).ConfigureAwait(false);
                foreach (var item in events)
                {
                    var markdown = "| " + string.Join(" | ", Cells(item).Take(4).Select(Markdown)) + " |";
                    await writer.WriteLineAsync(markdown.AsMemory(), token).ConfigureAwait(false);
                }
                break;
            case PulseFileFormat.Toml:
                await writer.WriteAsync(AdditionalFormats.Toml(events).AsMemory(), token).ConfigureAwait(false);
                break;
            case PulseFileFormat.Html:
                await HtmlReport.Write(writer, events, options, token).ConfigureAwait(false);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(format));
        }
    }

    private static string[] Cells(PulseEvent item) =>
    [
        item.Timestamp.ToString("O", CultureInfo.InvariantCulture), item.Level.ToString(), item.Category ?? "",
        item.Message, item.TraceId ?? "", JsonSerializer.Serialize(item.Properties, PulseJsonContext.Default.Options),
        item.Exception?.Message ?? ""
    ];

    private static string Csv(string value) => "\"" + Neutralize(value).Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    private static string Neutralize(string value)
    {
        value = EventCapture.StripControls(value);
        var first = value.AsSpan().TrimStart();
        return (!first.IsEmpty && first[0] is '=' or '+' or '-' or '@' ||
                value.Length > 0 && value[0] is '\t' or '\r' or '\n')
            ? "'" + value : value;
    }

    private static string Markdown(string text)
    {
        var result = new StringBuilder();
        foreach (var c in Terminal.SingleLine(text))
        {
            if ("\\`*_{}[]<>()#+-.!|&~".Contains(c))
                result.Append('\\');
            result.Append(c);
        }
        return result.ToString();
    }

    private static string XmlText(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (var rune in text.EnumerateRunes())
        {
            if (rune.Value <= char.MaxValue && !XmlConvert.IsXmlChar((char)rune.Value))
                result.Append('�');
            else
                result.Append(rune);
        }
        return result.ToString();
    }
}
