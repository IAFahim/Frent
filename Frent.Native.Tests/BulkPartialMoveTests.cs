namespace Frent.Native.Tests;

/// <summary>Bulk add and remove on queries whose enabled-state filter lets only some rows of an archetype through.</summary>
public unsafe class BulkPartialMoveTests : WorldTest
{
    private sealed class Model
    {
        public bool EnA, EnB, Tag, Vel, Extra, Buf;
        public int ExtraValue;
    }

    private void CheckInvariants()
    {
        WorldData* w = World._data;
        long total = 0;
        for (int i = 0; i < w->ArchetypeCount; i++)
        {
            ArchetypeData* a = w->Archetypes[i];
            int sum = 0;
            for (int ci = 0; ci < a->ChunkCount; ci++)
            {
                ChunkHeader* c = a->Chunks[ci];
                Assert.That(c->Count, Is.GreaterThan(0), "empty chunk kept");
                if (ci < a->ChunkCount - 1) Assert.That(c->Count, Is.EqualTo(a->ChunkCapacity), "only the last chunk may be partial");
                Assert.That(c->IndexInArchetype, Is.EqualTo(ci));
                sum += c->Count;
                int* ents = (int*)((byte*)c + a->EntityOffset);
                for (int r = 0; r < c->Count; r++)
                    Assert.That(w->Entities[ents[r]].Location, Is.EqualTo(WorldOps.Pack(c->ChunkId, r)), "entity location");
                if (a->EnableableCount != 0)
                {
                    int* counts = EnableOps.Counts(a, c);
                    for (int s = 0; s < a->EnableableCount; s++)
                    {
                        int off = 0;
                        for (int r = 0; r < c->Count; r++) if (!EnableOps.Get(EnableOps.BitsOf(a, c, s), r)) off++;
                        Assert.That(counts[s], Is.EqualTo(off), "disabled count");
                    }
                }
            }
            Assert.That(sum, Is.EqualTo(a->EntityCount), "archetype entity count");
            total += sum;
        }
        Assert.That(total, Is.EqualTo(w->EntityCount));
    }

    [Test]
    public void Random_partial_adds_and_removes_match_a_model([Values(1, 2, 3)] int seed)
    {
        var rng = new Random(seed);
        var model = new Dictionary<Entity, Model>();
        const int N = 6000;
        for (int i = 0; i < N; i++)
        {
            Entity e = World.CreateEntity(new Health(i), new EnA(i));
            World.AddComponent(e, new EnB { V = i });
            var m = new Model { EnA = rng.Next(3) != 0, EnB = rng.Next(2) == 0, Vel = rng.Next(2) == 0, Buf = rng.Next(3) == 0 };
            if (m.Vel) World.AddComponent(e, new Velocity(i, 0, 0));
            if (m.Buf) { var b = World.AddBuffer<Elem>(e); for (int k = 0; k < i % 9; k++) b.Add(new Elem(i * 10 + k)); }
            World.SetComponentEnabled<EnA>(e, m.EnA);
            World.SetComponentEnabled<EnB>(e, m.EnB);
            model[e] = m;
        }

        for (int step = 0; step < 40; step++)
        {
            int op = step == 15 || step == 35 ? 6 : rng.Next(6);
            bool onA = rng.Next(2) == 0;
            var qb = World.Query().With<Health>();
            qb = onA ? qb.With<EnA>() : qb.WithDisabled<EnB>();
            var q = qb.Build();
            Func<Model, bool> pass = onA ? m => m.EnA : m => !m.EnB;
            int value = step * 7;
            switch (op)
            {
                case 0: World.AddComponent<TagA>(q); foreach (var m in model.Values) if (pass(m)) m.Tag = true; break;
                case 1: World.RemoveComponent<TagA>(q); foreach (var m in model.Values) if (pass(m)) m.Tag = false; break;
                case 2: World.AddComponent(q, new Counter { Visits = value }); foreach (var m in model.Values) if (pass(m)) { m.Extra = true; m.ExtraValue = value; } break;
                case 3: World.RemoveComponent<Counter>(q); foreach (var m in model.Values) if (pass(m)) m.Extra = false; break;
                case 4: World.RemoveComponent<Velocity>(q); foreach (var m in model.Values) if (pass(m)) m.Vel = false; break;
                case 5: World.RemoveComponent<Elem>(q); foreach (var m in model.Values) if (pass(m)) m.Buf = false; break;
                case 6:
                    var gone = model.Where(kv => pass(kv.Value)).Select(kv => kv.Key).ToList();
                    World.DestroyEntities(q);
                    foreach (Entity e in gone) { Assert.That(World.Exists(e), Is.False); model.Remove(e); }
                    break;
            }
            // shuffle the enabled states a little between steps
            foreach (var (e, m) in model)
            {
                if (rng.Next(10) == 0) { m.EnA = !m.EnA; World.SetComponentEnabled<EnA>(e, m.EnA); }
                if (rng.Next(10) == 0) { m.EnB = !m.EnB; World.SetComponentEnabled<EnB>(e, m.EnB); }
            }
            CheckInvariants();
        }

        foreach (var (e, m) in model)
        {
            int id = World.GetComponent<Health>(e).Value;
            Assert.That(World.GetComponent<EnA>(e).V, Is.EqualTo(id));
            Assert.That(World.GetComponent<EnB>(e).V, Is.EqualTo(id));
            Assert.That(World.IsComponentEnabled<EnA>(e), Is.EqualTo(m.EnA));
            Assert.That(World.IsComponentEnabled<EnB>(e), Is.EqualTo(m.EnB));
            Assert.That(World.HasComponent<TagA>(e), Is.EqualTo(m.Tag));
            Assert.That(World.HasComponent<Velocity>(e), Is.EqualTo(m.Vel));
            if (m.Vel) Assert.That(World.GetComponent<Velocity>(e).X, Is.EqualTo(id));
            Assert.That(World.HasComponent<Counter>(e), Is.EqualTo(m.Extra));
            if (m.Extra) Assert.That(World.GetComponent<Counter>(e).Visits, Is.EqualTo(m.ExtraValue));
            Assert.That(World.HasBuffer<Elem>(e), Is.EqualTo(m.Buf));
            if (m.Buf)
            {
                var b = World.GetBuffer<Elem>(e);
                Assert.That(b.Length, Is.EqualTo(id % 9));
                for (int k = 0; k < b.Length; k++) Assert.That(b[k].V, Is.EqualTo(id * 10 + k));
            }
        }
        Assert.That(World.Query().With<EnA>().Build().CalculateEntityCount(), Is.EqualTo(model.Values.Count(m => m.EnA)));
        Assert.That(model.Count, Is.LessThan(N));
        for (int i = 0; i < 1000; i++) Assert.That(model.ContainsKey(World.CreateEntity(new Health(-1))), Is.False); // freed slots come back with new versions
        CheckInvariants();
    }

