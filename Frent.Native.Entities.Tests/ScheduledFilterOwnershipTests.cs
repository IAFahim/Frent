using System;
using System.Threading;
using NUnit.Framework;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Jobs.LowLevel.Unsafe;

namespace UnityCompatTests
{
    [NonParallelizable]
    public sealed class ScheduledFilterOwnershipTests
    {
        const string Fault = "scheduled temporary array";

        struct Child : IJob, IJobFor
        {
            public void Execute() => Execute(1);

            public void Execute(int index)
            {
                _ = new NativeArray<byte>(7, Allocator.Temp);
                if (index == 0) return;
                if (!JobThreadSlots.IsHeld || !SpinWait.SpinUntil(() => JobThreadSlots.HeldCount == 1, 10000))
                    throw new TimeoutException("the waiting parent must release its slot");
                throw new InvalidOperationException(Fault);
            }
        }

        struct Receipt
        {
            public int Before, Filter, Handler, Caught, Canary;
            public long FilterBlocks, FilterBytes, HandlerBlocks, HandlerBytes;
            public bool FilterExecuting, HandlerExecuting;
        }

        struct Parent : IJob
        {
            public NativeArray<Receipt> Output;
            public bool Loop, Accept;

            bool Inspect(ref Receipt receipt, long blocks, long bytes)
            {
                receipt.Filter = JobThreadSlots.State.Slot;
                receipt.FilterExecuting = JobsUtility.IsExecutingJob;
                receipt.FilterBlocks = UnsafeUtility.LiveBlocks - blocks;
                receipt.FilterBytes = UnsafeUtility.LiveBytes - bytes;
                _ = new NativeArray<byte>(19, Allocator.Temp);
                return Accept;
            }

            static bool Expected(AggregateException e)
                => e.InnerExceptions.Count == 1 && e.InnerException is InvalidOperationException { Message: Fault };

            public void Execute()
            {
                long blocks = UnsafeUtility.LiveBlocks, bytes = UnsafeUtility.LiveBytes;
                var receipt = new Receipt { Before = JobsUtility.ThreadIndex + 1 };
                var parent = new NativeArray<byte>(5, Allocator.Temp);
                parent[4] = 61;
                var child = Loop ? IJobForExtensions.Schedule(new Child(), 2)
                                 : JobExtensions.Schedule(new Child());
                try { child.Complete(); }
                catch (AggregateException e) when (Expected(e) && Inspect(ref receipt, blocks, bytes)) { receipt.Caught = 1; }
                catch (AggregateException e) when (Expected(e)) { receipt.Caught = 2; }
                receipt.Handler = JobThreadSlots.State.Slot;
                receipt.HandlerExecuting = JobsUtility.IsExecutingJob;
                receipt.HandlerBlocks = UnsafeUtility.LiveBlocks - blocks;
                receipt.HandlerBytes = UnsafeUtility.LiveBytes - bytes;
                if (receipt.HandlerBlocks == 2 && receipt.HandlerBytes == 24) receipt.Canary = parent[4];
                Output[0] = receipt;
            }
        }

        [Test]
        public void ScheduledFailureRestoresSlotAndParentOwnsFilterTemp([Values] bool loop, [Values] bool accept)
        {
            Assert.That(JobThreadSlots.HeldCount, Is.Zero);
            using var output = new NativeArray<Receipt>(1, Allocator.TempJob);
            long blocks = UnsafeUtility.LiveBlocks, bytes = UnsafeUtility.LiveBytes;
            var handle = new Parent { Output = output, Loop = loop, Accept = accept }.Schedule();
            bool ranOnWorker = SpinWait.SpinUntil(() => handle.IsCompleted, 20000);
            handle.Complete();
            var r = output[0];
            TestContext.WriteLine($"parent={r.Before} filter={r.Filter}:{r.FilterBlocks}:{r.FilterBytes} handler={r.Handler}:{r.HandlerBlocks}:{r.HandlerBytes} live={UnsafeUtility.LiveBlocks - blocks}:{UnsafeUtility.LiveBytes - bytes}");
            Assert.Multiple(() =>
            {
                Assert.That(ranOnWorker, Is.True);
                Assert.That(r.Before, Is.GreaterThan(1));
                Assert.That(r.Filter, Is.EqualTo(r.Before));
                Assert.That(r.Handler, Is.EqualTo(r.Before));
                Assert.That(r.FilterExecuting, Is.True);
                Assert.That(r.HandlerExecuting, Is.True);
                Assert.That(r.FilterBlocks, Is.EqualTo(1));
                Assert.That(r.FilterBytes, Is.EqualTo(5));
                Assert.That(r.HandlerBlocks, Is.EqualTo(2));
                Assert.That(r.HandlerBytes, Is.EqualTo(24));
                Assert.That(r.Caught, Is.EqualTo(accept ? 1 : 2));
                Assert.That(r.Canary, Is.EqualTo(61));
                Assert.That(UnsafeUtility.LiveBlocks, Is.EqualTo(blocks));
                Assert.That(UnsafeUtility.LiveBytes, Is.EqualTo(bytes));
                Assert.That(JobThreadSlots.HeldCount, Is.Zero);
            });
        }
    }
}
