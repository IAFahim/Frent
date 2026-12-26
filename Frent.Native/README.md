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
* A transform hierarchy in the style of Unity's (`LocalTransform`, `PostTransformMatrix`, `Parent`, `Child`,
  `LocalToWorld`) with its own blittable math types laid out like Unity.Mathematics. See "Transforms" below.
* World save and load (`WorldSerializer`): a versioned binary stream that loads into another process even when it
  registered its component types in another order, with entity ids remapped, buffers, enabled bits and blob assets.
  See "Saving and loading worlds" below.
* `DESIGN.md` is the API contract. Its "As built" section lists the implementation choices and the small deviations.
* `Frent.Native.Perf/results-native.md` holds the benchmark numbers. The harness mirrors `Frent.Perf`.
  `Frent.Native.Perf/results-storage-before-after.md` compares the storage rework with the previous layout.
  `results-mt.md` holds the multithreading, command buffer and system numbers (`-- --mt <label>`).
  `results-parity.md` holds the enableable-component and buffer numbers (`-- <label> --parity`).
  `results-prefab.md` holds the instantiate, linked-group, singleton and blob numbers (`-- <label> --prefab`).
  `results-transforms.md` holds the transform hierarchy numbers (`-- --transforms <label>`).
  `results-serialize.md` holds the save and load numbers (`-- --serialize <label>`).


## Documentation

The user guide is in [docs/native](../docs/native/index.md). This README is the design-level summary; the guide explains
each part with samples that build and run. The pages, in reading order:

<!-- native-doc-pages -->

**Start here**

- [Overview](../docs/native/index.md): what Frent.Native is, when to use it, and its status
- [Installation](../docs/native/installation.md): reference the library on .NET, or install the Unity package
- [Getting started](../docs/native/getting-started.md): a world, entities, a query and a job, step by step
- [Core concepts](../docs/native/concepts.md): archetypes, chunks, entity handles, versions, threads and limits

**Guides**

- [Components](../docs/native/components.md): tags, enableable components, buffers, shared, chunk and cleanup components
- [Queries](../docs/native/queries.md): building queries, typed queries, change filters, singletons and bulk changes
- [Jobs](../docs/native/jobs.md): per-entity and per-chunk jobs, parallel and async jobs, lookups, the IJobEntity generator
- [Command buffers](../docs/native/command-buffers.md): deferred structural changes from the main thread and from jobs
- [Systems](../docs/native/systems.md): systems, the scheduler, groups, ordering and playback points
- [Job safety](../docs/native/job-safety.md): the checks a Debug build makes, and what they miss
- [Prefabs and blob assets](../docs/native/prefabs-and-blobs.md): prefabs, linked entity groups and read-only blob assets
- [Transforms](../docs/native/transforms.md): the transform hierarchy and its math types
- [Saving and loading](../docs/native/serialization.md): saving and loading a world or part of one

**Unity**

- [The Unity Way: One Source on Unity 7 and .NET 10](../docs/native/unity-entities.md): write once in modern unmanaged Unity 7 ECS syntax and run unchanged on Unity 7 Burst and .NET 10
- [Unity](../docs/native/unity.md): the com.frent.native package: scheduling, systems, Burst rules, Editor safety

**Reference**

- [Performance](../docs/native/performance.md): measured numbers from the result files in the repository
- [Moving from Frent to Frent.Native](../docs/native/migration.md): moving code from managed Frent to Frent.Native
- [Frent.Native API reference](../docs/native/api-reference.md): every public type and member

<!-- /native-doc-pages -->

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

## Typed queries

`world.Query<T1, ...>()` (one to six types) builds a `NativeQuery<T1, ...>` that knows the types it hands out. Per-entity
jobs then need no type arguments, and `Chunks` gives typed spans over runs of matching rows.

```csharp
NativeQuery<Position, Velocity> moving = world.Query<Position, Velocity>().Without<Frozen>().Build();

moving.ForEach(new Move { Dt = 1 / 60f });            // same as moving.Query.ForEach<Move, Position, Velocity>(ref job)
moving.ScheduleParallelForEach(new Move { Dt = 1 / 60f });
JobHandle h = moving.ScheduleForEach(new Move { Dt = 1 / 60f });

foreach (var (pos, vel) in moving.Chunks)             // Span<Position>, Span<Velocity> of equal length
    for (int i = 0; i < pos.Length; i++) pos[i].X += vel[i].X;

foreach (var run in moving.Chunks)                    // the run also gives entities and its chunk
    for (int i = 0; i < run.Length; i++) Use(run.EntityAt(i), ref run.Span1[i]);
```

* A run is a stretch of consecutive rows in one chunk that pass the query's enabled-state constraints and change filter,
  so the loop body needs no checks. Each visited chunk's columns of the query's types are marked changed, like `ForEach`.
* The builder takes the same filters as `QueryBuilder` (`With`, `Without`, `WithAny`, `WithDisabled`, `WithPresent`,
  `WithChangeFilter`, shared components, options). `With<T>()` on a typed builder adds a filter only.
* `NativeQuery<...>` is one handle wide and converts to `NativeQuery` for every other API. `WithChangeVersion`,
  `WithSharedComponentFilter` and `WithoutFilter` return typed copies. `new NativeQuery<T>(query)` wraps an untyped query
  and checks that it requires each type.
* `Chunks` runs on the main thread and only over plain data columns (no tags, buffers, shared or chunk components); use
  `ForEach` for buffers. No structural change may happen while it enumerates.

Typed chunk jobs do the same work on other threads. The query captures the component types, applies the enabled mask
and marks the columns changed, so the job holds only its own data:

```csharp
struct MoveRuns : IChunkJob<Position, Velocity>
{
    public float Dt;
    public void Execute(in ChunkRun<Position, Velocity> run, int chunkIndexInQuery)
    {
        var (pos, vel) = run;
        for (int i = 0; i < pos.Length; i++) pos[i].X += vel[i].X * Dt;
    }
}

var moving = world.Query<Position, Velocity>().ReadOnly<Velocity>().Build();
moving.RunChunks(new MoveRuns { Dt = dt });                  // calling thread
moving.ScheduleParallelChunks(new MoveRuns { Dt = dt });     // all cores, blocks
JobHandle h = moving.ScheduleChunks(new MoveRuns { Dt = dt }); // async, tracked by the world
```

* `ScheduleChunks` declares the query's types as reads and the type arguments as writes, so the world orders it after
  conflicting jobs. Pass an extra `ComponentAccess` for what the job reaches through lookups.
* `ReadOnly<T>()` on the typed builder marks a type argument as only read: chunk runs and chunk jobs leave its columns'
  change versions alone and `ScheduleChunks` declares a read, so other readers run at the same time. `ForEach` still
  marks every column it passes by ref.
