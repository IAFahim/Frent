using System;
using System.Runtime.CompilerServices;
using Frent.Native;
using Unity.Collections;

namespace Unity.Entities
{
    public unsafe struct BlobArray<T> where T : unmanaged
    {
        internal Frent.Native.BlobArray<T> Inner;
        public readonly int Length => Inner.Length;
        public ref T this[int index] => ref Inner[index];
        public void* GetUnsafePtr() => Inner.GetUnsafePtr();
        public Span<T> AsSpan() => new Span<T>(Inner.GetUnsafePtr(), Inner.Length);
        public T[] ToArray() => Inner.ToArray();
    }

    public unsafe struct BlobPtr<T> where T : unmanaged
    {
        internal Frent.Native.BlobPtr<T> Inner;
        public readonly bool IsValid => Inner.IsValid;
        public ref T Value => ref Inner.Value;
        public T* GetUnsafePtr() => Inner.GetUnsafePtr();
    }

    public unsafe struct BlobString
    {
        internal Frent.Native.BlobString Inner;
        public readonly int Length => Inner.Length;
        public ReadOnlySpan<byte> AsSpan() => new ReadOnlySpan<byte>(Inner.GetUnsafePtr(), Inner.Length);
        public override string ToString() => Inner.ToString();
    }

    public unsafe struct BlobAssetReference<T> : IDisposable, IEquatable<BlobAssetReference<T>> where T : unmanaged
    {
        internal Frent.Native.BlobAssetReference<T> Inner;

        internal BlobAssetReference(Frent.Native.BlobAssetReference<T> inner) => Inner = inner;

        public static BlobAssetReference<T> Null => default;
        public readonly bool IsCreated => Inner.IsCreated;
        public readonly ref T Value => ref Inner.Value;
        public readonly void* GetUnsafePtr() => Inner.IsCreated ? Unsafe.AsPointer(ref Inner.Value) : null;

        public static BlobAssetReference<T> Create(T value, Allocator allocator)
            => new BlobAssetReference<T>(Frent.Native.BlobAssetReference<T>.Create(in value, NativeAllocator.Default));

        public void Dispose() => Inner.Dispose();

        public readonly bool Equals(BlobAssetReference<T> other) => Inner.Equals(other.Inner);
        public override readonly bool Equals(object? obj) => obj is BlobAssetReference<T> o && Equals(o);
        public override readonly int GetHashCode() => Inner.GetHashCode();
        public static bool operator ==(BlobAssetReference<T> a, BlobAssetReference<T> b) => a.Equals(b);
        public static bool operator !=(BlobAssetReference<T> a, BlobAssetReference<T> b) => !a.Equals(b);
    }

    public unsafe struct BlobBuilderArray<T> where T : unmanaged
    {
        internal Frent.Native.BlobBuilderArray<T> Inner;
        internal BlobBuilderArray(Frent.Native.BlobBuilderArray<T> inner) => Inner = inner;
        public readonly int Length => Inner.Length;
        public readonly ref T this[int index] => ref Inner[index];
        public readonly void* GetUnsafePtr() => Inner.GetUnsafePtr();
    }

    public unsafe struct BlobBuilder : IDisposable
    {
        internal Frent.Native.BlobBuilder Inner;

        public BlobBuilder(Allocator allocator, int chunkSize = 65536)
            => Inner = new Frent.Native.BlobBuilder(NativeAllocator.Default, chunkSize);

        public ref T ConstructRoot<T>() where T : unmanaged => ref Inner.ConstructRoot<T>();

        public BlobBuilderArray<T> Allocate<T>(ref BlobArray<T> ptr, int length) where T : unmanaged
            => new BlobBuilderArray<T>(Inner.Allocate(ref ptr.Inner, length));

        public BlobBuilderArray<T> Construct<T>(ref BlobArray<T> ptr, T[] values) where T : unmanaged
            => new BlobBuilderArray<T>(Inner.Construct(ref ptr.Inner, values));

        public ref T Allocate<T>(ref BlobPtr<T> ptr) where T : unmanaged
            => ref Inner.Allocate(ref ptr.Inner);

        public void AllocateString(ref BlobString str, string value)
            => Inner.AllocateString(ref str.Inner, value);

        public BlobAssetReference<T> CreateBlobAssetReference<T>(Allocator allocator) where T : unmanaged
            => new BlobAssetReference<T>(Inner.CreateBlobAssetReference<T>(NativeAllocator.Default));

        public void Dispose() => Inner.Dispose();
    }
}
