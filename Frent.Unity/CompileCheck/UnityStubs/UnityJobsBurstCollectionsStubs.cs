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

namespace Unity.Burst
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Method | AttributeTargets.Assembly)]
    public sealed class BurstCompileAttribute : Attribute
    {
        public bool CompileSynchronously { get; set; }
    }

    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Property)]
    public sealed class BurstDiscardAttribute : Attribute { }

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
