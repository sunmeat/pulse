using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using Microsoft.Extensions.Logging;
using Sunmeat.Pulse;
using ZLogger;

BenchmarkSwitcher.FromAssembly(typeof(FrontendBenchmarks).Assembly).Run(args);

[MemoryDiagnoser]
public class FrontendBenchmarks
{
    [Params("Pulse", "Serilog", "NLog", "log4net", "MEL", "ZLogger")]
    public string Library { get; set; } = "";

    private Action disabled = null!;
    private Action structured = null!;
    private Action close = null!;

    [GlobalSetup]
    public void Setup()
    {
        switch (Library)
        {
            case "Pulse":
                var pulse = Pulse.Create(configure: options => options.WriteTo.Debug());
                disabled = () => pulse.Debug("Ignored");
                structured = () => pulse.Info("Processed {Count}", 42);
                close = () => pulse.ShutdownAsync().GetAwaiter().GetResult();
                break;
            case "Serilog":
                var serilog = new Serilog.LoggerConfiguration().WriteTo.Sink(new SerilogDiscard()).CreateLogger();
                disabled = () => serilog.Debug("Ignored");
                structured = () => serilog.Information("Processed {Count}", 42);
                close = serilog.Dispose;
                break;
            case "NLog":
                var factory = new NLog.LogFactory();
                var configuration = new NLog.Config.LoggingConfiguration();
                configuration.AddRule(NLog.LogLevel.Info, NLog.LogLevel.Fatal, new NLog.Targets.NullTarget());
                factory.Configuration = configuration;
                var nlog = factory.GetLogger("Benchmark");
                disabled = () => nlog.Debug("Ignored");
                structured = () => nlog.Info("Processed {Count}", 42);
                close = factory.Dispose;
                break;
            case "log4net":
                var name = Guid.NewGuid().ToString("N");
                var repository = log4net.LogManager.CreateRepository(name);
                log4net.Config.BasicConfigurator.Configure(repository, new Log4netDiscard());
                repository.Threshold = log4net.Core.Level.Info;
                var log4netLogger = log4net.LogManager.GetLogger(name, "Benchmark");
                disabled = () => log4netLogger.Debug("Ignored");
                structured = () => log4netLogger.InfoFormat("Processed {0}", 42);
                close = repository.Shutdown;
                break;
            case "MEL":
            case "ZLogger":
                var provider = LoggerFactory.Create(builder =>
                {
                    builder.SetMinimumLevel(LogLevel.Information);
                    if (Library == "ZLogger")
                        builder.AddZLoggerStream(Stream.Null);
                    else
                        builder.AddProvider(new MicrosoftDiscard());
                });
                var logger = provider.CreateLogger("Benchmark");
                if (Library == "ZLogger")
                {
                    disabled = () => logger.ZLogDebug($"Ignored");
                    structured = () => logger.ZLogInformation($"Processed {42}");
                }
                else
                {
                    disabled = () => logger.LogDebug("Ignored");
                    structured = () => logger.LogInformation("Processed {Count}", 42);
                }
                close = provider.Dispose;
                break;
            default:
                throw new InvalidOperationException("Unknown benchmark library.");
        }
    }

    [Benchmark]
    public void DisabledCall() => disabled();

    [Benchmark]
    public void StructuredCall() => structured();

    [GlobalCleanup]
    public void Cleanup() => close();

    private sealed class Log4netDiscard : log4net.Appender.AppenderSkeleton
    {
        protected override void Append(log4net.Core.LoggingEvent loggingEvent) { }
    }

    private sealed class SerilogDiscard : Serilog.Core.ILogEventSink
    {
        public void Emit(Serilog.Events.LogEvent logEvent) { }
    }

    private sealed class MicrosoftDiscard : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new DiscardLogger();

        public void Dispose() { }

        private sealed class DiscardLogger : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            { }
        }
    }
}

[MemoryDiagnoser]
public class PipelineBenchmarks
{
    private PulseLogger file = null!;
    private PulseLogger queue = null!;
    private string directory = "";

    [GlobalSetup]
    public void Setup()
    {
        directory = Directory.CreateTempSubdirectory("pulse-benchmark-").FullName;
        file = Pulse.Create(configure: options =>
        {
            var sink = options.WriteTo.File(Path.Combine(directory, "bench.jsonl"));
            sink.Overflow = PulseOverflow.Wait;
            sink.BatchSize = 64;
        });
        queue = Pulse.Create(configure: options => options.WriteTo.Callback((_, _) => ValueTask.CompletedTask,
            sink => { sink.Capacity = 4096; sink.Overflow = PulseOverflow.Wait; }));
    }

    [Benchmark]
    public void Enqueue() => queue.Info("Processed {Count}", 42);

    [Benchmark]
    public async Task WriteAndFlush()
    {
        file.Info("Processed {Count}", 42);
        await file.FlushAsync();
    }

    [Benchmark(OperationsPerInvoke = 64)]
    public async Task FileBatch()
    {
        for (var i = 0; i < 64; i++)
            file.Info("Processed {Count}", 42);
        await file.FlushAsync();
    }

    [Benchmark(OperationsPerInvoke = 64)]
    public async Task ParallelFileBatch()
    {
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
        {
            for (var i = 0; i < 16; i++)
                file.Info("Processed {Count}", 42);
        })));
        await file.FlushAsync();
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        file.ShutdownAsync().GetAwaiter().GetResult();
        queue.ShutdownAsync().GetAwaiter().GetResult();
        Directory.Delete(directory, recursive: true);
    }
}
