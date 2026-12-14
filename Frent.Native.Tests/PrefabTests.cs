namespace Frent.Native.Tests;

/// <summary>An entity reference inside a plain component (registered with EntityReferences.Register).</summary>
public struct PfParent { public Entity Value; public int Depth; }
/// <summary>Two references, one nested, found by reflection.</summary>
public struct PfLinks { public int Pad; public Entity First; public PfInner Inner; }
public struct PfInner { public short S; public Entity Second; }
/// <summary>Never registered: its entity field is copied as is.</summary>
public struct PfUnregistered { public Entity Value; }
/// <summary>Buffer element that holds an entity: remapped without registration.</summary>
[InternalBufferCapacity(2)] public struct PfChild : IBufferElementData { public Entity Value; public PfChild(Entity e) => Value = e; }

public unsafe class PrefabTests : WorldTest
{
    [OneTimeSetUp]
    public void Register()
    {
        EntityReferences.Register<PfParent>();
        EntityReferences.Register<PfLinks>();
    }

    private Entity MakePrefab()
    {
        Entity p = World.CreateEntity(new Position(1, 2, 3), new Velocity(4, 5, 6), new Rotation { W = 7 });
        World.AddComponent<Prefab>(p);
        return p;
    }

    [Test]
    public void QueriesLeavePrefabsOut()
    {
        Entity p = MakePrefab();
        World.CreateEntity(new Position(9, 9, 9));
        Assert.That(World.Query().With<Position>().Build().CalculateEntityCount(), Is.EqualTo(1));
        Assert.That(World.Query().With<Position>().WithOptions(QueryOptions.IncludePrefab).Build().CalculateEntityCount(), Is.EqualTo(2));
        Assert.That(World.Query().With<Position>().With<Prefab>().Build().GetSingletonEntity(), Is.EqualTo(p), "naming Prefab includes prefabs");
        Assert.That(World.Query().With<Position>().WithAny<Prefab>().WithAny<Velocity>().Build().CalculateEntityCount(), Is.EqualTo(1));
        Assert.That(World.Query().With<Position>().Without<Prefab>().Build().CalculateEntityCount(), Is.EqualTo(1));
        Assert.That(World.HasComponent<Prefab>(p), Is.True);
    }

    [Test]
    public void InstantiateCopiesComponentsWithoutPrefabTag()
    {
        Entity p = MakePrefab();
        Entity c = World.Instantiate(p);
        Assert.That(c, Is.Not.EqualTo(p));
        Assert.That(World.HasComponent<Prefab>(c), Is.False);
        Assert.That(World.GetComponent<Position>(c).Z, Is.EqualTo(3));
        Assert.That(World.GetComponent<Velocity>(c).Y, Is.EqualTo(5));
        Assert.That(World.GetComponent<Rotation>(c).W, Is.EqualTo(7));
        Assert.That(World.Query().With<Position>().Build().CalculateEntityCount(), Is.EqualTo(1));
        World.GetComponent<Position>(c).X = 100;
        Assert.That(World.GetComponent<Position>(p).X, Is.EqualTo(1), "the copy owns its data");

        // a plain entity (no Prefab tag) is copied into its own archetype
        Entity d = World.Instantiate(c);
        Assert.That(World.GetArchetype(d), Is.EqualTo(World.GetArchetype(c)));
        Assert.That(World.GetComponent<Position>(d).X, Is.EqualTo(100));
        Assert.That(World.EntityCount, Is.EqualTo(3));
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(577)]
    [TestCase(5000)]
    public void BatchInstantiateFillsChunks(int count)
    {
        Entity p = MakePrefab();
        World.Instantiate(p, 3); // a partial chunk to start from
        var copies = new Entity[count];
        World.Instantiate(p, copies);
        Assert.That(copies.Distinct().Count(), Is.EqualTo(count));
        foreach (Entity c in copies)
        {
            Assert.That(World.Exists(c), Is.True);
            Assert.That(World.GetComponent<Position>(c).Y, Is.EqualTo(2));
            Assert.That(World.GetComponent<Velocity>(c).Z, Is.EqualTo(6));
            Assert.That(World.GetComponent<Rotation>(c).W, Is.EqualTo(7));
        }
        Assert.That(World.Query().With<Position>().With<Velocity>().Build().CalculateEntityCount(), Is.EqualTo(count + 3));
        Assert.That(World.EntityCount, Is.EqualTo(count + 4));
        // reused slots after destroys
        foreach (Entity c in copies.Take(count / 2)) World.DestroyEntity(c);
        World.Instantiate(p, copies.AsSpan(0, count / 2));
        Assert.That(World.Query().With<Position>().Build().CalculateEntityCount(), Is.EqualTo(count + 3));
        Assert.That(() => World.Instantiate(p, -1), Throws.InstanceOf<ArgumentOutOfRangeException>());
    }

