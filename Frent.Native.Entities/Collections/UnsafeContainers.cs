using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using Unity.Jobs;

namespace Unity.Collections.LowLevel.Unsafe
{
    public unsafe struct UnsafeList<T> : IDisposable, IEnumerable<T> where T : unmanaged
    {
        public T* Ptr;
        public int m_length;
        public int m_capacity;
        public Allocator Manager;
        private int padding;

        public UnsafeList(int initialCapacity, Allocator allocator, NativeArrayOptions options = NativeArrayOptions.UninitializedMemory)
        {
            Ptr = null;
            m_length = 0;
            m_capacity = 0;
            Manager = allocator;
            padding = 0;
            if (initialCapacity > 0)
            {
                Ptr = (T*)UnsafeUtility.Malloc((long)initialCapacity * sizeof(T), UnsafeUtility.AlignOf<T>(), allocator);
                m_capacity = initialCapacity;
                if (options == NativeArrayOptions.ClearMemory)
                    UnsafeUtility.MemClear(Ptr, (long)initialCapacity * sizeof(T));
            }
        }

        public UnsafeList(T* ptr, int length)
        {
            Ptr = ptr;
            m_length = length;
            m_capacity = length;
            Manager = Allocator.None;
            padding = 0;
        }

        public static UnsafeList<T>* Create(int initialCapacity, Allocator allocator, NativeArrayOptions options = NativeArrayOptions.UninitializedMemory)
        {
            var list = (UnsafeList<T>*)UnsafeUtility.Malloc(sizeof(UnsafeList<T>), 16, allocator);
            *list = new UnsafeList<T>(initialCapacity, allocator, options);
            return list;
        }

        public static void Destroy(UnsafeList<T>* listData)
        {
            if (listData == null) return;
            Allocator a = listData->Manager;
            listData->Dispose();
            UnsafeUtility.Free(listData, a);
        }

        public readonly bool IsCreated => Ptr != null;
        public readonly bool IsEmpty => m_length == 0;
        public int Length { readonly get => m_length; set => Resize(value, NativeArrayOptions.UninitializedMemory); }
        public int Capacity { readonly get => m_capacity; set => SetCapacity(value); }

        public readonly T this[int index]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => Ptr[index];
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            set => Ptr[index] = value;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly ref T ElementAt(int index) => ref Ptr[index];

        public void Add(in T value)
        {
            if (m_length == m_capacity) SetCapacity(m_capacity == 0 ? 4 : m_capacity * 2);
            Ptr[m_length++] = value;
        }

        public void AddNoResize(T value) => Ptr[m_length++] = value;

        public void AddRange(void* ptr, int count)
        {
            if (count <= 0) return;
            if (m_length + count > m_capacity)
            {
                int next = m_capacity == 0 ? 4 : m_capacity;
                while (next < m_length + count) next *= 2;
                SetCapacity(next);
            }
            UnsafeUtility.MemCpy(Ptr + m_length, ptr, (long)count * sizeof(T));
            m_length += count;
        }

        public void AddRange(UnsafeList<T> list) => AddRange(list.Ptr, list.m_length);

        public void RemoveRange(int index, int count)
        {
            if (count <= 0) return;
            int tail = m_length - (index + count);
            if (tail > 0) UnsafeUtility.MemMove(Ptr + index, Ptr + index + count, (long)tail * sizeof(T));
            m_length -= count;
        }

        public void RemoveAt(int index)
        {
            int tail = m_length - index - 1;
            if (tail > 0) UnsafeUtility.MemMove(Ptr + index, Ptr + index + 1, (long)tail * sizeof(T));
            m_length--;
        }

        public void RemoveAtSwapBack(int index)
        {
            int last = --m_length;
            if (index < last) Ptr[index] = Ptr[last];
        }

        public void Clear() => m_length = 0;

