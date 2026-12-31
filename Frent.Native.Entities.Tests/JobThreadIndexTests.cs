using System;
using System.Diagnostics;
using System.Threading;
using NUnit.Framework;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Jobs;
using Unity.Jobs.LowLevel.Unsafe;

#pragma warning disable CS0649

namespace UnityCompatTests
{
    public unsafe struct SlotProbe
    {
        public const int Stride = 16;
        public const int HeaderInts = 16;
        private const int First = 0, Second = 1, FirstIndex = 2, SecondIndex = 3, FirstReady = 4, SecondReady = 5, Timeouts = 6, Collisions = 7, OutOfRange = 8, Mismatches = 9, Visits = 10;

        [NativeDisableUnsafePtrRestriction] public int* Header;
        [NativeDisableUnsafePtrRestriction] public int* Busy;
        public int Count;

        public static SlotProbe Create()
        {
            int count = JobsUtility.ThreadIndexCount;
            long bytes = (HeaderInts + (long)count * Stride) * sizeof(int);
            int* p = (int*)System.Runtime.InteropServices.NativeMemory.AllocZeroed((nuint)bytes);
            return new SlotProbe { Header = p, Busy = p + HeaderInts, Count = count };
        }

        public void Free() => System.Runtime.InteropServices.NativeMemory.Free(Header);

        public void Visit(int index, int spins)
        {
            Interlocked.Increment(ref Header[Visits]);
            if (JobsUtility.ThreadIndex != index) Interlocked.Increment(ref Header[Mismatches]);
            if ((uint)index >= (uint)Count)
            {
                Interlocked.Increment(ref Header[OutOfRange]);
                return;
            }
            ref int busy = ref Busy[index * Stride];
            bool entered = Interlocked.CompareExchange(ref busy, 1, 0) == 0;
            if (!entered) Interlocked.Increment(ref Header[Collisions]);
            Thread.SpinWait(spins);
            if (entered) Volatile.Write(ref busy, 0);
        }

        public void Meet(int index)
        {
            int tid = Environment.CurrentManagedThreadId;
            int first = Interlocked.CompareExchange(ref Header[First], tid, 0);
            if (first == 0)
            {
                Volatile.Write(ref Header[FirstIndex], index);
                Volatile.Write(ref Header[FirstReady], 1);
                WaitFor(ref Header[SecondReady]);
            }
            else if (first != tid && Interlocked.CompareExchange(ref Header[Second], tid, 0) == 0)
            {
                Volatile.Write(ref Header[SecondIndex], index);
                Volatile.Write(ref Header[SecondReady], 1);
                WaitFor(ref Header[FirstReady]);
            }
        }

        private void WaitFor(ref int ready)
        {
            long deadline = Stopwatch.GetTimestamp() + 5 * Stopwatch.Frequency;
            SpinWait spin = default;
            while (Volatile.Read(ref ready) == 0)
            {
                if (Stopwatch.GetTimestamp() >= deadline)
                {
                    Interlocked.Increment(ref Header[Timeouts]);
                    return;
                }
                spin.SpinOnce();
            }
        }

        public void AssertExclusive(int visits)
        {
            int* h = Header;
            Assert.Multiple(() =>
            {
                Assert.That(h[Visits], Is.EqualTo(visits), "visits");
                Assert.That(h[OutOfRange], Is.Zero, "indices outside [0, ThreadIndexCount)");
                Assert.That(h[Collisions], Is.Zero, "two running jobs shared an index");
                Assert.That(h[Mismatches], Is.Zero, "the injected index and JobsUtility.ThreadIndex differ");
            });
        }

        public void AssertMet()
        {
            int* h = Header;
            Assert.Multiple(() =>
            {
                Assert.That(h[Timeouts], Is.Zero, "two threads did not overlap before the deadline");
                Assert.That(h[Second], Is.Not.EqualTo(h[First]).And.Not.Zero);
                Assert.That(h[SecondIndex], Is.Not.EqualTo(h[FirstIndex]), "overlapping threads got one index");
            });
        }
    }

    public unsafe struct InnerSlotWriter
    {
        public byte Pad;
        [NativeSetThreadIndex] private int _index;
        public char Mark;
        public int Index => _index;
    }

    public unsafe struct OuterSlotWriter
    {
        public bool Flag;
        public InnerSlotWriter Inner;
        public double Guard;
    }

