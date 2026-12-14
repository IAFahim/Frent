namespace Frent.Native.Tests;

public unsafe class StorageTests : WorldTest
{
    [Test]
    public void ChunkCapacityFitsIn16K()
    {
        var a = World.GetOrCreateArchetype(ComponentType<Position>.Value, ComponentType<Velocity>.Value);
        // 24 B payload + 4 B entity index per row; 40 B header + 64 B change versions, rounded up to 112
        Assert.That(a.ChunkCapacity, Is.InRange(560, 581));
        var tags = World.GetOrCreateArchetype(ComponentType<TagA>.Value);
        Assert.That(ComponentType<TagA>.Value.Size, Is.EqualTo(0));
        Assert.That(tags.ChunkCapacity, Is.InRange(4000, 4095)); // rows must stay below 4096 (12-bit row in a location)
        var big = World.GetOrCreateArchetype(ComponentType<Mat4>.Value, ComponentType<Odd100>.Value);
        Assert.That(big.ChunkCapacity, Is.GreaterThan(80));
    }

    [Test]
    public void ColumnsAreAligned()
    {
        var a = World.GetOrCreateArchetype(ComponentType<ByteComp>.Value, ComponentType<DoubleComp>.Value, ComponentType<Mat4>.Value, ComponentType<Odd100>.Value);
        var e = World.CreateEntity(a);
        var chunk = a.GetChunk(0);
        Assert.That((nint)chunk.GetComponents<DoubleComp>(ComponentType<DoubleComp>.Value) % 16, Is.EqualTo((nint)0));
        Assert.That((nint)chunk.GetComponents<Mat4>(ComponentType<Mat4>.Value) % 16, Is.EqualTo((nint)0));
        Assert.That((nint)chunk.GetComponents<ByteComp>(ComponentType<ByteComp>.Value) % 16, Is.EqualTo((nint)0));
        Assert.That((nint)chunk.Entities.Indices % 16, Is.EqualTo((nint)0));
        Assert.That(World.Exists(e));
    }

    [Test]
    public void ValuesSurviveSwapBackAcrossChunks()
    {
        const int N = 5000; // ~10 chunks
        var es = new List<Entity>();
        for (int i = 0; i < N; i++) es.Add(World.CreateEntity(new Position(i, -i, i * 2), new Health(i)));
        var arch = World.GetArchetype(es[0]);
        Assert.That(arch.ChunkCount, Is.GreaterThan(5));

        var rng = new Random(1);
        var alive = new Dictionary<Entity, int>();
        for (int i = 0; i < N; i++) alive[es[i]] = i;
        // destroy in random order, including entities in the first chunk (filled from the last chunk)
        foreach (var e in es.OrderBy(_ => rng.Next()).Take(N * 3 / 4))
        {
            World.DestroyEntity(e);
            alive.Remove(e);
        }
        foreach (var (e, i) in alive)
        {
            Assert.That(World.GetComponent<Position>(e).X, Is.EqualTo((float)i));
            Assert.That(World.GetComponent<Position>(e).Y, Is.EqualTo((float)-i));
            Assert.That(World.GetComponent<Health>(e).Value, Is.EqualTo(i));
        }
        // all chunks but the last are full
        for (int c = 0; c < arch.ChunkCount - 1; c++)
            Assert.That(arch.GetChunk(c).Count, Is.EqualTo(arch.ChunkCapacity));
        Assert.That(arch.EntityCount, Is.EqualTo(alive.Count));
        Assert.That(arch.ChunkCount, Is.EqualTo((alive.Count + arch.ChunkCapacity - 1) / arch.ChunkCapacity));
        // entity column matches record
        for (int c = 0; c < arch.ChunkCount; c++)
        {
            var ch = arch.GetChunk(c);
            var hp = ch.GetComponents<Health>(ComponentType<Health>.Value);
            for (int i = 0; i < ch.Count; i++)
                Assert.That(alive[ch.Entities[i]], Is.EqualTo(hp[i].Value));
        }
    }

