# Frent.Native.Perf system pipeline results: `pipeline`

- Date (UTC): 2026-12-14 15:49
- .NET 10.0.16, Ubuntu 24.04.5 LTS, X64, 4 logical CPUs, CPU: Intel(R) Xeon(R) Processor @ 2.30GHz
- Environment.ProcessorCount = 4; harness wall time 17.3s. Library built Release.
- Same measurement core as results-native.md (warmup >= 600 ms, median of the measured iterations, full GC before each iteration outside timing), except the rows marked *inner*, which time only `Update` inside each frame (median over frames).
- The machine has 4 logical CPUs shared with other work, so treat differences under about 15% as noise.

| Scenario | API | ops/iter | median | min | max | unit | alloc B/op |
|---|---|---:|---:|---:|---:|---|---:|
| p1. Build 64 systems in 4 ordered groups (+3 root groups, 6 points) | `new SystemPipeline + 64 x Add + Build + Dispose` | 1,280 | 4395.38 | 3114.91 | 8971.13 | ns/system | 979.75 |
| p1. Build 64 systems in 4 ordered groups (+3 root groups, 6 points) | `Build only (after 64 x Add)` | 1,280 | 568.26 | 409.81 | 4249.54 | ns/system | 237.81 |
| p1. Build 512 systems in 4 ordered groups (segments of 128) | `Build only, segments built one after another` | 2,048 | 793.69 | 758.81 | 963.15 | ns/system | 126.37 |
| p1. Build 512 systems in 4 ordered groups (segments of 128) | `Build only, segments built in parallel` | 2,048 | 706.87 | 580.24 | 839.47 | ns/system | 130.57 |
| p2. Update overhead, 16 empty systems | `direct calls: 16 x system.Update(ref ctx) (floor)` | 2,000 | 11.24 | 10.87 | 45.75 | ns/update | 0.30 |
| p2. Update overhead, 16 empty systems | `flat SystemScheduler.Run, MaxThreads=1` | 2,000 | 277.72 | 269.86 | 305.10 | ns/update | 0.31 |
| p2. Update overhead, 16 empty systems | `SystemPipeline.Update, one group, MaxThreads=1` | 2,000 | 289.17 | 281.63 | 307.91 | ns/update | 0.31 |
| p2. Update overhead, 16 empty systems | `SystemPipeline.Update, 3 root groups + 6 points (9 stages), MaxThreads=1` | 2,000 | 660.93 | 511.68 | 764.47 | ns/update | 0.31 |
| p2. Update overhead, 16 empty systems | `flat SystemScheduler.Run, all threads` | 2,000 | 2104.38 | 2077.55 | 2489.61 | ns/update | 0.31 |
| p2. Update overhead, 16 empty systems | `SystemPipeline.Update, one group, all threads` | 2,000 | 2135.91 | 2104.18 | 2565.75 | ns/update | 0.31 |
| p2. Update overhead, 16 empty systems | `SystemPipeline.Update, 3 root groups + 6 points (9 stages), all threads` | 2,000 | 2459.40 | 2410.52 | 2602.41 | ns/update | 0.31 |
| p3. 3 systems x 500k entities, each writing its own component | `direct: three ForEach calls in a row` | 500,000 | 2.91 | 2.74 | 10.15 | ns/entity | 0.00 |
| p3. 3 systems x 500k entities, each writing its own component | `SystemPipeline.Update, MaxThreads=1 (serialized)` | 500,000 | 3.23 | 2.74 | 8.89 | ns/entity | 0.00 |
| p3. 3 systems x 500k entities, each writing its own component | `SystemPipeline.Update, all threads (one segment, 3 systems at once)` | 500,000 | 2.45 | 2.00 | 3.51 | ns/entity | 0.00 |
| p4. 50k commands through a playback point | `plain ECB: record SetComponent + Playback` | 50,000 | 12.87 | 12.19 | 22.64 | ns/command | 0.01 |
| p4. 50k commands through a playback point | `pipeline: system records SetComponent into EndSimulation, Update plays it` | 50,000 | 13.82 | 12.75 | 24.44 | ns/command | 0.01 |
| p4. 50k commands through a playback point | `plain ECB: record Add/Remove<Frozen> (alternating) + Playback` | 50,000 | 37.92 | 32.60 | 52.30 | ns/command | 0.01 |
| p4. 50k commands through a playback point | `pipeline: system records Add/Remove<Frozen> into EndSimulation, Update plays it` | 50,000 | 36.80 | 32.19 | 52.66 | ns/command | 0.01 |
| p5. Update while a job over 1000k (Position, Velocity) runs | `inner: system writes Rotation (unrelated), starts at once` | 1 | 3.05 | 2.40 | 4.12 | us/update | 0.00 |
| p5. Update while a job over 1000k (Position, Velocity) runs | `inner: system writes Position, waits for the job` | 1 | 2389.24 | 1786.22 | 4692.94 | us/update | 0.00 |
| p5. Update while a job over 1000k (Position, Velocity) runs | `reference: ScheduleForEach<SlowMoveJob>().Complete()` | 1,000 | 1851.63 | 1725.92 | 3187.31 | us/update | 0.62 |

## Notes

- p1: `Build` sorts the group tree once (pointer-only Kahn sort per group), flattens it into stages and builds one scheduler graph per segment. It runs on the first `Update` after an `Add` and is cached after that, so this is a load-time cost.
- p2: per-update overhead with empty systems. The pipeline adds one scheduler run per segment plus a check per playback point; with several workers each system finishes under the scheduler's lock and is timed, and pool helpers are woken only when the ready systems' measured time pays for it, so empty systems stay on the caller. `MaxThreads = 1` walks a precomputed order with no locks.
- p3: three systems writing different components share a segment and run at the same time; the serialized row is the same pipeline with `MaxThreads = 1`.
- p4: commands recorded into a playback point by a system and replayed at the point, against the same commands in a plain `EntityCommandBuffer` played by hand.
- p5: before a system runs, the pipeline completes only in-flight jobs that touch the system's declared types. A system on an unrelated type starts at once; one on the job's type waits for it.
- Before the scheduler work in this round (same machine, `--quick`): 16 empty systems cost 4.2 µs per run with one worker (scanning 193 command-buffer slots per system) and 13 to 17 µs with all threads (a pool wake-up for systems that take nanoseconds); creating and building a 64-system pipeline cost 30.7 µs per system (eager 12 KiB command buffers and attribute reflection per Add).
- `alloc B/op` counts every thread; the pipeline and its schedulers allocate nothing per update after warm-up (PipelineTests.UpdateDoesNotAllocateAfterWarmUp).
