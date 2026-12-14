namespace Frent.Native.Tests;

public class WideForEachTests : WorldTest
{
    struct Sum6 : IForEach<C0, C1, C2, C3, C4, C5>
    {
        public void Execute(ref C0 a, ref C1 b, ref C2 c, ref C3 d, ref C4 e, ref C5 f)
        {
            f.A = a.V + b.V + (int)c.V + d.V + (int)e.V;
            f.B++;
        }
    }

    struct Sum5E : IForEachWithEntity<C0, C1, C2, C3, C4>
    {
        public void Execute(Entity en, ref C0 a, ref C1 b, ref C2 c, ref C3 d, ref C4 e) => a.V = en.Index + b.V;
    }

    private Entity[] Make(int n)
    {
        var es = new Entity[n];
        for (int i = 0; i < n; i++)
        {
            es[i] = World.CreateEntity(new C0 { V = 1 }, new C1 { V = 2 }, new C2 { V = 3 }, new C3 { V = 4 });
            World.AddComponent(es[i], new C4 { V = 5 });
            World.AddComponent(es[i], new C5());
            if (i % 2 == 0) World.AddComponent(es[i], new TagA());
        }
        return es;
    }

    [Test]
    public void Six_component_jobs_on_every_path()
    {
        Entity[] es = Make(20_000);
        var q = World.Query().With<C0>().With<C1>().With<C2>().With<C3>().With<C4>().With<C5>().Build();
        var s6 = new Sum6(); q.ForEach<Sum6, C0, C1, C2, C3, C4, C5>(ref s6);
        q.ScheduleParallelForEach<Sum6, C0, C1, C2, C3, C4, C5>(new Sum6());
        q.ScheduleForEach<Sum6, C0, C1, C2, C3, C4, C5>(new Sum6()).Complete();
        var typed = World.Query<C0, C1, C2, C3, C4, C5>().With<TagA>().Build();
        typed.ForEach(new Sum6());
        foreach (Entity e in es)
        {
            C5 f = World.GetComponent<C5>(e);
            Assert.That(f.A, Is.EqualTo(15));
            Assert.That(f.B, Is.EqualTo(World.HasComponent<TagA>(e) ? 4 : 3));
        }

        var s5 = new Sum5E(); q.ForEachWithEntity<Sum5E, C0, C1, C2, C3, C4>(ref s5);
        foreach (Entity e in es) Assert.That(World.GetComponent<C0>(e).V, Is.EqualTo(e.Index + 2));
        q.ScheduleParallelForEachWithEntity<Sum5E, C0, C1, C2, C3, C4>(new Sum5E());
        q.ScheduleForEachWithEntity<Sum5E, C0, C1, C2, C3, C4>(new Sum5E()).Complete();
        foreach (Entity e in es) Assert.That(World.GetComponent<C0>(e).V, Is.EqualTo(e.Index + 2));
    }

    [Test]
    public void Six_type_chunks_and_read_only()
    {
        Make(3000);
        var typed = World.Query<C0, C1, C2, C3, C4, C5>().ReadOnly<C2>().ReadOnly<C5>().Build();
        int rows = 0;
        foreach (var run in typed.Chunks)
        {
            Assert.That(run.Span6.Length, Is.EqualTo(run.Length));
            for (int i = 0; i < run.Length; i++) { run.Span1[i].V = 7; rows++; }
        }
        Assert.That(rows, Is.EqualTo(3000));
        Assert.Throws<ArgumentException>(() => World.Query<C0, C1, C2, C3, C4, C5>().ReadOnly<TagA>());
    }
}
