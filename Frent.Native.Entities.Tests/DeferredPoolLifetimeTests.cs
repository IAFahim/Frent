using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using NUnit.Framework;
using Unity.Jobs;
using Unity.Jobs.LowLevel.Unsafe;
using Native = Frent.Native;

namespace UnityCompatTests
{
    [NonParallelizable]
    public unsafe class DeferredPoolLifetimeTests
    {
        private const int Peak = 192;

        private struct Slot : Native.IRangeBody
        {
            public object? Payload;
            public int Marker;
            public void Execute(int start, int end, int threadIndex) { }
        }

        private static void TrackSlot(Native.JobItem<Slot>[] items, bool[] owns, int at,
            Native.JobItem<Slot> item, ref bool consistent)
        {
            if ((uint)at >= (uint)items.Length || owns[at] || item == null)
            {
                consistent = false;
                throw new InvalidOperationException("Invalid typed lease admission");
            }
            for (int i = 0; i < owns.Length; i++)
            {
                if (owns[i] && ReferenceEquals(items[i], item))
                {
                    consistent = false;
                    throw new InvalidOperationException("Duplicate active typed lease");
                }
            }
            items[at] = item;
            owns[at] = true;
        }

        [Test]
        public void FirstBurstReturnAndSamePeakReuseAreAllocationFree()
        {
            var items = new Native.JobItem<Slot>[Peak];
            var reused = new Native.JobItem<Slot>[Peak];
            var owns = new bool[Peak];
            var current = items;
            var payload = new object();
            bool operationKnown = true, consistent = true, bodyPassed = false;
            long third = 0;
            Exception? cleanup = null;
            try
            {
                for (int i = 0; i < 3; i++)
                {
                    long beforeThird = i == 2 ? GC.GetAllocatedBytesForCurrentThread() : 0;
                    operationKnown = false;
                    var item = Native.JobItem<Slot>.Rent();
                    operationKnown = true;
                    if (i == 2) third = GC.GetAllocatedBytesForCurrentThread() - beforeThird;
                    TrackSlot(current, owns, i, item, ref consistent);
                }
                for (int i = 0; i < Peak; i++)
                {
                    var item = items[i];
                    if (i >= 3)
                    {
                        operationKnown = false;
                        item = Native.JobItem<Slot>.Rent();
                        operationKnown = true;
                        TrackSlot(current, owns, i, item, ref consistent);
                    }
                    item.Total = 1;
                    item.Body = new Slot { Payload = payload, Marker = i + 1 };
                }

                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < Peak; i++)
                {
                    int at = i * 73 % Peak;
                    if (!owns[at])
                    {
                        consistent = false;
                        throw new InvalidOperationException("Invalid first return ownership");
                    }
                    owns[at] = false;
                    operationKnown = false;
                    items[at].Release();
                    operationKnown = true;
                }
                long returned = GC.GetAllocatedBytesForCurrentThread();
                bool valid = true;
                current = reused;
                for (int i = Peak - 1; i >= 0; i--)
                {
                    int at = i * 73 % Peak;
                    operationKnown = false;
                    var item = Native.JobItem<Slot>.Rent((Native.InitialPoolGrowth)(i % 3));
                    operationKnown = true;
                    TrackSlot(current, owns, at, item, ref consistent);
                    valid &= ReferenceEquals(item, items[at]);
                    valid &= item.Body.Payload == null && item.Body.Marker == 0;
                }
                for (int i = 0; i < Peak; i++)
                {
                    if (!owns[i])
                    {
                        consistent = false;
                        throw new InvalidOperationException("Invalid repeated return ownership");
                    }
                    owns[i] = false;
                    operationKnown = false;
                    reused[i].Release();
                    operationKnown = true;
                }
                long repeated = GC.GetAllocatedBytesForCurrentThread();
                TestContext.WriteLine($"FRENT_POOL_DIRECT valid={valid} third={third} firstReturn={returned - before} repeated={repeated - returned}");
                Assert.That(valid, Is.True);
                Assert.That(third, Is.Zero);
                Assert.That(repeated - returned, Is.Zero);
                Assert.That(returned - before, Is.Zero, "FRENT_POOL_DIRECT_FIRST_RETURN");
                bodyPassed = true;
            }
            finally
            {
                int cleanupReturns = 0;
                if (operationKnown && consistent)
                {
                    for (int i = 0; i < owns.Length; i++)
                    {
                        if (!owns[i]) continue;
                        owns[i] = false;
                        operationKnown = false;
                        try
                        {
                            current[i].Release();
                            operationKnown = true;
                            cleanupReturns++;
                        }
                        catch (Exception error)
                        {
                            cleanup = error;
                            break;
                        }
                    }
                }
                int retained = 0;
                for (int i = 0; i < owns.Length; i++) if (owns[i]) retained++;
                TestContext.WriteLine($"FRENT_POOL_DIRECT_RETIRE operationKnown={operationKnown} consistent={consistent} retained={retained} cleanupReturns={cleanupReturns} cleanupError={cleanup != null}");
                if (bodyPassed)
                {
                    Assert.That(operationKnown && consistent, Is.True);
                    Assert.That(retained, Is.Zero);
                    Assert.That(cleanup, Is.Null);
                }
            }
        }

