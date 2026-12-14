namespace Frent.Native.Tests;

/// <summary>
/// Random operations on enableable components and dynamic buffers (direct, command buffer and bulk by query), checked
/// against a managed model after every batch, plus the internal enable-bit invariants.
/// </summary>
public unsafe class ParityFuzzTests : WorldTest
{
    private sealed class Model
    {
        public Position? P;
        public Health? H;
        public int? A;            // EnA value
        public bool AOn = true;   // EnA enabled
        public bool T;            // EnTag present
        public bool TOn = true;
        public List<int>? B;      // Elem buffer
        public bool G;            // TagA

        public Model Clone()
        {
            var m = (Model)MemberwiseClone();
            m.B = B == null ? null : new List<int>(B);
            return m;
        }
    }

    [TestCase(1)]
    [TestCase(7)]
    [TestCase(123)]
    [TestCase(2024)]
    public void RandomOperationsMatchModel(int seed)
    {
        var rng = new Random(seed); // fuzz
        var model = new Dictionary<Entity, Model>();
        var live = new List<Entity>();
        var ecb = World.CreateCommandBuffer();
        int marker = -1;
        try
        {
            for (int step = 0; step < 2500; step++)
            {
                int op = rng.Next(100);
                if (op < 14 || live.Count < 5) Create(rng, model, live, step);
                else if (op < 22) Destroy(rng, model, live);
                else if (op < 42) Structural(rng, model, Pick(rng, live), step);
                else if (op < 56) Toggle(rng, model, Pick(rng, live));
                else if (op < 70) BufferOps(rng, model, Pick(rng, live), step);
                else if (op < 84) CommandBuffer(rng, model, live, ecb, step, ref marker);
                else if (op < 90) Bulk(rng, model, live, step);
                else if (op < 93) ParallelToggle(model, live, step);
                else Verify(rng, model, live, sample: true);

                if (step % 400 == 0) VerifyAll(model, live);
            }
            VerifyAll(model, live);
        }
        finally { ecb.Dispose(); }
    }

    private static Entity Pick(Random rng, List<Entity> live) => live[rng.Next(live.Count)];

    private void Create(Random rng, Dictionary<Entity, Model> model, List<Entity> live, int step)
    {
        switch (rng.Next(4))
        {
            case 0:
            {
                var e = World.CreateEntity(new Position(step, 0, 0), new EnA(step));
                model[e] = new Model { P = new Position(step, 0, 0), A = step };
                live.Add(e);
                break;
            }
            case 1:
            {
                var e = World.CreateEntity(new EnA(step), new EnTag());
                World.AddBuffer<Elem>(e).Add(new Elem(step));
                model[e] = new Model { A = step, T = true, B = new List<int> { step } };
                live.Add(e);
                break;
            }
            case 2:
            {
                var e = World.CreateEntity(new Health(step));
                model[e] = new Model { H = new Health(step) };
                live.Add(e);
                break;
            }
            default:
            {
                var arch = World.GetOrCreateArchetype(ComponentType<EnA>.Value, ComponentType<Elem>.Value, ComponentType<Position>.Value);
                int n = rng.Next(1, 300);
                var buf = new Entity[n];
                World.CreateEntities(arch, buf);
                foreach (var e in buf)
                {
                    model[e] = new Model { A = 0, B = new List<int>(), P = default(Position) };
                    live.Add(e);
                }
                break;
            }
        }
    }

    private void Destroy(Random rng, Dictionary<Entity, Model> model, List<Entity> live)
    {
        int i = rng.Next(live.Count);
        World.DestroyEntity(live[i]);
        model.Remove(live[i]);
        live[i] = live[^1];
        live.RemoveAt(live.Count - 1);
    }

