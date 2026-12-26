using System;
using System.Runtime.CompilerServices;
using Frent.Native;
using Unity.Collections;

namespace Unity.Entities
{
    public unsafe struct EntityManager
    {
        internal NativeWorld NativeWorld;
        internal WorldRuntime* Runtime;

        internal EntityManager(NativeWorld nativeWorld, WorldRuntime* runtime)
        {
            NativeWorld = nativeWorld;
            Runtime = runtime;
        }

        public readonly World World => Runtime->ManagedWorld;

        public readonly void CompleteAllTrackedJobs() => Runtime->CompleteAllJobs();
        public readonly void CompleteDependencyBeforeRO<T>() where T : unmanaged => Runtime->CompleteAllJobs();
        public readonly void CompleteDependencyBeforeRW<T>() where T : unmanaged => Runtime->CompleteAllJobs();

        public readonly EntityArchetype CreateArchetype(params ComponentType[] types)
        {
            var raw = stackalloc Frent.Native.ComponentType[types.Length];
            for (int i = 0; i < types.Length; i++) raw[i] = types[i].Native;
            return new EntityArchetype(NativeWorld.GetOrCreateArchetype(raw, types.Length));
        }

        public readonly Entity CreateEntity() => Entity.FromNative(NativeWorld.CreateEntity(NativeWorld.EmptyArchetype));

        public readonly Entity CreateEntity(EntityArchetype archetype)
            => Entity.FromNative(NativeWorld.CreateEntity(archetype.Native));

        public readonly Entity CreateEntity(params ComponentType[] types)
            => CreateEntity(CreateArchetype(types));

        public readonly void CreateEntity(EntityArchetype archetype, NativeArray<Entity> entities)
        {
            if (entities.Length <= 0) return;
            NativeWorld.CreateEntities(archetype.Native, (Frent.Native.Entity*)entities._buffer, entities.Length);
        }

        public readonly void CreateEntity(EntityArchetype archetype, int entityCount)
            => NativeWorld.CreateEntities(archetype.Native, entityCount);

        public readonly Entity CreateSingleton<T>(T data = default) where T : unmanaged, IComponentData
        {
            Frent.Native.Entity e = NativeWorld.CreateEntity(in data);
            return Entity.FromNative(e);
        }

        public readonly Entity Instantiate(Entity srcEntity)
            => Entity.FromNative(NativeWorld.Instantiate(srcEntity.ToNative()));

        public readonly void Instantiate(Entity srcEntity, NativeArray<Entity> outputEntities)
        {
            if (outputEntities.Length <= 0) return;
            NativeWorld.Instantiate(srcEntity.ToNative(), (Frent.Native.Entity*)outputEntities._buffer, outputEntities.Length);
        }

        public readonly void DestroyEntity(Entity entity) { Runtime->CompleteAllJobs(); NativeWorld.DestroyEntity(entity.ToNative()); }

        public readonly void DestroyEntity(NativeArray<Entity> entities)
        {
            Runtime->CompleteAllJobs();
            for (int i = 0; i < entities.Length; i++) NativeWorld.DestroyEntity(entities[i].ToNative());
        }

        public readonly void DestroyEntity(EntityQuery query) { Runtime->CompleteAllJobs(); NativeWorld.DestroyEntities(query.Native); }

        public readonly bool Exists(Entity entity) => NativeWorld.Exists(entity.ToNative());

        public readonly void AddComponent<T>(Entity entity) where T : unmanaged
        {
            T v = default;
            NativeWorld.AddComponent(entity.ToNative(), in v);
        }

        public readonly void AddComponent<T>(Entity entity, T componentData) where T : unmanaged
            => NativeWorld.AddComponent(entity.ToNative(), in componentData);

        public readonly void AddComponentData<T>(Entity entity, T componentData) where T : unmanaged, IComponentData
            => NativeWorld.AddComponent(entity.ToNative(), in componentData);

