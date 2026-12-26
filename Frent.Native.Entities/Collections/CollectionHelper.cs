using System;
using System.Runtime.CompilerServices;
using Unity.Collections.LowLevel.Unsafe;

namespace Unity.Collections
{
    public static unsafe class CollectionHelper
    {
        public static NativeArray<T> CreateNativeArray<T>(int length, Allocator allocator, NativeArrayOptions options = NativeArrayOptions.ClearMemory) where T : struct
            => new NativeArray<T>(length, allocator, options);

        public static NativeArray<T> CreateNativeArray<T>(T[] array, Allocator allocator) where T : struct
            => new NativeArray<T>(array, allocator);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsAligned(void* p, int alignmentPowerOfTwo)
            => ((ulong)p & ((ulong)alignmentPowerOfTwo - 1)) == 0;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Align(int size, int alignmentPowerOfTwo)
            => (size + alignmentPowerOfTwo - 1) & ~(alignmentPowerOfTwo - 1);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int CeilPow2(int i)
        {
            i -= 1;
            i |= i >> 1;
            i |= i >> 2;
            i |= i >> 4;
            i |= i >> 8;
            i |= i >> 16;
            return i + 1;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Log2Floor(int value)
            => value <= 0 ? -1 : 31 - System.Numerics.BitOperations.LeadingZeroCount((uint)value);
    }
}
