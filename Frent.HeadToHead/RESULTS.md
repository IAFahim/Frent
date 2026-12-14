# Frent.HeadToHead results

Five ECS libraries, the same scenarios, the same components, one process per benchmark case. How to run it, and how both Frents share one process, is in [README.md](README.md). The raw BenchmarkDotNet reports are in [results/](results/).

## Setup

| | |
|---|---|
| Machine | shared cloud VM, Intel Xeon @ 2.30 GHz (AVX-512), 4 vCPUs, 15 GB RAM, nothing else running |
| OS | Ubuntu 24.04.5 LTS, kernel 6.18.44 |
| Runtime | .NET SDK 10.0.116, runtime 10.0.16, X64 RyuJIT; workstation concurrent GC; TieredCompilation / TieredPGO at defaults |
| Harness | BenchmarkDotNet 0.14.0, `MemoryDiagnoser` |
| Frent branch | `feature/unity-bench` at `179bade468ff5990934fad31c5c34e73c75810e3` ("Unity packages: restore the BurstMovement sample, ...") |
| Frent master | `f7ded64698c2072cb643ec934ec9ade8a413e3e9` (detached worktree, compiled as `Frent.Master.dll`) |
| Frent.Native | this repository's `Frent.Native/` at the branch commit above |
| Arch | `Arch` 3.2.0 (with its own dependencies `Arch.LowLevel` 1.1.5, `ZeroAllocJobScheduler` 2.0.1, `Collections.Pooled` 2.0.0-preview.27, `CommunityToolkit.HighPerformance` 8.2.2, `Microsoft.Extensions.ObjectPool` 7.0.0) |
| Friflo | `Friflo.Engine.ECS` 3.6.0 (with `Friflo.Json.Fliox` 1.0.4, `Friflo.Json.Burst` 1.0.4, `Friflo.Json.Fliox.Annotation` 1.0.4) |
| Date | 2026-12-14 |

BenchmarkDotNet job: 2 launches (separate processes) × (3 warmup + 10 measured iterations of about 250 ms) for `Iterate` and `MultithreadIterate`. The structural scenarios use 2 launches × (3 warmup + 15 measured iterations), each one invocation on a fresh world built in `[IterationSetup]`. Every GlobalSetup checks the scenario's result before timing (see README). It then runs the scenario repeatedly for at least 0.5 s (iteration scenarios) or 1.5 s and 5 rounds (structural scenarios) and sleeps, so that tiered compilation has installed optimized code before BDN starts measuring.

Full run: 90 cases, 0 failed, **14 min 13 s** of BenchmarkDotNet wall time. The memory mode took 18 s with 7 child processes per cell, and `--verify` takes about 5 s.

**How to read the tables.** Each cell is `mean ±StdDev · ns per entity · ratio to Frent master`. The ratio (in bold) is BDN's per-case mean ratio, and below 1.00× means faster than master. "ns/e" divides the mean by N. For the structural scenarios it covers the whole pair of operations per entity (create + destroy, add + remove, tag + untag). All numbers come from one full run on a noisy shared VM. Treat differences below about 15 %, or inside the StdDev, as ties.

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
| 10,000 | 8.85 μs ±0.21 · 0.9 ns/e | 10.9 μs ±2.34 · 1.1 ns/e · **1.23×** | 9.37 μs ±0.28 · 0.9 ns/e · **1.06×** | 9.55 μs ±0.38 · 1.0 ns/e · **1.08×** | 12.9 μs ±3.37 · 1.3 ns/e · **1.45×** | 8.39 μs ±0.15 · 0.8 ns/e · **0.95×** |
| 100,000 | 133 μs ±22.8 · 1.3 ns/e | 105 μs ±3.63 · 1.0 ns/e · **0.81×** | 127 μs ±6.59 · 1.3 ns/e · **0.98×** | 145 μs ±23.1 · 1.4 ns/e · **1.12×** | 193 μs ±41.0 · 1.9 ns/e · **1.49×** | 109 μs ±19.4 · 1.1 ns/e · **0.84×** |
| 1,000,000 | 1.31 ms ±0.07 · 1.3 ns/e | 1.23 ms ±0.05 · 1.2 ns/e · **0.94×** | 1.25 ms ±0.11 · 1.3 ns/e · **0.96×** | 1.24 ms ±0.14 · 1.2 ns/e · **0.95×** | 1.71 ms ±0.12 · 1.7 ns/e · **1.31×** | 1.40 ms ±0.26 · 1.4 ns/e · **1.07×** |

