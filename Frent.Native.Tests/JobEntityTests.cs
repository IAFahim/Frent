namespace Frent.Native.Tests;

// ---------------------------------------------------------------- generated jobs (Frent.Native.Generator)

public partial struct GenMove : IJobEntity
{
    public float Dt;
    void Execute(ref Position p, in Velocity v) { p.X += v.X * Dt; p.Y += v.Y * Dt; p.Z += v.Z * Dt; }
}

public struct HandMove : IForEach<Position, Velocity>
{
    public float Dt;
    public void Execute(ref Position p, ref Velocity v) { p.X += v.X * Dt; p.Y += v.Y * Dt; p.Z += v.Z * Dt; }
}

/// <summary>Six components, a buffer, the entity and all three index parameters.</summary>
public partial struct GenWide : IJobEntity
{
    public int Salt;
    void Execute(Entity e, ref C0 c0, ref C1 c1, ref C2 c2, in C3 c3, in C4 c4, ref C5 c5, DynamicBuffer<Elem> buf,
                 [EntityIndexInQuery] int entityIndex, [ChunkIndexInQuery] int chunkIndex, [EntityIndexInChunk] int row)
    {
        c0.V += c3.V + Salt;
        c1.V += (int)c4.V + e.Index;
        c2.V += c5.A;
        c5.B = entityIndex;
        c5.C = chunkIndex * 10_000 + row;
        buf.Add(new Elem(c0.V));
    }
}

public struct HandWideA : IForEach<C0, C3> { public int Salt; public void Execute(ref C0 c0, ref C3 c3) => c0.V += c3.V + Salt; }
public struct HandWideB : IForEachWithEntity<C1, C4> { public void Execute(Entity e, ref C1 c1, ref C4 c4) => c1.V += (int)c4.V + e.Index; }
public struct HandWideC : IForEach<C2, C5> { public void Execute(ref C2 c2, ref C5 c5) => c2.V += c5.A; }
public struct HandWideD : IForEach<C0, DynamicBuffer<Elem>> { public void Execute(ref C0 c0, ref DynamicBuffer<Elem> b) => b.Add(new Elem(c0.V)); }

/// <summary>Enableable parameter plus every query attribute.</summary>
[WithAll(typeof(TagA))]
[WithNone(typeof(TagB), typeof(EnB))]
[WithAny(typeof(Health), typeof(Counter))]
public partial struct GenFiltered : IJobEntity
{
    void Execute(ref EnA a, in Position p) => a.V += 1 + (int)p.X;
}

public struct HandFiltered : IForEach<EnA, Position>
{
    public void Execute(ref EnA a, ref Position p) => a.V += 1 + (int)p.X;
}

/// <summary>Processes rows whose EnA is disabled.</summary>
[WithDisabled(typeof(EnA))]
public partial struct GenDisabled : IJobEntity
{
    void Execute(ref EnA a, ref Position p) { a.V += 100; p.Y = -1; }
}

public struct HandDisabled : IForEach<EnA, Position>
{
    public void Execute(ref EnA a, ref Position p) { a.V += 100; p.Y = -1; }
}

/// <summary>Every row, whatever the enabled state.</summary>
[WithOptions(QueryOptions.IgnoreEnabledState)]
public partial struct GenIgnoreEnabled : IJobEntity
{
    public long Sum;
    void Execute(in EnA a) => Sum += a.V;
}

/// <summary>Dense entity indices: records which entity got which index.</summary>
public unsafe partial struct GenIndices : IJobEntity
{
    public int* IndexOfEntity;     // by entity index
    public int* Hits;              // by entity index in query
    void Execute(Entity e, in EnA a, [EntityIndexInQuery] int index)
    {
        IndexOfEntity[e.Index] = index;
        Interlocked.Increment(ref Hits[index]);
    }
}

