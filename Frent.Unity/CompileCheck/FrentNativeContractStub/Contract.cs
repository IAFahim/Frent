using System;

// Signatures only, no behaviour. Follows the public API listed in Frent.Native/DESIGN.md (section "Public API") as of
// branch unmanaged-core on 2026-12-14. AlreadyInCore.cs holds the public core members the glue uses that DESIGN.md does
// not list. `build.sh real` compiles the same glue against the real core, so a drift between this file and the core
// shows up there.
namespace Frent.Native
{
    public readonly struct Entity : IEquatable<Entity>
    {
        public readonly int Index;
        public readonly int Version;
        public Entity(int index, int version) => throw new NotImplementedException();
        public static Entity Null => throw new NotImplementedException();
        public bool IsNull => throw new NotImplementedException();
        public bool IsDeferred => throw new NotImplementedException();
        public bool Equals(Entity other) => throw new NotImplementedException();
        public override bool Equals(object obj) => throw new NotImplementedException();
        public override int GetHashCode() => throw new NotImplementedException();
        public static bool operator ==(Entity a, Entity b) => throw new NotImplementedException();
        public static bool operator !=(Entity a, Entity b) => throw new NotImplementedException();
    }

    public readonly struct ComponentType : IEquatable<ComponentType>
    {
        public readonly int TypeIndex;
        public readonly int Size;
        public readonly int Alignment;
        public bool IsTag => throw new NotImplementedException();
        public bool IsValid => throw new NotImplementedException();
        public static ComponentType Invalid => throw new NotImplementedException();
        public static ComponentType FromType(Type type) => throw new NotImplementedException();
        public static Type GetManagedType(int typeIndex) => throw new NotImplementedException();
        public static int RegisteredCount => throw new NotImplementedException();
        public bool Equals(ComponentType other) => throw new NotImplementedException();
        public override bool Equals(object obj) => throw new NotImplementedException();
        public override int GetHashCode() => throw new NotImplementedException();
        public static bool operator ==(ComponentType a, ComponentType b) => throw new NotImplementedException();
        public static bool operator !=(ComponentType a, ComponentType b) => throw new NotImplementedException();
    }

    public static class ComponentType<T> where T : unmanaged
    {
        public static ComponentType Value => throw new NotImplementedException();
    }

    public unsafe partial struct NativeWorld : IDisposable
    {
        private void* _data;

        public static NativeWorld Create(int initialEntityCapacity = 1024) => throw new NotImplementedException();
        public readonly bool IsCreated => throw new NotImplementedException();
        public readonly int EntityCount => throw new NotImplementedException();
        public void Dispose() => throw new NotImplementedException();

        public readonly Archetype GetOrCreateArchetype(params ComponentType[] types) => throw new NotImplementedException();
        public readonly Archetype GetOrCreateArchetype(ComponentType* types, int count) => throw new NotImplementedException();

        public readonly Entity CreateEntity(Archetype archetype) => throw new NotImplementedException();
        public readonly void CreateEntities(Archetype archetype, Entity* output, int count) => throw new NotImplementedException();
        public readonly void CreateEntities(Archetype archetype, int count) => throw new NotImplementedException();
        public readonly Entity CreateEntity<T1>(in T1 c1) where T1 : unmanaged => throw new NotImplementedException();
        public readonly Entity CreateEntity<T1, T2>(in T1 c1, in T2 c2) where T1 : unmanaged where T2 : unmanaged => throw new NotImplementedException();
        public readonly Entity CreateEntity<T1, T2, T3>(in T1 c1, in T2 c2, in T3 c3) where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged => throw new NotImplementedException();
        public readonly Entity CreateEntity<T1, T2, T3, T4>(in T1 c1, in T2 c2, in T3 c3, in T4 c4) where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged => throw new NotImplementedException();
        public readonly void DestroyEntity(Entity entity) => throw new NotImplementedException();
        public readonly void DestroyEntities(NativeQuery query) => throw new NotImplementedException();
        public readonly void AddComponent<T>(NativeQuery query, in T value) where T : unmanaged => throw new NotImplementedException();
        public readonly void RemoveComponent<T>(NativeQuery query) where T : unmanaged => throw new NotImplementedException();
        public readonly bool Exists(Entity entity) => throw new NotImplementedException();