## MultithreadIterate (the same pass on all 4 cores)

| N | Frent master | Frent branch | branch NativeQueryView | Frent.Native | Arch | Friflo |
|---:|---:|---:|---:|---:|---:|---:|
| 10,000 | 14.6 μs ±0.85 · 1.5 ns/e | 12.9 μs ±0.92 · 1.3 ns/e · **0.89×** | 16.4 μs ±0.76 · 1.6 ns/e · **1.13×** | 12.4 μs ±2.85 · 1.2 ns/e · **0.85×** | 12.7 μs ±0.85 · 1.3 ns/e · **0.87×** | 6.64 μs ±0.58 · 0.7 ns/e · **0.46×** |
| 100,000 | 82.3 μs ±14.1 · 0.8 ns/e | 63.3 μs ±7.46 · 0.6 ns/e · **0.80×** | 90.3 μs ±9.51 · 0.9 ns/e · **1.13×** | 71.0 μs ±9.15 · 0.7 ns/e · **0.89×** | 70.3 μs ±11.3 · 0.7 ns/e · **0.88×** | 44.0 μs ±5.65 · 0.4 ns/e · **0.55×** |
| 1,000,000 | 630 μs ±61.8 · 0.6 ns/e | 570 μs ±50.1 · 0.6 ns/e · **0.91×** | 497 μs ±49.6 · 0.5 ns/e · **0.80×** | 769 μs ±76.3 · 0.8 ns/e · **1.23×** | 688 μs ±126 · 0.7 ns/e · **1.10×** | 526 μs ±55.5 · 0.5 ns/e · **0.84×** |

## CreateDestroy (per entity: create N, then destroy N)

| N | Frent master | Frent branch | Frent.Native | Arch | Friflo |
|---:|---:|---:|---:|---:|---:|
| 10,000 | 490 μs ±55.3 · 49.0 ns/e | 367 μs ±77.9 · 36.7 ns/e · **0.76×** | 260 μs ±55.7 · 26.0 ns/e · **0.54×** | 505 μs ±97.5 · 50.5 ns/e · **1.04×** | 414 μs ±55.4 · 41.4 ns/e · **0.86×** |
| 100,000 | 7.25 ms ±1.38 · 72.5 ns/e | 4.01 ms ±0.18 · 40.1 ns/e · **0.57×** | 2.66 ms ±0.71 · 26.6 ns/e · **0.38×** | 6.85 ms ±0.80 · 68.5 ns/e · **0.97×** | 4.58 ms ±0.40 · 45.8 ns/e · **0.65×** |
| 1,000,000 | 48.8 ms ±2.86 · 48.8 ns/e | 53.8 ms ±3.48 · 53.8 ns/e · **1.11×** | 37.3 ms ±4.40 · 37.3 ns/e · **0.77×** | 57.1 ms ±1.87 · 57.1 ns/e · **1.17×** | 90.2 ms ±17.8 · 90.2 ns/e · **1.85×** |

Allocated (managed, per invocation): 

| N | Frent master | Frent branch | Frent.Native | Arch | Friflo |
|---:|---:|---:|---:|---:|---:|
| 10,000 | 1.50 MB | 518 KB | 0 | 777 KB | 1.82 MB |
| 100,000 | 12.05 MB | 4.19 MB | 0 | 7.41 MB | 14.66 MB |
| 1,000,000 | 96.46 MB | 33.55 MB | 0 | 76.93 MB | 117.42 MB |

## CreateDestroyBulk (bulk create N, then bulk destroy)

Managed Frent (master and branch) is **n/a**: it has no bulk API. For comparison, master's per-entity CreateDestroy is 49, 73 and 49 ns/entity at 10k, 100k and 1M.

