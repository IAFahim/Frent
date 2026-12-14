# Frent.Native.Perf results: `prefab`

- Date (UTC): 2026-12-14 15:01
- .NET 10.0.16, Ubuntu 24.04.5 LTS, X64, 4 logical CPUs, CPU: Intel(R) Xeon(R) Processor @ 2.10GHz
- GC: workstation, concurrent=default, latency=Interactive
- N = 1,000,000 (add/remove: 100,000); harness wall time 14.7s
- Harness mirrors Frent.Perf: >= 600 ms warmup + 200 ms sleep, median over measured iterations, full blocking GC before every iteration (outside timing). Creation and destroy scenarios build a fresh world per iteration (page faults on fresh native memory are included).
- `alloc` = GC.GetTotalAllocatedBytes(precise) delta during the timed region, per op. `gen0/iter` = gen0 GCs inside the timed region.
- Library built Release (FRENT_NATIVE_CHECKS off).

## Time

| Scenario | API | ops/iter | median | min | max | unit | alloc B/op | gen0/iter |
|---|---|---:|---:|---:|---:|---|---:|---:|
| j. Instantiate (reference) | `world.CreateEntity<Position, Velocity, Rotation>(..) per entity` | 1,000,000 | 31.89 | 28.20 | 144.46 | ns/entity | 0.00 | 0.0 |
| j. Instantiate single | `world.Instantiate(prefab) per entity, 3-comp prefab` | 1,000,000 | 29.91 | 28.73 | 33.54 | ns/entity | 0.00 | 0.0 |
| j. Instantiate batch | `world.Instantiate(prefab, Entity*, N), 3-comp prefab` | 1,000,000 | 15.33 | 11.81 | 21.55 | ns/entity | 0.00 | 0.0 |
| j. Instantiate batch | `world.Instantiate(prefab, N), handles discarded` | 1,000,000 | 16.99 | 15.41 | 21.33 | ns/entity | 0.00 | 0.0 |
| j. Instantiate batch (reused world) | `Instantiate(prefab, Entity*, N) after DestroyEntities(query)` | 1,000,000 | 12.34 | 9.71 | 19.06 | ns/entity | 0.00 | 0.0 |
| j. Create bulk (reference, reused world) | `CreateEntities(archetype P+V+R, Entity*, N) (zeroed)` | 1,000,000 | 12.14 | 10.81 | 15.67 | ns/entity | 0.00 | 0.0 |
| j. Instantiate group of 10 | `world.Instantiate(root) per group (ns per group)` | 100,000 | 946.15 | 900.40 | 1542.84 | ns/group | 0.00 | 0.0 |
| j. Instantiate group of 10 | `world.Instantiate(root, Entity*, N/10) batch (ns per group)` | 100,000 | 391.98 | 288.53 | 479.08 | ns/group | 0.00 | 0.0 |
| j. Destroy group of 10 | `world.DestroyEntity(root) per group (ns per group)` | 100,000 | 681.66 | 651.60 | 905.93 | ns/group | 0.00 | 0.0 |
| j. ECB Instantiate | `ecb.Instantiate(prefab) + SetComponent(deferred, Velocity) + Playback` | 100,000 | 86.65 | 76.31 | 162.63 | ns/entity | 0.00 | 0.0 |
| j. Singleton | `world.GetSingleton<SingletonConfig>()` | 100,000 | 10.85 | 10.50 | 30.61 | ns/op | 0.00 | 0.0 |
| j. Singleton | `query.GetSingleton<SingletonConfig>() (query held)` | 100,000 | 9.57 | 8.48 | 12.09 | ns/op | 0.00 | 0.0 |

## Memory (bytes per entity, fresh child process, delta after creating N entities one by one)

| Scenario | N | GC live (GetTotalMemory) | GC committed | RssAnon (Linux) | PrivateMemorySize64 | WorkingSet | native est. (RssAnon - GC committed) | native allocator live bytes |
|---|---:|---:|---:|---:|---:|---:|---:|---:|

Notes: RssAnon is resident anonymous memory and includes both the GC heap and native allocations, so it is the column to compare with managed Frent. `native allocator live bytes` is what Frent.Native's allocator reports as allocated (chunks + entity table + metadata), excluding malloc overhead.