    private void Structural(Random rng, Dictionary<Entity, Model> model, Entity e, int step)
    {
        var m = model[e];
        switch (rng.Next(10))
        {
            case 0: World.AddComponent(e, new Position(step, 1, 1)); m.P = new Position(step, 1, 1); break;
            case 1: World.RemoveComponent<Position>(e); m.P = null; break;
            case 2: World.AddComponent(e, new Health(step)); m.H = new Health(step); break;
            case 3: World.RemoveComponent<Health>(e); m.H = null; break;
            case 4:
                World.AddComponent(e, new EnA(step));
                if (m.A == null) m.AOn = true;
                m.A = step;
                break;
            case 5: World.RemoveComponent<EnA>(e); m.A = null; break;
            case 6: World.AddComponent<EnTag>(e); if (!m.T) m.TOn = true; m.T = true; break;
            case 7: World.RemoveComponent<EnTag>(e); m.T = false; break;
            case 8: World.AddBuffer<Elem>(e); m.B ??= new List<int>(); break;
            default:
                if (rng.Next(2) == 0) { World.RemoveComponent<Elem>(e); m.B = null; }
                else { World.AddComponent<TagA>(e); m.G = true; }
                break;
        }
    }

    private void Toggle(Random rng, Dictionary<Entity, Model> model, Entity e)
    {
        var m = model[e];
        bool on = rng.Next(2) == 0;
        if (m.A != null && rng.Next(2) == 0)
        {
            if (rng.Next(2) == 0) World.SetComponentEnabled<EnA>(e, on);
            else World.GetComponentLookup<EnA>().SetComponentEnabled(e, on);
            m.AOn = on;
        }
        else if (m.T)
        {
            World.SetComponentEnabled<EnTag>(e, on);
            m.TOn = on;
        }
        else if (m.A == null)
        {
            Assert.Throws<InvalidOperationException>(() => World.SetComponentEnabled<EnA>(e, on));
        }
    }

    private void BufferOps(Random rng, Dictionary<Entity, Model> model, Entity e, int step)
    {
        var m = model[e];
        if (m.B == null) return;
        var b = World.GetBuffer<Elem>(e);
        switch (rng.Next(5))
        {
            case 0:
            case 1:
                int k = rng.Next(1, 12);
                for (int i = 0; i < k; i++) { b.Add(new Elem(step * 16 + i)); m.B.Add(step * 16 + i); }
                break;
            case 2:
                if (m.B.Count > 0) { int i = rng.Next(m.B.Count); b.RemoveAt(i); m.B.RemoveAt(i); }
                break;
            case 3:
                if (m.B.Count > 0) { int i = rng.Next(m.B.Count); b.RemoveAtSwapBack(i); m.B[i] = m.B[^1]; m.B.RemoveAt(m.B.Count - 1); }
                break;
            default:
                if (rng.Next(2) == 0) { b.Clear(); m.B.Clear(); }
                else b.TrimExcess();
                break;
        }
    }

