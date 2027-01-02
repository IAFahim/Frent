using System;
using NUnit.Framework;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;

namespace UnityCompatTests
{
    [NonParallelizable]
    public sealed class JobLocalTempFilterTests
    {
        const string FaultMessage = "nested Temp fault";

        struct Fault : IJob, IJobFor
        {
            public NativeArray<byte> ParentMiddle;

            public void Execute() => Execute(1);

            public void Execute(int index)
            {
                _ = new NativeArray<byte>(11, Allocator.Temp);
                if (index == 0) return;
                var middle = new NativeArray<byte>(13, Allocator.Temp);
                _ = new NativeArray<byte>(17, Allocator.Temp);
                middle.Dispose(default).Complete();
                ParentMiddle.Dispose();
                throw new InvalidOperationException(FaultMessage);
            }
        }

        struct Parent : IJob
        {
            public bool Loop, ByRef, Accept;
            public long FilterBlocks, FilterBytes, HandlerBlocks, HandlerBytes;
            public int Handler;

            bool Inspect(long blocks, long bytes)
            {
                FilterBlocks = UnsafeUtility.LiveBlocks - blocks;
                FilterBytes = UnsafeUtility.LiveBytes - bytes;
                _ = new NativeArray<byte>(19, Allocator.Temp);
                return Accept;
            }

            public void Execute()
            {
                long blocks = UnsafeUtility.LiveBlocks, bytes = UnsafeUtility.LiveBytes;
                _ = new NativeArray<byte>(2, Allocator.Temp);
                var child = new Fault { ParentMiddle = new NativeArray<byte>(3, Allocator.Temp) };
                _ = new NativeArray<byte>(5, Allocator.Temp);
                try
                {
                    if (Loop)
                    {
                        if (ByRef) IJobForExtensions.RunByRef(ref child, 3);
                        else IJobForExtensions.Run(child, 3);
                    }
                    else if (ByRef) JobExtensions.RunByRef(ref child);
                    else JobExtensions.Run(child);
                }
                catch (InvalidOperationException e) when (e.Message == FaultMessage && Inspect(blocks, bytes))
                {
                    Handler = 1;
                }
                catch (InvalidOperationException e) when (e.Message == FaultMessage)
                {
                    Handler = 2;
                }
                HandlerBlocks = UnsafeUtility.LiveBlocks - blocks;
                HandlerBytes = UnsafeUtility.LiveBytes - bytes;
            }
        }

        [Test]
        public void ParentOwnsFilterTempAfterEarlyDisposals([Values] bool loop, [Values] bool byRef, [Values] bool accept)
        {
            long blocks = UnsafeUtility.LiveBlocks, bytes = UnsafeUtility.LiveBytes;
            var parent = new Parent { Loop = loop, ByRef = byRef, Accept = accept };
            parent.RunByRef();
            long finalBlocks = UnsafeUtility.LiveBlocks - blocks, finalBytes = UnsafeUtility.LiveBytes - bytes;
            TestContext.WriteLine($"FRENT_TEMP_FILTER {loop} {byRef} {accept} {parent.FilterBlocks} {parent.FilterBytes} {parent.HandlerBlocks} {parent.HandlerBytes} {finalBlocks} {finalBytes}");
            Assert.Multiple(() =>
            {
                Assert.That(parent.Handler, Is.EqualTo(accept ? 1 : 2));
                Assert.That(parent.FilterBlocks, Is.EqualTo(2));
                Assert.That(parent.FilterBytes, Is.EqualTo(2 + 5));
                Assert.That(parent.HandlerBlocks, Is.EqualTo(3));
                Assert.That(parent.HandlerBytes, Is.EqualTo(2 + 5 + 19));
                Assert.That(finalBlocks, Is.Zero);
                Assert.That(finalBytes, Is.Zero);
            });
        }

        struct EmptyFault : IJob
        {
            public void Execute() => throw new InvalidOperationException(FaultMessage);
        }

        [Test]
        public void OutsideFilterOwnsItsTempEvenWhenTheChildAllocatedNothing()
        {
            long blocks = UnsafeUtility.LiveBlocks, bytes = UnsafeUtility.LiveBytes;
            NativeArray<byte> caller = default;
            long heldBlocks = -1, heldBytes = -1;
            try
            {
                new EmptyFault().Run();
            }
            catch (InvalidOperationException e) when (e.Message == FaultMessage &&
                (caller = new NativeArray<byte>(23, Allocator.Temp)).IsCreated)
            {
                heldBlocks = UnsafeUtility.LiveBlocks - blocks;
                heldBytes = UnsafeUtility.LiveBytes - bytes;
                if (heldBlocks == 1 && heldBytes == 23) caller.Dispose();
            }
            Assert.That(heldBlocks, Is.EqualTo(1));
            Assert.That(heldBytes, Is.EqualTo(23));
            Assert.That(UnsafeUtility.LiveBlocks, Is.EqualTo(blocks));
            Assert.That(UnsafeUtility.LiveBytes, Is.EqualTo(bytes));
        }
    }
}
