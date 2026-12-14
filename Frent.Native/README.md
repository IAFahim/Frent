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
* Enableable components (`IEnableableComponent`) and dynamic buffers (`IBufferElementData`, `DynamicBuffer<T>`) follow
  Unity's model: per-row enabled bits that queries filter on, and per-entity arrays stored inline in the chunk that
  spill to the native heap. See "Enableable components and dynamic buffers" below.
* `DESIGN.md` is the API contract. Its "As built" section lists the implementation choices and the small deviations.
* `Frent.Native.Perf/results-native.md` holds the benchmark numbers. The harness mirrors `Frent.Perf`.
  `Frent.Native.Perf/results-storage-before-after.md` compares the storage rework with the previous layout.
  `results-mt.md` holds the multithreading, command buffer and system numbers (`-- --mt <label>`).
  `results-parity.md` holds the enableable-component and buffer numbers (`-- <label> --parity`).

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

## Enableable components and dynamic buffers

```csharp
struct Alive : IEnableableComponent { public int Hp; }      // rows carry an enabled bit; new rows start enabled
[InternalBufferCapacity(8)]                                  // elements stored in the chunk before spilling to the heap
struct Waypoint : IBufferElementData { public float X, Y; }

Entity e = world.CreateEntity(new Position(), new Alive { Hp = 3 });
world.SetComponentEnabled<Alive>(e, false);                 // no structural change, no row move
bool on = world.IsComponentEnabled<Alive>(e);

var alive  = world.Query().With<Position>().With<Alive>().Build();          // only rows with Alive enabled
var dead   = world.Query().WithDisabled<Alive>().Build();                   // Alive present and disabled
var all    = world.Query().WithPresent<Alive>().Build();                    // either state
var noLive = world.Query().With<Position>().Without<Alive>().Build();       // Alive absent or disabled
var raw    = world.Query().With<Alive>().WithOptions(QueryOptions.IgnoreEnabledState).Build();
int n = alive.CalculateEntityCount();                       // counts enabled rows; ...WithoutFiltering() counts all

// From jobs: ComponentLookup toggles atomically; chunk jobs ask for the query's row mask
var lookup = world.GetComponentLookup<Alive>();
lookup.SetComponentEnabled(e, true);
unsafe struct AliveChunks : IChunkJob
{
    public ComponentType Alive;
    public void Execute(in ChunkView chunk, int chunkIndexInQuery)
    {
        ulong* mask = stackalloc ulong[ChunkView.EnabledMaskWords];
        bool useMask = chunk.GetEnabledMask(mask);          // false: every row passes, no mask written
        var it = new ChunkEntityEnumerator(useMask, mask, chunk.Count);
        while (it.NextRun(out int start, out int end)) { /* rows [start, end) pass */ }
    }
}

// Buffers: the ComponentType of the element type is the buffer type
DynamicBuffer<Waypoint> path = world.AddBuffer<Waypoint>(e);
path.Add(new Waypoint { X = 1 });
Waypoint* p0 = path.AsPointer();                            // valid until the buffer grows or the entity moves
var buffers = world.GetBufferLookup<Waypoint>();            // job-callable: buffers[e].Add(...), TryGetBuffer, HasBuffer
struct Follow : IForEach<Position, DynamicBuffer<Waypoint>> // ForEach takes buffers as DynamicBuffer<E>
{
    public void Execute(ref Position pos, ref DynamicBuffer<Waypoint> path) { if (path.Length > 0) pos.X = path[0].X; }
}

// Command buffers: ecb.SetComponentEnabled<Alive>(e, false), ecb.AddBuffer<Waypoint>(e),
// ecb.AppendToBuffer(e, new Waypoint()); the parallel writer has the same with a sort key and a ComponentType.
```

* Queries skip disabled rows in `ForEach`, `ScheduleParallelForEach`, entity counts and bulk operations by query. A
  chunk whose rows all pass runs the ordinary loop; a chunk with no passing row is skipped from its per-chunk disabled
  count without reading the bits. Chunk jobs get whole chunks and decide with `GetEnabledMask`.
* A buffer starts inline in the chunk. When it grows past the inline capacity its elements move to one block from the
  world's allocator. Moving the entity copies the 16-byte header and the inline bytes, never the heap block. The block
  is freed when the buffer is removed, the entity is destroyed or the world is disposed.