    [Test]
    public void EmptyChunksArePooledAndReused()
    {
        var arch = World.GetOrCreateArchetype(ComponentType<Position>.Value);
        World.CreateEntities(arch, arch.ChunkCapacity * 3);
        int total = World.TotalChunkCount;
        Assert.That(World.FreeChunkCount, Is.EqualTo(0));
        World.DestroyEntities(World.Query().With<Position>().Build());
        Assert.That(World.FreeChunkCount, Is.EqualTo(3));
        var other = World.GetOrCreateArchetype(ComponentType<Health>.Value, ComponentType<Velocity>.Value);
        World.CreateEntities(other, 10);
        Assert.That(World.TotalChunkCount, Is.EqualTo(total), "pooled chunk reused by another archetype");
        Assert.That(World.FreeChunkCount, Is.EqualTo(2));
        World.TrimFreeChunks();
        // the first slab (4 chunks) still holds the live chunk of `other`, so its 2 free chunks stay pooled
        Assert.That(World.FreeChunkCount, Is.EqualTo(2));
        World.CreateEntities(arch, 5);
        Assert.That(World.GetArchetype(0).IsValid);
    }

    [Test]
    public void TrimReleasesWholeSlabsAndRecyclesChunkIds()
    {
        var arch = World.GetOrCreateArchetype(ComponentType<Position>.Value);
        var keep = World.CreateEntity(new Health(7));            // lives in the first slab
        World.CreateEntities(arch, arch.ChunkCapacity * 300);   // several slabs, up to 2 MiB each
        int total = World.TotalChunkCount;
        Assert.That(total, Is.EqualTo(301));
        long liveBefore = NativeAllocator.DefaultLiveBytes;
        World.DestroyEntities(World.Query().With<Position>().Build());
        Assert.That(World.FreeChunkCount, Is.EqualTo(300));
        World.TrimFreeChunks();
        Assert.That(World.FreeChunkCount, Is.EqualTo(3), "only the first slab (shared with the live chunk) stays");
        Assert.That(World.TotalChunkCount, Is.EqualTo(4));
        Assert.That(NativeAllocator.DefaultLiveBytes, Is.LessThan(liveBefore - 4_000_000));
        // creating again recycles chunk ids and data stays correct
        var es = new Entity[arch.ChunkCapacity * 20];
        World.CreateEntities(arch, es);
        foreach (var e in es) World.GetComponent<Position>(e).X = e.Index;
        foreach (var e in es) Assert.That(World.GetComponent<Position>(e).X, Is.EqualTo((float)e.Index));
        Assert.That(World.GetComponent<Health>(keep).Value, Is.EqualTo(7));
        Assert.That(World.TotalChunkCount, Is.EqualTo(21));
    }

    [Test]
    public void AddRemoveMovesDataWithManyComponents()
    {
        var e = World.CreateEntity(new C0 { V = 10 }, new C1 { V = 11 }, new C2 { V = 12 }, new C3 { V = 13 });
        var other = World.CreateEntity(new C0 { V = 20 }, new C1 { V = 21 }, new C2 { V = 22 }, new C3 { V = 23 });
        World.AddComponent(e, new C4 { V = 14.5 });
        World.AddComponent(e, new C5 { A = 1, B = 2, C = 3 });
        World.AddComponent(e, new C6 { V = 16 });
        World.AddComponent(e, new C7 { V = 17.25f });
        World.AddComponent<TagA>(e);
        Assert.That(World.GetArchetype(e).ComponentCount, Is.EqualTo(9));
        Assert.That(World.GetComponent<C0>(e).V, Is.EqualTo(10));
        Assert.That(World.GetComponent<C1>(e).V, Is.EqualTo(11));
        Assert.That(World.GetComponent<C2>(e).V, Is.EqualTo(12));
        Assert.That(World.GetComponent<C3>(e).V, Is.EqualTo(13));
        Assert.That(World.GetComponent<C4>(e).V, Is.EqualTo(14.5));
        Assert.That(World.GetComponent<C5>(e).C, Is.EqualTo(3));
        Assert.That(World.GetComponent<C6>(e).V, Is.EqualTo(16));
        Assert.That(World.GetComponent<C7>(e).V, Is.EqualTo(17.25f));
        Assert.That(World.HasComponent<TagA>(e));

        World.RemoveComponent<C2>(e);
        World.RemoveComponent<C0>(e);
        World.RemoveComponent<TagA>(e);
        World.RemoveComponent<TagB>(e); // absent: no-op
        Assert.That(World.HasComponent<C2>(e), Is.False);
        Assert.That(World.HasComponent<C0>(e), Is.False);
        Assert.That(World.HasComponent<TagA>(e), Is.False);
        Assert.That(World.GetComponent<C1>(e).V, Is.EqualTo(11));
        Assert.That(World.GetComponent<C3>(e).V, Is.EqualTo(13));
        Assert.That(World.GetComponent<C5>(e).B, Is.EqualTo(2));
        Assert.That(World.GetComponent<C7>(e).V, Is.EqualTo(17.25f));

        // the other entity in the source archetype was untouched
        Assert.That(World.GetComponent<C0>(other).V, Is.EqualTo(20));
        Assert.That(World.GetComponent<C3>(other).V, Is.EqualTo(23));
    }