/// <summary>Records destroys through a parallel command buffer with the chunk index as sort key.</summary>
public partial struct GenReap : IJobEntity
{
    public EntityCommandBuffer.ParallelWriter Writer;
    void Execute(Entity e, in Health h, [ChunkIndexInQuery] int sortKey)
    {
        if (h.Value <= 0) Writer.DestroyEntity(sortKey, e);
    }
}

/// <summary>Accumulates into a field (persists on Run, like ForEach(ref job)).</summary>
public partial struct GenSum : IJobEntity
{
    public long Sum;
    void Execute(in Health h) => Sum += h.Value;
}

public unsafe partial class JobEntityTests : WorldTest
{
    /// <summary>A job nested in a partial class, with a read-only buffer.</summary>
    partial struct NestedBufferSum : IJobEntity
    {
        public long Sum;
        void Execute(in DynamicBuffer<Elem> b) { for (int i = 0; i < b.Length; i++) Sum += b[i].V; }
    }

    static readonly ScheduleOptions Small = new ScheduleOptions { MaxThreads = 4, MinItemsPerThread = 64, BatchesPerThread = 4 };

    /// <summary>Several archetypes, several chunks each.</summary>
    private List<Entity> Populate(int n, NativeWorld world, bool extras = true)
    {
        var list = new List<Entity>();
        for (int i = 0; i < n; i++)
        {
            Entity e = world.CreateEntity(new Position(i, i * 2, 0), new Velocity(1, 2, 3));
            if (extras && i % 3 == 0) world.AddComponent(e, new Health(i));
            if (extras && i % 5 == 0) world.AddComponent<TagA>(e);
            list.Add(e);
        }
        return list;
    }

    private static Position[] Positions(NativeWorld world, List<Entity> ents)
    {
        var r = new Position[ents.Count];
        for (int i = 0; i < r.Length; i++) r[i] = world.GetComponent<Position>(ents[i]);
        return r;
    }

    [Test]
    public void Move_MatchesForEach_SerialAndParallel()
    {
        using var other = new WorldScope();
        var a = Populate(5_000, World);
        var b = Populate(5_000, other.World);
        var qa = GenMove.CreateQuery(World);
        var qb = other.World.Query().With<Position>().With<Velocity>().Build();

        var gen = new GenMove { Dt = 0.5f };
        gen.Run(qa);
        gen.ScheduleParallel(qa, Small);
        gen.Run(World);
        gen.ScheduleParallel(World);

        var hand = new HandMove { Dt = 0.5f };
        qb.ForEach<HandMove, Position, Velocity>(ref hand);
        qb.ScheduleParallelForEach<HandMove, Position, Velocity>(hand, Small);
        qb.ForEach<HandMove, Position, Velocity>(ref hand);
        qb.ForEach<HandMove, Position, Velocity>(ref hand);

        Assert.That(Positions(World, a), Is.EqualTo(Positions(other.World, b)));
        Assert.That(World.GetComponent<Position>(a[10]).X, Is.EqualTo(10 + 4 * 0.5f));
    }