* `GetComponent<T>`, `SetComponent<T>`, `CreateEntity<T..>` and `AddComponent<T>(e, value)` throw for buffer types; use
  `AddBuffer`, `GetBuffer` and `BufferLookup`.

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

## Async jobs and dependency tracking

The `Schedule*` calls start a job on the thread pool and return a `JobHandle` at once. The blocking calls above stay as
they are.

```csharp
// The world tracks what each job reads and writes, so the second job waits for the first one by itself.
JobHandle move = moving.ScheduleForEach<Move, Position, Velocity>(default);          // writes Position, Velocity
JobHandle damp = moving.ScheduleForEach<Damp, Velocity, Position>(default);          // runs after move
JobHandle cull = living.Schedule(new Reap { Writer = ecb.AsParallelWriter(), Health = ComponentType<Health>.Value },
                                 ComponentAccess.Read<Health>());                    // may run next to both
world.CreateEntity(new Bullet());       // another archetype: does not wait for any of the jobs
damp.Complete();                        // runs it here if no thread has started it yet, else waits
cull.Complete();
ecb.Playback(ref world);                // complete the jobs that record into a buffer before playing it back
world.CompleteAllJobs();                // end of frame: wait for the rest and rethrow anything they threw
```

* `JobHandle` is a blittable pointer plus generation; `default` is complete. `IsCompleted` is job-callable.
  `Complete()` runs the job (and any dependency nobody started) on the calling thread or waits for the thread that runs
  it, then rethrows the job's exceptions, and those of finished dependencies that nobody saw, in one `AggregateException`.
  Each exception is thrown once.
* `JobHandle.CombineDependencies(a, b)` (also three handles, a pointer and count, or a span) gives one handle for
  several jobs; `JobHandle.CompleteAll` completes several.
* Entry points: `query.Schedule(chunkJob, access, dependsOn)`, `query.ScheduleForEach<TJob, T1..T4>` and
  `ScheduleForEachWithEntity`, `world.ScheduleParallelFor(job, count, access, dependsOn)`, and
  `NativeJobs.Schedule(job, count, dependsOn)` for work that no world tracks. Each has an overload that takes
  `ScheduleOptions`. The query's chunk list is copied when the job is scheduled. `ScheduleForEach` applies the query's
  enabled-state filter row by row at run time, exactly like `ScheduleParallelForEach`; a scheduled chunk job sees the
  query through `ChunkView.GetEnabledMask`.
* `ComponentAccess` lists the types a job reads and writes (up to 32 each): `ComponentAccess.Read<T>()`, `Write<T>()`,
  `FromQuery(desc)`, `AndRead`, `AndWrite`, `|`. `FromQuery` reads the same types as `SystemDesc.ReadQuery`: All, Any,
  WithDisabled, WithPresent and the enableable Without types (their enable bits), unless the query ignores the enabled
  state. A job waits for the last writer of every type it reads and for the last
  writer and the readers of every type it writes. ForEach jobs use the query's types as reads and their `T1..T4` as
  writes, plus an optional extra set, for example types read through a `ComponentLookup`. An empty set means "touches
  everything": the job waits for every job in flight and every later job waits for it.
* Structural changes (create, destroy, add, remove, bulk changes by query, command buffer playback) complete only the jobs
  whose types or query types meet the archetypes being changed. Jobs on other archetypes keep running. The check is one
  null check and one counter read when no job is in flight.
* Writes that move nothing complete only the jobs that read or write their type (or touch everything):
  `world.SetComponentEnabled<T>`, `world.GetBuffer<T>` (growing a buffer may reallocate memory a job reads), and the
  command buffer's `SetComponent`, `SetComponentEnabled` and `AppendToBuffer`. A job counts as reading a type when its
  access set or its query names it, enable-bit filters included. The `ComponentType` overloads
  (`SetComponentEnabled(e, type, on)`, `GetBuffer<T>(e, type)`), `ComponentLookup`, `BufferLookup` and a
  `DynamicBuffer<T>` kept from before the job was scheduled are job-callable and complete nothing: call
  `world.CompleteJobs(ComponentAccess.Write(type))` first when you use them on the main thread while jobs run. The
  completing calls must not be made from inside a job.
