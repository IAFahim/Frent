using System;
using System.Diagnostics;
using System.Threading;
using NUnit.Framework;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Jobs.LowLevel.Unsafe;

namespace UnityCompatTests
{
    [NonParallelizable]
    public unsafe class DeferredSingleBatchTests
    {
        private static void WaitFor(ref int flag)
        {
            long deadline = Stopwatch.GetTimestamp() + 5 * Stopwatch.Frequency;
            SpinWait spin = default;
            while (Volatile.Read(ref flag) == 0)
            {
                if (Stopwatch.GetTimestamp() >= deadline) throw new TimeoutException("Deferred job handshake timed out");
                spin.SpinOnce();
            }
        }

        private struct GateJob : IJob
        {
            public int* Gate;
            public void Execute() => WaitFor(ref *Gate);
        }

        private struct SingleBatchJob : IJobParallelForDefer
        {
            public NativeArray<int> Input;
            public NativeArray<int> Output;
            [NativeSetThreadIndex] public int ThreadIndex;
            public void Execute(int index)
            {
                if (!JobsUtility.IsExecutingJob || ThreadIndex != JobsUtility.ThreadIndex || (uint)ThreadIndex >= (uint)JobsUtility.ThreadIndexCount)
                    throw new InvalidOperationException("Job context was not set");
                Output[index] = Input[index] * 2;
            }
        }

        [Test]
        public void PendingSingleBatchThenCompletedSingleBatch_ReusesWarmPoolWithZeroAllocation()
        {
            int previousWorkers = JobsUtility.JobWorkerCount;
            JobsUtility.JobWorkerCount = 2;
            long liveBefore = UnsafeUtility.LiveBlocks;
            long allocated;
            try
            {
                using var list = new NativeList<int>(1, Allocator.TempJob);
                list.Add(7);
                using var output = new NativeArray<int>(1, Allocator.TempJob);
                var job = new SingleBatchJob { Input = list.AsDeferredJobArray(), Output = output, ThreadIndex = -1 };
                for (int i = 0; i < 20; i++)
                {
                    int gate = 0;
                    JobHandle dependency = default;
                    JobHandle handle = default;
                    try
                    {
                        dependency = new GateJob { Gate = &gate }.Schedule();
                        Assert.That(dependency.IsCompleted, Is.False);
                        handle = job.Schedule(list, 1, dependency);
                    }
                    finally
                    {
                        Volatile.Write(ref gate, 1);
                        try { handle.Complete(); } finally { dependency.Complete(); }
                    }
                    Assert.That(output[0], Is.EqualTo(14));
                }
                output[0] = 0;
                _ = GC.GetAllocatedBytesForCurrentThread();
                long before = GC.GetAllocatedBytesForCurrentThread();
                job.Schedule(list, 1).Complete();
                allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                Assert.That(output[0], Is.EqualTo(14));
            }
            finally { JobsUtility.JobWorkerCount = previousWorkers; }
            TestContext.WriteLine($"pending=20 completed=1 allocated={allocated}B");
            Assert.That(UnsafeUtility.LiveBlocks, Is.EqualTo(liveBefore));
            Assert.That(allocated, Is.Zero);
        }

        private struct CapturedCountJob : IJobParallelForDefer
        {
            public NativeArray<int> Output;
            public int* Gate;
            public void Execute(int index)
            {
                if (Gate != null) WaitFor(ref *Gate);
                Output[index] = index + 1;
            }
        }

        [Test]
        public void CompletedSingleWorker_UsesScheduleTimeCountAfterCallerChangesIt()
        {
            int previousWorkers = JobsUtility.JobWorkerCount;
            JobsUtility.JobWorkerCount = 1;
            try
            {
                using var output = new NativeArray<int>(6, Allocator.TempJob);
                int gate = 0;
                int count = 3;
                JobHandle handle = default;
                try
                {
                    handle = new CapturedCountJob { Output = output, Gate = &gate }.Schedule(&count, 1);
                    Volatile.Write(ref count, 6);
                }
                finally
                {
                    Volatile.Write(ref gate, 1);
                    handle.Complete();
                }
                for (int i = 0; i < output.Length; i++)
                    Assert.That(output[i], Is.EqualTo(i < 3 ? i + 1 : 0));
            }
            finally { JobsUtility.JobWorkerCount = previousWorkers; }
        }

