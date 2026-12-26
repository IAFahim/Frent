using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Frent.Native.Tests;

/// <summary>
/// The job safety layer (FRENT_SAFETY, Debug builds of Frent.Native). Detection tests are ignored in Release builds,
/// where the layer is compiled away; the no-false-positive tests run in both.
/// </summary>
public unsafe class JobSafetyTests : WorldTest
{
    // ------------------------------------------------------------------ helpers

    private sealed class Flag : IDisposable
    {
        public readonly int* P = (int*)NativeMemory.AllocZeroed(sizeof(int));
        public void Set() => Volatile.Write(ref *P, 1);
        public void Dispose() => NativeMemory.Free(P);
    }

    private static void RequireSafety()
    {
        if (!JobSafety.Enabled) Assert.Ignore("Job safety checks are compiled only into Debug builds (FRENT_SAFETY).");
    }

    private static void WaitFor(int* flag)
    {
        long end = Stopwatch.GetTimestamp() + 10 * Stopwatch.Frequency;
        while (Volatile.Read(ref *flag) == 0 && Stopwatch.GetTimestamp() < end) Thread.SpinWait(50);
    }

    private static InvalidOperationException Inner(Exception e)
    {
        while (e is AggregateException a && a.InnerExceptions.Count > 0) e = a.InnerExceptions[0];
        return e as InvalidOperationException ?? throw new AssertionException("expected an InvalidOperationException, got " + e);
    }

    private static ComponentType P => ComponentType<Position>.Value;
    private static ComponentType V => ComponentType<Velocity>.Value;

    private Entity[] Make(int n)
    {
        var es = new Entity[n];
        for (int i = 0; i < n; i++) es[i] = World.CreateEntity(new Position(i, 0, 0), new Velocity(1, 0, 0));
        return es;
    }

    // ------------------------------------------------------------------ jobs

    /// <summary>Chunk job that waits for a flag (touches no component itself).</summary>
    struct Gate : IChunkJob
    {
        public int* Release;
        public void Execute(in ChunkView chunk, int index)
        {
            if (index == 0) WaitFor(Release);
        }
    }

    /// <summary>Parallel-for job that waits for a flag.</summary>
    struct GateFor : IParallelForJob
    {
        public int* Release;
        public GateFor(int* release) => Release = release;
        public void Execute(int start, int end, int threadIndex) => WaitFor(Release);
    }

    /// <summary>Untracked job writing Position through a lookup.</summary>
    struct LookupWriter : IParallelForJob
    {
        public ComponentLookup<Position> Lookup;
        public Entity Target;
        public int* Release;
        public void Execute(int start, int end, int threadIndex)
        {
            if (Release != null) WaitFor(Release);
            Lookup.SetComponent(Target, new Position(7, 7, 7));
        }
    }

    /// <summary>Untracked job reading Position through a lookup.</summary>
    struct LookupReader : IParallelForJob
    {
        public ComponentLookup<Position> Lookup;
        public Entity Target;
        public int* Release;
        public int* Out;
        public void Execute(int start, int end, int threadIndex)
        {
            if (Release != null) WaitFor(Release);
            if (Lookup.TryGetComponent(Target, out Position p) && Out != null) *Out = (int)p.X;
        }
    }

    /// <summary>Chunk job holding a Velocity lookup (writable or read-only, as created).</summary>
    struct WithVelocityLookup : IChunkJob
    {
        public ComponentLookup<Velocity> Lookup;
        public void Execute(in ChunkView chunk, int index) { }
    }

    /// <summary>Chunk job that writes through a read-only lookup.</summary>
    struct WritesReadOnlyLookup : IChunkJob
    {
        public ComponentLookup<Velocity> Lookup;
        public Entity Target;
        public void Execute(in ChunkView chunk, int index)
        {
            if (index == 0) Lookup.SetComponent(Target, new Velocity(9, 9, 9));
        }
    }

    /// <summary>Chunk job reading a column through the chunk view.</summary>
    struct ReadsColumn : IChunkJob
    {
        public ComponentType Type;
        public void Execute(in ChunkView chunk, int index) => _ = chunk.GetComponentsRaw(Type);
    }

