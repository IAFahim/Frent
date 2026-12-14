# Frent.Native chunk component benchmarks (BenchmarkDotNet, ShortRun)

Command: `dotnet run -c Release --project Frent.Native.Benchmarks -- --filter '*Chunk*' --job short`
(ShortRun = 1 launch, 3 warmup, 3 measured iterations; total 3m45s). Error columns are wide because of the 3-iteration
job; treat differences under ~20% as noise. Re-run without `--job short` for publication numbers.

```
BenchmarkDotNet v0.14.0, Ubuntu 24.04.5 LTS (Noble Numbat)
Intel Xeon Processor 2.30GHz, 1 CPU, 4 logical and 4 physical cores
.NET SDK 10.0.116
  [Host]   : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI
  ShortRun : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI
Job=ShortRun  IterationCount=3  LaunchCount=1  WarmupCount=3
```

**Allocations:** every benchmark shows `-` (0 B/op). The raw GC lines report 448-1408 B allocated in total per
benchmark run (constant, independent of the 1k-10G operations measured), i.e. BenchmarkDotNet harness overhead, not
Frent.Native: no managed allocation on any measured path.

## Iteration: 100k entities, read a per-entity component vs a chunk component (time per pass over all 100k)

Entities have Position, Velocity, Scale (per entity) and ChunkScale (chunk component), spread evenly over N archetypes
(tags T0..T5 select the archetype).

| Method                                                       | Archetypes | Mean      | Error      | StdDev    | Ratio | RatioSD | Allocated | Alloc Ratio |
|------------------------------------------------------------- |----------- |----------:|-----------:|----------:|------:|--------:|----------:|------------:|
| **'per-entity Scale, RunChunks'**                                | **1**          |  **94.79 μs** |  **31.491 μs** |  **1.726 μs** |  **1.00** |    **0.02** |         **-** |          **NA** |
| 'chunk ChunkScale via ChunkView, RunChunks'                  | 1          |  74.53 μs |  37.472 μs |  2.054 μs |  0.79 |    0.02 |         - |          NA |
| 'per-entity Scale, ForEach'                                  | 1          | 101.51 μs | 134.492 μs |  7.372 μs |  1.07 |    0.07 |         - |          NA |
| 'chunk ChunkScale via world.GetChunkComponent(e) per entity' | 1          | 528.01 μs |  94.004 μs |  5.153 μs |  5.57 |    0.10 |         - |          NA |
|                                                              |            |           |            |           |       |         |           |             |
| **'per-entity Scale, RunChunks'**                                | **16**         | **105.24 μs** | **658.728 μs** | **36.107 μs** |  **1.07** |    **0.42** |         **-** |          **NA** |
| 'chunk ChunkScale via ChunkView, RunChunks'                  | 16         |  76.62 μs | 132.899 μs |  7.285 μs |  0.78 |    0.21 |         - |          NA |
| 'per-entity Scale, ForEach'                                  | 16         | 103.90 μs | 133.908 μs |  7.340 μs |  1.06 |    0.27 |         - |          NA |
| 'chunk ChunkScale via world.GetChunkComponent(e) per entity' | 16         | 422.76 μs | 296.772 μs | 16.267 μs |  4.30 |    1.09 |         - |          NA |
|                                                              |            |           |            |           |       |         |           |             |
| **'per-entity Scale, RunChunks'**                                | **64**         |  **91.78 μs** | **153.911 μs** |  **8.436 μs** |  **1.01** |    **0.11** |         **-** |          **NA** |
| 'chunk ChunkScale via ChunkView, RunChunks'                  | 64         |  83.59 μs |   9.186 μs |  0.504 μs |  0.92 |    0.07 |         - |          NA |
| 'per-entity Scale, ForEach'                                  | 64         |  86.30 μs |  26.111 μs |  1.431 μs |  0.95 |    0.08 |         - |          NA |
| 'chunk ChunkScale via world.GetChunkComponent(e) per entity' | 64         | 404.48 μs | 694.744 μs | 38.081 μs |  4.43 |    0.50 |         - |          NA |

## Writing one value for all 100k entities (time per write of the whole set)