    [Test]
    public void InstantiateKeepsEnabledBits()
    {
        Entity p = World.CreateEntity(new EnA(5), new EnB { V = 6 }, new Health(1));
        World.AddComponent<EnTag>(p);
        World.AddComponent<Prefab>(p);
        World.SetComponentEnabled<EnA>(p, false);
        World.SetComponentEnabled<EnTag>(p, false);
        Entity single = World.Instantiate(p);
        Assert.That(World.IsComponentEnabled<EnA>(single), Is.False);
        Assert.That(World.IsComponentEnabled<EnB>(single), Is.True);
        Assert.That(World.IsComponentEnabled<EnTag>(single), Is.False);
        var copies = new Entity[1000];
        World.Instantiate(p, copies);
        foreach (Entity c in copies)
        {
            Assert.That(World.IsComponentEnabled<EnA>(c), Is.False);
            Assert.That(World.IsComponentEnabled<EnB>(c), Is.True);
            Assert.That(World.IsComponentEnabled<EnTag>(c), Is.False);
        }
        Assert.That(World.Query().With<EnA>().Build().CalculateEntityCount(), Is.EqualTo(0));
        Assert.That(World.Query().WithDisabled<EnA>().Build().CalculateEntityCount(), Is.EqualTo(1001), "disabled counts kept in step");
        Assert.That(World.Query().With<EnB>().Build().CalculateEntityCount(), Is.EqualTo(1001));
        World.SetComponentEnabled<EnA>(copies[17], true);
        Assert.That(World.Query().With<EnA>().Build().CalculateEntityCount(), Is.EqualTo(1));
    }

    [Test]
    public void InstantiateDeepCopiesBuffers()
    {
        Entity p = World.CreateEntity(new Health(3));
        var inline = World.AddBuffer<Elem>(p);
        inline.Add(new Elem(1));
        inline.Add(new Elem(2));
        var heap = World.AddBuffer<HeapElem>(p);
        for (int i = 0; i < 20; i++) heap.Add(new HeapElem { V = i });
        var big = World.AddBuffer<BigElem>(p); // spilled, but short enough to fit inline in the copy
        for (int i = 0; i < 9; i++) big.Add(new BigElem { A = i });
        big.RemoveRange(2, 7);
        Assert.That(World.GetBuffer<BigElem>(p).IsInline, Is.False);
        World.AddComponent<Prefab>(p);

        Entity c = World.Instantiate(p);
        var copies = new Entity[300];
        World.Instantiate(p, copies);
        foreach (Entity e in copies.Append(c))
        {
            var b = World.GetBuffer<Elem>(e);
            Assert.That(b.Length, Is.EqualTo(2));
            Assert.That(b[1].V, Is.EqualTo(2));
            var h = World.GetBuffer<HeapElem>(e);
            Assert.That(h.Length, Is.EqualTo(20));
            Assert.That(h[19].V, Is.EqualTo(19));
            Assert.That(h.AsPointer() != World.GetBuffer<HeapElem>(p).AsPointer(), "own heap block");
            var g = World.GetBuffer<BigElem>(e);
            Assert.That(g.Length, Is.EqualTo(2));
            Assert.That(g.IsInline, Is.True, "a short spilled buffer comes back inline in the copy");
            Assert.That(g[1].A, Is.EqualTo(1));
        }
        World.GetBuffer<HeapElem>(c)[0] = new HeapElem { V = -1 };
        World.GetBuffer<HeapElem>(c).Add(new HeapElem { V = 99 });
        Assert.That(World.GetBuffer<HeapElem>(p)[0].V, Is.EqualTo(0));
        Assert.That(World.GetBuffer<HeapElem>(p).Length, Is.EqualTo(20));
        Assert.That(World.GetBuffer<HeapElem>(copies[5])[0].V, Is.EqualTo(0));
        foreach (Entity e in copies.Take(100)) World.DestroyEntity(e);
        World.DestroyEntity(p);
        Assert.That(World.GetBuffer<HeapElem>(copies[200])[19].V, Is.EqualTo(19), "copies outlive the prefab");
        // the leak check in TearDown covers the copied heap blocks
    }

