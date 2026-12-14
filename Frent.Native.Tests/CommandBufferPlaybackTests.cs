using System.Text;

namespace Frent.Native.Tests;

public unsafe class CommandBufferPlaybackTests : WorldTest
{
    static ComponentType P => ComponentType<Position>.Value;
    static ComponentType V => ComponentType<Velocity>.Value;
    static ComponentType H => ComponentType<Health>.Value;
    static ComponentType R => ComponentType<Rotation>.Value;
    static ComponentType TA => ComponentType<TagA>.Value;

    [Test]
    public void SeveralAddsMoveTheEntityOnce()
    {
        var e = World.CreateEntity(new Position(1, 2, 3), new Velocity(4, 5, 6));
        var other = World.CreateEntity(new Position(9, 9, 9), new Velocity());
        var ecb = World.CreateCommandBuffer();
        try
        {
            var pw = ecb.AsParallelWriter();
            pw.AddComponent(0, e, R, new Rotation { W = 7 });
            pw.AddComponent(0, e, TA);
            pw.AddComponent(0, e, H, new Health(11));
            pw.SetComponent(0, e, P, new Position(10, 20, 30));
            pw.SetComponent(1, other, P, new Position(8, 8, 8));
            ecb.Playback(ref World);
            Assert.That(ecb._data->LastMoves, Is.EqualTo(1));
            Assert.That(ecb._data->LastGroups, Is.EqualTo(2));
            Assert.That(World.GetComponent<Position>(e).Y, Is.EqualTo(20));
            Assert.That(World.GetComponent<Velocity>(e).Z, Is.EqualTo(6));
            Assert.That(World.GetComponent<Rotation>(e).W, Is.EqualTo(7));
            Assert.That(World.GetComponent<Health>(e).Value, Is.EqualTo(11));
            Assert.That(World.HasComponent<TagA>(e));
            Assert.That(World.GetComponent<Position>(other).X, Is.EqualTo(8));
            Assert.That(World.GetArchetype(e).ComponentCount, Is.EqualTo(5));
        }
        finally { ecb.Dispose(); }
    }

    [Test]
    public void AddThenRemoveDoesNotMoveAndRemoveThenAddZeroes()
    {
        var e = World.CreateEntity(new Position(1, 2, 3), new Health(5));
        var ecb = World.CreateCommandBuffer();
        try
        {
            ecb.AddComponent(e, new Rotation { X = 1 });
            ecb.RemoveComponent<Rotation>(e);
            ecb.Playback(ref World);
            Assert.That(ecb._data->LastMoves, Is.EqualTo(0));
            Assert.That(World.HasComponent<Rotation>(e), Is.False);

            ecb.RemoveComponent<Health>(e);
            ecb.AddComponent(e, H); // zeroed
            ecb.Playback(ref World);
            Assert.That(ecb._data->LastMoves, Is.EqualTo(0));
            Assert.That(World.GetComponent<Health>(e).Value, Is.EqualTo(0));

            World.SetComponent(e, new Health(3));
            ecb.AddComponent(e, H); // already present, no value: no-op
            ecb.Playback(ref World);
            Assert.That(World.GetComponent<Health>(e).Value, Is.EqualTo(3));
            ecb.AddComponent(e, new Health(4)); // already present with a value: sets it
            ecb.Playback(ref World);
            Assert.That(World.GetComponent<Health>(e).Value, Is.EqualTo(4));

            // remove + add another type: one move along a two-step path
            ecb.RemoveComponent<Health>(e);
            ecb.AddComponent(e, new Velocity(1, 1, 1));
            ecb.SetComponent(e, new Position(5, 5, 5));
            ecb.Playback(ref World);
            Assert.That(ecb._data->LastMoves, Is.EqualTo(1));
            Assert.That(World.HasComponent<Health>(e), Is.False);
            Assert.That(World.GetComponent<Velocity>(e).X, Is.EqualTo(1));
            Assert.That(World.GetComponent<Position>(e).Z, Is.EqualTo(5));
        }
        finally { ecb.Dispose(); }
    }

