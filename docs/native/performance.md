# Performance

<!-- on-this-page -->
**On this page:**

- [Core operations](#core-operations)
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

`Frent.Unity/README.md`, measured in a Unity 7 Editor and an IL2CPP player with Burst on, with version 0.1 of
`com.frent.native`: 1,000,000 entities with a 12-byte `Position` and a 12-byte `Velocity`, one thread.

| Case | Time |
|---|---:|
| `ScheduleBurst` and `ScheduleForEach` over chunk jobs | 1.83 to 1.87 ns per entity |
| The same over a world on `NativeAllocator.Default` (2 MiB huge-page slabs) | 1.39 to 1.49 ns per entity |
| The same over a world on `FrentUnityAllocator` | 1.82 to 1.87 ns per entity |
| Managed Frent through `com.frent.views` (`ViewForEachJob`, 16,384-row batches) | 0.48 ns per entity |
| One `CreateEntity` under IL2CPP | 32 ns (13 ns on .NET) |

Version 0.2 batches chunks per work item, drops the per-schedule allocation for job structs up to 224 bytes, passes
ForEach columns as `[NoAlias]` pointers and puts chunk slabs on huge pages on Linux by default. `com.frent.native`
0.2 has passed EditMode (`29/29`) and PlayMode (`5/5`, `[BurstDiscard]` witnesses verified) in Unity `7000.0.0b2`
Linux CoreCLR Editor alongside `com.unity.entities` `7.0.0`; the 0.2 micro-benchmarks have not yet been re-measured in
an IL2CPP player.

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
checksums, and the `--burst-disable-compilation` negative control proof.

<!-- pager -->

---

Previous: [Unity](unity.md) · [All pages](index.md) · Next: [Moving from Frent to Frent.Native](migration.md)