| N | Frent.Native | Arch | Friflo |
|---:|---:|---:|---:|
| 10,000 | 52.6 μs ±8.96 · 5.3 ns/e | 173 μs ±22.7 · 17.3 ns/e | 366 μs ±17.2 · 36.6 ns/e |
| 100,000 | 480 μs ±37.0 · 4.8 ns/e | 2.12 ms ±0.18 · 21.2 ns/e | 4.54 ms ±0.08 · 45.4 ns/e |
| 1,000,000 | 8.74 ms ±1.86 · 8.7 ns/e | 26.5 ms ±0.80 · 26.5 ns/e | 48.1 ms ±4.04 · 48.1 ns/e |

Allocated (managed, per invocation): 

| N | Frent.Native | Arch | Friflo |
|---:|---:|---:|---:|
| 10,000 | 0 | 776 KB | 1.06 MB |
| 100,000 | 0 | 7.34 MB | 8.96 MB |
| 1,000,000 | 0 | 69.28 MB | 76.43 MB |

## AddRemove (per entity: add Health to N, then remove it)

| N | Frent master | Frent branch | Frent.Native | Arch | Friflo |
|---:|---:|---:|---:|---:|---:|
| 10,000 | 616 μs ±28.4 · 61.6 ns/e | 478 μs ±24.9 · 47.8 ns/e · **0.78×** | 339 μs ±20.1 · 33.9 ns/e · **0.55×** | 1.14 ms ±0.05 · 113.7 ns/e · **1.85×** | 593 μs ±85.0 · 59.3 ns/e · **0.96×** |
| 100,000 | 6.78 ms ±0.80 · 67.8 ns/e | 6.37 ms ±0.44 · 63.7 ns/e · **0.95×** | 3.76 ms ±0.14 · 37.6 ns/e · **0.56×** | 8.36 ms ±0.09 · 83.6 ns/e · **1.25×** | 5.31 ms ±0.40 · 53.1 ns/e · **0.79×** |
| 1,000,000 | 83.4 ms ±4.96 · 83.4 ns/e | 90.5 ms ±14.0 · 90.5 ns/e · **1.09×** | 61.0 ms ±3.43 · 61.0 ns/e · **0.73×** | 101 ms ±10.4 · 101.1 ns/e · **1.22×** | 68.7 ms ±4.76 · 68.7 ns/e · **0.83×** |

Allocated (managed, per invocation): 

| N | Frent master | Frent branch | Frent.Native | Arch | Friflo |
|---:|---:|---:|---:|---:|---:|
| 10,000 | 1.12 MB | 0 | 0 | 584 KB | 1.03 MB |
| 100,000 | 8.92 MB | 0 | 0 | 5.90 MB | 8.37 MB |
| 1,000,000 | 71.31 MB | 0 | 0 | 79.56 MB | 67.09 MB |

## QueryWide (tag every match of a query, then untag every match)

| N | Frent master | Frent branch | Frent.Native | Arch | Friflo |
|---:|---:|---:|---:|---:|---:|
| 10,000 | 1.61 ms ±0.13 · 160.9 ns/e | 2.42 ms ±0.45 · 241.6 ns/e · **1.51×** | 3.56 μs ±0.72 · 0.4 ns/e · **<0.01×** | 105 μs ±24.9 · 10.5 ns/e · **0.07×** | 921 μs ±57.8 · 92.1 ns/e · **0.57×** |
| 100,000 | 24.0 ms ±6.17 · 239.7 ns/e | 29.0 ms ±5.24 · 289.6 ns/e · **1.29×** | 8.75 μs ±1.09 · 0.1 ns/e · **<0.01×** | 1.37 ms ±0.16 · 13.7 ns/e · **0.06×** | 10.6 ms ±0.76 · 105.9 ns/e · **0.47×** |
| 1,000,000 | 202 ms ±18.3 · 202.4 ns/e | 248 ms ±63.2 · 248.3 ns/e · **1.24×** | 105 μs ±17.4 · 0.1 ns/e · **<0.01×** | 33.8 ms ±2.58 · 33.8 ns/e · **0.17×** | 146 ms ±19.7 · 146.1 ns/e · **0.73×** |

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
| 10,000 | 75.0 | 25.8 | 0.0 | 49.7 | 83.5 |
| 100,000 | 60.3 | 20.9 | 0.0 | 52.3 | 68.0 |
| 1,000,000 | 48.2 | 16.8 | 0.0 | 52.7 | 54.5 |

