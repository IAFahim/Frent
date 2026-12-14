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


## Wave 7: cleanup-based ParentSystem, wide splitting, Static (before = 6c714d7, after = this branch)

- `PreviousParent` and `Child` are cleanup components: destroyed children and parents are found from the pending
  entities; no count bookkeeping, no validation of every buffer after a destroy; an owner table replaces entry-by-entry
  validation of changed holders. Parents with >= 256 children are handed to a wide pass split over the threads.
  `Static` children are not recomputed when an ancestor moves.
- The VM was shared with two other agents building and testing (load average 2.6 to 11 during the A/B runs, 14 to 24
  during the full-bench runs), so the 4-thread rows are noisy and single full-bench differences under about 30-40% mean
  nothing.

### Focused A/B (interleaved), ms per update

A small harness (`/tmp`, not in the repo) built against the old and the new sources, run alternately 10 times each with
`DOTNET_TieredCompilation=0`; each run reports the median of 41 updates (401 for the chain). Shown: median of the 10
run medians (min-max).

| Case | before ms | after ms | change |
|---|---:|---:|---:|
| 100k roots, all changed, 1 thread (control: code unchanged) | 0.609 (0.526-1.509) | 0.567 (0.512-0.869) | -7% |
| 10k roots x 10, roots changed, 1 thread | 1.775 (1.644-2.894) | 1.560 (1.400-2.500) | -12% |
| 10k roots x 10, children changed, 1 thread | 2.117 (1.875-3.203) | 1.891 (1.768-2.869) | -11% |
| 10k roots x 10, roots changed, 4 threads | 1.193 (0.840-1.999) | 1.350 (0.807-2.291) | +13% |
| 1 root x 100k children, root changed, 1 thread | 1.700 (1.388-2.496) | 1.406 (1.330-2.262) | -17% |
| 1 root x 100k children, root changed, 4 threads | 1.550 (1.386-2.187) | 0.885 (0.700-2.160) | -43% |
| chain of 1000, root changed, 1 thread | 0.026 (0.017-0.031) | 0.017 (0.016-0.030) | -35% |
| 10 roots x 1 x 10k grandchildren, root changed, 4 threads | 1.594 (1.403-2.302) | 0.885 (0.736-1.539) | -45% |
| 1k children destroyed + 1k attached: ParentSystem.Run | 2.486 (2.011-2.880) | 1.321 (1.230-1.783) | -47% |
| 1k children destroyed + 1k attached: LocalToWorldSystem.Run, 1 thread | 4.422 (3.666-5.380) | 3.989 (3.603-5.123) | -10% |
| 10 roots destroyed (100 orphans) + 100 reattached: ParentSystem.Run | 0.634 (0.560-0.969) | 0.101 (0.084-0.140) | -84% |
| 10 roots destroyed (100 orphans) + 100 reattached: LocalToWorldSystem.Run, 1 thread | 0.409 (0.385-0.571) | 0.400 (0.337-0.529) | -2% |

### Full `--transforms` bench, 5 runs each, alternating after/before (very noisy, see above)

Median of the 5 per-run medians (min-max). The destroy rows and the wide rows are new in this wave (the "before" binary
is the old library with the new bench file). `Static` has no "before".

