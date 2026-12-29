# Unity

<!-- on-this-page -->
**On this page:**

- [A world in a scene](#a-world-in-a-scene)
- [Scheduling jobs](#scheduling-jobs)
- [When jobs are done](#when-jobs-are-done)
- [Systems](#systems)
- [Beside Unity's Entities](#beside-unitys-entities)
- [Burst code on the main thread](#burst-code-on-the-main-thread)
- [Frent worlds in the Editor](#frent-worlds-in-the-editor)
- [Rules for job structs](#rules-for-job-structs)
- [Job safety in the Editor](#job-safety-in-the-editor)
- [Work items](#work-items)
- [Memory](#memory)
- [The source generator](#the-source-generator)
- [What was tested in Unity](#what-was-tested-in-unity)
- [Managed Frent in Unity](#managed-frent-in-unity)
<!-- /on-this-page -->

`com.frent.native` makes Frent.Native part of a Unity 7 project. Your jobs run on Unity's job system as Burst code, you
schedule them the way you schedule Unity's own, the Editor's safety checks and Profiler see them, and Frent worlds have
a window beside the Entities windows. The same job structs also run in plain .NET, without Unity.

[Installation](installation.md#unity) has the install steps. Everything Unity-specific is in the namespace
`Frent.Native.UnityBridge`. See [The Unity Way](unity-entities.md) for the standalone `.NET 10` Unity 7 ECS
compatibility layer (`Frent.Native.Entities`).

## A world in a scene

Add **Frent > Frent World** (`FrentWorldBehaviour`) to a GameObject. Other scripts reach its world through
`frentWorld.World`.

<!-- snippet: ../UnitySamples/Movement.cs#usings -->
```csharp
using Frent.Native;
using Frent.Native.UnityBridge;
using Unity.Jobs;
using UnityEngine;
```

<!-- snippet: ../UnitySamples/Movement.cs#jobs -->
```csharp
public struct Position { public float X, Y; }
public struct Velocity { public float X, Y; }

public partial struct Drift : IJobEntity
{
    public float DeltaTime;

    void Execute(ref Position p, in Velocity v)
    {
        p.X += v.X * DeltaTime;
        p.Y += v.Y * DeltaTime;
    }
}

public partial struct DespawnFar : IJobEntity
{
    public float Radius;
    public EntityCommandBuffer.ParallelWriter Commands;

    void Execute(Entity entity, [ChunkIndexInQuery] int chunkIndex, in Position p)
    {
        if (p.X * p.X + p.Y * p.Y > Radius * Radius)
            Commands.DestroyEntity(chunkIndex, entity);   // sort key: the chunk index
    }
}
```

<!-- snippet: ../UnitySamples/Movement.cs#behaviour -->
```csharp
public sealed class Mover : MonoBehaviour
{
    [SerializeField] public FrentWorldBehaviour frentWorld;   // assigned in the Inspector

    void Start()
    {
        NativeWorld world = frentWorld.World;
        for (int i = 0; i < 10000; i++)
            world.CreateEntity(new Position(), new Velocity { X = 1 + i % 7, Y = 1 });
    }

    void Update()
    {
        NativeWorld world = frentWorld.World;
        JobHandle moved = new Drift { DeltaTime = Time.deltaTime }.ScheduleParallel(world);
        new DespawnFar
        {
            Radius = 500,
            Commands = frentWorld.CreateCommandBufferPlayedBackAtSyncPoint().AsParallelWriter(),
        }.ScheduleParallel(world, moved);   // the sync point completes both and plays the commands back
    }
}
```

Each frame goes like this:

| When | What happens |
|---|---|
| `FrentWorldBehaviour.Update` (execution order -10000, before your scripts) | the sync point if it is still pending, then `world.IncrementVersion()` |
| your scripts' `Update` | main-thread work and jobs of your own |
| `FrentWorldBehaviour.LateUpdate` | `Systems.Update`: every system schedules its jobs |
| end of `PostLateUpdate`, with `SyncPoint = EndOfFrame` | the sync point: complete the world's jobs, play the command buffers back |
| next frame's `Update`, with `SyncPoint = StartOfNextFrame` (the default) | the same sync point one frame later, so jobs overlap rendering |

`frentWorld.CompleteJobsAndPlayBackCommandBuffers()` runs the sync point at another moment. For a world without a
GameObject, call `FrentWorlds.Create("name")` and dispose it yourself.

## Scheduling jobs

Every job has Unity's three verbs. They take the query, or for an `IJobEntity` the world, and an optional `JobHandle` to
wait for:

<!-- snippet: ../UnitySamples/UnitySampleTests.cs#verbs -->
```csharp
NativeQuery movers = world.Query().With<Position>().With<Velocity>().Build();
var drift = new Drift { DeltaTime = deltaTime };

JobHandle first = drift.ScheduleParallel(movers);          // many chunks at the same time
JobHandle second = drift.Schedule(movers, first);          // in order, on one worker
drift.Run(movers);                                         // now, on the main thread (waits for both)

new Damp { Factor = 0.5f }.ScheduleParallel(movers);       // an IForEach job: no type arguments
```

| Your struct | What it gets |
|---|---|
| `partial struct : IJobEntity` | one call per entity, with the components `Execute` names; the query comes from the parameters ([Jobs](jobs.md)) |
| `struct : IForEach<T1..T6>`, `IForEachWithEntity<T1..T6>` | one call per entity of any query that has those types |
| `struct : IChunkJob` | one call per 16 KiB chunk |
| `struct : IChunkJob<T1..T6>` | one call per run of matching rows, with a span per type; schedule it over a typed query |

<!-- snippet: ../UnitySamples/Movement.cs#chunk-job -->
```csharp
public unsafe struct SumX : IChunkJob
{
    public float Sum;

    public void Execute(in ChunkView chunk, int chunkIndexInQuery)
    {
        Position* p = chunk.GetComponents<Position>(ComponentType<Position>.Value);
        for (int row = 0; row < chunk.Count; row++)
            Sum += p[row].X;
    }
}
```

<!-- snippet: ../UnitySamples/UnitySampleTests.cs#chunk-job-use -->
```csharp
var sum = new SumX();
sum.RunByRef(movers, ComponentAccess.Read<Position>());    // one copy of the job sees every chunk in order
float total = sum.Sum;
```

- You write no `[assembly: RegisterGenericJobType]` line and no `[BurstCompile]`. The package's source generator writes
  what Burst and IL2CPP need. Only a generic job struct needs a line for each version of it; a warning tells you which.
- Per-entity jobs skip disabled rows, and every job skips chunks that the query's change filter rejects.
- A chunk job counts as writing every type of its query. Pass a `ComponentAccess` when it does less, as `SumX` does, so
  that jobs which only read can run at the same time.
- A `ComponentLookup<T>` or `BufferLookup<T>` field counts as access to `T`: read-only with Unity's `[ReadOnly]`,
  otherwise writing.
- The older calls (`query.ScheduleBurst(job, world)`, `ScheduleForEach<TJob, T1>(job, world)`, `RunBurst`, ...) still
  work and do the same.

## When jobs are done

The world knows the Unity jobs that run on it, as an `EntityManager` does. The main thread never sees half-done work:

<!-- snippet: ../UnitySamples/UnitySampleTests.cs#waiting -->
```csharp
new Drift { DeltaTime = 1f }.ScheduleParallel(movers);
float x = world.GetComponent<Position>(entity).X;          // waits for the job, then reads

new Drift { DeltaTime = 1f }.ScheduleParallel(movers);
world.DestroyEntity(entity);                               // waits for every job of the world
```

- Reading or writing a component waits for the jobs that touch that component. A structural change, a command buffer
  playback and `world.Dispose()` wait for all of them.
- Between jobs you pass handles, as in Unity. `query.GetDependency()` gives the jobs that touch the query's types, and
  `query.CompleteDependency()` completes them. In the Editor, a forgotten handle is an error at the second `Schedule`.
- Tell the world about a job of your own that uses a lookup:

<!-- snippet: ../UnitySamples/Movement.cs#own-job -->
```csharp
public struct StopOne : IJob
{
    [global::Unity.Collections.LowLevel.Unsafe.NativeDisableUnsafePtrRestriction]
    public ComponentLookup<Velocity> Velocities;
    public Entity Target;
    public void Execute() => Velocities[Target] = default;
}
```

<!-- snippet: ../UnitySamples/UnitySampleTests.cs#own-job-use -->
```csharp
JobHandle stop = new StopOne { Velocities = world.GetComponentLookup<Velocity>(), Target = target }.Schedule();
world.AddDependency(ComponentAccess.Write<Velocity>(), stop);           // now the world knows about it

new Drift { DeltaTime = 1f }.ScheduleParallel(movers, movers.GetDependency());   // runs after StopOne
```

- Unity completes jobs on the main thread only. Another thread that touches the world while jobs run gets an exception.

## Systems

An `IFrentJobSystem` is a struct with `OnCreate`, `OnUpdate` and `OnDestroy`. `OnUpdate` schedules jobs and returns the
last handle.

<!-- snippet: ../UnitySamples/Systems.cs#systems -->
```csharp
[BurstCompile]
public struct MoveSystem : IFrentJobSystem
{
    NativeQuery movers;

    public void OnCreate(ref FrentSystemContext c) => movers = Drift.CreateQuery(c.World);

    [BurstCompile]
    public JobHandle OnUpdate(ref FrentSystemContext c)
        => new Drift { DeltaTime = c.DeltaTime }.ScheduleParallel(movers, c.Dependency);

    public void OnDestroy(ref FrentSystemContext c) { }
}

[BurstCompile]
public struct AgeSystem : IFrentJobSystem
{
    NativeQuery aging;

    public void OnCreate(ref FrentSystemContext c) => aging = CountDown.CreateQuery(c.World);

    [BurstCompile]
    public JobHandle OnUpdate(ref FrentSystemContext c)
        => new CountDown { DeltaTime = c.DeltaTime }.ScheduleParallel(aging, c.Dependency);

    public void OnDestroy(ref FrentSystemContext c) { }
}

[BurstCompile]
public struct DespawnSystem : IFrentJobSystem
{
    NativeQuery expiring;

    public void OnCreate(ref FrentSystemContext c) => expiring = DestroyExpired.CreateQuery(c.World);

    [BurstCompile]
    public JobHandle OnUpdate(ref FrentSystemContext c)
        => new DestroyExpired { Commands = c.CommandBuffer.AsParallelWriter() }.ScheduleParallel(expiring, c.Dependency);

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
        // the generator knows what each job reads and writes; the group orders the systems by that
        systems.Add(new MoveSystem(), Drift.GetSystemDesc());
        systems.Add(new AgeSystem(), CountDown.GetSystemDesc());              // independent of MoveSystem: runs beside it
        systems.Add(new DespawnSystem(), DestroyExpired.GetSystemDesc());     // reads what AgeSystem writes: runs after it
    }
}
```

- Two systems conflict when one writes a type the other reads or writes. A conflicting pair runs in the order you added
  them, everything else at the same time ([Systems](systems.md) has the rules).
- `c.CommandBuffer` is the system's own buffer. The sync point plays every system's buffer back in that order.
- An exclusive system (`default(SystemDesc).Exclusive()`) runs alone and may change the world's structure in `OnUpdate`.
- The Profiler shows each system by its type name.

Without a `FrentWorldBehaviour`, drive the group yourself:

<!-- snippet: ../UnitySamples/UnitySampleTests.cs#group-by-hand -->
```csharp
NativeWorld world = FrentWorlds.Create("Simulation");
var systems = new FrentSystemGroup(world);
systems.Add(new MoveSystem(), Drift.GetSystemDesc());
world.CreateEntity(new Position(), new Velocity { X = 60 });

for (int frame = 0; frame < 3; frame++)
{
    systems.Update(1f / 60f);            // every system schedules its jobs
    systems.CompleteAndPlayBack();       // before the next Update, or it throws
    world.IncrementVersion();
}

systems.Dispose();                       // before the world
world.Dispose();                         // completes the jobs that still run on it
```

## Beside Unity's Entities

With the Entities package installed, an ECS world can have a Frent world of its own. It is created on the first call,
gets a new version each frame, and is disposed with the ECS world. Your ECS systems schedule Frent jobs as they schedule
their own:

<!-- snippet: ../../Frent.Unity/com.frent.native/Tests/Entities/FrentEntitiesTests.cs#ecs-usings -->
```csharp
// Unity's names stay plain. Frent's get an alias where both libraries have one.
using Frent.Native.UnityBridge;
using FrentEntity = Frent.Native.Entity;
using IFrentJobEntity = Frent.Native.IJobEntity;
using NativeQuery = Frent.Native.NativeQuery;
using NativeWorld = Frent.Native.NativeWorld;
```

<!-- snippet: ../../Frent.Unity/com.frent.native/Tests/Entities/FrentEntitiesTests.cs#ecs-system -->
```csharp
[DisableAutoCreation, Unity.Burst.BurstCompile]
public partial struct SpinUpSystem : ISystem
{
    NativeQuery spinning;

    public void OnCreate(ref SystemState state) => spinning = state.World.GetOrCreateFrentWorld().Query().With<Spin>().Build();

    [Unity.Burst.BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        SystemAPI.GetSingletonRW<FrentWorldSingleton>();
        state.Dependency = new SpinUp { By = 1f }.ScheduleParallel(spinning, state.Dependency);
    }
}
```

- `SystemAPI.GetSingletonRW<FrentWorldSingleton>()` (or `GetSingleton` to only read) puts the Frent jobs of the systems
  before this one into `state.Dependency`, and yours into the next one's.
- `SystemAPI.GetSingleton<EndSimulationFrentCommandBufferSystem.Singleton>().CreateCommandBuffer()` gives a Frent command
  buffer that plays back at the end of the simulation group, as Unity's `EndSimulationEntityCommandBufferSystem` does.
  Managed code can also call `world.CreateEndSimulationFrentCommandBuffer()`.
- `OnUpdate` can have `[BurstCompile]`, as above. `OnCreate` cannot when it calls `GetOrCreateFrentWorld()`, because an ECS
  `World` is a managed object.
- Both libraries have an `Entity`, an `IJobEntity`, an `EntityCommandBuffer` and more. Use aliases, as above. Both kinds of
  `IJobEntity` can live in one assembly.
- An entity belongs to one library. To link the two, keep a `Frent.Native.Entity` in a component of the ECS entity.
- Your own components can use `Unity.Mathematics` types directly. For Frent's transforms, `ToUnity()` and `ToFrent()`
  convert `float3`, `quaternion`, `float4x4` and `LocalTransform`.

## Burst code on the main thread

A `[BurstCompile]` method can use a Frent world as managed code does. It can start every kind of job, build queries, loop
over chunks, read and write components, change the structure, and record and play back command buffers. The world still
waits for the jobs in the way. This covers `ISystem.OnUpdate`, `IFrentJobSystem.OnUpdate` and static methods. As for Unity's own code, `[BurstCompile]` goes
on the method and on the type around it:

<!-- snippet: ../UnitySamples/Systems.cs#burst-main-thread -->
```csharp
[BurstCompile]
public static class Waves
{
    [BurstCompile]
    public static void Spawn(ref NativeWorld world, ref NativeQuery movers, int count, float seconds)
    {
        new Drift { DeltaTime = seconds }.ScheduleParallel(movers);
        for (int i = 0; i < count; i++)                 // the first one waits for the job
            world.CreateEntity(new Position { X = i }, new Velocity { X = 1 });
    }
}
```

A few things need managed code, because Unity gives Burst no way to do them:

- **Making and disposing a world.** Unity's own `World` is managed too.
- **Meeting a component type for the first time.** The type gets its number from reflection. The source generator therefore
  registers every type that your code names in a Frent call when the project loads. If Burst code still meets an unknown type
  (you only named it in a generic method of your own), it throws and says so; read `ComponentType<T>.Value` once in managed code.
- **Frent's loops on .NET threads** (`query.ForEach`, `query.ScheduleParallel(job)`, `SystemScheduler`), saving and
  loading worlds. Use the job's own verbs.

An error in Burst code has a shorter message, without the name of the type or entity, and in a player it ends the
program. That is Burst's rule for every exception.

## Frent worlds in the Editor

**Window > Entities > Frent Worlds** lists the project's Frent worlds. Type parts of component names to find archetypes,
or an entity's index to find the entity. Select an entity to read its components while the game runs; click a field that
names another entity to go there. A Frent World component shows its entities and systems in the Inspector.

`FrentWorlds.All` is the same list for your own tools.

## Rules for job structs

These are Unity's own rules for Burst jobs, with Frent's names:

- A job struct must be `unmanaged`, and internal or public. An assembly that declares jobs needs *Allow 'unsafe' code*.
- Use the chunk index as the sort key of every `ParallelWriter` call, so that playback does not depend on the number of
  workers.
- `ScheduleParallel` gives each chunk its own copy of the job struct. `Schedule` and `Run` use one copy for all of them.
- `Execute` must not reach the components it gets by `ref` or `in` another way, for example through a lookup of the same
  type: Burst relies on that to vectorize the loop.

| Warning | Meaning |
|---|---|
| FNU001 | the call runs on .NET threads (`query.ScheduleParallel(job)`, `SystemScheduler`, ...), so neither Burst nor the Profiler sees it; use the job's own verb |
| FNU002 | Unity cannot find the job: it is private, or a version of a generic job that no line registers |

## Job safety in the Editor

With the Editor's safety checks on, Unity refuses at `Schedule` a job that would race with another job of the same
Frent world, and names the job and the component type. A job that touches more than 16 types only to read or more than 8
to write conflicts with every job of the world. Players have no checks and no cost.

A Debug build of `Frent.Native.dll` (`CONFIG=Debug` in `build-plugins.sh`) adds the core's index, liveness and read-only
lookup checks inside jobs.

## Work items

`ScheduleParallel` runs one batch of consecutive chunks per work item, about `FrentJobBatching.BatchesPerWorker`
(default 4) batches per job thread. Raise it when chunks cost very different amounts of work, or set
`FrentJobBatching.ChunksPerBatch` to fix the batch size. A schedule allocates nothing for a job struct of up to 224
bytes.

## Memory

Worlds live in Unity's persistent memory. On Linux their 2 MiB blocks are transparent huge pages from
`NativeAllocator.Default`; the Huge Pages field of a Frent World, or the argument of `FrentWorlds.Create`, changes that.
Those blocks do not show in Unity's memory profiler; `NativeAllocator.DefaultLiveBytes` counts them.

## The source generator

`Frent.Native.Generator.dll` is in the package's `Runtime/Analyzers`. Unity runs it for every assembly that references
`Frent.Native.Unity`, `Assembly-CSharp` included. It writes the verbs and registration lines above, the component types
that Burst code may look up, the chunk loop of each `IJobEntity`, [a faster loop](performance.md#in-unity) for `IForEach` jobs that use
`float3` or have an `if` (their fields must be public), and the warnings. With Burst switched off your own `Execute`
runs, so breakpoints in it work.

## What was tested in Unity

Unity `7000.0.0b2` on Linux x64 (CoreCLR Editor, Burst `2.0.0`, Entities `7.0.0`, alongside `FrentSceneExporter` Scene and `SubScene` baking):

| What | Result |
|---|---|
| Compiling the package, its tests and its samples | no errors, no warnings from the package, `Burst is disabled for` = `0` |
| EditMode tests | 93 of 93 (91 core/Burst/Entities + 2 `FrentSceneExporter` Scene/`SubScene` tests) |
| PlayMode tests | 5 of 5 |
| Exported `SubScene` mini-game fixture (`minigame.frentscene`) | 180 ticks under Burst `2.0.0` (`ManagedHits = 0`), 7/7 bit-exact 64-bit digests matching `.NET 10` |
| Exported `SubScene` `com.sv.columns.entities` fixture (`sv-columns.frentscene`) | real pack JSON blob + entity lane overrides decoded in `.NET 10` (`Player HP = 80`, `Ally HP = 100`) |

Earlier verification on Unity `7000.0.0a22` (Linux and Windows x64, Burst `2.0.0`, Entities `7.0.0`) also passed 91/91 EditMode, 5/5 PlayMode, IL2CPP and CoreCLR players, and a fresh project installing the package from its Git link (86/86 EditMode on Linux).

The Editor tests and both players check that each kind of job, started with each of the three verbs, really runs as Burst
code, that Burst code on the main thread can start those jobs and change a world, and that a Frent world inside an ECS world
runs in step with Unity's own systems.

Not tested: macOS, ARM, consoles, and play mode options that skip the domain reload. The results of the row
loops and their speed are in [Performance](performance.md#in-unity).

## Managed Frent in Unity

`Frent.Unity/com.frent.views` is a separate package that runs Burst jobs over a managed Frent `World`. Install it only
if you use managed Frent. It has no safety integration yet.

<!-- pager -->

---

Previous: [The Unity Way: One Source on Unity 7 and .NET 10](unity-entities.md) · [All pages](index.md) · Next: [Performance](performance.md)
