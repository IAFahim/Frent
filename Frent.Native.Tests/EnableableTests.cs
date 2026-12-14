using System.Runtime.InteropServices;

namespace Frent.Native.Tests;

public struct EnA : IEnableableComponent { public int V; public EnA(int v) => V = v; }
public struct EnB : IEnableableComponent { public long V; }
public struct EnTag : IEnableableComponent { }

/// <summary>Checks internal enable-bit invariants: each chunk's disabled count equals the cleared bits of its rows.</summary>
internal static unsafe class EnableInvariants
{
    public static void Check(NativeWorld world)
    {
        WorldData* w = world._data;
        for (int ai = 0; ai < w->ArchetypeCount; ai++)
        {
            ArchetypeData* a = w->Archetypes[ai];
            for (int ci = 0; ci < a->ChunkCount; ci++)
            {
                ChunkHeader* c = a->Chunks[ci];
                Assert.That(c->Archetype == a, "chunk archetype");
                for (int s = 0; s < a->EnableableCount; s++)
                {
                    ulong* bits = EnableOps.BitsOf(a, c, s);
                    int zeros = 0;
                    for (int r = 0; r < c->Count; r++) if (!EnableOps.Get(bits, r)) zeros++;
                    Assert.That(EnableOps.Counts(a, c)[s], Is.EqualTo(zeros), $"disabled count of archetype {ai} chunk {ci} slot {s}");
                }
            }
        }
    }
}

public unsafe class EnableableTests : WorldTest
{
    [Test]
    public void TypesReportTheirKind()
    {
        Assert.That(ComponentType<EnA>.Value.IsEnableable, Is.True);
        Assert.That(ComponentType<EnA>.Value.IsBuffer, Is.False);
        Assert.That(ComponentType<EnTag>.Value.IsEnableable && ComponentType<EnTag>.Value.IsTag, Is.True);
        Assert.That(ComponentType<Position>.Value.IsEnableable, Is.False);
        var arch = World.GetOrCreateArchetype(ComponentType<EnA>.Value, ComponentType<Position>.Value);
        Assert.That(arch.GetComponentType(0).IsEnableable || arch.GetComponentType(1).IsEnableable, Is.True);
    }

    [Test]
    public void ComponentsStartEnabledAndToggle()
    {
        var e = World.CreateEntity(new Position(1, 2, 3), new EnA(5));
        Assert.That(World.IsComponentEnabled<EnA>(e), Is.True);
        Assert.That(World.IsComponentEnabled<Position>(e), Is.True, "a plain component counts as enabled");
        World.SetComponentEnabled<EnA>(e, false);
        Assert.That(World.IsComponentEnabled<EnA>(e), Is.False);
        Assert.That(World.HasComponent<EnA>(e), Is.True, "disabling is not removing");
        Assert.That(World.GetComponent<EnA>(e).V, Is.EqualTo(5));
        World.SetComponentEnabled<EnA>(e, true);
        Assert.That(World.IsComponentEnabled<EnA>(e), Is.True);
        Assert.Throws<InvalidOperationException>(() => World.SetComponentEnabled<Position>(e, false));
        Assert.Throws<InvalidOperationException>(() => World.SetComponentEnabled<EnB>(e, false));
        EnableInvariants.Check(World);
    }

    [Test]
    public void SystemDescReadsFilterTypes()
    {
        var desc = World.Query().With<Position>().WithDisabled<EnA>().WithPresent<EnB>().Without<EnTag>().Without<Health>().Desc;
        var reads = SystemDesc.FromQuery(desc);
        var set = new HashSet<int>();
        for (int i = 0; i < reads.ReadCount; i++) set.Add(reads.GetRead(i));
        Assert.That(set, Does.Contain(ComponentType<Position>.Value.TypeIndex));
        Assert.That(set, Does.Contain(ComponentType<EnA>.Value.TypeIndex));
        Assert.That(set, Does.Contain(ComponentType<EnB>.Value.TypeIndex));
        Assert.That(set, Does.Contain(ComponentType<EnTag>.Value.TypeIndex), "enableable None type: its enable bits are read");
        Assert.That(set, Does.Not.Contain(ComponentType<Health>.Value.TypeIndex), "plain None type reads nothing");
        var ignoring = SystemDesc.FromQuery(desc.WithOptions(QueryOptions.IgnoreEnabledState));
        for (int i = 0; i < ignoring.ReadCount; i++) Assert.That(ignoring.GetRead(i), Is.Not.EqualTo(ComponentType<EnTag>.Value.TypeIndex));
    }

