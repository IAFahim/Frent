# Frent.HeadToHead results

Five ECS libraries, the same scenarios, the same components, one process per benchmark case. How to run it, and how both Frents share one process, is in [README.md](README.md). The raw BenchmarkDotNet reports are in [results/](results/).

## Setup

| | |
|---|---|
| Machine | shared cloud VM, Intel Xeon @ 2.30 GHz (AVX-512), 4 vCPUs, 15 GB RAM, nothing else running |
| OS | Ubuntu 24.04.5 LTS, kernel 6.18.44 |
| Runtime | .NET SDK 10.0.116, runtime 10.0.16, X64 RyuJIT; workstation concurrent GC; TieredCompilation / TieredPGO at defaults |
| Harness | BenchmarkDotNet 0.14.0, `MemoryDiagnoser` |
| Frent branch | `feature/unity-bench` at `1dd9a8d7d0197b0f1f6a516b5c92a6e0cda60de0` ("Unity packages: single-threaded IJob path, package docs, plugin build script") |
| Branch base | `c9cc1524aa327fb2ce77779760e53975048476f8` ("Merge branch 'wave3-unity-safety' into unmanaged-core"). The previous run used `179bade` on base `4e49321`; see [Change since the previous run](#change-since-the-previous-run-179bade-on-base-4e49321) |
| Frent master | `f7ded64698c2072cb643ec934ec9ade8a413e3e9` (detached worktree, compiled as `Frent.Master.dll`) |
| Frent.Native | this repository's `Frent.Native/` at the branch commit above |
| Arch | `Arch` 3.2.0 (with its own dependencies `Arch.LowLevel` 1.1.5, `ZeroAllocJobScheduler` 2.0.1, `Collections.Pooled` 2.0.0-preview.27, `CommunityToolkit.HighPerformance` 8.2.2, `Microsoft.Extensions.ObjectPool` 7.0.0) |
| Friflo | `Friflo.Engine.ECS` 3.6.0 (with `Friflo.Json.Fliox` 1.0.4, `Friflo.Json.Burst` 1.0.4, `Friflo.Json.Fliox.Annotation` 1.0.4) |
| Date | 2026-12-14 |

BenchmarkDotNet job: 2 launches (separate processes) × (3 warmup + 10 measured iterations of about 250 ms) for `Iterate` and `MultithreadIterate`. The structural scenarios use 2 launches × (3 warmup + 15 measured iterations), each one invocation on a fresh world built in `[IterationSetup]`. Every GlobalSetup checks the scenario's result before timing (see README). It then runs the scenario repeatedly for at least 0.5 s (iteration scenarios) or 1.5 s and 5 rounds (structural scenarios) and sleeps, so that tiered compilation has installed optimized code before BDN starts measuring.

Full run: 90 cases, 0 failed, **13 min 38 s** (818.51 s) of BenchmarkDotNet wall time. The memory mode took 17 s with 7 child processes per cell, and `--verify` takes about 5 s.

**How to read the tables.** Each cell is `mean ±StdDev · ns per entity · ratio to Frent master`. The ratio (in bold) is BDN's per-case mean ratio, and below 1.00× means faster than master. "ns/e" divides the mean by N. For the structural scenarios it covers the whole pair of operations per entity (create + destroy, add + remove, tag + untag). All numbers come from one full run on a noisy shared VM. Treat differences below about 15 %, or inside the StdDev, as ties. Master's own cell is noisy in several places in this run (for example Iterate at 10k, CreateDestroy at 10k, QueryWide at 10k and 1M), and every ratio in that row moves with it.

## API used per library

| Scenario | Frent master / branch | Frent.Native | Arch | Friflo |
|---|---|---|---|---|
| Iterate | `query.Inline<MoveAction, Position, Velocity>(default)` (struct `IAction<Position, Velocity>`). The branch-only column uses `query.CreateNativeView<Position, Velocity>()` and `view.ForEach<MoveAction, ...>(ref a)` | `query.ForEach<NativeMove, Position, Velocity>(ref job)` (struct `IForEach`) | `world.InlineQuery<ArchMove, Position, Velocity>(in desc, ref job)` (struct `IForEach<T0, T1>`) | `foreach (var (pos, vel, _) in query.Chunks)` span loop |
| MultithreadIterate | `world.Update<MtUpdate>()`, where `MtUpdate : MultithreadUpdateTypeAttribute` marks the `Update` of `MtVelocity : IUpdate<Position>` (the world holds Position + MtVelocity, same 24-byte layout). It runs on the .NET ThreadPool in chunks of max(N / cores, 256). The branch-only column uses `Parallel.For` over `NativeQueryView` batches (1024 rows) with `ForEachInBatch` | `query.ScheduleParallelForEach<NativeMove, Position, Velocity>(job)` with default `ScheduleOptions` (all cores, the caller works too; **runs inline below 16,384 entities per thread, so N = 10k is single-threaded**) | `world.InlineParallelQuery<ArchMove, Position, Velocity>(in desc, ref job)` with `World.SharedJobScheduler = new JobScheduler(0)` (0 = one worker per core) | `query.ForEach(...).RunParallel()` with `new EntityStore { JobRunner = new ParallelJobRunner(Environment.ProcessorCount) }` |
| CreateDestroy | `world.Create(pos, vel)`; `entity.Delete()` | `world.CreateEntity(pos, vel)`; `world.DestroyEntity(e)` | `world.Create(pos, vel)`; `world.Destroy(e)` | `store.CreateEntity(pos, vel)`; `entity.DeleteEntity()` |
| CreateDestroyBulk | **n/a**: no bulk create or destroy API | `world.CreateEntities(archetype, n)`; `world.DestroyEntities(query)` | `world.Create(Span<Entity>, in Signature, n)`; `world.Destroy(in QueryDescription)` | `archetype.CreateEntities(n)`. There is no bulk delete, so this deletes per entity with `entity.DeleteEntity()` |
| AddRemove | `entity.Add(new Health())`; `entity.Remove<Health>()` | `world.AddComponent(e, new Health())`; `world.RemoveComponent<Health>(e)` | `world.Add(e, new Health())`; `world.Remove<Health>(e)` | `entity.AddComponent(new FHealth())`; `entity.RemoveComponent<FHealth>()` |
| QueryWide | **no by-query API.** `query.InlineWithEntities<TagAction, Position>(default)` calls `entity.Tag<Tag>()` and then `entity.Untag<Tag>()` per entity. Frent defers these while the query runs and plays them back at the end, so this is the deferred, command-buffer path | `world.AddComponent<Tag>(query)` / `world.RemoveComponent<Tag>(query)`, which relabels whole chunks in place | `world.Add(in desc, new Tag())` / `world.Remove<Tag>(in desc)` | `query.Entities.ApplyBatch(new EntityBatch().AddTag<FTag>())` / `.RemoveTag<FTag>()` |

Friflo needs its marker interfaces, so it uses field-for-field mirrors of the components (`FPosition : IComponent`, ..., `FTag : ITag`). The bulk-created entities are zeroed in all three libraries. Nobody sets values after a bulk create.

## Iterate (single thread, `p += v` over all N)

| N | Frent master | Frent branch | branch NativeQueryView | Frent.Native | Arch | Friflo |
|---:|---:|---:|---:|---:|---:|---:|
| 10,000 | 11.7 μs ±2.15 · 1.2 ns/e | 9.54 μs ±0.61 · 1.0 ns/e · **0.85×** | 10.1 μs ±2.00 · 1.0 ns/e · **0.90×** | 9.95 μs ±1.27 · 1.0 ns/e · **0.88×** | 9.39 μs ±0.95 · 0.9 ns/e · **0.83×** | 8.44 μs ±0.20 · 0.8 ns/e · **0.75×** |
| 100,000 | 103 μs ±4.82 · 1.0 ns/e | 102 μs ±5.90 · 1.0 ns/e · **0.99×** | 127 μs ±23.6 · 1.3 ns/e · **1.23×** | 121 μs ±12.0 · 1.2 ns/e · **1.17×** | 140 μs ±22.3 · 1.4 ns/e · **1.36×** | 109 μs ±4.83 · 1.1 ns/e · **1.05×** |
| 1,000,000 | 1.22 ms ±0.07 · 1.2 ns/e | 1.20 ms ±0.04 · 1.2 ns/e · **0.98×** | 1.59 ms ±0.40 · 1.6 ns/e · **1.30×** | 1.42 ms ±0.17 · 1.4 ns/e · **1.16×** | 2.08 ms ±0.58 · 2.1 ns/e · **1.70×** | 1.19 ms ±0.17 · 1.2 ns/e · **0.98×** |

## MultithreadIterate (the same pass on all 4 cores)

| N | Frent master | Frent branch | branch NativeQueryView | Frent.Native | Arch | Friflo |
|---:|---:|---:|---:|---:|---:|---:|
| 10,000 | 13.7 μs ±0.83 · 1.4 ns/e | 13.6 μs ±0.76 · 1.4 ns/e · **1.00×** | 15.3 μs ±0.93 · 1.5 ns/e · **1.12×** | 10.2 μs ±0.44 · 1.0 ns/e · **0.75×** | 12.3 μs ±1.22 · 1.2 ns/e · **0.90×** | 6.34 μs ±0.87 · 0.6 ns/e · **0.46×** |
| 100,000 | 68.4 μs ±10.5 · 0.7 ns/e | 63.7 μs ±5.09 · 0.6 ns/e · **0.95×** | 95.4 μs ±13.5 · 1.0 ns/e · **1.43×** | 61.7 μs ±6.95 · 0.6 ns/e · **0.92×** | 81.8 μs ±6.73 · 0.8 ns/e · **1.22×** | 38.2 μs ±5.84 · 0.4 ns/e · **0.57×** |
| 1,000,000 | 676 μs ±65.1 · 0.7 ns/e | 547 μs ±74.8 · 0.5 ns/e · **0.82×** | 522 μs ±36.1 · 0.5 ns/e · **0.78×** | 741 μs ±47.2 · 0.7 ns/e · **1.11×** | 534 μs ±36.3 · 0.5 ns/e · **0.80×** | 509 μs ±45.7 · 0.5 ns/e · **0.76×** |

The branch's `NativeQueryView` column in MultithreadIterate allocates about 2.1 KB per call, as in the previous run. Every other cell in both iteration scenarios allocates nothing.

## CreateDestroy (per entity: create N, then destroy N)

| N | Frent master | Frent branch | Frent.Native | Arch | Friflo |
|---:|---:|---:|---:|---:|---:|
| 10,000 | 629 μs ±194 · 62.9 ns/e | 269 μs ±33.5 · 26.9 ns/e · **0.47×** | 198 μs ±15.6 · 19.8 ns/e · **0.34×** | 416 μs ±21.6 · 41.6 ns/e · **0.73×** | 422 μs ±69.9 · 42.2 ns/e · **0.74×** |
| 100,000 | 5.71 ms ±0.47 · 57.1 ns/e | 3.08 ms ±0.04 · 30.8 ns/e · **0.54×** | 2.13 ms ±0.07 · 21.3 ns/e · **0.38×** | 5.31 ms ±0.70 · 53.1 ns/e · **0.94×** | 5.85 ms ±1.16 · 58.5 ns/e · **1.03×** |
| 1,000,000 | 49.2 ms ±3.82 · 49.2 ns/e | 40.9 ms ±5.24 · 40.9 ns/e · **0.84×** | 30.1 ms ±3.22 · 30.1 ns/e · **0.61×** | 55.5 ms ±1.72 · 55.5 ns/e · **1.13×** | 74.2 ms ±5.56 · 74.2 ns/e · **1.52×** |

Allocated (managed, per invocation): 

| N | Frent master | Frent branch | Frent.Native | Arch | Friflo |
|---:|---:|---:|---:|---:|---:|
| 10,000 | 1.50 MB | 0 | 0 | 776 KB | 1.82 MB |
| 100,000 | 12.05 MB | 0 | 0 | 7.41 MB | 14.66 MB |
| 1,000,000 | 96.46 MB | 0 | 0 | 76.93 MB | 117.42 MB |

## CreateDestroyBulk (bulk create N, then bulk destroy)

Managed Frent (master and branch) is **n/a**: it has no bulk API. For comparison, master's per-entity CreateDestroy in this run is 63, 57 and 49 ns/entity at 10k, 100k and 1M, and the branch's is 27, 31 and 41.

| N | Frent.Native | Arch | Friflo |
|---:|---:|---:|---:|
| 10,000 | 46.5 μs ±5.17 · 4.6 ns/e | 163 μs ±15.4 · 16.3 ns/e | 380 μs ±20.2 · 38.0 ns/e |
| 100,000 | 354 μs ±20.0 · 3.5 ns/e | 1.94 ms ±0.22 · 19.4 ns/e | 4.52 ms ±0.21 · 45.2 ns/e |
| 1,000,000 | 11.8 ms ±1.62 · 11.8 ns/e | 36.6 ms ±2.68 · 36.6 ns/e | 46.5 ms ±4.48 · 46.5 ns/e |

Allocated (managed, per invocation): 

| N | Frent.Native | Arch | Friflo |
|---:|---:|---:|---:|
| 10,000 | 0 | 776 KB | 1.06 MB |
| 100,000 | 0 | 7.34 MB | 8.95 MB |
| 1,000,000 | 0 | 69.28 MB | 76.43 MB |

## AddRemove (per entity: add Health to N, then remove it)

| N | Frent master | Frent branch | Frent.Native | Arch | Friflo |
|---:|---:|---:|---:|---:|---:|
| 10,000 | 604 μs ±19.1 · 60.4 ns/e | 488 μs ±22.8 · 48.8 ns/e · **0.81×** | 412 μs ±69.0 · 41.2 ns/e · **0.68×** | 784 μs ±22.2 · 78.4 ns/e · **1.30×** | 590 μs ±101 · 59.0 ns/e · **0.98×** |
| 100,000 | 7.51 ms ±1.36 · 75.2 ns/e | 5.99 ms ±0.19 · 59.9 ns/e · **0.82×** | 3.80 ms ±0.09 · 38.0 ns/e · **0.52×** | 8.79 ms ±0.78 · 87.9 ns/e · **1.20×** | 6.04 ms ±1.17 · 60.4 ns/e · **0.83×** |
| 1,000,000 | 99.5 ms ±14.4 · 99.5 ns/e | 93.8 ms ±15.7 · 93.8 ns/e · **0.96×** | 67.3 ms ±5.04 · 67.3 ns/e · **0.69×** | 96.1 ms ±3.10 · 96.1 ns/e · **0.98×** | 75.8 ms ±9.66 · 75.8 ns/e · **0.78×** |

Allocated (managed, per invocation): 

| N | Frent master | Frent branch | Frent.Native | Arch | Friflo |
|---:|---:|---:|---:|---:|---:|
| 10,000 | 1.12 MB | 0 | 0 | 584 KB | 1.03 MB |
| 100,000 | 8.92 MB | 0 | 0 | 5.90 MB | 8.37 MB |
| 1,000,000 | 71.31 MB | 0 | 0 | 79.56 MB | 67.10 MB |

## QueryWide (tag every match of a query, then untag every match)

| N | Frent master | Frent branch | Frent.Native | Arch | Friflo |
|---:|---:|---:|---:|---:|---:|
| 10,000 | 1.99 ms ±0.41 · 198.8 ns/e | 1.86 ms ±0.09 · 185.6 ns/e · **0.97×** | 4.01 μs ±0.78 · 0.4 ns/e · **<0.01×** | 111 μs ±19.9 · 11.1 ns/e · **0.06×** | 1.49 ms ±0.29 · 149.1 ns/e · **0.78×** |
| 100,000 | 17.6 ms ±0.38 · 176.2 ns/e | 22.0 ms ±3.53 · 219.6 ns/e · **1.25×** | 12.2 μs ±1.35 · 0.1 ns/e · **<0.01×** | 1.85 ms ±0.40 · 18.5 ns/e · **0.10×** | 12.4 ms ±1.61 · 124.3 ns/e · **0.71×** |
| 1,000,000 | 237 ms ±43.4 · 237.0 ns/e | 188 ms ±6.16 · 187.8 ns/e · **0.82×** | 146 μs ±18.2 · 0.1 ns/e · **<0.01×** | 32.6 ms ±3.95 · 32.6 ns/e · **0.14×** | 135 ms ±18.9 · 135.3 ns/e · **0.59×** |

Allocated (managed, per invocation): 

| N | Frent master | Frent branch | Frent.Native | Arch | Friflo |
|---:|---:|---:|---:|---:|---:|
| 10,000 | 2.39 MB | 1.41 MB | 0 | 543 KB | 905 KB |
| 100,000 | 20.86 MB | 13.00 MB | 0 | 5.37 MB | 11.52 MB |
| 1,000,000 | 184.47 MB | 121.56 MB | 0 | 53.63 MB | 92.26 MB |

## Bytes per entity

From `--memory`. Each cell comes from a fresh child process: create one entity, sample, create N more with the per-entity API, sample again. The cell is the delta divided by N, the median of 7 processes. The full table, including GC committed, is in [results/memory.md](results/memory.md). Component payload: 24 B.

**GC heap delta** (`GC.GetTotalMemory(true)`, managed objects only):

| N | Frent master | Frent branch | Frent.Native | Arch | Friflo |
|---:|---:|---:|---:|---:|---:|
| 10,000 | 75.0 | 0.0 | 0.0 | 49.7 | 83.5 |
| 100,000 | 60.3 | 0.0 | 0.0 | 52.3 | 68.0 |
| 1,000,000 | 48.2 | 0.0 | 0.0 | 52.7 | 54.5 |

**RssAnon delta** (`/proc/self/status`: resident anonymous memory, so GC heap *plus* native memory; this is the column that compares managed and unmanaged storage):

| N | Frent master | Frent branch | Frent.Native | Arch | Friflo |
|---:|---:|---:|---:|---:|---:|
| 10,000 | 261.3 | 217.1 | 28.7 | 146.6 | 327.3 |
| 100,000 | 109.5 | 58.7 | 58.3 | 116.1 | 123.4 |
| 1,000,000 | 61.5 | 43.8 | 38.7 | 71.1 | 69.5 |

## Reading

**Iterate.** A single-threaded `p += v` at these sizes is memory-bound, and most cells are close. At 10k every library lands between 8.4 and 11.7 µs. Master's own cell there is noisy (±2.15 µs, median 12.5 µs), which pulls every ratio in that row below 1.0, so the 10k row is a tie. At 100k and 1M the branch and master are level (0.99x and 0.98x, tight errors), and Friflo is level with both. **Arch** is again the slowest at 100k and 1M (1.36x and 1.70x). Its 1M cell is noisy (±0.58 ms, median 2.34 ms), but it was also the slowest at those sizes in the previous run. Arch also has a chunk API that this suite does not measure. Frent.Native reads 1.17x and 1.16x at 100k and 1M. That is close to the noise line (1.42 ±0.17 ms against 1.22 ±0.07 ms at 1M), and in the previous run it was level with master. See the change section. The branch's `NativeQueryView` at 1M (1.30x) is inconclusive: its StdDev is 0.40 ms and its median is 1.28 ms, close to master.

**MultithreadIterate.** Friflo is fastest at 10k and 100k (0.46x and 0.57x). At 1M four results sit within each other's StdDev: Friflo (509 µs, 0.76x), the branch's `NativeQueryView` with `Parallel.For` (522 µs, 0.78x), Arch (534 µs, 0.80x) and the branch's `world.Update<T>` (547 µs, 0.82x). Master is at 676 µs. **Frent.Native is the slowest at 1M** (741 µs, 1.11x). Against master alone that is within the noise, but it is 35 to 45 % behind the four leaders. Its speedup over its own single-threaded pass (1.9x) is in the same range as master's (1.8x), the branch's (2.2x) and Friflo's (2.3x), so part of the gap comes from its single-threaded pass, which is also slower in this run. At 10k Frent.Native runs inline by design (default 16,384 entities per thread), so its 10.2 µs equals its single-threaded time, and that is still the fastest Frent result at 10k (0.75x). At 100k it is level with master (0.92x). The branch's `world.Update<T>` against master's: level at 10k and 100k (1.00x and 0.95x), and 0.82x at 1M with a StdDev of 10 to 14 % on both sides, so a small lead at most. The branch's `NativeQueryView` path is slower than master at 10k and 100k (1.12x and 1.43x). The 10k result matches the previous run. The 100k gap grew from 1.13x, and its StdDev is about 14 %. Managed Frent's `world.Update<T>` at 10k (13.6 to 13.7 µs) is slower than the branch's own single-threaded Inline (9.5 µs), because dispatch costs more than the work at that size.

**CreateDestroy (per entity).** **Frent.Native is fastest at every N** (20 to 30 ns per entity pair, 0.34 to 0.61x). **The branch is second at every N** (27 to 41 ns, 0.47 to 0.84x), and it no longer allocates anything on the GC heap in this scenario (master: 1.5 to 96 MB per invocation). The 10k ratios are soft because master's 10k cell has a StdDev of 194 µs on 629 µs. In ns per entity the branch (26.9) is still ahead of Arch (41.6) and Friflo (42.2) there. At 100k the branch's cell is tight (3.08 ±0.04 ms against 5.71 ±0.47 ms). At 1M the branch is now faster than master (40.9 ±5.2 ms against 49.2 ±3.8 ms, 0.84x). Master's 100k and 1M runs include one gen-2 GC per invocation, which BDN counts in the time. Arch is level with master at 100k and 13 % slower at 1M. Friflo is level with Arch at 10k and with master at 100k, and the slowest at 1M (1.52x).

**CreateDestroyBulk.** Frent.Native's chunk-level `CreateEntities` and `DestroyEntities(query)` take 3.5 to 12 ns per entity, 3.1 to 5.5x faster than Arch's bulk API, and allocate nothing on the GC heap. Its 1M cell (11.8 ms) is slower than in the previous run (8.7 ms), but Arch's 1M bulk cell moved by about the same factor (26.5 to 36.6 ms) with unchanged code, so this looks like the VM rather than Frent.Native. Friflo's bulk create still needs a per-entity delete. It gains little over its per-entity path at 10k (380 against 422 µs), and saves about a quarter at 100k and about a third at 1M (46.5 against 74.2 ms).

**AddRemove (per entity).** **Frent.Native is fastest at every N** (0.52 to 0.69x). Friflo comes next at 1M (0.78x), ties with the branch at 100k (0.83x against 0.82x) and is level with master at 10k. Arch is the slowest at 10k and 100k (1.30x and 1.20x) and level at 1M. The branch beats master at 10k (0.81x, tight errors). At 100k it reads 0.82x with a tight branch cell (5.99 ±0.19 ms), but master's cell is noisy (±1.36 ms, median 6.81 ms), so the lead is about 12 % against master's median. At 1M both cells have a StdDev of 14 to 16 ms on about 95 ms, so 0.96x is a tie. The branch shows 0 B allocated because its storage is unmanaged and `MemoryDiagnoser` only sees the GC heap, not because nothing is allocated.

**QueryWide.** The libraries with a real by-query API are in another league. Frent.Native relabels chunks in place, at 0.1 to 0.4 ns per entity: 146 µs for a million entities, more than 1,000x faster than master. Arch moves whole chunks at 11 to 33 ns per entity, 7 to 17x faster than master. Friflo's `ApplyBatch` is 0.59 to 0.78x of master. Managed Frent has no by-query API, so it pays per-entity deferred commands: 176 to 237 ns per entity on master. The branch is now level with master at 10k (0.97x; master's cell is noisy), 1.25x at 100k, and 0.82x at 1M. At 100k, master's cell is tight (17.6 ±0.38 ms) and the branch's is not (22.0 ±3.53 ms), so the branch is slower there by a bit more than its StdDev. At 1M, master's cell has a StdDev of 43 ms and includes one gen-2 GC per invocation. The branch's 1M cell no longer has one. The branch still allocates the same managed memory here as in the previous run (1.41, 13.00 and 121.56 MB, 34 to 41 % below master), so its deferred command path still allocates. What changed is the time per entity (see the change section).

