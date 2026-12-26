using System;
using System.Collections;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Threading;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;

namespace Unity.Collections
{
    internal unsafe struct DeferredFreeJob : IJob
    {
        public void* Ptr;
        public Allocator Allocator;
        public void Execute() => UnsafeUtility.Free(Ptr, Allocator);
    }

    public unsafe struct NativeQueue<T> : IDisposable where T : unmanaged
    {
        internal struct State
        {
            public T* Items;
            public int Head;
            public int Tail;
            public int Count;
            public int Capacity;
            public int Lock;
            public Allocator Allocator;
        }

        internal State* _s;

        public NativeQueue(Allocator allocator)
        {
            _s = (State*)UnsafeUtility.Malloc(sizeof(State), 16, allocator);
            _s->Capacity = 16;
            _s->Head = 0;
            _s->Tail = 0;
            _s->Count = 0;
            _s->Lock = 0;
            _s->Allocator = allocator;
            _s->Items = (T*)UnsafeUtility.Malloc(16L * sizeof(T), 16, allocator);
        }

        public readonly bool IsCreated => _s != null;
        public readonly int Count => _s == null ? 0 : Volatile.Read(ref _s->Count);
        public readonly bool IsEmpty() => _s == null || Volatile.Read(ref _s->Count) == 0;

        public readonly void Enqueue(T value)
        {
            Acquire(_s);
            try { EnqueueLocked(_s, in value); }
            finally { Release(_s); }
        }

        public readonly T Dequeue()
        {
            if (TryDequeue(out T item)) return item;
            throw new InvalidOperationException("Queue is empty.");
        }

        public readonly bool TryDequeue(out T item)
        {
            Acquire(_s);
            try
            {
                if (_s->Count == 0) { item = default; return false; }
                item = _s->Items[_s->Head];
                _s->Head = (_s->Head + 1) & (_s->Capacity - 1);
                _s->Count--;
                return true;
            }
            finally { Release(_s); }
        }

        public readonly T Peek()
        {
            Acquire(_s);
            try
            {
                if (_s->Count == 0) throw new InvalidOperationException("Queue is empty.");
                return _s->Items[_s->Head];
            }
            finally { Release(_s); }
        }

        public readonly void Clear()
        {
            Acquire(_s);
            try { _s->Head = _s->Tail = _s->Count = 0; }
            finally { Release(_s); }
        }

        public readonly NativeArray<T> ToArray(Allocator allocator)
        {
            Acquire(_s);
            try
            {
                int n = _s->Count;
                var arr = new NativeArray<T>(n, allocator, NativeArrayOptions.UninitializedMemory);
                int mask = _s->Capacity - 1;
                for (int i = 0; i < n; i++)
                    arr[i] = _s->Items[(_s->Head + i) & mask];
                return arr;
            }
            finally { Release(_s); }
        }

        public readonly ParallelWriter AsParallelWriter() => new ParallelWriter(_s);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static void Acquire(State* s)
        {
            while (Interlocked.CompareExchange(ref s->Lock, 1, 0) != 0)
                Thread.SpinWait(1);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static void Release(State* s) => Volatile.Write(ref s->Lock, 0);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static void EnqueueLocked(State* s, in T value)
        {
            if (s->Count == s->Capacity)
            {
                int oldCap = s->Capacity;
                int newCap = oldCap * 2;
                var next = (T*)UnsafeUtility.Malloc((long)newCap * sizeof(T), 16, s->Allocator);
                int mask = oldCap - 1;
                for (int i = 0; i < s->Count; i++)
                    next[i] = s->Items[(s->Head + i) & mask];
                UnsafeUtility.Free(s->Items, s->Allocator);
                s->Items = next;
                s->Capacity = newCap;
                s->Head = 0;
                s->Tail = s->Count;
            }
            s->Items[s->Tail] = value;
            s->Tail = (s->Tail + 1) & (s->Capacity - 1);
            s->Count++;
        }

        public void Dispose()
        {
            if (_s == null) return;
            Allocator a = _s->Allocator;
            UnsafeUtility.Free(_s->Items, a);
            UnsafeUtility.Free(_s, a);
            _s = null;
        }

        public JobHandle Dispose(JobHandle inputDeps)
        {
            if (_s == null) return inputDeps;
            State* s = _s;
            _s = null;
            return new DisposeQueueJob { State = s }.Schedule(inputDeps);
        }

        private struct DisposeQueueJob : IJob
        {
            public State* State;
            public void Execute()
            {
                Allocator a = State->Allocator;
                UnsafeUtility.Free(State->Items, a);
                UnsafeUtility.Free(State, a);
            }
        }

        public readonly struct ParallelWriter
        {
            private readonly State* _s;
            internal ParallelWriter(State* s) => _s = s;

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void Enqueue(T value)
            {
                Acquire(_s);
                try { EnqueueLocked(_s, in value); }
                finally { Release(_s); }
            }
        }
    }

