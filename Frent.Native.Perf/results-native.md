# Frent.Native.Perf results: `native`

- Date (UTC): 2026-12-14 13:36
- .NET 10.0.16, Ubuntu 24.04.5 LTS, X64, 4 logical CPUs, CPU: Intel(R) Xeon(R) Processor @ 2.10GHz
- GC: workstation, concurrent=default, latency=Interactive
- N = 1,000,000 (add/remove: 100,000); harness wall time 30.4s
- Harness mirrors Frent.Perf: >= 600 ms warmup + 200 ms sleep, median over measured iterations, full blocking GC before every iteration (outside timing). Creation and destroy scenarios build a fresh world per iteration (page faults on fresh native memory are included).
- `alloc` = GC.GetTotalAllocatedBytes(precise) delta during the timed region, per op. `gen0/iter` = gen0 GCs inside the timed region.
- Library built Release (FRENT_NATIVE_CHECKS off).

## Time

| Scenario | API | ops/iter | median | min | max | unit | alloc B/op | gen0/iter |
|---|---|---:|---:|---:|---:|---|---:|---:|
| a. Create 2 comp | `world.CreateEntity<Position, Velocity>(..)` | 1,000,000 | 19.86 | 19.29 | 29.01 | ns/entity | 0.00 | 0.0 |
| a. Create 3 comp | `world.CreateEntity<Position, Velocity, Rotation>(..)` | 1,000,000 | 39.60 | 31.20 | 40.07 | ns/entity | 0.00 | 0.0 |
| a. Create bulk 2 comp | `world.CreateEntities(archetype, Entity*, N) (zeroed)` | 1,000,000 | 10.73 | 8.93 | 13.28 | ns/entity | 0.00 | 0.0 |
| a. Create bulk 2 comp | `world.CreateEntities(archetype, N) (handles discarded)` | 1,000,000 | 8.75 | 7.81 | 11.22 | ns/entity | 0.00 | 0.0 |
| a. Create bulk 2 comp (reused world) | `CreateEntities(archetype, Entity*, N) after DestroyEntities(query)` | 1,000,000 | 8.45 | 7.09 | 9.27 | ns/entity | 0.00 | 0.0 |
| b. Iterate (reference) | `plain Position[]/Velocity[] span loop (not Frent)` | 1,000,000 | 1.64 | 1.25 | 3.96 | ns/entity | 0.00 | 0.0 |
| b. Iterate | `query.ForEach<MoveJob, Position, Velocity>(ref job)` | 1,000,000 | 1.90 | 1.52 | 4.44 | ns/entity | 0.00 | 0.0 |
| b. Iterate | `query.ForEachWithEntity<MoveJobWithEntity, Position, Velocity>(ref job)` | 1,000,000 | 1.97 | 1.73 | 6.93 | ns/entity | 0.00 | 0.0 |
| b. Iterate | `query.RunChunks(ref IChunkJob) (pointer loop)` | 1,000,000 | 2.08 | 1.49 | 7.32 | ns/entity | 0.00 | 0.0 |
| b. Iterate | `foreach chunk in query.GetChunkIterator() (pointers)` | 1,000,000 | 2.18 | 1.63 | 3.85 | ns/entity | 0.00 | 0.0 |
| b. Iterate (parallel) | `query.ScheduleParallel(IChunkJob) on 4 threads` | 1,000,000 | 0.68 | 0.58 | 1.47 | ns/entity | 0.00 | 0.0 |
| c. Get (sequential) | `world.GetComponent<Position>(e) in creation order` | 1,000,000 | 5.18 | 3.99 | 8.48 | ns/op | 0.00 | 0.0 |
| c. Get (shuffled) | `world.GetComponent<Position>(e) shuffled order` | 1,000,000 | 23.28 | 18.20 | 38.08 | ns/op | 0.00 | 0.0 |
| c. Lookup (shuffled) | `ComponentLookup<Position>[e] shuffled order` | 1,000,000 | 21.00 | 16.11 | 28.19 | ns/op | 0.00 | 0.0 |
| c. Lookup.TryGet (shuffled) | `ComponentLookup<Position>.TryGetComponent(e) shuffled` | 1,000,000 | 26.32 | 19.69 | 37.08 | ns/op | 0.00 | 0.0 |
| c. Has (shuffled) | `world.HasComponent<Velocity>(e) shuffled order` | 1,000,000 | 17.02 | 14.34 | 19.38 | ns/op | 0.00 | 0.0 |
| d. Add (archetype move) | `world.AddComponent(e, Rotation) on Pos+Vel entity` | 100,000 | 34.07 | 29.12 | 38.19 | ns/op | 0.01 | 0.0 |
| d. Remove (archetype move) | `world.RemoveComponent<Rotation>(e)` | 100,000 | 30.81 | 23.93 | 39.59 | ns/op | 0.01 | 0.0 |
| d. Add+Remove pair | `world.AddComponent(e, Rotation); world.RemoveComponent<Rotation>(e) per entity` | 100,000 | 70.07 | 41.13 | 83.01 | ns/pair | 0.01 | 0.0 |
| h. Add tag (per entity) | `world.AddComponent<Frozen>(e) on Pos+Vel entity` | 100,000 | 33.17 | 29.73 | 36.68 | ns/op | 0.01 | 0.0 |
| h. Add tag (query, bulk) | `world.AddComponent<Frozen>(query) on N Pos+Vel entities (chunk relabel)` | 1,000,000 | 0.05 | 0.05 | 0.18 | ns/entity | 0.00 | 0.0 |
| h. Remove tag (query, bulk) | `world.RemoveComponent<Frozen>(query) (chunk relabel)` | 1,000,000 | 0.04 | 0.03 | 0.08 | ns/entity | 0.00 | 0.0 |
| h. Add data (query, bulk) | `world.AddComponent(query, default(Rotation)) on N Pos+Vel entities (memcpy runs)` | 1,000,000 | 12.33 | 10.55 | 15.70 | ns/entity | 0.00 | 0.0 |
| h. Remove data (query, bulk) | `world.RemoveComponent<Rotation>(query) (memcpy runs)` | 1,000,000 | 6.06 | 5.70 | 8.04 | ns/entity | 0.00 | 0.0 |
| e. Destroy | `world.DestroyEntity(e) on Pos+Vel entities` | 1,000,000 | 17.19 | 16.73 | 22.32 | ns/entity | 0.00 | 0.0 |
| e. Destroy (bulk) | `world.DestroyEntities(query) on Pos+Vel entities` | 1,000,000 | 4.02 | 3.48 | 4.41 | ns/entity | 0.00 | 0.0 |
| g. ECB record | `ParallelWriter.AddComponent(sortKey, e, type, Rotation) (1 thread)` | 100,000 | 14.58 | 12.64 | 17.19 | ns/op | 0.01 | 0.0 |
| g. ECB record+playback | `record AddComponent then ecb.Playback(ref world) (then RemoveComponent untimed)` | 100,000 | 56.95 | 53.41 | 82.71 | ns/op | 0.01 | 0.0 |

## Memory (bytes per entity, fresh child process, delta after creating N entities one by one)

| Scenario | N | GC live (GetTotalMemory) | GC committed | RssAnon (Linux) | PrivateMemorySize64 | WorkingSet | native est. (RssAnon - GC committed) | native allocator live bytes |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| f. Memory 2 comp (Pos+Vel, 24 B payload) | 1,000,000 | 0.0 | 0.1 | 40.8 | 68.3 | 43.4 | 40.8 | 37.7 |
| f. Memory 3 comp (Pos+Vel+Rot, 40 B payload) | 1,000,000 | 0.0 | 0.1 | 57.0 | 101.0 | 59.6 | 56.9 | 54.6 |

Notes: RssAnon is resident anonymous memory and includes both the GC heap and native allocations, so it is the column to compare with managed Frent. `native allocator live bytes` is what Frent.Native's allocator reports as allocated (chunks + entity table + metadata), excluding malloc overhead.