**Bytes per entity.** Frent.Native has the smallest footprint: 38.7 B per entity resident at 1M (24 B of data plus the 12 B its README states, plus chunk slack), with no GC heap at all. **The branch now has no GC-heap cost per entity either** (0.0 B at every N, from 48 to 75 B on master), and its total resident memory at 1M is **43.8 B per entity against master's 61.5 B**, 5 B above Frent.Native. At 100k it is 58.7 B against 109.5 B, the same as Frent.Native (58.3 B). Arch and Friflo are at about 70 B per entity at 1M. At 10k, RssAnon is dominated by fixed costs (GC region commits, allocator arenas, 4 KiB pages), so the 150 to 330 B per entity figures there say little about per-entity cost.

### Where the branch improved over master

- CreateDestroy at every N: 0.47x, 0.54x and 0.84x, and no GC-heap allocation (master: 1.5 to 96 MB per invocation).
- AddRemove at 10k (0.81x) and probably at 100k (0.82x, but master's cell is noisy). No GC-heap allocation (native storage).
- QueryWide at 1M: 0.82x, and no gen-2 GC per invocation. Its managed allocation is 34 to 41 % below master's at every N.
- MultithreadIterate at 1M: 0.82x with `world.Update<T>`, and 0.78x with the `NativeQueryView` path. Both are small leads against a noisy master cell.
- Memory: 0 B of GC heap per entity at every N, and 43.8 against 61.5 B resident per entity at 1M.

### Where it did not

- QueryWide at 100k: 1.25x, a bit outside the branch's StdDev. At 10k it is a tie.
- The `NativeQueryView` path in MultithreadIterate at 10k and 100k: 1.12x and 1.43x.
- Iterate at every N, MultithreadIterate (`world.Update<T>`) at 10k and 100k, AddRemove at 1M: level with master, within the noise.

### Items from the previous run that looked like core issues

| Item | Previous run (179bade on 4e49321) | This run (1dd9a8d on c9cc152) | Still holds? |
|---|---|---|---|
| Branch slower than master on QueryWide | 1.51x, 1.29x, 1.24x | 0.97x, 1.25x, 0.82x; the branch's own time fell by about a quarter at every N (242, 290, 248 to 186, 220, 188 ns/e) | **Mostly no.** No longer slower at 10k or 1M. At 100k it is still 1.25x, and that cell is worth a rerun with `--filter *QueryWide* --launches 3` |
| Branch CreateDestroy at 1M slower than master | 53.8 ms, 1.11x | 40.9 ms, 0.84x; master steady at 49 ms | **No.** The branch is now faster at 1M and allocates nothing on the GC heap |
| Branch resident memory per entity above master at 1M | 72.6 against 61.4 B (GC heap 16.8 B) | 43.8 against 61.5 B (GC heap 0.0 B) | **No.** The branch is now below master and 5 B above Frent.Native |
| Frent.Native `ScheduleParallelForEach` at 1M the slowest | 769 µs, 1.23x, 1.6x over its own single thread | 741 µs, 1.11x, 1.9x over its own single thread; the four leaders are at 509 to 547 µs | **Yes.** It is still the slowest at 1M and 35 to 45 % behind the leaders |

## Change since the previous run (179bade on base 4e49321)

Both runs used the same machine, job settings, master commit and library versions. Only the branch (rebased onto `c9cc152`, which changed the managed Frent core and `Frent.Native`) differs. **Run-to-run noise on this VM is 10 to 25 % in some cells**, so only large moves count. Master, Arch and Friflo did not change between the runs, and they still moved: master by up to 32 % (Iterate 10k), 28 % (CreateDestroy 10k) and 26 % (QueryWide 100k); Arch by 31 % (AddRemove 10k) and 38 % (CreateDestroyBulk 1M); Friflo by 62 % (QueryWide 10k). The master column below is there as that noise reference.

ns per entity, old → new, and ratio to master, old → new. For Frent.Native's QueryWide row, ns/e has two decimals.

| Scenario | N | master ns/e | branch ns/e | branch ratio | Frent.Native ns/e | Frent.Native ratio |
|---|---:|---:|---:|---:|---:|---:|
| Iterate | 10k | 0.9 → 1.2 | 1.1 → 1.0 | 1.23 → 0.85 | 1.0 → 1.0 | 1.08 → 0.88 |
| Iterate | 100k | 1.3 → 1.0 | 1.0 → 1.0 | 0.81 → 0.99 | 1.4 → 1.2 | 1.12 → 1.17 |
| Iterate | 1M | 1.3 → 1.2 | 1.2 → 1.2 | 0.94 → 0.98 | 1.2 → 1.4 | 0.95 → 1.16 |
| MultithreadIterate | 10k | 1.5 → 1.4 | 1.3 → 1.4 | 0.89 → 1.00 | 1.2 → 1.0 | 0.85 → 0.75 |
| MultithreadIterate | 100k | 0.8 → 0.7 | 0.6 → 0.6 | 0.80 → 0.95 | 0.7 → 0.6 | 0.89 → 0.92 |
| MultithreadIterate | 1M | 0.6 → 0.7 | 0.6 → 0.5 | 0.91 → 0.82 | 0.8 → 0.7 | 1.23 → 1.11 |
| CreateDestroy | 10k | 49.0 → 62.9 | 36.7 → 26.9 | 0.76 → 0.47 | 26.0 → 19.8 | 0.54 → 0.34 |
| CreateDestroy | 100k | 72.5 → 57.1 | 40.1 → 30.8 | 0.57 → 0.54 | 26.6 → 21.3 | 0.38 → 0.38 |
| CreateDestroy | 1M | 48.8 → 49.2 | 53.8 → 40.9 | 1.11 → 0.84 | 37.3 → 30.1 | 0.77 → 0.61 |
| CreateDestroyBulk | 10k | n/a | n/a | n/a | 5.3 → 4.6 | n/a |
| CreateDestroyBulk | 100k | n/a | n/a | n/a | 4.8 → 3.5 | n/a |
| CreateDestroyBulk | 1M | n/a | n/a | n/a | 8.7 → 11.8 | n/a |
| AddRemove | 10k | 61.6 → 60.4 | 47.8 → 48.8 | 0.78 → 0.81 | 33.9 → 41.2 | 0.55 → 0.68 |
| AddRemove | 100k | 67.8 → 75.2 | 63.7 → 59.9 | 0.95 → 0.82 | 37.6 → 38.0 | 0.56 → 0.52 |
| AddRemove | 1M | 83.4 → 99.5 | 90.5 → 93.8 | 1.09 → 0.96 | 61.0 → 67.3 | 0.73 → 0.69 |
| QueryWide | 10k | 160.9 → 198.8 | 241.6 → 185.6 | 1.51 → 0.97 | 0.36 → 0.40 | <0.01 → <0.01 |
| QueryWide | 100k | 239.7 → 176.2 | 289.6 → 219.6 | 1.29 → 1.25 | 0.09 → 0.12 | <0.01 → <0.01 |
| QueryWide | 1M | 202.4 → 237.0 | 248.3 → 187.8 | 1.24 → 0.82 | 0.10 → 0.15 | <0.01 → <0.01 |

Bytes per entity at 1M, old → new: branch GC heap 16.8 → 0.0, branch RssAnon 72.6 → 43.8; Frent.Native RssAnon 38.6 → 38.7; master RssAnon 61.4 → 61.5.

What counts as a change:

- **Branch memory.** The GC heap per entity went to zero, and resident memory at 1M fell from 72.6 to 43.8 B (from 104.2 to 58.7 B at 100k). The memory mode is a median of 7 processes, and master's figures did not move, so this is a real change. It fits the native entity table that `c9cc152` added.
- **Branch CreateDestroy.** It no longer allocates on the GC heap (previously 0.5 to 34 MB per invocation). At 1M its time fell from 53.8 to 40.9 ms while master (48.8 → 49.2 ms) and Arch (57.1 → 55.5 ms) held steady, so the 1M change is real. At 10k and 100k Arch also ran 18 to 23 % faster with unchanged code (and master 21 % faster at 100k), so the branch's gain there is partly the VM. The 100k ratio barely moved (0.57 → 0.54).
- **Branch QueryWide.** Its time per entity fell by 23 to 24 % at every N, its StdDev shrank (63 ms to 6 ms at 1M), and its 1M run no longer triggers a gen-2 GC. Master's own cells moved by up to 26 % in both directions, so the ratios (1.51 → 0.97, 1.29 → 1.25, 1.24 → 0.82) mix the branch's change with master's noise. The direction is consistent, but at 100k the branch still reads slower than master.
- **Branch Iterate, MultithreadIterate and AddRemove** moved less than the noise.
- **Frent.Native** moved within the noise in most cells. Three cells moved more. CreateDestroy is 19 to 24 % faster at every N, but Arch moved the same way at 10k and 100k (18 and 23 % faster), and master at 100k. CreateDestroyBulk at 1M is 35 % slower, but Arch's bulk 1M cell moved by the same amount. QueryWide is about 40 % slower at 100k and 1M (8.75 → 12.2 µs and 105 → 146 µs, outside both StdDevs). Those are single invocations of 10 to 150 µs, which are sensitive to timer and cache effects, but `c9cc152` did change Frent.Native's query code, so this is worth a filtered rerun. Its single-threaded Iterate at 1M (0.95x → 1.16x) is on the noise line.

### Caveats

- **Noise.** This is a shared cloud VM with 4 vCPUs. With 2 launches × 10 to 15 iterations, several cells have a StdDev of 10 to 30 % of the mean, for example master Iterate at 10k, master CreateDestroy at 10k (31 %), master QueryWide at 10k and 1M, AddRemove at 1M for master and the branch, Arch Iterate at 1M, and the branch's `NativeQueryView` Iterate at 1M. Between this run and the previous one, cells of unchanged libraries moved by 10 to 25 %, and a few by more (see the change section). Differences inside the StdDev are not results. Rerun a scenario with `--filter` and `--launches 3` (or more) before acting on a close call.
- **Short-run statistics.** The structural scenarios time a single invocation per iteration, and include any GC that the invocation triggers. That is intended: master's 100k and 1M CreateDestroy and its 1M QueryWide include a gen-2 GC per invocation, and so does Friflo's CreateDestroyBulk at 100k and 1M.
- **JIT warm-up.** A first full run without the GlobalSetup pre-warm measured several libraries 5 to 10x slower per entity at 10k than at 1M. With one short invocation per iteration and a fresh world each time, tiered compilation never promoted the hot code. That run was discarded. All numbers here are from runs with the pre-warm, which reflects steady-state optimized code.
- **Allocated.** `MemoryDiagnoser` counts the managed heap only. A 0 for Frent.Native or the branch means nothing was allocated *on the GC heap*. Use the bytes-per-entity table for real footprint.
- **Thread counts** are each library's default: Arch with 1 worker per core plus the calling thread, Friflo with a 4-thread runner, Frent.Native capped at the core count including the caller, and managed Frent on the .NET ThreadPool. Frent.Native's MultithreadIterate at 10k is single-threaded by its own default.
- **API choice matters.** Each library uses one idiomatic fast path (listed above). Arch's and Friflo's SIMD and chunk APIs, and Frent's `EnumerateChunks`, were not measured.
- **n/a cells.** Managed Frent (master and branch) has no bulk create or destroy API, so it has no CreateDestroyBulk row. It also has no by-query add/remove, so its QueryWide is the deferred per-entity path. That is a fair comparison of what the library offers, not of the same algorithm.
- **Components.** Managed Frent's MultithreadIterate world holds Position + `MtVelocity : IUpdate<Position>` instead of Position + Velocity, because `world.Update<T>` is Frent's only parallel API. The layout is the same. Friflo uses mirror structs with its marker interfaces.

## Wave 6: Frent.Native hot paths (2026-12-14)

Frent.Native only, on the same 4-vCPU VM, branch `wave6-native-speed`. "Before" is the branch base `00eec0b`, "after" is
`288c2e2`. Each side ran twice, alternating (before, after, before, after), with `--filter` on the FrentNative cells of
Iterate, MultithreadIterate and QueryWide; the first "after" run also measured master, Arch and Friflo in the same
process set. Means in µs, BDN default H2H job (2 launches × 10 iterations). Another agent's builds loaded the VM in
bursts, so single cells carry 5 to 15 % StdDev; read the pairs, not the last digit.

| Scenario | N | before (2 runs) | after (2 runs) | change | master | Arch | Friflo |
|---|---:|---:|---:|---:|---:|---:|---:|
| Iterate | 10k | 11.6 / 11.9 | 9.9 / 10.7 | -12 % | 12.5 | 10.7 | 11.2 |
| Iterate | 100k | 155 / 183 | 143 / 159 | -11 % | 141 | 193 | 149 |
| Iterate | 1M | 1601 / 1758 | 1593 / 1631 | -4 % | 1560 | 1924 | 1543 |
| MultithreadIterate | 10k | 12.1 / 13.5 | 9.8 / 9.2 | -26 % | 14.9 | 13.5 | 7.5 |
| MultithreadIterate | 100k | 81.6 / 79.2 | 44.8 / 42.5 | -46 % | 77.8 | 98.0 | 52.7 |
| MultithreadIterate | 1M | 805 / 859 | 460 / 439 | -46 % | 741 | 758 | 530 |
| QueryWide | 10k | 5.96 / 6.49 | 4.63 / 4.52 | -26 % | 2047 | 137 | 1145 |
| QueryWide | 100k | 14.0 / 14.3 | 12.2 / 12.0 | -14 % | 20659 | 1735 | 12980 |
| QueryWide | 1M | 109 / 135 | 93 / 73 | -32 % | 223918 | 30081 | 144046 |

What changed and why:

- **MultithreadIterate.** Three changes in `Internal/ParallelRunner.cs` and `QueryParallel.cs`. (1) Static partitions with
  stealing: each thread starts on its own contiguous share of the chunks, and the same share on every call, so at 100k
  (2.4 MB of Position + Velocity) each core's part stays in its own 2 MB L2 between iterations. The single shared batch
  counter scattered chunks across cores on every call. This is most of the gain at 100k and 1M. (2) Whole chunks as
  units for `ScheduleParallelForEach` when there are enough of them (no prefix sums or chunk search per batch). (3) A
  dedicated worker pool whose threads poll for 50 µs after a run (woken by a cascade otherwise), a caller that spins for
  its helpers' last batches instead of blocking, and helpers that are still awake joining small work (from 2 K entities
  per thread instead of 16 K). That makes 10k parallel when calls come back to back, as in this benchmark. A wake-up on
  this VM costs the waker about 10 µs and the wakee more than 20 µs, so cold small calls still run inline. Frent.Native
  is now ahead of Friflo at 100k and 1M; Friflo stays faster at 10k (7.5 vs 9.2 to 9.8 µs).
