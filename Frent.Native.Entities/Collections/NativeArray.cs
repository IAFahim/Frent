using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;

namespace Unity.Collections
{
    public unsafe struct NativeArray<T> : IDisposable, IEnumerable<T> where T : struct
    {
        internal void* _buffer;
        internal int _length;
        internal Allocator _allocator;

        public NativeArray(int length, Allocator allocator, NativeArrayOptions options = NativeArrayOptions.ClearMemory)
        {
            if (length < 0) throw new ArgumentOutOfRangeException(nameof(length));
            _length = length;
            _allocator = allocator;
            long bytes = (long)length * Unsafe.SizeOf<T>();
            _buffer = bytes == 0 ? null : UnsafeUtility.MallocArray(bytes, 16, allocator);
            if (_buffer != null && options == NativeArrayOptions.ClearMemory)
                UnsafeUtility.MemClear(_buffer, bytes);
        }

        public NativeArray(T[] array, Allocator allocator) : this(array.Length, allocator, NativeArrayOptions.UninitializedMemory)
        {
            if (array.Length > 0)
            {
                fixed (byte* src = &Unsafe.As<T, byte>(ref array[0]))
                    UnsafeUtility.MemCpy(_buffer, src, (long)array.Length * Unsafe.SizeOf<T>());
            }
        }

        public NativeArray(NativeArray<T> array, Allocator allocator) : this(array._length, allocator, NativeArrayOptions.UninitializedMemory)
        {
            if (array._length > 0)
                UnsafeUtility.MemCpy(_buffer, array._buffer, (long)array._length * Unsafe.SizeOf<T>());
        }

        internal NativeArray(void* buffer, int length, Allocator allocator)
        {
            _buffer = buffer;
            _length = length;
            _allocator = allocator;
        }

        public readonly int Length => _length;
        public readonly bool IsCreated => _buffer != null || (_length == 0 && _allocator != Allocator.Invalid);