    [Test]
    public void SelfReferencesPointAtTheCopy()
    {
        Entity outside = World.CreateEntity(new Health(0));
        Entity p = World.CreateEntity(new Health(1));
        World.AddComponent(p, new PfParent { Value = p, Depth = 2 });
        World.AddComponent(p, new PfUnregistered { Value = p });
        World.AddBuffer<PfChild>(p).Add(new PfChild(outside));
        World.GetBuffer<PfChild>(p).Add(new PfChild(p));
        World.AddComponent<Prefab>(p);

        Entity c = World.Instantiate(p);
        Assert.That(World.GetComponent<PfParent>(c).Value, Is.EqualTo(c));
        Assert.That(World.GetComponent<PfParent>(c).Depth, Is.EqualTo(2));
        Assert.That(World.GetComponent<PfUnregistered>(c).Value, Is.EqualTo(p), "unregistered components are not remapped");
        Assert.That(World.GetBuffer<PfChild>(c)[0].Value, Is.EqualTo(outside), "references outside the group stay");
        Assert.That(World.GetBuffer<PfChild>(c)[1].Value, Is.EqualTo(c));

        var copies = new Entity[700];
        World.Instantiate(p, copies);
        foreach (Entity e in copies)
        {
            Assert.That(World.GetComponent<PfParent>(e).Value, Is.EqualTo(e));
            Assert.That(World.GetBuffer<PfChild>(e)[1].Value, Is.EqualTo(e));
        }
        World.Instantiate(p, 50); // discarded handles still remap through a temporary list
        Assert.That(World.EntityCount, Is.EqualTo(2 + 1 + 700 + 50));
    }

    [Test]
    public void EntityReferenceRegistration()
    {
        Assert.That(EntityReferences.GetOffsets(ComponentType<PfLinks>.Value), Is.EqualTo(new[] { 4, 16 }));
        Assert.That(EntityReferences.GetOffsets(ComponentType<PfChild>.Value), Is.EqualTo(new[] { 0 }), "buffer elements are discovered");
        Assert.That(EntityReferences.GetOffsets(ComponentType<LinkedEntityGroup>.Value), Is.EqualTo(new[] { 0 }));
        Assert.That(EntityReferences.GetOffsets(ComponentType<PfUnregistered>.Value), Is.Empty);
        Assert.That(() => EntityReferences.Register<Health>(0), Throws.ArgumentException, "an Entity does not fit into 4 bytes");
        Assert.That(() => EntityReferences.Register<PfLinks>(4, 8), Throws.ArgumentException, "overlap");
        Assert.That(() => EntityReferences.Register<PfLinks>(2), Throws.ArgumentException, "unaligned");

        Entity a = World.CreateEntity(new Health(1));
        Entity p = World.CreateEntity(new PfLinks { First = a, Inner = new PfInner { Second = a } });
        World.AddComponent(p, new PfParent { Value = a });
        var group = World.AddBuffer<LinkedEntityGroup>(p);
        group.Add(p);
        group.Add(a);
        Entity c = World.Instantiate(p);
        Entity ca = World.GetBuffer<LinkedEntityGroup>(c)[1].Value;
        Assert.That(ca, Is.Not.EqualTo(a));
        Assert.That(World.GetComponent<PfLinks>(c).First, Is.EqualTo(ca));
        Assert.That(World.GetComponent<PfLinks>(c).Inner.Second, Is.EqualTo(ca));
        Assert.That(World.GetComponent<PfParent>(c).Value, Is.EqualTo(ca));
    }

    /// <summary>A root with a LinkedEntityGroup and <paramref name="children"/> children pointing back at it.</summary>
    private Entity MakeGroupPrefab(int children, Entity outside, out Entity[] members)
    {
        Entity root = World.CreateEntity(new Position(1, 1, 1));
        World.AddComponent<Prefab>(root);
        members = new Entity[children + 1];
        members[0] = root;
        for (int i = 0; i < children; i++)
        {
            Entity ch = World.CreateEntity(new Position(i, 0, 0), new PfParent { Value = root, Depth = i });
            World.AddComponent(ch, new PfUnregistered { Value = outside });
            if (i % 3 == 1) { World.AddComponent<EnA>(ch); World.SetComponentEnabled<EnA>(ch, false); }
            World.AddComponent<Prefab>(ch);
            members[i + 1] = ch;
        }
        var kids = World.AddBuffer<PfChild>(root);
        for (int i = 0; i < children; i++) kids.Add(new PfChild(members[i + 1]));
        kids.Add(new PfChild(outside));
        var group = World.AddBuffer<LinkedEntityGroup>(root);
        foreach (Entity m in members) group.Add(m);
        if (children > 0) group.Add(members[1]); // duplicates are ignored
        return root;
    }