| Scenario | Case | before ns/entity med (min-max) | after ns/entity med (min-max) | after ms/update | change |
|---|---|---:|---:|---:|---:|
| 100k roots, no children | no change, 1 thread | 0.41 (0.28-0.44) | 0.41 (0.28-0.43) | 0.041 | +0% |
| 100k roots, no children | no change, 4 threads | 0.26 (0.18-0.28) | 0.23 (0.21-0.28) | 0.023 | -12% |
| 100k roots, no children | all changed, 1 thread | 10.26 (6.29-97.87) | 12.09 (5.96-103.19) | 1.209 | +18% |
| 100k roots, no children | all changed, 4 threads | 3.91 (3.35-7.83) | 5.41 (3.06-14.68) | 0.541 | +38% |
| 10k roots x 10 children | no change, 1 thread | 0.28 (0.25-0.37) | 0.36 (0.27-0.40) | 0.040 | +29% |
| 10k roots x 10 children | no change, 4 threads | 0.26 (0.21-0.38) | 0.28 (0.19-0.37) | 0.031 | +8% |
| 10k roots x 10 children | all changed, 1 thread | 22.20 (15.60-26.04) | 24.51 (19.61-28.57) | 2.696 | +10% |
| 10k roots x 10 children | all changed, 4 threads | 13.33 (11.94-15.23) | 15.32 (12.25-31.65) | 1.685 | +15% |
| 10k roots x 10 children | roots changed (children follow), 1 thread | 15.03 (13.64-16.50) | 21.95 (17.35-22.77) | 2.414 | +46% |
| 10k roots x 10 children | roots changed (children follow), 4 threads | 9.17 (5.98-14.97) | 19.50 (11.57-25.18) | 2.145 | +113% |
| 10k roots x 10 children | children changed, 1 thread | 20.54 (15.50-25.40) | 27.55 (20.05-31.71) | 3.030 | +34% |
| 10k roots x 10 children | children changed, 4 threads | 14.54 (7.17-23.67) | 19.11 (8.30-32.13) | 2.102 | +31% |
| 10k roots x 10 children, destroys | 1k children destroyed + 1k attached, 1 thread | 99.71 (76.58-204.76) | 99.30 (88.51-123.49) | 10.923 | -0% |
| 10k roots x 10 children, destroys | 1k children destroyed + 1k attached, 4 threads | 120.05 (106.10-122.05) | 85.06 (68.98-126.11) | 9.357 | -29% |
| 10k roots x 10 children, destroys | 10 roots destroyed + 100 orphans reattached, 1 thread | 76.45 (60.67-85.15) | 54.41 (45.85-62.06) | 5.985 | -29% |
| 10k roots x 10 children, destroys | 10 roots destroyed + 100 orphans reattached, 4 threads | 60.53 (50.84-87.79) | 48.13 (22.69-56.00) | 5.294 | -20% |
| 1 root x 100k children | no change, 1 thread | 0.26 (0.14-0.29) | 0.16 (0.16-0.18) | 0.016 | -38% |
| 1 root x 100k children | no change, 4 threads | 0.24 (0.14-0.37) | 0.17 (0.16-0.23) | 0.017 | -29% |
| 1 root x 100k children | root changed, 1 thread | 18.46 (13.97-21.17) | 20.35 (15.11-26.72) | 2.035 | +10% |
| 1 root x 100k children | root changed, 4 threads | 17.98 (14.09-19.33) | 11.62 (10.17-27.54) | 1.162 | -35% |
| 1 root x 100k children | children changed, 1 thread | 17.98 (16.65-35.97) | 19.65 (17.59-28.97) | 1.965 | +9% |
| 1 root x 100k children | children changed, 4 threads | 19.42 (16.46-28.36) | 12.86 (8.75-29.29) | 1.286 | -34% |
| 10 roots x 1 x 10k grandchildren | root changed, 1 thread | 16.08 (14.31-18.06) | 16.11 (15.42-16.21) | 1.611 | +0% |
| 10 roots x 1 x 10k grandchildren | root changed, 4 threads | 18.72 (14.36-19.14) | 17.08 (9.47-24.68) | 1.708 | -9% |
| 1 root x 100k Static children | root changed, 1 thread | - | 7.24 (5.37-13.33) | 0.724 | - |
| 1 root x 100k Static children | root changed, 4 threads | - | 6.65 (5.72-11.31) | 0.665 | - |
| chain of 1000 | no change, 1 thread | 1.63 (0.90-2.98) | 1.04 (0.88-4.86) | 0.001 | -36% |
| chain of 1000 | no change, 4 threads | 1.83 (1.40-2.60) | 0.64 (0.53-3.61) | 0.001 | -65% |
| chain of 1000 | root changed, 1 thread | 19.69 (18.08-34.37) | 30.30 (19.87-39.01) | 0.030 | +54% |
| chain of 1000 | root changed, 4 threads | 19.61 (17.16-33.01) | 26.67 (18.58-40.15) | 0.027 | +36% |
| 10k roots x 10 children | first update (attach + full), 1 thread | 133.09 (102.29-153.68) | 133.50 (111.40-160.25) | 14.685 | +0% |
| 10k roots x 10 children | first update (attach + full), 4 threads | 98.26 (95.22-154.70) | 134.69 (110.56-140.57) | 14.816 | +37% |

Reading the numbers:

- Destroys: the parent sync of a frame that destroys 10 parents drops from about 0.6 ms to 0.1 ms (it no longer
  validates every Child buffer); 1k destroyed children plus 1k attaches from about 2.5 ms to 1.3 ms. The LocalToWorld
  part of these frames is dominated by per-chunk change detection: a destroy moves the last row of the archetype into
  the hole, which marks the whole chunk changed, so most child chunks are recomputed (as before).
- Wide hierarchies on 4 threads: one root with 100k children, or 10 roots each with one child that has 10k children,
  go from one thread's walk (about 1.5 ms) to about 0.5-0.9 ms. One thread is unchanged (splitting is off then).
- `Static`: one root with 100k static children, root changed: about 6-7 ns per entity against about 16-25 for the same
  scene without the tag (visit and skip instead of recompute; their LocalToWorld change versions stay untouched).
- A chain is still walked by one thread.
