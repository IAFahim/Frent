# Frent.Native.Perf results: `native-run2`

- Date (UTC): 2026-12-14 11:46
- .NET 10.0.16, Ubuntu 24.04.5 LTS, X64, 4 logical CPUs, CPU: Intel(R) Xeon(R) Processor @ 2.10GHz
- GC: workstation, concurrent=default, latency=Interactive
- N = 1,000,000 (add/remove: 100,000); harness wall time 26.8s
- Harness mirrors Frent.Perf: >= 600 ms warmup + 200 ms sleep, median over measured iterations, full blocking GC before every iteration (outside timing). Creation and destroy scenarios build a fresh world per iteration (page faults on fresh native memory are included).
- `alloc` = GC.GetTotalAllocatedBytes(precise) delta during the timed region, per op. `gen0/iter` = gen0 GCs inside the timed region.
- Library built Release (FRENT_NATIVE_CHECKS off).

## Time

| Scenario | API | ops/iter | median | min | max | unit | alloc B/op | gen0/iter |
|---|---|---:|---:|---:|---:|---|---:|---:|
| a. Create 2 comp | `world.CreateEntity<Position, Velocity>(..)` | 1,000,000 | 25.22 | 23.18 | 30.46 | ns/entity | 0.00 | 0.0 |
| a. Create 3 comp | `world.CreateEntity<Position, Velocity, Rotation>(..)` | 1,000,000 | 39.57 | 31.12 | 65.47 | ns/entity | 0.00 | 0.0 |
| a. Create bulk 2 comp | `world.CreateEntities(archetype, Entity*, N) (zeroed)` | 1,000,000 | 15.96 | 14.98 | 16.67 | ns/entity | 0.00 | 0.0 |
| a. Create bulk 2 comp | `world.CreateEntities(archetype, N) (handles discarded)` | 1,000,000 | 12.17 | 11.72 | 19.15 | ns/entity | 0.00 | 0.0 |
| a. Create bulk 2 comp (reused world) | `CreateEntities(archetype, Entity*, N) after DestroyEntities(query)` | 1,000,000 | 10.52 | 9.39 | 12.27 | ns/entity | 0.00 | 0.0 |
| b. Iterate (reference) | `plain Position[]/Velocity[] span loop (not Frent)` | 1,000,000 | 1.69 | 1.36 | 6.52 | ns/entity | 0.00 | 0.0 |
| b. Iterate | `query.ForEach<MoveJob, Position, Velocity>(ref job)` | 1,000,000 | 2.08 | 1.56 | 4.43 | ns/entity | 0.00 | 0.0 |
| b. Iterate | `query.ForEachWithEntity<MoveJobWithEntity, Position, Velocity>(ref job)` | 1,000,000 | 1.97 | 1.43 | 9.13 | ns/entity | 0.00 | 0.0 |
| b. Iterate | `query.RunChunks(ref IChunkJob) (pointer loop)` | 1,000,000 | 2.53 | 1.47 | 5.78 | ns/entity | 0.00 | 0.0 |
| b. Iterate | `foreach chunk in query.GetChunkIterator() (pointers)` | 1,000,000 | 2.50 | 1.66 | 4.01 | ns/entity | 0.00 | 0.0 |
| b. Iterate (parallel) | `query.ScheduleParallel(IChunkJob) on 4 threads` | 1,000,000 | 0.63 | 0.41 | 2.01 | ns/entity | 0.00 | 0.0 |
| c. Get (sequential) | `world.GetComponent<Position>(e) in creation order` | 1,000,000 | 4.37 | 3.34 | 9.49 | ns/op | 0.00 | 0.0 |
| c. Get (shuffled) | `world.GetComponent<Position>(e) shuffled order` | 1,000,000 | 26.82 | 21.44 | 42.05 | ns/op | 0.00 | 0.0 |
| c. Lookup (shuffled) | `ComponentLookup<Position>[e] shuffled order` | 1,000,000 | 18.02 | 13.70 | 29.64 | ns/op | 0.00 | 0.0 |
| c. Lookup.TryGet (shuffled) | `ComponentLookup<Position>.TryGetComponent(e) shuffled` | 1,000,000 | 20.10 | 16.84 | 28.97 | ns/op | 0.00 | 0.0 |
| c. Has (shuffled) | `world.HasComponent<Velocity>(e) shuffled order` | 1,000,000 | 12.58 | 11.40 | 18.59 | ns/op | 0.00 | 0.0 |
| d. Add (archetype move) | `world.AddComponent(e, Rotation) on Pos+Vel entity` | 100,000 | 25.10 | 23.31 | 41.80 | ns/op | 0.01 | 0.0 |
| d. Remove (archetype move) | `world.RemoveComponent<Rotation>(e)` | 100,000 | 35.60 | 24.38 | 57.70 | ns/op | 0.01 | 0.0 |
| d. Add+Remove pair | `world.AddComponent(e, Rotation); world.RemoveComponent<Rotation>(e) per entity` | 100,000 | 46.34 | 43.53 | 51.75 | ns/pair | 0.01 | 0.0 |
| e. Destroy | `world.DestroyEntity(e) on Pos+Vel entities` | 1,000,000 | 19.07 | 16.53 | 23.28 | ns/entity | 0.00 | 0.0 |
| e. Destroy (bulk) | `world.DestroyEntities(query) on Pos+Vel entities` | 1,000,000 | 4.23 | 3.90 | 11.11 | ns/entity | 0.00 | 0.0 |
| g. ECB record | `ParallelWriter.AddComponent(sortKey, e, type, Rotation) (1 thread)` | 100,000 | 14.09 | 11.93 | 20.48 | ns/op | 0.01 | 0.0 |
| g. ECB record+playback | `record AddComponent then ecb.Playback(ref world) (then RemoveComponent untimed)` | 100,000 | 55.69 | 51.77 | 85.86 | ns/op | 0.01 | 0.0 |

## Memory (bytes per entity, fresh child process, delta after creating N entities one by one)

| Scenario | N | GC live (GetTotalMemory) | GC committed | RssAnon (Linux) | PrivateMemorySize64 | WorkingSet | native est. (RssAnon - GC committed) | native allocator live bytes |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| f. Memory 2 comp (Pos+Vel, 24 B payload) | 1,000,000 | 0.0 | 0.1 | 49.8 | 81.5 | 52.5 | 49.8 | 46.1 |
| f. Memory 3 comp (Pos+Vel+Rot, 40 B payload) | 1,000,000 | 0.0 | 0.1 | 66.6 | 115.3 | 69.3 | 66.5 | 62.9 |

Notes: RssAnon is resident anonymous memory and includes both the GC heap and native allocations, so it is the column to compare with managed Frent. `native allocator live bytes` is what Frent.Native's allocator reports as allocated (chunks + entity table + metadata), excluding malloc overhead.