* `world.CompleteJobs(access)` completes the jobs that conflict with an access set, for example before main-thread
  component reads. `world.CompleteAllJobs()` completes everything and rethrows unobserved exceptions.
  `world.JobsInFlight` counts unfinished jobs. `Dispose` completes all jobs first.
* After warm-up, `Schedule` and `Complete` allocate nothing on `net8.0`/`net10.0`. Job records, continuation nodes and
  the ready queue live in native memory with generation counters, so a stale handle reads as complete.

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

## System groups and playback points

`SystemPipeline` arranges systems the way Unity's system groups do. Groups are empty structs that implement
`ISystemGroup`; attributes place systems and groups and order them. The pipeline sorts the tree once, caches the plan
and runs it every `Update`.

```csharp
[UpdateInGroup(typeof(SimulationGroup))]                       public struct PhysicsGroup : ISystemGroup { }
[UpdateInGroup(typeof(SimulationGroup)), UpdateAfter(typeof(PhysicsGroup))] public struct AiGroup : ISystemGroup { }

[UpdateInGroup(typeof(PhysicsGroup), OrderFirst = true)] struct Integrate : ISystem { ... }
[UpdateInGroup(typeof(AiGroup)), UpdateBefore(typeof(Steer))] struct Sense : ISystem { ... }

struct Spawner : ISystem
{
    public PlaybackPoint EndSim; public Archetype Arch;
    public void Update(ref SystemContext ctx) => ctx.GetCommandBuffer(EndSim).CreateEntity(Arch);
}

using var pipeline = new SystemPipeline();
var endSim = pipeline.GetPlaybackPoint<EndSimulationCommandBuffer>();
pipeline.Add(new Integrate { ... }, SystemDesc.FromQuery(bodies.Desc).Write<Position>());
pipeline.Add(new Sense { ... }, desc);
pipeline.Add(new Spawner { EndSim = endSim, Arch = arch }, default);   // no group attribute: SimulationGroup
pipeline.Update(world);                       // or pipeline.Update<SimulationGroup>(world) for one phase
```

* The built-in root groups run `InitializationGroup`, `SimulationGroup`, `PresentationGroup`. Each has
  `Begin…CommandBuffer` (first) and `End…CommandBuffer` (last) playback points, created on first use.
* `OrderFirst` and `OrderLast` win over `UpdateBefore`/`UpdateAfter`. An order against a system in another group moves
  the two groups. A cycle throws with the names. An unknown target or a contradiction ends up in `Warnings`.
* Consecutive systems in one group form a segment that runs on a `SystemScheduler`, so the ones that do not conflict run
  at the same time; declared orders inside the segment are kept. `GetExecutionOrder()` shows the sorted plan.
* `ctx.GetCommandBuffer(point)` records into a playback point. The point replays the buffers of the systems after it
  first and of those before it last, so commands from a later system play at the next update. A job that writes into
  such a buffer goes to `ctx.AddJobHandleForProducer(handle)`; the point completes it before playing.
* `ctx.CommandBuffer` still plays at the end of the system's segment.
* Before a system starts, the pipeline completes only the async jobs that touch the types in its `SystemDesc`.
* The plan is rebuilt after an `Add`; system state and recorded commands survive. `Update` allocates nothing after
  warm-up. Numbers are in `Frent.Native.Perf/results-pipeline.md` (`--pipeline` mode).

## Cleanup components

A component struct that implements the empty `ICleanupComponent` interface survives destruction. Destroying an entity
that holds one keeps the entity alive with only its cleanup components plus the `CleanupEntity` tag, so a system can
find it, release what it owns and then remove the cleanup component, which frees the entity for real.

```csharp
struct NativeHandle : ICleanupComponent { public long Id; }

Entity e = world.CreateEntity(new Position(), new NativeHandle { Id = 42 });
world.DestroyEntity(e);                 // e still exists: NativeHandle + CleanupEntity, Position is gone
world.DestroyEntity(e);                 // no-op

NativeQuery dead = world.Query().With<NativeHandle>().With<CleanupEntity>().Build();
foreach (ChunkView chunk in dead.GetChunkIterator()) { /* release chunk.GetComponents<NativeHandle>(...)[i].Id */ }
world.RemoveComponent<NativeHandle>(dead); // last cleanup component removed: the entities are freed
```