* In a quick check over 1M entities, `RunChunks` and `ScheduleParallelChunks` ran as fast as the equivalent hand-written
  `IChunkJob`, and `Chunks` as fast as `ForEach`.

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
// ecb.AppendToBuffer(e, new Waypoint()), ecb.ClearBuffer<Waypoint>(e), ecb.SetBuffer<Waypoint>(e, span);
// the parallel writer has the same with a sort key and a ComponentType. SetBuffer stores the elements as one block
// and playback sizes the buffer once.
```

* Queries skip disabled rows in `ForEach`, `ScheduleParallelForEach`, entity counts and bulk operations by query. A
  chunk whose rows all pass runs the ordinary loop; a chunk with no passing row is skipped from its per-chunk disabled
  count without reading the bits. Chunk jobs get whole chunks and decide with `GetEnabledMask`.
* A buffer starts inline in the chunk. When it grows past the inline capacity its elements move to one block from the
  world's allocator. Moving the entity copies the 16-byte header and the inline bytes, never the heap block. The block
  is freed when the buffer is removed, the entity is destroyed or the world is disposed.
* `GetComponent<T>`, `SetComponent<T>`, `CreateEntity<T..>` and `AddComponent<T>(e, value)` throw for buffer types; use
  `AddBuffer`, `GetBuffer` and `BufferLookup`.

## Chunk components

A chunk component stores one value per chunk, shared by every entity in that chunk (per-chunk bounds, LOD state, a
"last processed" tick). It takes part in archetype identity like a tag but costs no per-entity space: the value sits in
the chunk itself, in front of the entity column. Values belong to chunks: an entity that moves (destroy swap-back,
structural change) sees the value of the chunk it lands in, and a new chunk starts at default, except that a chunk
opened to receive entities moved from another archetype copies the source chunk's values of the chunk components both
have.

```csharp
struct ChunkBounds { public float MinX, MaxX; }

ComponentType bounds = ChunkComponentType<ChunkBounds>.Value;   // capture on the main thread for jobs
world.AddChunkComponent<ChunkBounds>(e);                        // structural; e sees its new chunk's value
world.SetChunkComponent(e, new ChunkBounds { MaxX = 10 });      // every entity in e's chunk sees it; bumps the version
ref ChunkBounds b = ref world.GetChunkComponent<ChunkBounds>(e);

var query = world.Query().With<Position>().WithChunkComponent<ChunkBounds>().Build();
world.AddChunkComponent(world.Query().With<Position>().Build(), new ChunkBounds());  // bulk; the value goes to every receiving chunk
world.SetChunkComponent(query, new ChunkBounds());              // write every chunk that holds a matching entity

unsafe struct ComputeBounds : IChunkJob
{
    public ComponentType Position, Bounds;
    public void Execute(in ChunkView chunk, int chunkIndexInQuery)
    {
        Position* p = chunk.GetComponents<Position>(Position);
        var r = new ChunkBounds { MinX = float.MaxValue, MaxX = float.MinValue };
        for (int i = 0; i < chunk.Count; i++) { r.MinX = Math.Min(r.MinX, p[i].X); r.MaxX = Math.Max(r.MaxX, p[i].X); }
        chunk.SetChunkComponent(Bounds, r);                     // or ref chunk.GetChunkComponent<ChunkBounds>(Bounds) + MarkChanged
    }
}
query.ScheduleParallel(new ComputeBounds { Position = ComponentType<Position>.Value, Bounds = bounds });

// command buffers: the value is written to the entity's final chunk
ecb.AddComponent(e, bounds, new ChunkBounds { MaxX = 1 });     // or ecb.AddChunkComponent(e, value) on the main thread
ecb.SetComponent(e, bounds, new ChunkBounds { MaxX = 2 });
```

* `ChunkComponentType<T>` is its own type: `ComponentType<T>` of the same struct is an ordinary per-entity component, so
  `ForEach` never passes a chunk value. Read it in a chunk job or through the world.
* Chunk components work next to enableable components and dynamic buffers in one archetype. Bulk operations by a query
  that filters rows by their enabled state only touch the chunks of passing entities: bulk set skips a chunk whose rows
  all fail the filter.
* The chunk's change version for the type is bumped by every write through the API (not through a `ref`) and whenever
  entities arrive in the chunk, since the set of entities sharing the value changed.

## Shared components

A shared component groups entities into chunks by value (render mesh and material, team, LOD bucket, spatial cell).
The value is part of archetype identity: entities with equal values share archetypes and chunks, entities with different
values never share a chunk, and the value is stored once per world. A query can be filtered by value; it then matches
only the archetypes holding that value, so the chunks of other values are never visited and the filter costs nothing per
chunk. Values are compared bytewise (padding bytes included) and interned per world; index 0 is always the all-zero
default value. A value is reference counted by the archetypes that hold entities with it: when its last entity leaves
(remove, set, destroy, bulk change, command buffer playback) the value is released and its slot reused, so a long-running
world does not accumulate dead values. `InternSharedValue` pins a value (to keep its index stable while no entity holds
it) until `ReleaseSharedValue`.

```csharp
struct Team : ISharedComponentData { public int Id; }   // the marker makes ComponentType<Team> a shared type
struct Lod { public int Level; }                          // any struct works through SharedComponentType<Lod>

world.AddSharedComponent(e, new Team { Id = 2 });        // one move straight to the value's chunks
world.SetSharedComponent(e, new Team { Id = 3 });        // moves e to the archetype of Id = 3 (same chunk layout)
Team t = world.GetSharedComponent<Team>(e);
int index = world.GetSharedComponentIndex<Team>(e);       // equal index = same chunks
world.RemoveSharedComponent<Team>(e);

// filter by value: other values' chunks are never visited
var red = world.Query().With<Position>().WithSharedComponentFilter(new Team { Id = 1 }).Build();
var byTeam = world.Query().With<Position>().WithSharedComponent<Team>().Build();
for (int id = 0; id < teams; id++)
{
    byTeam.SetSharedComponentFilter(new Team { Id = id });   // re-points this handle; the variant is cached per value
    byTeam.ScheduleParallel(new Steer { /* ... */ });
}
byTeam.ResetFilter();

// bulk: a value change relabels whole chunks, no row is copied
world.SetSharedComponent(red, new Team { Id = 4 });
world.AddSharedComponent(world.Query().With<Position>().Build(), new Lod { Level = 1 });

