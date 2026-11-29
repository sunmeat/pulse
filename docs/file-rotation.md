# Rotation and retention

Append sinks can roll hourly, daily, weekly, monthly, at startup, after a size limit, or before a matching event. Time periods use UTC. Segment names contain a `.pulse.` prefix, period, and ascending sequence. Unrelated names are left alone.

```csharp
options.WriteTo.File("logs/app.jsonl", file =>
{
    file.Rolling = RollingInterval.Day;
    file.MaxFileSize = 10 * 1024 * 1024;
    file.MaxFileCount = 20;
    file.RetentionDays = 30;
    file.CompressArchives = true;
});
```

Retention skips the active file, pruning closed segments by configured age, count, or storage limits during rotation. A record larger than the segment limit triggers a delivery failure. GZip is applied to a closed segment. Use a separate path or `UseProcessId` for each writing process. Concurrent writers to the same file are unsupported. `AllowedDirectory` supplies an optional path boundary for application-managed log directories.