| Method                                             | Archetypes | Mean         | Error         | StdDev       | Ratio | RatioSD | Allocated | Alloc Ratio |
|--------------------------------------------------- |----------- |-------------:|--------------:|-------------:|------:|--------:|----------:|------------:|
| **'per-entity Scale column write, RunChunks'**         | **1**          |  **39,173.1 ns** |  **10,735.55 ns** |    **588.45 ns** |  **1.00** |    **0.02** |         **-** |          **NA** |
| 'per-entity world.SetComponent<Scale>(e) x100k'    | 1          | 296,158.9 ns | 259,011.31 ns | 14,197.28 ns |  7.56 |    0.33 |         - |          NA |
| 'world.SetChunkComponent(query, v)'                | 1          |     524.9 ns |     567.14 ns |     31.09 ns |  0.01 |    0.00 |         - |          NA |
| 'ChunkView.SetChunkComponent per chunk, RunChunks' | 1          |     892.5 ns |     772.38 ns |     42.34 ns |  0.02 |    0.00 |         - |          NA |
| 'world.SetChunkComponent(e, v) x100k'              | 1          | 562,818.5 ns | 520,098.12 ns | 28,508.33 ns | 14.37 |    0.66 |         - |          NA |
|                                                    |            |              |               |              |       |         |           |             |
| **'per-entity Scale column write, RunChunks'**         | **16**         |  **40,139.4 ns** |   **1,165.11 ns** |     **63.86 ns** |  **1.00** |    **0.00** |         **-** |          **NA** |
| 'per-entity world.SetComponent<Scale>(e) x100k'    | 16         | 284,348.1 ns |  89,158.83 ns |  4,887.10 ns |  7.08 |    0.11 |         - |          NA |
| 'world.SetChunkComponent(query, v)'                | 16         |     514.1 ns |      34.67 ns |      1.90 ns |  0.01 |    0.00 |         - |          NA |
| 'ChunkView.SetChunkComponent per chunk, RunChunks' | 16         |     799.1 ns |      95.11 ns |      5.21 ns |  0.02 |    0.00 |         - |          NA |
| 'world.SetChunkComponent(e, v) x100k'              | 16         | 379,146.7 ns | 667,945.75 ns | 36,612.36 ns |  9.45 |    0.79 |         - |          NA |

## Structural and ECB ops on 10k entities (time per entity; OperationsPerInvoke = 10k)

Add rows are add+remove round trips (one add and one remove per entity); ECB rows include recording and playback.
Bulk rows are one `AddChunkComponent(query, v)` + one `RemoveChunkComponent<T>(query)` over 10k entities, divided by 10k.

| Method                                             | Mean        | Error       | StdDev     | Ratio | RatioSD | Allocated | Alloc Ratio |
|--------------------------------------------------- |------------:|------------:|-----------:|------:|--------:|----------:|------------:|
| 'tag add+remove, per entity'                       |  36.4471 ns |  31.4275 ns |  1.7226 ns | 1.001 |    0.06 |         - |          NA |
| 'AddChunkComponent(e, v)+Remove, per entity'       |  43.8011 ns |  91.0057 ns |  4.9883 ns | 1.204 |    0.13 |         - |          NA |
| 'tag add+remove, bulk by query'                    |   0.0835 ns |   0.0953 ns |  0.0052 ns | 0.002 |    0.00 |         - |          NA |
| 'AddChunkComponent(query, v)+Remove, bulk'         |   2.7267 ns |   0.0427 ns |  0.0023 ns | 0.075 |    0.00 |         - |          NA |
| 'ECB tag add+remove (2 playbacks)'                 |  71.1930 ns |  71.2658 ns |  3.9063 ns | 1.956 |    0.12 |         - |          NA |
| 'ECB AddChunkComponent(e, v)+Remove (2 playbacks)' | 134.1123 ns | 352.4368 ns | 19.3182 ns | 3.685 |    0.48 |         - |          NA |
| 'ECB SetComponent<Scale>(e, v)'                    |  10.0704 ns |  28.4510 ns |  1.5595 ns | 0.277 |    0.04 |         - |          NA |
| 'ECB SetChunkComponent(e, v)'                      |  39.6420 ns |  15.7073 ns |  0.8610 ns | 1.089 |    0.05 |         - |          NA |

## Observations

- Reading a chunk component once per chunk (ChunkView) is ~0.8-0.9x the per-entity-column read: one fewer column
  stream. Looking it up per entity through `world.GetChunkComponent<T>(e)` is 4-6x slower (record + chunk table per
  entity) - use ChunkView in jobs.
- Writing one value for all entities: `SetChunkComponent(query, v)` costs ~0.5 us for 100k entities (one write per chunk)
  vs ~40 us for a per-entity column write (~75x faster); per-entity `SetChunkComponent(e, v)` is ~4-6 ns/entity.
- Bulk add+remove of a chunk component by query: ~2.7 ns/entity (27 us per 10k round trip), against ~0.08 ns/entity
  for a tag. Most likely the tag round trip takes the same-layout fast path (chunks are relabelled, rows are not copied); a chunk
  component changes the chunk data region, so BuildEdge does not use SameLayout and the rows are copied. Expected by the
  design, but it is the one place where a chunk component is notably slower than a tag.
- ECB `SetChunkComponent` is ~40 ns/entity vs ~10 ns for ECB `SetComponent<T>`; ECB chunk add+remove is ~1.9x the tag
  round trip. Chunk-kind ops go through the special-kind path (bit 0x80, TypeRegistry lookup, per-entity chunk write)
  at playback; a possible core follow-up is to group consecutive chunk sets that land in the same chunk.
