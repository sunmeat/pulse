using System.Globalization;
using System.Text;
using Sunmeat.Pulse;

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, args) =>
{
    args.Cancel = true;
    cancellation.Cancel();
};
var token = cancellation.Token;

try
{
    switch (args)
    {
        case ["view", var path]:
            await View(path, null, token);
            break;
        case ["search", var path, var query]:
            await View(path, query, token);
            break;
        case ["stats", var path]:
            await Stats(path, token);
            break;
        case ["tail", var path]:
            await Tail(path, follow: false, token);
            break;
        case ["tail", var path, "--follow"]:
            await Tail(path, follow: true, token);
            break;
        case ["convert", var path, var target]:
            await Pulse.ExportAsync(path, target, cancellationToken: token);
            Console.WriteLine("Export completed.");
            break;
        case ["export", var path, "--format", var format]:
            await Pulse.ExportAsync(path, Path.ChangeExtension(path, Extension(format)), cancellationToken: token);
            Console.WriteLine("Export completed.");
            break;
        case ["themes"]:
            foreach (var name in PulseTheme.All.Keys)
                Console.WriteLine(name);
            break;
        case ["demo"]:
            Pulse.Header("Feel the heartbeat of your application.");
            Pulse.Info("Application started");
            Pulse.Success("Processed {Count} records", 42);
            Pulse.Warning("The demonstration uses sample data");
            break;
        case [] or ["--help"] or ["-h"]:
            PrintHelp();
            break;
        default:
            PrintHelp();
            return 2;
    }
    return 0;
}
catch (OperationCanceledException) when (token.IsCancellationRequested)
{
    return 130;
}
catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or System.Text.Json.JsonException)
{
    Console.Error.WriteLine($"The command failed ({error.GetType().Name}). Check the path, format, and input limits.");
    return 1;
}

static void PrintHelp() => Console.WriteLine("""
    Sunmeat.Pulse
      pulse view <file.jsonl>
      pulse tail <file> [--follow]
      pulse search <file.jsonl> <query>
      pulse stats <file.jsonl>
      pulse export <file.jsonl> --format <format>
      pulse convert <file.jsonl> <destination>
      pulse themes
      pulse demo
    """);

static async Task View(string path, string? query, CancellationToken token)
{
    await using var logger = Pulse.Create(configure: options => options.MinimumLevel = PulseLevel.Trace);
    await foreach (var item in Pulse.ReadAsync(path, token))
    {
        if (query is null || item.Message.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            item.Category?.Contains(query, StringComparison.OrdinalIgnoreCase) == true ||
            item.Properties.Any(property => property.Key.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                property.Value.GetRawText().Contains(query, StringComparison.OrdinalIgnoreCase)))
            logger.For(string.IsNullOrWhiteSpace(item.Category) ? "Log" : item.Category).Log(item.Level, item.Message);
    }
}

static async Task Stats(string path, CancellationToken token)
{
    var counts = new long[(int)PulseLevel.None];
    await foreach (var item in Pulse.ReadAsync(path, token))
        counts[(int)item.Level]++;
    Console.WriteLine($"Total: {counts.Sum().ToString(CultureInfo.InvariantCulture)}");
    for (var i = 0; i < counts.Length; i++)
        Console.WriteLine(FormattableString.Invariant($"{(PulseLevel)i,-9} {counts[i],10}"));
}

static async Task Tail(string path, bool follow, CancellationToken token)
{
    await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
        4096, FileOptions.Asynchronous);
    file.Position = Math.Max(0, file.Length - 64 * 1024);
    using var reader = new StreamReader(file, leaveOpen: true);
    await using var logger = Pulse.Create(configure: options => options.Console.Theme = PulseTheme.Minimal);
    var skipPartial = file.Position != 0;
    var window = new Queue<string>();
    var line = new StringBuilder(256);
    var buffer = new char[4096];
    while (true)
    {
        int count;
        while ((count = await reader.ReadAsync(buffer, token)) != 0)
        {
            for (var index = 0; index < count; index++)
            {
                var character = buffer[index];
                if (character == '\n')
                {
                    if (skipPartial)
                        skipPartial = false;
                    else
                        KeepLine();
                }
                else if (!skipPartial && character != '\r' && line.Length < 4096)
                {
                    line.Append(character);
                }
            }
        }
        if (!follow && line.Length != 0)
            KeepLine();
        foreach (var entry in window)
            logger.Info("{Line}", entry);
        window.Clear();
        if (!follow)
            return;
        await Task.Delay(400, token);
        if (file.Length < file.Position)
        {
            reader.DiscardBufferedData();
            file.Position = 0;
            line.Clear();
            skipPartial = false;
        }
    }

    void KeepLine()
    {
        window.Enqueue(line.ToString());
        line.Clear();
        if (window.Count > 20)
            window.Dequeue();
    }
}

static string Extension(string value) => value.ToLowerInvariant() switch
{
    "log" or "txt" or "json" or "xml" or "yaml" or "toml" or "csv" or "tsv" or "html" or "md" or "cbor" => value,
    _ => throw new ArgumentException("Unknown export format.")
};
