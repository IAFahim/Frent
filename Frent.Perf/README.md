# Frent.Perf

A quick Stopwatch-based performance and memory harness for Frent. It finishes in about 50 seconds; BenchmarkDotNet takes much longer. It uses only **public** Frent APIs, so the same `Program.cs` compiles against `master` and the `unmanaged-core` branch. It is not in `Frent.slnx`.

## Running

```bash
# working tree (branch)
/home/claude/frent/Frent.Perf/run.sh branch
# master, in the separate worktree (git worktree add /home/claude/frent-baseline master)
/home/claude/frent/Frent.Perf/run.sh baseline /home/claude/frent-baseline
# smoke test (N = 100k, about 3 s)
/home/claude/frent/Frent.Perf/run.sh smoke /home/claude/frent "--quick"
```

You can also run it by hand: `dotnet run -c Release --project <repo>/Frent.Perf -- <label> [--quick]`.
The harness prints a markdown table to stdout and progress to stderr. It also writes the table to `<repo>/Frent.Perf/results-<label>.md`.
`results-baseline.md` is master at commit `f7ded64` (the better of two runs). `results-wave2.md` and `results-stage2.md` compare master with the `unmanaged-core` work after wave 2 and after the native entity table. `results-baseline-run1.md` and `results-baseline-run2.md` are the two raw runs, kept to show how noisy the machine is.

Settings: net10.0, Release, workstation GC (Server GC off). TieredCompilation and TieredPGO stay at the runtime defaults.

## Method

- Each scenario runs warmup iterations until it has done at least the stated count **and** 600 ms of wall time. It then sleeps for 200 ms so that background tier-1 (PGO) code is installed before measuring. Without this, short scenarios were bimodal, with sparse remove swinging between 11 and 34 ns.
- Before every iteration the harness runs a full blocking compacting GC, outside the timed region.
- It reports the **median**, min and max per op over the measured iterations.
- `alloc B/op` is the `GC.GetTotalAllocatedBytes(precise: true)` delta across the timed region, divided by ops.
- `gen0/iter` is the number of gen0 GCs during the timed region.
- Memory is measured in a **fresh child process** (`--mem-child mem2|mem3 N`), so earlier scenarios do not pollute it. The child creates one entity first so that the archetype, statics and JIT exist. It samples, creates N more entities, then samples again. Columns, as a delta per entity:
  - `GC live`: `GC.GetTotalMemory(true)`, managed objects only.
  - `GC committed`: `GCMemoryInfo.TotalCommittedBytes`.
  - `RssAnon`: Linux `/proc/self/status`, resident anonymous memory. It covers the GC heap **and** native `NativeMemory`/malloc. **Use this column to compare managed and native storage.**
  - `PrivateMemorySize64`: on Linux this is VmData, so it includes untouched reservations. It is a secondary column.
  - `WorkingSet`: total resident memory.
  - `native est.`: `RssAnon - GC committed`, which is roughly the native memory.

## Scenarios (N = 1,000,000 unless noted)

Components: `Position{float X,Y,Z}` (12 B), `Velocity{float X,Y,Z}` (12 B), `Rotation{float X,Y,Z,W}` (16 B), `UpdVelocity : IUpdate<Position>` (12 B), and `SparseFlag : ISparseComponent`.

| id | what | API |
|---|---|---|
| a | Create N entities with 2 or 3 components into a fresh world | `world.Create(pos, vel)` / `world.Create(pos, vel, rot)` |
| b | Iterate `pos += vel` over 1M entities | `query.Inline<MoveAction, Position, Velocity>(default)` (struct `IAction<Position, Velocity>`), `query.Delegate(static lambda)`, `foreach chunk in query.EnumerateChunks<Position, Velocity>()` with spans, `foreach (p, v) in query.Enumerate<Position, Velocity>()`, `world.Update()` with `UpdVelocity : IUpdate<Position>`, and a plain-array span loop as a reference floor that does not use Frent |
| c | Random access over stored `Entity` handles | `entity.Get<Position>()` sequential and shuffled (seed 42), `entity.Has<Velocity>()` shuffled |
| d | Structural change on 100k entities | `entity.Add(Rotation)` and `entity.Remove<Rotation>()` (archetype move), an add+remove pair, and sparse `entity.Add(SparseFlag)` / `entity.Remove<SparseFlag>()` |
| e | Destroy N entities | `entity.Delete()` |
| f | Bytes per entity for 2 and 3 components | child process, see Method |

## Caveats

- The machine is a 4-vCPU VM with noisy neighbours. Medians move by about 10–20% between runs, and max values can be 2–5×. Compare medians, and the min, across at least two runs.
- Iteration at 1M entities is memory-bound: 24 MB of components does not fit in cache.
- Create times include array-doubling growth. The `alloc B/op` for create therefore counts garbage from resized arrays as well as live data.
