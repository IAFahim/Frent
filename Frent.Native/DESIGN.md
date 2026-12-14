# Frent.Native — fully unmanaged ECS core

Frent.Native is a from-scratch, fully unmanaged entity component system that lives beside the managed Frent library.
It is designed so that every data structure is blittable and every hot-path method can be compiled by Unity's Burst compiler,
while still running as plain fast C# on .NET 8/9/10.

The design takes ideas that are common to archetype ECS designs (archetypes split into fixed-size chunks, struct-of-arrays
columns per chunk, per-chunk change versions, a command buffer for structural changes from jobs). It contains no code copied
from Unity's Entities package, which is under the Unity Companion License.

## Hard rules (Burst compatibility)

1. No managed types anywhere in the runtime data: no classes, no arrays, no strings, no delegates, no `object`, no boxing.
   All state lives in native memory reached through pointers held in structs.
2. Every method that a job may call (`Chunk`, `ChunkView`, `ComponentLookup<T>`, `EntityCommandBuffer.ParallelWriter`,
   query iteration, `NativeWorld.Get/Has/Exists`) uses only pointers, primitive math and other such methods.
   No `Span<T>` in those signatures (Span is allowed on the main-thread convenience API only).
   No `System.Runtime.CompilerServices.Unsafe` in job-callable code; use raw pointer arithmetic.
   Exceptions thrown from job-callable code use constant string messages only, and sit behind `FRENT_NATIVE_CHECKS`
   or a `[Conditional]` check helper so release builds have no branches.
3. Generic type parameters on job-callable APIs are constrained to `unmanaged` (components) or `struct` (jobs).
4. Static state that jobs need (component type sizes) is copied into the world's native type table at registration;
   jobs never read managed statics. `ComponentType<T>` (a static generic cache) is main-thread only; jobs carry
   `ComponentType` values captured on the main thread.
5. Target frameworks: `netstandard2.1;net8.0;net10.0`. No package dependencies. `AllowUnsafeBlocks`. C# language features
   must stay compatible with how a netstandard2.1 DLL is consumed by Unity (the DLL is precompiled, so LangVersion latest is fine
   inside the library), but public API must not require C# features newer than C# 9 to call from Unity scripts
   (no `ref struct` generics, no static abstract interface members in the public surface).

## Public API (namespace `Frent.Native`)

