# Frent.Unity: Frent.Native on Unity's job system with Burst

`com.frent.native` is a Unity package that runs Frent.Native, the fully unmanaged archetype ECS core in `../Frent.Native`,
on Unity's job system with Burst. It gives you:

- `ChunkJobParallel<TJob>`: an `IJobParallelFor` that runs your `IChunkJob` once per chunk of a `NativeQuery`.
- `ForEachJob<TJob, T1..T3>` and `ForEachWithEntityJob<TJob, T1..T2>`: per-row wrappers for `IForEach<...>` and
  `IForEachWithEntity<...>`. They mark the written columns changed with the world version read when you schedule.
- Extension methods on `NativeQuery`: `ScheduleBurst`, `RunBurst`, `ScheduleForEach<TJob, T1..T3>`,
  `ScheduleForEachWithEntity<TJob, T1..T2>`. Each returns a `JobHandle`, except `RunBurst`, which runs at once on the
  calling thread.
- `FrentUnityAllocator`: Burst function pointers over `UnsafeUtility.Malloc/Free(Persistent)`, passed to
  `NativeWorld.Create(int, NativeAllocator)`, so that the core never calls a .NET allocator from a job.
- `FrentWorldBehaviour`: a MonoBehaviour that owns one `NativeWorld`, runs a sync point at the start of every frame
  (complete the jobs you registered, play back and dispose the command buffers you asked it for, then
  `IncrementVersion`), and disposes the world in `OnDestroy`.

Nothing here comes from Unity's Entities, Collections or Burst package sources. The glue only calls Unity's public APIs.

## Layout