    private void CheckGroupCopy(Entity root, int children, Entity outside, Entity[] sources)
    {
        Assert.That(World.HasComponent<Prefab>(root), Is.False);
        var group = World.GetBuffer<LinkedEntityGroup>(root);
        Assert.That(group.Length, Is.EqualTo(children + 1 + (children > 0 ? 1 : 0)));
        Assert.That(group[0].Value, Is.EqualTo(root));
        var kids = World.GetBuffer<PfChild>(root);
        Assert.That(kids[children].Value, Is.EqualTo(outside));
        for (int i = 0; i < children; i++)
        {
            Entity ch = group[i + 1].Value;
            Assert.That(sources, Does.Not.Contain(ch));
            Assert.That(kids[i].Value, Is.EqualTo(ch));
            Assert.That(World.HasComponent<Prefab>(ch), Is.False);
            Assert.That(World.GetComponent<PfParent>(ch).Value, Is.EqualTo(root));
            Assert.That(World.GetComponent<PfParent>(ch).Depth, Is.EqualTo(i));
            Assert.That(World.GetComponent<PfUnregistered>(ch).Value, Is.EqualTo(outside));
            Assert.That(World.GetComponent<Position>(ch).X, Is.EqualTo(i));
            if (i % 3 == 1) Assert.That(World.IsComponentEnabled<EnA>(ch), Is.False);
        }
    }

    [TestCase(0, 1)]
    [TestCase(3, 1)]
    [TestCase(3, 200)]
    [TestCase(9, 70)]
    [TestCase(40, 5)] // more than 16 members: map lookup
    public void InstantiateLinkedGroup(int children, int count)
    {
        Entity outside = World.CreateEntity(new Health(0));
        Entity prefab = MakeGroupPrefab(children, outside, out Entity[] sources);
        var roots = new Entity[count];
        if (count == 1) roots[0] = World.Instantiate(prefab);
        else World.Instantiate(prefab, roots);
        Assert.That(World.EntityCount, Is.EqualTo(1 + (children + 1) * (count + 1)));
        foreach (Entity r in roots) CheckGroupCopy(r, children, outside, sources);
        Assert.That(World.Query().With<PfParent>().Build().CalculateEntityCount(), Is.EqualTo(children * count));

        // destroying a root destroys its group
        World.DestroyEntity(roots[0]);
        Assert.That(World.EntityCount, Is.EqualTo(1 + (children + 1) * count));
        Assert.That(World.Query().With<PfParent>().Build().CalculateEntityCount(), Is.EqualTo(children * (count - 1)));
        // the prefab group is untouched
        for (int i = 0; i < sources.Length; i++) Assert.That(World.Exists(sources[i]), Is.True);
    }

    [Test]
    public void GroupWithDeadMemberThrows()
    {
        Entity outside = World.CreateEntity(new Health(0));
        Entity prefab = MakeGroupPrefab(2, outside, out Entity[] sources);
        World.DestroyEntity(sources[2]);
        Assert.That(() => World.Instantiate(prefab), Throws.InvalidOperationException);
    }

    [Test]
    public void DestroyGroupsByQueryAndCommandBuffer()
    {
        Entity outside = World.CreateEntity(new Health(0));
        Entity prefab = MakeGroupPrefab(4, outside, out _);
        var roots = new Entity[30];
        World.Instantiate(prefab, roots);
        int before = World.EntityCount;
        // a member of a group that is also listed by another destroyed root, and a member destroyed first
        World.DestroyEntity(World.GetBuffer<LinkedEntityGroup>(roots[3])[2].Value);
        World.DestroyEntity(roots[3]);
        Assert.That(World.EntityCount, Is.EqualTo(before - 5));

        var ecb = World.CreateCommandBuffer();
        ecb.DestroyEntity(roots[4]);
        ecb.DestroyEntity(World.GetBuffer<LinkedEntityGroup>(roots[4])[1].Value); // already gone at that point: no-op
        ecb.Playback(ref World);
        ecb.Dispose();
        Assert.That(World.EntityCount, Is.EqualTo(before - 10));

        // destroy by query: every root copy (not the prefab) with its group; enabled-state filter path too
        World.SetComponentEnabled<EnA>(World.GetBuffer<LinkedEntityGroup>(roots[5])[2].Value, true);
        World.DestroyEntities(World.Query().With<LinkedEntityGroup>().Build());
        Assert.That(World.EntityCount, Is.EqualTo(1 + 5), "only the outside entity and the prefab group remain");
        Assert.That(World.Exists(prefab), Is.True);
    }

