using System;
using System.Runtime.CompilerServices;

namespace Frent.Native
{
    /// <summary>
    /// Shared component operations (see <see cref="SharedComponentType{T}"/> and <see cref="ISharedComponentData"/>) and the
    /// hooks the core uses for them.
    /// <para>
    /// A shared component is part of archetype identity: <c>ArchetypeData.SharedValues[col]</c> holds the value index of
    /// each shared column (-1 for other columns), so the same component types with different shared values are different
    /// archetypes, and entities with equal values share chunks. Shared columns have no per-entity cell (Size 0). The values
    /// themselves are interned per world and type in a <see cref="SharedTypeStore"/> (bytewise hash and compare; index 0
    /// is always the all-zero default value; values are never removed until the world is disposed).
    /// </para>
    /// <para>
    /// Changing a value moves the entity to the "variant" archetype that differs only in that value: same types, same
    /// chunk layout, so the cached variant edge (<c>ArchetypeData.SharedEdges</c>: type index -> IntMap* of value index ->
    /// ArchetypeEdge*) is a same-layout edge and the bulk path relabels whole chunks. For an archetype that lacks the type,
    /// the same map (keyed by the absent type) caches the direct "add with value" edge, so adding with a value is one move.
    /// </para>
    /// <para>
    /// Threading: stores grow only in main-thread structural changes (adds, sets, command buffer playback, query filter
    /// changes); jobs read <see cref="SharedTypeStore.Values"/> without locks.
    /// </para>
    /// </summary>
    internal static unsafe class SharedOps
    {
        /// <summary>Largest number of distinct values of one shared type in one world.</summary>
        public const int MaxValues = 1 << 30;

        // ------------------------------------------------------------------ value stores

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static SharedTypeStore* TryGetStore(WorldData* w, int typeIndex)
            => w->SharedStores.TryGet(typeIndex, out long v) ? (SharedTypeStore*)v : null;

        /// <summary>
        /// Job-callable: pointer to the interned value <paramref name="valueIndex"/> of <paramref name="typeIndex"/>, or null
        /// for the default value of a type nothing was interned for yet (and for an empty struct).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static byte* ValuePtr(WorldData* w, int typeIndex, int valueIndex)
        {
            SharedTypeStore* s = TryGetStore(w, typeIndex);
            if (s == null || s->ValueSize == 0 || (uint)valueIndex >= (uint)s->Count) return null;
            return s->Values + (long)valueIndex * s->Stride;
        }

        private static SharedTypeStore* GetOrCreateStore(WorldData* w, ComponentType type)
        {
            SharedTypeStore* s = TryGetStore(w, type.TypeIndex);
            if (s != null) return s;
            if (!type.IsShared) throw new ArgumentException("ComponentType is not a shared component.", nameof(type));
            NativeAllocator a = w->Allocator;
            s = (SharedTypeStore*)Mem.AllocZeroed(a, sizeof(SharedTypeStore));
            s->TypeIndex = type.TypeIndex;
            s->ValueSize = type.ElementSize;
            s->Stride = Mem.AlignUp(s->ValueSize < 1 ? 1 : s->ValueSize, 8);
            s->Capacity = 8;
            s->Values = (byte*)Mem.AllocZeroed(a, (long)s->Capacity * s->Stride);
            s->Hashes = (int*)Mem.Alloc(a, (long)s->Capacity * sizeof(int));
            s->NextSameHash = (int*)Mem.Alloc(a, (long)s->Capacity * sizeof(int));
            // index 0: the default (all-zero) value
            int h = Hash(s->Values, s->ValueSize);
            s->Hashes[0] = h;
            s->NextSameHash[0] = -1;
            s->ByHash.Set(a, h, 0);
            s->Count = 1;
            w->SharedStores.Set(a, type.TypeIndex, (long)s);
            return s;
        }

        private static void FreeStore(in NativeAllocator a, SharedTypeStore* s)
        {
            Mem.Free(a, s->Values, (long)s->Capacity * s->Stride);
            Mem.Free(a, s->Hashes, (long)s->Capacity * sizeof(int));
            Mem.Free(a, s->NextSameHash, (long)s->Capacity * sizeof(int));
            s->ByHash.Dispose(a);
            Mem.Free(a, s, sizeof(SharedTypeStore));
        }