    [Test]
    public void DeferredEntitiesAreCreatedOnceInTheirFinalArchetype()
    {
        var arch = World.GetOrCreateArchetype(P);
        var ecb = World.CreateCommandBuffer();
        try
        {
            var pw = ecb.AsParallelWriter();
            var d = pw.CreateEntity(3, arch);
            pw.AddComponent(3, d, V, new Velocity(1, 2, 3));
            pw.AddComponent(3, d, R, new Rotation { Y = 4 });
            pw.RemoveComponent(3, d, R);
            pw.SetComponent(3, d, P, new Position(7, 0, 0));
            var gone = pw.CreateEntity(4, arch);
            pw.SetComponent(4, gone, P, new Position(1, 1, 1));
            pw.DestroyEntity(4, gone);
            int before = World.EntityCount;
            ecb.Playback(ref World);
            Assert.That(ecb._data->LastCreates, Is.EqualTo(1));
            Assert.That(ecb._data->LastMoves, Is.EqualTo(0));
            Assert.That(World.EntityCount, Is.EqualTo(before + 1));
            var q = World.Query().With<Position>().With<Velocity>().Build();
            Assert.That(q.CalculateEntityCount(), Is.EqualTo(1));
            foreach (var chunk in q.GetChunkIterator())
            {
                Assert.That(chunk.GetComponents<Position>(P)[0].X, Is.EqualTo(7));
                Assert.That(chunk.GetComponents<Velocity>(V)[0].Z, Is.EqualTo(3));
                Assert.That(chunk.Has(R), Is.False);
            }
        }
        finally { ecb.Dispose(); }
    }

    [Test]
    public void SetOnlyPlaybackWritesInPlaceAndBumpsVersions()
    {
        var es = new Entity[3000];
        for (int i = 0; i < es.Length; i++) es[i] = World.CreateEntity(new Position(i, 0, 0), new Health(i));
        World.IncrementVersion();
        uint v = World.GlobalVersion;
        var ecb = World.CreateCommandBuffer();
        try
        {
            var pw = ecb.AsParallelWriter();
            Parallel.For(0, 4, t =>
            {
                var w = t % 2 == 0 ? pw : pw.ForThread(NativeJobs.CurrentThreadIndex);
                for (int i = t; i < es.Length; i += 4)
                {
                    w.SetComponent(i, es[i], H, new Health(-i));
                    w.SetComponent(i, es[i], H, new Health(-2 * i)); // later wins
                }
            });
            ecb.Playback(ref World);
            Assert.That(ecb._data->LastGroups, Is.EqualTo(0), "Set-only path");
            for (int i = 0; i < es.Length; i++) Assert.That(World.GetComponent<Health>(es[i]).Value, Is.EqualTo(-2 * i));
            foreach (var chunk in World.Query().With<Health>().Build().GetChunkIterator())
            {
                Assert.That(chunk.GetChangeVersion(H), Is.EqualTo(v));
                Assert.That(chunk.DidChange(P, v), Is.False);
            }

            World.DestroyEntity(es[0]);
            ecb.SetComponent(es[0], new Health(1));
            Assert.Throws<InvalidOperationException>(() => ecb.Playback(ref World));
            ecb.SetComponent(es[1], new Velocity()); // missing component
            Assert.Throws<InvalidOperationException>(() => ecb.Playback(ref World));
            Assert.That(ecb.CountCommands(), Is.EqualTo(0));
        }
        finally { ecb.Dispose(); }
    }

    [Test]
    public void CommandsOnDestroyedOrDeadEntitiesThrow()
    {
        var e = World.CreateEntity(new Position());
        var ecb = World.CreateCommandBuffer();
        try
        {
            ecb.DestroyEntity(e);
            ecb.AddComponent(e, new Health(1));
            Assert.Throws<InvalidOperationException>(() => ecb.Playback(ref World));
            Assert.That(World.Exists(e));
            World.DestroyEntity(e);
            ecb.DestroyEntity(e); // destroying a dead entity is a no-op
            ecb.DestroyEntity(e);
            ecb.Playback(ref World);
            ecb.RemoveComponent<Position>(e);
            Assert.Throws<InvalidOperationException>(() => ecb.Playback(ref World));
        }
        finally { ecb.Dispose(); }
    }

    [Test]
    public void ForThreadOutOfRangeIsUnbound()
    {
        var ecb = World.CreateCommandBuffer();
        try
        {
            var pw = ecb.AsParallelWriter();
            Assert.That(pw.IsThreadBound, Is.False);
            Assert.That(pw.ForThread(0).IsThreadBound);
            Assert.That(pw.ForThread(EntityCommandBuffer.ThreadSlotCount - 1).IsThreadBound);
            Assert.That(pw.ForThread(-1).IsThreadBound, Is.False);
            Assert.That(pw.ForThread(EntityCommandBuffer.ThreadSlotCount).IsThreadBound, Is.False);
        }
        finally { ecb.Dispose(); }
    }

