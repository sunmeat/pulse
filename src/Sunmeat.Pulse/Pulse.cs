namespace Sunmeat.Pulse;

/// <summary>Configuration-free logging and diagnostic tools for .NET.</summary>
public static partial class Pulse
{
    internal static readonly PulseOptions DefaultOptions = new();
    private static readonly LoggerRoot Root = new(DefaultOptions);
    private static readonly PulseLogger Logger = new(Root, null, true);
    internal static PulseOptions Settings => Root.Current?.Options ?? DefaultOptions;

    /// <summary>Gets or sets the global logger's default minimum severity.</summary>
    public static PulseLevel MinimumLevel
    {
        get => Root.Current?.Minimum ?? PulseLevel.None;
        set
        {
            if (Root.Current is { } current)
                current.Minimum = value;
        }
    }

    /// <summary>Returns counters for the active global configuration.</summary>
    public static PulseDeliveryStats DeliveryStats => Logger.DeliveryStats;

    /// <summary>Replaces the global configuration. Previously accepted work drains to its original destinations.</summary>
    public static void Configure(Action<PulseOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var options = new PulseOptions();
        configure(options);
        Root.Configure(options);
    }

    /// <summary>Creates an independent logger that owns its destinations.</summary>
    public static PulseLogger Create(string? category = null, Action<PulseOptions>? configure = null)
    {
        var options = new PulseOptions();
        configure?.Invoke(options);
        return new PulseLogger(new LoggerRoot(options), category, true);
    }

    /// <summary>Starts a fluent builder for an independent logger.</summary>
    public static PulseLoggerBuilder CreateLogger() => new();

    /// <summary>Overrides the category on the global logging pipeline.</summary>
    public static PulseLogger For(string name) => Logger.For(name);
    /// <summary>Uses a CLR type as the category on the global pipeline.</summary>
    public static PulseLogger For<T>() => Logger.For<T>();
    /// <summary>Returns a shared logger with an additional property.</summary>
    public static PulseLogger With(string key, object? value) => new PulseLogger(Root, null, false).With(key, value);
    /// <summary>Adds one asynchronous context property until disposed.</summary>
    public static IDisposable BeginScope(string key, object? value) => Logger.BeginScope(key, value);
    /// <summary>Adds structured asynchronous context until disposed.</summary>
    public static IDisposable BeginScope(IEnumerable<KeyValuePair<string, object?>> values) => Logger.BeginScope(values);
    /// <summary>Checks the current minimum level.</summary>
    public static bool IsEnabled(PulseLevel level) => Logger.IsEnabled(level);

    /// <summary>Writes a trace event.</summary>
    public static void Trace(string message, params object?[] args) => Logger.Trace(message, args);
    /// <summary>Writes a debugging event.</summary>
    public static void Debug(string message, params object?[] args) => Logger.Debug(message, args);
    /// <summary>Writes an informational event.</summary>
    public static void Info(string message, params object?[] args) => Logger.Info(message, args);
    /// <summary>Writes a success event.</summary>
    public static void Success(string message, params object?[] args) => Logger.Success(message, args);
    /// <summary>Writes a warning event.</summary>
    public static void Warning(string message, params object?[] args) => Logger.Warning(message, args);
    /// <summary>Writes an error event.</summary>
    public static void Error(string message, params object?[] args) => Logger.Error(message, args);
    /// <summary>Writes an error event with exception details.</summary>
    public static void Error(Exception exception, string? message = null, params object?[] args) => Logger.Error(exception, message, args);
    /// <summary>Writes a critical event.</summary>
    public static void Critical(string message, params object?[] args) => Logger.Critical(message, args);
    /// <summary>Writes a critical event with exception details.</summary>
    public static void Critical(Exception exception, string? message = null, params object?[] args) => Logger.Critical(exception, message, args);
    /// <summary>Writes an event at the specified level.</summary>
    public static void Log(PulseLevel level, string message, params object?[] args) => Logger.Log(level, message, args);

    /// <summary>Creates a bounded in-memory destination.</summary>
    public static PulseMemorySink CreateMemorySink(int capacity = 1000) => new(capacity);
    /// <summary>Flushes configured global destinations and drains retired configurations.</summary>
    public static Task FlushAsync(CancellationToken cancellationToken = default) => Logger.FlushAsync(cancellationToken);
    /// <summary>Drains and closes the global logger until it is configured again.</summary>
    public static Task ShutdownAsync(CancellationToken cancellationToken = default) => Logger.ShutdownAsync(cancellationToken);

    /// <summary>Subscribes to runtime exception notifications until disposed.</summary>
    public static IDisposable CaptureUnhandledExceptions()
    {
        UnhandledExceptionEventHandler handler = (_, args) =>
        {
            if (args.ExceptionObject is Exception exception)
                Critical(exception, "Unhandled exception");
        };
        EventHandler<UnobservedTaskExceptionEventArgs> tasks = (_, args) => Error(args.Exception, "Unobserved task exception");
        AppDomain.CurrentDomain.UnhandledException += handler;
        TaskScheduler.UnobservedTaskException += tasks;
        return new ReleaseAction(() =>
        {
            AppDomain.CurrentDomain.UnhandledException -= handler;
            TaskScheduler.UnobservedTaskException -= tasks;
        });
    }

    private sealed class ReleaseAction(Action release) : IDisposable
    {
        private Action? action = release;
        public void Dispose() => Interlocked.Exchange(ref action, null)?.Invoke();
    }
}

/// <summary>Fluent configuration of an independent logger.</summary>
public sealed class PulseLoggerBuilder
{
    private readonly List<Action<PulseOptions>> configuration = [];

    /// <summary>Sets the default minimum severity.</summary>
    public PulseLoggerBuilder MinimumLevel(PulseLevel level) => Configure(options => options.MinimumLevel = level);
    /// <summary>Adds terminal output.</summary>
    public PulseLoggerBuilder WriteToConsole() => Configure(options => options.WriteTo.Console());
    /// <summary>Adds a file destination.</summary>
    public PulseLoggerBuilder WriteToFile(string path) => Configure(options => options.WriteTo.File(path));
    /// <summary>Adds a bounded memory destination.</summary>
    public PulseLoggerBuilder WriteTo(PulseMemorySink sink) => Configure(options => options.WriteTo.Memory(sink));
    /// <summary>Applies an options customization.</summary>
    public PulseLoggerBuilder Configure(Action<PulseOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        configuration.Add(configure);
        return this;
    }
    /// <summary>Creates an independent logger.</summary>
    public PulseLogger Build(string? category = null) => Pulse.Create(category, options =>
    {
        foreach (var setup in configuration)
            setup(options);
    });
}
