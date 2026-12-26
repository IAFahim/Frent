# The cost of scheduling a job in Unity

Measured on 2026-12-26 in players of Unity 7000.0.0a22 with Burst, Linux x64, AMD Ryzen 5 8500G (6 cores, 12 threads).
Microseconds on the main thread to schedule one job over a query with one chunk of 4 entities and to complete it, so
nearly all of it is the scheduling. Best of 200 samples of 20 calls each; the range over three runs.

| Call | IL2CPP | CoreCLR |
|---|---:|---:|
| `IForEach` job, `Schedule(query).Complete()` | 1.40 to 1.52 | 1.74 to 2.18 |
| the same, `ScheduleParallel` | 1.20 to 1.38 | 1.38 to 1.93 |
| generated `IJobEntity`, `Schedule(query).Complete()` | 1.29 to 1.37 | 1.70 to 2.12 |
| ten `IForEach` jobs, each after the one before, then one `Complete`: per job | 0.56 to 0.58 | 0.71 to 0.73 |
| Entities 7: an `ISystem` that schedules and completes one `IJobEntity`, through `SystemHandle.Update` | 1.17 to 1.21 | 1.37 to 1.96 |

The Entities row includes the update of its system, because Entities schedules an `IJobEntity` only from a system.

## From Burst code

The same calls when the code that schedules is Burst code itself, beside the same calls from managed code in the same runs. The
machine was busier than for the table above, so compare within this one. The range over two runs (IL2CPP) and three (CoreCLR).

| Call | IL2CPP, managed | IL2CPP, Burst | CoreCLR, managed | CoreCLR, Burst |
|---|---:|---:|---:|---:|
| `IForEach` job, `Schedule(query).Complete()` | 2.07 to 2.09 | 1.47 to 1.64 | 1.88 to 2.24 | 1.34 to 1.41 |
| ten `IForEach` jobs, each after the one before, then one `Complete`: per job | 0.75 to 0.77 | 0.52 to 0.61 | 0.74 to 0.75 | 0.49 to 0.60 |
| Entities 7: an `ISystem` that schedules and completes one `IJobEntity`, through `SystemHandle.Update` | 1.72 to 1.97 | 1.35 to 2.15 | 1.63 to 2.29 | 1.29 to 1.77 |

On Windows x64 (another machine, one run):

| Call | IL2CPP, managed | IL2CPP, Burst | CoreCLR, managed | CoreCLR, Burst |
|---|---:|---:|---:|---:|
| `IForEach` job, `Schedule(query).Complete()` | 2.00 | 1.44 | 1.93 | 1.55 |
| ten `IForEach` jobs, per job | 0.92 | 0.82 | 0.87 | 0.51 |
| Entities 7: one `IJobEntity` from an `ISystem` | 1.80 | 1.51 | 1.57 | 1.52 |

Per schedule, Burst code takes about a quarter off, and there Frent.Native costs the same as Entities within the noise.
