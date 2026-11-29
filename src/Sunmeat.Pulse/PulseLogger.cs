using System.Collections.Immutable;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace Sunmeat.Pulse;

/// <summary>A category and immutable context attached to a Pulse logging pipeline.</summary>
public sealed class PulseLogger : IAsyncDisposable
{
    private readonly LoggerRoot root;
    private readonly string? category;
    private readonly ImmutableDictionary<string, JsonElement> context;
    private readonly bool ownsRoot;

    internal PulseLogger(LoggerRoot root, string? category, bool ownsRoot,
        ImmutableDictionary<string, JsonElement>? context = null)
    {
        this.root = root;
        this.category = category;
        this.ownsRoot = ownsRoot;
        this.context = context ?? ImmutableDictionary.Create<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Returns the current delivery counters.</summary>
    public PulseDeliveryStats DeliveryStats => root.Stats;

    /// <summary>Returns whether severity and category rules allow the event.</summary>
    public bool IsEnabled(PulseLevel level) => !DeliveryContext.Active.Value && root.Current?.Enabled(category, level) == true;

    /// <summary>Returns a category bound to the same destinations.</summary>
    public PulseLogger For(string category)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(category);
        return new(root, category, false, context);
    }

    /// <summary>Returns a category named for a CLR type.</summary>
    public PulseLogger For<T>() => For(typeof(T).FullName ?? typeof(T).Name);

    /// <summary>Returns a logger with one additional immutable property.</summary>
    public PulseLogger With(string key, object? value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        var capture = new EventCapture(root.Current?.Options ?? Pulse.DefaultOptions);
        return new(root, category, ownsRoot, context.SetItem(capture.Key(key), capture.Value(key, value)));
    }

    /// <summary>Pushes an immutable property for the current asynchronous call context.</summary>
    public IDisposable BeginScope(string key, object? value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        var capture = new EventCapture(root.Current?.Options ?? Pulse.DefaultOptions);
        return Scopes.Begin(ImmutableDictionary.Create<string, JsonElement>(StringComparer.OrdinalIgnoreCase)
            .Add(capture.Key(key), capture.Value(key, value)));
    }

    /// <summary>Pushes structured properties for the current asynchronous call context.</summary>
    public IDisposable BeginScope(IEnumerable<KeyValuePair<string, object?>> properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        var options = root.Current?.Options ?? Pulse.DefaultOptions;
        return Scopes.Begin(CaptureProperties(properties, options));
    }

    /// <summary>Writes a trace event.</summary>
    public void Trace(string message, params object?[] args) => Log(PulseLevel.Trace, message, args);
    /// <summary>Writes a debugging event.</summary>
    public void Debug(string message, params object?[] args) => Log(PulseLevel.Debug, message, args);
    /// <summary>Writes an informational event.</summary>
    public void Info(string message, params object?[] args) => Log(PulseLevel.Info, message, args);
    /// <summary>Writes a success event.</summary>
    public void Success(string message, params object?[] args) => Log(PulseLevel.Success, message, args);
    /// <summary>Writes a warning event.</summary>
    public void Warning(string message, params object?[] args) => Log(PulseLevel.Warning, message, args);
    /// <summary>Writes an error event.</summary>
    public void Error(string message, params object?[] args) => Log(PulseLevel.Error, message, args);
    /// <summary>Writes an error event with a bounded exception snapshot.</summary>
    public void Error(Exception exception, string? message = null, params object?[] args) =>
        Log(PulseLevel.Error, exception, message, args);
    /// <summary>Writes a critical event.</summary>
    public void Critical(string message, params object?[] args) => Log(PulseLevel.Critical, message, args);
    /// <summary>Writes a critical event with a bounded exception snapshot.</summary>
    public void Critical(Exception exception, string? message = null, params object?[] args) =>
        Log(PulseLevel.Critical, exception, message, args);

    /// <summary>Writes a message template with positional values bound to named placeholders.</summary>
    public void Log(PulseLevel level, string message, params object?[] args) => Publish(level, message, args, null, null, null);

    /// <summary>Writes an exception with an optional message template.</summary>
    public void Log(PulseLevel level, Exception exception, string? message = null, params object?[] args)
    {
        ArgumentNullException.ThrowIfNull(exception);
        Publish(level, message ?? "An exception occurred", args, exception, null, null);
    }

    /// <summary>Writes a preformatted message and a separate template and structured state.</summary>
    public void LogEvent(PulseLevel level, string message, string? template, IEnumerable<KeyValuePair<string, object?>> properties,
        Exception? exception = null) => Publish(level, message, [], exception, properties, template);