    /// <summary>Chunk job marking a column changed.</summary>
    struct MarksColumn : IChunkJob
    {
        public ComponentType Type;
        public void Execute(in ChunkView chunk, int index) => chunk.MarkChanged(Type, 1);
    }

    /// <summary>Chunk job copying Velocity.X into Position.X.</summary>
    struct CopyVelocity : IChunkJob
    {
        public ComponentType Src, Dst;
        public void Execute(in ChunkView chunk, int index)
        {
            var v = chunk.GetComponents<Velocity>(Src);
            var p = chunk.GetComponents<Position>(Dst);
            for (int i = 0; i < chunk.Count; i++) p[i].X += v[i].X;
            chunk.MarkChanged(Dst, 1);
        }
    }

    /// <summary>Untracked job recording into a command buffer.</summary>
    struct Records : IParallelForJob
    {
        public EntityCommandBuffer.ParallelWriter Writer;
        public Archetype Archetype;
        public int* Release;
        public void Execute(int start, int end, int threadIndex)
        {
            WaitFor(Release);
            for (int i = start; i < end; i++) Writer.CreateEntity(i, Archetype);
        }
    }

    struct AddVelocity : IForEach<Position, Velocity>
    {
        public void Execute(ref Position p, ref Velocity v) => p.X += v.X;
    }

    // ------------------------------------------------------------------ main-thread access while a job runs

    [Test]
    public void MainThreadReadOfATypeAJobWritesThrows()
    {
        RequireSafety();
        var es = Make(10);
        using var f = new Flag();
        JobHandle h = World.Query().With<Position>().Build().Schedule(new Gate { Release = f.P }, ComponentAccess.Write<Position>());
        try
        {
            var e = Assert.Throws<InvalidOperationException>(() => World.GetComponent<Position>(es[0]));
            Assert.That(e!.Message, Does.Contain("Position").And.Contain("Gate"));
            Assert.Throws<InvalidOperationException>(() => World.TryGetComponent<Position>(es[0], out _));
            Assert.Throws<InvalidOperationException>(() => World.SetComponent(es[0], new Position()));
            Assert.DoesNotThrow(() => World.GetComponent<Velocity>(es[0])); // other types stay free
        }
        finally
        {
            f.Set();
            h.Complete();
        }
        Assert.DoesNotThrow(() => World.GetComponent<Position>(es[0]));
    }

    [Test]
    public void MainThreadWriteOfATypeAJobReadsThrows()
    {
        RequireSafety();
        var es = Make(10);
        using var f = new Flag();
        JobHandle h = World.Query().With<Position>().Build().Schedule(new Gate { Release = f.P }, ComponentAccess.Read<Position>());
        try
        {
            Assert.DoesNotThrow(() => World.GetComponent<Position>(es[0])); // reading beside a reader is fine
            var e = Assert.Throws<InvalidOperationException>(() => World.SetComponent(es[0], new Position(1, 2, 3)));
            Assert.That(e!.Message, Does.Contain("cannot write Position"));
            Assert.Throws<InvalidOperationException>(() => World.GetComponentForWrite<Position>(es[0]));
        }
        finally
        {
            f.Set();
            h.Complete();
        }
        Assert.DoesNotThrow(() => World.SetComponent(es[0], new Position(1, 2, 3)));
        Assert.DoesNotThrow(() => World.GetComponentForWrite<Position>(es[0]).X = 4);
    }

    [Test]
    public void AFinishedJobHoldsItsAccessUntilCompleted()
    {
        RequireSafety();
        var es = Make(10);
        JobHandle h = World.Query().With<Position>().Build().Schedule(new ReadsColumn { Type = P }, ComponentAccess.Write<Position>());
        while (!h.IsCompleted) Thread.Yield();
        // finished, but nobody completed it: a race that timing happened to avoid is still reported
        Assert.Throws<InvalidOperationException>(() => World.GetComponent<Position>(es[0]));
        World.CompleteJobs(ComponentAccess.Read<Position>());
        Assert.DoesNotThrow(() => World.GetComponent<Position>(es[0]));
    }

