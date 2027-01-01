using System;
using NUnit.Framework;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Jobs.LowLevel.Unsafe;

namespace UnityCompatTests
{
    [NonParallelizable]
    public sealed class ScheduledForTempScopeTests
    {
        const int Steps = 3;
        const int Width = 9;
        const int End = Steps * Width;
        const int ScratchBytes = 3 * sizeof(int);

        struct ScratchFor : IJobFor
        {
            public NativeArray<long> Receipt;
            public bool DisposeLast;
            NativeArray<int> _scratch;
            long _blocks, _bytes;

            public void Execute(int index)
            {
                if (index == 0)
                {
                    _blocks = UnsafeUtility.LiveBlocks;
                    _bytes = UnsafeUtility.LiveBytes;
                }
                int at = Width * index;
                Receipt[at] = UnsafeUtility.LiveBlocks - _blocks;
                Receipt[at + 1] = UnsafeUtility.LiveBytes - _bytes;
                if (index == 0)
                {
                    _scratch = new NativeArray<int>(3, Allocator.Temp);
                    _scratch[0] = 100;
                }
                long duringBlocks = UnsafeUtility.LiveBlocks - _blocks;
                long duringBytes = UnsafeUtility.LiveBytes - _bytes;
                Receipt[at + 2] = duringBlocks;
                Receipt[at + 3] = duringBytes;
                bool haveScratch = duringBlocks == 1 && duringBytes == ScratchBytes && _scratch.IsCreated;
                if (haveScratch)
                {
                    _scratch[0] += index + 1;
                    Receipt[at + 4] = _scratch[0];
                }
                else Receipt[at + 4] = -1;
                Receipt[at + 5] = UnsafeUtility.LiveBlocks - _blocks;
                Receipt[at + 6] = UnsafeUtility.LiveBytes - _bytes;
                Receipt[at + 7] = Environment.CurrentManagedThreadId;
                Receipt[at + 8] = JobsUtility.IsExecutingJob ? 1 : 0;
                if (index == Steps - 1)
                {
                    if (DisposeLast && haveScratch) _scratch.Dispose();
                    _scratch = default;
                    Receipt[End] = UnsafeUtility.LiveBlocks - _blocks;
                    Receipt[End + 1] = UnsafeUtility.LiveBytes - _bytes;
                }
            }
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public void SerialScheduledForOwnsTempAcrossIndicesUntilCompletion(bool byRef, bool disposeLast)
        {
            using var outside = new NativeArray<int>(2, Allocator.Temp);
            using var receipt = new NativeArray<long>(End + 2, Allocator.Persistent);
            outside[1] = 17;
            long blocks = UnsafeUtility.LiveBlocks;
            long bytes = UnsafeUtility.LiveBytes;
            bool callerExecuting = JobsUtility.IsExecutingJob;
            var job = new ScratchFor { Receipt = receipt, DisposeLast = disposeLast };
            var handle = byRef
                ? IJobForExtensions.ScheduleByRef(ref job, Steps)
                : IJobForExtensions.Schedule(job, Steps);
            handle.Complete();
            var finalBlocks = UnsafeUtility.LiveBlocks - blocks;
            var finalBytes = UnsafeUtility.LiveBytes - bytes;
            long[] values = { 101, 103, 106 };
            long jobThread = receipt[7];

            for (var i = 0; i < Steps; i++)
            {
                int at = Width * i;
                TestContext.WriteLine($"FRENT_SERIAL_FOR_STEP {byRef} {disposeLast} {i} {receipt[at]} {receipt[at + 1]} {receipt[at + 2]} {receipt[at + 3]} {receipt[at + 4]} {receipt[at + 5]} {receipt[at + 6]} {receipt[at + 7]} {receipt[at + 8]}");
            }
            TestContext.WriteLine($"FRENT_SERIAL_FOR_END {byRef} {disposeLast} {receipt[End]} {receipt[End + 1]} {finalBlocks} {finalBytes} {outside[1]}");
            Assert.Multiple(() =>
            {
                Assert.That(callerExecuting, Is.False);
                Assert.That(JobsUtility.IsExecutingJob, Is.False);
                Assert.That(jobThread, Is.GreaterThan(0));
                for (var i = 0; i < Steps; i++)
                {
                    int at = Width * i;
                    Assert.That(receipt[at], Is.EqualTo(i == 0 ? 0 : 1));
                    Assert.That(receipt[at + 1], Is.EqualTo(i == 0 ? 0 : ScratchBytes));
                    Assert.That(receipt[at + 2], Is.EqualTo(1));
                    Assert.That(receipt[at + 3], Is.EqualTo(ScratchBytes));
                    Assert.That(receipt[at + 4], Is.EqualTo(values[i]));
                    Assert.That(receipt[at + 5], Is.EqualTo(1));
                    Assert.That(receipt[at + 6], Is.EqualTo(ScratchBytes));
                    Assert.That(receipt[at + 7], Is.EqualTo(jobThread));
                    Assert.That(receipt[at + 8], Is.EqualTo(1));
                }
                Assert.That(receipt[End], Is.EqualTo(disposeLast ? 0 : 1));
                Assert.That(receipt[End + 1], Is.EqualTo(disposeLast ? 0 : ScratchBytes));
                Assert.That(finalBlocks, Is.Zero, "serial scheduled scope remaining blocks");
                Assert.That(finalBytes, Is.Zero, "serial scheduled scope remaining requested bytes");
                Assert.That(outside[1], Is.EqualTo(17));
            });
        }

