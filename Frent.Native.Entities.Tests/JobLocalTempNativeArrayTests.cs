using System;
using NUnit.Framework;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Jobs;

namespace UnityCompatTests
{
    [NonParallelizable]
    public sealed class JobLocalTempNativeArrayTests
    {
        struct ThreeArraysJob : IJob
        {
            public NativeArray<int> Output;
            public int DisposeMask;

            public void Execute()
            {
                var first = new NativeArray<int>(3, Allocator.Temp);
                var middle = new NativeArray<int>(5, Allocator.Temp);
                var last = new NativeArray<int>(7, Allocator.Temp);
                first[2] = 31;
                middle[4] = 53;
                last[6] = 71;
                Output[0] = first[2] + middle[4] + last[6];
                if ((DisposeMask & 2) != 0) middle.Dispose(default).Complete();
                if ((DisposeMask & 1) != 0) first.Dispose();
                if ((DisposeMask & 4) != 0) last.Dispose();
            }
        }

        [TestCase(0)]
        [TestCase(2)]
        [TestCase(5)]
        [TestCase(7)]
        public void ScheduledTempArraysReleaseOnlyTheirOwnLiveBlocks(int disposeMask)
        {
            using var outside = new NativeArray<int>(2, Allocator.Temp);
            using var output = new NativeArray<int>(1, Allocator.TempJob);
            using var persistent = new NativeArray<int>(2, Allocator.Persistent);
            outside[0] = 17;
            persistent[1] = 19;
            new ThreeArraysJob { Output = output, DisposeMask = 7 }.Schedule().Complete();
            Assert.That(output[0], Is.EqualTo(155));
            var blocks = UnsafeUtility.LiveBlocks;
            var bytes = UnsafeUtility.LiveBytes;
            for (var i = 0; i < 3; i++)
            {
                output[0] = 0;
                new ThreeArraysJob { Output = output, DisposeMask = disposeMask }.Schedule().Complete();
                Assert.That(output[0], Is.EqualTo(155));
            }
            var blockDelta = UnsafeUtility.LiveBlocks - blocks;
            var byteDelta = UnsafeUtility.LiveBytes - bytes;
            TestContext.WriteLine($"FRENT_JOB_ARRAY_MASK {disposeMask} {blockDelta} {byteDelta}");
            Assert.That(blockDelta, Is.Zero);
            Assert.That(byteDelta, Is.Zero);
            Assert.That(outside[0], Is.EqualTo(17));
            Assert.That(persistent[1], Is.EqualTo(19));
        }

        struct Child : IJob
        {
            public NativeArray<int> Output;
            public int At;
            public int Runs;

            public void Execute()
            {
                var local = new NativeArray<int>(13, Allocator.Temp);
                local[12] = At + 101;
                Output[At] = local[12];
                Output[At + 1] = Environment.CurrentManagedThreadId;
                Runs++;
            }
        }

        struct Parent : IJob
        {
            public NativeArray<int> Output;

            public void Execute()
            {
                var outer = new NativeArray<int>(11, Allocator.Temp);
                outer[10] = 207;
                var blocks = UnsafeUtility.LiveBlocks;
                var bytes = UnsafeUtility.LiveBytes;
                var child = new Child { Output = Output, At = 0 };
                child.Run();
                Output[2] = child.Runs;
                Output[3] = (int)(UnsafeUtility.LiveBlocks - blocks);
                Output[4] = (int)(UnsafeUtility.LiveBytes - bytes);
                child.At = 5;
                child.RunByRef();
                Output[7] = child.Runs;
                Output[8] = (int)(UnsafeUtility.LiveBlocks - blocks);
                Output[9] = (int)(UnsafeUtility.LiveBytes - bytes);
                new Child { Output = Output, At = 10 }.Schedule().Complete();
                Output[12] = (int)(UnsafeUtility.LiveBlocks - blocks);
                Output[13] = (int)(UnsafeUtility.LiveBytes - bytes);
                Output[14] = Environment.CurrentManagedThreadId;
                if (UnsafeUtility.LiveBlocks >= blocks && UnsafeUtility.LiveBytes >= bytes)
                {
                    Output[15] = outer[10];
                    outer.Dispose();
                }
            }
        }

