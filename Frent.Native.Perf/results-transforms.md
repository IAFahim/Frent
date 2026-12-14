# Frent.Native.Perf: transform hierarchy results

- Date (UTC): 2026-12-14. .NET 10.0.16, Ubuntu 24.04.5 LTS, X64, 4 logical CPUs, CPU: Intel(R) Xeon(R) Processor @ 2.10GHz.
- Harness: `dotnet run -c Release --project Frent.Native.Perf -- --transforms <label>` (writes `results-transforms-<label>.md`).
  One op = one entity with LocalTransform and LocalToWorld. Time = `ParentSystem.Run` + `LocalToWorldSystem.Run` of one
  update divided by the entity count. Changes are made in the untimed setup by marking the LocalTransform chunks of the
  named set changed (`ChunkView.MarkChanged`), after `IncrementVersion`. Each run: median of 21 iterations after >= 600 ms
  warmup, full GC before each iteration. `1 thread` = `ScheduleOptions.Threads(1)`; `4 threads` = default options.
- 5 runs back to back; the table shows the median of the per-run medians and, in brackets, the lowest and highest
  per-run median. Other agents were building and testing on the same 4-core VM (load average 2.7 to 5.7 during the runs),
  so differences under about 20-30% are noise, and the 4-thread rows are the noisiest.
- Steady updates allocate nothing on the GC heap (`SteadyUpdatesDoNotAllocate` test); the alloc column of single runs
  showed at most 0.4 B/op, from the harness, not from the systems.

| Scenario | Case | entities | median ns/entity (min-max of runs) | ms per update (median) |
|---|---|---:|---:|---:|
| 100k roots, no children | no change, 1 thread | 100,000 | 0.40 (0.34-0.46) | 0.040 |
| 100k roots, no children | no change, 4 threads | 100,000 | 0.47 (0.38-0.63) | 0.047 |
| 100k roots, no children | all changed, 1 thread | 100,000 | 7.02 (5.84-10.19) | 0.702 |
| 100k roots, no children | all changed, 4 threads | 100,000 | 3.20 (2.87-3.95) | 0.320 |
| 10k roots x 10 children | no change, 1 thread | 110,000 | 0.33 (0.31-0.35) | 0.036 |
| 10k roots x 10 children | no change, 4 threads | 110,000 | 0.41 (0.29-0.50) | 0.045 |
| 10k roots x 10 children | all changed, 1 thread | 110,000 | 15.44 (15.18-15.90) | 1.698 |
| 10k roots x 10 children | all changed, 4 threads | 110,000 | 8.10 (6.94-9.26) | 0.891 |
| 10k roots x 10 children | roots changed (children follow), 1 thread | 110,000 | 15.12 (13.34-17.76) | 1.663 |
| 10k roots x 10 children | roots changed (children follow), 4 threads | 110,000 | 5.75 (5.55-7.13) | 0.632 |
| 10k roots x 10 children | children changed, 1 thread | 110,000 | 20.60 (16.39-21.90) | 2.266 |
| 10k roots x 10 children | children changed, 4 threads | 110,000 | 6.21 (6.17-7.19) | 0.683 |
| chain of 1000 | no change, 1 thread | 1,000 | 1.70 (1.08-4.30) | 0.002 |
| chain of 1000 | no change, 4 threads | 1,000 | 1.68 (1.09-4.76) | 0.002 |
| chain of 1000 | root changed, 1 thread | 1,000 | 22.18 (18.93-36.74) | 0.022 |
| chain of 1000 | root changed, 4 threads | 1,000 | 31.38 (24.17-37.78) | 0.031 |
| 10k roots x 10 children | first update (attach + full), 1 thread | 110,000 | 89.10 (77.80-108.95) | 9.801 |
| 10k roots x 10 children | first update (attach + full), 4 threads | 110,000 | 79.13 (69.48-90.99) | 8.704 |

Reading the numbers:

- "no change": a quiet frame costs the parent sync's chunk version checks plus a scan of chunk versions per pass; no
  thread is woken (each pass is planned on the rows of changed chunks). About 35-50 us for 100k-110k entities.
- "all changed", 10k x 10: every child is recomputed through the depth-first walk (entity lookup, change check,
  parent * TRS) plus the mark pass. The walk parallelizes over chunks of roots.
- "roots changed": only root chunks are marked; children are recomputed because their parent was. No mark-pass climbing.
- Chain of 1000: one root, so the walk is serial whatever the thread count; each level is a chain of dependent loads
  (parent's Child buffer -> entity table -> chunk). The 4-thread row only adds noise.
- First update: attaching 100k children (bulk PreviousParent add, 10k per-entity Child buffer adds, 100k appends,
  validation of the touched buffers) plus a full recompute. A one-time cost when a scene is loaded.
