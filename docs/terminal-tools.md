# Terminal diagnostic tools

Use `Header`, `Section`, `Separator`, and `Panel` for small diagnostic displays. `Table` captures redacted properties before rendering and accepts column labels, widths, maximum rows, and a formatter. `Dump` prints bounded JSON. `Json` parses and redacts a JSON string. `Xml` and `Yaml` highlight text snippets and apply string redaction patterns.

```csharp
Pulse.Table(new[] { new { Name = "Olena", Orders = 4 } },
    table => table.Labels["Name"] = "Customer");
using var progress = Pulse.Progress("Indexing", 100);
progress.Increment(60);
progress.Increment(40);
```

Progress and spinners coordinate screen updates with Pulse logging and use plain text when redirected. A disposable `Measure` reports elapsed time neutrally. `MeasureAsync` and `SpinnerAsync` report success only on completion and preserve thrown exceptions.