    private void CommandBuffer(Random rng, Dictionary<Entity, Model> model, List<Entity> live, EntityCommandBuffer ecb, int step, ref int marker)
    {
        // record a batch against a working copy of the model (playback equals running each entity's commands in order)
        var work = new Dictionary<Entity, Model>();
        var destroyed = new HashSet<Entity>();
        var created = new Dictionary<int, Model>();
        var parallelOf = new Dictionary<Entity, bool>();
        var w = ecb.AsParallelWriter();
        int n = rng.Next(1, 30);
        for (int c = 0; c < n; c++)
        {
            if (rng.Next(8) == 0)
            {
                var arch = World.GetOrCreateArchetype(ComponentType<Health>.Value, ComponentType<EnA>.Value);
                var d = ecb.CreateEntity(arch);
                int mk = marker--;
                ecb.SetComponent(d, new Health(mk));
                var cm = new Model { H = new Health(mk), A = 0 };
                if (rng.Next(2) == 0) { ecb.SetComponentEnabled<EnA>(d, false); cm.AOn = false; }
                if (rng.Next(2) == 0) { ecb.AddBuffer<Elem>(d); ecb.AppendToBuffer(d, new Elem(mk)); cm.B = new List<int> { mk }; }
                created[mk] = cm;
                continue;
            }
            var e = Pick(rng, live);
            if (destroyed.Contains(e)) continue;
            if (!work.TryGetValue(e, out var m)) work[e] = m = model[e].Clone();
            // direct commands play before parallel ones, so each entity sticks to one writer kind in a batch
            if (!parallelOf.TryGetValue(e, out bool parallel)) parallelOf[e] = parallel = rng.Next(3) == 0;
            int key = e.Index; // one key per entity keeps its commands in recording order
            switch (rng.Next(9))
            {
                case 0:
                    if (parallel) w.DestroyEntity(key, e); else ecb.DestroyEntity(e);
                    destroyed.Add(e);
                    break;
                case 1:
                    if (parallel) w.AddComponent(key, e, ComponentType<EnA>.Value, new EnA(step));
                    else ecb.AddComponent(e, new EnA(step));
                    if (m.A == null) m.AOn = true;
                    m.A = step;
                    break;
                case 2:
                    if (parallel) w.RemoveComponent(key, e, ComponentType<EnA>.Value);
                    else ecb.RemoveComponent<EnA>(e);
                    m.A = null;
                    break;
                case 3:
                    if (m.A != null)
                    {
                        bool on = rng.Next(2) == 0;
                        if (parallel) w.SetComponentEnabled(key, e, ComponentType<EnA>.Value, on);
                        else ecb.SetComponentEnabled<EnA>(e, on);
                        m.AOn = on;
                    }
                    break;
                case 4:
                    if (m.B != null)
                    {
                        int v = step * 100 + c;
                        if (parallel) w.AppendToBuffer(key, e, ComponentType<Elem>.Value, new Elem(v));
                        else ecb.AppendToBuffer(e, new Elem(v));
                        m.B.Add(v);
                    }
                    break;
                case 5:
                    if (parallel) w.AddBuffer(key, e, ComponentType<Elem>.Value);
                    else ecb.AddBuffer<Elem>(e);
                    m.B ??= new List<int>();
                    break;
                case 6:
                    if (parallel) w.RemoveComponent(key, e, ComponentType<Elem>.Value);
                    else ecb.RemoveComponent<Elem>(e);
                    m.B = null;
                    break;
                case 7:
                    if (parallel) w.AddComponent(key, e, ComponentType<EnTag>.Value);
                    else ecb.AddComponent(e, ComponentType<EnTag>.Value);
                    if (!m.T) m.TOn = true;
                    m.T = true;
                    break;
                default:
                    if (m.T)
                    {
                        bool on = rng.Next(2) == 0;
                        if (parallel) w.SetComponentEnabled(key, e, ComponentType<EnTag>.Value, on);
                        else ecb.SetComponentEnabled<EnTag>(e, on);
                        m.TOn = on;
                    }
                    else
                    {
                        if (parallel) w.AddComponent(key, e, ComponentType<Position>.Value, new Position(c, c, c));
                        else ecb.AddComponent(e, new Position(c, c, c));
                        m.P = new Position(c, c, c);
                    }
                    break;
            }
        }
        ecb.Playback(ref World);
        foreach (var (e, m) in work) model[e] = m;
        foreach (var e in destroyed) { model.Remove(e); }
        live.RemoveAll(x => destroyed.Contains(x));
        if (created.Count > 0)
        {
            foreach (var chunk in World.Query().With<Health>().WithPresent<EnA>().Build().GetChunkIterator())
            {
                var hs = chunk.GetComponents<Health>(ComponentType<Health>.Value);
                for (int i = 0; i < chunk.Count; i++)
                {
                    if (created.TryGetValue(hs[i].Value, out var cm))
                    {
                        model[chunk.Entities[i]] = cm;
                        live.Add(chunk.Entities[i]);
                        created.Remove(hs[i].Value);
                    }
                }
            }
            Assert.That(created, Is.Empty, "every deferred entity was created");
        }
    }

