using System.Diagnostics;
using Sunmeat.Pulse;

var directory = args is ["--capture", var target] ? Path.GetFullPath(target) :
    Path.Combine(Path.GetTempPath(), "pulse-playground-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(directory);

if (args is ["--capture", _])
{
    await CaptureDocumentation(directory);
    return;
}

SetTheme(PulseTheme.Default);
while (true)
{
    Pulse.Header("Sunmeat.Pulse Playground");
    Console.WriteLine("""
         1. Log levels                 9. File formats
         2. Terminal themes          10. HTML reports
         3. Structured logging       11. File rotation
         4. Tables and panels        12. SQLite logging
         5. Object inspection        13. Async logging
         6. Progress bars            14. Custom sinks
         7. Exception logging        15. Performance demonstration
         8. Execution timing
         0. Exit
        """);
    Console.Write("Select an example: ");
    switch (Console.ReadLine())
    {
        case null or "0":
            await Pulse.ShutdownAsync();
            return;
        case "1": Levels(); break;
        case "2":
            Console.WriteLine(string.Join(", ", PulseTheme.All.Keys));
            Console.Write("Theme: ");
            if (Console.ReadLine() is { } name && PulseTheme.All.TryGetValue(name, out var theme))
            {
                SetTheme(theme);
                Levels();
            }
            break;
        case "3":
            Pulse.Info("Order {OrderId} placed by {@Customer}", 28, Customers()[0]);
            break;
        case "4": Tables(); break;
        case "5": Pulse.Dump(Customers()); break;
        case "6":
            using (var progress = Pulse.Progress("Indexing events", 10))
            {
                for (var i = 0; i < 10; i++)
                {
                    await Task.Delay(90);
                    progress.Increment();
                }
            }
            break;
        case "7": Failure(); break;
        case "8":
            await Pulse.MeasureAsync("Loading orders", () => Task.Delay(125));
            break;
        case "9":
            var source = await WriteReport(directory);
            foreach (var extension in new[] { "csv", "xml", "yaml", "toml", "cbor" })
                await Pulse.ExportAsync(source, Path.ChangeExtension(source, extension));
            Pulse.Success("Files exported to {Directory}", directory);
            break;
        case "10":
            await WriteReport(directory);
            Pulse.Success("Report saved to {Directory}", directory);
            break;
        case "11":
            await Rolling(directory);
            break;
        case "12":
            await using (var log = Pulse.Create(configure: options =>
                options.WriteTo.SQLite(Path.Combine(directory, "playground.sqlite"), sqlite => sqlite.CreateTable = true)))
                log.Success("Rediscovery saved for {Name}", "Playground");
            Pulse.Info("Local database saved to {Directory}", directory);
            break;
        case "13":
            await using (var log = Pulse.Create(configure: options =>
                options.WriteTo.Callback(async (entry, token) =>
                {
                    await Task.Delay(30, token);
                    Console.WriteLine(entry.Message);
                })))
            {
                log.Info("Enqueued work from the playground");
                await log.FlushAsync();
            }
            break;
        case "14":
            await using (var logger = Pulse.Create(configure: options => options.WriteTo.Sink("Count", () => new CountSink())))
            {
                logger.Info("One event");
                logger.Warning("Another event");
            }
            break;
        case "15":
            var count = 20_000;
            var buffer = Pulse.CreateMemorySink();
            await using (var logger = Pulse.CreateLogger().WriteTo(buffer).Build())
            {
                var started = Stopwatch.GetTimestamp();
                for (var i = 0; i < count; i++)
                    logger.Info("Event {Index}", i);
                Pulse.Info("Captured {Count} events in {Elapsed:F1} ms", count, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            }
            break;
        default: Console.WriteLine("Choose an item from the menu."); break;
    }
}

static void SetTheme(PulseConsoleTheme theme, TextWriter? writer = null) => Pulse.Configure(options =>
{
    options.MinimumLevel = PulseLevel.Trace;
    options.Console.Theme = theme;
    options.Console.Width = 96;
    if (writer is not null)
    {
        options.Console.Writer = writer;
        options.Console.ColorMode = PulseColorMode.TrueColor;
        options.Console.Unicode = true;
    }
});

static void Levels()
{
    Pulse.Trace("Resolving dependencies…");
    Pulse.Debug("Configuration loaded");
    Pulse.Info("Application started");
    Pulse.Success("Database connected in {Ms} ms", 127);
    Pulse.Warning("Memory usage reached {Percent}%", 85);
    Pulse.Error("Connection timeout");
    Pulse.Critical("Service unavailable");
}

static void Tables()
{
    Pulse.Panel("Three orders are ready for processing.", "Orders");
    Pulse.Table(Customers(), settings => settings.Labels["Name"] = "Customer");
}

static Customer[] Customers() => [
    new("Olena", 42, "Kyiv", "example-secret"),
    new("Maksym", 57, "Lviv", "example-secret"),
    new("Iryna", 86, "Odesa", "example-secret")
];

static void Failure()
{
    try
    {
        throw new InvalidOperationException("Inventory service did not respond.",
            new TimeoutException("A request exceeded the configured timeout."));
    }
    catch (Exception exception)
    {
        Pulse.Error(exception, "Could not refresh the inventory");
    }
}

static async Task<string> WriteReport(string path)
{
    var source = Path.Combine(path, "events.jsonl");
    await using (var log = Pulse.Create(configure: options =>
    {
        options.MinimumLevel = PulseLevel.Trace;
        options.WriteTo.File(source);
    }))
    {
        var web = log.For("Web");
        var catalog = log.For("Catalog");
        web.Info("Application started");
        catalog.Trace("Reading configuration");
        catalog.Debug("Cache key {Key} is empty", "products");
        await Task.Delay(18);
        catalog.Success("Inventory loaded for {Region}", "Ukraine");
        web.Info("Served order {OrderId}", 129);
        await Task.Delay(24);
        web.Warning("Memory usage reached {Percent}%", 85);
        catalog.Error(new TimeoutException("The upstream inventory service timed out."), "Refresh did not finish");
        web.Critical("Health check failed for {Service}", "Inventory");
    }
    await Pulse.ExportAsync(source, Path.Combine(path, "report.html"));
    return source;
}

static async Task Rolling(string path)
{
    var target = Path.Combine(path, "rolling.log");
    await using var log = Pulse.Create(configure: options => options.WriteTo.File(target, file =>
    {
        file.Rolling = RollingInterval.Day;
        file.MaxFileSize = 300;
        file.MaxFileCount = 3;
        file.CompressArchives = true;
    }));
    for (var i = 0; i < 10; i++)
        log.Info("Sample message {Index} with a rolling file", i);
    await log.FlushAsync();
    Pulse.Success("Rolling files saved to {Directory}", path);
}

static async Task CaptureDocumentation(string path)
{
    foreach (var name in new[] { "Default", "Modern", "Nord", "Neon" })
    {
        using var output = new StringWriter();
        SetTheme(PulseTheme.All[name], output);
        Levels();
        await File.WriteAllTextAsync(Path.Combine(path, $"console-{name.ToLowerInvariant()}.ansi"), output.ToString());
    }

    using (var errors = new StringWriter())
    {
        SetTheme(PulseTheme.Nord, errors);
        Failure();
        await File.WriteAllTextAsync(Path.Combine(path, "console-exception.ansi"), errors.ToString());
    }
    using (var table = new StringWriter())
    {
        var original = Console.Out;
        try { Console.SetOut(table); Tables(); }
        finally { Console.SetOut(original); }
        await File.WriteAllTextAsync(Path.Combine(path, "console-table.ansi"), table.ToString());
    }
    await WriteReport(path);
    await Pulse.ShutdownAsync();
}

internal sealed record Customer(string Name, int Id, string City, string Password);

internal sealed class CountSink : IPulseSink
{
    private int count;
    public ValueTask WriteAsync(PulseEvent logEvent, CancellationToken cancellationToken)
    {
        count++;
        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        Console.WriteLine($"Custom sink received {count} events.");
        return ValueTask.CompletedTask;
    }
}
