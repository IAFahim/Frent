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
    public unsafe class DeferredDependencyErrorTests
    {
        private const string ErrorText = "deferred predecessor failed";

        private static void WaitForCompletion(JobHandle handle)
        {
            long deadline = Stopwatch.GetTimestamp() + 5 * Stopwatch.Frequency;
            SpinWait spin = default;
            while (!handle.IsCompleted)
            {
                if (Stopwatch.GetTimestamp() >= deadline) throw new TimeoutException("Dependency did not complete");
                spin.SpinOnce();
            }
        }

        private struct Predecessor : IJob
        {
            public int* Gate;
            public bool Fail;

            public void Execute()
            {
                long deadline = Stopwatch.GetTimestamp() + 5 * Stopwatch.Frequency;
                SpinWait spin = default;
                while (Volatile.Read(ref *Gate) == 0)
                {
                    if (Stopwatch.GetTimestamp() >= deadline) throw new TimeoutException("Dependency gate did not open");
                    spin.SpinOnce();
                }
                if (Fail) throw new InvalidOperationException(ErrorText);
            }
        }

        private struct Consumer : IJobParallelForDefer
        {
            public NativeArray<int> Input;
            public NativeArray<int> Output;
            public bool FromList;

            public void Execute(int index)
            {
                if (!JobsUtility.IsExecutingJob) throw new InvalidOperationException("Missing deferred job context");
                Output[index] = FromList ? Input[index] : index + 1;
            }
        }

        private static AggregateException? Take(JobHandle handle)
        {
            try { handle.Complete(); }
            catch (AggregateException e) { return e; }
            return null;
        }

        private static void CheckError(AggregateException? error, bool expected, string owner)
        {
            if (!expected)
            {
                Assert.That(error, Is.Null, owner);
                return;
            }
            Assert.That(error, Is.Not.Null, owner);
            var inner = error!.Flatten().InnerExceptions;
            Assert.That(inner.Count, Is.EqualTo(1), owner);
            Assert.That(inner[0], Is.TypeOf<InvalidOperationException>().With.Message.EqualTo(ErrorText), owner);
        }

        [TestCase("pending", 3, true, false)]
        [TestCase("finished", 3, true, false)]
        [TestCase("observed", 3, true, false)]
        [TestCase("finished", 3, false, false)]
        [TestCase("finished", 0, true, false)]
        [TestCase("finished", -1, true, false)]
        [TestCase("pending", 0, true, false)]
        [TestCase("finished", 3, true, true)]
        [TestCase("pending", 3, true, true)]
        [TestCase("observed", 3, true, true)]
        [TestCase("finished", 3, false, true)]
        public void DeferredCompletionObservesACompletedOrPendingDependencyErrorExactlyOnce(string phase, int count, bool fail, bool fromList)
        {
            int previousWorkers = JobsUtility.JobWorkerCount;
            JobsUtility.JobWorkerCount = 1;
            long liveBefore = UnsafeUtility.LiveBlocks;
            try
            {
                using var output = new NativeArray<int>(3, Allocator.TempJob);
                using var list = new NativeList<int>(3, Allocator.TempJob);
                for (int i = 0; i < 3; i++) list.Add(i + 1);
                var job = new Consumer { Output = output, Input = fromList ? list.AsDeferredJobArray() : default, FromList = fromList };
                int gate = phase == "pending" ? 0 : 1;
                int length = count;
                JobHandle upstream = default;
                JobHandle downstream = default;
                try
                {
                    upstream = new Predecessor { Gate = &gate, Fail = fail }.Schedule();
                    if (phase == "pending")
                        Assert.That(upstream.IsCompleted, Is.False);
                    else
                    {
                        WaitForCompletion(upstream);
                        Assert.That(upstream.IsCompleted, Is.True);
                    }
                    if (phase == "observed")
                        CheckError(Take(upstream), true, "first completion of the original dependency");
                    downstream = fromList ? job.Schedule(list, 1, upstream) : job.Schedule(&length, 1, upstream);
                    if (phase != "pending" && count <= 0)
                        Assert.That(downstream, Is.EqualTo(upstream));
                    Volatile.Write(ref gate, 1);

                    var first = Take(downstream);
                    var second = Take(downstream);
                    var predecessor = Take(upstream);
                    for (int i = 0; i < output.Length; i++)
                        Assert.That(output[i], Is.EqualTo(i < count ? i + 1 : 0));
                    Assert.That(JobsUtility.IsExecutingJob, Is.False);
                    Assert.That(downstream.IsCompleted, Is.True);
                    Assert.That(upstream.IsCompleted, Is.True);
                    CheckError(first, fail && phase != "observed", "first completion of the deferred dependent");
                    CheckError(second, false, "repeated completion of the deferred dependent");
                    CheckError(predecessor, false, "original dependency after dependent completion");
                }
                finally
                {
                    Volatile.Write(ref gate, 1);
                    try { _ = Take(downstream); }
                    finally { _ = Take(upstream); }
                }
            }
            finally { JobsUtility.JobWorkerCount = previousWorkers; }
            Assert.That(UnsafeUtility.LiveBlocks, Is.EqualTo(liveBefore));
        }
    }
}
