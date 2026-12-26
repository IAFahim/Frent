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
   Exceptions thrown from job-callable code use constant string messages only, and sit behind `FRENT_NATIVE_CHECKS`,
   `FRENT_SAFETY` or a `[Conditional]` check helper so release builds have no branches.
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
    public void ScheduleParallel<TJob>(TJob job) where TJob : struct, IChunkJob;   // .NET worker threads, splits by chunk; blocks until done
    public void ScheduleParallel<TJob>(TJob job, in ScheduleOptions options) where TJob : struct, IChunkJob;
    public void ScheduleParallelForEach<TJob, T1>(TJob job[, in ScheduleOptions]);            // up to T1..T4, splits by chunk (inside chunks when there are few)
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
// ---- Change filters (Unity: WithChangeFilter, SetChangedVersionFilter, LastSystemVersion)
// QueryBuilder/QueryDesc: WithChangeFilter<T>() / (type); ChangeFilterCount, GetChangeFilter(i)
// NativeQuery: ChangeVersion, WithChangeVersion(uint since) (copy of the handle), HasChangeFilter, DidChunkChange(in chunk)
// SystemContext: uint LastSystemVersion (world version when the system last finished; the scheduler bumps per system)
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

// ---- Prefabs and instantiation (Unity: Prefab, LinkedEntityGroup, EntityManager.Instantiate)
public struct Prefab { }                                  // tag: queries skip it unless they mention it or ask for it
[InternalBufferCapacity(8)] public struct LinkedEntityGroup : IBufferElementData { public Entity Value; }  // root first
public static class EntityReferences                      // main thread: where a component holds Entity fields
{
    public static void Register<T>() where T : unmanaged;                 // finds Entity fields by reflection (nested too)
    public static void Register<T>(params int[] byteOffsets) where T : unmanaged;
    public static void Register(ComponentType type, int* byteOffsets, int count);
    public static int[] GetOffsets(ComponentType type);   // buffer element types are discovered without registering
}
// NativeWorld: Entity Instantiate(Entity prefab); Instantiate(prefab, Entity* output, int count);
//              Instantiate(prefab, int count); Instantiate(prefab, Span<Entity> output)
//   Copies every component, enabled bits and buffers (heap blocks deep-copied); the copy loses Prefab. A root with a
//   LinkedEntityGroup instantiates the whole group and remaps Entity values that point inside the group.
//   DestroyEntity(root) also destroys the live members of its group.
// EntityCommandBuffer.Instantiate(Entity prefab) / ParallelWriter.Instantiate(int sortKey, Entity prefab) -> deferred entity
// QueryOptions.IncludePrefab: match prefab entities too

// ---- Singletons (Unity: GetSingleton, SetSingleton, GetSingletonEntity, GetSingletonBuffer)
// NativeQuery and NativeWorld (by type): HasSingleton, GetSingletonEntity, TryGetSingletonEntity, GetSingleton<T>,
//   GetSingletonRW<T> (ref; bumps the change version), SetSingleton<T>, TryGetSingleton<T>, GetSingletonBuffer<E>(readOnly),
//   TryGetSingletonBuffer<E>. Get* throws InvalidOperationException with a constant message unless exactly one entity
//   matches (enabled-state filtering applies). NativeQuery also has ComponentType overloads.

// ---- Blob assets (Unity: BlobBuilder, BlobAssetReference<T>, BlobArray<T>, BlobPtr<T>, BlobString)
public struct BlobArray<T> { int Length; ref T this[int]; void* GetUnsafePtr(); T[] ToArray(); }   // relative offset
public struct BlobPtr<T>   { bool IsValid; ref T Value; T* GetUnsafePtr(); }                       // relative offset
public struct BlobString   { int Length; byte* GetUnsafePtr(); string ToString(); }                // UTF-8, 0-terminated
public struct BlobAssetReference<T> : IEquatable<...>     // 8 bytes (pointer to the root); a valid component field
{
    public bool IsCreated; public ref T Value; public int Length; public ulong Hash; public void Dispose();
    public static BlobAssetReference<T> Create(in T value, NativeAllocator allocator);
    public int SerializedSize; public void Serialize(byte* destination); public byte[] Serialize();
    public static bool TryDeserialize(byte* data, int length, NativeAllocator allocator, out BlobAssetReference<T> blob);
    public static BlobAssetReference<T> Deserialize(byte* data, int length, NativeAllocator allocator);
    public static BlobAssetReference<T> Deserialize(byte[] data [, NativeAllocator allocator]);
}
public struct BlobBuilder : IDisposable                   // BlobBuilder(NativeAllocator allocator, int chunkSize = 64 KiB)
{
    public ref T ConstructRoot<T>();
    public BlobBuilderArray<T> Allocate<T>(ref BlobArray<T> array, int length);
    public BlobBuilderArray<T> Construct<T>(ref BlobArray<T> array, T* values, int length);   // also ReadOnlySpan<T>
    public ref T Allocate<T>(ref BlobPtr<T> ptr);
    public void AllocateString(ref BlobString str, byte* utf8, int byteLength);              // also string
    public BlobAssetReference<T> CreateBlobAssetReference<T>(NativeAllocator allocator);
}
public static class BlobHash { public static ulong Compute(void* data, long length); }

// ---- World serialization (Unity: SerializeUtility, entity scenes; main thread only)
public unsafe struct NativeByteWriter : IDisposable   // growable native byte stream: Create(capacity[, allocator]), Length,
{ byte* GetUnsafePtr(); byte* Allocate(long); void Write<T>(in T); void WriteBytes(void*, long); void Align(int);   // Capacity,
  void Clear(); byte[] ToArray(); void CopyTo(Stream); void Dispose(); }                                             // EnsureCapacity
public unsafe struct NativeByteReader { NativeByteReader(byte* data, long length); long Position, Length, Remaining;
  bool TryRead<T>(out T); T Read<T>(); byte* TryReadBytes(long); byte* ReadBytes(long); bool TryAlign(int); }
