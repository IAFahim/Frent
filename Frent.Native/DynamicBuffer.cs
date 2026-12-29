using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Frent.Native
{
    /// <summary>
    /// The 16-byte header at the start of every dynamic buffer column element. While <see cref="Pointer"/> is null the
    /// elements sit right after the header, inside the chunk, and the capacity is the type's inline capacity; otherwise
    /// they live in a heap block of <see cref="Capacity"/> elements from the world's allocator. An all-zero header is a
    /// valid empty buffer, so a zeroed column needs no initialisation.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct BufferHeader
    {
        public byte* Pointer;
        public int Length;
        public int Capacity;   // heap capacity in elements; unused while inline

        public const int Size = 16;
        /// <summary>Default inline bytes when the element type has no <see cref="InternalBufferCapacityAttribute"/>.</summary>
        public const int DefaultInlineBytes = 128;
    }

    /// <summary>Same layout as <see cref="DynamicBuffer{T}"/>; lets generic ForEach code build one without knowing the element type.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct RawBuffer
    {
        public BufferHeader* Header;
        public WorldData* World;
        public int ColumnSize;
        public int Pad;
#if FRENT_SAFETY
        public int EntitySlot;   // DynamicBuffer._entitySlot: 0 = not tied to an entity (not checked)
        public int EntityVersion;
        public uint Location;
        public int Pad2;
#endif
    }

    internal struct AlignProbe<T> where T : unmanaged
    {
#pragma warning disable CS0649
        public byte Pad;
        public T Value;
#pragma warning restore CS0649
    }

    /// <summary>True for <c>DynamicBuffer&lt;E&gt;</c> (a JIT-time constant in optimized code).</summary>
    internal static class ParamKind<T>
    {
        public static readonly bool IsBuffer = typeof(T).IsGenericType && typeof(T).GetGenericTypeDefinition() == typeof(DynamicBuffer<>);
    }

    /// <summary>Per-row arguments of the generated ForEach loops.</summary>
    internal static unsafe class ForEachArg
    {
        /// <summary>
        /// The ref passed to a ForEach job for row <paramref name="row"/>: the column element itself, or for a
        /// <c>DynamicBuffer&lt;E&gt;</c> parameter a buffer handle built in <paramref name="tmp"/>.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ref T Get<T>(byte* column, int row, int stride, T* tmp, WorldData* world) where T : unmanaged
        {
            if (ParamKind<T>.IsBuffer)
            {
                RawBuffer* raw = (RawBuffer*)tmp;
                raw->Header = (BufferHeader*)(column + (nint)row * stride);
                raw->World = world;
                raw->ColumnSize = stride;
                raw->Pad = 0;
#if FRENT_SAFETY
                raw->EntitySlot = 0;
#endif
                return ref *tmp;
            }
            return ref ((T*)column)[row];
        }

        /// <summary>Main-thread check that a ForEach type parameter matches the component kind.</summary>
        public static void Check<T>(ComponentType type) where T : unmanaged
        {
            if (type.IsBuffer != ParamKind<T>.IsBuffer)
                throw new System.InvalidOperationException(type.IsBuffer
                    ? "A buffer component is passed to ForEach as DynamicBuffer<TElement>, not as its element type."
                    : "DynamicBuffer<T> needs an element type that implements IBufferElementData.");
        }
    }

    /// <summary>
    /// A per-entity, variable-length list of <typeparamref name="T"/> elements (a dynamic buffer component). The handle
    /// points at the buffer header inside the chunk, so it is valid only until the next structural change of the world
    /// (moving the entity moves the header; the elements on the heap stay put). In safety builds a handle taken by entity
    /// (<c>GetBuffer</c>, <c>AddBuffer</c>, <see cref="BufferLookup{T}"/>) throws when used after its entity moved or died. Job-callable: growth allocates through the
    /// world's <see cref="NativeAllocator"/>. Different entities' buffers may be changed from different threads at once.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct DynamicBuffer<T> where T : unmanaged
    {
        internal BufferHeader* _header;
        internal WorldData* _world;
        internal int _columnSize;
        internal int _pad; // safety builds: ReadOnlyFlag when the handle came from a read-only BufferLookup
#if FRENT_SAFETY
        // safety builds: the entity the handle was taken for and where it was, so a handle used after the entity moved
        // (its header moved with it) or died throws instead of touching another entity's row
        internal int _entitySlot; // entity index + 1; 0 = not tied to an entity (ForEach rows, accessors), not checked
        internal int _entityVersion;
        internal uint _location;
        internal int _pad2;
#endif

        internal const int ReadOnlyFlag = 1;

        /// <summary>Safety builds: ties the handle to <paramref name="index"/> where it is now (see <see cref="CheckLive"/>).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        [System.Diagnostics.Conditional("FRENT_SAFETY")]
        internal void Stamp(int index)
        {
#if FRENT_SAFETY
            EntityRecord* r = _world->Entities + index;
            _entitySlot = index + 1;
            _entityVersion = r->Version;
            _location = r->Location;
#endif
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        [System.Diagnostics.Conditional("FRENT_SAFETY")]
        private readonly void CheckLive()
        {
#if FRENT_SAFETY
            if (_entitySlot != 0)
            {
                EntityRecord* r = _world->Entities + (_entitySlot - 1);
                if (r->Version != _entityVersion | r->Location != _location) ThrowStale();
            }
#endif
        }

#if FRENT_SAFETY
        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowStale() => throw new System.InvalidOperationException(SafetyChecks.BufferStale);
#endif

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        [System.Diagnostics.Conditional("FRENT_SAFETY")]
        private readonly void CheckWritable()
        {
#if FRENT_SAFETY
            CheckLive();
            if ((_pad & ReadOnlyFlag) != 0) throw new System.InvalidOperationException(SafetyChecks.BufferReadOnly);
#endif
        }

        internal DynamicBuffer(BufferHeader* header, WorldData* world, int columnSize)
        {
            _header = header;
            _world = world;
            _columnSize = columnSize;
            _pad = 0;
#if FRENT_SAFETY
            _entitySlot = 0;
            _entityVersion = 0;
            _location = 0;
            _pad2 = 0;
#endif
        }

        /// <summary>True when the handle refers to a buffer.</summary>
        public readonly bool IsCreated => _header != null;

        /// <summary>Number of elements.</summary>
        public readonly int Length
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get { CheckLive(); return _header->Length; }
        }

        /// <summary>Number of elements that fit without growing.</summary>
        public readonly int Capacity
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get { CheckLive(); return _header->Pointer != null ? _header->Capacity : InlineCapacity; }
        }

        /// <summary>Elements stored inside the chunk before the buffer moves to the heap.</summary>
        public readonly int InlineCapacity => (_columnSize - BufferHeader.Size) / sizeof(T);

        /// <summary>True while the elements live inside the chunk.</summary>
        public readonly bool IsInline { get { CheckLive(); return _header->Pointer == null; } }

        /// <summary>Pointer to the first element. Valid until the buffer grows or the entity moves (inline buffers).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly T* AsPointer()
        {
            CheckLive();
            byte* p = _header->Pointer;
            return p != null ? (T*)p : (T*)((byte*)_header + BufferHeader.Size);
        }

        /// <summary>Reference to element <paramref name="index"/> (bounds checked with FRENT_NATIVE_CHECKS).</summary>
        public readonly ref T this[int index]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                CheckLive();
                Checks.Assert((uint)index < (uint)_header->Length, "DynamicBuffer index out of range.");
                return ref AsPointer()[index];
            }
        }

        /// <summary>Appends an element; returns its index.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly int Add(in T value)
        {
            CheckWritable();
            int n = _header->Length;
            if (n == Capacity) Grow(n + 1);
            AsPointer()[n] = value;
            _header->Length = n + 1;
            return n;
        }

        /// <summary>Appends <paramref name="count"/> elements copied from <paramref name="values"/>.</summary>
        public readonly void AddRange(T* values, int count)
        {
            CheckWritable();
            if (count <= 0) return;
            int n = _header->Length;
            if (n + count > Capacity) Grow(n + count);
            Mem.Copy(AsPointer() + n, values, (long)count * sizeof(T));
            _header->Length = n + count;
        }

        /// <summary>Inserts an element at <paramref name="index"/>, shifting the later ones up.</summary>
        public readonly void Insert(int index, in T value)
        {
            CheckWritable();
            int n = _header->Length;
            if ((uint)index > (uint)n) ThrowIndex();
            T copy = value; // value may point into this buffer
            if (n == Capacity) Grow(n + 1);
            T* p = AsPointer();
            for (int i = n; i > index; i--) p[i] = p[i - 1];
            p[index] = copy;
            _header->Length = n + 1;
        }

        /// <summary>Removes element <paramref name="index"/>, shifting the later ones down (keeps order).</summary>
        public readonly void RemoveAt(int index) => RemoveRange(index, 1);

        /// <summary>Removes <paramref name="count"/> elements from <paramref name="index"/>, keeping the order of the rest.</summary>
        public readonly void RemoveRange(int index, int count)
        {
            CheckWritable();
            int n = _header->Length;
            if (index < 0 || count < 0 || index + count > n) ThrowIndex();
            if (count == 0) return;
            T* p = AsPointer();
            int tail = n - index - count;
            if (tail > 0) Mem.Copy(p + index, p + index + count, (long)tail * sizeof(T)); // Buffer.MemoryCopy handles overlap
            _header->Length = n - count;
        }

        /// <summary>Removes element <paramref name="index"/> by moving the last element into it (does not keep order).</summary>
        public readonly void RemoveAtSwapBack(int index)
        {
            CheckWritable();
            int n = _header->Length;
            if ((uint)index >= (uint)n) ThrowIndex();
            T* p = AsPointer();
            p[index] = p[n - 1];
            _header->Length = n - 1;
        }

        /// <summary>Sets the length to 0 (keeps the capacity).</summary>
        public readonly void Clear()
        {
            CheckWritable();
            _header->Length = 0;
        }

        /// <summary>Makes room for at least <paramref name="capacity"/> elements.</summary>
        public readonly void EnsureCapacity(int capacity)
        {
            CheckWritable();
            if (capacity > Capacity) Grow(capacity);
        }

        /// <summary>Sets the length, growing when needed. New elements are not initialised.</summary>
        public readonly void ResizeUninitialized(int length)
        {
            CheckWritable();
            if (length < 0) ThrowIndex();
            if (length > Capacity) Grow(length);
            _header->Length = length;
        }

        /// <summary>Sets the length, growing when needed; new elements are zeroed.</summary>
        public readonly void Resize(int length)
        {
            CheckWritable();
            int n = _header->Length;
            ResizeUninitialized(length);
            if (length > n) Mem.Clear(AsPointer() + n, (long)(length - n) * sizeof(T));
        }

        /// <summary>Shrinks the heap block to the length, moving the elements back into the chunk when they fit.</summary>
        public readonly void TrimExcess()
        {
            CheckWritable();
            BufferHeader* h = _header;
            if (h->Pointer == null || h->Length == h->Capacity) return;
            int n = h->Length;
            byte* old = h->Pointer;
            long oldBytes = (long)h->Capacity * sizeof(T);
            if (n <= InlineCapacity)
            {
                Mem.Copy((byte*)h + BufferHeader.Size, old, (long)n * sizeof(T));
                h->Pointer = null;
                h->Capacity = 0;
            }
            else
            {
                byte* p = (byte*)Mem.Alloc(_world->Allocator, (long)n * sizeof(T), HeapAlign);
                Mem.Copy(p, old, (long)n * sizeof(T));
                h->Pointer = p;
                h->Capacity = n;
            }
            Mem.Free(_world->Allocator, old, oldBytes, HeapAlign);
        }

        /// <summary>Copies every element of <paramref name="other"/> into this buffer (replacing its contents).</summary>
        public readonly void CopyFrom(DynamicBuffer<T> other)
        {
            CheckWritable();
            int n = other.Length;
            ResizeUninitialized(n);
            Mem.Copy(AsPointer(), other.AsPointer(), (long)n * sizeof(T));
        }

        /// <summary>Alignment of heap blocks: 16, or the element alignment when larger (capped at 64, like the registry).</summary>
        internal static int HeapAlign
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                int a = sizeof(AlignProbe<T>) - sizeof(T);
                if (a > 64) a = 64;
                return a < 16 ? 16 : a;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private readonly void Grow(int needed)
        {
            BufferHeader* h = _header;
            int cap = Capacity;
            long newCap = cap < 4 ? 8 : (long)cap * 2;
            if (newCap < needed) newCap = needed;
            if (newCap * sizeof(T) > int.MaxValue) ThrowTooLarge();
            byte* p = (byte*)Mem.Alloc(_world->Allocator, newCap * sizeof(T), HeapAlign);
            byte* old = h->Pointer;
            Mem.Copy(p, old != null ? old : (byte*)h + BufferHeader.Size, (long)h->Length * sizeof(T));
            if (old != null) Mem.Free(_world->Allocator, old, (long)h->Capacity * sizeof(T), HeapAlign);
            h->Pointer = p;
            h->Capacity = (int)newCap;
        }

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowIndex() => throw new System.ArgumentOutOfRangeException("index", "DynamicBuffer index out of range.");

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowTooLarge() => throw new System.InvalidOperationException("DynamicBuffer exceeds 2 GiB.");
    }

    /// <summary>The buffers of one component type in one chunk, by row. Job-callable. Valid until the next structural change.</summary>
    public readonly unsafe struct BufferAccessor<T> where T : unmanaged
    {
        private readonly byte* _column;
        private readonly WorldData* _world;
        private readonly int _stride;
        private readonly int _count;

        internal BufferAccessor(byte* column, WorldData* world, int stride, int count)
        {
            _column = column;
            _world = world;
            _stride = stride;
            _count = count;
        }

        /// <summary>False when the chunk lacks the buffer type.</summary>
        public bool IsCreated => _column != null;

        /// <summary>Rows in the chunk.</summary>
        public int Length => _count;

        /// <summary>The buffer of row <paramref name="row"/>.</summary>
        public DynamicBuffer<T> this[int row]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                Checks.Assert((uint)row < (uint)_count, "BufferAccessor row out of range.");
                return new DynamicBuffer<T>((BufferHeader*)(_column + (nint)row * _stride), _world, _stride);
            }
        }
    }

    /// <summary>
    /// Random access to one dynamic buffer type by entity, usable from jobs (pointer arithmetic only). Created on the main
    /// thread with <see cref="NativeWorld.GetBufferLookup{T}(bool)"/>. Valid until the next structural change.
    /// </summary>
    public unsafe struct BufferLookup<T> : ISafetyMarkable where T : unmanaged
    {
        private readonly WorldData* _world;
        private readonly int _typeIndex;
        private readonly uint _version;
        private readonly bool _readOnly;
#if FRENT_SAFETY
        internal LookupSafety _safety; // safety builds only: marked InJob in the copy a scheduled job runs with
#endif

        readonly object ISafetyMarkable.WithSafetyMarker(int typeIndex, int flags)
        {
            BufferLookup<T> copy = this;
#if FRENT_SAFETY
            copy._safety.TypeIndex = typeIndex;
            copy._safety.Flags = flags;
#endif
            return copy;
        }

        internal BufferLookup(WorldData* world, ComponentType type, bool readOnly)
        {
            if (!type.IsBuffer) throw new System.ArgumentException("BufferLookup needs a buffer component type (IBufferElementData).");
            if (type.BufferElementSize != sizeof(T)) throw new System.ArgumentException("ComponentType element size does not match T.");
            _world = world;
            _typeIndex = type.TypeIndex;
            _version = world->GlobalVersion;
            _readOnly = readOnly;
#if FRENT_SAFETY
            _safety = new LookupSafety { World = (System.IntPtr)world, TypeIndex = type.TypeIndex, Flags = readOnly ? LookupSafety.ReadOnly : 0 };
#endif
        }

        /// <summary>True when created read-only (the indexer then does not bump change versions).</summary>
        public readonly bool IsReadOnly => _readOnly;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private readonly BufferHeader* Find(Entity e, out int column, out ChunkSlot* slot)
        {
            column = -1;
            slot = null;
#if FRENT_SAFETY
            if (_readOnly) SafetyChecks.LookupRead(_safety); else SafetyChecks.LookupWrite(_safety, buffer: true);
#endif
            WorldData* w = _world;
            if ((uint)e.Index >= (uint)w->EntityHighWater) return null;
            EntityRecord* r = w->Entities + e.Index;
            if (r->Version != e.Version | e.Version <= 0) return null;
            uint loc = r->Location;
            slot = w->ChunkTable + (loc >> WorldOps.RowBits);
            ArchetypeData* a = slot->Archetype;
            int col = WorldOps.ColumnOf(a, _typeIndex);
            if (col < 0) return null;
            column = col;
            return (BufferHeader*)((byte*)slot->Chunk + a->Offsets[col] + (nint)(loc & WorldOps.RowMask) * a->Sizes[col]);
        }

        /// <summary>True when the entity is alive and has the buffer.</summary>
        public readonly bool HasBuffer(Entity e) => Find(e, out _, out _) != null;

        /// <summary>The entity's buffer when present.</summary>
        public readonly bool TryGetBuffer(Entity e, out DynamicBuffer<T> buffer)
        {
            BufferHeader* h = Find(e, out int col, out ChunkSlot* slot);
            if (h == null)
            {
                buffer = default;
                return false;
            }
            buffer = new DynamicBuffer<T>(h, _world, slot->Archetype->Sizes[col]);
            buffer.Stamp(e.Index);
#if FRENT_SAFETY
            if (_readOnly) buffer._pad |= DynamicBuffer<T>.ReadOnlyFlag;
#endif
            return true;
        }

        /// <summary>
        /// The entity's buffer. Throws (constant message) when the entity is dead or lacks it. Unless the lookup is
        /// read-only, bumps the chunk column's change version to the version captured at creation.
        /// </summary>
        public readonly DynamicBuffer<T> this[Entity e]
        {
            get
            {
                BufferHeader* h = Find(e, out int col, out ChunkSlot* slot);
                if (h == null) ThrowMissing();
                if (!_readOnly) ((uint*)((byte*)slot->Chunk + ChunkHeader.VersionsOffset))[col] = _version;
#if FRENT_SAFETY
                var b = new DynamicBuffer<T>(h, _world, slot->Archetype->Sizes[col]);
                b.Stamp(e.Index);
                if (_readOnly) b._pad |= DynamicBuffer<T>.ReadOnlyFlag;
                return b;
#else
                return new DynamicBuffer<T>(h, _world, slot->Archetype->Sizes[col]);
#endif
            }
        }

        /// <summary>True when the entity has the buffer and it is enabled (always true for a buffer type that is not enableable).</summary>
        public readonly bool IsBufferEnabled(Entity e)
        {
            BufferHeader* h = Find(e, out int col, out ChunkSlot* slot);
            if (h == null) return false;
            ArchetypeData* a = slot->Archetype;
            int s = a->EnableSlot[col];
            return s < 0 || EnableOps.Get(EnableOps.BitsOf(a, slot->Chunk, s), (int)(_world->Entities[e.Index].Location & WorldOps.RowMask));
        }

        /// <summary>Enables or disables an enableable buffer (thread-safe for distinct entities).</summary>
        public readonly void SetBufferEnabled(Entity e, bool enabled)
        {
#if FRENT_SAFETY
            SafetyChecks.LookupWrite(_safety, buffer: true);
#endif
            Checks.Assert(!_readOnly, "BufferLookup is read-only.");
            BufferHeader* h = Find(e, out int col, out ChunkSlot* slot);
            if (h == null) ThrowMissing();
            ArchetypeData* a = slot->Archetype;
            int s = a->EnableSlot[col];
            if (s < 0) ThrowNotEnableable();
            if (EnableOps.SetAtomic(a, slot->Chunk, s, (int)(_world->Entities[e.Index].Location & WorldOps.RowMask), enabled))
                ((uint*)((byte*)slot->Chunk + ChunkHeader.VersionsOffset))[col] = _version;
        }

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowMissing() => throw new System.InvalidOperationException("BufferLookup: entity is dead or lacks the buffer.");

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowNotEnableable() => throw new System.InvalidOperationException("The component type is not enableable (IEnableableComponent).");
    }

    /// <summary>Heap bookkeeping of buffer columns during structural changes (main thread).</summary>
    internal static unsafe class BufferOps
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int HeapAlign(ArchetypeData* a, int col) => a->Aligns[col] < 16 ? 16 : a->Aligns[col];

        /// <summary>Frees the heap block of one buffer header (if any) and resets it to an empty inline buffer.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void FreeHeader(in NativeAllocator alloc, BufferHeader* h, int elemSize, int align)
        {
            if (h->Pointer != null)
            {
                Mem.Free(alloc, h->Pointer, (long)h->Capacity * elemSize, align);
                h->Pointer = null;
                h->Capacity = 0;
            }
            h->Length = 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static BufferHeader* HeaderAt(ArchetypeData* a, ChunkHeader* c, int col, int row)
            => (BufferHeader*)((byte*)c + a->Offsets[col] + (nint)row * a->Sizes[col]);

        /// <summary>Frees every buffer of one row (destroy).</summary>
        public static void FreeRow(WorldData* w, ArchetypeData* a, ChunkHeader* c, int row)
        {
            for (int i = 0; i < a->BufferCount; i++)
            {
                int col = a->BufferColumns[i];
                FreeHeader(w->Allocator, HeaderAt(a, c, col, row), a->Infos[col] >> 8, HeapAlign(a, col));
            }
        }

        /// <summary>Frees the buffers of one row whose types <paramref name="dst"/> lacks (a move drops them).</summary>
        public static void FreeDropped(WorldData* w, ArchetypeData* src, ArchetypeData* dst, ChunkHeader* c, int row)
        {
            for (int i = 0; i < src->BufferCount; i++)
            {
                int col = src->BufferColumns[i];
                if (WorldOps.ColumnOf(dst, src->Types[col]) >= 0) continue;
                FreeHeader(w->Allocator, HeaderAt(src, c, col, row), src->Infos[col] >> 8, HeapAlign(src, col));
            }
        }

        /// <summary>Frees every buffer of a whole archetype (destroy all, world dispose).</summary>
        public static void FreeArchetype(WorldData* w, ArchetypeData* a)
        {
            if (a->BufferCount == 0) return;
            for (int ci = 0; ci < a->ChunkCount; ci++)
            {
                ChunkHeader* c = a->Chunks[ci];
                for (int r = 0; r < c->Count; r++) FreeRow(w, a, c, r);
            }
        }

        /// <summary>Appends one element to a buffer header of column <paramref name="col"/> (command buffer playback).</summary>
        public static void Append(WorldData* w, ArchetypeData* a, int col, BufferHeader* h, void* value)
        {
            int elemSize = a->Infos[col] >> 8;
            int align = HeapAlign(a, col);
            int inline = (a->Sizes[col] - BufferHeader.Size) / elemSize;
            int n = h->Length;
            int cap = h->Pointer != null ? h->Capacity : inline;
            if (n == cap)
            {
                long newCap = cap < 4 ? 8 : (long)cap * 2;
                byte* p = (byte*)Mem.Alloc(w->Allocator, newCap * elemSize, align);
                byte* old = h->Pointer;
                Mem.Copy(p, old != null ? old : (byte*)h + BufferHeader.Size, (long)n * elemSize);
                if (old != null) Mem.Free(w->Allocator, old, (long)h->Capacity * elemSize, align);
                h->Pointer = p;
                h->Capacity = (int)newCap;
            }
            byte* data = h->Pointer != null ? h->Pointer : (byte*)h + BufferHeader.Size;
            Mem.CopySmall(data + (long)n * elemSize, value, elemSize);
            h->Length = n + 1;
        }

        /// <summary>Replaces the buffer's elements with <paramref name="count"/> elements from <paramref name="src"/>, growing it once when needed.</summary>
        public static void Assign(WorldData* w, ArchetypeData* a, int col, BufferHeader* h, byte* src, int count)
        {
            int elemSize = a->Infos[col] >> 8;
            int inline = (a->Sizes[col] - BufferHeader.Size) / elemSize;
            int cap = h->Pointer != null ? h->Capacity : inline;
            if (count > cap)
            {
                int align = HeapAlign(a, col);
                byte* p = (byte*)Mem.Alloc(w->Allocator, (long)count * elemSize, align); // old contents are replaced: no copy
                if (h->Pointer != null) Mem.Free(w->Allocator, h->Pointer, (long)h->Capacity * elemSize, align);
                h->Pointer = p;
                h->Capacity = count;
            }
            byte* data = h->Pointer != null ? h->Pointer : (byte*)h + BufferHeader.Size;
            Mem.Copy(data, src, (long)count * elemSize);
            h->Length = count;
        }

        public static void AppendRange(WorldData* w, ArchetypeData* a, int col, BufferHeader* h, byte* src, int count)
        {
            if (count <= 0) return;
            int elemSize = a->Infos[col] >> 8;
            int inline = (a->Sizes[col] - BufferHeader.Size) / elemSize;
            int n = h->Length;
            int needed = n + count;
            int cap = h->Pointer != null ? h->Capacity : inline;
            if (needed > cap)
            {
                int align = HeapAlign(a, col);
                long newCap = cap < 4 ? 8 : (long)cap * 2;
                if (newCap < needed) newCap = needed;
                byte* p = (byte*)Mem.Alloc(w->Allocator, newCap * elemSize, align);
                byte* old = h->Pointer;
                if (n > 0) Mem.Copy(p, old != null ? old : (byte*)h + BufferHeader.Size, (long)n * elemSize);
                if (old != null) Mem.Free(w->Allocator, old, (long)h->Capacity * elemSize, align);
                h->Pointer = p;
                h->Capacity = (int)newCap;
            }
            byte* data = h->Pointer != null ? h->Pointer : (byte*)h + BufferHeader.Size;
            Mem.Copy(data + (long)n * elemSize, src, (long)count * elemSize);
            h->Length = needed;
        }
    }
}
