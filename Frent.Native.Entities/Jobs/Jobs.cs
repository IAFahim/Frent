using System;
using System.Runtime.CompilerServices;
using Frent.Native;
using Unity.Collections;
using ArrayAllocator = Unity.Collections.LowLevel.Unsafe.UnsafeUtility;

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

        public static int MaxJobThreadCount => JobThreadSlots.Count;
        public static int ThreadIndexCount => JobThreadSlots.Count;

        public static bool IsExecutingJob => JobThreadSlots.State.Executing;
        public static int ThreadIndex => JobThreadSlots.Current;
    }
}

namespace Unity.Collections.LowLevel.Unsafe
{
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
        public void Complete()
        {
            if (!Inner.IsCompleted && JobThreadSlots.IsHeld) JobThreadSlots.CompleteWithoutSlot(Inner);
            else Inner.Complete();
        }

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

    public interface IJobFor
    {
        void Execute(int index);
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

    internal static unsafe class DeferredArrayPatcher<T> where T : struct
    {
        private static readonly int[] s_lengthOffsets = JobFieldOffsets.ArrayLengths<T>();

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Patch(ref T job)
        {
            int[] offsets = s_lengthOffsets;
            if (offsets.Length == 0) return;
            byte* p = (byte*)Unsafe.AsPointer(ref job);
            for (int i = 0; i < offsets.Length; i++)
            {
                int* lenPtr = (int*)(p + offsets[i]);
                if (*lenPtr != -1) continue;
                byte* field = (byte*)lenPtr - sizeof(void*);
                byte* listHeader = *(byte**)field;
                if (listHeader == null)
                {
                    *(void**)field = null;
                    *lenPtr = 0;
                    continue;
                }
                *(void**)field = *(void**)listHeader;
                *lenPtr = *(int*)(listHeader + sizeof(void*));
            }
        }
    }

    internal struct SingleJobAdapter<T> : IParallelForJob where T : struct, IJob
    {
        public T Job;

        public unsafe void Execute(int start, int end, int threadIndex)
        {
            JobScope scope = JobScope.Enter();
            try
            {
                ArrayAllocator.ArrayTempScope temp = default;
                ArrayAllocator.BeginArrayTemp(&temp);
                try
                {
                    ThreadIndexInjector<T>.Inject(ref Job);
                    DeferredArrayPatcher<T>.Patch(ref Job);
                    Job.Execute();
                }
                finally { ArrayAllocator.EndArrayTemp(&temp); }
            }
            finally { scope.Exit(); }
        }
    }

    internal struct SerialJobForAdapter<T> : IParallelForJob where T : struct, IJobFor
    {
        public T Job;

        public unsafe void Execute(int start, int end, int threadIndex)
        {
            JobScope scope = JobScope.Enter();
            try
            {
                ArrayAllocator.ArrayTempScope temp = default;
                ArrayAllocator.BeginArrayTemp(&temp);
                try
                {
                    ThreadIndexInjector<T>.Inject(ref Job);
                    DeferredArrayPatcher<T>.Patch(ref Job);
                    for (int i = start; i < end; i++) Job.Execute(i);
                }
                finally { ArrayAllocator.EndArrayTemp(&temp); }
            }
            finally { scope.Exit(); }
        }
    }

    internal struct JobForAdapter<T> : IParallelForJob where T : struct, IJobFor
    {
        public T Job;

        public void Execute(int start, int end, int threadIndex)
        {
            JobScope scope = JobScope.Enter();
            try
            {
                ThreadIndexInjector<T>.Inject(ref Job);
                DeferredArrayPatcher<T>.Patch(ref Job);
                for (int i = start; i < end; i++) Job.Execute(i);
            }
            finally { scope.Exit(); }
        }
    }

    internal struct ParallelForAdapter<T> : IParallelForJob where T : struct, IJobParallelFor
    {
        public T Job;

