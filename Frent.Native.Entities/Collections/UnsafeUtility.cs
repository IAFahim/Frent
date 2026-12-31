using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace Unity.Collections.LowLevel.Unsafe
{
    public static unsafe class UnsafeUtility
    {
        private static long s_liveBytes;
        private static long s_liveBlocks;
        [ThreadStatic] private static ArrayTempScope* s_arrayTemp;
        private const int ArrayTempThreadShift = 31;
        private const long ArrayTempOffsetMask = int.MaxValue;

        internal struct ArrayTempLink
        {
            internal ArrayTempLink* Previous, Next;
        }

        internal struct ArrayTempScope
        {
            internal ArrayTempScope* Parent;
            internal ArrayTempLink Root;
        }

        internal static void BeginArrayTemp(ArrayTempScope* scope)
        {
            scope->Parent = s_arrayTemp;
            scope->Root.Previous = scope->Root.Next = &scope->Root;
            s_arrayTemp = scope;
        }

        internal static void EndArrayTemp(ArrayTempScope* scope)
        {
            s_arrayTemp = scope->Parent;
            while (scope->Root.Next != &scope->Root)
                Free((byte*)(scope->Root.Next + 1) + 16, Allocator.Temp);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static void* MallocArray(long size, int alignment, Allocator allocator)
        {
            var scope = allocator == Allocator.Temp ? s_arrayTemp : null;
            return scope == null ? Malloc(size, alignment, allocator) : MallocScopedArray(size, alignment, scope);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void* MallocScopedArray(long size, int alignment, ArrayTempScope* scope)
        {
            if (size <= 0) size = 1;
            int align = alignment <= 16 ? 16 : (int)BitOperations.RoundUpToPowerOf2((uint)alignment);
            int offset = (16 + sizeof(ArrayTempLink) + align - 1) & -align;
            byte* user = (byte*)NativeMemory.AlignedAlloc((nuint)(size + offset), (nuint)align) + offset;
            ((long*)user)[-2] = size;
            long owner = (long)Environment.CurrentManagedThreadId & uint.MaxValue;
            ((long*)user)[-1] = long.MinValue | (owner << ArrayTempThreadShift) | (uint)offset;
            var link = (ArrayTempLink*)(user - 16) - 1;
            var root = &scope->Root;
            link->Previous = root;
            link->Next = root->Next;
            root->Next->Previous = link;
            root->Next = link;
            Interlocked.Add(ref s_liveBytes, size);
            Interlocked.Increment(ref s_liveBlocks);
            return user;
        }

        private static long DetachArrayTemp(void* memory, long tag)
        {
            if (unchecked((int)(tag >> ArrayTempThreadShift)) != Environment.CurrentManagedThreadId)
                throw new InvalidOperationException("Job-local Temp array must be disposed on its allocating thread.");
            var link = (ArrayTempLink*)((byte*)memory - 16) - 1;
            link->Previous->Next = link->Next;
            link->Next->Previous = link->Previous;
            long offset = tag & ArrayTempOffsetMask;
            ((long*)memory)[-1] = offset;
            return offset;
        }

        internal static void DetachArrayTemp(void* memory)
        {
            long offset = ((long*)memory)[-1];
            if (offset < 0) DetachArrayTemp(memory, offset);
        }

        public static long LiveBytes => Interlocked.Read(ref s_liveBytes);
        public static long LiveBlocks => Interlocked.Read(ref s_liveBlocks);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void* Malloc(long size, int alignment, Allocator allocator)
        {
            if (size <= 0) size = 1;
            int align = alignment <= 16 ? 16 : (int)BitOperations.RoundUpToPowerOf2((uint)alignment);
            void* raw = NativeMemory.AlignedAlloc((nuint)(size + align), (nuint)align);
            byte* user = (byte*)raw + align;
            ((long*)user)[-2] = size;
            ((long*)user)[-1] = align;
            Interlocked.Add(ref s_liveBytes, size);
            Interlocked.Increment(ref s_liveBlocks);
            return user;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void* MallocTracked(long size, int alignment, Allocator allocator, int callstacksToSkip)
            => Malloc(size, alignment, allocator);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Free(void* memory, Allocator allocator)
        {
            if (memory == null) return;
            long size = ((long*)memory)[-2];
            long offset = ((long*)memory)[-1];
            if (offset < 0) offset = DetachArrayTemp(memory, offset);
            NativeMemory.AlignedFree((byte*)memory - offset);
            Interlocked.Add(ref s_liveBytes, -size);
            Interlocked.Decrement(ref s_liveBlocks);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void FreeTracked(void* memory, Allocator allocator) => Free(memory, allocator);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void MemCpy(void* destination, void* source, long size)
        {
            if (size > 0) Buffer.MemoryCopy(source, destination, size, size);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void MemMove(void* destination, void* source, long size)
        {
            if (size > 0) Buffer.MemoryCopy(source, destination, size, size);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void MemClear(void* destination, long size)
        {
            if (size > 0) NativeMemory.Clear(destination, (nuint)size);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void MemSet(void* destination, byte value, long size)
        {
            if (size > 0) NativeMemory.Fill(destination, (nuint)size, value);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int MemCmp(void* ptr1, void* ptr2, long size)
            => new ReadOnlySpan<byte>(ptr1, (int)size).SequenceCompareTo(new ReadOnlySpan<byte>(ptr2, (int)size));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int SizeOf<T>() where T : struct => System.Runtime.CompilerServices.Unsafe.SizeOf<T>();

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int AlignOf<T>() where T : struct
        {
            int size = System.Runtime.CompilerServices.Unsafe.SizeOf<T>();
            if (size >= 16) return 16;
            if (size >= 8) return 8;
            if (size >= 4) return 4;
            if (size >= 2) return 2;
            return 1;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ref TTo As<TFrom, TTo>(ref TFrom from) => ref System.Runtime.CompilerServices.Unsafe.As<TFrom, TTo>(ref from);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ref T AsRef<T>(void* ptr) where T : struct => ref System.Runtime.CompilerServices.Unsafe.AsRef<T>(ptr);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void* AddressOf<T>(ref T output) where T : struct => System.Runtime.CompilerServices.Unsafe.AsPointer(ref output);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ref T ArrayElementAsRef<T>(void* ptr, int index) where T : struct
            => ref System.Runtime.CompilerServices.Unsafe.Add(ref System.Runtime.CompilerServices.Unsafe.AsRef<T>(ptr), index);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static T ReadArrayElement<T>(void* source, int index) where T : struct
            => System.Runtime.CompilerServices.Unsafe.Add(ref System.Runtime.CompilerServices.Unsafe.AsRef<T>(source), index);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void WriteArrayElement<T>(void* destination, int index, T value) where T : struct
            => System.Runtime.CompilerServices.Unsafe.Add(ref System.Runtime.CompilerServices.Unsafe.AsRef<T>(destination), index) = value;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int SizeOf(Type type) => Marshal.SizeOf(type);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsUnmanaged<T>() => !RuntimeHelpers.IsReferenceOrContainsReferences<T>();

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsBlittable<T>() where T : struct => !RuntimeHelpers.IsReferenceOrContainsReferences<T>();

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int EnumToInt<T>(T enumValue) where T : struct, IConvertible => System.Runtime.CompilerServices.Unsafe.As<T, int>(ref enumValue);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void CopyPtrToStructure<T>(void* ptr, out T output) where T : struct
            => output = System.Runtime.CompilerServices.Unsafe.ReadUnaligned<T>(ptr);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void CopyStructureToPtr<T>(ref T input, void* ptr) where T : struct
            => System.Runtime.CompilerServices.Unsafe.WriteUnaligned(ptr, input);
    }
}