    [Test]
    public void QueriesFilterByEnabledState()
    {
        var es = new List<Entity>();
        for (int i = 0; i < 1000; i++) es.Add(World.CreateEntity(new Position(i, 0, 0), new EnA(i)));
        for (int i = 0; i < 1000; i += 3) World.SetComponentEnabled<EnA>(es[i], false);
        int disabled = (1000 + 2) / 3;

        var with = World.Query().With<EnA>().Build();
        var without = World.Query().With<Position>().Without<EnA>().Build();
        var withDisabled = World.Query().WithDisabled<EnA>().Build();
        var present = World.Query().WithPresent<EnA>().Build();
        var ignore = World.Query().With<EnA>().WithOptions(QueryOptions.IgnoreEnabledState).Build();
        var ignoreWithout = World.Query().With<Position>().Without<EnA>().WithOptions(QueryOptions.IgnoreEnabledState).Build();

        Assert.That(with.CalculateEntityCount(), Is.EqualTo(1000 - disabled));
        Assert.That(with.CalculateEntityCountWithoutFiltering(), Is.EqualTo(1000));
        Assert.That(without.CalculateEntityCount(), Is.EqualTo(disabled));
        Assert.That(withDisabled.CalculateEntityCount(), Is.EqualTo(disabled));
        Assert.That(present.CalculateEntityCount(), Is.EqualTo(1000));
        Assert.That(ignore.CalculateEntityCount(), Is.EqualTo(1000));
        Assert.That(ignoreWithout.CalculateEntityCount(), Is.EqualTo(0));

        var sum = new SumEnA();
        with.ForEach<SumEnA, EnA>(ref sum);
        long expected = 0;
        for (int i = 0; i < 1000; i++) if (i % 3 != 0) expected += i;
        Assert.That(sum.Sum, Is.EqualTo(expected));
        Assert.That(sum.Count, Is.EqualTo(1000 - disabled));

        var sumD = new SumEnA();
        withDisabled.ForEach<SumEnA, EnA>(ref sumD);
        Assert.That(sumD.Count, Is.EqualTo(disabled));

        var seen = new HashSet<Entity>();
        var collect = new CollectPos { Seen = GCHandle.Alloc(seen) };
        without.ForEachWithEntity<CollectPos, Position>(ref collect);
        collect.Seen.Free();
        Assert.That(seen.Count, Is.EqualTo(disabled));
        foreach (var e in seen) Assert.That(World.IsComponentEnabled<EnA>(e), Is.False);
    }

    [Test]
    public void AnyCountsOnlyEnabledTypes()
    {
        var a = World.CreateEntity(new EnA(1));                       // EnA on
        var b = World.CreateEntity(new EnA(2));                       // EnA off
        var c = World.CreateEntity(new EnA(3), new EnB());            // EnA off, EnB on
        var d = World.CreateEntity(new EnA(4), new EnB());            // both off
        var e = World.CreateEntity(new EnA(5), new Health(1));        // EnA off, Health (plain) present
        World.SetComponentEnabled<EnA>(b, false);
        World.SetComponentEnabled<EnA>(c, false);
        World.SetComponentEnabled<EnA>(d, false);
        World.SetComponentEnabled<EnB>(d, false);
        World.SetComponentEnabled<EnA>(e, false);
        var any = World.Query().WithAny<EnA>().WithAny<EnB>().WithAny<Health>().Build();
        var got = Collect(any);
        Assert.That(got, Is.EquivalentTo(new[] { a, c, e }));
        _ = b;
    }

