namespace Frent.Native.Tests;

/// <summary>Random operations checked against a managed Dictionary oracle.</summary>
public unsafe class FuzzTests : WorldTest
{
    private sealed class Model
    {
        public Position? P;
        public Health? H;
        public LongComp? L;
        public bool A;
        public bool B;
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(42)]
    public void RandomOperationsMatchOracle(int seed)
    {
        var rng = new Random(seed);
        var oracle = new Dictionary<Entity, Model>();
        var dead = new List<Entity>();
        var live = new List<Entity>();
        var ecb = World.CreateCommandBuffer();
        try
        {
            for (int step = 0; step < 6000; step++)
            {
                int op = rng.Next(100);
                Entity Pick() => live[rng.Next(live.Count)];

                if (op < 20 || live.Count == 0)
                {
                    Entity e;
                    var m = new Model();
                    switch (rng.Next(4))
                    {
                        case 0: e = World.CreateEntity(new Health(step)); m.H = new Health(step); break;
                        case 1: e = World.CreateEntity(new Position(step, 1, 2), new Health(step)); m.P = new Position(step, 1, 2); m.H = new Health(step); break;
                        case 2: e = World.CreateEntity(new TagA(), new LongComp { L = step }); m.A = true; m.L = new LongComp { L = step }; break;
                        default:
                        {
                            var arch = World.GetOrCreateArchetype(ComponentType<Position>.Value, ComponentType<TagB>.Value);
                            int n = rng.Next(1, 600);
                            var buf = new Entity[n];
                            World.CreateEntities(arch, buf);
                            foreach (var b in buf) { oracle[b] = new Model { P = default(Position), B = true }; live.Add(b); }
                            continue;
                        }
                    }
                    oracle[e] = m;
                    live.Add(e);
                }
                else if (op < 32)
                {
                    int idx = rng.Next(live.Count);
                    var e = live[idx];
                    World.DestroyEntity(e);
                    oracle.Remove(e);
                    live[idx] = live[^1];
                    live.RemoveAt(live.Count - 1);
                    dead.Add(e);
                }
                else if (op < 50)
                {
                    var e = Pick();
                    var m = oracle[e];
                    switch (rng.Next(5))
                    {
                        case 0: World.AddComponent(e, new Position(step, step, step)); m.P = new Position(step, step, step); break;
                        case 1: World.AddComponent(e, new Health(-step)); m.H = new Health(-step); break;
                        case 2: World.AddComponent(e, new LongComp { L = step * 3L }); m.L = new LongComp { L = step * 3L }; break;
                        case 3: World.AddComponent<TagA>(e); m.A = true; break;
                        default: World.AddComponent<TagB>(e); m.B = true; break;
                    }
                }
                else if (op < 66)
                {
                    var e = Pick();
                    var m = oracle[e];
                    switch (rng.Next(5))
                    {
                        case 0: World.RemoveComponent<Position>(e); m.P = null; break;
                        case 1: World.RemoveComponent<Health>(e); m.H = null; break;
                        case 2: World.RemoveComponent<LongComp>(e); m.L = null; break;
                        case 3: World.RemoveComponent<TagA>(e); m.A = false; break;
                        default: World.RemoveComponent<TagB>(e); m.B = false; break;
                    }
                }
                else if (op < 76)
                {
                    var e = Pick();
                    var m = oracle[e];
                    if (m.H.HasValue)
                    {
                        World.SetComponent(e, new Health(step * 7));
                        m.H = new Health(step * 7);
                    }
                    if (m.P.HasValue)
                    {
                        World.GetComponent<Position>(e).Z = step;
                        var p = m.P.Value; p.Z = step; m.P = p;
                    }
                }
                else if (op < 86)
                {
                    // command buffer: a mix of deferred creates and changes, played back immediately
                    int n = rng.Next(1, 8);
                    var pending = new List<(Entity deferredOrReal, Model model)>();
                    var arch = World.GetOrCreateArchetype(ComponentType<Health>.Value);
                    for (int k = 0; k < n && live.Count > 0; k++)
                    {
                        if (rng.Next(3) == 0)
                        {
                            var d = ecb.CreateEntity(arch);
                            ecb.SetComponent(d, new Health(step + k));
                            pending.Add((d, new Model { H = new Health(step + k) }));
                        }
                        else
                        {
                            var e = Pick();
                            ecb.AddComponent(e, new LongComp { L = -k });
                            oracle[e].L = new LongComp { L = -k };
                        }
                    }
                    ecb.Playback(ref World);
                    // deferred entities are created in order, each taking the next slot; recover them through the query of fresh Health-only entities
                    var created = new List<Entity>();
                    foreach (var (d, model) in pending) created.Add(Entity.Null);
                    if (pending.Count > 0)
                    {
                        // they are the newest entities in the Health-only archetype, at its end, in creation order
                        int remaining = pending.Count;
                        var all = new List<Entity>();
                        foreach (var chunk in World.Query().With<Health>().Without<Position>().Without<LongComp>().Without<TagA>().Without<TagB>().Build().GetChunkIterator())
                            for (int i = 0; i < chunk.Count; i++) all.Add(chunk.Entities[i]);
                        var fresh = all.Where(x => !oracle.ContainsKey(x)).ToList();
                        Assert.That(fresh.Count, Is.EqualTo(pending.Count));
                        for (int i = 0; i < fresh.Count; i++)
                        {
                            var h = World.GetComponent<Health>(fresh[i]).Value;
                            var match = pending.First(pp => pp.model.H!.Value.Value == h);
                            oracle[fresh[i]] = match.model;
                            live.Add(fresh[i]);
                        }
                    }
                }
                else if (op < 88 && live.Count > 0)
                {
                    // bulk destroy by query
                    var q = World.Query().With<TagB>().Without<Health>().Build();
                    World.DestroyEntities(q);
                    foreach (var e in live.Where(x => oracle[x].B && !oracle[x].H.HasValue).ToList())
                    {
                        oracle.Remove(e);
                        dead.Add(e);
                    }
                    live.RemoveAll(x => !oracle.ContainsKey(x));
                }
                else
                {
                    // verify a random sample
                    for (int k = 0; k < 20 && live.Count > 0; k++) Verify(Pick(), oracle);
                }

                if (step % 500 == 0) VerifyAll(oracle, dead);
            }
            VerifyAll(oracle, dead);
        }
        finally { ecb.Dispose(); }
    }