        public void SetCapacity(int capacity)
        {
            if (capacity == m_capacity) return;
            if (capacity < m_length) capacity = m_length;
            if (capacity == 0)
            {
                if (Ptr != null && Manager > Allocator.None) UnsafeUtility.Free(Ptr, Manager);
                Ptr = null;
                m_capacity = 0;
                return;
            }
            T* next = (T*)UnsafeUtility.Malloc((long)capacity * sizeof(T), UnsafeUtility.AlignOf<T>(), Manager);
            if (Ptr != null && m_length > 0)
                UnsafeUtility.MemCpy(next, Ptr, (long)m_length * sizeof(T));
            if (Ptr != null && Manager > Allocator.None) UnsafeUtility.Free(Ptr, Manager);
            Ptr = next;
            m_capacity = capacity;
        }

        public void Resize(int length, NativeArrayOptions options = NativeArrayOptions.UninitializedMemory)
        {
            int old = m_length;
            if (length > m_capacity)
            {
                int next = m_capacity == 0 ? 4 : m_capacity;
                while (next < length) next *= 2;
                SetCapacity(next);
            }
            if (options == NativeArrayOptions.ClearMemory && length > old)
                UnsafeUtility.MemClear(Ptr + old, (long)(length - old) * sizeof(T));
            m_length = length;
        }

        public readonly ParallelWriter AsParallelWriter() => new ParallelWriter(Ptr, (int*)System.Runtime.CompilerServices.Unsafe.AsPointer(ref System.Runtime.CompilerServices.Unsafe.AsRef(in m_length)));
        public readonly ParallelReader AsParallelReader() => new ParallelReader(Ptr, m_length);

        public void Dispose()
        {
            if (Ptr != null && Manager > Allocator.None) UnsafeUtility.Free(Ptr, Manager);
            Ptr = null;
            m_length = 0;
            m_capacity = 0;
            padding = 0;
            _ = padding;
        }

        public JobHandle Dispose(JobHandle inputDeps)
        {
            if (Ptr == null || Manager <= Allocator.None) return inputDeps;
            void* p = Ptr; Allocator a = Manager;
            Ptr = null; m_length = 0; m_capacity = 0;
            return new DeferredFreeJob { Ptr = p, Allocator = a }.Schedule(inputDeps);
        }

        public readonly Enumerator GetEnumerator() => new Enumerator(Ptr, m_length);
        readonly IEnumerator<T> IEnumerable<T>.GetEnumerator() => GetEnumerator();
        readonly IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public struct Enumerator : IEnumerator<T>
        {
            private readonly T* _ptr;
            private readonly int _length;
            private int _index;
            internal Enumerator(T* ptr, int length) { _ptr = ptr; _length = length; _index = -1; }
            public bool MoveNext() => ++_index < _length;
            public void Reset() => _index = -1;
            public readonly T Current => _ptr[_index];
            readonly object IEnumerator.Current => Current;
            public void Dispose() { }
        }

        public readonly struct ParallelWriter
        {
            public readonly T* Ptr;
            public readonly int* LengthPtr;
            internal ParallelWriter(T* ptr, int* lengthPtr) { Ptr = ptr; LengthPtr = lengthPtr; }
            public void AddNoResize(T value)
            {
                int idx = Interlocked.Increment(ref *LengthPtr) - 1;
                Ptr[idx] = value;
            }
        }

        public readonly struct ParallelReader
        {
            public readonly T* Ptr;
            public readonly int Length;
            internal ParallelReader(T* ptr, int length) { Ptr = ptr; Length = length; }
            public T this[int index] => Ptr[index];
        }
    }

