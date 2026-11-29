# Benchmarks

The .NET 10 benchmark executable measures disabled calls, structured event front ends, and Pulse's bounded delivery. The front-end comparison uses no persistent output. ZLogger enqueues to a null stream, and log4net formats positional values. Their contracts differ from a Pulse immutable snapshot. Pulse's pipeline cases measure offering work to a running worker, or waiting for JSONL writes and a flush. No case measures power-loss durability.

```bash
dotnet run --project benchmarks/Sunmeat.Pulse.Benchmarks -c Release --   --filter '*' --job short --warmupCount 1 --iterationCount 3 --iterationTime 40 --launchCount 1
```
