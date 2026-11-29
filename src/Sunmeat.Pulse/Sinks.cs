using System.Collections.Immutable;

namespace Sunmeat.Pulse;

/// <summary>A destination with a bounded, serialized delivery pipeline.</summary>
public interface IPulseSink : IAsyncDisposable
{
    /// <summary>Prepares the destination. May be retried after failure.</summary>
    ValueTask InitializeAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

    /// <summary>Writes one event.</summary>
    ValueTask WriteAsync(PulseEvent logEvent, CancellationToken cancellationToken);

    /// <summary>Writes a batch. Implementations may override for a transactional or efficient write.</summary>
    async ValueTask WriteBatchAsync(IReadOnlyList<PulseEvent> events, CancellationToken cancellationToken)
    {
        foreach (var item in events)
            await WriteAsync(item, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Flushes accepted work to the destination.</summary>
    ValueTask FlushAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

    ValueTask IAsyncDisposable.DisposeAsync() => ValueTask.CompletedTask;
}

/// <summary>Per-destination delivery settings and fallback registration.</summary>
public sealed class PulseSinkOptions
{
    /// <summary>Minimum severity at this destination.</summary>
    public PulseLevel MinimumLevel { get; set; } = PulseLevel.Trace;
    /// <summary>Maximum number of pending events, excluding the active batch.</summary>
    public int Capacity { get; set; } = 1024;
    /// <summary>Maximum events passed to each batch write.</summary>
    public int BatchSize { get; set; } = 32;
    /// <summary>Queue policy when the destination falls behind.</summary>
    public PulseOverflow Overflow { get; set; } = PulseOverflow.DropNewest;
    /// <summary>Maximum retries per write. A partially sent batch can produce duplicates.</summary>
    public int RetryCount { get; set; }
    /// <summary>Initial retry delay, increased exponentially on subsequent failures.</summary>
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromMilliseconds(100);
    /// <summary>Optional periodic flush interval for an initialized sink.</summary>
    public TimeSpan? FlushInterval { get; set; } = TimeSpan.FromSeconds(5);
    /// <summary>Optional filter over redacted events.</summary>
    public Func<PulseEvent, bool>? Filter { get; set; }
    /// <summary>Configures a single fallback for this destination.</summary>
    public PulseFallback FallbackTo { get; } = new();

    internal PulseSinkOptions Freeze()
    {
        if (MinimumLevel is < PulseLevel.Trace or > PulseLevel.None || !Enum.IsDefined(Overflow) ||
            Capacity is < 1 or > 1_000_000 || BatchSize < 1 || RetryCount is < 0 or > 8 ||
            RetryDelay < TimeSpan.Zero || RetryDelay > TimeSpan.FromSeconds(30) ||
            FlushInterval is { } interval && (interval <= TimeSpan.Zero || interval > TimeSpan.FromDays(1)))
            throw new ArgumentException("Invalid destination options.");
        return (PulseSinkOptions)MemberwiseClone();
    }
}

/// <summary>Configures an alternative destination after exhausted delivery attempts.</summary>
public sealed class PulseFallback
{
    internal Func<IPulseSink>? Factory { get; private set; }

    /// <summary>Sets a custom fallback factory.</summary>
    public void Sink(Func<IPulseSink> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        Factory = factory;
    }

    /// <summary>Sets an append-only, UTF-8 fallback file.</summary>
    public void File(string path) => Factory = () => new FileSink(path, PulseFileFormat.JsonLines, new PulseFileOptions());
}

internal sealed record SinkDefinition(string Name, Func<IPulseSink> Factory, PulseSinkOptions Options, bool Immediate);

/// <summary>Destination registration for the library and optional integrations.</summary>
public sealed class PulseDestinations
{
    internal List<SinkDefinition> Definitions { get; } = [];

    /// <summary>Registers an independently queued custom destination.</summary>
    public PulseSinkOptions Sink(string name, Func<IPulseSink> factory, Action<PulseSinkOptions>? configure = null) =>
        Register(name, factory, configure);

    /// <summary>Writes to the terminal.</summary>
    public PulseSinkOptions Console(Action<PulseSinkOptions>? configure = null) =>
        Register("Console", () => new ConsoleSink(new PulseConsoleOptions()), configure, true);

    /// <summary>Writes to attached trace listeners.</summary>
    public PulseSinkOptions Debug(Action<PulseSinkOptions>? configure = null) =>
        Register("Debug", () => new ObserverSink(item => System.Diagnostics.Trace.WriteLine(Terminal.Plain(item))), configure, true);

    /// <summary>Retains events in a bounded memory sink.</summary>
    public PulseSinkOptions Memory(PulseMemorySink sink) =>
        Register("Memory", () => sink ?? throw new ArgumentNullException(nameof(sink)), null, true);

    /// <summary>Runs application code on an independently queued destination.</summary>
    public PulseSinkOptions Callback(Func<PulseEvent, CancellationToken, ValueTask> callback, Action<PulseSinkOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(callback);
        return Register("Callback", () => new CallbackSink(callback), configure);
    }

    /// <summary>Writes UTF-8 JSON Lines to an application-provided stream.</summary>
    public PulseSinkOptions Stream(Stream stream, bool leaveOpen = true, Action<PulseSinkOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanWrite)
            throw new ArgumentException("The stream must be writable.", nameof(stream));
        return Register("Stream", () => new StreamSink(stream, leaveOpen), configure);
    }

    /// <summary>Writes an append log or a recoverable document chosen from the file extension.</summary>
    public PulseSinkOptions File(string path, Action<PulseFileOptions>? configure = null, PulseFileFormat? format = null)
    {
        var options = new PulseFileOptions();
        configure?.Invoke(options);
        return Register("File", () => new FileSink(path, format ?? PulseFiles.FormatFromPath(path), options), null);
    }

    /// <summary>Writes JSON Lines regardless of the file extension.</summary>
    public PulseSinkOptions Json(string path, Action<PulseFileOptions>? configure = null) =>
        File(path, configure, PulseFileFormat.JsonLines);
    /// <summary>Writes an XML document.</summary>
    public PulseSinkOptions Xml(string path) => File(path, format: PulseFileFormat.Xml);
    /// <summary>Writes a YAML document.</summary>
    public PulseSinkOptions Yaml(string path) => File(path, format: PulseFileFormat.Yaml);
    /// <summary>Writes RFC 4180-style CSV rows.</summary>
    public PulseSinkOptions Csv(string path) => File(path, format: PulseFileFormat.Csv);
    /// <summary>Writes an HTML report.</summary>
    public PulseSinkOptions Html(string path) => File(path, format: PulseFileFormat.Html);
    /// <summary>Writes a Markdown document.</summary>
    public PulseSinkOptions Markdown(string path) => File(path, format: PulseFileFormat.Markdown);

    /// <summary>Writes a TOML export with a structured JSON payload in each event table.</summary>
    public PulseSinkOptions Toml(string path) => File(path, format: PulseFileFormat.Toml);
    /// <summary>Writes a CBOR array.</summary>
    public PulseSinkOptions Cbor(string path) => File(path, format: PulseFileFormat.Cbor);

    private PulseSinkOptions Register(string name, Func<IPulseSink> factory, Action<PulseSinkOptions>? configure,
        bool immediate = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(factory);
        var options = new PulseSinkOptions();
        configure?.Invoke(options);
        Definitions.Add(new SinkDefinition(name, factory, options, immediate));
        return options;
    }
}

internal interface IImmediateSink
{
    void Write(PulseEvent value);
}

internal sealed class ObserverSink(Action<PulseEvent> observer) : IPulseSink, IImmediateSink
{
    public void Write(PulseEvent value) => observer(value);
    public ValueTask WriteAsync(PulseEvent logEvent, CancellationToken cancellationToken)
    {
        Write(logEvent);
        return ValueTask.CompletedTask;
    }
}

internal sealed class CallbackSink(Func<PulseEvent, CancellationToken, ValueTask> callback) : IPulseSink
{
    public ValueTask WriteAsync(PulseEvent logEvent, CancellationToken cancellationToken) => callback(logEvent, cancellationToken);
}

internal sealed class StreamSink(Stream stream, bool leaveOpen) : IPulseSink
{
    public async ValueTask WriteAsync(PulseEvent value, CancellationToken token) =>
        await stream.WriteAsync(System.Text.Encoding.UTF8.GetBytes(PulseEventJson.Serialize(value) + "\n"), token).ConfigureAwait(false);

    public async ValueTask FlushAsync(CancellationToken token) => await stream.FlushAsync(token).ConfigureAwait(false);
    public ValueTask DisposeAsync() => leaveOpen ? ValueTask.CompletedTask : stream.DisposeAsync();
}

/// <summary>A thread-safe fixed-capacity buffer that retains the most recent events.</summary>
public sealed class PulseMemorySink : IPulseSink, IImmediateSink
{
    private readonly Queue<PulseEvent> events = new();
    private readonly int capacity;

    /// <summary>Creates a buffer with the specified positive capacity.</summary>
    public PulseMemorySink(int capacity = 1000)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        this.capacity = capacity;
    }

    /// <summary>Returns an independent snapshot in arrival order.</summary>
    public ImmutableArray<PulseEvent> Events
    {
        get { lock (events) return [.. events]; }
    }

    void IImmediateSink.Write(PulseEvent value)
    {
        lock (events)
        {
            if (events.Count == capacity)
                events.Dequeue();
            events.Enqueue(value);
        }
    }

    /// <inheritdoc />
    public ValueTask WriteAsync(PulseEvent logEvent, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ((IImmediateSink)this).Write(logEvent);
        return ValueTask.CompletedTask;
    }
}
