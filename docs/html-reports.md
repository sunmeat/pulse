# Offline HTML reports

```csharp
await Pulse.ExportAsync("logs/app.jsonl", "logs/report.html",
    new PulseExportOptions { Ukrainian = true });
```

Open the resulting HTML file in a browser. It includes event counters, a timeline, full-text search, category and level filters, date ranges in UTC, sorting, expandable properties and exceptions, pagination, light and dark palettes, and filtered JSONL download. Reports run offline with no CDN or telemetry. The report keeps the event data inside the file and applies a Content Security Policy. Share reports only with readers authorized to see the original events.

The default export allows 10,000 events, 16 Mi characters of input, and one Mi characters per line. Change the bounds through `PulseExportOptions` or export smaller JSONL segments. User messages preserve their captured language.