    public unsafe struct NativeHashSet<T> : IDisposable, IEnumerable<T> where T : unmanaged, IEquatable<T>
    {
        internal struct Table
        {
            public T* Keys;
            public byte* States;
            public int Capacity;
            public int Count;
            public int Lock;
            public Allocator Allocator;
        }

        internal Table* _t;

        public NativeHashSet(int initialCapacity, Allocator allocator)
        {
            int cap = 8;
            while (cap < initialCapacity * 2) cap <<= 1;
            _t = (Table*)UnsafeUtility.Malloc(sizeof(Table), 16, allocator);
            _t->Capacity = cap;
            _t->Count = 0;
            _t->Lock = 0;
            _t->Allocator = allocator;
            _t->Keys = (T*)UnsafeUtility.Malloc((long)cap * sizeof(T), 16, allocator);
            _t->States = (byte*)UnsafeUtility.Malloc(cap, 16, allocator);
            UnsafeUtility.MemClear(_t->States, cap);
        }

        public readonly bool IsCreated => _t != null;
        public readonly int Count => _t == null ? 0 : _t->Count;
        public readonly int Capacity => _t == null ? 0 : _t->Capacity;
        public readonly bool IsEmpty => _t == null || _t->Count == 0;

        public readonly bool Add(T item) => AddImpl(_t, in item);
        public readonly bool Contains(T item) => FindSlot(_t, in item) >= 0;

        public readonly bool Remove(T item)
        {
            int slot = FindSlot(_t, in item);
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

        public readonly NativeArray<T> ToNativeArray(Allocator allocator)
        {
            var arr = new NativeArray<T>(_t->Count, allocator, NativeArrayOptions.UninitializedMemory);
            int k = 0;
            for (int i = 0; i < _t->Capacity; i++)
                if (_t->States[i] == 1) arr[k++] = _t->Keys[i];
            return arr;
        }

        public readonly ParallelWriter AsParallelWriter() => new ParallelWriter(_t);
        public readonly ReadOnly AsReadOnly() => new ReadOnly(_t);

        internal static int FindSlot(Table* t, in T item)
        {
            int mask = t->Capacity - 1;
            int idx = item.GetHashCode() & mask;
            while (true)
            {
                byte st = t->States[idx];
                if (st == 0) return -1;
                if (st == 1 && t->Keys[idx].Equals(item)) return idx;
                idx = (idx + 1) & mask;
            }
        }

        internal static bool AddImpl(Table* t, in T item)
        {
            if ((t->Count + 1) * 4 >= t->Capacity * 3)
            {
                int oldCap = t->Capacity;
                int newCap = oldCap * 2;
                T* ok = t->Keys;
                byte* os = t->States;
                t->Keys = (T*)UnsafeUtility.Malloc((long)newCap * sizeof(T), 16, t->Allocator);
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
                    t->States[p] = 1;
                }
                UnsafeUtility.Free(ok, t->Allocator);
                UnsafeUtility.Free(os, t->Allocator);
            }
            int mask = t->Capacity - 1;
            int idx = item.GetHashCode() & mask;
            int firstTomb = -1;
            while (true)
            {
                byte st = t->States[idx];
                if (st == 0)
                {
                    int target = firstTomb >= 0 ? firstTomb : idx;
                    t->Keys[target] = item;
                    t->States[target] = 1;
                    t->Count++;
                    return true;
                }
                if (st == 1 && t->Keys[idx].Equals(item)) return false;
                if (st == 2 && firstTomb < 0) firstTomb = idx;
                idx = (idx + 1) & mask;
            }
        }

