# Unity

<!-- on-this-page -->
**On this page:**

- [The pieces](#the-pieces)
- [A world in a scene](#a-world-in-a-scene)
- [Scheduling jobs by hand](#scheduling-jobs-by-hand)
- [Single-threaded chunk jobs](#single-threaded-chunk-jobs)
- [Systems](#systems)
- [Rules for job structs under Burst](#rules-for-job-structs-under-burst)
- [Job safety in the Editor](#job-safety-in-the-editor)
- [Work items](#work-items)
- [Memory](#memory)
- [The IJobEntity generator in Unity](#the-ijobentity-generator-in-unity)
- [What still needs a Unity run](#what-still-needs-a-unity-run)
- [Managed Frent in Unity](#managed-frent-in-unity)
<!-- /on-this-page -->

`com.frent.native` runs Frent.Native on Unity's job system with Burst. Your jobs are the same `IChunkJob` and
`IForEach<...>` structs as on .NET; the package wraps them in Unity jobs, chains them with Unity `JobHandle`s and hooks
Frent.Native worlds into the Editor's job safety checks. Everything is in the namespace `Frent.Native.UnityBridge`.

[Installation](installation.md#unity) has the install steps. The package ships two samples that the Package Manager
imports (Frent Native for Unity > Samples): Burst Movement and Job Systems.

> **Status.** Verified in Unity `7000.0.0b2` Linux CoreCLR Editor alongside `com.unity.entities` `7.0.0` (`0` errors,
> `0` warnings, `0` `CS0433`, `29/29` EditMode, `5/5` PlayMode including `[BurstDiscard]` witnesses, offline `bcl.dll`
> AVX2/Strict/High `exit=0`, and `--burst-disable-compilation` negative control). Windows, ARM64, and IL2CPP standalone
> player builds, `com.frent.views`, and importing `Frent.Native.Generator` as a `RoslynAnalyzer` in Unity still need
> verification. See [What still needs a Unity run](#what-still-needs-a-unity-run) and [The Unity Way](unity-entities.md).

## The pieces

| Type | What it does |
|---|---|
| `FrentWorldBehaviour` | a MonoBehaviour that owns one `NativeWorld` and its systems, and runs a sync point once per frame |
| `ScheduleBurst`, `RunBurst` | run an `IChunkJob` once per chunk of a query, as a parallel Unity job |
| `ScheduleBurstSingleThreaded`, `RunBurstSingleThreaded` | run one copy of an `IChunkJob` over every chunk in order, as one Unity job |
| `ScheduleForEach`, `ScheduleForEachWithEntity` | run an `IForEach<...>` (up to three types) or `IForEachWithEntity<...>` (up to two) per entity and mark the written columns changed |
| `FrentSystemGroup`, `IFrentJobSystem` | systems that schedule Unity jobs, ordered by their declared reads and writes |
| `FrentJobSafety` | Editor checks for jobs that race on a component, and for structural changes while jobs run |
| `FrentUnityAllocator` | a `NativeAllocator` over Unity's allocator, so the world never calls a .NET allocator from a job |
| `FrentJobBatching` | how many chunks each parallel work item covers |
| `FrentHugePages` | whether chunk memory comes from 2 MiB huge pages (`Auto`, `On`, `Off`) |
| `ChunkJobParallel<T>`, `ChunkJob<T>`, `ForEachJob<...>`, `ForEachWithEntityJob<...>` | the Unity job wrappers the extension methods schedule; you name them only to register them |

## A world in a scene

Add **Frent > Frent World** (`FrentWorldBehaviour`) to a GameObject. In `Awake` it creates a world with a
`FrentUnityAllocator`. Other scripts reach the world through `frentWorld.World`, which returns it by `ref`.

Each frame goes like this:

| When | What happens |
|---|---|
| `FrentWorldBehaviour.Update` (execution order -10000, before your scripts) | the sync point if it is still pending, then `world.IncrementVersion()` |
| your scripts' `Update` | main-thread work: create, destroy, read, schedule jobs and hand them to `CompleteAtSyncPoint` |
| `FrentWorldBehaviour.LateUpdate` | `Systems.Update`: every system schedules its jobs |
| end of `PostLateUpdate`, with `SyncPoint = EndOfFrame` | the sync point: complete the jobs, play back the systems' buffers, then the behaviour's own |
| next frame's `Update`, with `SyncPoint = StartOfNextFrame` (the default) | the same sync point one frame later, so jobs overlap rendering |

`EndOfFrame` adds one step to the end of Unity's `PostLateUpdate` phase (`FrentPlayerLoop`) while at least one behaviour
uses it. A switch to `EndOfFrame` during a frame takes effect from the next frame.

To sync at another moment, call `frentWorld.CompleteJobsAndPlayBackCommandBuffers()` yourself. Read component data on
the main thread only after a sync point.

## Scheduling jobs by hand

Every wrapper type you schedule needs one `RegisterGenericJobType` line in the assembly. The extension methods are
generic, so Burst cannot find the wrappers by itself. Without the line the job runs as managed code without an error,
and an IL2CPP player may not contain it.

<!-- snippet: ../UnitySamples/Movement.cs#usings -->
```csharp
using Frent.Native;
using Frent.Native.UnityBridge;
using Unity.Jobs;
using UnityEngine;
```

<!-- snippet: ../UnitySamples/Movement.cs#register -->
```csharp
// One line per wrapper type you schedule, once per assembly. Without it the job runs as managed code
// and an IL2CPP player may lack its code.
[assembly: RegisterGenericJobType(typeof(ForEachJob<Drift, Position, Velocity>))]
[assembly: RegisterGenericJobType(typeof(ChunkJobParallel<DespawnFar>))]
[assembly: RegisterGenericJobType(typeof(ChunkJob<SumX>))]
```

<!-- snippet: ../UnitySamples/Movement.cs#jobs -->
```csharp
public struct Position { public float X, Y; }
public struct Velocity { public float X, Y; }

public struct Drift : IForEach<Position, Velocity>
{
    public float DeltaTime;

    public void Execute(ref Position p, ref Velocity v)
    {
        p.X += v.X * DeltaTime;
        p.Y += v.Y * DeltaTime;
    }
}

public unsafe struct DespawnFar : IChunkJob
{
    public float Radius;
    public ComponentType PositionType;                     // read on the main thread
    public EntityCommandBuffer.ParallelWriter Commands;

    public void Execute(in ChunkView chunk, int chunkIndexInQuery)
    {
        Position* p = chunk.GetComponents<Position>(PositionType);
        EntityCommandBuffer.ParallelWriter w = Commands.ForThread(chunk.ThreadIndex);
        for (int row = 0; row < chunk.Count; row++)
            if (p[row].X * p[row].X + p[row].Y * p[row].Y > Radius * Radius)
                w.DestroyEntity(chunkIndexInQuery, chunk.Entities[row]);   // sort key: the chunk index
    }
}
```

<!-- snippet: ../UnitySamples/Movement.cs#behaviour -->
```csharp
public sealed class Mover : MonoBehaviour
{
    [SerializeField] public FrentWorldBehaviour frentWorld;   // assigned in the Inspector
    NativeQuery movers;
    SystemDesc despawnReads;

    void Start()
    {
        ref NativeWorld world = ref frentWorld.World;
        for (int i = 0; i < 10000; i++)
            world.CreateEntity(new Position(), new Velocity { X = 1 + i % 7, Y = 1 });
        movers = world.Query().With<Position>().With<Velocity>().Build();
        despawnReads = default(SystemDesc).Read<Position>();   // the despawn job only reads Position
    }

    void Update()
    {
        ref NativeWorld world = ref frentWorld.World;
        JobHandle moved = movers.ScheduleForEach<Drift, Position, Velocity>(
            new Drift { DeltaTime = Time.deltaTime }, world);
        JobHandle despawned = movers.ScheduleBurst(new DespawnFar
        {
            Radius = 500,
            PositionType = ComponentType<Position>.Value,
            Commands = frentWorld.CreateCommandBufferPlayedBackAtSyncPoint().AsParallelWriter(),
        }, world, despawnReads, moved);
        frentWorld.CompleteAtSyncPoint(despawned);   // completed and played back at the sync point
    }
}
```

- Every call takes the query's world (`in NativeWorld`) and an optional `dependsOn` handle, and returns a Unity
  `JobHandle`, except `RunBurst`, which runs at once on the calling thread.
- A chunk job counts as writing every type of its query unless you pass a `SystemDesc` that says what it really
  touches. Pass one for jobs that only read, or the safety checks report false conflicts between readers.
- A ForEach job writes the types it passes by `ref` and reads the query's other types. Types it reaches through a
  `ComponentLookup<T>` go in the `additionalAccess` argument.
- Hand the last handle to `CompleteAtSyncPoint`, and record structural changes into a buffer from
  `CreateCommandBufferPlayedBackAtSyncPoint()`. Both are dealt with at the sync point.
- `chunk.ThreadIndex` is Unity's worker index, so `ParallelWriter.ForThread(chunk.ThreadIndex)` works.

## Single-threaded chunk jobs

`ScheduleBurstSingleThreaded` and `RunBurstSingleThreaded` run one copy of your `IChunkJob` over every chunk of the
query, in `chunkIndexInQuery` order, on one thread. `RunBurstSingleThreaded(ref job, ...)` copies the job's final state
back, so a chunk job can count, sum or search across the whole query:

<!-- snippet: ../UnitySamples/Movement.cs#single-threaded -->
```csharp
public unsafe struct SumX : IChunkJob
{
    public ComponentType PositionType;
    public float Sum;   // carried from chunk to chunk: one copy of the job sees every chunk in order

    public void Execute(in ChunkView chunk, int chunkIndexInQuery)
    {
        Position* p = chunk.GetComponents<Position>(PositionType);
        for (int row = 0; row < chunk.Count; row++)
            Sum += p[row].X;
    }
}
```

<!-- snippet: ../UnitySamples/UnitySampleTests.cs#single-threaded-use -->
```csharp
var sum = new SumX { PositionType = ComponentType<Position>.Value };
positions.RunBurstSingleThreaded(ref sum, world, default(SystemDesc).Read<Position>());
// sum.Sum now holds the total: Run copies the job's final state back.
```

Use it when chunks must be seen in order, when the job carries state from chunk to chunk, or when the query is small.
Register it like the others: `[assembly: RegisterGenericJobType(typeof(ChunkJob<SumX>))]`. An empty query schedules
nothing and leaves the job unchanged.

## Systems

An `IFrentJobSystem` is a struct with `OnCreate`, `OnUpdate` and `OnDestroy`. `OnUpdate` schedules jobs and returns the
last handle. You register it with a `SystemDesc` of what it reads and writes:

<!-- snippet: ../UnitySamples/Systems.cs#systems -->
```csharp
public struct MoveSystem : IFrentJobSystem
{
    NativeQuery movers;
    // A ForEach writes every type it passes by ref, so declare both as writes.
    public static SystemDesc Access => default(SystemDesc).Write<Position>().Write<Velocity>();

    public void OnCreate(ref FrentSystemContext c) => movers = c.World.Query().With<Position>().With<Velocity>().Build();

    public JobHandle OnUpdate(ref FrentSystemContext c)
        => movers.ScheduleForEach<Drift, Position, Velocity>(new Drift { DeltaTime = c.DeltaTime }, c.World, c.Dependency);

    public void OnDestroy(ref FrentSystemContext c) { }
}

public struct AgeSystem : IFrentJobSystem
{
    NativeQuery aging;
    public static SystemDesc Access => default(SystemDesc).Write<Lifetime>();

    public void OnCreate(ref FrentSystemContext c) => aging = c.World.Query().With<Lifetime>().Build();

    public JobHandle OnUpdate(ref FrentSystemContext c)
        => aging.ScheduleForEach<CountDown, Lifetime>(new CountDown { DeltaTime = c.DeltaTime }, c.World, c.Dependency);

    public void OnDestroy(ref FrentSystemContext c) { }
}

public struct DespawnSystem : IFrentJobSystem
{
    NativeQuery expiring;
    ComponentType lifetimeType;
    public static SystemDesc Access => default(SystemDesc).Read<Position>().Read<Lifetime>();

    public void OnCreate(ref FrentSystemContext c)
    {
        expiring = c.World.Query().With<Position>().With<Lifetime>().Build();
        lifetimeType = ComponentType<Lifetime>.Value;
    }

    public JobHandle OnUpdate(ref FrentSystemContext c)
        => expiring.ScheduleBurst(new DestroyExpired
        {
            LifetimeType = lifetimeType,
            Commands = c.CommandBuffer.AsParallelWriter(),   // played back at the sync point
        }, c.World, c.Access, c.Dependency);                 // c.Access: the safety checks see the same access

    public void OnDestroy(ref FrentSystemContext c) { }
}
```

<!-- snippet: ../UnitySamples/Systems.cs#register-systems -->
```csharp
public sealed class GameSystems : MonoBehaviour
{
    [SerializeField] public FrentWorldBehaviour frentWorld;

    void Start()
    {
        FrentSystemGroup systems = frentWorld.Systems;
        systems.Add(new MoveSystem(), MoveSystem.Access);
        systems.Add(new AgeSystem(), AgeSystem.Access);         // independent of MoveSystem: runs beside it
        systems.Add(new DespawnSystem(), DespawnSystem.Access); // reads what both write: runs after both
    }
}
```

- The order comes from Frent.Native's [system graph](systems.md): two systems conflict when either is exclusive or one
  writes a type the other reads or writes. A conflicting pair runs in registration order; everything else at the same
  time. Here `MoveSystem` and `AgeSystem` run side by side, and `DespawnSystem` waits for both.
  `Systems.GetDependencies(id)` shows the edges, and `SystemDesc.After(id)` adds one.
- `OnUpdate` runs on the main thread, in registration order, from `FrentWorldBehaviour.LateUpdate`.
- `FrentSystemContext` holds `World`, `System`, `Access`, `Dependency` (the handles of the systems this one waits for,
  plus the jobs handed to `CompleteAtSyncPoint` so far), `CommandBuffer`, `DeltaTime` and `LastSystemVersion`.
- `CommandBuffer` is the system's own buffer. The sync point plays every system's buffer back in registration order,
  after every job, then the behaviour's own buffers.
- Pass `c.Access` to `ScheduleBurst` so the safety checks see the same access as the graph.
- An exclusive system (`default(SystemDesc).Exclusive()`) is a sync point inside the frame: the group completes every
  earlier system's jobs before its `OnUpdate`, which may then change the world's structure.

### Without a `FrentWorldBehaviour`

<!-- snippet: ../UnitySamples/UnitySampleTests.cs#group-by-hand -->
```csharp
var allocator = new FrentUnityAllocator();               // keep it alive as long as the world
NativeWorld world = allocator.CreateWorld(1024);
var systems = new FrentSystemGroup(world);
systems.Add(new MoveSystem(), MoveSystem.Access);
world.CreateEntity(new Position(), new Velocity { X = 60 });

for (int frame = 0; frame < 3; frame++)
{
    systems.Update(1f / 60f);            // every system schedules its jobs
    systems.CompleteAndPlayBack();       // before the next Update, or it throws
    world.IncrementVersion();
}

systems.Dispose();                       // before the world
FrentJobSafety.DisposeWorld(ref world);  // throws instead of freeing a world a job still uses
```

Call `Update(deltaTime, inputDependency)` once, then `CompleteAndPlayBack()` before the next `Update`, and `Dispose()`
the group before the world.

## Rules for job structs under Burst

- A job struct must be `unmanaged`: no class, array, string or delegate fields.
- Register every wrapper you schedule with `RegisterGenericJobType`, once per assembly.
- Read `ComponentType<T>.Value` on the main thread and keep it in a field. In `Execute`, use only that field, with
  `chunk.GetComponents<T>(type)` and the `ParallelWriter` overloads that take a `ComponentType`.
- Use `chunkIndexInQuery` as the sort key of every `ParallelWriter` call, so playback does not depend on the number of
  workers.
- In a job, only read and write component data and record commands. Structural changes happen on the main thread,
  after the jobs that touch the world are complete.
- Exceptions thrown in `Execute` must have constant messages.
- A wrapper copies your job struct once per chunk. Fields changed in `Execute` do not carry over to other chunks and are
  not visible after the job (the single-threaded wrapper is the exception).
- A job struct of at most 224 bytes (`JobPayload.FitsInline<TJob>()`) travels inside the wrapper, so a schedule
  allocates nothing. A larger one goes into a `TempJob` block that a small job frees after yours; then complete the
  handle within four frames, for example with `CompleteAtSyncPoint`, or Unity reports a `TempJob` leak.
  `RunBurstSingleThreaded` always uses a block.
- The type arguments of `ScheduleForEach` must be distinct (it throws otherwise), and `Execute` must not reach those
  columns another way, for example through a `ComponentLookup` of one of them: the columns are passed as `[NoAlias]`
  pointers so that Burst can vectorize the row loop.
- A job struct may hold a `ComponentLookup<T>` or a `ParallelWriter` when it runs through these wrappers, but not inside
  your own Unity `IJob`: Unity refuses pointer fields it did not mark.

## Job safety in the Editor

With `ENABLE_UNITY_COLLECTIONS_CHECKS` (the Editor, with Jobs > Burst > Safety Checks on), `FrentJobSafety` gives each
world one safety handle per component type, plus one for structural changes. Every wrapper job carries tokens for the
types it reads and writes, so Unity refuses, at `Schedule`, a job that would race with another job of the same world it
does not depend on. The message names the job, the component type and the slot.

<!-- snippet: ../UnitySamples/UnitySampleTests.cs#structural-check -->
```csharp
JobHandle moving = movers.ScheduleForEach<Drift, Position, Velocity>(new Drift { DeltaTime = 1 }, world);

if (FrentJobSafety.Enabled)   // the Editor with safety checks on
    Assert.Catch<InvalidOperationException>(() => FrentJobSafety.CheckStructuralChange(world));

moving.Complete();
FrentJobSafety.CheckStructuralChange(world);   // fine now
world.CreateEntity(new Position());
```

- A job with more than 16 read types or 8 written types, or an exclusive one, conflicts with every job of the world.
- `FrentJobSafety.CheckStructuralChange(world)` throws while any job of the world is scheduled and not completed. The
  package calls it at the sync point, in `FrentJobSafety.PlayBack`, in `FrentSystemGroup.Add` and in
  `CompleteAndPlayBack`. Call it yourself before structural changes you make on the main thread outside `Update`.
- `FrentJobSafety.DisposeWorld(ref world)` throws instead of freeing a world a job still uses.
- A structural change made directly on the world while a job runs is caught only as a best effort: the check compares
  the world's entity, archetype and chunk counts with those when the job was scheduled.
- Main-thread reads and writes of component data while a job runs are not intercepted. Call
  `FrentJobSafety.CheckReadComponent` or `CheckWriteComponent` when you want the check.
- Without the define (players, or Safety Checks off) every check is compiled out, and the wrappers carry no safety
  fields. `FrentJobSafety.Enabled` tells you which build you are in.

A Debug build of `Frent.Native.dll` (`CONFIG=Debug` in `build-plugins.sh`) still adds the core's index, liveness and
read-only lookup checks inside jobs.

## Work items

The parallel wrappers run one batch of consecutive chunks per parallel-for index, about
`FrentJobBatching.BatchesPerWorker` (default 4) batches per job thread. Your job still runs once per chunk, with its own
copy and its own `chunkIndexInQuery`, so sort keys and playback do not depend on the batch size. Set
`FrentJobBatching.ChunksPerBatch` to fix the batch size for every schedule (1 is one chunk per work item), or raise
`BatchesPerWorker` when chunks cost very different amounts of work.

## Memory

`FrentUnityAllocator` passes two Burst function pointers over `UnsafeUtility.Malloc` and `UnsafeUtility.Free`
(`Allocator.Persistent`) to the world. Keep the allocator object alive as long as the world. `FrentWorldBehaviour` does
this for you.

`new FrentUnityAllocator(FrentHugePages.On)`, or the Huge Pages field of `FrentWorldBehaviour`, sends every request
aligned to 2 MiB (the 2 MiB chunk slabs, and the entity table once it reaches 2 MiB) to `NativeAllocator.Default`, which
returns 2 MiB-aligned memory and on Linux asks for transparent huge pages with `madvise`. Everything else, including
command buffer growth inside jobs, stays on Unity's allocator. `Auto`, the default, is `On` in the Linux Editor and
Linux players and `Off` elsewhere. Those blocks do not show in Unity's memory profiler; `NativeAllocator.DefaultLiveBytes`
counts them.

The math types in `Frent.Native.Mathematics` (`float3`, `quaternion`, `float4x4`, ...) have the same field order and
sizes as the types of the same names in Unity's math package, so you can reinterpret one as the other with a pointer
cast. Use an alias rather than importing both namespaces in one file.

## The IJobEntity generator in Unity

Unity runs Roslyn source generators from DLLs labelled `RoslynAnalyzer`. To use `Frent.Native.Generator` in a project:

1. Build it and copy the one DLL into the package, outside `Runtime/Plugins`:

   ```sh
   dotnet build Frent.Native.Generator/Frent.Native.Generator.csproj -c Release
   mkdir -p Frent.Unity/com.frent.native/Runtime/Analyzers
   cp Frent.Native.Generator/bin/Release/netstandard2.0/Frent.Native.Generator.dll Frent.Unity/com.frent.native/Runtime/Analyzers/
   ```

2. In the Editor, select the DLL. In its import settings clear every platform and Auto Reference, add the asset label
   `RoslynAnalyzer` and apply. Commit the DLL with its `.meta`.
3. The generator then runs for `Frent.Native.Unity` and every assembly that references it, including
   `Assembly-CSharp`. Assemblies that declare jobs need Allow unsafe code.
4. The DLL uses Microsoft.CodeAnalysis 4.3.0. An editor whose compiler ships an older Roslyn cannot load it.

Schedule a generated job through its chunk job, and register that wrapper:

<!-- snippet: ../UnitySamples/GeneratedJob.cs#generated-register -->
```csharp
[assembly: RegisterGenericJobType(typeof(ChunkJobParallel<MoveJob.ChunkJob>))]
```

<!-- snippet: ../UnitySamples/GeneratedJob.cs#generated-schedule -->
```csharp
// Prepare captures the component types and the world version on the main thread.
JobHandle h = query.ScheduleBurst(new MoveJob { Dt = dt }.Prepare(query), world, MoveJob.GetSystemDesc(), dependsOn);
h.Complete();
```

A job with an `[EntityIndexInQuery]` parameter needs `Prepare(query, int* bases)` with room for
`query.UpdateChunkCache() + 1` ints that stay alive until the job completes.

## What still needs a Unity run

Verified on Unity `7000.0.0b2` (Linux x64 CoreCLR Editor, Burst 2.0.0, alongside `com.unity.entities` `7.0.0`):

- Offline `bcl.dll` compilation of `Frent.Native.dll` (`netstandard2.1`, AVX2, Strict/High): `exit=0`.
- Clean batch compile: `errorCS=0`, `errorBurst=0`, `warnings=0`, `CS0433=0` (with `#if UNITY_7000_0_OR_NEWER` static-lifecycle attributes on `FrentPlayerLoop`, `FrentJobBatching`, and `FrentJobSafety`).
- EditMode: `29/29` passed (`Burst is disabled for` count = `0`).
- PlayMode: `5/5` passed, including `ChunkJobRunsAsBurstCodeAndManagedControlIsDetected` and `SingleThreadedChunkJobRunsAsBurstCode` (`Burst is disabled for` count = `0`).
- Negative control (`--burst-disable-compilation`): all 12 witnessed benchmark jobs flipped to managed (`exit=3`, `witness_failures=12`).

Still unverified in Unity:

1. Standalone Windows, ARM64, and IL2CPP / CoreCLR player builds (including `madvise` resolution on Linux IL2CPP).
2. `com.frent.native` EditMode tests with Burst safety checks disabled in the Editor.
3. Importing `Frent.Native.Generator` as a `RoslynAnalyzer` asset inside Unity (for direct `Frent.Native` jobs; Unity 7 `IJobEntity` code uses Unity's own `JobEntityGenerator` instead).
4. `com.frent.views` inside Unity.

`Frent.Unity/README.md` has the full verification checklist for a Unity project.

## Managed Frent in Unity

`Frent.Unity/com.frent.views` is a separate package that runs Burst jobs over a managed Frent `World`. Install it only
if you use managed Frent. It has no safety integration yet.

<!-- pager -->

---

Previous: [The Unity Way: One Source on Unity 7 and .NET 10](unity-entities.md) · [All pages](index.md) · Next: [Performance](performance.md)