        [Test]
        public void NestedInlineRunsAndScheduledCompletionKeepTheOuterScope()
        {
            using var outside = new NativeArray<int>(1, Allocator.Temp);
            using var output = new NativeArray<int>(16, Allocator.TempJob);
            outside[0] = 23;
            var blocks = UnsafeUtility.LiveBlocks;
            var bytes = UnsafeUtility.LiveBytes;
            new Parent { Output = output }.Schedule().Complete();
            var blockDelta = UnsafeUtility.LiveBlocks - blocks;
            var byteDelta = UnsafeUtility.LiveBytes - bytes;
            TestContext.WriteLine($"FRENT_JOB_ARRAY_NESTED {output[3]} {output[4]} {output[8]} {output[9]} {output[12]} {output[13]} {blockDelta} {byteDelta}");
            TestContext.WriteLine($"FRENT_JOB_ARRAY_THREADS {output[1]} {output[6]} {output[11]} {output[14]}");
            Assert.That(output[0], Is.EqualTo(101));
            Assert.That(output[5], Is.EqualTo(106));
            Assert.That(output[10], Is.EqualTo(111));
            Assert.That(output[1], Is.EqualTo(output[14]));
            Assert.That(output[6], Is.EqualTo(output[14]));
            Assert.That(output[11], Is.Positive);
            Assert.That(output[2], Is.Zero);
            Assert.That(output[7], Is.EqualTo(1));
            Assert.That(output[15], Is.EqualTo(207));
            Assert.That(new[] { output[3], output[4], output[8], output[9], output[12], output[13] }, Is.All.Zero);
            Assert.That(blockDelta, Is.Zero);
            Assert.That(byteDelta, Is.Zero);
            Assert.That(outside[0], Is.EqualTo(23));
        }

        struct Fault : IJob
        {
            public void Execute()
            {
                var local = new NativeArray<int>(3, Allocator.Temp);
                local[2] = 37;
                throw new InvalidOperationException("job-local Temp failure " + local[2]);
            }
        }

        [Test]
        public void ScheduledFaultStillReclaimsItsLocalArray()
        {
            var blocks = UnsafeUtility.LiveBlocks;
            var bytes = UnsafeUtility.LiveBytes;
            var failed = new Fault().Schedule();
            var error = Assert.Throws<AggregateException>(() => failed.Complete());
            Assert.That(error!.InnerExceptions.Count, Is.EqualTo(1));
            Assert.That(error.InnerExceptions[0].Message, Is.EqualTo("job-local Temp failure 37"));
            var blockDelta = UnsafeUtility.LiveBlocks - blocks;
            var byteDelta = UnsafeUtility.LiveBytes - bytes;
            TestContext.WriteLine($"FRENT_JOB_ARRAY_FAULT {blockDelta} {byteDelta}");
            Assert.That(blockDelta, Is.Zero);
            Assert.That(byteDelta, Is.Zero);
        }

        [Test]
        public void ManualWorldUpdatesDoNotReclaimCallerOwnedTemp()
        {
            using var world = new World("caller-owned temporary array");
            using var outside = new NativeArray<int>(2, Allocator.Temp);
            outside[1] = 83;
            world.Update();
            world.EntityManager.CompleteAllTrackedJobs();
            var blocks = UnsafeUtility.LiveBlocks;
            var bytes = UnsafeUtility.LiveBytes;
            for (var i = 0; i < 3; i++)
            {
                world.Update();
                world.EntityManager.CompleteAllTrackedJobs();
                Assert.That(UnsafeUtility.LiveBlocks, Is.EqualTo(blocks));
                Assert.That(UnsafeUtility.LiveBytes, Is.EqualTo(bytes));
                Assert.That(outside[1], Is.EqualTo(83));
            }
        }

        struct DeferredUse : IJob
        {
            public NativeArray<int> Input, Output;
            public void Execute() => Output[0] = Input[0] + 1;
        }

        [Test]
        public void ExplicitTempJobDisposalKeepsItsDependency()
        {
            using var output = new NativeArray<int>(1, Allocator.Persistent);
            var blocks = UnsafeUtility.LiveBlocks;
            var bytes = UnsafeUtility.LiveBytes;
            var input = new NativeArray<int>(1, Allocator.TempJob);
            input[0] = 91;
            JobHandle use = default;
            JobHandle dispose = default;
            try
            {
                use = new DeferredUse { Input = input, Output = output }.Schedule();
                dispose = input.Dispose(use);
                dispose.Complete();
            }
            finally
            {
                try { dispose.Complete(); }
                finally
                {
                    try { use.Complete(); }
                    finally { if (input.IsCreated) input.Dispose(); }
                }
            }
            Assert.That(output[0], Is.EqualTo(92));
            Assert.That(UnsafeUtility.LiveBlocks, Is.EqualTo(blocks));
            Assert.That(UnsafeUtility.LiveBytes, Is.EqualTo(bytes));
        }
    }
}