        [Test]
        public void PendingSingleWorker_UsesCountWrittenAfterSchedule_AndCompletedEmptyIsNoOp()
        {
            int previousWorkers = JobsUtility.JobWorkerCount;
            JobsUtility.JobWorkerCount = 1;
            try
            {
                using var output = new NativeArray<int>(6, Allocator.TempJob);
                var job = new CapturedCountJob { Output = output };
                int count = 0;
                Assert.That(job.Schedule(&count, 1), Is.EqualTo(default(JobHandle)));
                count = -1;
                Assert.That(job.Schedule(&count, 1), Is.EqualTo(default(JobHandle)));
                Assert.That(output.ToArray(), Is.All.EqualTo(0));
                int gate = 0;
                JobHandle dependency = default;
                JobHandle handle = default;
                try
                {
                    dependency = new GateJob { Gate = &gate }.Schedule();
                    Assert.That(dependency.IsCompleted, Is.False);
                    handle = job.Schedule(&count, 1, dependency);
                    Volatile.Write(ref count, 3);
                }
                finally
                {
                    Volatile.Write(ref gate, 1);
                    try { handle.Complete(); } finally { dependency.Complete(); }
                }
                for (int i = 0; i < output.Length; i++)
                    Assert.That(output[i], Is.EqualTo(i < 3 ? i + 1 : 0));
            }
            finally { JobsUtility.JobWorkerCount = previousWorkers; }
        }

        private struct ParallelDeferJob : IJobParallelForDefer
        {
            public NativeArray<int> Input;
            public NativeArray<int> Output;
            public int* Handshake;
            public void Execute(int index)
            {
                Output[index] = Input[index] * 2;
                int tid = Environment.CurrentManagedThreadId;
                int first = Interlocked.CompareExchange(ref Handshake[0], tid, 0);
                if (first == 0)
                {
                    Volatile.Write(ref Handshake[2], JobsUtility.ThreadIndex);
                    Volatile.Write(ref Handshake[4], 1);
                    WaitFor(ref Handshake[5]);
                }
                else if (tid != first && Interlocked.CompareExchange(ref Handshake[1], tid, 0) == 0)
                {
                    Volatile.Write(ref Handshake[3], JobsUtility.ThreadIndex);
                    Volatile.Write(ref Handshake[5], 1);
                    WaitFor(ref Handshake[4]);
                }
            }
        }

        [Test]
        public void CompletedParallelBatch_PreservesOverlappingWorkersAndDeferredArray()
        {
            const int size = 4096;
            int previousWorkers = JobsUtility.JobWorkerCount;
            JobsUtility.JobWorkerCount = 2;
            try
            {
                using var list = new NativeList<int>(size, Allocator.TempJob);
                for (int i = 0; i < size; i++) list.Add(i + 1);
                using var output = new NativeArray<int>(size, Allocator.TempJob);
                int* handshake = stackalloc int[6];
                for (int i = 0; i < 6; i++) handshake[i] = 0;
                new ParallelDeferJob { Input = list.AsDeferredJobArray(), Output = output, Handshake = handshake }.Schedule(list, 64).Complete();
                for (int i = 0; i < size; i++) Assert.That(output[i], Is.EqualTo((i + 1) * 2));
                Assert.That(handshake[0], Is.Positive);
                Assert.That(handshake[1], Is.Positive);
                Assert.That(handshake[0], Is.Not.EqualTo(handshake[1]));
                Assert.That(handshake[2], Is.Not.EqualTo(handshake[3]));
                Assert.That(handshake[4], Is.EqualTo(1));
                Assert.That(handshake[5], Is.EqualTo(1));
            }
            finally { JobsUtility.JobWorkerCount = previousWorkers; }
        }

        private struct TransitionJob : IJobParallelForDefer
        {
            public NativeArray<int> Input;
            public NativeArray<int> Output;
            public void Execute(int index) => Output[index] = Input[index] * 2;
        }

