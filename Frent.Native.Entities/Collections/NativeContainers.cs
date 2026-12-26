using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;

namespace Unity.Collections
{
    public interface IIndexable<T> where T : struct
    {
        int Length { get; set; }
        ref T ElementAt(int index);
    }

    public interface INativeList<T> : IIndexable<T> where T : struct
    {
        int Capacity { get; set; }
        bool IsEmpty { get; }
        T this[int index] { get; set; }
        void Clear();
    }

    public unsafe struct NativeList<T> : IDisposable, INativeList<T> where T : unmanaged
    {
        internal struct Header
        {
            public T* Ptr;
            public int Length;
            public int Capacity;
            public Allocator Allocator;
        }

        internal Header* _data;

        public NativeList(Allocator allocator) : this(4, allocator) { }

        public NativeList(int initialCapacity, Allocator allocator)
        {
            if (initialCapacity < 0) throw new ArgumentOutOfRangeException(nameof(initialCapacity));
            _data = (Header*)UnsafeUtility.Malloc(sizeof(Header), 16, allocator);
            _data->Capacity = initialCapacity < 4 ? 4 : initialCapacity;
            _data->Length = 0;
            _data->Allocator = allocator;
            _data->Ptr = (T*)UnsafeUtility.Malloc((long)_data->Capacity * sizeof(T), 16, allocator);
        }

        public readonly bool IsCreated => _data != null;
        public readonly bool IsEmpty => _data == null || _data->Length == 0;

        public readonly int Length
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => _data->Length;
            set => ResizeUninitialized(value);
        }

