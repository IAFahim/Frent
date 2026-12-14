# Frent.Native.Perf results: `native` (run 2 of 5 after the storage rework, the run closest to the per-scenario medians; medians of all 5 runs and the before numbers are in results-storage-before-after.md)

- Date (UTC): 2026-12-14 12:10
- .NET 10.0.16, Ubuntu 24.04.5 LTS, X64, 4 logical CPUs, CPU: Intel(R) Xeon(R) Processor @ 2.10GHz
- GC: workstation, concurrent=default, latency=Interactive
- N = 1,000,000 (add/remove: 100,000); harness wall time 30.0s
- Harness mirrors Frent.Perf: >= 600 ms warmup + 200 ms sleep, median over measured iterations, full blocking GC before every iteration (outside timing). Creation and destroy scenarios build a fresh world per iteration (page faults on fresh native memory are included).
- `alloc` = GC.GetTotalAllocatedBytes(precise) delta during the timed region, per op. `gen0/iter` = gen0 GCs inside the timed region.
- Library built Release (FRENT_NATIVE_CHECKS off).

## Time

| Scenario | API | ops/iter | median | min | max | unit | alloc B/op | gen0/iter |
|---|---|---:|---:|---:|---:|---|---:|---:|
| a. Create 2 comp | `world.CreateEntity<Position, Velocity>(..)` | 1,000,000 | 29.34 | 25.55 | 35.26 | ns/entity | 0.00 | 0.0 |
| a. Create 3 comp | `world.CreateEntity<Position, Velocity, Rotation>(..)` | 1,000,000 | 30.31 | 28.54 | 38.64 | ns/entity | 0.00 | 0.0 |
| a. Create bulk 2 comp | `world.CreateEntities(archetype, Entity*, N) (zeroed)` | 1,000,000 | 11.33 | 10.87 | 13.75 | ns/entity | 0.00 | 0.0 |
| a. Create bulk 2 comp | `world.CreateEntities(archetype, N) (handles discarded)` | 1,000,000 | 8.76 | 7.32 | 11.70 | ns/entity | 0.00 | 0.0 |
| a. Create bulk 2 comp (reused world) | `CreateEntities(archetype, Entity*, N) after DestroyEntities(query)` | 1,000,000 | 9.13 | 7.93 | 9.87 | ns/entity | 0.00 | 0.0 |
| b. Iterate (reference) | `plain Position[]/Velocity[] span loop (not Frent)` | 1,000,000 | 1.38 | 1.22 | 2.79 | ns/entity | 0.00 | 0.0 |
| b. Iterate | `query.ForEach<MoveJob, Position, Velocity>(ref job)` | 1,000,000 | 1.72 | 1.54 | 3.89 | ns/entity | 0.00 | 0.0 |
| b. Iterate | `query.ForEachWithEntity<MoveJobWithEntity, Position, Velocity>(ref job)` | 1,000,000 | 3.90 | 1.76 | 5.49 | ns/entity | 0.00 | 0.0 |
| b. Iterate | `query.RunChunks(ref IChunkJob) (pointer loop)` | 1,000,000 | 1.87 | 1.48 | 4.52 | ns/entity | 0.00 | 0.0 |
| b. Iterate | `foreach chunk in query.GetChunkIterator() (pointers)` | 1,000,000 | 2.51 | 1.67 | 4.66 | ns/entity | 0.00 | 0.0 |
| b. Iterate (parallel) | `query.ScheduleParallel(IChunkJob) on 4 threads` | 1,000,000 | 1.10 | 0.55 | 1.92 | ns/entity | 0.00 | 0.0 |
| c. Get (sequential) | `world.GetComponent<Position>(e) in creation order` | 1,000,000 | 5.18 | 4.63 | 6.99 | ns/op | 0.00 | 0.0 |
| c. Get (shuffled) | `world.GetComponent<Position>(e) shuffled order` | 1,000,000 | 24.88 | 21.82 | 40.84 | ns/op | 0.00 | 0.0 |
| c. Lookup (shuffled) | `ComponentLookup<Position>[e] shuffled order` | 1,000,000 | 14.00 | 11.56 | 21.11 | ns/op | 0.00 | 0.0 |
| c. Lookup.TryGet (shuffled) | `ComponentLookup<Position>.TryGetComponent(e) shuffled` | 1,000,000 | 18.36 | 16.73 | 47.04 | ns/op | 0.00 | 0.0 |
| c. Has (shuffled) | `world.HasComponent<Velocity>(e) shuffled order` | 1,000,000 | 18.37 | 13.21 | 19.57 | ns/op | 0.00 | 0.0 |
| d. Add (archetype move) | `world.AddComponent(e, Rotation) on Pos+Vel entity` | 100,000 | 23.59 | 21.30 | 39.57 | ns/op | 0.01 | 0.0 |
| d. Remove (archetype move) | `world.RemoveComponent<Rotation>(e)` | 100,000 | 23.11 | 21.08 | 29.65 | ns/op | 0.01 | 0.0 |
| d. Add+Remove pair | `world.AddComponent(e, Rotation); world.RemoveComponent<Rotation>(e) per entity` | 100,000 | 66.98 | 39.71 | 71.38 | ns/pair | 0.01 | 0.0 |
| h. Add tag (per entity) | `world.AddComponent<Frozen>(e) on Pos+Vel entity` | 100,000 | 20.15 | 19.46 | 27.88 | ns/op | 0.01 | 0.0 |
| h. Add tag (query, bulk) | `world.AddComponent<Frozen>(query) on N Pos+Vel entities (chunk relabel)` | 1,000,000 | 0.04 | 0.04 | 0.17 | ns/entity | 0.00 | 0.0 |
| h. Remove tag (query, bulk) | `world.RemoveComponent<Frozen>(query) (chunk relabel)` | 1,000,000 | 0.04 | 0.04 | 0.08 | ns/entity | 0.00 | 0.0 |
| h. Add data (query, bulk) | `world.AddComponent(query, default(Rotation)) on N Pos+Vel entities (memcpy runs)` | 1,000,000 | 14.55 | 12.10 | 20.99 | ns/entity | 0.00 | 0.0 |
| h. Remove data (query, bulk) | `world.RemoveComponent<Rotation>(query) (memcpy runs)` | 1,000,000 | 4.85 | 4.40 | 6.27 | ns/entity | 0.00 | 0.0 |
| e. Destroy | `world.DestroyEntity(e) on Pos+Vel entities` | 1,000,000 | 17.36 | 16.39 | 17.98 | ns/entity | 0.00 | 0.0 |
| e. Destroy (bulk) | `world.DestroyEntities(query) on Pos+Vel entities` | 1,000,000 | 3.86 | 3.35 | 5.15 | ns/entity | 0.00 | 0.0 |
| g. ECB record | `ParallelWriter.AddComponent(sortKey, e, type, Rotation) (1 thread)` | 100,000 | 13.18 | 11.81 | 24.77 | ns/op | 0.01 | 0.0 |
| g. ECB record+playback | `record AddComponent then ecb.Playback(ref world) (then RemoveComponent untimed)` | 100,000 | 53.66 | 52.31 | 80.45 | ns/op | 0.01 | 0.0 |

## Memory (bytes per entity, fresh child process, delta after creating N entities one by one)

| Scenario | N | GC live (GetTotalMemory) | GC committed | RssAnon (Linux) | PrivateMemorySize64 | WorkingSet | native est. (RssAnon - GC committed) | native allocator live bytes |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| f. Memory 2 comp (Pos+Vel, 24 B payload) | 1,000,000 | 0.0 | 0.1 | 40.9 | 69.6 | 43.4 | 40.8 | 37.7 |
| f. Memory 3 comp (Pos+Vel+Rot, 40 B payload) | 1,000,000 | 0.0 | 0.1 | 57.7 | 102.1 | 60.4 | 57.6 | 54.6 |

Notes: RssAnon is resident anonymous memory and includes both the GC heap and native allocations, so it is the column to compare with managed Frent. `native allocator live bytes` is what Frent.Native's allocator reports as allocated (chunks + entity table + metadata), excluding malloc overhead.
