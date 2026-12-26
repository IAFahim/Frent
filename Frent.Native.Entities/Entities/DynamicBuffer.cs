using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Unity.Collections;

namespace Unity.Entities
{
    public unsafe struct DynamicBuffer<T> : IQueryTypeParameter, IEnumerable<T> where T : unmanaged
    {
        internal Frent.Native.DynamicBuffer<T> Inner;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal DynamicBuffer(Frent.Native.DynamicBuffer<T> inner) => Inner = inner;

        public readonly bool IsCreated => Inner.IsCreated;
        public readonly bool IsEmpty => Inner.Length == 0;
        public readonly int Length
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => Inner.Length;
            set => Inner.ResizeUninitialized(value);
        }
        public readonly int Capacity
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => Inner.Capacity;
            set => Inner.EnsureCapacity(value);
        }

        public readonly T this[int index]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => Inner[index];
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            set => Inner[index] = value;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly ref T ElementAt(int index) => ref Inner[index];

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly int Add(T elem) => Inner.Add(in elem);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly int Add(in T elem) => Inner.Add(in elem);

        public readonly void AddRange(NativeArray<T> array) => Inner.AddRange((T*)array._buffer, array._length);

        public readonly void AddRange(ReadOnlySpan<T> span)
        {
            fixed (T* p = span) Inner.AddRange(p, span.Length);
        }

        public readonly void Insert(int index, T elem) => Inner.Insert(index, in elem);
        public readonly void RemoveAt(int index) => Inner.RemoveAt(index);
        public readonly void RemoveAtSwapBack(int index) => Inner.RemoveAtSwapBack(index);
        public readonly void RemoveRange(int index, int count) => Inner.RemoveRange(index, count);
        public readonly void Clear() => Inner.Clear();
        public readonly void EnsureCapacity(int capacity) => Inner.EnsureCapacity(capacity);
        public readonly void ResizeUninitialized(int length) => Inner.ResizeUninitialized(length);
        public readonly void Resize(int length, NativeArrayOptions options)
        {
            if (options == NativeArrayOptions.ClearMemory) Inner.Resize(length);
            else Inner.ResizeUninitialized(length);
        }
        public readonly void TrimExcess() => Inner.TrimExcess();
        public readonly void CopyFrom(DynamicBuffer<T> other) => Inner.CopyFrom(other.Inner);

        public readonly void CopyFrom(T[] array)
        {
            Inner.ResizeUninitialized(array.Length);
            if (array.Length > 0)
            {
                fixed (T* src = array)
                    Buffer.MemoryCopy(src, Inner.AsPointer(), (long)array.Length * sizeof(T), (long)array.Length * sizeof(T));
            }
        }

        public readonly void CopyFrom(NativeArray<T> array)
        {
            Inner.ResizeUninitialized(array.Length);
            if (array.Length > 0)
                Buffer.MemoryCopy(array._buffer, Inner.AsPointer(), (long)array.Length * sizeof(T), (long)array.Length * sizeof(T));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly void* GetUnsafePtr() => Inner.AsPointer();

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly void* GetUnsafeReadOnlyPtr() => Inner.AsPointer();

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly NativeArray<T> AsNativeArray() => new NativeArray<T>(Inner.AsPointer(), Inner.Length, Allocator.None);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly Span<T> AsSpan() => new Span<T>(Inner.AsPointer(), Inner.Length);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly ReadOnlySpan<T> AsReadOnlySpan() => new ReadOnlySpan<T>(Inner.AsPointer(), Inner.Length);

        public readonly NativeArray<T> ToNativeArray(Allocator allocator)
        {
            var arr = new NativeArray<T>(Inner.Length, allocator, NativeArrayOptions.UninitializedMemory);
            if (Inner.Length > 0)
                Buffer.MemoryCopy(Inner.AsPointer(), arr._buffer, (long)Inner.Length * sizeof(T), (long)Inner.Length * sizeof(T));
            return arr;
        }

        public readonly DynamicBuffer<U> Reinterpret<U>() where U : unmanaged
        {
            var raw = Unsafe.As<Frent.Native.DynamicBuffer<T>, Frent.Native.DynamicBuffer<U>>(ref Unsafe.AsRef(in Inner));
            return new DynamicBuffer<U>(raw);
        }

        public readonly Enumerator GetEnumerator() => new Enumerator(Inner.AsPointer(), Inner.Length);
        readonly IEnumerator<T> IEnumerable<T>.GetEnumerator() => GetEnumerator();
        readonly IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public struct Enumerator : IEnumerator<T>
        {
            private readonly T* _ptr;
            private readonly int _length;
            private int _index;

            internal Enumerator(T* ptr, int length)
            {
                _ptr = ptr;
                _length = length;
                _index = -1;
            }

            public bool MoveNext() => ++_index < _length;
            public void Reset() => _index = -1;
            public readonly T Current => _ptr[_index];
            readonly object IEnumerator.Current => Current;
            public void Dispose() { }
        }
    }

    public readonly unsafe struct BufferAccessor<T> where T : unmanaged
    {
        private readonly byte* _basePtr;
        private readonly Frent.Native.WorldData* _world;
        private readonly int _stride;
        public readonly int Length;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal BufferAccessor(byte* basePtr, Frent.Native.WorldData* world, int stride, int length)
        {
            _basePtr = basePtr;
            _world = world;
            _stride = stride;
            Length = length;
        }

        public bool IsCreated => _basePtr != null;

        public DynamicBuffer<T> this[int index]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                var header = (Frent.Native.BufferHeader*)(_basePtr + (long)index * _stride);
                return new DynamicBuffer<T>(new Frent.Native.DynamicBuffer<T>(header, _world, _stride));
            }
        }
    }
}
