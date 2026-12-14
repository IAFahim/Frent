using System.Diagnostics;

namespace Frent.Native.Tests;

public struct Team : ISharedComponentData { public int Id; public Team(int id) => Id = id; }
public struct Lod { public int Level; public Lod(int level) => Level = level; }          // plain struct: shared via SharedComponentType<Lod>
public struct RenderKey : ISharedComponentData { public long Mesh; public int Material; public short Layer; public byte Flags; }
public struct EmptyShared : ISharedComponentData { }

public unsafe class SharedComponentTests : WorldTest
{
    static ComponentType TeamT => SharedComponentType<Team>.Value;
    static ComponentType LodT => SharedComponentType<Lod>.Value;
    static ComponentType P => ComponentType<Position>.Value;
    static ComponentType H => ComponentType<Health>.Value;
    static ComponentType Tick => ChunkComponentType<ChunkTick>.Value;

    Entity[] CreateNumbered(Archetype a, int count)
    {
        var es = new Entity[count];
        World.CreateEntities(a, es);
        for (int i = 0; i < count; i++) World.SetComponent(es[i], new Health(i));
        return es;
    }

    /// <summary>Entities with Position, Health = i and Team = i % teams.</summary>
    Entity[] CreateTeams(int count, int teams)
    {
        var es = CreateNumbered(World.GetOrCreateArchetype(P, H), count);
        for (int i = 0; i < count; i++) World.AddSharedComponent(es[i], new Team(i % teams));
        return es;
    }

    // ------------------------------------------------------------------ registration

    [Test]
    public void Registration()
    {
        Assert.That(TeamT.Kind, Is.EqualTo(ComponentKind.Shared));
        Assert.That(TeamT.IsShared && TeamT.IsTag && !TeamT.IsChunkComponent, Is.True);
        Assert.That((TeamT.Size, TeamT.ElementSize), Is.EqualTo((0, 4)));
        // ISharedComponentData: the plain registration is the shared one
        Assert.That(ComponentType<Team>.Value, Is.EqualTo(TeamT));
        // a plain struct gets a separate shared type index
        Assert.That(LodT.IsShared, Is.True);
        Assert.That(ComponentType<Lod>.Value.IsShared, Is.False);
        Assert.That(LodT, Is.Not.EqualTo(ComponentType<Lod>.Value));
        Assert.That(SharedComponentType<RenderKey>.Value.ElementSize, Is.EqualTo(sizeof(RenderKey)));
        Assert.That(SharedComponentType<EmptyShared>.Value.ElementSize, Is.EqualTo(0));
    }

    // ------------------------------------------------------------------ per entity

    [Test]
    public void AddSetGetRemoveOnOneEntity()
    {
        var e = World.CreateEntity(new Position(1, 2, 3), new Health(7));
        Assert.That(World.HasSharedComponent<Team>(e), Is.False);
        Assert.Throws<InvalidOperationException>(() => World.GetSharedComponent<Team>(e));
        Assert.Throws<InvalidOperationException>(() => World.SetSharedComponent(e, new Team(1)));
        Assert.Throws<InvalidOperationException>(() => World.GetSharedComponentIndex<Team>(e));

        World.AddSharedComponent(e, new Team(5));
        Assert.That(World.HasSharedComponent<Team>(e), Is.True);
        Assert.That(World.GetSharedComponent<Team>(e).Id, Is.EqualTo(5));
        int i5 = World.GetSharedComponentIndex<Team>(e);
        Assert.That(i5, Is.EqualTo(1));
        Assert.That(World.GetSharedValueIndex(new Team(5)), Is.EqualTo(i5));
        Assert.That(World.GetSharedValueCount<Team>(), Is.EqualTo(2));
        Assert.That(World.GetComponent<Position>(e).Y, Is.EqualTo(2));
        Assert.That(World.GetComponent<Health>(e).Value, Is.EqualTo(7));
        var a5 = World.GetArchetype(e);
        Assert.That(a5.Has(TeamT) && a5.Has(P) && a5.Has(H), Is.True);

        World.SetSharedComponent(e, new Team(9));
        Assert.That(World.GetSharedComponent<Team>(e).Id, Is.EqualTo(9));
        var a9 = World.GetArchetype(e);
        Assert.That(a9, Is.Not.EqualTo(a5), "a different value is a different archetype");
        Assert.That(a9.ComponentCount, Is.EqualTo(a5.ComponentCount));
        Assert.That(World.GetComponent<Health>(e).Value, Is.EqualTo(7));

        // unchanged value: no move
        World.SetSharedComponent(e, new Team(9));
        Assert.That(World.GetArchetype(e), Is.EqualTo(a9));
        // add with a value on a present shared component is a set; without a value it keeps it
        World.AddSharedComponent(e, new Team(5));
        Assert.That(World.GetArchetype(e), Is.EqualTo(a5));
        World.AddSharedComponent<Team>(e);
        Assert.That(World.GetSharedComponent<Team>(e).Id, Is.EqualTo(5));

        // plain component accessors refuse a shared type
        Assert.Throws<InvalidOperationException>(() => World.GetComponent<Team>(e));
        Assert.Throws<InvalidOperationException>(() => World.SetComponent(e, new Team(1)));
        Assert.Throws<InvalidOperationException>(() => World.TryGetComponent<Team>(e, out _));

        World.RemoveSharedComponent<Team>(e);
        Assert.That(World.HasSharedComponent<Team>(e), Is.False);
        Assert.That(World.GetArchetype(e), Is.EqualTo(World.GetOrCreateArchetype(P, H)));
        Assert.That(World.GetComponent<Position>(e).Z, Is.EqualTo(3));
        World.RemoveSharedComponent<Team>(e); // no-op

        // default value: index 0, no interning needed
        var d = World.CreateEntity(new Position(0, 0, 0));
        World.AddSharedComponent<Lod>(d);
        Assert.That(World.GetSharedComponentIndex<Lod>(d), Is.EqualTo(0));
        Assert.That(World.GetSharedComponent<Lod>(d).Level, Is.EqualTo(0));
        Assert.That(World.GetSharedValueCount<Lod>(), Is.EqualTo(1));
        World.AddSharedComponent(d, new Lod(0)); // the all-zero value is index 0 too
        Assert.That(World.GetSharedComponentIndex<Lod>(d), Is.EqualTo(0));

        World.DestroyEntity(e);
        Assert.Throws<InvalidOperationException>(() => World.GetSharedComponent<Team>(e));
        Assert.Throws<InvalidOperationException>(() => World.AddSharedComponent(e, new Team(1)));
        Assert.That(World.HasSharedComponent<Team>(e), Is.False);
    }

