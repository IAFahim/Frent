using static Frent.Native.Tests.CfTestUtil;

namespace Frent.Native.Tests;

// Components used only by the change-filter tests.
public struct CfA { public int V; public CfA(int v) => V = v; }
public struct CfB { public int V; public CfB(int v) => V = v; }
public struct CfTag { }

internal static unsafe class CfTestUtil
{
    /// <summary>Deterministic pseudo-random pick, about one in <paramref name="oneIn"/>.</summary>
    public static bool Pick(int i, int salt = 0, int oneIn = 3)
    {
        uint h = (uint)(i + 1) * 2654435761u ^ (uint)(salt + 7) * 0x9E3779B9u;
        h ^= h >> 15;
        h *= 0x85EBCA6Bu;
        h ^= h >> 13;
        h *= 0xC2B2AE35u;
        h ^= h >> 16;
        return h % (uint)oneIn == 0;
    }

    /// <summary>The chunk (and its index within the archetype) that holds <paramref name="e"/>.</summary>
    public static ChunkView ChunkOf(NativeWorld w, Entity e, out int chunkIndex)
    {
        var arch = w.GetArchetype(e);
        for (int c = 0; c < arch.ChunkCount; c++)
        {
            var ch = arch.GetChunk(c);
            for (int i = 0; i < ch.Count; i++)
                if (ch.Entities[i] == e)
                {
                    chunkIndex = c;
                    return ch;
                }
        }
        throw new InvalidOperationException("entity not found in its archetype");
    }

    public static ChunkView ChunkOf(NativeWorld w, Entity e) => ChunkOf(w, e, out _);

    public static HashSet<Entity> EntitiesOf(ChunkView ch)
    {
        var set = new HashSet<Entity>();
        for (int i = 0; i < ch.Count; i++) set.Add(ch.Entities[i]);
        return set;
    }

    /// <summary>Entities the query yields through its chunk iterator, enabled-state mask applied.</summary>
    public static List<Entity> Collect(NativeQuery q)
    {
        var list = new List<Entity>();
        ulong* mask = stackalloc ulong[ChunkView.EnabledMaskWords];
        foreach (var chunk in q.GetChunkIterator())
        {
            bool useMask = chunk.GetEnabledMask(mask);
            var rows = new ChunkEntityEnumerator(useMask, mask, chunk.Count);
            while (rows.NextEntityIndex(out int i)) list.Add(chunk.Entities[i]);
        }
        return list;
    }

    /// <summary>Entities the query yields through ForEachWithEntity over <see cref="CfA"/>.</summary>
    public static List<Entity> CollectForEach(NativeQuery q)
    {
        var job = new CollectWithEntity { Seen = new List<Entity>() };
        q.ForEachWithEntity<CollectWithEntity, CfA>(ref job);
        return job.Seen;
    }

    public struct CollectWithEntity : IForEachWithEntity<CfA>
    {
        public List<Entity> Seen;
        public void Execute(Entity e, ref CfA c) => Seen.Add(e);
    }

    /// <summary>Set equality without duplicates (NUnit's EquivalentTo is quadratic, too slow for thousands of entities).</summary>
    public static void AssertSameSet(IEnumerable<Entity> actual, IEnumerable<Entity> expected, string message = "")
    {
        var a = actual.ToList();
        var aSet = new HashSet<Entity>(a);
        var eSet = new HashSet<Entity>(expected);
        Assert.That(aSet.Count, Is.EqualTo(a.Count), message + ": duplicates in the actual sequence");
        if (!aSet.SetEquals(eSet))
        {
            var missing = eSet.Where(e => !aSet.Contains(e)).Take(5).ToList();
            var extra = aSet.Where(e => !eSet.Contains(e)).Take(5).ToList();
            Assert.Fail($"{message}: expected {eSet.Count} entities, got {aSet.Count}; missing e.g. [{string.Join(", ", missing)}], extra e.g. [{string.Join(", ", extra)}]");
        }
    }
}

public unsafe class ChangeFilterTests : WorldTest
{
    static ComponentType CA => ComponentType<CfA>.Value;
    static ComponentType CB => ComponentType<CfB>.Value;
    static ComponentType P => ComponentType<Position>.Value;
    static ComponentType A => ComponentType<EnA>.Value;

    const int Many = 6000;

    static ScheduleOptions Spread(int threads) => new ScheduleOptions { MaxThreads = threads, MinItemsPerThread = 1 };

    Entity[] Spawn(int n, params ComponentType[] types)
    {
        var es = new Entity[n];
        World.CreateEntities(World.GetOrCreateArchetype(types), es);
        return es;
    }

    /// <summary>
    /// Spawns {Position, CfA, extra...} at the current version (CfA.V = i, written through a ref, so no extra mark), then
    /// returns since = GlobalVersion and increments the world version: nothing has changed after since yet.
    /// </summary>
    uint SpawnAndAdvance(int n, out Entity[] es, params ComponentType[] extra)
    {
        es = Spawn(n, new[] { P, CA }.Concat(extra).ToArray());
        for (int i = 0; i < n; i++) World.GetComponent<CfA>(es[i]).V = i;
        uint since = World.GlobalVersion;
        World.IncrementVersion();
        return since;
    }

    NativeQuery FilterA(uint since) => World.Query().With<CfA>().WithChangeFilter<CfA>().Build().WithChangeVersion(since);

    // ------------------------------------------------------------------ jobs

    struct TouchCfA : IForEach<CfA>
    {
        public int Visits;
        public void Execute(ref CfA c) { Visits++; c.V += 1000000; }
    }

    struct TouchPos : IForEach<Position>
    {
        public int Visits;
        public void Execute(ref Position p) { Visits++; }
    }

    struct ChunkIndexJob : IChunkJob
    {
        public List<int> Indices;
        public List<Entity> Seen;
        public void Execute(in ChunkView chunk, int chunkIndexInQuery)
        {
            Indices.Add(chunkIndexInQuery);
            ulong* mask = stackalloc ulong[ChunkView.EnabledMaskWords];
            var rows = new ChunkEntityEnumerator(chunk.GetEnabledMask(mask), mask, chunk.Count);
            while (rows.NextEntityIndex(out int i)) Seen.Add(chunk.Entities[i]);
        }
    }