// in a chunk job (no locks; read from the world's value store)
Team team = chunk.GetSharedComponent<Team>(teamType);       // teamType = SharedComponentType<Team>.Value
ecb.SetSharedComponent(e, new Team { Id = 5 });            // command buffers and parallel writers too
```

* `SharedComponentType<T>.Value` is the shared type of any struct; for a struct that implements `ISharedComponentData` it
  is `ComponentType<T>.Value`, so `AddComponent(e, value)`, `CreateEntity(..., value)` and the command buffer's
  `AddComponent`/`SetComponent` take the shared path for it. For a plain struct it is a separate type, so the same
  struct can be a regular and a shared component at once. `GetComponent<T>` / `SetComponent<T>` refuse a shared type.
* `SetSharedComponentFilter` mutates the `NativeQuery` handle (call it on a variable or a non-readonly field). The first
  use of a value matches the archetypes once (O(archetypes)); later switches back to it are a hash lookup. Other handles
  of the same query are not affected. A query holds at most eight value filters (`SetSharedComponentFilter<T1, T2, T3>`,
  `AddSharedComponentFilter<T>`, or `WithSharedComponentFilter` on the builder). A filter on a value no entity has
  matches nothing until entities with it appear; it names the value by its bytes, not by its index, so it keeps working
  when the value is released and comes back in another slot. A raw value index (`QueryDesc.WithSharedComponentFilter`)
  must name a value in use.
* Bulk `AddSharedComponent(query, value)` / `SetSharedComponent(query, value)` honour the query's change filter: only
  entities of chunks that pass move (whole archetypes relabel when all their chunks pass). The same holds for bulk
  `AddChunkComponent(query, value)` and `SetChunkComponent(query, value)`.
* Each distinct value is its own archetype, so it takes at least one chunk (16 KiB) while entities hold it. Many
  values with few entities each use a lot of chunk memory.
* Value changes are structural: the store and the archetype graph grow only on the main thread (world calls, command
  buffer playback, filter changes); jobs read values without locks.

## Change filters

Every chunk keeps one change version per column. A query with a change filter skips the chunks whose filtered columns
were not written after a version you give it. The version lives on the query handle, so many users of one cached query
can each keep their own.

```csharp
var moved = world.Query().With<Position>().WithChangeFilter<Position>().Build();
uint since = world.GlobalVersion;
world.IncrementVersion();
// ... systems and jobs write Position ...
moved.WithChangeVersion(since).ForEach<Redraw, Position>(ref redraw);   // only chunks whose Position column changed
```

* A chunk passes when at least one of the query's change-filter columns has a version newer than the handle's
  `ChangeVersion` (wrap-around safe). An archetype that has none of the change-filter types never passes.
* Writes that mark a column: structural changes and creation (every column of the destination chunk), `SetComponent`,
  `ForEach` and the parallel ForEach variants (the columns they pass by ref), `ComponentLookup` writes, command buffer
  `SetComponent`, `SetComponentEnabled` and `ChunkView.MarkChanged`. A `ref` from `GetComponent` or a raw column pointer
  does not mark; call `MarkChanged` after such writes.
* `ForEach`, `ForEachWithEntity`, every `ScheduleParallel*` variant, `RunChunks`, `GetChunkIterator`, the counts,
  `IsEmpty`, `DestroyAll` and bulk add or remove by query skip rejected chunks. Chunk jobs keep their flat-list chunk
  index. `GetChunk(i)` does not filter; a job can call `query.DidChunkChange(chunk)`.
* It combines with enableable components: a row passes when its chunk passes the change filter and the row passes the
  enabled-state filters.
* In a system, use `query.WithChangeVersion(ctx.LastSystemVersion)` to see what changed since the system last ran (see
  Systems).

## Parallel jobs and command buffers

`ScheduleParallel`, `ScheduleParallelForEach`, `ScheduleParallelForEachWithEntity` and `NativeJobs.ParallelFor` cut the
work (chunks, or entities when there are few chunks) into one contiguous part per thread. Each thread starts on its own
part, so repeated calls over the same query keep each core's chunks in its cache, and takes batches from the other parts
once its own is done. Helpers are a small pool of dedicated threads that keep polling for 50 µs after a call, so
back-to-back calls do not pay for waking them. The calling thread works too and the call returns when everything is
done. `ScheduleOptions` sets the thread cap (`MaxThreads`, default `Environment.ProcessorCount`), the minimum work per
thread (`MinItemsPerThread`, default 16,384 entities, so a small query runs inline unless helpers are still awake from a
call just before; those join from 1/8 of it) and the number of batches per thread (`BatchesPerThread`, default 8).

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

A command buffer also takes a query in place of an entity: `AddComponent(query, value)`, `AddComponent<T>(query)`,
`RemoveComponent<T>(query)`, `SetComponent(query, value)`, `SetComponentEnabled<T>(query, enabled)` and
`DestroyEntity(query)`. These run on the main thread. They read the query when you call them, filters included, and
record one command per matching entity, so the commands group with the rest and an entity still moves once. To walk
the matches yourself, `foreach (Entity e in query.Entities)` allocates nothing, and `query.CopyEntitiesTo(span)` fills
a span sized with `CalculateEntityCount()`.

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
* Entry points: `query.Schedule(chunkJob, access, dependsOn)`, `query.ScheduleForEach<TJob, T1..T6>` and
  `ScheduleForEachWithEntity`, `world.ScheduleParallelFor(job, count, access, dependsOn)`, and
  `NativeJobs.Schedule(job, count, dependsOn)` for work that no world tracks. Each has an overload that takes
  `ScheduleOptions`. The query's chunk list is copied when the job is scheduled. `ScheduleForEach` applies the query's
  enabled-state filter row by row at run time, exactly like `ScheduleParallelForEach`; a scheduled chunk job sees the
  query through `ChunkView.GetEnabledMask`.
* `ComponentAccess` lists the types a job reads and writes (up to 32 each): `ComponentAccess.Read<T>()`, `Write<T>()`,
  `FromQuery(desc)`, `AndRead`, `AndWrite`, `|`. `FromQuery` reads the same types as `SystemDesc.ReadQuery`: All, Any,
  WithDisabled, WithPresent and the enableable Without types (their enable bits), unless the query ignores the enabled
  state. A job waits for the last writer of every type it reads and for the last
  writer and the readers of every type it writes. ForEach jobs use the query's types as reads and their `T1..T6` as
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

## Job safety checks (Debug builds)

Debug builds of Frent.Native define `FRENT_SAFETY` (`JobSafety.Enabled` tells which build you have). They check, per
world and per component type, what every scheduled job reads and writes until it is completed, and throw
`InvalidOperationException` with the job, system and type names when code would race with it. Release builds compile
all of it away: no field, branch or call is left.

Like Unity's safety system, a job holds its access from `Schedule` until something completes it, even when it has
already finished, so a race that timing happened to avoid is still reported. These complete a job: `JobHandle.Complete`
on it, on a handle combined from it, or on a job that depends on it; `JobHandle.CompleteAll`; `world.CompleteJobs(access)`
for the jobs that conflict with `access`; `world.CompleteAllJobs()`; and a structural change or a syncing write
(`SetComponentEnabled<T>`, `GetBuffer<T>`, command buffer playback) for the jobs it waits for.

What throws:

* Main-thread access to a type that an uncompleted job conflicts with: `GetComponent<T>`, `TryGetComponent<T>`,
  `IsComponentEnabled<T>` and the singleton and chunk-component reads while a job writes the type; `SetComponent<T>`,
  `SetSingleton`, `GetSingletonRW` and `SetChunkComponent<T>` while a job reads or writes it. Blocking runs
  (`ForEach`, `ScheduleParallelForEach`, `RunChunks`, `ScheduleParallel`, `NativeJobs.ParallelFor`) check their
  query's types (ForEach types as writes) and the lookups in the job struct the same way.
* A lookup used outside a job (on the main thread, or in a blocking run) while an uncompleted job writes its type, or,
  for a writable lookup, reads it. The copy of a lookup inside a scheduled job is marked as running in that job and
  is not checked against it.
* Scheduling a job that conflicts with an uncompleted job it does not depend on. World jobs depend on each other
  automatically, so this catches jobs from `NativeJobs.Schedule` (which no world tracks) whose `ComponentLookup` or
  `BufferLookup` fields reach a world's types: pass the earlier `JobHandle` as `dependsOn`.
* A structural change (or a syncing write) on types that an uncompleted `NativeJobs.Schedule` job uses through a lookup:
  the world cannot wait for such a job. `world.Dispose()` throws while one is uncompleted.
* A world job whose struct holds a writable lookup of a type its `ComponentAccess` does not write, or a read-only
  lookup of a type it does not declare at all. ForEach jobs declare their `T1..T6` as writes and the extra access set.
* Writes through a read-only lookup: `ComponentLookup.SetComponent`, `SetComponentEnabled`, `BufferLookup.SetBufferEnabled`,
  and every change to a `DynamicBuffer<T>` taken from a read-only `BufferLookup` (`Add`, `Clear`, `Resize`, ...).
  In Release builds a read-only lookup only skips the change-version bump.
* A scheduled chunk job (`query.Schedule`) that reads a column (`GetComponents`, `GetComponentsRaw`,
  `GetBufferAccessor`, chunk components) of a type its `ComponentAccess` does not declare, or writes one
  (`MarkChanged`, `SetComponentEnabled`, `SetChunkComponent`) it does not declare as written. An empty access set
  ("everything") is not checked. The error is thrown from the job and rethrown by `Complete`.
* `EntityCommandBuffer.Playback` or `Dispose` while an uncompleted job holds the buffer (or its `ParallelWriter`) in
  its struct.
* A system (run by `SystemScheduler` or `SystemPipeline`) whose `Update` touches a type its `SystemDesc` does not
  declare: main-thread reads and writes, lookups it creates, the access sets and lookups of the jobs it schedules,
  and the types of its queries' blocking runs (as reads, like `SystemDesc.FromQuery`). A non-exclusive system that makes
  a structural change on the world, or schedules a job with an empty access set, is reported too. The run then fails
  with an `AggregateException` like any system exception. Exclusive systems are not checked.

Gaps: a write through a `ref` from `GetComponent<T>`, `GetChunkComponent<T>` or a column pointer from
`ChunkView.GetComponents` counts as a read (the `ComponentLookup<T>` indexer counts as a write unless the lookup is
read-only). Use `GetComponentForWrite<T>`, which is checked as a write and marks the column changed, or `SetComponent`.
The job-callable `ComponentType` overloads on `NativeWorld` are not checked, because nothing tells a call from a job
thread apart from one on the main thread, and a system's direct use of a lookup it was handed (rather than created in
its `Update`, or put in a job it schedules) is not recorded. Shared-component changes count as structural changes,
and `WorldSerializer` checks the types it saves as reads; loading waits for jobs per archetype like other creates. A job struct is scanned for lookups and command
buffers once per type by reflection (at most 16 lookups and 4 command buffers are checked). The bookkeeping is a
process-wide registry under one lock, so Debug scheduling is slower than Release; it stays allocation-free after
warm-up.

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

* `SystemDesc.FromQuery` reads every type in the query's All, Any, Disabled, Present and change-filter lists, plus its
  enableable None types. `Write<T>()` upgrades a type to written.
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
* `ctx.LastSystemVersion` is the world version when the system last finished (0 before its first run). The scheduler
  advances `GlobalVersion` after every system, so `query.WithChangeVersion(ctx.LastSystemVersion)` sees exactly what
  other systems, the main thread and command buffer playback wrote since then, and not the system's own earlier writes.
  Keep change-filtered types in the system's reads (`FromQuery` does), so their writers run before or after it.

## Prefabs, singletons and blob assets

```csharp
// Prefab: a template entity. Queries skip entities with the Prefab tag unless they mention Prefab
// or use .WithOptions(QueryOptions.IncludePrefab).
Entity prefab = world.CreateEntity(new Position(), new Velocity(), new Health { Value = 100 });
world.AddComponent<Prefab>(prefab);

