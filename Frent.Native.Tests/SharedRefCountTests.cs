namespace Frent.Native.Tests;

// plain structs used as shared components through SharedComponentType<T> (nine types: one more than a query may filter on)
public struct Sf0 { public int V; }
public struct Sf1 { public int V; }
public struct Sf2 { public int V; }
public struct Sf3 { public int V; }
public struct Sf4 { public int V; }
public struct Sf5 { public int V; }
public struct Sf6 { public int V; }
public struct Sf7 { public int V; }
public struct Sf8 { public int V; }

/// <summary>Shared value reference counts, slot reuse, filters that follow their values, bulk ops and change filters.</summary>
public unsafe class SharedRefCountTests : WorldTest
{
    static ComponentType P => ComponentType<Position>.Value;
    static ComponentType H => ComponentType<Health>.Value;

    Entity[] Spawn(int n)
    {
        var es = new Entity[n];
        World.CreateEntities(World.GetOrCreateArchetype(P, H), es);
        for (int i = 0; i < n; i++) World.SetComponent(es[i], new Health(i));
        return es;
    }

    // ------------------------------------------------------------------ release and reuse

    [Test]
    public void ValueIsReleasedWhenTheLastEntityLeavesAndItsSlotIsReused()
    {
        var es = Spawn(3);
        World.AddSharedComponent(es[0], new Team(5));
        World.AddSharedComponent(es[1], new Team(5));
        World.AddSharedComponent(es[2], new Team(7));
        int i5 = World.GetSharedComponentIndex<Team>(es[0]);
        Archetype a5 = World.GetArchetype(es[0]);
        Assert.That(World.GetSharedValueCount<Team>(), Is.EqualTo(3));

        World.DestroyEntity(es[0]);
        Assert.That(World.GetSharedValueIndex(new Team(5)), Is.EqualTo(i5), "one entity still holds it");
        World.SetSharedComponent(es[1], new Team(7)); // the last holder moves away
        Assert.That(World.GetSharedValueIndex(new Team(5)), Is.EqualTo(-1));
        Assert.That(World.GetSharedValueCount<Team>(), Is.EqualTo(2));
        Assert.Throws<ArgumentOutOfRangeException>(() => World.GetSharedValue<Team>(i5));

        // the next new value takes the slot, and with it the archetype that names the index
        var e9 = World.CreateEntity(new Position(), new Health(9));
        World.AddSharedComponent(e9, new Team(9));
        Assert.That(World.GetSharedComponentIndex<Team>(e9), Is.EqualTo(i5));
        Assert.That(World.GetArchetype(e9), Is.EqualTo(a5));
        Assert.That(World.GetSharedComponent<Team>(e9).Id, Is.EqualTo(9));
        Assert.That(World.GetSharedValue<Team>(i5).Id, Is.EqualTo(9));
        Assert.That(World.GetSharedComponent<Team>(es[1]).Id, Is.EqualTo(7));
        Assert.That(World.GetSharedValueCount<Team>(), Is.EqualTo(3));
        foreach (ChunkView c in World.Query().WithSharedComponent<Team>().Build().GetChunkIterator())
            for (int r = 0; r < c.Count; r++)
                Assert.That(c.GetSharedComponent<Team>(SharedComponentType<Team>.Value).Id, Is.EqualTo(World.GetSharedComponent<Team>(c.Entities[r]).Id));
    }

    [Test]
    public void RemoveDestroyAllAndBulkSetReleaseValues()
    {
        var es = Spawn(1000);
        for (int i = 0; i < es.Length; i++) World.AddSharedComponent(es[i], new Team(1 + i % 4));
        Assert.That(World.GetSharedValueCount<Team>(), Is.EqualTo(5));
        // bulk set relabels chunks: the four old values lose their archetypes
        var all = World.Query().WithSharedComponent<Team>().Build();
        World.SetSharedComponent(all, new Team(42));
        Assert.That(World.GetSharedValueCount<Team>(), Is.EqualTo(2));
        for (int id = 1; id <= 4; id++) Assert.That(World.GetSharedValueIndex(new Team(id)), Is.EqualTo(-1));
        // remove by query
        World.RemoveSharedComponent<Team>(all);
        Assert.That(World.GetSharedValueCount<Team>(), Is.EqualTo(1));
        // add then destroy by query
        World.AddSharedComponent(World.Query().With(P).Build(), new Team(3));
        Assert.That(World.GetSharedValueCount<Team>(), Is.EqualTo(2));
        World.DestroyEntities(World.Query().With(P).Build());
        Assert.That(World.GetSharedValueCount<Team>(), Is.EqualTo(1));
        Assert.That(World.GetSharedValueIndex(new Team(3)), Is.EqualTo(-1));
    }

