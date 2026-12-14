namespace Frent.Native.Tests;

public unsafe class EntityTests : WorldTest
{
    [Test]
    public void EntityIs8Bytes() => Assert.That(sizeof(Entity), Is.EqualTo(8));

    [Test]
    public void CreateAndDestroy()
    {
        var e = World.CreateEntity(new Position(1, 2, 3));
        Assert.That(World.Exists(e));
        Assert.That(World.EntityCount, Is.EqualTo(1));
        Assert.That(World.GetComponent<Position>(e).Y, Is.EqualTo(2));
        World.DestroyEntity(e);
        Assert.That(World.Exists(e), Is.False);
        Assert.That(World.EntityCount, Is.EqualTo(0));
        Assert.Throws<InvalidOperationException>(() => World.DestroyEntity(e));
        Assert.Throws<InvalidOperationException>(() => World.GetComponent<Position>(e));
    }

    [Test]
    public void NullNeverExists()
    {
        Assert.That(World.Exists(Entity.Null), Is.False);
        var e = World.CreateEntity(new Health(1));
        Assert.That(e.Version, Is.Not.EqualTo(0));
        Assert.That(World.Exists(Entity.Null), Is.False);
        Assert.That(World.Exists(new Entity(-5, 1)), Is.False);
        Assert.That(World.Exists(new Entity(1_000_000, 1)), Is.False);
    }

    [Test]
    public void SlotReuseBumpsVersion()
    {
        var a = World.CreateEntity(new Health(1));
        World.DestroyEntity(a);
        var b = World.CreateEntity(new Health(2));
        Assert.That(b.Index, Is.EqualTo(a.Index));
        Assert.That(b.Version, Is.EqualTo(a.Version + 1));
        Assert.That(World.Exists(a), Is.False);
        Assert.That(World.Exists(b), Is.True);
        Assert.That(World.GetComponent<Health>(b).Value, Is.EqualTo(2));
        Assert.That(World.HasComponent<Health>(a), Is.False);
    }

    [Test]
    public void ManyReusesKeepDistinctVersions()
    {
        var seen = new HashSet<Entity>();
        for (int i = 0; i < 1000; i++)
        {
            var e = World.CreateEntity(new Health(i));
            Assert.That(seen.Add(e), Is.True);
            World.DestroyEntity(e);
        }
        Assert.That(World.EntityCount, Is.EqualTo(0));
    }

    [Test]
    public void CreateWithUpToFourComponents()
    {
        var e1 = World.CreateEntity(new Health(1));
        var e2 = World.CreateEntity(new Health(2), new Position(1, 1, 1));
        var e3 = World.CreateEntity(new Health(3), new Position(2, 2, 2), new Velocity(3, 3, 3));
        var e4 = World.CreateEntity(new Health(4), new Position(3, 3, 3), new Velocity(4, 4, 4), new LongComp { L = 99 });
        Assert.That(World.GetComponent<Health>(e1).Value, Is.EqualTo(1));
        Assert.That(World.GetComponent<Position>(e2).X, Is.EqualTo(1));
        Assert.That(World.GetComponent<Velocity>(e3).Z, Is.EqualTo(3));
        Assert.That(World.GetComponent<LongComp>(e4).L, Is.EqualTo(99));
        Assert.That(World.GetArchetype(e4).ComponentCount, Is.EqualTo(4));
        // order of generic arguments does not matter
        var e5 = World.CreateEntity(new Velocity(5, 5, 5), new Position(6, 6, 6), new Health(5));
        Assert.That(World.GetArchetype(e5), Is.EqualTo(World.GetArchetype(e3)));
        Assert.That(World.GetComponent<Position>(e5).X, Is.EqualTo(6));
    }

    [Test]
    public void DuplicateGenericTypesThrow()
    {
        Assert.Throws<ArgumentException>(() => World.CreateEntity(new Health(1), new Health(2)));
    }

    [Test]
    public void CreateFromArchetypeIsZeroed()
    {
        var arch = World.GetOrCreateArchetype(ComponentType<Position>.Value, ComponentType<Health>.Value);
        // dirty a chunk, destroy everything, then create again in the pooled chunk
        for (int i = 0; i < 100; i++) World.CreateEntity(new Position(9, 9, 9), new Health(9));
        World.DestroyEntities(World.Query().With<Position>().Build());
        var e = World.CreateEntity(arch);
        Assert.That(World.GetComponent<Position>(e).X, Is.EqualTo(0));
        Assert.That(World.GetComponent<Health>(e).Value, Is.EqualTo(0));
    }

    [Test]
    public void EmptyEntity()
    {
        var e = World.CreateEntity();
        Assert.That(World.Exists(e));
        Assert.That(World.GetArchetype(e), Is.EqualTo(World.EmptyArchetype));
        World.AddComponent(e, new Health(3));
        Assert.That(World.GetComponent<Health>(e).Value, Is.EqualTo(3));
        World.RemoveComponent<Health>(e);
        Assert.That(World.GetArchetype(e).ComponentCount, Is.EqualTo(0));
        World.DestroyEntity(e);
    }

    [Test]
    public void BulkCreateAndDestroy()
    {
        var arch = World.GetOrCreateArchetype(ComponentType<Position>.Value, ComponentType<Velocity>.Value);
        const int N = 10_000;
        var handles = new Entity[N];
        World.CreateEntities(arch, handles);
        Assert.That(World.EntityCount, Is.EqualTo(N));
        Assert.That(arch.EntityCount, Is.EqualTo(N));
        Assert.That(arch.ChunkCount, Is.EqualTo((N + arch.ChunkCapacity - 1) / arch.ChunkCapacity));
        Assert.That(handles.Distinct().Count(), Is.EqualTo(N));
        foreach (var h in handles)
        {
            Assert.That(World.Exists(h));
            Assert.That(World.GetComponent<Position>(h).X, Is.EqualTo(0));
        }

        for (int i = 0; i < N; i += 2) World.DestroyEntity(handles[i]);
        Assert.That(World.EntityCount, Is.EqualTo(N / 2));

        // bulk create reuses freed slots, then grows
        var more = new Entity[N];
        World.CreateEntities(arch, more);
        Assert.That(World.EntityCount, Is.EqualTo(N + N / 2));
        Assert.That(more.Take(N / 2).All(e => e.Version == 2), Is.True);
        Assert.That(more.Skip(N / 2).All(e => e.Version == 1), Is.True);
        foreach (var h in more) Assert.That(World.Exists(h));

        World.CreateEntities(arch, 77);
        Assert.That(World.EntityCount, Is.EqualTo(N + N / 2 + 77));

        World.DestroyEntities(World.Query().With<Position>().Build());
        Assert.That(World.EntityCount, Is.EqualTo(0));
        Assert.That(arch.ChunkCount, Is.EqualTo(0));
        foreach (var h in more) Assert.That(World.Exists(h), Is.False);
    }

    [Test]
    public void BulkCreateNullOutput()
    {
        var arch = World.GetOrCreateArchetype(ComponentType<Health>.Value);
        World.CreateEntities(arch, (Entity*)null, 1234);
        Assert.That(World.EntityCount, Is.EqualTo(1234));
        int seen = 0;
        foreach (var chunk in World.Query().With<Health>().Build().GetChunkIterator())
        {
            for (int i = 0; i < chunk.Count; i++) Assert.That(World.Exists(chunk.Entities[i]));
            seen += chunk.Count;
        }
        Assert.That(seen, Is.EqualTo(1234));
    }
}