    [Test]
    public void SixComponentsBufferEntityAndIndices_MatchHandWritten([Values(false, true)] bool parallel)
    {
        using var other = new WorldScope();
        var ea = PopulateWide(3_000, World);
        var eb = PopulateWide(3_000, other.World);

        var gen = new GenWide { Salt = 7 };
        var q = GenWide.CreateQuery(World);
        if (parallel) gen.ScheduleParallel(q, Small); else gen.Run(q);

        var qb = other.World.CreateQuery(GenWide.GetQueryDesc());
        var ha = new HandWideA { Salt = 7 }; qb.ForEach<HandWideA, C0, C3>(ref ha);
        var hb = new HandWideB(); qb.ForEachWithEntity<HandWideB, C1, C4>(ref hb);
        var hc = new HandWideC(); qb.ForEach<HandWideC, C2, C5>(ref hc);
        var hd = new HandWideD(); qb.ForEach<HandWideD, C0, DynamicBuffer<Elem>>(ref hd);

        // expected indices: entity index in query and chunk/row, from the chunk iterator
        var expectIndex = new Dictionary<int, int>();
        var expectChunkRow = new Dictionary<int, int>();
        int k = 0;
        var it = q.GetChunkIterator();
        while (it.MoveNext())
        {
            ChunkView c = it.Current;
            for (int r = 0; r < c.Count; r++)
            {
                expectIndex[c.Entities[r].Index] = k++;
                expectChunkRow[c.Entities[r].Index] = it.ChunkIndexInQuery * 10_000 + r;
            }
        }
        Assert.That(k, Is.EqualTo(3_000));

        for (int i = 0; i < ea.Count; i++)
        {
            Assert.That(World.GetComponent<C0>(ea[i]).V, Is.EqualTo(other.World.GetComponent<C0>(eb[i]).V));
            Assert.That(World.GetComponent<C1>(ea[i]).V, Is.EqualTo(other.World.GetComponent<C1>(eb[i]).V));
            Assert.That(World.GetComponent<C2>(ea[i]).V, Is.EqualTo(other.World.GetComponent<C2>(eb[i]).V));
            Assert.That(World.GetComponent<C5>(ea[i]).A, Is.EqualTo(other.World.GetComponent<C5>(eb[i]).A));
            Assert.That(World.GetComponent<C5>(ea[i]).B, Is.EqualTo(expectIndex[ea[i].Index]));
            Assert.That(World.GetComponent<C5>(ea[i]).C, Is.EqualTo(expectChunkRow[ea[i].Index]));
            DynamicBuffer<Elem> ba = World.GetBuffer<Elem>(ea[i]), bb = other.World.GetBuffer<Elem>(eb[i]);
            Assert.That(ba.Length, Is.EqualTo(bb.Length));
            Assert.That(ba[ba.Length - 1].V, Is.EqualTo(bb[bb.Length - 1].V));
        }
    }

    private static List<Entity> PopulateWide(int n, NativeWorld world)
    {
        var list = new List<Entity>();
        for (int i = 0; i < n; i++)
        {
            Entity e = world.CreateEntity(new C0 { V = i }, new C1 { V = 2 * i }, new C2 { V = 3 * i }, new C3 { V = (short)(i % 100) });
            world.AddComponent(e, new C4 { V = i * 0.5 });
            world.AddComponent(e, new C5 { A = i % 17 });
            world.AddBuffer<Elem>(e).Add(new Elem(-1));
            if (i % 4 == 0) world.AddComponent<TagA>(e);   // a second archetype
            list.Add(e);
        }
        return list;
    }

    private List<Entity> PopulateEnableable(int n, NativeWorld world)
    {
        var list = new List<Entity>();
        for (int i = 0; i < n; i++)
        {
            Entity e = world.CreateEntity(new EnA(i), new Position(i % 7, 0, 0));
            if (i % 2 == 0) world.AddComponent<TagA>(e);
            if (i % 3 == 0) world.AddComponent(e, new Health(1));
            if (i % 5 == 0) world.AddComponent(e, new Counter());
            if (i % 11 == 0) world.AddComponent<TagB>(e);
            if (i % 13 == 0) { world.AddComponent(e, new EnB()); if (i % 2 == 0) world.SetComponentEnabled<EnB>(e, false); }
            // disabled patterns: runs, every other row, and whole stretches
            bool disabled = (i % 64) < 20 || (i > 2_000 && i < 2_600) || (i % 2 == 1 && i > 3_000);
            if (disabled) world.SetComponentEnabled<EnA>(e, false);
            list.Add(e);
        }
        return list;
    }

    private static int[] EnAValues(NativeWorld world, List<Entity> ents)
    {
        var r = new int[ents.Count];
        for (int i = 0; i < r.Length; i++) r[i] = world.GetComponent<EnA>(ents[i]).V;
        return r;
    }

