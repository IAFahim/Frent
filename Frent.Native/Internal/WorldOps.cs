using System;
using System.Runtime.CompilerServices;

namespace Frent.Native
{
    /// <summary>All world mutation logic, as static functions over <see cref="WorldData"/>*.</summary>
    internal static unsafe class WorldOps
    {
        public const int ChunkSize = 16 * 1024;
        public const int MaxComponentsPerArchetype = 128;

        /// <summary>Low bits of an entity location: row in chunk. A chunk holds at most (16 KiB - 112) / 4 = 4068 A chunk holds at most (16 KiB - 128) / 4 &lt; 4096 rows.lt; 4096 rows.</summary>
        public const int RowBits = 12;
        public const uint RowMask = (1u << RowBits) - 1;
        /// <summary>High bits of an entity location: chunk id. At most 2^20 chunks (16 GiB of chunk memory) per world.</summary>
        public const int ChunkIdBits = 32 - RowBits;
        public const int MaxChunks = 1 << ChunkIdBits;
        /// <summary>Change-version slots per chunk are rounded up to this many, so a tag add/remove keeps the chunk layout.</summary>
        public const int VersionSlotGranularity = 16;
        /// <summary>Type indices below this get O(1) dense add/remove edge slots; larger ones use a hash map.</summary>
        public const int MaxDenseEdges = 256;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static uint Pack(int chunkId, int row) => ((uint)chunkId << RowBits) | (uint)row;

        // ------------------------------------------------------------------ world lifetime

        public static WorldData* CreateWorld(in NativeAllocator alloc, int initialEntityCapacity)
        {
            if (!alloc.IsValid) throw new ArgumentException("Allocator is not valid.", nameof(alloc));
            if (initialEntityCapacity < 16) initialEntityCapacity = 16;

            var w = (WorldData*)Mem.AllocZeroed(alloc, sizeof(WorldData), 64);
            w->Allocator = alloc;
            w->Entities = (EntityRecord*)Mem.Alloc(alloc, (long)initialEntityCapacity * sizeof(EntityRecord), TableAlign((long)initialEntityCapacity * sizeof(EntityRecord)));
            w->EntityCapacity = initialEntityCapacity;
            w->ChunkTableCapacity = 64;
            w->ChunkTable = (ChunkSlot*)Mem.Alloc(alloc, (long)w->ChunkTableCapacity * sizeof(ChunkSlot));
            w->ArchetypeCapacity = 16;
            w->Archetypes = (ArchetypeData**)Mem.Alloc(alloc, (long)w->ArchetypeCapacity * sizeof(void*));
            w->QueryCapacity = 8;
            w->Queries = (QueryData**)Mem.Alloc(alloc, (long)w->QueryCapacity * sizeof(void*));
            w->GlobalVersion = 1;
            w->CleanupEntityType = ComponentType<CleanupEntity>.Value.TypeIndex;
            w->PrefabTypeIndex = ComponentType<Prefab>.Value.TypeIndex;
            w->DisabledTypeIndex = -1;
            w->LinkedGroupTypeIndex = ComponentType<LinkedEntityGroup>.Value.TypeIndex;

            // archetype 0: no components
            GetOrCreateArchetypeSorted(w, null, 0);
            return w;
        }

        public static void DestroyWorld(WorldData* w)
        {
#if FRENT_SAFETY
            SafetyRegistry.BeforeDisposeWorld(w);
#endif
            if (w->Jobs != null) JobSync.DisposeWorld(w);
#if FRENT_SAFETY
            SafetyRegistry.DisposeWorld(w);
#endif
            NativeAllocator a = w->Allocator;

            SharedOps.DestroyWorld(w); // shared value stores and variant edges
            PrefabOps.FreeCache(w);
            for (int i = 0; i < w->ArchetypeCount; i++)
                BufferOps.FreeArchetype(w, w->Archetypes[i]);
            for (int i = 0; i < w->QueryCount; i++)
                FreeQuery(w, w->Queries[i]);
            Mem.Free(a, w->Queries, (long)w->QueryCapacity * sizeof(void*));

            for (int i = 0; i < w->SlabCount; i++)
                Mem.Free(a, w->Slabs[i].Ptr, w->Slabs[i].Bytes, w->Slabs[i].Align);
            Mem.Free(a, w->Slabs, (long)w->SlabCapacity * sizeof(ChunkSlab));
            Mem.Free(a, w->FreeChunkIds, (long)w->FreeChunkIdCapacity * sizeof(int));
            Mem.Free(a, w->ChunkTable, (long)w->ChunkTableCapacity * sizeof(ChunkSlot));

            for (int i = 0; i < w->ArchetypeCount; i++)
            {
                ArchetypeData* arch = w->Archetypes[i];
                FreeEdges(a, arch->AddEdgesDense, arch->DenseEdgeLength, ref arch->AddEdges);
                FreeEdges(a, arch->RemoveEdgesDense, arch->DenseEdgeLength, ref arch->RemoveEdges);
                if (arch->CleanupEdge != null) Mem.Free(a, arch->CleanupEdge, arch->CleanupEdge->Bytes);
                Mem.Free(a, arch->Chunks, (long)arch->ChunkListCapacity * sizeof(void*));
                Mem.Free(a, arch, arch->BlockBytes, 64);
            }
            Mem.Free(a, w->Archetypes, (long)w->ArchetypeCapacity * sizeof(void*));
            w->ArchetypeByHash.Dispose(a);
            Mem.Free(a, w->ComponentOrderVersions, (long)w->ComponentOrderCapacity * sizeof(int));

            Mem.Free(a, w->FreeStack, (long)w->FreeStackCapacity * sizeof(int), TableAlign((long)w->FreeStackCapacity * sizeof(int)));
            Mem.Free(a, w->Entities, (long)w->EntityCapacity * sizeof(EntityRecord), TableAlign((long)w->EntityCapacity * sizeof(EntityRecord)));
            Mem.Free(a, w, sizeof(WorldData), 64);
        }

        /// <summary>
        /// Releases every slab whose carved chunks are all in the free pool. Chunk ids of released chunks are recycled.
        /// </summary>
        private static void FreeEdges(in NativeAllocator a, ArchetypeEdge** dense, int denseLength, ref IntMap map)
        {
            for (int i = 0; i < denseLength; i++)
                if (dense[i] != null) Mem.Free(a, dense[i], dense[i]->Bytes);
            for (int i = 0; i < map.Capacity; i++)
            {
                if (map.Keys[i] == IntMap.EmptyKey) continue;
                var e = (ArchetypeEdge*)map.Values[i];
                Mem.Free(a, e, e->Bytes);
            }
            map.Dispose(a);
        }

        public static void TrimFreeChunks(WorldData* w)
        {
            if (w->FreeChunks == null) return;
            NativeAllocator alloc = w->Allocator;
            int* freePerSlab = (int*)Mem.AllocZeroed(alloc, (long)w->SlabCount * sizeof(int));
            for (ChunkHeader* c = w->FreeChunks; c != null; c = c->NextFree)
                freePerSlab[c->SlabIndex]++;

            bool any = false;
            for (int i = 0; i < w->SlabCount; i++)
            {
                ChunkSlab* s = w->Slabs + i;
                if (s->Ptr != null && s->Carved > 0 && freePerSlab[i] == s->Carved) { freePerSlab[i] = -1; any = true; }
            }

            if (any)
            {
                ChunkHeader* keep = null;
                int kept = 0;
                ChunkHeader* c = w->FreeChunks;
                while (c != null)
                {
                    ChunkHeader* next = c->NextFree;
                    if (freePerSlab[c->SlabIndex] == -1)
                    {
                        w->ChunkTable[c->ChunkId].Chunk = null;
                        w->ChunkTable[c->ChunkId].Archetype = null;
                        PushFreeChunkId(w, c->ChunkId);
                    }
                    else
                    {
                        c->NextFree = keep;
                        keep = c;
                        kept++;
                    }
                    c = next;
                }
                w->FreeChunks = keep;
                w->FreeChunkCount = kept;
                for (int i = 0; i < w->SlabCount; i++)
                {
                    if (freePerSlab[i] != -1) continue;
                    ChunkSlab* s = w->Slabs + i;
                    Mem.Free(alloc, s->Ptr, s->Bytes, s->Align);
                    s->Ptr = null;
                    s->Carved = s->ChunkCapacity; // never carve from it again
                }
            }
            Mem.Free(alloc, freePerSlab, (long)w->SlabCount * sizeof(int));
        }

        private static void PushFreeChunkId(WorldData* w, int id)
        {
            if (w->FreeChunkIdCount == w->FreeChunkIdCapacity)
            {
                int newCap = w->FreeChunkIdCapacity == 0 ? 16 : w->FreeChunkIdCapacity * 2;
                w->FreeChunkIds = (int*)Mem.Realloc(w->Allocator, w->FreeChunkIds,
                    (long)w->FreeChunkIdCapacity * sizeof(int), (long)newCap * sizeof(int), (long)w->FreeChunkIdCount * sizeof(int));
                w->FreeChunkIdCapacity = newCap;
            }
            w->FreeChunkIds[w->FreeChunkIdCount++] = id;
        }

        /// <summary>Slabs grow geometrically from 4 chunks (64 KiB) to 128 chunks (2 MiB, huge-page aligned).</summary>
        private static ChunkSlab* NewSlab(WorldData* w)
        {
            int chunks = w->CarvedChunkCount < 4 ? 4 : w->CarvedChunkCount;
            if (chunks > MaxSlabChunks) chunks = MaxSlabChunks;
            long bytes = (long)chunks * ChunkSize;
            int align = bytes >= HugePageSize ? HugePageSize : 64;
            if (w->SlabCount == w->SlabCapacity)
            {
                int newCap = w->SlabCapacity == 0 ? 8 : w->SlabCapacity * 2;
                w->Slabs = (ChunkSlab*)Mem.Realloc(w->Allocator, w->Slabs,
                    (long)w->SlabCapacity * sizeof(ChunkSlab), (long)newCap * sizeof(ChunkSlab), (long)w->SlabCount * sizeof(ChunkSlab));
                w->SlabCapacity = newCap;
            }
            ChunkSlab* s = w->Slabs + w->SlabCount++;
            s->Ptr = (byte*)Mem.Alloc(w->Allocator, bytes, align);
            s->ChunkCapacity = chunks;
            s->Carved = 0;
            s->Bytes = bytes;
            s->Align = align;
            return s;
        }

        public const int HugePageSize = 2 * 1024 * 1024;

        /// <summary>Big tables are 2 MiB aligned so the default allocator can back them with huge pages.</summary>
        private static int TableAlign(long bytes) => bytes >= HugePageSize ? HugePageSize : 16;
        public const int MaxSlabChunks = HugePageSize / ChunkSize;

        // ------------------------------------------------------------------ archetypes

        private static int HashTypes(ComponentType* sorted, int count, int* sharedValues)
        {
            uint h = 0x811C9DC5u ^ (uint)count;
            for (int i = 0; i < count; i++)
            {
                h ^= (uint)sorted[i].TypeIndex;
                h *= 0x01000193u;
                h ^= h >> 15;
                // a shared value index > 0 (0 = default, -1 = not shared) makes a distinct archetype
                if (sharedValues != null && sharedValues[i] > 0)
                {
                    h ^= (uint)sharedValues[i] * 0x9E3779B1u;
                    h *= 0x01000193u;
                    h ^= h >> 13;
                }
            }
            int r = (int)h;
            return r == IntMap.EmptyKey ? 0 : r;
        }

        /// <summary>Sorts, validates (no duplicates, valid indices) and finds or creates the archetype.</summary>
        public static ArchetypeData* GetOrCreateArchetype(WorldData* w, ComponentType* types, int count)
        {
            if (count < 0 || count > MaxComponentsPerArchetype)
                throw new ArgumentOutOfRangeException(nameof(count), "Too many component types for one archetype.");
            ComponentType* sorted = stackalloc ComponentType[count == 0 ? 1 : count];
            for (int i = 0; i < count; i++)
            {
                ComponentType t = types[i];
                if (t.TypeIndex <= 0) throw new ArgumentException("Invalid component type (TypeIndex 0).");
                if (t.TypeIndex == w->CleanupEntityType) ThrowCleanupEntityTag();
                int j = i - 1;
                while (j >= 0 && sorted[j].TypeIndex > t.TypeIndex)
                {
                    sorted[j + 1] = sorted[j];
                    j--;
                }
                if (j >= 0 && sorted[j].TypeIndex == t.TypeIndex)
                    throw new ArgumentException("Duplicate component type in archetype.");
                sorted[j + 1] = t;
            }
            return GetOrCreateArchetypeSorted(w, sorted, count);
        }

