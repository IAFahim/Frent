# Frent.Unity: Frent.Native on Unity's job system with Burst

`com.frent.native` is a Unity package that runs Frent.Native, the fully unmanaged archetype ECS core in `../Frent.Native`,
on Unity's job system with Burst. It gives you:

- `ChunkJobParallel<TJob>`: an `IJobParallelFor` that runs your `IChunkJob` once per chunk of a `NativeQuery`, one batch
  of chunks per work item (`FrentJobBatching`, see Performance).
- `ForEachJob<TJob, T1..T3>` and `ForEachWithEntityJob<TJob, T1..T2>`: per-row wrappers for `IForEach<...>` and
  `IForEachWithEntity<...>`. They mark the written columns changed with the world version read when you schedule.
- `ChunkJob<TJob>`: an `IJob` that runs your `IChunkJob` over every chunk in order on one thread, with one copy of your
  job struct (`ScheduleBurstSingleThreaded`, `RunBurstSingleThreaded`; see "Single-threaded chunk jobs").
- Extension methods on `NativeQuery`: `ScheduleBurst`, `RunBurst`, `ScheduleForEach<TJob, T1..T3>`,
  `ScheduleForEachWithEntity<TJob, T1..T2>`. Each takes the query's `NativeWorld` and returns a `JobHandle`, except
  `RunBurst`, which runs at once on the calling thread. Chunk jobs see Unity's worker index in `ChunkView.ThreadIndex`.
- `FrentJobSafety`: Unity's `AtomicSafetyHandle` per world and component type, so that the Editor's job debugger reports
  two jobs that race on a component, and checks for structural changes, playback and dispose while jobs run (see Safety).
- `FrentSystemGroup` and `IFrentJobSystem`: systems that schedule Unity jobs, chained with `JobHandle` dependencies from
  Frent.Native's `SystemDesc` dependency graph, each with a command buffer played back at the sync point.
- `FrentUnityAllocator`: Burst function pointers over `UnsafeUtility.Malloc/Free(Persistent)`, passed to
  `NativeWorld.Create(int, NativeAllocator)`, so that the core never calls a .NET allocator from a job. With
  `FrentHugePages.On` (the default on Linux) the 2 MiB chunk slabs come from `NativeAllocator.Default` as 2 MiB-aligned
  transparent huge pages instead (see Performance).
- `FrentWorldBehaviour`: a MonoBehaviour that owns one `NativeWorld` and a `FrentSystemGroup`, schedules the systems in
  `LateUpdate`, runs the sync point (complete the jobs, play the command buffers back) either at the start of the next
  frame or at the end of this one (`FrentPlayerLoop` adds a step at the end of `PostLateUpdate`), and disposes
  everything in `OnDestroy`.

Nothing here comes from Unity's Entities, Collections or Burst package sources. The glue only calls Unity's public APIs.

## Layout

```
Frent.Unity/
  README.md                    this file
  REQUIRED_CORE_API.md         what the glue needs from Frent.Native, with exact signatures and status
  com.frent.native/            the UPM package (package root)
    package.json               plus README.md, CHANGELOG.md, LICENSE.md (also in com.frent.views)
    Runtime/                   Frent.Native.Unity.asmdef and the glue
    Runtime/Plugins/           put Frent.Native.dll here (see its README.md)
    Tests/Editor/              EditMode tests (asmdef Frent.Native.Unity.Tests.Editor)
    Tests/Runtime/             PlayMode tests (asmdef Frent.Native.Unity.Tests)
    Samples~/BurstMovement/    ForEach and chunk jobs by hand, imported from the Package Manager
    Samples~/JobSystems/       three systems (two independent, one dependent), end-of-frame sync
  com.frent.views/             a second UPM package: Burst jobs over an ordinary Frent World (see "Frent World views")
    package.json
    Runtime/                   Frent.Views.Unity.asmdef and the glue
    Runtime/Plugins/           put Frent.dll and its dependencies here (see its README.md)
    Tests/Editor/              EditMode tests (asmdef Frent.Views.Unity.Tests.Editor)
  CompileCheck/                .NET projects that compile the package without Unity (outside the package on purpose)
  build-plugins.sh             builds Frent.Native.dll and Frent.dll (netstandard2.1) into the Plugins folders
  .gitignore                   un-ignores the Samples~ folders (the root .gitignore ignores "*~")
```

The package roots are `com.frent.native/` and `com.frent.views/`, not `Frent.Unity/`, so that Unity never imports
`CompileCheck/` or these docs. The two packages are independent: install `com.frent.views` only if you use the managed
Frent library, so that a project that uses only Frent.Native never needs `Frent.dll`.

## Versions

- `"unity": "2022.3"` is the lowest editor the package declares. The owner's projects use the newest Unity 7 editor;
  verify there first.
- `com.unity.burst` 1.8.12 and `com.unity.collections` 2.1.4 are the declared minimums; both are verified packages for
  2022.3. A project that pins newer versions (Unity 7 ships Burst 2.x) gets those, because the Package Manager picks the
  highest version requested.
- No dependency on `com.unity.jobs`: that package is deprecated, and `IJob`, `IJobParallelFor`, `JobHandle`,
  `Allocator`, `UnsafeUtility` and `NativeDisableUnsafePtrRestriction` are part of the engine. The asmdefs reference
  `Unity.Collections` so that `RegisterGenericJobTypeAttribute` (namespace `Unity.Jobs`) resolves whether the editor puts
  it in the engine or in the Collections package; if your editor has it in the engine and nothing else needs
  Collections, the dependency can go.
- No dependency on `com.unity.mathematics`: the glue does not use it (Burst pulls it in anyway).

## Install