    private void Bulk(Random rng, Dictionary<Entity, Model> model, List<Entity> live, int step)
    {
        switch (rng.Next(5))
        {
            case 0:
            {
                // filtered add: only entities whose EnA is enabled
                var q = World.Query().With<EnA>().Build();
                World.AddComponent(q, new Health(step));
                foreach (var m in model.Values) if (m.A != null && m.AOn) m.H = new Health(step);
                break;
            }
            case 1:
            {
                var q = World.Query().WithDisabled<EnA>().Build();
                World.RemoveComponent<EnTag>(q);
                foreach (var m in model.Values) if (m.A != null && !m.AOn) m.T = false;
                break;
            }
            case 2:
            {
                var q = World.Query().WithPresent<EnA>().Build();
                if (rng.Next(2) == 0)
                {
                    World.AddComponent<TagA>(q);
                    foreach (var m in model.Values) if (m.A != null) m.G = true;
                }
                else
                {
                    World.RemoveComponent<TagA>(q);
                    foreach (var m in model.Values) if (m.A != null) m.G = false;
                }
                break;
            }
            case 3:
            {
                var q = World.Query().WithDisabled<EnTag>().Build();
                World.DestroyEntities(q);
                foreach (var e in model.Where(kv => kv.Value.T && !kv.Value.TOn).Select(kv => kv.Key).ToList()) model.Remove(e);
                live.RemoveAll(x => !model.ContainsKey(x));
                break;
            }
            default:
            {
                var q = World.Query().With<Position>().Without<EnA>().Build();
                if (rng.Next(2) == 0)
                {
                    World.AddComponent<Elem>(q);
                    foreach (var m in model.Values) if (m.P != null && (m.A == null || !m.AOn)) m.B ??= new List<int>();
                }
                else
                {
                    World.RemoveComponent<Elem>(q);
                    foreach (var m in model.Values) if (m.P != null && (m.A == null || !m.AOn)) m.B = null;
                }
                break;
            }
        }
    }

    private void ParallelToggle(Dictionary<Entity, Model> model, List<Entity> live, int step)
    {
        var job = new FlipByParity { Lookup = World.GetComponentLookup<EnA>(), Parity = step & 1 };
        World.Query().WithPresent<EnA>().Build()
            .ScheduleParallelForEachWithEntity<FlipByParity, EnA>(job, ScheduleOptions.Threads(4, 1));
        foreach (var (e, m) in model)
            if (m.A != null) m.AOn = (e.Index & 1) == (step & 1);
    }

    private struct FlipByParity : IForEachWithEntity<EnA>
    {
        public ComponentLookup<EnA> Lookup;
        public int Parity;
        public void Execute(Entity e, ref EnA a) => Lookup.SetComponentEnabled(e, (e.Index & 1) == Parity);
    }

    private void Verify(Random rng, Dictionary<Entity, Model> model, List<Entity> live, bool sample)
    {
        for (int k = 0; k < 25 && live.Count > 0; k++) VerifyOne(Pick(rng, live), model);
    }

    private void VerifyOne(Entity e, Dictionary<Entity, Model> model)
    {
        var m = model[e];
        Assert.That(World.Exists(e), Is.True);
        Assert.That(World.HasComponent<Position>(e), Is.EqualTo(m.P.HasValue), "Position");
        Assert.That(World.HasComponent<Health>(e), Is.EqualTo(m.H.HasValue), "Health");
        Assert.That(World.HasComponent<EnA>(e), Is.EqualTo(m.A.HasValue), "EnA");
        Assert.That(World.HasComponent<EnTag>(e), Is.EqualTo(m.T), "EnTag");
        Assert.That(World.HasComponent<TagA>(e), Is.EqualTo(m.G), "TagA");
        Assert.That(World.HasBuffer<Elem>(e), Is.EqualTo(m.B != null), "Elem");
        if (m.H.HasValue) Assert.That(World.GetComponent<Health>(e).Value, Is.EqualTo(m.H.Value.Value));
        if (m.A.HasValue)
        {
            Assert.That(World.GetComponent<EnA>(e).V, Is.EqualTo(m.A.Value));
            Assert.That(World.IsComponentEnabled<EnA>(e), Is.EqualTo(m.AOn), "EnA enabled");
        }
        if (m.T) Assert.That(World.IsComponentEnabled<EnTag>(e), Is.EqualTo(m.TOn), "EnTag enabled");
        if (m.B != null)
        {
            var b = World.GetBuffer<Elem>(e);
            Assert.That(b.Length, Is.EqualTo(m.B.Count), "buffer length");
            for (int i = 0; i < b.Length; i++) Assert.That(b[i].V, Is.EqualTo(m.B[i]));
        }
    }