    public unsafe struct UnsafeHashMap<TKey, TValue> : IDisposable
        where TKey : unmanaged, IEquatable<TKey>
        where TValue : unmanaged
    {
        private NativeHashMap<TKey, TValue> _inner;
        public UnsafeHashMap(int initialCapacity, Allocator allocator) => _inner = new NativeHashMap<TKey, TValue>(initialCapacity, allocator);
        public readonly bool IsCreated => _inner.IsCreated;
        public readonly int Count => _inner.Count;
        public readonly bool IsEmpty => _inner.IsEmpty;
        public readonly TValue this[TKey key] { get => _inner[key]; set => _inner[key] = value; }
        public readonly bool TryAdd(TKey key, TValue item) => _inner.TryAdd(key, item);
        public readonly void Add(TKey key, TValue item) => _inner.Add(key, item);
        public readonly bool ContainsKey(TKey key) => _inner.ContainsKey(key);
        public readonly bool TryGetValue(TKey key, out TValue item) => _inner.TryGetValue(key, out item);
        public readonly bool Remove(TKey key) => _inner.Remove(key);
        public readonly void Clear() => _inner.Clear();
        public void Dispose() => _inner.Dispose();
    }

    public unsafe struct UnsafeParallelHashMap<TKey, TValue> : IDisposable
        where TKey : unmanaged, IEquatable<TKey>
        where TValue : unmanaged
    {
        private NativeParallelHashMap<TKey, TValue> _inner;
        public UnsafeParallelHashMap(int initialCapacity, Allocator allocator) => _inner = new NativeParallelHashMap<TKey, TValue>(initialCapacity, allocator);
        public readonly bool IsCreated => _inner.IsCreated;
        public readonly int Count() => _inner.Count();
        public readonly bool TryAdd(TKey key, TValue value) => _inner.TryAdd(key, value);
        public readonly bool TryGetValue(TKey key, out TValue value) => _inner.TryGetValue(key, out value);
        public readonly void Clear() => _inner.Clear();
        public readonly NativeParallelHashMap<TKey, TValue>.ParallelWriter AsParallelWriter() => _inner.AsParallelWriter();
        public readonly NativeParallelHashMap<TKey, TValue>.ReadOnly AsReadOnly() => _inner.AsReadOnly();
        public void Dispose() => _inner.Dispose();
    }

    public unsafe struct UnsafeHashSet<T> : IDisposable where T : unmanaged, IEquatable<T>
    {
        private NativeHashSet<T> _inner;
        public UnsafeHashSet(int initialCapacity, Allocator allocator) => _inner = new NativeHashSet<T>(initialCapacity, allocator);
        public readonly bool IsCreated => _inner.IsCreated;
        public readonly int Count => _inner.Count;
        public readonly bool IsEmpty => _inner.IsEmpty;
        public readonly bool Add(T item) => _inner.Add(item);
        public readonly bool Contains(T item) => _inner.Contains(item);
        public readonly bool Remove(T item) => _inner.Remove(item);
        public readonly void Clear() => _inner.Clear();
        public void Dispose() => _inner.Dispose();
    }

    public unsafe struct UnsafePtrList<T> : IDisposable where T : unmanaged
    {
        private UnsafeList<IntPtr> _inner;
        public UnsafePtrList(int initialCapacity, Allocator allocator) => _inner = new UnsafeList<IntPtr>(initialCapacity, allocator);
        public readonly bool IsCreated => _inner.IsCreated;
        public readonly int Length => _inner.Length;
        public readonly bool IsEmpty => _inner.IsEmpty;
        public readonly T* this[int index] { get => (T*)_inner[index]; set => _inner[index] = (IntPtr)value; }
        public void Add(T* value) => _inner.Add((IntPtr)value);
        public void Clear() => _inner.Clear();
        public void Dispose() => _inner.Dispose();
    }

    public unsafe struct UnsafeBitArray : IDisposable
    {
        private NativeBitArray _inner;
        public UnsafeBitArray(int numBits, Allocator allocator, NativeArrayOptions options = NativeArrayOptions.ClearMemory) => _inner = new NativeBitArray(numBits, allocator, options);
        public readonly bool IsCreated => _inner.IsCreated;
        public readonly int Length => _inner.Length;
        public readonly void Clear() => _inner.Clear();
        public readonly bool IsSet(int pos) => _inner.IsSet(pos);
        public readonly void Set(int pos, bool value) => _inner.Set(pos, value);
        public void Dispose() => _inner.Dispose();
    }
}
