using System;
using NUnit.Framework;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;

namespace UnityCompatTests
{
    [NonParallelizable]
    public sealed unsafe class JobLocalTempCompactHeaderTests
    {
        [Test]
        public void ScopeHeaderUsesOnlyTwoLinksAndKeepsPublicArrayLayout()
        {
            Assert.Multiple(() =>
            {
                Assert.That(sizeof(UnsafeUtility.ArrayTempLink), Is.EqualTo(2 * IntPtr.Size));
                Assert.That(sizeof(UnsafeUtility.ArrayTempScope), Is.EqualTo(3 * IntPtr.Size));
                Assert.That(sizeof(NativeArray<int>), Is.EqualTo(IntPtr.Size + 2 * sizeof(int)));
            });
        }

        struct ReadScopedHeader : IJob
        {
            public NativeArray<long> Receipt;

            public void Execute()
            {
                var local = new NativeArray<int>(5, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
                var ordinary = new NativeArray<int>(2, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
                try
                {
                    local[4] = 71;
                    ordinary[1] = 29;
                    var scoped = (long*)local.GetUnsafePtr();
                    var other = (long*)ordinary.GetUnsafePtr();
                    Receipt[0] = Environment.CurrentManagedThreadId;
                    Receipt[1] = scoped[-2];
                    Receipt[2] = scoped[-1];
                    Receipt[3] = (long)((nuint)scoped & 15);
                    Receipt[4] = other[-2];
                    Receipt[5] = other[-1];
                    Receipt[6] = local[4];
                    Receipt[7] = ordinary[1];
                }
                finally
                {
                    ordinary.Dispose();
                }
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ARealJobUsesCompactOwnedHeaderOnlyForItsLocalTemp(bool scheduled)
        {
            using var receipt = new NativeArray<long>(8, Allocator.Persistent);
            var caller = new NativeArray<int>(1, Allocator.Temp);
            try
            {
                caller[0] = 83;
                var outside = (long*)caller.GetUnsafePtr();
                long outsideSize = outside[-2], outsideOffset = outside[-1];
                long blocks = UnsafeUtility.LiveBlocks, bytes = UnsafeUtility.LiveBytes;
                var job = new ReadScopedHeader { Receipt = receipt };
                if (scheduled) job.Schedule().Complete();
                else job.Run();
                long tag = receipt[2];
                int owner = unchecked((int)receipt[0]);
                long finalBlocks = UnsafeUtility.LiveBlocks - blocks;
                long finalBytes = UnsafeUtility.LiveBytes - bytes;
                TestContext.WriteLine($"FRENT_TEMP_COMPACT_HEADER {scheduled} {owner} {receipt[1]} {tag} {tag & int.MaxValue} {unchecked((int)(tag >> 31))} {finalBlocks} {finalBytes}");
                Assert.Multiple(() =>
                {
                    Assert.That(receipt[1], Is.EqualTo(5 * sizeof(int)));
                    Assert.That(tag, Is.Negative);
                    Assert.That(tag & int.MaxValue, Is.EqualTo(32));
                    Assert.That(unchecked((int)(tag >> 31)), Is.EqualTo(owner));
                    Assert.That(receipt[3], Is.Zero);
                    Assert.That(receipt[4], Is.EqualTo(2 * sizeof(int)));
                    Assert.That(receipt[5], Is.EqualTo(16));
                    Assert.That(receipt[6], Is.EqualTo(71));
                    Assert.That(receipt[7], Is.EqualTo(29));
                    Assert.That(outsideSize, Is.EqualTo(sizeof(int)));
                    Assert.That(outsideOffset, Is.EqualTo(16));
                    Assert.That(caller[0], Is.EqualTo(83));
                    Assert.That(finalBlocks, Is.Zero);
                    Assert.That(finalBytes, Is.Zero);
                });
            }
            finally
            {
                caller.Dispose();
            }
        }

        [TestCase(16, 32)]
        [TestCase(32, 32)]
        [TestCase(64, 64)]
        [TestCase(128, 128)]
        public void DetachRestoresTheExactRawAlignedOffset(int alignment, int expectedOffset)
        {
            UnsafeUtility.ArrayTempScope scope = default;
            long blocks = UnsafeUtility.LiveBlocks, bytes = UnsafeUtility.LiveBytes;
            int owner = Environment.CurrentManagedThreadId;
            void* memory = null;
            bool detached = false, cleanupAllowed = false;
            long tag = 0, rawOffset = 0, requested = 0, alignRemainder = -1, heldBlocks = long.MinValue, heldBytes = long.MinValue;
            int written = -1;
            UnsafeUtility.BeginArrayTemp(&scope);
            try
            {
                memory = UnsafeUtility.MallocArray(5, alignment, Allocator.Temp);
                var header = (long*)memory;
                requested = header[-2];
                tag = header[-1];
                alignRemainder = (long)((nuint)memory & (nuint)(alignment - 1));
                ((byte*)memory)[4] = 91;
                UnsafeUtility.DetachArrayTemp(memory);
                detached = true;
                rawOffset = header[-1];
                written = ((byte*)memory)[4];
            }
            finally
            {
                try
                {
                    UnsafeUtility.EndArrayTemp(&scope);
                }
                finally
                {
                    heldBlocks = UnsafeUtility.LiveBlocks - blocks;
                    heldBytes = UnsafeUtility.LiveBytes - bytes;
                    int actualLayoutOffset = (16 + sizeof(UnsafeUtility.ArrayTempLink) + alignment - 1) & -alignment;
                    cleanupAllowed = detached && rawOffset > 0 && rawOffset == actualLayoutOffset && heldBlocks == 1 && heldBytes == 5;
                    if (cleanupAllowed)
                        UnsafeUtility.Free(memory, Allocator.Temp);
                }
            }
            long finalBlocks = UnsafeUtility.LiveBlocks - blocks;
            long finalBytes = UnsafeUtility.LiveBytes - bytes;
            TestContext.WriteLine($"FRENT_TEMP_COMPACT_DETACH {alignment} {owner} {tag} {rawOffset} {heldBlocks} {heldBytes} {finalBlocks} {finalBytes} {cleanupAllowed}");
            Assert.Multiple(() =>
            {
                Assert.That(requested, Is.EqualTo(5));
                Assert.That(tag, Is.Negative);
                Assert.That(tag & int.MaxValue, Is.EqualTo(expectedOffset));
                Assert.That(unchecked((int)(tag >> 31)), Is.EqualTo(owner));
                Assert.That(rawOffset, Is.EqualTo(expectedOffset));
                Assert.That(alignRemainder, Is.Zero);
                Assert.That(written, Is.EqualTo(91));
                Assert.That(heldBlocks, Is.EqualTo(1));
                Assert.That(heldBytes, Is.EqualTo(5));
                Assert.That(cleanupAllowed, Is.True);
                Assert.That(finalBlocks, Is.Zero);
                Assert.That(finalBytes, Is.Zero);
            });
        }
    }
}
