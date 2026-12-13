# Unmanaged storage, 2026-12-13

Branch `unmanaged-storage`, compared with fork master `6c9cbba` and upstream `88e388a` on the same Linux x64 VM (Xeon 2.1 GHz, 4 cores, .NET 10.0.16, `DOTNET_PROCESSOR_COUNT=4`).

## What moved to native memory

| Storage | Before | Now |
|---|---|---|
| Components with no references (`!RuntimeHelpers.IsReferenceOrContainsReferences<T>()`) | `T[]` | 64-byte aligned native block |
| Archetype entity rows | `EntityIDOnly[]` | 64-byte aligned native block |
| Components containing references | `T[]` | `T[]` (unchanged) |

A grown block keeps its old block alive until `World.Dispose`, so a span or ref taken before a resize stays valid for the life of the world. Every block is freed on `World.Dispose`.

Still managed: the world entity table (each location holds an `Archetype` reference), sparse component sets, the lazily created sparse bitsets and link ids, and the `World`, `Archetype` and `Query` objects themselves.

## Checks

602/602 tests in Release and Debug, `Frent.Baseline --check` PASS, fuzz seeds 0, 1, 42, 1729, 7 and 99 at 200 steps and 3, 11 and 2026 at 2,000 steps. Every project builds with `-warnaserror` and no warnings.

## BenchmarkDotNet, out of process

Median of six full runs per tree, interleaved. This VM varies 10 to 30 percent between runs, so only the allocation columns and Two are clear.

| Workload | Upstream µs | Master µs | Branch µs | Master / branch | Managed B, master → branch |
|---|---:|---:|---:|---:|---:|
| Reads.One | 18.5 | 20.9 | 22.6 | 0.92× | 0 → 0 |
| Reads.Two | 37.8 | 38.1 | 29.7 | 1.28× | 0 → 0 |
| Reads.Four | 38.4 | 37.9 | 36.0 | 1.05× | 0 → 0 |
| Reads.Filter | 10.8 | 10.8 | 10.1 | 1.07× | 0 → 0 |
| Structural.Create | 587 | 529 | 500 | 1.06× | 845,632 → 517,280 |
| Structural.Destroy | 1,148 | 1,109 | 957 | 1.16× | 0 → 0 |
| Structural.Add | 2,790 | 2,463 | 2,286 | 1.08× | 362,616 → 0 |
| Structural.Remove | 3,481 | 2,754 | 3,084 | 0.89× | 0 → 0 |
| Updates.Single | 8.67 | 8.23 | 9.47 | 0.87× | 0 → 0 |
| Updates.Parallel | 8.18 | 7.75 | 8.64 | 0.90× | 0 → 0 |

Six more runs of the four rows where the branch looked slower gave master / branch: One 1.01×, Remove 1.41×, Single 0.99×, Parallel 0.95×.

## Best of many processes

The same workloads in a plain console program, warmed, taking the fastest of thousands of reads and 60 fresh worlds per structural row, over 10 to 14 separate processes per tree. This removes most of the VM noise.

| Workload | Master µs | Branch µs | Master / branch |
|---|---:|---:|---:|
| Reads.One | 12.36 | 12.38 | 1.00× |
| Reads.Two | 29.08 | 25.29 | 1.15× |
| Updates.Single | 6.69 | 6.69 | 1.00× |
| Updates.Parallel | 5.15 | 5.21 | 0.99× |
| Create, reserved capacity | 152 | 150 | 1.01× |
| Create | 198 | 187 | 1.06× |
| Destroy | 209 | 198 | 1.06× |
| Add | 443 | 420 | 1.05× |
| Remove | 424 | 425 | 1.00× |

No row is slower. The gains are modest: the hot loops were already tight on managed arrays, so moving the bytes to native memory mainly removes GC work rather than CPU time.

## Unity Entities

Not measured. Unity's editor and package registry are not reachable from this machine, and the editor needs a signed-in licence. `Frent.UnityBench` and the `Unity Entities parity benchmark` workflow run the same workloads on the self-hosted Unity runners.
