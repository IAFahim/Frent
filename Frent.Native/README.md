# Frent.Native

Frent.Native is an archetype ECS core in which all data lives in unmanaged memory. Every handle (`NativeWorld`,
`NativeQuery`, `ComponentLookup<T>`, `EntityCommandBuffer`, `ChunkView`, `Archetype`) is a blittable struct that wraps
a pointer. The code that runs inside jobs uses only pointers and unmanaged structs, so it can be compiled by Unity's
Burst compiler. It sits beside managed Frent and does not depend on it.

* Targets `netstandard2.1`, `net8.0` and `net10.0`, with no package dependencies.
* Components are `unmanaged` structs. Empty structs are zero-size tags.
* Hot paths (create, destroy, add, remove, get, iteration, lookups, command buffer recording and playback) do not
  allocate on the GC heap. The tests check this with `GC.GetAllocatedBytesForCurrentThread`.
* Each entity costs its component bytes plus 12 bytes: a 4-byte index in its chunk and an 8-byte record (packed chunk id
  and row, plus version) in the entity table. The `Entity` handle is 8 bytes (32-bit index, 32-bit version).
* Bulk operations work on whole chunks: `CreateEntities`, `DestroyEntities(query)`, and `AddComponent`/`RemoveComponent`
  by query, which relabels chunks in place when only a tag changes.
* `DESIGN.md` is the API contract. Its "As built" section lists the implementation choices and the small deviations.
* `Frent.Native.Perf/results-native.md` holds the benchmark numbers. The harness mirrors `Frent.Perf`.
  `Frent.Native.Perf/results-storage-before-after.md` compares the storage rework with the previous layout.
  `results-mt.md` holds the multithreading, command buffer and system numbers (`-- --mt <label>`).

## Quick start

```csharp
using Frent.Native;

struct Position { public float X, Y, Z; }
struct Velocity { public float X, Y, Z; }
struct Frozen { } // tag

var world = NativeWorld.Create();
Entity e = world.CreateEntity(new Position(), new Velocity { X = 1 });
world.AddComponent<Frozen>(e);
ref Position p = ref world.GetComponent<Position>(e);

NativeQuery moving = world.Query().With<Position>().With<Velocity>().Without<Frozen>().Build();

struct Move : IForEach<Position, Velocity>
{
    public float Dt;
    public void Execute(ref Position p, ref Velocity v) { p.X += v.X * Dt; p.Y += v.Y * Dt; p.Z += v.Z * Dt; }
}
var job = new Move { Dt = 1 / 60f };
moving.ForEach<Move, Position, Velocity>(ref job);

// Chunk jobs over all cores (blocks until done)
unsafe struct MoveChunks : IChunkJob
{
    public ComponentType Pos, Vel; public float Dt; public uint Version;
    public void Execute(in ChunkView chunk, int chunkIndexInQuery)   // chunkIndexInQuery: a good ECB sort key
    {
        Position* p = chunk.GetComponents<Position>(Pos);
        Velocity* v = chunk.GetComponents<Velocity>(Vel);
        for (int i = 0; i < chunk.Count; i++) { p[i].X += v[i].X * Dt; /* ... */ }
        chunk.MarkChanged(Pos, Version);
    }
}
moving.ScheduleParallel(new MoveChunks { Pos = ComponentType<Position>.Value, Vel = ComponentType<Velocity>.Value, Dt = 1 / 60f,
    Version = world.GlobalVersion });

// Bulk structural changes work on whole chunks
NativeQuery positioned = world.Query().With<Position>().Build();
world.AddComponent<Frozen>(positioned);            // tag: chunks are relabelled, no row is copied
world.RemoveComponent<Frozen>(positioned);
world.AddComponent(positioned, new Velocity());    // data: one memcpy per column per run of rows
world.CreateEntities(world.GetOrCreateArchetype(ComponentType<Position>.Value), 10_000);   // zeroed, column clears
world.DestroyEntities(positioned);                 // whole chunks go back to the pool

// IForEach over all cores: batches of entities, may split chunks; small queries run inline
moving.ScheduleParallelForEach<Move, Position, Velocity>(job);
moving.ScheduleParallelForEach<Move, Position, Velocity>(job, ScheduleOptions.Threads(2)); // cap the thread count

// Deferred structural changes
var ecb = world.CreateCommandBuffer();
ecb.DestroyEntity(e);
ecb.Playback(ref world);

ecb.Dispose();
world.Dispose();   // frees every chunk, table and query
```

