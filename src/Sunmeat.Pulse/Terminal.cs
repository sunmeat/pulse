using System.Globalization;
using System.Text;

namespace Sunmeat.Pulse;

/// <summary>Color encoding for terminal output.</summary>
public enum PulseColorMode
{
    /// <summary>Detects terminal capabilities.</summary>
    Auto,
    /// <summary>Plain text.</summary>
    None,
    /// <summary>Standard ANSI colors.</summary>
    Ansi16,
    /// <summary>ANSI 256-color palette.</summary>
    Ansi256,
    /// <summary>24-bit ANSI colors.</summary>
    TrueColor
}

/// <summary>Immutable colors for a terminal theme. Colors use #RRGGBB notation.</summary>
public sealed record PulseConsoleTheme
{
    /// <summary>Trace color.</summary>
    public string TraceColor { get; init; } = "#8A95A1";
    /// <summary>Debug color.</summary>
    public string DebugColor { get; init; } = "#BB86FC";
    /// <summary>Information color.</summary>
    public string InfoColor { get; init; } = "#53B8FF";
    /// <summary>Success color.</summary>
    public string SuccessColor { get; init; } = "#37D6A3";
    /// <summary>Warning color.</summary>
    public string WarningColor { get; init; } = "#FACA61";
    /// <summary>Error color.</summary>
    public string ErrorColor { get; init; } = "#F26E77";
    /// <summary>Critical color.</summary>
    public string CriticalColor { get; init; } = "#FF5067";
    /// <summary>Suppresses the default timestamp and icons unless explicitly enabled.</summary>
    public bool Compact { get; init; }
    /// <summary>Suppresses ANSI colors.</summary>
    public bool Monochrome { get; init; }

    internal string For(PulseLevel level) => level switch
    {
        PulseLevel.Trace => TraceColor,
        PulseLevel.Debug => DebugColor,
        PulseLevel.Info => InfoColor,
        PulseLevel.Success => SuccessColor,
        PulseLevel.Warning => WarningColor,
        PulseLevel.Error => ErrorColor,
        _ => CriticalColor
    };
}

/// <summary>Built-in terminal palettes.</summary>
public static class PulseTheme
{
    /// <summary>Pulse's standard palette.</summary>
    public static PulseConsoleTheme Default { get; } = new();
    /// <summary>Compact text output with subtle colors.</summary>
    public static PulseConsoleTheme Minimal { get; } = new() { Compact = true };
    /// <summary>High-contrast contemporary palette.</summary>
    public static PulseConsoleTheme Modern { get; } = Make("829AB1", "A78BFA", "38BDF8", "2DD4BF", "FBBF24", "FB7185", "FF3158");
    /// <summary>Bright saturated colors.</summary>
    public static PulseConsoleTheme Neon { get; } = Make("9CA3AF", "F000FF", "00DEFF", "4CFF83", "F9FB48", "FF4B83", "FF3444");
    /// <summary>Warm terminal colors.</summary>
    public static PulseConsoleTheme Retro { get; } = Make("ACA79E", "D38D65", "6DA7AE", "A8BF6A", "F5BF6A", "DD7358", "F48361");
    /// <summary>Plain monochrome output.</summary>
    public static PulseConsoleTheme Monochrome { get; } = new() { Monochrome = true };
    /// <summary>Violet and pink palette.</summary>
    public static PulseConsoleTheme Dracula { get; } = Make("8797C2", "BD93F9", "8BE9FD", "50FA7B", "F1FA8C", "FF5555", "FF79C6");
    /// <summary>Cool Nordic palette.</summary>
    public static PulseConsoleTheme Nord { get; } = Make("8A99AF", "B48EAD", "88C0D0", "A3BE8C", "EBCB8B", "D08770", "BF616A");
    /// <summary>Solarized palette.</summary>
    public static PulseConsoleTheme Solarized { get; } = Make("839496", "6C71C4", "268BD2", "859900", "B58900", "CB4B16", "DC322F");
    /// <summary>Green digital palette.</summary>
    public static PulseConsoleTheme Matrix { get; } = Make("68A689", "7EEB92", "5FFE7E", "A4FF67", "E3EE67", "EF7A63", "FF5C70");
    /// <summary>Saturated magenta and cyan palette.</summary>
    public static PulseConsoleTheme Cyberpunk { get; } = Make("8CA3AA", "EC67FF", "43FFFB", "97FF70", "FFE866", "FB65AD", "FF477E");
    /// <summary>Soft pastel accents.</summary>
    public static PulseConsoleTheme Pastel { get; } = Make("A0AEC0", "CBC0FA", "9ED4FA", "B3E6C0", "F4DBA7", "F7A9A8", "F896AA");
    /// <summary>Blue and teal accents.</summary>
    public static PulseConsoleTheme Ocean { get; } = Make("92B2C7", "9DAAF4", "69C6EC", "56DDBA", "F0CE80", "F49488", "F06A7A");