        internal static void FreeTable(Table* t)
        {
            Allocator a = t->Allocator;
            UnsafeUtility.Free(t->Keys, a);
            UnsafeUtility.Free(t->States, a);
            UnsafeUtility.Free(t, a);
        }

        public void Dispose()
        {
            if (_t == null) return;
            FreeTable(_t);
            _t = null;
        }

        public JobHandle Dispose(JobHandle inputDeps)
        {
            if (_t == null) return inputDeps;
            Table* t = _t;
            _t = null;
            return new DisposeSetJob { Table = t }.Schedule(inputDeps);
        }

        private struct DisposeSetJob : IJob
        {
            public Table* Table;
            public void Execute() => FreeTable(Table);
        }

        public readonly Enumerator GetEnumerator() => new Enumerator(_t);
        readonly IEnumerator<T> IEnumerable<T>.GetEnumerator() => GetEnumerator();
        readonly IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public struct Enumerator : IEnumerator<T>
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
            public void Reset() => _index = -1;
            public readonly T Current => _t->Keys[_index];
            readonly object IEnumerator.Current => Current;
            public void Dispose() { }
        }

        public readonly struct ParallelWriter
        {
            private readonly Table* _t;
            internal ParallelWriter(Table* t) => _t = t;
            public bool Add(T item)
            {
                while (Interlocked.CompareExchange(ref _t->Lock, 1, 0) != 0) Thread.SpinWait(1);
                try { return AddImpl(_t, in item); }
                finally { Volatile.Write(ref _t->Lock, 0); }
            }
        }

        public readonly struct ReadOnly
        {
            private readonly Table* _t;
            internal ReadOnly(Table* t) => _t = t;
            public int Count => _t == null ? 0 : _t->Count;
            public bool IsEmpty => _t == null || _t->Count == 0;
            public bool Contains(T item) => FindSlot(_t, in item) >= 0;
        }
    }

    public unsafe struct NativeParallelHashSet<T> : IDisposable where T : unmanaged, IEquatable<T>
    {
        public readonly struct ReadOnly
        {
            private readonly NativeHashSet<T>.ReadOnly _inner;
            internal ReadOnly(NativeHashSet<T>.ReadOnly inner) => _inner = inner;
            public int Count() => _inner.Count;
            public bool IsEmpty => _inner.IsEmpty;
            public bool Contains(T item) => _inner.Contains(item);
        }

        private NativeHashSet<T> _inner;
        public NativeParallelHashSet(int initialCapacity, Allocator allocator) => _inner = new NativeHashSet<T>(initialCapacity, allocator);
        public readonly bool IsCreated => _inner.IsCreated;
        public readonly int Count() => _inner.Count;
        public readonly bool IsEmpty => _inner.IsEmpty;
        public readonly bool Add(T item) => _inner.Add(item);
        public readonly bool Remove(T item) => _inner.Remove(item);
        public readonly bool Contains(T item) => _inner.Contains(item);
        public readonly void Clear() => _inner.Clear();
        public readonly NativeArray<T> ToNativeArray(Allocator allocator) => _inner.ToNativeArray(allocator);
        public readonly NativeHashSet<T>.ParallelWriter AsParallelWriter() => _inner.AsParallelWriter();
        public readonly ReadOnly AsReadOnly() => new ReadOnly(_inner.AsReadOnly());
        public void Dispose() => _inner.Dispose();
        public JobHandle Dispose(JobHandle inputDeps) => _inner.Dispose(inputDeps);
    }

