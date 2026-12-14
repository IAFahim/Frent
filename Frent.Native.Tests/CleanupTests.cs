namespace Frent.Native.Tests;

public struct CleanupA : ICleanupComponent { public int V; public CleanupA(int v) => V = v; }
public struct CleanupB : ICleanupComponent { public long V; public CleanupB(long v) => V = v; }
public struct CleanupTag : ICleanupComponent { }
public struct CleanupEn : ICleanupComponent, IEnableableComponent { public int V; public CleanupEn(int v) => V = v; }
public struct CleanupEnTag : ICleanupComponent, IEnableableComponent { }
[InternalBufferCapacity(2)] public struct CleanupElem : IBufferElementData, ICleanupComponent { public int V; public CleanupElem(int v) => V = v; }
[InternalBufferCapacity(2)] public struct CleanupEnElem : IBufferElementData, ICleanupComponent, IEnableableComponent { public int V; }

public unsafe class CleanupTests : WorldTest
{
    static ComponentType P => ComponentType<Position>.Value;
    static ComponentType H => ComponentType<Health>.Value;
    static ComponentType TA => ComponentType<TagA>.Value;
    static ComponentType CA => ComponentType<CleanupA>.Value;
    static ComponentType CB => ComponentType<CleanupB>.Value;
    static ComponentType CT => ComponentType<CleanupTag>.Value;
    static ComponentType CE => ComponentType<CleanupEntity>.Value;

    int Count(QueryBuilder b) => b.Build().CalculateEntityCount();

    [Test]
    public void TypeFlags()
    {
        Assert.That(CA.IsCleanup, Is.True);
        Assert.That(CT.IsCleanup, Is.True);
        Assert.That(P.IsCleanup, Is.False);
        Assert.That(CE.IsCleanup, Is.False);
        Assert.That(ComponentType.Invalid.IsCleanup, Is.False);
        Assert.That(CE.IsTag, Is.True);
        Assert.That(World._data->CleanupEntityType, Is.EqualTo(CE.TypeIndex));
    }

    [Test]
    public void DestroyKeepsOnlyCleanupComponents()
    {
        var e = World.CreateEntity(new Position(1, 2, 3), new Health(7), new CleanupA(42), new TagA());
        var plain = World.CreateEntity(new Position(4, 5, 6));
        Assert.That(World.EntityCount, Is.EqualTo(2));

        World.DestroyEntity(e);
        Assert.That(World.Exists(e), Is.True, "an entity with cleanup components stays alive");
        Assert.That(World.EntityCount, Is.EqualTo(2));
        Assert.That(World.HasComponent<Position>(e), Is.False);
        Assert.That(World.HasComponent<Health>(e), Is.False);
        Assert.That(World.HasComponent<TagA>(e), Is.False);
        Assert.That(World.HasComponent<CleanupA>(e), Is.True);
        Assert.That(World.HasComponent<CleanupEntity>(e), Is.True);
        Assert.That(World.GetComponent<CleanupA>(e).V, Is.EqualTo(42));
        Assert.That(World.GetArchetype(e).ComponentCount, Is.EqualTo(2));
        Assert.That(World.GetComponent<Position>(plain).Y, Is.EqualTo(5));

        World.DestroyEntity(plain);
        Assert.That(World.Exists(plain), Is.False);
        Assert.That(World.EntityCount, Is.EqualTo(1));
    }

    [Test]
    public void ArchetypeFlags()
    {
        var e = World.CreateEntity(new Position(), new CleanupA(1), new CleanupTag());
        ArchetypeData* live = World.GetArchetype(e)._data;
        Assert.That(live->CleanupCount, Is.EqualTo(2));
        Assert.That(live->HasCleanupTag, Is.EqualTo(0));
        World.DestroyEntity(e);
        ArchetypeData* pending = World.GetArchetype(e)._data;
        Assert.That(live->CleanupEdge != null);
        Assert.That(live->CleanupEdge->Dst == pending);
        Assert.That(pending->CleanupCount, Is.EqualTo(2));
        Assert.That(pending->HasCleanupTag, Is.EqualTo(1));
        Assert.That(pending->IsCleanupEmpty, Is.EqualTo(0));
        Assert.That(pending->TypeCount, Is.EqualTo(3));
        World.RemoveComponent<CleanupA>(e);
        World.RemoveComponent<CleanupTag>(e);
        Assert.That(World.Exists(e), Is.False);
        int empties = 0;
        for (int i = 0; i < World.ArchetypeCount; i++)
        {
            ArchetypeData* a = World.GetArchetype(i)._data;
            if (a->IsCleanupEmpty != 0)
            {
                empties++;
                Assert.That(a->TypeCount, Is.EqualTo(1));
                Assert.That(a->EntityCount, Is.EqualTo(0));
            }
        }
        Assert.That(empties, Is.EqualTo(1));
    }

    [Test]
    public void QueriesSeePendingEntities()
    {
        var e = World.CreateEntity(new Position(), new CleanupA(3));
        World.CreateEntity(new Position(), new CleanupA(4));
        Assert.That(Count(World.Query().With<CleanupA>().Without<Position>()), Is.EqualTo(0));
        World.DestroyEntity(e);
        Assert.That(Count(World.Query().With<CleanupA>().Without<Position>()), Is.EqualTo(1));
        Assert.That(Count(World.Query().With<CleanupA>().With<CleanupEntity>()), Is.EqualTo(1));
        Assert.That(Count(World.Query().With<CleanupA>().Without<CleanupEntity>()), Is.EqualTo(1));
        Assert.That(Count(World.Query().With<CleanupA>()), Is.EqualTo(2));
        foreach (var chunk in World.Query().With<CleanupEntity>().Build().GetChunkIterator())
        {
            Assert.That(chunk.Count, Is.EqualTo(1));
            Assert.That(chunk.Entities[0], Is.EqualTo(e));
            Assert.That(chunk.GetComponents<CleanupA>(CA)[0].V, Is.EqualTo(3));
        }
    }

    [Test]
    public void RemovingLastCleanupComponentDestroys()
    {
        var e = World.CreateEntity(new Position(), new CleanupA(1), new CleanupB(2));
        World.DestroyEntity(e);
        World.RemoveComponent<CleanupA>(e);
        Assert.That(World.Exists(e), Is.True);
        Assert.That(World.GetComponent<CleanupB>(e).V, Is.EqualTo(2));
        Assert.That(World.HasComponent<CleanupEntity>(e), Is.True);
        World.RemoveComponent<Position>(e); // absent: no-op
        World.RemoveComponent<CleanupB>(e);
        Assert.That(World.Exists(e), Is.False);
        Assert.That(World.EntityCount, Is.EqualTo(0));
        Assert.That(Count(World.Query().With<CleanupEntity>()), Is.EqualTo(0));
        Assert.Throws<InvalidOperationException>(() => World.DestroyEntity(e));

        var reused = World.CreateEntity(new Health(1));
        Assert.That(reused.Index, Is.EqualTo(e.Index));
        Assert.That(reused.Version, Is.EqualTo(e.Version + 1));
    }

    [Test]
    public void RemovingCleanupFromLiveEntityDoesNotDestroy()
    {
        var e = World.CreateEntity(new Position(1, 1, 1), new CleanupA(1));
        World.RemoveComponent<CleanupA>(e);
        Assert.That(World.Exists(e));
        Assert.That(World.GetComponent<Position>(e).X, Is.EqualTo(1));
        World.DestroyEntity(e);
        Assert.That(World.Exists(e), Is.False);
    }

    [Test]
    public void SecondDestroyIsANoOp()
    {
        var e = World.CreateEntity(new Position(), new CleanupA(9));
        World.DestroyEntity(e);
        var arch = World.GetArchetype(e);
        World.DestroyEntity(e);
        World.DestroyEntity(e);
        Assert.That(World.Exists(e));
        Assert.That(World.GetArchetype(e), Is.EqualTo(arch));
        Assert.That(World.GetComponent<CleanupA>(e).V, Is.EqualTo(9));
        Assert.That(World.EntityCount, Is.EqualTo(1));
    }