    /// <summary>Writes a message with the caller member, source file name, and line number.</summary>
    public void LogCaller(PulseLevel level, string message, [CallerMemberName] string member = "",
        [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        if (IsEnabled(level))
            LogEvent(level, message, message, new Dictionary<string, object?>
            {
                ["CallerMember"] = member,
                ["SourceFile"] = Path.GetFileName(file),
                ["SourceLine"] = line
            });
    }

    /// <summary>Waits for destinations to process the work accepted before their flush barriers.</summary>
    public Task FlushAsync(CancellationToken cancellationToken = default) => DeliveryContext.Active.Value
        ? throw new InvalidOperationException("Pulse cannot flush from a logging callback.")
        : root.Flush().WaitAsync(cancellationToken);

    /// <summary>Drains and closes destinations owned by this logger. Category views only flush.</summary>
    public Task ShutdownAsync(CancellationToken cancellationToken = default) => DeliveryContext.Active.Value
        ? throw new InvalidOperationException("Pulse cannot shut down from a logging callback.")
        : (ownsRoot ? root.Stop() : root.Flush()).WaitAsync(cancellationToken);

    /// <inheritdoc />
    public ValueTask DisposeAsync() => new(ShutdownAsync());

    private void Publish(PulseLevel level, string message, object?[] args, Exception? exception,
        IEnumerable<KeyValuePair<string, object?>>? properties, string? separateTemplate)
    {
        if (DeliveryContext.Active.Value)
            return;
        LoggerPipeline pipeline;
        while (true)
        {
            if (root.Current is not { } current || !current.Enabled(category, level))
                return;
            if (!current.Enter())
                continue;
            pipeline = current;
            break;
        }

        DeliveryContext.Active.Value = true;
        try
        {
            var settings = pipeline.Options;
            var capture = new EventCapture(settings);
            var snapshot = ImmutableDictionary.CreateBuilder<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
            Copy(Scopes.Values());
            if (context.Count != 0)
                Copy(context);
            if (properties is not null)
            {
                foreach (var item in properties.Take(settings.MaxValueItems))
                    snapshot[capture.Key(item.Key)] = capture.Value(item.Key, item.Value);
            }

            message ??= "";
            var template = separateTemplate ?? message;
            if (message.Length > settings.MaxStringLength)
                message = message[..settings.MaxStringLength];
            // Formatted adapter messages can contain structured values which must be redacted before delivery.
            var rendered = properties is null
                ? Templates.Render(message, args ?? [], capture, snapshot)
                : AdapterMessage(message, template, snapshot, capture);
            var activity = Activity.Current;
            var tracing = activity?.IdFormat == ActivityIdFormat.W3C;
            var correlation = snapshot.TryGetValue("CorrelationId", out var id)
                ? id.ValueKind == JsonValueKind.String ? id.GetString() : id.GetRawText()
                : activity?.GetBaggageItem("CorrelationId");
            pipeline.Publish(new PulseEvent(Guid.NewGuid(), DateTimeOffset.UtcNow, level, rendered,
                capture.Text(template), Safe(category), Safe(settings.Application), Safe(settings.Environment),
                settings.IncludeMachineName ? Safe(System.Environment.MachineName) : null,
                System.Environment.ProcessId, System.Environment.CurrentManagedThreadId,
                tracing ? activity!.TraceId.ToHexString() : null, tracing ? activity!.SpanId.ToHexString() : null,
                Safe(correlation), snapshot.ToImmutable(), exception is null ? null : capture.Exception(exception)));

            void Copy(IEnumerable<KeyValuePair<string, JsonElement>> values)
            {
                foreach (var item in values.Take(settings.MaxValueItems * 2))
                    snapshot[item.Key] = capture.Value(item.Key, item.Value);
            }

            string? Safe(string? text) => text is null ? null : capture.Text(text);
        }
        catch (Exception ex) when (EventCapture.IsCaptureFailure(ex))
        {
            Diagnostic.Emit(pipeline.Options.Diagnostics, "Pipeline", "capture", ex);
        }
        finally
        {
            DeliveryContext.Active.Value = false;
            pipeline.Exit();
        }
    }

    private static string AdapterMessage(string message, string template,
        ImmutableDictionary<string, JsonElement>.Builder properties, EventCapture capture)
    {
        if (Templates.TryRenderNamed(template, properties, capture, out var rendered))
            return rendered;
        // The adapter cannot safely infer which text was produced from rejected keys.
        return properties.Any(property => capture.IsSecret(property.Key) ||
            property.Value.ValueKind is JsonValueKind.Array or JsonValueKind.Object)
            ? capture.Text(template)
            : capture.Text(message);
    }

    internal static ImmutableDictionary<string, JsonElement> CaptureProperties(IEnumerable<KeyValuePair<string, object?>> values, PulseOptions settings)
    {
        var builder = ImmutableDictionary.CreateBuilder<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        var capture = new EventCapture(settings);
        foreach (var item in values.Take(settings.MaxValueItems))
            builder[capture.Key(item.Key)] = capture.Value(item.Key, item.Value);
        return builder.ToImmutable();
    }
}