    public struct NativeParallelMultiHashMapIterator<TKey> where TKey : unmanaged
    {
        internal TKey Key;
        internal int EntryIndex;
        public int GetEntryIndex() => EntryIndex;
    }

    public unsafe struct NativeParallelMultiHashMap<TKey, TValue> : IDisposable
        where TKey : unmanaged, IEquatable<TKey>
        where TValue : unmanaged
    {
        internal struct Table
        {
            public TKey* Keys;
            public TValue* Values;
            public int* Next;
            public int* Buckets;
            public int BucketCount;
            public int Capacity;
            public int Count;
            public int Lock;
            public Allocator Allocator;
        }

        internal Table* _t;

        public NativeParallelMultiHashMap(int initialCapacity, Allocator allocator)
        {
            int cap = initialCapacity < 8 ? 8 : initialCapacity;
            int buckets = (int)BitOperations.RoundUpToPowerOf2((uint)(cap * 2));
            _t = (Table*)UnsafeUtility.Malloc(sizeof(Table), 16, allocator);
            _t->Capacity = cap;
            _t->BucketCount = buckets;
            _t->Count = 0;
            _t->Lock = 0;
            _t->Allocator = allocator;
            _t->Keys = (TKey*)UnsafeUtility.Malloc((long)cap * sizeof(TKey), 16, allocator);
            _t->Values = (TValue*)UnsafeUtility.Malloc((long)cap * sizeof(TValue), 16, allocator);
            _t->Next = (int*)UnsafeUtility.Malloc((long)cap * sizeof(int), 16, allocator);
            _t->Buckets = (int*)UnsafeUtility.Malloc((long)buckets * sizeof(int), 16, allocator);
            for (int i = 0; i < buckets; i++) _t->Buckets[i] = -1;
        }

        public readonly bool IsCreated => _t != null;
        public readonly int Count() => _t == null ? 0 : _t->Count;
        public readonly bool IsEmpty => _t == null || _t->Count == 0;

        public readonly void Add(TKey key, TValue value) => AddImpl(_t, in key, in value);

        public readonly bool TryGetFirstValue(TKey key, out TValue item, out NativeParallelMultiHashMapIterator<TKey> it)
            => TryGetFirstImpl(_t, in key, out item, out it);

        public readonly bool TryGetNextValue(out TValue item, ref NativeParallelMultiHashMapIterator<TKey> it)
            => TryGetNextImpl(_t, out item, ref it);

        public readonly int CountValuesForKey(TKey key)
        {
            int c = 0;
            if (TryGetFirstValue(key, out _, out var it))
            {
                c++;
                while (TryGetNextValue(out _, ref it)) c++;
            }
            return c;
        }

        public readonly void Clear()
        {
            _t->Count = 0;
            for (int i = 0; i < _t->BucketCount; i++) _t->Buckets[i] = -1;
        }

        public readonly ParallelWriter AsParallelWriter() => new ParallelWriter(_t);
        public readonly ReadOnly AsReadOnly() => new ReadOnly(_t);

        internal static void AddImpl(Table* t, in TKey key, in TValue value)
        {
            if (t->Count == t->Capacity)
            {
                int oldCap = t->Capacity;
                int newCap = oldCap * 2;
                int newBuckets = t->BucketCount * 2;
                var nk = (TKey*)UnsafeUtility.Malloc((long)newCap * sizeof(TKey), 16, t->Allocator);
                var nv = (TValue*)UnsafeUtility.Malloc((long)newCap * sizeof(TValue), 16, t->Allocator);
                var nn = (int*)UnsafeUtility.Malloc((long)newCap * sizeof(int), 16, t->Allocator);
                var nb = (int*)UnsafeUtility.Malloc((long)newBuckets * sizeof(int), 16, t->Allocator);
                UnsafeUtility.MemCpy(nk, t->Keys, (long)oldCap * sizeof(TKey));
                UnsafeUtility.MemCpy(nv, t->Values, (long)oldCap * sizeof(TValue));
                for (int i = 0; i < newBuckets; i++) nb[i] = -1;
                int mask = newBuckets - 1;
                for (int i = 0; i < t->Count; i++)
                {
                    int b = nk[i].GetHashCode() & mask;
                    nn[i] = nb[b];
                    nb[b] = i;
                }
                UnsafeUtility.Free(t->Keys, t->Allocator);
                UnsafeUtility.Free(t->Values, t->Allocator);
                UnsafeUtility.Free(t->Next, t->Allocator);
                UnsafeUtility.Free(t->Buckets, t->Allocator);
                t->Keys = nk; t->Values = nv; t->Next = nn; t->Buckets = nb;
                t->Capacity = newCap; t->BucketCount = newBuckets;
            }
            int idx = t->Count++;
            int bkt = key.GetHashCode() & (t->BucketCount - 1);
            t->Keys[idx] = key;
            t->Values[idx] = value;
            t->Next[idx] = t->Buckets[bkt];
            t->Buckets[bkt] = idx;
        }

        internal static bool TryGetFirstImpl(Table* t, in TKey key, out TValue item, out NativeParallelMultiHashMapIterator<TKey> it)
        {
            int idx = t->Buckets[key.GetHashCode() & (t->BucketCount - 1)];
            while (idx >= 0)
            {
                if (t->Keys[idx].Equals(key))
                {
                    item = t->Values[idx];
                    it = new NativeParallelMultiHashMapIterator<TKey> { Key = key, EntryIndex = idx };
                    return true;
                }
                idx = t->Next[idx];
            }
            item = default;
            it = new NativeParallelMultiHashMapIterator<TKey> { Key = key, EntryIndex = -1 };
            return false;
        }

        internal static bool TryGetNextImpl(Table* t, out TValue item, ref NativeParallelMultiHashMapIterator<TKey> it)
        {
            int idx = it.EntryIndex >= 0 ? t->Next[it.EntryIndex] : -1;
            while (idx >= 0)
            {
                if (t->Keys[idx].Equals(it.Key))
                {
                    item = t->Values[idx];
                    it.EntryIndex = idx;
                    return true;
                }
                idx = t->Next[idx];
            }
            item = default;
            it.EntryIndex = -1;
            return false;
        }

        public void Dispose()
        {
            if (_t == null) return;
            Allocator a = _t->Allocator;
            UnsafeUtility.Free(_t->Keys, a);
            UnsafeUtility.Free(_t->Values, a);
            UnsafeUtility.Free(_t->Next, a);
            UnsafeUtility.Free(_t->Buckets, a);
            UnsafeUtility.Free(_t, a);
            _t = null;
        }

        public JobHandle Dispose(JobHandle inputDeps)
        {
            if (_t == null) return inputDeps;
            Table* t = _t;
            _t = null;
            return new DisposeMultiJob { Table = t }.Schedule(inputDeps);
        }

        private struct DisposeMultiJob : IJob
        {
            public Table* Table;
            public void Execute()
            {
                Allocator a = Table->Allocator;
                UnsafeUtility.Free(Table->Keys, a);
                UnsafeUtility.Free(Table->Values, a);
                UnsafeUtility.Free(Table->Next, a);
                UnsafeUtility.Free(Table->Buckets, a);
                UnsafeUtility.Free(Table, a);
            }
        }

        public readonly struct ParallelWriter
        {
            private readonly Table* _t;
            internal ParallelWriter(Table* t) => _t = t;
            public void Add(TKey key, TValue value)
            {
                while (Interlocked.CompareExchange(ref _t->Lock, 1, 0) != 0) Thread.SpinWait(1);
                try { AddImpl(_t, in key, in value); }
                finally { Volatile.Write(ref _t->Lock, 0); }
            }
        }

        public readonly struct ReadOnly
        {
            private readonly Table* _t;
            internal ReadOnly(Table* t) => _t = t;
            public bool TryGetFirstValue(TKey key, out TValue item, out NativeParallelMultiHashMapIterator<TKey> it) => TryGetFirstImpl(_t, in key, out item, out it);
            public bool TryGetNextValue(out TValue item, ref NativeParallelMultiHashMapIterator<TKey> it) => TryGetNextImpl(_t, out item, ref it);
        }
    }