    [Test]
    public void ChangeFilteredBulkAddToPendingEntityThrowsBeforeMoving()
    {
        var alive = World.CreateEntity(new CleanupA(1));
        var pending = World.CreateEntity(new Position(), new CleanupA(2));
        World.DestroyEntity(pending);
        var q = World.Query().With<CleanupA>().WithChangeFilter<CleanupA>().Build().WithChangeVersion(0);
        Assert.Throws<InvalidOperationException>(() => World.AddComponent<TagA>(q));
        Assert.That(World.HasComponent<TagA>(alive), Is.False, "nothing moves when the add would reach a pending entity");
        Assert.That(World.HasComponent<TagA>(pending), Is.False);

        // a cleanup type may still be added to both
        World.AddComponent(q, new CleanupB(7));
        Assert.That(World.GetComponent<CleanupB>(alive).V, Is.EqualTo(7));
        Assert.That(World.GetComponent<CleanupB>(pending).V, Is.EqualTo(7));
    }

    [Test]
    public void AddingToPendingEntity()
    {
        var e = World.CreateEntity(new Position(), new CleanupA(1));
        World.DestroyEntity(e);
        var arch = World.GetArchetype(e);
        Assert.Throws<InvalidOperationException>(() => World.AddComponent(e, new Position()));
        Assert.Throws<InvalidOperationException>(() => World.AddComponent<TagA>(e));
        Assert.Throws<InvalidOperationException>(() => World.AddComponent(e, H, null));
        Assert.Throws<InvalidOperationException>(() => World.AddSharedComponent(e, new Team(3)));
        Assert.Throws<InvalidOperationException>(() => World.AddChunkComponent<ChunkTick>(e));
        Assert.That(World.GetArchetype(e), Is.EqualTo(arch), "a failed add changes nothing");

        World.SetComponent(e, new CleanupA(5));
        World.AddComponent(e, new CleanupA(6)); // present: sets
        Assert.That(World.GetComponent<CleanupA>(e).V, Is.EqualTo(6));
        World.AddComponent(e, new CleanupB(7)); // cleanup types may be added
        World.AddComponent<CleanupTag>(e);
        Assert.That(World.GetComponent<CleanupB>(e).V, Is.EqualTo(7));
        Assert.That(World.HasComponent<CleanupEntity>(e));
        Assert.That(World.GetArchetype(e).ComponentCount, Is.EqualTo(4));
        World.DestroyEntity(e);
        Assert.That(World.GetComponent<CleanupA>(e).V, Is.EqualTo(6));
    }

    [Test]
    public void GroupRootWithCleanupTakesItsMembers([Values(false, true)] bool viaCommandBuffer)
    {
        Entity root = World.CreateEntity(new Position(), new CleanupA(1));
        Entity m1 = World.CreateEntity(new Health(1));
        Entity m2 = World.CreateEntity(new Health(2), new CleanupB(2));
        var group = World.AddBuffer<LinkedEntityGroup>(root);
        group.Add(root); group.Add(m1); group.Add(m2);
        if (viaCommandBuffer)
        {
            var ecb = World.CreateCommandBuffer();
            ecb.DestroyEntity(root);
            ecb.Playback(ref World);
            ecb.Dispose();
        }
        else World.DestroyEntity(root);
        Assert.That(World.Exists(root) && World.HasComponent<CleanupEntity>(root), "the root waits for its cleanup");
        Assert.That(World.HasComponent<LinkedEntityGroup>(root), Is.False);
        Assert.That(World.Exists(m1), Is.False, "a plain member is destroyed with the root");
        Assert.That(World.HasComponent<CleanupEntity>(m2), "a member with cleanup components waits too");
        Assert.That(World.GetComponent<CleanupB>(m2).V, Is.EqualTo(2));
    }

    [Test]
    public void CleanupEntityCannotBeAddedOrRemovedByUser()
    {
        var live = World.CreateEntity(new Position(), new CleanupA(1));
        var pending = World.CreateEntity(new Position(), new CleanupA(2));
        World.DestroyEntity(pending);

        Assert.Throws<InvalidOperationException>(() => World.AddComponent<CleanupEntity>(live));
        Assert.Throws<InvalidOperationException>(() => World.AddComponent<CleanupEntity>(pending));
        Assert.Throws<InvalidOperationException>(() => World.RemoveComponent<CleanupEntity>(pending));
        Assert.Throws<InvalidOperationException>(() => World.RemoveComponent<CleanupEntity>(live));
        Assert.Throws<InvalidOperationException>(() => World.AddComponent<CleanupEntity>(World.Query().With<Position>().Build()));
        Assert.Throws<InvalidOperationException>(() => World.RemoveComponent<CleanupEntity>(World.Query().With<CleanupA>().Build()));
        Assert.Throws<InvalidOperationException>(() => World.GetOrCreateArchetype(CA, CE));
        Assert.Throws<InvalidOperationException>(() => World.CreateEntity(new CleanupEntity()));
        Assert.That(World.HasComponent<CleanupEntity>(live), Is.False);
        Assert.That(World.HasComponent<CleanupEntity>(pending), Is.True);

        var ecb = World.CreateCommandBuffer();
        try
        {
            ecb.AddComponent(live, CE);
            Assert.Throws<InvalidOperationException>(() => ecb.Playback(ref World));
            ecb.RemoveComponent<CleanupEntity>(pending);
            Assert.Throws<InvalidOperationException>(() => ecb.Playback(ref World));
            ecb.AsParallelWriter().RemoveComponent(3, pending, CE);
            Assert.Throws<InvalidOperationException>(() => ecb.Playback(ref World));
        }
        finally { ecb.Dispose(); }
        Assert.That(World.HasComponent<CleanupEntity>(live), Is.False);
        Assert.That(World.HasComponent<CleanupEntity>(pending), Is.True);
    }

    [Test]
    public void BulkDestroyByQueryWithMixedArchetypes()
    {
        const int N = 1500; // several chunks per archetype
        var plain = new Entity[N];
        var withData = new Entity[N];
        var withTag = new Entity[N];
        for (int i = 0; i < N; i++)
        {
            plain[i] = World.CreateEntity(new Position(i, 0, 0));
            withData[i] = World.CreateEntity(new Position(i, 1, 0), new CleanupA(i));
            withTag[i] = World.CreateEntity(new Position(i, 2, 0), new CleanupTag(), new TagA());
        }
        // a pending entity that already sits in the cleanup archetype the data group moves into
        var early = World.CreateEntity(new Health(1), new CleanupA(-1));
        World.DestroyEntity(early);

        World.DestroyEntities(World.Query().With<Position>().Build());
        Assert.That(World.EntityCount, Is.EqualTo(2 * N + 1));
        for (int i = 0; i < N; i++)
        {
            Assert.That(World.Exists(plain[i]), Is.False);
            Assert.That(World.Exists(withData[i]));
            Assert.That(World.GetComponent<CleanupA>(withData[i]).V, Is.EqualTo(i));
            Assert.That(World.HasComponent<Position>(withData[i]), Is.False);
            Assert.That(World.Exists(withTag[i]));
            Assert.That(World.HasComponent<TagA>(withTag[i]), Is.False);
            Assert.That(World.HasComponent<CleanupTag>(withTag[i]));
        }
        Assert.That(World.GetComponent<CleanupA>(early).V, Is.EqualTo(-1));
        Assert.That(Count(World.Query().With<CleanupEntity>()), Is.EqualTo(2 * N + 1));
        Assert.That(Count(World.Query().With<CleanupA>().With<CleanupEntity>()), Is.EqualTo(N + 1));
        Assert.That(Count(World.Query().With<Position>()), Is.EqualTo(0));

        // destroying the pending entities again (query over everything) is a no-op
        World.DestroyEntities(World.Query().Build());
        Assert.That(World.EntityCount, Is.EqualTo(2 * N + 1));
        Assert.That(Count(World.Query().With<CleanupEntity>()), Is.EqualTo(2 * N + 1));

        // every chunk holds rows consistent with the entity table
        CheckLocations();
    }