    [Test]
    public void Random_change_filtered_adds_and_removes_match_the_query([Values(1, 2, 3)] int seed)
    {
        var rng = new Random(seed);
        var has = new Dictionary<Entity, (bool Tag, bool Vel, bool Extra, int ExtraValue)>();
        const int N = 12000;
        var all = new List<Entity>();
        for (int i = 0; i < N; i++)
        {
            Entity e = World.CreateEntity(new Health(i), new Position(i, 0, 0), new EnA(i));
            bool vel = rng.Next(2) == 0, extra = rng.Next(3) == 0;
            if (vel) World.AddComponent(e, new Velocity(i, 0, 0));
            if (extra) World.AddComponent(e, new Counter { Visits = -1 });
            if (rng.Next(4) == 0) World.SetComponentEnabled<EnA>(e, false);
            has[e] = (false, vel, extra, -1);
            all.Add(e);
        }

        for (int step = 0; step < 24; step++)
        {
            uint since = World.GlobalVersion;
            World.IncrementVersion();
            for (int k = 1 + rng.Next(6); k > 0; k--)
            {
                Entity e = all[rng.Next(all.Count)];
                World.SetComponent(e, new Position(World.GetComponent<Health>(e).Value, 0, 0));
            }
            var qb = World.Query().With<Health>().WithChangeFilter<Position>();
            if (rng.Next(2) == 0) qb = qb.With<EnA>();
            NativeQuery q = qb.Build().WithChangeVersion(since);
            var passing = new HashSet<Entity>();
            foreach (Entity e in q.Entities) passing.Add(e);
            Assert.That(passing.Count, Is.LessThan(all.Count));
            int value = step * 11;
            switch (rng.Next(5))
            {
                case 0: World.AddComponent<TagA>(q); foreach (Entity e in passing) has[e] = has[e] with { Tag = true }; break;
                case 1: World.RemoveComponent<TagA>(q); foreach (Entity e in passing) has[e] = has[e] with { Tag = false }; break;
                case 2: World.AddComponent(q, new Counter { Visits = value }); foreach (Entity e in passing) has[e] = has[e] with { Extra = true, ExtraValue = value }; break;
                case 3: World.RemoveComponent<Counter>(q); foreach (Entity e in passing) has[e] = has[e] with { Extra = false }; break;
                case 4: World.RemoveComponent<Velocity>(q); foreach (Entity e in passing) has[e] = has[e] with { Vel = false }; break;
            }
            CheckInvariants();
            foreach (Entity e in all)
            {
                var m = has[e];
                int id = World.GetComponent<Health>(e).Value;
                Assert.That(World.GetComponent<Position>(e).X, Is.EqualTo(id));
                Assert.That(World.HasComponent<TagA>(e), Is.EqualTo(m.Tag), "TagA");
                Assert.That(World.HasComponent<Velocity>(e), Is.EqualTo(m.Vel), "Velocity");
                if (m.Vel) Assert.That(World.GetComponent<Velocity>(e).X, Is.EqualTo(id));
                Assert.That(World.HasComponent<Counter>(e), Is.EqualTo(m.Extra), "Counter");
                if (m.Extra) Assert.That(World.GetComponent<Counter>(e).Visits, Is.EqualTo(m.ExtraValue), "Counter value (rows that did not pass keep theirs)");
            }
        }
    }
}