        public readonly void AddComponent<T>(Entity entity, in T value) where T : unmanaged => throw new NotImplementedException();
        public readonly void RemoveComponent<T>(Entity entity) where T : unmanaged => throw new NotImplementedException();
        public readonly bool HasComponent<T>(Entity entity) where T : unmanaged => throw new NotImplementedException();
        public readonly ref T GetComponent<T>(Entity entity) where T : unmanaged => throw new NotImplementedException();
        public readonly void SetComponent<T>(Entity entity, in T value) where T : unmanaged => throw new NotImplementedException();

        public readonly NativeQuery CreateQuery(QueryDesc desc) => throw new NotImplementedException();
        public readonly QueryBuilder Query() => throw new NotImplementedException();

        public readonly ComponentLookup<T> GetComponentLookup<T>(bool readOnly = false) where T : unmanaged => throw new NotImplementedException();
        public readonly EntityCommandBuffer CreateCommandBuffer() => throw new NotImplementedException();
        public readonly uint GlobalVersion => throw new NotImplementedException();
        public readonly void IncrementVersion() => throw new NotImplementedException();
    }

    public readonly unsafe struct Archetype : IEquatable<Archetype>
    {
        private readonly void* _data;
        public bool IsValid => throw new NotImplementedException();
        public int Index => throw new NotImplementedException();
        public int ComponentCount => throw new NotImplementedException();
        public int ChunkCount => throw new NotImplementedException();
        public int EntityCount => throw new NotImplementedException();
        public int ChunkCapacity => throw new NotImplementedException();
        public ComponentType GetComponentType(int i) => throw new NotImplementedException();
        public bool Has(ComponentType type) => throw new NotImplementedException();
        public ChunkView GetChunk(int i) => throw new NotImplementedException();
        public bool Equals(Archetype other) => throw new NotImplementedException();
        public override bool Equals(object obj) => throw new NotImplementedException();
        public override int GetHashCode() => throw new NotImplementedException();
        public static bool operator ==(Archetype a, Archetype b) => throw new NotImplementedException();
        public static bool operator !=(Archetype a, Archetype b) => throw new NotImplementedException();
    }

    public unsafe struct QueryDesc
    {
        public const int MaxTypes = 16;
        private fixed int _all[MaxTypes];
        private fixed int _none[MaxTypes];
        private fixed int _any[MaxTypes];
        private int _allCount;
        private int _noneCount;
        private int _anyCount;

        public readonly int AllCount => throw new NotImplementedException();
        public readonly int NoneCount => throw new NotImplementedException();
        public readonly int AnyCount => throw new NotImplementedException();
        public readonly int GetAll(int i) => throw new NotImplementedException();
        public readonly int GetNone(int i) => throw new NotImplementedException();
        public readonly int GetAny(int i) => throw new NotImplementedException();
        public void AddAll(ComponentType type) => throw new NotImplementedException();
        public void AddNone(ComponentType type) => throw new NotImplementedException();
        public void AddAny(ComponentType type) => throw new NotImplementedException();
        public readonly QueryDesc WithAll(ComponentType type) => throw new NotImplementedException();
        public readonly QueryDesc WithNone(ComponentType type) => throw new NotImplementedException();
        public readonly QueryDesc WithAny(ComponentType type) => throw new NotImplementedException();
    }

    public struct QueryBuilder
    {
        private NativeWorld _world;
        private QueryDesc _desc;
        public QueryBuilder With<T>() where T : unmanaged => throw new NotImplementedException();
        public QueryBuilder Without<T>() where T : unmanaged => throw new NotImplementedException();
        public QueryBuilder WithAny<T>() where T : unmanaged => throw new NotImplementedException();
        public QueryBuilder With(ComponentType type) => throw new NotImplementedException();
        public QueryBuilder Without(ComponentType type) => throw new NotImplementedException();
        public QueryBuilder WithAny(ComponentType type) => throw new NotImplementedException();
        public readonly QueryDesc Desc => throw new NotImplementedException();
        public readonly NativeQuery Build() => throw new NotImplementedException();
    }

    public unsafe struct ChunkIterator
    {
        private void* _query;
        private int _archetype;
        private int _chunk;
        private int _index;
        private ChunkView _current;
        public readonly ChunkView Current => throw new NotImplementedException();
        public readonly int ChunkIndexInQuery => throw new NotImplementedException();
        public bool MoveNext() => throw new NotImplementedException();
        public readonly ChunkIterator GetEnumerator() => throw new NotImplementedException();
    }

