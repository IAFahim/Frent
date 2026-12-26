using System;
using System.Runtime.CompilerServices;
using Frent.Native;
using Unity.Collections;

namespace Unity.Jobs.LowLevel.Unsafe
{
    public static class JobsUtility
    {
        private static int s_workerCount = Environment.ProcessorCount;

        public static int JobWorkerCount
        {
            get => s_workerCount;
            set => s_workerCount = value < 0 ? 0 : value;
        }

        public static int MaxJobThreadCount => Math.Min(128, Math.Max(1, Environment.ProcessorCount));

        [ThreadStatic] internal static bool s_isExecutingJob;

        public static bool IsExecutingJob => s_isExecutingJob;
    }

    [AttributeUsage(AttributeTargets.Field)]
    public sealed class NativeSetThreadIndexAttribute : Attribute
    {
    }
}

namespace Unity.Jobs
{
    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
    public sealed class RegisterGenericJobTypeAttribute : Attribute
    {
        public Type ConcreteType { get; }
        public RegisterGenericJobTypeAttribute(Type concreteType) => ConcreteType = concreteType;
    }

    public readonly struct JobHandle : IEquatable<JobHandle>
    {
        internal readonly Frent.Native.JobHandle Inner;

        internal JobHandle(Frent.Native.JobHandle inner) => Inner = inner;

        public bool IsCompleted => Inner.IsCompleted;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Complete() => Inner.Complete();

        public static void ScheduleBatchedJobs() { }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static JobHandle CombineDependencies(JobHandle job0, JobHandle job1)
            => new JobHandle(Frent.Native.JobHandle.CombineDependencies(job0.Inner, job1.Inner));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static JobHandle CombineDependencies(JobHandle job0, JobHandle job1, JobHandle job2)
            => new JobHandle(Frent.Native.JobHandle.CombineDependencies(job0.Inner, job1.Inner, job2.Inner));

        public static unsafe JobHandle CombineDependencies(NativeArray<JobHandle> jobs)
        {
            if (jobs.Length == 0) return default;
            if (jobs.Length == 1) return jobs[0];
            var raw = stackalloc Frent.Native.JobHandle[jobs.Length];
            for (int i = 0; i < jobs.Length; i++) raw[i] = jobs[i].Inner;
            return new JobHandle(Frent.Native.JobHandle.CombineDependencies(raw, jobs.Length));
        }

        public static void CompleteAll(ref JobHandle job0, ref JobHandle job1)
        {
            job0.Complete();
            job1.Complete();
        }

        public static void CompleteAll(ref JobHandle job0, ref JobHandle job1, ref JobHandle job2)
        {
            job0.Complete();
            job1.Complete();
            job2.Complete();
        }

        public static void CompleteAll(NativeArray<JobHandle> jobs)
        {
            for (int i = 0; i < jobs.Length; i++) jobs[i].Complete();
        }

        public bool Equals(JobHandle other) => Inner.Equals(other.Inner);
        public override bool Equals(object? obj) => obj is JobHandle o && Equals(o);
        public override int GetHashCode() => Inner.GetHashCode();
        public static bool operator ==(JobHandle a, JobHandle b) => a.Equals(b);
        public static bool operator !=(JobHandle a, JobHandle b) => !a.Equals(b);
    }

    public interface IJob
    {
        void Execute();
    }

    public interface IJobParallelFor
    {
        void Execute(int index);
    }

    public interface IJobParallelForBatch
    {
        void Execute(int startIndex, int count);
    }

    public interface IJobParallelForDefer
    {
        void Execute(int index);
    }

    internal struct SingleJobAdapter<T> : IParallelForJob where T : struct, IJob
    {
        public T Job;

        public void Execute(int start, int end, int threadIndex)
        {
            bool prev = LowLevel.Unsafe.JobsUtility.s_isExecutingJob;
            LowLevel.Unsafe.JobsUtility.s_isExecutingJob = true;
            try { Job.Execute(); }
            finally { LowLevel.Unsafe.JobsUtility.s_isExecutingJob = prev; }
        }
    }

    internal struct ParallelForAdapter<T> : IParallelForJob where T : struct, IJobParallelFor
    {
        public T Job;

        public void Execute(int start, int end, int threadIndex)
        {
            bool prev = LowLevel.Unsafe.JobsUtility.s_isExecutingJob;
            LowLevel.Unsafe.JobsUtility.s_isExecutingJob = true;
            try
            {
                for (int i = start; i < end; i++) Job.Execute(i);
            }
            finally { LowLevel.Unsafe.JobsUtility.s_isExecutingJob = prev; }
        }
    }

