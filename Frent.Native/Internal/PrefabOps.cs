using System;
using System.Runtime.CompilerServices;

namespace Frent.Native
{
    /// <summary>
    /// Per-world lazily built caches of the prefab and singleton features: instantiate plans indexed by source archetype
    /// index, and the query of each world-level singleton type.
    /// </summary>
    internal unsafe struct WorldExtras
    {
        public InstantiatePlan** Plans;
        public int Capacity;
        public int RefVersion;           // EntityReferences.Version the plans were built with
        public IntMap SingletonQueries;  // type index -> QueryData* of the query With(type)
    }

    /// <summary>
    /// How to copy one row of a source archetype into its instantiate target (the source minus the <see cref="Prefab"/>
    /// tag). One native block: header, column copies, buffer columns, entity-reference columns, then the reference offsets.
    /// </summary>
    internal unsafe struct InstantiatePlan
    {
        public ArchetypeData* Src;
        public ArchetypeData* Dst;
        public int Bytes;
        public int CopyCount;            // every data column of Dst (all of them exist in Src)
        public int BufferCount;
        public int RefColumnCount;       // plain components with entity fields
        public int HasRefs;              // RefColumnCount > 0 or a buffer with entity fields
        public int HasLinkedGroup;       // Src has a LinkedEntityGroup buffer: Instantiate copies the group
        public ColumnCopy* Copies;
        public PlanBuffer* Buffers;
        public PlanRefs* RefColumns;
        public int* RefOffsets;          // byte offsets of entity fields inside one component / buffer element
    }

    internal struct PlanBuffer
    {
        public int DstOffset;
        public int SrcOffset;
        public int ColumnSize;
        public int ElemSize;
        public int HeapAlign;
        public int InlineCapacity;
        public int RefStart;
        public int RefCount;
    }

    internal struct PlanRefs
    {
        public int DstOffset;
        public int Size;
        public int RefStart;
        public int RefCount;
    }

    /// <summary>Where a batch of copies starts in its archetype: rows run on from (chunk index, row) in chunk order.</summary>
    internal unsafe struct RowRange
    {
        public ArchetypeData* Archetype;
        public int ChunkIndex;
        public int Row;
    }