    struct ParallelChunkHits : IChunkJob
    {
        public int[] Hits;
        public int[] Chunks;
        public void Execute(in ChunkView chunk, int chunkIndexInQuery)
        {
            Interlocked.Increment(ref Chunks[0]);
            ulong* mask = stackalloc ulong[ChunkView.EnabledMaskWords];
            var rows = new ChunkEntityEnumerator(chunk.GetEnabledMask(mask), mask, chunk.Count);
            while (rows.NextEntityIndex(out int i)) Interlocked.Increment(ref Hits[chunk.Entities[i].Index]);
        }
    }

    struct ParallelTouch : IForEach<CfA>
    {
        public int[] Total;
        public void Execute(ref CfA c) { c.V += 1000000; Interlocked.Increment(ref Total[0]); }
    }

    struct ParallelHitsWithEntity : IForEachWithEntity<CfA>
    {
        public int[] Hits;
        public void Execute(Entity e, ref CfA c) => Interlocked.Increment(ref Hits[e.Index]);
    }

    // ------------------------------------------------------------------ versions and handles

    [Test]
    public void DescriptionAndHandleProperties()
    {
        var q = World.Query().With<CfA>().WithChangeFilter<CfA>().WithChangeFilter(CB).Build();
        Assert.That(q.HasChangeFilter, Is.True);
        Assert.That(q.ChangeVersion, Is.Zero);
        Assert.That(q.Desc.ChangeFilterCount, Is.EqualTo(2));
        var types = new[] { q.Desc.GetChangeFilter(0), q.Desc.GetChangeFilter(1) };
        Assert.That(types, Is.EquivalentTo(new[] { CA.TypeIndex, CB.TypeIndex }));
        Assert.That(World.Query().With<CfA>().Build().HasChangeFilter, Is.False);

        // QueryDesc API: duplicates collapse on normalization, and the change list is part of the cache key
        var desc = default(QueryDesc).WithAll(CA).WithChangeFilter(CA);
        desc.AddChangeFilter(CA);
        var q1 = World.CreateQuery(desc);
        Assert.That(q1.Desc.ChangeFilterCount, Is.EqualTo(1));
        Assert.That(World.Query().With<CfA>().WithChangeFilter<CfA>().Build().Desc.ChangeFilterCount, Is.EqualTo(1));
        Assert.That(World.CreateQuery(default(QueryDesc).WithAll(CA)).HasChangeFilter, Is.False, "an unfiltered query is a different cached query");
    }

    [Test]
    public void HandlesAreValuesAndDefaultVersionZeroLetsEverythingPass()
    {
        uint since = SpawnAndAdvance(Many, out var es);
        int chunks = World.GetArchetype(es[0]).ChunkCount;
        Assert.That(chunks, Is.GreaterThanOrEqualTo(4), "test needs several chunks");

        var q = World.Query().With<CfA>().WithChangeFilter<CfA>().Build();
        Assert.That(q.ChangeVersion, Is.Zero);
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(Many), "version 0 lets everything pass");
        Assert.That(q.CalculateChunkCount(), Is.EqualTo(chunks));
        Assert.That(Collect(q).Count, Is.EqualTo(Many));