    [Test]
    public void SyncPointsReleaseTheJobsTheyWaitFor()
    {
        RequireSafety();
        var es = Make(10);
        var q = World.Query().With<Position>().Build();

        q.Schedule(new ReadsColumn { Type = P }, ComponentAccess.Write<Position>());
        World.CompleteAllJobs();
        Assert.DoesNotThrow(() => World.GetComponent<Position>(es[0]));

        q.Schedule(new ReadsColumn { Type = P }, ComponentAccess.Write<Position>());
        World.AddComponent<Health>(es[1]); // a structural change waits for the jobs on that archetype
        Assert.DoesNotThrow(() => World.GetComponent<Position>(es[0]));

        q.Schedule(new ReadsColumn { Type = P }, ComponentAccess.Write<Position>());
        World.CompleteJobs(ComponentAccess.Write<Velocity>()); // waits for (and releases) only the jobs that conflict
        Assert.Throws<InvalidOperationException>(() => World.GetComponent<Position>(es[0]));
        World.CompleteJobs(ComponentAccess.Read<Position>());
        Assert.DoesNotThrow(() => World.GetComponent<Position>(es[0]));
    }

    [Test]
    public void CompletingAJobReleasesWhatItDependsOn()
    {
        RequireSafety();
        var es = Make(10);
        var q = World.Query().With<Position>().Build();
        JobHandle a = q.Schedule(new ReadsColumn { Type = P }, ComponentAccess.Write<Position>());
        JobHandle b = q.Schedule(new CopyVelocity { Src = V, Dst = P }, ComponentAccess.Write<Position>().AndRead<Velocity>());
        b.Complete(); // b ran after a (the world ordered it), so a is complete too
        Assert.DoesNotThrow(() => World.SetComponent(es[0], new Position()));
        Assert.That(a.IsCompleted, Is.True);
    }

    [Test]
    public void BlockingRunsCheckScheduledJobs()
    {
        RequireSafety();
        Make(10);
        using var f = new Flag();
        var q = World.Query().With<Position>().With<Velocity>().Build();
        JobHandle h = q.Schedule(new Gate { Release = f.P }, ComponentAccess.Read<Velocity>());
        try
        {
            var job = new AddVelocity();
            var e = Assert.Throws<InvalidOperationException>(() => q.ForEach<AddVelocity, Position, Velocity>(ref job));
            Assert.That(e!.Message, Does.Contain("Velocity"));
            Assert.Throws<InvalidOperationException>(() => q.ScheduleParallelForEach<AddVelocity, Position, Velocity>(default));
            var reader = new ReadsColumn { Type = V };
            Assert.DoesNotThrow(() => q.RunChunks(ref reader)); // RunChunks reads the query's types: fine beside a reader
        }
        finally
        {
            f.Set();
            h.Complete();
        }
    }

    // ------------------------------------------------------------------ scheduling without a dependency

    [Test]
    public void UntrackedJobThenConflictingWorldJobWithoutDependencyThrows()
    {
        RequireSafety();
        var es = Make(10);
        using var f = new Flag();
        var lookup = World.GetComponentLookup<Position>();
        JobHandle u = NativeJobs.Schedule(new LookupWriter { Lookup = lookup, Target = es[0], Release = f.P }, 1);
        try
        {
            var q = World.Query().With<Position>().Build();
            var e = Assert.Throws<InvalidOperationException>(() => q.Schedule(new ReadsColumn { Type = P }, ComponentAccess.Read<Position>()));
            Assert.That(e!.Message, Does.Contain("cannot schedule").And.Contain("ReadsColumn").And.Contain("LookupWriter").And.Contain("dependsOn"));
            // other types are free; with the dependency it is fine
            Assert.DoesNotThrow(() => q.Schedule(new ReadsColumn { Type = V }, ComponentAccess.Read<Velocity>()).Complete());
            f.Set();
            JobHandle ok = q.Schedule(new ReadsColumn { Type = P }, ComponentAccess.Read<Position>(), u);
            ok.Complete();
            Assert.That(World.GetComponent<Position>(es[0]).X, Is.EqualTo(7f));
        }
        finally
        {
            f.Set();
            u.Complete();
        }
    }

