namespace Frent.Native.Tests;

/// <summary>Instantiate (single, batch, command buffer, linked groups) against a managed model of every entity.</summary>
public unsafe class PrefabFuzzTests : WorldTest
{
    private sealed class Model
    {
        public int? Health;                 // plain component
        public long? Long;                  // plain component
        public int? EnA; public bool EnAOn; // enableable data component
        public bool? EnTagOn;               // enableable tag (null = absent)
        public bool Prefab;
        public List<int>? Elems;            // buffer, 4 inline
        public List<int>? Heap;             // buffer, always on the heap
        public Entity? Ref;                 // PfParent.Value (registered entity reference)
        public List<Entity>? Group;         // LinkedEntityGroup (root first)

        public Model Clone() => new Model
        {
            Health = Health, Long = Long, EnA = EnA, EnAOn = EnAOn, EnTagOn = EnTagOn, Prefab = false,
            Elems = Elems == null ? null : new List<int>(Elems), Heap = Heap == null ? null : new List<int>(Heap),
            Ref = Ref, Group = Group == null ? null : new List<Entity>(Group),
        };
    }

    [OneTimeSetUp]
    public void Register() => EntityReferences.Register<PfParent>();

    [TestCase(1)]
    [TestCase(7)]
    [TestCase(99)]
    [TestCase(2024)]
    public void RandomInstantiateMatchesModel(int seed)
    {
        var rng = new Random(seed);
        var model = new Dictionary<Entity, Model>();
        var live = new List<Entity>();
        var ecb = World.CreateCommandBuffer();
        try
        {
            for (int step = 0; step < 1500; step++)
            {
                int op = rng.Next(100);
                if (model.Count > 5000 && op < 60) op = 80; // keep the world small enough to verify often
                if (op < 15 || live.Count < 4)
                {
                    Entity e = Create(rng, model, live, step);
                    live.Add(e);
                }
                else if (op < 30)
                {
                    // mutate: values, enabled bits, buffers, refs
                    Entity e = live[rng.Next(live.Count)];
                    Model m = model[e];
                    switch (rng.Next(6))
                    {
                        case 0: World.AddComponent(e, new Health(step)); m.Health = step; break;
                        case 1:
                            if (m.EnA != null) { bool on = rng.Next(2) == 0; World.SetComponentEnabled<EnA>(e, on); m.EnAOn = on; }
                            break;
                        case 2:
                            if (m.EnTagOn != null) { bool on = rng.Next(2) == 0; World.SetComponentEnabled<EnTag>(e, on); m.EnTagOn = on; }
                            break;
                        case 3:
                            if (m.Elems != null) { int n = rng.Next(4); for (int i = 0; i < n; i++) { World.GetBuffer<Elem>(e).Add(new Elem(step + i)); m.Elems.Add(step + i); } }
                            break;
                        case 4:
                            if (m.Heap != null && m.Heap.Count > 0) { World.GetBuffer<HeapElem>(e).RemoveAt(0); m.Heap.RemoveAt(0); }
                            break;
                        default:
                        {
                            Entity target = rng.Next(3) == 0 ? e : live[rng.Next(live.Count)];
                            World.AddComponent(e, new PfParent { Value = target, Depth = step });
                            m.Ref = target;
                            break;
                        }
                    }
                }
                else if (op < 45)
                {
                    Entity src = PickSource(rng, model, live);
                    Entity c = World.Instantiate(src);
                    Expect(model, live, src, new[] { c });
                }
                else if (op < 60)
                {
                    Entity src = PickSource(rng, model, live);
                    int n = rng.Next(2) == 0 ? rng.Next(1, 8) : rng.Next(1, 700);
                    var copies = new Entity[n];
                    World.Instantiate(src, copies);
                    Expect(model, live, src, copies);
                }
                else if (op < 68)
                {
                    // command buffer: instantiate, then change the copy in the same buffer
                    Entity src = PickSource(rng, model, live);
                    Entity d = ecb.Instantiate(src);
                    ecb.AddComponent(d, new LongComp { L = -step });
                    ecb.Playback(ref World);
                    var found = World.Query().With<LongComp>().WithOptions(QueryOptions.IgnoreEnabledState).Build();
                    Entity c = FindNew(found, model, -step);
                    Expect(model, live, src, new[] { c });
                    model[c].Long = -step;
                }
                else if (op < 76)
                {
                    // make a group root from a random root plus some free entities
                    Entity root = live[rng.Next(live.Count)];
                    Model rm = model[root];
                    if (rm.Group != null) continue;
                    var members = new List<Entity> { root };
                    for (int i = rng.Next(0, 6); i > 0; i--)
                    {
                        Entity x = live[rng.Next(live.Count)];
                        if (model[x].Group != null || InAnyGroup(model, x)) continue;
                        members.Add(x);
                    }
                    var buf = World.AddBuffer<LinkedEntityGroup>(root);
                    foreach (Entity x in members) buf.Add(x);
                    rm.Group = members;
                }
                else if (op < 90)
                {
                    Entity e = live[rng.Next(live.Count)];
                    if (World.Exists(e)) Destroy(model, live, e);
                }
                else if (op < 95)
                {
                    Entity e = live[rng.Next(live.Count)];
                    if (!model[e].Prefab) { World.AddComponent<Prefab>(e); model[e].Prefab = true; }
                }
                else
                {
                    Verify(model);
                }
            }
            Verify(model);
        }
        finally
        {
            ecb.Dispose();
        }
    }

