# Getting started

Install the core package after publication, or build it from the repository. The default logger writes informational and higher events to the terminal. The static API requires no setup. [Publishing and local installation](publishing.md)

```csharp
using Sunmeat.Pulse;

Pulse.Info("Application started");
Pulse.Success("Connected to {Service}", "Inventory");
Pulse.Error(new TimeoutException(), "Inventory request failed");
```

Use `Pulse.For<T>()` for a shared category. Use an independent logger when a component owns its destinations. Dispose it asynchronously to drain queued writes.

```csharp
await using var logger = Pulse.Create("Inventory", options =>
    options.WriteTo.File("logs/app.jsonl"));
logger.Info("Loaded {Count} items", 42);
await logger.FlushAsync();
```

Run the interactive examples with `dotnet run --project examples/Pulse.Playground -c Release`. The menu covers terminal themes, files, a local SQLite database, and custom sinks.
