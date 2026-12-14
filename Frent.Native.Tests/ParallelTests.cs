using System.Collections.Concurrent;

namespace Frent.Native.Tests;

public unsafe class ParallelTests : WorldTest
{
    static readonly int[] ThreadCounts = { 1, 2, 4 };

    struct VisitChunks : IChunkJob
    {
        public ComponentType Counter;
        public int* ChunkHits;
        public int* ThreadOfChunk;
        public void Execute(in ChunkView chunk, int index)
        {
            Interlocked.Increment(ref ChunkHits[index]);
            ThreadOfChunk[index] = chunk.ThreadIndex;
            var c = chunk.GetComponents<Counter>(Counter);
            for (int i = 0; i < chunk.Count; i++) c[i].Visits++;
        }
    }

    struct Move : IForEach<Position, Velocity>
    {
        public float Dt;
        public void Execute(ref Position p, ref Velocity v) { p.X += v.X * Dt; p.Y += v.Y * Dt; p.Z += v.Z; }
    }

    struct MoveWithEntity : IForEachWithEntity<Position, Velocity>
    {
        public void Execute(Entity e, ref Position p, ref Velocity v) { p.X += e.Index; p.Y += v.Y; }
    }

    struct Count1 : IForEach<Counter>
    {
        public void Execute(ref Counter c) => c.Visits++;
    }

    struct Four : IForEachWithEntity<Position, Velocity, Health, Counter>
    {
        public void Execute(Entity e, ref Position p, ref Velocity v, ref Health h, ref Counter c) { h.Value += e.Index; c.Visits++; p.X += v.X; }
    }

    struct Indices : IParallelForJob
    {
        public int* Hits;
        public void Execute(int start, int end, int threadIndex)
        {
            for (int i = start; i < end; i++) Interlocked.Increment(ref Hits[i]);
        }
    }

    struct ThrowAt : IParallelForJob
    {
        public int At;
        public void Execute(int start, int end, int threadIndex)
        {
            if (At >= start && At < end) throw new InvalidOperationException("boom " + At);
        }
    }

    struct Nested : IChunkJob
    {
        public NativeQuery Inner;
        public ComponentType Counter;
        public int* Total;
        public void Execute(in ChunkView chunk, int index)
        {
            var job = new CountEntities { Total = Total };
            Inner.ScheduleParallel(job, ScheduleOptions.Threads(4, 1));
        }
    }

    struct CountEntities : IChunkJob
    {
        public int* Total;
        public void Execute(in ChunkView chunk, int index) => Interlocked.Add(ref *Total, chunk.Count);
    }

    struct RecordThreads : IParallelForJob
    {
        public int* ManagedThreadOfIndex; // [128]
        public int* Conflicts;
        public void Execute(int start, int end, int threadIndex)
        {
            Assert.That(threadIndex, Is.InRange(0, EntityCommandBuffer.ThreadSlotCount - 1));
            int me = Environment.CurrentManagedThreadId;
            int prev = Interlocked.CompareExchange(ref ManagedThreadOfIndex[threadIndex], me, 0);
            if (prev != 0 && prev != me) Interlocked.Increment(ref *Conflicts);
            Thread.SpinWait(200);
        }
    }

    private Entity[] MakeMovers(int n)
    {
        var es = new Entity[n];
        for (int i = 0; i < n; i++) es[i] = World.CreateEntity(new Position(i, 0, 0), new Velocity(1, 0.5f, 2));
        // a second archetype that also matches, with a partly filled last chunk
        for (int i = 0; i < n / 3; i++) World.CreateEntity(new Position(-i, 0, 0), new Velocity(2, 1, 1), new Health(i));
        return es;
    }

    [Test]
    public void ScheduleParallelVisitsEveryChunkOnceForEveryThreadCount([Values(1, 100, 20_000)] int n)
    {
        var a1 = World.GetOrCreateArchetype(ComponentType<Counter>.Value);
        var a2 = World.GetOrCreateArchetype(ComponentType<Counter>.Value, ComponentType<TagA>.Value);
        World.CreateEntities(a1, n);
        World.CreateEntities(a2, n / 2 + 1);
        var q = World.Query().With<Counter>().Build();
        int chunks = q.CalculateChunkCount();
        int* hits = stackalloc int[chunks];
        int* threads = stackalloc int[chunks];
        int round = 0;
        foreach (int t in ThreadCounts)
        {
            foreach (int min in new[] { 1, 0 })
            {
                round++;
                for (int i = 0; i < chunks; i++) hits[i] = 0;
                q.ScheduleParallel(new VisitChunks { Counter = ComponentType<Counter>.Value, ChunkHits = hits, ThreadOfChunk = threads },
                    new ScheduleOptions { MaxThreads = t, MinItemsPerThread = min, BatchesPerThread = 3 });
                for (int i = 0; i < chunks; i++)
                {
                    Assert.That(hits[i], Is.EqualTo(1));
                    Assert.That(threads[i], Is.InRange(0, EntityCommandBuffer.ThreadSlotCount - 1));
                }
                foreach (var chunk in q.GetChunkIterator())
                {
                    var c = chunk.GetComponents<Counter>(ComponentType<Counter>.Value);
                    for (int i = 0; i < chunk.Count; i++) Assert.That(c[i].Visits, Is.EqualTo(round));
                }
            }
        }
    }