        private static int Hash(byte* p, int n)
        {
            ulong h = 0xCBF29CE484222325UL ^ (ulong)(uint)n;
            int i = 0;
            for (; i + 8 <= n; i += 8)
            {
                h ^= *(ulong*)(p + i);
                h *= 0x100000001B3UL;
                h ^= h >> 29;
            }
            for (; i < n; i++)
            {
                h ^= p[i];
                h *= 0x100000001B3UL;
            }
            h ^= h >> 32;
            h *= 0x9E3779B97F4A7C15UL;
            int r = (int)(h >> 32);
            return r == IntMap.EmptyKey ? 0 : r;
        }

        private static bool BytesEqual(byte* a, byte* b, int n)
        {
            int i = 0;
            for (; i + 8 <= n; i += 8)
                if (*(ulong*)(a + i) != *(ulong*)(b + i)) return false;
            for (; i < n; i++)
                if (a[i] != b[i]) return false;
            return true;
        }

        private static int Find(SharedTypeStore* s, byte* value, int hash)
        {
            if (!s->ByHash.TryGet(hash, out long first)) return -1;
            int n = s->ValueSize;
            for (int i = (int)first; i >= 0; i = s->NextSameHash[i])
                if (s->Hashes[i] == hash && BytesEqual(s->Values + (long)i * s->Stride, value, n)) return i;
            return -1;
        }

        /// <summary>
        /// Main thread: the index of <paramref name="value"/> (ElementSize bytes; null = the default value, index 0), interning
        /// it when new. O(1) amortized.
        /// </summary>
        public static int Intern(WorldData* w, ComponentType type, void* value)
        {
            if (value == null) return 0;
            SharedTypeStore* s = GetOrCreateStore(w, type);
            int n = s->ValueSize;
            if (n == 0) return 0;
            int h = Hash((byte*)value, n);
            int idx = Find(s, (byte*)value, h);
            if (idx >= 0) return idx;

            if (s->Count == s->Capacity)
            {
                if (s->Capacity >= MaxValues) throw new InvalidOperationException("Too many distinct values of one shared component type.");
                NativeAllocator a = w->Allocator;
                int cap = s->Capacity, newCap = cap * 2;
                s->Values = (byte*)Mem.Realloc(a, s->Values, (long)cap * s->Stride, (long)newCap * s->Stride, (long)s->Count * s->Stride);
                s->Hashes = (int*)Mem.Realloc(a, s->Hashes, (long)cap * sizeof(int), (long)newCap * sizeof(int), (long)s->Count * sizeof(int));
                s->NextSameHash = (int*)Mem.Realloc(a, s->NextSameHash, (long)cap * sizeof(int), (long)newCap * sizeof(int), (long)s->Count * sizeof(int));
                s->Capacity = newCap;
            }
            idx = s->Count;
            byte* dst = s->Values + (long)idx * s->Stride;
            Mem.Clear(dst, s->Stride);
            Mem.CopySmall(dst, value, n);
            s->Hashes[idx] = h;
            s->NextSameHash[idx] = s->ByHash.TryGet(h, out long head) ? (int)head : -1;
            s->ByHash.Set(w->Allocator, h, idx);
            s->Count = idx + 1;
            return idx;
        }

        /// <summary>The index of <paramref name="value"/>, or -1 when it was never interned (the default value is always 0).</summary>
        public static int Lookup(WorldData* w, ComponentType type, void* value)
        {
            if (value == null) return 0;
            int n = type.ElementSize;
            SharedTypeStore* s = TryGetStore(w, type.TypeIndex);
            if (s == null)
            {
                for (int i = 0; i < n; i++) if (((byte*)value)[i] != 0) return -1;
                return 0;
            }
            if (n == 0) return 0;
            return Find(s, (byte*)value, Hash((byte*)value, n));
        }

        /// <summary>Number of interned values of the type (the default value at index 0 included).</summary>
        public static int Count(WorldData* w, int typeIndex)
        {
            SharedTypeStore* s = TryGetStore(w, typeIndex);
            return s == null ? 1 : s->Count;
        }

