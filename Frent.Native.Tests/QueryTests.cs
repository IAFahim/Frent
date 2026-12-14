namespace Frent.Native.Tests;

public unsafe class QueryTests : WorldTest
{
    private void Populate()
    {
        World.CreateEntity(new Position());                                  // P
        World.CreateEntity(new Position(), new Velocity());                  // PV
        World.CreateEntity(new Position(), new Velocity(), new TagA());      // PVA
        World.CreateEntity(new Position(), new TagB());                      // PB
        World.CreateEntity(new Health(1));                                   // H
        World.CreateEntity(new Health(1), new TagA(), new TagB());           // HAB
    }

    [Test]
    public void AllNoneAny()
    {
        Populate();
        Assert.That(World.Query().With<Position>().Build().CalculateEntityCount(), Is.EqualTo(4));
        Assert.That(World.Query().With<Position>().With<Velocity>().Build().CalculateEntityCount(), Is.EqualTo(2));
        Assert.That(World.Query().With<Position>().Without<TagA>().Build().CalculateEntityCount(), Is.EqualTo(3));
        Assert.That(World.Query().WithAny<TagA>().WithAny<TagB>().Build().CalculateEntityCount(), Is.EqualTo(3));
        Assert.That(World.Query().With<Position>().WithAny<TagA>().WithAny<TagB>().Build().CalculateEntityCount(), Is.EqualTo(2));
        Assert.That(World.Query().Without<Position>().Build().CalculateEntityCount(), Is.EqualTo(2));
        Assert.That(World.Query().Build().CalculateEntityCount(), Is.EqualTo(6), "empty desc matches everything");
        Assert.That(World.Query().With<TagA>().With<TagB>().Build().CalculateEntityCount(), Is.EqualTo(1));
        Assert.That(World.Query().With<Position>().Without<TagA>().Without<TagB>().Without<Velocity>().Build().CalculateEntityCount(), Is.EqualTo(1));
    }

    [Test]
    public void QueryPicksUpArchetypesCreatedLater()
    {
        var q = World.Query().With<Health>().Build();
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(0));
        World.CreateEntity(new Health(1));
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(1));
        var e = World.CreateEntity(new Health(1), new Position());
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(2));
        World.AddComponent(e, new Mat4()); // new archetype through an add edge
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(2));
        Assert.That(q.CalculateArchetypeCount(), Is.EqualTo(3));
        int visited = 0;
        foreach (var chunk in q.GetChunkIterator()) visited += chunk.Count;
        Assert.That(visited, Is.EqualTo(2));
    }

    [Test]
    public void IdenticalQueriesAreShared()
    {
        var a = World.Query().With<Position>().Without<TagA>().Build();
        var b = World.Query().Without<TagA>().With<Position>().With<Position>().Build();
        Assert.That(a._query == b._query);
        var c = World.Query().With<Position>().Build();
        Assert.That(a._query != c._query);
    }

    [Test]
    public void ChunkCountsAndIterator()
    {
        var arch = World.GetOrCreateArchetype(ComponentType<Position>.Value);
        World.CreateEntities(arch, arch.ChunkCapacity * 2 + 3);
        var q = World.Query().With<Position>().Build();
        Assert.That(q.CalculateChunkCount(), Is.EqualTo(3));
        int idx = 0, total = 0;
        var it = q.GetChunkIterator();
        while (it.MoveNext())
        {
            Assert.That(it.ChunkIndexInQuery, Is.EqualTo(idx++));
            total += it.Current.Count;
        }
        Assert.That(total, Is.EqualTo(arch.ChunkCapacity * 2 + 3));
        Assert.That(q.UpdateChunkCache(), Is.EqualTo(3));
        Assert.That(q.GetChunk(2).Count, Is.EqualTo(3));
    }

    [Test]
    public void QueryDescLimits()
    {
        var d = new QueryDesc();
        Assert.Throws<ArgumentException>(() => d.AddAll(default));
        for (int i = 0; i < QueryDesc.MaxTypes; i++) d.AddAll(ComponentType<Position>.Value);
        Assert.Throws<InvalidOperationException>(() => d.AddAll(ComponentType<Position>.Value));
        var q = World.CreateQuery(d);
        Assert.That(q.Desc.AllCount, Is.EqualTo(1), "normalized");
    }

    [Test]
    public void DestroyByQueryOnlyHitsMatches()
    {
        Populate();
        World.DestroyEntities(World.Query().With<TagA>().Build());
        Assert.That(World.EntityCount, Is.EqualTo(4));
        Assert.That(World.Query().With<TagA>().Build().CalculateEntityCount(), Is.EqualTo(0));
        Assert.That(World.Query().With<TagB>().Build().CalculateEntityCount(), Is.EqualTo(1));
        // slots are reusable after a bulk destroy
        for (int i = 0; i < 10; i++) World.CreateEntity(new TagA());
        Assert.That(World.EntityCount, Is.EqualTo(14));
    }
}
