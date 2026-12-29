using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace Frent.Native
{
    /// <summary>
    /// Records structural changes (create, destroy, add, remove, set) to play back later on the main thread. The buffer is a
    /// handle over native memory: copy it freely, dispose it once.
    /// <para>
    /// Every writer appends to its own contiguous native byte buffer: commands are stored unaligned as
    /// <c>{op, entity, component type, payload}</c>, with a sort key record only where the key changes. Commands recorded
    /// directly on the buffer play back first, in recording order; commands recorded through <see cref="ParallelWriter"/>
    /// follow, stably sorted by their sort key (use the chunk index in the query), so playback order does not depend on
    /// thread timing or thread count as long as each sort key is written by one thread at a time.
    /// </para>
    /// <para>
    /// Playback groups the commands of each entity, so an entity changes archetype at most once however many components it
    /// gains or loses, and a buffer that only sets values takes a fast path with no grouping. <see cref="Playback"/> empties
    /// the buffer and keeps its memory for reuse until <see cref="Dispose"/> or <see cref="ClearAndRelease"/>.
    /// </para>
    /// </summary>
    public unsafe partial struct EntityCommandBuffer : IDisposable, IEcbMarkable
    {
        /// <summary>Number of per-thread buffers (valid thread indices for <see cref="ParallelWriter.ForThread"/>).</summary>
        public const int ThreadSlotCount = EcbOps.ThreadSlots;

        internal EcbData* _data;

        readonly object IEcbMarkable.WithEcbMarker(IntPtr data)
        {
            EntityCommandBuffer copy = this;
            copy._data = (EcbData*)data;
            return copy;
        }

        internal EntityCommandBuffer(NativeAllocator allocator) => _data = EcbOps.Create(allocator);

        internal EntityCommandBuffer(EcbData* data) => _data = data;

        /// <summary>Creates a command buffer with the given allocator (usually the world's).</summary>
        public static EntityCommandBuffer Create(NativeAllocator allocator) => new EntityCommandBuffer(allocator);

        /// <summary>True until disposed.</summary>
        public readonly bool IsCreated => _data != null;

        /// <summary>Number of deferred entities created since the last playback.</summary>
        public readonly int DeferredEntityCount => EcbOps.CountDeferred(_data);

        /// <summary>True when nothing is recorded (main thread).</summary>
        public readonly bool IsEmpty => EcbOps.IsEmpty(_data);

        /// <summary>Number of recorded commands (main thread).</summary>
        public readonly int CountCommands() => EcbOps.CountCommands(_data);

        /// <summary>Bytes of recorded command data, sort key records included (main thread).</summary>
        public readonly long RecordedBytes => EcbOps.CountBytes(_data);

        /// <summary>Records creating an entity in <paramref name="archetype"/>; returns a deferred entity usable in later commands of this buffer.</summary>
        public readonly Entity CreateEntity(Archetype archetype) => EcbOps.WriteCreate(_data, 0, 0, archetype._data);

        /// <summary>Records destroying an entity (a no-op at playback when it no longer exists).</summary>
        public readonly void DestroyEntity(Entity e) => EcbOps.WriteDestroy(_data, 0, 0, e);

        /// <summary>
        /// Records instantiating <paramref name="prefab"/> (see <see cref="NativeWorld.Instantiate(Entity)"/>); returns a
        /// deferred entity for the copy (the root of the copied group) usable in later commands of this buffer. The source
        /// must be a real entity that is alive at playback; it is copied as it is when the copy's commands play.
        /// </summary>
        public readonly Entity Instantiate(Entity prefab) => EcbOps.WriteInstantiate(_data, 0, 0, prefab);

        /// <summary>Records adding a component (main thread: reads <see cref="ComponentType{T}"/>).</summary>
        public readonly void AddComponent<T>(Entity e, in T value) where T : unmanaged
        {
            T copy = value;
            EcbOps.WriteTyped(_data, 0, 0, EcbOps.OpAdd, e, ComponentType<T>.Value, &copy);
        }

        /// <summary>Records adding a component with an explicit type (job-safe).</summary>
        public readonly void AddComponent<T>(Entity e, ComponentType type, in T value) where T : unmanaged
        {
            T copy = value;
            EcbOps.WriteTyped(_data, 0, 0, EcbOps.OpAdd, e, type, &copy);
        }

        /// <summary>Records adding a zeroed component or tag.</summary>
        public readonly void AddComponent(Entity e, ComponentType type) => EcbOps.WriteTyped(_data, 0, 0, EcbOps.OpAddZero, e, type, null);

        /// <summary>Records removing a component (main thread: reads <see cref="ComponentType{T}"/>).</summary>
        public readonly void RemoveComponent<T>(Entity e) where T : unmanaged
            => EcbOps.WriteTyped(_data, 0, 0, EcbOps.OpRemove, e, ComponentType<T>.Value, null);

        /// <summary>Records removing a component with an explicit type.</summary>
        public readonly void RemoveComponent(Entity e, ComponentType type) => EcbOps.WriteTyped(_data, 0, 0, EcbOps.OpRemove, e, type, null);

        /// <summary>Records setting a component (main thread: reads <see cref="ComponentType{T}"/>).</summary>
        public readonly void SetComponent<T>(Entity e, in T value) where T : unmanaged
        {
            T copy = value;
            EcbOps.WriteTyped(_data, 0, 0, EcbOps.OpSet, e, ComponentType<T>.Value, &copy);
        }

        /// <summary>Records setting a component with an explicit type.</summary>
        public readonly void SetComponent<T>(Entity e, ComponentType type, in T value) where T : unmanaged
        {
            T copy = value;
            EcbOps.WriteTyped(_data, 0, 0, EcbOps.OpSet, e, type, &copy);
        }

        /// <summary>Records enabling or disabling an enableable component (main thread: reads <see cref="ComponentType{T}"/>).</summary>
        public readonly void SetComponentEnabled<T>(Entity e, bool enabled) where T : unmanaged
            => EcbOps.WriteSetEnabled(_data, 0, 0, e, ComponentType<T>.Value, enabled);

        /// <summary>Records enabling or disabling an enableable component with an explicit type.</summary>
        public readonly void SetComponentEnabled(Entity e, ComponentType type, bool enabled)
            => EcbOps.WriteSetEnabled(_data, 0, 0, e, type, enabled);

        /// <summary>Records adding an empty dynamic buffer of element type <typeparamref name="T"/> (no-op at playback when present).</summary>
        public readonly void AddBuffer<T>(Entity e) where T : unmanaged
        {
            ComponentType t = ComponentType<T>.Value;
            if (!t.IsBuffer) EcbOps.ThrowNotBuffer();
            EcbOps.WriteTyped(_data, 0, 0, EcbOps.OpAddZero, e, t, null);
        }

        /// <summary>
        /// Records appending an element to the entity's dynamic buffer (main thread: reads <see cref="ComponentType{T}"/>).
        /// The buffer must exist when the command plays (it may be added earlier in this buffer).
        /// </summary>
        public readonly void AppendToBuffer<T>(Entity e, in T element) where T : unmanaged
        {
            T copy = element;
            EcbOps.WriteAppend(_data, 0, 0, e, ComponentType<T>.Value, &copy, sizeof(T));
        }

        /// <summary>Records appending an element to the entity's dynamic buffer of <paramref name="type"/>.</summary>
        public readonly void AppendToBuffer<T>(Entity e, ComponentType type, in T element) where T : unmanaged
        {
            T copy = element;
            EcbOps.WriteAppend(_data, 0, 0, e, type, &copy, sizeof(T));
        }

        /// <summary>
        /// Records removing every element of the entity's dynamic buffer of <typeparamref name="T"/> (it keeps its memory).
        /// Plays in order with the entity's other buffer commands. Main thread: reads <see cref="ComponentType{T}"/>.
        /// </summary>
        public readonly void ClearBuffer<T>(Entity e) where T : unmanaged => EcbOps.WriteClearBuffer(_data, 0, 0, e, ComponentType<T>.Value);

        /// <summary>Records removing every element of the entity's dynamic buffer of <paramref name="type"/>.</summary>
        public readonly void ClearBuffer(Entity e, ComponentType type) => EcbOps.WriteClearBuffer(_data, 0, 0, e, type);

        /// <summary>
        /// Records replacing the entity's dynamic buffer of <typeparamref name="T"/> with <paramref name="elements"/> (copied
        /// now). The buffer must exist when the command plays (it may be added earlier in this buffer).
        /// </summary>
        public readonly void SetBuffer<T>(Entity e, ReadOnlySpan<T> elements) where T : unmanaged
            => EcbOps.WriteSetBuffer(_data, 0, 0, e, ComponentType<T>.Value, elements);

        /// <summary>Records replacing the entity's dynamic buffer of <paramref name="type"/> with <paramref name="elements"/>.</summary>
        public readonly void SetBuffer<T>(Entity e, ComponentType type, ReadOnlySpan<T> elements) where T : unmanaged
            => EcbOps.WriteSetBuffer(_data, 0, 0, e, type, elements);

        /// <summary>A writer that many threads may use at once (see <see cref="ParallelWriter"/>).</summary>
        public readonly ParallelWriter AsParallelWriter() => new ParallelWriter(_data, 0);

        /// <summary>Plays back all commands on <paramref name="world"/> (main thread), then empties the buffer.</summary>
        public readonly void Playback(ref NativeWorld world)
        {
#if FRENT_SAFETY
            SafetyRegistry.CheckCommandBuffer(_data, dispose: false);
#endif
            if (HostSync.Running(world._data)) HostSync.CompleteAll(world._data); // one of them may still record into this buffer
            EcbOps.Playback(_data, world._data);
        }

        /// <summary>Drops all recorded commands without playing them (keeps the buffer's memory for reuse).</summary>
        public readonly void Clear() => EcbOps.Reset(_data);

        /// <summary>Drops all recorded commands and releases storage for later reallocation. All writers must be finished.</summary>
        public readonly void ClearAndRelease()
        {
#if FRENT_SAFETY
            SafetyRegistry.CheckCommandBuffer(_data, dispose: false);
#endif
            EcbOps.FreeBlocks(_data);
        }

        /// <summary>Frees the buffer's native memory.</summary>
        public void Dispose()
        {
            if (_data == null) return;
#if FRENT_SAFETY
            SafetyRegistry.CheckCommandBuffer(_data, dispose: true);
#endif
            EcbOps.Destroy(_data);
            _data = null;
        }

        /// <summary>
        /// Recording handle for jobs. Every method takes a sort key; parallel commands play back stably sorted by it, and
        /// commands with one key keep their recording order.
        /// <para>
        /// An unbound writer (<see cref="AsParallelWriter"/>) needs no thread index, so it works from any thread, Burst
        /// jobs included: it appends to one of 64 buffers picked from the sort key, under a one-word spin lock.
        /// A writer bound with <see cref="ForThread"/> appends to that thread's own buffer with no atomic operation at all;
        /// only one thread may use a given thread index at a time. Do not mix bound and unbound writers for one sort key.
        /// </para>
        /// The overloads that take a <see cref="ComponentType"/> are Burst-safe; the others read <see cref="ComponentType{T}"/>.
        /// </summary>
        public readonly partial struct ParallelWriter : IEcbMarkable
        {
            internal readonly EcbData* _data;
            internal readonly int _slot; // 0 = unbound (lane picked by sort key); otherwise a thread slot

            internal ParallelWriter(EcbData* data, int slot)
            {
                _data = data;
                _slot = slot;
            }

            object IEcbMarkable.WithEcbMarker(IntPtr data) => new ParallelWriter((EcbData*)data, _slot);

            /// <summary>True when bound to a per-thread buffer by <see cref="ForThread"/>.</summary>
            public bool IsThreadBound => _slot != 0;

            /// <summary>
            /// A writer bound to the per-thread buffer of <paramref name="threadIndex"/> (for example
            /// <see cref="ChunkView.ThreadIndex"/>, or Unity's job worker thread index). Records without atomics. An index
            /// outside [0, <see cref="ThreadSlotCount"/>) returns an unbound writer.
            /// </summary>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public ParallelWriter ForThread(int threadIndex)
                => new ParallelWriter(_data, (uint)threadIndex < (uint)EcbOps.ThreadSlots ? EcbOps.FirstThreadSlot + threadIndex : 0);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            internal int Slot(int sortKey) => _slot != 0 ? _slot : EcbOps.Lane(sortKey);

            /// <summary>Records creating an entity; returns a deferred entity.</summary>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public Entity CreateEntity(int sortKey, Archetype archetype)
                => EcbOps.WriteCreate(_data, Slot(sortKey), sortKey, archetype._data);

            /// <summary>Records destroying an entity.</summary>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void DestroyEntity(int sortKey, Entity e)
                => EcbOps.WriteDestroy(_data, Slot(sortKey), sortKey, e);

            /// <summary>Records instantiating <paramref name="prefab"/>; returns a deferred entity (Burst-safe).</summary>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public Entity Instantiate(int sortKey, Entity prefab)
                => EcbOps.WriteInstantiate(_data, Slot(sortKey), sortKey, prefab);

            /// <summary>Records adding a component with an explicit type (Burst-safe).</summary>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void AddComponent<T>(int sortKey, Entity e, ComponentType type, in T value) where T : unmanaged
            {
                T copy = value;
                EcbOps.WriteTyped(_data, Slot(sortKey), sortKey, EcbOps.OpAdd, e, type, &copy);
            }

            /// <summary>Records adding a component (.NET only: reads <see cref="ComponentType{T}"/>).</summary>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void AddComponent<T>(int sortKey, Entity e, in T value) where T : unmanaged
            {
                T copy = value;
                EcbOps.WriteTyped(_data, Slot(sortKey), sortKey, EcbOps.OpAdd, e, ComponentType<T>.Value, &copy);
            }

            /// <summary>Records adding a zeroed component or tag.</summary>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void AddComponent(int sortKey, Entity e, ComponentType type)
                => EcbOps.WriteTyped(_data, Slot(sortKey), sortKey, EcbOps.OpAddZero, e, type, null);

            /// <summary>Records removing a component.</summary>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void RemoveComponent(int sortKey, Entity e, ComponentType type)
                => EcbOps.WriteTyped(_data, Slot(sortKey), sortKey, EcbOps.OpRemove, e, type, null);

            /// <summary>Records removing a component (.NET only: reads <see cref="ComponentType{T}"/>).</summary>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void RemoveComponent<T>(int sortKey, Entity e) where T : unmanaged
                => EcbOps.WriteTyped(_data, Slot(sortKey), sortKey, EcbOps.OpRemove, e, ComponentType<T>.Value, null);

            /// <summary>Records setting a component with an explicit type (Burst-safe).</summary>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void SetComponent<T>(int sortKey, Entity e, ComponentType type, in T value) where T : unmanaged
            {
                T copy = value;
                EcbOps.WriteTyped(_data, Slot(sortKey), sortKey, EcbOps.OpSet, e, type, &copy);
            }

            /// <summary>Records setting a component (.NET only: reads <see cref="ComponentType{T}"/>).</summary>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void SetComponent<T>(int sortKey, Entity e, in T value) where T : unmanaged
            {
                T copy = value;
                EcbOps.WriteTyped(_data, Slot(sortKey), sortKey, EcbOps.OpSet, e, ComponentType<T>.Value, &copy);
            }

            /// <summary>Records enabling or disabling an enableable component (Burst-safe).</summary>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void SetComponentEnabled(int sortKey, Entity e, ComponentType type, bool enabled)
                => EcbOps.WriteSetEnabled(_data, Slot(sortKey), sortKey, e, type, enabled);

            /// <summary>Records enabling or disabling an enableable component (.NET only: reads <see cref="ComponentType{T}"/>).</summary>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void SetComponentEnabled<T>(int sortKey, Entity e, bool enabled) where T : unmanaged
                => EcbOps.WriteSetEnabled(_data, Slot(sortKey), sortKey, e, ComponentType<T>.Value, enabled);

            /// <summary>Records adding an empty dynamic buffer of <paramref name="type"/> (Burst-safe).</summary>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void AddBuffer(int sortKey, Entity e, ComponentType type)
                => EcbOps.WriteTyped(_data, Slot(sortKey), sortKey, EcbOps.OpAddZero, e, type, null);

            /// <summary>Records appending an element to the entity's dynamic buffer of <paramref name="type"/> (Burst-safe).</summary>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void AppendToBuffer<T>(int sortKey, Entity e, ComponentType type, in T element) where T : unmanaged
            {
                T copy = element;
                EcbOps.WriteAppend(_data, Slot(sortKey), sortKey, e, type, &copy, sizeof(T));
            }

            /// <summary>Records appending an element to the entity's dynamic buffer (.NET only: reads <see cref="ComponentType{T}"/>).</summary>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void AppendToBuffer<T>(int sortKey, Entity e, in T element) where T : unmanaged
            {
                T copy = element;
                EcbOps.WriteAppend(_data, Slot(sortKey), sortKey, e, ComponentType<T>.Value, &copy, sizeof(T));
            }

            /// <summary>Records clearing the entity's dynamic buffer of <paramref name="type"/> (Burst-safe).</summary>
            public void ClearBuffer(int sortKey, Entity e, ComponentType type) => EcbOps.WriteClearBuffer(_data, Slot(sortKey), sortKey, e, type);

            /// <summary>Records clearing the entity's dynamic buffer of <typeparamref name="T"/> (.NET only: reads <see cref="ComponentType{T}"/>).</summary>
            public void ClearBuffer<T>(int sortKey, Entity e) where T : unmanaged => EcbOps.WriteClearBuffer(_data, Slot(sortKey), sortKey, e, ComponentType<T>.Value);

            /// <summary>Records replacing the entity's dynamic buffer of <paramref name="type"/> with <paramref name="elements"/> (Burst-safe).</summary>
            public void SetBuffer<T>(int sortKey, Entity e, ComponentType type, ReadOnlySpan<T> elements) where T : unmanaged
                => EcbOps.WriteSetBuffer(_data, Slot(sortKey), sortKey, e, type, elements);

            /// <summary>Records replacing the entity's dynamic buffer of <typeparamref name="T"/> with <paramref name="elements"/> (.NET only).</summary>
            public void SetBuffer<T>(int sortKey, Entity e, ReadOnlySpan<T> elements) where T : unmanaged
                => EcbOps.WriteSetBuffer(_data, Slot(sortKey), sortKey, e, ComponentType<T>.Value, elements);
        }
    }

    /// <summary>
    /// One writer's buffer: a contiguous, growable native byte array of unaligned commands. Slot 0 is the direct (main
    /// thread) writer, slots 1..64 are the lanes of unbound parallel writers (guarded by <see cref="Lock"/>), the rest are
    /// per-thread buffers. One cache line each, so writers on different threads never share a line.
    /// </summary>
    [StructLayout(LayoutKind.Explicit, Size = 64)]
    internal unsafe struct EcbSlot
    {
        [FieldOffset(0)] public byte* Data;
        [FieldOffset(8)] public int Used;
        [FieldOffset(12)] public int Capacity;
        [FieldOffset(16)] public int Lock;
        [FieldOffset(20)] public int LastKey;
        [FieldOffset(24)] public int HasKey;
        [FieldOffset(28)] public int Commands;
        [FieldOffset(32)] public int Runs;      // sort key records
        [FieldOffset(36)] public int Deferred;  // deferred entities created through this slot
        [FieldOffset(40)] public int OpMask;    // 1 << op for every op recorded
        [FieldOffset(44)] public int KeyOffset;   // byte offset of the open sort key record (valid while HasKey)
        [FieldOffset(48)] public int KeyCommands; // Commands when that record was written
    }

    internal unsafe struct EcbData
    {
        public NativeAllocator Allocator;
        public EcbSlot* Slots;
        public byte* Scratch;        // playback scratch, kept between playbacks
        public long ScratchBytes;

        // what the last playback did (tests and diagnostics)
        public int LastMoves;        // entities moved between archetypes
        public int LastCreates;
        public int LastDestroys;
        public int LastGroups;       // distinct entities touched (0 on the Set-only path)

        // one bit per slot that may hold commands (set on a slot's first write after a reset), so empty buffers and
        // buffers with a few writers are checked, played and reset without walking all 193 slots
        public fixed ulong UsedSlots[EcbOps.MaskWords];
        public StagedBuffer* StagedHead;
        public int StagedLock;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct StagedBuffer
    {
        public BufferHeader Header;
        public StagedBuffer* Next;
        public int ElementSize;
        public int ElementAlign;
    }

    /// <summary>A run of commands with one sort key in one slot.</summary>
    internal unsafe struct EcbRun
    {
        public byte* Start;
        public int Key;
        public int Count;
    }

    /// <summary>Entity -> group entry of the playback hash map (16 bytes, one probe touches one line).</summary>
    internal struct EcbMapEntry
    {
        public long Key;   // (index << 32 | version) + 1; 0 = empty
        public int Group;
        public int Pad;
    }

    /// <summary>A component value waiting to be written at the end of an entity's group.</summary>
    internal unsafe struct EcbPending
    {
        public int TypeIndex;
        public int Size;
        public byte* Value; // null = zero
        public int Flags;   // EcbOps.PendingWrite | PendingEnable | PendingEnabledOn
        public int Pad;
    }

    /// <summary>
    /// Command encoding (all fields unaligned, native byte order, 8-byte pointers):
    /// <list type="bullet">
    /// <item>Key: <c>[op][int sortKey][int commands][int bytes]</c>, 13 bytes; starts a run in a parallel slot (count and length filled in when the run ends)</item>
    /// <item>Create: <c>[op][Entity deferred][ArchetypeData*]</c>, 17 bytes</item>
    /// <item>Destroy: <c>[op][Entity]</c>, 9 bytes</item>
    /// <item>Instantiate: <c>[op][Entity deferred][Entity source]</c>, 17 bytes</item>
    /// <item>Add, Set: <c>[op | log2(align) &lt;&lt; 4][Entity][ushort type][ushort size][payload]</c>, 13 + size bytes</item>
    /// <item>AddZero, Remove: the same header without payload, 13 bytes</item>
    /// </list>
    /// Deferred entities are <c>Entity(-(id + 1), 1)</c> with <c>id = slot &lt;&lt; 23 | n</c>, so recording needs no shared counter.
    /// </summary>
    internal static unsafe class EcbOps
    {
        public const int LaneCount = 64;
        public const int FirstThreadSlot = 1 + LaneCount;
        public const int ThreadSlots = JobThreadIndex.Capacity;
        public const int SlotCount = FirstThreadSlot + ThreadSlots; // 193: fits the 8 slot bits of a deferred id
        public const int MaskWords = (SlotCount + 63) / 64;
        public const int DeferredBits = 23;
        public const int InitialCapacity = 4096;

        public const byte OpKey = 1, OpCreate = 2, OpDestroy = 3, OpAdd = 4, OpAddZero = 5, OpRemove = 6, OpSet = 7,
            OpSetEnabled = 8, OpAppend = 9;
        /// <summary>Instantiate (op 14: kept away from the low op numbers other command kinds take).</summary>
        public const byte OpInstantiate = 14;
        private const int PendingWrite = 1, PendingEnable = 2, PendingEnabledOn = 4;
        /// <summary>Ops that never change an entity's archetype: a buffer made of only these plays in place, with no grouping.</summary>
        private const int InPlaceOps = (1 << OpSet) | (1 << OpSetEnabled) | (1 << OpAppend);
        public const int TypedHeader = 13;
        /// <summary>OpMask bit of a slot that recorded a shared or chunk component command (no in-place fast path).</summary>
        public const int SpecialKindBit = 1 << 20;
        /// <summary>Bit 7 of a typed command's op byte: the type is a shared or chunk component (alignment needs bits 4..6).</summary>
        public const int SpecialKindFlag = 0x80;
        public const int StagedAppendFlag = 0x20;
        public const int StagedSetFlag = 0x40;
        private const int MaxPending = 256;

        public static EcbData* Create(in NativeAllocator alloc)
        {
            if (!alloc.IsValid) throw new ArgumentException("Allocator is not valid.");
            var block = (byte*)Mem.AllocZeroed(alloc, sizeof(EcbSlot) + sizeof(EcbData), 64);
            var d = (EcbData*)(block + sizeof(EcbSlot));
            d->Allocator = alloc;
            return d;
        }

        public static void Destroy(EcbData* d)
        {
            FreeBlocks(d);
            NativeAllocator a = d->Allocator;
            Mem.Free(a, (byte*)d - sizeof(EcbSlot), sizeof(EcbSlot) + sizeof(EcbData), 64);
        }

        /// <summary>Frees all slot storage and playback scratch.</summary>
        public static void FreeBlocks(EcbData* d)
        {
            FreeSlot(d, Direct(d));
            for (int i = 0; d->Slots != null && i < SlotCount - 1; i++)
                FreeSlot(d, d->Slots + i);
            Mem.Free(d->Allocator, d->Slots, (long)(SlotCount - 1) * sizeof(EcbSlot), 64);
            d->Slots = null;
            for (int w = 0; w < MaskWords; w++) d->UsedSlots[w] = 0;
            Mem.Free(d->Allocator, d->Scratch, d->ScratchBytes, 64);
            d->Scratch = null;
            d->ScratchBytes = 0;
            FreeStagedBuffers(d);
        }

        private static void FreeSlot(EcbData* d, EcbSlot* slot)
        {
            if (slot == null) return;
            Mem.Free(d->Allocator, slot->Data, slot->Capacity, 64);
            *slot = default;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static EcbSlot* Direct(EcbData* d) => (EcbSlot*)((byte*)d - sizeof(EcbSlot));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static EcbSlot* GetSlot(EcbData* d, int slot) => slot == 0 ? Direct(d) : d->Slots + (slot - 1);

        /// <summary>Drops all commands but keeps the buffers for reuse.</summary>
        public static void Reset(EcbData* d)
        {
            for (int w = 0; w < MaskWords; w++)
            {
                ulong m = d->UsedSlots[w];
                d->UsedSlots[w] = 0;
                while (m != 0)
                {
                    EcbSlot* s = GetSlot(d, (w << 6) | Bits.TrailingZeroCount(m));
                    m &= m - 1;
                    s->Used = 0;
                    s->Lock = 0;
                    s->HasKey = 0;
                    s->Commands = 0;
                    s->Runs = 0;
                    s->Deferred = 0;
                    s->OpMask = 0;
                }
            }
            FreeStagedBuffers(d);
        }

        internal static StagedBuffer* AllocStagedBuffer(EcbData* d, int elemSize, int elemAlign)
        {
            var sb = (StagedBuffer*)Mem.AllocZeroed(d->Allocator, sizeof(StagedBuffer), 16);
            sb->ElementSize = elemSize;
            sb->ElementAlign = elemAlign;
            while (Interlocked.CompareExchange(ref d->StagedLock, 1, 0) != 0)
            {
                while (Volatile.Read(ref d->StagedLock) != 0) { }
            }
            sb->Next = d->StagedHead;
            d->StagedHead = sb;
            Volatile.Write(ref d->StagedLock, 0);
            return sb;
        }

        internal static void FreeStagedBuffers(EcbData* d)
        {
            StagedBuffer* sb = d->StagedHead;
            d->StagedHead = null;
            while (sb != null)
            {
                StagedBuffer* next = sb->Next;
                if (sb->Header.Pointer != null)
                    Mem.Free(d->Allocator, sb->Header.Pointer, (long)sb->Header.Capacity * sb->ElementSize, sb->ElementAlign);
                Mem.Free(d->Allocator, sb, sizeof(StagedBuffer), 16);
                sb = next;
            }
        }

        internal static StagedBuffer* WriteStagedBuffer<T>(EcbData* d, int slot, int sortKey, Entity e, ComponentType type, bool isSet) where T : unmanaged
        {
            if (type.TypeIndex <= 0 | type.TypeIndex > ushort.MaxValue) ThrowInvalidType();
            if (!type.IsBuffer || type.BufferElementSize != sizeof(T)) ThrowNotBuffer();
            StagedBuffer* sb = AllocStagedBuffer(d, sizeof(T), DynamicBuffer<T>.HeapAlign);
            byte* p = Begin(d, slot, sortKey, TypedHeader + sizeof(void*), out EcbSlot* s);
            *p = (byte)(OpAppend | (isSet ? StagedSetFlag : StagedAppendFlag));
            *(Entity*)(p + 1) = e;
            *(ushort*)(p + 9) = (ushort)type.TypeIndex;
            *(ushort*)(p + 11) = (ushort)sizeof(T);
            *(StagedBuffer**)(p + TypedHeader) = sb;
            End(s, slot, OpAppend);
            return sb;
        }

        /// <summary>No commands recorded. O(1) for a buffer nobody wrote to since its last reset.</summary>
        public static bool IsEmpty(EcbData* d)
        {
            for (int w = 0; w < MaskWords; w++)
            {
                ulong m = d->UsedSlots[w];
                while (m != 0)
                {
                    if (GetSlot(d, (w << 6) | Bits.TrailingZeroCount(m))->Used != 0) return false;
                    m &= m - 1;
                }
            }
            return true;
        }

        /// <summary>Allocates the slot array on the first command (writers on several threads may race; one array wins).</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static EcbSlot* AllocSlots(EcbData* d)
        {
            var fresh = (EcbSlot*)Mem.AllocZeroed(d->Allocator, (long)(SlotCount - 1) * sizeof(EcbSlot), 64);
            var won = (EcbSlot*)Interlocked.CompareExchange(ref *(IntPtr*)&d->Slots, (IntPtr)fresh, IntPtr.Zero);
            if (won == null) return fresh;
            Mem.Free(d->Allocator, fresh, (long)(SlotCount - 1) * sizeof(EcbSlot), 64);
            return won;
        }

        /// <summary>Marks <paramref name="slot"/> as written (first write since a reset; writers of other slots may race).</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void MarkUsed(EcbData* d, int slot)
        {
            ulong bit = 1UL << (slot & 63);
            long* word = (long*)&d->UsedSlots[slot >> 6];
            long old = Volatile.Read(ref *word);
            while ((old & (long)bit) == 0)
            {
                long seen = Interlocked.CompareExchange(ref *word, old | (long)bit, old);
                if (seen == old) return;
                old = seen;
            }
        }

        public static int CountCommands(EcbData* d)
        {
            int n = 0;
            for (int w = 0; w < MaskWords; w++)
                for (ulong m = d->UsedSlots[w]; m != 0; m &= m - 1) n += GetSlot(d, (w << 6) | Bits.TrailingZeroCount(m))->Commands;
            return n;
        }

        public static long CountBytes(EcbData* d)
        {
            long n = 0;
            for (int w = 0; w < MaskWords; w++)
                for (ulong m = d->UsedSlots[w]; m != 0; m &= m - 1) n += GetSlot(d, (w << 6) | Bits.TrailingZeroCount(m))->Used;
            return n;
        }

        public static int CountDeferred(EcbData* d)
        {
            int n = 0;
            for (int w = 0; w < MaskWords; w++)
                for (ulong m = d->UsedSlots[w]; m != 0; m &= m - 1) n += GetSlot(d, (w << 6) | Bits.TrailingZeroCount(m))->Deferred;
            return n;
        }

        // ------------------------------------------------------------------ recording (job-callable, Burst-safe)

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Lane(int sortKey) => 1 + (int)(((uint)sortKey * 0x9E3779B1u) >> 26);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsLane(int slot) => (uint)(slot - 1) < LaneCount;

        /// <summary>
        /// Locks a lane if needed and returns a pointer to <paramref name="size"/> free bytes, after writing a sort key record
        /// when the key changed. The caller writes the command and calls <see cref="End"/>.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static byte* Begin(EcbData* d, int slot, int sortKey, int size, out EcbSlot* s)
        {
            if (slot == 0) s = Direct(d);
            else
            {
                EcbSlot* slots = d->Slots;
                if (slots == null) slots = AllocSlots(d);
                s = slots + (slot - 1);
            }
            if (IsLane(slot)) Lock(s);
            if (s->Used == 0) MarkUsed(d, slot);
            if (s->Used + size + KeyRecord > s->Capacity) Grow(d, s, size + KeyRecord);
            byte* p = s->Data + s->Used;
            int used = s->Used + size;
            if (slot != 0 && (s->HasKey == 0 || s->LastKey != sortKey))
            {
                if (s->HasKey != 0) CloseRun(s);
                s->KeyOffset = s->Used;
                s->KeyCommands = s->Commands;
                *p = OpKey;
                *(int*)(p + 1) = sortKey;
                p += KeyRecord;
                used += KeyRecord;
                s->LastKey = sortKey;
                s->HasKey = 1;
                s->Runs++;
            }
            s->Used = used;
            return p;
        }

        /// <summary>
        /// Sort key record: <c>[OpKey][int key][int commands][int bytes]</c>. The count and byte length of the run it opens
        /// are filled in when the next key starts (or at playback for the last run), so playback finds every run by jumping
        /// from record to record instead of decoding every command.
        /// </summary>
        public const int KeyRecord = 13;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void CloseRun(EcbSlot* s)
        {
            byte* k = s->Data + s->KeyOffset;
            *(int*)(k + 5) = s->Commands - s->KeyCommands;
            *(int*)(k + 9) = s->Used - s->KeyOffset - KeyRecord;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void End(EcbSlot* s, int slot, int op, int extraMask = 0)
        {
            s->Commands++;
            s->OpMask |= (1 << op) | extraMask;
            if (IsLane(slot)) Volatile.Write(ref s->Lock, 0); // release
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void Lock(EcbSlot* s)
        {
            while (Interlocked.CompareExchange(ref s->Lock, 1, 0) != 0)
            {
                while (Volatile.Read(ref s->Lock) != 0) { }
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Grow(EcbData* d, EcbSlot* s, int need)
        {
            long cap = s->Capacity == 0 ? InitialCapacity : (long)s->Capacity * 2;
            while (cap < (long)s->Used + need) cap *= 2;
            if (cap > int.MaxValue) ThrowTooLarge();
            s->Data = (byte*)Mem.Realloc(d->Allocator, s->Data, s->Capacity, cap, s->Used, 64);
            s->Capacity = (int)cap;
        }

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowTooLarge() => throw new InvalidOperationException("EntityCommandBuffer: a writer buffer exceeded 2 GiB.");

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowTooManyDeferred() => throw new InvalidOperationException("EntityCommandBuffer: too many deferred entities in one writer buffer (8,388,608).");

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowInvalidType() => throw new ArgumentException("Invalid component type.");

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowInvalidArchetype() => throw new ArgumentException("Invalid archetype.");

        internal static Entity WriteCreateEmpty(EcbData* d, int slot, int sortKey)
        {
            byte* p = Begin(d, slot, sortKey, 17, out EcbSlot* s);
            int n = s->Deferred;
            if (n >= 1 << DeferredBits)
            {
                s->Used -= 17;
                if (IsLane(slot)) Interlocked.Exchange(ref s->Lock, 0);
                ThrowTooManyDeferred();
            }
            s->Deferred = n + 1;
            var e = new Entity(-(((slot << DeferredBits) | n) + 1), 1);
            *p = OpCreate;
            *(Entity*)(p + 1) = e;
            *(ArchetypeData**)(p + 9) = null;
            End(s, slot, OpCreate);
            return e;
        }

        public static Entity WriteCreate(EcbData* d, int slot, int sortKey, ArchetypeData* archetype)
        {
            if (archetype == null) ThrowInvalidArchetype();
            byte* p = Begin(d, slot, sortKey, 17, out EcbSlot* s);
            int n = s->Deferred;
            if (n >= 1 << DeferredBits)
            {
                s->Used -= 17;
                if (IsLane(slot)) Interlocked.Exchange(ref s->Lock, 0);
                ThrowTooManyDeferred();
            }
            s->Deferred = n + 1;
            var e = new Entity(-(((slot << DeferredBits) | n) + 1), 1);
            *p = OpCreate;
            *(Entity*)(p + 1) = e;
            *(ArchetypeData**)(p + 9) = archetype;
            End(s, slot, OpCreate);
            return e;
        }

        public static Entity WriteInstantiate(EcbData* d, int slot, int sortKey, Entity source)
        {
            if (source.Index < 0) ThrowDeferredSource();
            byte* p = Begin(d, slot, sortKey, 17, out EcbSlot* s);
            int n = s->Deferred;
            if (n >= 1 << DeferredBits)
            {
                s->Used -= 17;
                if (IsLane(slot)) Interlocked.Exchange(ref s->Lock, 0);
                ThrowTooManyDeferred();
            }
            s->Deferred = n + 1;
            var e = new Entity(-(((slot << DeferredBits) | n) + 1), 1);
            *p = OpInstantiate;
            *(Entity*)(p + 1) = e;
            *(Entity*)(p + 9) = source;
            End(s, slot, OpInstantiate);
            return e;
        }

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowDeferredSource()
            => throw new ArgumentException("EntityCommandBuffer.Instantiate: the source must be a real entity, not a deferred one.");

        public static void WriteDestroy(EcbData* d, int slot, int sortKey, Entity e)
        {
            byte* p = Begin(d, slot, sortKey, 9, out EcbSlot* s);
            *p = OpDestroy;
            *(Entity*)(p + 1) = e;
            End(s, slot, OpDestroy);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void WriteTyped(EcbData* d, int slot, int sortKey, byte op, Entity e, ComponentType type, void* value)
        {
            if (type.TypeIndex <= 0 | type.TypeIndex > ushort.MaxValue) ThrowInvalidType();
            if (type.IsBuffer && (op == OpAdd || op == OpSet)) ThrowBufferValue();
            // shared and chunk components carry their value (ElementSize bytes); they have no per-entity column (Size 0)
            int special = (type.Info & (ComponentType.FlagShared | ComponentType.FlagChunk)) != 0 ? SpecialKindBit : 0;
            int valueSize = special != 0 ? type.ElementSize : type.Size;
            if (valueSize > ushort.MaxValue) ThrowInvalidType();
            int payload = op == OpAdd || op == OpSet ? valueSize : 0;
            byte* p = Begin(d, slot, sortKey, TypedHeader + payload, out EcbSlot* s);
            *p = (byte)(op | (Log2(type.Alignment) << 4) | (special != 0 ? SpecialKindFlag : 0));
            *(Entity*)(p + 1) = e;
            *(ushort*)(p + 9) = (ushort)type.TypeIndex;
            *(ushort*)(p + 11) = (ushort)valueSize; // Add/Set: SizeOf() skips the payload by this field
            if (payload > 0) Mem.CopySmall(p + TypedHeader, value, payload);
            End(s, slot, op, special); // shared and chunk commands never take the in-place (set-only) fast path
        }

        /// <summary>Set-enabled: the typed header without payload; the state rides in the op byte's high bits.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void WriteSetEnabled(EcbData* d, int slot, int sortKey, Entity e, ComponentType type, bool enabled)
        {
            if (type.TypeIndex <= 0 | type.TypeIndex > ushort.MaxValue) ThrowInvalidType();
            byte* p = Begin(d, slot, sortKey, TypedHeader, out EcbSlot* s);
            *p = (byte)(OpSetEnabled | (enabled ? 16 : 0));
            *(Entity*)(p + 1) = e;
            *(ushort*)(p + 9) = (ushort)type.TypeIndex;
            *(ushort*)(p + 11) = 0;
            End(s, slot, OpSetEnabled);
        }

        /// <summary>Append: the typed header with the element size in the size field, then the element.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void WriteAppend(EcbData* d, int slot, int sortKey, Entity e, ComponentType type, void* value, int elemSize)
        {
            if (type.TypeIndex <= 0 | type.TypeIndex > ushort.MaxValue) ThrowInvalidType();
            if (!type.IsBuffer || type.BufferElementSize != elemSize) ThrowNotBuffer();
            if (elemSize > ushort.MaxValue) ThrowTooLarge();
            byte* p = Begin(d, slot, sortKey, TypedHeader + elemSize, out EcbSlot* s);
            *p = OpAppend;
            *(Entity*)(p + 1) = e;
            *(ushort*)(p + 9) = (ushort)type.TypeIndex;
            *(ushort*)(p + 11) = (ushort)elemSize;
            Mem.CopySmall(p + TypedHeader, value, elemSize);
            End(s, slot, OpAppend);
        }

        /// <summary>
        /// Clear buffer: an append header with element size 0 (no buffer element is empty, so 0 never names a real append).
        /// Plays in order with the appends of the same entity, so clear then appends sets the whole buffer.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void WriteClearBuffer(EcbData* d, int slot, int sortKey, Entity e, ComponentType type)
        {
            if (type.TypeIndex <= 0 | type.TypeIndex > ushort.MaxValue) ThrowInvalidType();
            if (!type.IsBuffer) ThrowNotBuffer();
            byte* p = Begin(d, slot, sortKey, TypedHeader, out EcbSlot* s);
            *p = OpAppend;
            *(Entity*)(p + 1) = e;
            *(ushort*)(p + 9) = (ushort)type.TypeIndex;
            *(ushort*)(p + 11) = 0;
            End(s, slot, OpAppend);
        }

        /// <summary>Bit 4 of an append's op byte: the record replaces the whole buffer (see <see cref="WriteSetBuffer{T}"/>).</summary>
        public const int BulkSetFlag = 0x10;
        /// <summary>Bytes before a bulk set's elements: the typed header, then the element count.</summary>
        public const int BulkHeader = TypedHeader + 4;

        /// <summary>
        /// Set buffer: one append record with <see cref="BulkSetFlag"/>, the element size in the size field, the count after
        /// the header and then the elements, copied in one block. Playback sizes the buffer once and copies them in. An
        /// empty set is a clear.
        /// </summary>
        public static void WriteSetBuffer<T>(EcbData* d, int slot, int sortKey, Entity e, ComponentType type, ReadOnlySpan<T> elements) where T : unmanaged
        {
            if (elements.Length == 0) { WriteClearBuffer(d, slot, sortKey, e, type); return; }
            if (type.TypeIndex <= 0 | type.TypeIndex > ushort.MaxValue) ThrowInvalidType();
            if (!type.IsBuffer || type.BufferElementSize != sizeof(T)) ThrowNotBuffer();
            long bytes = (long)elements.Length * sizeof(T);
            if (bytes > (1 << 30)) ThrowTooLarge();
            byte* p = Begin(d, slot, sortKey, BulkHeader + (int)bytes, out EcbSlot* s);
            *p = OpAppend | BulkSetFlag;
            *(Entity*)(p + 1) = e;
            *(ushort*)(p + 9) = (ushort)type.TypeIndex;
            *(ushort*)(p + 11) = (ushort)sizeof(T);
            *(int*)(p + TypedHeader) = elements.Length;
            fixed (T* src = elements) Mem.Copy(p + BulkHeader, src, bytes);
            End(s, slot, OpAppend);
        }

        /// <summary>Plays one append, clear or bulk set record into <paramref name="bh"/>.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void PlayAppend(WorldData* w, ArchetypeData* a, int col, BufferHeader* bh, byte* p)
        {
            byte tag = *p;
            if ((tag & StagedSetFlag) != 0)
            {
                StagedBuffer* sb = *(StagedBuffer**)(p + TypedHeader);
                if (sb->Header.Length == 0) bh->Length = 0;
                else BufferOps.Assign(w, a, col, bh, sb->Header.Pointer, sb->Header.Length);
            }
            else if ((tag & StagedAppendFlag) != 0)
            {
                StagedBuffer* sb = *(StagedBuffer**)(p + TypedHeader);
                if (sb->Header.Length > 0) BufferOps.AppendRange(w, a, col, bh, sb->Header.Pointer, sb->Header.Length);
            }
            else if (tag == (OpAppend | BulkSetFlag)) BufferOps.Assign(w, a, col, bh, p + BulkHeader, *(int*)(p + TypedHeader));
            else if (*(ushort*)(p + 11) == 0) bh->Length = 0;
            else BufferOps.Append(w, a, col, bh, p + TypedHeader);
        }

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowBufferValue()
            => throw new InvalidOperationException("EntityCommandBuffer: a dynamic buffer cannot be added or set from a value; use AddBuffer and AppendToBuffer.");

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        public static void ThrowNotBuffer()
            => throw new ArgumentException("EntityCommandBuffer: the component type is not a dynamic buffer of that element type.");

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowNotEnableable()
            => throw new InvalidOperationException("EntityCommandBuffer: the component type is not enableable (IEnableableComponent).");

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int Log2(int align) // align is a power of two below 2^16
            => ((align & 0xAAAA) != 0 ? 1 : 0) | ((align & 0xCCCC) != 0 ? 2 : 0) | ((align & 0xF0F0) != 0 ? 4 : 0) | ((align & 0xFF00) != 0 ? 8 : 0);

        // ------------------------------------------------------------------ reading

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int Op(byte* p) => *p & 15;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static Entity EntityOf(byte* p) => *(Entity*)(p + 1);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static ComponentType TypeOf(byte* p)
        {
            // playback is main-thread: a shared or chunk component command takes the registry's full type (with its kind)
            if ((*p & SpecialKindFlag) != 0) return TypeRegistry.Get(*(ushort*)(p + 9));
            return new ComponentType(*(ushort*)(p + 9), *(ushort*)(p + 11), 1 << ((*p >> 4) & 7));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int SizeOf(byte* p)
        {
            if ((*p & 15) == OpAppend)
            {
                if ((*p & (StagedAppendFlag | StagedSetFlag)) != 0) return TypedHeader + sizeof(void*);
                if (*p == (OpAppend | BulkSetFlag)) return BulkHeader + *(int*)(p + TypedHeader) * *(ushort*)(p + 11);
                return TypedHeader + *(ushort*)(p + 11);
            }
            switch (*p & 15)
            {
                case OpKey: return KeyRecord;
                case OpCreate:
                case OpInstantiate: return 17;
                case OpDestroy: return 9;
                case OpAdd:
                case OpSet: return TypedHeader + *(ushort*)(p + 11);
                default: return TypedHeader;
            }
        }

        // ------------------------------------------------------------------ playback (main thread)

        private static byte* EnsureScratch(EcbData* d, long need)
        {
            if (need > d->ScratchBytes)
            {
                Mem.Free(d->Allocator, d->Scratch, d->ScratchBytes, 64);
                long bytes = Math.Max(need, d->ScratchBytes * 2);
                d->Scratch = (byte*)Mem.Alloc(d->Allocator, bytes, 64);
                d->ScratchBytes = bytes;
            }
            return d->Scratch;
        }

        public static void Playback(EcbData* d, WorldData* w) => Playback(d, w, reset: true);

        public static void Playback(EcbData* d, WorldData* w, bool reset)
        {
            if (w == null) throw new ArgumentException("World is not created.");
            d->LastMoves = d->LastCreates = d->LastDestroys = d->LastGroups = 0;
            try
            {
                int n = 0, runs = 0, mask = 0;
                for (int mw = 0; mw < MaskWords; mw++)
                {
                    for (ulong m = d->UsedSlots[mw]; m != 0; m &= m - 1)
                    {
                        EcbSlot* s = GetSlot(d, (mw << 6) | Bits.TrailingZeroCount(m));
                        n += s->Commands;
                        runs += s->Runs;
                        mask |= s->OpMask;
                    }
                }
                if (n == 0) return;
                bool setOnly = (mask & ~InPlaceOps) == 0;

                // scratch: runs, merge buffer, ordered command pointers, then (grouping) next links, group heads and tails, hash map
                long runBytes = (long)runs * sizeof(EcbRun);
                long cmdBytes = (long)n * sizeof(byte*);
                int mapCap = 16;
                while (mapCap < 2L * n) mapCap <<= 1;
                long groupBytes = setOnly ? 0 : 3L * n * sizeof(int) + 8 + (long)mapCap * sizeof(EcbMapEntry);
                byte* scratch = EnsureScratch(d, 2 * runBytes + cmdBytes + groupBytes + 64);
                var runList = (EcbRun*)scratch;
                var tmp = (EcbRun*)(scratch + runBytes);
                var cmds = (byte**)(scratch + 2 * runBytes);

                // 1. runs of the parallel slots, in slot order
                int r = 0;
                for (int mw = 0; mw < MaskWords; mw++)
                for (ulong m = d->UsedSlots[mw] & (mw == 0 ? ~1UL : ~0UL); m != 0; m &= m - 1)
                {
                    EcbSlot* s = d->Slots + (((mw << 6) | Bits.TrailingZeroCount(m)) - 1);
                    if (s->Used == 0) continue;
                    if (s->HasKey != 0) CloseRun(s);
                    byte* p = s->Data, end = s->Data + s->Used;
                    while (p < end)
                    {
                        runList[r].Key = *(int*)(p + 1);
                        runList[r].Start = p + KeyRecord;
                        runList[r].Count = *(int*)(p + 5);
                        r++;
                        p += KeyRecord + *(int*)(p + 9);
                    }
                }

                // 2. stable sort of runs by key; equal keys keep slot order, then recording order
                bool sorted = true;
                for (int i = 1; i < r; i++)
                    if (runList[i].Key < runList[i - 1].Key) { sorted = false; break; }
                EcbRun* order = sorted ? runList : MergeSort(runList, tmp, r);

                // set-only buffers play straight from the runs: one pass over the command bytes, no pointer array
                bool jobsPending = JobSync.Pending(w);
                if (setOnly && !jobsPending)
                {
                    {
                        EcbSlot* s = Direct(d);
                        byte* p = s->Data, end = s->Data + s->Used;
                        for (; p < end; p += SizeOf(p)) ApplyInPlace(w, p);
                    }
                    for (int i = 0; i < r; i++)
                    {
                        byte* p = order[i].Start;
                        for (int c = order[i].Count; c > 0; c--)
                        {
                            ApplyInPlace(w, p);
                            p += SizeOf(p);
                        }
                    }
                    return;
                }

                // 3. command order: direct commands first, then the sorted runs
                int k = 0;
                {
                    EcbSlot* s = Direct(d);
                    byte* p = s->Data, end = s->Data + s->Used;
                    for (; p < end; p += SizeOf(p)) cmds[k++] = p;
                }
                for (int i = 0; i < r; i++)
                {
                    byte* p = order[i].Start;
                    for (int c = order[i].Count; c > 0; c--)
                    {
                        cmds[k++] = p;
                        p += SizeOf(p);
                    }
                }

                if (jobsPending) JobSync.BeforePlayback(w, cmds, n);
                if (setOnly)
                {
                    for (int i = 0; i < n; i++) ApplyInPlace(w, cmds[i]);
                    return;
                }

                int* next = (int*)(scratch + 2 * runBytes + cmdBytes);
                int* head = next + n;
                int* tail = head + n;
                var map = (EcbMapEntry*)Mem.AlignUp8(tail + n);
                EcbPending* pending = stackalloc EcbPending[MaxPending];

                // 4a. one command per entity (common for "tag these", "destroy these"): a bitmap over entity indices, no
                // bigger than the map it replaces, proves every entity distinct; then each command is its own group, in
                // the same order the map path would give. Any doubt (creates, duplicates, invalid indices) takes 4b.
                if ((mask & ((1 << OpCreate) | (1 << OpInstantiate))) == 0)
                {
                    int high = w->EntityHighWater;
                    long words = ((long)high + 63) >> 6;
                    if (words * 8 <= (long)mapCap * sizeof(EcbMapEntry))
                    {
                        ulong* seen = (ulong*)map;
                        Mem.Clear(seen, words * 8);
                        bool unique = true;
                        for (int i = 0; i < n; i++)
                        {
                            uint idx = (uint)EntityOf(cmds[i]).Index;
                            if (idx >= (uint)high) { unique = false; break; }
                            ulong bit = 1UL << (int)(idx & 63);
                            ulong word = seen[idx >> 6];
                            if ((word & bit) != 0) { unique = false; break; }
                            seen[idx >> 6] = word | bit;
                        }
                        if (unique)
                        {
                            d->LastGroups = n;
                            for (int i = 0; i < n; i++)
                            {
                                next[i] = -1;
                                PlayGroup(d, w, cmds, next, i, pending);
                            }
                            return;
                        }
                    }
                }

                // 4b. group by entity: groups in order of first appearance, a group's commands in playback order.
                // Open addressing keyed by the full entity; the slot starts at the index's low bits (entities recorded in
                // chunk order have neighbouring indices, so the probes walk memory forwards), high bits and version mixed in.
                Mem.Clear(map, (long)mapCap * sizeof(EcbMapEntry));
                int bits = Log2Pow2(mapCap);
                int mapMask = mapCap - 1;
                int groups = 0;
                for (int i = 0; i < n; i++)
                {
                    Entity e = EntityOf(cmds[i]);
                    long stored = (((long)e.Index << 32) | (uint)e.Version) + 1; // 0 marks an empty slot; real keys never equal -1
                    uint idx = (uint)e.Index;
                    int h = (int)((idx + (idx >> bits) * 0x9E3779B1u + (uint)e.Version * 0x85EBCA77u) & (uint)mapMask);
                    while (true)
                    {
                        EcbMapEntry* m = map + h;
                        if (m->Key == stored)
                        {
                            int grp = m->Group;
                            next[tail[grp]] = i;
                            tail[grp] = i;
                            break;
                        }
                        if (m->Key == 0)
                        {
                            m->Key = stored;
                            m->Group = groups;
                            head[groups] = i;
                            tail[groups] = i;
                            groups++;
                            break;
                        }
                        h = (h + 1) & mapMask;
                    }
                    next[i] = -1;
                }

                d->LastGroups = groups;
                for (int gi = 0; gi < groups; gi++)
                    PlayGroup(d, w, cmds, next, head[gi], pending);
            }
            finally
            {
                if (w->SharedFreshCount != 0) SharedOps.SweepFresh(w); // shared values interned on the way that no entity kept
                if (reset) Reset(d);
            }
        }

        private static int Log2Pow2(int v)
        {
            int l = 0;
            while ((1 << l) < v) l++;
            return l;
        }

        private static EcbRun* MergeSort(EcbRun* a, EcbRun* tmp, int n)
        {
            EcbRun* src = a, dst = tmp;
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
                EcbRun* t = src; src = dst; dst = t;
            }
            return src;
        }

        /// <summary>In-place fast path (Set, SetEnabled, Append): applies one command and bumps the column version.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void ApplyInPlace(WorldData* w, byte* p)
        {
            Entity e = EntityOf(p);
            if (e.Index < 0) ThrowDeferredBeforeCreate();
            EntityRecord* r = WorldOps.GetRecordChecked(w, e);
            ChunkSlot slot = w->ChunkTable[r->ChunkId];
            ArchetypeData* a = slot.Archetype;
            int ti = *(ushort*)(p + 9);
            int size = *(ushort*)(p + 11);
            int col = WorldOps.ColumnOf(a, ti);
            if (col < 0) WorldOps.ThrowMissing(e, ti);
            int op = Op(p);
            if (op == OpSet)
            {
                if (size > 0)
                    Mem.CopySmall((byte*)slot.Chunk + a->Offsets[col] + r->Row * size, p + TypedHeader, size);
            }
            else if (op == OpSetEnabled)
            {
                int s = a->EnableSlot[col];
                if (s < 0) ThrowNotEnableable();
                if (!EnableOps.SetAtomic(a, slot.Chunk, s, r->Row, (*p & 16) != 0)) return;
            }
            else
            {
                if ((a->Infos[col] & ComponentType.FlagBuffer) == 0) ThrowNotBuffer();
                PlayAppend(w, a, col, BufferOps.HeaderAt(a, slot.Chunk, col, r->Row), p);
            }
            ((uint*)((byte*)slot.Chunk + ChunkHeader.VersionsOffset))[col] = w->GlobalVersion;
        }

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowDeferredBeforeCreate()
            => throw new InvalidOperationException("EntityCommandBuffer: a deferred entity was used before the command that creates it.");

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowCorrupt() => throw new InvalidOperationException("EntityCommandBuffer: corrupt command.");

        /// <summary>
        /// Plays every command of one entity: walks the archetype graph to the final component set without moving data, then
        /// creates, moves (at most once), destroys or writes in place, and finally writes the pending values.
        /// </summary>
        private static void PlayGroup(EcbData* d, WorldData* w, byte** cmds, int* next, int first, EcbPending* pending)
        {
            byte* p0 = cmds[first];
            Entity e = EntityOf(p0);
            bool deferred = e.Index < 0;
            EntityRecord* rec = null;
            ArchetypeData* src = null, cur;
            if (deferred && Op(p0) == OpInstantiate)
            {
                // the copy exists from here on: the rest of the group treats it as a live entity
                e = PrefabOps.Instantiate(w, *(Entity*)(p0 + 9));
                d->LastCreates++;
                first = next[first];
                deferred = false;
                rec = WorldOps.GetRecordChecked(w, e);
                src = w->ChunkTable[rec->ChunkId].Archetype;
                cur = src;
            }
            else if (deferred)
            {
                if (Op(p0) != OpCreate) ThrowDeferredBeforeCreate();
                cur = *(ArchetypeData**)(p0 + 9);
                if (cur == null) cur = w->Archetypes[0];
                first = next[first];
            }
            else
            {
                rec = WorldOps.TryGetRecord(w, e);
                src = rec != null ? w->ChunkTable[rec->ChunkId].Archetype : null;
                cur = src;
            }

            bool alive = deferred || rec != null;
            bool destroyed = false;
            bool destroyMembers = false; // a group root kept alive by its cleanup components still takes its group with it
            int pendingCount = 0;
            int steps = 0;
            int appends = 0;
            int firstCmd = first;
            ArchetypeEdge* lastEdge = null;

            for (int i = first; i >= 0; i = next[i])
            {
                byte* p = cmds[i];
                int op = Op(p);
                if (op == OpDestroy)
                {
                    if (alive && cur->CleanupCount != 0)
                    {
                        // holds cleanup components: walk to the cleanup archetype and stay alive (already there: no-op)
                        if (cur->HasCleanupTag == 0)
                        {
                            if (!deferred && src->BufferCount != 0 && WorldOps.ColumnOf(src, w->LinkedGroupTypeIndex) >= 0) destroyMembers = true;
                            lastEdge = WorldOps.GetCleanupEdge(w, cur);
                            cur = lastEdge->Dst;
                            steps++;
                        }
                        continue;
                    }
                    destroyed = true;
                    continue;
                }
                if (op == OpCreate || op == OpInstantiate) ThrowCorrupt();
                if (!alive || destroyed) WorldOps.ThrowDead(e);
                ComponentType type = TypeOf(p);
                if (type.TypeIndex == w->CleanupEntityType && op != OpSet) WorldOps.ThrowCleanupEntityTag();
                if (type.IsShared && op != OpRemove) { cur = SharedOps.PlayStep(w, cur, op == OpSet, type, op == OpAddZero ? null : p + TypedHeader, e, ref lastEdge, ref steps); continue; } // value -> variant archetype
                bool has = WorldOps.OffsetOf(cur, type.TypeIndex) >= 0;
                switch (op)
                {
                    case OpAdd:
                    case OpAddZero:
                        if (!has)
                        {
                            lastEdge = WorldOps.GetAddEdge(w, cur, type);
                            if (cur->HasCleanupTag != 0 && lastEdge->Dst->CleanupCount == cur->CleanupCount) WorldOps.ThrowAddToCleanupEntity();
                            cur = lastEdge->Dst;
                            steps++;
                            SetPending(pending, ref pendingCount, cur, type, op == OpAdd ? p + TypedHeader : null);
                            SetPendingEnable(pending, pendingCount, type.TypeIndex, true); // a component starts enabled
                        }
                        else if (op == OpAdd)
                        {
                            SetPending(pending, ref pendingCount, cur, type, p + TypedHeader);
                        }
                        break;
                    case OpRemove:
                        if (has)
                        {
                            lastEdge = WorldOps.GetRemoveEdge(w, cur, type);
                            cur = lastEdge->Dst;
                            steps++;
                            SetPending(pending, ref pendingCount, cur, type, null); // starts zeroed if it comes back
                            SetPendingEnable(pending, pendingCount, type.TypeIndex, true); // and enabled
                            if (cur->IsCleanupEmpty != 0) destroyed = true; // last cleanup component of a destroyed entity
                        }
                        break;
                    case OpSet:
                        if (!has) WorldOps.ThrowMissing(e, type.TypeIndex);
                        SetPending(pending, ref pendingCount, cur, type, p + TypedHeader);
                        break;
                    case OpSetEnabled:
                    {
                        if (!has) WorldOps.ThrowMissing(e, type.TypeIndex);
                        int ecol = WorldOps.ColumnOf(cur, type.TypeIndex);
                        if (cur->EnableSlot[ecol] < 0) ThrowNotEnableable();
                        if (FindPending(pending, pendingCount, type.TypeIndex) < 0)
                        {
                            SetPending(pending, ref pendingCount, cur, new ComponentType(type.TypeIndex, cur->Sizes[ecol], 1), null);
                            pending[pendingCount - 1].Flags = 0; // enable only, no value write
                        }
                        SetPendingEnable(pending, pendingCount, type.TypeIndex, (*p & 16) != 0);
                        break;
                    }
                    case OpAppend:
                        if (!has) WorldOps.ThrowMissing(e, type.TypeIndex);
                        if ((cur->Infos[WorldOps.ColumnOf(cur, type.TypeIndex)] & ComponentType.FlagBuffer) == 0) ThrowNotBuffer();
                        appends++;
                        break;
                    default:
                        ThrowCorrupt();
                        break;
                }
            }

            if (destroyed)
            {
                if (rec != null)
                {
                    ArchetypeData* now = w->ChunkTable[rec->ChunkId].Archetype;
                    if (now->BufferCount != 0 && WorldOps.ColumnOf(now, w->LinkedGroupTypeIndex) >= 0)
                        PrefabOps.DestroyGroup(w, e); // a root takes its LinkedEntityGroup with it
                    else
                        WorldOps.FreeEntity(w, rec, e); // cleanup was already resolved by the walk above
                    d->LastDestroys++;
                }
                return;
            }
            if (!alive) return; // only destroys of an entity that is already gone
            if (destroyMembers) PrefabOps.DestroyMembers(w, e); // before the root's move drops its LinkedEntityGroup

            ChunkHeader* chunk;
            int row;
            bool bumpVersions;
            if (deferred)
            {
                WorldOps.CreateEntity(w, cur, zero: true, out chunk, out row);
                d->LastCreates++;
                bumpVersions = false; // creation marked every column
            }
            else if (cur != src)
            {
                ChunkHeader* srcChunk = w->ChunkTable[rec->ChunkId].Chunk;
                if (steps == 1)
                {
                    chunk = WorldOps.MoveEntity(w, rec, e, srcChunk, src, lastEdge, out row);
                }
                else
                {
                    // several add/remove steps: one move with a copy plan for the columns src and cur share
                    ColumnCopy* copies = stackalloc ColumnCopy[cur->DataColumnCount == 0 ? 1 : cur->DataColumnCount];
                    int count = 0;
                    for (int c = 0; c < cur->DataColumnCount; c++)
                    {
                        int col = cur->DataColumns[c];
                        int so = WorldOps.OffsetOf(src, cur->Types[col]);
                        if (so < 0) continue;
                        copies[count].DstOffset = cur->Offsets[col];
                        copies[count].SrcOffset = so;
                        copies[count].Size = cur->Sizes[col];
                        count++;
                    }
                    ArchetypeEdge edge;
                    edge.Dst = cur;
                    edge.Count = count;
                    edge.Bytes = 0;
                    edge.Copies = copies;
                    chunk = WorldOps.MoveEntity(w, rec, e, srcChunk, src, &edge, out row);
                }
                d->LastMoves++;
                bumpVersions = false; // the move marked every column of the destination chunk
            }
            else
            {
                chunk = w->ChunkTable[rec->ChunkId].Chunk;
                row = rec->Row;
                bumpVersions = true;
            }

            byte* cb = (byte*)chunk;
            uint* versions = (uint*)(cb + ChunkHeader.VersionsOffset);
            uint version = w->GlobalVersion;
            for (int i = 0; i < pendingCount; i++)
            {
                int col = WorldOps.ColumnOf(cur, pending[i].TypeIndex);
                if (col < 0) continue; // removed again
                int size = pending[i].Size;
                int flags = pending[i].Flags;
                if (size > 0 && (flags & PendingWrite) != 0)
                {
                    byte* dst = cb + cur->Offsets[col] + row * size;
                    if (pending[i].Value != null) Mem.CopySmall(dst, pending[i].Value, size);
                    else if (!deferred)
                    {
                        // removed and added again: a buffer that was on the entity before still owns its heap block
                        if ((cur->Infos[col] & ComponentType.FlagBuffer) != 0 && WorldOps.OffsetOf(src, pending[i].TypeIndex) >= 0)
                            BufferOps.FreeHeader(w->Allocator, (BufferHeader*)dst, cur->Infos[col] >> 8, BufferOps.HeapAlign(cur, col));
                        Mem.Clear(dst, size); // a created entity is already zeroed
                    }
                }
                else if (pending[i].Value != null && (flags & PendingWrite) != 0 && (cur->Infos[col] & ComponentType.FlagChunk) != 0) ChunkComponentOps.WriteColumn(cb, cur, col, pending[i].Value, version); // the chunk's value
                if ((flags & PendingEnable) != 0)
                {
                    int s = cur->EnableSlot[col];
                    if (s >= 0) EnableOps.SetAtomic(cur, chunk, s, row, (flags & PendingEnabledOn) != 0);
                }
                if (bumpVersions) versions[col] = version;
            }

            if (appends > 0)
            {
                // an append survives unless the buffer is removed later in the group (removing drops its elements)
                for (int i = firstCmd; i >= 0; i = next[i])
                {
                    byte* p = cmds[i];
                    if (Op(p) != OpAppend) continue;
                    int ti = *(ushort*)(p + 9);
                    int col = WorldOps.ColumnOf(cur, ti);
                    if (col < 0) continue;
                    bool removedLater = false;
                    for (int j = next[i]; j >= 0; j = next[j])
                    {
                        byte* q = cmds[j];
                        if (Op(q) == OpRemove && *(ushort*)(q + 9) == ti) { removedLater = true; break; }
                    }
                    if (removedLater) continue;
                    PlayAppend(w, cur, col, BufferOps.HeaderAt(cur, chunk, col, row), p);
                    if (bumpVersions) versions[col] = version;
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int FindPending(EcbPending* pending, int count, int typeIndex)
        {
            for (int i = 0; i < count; i++)
                if (pending[i].TypeIndex == typeIndex) return i;
            return -1;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void SetPendingEnable(EcbPending* pending, int count, int typeIndex, bool enabled)
        {
            int k = FindPending(pending, count, typeIndex);
            if (k < 0) return;
            pending[k].Flags = (pending[k].Flags & PendingWrite) | PendingEnable | (enabled ? PendingEnabledOn : 0);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void SetPending(EcbPending* pending, ref int count, ArchetypeData* cur, ComponentType type, byte* value)
        {
            for (int i = 0; i < count; i++)
            {
                if (pending[i].TypeIndex == type.TypeIndex)
                {
                    pending[i].Value = value;
                    pending[i].Flags |= PendingWrite;
                    return;
                }
            }
            if (count == MaxPending)
            {
                // drop entries whose type is no longer on the entity
                int k = 0;
                for (int i = 0; i < count; i++)
                    if (WorldOps.OffsetOf(cur, pending[i].TypeIndex) >= 0) pending[k++] = pending[i];
                count = k;
                if (count == MaxPending) ThrowCorrupt();
            }
            pending[count].TypeIndex = type.TypeIndex;
            pending[count].Size = type.Size;
            pending[count].Value = value;
            pending[count].Flags = PendingWrite;
            count++;
        }
    }
}