- **Iterate.** The generated `ForEach` row loop now walks typed pointers, unrolled 4x, behind one call site per chunk
  (enable-mask runs included). In a same-process A/B against a plain managed-array loop the ratio went from 1.07 to 1.09
  to 0.89 to 1.03. Against master in the same run the 100k/1M ratio is now 1.02x and 1.02x (was 1.17x and higher in the
  previous run). The 1M cell is bound by memory bandwidth and moves little.
- **QueryWide.** The 64-byte chunk header and the change versions after it used two cache lines per chunk; the header
  is now 40 bytes and the first six version slots share its line. Relabelling every chunk of an archetype touches one
  line per chunk instead of two. The 1M cell gained most; 100k is dominated by first-time archetype and edge creation
  in the fresh world that each invocation builds. The earlier "about 40 % slower" reading (8.75 → 12.2 µs at 100k)
  did not reproduce as a code regression in a same-VM A/B of `179bade` against `00eec0b`; the base numbers above are
  this VM's current level.

Package restore for this project needed the network (Arch and Friflo were not in the local NuGet cache) and succeeded.

## Wave 6 (2026-12-14): bulk query operations and a cheaper deferred path

Branch `wave6-frent-bulk`, on top of `00eec0b`. This section adds to the tables above and does not replace them. Two changes to managed Frent:

- **New by-query API.** `query.Tag<T>()`, `query.Untag<T>()`, `query.AddComponent<T>(in T)`, `query.RemoveComponent<T>()` and `query.DeleteAll()` move whole archetypes. Each one uses a cached move plan, one block copy per native column, `Array.Copy` per managed column and one pass over the entity table. When the destination archetype is empty and has the same column layout (tag and untag), the two archetypes swap their storage instead of copying it. The new benchmark column `FrentBranch_Bulk` runs QueryWide as `query.Tag<Tag>()` then `query.Untag<Tag>()`. Its GlobalSetup checks the result first, like every other case.
- **Cheaper per-entity deferred path** (the existing `FrentBranch` column, unchanged benchmark code). Cold archetype-graph edges are now cached, so tag and untag commands no longer rebuild a tag array and an `ImmutableArray` per command. Tag playback goes through the world's edge cache. The command queues use pooled arrays.

**Method.** Same job settings as above, QueryWide only (`--filter '*QueryWideBenchmarks.FrentMaster' '*QueryWideBenchmarks.FrentBranch*'`). Six runs, alternating between "before" (`00eec0b`, built from a clean copy of that commit) and "after" (this branch): after, before, after, before, after, before. Another agent was building and benchmarking on the same 4-vCPU VM at the same time, and the load average was 2 to 4. Each cell below is the **median of the three run means**. "Spread" is (max − min) / median over those three means. Master ran in all six runs; it is the noise reference. Its medians in the "before" and "after" runs were within 4 % of each other at every N. The first "after" run included Frent.Native, Arch and Friflo too; those numbers are only there for scale. Raw reports: [results/wave6/](results/wave6/).