```csharp
public readonly struct Entity : IEquatable<Entity>       // 8 bytes
{
    public readonly int Index;      // slot in the world's entity table
    public readonly int Version;    // bumped on destroy; 0 is never a live version
    public static Entity Null { get; }
}

public readonly struct ComponentType : IEquatable<ComponentType>   // value captured on main thread, usable in jobs
{
    public readonly int TypeIndex;  // global, dense, starts at 1 (0 = invalid)
    public readonly int Size;       // 0 for tag (empty) components
    public readonly int Alignment;
}

public static class ComponentType<T> where T : unmanaged   // main thread only
{
    public static ComponentType Value { get; }               // registers on first use (thread-safe lock)
}

public unsafe struct NativeWorld : IDisposable             // handle over a native WorldData*
{
    public static NativeWorld Create(int initialEntityCapacity = 1024);
    public bool IsCreated { get; }
    public int EntityCount { get; }
    public void Dispose();

    // archetypes
    public Archetype GetOrCreateArchetype(params ComponentType[] types);            // main thread convenience
    public Archetype GetOrCreateArchetype(ComponentType* types, int count);

    // entities
    public Entity CreateEntity(Archetype archetype);
    public void CreateEntities(Archetype archetype, Entity* output, int count);      // bulk, no per-entity overhead
    public void CreateEntities(Archetype archetype, int count);                        // bulk, discard handles
    public Entity CreateEntity<T1>(in T1 c1) where T1 : unmanaged;                       // ... up to <T1..T4>
    public void DestroyEntity(Entity entity);
    public void DestroyEntities(NativeQuery query);                                   // bulk by query
    public void AddComponent<T>(NativeQuery query, in T value) where T : unmanaged;     // bulk by query (also zeroed / ComponentType overloads)
    public void RemoveComponent<T>(NativeQuery query) where T : unmanaged;              // bulk by query
    public bool Exists(Entity entity);

    // components (main thread; structural ones move the entity between archetypes)
    public void AddComponent<T>(Entity entity, in T value) where T : unmanaged;
    public void RemoveComponent<T>(Entity entity) where T : unmanaged;
    public bool HasComponent<T>(Entity entity) where T : unmanaged;
    public ref T GetComponent<T>(Entity entity) where T : unmanaged;                    // throws (checks on) if missing
    public void SetComponent<T>(Entity entity, in T value) where T : unmanaged;

    // queries
    public NativeQuery CreateQuery(QueryDesc desc);
    public QueryBuilder Query();                       // .With<T>().Without<T>().Build()

    // jobs
    public ComponentLookup<T> GetComponentLookup<T>(bool readOnly = false) where T : unmanaged;
    public EntityCommandBuffer CreateCommandBuffer();  // Playback(ref world) on main thread
    public uint GlobalVersion { get; }                 // bumped each frame by IncrementVersion(); used for change filters
    public void IncrementVersion();
}

public readonly unsafe struct Archetype { /* handle to ArchetypeData*; ComponentCount, ChunkCount, EntityCount */ }

public unsafe struct QueryDesc { /* All, None, Any component type lists, fixed-capacity, blittable */ }

public unsafe struct NativeQuery                         // blittable; valid until the world is disposed
{
    public int CalculateEntityCount();
    public int CalculateChunkCount();
    public ChunkIterator GetChunkIterator();             // enumerates matching non-empty chunks; new archetypes matching later are picked up
    public void ForEach<TJob, T1>(ref TJob job) where TJob : struct, IForEach<T1> where T1 : unmanaged;   // up to T1..T4
    public void ForEachWithEntity<TJob, T1>(ref TJob job) where TJob : struct, IForEachWithEntity<T1> where T1 : unmanaged; // up to T1..T4 (own name: C# cannot overload on constraints)
    public int UpdateChunkCache();                        // main thread: refresh the flat chunk list
    public ChunkView GetChunk(int chunkIndexInQuery);     // job-callable: chunk by index (for IJobParallelFor over chunks)
    public void RunChunks<TJob>(ref TJob job) where TJob : struct, IChunkJob;
    public void ScheduleParallel<TJob>(TJob job) where TJob : struct, IChunkJob;   // .NET thread pool, splits by chunk; blocks until done
    public void ScheduleParallel<TJob>(TJob job, in ScheduleOptions options) where TJob : struct, IChunkJob;
    public void ScheduleParallelForEach<TJob, T1>(TJob job[, in ScheduleOptions]);            // up to T1..T4, splits inside chunks
    public void ScheduleParallelForEachWithEntity<TJob, T1>(TJob job[, in ScheduleOptions]);  // up to T1..T4
}

public struct ScheduleOptions { public int MaxThreads; public int MinItemsPerThread; public int BatchesPerThread; }
public interface IParallelForJob { void Execute(int start, int end, int threadIndex); }
public static class NativeJobs { ParallelFor<TJob>(ref TJob job, int count[, in ScheduleOptions]); int CurrentThreadIndex { get; }
                                 JobHandle Schedule<TJob>(TJob job, int count, JobHandle dependsOn = default[, in ScheduleOptions]); } // untracked

// async jobs (see "Jobs and dependency tracking" below)
public readonly unsafe struct JobHandle { bool IsCompleted { get; } void Complete();       // default = complete; IsCompleted job-callable
    static JobHandle CombineDependencies(a, b[, c]) / (JobHandle*, int) / (ReadOnlySpan<JobHandle>); static void CompleteAll(...); }
public unsafe struct ComponentAccess { Read<T>(); Write<T>(); Read(ComponentType); Write(ComponentType); FromQuery(in QueryDesc);
    FromSystem(in SystemDesc); AndRead/AndWrite/AndQuery; operator |; bool ConflictsWith(in ComponentAccess); }  // empty = everything
// NativeQuery: JobHandle Schedule<TJob>(TJob chunkJob, in ComponentAccess access, JobHandle dependsOn = default[, in ScheduleOptions]);
//              JobHandle ScheduleForEach<TJob, T1..T4>(job, dependsOn = default) / (job, dependsOn, in options) / (job, in ComponentAccess extra, dependsOn, in options);
//              JobHandle ScheduleForEachWithEntity<TJob, T1..T4>(...);   same overloads
// NativeWorld: JobHandle ScheduleParallelFor<TJob>(TJob job, int count, in ComponentAccess access, JobHandle dependsOn = default[, in ScheduleOptions]);
//              void CompleteAllJobs(); void CompleteJobs(in ComponentAccess access); int JobsInFlight { get; }

// systems (.NET-side orchestration; descriptions and handles are blittable)
public unsafe struct SystemDesc { FromQuery(in QueryDesc); Read(ComponentType); Write(ComponentType); Read<T>(); Write<T>();
                                  Exclusive(); After(SystemId); bool ConflictsWith(in SystemDesc other); }
public interface ISystem { void Update(ref SystemContext context); }   // struct functor
public struct SystemContext { NativeWorld World; SystemId System; DependencyHandle Dependency;
                              EntityCommandBuffer CommandBuffer; ScheduleOptions Options;
                              EntityCommandBuffer GetCommandBuffer(PlaybackPoint point);   // pipeline playback points
                              void AddJobHandleForProducer(JobHandle job); }               // jobs writing into those buffers
public readonly unsafe struct DependencyHandle { bool IsCompleted { get; } void Complete(); int Count { get; } }
public sealed class SystemScheduler : IDisposable
{
    public SystemId Add<T>(T system, in SystemDesc desc) where T : struct, ISystem;
    public void Run(NativeWorld world, in ScheduleOptions options = default);              // caller helps, then playback
    public DependencyHandle Schedule(NativeWorld world, in ScheduleOptions options = default); public void Complete();
    public DependencyHandle GetHandle(SystemId id); public DependencyHandle GetHandleForAll();
    public SystemId[] GetDependencies(SystemId id); public int LevelCount { get; } public SystemId[] GetSystemsOnLevel(int level);
    public ref T Get<T>(SystemId id) where T : struct, ISystem;
}

// system groups (SystemGroups.cs, SystemPipeline.cs)
public interface ISystemGroup { }                 // marker on an empty struct: a group
public interface ICommandBufferPoint { }          // marker on an empty struct: a playback point
[UpdateInGroup(typeof(G), OrderFirst = .., OrderLast = ..)] [UpdateBefore(typeof(X))] [UpdateAfter(typeof(X))]
// built in: InitializationGroup -> SimulationGroup -> PresentationGroup, each with Begin*/End*CommandBuffer points
public sealed class SystemPipeline : IDisposable
{
    public PipelineSystemId Add<T>(T system, in SystemDesc desc[, Type group]) where T : struct, ISystem; // default: SimulationGroup
    public void AddGroup<TGroup>() where TGroup : struct, ISystemGroup;
    public PlaybackPoint GetPlaybackPoint<TPoint>() where TPoint : struct, ICommandBufferPoint;
    public void Build();                                                            // sorted once, cached until Add
    public void Update(NativeWorld world, in ScheduleOptions options = default);   // every stage
    public void Update<TGroup>(NativeWorld world, in ScheduleOptions options = default) where TGroup : struct, ISystemGroup;
    public ref T Get<T>(PipelineSystemId id) where T : struct, ISystem;
    public IReadOnlyList<string> Warnings { get; } public int StageCount { get; }
    public string[] GetExecutionOrder(); public string[] GetGroupOrder<TGroup>(); public SystemScheduler GetScheduler(PipelineSystemId id);
}

public unsafe struct ChunkView                           // what a job sees for one chunk
{
    public int Count;
    public ChunkEntities Entities;                       // Entities[row] -> Entity; Entities.Indices -> int* index column
    public int ThreadIndex;                               // worker index under ScheduleParallel/RunChunks (-1 if none)
    public T* GetComponents<T>(ComponentType type) where T : unmanaged;   // null if absent
    public bool Has(ComponentType type);
    public bool DidChange(ComponentType type, uint sinceVersion);        // per-chunk, per-column change version
    public void MarkChanged(ComponentType type, uint version);
}

public interface IChunkJob { void Execute(in ChunkView chunk, int chunkIndexInQuery); }
public interface IForEach<T1> where T1 : unmanaged { void Execute(ref T1 c1); }               // ... up to 4
public interface IForEachWithEntity<T1> where T1 : unmanaged { void Execute(Entity e, ref T1 c1); }   // ... up to 4

public unsafe struct ComponentLookup<T> where T : unmanaged   // random access from jobs
{
    public bool HasComponent(Entity e);
    public bool TryGetComponent(Entity e, out T value);
    public ref T this[Entity e] { get; }      // GetRef; checks behind FRENT_NATIVE_CHECKS
    public void SetComponent(Entity e, in T value);   // writes and bumps the chunk column's change version
}

public unsafe struct EntityCommandBuffer : IDisposable    // record structural changes in jobs, play back on main thread
{
    public Entity CreateEntity(Archetype archetype);      // returns a deferred (negative index) entity, remapped on playback
    public void DestroyEntity(Entity e);
    public void AddComponent<T>(Entity e, in T value) where T : unmanaged;
    public void RemoveComponent<T>(Entity e) where T : unmanaged;
    public void SetComponent<T>(Entity e, in T value) where T : unmanaged;
    public ParallelWriter AsParallelWriter();              // 64 lanes picked by sort key (spin lock); .ForThread(i) = per-thread buffer, no atomics
    public void Playback(ref NativeWorld world);           // empties the buffer (memory kept for reuse)
    public void Dispose();
    // ParallelWriter: CreateEntity(int sortKey, Archetype), DestroyEntity(int sortKey, Entity),
    //   AddComponent<T>(int sortKey, Entity, ComponentType, in T) (Burst-safe), SetComponent<T>(...), RemoveComponent(int sortKey, Entity, ComponentType)
    // Enableable components and buffers (also on ParallelWriter, with a sort key and a ComponentType):
    public void SetComponentEnabled<T>(Entity e, bool enabled) where T : unmanaged;   // no structural change
    public void AddBuffer<T>(Entity e) where T : unmanaged;                            // empty buffer; no-op when present
    public void AppendToBuffer<T>(Entity e, in T element) where T : unmanaged;        // buffer must exist at playback
}

// ---- Enableable components (Unity: IEnableableComponent)
public interface IEnableableComponent { }      // marker: a component (data or tag) whose rows carry an enabled bit
// NativeWorld: IsComponentEnabled<T>(e) / (e, type), SetComponentEnabled<T>(e, bool) / (e, type, bool)
// ComponentLookup<T>: IsComponentEnabled(e), SetComponentEnabled(e, bool)   (job-safe, atomic)
// ChunkView: GetEnabledMask(ulong* mask), IsComponentEnabled(type, row), SetComponentEnabled(type, row, bool, version),
//            CountDisabled(type), GetEnableBits(type); ChunkEntityEnumerator(useMask, mask, count).NextEntityIndex / NextRun
// QueryBuilder/QueryDesc: With (enabled), Without (absent or disabled), WithAny (one enabled), WithDisabled (present and
//            disabled), WithPresent (present, either state), WithOptions(QueryOptions.IgnoreEnabledState)
// NativeQuery: CalculateEntityCount/ChunkCount filter rows; ...WithoutFiltering variants count archetype rows; IsEmpty

// ---- Dynamic buffers (Unity: IBufferElementData, DynamicBuffer<T>, BufferLookup<T>)
public interface IBufferElementData { }        // marker: the type is a buffer element; ComponentType<E> is the buffer type
[AttributeUsage(AttributeTargets.Struct)] public sealed class InternalBufferCapacityAttribute : Attribute { public InternalBufferCapacityAttribute(int capacity); }
public unsafe struct DynamicBuffer<T> where T : unmanaged   // 32-byte handle; pointer-only, job-callable
{
    public int Length { get; } public int Capacity { get; } public bool IsInline { get; }
    public ref T this[int index] { get; }
    public T* AsPointer();                                  // valid until the buffer grows or (inline) the entity moves
    public int Add(in T value); public void AddRange(T* values, int count); public void Insert(int index, in T value);
    public void RemoveAt(int index); public void RemoveRange(int index, int count); public void RemoveAtSwapBack(int index);
    public void Clear(); public void EnsureCapacity(int capacity); public void ResizeUninitialized(int length);
    public void Resize(int length, bool clear); public void TrimExcess(); public void CopyFrom(DynamicBuffer<T> other);
}
// NativeWorld: AddBuffer<E>(e), GetBuffer<E>(e) / (e, type), HasBuffer<E>(e), GetBufferLookup<E>(readOnly) / (type, readOnly)
// BufferLookup<E>: HasBuffer(e), TryGetBuffer(e, out buf), this[e], IsBufferEnabled(e), SetBufferEnabled(e, bool)
// ChunkView.GetBufferAccessor<E>(type) -> BufferAccessor<E> { Length, this[row] }
// ForEach: pass a buffer as DynamicBuffer<E>: IForEach<Position, DynamicBuffer<Waypoint>>
```