    [Test]
    public void CommandsAreCompact()
    {
        var e = World.CreateEntity(new Position());
        var ecb = World.CreateCommandBuffer();
        try
        {
            var pw = ecb.AsParallelWriter().ForThread(0);
            for (int i = 0; i < 100; i++) pw.SetComponent(7, e, P, new Position(i, 0, 0));
            // one 13-byte key record (key, run count, run length), then 13 bytes of header + 12 bytes of payload per command
            Assert.That(ecb.RecordedBytes, Is.EqualTo(13 + 100 * (13 + 12)));
            ecb.Playback(ref World);
            Assert.That(World.GetComponent<Position>(e).X, Is.EqualTo(99));
        }
        finally { ecb.Dispose(); }
    }

    [Test]
    public void RecordingAndPlaybackDoNotAllocate()
    {
        var es = new Entity[4000];
        for (int i = 0; i < es.Length; i++) es[i] = World.CreateEntity(new Position(i, 0, 0));
        var arch = World.GetOrCreateArchetype(P, H);
        var ecb = World.CreateCommandBuffer();
        try
        {
            void Round()
            {
                var pw = ecb.AsParallelWriter();
                var bound = pw.ForThread(3);
                for (int i = 0; i < es.Length; i++)
                {
                    pw.AddComponent(i, es[i], H, new Health(i));
                    bound.SetComponent(i + 10_000, es[i], P, new Position(1, 1, 1));
                    var d = bound.CreateEntity(i + 20_000, arch);
                    bound.SetComponent(i + 20_000, d, H, new Health(1));
                    ecb.RemoveComponent(es[i], R);
                }
                ecb.Playback(ref World);
                for (int i = 0; i < es.Length; i++) ecb.RemoveComponent(es[i], H);
                ecb.Playback(ref World);
            }
            for (int i = 0; i < 4; i++) Round();
            long before = GC.GetAllocatedBytesForCurrentThread();
            Round();
            long mid = GC.GetAllocatedBytesForCurrentThread();
            ecb.Playback(ref World);
            long after = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(mid - before, Is.EqualTo(0), "round; empty playback: " + (after - mid));
        }
        finally { ecb.Dispose(); }
    }

    // ------------------------------------------------------------------ fuzz: playback equals sequential world ops

    enum Op { Add, AddZero, Remove, Set, Destroy, Create }

    record struct Cmd(int Key, Op Op, int Target, int Type, int Value);

    static readonly ComponentType[] FuzzTypes =
    {
        ComponentType<Position>.Value, ComponentType<Velocity>.Value, ComponentType<Health>.Value,
        ComponentType<TagA>.Value, ComponentType<Mat4>.Value,
    };

    /// <summary>
    /// Generates commands in playback order (keys ascending, several commands per key). Targets index a model entity list:
    /// the first <paramref name="initial"/> exist before playback, later ones are created by a Create command and only used
    /// within that key (a job uses the deferred handle it just got).
    /// </summary>
    static List<Cmd> Generate(int seed, int initial, int keys, out List<int> initialTypes)
    {
        var rng = new Random(seed);
        initialTypes = new List<int>();
        var alive = new List<bool>();
        var types = new List<HashSet<int>>();
        for (int i = 0; i < initial; i++)
        {
            int mask = rng.Next(1, 32);
            initialTypes.Add(mask);
            alive.Add(true);
            types.Add(Enumerable.Range(0, 5).Where(t => (mask & (1 << t)) != 0).ToHashSet());
        }
        var cmds = new List<Cmd>();
        for (int key = 0; key < keys; key++)
        {
            var local = new List<int>();
            int count = rng.Next(1, 12);
            for (int c = 0; c < count; c++)
            {
                if (rng.Next(12) == 0)
                {
                    int target = alive.Count;
                    alive.Add(true);
                    types.Add(new HashSet<int> { 0 });
                    local.Add(target);
                    cmds.Add(new Cmd(key, Op.Create, target, 0, 0));
                    continue;
                }
                int t = rng.Next(3) == 0 && local.Count > 0 ? local[rng.Next(local.Count)] : rng.Next(initial);
                if (!alive[t])
                {
                    cmds.Add(new Cmd(key, Op.Destroy, t, 0, 0)); // the only command allowed on a destroyed entity
                    continue;
                }
                int type = rng.Next(5);
                int value = rng.Next(1, 1_000_000);
                Op op = (Op)rng.Next(5);
                if (op == Op.Destroy && rng.Next(4) != 0) op = Op.Set; // keep destroys rare
                if (op == Op.Set && !types[t].Contains(type)) op = Op.Add;
                if (op == Op.Set && type == 3) op = Op.AddZero; // tags have no value
                switch (op)
                {
                    case Op.Add: case Op.AddZero: types[t].Add(type); break;
                    case Op.Remove: types[t].Remove(type); break;
                    case Op.Destroy: alive[t] = false; break;
                }
                cmds.Add(new Cmd(key, op, t, type, value));
            }
        }
        return cmds;
    }