    /// <summary>Half the time a group root (when there is one), so group copies are common.</summary>
    private static Entity PickSource(Random rng, Dictionary<Entity, Model> model, List<Entity> live)
    {
        if (rng.Next(2) == 0)
        {
            var roots = model.Where(kv => kv.Value.Group != null).Select(kv => kv.Key).ToList();
            if (roots.Count > 0) return roots[rng.Next(roots.Count)];
        }
        return live[rng.Next(live.Count)];
    }

    private static bool InAnyGroup(Dictionary<Entity, Model> model, Entity x)
    {
        foreach (var kv in model)
            if (kv.Value.Group != null && kv.Value.Group.Contains(x)) return true;
        return false;
    }

    private Entity FindNew(NativeQuery q, Dictionary<Entity, Model> model, long marker)
    {
        var it = q.GetChunkIterator();
        while (it.MoveNext())
            for (int i = 0; i < it.Current.Count; i++)
            {
                Entity e = it.Current.Entities[i];
                if (!model.ContainsKey(e) && World.GetComponent<LongComp>(e).L == marker) return e;
            }
        throw new InvalidOperationException("copy not found");
    }

    private Entity Create(Random rng, Dictionary<Entity, Model> model, List<Entity> live, int step)
    {
        var m = new Model();
        Entity e = World.CreateEntity();
        if (rng.Next(3) != 0) { World.AddComponent(e, new Health(step)); m.Health = step; }
        if (rng.Next(3) == 0) { World.AddComponent(e, new LongComp { L = step * 7L }); m.Long = step * 7L; }
        if (rng.Next(3) == 0)
        {
            World.AddComponent(e, new EnA(step)); m.EnA = step; m.EnAOn = rng.Next(2) == 0;
            World.SetComponentEnabled<EnA>(e, m.EnAOn);
        }
        if (rng.Next(4) == 0) { World.AddComponent<EnTag>(e); m.EnTagOn = rng.Next(2) == 0; World.SetComponentEnabled<EnTag>(e, m.EnTagOn.Value); }
        if (rng.Next(3) == 0)
        {
            var b = World.AddBuffer<Elem>(e);
            m.Elems = new List<int>();
            for (int i = rng.Next(0, 9); i > 0; i--) { b.Add(new Elem(step * 10 + i)); m.Elems.Add(step * 10 + i); }
        }
        if (rng.Next(4) == 0)
        {
            var b = World.AddBuffer<HeapElem>(e);
            m.Heap = new List<int>();
            for (int i = rng.Next(0, 5); i > 0; i--) { b.Add(new HeapElem { V = -i }); m.Heap.Add(-i); }
        }
        if (rng.Next(4) == 0 && live.Count > 0)
        {
            Entity t = live[rng.Next(live.Count)];
            World.AddComponent(e, new PfParent { Value = t });
            m.Ref = t;
        }
        if (rng.Next(6) == 0) { World.AddComponent<Prefab>(e); m.Prefab = true; }
        model[e] = m;
        return e;
    }

    /// <summary>Records the copies of <paramref name="src"/> (and of its group) in the model, remapping references.</summary>
    private void Expect(Dictionary<Entity, Model> model, List<Entity> live, Entity src, Entity[] roots)
    {
        Model sm = model[src];
        List<Entity> sources = sm.Group != null ? Dedup(sm.Group) : new List<Entity> { src };
        foreach (Entity root in roots)
        {
            var copies = new List<Entity> { root };
            if (sm.Group != null)
            {
                var g = World.GetBuffer<LinkedEntityGroup>(root);
                // the group buffer of the copy lists the copies at the positions of the sources
                for (int i = 1; i < sources.Count; i++) copies.Add(g[sm.Group.IndexOf(sources[i])].Value);
            }
            for (int k = 0; k < sources.Count; k++)
            {
                Model cm = model[sources[k]].Clone();
                if (k > 0) cm.Group = model[sources[k]].Group == null ? null : new List<Entity>(model[sources[k]].Group!);
                Entity Map(Entity v) { int i = sources.IndexOf(v); return i >= 0 ? copies[i] : v; }
                if (cm.Ref != null) cm.Ref = Map(cm.Ref.Value);
                if (cm.Group != null) cm.Group = cm.Group.Select(Map).ToList();
                model[copies[k]] = cm;
                live.Add(copies[k]);
            }
        }
    }