**RssAnon delta** (`/proc/self/status`: resident anonymous memory, so GC heap *plus* native memory; this is the column that compares managed and unmanaged storage):

| N | Frent master | Frent branch | Frent.Native | Arch | Friflo |
|---:|---:|---:|---:|---:|---:|
| 10,000 | 261.3 | 278.9 | 28.7 | 146.6 | 327.3 |
| 100,000 | 109.0 | 104.2 | 58.3 | 116.1 | 123.4 |
| 1,000,000 | 61.4 | 72.6 | 38.6 | 71.2 | 69.5 |

## Reading

**Iterate.** At these sizes a single-threaded `p += v` is memory-bound and almost a tie. Frent master, the branch, the branch's NativeQueryView, Frent.Native and Friflo all land at 0.8 to 1.4 ns per entity. The one clear outlier is **Arch**, which is 1.3 to 1.5x slower than master at every N with the per-entity `InlineQuery` functor. Arch also has a chunk API that this suite does not measure. The branch beats master at 100k (0.81x, with tight errors) and is level at 1M (0.94x, inside the noise). At 10k the branch is 1.23x, but its StdDev is 2.3 µs on 10.9 µs while master's is 0.2 µs, so that cell is inconclusive.

**MultithreadIterate.** On 4 vCPUs at 1M entities, every library gets 1.6 to 2.7x over its own single-threaded pass, which again points to memory bandwidth. Friflo is fastest at 10k and 100k (0.46x and 0.55x). At 1M the branch's `NativeQueryView` with `Parallel.For` (0.80x), Friflo (0.84x) and the branch's `world.Update<T>` (0.91x) lead. The branch's `world.Update` beats master's at every N (0.89x, 0.80x, 0.91x), which is small but consistent. **Frent.Native is the slowest at 1M** (769 µs, 1.23x, only 1.6x over its own single thread), so its `ScheduleParallelForEach` batching leaves something on the table there. At 10k it runs inline by design (default 16,384 entities per thread). Managed Frent's `world.Update<T>` at 10k (14.6 µs) is slower than its own single-threaded Inline (8.9 µs), because dispatch costs more than the work.

**CreateDestroy (per entity).** **Frent.Native is fastest at every N** (26 to 37 ns per entity pair, 0.38 to 0.77x). The branch is clearly faster than master at 10k and 100k (0.76x and 0.57x) and allocates a third of master's managed memory. At 1M it is slower than master, 53.8 ±3.5 ms against 48.8 ±2.9 ms (1.11x). That gap is small but outside the noise, and worth a look. Master's 1M runs include one gen-2 GC per invocation, which BDN counts in the time. Friflo is competitive up to 100k, but it is the slowest at 1M (1.85x, with a large StdDev of 17.8 ms). Arch tracks master.

**CreateDestroyBulk.** Frent.Native's chunk-level `CreateEntities` and `DestroyEntities(query)` take 5 to 9 ns per entity, about 3 to 4.5x faster than Arch's bulk API, and they allocate nothing on the GC heap. Friflo's bulk create still needs a per-entity delete. It gains little over its per-entity path at 10k and 100k, and it halves the 1M time (48 against 90 ms).

**AddRemove (per entity).** **Frent.Native is fastest at every N** (0.55 to 0.73x). Friflo comes second (0.79 to 0.96x). Arch is slowest (1.22 to 1.85x). The branch beats master at 10k (0.78x, tight errors). It ties at 100k (0.95x, inside the noise). At 1M it reads 1.09x, but with a 14 ms StdDev on 90 ms, so that cell is inconclusive. The branch shows 0 B allocated because its storage is unmanaged and `MemoryDiagnoser` only sees the GC heap, not because nothing is allocated.