    [Test]
    public void EnabledFilterAndAttributes_MatchForEach([Values(false, true)] bool parallel)
    {
        using var other = new WorldScope();
        var a = PopulateEnableable(4_000, World);
        var b = PopulateEnableable(4_000, other.World);

        var gen = new GenFiltered();
        if (parallel) gen.ScheduleParallel(World, Small); else gen.Run(World);

        var qb = other.World.Query().With<EnA>().With<Position>().With<TagA>().Without<TagB>().Without<EnB>()
            .WithAny<Health>().WithAny<Counter>().Build();
        var hand = new HandFiltered();
        qb.ForEach<HandFiltered, EnA, Position>(ref hand);

        int[] va = EnAValues(World, a), vb = EnAValues(other.World, b);
        Assert.That(va, Is.EqualTo(vb));
        int changed = 0;
        for (int i = 0; i < va.Length; i++) if (va[i] != i) changed++;
        Assert.That(changed, Is.GreaterThan(100).And.LessThan(4_000), "the filter passes some rows and skips others");
    }

    [Test]
    public void WithDisabled_ProcessesDisabledRows([Values(false, true)] bool parallel)
    {
        using var other = new WorldScope();
        var a = PopulateEnableable(4_000, World);
        var b = PopulateEnableable(4_000, other.World);

        var gen = new GenDisabled();
        if (parallel) gen.ScheduleParallel(World, Small); else gen.Run(World);

        var qb = other.World.Query().WithDisabled<EnA>().With<Position>().Build();
        var hand = new HandDisabled();
        qb.ForEach<HandDisabled, EnA, Position>(ref hand);

        Assert.That(EnAValues(World, a), Is.EqualTo(EnAValues(other.World, b)));
        Assert.That(Positions(World, a), Is.EqualTo(Positions(other.World, b)));
        int disabled = 0;
        foreach (Entity e in a) if (!World.IsComponentEnabled<EnA>(e)) { disabled++; Assert.That(World.GetComponent<Position>(e).Y, Is.EqualTo(-1)); }
        Assert.That(disabled, Is.GreaterThan(500));
    }

    [Test]
    public void IgnoreEnabledState_VisitsEveryRow()
    {
        var a = PopulateEnableable(2_000, World);
        var job = new GenIgnoreEnabled();
        job.Run(World);
        long expected = 0;
        for (int i = 0; i < a.Count; i++) expected += i;
        Assert.That(job.Sum, Is.EqualTo(expected));
        Assert.That(GenIgnoreEnabled.GetQueryDesc().Options, Is.EqualTo(QueryOptions.IgnoreEnabledState));
    }

    [Test]
    public void EntityIndexInQuery_IsDenseAndSameInParallel()
    {
        var ents = PopulateEnableable(6_000, World);
        var q = GenIndices.CreateQuery(World);
        int n = q.CalculateEntityCount();
        Assert.That(n, Is.LessThan(6_000));
        int maxIndex = 0;
        foreach (Entity e in ents) maxIndex = Math.Max(maxIndex, e.Index);

        int* serialIdx = stackalloc int[maxIndex + 1];
        int* parallelIdx = stackalloc int[maxIndex + 1];
        int* hits = stackalloc int[n];
        for (int i = 0; i <= maxIndex; i++) serialIdx[i] = parallelIdx[i] = -1;

        new GenIndices { IndexOfEntity = serialIdx, Hits = hits }.Run(q);
        for (int i = 0; i < n; i++) { Assert.That(hits[i], Is.EqualTo(1)); hits[i] = 0; }
        new GenIndices { IndexOfEntity = parallelIdx, Hits = hits }.ScheduleParallel(q, Small);
        for (int i = 0; i < n; i++) Assert.That(hits[i], Is.EqualTo(1));
        for (int i = 0; i <= maxIndex; i++) Assert.That(parallelIdx[i], Is.EqualTo(serialIdx[i]));
    }