## Storage model

* Chunks are 16 KiB native blocks (constant `Chunk.Size`). An archetype computes its per-chunk capacity from the sum of
  its component sizes plus 4 bytes per entity (no fixed row cap); columns are laid out struct-of-arrays inside the chunk,
  each column start aligned to 16 bytes (64 when the column is large enough).
* Per chunk header: count, capacity, archetype pointer, per-column change versions, index in archetype's chunk list.
* Entity table: one 8-byte record per entity slot `{ uint location (chunk id 20 bits | row 12 bits); int version }`;
  the chunk stores only the 4-byte entity index per row. The public `Entity` handle stays 64-bit (32-bit index +
  32-bit version) so versions do not wrap in practice. Free list for reuse.
* Removal moves the archetype's last row into the hole (only the last chunk is ever partial); empty chunks go to a
  per-world free chunk pool, released on an explicit trim.
* Archetype lookup by a sorted type-index set hash; add/remove edges found in O(1) through dense per-archetype arrays by
  type index (hash map fallback for large indices), each with a precomputed column copy plan.
* Tag components (size 0) take no column space but participate in archetype identity. Archetypes that differ only by
  tags have byte-identical chunk layouts, so whole-query tag changes relabel chunks instead of moving rows.
* Bulk APIs work on whole chunks: bulk create clears column ranges, destroy-by-query returns whole chunks to the pool,
  add/remove-by-query relabels (same layout) or copies contiguous runs (one memcpy per column per run).

