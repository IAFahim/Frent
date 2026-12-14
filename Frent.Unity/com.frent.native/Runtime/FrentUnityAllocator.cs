using System.Runtime.InteropServices;
using AOT;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace Frent.Native.UnityBridge
{
    [BurstCompile]
    public static unsafe class FrentUnityAllocatorFunctions
    {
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
    }

    public sealed unsafe class FrentUnityAllocator
    {
        readonly FrentUnityAllocatorFunctions.AllocateDelegate allocateDelegateKeptAlive;
        readonly FrentUnityAllocatorFunctions.FreeDelegate freeDelegateKeptAlive;
        readonly FunctionPointer<FrentUnityAllocatorFunctions.AllocateDelegate> allocatePointer;
        readonly FunctionPointer<FrentUnityAllocatorFunctions.FreeDelegate> freePointer;

        public FrentUnityAllocator()
        {
            allocateDelegateKeptAlive = FrentUnityAllocatorFunctions.Allocate;
            freeDelegateKeptAlive = FrentUnityAllocatorFunctions.Free;
            allocatePointer = BurstCompiler.CompileFunctionPointer(allocateDelegateKeptAlive);
            freePointer = BurstCompiler.CompileFunctionPointer(freeDelegateKeptAlive);
        }

        public NativeAllocator Value => new NativeAllocator
        {
            Allocate = (delegate* unmanaged[Cdecl]<nuint, nuint, void*>)(void*)allocatePointer.Value,
            Free = (delegate* unmanaged[Cdecl]<void*, nuint, nuint, void>)(void*)freePointer.Value,
        };

        public NativeWorld CreateWorld(int initialEntityCapacity)
        {
            return NativeWorld.Create(initialEntityCapacity, Value);
        }
    }
}