public static class WorldSerializer
{
    public const uint Magic; public const int FormatVersion;
    public static void Write(NativeWorld world, NativeByteWriter writer, WorldWriteOptions? options = null);
    public static void Write(NativeWorld world, NativeQuery query, NativeByteWriter writer, WorldWriteOptions? options = null);
    public static byte[] WriteToArray(NativeWorld world [, NativeQuery query], WorldWriteOptions? options = null);
    public static void Write(NativeWorld world [, NativeQuery query], Stream stream, WorldWriteOptions? options = null);
    public static WorldReadResult Read(NativeWorld world, ref NativeByteReader reader, WorldReadOptions? options = null);  // also byte*/length, byte[], Stream
    public static bool TryRead(NativeWorld world, ref NativeByteReader reader, out WorldReadResult result,
                               out WorldReadFailure failure, WorldReadOptions? options = null);                       // also byte[], Stream
    public static string MessageOf(WorldReadError error);
}
public sealed class WorldWriteOptions { bool Checksum = true; }
public sealed class WorldReadOptions { Func<string, Type?>? TypeResolver; bool VerifyChecksum = true; bool CollectEntities;
                                       LoadedBlobAssets Blobs; WorldReadOptions AddToEachEntity<T>(in T value); }
public struct WorldReadResult { int EntityCount, ArchetypeCount, BlobCount, NewBlobCount; LoadedBlobAssets Blobs; Entity[]? Entities; }
public enum WorldReadError { None, InvalidHeader, UnsupportedVersion, ByteOrderMismatch, Truncated, ChecksumMismatch,
                             CorruptData, MissingType, TypeChanged, InvalidBlob }
public struct WorldReadFailure { WorldReadError Error; string? TypeName; string Message; }
public sealed class WorldSerializationException : IOException { WorldReadError Error; string? TypeName; }   // constant Message
public unsafe struct LoadedBlobAssets : IDisposable { static Create(NativeAllocator); bool IsCreated; int Count;
                                                      BlobAssetReference<T> Get<T>(int index); void Dispose(); }

// ---- Transform hierarchy (namespace Frent.Native.Transforms; math in Frent.Native.Mathematics)
// float3, float4, quaternion, float3x3, float4x4: Unity.Mathematics names, field order and sizes (column-major float4x4);
// static class math: dot, cross, length, normalize, mul (matrix, quaternion), rotate, transform, conjugate, inverse,
// fastinverse (rigid), inverseuniformscale (rotation * uniform scale + translation), mulaffine, transpose, ...
public struct LocalTransform { public float3 Position; public float Scale; public quaternion Rotation;     // 32 bytes
                               float4x4 ToMatrix(); LocalTransform Inverse(); TransformPoint(..); FromMatrix(..); ... }
public struct PostTransformMatrix { public float4x4 Value; }   // local matrix = LocalTransform.ToMatrix() * Value
public struct LocalToWorld { public float4x4 Value; }          // = LocalToWorld(parent) * local matrix
public struct Parent { public Entity Value; }                  // user-owned
public struct Child : IBufferElementData, ICleanupComponent { public Entity Value; }  // [InternalBufferCapacity(8)], owned by ParentSystem
public struct PreviousParent : ICleanupComponent { public Entity Value; }  // owned by ParentSystem (also records the entity it was written for)
public struct Static { }                                       // opt-in tag: not moved by its ancestors
public static class TransformHelpers { float4x4 ComputeWorldMatrix(NativeWorld, Entity);   // from components, main thread
  LocalTransform ComputeLocalTransform(in float4x4 world, in float4x4 parentWorld[, in float4x4 postTransform]);  // job-callable
  void SetParentKeepWorld(NativeWorld, Entity child, Entity newParent); }                  // main thread
public unsafe struct ParentSystem : ISystem, IDisposable       // main thread, structural: SystemDesc Describe() => Exclusive()
{ static ParentSystem Create(NativeWorld); void Run(NativeWorld); bool KeepWorldTransformOfOrphans; void RequestFullUpdate(); }
public unsafe struct LocalToWorldSystem : ISystem, IDisposable // reads LocalTransform, PostTransformMatrix, Parent, Child; writes LocalToWorld
{ static LocalToWorldSystem Create(NativeWorld); void Run(NativeWorld, in ScheduleOptions); int WideSplitThreshold;
  LocalToWorldPass BeginUpdate(NativeWorld[, bool splitWide]); bool NextWideBatch(ref LocalToWorldPass, out int count);
  void EndUpdate(in LocalToWorldPass); void RequestFullUpdate(); }
public struct LocalToWorldPass { NativeQuery ChildrenQuery, RootsQuery, RootsWithChildrenQuery; bool RunMark, Full;
  MarkTransformHierarchyJob MarkJob; RootLocalToWorldJob RootJob; ChildLocalToWorldJob ChildJob;   // three IChunkJobs, Burst-compatible
  WideChildLocalToWorldJob WideJob; }                          // IParallelForJob, wide rounds (splitWide only)
public static class TransformSystems { TransformSystemIds Add(SystemScheduler, NativeWorld); void Dispose(SystemScheduler, in TransformSystemIds); }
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
  64 bytes) start at byte 40, right after the 40-byte chunk header, so the first six slots share the header's cache line
  (a per-chunk pass that reads the count and stamps or checks a version touches one line, not two); the metadata block is
  rounded up to 16 bytes, 112 bytes for up to 16 columns. For Position + Velocity (24 B) a chunk holds 580 rows.
* **Change versions**: structural changes, `SetComponent`, `ForEach`/`ForEachWithEntity` (for the columns they pass by ref),
  `ComponentLookup.SetComponent` and `ChunkView.MarkChanged` bump versions. `GetComponent` (ref), the lookup indexer and
  `ChunkView.GetComponents` do not; call `MarkChanged` after writing through raw pointers.
