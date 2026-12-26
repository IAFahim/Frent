using System.Runtime.InteropServices;
using AOT;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace Frent.Native.UnityBridge
{
    /// <summary>Where a <see cref="FrentUnityAllocator"/> takes the world's 2 MiB chunk slabs and big tables from.</summary>
    public enum FrentHugePages
    {
        /// <summary><see cref="On"/> in the Linux Editor and Linux players (desktop and server), <see cref="Off"/> elsewhere.</summary>
        Auto = 0,
        /// <summary>
        /// Requests with 2 MiB alignment (the core's 2 MiB chunk slabs and its tables of 2 MiB or more) go to
        /// <see cref="NativeAllocator.Default"/>, which returns 2 MiB-aligned blocks and, on Linux, advises them as
        /// transparent huge pages (<c>madvise(MADV_HUGEPAGE)</c>). Everything else still goes to
        /// <c>UnsafeUtility.Malloc(Persistent)</c>. On other systems this only buys the alignment, at the cost of up to
        /// 2 MiB of extra address space per slab (committed memory on Windows).
        /// </summary>
        On = 1,
        /// <summary>Every request goes to <c>UnsafeUtility.Malloc(Persistent)</c> (the only behaviour before 0.2).</summary>
        Off = 2,
    }

    [BurstCompile]
    public static unsafe class FrentUnityAllocatorFunctions
    {
        /// <summary>Requests aligned to this or more are slab-sized; see <see cref="FrentHugePages.On"/>.</summary>
        public const int HugePageBytes = 2 * 1024 * 1024;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void* AllocateDelegate(nuint size, nuint alignment);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void FreeDelegate(void* memory, nuint size, nuint alignment);

        [BurstCompile]
        [MonoPInvokeCallback(typeof(AllocateDelegate))]
        public static void* Allocate(nuint size, nuint alignment)
        {
            return UnsafeUtility.Malloc((long)size, (int)alignment, Allocator.Persistent);
        }

        [BurstCompile]
        [MonoPInvokeCallback(typeof(FreeDelegate))]
        public static void Free(void* memory, nuint size, nuint alignment)
        {
            UnsafeUtility.Free(memory, Allocator.Persistent);
        }

        // The FrentHugePages.On pair. The core frees a block with the alignment it allocated it with (slabs keep theirs,
        // tables recompute it from the same byte count), so the alignment alone says which allocator owns a block. Only
        // the main thread asks for 2 MiB alignment (structural changes); command buffers in jobs never do.

        [BurstCompile]
        [MonoPInvokeCallback(typeof(AllocateDelegate))]
        public static void* AllocateWithHugePages(nuint size, nuint alignment)
        {
            if (alignment >= HugePageBytes)
            {
                NativeAllocator slabs = FrentHugePageSlabs.Allocator.Data;
                if (slabs.Allocate != null)
                    return slabs.Allocate(size, alignment);
            }
            return UnsafeUtility.Malloc((long)size, (int)alignment, Allocator.Persistent);
        }

        [BurstCompile]
        [MonoPInvokeCallback(typeof(FreeDelegate))]
        public static void FreeWithHugePages(void* memory, nuint size, nuint alignment)
        {
            if (alignment >= HugePageBytes)
            {
                NativeAllocator slabs = FrentHugePageSlabs.Allocator.Data;
                if (slabs.Free != null)
                {
                    slabs.Free(memory, size, alignment);
                    return;
                }
            }
            UnsafeUtility.Free(memory, Allocator.Persistent);
        }
    }

    /// <summary>
    /// The allocator that <see cref="FrentHugePages.On"/> sends slab-sized requests to, readable from Burst code. Set once
    /// per domain, by the first <see cref="FrentUnityAllocator"/> created with huge pages, to
    /// <see cref="NativeAllocator.Default"/> (whose functions carry <c>[AOT.MonoPInvokeCallback]</c> for IL2CPP), and never
    /// cleared, so a block is always freed by the allocator that made it.
    /// </summary>
    public static class FrentHugePageSlabs
    {
        sealed class Context { }
        sealed class AllocatorKey { }

        public static readonly SharedStatic<NativeAllocator> Allocator = SharedStatic<NativeAllocator>.GetOrCreate<Context, AllocatorKey>();

        internal static void EnsureSet()
        {
            if (!Allocator.Data.IsValid)
                Allocator.Data = NativeAllocator.Default;
        }
    }

    /// <summary>Unity's persistent memory as the allocator of Frent worlds. <see cref="FrentWorlds.Create"/> uses it for you.</summary>
    public sealed unsafe class FrentUnityAllocator
    {
        // Worlds call these through native pointers for as long as they live, so the delegates must never be collected.
        [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly FrentUnityAllocatorFunctions.AllocateDelegate s_allocate = FrentUnityAllocatorFunctions.Allocate;
        [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly FrentUnityAllocatorFunctions.FreeDelegate s_free = FrentUnityAllocatorFunctions.Free;
        [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly FrentUnityAllocatorFunctions.AllocateDelegate s_allocateWithHugePages = FrentUnityAllocatorFunctions.AllocateWithHugePages;
        [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly FrentUnityAllocatorFunctions.FreeDelegate s_freeWithHugePages = FrentUnityAllocatorFunctions.FreeWithHugePages;

        readonly FunctionPointer<FrentUnityAllocatorFunctions.AllocateDelegate> allocatePointer;
        readonly FunctionPointer<FrentUnityAllocatorFunctions.FreeDelegate> freePointer;

        /// <summary>An allocator with <see cref="FrentHugePages.Auto"/>.</summary>
        public FrentUnityAllocator() : this(FrentHugePages.Auto) { }

        public FrentUnityAllocator(FrentHugePages hugePages)
        {
            UsesHugePages = Resolve(hugePages);
            if (UsesHugePages)
                FrentHugePageSlabs.EnsureSet();
            allocatePointer = BurstCompiler.CompileFunctionPointer(UsesHugePages ? s_allocateWithHugePages : s_allocate);
            freePointer = BurstCompiler.CompileFunctionPointer(UsesHugePages ? s_freeWithHugePages : s_free);
        }

        /// <summary>True when slab-sized requests go to <see cref="NativeAllocator.Default"/> (<see cref="FrentHugePages.On"/>, or <see cref="FrentHugePages.Auto"/> on Linux).</summary>
        public bool UsesHugePages { get; }

        /// <summary>What <see cref="FrentHugePages.Auto"/> means in this build: true in the Linux Editor and Linux players.</summary>
        public static bool HugePagesByDefault
        {
            get
            {
#if UNITY_EDITOR_LINUX || UNITY_STANDALONE_LINUX || UNITY_SERVER
                // The define says what the build targets; the runtime check keeps a Linux build target in a Windows or
                // macOS Editor (and a Windows or macOS dedicated server) on UnsafeUtility.Malloc.
                return RuntimeInformation.IsOSPlatform(OSPlatform.Linux);
#else
                return false;
#endif
            }
        }

        static bool Resolve(FrentHugePages hugePages)
        {
            switch (hugePages)
            {
                case FrentHugePages.On: return true;
                case FrentHugePages.Off: return false;
                default: return HugePagesByDefault;
            }
        }

        public NativeAllocator Value => new NativeAllocator
        {
            Allocate = (delegate* unmanaged[Cdecl]<nuint, nuint, void*>)(void*)allocatePointer.Value,
            Free = (delegate* unmanaged[Cdecl]<void*, nuint, nuint, void>)(void*)freePointer.Value,
        };

        /// <summary>Creates a world in this allocator's memory and lists it in <see cref="FrentWorlds"/>.</summary>
        public NativeWorld CreateWorld(int initialEntityCapacity, string name = "World")
        {
            NativeWorld world = NativeWorld.Create(initialEntityCapacity, Value);
            FrentWorlds.Add(in world, name);
            return world;
        }
    }
}
