namespace Frent.Native.Tests;

public struct Pair<TA, TB> where TA : unmanaged where TB : unmanaged { public TA A; public TB B; }

/// <summary>Bulk structural changes by query (relabel and contiguous copy paths), packing and entity locations.</summary>
public unsafe class BulkTests : WorldTest
{
    private static void AssertPacked(Archetype a)
    {
        int total = 0;
        for (int c = 0; c < a.ChunkCount; c++)
        {
            var ch = a.GetChunk(c);
            total += ch.Count;
            Assert.That(ch.Count, Is.GreaterThan(0), "no empty chunk is kept");
            if (c < a.ChunkCount - 1) Assert.That(ch.Count, Is.EqualTo(a.ChunkCapacity), "only the last chunk may be partial");
        }
        Assert.That(total, Is.EqualTo(a.EntityCount));
    }

    /// <summary>Every row's entity resolves back to that row (location table and entity column agree).</summary>
    private void AssertLocations(Archetype a, ComponentType probe)
    {
        for (int c = 0; c < a.ChunkCount; c++)
        {
            var ch = a.GetChunk(c);
            byte* col = (byte*)ch.GetComponentsRaw(probe);
            int bad = 0;
            for (int i = 0; i < ch.Count; i++)
            {
                Entity e = ch.Entities[i];
                if (!World.Exists(e) || World.GetArchetype(e) != a) bad++;
                else if (col != null && World.GetComponentPtr(e, probe) != col + i * probe.Size) bad++;
            }
            Assert.That(bad, Is.EqualTo(0), "rows whose entity does not resolve back to the row");
        }
    }

    [Test]
    public void AddTagToQueryRelabelsWholeChunks()
    {
        var src = World.GetOrCreateArchetype(ComponentType<Position>.Value, ComponentType<Velocity>.Value);
        int n = src.ChunkCapacity * 5 + 17;
        var es = new Entity[n];
        World.CreateEntities(src, es);
        for (int i = 0; i < n; i++) World.GetComponent<Position>(es[i]).X = i;
        var before = new nint[n];
        for (int i = 0; i < n; i++) before[i] = (nint)World.GetComponentPtr(es[i], ComponentType<Position>.Value);
        int chunks = World.TotalChunkCount;

        World.AddComponent<TagA>(World.Query().With<Position>().Build());

        var dst = World.GetArchetype(es[0]);
        Assert.That(dst.Has(ComponentType<TagA>.Value));
        Assert.That(src.EntityCount, Is.EqualTo(0));
        Assert.That(src.ChunkCount, Is.EqualTo(0));
        Assert.That(dst.EntityCount, Is.EqualTo(n));
        Assert.That(World.TotalChunkCount, Is.EqualTo(chunks), "no chunk allocated");
        for (int i = 0; i < n; i++)
        {
            Assert.That(World.HasComponent<TagA>(es[i]));
            Assert.That((nint)World.GetComponentPtr(es[i], ComponentType<Position>.Value), Is.EqualTo(before[i]), "rows did not move");
            Assert.That(World.GetComponent<Position>(es[i]).X, Is.EqualTo((float)i));
        }
        AssertPacked(dst);

        // and back: remove the tag again, same fast path
        World.RemoveComponent<TagA>(World.Query().With<TagA>().Build());
        Assert.That(World.GetArchetype(es[0]), Is.EqualTo(src));
        for (int i = 0; i < n; i++)
            Assert.That((nint)World.GetComponentPtr(es[i], ComponentType<Position>.Value), Is.EqualTo(before[i]));
        Assert.That(World.TotalChunkCount, Is.EqualTo(chunks));
    }

