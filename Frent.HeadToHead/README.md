# Frent.HeadToHead

A BenchmarkDotNet suite that runs the same scenarios on five ECS libraries in one process:

| Column | Library | Where it comes from |
|---|---|---|
| `FrentMaster` | Frent master at `f7ded64` (the baseline, `Ratio = 1.00`) | `$(FrentMasterDir)/Frent`, compiled as `Frent.Master.dll` |
| `FrentBranch` | this branch's Frent | `../Frent/Frent.csproj` |
| `FrentNative` | Frent.Native | `../Frent.Native/Frent.Native.csproj` |
| `Arch` | Arch 3.2.0 | NuGet |
| `Friflo` | Friflo.Engine.ECS 3.6.0 | NuGet |

`FrentBranch_NativeView` is an extra column in the two iteration scenarios: the branch's `NativeQueryView` (the blittable view meant for jobs and other threads).

Results and the reading of them are in [RESULTS.md](RESULTS.md). The raw BenchmarkDotNet reports are in [results/](results/), and the memory table is in [results/memory.md](results/memory.md).

The project is **not** in `Frent.slnx`. Build and run it on its own.

## Setup

Master is compared from a detached git worktree pinned to `f7ded64`:

```bash
Frent.HeadToHead/setup-master.sh            # creates <repo>/../frent-master, or does nothing if it is already there
Frent.HeadToHead/setup-master.sh /some/dir  # somewhere else; then build with -p:FrentMasterDir=/some/dir
```

The MSBuild property `FrentMasterDir` (default `<repo>/../frent-master`, or the `FRENT_MASTER_DIR` environment variable) points at the worktree. It is set in `Directory.Build.props`.

Requirements: the .NET 10 SDK, Linux for the memory mode (it reads `/proc/self/status`), and NuGet access for BenchmarkDotNet, Arch and Friflo.

## Running

All commands run from the repository root. Run nothing else on the machine while timing.

```bash
# correctness checks only, no timing (about 5 s): every library, every N, every scenario
dotnet run -c Release --project Frent.HeadToHead -- --verify

# smoke run: BenchmarkDotNet Dry job, N = 10k, all scenarios (about 1 minute)
dotnet run -c Release --project Frent.HeadToHead -- --quick

# full run: all scenarios, N = 10k, 100k and 1M
dotnet run -c Release --project Frent.HeadToHead

# a subset, with BenchmarkDotNet's own filter (class or method globs)
dotnet run -c Release --project Frent.HeadToHead -- --filter '*Iterate*'
dotnet run -c Release --project Frent.HeadToHead -- --filter '*AddRemove*' --n 100000

# bytes per entity, each cell in a fresh child process (about a minute)
dotnet run -c Release --project Frent.HeadToHead -- --memory
```

Options of this program (everything else goes to BenchmarkDotNet):

| Option | Meaning |
|---|---|
| `--quick` | Dry job (one cold iteration), N = 10k. Reports go to `results/quick/` (git-ignored). |
| `--n 10000,100000` | Entity counts instead of 10k, 100k, 1M. |
| `--verify` | Run the correctness checks for every library and N, no timing. |
| `--memory` | Bytes-per-entity mode, writes `results/memory.md`. `--mem-repeats K` sets the number of child processes per cell (median, default 3; RESULTS.md used 7). |
| `--launches K` | BenchmarkDotNet launch count (default 2). |
| `--artifacts DIR` | BenchmarkDotNet artifacts folder. The default is `$TMPDIR/frent-headtohead-artifacts`, outside the tree. |
| `--no-copy` | Do not copy the `*-report-github.md` reports into `results/`. |

The exit code is non-zero when any benchmark case fails, which includes a failed correctness check.

## Scenarios

Components are the same everywhere: `Position {float X, Y, Z}`, `Velocity {float X, Y, Z}`, a 4-byte `Health {int Value}` and an empty `Tag` struct. Friflo needs its marker interfaces, so its adapter uses field-for-field mirrors (`FPosition : IComponent`, ..., `FTag : ITag`). Entities are created as `Position(i, 0, 0)` and `Velocity(1, 1, 1)`.