        public readonly int Capacity
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => _data->Capacity;
            set => EnsureCapacity(value);
        }

        public readonly T this[int index]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => _data->Ptr[index];
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            set => _data->Ptr[index] = value;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly ref T ElementAt(int index) => ref _data->Ptr[index];

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly void Add(in T value)
        {
            Header* d = _data;
            if (d->Length == d->Capacity) EnsureCapacity(d->Capacity * 2);
            d->Ptr[d->Length++] = value;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly void AddNoResize(T value)
        {
            Header* d = _data;
            d->Ptr[d->Length++] = value;
        }

        public readonly void AddRange(void* ptr, int count)
        {
            if (count <= 0) return;
            Header* d = _data;
            EnsureCapacity(d->Length + count);
            UnsafeUtility.MemCpy(d->Ptr + d->Length, ptr, (long)count * sizeof(T));
            d->Length += count;
        }

        public readonly void AddRange(NativeArray<T> array) => AddRange(array._buffer, array._length);

        public readonly void RemoveAt(int index)
        {
            Header* d = _data;
            int tail = d->Length - index - 1;
            if (tail > 0) UnsafeUtility.MemMove(d->Ptr + index, d->Ptr + index + 1, (long)tail * sizeof(T));
            d->Length--;
        }

        public readonly void RemoveAtSwapBack(int index)
        {
            Header* d = _data;
            int last = --d->Length;
            if (index < last) d->Ptr[index] = d->Ptr[last];
        }

        public readonly void Clear() => _data->Length = 0;

        public readonly void EnsureCapacity(int minCapacity)
        {
            Header* d = _data;
            if (minCapacity <= d->Capacity) return;
            int next = d->Capacity == 0 ? 4 : d->Capacity;
            while (next < minCapacity) next *= 2;
            T* mem = (T*)UnsafeUtility.Malloc((long)next * sizeof(T), 16, d->Allocator);
            if (d->Length > 0) UnsafeUtility.MemCpy(mem, d->Ptr, (long)d->Length * sizeof(T));
            UnsafeUtility.Free(d->Ptr, d->Allocator);
            d->Ptr = mem;
            d->Capacity = next;
        }

        public readonly void ResizeUninitialized(int length)
        {
            EnsureCapacity(length);
            _data->Length = length;
        }

        public readonly void Resize(int length, NativeArrayOptions options)
        {
            Header* d = _data;
            int old = d->Length;
            EnsureCapacity(length);
            if (options == NativeArrayOptions.ClearMemory && length > old)
                UnsafeUtility.MemClear(d->Ptr + old, (long)(length - old) * sizeof(T));
            d->Length = length;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly NativeArray<T> AsArray() => new NativeArray<T>(_data->Ptr, _data->Length, Allocator.None);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly NativeArray<T> AsDeferredJobArray() => new NativeArray<T>(_data->Ptr, _data->Length, Allocator.None);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly T* GetUnsafePtr() => _data->Ptr;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly T* GetUnsafeReadOnlyPtr() => _data->Ptr;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly ParallelWriter AsParallelWriter() => new ParallelWriter(_data);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly NativeArray<T>.Enumerator GetEnumerator() => AsArray().GetEnumerator();

        public readonly void InsertRange(int index, int count)
        {
            if (count <= 0) return;
            Header* d = _data;
            EnsureCapacity(d->Length + count);
            int tail = d->Length - index;
            if (tail > 0) UnsafeUtility.MemMove(d->Ptr + index + count, d->Ptr + index, (long)tail * sizeof(T));
            d->Length += count;
        }

        public void Dispose()
        {
            if (_data == null) return;
            Allocator a = _data->Allocator;
            if (_data->Ptr != null) UnsafeUtility.Free(_data->Ptr, a);
            UnsafeUtility.Free(_data, a);
            _data = null;
        }

        public JobHandle Dispose(JobHandle inputDeps)
        {
            if (_data == null) return inputDeps;
            Header* d = _data;
            _data = null;
            return new DisposeListJob { Data = d }.Schedule(inputDeps);
        }

        private struct DisposeListJob : IJob
        {
            public Header* Data;
            public void Execute()
            {
                Allocator a = Data->Allocator;
                if (Data->Ptr != null) UnsafeUtility.Free(Data->Ptr, a);
                UnsafeUtility.Free(Data, a);
            }
        }

        public readonly struct ParallelWriter
        {
            private readonly Header* _data;
            internal ParallelWriter(Header* data) => _data = data;

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void AddNoResize(T value)
            {
                int idx = Interlocked.Increment(ref _data->Length) - 1;
                _data->Ptr[idx] = value;
            }
        }
    }

    public unsafe struct NativeReference<T> : IDisposable where T : unmanaged
    {
        private T* _ptr;
        private Allocator _allocator;

        public NativeReference(Allocator allocator, NativeArrayOptions options = NativeArrayOptions.ClearMemory)
        {
            _allocator = allocator;
            _ptr = (T*)UnsafeUtility.Malloc(sizeof(T), 16, allocator);
            if (options == NativeArrayOptions.ClearMemory) UnsafeUtility.MemClear(_ptr, sizeof(T));
        }

        public NativeReference(T value, Allocator allocator) : this(allocator, NativeArrayOptions.UninitializedMemory)
            => *_ptr = value;

        public readonly bool IsCreated => _ptr != null;

        public readonly T Value
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => *_ptr;
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            set => *_ptr = value;
        }

        public readonly ReadOnly AsReadOnly() => new ReadOnly(_ptr);

        public void Dispose()
        {
            if (_ptr != null) UnsafeUtility.Free(_ptr, _allocator);
            _ptr = null;
            _allocator = Allocator.Invalid;
        }

        public JobHandle Dispose(JobHandle inputDeps)
        {
            if (_ptr == null) return inputDeps;
            void* p = _ptr;
            Allocator a = _allocator;
            _ptr = null;
            _allocator = Allocator.Invalid;
            return new DeferredFreeJob { Ptr = p, Allocator = a }.Schedule(inputDeps);
        }

        public readonly struct ReadOnly
        {
            private readonly T* _ptr;
            internal ReadOnly(T* ptr) => _ptr = ptr;
            public T Value => *_ptr;
        }
    }

    public unsafe struct NativeHashMap<TKey, TValue> : IDisposable
        where TKey : unmanaged, IEquatable<TKey>
        where TValue : unmanaged
    {
        internal struct Table
        {
            public TKey* Keys;
            public TValue* Values;
            public byte* States;
            public int Capacity;
            public int Count;
            public Allocator Allocator;
        }

        private Table* _t;

        public NativeHashMap(int initialCapacity, Allocator allocator)
        {
            int cap = 8;
            while (cap < initialCapacity * 2) cap <<= 1;
            _t = (Table*)UnsafeUtility.Malloc(sizeof(Table), 16, allocator);
            _t->Capacity = cap;
            _t->Count = 0;
            _t->Allocator = allocator;
            _t->Keys = (TKey*)UnsafeUtility.Malloc((long)cap * sizeof(TKey), 16, allocator);
            _t->Values = (TValue*)UnsafeUtility.Malloc((long)cap * sizeof(TValue), 16, allocator);
            _t->States = (byte*)UnsafeUtility.Malloc(cap, 16, allocator);
            UnsafeUtility.MemClear(_t->States, cap);
        }

        public readonly bool IsCreated => _t != null;
        public readonly int Count => _t->Count;
        public readonly bool IsEmpty => _t == null || _t->Count == 0;

        public readonly TValue this[TKey key]
        {
            get
            {
                if (TryGetValue(key, out TValue v)) return v;
                throw new KeyNotFoundException();
            }
            set => TryAddOrSet(key, value, overwrite: true);
        }

        public readonly bool TryAdd(TKey key, TValue item) => TryAddOrSet(key, item, overwrite: false);

        public readonly void Add(TKey key, TValue item)
        {
            if (!TryAddOrSet(key, item, overwrite: false)) throw new ArgumentException("Duplicate key.");
        }

        public readonly bool ContainsKey(TKey key) => FindSlot(_t, key) >= 0;

        public readonly bool TryGetValue(TKey key, out TValue item)
        {
            int slot = FindSlot(_t, key);
            if (slot >= 0)
            {
                item = _t->Values[slot];
                return true;
            }
            item = default;
            return false;
        }

        public readonly bool Remove(TKey key)
        {
            int slot = FindSlot(_t, key);
            if (slot < 0) return false;
            _t->States[slot] = 2;
            _t->Count--;
            return true;
        }

        public readonly void Clear()
        {
            UnsafeUtility.MemClear(_t->States, _t->Capacity);
            _t->Count = 0;
        }

        public readonly ReadOnly AsReadOnly() => new ReadOnly(_t);

        public readonly Enumerator GetEnumerator() => new Enumerator(_t);

        public struct KVPair<TK, TV> where TK : unmanaged where TV : unmanaged
        {
            public TK Key;
            public TV Value;
            public KVPair(TK key, TV value) { Key = key; Value = value; }
        }

        public struct Enumerator : IDisposable
        {
            private readonly Table* _t;
            private int _index;
            internal Enumerator(Table* t) { _t = t; _index = -1; }
            public bool MoveNext()
            {
                if (_t == null) return false;
                while (++_index < _t->Capacity)
                    if (_t->States[_index] == 1) return true;
                return false;
            }
            public readonly KVPair<TKey, TValue> Current => new KVPair<TKey, TValue>(_t->Keys[_index], _t->Values[_index]);
            public void Reset() => _index = -1;
            public void Dispose() { }
        }

        public readonly struct ReadOnly
        {
            private readonly Table* _t;
            internal ReadOnly(Table* t) => _t = t;
            public bool IsCreated => _t != null;
            public int Count => _t == null ? 0 : _t->Count;
            public bool IsEmpty => _t == null || _t->Count == 0;
            public bool ContainsKey(TKey key) => FindSlot(_t, key) >= 0;
            public bool TryGetValue(TKey key, out TValue item)
            {
                int slot = FindSlot(_t, key);
                if (slot >= 0) { item = _t->Values[slot]; return true; }
                item = default;
                return false;
            }
            public TValue this[TKey key]
            {
                get
                {
                    if (TryGetValue(key, out TValue v)) return v;
                    throw new KeyNotFoundException();
                }
            }
            public Enumerator GetEnumerator() => new Enumerator(_t);
        }

        private static int FindSlot(Table* t, TKey key)
        {
            int mask = t->Capacity - 1;
            int idx = key.GetHashCode() & mask;
            while (true)
            {
                byte st = t->States[idx];
                if (st == 0) return -1;
                if (st == 1 && t->Keys[idx].Equals(key)) return idx;
                idx = (idx + 1) & mask;
            }
        }

        private readonly bool TryAddOrSet(TKey key, TValue item, bool overwrite)
        {
            Table* t = _t;
            if ((t->Count + 1) * 4 >= t->Capacity * 3) Grow(t);
            int mask = t->Capacity - 1;
            int idx = key.GetHashCode() & mask;
            int firstTomb = -1;
            while (true)
            {
                byte st = t->States[idx];
                if (st == 0)
                {
                    int target = firstTomb >= 0 ? firstTomb : idx;
                    t->Keys[target] = key;
                    t->Values[target] = item;
                    t->States[target] = 1;
                    t->Count++;
                    return true;
                }
                if (st == 1 && t->Keys[idx].Equals(key))
                {
                    if (!overwrite) return false;
                    t->Values[idx] = item;
                    return true;
                }
                if (st == 2 && firstTomb < 0) firstTomb = idx;
                idx = (idx + 1) & mask;
            }
        }

        private static void Grow(Table* t)
        {
            int oldCap = t->Capacity;
            int newCap = oldCap * 2;
            TKey* ok = t->Keys;
            TValue* ov = t->Values;
            byte* os = t->States;
            t->Keys = (TKey*)UnsafeUtility.Malloc((long)newCap * sizeof(TKey), 16, t->Allocator);
            t->Values = (TValue*)UnsafeUtility.Malloc((long)newCap * sizeof(TValue), 16, t->Allocator);
            t->States = (byte*)UnsafeUtility.Malloc(newCap, 16, t->Allocator);
            UnsafeUtility.MemClear(t->States, newCap);
            t->Capacity = newCap;
            int mask = newCap - 1;
            for (int i = 0; i < oldCap; i++)
            {
                if (os[i] != 1) continue;
                int idx = ok[i].GetHashCode() & mask;
                while (t->States[idx] == 1) idx = (idx + 1) & mask;
                t->Keys[idx] = ok[i];
                t->Values[idx] = ov[i];
                t->States[idx] = 1;
            }
            UnsafeUtility.Free(ok, t->Allocator);
            UnsafeUtility.Free(ov, t->Allocator);
            UnsafeUtility.Free(os, t->Allocator);
        }

        public void Dispose()
        {
            if (_t == null) return;
            Allocator a = _t->Allocator;
            UnsafeUtility.Free(_t->Keys, a);
            UnsafeUtility.Free(_t->Values, a);
            UnsafeUtility.Free(_t->States, a);
            UnsafeUtility.Free(_t, a);
            _t = null;
        }
    }

    public unsafe struct NativeParallelHashMap<TKey, TValue> : IDisposable
        where TKey : unmanaged, IEquatable<TKey>
        where TValue : unmanaged
    {
        internal struct Table
        {
            public TKey* Keys;
            public TValue* Values;
            public byte* States;
            public int Capacity;
            public int Count;
            public int Lock;
            public Allocator Allocator;
        }

        private Table* _t;

        public NativeParallelHashMap(int initialCapacity, Allocator allocator)
        {
            int cap = 8;
            while (cap < initialCapacity * 2) cap <<= 1;
            _t = (Table*)UnsafeUtility.Malloc(sizeof(Table), 16, allocator);
            _t->Capacity = cap;
            _t->Count = 0;
            _t->Lock = 0;
            _t->Allocator = allocator;
            _t->Keys = (TKey*)UnsafeUtility.Malloc((long)cap * sizeof(TKey), 16, allocator);
            _t->Values = (TValue*)UnsafeUtility.Malloc((long)cap * sizeof(TValue), 16, allocator);
            _t->States = (byte*)UnsafeUtility.Malloc(cap, 16, allocator);
            UnsafeUtility.MemClear(_t->States, cap);
        }

        public readonly bool IsCreated => _t != null;
        public readonly int Count() => _t->Count;
        public readonly ParallelWriter AsParallelWriter() => new ParallelWriter(_t);
        public readonly ReadOnly AsReadOnly() => new ReadOnly(_t);

        public readonly bool TryAdd(TKey key, TValue value)
        {
            Lock(_t);
            try { return TryAddLocked(_t, key, value); }
            finally { Unlock(_t); }
        }

        public readonly bool TryGetValue(TKey key, out TValue value) => FindLocked(_t, key, out value);

        public readonly void Clear()
        {
            UnsafeUtility.MemClear(_t->States, _t->Capacity);
            _t->Count = 0;
        }

        private static void Lock(Table* t)
        {
            while (Interlocked.CompareExchange(ref t->Lock, 1, 0) != 0)
                Thread.SpinWait(1);
        }

        private static void Unlock(Table* t) => Volatile.Write(ref t->Lock, 0);

        private static bool FindLocked(Table* t, TKey key, out TValue value)
        {
            int mask = t->Capacity - 1;
            int idx = key.GetHashCode() & mask;
            while (true)
            {
                byte st = t->States[idx];
                if (st == 0) { value = default; return false; }
                if (st == 1 && t->Keys[idx].Equals(key)) { value = t->Values[idx]; return true; }
                idx = (idx + 1) & mask;
            }
        }

        private static bool TryAddLocked(Table* t, TKey key, TValue value)
        {
            if ((t->Count + 1) * 4 >= t->Capacity * 3)
            {
                int oldCap = t->Capacity;
                int newCap = oldCap * 2;
                TKey* ok = t->Keys;
                TValue* ov = t->Values;
                byte* os = t->States;
                t->Keys = (TKey*)UnsafeUtility.Malloc((long)newCap * sizeof(TKey), 16, t->Allocator);
                t->Values = (TValue*)UnsafeUtility.Malloc((long)newCap * sizeof(TValue), 16, t->Allocator);
                t->States = (byte*)UnsafeUtility.Malloc(newCap, 16, t->Allocator);
                UnsafeUtility.MemClear(t->States, newCap);
                t->Capacity = newCap;
                int m = newCap - 1;
                for (int i = 0; i < oldCap; i++)
                {
                    if (os[i] != 1) continue;
                    int p = ok[i].GetHashCode() & m;
                    while (t->States[p] == 1) p = (p + 1) & m;
                    t->Keys[p] = ok[i];
                    t->Values[p] = ov[i];
                    t->States[p] = 1;
                }
                UnsafeUtility.Free(ok, t->Allocator);
                UnsafeUtility.Free(ov, t->Allocator);
                UnsafeUtility.Free(os, t->Allocator);
            }
            int mask = t->Capacity - 1;
            int idx = key.GetHashCode() & mask;
            while (true)
            {
                byte st = t->States[idx];
                if (st == 0)
                {
                    t->Keys[idx] = key;
                    t->Values[idx] = value;
                    t->States[idx] = 1;
                    t->Count++;
                    return true;
                }
                if (st == 1 && t->Keys[idx].Equals(key)) return false;
                idx = (idx + 1) & mask;
            }
        }

        public void Dispose()
        {
            if (_t == null) return;
            Allocator a = _t->Allocator;
            UnsafeUtility.Free(_t->Keys, a);
            UnsafeUtility.Free(_t->Values, a);
            UnsafeUtility.Free(_t->States, a);
            UnsafeUtility.Free(_t, a);
            _t = null;
        }

        public readonly struct ParallelWriter
        {
            private readonly Table* _t;
            internal ParallelWriter(Table* t) => _t = t;
            public bool TryAdd(TKey key, TValue value)
            {
                Lock(_t);
                try { return TryAddLocked(_t, key, value); }
                finally { Unlock(_t); }
            }
        }

        public readonly struct ReadOnly
        {
            private readonly Table* _t;
            internal ReadOnly(Table* t) => _t = t;
            public bool TryGetValue(TKey key, out TValue value) => FindLocked(_t, key, out value);
            public bool ContainsKey(TKey key) => FindLocked(_t, key, out _);
        }
    }
}