## Parallel jobs and command buffers

`ScheduleParallel`, `ScheduleParallelForEach`, `ScheduleParallelForEachWithEntity` and `NativeJobs.ParallelFor` flatten
the work into one range and cut it into batches that threads claim from one atomic counter. The calling thread works
too and the call returns when everything is done. `ScheduleOptions` sets the thread cap (`MaxThreads`, default
`Environment.ProcessorCount`), the minimum work per thread (`MinItemsPerThread`, default 16,384 entities, so a small
query runs inline) and the number of batches per thread (`BatchesPerThread`, default 8).

`EntityCommandBuffer.AsParallelWriter()` gives a writer that any thread can use. It appends to one of 64 lane buffers
picked by the sort key. Inside a job you can bind it to the worker's own buffer, which needs no atomic operation:

```csharp
unsafe struct Reap : IChunkJob
{
    public EntityCommandBuffer.ParallelWriter Writer;
    public ComponentType Health;
    public void Execute(in ChunkView chunk, int chunkIndexInQuery)
    {
        var w = Writer.ForThread(chunk.ThreadIndex);    // per-thread buffer; unbound if the index is -1 or too large
        Health* h = chunk.GetComponents<Health>(Health);
        for (int i = 0; i < chunk.Count; i++)
            if (h[i].Value <= 0) w.DestroyEntity(chunkIndexInQuery, chunk.Entities[i]);
    }
}
```

Playback is deterministic. Direct commands play first, then the parallel ones sorted by sort key, keeping the recording
order inside one key. Use one sort key per chunk or per job index, so that one thread records each key. Playback groups
the commands per entity, so an entity that gains three components moves to its final archetype once. A buffer that
only sets values skips the grouping.

## Systems

A system is a struct that implements `ISystem`. You register it with a `SystemDesc` that lists what it reads and
writes. The `SystemScheduler` runs systems that do not conflict at the same time. Systems that conflict run in
registration order. Two systems conflict when one writes a component type that the other reads or writes, or when either
is `Exclusive()`.

```csharp
struct MoveSystem : ISystem
{
    public NativeQuery Query;
    public void Update(ref SystemContext ctx) => Query.ScheduleParallelForEach<Move, Position, Velocity>(default, ctx.Options);
}

struct ReapSystem : ISystem
{
    public NativeQuery Query;
    public void Update(ref SystemContext ctx)
        => Query.ScheduleParallel(new Reap { Writer = ctx.CommandBuffer.AsParallelWriter(), Health = ComponentType<Health>.Value });
}

using var systems = new SystemScheduler();
var move = systems.Add(new MoveSystem { Query = moving }, SystemDesc.FromQuery(moving.Desc).Write<Position>());
systems.Add(new ReapSystem { Query = living }, SystemDesc.FromQuery(living.Desc));   // reads Health only
systems.Run(world);   // the two run at the same time; then each system's command buffer plays back in order
```

* `SystemDesc.FromQuery` reads every type in the query's All and Any lists. `Write<T>()` upgrades a type to written.
  `After(id)` adds an explicit order. `Exclusive()` makes a system run alone.
* Each system gets its own command buffer in `ctx.CommandBuffer`. The buffers play back after the run in registration
  order, so the result is the same as running the systems one by one.
* A system starts as soon as the systems it depends on have finished. `ctx.Dependency` is a `DependencyHandle` for those
  systems. `GetHandle(id)` and `GetHandleForAll()` return handles that jobs can poll with `IsCompleted`.
* `Schedule(world)` starts a run on the thread pool and returns at once. `Complete()` waits and plays back.
* `GetDependencies(id)`, `LevelCount` and `GetSystemsOnLevel(level)` expose the graph, for example to chain Unity
  `JobHandle`s.
* Create queries before the run. Make structural changes through the command buffer, or directly only in an exclusive
  system. The scheduler refreshes query caches before the run and after each exclusive system.

## How it maps to Unity Entities