    public unsafe partial struct NativeQuery
    {
        private void* _world;
        private void* _query;
        private uint _changeVersion;

        public readonly bool IsCreated => throw new NotImplementedException();
        public readonly QueryDesc Desc => throw new NotImplementedException();
        public readonly int CalculateEntityCount() => throw new NotImplementedException();
        public readonly int CalculateChunkCount() => throw new NotImplementedException();
        public readonly ChunkIterator GetChunkIterator() => throw new NotImplementedException();
        public readonly int UpdateChunkCache() => throw new NotImplementedException();
        public readonly int CachedChunkCount => throw new NotImplementedException();
        public readonly ChunkView GetChunk(int chunkIndexInQuery) => throw new NotImplementedException();

        public readonly void ForEach<TJob, T1>(ref TJob job) where TJob : struct, IForEach<T1> where T1 : unmanaged => throw new NotImplementedException();
        public readonly void ForEach<TJob, T1, T2>(ref TJob job) where TJob : struct, IForEach<T1, T2> where T1 : unmanaged where T2 : unmanaged => throw new NotImplementedException();
        public readonly void ForEach<TJob, T1, T2, T3>(ref TJob job) where TJob : struct, IForEach<T1, T2, T3> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged => throw new NotImplementedException();
        public readonly void ForEach<TJob, T1, T2, T3, T4>(ref TJob job) where TJob : struct, IForEach<T1, T2, T3, T4> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged => throw new NotImplementedException();
        public readonly void ForEachWithEntity<TJob, T1>(ref TJob job) where TJob : struct, IForEachWithEntity<T1> where T1 : unmanaged => throw new NotImplementedException();
        public readonly void ForEachWithEntity<TJob, T1, T2>(ref TJob job) where TJob : struct, IForEachWithEntity<T1, T2> where T1 : unmanaged where T2 : unmanaged => throw new NotImplementedException();
        public readonly void ForEachWithEntity<TJob, T1, T2, T3>(ref TJob job) where TJob : struct, IForEachWithEntity<T1, T2, T3> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged => throw new NotImplementedException();
        public readonly void ForEachWithEntity<TJob, T1, T2, T3, T4>(ref TJob job) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged => throw new NotImplementedException();

        public readonly void RunChunks<TJob>(ref TJob job) where TJob : struct, IChunkJob => throw new NotImplementedException();
        public readonly void ScheduleParallel<TJob>(TJob job) where TJob : struct, IChunkJob => throw new NotImplementedException();
        public readonly void ScheduleParallel<TJob>(TJob job, in ScheduleOptions options) where TJob : struct, IChunkJob => throw new NotImplementedException();