* The pending entity keeps its handle and version, still counts in `EntityCount` and `Exists` returns true.
* Live code usually filters with `Without<CleanupEntity>()` when it queries a cleanup type.
* Adding a non-cleanup component to a pending entity throws; adding or setting cleanup components is allowed.
* `CleanupEntity` cannot be added or removed by user code, or used to build an archetype; queries may use it.
* The same rules hold for `DestroyEntities(query)`, bulk remove by query and command buffer playback (a destroy and a
  later remove of the last cleanup component in one buffer free the entity in one step).
* A cleanup component may also be enableable. Its enabled state survives the destroy, a disabled cleanup component
  still keeps the entity alive, and queries see pending entities with the usual enabled-state rules (`With<C>` only
  while C is enabled, `WithDisabled<C>`, `WithPresent<C>`).
* A dynamic buffer is a cleanup buffer when its element type implements `ICleanupComponent`
  (`struct Handle : IBufferElementData, ICleanupComponent`). Destroying the entity frees the heap of its other buffers
  and keeps the cleanup buffers' contents; the entity's buffers are freed when it is freed for real.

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
| `EntityQuery`, `EntityQueryBuilder` | `NativeQuery`, `QueryBuilder` / `QueryDesc` (All, None, Any, Disabled, Present) |
| `IJobEntity` / `SystemAPI.Query` foreach | `IForEach<T1..T4>`, `IForEachWithEntity<T1..T4>` with `query.ForEach` |
| `IJobChunk` | `IChunkJob` with `query.RunChunks` / `query.ScheduleParallel` |
| Change filters (`DidChange`, `SetChangedVersionFilter`) | `ChunkView.DidChange(type, sinceVersion)`, `MarkChanged`, `world.GlobalVersion` |
| `ComponentLookup<T>` | `ComponentLookup<T>` |
| `EntityCommandBuffer`, `.AsParallelWriter()` with sort keys | `EntityCommandBuffer`, `.AsParallelWriter()` with sort keys |
| `ISystem`, `JobHandle` dependencies between systems | `ISystem`, `SystemDesc`, `SystemScheduler`, `DependencyHandle` |
| `ComponentSystemGroup`, `[UpdateInGroup]`, `[UpdateBefore]`, `[UpdateAfter]`, `OrderFirst`/`OrderLast` | `ISystemGroup`, same attribute names, `SystemPipeline` |
| `InitializationSystemGroup`, `SimulationSystemGroup`, `PresentationSystemGroup` | `InitializationGroup`, `SimulationGroup`, `PresentationGroup` |
| `EntityCommandBufferSystem` (`EndSimulationEntityCommandBufferSystem`, …), `AddJobHandleForProducer` | `ICommandBufferPoint` (`EndSimulationCommandBuffer`, …), `ctx.GetCommandBuffer(point)`, `ctx.AddJobHandleForProducer` |
| `JobHandle`, `IJobChunk.Schedule`, `CompleteDependency` | `JobHandle`, `query.Schedule` / `ScheduleForEach`, `ComponentAccess`, `world.CompleteJobs` |
| `IJobParallelFor` | `IParallelForJob` with `NativeJobs.ParallelFor` |
| `IEnableableComponent`, `SetComponentEnabled`, `IsComponentEnabled` | same names, on `NativeWorld`, `ComponentLookup<T>`, `ChunkView` and the command buffer |
| `WithDisabled`, `WithPresent`, `EntityQueryOptions.IgnoreComponentEnabledState` | `WithDisabled`, `WithPresent`, `QueryOptions.IgnoreEnabledState` |
| `IJobChunk` arguments `useEnabledMask` / `chunkEnabledMask`, `ChunkEntityEnumerator` | `ChunkView.GetEnabledMask(ulong*)` (returns useMask), `ChunkEntityEnumerator` |
| `IBufferElementData`, `DynamicBuffer<T>`, `[InternalBufferCapacity]` | same names |
| `BufferLookup<T>`, `BufferAccessor<T>`, `ecb.AppendToBuffer` | `BufferLookup<T>`, `ChunkView.GetBufferAccessor<T>`, `ecb.AppendToBuffer` |
| Cleanup components (`ICleanupComponentData`, `ICleanupBufferElementData`, `CleanupEntity`) | `ICleanupComponent` (on a component, or on a buffer element type), `CleanupEntity` |
| Shared components, blob assets | not implemented |