        private struct GateJob : IJob
        {
            public int* Gate;
            public void Execute() => Wait(Gate);
        }

        private static void Wait(int* gate)
        {
            long until = Stopwatch.GetTimestamp() + 10 * Stopwatch.Frequency;
            SpinWait spin = default;
            while (Volatile.Read(ref *gate) == 0)
            {
                if (Stopwatch.GetTimestamp() >= until) throw new TimeoutException();
                spin.SpinOnce();
            }
        }

        private struct Burst : IJobParallelForDefer
        {
            public int* Gate;
            public int* Hits;
            public int Fail;

            public void Execute(int index)
            {
                Wait(Gate);
                if (!JobsUtility.IsExecutingJob || index != 0) throw new InvalidOperationException("context");
                Interlocked.Increment(ref *Hits);
                if (Fail != 0) throw new InvalidOperationException("expected fault");
            }
        }

        private struct BurstScratch
        {
            public int Count;
            public int Gate;
            public fixed int Hits[Peak];
        }

        private struct BurstLedger
        {
            readonly int requested;
            readonly bool needsDependency;

            public int Held { get; private set; }
            public bool DependencyKnown { get; private set; }
            public bool SubmissionKnown { get; private set; }
            public bool HasDependency { get; private set; }

            public static bool ValidPlan(int pending, int captured, int capacity)
                => capacity == Peak && pending >= 0 && pending <= capacity &&
                   captured >= 0 && captured <= capacity - pending && pending + captured > 0;

            public BurstLedger(int pending, int captured, int capacity)
            {
                if (!ValidPlan(pending, captured, capacity)) throw new ArgumentOutOfRangeException(nameof(pending));
                requested = pending + captured;
                needsDependency = pending > 0;
                Held = 0;
                DependencyKnown = true;
                SubmissionKnown = true;
                HasDependency = false;
            }

            public void BeginDependency()
            {
                if (!needsDependency || !DependencyKnown || HasDependency || Held != 0 || !SubmissionKnown)
                    throw new InvalidOperationException("Invalid dependency admission");
                DependencyKnown = false;
            }

            public void FinishDependency(bool published)
            {
                if (DependencyKnown || !published) throw new InvalidOperationException("Unknown dependency handle");
                HasDependency = true;
                DependencyKnown = true;
            }

            public void BeginJob()
            {
                if (!DependencyKnown || needsDependency && !HasDependency || !SubmissionKnown || Held >= requested)
                    throw new InvalidOperationException("Invalid deferred job admission");
                SubmissionKnown = false;
            }

            public void FinishJob(bool published)
            {
                if (SubmissionKnown || !published || Held >= requested)
                    throw new InvalidOperationException("Unknown deferred job handle");
                Held++;
                SubmissionKnown = true;
            }

            public bool CanRelease(bool dependencyTerminal, int knownTerminals)
                => DependencyKnown && SubmissionKnown && dependencyTerminal && knownTerminals == Held;
        }

        [Test]
        public void MixedPeaksThenNoOpAndFaultReturnAllLeases()
        {
            int workers = JobsUtility.JobWorkerCount;
            bool canRestoreWorkers = true;
            JobsUtility.JobWorkerCount = 2;
            try
            {
                var handles = new JobHandle[Peak];
                RunBurst(handles, ref canRestoreWorkers, 96, 0);
                RunBurst(handles, ref canRestoreWorkers, 0, 96);
                RunBurst(handles, ref canRestoreWorkers, 96, 96);
                RunBurst(handles, ref canRestoreWorkers, 96, 96, warm: true, reverse: true);
                RunBurst(handles, ref canRestoreWorkers, 96, 96, warm: true, cancel: true);
                RunBurst(handles, ref canRestoreWorkers, 96, 96, cancel: true, fault: 117, reverse: true);
                RunBurst(handles, ref canRestoreWorkers, 96, 96, fault: 17);
                RunBurst(handles, ref canRestoreWorkers, 96, 96, warm: true, reverse: true);
            }
            finally
            {
                if (canRestoreWorkers) JobsUtility.JobWorkerCount = workers;
                TestContext.WriteLine($"FRENT_POOL_BURST_WORKERS restored={canRestoreWorkers}");
            }
        }