        public readonly void ScheduleParallelForEach<TJob, T1>(TJob job) where TJob : struct, IForEach<T1> where T1 : unmanaged => throw new NotImplementedException();
        public readonly void ScheduleParallelForEach<TJob, T1>(TJob job, in ScheduleOptions options) where TJob : struct, IForEach<T1> where T1 : unmanaged => throw new NotImplementedException();
        public readonly void ScheduleParallelForEach<TJob, T1, T2>(TJob job) where TJob : struct, IForEach<T1, T2> where T1 : unmanaged where T2 : unmanaged => throw new NotImplementedException();
        public readonly void ScheduleParallelForEach<TJob, T1, T2>(TJob job, in ScheduleOptions options) where TJob : struct, IForEach<T1, T2> where T1 : unmanaged where T2 : unmanaged => throw new NotImplementedException();
        public readonly void ScheduleParallelForEach<TJob, T1, T2, T3>(TJob job) where TJob : struct, IForEach<T1, T2, T3> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged => throw new NotImplementedException();
        public readonly void ScheduleParallelForEach<TJob, T1, T2, T3>(TJob job, in ScheduleOptions options) where TJob : struct, IForEach<T1, T2, T3> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged => throw new NotImplementedException();
        public readonly void ScheduleParallelForEach<TJob, T1, T2, T3, T4>(TJob job) where TJob : struct, IForEach<T1, T2, T3, T4> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged => throw new NotImplementedException();
        public readonly void ScheduleParallelForEach<TJob, T1, T2, T3, T4>(TJob job, in ScheduleOptions options) where TJob : struct, IForEach<T1, T2, T3, T4> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged => throw new NotImplementedException();
        public readonly void ScheduleParallelForEachWithEntity<TJob, T1>(TJob job) where TJob : struct, IForEachWithEntity<T1> where T1 : unmanaged => throw new NotImplementedException();
        public readonly void ScheduleParallelForEachWithEntity<TJob, T1>(TJob job, in ScheduleOptions options) where TJob : struct, IForEachWithEntity<T1> where T1 : unmanaged => throw new NotImplementedException();
        public readonly void ScheduleParallelForEachWithEntity<TJob, T1, T2>(TJob job) where TJob : struct, IForEachWithEntity<T1, T2> where T1 : unmanaged where T2 : unmanaged => throw new NotImplementedException();
        public readonly void ScheduleParallelForEachWithEntity<TJob, T1, T2>(TJob job, in ScheduleOptions options) where TJob : struct, IForEachWithEntity<T1, T2> where T1 : unmanaged where T2 : unmanaged => throw new NotImplementedException();
        public readonly void ScheduleParallelForEachWithEntity<TJob, T1, T2, T3>(TJob job) where TJob : struct, IForEachWithEntity<T1, T2, T3> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged => throw new NotImplementedException();
        public readonly void ScheduleParallelForEachWithEntity<TJob, T1, T2, T3>(TJob job, in ScheduleOptions options) where TJob : struct, IForEachWithEntity<T1, T2, T3> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged => throw new NotImplementedException();
        public readonly void ScheduleParallelForEachWithEntity<TJob, T1, T2, T3, T4>(TJob job) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged => throw new NotImplementedException();
        public readonly void ScheduleParallelForEachWithEntity<TJob, T1, T2, T3, T4>(TJob job, in ScheduleOptions options) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged => throw new NotImplementedException();
    }

    public struct ScheduleOptions
    {
        public const int DefaultMinItemsPerThread = 16 * 1024;
        public const int DefaultBatchesPerThread = 8;
        public int MaxThreads;
        public int MinItemsPerThread;
        public int BatchesPerThread;
        public static ScheduleOptions Threads(int maxThreads) => throw new NotImplementedException();
        public static ScheduleOptions Threads(int maxThreads, int minItemsPerThread) => throw new NotImplementedException();
    }

    public interface IParallelForJob { void Execute(int start, int end, int threadIndex); }

    public static class NativeJobs
    {
        public static void ParallelFor<TJob>(ref TJob job, int count, in ScheduleOptions options) where TJob : struct, IParallelForJob => throw new NotImplementedException();
        public static void ParallelFor<TJob>(ref TJob job, int count) where TJob : struct, IParallelForJob => throw new NotImplementedException();
        public static int CurrentThreadIndex => throw new NotImplementedException();
    }

    /// <summary>ChunkView.Entities: an index column plus the entity table; the indexer builds the Entity.</summary>
    public readonly unsafe struct ChunkEntities
    {
        private readonly int* _indices;
        private readonly void* _table;
        public Entity this[int row] => throw new NotImplementedException();
        public int* Indices => throw new NotImplementedException();
    }

    public unsafe struct ChunkView
    {
        public int Count;
        public ChunkEntities Entities;
        public int ThreadIndex;
        private void* _chunk;
        private void* _archetype;

        public readonly int Capacity => throw new NotImplementedException();
        public readonly Archetype Archetype => throw new NotImplementedException();
        public readonly T* GetComponents<T>(ComponentType type) where T : unmanaged => throw new NotImplementedException();
        public readonly void* GetComponentsRaw(ComponentType type) => throw new NotImplementedException();
        public readonly bool Has(ComponentType type) => throw new NotImplementedException();
        public readonly uint GetChangeVersion(ComponentType type) => throw new NotImplementedException();
        public readonly bool DidChange(ComponentType type, uint sinceVersion) => throw new NotImplementedException();
        public readonly void MarkChanged(ComponentType type, uint version) => throw new NotImplementedException();
    }

    public interface IChunkJob { void Execute(in ChunkView chunk, int chunkIndexInQuery); }

    public interface IForEach<T1> where T1 : unmanaged { void Execute(ref T1 c1); }
    public interface IForEach<T1, T2> where T1 : unmanaged where T2 : unmanaged { void Execute(ref T1 c1, ref T2 c2); }
    public interface IForEach<T1, T2, T3> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged { void Execute(ref T1 c1, ref T2 c2, ref T3 c3); }
    public interface IForEach<T1, T2, T3, T4> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged { void Execute(ref T1 c1, ref T2 c2, ref T3 c3, ref T4 c4); }