        [Test]
        public void CompletedLargeBatchThenCompletedSmallBatch_ReusesWarmPoolWithZeroAllocation()
        {
            const int size = 128;
            int previousWorkers = JobsUtility.JobWorkerCount;
            JobsUtility.JobWorkerCount = 2;
            long allocated;
            try
            {
                using var list = new NativeList<int>(size, Allocator.TempJob);
                for (int i = 0; i < size; i++) list.Add(i + 1);
                using var output = new NativeArray<int>(size, Allocator.TempJob);
                var job = new TransitionJob { Input = list.AsDeferredJobArray(), Output = output };
                for (int i = 0; i < 20; i++) job.Schedule(list, 1).Complete();
                for (int i = 0; i < size; i++) Assert.That(output[i], Is.EqualTo((i + 1) * 2));
                output[0] = 0;
                int count = 1;
                _ = GC.GetAllocatedBytesForCurrentThread();
                long before = GC.GetAllocatedBytesForCurrentThread();
                job.Schedule(&count, 1).Complete();
                allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                Assert.That(output[0], Is.EqualTo(2));
            }
            finally { JobsUtility.JobWorkerCount = previousWorkers; }
            TestContext.WriteLine($"completed_large=20 completed_small=1 allocated={allocated}B");
            Assert.That(allocated, Is.Zero);
        }

        [Test]
        public void PendingParallelBatch_PreservesOverlappingWorkersAndDeferredArray()
        {
            const int size = 4096;
            int previousWorkers = JobsUtility.JobWorkerCount;
            JobsUtility.JobWorkerCount = 2;
            try
            {
                using var list = new NativeList<int>(size, Allocator.TempJob);
                for (int i = 0; i < size; i++) list.Add(i + 1);
                using var output = new NativeArray<int>(size, Allocator.TempJob);
                int* handshake = stackalloc int[6];
                for (int i = 0; i < 6; i++) handshake[i] = 0;
                int gate = 0;
                JobHandle dependency = default;
                JobHandle handle = default;
                try
                {
                    dependency = new GateJob { Gate = &gate }.Schedule();
                    Assert.That(dependency.IsCompleted, Is.False);
                    handle = new ParallelDeferJob { Input = list.AsDeferredJobArray(), Output = output, Handshake = handshake }.Schedule(list, 64, dependency);
                }
                finally
                {
                    Volatile.Write(ref gate, 1);
                    try { handle.Complete(); } finally { dependency.Complete(); }
                }
                for (int i = 0; i < size; i++) Assert.That(output[i], Is.EqualTo((i + 1) * 2));
                Assert.That(handshake[0], Is.Positive);
                Assert.That(handshake[1], Is.Positive);
                Assert.That(handshake[0], Is.Not.EqualTo(handshake[1]));
                Assert.That(handshake[2], Is.Not.EqualTo(handshake[3]));
                Assert.That(handshake[4], Is.EqualTo(1));
                Assert.That(handshake[5], Is.EqualTo(1));
            }
            finally { JobsUtility.JobWorkerCount = previousWorkers; }
        }

        private struct ThrowingDeferJob : IJobParallelForDefer
        {
            public NativeArray<int> Output;
            public void Execute(int index)
            {
                if (index == 1) throw new InvalidOperationException("deferred failure");
                Output[index] = index + 1;
            }
        }

        [Test]
        public void CompletedSingleBatch_PreservesExceptionAndStopsRemainingIterations()
        {
            int previousWorkers = JobsUtility.JobWorkerCount;
            JobsUtility.JobWorkerCount = 1;
            try
            {
                using var output = new NativeArray<int>(3, Allocator.TempJob);
                int count = 3;
                JobHandle handle = new ThrowingDeferJob { Output = output }.Schedule(&count, 1);
                var failure = Assert.Throws<AggregateException>(() => handle.Complete());
                var inner = failure!.Flatten().InnerExceptions;
                Assert.That(inner.Count, Is.EqualTo(1));
                Assert.That(inner[0], Is.TypeOf<InvalidOperationException>().With.Message.EqualTo("deferred failure"));
                Assert.That(output[0], Is.EqualTo(1));
                Assert.That(output[1], Is.Zero);
                Assert.That(output[2], Is.Zero);
                Assert.That(JobsUtility.IsExecutingJob, Is.False);
            }
            finally { JobsUtility.JobWorkerCount = previousWorkers; }
        }
    }
}