## Memory target

Per entity: payload + 4 bytes (entity index in chunk) + 8 bytes (entity table) ≈ payload + 12 bytes,
versus managed Frent at roughly payload + 24–40 bytes plus GC headroom.

## As built (implementation notes and deviations)

This section records the choices made while implementing the contract above. See README.md for usage.

* **Entity table**: 8-byte records `{ uint Location; int Version }`, with `Location = chunkId << 12 | row`. 12 row bits
  cover the largest chunk (at most 4,064 rows of 4 bytes); 20 chunk-id bits allow 1,048,576 chunks (16 GiB of chunk
  memory) per world, and creating more throws. Location and version are interleaved in one table rather than two
  parallel arrays, so a random `Get` costs one cache miss for the record. A free slot stores the *negated* next version
  (live versions are 1..int.MaxValue), so a single compare checks liveness and version. Free slot indices live on a
  separate free stack (4 bytes per freed slot, allocated only once entities are destroyed) instead of an intrusive list,
  so bulk creation from freed slots has no dependent loads.
* **Entity column**: chunks store the 4-byte entity index per row, not the 8-byte `Entity`. `ChunkView.Entities` is a
  `ChunkEntities` struct (index column pointer + entity table pointer) whose indexer builds the `Entity` from the index
  and the version in the table; `Entities.Indices` is the raw `int*` column. `ForEachWithEntity` does the same per row.
  This is a breaking change from the earlier `Entity* Entities`; code that indexes `chunk.Entities[i]` or uses `var`
  compiles unchanged.
* **Chunk table**: `ChunkSlot { Chunk*, Archetype* }` (16 bytes per chunk) indexed by chunk id, so a random
  `Get`/lookup never touches the chunk header.
* **Swap-back is archetype-wide**: a removed row is filled with the archetype's last row (possibly from another chunk),
  so every chunk except the last is full and iteration never sees holes. The chunk that receives a moved row gets all its
  column versions set to the current global version.
* **Chunk memory**: chunks are carved from per-world slabs that grow from 64 KiB to 2 MiB; 2 MiB slabs (and any table of
  2 MiB or more) are 2 MiB aligned, and the default allocator advises them as transparent huge pages on Linux. Empty chunks
  go to a per-world free pool; `TrimFreeChunks()` releases slabs whose chunks are all free. Chunk ids are recycled.
* **Allocator**: `NativeAllocator` is a pair of `delegate* unmanaged[Cdecl]` function pointers stored in the world and
  in every command buffer; `NativeWorld.Create(capacity, allocator)` takes a custom one (Unity glue can pass Burst function
  pointers over `UnsafeUtility.Malloc/Free`). `NativeAllocator.DefaultLiveBytes` tracks the default allocator.
* **Archetype edges** cache a column copy plan (`dst offset, src offset, size` per shared column) next to the target,
  plus the offset of the column the target adds and a same-layout flag. Each archetype has two dense edge arrays
  (add, remove) indexed by type index for the first 256 type indices (bounded by the types registered when the
  archetype was created), so a structural change finds its edge with one load; larger type indices fall back to a
  per-archetype hash map.
* **Chunk layout and tags**: the per-chunk change-version slots are rounded up to 16, so archetypes whose types differ
  only by tags (up to 16 types per archetype) get the same entity-column offset, capacity and data-column offsets. An
  edge between two such archetypes is marked same-layout.
* **Bulk add/remove by query** (`NativeWorld.AddComponent/RemoveComponent(NativeQuery, ...)`): the matching archetypes
  are snapshotted first (moves can create archetypes that match). For each archetype that needs the change: on a
  same-layout edge every chunk is relabelled (header, chunk table entry, change versions) without touching rows or entity
  locations; if the destination already had a partial chunk, rows move from the emptier of the two partial chunks into
  the fuller one so only the last chunk stays partial. Otherwise source chunks are drained in order into the
  destination's tail in contiguous runs, one memcpy per shared column plus a clear or fill of the new column, and each
  drained source chunk goes straight back to the pool (peak extra memory is one chunk). Entities that already have the
  added type stay put; a non-null value overwrites theirs, like a per-entity add of a present component.