    [Test]
    public void AddExistingSetsValue()
    {
        var e = World.CreateEntity(new Health(1));
        var arch = World.GetArchetype(e);
        World.AddComponent(e, new Health(5));
        Assert.That(World.GetArchetype(e), Is.EqualTo(arch));
        Assert.That(World.GetComponent<Health>(e).Value, Is.EqualTo(5));
    }

    [Test]
    public void AddRemoveEdgesAreCached()
    {
        var e = World.CreateEntity(new Position(1, 2, 3));
        World.AddComponent(e, new Velocity(1, 1, 1));
        int archetypes = World.ArchetypeCount;
        for (int i = 0; i < 100; i++)
        {
            World.RemoveComponent<Velocity>(e);
            World.AddComponent(e, new Velocity(i, i, i));
        }
        Assert.That(World.ArchetypeCount, Is.EqualTo(archetypes));
        Assert.That(World.GetComponent<Velocity>(e).X, Is.EqualTo(99));
        Assert.That(World.GetComponent<Position>(e).Z, Is.EqualTo(3));
    }

    [Test]
    public void AddRemoveAcrossChunkBoundaries()
    {
        const int N = 3000;
        var es = new Entity[N];
        for (int i = 0; i < N; i++) es[i] = World.CreateEntity(new Position(i, 0, 0), new Velocity(0, i, 0));
        for (int i = 0; i < N; i += 3) World.AddComponent(es[i], new Health(i));
        for (int i = 0; i < N; i += 6) World.RemoveComponent<Velocity>(es[i]);
        for (int i = 0; i < N; i++)
        {
            Assert.That(World.GetComponent<Position>(es[i]).X, Is.EqualTo((float)i));
            Assert.That(World.HasComponent<Health>(es[i]), Is.EqualTo(i % 3 == 0));
            Assert.That(World.HasComponent<Velocity>(es[i]), Is.EqualTo(i % 6 != 0));
            if (i % 3 == 0) Assert.That(World.GetComponent<Health>(es[i]).Value, Is.EqualTo(i));
            if (i % 6 != 0) Assert.That(World.GetComponent<Velocity>(es[i]).Y, Is.EqualTo((float)i));
        }
    }

    [Test]
    public void TagsTakeNoSpaceButFormArchetypes()
    {
        var a = World.CreateEntity(new Health(1));
        var b = World.CreateEntity(new Health(2));
        World.AddComponent<TagA>(b);
        Assert.That(World.GetArchetype(a), Is.Not.EqualTo(World.GetArchetype(b)));
        var plain = World.GetArchetype(a);
        var tagged = World.GetArchetype(b);
        Assert.That(tagged.ChunkCapacity, Is.EqualTo(plain.ChunkCapacity).Within(1));
        Assert.That(World.HasComponent<TagA>(b));
        Assert.That(World.HasComponent<TagA>(a), Is.False);
        var tagOnly = World.CreateEntity(new TagA(), new TagB());
        Assert.That(World.GetArchetype(tagOnly).ComponentCount, Is.EqualTo(2));
        Assert.That(World.HasComponent<TagB>(tagOnly));
    }