    static void WriteValue(int type, int value, byte* dst)
    {
        switch (type)
        {
            case 0: *(Position*)dst = new Position(value, value + 1, -value); break;
            case 1: *(Velocity*)dst = new Velocity(-value, value * 2, 0.5f); break;
            case 2: *(Health*)dst = new Health(value); break;
            case 4: *(Mat4*)dst = new Mat4 { M00 = value, M33 = -value, M12 = 3 }; break;
        }
    }

    static Entity[] CreateInitial(NativeWorld w, List<int> masks)
    {
        var es = new Entity[masks.Count];
        var buf = stackalloc ComponentType[5];
        for (int i = 0; i < masks.Count; i++)
        {
            int n = 0;
            for (int t = 0; t < 5; t++) if ((masks[i] & (1 << t)) != 0) buf[n++] = FuzzTypes[t];
            es[i] = w.CreateEntity(w.GetOrCreateArchetype(buf, n));
            byte* tmp = stackalloc byte[64];
            for (int t = 0; t < 5; t++)
                if ((masks[i] & (1 << t)) != 0 && FuzzTypes[t].Size > 0)
                {
                    WriteValue(t, i * 7 + t, tmp);
                    w.AddComponent(es[i], FuzzTypes[t], tmp); // present: sets the value
                }
        }
        return es;
    }

    /// <summary>Applies the commands one by one with the world's own structural operations.</summary>
    static void ApplySequential(NativeWorld w, Entity[] initial, List<Cmd> cmds)
    {
        var map = new Dictionary<int, Entity>();
        for (int i = 0; i < initial.Length; i++) map[i] = initial[i];
        var posArch = w.GetOrCreateArchetype(FuzzTypes[0]);
        byte* tmp = stackalloc byte[64];
        foreach (var c in cmds)
        {
            ComponentType type = FuzzTypes[c.Type];
            switch (c.Op)
            {
                case Op.Create: map[c.Target] = w.CreateEntity(posArch); break;
                case Op.Destroy: if (w.Exists(map[c.Target])) w.DestroyEntity(map[c.Target]); break;
                case Op.Add: WriteValue(c.Type, c.Value, tmp); w.AddComponent(map[c.Target], type, type.Size > 0 ? tmp : null); break;
                case Op.AddZero: w.AddComponent(map[c.Target], type, null); break;
                case Op.Remove: w.RemoveComponent(map[c.Target], type); break;
                case Op.Set: WriteValue(c.Type, c.Value, tmp); w.AddComponent(map[c.Target], type, tmp); break;
            }
        }
    }

    static string Describe(NativeWorld w, Entity e)
    {
        if (!w.Exists(e)) return "dead";
        var sb = new StringBuilder();
        for (int t = 0; t < 5; t++)
        {
            ComponentType type = FuzzTypes[t];
            if (!w.HasComponent(e, type)) continue;
            sb.Append(t).Append(':');
            byte* p = (byte*)w.GetComponentPtr(e, type);
            for (int b = 0; b < type.Size; b++) sb.Append(p[b].ToString("x2"));
            sb.Append(' ');
        }
        return sb.ToString();
    }

    /// <summary>Every entity of the world, by entity handle (archetype order, then row order).</summary>
    static string Snapshot(NativeWorld w)
    {
        var sb = new StringBuilder();
        foreach (var chunk in w.Query().Build().GetChunkIterator())
            for (int i = 0; i < chunk.Count; i++)
                sb.Append(chunk.Entities[i]).Append('=').Append(Describe(w, chunk.Entities[i])).Append('\n');
        return sb.ToString();
    }

    static List<string> Contents(NativeWorld w)
    {
        var list = new List<string>();
        foreach (var chunk in w.Query().Build().GetChunkIterator())
            for (int i = 0; i < chunk.Count; i++) list.Add(Describe(w, chunk.Entities[i]));
        list.Sort(StringComparer.Ordinal);
        return list;
    }