    [Test]
    public void TwoUntrackedJobsWritingOneTypeNeedADependency()
    {
        RequireSafety();
        var es = Make(10);
        using var f = new Flag();
        var lookup = World.GetComponentLookup<Position>();
        JobHandle a = NativeJobs.Schedule(new LookupWriter { Lookup = lookup, Target = es[0], Release = f.P }, 1);
        try
        {
            var e = Assert.Throws<InvalidOperationException>(() => NativeJobs.Schedule(new LookupWriter { Lookup = lookup, Target = es[1] }, 1));
            Assert.That(e!.Message, Does.Contain("writes Position"));
            JobHandle b = NativeJobs.Schedule(new LookupWriter { Lookup = lookup, Target = es[1] }, 1, a);
            f.Set();
            b.Complete(); // completes a with it
            Assert.DoesNotThrow(() => World.GetComponent<Position>(es[0]));
        }
        finally
        {
            f.Set();
            a.Complete();
        }
    }

    [Test]
    public void UntrackedJobBlocksSharedComponentChanges()
    {
        RequireSafety();
        var es = Make(10);
        foreach (Entity e in es) World.AddSharedComponent(e, new Team(1));
        using var f = new Flag();
        JobHandle u = NativeJobs.Schedule(new LookupWriter { Lookup = World.GetComponentLookup<Position>(), Target = es[0], Release = f.P }, 1);
        try
        {
            var e1 = Assert.Throws<InvalidOperationException>(() => World.SetSharedComponent(es[1], new Team(2)));
            Assert.That(e1!.Message, Does.Contain("structural change").And.Contain("LookupWriter"));
            var q = World.Query().With<Position>().Build();
            var e2 = Assert.Throws<InvalidOperationException>(() => World.SetSharedComponent(q, new Team(3)));
            Assert.That(e2!.Message, Does.Contain("structural change"));
        }
        finally
        {
            f.Set();
            u.Complete();
        }
        Assert.DoesNotThrow(() => World.SetSharedComponent(es[1], new Team(2)));
    }

    [Test]
    public void UntrackedJobBlocksSaving()
    {
        RequireSafety();
        var es = Make(10);
        using var f = new Flag();
        JobHandle u = NativeJobs.Schedule(new LookupWriter { Lookup = World.GetComponentLookup<Position>(), Target = es[0], Release = f.P }, 1);
        try
        {
            var e = Assert.Throws<InvalidOperationException>(() => WorldSerializer.WriteToArray(World));
            Assert.That(e!.Message, Does.Contain("Position"));
        }
        finally
        {
            f.Set();
            u.Complete();
        }
        Assert.That(WorldSerializer.WriteToArray(World).Length, Is.GreaterThan(0));
    }

    [Test]
    public void UntrackedJobBlocksStructuralChangesAndMainThreadAccess()
    {
        RequireSafety();
        var es = Make(10);
        using var f = new Flag();
        JobHandle u = NativeJobs.Schedule(new LookupWriter { Lookup = World.GetComponentLookup<Position>(), Target = es[0], Release = f.P }, 1);
        try
        {
            var e = Assert.Throws<InvalidOperationException>(() => World.AddComponent<Health>(es[1]));
            Assert.That(e!.Message, Does.Contain("structural change").And.Contain("LookupWriter"));
            Assert.Throws<InvalidOperationException>(() => World.GetComponent<Position>(es[2]));
            Assert.Throws<InvalidOperationException>(() => World.Dispose()); // the world cannot wait for it
        }
        finally
        {
            f.Set();
            u.Complete();
        }
        Assert.DoesNotThrow(() => World.AddComponent<Health>(es[1]));
    }

    [Test]
    public void ReadersOfOneTypeRunSideBySide()
    {
        var es = Make(10);
        using var f = new Flag();
        var ro = World.GetComponentLookup<Position>(readOnly: true);
        JobHandle a = NativeJobs.Schedule(new LookupReader { Lookup = ro, Target = es[3], Release = f.P }, 1);
        JobHandle b = NativeJobs.Schedule(new LookupReader { Lookup = ro, Target = es[4] }, 1);
        JobHandle c = World.Query().With<Position>().Build().Schedule(new ReadsColumn { Type = P }, ComponentAccess.Read<Position>());
        Assert.DoesNotThrow(() => World.GetComponent<Position>(es[0]));
        f.Set();
        JobHandle.CombineDependencies(a, b, c).Complete();
        Assert.DoesNotThrow(() => World.SetComponent(es[0], new Position()));
    }