| N | Frent master (6 runs) | Branch per-entity, before | Branch per-entity, after | Branch bulk `query.Tag/Untag` | Arch (1 run) | Frent.Native (1 run) |
|---:|---:|---:|---:|---:|---:|---:|
| 10,000 | 2.00 ms · 199.6 ns/e | 2.80 ms · 280 ns/e (spread 21 %) | 1.15 ms · 115 ns/e (11 %) | 34.9 μs · 3.5 ns/e (41 %) | 126 μs · 12.6 ns/e | 5.7 μs · 0.6 ns/e |
| 100,000 | 24.4 ms · 244 ns/e | 25.9 ms · 259 ns/e (13 %) | 11.2 ms · 112 ns/e (5 %) | 243 μs · 2.4 ns/e (36 %) | 1.84 ms · 18.4 ns/e | 15.3 μs · 0.2 ns/e |
| 1,000,000 | 248 ms · 248 ns/e | 259 ms · 259 ns/e (12 %) | 126 ms · 126 ns/e (12 %) | 4.39 ms · 4.4 ns/e (20 %) | 32.5 ms · 32.5 ns/e | 124 μs · 0.1 ns/e |

Ratios from those medians:

| N | Per-entity after / before | Per-entity after / master | Bulk / master | Bulk / Arch |
|---:|---:|---:|---:|---:|
| 10,000 | 0.41× | 0.58× | 0.017× (57× faster) | 0.28× |
| 100,000 | 0.43× | 0.46× | 0.010× (100× faster) | 0.13× |
| 1,000,000 | 0.49× | 0.51× | 0.018× (56× faster) | 0.14× |

