# Custom destinations

Implement `IPulseSink.WriteAsync` and register a factory that creates an independent destination. Lifecycle hooks cover initialization, batch writes, flush and asynchronous disposal. Calls to a destination are serialized. A retry may call initialization again after it throws.

```csharp
await using var log = Pulse.Create(configure: options =>
    options.WriteTo.Sink("Sample", () => new SampleSink(),
        sink => sink.MinimumLevel = PulseLevel.Warning));
log.Warning("Needs review");

sealed class SampleSink : IPulseSink
{
    public ValueTask WriteAsync(PulseEvent item, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Console.WriteLine(item.Id);
        return ValueTask.CompletedTask;
    }
}
```

Callers can add a fallback with `sink.FallbackTo.Sink(factory)` or `File(path)`. Sinks receive already redacted snapshots. Use a separate diagnostic channel for sink errors. Recursive Pulse logging inside a callback is suppressed.