    [Test]
    public void FullyEnabledChunksNeedNoMask()
    {
        for (int i = 0; i < 2000; i++) World.CreateEntity(new Position(), new EnA(i));
        var q = World.Query().With<EnA>().Build();
        ulong* mask = stackalloc ulong[ChunkView.EnabledMaskWords];
        foreach (var chunk in q.GetChunkIterator())
            Assert.That(chunk.GetEnabledMask(mask), Is.False);
        // one disabled row: exactly that chunk needs a mask
        var first = q.GetChunkIterator();
        first.MoveNext();
        Entity victim = first.Current.Entities[7];
        World.SetComponentEnabled<EnA>(victim, false);
        int masked = 0;
        foreach (var chunk in q.GetChunkIterator())
        {
            if (!chunk.GetEnabledMask(mask)) continue;
            masked++;
            var rows = new ChunkEntityEnumerator(true, mask, chunk.Count);
            int n = 0;
            while (rows.NextEntityIndex(out int i))
            {
                Assert.That(chunk.Entities[i], Is.Not.EqualTo(victim));
                n++;
            }
            Assert.That(n, Is.EqualTo(chunk.Count - 1));
            Assert.That(chunk.CountDisabled(ComponentType<EnA>.Value), Is.EqualTo(1));
        }
        Assert.That(masked, Is.EqualTo(1));
    }