* **Columns**: entity index column then components in ascending type index; each column aligned to 16 bytes, 64 bytes when the
  column is at least 1 KiB, or the component's alignment when larger. Per-column change versions (granules of 16 slots,
  64 bytes) sit right after the 64-byte chunk header. For Position + Velocity (24 B) a chunk holds 576 rows.
* **Change versions**: structural changes, `SetComponent`, `ForEach`/`ForEachWithEntity` (for the columns they pass by ref),
  `ComponentLookup.SetComponent` and `ChunkView.MarkChanged` bump versions. `GetComponent` (ref), the lookup indexer and
  `ChunkView.GetComponents` do not; call `MarkChanged` after writing through raw pointers.
* **Job-callable vs main-thread**: everything that takes a `ComponentType` is pointer-only. Generic overloads that do not
  (e.g. `NativeWorld.GetComponent<T>(e)`, `ECB.AddComponent<T>(e, value)`) read `ComponentType<T>` and are main-thread /
  .NET only. Extra untyped members: `HasComponent(Entity, ComponentType)`, `GetComponentPtr`, `AddComponent(Entity,
  ComponentType, void*)`, `RemoveComponent(Entity, ComponentType)`.
* **Semantics**: `AddComponent` of a present type sets the value; `RemoveComponent` of an absent type is a no-op;
  `DestroyEntity` of a dead entity throws (an ECB destroy of a dead entity is a no-op). Queries with identical normalized
  descriptions are shared. `QueryDesc` holds up to 16 types per list; at most 128 components per archetype and 65535
  registered types.
* **Command buffer**: commands recorded directly on the buffer play first in recording order; parallel commands follow,
  stably sorted by sort key (runs of equal keys are sorted, not individual commands). Deferred entities are
  `Entity(-(id+1), 1)`. Playback empties the buffer but keeps its blocks; `ClearAndRelease()`/`Dispose()` free them.
* **ScheduleParallel**: one pooled runner per job type, `ThreadPool.UnsafeQueueUserWorkItem(IThreadPoolWorkItem)` on .NET
  Core 3+ (allocation-free); on netstandard2.1 it uses `WaitCallback`, which allocates one small object per helper.
  The caller works too and then waits for every helper to finish. Exceptions are rethrown as `AggregateException`.
  The runner's wait event is made to allocate its lock once at construction, so later runs never allocate.
* **Command buffer layout**: 193 byte buffers (slots), each one contiguous native block that doubles from 4 KiB: slot 0
  is the direct (main-thread) writer, slots 1..64 are lanes picked by a hash of the sort key (a writer takes the lane's
  spin lock with one CAS and releases it with a volatile store), slots 65..192 are per-thread buffers used by
  `ParallelWriter.ForThread(threadIndex)` with no atomic operation at all. Commands are packed unaligned:
  `[op | log2(align) << 4][Entity 8][ushort type][ushort size][payload]` (13-byte header; create 17 bytes, destroy 9,
  a sort-key marker of 5 bytes is written only when the key changes). Deferred entities are `Entity(-(id+1), 1)` with
  `id = slot << 23 | n`, so each writer numbers its own creates without sharing a counter.
* **Command buffer playback**: each slot is cut into runs of equal sort key; runs are merged with a stable sort by key
  (direct commands first, ties in slot order), giving one array of command pointers. When every command is a Set (or the
  key marker) the fast path writes values in place and bumps column versions. When there is no create and a bitmap over
  entity indices (used only when it is no bigger than the map) shows every command touches a different entity, each
  command is played as its own group without a map. Otherwise commands are grouped per entity in an open-addressing map
  (16-byte entries); each group walks the archetype add/remove edges without moving the entity,
  buffers the values, and then does one create, move or destroy and writes the values into the final row, so an entity
  changes archetype at most once per playback. Semantics match running the commands one by one: Add of a present type
  sets the value, Remove of an absent type is a no-op, Destroy of a dead entity is a no-op, any other command on a dead
  or destroyed entity throws, Set of a missing type throws, a deferred entity used before its create throws. Playback
  empties the buffer (also when it throws) but keeps its blocks; `ClearAndRelease()`/`Dispose()` free them.
  Determinism: the result depends only on the sort keys and on the recording order inside one key, as long as each sort
  key is recorded by one thread at a time (one key per chunk or per job index). Mixing bound and unbound writers stays
  deterministic, but inside one key the unbound (lane) commands play before the thread-bound ones, so a job should use
  one kind of writer per key.
