using System.Collections.Concurrent;

namespace Frent.Native.Tests;

public unsafe class IterationTests : WorldTest
{
    struct Move : IForEach<Position, Velocity>
    {
        public void Execute(ref Position p, ref Velocity v) { p.X += v.X; p.Y += v.Y; p.Z += v.Z; }
    }

    struct Visit : IForEach<Counter> { public void Execute(ref Counter c) => c.Visits++; }

    struct Sum : IForEach<Health> { public long Total; public void Execute(ref Health h) => Total += h.Value; }

    struct Sum4 : IForEach<C0, C1, C2, C3>
    {
        public long Total;
        public void Execute(ref C0 a, ref C1 b, ref C2 c, ref C3 d) => Total += a.V + b.V + c.V + d.V;
    }

    struct EntityCheck : IForEachWithEntity<Health>
    {
        public int Bad, Count;
        public void Execute(Entity e, ref Health h) { Count++; if (h.Value != e.Index) Bad++; }
    }

    struct EntityCheck3 : IForEachWithEntity<Health, Position, Velocity>
    {
        public int Count;
        public void Execute(Entity e, ref Health h, ref Position p, ref Velocity v) { Count++; p.X = e.Index; }
    }

    struct ChunkVisit : IChunkJob
    {
        public ComponentType Counter;
        public int Chunks, Entities;
        public void Execute(in ChunkView chunk, int index)
        {
            Chunks++;
            Entities += chunk.Count;
            var c = chunk.GetComponents<Counter>(Counter);
            for (int i = 0; i < chunk.Count; i++) c[i].Visits++;
        }
    }

    struct ParallelVisit : IChunkJob
    {
        public ComponentType Counter;
        public int* ChunkHits;
        public void Execute(in ChunkView chunk, int index)
        {
            Interlocked.Increment(ref ChunkHits[index]);
            var c = chunk.GetComponents<Counter>(Counter);
            for (int i = 0; i < chunk.Count; i++) Interlocked.Increment(ref c[i].Visits);
        }
    }

    struct ParallelMove : IChunkJob
    {
        public ComponentType Pos, Vel;
        public void Execute(in ChunkView chunk, int index)
        {
            var p = chunk.GetComponents<Position>(Pos);
            var v = chunk.GetComponents<Velocity>(Vel);
            for (int i = 0; i < chunk.Count; i++) { p[i].X += v[i].X; p[i].Y += v[i].Y; p[i].Z += v[i].Z; }
        }
    }

    struct Throwing : IChunkJob
    {
        public void Execute(in ChunkView chunk, int index) { if (index == 3) throw new InvalidOperationException("boom"); }
    }

    [Test]
    public void ForEachUpdatesEveryEntity()
    {
        var es = new Entity[2000];
        for (int i = 0; i < es.Length; i++) es[i] = World.CreateEntity(new Position(i, 0, 0), new Velocity(1, 2, 3));
        World.CreateEntity(new Position(-1, 0, 0)); // not matched (no velocity)
        var q = World.Query().With<Position>().With<Velocity>().Build();
        var job = new Move();
        q.ForEach<Move, Position, Velocity>(ref job);
        q.ForEach<Move, Position, Velocity>(ref job);
        for (int i = 0; i < es.Length; i++)
        {
            ref var p = ref World.GetComponent<Position>(es[i]);
            Assert.That(p.X, Is.EqualTo(i + 2f));
            Assert.That(p.Y, Is.EqualTo(4f));
            Assert.That(p.Z, Is.EqualTo(6f));
        }
    }

    [Test]
    public void ForEachVisitsEachEntityOnceAcrossArchetypes()
    {
        for (int i = 0; i < 1500; i++) World.CreateEntity(new Counter());
        for (int i = 0; i < 700; i++) World.CreateEntity(new Counter(), new TagA());
        for (int i = 0; i < 900; i++) World.CreateEntity(new Counter(), new Position(), new Health(i));
        var q = World.Query().With<Counter>().Build();
        var job = new Visit();
        q.ForEach<Visit, Counter>(ref job);
        int count = 0;
        foreach (var chunk in q.GetChunkIterator())
        {
            var c = chunk.GetComponents<Counter>(ComponentType<Counter>.Value);
            for (int i = 0; i < chunk.Count; i++) { Assert.That(c[i].Visits, Is.EqualTo(1)); count++; }
        }
        Assert.That(count, Is.EqualTo(3100));
    }

    [Test]
    public void ForEachJobStateIsReturnedByRef()
    {
        for (int i = 1; i <= 100; i++) World.CreateEntity(new Health(i));
        var job = new Sum();
        World.Query().With<Health>().Build().ForEach<Sum, Health>(ref job);
        Assert.That(job.Total, Is.EqualTo(5050));
    }

    [Test]
    public void ForEachSkipsArchetypesMissingATypeAndRejectsTags()
    {
        for (int i = 0; i < 10; i++) World.CreateEntity(new Health(1), new Position());
        for (int i = 0; i < 10; i++) World.CreateEntity(new Health(1));
        var job = new Sum();
        // query only requires Health; ForEach<Health> sees all 20
        World.Query().With<Health>().Build().ForEach<Sum, Health>(ref job);
        Assert.That(job.Total, Is.EqualTo(20));
        var check = new EntityCheck3();
        World.Query().With<Health>().Build().ForEachWithEntity<EntityCheck3, Health, Position, Velocity>(ref check);
        Assert.That(check.Count, Is.EqualTo(0));
        Assert.Throws<InvalidOperationException>(() =>
        {
            var j = new TagJob();
            World.Query().Build().ForEach<TagJob, TagA>(ref j);
        });
    }

    struct TagJob : IForEach<TagA> { public void Execute(ref TagA t) { } }

