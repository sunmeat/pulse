# Configuration

`Pulse.Configure` creates a complete replacement configuration. The previous pipeline drains its accepted events, and new queued destinations wait for it to finish before opening resources. With no explicit destinations, the terminal is selected by default. Register one or more destinations to control where events go.

```csharp
await using var log = Pulse.CreateLogger()
    .MinimumLevel(PulseLevel.Debug)
    .WriteToConsole()
    .WriteToFile("logs/app.jsonl")
    .Build("Catalog");
log.Info("Loaded {Count} rows", 42);
```

Call `Pulse.ConfigureFromJson("appsettings.json")` to read the Pulse section of a trusted file. It supports minimum level, application, environment, basic console settings, and one file destination. Call it again to reload explicitly.

```json
{
  "Pulse": {
    "MinimumLevel": "Debug",
    "Console": { "Theme": "Nord", "ShowCategory": true },
    "File": { "Path": "logs/app.jsonl", "Rolling": "Day", "RetentionDays": 30 }
  }
}
```
