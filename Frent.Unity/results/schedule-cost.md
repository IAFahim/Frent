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