    public unsafe struct NativeBitArray : IDisposable
    {
        private ulong* _ptr;
        private int _length;
        private int _words;
        private Allocator _allocator;

        public NativeBitArray(int numBits, Allocator allocator, NativeArrayOptions options = NativeArrayOptions.ClearMemory)
        {
            _length = numBits;
            _words = (numBits + 63) >> 6;
            _allocator = allocator;
            _ptr = (ulong*)UnsafeUtility.Malloc(Math.Max(8, (long)_words * sizeof(ulong)), 16, allocator);
            if (options == NativeArrayOptions.ClearMemory) UnsafeUtility.MemClear(_ptr, Math.Max(8, (long)_words * sizeof(ulong)));
        }

        public readonly bool IsCreated => _ptr != null;
        public readonly int Length => _length;
        public readonly void Clear() => UnsafeUtility.MemClear(_ptr, (long)_words * sizeof(ulong));
        public readonly bool IsSet(int pos) => (_ptr[pos >> 6] & (1UL << (pos & 63))) != 0;
        public readonly void Set(int pos, bool value)
        {
            if (value) _ptr[pos >> 6] |= 1UL << (pos & 63);
            else _ptr[pos >> 6] &= ~(1UL << (pos & 63));
        }
        public readonly void SetBits(int pos, bool value, int numBits)
        {
            for (int i = 0; i < numBits; i++) Set(pos + i, value);
        }
        public readonly int CountBits(int pos, int numBits)
        {
            int c = 0;
            for (int i = 0; i < numBits; i++) if (IsSet(pos + i)) c++;
            return c;
        }
        public readonly bool TestAny(int pos, int numBits)
        {
            for (int i = 0; i < numBits; i++) if (IsSet(pos + i)) return true;
            return false;
        }
        public readonly bool TestAll(int pos, int numBits)
        {
            for (int i = 0; i < numBits; i++) if (!IsSet(pos + i)) return false;
            return true;
        }
        public void Dispose()
        {
            if (_ptr != null) UnsafeUtility.Free(_ptr, _allocator);
            _ptr = null; _length = 0; _words = 0; _allocator = Allocator.Invalid;
        }
        public JobHandle Dispose(JobHandle inputDeps)
        {
            if (_ptr == null) return inputDeps;
            void* p = _ptr; Allocator a = _allocator;
            _ptr = null; _length = 0; _words = 0; _allocator = Allocator.Invalid;
            return new DeferredFreeJob { Ptr = p, Allocator = a }.Schedule(inputDeps);
        }
    }

