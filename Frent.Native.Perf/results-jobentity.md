# Frent.Native.Perf: generated IJobEntity jobs vs hand-written loops (`--jobentity`)

- Date (UTC): 2026-12-14. .NET 10.0.16, Ubuntu 24.04, X64, 4 logical CPUs (Xeon @ 2.10GHz), shared VM: other agents were
  building and testing at the same time (load average 2.9 to 3.3), so single medians move by up to about 30% from run to run.
- Command: `dotnet run -c Release --project Frent.Native.Perf -- <label> --jobentity` (section j. only), three runs.
- N = 1,000,000 entities. Each scenario is a paired measurement (`MeasurePair` in `JobEntityBench.cs`): both variants are
  warmed for at least 1.2 s, then 101 rounds time the hand-written and the generated job back to back (order alternating,
  full GC before each round). The ratio column is the median of the per-round ratios generated / hand, which cancels most
  of the load from other processes; its spread is the 10th to 90th percentile.
- The generated jobs come from `Frent.Native.Generator` (IJobEntity); the hand-written ones are the existing
  `IForEach`/`IForEachWithEntity` jobs of "b. Iterate" and a hand-written `IChunkJob` pointer loop for six components
  (ForEach stops at four types). Same data, same math.

| Scenario | hand-written (ns/entity, 3 runs) | generated (ns/entity, 3 runs) | ratio generated / hand (3 runs) | 10th-90th pct of the ratio (run 1) |
|---|---|---|---|---|
| Move: `ForEach<MoveJob, Position, Velocity>` vs `GenMoveJob.Run` (`ref Position, in Velocity`) | 1.59, 1.93, 1.62 | 1.64, 1.92, 1.67 | 1.02, 1.01, 1.02 | 0.95 to 1.08 |
| With entity: `ForEachWithEntity<MoveJobWithEntity, ...>` vs `GenMoveJobWithEntity.Run` | 1.94, 1.79, 2.58 | 1.94, 1.81, 2.58 | 0.99, 1.01, 1.00 | 0.93 to 1.08 |
| Parallel, 4 threads: `ScheduleParallelForEach<MoveJob, ...>` vs `GenMoveJob.ScheduleParallel` | 0.97, 0.72, 0.61 | 0.96, 0.68, 0.59 | 0.98, 0.94, 0.95 | 0.84 to 1.16 |
| Six components (3 ref, 3 in): `RunChunks` pointer loop vs `GenWideJob.Run` | 1.81, 2.29, 2.00 | 1.85, 2.30, 2.05 | 1.02, 0.99, 1.02 | 0.94 to 1.07 |
| Enableable `With<Alive>`, 50% disabled in runs of 64 (ns per entity in world): `ForEach` vs `GenMoveAliveJob.Run` | 1.62, 1.33, 1.65 | 1.58, 1.38, 1.65 | 0.98, 1.03, 1.01 | 0.91 to 1.07 |

Result: the generated jobs run at the speed of the hand-written loops (every ratio within 0.94 to 1.03, inside the
per-round spread). No scenario allocates on the GC heap.

Why they match: the generated `ChunkJob.ExecuteRows` hoists one pointer per parameter per chunk and runs a plain indexed
loop when the chunk has no filtered row (the JIT inlines the user's Execute into it; checked with `DOTNET_JitDisasm`);
chunks with filtered rows build the enabled mask once in a separate method (the only place with `stackalloc`) and walk
runs of set bits, like `ForEach`. The parallel variant splits by chunk (`NativeQuery.ScheduleParallel`), the hand-written
one by entity batches (`ScheduleParallelForEach`); with about 1,740 chunks of 576 rows the two balance the same.