    [Test]
    public void SmallQueriesRunOnTheCallingThread()
    {
        World.CreateEntities(World.GetOrCreateArchetype(ComponentType<Counter>.Value), 10_000);
        var q = World.Query().With<Counter>().Build();
        int chunks = q.CalculateChunkCount();
        Assert.That(chunks, Is.GreaterThan(4));
        int* hits = stackalloc int[chunks];
        int* threads = stackalloc int[chunks];
        // helpers still polling after an earlier parallel call may join small work; let them go to sleep first
        System.Threading.Thread.Sleep(20);
        q.ScheduleParallel(new VisitChunks { Counter = ComponentType<Counter>.Value, ChunkHits = hits, ThreadOfChunk = threads });
        int me = NativeJobs.CurrentThreadIndex;
        for (int i = 0; i < chunks; i++) Assert.That(threads[i], Is.EqualTo(me), "below 2 x MinItemsPerThread no helper is used");
    }

    [Test]
    public void ParallelForEachMatchesSingleThreaded([Values(1, 777, 60_000)] int n)
    {
        var es = MakeMovers(n);
        var q = World.Query().With<Position>().With<Velocity>().Build();
        var serial = new float[es.Length];
        foreach (int t in ThreadCounts)
        {
            World.IncrementVersion();
            uint v = World.GlobalVersion;
            q.ScheduleParallelForEach<Move, Position, Velocity>(new Move { Dt = 2 }, ScheduleOptions.Threads(t, 1));
            foreach (var chunk in q.GetChunkIterator()) Assert.That(chunk.DidChange(ComponentType<Position>.Value, v - 1));
        }
        // the same three passes on the calling thread
        var w2 = NativeWorld.Create();
        try
        {
            var es2 = new Entity[n];
            for (int i = 0; i < n; i++) es2[i] = w2.CreateEntity(new Position(i, 0, 0), new Velocity(1, 0.5f, 2));
            var q2 = w2.Query().With<Position>().With<Velocity>().Build();
            for (int r = 0; r < 3; r++) { var job = new Move { Dt = 2 }; q2.ForEach<Move, Position, Velocity>(ref job); }
            for (int i = 0; i < n; i++)
            {
                var a = World.GetComponent<Position>(es[i]);
                var b = w2.GetComponent<Position>(es2[i]);
                Assert.That(a.X == b.X && a.Y == b.Y && a.Z == b.Z, $"entity {i}");
            }
        }
        finally { w2.Dispose(); }

        // with entity: each entity adds its own index exactly once per pass
        var before = es.Select(e => World.GetComponent<Position>(e).X).ToArray();
        q.ScheduleParallelForEachWithEntity<MoveWithEntity, Position, Velocity>(new MoveWithEntity(), ScheduleOptions.Threads(4, 1));
        for (int i = 0; i < n; i++) Assert.That(World.GetComponent<Position>(es[i]).X, Is.EqualTo(before[i] + es[i].Index));
    }

    [Test]
    public void ParallelForEachSkipsArchetypesWithoutTheColumns()
    {
        World.CreateEntities(World.GetOrCreateArchetype(ComponentType<Counter>.Value), 3000);
        World.CreateEntities(World.GetOrCreateArchetype(ComponentType<Counter>.Value, ComponentType<Position>.Value,
            ComponentType<Velocity>.Value, ComponentType<Health>.Value), 3000);
        var counters = World.Query().With<Counter>().Build();
        counters.ScheduleParallelForEach<Count1, Counter>(new Count1(), ScheduleOptions.Threads(4, 1));
        var all = World.Query().WithAny<Counter>().Build(); // matches both, but only one has all four columns
        all.ScheduleParallelForEachWithEntity<Four, Position, Velocity, Health, Counter>(new Four(), ScheduleOptions.Threads(3, 1));
        int ones = 0, twos = 0;
        foreach (var chunk in counters.GetChunkIterator())
        {
            var c = chunk.GetComponents<Counter>(ComponentType<Counter>.Value);
            for (int i = 0; i < chunk.Count; i++) { if (c[i].Visits == 1) ones++; else if (c[i].Visits == 2) twos++; }
        }
        Assert.That(ones, Is.EqualTo(3000));
        Assert.That(twos, Is.EqualTo(3000));
    }

    [Test]
    public void ParallelForCoversEveryIndexOnce([Values(0, 1, 63, 100_000)] int n)
    {
        var hits = new int[Math.Max(1, n)];
        fixed (int* h = hits)
        {
            foreach (int t in ThreadCounts)
            {
                var job = new Indices { Hits = h };
                NativeJobs.ParallelFor(ref job, n, ScheduleOptions.Threads(t, 1));
            }
        }
        for (int i = 0; i < n; i++) Assert.That(hits[i], Is.EqualTo(3));
    }

