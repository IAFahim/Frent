using System;

namespace Unity.Jobs
{
    public interface IJob { void Execute(); }

    public interface IJobParallelFor { void Execute(int index); }

    public struct JobHandle
    {
        public void Complete() => throw new NotImplementedException();
        public bool IsCompleted => throw new NotImplementedException();
        public static JobHandle CombineDependencies(JobHandle job0, JobHandle job1) => throw new NotImplementedException();
        public static JobHandle CombineDependencies(JobHandle job0, JobHandle job1, JobHandle job2) => throw new NotImplementedException();
        public static void ScheduleBatchedJobs() => throw new NotImplementedException();
    }

    public static class IJobExtensions
    {
        public static JobHandle Schedule<T>(this T jobData, JobHandle dependsOn = default) where T : struct, IJob => throw new NotImplementedException();
        public static void Run<T>(this T jobData) where T : struct, IJob => throw new NotImplementedException();
    }

    public static class IJobParallelForExtensions
    {
        public static JobHandle Schedule<T>(this T jobData, int arrayLength, int innerloopBatchCount, JobHandle dependsOn = default) where T : struct, IJobParallelFor => throw new NotImplementedException();
        public static void Run<T>(this T jobData, int arrayLength) where T : struct, IJobParallelFor => throw new NotImplementedException();
    }

    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
    public sealed class RegisterGenericJobTypeAttribute : Attribute
    {
        public RegisterGenericJobTypeAttribute(Type type) { }
    }
}

namespace Unity.Jobs.LowLevel.Unsafe
{
    // Unity.Jobs.LowLevel.Unsafe.JobsUtility: only the members the glue calls.
    public static class JobsUtility
    {
        public static int JobWorkerCount
        {
            get => throw new NotImplementedException();
            set => throw new NotImplementedException();
        }
    }
}

namespace Unity.Burst
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Method | AttributeTargets.Assembly)]
    public sealed class BurstCompileAttribute : Attribute
    {
        public bool CompileSynchronously { get; set; }
    }

    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Property)]
    public sealed class BurstDiscardAttribute : Attribute { }

    // Unity.Burst.NoAliasAttribute: parameters, fields, return values, structs.
    [AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Field | AttributeTargets.ReturnValue | AttributeTargets.Struct | AttributeTargets.Method)]
    public sealed class NoAliasAttribute : Attribute { }

    // Unity.Burst.SharedStatic<T>: only the members the glue calls.
    public readonly unsafe struct SharedStatic<T> where T : struct
    {
        public ref T Data => throw new NotImplementedException();
        public void* UnsafeDataPointer => throw new NotImplementedException();
        public static SharedStatic<T> GetOrCreate<TContext>(uint alignment = 0) => throw new NotImplementedException();
        public static SharedStatic<T> GetOrCreate<TContext, TSubContext>(uint alignment = 0) => throw new NotImplementedException();
    }

    public struct FunctionPointer<T>
    {
        public IntPtr Value => throw new NotImplementedException();
        public bool IsCreated => throw new NotImplementedException();
        public T Invoke => throw new NotImplementedException();
    }

    public sealed class BurstCompilerOptions { public bool EnableBurstCompileSynchronously { get => throw new NotImplementedException(); set => throw new NotImplementedException(); } }

    public static class BurstCompiler
    {
        public static bool IsEnabled => throw new NotImplementedException();
        public static BurstCompilerOptions Options => throw new NotImplementedException();
        public static FunctionPointer<T> CompileFunctionPointer<T>(T delegateMethod) where T : class => throw new NotImplementedException();
    }
}

namespace Unity.Collections
{
    public enum Allocator
    {
        Invalid = 0,
        None = 1,
        Temp = 2,
        TempJob = 3,
        Persistent = 4,
        AudioKernel = 5,
    }

    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Parameter | AttributeTargets.ReturnValue)]
    public sealed class ReadOnlyAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Field)]
    public sealed class NativeDisableParallelForRestrictionAttribute : Attribute { }
}

namespace Unity.Collections.LowLevel.Unsafe
{
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class NativeDisableUnsafePtrRestrictionAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Struct)]
    public sealed class NativeContainerAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Field)]
    public sealed class NativeSetThreadIndexAttribute : Attribute { }

    public enum EnforceJobResult
    {
        AllJobsAlreadySynced = 0,
        DidSyncRunningJobs = 1,
        HandleWasAlreadyDeallocated = 2,
    }

    // Unity.Collections.LowLevel.Unsafe.AtomicSafetyHandle: only the public static members the glue calls.
    public struct AtomicSafetyHandle
    {
        public static AtomicSafetyHandle Create() => throw new NotImplementedException();
        public static void Release(AtomicSafetyHandle handle) => throw new NotImplementedException();
        public static void CheckReadAndThrow(AtomicSafetyHandle handle) => throw new NotImplementedException();
        public static void CheckWriteAndThrow(AtomicSafetyHandle handle) => throw new NotImplementedException();
        public static void CheckDeallocateAndThrow(AtomicSafetyHandle handle) => throw new NotImplementedException();
        public static void CheckExistsAndThrow(AtomicSafetyHandle handle) => throw new NotImplementedException();
        public static EnforceJobResult EnforceAllBufferJobsHaveCompletedAndRelease(AtomicSafetyHandle handle) => throw new NotImplementedException();
        public static int NewStaticSafetyId<T>() => throw new NotImplementedException();
        public static void SetStaticSafetyId(ref AtomicSafetyHandle handle, int staticSafetyId) => throw new NotImplementedException();
    }

    public static unsafe class UnsafeUtility
    {
        public static void* Malloc(long size, int alignment, Allocator allocator) => throw new NotImplementedException();
        public static void Free(void* memory, Allocator allocator) => throw new NotImplementedException();
        public static void MemCpy(void* destination, void* source, long size) => throw new NotImplementedException();
        public static void MemClear(void* destination, long size) => throw new NotImplementedException();
        public static void* AddressOf<T>(ref T output) where T : struct => throw new NotImplementedException();
        public static int SizeOf<T>() where T : struct => throw new NotImplementedException();
        public static int AlignOf<T>() where T : struct => throw new NotImplementedException();
    }
}

namespace Unity.Scripting.LifecycleManagement
{
    // Unity 7: every type with statics says whether they start over with each play session.
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Field)]
    public sealed class AutoStaticsCleanupAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Field)]
    public sealed class NoAutoStaticsCleanupAttribute : Attribute { }
}

namespace Unity.Profiling
{
    public readonly struct ProfilerMarker
    {
        public ProfilerMarker(string name) { }
        public void Begin() { }
        public void End() { }
        public AutoScope Auto() => default;
        public readonly struct AutoScope : IDisposable { public void Dispose() { } }
    }
}

namespace Unity.Mathematics
{
#pragma warning disable CS8981
    public struct float3 { public float x, y, z; public float3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; } }
    public struct float4 { public float x, y, z, w; public float4(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; } }
    public struct quaternion { public float4 value; public quaternion(float x, float y, float z, float w) { value = new float4(x, y, z, w); } }
    public struct float4x4 { public float4 c0, c1, c2, c3; public float4x4(float4 c0, float4 c1, float4 c2, float4 c3) { this.c0 = c0; this.c1 = c1; this.c2 = c2; this.c3 = c3; } }
#pragma warning restore CS8981
}
