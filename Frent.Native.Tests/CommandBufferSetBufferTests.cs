namespace Frent.Native.Tests;

public unsafe class CommandBufferSetBufferTests : WorldTest
{
    private static int[] Values(DynamicBuffer<Elem> b)
    {
        var r = new int[b.Length];
        for (int i = 0; i < r.Length; i++) r[i] = b[i].V;
        return r;
    }

    private Entity WithBuffer(params int[] values)
    {
        Entity e = World.CreateEntity(new Health(1));
        var b = World.AddBuffer<Elem>(e);
        foreach (int v in values) b.Add(new Elem(v));
        return e;
    }

    [Test]
    public void Clear_and_set_in_place()
    {
        Entity a = WithBuffer(1, 2, 3);
        Entity b = WithBuffer(4, 5);
        var ecb = World.CreateCommandBuffer();
        ecb.ClearBuffer<Elem>(a);
        ecb.AppendToBuffer(a, new Elem(9));
        ecb.SetBuffer<Elem>(b, new[] { new Elem(7), new Elem(8), new Elem(9), new Elem(10), new Elem(11), new Elem(12) }); // past inline capacity 4
        ecb.Playback(ref World);
        Assert.That(Values(World.GetBuffer<Elem>(a)), Is.EqualTo(new[] { 9 }));
        Assert.That(Values(World.GetBuffer<Elem>(b)), Is.EqualTo(new[] { 7, 8, 9, 10, 11, 12 }));
        ecb.Dispose();
    }

    [Test]
    public void Set_on_new_and_moving_entities()
    {
        Entity moving = WithBuffer(1, 2);
        var ecb = World.CreateCommandBuffer();
        Entity created = ecb.CreateEntity(World.GetOrCreateArchetype(ComponentType<Health>.Value));
        ecb.AddBuffer<Elem>(created);
        ecb.SetBuffer<Elem>(created, new[] { new Elem(3), new Elem(4) });
        ecb.AddComponent(moving, new Position());        // archetype move in the same group
        ecb.SetBuffer<Elem>(moving, new[] { new Elem(5) });
        ecb.AppendToBuffer(moving, new Elem(6));
        ecb.Playback(ref World);
        Assert.That(Values(World.GetBuffer<Elem>(moving)), Is.EqualTo(new[] { 5, 6 }));
        var all = World.Query().With<Elem>().Without<Position>().Build();
        int seen = 0;
        foreach (var chunk in all.GetChunkIterator())
            for (int i = 0; i < chunk.Count; i++)
            {
                seen++;
                Assert.That(Values(World.GetBuffer<Elem>(chunk.Entities[i])), Is.EqualTo(new[] { 3, 4 }));
            }
        Assert.That(seen, Is.EqualTo(1));
        ecb.Dispose();
    }

    [Test]
    public void Clear_then_remove_and_set_empty()
    {
        Entity a = WithBuffer(1, 2, 3);
        Entity b = WithBuffer(1);
        var ecb = World.CreateCommandBuffer();
        ecb.SetBuffer<Elem>(a, ReadOnlySpan<Elem>.Empty);
        ecb.ClearBuffer<Elem>(b);
        ecb.RemoveComponent<Elem>(b);
        ecb.Playback(ref World);
        Assert.That(World.GetBuffer<Elem>(a).Length, Is.EqualTo(0));
        Assert.That(World.HasBuffer<Elem>(b), Is.False);
        Assert.Throws<ArgumentException>(() => ecb.ClearBuffer<Health>(a));
        ecb.Dispose();
    }

    [Test]
    public void Parallel_writer_sets_buffers()
    {
        const int N = 2000;
        var es = new Entity[N];
        for (int i = 0; i < N; i++) es[i] = WithBuffer(-1, -2, -3);
        var ecb = World.CreateCommandBuffer();
        var writer = ecb.AsParallelWriter();
        System.Threading.Tasks.Parallel.For(0, N, i =>
        {
            Span<Elem> v = stackalloc Elem[i % 7];
            for (int k = 0; k < v.Length; k++) v[k] = new Elem(i * 10 + k);
            if (i % 2 == 0) writer.SetBuffer<Elem>(i, es[i], v);
            else writer.ClearBuffer(i, es[i], ComponentType<Elem>.Value);
        });
        ecb.Playback(ref World);
        for (int i = 0; i < N; i++)
        {
            int[] got = Values(World.GetBuffer<Elem>(es[i]));
            int[] want = i % 2 == 0 ? Enumerable.Range(0, i % 7).Select(k => i * 10 + k).ToArray() : Array.Empty<int>();
            Assert.That(got, Is.EqualTo(want), $"entity {i}");
        }
        ecb.Dispose();
    }
}