    [Test]
    public void ChunkWithNothingEnabledIsSkipped()
    {
        var es = new Entity[100];
        for (int i = 0; i < es.Length; i++) es[i] = World.CreateEntity(new EnA(i));
        foreach (var e in es) World.SetComponentEnabled<EnA>(e, false);
        var q = World.Query().With<EnA>().Build();
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(0));
        Assert.That(q.CalculateChunkCount(), Is.EqualTo(0));
        Assert.That(q.IsEmpty, Is.True);
        var sum = new SumEnA();
        q.ForEach<SumEnA, EnA>(ref sum);
        Assert.That(sum.Count, Is.EqualTo(0));
    }

    [Test]
    public void BitsFollowEntitiesThroughMovesAndSwapBack()
    {
        var rng = new Random(5);
        var es = new List<Entity>();
        var state = new Dictionary<Entity, bool>();
        for (int i = 0; i < 3000; i++)
        {
            var e = World.CreateEntity(new EnA(i), new Position(i, 0, 0));
            es.Add(e);
            bool on = rng.Next(2) == 0;
            World.SetComponentEnabled<EnA>(e, on);
            state[e] = on;
        }
        // moves: add/remove data and tags, destroy (swap-back from other chunks)
        for (int i = 0; i < 3000; i += 2) World.AddComponent(es[i], new Health(i));
        for (int i = 0; i < 3000; i += 5) World.AddComponent<TagA>(es[i]);
        for (int i = 0; i < 3000; i += 4) World.RemoveComponent<Position>(es[i]);
        for (int i = 0; i < 3000; i += 7) { World.DestroyEntity(es[i]); state.Remove(es[i]); }
        EnableInvariants.Check(World);
        foreach (var (e, on) in state) Assert.That(World.IsComponentEnabled<EnA>(e), Is.EqualTo(on));
        Assert.That(World.Query().With<EnA>().Build().CalculateEntityCount(), Is.EqualTo(state.Values.Count(v => v)));
    }

    [Test]
    public void BulkChangesKeepBits()
    {
        var es = new List<Entity>();
        for (int i = 0; i < 5000; i++) es.Add(World.CreateEntity(new EnA(i), new Position()));
        for (int i = 0; i < 5000; i += 3) World.SetComponentEnabled<EnA>(es[i], false);
        var present = World.Query().WithPresent<EnA>().Build();
        World.AddComponent<TagA>(present);                 // tag: relabel
        EnableInvariants.Check(World);
        World.AddComponent(present, new Health(9));        // data: run copies
        EnableInvariants.Check(World);
        World.AddComponent<EnTag>(present);               // enableable tag: layout changes, rows copied, new bit on
        EnableInvariants.Check(World);
        World.RemoveComponent<Health>(present);
        World.RemoveComponent<TagA>(present);
        EnableInvariants.Check(World);
        for (int i = 0; i < 5000; i++)
        {
            Assert.That(World.IsComponentEnabled<EnA>(es[i]), Is.EqualTo(i % 3 != 0), $"entity {i}");
            Assert.That(World.IsComponentEnabled<EnTag>(es[i]), Is.True);
        }
    }

    [Test]
    public void RelabelMergeOfPartialChunksKeepsBits()
    {
        // dst archetype already has a partial chunk: the bulk tag add merges two partial chunks row by row
        var pre = new List<Entity>();
        for (int i = 0; i < 100; i++) { var e = World.CreateEntity(new EnA(i), new TagA()); pre.Add(e); if (i % 2 == 0) World.SetComponentEnabled<EnA>(e, false); }
        var src = new List<Entity>();
        for (int i = 0; i < 1500; i++) { var e = World.CreateEntity(new EnA(i)); src.Add(e); if (i % 5 == 0) World.SetComponentEnabled<EnA>(e, false); }
        World.AddComponent<TagA>(World.Query().With<EnA>().Without<TagA>().WithOptions(QueryOptions.IgnoreEnabledState).Build());
        EnableInvariants.Check(World);
        for (int i = 0; i < pre.Count; i++) Assert.That(World.IsComponentEnabled<EnA>(pre[i]), Is.EqualTo(i % 2 != 0));
        for (int i = 0; i < src.Count; i++) Assert.That(World.IsComponentEnabled<EnA>(src[i]), Is.EqualTo(i % 5 != 0));
    }

    [Test]
    public void BulkOpsByQueryRespectTheFilter()
    {
        var es = new List<Entity>();
        for (int i = 0; i < 1000; i++) es.Add(World.CreateEntity(new EnA(i)));
        for (int i = 0; i < 1000; i += 2) World.SetComponentEnabled<EnA>(es[i], false);
        var enabled = World.Query().With<EnA>().Build();
        World.AddComponent(enabled, new Health(4));
        for (int i = 0; i < 1000; i++) Assert.That(World.HasComponent<Health>(es[i]), Is.EqualTo(i % 2 == 1));
        World.DestroyEntities(enabled);
        for (int i = 0; i < 1000; i++) Assert.That(World.Exists(es[i]), Is.EqualTo(i % 2 == 0));
        World.RemoveComponent<EnA>(World.Query().WithDisabled<EnA>().Build());
        for (int i = 0; i < 1000; i += 2) Assert.That(World.HasComponent<EnA>(es[i]), Is.False);
        EnableInvariants.Check(World);
    }

    [Test]
    public void LookupTogglesFromParallelJobs()
    {
        var es = new Entity[40_000];
        var arch = World.GetOrCreateArchetype(ComponentType<EnA>.Value, ComponentType<Position>.Value);
        World.CreateEntities(arch, es.AsSpan());
        var q = World.Query().WithPresent<EnA>().With<Position>().Build();
        var job = new ToggleOdd { Lookup = World.GetComponentLookup<EnA>() };
        q.ScheduleParallelForEachWithEntity<ToggleOdd, Position>(job, ScheduleOptions.Threads(4, 1));
        EnableInvariants.Check(World);
        var ro = World.GetComponentLookup<EnA>(readOnly: true);
        for (int i = 0; i < es.Length; i++)
            Assert.That(ro.IsComponentEnabled(es[i]), Is.EqualTo((es[i].Index & 1) == 0));
        Assert.That(World.Query().With<EnA>().Build().CalculateEntityCount(), Is.EqualTo(es.Count(e => (e.Index & 1) == 0)));
        Assert.That(ro.IsComponentEnabled(Entity.Null), Is.False);
    }

    [Test]
    public void SettingEnabledStateBumpsChangeVersion()
    {
        var e = World.CreateEntity(new EnA(1));
        World.IncrementVersion();
        uint since = World.GlobalVersion;
        World.IncrementVersion();
        var q = World.Query().WithPresent<EnA>().Build();
        var it = q.GetChunkIterator(); it.MoveNext();
        Assert.That(it.Current.DidChange(ComponentType<EnA>.Value, since), Is.False);
        World.SetComponentEnabled<EnA>(e, false);
        it = q.GetChunkIterator(); it.MoveNext();
        Assert.That(it.Current.DidChange(ComponentType<EnA>.Value, since), Is.True);
    }

    [Test]
    public void ParallelForEachAndChunkJobsSkipDisabled()
    {
        var es = new Entity[50_000];
        var arch = World.GetOrCreateArchetype(ComponentType<EnA>.Value, ComponentType<Counter>.Value);
        World.CreateEntities(arch, es.AsSpan());
        var rng = new Random(9);
        int on = 0;
        foreach (var e in es)
        {
            bool b = rng.Next(3) != 0;
            if (!b) World.SetComponentEnabled<EnA>(e, false); else on++;
        }
        var q = World.Query().With<EnA>().With<Counter>().Build();
        q.ScheduleParallelForEach<Visit, Counter>(new Visit(), ScheduleOptions.Threads(4, 1));
        foreach (var e in es) Assert.That(World.GetComponent<Counter>(e).Visits, Is.EqualTo(World.IsComponentEnabled<EnA>(e) ? 1 : 0));

        q.ScheduleParallel(new VisitChunks { Counter = ComponentType<Counter>.Value }, ScheduleOptions.Threads(4, 1));
        foreach (var e in es) Assert.That(World.GetComponent<Counter>(e).Visits, Is.EqualTo(World.IsComponentEnabled<EnA>(e) ? 2 : 0));

        int cached = q.UpdateChunkCache();
        long viaGetChunk = 0;
        ulong* mask = stackalloc ulong[ChunkView.EnabledMaskWords];
        for (int i = 0; i < cached; i++)
        {
            var chunk = q.GetChunk(i);
            var rows = new ChunkEntityEnumerator(chunk.GetEnabledMask(mask), mask, chunk.Count);
            while (rows.NextRun(out int s, out int end)) viaGetChunk += end - s;
        }
        Assert.That(viaGetChunk, Is.EqualTo(on));
    }

    [Test]
    public void MaskedRowLoopsVisitExactlyTheEnabledRows([Values(1, 3, 8, 63, 64, 65, 200)] int maxRun, [Values(false, true)] bool viaDisabled)
    {
        // runs of random length (contiguous words, partial words, runs across word and chunk boundaries) checked against
        // ForEach, ForEachWithEntity and ScheduleParallelForEach with one-row batches (ranges that start mid-word)
        var es = new Entity[20_000];
        var arch = World.GetOrCreateArchetype(ComponentType<EnA>.Value, ComponentType<Counter>.Value);
        World.CreateEntities(arch, es.AsSpan());
        var rng = new Random(maxRun * 31 + (viaDisabled ? 1 : 0));
        var expect = new bool[es.Length];
        bool on = rng.Next(2) == 0;
        for (int i = 0; i < es.Length;)
        {
            int len = 1 + rng.Next(maxRun);
            for (int k = 0; k < len && i < es.Length; k++, i++)
            {
                expect[i] = viaDisabled ? !on : on;
                if (!on) World.SetComponentEnabled<EnA>(es[i], false);
            }
            on = !on;
        }
        var q = viaDisabled
            ? World.Query().WithDisabled<EnA>().With<Counter>().Build()
            : World.Query().With<EnA>().With<Counter>().Build();
        var visit = new Visit();
        q.ForEach<Visit, Counter>(ref visit);
        for (int i = 0; i < es.Length; i++) Assert.That(World.GetComponent<Counter>(es[i]).Visits, Is.EqualTo(expect[i] ? 1 : 0), $"ForEach row {i}");
        var check = new CheckEntity { Counter = ComponentType<Counter>.Value };
        q.ForEachWithEntity<CheckEntity, Counter>(ref check);
        for (int i = 0; i < es.Length; i++) Assert.That(World.GetComponent<Counter>(es[i]).Visits, Is.EqualTo(expect[i] ? 2 : 0), $"ForEachWithEntity row {i}");
        q.ScheduleParallelForEach<Visit, Counter>(new Visit(), ScheduleOptions.Threads(4, 1));
        for (int i = 0; i < es.Length; i++) Assert.That(World.GetComponent<Counter>(es[i]).Visits, Is.EqualTo(expect[i] ? 3 : 0), $"parallel row {i}");
    }

    private struct CheckEntity : IForEachWithEntity<Counter>
    {
        public ComponentType Counter;
        public void Execute(Entity e, ref Counter c)
        {
            if (c.Visits != 1) throw new InvalidOperationException("wrong row");
            c.Visits++;
        }
    }

    [Test]
    public void CommandBufferSetsEnabledState()
    {
        var es = new Entity[200];
        for (int i = 0; i < es.Length; i++) es[i] = World.CreateEntity(new EnA(i), new Position());
        var ecb = World.CreateCommandBuffer();
        try
        {
            // in-place fast path (only SetEnabled)
            for (int i = 0; i < es.Length; i += 2) ecb.SetComponentEnabled<EnA>(es[i], false);
            ecb.Playback(ref World);
            for (int i = 0; i < es.Length; i++) Assert.That(World.IsComponentEnabled<EnA>(es[i]), Is.EqualTo(i % 2 == 1));

            // grouped path: SetEnabled together with moves, deferred creates, parallel writer
            var w = ecb.AsParallelWriter();
            var ct = ComponentType<EnA>.Value;
            for (int i = 0; i < 20; i++)
            {
                ecb.AddComponent(es[i], new Health(i));
                ecb.SetComponentEnabled<EnA>(es[i], i % 3 == 0);
            }
            w.SetComponentEnabled(5, es[100], ct, false);
            w.SetComponentEnabled(5, es[101], ct, false);
            var d = ecb.CreateEntity(World.GetOrCreateArchetype(ct));
            ecb.SetComponentEnabled<EnA>(d, false);
            // remove + add in one group: the component comes back enabled
            ecb.RemoveComponent<EnA>(es[50]);
            ecb.AddComponent(es[50], new EnA(77));
            ecb.Playback(ref World);
            for (int i = 0; i < 20; i++) Assert.That(World.IsComponentEnabled<EnA>(es[i]), Is.EqualTo(i % 3 == 0));
            Assert.That(World.IsComponentEnabled<EnA>(es[100]), Is.False);
            Assert.That(World.IsComponentEnabled<EnA>(es[101]), Is.False);
            Assert.That(World.IsComponentEnabled<EnA>(es[50]), Is.True);
            Assert.That(World.GetComponent<EnA>(es[50]).V, Is.EqualTo(77));
            var created = World.Query().WithDisabled<EnA>().Without<Position>().Build();
            Assert.That(created.CalculateEntityCount(), Is.EqualTo(1));

            ecb.SetComponentEnabled<Health>(es[0], false);
            Assert.Throws<InvalidOperationException>(() => ecb.Playback(ref World));
            EnableInvariants.Check(World);
        }
        finally { ecb.Dispose(); }
    }

    private List<Entity> Collect(NativeQuery q)
    {
        var list = new List<Entity>();
        ulong* mask = stackalloc ulong[ChunkView.EnabledMaskWords];
        foreach (var chunk in q.GetChunkIterator())
        {
            var rows = new ChunkEntityEnumerator(chunk.GetEnabledMask(mask), mask, chunk.Count);
            while (rows.NextEntityIndex(out int i)) list.Add(chunk.Entities[i]);
        }
        Assert.That(list.Count, Is.EqualTo(q.CalculateEntityCount()));
        return list;
    }

    private struct SumEnA : IForEach<EnA>
    {
        public long Sum;
        public int Count;
        public void Execute(ref EnA c) { Sum += c.V; Count++; }
    }

    private struct CollectPos : IForEachWithEntity<Position>
    {
        public GCHandle Seen;
        public void Execute(Entity e, ref Position p) => ((HashSet<Entity>)Seen.Target!).Add(e);
    }

    private struct ToggleOdd : IForEachWithEntity<Position>
    {
        public ComponentLookup<EnA> Lookup;
        public void Execute(Entity e, ref Position p)
        {
            if ((e.Index & 1) != 0) Lookup.SetComponentEnabled(e, false);
        }
    }

    private struct Visit : IForEach<Counter>
    {
        public void Execute(ref Counter c) => c.Visits++;
    }

    private struct VisitChunks : IChunkJob
    {
        public ComponentType Counter;
        public void Execute(in ChunkView chunk, int chunkIndexInQuery)
        {
            ulong* mask = stackalloc ulong[ChunkView.EnabledMaskWords];
            Counter* c = chunk.GetComponents<Counter>(Counter);
            var rows = new ChunkEntityEnumerator(chunk.GetEnabledMask(mask), mask, chunk.Count);
            while (rows.NextEntityIndex(out int i)) c[i].Visits++;
        }
    }
}
