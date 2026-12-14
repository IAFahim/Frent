# Frent.Perf results: `baseline` (master f7ded64; better of 2 runs = run2)

- Date (UTC): 2026-12-14 10:57
- .NET 10.0.16, Ubuntu 24.04.5 LTS, X64, 4 logical CPUs, CPU: Intel(R) Xeon(R) Processor @ 2.10GHz
- GC: workstation, concurrent=default, latency=Interactive
- N = 1,000,000 (add/remove: 100,000); harness wall time 46.9s
- Times are the median over measured iterations (min/max shown) after warmup; full blocking GC before every iteration (outside timing).
- `alloc` = GC.GetTotalAllocatedBytes(precise) delta during the timed region, per op. `gen0/iter` = gen0 GCs inside the timed region.

## Time

| Scenario | API | ops/iter | median | min | max | unit | alloc B/op | gen0/iter |
|---|---|---:|---:|---:|---:|---|---:|---:|
| a. Create 2 comp | `world.Create<Position, Velocity>(..)` | 1,000,000 | 72.59 | 65.67 | 81.80 | ns/entity | 96.46 | 3.7 |
| a. Create 3 comp | `world.Create<Position, Velocity, Rotation>(..)` | 1,000,000 | 66.66 | 56.30 | 80.92 | ns/entity | 130.02 | 3.2 |
| b. Iterate (reference) | `plain Position[]/Velocity[] span loop (not Frent)` | 1,000,000 | 3.77 | 2.47 | 8.62 | ns/entity | 0.00 | 0.0 |
| b. Iterate | `query.Inline<MoveAction, Position, Velocity>(default)` | 1,000,000 | 3.06 | 2.76 | 5.38 | ns/entity | 0.00 | 0.0 |
| b. Iterate | `query.Delegate((ref Position, ref Velocity) => ..)` | 1,000,000 | 4.38 | 3.26 | 5.94 | ns/entity | 0.00 | 0.0 |
| b. Iterate | `foreach chunk in query.EnumerateChunks<Position, Velocity>() (spans)` | 1,000,000 | 3.03 | 2.61 | 15.25 | ns/entity | 0.00 | 0.0 |
| b. Iterate | `foreach (p, v) in query.Enumerate<Position, Velocity>()` | 1,000,000 | 5.54 | 4.75 | 11.34 | ns/entity | 0.00 | 0.0 |
| b. Iterate | `world.Update() with UpdVelocity : IUpdate<Position>` | 1,000,000 | 3.24 | 2.63 | 5.53 | ns/entity | 0.00 | 0.0 |
| c. Get (sequential) | `entity.Get<Position>() in creation order` | 1,000,000 | 7.02 | 6.21 | 8.93 | ns/op | 0.00 | 0.0 |
| c. Get (shuffled) | `entity.Get<Position>() shuffled order` | 1,000,000 | 28.36 | 22.27 | 49.60 | ns/op | 0.00 | 0.0 |
| c. Has (shuffled) | `entity.Has<Velocity>() shuffled order` | 1,000,000 | 10.88 | 9.42 | 14.11 | ns/op | 0.00 | 0.0 |
| d. Add (archetype move) | `entity.Add(Rotation) on Pos+Vel entity` | 100,000 | 29.36 | 26.73 | 47.10 | ns/op | 0.00 | 0.0 |
| d. Remove (archetype move) | `entity.Remove<Rotation>()` | 100,000 | 32.29 | 31.05 | 42.61 | ns/op | 0.00 | 0.0 |
| d. Add+Remove pair | `entity.Add(Rotation); entity.Remove<Rotation>() per entity` | 100,000 | 63.72 | 52.53 | 132.44 | ns/pair | 0.00 | 0.0 |
| d. Add (sparse) | `entity.Add(SparseFlag : ISparseComponent)` | 100,000 | 8.47 | 8.05 | 15.29 | ns/op | 0.00 | 0.0 |
| d. Remove (sparse) | `entity.Remove<SparseFlag>()` | 100,000 | 11.54 | 7.38 | 19.73 | ns/op | 0.00 | 0.0 |
| e. Destroy | `entity.Delete() on Pos+Vel entities` | 1,000,000 | 18.28 | 15.86 | 25.52 | ns/entity | 0.00 | 0.0 |

## Memory (bytes per entity, fresh child process, delta after creating N entities)

| Scenario | N | GC live (GetTotalMemory) | GC committed | RssAnon (Linux) | PrivateMemorySize64 | WorkingSet | native est. (RssAnon - GC committed) |
|---|---:|---:|---:|---:|---:|---:|---:|
| f. Memory 2 comp (Pos+Vel, 24 B payload) | 1,000,000 | 48.2 | 61.5 | 62.2 | 73.3 | 64.7 | 0.7 |
| f. Memory 3 comp (Pos+Vel+Rot, 40 B payload) | 1,000,000 | 65.0 | 95.2 | 94.7 | 107.4 | 97.4 | -0.5 |

Notes: GC live counts only managed objects. RssAnon is resident anonymous memory and includes both the GC heap and native (NativeMemory/malloc) allocations, so it is the column to compare across managed vs native storage. On Linux, PrivateMemorySize64 maps to VmData (virtual, includes untouched reservations) and is less reliable.
