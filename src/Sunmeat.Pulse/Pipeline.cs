namespace Sunmeat.Pulse;

internal sealed class LoggerPipeline
{
    private readonly Destination[] destinations;
    private readonly DeliveryCounters counters = new();
    private readonly object gate = new();
    private readonly TaskCompletionSource idle = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task? stop;
    private int active;
    private int minimum;

    public LoggerPipeline(PulseOptions settings, Task? startAfter = null)
    {
        Options = settings.Freeze();
        minimum = (int)Options.MinimumLevel;
        var registrations = settings.WriteTo.Definitions;
        if (registrations.Count == 0)
        {
            destinations = [new Destination("Console", new ConsoleSink(settings.Console), new PulseSinkOptions(), null,
                counters, Options.Diagnostics)];
            return;
        }

        var built = new List<Destination>();
        try
        {
            foreach (var entry in registrations)
            {
                var options = entry.Options.Freeze();
                var sink = entry.Immediate && entry.Name == "Console" ? new ConsoleSink(settings.Console) : entry.Factory();
                try
                {
                    var fallback = options.FallbackTo.Factory?.Invoke();
                    built.Add(new Destination(entry.Name, sink, options, fallback, counters, Options.Diagnostics, startAfter));
                }
                catch
                {
                    _ = DeliveryContext.Start(() => sink.DisposeAsync().AsTask());
                    throw;
                }
            }
        }
        catch
        {
            _ = DeliveryContext.Start(() => Task.WhenAll(built.Select(item => item.Stop())));
            throw;
        }
        destinations = [.. built];
    }

    public PulseOptions Options { get; }

    public PulseLevel Minimum
    {
        get => (PulseLevel)Volatile.Read(ref minimum);
        set
        {
            if (value is < PulseLevel.Trace or > PulseLevel.None)
                throw new ArgumentOutOfRangeException(nameof(value));
            Volatile.Write(ref minimum, (int)value);
        }
    }

    public PulseDeliveryStats Stats => counters.Snapshot();

    public bool Enabled(string? category, PulseLevel level)
    {
        if (level is < PulseLevel.Trace or >= PulseLevel.None || !Options.IsCategoryEnabled(category, level, Minimum))
            return false;
        foreach (var destination in destinations)
        {
            if (destination.Enabled(level))
                return true;
        }
        return false;
    }

    public bool Enter()
    {
        lock (gate)
        {
            if (stop is not null)
                return false;
            active++;
            return true;
        }
    }

    public void Exit()
    {
        lock (gate)
        {
            active--;
            if (active == 0 && stop is not null)
                idle.TrySetResult();
        }
    }

    public void Publish(PulseEvent item)
    {
        try
        {
            if (Options.Filter?.Invoke(item) == false)
                return;
        }
        catch (Exception ex) when (EventCapture.IsCaptureFailure(ex))
        {
            counters.Fail();
            Diagnostic.Emit(Options.Diagnostics, "Pipeline", "filter", ex);
            return;
        }
        foreach (var destination in destinations)
            destination.Publish(item);
    }

    public async Task Flush()
    {
        await Task.WhenAll(destinations.Select(destination => destination.Flush())).ConfigureAwait(false);
        CheckStrict();
    }

    public Task Stop()
    {
        lock (gate)
        {
            stop ??= Drain();
            if (active == 0)
                idle.TrySetResult();
            return stop;
        }
    }

    private async Task Drain()
    {
        await idle.Task.ConfigureAwait(false);
        await Task.WhenAll(destinations.Select(destination => destination.Stop())).ConfigureAwait(false);
        CheckStrict();
    }

    private void CheckStrict()
    {
        var stats = Stats;
        if (Options.StrictDelivery && (stats.Dropped != 0 || stats.Failed != 0))
            throw new PulseDeliveryException();
    }
}

internal sealed class LoggerRoot
{
    private readonly object sync = new();
    private readonly List<Task> retired = [];
    private LoggerPipeline? current;
    private Task? stopped;
    private PulseDeliveryStats lastStats = new(0, 0, 0);

    public LoggerRoot(PulseOptions options) => current = new LoggerPipeline(options);

    public LoggerPipeline? Current => Volatile.Read(ref current);
    public PulseDeliveryStats Stats => Current?.Stats ?? Volatile.Read(ref lastStats);

    public void Configure(PulseOptions options)
    {
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        LoggerPipeline next;
        try { next = new LoggerPipeline(options, start.Task); }
        catch
        {
            start.TrySetResult();
            throw;
        }

        lock (sync)
        {
            var previous = Interlocked.Exchange(ref current, next);
            if (previous is not null)
                retired.Add(previous.Stop());
            if (stopped is not null)
                retired.Add(stopped);
            stopped = null;
            retired.RemoveAll(task => task.IsCompletedSuccessfully);
            if (retired.Count == 0)
                start.TrySetResult();
            else
                _ = OpenAfter(Task.WhenAll(retired), start);
        }
    }

    private static async Task OpenAfter(Task predecessor, TaskCompletionSource start)
    {
        try { await predecessor.ConfigureAwait(false); }
        catch (Exception ex) when (EventCapture.IsCaptureFailure(ex)) { }
        finally { start.TrySetResult(); }
    }

    private async Task StopAndRemember(LoggerPipeline pipeline)
    {
        try { await pipeline.Stop().ConfigureAwait(false); }
        finally { Volatile.Write(ref lastStats, pipeline.Stats); }
    }

    public Task Flush()
    {
        lock (sync)
        {
            if (stopped is not null)
                return stopped;
            return Task.WhenAll(retired.Append(Current?.Flush() ?? Task.CompletedTask));
        }
    }

    public Task Stop()
    {
        lock (sync)
        {
            if (stopped is not null)
                return stopped;
            if (Interlocked.Exchange(ref current, null) is { } previous)
                retired.Add(StopAndRemember(previous));
            stopped = Task.WhenAll(retired);
            retired.Clear();
            return stopped;
        }
    }
}
