# Frent.Native storage rework: before and after

- Date (UTC): 2026-12-14. Same machine as `results-native.md` (4 vCPU Xeon @ 2.10 GHz, .NET 10.0.16, Ubuntu 24.04).
- **Before** = the library at commit 3bafa3f (12-byte entity records, 8-byte `Entity` per chunk row, hash-map edges, no
  bulk add/remove). **After** = the storage rework (8-byte records with a packed 4-byte location, 4-byte entity index per
  row, dense O(1) edges, bulk add/remove by query with the tag relabel path).
- Each column is the median, per scenario, of 5 full harness runs (`dotnet Frent.Native.Perf.dll <label>`). Runs 1-3
  ran back to back per version; runs 4-5 alternated before/after.
- **The numbers are noisy.** Other agents were building on the same 4 cores during the runs. A single scenario moved by
  up to 2x between runs of the same binary (for example "Add (archetype move)" before: 24.3 to 50.4 ns). Treat
  differences under about 1.3x as ties.
- The `h.` rows are new. Before, the same change needed a per-entity loop, which cost what "d. Add" and
  "h. Add tag (per entity)" cost (about 21 to 35 ns per entity).

## Time (ns per entity or op; median of 5 runs)

| Scenario | API | before (median of runs) | after (median of runs) | after/before |
|---|---|---:|---:|---:|
| a. Create 2 comp | `world.CreateEntity<Position, Velocity>(..)` | 24.55 | 30.75 | 1.25x |
| a. Create 3 comp | `world.CreateEntity<Position, Velocity, Rotation>(..)` | 32.86 | 32.39 | 0.99x |
| a. Create bulk 2 comp | `world.CreateEntities(archetype, Entity*, N) (zeroed)` | 13.30 | 10.64 | 0.80x |
| a. Create bulk 2 comp | `world.CreateEntities(archetype, N) (handles discarded)` | 10.89 | 8.41 | 0.77x |
| a. Create bulk 2 comp (reused world) | `CreateEntities(archetype, Entity*, N) after DestroyEntities(query)` | 9.45 | 9.13 | 0.97x |
| b. Iterate (reference) | `plain Position[]/Velocity[] span loop (not Frent)` | 1.45 | 1.44 | 0.99x |
| b. Iterate | `query.ForEach<MoveJob, Position, Velocity>(ref job)` | 1.56 | 1.72 | 1.10x |
| b. Iterate | `query.ForEachWithEntity<MoveJobWithEntity, Position, Velocity>(ref job)` | 1.55 | 2.80 | 1.81x |
| b. Iterate | `query.RunChunks(ref IChunkJob) (pointer loop)` | 2.01 | 1.85 | 0.92x |
| b. Iterate | `foreach chunk in query.GetChunkIterator() (pointers)` | 1.74 | 2.01 | 1.16x |
| b. Iterate (parallel) | `query.ScheduleParallel(IChunkJob) on 4 threads` | 0.85 | 0.91 | 1.07x |
| c. Get (sequential) | `world.GetComponent<Position>(e) in creation order` | 5.22 | 5.18 | 0.99x |
| c. Get (shuffled) | `world.GetComponent<Position>(e) shuffled order` | 24.37 | 23.54 | 0.97x |
| c. Lookup (shuffled) | `ComponentLookup<Position>[e] shuffled order` | 19.74 | 17.14 | 0.87x |
| c. Lookup.TryGet (shuffled) | `ComponentLookup<Position>.TryGetComponent(e) shuffled` | 21.70 | 19.47 | 0.90x |
| c. Has (shuffled) | `world.HasComponent<Velocity>(e) shuffled order` | 15.75 | 16.09 | 1.02x |
| d. Add (archetype move) | `world.AddComponent(e, Rotation) on Pos+Vel entity` | 25.22 | 23.59 | 0.94x |
| d. Remove (archetype move) | `world.RemoveComponent<Rotation>(e)` | 25.09 | 24.08 | 0.96x |
| d. Add+Remove pair | `world.AddComponent(e, Rotation); world.RemoveComponent<Rotation>(e) per entity` | 59.93 | 44.85 | 0.75x |
| h. Add tag (per entity) | `world.AddComponent<Frozen>(e) on Pos+Vel entity` | n/a | 21.56 | |
| h. Add tag (query, bulk) | `world.AddComponent<Frozen>(query) on N Pos+Vel entities (chunk relabel)` | n/a | 0.05 | |
| h. Remove tag (query, bulk) | `world.RemoveComponent<Frozen>(query) (chunk relabel)` | n/a | 0.04 | |
| h. Add data (query, bulk) | `world.AddComponent(query, default(Rotation)) on N Pos+Vel entities (memcpy runs)` | n/a | 13.56 | |
| h. Remove data (query, bulk) | `world.RemoveComponent<Rotation>(query) (memcpy runs)` | n/a | 4.85 | |
| e. Destroy | `world.DestroyEntity(e) on Pos+Vel entities` | 17.90 | 16.80 | 0.94x |
| e. Destroy (bulk) | `world.DestroyEntities(query) on Pos+Vel entities` | 4.72 | 4.09 | 0.87x |
| g. ECB record | `ParallelWriter.AddComponent(sortKey, e, type, Rotation) (1 thread)` | 12.43 | 14.19 | 1.14x |
| g. ECB record+playback | `record AddComponent then ecb.Playback(ref world) (then RemoveComponent untimed)` | 56.54 | 53.66 | 0.95x |

## Memory (bytes per entity, 1,000,000 entities created one by one; median of 5 runs)

| Scenario | before RssAnon | after RssAnon | before allocator live | after allocator live |
|---|---:|---:|---:|---:|
| f. Memory 2 comp (Pos+Vel, 24 B payload) | 49.4 | 40.9 | 46.1 | 37.7 |
| f. Memory 3 comp (Pos+Vel+Rot, 40 B payload) | 66.0 | 57.0 | 62.9 | 54.6 |

The 37.7 B of allocator memory per entity for Position + Velocity is 24 B of components, 4 B of entity index in the
chunk, 8 B of entity record (location + version), and about 1.7 B of rounding: the 128-byte chunk header and version
block, the unused tail of each chunk (576 rows of 28 B), the entity table rounded up to 2^20 slots, and the unused part
of the last 2 MiB slab. RssAnon adds about 3 B per entity over the allocator count, the same as before the rework.

## Focused A/B checks of the harness's apparent regressions

The harness medians show `ForEachWithEntity` (1.55 to 2.80 ns) and "Create 2 comp" (24.6 to 30.8 ns) slower after the
rework, but both spread widely between runs. Small A/B programs that run only that scenario, built once against each
library and run alternately three times, show no difference:

| Check (ns per entity, median of 101 or 15 iterations) | before | after |
|---|---|---|
| `ForEachWithEntity` over 1M Pos+Vel, entities created one by one | 1.53, 1.89, 2.60 | 2.18, 1.55, 1.63 |
| the same after creating and disposing ten 1M-entity worlds | 1.55, 1.43, 2.04 | 1.51, 2.07, 1.52 |
| `CreateEntity<Position, Velocity>` into a fresh world, 1M | 32.25, 31.01, 36.46 | 31.48, 23.53, 24.32 |

`ForEachWithEntity` does read one more value per row than before (the version from the entity table, since the chunk now
stores only the 4-byte index), so a small cost may exist that this noise hides.
