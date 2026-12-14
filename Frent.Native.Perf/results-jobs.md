# Frent.Native.Perf async jobs results: `jobs`

- Date (UTC): 2026-12-14 15:07
- .NET 10.0.16, Ubuntu 24.04.5 LTS, X64, 4 logical CPUs, CPU: Intel(R) Xeon(R) Processor @ 2.30GHz
- Environment.ProcessorCount = 4; harness wall time 14.6s. Library built Release.
- Same measurement core as results-native.md (warmup >= 600 ms, median of the measured iterations, full GC before each iteration outside timing), except the rows marked *inner*, which time only the structural-change section inside each frame (median over frames).
- The machine has 4 logical CPUs shared with other work, so treat differences under about 15% as noise.

| Scenario | API | ops/iter | median | min | max | unit | alloc B/op |
|---|---|---:|---:|---:|---:|---|---:|
| j1. Empty job overhead | `NativeJobs.ParallelFor(ref job, 1) (blocking reference)` | 2,000 | 30.38 | 29.77 | 49.91 | ns/job | 0.17 |
| j1. Empty job overhead | `NativeJobs.Schedule(job, 1).Complete()` | 2,000 | 867.75 | 459.01 | 1013.94 | ns/job | 0.22 |
| j1. Empty job overhead | `2000 x NativeJobs.Schedule(job, 1), JobHandle.CompleteAll` | 2,000 | 1112.43 | 663.34 | 1378.51 | ns/job | 0.95 |
| j1. Empty job overhead | `chain of 2000: h = NativeJobs.Schedule(job, 1, h); h.Complete()` | 2,000 | 876.57 | 643.91 | 961.42 | ns/job | 0.30 |
| j1. Empty job overhead | `chain of 2000 via tracker: world.ScheduleParallelFor(job, 1, Write<Position>); CompleteAllJobs` | 2,000 | 769.17 | 705.36 | 835.97 | ns/job | 0.31 |
| j2. Chain of 3 passes over 1000k | `3 x query.ForEach (1 thread, reference)` | 1,000,000 | 4.73 | 4.40 | 10.32 | ns/entity | 0.00 |
| j2. Chain of 3 passes over 1000k | `3 x query.ScheduleParallelForEach (blocking)` | 1,000,000 | 2.77 | 1.88 | 5.30 | ns/entity | 0.00 |
| j2. Chain of 3 passes over 1000k | `3 x query.ScheduleForEach (tracker chains them), last.Complete()` | 1,000,000 | 2.63 | 1.75 | 4.80 | ns/entity | 0.00 |
| j2. Chain of 3 passes over 1000k | `3 x query.ScheduleForEach with explicit dependsOn, last.Complete()` | 1,000,000 | 2.10 | 1.81 | 5.56 | ns/entity | 0.00 |
| j2. Chain of 3 passes over 1000k | `main-thread time to schedule the 3 jobs (completed outside timing)` | 1,000,000 | 0.08 | 0.07 | 0.17 | ns/entity | 0.00 |
| j3. 50k create+destroy (Health) while a job over 1000k (Position, Velocity) runs | `slow job only: ScheduleForEach<SlowMoveJob>().Complete()` | 100,000 | 19.80 | 17.27 | 43.06 | ns/change | 0.01 |
| j3. 50k create+destroy (Health) while a job over 1000k (Position, Velocity) runs | `changes only, no job in flight` | 100,000 | 7.40 | 7.00 | 11.90 | ns/change | 0.01 |
| j3. 50k create+destroy (Health) while a job over 1000k (Position, Velocity) runs | `frame: schedule job, changes (selective sync), Complete` | 100,000 | 23.28 | 19.99 | 30.99 | ns/change | 0.01 |
| j3. 50k create+destroy (Health) while a job over 1000k (Position, Velocity) runs | `frame: schedule job, CompleteAllJobs, changes` | 100,000 | 25.82 | 24.27 | 39.27 | ns/change | 0.01 |
| j3. 50k create+destroy (Health) while a job over 1000k (Position, Velocity) runs | `frame, job on 3 threads: schedule job, changes (selective sync), Complete` | 100,000 | 33.06 | 23.75 | 39.15 | ns/change | 0.01 |
| j3. 50k create+destroy (Health) while a job over 1000k (Position, Velocity) runs | `frame, job on 3 threads: schedule job, CompleteAllJobs, changes` | 100,000 | 47.60 | 38.36 | 54.87 | ns/change | 0.01 |
| j3. 50k create+destroy (Health) while a job over 1000k (Position, Velocity) runs | `inner: changes with job in flight, selective sync (main thread)` | 100,000 | 12.20 | 11.55 | 30.61 | ns/change | 0.00 |
| j3. 50k create+destroy (Health) while a job over 1000k (Position, Velocity) runs | `inner: CompleteAllJobs + changes (main thread)` | 100,000 | 34.86 | 26.04 | 45.27 | ns/change | 0.00 |

## Notes

- j1: an async job costs a record, a pooled job item, a queue slot and usually a hand-off to a pool thread; the blocking `ParallelFor` of one item runs inline and is the floor. Jobs are meant to cover at least tens of microseconds of work.
- j2: the async chain is as fast as three blocking calls while leaving the main thread free; scheduling the three jobs costs the main thread well under 0.1 ms.
- j3: structural changes on an archetype no job touches do not wait (selective sync); `CompleteAllJobs` first makes the main thread wait for the job. When the job already uses every core, the overlap cannot shorten the frame much; with one core left to the main thread it does.
- `alloc B/op` counts every thread (GC.GetTotalAllocatedBytes). The fractions of a byte per job come from the .NET thread pool's own work queues, which allocate a new segment now and then when many pump work items flow through them; the job system itself allocates nothing per Schedule/Complete after warm-up (JobTests.ScheduleCostsNoAllocationsAfterWarmUp).
- Selective sync: the slow job was still running when the structural changes finished in 39 of 41 measured frames, i.e. the changes did not wait for it.
