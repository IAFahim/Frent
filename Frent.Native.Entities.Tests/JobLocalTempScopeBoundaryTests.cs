using System;
using System.Diagnostics;
using System.Threading;
using NUnit.Framework;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;

namespace UnityCompatTests
{
    [NonParallelizable]
    public sealed class JobLocalTempScopeBoundaryTests
    {
        const int ChildCount = 4;
        const int ChildLength = 13;
        const int LocalLength = 7;
        const int TimeoutSeconds = 15;

        struct UncoveredChild : IJobFor
        {
            public NativeArray<long> Receipt;
            public int Slot;

            public void Execute(int index)
            {
                var local = new NativeArray<int>(ChildLength, Allocator.Temp);
                local[ChildLength - 1] = 101 + Slot + index;
                Receipt[3 * Slot] = local[ChildLength - 1];
            }
        }

        struct CoveringParent : IJob
        {
            public NativeArray<long> Receipt;

            public void Execute()
            {
                using var own = new NativeArray<int>(11, Allocator.Temp);
                own[10] = 207;
                var blocks = UnsafeUtility.LiveBlocks;
                var bytes = UnsafeUtility.LiveBytes;
                for (var i = 0; i < ChildCount; i++)
                {
                    IJobForExtensions.Run(new UncoveredChild { Receipt = Receipt, Slot = i }, 1);
                    Receipt[3 * i + 1] = UnsafeUtility.LiveBlocks - blocks;
                    Receipt[3 * i + 2] = UnsafeUtility.LiveBytes - bytes;
                }
                Receipt[3 * ChildCount] = own[10];
            }
        }

        [Test]
        public void EachCompletedNestedForJobMustReleaseItsOwnTempArrays()
        {
            using var receipt = new NativeArray<long>(3 * ChildCount + 1, Allocator.Persistent);
            var blocks = UnsafeUtility.LiveBlocks;
            var bytes = UnsafeUtility.LiveBytes;
            new CoveringParent { Receipt = receipt }.Run();
            var finalBlocks = UnsafeUtility.LiveBlocks - blocks;
            var finalBytes = UnsafeUtility.LiveBytes - bytes;
            for (var i = 0; i < ChildCount; i++)
                TestContext.WriteLine($"FRENT_TEMP_NESTED_FOR {i} {receipt[3 * i]} {receipt[3 * i + 1]} {receipt[3 * i + 2]}");
            TestContext.WriteLine($"FRENT_TEMP_NESTED_FOR_FINAL {receipt[3 * ChildCount]} {finalBlocks} {finalBytes}");
            Assert.Multiple(() =>
            {
                for (var i = 0; i < ChildCount; i++)
                {
                    Assert.That(receipt[3 * i], Is.EqualTo(101 + i), $"child {i} value");
                    Assert.That(receipt[3 * i + 1], Is.Zero, $"child {i} live block delta at its own completion");
                    Assert.That(receipt[3 * i + 2], Is.Zero, $"child {i} live byte delta at its own completion");
                }
                Assert.That(receipt[3 * ChildCount], Is.EqualTo(207), "parent allocation stays valid");
                Assert.That(finalBlocks, Is.Zero, "all owned scopes terminated");
                Assert.That(finalBytes, Is.Zero, "all owned scope bytes terminated");
            });
        }

        struct IndependentGate : IJob
        {
            public NativeArray<int> State;

            public void Execute()
            {
                var cells = State.AsSpan();
                Volatile.Write(ref cells[2], Environment.CurrentManagedThreadId);
                Volatile.Write(ref cells[1], 1);
                var started = Stopwatch.GetTimestamp();
                var spin = new SpinWait();
                while (Volatile.Read(ref cells[0]) == 0)
                {
                    if (Stopwatch.GetElapsedTime(started).TotalSeconds >= TimeoutSeconds)
                        throw new TimeoutException("independent disposal dependency was not released");
                    spin.SpinOnce();
                }
                Volatile.Write(ref cells[1], 2);
            }
        }

        struct TransferLocal : IJob
        {
            public Allocator Kind;
            public JobHandle Dependency;
            public JobHandle Cleanup;
            public int OwnerThread;
            public bool BeforePending, AfterPending, Invalidated;
            public int Result;

