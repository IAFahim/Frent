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

    public static class BurstCompiler
    {
        public static bool IsEnabled => throw new NotImplementedException();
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
        public AutoScope Auto() => default;
        public readonly struct AutoScope : IDisposable { public void Dispose() { } }
    }
}
