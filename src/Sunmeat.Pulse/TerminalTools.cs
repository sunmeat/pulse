using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace Sunmeat.Pulse;

/// <summary>Column labels, widths and checked value formatting for diagnostic tables.</summary>
public sealed class PulseTableOptions
{
    /// <summary>Maximum displayed rows.</summary>
    public int MaxRows { get; set; } = 20;
    /// <summary>Maximum width of an inferred column.</summary>
    public int MaxColumnWidth { get; set; } = 28;
    /// <summary>Optional per-property display labels.</summary>
    public IDictionary<string, string> Labels { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    /// <summary>Optional per-property column widths.</summary>
    public IDictionary<string, int> Widths { get; } = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    /// <summary>Formats captured JSON values after they have been redacted.</summary>
    public Func<string, JsonElement, string>? Format { get; set; }
}

public static partial class Pulse
{
    /// <summary>Prints a diagnostic header.</summary>
    public static void Header(string title) => Panel(title, "Pulse");
    /// <summary>Prints a named diagnostic section.</summary>
    public static void Section(string title) => Visual("━━ " + SafeLine(title));
    /// <summary>Prints a separator.</summary>
    public static void Separator() => Visual(new string('─', 60));

    /// <summary>Prints a bounded panel. Content is redacted before rendering.</summary>
    public static void Panel(string content, string? title = null)
    {
        var capture = new EventCapture(Settings);
        var rows = capture.Text(content).Split('\n').Take(32).Select(SafeCell).ToArray();
        var caption = title is null ? "" : " " + Limit(SafeLine(title), 56) + " ";
        var width = Math.Max(caption.Length + 1, rows.Max(line => line.Length));
        Visual("┌" + caption + new string('─', width + 2 - caption.Length) + "┐\n" +
            string.Join("\n", rows.Select(line => "│ " + line.PadRight(width) + " │")) +
            "\n└" + new string('─', width + 2) + "┘");
    }

    /// <summary>Prints a table from bounded, redacted snapshots of the supplied rows.</summary>
    public static void Table<T>(IEnumerable<T> rows, Action<PulseTableOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var options = new PulseTableOptions();
        configure?.Invoke(options);
        if (options.MaxRows is < 1 or > 1000 || options.MaxColumnWidth is < 4 or > 120 ||
            options.Widths.Values.Any(width => width is < 4 or > 120))
            throw new ArgumentException("Invalid table options.");

        var capture = new EventCapture(Settings);
        var snapshots = rows.Take(options.MaxRows).Select(item => capture.Value("", item)).ToArray();
        var columns = snapshots.SelectMany(row => row.ValueKind == JsonValueKind.Object
            ? row.EnumerateObject().Select(property => property.Name)
            : new[] { "Value" }).Distinct(StringComparer.Ordinal).Take(16).ToArray();
        if (columns.Length == 0)
            return;
        var labels = columns.Select(key => SafeLine(options.Labels.TryGetValue(key, out var title) ? title : key)).ToArray();
        var values = snapshots.Select(row => columns.Select(key => Cell(row, key)).ToArray()).ToArray();
        var widths = labels.Select((label, index) => options.Widths.TryGetValue(columns[index], out var configured)
            ? configured : Math.Min(options.MaxColumnWidth, Math.Max(label.Length, values.Max(row => row[index].Length)))).ToArray();
        var divider = string.Join("─┼─", widths.Select(width => new string('─', width)));
        Visual(Line(labels) + "\n" + divider + "\n" + string.Join("\n", values.Select(Line)));

        string Line(string[] cells) => string.Join(" │ ", cells.Select((cell, index) => Limit(cell, widths[index]).PadRight(widths[index])));

        string Cell(JsonElement row, string key)
        {
            JsonElement value;
            if (row.ValueKind == JsonValueKind.Object)
            {
                if (!row.TryGetProperty(key, out value))
                    return "";
            }
            else
            {
                value = row;
            }
            return SafeLine(options.Format?.Invoke(key, value) ?? (value.ValueKind == JsonValueKind.String
                ? value.GetString()! : value.GetRawText()));
        }
    }

    /// <summary>Inspects a bounded, redacted object snapshot as indented JSON.</summary>
    public static void Dump<T>(T value)
    {
        var snapshot = new EventCapture(Settings).Value("", value);
        Visual(HighlightJson(Indent(snapshot)));
    }

    /// <summary>Displays a redacted object as JSON.</summary>
    public static void Json<T>(T value) => Dump(value);

    /// <summary>Displays an existing JSON document after bounded parsing and redaction.</summary>
    public static void Json(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Length > Settings.MaxStringLength * 16)
            throw new ArgumentException("The diagnostic document is too large.", nameof(value));
        using var document = JsonDocument.Parse(value, new JsonDocumentOptions { MaxDepth = 32 });
        Dump(document.RootElement);
    }

    /// <summary>Displays a redacted XML diagnostic snippet.</summary>
    public static void Xml(string value) => HighlightLines(value, '<');
    /// <summary>Displays a redacted YAML diagnostic snippet.</summary>
    public static void Yaml(string value) => HighlightLines(value, ':');

    /// <summary>Starts bounded terminal progress with a plain-text fallback.</summary>
    public static PulseProgress Progress(string title, int total) => new(SafeLine(title), total);