Entity one = world.Instantiate(prefab);               // copy without the Prefab tag
Entity* many = stackalloc Entity[256];
world.Instantiate(prefab, many, 256);                 // batch: fills chunk ranges with one memcpy per column
world.Instantiate(prefab, 1000);                      // batch, handles not needed

// LinkedEntityGroup: instantiating the root copies the whole group; destroying the root destroys it.
DynamicBuffer<LinkedEntityGroup> group = world.AddBuffer<LinkedEntityGroup>(root);
group.Add(root); group.Add(turret); group.Add(wheel);  // root first
EntityReferences.Register<Parent>();                  // components with Entity fields that should be remapped

Entity ship = ecb.Instantiate(prefab);                // deferred; usable by later commands in the same buffer
ecb.SetComponent(ship, new Position { X = 5 });
```

* Instantiate copies every component, the enabled bits and dynamic buffers. A buffer stored on the heap is copied
  into a new heap block, or back into the chunk when it fits the inline capacity.
* Inside a group copy, `Entity` values that point at a group member are replaced by that member's copy. Values that
  point outside the group are kept. This happens in buffer elements (the `Entity` fields are found automatically) and
  in components registered with `EntityReferences.Register<T>()` (fields found by reflection) or
  `Register<T>(byteOffsets)`. A component that is not registered is copied as is.
* Every member of a group must be alive when the root is instantiated. Destroying the root destroys its members one
  level deep.
* An ECB `Instantiate` copies the source when its commands play back, so the copy shows the source as it is then.

Singletons work on a query or on the world (by type):

```csharp
world.CreateEntity(new GameConfig { Gravity = -9.8f });
GameConfig cfg = world.GetSingleton<GameConfig>();
world.GetSingletonRW<GameConfig>().Gravity = -1;     // ref; marks the chunk column changed
world.SetSingleton(new GameConfig { Gravity = 0 });
if (world.TryGetSingleton(out GameConfig c)) { }
Entity cfgEntity = world.GetSingletonEntity<GameConfig>();
DynamicBuffer<ScoreEntry> scores = query.GetSingletonBuffer<ScoreEntry>();
```

The `Get` methods throw an `InvalidOperationException` with a constant message unless exactly one entity matches.
`world.GetSingleton<T>()` caches one query per type, so a lookup costs about 10 ns.

Blob assets hold read-only data in one position-independent allocation:

```csharp
struct Curve { public BlobArray<float> Keys; public BlobString Name; public BlobPtr<CurveMeta> Meta; }