    [Test]
    public void DestroyByFilteredQueryFollowsGroups()
    {
        Entity outside = World.CreateEntity(new Health(0));
        Entity prefab = MakeGroupPrefab(2, outside, out _);
        World.AddComponent<EnTag>(prefab);
        var roots = new Entity[10];
        World.Instantiate(prefab, roots);
        for (int i = 0; i < 10; i += 2) World.SetComponentEnabled<EnTag>(roots[i], false);
        World.DestroyEntities(World.Query().With<EnTag>().Build()); // filtered: 5 roots, one by one
        Assert.That(World.EntityCount, Is.EqualTo(1 + 3 + 5 * 3));
        for (int i = 0; i < 10; i++) Assert.That(World.Exists(roots[i]), Is.EqualTo(i % 2 == 0));
    }

    [Test]
    public void CommandBufferInstantiate()
    {
        Entity p = MakePrefab();
        var ecb = World.CreateCommandBuffer();
        Entity d = ecb.Instantiate(p);
        Assert.That(d.IsDeferred, Is.True);
        ecb.SetComponent(d, new Velocity(-1, -1, -1));
        ecb.AddComponent(d, new Health(42));
        Entity d2 = ecb.Instantiate(p);
        ecb.DestroyEntity(d2);
        Entity d3 = ecb.Instantiate(p);
        Assert.That(ecb.DeferredEntityCount, Is.EqualTo(3));
        var w = ecb.AsParallelWriter();
        Entity pd = w.Instantiate(5, p);
        w.AddComponent(5, pd, ComponentType<Health>.Value, new Health(7));
        w.ForThread(3).Instantiate(1, p);
        ecb.Playback(ref World);

        var withHealth = World.Query().With<Health>().With<Position>().Build();
        Assert.That(withHealth.CalculateEntityCount(), Is.EqualTo(2));
        Assert.That(World.Query().With<Position>().Build().CalculateEntityCount(), Is.EqualTo(4), "d, d3, pd and the thread-bound copy");
        int sum = 0;
        var e = World.Query().With<Health>().Build();
        var lookup = World.GetComponentLookup<Health>(true);
        foreach (Entity x in AllEntities(e)) sum += lookup[x].Value;
        Assert.That(sum, Is.EqualTo(49));
        var vels = AllEntities(World.Query().With<Velocity>().Build()).Select(x => World.GetComponent<Velocity>(x).X).OrderBy(x => x).ToArray();
        Assert.That(vels, Is.EqualTo(new float[] { -1, 4, 4, 4 }));
        _ = d3;

        Assert.That(() => ecb.Instantiate(d), Throws.ArgumentException, "a deferred source is refused at recording");
        World.DestroyEntity(p);
        ecb.Instantiate(p);
        Assert.That(() => ecb.Playback(ref World), Throws.InvalidOperationException, "the source must be alive at playback");
        ecb.Dispose();
    }

    [Test]
    public void CommandBufferInstantiatesGroups()
    {
        Entity outside = World.CreateEntity(new Health(0));
        Entity prefab = MakeGroupPrefab(3, outside, out Entity[] sources);
        var ecb = World.CreateCommandBuffer();
        Entity d = ecb.Instantiate(prefab);
        ecb.AddComponent(d, new Health(5));
        ecb.Playback(ref World);
        ecb.Dispose();
        Entity root = World.Query().With<LinkedEntityGroup>().With<Health>().Build().GetSingletonEntity();
        CheckGroupCopy(root, 3, outside, sources);
        Assert.That(World.GetComponent<Health>(root).Value, Is.EqualTo(5));
    }

    [Test]
    public void ForEachSkipsPrefabs()
    {
        Entity p = MakePrefab();
        World.Instantiate(p, 10);
        var job = new CountJob();
        World.Query().With<Position>().Build().ForEach<CountJob, Position>(ref job);
        Assert.That(job.N, Is.EqualTo(10));
    }

    private struct CountJob : IForEach<Position> { public int N; public void Execute(ref Position p) => N++; }

    private static List<Entity> AllEntities(NativeQuery q)
    {
        var list = new List<Entity>();
        var it = q.GetChunkIterator();
        while (it.MoveNext())
        {
            var c = it.Current;
            for (int i = 0; i < c.Count; i++) list.Add(c.Entities[i]);
        }
        return list;
    }
}
