namespace Frent.Native.Tests;

public struct TeamShared : ISharedComponentData { public int Id; public TeamShared(int id) => Id = id; }

public unsafe class TypedQueryTests : WorldTest
{
    struct Move : IForEach<Position, Velocity>
    {
        public void Execute(ref Position p, ref Velocity v) { p.X += v.X; p.Y += v.Y; }
    }

    struct Tag : IForEachWithEntity<Health>
    {
        public void Execute(Entity e, ref Health h) => h.Value = e.Index;
    }

    struct Count : IForEach<Health> { public int N; public void Execute(ref Health h) => N++; }

    [Test]
    public void ForEach_infers_the_job_type()
    {
        for (int i = 0; i < 100; i++) World.CreateEntity(new Position(i, 0, 0), new Velocity(1, 2, 0));
        World.CreateEntity(new Position(-1, 0, 0)); // no Velocity: not matched

        NativeQuery<Position, Velocity> q = World.Query<Position, Velocity>().Build();
        var job = new Move();
        q.ForEach(ref job);
        q.ForEach(new Move());

        float sum = 0;
        foreach (var (p, v) in q.Chunks)
            for (int i = 0; i < p.Length; i++) sum += p[i].Y;
        Assert.That(sum, Is.EqualTo(100 * 4f));
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(100));
    }

    [Test]
    public void Builder_filters_apply()
    {
        for (int i = 0; i < 10; i++)
        {
            Entity e = World.CreateEntity(new Position(), new Velocity(1, 0, 0));
            if (i % 2 == 0) World.AddComponent<TagA>(e);
        }
        var q = World.Query<Position, Velocity>().Without<TagA>().Build();
        q.ForEach(new Move());
        int moved = 0, total = 0;
        foreach (var run in World.Query<Position>().Build().Chunks)
            foreach (ref Position p in run.Span1) { total++; if (p.X == 1) moved++; }
        Assert.That((moved, total), Is.EqualTo((5, 10)));
    }

    [Test]
    public void Chunks_skip_disabled_rows_and_give_entities()
    {
        var entities = new Entity[300];
        for (int i = 0; i < entities.Length; i++)
        {
            entities[i] = World.CreateEntity(new Health(0), new EnA(i));
            if (i % 3 == 1) World.SetComponentEnabled<EnA>(entities[i], false);
        }
        var q = World.Query<EnA, Health>().Build();
        int visited = 0, runs = 0;
        foreach (var run in q.Chunks)
        {
            runs++;
            Span<EnA> en = run.Span1;
            Span<Health> h = run.Span2;
            Assert.That(en.Length, Is.EqualTo(h.Length));
            for (int i = 0; i < run.Length; i++)
            {
                Entity e = run.EntityAt(i);
                Assert.That(en[i].V, Is.EqualTo(Array.IndexOf(entities, e)));
                Assert.That(en[i].V % 3, Is.Not.EqualTo(1));
                h[i].Value = 7;
                visited++;
            }
        }
        Assert.That(visited, Is.EqualTo(200));
        Assert.That(runs, Is.GreaterThan(1));
        for (int i = 0; i < entities.Length; i++)
            Assert.That(World.GetComponent<Health>(entities[i]).Value, Is.EqualTo(i % 3 == 1 ? 0 : 7));
    }

    [Test]
    public void Chunks_respect_the_change_filter_and_mark_changes()
    {
        Entity a = World.CreateEntity(new Position(), new Velocity());
        World.AddComponent<TagA>(a); // separate archetype, separate chunk
        World.CreateEntity(new Position(), new Velocity());

        var changed = World.Query<Position>().WithChangeFilter<Velocity>().Build();
        World.IncrementVersion();
        uint since = World.GlobalVersion;
        World.IncrementVersion();
        World.SetComponent(a, new Velocity(1, 0, 0));

        int n = 0;
        foreach (var run in changed.WithChangeVersion(since).Chunks) n += run.Length;
        Assert.That(n, Is.EqualTo(1));

        // writing through Chunks marks the Position column of every visited chunk
        World.IncrementVersion();
        uint before = World.GlobalVersion;
        World.IncrementVersion();
        foreach (var run in World.Query<Position>().Build().Chunks) run.Span1[0].X = 3;
        var posChanged = World.Query<Position>().WithChangeFilter<Position>().Build().WithChangeVersion(before);
        Assert.That(posChanged.CalculateEntityCount(), Is.EqualTo(2));
    }

    [Test]
    public void Entity_jobs_and_parallel_paths_work()
    {
        var es = new Entity[5000];
        for (int i = 0; i < es.Length; i++) es[i] = World.CreateEntity(new Health(-1));
        var q = World.Query<Health>().Build();
        q.ScheduleParallelForEachWithEntity(new Tag());
        for (int i = 0; i < es.Length; i++) Assert.That(World.GetComponent<Health>(es[i]).Value, Is.EqualTo(es[i].Index));

        JobHandle h = q.ScheduleForEachWithEntity(new Tag());
        h.Complete();
        var count = new Count();
        q.ForEach(ref count);
        Assert.That(count.N, Is.EqualTo(5000));
        World.CompleteAllJobs();
    }

    [Test]
    public void Shared_filter_and_conversion()
    {
        for (int i = 0; i < 20; i++)
        {
            Entity e = World.CreateEntity(new Health(i));
            World.AddSharedComponent(e, new TeamShared(i % 2));
        }
        var q = World.Query<Health>().WithSharedComponent<TeamShared>().Build();
        var team1 = q.WithSharedComponentFilter(new TeamShared(1));
        var count = new Count();
        team1.ForEach(ref count);
        Assert.That(count.N, Is.EqualTo(10));
        count = default;
        team1.WithoutFilter().ForEach(ref count);
        Assert.That(count.N, Is.EqualTo(20));

        NativeQuery untyped = q;
        var again = new NativeQuery<Health>(untyped);
        Assert.That(again, Is.EqualTo(q));
        Assert.Throws<ArgumentException>(() => new NativeQuery<Position>(untyped));
    }

    [Test]
    public void Chunks_reject_tags_and_buffers()
    {
        World.CreateEntity(new Health(1));
        var e = World.CreateEntity(new Health(2));
        World.AddComponent<TagA>(e);
        Assert.Throws<InvalidOperationException>(() => { foreach (var _ in World.Query<TagA>().Build().Chunks) { } });
    }

    [Test]
    public void Empty_query_enumerates_nothing()
    {
        int n = 0;
        foreach (var run in World.Query<Position, Velocity, Health, Counter>().Build().Chunks) n += run.Length;
        Assert.That(n, Is.EqualTo(0));
    }
}