        /// <summary>Column of the shared component <paramref name="typeIndex"/> in <paramref name="a"/>, or -1.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int SharedColumnOf(ArchetypeData* a, int typeIndex)
        {
            if ((uint)typeIndex >= (uint)a->TypeLookupLength) return -1;
            int col = a->ColumnByType[typeIndex];
            return col >= 0 && a->SharedValues[col] >= 0 ? col : -1;
        }

        // ------------------------------------------------------------------ edges between value variants

        /// <summary>
        /// The cached edge from <paramref name="src"/> to the archetype where <paramref name="type"/> has value
        /// <paramref name="valueIndex"/>: the same-layout variant edge when src has the type (the caller checks that the
        /// value differs), the direct add-with-value edge when it does not.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ArchetypeEdge* GetEdge(WorldData* w, ArchetypeData* src, ComponentType type, int valueIndex)
        {
            if (src->SharedEdges.TryGet(type.TypeIndex, out long m) && ((IntMap*)m)->TryGet(valueIndex, out long e))
                return (ArchetypeEdge*)e;
            return GetEdgeSlow(w, src, type, valueIndex);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static ArchetypeEdge* GetEdgeSlow(WorldData* w, ArchetypeData* src, ComponentType type, int valueIndex)
        {
            int n = src->TypeCount;
            int ti = type.TypeIndex;
            bool present = WorldOps.ColumnOf(src, ti) >= 0;
            if (!present && n + 1 > WorldOps.MaxComponentsPerArchetype) throw new InvalidOperationException("Too many component types for one archetype.");
            ComponentType* types = stackalloc ComponentType[n + 1];
            int* shared = stackalloc int[n + 1];
            int k = 0;
            bool inserted = present;
            for (int i = 0; i < n; i++)
            {
                if (!inserted && ti < src->Types[i])
                {
                    shared[k] = valueIndex;
                    types[k++] = type;
                    inserted = true;
                }
                shared[k] = src->Types[i] == ti ? valueIndex : src->SharedValues[i];
                types[k++] = WorldOps.GetComponentType(src, i);
            }
            if (!inserted) { shared[k] = valueIndex; types[k++] = type; }
            ArchetypeData* dst = WorldOps.GetOrCreateArchetypeSorted(w, types, k, shared);
            ArchetypeEdge* edge = WorldOps.BuildEdge(w, src, dst);

            IntMap* map;
            if (src->SharedEdges.TryGet(ti, out long m)) map = (IntMap*)m;
            else
            {
                map = (IntMap*)Mem.AllocZeroed(w->Allocator, sizeof(IntMap));
                src->SharedEdges.Set(w->Allocator, ti, (long)map);
            }
            map->Set(w->Allocator, valueIndex, (long)edge);
            return edge;
        }

        // ------------------------------------------------------------------ per entity (main thread)

        /// <summary>
        /// Single-entity add (<see cref="WorldOps.AddComponent"/> dispatches here). Absent: one move straight to the archetype
        /// of the value (null = default). Present: a non-null value behaves like <see cref="Set"/>, null leaves it.
        /// </summary>
        public static void AddComponent(WorldData* w, Entity e, ComponentType type, void* value)
        {
            EntityRecord* r = WorldOps.GetRecordChecked(w, e);
            WorldOps.BeforeSpecialAdd(w, w->ChunkTable[r->ChunkId].Archetype, type);
            int idx = Intern(w, type, value);
            ChunkSlot slot = w->ChunkTable[r->ChunkId];
            ArchetypeData* src = slot.Archetype;
            int col = WorldOps.ColumnOf(src, type.TypeIndex);
            if (col >= 0)
            {
                if (value != null && src->SharedValues[col] != idx)
                    WorldOps.MoveEntity(w, r, e, slot.Chunk, src, GetEdge(w, src, type, idx), out _);
                return;
            }
            ArchetypeEdge* edge = idx == 0 ? WorldOps.GetAddEdge(w, src, type) : GetEdge(w, src, type, idx);
            WorldOps.MoveEntity(w, r, e, slot.Chunk, src, edge, out _);
        }

        /// <summary>Moves the entity to the archetype for <paramref name="value"/>. Throws when it lacks the type.</summary>
        public static void Set(WorldData* w, Entity e, ComponentType type, void* value)
        {
            EntityRecord* r = WorldOps.GetRecordChecked(w, e);
            ChunkSlot slot = w->ChunkTable[r->ChunkId];
            ArchetypeData* src = slot.Archetype;
            int col = WorldOps.ColumnOf(src, type.TypeIndex);
            if (col < 0) WorldOps.ThrowMissing(e, type.TypeIndex);
            int idx = Intern(w, type, value);
            if (src->SharedValues[col] == idx) return;
            if (w->Jobs != null && w->Jobs->InFlight != 0) JobSync.ArchetypeAndType(w, src, type.TypeIndex);
            WorldOps.MoveEntity(w, r, e, slot.Chunk, src, GetEdge(w, src, type, idx), out _);
        }

        /// <summary>The entity's value index of <paramref name="typeIndex"/>. Throws when it is dead or lacks the type.</summary>
        public static int IndexOf(WorldData* w, Entity e, int typeIndex)
        {
            EntityRecord* r = WorldOps.GetRecordChecked(w, e);
            ArchetypeData* a = w->ChunkTable[r->ChunkId].Archetype;
            int col = SharedColumnOf(a, typeIndex);
            if (col < 0) WorldOps.ThrowMissing(e, typeIndex);
            return a->SharedValues[col];
        }

        /// <summary>CreateEntity&lt;T..&gt; hook: moves a new entity to the archetypes of its shared values.</summary>
        public static void SetCreated<T1>(WorldData* w, Entity e, ComponentType* types, in T1 c1) where T1 : unmanaged
        {
            T1 v1 = c1;
            if (types[0].IsShared) Set(w, e, types[0], &v1);
        }

        /// <inheritdoc cref="SetCreated{T1}"/>
        public static void SetCreated<T1, T2>(WorldData* w, Entity e, ComponentType* types, in T1 c1, in T2 c2)
            where T1 : unmanaged where T2 : unmanaged
        {
            SetCreated(w, e, types, c1);
            T2 v2 = c2;
            if (types[1].IsShared) Set(w, e, types[1], &v2);
        }

        /// <inheritdoc cref="SetCreated{T1}"/>
        public static void SetCreated<T1, T2, T3>(WorldData* w, Entity e, ComponentType* types, in T1 c1, in T2 c2, in T3 c3)
            where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged
        {
            SetCreated(w, e, types, c1, c2);
            T3 v3 = c3;
            if (types[2].IsShared) Set(w, e, types[2], &v3);
        }

        /// <inheritdoc cref="SetCreated{T1}"/>
        public static void SetCreated<T1, T2, T3, T4>(WorldData* w, Entity e, ComponentType* types, in T1 c1, in T2 c2, in T3 c3, in T4 c4)
            where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged
        {
            SetCreated(w, e, types, c1, c2, c3);
            T4 v4 = c4;
            if (types[3].IsShared) Set(w, e, types[3], &v4);
        }

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        public static void ThrowSharedAccess()
            => throw new InvalidOperationException("A shared component is read and written through GetSharedComponent<T> / SetSharedComponent<T>, not as a plain component.");

        // ------------------------------------------------------------------ bulk by query (main thread)

        /// <summary>
        /// Bulk add (<paramref name="addMissing"/>) or set of a shared component on every entity matching the query. The value
        /// is interned once; each matched archetype moves whole along its cached edge (a same-layout relabel for a value
        /// change). Archetypes already at the value are untouched, as are archetypes that have the type when
        /// <paramref name="value"/> is null (add without a value keeps it). Set skips archetypes that lack the type. When the
        /// query's enabled-state filter lets only some rows of an archetype through, those entities move one by one.
        /// </summary>
        public static void ChangeForQuery(WorldData* w, QueryData* q, ComponentType type, void* value, bool addMissing)
        {
            int idx = Intern(w, type, value);
            WorldOps.UpdateMatches(w, q);
            int n = q->MatchCount;
            if (n == 0) return;
            // snapshot: moving entities can create archetypes that the query matches
            long bytes = (long)n * sizeof(void*);
            var snapshot = (ArchetypeData**)Mem.Alloc(w->Allocator, bytes);
            Mem.Copy(snapshot, q->Matches, bytes);
            byte* scratch = stackalloc byte[EnableOps.ScratchBytes];
            var filter = (ArchFilter*)scratch;
            var mask = (ulong*)Mem.AlignUp8(scratch + sizeof(ArchFilter));
            try
            {
                if (w->Jobs != null && w->Jobs->InFlight != 0) JobSync.Archetypes(w, snapshot, n, type.TypeIndex);
                if (addMissing) WorldOps.CheckBulkAddForCleanup(w, q, snapshot, n, type, filter, mask);
                for (int i = 0; i < n; i++)
                {
                    ArchetypeData* a = snapshot[i];
                    if (a->EntityCount == 0) continue;
                    int col = WorldOps.ColumnOf(a, type.TypeIndex);
                    if (col < 0 ? !addMissing : value == null || a->SharedValues[col] == idx) continue;
                    if (WorldOps.HasFilter(q, a))
                    {
                        EnableOps.Resolve(q, a, filter);
                        if (!WorldOps.AllRowsPass(a, filter, mask))
                        {
                            // some rows are filtered out by their enabled state: change the passing entities one by one
                            WorldOps.ForEachPassing(w, a, filter, mask, type, value, 1);
                            continue;
                        }
                    }
                    ArchetypeEdge* edge = col < 0 && idx == 0 ? WorldOps.GetAddEdge(w, a, type) : GetEdge(w, a, type, idx);
                    WorldOps.MoveAllInArchetype(w, a, edge, null);
                }
            }
            finally
            {
                Mem.Free(w->Allocator, snapshot, bytes);
            }
        }

        // ------------------------------------------------------------------ command buffer playback (main thread)

        /// <summary>
        /// One shared Add / AddZero / Set command of a grouped playback: walks the archetype graph from <paramref name="cur"/>
        /// without moving data, counting edge steps so the group still moves the entity once at the end.
        /// </summary>
        public static ArchetypeData* PlayStep(WorldData* w, ArchetypeData* cur, bool isSet, ComponentType type, byte* value, Entity e,
            ref ArchetypeEdge* lastEdge, ref int steps)
        {
            int col = WorldOps.ColumnOf(cur, type.TypeIndex);
            if (col < 0)
            {
                if (isSet) WorldOps.ThrowMissing(e, type.TypeIndex);
                int add = Intern(w, type, value);
                lastEdge = add == 0 ? WorldOps.GetAddEdge(w, cur, type) : GetEdge(w, cur, type, add);
                steps++;
                return lastEdge->Dst;
            }
            if (value == null) return cur; // add without a value keeps the present value
            int idx = Intern(w, type, value);
            if (cur->SharedValues[col] == idx) return cur;
            lastEdge = GetEdge(w, cur, type, idx);
            steps++;
            return lastEdge->Dst;
        }

        // ------------------------------------------------------------------ query filters

        /// <summary>True when <paramref name="a"/> holds every filtered shared value of the query.</summary>
        public static bool PassesFilters(QueryData* q, ArchetypeData* a)
        {
            int n = q->Desc.SharedFilterCount;
            for (int i = 0; i < n; i++)
            {
                int col = SharedColumnOf(a, q->Desc.GetSharedFilterType(i));
                if (col < 0 || a->SharedValues[col] != q->Desc.GetSharedFilterValue(i)) return false;
            }
            return true;
        }

        /// <summary>Base query of a query: itself, or the unfiltered query a filtered variant belongs to.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static QueryData* BaseOf(QueryData* q) => q->FilterBase != null ? q->FilterBase : q;

        /// <summary><see cref="WorldOps.GetOrCreateQuery"/> for a normalized description with shared value filters.</summary>
        public static QueryData* GetOrCreateFiltered(WorldData* w, in QueryDesc desc)
        {
            QueryDesc baseDesc = desc;
            baseDesc.ClearSharedComponentFilters();
            QueryData* b = WorldOps.GetOrCreateQuery(w, baseDesc);
            return GetVariant(w, b, desc);
        }

        /// <summary>
        /// The variant of base query <paramref name="b"/> filtered as <paramref name="desc"/> says (normalized; its
        /// non-filter part is ignored: the variant takes b's). An unfiltered description gives b. Created on first use (one
        /// O(archetypes) match, then incremental like any query) and cached in b, so switching a handle between values is a
        /// hash lookup. Main thread.
        /// </summary>
        public static QueryData* GetVariant(WorldData* w, QueryData* b, in QueryDesc desc)
        {
            int n = desc.SharedFilterCount;
            if (n == 0) return b;
            int key = desc.SharedFilterHash();
            QueryData* first = null;
            if (b->FilterVariants.TryGet(key, out long head))
            {
                first = (QueryData*)head;
                for (QueryData* v = first; v != null; v = v->NextVariant)
                    if (v->Desc.SharedFiltersEqual(in desc)) return v;
            }
            QueryDesc vd = b->Desc;
            for (int i = 0; i < n; i++) vd.AddSharedFilterIndex(desc.GetSharedFilterType(i), desc.GetSharedFilterValue(i));
            vd.Normalize();
            QueryData* q = WorldOps.NewQuery(w, vd);
            q->FilterBase = b;
            q->NextVariant = first;
            b->FilterVariants.Set(w->Allocator, key, (long)q);
            WorldOps.UpdateMatches(w, q);
            return q;
        }

        /// <summary>Refreshes the chunk caches of every filtered variant of base query <paramref name="q"/> (system scheduler).</summary>
        public static void UpdateVariantCaches(WorldData* w, QueryData* q)
        {
            ref IntMap map = ref q->FilterVariants;
            for (int i = 0; i < map.Capacity; i++)
            {
                if (map.Keys[i] == IntMap.EmptyKey) continue;
                for (QueryData* v = (QueryData*)map.Values[i]; v != null; v = v->NextVariant) WorldOps.UpdateChunkCache(w, v);
            }
        }

        /// <summary>Frees the filtered variants owned by base query <paramref name="q"/> (no-op for a variant).</summary>
        public static void FreeVariants(WorldData* w, QueryData* q)
        {
            ref IntMap map = ref q->FilterVariants;
            for (int i = 0; i < map.Capacity; i++)
            {
                if (map.Keys[i] == IntMap.EmptyKey) continue;
                QueryData* v = (QueryData*)map.Values[i];
                while (v != null)
                {
                    QueryData* next = v->NextVariant;
                    WorldOps.FreeQuery(w, v);
                    v = next;
                }
            }
            map.Dispose(w->Allocator);
        }

        // ------------------------------------------------------------------ world teardown

        /// <summary>Frees every value store and every archetype's variant edge maps (called first by DestroyWorld).</summary>
        public static void DestroyWorld(WorldData* w)
        {
            NativeAllocator a = w->Allocator;
            for (int i = 0; i < w->ArchetypeCount; i++)
            {
                ref IntMap byType = ref w->Archetypes[i]->SharedEdges;
                for (int k = 0; k < byType.Capacity; k++)
                {
                    if (byType.Keys[k] == IntMap.EmptyKey) continue;
                    var map = (IntMap*)byType.Values[k];
                    for (int j = 0; j < map->Capacity; j++)
                    {
                        if (map->Keys[j] == IntMap.EmptyKey) continue;
                        var e = (ArchetypeEdge*)map->Values[j];
                        Mem.Free(a, e, e->Bytes);
                    }
                    map->Dispose(a);
                    Mem.Free(a, map, sizeof(IntMap));
                }
                byType.Dispose(a);
            }
            ref IntMap stores = ref w->SharedStores;
            for (int k = 0; k < stores.Capacity; k++)
            {
                if (stores.Keys[k] == IntMap.EmptyKey) continue;
                FreeStore(a, (SharedTypeStore*)stores.Values[k]);
            }
            stores.Dispose(a);
        }
    }
}
