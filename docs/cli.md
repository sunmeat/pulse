# Pulse CLI

After publication, use `dotnet tool install --global Sunmeat.Pulse.Cli --version 1.0.0` on a machine with the .NET 10 runtime. The CLI reads local files. Use JSONL for structured viewing and exports.

```shell
pulse view logs/app.jsonl
pulse search logs/app.jsonl "timeout"
pulse stats logs/app.jsonl
pulse tail logs/app.log --follow
pulse export logs/app.jsonl --format html
pulse convert logs/app.jsonl logs/app.csv
pulse themes
pulse demo
```

Tail follows the opened file. Open a new segment after rotation. Use the standalone HTML report for interactive filters, exception inspection, and filtered export.