| Category | What one benchmark invocation does | World |
|---|---|---|
| `Iterate` | one single-threaded pass `p += v` over all N entities | built once in GlobalSetup |
| `MultithreadIterate` | the same pass with the library's own parallel API | built once in GlobalSetup |
| `CreateDestroy` | create N entities one by one, then destroy them one by one | fresh, empty world per iteration |
| `CreateDestroyBulk` | bulk-create N entities, then bulk-destroy them (only for libraries with a bulk API) | fresh, empty world per iteration |
| `AddRemove` | add `Health` to each of N entities one by one, then remove it one by one | fresh world with N entities per iteration |
| `QueryWide` | add `Tag` to every entity matching *Position without Tag* with a by-query API, then remove it from every entity matching *Position with Tag* | fresh world with N entities per iteration |

The API used for each library and scenario is listed in RESULTS.md, and in the `Apis` table of each adapter.

Correctness: before any timing, each case's GlobalSetup runs its scenario once on a fresh world and checks the result: entity counts, how many entities have `Health` or `Tag`, and a checksum of all positions read back through the library's own query API (it must equal `N(N-1)/2 + 3N` after one pass). A mismatch throws, so the case fails loudly. Iteration benchmarks return a value read from one entity, and structural ones return the entity count, so the JIT cannot drop the work.

BenchmarkDotNet job: 2 launches (separate processes; `--launches K` changes this), 3 warmup iterations, and 10 measured iterations of about 250 ms each for the iteration scenarios. The structural scenarios use 1 invocation per iteration (`UnrollFactor = 1`), with a fresh world built in `[IterationSetup]` and freed in `[IterationCleanup]`, and 15 measured iterations. Before measuring, each GlobalSetup runs its scenario repeatedly for at least 0.5 s (iteration) or 1.5 s and 5 rounds (structural), then sleeps. Without that, tiered compilation never promoted the structural hot paths, because each iteration jits a fresh world's tier-0 code, and the 10k cases measured 5 to 10x too slow. `MemoryDiagnoser` is on. Note that it counts managed allocations only, so native memory (Frent.Native, and the branch's unmanaged storage) does not show in `Allocated`. A full run takes about 15 minutes on a 4-vCPU VM.

## How both Frents end up in one process

Both Frents have the assembly name `Frent` and the same namespaces, and Frent's source generator emits code that binds to `global::Frent...`. An `extern alias` would not cover the generated code, so the suite keeps the two apart by assembly instead:

```
Frent.HeadToHead (exe; BDN, Arch, Friflo, Frent.Native)       DisableTransitiveProjectReferences = true
 ├─ lib/Contracts                 IEcsBench + Position/Velocity/Health/Tag (no dependencies)
 ├─ lib/FrentMasterBench          lib/FrentShared/FrentBench.cs, compiled with FRENT_MASTER
 │   ├─ lib/FrentMaster           master's Frent sources from $(FrentMasterDir), AssemblyName = Frent.Master
 │   └─ master's Frent.Generator  (analyzer)
 └─ lib/FrentBranchBench          the same FrentBench.cs
     ├─ ../Frent                  Frent.dll
     └─ ../Frent.Generator        (analyzer)
```

- `lib/FrentMaster/Frent.Master.csproj` compiles `$(FrentMasterDir)/Frent/**/*.cs` and its `*.template` files with master's variadic generator, under the assembly name `Frent.Master`. Its intermediate output stays under this folder. Only the two generators build inside the master worktree.
- Each adapter compiles the same `FrentBench.cs` against its own Frent and runs its own repository's `Frent.Generator`, so the generated update runner for the multithread component binds to the right Frent.
- The adapters expose only the `IEcsBench` contract. The exe does not reference either Frent, so no source file sees both. `Frent.dll` and `Frent.Master.dll` are loaded side by side at run time. The `--verify` run checks that each one really runs.

## Files

| File | Purpose |
|---|---|
| `Program.cs` | argument parsing, BenchmarkDotNet config, the memory mode |
| `Benchmarks.cs` | the six scenario classes |
| `Libs.cs` | library factory and the correctness checks |
| `Libraries/*.cs` | adapters for Frent.Native, Arch and Friflo |
| `lib/FrentShared/FrentBench.cs` | the managed Frent adapter, compiled once for master and once for the branch |
| `setup-master.sh` | creates the pinned master worktree |
| `results/` | copied BenchmarkDotNet GitHub reports and `memory.md` |
