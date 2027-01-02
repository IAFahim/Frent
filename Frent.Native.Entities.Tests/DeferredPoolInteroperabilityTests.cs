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
    public unsafe class DeferredPoolInteroperabilityTests
    {
        private const string FaultText = "retained deferred lease fault";
        private const int TimeoutSeconds = 10;

        private static void WaitForGate(int* gate)
        {
            long deadline = Stopwatch.GetTimestamp() + TimeoutSeconds * Stopwatch.Frequency;
            SpinWait spin = default;
            while (Volatile.Read(ref *gate) == 0)
            {
                if (Stopwatch.GetTimestamp() >= deadline) throw new TimeoutException("Deferred lease gate did not open");
                spin.SpinOnce();
            }
        }

        private static void WaitForCompletion(JobHandle handle)
        {
            long deadline = Stopwatch.GetTimestamp() + TimeoutSeconds * Stopwatch.Frequency;
            SpinWait spin = default;
            while (!handle.IsCompleted)
            {
                if (Stopwatch.GetTimestamp() >= deadline) throw new TimeoutException("Deferred fault was not published");
                spin.SpinOnce();
            }
        }

        private struct ObserveCase { }
        private struct AbsorbCase { }

        private struct FaultScratch
        {
            public int Count, OldGate, NextGate, OldHits, NextHits;
        }

        private struct DeferredLease<TCase> : IJobParallelForDefer where TCase : struct
        {
            public int* Gate;
            public int* Hits;
            public bool Fail;

            public void Execute(int index)
            {
                WaitForGate(Gate);
                if (index != 0 || !JobsUtility.IsExecutingJob)
                    throw new InvalidOperationException("Incorrect deferred lease context");
                Interlocked.Increment(ref *Hits);
                if (Fail) throw new InvalidOperationException(FaultText);
            }
        }

        private static AggregateException? Take(JobHandle handle)
        {
            try { handle.Complete(); }
            catch (AggregateException error) { return error; }
            return null;
        }

        private static void CheckFault(AggregateException? error, string owner)
        {
            Assert.That(error, Is.Not.Null, owner);
            var inner = error!.Flatten().InnerExceptions;
            Assert.That(inner.Count, Is.EqualTo(1), owner);
            Assert.That(inner[0], Is.TypeOf<InvalidOperationException>().With.Message.EqualTo(FaultText), owner);
        }

        private static Native.JobRecord* LiveRecord(JobHandle handle)
        {
            Native.JobRecord* record = handle.Inner._job;
            if (record == null) throw new InvalidOperationException("A positive deferred schedule must publish a record");
            Assert.That(handle.IsCompleted, Is.False, "the live lease must still be gated");
            long word = Volatile.Read(ref record->Word);
            Assert.That(Native.JobState.Generation(word), Is.EqualTo(handle.Inner._generation));
            int state = Native.JobState.State(word);
            Assert.That(state == Native.JobState.Pending || state == Native.JobState.Running, Is.True);
            Assert.That(record->ItemId, Is.GreaterThanOrEqualTo(0));
            return record;
        }

        private static void CheckRetainedFault(JobHandle handle, Native.JobRecord* record, int itemId)
        {
            long word = Volatile.Read(ref record->Word);
            Assert.That(handle.IsCompleted, Is.True);
            Assert.That(Native.JobState.Generation(word), Is.EqualTo(handle.Inner._generation));
            Assert.That(Native.JobState.State(word), Is.EqualTo(Native.JobState.Done));
            Assert.That(Volatile.Read(ref record->HasError), Is.EqualTo(1));
            Assert.That(record->ItemId, Is.EqualTo(itemId));
        }

        [Test]
        public void ReusedDeferredBodyKeepsTheOldFaultOwnedByItsRecordWhenObserved()
            => RetainedFault<ObserveCase>(false);

        [Test]
        public void ReusedDeferredBodyKeepsTheOldFaultOwnedByItsRecordWhenAbsorbed()
            => RetainedFault<AbsorbCase>(true);

        private static bool Drain(JobHandle handle, bool known, ref Exception? error)
        {
            if (!known) return false;
            try { _ = Take(handle); }
            catch (Exception ex) { error ??= ex; }
            try { return handle.IsCompleted; }
            catch (Exception ex)
            {
                error ??= ex;
                return false;
            }
        }

        private static void RetainedFault<TCase>(bool absorb) where TCase : struct
        {
            int previousWorkers = JobsUtility.JobWorkerCount;
            var scratch = (FaultScratch*)NativeMemory.AllocZeroed((nuint)sizeof(FaultScratch));
            scratch->Count = 1;
            JobHandle old = default;
            JobHandle next = default;
            bool oldKnown = true, nextKnown = true;
            try
            {
                JobsUtility.JobWorkerCount = 2;
                oldKnown = false;
                old = new DeferredLease<TCase> { Gate = &scratch->OldGate, Hits = &scratch->OldHits, Fail = true }.Schedule(&scratch->Count, 4);
                oldKnown = old.Inner._job != null;
                Native.JobRecord* oldRecord = LiveRecord(old);
                int oldId = oldRecord->ItemId;
                int oldGeneration = old.Inner._generation;
                Native.JobItem oldItem = Native.JobItem.Get(oldId);

                Volatile.Write(ref scratch->OldGate, 1);
                WaitForCompletion(old);
                CheckRetainedFault(old, oldRecord, oldId);
                Assert.That(Volatile.Read(ref scratch->OldHits), Is.EqualTo(1));

                nextKnown = false;
                next = new DeferredLease<TCase> { Gate = &scratch->NextGate, Hits = &scratch->NextHits }.Schedule(&scratch->Count, 4, absorb ? old : default);
                nextKnown = next.Inner._job != null;
                Native.JobRecord* nextRecord = LiveRecord(next);
                int nextId = nextRecord->ItemId;
                int nextGeneration = next.Inner._generation;
                Assert.That(nextRecord != oldRecord, Is.True, "an unobserved fault retains its own native record");
                Assert.That(nextId, Is.EqualTo(oldId), "the new live lease must reuse the released typed body");
                Assert.That(Native.JobItem.Get(nextId), Is.SameAs(oldItem));
                Assert.That(nextRecord->DepCount, Is.EqualTo(absorb ? 1 : 0));
                if (absorb)
                {
                    Assert.That((Native.JobRecord*)nextRecord->DepPtr[0] == oldRecord, Is.True);
                    Assert.That(nextRecord->DepGen[0], Is.EqualTo(oldGeneration));
                }
                CheckRetainedFault(old, oldRecord, oldId);
                Assert.That(Volatile.Read(ref scratch->NextHits), Is.Zero);

                if (!absorb)
                {
                    CheckFault(Take(old), "explicit old completion");
                    Assert.That(Take(old), Is.Null, "stale old completion");
                    Assert.That(next.IsCompleted, Is.False);
                    Assert.That(Volatile.Read(ref scratch->NextHits), Is.Zero);
                }

                Volatile.Write(ref scratch->NextGate, 1);
                var nextError = Take(next);
                if (absorb) CheckFault(nextError, "new completion inherits old fault");
                else Assert.That(nextError, Is.Null, "new independent completion");
                Assert.That(Take(next), Is.Null, "repeated new completion");
                Assert.That(Take(old), Is.Null, "repeated old completion");
                Assert.That(old.IsCompleted, Is.True);
                Assert.That(next.IsCompleted, Is.True);
                Assert.That(scratch->OldHits, Is.EqualTo(1));
                Assert.That(scratch->NextHits, Is.EqualTo(1));
                Assert.That(JobsUtility.IsExecutingJob, Is.False);
                TestContext.WriteLine($"absorb={absorb} oldId={oldId} newId={nextId} oldGeneration={oldGeneration} newGeneration={nextGeneration} oldHits={scratch->OldHits} newHits={scratch->NextHits}");
            }
            finally
            {
                Volatile.Write(ref scratch->OldGate, 1);
                Volatile.Write(ref scratch->NextGate, 1);
                Exception? cleanup = null;
                bool nextTerminal = Drain(next, nextKnown, ref cleanup);
                bool oldTerminal = Drain(old, oldKnown, ref cleanup);
                bool released = oldTerminal && nextTerminal;
                if (released)
                {
                    NativeMemory.Free(scratch);
                    JobsUtility.JobWorkerCount = previousWorkers;
                }
                TestContext.WriteLine($"FRENT_POOL_FAULT_RETIRE absorb={absorb} oldKnown={oldKnown} nextKnown={nextKnown} oldTerminal={oldTerminal} nextTerminal={nextTerminal} storageReleased={released} workerCountRestored={released} cleanupError={cleanup != null}");
                Assert.That(released, Is.True, "unverified job terminal state; retain storage and stop this isolated process");
                Assert.That(cleanup, Is.Null, "unexpected completion cleanup error");
            }
        }

    }
}
