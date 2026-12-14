# Frent.Native.Benchmarks

BenchmarkDotNet suite for Frent.Native change filters (`WithChangeFilter<T>()` + `NativeQuery.WithChangeVersion`). It is
not part of `Frent.slnx`.

```sh
# quick (about 2 minutes on 4 cores)
dotnet run -c Release --project Frent.Native.Benchmarks -- --filter '*' --job short
# smoke test: runs every benchmark once
dotnet run -c Release --project Frent.Native.Benchmarks -- --filter '*' --job Dry
# default (accurate) job
dotnet run -c Release --project Frent.Native.Benchmarks -- --filter '*ChangeFilterBench*'
```

Reports go to `BenchmarkDotNet.Artifacts/results/`. The report for the numbers below is in [`results/`](results/).

## ChangeFilterBench

N = 1,000,000 entities of archetype {Position, Velocity} (1,737 chunks). Each benchmark is one "frame":

```csharp
uint since = world.GlobalVersion;
world.IncrementVersion();
// world.SetComponent<Position> on 1% of the entities
query.WithChangeVersion(since)...
```

`Layout = Spread` writes every 100th entity, so every chunk changes and the filter cannot skip any; `Clustered` writes
the first 1% of the entities (18 chunks, about 1% of them).

| Method | What it does after the writes |
|---|---|
| `WritesOnly` | nothing: the cost of the writes by themselves |
| `Unfiltered_ForEach` (baseline) | `ForEach<MoveJob, Position, Velocity>` over every entity |
| `ChangeFiltered_ForEach` | the same `ForEach` on `WithChangeFilter<Position>().WithChangeVersion(since)` |
| `ChangeFiltered_CalculateEntityCount` | `CalculateEntityCount()` on the filtered handle |
| `Unfiltered_ScheduleParallelForEach` | `ScheduleParallelForEach` (default options, all cores) over every entity |
| `ChangeFiltered_ScheduleParallelForEach` | `ScheduleParallelForEach` on the filtered handle |

## Headline numbers

ShortRun job (3 iterations, so error bars are wide), Intel Xeon 2.1 GHz, 4 cores, .NET 10.0.16. No benchmark allocates
managed memory (the Allocated column is `-` everywhere, the parallel ones included).

| Case | Spread (every chunk changed) | Clustered (about 1% of chunks changed) |
|---|---:|---:|
| writes only | 90 µs | 33 µs |
| writes + `ForEach` over all | 1,717 µs | 1,634 µs |
| writes + `ForEach` with change filter | 1,699 µs | 57 µs |
| writes + `CalculateEntityCount` with change filter | 113 µs | 51 µs |
| writes + `ScheduleParallelForEach` over all | 927 µs | 967 µs |
| writes + `ScheduleParallelForEach` with change filter | 851 µs | 89 µs |

With clustered writes the filtered `ForEach` costs about 24 µs beyond the writes, against about 1.6 ms for the full pass
(about 65 times less); the filtered parallel `ForEach` about 56 µs beyond the writes (thread wake-up dominates). With
spread writes the filter cannot skip a chunk and costs nothing measurable over the full pass. A filtered
`CalculateEntityCount` reads one version per chunk: about 20 µs for the 1,737 chunks.