    internal struct ParallelForBatchAdapter<T> : IParallelForJob where T : struct, IJobParallelForBatch
    {
        public T Job;

        public void Execute(int start, int end, int threadIndex)
        {
            bool prev = LowLevel.Unsafe.JobsUtility.s_isExecutingJob;
            LowLevel.Unsafe.JobsUtility.s_isExecutingJob = true;
            try
            {
                if (end > start) Job.Execute(start, end - start);
            }
            finally { LowLevel.Unsafe.JobsUtility.s_isExecutingJob = prev; }
        }
    }

    internal unsafe struct ParallelForDeferAdapter<T> : IParallelForJob where T : struct, IJobParallelForDefer
    {
        public T Job;
        public int* CountPtr;

        public void Execute(int start, int end, int threadIndex)
        {
            int limit = *CountPtr;
            if (end > limit) end = limit;
            bool prev = LowLevel.Unsafe.JobsUtility.s_isExecutingJob;
            LowLevel.Unsafe.JobsUtility.s_isExecutingJob = true;
            try
            {
                for (int i = start; i < end; i++) Job.Execute(i);
            }
            finally { LowLevel.Unsafe.JobsUtility.s_isExecutingJob = prev; }
        }
    }

    public static class JobExtensions
    {
        public static JobHandle Schedule<T>(this T jobData, JobHandle dependsOn = default) where T : struct, IJob
            => new JobHandle(NativeJobs.Schedule(new SingleJobAdapter<T> { Job = jobData }, 1, dependsOn.Inner, new ScheduleOptions { MaxThreads = 1 }));

        public static JobHandle ScheduleByRef<T>(this ref T jobData, JobHandle dependsOn = default) where T : struct, IJob
            => Schedule(jobData, dependsOn);

        public static void Run<T>(this T jobData) where T : struct, IJob
            => jobData.Execute();

        public static void RunByRef<T>(this ref T jobData) where T : struct, IJob
            => jobData.Execute();

        public static JobHandle Schedule<T>(this T jobData, int arrayLength, int innerloopBatchCount, JobHandle dependsOn = default) where T : struct, IJobParallelFor
        {
            if (arrayLength <= 0) return dependsOn;
            int maxT = Math.Max(1, LowLevel.Unsafe.JobsUtility.JobWorkerCount);
            int minPer = Math.Max(1, innerloopBatchCount);
            var opts = new ScheduleOptions { MaxThreads = maxT, MinItemsPerThread = minPer };
            return new JobHandle(NativeJobs.Schedule(new ParallelForAdapter<T> { Job = jobData }, arrayLength, dependsOn.Inner, opts));
        }

        public static JobHandle ScheduleByRef<T>(this ref T jobData, int arrayLength, int innerloopBatchCount, JobHandle dependsOn = default) where T : struct, IJobParallelFor
            => Schedule(jobData, arrayLength, innerloopBatchCount, dependsOn);

        public static void Run<T>(this T jobData, int arrayLength) where T : struct, IJobParallelFor
        {
            for (int i = 0; i < arrayLength; i++) jobData.Execute(i);
        }

        public static void RunByRef<T>(this ref T jobData, int arrayLength) where T : struct, IJobParallelFor
        {
            for (int i = 0; i < arrayLength; i++) jobData.Execute(i);
        }

        public static JobHandle ScheduleBatch<T>(this T jobData, int arrayLength, int minIndicesPerJobCount, JobHandle dependsOn = default) where T : struct, IJobParallelForBatch
        {
            if (arrayLength <= 0) return dependsOn;
            int maxT = Math.Max(1, LowLevel.Unsafe.JobsUtility.JobWorkerCount);
            var opts = new ScheduleOptions { MaxThreads = maxT, MinItemsPerThread = Math.Max(1, minIndicesPerJobCount) };
            return new JobHandle(NativeJobs.Schedule(new ParallelForBatchAdapter<T> { Job = jobData }, arrayLength, dependsOn.Inner, opts));
        }

        public static unsafe JobHandle Schedule<T, U>(this T jobData, NativeList<U> list, int innerloopBatchCount, JobHandle dependsOn = default)
            where T : struct, IJobParallelForDefer
            where U : unmanaged
        {
            dependsOn.Complete();
            int n = list.Length;
            if (n <= 0) return default;
            int maxT = Math.Max(1, LowLevel.Unsafe.JobsUtility.JobWorkerCount);
            var opts = new ScheduleOptions { MaxThreads = maxT, MinItemsPerThread = Math.Max(1, innerloopBatchCount) };
            return new JobHandle(NativeJobs.Schedule(new ParallelForDeferAdapter<T> { Job = jobData, CountPtr = &list._data->Length }, n, default, opts));
        }
    }
}