    [Test]
    public void OperationsThatMoveNothingLeaveNoValueBehind()
    {
        var es = Spawn(10);
        World.SetSharedComponent(World.Query().WithSharedComponent<Team>().Build(), new Team(11)); // matches nobody
        World.AddSharedComponent(World.Query().With<Velocity>().Build(), new Team(12));             // matches nobody
        Assert.That(World.GetSharedValueCount<Team>(), Is.EqualTo(1));
        Assert.That(World.GetSharedValueIndex(new Team(11)), Is.EqualTo(-1));
        Assert.That(World.GetSharedValueIndex(new Team(12)), Is.EqualTo(-1));

        // command buffer: intermediate values of one entity, add then remove, are released at playback
        var ecb = new EntityCommandBuffer(NativeAllocator.Default);
        ecb.AddSharedComponent(es[0], new Team(20));
        ecb.SetSharedComponent(es[0], new Team(21));
        ecb.AddSharedComponent(es[1], new Team(22));
        ecb.RemoveSharedComponent<Team>(es[1]);
        ecb.AddSharedComponent(es[2], new Team(23));
        ecb.Playback(ref World);
        ecb.Dispose();
        Assert.That(World.GetSharedValueIndex(new Team(20)), Is.EqualTo(-1));
        Assert.That(World.GetSharedValueIndex(new Team(22)), Is.EqualTo(-1));
        Assert.That(World.GetSharedComponent<Team>(es[0]).Id, Is.EqualTo(21));
        Assert.That(World.GetSharedComponent<Team>(es[2]).Id, Is.EqualTo(23));
        Assert.That(World.HasSharedComponent<Team>(es[1]), Is.False);
        Assert.That(World.GetSharedValueCount<Team>(), Is.EqualTo(3));
    }

    [Test]
    public void PinsKeepAValueUntilReleased()
    {
        int idx = World.InternSharedValue(new Team(8));
        Assert.That(World.GetSharedValueIndex(new Team(8)), Is.EqualTo(idx));
        var e = Spawn(1)[0];
        World.AddSharedComponent(e, new Team(8));
        World.DestroyEntity(e);
        Assert.That(World.GetSharedValueIndex(new Team(8)), Is.EqualTo(idx), "the pin keeps it");
        Assert.That(World.ReleaseSharedValue(new Team(8)), Is.True);
        Assert.That(World.GetSharedValueIndex(new Team(8)), Is.EqualTo(-1));
        Assert.That(World.ReleaseSharedValue(new Team(8)), Is.False);
        Assert.That(World.ReleaseSharedValue(new Team(0)), Is.False, "the default value has no pins");
        Assert.That(World.InternSharedValue(new Team(0)), Is.EqualTo(0));

        // two pins and an entity: released only when all three are gone
        World.InternSharedValue(new Team(9));
        World.InternSharedValue(new Team(9));
        var f = Spawn(1)[0];
        World.AddSharedComponent(f, new Team(9));
        World.ReleaseSharedValue(new Team(9));
        World.DestroyEntity(f);
        Assert.That(World.GetSharedValueIndex(new Team(9)), Is.Not.EqualTo(-1));
        World.ReleaseSharedValue(new Team(9));
        Assert.That(World.GetSharedValueIndex(new Team(9)), Is.EqualTo(-1));
    }