    public interface IForEachWithEntity<T1> where T1 : unmanaged { void Execute(Entity e, ref T1 c1); }
    public interface IForEachWithEntity<T1, T2> where T1 : unmanaged where T2 : unmanaged { void Execute(Entity e, ref T1 c1, ref T2 c2); }
    public interface IForEachWithEntity<T1, T2, T3> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged { void Execute(Entity e, ref T1 c1, ref T2 c2, ref T3 c3); }
    public interface IForEachWithEntity<T1, T2, T3, T4> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged { void Execute(Entity e, ref T1 c1, ref T2 c2, ref T3 c3, ref T4 c4); }

    public unsafe struct ComponentLookup<T> where T : unmanaged
    {
        private readonly void* _world;
        private readonly int _typeIndex;
        private readonly int _readOnly;
        public readonly int TypeIndex => throw new NotImplementedException();
        public readonly bool IsReadOnly => throw new NotImplementedException();
        public readonly bool Exists(Entity e) => throw new NotImplementedException();
        public readonly bool HasComponent(Entity e) => throw new NotImplementedException();
        public readonly bool TryGetComponent(Entity e, out T value) => throw new NotImplementedException();
        public readonly ref T this[Entity e] => throw new NotImplementedException();
        public readonly void SetComponent(Entity e, in T value) => throw new NotImplementedException();
    }

    public unsafe struct EntityCommandBuffer : IDisposable
    {
        public const int ThreadSlotCount = 128;
        private void* _data;

        public static EntityCommandBuffer Create(NativeAllocator allocator) => throw new NotImplementedException();
        public readonly bool IsCreated => throw new NotImplementedException();
        public readonly int DeferredEntityCount => throw new NotImplementedException();
        public readonly int CountCommands() => throw new NotImplementedException();
        public readonly long RecordedBytes => throw new NotImplementedException();
        public readonly Entity CreateEntity(Archetype archetype) => throw new NotImplementedException();
        public readonly void DestroyEntity(Entity e) => throw new NotImplementedException();
        public readonly void AddComponent<T>(Entity e, in T value) where T : unmanaged => throw new NotImplementedException();
        public readonly void AddComponent<T>(Entity e, ComponentType type, in T value) where T : unmanaged => throw new NotImplementedException();
        public readonly void AddComponent(Entity e, ComponentType type) => throw new NotImplementedException();
        public readonly void RemoveComponent<T>(Entity e) where T : unmanaged => throw new NotImplementedException();
        public readonly void RemoveComponent(Entity e, ComponentType type) => throw new NotImplementedException();
        public readonly void SetComponent<T>(Entity e, in T value) where T : unmanaged => throw new NotImplementedException();
        public readonly void SetComponent<T>(Entity e, ComponentType type, in T value) where T : unmanaged => throw new NotImplementedException();
        public readonly ParallelWriter AsParallelWriter() => throw new NotImplementedException();
        public readonly void Playback(ref NativeWorld world) => throw new NotImplementedException();
        public readonly void Clear() => throw new NotImplementedException();
        public readonly void ClearAndRelease() => throw new NotImplementedException();
        public void Dispose() => throw new NotImplementedException();

        /// <summary>Unbound (64 lanes picked by sort key) or bound to a per-thread buffer by ForThread.</summary>
        public readonly struct ParallelWriter
        {
            private readonly void* _data;
            private readonly int _slot;

            public bool IsThreadBound => throw new NotImplementedException();
            public ParallelWriter ForThread(int threadIndex) => throw new NotImplementedException();
            public Entity CreateEntity(int sortKey, Archetype archetype) => throw new NotImplementedException();
            public void DestroyEntity(int sortKey, Entity e) => throw new NotImplementedException();
            public void AddComponent<T>(int sortKey, Entity e, ComponentType type, in T value) where T : unmanaged => throw new NotImplementedException();
            public void AddComponent<T>(int sortKey, Entity e, in T value) where T : unmanaged => throw new NotImplementedException();
            public void AddComponent(int sortKey, Entity e, ComponentType type) => throw new NotImplementedException();
            public void RemoveComponent(int sortKey, Entity e, ComponentType type) => throw new NotImplementedException();
            public void RemoveComponent<T>(int sortKey, Entity e) where T : unmanaged => throw new NotImplementedException();
            public void SetComponent<T>(int sortKey, Entity e, ComponentType type, in T value) where T : unmanaged => throw new NotImplementedException();
            public void SetComponent<T>(int sortKey, Entity e, in T value) where T : unmanaged => throw new NotImplementedException();
        }
    }