    /// <summary>Gets all built-in palettes with stable display names.</summary>
    public static IReadOnlyDictionary<string, PulseConsoleTheme> All { get; } =
        new System.Collections.ObjectModel.ReadOnlyDictionary<string, PulseConsoleTheme>(new Dictionary<string, PulseConsoleTheme>(StringComparer.OrdinalIgnoreCase)
        {
            [nameof(Default)] = Default,
            [nameof(Minimal)] = Minimal,
            [nameof(Modern)] = Modern,
            [nameof(Neon)] = Neon,
            [nameof(Retro)] = Retro,
            [nameof(Monochrome)] = Monochrome,
            [nameof(Dracula)] = Dracula,
            [nameof(Nord)] = Nord,
            [nameof(Solarized)] = Solarized,
            [nameof(Matrix)] = Matrix,
            [nameof(Cyberpunk)] = Cyberpunk,
            [nameof(Pastel)] = Pastel,
            [nameof(Ocean)] = Ocean
        });

    private static PulseConsoleTheme Make(string trace, string debug, string info, string success, string warning, string error, string critical) =>
        new()
        {
            TraceColor = "#" + trace,
            DebugColor = "#" + debug,
            InfoColor = "#" + info,
            SuccessColor = "#" + success,
            WarningColor = "#" + warning,
            ErrorColor = "#" + error,
            CriticalColor = "#" + critical
        };
}

/// <summary>Terminal formatting and capability overrides.</summary>
public sealed class PulseConsoleOptions
{
    /// <summary>Palette and compact defaults.</summary>
    public PulseConsoleTheme Theme { get; set; } = PulseTheme.Default;
    /// <summary>Local timestamp format.</summary>
    public string TimestampFormat { get; set; } = "HH:mm:ss.fff";
    /// <summary>Overrides the theme's timestamp visibility.</summary>
    public bool? ShowTimestamp { get; set; }
    /// <summary>Overrides the theme's icon visibility.</summary>
    public bool? ShowIcons { get; set; }
    /// <summary>Shows category beside the severity.</summary>
    public bool ShowCategory { get; set; } = true;
    /// <summary>Explicitly selects Unicode or ASCII icons.</summary>
    public bool? Unicode { get; set; }
    /// <summary>Controls ANSI color output.</summary>
    public PulseColorMode ColorMode { get; set; } = PulseColorMode.Auto;
    /// <summary>Sends error and critical events to stderr.</summary>
    public bool ErrorsToStandardError { get; set; }
    /// <summary>Fixed line width. A null value uses the interactive terminal width if available.</summary>
    public int? Width { get; set; }
    /// <summary>Optional layout with {Time}, {Level}, {Icon}, {Category}, and {Message} tokens.</summary>
    public string? Template { get; set; }
    /// <summary>Optional output stream for an embedded console or tests.</summary>
    public TextWriter? Writer { get; set; }

    internal PulseConsoleOptions Freeze()
    {
        if (Theme is null || Width is < 20 or > 1000 || !Enum.IsDefined(ColorMode) || Template?.Length > 4096 ||
            TimestampFormat is null || TimestampFormat.Length > 128)
            throw new ArgumentException("Invalid console options.");
        _ = DateTimeOffset.Now.ToString(TimestampFormat, CultureInfo.InvariantCulture);
        foreach (var level in Enum.GetValues<PulseLevel>())
            _ = Terminal.Rgb(Theme.For(level));
        return (PulseConsoleOptions)MemberwiseClone();
    }
}

internal sealed class ConsoleSink : IPulseSink, IImmediateSink
{
    private readonly PulseConsoleOptions options;