        public readonly T this[int index]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => UnsafeUtility.ReadArrayElement<T>(_buffer, index);
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            set => UnsafeUtility.WriteArrayElement(_buffer, index, value);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly Span<T> AsSpan() => new Span<T>(_buffer, _length);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly ReadOnlySpan<T> AsReadOnlySpan() => new ReadOnlySpan<T>(_buffer, _length);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly NativeArray<U> Reinterpret<U>() where U : struct
        {
            long bytes = (long)_length * Unsafe.SizeOf<T>();
            return new NativeArray<U>(_buffer, (int)(bytes / Unsafe.SizeOf<U>()), Allocator.None);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly NativeArray<U> Reinterpret<U>(int expectedTypeSize) where U : struct
            => Reinterpret<U>();

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly NativeArray<T> GetSubArray(int start, int length)
            => new NativeArray<T>((byte*)_buffer + (long)start * Unsafe.SizeOf<T>(), length, Allocator.None);

        public readonly void CopyFrom(T[] array)
        {
            if (array.Length > 0)
            {
                fixed (byte* src = &Unsafe.As<T, byte>(ref array[0]))
                    UnsafeUtility.MemCpy(_buffer, src, (long)array.Length * Unsafe.SizeOf<T>());
            }
        }

        public readonly void CopyFrom(NativeArray<T> array)
        {
            if (array._length > 0)
                UnsafeUtility.MemCpy(_buffer, array._buffer, (long)array._length * Unsafe.SizeOf<T>());
        }

        public readonly void CopyTo(T[] array)
        {
            if (_length > 0)
            {
                fixed (byte* dst = &Unsafe.As<T, byte>(ref array[0]))
                    UnsafeUtility.MemCpy(dst, _buffer, (long)_length * Unsafe.SizeOf<T>());
            }
        }

        public readonly T[] ToArray()
        {
            var arr = new T[_length];
            CopyTo(arr);
            return arr;
        }

        public readonly ReadOnly AsReadOnly() => new ReadOnly(_buffer, _length);

        public void Dispose()
        {
            if (_allocator > Allocator.None && _buffer != null)
                UnsafeUtility.Free(_buffer, _allocator);
            _buffer = null;
            _length = 0;
            _allocator = Allocator.Invalid;
        }

        public JobHandle Dispose(JobHandle inputDeps)
        {
            if (_allocator <= Allocator.None || _buffer == null)
            {
                _buffer = null;
                _length = 0;
                _allocator = Allocator.Invalid;
                return inputDeps;
            }
            if (inputDeps.IsCompleted)
            {
                Dispose();
                return inputDeps;
            }
            void* buf = _buffer;
            Allocator alloc = _allocator;
            if (alloc == Allocator.Temp) UnsafeUtility.DetachArrayTemp(buf);
            _buffer = null;
            _length = 0;
            _allocator = Allocator.Invalid;
            return new DisposeBufferJob { Buffer = buf, Allocator = alloc }.Schedule(inputDeps);
        }

        private struct DisposeBufferJob : IJob
        {
            public void* Buffer;
            public Allocator Allocator;
            public void Execute() => UnsafeUtility.Free(Buffer, Allocator);
        }

        public readonly Enumerator GetEnumerator() => new Enumerator(this);
        readonly IEnumerator<T> IEnumerable<T>.GetEnumerator() => GetEnumerator();
        readonly IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public struct Enumerator : IEnumerator<T>
        {
            private readonly NativeArray<T> _array;
            private int _index;

            public Enumerator(NativeArray<T> array)
            {
                _array = array;
                _index = -1;
            }

            public bool MoveNext() => ++_index < _array._length;
            public void Reset() => _index = -1;
            public readonly T Current => _array[_index];
            readonly object IEnumerator.Current => Current;
            public void Dispose() { }
        }

        public readonly struct ReadOnly : IEnumerable<T>
        {
            internal readonly void* _buffer;
            internal readonly int _length;

            internal ReadOnly(void* buffer, int length)
            {
                _buffer = buffer;
                _length = length;
            }

            public int Length => _length;
            public bool IsCreated => _buffer != null;

            public T this[int index]
            {
                [MethodImpl(MethodImplOptions.AggressiveInlining)]
                get => UnsafeUtility.ReadArrayElement<T>(_buffer, index);
            }

            public ReadOnlySpan<T> AsReadOnlySpan() => new ReadOnlySpan<T>(_buffer, _length);
            public T[] ToArray() => new NativeArray<T>(_buffer, _length, Allocator.None).ToArray();
            public Enumerator GetEnumerator() => new Enumerator(new NativeArray<T>(_buffer, _length, Allocator.None));
            IEnumerator<T> IEnumerable<T>.GetEnumerator() => GetEnumerator();
            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }
    }

    public unsafe struct NativeSlice<T> where T : struct
    {
        internal byte* _buffer;
        internal int _stride;
        internal int _length;

        public NativeSlice(NativeArray<T> array) : this(array, 0, array.Length) { }

        public NativeSlice(NativeArray<T> array, int start, int length)
        {
            _stride = Unsafe.SizeOf<T>();
            _buffer = (byte*)array._buffer + (long)start * _stride;
            _length = length;
        }

        public readonly int Length => _length;
        public readonly int Stride => _stride;

        public readonly T this[int index]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => Unsafe.ReadUnaligned<T>(_buffer + (long)index * _stride);
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            set => Unsafe.WriteUnaligned(_buffer + (long)index * _stride, value);
        }
    }
}

namespace Unity.Collections.LowLevel.Unsafe
{
    public static unsafe class NativeArrayUnsafeUtility
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void* GetUnsafePtr<T>(this NativeArray<T> nativeArray) where T : struct
            => nativeArray._buffer;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void* GetUnsafeReadOnlyPtr<T>(this NativeArray<T> nativeArray) where T : struct
            => nativeArray._buffer;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void* GetUnsafeReadOnlyPtr<T>(this NativeArray<T>.ReadOnly nativeArray) where T : struct
            => nativeArray._buffer;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void* GetUnsafeBufferPointerWithoutChecks<T>(NativeArray<T> nativeArray) where T : struct
            => nativeArray._buffer;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static NativeArray<T> ConvertExistingDataToNativeArray<T>(void* dataPointer, int length, Allocator allocator) where T : struct
            => new NativeArray<T>(dataPointer, length, allocator);
    }
}
