# Benchmarks

The .NET 10 benchmark executable measures disabled calls, structured event front ends, and Pulse's bounded delivery. The front-end comparison uses no persistent output. ZLogger enqueues to a null stream, and log4net formats positional values. Their contracts differ from a Pulse immutable snapshot. Pulse's pipeline cases measure offering work to a running worker, or waiting for JSONL writes and a flush. No case measures power-loss durability.

```bash
dotnet run --project benchmarks/Sunmeat.Pulse.Benchmarks -c Release --   --filter '*' --job short --warmupCount 1 --iterationCount 3 --iterationTime 100 --launchCount 1
```

## Results

Sixteen cases ran on 2026-11-29 with BenchmarkDotNet 0.15.8 on Debian 13 x64 with a Xeon Platinum 8573C and three visible logical CPUs. The run used .NET 10.0.15, X64 RyuJIT, SDK 11.0.100, and concurrent workstation GC.

Each case used one launch, one warmup and three measured iterations with a 100 ms target. Some cases had wide variance on the shared host. These measurements describe this run and do not establish a library ranking.

| Library | Disabled median | Allocation | Structured median | Allocation |
| --- | ---: | ---: | ---: | ---: |
| Pulse | 6.8891 ns | 0 B | 5,223.9460 ns | 2056 B |
| Serilog | 2.5959 ns | 0 B | 884.2545 ns | 384 B |
| NLog | 0.1940 ns | 0 B | 79.0062 ns | 176 B |
| log4net | 9.9137 ns | 0 B | 370.3410 ns | 256 B |
| Microsoft.Extensions.Logging | 14.4616 ns | 0 B | 40.3584 ns | 56 B |
| ZLogger | 4.4594 ns | 0 B | 2,569.6907 ns | 0 B |

| Pulse pipeline operation | Median per event | Mean per event | Allocation per event |
| --- | ---: | ---: | ---: |
| Enqueue | 40.51 μs | 46.12 μs | 1.67 KB |
| WriteAndFlush | 64.22 μs | 455.24 μs | 4.26 KB |
| FileBatch | 13.52 μs | 14.70 μs | 3.05 KB |
| ParallelFileBatch | 18.79 μs | 19.99 μs | 2.93 KB |

FileBatch and ParallelFileBatch write 64 events before flushing. The reciprocal means correspond to roughly 68,000 and 50,000 events per second under these settings. [Front-end CSV](benchmark-results/frontend.csv) · [Pipeline CSV](benchmark-results/pipeline.csv)
