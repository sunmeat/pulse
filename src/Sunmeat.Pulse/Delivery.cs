namespace Sunmeat.Pulse;

internal sealed class DeliveryCounters
{
    private long dropped;
    private long failed;
    private long recovered;

    public void Drop() => Interlocked.Increment(ref dropped);
    public void Fail(int count = 1) => Interlocked.Add(ref failed, count);
    public void Recover(int count) => Interlocked.Add(ref recovered, count);
    public PulseDeliveryStats Snapshot() => new(Interlocked.Read(ref dropped), Interlocked.Read(ref failed),
        Interlocked.Read(ref recovered));
}

internal static class DeliveryContext
{
    public static readonly AsyncLocal<bool> Active = new();

    public static Task Start(Func<Task> action)
    {
        if (ExecutionContext.IsFlowSuppressed())
            return Task.Run(action);
        using (ExecutionContext.SuppressFlow())
            return Task.Run(action);
    }
}

internal sealed class Destination
{
    private readonly string name;
    private readonly IPulseSink sink;
    private readonly PulseSinkOptions options;
    private readonly DeliveryCounters counters;
    private readonly Action<PulseDiagnostic>? report;
    private readonly SinkWorker? worker;

    public Destination(string name, IPulseSink sink, PulseSinkOptions options, IPulseSink? fallback,
        DeliveryCounters counters, Action<PulseDiagnostic>? report, Task? startAfter = null)
    {
        this.name = name;
        this.sink = sink;
        this.options = options;
        this.counters = counters;
        this.report = report;

        if (sink is not IImmediateSink || fallback is not null || options.RetryCount != 0)
            worker = new SinkWorker(name, sink, options, fallback, counters, report, startAfter);
    }

    public bool Enabled(PulseLevel level) => level >= options.MinimumLevel;

    public void Publish(PulseEvent item)
    {
        if (!Enabled(item.Level))
            return;
        try
        {
            if (options.Filter?.Invoke(item) == false)
                return;
            if (worker is null)
                ((IImmediateSink)sink).Write(item);
            else
                worker.Publish(item);
        }
        catch (Exception ex) when (EventCapture.IsCaptureFailure(ex))
        {
            counters.Fail();
            Diagnostic.Emit(report, name, "write", ex);
        }
    }

    public Task Flush() => worker?.Flush() ?? Task.CompletedTask;

    public Task Stop() => worker?.Stop() ?? sink.DisposeAsync().AsTask();
}

internal static class Diagnostic
{
    public static void Emit(Action<PulseDiagnostic>? report, string name, string operation, Exception? reason = null)
    {
        if (report is null)
            return;
        try { report(new PulseDiagnostic(name, operation, reason?.GetType().Name)); }
        catch (Exception ex) when (EventCapture.IsCaptureFailure(ex)) { }
    }
}

internal sealed class SinkWorker
{
    private sealed record Entry(PulseEvent? Event, TaskCompletionSource? Barrier);
    private readonly LinkedList<Entry> queue = new();
    private readonly SemaphoreSlim wake = new(0, 1);
    private readonly IPulseSink sink;
    private readonly PulseSinkOptions options;
    private readonly DeliveryCounters counters;
    private readonly Action<PulseDiagnostic>? report;
    private readonly string name;
    private readonly SinkWorker? fallback;
    private readonly bool isFallback;
    private readonly Task process;
    private bool stopping;
    private bool initialized;
    private int pending;

    public SinkWorker(string name, IPulseSink sink, PulseSinkOptions options, IPulseSink? fallback,
        DeliveryCounters counters, Action<PulseDiagnostic>? report, Task? startAfter = null, bool isFallback = false)
    {
        this.name = name;
        this.sink = sink;
        this.options = options;
        this.counters = counters;
        this.report = report;
        this.isFallback = isFallback;
        if (fallback is not null)
            this.fallback = new SinkWorker(name + " fallback", fallback,
                new PulseSinkOptions { Capacity = options.Capacity, BatchSize = options.BatchSize, FlushInterval = options.FlushInterval },
                null, counters, report, startAfter, true);
        process = DeliveryContext.Start(async () =>
        {
            if (startAfter is not null)
                await startAfter.ConfigureAwait(false);
            await Run().ConfigureAwait(false);
        });
    }

    public void Publish(PulseEvent item)
    {
        var accepted = Offer(item, options.Overflow, out var evicted);
        if (evicted)
            Dropped();
        if (!accepted && !(options.Overflow == PulseOverflow.Fallback && fallback is not null &&
                           fallback.Offer(item, PulseOverflow.DropNewest, out _)))
            Dropped();
    }

    public Task Flush()
    {
        lock (queue)
        {
            if (stopping)
                return process;
            if (queue.Last?.Value.Barrier is { } existing)
                return existing.Task;
            var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            queue.AddLast(new Entry(null, signal));
            Wake();
            return signal.Task;
        }
    }

    public Task Stop()
    {
        lock (queue)
        {
            stopping = true;
            Monitor.PulseAll(queue);
            if (!process.IsCompleted)
                Wake();
        }
        return process;
    }

