using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Frent.Native
{
    // Blob assets: immutable, position-independent native data (a root struct plus arrays, strings and pointers that it
    // reaches through offsets relative to the field that holds them). Built with BlobBuilder, owned through
    // BlobAssetReference<T>, which is an 8-byte pointer that can sit in a component and be read from jobs.

    /// <summary>
    /// An array inside a blob: an offset relative to this field plus a length. Only valid where it lies, inside blob memory:
    /// always reach it by reference (<c>ref blob.Value.Items</c>) and never copy it into a local, since the offset counts
    /// from the field's own address. Filled through <see cref="BlobBuilder.Allocate{T}(ref BlobArray{T}, int)"/>.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct BlobArray<T> where T : unmanaged
    {
        internal int _offset; // relative to &_offset; 0 = no elements
        internal int _length;

        /// <summary>Number of elements.</summary>
        public readonly int Length => _length;

        /// <summary>Pointer to the first element (null when empty). Job-callable.</summary>
        public void* GetUnsafePtr()
        {
            fixed (int* p = &_offset)
                return _offset == 0 ? null : (byte*)p + _offset;
        }

        /// <summary>Reference to element <paramref name="index"/> (bounds checked with FRENT_NATIVE_CHECKS). Job-callable.</summary>
        public ref T this[int index]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                Checks.Assert((uint)index < (uint)_length, "BlobArray index out of range.");
                fixed (int* p = &_offset)
                    return ref ((T*)((byte*)p + _offset))[index];
            }
        }

        /// <summary>Copies the elements into a managed array (main thread).</summary>
        public T[] ToArray()
        {
            var a = new T[_length];
            T* p = (T*)GetUnsafePtr();
            for (int i = 0; i < a.Length; i++) a[i] = p[i];
            return a;
        }
    }

    /// <summary>
    /// A pointer inside a blob to one <typeparamref name="T"/> elsewhere in the same blob (relative offset). Reach it by
    /// reference only (see <see cref="BlobArray{T}"/>). Filled through <see cref="BlobBuilder.Allocate{T}(ref BlobPtr{T})"/>.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct BlobPtr<T> where T : unmanaged
    {
        internal int _offset; // relative to &_offset; 0 = null

        /// <summary>True when the pointer was allocated.</summary>
        public readonly bool IsValid => _offset != 0;

        /// <summary>Pointer to the target (null when not allocated). Job-callable.</summary>
        public T* GetUnsafePtr()
        {
            fixed (int* p = &_offset)
                return _offset == 0 ? null : (T*)((byte*)p + _offset);
        }

        /// <summary>Reference to the target. Job-callable.</summary>
        public ref T Value
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                Checks.Assert(_offset != 0, "BlobPtr is null.");
                fixed (int* p = &_offset)
                    return ref *(T*)((byte*)p + _offset);
            }
        }
    }

    /// <summary>
    /// A UTF-8 string inside a blob (null-terminated). Reach it by reference only (see <see cref="BlobArray{T}"/>); in
    /// particular do not pass it to string formatting, which copies the struct. Filled through
    /// <see cref="BlobBuilder.AllocateString(ref BlobString, string)"/>.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct BlobString
    {
        internal BlobArray<byte> _data; // bytes + terminating 0

        /// <summary>Length in UTF-8 bytes, terminator excluded.</summary>
        public readonly int Length => _data._length == 0 ? 0 : _data._length - 1;

        /// <summary>Pointer to the null-terminated UTF-8 bytes (null for a string never allocated). Job-callable.</summary>
        public byte* GetUnsafePtr() => (byte*)_data.GetUnsafePtr();

        /// <summary>Decodes the string (main thread).</summary>
        public override string ToString()
        {
            byte* p = GetUnsafePtr();
            return p == null ? string.Empty : System.Text.Encoding.UTF8.GetString(p, Length);
        }
    }

    /// <summary>The 32 bytes in front of every blob's root.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct BlobHeader
    {
        public ulong Hash;               // content hash of the payload
        public int Length;               // payload bytes, root included
        public int RootSize;             // sizeof(root type) when built
        public NativeAllocator Allocator;

        public const int Size = 32;
        public const int Align = 16;
        public const uint Magic = 0x424C4246; // "FBLB"
        public const int FormatVersion = 1;
        public const int SerializedHeader = 24; // magic, version, hash, length, root size
    }

    /// <summary>64-bit content hash of blob payloads (not cryptographic; pure pointer code, endian as stored).</summary>
    public static unsafe class BlobHash
    {
        private const ulong C1 = 0x87C37B91114253D5UL, C2 = 0x4CF5AD432745937FUL;

        /// <summary>Hashes <paramref name="length"/> bytes. Equal bytes give equal hashes on every machine of the same byte order.</summary>
        public static ulong Compute(void* data, long length)
        {
            byte* p = (byte*)data;
            ulong h = 0x9E3779B97F4A7C15UL ^ (ulong)length * C1;
            long words = length >> 3;
            for (long i = 0; i < words; i++)
            {
                ulong k = *(ulong*)(p + i * 8);
                k *= C1;
                k = (k << 31) | (k >> 33);
                k *= C2;
                h ^= k;
                h = ((h << 27) | (h >> 37)) * 5 + 0x52DCE729UL;
            }
            ulong tail = 0;
            for (long i = words * 8; i < length; i++) tail = (tail << 8) | p[i];
            h ^= tail * C2;
            h ^= h >> 33;
            h *= 0xFF51AFD7ED558CCDUL;
            h ^= h >> 33;
            h *= 0xC4CEB9FE1A85EC53UL;
            h ^= h >> 33;
            return h;
        }
    }

    /// <summary>
    /// Owner handle of an immutable blob whose root is a <typeparamref name="T"/>. It is one pointer (8 bytes, blittable),
    /// so it can be a field of a component and be read from jobs (<see cref="Value"/>). The memory comes from a
    /// <see cref="NativeAllocator"/> and lives until <see cref="Dispose"/>; copies of the handle share it, so dispose once,
    /// after the last reader is done. Built with <see cref="BlobBuilder"/>, or loaded with <see cref="Deserialize(byte*, int, NativeAllocator)"/>.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct BlobAssetReference<T> : IEquatable<BlobAssetReference<T>> where T : unmanaged
    {
        internal byte* _root;

        internal BlobAssetReference(byte* root) => _root = root;

        /// <summary>The null reference.</summary>
        public static BlobAssetReference<T> Null => default;

        /// <summary>True when the handle points at a blob.</summary>
        public readonly bool IsCreated => _root != null;

        /// <summary>Reference to the root. Job-callable. Reach nested arrays, pointers and strings through this reference.</summary>
        public readonly ref T Value
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                Checks.Assert(_root != null, "BlobAssetReference is null.");
                return ref *(T*)_root;
            }
        }

        /// <summary>Pointer to the root. Job-callable.</summary>
        public readonly void* GetUnsafePtr() => _root;

        private readonly BlobHeader* Header => (BlobHeader*)(_root - BlobHeader.Size);

        /// <summary>Payload bytes (root and everything it reaches).</summary>
        public readonly int Length => _root == null ? 0 : Header->Length;

        /// <summary>Content hash of the payload, computed when the blob was built or loaded. Identical contents give identical hashes.</summary>
        public readonly ulong Hash => _root == null ? 0 : Header->Hash;

        /// <summary>Frees the blob. Other copies of this handle dangle afterwards.</summary>
        public void Dispose()
        {
            if (_root == null) return;
            BlobHeader* h = Header;
            NativeAllocator a = h->Allocator;
            Mem.Free(a, h, BlobHeader.Size + (long)h->Length, BlobHeader.Align);
            _root = null;
        }

        /// <summary>A blob that holds a copy of <paramref name="value"/> (for roots without arrays, pointers or strings).</summary>
        public static BlobAssetReference<T> Create(in T value, NativeAllocator allocator)
        {
            T copy = value;
            return new BlobAssetReference<T>(BlobOps.Make(allocator, (byte*)&copy, sizeof(T), sizeof(T)));
        }

        /// <summary>Bytes written by <see cref="Serialize(byte*)"/>.</summary>
        public readonly int SerializedSize => BlobHeader.SerializedHeader + Length;

        /// <summary>
        /// Writes the blob to <paramref name="destination"/> (<see cref="SerializedSize"/> bytes): a 24-byte header (magic,
        /// format version, content hash, length, root size) and the payload as is, since every offset in a blob is relative.
        /// Byte order is the machine's. Job-callable.
        /// </summary>
        public readonly void Serialize(byte* destination)
        {
            if (_root == null) BlobOps.ThrowNull();
            BlobHeader* h = Header;
            *(uint*)destination = BlobHeader.Magic;
            *(int*)(destination + 4) = BlobHeader.FormatVersion;
            *(ulong*)(destination + 8) = h->Hash;
            *(int*)(destination + 16) = h->Length;
            *(int*)(destination + 20) = h->RootSize;
            Mem.Copy(destination + BlobHeader.SerializedHeader, _root, h->Length);
        }

        /// <summary>The serialized blob as a managed array (main thread).</summary>
        public readonly byte[] Serialize()
        {
            var bytes = new byte[SerializedSize];
            fixed (byte* p = bytes) Serialize(p);
            return bytes;
        }

        /// <summary>
        /// Loads a serialized blob into new memory from <paramref name="allocator"/>. False when the data is not a blob of a
        /// <typeparamref name="T"/> root (magic, version, length or root size differ) or its content hash does not match.
        /// </summary>
        public static bool TryDeserialize(byte* data, int length, NativeAllocator allocator, out BlobAssetReference<T> blob)
        {
            blob = default;
            byte* root = BlobOps.Load(data, length, sizeof(T), allocator);
            if (root == null) return false;
            blob = new BlobAssetReference<T>(root);
            return true;
        }

        /// <summary>Loads a serialized blob; throws (constant message) when it is invalid (see <see cref="TryDeserialize"/>).</summary>
        public static BlobAssetReference<T> Deserialize(byte* data, int length, NativeAllocator allocator)
        {
            if (!TryDeserialize(data, length, allocator, out var blob)) BlobOps.ThrowInvalid();
            return blob;
        }

        /// <summary>Loads a serialized blob from a managed array with the default allocator (main thread).</summary>
        public static BlobAssetReference<T> Deserialize(byte[] data) => Deserialize(data, NativeAllocator.Default);

        /// <summary>Loads a serialized blob from a managed array (main thread).</summary>
        public static BlobAssetReference<T> Deserialize(byte[] data, NativeAllocator allocator)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            fixed (byte* p = data) return Deserialize(p, data.Length, allocator);
        }

        /// <inheritdoc/>
        public readonly bool Equals(BlobAssetReference<T> other) => _root == other._root;

        /// <inheritdoc/>
        public override readonly bool Equals(object? obj) => obj is BlobAssetReference<T> o && Equals(o);

        /// <inheritdoc/>
        public override readonly int GetHashCode() => ((nint)_root).GetHashCode();

        /// <summary>Same blob.</summary>
        public static bool operator ==(BlobAssetReference<T> a, BlobAssetReference<T> b) => a._root == b._root;

        /// <summary>Different blobs.</summary>
        public static bool operator !=(BlobAssetReference<T> a, BlobAssetReference<T> b) => a._root != b._root;
    }

    /// <summary>The elements of an array allocated by a <see cref="BlobBuilder"/>, for writing them. Valid until the builder is disposed.</summary>
    public readonly unsafe struct BlobBuilderArray<T> where T : unmanaged
    {
        private readonly T* _ptr;
        private readonly int _length;

        internal BlobBuilderArray(T* ptr, int length)
        {
            _ptr = ptr;
            _length = length;
        }

        /// <summary>Number of elements.</summary>
        public int Length => _length;

        /// <summary>Reference to element <paramref name="index"/> in the builder's memory (bounds checked with FRENT_NATIVE_CHECKS).</summary>
        public ref T this[int index]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                Checks.Assert((uint)index < (uint)_length, "BlobBuilderArray index out of range.");
                return ref _ptr[index];
            }
        }

        /// <summary>Pointer to the first element.</summary>
        public T* GetUnsafePtr() => _ptr;
    }

    internal unsafe struct BlobAlloc
    {
        public byte* Ptr;
        public int Size;
        public int Align;
        public int Final;                // offset in the finished blob
        public int Pad;
    }

    /// <summary>A relative offset to write at finish: the int at (Alloc, Offset) points at the start of Target.</summary>
    internal struct BlobPatch
    {
        public int Alloc;
        public int Offset;
        public int Target;
    }

    internal unsafe struct BlobChunk
    {
        public byte* Ptr;
        public int Size;
        public int Used;
        public int* Allocs;              // allocation indices in this chunk, in address order
        public int AllocCount;
        public int AllocCapacity;
    }

    internal unsafe struct BlobBuilderData
    {
        public NativeAllocator Allocator;
        public int ChunkSize;
        public int Current;              // chunk that takes small allocations, -1 = none yet
        public BlobChunk* Chunks;
        public int ChunkCount, ChunkCapacity;
        public int* ChunkOrder;          // chunk indices sorted by address
        public BlobAlloc* Allocs;
        public int AllocCount, AllocCapacity;
        public BlobPatch* Patches;
        public int PatchCount, PatchCapacity;
        public int RootSize;
    }

    /// <summary>
    /// Builds a blob: <see cref="ConstructRoot{T}"/> first, then <see cref="Allocate{T}(ref BlobArray{T}, int)"/>,
    /// <see cref="Allocate{T}(ref BlobPtr{T})"/> and <see cref="AllocateString(ref BlobString, string)"/> for fields that
    /// sit in memory this builder handed out (the root or an earlier allocation), and finally
    /// <see cref="CreateBlobAssetReference{T}"/>, which lays every allocation out in one block, in allocation order, and
    /// writes the relative offsets. References returned by the builder stay valid until <see cref="Dispose"/> (memory comes
    /// in chunks that never move). All memory starts zeroed. Pointer code only, apart from the string overload.
    /// </summary>
    public unsafe struct BlobBuilder : IDisposable
    {
        internal BlobBuilderData* _data;

        /// <summary>Default size of the builder's memory chunks.</summary>
        public const int DefaultChunkSize = 64 * 1024;

        /// <summary>Largest supported alignment of a blob element type.</summary>
        public const int MaxAlignment = 16;

        /// <summary>Creates a builder whose scratch memory comes from <paramref name="allocator"/>.</summary>
        public BlobBuilder(NativeAllocator allocator, int chunkSize = DefaultChunkSize)
        {
            if (!allocator.IsValid) throw new ArgumentException("Allocator is not valid.");
            if (chunkSize < 256) chunkSize = 256;
            _data = (BlobBuilderData*)Mem.AllocZeroed(allocator, sizeof(BlobBuilderData));
            _data->Allocator = allocator;
            _data->ChunkSize = Mem.AlignUp(chunkSize, 16);
            _data->Current = -1;
        }

        /// <summary>True until disposed.</summary>
        public readonly bool IsCreated => _data != null;

        /// <summary>Allocates the root (the first allocation of the blob) and returns a reference to it.</summary>
        public readonly ref T ConstructRoot<T>() where T : unmanaged
        {
            if (_data->AllocCount != 0) BlobOps.ThrowRootTwice();
            _data->RootSize = sizeof(T);
            return ref *(T*)BlobOps.Allocate(_data, sizeof(T), BlobOps.AlignOf<T>());
        }

        /// <summary>
        /// Allocates <paramref name="length"/> zeroed elements for <paramref name="array"/>, which must lie in memory from this
        /// builder, and returns them for writing.
        /// </summary>
        public readonly BlobBuilderArray<T> Allocate<T>(ref BlobArray<T> array, int length) where T : unmanaged
        {
            if (length < 0) BlobOps.ThrowLength();
            fixed (BlobArray<T>* field = &array)
            {
                field->_length = length;
                field->_offset = 0;
                if (length == 0) return new BlobBuilderArray<T>(null, 0);
                if ((long)length * sizeof(T) > int.MaxValue / 2) BlobOps.ThrowLength();
                byte* p = BlobOps.Allocate(_data, length * sizeof(T), BlobOps.AlignOf<T>());
                BlobOps.AddPatch(_data, (byte*)field, _data->AllocCount - 1);
                return new BlobBuilderArray<T>((T*)p, length);
            }
        }

        /// <summary>Allocates <paramref name="array"/> and copies <paramref name="length"/> elements from <paramref name="values"/>.</summary>
        public readonly BlobBuilderArray<T> Construct<T>(ref BlobArray<T> array, T* values, int length) where T : unmanaged
        {
            BlobBuilderArray<T> a = Allocate(ref array, length);
            if (length > 0) Mem.Copy(a.GetUnsafePtr(), values, (long)length * sizeof(T));
            return a;
        }

        /// <summary>Allocates <paramref name="array"/> from a span of values (main-thread convenience).</summary>
        public readonly BlobBuilderArray<T> Construct<T>(ref BlobArray<T> array, ReadOnlySpan<T> values) where T : unmanaged
        {
            fixed (T* p = values) return Construct(ref array, p, values.Length);
        }

        /// <summary>Allocates the zeroed target of <paramref name="ptr"/> (which must lie in memory from this builder) and returns it.</summary>
        public readonly ref T Allocate<T>(ref BlobPtr<T> ptr) where T : unmanaged
        {
            fixed (BlobPtr<T>* field = &ptr)
            {
                field->_offset = 0;
                byte* p = BlobOps.Allocate(_data, sizeof(T), BlobOps.AlignOf<T>());
                BlobOps.AddPatch(_data, (byte*)field, _data->AllocCount - 1);
                return ref *(T*)p;
            }
        }

        /// <summary>Stores <paramref name="byteLength"/> UTF-8 bytes (plus a terminating 0) in <paramref name="str"/>.</summary>
        public readonly void AllocateString(ref BlobString str, byte* utf8, int byteLength)
        {
            if (byteLength < 0) BlobOps.ThrowLength();
            fixed (BlobString* s = &str)
            {
                BlobBuilderArray<byte> a = Allocate(ref s->_data, byteLength + 1);
                if (byteLength > 0) Mem.Copy(a.GetUnsafePtr(), utf8, byteLength);
            }
        }

        /// <summary>Stores <paramref name="value"/> as UTF-8 in <paramref name="str"/> (main thread).</summary>
        public readonly void AllocateString(ref BlobString str, string value)
        {
            if (value == null) throw new ArgumentNullException(nameof(value));
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(value);
            fixed (byte* p = bytes) AllocateString(ref str, p, bytes.Length);
        }

        /// <summary>
        /// Lays the allocations out in one block from <paramref name="allocator"/> and returns the blob. The builder can be
        /// used again afterwards (more allocations make a bigger blob next time) or disposed.
        /// </summary>
        public readonly BlobAssetReference<T> CreateBlobAssetReference<T>(NativeAllocator allocator) where T : unmanaged
        {
            if (_data->AllocCount == 0) BlobOps.ThrowNoRoot();
            if (_data->RootSize != sizeof(T)) BlobOps.ThrowRootType();
            return new BlobAssetReference<T>(BlobOps.Finish(_data, allocator));
        }

        /// <summary>Frees the builder's scratch memory (not the blobs it created).</summary>
        public void Dispose()
        {
            if (_data == null) return;
            BlobOps.FreeBuilder(_data);
            _data = null;
        }
    }

    internal static unsafe class BlobOps
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int AlignOf<T>() where T : unmanaged
        {
            int a = sizeof(AlignProbe<T>) - sizeof(T);
            if (a > BlobBuilder.MaxAlignment) ThrowAlign();
            return a < 1 ? 1 : a;
        }

        public static byte* Make(in NativeAllocator alloc, byte* payload, int length, int rootSize)
        {
            if (!alloc.IsValid) throw new ArgumentException("Allocator is not valid.");
            var h = (BlobHeader*)Mem.Alloc(alloc, BlobHeader.Size + (long)length, BlobHeader.Align);
            byte* root = (byte*)h + BlobHeader.Size;
            Mem.Copy(root, payload, length);
            h->Length = length;
            h->RootSize = rootSize;
            h->Allocator = alloc;
            h->Hash = BlobHash.Compute(root, length);
            return root;
        }

        /// <summary>Validates and copies a serialized blob. Null when invalid.</summary>
        public static byte* Load(byte* data, int length, int rootSize, in NativeAllocator alloc)
        {
            if (data == null || length < BlobHeader.SerializedHeader) return null;
            if (*(uint*)data != BlobHeader.Magic || *(int*)(data + 4) != BlobHeader.FormatVersion) return null;
            int payload = *(int*)(data + 16);
            if (payload != length - BlobHeader.SerializedHeader || *(int*)(data + 20) != rootSize || rootSize > payload) return null;
            byte* body = data + BlobHeader.SerializedHeader;
            if (BlobHash.Compute(body, payload) != *(ulong*)(data + 8)) return null;
            return Make(alloc, body, payload, rootSize);
        }

        // ------------------------------------------------------------------ builder

        public static byte* Allocate(BlobBuilderData* d, int size, int align)
        {
            if (size <= 0) size = 1;
            int chunk = -1, offset = 0;
            if (size > d->ChunkSize / 2)
            {
                chunk = NewChunk(d, Mem.AlignUp(size, 16)); // big allocations get a chunk of their own
            }
            else
            {
                if (d->Current >= 0)
                {
                    BlobChunk* c = d->Chunks + d->Current;
                    offset = Mem.AlignUp(c->Used, align);
                    if (offset + size <= c->Size) chunk = d->Current;
                }
                if (chunk < 0)
                {
                    chunk = NewChunk(d, d->ChunkSize);
                    d->Current = chunk;
                    offset = 0;
                }
            }
            BlobChunk* ch = d->Chunks + chunk;
            ch->Used = offset + size;
            byte* p = ch->Ptr + offset;

            if (d->AllocCount == d->AllocCapacity)
            {
                int cap = d->AllocCapacity == 0 ? 16 : d->AllocCapacity * 2;
                d->Allocs = (BlobAlloc*)Mem.Realloc(d->Allocator, d->Allocs, (long)d->AllocCapacity * sizeof(BlobAlloc), (long)cap * sizeof(BlobAlloc), (long)d->AllocCount * sizeof(BlobAlloc));
                d->AllocCapacity = cap;
            }
            int idx = d->AllocCount++;
            d->Allocs[idx].Ptr = p;
            d->Allocs[idx].Size = size;
            d->Allocs[idx].Align = align;
            if (ch->AllocCount == ch->AllocCapacity)
            {
                int cap = ch->AllocCapacity == 0 ? 8 : ch->AllocCapacity * 2;
                ch->Allocs = (int*)Mem.Realloc(d->Allocator, ch->Allocs, (long)ch->AllocCapacity * sizeof(int), (long)cap * sizeof(int), (long)ch->AllocCount * sizeof(int));
                ch->AllocCapacity = cap;
            }
            ch->Allocs[ch->AllocCount++] = idx;
            return p;
        }

        private static int NewChunk(BlobBuilderData* d, int size)
        {
            if (d->ChunkCount == d->ChunkCapacity)
            {
                int cap = d->ChunkCapacity == 0 ? 4 : d->ChunkCapacity * 2;
                d->Chunks = (BlobChunk*)Mem.Realloc(d->Allocator, d->Chunks, (long)d->ChunkCapacity * sizeof(BlobChunk), (long)cap * sizeof(BlobChunk), (long)d->ChunkCount * sizeof(BlobChunk));
                d->ChunkOrder = (int*)Mem.Realloc(d->Allocator, d->ChunkOrder, (long)d->ChunkCapacity * sizeof(int), (long)cap * sizeof(int), (long)d->ChunkCount * sizeof(int));
                d->ChunkCapacity = cap;
            }
            int idx = d->ChunkCount++;
            BlobChunk* c = d->Chunks + idx;
            *c = default;
            c->Ptr = (byte*)Mem.AllocZeroed(d->Allocator, size, BlobBuilder.MaxAlignment);
            c->Size = size;
            // keep ChunkOrder sorted by address
            int pos = idx;
            while (pos > 0 && d->Chunks[d->ChunkOrder[pos - 1]].Ptr > c->Ptr)
            {
                d->ChunkOrder[pos] = d->ChunkOrder[pos - 1];
                pos--;
            }
            d->ChunkOrder[pos] = idx;
            return idx;
        }

        /// <summary>The allocation that holds <paramref name="field"/> (4 bytes), or -1.</summary>
        private static int FindAlloc(BlobBuilderData* d, byte* field, out int offset)
        {
            offset = 0;
            // usually the field sits in the newest allocations
            for (int i = d->AllocCount - 1, stop = Math.Max(0, d->AllocCount - 4); i >= stop; i--)
            {
                BlobAlloc* a = d->Allocs + i;
                if (field >= a->Ptr && field + 4 <= a->Ptr + a->Size) { offset = (int)(field - a->Ptr); return i; }
            }
            int lo = 0, hi = d->ChunkCount - 1, chunk = -1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1;
                BlobChunk* c = d->Chunks + d->ChunkOrder[mid];
                if (field < c->Ptr) hi = mid - 1;
                else if (field >= c->Ptr + c->Size) lo = mid + 1;
                else { chunk = d->ChunkOrder[mid]; break; }
            }
            if (chunk < 0) return -1;
            BlobChunk* ch = d->Chunks + chunk;
            lo = 0;
            hi = ch->AllocCount - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1;
                BlobAlloc* a = d->Allocs + ch->Allocs[mid];
                if (field < a->Ptr) hi = mid - 1;
                else if (field >= a->Ptr + a->Size) lo = mid + 1;
                else
                {
                    if (field + 4 > a->Ptr + a->Size) return -1;
                    offset = (int)(field - a->Ptr);
                    return ch->Allocs[mid];
                }
            }
            return -1;
        }

        public static void AddPatch(BlobBuilderData* d, byte* field, int target)
        {
            int alloc = FindAlloc(d, field, out int offset);
            if (alloc < 0 || alloc == target) ThrowOutside();
            if (d->PatchCount == d->PatchCapacity)
            {
                int cap = d->PatchCapacity == 0 ? 16 : d->PatchCapacity * 2;
                d->Patches = (BlobPatch*)Mem.Realloc(d->Allocator, d->Patches, (long)d->PatchCapacity * sizeof(BlobPatch), (long)cap * sizeof(BlobPatch), (long)d->PatchCount * sizeof(BlobPatch));
                d->PatchCapacity = cap;
            }
            BlobPatch* p = d->Patches + d->PatchCount++;
            p->Alloc = alloc;
            p->Offset = offset;
            p->Target = target;
        }

        public static byte* Finish(BlobBuilderData* d, in NativeAllocator alloc)
        {
            if (!alloc.IsValid) throw new ArgumentException("Allocator is not valid.");
            long total = 0;
            for (int i = 0; i < d->AllocCount; i++)
            {
                BlobAlloc* a = d->Allocs + i;
                total = (total + a->Align - 1) & ~(long)(a->Align - 1);
                if (total > int.MaxValue / 2) ThrowLength();
                a->Final = (int)total;
                total += a->Size;
            }
            total = (total + 15) & ~15L;
            var h = (BlobHeader*)Mem.AllocZeroed(alloc, BlobHeader.Size + total, BlobHeader.Align);
            byte* root = (byte*)h + BlobHeader.Size;
            for (int i = 0; i < d->AllocCount; i++)
                Mem.Copy(root + d->Allocs[i].Final, d->Allocs[i].Ptr, d->Allocs[i].Size);
            for (int i = 0; i < d->PatchCount; i++)
            {
                BlobPatch* p = d->Patches + i;
                int at = d->Allocs[p->Alloc].Final + p->Offset;
                *(int*)(root + at) = d->Allocs[p->Target].Final - at;
            }
            h->Length = (int)total;
            h->RootSize = d->RootSize;
            h->Allocator = alloc;
            h->Hash = BlobHash.Compute(root, total);
            return root;
        }

        public static void FreeBuilder(BlobBuilderData* d)
        {
            NativeAllocator a = d->Allocator;
            for (int i = 0; i < d->ChunkCount; i++)
            {
                BlobChunk* c = d->Chunks + i;
                Mem.Free(a, c->Ptr, c->Size, BlobBuilder.MaxAlignment);
                Mem.Free(a, c->Allocs, (long)c->AllocCapacity * sizeof(int));
            }
            Mem.Free(a, d->Chunks, (long)d->ChunkCapacity * sizeof(BlobChunk));
            Mem.Free(a, d->ChunkOrder, (long)d->ChunkCapacity * sizeof(int));
            Mem.Free(a, d->Allocs, (long)d->AllocCapacity * sizeof(BlobAlloc));
            Mem.Free(a, d->Patches, (long)d->PatchCapacity * sizeof(BlobPatch));
            Mem.Free(a, d, sizeof(BlobBuilderData));
        }

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        public static void ThrowNull() => throw new InvalidOperationException("BlobAssetReference is null.");

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        public static void ThrowInvalid() => throw new ArgumentException("The data is not a valid serialized blob of this root type (or its content hash does not match).");

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        public static void ThrowRootTwice() => throw new InvalidOperationException("BlobBuilder: ConstructRoot must be the first allocation, and only one.");

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        public static void ThrowNoRoot() => throw new InvalidOperationException("BlobBuilder: ConstructRoot was not called.");

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        public static void ThrowRootType() => throw new InvalidOperationException("BlobBuilder: the blob type does not match the root type.");

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        public static void ThrowLength() => throw new ArgumentOutOfRangeException("length", "BlobBuilder: invalid or too large length.");

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        public static void ThrowAlign() => throw new ArgumentException("BlobBuilder: element alignment above 16 bytes is not supported.");

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        public static void ThrowOutside() => throw new ArgumentException("BlobBuilder: the BlobArray / BlobPtr / BlobString field must lie in memory allocated by this builder.");
    }
}
