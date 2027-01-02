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
        public readonly WorldUnmanaged WorldUnmanaged => new WorldUnmanaged(Runtime);
        public readonly uint GlobalSystemVersion => NativeWorld.GlobalVersion;

        public readonly string GetName(Entity entity) => Runtime->ManagedWorld.GetEntityName(entity);
        public readonly void SetName(Entity entity, string name) => Runtime->ManagedWorld.SetEntityName(entity, name);
        public readonly void SetName(Entity entity, in FixedString64Bytes name) => Runtime->ManagedWorld.SetEntityName(entity, name.ToString());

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

        private readonly void RequireOwnedQuery(EntityQuery query)
        {
            if (!query.IsCreated || query.Runtime != Runtime || query.Native._world != NativeWorld._data)
                throw new ArgumentException("The query was not created by this world.", nameof(query));
        }

        public readonly void DestroyEntity(EntityQuery query)
        {
            RequireOwnedQuery(query);
            Runtime->CompleteAllJobs();
            if (query.MultiSlot != 0)
            {
                using NativeArray<Entity> ents = query.ToEntityArray(Allocator.Temp);
                for (int i = 0; i < ents.Length; i++) NativeWorld.DestroyEntity(ents[i].ToNative());
                return;
            }
            NativeWorld.DestroyEntities(query.EffectiveNative);
        }

        public readonly bool Exists(Entity entity) => NativeWorld.Exists(entity.ToNative());

        public readonly void AddComponent<T>(Entity entity) where T : unmanaged
            => NativeWorld.AddComponent<T>(entity.ToNative());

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
            RequireOwnedQuery(query);
            if (query.MultiSlot != 0)
            {
                using NativeArray<Entity> ents = query.ToEntityArray(Allocator.Temp);
                for (int i = 0; i < ents.Length; i++) NativeWorld.AddComponent<T>(ents[i].ToNative());
                return;
            }
            NativeWorld.AddComponent<T>(query.EffectiveNative);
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

        public readonly void RemoveComponent(Entity entity, in ComponentTypeSet types)
        {
            for (int i = 0; i < types.Types.Length; i++)
                NativeWorld.RemoveComponent(entity.ToNative(), types.Types[i].Native);
        }

        public readonly void RemoveComponent<T>(EntityQuery query) where T : unmanaged
        {
            RequireOwnedQuery(query);
            if (query.MultiSlot != 0)
            {
                using NativeArray<Entity> ents = query.ToEntityArray(Allocator.Temp);
                for (int i = 0; i < ents.Length; i++) NativeWorld.RemoveComponent<T>(ents[i].ToNative());
                return;
            }
            NativeWorld.RemoveComponent<T>(query.EffectiveNative);
        }

        public readonly bool HasComponent<T>(Entity entity) where T : unmanaged
            => NativeWorld.HasComponent<T>(entity.ToNative());

        public readonly bool HasComponent(Entity entity, ComponentType componentType)
        {
            EntityRecord* r = WorldOps.GetRecordChecked(NativeWorld._data, entity.ToNative());
            ChunkSlot s = NativeWorld._data->ChunkTable[r->ChunkId];
            return WorldOps.ColumnOf(s.Archetype, componentType.Native.TypeIndex) >= 0;
        }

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

        public readonly void SetComponentEnabled(Entity entity, ComponentType componentType, bool value)
        {
            Runtime->CompleteAllJobs();
            EntityRecord* r = WorldOps.GetRecordChecked(NativeWorld._data, entity.ToNative());
            ChunkSlot s = NativeWorld._data->ChunkTable[r->ChunkId];
            int col = WorldOps.ColumnOf(s.Archetype, componentType.Native.TypeIndex);
            if (col < 0) throw new InvalidOperationException("Entity lacks component type.");
            int slot = s.Archetype->EnableSlot[col];
            if (slot < 0) throw new InvalidOperationException("Component type is not enableable.");
            if (EnableOps.SetAtomic(s.Archetype, s.Chunk, slot, r->Row, value))
                ((uint*)((byte*)s.Chunk + ChunkHeader.VersionsOffset))[col] = NativeWorld.GlobalVersion;
        }

        public readonly bool IsComponentEnabled(Entity entity, ComponentType componentType)
        {
            Runtime->CompleteAllJobs();
            EntityRecord* r = WorldOps.GetRecordChecked(NativeWorld._data, entity.ToNative());
            ChunkSlot s = NativeWorld._data->ChunkTable[r->ChunkId];
            int col = WorldOps.ColumnOf(s.Archetype, componentType.Native.TypeIndex);
            if (col < 0) return false;
            int slot = s.Archetype->EnableSlot[col];
            return slot < 0 || EnableOps.Get(EnableOps.BitsOf(s.Archetype, s.Chunk, slot), r->Row);
        }

        public readonly void AddComponentData<T>(SystemHandle system, T componentData) where T : unmanaged, IComponentData
            => AddComponentData(Runtime->ManagedWorld.GetOrCreateSystemEntity(system), componentData);

        public readonly T GetComponentData<T>(SystemHandle system) where T : unmanaged, IComponentData
            => GetComponentData<T>(Runtime->ManagedWorld.GetOrCreateSystemEntity(system));

        public readonly void SetComponentData<T>(SystemHandle system, T componentData) where T : unmanaged, IComponentData
            => SetComponentData(Runtime->ManagedWorld.GetOrCreateSystemEntity(system), componentData);

        public readonly bool HasComponent<T>(SystemHandle system) where T : unmanaged
            => HasComponent<T>(Runtime->ManagedWorld.GetOrCreateSystemEntity(system));

        public readonly DynamicBuffer<T> AddBuffer<T>(Entity entity) where T : unmanaged, IBufferElementData
        {
            Runtime->CompleteAllJobs();
            return new DynamicBuffer<T>(NativeWorld.AddBuffer<T>(entity.ToNative()));
        }

        public readonly DynamicBuffer<T> GetBuffer<T>(Entity entity, bool isReadOnly = false) where T : unmanaged, IBufferElementData
        {
            Runtime->CompleteAllJobs();
            return new DynamicBuffer<T>(NativeWorld.GetBufferLookup<T>(isReadOnly)[entity.ToNative()]);
        }

        public readonly T GetChunkComponentData<T>(Entity entity) where T : unmanaged, IComponentData
        {
            EntityRecord* r = WorldOps.GetRecordChecked(NativeWorld._data, entity.ToNative());
            ChunkSlot s = NativeWorld._data->ChunkTable[r->ChunkId];
            int off = WorldOps.OffsetOf(s.Archetype, ChunkComponentType<T>.Value.TypeIndex);
            if (off < 0) throw new InvalidOperationException("Chunk lacks chunk component.");
            return *(T*)((byte*)s.Chunk + off);
        }

        public readonly T GetChunkComponentData<T>(ArchetypeChunk chunk) where T : unmanaged, IComponentData
        {
            int off = WorldOps.OffsetOf(chunk._archetype, ChunkComponentType<T>.Value.TypeIndex);
            if (off < 0) throw new InvalidOperationException("Chunk lacks chunk component.");
            return *(T*)((byte*)chunk._chunk + off);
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

        public readonly EntityQuery CreateEntityQuery(params EntityQueryDesc[] descs)
        {
            if (descs == null || descs.Length == 0) return CreateEntityQuery(Array.Empty<ComponentType>());
            if (descs.Length == 1) return CreateEntityQuery(descs[0]);
            var queries = new NativeQuery[descs.Length];
            for (int i = 0; i < descs.Length; i++)
                queries[i] = NativeWorld.CreateQuery(descs[i].ToNativeDesc());
            int slot = Runtime->ManagedWorld.RegisterMultiQuery(queries);
            return new EntityQuery(queries[0], Runtime, slot);
        }

        public readonly EntityQuery CreateEntityQuery(QueryDesc[] descs)
        {
            if (descs == null || descs.Length == 0) return CreateEntityQuery(Array.Empty<ComponentType>());
            if (descs.Length == 1) return CreateEntityQuery(descs[0]);
            var queries = new NativeQuery[descs.Length];
            for (int i = 0; i < descs.Length; i++)
                queries[i] = NativeWorld.CreateQuery(descs[i]);
            int slot = Runtime->ManagedWorld.RegisterMultiQuery(queries);
            return new EntityQuery(queries[0], Runtime, slot);
        }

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

        public readonly DynamicComponentTypeHandle GetDynamicComponentTypeHandle(ComponentType type)
            => new DynamicComponentTypeHandle(type.Native, NativeWorld.GlobalVersion, type.IsReadOnly);

        public readonly int GetComponentOrderVersion<T>() where T : unmanaged
            => WorldOps.ComponentOrderVersion(NativeWorld._data, ComponentType<T>.Value.TypeIndex);
        public readonly int GetComponentOrderVersion(ComponentType type)
            => WorldOps.ComponentOrderVersion(NativeWorld._data, type.TypeIndex);

        public readonly bool HasChunkComponent<T>(Entity entity) where T : unmanaged, IComponentData
        {
            EntityRecord* r = WorldOps.GetRecordChecked(NativeWorld._data, entity.ToNative());
            ChunkSlot s = NativeWorld._data->ChunkTable[r->ChunkId];
            return WorldOps.ColumnOf(s.Archetype, ChunkComponentType<T>.Value.TypeIndex) >= 0;
        }

        public readonly void AddChunkComponentData<T>(Entity entity, T value = default) where T : unmanaged, IComponentData
        {
            Runtime->CompleteAllJobs();
            NativeWorld.AddComponent(entity.ToNative(), ChunkComponentType<T>.Value, &value);
        }

        public readonly void AddComponent(EntityQuery query, ComponentType componentType)
        {
            RequireOwnedQuery(query);
            Runtime->CompleteAllJobs();
            if (query.MultiSlot != 0)
            {
                using NativeArray<Entity> ents = query.ToEntityArray(Allocator.Temp);
                for (int i = 0; i < ents.Length; i++) NativeWorld.AddComponent(ents[i].ToNative(), componentType.Native, null);
                return;
            }
            NativeWorld.AddComponent(query.EffectiveNative, componentType.Native, null);
        }

        public readonly void RemoveComponent(EntityQuery query, ComponentType componentType)
        {
            RequireOwnedQuery(query);
            Runtime->CompleteAllJobs();
            if (query.MultiSlot != 0)
            {
                using NativeArray<Entity> ents = query.ToEntityArray(Allocator.Temp);
                for (int i = 0; i < ents.Length; i++) NativeWorld.RemoveComponent(ents[i].ToNative(), componentType.Native);
                return;
            }
            NativeWorld.RemoveComponent(query.EffectiveNative, componentType.Native);
        }

        public readonly void AddComponent(EntityQuery query, in ComponentTypeSet types)
        {
            RequireOwnedQuery(query);
            Runtime->CompleteAllJobs();
            if (query.MultiSlot != 0)
            {
                using NativeArray<Entity> ents = query.ToEntityArray(Allocator.Temp);
                for (int i = 0; i < ents.Length; i++)
                    for (int k = 0; k < types.Types.Length; k++)
                        NativeWorld.AddComponent(ents[i].ToNative(), types.Types[k].Native, null);
                return;
            }
            for (int i = 0; i < types.Types.Length; i++)
                NativeWorld.AddComponent(query.EffectiveNative, types.Types[i].Native, null);
        }

        public readonly void RemoveComponent(EntityQuery query, in ComponentTypeSet types)
        {
            RequireOwnedQuery(query);
            Runtime->CompleteAllJobs();
            if (query.MultiSlot != 0)
            {
                using NativeArray<Entity> ents = query.ToEntityArray(Allocator.Temp);
                for (int i = 0; i < ents.Length; i++)
                    for (int k = 0; k < types.Types.Length; k++)
                        NativeWorld.RemoveComponent(ents[i].ToNative(), types.Types[k].Native);
                return;
            }
            for (int i = 0; i < types.Types.Length; i++)
                NativeWorld.RemoveComponent(query.EffectiveNative, types.Types[i].Native);
        }

        public readonly void CopyEntitiesFrom(EntityManager src, NativeArray<Entity> srcEntities, NativeArray<Entity> outputEntities)
        {
            src.Runtime->CompleteAllJobs();
            Runtime->CompleteAllJobs();
            for (int i = 0; i < srcEntities.Length; i++)
                outputEntities[i] = CloneEntityFrom(src, srcEntities[i]);
        }

        public readonly void MoveEntitiesFrom(out NativeArray<Entity> movedEntities, EntityManager src, EntityQuery query)
        {
            src.RequireOwnedQuery(query);
            src.Runtime->CompleteAllJobs();
            Runtime->CompleteAllJobs();
            using NativeArray<Entity> srcEntities = query.ToEntityArray(Allocator.Temp);
            movedEntities = new NativeArray<Entity>(srcEntities.Length, Allocator.Temp);
            for (int i = 0; i < srcEntities.Length; i++)
                movedEntities[i] = CloneEntityFrom(src, srcEntities[i]);
            src.DestroyEntity(query);
        }

        private readonly Entity CloneEntityFrom(EntityManager src, Entity srcEntity)
        {
            EntityRecord* sr = WorldOps.GetRecordChecked(src.NativeWorld._data, srcEntity.ToNative());
            ChunkSlot sc = src.NativeWorld._data->ChunkTable[sr->ChunkId];
            ArchetypeData* sa = sc.Archetype;
            var rawTypes = stackalloc Frent.Native.ComponentType[sa->TypeCount];
            for (int c = 0; c < sa->TypeCount; c++)
            {
                var info = TypeManager.GetTypeInfo(new TypeIndex { Value = sa->Types[c] });
                Type? t = TypeManager.GetType(info.TypeIndex);
                rawTypes[c] = t != null ? Frent.Native.ComponentType.FromType(t) : default;
            }
            Entity dstEntity = Entity.FromNative(NativeWorld.CreateEntity(NativeWorld.GetOrCreateArchetype(rawTypes, sa->TypeCount)));
            EntityRecord* dr = WorldOps.GetRecordChecked(NativeWorld._data, dstEntity.ToNative());
            ChunkSlot dc = NativeWorld._data->ChunkTable[dr->ChunkId];
            for (int c = 0; c < sa->TypeCount; c++)
            {
                int typeIdx = sa->Types[c];
                int dCol = WorldOps.ColumnOf(dc.Archetype, typeIdx);
                if (dCol < 0) continue;
                int sz = sa->Sizes[c];
                if (sz <= 0) continue;
                byte* sp = (byte*)sc.Chunk + sa->Offsets[c] + (long)sr->Row * sz;
                byte* dp = (byte*)dc.Chunk + dc.Archetype->Offsets[dCol] + (long)dr->Row * sz;
                TypeInfo tInfo = TypeManager.GetTypeInfo(new TypeIndex { Value = typeIdx });
                if (tInfo.Category == TypeCategory.BufferData)
                {
                    var sh = (BufferHeader*)sp;
                    var dh = (BufferHeader*)dp;
                    int elemSz = tInfo.ElementSize;
                    int len = sh->Length;
                    byte* srcData = sh->Pointer != null ? sh->Pointer : sp + BufferHeader.Size;
                    int inlineCap = (sz - BufferHeader.Size) / elemSz;
                    if (len <= inlineCap)
                    {
                        if (len > 0) Buffer.MemoryCopy(srcData, dp + BufferHeader.Size, (long)len * elemSz, (long)len * elemSz);
                        dh->Pointer = null; dh->Length = len; dh->Capacity = inlineCap;
                    }
                    else
                    {
                        byte* mem = (byte*)Mem.Alloc(NativeWorld._data->Allocator, (long)len * elemSz, 16);
                        Buffer.MemoryCopy(srcData, mem, (long)len * elemSz, (long)len * elemSz);
                        dh->Pointer = mem; dh->Length = len; dh->Capacity = len;
                    }
                }
                else
                {
                    Buffer.MemoryCopy(sp, dp, sz, sz);
                }
                int sSlot = sa->EnableSlot[c];
                int dSlot = dc.Archetype->EnableSlot[dCol];
                if (sSlot >= 0 && dSlot >= 0)
                    EnableOps.SetAtomic(dc.Archetype, dc.Chunk, dSlot, dr->Row, EnableOps.Get(EnableOps.BitsOf(sa, sc.Chunk, sSlot), sr->Row));
            }
            return dstEntity;
        }

        public readonly NativeArray<Entity> GetAllEntities(Allocator allocator)
        {
            using EntityQuery q = CreateEntityQuery(new EntityQueryDesc { Options = EntityQueryOptions.IncludePrefab | EntityQueryOptions.IncludeDisabledEntities });
            return q.ToEntityArray(allocator);
        }

        public readonly NativeArray<ArchetypeChunk> GetAllChunks(Allocator allocator)
        {
            using EntityQuery q = CreateEntityQuery(new EntityQueryDesc { Options = EntityQueryOptions.IncludePrefab | EntityQueryOptions.IncludeDisabledEntities });
            return q.ToArchetypeChunkArray(allocator);
        }

        public readonly EntityStorageInfoLookup GetEntityStorageInfoLookup()
            => new EntityStorageInfoLookup(NativeWorld._data);
    }
}