        struct IndependentScratchFor : IJobFor
        {
            public NativeArray<long> Receipt;
            public bool Dispose;

            public void Execute(int index)
            {
                Receipt[0]++;
                Receipt[1] = index;
                Receipt[2] = Environment.CurrentManagedThreadId;
                Receipt[3] = JobsUtility.IsExecutingJob ? 1 : 0;
                long blocks = UnsafeUtility.LiveBlocks;
                long bytes = UnsafeUtility.LiveBytes;
                var scratch = new NativeArray<int>(3, Allocator.Temp);
                Receipt[4] = UnsafeUtility.LiveBlocks - blocks;
                Receipt[5] = UnsafeUtility.LiveBytes - bytes;
                scratch[0] = 11;
                scratch[1] = 23;
                scratch[2] = 47;
                Receipt[6] = scratch[0] + scratch[1] + scratch[2];
                if (Dispose) scratch.Dispose();
                Receipt[7] = UnsafeUtility.LiveBlocks - blocks;
                Receipt[8] = UnsafeUtility.LiveBytes - bytes;
            }
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public void SerialScheduledForReleasesIndependentTempAtCompletion(bool byRef, bool dispose)
        {
            using var outside = new NativeArray<int>(2, Allocator.Temp);
            using var receipt = new NativeArray<long>(9, Allocator.Persistent);
            outside[1] = 17;
            receipt[0] = 0;
            for (var i = 1; i < receipt.Length; i++) receipt[i] = -1;
            long blocks = UnsafeUtility.LiveBlocks;
            long bytes = UnsafeUtility.LiveBytes;
            bool callerExecuting = JobsUtility.IsExecutingJob;
            var job = new IndependentScratchFor { Receipt = receipt, Dispose = dispose };
            var handle = byRef
                ? IJobForExtensions.ScheduleByRef(ref job, 1)
                : IJobForExtensions.Schedule(job, 1);
            handle.Complete();
            long finalBlocks = UnsafeUtility.LiveBlocks - blocks;
            long finalBytes = UnsafeUtility.LiveBytes - bytes;
            TestContext.WriteLine($"FRENT_SERIAL_FOR_SINGLE {byRef} {dispose} {receipt[0]} {receipt[1]} {receipt[2]} {receipt[3]} {receipt[4]} {receipt[5]} {receipt[6]} {receipt[7]} {receipt[8]} {finalBlocks} {finalBytes} {outside[1]}");
            Assert.Multiple(() =>
            {
                Assert.That(callerExecuting, Is.False);
                Assert.That(JobsUtility.IsExecutingJob, Is.False);
                Assert.That(receipt[0], Is.EqualTo(1));
                Assert.That(receipt[1], Is.Zero);
                Assert.That(receipt[2], Is.GreaterThan(0));
                Assert.That(receipt[3], Is.EqualTo(1));
                Assert.That(receipt[4], Is.EqualTo(1));
                Assert.That(receipt[5], Is.EqualTo(ScratchBytes));
                Assert.That(receipt[6], Is.EqualTo(81));
                Assert.That(receipt[7], Is.EqualTo(dispose ? 0 : 1));
                Assert.That(receipt[8], Is.EqualTo(dispose ? 0 : ScratchBytes));
                Assert.That(finalBlocks, Is.Zero, "independent serial scheduled scope remaining blocks");
                Assert.That(finalBytes, Is.Zero, "independent serial scheduled scope remaining requested bytes");
                Assert.That(outside[1], Is.EqualTo(17));
            });
        }
    }
}
