using System.Numerics;
using System.Runtime.CompilerServices;
using System.Threading;
using Unity.Burst.Intrinsics;

namespace Unity.Entities
{
    internal interface IRefQueryParam
    {
    }

    public readonly unsafe struct RefRO<T> : IQueryTypeParameter, IRefQueryParam where T : unmanaged
    {
        internal readonly T* _ptr;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal RefRO(T* ptr) => _ptr = ptr;

        public bool IsValid => _ptr != null;

        public ref readonly T ValueRO
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => ref *_ptr;
        }
    }

    public readonly unsafe struct RefRW<T> : IQueryTypeParameter, IRefQueryParam where T : unmanaged
    {
        internal readonly T* _ptr;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal RefRW(T* ptr) => _ptr = ptr;

        public bool IsValid => _ptr != null;

        public ref readonly T ValueRO
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => ref *_ptr;
        }

        public ref T ValueRW
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => ref *_ptr;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static explicit operator RefRO<T>(RefRW<T> rw) => new RefRO<T>(rw._ptr);
    }

    public readonly unsafe struct EnabledRefRO<T> : IQueryTypeParameter where T : unmanaged, IEnableableComponent
    {
        private readonly ulong* _words;
        private readonly int _row;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal EnabledRefRO(ulong* words, int row)
        {
            _words = words;
            _row = row;
        }

        public bool IsValid => _words != null;

        public bool ValueRO
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => (_words[_row >> 6] & (1UL << (_row & 63))) != 0;
        }
    }

    public readonly unsafe struct EnabledRefRW<T> : IQueryTypeParameter where T : unmanaged, IEnableableComponent
    {
        private readonly ulong* _words;
        private readonly int* _disabledCount;
        private readonly uint* _versionPtr;
        private readonly uint _version;
        private readonly int _row;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal EnabledRefRW(ulong* words, int* disabledCount, uint* versionPtr, uint version, int row)
        {
            _words = words;
            _disabledCount = disabledCount;
            _versionPtr = versionPtr;
            _version = version;
            _row = row;
        }

        public bool IsValid => _words != null;

        public bool ValueRO
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => (_words[_row >> 6] & (1UL << (_row & 63))) != 0;
        }

        public bool ValueRW
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => (_words[_row >> 6] & (1UL << (_row & 63))) != 0;
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            set
            {
                long* word = (long*)(_words + (_row >> 6));
                long bit = (long)(1UL << (_row & 63));
                long old = Volatile.Read(ref *word);
                while (true)
                {
                    bool isSet = (old & bit) != 0;
                    if (isSet == value) return;
                    long next = value ? (old | bit) : (old & ~bit);
                    if (Interlocked.CompareExchange(ref *word, next, old) == old) break;
                    old = Volatile.Read(ref *word);
                }
                if (value) Interlocked.Decrement(ref *_disabledCount);
                else Interlocked.Increment(ref *_disabledCount);
                if (_versionPtr != null) *_versionPtr = _version;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static implicit operator EnabledRefRO<T>(EnabledRefRW<T> rw) => new EnabledRefRO<T>(rw._words, rw._row);
    }

    public readonly unsafe struct EnabledMask
    {
        private readonly ulong* _words;
        private readonly int* _disabledCount;
        private readonly uint* _versionPtr;
        private readonly uint _version;
        private readonly int _baseRow;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal EnabledMask(ulong* words, int* disabledCount, uint* versionPtr, uint version, int baseRow)
        {
            _words = words;
            _disabledCount = disabledCount;
            _versionPtr = versionPtr;
            _version = version;
            _baseRow = baseRow;
        }

        public bool IsValid => _words != null;

        public bool this[int indexInChunk]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => GetBit(indexInChunk);
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            set => SetBit(indexInChunk, value);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void SetBit(int indexInChunk, bool value)
        {
            int row = _baseRow + indexInChunk;
            long* word = (long*)(_words + (row >> 6));
            long bit = (long)(1UL << (row & 63));
            long old = Volatile.Read(ref *word);
            while (true)
            {
                bool isSet = (old & bit) != 0;
                if (isSet == value) return;
                long next = value ? (old | bit) : (old & ~bit);
                if (Interlocked.CompareExchange(ref *word, next, old) == old) break;
                old = Volatile.Read(ref *word);
            }
            if (_disabledCount != null)
            {
                if (value) Interlocked.Decrement(ref *_disabledCount);
                else Interlocked.Increment(ref *_disabledCount);
            }
            if (_versionPtr != null) *_versionPtr = _version;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool GetBit(int indexInChunk)
        {
            int row = _baseRow + indexInChunk;
            return (_words[row >> 6] & (1UL << (row & 63))) != 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public EnabledRefRO<T> GetEnabledRefRO<T>(int indexInChunk) where T : unmanaged, IEnableableComponent
            => new EnabledRefRO<T>(_words, _baseRow + indexInChunk);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public EnabledRefRW<T> GetEnabledRefRW<T>(int indexInChunk) where T : unmanaged, IEnableableComponent
            => new EnabledRefRW<T>(_words, _disabledCount, _versionPtr, _version, _baseRow + indexInChunk);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public EnabledRefRO<T> GetOptionalEnabledRefRO<T>(int indexInChunk) where T : unmanaged, IEnableableComponent
            => _words == null ? default : new EnabledRefRO<T>(_words, _baseRow + indexInChunk);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public EnabledRefRW<T> GetOptionalEnabledRefRW<T>(int indexInChunk) where T : unmanaged, IEnableableComponent
            => _words == null ? default : new EnabledRefRW<T>(_words, _disabledCount, _versionPtr, _version, _baseRow + indexInChunk);
    }

    public struct ChunkEntityEnumerator
    {
        private ulong _mask0;
        private ulong _mask1;
        private readonly bool _useEnabledMask;
        private readonly int _count;
        private int _index;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ChunkEntityEnumerator(bool useEnabledMask, v128 chunkEnabledMask, int chunkEntityCount)
        {
            _useEnabledMask = useEnabledMask;
            _count = chunkEntityCount;
            _index = 0;
            if (useEnabledMask)
            {
                _mask0 = chunkEntityCount >= 64 ? chunkEnabledMask.ULong0 : (chunkEnabledMask.ULong0 & ((1UL << chunkEntityCount) - 1));
                int hi = chunkEntityCount - 64;
                _mask1 = hi <= 0 ? 0UL : (hi >= 64 ? chunkEnabledMask.ULong1 : (chunkEnabledMask.ULong1 & ((1UL << hi) - 1)));
            }
            else
            {
                _mask0 = 0;
                _mask1 = 0;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool NextEntityIndex(out int i)
        {
            if (!_useEnabledMask)
            {
                if (_index < _count)
                {
                    i = _index++;
                    return true;
                }
                i = -1;
                return false;
            }
            if (_mask0 != 0)
            {
                i = BitOperations.TrailingZeroCount(_mask0);
                _mask0 &= _mask0 - 1;
                return true;
            }
            if (_mask1 != 0)
            {
                i = 64 + BitOperations.TrailingZeroCount(_mask1);
                _mask1 &= _mask1 - 1;
                return true;
            }
            i = -1;
            return false;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool NextEntityIndexBatch(out int startIndex, out int count)
        {
            if (!_useEnabledMask)
            {
                if (_index < _count)
                {
                    startIndex = _index;
                    count = _count - _index;
                    _index = _count;
                    return true;
                }
                startIndex = 0;
                count = 0;
                return false;
            }
            if (_mask0 != 0)
            {
                int tz = BitOperations.TrailingZeroCount(_mask0);
                ulong shifted = _mask0 >> tz;
                int run = BitOperations.TrailingZeroCount(~shifted);
                startIndex = tz;
                if (tz + run == 64 && (_mask1 & 1UL) != 0)
                {
                    int run1 = BitOperations.TrailingZeroCount(~_mask1);
                    count = run + run1;
                    _mask0 = 0;
                    _mask1 = run1 == 64 ? 0 : (_mask1 & ~((1UL << run1) - 1));
                }
                else
                {
                    count = run;
                    ulong clear = run == 64 ? ~0UL : (((1UL << run) - 1) << tz);
                    _mask0 &= ~clear;
                }
                return true;
            }
            if (_mask1 != 0)
            {
                int tz = BitOperations.TrailingZeroCount(_mask1);
                ulong shifted = _mask1 >> tz;
                int run = BitOperations.TrailingZeroCount(~shifted);
                startIndex = 64 + tz;
                count = run;
                ulong clear = run == 64 ? ~0UL : (((1UL << run) - 1) << tz);
                _mask1 &= ~clear;
                return true;
            }
            startIndex = 0;
            count = 0;
            return false;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool IsSparse()
        {
            if (!_useEnabledMask) return false;
            int pop = BitOperations.PopCount(_mask0) + BitOperations.PopCount(_mask1);
            int lead = _mask0 == ~0UL ? 64 + BitOperations.TrailingZeroCount(~_mask1) : BitOperations.TrailingZeroCount(~_mask0);
            return lead != pop;
        }
    }
}