Managed allocation per invocation (the same in all three runs of each build):

| N | Frent master | Branch per-entity, before | Branch per-entity, after | Branch bulk |
|---:|---:|---:|---:|---:|
| 10,000 | 2.39 MB | 1.41 MB | 0 | 0 |
| 100,000 | 20.86 MB | 13.0 MB | 0 | 0 |
| 1,000,000 | 184.5 MB | 121.6 MB | 0 | 0 |

What the numbers say:

- **The per-entity deferred path is about twice as fast** (0.41 to 0.49× of before) at every N, and it no longer allocates on the GC heap once its pooled queues have warmed up. The first world in a process still rents its queue arrays (about 17 MB at 1M). The gain is far larger than the spread of either build and than master's drift. It is now 0.46 to 0.58× of master. In "before", the allocation came mostly from rebuilding uncached archetype edges for every command: about 54 MB of tag arrays and 32 MB of `ImmutableArray` builders at 1M, plus about 34 MB from doubling the command arrays.
- **The bulk API is 56 to 100× faster than master's per-entity path**, and 3.6 to 7.6× faster than Arch's by-query add/remove. At 2.4 to 4.4 ns per entity, almost all of its cost is the one write per entity to the entity table; the column storage is swapped, not copied. Frent.Native, which relabels chunks in place and writes nothing per entity, is still 6 to 35× faster. The bulk cells are tens to hundreds of microseconds per single invocation, so their spread is large (20 to 41 %). The ratios against the per-entity path are far outside it.
- **Per-entity add and remove did not regress.** Frent.Perf runs four times each, alternating between the two builds (1M entities, add/remove on 100k), median of the per-run medians, before → after, in ns: Add 30.0 → 34.0, Remove 41.1 → 44.6, Add+Remove pair 65.7 → 60.8, Destroy 19.6 → 23.1. The best runs were level: min Add 27.1 → 25.5, Remove 29.2 → 29.3, pair 48.6 → 44.9, Destroy 17.9 → 17.1. Per-run medians in this set moved by 30 to 70 % between runs of the *same* build (Destroy: 18.3 to 26.6 before, 17.9 to 27.2 after), so the median differences are noise. The Destroy code path did not change.