    private void VerifyAll(Dictionary<Entity, Model> model, List<Entity> live)
    {
        Assert.That(World.EntityCount, Is.EqualTo(model.Count));
        Assert.That(live.Count, Is.EqualTo(model.Count));
        foreach (var e in model.Keys) VerifyOne(e, model);
        EnableInvariants.Check(World);
        var v = model.Values;
        Assert.That(World.Query().With<EnA>().Build().CalculateEntityCount(), Is.EqualTo(v.Count(m => m.A != null && m.AOn)));
        Assert.That(World.Query().WithDisabled<EnA>().Build().CalculateEntityCount(), Is.EqualTo(v.Count(m => m.A != null && !m.AOn)));
        Assert.That(World.Query().With<Position>().Without<EnA>().Build().CalculateEntityCount(),
            Is.EqualTo(v.Count(m => m.P != null && (m.A == null || !m.AOn))));
        Assert.That(World.Query().WithAny<EnA>().WithAny<EnTag>().Build().CalculateEntityCount(),
            Is.EqualTo(v.Count(m => (m.A != null && m.AOn) || (m.T && m.TOn))));
        Assert.That(World.Query().With<EnA>().With<EnTag>().Build().CalculateEntityCount(),
            Is.EqualTo(v.Count(m => m.A != null && m.AOn && m.T && m.TOn)));
        Assert.That(World.Query().With<EnA>().WithOptions(QueryOptions.IgnoreEnabledState).Build().CalculateEntityCount(),
            Is.EqualTo(v.Count(m => m.A != null)));

        var sum = new SumA();
        World.Query().With<EnA>().Build().ForEach<SumA, EnA>(ref sum);
        Assert.That(sum.Sum, Is.EqualTo(v.Where(m => m.A != null && m.AOn).Sum(m => (long)m.A!.Value)));
        var len = new SumLen();
        World.Query().With<Elem>().Without<EnTag>().Build().ForEach<SumLen, DynamicBuffer<Elem>>(ref len);
        Assert.That(len.Total, Is.EqualTo(v.Where(m => m.B != null && (!m.T || !m.TOn)).Sum(m => (long)m.B!.Count)));
        long total = 0;
        var par = new SumAParallel { Ptr = &total };
        World.Query().With<EnA>().With<EnTag>().Build().ScheduleParallelForEach<SumAParallel, EnA>(par, ScheduleOptions.Threads(4, 1));
        Assert.That(total, Is.EqualTo(v.Where(m => m.A != null && m.AOn && m.T && m.TOn).Sum(m => (long)m.A!.Value)));
    }

    private struct SumA : IForEach<EnA>
    {
        public long Sum;
        public void Execute(ref EnA a) => Sum += a.V;
    }

    private struct SumLen : IForEach<DynamicBuffer<Elem>>
    {
        public long Total;
        public void Execute(ref DynamicBuffer<Elem> b) => Total += b.Length;
    }

    private struct SumAParallel : IForEach<EnA>
    {
        public long* Ptr;
        public void Execute(ref EnA a) => System.Threading.Interlocked.Add(ref *Ptr, a.V);
    }
}