* **Cleanup components**: a component struct that implements the empty `ICleanupComponent` interface is a cleanup
  component (`ComponentType.IsCleanup`, kind flag `FlagCleanup` = 4 in `_info`, recorded at registration; a buffer is
  a cleanup buffer when its element type implements it, and a type may also be enableable). Destroying an entity that holds
  cleanup components does not free it: it moves to its cleanup archetype (its cleanup types plus the zero-size
  `CleanupEntity` tag), keeps its handle, version and cleanup values, drops every other component and still counts in
  `EntityCount`. Destroying it again is a no-op. Removing its last cleanup component frees it (handle dead, slot reused);
  adding a non-cleanup component to it throws; adding or setting cleanup components is allowed. User code cannot add or
  remove `CleanupEntity` or create an archetype with it (direct, by query and by command buffer: constant-message
  `InvalidOperationException`), but queries may filter on it. Each archetype stores `CleanupCount`, `HasCleanupTag`,
  `IsCleanupEmpty` (CleanupEntity alone) and a lazily built `CleanupEdge` (an ordinary multi-type edge with a column
  copy plan); the world stores the `CleanupEntity` type index, so playback reads no managed statics. The destroy path
  without cleanup costs one int compare. Bulk: `DestroyEntities(query)` moves cleanup archetypes to their cleanup
  archetype with `MoveAllInArchetype` (relabel or run copy); a bulk remove that lands in the CleanupEntity-only archetype
  frees it with `DestroyAllInArchetype`; a bulk add of a non-cleanup type that would reach a destroyed entity throws before
  anything moves. Command buffer playback keeps one archetype change per entity: a destroy of an entity whose walked
  archetype has cleanup types walks the cleanup edge instead of destroying, a remove that reaches the CleanupEntity-only
  archetype marks the entity destroyed (later commands on it act as on a dead entity), and pending values of dropped
  columns are ignored. Deferred entities follow the same rules (a deferred entity whose cleanup ends in the same playback
  is never created).
  Enableable cleanup components keep their enable bit across the move (`EnableOps.CopyRow`/`CopyRange`, or the relabel
  when the layouts match); a disabled cleanup component still keeps the entity alive, since cleanup is structural.
  Queries treat pending entities like any other: `With<C>` sees only those with C enabled, `WithDisabled<C>`,
  `WithPresent<C>` and `IgnoreEnabledState` work as usual, and bulk destroy/add/remove by a filtering query only touch
  the rows that pass (the bulk-add check ignores pending rows the filter skips). Buffers: the move to the cleanup
  archetype frees the heap of the dropped (non-cleanup) buffers through `BufferOps.FreeDropped` and keeps the cleanup
  buffers' headers and heap blocks as they are; freeing a pending entity (last cleanup component removed, directly, in
  bulk or by playback) frees the buffers of its row. Command buffers: SetEnabled and Append on a pending entity work
  for cleanup types and throw for the dropped ones (missing component), like Set; AddBuffer of a non-cleanup buffer
  throws like any non-cleanup add.
* **Parallel scheduler** (`Internal/ParallelRunner.cs`, `QueryParallel.cs`): the matched chunks are flattened into one
  entity range (prefix sums of chunk counts). The number of workers is `clamp(entities / MinItemsPerThread, 1,
  MaxThreads)` (defaults: 16 Ki entities per worker, `Environment.ProcessorCount`), so small queries run inline on the
  caller. Work is cut into about `BatchesPerThread` (8) batches per worker, at least 64 entities each, claimed through one
  atomic counter; `ScheduleParallel` (chunk jobs) batches chunks, `ScheduleParallelForEach` batches entities and may split
  a chunk. The caller works too. Helpers join through a state word (open bit + active-helper count): when the caller
  runs out of batches it closes the state and waits only for helpers that actually joined, so a helper that the pool
  starts late never blocks the caller, and nested or concurrent schedules cannot deadlock. One pooled runner per job type,
  `ThreadPool.UnsafeQueueUserWorkItem(IThreadPoolWorkItem)` on .NET Core 3+ (allocation-free); on netstandard2.1 it uses
  `WaitCallback`, which allocates one small object per helper. Exceptions are rethrown as `AggregateException` (also when
  the job ran inline).
* **Thread index**: `JobThreadIndex` gives each thread that runs job code a small index in [0, 128) (thread-static,
  returned to a free list by a finalizer when the thread dies; -1 when all are taken). It is exposed as
  `ChunkView.ThreadIndex`, the `threadIndex` argument of `IParallelForJob.Execute` and `NativeJobs.CurrentThreadIndex`, and
  is meant for `EntityCommandBuffer.ParallelWriter.ForThread`. Unity code can pass its own `JobsUtility.ThreadIndex`
  (valid while it is below `EntityCommandBuffer.ThreadSlotCount`) or keep the unbound writer.
* **Component kinds** (`ComponentType.IsEnableable`, `IsBuffer`, `BufferElementSize`, `BufferInlineCapacity`): the kind
  is decided once at registration from the marker interfaces and stored in a private `_info` int, so `ComponentType`
  grew from 12 to 16 bytes. Archetype creation reads the kinds from the type registry (not from the passed
  `ComponentType`, which command-buffer playback rebuilds without them) into per-archetype arrays: `Infos`,
  `EnableSlot` (column -> enable slot or -1), `EnableColumns`, `BufferColumns`.
* **Enable bits**: after the data columns each chunk holds `int DisabledCount[EnableableCount]` (padded to 8 bytes) and
  then one bitset per enableable column, `(capacity + 63) / 64` ulongs each; a set bit means enabled. Bits of rows at or
  past `Count` are undefined. New rows start enabled. Every structural path keeps the bits and counts in step:
  create (single and bulk), swap-back remove, moves (bit copied for types both archetypes have; an added enableable type
  starts enabled), bulk moves by query (run copies with a fast path when the source chunk has no disabled row) and the
  relabel merge of partial chunks. Archetypes that differ only by tags get the same-layout (relabel) edge only when their
  enable regions match too (same enableable types, same offsets). `SetComponentEnabled` from jobs is a compare-and-swap
  on the bit's word plus an interlocked add on the chunk's count, so concurrent toggles of rows in one chunk are safe;
  only a real change touches the count, and it bumps the column's change version (the world uses its global version, a
  lookup the global version it captured when it was made, `ChunkView.SetComponentEnabled` the caller's version).
* **Query filters**: at query creation each enableable type in `With` becomes an "enabled" constraint, each `WithDisabled`
  type a "disabled" constraint (its archetype must have the type), an enableable `Without` type stops excluding the
  archetype and becomes a "disabled" constraint that applies only where the type is present, `WithPresent` only requires
  the type, and `WithAny` passes a row when one of the archetype's Any types is present and enabled (plain types count as
  always enabled). `QueryOptions.IgnoreEnabledState` turns all of this off (Without of an enableable type then excludes
  the archetype again). Per archetype the constraints are resolved once to enable slots (`ArchFilter`); per chunk,
  `Evaluate` uses the disabled counts first: it returns "all rows pass" (no mask built, the plain loop runs),
  "no row passes" (chunk skipped) or builds a mask (AND/ANDNOT of the bitsets, OR for Any), and loops walk runs of set
  bits. Chunk jobs see unfiltered chunks; `ChunkView.GetEnabledMask` returns false (every row passes) or fills a mask
  for `ChunkEntityEnumerator`. `CalculateEntityCount`, `CalculateChunkCount`, bulk add/remove/destroy by query and
  `SystemDesc.ReadQuery` (which also reads WithDisabled, WithPresent and enableable Without types) follow the filter;
  bulk ops on a filtered query move only passing rows, one by one, and use the chunk fast paths when every row passes.
