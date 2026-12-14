using System.Runtime.CompilerServices;

namespace Frent.Native
{
    /// <summary>
    /// The entities of one chunk. A chunk stores only the 4-byte entity index per row; the indexer pairs it with the
    /// version from the world's entity table. Job-callable (pointer arithmetic only). Valid until the next structural change.
    /// </summary>
    public readonly unsafe struct ChunkEntities
    {
        private readonly int* _indices;
        private readonly EntityRecord* _table;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal ChunkEntities(int* indices, EntityRecord* table)
        {
            _indices = indices;
            _table = table;
        }

        /// <summary>The entity in row <paramref name="row"/>. No bounds check.</summary>
        public Entity this[int row]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                int idx = _indices[row];
                return new Entity(idx, _table[idx].Version);
            }
        }

        /// <summary>The raw entity index column (one <c>int</c> per row, 16-byte aligned).</summary>
        public int* Indices => _indices;
    }

    /// <summary>
    /// What a job sees for one chunk: the entity count, the entities and typed column pointers. All members are
    /// job-callable (pointer arithmetic only). Valid until the next structural change.
    /// </summary>
    public unsafe struct ChunkView
    {
        /// <summary>Number of entities in the chunk.</summary>
        public int Count;

        /// <summary>The entities of the chunk (<see cref="Count"/> rows); index with <c>Entities[row]</c>.</summary>
        public ChunkEntities Entities;

        /// <summary>
        /// Index of the thread that runs this chunk, in [0, <see cref="EntityCommandBuffer.ThreadSlotCount"/>), set by the
        /// .NET parallel scheduler (<see cref="NativeQuery.ScheduleParallel{TJob}(TJob)"/>, <see cref="NativeQuery.RunChunks{TJob}"/>);
        /// -1 when unknown (for example a chunk from <see cref="NativeQuery.GetChunk"/>). Pass it to
        /// <see cref="EntityCommandBuffer.ParallelWriter.ForThread"/> to record into a per-thread buffer without atomics.
        /// </summary>
        public int ThreadIndex;

        internal ChunkHeader* _chunk;
        internal ArchetypeData* _archetype;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal ChunkView(ChunkHeader* chunk)
        {
            ArchetypeData* a = chunk->Archetype;
            _chunk = chunk;
            _archetype = a;
            Count = chunk->Count;
            Entities = new ChunkEntities((int*)((byte*)chunk + a->EntityOffset), a->World->Entities);
            ThreadIndex = -1;
        }

        /// <summary>Capacity of the chunk (entities).</summary>
        public readonly int Capacity => _chunk->Capacity;

        /// <summary>The archetype the chunk belongs to.</summary>
        public readonly Archetype Archetype => new Archetype(_archetype);

        /// <summary>Pointer to the column of <paramref name="type"/>, or null when the chunk's archetype does not have it.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly T* GetComponents<T>(ComponentType type) where T : unmanaged
        {
            Checks.Assert(type.Size == 0 || type.Size == sizeof(T), "ComponentType size does not match T.");
            int ti = type.TypeIndex;
            ArchetypeData* a = _archetype;
            if ((uint)ti >= (uint)a->TypeLookupLength) return null;
            int off = a->OffsetByType[ti];
            return off < 0 ? null : (T*)((byte*)_chunk + off);
        }

        /// <summary>Untyped pointer to the column of <paramref name="type"/>, or null when absent.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly void* GetComponentsRaw(ComponentType type)
        {
            int ti = type.TypeIndex;
            ArchetypeData* a = _archetype;
            if ((uint)ti >= (uint)a->TypeLookupLength) return null;
            int off = a->OffsetByType[ti];
            return off < 0 ? null : (byte*)_chunk + off;
        }

        /// <summary>True when the chunk's archetype has <paramref name="type"/>.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool Has(ComponentType type)
        {
            int ti = type.TypeIndex;
            ArchetypeData* a = _archetype;
            return (uint)ti < (uint)a->TypeLookupLength && a->OffsetByType[ti] >= 0;
        }

        /// <summary>The change version of <paramref name="type"/>'s column in this chunk (0 when absent).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly uint GetChangeVersion(ComponentType type)
        {
            int ti = type.TypeIndex;
            ArchetypeData* a = _archetype;
            if ((uint)ti >= (uint)a->TypeLookupLength) return 0;
            int col = a->ColumnByType[ti];
            return col < 0 ? 0 : ((uint*)((byte*)_chunk + ChunkHeader.VersionsOffset))[col];
        }

        /// <summary>
        /// True when <paramref name="type"/>'s column in this chunk was changed after <paramref name="sinceVersion"/>
        /// (wrap-around safe). False when the type is absent.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool DidChange(ComponentType type, uint sinceVersion)
        {
            int ti = type.TypeIndex;
            ArchetypeData* a = _archetype;
            if ((uint)ti >= (uint)a->TypeLookupLength) return false;
            int col = a->ColumnByType[ti];
            if (col < 0) return false;
            uint v = ((uint*)((byte*)_chunk + ChunkHeader.VersionsOffset))[col];
            return (int)(v - sinceVersion) > 0;
        }

        /// <summary>Sets the change version of <paramref name="type"/>'s column in this chunk. No-op when absent.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly void MarkChanged(ComponentType type, uint version)
        {
            int ti = type.TypeIndex;
            ArchetypeData* a = _archetype;
            if ((uint)ti >= (uint)a->TypeLookupLength) return;
            int col = a->ColumnByType[ti];
            if (col >= 0) ((uint*)((byte*)_chunk + ChunkHeader.VersionsOffset))[col] = version;
        }
    }

    /// <summary>A job run once per chunk. Implement on a struct so calls are devirtualized and inlined.</summary>
    public interface IChunkJob
    {
        /// <summary>Processes one chunk. <paramref name="chunkIndexInQuery"/> is stable for a given world state and is a good command-buffer sort key.</summary>
        void Execute(in ChunkView chunk, int chunkIndexInQuery);
    }

    /// <summary>
    /// Handle to an archetype (a unique set of component types). Valid until the world is disposed.
    /// </summary>
    public readonly unsafe struct Archetype : System.IEquatable<Archetype>
    {
        internal readonly ArchetypeData* _data;

        internal Archetype(ArchetypeData* data) => _data = data;

        /// <summary>True when this handle refers to an archetype.</summary>
        public bool IsValid => _data != null;
        /// <summary>Index of the archetype in its world (creation order).</summary>
        public int Index => _data->Index;
        /// <summary>Number of component types, tags included.</summary>
        public int ComponentCount => _data->TypeCount;
        /// <summary>Number of chunks currently owned.</summary>
        public int ChunkCount => _data->ChunkCount;
        /// <summary>Number of entities.</summary>
        public int EntityCount => _data->EntityCount;
        /// <summary>Entities per 16 KiB chunk.</summary>
        public int ChunkCapacity => _data->ChunkCapacity;
        /// <summary>The i-th component type (ascending type index order).</summary>
        public ComponentType GetComponentType(int i) => WorldOps.GetComponentType(_data, i);
        /// <summary>True when the archetype contains <paramref name="type"/>.</summary>
        public bool Has(ComponentType type) => WorldOps.OffsetOf(_data, type.TypeIndex) >= 0;
        /// <summary>The i-th chunk of the archetype.</summary>
        public ChunkView GetChunk(int i)
        {
            Checks.Assert((uint)i < (uint)_data->ChunkCount, "Chunk index out of range.");
            return new ChunkView(_data->Chunks[i]);
        }
        /// <inheritdoc/>
        public bool Equals(Archetype other) => _data == other._data;
        /// <inheritdoc/>
        public override bool Equals(object? obj) => obj is Archetype a && Equals(a);
        /// <inheritdoc/>
        public override int GetHashCode() => ((nint)_data).GetHashCode();
        /// <summary>Reference equality.</summary>
        public static bool operator ==(Archetype a, Archetype b) => a._data == b._data;
        /// <summary>Reference inequality.</summary>
        public static bool operator !=(Archetype a, Archetype b) => a._data != b._data;
    }
}