| Unity Entities | Frent.Native |
|---|---|
| `World` / `EntityManager` | `NativeWorld` (one struct holds both) |
| `Entity` (Index, Version) | `Entity` (Index, Version) |
| `ComponentType`, `TypeManager` | `ComponentType`, `ComponentType<T>.Value` (registered once, thread-safe) |
| `IComponentData` (unmanaged) | any `unmanaged` struct |
| Tag component (empty `IComponentData`) | empty struct, zero size |
| `EntityArchetype` | `Archetype` |
| `ArchetypeChunk` (16 KiB) | `ChunkView` (16 KiB chunk, SoA columns, no 128-entity cap) |
| `EntityManager.AddComponent(query, type)` and friends | `world.AddComponent<T>(query)`, `RemoveComponent<T>(query)`, `DestroyEntities(query)` |
| `EntityQuery`, `EntityQueryBuilder` | `NativeQuery`, `QueryBuilder` / `QueryDesc` (All, None, Any) |
| `IJobEntity` / `SystemAPI.Query` foreach | `IForEach<T1..T4>`, `IForEachWithEntity<T1..T4>` with `query.ForEach` |
| `IJobChunk` | `IChunkJob` with `query.RunChunks` / `query.ScheduleParallel` |
| Change filters (`DidChange`, `SetChangedVersionFilter`) | `ChunkView.DidChange(type, sinceVersion)`, `MarkChanged`, `world.GlobalVersion` |
| `ComponentLookup<T>` | `ComponentLookup<T>` |
| `EntityCommandBuffer`, `.AsParallelWriter()` with sort keys | `EntityCommandBuffer`, `.AsParallelWriter()` with sort keys |
| `ISystem`, system groups, `JobHandle` dependencies | `ISystem`, `SystemDesc`, `SystemScheduler`, `DependencyHandle` |
| `IJobParallelFor` | `IParallelForJob` with `NativeJobs.ParallelFor` |
| Shared components, enableable components, buffers, blobs | not implemented |

Some behaviour differs from Unity:

* Removing an entity fills its row with the archetype's last row, so every chunk except the last is full.
* A chunk holds as many entities as fit in 16 KiB (576 for a 24-byte row), with no cap of 128.
* `chunk.Entities[i]` builds the `Entity` from the 4-byte index stored in the chunk and the version in the entity
  table. `chunk.Entities.Indices` is the raw `int*` index column.
* Systems declare their access by hand in a `SystemDesc`; nothing checks that a system stays inside it. Safety handles
  do not exist here. `ScheduleParallel` blocks until the job is done.
* Debug builds define `FRENT_NATIVE_CHECKS`, which turns on bounds and liveness checks in `ComponentLookup` and
  `ChunkView`. Release builds compile those checks away. The world's own public methods always check their arguments.

## Burst rules followed

* Types used in job code are blittable structs that contain only pointers, primitives and fixed buffers. There are no
  managed references, strings or arrays, and no `object` or interface boxing.
* Memory comes only from `NativeAllocator`, a pair of `delegate* unmanaged[Cdecl]` function pointers. Nothing in a job
  path calls the GC or `Marshal`.
* There are no managed static fields on job paths. A `ComponentType` is passed in explicitly. Generic helpers such as
  `world.GetComponent<T>(e)` or `ecb.AddComponent<T>(e, value)` read the managed static `ComponentType<T>.Value`, so
  they are for main-thread .NET code. Every one of them has an overload that takes a `ComponentType`, which works in Burst.
* Exceptions are thrown only on error paths, through small `[DoesNotReturn]` helpers. Burst compiles a `throw` with a
  constant message and turns it into an abort. The helpers build the message with string interpolation, which Burst cannot
  compile, so job code should use the `ComponentType` overloads and stay off these error paths.
* Job-callable members: `NativeQuery.GetChunk(i)`, `NativeQuery.CachedChunkCount`, everything on `ChunkView` and
  `Archetype`, `ComponentLookup<T>` (indexer, `TryGetComponent`, `HasComponent`, `Exists`, `SetComponent`),
  `EntityCommandBuffer.ParallelWriter` (with the `ComponentType` overloads, `ForThread`), `SystemDesc.ConflictsWith` and
  `DependencyHandle.IsCompleted`.