var builder = new BlobBuilder(NativeAllocator.Default);
ref Curve root = ref builder.ConstructRoot<Curve>();
BlobBuilderArray<float> keys = builder.Allocate(ref root.Keys, 3);
keys[0] = 0; keys[1] = 0.5f; keys[2] = 1;
builder.AllocateString(ref root.Name, "fade");
builder.Allocate(ref root.Meta).Loop = true;
BlobAssetReference<Curve> blob = builder.CreateBlobAssetReference<Curve>(NativeAllocator.Default);
builder.Dispose();

float k = blob.Value.Keys[1];                          // readable from jobs; the reference is a component field
byte[] bytes = blob.Serialize();                       // header + payload, native byte order, content hash checked on load
var copy = BlobAssetReference<Curve>.Deserialize(bytes);
blob.Dispose(); copy.Dispose();
```

`BlobArray`, `BlobPtr` and `BlobString` store offsets relative to themselves, so read them through `ref`
(`blob.Value.Keys`) and never copy them into a local. A blob is not reference counted: its owner disposes it once.

## Transforms

Namespace `Frent.Native.Transforms`, math in `Frent.Native.Mathematics`. The math types (`float3`, `float4`, `quaternion`,
`float3x3`, `float4x4`, static class `math`) have the names, field order and sizes of Unity.Mathematics, so Unity code can
reinterpret them with a pointer cast. Do not import both math namespaces in one file; use an alias.

```csharp
using Frent.Native.Mathematics;
using Frent.Native.Transforms;

Entity ship = world.CreateEntity(LocalTransform.FromPosition(0, 0, 10), new LocalToWorld());
Entity turret = world.CreateEntity(LocalTransform.FromPositionRotation(new float3(0, 1, 0), quaternion.RotateY(0.5f)),
    new LocalToWorld(), new Parent { Value = ship });
world.AddComponent(turret, PostTransformMatrix.Scale(new float3(1, 2, 1)));   // non-uniform scale

// as scheduler systems, registered after the systems that move things
TransformSystemIds ids = TransformSystems.Add(systems, world);   // ParentSystem (exclusive), then LocalToWorldSystem
world.IncrementVersion();                                         // once per frame: change detection uses versions
systems.Run(world);
float3 p = world.GetComponent<LocalToWorld>(turret).Position;
TransformSystems.Dispose(systems, ids);

// or by hand
var parents = ParentSystem.Create(world);
var localToWorld = LocalToWorldSystem.Create(world);
parents.Run(world);                       // main thread: structural changes
localToWorld.Run(world);                  // parallel chunk jobs (optional ScheduleOptions), blocks until done
parents.Dispose(); localToWorld.Dispose();
```

* `LocalToWorld(child) = LocalToWorld(parent) * TRS(LocalTransform) * PostTransformMatrix`. A root without
  `LocalTransform` keeps the `LocalToWorld` you write (bump its version: `SetComponent` or `MarkChanged`).
* `Parent` is yours: add, set or remove it, directly or through a command buffer. `ParentSystem` keeps the `Child`
  buffers in step (children in the order they were attached), adds a buffer to a new parent and removes it when the last
  child leaves. `PreviousParent` is its bookkeeping; leave it alone.
* `PreviousParent` and `Child` are cleanup components: a destroyed child or parent stays pending (`CleanupEntity`, still
  `Exists`) until the next `ParentSystem` update, which finds it directly, fixes the hierarchy and frees it (unless it
  holds other cleanup components). Destroying a child removes it from its parent's buffer. Destroying a parent turns its
  children into roots: they lose `Parent`, keep their `LocalTransform` (now read as a world transform) and keep their own
  children. Set `parents.KeepWorldTransformOfOrphans = true` to have their `LocalTransform` set from their last world
  matrix instead. A `Parent` that is `Entity.Null`, dead, pending or the entity itself is removed the same way. Cycles are
  not detected.
* `TransformHelpers.SetParentKeepWorld(world, child, newParent)` reparents (or, with `Entity.Null`, unparents) without
  moving the child: its `LocalTransform` is set from its world matrix and the new parent's, both computed from the
  components at the call (`TransformHelpers.ComputeWorldMatrix`), so edits made since the systems ran count. It throws
  on a cycle. `ComputeLocalTransform(world, parentWorld[, postTransform])` is the job-callable math.
* `Static` (tag, opt-in): the `LocalToWorld` of a static entity is computed when its own chunk changes (it appears, is
  edited, reparented or moved) and not when an ancestor moves, and the walk skips its subtree unless something below it
  changed. Use it for fixed parts of a hierarchy; remove the tag to have the entity follow its parent again.
* `LocalToWorldSystem` recomputes only what changed since its previous update: roots in chunks whose `LocalTransform`
  or `PostTransformMatrix` changed, and children whose parent was recomputed or whose own chunk's `LocalTransform`,
  `PostTransformMatrix` or `Parent` changed. A mark pass flags the ancestors of changed children, so the depth-first walk
  skips subtrees in which nothing changed. Trees of different roots run in parallel; a parent with at least
  `localToWorld.WideSplitThreshold` children (default 256, 0 = off) is handed to a wide pass that splits its children
  over the threads, so one root with 100k children, or a wide node deep in one tree, is no longer one thread's work. Detection is per chunk, as everywhere in Frent.Native. A change is seen by the
  update that follows it and once more by the next one, so writes made after an update at the same global version
  (later systems, command buffer playback) are never missed.
* The three passes are Burst-compatible `IChunkJob`s. To schedule them yourself (for example as Unity jobs), call
  `localToWorld.BeginUpdate(world)`, run `pass.MarkJob` over `pass.ChildrenQuery` (when `pass.RunMark`), then
  `pass.RootJob` over `pass.RootsQuery`, then `pass.ChildJob` over `pass.RootsWithChildrenQuery`, each to completion,
  and call `localToWorld.EndUpdate(pass)`. With `BeginUpdate(world, splitWide: true)`, run `pass.WideJob` (an
  `IParallelForJob`) over `[0, count)` after the child pass while `localToWorld.NextWideBatch(ref pass, out int count)`
  returns true.
* Cost on the 4-core test VM (`Frent.Native.Perf/results-transforms.md`, noisy): a quiet frame with 110k entities about
  40 us; 10k roots x 10 children all changed about 1.7 ms on one thread and 0.9 ms on four; 100k changed roots 0.7 ms /
  0.3 ms; a chain of 1000 about 20 us (serial). Attaching 100k children in one update costs about 9 ms once. The parent
  sync of a frame that destroys 10 parents of 10 children each costs about 0.1 ms (1k destroyed children plus 1k
  attaches about 1.3 ms; the LocalToWorld part of such frames is per-chunk recompute of the chunks the destroys
  touched). One root with 100k children, root moved: about 1.5 ms on one thread, 0.5-0.9 ms on four; with `Static`
  children about 0.6 ms.

## Saving and loading worlds

`WorldSerializer` writes the entities of a world (or of a query) to a binary stream and loads them into an empty or a
live world. It runs on the main thread and uses reflection for type identities; the world itself gains no managed state.

```csharp
// save: into a growable native stream, a byte[] or a Stream
var writer = NativeByteWriter.Create();                  // pointer + length, grows; Dispose when done
WorldSerializer.Write(world, writer);                    // every entity, prefabs included
WorldSerializer.Write(world, world.Query().With<Saved>().Build(), writer);   // a subset (enabled filter applies)
byte[] bytes = WorldSerializer.WriteToArray(world);
WorldSerializer.Write(world, fileStream);