    /// <summary>Animates a spinner until a supplied operation succeeds, fails, or is canceled.</summary>
    public static async Task SpinnerAsync(string title, Func<Task> action, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);
        var label = SafeLine(title);
        var id = Guid.NewGuid();
        var interactive = Terminal.Interactive;
        using var animationCancellation = new CancellationTokenSource();
        if (!interactive)
            Info("{Operation} started", label);
        var animator = interactive ? Animate() : Task.CompletedTask;
        try
        {
            await MeasureAsync(label, action, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            animationCancellation.Cancel();
            await animator.ConfigureAwait(false);
            if (interactive)
                Terminal.Status(id, null);
        }

        async Task Animate()
        {
            const string frames = "⠋⠙⠹⠸⠼⠴⠦⠧⠇⠏";
            var i = 0;
            try
            {
                while (true)
                {
                    Terminal.Status(id, frames[i++ % frames.Length] + " " + label);
                    await Task.Delay(90, animationCancellation.Token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (animationCancellation.IsCancellationRequested) { }
        }
    }

    /// <summary>Measures a block and reports elapsed time without inferring success.</summary>
    public static IDisposable Measure(string title) => new Measurement(SafeLine(title));

    /// <summary>Measures a task, preserves exceptions, and reports success only after completion.</summary>
    public static async Task MeasureAsync(string title, Func<Task> action, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);
        await MeasureAsync(title, _ => action(), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Measures a cancellable operation and preserves exceptions.</summary>
    public static async Task MeasureAsync(string title, Func<CancellationToken, Task> action, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);
        var start = Stopwatch.GetTimestamp();
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            await action(cancellationToken).ConfigureAwait(false);
            Success("{Operation} completed in {ElapsedMs:F0} ms", title, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }
        catch (OperationCanceledException)
        {
            Info("{Operation} canceled after {ElapsedMs:F0} ms", title, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            throw;
        }
        catch (Exception ex)
        {
            Error(ex, "{Operation} failed after {ElapsedMs:F0} ms", title, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            throw;
        }
    }

    private static string SafeLine(string text) => Terminal.SingleLine(new EventCapture(Settings).Text(text));
    private static string SafeCell(string text) => Limit(Terminal.SingleLine(text), 74);

    private static string Limit(string text, int width)
    {
        if (text.Length <= width)
            return text;
        var end = Math.Max(0, width - 1);
        if (end > 0 && char.IsHighSurrogate(text[end - 1]))
            end--;
        return text[..end] + "…";
    }

    private static string Indent(JsonElement value)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
            value.WriteTo(writer);
        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    private static string HighlightJson(string text) => string.Join('\n', text.Split('\n').Select(line =>
        VisualColor(line, line.Contains(':', StringComparison.Ordinal) ? "#5EDEC1" : "#7EA9DA")));

    private static void HighlightLines(string value, char marker)
    {
        var text = new EventCapture(Settings).Text(value);
        Visual(string.Join('\n', text.Split('\n').Select(line =>
            line.Contains(marker, StringComparison.Ordinal) ? VisualColor(line, "#5EDEC1") : line)));
    }

    private static string VisualColor(string value, string color) => Terminal.Interactive &&
        Environment.GetEnvironmentVariable("NO_COLOR") is null ? Terminal.Color(value, color, PulseColorMode.TrueColor) : value;
    private static void Visual(string text) => Terminal.WriteLine(Console.Out, text);

    private sealed class Measurement(string title) : IDisposable
    {
        private readonly long start = Stopwatch.GetTimestamp();
        private int ended;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref ended, 1) == 0)
                Info("{Operation} took {ElapsedMs:F0} ms", title, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }
    }
}

/// <summary>A thread-safe progress indicator with redirected output fallback.</summary>
public sealed class PulseProgress : IDisposable
{
    private readonly object gate = new();
    private readonly Guid id = Guid.NewGuid();
    private readonly string title;
    private readonly int total;
    private readonly bool interactive = Terminal.Interactive;
    private int value;
    private int reported;
    private bool closed;

    internal PulseProgress(string title, int total)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(total);
        this.title = title;
        this.total = total;
        if (interactive)
            Terminal.Status(id, title + "  0%");
        else
            Terminal.WriteLine(Console.Out, title + "  0%");
    }

    /// <summary>Advances progress by a nonnegative amount up to the total.</summary>
    public void Increment(int count = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(closed, this);
            value += Math.Min(total - value, count);
            var percent = (int)(value * 100L / total);
            if (interactive)
            {
                var bars = percent / 5;
                Terminal.Status(id, $"{title}  [{new string('━', bars)}{new string('─', 20 - bars)}] {percent}%");
            }
            else if (percent / 10 > reported / 10)
            {
                Terminal.WriteLine(Console.Out, title + "  " + percent.ToString(CultureInfo.InvariantCulture) + "%");
                reported = percent;
            }
        }
    }

    /// <summary>Removes the live indicator and prints its final count.</summary>
    public void Dispose()
    {
        lock (gate)
        {
            if (closed)
                return;
            closed = true;
            if (interactive)
                Terminal.Status(id, null);
            Terminal.WriteLine(Console.Out, FormattableString.Invariant($"{title}  {value}/{total}"));
        }
    }
}
