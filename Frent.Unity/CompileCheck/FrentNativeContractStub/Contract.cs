using System;

namespace Frent.Native
{
    public readonly struct Entity : IEquatable<Entity>
    {
        public readonly int Index;
        public readonly int Version;
        public static Entity Null => throw new NotImplementedException();
        public bool Equals(Entity other) => throw new NotImplementedException();
        public override bool Equals(object obj) => throw new NotImplementedException();
        public override int GetHashCode() => throw new NotImplementedException();
    }

    public readonly struct ComponentType : IEquatable<ComponentType>
    {
        public readonly int TypeIndex;
        public readonly int Size;
        public readonly int Alignment;
        public bool Equals(ComponentType other) => throw new NotImplementedException();
        public override bool Equals(object obj) => throw new NotImplementedException();
        public override int GetHashCode() => throw new NotImplementedException();
    }

    public static class ComponentType<T> where T : unmanaged
    {
        public static ComponentType Value => throw new NotImplementedException();
    }

    public unsafe partial struct NativeWorld : IDisposable
    {
        private void* data;

        public static NativeWorld Create(int initialEntityCapacity = 1024) => throw new NotImplementedException();
        public bool IsCreated => throw new NotImplementedException();
        public int EntityCount => throw new NotImplementedException();
        public void Dispose() => throw new NotImplementedException();

        public Archetype GetOrCreateArchetype(params ComponentType[] types) => throw new NotImplementedException();
        public Archetype GetOrCreateArchetype(ComponentType* types, int count) => throw new NotImplementedException();

        public Entity CreateEntity(Archetype archetype) => throw new NotImplementedException();
        public void CreateEntities(Archetype archetype, Entity* output, int count) => throw new NotImplementedException();
        public void CreateEntities(Archetype archetype, int count) => throw new NotImplementedException();
        public Entity CreateEntity<T1>(in T1 c1) where T1 : unmanaged => throw new NotImplementedException();
        public Entity CreateEntity<T1, T2>(in T1 c1, in T2 c2) where T1 : unmanaged where T2 : unmanaged => throw new NotImplementedException();
        public Entity CreateEntity<T1, T2, T3>(in T1 c1, in T2 c2, in T3 c3) where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged => throw new NotImplementedException();
        public Entity CreateEntity<T1, T2, T3, T4>(in T1 c1, in T2 c2, in T3 c3, in T4 c4) where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged => throw new NotImplementedException();
        public void DestroyEntity(Entity entity) => throw new NotImplementedException();
        public void DestroyEntities(NativeQuery query) => throw new NotImplementedException();
        public bool Exists(Entity entity) => throw new NotImplementedException();

        public void AddComponent<T>(Entity entity, in T value) where T : unmanaged => throw new NotImplementedException();
        public void RemoveComponent<T>(Entity entity) where T : unmanaged => throw new NotImplementedException();
        public bool HasComponent<T>(Entity entity) where T : unmanaged => throw new NotImplementedException();
        public ref T GetComponent<T>(Entity entity) where T : unmanaged => throw new NotImplementedException();
        public void SetComponent<T>(Entity entity, in T value) where T : unmanaged => throw new NotImplementedException();

        public NativeQuery CreateQuery(QueryDesc desc) => throw new NotImplementedException();
        public QueryBuilder Query() => throw new NotImplementedException();

        public ComponentLookup<T> GetComponentLookup<T>(bool readOnly = false) where T : unmanaged => throw new NotImplementedException();
        public EntityCommandBuffer CreateCommandBuffer() => throw new NotImplementedException();
        public uint GlobalVersion => throw new NotImplementedException();
        public void IncrementVersion() => throw new NotImplementedException();
    }

    public readonly unsafe struct Archetype
    {
        private readonly void* data;
        public int ComponentCount => throw new NotImplementedException();
        public int ChunkCount => throw new NotImplementedException();
        public int EntityCount => throw new NotImplementedException();
    }

    public unsafe struct QueryDesc
    {
        private fixed int all[16];
        private fixed int none[16];
        private fixed int any[16];
    }

    public unsafe struct QueryBuilder
    {
        private void* world;
        private QueryDesc desc;
        public QueryBuilder With<T>() where T : unmanaged => throw new NotImplementedException();
        public QueryBuilder Without<T>() where T : unmanaged => throw new NotImplementedException();
        public NativeQuery Build() => throw new NotImplementedException();
    }

    public unsafe struct ChunkIterator
    {
        private void* query;
        private int archetypeIndex;
        private int chunkIndex;
        public bool MoveNext() => throw new NotImplementedException();
        public ChunkView Current => throw new NotImplementedException();
    }

    public unsafe partial struct NativeQuery
    {
        private void* data;

        public int CalculateEntityCount() => throw new NotImplementedException();
        public int CalculateChunkCount() => throw new NotImplementedException();
        public ChunkIterator GetChunkIterator() => throw new NotImplementedException();
        public void ForEach<TJob, T1>(ref TJob job) where TJob : struct, IForEach<T1> where T1 : unmanaged => throw new NotImplementedException();
        public void ForEach<TJob, T1, T2>(ref TJob job) where TJob : struct, IForEach<T1, T2> where T1 : unmanaged where T2 : unmanaged => throw new NotImplementedException();
        public void RunChunks<TJob>(ref TJob job) where TJob : struct, IChunkJob => throw new NotImplementedException();
        public void ScheduleParallel<TJob>(TJob job) where TJob : struct, IChunkJob => throw new NotImplementedException();
    }

    public unsafe struct ChunkView
    {
        public int Count;
        public Entity* Entities;
        private void* chunk;

        public readonly T* GetComponents<T>(ComponentType type) where T : unmanaged => throw new NotImplementedException();
        public readonly bool Has(ComponentType type) => throw new NotImplementedException();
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
        private void* world;
        private ComponentType type;
        public bool HasComponent(Entity e) => throw new NotImplementedException();
        public bool TryGetComponent(Entity e, out T value) => throw new NotImplementedException();
        public ref T this[Entity e] => throw new NotImplementedException();
    }

    public unsafe partial struct EntityCommandBuffer : IDisposable
    {
        private void* data;

        public Entity CreateEntity(Archetype archetype) => throw new NotImplementedException();
        public void DestroyEntity(Entity e) => throw new NotImplementedException();
        public void AddComponent<T>(Entity e, in T value) where T : unmanaged => throw new NotImplementedException();
        public void RemoveComponent<T>(Entity e) where T : unmanaged => throw new NotImplementedException();
        public void SetComponent<T>(Entity e, in T value) where T : unmanaged => throw new NotImplementedException();
        public ParallelWriter AsParallelWriter() => throw new NotImplementedException();
        public void Playback(ref NativeWorld world) => throw new NotImplementedException();
        public void Dispose() => throw new NotImplementedException();
    }
}
