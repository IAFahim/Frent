using System;
using NUnit.Framework;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;

namespace UnityCompatTests
{
    [NonParallelizable]
    public sealed class DirectForTempScopeTests
    {
        const int Steps = 3;
        const int Width = 8;
        const int End = Steps * Width;
        const int ScratchBytes = 3 * sizeof(int);
        const int ReturnedBytes = 2 * Steps * sizeof(int);
        const int FaultBytes = 4 * sizeof(int);

        struct ScratchFor : IJobFor
        {
            public NativeArray<long> Receipt;
            public int Runs;
            NativeArray<int> _scratch;
            long _blocks, _bytes;

            public readonly bool ScratchCleared => !_scratch.IsCreated;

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
                if (duringBlocks == 1 && duringBytes == ScratchBytes && _scratch.IsCreated)
                {
                    _scratch[0] += index + 1;
                    Receipt[at + 4] = _scratch[0];
                }
                else Receipt[at + 4] = -1;
                Receipt[at + 5] = UnsafeUtility.LiveBlocks - _blocks;
                Receipt[at + 6] = UnsafeUtility.LiveBytes - _bytes;
                Receipt[at + 7] = Environment.CurrentManagedThreadId;
                Runs++;
                if (index == Steps - 1) _scratch = default;
            }
        }

        struct ScratchParent : IJob
        {
            public ScratchFor Child;
            public bool ByRef;
            public NativeArray<long> Receipt;

            public void Execute()
            {
                using var own = new NativeArray<int>(11, Allocator.Temp);
                own[10] = 207;
                var blocks = UnsafeUtility.LiveBlocks;
                var bytes = UnsafeUtility.LiveBytes;
                if (ByRef) IJobForExtensions.RunByRef(ref Child, Steps);
                else IJobForExtensions.Run(Child, Steps);
                Receipt[End] = UnsafeUtility.LiveBlocks - blocks;
                Receipt[End + 1] = UnsafeUtility.LiveBytes - bytes;
                if (UnsafeUtility.LiveBlocks >= blocks && UnsafeUtility.LiveBytes >= bytes)
                    Receipt[End + 2] = own[10];
            }
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public void SingleDirectForScopeSpansAllIndicesAndEndsAtReturn(bool byRef, bool nested)
        {
            using var outside = new NativeArray<int>(2, Allocator.Temp);
            using var receipt = new NativeArray<long>(End + 3, Allocator.Persistent);
            outside[1] = 17;
            var blocks = UnsafeUtility.LiveBlocks;
            var bytes = UnsafeUtility.LiveBytes;
            var caller = Environment.CurrentManagedThreadId;
            var parent = new ScratchParent { Child = new ScratchFor { Receipt = receipt }, ByRef = byRef, Receipt = receipt };
            if (nested) JobExtensions.RunByRef(ref parent);
            else
            {
                if (byRef) IJobForExtensions.RunByRef(ref parent.Child, Steps);
                else IJobForExtensions.Run(parent.Child, Steps);
                receipt[End] = UnsafeUtility.LiveBlocks - blocks;
                receipt[End + 1] = UnsafeUtility.LiveBytes - bytes;
            }
            var finalBlocks = UnsafeUtility.LiveBlocks - blocks;
            var finalBytes = UnsafeUtility.LiveBytes - bytes;
            long[] values = { 101, 103, 106 };
            for (var i = 0; i < Steps; i++)
            {
                int at = Width * i;
                TestContext.WriteLine($"FRENT_DIRECT_FOR_STEP {byRef} {nested} {i} {receipt[at]} {receipt[at + 1]} {receipt[at + 2]} {receipt[at + 3]} {receipt[at + 4]} {receipt[at + 5]} {receipt[at + 6]} {receipt[at + 7]}");
            }
            TestContext.WriteLine($"FRENT_DIRECT_FOR_END {byRef} {nested} {receipt[End]} {receipt[End + 1]} {receipt[End + 2]} {finalBlocks} {finalBytes} {parent.Child.Runs}");
            Assert.Multiple(() =>
            {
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
                    Assert.That(receipt[at + 7], Is.EqualTo(caller));
                }
                Assert.That(parent.Child.Runs, Is.EqualTo(byRef ? Steps : 0));
                Assert.That(parent.Child.ScratchCleared, Is.True);
                Assert.That(receipt[End], Is.Zero);
                Assert.That(receipt[End + 1], Is.Zero);
                if (nested) Assert.That(receipt[End + 2], Is.EqualTo(207));
                Assert.That(finalBlocks, Is.Zero);
                Assert.That(finalBytes, Is.Zero);
                Assert.That(outside[1], Is.EqualTo(17));
            });
        }