        var q2 = q.WithChangeVersion(since);
        Assert.That(q.ChangeVersion, Is.Zero, "WithChangeVersion returns a copy");
        Assert.That(q2.ChangeVersion, Is.EqualTo(since));
        Assert.That(q2.CalculateEntityCount(), Is.Zero);
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(Many), "the original handle is unaffected");
        Assert.That(q2.WithChangeVersion(0).CalculateEntityCount(), Is.EqualTo(Many));

        // the same cached query built twice: each handle keeps its own version
        var q3 = World.Query().With<CfA>().WithChangeFilter<CfA>().Build();
        Assert.That(q3.ChangeVersion, Is.Zero);
        Assert.That(q3.CalculateEntityCount(), Is.EqualTo(Many));
        var q4 = q3.WithChangeVersion(since);
        World.SetComponent(es[0], new CfA(1));
        int firstChunk = ChunkOf(World, es[0]).Count;
        Assert.That(q4.CalculateEntityCount(), Is.EqualTo(firstChunk));
        Assert.That(q3.CalculateEntityCount(), Is.EqualTo(Many));
        Assert.That(q2.CalculateEntityCount(), Is.EqualTo(firstChunk), "handles share the cached query, not the version");
    }

    [Test]
    public void NothingChangedNothingPasses()
    {
        uint since = SpawnAndAdvance(Many, out _);
        var q = FilterA(since);
        Assert.That(q.IsEmpty, Is.True);
        Assert.That(q.CalculateEntityCount(), Is.Zero);
        Assert.That(q.CalculateChunkCount(), Is.Zero);
        Assert.That(q.CalculateEntityCountWithoutFiltering(), Is.EqualTo(Many));
        Assert.That(q.CalculateChunkCountWithoutFiltering(), Is.GreaterThanOrEqualTo(4));
        Assert.That(Collect(q), Is.Empty);
        Assert.That(CollectForEach(q), Is.Empty);

        var job = new TouchCfA();
        q.ForEach<TouchCfA, CfA>(ref job);
        Assert.That(job.Visits, Is.Zero);

        var run = new ChunkIndexJob { Indices = new List<int>(), Seen = new List<Entity>() };
        q.RunChunks(ref run);
        Assert.That(run.Indices, Is.Empty);

        int iterated = 0;
        foreach (var _ in q.GetChunkIterator()) iterated++;
        Assert.That(iterated, Is.Zero);

        // the visits above wrote nothing, so still nothing passes
        Assert.That(q.IsEmpty, Is.True);
    }

    [Test]
    public void SetComponentOnOneEntityPassesOnlyItsChunk()
    {
        uint since = SpawnAndAdvance(Many, out var es);
        var target = es[Many / 2 + 17];
        World.SetComponent(target, new CfA(-1));
        var ch = ChunkOf(World, target, out int chunkIndex);
        Assume.That(chunkIndex, Is.GreaterThan(0));
        var expected = EntitiesOf(ch);

        var q = FilterA(since);
        Assert.That(q.CalculateChunkCount(), Is.EqualTo(1));
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(ch.Count));
        Assert.That(q.IsEmpty, Is.False);
        AssertSameSet(Collect(q), expected, "iterator");
        Assert.That(ch.DidChange(CA, since), Is.True);
        Assert.That(ch.DidChange(P, since), Is.False, "only the written column is marked");
        Assert.That(ch.GetChangeVersion(CA), Is.EqualTo(World.GlobalVersion));
        Assert.That(World.Query().With<CfA>().WithChangeFilter<Position>().Build().WithChangeVersion(since).IsEmpty, Is.True);

        AssertSameSet(CollectForEach(q), expected, "ForEachWithEntity");

        var run = new ChunkIndexJob { Indices = new List<int>(), Seen = new List<Entity>() };
        q.RunChunks(ref run);
        Assert.That(run.Indices, Is.EqualTo(new[] { chunkIndex }), "chunkIndexInQuery counts skipped chunks too (single archetype)");
        AssertSameSet(run.Seen, expected, "RunChunks");

        int n = 0;
        var it = q.GetChunkIterator();
        while (it.MoveNext())
        {
            n++;
            Assert.That(it.ChunkIndexInQuery, Is.EqualTo(chunkIndex), "ChunkIndexInQuery counts skipped chunks");
            AssertSameSet(EntitiesOf(it.Current), expected);
        }
        Assert.That(n, Is.EqualTo(1));

        var job = new TouchCfA();
        q.ForEach<TouchCfA, CfA>(ref job);
        Assert.That(job.Visits, Is.EqualTo(ch.Count));
        for (int i = 0; i < Many; i++)
        {
            int baseV = es[i] == target ? -1 : i;
            Assert.That(World.GetComponent<CfA>(es[i]).V, Is.EqualTo(expected.Contains(es[i]) ? baseV + 1000000 : baseV));
        }
    }

    [Test]
    public void ForEachMarksVisitedColumnsWithTheCurrentVersion()
    {
        uint since = SpawnAndAdvance(Many, out var es);
        uint v0 = since;
        var target = es[3];
        World.SetComponent(target, new CfA(0)); // v0 + 1
        World.IncrementVersion();               // v0 + 2
        var job = new TouchCfA();
        FilterA(since).ForEach<TouchCfA, CfA>(ref job);
        var arch = World.GetArchetype(target);
        var targetChunk = ChunkOf(World, target);
        for (int c = 0; c < arch.ChunkCount; c++)
        {
            var ch = arch.GetChunk(c);
            bool isTarget = ch.Entities[0] == targetChunk.Entities[0];
            Assert.That(ch.GetChangeVersion(CA), Is.EqualTo(isTarget ? v0 + 2 : v0), $"chunk {c}");
            Assert.That(ch.GetChangeVersion(P), Is.EqualTo(v0), "columns not passed to ForEach stay unmarked");
        }

        // an unfiltered ForEach over Position marks the Position column of every chunk
        uint since2 = World.GlobalVersion;
        World.IncrementVersion();
        var pos = new TouchPos();
        World.Query().With<Position>().Build().ForEach<TouchPos, Position>(ref pos);
        Assert.That(pos.Visits, Is.EqualTo(Many));
        var pq = World.Query().With<Position>().WithChangeFilter<Position>().Build().WithChangeVersion(since2);
        Assert.That(pq.CalculateEntityCount(), Is.EqualTo(Many));
        Assert.That(FilterA(since2).CalculateEntityCount(), Is.Zero);
    }

    [Test]
    public void ComponentLookupWritesMarkWithTheirCapturedVersion()
    {
        uint since = SpawnAndAdvance(Many, out var es);
        uint v = World.GlobalVersion;
        var lookup = World.GetComponentLookup<CfA>();
        var target = es[Many - 5];
        lookup.SetComponent(target, new CfA(9));
        var ch = ChunkOf(World, target);
        Assert.That(ch.GetChangeVersion(CA), Is.EqualTo(v));
        AssertSameSet(Collect(FilterA(since)), EntitiesOf(ch));

        // a lookup taken before IncrementVersion keeps writing its own (older) version
        World.IncrementVersion();
        var other = es[1];
        lookup.SetComponent(other, new CfA(1));
        Assert.That(ChunkOf(World, other).GetChangeVersion(CA), Is.EqualTo(v));
        Assert.That(FilterA(v).IsEmpty, Is.True);
        World.GetComponentLookup<CfA>().SetComponent(other, new CfA(1));
        AssertSameSet(Collect(FilterA(v)), EntitiesOf(ChunkOf(World, other)));

        // writing through a ref (GetComponent or the lookup indexer) does not mark
        uint since3 = World.GlobalVersion;
        World.IncrementVersion();
        World.GetComponent<CfA>(es[0]).V = 77;
        World.GetComponentLookup<CfA>()[es[Many / 2]].V = 78;
        Assert.That(FilterA(since3).IsEmpty, Is.True);
        // MarkChanged does
        ChunkOf(World, es[0]).MarkChanged(CA, World.GlobalVersion);
        Assert.That(FilterA(since3).CalculateChunkCount(), Is.EqualTo(1));
    }

    [Test]
    public void StructuralChangesMarkTheChunksTheyWrite()
    {
        uint since = SpawnAndAdvance(Many, out var es);
        var arch = World.GetArchetype(es[0]);
        Assume.That(arch.GetChunk(0).Entities[0], Is.EqualTo(es[0]));

        // add a component to the first entity: it lands in a new archetype's chunk, and the archetype's last row is
        // swapped into its old slot in chunk 0
        World.AddComponent(es[0], new Health(1));
        var dst = ChunkOf(World, es[0]);
        Assert.That(dst.DidChange(CA, since), Is.True, "destination chunk is marked");
        Assert.That(dst.DidChange(ComponentType<Health>.Value, since), Is.True);
        var expected = EntitiesOf(arch.GetChunk(0));
        expected.Add(es[0]);
        AssertSameSet(Collect(FilterA(since)), expected, "destination + the chunk that received the swapped row");

        // destroy inside chunk 1: only chunk 1 (which receives the last row) changes
        uint since2 = World.GlobalVersion;
        World.IncrementVersion();
        World.DestroyEntity(arch.GetChunk(1).Entities[5]);
        AssertSameSet(Collect(FilterA(since2)), EntitiesOf(arch.GetChunk(1)), "destroy");

        // removing a component marks the destination chunk
        uint since3 = World.GlobalVersion;
        World.IncrementVersion();
        World.RemoveComponent<Health>(es[0]);
        var back = ChunkOf(World, es[0]);
        Assert.That(back.Archetype, Is.EqualTo(arch));
        AssertSameSet(Collect(FilterA(since3)), EntitiesOf(back), "remove");

        // creating an entity marks the chunk it lands in
        uint since4 = World.GlobalVersion;
        World.IncrementVersion();
        var created = World.CreateEntity(new Position(), new CfA(5));
        AssertSameSet(Collect(FilterA(since4)), EntitiesOf(ChunkOf(World, created)), "create");

        // bulk add by query marks every destination chunk
        uint since5 = World.GlobalVersion;
        World.IncrementVersion();
        World.AddComponent<CfTag>(World.Query().With<CfA>().Build());
        var tagged = World.Query().With<CfA>().With<CfTag>().WithChangeFilter<CfA>().Build().WithChangeVersion(since5);
        Assert.That(tagged.CalculateEntityCount(), Is.EqualTo(World.EntityCount));
        Assert.That(World.EntityCount, Is.EqualTo(Many));
    }

    [Test]
    public void FilterTypeMissingFromArchetypeNeverPasses()
    {
        var onlyA = Spawn(1000, P, CA);
        var both = Spawn(1000, P, CA, CB);
        var q = World.Query().With<CfA>().WithChangeFilter<CfB>().Build();
        Assert.That(q.CalculateEntityCountWithoutFiltering(), Is.EqualTo(2000));
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(1000), "even with version 0, archetypes lacking CfB never pass");
        Assert.That(q.CalculateChunkCount(), Is.EqualTo(World.GetArchetype(both[0]).ChunkCount));
        AssertSameSet(Collect(q), both, "iterator");
        AssertSameSet(CollectForEach(q), both, "ForEachWithEntity");
        var run = new ChunkIndexJob { Indices = new List<int>(), Seen = new List<Entity>() };
        q.RunChunks(ref run);
        AssertSameSet(run.Seen, both, "RunChunks");
        Assert.That(run.Indices.Min(), Is.EqualTo(World.GetArchetype(onlyA[0]).ChunkCount), "indices of the skipped archetype's chunks are counted");

        // the archetype lacking CfB is skipped by DestroyAll too
        q.DestroyAll();
        Assert.That(World.EntityCount, Is.EqualTo(1000));
        foreach (var e in both) Assert.That(World.Exists(e), Is.False);
    }

    [Test]
    public void SeveralFilterTypesPassWhenAnyChanged()
    {
        uint since = SpawnAndAdvance(Many, out var es, CB);
        var arch = World.GetArchetype(es[0]);
        Assume.That(arch.ChunkCount, Is.GreaterThanOrEqualTo(4));
        var x = arch.GetChunk(1);
        var y = arch.GetChunk(3);
        World.SetComponent(x.Entities[0], new CfA(1));
        World.SetComponent(y.Entities[0], new CfB(1));
        var qa = FilterA(since);
        var qb = World.Query().With<CfA>().WithChangeFilter<CfB>().Build().WithChangeVersion(since);
        var qab = World.Query().With<CfA>().WithChangeFilter<CfA>().WithChangeFilter<CfB>().Build().WithChangeVersion(since);
        AssertSameSet(Collect(qa), EntitiesOf(x));
        AssertSameSet(Collect(qb), EntitiesOf(y));
        AssertSameSet(Collect(qab), EntitiesOf(x).Concat(EntitiesOf(y)));
        AssertSameSet(CollectForEach(qab), EntitiesOf(x).Concat(EntitiesOf(y)));
        Assert.That(qab.CalculateChunkCount(), Is.EqualTo(2));
        Assert.That(qab.CalculateEntityCount(), Is.EqualTo(x.Count + y.Count));

        // one archetype has only one of the filter types: its chunks pass on that type alone
        var onlyA = Spawn(10, P, CA);
        Assert.That(qab.CalculateChunkCount(), Is.EqualTo(3), "a new chunk lacking CfB still passes on CfA");
        Assert.That(Collect(qab), Does.Contain(onlyA[0]));
    }

    [Test]
    public void VersionComparisonIsWrapAroundSafe()
    {
        var es = Spawn(1000, P, CA);
        World.SetComponent(es[0], new CfA(1)); // version 1
        var q = World.Query().With<CfA>().WithChangeFilter<CfA>().Build();
        int firstChunk = ChunkOf(World, es[0]).Count;
        Assert.That(q.WithChangeVersion(uint.MaxValue - 5).CalculateEntityCount(), Is.EqualTo(1000), "a version from before the wrap is older");
        Assert.That(q.WithChangeVersion(1).CalculateEntityCount(), Is.Zero, "equal version is not newer");
        Assert.That(q.WithChangeVersion(100).CalculateEntityCount(), Is.Zero, "a version from the future sees nothing");

        // walk the world's version across the wrap: uint.MaxValue - 1 -> uint.MaxValue -> 1 (0 is skipped)
        World._data->GlobalVersion = uint.MaxValue - 1;
        var es2 = Spawn(Many, P, CA, CB);
        uint sinceCreate = World.GlobalVersion;
        World.IncrementVersion();
        Assert.That(World.GlobalVersion, Is.EqualTo(uint.MaxValue));
        var arch = World.GetArchetype(es2[0]);
        Assume.That(arch.ChunkCount, Is.GreaterThanOrEqualTo(3));
        var c1 = arch.GetChunk(1);
        World.SetComponent(c1.Entities[0], new CfA(1)); // uint.MaxValue
        uint beforeWrap = World.GlobalVersion;
        World.IncrementVersion();
        Assert.That(World.GlobalVersion, Is.EqualTo(1u), "IncrementVersion skips 0");
        var c2 = arch.GetChunk(2);
        World.SetComponent(c2.Entities[0], new CfA(2)); // 1 (after the wrap)

        var q2 = World.Query().With<CfB>().WithChangeFilter<CfA>().Build();
        AssertSameSet(Collect(q2.WithChangeVersion(sinceCreate)), EntitiesOf(c1).Concat(EntitiesOf(c2)), "since before the wrap");
        AssertSameSet(Collect(q2.WithChangeVersion(beforeWrap)), EntitiesOf(c2), "since at the last version before the wrap");
        Assert.That(q2.WithChangeVersion(1).IsEmpty, Is.True);
        Assert.That(c2.DidChange(CA, uint.MaxValue), Is.True);
        Assert.That(c1.DidChange(CA, 1), Is.False);
    }

    [Test]
    public void DidChunkChangeAgreesWithIteration()
    {
        // another archetype in the same query (first in its match list), written in no chunk
        var other = Spawn(2000, P, CA);
        uint since = SpawnAndAdvance(Many * 2, out var es, CB);
        for (int i = 0; i < es.Length; i += 1777) World.SetComponent(es[i], new CfA(0));
        var q = FilterA(since);
        var passingByDidChange = new HashSet<Entity>();
        var arch = World.GetArchetype(es[0]);
        for (int c = 0; c < arch.ChunkCount; c++)
        {
            var ch = arch.GetChunk(c);
            if (ch.DidChange(CA, since)) passingByDidChange.UnionWith(EntitiesOf(ch));
        }
        Assert.That(passingByDidChange.Count, Is.GreaterThan(0));
        Assert.That(passingByDidChange.Count, Is.LessThan(es.Length));
        AssertSameSet(Collect(q), passingByDidChange, "iterator vs ChunkView.DidChange");

        int n = q.UpdateChunkCache();
        Assert.That(n, Is.EqualTo(q.CalculateChunkCountWithoutFiltering()), "the flat cache is not filtered");
        var viaGetChunk = new HashSet<Entity>();
        var passingIndices = new List<int>();
        for (int i = 0; i < n; i++)
        {
            var ch = q.GetChunk(i);
            if (q.DidChunkChange(ch))
            {
                viaGetChunk.UnionWith(EntitiesOf(ch));
                passingIndices.Add(i);
            }
            Assert.That(World.Query().With<CfA>().Build().DidChunkChange(ch), Is.True, "no change filter: always true");
        }
        AssertSameSet(viaGetChunk, passingByDidChange, "GetChunk + DidChunkChange");

        var run = new ChunkIndexJob { Indices = new List<int>(), Seen = new List<Entity>() };
        q.RunChunks(ref run);
        Assert.That(run.Indices, Is.EqualTo(passingIndices), "RunChunks indices match the flat list");
        var it = q.GetChunkIterator();
        var iterIndices = new List<int>();
        while (it.MoveNext()) iterIndices.Add(it.ChunkIndexInQuery);
        Assert.That(iterIndices, Is.EqualTo(passingIndices), "iterator indices match the flat list");
        Assert.That(passingIndices.Min(), Is.GreaterThanOrEqualTo(World.GetArchetype(other[0]).ChunkCount));
        Assert.That(q.WithChangeVersion(0).DidChunkChange(q.GetChunk(n - 1)), Is.True);
    }

    // ------------------------------------------------------------------ combined with enabled bits

    [Test]
    public void ChangeFilterCombinedWithEnabledFilter()
    {
        uint since = SpawnAndAdvance(Many, out var es, A);
        for (int i = 0; i < es.Length; i++) if (Pick(i, 200)) World.SetComponentEnabled<EnA>(es[i], false); // marks EnA, not CfA
        var target = es[Many / 3];
        World.SetComponent(target, new CfA(0));
        var ch = ChunkOf(World, target);
        var expected = EntitiesOf(ch).Where(e => World.IsComponentEnabled<EnA>(e)).ToHashSet();
        Assume.That(expected.Count, Is.LessThan(ch.Count));
        Assume.That(expected.Count, Is.GreaterThan(0));

        var q = World.Query().With<CfA>().With<EnA>().WithChangeFilter<CfA>().Build().WithChangeVersion(since);
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(expected.Count));
        Assert.That(q.CalculateChunkCount(), Is.EqualTo(1));
        AssertSameSet(Collect(q), expected, "iterator + mask");
        AssertSameSet(CollectForEach(q), expected, "ForEachWithEntity");
        var run = new ChunkIndexJob { Indices = new List<int>(), Seen = new List<Entity>() };
        q.RunChunks(ref run);
        AssertSameSet(run.Seen, expected, "RunChunks + mask");

        // the disabled rows of the changed chunk, through WithDisabled
        var disabledQ = World.Query().WithDisabled<EnA>().WithChangeFilter<CfA>().Build().WithChangeVersion(since);
        var expectedDisabled = EntitiesOf(ch).Where(e => !World.IsComponentEnabled<EnA>(e)).ToHashSet();
        Assert.That(disabledQ.CalculateEntityCount(), Is.EqualTo(expectedDisabled.Count));
        AssertSameSet(Collect(disabledQ), expectedDisabled, "WithDisabled + change");

        // IgnoreEnabledState: the whole changed chunk
        var ignoring = World.Query().With<EnA>().WithChangeFilter<CfA>().WithOptions(QueryOptions.IgnoreEnabledState).Build().WithChangeVersion(since);
        Assert.That(ignoring.CalculateEntityCount(), Is.EqualTo(ch.Count));

        // SetComponentEnabled marks the EnA column: a change filter on EnA sees exactly the chunks touched
        uint since2 = World.GlobalVersion;
        World.IncrementVersion();
        var other = es.First(e => !World.IsComponentEnabled<EnA>(e) && !EntitiesOf(ch).Contains(e));
        World.SetComponentEnabled<EnA>(other, true);
        var qe = World.Query().WithPresent<EnA>().WithChangeFilter<EnA>().Build().WithChangeVersion(since2);
        AssertSameSet(Collect(qe), EntitiesOf(ChunkOf(World, other)), "enable toggle marks the EnA column");
        Assert.That(FilterA(since2).IsEmpty, Is.True, "enabling does not mark CfA");
        // setting the same state again changes nothing
        uint since3 = World.GlobalVersion;
        World.IncrementVersion();
        World.SetComponentEnabled<EnA>(other, true);
        Assert.That(qe.WithChangeVersion(since3).IsEmpty, Is.True);
    }

    // ------------------------------------------------------------------ bulk operations

    [Test]
    public void BulkAddRemoveAndDestroyAffectOnlyPassingEntities()
    {
        uint since = SpawnAndAdvance(Many, out var es, A);
        var target = es[Many / 2];
        World.SetComponent(target, new CfA(0));
        var changed = EntitiesOf(ChunkOf(World, target));
        var q = FilterA(since);

        World.AddComponent(q, new Health(42));
        foreach (var e in es) Assert.That(World.HasComponent<Health>(e), Is.EqualTo(changed.Contains(e)));
        foreach (var e in changed) Assert.That(World.GetComponent<Health>(e).Value, Is.EqualTo(42));

        // remove it again through a change-filtered query on Health: only the moved entities pass (their destination
        // chunks were marked); nobody else has Health
        uint since2 = World.GlobalVersion;
        World.IncrementVersion();
        var healthQ = World.Query().With<Health>().WithChangeFilter<Health>().Build();
        Assert.That(healthQ.WithChangeVersion(since).CalculateEntityCount(), Is.EqualTo(changed.Count));
        Assert.That(healthQ.WithChangeVersion(since2).IsEmpty, Is.True);
        World.RemoveComponent<Health>(healthQ.WithChangeVersion(since2));
        foreach (var e in changed) Assert.That(World.HasComponent<Health>(e), Is.True, "rejected chunks keep Health");
        World.RemoveComponent<Health>(healthQ.WithChangeVersion(since));
        foreach (var e in es) Assert.That(World.HasComponent<Health>(e), Is.False);

        // a tag added through a filtered query
        uint since3 = World.GlobalVersion;
        World.IncrementVersion();
        var t2 = es[10];
        World.SetComponent(t2, new CfA(0));
        var changed3 = EntitiesOf(ChunkOf(World, t2));
        World.AddComponent<CfTag>(FilterA(since3));
        foreach (var e in es) Assert.That(World.HasComponent<CfTag>(e), Is.EqualTo(changed3.Contains(e)));

        // destroy through a filtered query: only the entities of the changed chunks
        uint since4 = World.GlobalVersion;
        World.IncrementVersion();
        var t3 = es.Last(e => !World.HasComponent<CfTag>(e));
        World.SetComponent(t3, new CfA(0));
        var doomed = EntitiesOf(ChunkOf(World, t3));
        int before = World.EntityCount;
        FilterA(since4).DestroyAll();
        Assert.That(World.EntityCount, Is.EqualTo(before - doomed.Count));
        foreach (var e in es) Assert.That(World.Exists(e), Is.EqualTo(!doomed.Contains(e)));
    }

    [Test]
    public void BulkAddWithFullyPassingArchetypeMovesItWhole()
    {
        // every chunk of the archetype passes: the bulk path moves the whole archetype
        Spawn(Many, P, CA);
        var q = World.Query().With<CfA>().WithChangeFilter<CfA>().Build();
        World.AddComponent(q, new Health(3));
        Assert.That(World.Query().With<CfA>().With<Health>().Build().CalculateEntityCount(), Is.EqualTo(Many));
        Assert.That(World.Query().With<CfA>().Without<Health>().Build().CalculateEntityCount(), Is.Zero);
    }

    [Test]
    public void BulkAddDoesNotReachEntitiesThatOnlyPassBecauseOfTheMoveItself()
    {
        // destination archetype {Position, CfA, Health} exists already, matches the query and comes later in its match
        // list; its old entities are in a chunk the change filter rejects when the call starts
        var src = Spawn(Many, P, CA);
        var dstOld = Spawn(10, P, CA, ComponentType<Health>.Value);
        foreach (var e in dstOld) World.GetComponent<Health>(e).Value = 7; // ref write: no mark
        uint since = World.GlobalVersion;
        World.IncrementVersion();
        World.SetComponent(src[0], new CfA(1));
        var moved = EntitiesOf(ChunkOf(World, src[0]));
        var q = FilterA(since);
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(moved.Count));

        World.AddComponent(q, new Health(42));
        foreach (var e in moved) Assert.That(World.GetComponent<Health>(e).Value, Is.EqualTo(42));
        foreach (var e in dstOld)
            Assert.That(World.GetComponent<Health>(e).Value, Is.EqualTo(7), "an entity that did not pass when the call started is not overwritten");
    }

    [Test]
    public void CommandBufferSetMarksTheChunk()
    {
        uint since = SpawnAndAdvance(Many, out var es);
        var target = es[Many - 100];
        var ecb = World.CreateCommandBuffer();
        try
        {
            ecb.SetComponent(target, new CfA(-5));
            ecb.Playback(ref World);
        }
        finally { ecb.Dispose(); }
        Assert.That(World.GetComponent<CfA>(target).V, Is.EqualTo(-5));
        AssertSameSet(Collect(FilterA(since)), EntitiesOf(ChunkOf(World, target)));
        Assert.That(ChunkOf(World, target).GetChangeVersion(CA), Is.EqualTo(World.GlobalVersion));
    }

    // ------------------------------------------------------------------ parallel

    [Test]
    public void ScheduleParallelChunkJobHonoursTheChangeFilter([Values(1, 4)] int threads)
    {
        uint since = SpawnAndAdvance(Many * 4, out var es);
        var a = es[100];
        var b = es[Many * 4 - 100];
        World.SetComponent(a, new CfA(0));
        World.SetComponent(b, new CfA(0));
        var expected = EntitiesOf(ChunkOf(World, a)).Concat(EntitiesOf(ChunkOf(World, b))).ToHashSet();
        var hits = new int[World.EntityCount + 16];
        var job = new ParallelChunkHits { Hits = hits, Chunks = new int[1] };
        FilterA(since).ScheduleParallel(job, Spread(threads));
        Assert.That(job.Chunks[0], Is.EqualTo(2));
        foreach (var e in es) Assert.That(hits[e.Index], Is.EqualTo(expected.Contains(e) ? 1 : 0), e.ToString());

        // nothing changed since now: no chunk runs
        var job2 = new ParallelChunkHits { Hits = new int[hits.Length], Chunks = new int[1] };
        FilterA(World.GlobalVersion).ScheduleParallel(job2, Spread(threads));
        Assert.That(job2.Chunks[0], Is.Zero);

        // version 0: every chunk runs, exactly once
        var all = new ParallelChunkHits { Hits = new int[hits.Length], Chunks = new int[1] };
        FilterA(0).ScheduleParallel(all, Spread(threads));
        Assert.That(all.Chunks[0], Is.EqualTo(World.GetArchetype(es[0]).ChunkCount));
        foreach (var e in es) Assert.That(all.Hits[e.Index], Is.EqualTo(1));
    }

    [Test]
    public void ScheduleParallelForEachHonoursTheChangeFilter([Values(1, 4)] int threads)
    {
        uint since = SpawnAndAdvance(Many * 4, out var es);
        var a = es[10];
        var b = es[Many * 2];
        World.SetComponent(a, new CfA(0));
        World.SetComponent(b, new CfA(0));
        var expected = EntitiesOf(ChunkOf(World, a)).Concat(EntitiesOf(ChunkOf(World, b))).ToHashSet();

        var total = new int[1];
        FilterA(since).ScheduleParallelForEach<ParallelTouch, CfA>(new ParallelTouch { Total = total }, Spread(threads));
        Assert.That(total[0], Is.EqualTo(expected.Count));
        for (int i = 0; i < es.Length; i++)
        {
            int baseV = es[i] == a || es[i] == b ? 0 : i;
            Assert.That(World.GetComponent<CfA>(es[i]).V, Is.EqualTo(expected.Contains(es[i]) ? baseV + 1000000 : baseV), $"entity {i}");
        }

        var hits = new int[World.EntityCount + 16];
        FilterA(since).ScheduleParallelForEachWithEntity<ParallelHitsWithEntity, CfA>(new ParallelHitsWithEntity { Hits = hits }, Spread(threads));
        foreach (var e in es) Assert.That(hits[e.Index], Is.EqualTo(expected.Contains(e) ? 1 : 0), e.ToString());

        // the parallel ForEach marked the visited chunks with the current version: a later handle sees only those
        uint since2 = World.GlobalVersion;
        World.IncrementVersion();
        var touchAll = new int[1];
        World.Query().With<CfA>().Build().ScheduleParallelForEach<ParallelTouch, CfA>(new ParallelTouch { Total = touchAll }, Spread(threads));
        Assert.That(touchAll[0], Is.EqualTo(es.Length));
        Assert.That(FilterA(since2).CalculateEntityCount(), Is.EqualTo(es.Length), "an unfiltered parallel ForEach marks every chunk");

        var none = new int[1];
        FilterA(World.GlobalVersion).ScheduleParallelForEach<ParallelTouch, CfA>(new ParallelTouch { Total = none }, Spread(threads));
        Assert.That(none[0], Is.Zero);
    }

    [Test]
    public void ScheduleParallelWithChangeAndEnabledFilters([Values(1, 4)] int threads)
    {
        uint since = SpawnAndAdvance(Many * 2, out var es, A);
        for (int i = 0; i < es.Length; i++) if (Pick(i, 300)) World.SetComponentEnabled<EnA>(es[i], false);
        var a = es[Many + 3];
        World.SetComponent(a, new CfA(0));
        var expected = EntitiesOf(ChunkOf(World, a)).Where(e => World.IsComponentEnabled<EnA>(e)).ToHashSet();
        Assume.That(expected.Count, Is.LessThan(ChunkOf(World, a).Count));
        var q = World.Query().With<CfA>().With<EnA>().WithChangeFilter<CfA>().Build().WithChangeVersion(since);

        var hits = new int[World.EntityCount + 16];
        q.ScheduleParallelForEachWithEntity<ParallelHitsWithEntity, CfA>(new ParallelHitsWithEntity { Hits = hits }, Spread(threads));
        foreach (var e in es) Assert.That(hits[e.Index], Is.EqualTo(expected.Contains(e) ? 1 : 0), e.ToString());

        var chunkHits = new int[World.EntityCount + 16];
        var job = new ParallelChunkHits { Hits = chunkHits, Chunks = new int[1] };
        q.ScheduleParallel(job, Spread(threads));
        Assert.That(job.Chunks[0], Is.EqualTo(1));
        foreach (var e in es) Assert.That(chunkHits[e.Index], Is.EqualTo(expected.Contains(e) ? 1 : 0), e.ToString());
    }

    // ------------------------------------------------------------------ systems

    /// <summary>Touches CfA of every entity on every <see cref="Every"/>-th run (ForEach marks every chunk).</summary>
    struct Writer : ISystem
    {
        public NativeQuery Query;
        public int Every;
        public int Tick;
        public void Update(ref SystemContext ctx)
        {
            Tick++;
            if (Every == 0 || Tick % Every != 0) return;
            var job = new TouchCfA();
            Query.ForEach<TouchCfA, CfA>(ref job);
        }
    }

    /// <summary>Records, per run, the chunks its change-filtered query sees since its last run.</summary>
    struct Reader : ISystem
    {
        public NativeQuery Query;
        public List<int> Seen;
        public List<uint> LastVersions;
        public void Update(ref SystemContext ctx)
        {
            LastVersions?.Add(ctx.LastSystemVersion);
            Seen.Add(Query.WithChangeVersion(ctx.LastSystemVersion).CalculateChunkCount());
        }
    }

    /// <summary>Reads its change-filtered query, then writes every chunk itself: its own writes must not show next run.</summary>
    struct SelfWriter : ISystem
    {
        public NativeQuery Filtered;
        public NativeQuery Plain;
        public List<int> Seen;
        public void Update(ref SystemContext ctx)
        {
            Seen.Add(Filtered.WithChangeVersion(ctx.LastSystemVersion).CalculateChunkCount());
            var job = new TouchCfA();
            Plain.ForEach<TouchCfA, CfA>(ref job);
        }
    }

    [Test]
    public void SystemsSeeChangesSinceTheirLastRun([Values(1, 4)] int threads)
    {
        Spawn(3000, P, CA); // several chunks
        int chunks = World.Query().With<CfA>().Build().CalculateChunkCount();
        Assert.That(chunks, Is.GreaterThan(1));
        var filtered = World.Query().With<CfA>().WithChangeFilter<CfA>().Build();
        var plain = World.Query().With<CfA>().Build();
        var seenBefore = new List<int>();
        var seenAfter = new List<int>();
        var lastBefore = new List<uint>();
        using var s = new SystemScheduler();
        var before = s.Add(new Reader { Query = filtered, Seen = seenBefore, LastVersions = lastBefore }, SystemDesc.FromQuery(filtered.Desc));
        var writer = s.Add(new Writer { Query = plain, Every = 2 }, SystemDesc.FromQuery(plain.Desc).Write<CfA>());
        var after = s.Add(new Reader { Query = filtered, Seen = seenAfter }, SystemDesc.FromQuery(filtered.Desc));
        Assert.That(s.GetDependencies(writer), Is.EqualTo(new[] { before }));
        Assert.That(s.GetDependencies(after), Is.EqualTo(new[] { writer }));
        for (int run = 0; run < 6; run++) s.Run(World, ScheduleOptions.Threads(threads));
        // the writer touches every chunk on runs 2, 4, 6
        // "before" runs first: sees everything at run 1 (creation), then the writes of the previous run
        Assert.That(seenBefore, Is.EqualTo(new[] { chunks, 0, chunks, 0, chunks, 0 }));
        // "after" runs after the writer: sees the writes of the same run
        Assert.That(seenAfter, Is.EqualTo(new[] { chunks, chunks, 0, chunks, 0, chunks }));
        Assert.That(lastBefore[0], Is.Zero, "LastSystemVersion is 0 before the first run");
        for (int i = 1; i < lastBefore.Count; i++) Assert.That(lastBefore[i], Is.GreaterThan(lastBefore[i - 1]));
    }

    struct CaptureVersion : ISystem
    {
        public uint* Version;
        public void Update(ref SystemContext ctx) => *Version = ctx.LastSystemVersion;
    }

    [Test]
    public void GrowingSchedulerPreservesLastVersions([Values(1, 4)] int threads)
    {
        uint original = uint.MaxValue;
        using var scheduler = new SystemScheduler();
        var opts = ScheduleOptions.Threads(threads);
        var first = scheduler.Add(new CaptureVersion { Version = &original }, default);
        scheduler.Run(World, opts);
        Assert.That(original, Is.Zero);
        uint originalFinished = World.GlobalVersion - 1;
        uint* seen = stackalloc uint[64];
        var desc = default(SystemDesc).After(first);
        for (int i = 0; i < 64; i++)
        {
            seen[i] = uint.MaxValue;
            scheduler.Add(new CaptureVersion { Version = seen + i }, desc);
        }

        scheduler.Run(World, opts);
        Assert.That(original, Is.EqualTo(originalFinished));
        for (int i = 0; i < 64; i++) Assert.That(seen[i], Is.Zero);
    }

    [Test]
    public void IndependentReaderAndWriterOnDifferentTypes([Values(1, 4)] int threads)
    {
        // a reader filtering on CfB does not depend on the CfA writer; it sees no change from it
        Spawn(3000, P, CA, CB);
        var filteredB = World.Query().With<CfB>().WithChangeFilter<CfB>().Build();
        var plainA = World.Query().With<CfA>().Build();
        var seen = new List<int>();
        using var s = new SystemScheduler();
        s.Add(new Writer { Query = plainA, Every = 1 }, SystemDesc.FromQuery(plainA.Desc).Write<CfA>());
        var reader = s.Add(new Reader { Query = filteredB, Seen = seen }, SystemDesc.FromQuery(filteredB.Desc));
        Assert.That(s.GetDependencies(reader), Is.Empty);
        for (int run = 0; run < 4; run++) s.Run(World, ScheduleOptions.Threads(threads));
        int chunks = filteredB.CalculateChunkCountWithoutFiltering();
        Assert.That(seen, Is.EqualTo(new[] { chunks, 0, 0, 0 }));
    }

    [Test]
    public void SystemDoesNotSeeItsOwnWrites([Values(1, 4)] int threads)
    {
        var es = Spawn(3000, P, CA);
        var filtered = World.Query().With<CfA>().WithChangeFilter<CfA>().Build();
        var plain = World.Query().With<CfA>().Build();
        var seen = new List<int>();
        using var s = new SystemScheduler();
        s.Add(new SelfWriter { Filtered = filtered, Plain = plain, Seen = seen }, SystemDesc.FromQuery(filtered.Desc).Write<CfA>());
        for (int run = 0; run < 3; run++) s.Run(World, ScheduleOptions.Threads(threads));
        World.SetComponent(es[0], new CfA(1)); // main thread, between runs, no IncrementVersion
        s.Run(World, ScheduleOptions.Threads(threads));
        s.Run(World, ScheduleOptions.Threads(threads));
        int chunks = plain.CalculateChunkCount();
        Assert.That(seen, Is.EqualTo(new[] { chunks, 0, 0, 1, 0 }));
    }

    [Test]
    public void MainThreadWritesBetweenRunsAreSeen()
    {
        var es = Spawn(10, P, CA);
        var filtered = World.Query().With<CfA>().WithChangeFilter<CfA>().Build();
        var seen = new List<int>();
        using var s = new SystemScheduler();
        s.Add(new Reader { Query = filtered, Seen = seen }, SystemDesc.FromQuery(filtered.Desc));
        s.Run(World);
        s.Run(World);
        World.SetComponent(es[0], new CfA(1)); // no IncrementVersion: the scheduler already advanced past the reader
        s.Run(World);
        s.Run(World);
        // a command buffer played back on the main thread between runs counts too
        var ecb = World.CreateCommandBuffer();
        try
        {
            ecb.SetComponent(es[1], new CfA(2));
            ecb.Playback(ref World);
        }
        finally { ecb.Dispose(); }
        s.Run(World);
        // and so does a structural change
        World.CreateEntity(new Position(), new CfA(3));
        s.Run(World);
        Assert.That(seen, Is.EqualTo(new[] { 1, 0, 1, 0, 1, 1 }));
    }

    [Test]
    public void ReadQueryDeclaresChangeFilterTypesAsReads()
    {
        var desc = World.Query().With<Position>().WithDisabled<EnA>().WithChangeFilter<CfA>().Without<EnB>().Without<Health>().Desc;
        var sd = SystemDesc.FromQuery(desc);
        var reads = Enumerable.Range(0, sd.ReadCount).Select(sd.GetRead).ToHashSet();
        Assert.That(reads, Does.Contain(ComponentType<Position>.Value.TypeIndex));
        Assert.That(reads, Does.Contain(ComponentType<EnA>.Value.TypeIndex));
        Assert.That(reads, Does.Contain(CA.TypeIndex), "change-filter type is read");
        Assert.That(reads, Does.Contain(ComponentType<EnB>.Value.TypeIndex), "enableable None type is read");
        Assert.That(reads, Does.Not.Contain(ComponentType<Health>.Value.TypeIndex), "plain None type only filters archetypes");

        var viaReadQuery = default(SystemDesc).ReadQuery(desc);
        Assert.That(Enumerable.Range(0, viaReadQuery.ReadCount).Select(viaReadQuery.GetRead), Does.Contain(CA.TypeIndex));

        // a change filter alone (type in no other list) orders the system against a writer of that type
        var onlyChange = World.Query().With<Position>().WithChangeFilter<CfB>().Desc;
        using var s = new SystemScheduler();
        var w = s.Add(new Writer(), default(SystemDesc).Write<CfB>());
        var r = s.Add(new Reader { Seen = new List<int>() }, SystemDesc.FromQuery(onlyChange));
        Assert.That(s.GetDependencies(r), Is.EqualTo(new[] { w }));

        // a type written by the system stays written
        var rw = SystemDesc.FromQuery(onlyChange).Write<CfB>().ReadQuery(onlyChange);
        Assert.That(Enumerable.Range(0, rw.WriteCount).Select(rw.GetWrite), Does.Contain(CB.TypeIndex));
    }
}