1. Build Frent.Native for netstandard2.1 and copy the DLL into the package:

   ```sh
   dotnet build Frent.Native/Frent.Native.csproj -c Release -f netstandard2.1
   cp Frent.Native/bin/Release/netstandard2.1/Frent.Native.dll Frent.Unity/com.frent.native/Runtime/Plugins/
   ```

   Or let `Frent.Unity/build-plugins.sh` do it: `native` (Frent.Native.dll), `views` (Frent.dll and its dependencies for
   `com.frent.views`), `all` (both, built side by side; the default) or `clean` (deletes the copied DLLs again).
   `CONFIG=Debug` builds Frent.Native with `FRENT_NATIVE_CHECKS`. It builds temporary copies of the core projects, so no
   `bin/` or `obj/` lands in `Frent.Native/` or `Frent/`, and the `views` step fails when Frent's publish output gains or
   loses a DLL, so `com.frent.views/Runtime/Plugins/README.md` and the script stay in step.

   Only the netstandard2.1 build goes to Unity (`Runtime/Plugins/README.md` says why).

2. Add the package to a project, as a local path while you develop:

   ```json
   {
     "dependencies": {
       "com.frent.native": "file:/absolute/path/to/frent/Frent.Unity/com.frent.native"
     },
     "testables": [
       "com.frent.native"
     ]
   }
   ```

   Merge these two keys into the project's `Packages/manifest.json`; `testables` makes the package's tests show up.
   The project needs `com.unity.test-framework` for the tests (the default templates have it).

3. The repository has no `.meta` files for the package, because Unity must write them, not a person. The first import
   from a local path writes them next to the files. Commit those `.meta` files and the DLL before anyone installs from a
   Git URL: an immutable install ignores files that have no `.meta`.

4. From Git, once step 3 is committed, use your fork's URL:

   ```
   https://github.com/<your-fork>/Frent.git?path=/Frent.Unity/com.frent.native#unmanaged-core
   ```

### Optional: the IJobEntity source generator

`Frent.Native.Generator` (see "Generated per-entity jobs" in `../Frent.Native/README.md`) writes the chunk loop for
`partial struct X : IJobEntity`. Unity runs Roslyn source generators from DLLs that carry the `RoslynAnalyzer` asset
label. To ship it with the package:

1. Build it (netstandard2.0, no dependencies besides the compiler's own Roslyn) and copy the one DLL:

   ```sh
   dotnet build Frent.Native.Generator/Frent.Native.Generator.csproj -c Release
   mkdir -p Frent.Unity/com.frent.native/Runtime/Analyzers
   cp Frent.Native.Generator/bin/Release/netstandard2.0/Frent.Native.Generator.dll Frent.Unity/com.frent.native/Runtime/Analyzers/
   ```

   Keep it out of `Runtime/Plugins/`, which holds only the runtime DLL.
2. Select the DLL in the Editor. In its import settings clear every platform (Any Platform, Editor and the players) and
   Auto Reference, so that it is never loaded as a runtime or editor assembly. Add the asset label `RoslynAnalyzer`
   (exactly that) and apply. The label and the settings live in the DLL's `.meta`; commit it with the DLL, as in step 3.
3. Scope: an analyzer inside a folder with an assembly definition applies to that assembly and to every assembly that
   references it. Under `Runtime/` the generator therefore runs for `Frent.Native.Unity` and for each assembly that
   references it, including `Assembly-CSharp` (the asmdef is auto-referenced). A project that does not use the glue can
   put the DLL in `Assets/` outside any asmdef folder instead, where it applies to the scripts without an asmdef.
4. Assemblies that declare jobs need Allow unsafe code (`"allowUnsafeCode": true`); otherwise the generator reports
   FNJE015 instead of generating.
5. The DLL references Microsoft.CodeAnalysis 4.3.0, the same version as `Frent.Generator`. An editor whose compiler ships
   an older Roslyn cannot load it.

Schedule a generated job through the glue with its chunk job (Prepare captures the component types and the world
version on the main thread) and register the concrete wrapper for Burst:

```csharp
[assembly: RegisterGenericJobType(typeof(ChunkJobParallel<MoveJob.ChunkJob>))]

JobHandle h = query.ScheduleBurst(new MoveJob { Dt = dt }.Prepare(query), world, MoveJob.GetSystemDesc(), dependsOn);
query.RunBurst(new MoveJob { Dt = dt }.Prepare(query), world);

// a job with an [EntityIndexInQuery] parameter takes room for one int per chunk plus one, alive until the job completes
int* bases = (int*)UnsafeUtility.Malloc((query.UpdateChunkCache() + 1) * sizeof(int), 4, Allocator.TempJob);
query.ScheduleBurst(new IndexJob().Prepare(query, bases), world).Complete();
UnsafeUtility.Free(bases, Allocator.TempJob);
```

Status: the generated chunk job was run through `ScheduleBurst` and `RunBurst` against the Smoke fakes on .NET
(C# 9, with and without collections checks), not in a Unity editor; the import steps above and Burst compilation of the
generated code are unverified until someone does them in Unity.

## Usage

The complete example is `com.frent.native/Samples~/BurstMovement/BurstMovementSample.cs`. The compile check builds it,
and the Package Manager imports it (Frent Native for Unity > Samples > Burst Movement). It runs in this order:

1. A GameObject has `FrentWorldBehaviour` (Add Component > Frent > Frent World). Its `Awake` creates the world with a
   `FrentUnityAllocator`.
2. `BurstMovementSample` holds a reference to that component, assigned in the Inspector. Its `Start` creates
   entities with `SamplePosition` and `SampleVelocity` and builds one `NativeQuery`.
3. Every frame `FrentWorldBehaviour.Update` runs first (execution order -10000): it completes last frame's jobs, plays
   back last frame's command buffers and increments the world version.
4. `BurstMovementSample.Update` then schedules `MoveByVelocityThisFrame` with
   `ScheduleForEach<MoveByVelocityThisFrame, SamplePosition, SampleVelocity>(job, world)`, then schedules
   `DespawnOutsideRadius` with `ScheduleBurst(job, world, access, moved)`, which depends on the move, declares that it
   only reads `SamplePosition`, and records destroys through
   `CreateCommandBufferPlayedBackAtSyncPoint().AsParallelWriter()` with `sortKey = chunkIndexInQuery`.
5. It hands the last `JobHandle` to `CompleteAtSyncPoint`. The jobs run while the frame renders; the destroys apply at
   step 3 of the next frame.
6. The sample file starts with one `[assembly: RegisterGenericJobType(...)]` line per wrapper it schedules.

To sync at another point in the frame, call `CompleteJobsAndPlayBackCommandBuffers()` yourself. Read component data
on the main thread only after it.

## Systems on Unity's job system

`Samples~/JobSystems/JobSystemsSample.cs` is the complete example. A system is a struct:

```csharp
public struct MovementSystem : IFrentJobSystem
{
    NativeQuery movers;
    public static SystemDesc Access => default(SystemDesc).Write<Position>().Write<Velocity>();

    public void OnCreate(ref FrentSystemContext c) => movers = c.World.Query().With<Position>().With<Velocity>().Build();

    public JobHandle OnUpdate(ref FrentSystemContext c)
        => movers.ScheduleForEach<Integrate, Position, Velocity>(new Integrate { DeltaTime = c.DeltaTime }, c.World, c.Dependency);

    public void OnDestroy(ref FrentSystemContext c) { }
}

SystemId movement = frentWorld.Systems.Add(new MovementSystem(), MovementSystem.Access);
SystemId aging    = frentWorld.Systems.Add(new AgingSystem(), AgingSystem.Access);       // writes Lifetime only
SystemId despawn  = frentWorld.Systems.Add(new DespawnSystem(), DespawnSystem.Access);   // reads Position, Lifetime
```

- The graph is Frent.Native's: `FrentSystemGroup` registers every `SystemDesc` in a `SystemScheduler` and reads
  `GetDependencies`; it never starts the scheduler's .NET thread-pool runner. Two systems conflict when either is
  exclusive or one writes a type the other reads or writes; a conflicting pair runs in registration order, everything
  else runs at the same time. `SystemDesc.After(id)` adds an edge. In the sample, Movement and Aging run in parallel and
  Despawn waits for both (`GetDependencies(despawn)` is `[movement, aging]`).
- Each frame, in `FrentWorldBehaviour.LateUpdate`, `FrentSystemGroup.Update` calls `OnUpdate` of every system in
  registration order on the main thread. `context.Dependency` is the combined handle of the systems it depends on plus
  the jobs registered with `CompleteAtSyncPoint` so far; the system schedules from it and returns its last handle.
- `context.CommandBuffer` is the system's own buffer. Record from jobs through `AsParallelWriter()` (and
  `ForThread(chunk.ThreadIndex)` for a lock-free per-worker buffer). The sync point plays every system's buffer back in
  registration order, after every job, then the behaviour's own buffers. Buffers keep their memory between frames.
- Pass `context.Access` to `ScheduleBurst(job, world, context.Access, context.Dependency)` so that the job safety checks
  see the same access as the graph. A ForEach always writes every type it passes by ref: declare those as writes.
- An exclusive system (`default(SystemDesc).Exclusive()`) is a sync point inside the frame: the group completes every
  earlier system's jobs before its `OnUpdate`, which may then change the world's structure on the main thread.
- Without a `FrentWorldBehaviour`, drive a `FrentSystemGroup` yourself: `Update(deltaTime, inputDependency)` once, then
  `CompleteAndPlayBack()` before the next `Update` (it throws otherwise), `Dispose()` before the world.

### The frame with a `FrentWorldBehaviour`

| When | What |
|---|---|
| `Update`, execution order -10000 | sync point if still pending; `IncrementVersion` |
| other scripts' `Update` | main-thread work on the world: create, destroy, read, schedule jobs registered with `CompleteAtSyncPoint` |
| `LateUpdate`, -10000 | `Systems.Update`: every system schedules its jobs |
| end of `PostLateUpdate` (`SyncPoint = EndOfFrame`) | sync point: complete, play back systems' buffers, then the behaviour's |
| next frame's `Update`, -10000 (`SyncPoint = StartOfNextFrame`, the default) | the same sync point, later: jobs overlap rendering and the next frame's `FixedUpdate` |

`EndOfFrame` adds one entry, `FrentPlayerLoop.FrentEndOfFrameSync`, as the last step of the `PostLateUpdate` phase,
while at least one behaviour uses it, and removes it when the last one unregisters (disable or destroy). Exceptions in it
are logged with `Debug.LogException`, one behaviour at a time.

Unity runs a player loop that is set during a frame from the next frame on (verified on Unity 7000.0.0a23). So when a
behaviour switches to `EndOfFrame`, or is enabled with it, during a frame, that frame still syncs at the next frame's
`Update`, and the end-of-frame entry runs from the next frame. Nothing is lost; the sync is one frame later than asked.

## Single-threaded chunk jobs

`ScheduleBurstSingleThreaded(job, world[, access][, dependsOn])` schedules one `ChunkJob<TJob>`, an `IJob` that calls
one copy of your `IChunkJob` for every chunk of the query, in `chunkIndexInQuery` order, on one worker thread.
`RunBurstSingleThreaded(ref job, world[, access])` runs it at once on the calling thread and copies the job struct's
final state back into `job`, so an `IChunkJob` can count, sum or find something across the whole query without a
`NativeReference`. An empty query schedules nothing and leaves `job` unchanged.

- Use it when chunks must be seen in order, when the job carries state from chunk to chunk, or when the query is small
  enough that one job beats a parallel-for's scheduling cost. Otherwise use `ScheduleBurst`.
- The job safety rules are the parallel path's: the same `Begin*Access`, `EndAccess`, `Scheduled`/`Abandon` steps, the
  same access sets (all All/Any types written unless you pass a `SystemDesc`) and the same payload (inline, or a
  `TempJob` block for a large job struct; `RunBurstSingleThreaded` always uses a block, to copy the job back from).
- `chunk.ThreadIndex` is the worker's index (`[NativeSetThreadIndex]`), so `ParallelWriter.ForThread` works as in the
  parallel path. Register it like the other wrappers:
  `[assembly: RegisterGenericJobType(typeof(ChunkJob<MyChunkJob>))]`.

`com.frent.views` has the same pair over a view: `ScheduleArchetypesSingleThreaded(job[, dependsOn])` and
`RunArchetypesSingleThreaded(ref job)` run one `ArchetypeViewJob<TJob>` over every archetype in view order.

## Burst rules for your job structs

- An `IChunkJob`, `IForEach<...>` or `IForEachWithEntity<...>` struct must be `unmanaged`: no class, array, string or
  delegate fields. The wrappers require it, and Burst cannot compile anything else.
- Register every wrapper you schedule, once per assembly:

  ```csharp
  [assembly: RegisterGenericJobType(typeof(ChunkJobParallel<MyChunkJob>))]
  [assembly: RegisterGenericJobType(typeof(ForEachJob<MyForEachJob, Position, Velocity>))]
  ```

  The extension methods are generic, so Burst cannot see which wrapper types you use. Without the attribute the job
  runs as managed code without an error, and an IL2CPP player may lack the job's code.
- Read `ComponentType<T>.Value` on the main thread and store the result in a field of your job. Inside `Execute` use
  only that field: call `chunk.GetComponents<T>(type)`, and the `ParallelWriter` overloads that take a `ComponentType`.
  The `ParallelWriter` overloads without a `ComponentType` read a static that Burst cannot read.
- Use `chunkIndexInQuery` as the `sortKey` of every `ParallelWriter` call. Playback is then the same whatever the number
  of workers.
- In a job, only read and write component data and record commands. Structural changes (`CreateEntity`,
  `AddComponent`, `DestroyEntity` on the world) happen on the main thread, after the jobs that touch the world are
  complete.
- Exceptions thrown in `Execute` must have constant messages.
- Do not schedule two jobs that write the same component without chaining them with `dependsOn`. In the Editor the job
  debugger reports it at the second schedule (see Safety); in a player nothing does.
- A wrapper copies your job struct once per chunk. Fields you change in `Execute` do not carry over to other chunks
  and are not visible after the job.
- Your job struct and the query travel inside the wrapper struct when your job struct is at most 224 bytes
  (`JobPayload.FitsInline<TJob>()`): nothing is allocated and no extra job runs. A larger job struct goes to one
  `TempJob` block that a small job frees after yours; then complete the handle within 4 frames, for example with
  `CompleteAtSyncPoint`, or Unity reports a `TempJob` leak.
- `ScheduleForEach` hands the columns to the row loop as `[NoAlias]` pointers, so its type arguments must be distinct
  (it throws otherwise), and your `Execute` must not reach those columns through another pointer as well (for example a
  `ComponentLookup` of one of its types).
- Your job struct may hold a `ComponentLookup<T>` or a `ParallelWriter` when it runs through these wrappers. It may not
  when you write your own Unity `IJob` around them: Unity refuses pointer fields it did not mark
  (`REQUIRED_CORE_API.md` C1).

## Performance

Measured by the owner in a Unity 7 Editor and an IL2CPP player with Burst on, before the changes below, at 1M entities
with a 12-byte `Position` and a 12-byte `Velocity`, one thread, in ns per entity: `ScheduleBurst` and `ScheduleForEach`
over chunk jobs 1.83 to 1.87, `com.frent.views`' `ViewForEachJob` (16,384-row batches) 0.48; the same chunk jobs over a
world on `NativeAllocator.Default` (2 MiB huge-page slabs) 1.39 to 1.49, on `FrentUnityAllocator` 1.82 to 1.87; a
single `CreateEntity` 32 ns under IL2CPP against 13 ns on .NET.

What 0.2 changes:

- Batches. 0.1 scheduled one parallel-for index per 16 KiB chunk with `innerloopBatchCount` 1: about 1,700 work items at
  1M such entities. Now each index is a batch of consecutive chunks, about `FrentJobBatching.BatchesPerWorker` (default
  4) batches per job thread (`JobsUtility.JobWorkerCount + 1`), so 4 batches on one thread and 68 with 16 workers. Your
  job still runs once per chunk, with its own copy and its own `chunkIndexInQuery`, so command buffer sort keys and
  playback are unchanged. `FrentJobBatching.ChunksPerBatch = n` fixes the batch size for every schedule (1 is 0.1's
  behaviour); raise `BatchesPerWorker` when chunks cost very different amounts of work.
- No allocation per schedule. The query copy and your job struct travel inside the wrapper struct (`JobPayload`, 256
  bytes inline) when your job struct is at most 224 bytes, so a schedule no longer mallocs a `TempJob` block or schedules
  a second job that frees it, and the handle you get back is the work's own. Larger job structs keep the block and its
  free job. The safety steps (`EndAccess`, `Scheduled`, `Abandon`) and their `AtomicSafetyHandle`s are unchanged.
- ForEach row loops. Chunks with no rows are skipped (no job copy, no change-version bump), the column pointers reach
  the row loop as `[NoAlias]` parameters, so Burst needs no runtime overlap check before it vectorizes, and the schedule
  refuses repeated type arguments, which would make that promise false. The per-chunk lookups (`GetChunk`, one
  `GetComponents` and one `MarkChanged` per column) stay per chunk: they are a few loads from the archetype that is
  already in L1, against hundreds of rows per chunk, and amortizing them needs core API the glue does not have.
- Huge pages. `FrentUnityAllocator(FrentHugePages)` and `FrentWorldBehaviour`'s Huge Pages field: with `On`, every
  request aligned to 2 MiB (the core's 2 MiB chunk slabs, and its entity table and free stack once they reach 2 MiB)
  goes to `NativeAllocator.Default`, which returns 2 MiB-aligned memory and on Linux advises it with
  `madvise(MADV_HUGEPAGE)`; everything else, including all command buffer growth inside jobs, stays on
  `UnsafeUtility.Malloc(Persistent)`. `Auto` (the default) is `On` in the Linux Editor and Linux players and `Off`
  elsewhere (no `madvise` on Windows, macOS, Android or consoles). These blocks are counted in
  `NativeAllocator.DefaultLiveBytes`, not in Unity's memory profiler. `Off` is 0.1's behaviour.
- `CreateEntity<T1..T4>` reads each `ComponentType<T>.Value` once. IL2CPP checks class initialization on every read of a
  generic class's static (and looks the class up at run time with full generic sharing); 0.1 read each twice.

Measured here on .NET 8 (a 4-core Linux VM with THP in `madvise` mode, the Smoke fakes, which run every job inline on
the calling thread, RyuJIT and not Burst; a throwaway bench, not committed):

| What, ns per entity | before | after |
|---|---|---|
| `ScheduleForEach` over 1M Position+Velocity (0.1 against 0.2, tiered JIT off) | 1.51 to 1.61 | 1.55 batched, 1.55 to 1.57 one chunk per batch |
| `ScheduleBurst`, same | 1.63 to 1.70 | 1.60 to 1.70 |
| 1M `CreateEntity<P,V>` into a new `FrentUnityAllocator` world (`Off`, 0.1's allocator, against `On`) | 36 to 37 | 28.5 to 29 |
| `ScheduleForEach` over that world (`Off` against `On`) | 1.62 to 1.64 | 1.58 |
| `CreateEntity<P,V>` into a reused `NativeAllocator.Default` world (0.1 against 0.2 core) | 22 to 24 | 23 to 24 |

The bulk loop is bound by this VM's memory bandwidth and RyuJIT does not vectorize it, so batching and `[NoAlias]` show
no change here; the fakes have no work-stealing scheduler, so what batching and the missing `TempJob` block save per
work item and per schedule cannot be seen either. `madvise` was confirmed with `strace` (one
`madvise(..., 2097152, MADV_HUGEPAGE) = 0` per slab with `On`, none with `Off`).

Measure again in Unity (Editor with Burst, and an IL2CPP player; the numbers above cannot stand in for them):

1. `ScheduleForEach` and `ScheduleBurst` at 1M Position+Velocity on 1 thread and on all workers, with
   `FrentJobBatching.ChunksPerBatch` 1 (0.1) and 0 (default), and `BatchesPerWorker` 1, 4 and 16; compare with
   `ViewForEachJob`.
2. The same with `FrentHugePages.Off` and `On` (Linux), and on Windows or macOS that `Auto` leaves `Off`.
3. The cost of one schedule plus `Complete` on a small query (a few chunks), 0.1 against 0.2, in the Profiler's timeline:
   no `FreeJobBlockJob` should appear for a job struct of 224 bytes or less.
4. Burst Inspector for `ForEachJob<…, Position, Velocity>.Execute`: the row loop vectorized, with no runtime overlap
   check between the two columns.
5. `CreateEntity<Position, Velocity>` per call under IL2CPP (0.1: 32 ns), with "IL2CPP Code Generation" set to Faster
   runtime and to Faster (smaller) builds.
6. In an IL2CPP Linux player, that `madvise` succeeds (`strace -f -e trace=madvise`), since the 2 MiB alignment alone
   helps only where THP is `always`.

## Safety

With `ENABLE_UNITY_COLLECTIONS_CHECKS` (the Editor, with Jobs > Burst > Safety Checks on), `FrentJobSafety` hooks
Frent.Native worlds into Unity's job safety system:

- Per world, created lazily: one `AtomicSafetyHandle` per component type, one structural handle, one exclusive handle.
  Worlds are told apart by `world.EmptyArchetype` (REQUIRED_CORE_API.md D4).
- Every wrapper job carries a `FrentJobSafetySlots` field: `[NativeContainer]` tokens that Unity's job reflection
  registers. Every job reads the structural handle; a non-exclusive job reads the exclusive handle; each component type
  it reads is a `[ReadOnly]` token, each type it writes a writable token. Unity then refuses, at `Schedule`, a job that
  writes a type another scheduled, not completed job of the same world reads or writes (or reads a type another writes)
  unless that job is in its `dependsOn`. The message names the job, the component type and the slot, for example
  "... writes to the Position ForEachJob`3.Safety.Write0".
- Access sets: a ForEach writes the types it passes by ref and reads its query's other All/Any types. A chunk job
  (`ScheduleBurst`, `RunBurst`) writes every All/Any type of its query unless you pass a `SystemDesc` with what it really
  touches; do that for read-only jobs, or Unity reports false conflicts between readers. Types reached through a
  `ComponentLookup<T>` are invisible to the query: declare them (`additionalAccess` on the ForEach overloads). More than
  16 read types or 8 written types, or `Exclusive()`, make the job exclusive: it conflicts with every job of the world.
- Structural changes: `FrentJobSafety.CheckStructuralChange(world)` throws while any job of the world is scheduled and
  not completed (Unity's `CheckWriteAndThrow` on the structural handle, so the message names the job). The glue calls it
  at the sync point (so a job you scheduled but never handed to `CompleteAtSyncPoint` is reported there), in
  `FrentJobSafety.PlayBack`, in `FrentSystemGroup.Add` and `CompleteAndPlayBack`. `FrentJobSafety.DisposeWorld` throws
  instead of freeing a world a job still uses (the world leaks; a use-after-free does not happen). Call
  `CheckStructuralChange` before structural changes you make on the main thread outside `Update`.
- What it cannot see: a structural change made directly on the core (`world.CreateEntity`, `AddComponent`,
  `commands.Playback`, ...) while a job runs, because the core calls nobody (D1 asks for a hook). Best effort until then:
  each schedule and check compares the world's entity, archetype and chunk counts with those at the last schedule while
  that job has not finished, and throws if they changed. It misses changes that keep all four counts, and changes made
  after the job finished but before it was completed.
- Main-thread reads and writes of component data while a job runs are not intercepted either (the core's
  `GetComponent` knows nothing of Unity). `FrentJobSafety.CheckReadComponent/CheckWriteComponent(world, type)` do the
  check when you call them.
- Without the define (players, or Safety Checks off) every `Check*` call is compiled out, the wrappers have no safety
  fields and schedule exactly as before. `FrentJobSafety.Enabled` says which build you are in.
- Each schedule with checks on creates and releases a few spare handles (unused writable slots must not alias), and
  keeps one combined `JobHandle` per world for the best-effort check. Editor only.

Still true in every build:

- Every pointer field in the wrapper job structs carries `[NativeDisableUnsafePtrRestriction]`, which Unity requires for
  raw pointers in job structs. That attribute switches Unity's check off for that field; the safety tokens are what Unity
  checks.
- With `FRENT_NATIVE_CHECKS` (a Debug build of Frent.Native) the core still checks indices, entity liveness and
  read-only lookups inside jobs.
- `com.frent.views` (managed Frent worlds) has no safety integration yet.

## What only Unity can verify

The compile check proves that the glue, tests and sample are valid C# 9 against Unity's public API shape and against
Frent.Native's API. It does not prove any of the following, which need a Unity run:

1. Burst compiles Frent.Native's IL from the precompiled DLL (`ChunkView`, `NativeQuery.GetChunk`, `ParallelWriter`,
   `ComponentLookup<T>`, the `NativeAllocator` function pointer calls).
2. Burst accepts the generic wrappers instantiated with user types from another assembly, once registered with
   `RegisterGenericJobType`.
3. `BurstCompiler.CompileFunctionPointer` accepts the allocator delegates with `nuint` parameters, and Frent.Native's
   `delegate* unmanaged[Cdecl]` calls reach them from Burst jobs and from managed code.
4. `UnsafeUtility.Malloc` honours the alignments the core asks for: up to 64 bytes, and 2 MiB for slabs and big tables
   with `FrentHugePages.Off` (with `On` those go to `NativeAllocator.Default`).
5. Unity's job reflection accepts the wrapper structs: pointer fields marked, no nested pointer fields, `Allocator` and
   `ComponentType` fields.
6. IL2CPP and CoreCLR players: the registered generic jobs exist in the player, and the reverse P/Invoke allocator
   fallback works when Burst is off.
7. No `TempJob` leak warnings and no native leaks after Play mode ends.
8. Real performance: see "Performance" for what to measure again in the Editor and in an IL2CPP player.
9. Unity's job reflection finds the `[NativeContainer]` tokens nested in `FrentJobSafetySlots` (a struct field of the
   wrapper), honours `[ReadOnly]` and `[NativeDisableParallelForRestriction]` on them, accepts a token type that holds
   only `m_Safety`, and accepts a handle released right after `Schedule` (the spare write slots), as
   `NativeArray.Dispose(JobHandle)` does.
10. Unity reports exactly the conflicts the EditMode safety tests expect, with `InvalidOperationException`, and the
    reflection-made static safety ids name component types in its messages.
11. Burst compiles the wrappers with the safety field (checks on) and without it (checks off), and `[NativeSetThreadIndex]`
    gives indices below 128 so that `ForThread` binds.
12. The player-loop entry runs once per frame at the end of `PostLateUpdate`, also with Enter Play Mode Options (no
    domain reload), and leaves the player loop clean when the last behaviour goes.
13. Burst compiles the single-threaded `ChunkJob<TJob>` and `ArchetypeViewJob<TJob>` (`IJob`) once registered, and
    Unity's job reflection accepts `ChunkJob`'s `FrentJobSafetySlots` field on an `IJob` (writable tokens marked
    `[NativeDisableParallelForRestriction]`, which only parallel-for jobs read) and its `[NativeSetThreadIndex]` field.
14. Unity's `IJob.Run` applies the same safety checks as `Schedule` to `RunBurstSingleThreaded`, and the job struct state
    it copies back is the state Burst left in the job block.
15. `Frent.Unity/build-plugins.sh` output loads in the Editor: Unity resolves `Frent.dll`'s netstandard2.1 dependencies
    next to its own copies (see `com.frent.views/Runtime/Plugins/README.md`).
16. Unity's job reflection and Burst accept `JobPayload` in a wrapper struct: a C# fixed-size buffer
    (`fixed ulong Inline[32]`) and a marked pointer field inside a struct field, read through `fixed` in `Execute`.
17. Burst reads `FrentHugePageSlabs.Allocator` (a `SharedStatic<NativeAllocator>`) inside the allocator function pointers,
    and the call from that Burst code into `NativeAllocator.Default`'s managed reverse P/Invoke functions works in the
    Editor (Mono) and in IL2CPP and CoreCLR players, with Burst on and off.
18. `madvise` resolves in each runtime on Linux: through `"libc"` in the Editor (Mono's dllmap) and on .NET, and through
    the `"libc.so.6"` fallback where `"libc"` does not resolve (check an IL2CPP player with
    `strace -f -e trace=madvise`: expect `madvise(..., 2097152, MADV_HUGEPAGE) = 0` per slab).

`CompileCheck/build.sh smoke` runs the EditMode tests of both packages on .NET against the real core with working fakes
of the Unity API and a small model of the safety rules (`CompileCheck/Smoke/UnityFakes.cs`). It checks the glue's own logic (job blocks
freed after refused schedules, access sets, exclusive slots, no aliasing writable tokens, the systems graph and
playback). It is a model written from the documented rules, not Unity: items 9 to 12 still need the Editor.

## Verification checklist (in a Unity project)

The commands use `scripts/unity-batch.sh` from the owner's unity-cli-skill repo
(`skills/unity-cli-field-notes/scripts/unity-batch.sh`). It runs the newest installed Unity 7 editor headless and prints
`exit errorCS passed failed` for each step. Close any Editor that has the project open first.

1. Compile check without Unity (needs a .NET 8+ SDK):

   ```sh
   Frent.Unity/CompileCheck/build.sh stub    # against the DESIGN.md contract stub
   Frent.Unity/CompileCheck/build.sh real    # against a temporary copy of ../Frent.Native
   ```

   Expect `ok` on both projects with collections checks true and false, and on the two views projects, for each mode.
   Optionally `build.sh smoke` (see Compile check details).

2. Build and copy the DLL (Install step 1). Make one scratch project on the newest Unity 7 editor and point its manifest
   at the package with `file:` and `testables` (Install step 2). Do not copy the package into the project.

3. Compile:

   The log paths below assume the project folder is named `scratch` and the script's default `OUT=/tmp/unity-batch`.

   ```sh
   unity-batch.sh /abs/scratch compile
   grep -c 'error CS' /tmp/unity-batch/scratch-compile.log
   grep -h 'warning [A-Z]*[0-9]*' /tmp/unity-batch/scratch-compile.log | grep com.frent.native
   ls /abs/scratch/Library/ScriptAssemblies | grep Frent
   ```

   Expect 0 errors, no warning line from the package, and `Frent.Native.Unity.dll`, `Frent.Native.Unity.Tests.dll` and
   `Frent.Native.Unity.Tests.Editor.dll` in `Library/ScriptAssemblies`. A missing test assembly means `testables` or
   `com.unity.test-framework` is missing. Unity writes `.meta` files into the package folder now; commit them.

4. EditMode tests:

   ```sh
   unity-batch.sh /abs/scratch EditMode
   ```

   Expect `total="29" passed="29"`: 9 chunk-job tests (ForEach movement over 5000 entities, parallel destroy through a
   command buffer, every chunk index visited, empty query, every batch size visits every chunk once across archetypes,
   the default batch count, a job struct too large for the inline payload, a ForEach with a repeated type refused,
   `FrentHugePages.On` puts slabs on the default allocator and frees them), 4 single-threaded chunk-job tests (one job copy numbers
   every row, chunks in order with the state copied back, empty query, the same safety registration as the parallel
   path), 12 job-safety tests and 4 system-group tests. The 14 safety tests (12, plus one single-threaded and one
   system-group test) need Jobs > Burst > Safety Checks on; with it off they report as ignored, not passed. Then switch
   Safety Checks off and run EditMode again: expect `passed="15"` and 14 skipped, which proves the no-checks build
   schedules and runs the same jobs.

5. PlayMode tests:

   ```sh
   unity-batch.sh /abs/scratch PlayMode
   ```

   Expect `total="5" passed="5"`: the sync point plays a command buffer back at the next frame and disposes the world
   on destroy; the Burst witness, and the same witness for the single-threaded `ChunkJob`; the end-of-frame sync point (a probe that runs before `FrentWorldBehaviour.Update` sees
   the entity still alive with `StartOfNextFrame` and already destroyed with `EndOfFrame`, and the player-loop entry is
   gone after the behaviour); systems scheduled in `LateUpdate` whose command buffer applies at the sync point. The witness first runs the job managed through `RunChunks` and must read 1 (the
   negative control), then schedules it through `ChunkJobParallel` for up to 60 s of wall-clock time until it reads 0
   (Burst ran it). A cold Burst cache can fail it once; run the step again before you debug.

6. Burst problems that do not fail a compile:

   ```sh
   grep -E 'Burst is disabled for|error BC|warning BC' /tmp/unity-batch/scratch-PlayMode.log
   grep -E 'JobTempAlloc has allocations|has not been disposed|leak' /tmp/unity-batch/scratch-PlayMode.log
   ```

   Expect no lines. On Linux, `Burst is disabled for` means a job reached a BCL extern (`libSystem.Native`); find it with
   `strings Library/BurstCache/JIT/*.so | grep '#dllimport'`.

7. The samples: in the Editor, Package Manager > Frent Native for Unity > Samples > Burst Movement > Import (and Job
   Systems). Add a GameObject with Frent World and one with Burst Movement Sample, drag the first into the sample's Frent
   World field, press Play. In the Profiler's Timeline the `ForEachJob` and `ChunkJobParallel` entries must show as Burst
   jobs. Exit Play mode and check the Console for leak messages. For Job Systems, do the same with Job Systems Sample:
   the Console logs that Despawn depends on 2 systems; in the Timeline the two `ForEachJob` entries (Movement, Aging) of
   one frame overlap, `ChunkJobParallel` (Despawn) starts after both, and `FrentEndOfFrameSync` appears at the end of
   `PostLateUpdate`. The entity count (Profiler or a debugger) levels off at about spawnPerFrame x lifetime x frame rate.

8. Job safety by hand (Safety Checks on), in a scratch script in the project, each in Play mode:
   - schedule `ScheduleForEach<..., Position, ...>` twice in one `Update` without `dependsOn`: the Console shows
     `InvalidOperationException` naming `ForEachJob` and the Position type, thrown by the second schedule;
   - schedule a job and do not hand it to `CompleteAtSyncPoint`: the next sync point throws, naming the job;
   - schedule a job and call `world.CreateEntity` before completing it, then schedule another job on the world in the
     same frame: the second schedule throws the Frent "structure ... changed while jobs ... were still running" message
     (best effort: it needs the first job still running, so give it enough entities);
   - destroy the Frent World GameObject while an unregistered job runs: `DisposeWorld` throws, nothing crashes.
   Then switch Safety Checks off and repeat the first case: no exception (and a real race; do not ship that).

9. Players: build a Standalone player with IL2CPP, and on Unity 7 another with CoreCLR, from a scene that holds the
   sample. Create that scene and run the build from an editor script in the scratch project's `Assets/Editor` with
   `-executeMethod`, never by hand-writing scene files. Run each player with `-batchmode -nographics -logFile` and check
   the log for exceptions and for `ExecutionEngineException` or missing-method errors on the wrapper jobs.

10. Delete the scratch project's `Builds/` and `Library/Bee` when you are done.

## Frent World views (`com.frent.views`)

The managed Frent library keeps unmanaged component columns and entity rows in native memory, behind one native
header per archetype. `Frent.Unmanaged.NativeQueryView` (in `Frent.dll`) is a blittable handle over the headers of the
archetypes that match a `Query`, with the column index of each requested component per archetype and a split of the
rows into batches that never cross an archetype. A Burst job reads and writes the columns in place; nothing is copied.

```csharp
[assembly: RegisterGenericJobType(typeof(ViewForEachJob<Move, Position, Velocity>))]

public struct Move : IAction<Position, Velocity>          // Frent.Systems.IAction, the same functor as query.Inline
{
    public float Seconds;
    public void Run(ref Position p, ref Velocity v) { p.X += v.X * Seconds; }
}

Query movers = world.CreateQuery().With<Position>().With<Velocity>().Build();
NativeQueryView view = movers.CreateNativeView<Position, Velocity>(rowsPerBatch: 1024); // slot 0 = Position, 1 = Velocity
JobHandle handle = view.ScheduleForEach<Move, Position, Velocity>(new Move { Seconds = Time.deltaTime });
handle.Complete();          // before any structural change of the world
view.Dispose();             // main thread, after the jobs, before the world
```

Wrappers (namespace `Frent.Unmanaged.UnityBridge`):

- `ScheduleForEach<TJob, T1..T3>` / `ViewForEachJob<TJob, T1..T3>`: `IAction<T1..>` per row, one parallel-for index
  per batch of rows.
- `ScheduleForEachWithEntity<TJob, T1..T3>` / `ViewForEachWithEntityJob<...>`: `IEntityAction<T1..>`, with the row's
  `Entity`.
- `ScheduleArchetypes<TJob>`, `RunArchetypesBurst<TJob>` / `ArchetypeViewJobParallel<TJob>`: an `INativeArchetypeJob`
  once per archetype; it gets a `NativeArchetypeView` with `Count`, `GetComponents<T>(slot)`,
  `GetComponents<T>(ComponentID)`, `GetEntity(row)`.
- `ScheduleArchetypesSingleThreaded<TJob>`, `RunArchetypesSingleThreaded<TJob>(ref job)` / `ArchetypeViewJob<TJob>`:
  the same job over every archetype in view order as one `IJob`, one job copy for all archetypes (copied back by `Run`).
- `NativeEntityLookup` (`world.CreateNativeEntityLookup()`) and `NativeComponentLookup<T>`
  (`lookup.GetComponentLookup<T>()`): random access by `Entity` from a job. The lookup reads the world's live entity
  table in native memory (12 bytes per entity id): creating one is O(1), allocates nothing and stays correct across
  frames and structural changes, as long as no structural change happens while a job that uses it is running. Component
  values are read and written in place.

Rules, on top of "Burst rules for your job structs" above:

- Components in a view must be unmanaged and not sparse. Types with managed references keep managed arrays and are
  rejected; queries with sparse rules are rejected.
- A view or lookup is valid until the next structural change of the world (create, delete, add or remove a component
  or tag, anything that grows an archetype). Complete the jobs first, then change the world, then make a new view.
  Every schedule throws on the main thread when `view.IsValid()` is false; that check sees every moved buffer and
  every changed row count, not a set of changes that leaves all row counts as they were.
- Archetypes created after the view are not in it.
- Read `Component<T>.ID` and call `GetComponentLookup<T>` on the main thread; jobs use only the captured values.
- Dispose views and lookups on the main thread, before the world. Copies share one block; dispose one of them once.
- Frent's own safety (the world's structural-change lock during queries) does not see jobs, and `FrentJobSafety`
  covers Frent.Native worlds only. For views, nothing detects two jobs writing the same component or a structural
  change while a job runs.

Install: build `Frent` for netstandard2.1 and copy `Frent.dll` and its dependencies into
`com.frent.views/Runtime/Plugins` (its README.md lists them; `Frent.Unity/build-plugins.sh views` does both), then add the package as in "Install" above with
`file:.../Frent.Unity/com.frent.views` and `"testables": ["com.frent.views"]`.

Only Unity can verify, beyond the list in "What only Unity can verify": that Burst compiles the view code from
`Frent.dll` (it touches only pointers, `Entity` and constant-string throws, but `Frent.dll` is a larger assembly with
dependencies Unity must resolve), that Unity accepts Frent's netstandard2.1 dependencies next to its own copies, and the
five EditMode tests in `com.frent.views/Tests/Editor` (expect `passed="5"`).

## Compile check details

`CompileCheck/` has six .NET projects, all netstandard2.1 with `LangVersion` 9 (Unity's C# version) and
`TreatWarningsAsErrors`, plus the `Smoke` and `ViewsSmoke` runners:

- `UnityStubs`: the Unity, Burst, Collections and NUnit types the glue uses, written from their public API shape with
  empty or throwing bodies.
- `FrentNativeContractStub` (assembly name `Frent.Native`): signatures only. `Contract.cs` follows `DESIGN.md`'s public
  API (including `ChunkEntities`, `ChunkView.ThreadIndex`, `ScheduleParallelForEach`, the systems API and
  `ParallelWriter.ForThread`), and `AlreadyInCore.cs` mirrors core members the glue uses that the design document does
  not list (REQUIRED_CORE_API.md A2, A3, E2).
- `Runtime/CompileCheck.Runtime.csproj` (assembly name `Frent.Native.Unity`): compiles `com.frent.native/Runtime/**/*.cs`.
- `TestsAndSamples/CompileCheck.TestsAndSamples.csproj`: compiles the EditMode tests, PlayMode tests and both samples
  against the Runtime assembly.
- Both are built twice by `build.sh`, with `ENABLE_UNITY_COLLECTIONS_CHECKS` (as the Editor compiles them) and without
  (as a player does): `-p:UnityCollectionsChecks=true|false`.
- `Smoke/Smoke.csproj` (net8.0 console, `build.sh smoke` only): the Runtime sources and EditMode tests with working Unity
  fakes, run against a copy of the real core, with and without the define. Expect `passed 29` and `passed 15, ignored 14`,
  and 0 `UnsafeUtility` blocks left.
- `ViewsSmoke/ViewsSmoke.csproj` (net8.0 console, `build.sh smoke` only): the `com.frent.views` Runtime sources and
  EditMode tests on the same fakes and runner (linked from `Smoke/`), against the `Frent` project (net8.0). Expect
  `passed 5`.
- `ViewsRuntime/CompileCheck.ViewsRuntime.csproj` (assembly name `Frent.Views.Unity`) and
  `ViewsTests/CompileCheck.ViewsTests.csproj`: compile `com.frent.views` against the `Frent` project itself
  (netstandard2.1), in both `stub` and `real` mode.

`build.sh real` and `build.sh smoke` copy `../Frent.Native` without `bin` and `obj` to a temporary folder and build
against that copy, so the check never writes into the core's folder.

The Unity stubs follow Unity's public scripting API (signatures only): `AtomicSafetyHandle` (`Create`, `Release`,
`CheckReadAndThrow`, `CheckWriteAndThrow`, `CheckDeallocateAndThrow`, `NewStaticSafetyId<T>`, `SetStaticSafetyId`),
`NativeContainerAttribute`, `NativeSetThreadIndexAttribute`, `ReadOnlyAttribute`,
`NativeDisableParallelForRestrictionAttribute`, `UnityEngine.LowLevel.PlayerLoop`/`PlayerLoopSystem`, the
`UnityEngine.PlayerLoop` phase types, `RuntimeInitializeOnLoadMethodAttribute`. None comes from Unity package sources.
