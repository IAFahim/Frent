using System.Runtime.CompilerServices;

namespace Frent.Native
{
    /// <summary>
    /// Open-addressing hash map from a non-negative int key to a 64-bit value, stored in native memory. Linear probing,
    /// power-of-two capacity, no removal (archetype graph edges and lookup tables only grow).
    /// </summary>
    internal unsafe struct IntMap
    {
        public const int EmptyKey = int.MinValue;

        public int* Keys;
        public long* Values;
        public int Capacity; // power of two, 0 when unallocated
        public int Count;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int Slot(int key, int mask) => (int)(((uint)key * 0x9E3779B1u) >> 7) & mask;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool TryGet(int key, out long value)
        {
            if (Capacity != 0)
            {
                int mask = Capacity - 1;
                int i = Slot(key, mask);
                while (true)
                {
                    int k = Keys[i];
                    if (k == key)
                    {
                        value = Values[i];
                        return true;
                    }
                    if (k == EmptyKey)
                        break;
                    i = (i + 1) & mask;
                }
            }
            value = 0;
            return false;
        }

        public void Set(in NativeAllocator alloc, int key, long value)
        {
            if ((Count + 1) * 2 > Capacity)
                Grow(alloc, Capacity == 0 ? 8 : Capacity * 2);
            int mask = Capacity - 1;
            int i = Slot(key, mask);
            while (true)
            {
                int k = Keys[i];
                if (k == key)
                {
                    Values[i] = value;
                    return;
                }
                if (k == EmptyKey)
                {
                    Keys[i] = key;
                    Values[i] = value;
                    Count++;
                    return;
                }
                i = (i + 1) & mask;
            }
        }

        private void Grow(in NativeAllocator alloc, int newCap)
        {
            int* oldKeys = Keys;
            long* oldValues = Values;
            int oldCap = Capacity;

            Keys = (int*)Mem.Alloc(alloc, (long)newCap * sizeof(int));
            Values = (long*)Mem.Alloc(alloc, (long)newCap * sizeof(long));
            for (int i = 0; i < newCap; i++) Keys[i] = EmptyKey;
            Capacity = newCap;
            Count = 0;

            for (int i = 0; i < oldCap; i++)
            {
                if (oldKeys[i] != EmptyKey)
                    Set(alloc, oldKeys[i], oldValues[i]);
            }

            if (oldCap != 0)
            {
                Mem.Free(alloc, oldKeys, (long)oldCap * sizeof(int));
                Mem.Free(alloc, oldValues, (long)oldCap * sizeof(long));
            }
        }

        public void Dispose(in NativeAllocator alloc)
        {
            if (Capacity != 0)
            {
                Mem.Free(alloc, Keys, (long)Capacity * sizeof(int));
                Mem.Free(alloc, Values, (long)Capacity * sizeof(long));
            }
            this = default;
        }
    }
}
