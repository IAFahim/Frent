using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Frent.Core.Memory;

/// <summary>
/// Thin wrapper over the platform allocator used for every unmanaged Frent buffer.
/// </summary>
/// <remarks>
/// Buffers are 64 byte aligned on .NET 6+ so that columns line up with cache lines and SIMD loads.
/// On netstandard (Unity Mono / IL2CPP) the platform allocator alignment (at least 16 bytes) is used.
/// All memory returned is owned by the caller and must be released with <see cref="Free"/>.
/// </remarks>
internal static unsafe class NativeAlloc
{
    internal const int Alignment = 64;

    /// <summary>Total live bytes allocated through this class. Diagnostic only.</summary>
    internal static long LiveBytes;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void* Alloc(nuint bytes)
    {
        if (bytes == 0)
            return null;
        Interlocked.Add(ref LiveBytes, (long)bytes);
#if NET6_0_OR_GREATER
        return NativeMemory.AlignedAlloc(bytes, Alignment);
#else
        return (void*)Marshal.AllocHGlobal(checked((nint)bytes));
#endif
    }

    internal static void* AllocZeroed(nuint bytes)
    {
        void* ptr = Alloc(bytes);
        Clear(ptr, bytes);
        return ptr;
    }

    /// <summary>
    /// Reallocates <paramref name="ptr"/> from <paramref name="oldBytes"/> to <paramref name="newBytes"/>.
    /// Any newly exposed bytes are zeroed, matching the behaviour of <see cref="Array.Resize{T}(ref T[], int)"/>.
    /// </summary>
    internal static void* Realloc(void* ptr, nuint oldBytes, nuint newBytes)
    {
        void* next = ReallocUninitialized(ptr, oldBytes, newBytes);
        if (ptr is not null && newBytes > oldBytes)
            Clear((byte*)next + oldBytes, newBytes - oldBytes);
        return next;
    }

    /// <summary>
    /// Like <see cref="Realloc"/>, but bytes past <paramref name="oldBytes"/> are left uninitialized (they are zero when
    /// <paramref name="ptr"/> is null). Used for archetype columns and entity rows, whose rows past the live count are
    /// always written before they are read.
    /// </summary>
    /// <remarks>
    /// Not touching the new tail keeps it out of resident memory where the allocator maps large blocks on demand
    /// (for example glibc's mmap path for large blocks), so a column that just doubled costs only the rows in use.
    /// </remarks>
    internal static void* ReallocUninitialized(void* ptr, nuint oldBytes, nuint newBytes)
    {
        if (newBytes == 0)
        {
            Free(ptr, oldBytes);
            return null;
        }
        if (ptr is null)
            return AllocZeroed(newBytes);

        Interlocked.Add(ref LiveBytes, (long)newBytes - (long)oldBytes);
#if NET6_0_OR_GREATER
        void* next = NativeMemory.AlignedRealloc(ptr, newBytes, Alignment);
#else
        void* next = (void*)Marshal.ReAllocHGlobal((nint)ptr, checked((nint)newBytes));
#endif
        return next;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Free(void* ptr, nuint bytes)
    {
        if (ptr is null)
            return;
        Interlocked.Add(ref LiveBytes, -(long)bytes);
#if NET6_0_OR_GREATER
        NativeMemory.AlignedFree(ptr);
#else
        Marshal.FreeHGlobal((nint)ptr);
#endif
    }

    internal static void Clear(void* ptr, nuint bytes)
    {
        byte* p = (byte*)ptr;
        while (bytes > 0)
        {
            uint chunk = bytes > int.MaxValue ? int.MaxValue : (uint)bytes;
            Unsafe.InitBlockUnaligned(p, 0, chunk);
            p += chunk;
            bytes -= chunk;
        }
    }

    internal static void Copy(void* source, void* destination, nuint bytes)
    {
        if (bytes == 0)
            return;
        Buffer.MemoryCopy(source, destination, bytes, bytes);
    }
}
