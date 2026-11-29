# Log files and export

`WriteTo.File` detects the format from the extension. Pass a `PulseFileFormat` to override it. File output is UTF-8 except CBOR.

| Mode | Extensions |
| --- | --- |
| Append log | .log, .txt, .jsonl, .ndjson, .csv, .tsv |
| Complete document | .json, .xml, .yaml, .yml, .toml, .html, .htm, .md, .cbor |

```csharp
await Pulse.ExportAsync("logs/app.jsonl", "logs/archive.cbor");
await foreach (var item in Pulse.ReadAsync("logs/app.jsonl"))
    Console.WriteLine(item.Message);
```

A whole-document sink appends to a sibling `.pulse.jsonl` journal and atomically replaces the report on flush. Interrupted JSONL tails are repaired when a sink reopens its file. Rotate append logs and export selected segments separately. An export that exceeds its bounds preserves the previous destination.

JSON, JSONL, YAML, and CBOR retain the event fields. TOML keeps full JSON in each event table. XML retains nested values as JSON text. CSV, TSV, Markdown, and plain text are primarily for reading by people. `Pulse.Read` and `ReadAsync` support JSONL.