    [Test]
    public void ForEachFourComponents()
    {
        for (int i = 0; i < 1000; i++) World.CreateEntity(new C0 { V = 1 }, new C1 { V = 2 }, new C2 { V = 3 }, new C3 { V = 4 });
        var job = new Sum4();
        World.Query().With<C0>().Build().ForEach<Sum4, C0, C1, C2, C3>(ref job);
        Assert.That(job.Total, Is.EqualTo(10_000));
    }

    [Test]
    public void ForEachWithEntityPassesTheRightEntity()
    {
        for (int i = 0; i < 1200; i++)
        {
            var e = World.CreateEntity(new Health(0));
            World.GetComponent<Health>(e).Value = e.Index;
        }
        var job = new EntityCheck();
        World.Query().With<Health>().Build().ForEachWithEntity<EntityCheck, Health>(ref job);
        Assert.That(job.Count, Is.EqualTo(1200));
        Assert.That(job.Bad, Is.EqualTo(0));
    }

    [Test]
    public void RunChunksVisitsEveryChunkOnce()
    {
        var arch = World.GetOrCreateArchetype(ComponentType<Counter>.Value, ComponentType<Position>.Value);
        World.CreateEntities(arch, 5000);
        World.CreateEntities(World.GetOrCreateArchetype(ComponentType<Counter>.Value), 3000);
        var q = World.Query().With<Counter>().Build();
        var job = new ChunkVisit { Counter = ComponentType<Counter>.Value };
        q.RunChunks(ref job);
        Assert.That(job.Entities, Is.EqualTo(8000));
        Assert.That(job.Chunks, Is.EqualTo(q.CalculateChunkCount()));
    }

    [Test]
    public void ScheduleParallelVisitsEachEntityExactlyOnce([Values(1, 10, 100_000)] int n)
    {
        var a1 = World.GetOrCreateArchetype(ComponentType<Counter>.Value, ComponentType<Position>.Value);
        var a2 = World.GetOrCreateArchetype(ComponentType<Counter>.Value, ComponentType<TagA>.Value);
        World.CreateEntities(a1, n);
        World.CreateEntities(a2, n / 2 + 1);
        var q = World.Query().With<Counter>().Build();
        int chunks = q.CalculateChunkCount();
        int* hits = stackalloc int[chunks];
        for (int round = 1; round <= 3; round++)
        {
            for (int i = 0; i < chunks; i++) hits[i] = 0;
            q.ScheduleParallel(new ParallelVisit { Counter = ComponentType<Counter>.Value, ChunkHits = hits });
            for (int i = 0; i < chunks; i++) Assert.That(hits[i], Is.EqualTo(1));
            int total = 0;
            foreach (var chunk in q.GetChunkIterator())
            {
                var c = chunk.GetComponents<Counter>(ComponentType<Counter>.Value);
                for (int i = 0; i < chunk.Count; i++) { Assert.That(c[i].Visits, Is.EqualTo(round)); total++; }
            }
            Assert.That(total, Is.EqualTo(n + n / 2 + 1));
        }
    }

    [Test]
    public void ScheduleParallelMatchesSingleThreaded()
    {
        var es = new Entity[50_000];
        for (int i = 0; i < es.Length; i++) es[i] = World.CreateEntity(new Position(i, 0, 0), new Velocity(1, 0.5f, 2));
        var q = World.Query().With<Position>().With<Velocity>().Build();
        var job = new ParallelMove { Pos = ComponentType<Position>.Value, Vel = ComponentType<Velocity>.Value };
        q.ScheduleParallel(job);
        q.RunChunks(ref job);
        for (int i = 0; i < es.Length; i++)
        {
            var p = World.GetComponent<Position>(es[i]);
            Assert.That(p.X, Is.EqualTo(i + 2f));
            Assert.That(p.Y, Is.EqualTo(1f));
            Assert.That(p.Z, Is.EqualTo(4f));
        }
    }

    [Test]
    public void ScheduleParallelPropagatesExceptions()
    {
        var arch = World.GetOrCreateArchetype(ComponentType<Position>.Value);
        World.CreateEntities(arch, arch.ChunkCapacity * 10);
        var q = World.Query().With<Position>().Build();
        var ex = Assert.Throws<AggregateException>(() => q.ScheduleParallel(new Throwing()));
        Assert.That(ex!.InnerException!.Message, Is.EqualTo("boom"));
        // runner is reusable afterwards
        q.ScheduleParallel(new ParallelMove { Pos = ComponentType<Position>.Value, Vel = ComponentType<Position>.Value });
    }

    [Test]
    public void ScheduleParallelOnEmptyQuery()
    {
        World.Query().With<Mat4>().Build().ScheduleParallel(new Throwing());
    }

    [Test]
    public void ScheduleParallelFromManyCallersConcurrently()
    {
        // separate worlds driven from separate threads share the pooled runner type
        var errors = new ConcurrentBag<Exception>();
        Parallel.For(0, 4, t =>
        {
            var w = NativeWorld.Create();
            try
            {
                var arch = w.GetOrCreateArchetype(ComponentType<Counter>.Value);
                w.CreateEntities(arch, 20_000);
                var q = w.Query().With<Counter>().Build();
                int chunks = q.CalculateChunkCount();
                var hits = new int[chunks];
                fixed (int* h = hits)
                {
                    for (int r = 0; r < 20; r++)
                        q.ScheduleParallel(new ParallelVisit { Counter = ComponentType<Counter>.Value, ChunkHits = h });
                }
                if (hits.Any(x => x != 20)) errors.Add(new Exception("chunk visited wrong number of times"));
            }
            catch (Exception ex) { errors.Add(ex); }
            finally { w.Dispose(); }
        });
        Assert.That(errors, Is.Empty);
    }
}