    [Test]
    public void BulkRemoveOfLastCleanupComponentDestroys()
    {
        const int N = 1200;
        var onlyA = new Entity[N];
        var aAndB = new Entity[N];
        var tagOnly = new Entity[N];
        var liveA = new Entity[N];
        for (int i = 0; i < N; i++)
        {
            onlyA[i] = World.CreateEntity(new Position(), new CleanupA(i));
            aAndB[i] = World.CreateEntity(new Position(), new CleanupA(i), new CleanupB(i * 2L));
            tagOnly[i] = World.CreateEntity(new Health(i), new CleanupTag());
            liveA[i] = World.CreateEntity(new Health(i), new CleanupA(i));
        }
        World.DestroyEntities(World.Query().With<Position>().Build());
        World.DestroyEntities(World.Query().With<CleanupTag>().Build());
        Assert.That(World.EntityCount, Is.EqualTo(4 * N));

        World.RemoveComponent<CleanupA>(World.Query().With<CleanupA>().Build());
        Assert.That(World.EntityCount, Is.EqualTo(3 * N));
        for (int i = 0; i < N; i++)
        {
            Assert.That(World.Exists(onlyA[i]), Is.False);
            Assert.That(World.Exists(aAndB[i]));
            Assert.That(World.GetComponent<CleanupB>(aAndB[i]).V, Is.EqualTo(i * 2L));
            Assert.That(World.HasComponent<CleanupA>(liveA[i]), Is.False);
            Assert.That(World.GetComponent<Health>(liveA[i]).Value, Is.EqualTo(i));
        }

        // tag-only cleanup archetype: relabel path into the CleanupEntity-only archetype, then freed
        World.RemoveComponent<CleanupTag>(World.Query().With<CleanupEntity>().Build());
        Assert.That(World.EntityCount, Is.EqualTo(2 * N));
        for (int i = 0; i < N; i++) Assert.That(World.Exists(tagOnly[i]), Is.False);

        World.RemoveComponent(World.Query().With<CleanupB>().Build(), CB);
        Assert.That(World.EntityCount, Is.EqualTo(N));
        Assert.That(Count(World.Query().With<CleanupEntity>()), Is.EqualTo(0));
        CheckLocations();

        // freed slots are reused with bumped versions
        var arch = World.GetOrCreateArchetype(H);
        var fresh = new Entity[3 * N];
        fixed (Entity* p = fresh) World.CreateEntities(arch, p, fresh.Length);
        var freed = new HashSet<int>();
        for (int i = 0; i < N; i++) { freed.Add(onlyA[i].Index); freed.Add(aAndB[i].Index); freed.Add(tagOnly[i].Index); }
        foreach (var f in fresh) Assert.That(freed.Contains(f.Index));
    }

    [Test]
    public void BulkAddToPendingEntities()
    {
        var e = World.CreateEntity(new Position(), new CleanupA(1));
        var live = World.CreateEntity(new Position(), new CleanupA(2));
        World.DestroyEntity(e);
        var pendingArch = World.GetArchetype(e);
        Assert.Throws<InvalidOperationException>(() => World.AddComponent<TagA>(World.Query().With<CleanupA>().Build()));
        Assert.That(World.HasComponent<TagA>(live), Is.False, "the bulk add is checked before anything moves");
        Assert.That(World.GetArchetype(e), Is.EqualTo(pendingArch));
        Assert.Throws<InvalidOperationException>(() => World.AddSharedComponent(World.Query().With<CleanupA>().Build(), new Team(3)));
        Assert.That(World.HasSharedComponent<Team>(live), Is.False, "the bulk shared add is checked before anything moves");
        Assert.That(World.GetArchetype(e), Is.EqualTo(pendingArch));

        World.AddComponent<TagA>(World.Query().With<CleanupA>().Without<CleanupEntity>().Build());
        Assert.That(World.HasComponent<TagA>(live));
        World.AddComponent(World.Query().With<CleanupA>().Build(), new CleanupB(5));
        Assert.That(World.GetComponent<CleanupB>(e).V, Is.EqualTo(5));
        Assert.That(World.GetComponent<CleanupB>(live).V, Is.EqualTo(5));
        Assert.That(World.HasComponent<CleanupEntity>(e));
    }

    [Test]
    public void CommandBufferDestroyThenRemoveInOnePlayback()
    {
        var e = World.CreateEntity(new Position(1, 2, 3), new CleanupA(4));
        var f = World.CreateEntity(new Position(1, 2, 3), new CleanupA(4), new CleanupB(8));
        var ecb = World.CreateCommandBuffer();
        try
        {
            ecb.DestroyEntity(e);
            ecb.RemoveComponent<CleanupA>(e);
            ecb.DestroyEntity(e); // destroy of a destroyed entity: no-op
            ecb.DestroyEntity(f);
            ecb.SetComponent(f, new CleanupA(40));
            ecb.RemoveComponent<CleanupB>(f);
            ecb.Playback(ref World);
            Assert.That(World.Exists(e), Is.False);
            Assert.That(World.Exists(f));
            Assert.That(World.GetComponent<CleanupA>(f).V, Is.EqualTo(40));
            Assert.That(World.HasComponent<CleanupB>(f), Is.False);
            Assert.That(World.HasComponent<CleanupEntity>(f));
            Assert.That(World.HasComponent<Position>(f), Is.False);
            Assert.That(World.EntityCount, Is.EqualTo(1));
            Assert.That(ecb._data->LastDestroys, Is.EqualTo(1));
            Assert.That(ecb._data->LastMoves, Is.EqualTo(1));

            // commands on an entity freed earlier in the same playback throw like any dead entity
            ecb.RemoveComponent<CleanupA>(f);
            ecb.SetComponent(f, new CleanupA(1));
            Assert.Throws<InvalidOperationException>(() => ecb.Playback(ref World));
        }
        finally { ecb.Dispose(); }
    }

    [Test]
    public void CommandBufferDestroyThenAdd()
    {
        var e = World.CreateEntity(new Position(1, 2, 3), new CleanupA(4));
        var ecb = World.CreateCommandBuffer();
        try
        {
            ecb.DestroyEntity(e);
            ecb.AddComponent(e, new Health(1));
            Assert.Throws<InvalidOperationException>(() => ecb.Playback(ref World));
            Assert.That(World.HasComponent<Position>(e), "the failing group did not move the entity");

            ecb.DestroyEntity(e);
            ecb.AddComponent(e, new CleanupB(3));
            ecb.AddComponent(e, CT);
            ecb.Playback(ref World);
            Assert.That(World.GetComponent<CleanupA>(e).V, Is.EqualTo(4));
            Assert.That(World.GetComponent<CleanupB>(e).V, Is.EqualTo(3));
            Assert.That(World.HasComponent<CleanupTag>(e));
            Assert.That(World.HasComponent<CleanupEntity>(e));
            Assert.That(World.HasComponent<Position>(e), Is.False);

            // add a cleanup component, then destroy, in one group: kept with its value
            var g = World.CreateEntity(new Position(5, 5, 5));
            ecb.AddComponent(g, new CleanupA(77));
            ecb.SetComponent(g, new Position(6, 6, 6)); // value of a dropped column: ignored
            ecb.DestroyEntity(g);
            ecb.Playback(ref World);
            Assert.That(World.GetComponent<CleanupA>(g).V, Is.EqualTo(77));
            Assert.That(World.GetArchetype(g).ComponentCount, Is.EqualTo(2));

            // remove the only cleanup component, then destroy: freed for real
            var h = World.CreateEntity(new Position(), new CleanupA(1));
            ecb.RemoveComponent<CleanupA>(h);
            ecb.DestroyEntity(h);
            ecb.Playback(ref World);
            Assert.That(World.Exists(h), Is.False);
        }
        finally { ecb.Dispose(); }
    }

    [Test]
    public void CommandBufferBitmapAndSetPaths()
    {
        // one destroy per entity takes the bitmap path; it must still honour cleanup components
        var es = new Entity[100];
        for (int i = 0; i < es.Length; i++)
            es[i] = i % 2 == 0 ? World.CreateEntity(new Position(), new CleanupA(i)) : World.CreateEntity(new Position());
        var ecb = World.CreateCommandBuffer();
        try
        {
            foreach (var e in es) ecb.DestroyEntity(e);
            ecb.Playback(ref World);
            Assert.That(ecb._data->LastGroups, Is.EqualTo(es.Length));
            Assert.That(World.EntityCount, Is.EqualTo(50));
            for (int i = 0; i < es.Length; i++) Assert.That(World.Exists(es[i]), Is.EqualTo(i % 2 == 0));

            // Set-only buffer on pending entities
            for (int i = 0; i < es.Length; i += 2) ecb.SetComponent(es[i], new CleanupA(-i));
            ecb.Playback(ref World);
            for (int i = 0; i < es.Length; i += 2) Assert.That(World.GetComponent<CleanupA>(es[i]).V, Is.EqualTo(-i));
            ecb.SetComponent(es[0], new Position());
            Assert.Throws<InvalidOperationException>(() => ecb.Playback(ref World));

            // bitmap path removing the last cleanup component frees
            for (int i = 0; i < es.Length; i += 2) ecb.RemoveComponent<CleanupA>(es[i]);
            ecb.Playback(ref World);
            Assert.That(World.EntityCount, Is.EqualTo(0));
            Assert.That(ecb._data->LastDestroys, Is.EqualTo(50));
        }
        finally { ecb.Dispose(); }
    }