    /// <summary>
    /// Source entities of an instantiate and their copies, for redirecting entity fields: source <c>k</c>'s copy number
    /// <c>t</c> is <c>Copies[k * Count + t]</c>. Large groups use an open-addressing map from entity to <c>k</c>.
    /// </summary>
    internal unsafe struct RemapTable
    {
        public Entity* Sources;
        public Entity* Copies;
        public int SourceCount;
        public int Count;
        public long* MapKeys;            // (index << 32 | version) + 1; 0 = empty
        public int* MapValues;
        public int MapMask;              // -1 = linear search

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly int Find(Entity e)
        {
            if (MapMask < 0)
            {
                for (int k = 0; k < SourceCount; k++)
                    if (Sources[k].Index == e.Index & Sources[k].Version == e.Version) return k;
                return -1;
            }
            long key = (((long)e.Index << 32) | (uint)e.Version) + 1;
            int h = Hash(key) & MapMask;
            while (true)
            {
                long k = MapKeys[h];
                if (k == key) return MapValues[h];
                if (k == 0) return -1;
                h = (h + 1) & MapMask;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Hash(long key) => (int)(((ulong)key * 0x9E3779B97F4A7C15UL) >> 32);
    }

    /// <summary>Instantiate, linked entity groups and group destruction (main thread, pointer code).</summary>
    internal static unsafe class PrefabOps
    {
        private const int LinearSearchMax = 16;

        // ------------------------------------------------------------------ plans

        public static void FreeCache(WorldData* w)
        {
            WorldExtras* c = w->Extras;
            if (c == null) return;
            FreePlans(w, c);
            c->SingletonQueries.Dispose(w->Allocator);
            Mem.Free(w->Allocator, c->Plans, (long)c->Capacity * sizeof(void*));
            Mem.Free(w->Allocator, c, sizeof(WorldExtras));
            w->Extras = null;
        }

        private static void FreePlans(WorldData* w, WorldExtras* c)
        {
            for (int i = 0; i < c->Capacity; i++)
            {
                InstantiatePlan* p = c->Plans[i];
                if (p == null) continue;
                Mem.Free(w->Allocator, p, p->Bytes);
                c->Plans[i] = null;
            }
        }

        private static WorldExtras* Extras(WorldData* w)
        {
            WorldExtras* c = w->Extras;
            if (c == null)
            {
                c = (WorldExtras*)Mem.AllocZeroed(w->Allocator, sizeof(WorldExtras));
                c->RefVersion = EntityReferences.Version;
                w->Extras = c;
            }
            return c;
        }

        /// <summary>The world's query <c>With(type)</c> for singleton access, found through a per-world map.</summary>
        public static QueryData* SingletonQuery(WorldData* w, ComponentType type)
        {
            WorldExtras* c = w->Extras;
            if (c != null && c->SingletonQueries.TryGet(type.TypeIndex, out long q)) return (QueryData*)q;
            c = Extras(w);
            QueryDesc d = default;
            d.AddAll(type);
            QueryData* created = WorldOps.GetOrCreateQuery(w, d);
            c->SingletonQueries.Set(w->Allocator, type.TypeIndex, (long)created);
            return created;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static InstantiatePlan* GetPlan(WorldData* w, ArchetypeData* src)
        {
            if (w->Jobs != null && w->Jobs->InFlight != 0) SyncPlan(w, src);
            return GetPlanCore(w, src);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static InstantiatePlan* GetPlanCore(WorldData* w, ArchetypeData* src)
        {
            WorldExtras* c = w->Extras;
            if (c != null && src->Index < c->Capacity && c->RefVersion == EntityReferences.Version)
            {
                InstantiatePlan* p = c->Plans[src->Index];
                if (p != null) return p;
            }
            return GetPlanSlow(w, src);
        }

        /// <summary>Completes the jobs that write the source's types (its row is copied) or touch the destination (rows are appended).</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SyncPlan(WorldData* w, ArchetypeData* src)
        {
            JobSync.Archetype(w, src);
            JobSync.Archetype(w, GetPlanCore(w, src)->Dst);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static InstantiatePlan* GetPlanSlow(WorldData* w, ArchetypeData* src)
        {
            WorldExtras* c = Extras(w);
            int version = EntityReferences.Version;
            if (c->RefVersion != version)
            {
                FreePlans(w, c);
                c->RefVersion = version;
            }
            if (src->Index >= c->Capacity)
            {
                int newCap = c->Capacity == 0 ? 16 : c->Capacity;
                while (newCap <= src->Index) newCap *= 2;
                var plans = (InstantiatePlan**)Mem.AllocZeroed(w->Allocator, (long)newCap * sizeof(void*));
                if (c->Plans != null)
                {
                    Mem.Copy(plans, c->Plans, (long)c->Capacity * sizeof(void*));
                    Mem.Free(w->Allocator, c->Plans, (long)c->Capacity * sizeof(void*));
                }
                c->Plans = plans;
                c->Capacity = newCap;
            }
            InstantiatePlan* plan = BuildPlan(w, src);
            c->Plans[src->Index] = plan;
            return plan;
        }

        private static InstantiatePlan* BuildPlan(WorldData* w, ArchetypeData* src)
        {
            ArchetypeData* dst = src;
            if (WorldOps.ColumnOf(src, w->PrefabTypeIndex) >= 0)
                dst = WorldOps.GetRemoveEdge(w, src, new ComponentType(w->PrefabTypeIndex, 0, 1))->Dst;

            int copies = dst->DataColumnCount, buffers = dst->BufferCount, refCols = 0, refOffsets = 0;
            for (int i = 0; i < copies; i++)
            {
                int col = dst->DataColumns[i];
                int n = EntityReferences.Lookup(dst->Types[col]).Length;
                if (n == 0) continue;
                refOffsets += n;
                if ((dst->Infos[col] & ComponentType.FlagBuffer) == 0) refCols++;
            }

            int bytes = Mem.AlignUp(sizeof(InstantiatePlan), 16) + copies * sizeof(ColumnCopy) + buffers * sizeof(PlanBuffer)
                + refCols * sizeof(PlanRefs) + refOffsets * sizeof(int);
            var p = (InstantiatePlan*)Mem.AllocZeroed(w->Allocator, bytes);
            byte* cur = (byte*)p + Mem.AlignUp(sizeof(InstantiatePlan), 16);
            p->Copies = (ColumnCopy*)cur; cur += copies * sizeof(ColumnCopy);
            p->Buffers = (PlanBuffer*)cur; cur += buffers * sizeof(PlanBuffer);
            p->RefColumns = (PlanRefs*)cur; cur += refCols * sizeof(PlanRefs);
            p->RefOffsets = (int*)cur;
            p->Bytes = bytes;
            p->Src = src;
            p->Dst = dst;
            p->HasLinkedGroup = WorldOps.ColumnOf(src, w->LinkedGroupTypeIndex) >= 0 ? 1 : 0;

            int k = 0, b = 0, r = 0, ro = 0;
            for (int i = 0; i < copies; i++)
            {
                int col = dst->DataColumns[i];
                int ti = dst->Types[col];
                int size = dst->Sizes[col];
                p->Copies[k].DstOffset = dst->Offsets[col];
                p->Copies[k].SrcOffset = WorldOps.OffsetOf(src, ti);
                p->Copies[k].Size = size;
                k++;
                int[] offs = EntityReferences.Lookup(ti);
                int refStart = ro;
                for (int j = 0; j < offs.Length; j++) p->RefOffsets[ro++] = offs[j];
                if ((dst->Infos[col] & ComponentType.FlagBuffer) != 0)
                {
                    PlanBuffer* pb = p->Buffers + b++;
                    pb->DstOffset = dst->Offsets[col];
                    pb->SrcOffset = WorldOps.OffsetOf(src, ti);
                    pb->ColumnSize = size;
                    pb->ElemSize = dst->Infos[col] >> 8;
                    pb->HeapAlign = BufferOps.HeapAlign(dst, col);
                    pb->InlineCapacity = (size - BufferHeader.Size) / pb->ElemSize;
                    pb->RefStart = refStart;
                    pb->RefCount = offs.Length;
                    if (offs.Length > 0) p->HasRefs = 1;
                }
                else if (offs.Length > 0)
                {
                    PlanRefs* pr = p->RefColumns + r++;
                    pr->DstOffset = dst->Offsets[col];
                    pr->Size = size;
                    pr->RefStart = refStart;
                    pr->RefCount = offs.Length;
                    p->HasRefs = 1;
                }
            }
            p->CopyCount = k;
            p->BufferCount = b;
            p->RefColumnCount = r;
            return p;
        }

        // ------------------------------------------------------------------ instantiate

        /// <summary>One copy of <paramref name="source"/> (or of its linked group; returns the root's copy).</summary>
        public static Entity Instantiate(WorldData* w, Entity source)
        {
            EntityRecord* r = WorldOps.GetRecordChecked(w, source);
            ChunkSlot slot = w->ChunkTable[r->ChunkId];
            InstantiatePlan* plan = GetPlan(w, slot.Archetype);
            if (plan->HasLinkedGroup != 0)
            {
                Entity root;
                InstantiateGroup(w, source, &root, 1);
                return root;
            }
            int srcRow = r->Row; // r dangles once the entity table grows
            Entity e = WorldOps.CreateEntity(w, plan->Dst, zero: false, out ChunkHeader* dc, out int row);
            CopyRow(w, plan, slot.Chunk, srcRow, dc, row);
            if (plan->HasRefs != 0)
            {
                RemapTable t = SelfTable(&source, &e);
                RemapRows(plan, dc, row, 1, &t, 0);
            }
            return e;
        }

        /// <summary><paramref name="count"/> copies; root copies go to <paramref name="output"/> (may be null).</summary>
        public static void Instantiate(WorldData* w, Entity source, Entity* output, int count)
        {
            if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
            EntityRecord* r = WorldOps.GetRecordChecked(w, source);
            if (count == 0) return;
            InstantiatePlan* plan = GetPlan(w, w->ChunkTable[r->ChunkId].Archetype);
            if (plan->HasLinkedGroup != 0)
            {
                InstantiateGroup(w, source, output, count);
                return;
            }
            if (count == 1)
            {
                Entity e = Instantiate(w, source);
                if (output != null) *output = e;
                return;
            }
            if (plan->HasRefs == 0)
            {
                InstantiateBatch(w, source, output, count, out _);
                return;
            }
            // references to the source itself go to each copy: the copies' handles are needed
            Entity* copies = output;
            long bytes = (long)count * sizeof(Entity);
            if (copies == null) copies = (Entity*)Mem.Alloc(w->Allocator, bytes);
            try
            {
                InstantiateBatch(w, source, copies, count, out RowRange range);
                RemapTable t = SelfTable(&source, copies);
                t.Count = count;
                RemapRange(plan, range, count, &t);
            }
            finally
            {
                if (output == null) Mem.Free(w->Allocator, copies, bytes);
            }
        }

        private static RemapTable SelfTable(Entity* source, Entity* copies)
        {
            RemapTable t = default;
            t.Sources = source;
            t.Copies = copies;
            t.SourceCount = 1;
            t.Count = 1;
            t.MapMask = -1;
            return t;
        }

        /// <summary>Copies one source row into a freshly created row (whose enable bits start set).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void CopyRow(WorldData* w, InstantiatePlan* plan, ChunkHeader* sc, int srcRow, ChunkHeader* dc, int dstRow)
        {
            byte* s = (byte*)sc, d = (byte*)dc;
            ColumnCopy* cc = plan->Copies;
            for (int i = 0; i < plan->CopyCount; i++)
            {
                int size = cc[i].Size;
                Mem.CopySmall(d + cc[i].DstOffset + dstRow * size, s + cc[i].SrcOffset + srcRow * size, size);
            }
            if (plan->Dst->EnableableCount != 0) EnableOps.CopyRow(plan->Src, sc, srcRow, plan->Dst, dc, dstRow);
            for (int i = 0; i < plan->BufferCount; i++)
            {
                PlanBuffer* pb = plan->Buffers + i;
                var h = (BufferHeader*)(d + pb->DstOffset + (nint)dstRow * pb->ColumnSize);
                if (h->Pointer != null) DeepCopy(w, h, pb);
            }
        }

        /// <summary>The header was copied from a heap-spilled source buffer: give the copy its own elements.</summary>
        private static void DeepCopy(WorldData* w, BufferHeader* h, PlanBuffer* pb)
        {
            int n = h->Length;
            byte* from = h->Pointer;
            long bytes = (long)n * pb->ElemSize;
            if (n <= pb->InlineCapacity)
            {
                Mem.Copy((byte*)h + BufferHeader.Size, from, bytes);
                h->Pointer = null;
                h->Capacity = 0;
            }
            else
            {
                byte* p = (byte*)Mem.Alloc(w->Allocator, bytes, pb->HeapAlign);
                Mem.Copy(p, from, bytes);
                h->Pointer = p;
                h->Capacity = n;
            }
        }

        /// <summary>
        /// Appends <paramref name="count"/> copies of a source entity (its linked group is not followed and no entity field
        /// is remapped) and reports where they start. Fills whole chunk ranges: each column is filled by doubling block
        /// copies, enable bits by range.
        /// </summary>
        public static void InstantiateBatch(WorldData* w, Entity source, Entity* output, int count, out RowRange range)
        {
            EntityRecord* r = WorldOps.GetRecordChecked(w, source);
            ChunkSlot slot = w->ChunkTable[r->ChunkId];
            InstantiatePlan* plan = GetPlan(w, slot.Archetype);
            ArchetypeData* dst = plan->Dst, src = plan->Src;
            ChunkHeader* sc = slot.Chunk;
            int srcRow = r->Row;

            int ci = dst->ChunkCount, row0 = 0;
            if (ci > 0 && dst->Chunks[ci - 1]->Count < dst->ChunkCapacity)
            {
                ci--;
                row0 = dst->Chunks[ci]->Count;
            }
            range.Archetype = dst;
            range.ChunkIndex = ci;
            range.Row = row0;
            if (count <= 0) return;

            // rows are appended (chunk memory never moves), so the source row stays valid while the copies are written
            WorldOps.CreateEntities(w, dst, output, count, clear: false);

            // enable slots of dst whose source bit is off: those columns start disabled in every copy
            int disabledSlots = 0;
            int* disabled = stackalloc int[dst->EnableableCount == 0 ? 1 : dst->EnableableCount];
            for (int s = 0; s < dst->EnableableCount; s++)
            {
                int col = WorldOps.ColumnOf(src, dst->Types[dst->EnableColumns[s]]);
                int ss = src->EnableSlot[col];
                if (!EnableOps.Get(EnableOps.BitsOf(src, sc, ss), srcRow)) disabled[disabledSlots++] = s;
            }
            // buffers whose source spilled to the heap need a deep copy per row
            int spilled = 0;
            for (int i = 0; i < plan->BufferCount; i++)
            {
                PlanBuffer* pb = plan->Buffers + i;
                if (((BufferHeader*)((byte*)sc + pb->SrcOffset + (nint)srcRow * pb->ColumnSize))->Pointer != null) spilled++;
            }

            byte* s0 = (byte*)sc;
            int done = 0, start = row0;
            while (done < count)
            {
                ChunkHeader* c = dst->Chunks[ci];
                int k = c->Count - start;
                if (k > count - done) k = count - done;
                byte* d = (byte*)c;
                ColumnCopy* cc = plan->Copies;
                for (int i = 0; i < plan->CopyCount; i++)
                {
                    int size = cc[i].Size;
                    Fill(d + cc[i].DstOffset + (nint)start * size, s0 + cc[i].SrcOffset + (nint)srcRow * size, size, k);
                }
                if (disabledSlots > 0)
                {
                    int* counts = EnableOps.Counts(dst, c);
                    for (int i = 0; i < disabledSlots; i++)
                    {
                        ClearRange(EnableOps.BitsOf(dst, c, disabled[i]), start, k);
                        counts[disabled[i]] += k;
                    }
                }
                if (spilled > 0)
                {
                    for (int i = 0; i < plan->BufferCount; i++)
                    {
                        PlanBuffer* pb = plan->Buffers + i;
                        byte* col = d + pb->DstOffset;
                        for (int row = start; row < start + k; row++)
                        {
                            var h = (BufferHeader*)(col + (nint)row * pb->ColumnSize);
                            if (h->Pointer != null) DeepCopy(w, h, pb);
                        }
                    }
                }
                done += k;
                ci++;
                start = 0;
            }
        }

        /// <summary>Writes <paramref name="n"/> copies of one element: one copy, then doubling block copies.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void Fill(byte* dst, byte* element, int size, int n)
        {
            Mem.CopySmall(dst, element, size);
            long have = 1;
            while (have < n)
            {
                long take = have < n - have ? have : n - have;
                Mem.Copy(dst + have * size, dst, take * size);
                have += take;
            }
        }

        private static void ClearRange(ulong* bits, int start, int count)
        {
            int end = start + count;
            while (start < end)
            {
                int wi = start >> 6, b = start & 63;
                int n = 64 - b;
                if (n > end - start) n = end - start;
                ulong m = n == 64 ? ~0UL : ((1UL << n) - 1) << b;
                bits[wi] &= ~m;
                start += n;
            }
        }

        // ------------------------------------------------------------------ remapping

        /// <summary>Redirects the entity fields of <paramref name="n"/> rows from <paramref name="row"/>; row i is copy number <paramref name="t0"/> + i.</summary>
        private static void RemapRows(InstantiatePlan* plan, ChunkHeader* c, int row, int n, RemapTable* t, int t0)
        {
            byte* d = (byte*)c;
            int* offs = plan->RefOffsets;
            for (int i = 0; i < plan->RefColumnCount; i++)
            {
                PlanRefs* pr = plan->RefColumns + i;
                byte* col = d + pr->DstOffset;
                for (int x = 0; x < n; x++)
                {
                    byte* elem = col + (nint)(row + x) * pr->Size;
                    for (int o = 0; o < pr->RefCount; o++) Remap((Entity*)(elem + offs[pr->RefStart + o]), t, t0 + x);
                }
            }
            for (int i = 0; i < plan->BufferCount; i++)
            {
                PlanBuffer* pb = plan->Buffers + i;
                if (pb->RefCount == 0) continue;
                byte* col = d + pb->DstOffset;
                for (int x = 0; x < n; x++)
                {
                    var h = (BufferHeader*)(col + (nint)(row + x) * pb->ColumnSize);
                    byte* data = h->Pointer != null ? h->Pointer : (byte*)h + BufferHeader.Size;
                    int len = h->Length;
                    for (int e = 0; e < len; e++)
                    {
                        byte* elem = data + (nint)e * pb->ElemSize;
                        for (int o = 0; o < pb->RefCount; o++) Remap((Entity*)(elem + offs[pb->RefStart + o]), t, t0 + x);
                    }
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void Remap(Entity* field, RemapTable* t, int copy)
        {
            Entity v = *field;
            if (v.Version <= 0) return; // null and deferred values never name a source
            int k = t->Find(v);
            if (k >= 0) *field = t->Copies[(long)k * t->Count + copy];
        }

        /// <summary>Redirects the entity fields of <paramref name="count"/> rows starting at <paramref name="range"/>.</summary>
        private static void RemapRange(InstantiatePlan* plan, RowRange range, int count, RemapTable* t)
        {
            ArchetypeData* a = range.Archetype;
            int ci = range.ChunkIndex, start = range.Row, done = 0;
            while (done < count)
            {
                ChunkHeader* c = a->Chunks[ci];
                int k = c->Count - start;
                if (k > count - done) k = count - done;
                RemapRows(plan, c, start, k, t, done);
                done += k;
                ci++;
                start = 0;
            }
        }

        // ------------------------------------------------------------------ linked entity groups

        private const int StackGroup = 32;

        /// <summary>
        /// The root followed by the other members of its <see cref="LinkedEntityGroup"/> (duplicates and the root's own
        /// entry dropped), in <paramref name="stackBuffer"/> when it fits, else in a block from the world allocator of
        /// <paramref name="bytes"/> bytes (0 = the caller's buffer).
        /// </summary>
        private static Entity* ReadGroup(WorldData* w, Entity root, Entity* stackBuffer, int stackCapacity, out int count, out long bytes)
        {
            EntityRecord* r = WorldOps.GetRecordChecked(w, root);
            ChunkSlot slot = w->ChunkTable[r->ChunkId];
            ArchetypeData* a = slot.Archetype;
            int col = WorldOps.ColumnOf(a, w->LinkedGroupTypeIndex);
            BufferHeader* h = BufferOps.HeaderAt(a, slot.Chunk, col, r->Row);
            var elems = (Entity*)(h->Pointer != null ? h->Pointer : (byte*)h + BufferHeader.Size);
            int n = h->Length;
            Entity* list = stackBuffer;
            bytes = 0; // 0 = the caller's buffer
            if (n + 1 > stackCapacity)
            {
                bytes = (long)(n + 1) * sizeof(Entity);
                list = (Entity*)Mem.Alloc(w->Allocator, bytes);
            }
            list[0] = root;
            int k = 1;
            if (n <= LinearSearchMax)
            {
                for (int i = 0; i < n; i++)
                {
                    Entity e = elems[i];
                    bool dup = false;
                    for (int j = 0; j < k && !dup; j++) dup = list[j] == e;
                    if (!dup) list[k++] = e;
                }
            }
            else
            {
                // dedupe through a temporary map
                RemapTable t = default;
                BuildMap(w, list, 1, n + 1, &t, out long mapBytes);
                for (int i = 0; i < n; i++)
                {
                    Entity e = elems[i];
                    if (t.Find(e) >= 0) continue;
                    list[k] = e;
                    Insert(&t, e, k);
                    k++;
                }
                FreeMap(w, &t, mapBytes);
            }
            count = k;
            return list;
        }

        private static void BuildMap(WorldData* w, Entity* sources, int count, int capacityFor, RemapTable* t, out long bytes)
        {
            int cap = 16;
            while (cap < 2 * capacityFor) cap <<= 1;
            bytes = (long)cap * (sizeof(long) + sizeof(int));
            byte* block = (byte*)Mem.AllocZeroed(w->Allocator, bytes);
            t->Sources = sources;
            t->MapKeys = (long*)block;
            t->MapValues = (int*)(block + (long)cap * sizeof(long));
            t->MapMask = cap - 1;
            for (int i = 0; i < count; i++) Insert(t, sources[i], i);
        }

        private static void Insert(RemapTable* t, Entity e, int value)
        {
            long key = (((long)e.Index << 32) | (uint)e.Version) + 1;
            int h = RemapTable.Hash(key) & t->MapMask;
            while (t->MapKeys[h] != 0 && t->MapKeys[h] != key) h = (h + 1) & t->MapMask;
            t->MapKeys[h] = key;
            t->MapValues[h] = value;
        }

        private static void FreeMap(WorldData* w, RemapTable* t, long bytes)
        {
            if (t->MapMask >= 0) Mem.Free(w->Allocator, t->MapKeys, bytes);
            t->MapMask = -1;
        }

        /// <summary>
        /// Copies the root's whole <see cref="LinkedEntityGroup"/> <paramref name="count"/> times, then redirects entity
        /// fields of every copy that point at a member of the source group to that member's copy in the same instance.
        /// </summary>
        public static void InstantiateGroup(WorldData* w, Entity root, Entity* output, int count)
        {
            Entity* stack = stackalloc Entity[StackGroup];
            Entity* members = ReadGroup(w, root, stack, StackGroup, out int g, out long memberBytes);
            if (count == 1 && memberBytes == 0)
            {
                InstantiateGroupOnce(w, members, g, output);
                return;
            }
            Entity* copies = null;
            RowRange* ranges = null;
            long copyBytes = (long)g * count * sizeof(Entity), rangeBytes = (long)g * sizeof(RowRange), mapBytes = 0;
            RemapTable t = default;
            t.MapMask = -1;
            try
            {
                for (int j = 1; j < g; j++)
                    if (WorldOps.TryGetRecord(w, members[j]) == null) ThrowDeadMember();
                copies = (Entity*)Mem.Alloc(w->Allocator, copyBytes);
                ranges = (RowRange*)Mem.Alloc(w->Allocator, rangeBytes);
                for (int j = 0; j < g; j++)
                    InstantiateBatch(w, members[j], copies + (long)j * count, count, out ranges[j]);

                t.Sources = members;
                t.Copies = copies;
                t.SourceCount = g;
                t.Count = count;
                if (g > LinearSearchMax) BuildMap(w, members, g, g, &t, out mapBytes);
                for (int j = 0; j < g; j++)
                {
                    // the plan of the member's source archetype (the member itself has not moved)
                    EntityRecord* r = w->Entities + members[j].Index;
                    InstantiatePlan* plan = GetPlan(w, w->ChunkTable[r->ChunkId].Archetype);
                    if (plan->HasRefs != 0) RemapRange(plan, ranges[j], count, &t);
                }
                if (output != null) Mem.Copy(output, copies, (long)count * sizeof(Entity));
            }
            finally
            {
                FreeMap(w, &t, mapBytes);
                if (ranges != null) Mem.Free(w->Allocator, ranges, rangeBytes);
                if (copies != null) Mem.Free(w->Allocator, copies, copyBytes);
                if (memberBytes != 0) Mem.Free(w->Allocator, members, memberBytes);
            }
        }

        /// <summary>One copy of a small group (at most <see cref="StackGroup"/> members): row by row, no temporary allocation.</summary>
        private static void InstantiateGroupOnce(WorldData* w, Entity* members, int g, Entity* output)
        {
            for (int j = 1; j < g; j++)
                if (WorldOps.TryGetRecord(w, members[j]) == null) ThrowDeadMember();
            Entity* copies = stackalloc Entity[StackGroup];
            ChunkHeader** chunks = stackalloc ChunkHeader*[StackGroup];
            int* rows = stackalloc int[StackGroup];
            for (int j = 0; j < g; j++)
            {
                EntityRecord* r = w->Entities + members[j].Index;
                ChunkSlot slot = w->ChunkTable[r->ChunkId];
                InstantiatePlan* plan = GetPlan(w, slot.Archetype);
                int srcRow = r->Row;
                copies[j] = WorldOps.CreateEntity(w, plan->Dst, zero: false, out chunks[j], out rows[j]);
                CopyRow(w, plan, slot.Chunk, srcRow, chunks[j], rows[j]);
            }
            RemapTable t = default;
            t.Sources = members;
            t.Copies = copies;
            t.SourceCount = g;
            t.Count = 1;
            t.MapMask = -1; // at most 32 members: a linear search is as fast as hashing
            for (int j = 0; j < g; j++)
            {
                // rows never move while copies are appended, so every copy is still where it was created
                InstantiatePlan* plan = GetPlan(w, w->ChunkTable[w->Entities[members[j].Index].ChunkId].Archetype);
                if (plan->HasRefs != 0) RemapRows(plan, chunks[j], rows[j], 1, &t, 0);
            }
            if (output != null) *output = copies[0];
        }

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowDeadMember()
            => throw new InvalidOperationException("Instantiate: a member of the LinkedEntityGroup does not exist.");

        /// <summary>Destroys a root and every live member of its <see cref="LinkedEntityGroup"/> (one level: members' own groups are not followed).</summary>
        public static void DestroyGroup(WorldData* w, Entity root)
        {
            if (w->Jobs != null && w->Jobs->InFlight != 0) JobSync.Archetype(w, w->ChunkTable[WorldOps.GetRecordChecked(w, root)->ChunkId].Archetype); // its group buffer is read first
            Entity* stack = stackalloc Entity[StackGroup];
            Entity* members = ReadGroup(w, root, stack, StackGroup, out int g, out long bytes);
            try
            {
                WorldOps.DestroySingle(w, root);
                for (int j = 1; j < g; j++)
                    if (WorldOps.TryGetRecord(w, members[j]) != null) WorldOps.DestroySingle(w, members[j]);
            }
            finally
            {
                if (bytes != 0) Mem.Free(w->Allocator, members, bytes);
            }
        }

        /// <summary>Destroys every live member of a root's <see cref="LinkedEntityGroup"/> but not the root (command buffer playback).</summary>
        public static void DestroyMembers(WorldData* w, Entity root)
        {
            Entity* stack = stackalloc Entity[StackGroup];
            Entity* members = ReadGroup(w, root, stack, StackGroup, out int g, out long bytes);
            try
            {
                for (int j = 1; j < g; j++)
                    if (WorldOps.TryGetRecord(w, members[j]) != null) WorldOps.DestroySingle(w, members[j]);
            }
            finally
            {
                if (bytes != 0) Mem.Free(w->Allocator, members, bytes);
            }
        }

        /// <summary>Destroys every entity of an archetype that has a <see cref="LinkedEntityGroup"/>, and the members of their groups.</summary>
        public static void DestroyAllWithGroups(WorldData* w, ArchetypeData* a)
        {
            int col = WorldOps.ColumnOf(a, w->LinkedGroupTypeIndex);
            long total = 0;
            for (int ci = 0; ci < a->ChunkCount; ci++)
            {
                ChunkHeader* c = a->Chunks[ci];
                for (int r = 0; r < c->Count; r++) total += BufferOps.HeaderAt(a, c, col, r)->Length;
            }
            long bytes = (total == 0 ? 1 : total) * sizeof(Entity);
            var list = (Entity*)Mem.Alloc(w->Allocator, bytes);
            try
            {
                long n = 0;
                for (int ci = 0; ci < a->ChunkCount; ci++)
                {
                    ChunkHeader* c = a->Chunks[ci];
                    for (int r = 0; r < c->Count; r++)
                    {
                        BufferHeader* h = BufferOps.HeaderAt(a, c, col, r);
                        var elems = (Entity*)(h->Pointer != null ? h->Pointer : (byte*)h + BufferHeader.Size);
                        for (int i = 0; i < h->Length; i++) list[n++] = elems[i];
                    }
                }
                WorldOps.DestroyAllInArchetype(w, a);
                for (long i = 0; i < n; i++)
                    if (WorldOps.TryGetRecord(w, list[i]) != null) WorldOps.DestroySingle(w, list[i]);
            }
            finally
            {
                Mem.Free(w->Allocator, list, bytes);
            }
        }
    }
}