* **Generated ForEach loops** keep the filter scratch (`FilterScratch`: one `ArchFilter` plus a 64-word mask) in a struct
  local under `[SkipLocalsInit]`, not in stackalloc: a method with stackalloc cannot use on-stack replacement, so the
  JIT compiled it straight to optimized code without profile data and stopped inlining the job (measured 1.6x slower
  ForEachWithEntity). A chunk with no filter work runs the same plain loop as before enableable components existed.
* **Dynamic buffers**: a buffer column stores a 16-byte header `{ byte* Pointer; int Length; int Capacity }` followed by
  inline storage; an all-zero header is a valid empty inline buffer, so bulk create and column clears need no special
  case. Column size = `AlignUp(16 + inline * elementSize, max(8, elementAlign))`; inline capacity is
  `[InternalBufferCapacity(n)]` or 128 bytes / element size, and the column may take at most half a chunk. `Pointer ==
  null` means the elements are inline (the stored capacity is then 0 and `Capacity` reports the inline capacity). Growing past it moves the elements to one
  native block from the world's allocator (capacity 8 or doubled, aligned to max(16, element alignment)); shrinking with
  `TrimExcess` can bring them back inline. Moves (structural changes, swap-back, bulk moves, relabels) copy the 16-byte
  header and the inline bytes, never the heap block, so a spilled buffer keeps its pointer across moves. Heap blocks
  are freed when the entity is destroyed (single, bulk, destroy-by-query, ECB), when the buffer is removed (single, bulk,
  ECB) and when the world is disposed. `DynamicBuffer<T>` is a 32-byte handle (header pointer, world pointer, column
  size); it stays valid until the entity changes archetype. The generic world API that takes or returns a value
  (`GetComponent<T>`, `SetComponent<T>`, `AddComponent<T>(e, value)`, `CreateEntity<T..>`, `AddComponent(query, value)`)
  throws for buffer types; use `AddBuffer`/`GetBuffer`/`BufferLookup`. `ComponentLookup<T>` of a buffer type throws.
* **ForEach with buffers**: a `DynamicBuffer<E>` type parameter is detected by `ParamKind<T>.IsBuffer`, a static readonly
  bool the JIT folds, so plain parameters compile to the same pointer indexing as before; for a buffer the loop builds the
  handle in a local per row. Passing the element type `E` itself, or `DynamicBuffer<X>` for a non-buffer `X`, throws.
* **Command buffer additions**: `SetComponentEnabled` (op 8, state in the op word, no payload) and `AppendToBuffer`
  (op 9, element payload). A batch made only of Set and SetEnabled commands takes the in-place fast path. In the grouped
  path an entity's SetEnabled commands apply after its final move (adding or removing the type resets its pending state
  to enabled, as a fresh add would), and appends apply after the move in recording order, skipped when a later command
  in the group removes the buffer. Removing and re-adding a buffer in one playback frees the old heap block and starts
  empty. `AddBuffer` on an entity that already has the buffer is a no-op (it does not clear).