// load: fresh entities, Entity fields remapped, blobs owned by the returned set
WorldReadResult r = WorldSerializer.Read(other, bytes);
var reader = new NativeByteReader(writer.GetUnsafePtr(), writer.Length);
WorldSerializer.Read(other, ref reader);                 // advances past one world: several can be concatenated

if (!WorldSerializer.TryRead(other, bytes, out r, out WorldReadFailure failure))
    Console.WriteLine($"{failure.Error}: {failure.TypeName}");   // e.g. TypeChanged: MyGame.Health

// "scene sections": load additively with a marker, unload by query
WorldSerializer.Read(live, bytes, new WorldReadOptions().AddToEachEntity(new SectionTag3()));
live.DestroyEntities(live.Query().With<SectionTag3>().Build());

r.Blobs.Dispose();   // after the entities that use the loaded blobs are gone (e.g. after world.Dispose())
```

* **Type identity.** The stream names each component type by its namespace-qualified name (generic arguments spelled
  out), its size, kind (tag, enableable, buffer, shared, chunk) and a 64-bit layout hash over its field names, byte offsets and field
  types (nested structs and generic arguments included). Loading resolves the name (through
  `WorldReadOptions.TypeResolver` first, then the types registered so far, then the loaded assemblies), registers the type
  if needed and compares size, kind and hash. Type indices and column order may differ between the two processes.
  A missing type fails with `MissingType`, any difference with `TypeChanged`; both report the stored name. Generic
  component types must be registered (touch `ComponentType<T>.Value`) before loading. A renamed type loads through
  `TypeResolver` as long as its layout is the same.
* **Entities.** Loaded entities get fresh ids. Every `Entity` field of the loaded components and buffer elements is
  rewritten: a reference to a saved entity points at its copy, any other non-null reference (an entity that was not
  saved, or already dead when saving) becomes `Entity.Null`. The fields are found by reflection on every type (nested
  structs too), so nothing has to be registered; offsets registered with `EntityReferences` (for example an index and
  version stored as two ints) are honoured as well. `Prefab` and `LinkedEntityGroup` are ordinary types here, so prefabs
  and groups load as they were saved, and `Instantiate` works on them.
* **Buffers and enabled bits.** Buffers are stored as their lengths and elements; on load a buffer that fits its inline
  capacity goes inline, a longer one gets a heap block of exactly its length. Enabled bits are kept per entity.
* **Shared, chunk and cleanup data.** A shared value is stored once per archetype block and interned on load (the target
  world's value indices may differ; filters by value keep working). Chunk component values are stored once per saved
  chunk and land in the loaded chunks, which group rows as saved. `Entity` and `BlobAssetReference` fields inside shared
  and chunk values are remapped and patched like any other. Cleanup-pending entities (destroyed, still holding cleanup
  components) load as cleanup-pending, and references to them follow them. `AddToEachEntity` with a shared type sets
  that value on every loaded entity; it skips cleanup-pending entities unless the type is itself a cleanup type.
* **Blobs.** A `BlobAssetReference<T>` field (in a component or a buffer element) is stored as an index into the blob
  table, which holds each distinct blob once: the writer deduplicates by pointer and then by content (hash, then bytes).
  On load the blobs are copied into a `LoadedBlobAssets` set (`WorldReadResult.Blobs`, allocated with the world's
  allocator) and the fields are patched to point into it. The world does not own them: dispose the set after the last
  entity that uses them. Pass the set to later loads (`WorldReadOptions.Blobs`) to share blobs with equal contents.
* **Validation.** The header carries a magic number, a format version, a byte-order mark, the total length and an
  optional 64-bit checksum. Every count, length, type id, entity id and blob reference is checked before the world is
  touched, so a rejected stream creates no entity and no blob (it may leave empty archetypes behind). `Read` throws
  `WorldSerializationException` (an `IOException` with a constant message, plus `Error` and `TypeName`); `TryRead`
  returns the same information.
* **Cost** (`Frent.Native.Perf/results-serialize.md`, 1M entities with 3 components, 48 bytes per entity in the stream,
  4-core VM, noisy): write about 10 ns/entity without the checksum and about 24 with it (2 to 4.5 GB/s); read into a
  fresh world about 26 to 38 ns/entity; entity references add about 15 ns/entity on load.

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
| `IJobEntity` / `SystemAPI.Query` foreach | `IJobEntity` with Frent.Native.Generator (any number of parameters), or `IForEach<T1..T6>`, `IForEachWithEntity<T1..T6>` with `query.ForEach` |
| `IJobChunk` | `IChunkJob` with `query.RunChunks` / `query.ScheduleParallel` |
| Change filters (`WithChangeFilter`, `DidChange`, `LastSystemVersion`) | `QueryBuilder.WithChangeFilter<T>()` with `query.WithChangeVersion(v)`, `ChunkView.DidChange(type, v)`, `MarkChanged`, `SystemContext.LastSystemVersion` |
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
| Chunk components (`AddChunkComponentData`, `ArchetypeChunk.GetChunkComponentData`, `SetChunkComponentData`) | `ChunkComponentType<T>.Value`, `world.AddChunkComponent<T>`, `chunk.GetChunkComponent<T>(type)`, `chunk.SetChunkComponent<T>(type, value)` |
| Shared components (`ISharedComponentData`, `AddSharedComponent`, `SetSharedComponent`, `GetSharedComponent`, `SetSharedComponentFilter`, `ResetFilter`, `ArchetypeChunk.GetSharedComponent`) | `ISharedComponentData` or `SharedComponentType<T>.Value`, the same world, query, `ChunkView` and command buffer names; `QueryBuilder.WithSharedComponentFilter` |
| `Prefab`, `LinkedEntityGroup`, `EntityManager.Instantiate`, `ecb.Instantiate` | same names (`world.Instantiate`) |
| `GetSingleton`, `GetSingletonRW`, `SetSingleton`, `GetSingletonEntity`, `GetSingletonBuffer` | same names, on `NativeQuery` and `NativeWorld` |
| `BlobBuilder`, `BlobAssetReference<T>`, `BlobArray<T>`, `BlobPtr<T>`, `BlobString` | same names |
| `LocalTransform`, `PostTransformMatrix`, `LocalToWorld`, `Parent`, `Child`, `PreviousParent` | same names in `Frent.Native.Transforms` |
| `ParentSystem`, `LocalToWorldSystem` (TransformSystemGroup) | `ParentSystem`, `LocalToWorldSystem`, `TransformSystems.Add` |
| Static entities; a world matrix computed from the components; reparenting without moving | `Static` tag (opt-in, see Transforms), `TransformHelpers.ComputeWorldMatrix`, `TransformHelpers.SetParentKeepWorld` |
| `Unity.Mathematics` `float3`, `quaternion`, `float4x4`, `math` | same names and layouts in `Frent.Native.Mathematics` (a small subset) |
| Entity serialization (`SerializeUtility`, subscenes and sections) | `WorldSerializer`, `NativeByteWriter` / `NativeByteReader`, `WorldReadOptions.AddToEachEntity` for section markers |
| Cleanup components (`ICleanupComponentData`, `ICleanupBufferElementData`, `CleanupEntity`) | `ICleanupComponent` (on a component, or on a buffer element type), `CleanupEntity` |

Some behaviour differs from Unity:

* Removing an entity fills its row with the archetype's last row, so every chunk except the last is full.
* A chunk holds as many entities as fit in 16 KiB (576 for a 24-byte row), with no cap of 128.
* `chunk.Entities[i]` builds the `Entity` from the 4-byte index stored in the chunk and the version in the entity
  table. `chunk.Entities.Indices` is the raw `int*` index column.
* Systems declare their access by hand in a `SystemDesc`. `ScheduleParallel` blocks until the job is done; the async
  `Schedule*` calls return a `JobHandle`, and the world derives their dependencies from the `ComponentAccess` you
  declare. There are no per-container safety handles. Instead, Debug builds check jobs and systems per world and per
  component type (see [Job safety checks](#job-safety-checks-debug-builds)): a system that leaves its `SystemDesc`,
  a job that touches a type it did not declare, and main-thread access that races a job all throw.
* Debug builds define `FRENT_NATIVE_CHECKS`, which turns on bounds and liveness checks in `ComponentLookup` and
  `ChunkView`, and `FRENT_SAFETY`, the job safety checks. Release builds compile both away. The world's own public
  methods always check their arguments.

## Generated per-entity jobs (`IJobEntity`)

`Frent.Native.Generator` is a Roslyn source generator (in `../Frent.Native.Generator`, a separate DLL) that turns a
`partial struct` with one `Execute` method into a chunk job, the way Unity's IJobEntity does. It is not limited to six
component types like `IForEach`, and it knows from the signature which columns the job reads and which it writes.

```xml
<!-- in the project that declares the jobs -->
<PropertyGroup><AllowUnsafeBlocks>true</AllowUnsafeBlocks></PropertyGroup>
<ItemGroup>
  <ProjectReference Include="..\Frent.Native.Generator\Frent.Native.Generator.csproj" OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