            public void Execute()
            {
                OwnerThread = Environment.CurrentManagedThreadId;
                var local = new NativeArray<int>(LocalLength, Kind);
                try
                {
                    local[LocalLength - 1] = 73;
                    Result = local[LocalLength - 1];
                    BeforePending = !Dependency.IsCompleted;
                    Cleanup = local.Dispose(Dependency);
                    Invalidated = !local.IsCreated && local.Length == 0;
                    AfterPending = !Dependency.IsCompleted && !Cleanup.IsCompleted;
                }
                finally
                {
                    if (local.IsCreated) local.Dispose();
                }
            }
        }

        [TestCase(Allocator.Temp)]
        [TestCase(Allocator.TempJob)]
        public void ExplicitDisposalOfLocalArrayKeepsPendingDependencyAndReleasesExactlyOnce(Allocator kind)
        {
            using var state = new NativeArray<int>(3, Allocator.Persistent);
            var blocks = UnsafeUtility.LiveBlocks;
            var bytes = UnsafeUtility.LiveBytes;
            var caller = Environment.CurrentManagedThreadId;
            JobHandle dependency = default;
            var transfer = new TransferLocal { Kind = kind };
            bool pendingBefore = false, pendingAfter = false, workerFinished = false;
            long retainedBlocks = long.MinValue, retainedBytes = long.MinValue;
            try
            {
                dependency = new IndependentGate { State = state }.Schedule();
                pendingBefore = !dependency.IsCompleted;
                transfer.Dependency = dependency;
                transfer.RunByRef();
                pendingAfter = !dependency.IsCompleted && !transfer.Cleanup.IsCompleted;
                retainedBlocks = UnsafeUtility.LiveBlocks - blocks;
                retainedBytes = UnsafeUtility.LiveBytes - bytes;
                TestContext.WriteLine($"FRENT_TEMP_PENDING_HELD {kind} {pendingBefore} {transfer.BeforePending} {transfer.AfterPending} {pendingAfter} {transfer.Invalidated} {retainedBlocks} {retainedBytes} {transfer.OwnerThread}");
                var signal = state.AsSpan();
                Volatile.Write(ref signal[0], 1);
                if (transfer.Cleanup != default)
                {
                    var started = Stopwatch.GetTimestamp();
                    var spin = new SpinWait();
                    while (!transfer.Cleanup.IsCompleted && Stopwatch.GetElapsedTime(started).TotalSeconds < TimeoutSeconds)
                        spin.SpinOnce();
                    workerFinished = transfer.Cleanup.IsCompleted;
                }
            }
            finally
            {
                var signal = state.AsSpan();
                Volatile.Write(ref signal[0], 1);
                try { transfer.Cleanup.Complete(); }
                finally { dependency.Complete(); }
            }
            var finalBlocks = UnsafeUtility.LiveBlocks - blocks;
            var finalBytes = UnsafeUtility.LiveBytes - bytes;
            TestContext.WriteLine($"FRENT_TEMP_PENDING_FINAL {kind} {workerFinished} {state[1]} {state[2]} {caller} {finalBlocks} {finalBytes}");
            Assert.Multiple(() =>
            {
                Assert.That(transfer.OwnerThread, Is.EqualTo(caller), "synchronous parent owns its local allocation");
                Assert.That(transfer.Result, Is.EqualTo(73));
                Assert.That(pendingBefore && transfer.BeforePending && transfer.AfterPending && pendingAfter, Is.True, "dependency remained genuinely pending through the transfer and parent return");
                Assert.That(transfer.Cleanup, Is.Not.EqualTo(default(JobHandle)), "real deferred cleanup handle");
                Assert.That(transfer.Cleanup, Is.Not.EqualTo(dependency), "not a completed-input synchronous disposal");
                Assert.That(transfer.Invalidated, Is.True, "local handle invalidated immediately");
                Assert.That(retainedBlocks, Is.EqualTo(1), "one transferred live buffer while dependent job is held");
                Assert.That(retainedBytes, Is.EqualTo(LocalLength * sizeof(int)));
                Assert.That(workerFinished, Is.True, "cleanup finished without caller Complete (bounded worker prerequisite)");
                Assert.That(state[1], Is.EqualTo(2), "independent dependency completed normally");
                Assert.That(state[2], Is.Positive);
                Assert.That(dependency.IsCompleted && transfer.Cleanup.IsCompleted, Is.True);
                Assert.That(finalBlocks, Is.Zero);
                Assert.That(finalBytes, Is.Zero);
            });
        }
    }
}
