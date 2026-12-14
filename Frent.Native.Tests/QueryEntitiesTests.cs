namespace Frent.Native.Tests;

public unsafe class QueryEntitiesTests : WorldTest
{
    private Entity[] Make(int n)
    {
        var es = new Entity[n];
        for (int i = 0; i < n; i++)
        {
            es[i] = i % 2 == 0 ? World.CreateEntity(new Health(i), new EnA(i)) : World.CreateEntity(new Health(i), new EnA(i), new Position());
            if (i % 3 == 1) World.SetComponentEnabled<EnA>(es[i], false);
        }
        return es;
    }

    private static int[] Sorted(IEnumerable<Entity> es) => es.Select(e => e.Index).OrderBy(x => x).ToArray();

    [Test]
    public void Entities_and_copy_follow_enabled_filters()
    {
        Entity[] es = Make(1500);
        var q = World.Query().With<EnA>().With<Health>().Build();
        var want = Sorted(es.Where((_, i) => i % 3 != 1));
        var got = new List<Entity>();
        foreach (Entity e in q.Entities) got.Add(e);
        Assert.That(Sorted(got), Is.EqualTo(want));

        var buf = new Entity[q.CalculateEntityCount()];
        Assert.That(q.CopyEntitiesTo(buf), Is.EqualTo(want.Length));
        Assert.That(Sorted(buf), Is.EqualTo(want));
        Assert.Throws<ArgumentException>(() => q.CopyEntitiesTo(new Entity[want.Length - 1]));

        var typed = World.Query<Health>().Without<Position>().Build();
        int n = 0;
        foreach (Entity e in typed.Query.Entities) { Assert.That(World.HasComponent<Position>(e), Is.False); n++; }
        Assert.That(n, Is.EqualTo(750));
        foreach (Entity _ in World.Query().With<TagA>().Build().Entities) Assert.Fail();
    }

    [Test]
    public void Entities_follow_the_change_filter()
    {
        Make(10);
        uint before = World.GlobalVersion;
        World.IncrementVersion();
        Entity touched = World.CreateEntity(new Health(99), new Velocity());
        var q = World.Query().With<Health>().WithChangeFilter<Health>().Build().WithChangeVersion(before);
        Assert.That(q.Entities.GetEnumerator().MoveNext(), Is.True);
        var got = new List<Entity>();
        foreach (Entity e in q.Entities) got.Add(e);
        Assert.That(got, Has.Member(touched));
        Assert.That(got.Count, Is.EqualTo(1)); // only the new chunk passes
    }

    [Test]
    public void Command_buffer_query_commands()
    {
        Entity[] es = Make(900);
        var q = World.Query().With<EnA>().With<Health>().Build();
        var ecb = World.CreateCommandBuffer();
        ecb.AddComponent(q, new Counter { Visits = 7 });
        ecb.AddComponent<TagA>(q);
        ecb.SetComponent(q, new Health(-1));
        ecb.RemoveComponent<Position>(q);
        Entity extra = es[1]; // disabled, not matched by the query
        ecb.SetComponent(extra, new Health(5));
        ecb.Playback(ref World);
        for (int i = 0; i < es.Length; i++)
        {
            bool matched = i % 3 != 1;
            Assert.That(World.HasComponent<Counter>(es[i]), Is.EqualTo(matched), $"{i}");
            Assert.That(World.HasComponent<TagA>(es[i]), Is.EqualTo(matched));
            if (matched)
            {
                Assert.That(World.GetComponent<Counter>(es[i]).Visits, Is.EqualTo(7));
                Assert.That(World.GetComponent<Health>(es[i]).Value, Is.EqualTo(-1));
                Assert.That(World.HasComponent<Position>(es[i]), Is.False);
            }
            else Assert.That(World.HasComponent<Position>(es[i]), Is.EqualTo(i % 2 == 1));
        }
        Assert.That(World.GetComponent<Health>(extra).Value, Is.EqualTo(5));

        ecb.SetComponentEnabled<EnA>(World.Query().With<TagA>().Build(), false);
        ecb.Playback(ref World);
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(0));

        ecb.DestroyEntity(World.Query().With<Counter>().Build());
        ecb.Playback(ref World);
        Assert.That(World.Query().With<Health>().Build().CalculateEntityCount(), Is.EqualTo(300));
        Assert.Throws<ArgumentException>(() => ecb.DestroyEntity(default(NativeQuery)));
        ecb.Dispose();
    }

    [Test]
    public void Get_component_for_write_marks_the_chunk_changed()
    {
        Entity e = World.CreateEntity(new Health(1), new Position());
        uint before = World.GlobalVersion;
        World.IncrementVersion();
        var q = World.Query().With<Health>().WithChangeFilter<Health>().Build().WithChangeVersion(before);
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(0));
        _ = World.GetComponent<Health>(e).Value;
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(0));
        World.GetComponentForWrite<Health>(e).Value = 5;
        Assert.That(World.GetComponent<Health>(e).Value, Is.EqualTo(5));
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(1));
        Assert.Throws<InvalidOperationException>(() => World.GetComponentForWrite<Velocity>(e));
    }
}