    struct DestroyJob : IChunkJob
    {
        public EntityCommandBuffer.ParallelWriter Writer;
        public ComponentType Cleanup;
        public void Execute(in ChunkView chunk, int index)
        {
            for (int i = 0; i < chunk.Count; i++)
            {
                Writer.DestroyEntity(index, chunk.Entities[i]);
                if (chunk.Has(Cleanup) && chunk.GetComponents<CleanupA>(Cleanup)[i].V % 3 == 0)
                    Writer.RemoveComponent(index, chunk.Entities[i], Cleanup);
            }
        }
    }

    [Test]
    public void ParallelWriterDestroy()
    {
        const int N = 40_000;
        var es = new Entity[N];
        for (int i = 0; i < N; i++)
            es[i] = i % 2 == 0 ? World.CreateEntity(new Position(i, 0, 0), new CleanupA(i)) : World.CreateEntity(new Position(i, 0, 0));
        var ecb = World.CreateCommandBuffer();
        try
        {
            var job = new DestroyJob { Writer = ecb.AsParallelWriter(), Cleanup = CA };
            World.Query().With<Position>().Build().ScheduleParallel(job, ScheduleOptions.Threads(4));
            ecb.Playback(ref World);
            int expected = 0;
            for (int i = 0; i < N; i++)
            {
                bool alive = i % 2 == 0 && i % 3 != 0;
                if (alive) expected++;
                Assert.That(World.Exists(es[i]), Is.EqualTo(alive));
                if (alive)
                {
                    Assert.That(World.GetComponent<CleanupA>(es[i]).V, Is.EqualTo(i));
                    Assert.That(World.HasComponent<CleanupEntity>(es[i]));
                }
            }
            Assert.That(World.EntityCount, Is.EqualTo(expected));
            Assert.That(Count(World.Query().With<CleanupEntity>()), Is.EqualTo(expected));
            CheckLocations();
        }
        finally { ecb.Dispose(); }
    }

    [Test]
    public void DeferredEntityWithCleanupDestroyedInSameBuffer()
    {
        var arch = World.GetOrCreateArchetype(P, CA);
        var ecb = World.CreateCommandBuffer();
        try
        {
            var d1 = ecb.CreateEntity(arch);
            ecb.SetComponent(d1, new CleanupA(11));
            ecb.SetComponent(d1, new Position(1, 2, 3));
            ecb.DestroyEntity(d1);

            var d2 = ecb.CreateEntity(arch);
            ecb.DestroyEntity(d2);
            ecb.RemoveComponent<CleanupA>(d2); // freed before it is ever created

            var pw = ecb.AsParallelWriter();
            var d3 = pw.CreateEntity(5, arch);
            pw.SetComponent(5, d3, CA, new CleanupA(33));
            pw.DestroyEntity(5, d3);
            pw.AddComponent(5, d3, CB, new CleanupB(34));

            var d4 = ecb.CreateEntity(World.GetOrCreateArchetype(P));
            ecb.DestroyEntity(d4);

            ecb.Playback(ref World);
            Assert.That(World.EntityCount, Is.EqualTo(2));
            Assert.That(ecb._data->LastCreates, Is.EqualTo(2));
            var found = new List<(int, long)>();
            foreach (var chunk in World.Query().With<CleanupEntity>().Build().GetChunkIterator())
            {
                var a = chunk.GetComponents<CleanupA>(CA);
                var b = chunk.GetComponents<CleanupB>(CB);
                for (int i = 0; i < chunk.Count; i++)
                {
                    Assert.That(World.HasComponent<Position>(chunk.Entities[i]), Is.False);
                    found.Add((a[i].V, b == null ? -1 : b[i].V));
                }
            }
            found.Sort();
            Assert.That(found, Is.EqualTo(new List<(int, long)> { (11, -1), (33, 34) }));

            var d5 = ecb.CreateEntity(arch);
            ecb.DestroyEntity(d5);
            ecb.AddComponent(d5, new Health(1));
            Assert.Throws<InvalidOperationException>(() => ecb.Playback(ref World));
        }
        finally { ecb.Dispose(); }
    }

    [Test]
    public void NoNativeLeakAfterDispose()
    {
        long before = NativeAllocator.DefaultLiveBytes;
        long blocks = NativeAllocator.DefaultLiveBlocks;
        var w = NativeWorld.Create();
        for (int i = 0; i < 5000; i++)
        {
            var e = w.CreateEntity(new Position(), new CleanupA(i), new CleanupTag());
            if (i % 3 == 0) w.DestroyEntity(e);
            if (i % 9 == 0) w.RemoveComponent<CleanupA>(e);
        }
        w.DestroyEntities(w.Query().With<Position>().Build());
        var ecb = w.CreateCommandBuffer();
        var d = ecb.CreateEntity(w.GetOrCreateArchetype(H, CB));
        ecb.DestroyEntity(d);
        ecb.Playback(ref w);
        ecb.Dispose();
        w.RemoveComponent<CleanupTag>(w.Query().With<CleanupEntity>().Build());
        w.Dispose();
        Assert.That(NativeAllocator.DefaultLiveBytes, Is.EqualTo(before));
        Assert.That(NativeAllocator.DefaultLiveBlocks, Is.EqualTo(blocks));
    }