```
Frent.Unity/
  README.md                    this file
  REQUIRED_CORE_API.md         what the glue needs from Frent.Native, with exact signatures and status
  com.frent.native/            the UPM package (package root)
    package.json
    Runtime/                   Frent.Native.Unity.asmdef and the glue
    Runtime/Plugins/           put Frent.Native.dll here (see its README.md)
    Tests/Editor/              EditMode tests (asmdef Frent.Native.Unity.Tests.Editor)
    Tests/Runtime/             PlayMode tests (asmdef Frent.Native.Unity.Tests)
    Samples~/BurstMovement/    one sample, imported from the Package Manager
  com.frent.views/             a second UPM package: Burst jobs over an ordinary Frent World (see "Frent World views")
    package.json
    Runtime/                   Frent.Views.Unity.asmdef and the glue
    Runtime/Plugins/           put Frent.dll and its dependencies here (see its README.md)
    Tests/Editor/              EditMode tests (asmdef Frent.Views.Unity.Tests.Editor)
  CompileCheck/                .NET projects that compile the package without Unity (outside the package on purpose)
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
   `ScheduleForEach<MoveByVelocityThisFrame, SamplePosition, SampleVelocity>`, then schedules `DespawnOutsideRadius`
   with `ScheduleBurst`, which depends on the move and records destroys through
   `CreateCommandBufferPlayedBackAtSyncPoint().AsParallelWriter()` with `sortKey = chunkIndexInQuery`.
5. It hands the last `JobHandle` to `CompleteAtSyncPoint`. The jobs run while the frame renders; the destroys apply at
   step 3 of the next frame.
6. The sample file starts with one `[assembly: RegisterGenericJobType(...)]` line per wrapper it schedules.

To sync at another point in the frame, call `CompleteJobsAndPlayBackCommandBuffers()` yourself. Read component data
on the main thread only after it.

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
- Do not schedule two jobs that write the same component on the same entities without chaining them with
  `dependsOn`. Nothing detects that race (see Safety).
- A wrapper copies your job struct once per chunk. Fields you change in `Execute` do not carry over to other chunks
  and are not visible after the job.
- Each schedule allocates one `TempJob` block (your job struct and the query) and frees it in a small job that runs after
  yours. Complete the handle within 4 frames, for example with `CompleteAtSyncPoint`, or Unity reports a `TempJob` leak.
- Your job struct may hold a `ComponentLookup<T>` or a `ParallelWriter` when it runs through these wrappers. It may not
  when you write your own Unity `IJob` around them: Unity refuses pointer fields it did not mark
  (`REQUIRED_CORE_API.md` C1).

## Safety

Unity's `AtomicSafetyHandle` is not wired into Frent.Native in this version. In practice:

- Unity reports no race between two jobs that write the same Frent component, no read of data a running job writes, and
  no structural change while a job runs. Each of these is a data race or a use-after-free, not an exception.
- Disposing the world (or destroying `FrentWorldBehaviour`) while a job you did not register with
  `CompleteAtSyncPoint` still runs is a use-after-free.
- Every pointer field in the wrapper job structs carries `[NativeDisableUnsafePtrRestriction]`, which Unity requires for
  raw pointers in job structs. That attribute switches Unity's check off; it does not make the access safe.
- With `FRENT_NATIVE_CHECKS` (a Debug build of Frent.Native) the core still checks indices, entity liveness and
  read-only lookups inside jobs.

## What only Unity can verify

The compile check proves that the glue, tests and sample are valid C# 9 against Unity's public API shape and against
Frent.Native's API. It does not prove any of the following, which need a Unity run:

1. Burst compiles Frent.Native's IL from the precompiled DLL (`ChunkView`, `NativeQuery.GetChunk`, `ParallelWriter`,
   `ComponentLookup<T>`, the `NativeAllocator` function pointer calls).
2. Burst accepts the generic wrappers instantiated with user types from another assembly, once registered with
   `RegisterGenericJobType`.
3. `BurstCompiler.CompileFunctionPointer` accepts the allocator delegates with `nuint` parameters, and Frent.Native's
   `delegate* unmanaged[Cdecl]` calls reach them from Burst jobs and from managed code.
4. `UnsafeUtility.Malloc` honours the alignments the core asks for (up to 64 bytes).
5. Unity's job reflection accepts the wrapper structs: pointer fields marked, no nested pointer fields, `Allocator` and
   `ComponentType` fields.
6. IL2CPP and CoreCLR players: the registered generic jobs exist in the player, and the reverse P/Invoke allocator
   fallback works when Burst is off.
7. No `TempJob` leak warnings and no native leaks after Play mode ends.
8. Real performance: the per-chunk job copy, `innerloopBatchCount` 1 (one 16 KiB chunk per work item) and the per-schedule
   `TempJob` block are the right trade-offs.

## Verification checklist (in a Unity project)

The commands use `scripts/unity-batch.sh` from the owner's unity-cli-skill repo
(`skills/unity-cli-field-notes/scripts/unity-batch.sh`). It runs the newest installed Unity 7 editor headless and prints
`exit errorCS passed failed` for each step. Close any Editor that has the project open first.

1. Compile check without Unity (needs a .NET 8+ SDK):

   ```sh
   Frent.Unity/CompileCheck/build.sh stub    # against the DESIGN.md contract stub
   Frent.Unity/CompileCheck/build.sh real    # against a temporary copy of ../Frent.Native
   ```

   Expect `ok` on both projects for each mode.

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

   Expect `total="4" passed="4"`: ForEach movement over 5000 entities, parallel destroy through a command buffer,
   every chunk index visited, empty query.

5. PlayMode tests:

   ```sh
   unity-batch.sh /abs/scratch PlayMode
   ```

   Expect `total="2" passed="2"`: the sync point plays a command buffer back at the next frame and disposes the world
   on destroy, and the Burst witness. The witness first runs the job managed through `RunChunks` and must read 1 (the
   negative control), then schedules it through `ChunkJobParallel` for up to 60 s of wall-clock time until it reads 0
   (Burst ran it). A cold Burst cache can fail it once; run the step again before you debug.

6. Burst problems that do not fail a compile:

   ```sh
   grep -E 'Burst is disabled for|error BC|warning BC' /tmp/unity-batch/scratch-PlayMode.log
   grep -E 'JobTempAlloc has allocations|has not been disposed|leak' /tmp/unity-batch/scratch-PlayMode.log
   ```

   Expect no lines. On Linux, `Burst is disabled for` means a job reached a BCL extern (`libSystem.Native`); find it with
   `strings Library/BurstCache/JIT/*.so | grep '#dllimport'`.

7. The sample: in the Editor, Package Manager > Frent Native for Unity > Samples > Burst Movement > Import. Add a
   GameObject with Frent World and one with Burst Movement Sample, drag the first into the sample's Frent World field,
   press Play. In the Profiler's Timeline the `ForEachJob` and `ChunkJobParallel` entries must show as Burst jobs.
   Exit Play mode and check the Console for leak messages.

8. Players: build a Standalone player with IL2CPP, and on Unity 7 another with CoreCLR, from a scene that holds the
   sample. Create that scene and run the build from an editor script in the scratch project's `Assets/Editor` with
   `-executeMethod`, never by hand-writing scene files. Run each player with `-batchmode -nographics -logFile` and check
   the log for exceptions and for `ExecutionEngineException` or missing-method errors on the wrapper jobs.

9. Delete the scratch project's `Builds/` and `Library/Bee` when you are done.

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
- `NativeEntityLookup` (`world.CreateNativeEntityLookup()`) and `NativeComponentLookup<T>`
  (`lookup.GetComponentLookup<T>()`): random access by `Entity` from a job. The lookup is a main-thread snapshot of the
  entity table (12 bytes per entity id); component values are still read in place.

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
- Frent's own safety (the world's structural-change lock during queries) does not see jobs. Nothing detects two jobs
  writing the same component or a structural change while a job runs.

Install: build `Frent` for netstandard2.1 and copy `Frent.dll` and its dependencies into
`com.frent.views/Runtime/Plugins` (its README.md lists them), then add the package as in "Install" above with
`file:.../Frent.Unity/com.frent.views` and `"testables": ["com.frent.views"]`.

Only Unity can verify, beyond the list in "What only Unity can verify": that Burst compiles the view code from
`Frent.dll` (it touches only pointers, `Entity` and constant-string throws, but `Frent.dll` is a larger assembly with
dependencies Unity must resolve), that Unity accepts Frent's netstandard2.1 dependencies next to its own copies, and the
four EditMode tests in `com.frent.views/Tests/Editor` (expect `passed="4"`).

## Compile check details

`CompileCheck/` has six .NET projects, all netstandard2.1 with `LangVersion` 9 (Unity's C# version) and
`TreatWarningsAsErrors`:

- `UnityStubs`: the Unity, Burst, Collections and NUnit types the glue uses, written from their public API shape with
  empty or throwing bodies.
- `FrentNativeContractStub` (assembly name `Frent.Native`): signatures only. `Contract.cs` follows `DESIGN.md`,
  `AlreadyInCore.cs` mirrors core members that are not in the design document, and `ProposedApi.cs` holds the members
  `REQUIRED_CORE_API.md` asked for before the core added them.
- `Runtime/CompileCheck.Runtime.csproj` (assembly name `Frent.Native.Unity`): compiles `com.frent.native/Runtime/**/*.cs`.
- `TestsAndSamples/CompileCheck.TestsAndSamples.csproj`: compiles the EditMode tests, PlayMode tests and the sample
  against the Runtime assembly.
- `ViewsRuntime/CompileCheck.ViewsRuntime.csproj` (assembly name `Frent.Views.Unity`) and
  `ViewsTests/CompileCheck.ViewsTests.csproj`: compile `com.frent.views` against the `Frent` project itself
  (netstandard2.1), in both `stub` and `real` mode.

`build.sh real` copies `../Frent.Native` without `bin` and `obj` to a temporary folder and builds against that copy, so
the check never writes into the core's folder.