    [Test]
    public void ParallelCommandBuffer_WithChunkIndexSortKey()
    {
        var ents = new List<Entity>();
        for (int i = 0; i < 5_000; i++) ents.Add(World.CreateEntity(new Health(i % 4), new Position()));
        var ecb = World.CreateCommandBuffer();
        new GenReap { Writer = ecb.AsParallelWriter() }.ScheduleParallel(World, Small);
        ecb.Playback(ref World);
        ecb.Dispose();
        int alive = 0;
        for (int i = 0; i < ents.Count; i++)
        {
            Assert.That(World.Exists(ents[i]), Is.EqualTo(i % 4 != 0));
            if (World.Exists(ents[i])) alive++;
        }
        Assert.That(alive, Is.EqualTo(3_750));
    }

    [Test]
    public void Run_KeepsFieldChanges_AndDoesNotAllocate()
    {
        for (int i = 0; i < 2_000; i++) World.CreateEntity(new Health(i));
        var q = GenSum.CreateQuery(World);
        var job = new GenSum();
        job.Run(q);
        Assert.That(job.Sum, Is.EqualTo(1999L * 2000 / 2));

        var idx = GenIndices.CreateQuery(World);   // warm the EntityIndexInQuery path too (no rows here)
        var indices = new GenIndices();
        indices.Run(idx);
        indices.Run(idx);   // warm twice, like MemoryAndAllocationTests.Measure
        job.Run(q);
        long before = GC.GetAllocatedBytesForCurrentThread();
        job.Run(q);
        long mid = GC.GetAllocatedBytesForCurrentThread();
        indices.Run(idx);
        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.That((mid - before, after - mid), Is.EqualTo((0L, 0L)));
        Assert.That(job.Sum, Is.EqualTo(3 * (1999L * 2000 / 2)));
    }

    [Test]
    public void NestedJob_ReadOnlyBuffer()
    {
        for (int i = 0; i < 100; i++)
        {
            Entity e = World.CreateEntity(new Position());
            var b = World.AddBuffer<Elem>(e);
            for (int j = 0; j <= i % 10; j++) b.Add(new Elem(j));   // spills past the inline capacity of 4
        }
        var job = new NestedBufferSum();
        job.Run(World);
        long expected = 0;
        for (int i = 0; i < 100; i++) for (int j = 0; j <= i % 10; j++) expected += j;
        Assert.That(job.Sum, Is.EqualTo(expected));
    }

    [Test]
    public void QueryAndSystemDesc_FollowTheSignature()
    {
        QueryDesc d = GenFiltered.GetQueryDesc();
        Assert.That(d.AllCount, Is.EqualTo(3));   // EnA, Position, TagA
        Assert.That(d.NoneCount, Is.EqualTo(2));
        Assert.That(d.AnyCount, Is.EqualTo(2));
        QueryDesc dis = GenDisabled.GetQueryDesc();
        Assert.That(dis.AllCount, Is.EqualTo(1));  // Position; EnA goes to the Disabled list
        Assert.That(dis.DisabledCount, Is.EqualTo(1));
        Assert.That(dis.GetDisabled(0), Is.EqualTo(ComponentType<EnA>.Value.TypeIndex));

        SystemDesc s = GenMove.GetSystemDesc();
        Assert.That(s.WriteCount, Is.EqualTo(1));
        Assert.That(s.GetWrite(0), Is.EqualTo(ComponentType<Position>.Value.TypeIndex));
        Assert.That(s.ReadCount, Is.EqualTo(1));
        Assert.That(s.GetRead(0), Is.EqualTo(ComponentType<Velocity>.Value.TypeIndex));

        SystemDesc w = GenWide.GetSystemDesc();
        Assert.That(w.WriteCount, Is.EqualTo(5));  // C0 C1 C2 C5 and the buffer
        Assert.That(w.ReadCount, Is.EqualTo(2));   // C3 C4

        Assert.That(GenMove.CreateQuery(World).Desc.AllCount, Is.EqualTo(2));
        Assert.That(GenMove.GetSystemDesc().ConflictsWith(SystemDesc.FromQuery(GenMove.GetQueryDesc())), Is.True);
        Assert.That(NestedBufferSum.GetSystemDesc().ConflictsWith(GenSum.GetSystemDesc()), Is.False);
    }