        struct EmptyOrZeroFor : IJobFor
        {
            public NativeArray<long> Receipt;
            public int Runs;

            public void Execute(int index)
            {
                var blocks = UnsafeUtility.LiveBlocks;
                var bytes = UnsafeUtility.LiveBytes;
                var empty = new NativeArray<int>(0, Allocator.Temp);
                try
                {
                    Receipt[0] = empty.IsCreated && empty.Length == 0 ? 1 : -1;
                    Receipt[1] = UnsafeUtility.LiveBlocks - blocks;
                    Receipt[2] = UnsafeUtility.LiveBytes - bytes;
                    Runs++;
                }
                finally { empty.Dispose(); }
                Receipt[3] = !empty.IsCreated && empty.Length == 0 ? 1 : -1;
                Receipt[4] = UnsafeUtility.LiveBlocks - blocks;
                Receipt[5] = UnsafeUtility.LiveBytes - bytes;
            }
        }

        struct EmptyParent : IJob
        {
            public EmptyOrZeroFor Child;
            public NativeArray<long> Receipt;
            public bool ByRef;
            public int Length;

            public void Execute()
            {
                using var own = new NativeArray<int>(3, Allocator.Temp);
                own[2] = 231;
                var blocks = UnsafeUtility.LiveBlocks;
                var bytes = UnsafeUtility.LiveBytes;
                if (ByRef) IJobForExtensions.RunByRef(ref Child, Length);
                else IJobForExtensions.Run(Child, Length);
                Receipt[6] = UnsafeUtility.LiveBlocks - blocks;
                Receipt[7] = UnsafeUtility.LiveBytes - bytes;
                if (UnsafeUtility.LiveBlocks >= blocks && UnsafeUtility.LiveBytes >= bytes)
                    Receipt[8] = own[2];
                var next = new NativeArray<int>(2, Allocator.Temp);
                next[1] = 239;
                Receipt[9] = next[1];
                Receipt[10] = UnsafeUtility.LiveBlocks - blocks;
                Receipt[11] = UnsafeUtility.LiveBytes - bytes;
            }
        }

        [TestCase(false, -1, false)]
        [TestCase(true, -1, false)]
        [TestCase(false, 0, false)]
        [TestCase(true, 0, false)]
        [TestCase(false, 1, false)]
        [TestCase(true, 1, false)]
        [TestCase(false, 0, true)]
        [TestCase(true, 0, true)]
        [TestCase(false, 1, true)]
        [TestCase(true, 1, true)]
        public void EmptyRunAndZeroSizedArrayDoNotAllocateLiveBlocks(bool byRef, int length, bool nested)
        {
            using var outside = new NativeArray<int>(1, Allocator.Temp);
            using var receipt = new NativeArray<long>(12, Allocator.Persistent);
            outside[0] = 19;
            var blocks = UnsafeUtility.LiveBlocks;
            var bytes = UnsafeUtility.LiveBytes;
            var parent = new EmptyParent { Child = new EmptyOrZeroFor { Receipt = receipt }, Receipt = receipt, ByRef = byRef, Length = length };
            if (nested) JobExtensions.RunByRef(ref parent);
            else
            {
                if (byRef) IJobForExtensions.RunByRef(ref parent.Child, length);
                else IJobForExtensions.Run(parent.Child, length);
                receipt[6] = UnsafeUtility.LiveBlocks - blocks;
                receipt[7] = UnsafeUtility.LiveBytes - bytes;
            }
            var afterBlocks = UnsafeUtility.LiveBlocks - blocks;
            var afterBytes = UnsafeUtility.LiveBytes - bytes;
            TestContext.WriteLine($"FRENT_DIRECT_FOR_ZERO {byRef} {length} {nested} {receipt[0]} {receipt[1]} {receipt[2]} {receipt[3]} {receipt[4]} {receipt[5]} {receipt[6]} {receipt[7]} {receipt[8]} {receipt[9]} {receipt[10]} {receipt[11]} {afterBlocks} {afterBytes} {parent.Child.Runs}");
            Assert.Multiple(() =>
            {
                Assert.That(parent.Child.Runs, Is.EqualTo(byRef && length > 0 ? 1 : 0));
                Assert.That(receipt[0], Is.EqualTo(length > 0 ? 1 : 0));
                Assert.That(receipt[1], Is.Zero);
                Assert.That(receipt[2], Is.Zero);
                Assert.That(receipt[3], Is.EqualTo(length > 0 ? 1 : 0));
                Assert.That(receipt[4], Is.Zero);
                Assert.That(receipt[5], Is.Zero);
                Assert.That(receipt[6], Is.Zero);
                Assert.That(receipt[7], Is.Zero);
                if (nested)
                {
                    Assert.That(receipt[8], Is.EqualTo(231));
                    Assert.That(receipt[9], Is.EqualTo(239));
                    Assert.That(receipt[10], Is.EqualTo(1));
                    Assert.That(receipt[11], Is.EqualTo(2 * sizeof(int)));
                }
                Assert.That(afterBlocks, Is.Zero);
                Assert.That(afterBytes, Is.Zero);
                Assert.That(outside[0], Is.EqualTo(19));
            });
        }