**QueryWide.** The libraries with a real by-query API are in another league. Frent.Native relabels chunks in place, at 0.1 to 0.4 ns per entity: 105 µs for a million entities, about 2,000x faster than master. Arch moves whole chunks at 10 to 34 ns per entity, 6 to 17x faster than master. Friflo's `ApplyBatch` is 0.47 to 0.73x of master. Managed Frent has no by-query API, so it pays per-entity deferred commands: 160 to 240 ns per entity on master. **The branch is slower than master here at every N** (1.51x, 1.29x and 1.24x). At 10k the gap is well outside the error (2.42 ±0.45 ms against 1.61 ±0.13 ms). At 100k and 1M the errors are wide, but the direction is the same. The branch's deferred tag/untag playback path is worth profiling. This suite does not diagnose it.

**Bytes per entity.** Frent.Native has the smallest footprint: 38.6 B per entity resident at 1M (24 B of data plus the 12 B its README states, plus chunk slack), with no GC heap at all. The branch cuts the GC heap from 48 to 17 B per entity against master. But its total resident memory (RssAnon) at 1M is **higher** than master's, 72.6 against 61.4 B per entity, because about 39 B per entity moved into native memory. That is likely capacity slack from growth, and this suite does not break it down. At 100k the two are level (104 against 109 B). Arch and Friflo are at about 70 B per entity at 1M. At 10k, RssAnon is dominated by fixed costs (GC region commits, allocator arenas, 4 KiB pages), so the 150 to 330 B per entity figures there say little about per-entity cost.

### Where the branch improved over master

- CreateDestroy at 10k and 100k: 0.76x and 0.57x, with about 65 % less managed allocation at every N.
- AddRemove at 10k: 0.78x, and no GC-heap allocation (native storage).
- Iterate at 100k: 0.81x. MultithreadIterate: 0.80 to 0.91x at every N.
- GC heap per entity: 17 B against 48 B at 1M.
- A new parallel path, `NativeQueryView` with `Parallel.For`, is the fastest Frent multithreaded option at 1M (0.80x).

### Where it did not

- QueryWide (deferred tag/untag inside a query): 1.24 to 1.51x slower at every N.
- CreateDestroy at 1M: 1.11x slower.
- Total resident memory at 1M: 72.6 B against 61.4 B per entity.
- AddRemove at 1M and Iterate at 10k: inconclusive, because the StdDev is too large to call either way.

### Caveats

- **Noise.** This is a shared cloud VM with 4 vCPUs. With 2 launches × 10 to 15 iterations, several cells have a StdDev of 10 to 25 % of the mean, for example master Iterate at 100k, AddRemove at 1M for the branch and Arch, and Friflo CreateDestroy at 1M. Differences inside the StdDev are not results. Rerun a scenario with `--filter` and `--launches 3` (or more) before acting on a close call.
- **Short-run statistics.** The structural scenarios time a single invocation per iteration, and include any GC that the invocation triggers. That is intended: master's 1M CreateDestroy and QueryWide include gen-2 GCs, and the branch's 1M QueryWide does too.
- **JIT warm-up.** A first full run without the GlobalSetup pre-warm measured several libraries 5 to 10x slower per entity at 10k than at 1M. With one short invocation per iteration and a fresh world each time, tiered compilation never promoted the hot code. That run was discarded. All numbers here are from the run with the pre-warm, which reflects steady-state optimized code.
- **Allocated.** `MemoryDiagnoser` counts the managed heap only. A 0 for Frent.Native or the branch means nothing was allocated *on the GC heap*. Use the bytes-per-entity table for real footprint.
- **Thread counts** are each library's default: Arch with 1 worker per core plus the calling thread, Friflo with a 4-thread runner, Frent.Native capped at the core count including the caller, and managed Frent on the .NET ThreadPool. Frent.Native's MultithreadIterate at 10k is single-threaded by its own default.
- **API choice matters.** Each library uses one idiomatic fast path (listed above). Arch's and Friflo's SIMD and chunk APIs, and Frent's `EnumerateChunks`, were not measured.
- **n/a cells.** Managed Frent (master and branch) has no bulk create or destroy API, so it has no CreateDestroyBulk row. It also has no by-query add/remove, so its QueryWide is the deferred per-entity path. That is a fair comparison of what the library offers, not of the same algorithm.
- **Components.** Managed Frent's MultithreadIterate world holds Position + `MtVelocity : IUpdate<Position>` instead of Position + Velocity, because `world.Update<T>` is Frent's only parallel API. The layout is the same. Friflo uses mirror structs with its marker interfaces.
