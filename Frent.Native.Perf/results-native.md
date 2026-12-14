# Frent.Native.Perf results: `native` (better of 2 runs = run3; see results-native-run2.md and results-native-run3.md)

- Date (UTC): 2026-12-14 11:47
- .NET 10.0.16, Ubuntu 24.04.5 LTS, X64, 4 logical CPUs, CPU: Intel(R) Xeon(R) Processor @ 2.10GHz
- GC: workstation, concurrent=default, latency=Interactive
- N = 1,000,000 (add/remove: 100,000); harness wall time 26.7s
- Harness mirrors Frent.Perf: >= 600 ms warmup + 200 ms sleep, median over measured iterations, full blocking GC before every iteration (outside timing). Creation and destroy scenarios build a fresh world per iteration (page faults on fresh native memory are included).
- `alloc` = GC.GetTotalAllocatedBytes(precise) delta during the timed region, per op. `gen0/iter` = gen0 GCs inside the timed region.
- Library built Release (FRENT_NATIVE_CHECKS off).

## Time

| Scenario | API | ops/iter | median | min | max | unit | alloc B/op | gen0/iter |
|---|---|---:|---:|---:|---:|---|---:|---:|
| a. Create 2 comp | `world.CreateEntity<Position, Velocity>(..)` | 1,000,000 | 24.43 | 23.68 | 28.22 | ns/entity | 0.00 | 0.0 |
| a. Create 3 comp | `world.CreateEntity<Position, Velocity, Rotation>(..)` | 1,000,000 | 40.74 | 31.30 | 99.23 | ns/entity | 0.00 | 0.0 |
| a. Create bulk 2 comp | `world.CreateEntities(archetype, Entity*, N) (zeroed)` | 1,000,000 | 14.35 | 11.38 | 16.80 | ns/entity | 0.00 | 0.0 |
| a. Create bulk 2 comp | `world.CreateEntities(archetype, N) (handles discarded)` | 1,000,000 | 9.98 | 9.64 | 17.11 | ns/entity | 0.00 | 0.0 |
| a. Create bulk 2 comp (reused world) | `CreateEntities(archetype, Entity*, N) after DestroyEntities(query)` | 1,000,000 | 9.05 | 8.29 | 9.81 | ns/entity | 0.00 | 0.0 |
| b. Iterate (reference) | `plain Position[]/Velocity[] span loop (not Frent)` | 1,000,000 | 1.40 | 1.25 | 4.65 | ns/entity | 0.00 | 0.0 |
| b. Iterate | `query.ForEach<MoveJob, Position, Velocity>(ref job)` | 1,000,000 | 1.70 | 1.48 | 3.41 | ns/entity | 0.00 | 0.0 |
| b. Iterate | `query.ForEachWithEntity<MoveJobWithEntity, Position, Velocity>(ref job)` | 1,000,000 | 1.57 | 1.39 | 4.36 | ns/entity | 0.00 | 0.0 |
| b. Iterate | `query.RunChunks(ref IChunkJob) (pointer loop)` | 1,000,000 | 1.70 | 1.57 | 4.27 | ns/entity | 0.00 | 0.0 |
| b. Iterate | `foreach chunk in query.GetChunkIterator() (pointers)` | 1,000,000 | 2.26 | 1.55 | 6.67 | ns/entity | 0.00 | 0.0 |
| b. Iterate (parallel) | `query.ScheduleParallel(IChunkJob) on 4 threads` | 1,000,000 | 0.62 | 0.46 | 2.89 | ns/entity | 0.00 | 0.0 |
| c. Get (sequential) | `world.GetComponent<Position>(e) in creation order` | 1,000,000 | 3.83 | 2.89 | 6.22 | ns/op | 0.00 | 0.0 |
| c. Get (shuffled) | `world.GetComponent<Position>(e) shuffled order` | 1,000,000 | 23.75 | 19.44 | 34.27 | ns/op | 0.00 | 0.0 |
| c. Lookup (shuffled) | `ComponentLookup<Position>[e] shuffled order` | 1,000,000 | 20.53 | 12.96 | 37.51 | ns/op | 0.00 | 0.0 |
| c. Lookup.TryGet (shuffled) | `ComponentLookup<Position>.TryGetComponent(e) shuffled` | 1,000,000 | 28.28 | 20.23 | 42.81 | ns/op | 0.00 | 0.0 |
| c. Has (shuffled) | `world.HasComponent<Velocity>(e) shuffled order` | 1,000,000 | 15.44 | 12.91 | 19.45 | ns/op | 0.00 | 0.0 |
| d. Add (archetype move) | `world.AddComponent(e, Rotation) on Pos+Vel entity` | 100,000 | 23.38 | 22.31 | 30.05 | ns/op | 0.01 | 0.0 |
| d. Remove (archetype move) | `world.RemoveComponent<Rotation>(e)` | 100,000 | 25.31 | 22.75 | 41.18 | ns/op | 0.01 | 0.0 |
| d. Add+Remove pair | `world.AddComponent(e, Rotation); world.RemoveComponent<Rotation>(e) per entity` | 100,000 | 68.27 | 44.62 | 74.98 | ns/pair | 0.01 | 0.0 |
| e. Destroy | `world.DestroyEntity(e) on Pos+Vel entities` | 1,000,000 | 17.69 | 16.80 | 21.26 | ns/entity | 0.00 | 0.0 |
| e. Destroy (bulk) | `world.DestroyEntities(query) on Pos+Vel entities` | 1,000,000 | 3.90 | 3.73 | 4.01 | ns/entity | 0.00 | 0.0 |
| g. ECB record | `ParallelWriter.AddComponent(sortKey, e, type, Rotation) (1 thread)` | 100,000 | 12.17 | 11.46 | 38.01 | ns/op | 0.01 | 0.0 |
| g. ECB record+playback | `record AddComponent then ecb.Playback(ref world) (then RemoveComponent untimed)` | 100,000 | 67.46 | 57.91 | 94.21 | ns/op | 0.01 | 0.0 |

## Memory (bytes per entity, fresh child process, delta after creating N entities one by one)

| Scenario | N | GC live (GetTotalMemory) | GC committed | RssAnon (Linux) | PrivateMemorySize64 | WorkingSet | native est. (RssAnon - GC committed) | native allocator live bytes |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| f. Memory 2 comp (Pos+Vel, 24 B payload) | 1,000,000 | 0.0 | 0.1 | 49.8 | 82.0 | 52.4 | 49.7 | 46.1 |
| f. Memory 3 comp (Pos+Vel+Rot, 40 B payload) | 1,000,000 | 0.0 | 0.1 | 66.7 | 115.5 | 69.4 | 66.6 | 62.9 |

Notes: RssAnon is resident anonymous memory and includes both the GC heap and native allocations, so it is the column to compare with managed Frent. `native allocator live bytes` is what Frent.Native's allocator reports as allocated (chunks + entity table + metadata), excluding malloc overhead.