    [Test]
    public void SetComponentAndTryGet()
    {
        var e = World.CreateEntity(new Health(1));
        World.SetComponent(e, new Health(7));
        Assert.That(World.TryGetComponent<Health>(e, out var h) && h.Value == 7);
        Assert.That(World.TryGetComponent<Position>(e, out _), Is.False);
        Assert.Throws<InvalidOperationException>(() => World.SetComponent(e, new Position()));
        Assert.Throws<InvalidOperationException>(() => World.GetComponent<Position>(e));
        World.GetComponent<Health>(e).Value = 9;
        Assert.That(World.GetComponent<Health>(e).Value, Is.EqualTo(9));
    }

    [Test]
    public void UntypedApi()
    {
        var hp = ComponentType<Health>.Value;
        var e = World.CreateEntity();
        int v = 42;
        World.AddComponent(e, hp, &v);
        Assert.That(World.HasComponent(e, hp));
        Assert.That(*(int*)World.GetComponentPtr(e, hp), Is.EqualTo(42));
        World.RemoveComponent(e, hp);
        Assert.That(World.GetComponentPtr(e, hp) == null);
    }

    [Test]
    public void ComponentTypeRegistration()
    {
        var p = ComponentType<Position>.Value;
        Assert.That(p.TypeIndex, Is.GreaterThan(0));
        Assert.That(p.Size, Is.EqualTo(12));
        Assert.That(p.Alignment, Is.EqualTo(4));
        Assert.That(ComponentType<DoubleComp>.Value.Alignment, Is.EqualTo(8));
        Assert.That(ComponentType<TagA>.Value.IsTag);
        Assert.That(ComponentType.FromType(typeof(Position)), Is.EqualTo(p));
        Assert.Throws<ArgumentException>(() => ComponentType.FromType(typeof(string)));
        Assert.Throws<ArgumentException>(() => ComponentType.FromType(typeof(ManagedStruct)));
    }

    [Test]
    public void ConcurrentRegistrationIsConsistent()
    {
        if (!System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported)
            Assert.Ignore("FromType of a type never used as ComponentType<T> needs runtime generics, which ahead-of-time runtimes lack.");
        var results = new ComponentType[8][];
        Parallel.For(0, 8, i =>
        {
            results[i] = new[]
            {
                ComponentType.FromType(typeof(Conc1)), ComponentType.FromType(typeof(Conc2)), ComponentType.FromType(typeof(Conc3)),
            };
        });
        for (int i = 1; i < 8; i++)
            Assert.That(results[i], Is.EqualTo(results[0]));
        Assert.That(results[0].Select(r => r.TypeIndex).Distinct().Count(), Is.EqualTo(3));
        Assert.That(ComponentType<Conc2>.Value, Is.EqualTo(results[0][1]));
    }

    public struct ManagedStruct { public string S; }
    public struct Conc1 { public int A; }
    public struct Conc2 { public int A; }
    public struct Conc3 { public int A; }

    [Test]
    public void GetOrCreateArchetypeIsOrderIndependent()
    {
        var a = World.GetOrCreateArchetype(ComponentType<Position>.Value, ComponentType<Health>.Value, ComponentType<TagA>.Value);
        var b = World.GetOrCreateArchetype(ComponentType<TagA>.Value, ComponentType<Position>.Value, ComponentType<Health>.Value);
        Assert.That(a, Is.EqualTo(b));
        Assert.Throws<ArgumentException>(() => World.GetOrCreateArchetype(ComponentType<Position>.Value, ComponentType<Position>.Value));
        Assert.That(a.Has(ComponentType<TagA>.Value));
        Assert.That(a.Has(ComponentType<Velocity>.Value), Is.False);
        Assert.That(a.GetComponentType(0).TypeIndex, Is.LessThan(a.GetComponentType(1).TypeIndex));
    }

    [Test]
    public void TwoWorldsAreIndependent()
    {
        var other = NativeWorld.Create();
        try
        {
            var e1 = World.CreateEntity(new Position(1, 0, 0), new Velocity());
            var e2 = other.CreateEntity(new Velocity(), new Position(2, 0, 0));
            Assert.That(World.GetComponent<Position>(e1).X, Is.EqualTo(1));
            Assert.That(other.GetComponent<Position>(e2).X, Is.EqualTo(2));
        }
        finally { other.Dispose(); }
    }
}