    private static List<Entity> Dedup(List<Entity> group)
    {
        var r = new List<Entity>();
        foreach (Entity e in group) if (!r.Contains(e)) r.Add(e);
        return r;
    }

    private void Destroy(Dictionary<Entity, Model> model, List<Entity> live, Entity e)
    {
        Model m = model[e];
        var gone = new List<Entity> { e };
        if (m.Group != null) gone.AddRange(m.Group.Where(x => x != e && model.ContainsKey(x)));
        World.DestroyEntity(e);
        foreach (Entity x in gone)
        {
            model.Remove(x);
            live.Remove(x);
        }
        // a destroyed member leaves a dead entry in its root's group: drop such roots' groups from future grouping
        foreach (var kv in model)
            if (kv.Value.Group != null && kv.Value.Group.Any(x => !model.ContainsKey(x)))
            {
                World.RemoveComponent<LinkedEntityGroup>(kv.Key);
                kv.Value.Group = null;
            }
    }

    private static void Fail(Entity e, string what) => Assert.Fail($"{e}: {what} differs from the model");

    private static void Same<T>(Entity e, T actual, T expected, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(actual, expected)) Assert.Fail($"{e}: {what} is {actual}, model says {expected}");
    }

    private void Verify(Dictionary<Entity, Model> model)
    {
        Assert.That(World.EntityCount, Is.EqualTo(model.Count));
        int nonPrefabHealth = 0, prefabs = 0, enAOn = 0;
        foreach (var (e, m) in model)
        {
            Same(e, World.Exists(e), true, "exists");
            Same(e, World.HasComponent<Prefab>(e), m.Prefab, "Prefab");
            if (m.Prefab) prefabs++;
            Same(e, World.HasComponent<Health>(e), m.Health != null, "has Health");
            if (m.Health != null) { Same(e, World.GetComponent<Health>(e).Value, m.Health.Value, "Health"); if (!m.Prefab) nonPrefabHealth++; }
            Same(e, World.HasComponent<LongComp>(e), m.Long != null, "has LongComp");
            if (m.Long != null) Same(e, World.GetComponent<LongComp>(e).L, m.Long.Value, "LongComp");
            Same(e, World.HasComponent<EnA>(e), m.EnA != null, "has EnA");
            if (m.EnA != null)
            {
                Same(e, World.GetComponent<EnA>(e).V, m.EnA.Value, "EnA");
                Same(e, World.IsComponentEnabled<EnA>(e), m.EnAOn, "EnA enabled");
                if (m.EnAOn && !m.Prefab) enAOn++;
            }
            Same(e, World.HasComponent<EnTag>(e), m.EnTagOn != null, "has EnTag");
            if (m.EnTagOn != null) Same(e, World.IsComponentEnabled<EnTag>(e), m.EnTagOn.Value, "EnTag enabled");
            Same(e, World.HasBuffer<Elem>(e), m.Elems != null, "has Elem buffer");
            if (m.Elems != null)
            {
                var b = World.GetBuffer<Elem>(e);
                if (b.Length != m.Elems.Count) Fail(e, "Elem length");
                for (int i = 0; i < b.Length; i++) if (b[i].V != m.Elems[i]) Fail(e, "Elem buffer");
            }
            Same(e, World.HasBuffer<HeapElem>(e), m.Heap != null, "has HeapElem buffer");
            if (m.Heap != null)
            {
                var b = World.GetBuffer<HeapElem>(e);
                if (b.Length != m.Heap.Count) Fail(e, "HeapElem length");
                for (int i = 0; i < b.Length; i++) if (b[i].V != m.Heap[i]) Fail(e, "HeapElem buffer");
            }
            Same(e, World.HasComponent<PfParent>(e), m.Ref != null, "has PfParent");
            if (m.Ref != null) Same(e, World.GetComponent<PfParent>(e).Value, m.Ref.Value, "PfParent.Value");
            Same(e, World.HasBuffer<LinkedEntityGroup>(e), m.Group != null, "has LinkedEntityGroup");
            if (m.Group != null)
            {
                var g = World.GetBuffer<LinkedEntityGroup>(e);
                if (g.Length != m.Group.Count) Fail(e, "group length");
                for (int i = 0; i < g.Length; i++) if (g[i].Value != m.Group[i]) Fail(e, "group member");
            }
        }
        Assert.That(World.Query().With<Health>().Build().CalculateEntityCount(), Is.EqualTo(nonPrefabHealth));
        Assert.That(World.Query().With<Prefab>().Build().CalculateEntityCount(), Is.EqualTo(prefabs));
        Assert.That(World.Query().With<EnA>().Build().CalculateEntityCount(), Is.EqualTo(enAOn));
    }
}