        public readonly void AddComponent(Entity entity, ComponentType componentType)
            => NativeWorld.AddComponent(entity.ToNative(), componentType.Native, null);

        public readonly void AddComponent(Entity entity, in ComponentTypeSet types)
        {
            for (int i = 0; i < types.Types.Length; i++)
                NativeWorld.AddComponent(entity.ToNative(), types.Types[i].Native, null);
        }

        public readonly void AddComponent<T>(EntityQuery query) where T : unmanaged
        {
            T v = default;
            NativeWorld.AddComponent(query.Native, in v);
        }

        public readonly void AddSharedComponent<T>(Entity entity, T value) where T : unmanaged, ISharedComponentData
            => NativeWorld.AddSharedComponent(entity.ToNative(), value);

        public readonly void SetSharedComponent<T>(Entity entity, T value) where T : unmanaged, ISharedComponentData
            => NativeWorld.SetSharedComponent(entity.ToNative(), value);

        public readonly T GetSharedComponent<T>(Entity entity) where T : unmanaged, ISharedComponentData
            => NativeWorld.GetSharedComponent<T>(entity.ToNative());

        public readonly void RemoveComponent<T>(Entity entity) where T : unmanaged
            => NativeWorld.RemoveComponent<T>(entity.ToNative());

        public readonly void RemoveComponent(Entity entity, ComponentType componentType)
            => NativeWorld.RemoveComponent(entity.ToNative(), componentType.Native);

        public readonly void RemoveComponent<T>(EntityQuery query) where T : unmanaged
            => NativeWorld.RemoveComponent<T>(query.Native);

        public readonly bool HasComponent<T>(Entity entity) where T : unmanaged
            => NativeWorld.HasComponent<T>(entity.ToNative());

        public readonly bool HasBuffer<T>(Entity entity) where T : unmanaged, IBufferElementData
            => NativeWorld.HasBuffer<T>(entity.ToNative());

        public readonly T GetComponentData<T>(Entity entity) where T : unmanaged, IComponentData
        {
            Runtime->CompleteAllJobs();
            return NativeWorld.GetComponent<T>(entity.ToNative());
        }

        public readonly void SetComponentData<T>(Entity entity, T componentData) where T : unmanaged, IComponentData
        {
            Runtime->CompleteAllJobs();
            NativeWorld.SetComponent(entity.ToNative(), in componentData);
        }

        public readonly bool IsComponentEnabled<T>(Entity entity) where T : unmanaged, IEnableableComponent
        {
            Runtime->CompleteAllJobs();
            return NativeWorld.IsComponentEnabled<T>(entity.ToNative());
        }

        public readonly void SetComponentEnabled<T>(Entity entity, bool value) where T : unmanaged, IEnableableComponent
        {
            Runtime->CompleteAllJobs();
            NativeWorld.SetComponentEnabled<T>(entity.ToNative(), value);
        }

        public readonly DynamicBuffer<T> AddBuffer<T>(Entity entity) where T : unmanaged, IBufferElementData
        {
            Runtime->CompleteAllJobs();
            return new DynamicBuffer<T>(NativeWorld.AddBuffer<T>(entity.ToNative()));
        }

        public readonly DynamicBuffer<T> GetBuffer<T>(Entity entity, bool isReadOnly = false) where T : unmanaged, IBufferElementData
        {
            Runtime->CompleteAllJobs();
            return new DynamicBuffer<T>(NativeWorld.GetBuffer<T>(entity.ToNative()));
        }

        public readonly T GetChunkComponentData<T>(Entity entity) where T : unmanaged, IComponentData
        {
            EntityRecord* r = WorldOps.GetRecordChecked(NativeWorld._data, entity.ToNative());
            ChunkSlot s = NativeWorld._data->ChunkTable[r->ChunkId];
            int off = WorldOps.OffsetOf(s.Archetype, ChunkComponentType<T>.Value.TypeIndex);
            if (off < 0) throw new InvalidOperationException("Chunk lacks chunk component.");
            return *(T*)((byte*)s.Chunk + off);
        }