    private static long Measure(Action a)
    {
        a(); // warm (JIT, edges, archetypes, buffers)
        a();
        long before = GC.GetAllocatedBytesForCurrentThread();
        a();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    [Test]
    public void NoGcAllocationOnDestroyPaths()
    {
        var es = new Entity[1000];
        var ecb = World.CreateCommandBuffer();
        try
        {
            var w = World;
            Action round = () =>
            {
                for (int i = 0; i < es.Length; i++) es[i] = w.CreateEntity(new Position(), new CleanupA(i));
                for (int i = 0; i < 500; i++) w.DestroyEntity(es[i]);
                for (int i = 0; i < 500; i++) w.RemoveComponent<CleanupA>(es[i]);
                for (int i = 500; i < es.Length; i++) { ecb.DestroyEntity(es[i]); ecb.RemoveComponent<CleanupA>(es[i]); }
                ecb.Playback(ref w);
            };
            Assert.That(Measure(round), Is.EqualTo(0));
            Assert.That(World.EntityCount, Is.EqualTo(0));
        }
        finally { ecb.Dispose(); }
    }

    // ------------------------------------------------------------------ randomized test against a managed model

    sealed class Model
    {
        public float? Pos;
        public bool TagA;
        public int? A;
        public bool CTag;
        public bool Pending;
        public Model Clone() => (Model)MemberwiseClone();
        public bool HasCleanup => A.HasValue || CTag;
    }

    enum Kind { Pos, TagA, A, CTag }

    static bool IsCleanupKind(Kind k) => k == Kind.A || k == Kind.CTag;

    /// <summary>Applies one operation to the model; returns false when the world must throw (model unchanged).</summary>
    static bool ModelAdd(Dictionary<Entity, Model> m, Entity e, Kind k, int value)
    {
        var s = m[e];
        bool present = k switch { Kind.Pos => s.Pos.HasValue, Kind.TagA => s.TagA, Kind.A => s.A.HasValue, _ => s.CTag };
        if (s.Pending && !present && !IsCleanupKind(k)) return false;
        switch (k)
        {
            case Kind.Pos: s.Pos = value; break;
            case Kind.TagA: s.TagA = true; break;
            case Kind.A: s.A = value; break;
            case Kind.CTag: s.CTag = true; break;
        }
        return true;
    }

    static void ModelRemove(Dictionary<Entity, Model> m, Entity e, Kind k)
    {
        var s = m[e];
        switch (k)
        {
            case Kind.Pos: s.Pos = null; break;
            case Kind.TagA: s.TagA = false; break;
            case Kind.A: s.A = null; break;
            case Kind.CTag: s.CTag = false; break;
        }
        if (s.Pending && !s.HasCleanup) m.Remove(e);
    }

    static void ModelDestroy(Dictionary<Entity, Model> m, Entity e)
    {
        var s = m[e];
        if (!s.HasCleanup) { m.Remove(e); return; }
        s.Pending = true;
        s.Pos = null;
        s.TagA = false;
    }

    void WorldAdd(Entity e, Kind k, int value)
    {
        switch (k)
        {
            case Kind.Pos: World.AddComponent(e, new Position(value, 0, 0)); break;
            case Kind.TagA: World.AddComponent<TagA>(e); break;
            case Kind.A: World.AddComponent(e, new CleanupA(value)); break;
            case Kind.CTag: World.AddComponent<CleanupTag>(e); break;
        }
    }

    static ComponentType TypeOf(Kind k) => k switch { Kind.Pos => P, Kind.TagA => TA, Kind.A => CA, _ => CT };

    void Verify(Dictionary<Entity, Model> m, List<Entity> dead)
    {
        Assert.That(World.EntityCount, Is.EqualTo(m.Count));
        int pending = 0;
        foreach (var (e, s) in m)
        {
            Assert.That(World.Exists(e), $"{e} should exist");
            Assert.That(World.HasComponent<Position>(e), Is.EqualTo(s.Pos.HasValue));
            if (s.Pos.HasValue) Assert.That(World.GetComponent<Position>(e).X, Is.EqualTo(s.Pos.Value));
            Assert.That(World.HasComponent<TagA>(e), Is.EqualTo(s.TagA));
            Assert.That(World.HasComponent<CleanupA>(e), Is.EqualTo(s.A.HasValue));
            if (s.A.HasValue) Assert.That(World.GetComponent<CleanupA>(e).V, Is.EqualTo(s.A.Value));
            Assert.That(World.HasComponent<CleanupTag>(e), Is.EqualTo(s.CTag));
            Assert.That(World.HasComponent<CleanupEntity>(e), Is.EqualTo(s.Pending));
            if (s.Pending) pending++;
        }
        foreach (var e in dead) Assert.That(World.Exists(e), Is.False);
        Assert.That(Count(World.Query().With<CleanupEntity>()), Is.EqualTo(pending));
        CheckLocations();
    }

    [Test]
    public void RandomizedAgainstModel([Values(1, 2, 3, 4)] int seed)
    {
        var rng = new Random(seed);
        var m = new Dictionary<Entity, Model>();
        var dead = new List<Entity>();
        var kinds = new[] { Kind.Pos, Kind.TagA, Kind.A, Kind.CTag };
        var ecb = World.CreateCommandBuffer();
        try
        {
            for (int step = 0; step < 600; step++)
            {
                var alive = m.Keys.ToList();
                int op = rng.Next(12);
                if (op <= 2 || alive.Count < 4)
                {
                    int n = rng.Next(1, 8);
                    for (int i = 0; i < n; i++)
                    {
                        var e = World.CreateEntity();
                        m[e] = new Model();
                        foreach (var k in kinds)
                            if (rng.Next(2) == 0) { int v = rng.Next(1000); WorldAdd(e, k, v); ModelAdd(m, e, k, v); }
                    }
                }
                else if (op == 3)
                {
                    var e = alive[rng.Next(alive.Count)];
                    World.DestroyEntity(e);
                    ModelDestroy(m, e);
                    if (!m.ContainsKey(e)) dead.Add(e);
                }
                else if (op == 4)
                {
                    var e = alive[rng.Next(alive.Count)];
                    var k = kinds[rng.Next(4)];
                    int v = rng.Next(1000);
                    if (ModelAdd(m, e, k, v)) WorldAdd(e, k, v);
                    else Assert.Throws<InvalidOperationException>(() => WorldAdd(e, k, v));
                }
                else if (op == 5)
                {
                    var e = alive[rng.Next(alive.Count)];
                    var k = kinds[rng.Next(4)];
                    World.RemoveComponent(e, TypeOf(k));
                    ModelRemove(m, e, k);
                    if (!m.ContainsKey(e)) dead.Add(e);
                }
                else if (op == 6)
                {
                    // bulk destroy by query
                    var k = kinds[rng.Next(4)];
                    World.DestroyEntities(World.Query().With(TypeOf(k)).Build());
                    foreach (var e in alive)
                    {
                        var s = m[e];
                        bool has = k switch { Kind.Pos => s.Pos.HasValue, Kind.TagA => s.TagA, Kind.A => s.A.HasValue, _ => s.CTag };
                        if (!has) continue;
                        ModelDestroy(m, e);
                        if (!m.ContainsKey(e)) dead.Add(e);
                    }
                }
                else if (op == 7)
                {
                    // bulk remove by query (only cleanup types matter here; normal types for coverage)
                    var k = kinds[rng.Next(4)];
                    World.RemoveComponent(World.Query().Build(), TypeOf(k));
                    foreach (var e in alive)
                    {
                        ModelRemove(m, e, k);
                        if (!m.ContainsKey(e)) dead.Add(e);
                    }
                }
                else if (op == 8)
                {
                    // bulk add of a tag to live entities, or of a cleanup value to everything
                    if (rng.Next(2) == 0)
                    {
                        World.AddComponent<TagA>(World.Query().Without<CleanupEntity>().Build());
                        foreach (var e in alive) if (!m[e].Pending) m[e].TagA = true;
                    }
                    else
                    {
                        int v = rng.Next(1000);
                        World.AddComponent(World.Query().Build(), new CleanupA(v));
                        foreach (var e in alive) m[e].A = v;
                    }
                }
                else
                {
                    // a command buffer batch; commands the model rejects are not recorded
                    int cmds = rng.Next(1, 30);
                    var pw = ecb.AsParallelWriter();
                    bool parallel = rng.Next(2) == 0;
                    for (int c = 0; c < cmds; c++)
                    {
                        var live = m.Keys.ToList();
                        if (live.Count == 0) break;
                        var e = live[rng.Next(live.Count)];
                        int what = rng.Next(4);
                        var k = kinds[rng.Next(4)];
                        int v = rng.Next(1000);
                        if (what == 0)
                        {
                            if (parallel) pw.DestroyEntity(0, e); else ecb.DestroyEntity(e);
                            ModelDestroy(m, e);
                            if (!m.ContainsKey(e)) dead.Add(e);
                        }
                        else if (what == 1)
                        {
                            if (!ModelAdd(m, e, k, v)) continue;
                            if (k == Kind.Pos) { if (parallel) pw.AddComponent(0, e, P, new Position(v, 0, 0)); else ecb.AddComponent(e, new Position(v, 0, 0)); }
                            else if (k == Kind.A) { if (parallel) pw.AddComponent(0, e, CA, new CleanupA(v)); else ecb.AddComponent(e, new CleanupA(v)); }
                            else if (parallel) pw.AddComponent(0, e, TypeOf(k)); else ecb.AddComponent(e, TypeOf(k));
                        }
                        else if (what == 2)
                        {
                            if (parallel) pw.RemoveComponent(0, e, TypeOf(k)); else ecb.RemoveComponent(e, TypeOf(k));
                            ModelRemove(m, e, k);
                            if (!m.ContainsKey(e)) dead.Add(e);
                        }
                        else
                        {
                            var s = m[e];
                            if (s.A.HasValue)
                            {
                                if (parallel) pw.SetComponent(0, e, CA, new CleanupA(v)); else ecb.SetComponent(e, new CleanupA(v));
                                s.A = v;
                            }
                            else if (s.Pos.HasValue)
                            {
                                if (parallel) pw.SetComponent(0, e, P, new Position(v, 0, 0)); else ecb.SetComponent(e, new Position(v, 0, 0));
                                s.Pos = v;
                            }
                        }
                    }
                    ecb.Playback(ref World);
                }
                Verify(m, dead);
            }
        }
        finally { ecb.Dispose(); }
    }

    // ------------------------------------------------------------------ interactions with enableable components and buffers

    static long HeapBytes<T>(DynamicBuffer<T> b) where T : unmanaged => b.IsInline ? 0 : (long)b.Capacity * sizeof(T);

    /// <summary>Grows the entity free stack so that destroying entities does not allocate (keeps byte counts exact).</summary>
    void WarmFreeStack(int n)
    {
        var warm = new Entity[n];
        for (int i = 0; i < n; i++) warm[i] = World.CreateEntity(new Health(i));
        foreach (var w in warm) World.DestroyEntity(w);
    }

    [Test]
    public void CleanupFlagCombinesWithOtherKinds()
    {
        var en = ComponentType<CleanupEn>.Value;
        Assert.That(en.IsCleanup && en.IsEnableable && !en.IsBuffer, Is.True);
        Assert.That(ComponentType<CleanupEnTag>.Value.IsCleanup && ComponentType<CleanupEnTag>.Value.IsTag, Is.True);
        var buf = ComponentType<CleanupElem>.Value;
        Assert.That(buf.IsCleanup && buf.IsBuffer && !buf.IsEnableable, Is.True);
        Assert.That(buf.BufferElementSize, Is.EqualTo(4), "the cleanup bit does not leak into the element size");
        Assert.That(buf.BufferInlineCapacity, Is.EqualTo(2));
        Assert.That(ComponentType<DynamicBuffer<CleanupElem>>.Value.IsCleanup, Is.True);
        var enBuf = ComponentType<CleanupEnElem>.Value;
        Assert.That(enBuf.IsCleanup && enBuf.IsBuffer && enBuf.IsEnableable, Is.True);
        Assert.That(ComponentType<Elem>.Value.IsCleanup || ComponentType<EnA>.Value.IsCleanup, Is.False);
        Assert.That(TypeRegistry.GetInfo(buf.TypeIndex) & ComponentType.FlagCleanup, Is.EqualTo(ComponentType.FlagCleanup));
        Assert.That(en.ToString(), Does.Contain("cleanup"));

        // archetypes take the flag from the registry, also for ComponentType values rebuilt without it
        var arch = World.GetOrCreateArchetype(new ComponentType(en.TypeIndex, en.Size, en.Alignment), P);
        Assert.That(arch._data->CleanupCount, Is.EqualTo(1));
    }

    [Test]
    public void EnableBitsMoveToTheCleanupArchetype()
    {
        var on = World.CreateEntity(new Position(), new CleanupEn(1), new EnA(10));
        var off = World.CreateEntity(new Position(), new CleanupEn(2), new EnA(20));
        var offTag = World.CreateEntity(new Position(), new CleanupEnTag(), new CleanupEn(3));
        World.SetComponentEnabled<CleanupEn>(off, false);
        World.SetComponentEnabled<EnA>(on, false); // dropped with its column
        World.SetComponentEnabled<CleanupEnTag>(offTag, false);

        World.DestroyEntity(on);
        World.DestroyEntity(off);
        World.DestroyEntity(offTag);
        Assert.That(World.Exists(off), Is.True, "a disabled cleanup component still keeps the entity alive");
        Assert.That(World.IsComponentEnabled<CleanupEn>(on), Is.True);
        Assert.That(World.IsComponentEnabled<CleanupEn>(off), Is.False);
        Assert.That(World.IsComponentEnabled<CleanupEnTag>(offTag), Is.False);
        Assert.That(World.IsComponentEnabled<CleanupEn>(offTag), Is.True);
        Assert.That(World.GetComponent<CleanupEn>(off).V, Is.EqualTo(2));
        Assert.That(World.HasComponent<EnA>(on), Is.False);
        EnableInvariants.Check(World);

        // toggling on a pending entity is allowed
        World.SetComponentEnabled<CleanupEn>(on, false);
        World.SetComponentEnabled<CleanupEn>(on, true);
        Assert.Throws<InvalidOperationException>(() => World.SetComponentEnabled<EnA>(on, false), "the non-cleanup component is gone");
        Assert.That(World.IsComponentEnabled<CleanupEn>(on), Is.True);
        EnableInvariants.Check(World);
    }

    [Test]
    public void QueriesOverPendingEntitiesHonourEnabledState()
    {
        var on = World.CreateEntity(new Position(), new CleanupEn(1));
        var off = World.CreateEntity(new Position(), new CleanupEn(2));
        var liveOff = World.CreateEntity(new Position(), new CleanupEn(3));
        World.SetComponentEnabled<CleanupEn>(off, false);
        World.SetComponentEnabled<CleanupEn>(liveOff, false);
        World.DestroyEntity(on);
        World.DestroyEntity(off);

        Assert.That(Count(World.Query().With<CleanupEn>().With<CleanupEntity>()), Is.EqualTo(1));
        Assert.That(Count(World.Query().WithDisabled<CleanupEn>().With<CleanupEntity>()), Is.EqualTo(1));
        Assert.That(Count(World.Query().WithDisabled<CleanupEn>()), Is.EqualTo(2));
        Assert.That(Count(World.Query().WithPresent<CleanupEn>().With<CleanupEntity>()), Is.EqualTo(2));
        Assert.That(Count(World.Query().WithPresent<CleanupEn>()), Is.EqualTo(3));
        Assert.That(Count(World.Query().With<CleanupEn>().WithOptions(QueryOptions.IgnoreEnabledState)), Is.EqualTo(3));
        Assert.That(Count(World.Query().With<CleanupEntity>().Without<CleanupEn>()), Is.EqualTo(1), "disabled counts as absent for Without");

        // the entity the cleanup system picks up is the one with the cleanup component enabled
        var q = World.Query().With<CleanupEn>().With<CleanupEntity>().Build();
        ulong* mask = stackalloc ulong[ChunkView.EnabledMaskWords];
        foreach (var chunk in q.GetChunkIterator())
        {
            bool useMask = chunk.GetEnabledMask(mask);
            Assert.That(useMask, Is.True);
            for (int i = 0; i < chunk.Count; i++)
                Assert.That(EnableOps.Get(mask, i), Is.EqualTo(chunk.Entities[i] == on));
        }
    }

    [Test]
    public void BulkDestroyAndRemoveFollowEnabledFilters()
    {
        var es = new Entity[1500];
        for (int i = 0; i < es.Length; i++)
        {
            es[i] = World.CreateEntity(new Position(i, 0, 0), new CleanupEn(i), new EnA(i));
            if (i % 3 == 0) World.SetComponentEnabled<EnA>(es[i], false);
            if (i % 5 == 0) World.SetComponentEnabled<CleanupEn>(es[i], false);
        }

        // only rows with EnA enabled are destroyed (per entity: the rows move to the cleanup archetype one by one)
        World.DestroyEntities(World.Query().With<EnA>().Build());
        for (int i = 0; i < es.Length; i++)
        {
            bool pending = i % 3 != 0;
            Assert.That(World.HasComponent<CleanupEntity>(es[i]), Is.EqualTo(pending));
            Assert.That(World.IsComponentEnabled<CleanupEn>(es[i]), Is.EqualTo(i % 5 != 0), $"entity {i}");
            Assert.That(World.GetComponent<CleanupEn>(es[i]).V, Is.EqualTo(i));
        }
        EnableInvariants.Check(World);
        CheckLocations();

        // the rest in bulk, whatever their enabled state (whole archetype: one run copy)
        World.DestroyEntities(World.Query().WithPresent<EnA>().Build());
        for (int i = 0; i < es.Length; i++)
        {
            Assert.That(World.HasComponent<CleanupEntity>(es[i]), Is.True);
            Assert.That(World.IsComponentEnabled<CleanupEn>(es[i]), Is.EqualTo(i % 5 != 0), $"entity {i}");
        }
        EnableInvariants.Check(World);
        Assert.That(World.EntityCount, Is.EqualTo(es.Length));

        // bulk remove of the last cleanup component frees only the rows the filter lets through
        World.RemoveComponent<CleanupEn>(World.Query().With<CleanupEn>().With<CleanupEntity>().Build());
        for (int i = 0; i < es.Length; i++) Assert.That(World.Exists(es[i]), Is.EqualTo(i % 5 == 0), $"entity {i}");
        Assert.That(World.EntityCount, Is.EqualTo(es.Length / 5));
        EnableInvariants.Check(World);
        CheckLocations();

        World.RemoveComponent<CleanupEn>(World.Query().WithDisabled<CleanupEn>().Build());
        Assert.That(World.EntityCount, Is.EqualTo(0));
        CheckLocations();
    }

    [Test]
    public void BulkAddIgnoresPendingRowsTheFilterSkips()
    {
        var pending = World.CreateEntity(new Position(), new CleanupEn(1));
        var liveOff = World.CreateEntity(new Position(), new CleanupEn(2));
        var liveOff2 = World.CreateEntity(new Position(), new CleanupEn(3), new TagA());
        World.SetComponentEnabled<CleanupEn>(liveOff, false);
        World.SetComponentEnabled<CleanupEn>(liveOff2, false);
        World.DestroyEntity(pending);

        // the pending archetype matches, but its only row has CleanupEn enabled and fails WithDisabled
        World.AddComponent(World.Query().WithDisabled<CleanupEn>().Without<TagA>().Build(), new Health(5));
        Assert.That(World.GetComponent<Health>(liveOff).Value, Is.EqualTo(5));
        Assert.That(World.HasComponent<Health>(pending), Is.False);

        World.SetComponentEnabled<CleanupEn>(pending, false);
        Assert.Throws<InvalidOperationException>(() => World.AddComponent<TagB>(World.Query().WithDisabled<CleanupEn>().Build()));
        Assert.That(World.HasComponent<TagB>(liveOff) || World.HasComponent<TagB>(liveOff2), Is.False, "checked before anything moves");

        // adding a cleanup component to the filtered rows, pending ones included, is fine
        World.AddComponent(World.Query().WithDisabled<CleanupEn>().Build(), new CleanupA(9));
        Assert.That(World.GetComponent<CleanupA>(pending).V, Is.EqualTo(9));
        Assert.That(World.GetComponent<CleanupA>(liveOff2).V, Is.EqualTo(9));
        Assert.That(World.HasComponent<CleanupEntity>(pending));
        EnableInvariants.Check(World);
    }

    [Test]
    public void DestroyFreesOtherBuffersAndKeepsCleanupBuffers()
    {
        WarmFreeStack(64);
        // make the archetypes and edges this test walks exist before measuring
        var warm = World.CreateEntity(new Position());
        World.AddBuffer<Elem>(warm);
        World.AddBuffer<CleanupElem>(warm);
        World.DestroyEntity(warm);
        World.RemoveComponent<CleanupElem>(warm);

        var e = World.CreateEntity(new Position(1, 2, 3));
        var other = World.AddBuffer<Elem>(e);
        for (int i = 0; i < 40; i++) other.Add(new Elem(i));
        var cb = World.AddBuffer<CleanupElem>(e);
        for (int i = 0; i < 30; i++) cb.Add(new CleanupElem(100 + i));
        cb = World.GetBuffer<CleanupElem>(e);
        other = World.GetBuffer<Elem>(e);
        CleanupElem* heap = cb.AsPointer();
        long otherHeap = HeapBytes(other), cleanupHeap = HeapBytes(cb);
        Assert.That(otherHeap, Is.GreaterThan(0));
        Assert.That(cleanupHeap, Is.GreaterThan(0));

        long before = NativeAllocator.DefaultLiveBytes;
        World.DestroyEntity(e);
        Assert.That(NativeAllocator.DefaultLiveBytes, Is.EqualTo(before - otherHeap), "only the non-cleanup buffer is freed");
        Assert.That(World.HasBuffer<Elem>(e), Is.False);
        var kept = World.GetBuffer<CleanupElem>(e);
        Assert.That(kept.AsPointer() == heap, Is.True, "the cleanup buffer keeps its heap block");
        Assert.That(kept.Length, Is.EqualTo(30));
        for (int i = 0; i < 30; i++) Assert.That(kept[i].V, Is.EqualTo(100 + i));

        World.DestroyEntity(e); // no-op, frees nothing
        Assert.That(NativeAllocator.DefaultLiveBytes, Is.EqualTo(before - otherHeap));

        // the cleanup buffer stays usable on the pending entity
        kept.Add(new CleanupElem(-1));
        Assert.That(World.GetBuffer<CleanupElem>(e)[30].V, Is.EqualTo(-1));
        cleanupHeap = HeapBytes(World.GetBuffer<CleanupElem>(e));

        long beforeFree = NativeAllocator.DefaultLiveBytes;
        World.RemoveComponent<CleanupElem>(e); // the last cleanup component: the entity and its buffer are freed
        Assert.That(World.Exists(e), Is.False);
        Assert.That(NativeAllocator.DefaultLiveBytes, Is.EqualTo(beforeFree - cleanupHeap));
        CheckLocations();
    }

    [Test]
    public void RemovingOneCleanupBufferOfSeveralFreesIt()
    {
        WarmFreeStack(64);
        var e = World.CreateEntity(new Position(), new CleanupA(1));
        var b = World.AddBuffer<CleanupElem>(e);
        for (int i = 0; i < 20; i++) b.Add(new CleanupElem(i));
        World.DestroyEntity(e);
        var warm = World.CreateEntity(new CleanupA(2));
        World.AddBuffer<CleanupElem>(warm);
        World.DestroyEntity(warm);
        World.RemoveComponent<CleanupElem>(warm); // makes the edge and the CleanupA + CleanupEntity archetype
        long heap = HeapBytes(World.GetBuffer<CleanupElem>(e));
        long before = NativeAllocator.DefaultLiveBytes;
        World.RemoveComponent<CleanupElem>(e);
        Assert.That(World.Exists(e), Is.True, "CleanupA still holds it");
        Assert.That(NativeAllocator.DefaultLiveBytes, Is.EqualTo(before - heap));
        World.RemoveComponent<CleanupA>(e);
        Assert.That(World.Exists(e), Is.False);
    }

    [Test]
    public void BulkDestroyAndRemoveWithBuffers()
    {
        WarmFreeStack(4096);
        var es = new Entity[3000];
        for (int i = 0; i < es.Length; i++)
        {
            es[i] = World.CreateEntity(new Position(i, 0, 0));
            var o = World.AddBuffer<Elem>(es[i]);
            for (int k = 0; k < i % 7; k++) o.Add(new Elem(k)); // spills past 4
            var c = World.AddBuffer<CleanupEnElem>(es[i]);
            for (int k = 0; k < i % 5; k++) c.Add(new CleanupEnElem { V = i * 10 + k }); // spills past 2
            if (i % 4 == 0) World.SetComponentEnabled<CleanupEnElem>(es[i], false);
        }
        long otherHeap = 0, cleanupHeap = 0;
        foreach (var e in es)
        {
            otherHeap += HeapBytes(World.GetBuffer<Elem>(e));
            cleanupHeap += HeapBytes(World.GetBuffer<CleanupEnElem>(e));
        }

        long before = NativeAllocator.DefaultLiveBytes;
        World.DestroyEntities(World.Query().With<Position>().Build());
        long afterDestroy = NativeAllocator.DefaultLiveBytes;
        // the cleanup archetype (and its chunks) is new, so only check that the other buffers' heap went away
        Assert.That(afterDestroy, Is.LessThanOrEqualTo(before - otherHeap + 64 * 1024));
        for (int i = 0; i < es.Length; i++)
        {
            Assert.That(World.HasBuffer<Elem>(es[i]), Is.False);
            var c = World.GetBuffer<CleanupEnElem>(es[i]);
            Assert.That(c.Length, Is.EqualTo(i % 5), $"entity {i}");
            for (int k = 0; k < c.Length; k++) Assert.That(c[k].V, Is.EqualTo(i * 10 + k));
            Assert.That(World.IsComponentEnabled<CleanupEnElem>(es[i]), Is.EqualTo(i % 4 != 0));
        }
        EnableInvariants.Check(World);
        CheckLocations();

        // free the enabled ones in bulk (per entity, since the filter skips rows), then the rest (whole archetype)
        World.RemoveComponent<CleanupEnElem>(World.Query().With<CleanupEnElem>().With<CleanupEntity>().Build());
        Assert.That(World.EntityCount, Is.EqualTo(es.Length / 4));
        World.RemoveComponent<CleanupEnElem>(World.Query().WithPresent<CleanupEnElem>().Build());
        Assert.That(World.EntityCount, Is.EqualTo(0));
        Assert.That(NativeAllocator.DefaultLiveBytes, Is.LessThanOrEqualTo(afterDestroy - cleanupHeap + 64 * 1024));
        CheckLocations();

        // exact accounting: the world's structures are all in place now, so a second round frees to the byte
        long baseline = NativeAllocator.DefaultLiveBytes;
        for (int i = 0; i < es.Length; i++)
        {
            es[i] = World.CreateEntity(new Position(i, 0, 0));
            var o = World.AddBuffer<Elem>(es[i]);
            for (int k = 0; k < i % 7; k++) o.Add(new Elem(k));
            var c = World.AddBuffer<CleanupEnElem>(es[i]);
            for (int k = 0; k < i % 5; k++) c.Add(new CleanupEnElem { V = k });
        }
        World.DestroyEntities(World.Query().With<Position>().Build());
        World.RemoveComponent<CleanupEnElem>(World.Query().WithPresent<CleanupEnElem>().Build());
        Assert.That(NativeAllocator.DefaultLiveBytes, Is.EqualTo(baseline));
    }

    [Test]
    public void CommandBufferEnableAndBufferCommandsOnPendingEntities()
    {
        var e = World.CreateEntity(new Position(), new CleanupEn(1), new EnA(2));
        World.AddBuffer<Elem>(e);
        World.AddBuffer<CleanupElem>(e);
        World.DestroyEntity(e);
        var ecb = World.CreateCommandBuffer();
        try
        {
            // in-place path (SetEnabled / Append only): cleanup components are fine
            ecb.SetComponentEnabled<CleanupEn>(e, false);
            ecb.AppendToBuffer(e, new CleanupElem(7));
            ecb.Playback(ref World);
            Assert.That(World.IsComponentEnabled<CleanupEn>(e), Is.False);
            Assert.That(World.GetBuffer<CleanupElem>(e)[0].V, Is.EqualTo(7));

            // non-cleanup components are gone: same errors as on any entity that lacks them
            ecb.SetComponentEnabled<EnA>(e, true);
            Assert.Throws<InvalidOperationException>(() => ecb.Playback(ref World));
            ecb.AppendToBuffer(e, new Elem(1));
            Assert.Throws<InvalidOperationException>(() => ecb.Playback(ref World));
            ecb.AddBuffer<Elem>(e);
            Assert.Throws<InvalidOperationException>(() => ecb.Playback(ref World));
            ecb.AddComponent(e, new EnA(3));
            Assert.Throws<InvalidOperationException>(() => ecb.Playback(ref World));
            Assert.That(World.GetArchetype(e).ComponentCount, Is.EqualTo(3), "CleanupEn, CleanupElem, CleanupEntity");

            // group path: enable, append and add of cleanup components on a pending entity
            ecb.SetComponentEnabled<CleanupEn>(e, true);
            ecb.AddBuffer<CleanupEnElem>(e);
            ecb.AppendToBuffer(e, new CleanupEnElem { V = 5 });
            ecb.SetComponentEnabled<CleanupEnElem>(e, false);
            ecb.AppendToBuffer(e, new CleanupElem(8));
            ecb.Playback(ref World);
            Assert.That(World.IsComponentEnabled<CleanupEn>(e), Is.True);
            Assert.That(World.IsComponentEnabled<CleanupEnElem>(e), Is.False);
            Assert.That(World.GetBuffer<CleanupEnElem>(e)[0].V, Is.EqualTo(5));
            Assert.That(World.GetBuffer<CleanupElem>(e).Length, Is.EqualTo(2));
            Assert.That(World.HasComponent<CleanupEntity>(e));
            EnableInvariants.Check(World);
        }
        finally { ecb.Dispose(); }
    }

    [Test]
    public void CommandBufferDestroyWalkKeepsEnableBitsAndCleanupBuffers()
    {
        WarmFreeStack(64);
        var e = World.CreateEntity(new Position(), new CleanupEn(1), new EnA(2));
        var other = World.AddBuffer<Elem>(e);
        for (int i = 0; i < 20; i++) other.Add(new Elem(i));
        var cb = World.AddBuffer<CleanupElem>(e);
        for (int i = 0; i < 20; i++) cb.Add(new CleanupElem(i));
        World.SetComponentEnabled<CleanupEn>(e, false);
        // warm the archetypes and chunks the playback lands in
        var warm = World.CreateEntity(new Position(), new CleanupEn(0), new EnA(0));
        World.AddBuffer<Elem>(warm);
        World.AddBuffer<CleanupElem>(warm);
        World.DestroyEntity(warm);

        var ecb = World.CreateCommandBuffer();
        try
        {
            ecb.AppendToBuffer(e, new Elem(99));            // dropped with the buffer
            ecb.SetComponentEnabled<EnA>(e, false);          // dropped with the column
            ecb.DestroyEntity(e);
            ecb.AppendToBuffer(e, new CleanupElem(20));      // after the destroy: allowed, kept
            ecb.Playback(ref World);
            Assert.That(World.Exists(e));
            Assert.That(World.HasBuffer<Elem>(e), Is.False);
            Assert.That(World.IsComponentEnabled<CleanupEn>(e), Is.False, "enable bit carried by the one move");
            var kept = World.GetBuffer<CleanupElem>(e);
            Assert.That(kept.Length, Is.EqualTo(21));
            for (int i = 0; i < 21; i++) Assert.That(kept[i].V, Is.EqualTo(i));
            Assert.That(ecb._data->LastMoves, Is.EqualTo(1));

            // destroy then remove the last cleanup component in one group: freed with every buffer
            // (round 0 builds the archetypes and edges of the walk, round 1 is measured)
            for (int round = 0; round < 2; round++)
            {
                var f = World.CreateEntity(new Position(), new CleanupEn(1));
                var fb = World.AddBuffer<CleanupElem>(f);
                for (int i = 0; i < 20; i++) fb.Add(new CleanupElem(i));
                var fo = World.AddBuffer<Elem>(f);
                for (int i = 0; i < 20; i++) fo.Add(new Elem(i));
                long heap = HeapBytes(World.GetBuffer<CleanupElem>(f)) + HeapBytes(World.GetBuffer<Elem>(f));
                long before = NativeAllocator.DefaultLiveBytes;
                ecb.DestroyEntity(f);
                ecb.SetComponentEnabled<CleanupEn>(f, false);
                ecb.RemoveComponent<CleanupEn>(f);
                ecb.RemoveComponent<CleanupElem>(f);
                ecb.Playback(ref World);
                Assert.That(World.Exists(f), Is.False);
                if (round == 1) Assert.That(NativeAllocator.DefaultLiveBytes, Is.EqualTo(before - heap));
                Assert.That(ecb._data->LastDestroys, Is.EqualTo(1));
            }

            // a non-cleanup enable change after the destroy in the same group throws
            var g = World.CreateEntity(new Position(), new CleanupEn(1), new EnA(2));
            ecb.DestroyEntity(g);
            ecb.SetComponentEnabled<EnA>(g, false);
            Assert.Throws<InvalidOperationException>(() => ecb.Playback(ref World));
            Assert.That(World.HasComponent<EnA>(g), "the failing group did not move the entity");
            EnableInvariants.Check(World);
        }
        finally { ecb.Dispose(); }
    }

    [Test]
    public void CommandBufferDeferredEntityWithCleanupBuffer()
    {
        var arch = World.GetOrCreateArchetype(P, ComponentType<Elem>.Value, ComponentType<CleanupElem>.Value, ComponentType<CleanupEn>.Value);
        var ecb = World.CreateCommandBuffer();
        try
        {
            Entity d = ecb.CreateEntity(arch);
            for (int i = 0; i < 10; i++)
            {
                ecb.AppendToBuffer(d, new Elem(i));
                ecb.AppendToBuffer(d, new CleanupElem(i));
            }
            ecb.SetComponentEnabled<CleanupEn>(d, false);
            ecb.DestroyEntity(d);
            ecb.Playback(ref World);
            Assert.That(World.EntityCount, Is.EqualTo(1));
            var q = World.Query().WithPresent<CleanupEn>().With<CleanupEntity>().Build();
            int seen = 0;
            foreach (var chunk in q.GetChunkIterator())
            {
                for (int r = 0; r < chunk.Count; r++)
                {
                    Entity e = chunk.Entities[r];
                    seen++;
                    Assert.That(World.HasBuffer<Elem>(e), Is.False, "created straight in the cleanup archetype");
                    Assert.That(World.GetBuffer<CleanupElem>(e).Length, Is.EqualTo(10));
                    Assert.That(World.IsComponentEnabled<CleanupEn>(e), Is.False);
                }
            }
            Assert.That(seen, Is.EqualTo(1));
            EnableInvariants.Check(World);
        }
        finally { ecb.Dispose(); }
    }

    /// <summary>Every row of every chunk points at an entity whose record points back at that row.</summary>
    void CheckLocations()
    {
        WorldData* w = World._data;
        int total = 0;
        for (int ai = 0; ai < w->ArchetypeCount; ai++)
        {
            ArchetypeData* a = w->Archetypes[ai];
            int count = 0;
            for (int ci = 0; ci < a->ChunkCount; ci++)
            {
                ChunkHeader* c = a->Chunks[ci];
                Assert.That(c->Archetype == a);
                if (ci < a->ChunkCount - 1) Assert.That(c->Count, Is.EqualTo(c->Capacity), "only the last chunk is partial");
                Assert.That(c->Count, Is.GreaterThan(0));
                int* ents = (int*)((byte*)c + a->EntityOffset);
                for (int r = 0; r < c->Count; r++)
                {
                    EntityRecord rec = w->Entities[ents[r]];
                    Assert.That(rec.Version, Is.GreaterThan(0));
                    Assert.That(rec.ChunkId, Is.EqualTo(c->ChunkId));
                    Assert.That(rec.Row, Is.EqualTo(r));
                }
                count += c->Count;
            }
            Assert.That(a->EntityCount, Is.EqualTo(count));
            if (a->IsCleanupEmpty != 0) Assert.That(count, Is.EqualTo(0));
            total += count;
        }
        Assert.That(total, Is.EqualTo(w->EntityCount));
    }
}
