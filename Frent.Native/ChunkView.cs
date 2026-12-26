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
    public unsafe partial struct ChunkView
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
        internal QueryData* _query; // the query the chunk came from (enabled-state filter), or null
#if FRENT_SAFETY
        internal ComponentAccess* _safetyAccess; // safety builds: the declared access of the scheduled chunk job, or null
#endif

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal ChunkView(ChunkHeader* chunk)
        {
            ArchetypeData* a = chunk->Archetype;
            _chunk = chunk;
            _archetype = a;
            _query = null;
#if FRENT_SAFETY
            _safetyAccess = null;
#endif
            Count = chunk->Count;
            Entities = new ChunkEntities((int*)((byte*)chunk + a->EntityOffset), a->World->Entities);
            ThreadIndex = -1;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal ChunkView(ChunkHeader* chunk, QueryData* query) : this(chunk) => _query = query;

        /// <summary>Words a buffer passed to <see cref="GetEnabledMask"/> must hold (a chunk has at most 4,096 rows).</summary>
        public const int EnabledMaskWords = EnableOps.MaxMaskWords;

        /// <summary>
        /// Applies the enabled-state filter of the query this chunk came from (enableable components in With, Without,
        /// WithAny and WithDisabled). Returns false when every row passes: then <paramref name="mask"/> is not written and
        /// the job processes rows 0..Count-1 as usual. Returns true when <paramref name="mask"/> (at least
        /// <see cref="EnabledMaskWords"/> ulongs, bit <c>row</c> of word <c>row / 64</c>) holds the rows that pass; iterate
        /// it with <see cref="ChunkEntityEnumerator"/>. A chunk not obtained from a query (or from a query without
        /// enableable types) always returns false. Job-callable.
        /// </summary>
        public readonly bool GetEnabledMask(ulong* mask)
        {
            QueryData* q = _query;
            if (q == null || !WorldOps.HasFilter(q, _archetype)) return false;
            ArchFilter f;
            EnableOps.Resolve(q, _archetype, &f);
            int r = EnableOps.Evaluate(&f, _archetype, _chunk, mask);
            if (r < 0) return false;
            if (r == 0)
                for (int w = 0, n = (Count + 63) >> 6; w < n; w++) mask[w] = 0;
            return true;
        }

        /// <summary>
        /// True when row <paramref name="row"/> has <paramref name="type"/> enabled. True for a present type that is not
        /// enableable; false when the chunk lacks the type. Job-callable.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool IsComponentEnabled(ComponentType type, int row)
        {
            ArchetypeData* a = _archetype;
            int col = WorldOps.ColumnOf(a, type.TypeIndex);
            if (col < 0) return false;
            int s = a->EnableSlot[col];
            return s < 0 || EnableOps.Get(EnableOps.BitsOf(a, _chunk, s), row);
        }

        /// <summary>
        /// Enables or disables an enableable component of row <paramref name="row"/>; bumps the column's change version to
        /// <paramref name="version"/> when the state changes. Atomic per bit, so rows of one chunk may be toggled from
        /// several threads. Throws (constant message) when the type is absent or not enableable. Job-callable.
        /// </summary>
        public readonly void SetComponentEnabled(ComponentType type, int row, bool enabled, uint version)
        {
            ArchetypeData* a = _archetype;
            int col = WorldOps.ColumnOf(a, type.TypeIndex);
            if (col < 0) ThrowAbsent();
            int s = a->EnableSlot[col];
            if (s < 0) ThrowNotEnableable();
#if FRENT_SAFETY
            SafetyChecks.ChunkWrite(_safetyAccess, type.TypeIndex);
#endif
            Checks.Assert((uint)row < (uint)Count, "Row out of range.");
            if (EnableOps.SetAtomic(a, _chunk, s, row, enabled))
                ((uint*)((byte*)_chunk + ChunkHeader.VersionsOffset))[col] = version;
        }

        /// <summary>Number of rows whose <paramref name="type"/> is disabled (0 when absent or not enableable). Job-callable.</summary>
        public readonly int CountDisabled(ComponentType type)
        {
            ArchetypeData* a = _archetype;
            int col = WorldOps.ColumnOf(a, type.TypeIndex);
            if (col < 0 || a->EnableSlot[col] < 0) return 0;
            return EnableOps.Counts(a, _chunk)[a->EnableSlot[col]];
        }

        /// <summary>
        /// The raw enable bitset of <paramref name="type"/> (bit set = enabled; bits past <see cref="Count"/> are undefined),
        /// or null when absent or not enableable. Read-only use: writing it directly breaks the chunk's disabled count.
        /// </summary>
        public readonly ulong* GetEnableBits(ComponentType type)
        {
            ArchetypeData* a = _archetype;
            int col = WorldOps.ColumnOf(a, type.TypeIndex);
            if (col < 0 || a->EnableSlot[col] < 0) return null;
            return EnableOps.BitsOf(a, _chunk, a->EnableSlot[col]);
        }

        /// <summary>The dynamic buffers of <paramref name="type"/> in this chunk (not created when absent). Job-callable.</summary>
        public readonly BufferAccessor<T> GetBufferAccessor<T>(ComponentType type) where T : unmanaged
        {
            Checks.Assert(type.IsBuffer && type.BufferElementSize == sizeof(T), "ComponentType is not a buffer of T.");
#if FRENT_SAFETY
            SafetyChecks.ChunkRead(_safetyAccess, type.TypeIndex);
#endif
            ArchetypeData* a = _archetype;
            int col = WorldOps.ColumnOf(a, type.TypeIndex);
            if (col < 0) return default;
            return new BufferAccessor<T>((byte*)_chunk + a->Offsets[col], a->World, a->Sizes[col], Count);
        }

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowAbsent() => throw new System.InvalidOperationException("The chunk lacks the component type.");

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowNotEnableable() => throw new System.InvalidOperationException("The component type is not enableable (IEnableableComponent).");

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
#if FRENT_SAFETY
            SafetyChecks.ChunkRead(_safetyAccess, ti);
#endif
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
#if FRENT_SAFETY
            SafetyChecks.ChunkRead(_safetyAccess, ti);
#endif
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

        /// <summary>The order version of this chunk (bumped on structural changes).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly uint GetOrderVersion() => _chunk->OrderVersion;

        /// <summary>True when this chunk's order version is newer than <paramref name="sinceVersion"/>.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool DidOrderChange(uint sinceVersion) => (int)(_chunk->OrderVersion - sinceVersion) > 0;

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
#if FRENT_SAFETY
            SafetyChecks.ChunkWrite(_safetyAccess, ti);
#endif
            ArchetypeData* a = _archetype;
            if ((uint)ti >= (uint)a->TypeLookupLength) return;
            int col = a->ColumnByType[ti];
            if (col >= 0) ((uint*)((byte*)_chunk + ChunkHeader.VersionsOffset))[col] = version;
        }
    }

    /// <summary>
    /// Walks the rows of a chunk that pass the query's enabled-state filter (see <see cref="ChunkView.GetEnabledMask"/>).
    /// Job-callable.
    /// <code>
    /// ulong* mask = stackalloc ulong[ChunkView.EnabledMaskWords];
    /// var rows = new ChunkEntityEnumerator(chunk.GetEnabledMask(mask), mask, chunk.Count);
    /// while (rows.NextEntityIndex(out int i)) { ... }
    /// </code>
    /// </summary>
    public unsafe struct ChunkEntityEnumerator
    {
        private readonly ulong* _mask;
        private readonly int _count;
        private readonly bool _useMask;
        private int _pos;
        private int _runEnd;

        /// <summary>Starts before the first row. When <paramref name="useEnabledMask"/> is false every row is visited.</summary>
        public ChunkEntityEnumerator(bool useEnabledMask, ulong* enabledMask, int chunkEntityCount)
        {
            _mask = enabledMask;
            _count = chunkEntityCount;
            _useMask = useEnabledMask;
            _pos = 0;
            _runEnd = 0;
        }

        /// <summary>The next row that passes; false when done.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool NextEntityIndex(out int index)
        {
            if (_pos < _runEnd)
            {
                index = _pos++;
                return true;
            }
            if (!NextRun(out int start, out int end))
            {
                index = -1;
                return false;
            }
            index = start;
            _pos = start + 1;
            _runEnd = end;
            return true;
        }

        /// <summary>The next run of consecutive rows that pass, [<paramref name="start"/>, <paramref name="end"/>); false when done.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool NextRun(out int start, out int end)
        {
            if (_pos < _runEnd)
            {
                start = _pos;
                end = _runEnd;
                _pos = _runEnd;
                return true;
            }
            if (!_useMask)
            {
                start = _pos;
                end = _count;
                _pos = _runEnd = _count;
                return start < end;
            }
            int p = _pos;
            bool ok = EnableOps.NextRun(_mask, ref p, _count, out start, out end);
            _pos = _runEnd = p;
            return ok;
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
