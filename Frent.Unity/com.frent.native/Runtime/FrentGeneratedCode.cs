using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Unity.Burst;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;

namespace Frent.Native.UnityBridge
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    /// <summary>Called by generated code when the project loads: Burst code can look a component type up, but not register it.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static class FrentComponentTypes
    {
        public static void Register<T>() where T : unmanaged => Try(() => ComponentType<T>.Value);

        public static void RegisterShared<T>() where T : unmanaged => Try(() => SharedComponentType<T>.Value);

        public static void RegisterChunk<T>() where T : unmanaged => Try(() => ChunkComponentType<T>.Value);

        // one type that cannot be a component must not keep the others from loading
        static void Try(Func<ComponentType> register)
        {
            try
            {
                register();
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogException(e);
            }
        }
    }

    /// <summary>A system's <c>OnUpdate</c> as a static method, which is what Burst compiles.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public unsafe delegate void FrentSystemUpdate(void* system, FrentSystemContext* context, JobHandle* jobs);

    /// <summary>Where generated code registers the systems whose <c>OnUpdate</c> has <c>[BurstCompile]</c>.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static class FrentBurstSystems
    {
        /// <summary>Makes a <see cref="FrentSystemGroup"/> call <paramref name="update"/> as Burst code for a <typeparamref name="T"/>.</summary>
        public static void Register<T>(FrentSystemUpdate update) where T : unmanaged, IFrentJobSystem => Of<T>.Update = update;

        internal static class Of<T> where T : struct, IFrentJobSystem
        {
            // Unity calls it through a native pointer, so the delegate must never be collected.
            [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
            public static FrentSystemUpdate Update;
        }

        /// <summary>The compiled update of <typeparamref name="T"/>, or null when it has no <c>[BurstCompile]</c>.</summary>
        internal static unsafe void* Compile<T>() where T : struct, IFrentJobSystem
            => Of<T>.Update == null ? null : (void*)BurstCompiler.CompileFunctionPointer(Of<T>.Update).Value;

        internal static unsafe JobHandle Run<T>(void* update, ref T system, ref FrentSystemContext context) where T : struct, IFrentJobSystem
        {
            // the system lives in a class, which the garbage collector may move; the copy on the stack stays put
            T copy = system;
            FrentSystemContext own = context;
            JobHandle jobs = default;
            ((delegate* unmanaged[Cdecl]<void*, FrentSystemContext*, JobHandle*, void>)update)(UnsafeUtility.AddressOf(ref copy), &own, &jobs);
            system = copy;
            context = own;
            return jobs;
        }
    }
}