    private void Verify(Entity e, Dictionary<Entity, Model> oracle)
    {
        var m = oracle[e];
        Assert.That(World.Exists(e), Is.True);
        Assert.That(World.HasComponent<Position>(e), Is.EqualTo(m.P.HasValue));
        Assert.That(World.HasComponent<Health>(e), Is.EqualTo(m.H.HasValue));
        Assert.That(World.HasComponent<LongComp>(e), Is.EqualTo(m.L.HasValue));
        Assert.That(World.HasComponent<TagA>(e), Is.EqualTo(m.A));
        Assert.That(World.HasComponent<TagB>(e), Is.EqualTo(m.B));
        if (m.P.HasValue)
        {
            var p = World.GetComponent<Position>(e);
            Assert.That((p.X, p.Y, p.Z), Is.EqualTo((m.P.Value.X, m.P.Value.Y, m.P.Value.Z)));
        }
        if (m.H.HasValue) Assert.That(World.GetComponent<Health>(e).Value, Is.EqualTo(m.H.Value.Value));
        if (m.L.HasValue) Assert.That(World.GetComponent<LongComp>(e).L, Is.EqualTo(m.L.Value.L));
    }

    private void VerifyAll(Dictionary<Entity, Model> oracle, List<Entity> dead)
    {
        Assert.That(World.EntityCount, Is.EqualTo(oracle.Count));
        foreach (var e in oracle.Keys) Verify(e, oracle);
        foreach (var e in dead) Assert.That(World.Exists(e), Is.False);
        // every chunk's entity column round-trips through the entity table
        int seen = 0;
        foreach (var chunk in World.Query().Build().GetChunkIterator())
        {
            Assert.That(chunk.Count, Is.GreaterThan(0));
            for (int i = 0; i < chunk.Count; i++)
            {
                Assert.That(oracle.ContainsKey(chunk.Entities[i]));
                seen++;
            }
        }
        Assert.That(seen, Is.EqualTo(oracle.Count));
        Assert.That(World.Query().With<Health>().Build().CalculateEntityCount(), Is.EqualTo(oracle.Values.Count(m => m.H.HasValue)));
        Assert.That(World.Query().With<Position>().Without<TagA>().Build().CalculateEntityCount(), Is.EqualTo(oracle.Values.Count(m => m.P.HasValue && !m.A)));
        Assert.That(World.Query().WithAny<TagA>().WithAny<LongComp>().Build().CalculateEntityCount(), Is.EqualTo(oracle.Values.Count(m => m.A || m.L.HasValue)));
    }
}