    [Test]
    public void CorrectDependencyChainsDoNotThrow()
    {
        var es = Make(1000);
        var q = World.Query().With<Position>().With<Velocity>().Build();
        int value = 0;
        for (int frame = 0; frame < 20; frame++)
        {
            var lookup = World.GetComponentLookup<Position>();
            JobHandle a = q.Schedule(new CopyVelocity { Src = V, Dst = P }, ComponentAccess.Write<Position>().AndRead<Velocity>());
            JobHandle b = q.ScheduleForEach<AddVelocity, Position, Velocity>(default);
            JobHandle u = NativeJobs.Schedule(new LookupWriter { Lookup = lookup, Target = es[5] }, 1, b);
            JobHandle r = NativeJobs.Schedule(new LookupReader { Lookup = World.GetComponentLookup<Position>(readOnly: true), Target = es[5], Out = &value }, 1, u);
            JobHandle c = q.Schedule(new ReadsColumn { Type = P }, ComponentAccess.Read<Position>(), JobHandle.CombineDependencies(a, u));
            JobHandle all = JobHandle.CombineDependencies(c, r);
            all.Complete();
            Assert.That(value, Is.EqualTo(7));
            Assert.DoesNotThrow(() => World.SetComponent(es[5], new Position()));
            World.AddComponent<Health>(es[frame]); // structural changes between frames
        }
    }

    // ------------------------------------------------------------------ lookups

    [Test]
    public void WritableLookupMustBeDeclaredAsAWrite()
    {
        RequireSafety();
        Make(10);
        var q = World.Query().With<Position>().Build();
        var e = Assert.Throws<InvalidOperationException>(() =>
            q.Schedule(new WithVelocityLookup { Lookup = World.GetComponentLookup<Velocity>() }, ComponentAccess.Read<Velocity>()));
        Assert.That(e!.Message, Does.Contain("writable lookup of Velocity").And.Contain("WithVelocityLookup"));
        e = Assert.Throws<InvalidOperationException>(() =>
            q.Schedule(new WithVelocityLookup { Lookup = World.GetComponentLookup<Velocity>(readOnly: true) }, ComponentAccess.Write<Position>()));
        Assert.That(e!.Message, Does.Contain("read-only lookup"));
        Assert.DoesNotThrow(() => q.Schedule(new WithVelocityLookup { Lookup = World.GetComponentLookup<Velocity>() }, ComponentAccess.Write<Velocity>()).Complete());
        Assert.DoesNotThrow(() => q.Schedule(new WithVelocityLookup { Lookup = World.GetComponentLookup<Velocity>(readOnly: true) }, ComponentAccess.Read<Velocity>()).Complete());
    }

    [Test]
    public void ReadOnlyLookupsRejectWrites()
    {
        RequireSafety();
        var es = Make(10);
        var ro = World.GetComponentLookup<Velocity>(readOnly: true);
        var e = Assert.Throws<InvalidOperationException>(() => ro.SetComponent(es[0], new Velocity()));
        Assert.That(e!.Message, Does.Contain("read-only"));
        Assert.Throws<InvalidOperationException>(() => ro.SetComponentEnabled(es[0], true));
        Assert.That(ro[es[0]].X, Is.EqualTo(1f)); // the ref indexer of a read-only lookup is a read
    }

    [Test]
    public void ReadOnlyLookupWriteInsideAJobFailsTheJob()
    {
        RequireSafety();
        var es = Make(10);
        JobHandle h = World.Query().With<Position>().Build().Schedule(
            new WritesReadOnlyLookup { Lookup = World.GetComponentLookup<Velocity>(readOnly: true), Target = es[0] }, ComponentAccess.Read<Velocity>());
        var e = Inner(Assert.Throws<AggregateException>(() => h.Complete())!);
        Assert.That(e.Message, Does.Contain("read-only"));
        Assert.That(World.GetComponent<Velocity>(es[0]).X, Is.EqualTo(1f));
    }