    [TestCase(100, 17)]     // dst partial is fuller: src's tail moves into it
    [TestCase(17, 100)]     // src tail is fuller: dst partial moves into it
    [TestCase(300, 400)]    // overflow: one full chunk plus one partial
    [TestCase(100, 0)]      // src ends with a full chunk
    [TestCase(0, 50)]       // dst empty
    public void RelabelMergesPartialChunks(int dstExisting, int srcTail)
    {
        var pos = ComponentType<Position>.Value;
        var src = World.GetOrCreateArchetype(pos, ComponentType<Health>.Value);
        var dst = World.GetOrCreateArchetype(pos, ComponentType<Health>.Value, ComponentType<TagB>.Value);
        Assert.That(dst.ChunkCapacity, Is.EqualTo(src.ChunkCapacity));
        int cap = src.ChunkCapacity;
        var all = new Dictionary<Entity, int>();
        var a = new Entity[dstExisting];
        World.CreateEntities(dst, a);
        var b = new Entity[cap * 3 + srcTail];
        World.CreateEntities(src, b);
        int k = 0;
        foreach (var e in a.Concat(b)) { World.GetComponent<Health>(e).Value = k; all[e] = k++; }

        World.AddComponent<TagB>(World.Query().With<Health>().Build());

        Assert.That(dst.EntityCount, Is.EqualTo(all.Count));
        Assert.That(src.EntityCount, Is.EqualTo(0));
        AssertPacked(dst);
        AssertLocations(dst, ComponentType<Health>.Value);
        foreach (var (e, v) in all) Assert.That(World.GetComponent<Health>(e).Value, Is.EqualTo(v));
        Assert.That(dst.ChunkCount, Is.EqualTo((all.Count + cap - 1) / cap));
        World.TrimFreeChunks();
    }

    [Test]
    public void AddDataComponentToQueryCopiesContiguously()
    {
        var pos = ComponentType<Position>.Value;
        var a1 = World.GetOrCreateArchetype(pos);
        var a2 = World.GetOrCreateArchetype(pos, ComponentType<Health>.Value);
        var a3 = World.GetOrCreateArchetype(pos, ComponentType<TagB>.Value);
        var expect = new Dictionary<Entity, int>();
        foreach (var (arch, n) in new[] { (a1, 1500), (a2, 40), (a3, 700) })
        {
            var es = new Entity[n];
            World.CreateEntities(arch, es);
            foreach (var e in es) { World.GetComponent<Position>(e).X = expect.Count; expect[e] = expect.Count; }
        }
        // some entities already have Velocity, and the destination archetype Pos+Vel is partly filled
        var pv = new Entity[33];
        World.CreateEntities(World.GetOrCreateArchetype(pos, ComponentType<Velocity>.Value), pv);
        foreach (var e in pv) { World.GetComponent<Position>(e).X = expect.Count; expect[e] = expect.Count; }

        World.AddComponent(World.Query().With<Position>().Build(), new Velocity(1, 2, 3));

        foreach (var (e, v) in expect)
        {
            Assert.That(World.GetComponent<Position>(e).X, Is.EqualTo((float)v));
            Assert.That(World.GetComponent<Velocity>(e).Z, Is.EqualTo(3f), "value set, also on entities that had it");
        }
        Assert.That(a1.EntityCount + a2.EntityCount + a3.EntityCount, Is.EqualTo(0));
        var dst = World.GetOrCreateArchetype(pos, ComponentType<Velocity>.Value);
        Assert.That(dst.EntityCount, Is.EqualTo(1500 + 33));
        AssertPacked(dst);
        AssertLocations(dst, ComponentType<Velocity>.Value);
        Assert.That(World.FreeChunkCount, Is.GreaterThan(0), "drained source chunks are pooled");
    }