* **Change filters**: `QueryData` keeps the change-filter type list; the version to compare against lives on the
  `NativeQuery` handle (`_changeVersion`, 4 bytes; the handle is 24 bytes), so one cached query serves many users.
  `EnableOps.Resolve(q, a, f, since)` adds the archetype's change-filter columns to the `ArchFilter` (none present = the
  archetype never passes), and `Evaluate` checks them first: a chunk passes when some column's version `v` has
  `(int)(v - since) > 0`, otherwise it returns 0 before any bitset work; with no enable constraints a passing chunk runs
  the plain loop. `HasFilter` is true for every archetype of a change-filtered query, so counts, ForEach, the parallel
  bodies (which carry `Since`) and bulk ops all go through `Resolve`/`Evaluate`. Chunk jobs (`RunChunks`,
  `ScheduleParallel(IChunkJob)`, `ChunkIterator`) skip rejected chunks with `WorldOps.ChunkPassesChange` and keep the
  flat-list index. Bulk add/remove by a change-filtered query classifies every archetype and collects the passing
  entities of partial ones before the first move, since a move marks the chunk it lands in and could otherwise make
  rows of a later archetype pass. The scheduler bumps `GlobalVersion` (CAS, skipping 0) when each system finishes and
  records `bumped - 1` as that system's `LastSystemVersion`: its own writes are not newer, everything written later is.
  Concurrent systems never write a type another one reads, so the race between a concurrent write and a bump cannot
  hide a change from a reader that declared the type.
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
* **ScheduleParallel**: one pooled runner per job type; helpers are the `WorkerPool` threads, or thread-pool items
  (`IThreadPoolWorkItem` on .NET Core 3+; on netstandard2.1 `BackgroundThreads`, Frent.Native's own parked threads, since
  that target's thread-pool queue call allocates; neither allocates)
  when the pool is taken. The caller works too and then waits for every helper that joined. Exceptions are rethrown as
  `AggregateException`. The runner's wait event is made to allocate its lock once at construction, and its counter
  array grows once to the thread count, so later runs never allocate.
* **ForEach row loops** (`ForEachRows` in `ForEach.g.cs`, shared by `ForEach*` and `ScheduleParallelForEach*`): one call
  site per chunk (or per enabled run of a masked chunk) into an aggressively inlined loop that walks typed column pointers,
  unrolled 4x, with `job.Execute(ref r1[0], ...)`; buffer parameters (`ParamKind<T>.IsBuffer`, a JIT-time constant) take
  the indexed `ForEachArg.Get` path instead.
* **ForEach kernels** (`Frent.Native.Generator`, `ForEachKernels.cs`): RyuJIT never vectorizes that loop, so the source
  generator writes a kernel per `IForEach` job, `int Kernel(ref TJob, T1*, ..., int rows)`, which handles whole vectors of
  rows and returns how many; `Execute` does the rest. `LaneEvaluator` runs `Execute` on symbols (through Roslyn's
  IOperation tree) and refuses anything whose result, order or side effect a vector could change; `LaneEmitter` then reads
  the columns as flat arrays of numbers and writes one `Vector<T>` operation per operation. With 3 values per row and 8 per
  vector, lane masks repeat every 3 vectors, so no value moves inside a vector. A module initializer registers the
  kernels per assembly (`ForEachKernels.Register`), and `ForEachKernel<TJob, ...>.Rows` holds the pointer in a static
  readonly field, so a job without a kernel costs nothing. Same bits as `Execute`, except which NaN a NaN is. The kernels
  exist in the net8.0 and net10.0 builds only.
* **The same in Unity** (`LaneEmitter.Burst.cs`, `ForEachKernels.cs` of `com.frent.native`): Burst vectorizes the row loop
  itself unless `Execute` has a branch or a component holds a `float3` (which Burst reads as one value). For those jobs the
  generator writes plain number loops without branches over `float*` columns, and `ScheduleForEach` schedules
  `ForEachKernelJob<TJob, TKernel, ...>` instead of `ForEachJob<TJob, ...>`; an `IJobEntity` calls its kernel from its
  chunk job. Unrolling the row loop by hand was measured in Unity 7 and gained nothing. Burst makes a masked store of
  `p = c ? x : p`, which AMD processors run up to ten times slower than a whole one, so the loop hides that pattern or
  chooses on the bits, whichever measured faster (`Stored`, `OnBits`).
* **Command buffer layout**: 193 byte buffers (slots), each one contiguous native block that doubles from 4 KiB: slot 0
  is the direct (main-thread) writer, slots 1..64 are lanes picked by a hash of the sort key (a writer takes the lane's
  spin lock with one CAS and releases it with a volatile store), slots 65..192 are per-thread buffers used by
  `ParallelWriter.ForThread(threadIndex)` with no atomic operation at all. Commands are packed unaligned:
  `[op | log2(align) << 4][Entity 8][ushort type][ushort size][payload]` (13-byte header; create 17 bytes, destroy 9,
  a 13-byte sort-key record `[op][key][commands][bytes]` is written only when the key changes; its count and length are filled in when the run ends, so playback jumps from run to run). Deferred entities are `Entity(-(id+1), 1)` with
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
  component (`ComponentType.IsCleanup`, kind flag `FlagCleanup` = 16 in `_info`, recorded at registration; a buffer is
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
* **Parallel scheduler** (`Internal/ParallelRunner.cs`, `QueryParallel.cs`): the number of workers is
  `clamp(entities / MinItemsPerThread, 1, MaxThreads)` (defaults: 16 Ki entities per worker, `Environment.ProcessorCount`),
  so small queries run inline on the caller, with two exceptions (`ScheduleOptions.PlanRun`): helpers that are still
  awake from a run just before join from `MinItemsPerThread / 8` entities per worker (they cost no wake-up), and a stream
  of small runs less than 50 µs apart wakes them once. Units: `ScheduleParallel` (chunk jobs) uses chunks;
  `ScheduleParallelForEach*` uses whole chunks when there are at least `BatchesPerThread` per worker (no prefix sums, no
  chunk search, enable masks resolved once per archetype run) and otherwise a flattened entity range (prefix sums of chunk
  counts, batches of at least 64 entities that may split a chunk). Units are cut into one contiguous partition per worker,
  each with its own atomic cursor on its own cache line, handing out about `BatchesPerThread` (8) batches per worker. The
  caller starts on partition 0 and pool worker i on partition i + 1, so repeated runs over the same query give each core
  the same chunks (a 100k-entity pass fits in four L2 caches but not one); a thread whose partition is empty steals
  batches from the next partitions, so a late helper only shifts work. Helpers join through a state word (open bit +
  active-helper count): when the caller runs out of batches it closes the state, spins up to 200 µs for the helpers that
  joined, then blocks; a helper that starts late never blocks the caller, and nested or concurrent schedules cannot
  deadlock. Up to 8 pooled runners per job type, so async jobs of one type that run at the same time do not allocate.
  Exceptions are rethrown as `AggregateException` (also when the job ran inline).
* **Worker pool** (`WorkerPool` in `Internal/ParallelRunner.cs`): `ProcessorCount - 1` (at most 64) background threads,
  created on first use. After a run each one polls for the next run for 50 µs, then blocks on its own event. The caller
  wakes at most one sleeper; every woken worker wakes the next before it starts (a wake cascade), so a futex wake costs
  the caller one syscall at most. One run owns the pool at a time; a run that finds it taken (a nested call from a job,
  or a second thread scheduling at the same time) queues thread-pool items instead. Pool threads are .NET threads with
  their own `JobThreadIndex`; job bodies are unchanged and Burst-compatible.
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
  hook guarded by `JobSync.Pending(w)` (`w->Jobs != null && w->Jobs->InFlight != 0` in Release builds); the hook waits only for entries whose types meet the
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
* **Job safety** (`Internal/JobSafety.cs`, compiled only with `FRENT_SAFETY`, which Debug builds define): a process-wide
  registry (managed, one lock) holds a node per uncompleted `JobHandle` record (world job, `NativeJobs.Schedule` job or
  combined handle), keyed by (record, generation), with its access set, the types structural changes look at, the
  command buffers its struct holds and its logical dependencies: `dependsOn`, plus for world jobs the earlier world
  jobs it conflicts with (its own last-writer/readers bookkeeping that, unlike the tracker, keeps finished jobs). A node
  lives until the job is completed by a sync point (`Complete` on it or on a node depending on it, `CompleteJobs`,
  `CompleteAllJobs`, a structural or type sync that waited for it, world dispose), not until it finishes, as in Unity.
  Per world, a native `SafetyCounters` block (`WorldData.Safety`) keeps per-type read and write counts of the nodes,
  so the job-callable checks (`SafetyChecks`) are a few pointer reads with no lock; grown tables are retired, not freed.
  Scheduling scans the job struct for `ComponentLookup`/`BufferLookup`/`EntityCommandBuffer` fields at offsets found
  once per type by reflection (markers written into a boxed default) and marks the lookups in the copy the job runs
  with as in-job (`LookupSafety`, 16 bytes, inside each lookup in safety builds). A world job only needs checking
  against `NativeJobs.Schedule` nodes (the tracker orders it after every conflicting world job); an untracked job takes
  its world and access from its lookups and is checked against every node that is not an ancestor. Scheduled chunk jobs
  carry a native copy of their access set in `ChunkView` (pooled per `JobItem`). `SystemScheduler.RunOne` installs a
  per-system `[ThreadStatic]` recorder around `Update`; the main-thread entry points report to it, and the result is
  compared with the `SystemDesc` (exclusive systems skipped). In Release builds none of these fields, branches or
  calls exist; `DynamicBuffer.CheckWritable` is `[Conditional("FRENT_SAFETY")]`.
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

* **Prefabs and Instantiate** (`Prefabs.cs`, `Internal/PrefabOps.cs`): the world registers `Prefab` and
  `LinkedEntityGroup` at creation and keeps their type indices in three new `WorldData` fields (`PrefabTypeIndex`,
  `LinkedGroupTypeIndex`, `Extras`). `Extras` is a lazily created `WorldExtras` block that holds one `InstantiatePlan`
  per source archetype and the singleton query cache; it is freed with the world. A plan stores the destination
  archetype (the source minus `Prefab`, found through the remove edge), the edge's column copy list, the buffer columns
  and the columns that hold `Entity` values (with their byte offsets). Plans are rebuilt when `EntityReferences`
  changes. Single instantiate creates a row without clearing it, copies each column, copies the enabled bits and
  deep-copies spilled buffers. A copy whose length fits the inline capacity goes back inline; a longer one gets a heap
  block sized to its length. Batch instantiate creates the rows without clearing and fills each column range with a
  doubling memcpy. It clears the enabled bits that are off in the source and updates the disabled counts per chunk.
* **Entity remapping**: after copying a group, every `Entity` value whose version is above 0 and that equals a group
  member is replaced by that member's copy. Values that point outside the group are kept. The values that are remapped
  are the elements of buffers whose element type contains `Entity` fields (found by reflection, nothing to register) and
  the fields of components registered with `EntityReferences`. An unregistered component keeps its original values. A
  single instantiate without a group still remaps references to itself. Remap uses a linear search for up to 16 members
  and an open-addressing map above that. Members are read from the root's `LinkedEntityGroup` (root first, duplicates
  dropped); every member must be alive, otherwise instantiate throws. Up to 32 members use stack memory; a group of one
  copy takes a row-by-row path, and a batch copies each member as a batch and remaps per member.
* **Group destroy**: `DestroyEntity` on an entity whose archetype has the `LinkedEntityGroup` column destroys the root and
  every live member, one level deep (a member's own group is not followed). Destroy by query and ECB destroy do the
  same; ECB and query destroy skip members that were already destroyed. Other archetypes take the old path unchanged.
* **Prefab exclusion**: `GetOrCreateQuery` adds the `Prefab` bit to the query's None mask unless the description has
  `QueryOptions.IncludePrefab` or mentions `Prefab` in any list. Because the mask is per archetype, the exclusion costs
  nothing per entity. Queries built before this change behave the same, apart from no longer matching prefabs.
* **Command buffer Instantiate**: op 14 (chosen to stay clear of numbers other branches may add), 17 bytes:
  `[op][deferred Entity][source Entity]`. The source must be a real entity, not a deferred one. The copy is taken when
  its command group plays, so it reflects the source as it is at playback, after earlier commands for other entities.
  Later commands for the deferred entity in the same buffer apply to the copy (it is handled like `CreateEntity`, and a
  buffer that contains it skips the unique-entity fast path). Deferred entities stored inside component values are not
  remapped.
* **Singletons**: the world-level methods use one cached query per type (`With<T>()`), found through an `IntMap` in
  `WorldExtras`, so a lookup is a hash probe plus a walk over the matching archetypes. The query-level methods walk the
  query's archetypes with the enabled-state filter and stop at the second match. Errors use constant messages.
* **Blob assets** (`Blob.cs`): a blob is one allocation: a 32-byte `BlobHeader` (hash, payload length, root size,
  allocator), then the root, then the other allocations in creation order, each aligned (at most 16). `BlobArray`,
  `BlobPtr` and `BlobString` store an `int` offset relative to the offset field itself, so a blob works at any address
  and can be copied or loaded with one memcpy. Because the offset is relative, these structs must be read by `ref`
  through `Value` (never copied to a local). The builder allocates zeroed memory in 64 KiB chunks (larger requests get
  their own chunk) and records each offset field as a patch. `CreateBlobAssetReference` lays out the allocations, writes
  the relative offsets and computes the content hash (`BlobHash.Compute`, a 64-bit multiply-xorshift hash over the
  payload). Serialized form: magic `FBLB`, format version 1, hash, length and root size (24 bytes), then the payload, in
  native byte order. Deserialize checks the magic, version, root size, length and hash. `BlobAssetReference<T>` is a
  pointer, so it can be a component field and read from jobs; it is not reference counted, and the owner calls
  `Dispose` once.
* **Transform hierarchy** (`Transforms/`): new files only; the core is unchanged. The math types copy the public layout of
  Unity.Mathematics (`float3` 12 bytes, `quaternion` = one `float4 value` as x, y, z, w, `float4x4` four `float4` columns,
  column-major, translation in `c3`), so Unity code can reinterpret them; no System.Numerics in job-facing signatures. The
  lower-case names mirror Unity's, so a file should not import both namespaces. `LocalTransform` is Position (12),
  Scale (4), Rotation (16) = 32 bytes. Semantics: `local = TRS(Position, Rotation, Scale) * PostTransformMatrix` (missing
  parts are identity), `LocalToWorld(child) = LocalToWorld(parent) * local`; a root without `LocalTransform` keeps the
  `LocalToWorld` its owner writes; a child without `LocalToWorld` is skipped with its subtree. The job kernels
  (`TransformMath`) are scalar float code in the netstandard2.1 build (what Burst compiles) and `Vector128` code with the
  same operation order (no FMA) on net8.0+, so both builds give the same results.
* **ParentSystem** (exclusive, main thread): `PreviousParent` and `Child` are cleanup components, so destroys are
  found directly: a destroyed child is a pending entity in the PreviousParent-without-Parent query (with the children
  whose Parent was removed), a destroyed parent a pending entity in `Child` + `CleanupEntity`. It gathers operations from
  five queries (Parent without PreviousParent = attach; Parent and PreviousParent in chunks whose Parent or PreviousParent
  column changed = reparent, copy or invalid parent; PreviousParent without Parent = detach or destroyed child; Child with
  CleanupEntity = destroyed parent, whose live children that are still registered with it and still name it become
  orphans; Child without CleanupEntity = holders, for validation), then applies them: orphans (parent dead, pending,
  `Entity.Null` or itself) lose Parent and PreviousParent one by one (optionally getting a LocalTransform decomposed from
  their last LocalToWorld); attaches get PreviousParent by one bulk add over the query; new parents get a Child buffer;
  removals are grouped per old parent (heap sort of `parent index << 32 | op`, pending old parents skipped), one in-order
  delete for a single child or a hash set and one compaction for several; appends follow in query order; detached and
  destroyed children drop PreviousParent by one bulk remove (which frees destroyed children), destroyed parents drop
  Child by one bulk remove (which frees them unless other cleanup components hold them). Buffers left empty are removed.
  A registered child whose Parent still names the parent it is registered with needs no lookup (that parent is live, or
  pending with the Child buffer that lists it), so a children chunk that changed only because rows moved costs two
  column reads per row; such a child of a pending parent is left to the destroyed-parent gather, so each orphan is
  handled once. Copies: `Instantiate` copies cleanup components, so `PreviousParent` also stores the index and version
  of the entity it was written for (plain ints, so an instantiate that remaps `Entity` fields never touches them); a row
  whose stored self differs is a copy and is registered with its Parent (append unless already listed). A copied Child
  buffer is caught by an owner table (one int per entity slot, native, grown to the entity high-water mark): it holds
  the version of the holder whose buffer the system created or validated. Holders in chunks whose Child column changed
  are checked against it (one read per row); only a holder that does not match (a copy, a load, a user-added buffer) is
  validated entry by entry, keeping an entry only when the child is alive, its PreviousParent names the holder and
  itself, and it is not listed twice (hash set). `RequestFullUpdate` validates every entry. There is no count
  bookkeeping and no scan of the hierarchy after a destroy; a quiet frame costs chunk version checks and four empty
  query iterations.
* **LocalToWorldSystem**: three chunk jobs, each run with `ScheduleParallel` and planned on the rows of chunks that
  changed (a quiet frame wakes no thread). (1) Mark: for children chunks whose LocalTransform, PostTransformMatrix or
  Parent column changed, mark every row's ancestors in a per-entity-slot byte table (native, owned by the system, sized
  to the entity high-water mark), climbing until a root or an already marked entity, so concurrent climbs and cycles stop.
  (2) Roots: TRS (* PostTransformMatrix) for root chunks whose LocalTransform or PostTransformMatrix changed; marks the
  LocalToWorld column. (3) Walk: per root with a Child buffer, depth first with an explicit stack (32 frames inline, then a
  heap block from the world's allocator): a child is recomputed when its parent was or its own chunk's LocalTransform,
  PostTransformMatrix or Parent column changed, and its subtree is entered only when it was recomputed or is marked.
  Column offsets are cached per archetype and the change check per chunk across siblings. Trees of different roots are
  independent, so the walk splits over chunks of roots; its per-thread minimum is scaled by (roots + children) / roots.
  The dirty table is cleared after the update when anything was marked.
* **Change versions in the transform systems**: both systems compare against the global version of their previous update
  minus one, not the version itself: writes made after an update at the same global version (later systems of the frame,
  command buffer playback after a scheduler run) must not be missed. The cost is that a change is processed in the update
  that sees it and once more in the next one. Their own LocalToWorld writes do not retrigger the walk (root changes are
  read from LocalTransform and PostTransformMatrix). Change detection is per chunk, so every row of a changed chunk is
  recomputed. The first update after `Create` or `RequestFullUpdate` recomputes everything.
* **Transform deviations from Unity**: `Instantiate` copies cleanup components, so copied PreviousParent and Child
  values are detected (self index, owner table) instead of never existing; children of a destroyed parent become roots
  and keep their LocalTransform (or, with `KeepWorldTransformOfOrphans`, their world matrix), their own children stay
  attached; cycles are not detected (entities in a cycle are never reached by the walk; the mark pass stops after one
  lap); `Static` keeps LocalTransform and Parent and is recomputed on its own changes (no baking-time flattening); the
  systems are structs whose native state is shared by copies, created with `Create` and freed with `Dispose` (the
  scheduler does not dispose systems). `LocalToWorldSystem.BeginUpdate`/`NextWideBatch`/`EndUpdate` expose the jobs and
  queries so Unity can schedule them as its own jobs (`GetChunk(i)` after `UpdateChunkCache`).

* **World serialization** (`Serialization/`, new files only; one line in `Frent.Native.Perf/Program.cs` adds the
  `--serialize` switch). Main thread; managed bookkeeping (lists, dictionaries) lives only for the duration of a call.
  Stream layout, machine byte order, every section 8-byte aligned relative to the header:
  * header (64 bytes): magic `FNWD`, format version 2 (version 1 still loads), header size, byte-order mark `0x01020304`, flags (bit 0 =
    checksum present), total length, checksum, type count, archetype count, blob count, entity count.
  * type table, per type: stable name and assembly name (UTF-8, ushort length), size (element size for buffers),
    kind (1 enableable, 2 buffer, 4 tag, 8 shared, 16 chunk), 64-bit layout hash, the `Entity` field offsets and the
    `BlobAssetReference` field offsets of one component or element. A shared or chunk type stores its value size and the
    layout of the value struct (`SharedComponentKey<T>`/`ChunkComponentKey<T>` names resolve by resolving `T` and
    wrapping it). Version 1 stored them as tags of size 0 (`TypeIdentity.Legacy*` reproduces that identity), so a version 1
    stream loads them with default values.
  * blob table, per distinct blob: content hash, payload length, root size, payload (the blob format is position
    independent, so it is copied as is).
  * per archetype with entities: type count, entity count, block length, type ids (indices into the type table),
    (version 2) the value of each shared type in type order (blob ids patched, 8-byte aligned), and when the block has
    chunk types the saved chunks: segment count, the first block row of each saved chunk, then per segment one value per
    chunk type in type order (8-byte aligned); then the saved `Entity` (index and version) of every row, then per type in that order: a data column (`count * size` bytes
    copied chunk by chunk, blob pointers replaced by blob id + 1), or a buffer (lengths, total element count, the
    elements); then one bitset of `count` bits per enableable type.
  The type identity (`TypeIdentity`) is computed once per type by reflection the first time the serializer meets it (not
  inside `TypeRegistry.Register`, which stays unchanged and cheap): every leaf field (primitive, enum, pointer, `Entity`)
  is found by walking nested structs, its byte offset is measured by writing a pattern without zero bytes into a boxed
  default value and finding the first changed byte, and the hash is `BlobHash` over a canonical text of kind, size and
  `path@offset:type` per leaf (generic arguments add their own layout hash to the path). The same walk yields the
  `Entity` offsets (merged with `EntityReferences`) and the `BlobAssetReference` root-pointer offsets. The checksum is
  a 4-lane multiply-add-rotate over 32-byte blocks plus a final avalanche (one multiply per 8 bytes, the same scalar code
  on every target, so streams are portable between the netstandard2.1 and net8+ builds).
  Load runs in two passes. Pass 1 parses and validates the whole stream without creating entities: header, checksum,
  type resolution and identity checks, blob lengths and content hashes (and lookups in the blob set passed in), every
  archetype block (type ids, entity ids with positive versions, buffer lengths against the element count, blob ids
  against the blob count, the block length), then the saved-id table (dense, 16 bytes per saved index, or an
  open-addressing table when the saved indices are sparse; skipped when no loaded type holds an `Entity` field, since
  ids are then never looked up), which also rejects an id saved twice, and the local archetypes. Pass 2 adds the new
  blobs to the set, then per block creates the rows with the bulk `CreateEntities(clear: false)` at the archetype's tail
  (every chunk but the last is full, so the block's rows are the tail and are found by row arithmetic), copies each
  column chunk by chunk, writes the chunk values of chunks it opened (from the segment holding the chunk's first row),
  rebuilds buffer headers (inline when the length fits, else a heap block of exactly the length),
  copies the enabled bits with a shift-aware bit copy and adds the disabled rows to each chunk's count, and finally
  rewrites the `Entity` fields of all loaded rows (saved id with the same version -> the new entity; any other value
  with a positive version -> `Entity.Null`; null, deferred and non-positive versions untouched). Loaded chunks carry the
  world's current change version. `WorldReadOptions.AddToEachEntity` adds one type to every loaded archetype and fills
  its column (a shared type: its value replaces the stored one). Shared values: pass 1 creates each block's archetype at
  value 0 (validates the layout); pass 2 interns the stored values (blob ids patched) and picks the archetype of those
  values before creating rows; values interned by the load that end up unused are released at the end. A value with
  `Entity` fields is first interned as a placeholder (positive versions negated, so it cannot equal a value in use and
  the block cannot share chunks with other entities); after the remap the block's entities move, in order, to the
  remapped value (one move per entity, so chunk values follow the rows). Cleanup-pending blocks (`CleanupEntity`) build
  their archetype directly (`GetOrCreateArchetypeSorted`; the public path refuses `CleanupEntity`) after checking that
  every other type is a cleanup type, and take the extra type only when it is a cleanup type. A subset save walks the query's matching archetypes and, where the query filters on enabled state, the
  runs of passing rows (`EnableOps.NextRun`).

### Chunk components

* **Type and storage**: `ChunkComponentType<T>.Value` registers `T` as a chunk component under its own type index
  (`ComponentKind.Chunk`, flag `FlagChunk` in `Infos[col]`, `Size` 0, `ElementSize` = `sizeof(T)` in the high 24 bits of
  the info). It has no per-entity column, so row layout, row copies and archetype identity treat it like a tag. Its one
  value per chunk lives in a per-chunk region between the change-version slots and the entity column (`ChunkDataOffset`,
  `ChunkDataBytes`; each value aligned to 16 or the type's alignment). `Offsets[col]` is the value's offset in the chunk
  (`Layout` leaves it alone), so `GetComponentPtr` with the type lands on it too. Every chunk component has an ordinary
  change-version slot. Registration refuses a value larger than half a chunk; values that do not fit together throw at
  archetype creation, before anything is registered in the world.
* **Layout with the other features**: the value region sits before the entity column, while data columns (dynamic buffer
  headers with their inline elements included) and the enable counts and bitsets are placed by `Layout` after the entity
  column, so the region only lowers the capacity. Same-layout edges (`BuildEdge`, whole-chunk relabel) also require
  identical chunk-component sets and offsets (`SameChunkData`), next to the existing data-column and enable-bitset checks.
* **Values belong to chunks**: no row move (swap-back on destroy, edge moves, bulk runs, partial-chunk merges in a
  relabel) copies a value; a moved row sees the value of the chunk it lands in. A chunk starts at default (`NewChunk`
  clears the region, pooled chunks included), with one exception: a chunk opened in a destination archetype to receive
  rows moved out of another archetype (`MoveEntity` with destination row 0, or a run of the bulk different-layout move
  `CopyAll` that starts at row 0) copies the source chunk's values of the chunk components both archetypes have
  (`ChunkComponentOps.Inherit`). So a lone entity that gains or loses a component keeps its chunk values when it gets a
  chunk of its own, and a whole archetype moved into an empty destination keeps them chunk by chunk when capacities
  match. A bulk tag change relabels chunks and keeps the values with them. Enabled bits and buffers move with their rows
  as before; the chunk value does not.
* **Add semantics**: a value given on add (`AddChunkComponent(e, value)`, `AddComponent(e, chunkType, value)`) is written to
  the chunk the entity ends up in (every entity there sees it); no value keeps that chunk's value. Present type + value =
  set. Bulk add with a value writes every chunk that holds a matched entity afterwards: all chunks of matched archetypes
  that had the type, and every destination chunk that received rows, which includes the destination's previously partial
  last chunk, so entities already there (possibly unmatched) see it too. When the query's enabled-state filter passes only
  some rows of an archetype, `ForEachPassing` adds per entity and the value goes to each entity's final chunk. Bulk set
  (`SetChunkComponent(query, value)`) writes every chunk of a matching archetype that has the type and holds at least one
  row passing the enabled-state filter; a chunk with no passing row is not written and its version is not bumped.
* **Change versions** (chosen behaviour): the chunk column's version is set to the global version in exactly the chunks a
  write goes to (world, `ChunkView` and job-callable set, add with a value, bulk add with a value, bulk set, command buffer
  add/set). Like every column, it is also set whenever rows arrive in the chunk (creation, a move in, a swap-back filling
  a hole, a relabel), because the set of entities that share the value changed. A write through `ref GetChunkComponent`
  does not bump it; call `MarkChanged`. Removing the archetype's last row bumps nothing.
* **Command buffer**: `AddComponent(e, chunkType, value)` / `AddChunkComponent<T>(e, value)` move the entity (with the rest
  of its group, in one move) and then write the value to its final chunk; `AddComponent(e, chunkType)` keeps the final
  chunk's value; `SetComponent(e, chunkType, value)` / `SetChunkComponent<T>` write the entity's final chunk (last write in
  playback order wins); remove is structural. The pending-value loop of `PlayGroup` writes a chunk value with
  `ChunkComponentOps.WriteColumn` (the pending size is 0, like a tag). Typed commands carry `SpecialKindFlag` in the op
  byte and `SpecialKindBit` in the slot mask, so the set-only fast path is skipped, and `TypeOf` takes the registry's
  type (with its kind) at playback.
* **API**: `NativeWorld`: `AddChunkComponent<T>(e[, value])`, `RemoveChunkComponent<T>(e)`, `HasChunkComponent<T>(e)`,
  `ref T GetChunkComponent<T>(e)`, `TryGetChunkComponent`, `SetChunkComponent<T>(e, value)`; explicit-type
  `AddChunkComponent(e, type[, void*])`, `RemoveChunkComponent(e, type)` (exact two-argument non-generic overloads, so
  `AddChunkComponent(e, type)` never binds to the generic add of a `ComponentType` value); job-callable
  `HasChunkComponent(e, type)`, `GetChunkComponentPtr(e, type)`, `ref T GetChunkComponent<T>(e, type)`,
  `SetChunkComponent<T>(e, type, value)` (checks behind `FRENT_NATIVE_CHECKS`; a job may only write chunks no other thread
  touches). Bulk: `AddChunkComponent<T>(query[, value])`, `RemoveChunkComponent<T>(query)`, `SetChunkComponent<T>(query,
  value)` and untyped versions. `ChunkView`: `HasChunkComponent`, `GetChunkComponentPtr<T>`, `ref T GetChunkComponent<T>`,
  `SetChunkComponent<T>`. `QueryBuilder.WithChunkComponent<T>()`, `WithoutChunkComponent<T>()`,
  `WithAnyChunkComponent<T>()`. Command buffer and parallel writer: `AddChunkComponent<T>`, `SetChunkComponent<T>`,
  `RemoveChunkComponent<T>` next to the explicit-type `AddComponent`/`SetComponent`/`RemoveComponent`. `ForEach` passes
  per-entity columns only (`ComponentType<T>` of the struct is a different type; zero-size types throw).
* **Hooks** (`Internal/ChunkComponentOps.cs`): `WorldOps.AddComponent` dispatches chunk types; `MoveEntity` and `CopyAll`
  call `Inherit` for a newly opened destination chunk when both archetypes have chunk components; `FillColumn` (bulk add of
  a present type) and `ChangeComponentForQuery` (bulk add of an absent type, `AddToArchetype`) write values;
  `EcbOps.PlayGroup` writes pending chunk values. One line each; everything else is in the new partial files
  (`NativeWorld.ChunkComponents.cs`, `ChunkView.ChunkComponents.cs`, `EntityCommandBuffer.ChunkComponents.cs`).

### Shared components

* **Type**: a struct implementing `ISharedComponentData` registers as shared under `ComponentType<T>`; any other struct
  gets a separate shared type index through `SharedComponentType<T>.Value` (registry key `SharedComponentKey<T>`).
  `ComponentKind.Shared`, flag `FlagShared` in `Infos[col]`, `Size` 0, `ElementSize` = `sizeof(T)`. No per-entity column:
  row layout, row copies and `Offsets[col]` (the entity column) treat it like a tag.
* **Archetype identity**: `ArchetypeData.SharedValues[col]` is the value index of each shared column (-1 elsewhere). Hash
  and equality of `GetOrCreateArchetypeSorted` include it, so the same types with different values are different
  archetypes. Entities with equal values share chunks and different values never share one; everything that works per
  archetype (full chunks with swap-back, add/remove edges, bulk relabel, command buffer grouping, query matching, chunk
  caches, parallel scheduling) works unchanged. Add and remove edges keep the other shared columns' values; an add edge of
  a shared type lands on value 0 (`LinkEdges` stores small's add edge only when big's value is 0).
* **Value store** (`Internal/SharedOps.cs`, `SharedTypeStore`): one per world and type, created on first intern and kept
  in `WorldData.SharedStores` (type index -> store). Values live in one array (`Stride` = size rounded up to 8,
  16-byte aligned) with a per-value hash and a hash chain (`IntMap` hash -> first index, `NextSameHash`); interning is a
  hash (FNV-style over 8-byte words), an `IntMap` probe and a bytewise compare, O(1) amortized. Index 0 is the all-zero
  value, inserted when the store is created; a null value or an all-zero one interns to 0 without growing anything.
  **Reference counts**: `RefCounts[idx]` counts the archetypes with at least one chunk that hold `idx` (taken when an
  archetype's chunk count goes 0 -> 1 in `NewChunk` or a `RelabelAll` destination, dropped when it goes 1 -> 0 in
  `ReleaseLastChunk`, a `RelabelAll` source or a `CopyAll` source); `Pins[idx]` counts `InternSharedValue` pins. A value
  with neither is released: unlinked from its hash chain (`IntMap.Remove`, backward-shift deletion), `RefCounts = -1`,
  `Gens[idx]++`, pushed on a free list (chained through `NextSameHash`, head `FreeHead`) that the next intern pops. The
  hot paths pay one predictable branch (`ChunkCount == 0 && SharedCount != 0`) in `NewChunk`/`ReleaseLastChunk`. A
  freshly interned value holds nothing: single-entity calls always use it at once, `ChangeForQuery` releases its value if
  it moved nothing, and command buffer playback records values it interned (`WorldData.SharedFresh`) and releases the
  unused ones at the end of `Playback`. An empty archetype of a released index stays in the graph (its edges are keyed by
  the index); `AddArchetypeRefs` refuses to reopen one whose value is no longer live (only a stale `Archetype` handle can
  ask), and a reused slot makes it valid again for the new value. Up to 2^30 values per type. The store grows only in main-thread
  structural calls (adds, sets, playback, filter changes; playback and structural APIs are main thread only, as before),
  so jobs read `Values` without locks (`ChunkView.GetSharedComponent` reads `chunk->Archetype->SharedValues` and the
  store through `ArchetypeData.World`).
* **Variant edges**: `ArchetypeData.SharedEdges` maps a type index to an `IntMap*` of value index -> `ArchetypeEdge*`. When
  the archetype has the type, the edge goes to the variant with that value: identical types and sizes, so `BuildEdge`
  marks it `SameLayout` (the bulk path relabels whole chunks, single moves copy rows like any edge). When it lacks the
  type, the same key caches the direct "add with value" edge, so `AddSharedComponent(e, value)` and the command buffer
  move once instead of via the value-0 archetype. Edges and maps are built on first use and freed by `DestroyWorld`
  (`SharedOps.DestroyWorld`, called first).
* **Single entity**: `WorldOps.AddComponent` dispatches shared types to `SharedOps.AddComponent` (absent: one move to the
  value's archetype; present: a value sets it, null keeps it). `SetSharedComponent` interns and moves along the variant
  edge, nothing when the index is unchanged. `MoveEntity` keeps enabled bits, buffers and the chunk-component `Inherit`
  rule, so a lone entity changing value takes its chunk values into a newly opened chunk. `CreateEntity<T1..T4>` with a
  shared value creates at value 0 and then sets (one extra move). `GetComponent`, `TryGetComponent` and `SetComponent` of a
  shared `T` throw.
* **Bulk** (`SharedOps.ChangeForQuery`): interns once, snapshots the matches, and moves each archetype whole with
  `MoveAllInArchetype` along the variant or add edge (relabel for a value change; the two partial tail chunks may merge,
  as for tags). Archetypes already at the value are skipped; set skips archetypes without the type; add without a value
  skips archetypes that have it. An enabled-state filter that passes only some rows falls back to `ForEachPassing` per
  entity, as for other components. Remove uses the normal remove edges. `ChangeComponentForQuery` dispatches shared adds.
* **Command buffer**: a shared Add/AddZero/Set command (op byte marked `SpecialKindFlag`) is a `SharedOps.PlayStep` in
  `PlayGroup`: intern, then walk the add or variant edge from the group's current archetype, counting steps, so all
  commands of one entity still end in one physical move (or none when the value comes back to where it started). Set on a
  missing type throws at playback. Remove takes the normal path. `SpecialKindBit` keeps such buffers off the set-only
  in-place path.
* **Query filters**: `QueryDesc` holds up to eight (`MaxSharedFilters`) `(type index, value index)` filters, sorted by
  type and compared in `EqualsNormalized`, so equal descriptions dedupe. `WorldOps.Matches` checks them per archetype (a column with exactly
  that value), so filtering costs nothing per chunk and new archetypes are matched incrementally like any other. A filtered
  query is a *variant* of its unfiltered base query: `GetOrCreateQuery` with filters gets the base, then
  `SharedOps.GetVariant` looks up `base->FilterVariants` (filter hash -> chain of variants); a new variant is a normal
  `QueryData` (`WorldOps.NewQuery`) with its own matches and chunk cache, owned and freed by the base (`FreeQuery` ->
  `FreeVariants`), not listed in `WorldData.Queries`. `NativeQuery.SetSharedComponentFilter` re-points the handle to the
  variant (first use O(archetypes), then a hash lookup; no managed allocation) and `ResetFilter` back to the base, so
  handles never see each other's filters and no chunk cache goes stale. Variants are identified by value *bytes*
  (`SharedFilterBinding`: a copy of each filtered value, kept per variant), not by index, so filtering does not intern
  (and so does not keep alive) a value. Each store has a watch map (value hash -> bindings); when a watched value is
  interned (`OnValueCreated`) the variant's desc gets the index and rematches from scratch, when it is released
  (`OnValueFreed`) the desc gets -1 and the variant matches nothing. Variants accumulate per distinct filtered value
  until the world is disposed. `QueryBuilder.WithSharedComponentFilter` interns while building and checks at `Build` that
  the value is still live (slot generation).
* **Change-filtered bulk**: `ChangeForQuery` and `ChunkComponentOps.SetForQuery` take the query's change version. An
  archetype whose chunks all pass the change and enabled filters moves (or is written) whole; otherwise the passing rows
  are collected first and moved one entity at a time (moving rows reorders chunks), and chunk sets write only passing
  chunks.
* **Systems**: the scheduler's pre-run refresh also updates the chunk caches of every existing variant
  (`SharedOps.UpdateVariantCaches`). Switching a handle to a value that was already filtered before is read-only (intern
  lookup and variant lookup), so concurrently running systems may do it; the first use of a new value interns it and
  creates a variant, which, like any structural change, belongs on the main thread or in an exclusive system.
* **Hooks** in shared files: `WorldOps` (`DestroyWorld`, `AddComponent`, `ChangeComponentForQuery`, `GetOrCreateQuery`
  split into `NewQuery`, `FreeQuery`, `Matches`; `BuildEdge` and `FreeQuery` made public), `EcbOps.PlayGroup`,
  `NativeWorld` (`GetComponent`/`TryGetComponent`/`SetComponent` guards, `CreateEntity<T1..T4>`), `SystemScheduler.RefreshQueries`, `QueryDesc` (`partial`,
  filter fields, `Normalize`/`EqualsNormalized`/`MaxTypeIndex`), `Data.cs` (`QueryData` variant fields, store hashes).
  The rest is in `Internal/SharedOps.cs`, `NativeWorld.SharedComponents.cs`, `Query.SharedComponents.cs`,
  `ChunkView.SharedComponents.cs` and `EntityCommandBuffer.SharedComponents.cs`.