Caveats specific to this section:

- **Not the same run as the tables above.** These are filtered runs on a busier VM. Compare within this section only. The per-entity "before" medians here (280, 259, 259 ns/e) are higher than the branch's 186, 220 and 188 ns/e in the main table, and master is 0 to 39 % higher than there too.
- **Bulk semantics differ in the details from a per-entity loop.** Callbacks and events still run once per entity, in query order, but all of them run after the archetype moves (`Tag`, `Untag`, `AddComponent`) or before them (`RemoveComponent`, `DeleteAll`), not interleaved with them. Structural changes a handler makes are deferred until the operation returns. Queries with sparse-component rules, and adding or removing a sparse component, fall back to the per-entity path. Inside a running query or `World.Update` the operations queue per-entity commands for the entities matched at that moment. See the XML docs in `Frent/Systems/Query.bulk.cs`.

## Combined branch after wave 6 and systems-cleanup (2026-12-14, commit 6c714d7)

One full BDN run of Iterate, MultithreadIterate, QueryWide, CreateDestroy, CreateDestroyBulk and AddRemove on an idle
machine (nothing else running). Means; the report files in `results/` hold errors and ratios. Iterate at 1M has a ratio
SD of 0.2–0.6 for every library, so read those rows as ties.

| Scenario | N | master | branch | branch bulk | Frent.Native | Arch | Friflo |
|---|---:|---:|---:|---:|---:|---:|---:|
| Iterate (µs) | 100k | 156 | 137 | | 157 | 206 | 137 |
| Multithread iterate (µs) | 10k | 14.5 | 14.6 | | 10.6 | 14.6 | 7.2 |
| Multithread iterate (µs) | 100k | 85.6 | 93.0 | | 47.8 | 99.9 | 55.5 |
| Multithread iterate (µs) | 1M | 933 | 781 | | 499 | 872 | 608 |
| QueryWide tag+untag (ms) | 1M | 245.5 | 122.4 | 4.73 | 0.12 | 33.3 | 150.9 |
| CreateDestroy (ms) | 1M | 67.0 | 59.5 | | 48.1 | 86.0 | 108.8 |
| Bulk create/destroy (ms) | 1M | | | | 15.9 | 37.7 | 64.0 |
| AddRemove (ms) | 1M | 108.7 | 95.2 | | 77.9 | 118.5 | 88.2 |

