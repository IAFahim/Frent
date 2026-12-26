using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace Frent.Native
{
    /// <summary>
    /// A blittable allocator made of two unmanaged function pointers. Every native allocation of a world or command buffer
    /// goes through the allocator it was created with, so job code never calls a managed allocation API.
    /// Unity glue can supply Burst-compiled function pointers that wrap <c>UnsafeUtility.Malloc/Free</c>.
    /// </summary>
    public unsafe struct NativeAllocator
    {
        /// <summary>Allocates <c>size</c> bytes aligned to <c>alignment</c> (a power of two up to 64). Returns null on failure.</summary>
        public delegate* unmanaged[Cdecl]<nuint, nuint, void*> Allocate;

        /// <summary>Frees a block returned by <see cref="Allocate"/>; receives the original size and alignment.</summary>
        public delegate* unmanaged[Cdecl]<void*, nuint, nuint, void> Free;

        /// <summary>True when both function pointers are set.</summary>
        public bool IsValid => Allocate != null && Free != null;

        /// <summary>
        /// The default allocator: <c>NativeMemory.AlignedAlloc</c> on .NET 8+, <c>Marshal.AllocHGlobal</c> with manual alignment
        /// on netstandard2.1. It tracks live bytes in <see cref="DefaultLiveBytes"/>. On Linux, blocks of 2 MiB or more that are
        /// requested with 2 MiB alignment (chunk slabs) are advised as transparent huge pages (<c>madvise(MADV_HUGEPAGE)</c>),
        /// which cuts first-touch page-fault cost and TLB misses.
        /// </summary>
        public static NativeAllocator Default => DefaultAllocatorImpl.Instance;

        /// <summary>Bytes currently allocated (and not yet freed) through <see cref="Default"/>, process-wide.</summary>
        public static long DefaultLiveBytes => Interlocked.Read(ref DefaultAllocatorImpl.LiveBytes);

        /// <summary>Number of blocks currently allocated through <see cref="Default"/>, process-wide.</summary>
        public static long DefaultLiveBlocks => Interlocked.Read(ref DefaultAllocatorImpl.LiveBlocks);
    }

    internal static unsafe class DefaultAllocatorImpl
    {
        internal static long LiveBytes;
        internal static long LiveBlocks;

        private const int HugePage = 2 * 1024 * 1024;
        private const int MADV_HUGEPAGE = 14;
        private static readonly bool s_linux = RuntimeInformation.IsOSPlatform(OSPlatform.Linux);
        // 0: try "libc" (.NET and Mono's dllmap resolve it); 1: "libc" did not resolve, try "libc.so.6", glibc's soname (a
        // runtime that probes "libc" and "libc.so" as given, as an IL2CPP player may, fails on glibc systems, where
        // "libc.so" is a linker script); 2: neither resolved, no hint.
        private static int s_madviseState;

        [DllImport("libc", EntryPoint = "madvise")]
        private static extern int madvise(void* addr, nuint length, int advice);

        [DllImport("libc.so.6", EntryPoint = "madvise")]
        private static extern int madviseGlibc(void* addr, nuint length, int advice);

        private static void AdviseHuge(void* p, nuint size, nuint alignment)
        {
            if (!s_linux || alignment < HugePage || size < HugePage || s_madviseState == 2) return;
            if (s_madviseState == 0)
            {
                try { madvise(p, size, MADV_HUGEPAGE); return; }
                catch (Exception) { s_madviseState = 1; }
            }
            try { madviseGlibc(p, size, MADV_HUGEPAGE); }
            catch (Exception) { s_madviseState = 2; } // no libc by either name (e.g. musl): just skip the hint
        }

        internal static readonly NativeAllocator Instance = Create();

#if NET5_0_OR_GREATER
        private static NativeAllocator Create()
        {
            NativeAllocator a;
            a.Allocate = &Alloc;
            a.Free = &FreeImpl;
            return a;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static void* Alloc(nuint size, nuint alignment)
        {
            if (alignment < 16) alignment = 16;
            void* p = NativeMemory.AlignedAlloc(size == 0 ? 1 : size, alignment);
            if (p != null) AdviseHuge(p, size, alignment);
            Interlocked.Add(ref LiveBytes, (long)size);
            Interlocked.Increment(ref LiveBlocks);
            return p;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static void FreeImpl(void* ptr, nuint size, nuint alignment)
        {
            if (ptr == null) return;
            NativeMemory.AlignedFree(ptr);
            Interlocked.Add(ref LiveBytes, -(long)size);
            Interlocked.Decrement(ref LiveBlocks);
        }
#else
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void* AllocFn(nuint size, nuint alignment);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void FreeFn(void* ptr, nuint size, nuint alignment);

        // Kept alive for the lifetime of the process.
        private static AllocFn? s_alloc;
        private static FreeFn? s_free;

        private static NativeAllocator Create()
        {
            s_alloc = Alloc;
            s_free = FreeImpl;
            NativeAllocator a;
            a.Allocate = (delegate* unmanaged[Cdecl]<nuint, nuint, void*>)Marshal.GetFunctionPointerForDelegate(s_alloc);
            a.Free = (delegate* unmanaged[Cdecl]<void*, nuint, nuint, void>)Marshal.GetFunctionPointerForDelegate(s_free);
            return a;
        }

        [AOT.MonoPInvokeCallback(typeof(AllocFn))]
        private static void* Alloc(nuint size, nuint alignment)
        {
            if (alignment < 16) alignment = 16;
            // [original pointer][padding][aligned block]
            byte* raw = (byte*)Marshal.AllocHGlobal((IntPtr)(long)(size + alignment + (nuint)sizeof(void*)));
            if (raw == null) return null;
            nuint addr = ((nuint)(raw + sizeof(void*)) + alignment - 1) & ~(alignment - 1);
            ((void**)addr)[-1] = raw;
            AdviseHuge((void*)addr, size, alignment);
            Interlocked.Add(ref LiveBytes, (long)size);
            Interlocked.Increment(ref LiveBlocks);
            return (void*)addr;
        }

        [AOT.MonoPInvokeCallback(typeof(FreeFn))]
        private static void FreeImpl(void* ptr, nuint size, nuint alignment)
        {
            if (ptr == null) return;
            Marshal.FreeHGlobal((IntPtr)((void**)ptr)[-1]);
            Interlocked.Add(ref LiveBytes, -(long)size);
            Interlocked.Decrement(ref LiveBlocks);
        }
#endif
    }
}

#if !NET5_0_OR_GREATER || FRENT_BURST
namespace AOT
{
    [System.AttributeUsage(System.AttributeTargets.Method)]
    internal sealed class MonoPInvokeCallbackAttribute : System.Attribute
    {
        public MonoPInvokeCallbackAttribute(System.Type delegateType) { }
    }
}
#endif