    public partial struct NestedIndexJobEntity : IJobEntity
    {
        public bool Lead;
        public OuterSlotWriter Writer;
        public SlotProbe Probe;
        public int Spins;

        public void Execute(ref Pos pos)
        {
            Probe.Visit(Writer.Inner.Index, Spins);
            Probe.Meet(Writer.Inner.Index);
            pos.X += 1f;
        }
    }

    [NonParallelizable]
    public unsafe class JobThreadIndexTests
    {
        private struct DirectChunkJob : IJobChunk
        {
            public char Lead;
            [NativeSetThreadIndex] public int Index;
            public SlotProbe Probe;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                Probe.Visit(Index, 200);
                Probe.Meet(Index);
            }
        }

        private struct TlsChunkJob : IJobChunk
        {
            public SlotProbe Probe;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                int index = JobsUtility.ThreadIndex;
                Probe.Visit(index, 200);
                Probe.Meet(index);
            }
        }

        private struct PaddedParallelJob : IJobParallelFor
        {
            public bool A;
            public bool B;
            public bool C;
            public char D;
            [NativeSetThreadIndex] private int _direct;
            public bool E;
            public OuterSlotWriter Writer;
            public long Tail;
            public SlotProbe Probe;
            [NativeDisableParallelForRestriction] public NativeArray<int> Bad;

            public void Execute(int index)
            {
                bool intact = A && B && C && D == 'x' && E && Tail == 0x1122334455667788 && Writer.Flag && Writer.Guard == 2.5 && Writer.Inner.Pad == 7 && Writer.Inner.Mark == 'y';
                if (!intact || _direct != Writer.Inner.Index) Bad[index] = 1;
                Probe.Visit(_direct, 50);
            }
        }

        private struct SingleSlotJob : IJob
        {
            public OuterSlotWriter Writer;
            public SlotProbe Probe;
            public int Rounds;

            public void Execute()
            {
                for (int i = 0; i < Rounds; i++) Probe.Visit(Writer.Inner.Index, 100);
            }
        }

        private struct ForSlotJob : IJobFor
        {
            [NativeSetThreadIndex] private int _index;
            public SlotProbe Probe;
            public void Execute(int index) => Probe.Visit(_index, 50);
        }

        private struct BatchSlotJob : IJobParallelForBatch
        {
            public InnerSlotWriter Writer;
            public SlotProbe Probe;
            public void Execute(int startIndex, int count)
            {
                for (int i = 0; i < count; i++) Probe.Visit(Writer.Index, 50);
            }
        }

        private struct DeferSlotJob : IJobParallelForDefer
        {
            public InnerSlotWriter Writer;
            public SlotProbe Probe;
            public void Execute(int index) => Probe.Visit(Writer.Index, 50);
        }

        private struct FlaggedDeferJob : IJobParallelForDefer
        {
            public bool A;
            public bool B;
            public bool C;
            public char D;
            public NativeArray<int> Input;
            public bool E;
            public long Guard;
            [NativeDisableParallelForRestriction] public NativeArray<int> Output;

            public void Execute(int index)
                => Output[index] = A && B && C && D == 'x' && E && Guard == -1 && Input.Length == Output.Length ? Input[index] * 3 : -1;
        }

        private struct ThrowingSlotJob : IJobParallelFor
        {
            [NativeSetThreadIndex] private int _index;
            public void Execute(int index)
            {
                if (index == 100 && _index >= 0) throw new InvalidOperationException("slot job failed");
            }
        }

        private struct NestedCompleteJob : IJob
        {
            [NativeSetThreadIndex] private int _index;
            public SlotProbe Probe;
            [NativeDisableUnsafePtrRestriction] public int* Changed;

            public void Execute()
            {
                int before = _index;
                Probe.Visit(before, 100);
                for (int i = 0; i < 20; i++)
                {
                    new ForSlotJob { Probe = Probe }.ScheduleParallel(64, 1).Complete();
                    if (JobsUtility.ThreadIndex != before) Interlocked.Increment(ref *Changed);
                    Probe.Visit(before, 100);
                }
            }
        }

        private struct SlowSlotJob : IJobFor
        {
            [NativeSetThreadIndex] private int _index;
            public SlotProbe Probe;
            public void Execute(int index) => Probe.Visit(_index, 20000);
        }

        private struct TlsRunJob : IJob
        {
            public SlotProbe Probe;
            public int Rounds;

            public void Execute()
            {
                for (int i = 0; i < Rounds; i++) Probe.Visit(JobsUtility.ThreadIndex, 100);
            }
        }

        private struct LockHolderJob : IJob
        {
            [NativeDisableUnsafePtrRestriction] public int* Gate;

            public void Execute()
            {
                while (Interlocked.CompareExchange(ref Gate[0], 1, 0) != 0) Thread.Yield();
                Volatile.Write(ref Gate[1], 1);
                long deadline = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 4;
                while (Volatile.Read(ref Gate[2]) < JobsUtility.ThreadIndexCount - 1 && Stopwatch.GetTimestamp() < deadline) Thread.Yield();
                Gate[3] = JobsUtility.ThreadIndex;
                Volatile.Write(ref Gate[0], 0);
            }
        }

        private struct LockWaiterJob : IJobFor
        {
            [NativeSetThreadIndex] private int _index;
            [NativeDisableUnsafePtrRestriction] public int* Gate;

            public void Execute(int index)
            {
                Interlocked.Increment(ref Gate[2]);
                while (Interlocked.CompareExchange(ref Gate[0], 1, 0) != 0) Thread.Yield();
                Volatile.Write(ref Gate[0], 0);
                Interlocked.Add(ref Gate[4], _index >= 0 ? 1 : 0);
            }
        }

        private struct GatedNestedJob : IJob
        {
            [NativeSetThreadIndex] private int _index;
            public SlotProbe Probe;
            public int Id;
            public int Total;
            [NativeDisableUnsafePtrRestriction] public int* Gate;

            public void Execute()
            {
                Probe.Visit(_index, 10);
                Interlocked.Increment(ref Gate[0]);
                if (!Reached(ref Gate[0], Total)) return;
                if (Id != 0)
                {
                    Reached(ref Gate[1], 1);
                    return;
                }
                new SlowSlotJob { Probe = Probe }.ScheduleParallel(256, 1).Complete();
                Volatile.Write(ref Gate[1], 1);
            }

            private bool Reached(ref int value, int target)
            {
                long deadline = Stopwatch.GetTimestamp() + 10 * Stopwatch.Frequency;
                SpinWait spin = default;
                while (Volatile.Read(ref value) < target)
                {
                    if (Stopwatch.GetTimestamp() >= deadline)
                    {
                        Interlocked.Increment(ref Gate[2]);
                        return false;
                    }
                    spin.SpinOnce();
                }
                return true;
            }
        }

        private static World SpawnChunks(out EntityQuery query, out int chunks)
        {
            var world = new World("thread_index");
            EntityManager em = world.EntityManager;
            using (var ents = new NativeArray<Entity>(4096, Allocator.TempJob))
                em.CreateEntity(em.CreateArchetype(ComponentType.ReadWrite<Pos>(), ComponentType.ReadWrite<Vel>()), ents);
            query = em.CreateEntityQuery(ComponentType.ReadWrite<Pos>());
            chunks = query.CalculateChunkCount();
            return world;
        }

        private struct WarmJob : IJobFor
        {
            [NativeDisableUnsafePtrRestriction] public int* Threads;

            public void Execute(int index)
            {
                int tid = Environment.CurrentManagedThreadId;
                int first = Interlocked.CompareExchange(ref Threads[0], tid, 0);
                if (first != 0 && first != tid) Volatile.Write(ref Threads[1], tid);
                Thread.SpinWait(2000);
            }
        }

        private int _workers;

        [OneTimeSetUp]
        public void StartWorkerThreads()
        {
            int workers = JobsUtility.JobWorkerCount;
            JobsUtility.JobWorkerCount = Math.Max(2, Environment.ProcessorCount);
            int* threads = stackalloc int[2];
            try
            {
                long deadline = Stopwatch.GetTimestamp() + 10 * Stopwatch.Frequency;
                do
                {
                    threads[0] = threads[1] = 0;
                    new WarmJob { Threads = threads }.ScheduleParallel(64, 1).Complete();
                }
                while (threads[1] == 0 && Stopwatch.GetTimestamp() < deadline);
                Assert.That(threads[1], Is.Not.Zero, "no second job thread started");
            }
            finally { JobsUtility.JobWorkerCount = workers; }
        }

        [SetUp]
        public void SetUp()
        {
            _workers = JobsUtility.JobWorkerCount;
            JobsUtility.JobWorkerCount = Math.Max(2, Environment.ProcessorCount);
        }

        [TearDown]
        public void TearDown() => JobsUtility.JobWorkerCount = _workers;

        [Test]
        public void GeneratedEntityJob_NestedIndex_IsDistinctOnOverlappingThreads()
        {
            using World world = SpawnChunks(out EntityQuery query, out _);
            SlotProbe probe = SlotProbe.Create();
            try
            {
                new NestedIndexJobEntity { Probe = probe, Spins = 20 }.ScheduleParallel(query, default).Complete();
                probe.AssertExclusive(4096);
                probe.AssertMet();
                using NativeArray<Pos> rows = query.ToComponentDataArray<Pos>(Allocator.TempJob);
                for (int i = 0; i < rows.Length; i++) Assert.That(rows[i].X, Is.EqualTo(1f));
            }
            finally { probe.Free(); }
        }

        [Test]
        public void ChunkJob_DirectIndex_IsDistinctOnOverlappingThreads()
        {
            using World world = SpawnChunks(out EntityQuery query, out _);
            SlotProbe probe = SlotProbe.Create();
            try
            {
                new DirectChunkJob { Probe = probe }.ScheduleParallel(query).Complete();
                probe.AssertMet();
                Assert.That(probe.Header[8] + probe.Header[7] + probe.Header[9], Is.Zero);
            }
            finally { probe.Free(); }
        }

        [Test]
        public void ChunkJob_JobsUtilityIndex_IsDistinctOnOverlappingThreads()
        {
            using World world = SpawnChunks(out EntityQuery query, out _);
            SlotProbe probe = SlotProbe.Create();
            try
            {
                new TlsChunkJob { Probe = probe }.ScheduleParallel(query).Complete();
                probe.AssertMet();
                Assert.That(probe.Header[8] + probe.Header[7] + probe.Header[9], Is.Zero);
            }
            finally { probe.Free(); }
        }

        [Test]
        public void ParallelJob_WritesOnlyTheAnnotatedFields()
        {
            SlotProbe probe = SlotProbe.Create();
            var bad = new NativeArray<int>(2048, Allocator.TempJob);
            try
            {
                var job = new PaddedParallelJob { A = true, B = true, C = true, D = 'x', E = true, Tail = 0x1122334455667788, Probe = probe, Bad = bad };
                job.Writer.Flag = true;
                job.Writer.Guard = 2.5;
                job.Writer.Inner.Pad = 7;
                job.Writer.Inner.Mark = 'y';
                job.Schedule(2048, 16).Complete();
                for (int i = 0; i < bad.Length; i++) Assert.That(bad[i], Is.Zero, "item " + i);
                probe.AssertExclusive(2048);
                job.Run(64);
                probe.AssertExclusive(2048 + 64);
            }
            finally
            {
                bad.Dispose();
                probe.Free();
            }
        }

        [Test]
        public void DeferredJob_WithBoolAndCharFields_ReadsItsList()
        {
            var list = new NativeList<int>(4, Allocator.TempJob);
            var output = new NativeArray<int>(512, Allocator.TempJob);
            try
            {
                JobHandle fill = new FillListJob { List = list, Count = 512 }.Schedule();
                var job = new FlaggedDeferJob { A = true, B = true, C = true, D = 'x', E = true, Guard = -1, Input = list.AsDeferredJobArray(), Output = output };
                job.Schedule(list, 16, fill).Complete();
                for (int i = 0; i < output.Length; i++) Assert.That(output[i], Is.EqualTo(list[i] * 3), "item " + i);
            }
            finally
            {
                output.Dispose();
                list.Dispose();
            }
        }

        private struct FillListJob : IJob
        {
            public NativeList<int> List;
            public int Count;

            public void Execute()
            {
                for (int i = 0; i < Count; i++) List.Add(i + 1);
            }
        }

        [Test]
        public void ConcurrentJobsOfEveryKind_NeverShareAnIndex()
        {
            SlotProbe probe = SlotProbe.Create();
            var list = new NativeList<int>(1024, Allocator.TempJob);
            list.ResizeUninitialized(1024);
            try
            {
                int visits = 0;
                for (int round = 0; round < 30; round++)
                {
                    JobHandle a = new SingleSlotJob { Probe = probe, Rounds = 64 }.Schedule();
                    JobHandle b = new ForSlotJob { Probe = probe }.ScheduleParallel(512, 8);
                    JobHandle c = new BatchSlotJob { Probe = probe }.ScheduleBatch(512, 8);
                    JobHandle d = new DeferSlotJob { Probe = probe }.Schedule(list, 8);
                    JobHandle e = new DeferSlotJob { Probe = probe }.Schedule(list, 8, a);
                    JobHandle f = new ForSlotJob { Probe = probe }.Schedule(128);
                    new SingleSlotJob { Probe = probe, Rounds = 32 }.Run();
                    new ForSlotJob { Probe = probe }.Run(32);
                    JobHandle.CombineDependencies(JobHandle.CombineDependencies(a, b, c), JobHandle.CombineDependencies(d, e, f)).Complete();
                    visits += 64 + 512 + 512 + 1024 + 1024 + 128 + 32 + 32;
                }
                probe.AssertExclusive(visits);
            }
            finally
            {
                list.Dispose();
                probe.Free();
            }
        }

        [Test]
        public void MoreWorkersThanIndices_StillNeverShareAnIndex()
        {
            JobsUtility.JobWorkerCount = JobsUtility.ThreadIndexCount * 3;
            SlotProbe probe = SlotProbe.Create();
            try
            {
                for (int round = 0; round < 10; round++)
                {
                    JobHandle a = new ForSlotJob { Probe = probe }.ScheduleParallel(1024, 1);
                    JobHandle b = new ForSlotJob { Probe = probe }.ScheduleParallel(1024, 1);
                    JobHandle c = new ForSlotJob { Probe = probe }.ScheduleParallel(1024, 1);
                    JobHandle.CombineDependencies(a, b, c).Complete();
                }
                probe.AssertExclusive(10 * 3 * 1024);
            }
            finally { probe.Free(); }
        }

        [Test]
        public void NestedCompletion_FinishesWhenEveryIndexIsTaken_AndKeepsItsIndex()
        {
            SlotProbe probe = SlotProbe.Create();
            int changed = 0;
            try
            {
                int jobs = JobsUtility.ThreadIndexCount * 2;
                using var handles = new NativeArray<JobHandle>(jobs, Allocator.TempJob);
                NativeArray<JobHandle> writable = handles;
                for (int i = 0; i < jobs; i++) writable[i] = new NestedCompleteJob { Probe = probe, Changed = &changed }.Schedule();
                JobHandle all = JobHandle.CombineDependencies(handles);
                long deadline = Stopwatch.GetTimestamp() + 20 * Stopwatch.Frequency;
                while (!all.IsCompleted)
                {
                    if (Stopwatch.GetTimestamp() >= deadline) Assert.Fail("nested completions did not finish");
                    Thread.Sleep(1);
                }
                all.Complete();
                Assert.That(changed, Is.Zero);
                probe.AssertExclusive(jobs * (21 + 20 * 64));
            }
            finally { probe.Free(); }
        }

        [Test]
        public void NestedCompletion_LendsItsIndexToHelpersWhenAllOthersAreTaken()
        {
            SlotProbe probe = SlotProbe.Create();
            int* gate = stackalloc int[3];
            gate[0] = gate[1] = gate[2] = 0;
            try
            {
                int jobs = JobsUtility.ThreadIndexCount - 1;
                var handles = new NativeArray<JobHandle>(jobs, Allocator.TempJob);
                for (int i = 0; i < jobs; i++) handles[i] = new GatedNestedJob { Probe = probe, Id = i, Total = jobs, Gate = gate }.Schedule();
                JobHandle all = JobHandle.CombineDependencies(handles);
                handles.Dispose();
                while (!all.IsCompleted) Thread.Sleep(1);
                all.Complete();
                Assert.That(gate[2], Is.Zero, "a job waited for an index that never came free");
                probe.AssertExclusive(jobs + 256);
            }
            finally { probe.Free(); }
        }

        [Test]
        public void ThrowingJobs_GiveTheirIndexBack()
        {
            for (int i = 0; i < JobsUtility.ThreadIndexCount * 4; i++)
            {
                Assert.Throws<AggregateException>(() => new ThrowingSlotJob().Schedule(256, 1).Complete());
                Assert.Throws<InvalidOperationException>(() => new ThrowingSlotJob().Run(256));
            }
            Assert.That(JobsUtility.IsExecutingJob, Is.False);
            Assert.That(JobThreadSlots.IsHeld, Is.False);
            Assert.That(JobThreadSlots.HeldCount, Is.Zero);
            Assert.That(JobsUtility.ThreadIndex, Is.Zero);
            SlotProbe probe = SlotProbe.Create();
            try
            {
                new ForSlotJob { Probe = probe }.ScheduleParallel(4096, 4).Complete();
                probe.AssertExclusive(4096);
            }
            finally { probe.Free(); }
        }

        [Test]
        public void RunOnTheCallingThread_KeepsOneIndexThatNoWorkerUses()
        {
            SlotProbe probe = SlotProbe.Create();
            try
            {
                JobHandle busy = new ForSlotJob { Probe = probe }.ScheduleParallel(20000, 16);
                for (int i = 0; i < 200; i++) new SingleSlotJob { Probe = probe, Rounds = 4 }.Run();
                busy.Complete();
                probe.AssertExclusive(20000 + 200 * 4);
            }
            finally { probe.Free(); }
        }

        [Test]
        public void WorkerJob_ReadsItsIndexWhileHoldingALockOthersWaitFor()
        {
            int* gate = (int*)System.Runtime.InteropServices.NativeMemory.AllocZeroed(5, sizeof(int));
            JobHandle holder = new LockHolderJob { Gate = gate }.Schedule();
            long deadline = Stopwatch.GetTimestamp() + 10 * Stopwatch.Frequency;
            while (Volatile.Read(ref gate[1]) == 0 && Stopwatch.GetTimestamp() < deadline) Thread.Sleep(0);
            Assert.That(gate[1], Is.EqualTo(1), "the first job did not start");
            JobHandle a = new LockWaiterJob { Gate = gate }.ScheduleParallel(64, 1);
            JobHandle b = new LockWaiterJob { Gate = gate }.ScheduleParallel(64, 1);
            JobHandle all = JobHandle.CombineDependencies(holder, a, b);
            while (!all.IsCompleted && Stopwatch.GetTimestamp() < deadline) Thread.Sleep(1);
            Assert.That(all.IsCompleted, Is.True, "a job holding the lock waited for an index that lock waiters held");
            all.Complete();
            Assert.That(gate[4], Is.EqualTo(128));
            Assert.That(gate[3], Is.InRange(1, JobsUtility.ThreadIndexCount - 1));
            System.Runtime.InteropServices.NativeMemory.Free(gate);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SecondCallingThread_GetsItsOwnIndex(bool marked)
        {
            SlotProbe probe = SlotProbe.Create();
            try
            {
                Exception? error = null;
                var other = new Thread(() =>
                {
                    try
                    {
                        for (int i = 0; i < 400; i++) RunOne();
                    }
                    catch (Exception ex) { error = ex; }
                });
                other.Start();
                for (int i = 0; i < 400; i++) RunOne();
                other.Join();
                Assert.That(error, Is.Null);
                probe.AssertExclusive(2 * 400 * 8);
            }
            finally { probe.Free(); }

            void RunOne()
            {
                if (marked) new SingleSlotJob { Probe = probe, Rounds = 8 }.Run();
                else new TlsRunJob { Probe = probe, Rounds = 8 }.Run();
            }
        }

        [Test]
        public void WarmRuns_DoNotAllocate()
        {
            using World world = SpawnChunks(out EntityQuery query, out _);
            SlotProbe probe = SlotProbe.Create();
            try
            {
                probe.Header[0] = probe.Header[1] = -1;
                for (int i = 0; i < 200; i++) RunAll(query, probe);
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 200; i++) RunAll(query, probe);
                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                Assert.That(bytes, Is.Zero);
            }
            finally { probe.Free(); }
        }

        private static void RunAll(EntityQuery query, SlotProbe probe)
        {
            new TlsChunkJob { Probe = probe }.Run(query);
            new DirectChunkJob { Probe = probe }.Run(query);
            new NestedIndexJobEntity { Probe = probe }.Run(query);
            new ForSlotJob { Probe = probe }.Run(16);
            new SingleSlotJob { Probe = probe, Rounds = 1 }.Run();
        }
    }
}