        public void Execute(int start, int end, int threadIndex)
        {
            JobScope scope = JobScope.Enter();
            try
            {
                ThreadIndexInjector<T>.Inject(ref Job);
                DeferredArrayPatcher<T>.Patch(ref Job);
                for (int i = start; i < end; i++) Job.Execute(i);
            }
            finally { scope.Exit(); }
        }
    }

    internal struct ParallelForBatchAdapter<T> : IParallelForJob where T : struct, IJobParallelForBatch
    {
        public T Job;

        public void Execute(int start, int end, int threadIndex)
        {
            JobScope scope = JobScope.Enter();
            try
            {
                ThreadIndexInjector<T>.Inject(ref Job);
                DeferredArrayPatcher<T>.Patch(ref Job);
                if (end > start) Job.Execute(start, end - start);
            }
            finally { scope.Exit(); }
        }
    }

    internal struct ParallelForDeferSliceAdapter<T> : IParallelForJob where T : struct, IJobParallelForDefer
    {
        public T Job;

        public void Execute(int start, int end, int threadIndex)
        {
            JobScope scope = JobScope.Enter();
            try
            {
                ThreadIndexInjector<T>.Inject(ref Job);
                for (int i = start; i < end; i++) Job.Execute(i);
            }
            finally { scope.Exit(); }
        }
    }

    internal unsafe struct ParallelForDeferAdapter<T> : IParallelForJob where T : struct, IJobParallelForDefer
    {
        public T Job;
        public int* CountPtr;
        public int InnerBatchCount;
        public int MaxThreads;

        public void Execute(int start, int end, int threadIndex)
        {
            int limit = *CountPtr;
            if (limit <= 0) return;
            DeferredArrayPatcher<T>.Patch(ref Job);
            if (MaxThreads <= 1 || limit <= InnerBatchCount)
            {
                JobScope scope = JobScope.Enter();
                try
                {
                    ThreadIndexInjector<T>.Inject(ref Job);
                    for (int i = 0; i < limit; i++) Job.Execute(i);
                }
                finally { scope.Exit(); }
                return;
            }
            var opts = new ScheduleOptions { MaxThreads = MaxThreads, MinItemsPerThread = InnerBatchCount };
            NativeJobs.Schedule(new ParallelForDeferSliceAdapter<T> { Job = Job }, limit, default, opts).Complete();
        }
    }

    public static class IJobForExtensions
    {
        public static JobHandle Schedule<T>(this T jobData, int arrayLength, JobHandle dependsOn = default) where T : struct, IJobFor
        {
            if (arrayLength <= 0) return dependsOn;
            return new JobHandle(NativeJobs.Schedule(new SerialJobForAdapter<T> { Job = jobData }, arrayLength, dependsOn.Inner, new ScheduleOptions { MaxThreads = 1 }));
        }

        public static JobHandle ScheduleByRef<T>(this ref T jobData, int arrayLength, JobHandle dependsOn = default) where T : struct, IJobFor
            => Schedule(jobData, arrayLength, dependsOn);

        public static JobHandle ScheduleParallel<T>(this T jobData, int arrayLength, int innerloopBatchCount, JobHandle dependsOn = default) where T : struct, IJobFor
        {
            if (arrayLength <= 0) return dependsOn;
            int maxT = Math.Max(1, LowLevel.Unsafe.JobsUtility.JobWorkerCount);
            var opts = new ScheduleOptions { MaxThreads = maxT, MinItemsPerThread = Math.Max(1, innerloopBatchCount) };
            return new JobHandle(NativeJobs.Schedule(new JobForAdapter<T> { Job = jobData }, arrayLength, dependsOn.Inner, opts));
        }

        public static JobHandle ScheduleParallelByRef<T>(this ref T jobData, int arrayLength, int innerloopBatchCount, JobHandle dependsOn = default) where T : struct, IJobFor
            => ScheduleParallel(jobData, arrayLength, innerloopBatchCount, dependsOn);