Some behaviour differs from Unity:

* Removing an entity fills its row with the archetype's last row, so every chunk except the last is full.
* A chunk holds as many entities as fit in 16 KiB (576 for a 24-byte row), with no cap of 128.
* `chunk.Entities[i]` builds the `Entity` from the 4-byte index stored in the chunk and the version in the entity
  table. `chunk.Entities.Indices` is the raw `int*` index column.
* Systems declare their access by hand in a `SystemDesc`; nothing checks that a system stays inside it. Safety handles
  do not exist here. `ScheduleParallel` blocks until the job is done; the async `Schedule*` calls return a `JobHandle`,
  and the world derives their dependencies from the `ComponentAccess` you declare, which nothing checks either.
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
  `EntityCommandBuffer.ParallelWriter` (with the `ComponentType` overloads, `ForThread`), `SystemDesc.ConflictsWith`,
  `DependencyHandle.IsCompleted`, `JobHandle.IsCompleted` and `ComponentAccess` (a blittable struct).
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
* Shared components, blob assets and safety handles (job conflict detection) are not implemented.
  The system scheduler trusts each `SystemDesc`.
* Enableable components: at most 48 enabled-state constraints per query (16 per list). Bulk add, remove and destroy
  on a query that filters rows move the passing entities one at a time; only queries whose chunks pass whole use the
  chunk fast paths. Chunk jobs (`RunChunks`, `ScheduleParallel`, `GetChunk`) are not filtered for you.
* Dynamic buffers: a `DynamicBuffer<T>` handle and pointers from `AsPointer` become invalid when the entity changes
  archetype (inline storage moves) or the buffer grows. Nothing detects a stale handle. A buffer column may take at most
  half a chunk. The command buffer can add a buffer and append to it but cannot set or clear a whole buffer.
* There is no per-entity change filter, only per-chunk per-column versions. Queries have no built-in change or order filters.
* Queries and archetypes are never freed before the world is disposed. Empty chunks are pooled until `TrimFreeChunks()`.
* `ScheduleParallel` on the `netstandard2.1` build allocates one small object per helper thread, through the
  `WaitCallback` overload. The `net8.0` and `net10.0` builds do not allocate.
* `SystemScheduler` and `SystemPipeline` are .NET-side orchestration, not a Burst path. On the `netstandard2.1` build
  the scheduler allocates a small work item each time it wakes a pool thread. A run costs about 17 ns per empty system on
  one thread and about 130 ns per empty system with helpers on the test machine (`results-pipeline.md`).
* The scheduler decides whether a system is worth a helper thread from its measured run time in earlier runs, so a
  system that is usually tiny and suddenly slow runs on the threads already working for that update.
* At most 128 components per archetype, 16 types per query list and 65,535 registered component types.
* At most 1,048,576 chunks (16 GiB of chunk memory) per world, because an entity's location packs the chunk id into
  20 bits.
* The async job system runs on the .NET thread pool, not on Unity's job system. Blocking calls
  (`ScheduleParallel`, `ForEach`, `GetComponent`, `SetComponent`, `ComponentLookup` on the main thread) do not wait for
  async jobs: call `CompleteJobs(access)` first. Systems run by `SystemScheduler` and `SystemPipeline` do: each completes
  the in-flight jobs that touch its declared types before it starts. Jobs from `NativeJobs.Schedule` are not tracked by any
  world. A command buffer that jobs record into must have those jobs completed before `Playback`.
* An empty async job costs about 0.6 to 1 microsecond end to end on the test machine (see
  `Frent.Native.Perf/results-jobs.md`), so a job should cover at least tens of microseconds of work.
* Bulk add, remove and destroy by query run on the main thread. The command buffer has no query-level commands.
* The tag fast path needs both archetypes to have at most 16 component types. Above that a tag change copies rows.
