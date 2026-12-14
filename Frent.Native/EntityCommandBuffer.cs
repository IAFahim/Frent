using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace Frent.Native
{
    /// <summary>
    /// Records structural changes (create, destroy, add, remove, set) to play back later on the main thread. The buffer is a
    /// handle over native memory: copy it freely, dispose it once. Commands recorded directly on the buffer play back first,
    /// in recording order; commands recorded through <see cref="ParallelWriter"/> follow, stably sorted by their sort key
    /// (use the chunk index in the query), so playback order does not depend on thread timing as long as each sort key is
    /// written by one thread. <see cref="Playback"/> empties the buffer so it can be reused; its memory blocks are kept
    /// until <see cref="Dispose"/> or <see cref="ClearAndRelease"/>.
    /// </summary>
    public unsafe struct EntityCommandBuffer : IDisposable
    {
        internal EcbData* _data;

        internal EntityCommandBuffer(NativeAllocator allocator) => _data = EcbOps.Create(allocator);

        /// <summary>Creates a command buffer with the given allocator (usually the world's).</summary>
        public static EntityCommandBuffer Create(NativeAllocator allocator) => new EntityCommandBuffer(allocator);

        /// <summary>True until disposed.</summary>
        public readonly bool IsCreated => _data != null;

        /// <summary>Number of deferred entities created since the last playback.</summary>
        public readonly int DeferredEntityCount => _data->DeferredCount;

        /// <summary>Counts the recorded commands (walks the buffer; main thread).</summary>
        public readonly int CountCommands() => EcbOps.CountCommands(_data);

        /// <summary>Records creating an entity in <paramref name="archetype"/>; returns a deferred entity usable in later commands of this buffer.</summary>
        public readonly Entity CreateEntity(Archetype archetype) => EcbOps.WriteCreate(_data, 0, int.MinValue, archetype._data);

        /// <summary>Records destroying an entity (a no-op at playback when it no longer exists).</summary>
        public readonly void DestroyEntity(Entity e) => EcbOps.WriteSimple(_data, 0, int.MinValue, EcbOps.KindDestroy, e, default);

        /// <summary>Records adding a component (main thread: reads <see cref="ComponentType{T}"/>).</summary>
        public readonly void AddComponent<T>(Entity e, in T value) where T : unmanaged
        {
            T copy = value;
            EcbOps.WriteValue(_data, 0, int.MinValue, EcbOps.KindAdd, e, ComponentType<T>.Value, &copy);
        }

        /// <summary>Records adding a component with an explicit type (job-safe).</summary>
        public readonly void AddComponent<T>(Entity e, ComponentType type, in T value) where T : unmanaged
        {
            T copy = value;
            EcbOps.WriteValue(_data, 0, int.MinValue, EcbOps.KindAdd, e, type, &copy);
        }

        /// <summary>Records adding a zeroed component or tag.</summary>
        public readonly void AddComponent(Entity e, ComponentType type) => EcbOps.WriteValue(_data, 0, int.MinValue, EcbOps.KindAdd, e, type, null);

        /// <summary>Records removing a component (main thread: reads <see cref="ComponentType{T}"/>).</summary>
        public readonly void RemoveComponent<T>(Entity e) where T : unmanaged
            => EcbOps.WriteSimple(_data, 0, int.MinValue, EcbOps.KindRemove, e, ComponentType<T>.Value);

        /// <summary>Records removing a component with an explicit type.</summary>
        public readonly void RemoveComponent(Entity e, ComponentType type) => EcbOps.WriteSimple(_data, 0, int.MinValue, EcbOps.KindRemove, e, type);

        /// <summary>Records setting a component (main thread: reads <see cref="ComponentType{T}"/>).</summary>
        public readonly void SetComponent<T>(Entity e, in T value) where T : unmanaged
        {
            T copy = value;
            EcbOps.WriteValue(_data, 0, int.MinValue, EcbOps.KindSet, e, ComponentType<T>.Value, &copy);
        }

        /// <summary>Records setting a component with an explicit type.</summary>
        public readonly void SetComponent<T>(Entity e, ComponentType type, in T value) where T : unmanaged
        {
            T copy = value;
            EcbOps.WriteValue(_data, 0, int.MinValue, EcbOps.KindSet, e, type, &copy);
        }

        /// <summary>A writer that many threads may use at once.</summary>
        public readonly ParallelWriter AsParallelWriter() => new ParallelWriter(_data);

        /// <summary>Plays back all commands on <paramref name="world"/> (main thread), then empties the buffer.</summary>
        public readonly void Playback(ref NativeWorld world) => EcbOps.Playback(_data, world._data);

        /// <summary>Drops all recorded commands without playing them (keeps the buffer's memory for reuse).</summary>
        public readonly void Clear() => EcbOps.Reset(_data);

        /// <summary>Drops all recorded commands and frees the buffer's blocks.</summary>
        public readonly void ClearAndRelease() => EcbOps.FreeBlocks(_data);

        /// <summary>Frees the buffer's native memory.</summary>
        public void Dispose()
        {
            if (_data == null) return;
            EcbOps.Destroy(_data);
            _data = null;
        }

        /// <summary>
        /// Thread-safe recording handle. Every method takes a sort key; commands play back stably sorted by it.
        /// Commands are appended into 64 lanes picked by the sort key, each lane growing through an atomic counter.
        /// The overloads that take a <see cref="ComponentType"/> are Burst-safe; the others read <see cref="ComponentType{T}"/>.
        /// </summary>
        public struct ParallelWriter
        {
            private readonly EcbData* _data;

            internal ParallelWriter(EcbData* data) => _data = data;

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private static int Lane(int sortKey) => 1 + (int)(((uint)sortKey * 0x9E3779B1u) >> 26);

            /// <summary>Records creating an entity; returns a deferred entity.</summary>
            public readonly Entity CreateEntity(int sortKey, Archetype archetype)
                => EcbOps.WriteCreate(_data, Lane(sortKey), sortKey, archetype._data);

            /// <summary>Records destroying an entity.</summary>
            public readonly void DestroyEntity(int sortKey, Entity e)
                => EcbOps.WriteSimple(_data, Lane(sortKey), sortKey, EcbOps.KindDestroy, e, default);

            /// <summary>Records adding a component with an explicit type (Burst-safe).</summary>
            public readonly void AddComponent<T>(int sortKey, Entity e, ComponentType type, in T value) where T : unmanaged
            {
                T copy = value;
                EcbOps.WriteValue(_data, Lane(sortKey), sortKey, EcbOps.KindAdd, e, type, &copy);
            }

            /// <summary>Records adding a component (.NET only: reads <see cref="ComponentType{T}"/>).</summary>
            public readonly void AddComponent<T>(int sortKey, Entity e, in T value) where T : unmanaged
            {
                T copy = value;
                EcbOps.WriteValue(_data, Lane(sortKey), sortKey, EcbOps.KindAdd, e, ComponentType<T>.Value, &copy);
            }

            /// <summary>Records adding a zeroed component or tag.</summary>
            public readonly void AddComponent(int sortKey, Entity e, ComponentType type)
                => EcbOps.WriteValue(_data, Lane(sortKey), sortKey, EcbOps.KindAdd, e, type, null);

            /// <summary>Records removing a component.</summary>
            public readonly void RemoveComponent(int sortKey, Entity e, ComponentType type)
                => EcbOps.WriteSimple(_data, Lane(sortKey), sortKey, EcbOps.KindRemove, e, type);

            /// <summary>Records removing a component (.NET only: reads <see cref="ComponentType{T}"/>).</summary>
            public readonly void RemoveComponent<T>(int sortKey, Entity e) where T : unmanaged
                => EcbOps.WriteSimple(_data, Lane(sortKey), sortKey, EcbOps.KindRemove, e, ComponentType<T>.Value);

            /// <summary>Records setting a component with an explicit type (Burst-safe).</summary>
            public readonly void SetComponent<T>(int sortKey, Entity e, ComponentType type, in T value) where T : unmanaged
            {
                T copy = value;
                EcbOps.WriteValue(_data, Lane(sortKey), sortKey, EcbOps.KindSet, e, type, &copy);
            }

            /// <summary>Records setting a component (.NET only: reads <see cref="ComponentType{T}"/>).</summary>
            public readonly void SetComponent<T>(int sortKey, Entity e, in T value) where T : unmanaged
            {
                T copy = value;
                EcbOps.WriteValue(_data, Lane(sortKey), sortKey, EcbOps.KindSet, e, ComponentType<T>.Value, &copy);
            }
        }
    }

    [StructLayout(LayoutKind.Explicit, Size = 64)]
    internal unsafe struct EcbLane
    {
        [FieldOffset(0)] public volatile EcbBlock* Current;
        [FieldOffset(8)] public EcbBlock* Head;
        [FieldOffset(16)] public int Lock;
    }

    [StructLayout(LayoutKind.Explicit, Size = 64)]
    internal unsafe struct EcbBlock
    {
        [FieldOffset(0)] public EcbBlock* Next;
        [FieldOffset(8)] public int Capacity;
        [FieldOffset(12)] public int Used;
        public const int HeaderSize = 64;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct EcbCmd
    {
        public int SortKey;
        public int Kind;
        public int Size;
        public int TypeIndex;
        public int TypeSize;
        public int TypeAlign;
        public Entity Entity;
        public const int HeaderSize = 32;
    }

    internal unsafe struct EcbData
    {
        public NativeAllocator Allocator;
        public EcbLane* Lanes;
        public int DeferredCount;
        public byte* Scratch;        // playback scratch (sort entries + remap), kept between playbacks
        public long ScratchBytes;
    }

    /// <summary>A run of consecutive commands in one lane block that share a sort key.</summary>
    internal unsafe struct EcbEntry
    {
        public int Key;
        public int Count;
        public byte* Cmd;
    }

    internal static unsafe class EcbOps
    {
        public const int LaneCount = 65; // lane 0: direct (main thread); 1..64: parallel writers
        public const int BlockBytes = 16 * 1024 - EcbBlock.HeaderSize;
        public const int KindCreate = 1, KindDestroy = 2, KindAdd = 3, KindRemove = 4, KindSet = 5;

        public static EcbData* Create(in NativeAllocator alloc)
        {
            if (!alloc.IsValid) throw new ArgumentException("Allocator is not valid.");
            var d = (EcbData*)Mem.AllocZeroed(alloc, sizeof(EcbData), 64);
            d->Allocator = alloc;
            d->Lanes = (EcbLane*)Mem.AllocZeroed(alloc, (long)LaneCount * sizeof(EcbLane), 64);
            return d;
        }

        public static void Destroy(EcbData* d)
        {
            FreeBlocks(d);
            NativeAllocator a = d->Allocator;
            Mem.Free(a, d->Lanes, (long)LaneCount * sizeof(EcbLane), 64);
            Mem.Free(a, d, sizeof(EcbData), 64);
        }

        /// <summary>Frees every block.</summary>
        public static void FreeBlocks(EcbData* d)
        {
            for (int i = 0; i < LaneCount; i++)
            {
                EcbLane* lane = d->Lanes + i;
                EcbBlock* b = lane->Head;
                while (b != null)
                {
                    EcbBlock* next = b->Next;
                    Mem.Free(d->Allocator, b, EcbBlock.HeaderSize + b->Capacity, 64);
                    b = next;
                }
                lane->Head = null;
                lane->Current = null;
                lane->Lock = 0;
            }
            d->DeferredCount = 0;
            Mem.Free(d->Allocator, d->Scratch, d->ScratchBytes, 64);
            d->Scratch = null;
            d->ScratchBytes = 0;
        }

        /// <summary>Drops all commands but keeps the blocks for reuse (only the used bytes are re-zeroed).</summary>
        public static void Reset(EcbData* d)
        {
            for (int i = 0; i < LaneCount; i++)
            {
                EcbLane* lane = d->Lanes + i;
                for (EcbBlock* b = lane->Head; b != null; b = b->Next)
                {
                    int used = b->Used < b->Capacity ? b->Used : b->Capacity;
                    if (used > 0) Mem.Clear((byte*)b + EcbBlock.HeaderSize, used);
                    b->Used = 0;
                }
                lane->Current = lane->Head;
                lane->Lock = 0;
            }
            d->DeferredCount = 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static byte* Reserve(EcbData* d, int laneIndex, int size)
        {
            EcbLane* lane = d->Lanes + laneIndex;
            EcbBlock* b = lane->Current;
            if (laneIndex == 0)
            {
                // direct lane: single-threaded by contract, no atomics
                if (b != null && b->Used + size <= b->Capacity)
                {
                    int off = b->Used;
                    b->Used = off + size;
                    return (byte*)b + EcbBlock.HeaderSize + off;
                }
            }
            else if (b != null)
            {
                int end = Interlocked.Add(ref b->Used, size);
                if (end <= b->Capacity)
                    return (byte*)b + EcbBlock.HeaderSize + (end - size);
            }
            return ReserveSlow(d, laneIndex, size);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static byte* ReserveSlow(EcbData* d, int laneIndex, int size)
        {
            EcbLane* lane = d->Lanes + laneIndex;
            while (true)
            {
                EcbBlock* b = lane->Current;
                if (b != null)
                {
                    int end = Interlocked.Add(ref b->Used, size);
                    if (end <= b->Capacity)
                        return (byte*)b + EcbBlock.HeaderSize + (end - size);
                }

                while (Interlocked.CompareExchange(ref lane->Lock, 1, 0) != 0) { }
                if (lane->Current == b && b != null && b->Next != null && b->Next->Capacity >= size)
                {
                    lane->Current = b->Next; // reuse a block kept by Reset
                }
                else if (lane->Current == b)
                {
                    int cap = size > BlockBytes ? size : BlockBytes;
                    var nb = (EcbBlock*)Mem.AllocZeroed(d->Allocator, EcbBlock.HeaderSize + cap, 64);
                    nb->Capacity = cap;
                    if (b == null)
                    {
                        nb->Next = lane->Head; // keep any (too small) reusable blocks after it
                        lane->Head = nb;
                    }
                    else
                    {
                        nb->Next = b->Next;
                        b->Next = nb;
                    }
                    lane->Current = nb;
                }
                Interlocked.Exchange(ref lane->Lock, 0);
            }
        }

        public static Entity WriteCreate(EcbData* d, int lane, int sortKey, ArchetypeData* archetype)
        {
            Checks.Assert(archetype != null, "Invalid archetype.");
            int id = Interlocked.Increment(ref d->DeferredCount) - 1;
            var e = new Entity(-(id + 1), 1);
            byte* p = Reserve(d, lane, EcbCmd.HeaderSize + 8);
            var c = (EcbCmd*)p;
            c->SortKey = sortKey;
            c->TypeIndex = 0;
            c->TypeSize = 0;
            c->TypeAlign = 0;
            c->Entity = e;
            *(ArchetypeData**)(p + EcbCmd.HeaderSize) = archetype;
            c->Size = EcbCmd.HeaderSize + 8;
            c->Kind = KindCreate;
            return e;
        }

        public static void WriteSimple(EcbData* d, int lane, int sortKey, int kind, Entity e, ComponentType type)
        {
            byte* p = Reserve(d, lane, EcbCmd.HeaderSize);
            var c = (EcbCmd*)p;
            c->SortKey = sortKey;
            c->Size = EcbCmd.HeaderSize;
            c->TypeIndex = type.TypeIndex;
            c->TypeSize = type.Size;
            c->TypeAlign = type.Alignment;
            c->Entity = e;
            c->Kind = kind;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void WriteValue(EcbData* d, int lane, int sortKey, int kind, Entity e, ComponentType type, void* value)
        {
            Checks.Assert(type.TypeIndex > 0, "Invalid component type.");
            int payload = (type.Size + 7) & ~7;
            int size = EcbCmd.HeaderSize + payload;
            byte* p = Reserve(d, lane, size);
            var c = (EcbCmd*)p;
            c->SortKey = sortKey;
            c->Size = size;
            c->TypeIndex = type.TypeIndex;
            c->TypeSize = type.Size;
            c->TypeAlign = type.Alignment;
            c->Entity = e;
            if (type.Size > 0)
            {
                if (value != null) Mem.CopySmall(p + EcbCmd.HeaderSize, value, type.Size);
                else Mem.Clear(p + EcbCmd.HeaderSize, type.Size);
            }
            c->Kind = kind;
        }

        /// <summary>
        /// Walks every lane in order and groups consecutive commands with the same sort key into runs. Returns the number of
        /// runs; <paramref name="commands"/> receives the number of commands.
        /// </summary>
        private static int Walk(EcbData* d, EcbEntry* output, out int commands)
        {
            int runs = 0, n = 0;
            for (int i = 0; i < LaneCount; i++)
            {
                for (EcbBlock* b = d->Lanes[i].Head; b != null; b = b->Next)
                {
                    int limit = b->Used < b->Capacity ? b->Used : b->Capacity;
                    byte* data = (byte*)b + EcbBlock.HeaderSize;
                    int off = 0;
                    bool open = false;
                    int key = 0;
                    while (off + EcbCmd.HeaderSize <= limit)
                    {
                        var c = (EcbCmd*)(data + off);
                        if (c->Kind == 0) break;
                        if (!open || c->SortKey != key)
                        {
                            key = c->SortKey;
                            open = true;
                            if (output != null)
                            {
                                output[runs].Key = key;
                                output[runs].Count = 0;
                                output[runs].Cmd = (byte*)c;
                            }
                            runs++;
                        }
                        if (output != null) output[runs - 1].Count++;
                        n++;
                        off += c->Size;
                    }
                }
            }
            commands = n;
            return runs;
        }

        public static int CountCommands(EcbData* d) { Walk(d, null, out int n); return n; }

        public static void Playback(EcbData* d, WorldData* w)
        {
            if (w == null) throw new ArgumentException("World is not created.");
            int n = Walk(d, null, out _);
            int deferred = d->DeferredCount;
            try
            {
                if (n > 0)
                {
                    long entryBytes = (long)n * sizeof(EcbEntry);
                    long need = 2 * entryBytes + (long)deferred * sizeof(Entity);
                    if (need > d->ScratchBytes)
                    {
                        Mem.Free(d->Allocator, d->Scratch, d->ScratchBytes, 64);
                        long bytes = Math.Max(need, d->ScratchBytes * 2);
                        d->Scratch = (byte*)Mem.Alloc(d->Allocator, bytes, 64);
                        d->ScratchBytes = bytes;
                    }
                    var entries = (EcbEntry*)d->Scratch;
                    var tmp = (EcbEntry*)(d->Scratch + entryBytes);
                    var remap = (Entity*)(d->Scratch + 2 * entryBytes);
                    if (deferred > 0) Mem.Clear(remap, (long)deferred * sizeof(Entity));
                    Walk(d, entries, out _);

                    // Runs with equal keys always come from the same lane, in append order, so a stable sort of runs by key
                    // gives the deterministic command order.
                    bool sorted = true;
                    for (int i = 1; i < n; i++)
                        if (entries[i].Key < entries[i - 1].Key) { sorted = false; break; }
                    EcbEntry* order = sorted ? entries : MergeSort(entries, tmp, n);

                    for (int i = 0; i < n; i++)
                    {
                        byte* p = order[i].Cmd;
                        for (int k = order[i].Count; k > 0; k--)
                        {
                            Execute(w, p, remap, deferred);
                            p += ((EcbCmd*)p)->Size;
                        }
                    }
                }
            }
            finally
            {
                Reset(d);
            }
        }

        private static EcbEntry* MergeSort(EcbEntry* a, EcbEntry* tmp, int n)
        {
            EcbEntry* src = a, dst = tmp;
            for (int width = 1; width < n; width *= 2)
            {
                for (int lo = 0; lo < n; lo += 2 * width)
                {
                    int mid = Math.Min(lo + width, n), hi = Math.Min(lo + 2 * width, n);
                    int i = lo, j = mid, k = lo;
                    while (i < mid && j < hi) dst[k++] = src[j].Key < src[i].Key ? src[j++] : src[i++];
                    while (i < mid) dst[k++] = src[i++];
                    while (j < hi) dst[k++] = src[j++];
                }
                EcbEntry* t = src; src = dst; dst = t;
            }
            return src;
        }

        private static Entity Resolve(Entity e, Entity* remap, int deferred)
        {
            if (e.Index >= 0) return e;
            int id = -e.Index - 1;
            if (id >= deferred || remap[id].Version == 0)
                throw new InvalidOperationException("EntityCommandBuffer: a deferred entity was used before the command that creates it.");
            return remap[id];
        }

        private static void Execute(WorldData* w, byte* p, Entity* remap, int deferred)
        {
            var c = (EcbCmd*)p;
            var type = new ComponentType(c->TypeIndex, c->TypeSize, c->TypeAlign);
            switch (c->Kind)
            {
                case KindCreate:
                {
                    var a = *(ArchetypeData**)(p + EcbCmd.HeaderSize);
                    Entity created = WorldOps.CreateEntity(w, a, zero: true, out _, out _);
                    remap[-c->Entity.Index - 1] = created;
                    break;
                }
                case KindDestroy:
                {
                    Entity e = Resolve(c->Entity, remap, deferred);
                    if (WorldOps.TryGetRecord(w, e) != null) WorldOps.DestroyEntity(w, e);
                    break;
                }
                case KindAdd:
                    WorldOps.AddComponent(w, Resolve(c->Entity, remap, deferred), type, type.Size > 0 ? p + EcbCmd.HeaderSize : null);
                    break;
                case KindRemove:
                    WorldOps.RemoveComponent(w, Resolve(c->Entity, remap, deferred), type);
                    break;
                case KindSet:
                {
                    Entity e = Resolve(c->Entity, remap, deferred);
                    EntityRecord* r = WorldOps.GetRecordChecked(w, e);
                    ChunkSlot slot = w->ChunkTable[r->ChunkId];
                    int col = WorldOps.ColumnOf(slot.Archetype, type.TypeIndex);
                    if (col < 0) WorldOps.ThrowMissing(e, type.TypeIndex);
                    if (type.Size > 0)
                        Mem.CopySmall((byte*)slot.Chunk + slot.Archetype->Offsets[col] + r->IndexInChunk * type.Size, p + EcbCmd.HeaderSize, type.Size);
                    ((uint*)((byte*)slot.Chunk + ChunkHeader.VersionsOffset))[col] = w->GlobalVersion;
                    break;
                }
                default:
                    throw new InvalidOperationException("EntityCommandBuffer: corrupt command.");
            }
        }
    }
}