        public static void Run<T>(this T jobData, int arrayLength) where T : struct, IJobFor
            => RunByRef(ref jobData, arrayLength);

        public static unsafe void RunByRef<T>(this ref T jobData, int arrayLength) where T : struct, IJobFor
        {
            DeferredArrayPatcher<T>.Patch(ref jobData);
            JobScope scope = JobScope.EnterRun();
            try
            {
                ArrayAllocator.ArrayTempScope temp = default;
                ArrayAllocator.BeginArrayTemp(&temp);
                try
                {
                    ThreadIndexInjector<T>.Inject(ref jobData);
                    for (int i = 0; i < arrayLength; i++) jobData.Execute(i);
                }
                finally { ArrayAllocator.EndArrayTemp(&temp); }
            }
            catch
            {
                scope.Exit();
                throw;
            }
            scope.Exit();
        }
    }

    public static class JobExtensions
    {
        public static JobHandle Schedule<T>(this T jobData, JobHandle dependsOn = default) where T : struct, IJob
            => new JobHandle(NativeJobs.Schedule(new SingleJobAdapter<T> { Job = jobData }, 1, dependsOn.Inner, new ScheduleOptions { MaxThreads = 1 }));

        public static JobHandle ScheduleByRef<T>(this ref T jobData, JobHandle dependsOn = default) where T : struct, IJob
            => Schedule(jobData, dependsOn);

        public static void Run<T>(this T jobData) where T : struct, IJob
            => RunByRef(ref jobData);

        public static unsafe void RunByRef<T>(this ref T jobData) where T : struct, IJob
        {
            DeferredArrayPatcher<T>.Patch(ref jobData);
            JobScope scope = JobScope.EnterRun();
            try
            {
                ArrayAllocator.ArrayTempScope temp = default;
                ArrayAllocator.BeginArrayTemp(&temp);
                try
                {
                    ThreadIndexInjector<T>.Inject(ref jobData);
                    jobData.Execute();
                }
                finally { ArrayAllocator.EndArrayTemp(&temp); }
            }
            catch
            {
                scope.Exit();
                throw;
            }
            scope.Exit();
        }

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
            => RunByRef(ref jobData, arrayLength);

        public static void RunByRef<T>(this ref T jobData, int arrayLength) where T : struct, IJobParallelFor
        {
            DeferredArrayPatcher<T>.Patch(ref jobData);
            JobScope scope = JobScope.EnterRun();
            try
            {
                ThreadIndexInjector<T>.Inject(ref jobData);
                for (int i = 0; i < arrayLength; i++) jobData.Execute(i);
            }
            finally { scope.Exit(); }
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
            => Schedule(jobData, &list._data->m_length, innerloopBatchCount, dependsOn);

        public static unsafe JobHandle Schedule<T>(this T jobData, int* forEachCount, int innerloopBatchCount, JobHandle dependsOn = default)
            where T : struct, IJobParallelForDefer
        {
            int maxT = Math.Max(1, LowLevel.Unsafe.JobsUtility.JobWorkerCount);
            int minPer = Math.Max(1, innerloopBatchCount);
            if (dependsOn.IsCompleted)
            {
                int limit = *forEachCount;
                if (limit <= 0) return dependsOn;
                DeferredArrayPatcher<T>.Patch(ref jobData);
                var opts = new ScheduleOptions { MaxThreads = maxT, MinItemsPerThread = minPer };
                return new JobHandle(NativeJobs.Schedule(new ParallelForDeferSliceAdapter<T> { Job = jobData }, limit, dependsOn.Inner, opts));
            }
            return new JobHandle(NativeJobs.Schedule(new ParallelForDeferAdapter<T> { Job = jobData, CountPtr = forEachCount, InnerBatchCount = minPer, MaxThreads = maxT }, 1, dependsOn.Inner, new ScheduleOptions { MaxThreads = 1 }));
        }
    }
}
