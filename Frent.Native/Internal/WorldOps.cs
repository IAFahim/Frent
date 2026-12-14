using System;
using System.Runtime.CompilerServices;

namespace Frent.Native
{
    /// <summary>All world mutation logic, as static functions over <see cref="WorldData"/>*.</summary>
    internal static unsafe class WorldOps
    {
        public const int ChunkSize = 16 * 1024;
        public const int MaxComponentsPerArchetype = 128;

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

            // archetype 0: no components
            GetOrCreateArchetypeSorted(w, null, 0);
            return w;
        }

        public static void DestroyWorld(WorldData* w)
        {
            NativeAllocator a = w->Allocator;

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
                FreeEdges(a, ref arch->AddEdges);
                FreeEdges(a, ref arch->RemoveEdges);
                Mem.Free(a, arch->Chunks, (long)arch->ChunkListCapacity * sizeof(void*));
                Mem.Free(a, arch, arch->BlockBytes, 64);
            }
            Mem.Free(a, w->Archetypes, (long)w->ArchetypeCapacity * sizeof(void*));
            w->ArchetypeByHash.Dispose(a);

            Mem.Free(a, w->FreeStack, (long)w->FreeStackCapacity * sizeof(int), TableAlign((long)w->FreeStackCapacity * sizeof(int)));
            Mem.Free(a, w->Entities, (long)w->EntityCapacity * sizeof(EntityRecord), TableAlign((long)w->EntityCapacity * sizeof(EntityRecord)));
            Mem.Free(a, w, sizeof(WorldData), 64);
        }

        /// <summary>
        /// Releases every slab whose carved chunks are all in the free pool. Chunk ids of released chunks are recycled.
        /// </summary>
        private static void FreeEdges(in NativeAllocator a, ref IntMap map)
        {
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

        private static int HashTypes(ComponentType* sorted, int count)
        {
            uint h = 0x811C9DC5u ^ (uint)count;
            for (int i = 0; i < count; i++)
            {
                h ^= (uint)sorted[i].TypeIndex;
                h *= 0x01000193u;
                h ^= h >> 15;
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

        public static ArchetypeData* GetOrCreateArchetypeSorted(WorldData* w, ComponentType* sorted, int count)
        {
            int hash = HashTypes(sorted, count);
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
                        }
                        if (same) return a;
                    }
                    idx = a->NextSameHash;
                }
            }

            ArchetypeData* created = CreateArchetype(w, sorted, count, hash);
            created->NextSameHash = (int)(w->ArchetypeByHash.TryGet(hash, out long prev) ? prev : -1);
            w->ArchetypeByHash.Set(w->Allocator, hash, created->Index);
            return created;
        }

        private static ArchetypeData* CreateArchetype(WorldData* w, ComponentType* sorted, int count, int hash)
        {
            int maxType = count == 0 ? 0 : sorted[count - 1].TypeIndex;
            int lookupLen = Math.Max(TypeRegistry.Count, maxType) + 1;
            int maskWords = (maxType >> 6) + 1;
            int dataCols = 0;
            for (int i = 0; i < count; i++) if (sorted[i].Size > 0) dataCols++;

            // one block: header + 5 int arrays [count] + DataColumns + 2 int arrays [lookupLen] + mask
            long bytes = Mem.AlignUp(sizeof(ArchetypeData), 16)
                + 5L * count * sizeof(int) + (long)dataCols * sizeof(int)
                + 2L * lookupLen * sizeof(int)
                + 8 + (long)maskWords * sizeof(ulong);
            var a = (ArchetypeData*)Mem.AllocZeroed(w->Allocator, bytes, 64);
            a->BlockBytes = (int)bytes;
            byte* p = (byte*)a + Mem.AlignUp(sizeof(ArchetypeData), 16);
            a->Types = (int*)p; p += count * sizeof(int);
            a->Sizes = (int*)p; p += count * sizeof(int);
            a->Aligns = (int*)p; p += count * sizeof(int);
            a->Offsets = (int*)p; p += count * sizeof(int);
            p += count * sizeof(int); // spare
            a->DataColumns = (int*)p; p += dataCols * sizeof(int);
            a->OffsetByType = (int*)p; p += lookupLen * sizeof(int);
            a->ColumnByType = (int*)p; p += lookupLen * sizeof(int);
            p = (byte*)(((nuint)p + 7) & ~(nuint)7);
            a->Mask = (ulong*)p;

            a->TypeCount = count;
            a->DataColumnCount = dataCols;
            a->TypeLookupLength = lookupLen;
            a->MaskWords = maskWords;
            a->Hash = hash;
            a->NextSameHash = -1;

            int rowSize = sizeof(Entity);
            int d = 0;
            for (int i = 0; i < count; i++)
            {
                a->Types[i] = sorted[i].TypeIndex;
                a->Sizes[i] = sorted[i].Size;
                a->Aligns[i] = sorted[i].Alignment;
                rowSize += sorted[i].Size;
                if (sorted[i].Size > 0) a->DataColumns[d++] = i;
                a->Mask[sorted[i].TypeIndex >> 6] |= 1UL << (sorted[i].TypeIndex & 63);
            }
            for (int i = 0; i < lookupLen; i++)
            {
                a->OffsetByType[i] = -1;
                a->ColumnByType[i] = -1;
            }

            a->EntityOffset = Mem.AlignUp(ChunkHeader.VersionsOffset + count * sizeof(uint), 16);
            int available = ChunkSize - a->EntityOffset;
            int cap = available / rowSize;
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

        private static bool Layout(ArchetypeData* a, int cap, bool apply)
        {
            int cur = a->EntityOffset + cap * sizeof(Entity);
            for (int i = 0; i < a->TypeCount; i++)
            {
                int size = a->Sizes[i];
                if (size == 0)
                {
                    if (apply) a->Offsets[i] = a->EntityOffset;
                    continue;
                }
                int colBytes = size * cap;
                int align = colBytes >= 1024 ? 64 : 16;
                if (a->Aligns[i] > align) align = a->Aligns[i];
                cur = Mem.AlignUp(cur, align);
                if (apply) a->Offsets[i] = cur;
                cur += colBytes;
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
            => new ComponentType(a->Types[column], a->Sizes[column], a->Aligns[column]);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ArchetypeEdge* GetAddEdge(WorldData* w, ArchetypeData* src, ComponentType type)
        {
            if (src->AddEdges.TryGet(type.TypeIndex, out long v))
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
            int k = 0;
            bool inserted = false;
            for (int i = 0; i < n; i++)
            {
                if (!inserted && type.TypeIndex < src->Types[i])
                {
                    types[k++] = type;
                    inserted = true;
                }
                types[k++] = GetComponentType(src, i);
            }
            if (!inserted) types[k++] = type;
            ArchetypeData* dst = GetOrCreateArchetypeSorted(w, types, k);
            LinkEdges(w, src, dst, type.TypeIndex);
            src->AddEdges.TryGet(type.TypeIndex, out long v);
            return (ArchetypeEdge*)v;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ArchetypeEdge* GetRemoveEdge(WorldData* w, ArchetypeData* src, ComponentType type)
        {
            if (src->RemoveEdges.TryGet(type.TypeIndex, out long v))
                return (ArchetypeEdge*)v;
            return GetRemoveEdgeSlow(w, src, type);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static ArchetypeEdge* GetRemoveEdgeSlow(WorldData* w, ArchetypeData* src, ComponentType type)
        {
            int n = src->TypeCount;
            ComponentType* types = stackalloc ComponentType[n == 0 ? 1 : n];
            int k = 0;
            for (int i = 0; i < n; i++)
            {
                if (src->Types[i] != type.TypeIndex)
                    types[k++] = GetComponentType(src, i);
            }
            ArchetypeData* dst = GetOrCreateArchetypeSorted(w, types, k);
            LinkEdges(w, dst, src, type.TypeIndex);
            src->RemoveEdges.TryGet(type.TypeIndex, out long v);
            return (ArchetypeEdge*)v;
        }

        /// <summary>Creates both edges between <paramref name="small"/> and <paramref name="big"/> = small + type.</summary>
        private static void LinkEdges(WorldData* w, ArchetypeData* small, ArchetypeData* big, int typeIndex)
        {
            if (!small->AddEdges.TryGet(typeIndex, out _))
                small->AddEdges.Set(w->Allocator, typeIndex, (long)BuildEdge(w, small, big));
            if (!big->RemoveEdges.TryGet(typeIndex, out _))
                big->RemoveEdges.Set(w->Allocator, typeIndex, (long)BuildEdge(w, big, small));
        }

        private static ArchetypeEdge* BuildEdge(WorldData* w, ArchetypeData* src, ArchetypeData* dst)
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
            return e;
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

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void MarkAllChanged(ChunkHeader* c, int typeCount, uint version)
        {
            uint* v = (uint*)((byte*)c + ChunkHeader.VersionsOffset);
            for (int i = 0; i < typeCount; i++) v[i] = version;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static ChunkHeader* NewChunk(WorldData* w, ArchetypeData* a)
        {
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
                    if (w->ChunkTableCount == w->ChunkTableCapacity)
                    {
                        int newCap = w->ChunkTableCapacity * 2;
                        w->ChunkTable = (ChunkSlot*)Mem.Realloc(w->Allocator, w->ChunkTable,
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
            MarkAllChanged(c, a->TypeCount, w->GlobalVersion);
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

        private static void ReleaseLastChunk(WorldData* w, ArchetypeData* a)
        {
            ChunkHeader* c = a->Chunks[--a->ChunkCount];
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
                Entity moved = ((Entity*)(src + a->EntityOffset))[lastRow];
                ((Entity*)(dst + a->EntityOffset))[row] = moved;
                EntityRecord* r = w->Entities + moved.Index;
                r->ChunkId = c->ChunkId;
                r->IndexInChunk = row;
                MarkAllChanged(c, a->TypeCount, w->GlobalVersion);
            }
            last->Count = lastRow;
            a->EntityCount--;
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
        public static void ThrowDead(Entity e) => throw DeadException(e);

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        public static void ThrowMissing(Entity e, int typeIndex) => throw MissingException(e, typeIndex);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Exception DeadException(Entity e) => new InvalidOperationException($"Entity {e} does not exist.");

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Exception MissingException(Entity e, int typeIndex)
            => new InvalidOperationException($"Entity {e} has no component {ComponentType.GetManagedType(typeIndex)?.Name ?? typeIndex.ToString()}.");

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void GrowEntities(WorldData* w, int needed)
        {
            int newCap = w->EntityCapacity;
            while (newCap < needed) newCap = newCap <= 1 << 29 ? newCap * 2 : int.MaxValue;
            long oldBytes = (long)w->EntityCapacity * sizeof(EntityRecord);
            long newBytes = (long)newCap * sizeof(EntityRecord);
            var table = (EntityRecord*)Mem.Alloc(w->Allocator, newBytes, TableAlign(newBytes));
            Mem.Copy(table, w->Entities, (long)w->EntityHighWater * sizeof(EntityRecord));
            Mem.Free(w->Allocator, w->Entities, oldBytes, TableAlign(oldBytes));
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
            r->ChunkId = -1;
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
            int idx = AllocEntityIndex(w, out int version);
            ChunkHeader* c = AddRow(w, a, out row);
            var e = new Entity(idx, version);
            byte* cb = (byte*)c;
            ((Entity*)(cb + a->EntityOffset))[row] = e;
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
            EntityRecord* r = w->Entities + idx;
            r->ChunkId = c->ChunkId;
            r->IndexInChunk = row;
            r->Version = version;
            w->EntityCount++;
            chunk = c;
            return e;
        }

        public static void CreateEntities(WorldData* w, ArchetypeData* a, Entity* output, int count)
        {
            if (count <= 0) return;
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

                for (int i = 0; i < a->DataColumnCount; i++)
                {
                    int col = a->DataColumns[i];
                    int size = a->Sizes[col];
                    Mem.Clear(cb + a->Offsets[col] + start * size, (long)take * size);
                }

                Entity* ents = (Entity*)(cb + a->EntityOffset) + start;
                int chunkId = c->ChunkId;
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
                        var e = new Entity(idx, -r->Version);
                        r->Version = e.Version;
                        r->ChunkId = chunkId;
                        r->IndexInChunk = start + i0;
                        ents[i0] = e;
                        if (output != null) output[done + i0] = e;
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
                    rp->ChunkId = chunkId;
                    rp->IndexInChunk = start + i;
                    rp->Version = 1;
                    var e = new Entity(idx, 1);
                    ents[i] = e;
                    if (outp != null) outp[i] = e;
                }
                w->EntityHighWater = hw + (take - i0);

                c->Count = start + take;
                a->EntityCount += take;
                w->EntityCount += take;
                MarkAllChanged(c, a->TypeCount, gv);
                done += take;
            }
        }

        public static void DestroyEntity(WorldData* w, Entity e)
        {
            EntityRecord* r = GetRecordChecked(w, e);
            ChunkSlot slot = w->ChunkTable[r->ChunkId];
            RemoveRow(w, slot.Archetype, slot.Chunk, r->IndexInChunk);
            FreeEntityIndex(w, r, e.Index);
        }

        /// <summary>Destroys every entity of an archetype without moving any data.</summary>
        public static void DestroyAllInArchetype(WorldData* w, ArchetypeData* a)
        {
            int total = a->EntityCount;
            if (w->FreeCount + total > w->FreeStackCapacity) GrowFreeStack(w, w->FreeCount + total);
            EntityRecord* table = w->Entities;
            int* stack = w->FreeStack + w->FreeCount;
            // push in reverse so slots are handed out again in their original order
            for (int ci = a->ChunkCount - 1; ci >= 0; ci--)
            {
                ChunkHeader* c = a->Chunks[ci];
                Entity* ents = (Entity*)((byte*)c + a->EntityOffset);
                for (int i = c->Count - 1; i >= 0; i--)
                {
                    int idx = ents[i].Index;
                    EntityRecord* r = table + idx;
                    r->Version = NextFreeVersion(r->Version);
                    r->ChunkId = -1;
                    *stack++ = idx;
                }
            }
            w->FreeCount += total;
            w->EntityCount -= total;
            while (a->ChunkCount > 0)
                ReleaseLastChunk(w, a);
            a->EntityCount = 0;
        }

        /// <summary>Moves an entity's row along a cached edge, copying the shared columns with the edge's copy plan.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ChunkHeader* MoveEntity(WorldData* w, EntityRecord* r, Entity e, ChunkHeader* srcChunk, ArchetypeData* src, ArchetypeEdge* edge, out int dstRow)
        {
            ArchetypeData* dst = edge->Dst;
            int srcRow = r->IndexInChunk;
            ChunkHeader* dstChunk = AddRow(w, dst, out dstRow);
            byte* d = (byte*)dstChunk;
            byte* s = (byte*)srcChunk;
            ColumnCopy* cc = edge->Copies;
            for (int i = 0; i < edge->Count; i++)
            {
                int size = cc[i].Size;
                Mem.CopySmall(d + cc[i].DstOffset + dstRow * size, s + cc[i].SrcOffset + srcRow * size, size);
            }
            ((Entity*)(d + dst->EntityOffset))[dstRow] = e;
            MarkAllChanged(dstChunk, dst->TypeCount, w->GlobalVersion);
            RemoveRow(w, src, srcChunk, srcRow);
            r->ChunkId = dstChunk->ChunkId;
            r->IndexInChunk = dstRow;
            return dstChunk;
        }

        public static void AddComponent(WorldData* w, Entity e, ComponentType type, void* value)
        {
            EntityRecord* r = GetRecordChecked(w, e);
            ChunkSlot slot = w->ChunkTable[r->ChunkId];
            ArchetypeData* src = slot.Archetype;
            int off = OffsetOf(src, type.TypeIndex);
            if (off >= 0)
            {
                // already present: behaves like SetComponent
                if (type.Size > 0 && value != null)
                {
                    Mem.CopySmall((byte*)slot.Chunk + off + r->IndexInChunk * type.Size, value, type.Size);
                    ((uint*)((byte*)slot.Chunk + ChunkHeader.VersionsOffset))[src->ColumnByType[type.TypeIndex]] = w->GlobalVersion;
                }
                return;
            }
            ArchetypeEdge* edge = GetAddEdge(w, src, type);
            ArchetypeData* dst = edge->Dst;
            ChunkHeader* dc = MoveEntity(w, r, e, slot.Chunk, src, edge, out int row);
            if (type.Size > 0)
            {
                byte* p = (byte*)dc + dst->OffsetByType[type.TypeIndex] + row * type.Size;
                if (value != null) Mem.CopySmall(p, value, type.Size);
                else Mem.Clear(p, type.Size);
            }
        }

        public static void RemoveComponent(WorldData* w, Entity e, ComponentType type)
        {
            EntityRecord* r = GetRecordChecked(w, e);
            ChunkSlot slot = w->ChunkTable[r->ChunkId];
            ArchetypeData* src = slot.Archetype;
            if (OffsetOf(src, type.TypeIndex) < 0)
                return;
            MoveEntity(w, r, e, slot.Chunk, src, GetRemoveEdge(w, src, type), out _);
        }

        // ------------------------------------------------------------------ queries

        public static QueryData* GetOrCreateQuery(WorldData* w, QueryDesc desc)
        {
            desc.Normalize();
            for (int i = 0; i < w->QueryCount; i++)
            {
                if (w->Queries[i]->Desc.EqualsNormalized(desc))
                    return w->Queries[i];
            }

            int maxType = desc.MaxTypeIndex();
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
            for (int i = 0; i < desc.AllCount; i++) { int t = desc.GetAll(i); q->All[t >> 6] |= 1UL << (t & 63); }
            for (int i = 0; i < desc.NoneCount; i++) { int t = desc.GetNone(i); q->None[t >> 6] |= 1UL << (t & 63); }
            for (int i = 0; i < desc.AnyCount; i++) { int t = desc.GetAny(i); q->Any[t >> 6] |= 1UL << (t & 63); }
            q->HasAny = desc.AnyCount > 0 ? 1 : 0;
            q->FlatStructureVersion = -1;

            if (w->QueryCount == w->QueryCapacity)
            {
                int newCap = w->QueryCapacity * 2;
                w->Queries = (QueryData**)Mem.Realloc(w->Allocator, w->Queries,
                    (long)w->QueryCapacity * sizeof(void*), (long)newCap * sizeof(void*), (long)w->QueryCount * sizeof(void*));
                w->QueryCapacity = newCap;
            }
            w->Queries[w->QueryCount++] = q;
            UpdateMatches(w, q);
            return q;
        }

        private static void FreeQuery(WorldData* w, QueryData* q)
        {
            Mem.Free(w->Allocator, q->Matches, (long)q->MatchCapacity * sizeof(void*));
            Mem.Free(w->Allocator, q->FlatChunks, (long)q->FlatCapacity * sizeof(void*));
            Mem.Free(w->Allocator, q, q->BlockBytes, 64);
        }

        public static bool Matches(QueryData* q, ArchetypeData* a)
        {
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
