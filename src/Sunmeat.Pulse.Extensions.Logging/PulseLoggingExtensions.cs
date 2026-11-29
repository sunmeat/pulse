using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Sunmeat.Pulse;

/// <summary>Integrates Pulse with the standard .NET logging builder.</summary>
public static class PulseLoggingExtensions
{
    /// <summary>Registers a Pulse provider. Additional calls extend its configuration without duplicating the provider.</summary>
    public static ILoggingBuilder AddPulse(this ILoggingBuilder builder, Action<PulseOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (configure is not null)
            builder.Services.AddSingleton(new PulseSetup(configure));
        builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<ILoggerProvider, PulseLoggerProvider>());
        builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, PulseLoggingLifetime>());
        return builder;
    }

    /// <summary>Flushes all Pulse providers owned by the supplied services.</summary>
    public static async Task FlushPulseAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        await Task.WhenAll(services.GetServices<ILoggerProvider>().OfType<PulseLoggerProvider>()
            .Select(provider => provider.FlushAsync(cancellationToken))).ConfigureAwait(false);
    }
}

internal sealed record PulseSetup(Action<PulseOptions> Configure);

internal sealed class PulseLoggingLifetime(IEnumerable<ILoggerProvider> providers) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StopAsync(CancellationToken cancellationToken) =>
        Task.WhenAll(providers.OfType<PulseLoggerProvider>().Select(provider => provider.FlushAsync(cancellationToken)));
}

[ProviderAlias("Pulse")]
internal sealed class PulseLoggerProvider : ILoggerProvider, ISupportExternalScope, IAsyncDisposable
{
    private readonly PulseLogger logger;
    private IExternalScopeProvider scopes = new LoggerExternalScopeProvider();

    public PulseLoggerProvider(IEnumerable<PulseSetup> configuration) => logger = Pulse.Create(configure: options =>
    {
        foreach (var setup in configuration)
            setup.Configure(options);
    });

    public ILogger CreateLogger(string categoryName) => new Adapter(this, logger.For(categoryName));
    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => Volatile.Write(ref scopes, scopeProvider);
    public Task FlushAsync(CancellationToken cancellationToken) => logger.FlushAsync(cancellationToken);
    public ValueTask DisposeAsync() => logger.DisposeAsync();

    public void Dispose()
    {
        // ILoggerProvider is synchronously disposable. Hosting callers can flush or dispose asynchronously.
        var shutdown = logger.ShutdownAsync();
        if (!shutdown.IsCompletedSuccessfully)
        {
            _ = shutdown.ContinueWith(task => _ = task.Exception, CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
    }

    private sealed class Adapter(PulseLoggerProvider provider, PulseLogger category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull =>
            Volatile.Read(ref provider.scopes).Push(state);

        public bool IsEnabled(LogLevel logLevel) => category.IsEnabled(Map(logLevel));

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            ArgumentNullException.ThrowIfNull(formatter);
            if (!IsEnabled(logLevel))
                return;

            var fields = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            Volatile.Read(ref provider.scopes).ForEachScope(static (scope, values) =>
            {
                if (scope is IEnumerable<KeyValuePair<string, object?>> structured)
                {
                    foreach (var entry in structured.Take(32))
                    {
                        if (values.Count < 32 && entry.Key != "{OriginalFormat}")
                            values[entry.Key] = entry.Value;
                    }
                }
                else if (scope is string name)
                {
                    values["Scope"] = name;
                }
            }, fields);
            if (eventId.Id != 0)
                fields["EventId"] = eventId.Id;
            if (eventId.Name is not null)
                fields["EventName"] = eventId.Name;
            string? template = null;
            if (state is IEnumerable<KeyValuePair<string, object?>> properties)
            {
                foreach (var item in properties.Take(64))
                {
                    if (item.Key == "{OriginalFormat}")
                        template = item.Value as string;
                    else
                        fields[item.Key] = item.Value;
                }
            }

            var message = template ?? formatter(state, exception);
            category.LogEvent(Map(logLevel), message, template, fields, exception);
        }

        private static PulseLevel Map(LogLevel level) => level switch
        {
            LogLevel.Trace => PulseLevel.Trace,
            LogLevel.Debug => PulseLevel.Debug,
            LogLevel.Information => PulseLevel.Info,
            LogLevel.Warning => PulseLevel.Warning,
            LogLevel.Error => PulseLevel.Error,
            LogLevel.Critical => PulseLevel.Critical,
            _ => PulseLevel.None
        };
    }
}