        public readonly void SetChunkComponentData<T>(Entity entity, T value) where T : unmanaged, IComponentData
        {
            EntityRecord* r = WorldOps.GetRecordChecked(NativeWorld._data, entity.ToNative());
            ChunkSlot s = NativeWorld._data->ChunkTable[r->ChunkId];
            int col = WorldOps.ColumnOf(s.Archetype, ChunkComponentType<T>.Value.TypeIndex);
            if (col < 0) throw new InvalidOperationException("Chunk lacks chunk component.");
            *(T*)((byte*)s.Chunk + s.Archetype->Offsets[col]) = value;
            ((uint*)((byte*)s.Chunk + ChunkHeader.VersionsOffset))[col] = NativeWorld._data->GlobalVersion;
        }

        public readonly EntityStorageInfo GetStorageInfo(Entity entity)
            => new EntityStorageInfoLookup(NativeWorld._data)[entity];

        public readonly ArchetypeChunk GetChunk(Entity entity) => GetStorageInfo(entity).Chunk;

        public readonly EntityQuery CreateEntityQuery(params ComponentType[] componentTypes)
        {
            var d = default(QueryDesc);
            for (int i = 0; i < componentTypes.Length; i++)
            {
                ComponentType ct = componentTypes[i];
                if (ct.AccessModeType == ComponentType.AccessMode.Exclude) d.AddNone(ct.Native);
                else d.AddAll(ct.Native);
            }
            return new EntityQuery(NativeWorld.CreateQuery(d), Runtime);
        }

        public readonly EntityQuery CreateEntityQuery(EntityQueryDesc desc)
            => new EntityQuery(NativeWorld.CreateQuery(desc.ToNativeDesc()), Runtime);

        public readonly EntityQuery CreateEntityQuery(in QueryDesc desc)
            => new EntityQuery(NativeWorld.CreateQuery(desc), Runtime);

        public readonly EntityQuery CreateEntityQuery(EntityQueryBuilder builder)
            => new EntityQuery(NativeWorld.CreateQuery(builder._desc), Runtime);

        public readonly ComponentTypeHandle<T> GetComponentTypeHandle<T>(bool isReadOnly = false) where T : unmanaged
            => new ComponentTypeHandle<T>(ComponentType<T>.Value, NativeWorld.GlobalVersion, isReadOnly);

        public readonly BufferTypeHandle<T> GetBufferTypeHandle<T>(bool isReadOnly = false) where T : unmanaged, IBufferElementData
            => new BufferTypeHandle<T>(ComponentType<T>.Value, NativeWorld.GlobalVersion, isReadOnly);

        public readonly EntityTypeHandle GetEntityTypeHandle()
            => new EntityTypeHandle(Runtime, NativeWorld.GlobalVersion);

        public readonly SharedComponentTypeHandle<T> GetSharedComponentTypeHandle<T>() where T : unmanaged, ISharedComponentData
            => new SharedComponentTypeHandle<T>(ComponentType<T>.Value);

        public readonly ComponentLookup<T> GetComponentLookup<T>(bool isReadOnly = false) where T : unmanaged, IComponentData
            => new ComponentLookup<T>(NativeWorld._data, ComponentType<T>.Value, NativeWorld.GlobalVersion, isReadOnly);

        public readonly BufferLookup<T> GetBufferLookup<T>(bool isReadOnly = false) where T : unmanaged, IBufferElementData
            => new BufferLookup<T>(NativeWorld._data, ComponentType<T>.Value, NativeWorld.GlobalVersion, isReadOnly);

        public readonly EntityStorageInfoLookup GetEntityStorageInfoLookup()
            => new EntityStorageInfoLookup(NativeWorld._data);
    }
}
