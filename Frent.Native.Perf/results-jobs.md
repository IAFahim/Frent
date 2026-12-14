# Frent.Native.Perf async jobs results: `jobs`

- Date (UTC): 2026-12-14 15:22
- .NET 10.0.16, Ubuntu 24.04.5 LTS, X64, 4 logical CPUs, CPU: Intel(R) Xeon(R) Processor @ 2.30GHz
- Environment.ProcessorCount = 4; harness wall time 14.9s. Library built Release.
- Same measurement core as results-native.md (warmup >= 600 ms, median of the measured iterations, full GC before each iteration outside timing), except the rows marked *inner*, which time only the structural-change section inside each frame (median over frames).
- The machine has 4 logical CPUs shared with other work, so treat differences under about 15% as noise.

| Scenario | API | ops/iter | median | min | max | unit | alloc B/op |
|---|---|---:|---:|---:|---:|---|---:|
| j1. Empty job overhead | `NativeJobs.ParallelFor(ref job, 1) (blocking reference)` | 2,000 | 32.28 | 31.66 | 50.27 | ns/job | 0.17 |
| j1. Empty job overhead | `NativeJobs.Schedule(job, 1).Complete()` | 2,000 | 967.84 | 475.47 | 1050.47 | ns/job | 0.30 |
| j1. Empty job overhead | `2000 x NativeJobs.Schedule(job, 1), JobHandle.CompleteAll` | 2,000 | 1207.00 | 1050.31 | 1910.28 | ns/job | 0.63 |
| j1. Empty job overhead | `chain of 2000: h = NativeJobs.Schedule(job, 1, h); h.Complete()` | 2,000 | 830.53 | 690.92 | 903.66 | ns/job | 0.31 |
| j1. Empty job overhead | `chain of 2000 via tracker: world.ScheduleParallelFor(job, 1, Write<Position>); CompleteAllJobs` | 2,000 | 976.41 | 480.96 | 1897.03 | ns/job | 0.29 |
| j2. Chain of 3 passes over 1000k | `3 x query.ForEach (1 thread, reference)` | 1,000,000 | 9.03 | 5.98 | 14.49 | ns/entity | 0.00 |
| j2. Chain of 3 passes over 1000k | `3 x query.ScheduleParallelForEach (blocking)` | 1,000,000 | 2.36 | 1.58 | 5.08 | ns/entity | 0.00 |
| j2. Chain of 3 passes over 1000k | `3 x query.ScheduleForEach (tracker chains them), last.Complete()` | 1,000,000 | 2.36 | 1.57 | 4.82 | ns/entity | 0.00 |
| j2. Chain of 3 passes over 1000k | `3 x query.ScheduleForEach with explicit dependsOn, last.Complete()` | 1,000,000 | 2.51 | 1.70 | 4.67 | ns/entity | 0.00 |
| j2. Chain of 3 passes over 1000k | `main-thread time to schedule the 3 jobs (completed outside timing)` | 1,000,000 | 0.08 | 0.07 | 0.29 | ns/entity | 0.00 |
| j3. 50k create+destroy (Health) while a job over 1000k (Position, Velocity) runs | `slow job only: ScheduleForEach<SlowMoveJob>().Complete()` | 100,000 | 24.07 | 17.58 | 48.02 | ns/change | 0.01 |
| j3. 50k create+destroy (Health) while a job over 1000k (Position, Velocity) runs | `changes only, no job in flight` | 100,000 | 8.15 | 7.74 | 10.98 | ns/change | 0.01 |
| j3. 50k create+destroy (Health) while a job over 1000k (Position, Velocity) runs | `frame: schedule job, changes (selective sync), Complete` | 100,000 | 28.81 | 22.70 | 57.11 | ns/change | 0.01 |
| j3. 50k create+destroy (Health) while a job over 1000k (Position, Velocity) runs | `frame: schedule job, CompleteAllJobs, changes` | 100,000 | 30.04 | 27.06 | 46.54 | ns/change | 0.01 |
| j3. 50k create+destroy (Health) while a job over 1000k (Position, Velocity) runs | `frame, job on 3 threads: schedule job, changes (selective sync), Complete` | 100,000 | 28.52 | 24.04 | 69.35 | ns/change | 0.01 |
| j3. 50k create+destroy (Health) while a job over 1000k (Position, Velocity) runs | `frame, job on 3 threads: schedule job, CompleteAllJobs, changes` | 100,000 | 39.44 | 35.92 | 64.68 | ns/change | 0.01 |
| j3. 50k create+destroy (Health) while a job over 1000k (Position, Velocity) runs | `inner: changes with job in flight, selective sync (main thread)` | 100,000 | 14.46 | 12.74 | 24.76 | ns/change | 0.00 |
| j3. 50k create+destroy (Health) while a job over 1000k (Position, Velocity) runs | `inner: CompleteAllJobs + changes (main thread)` | 100,000 | 42.78 | 33.11 | 54.25 | ns/change | 0.00 |

## Notes

- j1: an async job costs a record, a pooled job item, a queue slot and usually a hand-off to a pool thread; the blocking `ParallelFor` of one item runs inline and is the floor. Jobs are meant to cover at least tens of microseconds of work.
- j2: the async chain is as fast as three blocking calls while leaving the main thread free; scheduling the three jobs costs the main thread well under 0.1 ms.
- j3: structural changes on an archetype no job touches do not wait (selective sync); `CompleteAllJobs` first makes the main thread wait for the job. When the job already uses every core, the overlap cannot shorten the frame much; with one core left to the main thread it does.
- `alloc B/op` counts every thread (GC.GetTotalAllocatedBytes). The fractions of a byte per job come from the .NET thread pool's own work queues, which allocate a new segment now and then when many pump work items flow through them; the job system itself allocates nothing per Schedule/Complete after warm-up (JobTests.ScheduleCostsNoAllocationsAfterWarmUp).
- Selective sync: the slow job was still running when the structural changes finished in 41 of 41 measured frames, i.e. the changes did not wait for it.