    public ConsoleSink(PulseConsoleOptions options) => this.options = options.Freeze();

    public void Write(PulseEvent value) => Terminal.WriteEvent(value, options);

    public ValueTask WriteAsync(PulseEvent logEvent, CancellationToken cancellationToken)
    {
        Write(logEvent);
        return ValueTask.CompletedTask;
    }
}

internal static partial class Terminal
{
    private static readonly object Gate = new();
    private static readonly Dictionary<Guid, string> StatusLines = new();

    [System.Text.RegularExpressions.GeneratedRegex(@"{(Time|Level|Icon|Category|Message)}")]
    private static partial System.Text.RegularExpressions.Regex Tokens();

    public static void WriteEvent(PulseEvent value, PulseConsoleOptions options)
    {
        var stderr = options.ErrorsToStandardError && value.Level >= PulseLevel.Error;
        var writer = options.Writer ?? (stderr ? Console.Error : Console.Out);
        var redirected = options.Writer is not null || (stderr ? Console.IsErrorRedirected : Console.IsOutputRedirected);
        var mode = Mode(options, redirected);
        var icon = (options.ShowIcons ?? !options.Theme.Compact) ? Icon(value.Level, Unicode(options)) : "";
        var time = (options.ShowTimestamp ?? !options.Theme.Compact)
            ? SingleLine(value.Timestamp.ToLocalTime().ToString(options.TimestampFormat, CultureInfo.InvariantCulture)) : "";
        var level = value.Level.ToString().ToUpperInvariant();
        var category = options.ShowCategory && value.Category is { } name ? SingleLine(name) : "";
        var prefix = (time.Length == 0 ? "" : time + "  ") + (icon.Length == 0 ? "" : icon + " ") +
            level.PadRight(8) + (category.Length == 0 ? "" : " [" + category + "]") + "  ";
        string text;
        if (options.Template is { } template)
        {
            text = Tokens().Replace(template, match => match.Groups[1].Value switch
            {
                "Time" => time,
                "Level" => level,
                "Icon" => icon,
                "Category" => category,
                _ => value.Message.Replace("\n", "\n  ↳ ", StringComparison.Ordinal)
            });
            text = Color(text, options.Theme.For(value.Level), mode);
        }
        else
        {
            var width = options.Width ?? (redirected ? 0 : Width());
            var continuation = new string(' ', Math.Min(prefix.Length, 48));
            var lines = Wrap(value.Message, width == 0 ? 0 : Math.Max(12, width - prefix.Length));
            text = Color(prefix, options.Theme.For(value.Level), mode) + string.Join("\n" + continuation + "↳ ", lines);
        }

        if (value.Exception is { } exception)
            text += "\n" + ExceptionDetails(exception, 1);
        WriteLine(writer, text);
    }

    public static string Plain(PulseEvent value)
    {
        var text = FormattableString.Invariant($"{value.Timestamp:O} {value.Level,-8} {SingleLine(value.Category ?? "")} {SingleLine(value.Message)}");
        return value.Exception is { } exception ? text + " | " + SingleLine(ExceptionDetails(exception, 0)) : text;
    }

    public static string SingleLine(string value) => EventCapture.StripControls(value).Replace("\r", "\\r", StringComparison.Ordinal)
        .Replace("\n", "\\n", StringComparison.Ordinal).Replace("\t", "\\t", StringComparison.Ordinal);

    public static void WriteLine(TextWriter output, string text)
    {
        lock (Gate)
        {
            if (StatusLines.Count != 0)
                Console.Out.Write("\r\x1b[2K");
            output.WriteLine(text);
            if (StatusLines.Count != 0)
                Console.Out.Write(StatusLines.Values.Last());
        }
    }

    public static void Status(Guid id, string? text)
    {
        lock (Gate)
        {
            if (StatusLines.Count != 0)
                Console.Out.Write("\r\x1b[2K");
            if (text is null)
                StatusLines.Remove(id);
            else
                StatusLines[id] = text;
            if (StatusLines.Count != 0)
                Console.Out.Write(StatusLines.Values.Last());
        }
    }

    public static bool Interactive => !Console.IsOutputRedirected &&
        !string.Equals(Environment.GetEnvironmentVariable("TERM"), "dumb", StringComparison.OrdinalIgnoreCase);

