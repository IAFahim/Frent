using System;

namespace Frent.Native
{
    internal unsafe struct BlobSetData
    {
        public NativeAllocator Allocator;
        public byte** Roots;
        public int Count;
        public int Capacity;
        public ulong* MapKeys;        // content hash; open addressing, equal keys allowed (collisions are checked by content)
        public int* MapValues;        // index into Roots + 1; 0 = empty slot
        public int MapCapacity;       // power of two
    }

    /// <summary>
    /// Owner of the blob assets that <see cref="WorldSerializer"/> loaded: every <see cref="BlobAssetReference{T}"/> inside
    /// the loaded components points into a blob held here, and <see cref="Dispose"/> frees them all. Dispose it after the
    /// last entity that refers to its blobs is destroyed (typically right after disposing the world). The world does not
    /// own loaded blobs. Pass the same set to later loads through <see cref="WorldReadOptions.Blobs"/> and blobs with equal
    /// contents are shared instead of loaded again. A blittable handle (one pointer); copies share the set.
    /// </summary>
    public unsafe struct LoadedBlobAssets : IDisposable
    {
        internal BlobSetData* _data;

        /// <summary>Creates an empty set whose blobs (and bookkeeping) come from <paramref name="allocator"/>.</summary>
        public static LoadedBlobAssets Create(NativeAllocator allocator)
        {
            if (!allocator.IsValid) throw new ArgumentException("Allocator is not valid.", nameof(allocator));
            var d = (BlobSetData*)Mem.AllocZeroed(allocator, sizeof(BlobSetData));
            d->Allocator = allocator;
            return new LoadedBlobAssets { _data = d };
        }

        /// <summary>True until <see cref="Dispose"/>.</summary>
        public readonly bool IsCreated => _data != null;

        /// <summary>Number of distinct blobs held.</summary>
        public readonly int Count => _data == null ? 0 : _data->Count;

        /// <summary>The blob at <paramref name="index"/> viewed with root type <typeparamref name="T"/> (the caller knows the type).</summary>
        public readonly BlobAssetReference<T> Get<T>(int index) where T : unmanaged
        {
            if (_data == null || (uint)index >= (uint)_data->Count) throw new ArgumentOutOfRangeException(nameof(index), "Blob index out of range.");
            return new BlobAssetReference<T>(_data->Roots[index]);
        }

        /// <summary>Frees every blob of the set and the set itself. References to them dangle afterwards.</summary>
        public void Dispose()
        {
            if (_data == null) return;
            BlobSetData* d = _data;
            NativeAllocator a = d->Allocator;
            for (int i = 0; i < d->Count; i++)
                new BlobAssetReference<byte>(d->Roots[i]).Dispose();
            Mem.Free(a, d->Roots, (long)d->Capacity * sizeof(void*));
            Mem.Free(a, d->MapKeys, (long)d->MapCapacity * sizeof(ulong));
            Mem.Free(a, d->MapValues, (long)d->MapCapacity * sizeof(int));
            Mem.Free(a, d, sizeof(BlobSetData));
            _data = null;
        }

        /// <summary>A blob of the set with this content hash and these bytes, or null.</summary>
        internal readonly byte* Find(ulong hash, byte* payload, int length)
        {
            BlobSetData* d = _data;
            if (d->MapCapacity == 0) return null;
            int mask = d->MapCapacity - 1;
            for (int i = Slot(hash, mask); d->MapValues[i] != 0; i = (i + 1) & mask)
            {
                if (d->MapKeys[i] != hash) continue;
                byte* root = d->Roots[d->MapValues[i] - 1];
                var h = (BlobHeader*)(root - BlobHeader.Size);
                if (h->Length == length && new ReadOnlySpan<byte>(root, length).SequenceEqual(new ReadOnlySpan<byte>(payload, length)))
                    return root;
            }
            return null;
        }

        /// <summary>Copies a payload into a new blob of the set (allocated with the set's allocator).</summary>
        internal readonly byte* Add(byte* payload, int length, int rootSize)
        {
            BlobSetData* d = _data;
            byte* root = BlobOps.Make(d->Allocator, payload, length, rootSize);
            if (d->Count == d->Capacity)
            {
                int cap = d->Capacity == 0 ? 16 : d->Capacity * 2;
                d->Roots = (byte**)Mem.Realloc(d->Allocator, d->Roots, (long)d->Capacity * sizeof(void*), (long)cap * sizeof(void*), (long)d->Count * sizeof(void*));
                d->Capacity = cap;
            }
            d->Roots[d->Count++] = root;
            if (d->Count * 2 > d->MapCapacity) Rehash(d);
            else Insert(d, ((BlobHeader*)(root - BlobHeader.Size))->Hash, d->Count);
            return root;
        }

        private static int Slot(ulong hash, int mask) => (int)((hash ^ (hash >> 29)) & (uint)mask);

        private static void Insert(BlobSetData* d, ulong hash, int value)
        {
            int mask = d->MapCapacity - 1;
            int i = Slot(hash, mask);
            while (d->MapValues[i] != 0) i = (i + 1) & mask;
            d->MapKeys[i] = hash;
            d->MapValues[i] = value;
        }

        private static void Rehash(BlobSetData* d)
        {
            Mem.Free(d->Allocator, d->MapKeys, (long)d->MapCapacity * sizeof(ulong));
            Mem.Free(d->Allocator, d->MapValues, (long)d->MapCapacity * sizeof(int));
            int cap = d->MapCapacity == 0 ? 32 : d->MapCapacity * 2;
            while (cap < d->Count * 2) cap *= 2;
            d->MapCapacity = cap;
            d->MapKeys = (ulong*)Mem.AllocZeroed(d->Allocator, (long)cap * sizeof(ulong));
            d->MapValues = (int*)Mem.AllocZeroed(d->Allocator, (long)cap * sizeof(int));
            for (int i = 0; i < d->Count; i++)
                Insert(d, ((BlobHeader*)(d->Roots[i] - BlobHeader.Size))->Hash, i + 1);
        }
    }
}