        struct ReturnedFor : IJobFor
        {
            public NativeArray<int> Short;
            public NativeArray<int> Long;
            public NativeArray<long> Receipt;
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
                    Short = new NativeArray<int>(Steps, Allocator.TempJob);
                    Long = new NativeArray<int>(Steps, Allocator.Persistent);
                }
                long duringBlocks = UnsafeUtility.LiveBlocks - _blocks;
                long duringBytes = UnsafeUtility.LiveBytes - _bytes;
                Receipt[at + 2] = duringBlocks;
                Receipt[at + 3] = duringBytes;
                if (duringBlocks == 2 && duringBytes == ReturnedBytes && Short.IsCreated && Long.IsCreated)
                {
                    Short[index] = 31 + index;
                    Long[index] = 51 + index;
                    Receipt[at + 4] = Short[index] + Long[index];
                }
                else Receipt[at + 4] = -1;
                Receipt[at + 5] = UnsafeUtility.LiveBlocks - _blocks;
                Receipt[at + 6] = UnsafeUtility.LiveBytes - _bytes;
                Receipt[at + 7] = Environment.CurrentManagedThreadId;
            }
        }

        struct ReturnedParent : IJob
        {
            public ReturnedFor Child;
            public NativeArray<long> Receipt;

            public void Execute()
            {
                using var own = new NativeArray<int>(11, Allocator.Temp);
                own[10] = 211;
                var blocks = UnsafeUtility.LiveBlocks;
                var bytes = UnsafeUtility.LiveBytes;
                IJobForExtensions.RunByRef(ref Child, Steps);
                Receipt[End] = UnsafeUtility.LiveBlocks - blocks;
                Receipt[End + 1] = UnsafeUtility.LiveBytes - bytes;
                if (UnsafeUtility.LiveBlocks >= blocks && UnsafeUtility.LiveBytes >= bytes)
                    Receipt[End + 2] = own[10];
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TempJobAndPersistentOwnershipSurviveDirectChildAndParentReturn(bool nested)
        {
            using var outside = new NativeArray<int>(1, Allocator.Temp);
            using var receipt = new NativeArray<long>(End + 3, Allocator.Persistent);
            outside[0] = 23;
            var blocks = UnsafeUtility.LiveBlocks;
            var bytes = UnsafeUtility.LiveBytes;
            var caller = Environment.CurrentManagedThreadId;
            var parent = new ReturnedParent { Child = new ReturnedFor { Receipt = receipt }, Receipt = receipt };
            var seen = new int[2 * Steps];
            long afterBlocks = long.MinValue, afterBytes = long.MinValue;
            long oneBlocks = long.MinValue, oneBytes = long.MinValue;
            bool valid = false;
            try
            {
                if (nested) JobExtensions.RunByRef(ref parent);
                else
                {
                    IJobForExtensions.RunByRef(ref parent.Child, Steps);
                    receipt[End] = UnsafeUtility.LiveBlocks - blocks;
                    receipt[End + 1] = UnsafeUtility.LiveBytes - bytes;
                }
                afterBlocks = UnsafeUtility.LiveBlocks - blocks;
                afterBytes = UnsafeUtility.LiveBytes - bytes;
                valid = afterBlocks == 2 && afterBytes == ReturnedBytes &&
                    parent.Child.Short.IsCreated && parent.Child.Short.Length == Steps &&
                    parent.Child.Long.IsCreated && parent.Child.Long.Length == Steps;
                if (valid)
                    for (var i = 0; i < Steps; i++)
                    {
                        seen[i] = parent.Child.Short[i];
                        seen[Steps + i] = parent.Child.Long[i];
                    }
                TestContext.WriteLine($"FRENT_DIRECT_FOR_RETURNED_HELD {nested} {receipt[End]} {receipt[End + 1]} {receipt[End + 2]} {afterBlocks} {afterBytes} {valid}");
            }
            finally
            {
                try
                {
                    if (parent.Child.Short.IsCreated) parent.Child.Short.Dispose();
                    oneBlocks = UnsafeUtility.LiveBlocks - blocks;
                    oneBytes = UnsafeUtility.LiveBytes - bytes;
                }
                finally { if (parent.Child.Long.IsCreated) parent.Child.Long.Dispose(); }
            }
            var finalBlocks = UnsafeUtility.LiveBlocks - blocks;
            var finalBytes = UnsafeUtility.LiveBytes - bytes;
            for (var i = 0; i < Steps; i++)
            {
                int at = Width * i;
                TestContext.WriteLine($"FRENT_DIRECT_FOR_RETURNED_STEP {nested} {i} {receipt[at]} {receipt[at + 1]} {receipt[at + 2]} {receipt[at + 3]} {receipt[at + 4]} {receipt[at + 5]} {receipt[at + 6]} {receipt[at + 7]}");
            }
            TestContext.WriteLine($"FRENT_DIRECT_FOR_RETURNED_END {nested} {oneBlocks} {oneBytes} {finalBlocks} {finalBytes}");
            Assert.Multiple(() =>
            {
                for (var i = 0; i < Steps; i++)
                {
                    int at = Width * i;
                    Assert.That(receipt[at], Is.EqualTo(i == 0 ? 0 : 2));
                    Assert.That(receipt[at + 1], Is.EqualTo(i == 0 ? 0 : ReturnedBytes));
                    Assert.That(receipt[at + 2], Is.EqualTo(2));
                    Assert.That(receipt[at + 3], Is.EqualTo(ReturnedBytes));
                    Assert.That(receipt[at + 4], Is.EqualTo(82 + 2 * i));
                    Assert.That(receipt[at + 5], Is.EqualTo(2));
                    Assert.That(receipt[at + 6], Is.EqualTo(ReturnedBytes));
                    Assert.That(receipt[at + 7], Is.EqualTo(caller));
                    Assert.That(seen[i], Is.EqualTo(31 + i));
                    Assert.That(seen[Steps + i], Is.EqualTo(51 + i));
                }
                Assert.That(valid, Is.True);
                Assert.That(receipt[End], Is.EqualTo(2));
                Assert.That(receipt[End + 1], Is.EqualTo(ReturnedBytes));
                if (nested) Assert.That(receipt[End + 2], Is.EqualTo(211));
                Assert.That(afterBlocks, Is.EqualTo(2));
                Assert.That(afterBytes, Is.EqualTo(ReturnedBytes));
                Assert.That(oneBlocks, Is.EqualTo(1));
                Assert.That(oneBytes, Is.EqualTo(Steps * sizeof(int)));
                Assert.That(finalBlocks, Is.Zero);
                Assert.That(finalBytes, Is.Zero);
                Assert.That(outside[0], Is.EqualTo(23));
            });
        }

        struct ThrowingFor : IJobFor
        {
            public NativeArray<long> Receipt;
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
                var local = new NativeArray<int>(4, Allocator.Temp);
                local[3] = 91 + index;
                Receipt[at + 2] = UnsafeUtility.LiveBlocks - _blocks;
                Receipt[at + 3] = UnsafeUtility.LiveBytes - _bytes;
                Receipt[at + 4] = local[3];
                Receipt[at + 5] = UnsafeUtility.LiveBlocks - _blocks;
                Receipt[at + 6] = UnsafeUtility.LiveBytes - _bytes;
                Receipt[at + 7] = Environment.CurrentManagedThreadId;
                if (index == 1) throw new InvalidOperationException("direct child fault 92");
            }
        }

        struct FaultParent : IJob
        {
            public NativeArray<long> Receipt;
            public bool ByRef;

            public void Execute()
            {
                using var own = new NativeArray<int>(11, Allocator.Temp);
                own[10] = 223;
                var blocks = UnsafeUtility.LiveBlocks;
                var bytes = UnsafeUtility.LiveBytes;
                var child = new ThrowingFor { Receipt = Receipt };
                try
                {
                    if (ByRef) IJobForExtensions.RunByRef(ref child, Steps);
                    else IJobForExtensions.Run(child, Steps);
                }
                catch (InvalidOperationException e)
                {
                    if (e.Message != "direct child fault 92") throw;
                    Receipt[End] = 1;
                }
                Receipt[End + 1] = UnsafeUtility.LiveBlocks - blocks;
                Receipt[End + 2] = UnsafeUtility.LiveBytes - bytes;
                if (UnsafeUtility.LiveBlocks >= blocks && UnsafeUtility.LiveBytes >= bytes)
                    Receipt[End + 3] = own[10];
                var next = new NativeArray<int>(5, Allocator.Temp);
                next[4] = 227;
                Receipt[End + 4] = next[4];
                Receipt[End + 5] = UnsafeUtility.LiveBlocks - blocks;
                Receipt[End + 6] = UnsafeUtility.LiveBytes - bytes;
            }
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public void ThrowingDirectChildRestoresParentBeforeContinuation(bool byRef, bool nested)
        {
            using var outside = new NativeArray<int>(1, Allocator.Temp);
            using var receipt = new NativeArray<long>(End + 7, Allocator.Persistent);
            outside[0] = 29;
            var blocks = UnsafeUtility.LiveBlocks;
            var bytes = UnsafeUtility.LiveBytes;
            var caller = Environment.CurrentManagedThreadId;
            if (nested) new FaultParent { Receipt = receipt, ByRef = byRef }.Run();
            else
            {
                var child = new ThrowingFor { Receipt = receipt };
                try
                {
                    if (byRef) IJobForExtensions.RunByRef(ref child, Steps);
                    else IJobForExtensions.Run(child, Steps);
                }
                catch (InvalidOperationException e)
                {
                    if (e.Message != "direct child fault 92") throw;
                    receipt[End] = 1;
                }
                receipt[End + 1] = UnsafeUtility.LiveBlocks - blocks;
                receipt[End + 2] = UnsafeUtility.LiveBytes - bytes;
            }
            var finalBlocks = UnsafeUtility.LiveBlocks - blocks;
            var finalBytes = UnsafeUtility.LiveBytes - bytes;
            for (var i = 0; i < Steps; i++)
            {
                int at = Width * i;
                TestContext.WriteLine($"FRENT_DIRECT_FOR_FAULT_STEP {byRef} {nested} {i} {receipt[at]} {receipt[at + 1]} {receipt[at + 2]} {receipt[at + 3]} {receipt[at + 4]} {receipt[at + 5]} {receipt[at + 6]} {receipt[at + 7]}");
            }
            TestContext.WriteLine($"FRENT_DIRECT_FOR_FAULT_END {byRef} {nested} {receipt[End]} {receipt[End + 1]} {receipt[End + 2]} {receipt[End + 3]} {receipt[End + 4]} {receipt[End + 5]} {receipt[End + 6]} {finalBlocks} {finalBytes}");
            Assert.Multiple(() =>
            {
                for (var i = 0; i < 2; i++)
                {
                    int at = Width * i;
                    Assert.That(receipt[at], Is.EqualTo(i));
                    Assert.That(receipt[at + 1], Is.EqualTo(i * FaultBytes));
                    Assert.That(receipt[at + 2], Is.EqualTo(i + 1));
                    Assert.That(receipt[at + 3], Is.EqualTo((i + 1) * FaultBytes));
                    Assert.That(receipt[at + 4], Is.EqualTo(91 + i));
                    Assert.That(receipt[at + 5], Is.EqualTo(i + 1));
                    Assert.That(receipt[at + 6], Is.EqualTo((i + 1) * FaultBytes));
                    Assert.That(receipt[at + 7], Is.EqualTo(caller));
                }
                for (var i = 2 * Width; i < End; i++) Assert.That(receipt[i], Is.Zero);
                Assert.That(receipt[End], Is.EqualTo(1), "original direct child exception preserved");
                Assert.That(receipt[End + 1], Is.Zero, "child unlinked before parent's catch");
                Assert.That(receipt[End + 2], Is.Zero);
                if (nested)
                {
                    Assert.That(receipt[End + 3], Is.EqualTo(223), "parent's earlier local remains live");
                    Assert.That(receipt[End + 4], Is.EqualTo(227), "parent continuation allocates valid local");
                    Assert.That(receipt[End + 5], Is.EqualTo(1));
                    Assert.That(receipt[End + 6], Is.EqualTo(5 * sizeof(int)));
                }
                Assert.That(finalBlocks, Is.Zero, "parent restored and reclaimed its continuation");
                Assert.That(finalBytes, Is.Zero);
                Assert.That(outside[0], Is.EqualTo(29));
            });
        }
    }
}