* Main-thread only: anything that creates or destroys entities, changes components or builds queries on `NativeWorld`,
  `NativeQuery.UpdateChunkCache()`, `ForEach`/`RunChunks`/`ScheduleParallel*`, `EntityCommandBuffer.Playback` and
  `SystemScheduler` (a managed class). `ScheduleParallel*` may also be called from inside a running system.

## Using it from Unity with Burst (sketch)

Before scheduling, refresh the query's flat chunk list on the main thread. The job then runs over chunk indices. The
`ScheduleParallel` in this library uses the .NET ThreadPool, so Unity code would schedule its own jobs as below.

```csharp
[BurstCompile]
unsafe struct MoveJob : IJobParallelFor
{
    public NativeQuery Query;                          // blittable handle
    public ComponentType Pos, Vel;
    public ComponentLookup<Target> Targets;            // read-only random access
    public EntityCommandBuffer.ParallelWriter Ecb;
    public ComponentType Dead;
    public float Dt;

    public void Execute(int chunkIndex)
    {
        ChunkView chunk = Query.GetChunk(chunkIndex);
        Position* p = chunk.GetComponents<Position>(Pos);
        Velocity* v = chunk.GetComponents<Velocity>(Vel);
        for (int i = 0; i < chunk.Count; i++)
        {
            p[i].X += v[i].X * Dt;
            if (p[i].Y < -100) Ecb.AddComponent(chunkIndex, chunk.Entities[i], Dead);   // sortKey = chunk index
            // or Ecb.ForThread(JobsUtility.ThreadIndex) for a per-thread buffer (index must be < ThreadSlotCount)
        }
        chunk.MarkChanged(Pos, Version);
    }
}

// main thread (for example in SystemBase.OnUpdate)
int chunks = query.UpdateChunkCache();
var job = new MoveJob
{
    Query = query,
    Pos = ComponentType<Position>.Value, Vel = ComponentType<Velocity>.Value, Dead = ComponentType<Dead>.Value,
    Targets = world.GetComponentLookup<Target>(readOnly: true),
    Ecb = ecb.AsParallelWriter(), Dt = deltaTime,
};
job.Schedule(chunks, 1).Complete();
ecb.Playback(ref world);   // deterministic: direct commands first, then parallel ones stably sorted by sort key
```

To keep allocations under Unity's control, build a `NativeAllocator` from two `[BurstCompile]` static methods that call
`UnsafeUtility.Malloc` and `UnsafeUtility.Free` with `Allocator.Persistent`. Get their function pointers with
`BurstCompiler.CompileFunctionPointer` and pass the allocator to `NativeWorld.Create(capacity, allocator)` and
`EntityCommandBuffer.Create(allocator)`. The `ComponentType` values must be registered before the jobs run, for example
by reading `ComponentType<T>.Value` once on the main thread.

## Not done yet

* It has not been compiled or run under Unity or Burst. Burst compatibility follows the rules above but is unverified.
* Shared components, enableable components, dynamic buffers, blob assets and safety handles (job conflict detection)
  are not implemented. The system scheduler trusts each `SystemDesc`.
* There is no per-entity change filter, only per-chunk per-column versions. Queries have no built-in change or order filters.
* Queries and archetypes are never freed before the world is disposed. Empty chunks are pooled until `TrimFreeChunks()`.
* `ScheduleParallel` on the `netstandard2.1` build allocates one small object per helper thread, through the
  `WaitCallback` overload. The `net8.0` and `net10.0` builds do not allocate.
* `SystemScheduler` is .NET-side orchestration, not a Burst path: it allocates a small work item each time it wakes a
  pool thread, and a run costs about 4 microseconds for 8 empty systems on the test machine (mostly per-system command
  buffer bookkeeping), so it suits tens of systems per frame, not thousands.
* At most 128 components per archetype, 16 types per query list and 65,535 registered component types.
* At most 1,048,576 chunks (16 GiB of chunk memory) per world, because an entity's location packs the chunk id into
  20 bits.
* Bulk add, remove and destroy by query run on the main thread. The command buffer has no query-level commands.
* The tag fast path needs both archetypes to have at most 16 component types. Above that a tag change copies rows.
