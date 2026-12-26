# Unity

<!-- on-this-page -->
<!-- /on-this-page -->

`com.frent.native` makes Frent.Native part of a Unity 7 project. Your jobs run on Unity's job system as Burst code, you
schedule them the way you schedule Unity's own, the Editor's safety checks and Profiler see them, and Frent worlds have
a window beside the Entities windows. The same job structs also run in plain .NET, without Unity.

[Installation](installation.md#unity) has the install steps. Everything Unity-specific is in the namespace
`Frent.Native.UnityBridge`.

## A world in a scene

Add **Frent > Frent World** (`FrentWorldBehaviour`) to a GameObject. Other scripts reach its world through
`frentWorld.World`.

<!-- snippet: ../UnitySamples/Movement.cs#usings -->

<!-- snippet: ../UnitySamples/Movement.cs#jobs -->

<!-- snippet: ../UnitySamples/Movement.cs#behaviour -->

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

| Your struct | What it gets |
|---|---|
| `partial struct : IJobEntity` | one call per entity, with the components `Execute` names; the query comes from the parameters ([Jobs](jobs.md)) |
| `struct : IForEach<T1..T6>`, `IForEachWithEntity<T1..T6>` | one call per entity of any query that has those types |
| `struct : IChunkJob` | one call per 16 KiB chunk |
| `struct : IChunkJob<T1..T6>` | one call per run of matching rows, with a span per type; schedule it over a typed query |

<!-- snippet: ../UnitySamples/Movement.cs#chunk-job -->

<!-- snippet: ../UnitySamples/UnitySampleTests.cs#chunk-job-use -->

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

- Reading or writing a component waits for the jobs that touch that component. A structural change, a command buffer
  playback and `world.Dispose()` wait for all of them.
- Between jobs you pass handles, as in Unity. `query.GetDependency()` gives the jobs that touch the query's types, and
  `query.CompleteDependency()` completes them. In the Editor, a forgotten handle is an error at the second `Schedule`.
- Tell the world about a job of your own that uses a lookup:

<!-- snippet: ../UnitySamples/Movement.cs#own-job -->

<!-- snippet: ../UnitySamples/UnitySampleTests.cs#own-job-use -->

- Unity completes jobs on the main thread only. Another thread that touches the world while jobs run gets an exception.

## Systems

An `IFrentJobSystem` is a struct with `OnCreate`, `OnUpdate` and `OnDestroy`. `OnUpdate` schedules jobs and returns the
last handle.

<!-- snippet: ../UnitySamples/Systems.cs#systems -->

<!-- snippet: ../UnitySamples/Systems.cs#register-systems -->

- Two systems conflict when one writes a type the other reads or writes. A conflicting pair runs in the order you added
  them, everything else at the same time ([Systems](systems.md) has the rules).
- `c.CommandBuffer` is the system's own buffer. The sync point plays every system's buffer back in that order.
- An exclusive system (`default(SystemDesc).Exclusive()`) runs alone and may change the world's structure in `OnUpdate`.
- The Profiler shows each system by its type name.

Without a `FrentWorldBehaviour`, drive the group yourself:

<!-- snippet: ../UnitySamples/UnitySampleTests.cs#group-by-hand -->

## Beside Unity's Entities

With the Entities package installed, an ECS world can have a Frent world of its own. It is created on the first call,
gets a new version each frame, and is disposed with the ECS world. Your ECS systems schedule Frent jobs as they schedule
their own:

<!-- snippet: ../../Frent.Unity/com.frent.native/Tests/Entities/FrentEntitiesTests.cs#ecs-usings -->

<!-- snippet: ../../Frent.Unity/com.frent.native/Tests/Entities/FrentEntitiesTests.cs#ecs-system -->

- `SystemAPI.GetSingletonRW<FrentWorldSingleton>()` (or `GetSingleton` to only read) puts the Frent jobs of the systems
  before this one into `state.Dependency`, and yours into the next one's.
- `world.CreateEndSimulationFrentCommandBuffer()` gives a Frent command buffer that plays back at the end of the
  simulation group, as Unity's `EndSimulationEntityCommandBufferSystem` does.
- An `OnUpdate` that schedules Frent jobs cannot have `[BurstCompile]` itself. The jobs are Burst code either way.
- Both libraries have an `Entity`, an `IJobEntity`, an `EntityCommandBuffer` and more. Use aliases, as above. Both kinds of
  `IJobEntity` can live in one assembly.
- An entity belongs to one library. To link the two, keep a `Frent.Native.Entity` in a component of the ECS entity.
- Your own components can use `Unity.Mathematics` types directly. For Frent's transforms, `ToUnity()` and `ToFrent()`
  convert `float3`, `quaternion`, `float4x4` and `LocalTransform`.

## Frent worlds in the Editor

**Window > Entities > Frent Worlds** lists the project's Frent worlds. Type parts of component names to find archetypes,
or an entity's index to find the entity. Select an entity to read its components while the game runs; click a field that
names another entity to go there. A Frent World component shows its entities and systems in the Inspector.

`FrentWorlds.All` is the same list for your own tools.

## Rules for job structs

These are Unity's own rules for Burst jobs, with Frent's names:

- A job struct must be `unmanaged`, and internal or public. An assembly that declares jobs needs *Allow 'unsafe' code*.
- Read `ComponentType<T>.Value` on the main thread and keep it in a field. In a job, use the
  `EntityCommandBuffer.ParallelWriter` calls that take a `ComponentType`.
- Use the chunk index as the sort key of every `ParallelWriter` call, so that playback does not depend on the number of
  workers.
- `ScheduleParallel` gives each chunk its own copy of the job struct. `Schedule` and `Run` use one copy for all of them.
- `Execute` must not reach the components it gets by `ref` or `in` another way, for example through a lookup of the same
  type: Burst relies on that to vectorize the loop.

| Warning | Meaning |
|---|---|
| FNU001 | the call runs on .NET threads (`query.ScheduleParallel(job)`, `SystemScheduler`, ...), so neither Burst nor the Profiler sees it; use the job's own verb |
| FNU002 | Unity cannot find the job: it is private, or a version of a generic job that no line registers |
| FNU003 | the job reads a managed static, such as `ComponentType<T>.Value`; keep it in a field |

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

`build-plugins.sh native` builds `Frent.Native.Generator.dll` into the package's `Runtime/Analyzers`. Unity runs it for
every assembly that references `Frent.Native.Unity`, `Assembly-CSharp` included. It writes the verbs and registration
lines above, the chunk loop of each `IJobEntity`, [a faster loop](performance.md#in-unity) for `IForEach` jobs that use
`float3` or have an `if` (their fields must be public), and the warnings. With Burst switched off your own `Execute`
runs, so breakpoints in it work.

## What was tested in Unity

UNITY_STATUS

## Managed Frent in Unity

`Frent.Unity/com.frent.views` is a separate package that runs Burst jobs over a managed Frent `World`. Install it only
if you use managed Frent. It has no safety integration yet.