</ItemGroup>
```

```csharp
[WithAll(typeof(Ship))]                // extra query types; also WithNone, WithAny, WithDisabled, WithPresent, WithOptions
[WithNone(typeof(Frozen))]
partial struct MoveJob : IJobEntity
{
    public float Dt;
    public EntityCommandBuffer.ParallelWriter Ecb;

    void Execute(Entity e, ref Position p, in Velocity v, DynamicBuffer<Waypoint> path,
                 [ChunkIndexInQuery] int sortKey, [EntityIndexInQuery] int index)
    {
        p.X += v.X * Dt;
        if (p.Y < -100) Ecb.DestroyEntity(sortKey, e);
    }
}

var job = new MoveJob { Dt = 1 / 60f, Ecb = ecb.AsParallelWriter() };
job.Run(world);                                         // query from the signature, calling thread
job.ScheduleParallel(MoveJob.CreateQuery(world));       // worker threads, one chunk at a time, blocks until done
systems.Add(new MoveSystem(), MoveJob.GetSystemDesc()); // reads Velocity (and the query types), writes Position and Waypoint
```

| Execute parameter | Meaning |
|---|---|
| `ref T` | component, read-write; the column's change version is bumped for each chunk the job visits |
| `in T` | component, read-only; no version bump |
| `DynamicBuffer<T>` or `ref DynamicBuffer<T>` | the entity's buffer of `T : IBufferElementData`, read-write |
| `in DynamicBuffer<T>` | the buffer, declared read-only in `GetSystemDesc` |
| `Entity` (or `in Entity`) | the entity |
| `[EntityIndexInQuery] int` | 0..n-1 over the entities that pass the query, in chunk order, the same serially and in parallel |
| `[ChunkIndexInQuery] int` | the chunk's index in the query (the `IChunkJob` index): a command-buffer sort key |
| `[EntityIndexInChunk] int` | the row in the chunk |

What the generator adds to the struct (static members use `ComponentType<T>.Value` and are main-thread code):

* `GetQueryDesc()` (parameter types in All, unless listed in `[WithDisabled]` or `[WithPresent]`, plus the attributes),
  `CreateQuery(world)` and `GetSystemDesc()` (every query type read, `ref` components and buffers not passed by `in`
  written).
* `Run(query)` / `Run(world)`: runs on the calling thread and copies the job's field changes back, like `ForEach(ref job)`.
* `ScheduleParallel(query[, options])` / `ScheduleParallel(world[, options])`: `NativeQuery.ScheduleParallel` over chunks;
  each thread works on its own copy, field changes are not copied back.
* `Prepare(query)` returns a nested `X.ChunkJob : IChunkJob` that holds a copy of the job plus the captured component
  types, world version and filter state. Hand it to any scheduler that runs chunk jobs: `query.RunChunks(ref chunkJob)`,
  `chunkJob.Execute(query.GetChunk(i), i)` from your own parallel-for, or the Unity glue's `ScheduleBurst`. A job with an
  `[EntityIndexInQuery]` parameter has `Prepare(query, int* entityIndexBases)` instead: pass `query.UpdateChunkCache() + 1`
  ints that stay alive while the job runs (`Run` and `ScheduleParallel` allocate them from the world's allocator).
* `ChunkJob.Execute` hoists one pointer per column per chunk and runs a plain indexed loop when every row of the chunk
  passes; when the query filters on enableable components it builds the chunk's enabled mask (in a separate method, the
  only `stackalloc`) and walks runs of passing rows. It skips a chunk that lacks a parameter's column (a broader query
  passed to `Run`). It uses only pointers, `ChunkView`, `ChunkEntityEnumerator` and `BufferAccessor`, and throws only a
  constant message, so Burst can compile it when the user's struct is unmanaged.
* The user's struct gets no field (the state lives in `ChunkJob`), so its layout and `sizeof` do not change.

`Frent.Native.Perf/results-jobentity.md` compares generated jobs with the hand-written `ForEach`, `ForEachWithEntity`,
`ScheduleParallelForEach` and a six-component `IChunkJob` loop: every ratio is within 0.94 to 1.03.

Diagnostics (errors stop generation for that job; FNJE016 is a warning):

| Id | Problem |
|---|---|
| FNJE001 | the job struct is not `partial` |
| FNJE002 | the job is generic, or nested inside a generic type |
| FNJE003 | a type that contains the job is not `partial` |
| FNJE004 / FNJE005 | not exactly one instance `Execute`, or it returns a value, is generic or takes no parameter |
| FNJE006 | a parameter (or buffer element) type is managed: a class, string, array or struct holding one |
| FNJE007 | unsupported parameter: `out`, `params`, pointer, `ref Entity`, a plain `int` without an index attribute, a buffer element type passed directly, `DynamicBuffer<T>` of a non-element type |
| FNJE008 | a component passed by value (use `ref` or `in`) |
| FNJE009 | a tag (empty struct) as a parameter (use `[WithAll(typeof(T))]`) |
| FNJE010 | the same component type passed twice |
| FNJE011 | a `[With...]` attribute lists a managed type |
| FNJE012 | a parameter type is also in `[WithNone]` or `[WithAny]` |
| FNJE013 | more than 16 types in one query list (the `QueryDesc` limit, so at most 16 component parameters) |
| FNJE014 | a `readonly struct` or `ref struct` job |
| FNJE015 | the project does not allow unsafe code |
| FNJE016 | a job field of a managed type (runs on .NET, but not under Burst or the Unity glue) |

Limits: a job is found only when its base list names `IJobEntity` (not through a `using` alias), and record structs are
not supported. The generated members are named `Run`, `ScheduleParallel`, `Prepare`, `GetQueryDesc`, `CreateQuery`,
`GetSystemDesc` and `ChunkJob`, so the job cannot declare members with those names. There are no change filters on jobs
yet. Generated jobs mark written columns with the world's current `GlobalVersion`, like `ForEach`.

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
`ScheduleParallel` in this library uses its own .NET worker threads, so Unity code would schedule its own jobs as below.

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
* Job safety checks (Debug builds) have gaps, listed under [Job safety checks](#job-safety-checks-debug-builds): a
  write through a `ref` from `GetComponent<T>` or a `ChunkView` column pointer counts as a read (use
  `GetComponentForWrite<T>` for a checked write); the job-callable `ComponentType` overloads are not checked.
* Enableable components: at most 48 enabled-state constraints per query (16 per list). Bulk add, remove and destroy
  on a query that filters rows move the passing rows in one pass per archetype and close the gaps behind them; adds of
  chunk components, removes that end a destroyed entity's cleanup, and destroys of entities with cleanup components or
  linked groups still go one entity at a time. Untyped chunk jobs (`RunChunks`, `ScheduleParallel`, `GetChunk`) are not filtered for you; typed
  chunk jobs and `Chunks` are.
* Dynamic buffers: a `DynamicBuffer<T>` handle and pointers from `AsPointer` become invalid when the entity changes
  archetype (inline storage moves) or the buffer grows. Debug builds catch a stale handle taken by entity (`GetBuffer`,
  `AddBuffer`, `BufferLookup`): using it after the entity moved rows or died throws. Handles from `ForEach` rows,
  `BufferAccessor` and singleton calls are not checked, and nothing catches a stale `AsPointer` result. A buffer column may take at most
  half a chunk.
* Chunk components: a value belongs to its chunk, so swap-back and merges can hand an entity a different chunk value;
  only a chunk opened at row 0 by a move inherits the source chunk's values. A chunk value may take at most half a chunk.
* Shared components: every value an entity holds costs at least one chunk. At most eight value filters per query. Only
  unmanaged values, compared bytewise. A released value's index can be reused by another value, so a stored index or
  `Archetype` handle is only meaningful while entities (or a pin) hold the value. Query variants for filtered values and
  empty archetypes are kept until the world is disposed. `ComponentLookup<T>` and `ForEach` do not read shared values;
  use the world or `ChunkView`.
* There is no per-entity change filter, only per-chunk per-column versions. Queries have no order filter.
  Bulk add, remove and destroy on a change-filtered query whose chunks do not all pass move or drop the passing rows in
  one pass per archetype, with the same exceptions as the enabled-state case above.
* Queries and archetypes are never freed before the world is disposed. Empty chunks are pooled until `TrimFreeChunks()`.
* On the `netstandard2.1` build, helper threads for `ScheduleParallel`, job pumps and the system scheduler come from
  Frent.Native's own background threads (one per core, more only when every one is blocked) instead of the .NET thread
  pool, whose queue call allocates on that target. Scheduling allocates nothing on any target once those threads exist.
* `SystemScheduler` and `SystemPipeline` are .NET-side orchestration, not a Burst path. A run costs about 17 ns per empty system on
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
* Prefabs: `Entity` values inside ordinary components are remapped only for types registered with
  `EntityReferences` (buffer elements are found automatically). Deferred entities stored inside component values in a
  command buffer are not remapped. Group destroy follows one level. Blob assets are not reference counted.
* World serialization: the stream uses the machine's byte order (a mismatch is detected, not converted); `Entity` values
  inside blob assets are not remapped; change versions of loaded chunks are the loading world's current version; a
  subset save does not follow `LinkedEntityGroup` members that the query leaves out (their references load as Null);
  the layout hash covers field names, offsets and types but not attributes such as `[InternalBufferCapacity]` (a changed
  inline capacity loads fine). Generic component types must be registered before loading. Format 1 streams (written
  before shared and chunk values were stored) load with default shared and chunk values. A loaded chunk value comes from
  the saved chunk of its first row: a subset save that skips rows, or rows appended to a chunk that already held entities
  in a live world, can regroup values. A shared value with `Entity` fields costs one move per loaded entity.
* Transforms: `Instantiate` copies cleanup components (Unity's does not), so a copied `PreviousParent` or `Child` buffer
  is recognized and repaired by `ParentSystem` (self index in `PreviousParent`, an owner table for `Child` buffers).
  Destroyed children and parents stay pending until `ParentSystem` runs. A chain (fan-out 1) is walked by one thread,
  and so is a tree whose fan-out stays under `WideSplitThreshold` below a single root. `Static` entities are still
  visited (one lookup each) when an ancestor moves. There is no `TransformAspect`-style helper. The math library covers
  what the transforms need, not all of Unity.Mathematics.
* Bulk add, remove and destroy by query run on the main thread. A command buffer's query commands read the query when
  they are recorded and store one command per matching entity.
* The tag fast path needs both archetypes to have at most 16 component types. Above that a tag change copies rows.