    [Test]
    public void ReadOnlyBufferLookupRejectsBufferChanges()
    {
        RequireSafety();
        Entity en = World.CreateEntity();
        World.AddComponent<Elem>(en);
        World.GetBuffer<Elem>(en).Add(new Elem(1));
        var ro = World.GetBufferLookup<Elem>(readOnly: true);
        DynamicBuffer<Elem> b = ro[en];
        Assert.That(b[0].V, Is.EqualTo(1));
        var e = Assert.Throws<InvalidOperationException>(() => b.Add(new Elem(2)));
        Assert.That(e!.Message, Does.Contain("read-only BufferLookup"));
        Assert.Throws<InvalidOperationException>(() => b.Clear());
        Assert.Throws<InvalidOperationException>(() => b.RemoveAt(0));
        Assert.That(ro.TryGetBuffer(en, out var b2), Is.True);
        Assert.Throws<InvalidOperationException>(() => b2.Resize(4));
        var rw = World.GetBufferLookup<Elem>();
        Assert.DoesNotThrow(() => rw[en].Add(new Elem(2)));
        Assert.That(World.GetBuffer<Elem>(en).Length, Is.EqualTo(2));
    }

    [Test]
    public void LookupUsedOutsideAJobChecksScheduledJobs()
    {
        RequireSafety();
        var es = Make(10);
        using var f = new Flag();
        var lookup = World.GetComponentLookup<Position>();
        JobHandle h = World.Query().With<Position>().Build().Schedule(new Gate { Release = f.P }, ComponentAccess.Write<Position>());
        try
        {
            Assert.Throws<InvalidOperationException>(() => lookup.HasComponent(es[0]));
            Assert.Throws<InvalidOperationException>(() => lookup.SetComponent(es[0], new Position()));
            var job = new LookupReader { Lookup = World.GetComponentLookup<Position>(readOnly: true), Target = es[0] };
            Assert.Throws<InvalidOperationException>(() => NativeJobs.ParallelFor(ref job, 1)); // a blocking run reads it now
        }
        finally
        {
            f.Set();
            h.Complete();
        }
        Assert.DoesNotThrow(() => lookup.SetComponent(es[0], new Position()));
    }

    // ------------------------------------------------------------------ undeclared access inside chunk jobs

    [Test]
    public void ChunkJobTouchingUndeclaredTypesFails()
    {
        RequireSafety();
        Make(10);
        var q = World.Query().With<Position>().With<Velocity>().Build();
        JobHandle h = q.Schedule(new ReadsColumn { Type = V }, ComponentAccess.Write<Position>());
        Assert.That(Inner(Assert.Throws<AggregateException>(() => h.Complete())!).Message, Does.Contain("reads a component type"));
        h = q.Schedule(new MarksColumn { Type = V }, ComponentAccess.Read<Velocity>());
        Assert.That(Inner(Assert.Throws<AggregateException>(() => h.Complete())!).Message, Does.Contain("does not declare as written"));
        Assert.DoesNotThrow(() => q.Schedule(new MarksColumn { Type = V }, ComponentAccess.Write<Velocity>()).Complete());
        Assert.DoesNotThrow(() => q.Schedule(new ReadsColumn { Type = V }, ComponentAccess.Everything).Complete());
    }

    // ------------------------------------------------------------------ command buffers

    [Test]
    public void CommandBufferPlaybackWaitsForItsProducers()
    {
        RequireSafety();
        using var f = new Flag();
        var ecb = EntityCommandBuffer.Create(NativeAllocator.Default);
        var arch = World.GetOrCreateArchetype(P);
        JobHandle h = NativeJobs.Schedule(new Records { Writer = ecb.AsParallelWriter(), Archetype = arch, Release = f.P }, 4);
        try
        {
            var e = Assert.Throws<InvalidOperationException>(() => ecb.Playback(ref World));
            Assert.That(e!.Message, Does.Contain("play back").And.Contain("Records"));
            Assert.Throws<InvalidOperationException>(() => ecb.ClearAndRelease());
            Assert.Throws<InvalidOperationException>(() => ecb.Dispose());
        }
        finally
        {
            f.Set();
            h.Complete();
        }
        ecb.Playback(ref World);
        Assert.That(World.Query().With<Position>().Build().CalculateEntityCount(), Is.EqualTo(4));
        ecb.Dispose();
    }