    [Test]
    public void StaleArchetypeHandleOfAReleasedValueThrows()
    {
        var e = Spawn(1)[0];
        World.AddSharedComponent(e, new Team(4));
        Archetype stale = World.GetArchetype(e);
        World.DestroyEntity(e);
        Assert.Throws<InvalidOperationException>(() => World.CreateEntity(stale));
        Assert.That(stale.EntityCount, Is.Zero);
    }

    [Test]
    public void ManyValuesChurnReusesSlots()
    {
        var es = Spawn(64);
        for (int round = 0; round < 200; round++)
            for (int i = 0; i < es.Length; i++) World.AddSharedComponent(es[i], new Team(round * 1000 + i)); // add, then set
        Assert.That(World.GetSharedValueCount<Team>(), Is.EqualTo(65));
        // the archetype count stays bounded: slots (and the archetypes named by them) are reused
        Assert.That(World.ArchetypeCount, Is.LessThan(200));
    }

    // ------------------------------------------------------------------ filters follow their values

    [Test]
    public void FilteredQueryFollowsItsValueThroughReleaseAndReuse()
    {
        var es = Spawn(300);
        for (int i = 0; i < es.Length; i++) World.AddSharedComponent(es[i], new Team(i % 3 + 1));
        var red = World.Query().With(P).WithSharedComponentFilter(new Team(2)).Build();
        var handle = World.Query().With(P).WithSharedComponent<Team>().Build();
        handle.SetSharedComponentFilter(new Team(2));
        Assert.That(red.CalculateEntityCount(), Is.EqualTo(100));
        Assert.That(handle.CalculateEntityCount(), Is.EqualTo(100));
        Assert.That(red.UpdateChunkCache(), Is.GreaterThan(0));

        // every Team(2) entity leaves: the value is released and the filters match nothing
        int i2 = World.GetSharedValueIndex(new Team(2));
        World.SetSharedComponent(red, new Team(3));
        Assert.That(World.GetSharedValueIndex(new Team(2)), Is.EqualTo(-1));
        Assert.That(red.CalculateEntityCount(), Is.Zero);
        Assert.That(red.UpdateChunkCache(), Is.Zero);
        Assert.That(handle.CalculateEntityCount(), Is.Zero);

        // another value takes the slot: the filter on Team(2) must not see it
        World.SetSharedComponent(es[0], new Team(50));
        Assert.That(World.GetSharedComponentIndex<Team>(es[0]), Is.EqualTo(i2));
        Assert.That(red.CalculateEntityCount(), Is.Zero);
        Assert.That(handle.CalculateEntityCount(), Is.Zero);
        var fifty = World.Query().With(P).WithSharedComponentFilter(new Team(50)).Build();
        Assert.That(fifty.CalculateEntityCount(), Is.EqualTo(1));

        // Team(2) comes back under a new index: both filters see it again
        World.SetSharedComponent(es[1], new Team(2));
        World.SetSharedComponent(es[2], new Team(2));
        Assert.That(World.GetSharedValueIndex(new Team(2)), Is.Not.EqualTo(i2));
        Assert.That(red.CalculateEntityCount(), Is.EqualTo(2));
        Assert.That(handle.CalculateEntityCount(), Is.EqualTo(2));
        Assert.That(red.UpdateChunkCache(), Is.EqualTo(1));
        int seen = 0;
        foreach (ChunkView c in red.GetChunkIterator())
        {
            Assert.That(c.GetSharedComponent<Team>(SharedComponentType<Team>.Value).Id, Is.EqualTo(2));
            seen += c.Count;
        }
        Assert.That(seen, Is.EqualTo(2));
        // switching the handle back to the value is the same variant
        handle.SetSharedComponentFilter(new Team(3));
        handle.SetSharedComponentFilter(new Team(2));
        Assert.That((nint)handle._query, Is.EqualTo((nint)World.Query().With(P).WithSharedComponent<Team>().Build().WithFilter(new Team(2))._query));
    }

