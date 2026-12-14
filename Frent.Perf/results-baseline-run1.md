# Frent.Perf results: `baseline-run1`

- Date (UTC): 2026-12-14 10:56
- .NET 10.0.16, Ubuntu 24.04.5 LTS, X64, 4 logical CPUs, CPU: Intel(R) Xeon(R) Processor @ 2.10GHz
- GC: workstation, concurrent=default, latency=Interactive
- N = 1,000,000 (add/remove: 100,000); harness wall time 46.3s
- Times are the median over measured iterations (min/max shown) after warmup; full blocking GC before every iteration (outside timing).
- `alloc` = GC.GetTotalAllocatedBytes(precise) delta during the timed region, per op. `gen0/iter` = gen0 GCs inside the timed region.

## Time

| Scenario | API | ops/iter | median | min | max | unit | alloc B/op | gen0/iter |
|---|---|---:|---:|---:|---:|---|---:|---:|
| a. Create 2 comp | `world.Create<Position, Velocity>(..)` | 1,000,000 | 69.32 | 61.36 | 84.09 | ns/entity | 96.46 | 3.9 |
| a. Create 3 comp | `world.Create<Position, Velocity, Rotation>(..)` | 1,000,000 | 72.11 | 52.39 | 83.91 | ns/entity | 130.02 | 3.0 |
| b. Iterate (reference) | `plain Position[]/Velocity[] span loop (not Frent)` | 1,000,000 | 2.69 | 2.36 | 10.38 | ns/entity | 0.00 | 0.0 |
| b. Iterate | `query.Inline<MoveAction, Position, Velocity>(default)` | 1,000,000 | 3.19 | 2.63 | 5.50 | ns/entity | 0.00 | 0.0 |
| b. Iterate | `query.Delegate((ref Position, ref Velocity) => ..)` | 1,000,000 | 3.64 | 3.33 | 6.21 | ns/entity | 0.00 | 0.0 |
| b. Iterate | `foreach chunk in query.EnumerateChunks<Position, Velocity>() (spans)` | 1,000,000 | 2.83 | 2.56 | 4.45 | ns/entity | 0.00 | 0.0 |
| b. Iterate | `foreach (p, v) in query.Enumerate<Position, Velocity>()` | 1,000,000 | 5.98 | 4.86 | 8.95 | ns/entity | 0.00 | 0.0 |
| b. Iterate | `world.Update() with UpdVelocity : IUpdate<Position>` | 1,000,000 | 2.92 | 2.66 | 6.16 | ns/entity | 0.00 | 0.0 |
| c. Get (sequential) | `entity.Get<Position>() in creation order` | 1,000,000 | 7.25 | 6.10 | 7.85 | ns/op | 0.00 | 0.0 |
| c. Get (shuffled) | `entity.Get<Position>() shuffled order` | 1,000,000 | 28.99 | 24.51 | 61.35 | ns/op | 0.00 | 0.0 |
| c. Has (shuffled) | `entity.Has<Velocity>() shuffled order` | 1,000,000 | 13.46 | 9.32 | 37.44 | ns/op | 0.00 | 0.0 |
| d. Add (archetype move) | `entity.Add(Rotation) on Pos+Vel entity` | 100,000 | 38.23 | 25.72 | 54.25 | ns/op | 0.00 | 0.0 |
| d. Remove (archetype move) | `entity.Remove<Rotation>()` | 100,000 | 31.27 | 29.57 | 47.99 | ns/op | 0.00 | 0.0 |
| d. Add+Remove pair | `entity.Add(Rotation); entity.Remove<Rotation>() per entity` | 100,000 | 57.10 | 53.92 | 66.07 | ns/pair | 0.00 | 0.0 |
| d. Add (sparse) | `entity.Add(SparseFlag : ISparseComponent)` | 100,000 | 8.14 | 7.53 | 14.54 | ns/op | 0.00 | 0.0 |
| d. Remove (sparse) | `entity.Remove<SparseFlag>()` | 100,000 | 7.88 | 7.27 | 11.57 | ns/op | 0.00 | 0.0 |
| e. Destroy | `entity.Delete() on Pos+Vel entities` | 1,000,000 | 22.67 | 17.11 | 28.07 | ns/entity | 0.00 | 0.0 |

## Memory (bytes per entity, fresh child process, delta after creating N entities)

| Scenario | N | GC live (GetTotalMemory) | GC committed | RssAnon (Linux) | PrivateMemorySize64 | WorkingSet | native est. (RssAnon - GC committed) |
|---|---:|---:|---:|---:|---:|---:|---:|
| f. Memory 2 comp (Pos+Vel, 24 B payload) | 1,000,000 | 48.2 | 61.5 | 62.3 | 73.3 | 64.8 | 0.9 |
| f. Memory 3 comp (Pos+Vel+Rot, 40 B payload) | 1,000,000 | 65.0 | 95.2 | 94.7 | 107.6 | 97.2 | -0.5 |

Notes: GC live counts only managed objects. RssAnon is resident anonymous memory and includes both the GC heap and native (NativeMemory/malloc) allocations, so it is the column to compare across managed vs native storage. On Linux, PrivateMemorySize64 maps to VmData (virtual, includes untouched reservations) and is less reliable.
