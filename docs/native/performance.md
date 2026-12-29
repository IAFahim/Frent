# Performance

<!-- on-this-page -->
**On this page:**

- [Core operations](#core-operations)
- [ForEach loops](#foreach-loops)
- [Threads](#threads)
- [Async jobs](#async-jobs)
- [Enableable components and buffers](#enableable-components-and-buffers)
- [Shared and chunk components](#shared-and-chunk-components)
- [Systems](#systems)
- [Prefabs and singletons](#prefabs-and-singletons)
- [Generated jobs](#generated-jobs)
- [Transforms](#transforms)
- [Saving and loading](#saving-and-loading)
- [Hardware-level speedups](#hardware-level-speedups)
- [In Unity](#in-unity)
- [Unity 7 Burst vs .NET 10 (single source)](#unity-7-burst-vs-net-10-single-source)
<!-- /on-this-page -->

Every number on this page comes from the result files in the repository; the file is named under each table. Unless a
table says otherwise they were measured on a 4-core Intel Xeon virtual machine at 2.1 GHz with .NET 10.0.16, with a
Release build of Frent.Native (no checks). The machine is noisy, so treat differences under about 20% as noise, and
measure on your own hardware before you rely on a number.

To run them yourself: `dotnet run -c Release --project Frent.Native.Perf` (add `-- --mt`, `--parity`, `--prefab`,
`--transforms` or `--serialize` for the other sets), and `dotnet run -c Release --project Frent.Native.Benchmarks` for
the BenchmarkDotNet suites.

## Core operations

`Frent.Native.Perf/results-native.md`, 1,000,000 entities (add and remove: 100,000).

| Operation | Time |
|---|---:|
| Create an entity with 2 components | 19.86 ns |
| Create 2-component entities in bulk, with handles | 10.73 ns per entity |
| Create in bulk, handles discarded | 8.75 ns per entity |
| `ForEach` over 2 components | 1.90 ns per entity |
| A plain loop over two C# arrays, for comparison | 1.64 ns per entity |
| `ForEachWithEntity` | 1.97 ns per entity |
| `RunChunks` (pointer loop) | 2.08 ns per entity |
| `foreach` over `GetChunkIterator()` | 2.18 ns per entity |
| `ScheduleParallel` on 4 threads | 0.68 ns per entity |
| `GetComponent`, creation order | 5.18 ns |
| `GetComponent`, random order | 23.28 ns |
| `ComponentLookup<T>[e]`, random order | 21.00 ns |
| `HasComponent`, random order | 17.02 ns |
| `AddComponent` (moves the entity) | 34.07 ns |
| `RemoveComponent` (moves the entity) | 30.81 ns |
| Add a tag to one entity | 33.17 ns |
| Add a tag to a query, in bulk | 0.05 ns per entity |
| Add a data component to a query, in bulk | 12.33 ns per entity |
| Remove a data component from a query, in bulk | 6.06 ns per entity |
| `DestroyEntity` | 17.19 ns |
| `DestroyEntities(query)` | 4.02 ns per entity |
| Record one command from a parallel writer | 14.58 ns |
| Record and play back one add command | 56.95 ns |

Memory for 1,000,000 entities created one by one, measured as resident memory of a fresh process: 40.8 bytes per entity
for a 24-byte payload (two components), and 57.0 bytes per entity for 40 bytes (three components). Nothing is on the GC
heap. The hot paths allocate 0 bytes on the GC heap.

## ForEach loops

The .NET compiler does not turn a loop that calls `Execute` once per row into vector code, and Unity's Burst compiler does
not when `Execute` has an `if` or uses `float3`. [`Frent.Native.Generator`](installation.md#the-source-generator) writes
that loop for you, from your unchanged job. Your code and its results stay the same.

On .NET it needs a Release build. `ForEach`, `ScheduleForEach`, `ScheduleParallelForEach` and a generated `IJobEntity` use
it. Position and velocity of three floats each, `p += v`, on a 4-core Intel Xeon virtual machine
(`Frent.HeadToHead/RESULTS.md`):

| Entities | One thread, before | One thread, now | All 4 cores, before | All 4 cores, now |
|---:|---:|---:|---:|---:|
| 10,000 | 0.76 ns per entity | 0.24 | 0.61 | 0.31 |
| 100,000 | 0.98 | 0.54 | 0.23 | 0.10 |
| 1,000,000 | 1.01 | 0.85 | 0.28 | 0.20 |

The more entities, the smaller the gain: 1,000,000 entities do not fit in the cache, and the loop waits for memory.

Which jobs get a faster loop on .NET:

- Each value of a row uses only the same value of the row's other components, the job's fields and constants:
  `p.Y += v.Y * Dt`, with `+ - * /`, comparisons, `if`, `?:`, early `return`, `Math` and `MathF` `Abs`, `Sqrt`, `Floor`,
  `Ceiling`, `Min`, `Max` and `Clamp`, and the vector types of `System.Numerics` and `Frent.Native.Mathematics`.
  `if (p.Y < 0) v.Y = -v.Y;` is fine; `p.X += v.Y` is not.
- A component is all `float`, all `double` or all `int`, up to 16 values.
- A job that adds up into its own fields (`Sum += p.X;`) keeps the row loop, but with its fields in registers: 0.57 instead
  of 2.11 ns per entity at 10,000.

- The new loop writes a component back for every row, also when an `if` changes few of them. That is a loss only when the
  data doesn't fit in the cache and the `if` is rarely true.

Any other job, and `ForEachWithEntity`, runs row by row as before. The generated file `ForEachKernels.g.cs` says for every
job which loop it got, and why it did not get a vector loop. [In Unity](#in-unity) the list is longer.

## Threads

`Frent.Native.Perf/results-mt.md`, 1,000,000 entities, nanoseconds per entity.

| Call | 1 thread | 2 threads | 4 threads |
|---|---:|---:|---:|
| `ScheduleParallel(IChunkJob)` | 2.22 | 1.34 | 0.79 |
| `ScheduleParallelForEach` | 1.71 | 1.20 | 0.94 |

## Async jobs

`Frent.Native.Perf/results-jobs.md`.

| Case | Time |
|---|---:|
| An empty async job, scheduled and completed | 0.97 µs |
| An empty blocking `ParallelFor` of one item, for comparison | 32 ns |
| Three passes over 1,000,000 entities, `ForEach` on one thread | 9.03 ns per entity |
| The same, three blocking `ScheduleParallelForEach` | 2.36 ns per entity |
| The same, three async `ScheduleForEach` chained by the world | 2.36 ns per entity |
| Main-thread time to schedule those three jobs | 0.08 ns per entity |
| Create and destroy while an unrelated job runs, completing only what conflicts | 14.46 ns per change |
| The same, after `CompleteAllJobs` | 42.78 ns per change |

An async job is worth it when it covers tens of microseconds of work or more.

## Enableable components and buffers

`Frent.Native.Perf/results-parity.md`, 1,000,000 entities.

| Case | Time |
|---|---:|
| `ForEach`, 0% disabled | 1.56 ns per entity |
| `ForEach`, 50% disabled at random | 4.31 ns per entity |
| `ForEach`, 50% disabled in runs of 64 | 1.41 ns per entity |
| `ForEach`, every other row disabled | 3.76 ns per entity |
| `ScheduleParallelForEach`, 50% random, 4 threads | 1.91 ns per entity |
| `CalculateEntityCount`, 50% random | 0.07 ns per entity |
| `SetComponentEnabled`, creation order | 17.71 ns |
| `ComponentLookup.SetComponentEnabled`, random order | 69.27 ns |
| `ComponentLookup.IsComponentEnabled`, random order | 31.94 ns |
| Command buffer `SetComponentEnabled` with playback | 29.56 ns |
| Append 4 elements to an inline buffer | 21.16 ns per entity |
| `ForEach` over a buffer of 4 inline elements | 9.81 ns per entity |
| The same with 12 elements on the heap | 26.78 ns per entity |

Disabled rows that sit together cost little; disabled rows scattered at random cost the most. These numbers were taken
before the masked loop learned to walk enabled bits a word at a time, which roughly halves the scattered case
([below](#hardware-level-speedups)).

## Shared and chunk components

`Frent.Native.Benchmarks/results-shared.md` and `results-chunk.md` (BenchmarkDotNet short runs, 100,000 entities).

| Case | Time |
|---|---:|
| `ForEach` with a shared filter on one value of 256 | 382 ns |
| `ForEach` over all 100,000 without a filter | 132,612 ns |
| `world.SetChunkComponent(query, value)` | 525 ns |
| `world.SetChunkComponent(e, value)` for each of 100,000 entities | 562,818 ns |

## Systems

`Frent.Native.Perf/results-pipeline.md`.

| Case | Time |
|---|---:|
| 16 empty systems, direct calls (floor) | 11 ns per update |
| 16 empty systems, `SystemScheduler.Run`, one thread | 278 ns per update |
| 16 empty systems, `SystemPipeline` with 9 stages, one thread | 661 ns per update |
| 16 empty systems, all threads | 2.1 to 2.5 µs per update |
| 3 systems over 500,000 entities, direct `ForEach` calls | 2.91 ns per entity |
| The same through the pipeline, one thread | 3.23 ns per entity |
| The same through the pipeline, all threads | 2.45 ns per entity |
| A command through a playback point, set | 13.8 ns |
| A command through a playback point, add or remove | 36.8 ns |
| A system on unrelated types, while a long job runs | starts in 3 µs |
| Building a pipeline of 64 systems | about 4.4 µs per system |

## Prefabs and singletons

`Frent.Native.Perf/results-prefab.md`, 3-component prefab.

| Case | Time |
|---|---:|
| `Instantiate(prefab)` | 29.91 ns per entity |
| `Instantiate(prefab, Entity*, n)` | 15.33 ns per entity |
| The same in a reused world | 12.34 ns per entity |
| Instantiate a group of 10, one at a time | 946 ns per group |
| Instantiate groups of 10 in a batch | 392 ns per group |
| Destroy a group of 10 | 682 ns per group |
| Command buffer `Instantiate` plus `SetComponent` | 86.65 ns per entity |
| `world.GetSingleton<T>()` | 10.85 ns |
| `query.GetSingleton<T>()` | 9.57 ns |

## Generated jobs

`Frent.Native.Perf/results-jobentity.md`: `IJobEntity` jobs run at 0.94 to 1.03 times the time of the hand-written
`ForEach`, `ForEachWithEntity`, `ScheduleParallelForEach` and six-component chunk loop they replace.

## Transforms

`Frent.Native.Perf/results-transforms.md`, as summarised in the Frent.Native README. The runs in that file vary a lot
from one run to the next, so read these as rough sizes.

| Case | 1 thread | 4 threads |
|---|---:|---:|
| 110,000 entities, nothing changed | about 40 µs | |
| 10,000 roots with 10 children each, everything changed | 1.7 ms | 0.9 ms |
| 100,000 roots, all changed | 0.7 ms | 0.3 ms |
| A chain of 1,000, root changed | about 20 µs (one thread walks a chain) | |
| One root with 100,000 children, root moved | 1.5 ms | 0.5 to 0.9 ms |
| The same with `Static` children | about 0.6 ms | |
| Attaching 100,000 children in one update, once | about 9 ms | |

## Saving and loading

`Frent.Native.Perf/results-serialize.md`, 1,000,000 entities with three components (48 bytes per entity in the stream).

| Case | Time |
|---|---:|
| Write, checksum off | 10.64 ns per entity |
| Write, checksum on | 24.26 ns per entity |
| Read into a fresh world, checksum verified | 38.13 ns per entity |
| Read, checksum not verified | 25.68 ns per entity |
| Read into a reused world | 26.20 ns per entity |

## Hardware-level speedups

`Frent.Native.Benchmarks/results-hw.md` (4-core Xeon at 2.3 GHz, a noisy VM, so each change was measured old against new
on the same machine at least twice). `ForEach` over rows filtered by enableable components now walks the enabled bits a
word at a time, and command buffer runs carry their own length so playback can jump between them.

`ForEach` over 1,000,000 entities, nanoseconds per entity:

| Disabled rows | Before | After | Parallel before | Parallel after |
|---|---:|---:|---:|---:|
| None | ~1.4 | ~1.4 | 0.37 | 0.38 |
| Random 50% | 3.24 | 1.45 | 0.89 | 0.36 |
| Sparse 10% | 1.14 | 0.81 | 0.32 | 0.26 |
| Dense 90% | 2.45 | 1.75 | 0.65 | 0.44 |

Command buffer record and playback, nanoseconds per command:

| Case | Before | After |
|---|---:|---:|
| Parallel record, per-thread writers | 20.7 | 10.0 |
| Parallel record, lanes | 30.1 | 21.6 |
| Single writer | 28.9 | 18.7 |

## In Unity

`ScheduleForEach` and generated `IJobEntity` jobs, with and without the loops that `Frent.Native.Generator` writes for
Burst ([the source generator](unity.md#the-source-generator)). Unity 7000.0.0a22, an IL2CPP player with Burst on
Linux, an AMD Ryzen 5 8500G (6 cores, 12 threads), components of one `float3` unless the job says otherwise, nanoseconds
per entity at 10,000 entities on one thread (`Frent.Unity/results/foreach-loops.md`):

| Job | Before | Now | Faster |
|---|---:|---:|---:|
| `p += v * Dt` | 0.58 | 0.23 | 2.5× |
| gravity, move, and bounce off the floor (`if`) | 1.01 | 0.28 | 3.6× |
| the same as a generated `IJobEntity` | 1.01 | 0.28 | 3.6× |
| move and `math.clamp` to a box | 0.87 | 0.26 | 3.3× |
| `math.normalize` | 1.78 | 0.80 | 2.2× |
| move to a target until close (`math.length`, `if`) | 1.62 | 0.87 | 1.9× |
| `math.sin` | 2.60 | 0.95 | 2.7× |
| heal within a radius (`math.distancesq`, `if`) | 0.75 | 0.25 | 3.0× |
| `if (p.y < 0.5f) h = p.x;` | 0.48 | 0.17 | 2.8× |
| `if (math.dot(p, v) > 0f) v = -v;` | 0.71 | 0.51 | 1.4× |
| `v += math.cross(p, v) * Dt` | 0.86 | 0.54 | 1.6× |
| move on `double3`, with a floor (`if`) | 0.75 | 0.38 | 2.0× |
| move on `UnityEngine.Vector3`, with a floor (`if`) | 0.58 | 0.21 | 2.8× |
| gravity as above, on plain `float` fields | 0.97 | 0.30 | 3.2× |
| `if (p.y < 0.5f) v = float3.zero;` | 0.48 | 0.35 | 1.4× |
| `if (h < 1f) color.w = h;` | 0.29 | 0.27 | 1.1× |
| `h += r * Dt; if (h > 100f) h = 100f;` | 0.10 | 0.10 | the same |

Your job doesn't change, and its results are the same bits. The exception is `math.sin` and functions like it: Burst has
its own versions for vectors, which differ in the last one or two bits.

The same loops against Unity's own Entities 7, with the same job as an `IJobEntity` in the same player:

| Entities | Threads | Move: before | now | Entities 7 | Gravity: before | now | Entities 7 |
|---:|---|---:|---:|---:|---:|---:|---:|
| 10,000 | one | 0.58 | 0.23 | 0.71 | 1.01 | 0.28 | 1.17 |
| 10,000 | all 12 | 0.62 | 0.56 | 0.47 | 0.54 | 0.36 | 0.55 |
| 100,000 | one | 0.54 | 0.23 | 0.80 | 0.96 | 0.28 | 1.16 |
| 100,000 | all 12 | 0.20 | 0.09 | 0.21 | 0.29 | 0.13 | 0.30 |
| 1,000,000 | one | 1.38 | 0.91 | 2.86 | 1.66 | 1.23 | 3.57 |
| 1,000,000 | all 12 | 0.62 | 0.66 | 0.63 | 0.83 | 0.85 | 0.71 |

- **Many entities on all cores:** at 1,000,000 the loop waits for memory, so the new loop is no faster there.
- **An `if` that is rarely true:** the new loop writes the component back for every row. Turning `v` around was 1.4 times
  as fast at 10,000, but 0.65 instead of 0.46 ns at 1,000,000 on all cores, where none of the rows needed it.
- **Jobs that keep the old loop:** those on plain `float` fields without an `if`, because Burst already makes vectors of
  them; jobs that only copy one value of a row; components of more than 4 values that depend on each other;
  `ScheduleForEachWithEntity`. `ForEachKernels.g.cs` says it for each job.

Scheduling a single job takes a little longer than in Entities. Microseconds on the main thread for one job over 4 entities,
scheduled and completed (`Frent.Unity/results/schedule-cost.md`):

| Call | IL2CPP | CoreCLR |
|---|---:|---:|
| `job.Schedule(query).Complete()` | 1.40 to 1.52 | 1.74 to 2.18 |
| ten jobs, each after the one before, per job | 0.56 to 0.58 | 0.71 to 0.73 |
| Entities 7: a system that schedules and completes one `IJobEntity` | 1.17 to 1.21 | 1.37 to 1.96 |

Code that schedules is itself Burst code when you put `[BurstCompile]` on it
([Burst code on the main thread](unity.md#burst-code-on-the-main-thread)). That takes about a quarter off, to 1.3 to 1.6
microseconds for the first row, which is what Entities needs from Burst code too.

### Version 0.1

Measured in a Unity 7 Editor and an IL2CPP player with Burst on, with version 0.1 of
`com.frent.native`: 1,000,000 entities with a 12-byte `Position` and a 12-byte `Velocity`, one thread.

| Case | Time |
|---|---:|
| `ScheduleBurst` and `ScheduleForEach` over chunk jobs | 1.83 to 1.87 ns per entity |
| The same over a world on `NativeAllocator.Default` (2 MiB huge-page slabs) | 1.39 to 1.49 ns per entity |
| The same over a world on `FrentUnityAllocator` | 1.82 to 1.87 ns per entity |
| Managed Frent through `com.frent.views` (`ViewForEachJob`, 16,384-row batches) | 0.48 ns per entity |
| One `CreateEntity` under IL2CPP | 32 ns (13 ns on .NET) |

Version 0.2 batches chunks per work item, drops the per-schedule allocation for job structs up to 224 bytes, passes
ForEach columns as `[NoAlias]` pointers and puts chunk slabs on huge pages on Linux by default. The "Before" column
of the first table has them.

## Unity 7 Burst vs .NET 10 (single source)

`Frent.Native.Entities.Benchmarks` compiles the exact same unmodified UPM package (`Package/Runtime/*.cs`) in Unity
`7000.0.0b2` (Burst 2.0.0, safety/debugger off) and in standalone `.NET 10` (`Frent.Native.Entities`,
`DOTNET_TieredCompilation=0`), pinned to P-cores `0,2,4,6,8,10,12,14` (Linux x64, i9-14900K). **28/28 checksums match
bit-for-bit**, and `.NET 10` beats Unity Burst on **20/28 rows**:

| Benchmark | N | T | .NET 10 (ms) | Unity 7 Burst (ms) |
|---|---:|---:|---:|---:|
| `IJobEntity_PosVel` | 1M | 1 | **0.8934** | 1.5180 |
| `IJobChunk_PosVel` | 1M | 1 | **1.1535** | 1.5568 |
| `IJobChunk_Mask50` | 1M | 1 | **0.5569** | 0.7366 |
| `ComponentLookup_Random` | 1M | 1 | **11.3948** | 20.0995 |
| `ComponentLookup_Random` | 1M | 8 | **1.4668** | 2.5869 |
| `SystemAPI_Query_PosVel` | 1M | 1 | **1.4794** | 1.8326 |
| `ECB_Parallel_AddPlay` | 100k | 8 | **7.2426** | 11.4912 |
| `Transforms_Roots_Chg` | 100k | 8 | **0.0290** | 0.0564 |
| `Transforms_10kx10_Chg` | 100k | 1 | **1.4585** | 1.8672 |
| `Transforms_10kx10_Chg` | 100k | 8 | **0.2800** | 0.5554 |
| `Transforms_Roots_NoChg` | 100k | 8 | **0.0042** | 0.0084 |
| `Transforms_Roots_Chg` | 100k | 1 | 0.1786 | 0.1139 |
| `SystemAPI_Query_PosVel` | 100k | 1 | 0.1490 | 0.1049 |

See [The Unity Way](unity-entities.md#head-to-head-performance-unity-7-burst-200-vs-net-10) for all 28 rows, exact
checksums, and the `--burst-disable-compilation` negative control proof. Re-verified `28/28` checksums bit-exact after
PR #82 and parity updates; parallel `IJobParallelForDefer` improved `Transforms_10kx10_Chg` 8T from `0.2800` to `0.2064 ms`
(idle baseline table retained above).

<!-- pager -->

---

Previous: [Unity](unity.md) · [All pages](index.md) · Next: [Moving from Frent to Frent.Native](migration.md)