    [Test]
    public void PartitionedRunsCoverEveryIndexOnce([Values(2, 5, 17, 10_007)] int n, [Values(1, 3, 64)] int batches)
    {
        // more threads than units, uneven partitions, batches that straddle partition ends
        var hits = new int[n];
        fixed (int* h = hits)
        {
            for (int pass = 0; pass < 4; pass++)
            {
                var job = new Indices { Hits = h };
                NativeJobs.ParallelFor(ref job, n, new ScheduleOptions { MaxThreads = 64, MinItemsPerThread = 1, BatchesPerThread = batches });
            }
        }
        for (int i = 0; i < n; i++) Assert.That(hits[i], Is.EqualTo(4));
    }

    [Test]
    public void ExceptionsAreWrappedOnEveryPath()
    {
        var inline = new ThrowAt { At = 5 };
        var ex1 = Assert.Throws<AggregateException>(() => NativeJobs.ParallelFor(ref inline, 10)); // runs inline
        Assert.That(ex1!.InnerException!.Message, Is.EqualTo("boom 5"));
        var split = new ThrowAt { At = 99_999 };
        var ex2 = Assert.Throws<AggregateException>(() => NativeJobs.ParallelFor(ref split, 100_000, ScheduleOptions.Threads(4, 1)));
        Assert.That(ex2!.InnerException!.Message, Is.EqualTo("boom 99999"));
        var ok = new ThrowAt { At = -1 };
        NativeJobs.ParallelFor(ref ok, 100_000, ScheduleOptions.Threads(4, 1)); // runner reusable
    }

    [Test]
    public void NestedParallelCallsDoNotDeadlock()
    {
        World.CreateEntities(World.GetOrCreateArchetype(ComponentType<Counter>.Value), 50_000);
        var q = World.Query().With<Counter>().Build();
        int chunks = q.CalculateChunkCount();
        int total = 0;
        q.ScheduleParallel(new Nested { Inner = q, Counter = ComponentType<Counter>.Value, Total = &total }, ScheduleOptions.Threads(4, 1));
        Assert.That(total, Is.EqualTo(50_000 * chunks));
    }

    [Test]
    public void ThreadIndicesAreUniquePerRunningThread()
    {
        var map = new int[EntityCommandBuffer.ThreadSlotCount];
        int conflicts = 0;
        fixed (int* m = map)
        {
            var job = new RecordThreads { ManagedThreadOfIndex = m, Conflicts = &conflicts };
            // concurrent callers too: each uses its own thread's index
            Parallel.For(0, 4, _ => { var j = job; NativeJobs.ParallelFor(ref j, 4000, ScheduleOptions.Threads(4, 1)); });
        }
        Assert.That(conflicts, Is.EqualTo(0));
    }

    [Test]
    public void ConcurrentSchedulesOfOneJobTypeOnSeparateWorlds()
    {
        var errors = new ConcurrentBag<Exception>();
        Parallel.For(0, 6, t =>
        {
            var w = NativeWorld.Create();
            try
            {
                for (int i = 0; i < 30_000; i++) w.CreateEntity(new Position(i, 0, 0), new Velocity(1, 1, 1));
                var q = w.Query().With<Position>().With<Velocity>().Build();
                for (int r = 0; r < 10; r++)
                    q.ScheduleParallelForEach<Move, Position, Velocity>(new Move { Dt = 1 }, ScheduleOptions.Threads(4, 1));
                foreach (var chunk in q.GetChunkIterator())
                {
                    var p = chunk.GetComponents<Position>(ComponentType<Position>.Value);
                    for (int i = 0; i < chunk.Count; i++) if (p[i].Y != 10) errors.Add(new Exception("wrong value " + p[i].Y));
                }
            }
            catch (Exception ex) { errors.Add(ex); }
            finally { w.Dispose(); }
        });
        Assert.That(errors, Is.Empty);
    }

    [Test]
    public void PlanSplitsByWork()
    {
        Platform.RequireThreads();
        var o = default(ScheduleOptions);
        Assert.That(o.Plan(1000, 10, out int b1), Is.EqualTo(1));
        Assert.That(b1, Is.EqualTo(10));
        var four = ScheduleOptions.Threads(4);
        Assert.That(four.Plan(1_000_000, 2000, out int b2), Is.EqualTo(4));
        Assert.That(b2, Is.EqualTo((2000 + 31) / 32));
        Assert.That(four.Plan(3 * ScheduleOptions.DefaultMinItemsPerThread, 100, out _), Is.EqualTo(3));
        Assert.That(ScheduleOptions.Threads(4, 1).Plan(5, 3, out int b3), Is.EqualTo(3), "never more threads than units");
        Assert.That(b3, Is.EqualTo(1));
    }
}