    [Test]
    public void FilterOnAValueNobodyHasDoesNotInternIt()
    {
        Spawn(10);
        var q = World.Query().With(P).WithSharedComponent<Team>().Build();
        q.SetSharedComponentFilter(new Team(77));
        Assert.That(World.GetSharedValueIndex(new Team(77)), Is.EqualTo(-1));
        Assert.That(q.CalculateEntityCount(), Is.Zero);
        var b = World.Query().With(P).WithSharedComponentFilter(new Team(78)).Build();
        Assert.That(World.GetSharedValueIndex(new Team(78)), Is.EqualTo(-1), "Build releases the value the builder interned");
        Assert.That(World.GetSharedValueCount<Team>(), Is.EqualTo(1));
        var e = World.CreateEntity(new Position(), new Health(1));
        World.AddSharedComponent(e, new Team(77));
        World.AddSharedComponent(World.CreateEntity(new Position(), new Health(2)), new Team(78));
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(1));
        Assert.That(b.CalculateEntityCount(), Is.EqualTo(1));
        // repeated filters on absent values reuse their variant
        var q2 = World.Query().With(P).WithSharedComponent<Team>().Build();
        q2.SetSharedComponentFilter(new Team(1234));
        var first = (nint)q2._query;
        q2.SetSharedComponentFilter(new Team(1234));
        Assert.That((nint)q2._query, Is.EqualTo(first));
    }

    [Test]
    public void RawIndexFiltersNeedAValueInUse()
    {
        var e = Spawn(1)[0];
        World.AddSharedComponent(e, new Team(6));
        int idx = World.GetSharedComponentIndex<Team>(e);
        var desc = new QueryDesc().WithAll(P).WithSharedComponentFilter(SharedComponentType<Team>.Value, idx);
        var q = World.CreateQuery(desc);
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(1));
        World.DestroyEntity(e);
        Assert.Throws<ArgumentException>(() => World.CreateQuery(new QueryDesc().WithAll(H).WithSharedComponentFilter(SharedComponentType<Team>.Value, idx)));
        Assert.Throws<ArgumentException>(() => World.CreateQuery(new QueryDesc().WithAll(H).WithSharedComponentFilter(SharedComponentType<Team>.Value, 999)));
        Assert.That(q.CalculateEntityCount(), Is.Zero);
    }

    [Test]
    public void BuilderDetectsAValueReleasedBeforeBuild()
    {
        var e = Spawn(1)[0];
        var builder = World.Query().With(P).WithSharedComponentFilter(new Team(3));
        // an operation interns Team(3), moves nothing and releases it: the builder's index is gone
        World.SetSharedComponent(World.Query().With<Velocity>().WithSharedComponent<Team>().Build(), new Team(3));
        World.AddSharedComponent(e, new Team(4)); // takes the slot
        Assert.Throws<InvalidOperationException>(() => builder.Build());
    }

    [Test]
    public void UpToEightValueFilters()
    {
        var e = World.CreateEntity(new Position());
        var es = new[] { e, World.CreateEntity(new Position()) };
        foreach (var x in es)
        {
            World.AddSharedComponent(x, new Sf0 { V = 1 });
            World.AddSharedComponent(x, new Sf1 { V = 1 });
            World.AddSharedComponent(x, new Sf2 { V = 1 });
            World.AddSharedComponent(x, new Sf3 { V = 1 });
            World.AddSharedComponent(x, new Sf4 { V = 1 });
            World.AddSharedComponent(x, new Sf5 { V = 1 });
            World.AddSharedComponent(x, new Sf6 { V = 1 });
            World.AddSharedComponent(x, new Sf7 { V = 1 });
            World.AddSharedComponent(x, new Sf8 { V = 1 });
        }
        World.SetSharedComponent(es[1], new Sf7 { V = 2 });

        var b = World.Query().With(P)
            .WithSharedComponentFilter(new Sf0 { V = 1 }).WithSharedComponentFilter(new Sf1 { V = 1 })
            .WithSharedComponentFilter(new Sf2 { V = 1 }).WithSharedComponentFilter(new Sf3 { V = 1 })
            .WithSharedComponentFilter(new Sf4 { V = 1 }).WithSharedComponentFilter(new Sf5 { V = 1 })
            .WithSharedComponentFilter(new Sf6 { V = 1 }).WithSharedComponentFilter(new Sf7 { V = 1 });
        Assert.That(b.Desc.SharedFilterCount, Is.EqualTo(QueryDesc.MaxSharedFilters));
        Assert.Throws<InvalidOperationException>(() => b.WithSharedComponentFilter(new Sf8 { V = 1 }));
        Assert.That(b.Build().CalculateEntityCount(), Is.EqualTo(1));

        var h = World.Query().With(P).Build();
        h.AddSharedComponentFilter(new Sf7 { V = 2 });
        Assert.That(h.CalculateEntityCount(), Is.EqualTo(1));
        h.AddSharedComponentFilter(new Sf0 { V = 1 });
        h.AddSharedComponentFilter(new Sf1 { V = 1 });
        h.AddSharedComponentFilter(new Sf2 { V = 1 });
        h.AddSharedComponentFilter(new Sf3 { V = 1 });
        h.AddSharedComponentFilter(new Sf4 { V = 1 });
        h.AddSharedComponentFilter(new Sf5 { V = 1 });
        h.AddSharedComponentFilter(new Sf6 { V = 1 });
        Assert.That(h.CalculateEntityCount(), Is.EqualTo(1));
        h.AddSharedComponentFilter(new Sf7 { V = 1 }); // replaces the Sf7 filter
        Assert.That(h.CalculateEntityCount(), Is.EqualTo(1));
        Assert.That(World.GetComponent<Position>(e).X, Is.Zero);
        var copy = h;
        Assert.Throws<InvalidOperationException>(() => copy.AddSharedComponentFilter(new Sf8 { V = 1 }));
        h.SetSharedComponentFilter(new Sf0 { V = 1 }, new Sf1 { V = 1 }, new Sf8 { V = 1 });
        Assert.That(h.CalculateEntityCount(), Is.EqualTo(2));
        h.ResetFilter();
        Assert.That(h.CalculateEntityCount(), Is.EqualTo(2));
    }

    // ------------------------------------------------------------------ randomized model check

    [Test]
    public void RandomOpsKeepCountsValuesAndFiltersConsistent([Values(1, 2, 3)] int seed)
    {
        const int Values = 10;
        var rng = new Random(seed);
        var model = new Dictionary<Entity, int>(); // -1 = no Team
        var filters = new NativeQuery[Values + 1];
        for (int v = 0; v <= Values; v++)
        {
            filters[v] = World.Query().With(P).WithSharedComponent<Team>().Build();
            filters[v].SetSharedComponentFilter(new Team(v));
        }
        var arch = World.GetOrCreateArchetype(P, H);
        Entity Pick() => model.Keys.ElementAt(rng.Next(model.Count));

        for (int step = 0; step < 400; step++)
        {
            int op = rng.Next(8);
            if (op == 0 || model.Count < 8)
            {
                int n = rng.Next(1, 40);
                for (int i = 0; i < n; i++)
                {
                    var e = World.CreateEntity(arch);
                    int v = rng.Next(-1, Values + 1);
                    if (v >= 0) World.AddSharedComponent(e, new Team(v));
                    model[e] = v;
                }
            }
            else if (op == 1)
            {
                var e = Pick();
                World.DestroyEntity(e);
                model.Remove(e);
            }
            else if (op == 2)
            {
                var e = Pick();
                int v = rng.Next(0, Values + 1);
                World.AddSharedComponent(e, new Team(v));
                model[e] = v;
            }
            else if (op == 3)
            {
                var e = Pick();
                World.RemoveSharedComponent<Team>(e);
                model[e] = -1;
            }
            else if (op == 4)
            {
                int from = rng.Next(0, Values + 1), to = rng.Next(0, Values + 1);
                World.SetSharedComponent(filters[from], new Team(to));
                foreach (var e in model.Keys.ToArray()) if (model[e] == from) model[e] = to;
            }
            else if (op == 5)
            {
                int from = rng.Next(0, Values + 1);
                World.DestroyEntities(filters[from]);
                foreach (var e in model.Keys.ToArray()) if (model[e] == from) model.Remove(e);
            }
            else
            {
                var ecb = new EntityCommandBuffer(NativeAllocator.Default);
                int n = rng.Next(1, 20);
                var touched = new HashSet<Entity>();
                for (int i = 0; i < n && model.Count > 0; i++)
                {
                    var e = Pick();
                    if (!touched.Add(e)) continue;
                    int kind = rng.Next(4);
                    int v = rng.Next(0, Values + 1);
                    if (kind == 0) { ecb.AddSharedComponent(e, new Team(v)); ecb.AddSharedComponent(e, new Team((v + 1) % (Values + 1))); model[e] = (v + 1) % (Values + 1); }
                    else if (kind == 1 && model[e] >= 0) { ecb.SetSharedComponent(e, new Team(v)); model[e] = v; }
                    else if (kind == 2) { ecb.AddSharedComponent(e, new Team(v)); ecb.RemoveSharedComponent<Team>(e); model[e] = -1; }
                    else { ecb.DestroyEntity(e); model.Remove(e); }
                }
                ecb.Playback(ref World);
                ecb.Dispose();
            }

            // invariants
            var counts = new int[Values + 1];
            foreach (var kv in model) if (kv.Value >= 0) counts[kv.Value]++;
            int distinct = 1;
            for (int v = 1; v <= Values; v++) if (counts[v] > 0) distinct++;
            Assert.That(World.GetSharedValueCount<Team>(), Is.EqualTo(distinct), $"step {step}");
            for (int v = 0; v <= Values; v++)
            {
                Assert.That(filters[v].CalculateEntityCount(), Is.EqualTo(counts[v]), $"step {step} value {v}");
                if (v > 0) Assert.That(World.GetSharedValueIndex(new Team(v)) >= 0, Is.EqualTo(counts[v] > 0), $"step {step} value {v}");
            }
            if (step % 50 == 0)
                foreach (var kv in model)
                    if (kv.Value >= 0) Assert.That(World.GetSharedComponent<Team>(kv.Key).Id, Is.EqualTo(kv.Value));
                    else Assert.That(World.HasSharedComponent<Team>(kv.Key), Is.False);
        }
    }

    // ------------------------------------------------------------------ bulk add and set honour the change filter

    static NativeQuery Changed(NativeQuery q, uint since) => q.WithChangeVersion(since);

    [Test]
    public void BulkAddAndSetOnlyMoveRowsThatPassTheChangeFilter([Values(false, true)] bool set)
    {
        var es = Spawn(2000);
        int cap = World.GetArchetype(es[0]).ChunkCapacity;
        Assert.That(es.Length, Is.GreaterThan(2 * cap));
        if (set) for (int i = 0; i < es.Length; i++) World.AddSharedComponent(es[i], new Team(1));
        uint since = World.GlobalVersion;
        World.IncrementVersion();
        World.SetComponent(es[cap + 3], new Position(1, 1, 1)); // marks the second chunk only

        var q = Changed(World.Query().With(P).WithChangeFilter<Position>().Build(), since);
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(cap));
        if (set) World.SetSharedComponent(q, new Team(2));
        else World.AddSharedComponent(q, new Team(2));

        for (int i = 0; i < es.Length; i++)
        {
            bool moved = i >= cap && i < 2 * cap;
            if (moved) Assert.That(World.GetSharedComponent<Team>(es[i]).Id, Is.EqualTo(2), $"row {i}");
            else if (set) Assert.That(World.GetSharedComponent<Team>(es[i]).Id, Is.EqualTo(1), $"row {i}");
            else Assert.That(World.HasSharedComponent<Team>(es[i]), Is.False, $"row {i}");
            Assert.That(World.GetComponent<Health>(es[i]).Value, Is.EqualTo(i));
        }

        // nothing changed after a newer version: the bulk op is a no-op
        uint later = World.GlobalVersion;
        World.IncrementVersion();
        World.SetSharedComponent(Changed(World.Query().With(P).WithSharedComponent<Team>().WithChangeFilter<Position>().Build(), later), new Team(3));
        Assert.That(World.GetSharedValueIndex(new Team(3)), Is.EqualTo(-1));

        // every chunk changed: whole archetypes move
        for (int i = 0; i < es.Length; i += cap / 2) World.SetComponent(es[i], new Position(2, 2, 2));
        var all = Changed(World.Query().With(P).WithChangeFilter<Position>().Build(), later);
        World.AddSharedComponent(all, new Team(4));
        for (int i = 0; i < es.Length; i++) Assert.That(World.GetSharedComponent<Team>(es[i]).Id, Is.EqualTo(4));
    }

    [Test]
    public void UntypedBulkAddOfASharedTypeHonoursTheChangeFilter()
    {
        var es = Spawn(1000);
        int cap = World.GetArchetype(es[0]).ChunkCapacity;
        uint since = World.GlobalVersion;
        World.IncrementVersion();
        World.SetComponent(es[0], new Health(-1));
        var q = Changed(World.Query().With(P).WithChangeFilter<Health>().Build(), since);
        var team = new Team(6);
        World.AddComponent(q, SharedComponentType<Team>.Value, &team);
        int with = 0;
        for (int i = 0; i < es.Length; i++) if (World.HasSharedComponent<Team>(es[i])) with++;
        Assert.That(with, Is.EqualTo(Math.Min(cap, es.Length)));
        Assert.That(World.GetSharedComponent<Team>(es[0]).Id, Is.EqualTo(6));
    }

    [Test]
    public void BulkAddRespectsChangeAndEnabledFiltersTogether()
    {
        var a = World.GetOrCreateArchetype(P, H, ComponentType<EnA>.Value);
        var es = new Entity[1500];
        World.CreateEntities(a, es);
        int cap = a.ChunkCapacity;
        for (int i = 0; i < es.Length; i += 2) World.SetComponentEnabled<EnA>(es[i], false);
        uint since = World.GlobalVersion;
        World.IncrementVersion();
        World.SetComponent(es[1], new Position(1, 0, 0)); // chunk 0 changes
        var q = Changed(World.Query().With(P).With<EnA>().WithChangeFilter<Position>().Build(), since);
        World.AddSharedComponent(q, new Team(9));
        for (int i = 0; i < es.Length; i++)
        {
            bool expect = i < cap && (i & 1) == 1;
            Assert.That(World.HasSharedComponent<Team>(es[i]), Is.EqualTo(expect), $"row {i}");
        }
    }

    [Test]
    public void ChunkComponentBulkAddAndSetHonourTheChangeFilter()
    {
        var es = Spawn(2000);
        int cap = World.GetArchetype(es[0]).ChunkCapacity;
        uint since = World.GlobalVersion;
        World.IncrementVersion();
        for (int i = 0; i < es.Length; i += cap) World.SetComponent(es[i], new Position(1, 0, 0)); // every chunk changes
        // the whole archetype passes: one bulk move, and the value reaches every receiving chunk
        World.AddChunkComponent(Changed(World.Query().With(P).WithChangeFilter<Position>().Build(), since), new ChunkTick(5));
        for (int i = 0; i < es.Length; i++) Assert.That(World.GetChunkComponent<ChunkTick>(es[i]).Value, Is.EqualTo(5), $"row {i}");

        // set writes only the chunks the change filter lets through
        uint later = World.GlobalVersion;
        World.IncrementVersion();
        World.SetComponent(es[cap + 1], new Position(2, 0, 0));
        World.SetChunkComponent(Changed(World.Query().With(P).WithChangeFilter<Position>().Build(), later), new ChunkTick(6));
        for (int i = 0; i < es.Length; i++)
            Assert.That(World.GetChunkComponent<ChunkTick>(es[i]).Value, Is.EqualTo(i >= cap && i < 2 * cap ? 6 : 5), $"row {i}");
    }
}

public static class SharedQueryTestExtensions
{
    /// <summary>A copy of the handle filtered by one value.</summary>
    public static NativeQuery WithFilter<T>(this NativeQuery q, T value) where T : unmanaged
    {
        q.SetSharedComponentFilter(value);
        return q;
    }
}
