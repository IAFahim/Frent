# Frent.Native.Perf: multithreading, command buffer and system results

- Date (UTC): 2026-12-14. .NET 10.0.16, Ubuntu 24.04.5 LTS, X64, 4 logical CPUs (Intel Xeon @ 2.10GHz).
- Harness: `dotnet run -c Release --project Frent.Native.Perf -- --mt <label>` (writes `results-mt-<label>.md`). One
  child process per thread count with `DOTNET_PROCESSOR_COUNT` = threads (and `DOTNET_TC_DelaySingleProcMultiplier=1`,
  without which the 1-CPU child kept hot loops in tier-0 code). Each cell is a median of 31 timed iterations after
  >= 600 ms warmup; full GC before each iteration, outside the timing.
- "before" = commit 3bafa3f (old scheduler and command buffer), built with `-p:DefineConstants=FRENT_BEFORE` so only the
  scenarios its API supports run: 6 runs. "after" = this branch: 3 runs. Runs alternated before/after. The table shows the
  median of the per-run medians and, in brackets, the lowest and highest per-run median.
- Other agents were building on the same 4-core machine (load average 1.5 to 3.3 during the runs; up to 9 earlier).
  Differences under about 15-20% are noise. The 1-thread rows of parallel APIs run inline on the caller.
- Units: ns per entity or per command (lower is better); "scheduler overhead" is ns per `Run` call.

