using System.Runtime.InteropServices;

namespace Frent.Native
{
    /// <summary>
    /// One 8-byte slot of the world's entity table: a packed 4-byte location (chunk id in the high
    /// <see cref="WorldOps.ChunkIdBits"/> bits, row in the low <see cref="WorldOps.RowBits"/> bits) and the slot's version.
    /// Free: Version = minus the version the next occupant gets (always negative, so a single compare with a handle's
    /// positive version checks liveness); Location is stale. Free slot indices live on the world's free stack.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct EntityRecord
    {
        public uint Location;
        public int Version;

        public readonly int ChunkId
        {
            [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
            get => (int)(Location >> WorldOps.RowBits);
        }

        public readonly int Row
        {
            [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
            get => (int)(Location & WorldOps.RowMask);
        }
    }

    /// <summary>Entry of the world's chunk table, indexed by chunk id (16 bytes, so random access needs no chunk header load).</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct ChunkSlot
    {
        public ChunkHeader* Chunk;
        public ArchetypeData* Archetype; // null while the chunk sits in the free pool
    }

    /// <summary>
    /// The first 40 bytes of every 16 KiB chunk (chunks are 64-byte aligned). Followed by uint change versions (one per
    /// archetype column, the region rounded up to 16 slots so adding or removing a tag keeps the layout), then the chunk
    /// component values, the entity index column (4 bytes per row; the version lives in the world's entity table), then
    /// one struct-of-arrays column per non-tag component. The first six version slots share the header's cache line, so
    /// relabelling a chunk (a tag added or removed by query) or iterating it touches one line of metadata, not two.
    /// </summary>
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    internal unsafe struct ChunkHeader
    {
        [FieldOffset(0)] public ArchetypeData* Archetype;
        [FieldOffset(8)] public ChunkHeader* NextFree;
        [FieldOffset(16)] public int Count;
        [FieldOffset(20)] public int Capacity;
        [FieldOffset(24)] public int ChunkId;
        [FieldOffset(28)] public int IndexInArchetype;
        [FieldOffset(32)] public int SlabIndex;
        [FieldOffset(36)] public uint OrderVersion;

        public const int Size = 40;
        public const int VersionsOffset = 40; // = Size: versions start in the header's cache line
    }

    /// <summary>
    /// Archetype metadata, allocated as one native block together with its fixed-size arrays.
    /// Columns are ordered by ascending type index.
    /// </summary>
    internal unsafe struct ArchetypeData
    {
        public int Index;
        public int TypeCount;
        public int DataColumnCount;      // columns with size > 0
        public int ChunkCapacity;
        public int EntityOffset;         // offset of the entity index column (int per row) in a chunk
        public int TypeLookupLength;     // length of OffsetByType / ColumnByType
        public int MaskWords;
        public int Hash;
        public int NextSameHash;         // archetype index chained under the same hash, -1 = end
        public int EntityCount;
        public int ChunkCount;
        public int ChunkListCapacity;
        public int BlockBytes;           // size of this allocation
        public int DenseEdgeLength;      // length of AddEdgesDense / RemoveEdgesDense
        public WorldData* World;

        // enableable components: per chunk, at EnableOffset, int DisabledCount[EnableableCount] (padded to 8 bytes), then
        // at EnableBitsOffset one bitset of EnableWords ulongs per enableable column (bit set = enabled). Bits of rows
        // >= Count are undefined; the disabled counts cover rows < Count only.
        public int EnableableCount;
        public int EnableOffset;
        public int EnableBitsOffset;
        public int EnableWords;
        public int BufferCount;          // dynamic buffer columns

        // shared and chunk components
        public int SharedCount;          // shared component columns (values in SharedValues)
        public int ChunkColumnCount;     // chunk component columns
        public int ChunkDataOffset;      // per-chunk value region of the chunk components, right after the version slots
        public int ChunkDataBytes;       // size of that region (0 = none)

        public int* Types;               // [TypeCount] sorted type indices
        public int* Sizes;               // [TypeCount]
        public int* Aligns;              // [TypeCount]
        public int* Offsets;             // [TypeCount] column offset in chunk (tags: EntityOffset)
        public int* Infos;               // [TypeCount] ComponentType info (kind flags | buffer element size << 8)
        public int* EnableSlot;          // [TypeCount] index of the column's enable bitset, -1 = not enableable
        public int* SharedValues;        // [TypeCount] shared value index of shared columns, -1 for other columns
        public int* DataColumns;         // [DataColumnCount] column indices with size > 0
        public int* EnableColumns;       // [EnableableCount] column indices of enableable types
        public int* BufferColumns;       // [BufferCount] column indices of dynamic buffers
        public int* OffsetByType;        // [TypeLookupLength] -1 = absent
        public int* ColumnByType;        // [TypeLookupLength] -1 = absent
        public ulong* Mask;              // [MaskWords]

        public ChunkHeader** Chunks;     // all chunks; every chunk but the last is full
        public ArchetypeEdge** AddEdgesDense;    // [DenseEdgeLength] by type index, null = not built yet (O(1))
        public ArchetypeEdge** RemoveEdgesDense; // [DenseEdgeLength]
        public IntMap AddEdges;          // fallback for type index >= DenseEdgeLength: type index -> ArchetypeEdge*
        public IntMap RemoveEdges;       // fallback: type index -> ArchetypeEdge*

        // cleanup components (computed at creation, main thread)
        public int CleanupCount;         // number of ICleanupComponent types
        public int HasCleanupTag;        // 1 when CleanupEntity is one of the types (destroyed, cleanup pending)
        public int IsCleanupEmpty;       // 1 when CleanupEntity is the only type: an entity landing here is freed
        public ArchetypeEdge* CleanupEdge; // lazily built edge to (cleanup types + CleanupEntity), null = not built
        public IntMap SharedEdges;       // (value index << 16 | type index) -> ArchetypeEdge* to this archetype with that shared value
    }

    /// <summary>A block of contiguous chunks. Chunks are carved from slabs and never freed individually.</summary>
    internal unsafe struct ChunkSlab
    {
        public byte* Ptr;            // null once released by TrimFreeChunks
        public int ChunkCapacity;
        public int Carved;
        public long Bytes;
        public int Align;
    }

    /// <summary>
    /// A cached structural-change edge src -> dst with the column copy plan for the data columns both archetypes share.
    /// Followed in memory by <see cref="Count"/> <see cref="ColumnCopy"/> entries.
    /// </summary>
    internal unsafe struct ArchetypeEdge
    {
        public ArchetypeData* Dst;
        public int Count;
        public int Bytes;
        public ColumnCopy* Copies;
        public int SameLayout;           // 1 when src and dst chunks are byte-identical (tag add/remove): bulk relabel
        public int NewOffset;            // dst column offset of the data column src lacks (add edge), -1 = none
        public int NewSize;
    }

    internal struct ColumnCopy
    {
        public int DstOffset;
        public int SrcOffset;
        public int Size;
    }

    internal unsafe struct QueryData
    {
        public QueryDesc Desc;           // normalized (sorted, unique)
        public int MaskWords;
        public int HasAny;
        public int FilterCount;          // enabled-state constraints (0 = the query never looks at enable bits)
        public int HasEnableableAny;     // the Any list holds an enableable type (rows need at least one of them enabled)
        public fixed int FilterType[EnableOps.MaxFilters];
        public fixed byte FilterKind[EnableOps.MaxFilters]; // EnableOps.KindEnabled / KindDisabled
        public int ChangeCount;          // change-filter types (0 = no change filter)
        public int OrderFilter;
        public fixed int ChangeType[QueryDesc.MaxTypes];
        public ulong* All;
        public ulong* None;
        public ulong* Any;
        public int BlockBytes;

        public ArchetypeData** Matches;
        public int MatchCount;
        public int MatchCapacity;
        public int ArchetypesSeen;

        public ChunkHeader** FlatChunks;
        public int FlatCount;
        public int FlatCapacity;
        public long FlatStructureVersion;

        // shared component value filters (SharedOps): a filtered query is a variant owned by its unfiltered base query
        public QueryData* FilterBase;    // the unfiltered query of a variant, null for a base query
        public IntMap FilterVariants;    // base only: hash of the filters -> first variant with that hash (QueryData*)
        public QueryData* NextVariant;   // next variant under the same hash
        public SharedFilterBinding* FilterBindings; // variant only: one per filter (value bytes kept), in filter order
        public long FilterBindingBytes;
    }

    internal unsafe struct WorldData
    {
        public NativeAllocator Allocator;

        // entity table
        public EntityRecord* Entities;
        public int EntityCapacity;
        public int EntityHighWater;
        public int* FreeStack;           // indices of free slots; popped from the end
        public int FreeCount;
        public int FreeStackCapacity;
        public int EntityCount;
        public int HostJobs;             // 1 while jobs of the host engine may run (HostJobSystem); in the first cache line, read by every component access

        // chunk table + free pool
        public ChunkSlot* ChunkTable;
        public int ChunkTableCount;
        public int ChunkTableCapacity;
        public ChunkHeader* FreeChunks;
        public int FreeChunkCount;
        public ChunkSlab* Slabs;
        public int SlabCount;
        public int SlabCapacity;
        public int CarvedChunkCount;
        public int* FreeChunkIds;
        public int FreeChunkIdCount;
        public int FreeChunkIdCapacity;

        // archetypes
        public ArchetypeData** Archetypes;
        public int ArchetypeCount;
        public int ArchetypeCapacity;
        public IntMap ArchetypeByHash;   // hash -> first archetype index
        public int CleanupEntityType;    // type index of CleanupEntity (copied at creation so playback reads no statics)

        // queries
        public QueryData** Queries;
        public int QueryCount;
        public int QueryCapacity;

        public uint GlobalVersion;
        public long StructureVersion;    // bumped when any archetype's chunk list changes or an archetype is created
        public int* ComponentOrderVersions;
        public int ComponentOrderCapacity;

        // shared component values: type index -> SharedTypeStore* (see SharedOps)
        public IntMap SharedStores;
        // prefabs (Internal/PrefabOps.cs): type indices captured at world creation, lazily built instantiate plans
        public int PrefabTypeIndex;      // Prefab tag: excluded by queries unless asked for
        public int DisabledTypeIndex;
        public int LinkedGroupTypeIndex; // LinkedEntityGroup buffer: instantiated and destroyed with its root
        public int CapChunkComponentCapacity;
        public WorldExtras* Extras;      // instantiate plans and singleton queries; null until first used

        // direct-mapped cache for CreateEntity<T1..T4>: packed type indices -> archetype
        public const int CreateCacheSize = 64;
        public fixed ulong CreateCacheKey[CreateCacheSize];
        public fixed long CreateCacheArch[CreateCacheSize];

        public JobTracker* Jobs;         // job dependency tracker, created by the first scheduled job (null = none)
        public void* HostState;          // what the host engine keeps with the world (HostJobSystem.GetState)

        // shared values interned by command buffer playback that may end up unused: (type index, value index) pairs,
        // released at the end of the playback when no archetype holds them (SharedOps.SweepFresh)
        public int* SharedFresh;
        public int SharedFreshCount;
        public int SharedFreshCapacity;
#if FRENT_SAFETY
        public SafetyCounters* Safety;   // job safety: uncompleted jobs per type (Internal/JobSafety.cs), null = none yet
#endif
    }

    /// <summary>
    /// Interned values of one shared component type in one world. Index 0 is always the all-zero (default) value and is
    /// never released. Values are compared and hashed bytewise and reference counted: <see cref="RefCounts"/> counts the
    /// non-empty archetypes that hold the value (one per archetype, taken when its first chunk opens and dropped when its
    /// last chunk closes), <see cref="Pins"/> the explicit <c>InternSharedValue</c> references. A value with neither is
    /// released: its slot goes to the free chain and is reused by the next new value (archetypes, edges and filtered query
    /// variants keyed by the index then mean the new value; variants are rebound by value, see SharedOps). Written only by
    /// main-thread structural changes; jobs read <see cref="Values"/> without locks (a value held by a chunk is never
    /// released while the chunk exists).
    /// </summary>
    internal unsafe struct SharedTypeStore
    {
        public int TypeIndex;
        public int ValueSize;            // ComponentType.ElementSize (0 for an empty struct: only index 0 exists)
        public int Stride;               // ValueSize rounded up to 8 (at least 8)
        public int Count;
        public int Capacity;
        public byte* Values;             // [Capacity * Stride], 16-byte aligned
        public int* Hashes;              // [Capacity] hash of each value
        public int* NextSameHash;        // [Capacity] chain, -1 = end
        public IntMap ByHash;            // hash -> first value index with that hash (live values only)
        public int* RefCounts;           // [Capacity] non-empty archetypes holding the value; -1 = free slot
        public int* Pins;                // [Capacity] InternSharedValue references
        public int* Gens;                // [Capacity] bumped each time the slot is released
        public int FreeHead;             // first free slot (chained through NextSameHash), -1 = none
        public int Live;                 // live values, index 0 included
        public IntMap Watch;             // value hash -> first SharedFilterBinding* of a filtered query variant on such a value
        public byte* FieldMask;          // [ValueSize] 1 = field byte, 0 = padding; null when the type has no padding
        public byte* Scratch;            // [ValueSize] a value with its padding cleared (FieldMask != null only); main thread
    }

    /// <summary>
    /// One shared value filter of a filtered query variant: the filtered value's bytes (kept, so the variant follows the
    /// value when it is released and interned again under another index) and the link into its store's watch chain.
    /// </summary>
    internal unsafe struct SharedFilterBinding
    {
        public QueryData* Query;
        public SharedFilterBinding* NextWatch; // next binding watching a value with the same hash
        public byte* Value;                    // ValueSize bytes
        public int TypeIndex;
        public int Slot;                       // filter position in Query->Desc (normalized order)
        public int Hash;                       // value hash (SharedOps.Hash)
        public int Size;
    }
}