    public unsafe struct NativeStream : IDisposable
    {
        internal struct Lane
        {
            public byte* Data;
            public int Length;
            public int Capacity;
            public int ItemCount;
        }

        internal struct StreamData
        {
            public Lane* Lanes;
            public int ForEachCount;
            public Allocator Allocator;
        }

        internal StreamData* _data;

        public NativeStream(int bufferCount, Allocator allocator)
        {
            _data = (StreamData*)UnsafeUtility.Malloc(sizeof(StreamData), 16, allocator);
            _data->ForEachCount = bufferCount;
            _data->Allocator = allocator;
            _data->Lanes = (Lane*)UnsafeUtility.Malloc((long)Math.Max(1, bufferCount) * sizeof(Lane), 16, allocator);
            UnsafeUtility.MemClear(_data->Lanes, (long)Math.Max(1, bufferCount) * sizeof(Lane));
        }

        public readonly bool IsCreated => _data != null;
        public readonly int ForEachCount => _data == null ? 0 : _data->ForEachCount;

        public readonly int Count()
        {
            if (_data == null) return 0;
            int total = 0;
            for (int i = 0; i < _data->ForEachCount; i++) total += _data->Lanes[i].ItemCount;
            return total;
        }

        public readonly bool IsEmpty() => Count() == 0;
        public readonly Writer AsWriter() => new Writer(_data);
        public readonly Reader AsReader() => new Reader(_data);