    // ------------------------------------------------------------------ systems

    struct SetsVelocity : ISystem
    {
        public Entity Target;
        public void Update(ref SystemContext ctx) => ctx.World.SetComponent(Target, new Velocity(5, 0, 0));
    }

    struct ReadsHealth : ISystem
    {
        public Entity Target;
        public void Update(ref SystemContext ctx) => _ = ctx.World.GetComponent<Health>(Target);
    }

    struct CreatesEntities : ISystem
    {
        public void Update(ref SystemContext ctx) => ctx.World.CreateEntity(new Health(1));
    }

    struct SchedulesVelocityJob : ISystem
    {
        public NativeQuery Query;
        public void Update(ref SystemContext ctx)
            => Query.Schedule(new MarksColumn { Type = V }, ComponentAccess.Write<Velocity>());
    }

    struct WritesThroughLookup : ISystem
    {
        public NativeQuery Query;
        public void Update(ref SystemContext ctx)
            => Query.Schedule(new WithVelocityLookup { Lookup = ctx.World.GetComponentLookup<Velocity>() }, ComponentAccess.Write<Velocity>());
    }

    struct MovesWithForEach : ISystem
    {
        public NativeQuery Query;
        public void Update(ref SystemContext ctx) => Query.ScheduleParallelForEach<AddVelocity, Position, Velocity>(default, ctx.Options);
    }

    private string? RunSystem<T>(T system, SystemDesc desc) where T : struct, ISystem
    {
        using var s = new SystemScheduler();
        s.Add(system, desc);
        try
        {
            s.Run(World);
            return null;
        }
        catch (AggregateException e)
        {
            return Inner(e).Message;
        }
        finally
        {
            World.CompleteAllJobs();
        }
    }

    [Test]
    public void SystemsTouchingUndeclaredTypesAreReported()
    {
        RequireSafety();
        var es = Make(10);
        World.AddComponent(es[0], new Health(3));
        var q = World.Query().With<Position>().With<Velocity>().Build();

        Assert.That(RunSystem(new SetsVelocity { Target = es[0] }, default(SystemDesc).Read<Velocity>()),
            Does.Contain("SetsVelocity").And.Contain("writes Velocity"));
        Assert.That(RunSystem(new ReadsHealth { Target = es[0] }, default(SystemDesc).Read<Position>()),
            Does.Contain("reads Health"));
        Assert.That(RunSystem(new CreatesEntities(), default(SystemDesc).Write<Health>()),
            Does.Contain("structural"));
        Assert.That(RunSystem(new SchedulesVelocityJob { Query = q }, SystemDesc.FromQuery(q.Desc)),
            Does.Contain("writes Velocity"));
        Assert.That(RunSystem(new WritesThroughLookup { Query = q }, SystemDesc.FromQuery(q.Desc).Write<Velocity>()), Is.Null);
        Assert.That(RunSystem(new MovesWithForEach { Query = q }, default(SystemDesc).Write<Position>()),
            Does.Contain("reads Velocity"));
    }

    [Test]
    public void SystemsMatchingTheirDescRunClean()
    {
        var es = Make(10);
        World.AddComponent(es[0], new Health(3));
        var q = World.Query().With<Position>().With<Velocity>().Build();
        Assert.That(RunSystem(new SetsVelocity { Target = es[0] }, default(SystemDesc).Write<Velocity>()), Is.Null);
        Assert.That(RunSystem(new ReadsHealth { Target = es[0] }, default(SystemDesc).Read<Health>()), Is.Null);
        Assert.That(RunSystem(new CreatesEntities(), default(SystemDesc).Exclusive()), Is.Null);
        Assert.That(RunSystem(new SchedulesVelocityJob { Query = q }, SystemDesc.FromQuery(q.Desc).Write<Velocity>()), Is.Null);
        Assert.That(RunSystem(new MovesWithForEach { Query = q }, SystemDesc.FromQuery(q.Desc).Write<Position>()), Is.Null);
    }
}