    private static bool Unicode(PulseConsoleOptions options) => options.Unicode ??
        (Console.OutputEncoding.CodePage == Encoding.UTF8.CodePage);

    private static string Icon(PulseLevel level, bool unicode) => (level, unicode) switch
    {
        (PulseLevel.Trace, true) => "·",
        (PulseLevel.Debug, true) => "◇",
        (PulseLevel.Info, true) => "ℹ",
        (PulseLevel.Success, true) => "✓",
        (PulseLevel.Warning, true) => "⚠",
        (PulseLevel.Error, true) => "✕",
        (PulseLevel.Trace, false) => ".",
        (PulseLevel.Debug, false) => ">",
        (PulseLevel.Info, false) => "i",
        (PulseLevel.Success, false) => "+",
        (PulseLevel.Warning, false) => "*",
        (PulseLevel.Error, false) => "x",
        _ => "!"
    };

    internal static (int Red, int Green, int Blue) Rgb(string value)
    {
        if (value is null || value.Length != 7 || value[0] != '#' ||
            !int.TryParse(value.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var rgb))
            throw new ArgumentException("Terminal colors must use #RRGGBB notation.");
        return (rgb >> 16, rgb >> 8 & 255, rgb & 255);
    }

    public static string Color(string text, string color, PulseColorMode mode)
    {
        if (mode == PulseColorMode.None)
            return text;
        var (r, g, b) = Rgb(color);
        var code = mode switch
        {
            PulseColorMode.TrueColor => FormattableString.Invariant($"38;2;{r};{g};{b}"),
            PulseColorMode.Ansi256 => FormattableString.Invariant($"38;5;{16 + 36 * ((r * 5 + 127) / 255) + 6 * ((g * 5 + 127) / 255) + (b * 5 + 127) / 255}"),
            _ => (30 + (r > 115 ? 1 : 0) + (g > 115 ? 2 : 0) + (b > 115 ? 4 : 0) + (Math.Max(r, Math.Max(g, b)) > 220 ? 60 : 0)).ToString(CultureInfo.InvariantCulture)
        };
        return "\x1b[" + code + "m" + text + "\x1b[0m";
    }

    private static PulseColorMode Mode(PulseConsoleOptions options, bool redirected)
    {
        if (options.Theme.Monochrome)
            return PulseColorMode.None;
        if (options.ColorMode != PulseColorMode.Auto)
            return options.ColorMode;
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NO_COLOR")))
            return PulseColorMode.None;
        var term = Environment.GetEnvironmentVariable("TERM");
        if (redirected || term == "dumb")
            return PulseColorMode.None;
        var color = Environment.GetEnvironmentVariable("COLORTERM");
        if (color is "truecolor" or "24bit" || Environment.GetEnvironmentVariable("WT_SESSION") is not null)
            return PulseColorMode.TrueColor;
        return term?.Contains("256color", StringComparison.Ordinal) == true ? PulseColorMode.Ansi256 : PulseColorMode.Ansi16;
    }

    private static int Width()
    {
        try { return Console.WindowWidth; }
        catch (IOException) { return 0; }
    }

    private static IEnumerable<string> Wrap(string value, int width)
    {
        foreach (var line in value.Replace("\t", "    ", StringComparison.Ordinal).Split('\n'))
        {
            if (width <= 0 || line.Length <= width)
            {
                yield return line;
                continue;
            }
            var index = 0;
            while (line.Length - index > width)
            {
                var end = line.LastIndexOf(' ', index + width, width);
                if (end <= index)
                {
                    end = index + width;
                    if (char.IsLowSurrogate(line[end]))
                        end--;
                }
                yield return line[index..end];
                index = line[end] == ' ' ? end + 1 : end;
            }
            if (index < line.Length)
                yield return line[index..];
        }
    }

    private static string ExceptionDetails(PulseException value, int depth)
    {
        var indent = new string(' ', depth * 2);
        var text = indent + value.Type + ": " + SingleLine(value.Message);
        if (value.StackTrace is { } stack)
            text += "\n" + string.Join("\n", stack.TrimEnd().Split('\n').Select(frame => indent + "  " + frame.Trim()));
        if (!value.Inner.IsDefaultOrEmpty)
        {
            foreach (var inner in value.Inner)
                text += "\n" + ExceptionDetails(inner, depth + 1);
        }
        return text;
    }
}
