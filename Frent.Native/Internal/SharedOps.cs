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
    /// is always the all-zero default value). Values are reference counted by the non-empty archetypes that hold them (taken
    /// when an archetype's first chunk opens, dropped when its last chunk closes) plus explicit pins; a value with neither is
    /// released and its slot reused by the next new value.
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

        /// <summary>True when <paramref name="valueIndex"/> names a value in use (index 0 always is).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsLive(SharedTypeStore* s, int valueIndex)
            => (uint)valueIndex < (uint)s->Count && s->RefCounts[valueIndex] >= 0;

        /// <summary>True when <paramref name="valueIndex"/> names a value of the type that is in use in the world.</summary>
        public static bool IsLive(WorldData* w, int typeIndex, int valueIndex)
        {
            SharedTypeStore* s = TryGetStore(w, typeIndex);
            return s == null ? valueIndex == 0 : IsLive(s, valueIndex);
        }

        private static SharedTypeStore* GetOrCreateStore(WorldData* w, ComponentType type)
        {
            SharedTypeStore* s = TryGetStore(w, type.TypeIndex);
            if (s != null) return s;
            if (!type.IsShared) throw new ArgumentException("ComponentType is not a shared component.", nameof(type));
            NativeAllocator a = w->Allocator;
            byte* fieldMask = null;
            bool managed = false;
            CopyFieldMask(a, type, ref fieldMask, ref managed);
            if (!managed) throw new InvalidOperationException("Frent: a world's first use of a shared component type must be in managed code, not in Burst code.");
            s = (SharedTypeStore*)Mem.AllocZeroed(a, sizeof(SharedTypeStore));
            s->TypeIndex = type.TypeIndex;
            s->ValueSize = type.ElementSize;
            s->Stride = Mem.AlignUp(s->ValueSize < 1 ? 1 : s->ValueSize, 8);
            s->Capacity = 8;
            s->Values = (byte*)Mem.AllocZeroed(a, (long)s->Capacity * s->Stride);
            s->Hashes = (int*)Mem.Alloc(a, (long)s->Capacity * sizeof(int));
            s->NextSameHash = (int*)Mem.Alloc(a, (long)s->Capacity * sizeof(int));
            s->RefCounts = (int*)Mem.AllocZeroed(a, (long)s->Capacity * sizeof(int));
            s->Pins = (int*)Mem.AllocZeroed(a, (long)s->Capacity * sizeof(int));
            s->Gens = (int*)Mem.AllocZeroed(a, (long)s->Capacity * sizeof(int));
            s->FreeHead = -1;
            if (fieldMask != null)
            {
                s->FieldMask = fieldMask;
                s->Scratch = (byte*)Mem.Alloc(a, s->ValueSize);
            }
            // index 0: the default (all-zero) value, never released
            int h = Hash(s->Values, s->ValueSize);
            s->Hashes[0] = h;
            s->NextSameHash[0] = -1;
            s->ByHash.Set(a, h, 0);
            s->Count = 1;
            s->Live = 1;
            w->SharedStores.Set(a, type.TypeIndex, (long)s);
            return s;
        }

        [BurstDiscard]
        private static void CopyFieldMask(in NativeAllocator a, ComponentType type, ref byte* fieldMask, ref bool managed)
        {
            managed = true;
            byte[]? mask = TypeRegistry.FieldByteMask(type.TypeIndex, type.ElementSize);
            if (mask == null) return;
            fieldMask = (byte*)Mem.Alloc(a, mask.Length);
            fixed (byte* m = mask) Mem.CopySmall(fieldMask, m, mask.Length);
        }

        private static SharedTypeStore* GetOrCreateStore(WorldData* w, int typeIndex)
        {
            SharedTypeStore* s = TryGetStore(w, typeIndex);
            return s != null ? s : GetOrCreateStore(w, TypeRegistry.Get(typeIndex));
        }

        private static void FreeStore(in NativeAllocator a, SharedTypeStore* s)
        {
            Mem.Free(a, s->Values, (long)s->Capacity * s->Stride);
            Mem.Free(a, s->Hashes, (long)s->Capacity * sizeof(int));
            Mem.Free(a, s->NextSameHash, (long)s->Capacity * sizeof(int));
            Mem.Free(a, s->RefCounts, (long)s->Capacity * sizeof(int));
            Mem.Free(a, s->Pins, (long)s->Capacity * sizeof(int));
            Mem.Free(a, s->Gens, (long)s->Capacity * sizeof(int));
            if (s->FieldMask != null)
            {
                Mem.Free(a, s->FieldMask, s->ValueSize);
                Mem.Free(a, s->Scratch, s->ValueSize);
            }
            s->ByHash.Dispose(a);
            s->Watch.Dispose(a); // the bindings belong to their query variants
            Mem.Free(a, s, sizeof(SharedTypeStore));
        }

        /// <summary>Bytewise hash of a value (never <see cref="IntMap.EmptyKey"/>).</summary>
        public static int Hash(byte* p, int n)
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
        /// it when new. O(1) amortized. A new value holds no reference: it is released by the first
        /// <see cref="ReleaseIfUnused"/> (or reference drop) that finds no archetype holding it.
        /// </summary>
        public static int Intern(WorldData* w, ComponentType type, void* value) => Intern(w, type, value, out _);

        /// <inheritdoc cref="Intern(WorldData*, ComponentType, void*)"/>
        public static int Intern(WorldData* w, ComponentType type, void* value, out bool created)
        {
            created = false;
            if (value == null) return 0;
            SharedTypeStore* s = GetOrCreateStore(w, type);
            int n = s->ValueSize;
            if (n == 0) return 0;
            value = Canonical(s, value);
            int h = Hash((byte*)value, n);
            int idx = Find(s, (byte*)value, h);
            if (idx >= 0) return idx;

            if (s->FreeHead >= 0)
            {
                idx = s->FreeHead;
                s->FreeHead = s->NextSameHash[idx];
            }
            else
            {
                if (s->Count == s->Capacity)
                {
                    if (s->Capacity >= MaxValues) throw new InvalidOperationException("Too many distinct values of one shared component type.");
                    NativeAllocator a = w->Allocator;
                    int cap = s->Capacity, newCap = cap * 2;
                    long used = s->Count;
                    s->Values = (byte*)Mem.Realloc(a, s->Values, (long)cap * s->Stride, (long)newCap * s->Stride, used * s->Stride);
                    s->Hashes = (int*)Mem.Realloc(a, s->Hashes, (long)cap * sizeof(int), (long)newCap * sizeof(int), used * sizeof(int));
                    s->NextSameHash = (int*)Mem.Realloc(a, s->NextSameHash, (long)cap * sizeof(int), (long)newCap * sizeof(int), used * sizeof(int));
                    s->RefCounts = (int*)Mem.Realloc(a, s->RefCounts, (long)cap * sizeof(int), (long)newCap * sizeof(int), used * sizeof(int));
                    s->Pins = (int*)Mem.Realloc(a, s->Pins, (long)cap * sizeof(int), (long)newCap * sizeof(int), used * sizeof(int));
                    s->Gens = (int*)Mem.Realloc(a, s->Gens, (long)cap * sizeof(int), (long)newCap * sizeof(int), used * sizeof(int));
                    s->Capacity = newCap;
                }
                idx = s->Count++;
                s->Gens[idx] = 0;
            }
            byte* dst = s->Values + (long)idx * s->Stride;
            Mem.Clear(dst, s->Stride);
            Mem.CopySmall(dst, value, n);
            s->Hashes[idx] = h;
            s->NextSameHash[idx] = s->ByHash.TryGet(h, out long head) ? (int)head : -1;
            s->ByHash.Set(w->Allocator, h, idx);
            s->RefCounts[idx] = 0;
            s->Pins[idx] = 0;
            s->Live++;
            created = true;
            if (s->Watch.Count != 0) OnValueCreated(w, s, idx, h);
            return idx;
        }

        /// <summary>The index of <paramref name="value"/>, or -1 when it is not in use (the default value is always 0).</summary>
        public static int Lookup(WorldData* w, ComponentType type, void* value)
        {
            if (value == null) return 0;
            int n = type.ElementSize;
            SharedTypeStore* s = TryGetStore(w, type.TypeIndex);
            if (s == null)
            {
                bool isDefault = true;
                for (int i = 0; i < n; i++) isDefault &= ((byte*)value)[i] == 0;
                if (!isDefault) CompareFieldsToDefault(type, (byte*)value, n, ref isDefault);
                return isDefault ? 0 : -1;
            }
            if (n == 0) return 0;
            value = Canonical(s, value);
            return Find(s, (byte*)value, Hash((byte*)value, n));
        }

        /// <summary>Looks past the padding bytes, which may hold anything. Burst code leaves it out and may miss a default value.</summary>
        [BurstDiscard]
        private static void CompareFieldsToDefault(ComponentType type, byte* value, int n, ref bool isDefault)
        {
            byte[]? mask = TypeRegistry.FieldByteMask(type.TypeIndex, n);
            if (mask == null) return;
            isDefault = true;
            for (int i = 0; i < n; i++) isDefault &= value[i] == 0 || mask[i] == 0;
        }

        /// <summary>
        /// <paramref name="value"/> with its padding bytes cleared (in the store's scratch buffer), so equal field values
        /// hash and compare equal whatever the compiler left in the padding; the value itself when the type has none.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void* Canonical(SharedTypeStore* s, void* value)
        {
            if (s->FieldMask == null || value == s->Scratch) return value;
            byte* src = (byte*)value, dst = s->Scratch, m = s->FieldMask;
            int n = s->ValueSize;
            for (int i = 0; i < n; i++) dst[i] = (byte)(src[i] & (byte)-m[i]);
            return dst;
        }

        /// <summary>Number of values of the type in use (the default value at index 0 included).</summary>
        public static int Count(WorldData* w, int typeIndex)
        {
            SharedTypeStore* s = TryGetStore(w, typeIndex);
            return s == null ? 1 : s->Live;
        }

        /// <summary>The slot generation of a value index (bumped each time the slot is released); 0 when there is no store.</summary>
        public static int GenerationOf(WorldData* w, int typeIndex, int valueIndex)
        {
            SharedTypeStore* s = TryGetStore(w, typeIndex);
            return s == null || (uint)valueIndex >= (uint)s->Count ? 0 : s->Gens[valueIndex];
        }

        // ------------------------------------------------------------------ reference counts

        /// <summary>Main thread: interns <paramref name="value"/> and adds an explicit reference (released by <see cref="Unpin"/>).</summary>
        public static int Pin(WorldData* w, ComponentType type, void* value)
        {
            int idx = Intern(w, type, value);
            if (idx > 0) TryGetStore(w, type.TypeIndex)->Pins[idx]++;
            return idx;
        }

        /// <summary>Main thread: drops one <see cref="Pin"/> reference of <paramref name="value"/>. False when it held none.</summary>
        public static bool Unpin(WorldData* w, ComponentType type, void* value)
        {
            int idx = Lookup(w, type, value);
            if (idx <= 0) return false;
            SharedTypeStore* s = TryGetStore(w, type.TypeIndex);
            if (s->Pins[idx] == 0) return false;
            if (--s->Pins[idx] == 0 && s->RefCounts[idx] == 0) FreeValue(w, s, idx);
            return true;
        }

        /// <summary>Releases a value that no archetype holds and nothing pins (a value interned by an operation that moved nothing).</summary>
        public static void ReleaseIfUnused(WorldData* w, int typeIndex, int valueIndex)
        {
            if (valueIndex <= 0) return;
            SharedTypeStore* s = TryGetStore(w, typeIndex);
            if (s == null || !IsLive(s, valueIndex)) return;
            if (s->RefCounts[valueIndex] == 0 && s->Pins[valueIndex] == 0) FreeValue(w, s, valueIndex);
        }

        /// <summary>Records a value interned by command buffer playback; <see cref="SweepFresh"/> releases it if it ends up unused.</summary>
        public static void PushFresh(WorldData* w, int typeIndex, int valueIndex)
        {
            if (w->SharedFreshCount + 2 > w->SharedFreshCapacity)
            {
                int cap = w->SharedFreshCapacity == 0 ? 16 : w->SharedFreshCapacity * 2;
                w->SharedFresh = (int*)Mem.Realloc(w->Allocator, w->SharedFresh, (long)w->SharedFreshCapacity * sizeof(int), (long)cap * sizeof(int),
                    (long)w->SharedFreshCount * sizeof(int));
                w->SharedFreshCapacity = cap;
            }
            w->SharedFresh[w->SharedFreshCount++] = typeIndex;
            w->SharedFresh[w->SharedFreshCount++] = valueIndex;
        }

        /// <summary>Releases the recorded fresh values that no archetype holds (end of command buffer playback).</summary>
        public static void SweepFresh(WorldData* w)
        {
            int n = w->SharedFreshCount;
            w->SharedFreshCount = 0;
            for (int i = 0; i < n; i += 2) ReleaseIfUnused(w, w->SharedFresh[i], w->SharedFresh[i + 1]);
        }

        /// <summary>
        /// An archetype's first chunk opens: every non-default shared value it holds gains a reference. Throws (changing
        /// nothing) when one of its values was released, which only a stale <c>Archetype</c> handle can cause.
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void AddArchetypeRefs(WorldData* w, ArchetypeData* a)
        {
            int n = a->TypeCount;
            for (int col = 0; col < n; col++)
            {
                int v = a->SharedValues[col];
                if (v <= 0) continue;
                SharedTypeStore* s = TryGetStore(w, a->Types[col]);
                if (s == null || !IsLive(s, v))
                    throw new InvalidOperationException("Frent.Native: the archetype's shared component value was released (no entity held it). Get the archetype again from a value.");
            }
            for (int col = 0; col < n; col++)
            {
                int v = a->SharedValues[col];
                if (v > 0) TryGetStore(w, a->Types[col])->RefCounts[v]++;
            }
        }

        /// <summary>An archetype's last chunk closed: its non-default shared values lose a reference; unreferenced ones are released.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void ReleaseArchetypeRefs(WorldData* w, ArchetypeData* a)
        {
            int n = a->TypeCount;
            for (int col = 0; col < n; col++)
            {
                int v = a->SharedValues[col];
                if (v <= 0) continue;
                SharedTypeStore* s = TryGetStore(w, a->Types[col]);
                if (--s->RefCounts[v] == 0 && s->Pins[v] == 0) FreeValue(w, s, v);
            }
        }

        /// <summary>Releases slot <paramref name="idx"/>: unlinks it from its hash chain, pushes it on the free chain, unbinds the variants filtering on it.</summary>
        private static void FreeValue(WorldData* w, SharedTypeStore* s, int idx)
        {
            int h = s->Hashes[idx];
            s->ByHash.TryGet(h, out long headL);
            int head = (int)headL;
            if (head == idx)
            {
                int next = s->NextSameHash[idx];
                if (next >= 0) s->ByHash.Set(w->Allocator, h, next);
                else s->ByHash.Remove(h);
            }
            else
            {
                int prev = head;
                while (s->NextSameHash[prev] != idx) prev = s->NextSameHash[prev];
                s->NextSameHash[prev] = s->NextSameHash[idx];
            }
            s->RefCounts[idx] = -1;
            s->Pins[idx] = 0;
            s->Gens[idx]++;
            s->NextSameHash[idx] = s->FreeHead;
            s->FreeHead = idx;
            s->Live--;
            if (s->Watch.Count != 0) OnValueFreed(w, s, idx, h);
        }

        // ------------------------------------------------------------------ filtered variants follow their values

        /// <summary>A new value got slot <paramref name="idx"/>: variants waiting for it (equal bytes) bind to the index and rematch.</summary>
        private static void OnValueCreated(WorldData* w, SharedTypeStore* s, int idx, int hash)
        {
            if (!s->Watch.TryGet(hash, out long head)) return;
            byte* value = s->Values + (long)idx * s->Stride;
            for (var b = (SharedFilterBinding*)head; b != null; b = b->NextWatch)
            {
                if (b->Hash != hash || !BytesEqual(b->Value, value, b->Size)) continue;
                QueryData* q = b->Query;
                q->Desc.SetSharedFilterValueAt(b->Slot, idx);
                q->MatchCount = 0;
                q->ArchetypesSeen = 0;       // rematch on next use: the slot's archetypes may exist already
                q->FlatStructureVersion = -1;
                q->FlatCount = 0;
            }
        }

        /// <summary>Slot <paramref name="idx"/> was released: variants bound to it match nothing until the value comes back.</summary>
        private static void OnValueFreed(WorldData* w, SharedTypeStore* s, int idx, int hash)
        {
            if (!s->Watch.TryGet(hash, out long head)) return;
            for (var b = (SharedFilterBinding*)head; b != null; b = b->NextWatch)
            {
                QueryData* q = b->Query;
                if (q->Desc.GetSharedFilterValue(b->Slot) != idx) continue;
                q->Desc.SetSharedFilterValueAt(b->Slot, -1);
                q->MatchCount = 0;
                q->ArchetypesSeen = w->ArchetypeCount; // nothing matches -1: no rescan needed
                q->FlatStructureVersion = -1;
                q->FlatCount = 0;
            }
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
            if (JobSync.Pending(w)) JobSync.ArchetypeAndType(w, src, type.TypeIndex);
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
        /// is interned once; each matched archetype whose rows all pass moves whole along its cached edge (a same-layout
        /// relabel for a value change). Archetypes already at the value are untouched, as are archetypes that have the type when
        /// <paramref name="value"/> is null (add without a value keeps it). Set skips archetypes that lack the type. Rows that
        /// the query's enabled-state filter or change filter (against <paramref name="since"/>) rejects stay where they are: when
        /// only some rows of an archetype pass, the passing entities move one by one. With a change filter every archetype is
        /// classified and the passing entities collected before the first move, since a move marks the chunks it lands in.
        /// </summary>
        public static void ChangeForQuery(WorldData* w, QueryData* q, uint since, ComponentType type, void* value, bool addMissing)
        {
            int idx = Intern(w, type, value);
            WorldOps.UpdateMatches(w, q);
            int n = q->MatchCount;
            if (n == 0)
            {
                ReleaseIfUnused(w, type.TypeIndex, idx);
                return;
            }
            // snapshot: moving entities can create archetypes that the query matches
            long bytes = (long)n * sizeof(void*);
            var snapshot = (ArchetypeData**)Mem.Alloc(w->Allocator, bytes);
            Mem.Copy(snapshot, q->Matches, bytes);
            byte* scratch = stackalloc byte[EnableOps.ScratchBytes];
            var filter = (ArchFilter*)scratch;
            var mask = (ulong*)Mem.AlignUp8(scratch + sizeof(ArchFilter));
            try
            {
                if (JobSync.Pending(w)) JobSync.Archetypes(w, snapshot, n, type.TypeIndex);
                if (addMissing) WorldOps.CheckBulkAddForCleanup(w, q, snapshot, n, type, filter, mask);
                if (q->ChangeCount != 0)
                {
                    ChangeForChangeFiltered(w, q, since, snapshot, n, filter, mask, type, value, idx, addMissing);
                    return;
                }
                for (int i = 0; i < n; i++)
                {
                    ArchetypeData* a = snapshot[i];
                    if (!NeedsChange(a, type, value, idx, addMissing, out int col)) continue;
                    if (WorldOps.HasFilter(q, a))
                    {
                        EnableOps.Resolve(q, a, filter, since);
                        if (!WorldOps.AllRowsPass(a, filter, mask))
                        {
                            // some rows are filtered out by their enabled state: change the passing entities one by one
                            WorldOps.ForEachPassing(w, a, filter, mask, type, value, 1);
                            continue;
                        }
                    }
                    MoveWhole(w, a, type, col, idx);
                }
            }
            finally
            {
                Mem.Free(w->Allocator, snapshot, bytes);
                ReleaseIfUnused(w, type.TypeIndex, idx); // interned for a query that moved nothing
            }
        }

        /// <summary>True when the archetype has entities that a bulk add or set of the value would change.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool NeedsChange(ArchetypeData* a, ComponentType type, void* value, int idx, bool addMissing, out int col)
        {
            col = WorldOps.ColumnOf(a, type.TypeIndex);
            if (a->EntityCount == 0) return false;
            return col < 0 ? addMissing : value != null && a->SharedValues[col] != idx;
        }

        private static void MoveWhole(WorldData* w, ArchetypeData* a, ComponentType type, int col, int idx)
        {
            ArchetypeEdge* edge = col < 0 && idx == 0 ? WorldOps.GetAddEdge(w, a, type) : GetEdge(w, a, type, idx);
            WorldOps.MoveAllInArchetype(w, a, edge, null);
        }

        /// <summary>
        /// <see cref="ChangeForQuery"/> for a change-filtered query: classifies every archetype (all rows pass, none, some) and
        /// collects the passing entities of the partial ones before anything moves, then moves the archetypes that pass whole
        /// and the collected entities one by one (the same order as the other bulk operations).
        /// </summary>
        private static void ChangeForChangeFiltered(WorldData* w, QueryData* q, uint since, ArchetypeData** snapshot, int n,
            ArchFilter* filter, ulong* mask, ComponentType type, void* value, int idx, bool addMissing)
        {
            long total = 0;
            for (int i = 0; i < n; i++) total += snapshot[i]->EntityCount;
            long listBytes = Math.Max(1, total) * sizeof(Entity);
            long kindBytes = n;
            var list = (Entity*)Mem.Alloc(w->Allocator, listBytes);
            var whole = (byte*)Mem.AllocZeroed(w->Allocator, kindBytes);
            try
            {
                int count = 0;
                for (int i = 0; i < n; i++)
                {
                    ArchetypeData* a = snapshot[i];
                    if (!NeedsChange(a, type, value, idx, addMissing, out _)) continue;
                    EnableOps.Resolve(q, a, filter, since);
                    if (WorldOps.AllRowsPass(a, filter, mask)) { whole[i] = 1; continue; }
                    for (int ci = 0; ci < a->ChunkCount; ci++)
                    {
                        ChunkHeader* c = a->Chunks[ci];
                        int r = EnableOps.Evaluate(filter, a, c, mask);
                        if (r == 0) continue;
                        int* ents = (int*)((byte*)c + a->EntityOffset);
                        for (int row = 0; row < c->Count; row++)
                        {
                            if (r > 0 && !EnableOps.Get(mask, row)) continue;
                            int ei = ents[row];
                            list[count++] = new Entity(ei, w->Entities[ei].Version);
                        }
                    }
                }
                for (int i = 0; i < n; i++)
                {
                    if (whole[i] == 0) continue;
                    ArchetypeData* a = snapshot[i];
                    if (!NeedsChange(a, type, value, idx, addMissing, out int col)) continue;
                    MoveWhole(w, a, type, col, idx);
                }
                for (int i = 0; i < count; i++) AddComponent(w, list[i], type, value); // add, or set when present
            }
            finally
            {
                Mem.Free(w->Allocator, whole, kindBytes);
                Mem.Free(w->Allocator, list, listBytes);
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
                int add = Intern(w, type, value, out bool fresh);
                if (fresh) PushFresh(w, type.TypeIndex, add); // released at the end of playback unless an entity ends up with it
                lastEdge = add == 0 ? WorldOps.GetAddEdge(w, cur, type) : GetEdge(w, cur, type, add);
                steps++;
                return lastEdge->Dst;
            }
            if (value == null) return cur; // add without a value keeps the present value
            int idx = Intern(w, type, value, out bool created);
            if (created) PushFresh(w, type.TypeIndex, idx);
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

        /// <summary>
        /// <see cref="WorldOps.GetOrCreateQuery"/> for a normalized description with shared value filters. Each filter's value
        /// index is resolved to the value (it must be in use: an index from <c>GetSharedValueIndex</c>,
        /// <c>GetSharedComponentIndex</c>, <c>InternSharedValue</c> or the query builder); the variant then filters by value.
        /// A value the builder interned that no entity holds is released afterwards (the variant waits for it).
        /// </summary>
        public static QueryData* GetOrCreateFiltered(WorldData* w, in QueryDesc desc)
        {
            QueryDesc baseDesc = desc;
            baseDesc.ClearSharedComponentFilters();
            QueryData* b = WorldOps.GetOrCreateQuery(w, baseDesc);
            int n = desc.SharedFilterCount;
            int* types = stackalloc int[QueryDesc.MaxSharedFilters];
            byte** values = stackalloc byte*[QueryDesc.MaxSharedFilters];
            for (int i = 0; i < n; i++)
            {
                int t = desc.GetSharedFilterType(i), idx = desc.GetSharedFilterValue(i);
                SharedTypeStore* s = GetOrCreateStore(w, t);
                if (!IsLive(s, idx))
                    throw new ArgumentException("A shared component value filter names a value index that is not in use in this world.", nameof(desc));
                types[i] = t;
                values[i] = s->Values + (long)idx * s->Stride;
            }
            QueryData* q = GetVariant(w, b, n, types, values);
            for (int i = 0; i < n; i++) ReleaseIfUnused(w, desc.GetSharedFilterType(i), desc.GetSharedFilterValue(i));
            return q;
        }

        /// <summary>
        /// The variant of base query <paramref name="b"/> filtered by <paramref name="n"/> (type, value) pairs (distinct
        /// types; any order; each value ElementSize bytes). No filter gives b. Variants are identified by their values'
        /// bytes, not by value indices: a variant keeps a copy of each value, matches the value's archetypes while the value is
        /// in use and nothing while it is not, and follows the value to whatever index it gets when it comes back. Created on
        /// first use (one O(archetypes) match, then incremental like any query) and cached in b, so switching a handle between
        /// values is a hash lookup. Never interns. Main thread.
        /// </summary>
        public static QueryData* GetVariant(WorldData* w, QueryData* b, int n, int* types, byte** values)
        {
            if (n == 0) return b;
            if (n > QueryDesc.MaxSharedFilters) throw new InvalidOperationException("A query holds at most 8 shared component value filters.");
            int* t = stackalloc int[n];
            byte** v = stackalloc byte*[n];
            int* sizes = stackalloc int[n];
            int* hashes = stackalloc int[n];
            for (int i = 0; i < n; i++)
            {
                // insertion sort by type index (the normalized filter order)
                int j = i - 1;
                while (j >= 0 && t[j] > types[i]) { t[j + 1] = t[j]; v[j + 1] = v[j]; j--; }
                if (j >= 0 && t[j] == types[i]) throw new ArgumentException("Two shared component value filters on one type.");
                t[j + 1] = types[i];
                v[j + 1] = values[i];
            }
            uint key = 0x811C9DC5u ^ (uint)n;
            for (int i = 0; i < n; i++)
            {
                SharedTypeStore* s = GetOrCreateStore(w, t[i]);
                sizes[i] = s->ValueSize;
                v[i] = (byte*)Canonical(s, v[i]); // each type once, so each store's scratch holds one value
                hashes[i] = Hash(v[i], sizes[i]);
                key = (key ^ (uint)t[i]) * 0x01000193u;
                key = (key ^ (uint)hashes[i]) * 0x9E3779B1u;
                key ^= key >> 15;
            }
            int k = (int)key == IntMap.EmptyKey ? 0 : (int)key;

            QueryData* first = null;
            if (b->FilterVariants.TryGet(k, out long head))
            {
                first = (QueryData*)head;
                for (QueryData* q0 = first; q0 != null; q0 = q0->NextVariant)
                    if (SameFilters(q0, n, t, v, sizes, hashes)) return q0;
            }

            QueryDesc vd = b->Desc;
            for (int i = 0; i < n; i++)
            {
                int idx = Find(TryGetStore(w, t[i]), v[i], hashes[i]);
                if (sizes[i] == 0) idx = 0;
                vd.AddSharedFilterIndex(t[i], idx); // -1 while the value is not in use: nothing matches
            }
            vd.Normalize();
            QueryData* q = WorldOps.NewQuery(w, vd);
            q->FilterBase = b;
            q->NextVariant = first;
            b->FilterVariants.Set(w->Allocator, k, (long)q);

            // bindings: the value bytes, watched by their store so the variant follows the value
            long nodeBytes = Mem.AlignUp(n * sizeof(SharedFilterBinding), 16);
            long total = nodeBytes;
            for (int i = 0; i < n; i++) total += Mem.AlignUp(sizes[i], 8);
            var nodes = (SharedFilterBinding*)Mem.AllocZeroed(w->Allocator, total);
            q->FilterBindings = nodes;
            q->FilterBindingBytes = total;
            byte* bytes = (byte*)nodes + nodeBytes;
            for (int i = 0; i < n; i++)
            {
                SharedFilterBinding* node = nodes + i;
                node->Query = q;
                node->TypeIndex = t[i];
                node->Slot = i;
                node->Hash = hashes[i];
                node->Size = sizes[i];
                node->Value = bytes;
                Mem.Copy(bytes, v[i], sizes[i]);
                bytes += Mem.AlignUp(sizes[i], 8);
                if (sizes[i] == 0 || vd.GetSharedFilterValue(i) == 0) continue; // the default value is never released
                SharedTypeStore* s = TryGetStore(w, t[i]);
                node->NextWatch = s->Watch.TryGet(hashes[i], out long wh) ? (SharedFilterBinding*)wh : null;
                s->Watch.Set(w->Allocator, hashes[i], (long)node);
            }
            WorldOps.UpdateMatches(w, q);
            return q;
        }

        private static bool SameFilters(QueryData* q, int n, int* t, byte** v, int* sizes, int* hashes)
        {
            if (q->Desc.SharedFilterCount != n) return false;
            SharedFilterBinding* nodes = q->FilterBindings;
            for (int i = 0; i < n; i++)
                if (nodes[i].TypeIndex != t[i] || nodes[i].Hash != hashes[i] || nodes[i].Size != sizes[i] || !BytesEqual(nodes[i].Value, v[i], sizes[i]))
                    return false;
            return true;
        }

        /// <summary>
        /// The filters of a handle's query as (type, value pointer) pairs: those of its variant (in filter order), none for a
        /// base query. Returns the count.
        /// </summary>
        public static int GetFilters(QueryData* q, int* types, byte** values)
        {
            if (q->FilterBase == null) return 0;
            int n = q->Desc.SharedFilterCount;
            for (int i = 0; i < n; i++)
            {
                types[i] = q->FilterBindings[i].TypeIndex;
                values[i] = q->FilterBindings[i].Value;
            }
            return n;
        }

        /// <summary>Frees a variant's bindings (world teardown only: the stores are already gone, so nothing is unlinked).</summary>
        public static void FreeBindings(WorldData* w, QueryData* q)
        {
            if (q->FilterBindings != null) Mem.Free(w->Allocator, q->FilterBindings, q->FilterBindingBytes);
            q->FilterBindings = null;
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
            Mem.Free(a, w->SharedFresh, (long)w->SharedFreshCapacity * sizeof(int));
            w->SharedFresh = null;
        }
    }
}
