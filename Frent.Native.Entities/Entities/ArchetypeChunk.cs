using System;
using System.Runtime.CompilerServices;
using Frent.Native;
using Unity.Burst.Intrinsics;
using Unity.Collections;

namespace Unity.Entities
{
    public readonly unsafe struct ArchetypeChunk
    {
        public const int MaxEntitiesPerChunk = 128;

        internal readonly ChunkHeader* _chunk;
        internal readonly ArchetypeData* _archetype;
        internal readonly int _baseRow;
        internal readonly int _count;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal ArchetypeChunk(ChunkHeader* chunk, ArchetypeData* archetype, int baseRow, int count)
        {
            _chunk = chunk;
            _archetype = archetype;
            _baseRow = baseRow;
            _count = count;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal ArchetypeChunk(ChunkHeader* chunk, int baseRow, int count)
        {
            _chunk = chunk;
            _archetype = chunk == null ? null : chunk->Archetype;
            _baseRow = baseRow;
            _count = count;
        }

        public static ArchetypeChunk Null => default;
        public int Count => _count;
        public int Capacity => _archetype == null ? 0 : (_archetype->ChunkCapacity > MaxEntitiesPerChunk ? MaxEntitiesPerChunk : _archetype->ChunkCapacity);
        public bool Full => _count == Capacity;
        public EntityArchetype Archetype => new EntityArchetype(new Frent.Native.Archetype(_archetype));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Has<T>(ref ComponentTypeHandle<T> typeHandle) where T : unmanaged
            => typeHandle.ResolveColumn(_archetype) >= 0;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Has<T>(ref BufferTypeHandle<T> typeHandle) where T : unmanaged, IBufferElementData
        {
            typeHandle.EnsureCached(_archetype);
            return typeHandle.LastCol >= 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Has<T>(SharedComponentTypeHandle<T> typeHandle) where T : unmanaged, ISharedComponentData
            => WorldOps.ColumnOf(_archetype, typeHandle.NativeType.TypeIndex) >= 0;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Has(ref DynamicComponentTypeHandle typeHandle)
            => WorldOps.ColumnOf(_archetype, typeHandle.NativeType.TypeIndex) >= 0;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void* GetRequiredComponentDataPtrRO<T>(ref ComponentTypeHandle<T> typeHandle) where T : unmanaged
        {
            int off = typeHandle.ResolveOffset(_archetype);
            if (off < 0) ThrowMissing();
            return (T*)((byte*)_chunk + off) + _baseRow;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void* GetRequiredComponentDataPtrRW<T>(ref ComponentTypeHandle<T> typeHandle) where T : unmanaged
        {
            typeHandle.EnsureCached(_archetype);
            int col = typeHandle.LastCol;
            if (col < 0) ThrowMissing();
            ((uint*)((byte*)_chunk + ChunkHeader.VersionsOffset))[col] = typeHandle.GlobalVersion;
            return (T*)((byte*)_chunk + typeHandle.LastOffset) + _baseRow;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public T* GetComponentDataPtrRO<T>(ref ComponentTypeHandle<T> typeHandle) where T : unmanaged
        {
            int off = typeHandle.ResolveOffset(_archetype);
            return off < 0 ? null : (T*)((byte*)_chunk + off) + _baseRow;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public T* GetComponentDataPtrRW<T>(ref ComponentTypeHandle<T> typeHandle) where T : unmanaged
        {
            typeHandle.EnsureCached(_archetype);
            int col = typeHandle.LastCol;
            if (col < 0) return null;
            ((uint*)((byte*)_chunk + ChunkHeader.VersionsOffset))[col] = typeHandle.GlobalVersion;
            return (T*)((byte*)_chunk + typeHandle.LastOffset) + _baseRow;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public NativeArray<T> GetNativeArray<T>(ref ComponentTypeHandle<T> typeHandle) where T : unmanaged
        {
            typeHandle.EnsureCached(_archetype);
            int col = typeHandle.LastCol;
            if (col < 0) return default;
            if (typeHandle.ReadOnlyFlag == 0)
                ((uint*)((byte*)_chunk + ChunkHeader.VersionsOffset))[col] = typeHandle.GlobalVersion;
            T* ptr = (T*)((byte*)_chunk + typeHandle.LastOffset) + _baseRow;
            return new NativeArray<T>(ptr, _count, Allocator.None);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Entity* GetEntityDataPtrRO(EntityTypeHandle entityTypeHandle)
        {
            WorldRuntime* rt = entityTypeHandle.Runtime;
            int slot = NativeJobs.CurrentThreadIndex;
            if ((uint)slot >= (uint)WorldRuntime.EntityScratchSlots) slot = 0;
            Entity* dst = rt->EntityScratch + slot * MaxEntitiesPerChunk;
            int* indices = (int*)((byte*)_chunk + _archetype->EntityOffset) + _baseRow;
            EntityRecord* table = _archetype->World->Entities;
            int count = _count;
            for (int i = 0; i < count; i++)
            {
                int idx = indices[i];
                dst[i] = new Entity(idx, table[idx].Version);
            }
            return dst;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public NativeArray<Entity> GetNativeArray(EntityTypeHandle entityTypeHandle)
            => new NativeArray<Entity>(GetEntityDataPtrRO(entityTypeHandle), _count, Allocator.None);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public BufferAccessor<T> GetBufferAccessorRO<T>(ref BufferTypeHandle<T> typeHandle) where T : unmanaged, IBufferElementData
        {
            typeHandle.EnsureCached(_archetype);
            if (typeHandle.LastCol < 0) return default;
            byte* p = (byte*)_chunk + typeHandle.LastOffset + (long)_baseRow * typeHandle.LastStride;
            return new BufferAccessor<T>(p, _archetype->World, typeHandle.LastStride, _count);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public BufferAccessor<T> GetBufferAccessorRW<T>(ref BufferTypeHandle<T> typeHandle) where T : unmanaged, IBufferElementData
        {
            typeHandle.EnsureCached(_archetype);
            int col = typeHandle.LastCol;
            if (col < 0) return default;
            ((uint*)((byte*)_chunk + ChunkHeader.VersionsOffset))[col] = typeHandle.GlobalVersion;
            byte* p = (byte*)_chunk + typeHandle.LastOffset + (long)_baseRow * typeHandle.LastStride;
            return new BufferAccessor<T>(p, _archetype->World, typeHandle.LastStride, _count);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public BufferAccessor<T> GetBufferAccessor<T>(ref BufferTypeHandle<T> typeHandle) where T : unmanaged, IBufferElementData
            => typeHandle.ReadOnlyFlag != 0 ? GetBufferAccessorRO(ref typeHandle) : GetBufferAccessorRW(ref typeHandle);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public T GetSharedComponent<T>(SharedComponentTypeHandle<T> typeHandle) where T : unmanaged, ISharedComponentData
        {
            int col = WorldOps.ColumnOf(_archetype, typeHandle.NativeType.TypeIndex);
            if (col < 0) return default;
            int valIdx = _archetype->SharedValues[col];
            return *(T*)SharedOps.ValuePtr(_archetype->World, typeHandle.NativeType.TypeIndex, valIdx);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public EnabledMask GetEnabledMask<T>(ref ComponentTypeHandle<T> typeHandle) where T : unmanaged, IEnableableComponent
        {
            typeHandle.EnsureCached(_archetype);
            int slot = typeHandle.LastEnableSlot;
            if (slot < 0) return default;
            ulong* words = EnableOps.BitsOf(_archetype, _chunk, slot);
            int* disabled = EnableOps.Counts(_archetype, _chunk) + slot;
            uint* verPtr = typeHandle.ReadOnlyFlag == 0 ? (uint*)((byte*)_chunk + ChunkHeader.VersionsOffset) + typeHandle.LastCol : null;
            return new EnabledMask(words, disabled, verPtr, typeHandle.GlobalVersion, _baseRow);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public EnabledMask GetEnabledMask<T>(ref BufferTypeHandle<T> typeHandle) where T : unmanaged, IBufferElementData, IEnableableComponent
        {
            typeHandle.EnsureCached(_archetype);
            int slot = typeHandle.LastEnableSlot;
            if (slot < 0) return default;
            ulong* words = EnableOps.BitsOf(_archetype, _chunk, slot);
            int* disabled = EnableOps.Counts(_archetype, _chunk) + slot;
            uint* verPtr = typeHandle.ReadOnlyFlag == 0 ? (uint*)((byte*)_chunk + ChunkHeader.VersionsOffset) + typeHandle.LastCol : null;
            return new EnabledMask(words, disabled, verPtr, typeHandle.GlobalVersion, _baseRow);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool IsComponentEnabled<T>(ref ComponentTypeHandle<T> typeHandle, int indexInChunk) where T : unmanaged, IEnableableComponent
        {
            typeHandle.EnsureCached(_archetype);
            int slot = typeHandle.LastEnableSlot;
            return slot < 0 || EnableOps.Get(EnableOps.BitsOf(_archetype, _chunk, slot), _baseRow + indexInChunk);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void SetComponentEnabled<T>(ref ComponentTypeHandle<T> typeHandle, int indexInChunk, bool value) where T : unmanaged, IEnableableComponent
        {
            typeHandle.EnsureCached(_archetype);
            int slot = typeHandle.LastEnableSlot;
            if (slot < 0) ThrowMissing();
            if (EnableOps.SetAtomic(_archetype, _chunk, slot, _baseRow + indexInChunk, value))
                ((uint*)((byte*)_chunk + ChunkHeader.VersionsOffset))[typeHandle.LastCol] = typeHandle.GlobalVersion;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool IsComponentEnabled(ref DynamicComponentTypeHandle typeHandle, int indexInChunk)
        {
            int col = WorldOps.ColumnOf(_archetype, typeHandle.NativeType.TypeIndex);
            if (col < 0) return false;
            int slot = _archetype->EnableSlot[col];
            return slot < 0 || EnableOps.Get(EnableOps.BitsOf(_archetype, _chunk, slot), _baseRow + indexInChunk);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void SetComponentEnabled(ref DynamicComponentTypeHandle typeHandle, int indexInChunk, bool value)
        {
            int col = WorldOps.ColumnOf(_archetype, typeHandle.NativeType.TypeIndex);
            if (col < 0) ThrowMissing();
            int slot = _archetype->EnableSlot[col];
            if (slot < 0) ThrowMissing();
            if (EnableOps.SetAtomic(_archetype, _chunk, slot, _baseRow + indexInChunk, value))
                ((uint*)((byte*)_chunk + ChunkHeader.VersionsOffset))[col] = typeHandle.GlobalVersion;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public v128 GetEnableableBits<T>(ref ComponentTypeHandle<T> typeHandle) where T : unmanaged, IEnableableComponent
        {
            typeHandle.EnsureCached(_archetype);
            int slot = typeHandle.LastEnableSlot;
            if (slot < 0) return new v128(ulong.MaxValue, ulong.MaxValue);
            ulong* words = EnableOps.BitsOf(_archetype, _chunk, slot);
            return ReadEnableBits(words, _baseRow, _count);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public v128 GetEnableableBits(ref DynamicComponentTypeHandle typeHandle)
        {
            int col = WorldOps.ColumnOf(_archetype, typeHandle.NativeType.TypeIndex);
            if (col < 0) return default;
            int slot = _archetype->EnableSlot[col];
            if (slot < 0) return new v128(ulong.MaxValue, ulong.MaxValue);
            ulong* words = EnableOps.BitsOf(_archetype, _chunk, slot);
            return ReadEnableBits(words, _baseRow, _count);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static v128 ReadEnableBits(ulong* words, int baseRow, int count)
        {
            int w0 = baseRow >> 6;
            int shift = baseRow & 63;
            ulong lo = shift == 0 ? words[w0] : ((words[w0] >> shift) | (words[w0 + 1] << (64 - shift)));
            ulong hi = 0UL;
            if (count > 64)
            {
                int w1 = w0 + 1;
                hi = shift == 0 ? words[w1] : ((words[w1] >> shift) | (words[w1 + 1] << (64 - shift)));
            }
            return new v128(lo, hi);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public uint GetChangeVersion<T>(ref ComponentTypeHandle<T> typeHandle) where T : unmanaged
        {
            int col = typeHandle.ResolveColumn(_archetype);
            return col < 0 ? 0u : ((uint*)((byte*)_chunk + ChunkHeader.VersionsOffset))[col];
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool DidChange<T>(ref ComponentTypeHandle<T> typeHandle, uint version) where T : unmanaged
        {
            int col = typeHandle.ResolveColumn(_archetype);
            return col >= 0 && (int)(((uint*)((byte*)_chunk + ChunkHeader.VersionsOffset))[col] - version) > 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public uint GetChangeVersion<T>(ref BufferTypeHandle<T> typeHandle) where T : unmanaged, IBufferElementData
        {
            typeHandle.EnsureCached(_archetype);
            int col = typeHandle.LastCol;
            return col < 0 ? 0u : ((uint*)((byte*)_chunk + ChunkHeader.VersionsOffset))[col];
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool DidChange<T>(ref BufferTypeHandle<T> typeHandle, uint version) where T : unmanaged, IBufferElementData
        {
            typeHandle.EnsureCached(_archetype);
            int col = typeHandle.LastCol;
            return col >= 0 && (int)(((uint*)((byte*)_chunk + ChunkHeader.VersionsOffset))[col] - version) > 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public uint GetOrderVersion() => _chunk->OrderVersion;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool DidOrderChange(uint version) => (int)(_chunk->OrderVersion - version) > 0;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool HasChunkComponent<T>(ref ComponentTypeHandle<T> typeHandle) where T : unmanaged, IComponentData
            => typeHandle.ResolveColumn(_archetype) >= 0;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public T GetChunkComponentData<T>(ref ComponentTypeHandle<T> typeHandle) where T : unmanaged, IComponentData
        {
            int off = typeHandle.ResolveOffset(_archetype);
            if (off < 0) ThrowMissing();
            return *(T*)((byte*)_chunk + off);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ref T GetChunkComponentDataRW<T>(ref ComponentTypeHandle<T> typeHandle) where T : unmanaged, IComponentData
        {
            typeHandle.EnsureCached(_archetype);
            int col = typeHandle.LastCol;
            if (col < 0) ThrowMissing();
            ((uint*)((byte*)_chunk + ChunkHeader.VersionsOffset))[col] = typeHandle.GlobalVersion;
            return ref *(T*)((byte*)_chunk + typeHandle.LastOffset);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void SetChunkComponentData<T>(ref ComponentTypeHandle<T> typeHandle, T value) where T : unmanaged, IComponentData
        {
            typeHandle.EnsureCached(_archetype);
            int col = typeHandle.LastCol;
            if (col < 0) ThrowMissing();
            *(T*)((byte*)_chunk + typeHandle.LastOffset) = value;
            ((uint*)((byte*)_chunk + ChunkHeader.VersionsOffset))[col] = typeHandle.GlobalVersion;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void MarkChanged<T>(ref ComponentTypeHandle<T> typeHandle) where T : unmanaged
        {
            int col = typeHandle.ResolveColumn(_archetype);
            if (col >= 0) ((uint*)((byte*)_chunk + ChunkHeader.VersionsOffset))[col] = typeHandle.GlobalVersion;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public NativeArray<T> GetDynamicComponentDataArrayReinterpret<T>(ref DynamicComponentTypeHandle typeHandle, int expectedTypeSize) where T : struct
        {
            int col = WorldOps.ColumnOf(_archetype, typeHandle.NativeType.TypeIndex);
            if (col < 0) return default;
            if (typeHandle.ReadOnlyFlag == 0)
                ((uint*)((byte*)_chunk + ChunkHeader.VersionsOffset))[col] = typeHandle.GlobalVersion;
            int stride = _archetype->Sizes[col];
            byte* ptr = (byte*)_chunk + _archetype->Offsets[col] + (long)_baseRow * stride;
            int elemCount = (int)((long)_count * stride / expectedTypeSize);
            return new NativeArray<T>(ptr, elemCount, Allocator.None);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void* GetDynamicComponentDataPtrRO(ref DynamicComponentTypeHandle typeHandle)
        {
            int col = WorldOps.ColumnOf(_archetype, typeHandle.NativeType.TypeIndex);
            if (col < 0) return null;
            return (byte*)_chunk + _archetype->Offsets[col] + (long)_baseRow * _archetype->Sizes[col];
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void* GetDynamicComponentDataPtrRW(ref DynamicComponentTypeHandle typeHandle)
        {
            int col = WorldOps.ColumnOf(_archetype, typeHandle.NativeType.TypeIndex);
            if (col < 0) return null;
            ((uint*)((byte*)_chunk + ChunkHeader.VersionsOffset))[col] = typeHandle.GlobalVersion;
            return (byte*)_chunk + _archetype->Offsets[col] + (long)_baseRow * _archetype->Sizes[col];
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public LowLevel.Unsafe.UnsafeUntypedBufferAccessor GetUntypedBufferAccessor(ref DynamicComponentTypeHandle typeHandle)
        {
            int col = WorldOps.ColumnOf(_archetype, typeHandle.NativeType.TypeIndex);
            if (col < 0) return default;
            if (typeHandle.ReadOnlyFlag == 0)
                ((uint*)((byte*)_chunk + ChunkHeader.VersionsOffset))[col] = typeHandle.GlobalVersion;
            int stride = _archetype->Sizes[col];
            int elemSize = typeHandle.NativeType.BufferElementSize;
            byte* ptr = (byte*)_chunk + _archetype->Offsets[col] + (long)_baseRow * stride;
            return new LowLevel.Unsafe.UnsafeUntypedBufferAccessor(ptr, _archetype->World, stride, elemSize, _count);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public EnabledMask GetEnabledMask(ref DynamicComponentTypeHandle typeHandle)
        {
            int col = WorldOps.ColumnOf(_archetype, typeHandle.NativeType.TypeIndex);
            if (col < 0) return default;
            int slot = _archetype->EnableSlot[col];
            if (slot < 0) return default;
            ulong* words = EnableOps.BitsOf(_archetype, _chunk, slot);
            int* disabled = EnableOps.Counts(_archetype, _chunk) + slot;
            uint* verPtr = typeHandle.ReadOnlyFlag == 0 ? (uint*)((byte*)_chunk + ChunkHeader.VersionsOffset) + col : null;
            return new EnabledMask(words, disabled, verPtr, typeHandle.GlobalVersion, _baseRow);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public uint GetChangeVersion(ref DynamicComponentTypeHandle typeHandle)
        {
            int col = WorldOps.ColumnOf(_archetype, typeHandle.NativeType.TypeIndex);
            return col < 0 ? 0u : ((uint*)((byte*)_chunk + ChunkHeader.VersionsOffset))[col];
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool DidChange(ref DynamicComponentTypeHandle typeHandle, uint version)
        {
            int col = WorldOps.ColumnOf(_archetype, typeHandle.NativeType.TypeIndex);
            return col >= 0 && (int)(((uint*)((byte*)_chunk + ChunkHeader.VersionsOffset))[col] - version) > 0;
        }

        public bool Equals(ArchetypeChunk other) => _chunk == other._chunk && _baseRow == other._baseRow && _count == other._count;
        public override bool Equals(object? obj) => obj is ArchetypeChunk o && Equals(o);
        public override int GetHashCode() => HashCode.Combine((nint)_chunk, _baseRow, _count);
        public static bool operator ==(ArchetypeChunk a, ArchetypeChunk b) => a.Equals(b);
        public static bool operator !=(ArchetypeChunk a, ArchetypeChunk b) => !a.Equals(b);

        private static void ThrowMissing() => throw new InvalidOperationException("Chunk lacks component type.");
    }
}