    [Test]
    public void AddWithValueIsOneMoveAndEdgesAreCached()
    {
        var a = World.GetOrCreateArchetype(P);
        var es = new Entity[4];
        World.CreateEntities(a, es);
        World.AddSharedComponent(es[0], new Team(3));
        int archetypes = World.ArchetypeCount;
        // direct edge P -> {P, Team=3}: no intermediate archetype at the default value was needed
        Assert.That(World.GetOrCreateArchetype(P, TeamT).EntityCount, Is.EqualTo(0));
        World.AddSharedComponent(es[1], new Team(3));
        World.SetSharedComponent(es[1], new Team(4));
        World.SetSharedComponent(es[1], new Team(3));
        World.SetSharedComponent(es[1], new Team(4));
        int after = World.ArchetypeCount;
        for (int i = 0; i < 20; i++) World.SetSharedComponent(es[1], new Team(3 + (i & 1)));
        Assert.That(World.ArchetypeCount, Is.EqualTo(after), "variant moves reuse cached archetypes and edges");
        Assert.That(after, Is.GreaterThanOrEqualTo(archetypes));
    }

    [Test]
    public void CreateEntityWithSharedValue()
    {
        var e = World.CreateEntity(new Position(1, 1, 1), new Team(8));
        Assert.That(World.GetSharedComponent<Team>(e).Id, Is.EqualTo(8));
        Assert.That(World.GetComponent<Position>(e).X, Is.EqualTo(1));
        var f = World.CreateEntity(new Team(8), new Position(2, 2, 2), new Health(3));
        Assert.That(World.GetSharedComponent<Team>(f).Id, Is.EqualTo(8));
        Assert.That(World.GetComponent<Health>(f).Value, Is.EqualTo(3));
        var g = World.CreateEntity(new Team(0));
        Assert.That(World.GetSharedComponentIndex<Team>(g), Is.EqualTo(0));
        var h = World.CreateEntity(new Position(3, 3, 3), new Team(2), new Health(4), new Velocity(1, 0, 0));
        Assert.That(World.GetSharedComponent<Team>(h).Id, Is.EqualTo(2));
        Assert.That(World.GetComponent<Velocity>(h).X, Is.EqualTo(1));
    }

    [Test]
    public void ValuesAreComparedBytewise()
    {
        var k1 = new RenderKey { Mesh = 1L << 40, Material = 3, Layer = 2, Flags = 1 };
        var k2 = new RenderKey { Mesh = 1L << 40, Material = 3, Layer = 2, Flags = 2 };
        var k1b = new RenderKey { Mesh = 1L << 40, Material = 3, Layer = 2, Flags = 1 };
        var a = World.CreateEntity(new Position(0, 0, 0));
        var b = World.CreateEntity(new Position(0, 0, 0));
        var c = World.CreateEntity(new Position(0, 0, 0));
        World.AddSharedComponent(a, k1);
        World.AddSharedComponent(b, k2);
        World.AddSharedComponent(c, k1b);
        Assert.That(World.GetArchetype(a), Is.EqualTo(World.GetArchetype(c)));
        Assert.That(World.GetArchetype(a), Is.Not.EqualTo(World.GetArchetype(b)));
        Assert.That(World.GetSharedComponent<RenderKey>(b).Flags, Is.EqualTo(2));
        Assert.That(World.GetSharedValueCount<RenderKey>(), Is.EqualTo(3));

        // an empty struct has only the default value
        World.AddSharedComponent(a, new EmptyShared());
        Assert.That(World.GetSharedComponentIndex<EmptyShared>(a), Is.EqualTo(0));
        Assert.That(World.GetSharedValueIndex(new EmptyShared()), Is.EqualTo(0));
    }

    [Test]
    public void PaddingBytesDoNotSplitEqualValues()
    {
        // RenderKey has one padding byte after Flags. Compilers that keep a struct's fields in registers store them one by
        // one and leave that byte as it was (seen with ahead-of-time 32-bit ARM builds), so equal values must not
        // depend on it.
        Assert.That(sizeof(RenderKey), Is.EqualTo(16));
        var clean = new RenderKey { Mesh = 7, Material = 3, Layer = 2, Flags = 1 };
        RenderKey dirty = clean;
        ((byte*)&dirty)[15] = 0xAB;
        var a = World.CreateEntity(new Position(0, 0, 0));
        var b = World.CreateEntity(new Position(0, 0, 0));
        World.AddSharedComponent(a, clean);
        World.AddSharedComponent(b, dirty);
        Assert.That(World.GetArchetype(a), Is.EqualTo(World.GetArchetype(b)));
        Assert.That(World.GetSharedComponentIndex<RenderKey>(a), Is.EqualTo(World.GetSharedComponentIndex<RenderKey>(b)));
        Assert.That(World.GetSharedValueIndex(dirty), Is.EqualTo(World.GetSharedValueIndex(clean)));
        Assert.That(World.Query().With<Position>().WithSharedComponentFilter(dirty).Build().CalculateEntityCount(), Is.EqualTo(2));
        var q = World.Query().With<Position>().With<RenderKey>().Build();
        q.SetSharedComponentFilter(dirty);
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(2));

