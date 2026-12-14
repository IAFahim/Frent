# Frent.Native.Perf: enableable components and dynamic buffers (`--parity`)

- Date (UTC): 2026-12-14. .NET 10.0.16, Ubuntu 24.04, X64, 4 logical CPUs (Xeon @ 2.10GHz), shared VM: other agents were
  building and testing at the same time (load average 2 to 6), so single numbers move by up to about 50%. Each harness row
  is itself the median of 31 to 101 iterations; the table shows three alternating runs (baseline, branch, baseline, ...)
  and the median of the three. Differences below about 20% in the b. rows are noise (the plain-array reference row moves
  as much as the Frent rows).
- Baseline: the full harness of commit 4e49321 (before enableable components and buffers), b. rows only.
- This branch: `dotnet run -c Release --project Frent.Native.Perf -- <label> --parity` (b. and i. sections only).
- N = 1,000,000 entities (ECB and destroy rows: 100,000). "ns per entity in world" counts every entity of the query's
  archetypes, enabled or not, so 50% disabled at the same per-row cost would read half the 0% number.
- i. Iterate enableable uses the same Position+Velocity data and MoveJob as b. Iterate, plus a 4-byte enableable `Alive`.
- Buffer rows: one `DynamicBuffer<Waypoint>` (4-byte element, inline capacity 8, 48-byte column) per entity plus Position.
  The 4-element iterate is memory-bound at this N (64 bytes per entity streamed); with N = 100,000 (`--quick`) it is
  about 4.7 ns. The spilled rows chase one native heap block per entity.

| Scenario | API | ops/iter | baseline 4e49321 (3 runs) | median | this branch (3 runs) | median | unit |
|---|---|---:|---|---:|---|---:|---|
| b. Iterate (reference) | `plain Position[]/Velocity[] span loop (not Frent)` | 1,000,000 | 2.00, 1.72, 1.71 | 1.72 | 1.61, 2.13, 2.05 | 2.05 | ns/entity |
| b. Iterate | `query.ForEach<MoveJob, Position, Velocity>(ref job)` | 1,000,000 | 2.32, 1.79, 1.43 | 1.79 | 2.07, 2.49, 1.60 | 2.07 | ns/entity |
| b. Iterate | `query.ForEachWithEntity<MoveJobWithEntity, Position, Velocity>(ref job)` | 1,000,000 | 2.95, 2.11, 2.56 | 2.56 | 2.12, 2.08, 1.88 | 2.08 | ns/entity |
| b. Iterate | `query.RunChunks(ref IChunkJob) (pointer loop)` | 1,000,000 | 1.91, 2.80, 1.65 | 1.91 | 1.83, 1.72, 2.79 | 1.83 | ns/entity |
| b. Iterate | `foreach chunk in query.GetChunkIterator() (pointers)` | 1,000,000 | 2.85, 2.82, 2.65 | 2.82 | 2.38, 3.09, 3.07 | 3.07 | ns/entity |
| b. Iterate (parallel) | `query.ScheduleParallel(IChunkJob) on 4 threads` | 1,000,000 | 1.10, 2.95, 1.43 | 1.43 | 0.99, 0.92, 1.02 | 0.99 | ns/entity |
| i. Iterate enableable | `query.ForEach<MoveJob, Position, Velocity>, With<Alive>, 0% disabled (ns per entity in world)` | 1,000,000 | - | - | 1.40, 1.56, 1.67 | 1.56 | ns/entity |
| i. Iterate enableable | `same query, IgnoreEnabledState` | 1,000,000 | - | - | 1.59, 2.19, 1.91 | 1.91 | ns/entity |
| i. Iterate enableable | `query.ForEach<MoveJob, Position, Velocity>, With<Alive>, 50% disabled, random rows (ns per entity in world)` | 1,000,000 | - | - | 4.31, 4.31, 4.57 | 4.31 | ns/entity |
| i. Iterate enableable | `query.ForEach<MoveJob, Position, Velocity>, With<Alive>, 50% disabled, runs of 64 (ns per entity in world)` | 1,000,000 | - | - | 1.30, 1.41, 1.42 | 1.41 | ns/entity |
| i. Iterate enableable | `query.ForEach<MoveJob, Position, Velocity>, With<Alive>, 50% disabled, every other row (ns per entity in world)` | 1,000,000 | - | - | 3.76, 3.65, 3.86 | 3.76 | ns/entity |
| i. Iterate enableable | `query.ForEach<MoveJob, Position, Velocity>, With<Alive>, 100% disabled (chunks skipped by count) (ns per entity in world)` | 1,000,000 | - | - | 0.04, 0.02, 0.05 | 0.04 | ns/entity |
| i. Iterate enableable | `ScheduleParallelForEach<MoveJob, Position, Velocity>, 50% random disabled, 4 threads` | 1,000,000 | - | - | 1.91, 1.74, 2.36 | 1.91 | ns/entity |
| i. Count | `query.CalculateEntityCount(), 50% random disabled` | 1,000,000 | - | - | 0.09, 0.07, 0.07 | 0.07 | ns/entity |
| i. Toggle | `world.SetComponentEnabled<Alive>(e, bool), creation order` | 1,000,000 | - | - | 17.76, 17.18, 17.71 | 17.71 | ns/op |
| i. Toggle | `ComponentLookup<Alive>.SetComponentEnabled(e, bool), creation order` | 1,000,000 | - | - | 17.51, 17.20, 14.65 | 17.20 | ns/op |
| i. Toggle | `ComponentLookup<Alive>.SetComponentEnabled(e, bool), shuffled` | 1,000,000 | - | - | 64.53, 69.62, 69.27 | 69.27 | ns/op |
| i. IsEnabled | `ComponentLookup<Alive>.IsComponentEnabled(e), shuffled` | 1,000,000 | - | - | 30.70, 31.94, 35.63 | 31.94 | ns/op |
| i. ECB SetEnabled | `ParallelWriter.SetComponentEnabled(sortKey, e, type, bool) + Playback` | 100,000 | - | - | 29.56, 29.14, 40.95 | 29.56 | ns/op |
| i. Buffer append | `BufferLookup<Waypoint>[e].Add x4 (inline, cap 8), then Clear untimed` | 1,000,000 | - | - | 23.07, 21.16, 20.27 | 21.16 | ns/entity |
| i. Buffer iterate | `query.ForEach<SumBufferJob, DynamicBuffer<Waypoint>> (4 inline elements each)` | 1,000,000 | - | - | 10.51, 9.44, 9.81 | 9.81 | ns/entity |
| i. Buffer iterate | `same, 12 elements each (spilled to native heap)` | 1,000,000 | - | - | 26.44, 32.74, 26.78 | 26.78 | ns/entity |
| i. Buffer destroy | `world.DestroyEntities(query), each buffer spilled (12 elements)` | 100,000 | - | - | 57.35, 63.44, 65.18 | 63.44 | ns/entity |
