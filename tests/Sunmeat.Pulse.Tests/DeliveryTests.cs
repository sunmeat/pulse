namespace Sunmeat.Pulse.Tests;

public sealed class DeliveryTests
{
    [Theory]
    [InlineData(PulseOverflow.DropNewest, "old")]
    [InlineData(PulseOverflow.DropOldest, "new")]
    [InlineData(PulseOverflow.PrioritizeSeverity, "new")]
    public async Task AppliesOverflowPolicyWithoutLosingFlushBarrier(PulseOverflow overflow, string kept)
    {
        var first = Signal();
        var resume = Signal();
        var received = new List<string>();
        await using var logger = Pulse.Create(configure: options =>
        {
            options.WriteTo.Callback(async (item, _) =>
            {
                if (item.Message == "active")
                {
                    first.TrySetResult();
                    await resume.Task;
                }
                received.Add(item.Message);
            }, settings => { settings.Overflow = overflow; settings.Capacity = 1; });
        });
        logger.Info("active");
        await first.Task.WaitAsync(TimeSpan.FromSeconds(5));
        logger.Info("old");
        var barrier = logger.FlushAsync();
        logger.Error("new");
        resume.TrySetResult();
        await barrier.WaitAsync(TimeSpan.FromSeconds(5));
        await logger.FlushAsync();
        Assert.Equal(new[] { "active", kept }, received);
        Assert.Equal(1, logger.DeliveryStats.Dropped);
    }

    [Fact]
    public async Task RecoversFailedBatchAndKeepsDiagnosticMessagesSanitized()
    {
        var failed = 0;
        var events = new PulseMemorySink();
        var diagnostics = new List<PulseDiagnostic>();
        await using var logger = Pulse.Create(configure: settings =>
        {
            settings.Diagnostics = diagnostics.Add;
            settings.StrictDelivery = true;
            settings.WriteTo.Callback((_, _) =>
            {
                Interlocked.Increment(ref failed);
                throw new IOException("private connection details");
            }, destination =>
            {
                destination.RetryCount = 2;
                destination.RetryDelay = TimeSpan.Zero;
                destination.FallbackTo.Sink(() => events);
            });
        });
        logger.Info("retry me");
        await logger.FlushAsync();
        Assert.Equal(3, failed);
        Assert.Equal("retry me", Assert.Single(events.Events).Message);
        Assert.Equal(new PulseDeliveryStats(0, 0, 1), logger.DeliveryStats);
        Assert.All(diagnostics, item => Assert.Equal("IOException", item.ExceptionType));
        Assert.DoesNotContain("private", string.Join(",", diagnostics), StringComparison.Ordinal);
    }

    [Fact]
    public async Task StrictModeReportsLossAndDeliverySuppressesRecursiveCalls()
    {
        var fallback = Pulse.CreateMemorySink();
        var logger = Pulse.CreateLogger().WriteTo(fallback).Configure(options =>
        {
            options.StrictDelivery = true;
            options.WriteTo.Callback((_, _) => throw new IOException());
        }).Build();
        logger.Info("one");
        await Assert.ThrowsAsync<PulseDeliveryException>(() => logger.FlushAsync());
        Assert.Equal(1, logger.DeliveryStats.Failed);
        await Assert.ThrowsAsync<PulseDeliveryException>(() => logger.ShutdownAsync());
        await Assert.ThrowsAsync<PulseDeliveryException>(() => logger.ShutdownAsync());

        PulseLogger? recursive = null;
        var captured = Pulse.CreateMemorySink();
        recursive = Pulse.CreateLogger().WriteTo(captured).Configure(options =>
        {
            options.WriteTo.Callback((_, _) =>
            {
                recursive!.Error("recursive");
                return ValueTask.CompletedTask;
            });
        }).Build();
        await using (recursive)
        {
            recursive.Info("single");
            await recursive.FlushAsync();
            Assert.Equal("single", Assert.Single(captured.Events).Message);
        }
    }

    [Fact]
    public async Task FlushCancellationStopsWaitingButDoesNotDiscardWork()
    {
        var started = Signal();
        var release = Signal();
        await using var log = Pulse.Create(configure: options => options.WriteTo.Callback(async (_, _) =>
        {
            started.TrySetResult();
            await release.Task;
        }));
        log.Info("pending");
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        using var canceled = new CancellationTokenSource();
        var wait = log.FlushAsync(canceled.Token);
        await canceled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => wait);
        release.TrySetResult();
        await log.FlushAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(0, log.DeliveryStats.Dropped);
    }

    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