        var zero = default(RenderKey);
        ((byte*)&zero)[15] = 0x5A; // still the default value
        Assert.That(World.GetSharedValueIndex(zero), Is.EqualTo(0));
    }

    // ------------------------------------------------------------------ grouping

    [Test]
    public void EqualValuesShareChunksDifferentValuesNever()
    {
        var es = CreateTeams(3000, 3);
        var all = World.Query().With(H).WithSharedComponent<Team>().Build();
        Assert.That(all.CalculateEntityCount(), Is.EqualTo(3000));
        Assert.That(all.CalculateArchetypeCount(), Is.EqualTo(3));
        int cap = World.GetArchetype(es[0]).ChunkCapacity;
        int perTeam = (1000 + cap - 1) / cap;
        Assert.That(all.CalculateChunkCount(), Is.EqualTo(3 * perTeam));

        foreach (var chunk in all.GetChunkIterator())
        {
            int team = chunk.GetSharedComponent<Team>().Id;
            int idx = chunk.GetSharedComponentIndex<Team>();
            Assert.That(chunk.GetSharedComponentIndex(TeamT), Is.EqualTo(idx));
            Assert.That(chunk.HasSharedComponent(TeamT) && !chunk.HasSharedComponent(LodT), Is.True);
            var h = chunk.GetComponents<Health>(H);
            for (int r = 0; r < chunk.Count; r++)
            {
                Assert.That(h[r].Value % 3, Is.EqualTo(team));
                Assert.That(World.GetSharedComponent<Team>(chunk.Entities[r]).Id, Is.EqualTo(team));
            }
        }
        for (int i = 0; i < es.Length; i++)
        {
            Assert.That(World.GetSharedComponent<Team>(es[i]).Id, Is.EqualTo(i % 3));
            Assert.That(World.GetComponent<Health>(es[i]).Value, Is.EqualTo(i));
        }
    }

    // ------------------------------------------------------------------ query filters

    struct RecordTeams : IChunkJob
    {
        public int* Seen;      // per team: rows visited
        public int* Chunks;
        public void Execute(in ChunkView chunk, int index)
        {
            int team = chunk.GetSharedComponent<Team>(SharedComponentType<Team>.Value).Id;
            Interlocked.Add(ref Seen[team], chunk.Count);
            Interlocked.Increment(ref *Chunks);
        }
    }

    struct CountPos : IForEach<Position>
    {
        public int N;
        public void Execute(ref Position p) => N++;
    }

    [Test]
    public void FilterSkipsChunksOfOtherValues()
    {
        var es = CreateTeams(3000, 3);
        int cap = World.GetArchetype(es[0]).ChunkCapacity;
        int perTeam = (1000 + cap - 1) / cap;

        var q = World.Query().With(P).WithSharedComponentFilter(new Team(1)).Build();
        Assert.That(q.HasSharedComponentFilter, Is.True);
        Assert.That(q.Desc.SharedFilterCount, Is.EqualTo(1));
        Assert.That(q.Desc.GetSharedFilterValue(0), Is.EqualTo(World.GetSharedValueIndex(new Team(1))));
        Assert.That(q.CalculateArchetypeCount(), Is.EqualTo(1));
        Assert.That(q.CalculateChunkCount(), Is.EqualTo(perTeam));
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(1000));

        int* seen = stackalloc int[3];
        int chunks = 0;
        var job = new RecordTeams { Seen = seen, Chunks = &chunks };
        q.RunChunks(ref job);
        Assert.That((seen[0], seen[1], seen[2], chunks), Is.EqualTo((0, 1000, 0, perTeam)));

        var fe = new CountPos();
        q.ForEach<CountPos, Position>(ref fe);
        Assert.That(fe.N, Is.EqualTo(1000));

        // the same description dedupes to the same cached query; a different value is a different one
        var q2 = World.Query().WithSharedComponentFilter(new Team(1)).With(P).Build();
        Assert.That((nint)q2._query, Is.EqualTo((nint)q._query));
        var q3 = World.Query().With(P).WithSharedComponentFilter(new Team(2)).Build();
        Assert.That((nint)q3._query, Is.Not.EqualTo((nint)q._query));
        Assert.That(q3.CalculateEntityCount(), Is.EqualTo(1000));

        // Without / plain With of the shared type
        Assert.That(World.Query().With(P).WithoutSharedComponent<Team>().Build().CalculateEntityCount(), Is.EqualTo(0));
        Assert.That(World.Query().With(P).WithSharedComponent<Team>().Build().CalculateEntityCount(), Is.EqualTo(3000));
        // DestroyAll on a filtered query destroys only that value
        q3.DestroyAll();
        Assert.That(World.EntityCount, Is.EqualTo(2000));
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(1000));
        for (int i = 0; i < es.Length; i++) Assert.That(World.Exists(es[i]), Is.EqualTo(i % 3 != 2));
    }

    [Test]
    public void FilterOnValueNotInternedYetMatchesLater()
    {
        var es = CreateTeams(100, 2);
        var q = World.Query().With(P).WithSharedComponent<Team>().Build();
        Assert.That(World.GetSharedValueIndex(new Team(42)), Is.EqualTo(-1));
        q.SetSharedComponentFilter(new Team(42));
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(0));
        Assert.That(q.CalculateChunkCount(), Is.EqualTo(0));
        Assert.That(q.UpdateChunkCache(), Is.EqualTo(0));

        // entities with the value appear later (new archetype): the filtered query picks them up
        World.SetSharedComponent(es[3], new Team(42));
        World.AddSharedComponent(World.CreateEntity(new Position(0, 0, 0)), new Team(42));
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(2));
        Assert.That(q.UpdateChunkCache(), Is.EqualTo(2));

        // a builder query created before any archetype with the value
        var b = World.Query().WithSharedComponentFilter(new Team(77)).Build();
        Assert.That(b.CalculateEntityCount(), Is.EqualTo(0));
        World.CreateEntity(new Team(77));
        World.CreateEntity(new Health(1), new Team(77));
        Assert.That(b.CalculateEntityCount(), Is.EqualTo(2));
        Assert.That(b.CalculateArchetypeCount(), Is.EqualTo(2));
    }

    struct SumHealth : IChunkJob
    {
        public ComponentType Health;
        public long* Sum;
        public int Team;
        public int* Wrong;
        public void Execute(in ChunkView chunk, int index)
        {
            if (chunk.GetSharedComponent<Team>(SharedComponentType<Team>.Value).Id != Team) Interlocked.Increment(ref *Wrong);
            var h = chunk.GetComponents<Health>(Health);
            long s = 0;
            for (int i = 0; i < chunk.Count; i++) s += h[i].Value;
            Interlocked.Add(ref *Sum, s);
        }
    }

    [Test]
    public void SetAndResetFilterOnExistingQueryWithChunkCacheAndParallel()
    {
        var es = CreateTeams(4000, 4);
        int cap = World.GetArchetype(es[0]).ChunkCapacity;
        int perTeam = (1000 + cap - 1) / cap;
        var q = World.Query().With(H).WithSharedComponent<Team>().Build();
        var unfiltered = q; // a copy keeps the unfiltered query
        QueryData* baseQ = q._query;
        Assert.That(q.UpdateChunkCache(), Is.EqualTo(4 * perTeam));

        for (int t = 0; t < 4; t++)
        {
            q.SetSharedComponentFilter(new Team(t));
            Assert.That(q.HasSharedComponentFilter, Is.True);
            int n = q.UpdateChunkCache();
            Assert.That(n, Is.EqualTo(perTeam));
            for (int c = 0; c < n; c++) Assert.That(q.GetChunk(c).GetSharedComponent<Team>().Id, Is.EqualTo(t));

            long sum = 0;
            int wrong = 0;
            q.ScheduleParallel(new SumHealth { Health = H, Sum = &sum, Team = t, Wrong = &wrong }, ScheduleOptions.Threads(4, 1));
            long expected = 0;
            for (int i = t; i < 4000; i += 4) expected += i;
            Assert.That((sum, wrong), Is.EqualTo((expected, 0)));
            Assert.That(q.CalculateEntityCount(), Is.EqualTo(1000));
        }

        // switching back to a value used before reuses its variant (no re-match, own cache)
        q.SetSharedComponentFilter(new Team(1));
        QueryData* v1 = q._query;
        q.SetSharedComponentFilter(new Team(2));
        q.SetSharedComponentFilter(new Team(1));
        Assert.That((nint)q._query, Is.EqualTo((nint)v1));
        Assert.That(q.CalculateChunkCount(), Is.EqualTo(perTeam));

        // other handles are unaffected
        Assert.That(unfiltered.CalculateEntityCount(), Is.EqualTo(4000));
        Assert.That(World.Query().With(H).WithSharedComponent<Team>().Build().CalculateEntityCount(), Is.EqualTo(4000));

        q.ResetFilter();
        Assert.That((nint)q._query, Is.EqualTo((nint)baseQ));
        Assert.That(q.HasSharedComponentFilter, Is.False);
        Assert.That(q.UpdateChunkCache(), Is.EqualTo(4 * perTeam));
        long all = 0;
        int dummy = 0;
        q.ScheduleParallel(new SumHealth { Health = H, Sum = &all, Team = -1, Wrong = &dummy }, ScheduleOptions.Threads(4, 1));
        Assert.That(all, Is.EqualTo(3999L * 4000 / 2));

        // structural changes after a filter was set: the variant's cache refreshes
        q.SetSharedComponentFilter(new Team(3));
        Assert.That(q.UpdateChunkCache(), Is.EqualTo(perTeam));
        for (int i = 0; i < 4000; i += 4) World.SetSharedComponent(es[i], new Team(3));
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(2000));
        Assert.That(q.UpdateChunkCache(), Is.EqualTo((2000 + cap - 1) / cap));
        // reset on a builder-filtered query drops the build-time filter too
        var b = World.Query().With(H).WithSharedComponentFilter(new Team(3)).Build();
        Assert.That(b.CalculateEntityCount(), Is.EqualTo(2000));
        b.ResetFilter();
        Assert.That(b.CalculateEntityCount(), Is.EqualTo(4000));
    }

    [Test]
    public void VariantCachesRefreshWithTheirBaseQuery()
    {
        CreateTeams(300, 3);
        var q = World.Query().With(H).WithSharedComponent<Team>().Build();
        q.SetSharedComponentFilter(new Team(2));
        var filtered = q;
        q.ResetFilter();
        Assert.That(filtered._query->FlatCount, Is.EqualTo(0), "no cache built yet");
        SharedOps.UpdateVariantCaches(World._data, q._query); // what the system scheduler does before a run
        Assert.That(filtered.CachedChunkCount, Is.EqualTo(1));
        Assert.That(filtered.GetChunk(0).GetSharedComponent<Team>().Id, Is.EqualTo(2));
    }

    [Test]
    public void TwoSharedTypesWithTwoFilters()
    {
        var a = World.GetOrCreateArchetype(P, H);
        var es = CreateNumbered(a, 600);
        for (int i = 0; i < es.Length; i++)
        {
            World.AddSharedComponent(es[i], new Team(i % 3));
            World.AddSharedComponent(es[i], new Lod(i % 2));
        }
        Assert.That(World.GetSharedComponent<Lod>(es[5]).Level, Is.EqualTo(1));
        Assert.That(World.GetSharedComponent<Team>(es[5]).Id, Is.EqualTo(2));

        var q = World.Query().With(P).WithSharedComponent<Team>().WithSharedComponent<Lod>().Build();
        Assert.That(q.CalculateArchetypeCount(), Is.EqualTo(6));
        q.SetSharedComponentFilter(new Team(2), new Lod(1));
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(100));
        foreach (var ch in q.GetChunkIterator())
        {
            Assert.That(ch.GetSharedComponent<Team>().Id, Is.EqualTo(2));
            Assert.That(ch.GetSharedComponent<Lod>().Level, Is.EqualTo(1));
        }
        // the other argument order is the same filter
        var q2 = World.Query().With(P).WithSharedComponent<Team>().WithSharedComponent<Lod>().Build();
        q2.SetSharedComponentFilter(new Lod(1), new Team(2));
        Assert.That((nint)q2._query, Is.EqualTo((nint)q._query));
        // builder with both filters, either order, dedupes
        var b1 = World.Query().With(P).WithSharedComponentFilter(new Team(0)).WithSharedComponentFilter(new Lod(0)).Build();
        var b2 = World.Query().WithSharedComponentFilter(new Lod(0)).With(P).WithSharedComponentFilter(new Team(0)).Build();
        Assert.That((nint)b1._query, Is.EqualTo((nint)b2._query));
        Assert.That(b1.CalculateEntityCount(), Is.EqualTo(100));
        // a single filter replaces both
        q.SetSharedComponentFilter(new Lod(0));
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(300));
        // a filter on the same type twice replaces the value; a third type is fine (up to MaxSharedFilters)
        var b3 = World.Query().WithSharedComponentFilter(new Team(0)).WithSharedComponentFilter(new Team(1)).Build();
        Assert.That(b3.CalculateEntityCount(), Is.EqualTo(200));
        var b4 = World.Query().WithSharedComponentFilter(new Team(0)).WithSharedComponentFilter(new Lod(0)).WithSharedComponentFilter(new RenderKey()).Build();
        Assert.That(b4.CalculateEntityCount(), Is.EqualTo(0)); // nobody has RenderKey
        var desc = new QueryDesc();
        Assert.Throws<ArgumentException>(() => desc.AddSharedComponentFilter(P, 0));
    }

    [Test]
    public void PlainStructAsSharedAndRegularComponentAtOnce()
    {
        var e = World.CreateEntity(new Lod(4));                       // regular per-entity component
        World.AddSharedComponent(e, new Lod(9));                      // and the shared one
        Assert.That(World.GetComponent<Lod>(e).Level, Is.EqualTo(4));
        Assert.That(World.GetSharedComponent<Lod>(e).Level, Is.EqualTo(9));
        World.GetComponent<Lod>(e).Level = 5;
        World.SetSharedComponent(e, new Lod(10));
        Assert.That(World.GetComponent<Lod>(e).Level, Is.EqualTo(5));
        Assert.That(World.GetSharedComponent<Lod>(e).Level, Is.EqualTo(10));
        World.RemoveSharedComponent<Lod>(e);
        Assert.That(World.HasComponent<Lod>(e) && !World.HasSharedComponent<Lod>(e), Is.True);
        // ISharedComponentData through the generic AddComponent paths
        World.AddComponent(e, new Team(6));
        Assert.That(World.GetSharedComponent<Team>(e).Id, Is.EqualTo(6));
        World.AddComponent(e, TeamT, null);
        Assert.That(World.GetSharedComponent<Team>(e).Id, Is.EqualTo(6));
        var t = new Team(7);
        World.AddComponent(e, TeamT, &t);
        Assert.That(World.GetSharedComponent<Team>(e).Id, Is.EqualTo(7));
        World.RemoveComponent<Team>(e);
        Assert.That(World.HasSharedComponent<Team>(e), Is.False);
    }

    // ------------------------------------------------------------------ bulk by query

    [Test]
    public void BulkSetRelabelsWholeChunks()
    {
        var es = CreateTeams(2000, 2);
        var a0 = World.GetArchetype(es[0]);
        int chunks0 = a0.ChunkCount;
        // remember the chunk of every full chunk's first entity
        var before = new nint[chunks0];
        for (int c = 0; c < chunks0; c++) before[c] = (nint)a0.GetChunk(c)._chunk;

        var q = World.Query().With(P).WithSharedComponentFilter(new Team(0)).Build();
        World.SetSharedComponent(q, new Team(5));
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(0));
        var a5 = World.GetArchetype(es[0]);
        Assert.That(a5.EntityCount, Is.EqualTo(1000));
        Assert.That(a0.EntityCount, Is.EqualTo(0));
        // same-layout move: the chunks themselves were handed over (no row copied)
        Assert.That(a5.ChunkCount, Is.EqualTo(chunks0));
        for (int c = 0; c < chunks0; c++) Assert.That((nint)a5.GetChunk(c)._chunk, Is.EqualTo(before[c]));
        for (int i = 0; i < es.Length; i++)
        {
            Assert.That(World.GetSharedComponent<Team>(es[i]).Id, Is.EqualTo(i % 2 == 0 ? 5 : 1));
            Assert.That(World.GetComponent<Health>(es[i]).Value, Is.EqualTo(i));
        }

        // set on an unfiltered query: archetypes without the type are skipped, the others all get the value
        var plain = World.CreateEntity(new Position(0, 0, 0));
        var all = World.Query().With(P).Build();
        World.SetSharedComponent(all, new Team(7));
        Assert.That(World.HasSharedComponent<Team>(plain), Is.False);
        for (int i = 0; i < es.Length; i++) Assert.That(World.GetSharedComponent<Team>(es[i]).Id, Is.EqualTo(7));
        Assert.That(World.GetArchetype(es[0]).EntityCount, Is.EqualTo(2000));
        // both partial tail chunks merged: at most one partial chunk
        var a7 = World.GetArchetype(es[0]);
        int partial = 0;
        for (int c = 0; c < a7.ChunkCount; c++) if (a7.GetChunk(c).Count < a7.ChunkCapacity) partial++;
        Assert.That(partial, Is.LessThanOrEqualTo(1));
    }

    [Test]
    public void BulkAddAndRemoveByQuery()
    {
        var a = World.GetOrCreateArchetype(P, H);
        var es = CreateNumbered(a, 1500);
        var hasTeam = World.CreateEntity(new Position(0, 0, 0), new Team(1));
        var q = World.Query().With(P).Build();
        World.AddSharedComponent(q, new Team(2));
        for (int i = 0; i < es.Length; i++)
        {
            Assert.That(World.GetSharedComponent<Team>(es[i]).Id, Is.EqualTo(2));
            Assert.That(World.GetComponent<Health>(es[i]).Value, Is.EqualTo(i));
        }
        Assert.That(World.GetSharedComponent<Team>(hasTeam).Id, Is.EqualTo(2), "add on a present shared component sets it");
        // add without a value: entities that have it keep it, others get the default
        var fresh = World.CreateEntity(new Position(0, 0, 0));
        World.AddSharedComponent<Team>(q);
        Assert.That(World.GetSharedComponentIndex<Team>(fresh), Is.EqualTo(0));
        Assert.That(World.GetSharedComponent<Team>(es[0]).Id, Is.EqualTo(2));
        // untyped bulk add goes through the same path
        var lod = new Lod(3);
        World.AddComponent(q, LodT, &lod);
        Assert.That(World.GetSharedComponent<Lod>(es[7]).Level, Is.EqualTo(3));

        World.RemoveSharedComponent<Team>(q);
        Assert.That(World.Query().WithSharedComponent<Team>().Build().CalculateEntityCount(), Is.EqualTo(0));
        Assert.That(World.GetComponent<Health>(es[1499]).Value, Is.EqualTo(1499));
        Assert.That(World.GetSharedComponent<Lod>(es[1499]).Level, Is.EqualTo(3));
    }

    [Test]
    public void BulkSetRespectsEnabledStateFilter()
    {
        var en = ComponentType<EnA>.Value;
        var a = World.GetOrCreateArchetype(P, H, en);
        var es = CreateNumbered(a, 500);
        for (int i = 0; i < es.Length; i++) World.AddSharedComponent(es[i], new Team(1));
        for (int i = 0; i < es.Length; i += 2) World.SetComponentEnabled<EnA>(es[i], false);

        var q = World.Query().With(en).WithSharedComponent<Team>().Build(); // only rows with EnA enabled
        World.SetSharedComponent(q, new Team(2));
        for (int i = 0; i < es.Length; i++)
        {
            Assert.That(World.GetSharedComponent<Team>(es[i]).Id, Is.EqualTo(i % 2 == 0 ? 1 : 2));
            Assert.That(World.IsComponentEnabled<EnA>(es[i]), Is.EqualTo(i % 2 == 1));
            Assert.That(World.GetComponent<Health>(es[i]).Value, Is.EqualTo(i));
        }
        // the filtered query counts per row
        q.SetSharedComponentFilter(new Team(1));
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(0));
        Assert.That(q.CalculateEntityCountWithoutFiltering(), Is.EqualTo(250));
        q.SetSharedComponentFilter(new Team(2));
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(250));

        // bulk add with a partial filter
        var plain = World.GetOrCreateArchetype(P, en);
        var ps = new Entity[10];
        World.CreateEntities(plain, ps);
        World.SetComponentEnabled<EnA>(ps[3], false);
        World.AddSharedComponent(World.Query().With(en).Without(TeamT).Build(), new Team(9));
        for (int i = 0; i < ps.Length; i++) Assert.That(World.HasSharedComponent<Team>(ps[i]), Is.EqualTo(i != 3));
        Assert.That(World.GetSharedComponent<Team>(ps[0]).Id, Is.EqualTo(9));
    }

    [Test]
    public void SharedValueChangeKeepsEnabledBits()
    {
        var e = World.CreateEntity(new Position(0, 0, 0), new EnA(3), new Team(1));
        World.SetComponentEnabled<EnA>(e, false);
        World.SetSharedComponent(e, new Team(2));
        Assert.That(World.IsComponentEnabled<EnA>(e), Is.False);
        Assert.That(World.GetComponent<EnA>(e).V, Is.EqualTo(3));
        var q = World.Query().With<EnA>().WithSharedComponentFilter(new Team(2)).Build();
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(0));
        World.SetComponentEnabled<EnA>(e, true);
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(1));
    }

    // ------------------------------------------------------------------ shared + chunk components

    [Test]
    public void ValueChangeInheritsChunkComponentValues()
    {
        var a = World.GetOrCreateArchetype(P, H, Tick);
        var es = CreateNumbered(a, 10);
        for (int i = 0; i < es.Length; i++) World.AddSharedComponent(es[i], new Team(1));
        World.SetChunkComponent(es[0], new ChunkTick(42));
        // a single entity moves to a new chunk of the other value: the new chunk inherits the source chunk's value
        World.SetSharedComponent(es[3], new Team(2));
        Assert.That(World.GetChunkComponent<ChunkTick>(es[3]).Value, Is.EqualTo(42));
        World.SetChunkComponent(es[3], new ChunkTick(7));
        Assert.That(World.GetChunkComponent<ChunkTick>(es[0]).Value, Is.EqualTo(42));
        // joining an existing chunk keeps that chunk's value
        World.SetSharedComponent(es[4], new Team(2));
        Assert.That(World.GetChunkComponent<ChunkTick>(es[4]).Value, Is.EqualTo(7));

        // bulk set relabels the chunks of team 1, keeping their value
        World.SetSharedComponent(World.Query().WithSharedComponentFilter(new Team(1)).Build(), new Team(3));
        Assert.That(World.GetSharedComponent<Team>(es[0]).Id, Is.EqualTo(3));
        Assert.That(World.GetChunkComponent<ChunkTick>(es[0]).Value, Is.EqualTo(42));
        Assert.That(World.GetChunkComponent<ChunkTick>(es[9]).Value, Is.EqualTo(42));
        // chunk components and shared filters in one query
        var q = World.Query().WithChunkComponent<ChunkTick>().WithSharedComponentFilter(new Team(2)).Build();
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(2));
        foreach (var ch in q.GetChunkIterator()) Assert.That(ch.GetChunkComponent<ChunkTick>(Tick).Value, Is.EqualTo(7));
    }

    // ------------------------------------------------------------------ command buffers

    [Test]
    public void CommandBufferAddSetRemoveAndGrouping()
    {
        var es = CreateNumbered(World.GetOrCreateArchetype(P, H), 6);
        var ecb = World.CreateCommandBuffer();
        try
        {
            ecb.AddSharedComponent(es[0], new Team(1));
            ecb.AddSharedComponent<Team>(es[1]);
            ecb.AddSharedComponent(es[2], new Team(4));
            ecb.Playback(ref World);
            Assert.That(World.GetSharedComponent<Team>(es[0]).Id, Is.EqualTo(1));
            Assert.That(World.GetSharedComponentIndex<Team>(es[1]), Is.EqualTo(0));
            Assert.That(World.GetSharedComponent<Team>(es[2]).Id, Is.EqualTo(4));
            Assert.That(ecb._data->LastMoves, Is.EqualTo(3));

            // several commands on one entity: one physical move at the end
            ecb.AddSharedComponent(es[3], new Team(1));
            ecb.SetSharedComponent(es[3], new Team(2));
            ecb.AddComponent(es[3], new Velocity(1, 2, 3));
            ecb.AddSharedComponent(es[3], new Lod(5));
            ecb.SetSharedComponent(es[3], new Team(3));
            ecb.SetComponent(es[3], new Health(33));
            ecb.Playback(ref World);
            Assert.That(ecb._data->LastMoves, Is.EqualTo(1));
            Assert.That(World.GetSharedComponent<Team>(es[3]).Id, Is.EqualTo(3));
            Assert.That(World.GetSharedComponent<Lod>(es[3]).Level, Is.EqualTo(5));
            Assert.That(World.GetComponent<Velocity>(es[3]).Y, Is.EqualTo(2));
            Assert.That(World.GetComponent<Health>(es[3]).Value, Is.EqualTo(33));
            Assert.That(World.GetComponent<Position>(es[3]).X, Is.EqualTo(0));

            // set then back to the original value: no move at all
            ecb.SetSharedComponent(es[0], new Team(9));
            ecb.SetSharedComponent(es[0], new Team(1));
            ecb.Playback(ref World);
            Assert.That(ecb._data->LastMoves, Is.EqualTo(0));
            Assert.That(World.GetSharedComponent<Team>(es[0]).Id, Is.EqualTo(1));

            // a set-only buffer of shared commands still moves (no in-place fast path)
            ecb.SetSharedComponent(es[0], new Team(4));
            ecb.Playback(ref World);
            Assert.That(World.GetArchetype(es[0]), Is.EqualTo(World.GetArchetype(es[2])));

            // remove, remove + add back (default), add on present without value keeps it
            ecb.RemoveSharedComponent<Team>(es[0]);
            ecb.RemoveSharedComponent<Team>(es[2]);
            ecb.AddSharedComponent<Team>(es[2]);
            ecb.AddSharedComponent<Team>(es[3]);
            ecb.Playback(ref World);
            Assert.That(World.HasSharedComponent<Team>(es[0]), Is.False);
            Assert.That(World.GetSharedComponentIndex<Team>(es[2]), Is.EqualTo(0));
            Assert.That(World.GetSharedComponent<Team>(es[3]).Id, Is.EqualTo(3));
            Assert.That(World.GetComponent<Health>(es[2]).Value, Is.EqualTo(2));

            // explicit-type commands and ISharedComponentData through the plain generic commands
            ecb.AddComponent(es[4], TeamT, new Team(6));
            ecb.SetComponent(es[4], new Team(8));
            ecb.Playback(ref World);
            Assert.That(World.GetSharedComponent<Team>(es[4]).Id, Is.EqualTo(8));

            // set on a missing shared component throws at playback
            ecb.SetSharedComponent(es[5], new Team(1));
            Assert.Throws<InvalidOperationException>(() => ecb.Playback(ref World));
        }
        finally { ecb.Dispose(); }
    }

    [Test]
    public void CommandBufferDeferredAndParallelWriter()
    {
        var ecb = World.CreateCommandBuffer();
        try
        {
            var d = ecb.CreateEntity(World.GetOrCreateArchetype(P, H));
            ecb.AddSharedComponent(d, new Team(12));
            ecb.SetComponent(d, H, new Health(5));
            ecb.Playback(ref World);
            var q = World.Query().With(H).WithSharedComponentFilter(new Team(12)).Build();
            Assert.That(q.CalculateEntityCount(), Is.EqualTo(1));

            var es = CreateNumbered(World.GetOrCreateArchetype(P, H), 64);
            var pw = ecb.AsParallelWriter();
            Parallel.For(0, es.Length, i =>
            {
                var w = pw;
                w.AddSharedComponent(i, es[i], new Team(i % 4));
                w.SetSharedComponent(i, es[i], new Team(i % 2));
                w.AddSharedComponent(i, es[i], new Lod(1));
                if (i % 8 == 0) w.RemoveSharedComponent<Lod>(i, es[i]);
                if (i % 16 == 0) w.AddSharedComponent<Lod>(i, es[i]);
            });
            ecb.Playback(ref World);
            Assert.That(ecb._data->LastMoves, Is.EqualTo(64));
            for (int i = 0; i < es.Length; i++)
            {
                Assert.That(World.GetSharedComponent<Team>(es[i]).Id, Is.EqualTo(i % 2));
                Assert.That(World.HasSharedComponent<Lod>(es[i]), Is.EqualTo(i % 8 != 0 || i % 16 == 0));
                if (i % 16 == 0) Assert.That(World.GetSharedComponentIndex<Lod>(es[i]), Is.EqualTo(0));
                else if (i % 8 != 0) Assert.That(World.GetSharedComponent<Lod>(es[i]).Level, Is.EqualTo(1));
                Assert.That(World.GetComponent<Health>(es[i]).Value, Is.EqualTo(i));
            }
        }
        finally { ecb.Dispose(); }
    }

    // ------------------------------------------------------------------ scale, teardown

    [Test]
    public void ManyDistinctValues()
    {
        const int n = 5000;
        var a = World.GetOrCreateArchetype(P, H);
        var es = CreateNumbered(a, n);
        for (int i = 0; i < n; i++) World.AddSharedComponent(es[i], new Team(i));
        Assert.That(World.GetSharedValueCount<Team>(), Is.EqualTo(n)); // Team(0) is the default value
        for (int i = 0; i < n; i += 97)
        {
            Assert.That(World.GetSharedComponent<Team>(es[i]).Id, Is.EqualTo(i));
            Assert.That(World.GetSharedComponentIndex<Team>(es[i]), Is.EqualTo(i));
            Assert.That(World.GetSharedValueIndex(new Team(i)), Is.EqualTo(i));
            Assert.That(World.GetSharedValue<Team>(i).Id, Is.EqualTo(i));
        }
        var q = World.Query().With(H).WithSharedComponent<Team>().Build();
        Assert.That(q.CalculateArchetypeCount(), Is.EqualTo(n));
        q.SetSharedComponentFilter(new Team(4321));
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(1));
        Assert.That(q.CalculateChunkCount(), Is.EqualTo(1));
        var it = q.GetChunkIterator();
        Assert.That(it.MoveNext(), Is.True);
        Assert.That(it.Current.Entities[0], Is.EqualTo(es[4321]));

        // interning stays O(1) amortized: many more values (no archetypes) intern quickly and look up exactly
        var sw = Stopwatch.StartNew();
        for (int i = 0; i < 200_000; i++) World.InternSharedValue(new RenderKey { Mesh = i, Material = i * 7 });
        sw.Stop();
        Assert.That(World.GetSharedValueCount<RenderKey>(), Is.EqualTo(200_000)); // i = 0 is the default
        Assert.That(sw.ElapsedMilliseconds, Is.LessThan(5000));
        for (int i = 0; i < 200_000; i += 1013)
            Assert.That(World.GetSharedValueIndex(new RenderKey { Mesh = i, Material = i * 7 }), Is.EqualTo(i));
        Assert.That(World.GetSharedValueIndex(new RenderKey { Mesh = 5, Material = 36 }), Is.EqualTo(-1));

        // destroy them all through filtered and unfiltered queries
        q.DestroyAll();
        Assert.That(World.EntityCount, Is.EqualTo(n - 1));
        q.ResetFilter();
        q.DestroyAll();
        Assert.That(World.EntityCount, Is.EqualTo(0));
    }

    [Test]
    public void NoLeaksAfterDispose()
    {
        _ = SharedComponentType<Team>.Value;
        _ = SharedComponentType<Lod>.Value;
        _ = ChunkComponentType<ChunkTick>.Value;
        long baseline = NativeAllocator.DefaultLiveBytes;
        var w = NativeWorld.Create();
        var es = new Entity[300];
        w.CreateEntities(w.GetOrCreateArchetype(P, H, Tick), es);
        for (int i = 0; i < es.Length; i++) w.AddSharedComponent(es[i], new Team(i % 7));
        for (int i = 0; i < es.Length; i += 3) w.AddSharedComponent(es[i], new Lod(i % 5));
        var q = w.Query().With(H).WithSharedComponentFilter(new Team(3)).Build();
        q.UpdateChunkCache();
        var q2 = w.Query().With(H).WithSharedComponent<Team>().Build();
        for (int t = 0; t < 7; t++) { q2.SetSharedComponentFilter(new Team(t)); q2.UpdateChunkCache(); }
        q2.SetSharedComponentFilter(new Team(1), new Lod(1));
        q2.CalculateEntityCount();
        w.SetSharedComponent(q2, new Team(30));
        w.AddSharedComponent(w.Query().With(P).Build(), new Lod(2));
        var ecb = w.CreateCommandBuffer();
        ecb.SetSharedComponent(es[0], new Team(99));
        ecb.Playback(ref w);
        ecb.Dispose();
        for (int i = 0; i < 1000; i++) w.InternSharedValue(new RenderKey { Mesh = i });
        Assert.That(NativeAllocator.DefaultLiveBytes, Is.GreaterThan(baseline));
        w.Dispose();
        Assert.That(NativeAllocator.DefaultLiveBytes, Is.EqualTo(baseline));
    }
}