    [Test]
    public void BulkAddZeroedAndRemoveData()
    {
        var es = new Entity[2000];
        World.CreateEntities(World.GetOrCreateArchetype(ComponentType<Position>.Value, ComponentType<Velocity>.Value), es);
        for (int i = 0; i < es.Length; i++) World.GetComponent<Velocity>(es[i]).Y = i;
        var q = World.Query().With<Velocity>().Build();
        World.AddComponent<Health>(q);
        foreach (var e in es) Assert.That(World.GetComponent<Health>(e).Value, Is.EqualTo(0));
        World.RemoveComponent<Position>(q);
        for (int i = 0; i < es.Length; i++)
        {
            Assert.That(World.HasComponent<Position>(es[i]), Is.False);
            Assert.That(World.GetComponent<Velocity>(es[i]).Y, Is.EqualTo((float)i));
        }
        World.RemoveComponent<Rotation>(q); // absent everywhere: no-op
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(2000));
        World.DestroyEntities(q);
        Assert.That(World.EntityCount, Is.EqualTo(0));
        Assert.That(World.FreeChunkCount, Is.EqualTo(World.TotalChunkCount));
    }

    [Test]
    public void BulkOpsKeepCachedQueriesAndChangeVersionsCurrent()
    {
        var es = new Entity[1200];
        World.CreateEntities(World.GetOrCreateArchetype(ComponentType<Health>.Value), es);
        var tagged = World.Query().With<Health>().With<TagC>().Build();
        Assert.That(tagged.UpdateChunkCache(), Is.EqualTo(0));
        World.IncrementVersion();
        uint v = World.GlobalVersion;
        World.AddComponent<TagC>(World.Query().With<Health>().Build());
        int chunks = tagged.UpdateChunkCache();
        Assert.That(chunks, Is.GreaterThan(0));
        int count = 0;
        for (int i = 0; i < chunks; i++)
        {
            var ch = tagged.GetChunk(i);
            count += ch.Count;
            Assert.That(ch.DidChange(ComponentType<Health>.Value, v - 1));
        }
        Assert.That(count, Is.EqualTo(1200));
    }

    [Test]
    public void QueryFromAnotherWorldThrows()
    {
        var other = NativeWorld.Create();
        try
        {
            var q = other.Query().With<Health>().Build();
            Assert.Throws<ArgumentException>(() => World.AddComponent<TagA>(q));
        }
        finally { other.Dispose(); }
    }

    [Test]
    public void EdgesBeyondTheDenseRangeUseTheFallbackMap()
    {
        if (!System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported)
            Assert.Ignore("Builds hundreds of component types at run time, which ahead-of-time runtimes cannot do.");
        // register enough types that some indices pass the dense edge range (256)
        Type[] baseTypes = { typeof(C0), typeof(C1), typeof(C2), typeof(C3), typeof(C4), typeof(C5), typeof(C6), typeof(C7) };
        var high = new List<ComponentType>();
        foreach (var x in baseTypes)
            foreach (var y in baseTypes)
                foreach (var z in baseTypes)
                {
                    if (ComponentType.RegisteredCount > 300 && high.Count >= 3) break;
                    var inner = typeof(Pair<,>).MakeGenericType(y, z);
                    var ct = ComponentType.FromType(typeof(Pair<,>).MakeGenericType(x, inner));
                    if (ct.TypeIndex > WorldOpsDenseLimit) high.Add(ct);
                }
        Assert.That(high.Count, Is.GreaterThanOrEqualTo(3));

        var e = World.CreateEntity(new Health(5));
        byte* buf = stackalloc byte[high[0].Size];
        for (int i = 0; i < high[0].Size; i++) buf[i] = (byte)(i + 1);
        for (int round = 0; round < 3; round++)
        {
            World.AddComponent(e, high[0], buf);
            Assert.That(World.HasComponent(e, high[0]));
            Assert.That(((byte*)World.GetComponentPtr(e, high[0]))[2], Is.EqualTo(3));
            World.RemoveComponent(e, high[0]);
            Assert.That(World.HasComponent(e, high[0]), Is.False);
        }
        int archetypes = World.ArchetypeCount;
        World.AddComponent(e, high[0], buf);
        World.RemoveComponent(e, high[0]);
        Assert.That(World.ArchetypeCount, Is.EqualTo(archetypes), "edges cached in the map");

        var many = new Entity[900];
        World.CreateEntities(World.GetArchetype(e), many);
        var q = World.Query().With<Health>().Build();
        World.AddComponent(q, high[1], null);
        World.AddComponent(q, high[2], buf);
        foreach (var m in many) Assert.That(((byte*)World.GetComponentPtr(m, high[2]))[0], Is.EqualTo(1));
        World.RemoveComponent(q, high[1]);
        Assert.That(World.HasComponent(many[5], high[1]), Is.False);
        Assert.That(World.GetComponent<Health>(e).Value, Is.EqualTo(5));
    }

    private const int WorldOpsDenseLimit = 256;

    [TestCase(7)]
    [TestCase(8)]
    [TestCase(9)]
    [TestCase(1234)]
    public void RandomBulkAndSingleOpsMatchOracle(int seed)
    {
        var rng = new Random(seed);
        var oracle = new Dictionary<Entity, (int? h, float? p, bool a, bool b)>();
        var hp = ComponentType<Health>.Value;
        var pos = ComponentType<Position>.Value;
        var queries = new[]
        {
            World.Query().With<Health>().Build(),
            World.Query().With<Position>().Build(),
            World.Query().With<TagA>().Build(),
            World.Query().With<Health>().Without<TagB>().Build(),
            World.Query().WithAny<Position>().WithAny<TagB>().Build(),
        };
        bool Matches(int qi, (int? h, float? p, bool a, bool b) m) => qi switch
        {
            0 => m.h != null,
            1 => m.p != null,
            2 => m.a,
            3 => m.h != null && !m.b,
            _ => m.p != null || m.b,
        };

        for (int step = 0; step < 400; step++)
        {
            int op = rng.Next(100);
            var live = oracle.Keys.ToList();
            if (op < 25 || live.Count == 0)
            {
                int n = rng.Next(1, 700);
                var arch = rng.Next(3) switch
                {
                    0 => World.GetOrCreateArchetype(hp),
                    1 => World.GetOrCreateArchetype(hp, pos),
                    _ => World.GetOrCreateArchetype(pos, ComponentType<TagA>.Value),
                };
                var buf = new Entity[n];
                World.CreateEntities(arch, buf);
                foreach (var e in buf)
                {
                    int v = rng.Next();
                    var m = ((int?)null, (float?)null, arch.Has(ComponentType<TagA>.Value), false);
                    if (arch.Has(hp)) { World.GetComponent<Health>(e).Value = v; m.Item1 = v; }
                    if (arch.Has(pos)) { World.GetComponent<Position>(e).X = v; m.Item2 = v; }
                    oracle[e] = m;
                }
            }
            else if (op < 40)
            {
                for (int i = 0; i < 50 && live.Count > 0; i++)
                {
                    int idx = rng.Next(live.Count);
                    World.DestroyEntity(live[idx]);
                    oracle.Remove(live[idx]);
                    live[idx] = live[^1];
                    live.RemoveAt(live.Count - 1);
                }
            }
            else if (op < 55)
            {
                // single-entity toggles
                for (int i = 0; i < 30; i++)
                {
                    var e = live[rng.Next(live.Count)];
                    var m = oracle[e];
                    switch (rng.Next(4))
                    {
                        case 0: World.AddComponent<TagB>(e); m.b = true; break;
                        case 1: World.RemoveComponent<TagB>(e); m.b = false; break;
                        case 2: int v = rng.Next(); World.AddComponent(e, new Health(v)); m.h = v; break;
                        default: World.RemoveComponent<Health>(e); m.h = null; break;
                    }
                    oracle[e] = m;
                }
            }
            else
            {
                int qi = rng.Next(queries.Length);
                var q = queries[qi];
                var hit = oracle.Where(kv => Matches(qi, kv.Value)).Select(kv => kv.Key).ToList();
                int kind = rng.Next(7);
                foreach (var e in hit)
                {
                    var m = oracle[e];
                    switch (kind)
                    {
                        case 0: m.b = true; break;
                        case 1: m.b = false; break;
                        case 2: m.a = true; break;
                        case 3: m.a = false; break;
                        case 4: m.h = -7; break;
                        case 5: m.h = null; break;
                        default: m.p ??= 0; break;
                    }
                    oracle[e] = m;
                }
                switch (kind)
                {
                    case 0: World.AddComponent<TagB>(q); break;
                    case 1: World.RemoveComponent<TagB>(q); break;
                    case 2: World.AddComponent<TagA>(q); break;
                    case 3: World.RemoveComponent<TagA>(q); break;
                    case 4: World.AddComponent(q, new Health(-7)); break;
                    case 5: World.RemoveComponent<Health>(q); break;
                    default: World.AddComponent<Position>(q); break;
                }
            }

            if (step % 20 == 19) Verify();
        }

        void Verify()
        {
            Assert.That(World.EntityCount, Is.EqualTo(oracle.Count));
            int bad = 0;
            foreach (var (e, m) in oracle)
            {
                bool ok = World.Exists(e)
                    && World.HasComponent<Health>(e) == (m.h != null)
                    && World.HasComponent<Position>(e) == (m.p != null)
                    && World.HasComponent<TagA>(e) == m.a
                    && World.HasComponent<TagB>(e) == m.b
                    && (m.h == null || World.GetComponent<Health>(e).Value == m.h.Value)
                    && (m.p == null || World.GetComponent<Position>(e).X == m.p.Value);
                if (!ok) bad++;
            }
            Assert.That(bad, Is.EqualTo(0), "entities that disagree with the oracle");
            for (int i = 0; i < World.ArchetypeCount; i++)
            {
                var a = World.GetArchetype(i);
                AssertPacked(a);
                AssertLocations(a, a.Has(hp) ? hp : pos);
            }
            for (int qi = 0; qi < queries.Length; qi++)
                Assert.That(queries[qi].CalculateEntityCount(), Is.EqualTo(oracle.Values.Count(m => Matches(qi, m))));
        }
    }
}
