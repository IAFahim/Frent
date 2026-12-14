using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace Frent.Native
{
    /// <summary>Raw memory helpers. Pure pointer code (Burst friendly) on netstandard2.1; intrinsics on .NET 8+.</summary>
    internal static unsafe class Mem
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void* Alloc(in NativeAllocator a, long size, int align = 16)
        {
            void* p = a.Allocate((nuint)size, (nuint)align);
            if (p == null) ThrowOom();
            return p;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Free(in NativeAllocator a, void* p, long size, int align = 16)
        {
            if (p != null) a.Free(p, (nuint)size, (nuint)align);
        }

        public static void* AllocZeroed(in NativeAllocator a, long size, int align = 16)
        {
            void* p = Alloc(a, size, align);
            Clear(p, size);
            return p;
        }

        /// <summary>Grows a block, copying <paramref name="usedBytes"/> bytes and freeing the old block.</summary>
        public static void* Realloc(in NativeAllocator a, void* old, long oldSize, long newSize, long usedBytes, int align = 16)
        {
            void* p = Alloc(a, newSize, align);
            if (old != null)
            {
                Copy(p, old, usedBytes);
                Free(a, old, oldSize, align);
            }
            return p;
        }

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowOom() => throw new OutOfMemoryException("Frent.Native: native allocation failed.");

        /// <summary>Copies a small block (component row). Sizes are usually 4..64 bytes.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void CopySmall(void* dst, void* src, int size)
        {
            byte* d = (byte*)dst, s = (byte*)src;
            while (size >= 8)
            {
                *(ulong*)d = *(ulong*)s;
                d += 8; s += 8; size -= 8;
            }
            if (size >= 4)
            {
                *(uint*)d = *(uint*)s;
                d += 4; s += 4; size -= 4;
            }
            while (size > 0)
            {
                *d++ = *s++;
                size--;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Copy(void* dst, void* src, long size)
        {
#if NET5_0_OR_GREATER
            Buffer.MemoryCopy(src, dst, size, size);
#else
            byte* d = (byte*)dst, s = (byte*)src;
            while (size >= 32)
            {
                ((ulong*)d)[0] = ((ulong*)s)[0];
                ((ulong*)d)[1] = ((ulong*)s)[1];
                ((ulong*)d)[2] = ((ulong*)s)[2];
                ((ulong*)d)[3] = ((ulong*)s)[3];
                d += 32; s += 32; size -= 32;
            }
            CopySmall(d, s, (int)size);
#endif
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Clear(void* dst, long size)
        {
#if NET5_0_OR_GREATER
            Unsafe.InitBlockUnaligned(dst, 0, (uint)size);
#else
            byte* d = (byte*)dst;
            while (size >= 8)
            {
                *(ulong*)d = 0;
                d += 8; size -= 8;
            }
            while (size > 0)
            {
                *d++ = 0;
                size--;
            }
#endif
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int AlignUp(int value, int align) => (value + align - 1) & ~(align - 1);

        /// <summary>Rounds a pointer up to 8 bytes.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void* AlignUp8(void* p) => (void*)(((nuint)p + 7) & ~(nuint)7);
    }

    /// <summary>
    /// Safety checks for job-callable code. Compiled in only with FRENT_NATIVE_CHECKS (Debug builds), so release
    /// builds have no branches. Messages are constant strings (Burst requirement).
    /// </summary>
    internal static class Checks
    {
        [Conditional("FRENT_NATIVE_CHECKS")]
        public static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}

#if !NET5_0_OR_GREATER
namespace System.Runtime.CompilerServices
{
    /// <summary>Polyfill so <c>[SkipLocalsInit]</c> compiles on netstandard2.1 (the compiler recognizes it by name).</summary>
    [AttributeUsage(AttributeTargets.Module | AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Interface
        | AttributeTargets.Constructor | AttributeTargets.Method | AttributeTargets.Property | AttributeTargets.Event, Inherited = false)]
    internal sealed class SkipLocalsInitAttribute : Attribute { }
}
#endif