    private bool Offer(PulseEvent item, PulseOverflow overflow, out bool evicted)
    {
        lock (queue)
        {
            evicted = false;
            while (!stopping && pending == options.Capacity && overflow == PulseOverflow.Wait)
                Monitor.Wait(queue);
            if (stopping)
                return false;

            if (pending == options.Capacity)
            {
                var candidate = EvictionCandidate(item.Level, overflow);
                if (candidate is null)
                    return false;
                queue.Remove(candidate);
                pending--;
                evicted = true;
            }

            pending++;
            queue.AddLast(new Entry(item, null));
            Wake();
            return true;
        }
    }

    private LinkedListNode<Entry>? EvictionCandidate(PulseLevel level, PulseOverflow overflow)
    {
        if (overflow is not (PulseOverflow.DropOldest or PulseOverflow.PrioritizeSeverity))
            return null;
        LinkedListNode<Entry>? lowest = null;
        for (var current = queue.First; current is not null; current = current.Next)
        {
            if (current.Value.Event is not { } item)
                continue;
            if (overflow == PulseOverflow.DropOldest)
                return current;
            if (item.Level < level && (lowest is null || item.Level < lowest.Value.Event!.Level))
                lowest = current;
        }
        return lowest;
    }

    private void Wake()
    {
        if (wake.CurrentCount == 0)
            wake.Release();
    }

    private void Dropped()
    {
        counters.Drop();
        Diagnostic.Emit(report, name, "overflow");
    }

    private async Task Run()
    {
        DeliveryContext.Active.Value = true;
        var batch = new List<PulseEvent>(Math.Min(options.BatchSize, options.Capacity));
        var lastFlush = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            while (true)
            {
                TaskCompletionSource? barrier = null;
                lock (queue)
                {
                    while (queue.First is { } next)
                    {
                        if (next.Value.Barrier is not null)
                        {
                            if (batch.Count == 0)
                            {
                                barrier = next.Value.Barrier;
                                queue.RemoveFirst();
                            }
                            break;
                        }

                        if (batch.Count == options.BatchSize)
                            break;
                        batch.Add(next.Value.Event!);
                        queue.RemoveFirst();
                        pending--;
                    }
                    if (batch.Count != 0)
                        Monitor.PulseAll(queue);
                    else if (barrier is null && stopping)
                        break;
                }

                if (batch.Count != 0)
                {
                    await Write(batch).ConfigureAwait(false);
                    batch.Clear();
                }

                var interval = options.FlushInterval;
                if (barrier is not null || interval is { } period && initialized &&
                    System.Diagnostics.Stopwatch.GetElapsedTime(lastFlush) >= period)
                {
                    await FlushSinks().ConfigureAwait(false);
                    lastFlush = System.Diagnostics.Stopwatch.GetTimestamp();
                    barrier?.TrySetResult();
                }

                lock (queue)
                {
                    if (queue.Count != 0 || stopping)
                        continue;
                }

                if (interval is { } wait && initialized)
                    await wake.WaitAsync(wait).ConfigureAwait(false);
                else
                    await wake.WaitAsync().ConfigureAwait(false);
            }

            await FlushSinks().ConfigureAwait(false);
        }
        finally
        {
            if (fallback is not null)
                await fallback.Stop().ConfigureAwait(false);
            try { await sink.DisposeAsync().ConfigureAwait(false); }
            catch (Exception ex) when (EventCapture.IsCaptureFailure(ex))
            {
                counters.Fail();
                Diagnostic.Emit(report, name, "dispose", ex);
            }
        }
    }

    private async Task Write(List<PulseEvent> batch)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                if (!initialized)
                {
                    await sink.InitializeAsync(CancellationToken.None).ConfigureAwait(false);
                    initialized = true;
                }

                await sink.WriteBatchAsync(batch, CancellationToken.None).ConfigureAwait(false);
                if (isFallback)
                    counters.Recover(batch.Count);
                return;
            }
            catch (Exception ex) when (EventCapture.IsCaptureFailure(ex))
            {
                Diagnostic.Emit(report, name, "write", ex);
                if (attempt >= options.RetryCount)
                    break;
                var delay = Math.Min(30_000, options.RetryDelay.TotalMilliseconds * (1 << attempt));
                await Task.Delay(TimeSpan.FromMilliseconds(delay)).ConfigureAwait(false);
            }
        }

        var failed = 0;
        foreach (var item in batch)
        {
            if (fallback is null || !fallback.Offer(item, PulseOverflow.DropNewest, out _))
                failed++;
        }
        counters.Fail(failed);
    }

    private async Task FlushSinks()
    {
        if (initialized)
        {
            try { await sink.FlushAsync(CancellationToken.None).ConfigureAwait(false); }
            catch (Exception ex) when (EventCapture.IsCaptureFailure(ex))
            {
                counters.Fail();
                Diagnostic.Emit(report, name, "flush", ex);
            }
        }
        if (fallback is not null)
            await fallback.Flush().ConfigureAwait(false);
    }
}