    [Test]
    public void FuzzPlaybackEqualsSequentialWorldOperations([Range(1, 12)] int seed)
    {
        Platform.RequireThreads();
        var cmds = Generate(seed, initial: 300, keys: 400, out var masks);
        var a = NativeWorld.Create();
        var b = NativeWorld.Create();
        var ecb = a.CreateCommandBuffer();
        try
        {
            var ea = CreateInitial(a, masks);
            var eb = CreateInitial(b, masks);
            Record(ecb, ea, cmds, threads: 1 + seed % 4, a.GetOrCreateArchetype(FuzzTypes[0]));
            Assert.That(ecb.CountCommands(), Is.EqualTo(cmds.Count));
            ecb.Playback(ref a);
            ApplySequential(b, eb, cmds);
            for (int i = 0; i < ea.Length; i++) Assert.That(Describe(a, ea[i]), Is.EqualTo(Describe(b, eb[i])), $"entity {i}");
            Assert.That(a.EntityCount, Is.EqualTo(b.EntityCount));
            Assert.That(Contents(a), Is.EqualTo(Contents(b)));
            Assert.That(ecb._data->LastMoves, Is.LessThanOrEqualTo(ecb._data->LastGroups));
        }
        finally { ecb.Dispose(); a.Dispose(); b.Dispose(); }
    }

    [Test]
    public void PlaybackIsIdenticalForEveryThreadCount([Values(5, 6)] int seed)
    {
        Platform.RequireThreads();
        var cmds = Generate(seed, initial: 500, keys: 1000, out var masks);
        string? first = null;
        foreach (int threads in new[] { 1, 2, 4, 3, 4 })
        {
            var w = NativeWorld.Create();
            var ecb = w.CreateCommandBuffer();
            try
            {
                var es = CreateInitial(w, masks);
                Record(ecb, es, cmds, threads, w.GetOrCreateArchetype(FuzzTypes[0]));
                ecb.Playback(ref w);
                string snap = Snapshot(w);
                if (first == null) first = snap;
                else Assert.That(snap, Is.EqualTo(first), $"{threads} threads");
            }
            finally { ecb.Dispose(); w.Dispose(); }
        }
    }

    /// <summary>
    /// Records the commands from <paramref name="threads"/> threads: keys are dealt to threads round-robin, each thread
    /// records its keys in order, through a thread-bound writer for even keys and an unbound one for odd keys.
    /// </summary>
    static void Record(EntityCommandBuffer ecb, Entity[] initial, List<Cmd> cmds, int threads, Archetype arch)
    {
        var byKey = cmds.GroupBy(c => c.Key).ToDictionary(g => g.Key, g => g.ToList());
        int keys = cmds.Max(c => c.Key) + 1;
        var pw = ecb.AsParallelWriter();
        var errors = new List<Exception>();
        var ths = new Thread[threads];
        for (int t = 0; t < threads; t++)
        {
            int tt = t;
            ths[t] = new Thread(() =>
            {
                try
                {
                    var bound = pw.ForThread(NativeJobs.CurrentThreadIndex);
                    byte* tmp = stackalloc byte[64];
                    for (int key = tt; key < keys; key += threads)
                    {
                        if (!byKey.TryGetValue(key, out var list)) continue;
                        var w = key % 2 == 0 ? bound : pw;
                        var local = new Dictionary<int, Entity>();
                        foreach (var c in list)
                        {
                            Entity e = c.Target < initial.Length ? initial[c.Target] : local.GetValueOrDefault(c.Target);
                            ComponentType type = FuzzTypes[c.Type];
                            WriteValue(c.Type, c.Value, tmp);
                            switch (c.Op)
                            {
                                case Op.Create: local[c.Target] = w.CreateEntity(key, arch); break;
                                case Op.Destroy: w.DestroyEntity(key, e); break;
                                case Op.Add when type.Size == 0: w.AddComponent(key, e, type); break;
                                case Op.Add when c.Type == 0: w.AddComponent(key, e, type, *(Position*)tmp); break;
                                case Op.Add when c.Type == 1: w.AddComponent(key, e, type, *(Velocity*)tmp); break;
                                case Op.Add when c.Type == 2: w.AddComponent(key, e, type, *(Health*)tmp); break;
                                case Op.Add: w.AddComponent(key, e, type, *(Mat4*)tmp); break;
                                case Op.AddZero: w.AddComponent(key, e, type); break;
                                case Op.Remove: w.RemoveComponent(key, e, type); break;
                                case Op.Set when c.Type == 0: w.SetComponent(key, e, type, *(Position*)tmp); break;
                                case Op.Set when c.Type == 1: w.SetComponent(key, e, type, *(Velocity*)tmp); break;
                                case Op.Set when c.Type == 2: w.SetComponent(key, e, type, *(Health*)tmp); break;
                                case Op.Set: w.SetComponent(key, e, type, *(Mat4*)tmp); break;
                            }
                            if ((c.Value & 7) == 0) Thread.Yield();
                        }
                    }
                }
                catch (Exception ex) { lock (errors) errors.Add(ex); }
            });
        }
        foreach (var th in ths) th.Start();
        foreach (var th in ths) th.Join();
        if (errors.Count > 0) throw new AggregateException(errors);
    }
}