        internal static void FreeStream(StreamData* d)
        {
            Allocator a = d->Allocator;
            for (int i = 0; i < d->ForEachCount; i++)
                if (d->Lanes[i].Data != null) UnsafeUtility.Free(d->Lanes[i].Data, a);
            UnsafeUtility.Free(d->Lanes, a);
            UnsafeUtility.Free(d, a);
        }

        public void Dispose()
        {
            if (_data == null) return;
            FreeStream(_data);
            _data = null;
        }

        public JobHandle Dispose(JobHandle inputDeps)
        {
            if (_data == null) return inputDeps;
            StreamData* d = _data;
            _data = null;
            return new DisposeStreamJob { Data = d }.Schedule(inputDeps);
        }

        private struct DisposeStreamJob : IJob
        {
            public StreamData* Data;
            public void Execute() => FreeStream(Data);
        }

        public struct Writer
        {
            private readonly StreamData* _data;
            private int _index;

            internal Writer(StreamData* data) { _data = data; _index = -1; }
            public readonly int ForEachCount => _data->ForEachCount;

            public void BeginForEachIndex(int foreachIndex) => _index = foreachIndex;
            public void EndForEachIndex() => _index = -1;

            public byte* Allocate(int size)
            {
                Lane* lane = _data->Lanes + _index;
                if (lane->Length + size > lane->Capacity)
                {
                    int next = lane->Capacity == 0 ? 256 : lane->Capacity * 2;
                    while (next < lane->Length + size) next *= 2;
                    var buf = (byte*)UnsafeUtility.Malloc(next, 16, _data->Allocator);
                    if (lane->Length > 0) UnsafeUtility.MemCpy(buf, lane->Data, lane->Length);
                    if (lane->Data != null) UnsafeUtility.Free(lane->Data, _data->Allocator);
                    lane->Data = buf;
                    lane->Capacity = next;
                }
                byte* ptr = lane->Data + lane->Length;
                lane->Length += size;
                lane->ItemCount++;
                return ptr;
            }

            public void Write<T>(T value) where T : struct
            {
                byte* p = Allocate(UnsafeUtility.SizeOf<T>());
                Unsafe.WriteUnaligned(p, value);
            }
        }

        public struct Reader
        {
            private readonly StreamData* _data;
            private int _index;
            private int _offset;
            private int _remaining;

            internal Reader(StreamData* data) { _data = data; _index = -1; _offset = 0; _remaining = 0; }
            public readonly int ForEachCount => _data->ForEachCount;
            public readonly int RemainingItemCount => _remaining;

            public int BeginForEachIndex(int foreachIndex)
            {
                _index = foreachIndex;
                _offset = 0;
                _remaining = _data->Lanes[foreachIndex].ItemCount;
                return _remaining;
            }

            public void EndForEachIndex() { _index = -1; _remaining = 0; }

            public byte* ReadUnsafePtr(int size)
            {
                byte* p = _data->Lanes[_index].Data + _offset;
                _offset += size;
                _remaining--;
                return p;
            }

            public ref T Read<T>() where T : struct
            {
                byte* p = ReadUnsafePtr(UnsafeUtility.SizeOf<T>());
                return ref Unsafe.AsRef<T>(p);
            }

            public readonly int Count()
            {
                int total = 0;
                for (int i = 0; i < _data->ForEachCount; i++) total += _data->Lanes[i].ItemCount;
                return total;
            }
        }
    }
}