| Scenario | API | threads | before median (min-max of runs) | after median (min-max of runs) | unit |
|---|---|---:|---:|---:|---|
| h. Iterate 1000k | `query.RunChunks(ref IChunkJob) (1 thread, reference)` | 1 | 1.71 (1.55-2.51) | 1.70 (1.61-2.53) | ns/entity |
| h. Iterate 1000k | `query.RunChunks(ref IChunkJob) (1 thread, reference)` | 2 | 2.17 (1.77-2.85) | 1.76 (1.60-2.35) | ns/entity |
| h. Iterate 1000k | `query.RunChunks(ref IChunkJob) (1 thread, reference)` | 4 | 2.04 (1.65-2.55) | 2.03 (1.87-2.63) | ns/entity |
| h. Iterate 1000k | `query.ScheduleParallel(IChunkJob)` | 1 | 1.71 (1.58-2.86) | 2.22 (1.65-2.49) | ns/entity |
| h. Iterate 1000k | `query.ScheduleParallel(IChunkJob)` | 2 | 1.15 (1.09-1.32) | 1.34 (1.22-1.39) | ns/entity |
| h. Iterate 1000k | `query.ScheduleParallel(IChunkJob)` | 4 | 1.02 (0.73-1.07) | 0.79 (0.74-0.95) | ns/entity |
| h. Iterate 1000k | `query.ScheduleParallel(IChunkJob, MinItemsPerThread = 1) (always split)` | 1 | - | 2.46 (1.99-2.77) | ns/entity |
| h. Iterate 1000k | `query.ScheduleParallel(IChunkJob, MinItemsPerThread = 1) (always split)` | 2 | - | 1.16 (0.93-1.39) | ns/entity |
| h. Iterate 1000k | `query.ScheduleParallel(IChunkJob, MinItemsPerThread = 1) (always split)` | 4 | - | 0.71 (0.65-0.98) | ns/entity |
| h. Iterate 1000k | `query.ScheduleParallelForEach<MoveJob, Position, Velocity>(job)` | 1 | - | 1.71 (1.45-1.73) | ns/entity |
| h. Iterate 1000k | `query.ScheduleParallelForEach<MoveJob, Position, Velocity>(job)` | 2 | - | 1.20 (1.14-1.25) | ns/entity |
| h. Iterate 1000k | `query.ScheduleParallelForEach<MoveJob, Position, Velocity>(job)` | 4 | - | 0.94 (0.66-0.95) | ns/entity |
| h. Iterate 100k | `query.RunChunks(ref IChunkJob) (1 thread, reference)` | 1 | 1.79 (1.52-2.30) | 1.68 (1.61-2.07) | ns/entity |
| h. Iterate 100k | `query.RunChunks(ref IChunkJob) (1 thread, reference)` | 2 | 1.71 (1.65-2.48) | 1.68 (1.63-2.47) | ns/entity |
| h. Iterate 100k | `query.RunChunks(ref IChunkJob) (1 thread, reference)` | 4 | 1.65 (1.57-2.35) | 2.53 (1.60-2.74) | ns/entity |
| h. Iterate 100k | `query.ScheduleParallel(IChunkJob)` | 1 | 1.73 (1.55-2.63) | 1.67 (1.64-2.56) | ns/entity |
| h. Iterate 100k | `query.ScheduleParallel(IChunkJob)` | 2 | 1.19 (0.97-1.43) | 1.17 (1.06-1.38) | ns/entity |
| h. Iterate 100k | `query.ScheduleParallel(IChunkJob)` | 4 | 0.90 (0.68-1.18) | 0.88 (0.78-0.95) | ns/entity |
| h. Iterate 100k | `query.ScheduleParallel(IChunkJob, MinItemsPerThread = 1) (always split)` | 1 | - | 1.71 (1.65-1.72) | ns/entity |
| h. Iterate 100k | `query.ScheduleParallel(IChunkJob, MinItemsPerThread = 1) (always split)` | 2 | - | 1.18 (0.97-1.29) | ns/entity |
| h. Iterate 100k | `query.ScheduleParallel(IChunkJob, MinItemsPerThread = 1) (always split)` | 4 | - | 0.79 (0.59-0.82) | ns/entity |
| h. Iterate 100k | `query.ScheduleParallelForEach<MoveJob, Position, Velocity>(job)` | 1 | - | 1.68 (1.61-2.01) | ns/entity |
| h. Iterate 100k | `query.ScheduleParallelForEach<MoveJob, Position, Velocity>(job)` | 2 | - | 1.13 (1.04-1.38) | ns/entity |
| h. Iterate 100k | `query.ScheduleParallelForEach<MoveJob, Position, Velocity>(job)` | 4 | - | 0.81 (0.79-0.86) | ns/entity |
| h. Iterate 10k | `query.RunChunks(ref IChunkJob) (1 thread, reference)` | 1 | 1.31 (1.28-1.62) | 1.33 (1.30-1.49) | ns/entity |
| h. Iterate 10k | `query.RunChunks(ref IChunkJob) (1 thread, reference)` | 2 | 1.33 (1.29-2.18) | 1.35 (1.35-1.35) | ns/entity |
| h. Iterate 10k | `query.RunChunks(ref IChunkJob) (1 thread, reference)` | 4 | 1.35 (1.31-2.21) | 1.72 (1.31-2.02) | ns/entity |
| h. Iterate 10k | `query.ScheduleParallel(IChunkJob)` | 1 | 1.58 (1.28-2.29) | 1.49 (1.41-2.33) | ns/entity |
| h. Iterate 10k | `query.ScheduleParallel(IChunkJob)` | 2 | 1.69 (1.64-1.76) | 1.34 (1.30-1.54) | ns/entity |
| h. Iterate 10k | `query.ScheduleParallel(IChunkJob)` | 4 | 1.45 (1.24-1.57) | 1.36 (1.33-1.40) | ns/entity |
| h. Iterate 10k | `query.ScheduleParallel(IChunkJob, MinItemsPerThread = 1) (always split)` | 1 | - | 1.33 (1.30-2.35) | ns/entity |
| h. Iterate 10k | `query.ScheduleParallel(IChunkJob, MinItemsPerThread = 1) (always split)` | 2 | - | 1.50 (1.45-1.71) | ns/entity |
| h. Iterate 10k | `query.ScheduleParallel(IChunkJob, MinItemsPerThread = 1) (always split)` | 4 | - | 1.43 (1.41-1.43) | ns/entity |
| h. Iterate 10k | `query.ScheduleParallelForEach<MoveJob, Position, Velocity>(job)` | 1 | - | 1.31 (1.29-1.89) | ns/entity |
| h. Iterate 10k | `query.ScheduleParallelForEach<MoveJob, Position, Velocity>(job)` | 2 | - | 1.23 (1.15-1.25) | ns/entity |
| h. Iterate 10k | `query.ScheduleParallelForEach<MoveJob, Position, Velocity>(job)` | 4 | - | 1.23 (1.16-1.36) | ns/entity |
| i. ECB playback Add | `Playback of N AddComponent(Rotation) (then RemoveComponent untimed)` | 1 | 45.86 (40.75-48.00) | 49.18 (48.22-71.28) | ns/entity |
| i. ECB playback Add | `Playback of N AddComponent(Rotation) (then RemoveComponent untimed)` | 2 | 49.38 (44.06-58.80) | 48.95 (48.14-71.76) | ns/entity |
| i. ECB playback Add | `Playback of N AddComponent(Rotation) (then RemoveComponent untimed)` | 4 | 53.34 (48.22-63.53) | 53.76 (47.44-65.51) | ns/entity |
| i. ECB playback Add+Add+Set | `Playback of AddComponent(Rotation), AddComponent(Tag), SetComponent(Position) per entity` | 1 | 128.26 (116.33-168.88) | 163.79 (131.34-171.23) | ns/entity |
| i. ECB playback Add+Add+Set | `Playback of AddComponent(Rotation), AddComponent(Tag), SetComponent(Position) per entity` | 2 | 125.78 (112.85-214.11) | 142.88 (107.54-167.29) | ns/entity |
| i. ECB playback Add+Add+Set | `Playback of AddComponent(Rotation), AddComponent(Tag), SetComponent(Position) per entity` | 4 | 134.06 (112.55-181.96) | 123.32 (113.38-123.47) | ns/entity |
| i. ECB playback Set-only | `Playback of N SetComponent(Position) recorded by a parallel job` | 1 | 21.62 (20.59-24.06) | 15.85 (15.09-17.77) | ns/cmd |
| i. ECB playback Set-only | `Playback of N SetComponent(Position) recorded by a parallel job` | 2 | 22.88 (20.28-27.08) | 15.73 (15.30-15.76) | ns/cmd |
| i. ECB playback Set-only | `Playback of N SetComponent(Position) recorded by a parallel job` | 4 | 24.98 (21.93-27.24) | 16.96 (16.40-17.08) | ns/cmd |
| i. ECB record (1 thread) | `ParallelWriter.AddComponent(sortKey, e, type, Rotation), unbound` | 1 | 13.05 (12.08-13.94) | 12.56 (12.38-14.36) | ns/cmd |
| i. ECB record (1 thread) | `ParallelWriter.AddComponent(sortKey, e, type, Rotation), unbound` | 2 | 12.64 (11.52-20.67) | 13.40 (11.92-15.91) | ns/cmd |
| i. ECB record (1 thread) | `ParallelWriter.AddComponent(sortKey, e, type, Rotation), unbound` | 4 | 12.33 (11.54-13.83) | 12.57 (12.44-13.27) | ns/cmd |
| i. ECB record (1 thread) | `ParallelWriter.ForThread(i).AddComponent(sortKey, e, type, Rotation)` | 1 | - | 7.48 (6.71-10.08) | ns/cmd |
| i. ECB record (1 thread) | `ParallelWriter.ForThread(i).AddComponent(sortKey, e, type, Rotation)` | 2 | - | 6.69 (6.62-6.70) | ns/cmd |
| i. ECB record (1 thread) | `ParallelWriter.ForThread(i).AddComponent(sortKey, e, type, Rotation)` | 4 | - | 6.95 (6.65-7.16) | ns/cmd |
| i. ECB record (parallel job) | `ScheduleParallel job: ParallelWriter.SetComponent(chunkIndex, e, Position) per entity` | 1 | 13.06 (12.10-14.51) | 16.98 (15.38-17.63) | ns/cmd |
| i. ECB record (parallel job) | `ScheduleParallel job: ParallelWriter.SetComponent(chunkIndex, e, Position) per entity` | 2 | 8.11 (7.88-8.76) | 8.35 (7.95-9.41) | ns/cmd |
| i. ECB record (parallel job) | `ScheduleParallel job: ParallelWriter.SetComponent(chunkIndex, e, Position) per entity` | 4 | 7.68 (6.28-8.60) | 5.42 (5.42-6.13) | ns/cmd |
| i. ECB record (parallel job, thread-bound) | `ScheduleParallel job: Writer.ForThread(chunk.ThreadIndex).SetComponent(chunkIndex, e, Position)` | 1 | - | 10.47 (9.32-13.46) | ns/cmd |
| i. ECB record (parallel job, thread-bound) | `ScheduleParallel job: Writer.ForThread(chunk.ThreadIndex).SetComponent(chunkIndex, e, Position)` | 2 | - | 5.60 (5.06-5.99) | ns/cmd |
| i. ECB record (parallel job, thread-bound) | `ScheduleParallel job: Writer.ForThread(chunk.ThreadIndex).SetComponent(chunkIndex, e, Position)` | 4 | - | 4.18 (3.84-4.92) | ns/cmd |
| j. Systems: 2 independent systems x 500k entities | `SystemScheduler.Run, systems use ScheduleParallelForEach` | 1 | - | 2.33 (2.04-2.39) | ns/entity |
| j. Systems: 2 independent systems x 500k entities | `SystemScheduler.Run, systems use ScheduleParallelForEach` | 2 | - | 0.89 (0.75-1.00) | ns/entity |
| j. Systems: 2 independent systems x 500k entities | `SystemScheduler.Run, systems use ScheduleParallelForEach` | 4 | - | 0.98 (0.96-1.04) | ns/entity |
| j. Systems: 2 independent systems x 500k entities | `SystemScheduler.Run, systems use serial ForEach (system-level parallelism only)` | 1 | - | 1.86 (1.62-1.91) | ns/entity |
| j. Systems: 2 independent systems x 500k entities | `SystemScheduler.Run, systems use serial ForEach (system-level parallelism only)` | 2 | - | 1.12 (1.12-1.15) | ns/entity |
| j. Systems: 2 independent systems x 500k entities | `SystemScheduler.Run, systems use serial ForEach (system-level parallelism only)` | 4 | - | 1.13 (0.96-1.39) | ns/entity |
| j. Systems: 2 independent systems x 500k entities | `both systems' ForEach called in sequence (1 thread, reference)` | 1 | - | 1.60 (1.51-2.12) | ns/entity |
| j. Systems: 2 independent systems x 500k entities | `both systems' ForEach called in sequence (1 thread, reference)` | 2 | - | 2.19 (1.45-3.04) | ns/entity |
| j. Systems: 2 independent systems x 500k entities | `both systems' ForEach called in sequence (1 thread, reference)` | 4 | - | 2.02 (1.48-2.12) | ns/entity |
| j. Systems: scheduler overhead | `SystemScheduler.Run with 8 empty non-conflicting systems` | 1 | - | 4289.98 (3826.21-4448.08) | ns/run |
| j. Systems: scheduler overhead | `SystemScheduler.Run with 8 empty non-conflicting systems` | 2 | - | 7229.05 (5409.74-8796.92) | ns/run |
| j. Systems: scheduler overhead | `SystemScheduler.Run with 8 empty non-conflicting systems` | 4 | - | 8106.17 (7122.15-9570.75) | ns/run |
| j. Systems: scheduler overhead | `SystemScheduler.Run with 8 empty systems in one chain` | 1 | - | 4085.90 (3820.15-4303.62) | ns/run |
| j. Systems: scheduler overhead | `SystemScheduler.Run with 8 empty systems in one chain` | 2 | - | 3688.69 (3673.11-3951.96) | ns/run |
| j. Systems: scheduler overhead | `SystemScheduler.Run with 8 empty systems in one chain` | 4 | - | 3765.34 (3735.63-4014.47) | ns/run |