* **Jobs and dependency tracking** (`Jobs.cs`, `JobsForEach.g.cs`, `Internal/JobSystem.cs`, `Internal/JobTracker.cs`):
  `JobHandle` is `{ JobRecord*, int generation }`. Records (192 bytes) live in process-wide native pages that are
  never freed (so a stale handle can always read its generation) and hold one 64-bit state word `generation << 32 |
  state` (Free, Pending, Running, Done); claiming is a CAS on the whole word, so a recycled record cannot be claimed
  through an old handle. `Pending` counts a start guard plus unfinished dependencies (up to 8 per record; more are
  folded into "combine" records without a body). A finishing job closes its continuation list under a per-record spin
  lock, hands each dependent its count, publishes Done and recycles the record; a dependent registered while the list
  is closing spins until Done, which keeps "Pending == 0 implies every dependency is Done". Ready jobs go to one
  native ring queue under a spin lock, drained by up to `max(2, ProcessorCount)` pump work items on the .NET thread
  pool (`IThreadPoolWorkItem`, one cached object); the last pump to run dry lingers about 20 us so bursts of schedules
  do not wake a pool thread per job, and a pool thread that finishes a job runs one dependent that became ready
  inline. The job body runs through the same `ParallelRunner` as the blocking calls (pooled runners per body type, 8
  slots), so one async job still fans out over helpers. `Complete` is claim-or-wait: a depth-first walk with an
  explicit stack runs unclaimed dependencies on the calling thread and waits (spin, then a monitor with a 1 ms
  timeout) for ones another thread runs. The managed side of a job (`JobItem<TBody>`: the job struct, the split plan
  and a native snapshot of the query's chunk list) comes from a per-type pool and goes back as soon as the job
  finishes, so after warm-up Schedule and Complete allocate nothing on .NET Core. Exceptions are kept in a managed map
  keyed by record (error path only); an errored record is not recycled until its error is taken by `Complete`,
  absorbed by a dependent that finished, or swept by `CompleteAllJobs`/`Dispose` of its world. The per-world tracker
  (`WorldData.Jobs`, created by the first tracked schedule) keeps, under a native spin lock, the last writer and up to
  8 readers per type index (more fold into a combine record), a "last everything" job for empty access sets, and one
  in-flight entry per job with its type indices (access plus the query's All, Any, WithDisabled and WithPresent types
  and the types of its enable-bit constraints, which covers enableable Without types unless the query ignores the
  enabled state; a query that requires no type marks the entry as touching everything). Structural entry points call a
  hook guarded by `w->Jobs != null && w->Jobs->InFlight != 0`; the hook waits only for entries whose types meet the
  archetype(s) being changed (for `AddComponent` also the added type, for command buffer playback the archetypes the
  commands' entities live in or are created in, plus every type the commands add, remove or set; Set, SetEnabled and
  AppendToBuffer commands add only their type, since they move nothing). Non-structural main-thread writes that cover
  one type call the same hook with that type alone (`JobSync.Type`): `SetComponentEnabled<T>` (enable bits a filtering
  job reads) and `GetBuffer<T>` (a resize reallocates a heap block a job may read); the `ComponentType` overloads stay
  job-callable and do not sync. `DestroyAll` on a query syncs the query's archetypes before it evaluates enable bits.
  Async ForEach reuses the blocking range bodies (`ForEachParallel.g.cs`), which carry the query pointer and resolve
  the enabled-state filter per archetype and chunk while the job runs, so async and blocking ForEach visit the same
  rows. A per-world bitset of types known to be free of in-flight jobs, stamped with a registration epoch, makes
  repeated syncs cheap. Entity and chunk tables that grow while jobs are in flight are retired instead of freed (a
  running `ComponentLookup` may still read them) and freed when the in-flight count reaches zero.
* **Systems** (`Systems.cs`, `Internal/SystemGraph.cs`, `SystemScheduler.cs`): `SystemDesc` is a 304-byte blittable
  struct with sorted read and write type lists (32 each; declaring a write removes the read), an exclusive flag and up to
  8 explicit `After` predecessors. Two systems conflict when either is exclusive or one writes a type the other reads or
  writes; command-buffer writes do not count, since they play back after the run. The graph is built in native memory with
  pointer code: for every pair i < j an edge i -> j when they conflict or j names i in `After` (so conflicting systems run
  in registration order), then a transitive reduction with reachability bitsets, CSR predecessor and successor lists, and
  levels (longest path). `SystemScheduler` (a managed class: it boxes the system structs and uses a lock) runs a
  dependency-count dispatcher: systems whose predecessors are done go into a ready queue; the caller of `Run` and up to
  `MaxThreads - 1` pool helpers take systems from it; a system starts as soon as its own predecessors finish (no barrier
  between levels). Each system has its own `EntityCommandBuffer`; after the run the buffers play back in registration
  order, so the result equals running the systems one by one in registration order. `DependencyHandle` points at native
  per-system completion generations and is job-callable (`IsCompleted`). Before a run, and after every exclusive system,
  the scheduler refreshes every query's chunk cache, so systems running at the same time only read shared queries.
  A system exception stops dispatch (systems already running finish), clears the command buffers and is rethrown as
  `AggregateException` from `Run`/`Complete`.
  With one worker (`MaxThreads = 1`, or a single system) `Run` walks an order computed at Build (the FIFO order the
  dispatcher produces with one worker) with no locks or hand-offs: about 17 ns per empty system. With more workers the
  scheduler keeps a moving average of each system's run time and wakes pool helpers only when the ready systems' total
  pays for a wake-up (about 10 µs; unmeasured systems count as big), so measured tiny systems run on the threads already
  working; idle workers spin up to 20 µs on a completion counter before sleeping or leaving. Before a system starts, it
  completes only the in-flight async jobs that touch its declared types (`JobSync.CompleteConflicting`).
* **System groups and playback points** (`SystemGroups.cs`, `SystemPipeline.cs`, `Internal/SystemSorter.cs`): a
  `SystemPipeline` is a tree of groups (empty structs implementing `ISystemGroup`), systems and command-buffer playback
  points (`ICommandBufferPoint`). `UpdateInGroup`, `UpdateBefore` and `UpdateAfter` attributes (read by reflection once
  per type and cached process-wide) place and order them; `OrderFirst`/`OrderLast` put a child in the first or last of
  three buckets. Each group's children are sorted once by `SystemSorter` (pointer-only Kahn sort with registration-index
  tie break per bucket; a cross-bucket edge that agrees with the buckets is implied, one that contradicts them is ignored
  with a warning; a cycle throws with the names). An order between nodes in different groups moves their ancestors
  under the closest common group; ordering a node against its own ancestor throws; an unknown target is a warning
  (silently skipped for the built-in groups and points). The sorted tree is flattened into stages: runs of consecutive
  systems inside one group form a segment, run by its own `SystemScheduler` (non-conflicting systems in parallel;
  bucket order and explicit orders inside the segment become graph edges), and each point is a stage that plays the
  buffers recorded for it. A point plays every system's buffer for it, starting with the first system after the point
  and wrapping around, so commands from systems after the point play at the next update in the same position. Before a
  buffer plays, the jobs registered with `AddJobHandleForProducer` complete. A system's own `ctx.CommandBuffer` plays at
  the end of its segment. The plan is cached until the next `Add`; system structs, their point buffers and their own
  buffers (all owned by the pipeline, not the segment schedulers) survive rebuilds. Segment graphs are built on the
  thread pool when the pipeline has at least 64 systems. Steady-state `Update` allocates nothing.
* **Command buffer used-slot mask**: `EcbData` keeps a 4-word bitmask of slots written since the last reset (set with a
  CAS on a slot's first write) and allocates its 193-slot array (12 KiB) on the first command. Empty checks, playback,
  reset and counting walk only marked slots, so an unused buffer costs a few loads and about 100 bytes; scheduler and
  pipeline runs with many systems that record nothing no longer scan 193 slots per system.