Frent.Native is now the fastest multithreaded iterator at 100k and 1M (Friflo still wins at 10k, where Frent.Native's
helpers usually sleep), and the three slow spots from the earlier run are closed.

## Vector loops for ForEach jobs (2026-12-26, branch `perf/native-loops`)

`Frent.Native.Generator` now writes a loop that handles several rows at a time for the `IForEach` jobs that allow it
(`NativeMove` here), and this project references the generator. "Before" is `44211a6`, "after" is the branch. Same machine,
nothing else running, one after the other: means in µs, raw reports in [results/vector-loops/](results/vector-loops/).

| Scenario | N | Frent.Native before | after | faster | master | branch | Arch | Friflo |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Iterate | 10k | 7.63 | 2.37 | **3.2×** | 8.68 | 8.09 | 8.69 | 7.86 |
| Iterate | 100k | 98.2 | 54.1 | **1.8×** | 99.6 | 92.6 | 122 | 94.0 |
| Iterate | 1M | 1012 | 847 | **1.2×** | 1075 | 974 | 1331 | 1015 |
| MultithreadIterate | 10k | 6.11 | 3.10 | **2.0×** | 10.1 | 10.4 | 8.93 | 4.05 |
| MultithreadIterate | 100k | 22.6 | 9.56 | **2.4×** | 42.7 | 43.7 | 56.4 | 24.5 |
| MultithreadIterate | 1M | 276 | 200 | **1.4×** | 432 | 353 | 439 | 277 |

Frent.Native is now the fastest in all six rows. It allocates nothing in any of them.

- **Memory sets the limit at 1M.** The columns are 24 MB. The loop itself is done long before the next cache line arrives.
- **The comparison is fair to what a user writes, not to what the libraries could do.** The other libraries run the same
  one-row-at-a-time `p += v`. All of them hand out spans of components, and vector code written by hand over those spans
  would be faster than their rows here. Frent.Native gets its loop from the unchanged job.

The other scenarios don't run this code. They ran twice on each side (after, before, before, after), and the two sides are
within each other's spread:

| Scenario | N | before (2 runs) | after (2 runs) |
|---|---:|---:|---:|
| CreateDestroy (µs) | 10k | 201 / 197 | 258 / 196 |
| CreateDestroy (µs) | 100k | 2223 / 2173 | 2194 / 2200 |
| CreateDestroy (ms) | 1M | 30.6 / 25.2 | 28.0 / 30.0 |
| CreateDestroyBulk (µs) | 10k | 39.8 / 40.1 | 42.2 / 44.1 |
| CreateDestroyBulk (µs) | 100k | 364 / 354 | 372 / 343 |
| CreateDestroyBulk (ms) | 1M | 7.42 / 4.93 | 6.11 / 5.27 |
| AddRemove (µs) | 10k | 351 / 354 | 347 / 347 |
| AddRemove (µs) | 100k | 3509 / 3499 | 3490 / 3500 |
| AddRemove (ms) | 1M | 54.6 / 46.9 | 53.7 / 53.7 |
| QueryWide (µs) | 10k | 3.00 / 3.09 | 3.49 / 2.96 |
| QueryWide (µs) | 100k | 8.18 / 7.25 | 8.14 / 7.33 |
| QueryWide (µs) | 1M | 43.8 / 48.6 | 63.6 / 43.4 |
