using System;
using System.Runtime.CompilerServices;
using Frent.Native;

namespace Unity.Entities
{
    public unsafe struct ComponentLookup<T> where T : unmanaged, IComponentData
    {
        internal WorldData* _world;
        internal Frent.Native.ComponentType _type;
        internal uint _version;
        internal byte _readOnly;

        internal ComponentLookup(WorldData* world, Frent.Native.ComponentType type, uint version, bool isReadOnly)
        {
            _world = world;
            _type = type;
            _version = version;
            _readOnly = isReadOnly ? (byte)1 : (byte)0;
        }

        public readonly bool IsReadOnly => _readOnly != 0;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Update(ref SystemState state) => _version = state.GlobalSystemVersion;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool EntityExists(Entity entity)
            => WorldOps.TryGetRecord(_world, entity.ToNative()) != null;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool HasComponent(Entity entity)
        {
            EntityRecord* r = WorldOps.TryGetRecord(_world, entity.ToNative());
            if (r == null) return false;
            ArchetypeData* a = _world->ChunkTable[r->ChunkId].Archetype;
            return WorldOps.OffsetOf(a, _type.TypeIndex) >= 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool TryGetComponent(Entity entity, out T componentData)
        {
            EntityRecord* r = WorldOps.TryGetRecord(_world, entity.ToNative());
            if (r != null)
            {
                ChunkSlot s = _world->ChunkTable[r->ChunkId];
                int off = WorldOps.OffsetOf(s.Archetype, _type.TypeIndex);
                if (off >= 0)
                {
                    componentData = _type.Size > 0 ? *((T*)((byte*)s.Chunk + off) + r->Row) : default;
                    return true;
                }
            }
            componentData = default;
            return false;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly RefRO<T> GetRefRO(Entity entity)
        {
            EntityRecord* r = WorldOps.GetRecordChecked(_world, entity.ToNative());
            ChunkSlot s = _world->ChunkTable[r->ChunkId];
            int off = WorldOps.OffsetOf(s.Archetype, _type.TypeIndex);
            if (off < 0) WorldOps.ThrowMissing(entity.ToNative(), _type.TypeIndex);
            return new RefRO<T>((T*)((byte*)s.Chunk + off) + r->Row);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly RefRW<T> GetRefRW(Entity entity)
        {
            EntityRecord* r = WorldOps.GetRecordChecked(_world, entity.ToNative());
            ChunkSlot s = _world->ChunkTable[r->ChunkId];
            int col = WorldOps.ColumnOf(s.Archetype, _type.TypeIndex);
            if (col < 0) WorldOps.ThrowMissing(entity.ToNative(), _type.TypeIndex);
            ((uint*)((byte*)s.Chunk + ChunkHeader.VersionsOffset))[col] = _version;
            return new RefRW<T>((T*)((byte*)s.Chunk + s.Archetype->Offsets[col]) + r->Row);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool TryGetRefRO(Entity entity, out RefRO<T> refRO)
        {
            EntityRecord* r = WorldOps.TryGetRecord(_world, entity.ToNative());
            if (r != null)
            {
                ChunkSlot s = _world->ChunkTable[r->ChunkId];
                int off = WorldOps.OffsetOf(s.Archetype, _type.TypeIndex);
                if (off >= 0)
                {
                    refRO = new RefRO<T>((T*)((byte*)s.Chunk + off) + r->Row);
                    return true;
                }
            }
            refRO = default;
            return false;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool TryGetRefRW(Entity entity, out RefRW<T> refRW)
        {
            EntityRecord* r = WorldOps.TryGetRecord(_world, entity.ToNative());
            if (r != null)
            {
                ChunkSlot s = _world->ChunkTable[r->ChunkId];
                int col = WorldOps.ColumnOf(s.Archetype, _type.TypeIndex);
                if (col >= 0)
                {
                    ((uint*)((byte*)s.Chunk + ChunkHeader.VersionsOffset))[col] = _version;
                    refRW = new RefRW<T>((T*)((byte*)s.Chunk + s.Archetype->Offsets[col]) + r->Row);
                    return true;
                }
            }
            refRW = default;
            return false;
        }

        public readonly T this[Entity entity]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                EntityRecord* r = WorldOps.GetRecordChecked(_world, entity.ToNative());
                ChunkSlot s = _world->ChunkTable[r->ChunkId];
                int off = WorldOps.OffsetOf(s.Archetype, _type.TypeIndex);
                if (off < 0) WorldOps.ThrowMissing(entity.ToNative(), _type.TypeIndex);
                return *((T*)((byte*)s.Chunk + off) + r->Row);
            }
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            set
            {
                EntityRecord* r = WorldOps.GetRecordChecked(_world, entity.ToNative());
                ChunkSlot s = _world->ChunkTable[r->ChunkId];
                int col = WorldOps.ColumnOf(s.Archetype, _type.TypeIndex);
                if (col < 0) WorldOps.ThrowMissing(entity.ToNative(), _type.TypeIndex);
                *((T*)((byte*)s.Chunk + s.Archetype->Offsets[col]) + r->Row) = value;
                ((uint*)((byte*)s.Chunk + ChunkHeader.VersionsOffset))[col] = _version;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool DidChange(Entity entity, uint version)
        {
            EntityRecord* r = WorldOps.TryGetRecord(_world, entity.ToNative());
            if (r == null) return false;
            ChunkSlot s = _world->ChunkTable[r->ChunkId];
            int col = WorldOps.ColumnOf(s.Archetype, _type.TypeIndex);
            return col >= 0 && (int)(((uint*)((byte*)s.Chunk + ChunkHeader.VersionsOffset))[col] - version) > 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool IsComponentEnabled(Entity entity)
        {
            EntityRecord* r = WorldOps.GetRecordChecked(_world, entity.ToNative());
            ChunkSlot s = _world->ChunkTable[r->ChunkId];
            int col = WorldOps.ColumnOf(s.Archetype, _type.TypeIndex);
            if (col < 0) WorldOps.ThrowMissing(entity.ToNative(), _type.TypeIndex);
            int es = s.Archetype->EnableSlot[col];
            return es < 0 || EnableOps.Get(EnableOps.BitsOf(s.Archetype, s.Chunk, es), r->Row);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly void SetComponentEnabled(Entity entity, bool value)
        {
            EntityRecord* r = WorldOps.GetRecordChecked(_world, entity.ToNative());
            ChunkSlot s = _world->ChunkTable[r->ChunkId];
            int col = WorldOps.ColumnOf(s.Archetype, _type.TypeIndex);
            if (col < 0) WorldOps.ThrowMissing(entity.ToNative(), _type.TypeIndex);
            int es = s.Archetype->EnableSlot[col];
            if (es < 0) throw new InvalidOperationException("Component is not enableable.");
            if (EnableOps.SetAtomic(s.Archetype, s.Chunk, es, r->Row, value))
                ((uint*)((byte*)s.Chunk + ChunkHeader.VersionsOffset))[col] = _version;
        }
    }

    public unsafe struct BufferLookup<T> where T : unmanaged, IBufferElementData
    {
        internal WorldData* _world;
        internal Frent.Native.ComponentType _type;
        internal uint _version;
        internal byte _readOnly;

        internal BufferLookup(WorldData* world, Frent.Native.ComponentType type, uint version, bool isReadOnly)
        {
            _world = world;
            _type = type;
            _version = version;
            _readOnly = isReadOnly ? (byte)1 : (byte)0;
        }

        public readonly bool IsReadOnly => _readOnly != 0;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Update(ref SystemState state) => _version = state.GlobalSystemVersion;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool EntityExists(Entity entity)
            => WorldOps.TryGetRecord(_world, entity.ToNative()) != null;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool HasBuffer(Entity entity)
        {
            EntityRecord* r = WorldOps.TryGetRecord(_world, entity.ToNative());
            if (r == null) return false;
            return WorldOps.ColumnOf(_world->ChunkTable[r->ChunkId].Archetype, _type.TypeIndex) >= 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool TryGetBuffer(Entity entity, out DynamicBuffer<T> bufferData)
        {
            EntityRecord* r = WorldOps.TryGetRecord(_world, entity.ToNative());
            if (r != null)
            {
                ChunkSlot s = _world->ChunkTable[r->ChunkId];
                int col = WorldOps.ColumnOf(s.Archetype, _type.TypeIndex);
                if (col >= 0)
                {
                    int stride = s.Archetype->Sizes[col];
                    if (_readOnly == 0) ((uint*)((byte*)s.Chunk + ChunkHeader.VersionsOffset))[col] = _version;
                    var hdr = (BufferHeader*)((byte*)s.Chunk + s.Archetype->Offsets[col] + (long)r->Row * stride);
                    bufferData = new DynamicBuffer<T>(new Frent.Native.DynamicBuffer<T>(hdr, _world, stride));
                    return true;
                }
            }
            bufferData = default;
            return false;
        }

        public readonly DynamicBuffer<T> this[Entity entity]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                EntityRecord* r = WorldOps.GetRecordChecked(_world, entity.ToNative());
                ChunkSlot s = _world->ChunkTable[r->ChunkId];
                int col = WorldOps.ColumnOf(s.Archetype, _type.TypeIndex);
                if (col < 0) WorldOps.ThrowMissing(entity.ToNative(), _type.TypeIndex);
                int stride = s.Archetype->Sizes[col];
                if (_readOnly == 0) ((uint*)((byte*)s.Chunk + ChunkHeader.VersionsOffset))[col] = _version;
                var hdr = (BufferHeader*)((byte*)s.Chunk + s.Archetype->Offsets[col] + (long)r->Row * stride);
                return new DynamicBuffer<T>(new Frent.Native.DynamicBuffer<T>(hdr, _world, stride));
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool DidChange(Entity entity, uint version)
        {
            EntityRecord* r = WorldOps.TryGetRecord(_world, entity.ToNative());
            if (r == null) return false;
            ChunkSlot s = _world->ChunkTable[r->ChunkId];
            int col = WorldOps.ColumnOf(s.Archetype, _type.TypeIndex);
            return col >= 0 && (int)(((uint*)((byte*)s.Chunk + ChunkHeader.VersionsOffset))[col] - version) > 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool IsBufferEnabled(Entity entity)
        {
            EntityRecord* r = WorldOps.GetRecordChecked(_world, entity.ToNative());
            ChunkSlot s = _world->ChunkTable[r->ChunkId];
            int col = WorldOps.ColumnOf(s.Archetype, _type.TypeIndex);
            if (col < 0) WorldOps.ThrowMissing(entity.ToNative(), _type.TypeIndex);
            int es = s.Archetype->EnableSlot[col];
            return es < 0 || EnableOps.Get(EnableOps.BitsOf(s.Archetype, s.Chunk, es), r->Row);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly void SetBufferEnabled(Entity entity, bool value)
        {
            EntityRecord* r = WorldOps.GetRecordChecked(_world, entity.ToNative());
            ChunkSlot s = _world->ChunkTable[r->ChunkId];
            int col = WorldOps.ColumnOf(s.Archetype, _type.TypeIndex);
            if (col < 0) WorldOps.ThrowMissing(entity.ToNative(), _type.TypeIndex);
            int es = s.Archetype->EnableSlot[col];
            if (es < 0) throw new InvalidOperationException("Buffer is not enableable.");
            if (EnableOps.SetAtomic(s.Archetype, s.Chunk, es, r->Row, value))
                ((uint*)((byte*)s.Chunk + ChunkHeader.VersionsOffset))[col] = _version;
        }
    }

    public unsafe struct EntityStorageInfoLookup
    {
        internal WorldData* _world;

        internal EntityStorageInfoLookup(WorldData* world) => _world = world;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Update(ref SystemState state) { }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool Exists(Entity entity)
            => WorldOps.TryGetRecord(_world, entity.ToNative()) != null;

        public readonly EntityStorageInfo this[Entity entity]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                EntityRecord* r = WorldOps.GetRecordChecked(_world, entity.ToNative());
                ChunkSlot s = _world->ChunkTable[r->ChunkId];
                int row = r->Row;
                int subBase = row & ~(ArchetypeChunk.MaxEntitiesPerChunk - 1);
                int subCount = s.Chunk->Count - subBase;
                if (subCount > ArchetypeChunk.MaxEntitiesPerChunk) subCount = ArchetypeChunk.MaxEntitiesPerChunk;
                return new EntityStorageInfo(new ArchetypeChunk(s.Chunk, s.Archetype, subBase, subCount), row - subBase);
            }
        }
    }
}