        /// <summary>
        /// Finds or creates the archetype for a sorted type set. <paramref name="sharedValues"/> (parallel to
        /// <paramref name="sorted"/>, may be null = every shared component at its default value 0; entries of non-shared
        /// columns are ignored) gives the shared value index of each shared column. Archetypes with the same types but
        /// different shared values are distinct, which is what groups entities into chunks by shared value.
        /// </summary>
        public static ArchetypeData* GetOrCreateArchetypeSorted(WorldData* w, ComponentType* sorted, int count, int* sharedValues = null)
        {
            int hash = HashTypes(sorted, count, sharedValues);
            if (w->ArchetypeByHash.TryGet(hash, out long first))
            {
                int idx = (int)first;
                while (idx >= 0)
                {
                    ArchetypeData* a = w->Archetypes[idx];
                    if (a->TypeCount == count)
                    {
                        bool same = true;
                        for (int i = 0; i < count; i++)
                        {
                            if (a->Types[i] != sorted[i].TypeIndex) { same = false; break; }
                            if (a->SharedValues[i] >= 0 && a->SharedValues[i] != SharedValueAt(sharedValues, i)) { same = false; break; }
                        }
                        if (same) return a;
                    }
                    idx = a->NextSameHash;
                }
            }

            ArchetypeData* created = CreateArchetype(w, sorted, count, hash, sharedValues);
            created->NextSameHash = (int)(w->ArchetypeByHash.TryGet(hash, out long prev) ? prev : -1);
            w->ArchetypeByHash.Set(w->Allocator, hash, created->Index);
            return created;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int SharedValueAt(int* sharedValues, int i)
            => sharedValues == null || sharedValues[i] < 0 ? 0 : sharedValues[i];

        private static ArchetypeData* CreateArchetype(WorldData* w, ComponentType* sorted, int count, int hash, int* sharedValues)
        {
            int maxType = count == 0 ? 0 : sorted[count - 1].TypeIndex;
            if (maxType != 0 && maxType >= w->ComponentOrderCapacity) GrowComponentOrderVersions(w, maxType + 1);
            int lookupLen = Math.Max(TypeRegistry.Count, maxType) + 1;
            int denseLen = Math.Min(lookupLen, MaxDenseEdges);
            if (count == 0) lookupLen = 0;
            int maskWords = (maxType >> 6) + 1;
            int dataCols = 0, enableCols = 0, bufferCols = 0;
            int* infos = stackalloc int[count == 0 ? 1 : count];
            int* sizes = stackalloc int[count == 0 ? 1 : count];
            for (int i = 0; i < count; i++)
            {
                // the registry is authoritative (command buffers rebuild ComponentType values without the kind flags)
                infos[i] = TypeRegistry.GetInfo(sorted[i].TypeIndex);
                // shared and chunk components never take a per-entity column
                sizes[i] = (infos[i] & (ComponentType.FlagShared | ComponentType.FlagChunk)) != 0 ? 0 : sorted[i].Size;
                if (sizes[i] > 0) dataCols++;
                if ((infos[i] & ComponentType.FlagEnableable) != 0) enableCols++;
                if ((infos[i] & ComponentType.FlagBuffer) != 0) bufferCols++;
            }

            // one block: header + 2 dense edge arrays + 7 int arrays [count] + DataColumns + EnableColumns + BufferColumns
            // + 2 int arrays [lookupLen] + mask
            long bytes = Mem.AlignUp(sizeof(ArchetypeData), 16)
                + 2L * denseLen * sizeof(void*)
                + 7L * count * sizeof(int) + (long)(dataCols + enableCols + bufferCols) * sizeof(int)
                + 2L * lookupLen * sizeof(int)
                + 8 + (long)maskWords * sizeof(ulong);
            var a = (ArchetypeData*)Mem.AllocZeroed(w->Allocator, bytes, 64);
            a->BlockBytes = (int)bytes;
            byte* p = (byte*)a + Mem.AlignUp(sizeof(ArchetypeData), 16);
            a->AddEdgesDense = (ArchetypeEdge**)p; p += denseLen * sizeof(void*);
            a->RemoveEdgesDense = (ArchetypeEdge**)p; p += denseLen * sizeof(void*);
            a->DenseEdgeLength = denseLen;
            a->World = w;
            a->Types = (int*)p; p += count * sizeof(int);
            a->Sizes = (int*)p; p += count * sizeof(int);
            a->Aligns = (int*)p; p += count * sizeof(int);
            a->Offsets = (int*)p; p += count * sizeof(int);
            a->Infos = (int*)p; p += count * sizeof(int);
            a->EnableSlot = (int*)p; p += count * sizeof(int);
            a->SharedValues = (int*)p; p += count * sizeof(int);
            a->DataColumns = (int*)p; p += dataCols * sizeof(int);
            a->EnableColumns = (int*)p; p += enableCols * sizeof(int);
            a->BufferColumns = (int*)p; p += bufferCols * sizeof(int);
            a->OffsetByType = (int*)p; p += lookupLen * sizeof(int);
            a->ColumnByType = (int*)p; p += lookupLen * sizeof(int);
            p = (byte*)(((nuint)p + 7) & ~(nuint)7);
            a->Mask = (ulong*)p;

            a->TypeCount = count;
            a->DataColumnCount = dataCols;
            a->EnableableCount = enableCols;
            a->BufferCount = bufferCols;
            a->TypeLookupLength = lookupLen;
            a->MaskWords = maskWords;
            a->Hash = hash;
            a->NextSameHash = -1;

            int rowSize = sizeof(int); // entity index
            int d = 0, en = 0, bu = 0;
            for (int i = 0; i < count; i++)
            {
                a->Types[i] = sorted[i].TypeIndex;
                a->Sizes[i] = sizes[i];
                a->Aligns[i] = sorted[i].Alignment;
                a->Infos[i] = infos[i];
                a->EnableSlot[i] = -1;
                a->SharedValues[i] = -1;
                if ((infos[i] & ComponentType.FlagEnableable) != 0) { a->EnableSlot[i] = en; a->EnableColumns[en++] = i; }
                if ((infos[i] & ComponentType.FlagBuffer) != 0) a->BufferColumns[bu++] = i;
                if ((infos[i] & ComponentType.FlagShared) != 0) { a->SharedValues[i] = SharedValueAt(sharedValues, i); a->SharedCount++; }
                if ((infos[i] & ComponentType.FlagChunk) != 0) a->ChunkColumnCount++;
                rowSize += sizes[i];
                if (sizes[i] > 0) a->DataColumns[d++] = i;
                a->Mask[sorted[i].TypeIndex >> 6] |= 1UL << (sorted[i].TypeIndex & 63);
                if (sorted[i].TypeIndex == w->CleanupEntityType) a->HasCleanupTag = 1;
                else if ((infos[i] & ComponentType.FlagCleanup) != 0) a->CleanupCount++;
            }
            a->IsCleanupEmpty = a->HasCleanupTag != 0 && count == 1 ? 1 : 0;
            for (int i = 0; i < lookupLen; i++)
            {
                a->OffsetByType[i] = -1;
                a->ColumnByType[i] = -1;
            }

            // chunk component values: one per chunk, between the change-version slots and the entity column
            // (16-byte aligned: the version region starts at 40, inside the header's cache line)
            int chunkData = Mem.AlignUp(ChunkHeader.VersionsOffset + VersionSlots(count) * sizeof(uint), 16);
            a->ChunkDataOffset = chunkData;
            if (a->ChunkColumnCount > 0)
            {
                int cur = chunkData;
                for (int i = 0; i < count; i++)
                {
                    if ((infos[i] & ComponentType.FlagChunk) == 0) continue;
                    int al = sorted[i].Alignment < 16 ? 16 : sorted[i].Alignment;
                    cur = Mem.AlignUp(cur, al);
                    a->Offsets[i] = cur;
                    cur += (int)((uint)infos[i] >> 8);
                }
                a->ChunkDataBytes = Mem.AlignUp(cur, 16) - chunkData;
            }
            a->EntityOffset = chunkData + a->ChunkDataBytes;
            if (a->EntityOffset + 2 * sizeof(int) > ChunkSize)
            {
                Mem.Free(w->Allocator, a, bytes, 64);
                throw new ArgumentException("Chunk component values do not fit into a 16 KiB chunk.");
            }
            int available = ChunkSize - a->EntityOffset;
            int cap = available / rowSize;
            if (w->CapChunkComponentCapacity > 0 && a->ChunkColumnCount > 0 && cap > w->CapChunkComponentCapacity)
                cap = w->CapChunkComponentCapacity;
            while (cap > 0 && !Layout(a, cap, apply: false)) cap--;
            if (cap <= 0)
            {
                Mem.Free(w->Allocator, a, bytes, 64);
                throw new ArgumentException("Archetype row does not fit into a 16 KiB chunk.");
            }
            Layout(a, cap, apply: true);
            a->ChunkCapacity = cap;
            for (int i = 0; i < count; i++)
            {
                a->OffsetByType[a->Types[i]] = a->Offsets[i];
                a->ColumnByType[a->Types[i]] = i;
            }

            a->ChunkListCapacity = 4;
            a->Chunks = (ChunkHeader**)Mem.Alloc(w->Allocator, a->ChunkListCapacity * sizeof(void*));

            if (w->ArchetypeCount == w->ArchetypeCapacity)
            {
                int newCap = w->ArchetypeCapacity * 2;
                w->Archetypes = (ArchetypeData**)Mem.Realloc(w->Allocator, w->Archetypes,
                    (long)w->ArchetypeCapacity * sizeof(void*), (long)newCap * sizeof(void*), (long)w->ArchetypeCount * sizeof(void*));
                w->ArchetypeCapacity = newCap;
            }
            a->Index = w->ArchetypeCount;
            w->Archetypes[w->ArchetypeCount++] = a;
            w->StructureVersion++;
            return a;
        }

        /// <summary>Version slots reserved per chunk: at least one granule, so archetypes that differ by tags share a layout.</summary>
        private static int VersionSlots(int typeCount)
            => Mem.AlignUp(typeCount == 0 ? 1 : typeCount, VersionSlotGranularity);

        private static bool Layout(ArchetypeData* a, int cap, bool apply)
        {
            int cur = a->EntityOffset + cap * sizeof(int);
            for (int i = 0; i < a->TypeCount; i++)
            {
                int size = a->Sizes[i];
                if (size == 0)
                {
                    // tags and shared components point at the entity column; chunk components keep their value offset
                    if (apply && (a->Infos[i] & ComponentType.FlagChunk) == 0) a->Offsets[i] = a->EntityOffset;
                    continue;
                }
                int colBytes = size * cap;
                int align = colBytes >= 1024 ? 64 : 16;
                if (a->Aligns[i] > align) align = a->Aligns[i];
                cur = Mem.AlignUp(cur, align);
                if (apply) a->Offsets[i] = cur;
                cur += colBytes;
            }
            if (a->EnableableCount > 0)
            {
                // disabled counts (one int per enableable column, padded to 8 bytes), then one bitset per column
                cur = Mem.AlignUp(cur, 8);
                int words = (cap + 63) >> 6;
                if (apply)
                {
                    a->EnableOffset = cur;
                    a->EnableBitsOffset = cur + Mem.AlignUp(a->EnableableCount * sizeof(int), 8);
                    a->EnableWords = words;
                }
                cur += Mem.AlignUp(a->EnableableCount * sizeof(int), 8) + a->EnableableCount * words * sizeof(ulong);
            }
            return cur <= ChunkSize;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int OffsetOf(ArchetypeData* a, int typeIndex)
            => (uint)typeIndex < (uint)a->TypeLookupLength ? a->OffsetByType[typeIndex] : -1;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int ColumnOf(ArchetypeData* a, int typeIndex)
            => (uint)typeIndex < (uint)a->TypeLookupLength ? a->ColumnByType[typeIndex] : -1;

        public static ComponentType GetComponentType(ArchetypeData* a, int column)
            => new ComponentType(a->Types[column], a->Sizes[column], a->Aligns[column], a->Infos[column]);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ArchetypeEdge* GetAddEdge(WorldData* w, ArchetypeData* src, ComponentType type)
        {
            int ti = type.TypeIndex;
            if ((uint)ti < (uint)src->DenseEdgeLength)
            {
                ArchetypeEdge* e = src->AddEdgesDense[ti];
                if (e != null) return e;
            }
            else if (src->AddEdges.TryGet(ti, out long v))
                return (ArchetypeEdge*)v;
            return GetAddEdgeSlow(w, src, type);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static ArchetypeEdge* GetAddEdgeSlow(WorldData* w, ArchetypeData* src, ComponentType type)
        {
            int n = src->TypeCount;
            if (n + 1 > MaxComponentsPerArchetype) throw new InvalidOperationException("Too many component types for one archetype.");
            if (type.TypeIndex <= 0) throw new ArgumentException("Invalid component type (TypeIndex 0).");
            ComponentType* types = stackalloc ComponentType[n + 1];
            int* shared = stackalloc int[n + 1];
            int k = 0;
            bool inserted = false;
            for (int i = 0; i < n; i++)
            {
                if (!inserted && type.TypeIndex < src->Types[i])
                {
                    shared[k] = 0; // a newly added shared component starts at its default value
                    types[k++] = type;
                    inserted = true;
                }
                shared[k] = src->SharedValues[i];
                types[k++] = GetComponentType(src, i);
            }
            if (!inserted) { shared[k] = 0; types[k++] = type; }
            ArchetypeData* dst = GetOrCreateArchetypeSorted(w, types, k, shared);
            LinkEdges(w, src, dst, type.TypeIndex);
            return FindEdge(src->AddEdgesDense, src->DenseEdgeLength, ref src->AddEdges, type.TypeIndex);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ArchetypeEdge* GetRemoveEdge(WorldData* w, ArchetypeData* src, ComponentType type)
        {
            int ti = type.TypeIndex;
            if ((uint)ti < (uint)src->DenseEdgeLength)
            {
                ArchetypeEdge* e = src->RemoveEdgesDense[ti];
                if (e != null) return e;
            }
            else if (src->RemoveEdges.TryGet(ti, out long v))
                return (ArchetypeEdge*)v;
            return GetRemoveEdgeSlow(w, src, type);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static ArchetypeEdge* GetRemoveEdgeSlow(WorldData* w, ArchetypeData* src, ComponentType type)
        {
            int n = src->TypeCount;
            ComponentType* types = stackalloc ComponentType[n == 0 ? 1 : n];
            int* shared = stackalloc int[n == 0 ? 1 : n];
            int k = 0;
            for (int i = 0; i < n; i++)
            {
                if (src->Types[i] != type.TypeIndex)
                {
                    shared[k] = src->SharedValues[i];
                    types[k++] = GetComponentType(src, i);
                }
            }
            ArchetypeData* dst = GetOrCreateArchetypeSorted(w, types, k, shared);
            LinkEdges(w, dst, src, type.TypeIndex);
            return FindEdge(src->RemoveEdgesDense, src->DenseEdgeLength, ref src->RemoveEdges, type.TypeIndex);
        }

        /// <summary>Creates both edges between <paramref name="small"/> and <paramref name="big"/> = small + type.</summary>
        private static void LinkEdges(WorldData* w, ArchetypeData* small, ArchetypeData* big, int typeIndex)
        {
            // adding a shared component lands on its default value, so only a big archetype at value 0 is small's add target
            bool addTarget = big->SharedValues[ColumnOf(big, typeIndex)] <= 0;
            if (addTarget && FindEdge(small->AddEdgesDense, small->DenseEdgeLength, ref small->AddEdges, typeIndex) == null)
                StoreEdge(w, small->AddEdgesDense, small->DenseEdgeLength, ref small->AddEdges, typeIndex, BuildEdge(w, small, big));
            if (FindEdge(big->RemoveEdgesDense, big->DenseEdgeLength, ref big->RemoveEdges, typeIndex) == null)
                StoreEdge(w, big->RemoveEdgesDense, big->DenseEdgeLength, ref big->RemoveEdges, typeIndex, BuildEdge(w, big, small));
        }

        private static ArchetypeEdge* FindEdge(ArchetypeEdge** dense, int denseLength, ref IntMap map, int typeIndex)
        {
            if ((uint)typeIndex < (uint)denseLength) return dense[typeIndex];
            return map.TryGet(typeIndex, out long v) ? (ArchetypeEdge*)v : null;
        }

        private static void StoreEdge(WorldData* w, ArchetypeEdge** dense, int denseLength, ref IntMap map, int typeIndex, ArchetypeEdge* edge)
        {
            if ((uint)typeIndex < (uint)denseLength) dense[typeIndex] = edge;
            else map.Set(w->Allocator, typeIndex, (long)edge);
        }

        public static ArchetypeEdge* BuildEdge(WorldData* w, ArchetypeData* src, ArchetypeData* dst)
        {
            int count = 0;
            for (int i = 0; i < dst->DataColumnCount; i++)
                if (OffsetOf(src, dst->Types[dst->DataColumns[i]]) >= 0) count++;
            int bytes = Mem.AlignUp(sizeof(ArchetypeEdge), 16) + count * sizeof(ColumnCopy);
            var e = (ArchetypeEdge*)Mem.Alloc(w->Allocator, bytes);
            e->Dst = dst;
            e->Count = count;
            e->Bytes = bytes;
            e->Copies = (ColumnCopy*)((byte*)e + Mem.AlignUp(sizeof(ArchetypeEdge), 16));
            int k = 0;
            for (int i = 0; i < dst->DataColumnCount; i++)
            {
                int col = dst->DataColumns[i];
                int so = OffsetOf(src, dst->Types[col]);
                if (so < 0) continue;
                e->Copies[k].DstOffset = dst->Offsets[col];
                e->Copies[k].SrcOffset = so;
                e->Copies[k].Size = dst->Sizes[col];
                k++;
            }

            // the data column dst has and src lacks (only on add edges of a data component)
            e->NewOffset = -1;
            for (int i = 0; i < dst->DataColumnCount; i++)
            {
                int col = dst->DataColumns[i];
                if (OffsetOf(src, dst->Types[col]) < 0)
                {
                    e->NewOffset = dst->Offsets[col];
                    e->NewSize = dst->Sizes[col];
                }
            }

            // byte-identical chunk layout (src and dst differ only by tags): whole chunks can be relabelled
            bool same = src->ChunkCapacity == dst->ChunkCapacity && src->EntityOffset == dst->EntityOffset
                && src->DataColumnCount == dst->DataColumnCount && count == dst->DataColumnCount;
            for (int i = 0; same && i < count; i++)
                same = e->Copies[i].DstOffset == e->Copies[i].SrcOffset;
            same = same && SameChunkData(src, dst);
            // enable bitsets must line up too (an enableable tag adds one)
            same = same && src->EnableableCount == dst->EnableableCount
                && (src->EnableableCount == 0 || src->EnableOffset == dst->EnableOffset && src->EnableBitsOffset == dst->EnableBitsOffset);
            for (int i = 0; same && i < dst->EnableableCount; i++)
                same = src->Types[src->EnableColumns[i]] == dst->Types[dst->EnableColumns[i]];
            e->SameLayout = same ? 1 : 0;
            return e;
        }

        /// <summary>
        /// Edge from <paramref name="src"/> (CleanupCount &gt; 0, no CleanupEntity) to its cleanup archetype: its cleanup
        /// types plus CleanupEntity. Built on first use and cached on the archetype.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ArchetypeEdge* GetCleanupEdge(WorldData* w, ArchetypeData* src)
        {
            ArchetypeEdge* e = src->CleanupEdge;
            return e != null ? e : BuildCleanupEdge(w, src);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static ArchetypeEdge* BuildCleanupEdge(WorldData* w, ArchetypeData* src)
        {
            int n = src->TypeCount;
            ComponentType* types = stackalloc ComponentType[n + 1];
            var tag = new ComponentType(w->CleanupEntityType, 0, 1);
            int k = 0;
            bool inserted = false;
            for (int i = 0; i < n; i++)
            {
                int ti = src->Types[i];
                if ((src->Infos[i] & ComponentType.FlagCleanup) == 0) continue;
                if (!inserted && tag.TypeIndex < ti)
                {
                    types[k++] = tag;
                    inserted = true;
                }
                types[k++] = GetComponentType(src, i);
            }
            if (!inserted) types[k++] = tag;
            ArchetypeData* dst = GetOrCreateArchetypeSorted(w, types, k);
            ArchetypeEdge* e = BuildEdge(w, src, dst);
            src->CleanupEdge = e;
            return e;
        }

        /// <summary>True when both archetypes have the same chunk components at the same offsets (or none).</summary>
        private static bool SameChunkData(ArchetypeData* src, ArchetypeData* dst)
        {
            if (src->ChunkColumnCount != dst->ChunkColumnCount || src->ChunkDataBytes != dst->ChunkDataBytes) return false;
            if (src->ChunkColumnCount == 0) return true;
            for (int i = 0; i < dst->TypeCount; i++)
            {
                if ((dst->Infos[i] & ComponentType.FlagChunk) == 0) continue;
                if (OffsetOf(src, dst->Types[i]) != dst->Offsets[i]) return false;
            }
            return true;
        }

        /// <summary>Archetype for CreateEntity&lt;T1..T4&gt;: direct-mapped cache keyed by the packed (unsorted) type indices.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ArchetypeData* GetCreateArchetype(WorldData* w, ComponentType* types, int count)
        {
            ulong key = 0;
            for (int i = 0; i < count; i++)
                key |= (ulong)(ushort)types[i].TypeIndex << (16 * i);
            int slot = (int)((key * 0x9E3779B97F4A7C15UL) >> 58);
            if (w->CreateCacheKey[slot] == key)
                return (ArchetypeData*)w->CreateCacheArch[slot];
            return GetCreateArchetypeSlow(w, types, count, key, slot);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static ArchetypeData* GetCreateArchetypeSlow(WorldData* w, ComponentType* types, int count, ulong key, int slot)
        {
            ArchetypeData* a = GetOrCreateArchetype(w, types, count);
            w->CreateCacheKey[slot] = key;
            w->CreateCacheArch[slot] = (long)a;
            return a;
        }

        // ------------------------------------------------------------------ chunks

        private static void GrowComponentOrderVersions(WorldData* w, int needed)
        {
            int old = w->ComponentOrderCapacity;
            int capacity = Math.Max(needed, Math.Max(16, old * 2));
            var versions = (int*)Mem.Realloc(w->Allocator, w->ComponentOrderVersions,
                (long)old * sizeof(int), (long)capacity * sizeof(int), (long)old * sizeof(int));
            Mem.Clear(versions + old, (long)(capacity - old) * sizeof(int));
            w->ComponentOrderVersions = versions;
            w->ComponentOrderCapacity = capacity;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int ComponentOrderVersion(WorldData* w, int type)
            => (uint)type < (uint)w->ComponentOrderCapacity ? w->ComponentOrderVersions[type] : 0;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void BumpComponentOrder(WorldData* w, ArchetypeData* a)
        {
            int* versions = w->ComponentOrderVersions;
            for (int i = 0; i < a->TypeCount; i++)
                unchecked { versions[a->Types[i]]++; }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void MarkAllChanged(ChunkHeader* c, int typeCount, uint version)
        {
            uint* v = (uint*)((byte*)c + ChunkHeader.VersionsOffset);
            for (int i = 0; i < typeCount; i++) v[i] = version;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static ChunkHeader* NewChunk(WorldData* w, ArchetypeData* a)
        {
            if (a->ChunkCount == 0 && a->SharedCount != 0) SharedOps.AddArchetypeRefs(w, a); // first chunk: the archetype holds its shared values
            ChunkHeader* c = w->FreeChunks;
            if (c != null)
            {
                w->FreeChunks = c->NextFree;
                w->FreeChunkCount--;
            }
            else
            {
                ChunkSlab* s = w->SlabCount > 0 ? w->Slabs + (w->SlabCount - 1) : null;
                if (s == null || s->Carved == s->ChunkCapacity) s = NewSlab(w);
                c = (ChunkHeader*)(s->Ptr + (long)s->Carved * ChunkSize);
                s->Carved++;
                w->CarvedChunkCount++;
                c->SlabIndex = (int)(s - w->Slabs);

                if (w->FreeChunkIdCount > 0)
                {
                    c->ChunkId = w->FreeChunkIds[--w->FreeChunkIdCount];
                }
                else
                {
                    if (w->ChunkTableCount == MaxChunks) ThrowTooManyChunks();
                    if (w->ChunkTableCount == w->ChunkTableCapacity)
                    {
                        int newCap = w->ChunkTableCapacity * 2;
                        w->ChunkTable = (ChunkSlot*)JobSync.Realloc(w, w->ChunkTable,
                            (long)w->ChunkTableCapacity * sizeof(ChunkSlot), (long)newCap * sizeof(ChunkSlot), (long)w->ChunkTableCount * sizeof(ChunkSlot));
                        w->ChunkTableCapacity = newCap;
                    }
                    c->ChunkId = w->ChunkTableCount++;
                }
            }

            c->Archetype = a;
            c->NextFree = null;
            c->Count = 0;
            c->Capacity = a->ChunkCapacity;
            c->IndexInArchetype = a->ChunkCount;
            c->OrderVersion = w->GlobalVersion;
            MarkAllChanged(c, a->TypeCount, w->GlobalVersion);
            if (a->EnableableCount != 0) EnableOps.InitChunk(a, c);
            if (a->ChunkDataBytes != 0) Mem.Clear((byte*)c + a->ChunkDataOffset, a->ChunkDataBytes); // chunk components start at default
            w->ChunkTable[c->ChunkId].Chunk = c;
            w->ChunkTable[c->ChunkId].Archetype = a;

            if (a->ChunkCount == a->ChunkListCapacity)
            {
                int newCap = a->ChunkListCapacity * 2;
                a->Chunks = (ChunkHeader**)Mem.Realloc(w->Allocator, a->Chunks,
                    (long)a->ChunkListCapacity * sizeof(void*), (long)newCap * sizeof(void*), (long)a->ChunkCount * sizeof(void*));
                a->ChunkListCapacity = newCap;
            }
            a->Chunks[a->ChunkCount++] = c;
            w->StructureVersion++;
            return c;
        }

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowTooManyChunks()
            => throw new InvalidOperationException("Frent.Native: a world holds at most 1,048,576 chunks (16 GiB of chunk memory).");

        private static void ReleaseLastChunk(WorldData* w, ArchetypeData* a)
        {
            ChunkHeader* c = a->Chunks[--a->ChunkCount];
            PoolChunk(w, c);
            if (a->ChunkCount == 0 && a->SharedCount != 0) SharedOps.ReleaseArchetypeRefs(w, a); // last chunk: may release shared values
        }

        /// <summary>Returns a chunk to the free pool. The caller removes it from its archetype's chunk list.</summary>
        private static void PoolChunk(WorldData* w, ChunkHeader* c)
        {
            c->Archetype = null;
            c->Count = 0;
            w->ChunkTable[c->ChunkId].Archetype = null;
            c->NextFree = w->FreeChunks;
            w->FreeChunks = c;
            w->FreeChunkCount++;
            w->StructureVersion++;
        }

        /// <summary>Appends a row to the archetype (into the last chunk, or a new one). Row data is uninitialized.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ChunkHeader* AddRow(WorldData* w, ArchetypeData* a, out int row)
        {
            ChunkHeader* c;
            int n = a->ChunkCount;
            if (n == 0 || (c = a->Chunks[n - 1])->Count == c->Capacity)
                c = NewChunk(w, a);
            row = c->Count++;
            a->EntityCount++;
            c->OrderVersion = w->GlobalVersion;
            BumpComponentOrder(w, a);
            return c;
        }

        /// <summary>
        /// Removes a row by moving the archetype's last row into it (archetype-wide swap-back keeps every chunk but the
        /// last one full). Updates the moved entity's record and releases the last chunk when it becomes empty.
        /// </summary>
        public static void RemoveRow(WorldData* w, ArchetypeData* a, ChunkHeader* c, int row)
        {
            ChunkHeader* last = a->Chunks[a->ChunkCount - 1];
            int lastRow = last->Count - 1;
            if (a->EnableableCount != 0) EnableOps.RemoveRow(a, c, row, last, lastRow);
            if (last != c || lastRow != row)
            {
                byte* dst = (byte*)c;
                byte* src = (byte*)last;
                int* cols = a->DataColumns;
                for (int i = 0; i < a->DataColumnCount; i++)
                {
                    int col = cols[i];
                    int size = a->Sizes[col];
                    int off = a->Offsets[col];
                    Mem.CopySmall(dst + off + row * size, src + off + lastRow * size, size);
                }
                int moved = ((int*)(src + a->EntityOffset))[lastRow];
                ((int*)(dst + a->EntityOffset))[row] = moved;
                w->Entities[moved].Location = Pack(c->ChunkId, row);
                c->OrderVersion = w->GlobalVersion;
                MarkAllChanged(c, a->TypeCount, w->GlobalVersion);
            }
            last->Count = lastRow;
            a->EntityCount--;
            BumpComponentOrder(w, a);
            if (lastRow == 0)
                ReleaseLastChunk(w, a);
        }

        // ------------------------------------------------------------------ entities

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static EntityRecord* TryGetRecord(WorldData* w, Entity e)
        {
            if ((uint)e.Index >= (uint)w->EntityHighWater) return null;
            EntityRecord* r = w->Entities + e.Index;
            // free slots store a negative version, so one compare checks both liveness and version
            return (r->Version == e.Version & e.Version > 0) ? r : null;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static EntityRecord* GetRecordChecked(WorldData* w, Entity e)
        {
            EntityRecord* r = TryGetRecord(w, e);
            if (r == null) ThrowDead(e);
            return r;
        }

        // Throw helpers: a tiny body that only throws lets the JIT treat the call as no-return (cold, no spills);
        // the message is built in a separate non-inlined method.
        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        public static void ThrowDead(Entity e)
        {
            ThrowDeadByName(e);
            throw new InvalidOperationException("The entity does not exist.");
        }

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        public static void ThrowMissing(Entity e, int typeIndex)
        {
            ThrowMissingByName(e, typeIndex);
            throw new InvalidOperationException("The entity does not have the component.");
        }

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        public static void ThrowNotEnableable(int typeIndex)
        {
            ThrowNotEnableableByName(typeIndex);
            throw new InvalidOperationException("The component is not enableable (IEnableableComponent).");
        }

        // Burst code cannot build these messages, so it drops the calls and throws the plain ones above.

        [BurstDiscard, MethodImpl(MethodImplOptions.NoInlining)]
        private static void ThrowNotEnableableByName(int typeIndex)
            => throw new InvalidOperationException($"{ComponentType.GetManagedType(typeIndex)?.Name ?? typeIndex.ToString()} is not enableable (IEnableableComponent).");

        [BurstDiscard, MethodImpl(MethodImplOptions.NoInlining)]
        private static void ThrowDeadByName(Entity e) => throw new InvalidOperationException($"Entity {e} does not exist.");

        [BurstDiscard, MethodImpl(MethodImplOptions.NoInlining)]
        private static void ThrowMissingByName(Entity e, int typeIndex)
            => throw new InvalidOperationException($"Entity {e} has no component {ComponentType.GetManagedType(typeIndex)?.Name ?? typeIndex.ToString()}.");

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void GrowEntities(WorldData* w, int needed)
        {
            int newCap = w->EntityCapacity;
            while (newCap < needed) newCap = newCap <= 1 << 29 ? newCap * 2 : int.MaxValue;
            long oldBytes = (long)w->EntityCapacity * sizeof(EntityRecord);
            long newBytes = (long)newCap * sizeof(EntityRecord);
            var table = (EntityRecord*)Mem.Alloc(w->Allocator, newBytes, TableAlign(newBytes));
            Mem.Copy(table, w->Entities, (long)w->EntityHighWater * sizeof(EntityRecord));
            JobSync.FreeOrRetire(w, w->Entities, oldBytes, TableAlign(oldBytes));
            w->Entities = table;
            w->EntityCapacity = newCap;
        }

        /// <summary>Takes a slot from the free stack or the high-water mark. Returns the index; version via out.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int AllocEntityIndex(WorldData* w, out int version)
        {
            int n = w->FreeCount;
            if (n > 0)
            {
                int idx = w->FreeStack[n - 1];
                w->FreeCount = n - 1;
                version = -w->Entities[idx].Version;
                return idx;
            }
            int hw = w->EntityHighWater;
            if (hw == w->EntityCapacity) GrowEntities(w, hw + 1);
            w->EntityHighWater = hw + 1;
            version = 1;
            return hw;
        }

        /// <summary>Free slots store the negated version their next occupant gets (live versions are 1..int.MaxValue).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int NextFreeVersion(int liveVersion) => liveVersion == int.MaxValue ? -1 : -(liveVersion + 1);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void GrowFreeStack(WorldData* w, int needed)
        {
            int newCap = w->FreeStackCapacity == 0 ? 64 : w->FreeStackCapacity;
            while (newCap < needed) newCap *= 2;
            // the stack never holds more than every slot ever handed out
            if (newCap > w->EntityHighWater && needed <= w->EntityHighWater) newCap = w->EntityHighWater;
            long oldBytes = (long)w->FreeStackCapacity * sizeof(int), newBytes = (long)newCap * sizeof(int);
            // large stacks are huge-page aligned like the entity table (fewer page faults on first use)
            int* stack = (int*)Mem.Alloc(w->Allocator, newBytes, TableAlign(newBytes));
            if (w->FreeStack != null)
            {
                Mem.Copy(stack, w->FreeStack, (long)w->FreeCount * sizeof(int));
                Mem.Free(w->Allocator, w->FreeStack, oldBytes, TableAlign(oldBytes));
            }
            w->FreeStack = stack;
            w->FreeStackCapacity = newCap;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void FreeEntityIndex(WorldData* w, EntityRecord* r, int index)
        {
            r->Version = NextFreeVersion(r->Version);
            int n = w->FreeCount;
            if (n == w->FreeStackCapacity) GrowFreeStack(w, n + 1);
            w->FreeStack[n] = index;
            w->FreeCount = n + 1;
            w->EntityCount--;
        }

        /// <summary>Creates one entity. Component data is zeroed when <paramref name="zero"/> is true.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Entity CreateEntity(WorldData* w, ArchetypeData* a, bool zero, out ChunkHeader* chunk, out int row)
        {
            if (JobSync.Pending(w)) JobSync.Archetype(w, a);
            int idx = AllocEntityIndex(w, out int version);
            ChunkHeader* c = AddRow(w, a, out row);
            var e = new Entity(idx, version);
            byte* cb = (byte*)c;
            ((int*)(cb + a->EntityOffset))[row] = idx;
            if (zero)
            {
                for (int i = 0; i < a->DataColumnCount; i++)
                {
                    int col = a->DataColumns[i];
                    int size = a->Sizes[col];
                    Mem.Clear(cb + a->Offsets[col] + row * size, size);
                }
            }
            MarkAllChanged(c, a->TypeCount, w->GlobalVersion);
            if (a->EnableableCount != 0) EnableOps.InitRow(a, c, row);
            EntityRecord* r = w->Entities + idx;
            r->Location = Pack(c->ChunkId, row);
            r->Version = version;
            w->EntityCount++;
            chunk = c;
            return e;
        }

        public static void CreateEntities(WorldData* w, ArchetypeData* a, Entity* output, int count)
            => CreateEntities(w, a, output, count, clear: true);

        /// <summary>Bulk create; with <paramref name="clear"/> false the data columns of the new rows are left uninitialized (the caller fills them).</summary>
        public static void CreateEntities(WorldData* w, ArchetypeData* a, Entity* output, int count, bool clear)
        {
            if (count <= 0) return;
            if (JobSync.Pending(w)) JobSync.Archetype(w, a);
            int fromHighWater = count - w->FreeCount;
            if (fromHighWater > 0 && w->EntityHighWater + fromHighWater > w->EntityCapacity)
                GrowEntities(w, w->EntityHighWater + fromHighWater);

            uint gv = w->GlobalVersion;
            int done = 0;
            while (done < count)
            {
                ChunkHeader* c;
                int n = a->ChunkCount;
                if (n == 0 || (c = a->Chunks[n - 1])->Count == c->Capacity)
                    c = NewChunk(w, a);
                int start = c->Count;
                int take = c->Capacity - start;
                if (take > count - done) take = count - done;
                byte* cb = (byte*)c;

                for (int i = 0; clear && i < a->DataColumnCount; i++)
                {
                    int col = a->DataColumns[i];
                    int size = a->Sizes[col];
                    Mem.Clear(cb + a->Offsets[col] + start * size, (long)take * size);
                }

                int* ents = (int*)(cb + a->EntityOffset) + start;
                uint loc = Pack(c->ChunkId, start);
                EntityRecord* table = w->Entities;
                int i0 = 0;

                // free-stack part
                int fromStack = w->FreeCount < take ? w->FreeCount : take;
                if (fromStack > 0)
                {
                    int* stack = w->FreeStack + w->FreeCount;
                    for (; i0 < fromStack; i0++)
                    {
                        int idx = *--stack;
                        EntityRecord* r = table + idx;
                        int version = -r->Version;
                        r->Version = version;
                        r->Location = loc + (uint)i0;
                        ents[i0] = idx;
                        if (output != null) output[done + i0] = new Entity(idx, version);
                    }
                    w->FreeCount -= fromStack;
                }

                // sequential part (capacity already ensured)
                int hw = w->EntityHighWater;
                EntityRecord* rp = table + hw;
                Entity* outp = output == null ? null : output + done;
                for (int i = i0; i < take; i++, rp++)
                {
                    int idx = hw + (i - i0);
                    rp->Location = loc + (uint)i;
                    rp->Version = 1;
                    ents[i] = idx;
                    if (outp != null) outp[i] = new Entity(idx, 1);
                }
                w->EntityHighWater = hw + (take - i0);

                c->Count = start + take;
                a->EntityCount += take;
                w->EntityCount += take;
                c->OrderVersion = gv;
                MarkAllChanged(c, a->TypeCount, gv);
                if (a->EnableableCount != 0) EnableOps.InitRange(a, c, start, take);
                done += take;
            }
            BumpComponentOrder(w, a);
        }

        /// <summary>Destroys an entity; a root with a <see cref="LinkedEntityGroup"/> takes its group with it.</summary>
        public static void DestroyEntity(WorldData* w, Entity e)
        {
            EntityRecord* r = GetRecordChecked(w, e);
            ArchetypeData* a = w->ChunkTable[r->Location >> RowBits].Archetype;
            if (a->BufferCount != 0 && ColumnOf(a, w->LinkedGroupTypeIndex) >= 0)
            {
                PrefabOps.DestroyGroup(w, e);
                return;
            }
            DestroySingle(w, e);
        }

        /// <summary>Destroys one entity (its <see cref="LinkedEntityGroup"/>, if any, is not followed).</summary>
        public static void DestroySingle(WorldData* w, Entity e)
        {
            EntityRecord* r = GetRecordChecked(w, e);
            uint loc = r->Location;
            ChunkSlot slot = w->ChunkTable[loc >> RowBits];
            if (JobSync.Pending(w)) JobSync.Archetype(w, slot.Archetype);
            if (slot.Archetype->CleanupCount != 0) { DestroyToCleanup(w, r, e, slot); return; }
            if (slot.Archetype->BufferCount != 0) BufferOps.FreeRow(w, slot.Archetype, slot.Chunk, (int)(loc & RowMask));
            RemoveRow(w, slot.Archetype, slot.Chunk, (int)(loc & RowMask));
            FreeEntityIndex(w, r, e.Index);
        }

        /// <summary>Destroy of an entity holding cleanup components: moves it to its cleanup archetype (no-op when already there).</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void DestroyToCleanup(WorldData* w, EntityRecord* r, Entity e, ChunkSlot slot)
        {
            if (slot.Archetype->HasCleanupTag != 0) return;
            MoveEntity(w, r, e, slot.Chunk, slot.Archetype, GetCleanupEdge(w, slot.Archetype), out _);
        }

        /// <summary>Frees a live entity's row, buffers and slot, ignoring cleanup components (command buffer playback).</summary>
        public static void FreeEntity(WorldData* w, EntityRecord* r, Entity e)
        {
            ChunkSlot slot = w->ChunkTable[r->ChunkId];
            if (slot.Archetype->BufferCount != 0) BufferOps.FreeRow(w, slot.Archetype, slot.Chunk, r->Row);
            RemoveRow(w, slot.Archetype, slot.Chunk, r->Row);
            FreeEntityIndex(w, r, e.Index);
        }

        /// <summary>Destroys every entity of an archetype without moving any data.</summary>
        public static void DestroyAllInArchetype(WorldData* w, ArchetypeData* a)
        {
            if (JobSync.Pending(w)) JobSync.Archetype(w, a);
            if (a->CleanupCount != 0)
            {
                // entities holding cleanup components move to the cleanup archetype in bulk (already there: no-op)
                if (a->HasCleanupTag == 0) MoveAllInArchetype(w, a, GetCleanupEdge(w, a), null);
                return;
            }
            int total = a->EntityCount;
            BufferOps.FreeArchetype(w, a);
            if (w->FreeCount + total > w->FreeStackCapacity) GrowFreeStack(w, w->FreeCount + total);
            EntityRecord* table = w->Entities;
            int* stack = w->FreeStack + w->FreeCount;
            // push in reverse so slots are handed out again in their original order
            for (int ci = a->ChunkCount - 1; ci >= 0; ci--)
            {
                ChunkHeader* c = a->Chunks[ci];
                int* ents = (int*)((byte*)c + a->EntityOffset);
                for (int i = c->Count - 1; i >= 0; i--)
                {
                    int idx = ents[i];
                    EntityRecord* r = table + idx;
                    r->Version = NextFreeVersion(r->Version);
                    *stack++ = idx;
                }
            }
            w->FreeCount += total;
            w->EntityCount -= total;
            while (a->ChunkCount > 0)
                ReleaseLastChunk(w, a);
            a->EntityCount = 0;
            if (total != 0) BumpComponentOrder(w, a);
        }

        /// <summary>Moves an entity's row along a cached edge, copying the shared columns with the edge's copy plan.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ChunkHeader* MoveEntity(WorldData* w, EntityRecord* r, Entity e, ChunkHeader* srcChunk, ArchetypeData* src, ArchetypeEdge* edge, out int dstRow)
        {
            ArchetypeData* dst = edge->Dst;
            int srcRow = r->Row;
            ChunkHeader* dstChunk = AddRow(w, dst, out dstRow);
            byte* d = (byte*)dstChunk;
            byte* s = (byte*)srcChunk;
            ColumnCopy* cc = edge->Copies;
            for (int i = 0; i < edge->Count; i++)
            {
                int size = cc[i].Size;
                Mem.CopySmall(d + cc[i].DstOffset + dstRow * size, s + cc[i].SrcOffset + srcRow * size, size);
            }
            ((int*)(d + dst->EntityOffset))[dstRow] = e.Index;
            MarkAllChanged(dstChunk, dst->TypeCount, w->GlobalVersion);
            if (dstRow == 0 && dst->ChunkColumnCount != 0 && src->ChunkColumnCount != 0) ChunkComponentOps.Inherit(src, srcChunk, dst, dstChunk); // chunk components: a new chunk keeps the source chunk's values
            if (dst->EnableableCount != 0) EnableOps.CopyRow(src, srcChunk, srcRow, dst, dstChunk, dstRow);
            if (src->BufferCount != 0) BufferOps.FreeDropped(w, src, dst, srcChunk, srcRow);
            RemoveRow(w, src, srcChunk, srcRow);
            r->Location = Pack(dstChunk->ChunkId, dstRow);
            return dstChunk;
        }

        public static void AddComponent(WorldData* w, Entity e, ComponentType type, void* value)
        {
            if (type.TypeIndex == w->CleanupEntityType) ThrowCleanupEntityTag();
            if (type.IsChunkComponent) { ChunkComponentOps.AddComponent(w, e, type, value); return; } // one value per chunk
            if (type.IsShared) { SharedOps.AddComponent(w, e, type, value); return; } // value picks the archetype
            EntityRecord* r = GetRecordChecked(w, e);
            ChunkSlot slot = w->ChunkTable[r->ChunkId];
            ArchetypeData* src = slot.Archetype;
            if (type.IsBuffer && value != null) ThrowBufferValue();
            if (JobSync.Pending(w)) JobSync.ArchetypeAndType(w, src, type.TypeIndex);
            int off = OffsetOf(src, type.TypeIndex);
            if (off >= 0)
            {
                // already present: behaves like SetComponent
                if (type.Size > 0 && value != null)
                {
                    Mem.CopySmall((byte*)slot.Chunk + off + r->Row * type.Size, value, type.Size);
                    ((uint*)((byte*)slot.Chunk + ChunkHeader.VersionsOffset))[src->ColumnByType[type.TypeIndex]] = w->GlobalVersion;
                }
                return;
            }
            ArchetypeEdge* edge = GetAddEdge(w, src, type);
            ArchetypeData* dst = edge->Dst;
            if (src->HasCleanupTag != 0 && dst->CleanupCount == src->CleanupCount) ThrowAddToCleanupEntity();
            ChunkHeader* dc = MoveEntity(w, r, e, slot.Chunk, src, edge, out int row);
            if (type.Size > 0)
            {
                byte* p = (byte*)dc + dst->OffsetByType[type.TypeIndex] + row * type.Size;
                if (value != null) Mem.CopySmall(p, value, type.Size);
                else Mem.Clear(p, type.Size);
            }
        }

        /// <summary>
        /// The checks of a single add on the chunk and shared paths, which move the entity too: completes the jobs on its
        /// archetype or the type, and refuses a non-cleanup add to a destroyed entity whose cleanup is pending.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void BeforeSpecialAdd(WorldData* w, ArchetypeData* src, ComponentType type)
        {
            if (JobSync.Pending(w)) JobSync.ArchetypeAndType(w, src, type.TypeIndex);
            if (src->HasCleanupTag != 0 && !type.IsCleanup && ColumnOf(src, type.TypeIndex) < 0) ThrowAddToCleanupEntity();
        }

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        public static void ThrowBufferValue()
            => throw new InvalidOperationException("A dynamic buffer component cannot be added or set from a value; add it empty (AddBuffer / AddComponent without a value) and fill it through DynamicBuffer<T>.");

        public static void RemoveComponent(WorldData* w, Entity e, ComponentType type)
        {
            if (type.TypeIndex == w->CleanupEntityType) ThrowCleanupEntityTag();
            EntityRecord* r = GetRecordChecked(w, e);
            ChunkSlot slot = w->ChunkTable[r->ChunkId];
            ArchetypeData* src = slot.Archetype;
            if (JobSync.Pending(w)) JobSync.Archetype(w, src);
            if (OffsetOf(src, type.TypeIndex) < 0)
                return;
            ArchetypeEdge* edge = GetRemoveEdge(w, src, type);
            if (edge->Dst->IsCleanupEmpty != 0)
            {
                // last cleanup component of a destroyed entity: free it for real
                FreeEntity(w, r, e);
                return;
            }
            MoveEntity(w, r, e, slot.Chunk, src, edge, out _);
        }

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        public static void ThrowCleanupEntityTag()
            => throw new InvalidOperationException("Frent.Native: CleanupEntity is managed by the world; it cannot be added, removed or used to create an archetype.");

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        public static void ThrowAddToCleanupEntity()
            => throw new InvalidOperationException("Frent.Native: only cleanup components can be added to a destroyed entity that still holds cleanup components.");

        /// <summary>
        /// Throws before a bulk add when it would add a non-cleanup type to a destroyed entity that passes the query
        /// (rows the enabled-state filter skips are not changed, so they do not count).
        /// </summary>
        internal static void CheckBulkAddForCleanup(WorldData* w, QueryData* q, ArchetypeData** archetypes, int n, ComponentType type, ArchFilter* filter, ulong* mask)
        {
            for (int i = 0; i < n; i++)
            {
                ArchetypeData* a = archetypes[i];
                if (a->HasCleanupTag == 0 || a->EntityCount == 0 || OffsetOf(a, type.TypeIndex) >= 0) continue;
                if (GetAddEdge(w, a, type)->Dst->CleanupCount != a->CleanupCount) continue;
                if (HasFilter(q, a))
                {
                    EnableOps.Resolve(q, a, filter);
                    bool any = false;
                    for (int ci = 0; !any && ci < a->ChunkCount; ci++)
                        any = EnableOps.Evaluate(filter, a, a->Chunks[ci], mask) != 0;
                    if (!any) continue;
                }
                ThrowAddToCleanupEntity();
            }
        }

        // ------------------------------------------------------------------ whole-archetype structural changes

        /// <summary>
        /// Moves every entity of <paramref name="src"/> along <paramref name="edge"/>. When both chunk layouts are
        /// byte-identical (they differ only by tags) the chunks are relabelled in place: no row is copied and entity
        /// locations do not change. Otherwise rows move in contiguous runs, one memcpy per shared column per run.
        /// <paramref name="value"/> initialises a column dst has and src lacks (null = zeroed).
        /// </summary>
        public static void MoveAllInArchetype(WorldData* w, ArchetypeData* src, ArchetypeEdge* edge, void* value)
        {
            if (src->EntityCount == 0) return;
            if (edge->SameLayout != 0) RelabelAll(w, src, edge->Dst);
            else CopyAll(w, src, edge, value);
            BumpComponentOrder(w, src);
            BumpComponentOrder(w, edge->Dst);
            w->StructureVersion++;
        }

        private static void EnsureChunkList(WorldData* w, ArchetypeData* a, int needed)
        {
            if (needed <= a->ChunkListCapacity) return;
            int newCap = a->ChunkListCapacity * 2;
            if (newCap < needed) newCap = needed;
            a->Chunks = (ChunkHeader**)Mem.Realloc(w->Allocator, a->Chunks,
                (long)a->ChunkListCapacity * sizeof(void*), (long)newCap * sizeof(void*), (long)a->ChunkCount * sizeof(void*));
            a->ChunkListCapacity = newCap;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void AppendChunk(ArchetypeData* a, ChunkHeader* c)
        {
            c->IndexInArchetype = a->ChunkCount;
            a->Chunks[a->ChunkCount++] = c;
        }

        /// <summary>Copies a row between two chunks of the same archetype and repoints the entity.</summary>
        private static void CopyRowWithin(WorldData* w, ArchetypeData* a, ChunkHeader* from, int fromRow, ChunkHeader* to, int toRow)
        {
            byte* s = (byte*)from, d = (byte*)to;
            for (int i = 0; i < a->DataColumnCount; i++)
            {
                int col = a->DataColumns[i];
                int size = a->Sizes[col];
                int off = a->Offsets[col];
                Mem.CopySmall(d + off + toRow * size, s + off + fromRow * size, size);
            }
            int idx = ((int*)(s + a->EntityOffset))[fromRow];
            ((int*)(d + a->EntityOffset))[toRow] = idx;
            w->Entities[idx].Location = Pack(to->ChunkId, toRow);
            if (a->EnableableCount != 0) EnableOps.MoveRowWithin(a, from, fromRow, to, toRow);
        }

        /// <summary>Same-layout move: hands every chunk of src to dst, then merges the two partial chunks if both exist.</summary>
        private static void RelabelAll(WorldData* w, ArchetypeData* src, ArchetypeData* dst)
        {
            uint gv = w->GlobalVersion;
            int cap = dst->ChunkCapacity;
            if (dst->ChunkCount == 0 && dst->SharedCount != 0) SharedOps.AddArchetypeRefs(w, dst); // before src lets go of shared values
            ChunkHeader* partial = null; // dst's old last chunk when it is not full
            if (dst->ChunkCount > 0 && dst->Chunks[dst->ChunkCount - 1]->Count < cap)
                partial = dst->Chunks[--dst->ChunkCount];

            EnsureChunkList(w, dst, dst->ChunkCount + src->ChunkCount + 1);
            ChunkSlot* table = w->ChunkTable;
            for (int i = 0; i < src->ChunkCount; i++)
            {
                ChunkHeader* c = src->Chunks[i];
                c->Archetype = dst;
                table[c->ChunkId].Archetype = dst;
                c->OrderVersion = gv;
                MarkAllChanged(c, dst->TypeCount, gv);
                AppendChunk(dst, c);
            }
            dst->EntityCount += src->EntityCount;
            src->ChunkCount = 0;
            src->EntityCount = 0;
            if (src->SharedCount != 0) SharedOps.ReleaseArchetypeRefs(w, src);
            if (partial == null) return;

            // Both dst's old partial chunk and src's last chunk may be partial: keep only one partial chunk, last.
            ChunkHeader* last = dst->Chunks[--dst->ChunkCount];
            if (last->Count == cap)
            {
                AppendChunk(dst, last);
                AppendChunk(dst, partial);
                return;
            }
            // move rows from the emptier chunk into the fuller one
            ChunkHeader* from = partial->Count < last->Count ? partial : last;
            ChunkHeader* to = from == partial ? last : partial;
            while (to->Count < cap && from->Count > 0)
            {
                from->Count--;
                CopyRowWithin(w, dst, from, from->Count, to, to->Count);
                to->Count++;
            }
            MarkAllChanged(to, dst->TypeCount, gv);
            if (from->Count == 0)
            {
                AppendChunk(dst, to);
                PoolChunk(w, from);
            }
            else
            {
                AppendChunk(dst, to);   // full now
                AppendChunk(dst, from);  // the only partial chunk, last
            }
        }

        /// <summary>Different-layout move: source chunks are drained in order into dst's tail in contiguous runs.</summary>
        private static void CopyAll(WorldData* w, ArchetypeData* src, ArchetypeEdge* edge, void* value)
        {
            int srcCount = src->ChunkCount;
            // src->Chunks is not touched by NewChunk(dst), and src chunks are pooled only after being drained
            for (int ci = 0; ci < srcCount; ci++)
            {
                ChunkHeader* sc = src->Chunks[ci];
                AppendRows(w, src, sc, 0, sc->Count, edge, value);
                sc->Count = 0;
                PoolChunk(w, sc);
            }
            src->ChunkCount = 0;
            src->EntityCount = 0;
            if (src->SharedCount != 0) SharedOps.ReleaseArchetypeRefs(w, src);
        }

        /// <summary>
        /// Appends rows [<paramref name="from"/>, from + <paramref name="count"/>) of <paramref name="sc"/> to the tail of
        /// the edge's destination in contiguous runs (one memcpy per shared column per run) and repoints the entities. The
        /// source rows are left in place for the caller to drop; buffers the destination lacks are freed.
        /// </summary>
        private static void AppendRows(WorldData* w, ArchetypeData* src, ChunkHeader* sc, int from, int count, ArchetypeEdge* edge, void* value)
        {
            ArchetypeData* dst = edge->Dst;
            uint gv = w->GlobalVersion;
            int cap = dst->ChunkCapacity;
            ColumnCopy* cc = edge->Copies;
            int copies = edge->Count;
            int newOff = edge->NewOffset, newSize = edge->NewSize;
            byte* s = (byte*)sc;
            int done = from, n = from + count;
            while (done < n)
            {
                ChunkHeader* dc;
                int dn = dst->ChunkCount;
                if (dn == 0 || (dc = dst->Chunks[dn - 1])->Count == cap)
                    dc = NewChunk(w, dst);
                byte* d = (byte*)dc;
                int start = dc->Count;
                if (start == 0 && dst->ChunkColumnCount != 0 && src->ChunkColumnCount != 0) ChunkComponentOps.Inherit(src, sc, dst, dc); // chunk components: a new chunk keeps the source chunk's values
                int k = cap - start;
                if (k > n - done) k = n - done;

                for (int i = 0; i < copies; i++)
                {
                    int size = cc[i].Size;
                    Mem.Copy(d + cc[i].DstOffset + start * size, s + cc[i].SrcOffset + done * size, (long)k * size);
                }
                if (newOff >= 0)
                {
                    byte* p = d + newOff + start * newSize;
                    if (value == null) Mem.Clear(p, (long)k * newSize);
                    else for (int r = 0; r < k; r++) Mem.CopySmall(p + r * newSize, value, newSize);
                }
                if (dst->EnableableCount != 0) EnableOps.CopyRange(src, sc, done, dst, dc, start, k);
                if (src->BufferCount != 0)
                    for (int r = 0; r < k; r++) BufferOps.FreeDropped(w, src, dst, sc, done + r);
                int* se = (int*)(s + src->EntityOffset) + done;
                int* de = (int*)(d + dst->EntityOffset) + start;
                Mem.Copy(de, se, (long)k * sizeof(int));
                EntityRecord* table = w->Entities;
                uint loc = Pack(dc->ChunkId, start);
                for (int r = 0; r < k; r++) table[se[r]].Location = loc + (uint)r;

                dc->Count = start + k;
                dst->EntityCount += k;
                dc->OrderVersion = gv;
                MarkAllChanged(dc, dst->TypeCount, gv);
                done += k;
            }
        }

        /// <summary>
        /// Moves the rows of <paramref name="src"/> that pass <paramref name="f"/> (an enabled-state filter resolved for src)
        /// along <paramref name="edge"/> in contiguous runs, like <see cref="MoveAllInArchetype"/> does for a whole archetype
        /// (<paramref name="edge"/> null: destroys them instead; the archetype must hold no cleanup component).
        /// The rows that stay are compacted towards the front in the same pass (a write cursor that never passes the read
        /// position), so each row is copied once and every chunk but the last stays full.
        /// </summary>
        public static void MovePassing(WorldData* w, ArchetypeData* src, ArchetypeEdge* edge, void* value, ArchFilter* f, ulong* mask)
        {
            uint gv = w->GlobalVersion;
            int cap = src->ChunkCapacity;
            int chunkCount = src->ChunkCount;
            int wi = 0, wr = 0;       // write cursor: next free row of the compacted rows that stay
            int markedUpTo = -1;      // chunks up to this index were marked changed for rows written into them
            int moved = 0;
            int* pass = stackalloc int[cap];
            for (int ci = 0; ci < chunkCount; ci++)
            {
                ChunkHeader* c = src->Chunks[ci];
                int n = c->Count;
                int r = EnableOps.Evaluate(f, src, c, mask); // before any row of this chunk is overwritten
                if (r < 0)
                {
                    if (edge != null) AppendRows(w, src, c, 0, n, edge, value);
                    else for (int row = 0; row < n; row++) FreeRowAndIndex(w, src, c, row);
                    moved += n;
                    continue;
                }
                if (r == 0)
                {
                    StayRun(w, src, c, 0, n, ref wi, ref wr, ref markedUpTo, gv);
                    continue;
                }
                // a mixed chunk: gather the passing rows into the destination, then pull the staying rows forward
                int np = 0;
                for (int wd = 0, words = (n + 63) >> 6; wd < words; wd++)
                    for (ulong m = mask[wd]; m != 0; m &= m - 1)
                    {
                        int row = (wd << 6) | Bits.TrailingZeroCount(m);
                        if (row < n) pass[np++] = row;
                    }
                if (edge != null) AppendGather(w, src, c, pass, np, edge, value);
                else for (int p = 0; p < np; p++) FreeRowAndIndex(w, src, c, pass[p]);
                moved += np;
                int next = 0; // first row after the last passing row seen
                for (int p = 0; p <= np; p++)
                {
                    int stop = p < np ? pass[p] : n;
                    if (stop > next) StayRun(w, src, c, next, stop - next, ref wi, ref wr, ref markedUpTo, gv);
                    next = stop + 1;
                }
            }
            // set the counts: full chunks before the cursor, the cursor's chunk partial, the rest emptied
            for (int i = 0; i < wi; i++) src->Chunks[i]->Count = cap;
            if (wi < chunkCount) src->Chunks[wi]->Count = wr;
            for (int i = wi + 1; i < chunkCount; i++) src->Chunks[i]->Count = 0;
            src->EntityCount -= moved;
            if (edge == null) w->EntityCount -= moved;
            if (src->EnableableCount != 0)
                for (int i = 0; i <= wi && i < chunkCount; i++) EnableOps.Recount(src, src->Chunks[i]);
            while (src->ChunkCount > 0 && src->Chunks[src->ChunkCount - 1]->Count == 0) ReleaseLastChunk(w, src);
            if (moved != 0)
            {
                BumpComponentOrder(w, src);
                if (edge != null) BumpComponentOrder(w, edge->Dst);
            }
            w->StructureVersion++;
        }

        /// <summary>Destroy path of <see cref="MovePassing"/>: frees a row's buffers and its entity slot (the row itself is dropped by the compaction).</summary>
        private static void FreeRowAndIndex(WorldData* w, ArchetypeData* a, ChunkHeader* c, int row)
        {
            if (a->BufferCount != 0) BufferOps.FreeRow(w, a, c, row);
            int idx = ((int*)((byte*)c + a->EntityOffset))[row];
            EntityRecord* r = w->Entities + idx;
            r->Version = NextFreeVersion(r->Version);
            int n = w->FreeCount;
            if (n == w->FreeStackCapacity) GrowFreeStack(w, n + 1);
            w->FreeStack[n] = idx;
            w->FreeCount = n + 1;
        }

        /// <summary>Moves a run of staying rows to the write cursor of <see cref="MovePassing"/>, splitting at chunk ends.</summary>
        private static void StayRun(WorldData* w, ArchetypeData* a, ChunkHeader* c, int from, int count, ref int wi, ref int wr, ref int markedUpTo, uint gv)
        {
            int cap = a->ChunkCapacity;
            int end = from + count;
            while (from < end)
            {
                int room = cap - wr;
                int m = end - from < room ? end - from : room;
                ChunkHeader* to = a->Chunks[wi];
                if (to != c || wr != from)
                {
                    MoveRunWithin(w, a, c, from, to, wr, m);
                    if (wi > markedUpTo) { to->OrderVersion = gv; MarkAllChanged(to, a->TypeCount, gv); markedUpTo = wi; }
                }
                from += m;
                wr += m;
                if (wr == cap) { wi++; wr = 0; }
            }
        }

        /// <summary>
        /// <see cref="AppendRows"/> for scattered rows of one chunk (<paramref name="rows"/>, ascending): one pass per column
        /// with small copies, so short runs do not pay a call per run.
        /// </summary>
        private static void AppendGather(WorldData* w, ArchetypeData* src, ChunkHeader* sc, int* rows, int count, ArchetypeEdge* edge, void* value)
        {
            if (count == 0) return;
            ArchetypeData* dst = edge->Dst;
            uint gv = w->GlobalVersion;
            int cap = dst->ChunkCapacity;
            ColumnCopy* cc = edge->Copies;
            int copies = edge->Count;
            int newOff = edge->NewOffset, newSize = edge->NewSize;
            byte* s = (byte*)sc;
            int* sents = (int*)(s + src->EntityOffset);
            int slots = dst->EnableableCount;
            int* srcSlot = stackalloc int[slots > 0 ? slots : 1];
            for (int sl = 0; sl < slots; sl++) srcSlot[sl] = EnableOps.SourceSlot(src, dst, sl);
            EntityRecord* table = w->Entities;
            int done = 0;
            while (done < count)
            {
                ChunkHeader* dc;
                int dn = dst->ChunkCount;
                if (dn == 0 || (dc = dst->Chunks[dn - 1])->Count == cap)
                    dc = NewChunk(w, dst);
                byte* d = (byte*)dc;
                int start = dc->Count;
                if (start == 0 && dst->ChunkColumnCount != 0 && src->ChunkColumnCount != 0) ChunkComponentOps.Inherit(src, sc, dst, dc);
                int k = cap - start;
                if (k > count - done) k = count - done;
                int* rs = rows + done;

                for (int i = 0; i < copies; i++)
                {
                    int size = cc[i].Size;
                    byte* dp = d + cc[i].DstOffset + start * size;
                    byte* sp = s + cc[i].SrcOffset;
                    for (int t = 0; t < k; t++) Mem.CopySmall(dp + t * size, sp + rs[t] * size, size);
                }
                if (newOff >= 0)
                {
                    byte* p = d + newOff + start * newSize;
                    if (value == null) Mem.Clear(p, (long)k * newSize);
                    else for (int t = 0; t < k; t++) Mem.CopySmall(p + t * newSize, value, newSize);
                }
                if (slots != 0)
                {
                    int* dcount = EnableOps.Counts(dst, dc);
                    for (int sl = 0; sl < slots; sl++)
                    {
                        ulong* db = EnableOps.BitsOf(dst, dc, sl);
                        int ss = srcSlot[sl];
                        if (ss < 0) { Bits.SetRange(db, start, k); continue; }
                        ulong* sb = EnableOps.BitsOf(src, sc, ss);
                        int zeros = 0;
                        for (int t = 0; t < k; t++)
                        {
                            int dr = start + t;
                            ulong bit = 1UL << (dr & 63);
                            if (EnableOps.Get(sb, rs[t])) db[dr >> 6] |= bit;
                            else { db[dr >> 6] &= ~bit; zeros++; }
                        }
                        dcount[sl] += zeros;
                    }
                }
                if (src->BufferCount != 0)
                    for (int t = 0; t < k; t++) BufferOps.FreeDropped(w, src, dst, sc, rs[t]);
                int* de = (int*)(d + dst->EntityOffset) + start;
                uint loc = Pack(dc->ChunkId, start);
                for (int t = 0; t < k; t++)
                {
                    int idx = sents[rs[t]];
                    de[t] = idx;
                    table[idx].Location = loc + (uint)t;
                }
                dc->Count = start + k;
                dst->EntityCount += k;
                dc->OrderVersion = gv;
                MarkAllChanged(dc, dst->TypeCount, gv);
                done += k;
            }
        }

        /// <summary>
        /// Copies <paramref name="count"/> rows of one archetype from <paramref name="from"/> at <paramref name="fromRow"/>
        /// to <paramref name="to"/> at <paramref name="toRow"/> (forward compaction: the target never overlaps unread
        /// source rows) and repoints the entities. Enable bits are copied; the caller recounts the chunks afterwards.
        /// </summary>
        private static void MoveRunWithin(WorldData* w, ArchetypeData* a, ChunkHeader* from, int fromRow, ChunkHeader* to, int toRow, int count)
        {
            byte* s = (byte*)from, d = (byte*)to;
            for (int i = 0; i < a->DataColumnCount; i++)
            {
                int col = a->DataColumns[i];
                int size = a->Sizes[col];
                int off = a->Offsets[col];
                Mem.Copy(d + off + toRow * size, s + off + fromRow * size, (long)count * size);
            }
            int* se = (int*)(s + a->EntityOffset) + fromRow;
            int* de = (int*)(d + a->EntityOffset) + toRow;
            Mem.Copy(de, se, (long)count * sizeof(int)); // forward overlap only (target below source): safe for Mem.Copy
            EntityRecord* table = w->Entities;
            uint loc = Pack(to->ChunkId, toRow);
            for (int r = 0; r < count; r++) table[de[r]].Location = loc + (uint)r;
            for (int sl = 0; sl < a->EnableableCount; sl++)
            {
                ulong* sb = EnableOps.BitsOf(a, from, sl);
                ulong* db = EnableOps.BitsOf(a, to, sl);
                for (int r = 0; r < count; r++)
                {
                    int t = toRow + r;
                    ulong bit = 1UL << (t & 63);
                    if (EnableOps.Get(sb, fromRow + r)) db[t >> 6] |= bit;
                    else db[t >> 6] &= ~bit;
                }
            }
        }

        /// <summary>Writes <paramref name="value"/> into the <paramref name="type"/> column of every entity of an archetype.</summary>
        public static void FillColumn(WorldData* w, ArchetypeData* a, ComponentType type, void* value)
        {
            if (type.IsChunkComponent) { ChunkComponentOps.FillChunks(w, a, type, value); return; } // one value per chunk
            int col = ColumnOf(a, type.TypeIndex);
            if (col < 0 || type.Size == 0 || value == null) return;
            int off = a->Offsets[col], size = type.Size;
            uint gv = w->GlobalVersion;
            for (int ci = 0; ci < a->ChunkCount; ci++)
            {
                ChunkHeader* c = a->Chunks[ci];
                byte* p = (byte*)c + off;
                for (int r = 0; r < c->Count; r++) Mem.CopySmall(p + r * size, value, size);
                ((uint*)((byte*)c + ChunkHeader.VersionsOffset))[col] = gv;
            }
        }

        /// <summary>
        /// Adds (<paramref name="add"/> = true) or removes <paramref name="type"/> on every entity matching the query.
        /// Entities that already have it (add) keep their archetype; their value is overwritten when
        /// <paramref name="value"/> is not null, like a per-entity add of a present component.
        /// </summary>
        public static void ChangeComponentForQuery(WorldData* w, QueryData* q, uint since, ComponentType type, void* value, bool add)
        {
            if (type.TypeIndex <= 0) throw new ArgumentException("Invalid component type (TypeIndex 0).");
            if (type.IsBuffer && value != null) ThrowBufferValue();
            if (type.TypeIndex == w->CleanupEntityType) ThrowCleanupEntityTag();
            if (add && type.IsShared) { SharedOps.ChangeForQuery(w, q, since, type, value, addMissing: true); return; } // interned value -> variant archetypes
            UpdateMatches(w, q);
            int n = q->MatchCount;
            if (n == 0) return;
            // snapshot: moving entities can create archetypes that the query matches
            long bytes = (long)n * sizeof(void*);
            var snapshot = (ArchetypeData**)Mem.Alloc(w->Allocator, bytes);
            Mem.Copy(snapshot, q->Matches, bytes);
            byte* scratch = stackalloc byte[EnableOps.ScratchBytes];
            var filter = (ArchFilter*)scratch;
            var mask = (ulong*)Mem.AlignUp8(scratch + sizeof(ArchFilter));
            if (q->ChangeCount != 0)
            {
                // moves mark the chunks they land in, which could make a later archetype's untouched rows pass the change
                // filter: decide what passes before anything moves
                try
                {
                    if (JobSync.Pending(w)) JobSync.Archetypes(w, snapshot, n, type.TypeIndex);
                    ChangeComponentForChangeFiltered(w, q, since, snapshot, n, filter, mask, type, value, add);
                }
                finally { Mem.Free(w->Allocator, snapshot, bytes); }
                return;
            }
            try
            {
                if (JobSync.Pending(w)) JobSync.Archetypes(w, snapshot, n, type.TypeIndex);
                if (add) CheckBulkAddForCleanup(w, q, snapshot, n, type, filter, mask);
                for (int i = 0; i < n; i++)
                {
                    ArchetypeData* a = snapshot[i];
                    if (a->EntityCount == 0) continue;
                    if (HasFilter(q, a))
                    {
                        EnableOps.Resolve(q, a, filter, since);
                        if (!AllRowsPass(a, filter, mask))
                        {
                            // some rows are filtered out by enabled state: move the passing rows in runs when the change is a
                            // plain move, otherwise change the passing entities one by one
                            bool present = OffsetOf(a, type.TypeIndex) >= 0;
                            if (add && !present && !type.IsChunkComponent)
                                MovePassing(w, a, GetAddEdge(w, a, type), value, filter, mask);
                            else if (!add && present && GetRemoveEdge(w, a, type)->Dst->IsCleanupEmpty == 0)
                                MovePassing(w, a, GetRemoveEdge(w, a, type), null, filter, mask);
                            else if (add || present)
                                ForEachPassing(w, a, filter, mask, type, value, add ? 1 : 2);
                            continue;
                        }
                    }
                    bool has = OffsetOf(a, type.TypeIndex) >= 0;
                    if (add)
                    {
                        if (has) FillColumn(w, a, type, value);
                        else if (type.IsChunkComponent) ChunkComponentOps.AddToArchetype(w, a, type, value); // value goes to the receiving chunks
                        else MoveAllInArchetype(w, a, GetAddEdge(w, a, type), value);
                    }
                    else if (has)
                    {
                        ArchetypeEdge* edge = GetRemoveEdge(w, a, type);
                        MoveAllInArchetype(w, a, edge, null);
                        if (edge->Dst->IsCleanupEmpty != 0) DestroyAllInArchetype(w, edge->Dst); // last cleanup component removed
                    }
                }
            }
            finally
            {
                Mem.Free(w->Allocator, snapshot, bytes);
            }
        }

        /// <summary>
        /// <see cref="ChangeComponentForQuery"/> for a query with a change filter. Moves mark the chunks they land in, so
        /// the order matters: archetypes that already have the type (add) are set in place first, then rows move. A move's
        /// source never has the type (add) or always has it (remove) and its destination the opposite, so no move lands in
        /// an archetype that is still to be evaluated as a source, and partial sources move their passing rows in one pass.
        /// Cases a plain move does not cover (chunk components, removing the last cleanup component) are listed per entity
        /// before anything changes and applied last.
        /// </summary>
        private static void ChangeComponentForChangeFiltered(WorldData* w, QueryData* q, uint since, ArchetypeData** snapshot, int n,
            ArchFilter* filter, ulong* mask, ComponentType type, void* value, bool add)
        {
            const byte Whole = 1, PerEntity = 2, InPlace = 3, Rows = 4;
            long total = 0;
            for (int i = 0; i < n; i++) total += snapshot[i]->EntityCount;
            long listBytes = Math.Max(1, total) * sizeof(Entity);
            long kindBytes = n;
            long rangeBytes = 2L * n * sizeof(int);
            var list = (Entity*)Mem.Alloc(w->Allocator, listBytes);
            var kind = (byte*)Mem.AllocZeroed(w->Allocator, kindBytes);
            var range = (int*)Mem.AllocZeroed(w->Allocator, rangeBytes); // [2i] first, [2i + 1] end of archetype i's entities in list
            try
            {
                int count = 0;
                for (int i = 0; i < n; i++)
                {
                    ArchetypeData* a = snapshot[i];
                    if (a->EntityCount == 0) continue;
                    EnableOps.Resolve(q, a, filter, since);
                    bool has = OffsetOf(a, type.TypeIndex) >= 0;
                    if (!add && !has) continue;
                    // a non-cleanup add must not reach a destroyed (cleanup-pending) entity: check before anything moves
                    bool cleanupBlocks = add && a->HasCleanupTag != 0 && !has
                        && GetAddEdge(w, a, type)->Dst->CleanupCount == a->CleanupCount;
                    if (AllRowsPass(a, filter, mask))
                    {
                        if (cleanupBlocks) ThrowAddToCleanupEntity();
                        kind[i] = Whole;
                        continue;
                    }
                    byte k;
                    if (add && has) k = InPlace;
                    else if (add && !type.IsChunkComponent) k = Rows;
                    else if (!add && GetRemoveEdge(w, a, type)->Dst->IsCleanupEmpty == 0) k = Rows;
                    else k = PerEntity;
                    range[2 * i] = count;
                    for (int ci = 0; ci < a->ChunkCount; ci++)
                    {
                        ChunkHeader* c = a->Chunks[ci];
                        int r = EnableOps.Evaluate(filter, a, c, mask);
                        if (r == 0) continue;
                        if (cleanupBlocks) ThrowAddToCleanupEntity();
                        kind[i] = k;
                        if (k == Rows) break; // MovePassing evaluates the chunks itself
                        int* ents = (int*)((byte*)c + a->EntityOffset);
                        for (int row = 0; row < c->Count; row++)
                        {
                            if (r > 0 && !EnableOps.Get(mask, row)) continue;
                            int idx = ents[row];
                            list[count++] = new Entity(idx, w->Entities[idx].Version);
                        }
                    }
                    range[2 * i + 1] = count;
                }
                // in place: archetypes that keep their rows (add of a present type)
                for (int i = 0; i < n; i++)
                {
                    ArchetypeData* a = snapshot[i];
                    if (!add || OffsetOf(a, type.TypeIndex) < 0) continue;
                    if (kind[i] == Whole) FillColumn(w, a, type, value);
                    else if (kind[i] == InPlace)
                        for (int e = range[2 * i]; e < range[2 * i + 1]; e++) AddComponent(w, list[e], type, value);
                }
                // moves
                for (int i = 0; i < n; i++)
                {
                    ArchetypeData* a = snapshot[i];
                    bool has = OffsetOf(a, type.TypeIndex) >= 0;
                    if (add == has) continue;
                    if (kind[i] == Whole)
                    {
                        if (add)
                        {
                            if (type.IsChunkComponent) ChunkComponentOps.AddToArchetype(w, a, type, value); // value goes to the receiving chunks
                            else MoveAllInArchetype(w, a, GetAddEdge(w, a, type), value);
                        }
                        else
                        {
                            ArchetypeEdge* edge = GetRemoveEdge(w, a, type);
                            MoveAllInArchetype(w, a, edge, null);
                            if (edge->Dst->IsCleanupEmpty != 0) DestroyAllInArchetype(w, edge->Dst); // last cleanup component removed
                        }
                    }
                    else if (kind[i] == Rows)
                    {
                        EnableOps.Resolve(q, a, filter, since); // unchanged since it was classified: nothing has landed in it
                        MovePassing(w, a, add ? GetAddEdge(w, a, type) : GetRemoveEdge(w, a, type), add ? value : null, filter, mask);
                    }
                }
                // per entity: what a plain move does not cover
                for (int i = 0; i < n; i++)
                {
                    if (kind[i] != PerEntity) continue;
                    for (int e = range[2 * i]; e < range[2 * i + 1]; e++)
                    {
                        if (add) AddComponent(w, list[e], type, value);
                        else RemoveComponent(w, list[e], type);
                    }
                }
            }
            finally
            {
                Mem.Free(w->Allocator, range, rangeBytes);
                Mem.Free(w->Allocator, kind, kindBytes);
                Mem.Free(w->Allocator, list, listBytes);
            }
        }

        /// <summary>True when the filter lets every row of every chunk of <paramref name="a"/> through.</summary>
        public static bool AllRowsPass(ArchetypeData* a, ArchFilter* f, ulong* mask)
        {
            if (f->Active == 0) return true;
            for (int ci = 0; ci < a->ChunkCount; ci++)
                if (EnableOps.Evaluate(f, a, a->Chunks[ci], mask) != -1) return false;
            return true;
        }

        /// <summary>
        /// Applies a per-entity operation to the rows of <paramref name="a"/> that pass the filter: 1 = add
        /// <paramref name="type"/>, 2 = remove it, 3 = destroy. The entities are collected first, since every change moves rows.
        /// </summary>
        public static void ForEachPassing(WorldData* w, ArchetypeData* a, ArchFilter* f, ulong* mask, ComponentType type, void* value, int op)
        {
            int total = a->EntityCount;
            long bytes = (long)total * sizeof(Entity);
            var list = (Entity*)Mem.Alloc(w->Allocator, bytes);
            try
            {
                int n = 0;
                for (int ci = 0; ci < a->ChunkCount; ci++)
                {
                    ChunkHeader* c = a->Chunks[ci];
                    int r = EnableOps.Evaluate(f, a, c, mask);
                    if (r == 0) continue;
                    int* ents = (int*)((byte*)c + a->EntityOffset);
                    for (int i = 0; i < c->Count; i++)
                    {
                        if (r > 0 && !EnableOps.Get(mask, i)) continue;
                        int idx = ents[i];
                        list[n++] = new Entity(idx, w->Entities[idx].Version);
                    }
                }
                for (int i = 0; i < n; i++)
                {
                    if (op == 1) AddComponent(w, list[i], type, value);
                    else if (op == 2) RemoveComponent(w, list[i], type);
                    else if (TryGetRecord(w, list[i]) != null) DestroyEntity(w, list[i]); // may have gone with a linked group
                }
            }
            finally
            {
                Mem.Free(w->Allocator, list, bytes);
            }
        }

        /// <summary>Destroys every entity matching the query (respecting enabled-state and change filters).</summary>
        public static void DestroyForQuery(WorldData* w, QueryData* q, uint since)
        {
            UpdateMatches(w, q);
            if (JobSync.Pending(w)) JobSync.Archetypes(w, q->Matches, q->MatchCount, 0);
            byte* scratch = stackalloc byte[EnableOps.ScratchBytes];
            var filter = (ArchFilter*)scratch;
            var mask = (ulong*)Mem.AlignUp8(scratch + sizeof(ArchFilter));
            for (int i = 0; i < q->MatchCount; i++)
            {
                ArchetypeData* a = q->Matches[i];
                if (a->EntityCount == 0) continue;
                if (HasFilter(q, a))
                {
                    EnableOps.Resolve(q, a, filter, since);
                    if (!AllRowsPass(a, filter, mask))
                    {
                        if (a->CleanupCount == 0 && (a->BufferCount == 0 || ColumnOf(a, w->LinkedGroupTypeIndex) < 0))
                            MovePassing(w, a, null, null, filter, mask); // plain entities: drop the passing rows in one pass
                        else
                            ForEachPassing(w, a, filter, mask, default, null, 3);
                        continue;
                    }
                }
                if (a->BufferCount != 0 && ColumnOf(a, w->LinkedGroupTypeIndex) >= 0)
                    PrefabOps.DestroyAllWithGroups(w, a);
                else
                    DestroyAllInArchetype(w, a);
            }
        }

        // ------------------------------------------------------------------ queries

        public static QueryData* GetOrCreateQuery(WorldData* w, QueryDesc desc)
        {
            desc.Normalize();
            if (desc.SharedFilterCount != 0) return SharedOps.GetOrCreateFiltered(w, desc); // a variant of the unfiltered query
            for (int i = 0; i < w->QueryCount; i++)
            {
                if (w->Queries[i]->Desc.EqualsNormalized(desc))
                    return w->Queries[i];
            }

            QueryData* q = NewQuery(w, desc);
            if (w->QueryCount == w->QueryCapacity)
            {
                int newCap = w->QueryCapacity * 2;
                void* table = w->Allocator.Allocate((nuint)((long)newCap * sizeof(void*)), 16);
                if (table == null)
                {
                    // The old table still owns its existing queries; the new one has not been published.
                    Mem.Free(w->Allocator, q, q->BlockBytes, 64);
                    Mem.ThrowOom();
                }
                Mem.Copy(table, w->Queries, (long)w->QueryCount * sizeof(void*));
                Mem.Free(w->Allocator, w->Queries, (long)w->QueryCapacity * sizeof(void*));
                w->Queries = (QueryData**)table;
                w->QueryCapacity = newCap;
            }
            w->Queries[w->QueryCount++] = q;
            UpdateMatches(w, q);
            return q;
        }

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowWithDisabled(int typeIndex)
        {
            ThrowWithDisabledByName(typeIndex);
            throw new ArgumentException("WithDisabled: the component is not enableable (IEnableableComponent).");
        }

        [BurstDiscard]
        private static void ThrowWithDisabledByName(int typeIndex)
            => throw new ArgumentException($"WithDisabled: {ComponentType.GetManagedType(typeIndex)?.Name ?? typeIndex.ToString()} is not enableable (IEnableableComponent).");

        /// <summary>Allocates and initialises a query for a normalized description (not registered, no matches yet).</summary>
        public static QueryData* NewQuery(WorldData* w, in QueryDesc desc)
        {
            bool ignore = (desc.Options & QueryOptions.IgnoreEnabledState) != 0;
            if (!ignore)
            {
                // Validate before taking ownership of a native query block.
                for (int i = 0; i < desc.DisabledCount; i++)
                {
                    int t = desc.GetDisabled(i);
                    if (!IsEnableable(t)) ThrowWithDisabled(t);
                }
            }
            int maxType = desc.MaxTypeIndex();
            // Prefab entities are left out unless the query names Prefab or asks for them (QueryOptions.IncludePrefab)
            bool excludePrefab = (desc.Options & QueryOptions.IncludePrefab) == 0 && !desc.Mentions(w->PrefabTypeIndex);
            if (excludePrefab && w->PrefabTypeIndex > maxType) maxType = w->PrefabTypeIndex;
            bool excludeDisabled = w->DisabledTypeIndex >= 0 && (desc.Options & QueryOptions.IncludeDisabled) == 0 && !desc.Mentions(w->DisabledTypeIndex);
            if (excludeDisabled && w->DisabledTypeIndex > maxType) maxType = w->DisabledTypeIndex;
            int words = (maxType >> 6) + 1;
            long bytes = Mem.AlignUp(sizeof(QueryData), 16) + 3L * words * sizeof(ulong);
            var q = (QueryData*)Mem.AllocZeroed(w->Allocator, bytes, 64);
            q->BlockBytes = (int)bytes;
            q->Desc = desc;
            q->MaskWords = words;
            ulong* m = (ulong*)((byte*)q + Mem.AlignUp(sizeof(QueryData), 16));
            q->All = m;
            q->None = m + words;
            q->Any = m + 2 * words;
            for (int i = 0; i < desc.AllCount; i++)
            {
                int t = desc.GetAll(i);
                q->All[t >> 6] |= 1UL << (t & 63);
                if (!ignore && IsEnableable(t)) AddFilter(q, t, EnableOps.KindEnabled);
            }
            for (int i = 0; i < desc.DisabledCount; i++)
            {
                int t = desc.GetDisabled(i);
                q->All[t >> 6] |= 1UL << (t & 63);
                if (!ignore) AddFilter(q, t, EnableOps.KindDisabled);
            }
            for (int i = 0; i < desc.PresentCount; i++) { int t = desc.GetPresent(i); q->All[t >> 6] |= 1UL << (t & 63); }
            for (int i = 0; i < desc.NoneCount; i++)
            {
                int t = desc.GetNone(i);
                if (!ignore && IsEnableable(t)) AddFilter(q, t, EnableOps.KindDisabled);
                else q->None[t >> 6] |= 1UL << (t & 63);
            }
            for (int i = 0; i < desc.AbsentCount; i++)
            {
                int t = desc.GetAbsent(i);
                q->None[t >> 6] |= 1UL << (t & 63);
            }
            for (int i = 0; i < desc.AnyCount; i++)
            {
                int t = desc.GetAny(i);
                q->Any[t >> 6] |= 1UL << (t & 63);
                if (!ignore && IsEnableable(t)) q->HasEnableableAny = 1;
            }
            if (excludePrefab) q->None[w->PrefabTypeIndex >> 6] |= 1UL << (w->PrefabTypeIndex & 63);
            if (excludeDisabled) q->None[w->DisabledTypeIndex >> 6] |= 1UL << (w->DisabledTypeIndex & 63);
            for (int i = 0; i < desc.ChangeFilterCount; i++) q->ChangeType[q->ChangeCount++] = desc.GetChangeFilter(i);
            q->OrderFilter = desc.OrderFilter;
            q->HasAny = desc.AnyCount > 0 ? 1 : 0;
            q->FlatStructureVersion = -1;
            return q;
        }

        private static bool IsEnableable(int typeIndex) => (TypeRegistry.GetInfo(typeIndex) & ComponentType.FlagEnableable) != 0;

        private static void AddFilter(QueryData* q, int typeIndex, byte kind)
        {
            q->FilterType[q->FilterCount] = typeIndex;
            q->FilterKind[q->FilterCount] = kind;
            q->FilterCount++;
        }

        /// <summary>
        /// True when the query filters chunks or rows of <paramref name="a"/>: enable bits, or a change filter (some chunk may
        /// still pass whole).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool HasFilter(QueryData* q, ArchetypeData* a)
            => q->ChangeCount != 0 || q->OrderFilter != 0 || ((q->FilterCount | q->HasEnableableAny) != 0 && a->EnableableCount != 0);

        /// <summary>
        /// Job-callable: true when the chunk passes the query's change filter against <paramref name="since"/>: one of the
        /// change-filter columns the archetype has changed after it (wrap-around safe). True without a change filter.
        /// </summary>
        public static bool ChunkPassesChange(QueryData* q, ArchetypeData* a, ChunkHeader* c, uint since)
        {
            if (q->ChangeCount == 0 && q->OrderFilter == 0) return true;
            if (q->OrderFilter != 0 && (int)(c->OrderVersion - since) > 0) return true;
            uint* versions = (uint*)((byte*)c + ChunkHeader.VersionsOffset);
            for (int i = 0; i < q->ChangeCount; i++)
            {
                int col = ColumnOf(a, q->ChangeType[i]);
                if (col >= 0 && (int)(versions[col] - since) > 0) return true;
            }
            return false;
        }

        public static void FreeQuery(WorldData* w, QueryData* q)
        {
            SharedOps.FreeVariants(w, q); // filtered variants owned by this query
            SharedOps.FreeBindings(w, q);
            Mem.Free(w->Allocator, q->Matches, (long)q->MatchCapacity * sizeof(void*));
            Mem.Free(w->Allocator, q->FlatChunks, (long)q->FlatCapacity * sizeof(void*));
            Mem.Free(w->Allocator, q, q->BlockBytes, 64);
        }

        public static bool Matches(QueryData* q, ArchetypeData* a)
        {
            if (q->Desc.SharedFilterCount != 0 && !SharedOps.PassesFilters(q, a)) return false; // shared component values
            bool any = false;
            for (int i = 0; i < q->MaskWords; i++)
            {
                ulong am = i < a->MaskWords ? a->Mask[i] : 0;
                ulong all = q->All[i];
                if ((am & all) != all) return false;
                if ((am & q->None[i]) != 0) return false;
                any |= (am & q->Any[i]) != 0;
            }
            return q->HasAny == 0 || any;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void UpdateMatches(WorldData* w, QueryData* q)
        {
            if (q->ArchetypesSeen != w->ArchetypeCount)
                UpdateMatchesSlow(w, q);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void UpdateMatchesSlow(WorldData* w, QueryData* q)
        {
            while (q->ArchetypesSeen < w->ArchetypeCount)
            {
                ArchetypeData* a = w->Archetypes[q->ArchetypesSeen++];
                if (!Matches(q, a)) continue;
                if (q->MatchCount == q->MatchCapacity)
                {
                    int newCap = q->MatchCapacity == 0 ? 8 : q->MatchCapacity * 2;
                    q->Matches = (ArchetypeData**)Mem.Realloc(w->Allocator, q->Matches,
                        (long)q->MatchCapacity * sizeof(void*), (long)newCap * sizeof(void*), (long)q->MatchCount * sizeof(void*));
                    q->MatchCapacity = newCap;
                }
                q->Matches[q->MatchCount++] = a;
            }
        }

        /// <summary>Rebuilds the flat chunk list of a query when the world's structure changed since the last build.</summary>
        public static int UpdateChunkCache(WorldData* w, QueryData* q)
        {
            UpdateMatches(w, q);
            if (q->FlatStructureVersion == w->StructureVersion)
                return q->FlatCount;

            int total = 0;
            for (int i = 0; i < q->MatchCount; i++) total += q->Matches[i]->ChunkCount;
            if (total > q->FlatCapacity)
            {
                int newCap = Math.Max(total, q->FlatCapacity * 2);
                Mem.Free(w->Allocator, q->FlatChunks, (long)q->FlatCapacity * sizeof(void*));
                q->FlatChunks = (ChunkHeader**)Mem.Alloc(w->Allocator, (long)newCap * sizeof(void*));
                q->FlatCapacity = newCap;
            }
            int k = 0;
            for (int i = 0; i < q->MatchCount; i++)
            {
                ArchetypeData* a = q->Matches[i];
                for (int c = 0; c < a->ChunkCount; c++) q->FlatChunks[k++] = a->Chunks[c];
            }
            q->FlatCount = k;
            q->FlatStructureVersion = w->StructureVersion;
            return k;
        }
    }
}