    // ---- systems (Systems.cs, SystemScheduler.cs) ----

    public readonly struct SystemId : IEquatable<SystemId>
    {
        public readonly int Index;
        public bool Equals(SystemId other) => throw new NotImplementedException();
        public override bool Equals(object obj) => throw new NotImplementedException();
        public override int GetHashCode() => throw new NotImplementedException();
    }

    public unsafe struct SystemDesc
    {
        public const int MaxTypes = 32;
        public const int MaxAfter = 8;
        private fixed int _reads[MaxTypes];
        private fixed int _writes[MaxTypes];
        private fixed int _after[MaxAfter];
        private int _readCount;
        private int _writeCount;
        private int _afterCount;
        private int _exclusive;

        public readonly int ReadCount => throw new NotImplementedException();
        public readonly int WriteCount => throw new NotImplementedException();
        public readonly int AfterCount => throw new NotImplementedException();
        public readonly bool IsExclusive => throw new NotImplementedException();
        public readonly int GetRead(int i) => throw new NotImplementedException();
        public readonly int GetWrite(int i) => throw new NotImplementedException();
        public readonly SystemId GetAfter(int i) => throw new NotImplementedException();
        public static SystemDesc FromQuery(in QueryDesc query) => throw new NotImplementedException();
        public SystemDesc ReadQuery(in QueryDesc query) => throw new NotImplementedException();
        public SystemDesc Read(ComponentType type) => throw new NotImplementedException();
        public SystemDesc Write(ComponentType type) => throw new NotImplementedException();
        public SystemDesc Read<T>() where T : unmanaged => throw new NotImplementedException();
        public SystemDesc Write<T>() where T : unmanaged => throw new NotImplementedException();
        public SystemDesc Exclusive() => throw new NotImplementedException();
        public SystemDesc After(SystemId system) => throw new NotImplementedException();
        public readonly bool ConflictsWith(in SystemDesc other) => throw new NotImplementedException();
    }

    public readonly unsafe struct DependencyHandle
    {
        private readonly int* _done;
        private readonly int* _systems;
        private readonly int _count;
        private readonly int _generation;
        public int Count => throw new NotImplementedException();
        public bool IsCompleted => throw new NotImplementedException();
        public void Complete() => throw new NotImplementedException();
    }

    public struct SystemContext
    {
        public NativeWorld World;
        public SystemId System;
        public DependencyHandle Dependency;
        public EntityCommandBuffer CommandBuffer;
        public ScheduleOptions Options;
        public uint LastSystemVersion;
    }

    public interface ISystem { void Update(ref SystemContext context); }

    public sealed class SystemScheduler : IDisposable
    {
        public SystemScheduler(NativeAllocator allocator) => throw new NotImplementedException();
        public SystemScheduler() => throw new NotImplementedException();
        public int Count => throw new NotImplementedException();
        public SystemId Add<T>(T system, in SystemDesc desc) where T : struct, ISystem => throw new NotImplementedException();
        public ref T Get<T>(SystemId id) where T : struct, ISystem => throw new NotImplementedException();
        public SystemDesc GetDesc(SystemId id) => throw new NotImplementedException();
        public void Build() => throw new NotImplementedException();
        public int LevelCount => throw new NotImplementedException();
        public int GetLevel(SystemId id) => throw new NotImplementedException();
        public SystemId[] GetSystemsOnLevel(int level) => throw new NotImplementedException();
        public SystemId[] GetDependencies(SystemId id) => throw new NotImplementedException();
        public DependencyHandle GetHandle(SystemId id) => throw new NotImplementedException();
        public DependencyHandle GetHandleForAll() => throw new NotImplementedException();
        public DependencyHandle Schedule(NativeWorld world, in ScheduleOptions options = default) => throw new NotImplementedException();
        public void Complete() => throw new NotImplementedException();
        public void Run(NativeWorld world, in ScheduleOptions options = default) => throw new NotImplementedException();
        public void Dispose() => throw new NotImplementedException();
    }
}