        private static void RunBurst(JobHandle[] handles, ref bool canRestoreWorkers, int pending, int captured,
            bool warm = false, bool cancel = false, int fault = -1, bool reverse = false)
        {
            var ledger = new BurstLedger(pending, captured, handles.Length);
            if (fault < -1 || fault >= pending + captured) throw new ArgumentOutOfRangeException(nameof(fault));
            var scratch = (BurstScratch*)NativeMemory.AllocZeroed((nuint)sizeof(BurstScratch));
            if (scratch == null) throw new OutOfMemoryException();
            scratch->Count = 1;
            JobHandle dependency = default;
            Exception? failure = null, cleanup = null;
            int failed = -1, failures = 0, knownTerminals = 0;
            bool allHeld = true, dependencyTerminal = false, canFree = true;
            canRestoreWorkers = false;
            try
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                long scheduled;
                try
                {
                    if (pending > 0)
                    {
                        ledger.BeginDependency();
                        dependency = new GateJob { Gate = &scratch->Gate }.Schedule();
                        ledger.FinishDependency(dependency.Inner._job != null);
                    }
                    for (int i = 0; i < pending + captured; i++)
                    {
                        ledger.BeginJob();
                        var job = new Burst { Gate = &scratch->Gate, Hits = scratch->Hits + i, Fail = i == fault ? 1 : 0 };
                        handles[i] = job.Schedule(&scratch->Count, 4, i < pending ? dependency : default);
                        bool distinct = handles[i].Inner._job != null && (!ledger.HasDependency || handles[i].Inner._job != dependency.Inner._job);
                        for (int j = 0; distinct && j < ledger.Held; j++) distinct = handles[i].Inner._job != handles[j].Inner._job;
                        ledger.FinishJob(distinct);
                    }
                    if (cancel) Volatile.Write(ref scratch->Count, 0);
                    for (int i = 0; i < ledger.Held; i++) allHeld &= !handles[i].IsCompleted;
                    scheduled = GC.GetAllocatedBytesForCurrentThread();
                }
                finally
                {
                    canFree = false;
                    Volatile.Write(ref scratch->Gate, 1);
                    for (int i = 0; i < ledger.Held; i++)
                    {
                        int at = reverse ? ledger.Held - i - 1 : i;
                        try { handles[at].Complete(); }
                        catch (Exception ex) { failure = ex; failed = at; failures++; }
                        try { if (handles[at].IsCompleted) knownTerminals++; }
                        catch (Exception ex) { cleanup ??= ex; }
                    }
                    if (ledger.DependencyKnown)
                    {
                        try { dependency.Complete(); }
                        catch (Exception ex) { cleanup ??= ex; }
                        try { dependencyTerminal = dependency.IsCompleted; }
                        catch (Exception ex) { cleanup ??= ex; }
                    }
                    canFree = ledger.CanRelease(dependencyTerminal, knownTerminals);
                }
                long completed = GC.GetAllocatedBytesForCurrentThread();
                if (!canFree) throw new InvalidOperationException("Unverified deferred admission or terminal state");
                if (cleanup != null) throw new InvalidOperationException("Unexpected dependency or terminal observation error", cleanup);
                for (int i = 0; i < ledger.Held; i++) handles[i].Complete();
                long repeated = GC.GetAllocatedBytesForCurrentThread();
                TestContext.WriteLine($"pending={pending} captured={captured} cancel={cancel} fault={fault} schedule={scheduled - before} complete={completed - scheduled} repeated={repeated - completed}");
                Assert.That(allHeld, Is.True);
                Assert.That(failures, Is.EqualTo(fault < 0 ? 0 : 1));
                Assert.That(failed, Is.EqualTo(fault));
                if (fault >= 0)
                {
                    Assert.That(failure, Is.TypeOf<AggregateException>());
                    var errors = ((AggregateException)failure!).Flatten().InnerExceptions;
                    Assert.That(errors.Count, Is.EqualTo(1));
                    Assert.That(errors[0], Is.TypeOf<InvalidOperationException>().With.Message.EqualTo("expected fault"));
                }
                for (int i = 0; i < ledger.Held; i++)
                    Assert.That(scratch->Hits[i], Is.EqualTo(cancel && i < pending ? 0 : 1));
                Assert.That(JobsUtility.IsExecutingJob, Is.False);
                Assert.That(repeated - completed, Is.Zero);
                if (warm) Assert.That(scheduled - before, Is.Zero);
                if (ledger.Held == Peak && fault < 0) Assert.That(completed - scheduled, Is.Zero, "FRENT_POOL_BURST_PEAK_COMPLETE");
            }
            finally
            {
                if (canFree)
                {
                    NativeMemory.Free(scratch);
                    canRestoreWorkers = true;
                }
                TestContext.WriteLine($"FRENT_POOL_BURST_RETIRE pending={pending} captured={captured} held={ledger.Held} dependencyKnown={ledger.DependencyKnown} submissionKnown={ledger.SubmissionKnown} dependencyTerminal={dependencyTerminal} knownTerminals={knownTerminals} storageReleased={canFree} cleanupError={cleanup != null}");
            }
        }
    }
}