    [Test]
    public void ChangeVersions_OnlyForWrittenColumns()
    {
        Entity e = World.CreateEntity(new Position(), new Velocity(1, 1, 1));
        World.IncrementVersion();
        World.IncrementVersion();
        uint v = World.GlobalVersion;
        new GenMove { Dt = 1 }.Run(World);
        ChunkIterator it = World.Query().With<Position>().With<Velocity>().Build().GetChunkIterator();
        Assert.That(it.MoveNext(), Is.True);
        ChunkView c = it.Current;
        Assert.That(c.GetChangeVersion(ComponentType<Position>.Value), Is.EqualTo(v));
        Assert.That(c.GetChangeVersion(ComponentType<Velocity>.Value), Is.LessThan(v));
        Assert.That(World.GetComponent<Position>(e).X, Is.EqualTo(1));
    }

    [Test]
    public void Prepare_ThenExecuteChunk_ByIndex_LikeAnExternalScheduler()
    {
        var a = Populate(3_000, World);
        var q = GenMove.CreateQuery(World);
        var job = new GenMove { Dt = 2 };
        int chunks = q.UpdateChunkCache();
        Assert.Throws<InvalidOperationException>(() => default(GenMove.ChunkJob).Execute(q.GetChunk(0), 0));
        GenMove.ChunkJob chunkJob = job.Prepare(q);
        Assert.That(chunkJob.Job.Dt, Is.EqualTo(2));
        for (int i = chunks - 1; i >= 0; i--) chunkJob.Execute(q.GetChunk(i), i);
        for (int i = 0; i < a.Count; i++) Assert.That(World.GetComponent<Position>(a[i]).X, Is.EqualTo(i + 2));
    }

    [Test]
    public void Prepare_WithEntityIndexBases()
    {
        PopulateEnableable(1_000, World);
        var q = GenIndices.CreateQuery(World);
        int chunks = q.UpdateChunkCache();
        int n = q.CalculateEntityCount();
        int* bases = stackalloc int[chunks + 1];
        int* idx = stackalloc int[2_000];
        int* hits = stackalloc int[n];
        var job = new GenIndices { IndexOfEntity = idx, Hits = hits };
        GenIndices.ChunkJob chunkJob = job.Prepare(q, bases);
        Assert.That(bases[chunks], Is.EqualTo(n));
        for (int i = 0; i < chunks; i++) chunkJob.Execute(q.GetChunk(i), i);
        for (int i = 0; i < n; i++) Assert.That(hits[i], Is.EqualTo(1));
    }

    [Test]
    public void SystemScheduler_RunsGeneratedJobs()
    {
        var a = Populate(2_000, World);
        using var systems = new SystemScheduler();
        // queries are created before the run (systems that run at the same time only read shared queries)
        systems.Add(new MoveSystem { Query = GenMove.CreateQuery(World) }, GenMove.GetSystemDesc());
        systems.Add(new SumSystem { Query = GenSum.CreateQuery(World) }, GenSum.GetSystemDesc());
        systems.Run(World);
        for (int i = 0; i < a.Count; i++) Assert.That(World.GetComponent<Position>(a[i]).X, Is.EqualTo(i + 1));
    }

    struct MoveSystem : ISystem
    {
        public NativeQuery Query;
        public void Update(ref SystemContext ctx) => new GenMove { Dt = 1 }.ScheduleParallel(Query, ctx.Options);
    }

    struct SumSystem : ISystem
    {
        public NativeQuery Query;
        public void Update(ref SystemContext ctx) => new GenSum().Run(Query);
    }

    /// <summary>A second world for the hand-written comparison, disposed with the test.</summary>
    private sealed class WorldScope : IDisposable
    {
        public NativeWorld World = NativeWorld.Create();
        public void Dispose() => World.Dispose();
    }
}
