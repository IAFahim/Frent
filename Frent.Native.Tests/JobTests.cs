using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Frent.Native.Tests;

public unsafe class JobTests : WorldTest
{
    // ------------------------------------------------------------------ helpers

    /// <summary>A few native ints for flags shared between the test and its jobs.</summary>
    private sealed class Flags : IDisposable
    {
        public readonly int* P;
        public Flags(int n = 16) => P = (int*)NativeMemory.AllocZeroed((nuint)(n * sizeof(int)));
        public void Dispose() => NativeMemory.Free(P);
    }

    /// <summary>Spins until *flag != 0 or the timeout (ms) passes; returns true when the flag was seen.</summary>
    private static bool SpinUntil(int* flag, int timeoutMs)
    {
        long end = Stopwatch.GetTimestamp() + timeoutMs * Stopwatch.Frequency / 1000;
        while (Volatile.Read(ref *flag) == 0)
        {
            if (Stopwatch.GetTimestamp() > end) return false;
            Thread.SpinWait(50);
        }
        return true;
    }

    private static void SpinFor(int ms)
    {
        long end = Stopwatch.GetTimestamp() + ms * Stopwatch.Frequency / 1000;
        while (Stopwatch.GetTimestamp() < end) Thread.SpinWait(50);
    }

    private static ComponentType P => ComponentType<Position>.Value;
    private static ComponentType V => ComponentType<Velocity>.Value;
    private static ComponentType H => ComponentType<Health>.Value;

    // ------------------------------------------------------------------ jobs

    struct Move : IForEach<Position, Velocity>
    {
        public void Execute(ref Position p, ref Velocity v) { p.X += v.X; p.Y += 1; }
    }

    struct MoveE : IForEachWithEntity<Position>
    {
        public void Execute(Entity e, ref Position p) { p.Z = e.Index; }
    }

    /// <summary>Chunk job: dst.X = src.X * Mul + Add, after an optional delay (to expose missing dependencies).</summary>
    struct Derive : IChunkJob
    {
        public ComponentType Src, Dst;
        public float Mul, Add;
        public int DelayMs;
        public void Execute(in ChunkView chunk, int index)
        {
            if (index == 0 && DelayMs > 0) SpinFor(DelayMs);
            var s = (float*)chunk.GetComponentsRaw(Src);
            var d = (float*)chunk.GetComponentsRaw(Dst);
            int ss = Src.Size / 4, ds = Dst.Size / 4;
            for (int i = 0; i < chunk.Count; i++) d[i * ds] = s[i * ss] * Mul + Add;
        }
    }

    /// <summary>Chunk job that marks Started, then spins until Release (or a timeout), then marks Finished.</summary>
    struct Hold : IChunkJob
    {
        public int* Started, Release, Finished, TimedOut;
        public ComponentLookup<Position> Lookup;
        public Entity Probe;
        public void Execute(in ChunkView chunk, int index)
        {
            if (index != 0) return;
            Volatile.Write(ref *Started, 1);
            long end = Stopwatch.GetTimestamp() + 10 * Stopwatch.Frequency;
            float sink = 0;
            while (Volatile.Read(ref *Release) == 0)
            {
                if (Stopwatch.GetTimestamp() > end) { Volatile.Write(ref *TimedOut, 1); break; }
                // keep reading the entity table while the main thread grows it
                if (Probe != Entity.Null && Lookup.TryGetComponent(Probe, out var p)) sink += p.X;
                Thread.SpinWait(20);
            }
            GC.KeepAlive(sink);
            Volatile.Write(ref *Finished, 1);
        }
    }

    struct Throwing : IChunkJob
    {
        public void Execute(in ChunkView chunk, int index) { if (index == 0) throw new InvalidOperationException("job boom"); }
    }

    struct ThrowingFor : IParallelForJob
    {
        public void Execute(int start, int end, int threadIndex) => throw new ArgumentException("for boom");
    }

    struct AddOne : IParallelForJob
    {
        public int* Data;
        public void Execute(int start, int end, int threadIndex) { for (int i = start; i < end; i++) Data[i]++; }
    }

    struct Sleepy : IParallelForJob
    {
        public int Ms;
        public int* Mark;
        public void Execute(int start, int end, int threadIndex) { SpinFor(Ms); if (Mark != null) Volatile.Write(ref *Mark, 1); }
    }

    struct CompleteOther : IParallelForJob
    {
        public JobHandle Other;
        public int* OtherWasDone;
        public void Execute(int start, int end, int threadIndex)
        {
            Other.Complete();
            *OtherWasDone = Other.IsCompleted ? 1 : 0;
        }
    }

    /// <summary>Set own flag, then wait for the partner's flag (proves two jobs run at the same time).</summary>
    struct Handshake : IChunkJob
    {
        public int* Mine, Theirs, Saw;
        public void Execute(in ChunkView chunk, int index)
        {
            if (index != 0) return;
            Volatile.Write(ref *Mine, 1);
            if (SpinUntil(Theirs, 5000)) Volatile.Write(ref *Saw, 1);
        }
    }

    /// <summary>Sequence checker: a writer expects the counter to equal its order among writers, then bumps it.</summary>
    struct Seq : IParallelForJob
    {
        public int* Counter, Errors;
        public int Expect;
        public bool Write;
        public void Execute(int start, int end, int threadIndex)
        {
            if (Volatile.Read(ref *Counter) != Expect) Interlocked.Increment(ref *Errors);
            Thread.SpinWait(30);
            if (Write) Volatile.Write(ref *Counter, Expect + 1);
        }
    }

    private Entity[] MakeMovers(int n)
    {
        var a = World.GetOrCreateArchetype(P, V);
        var es = new Entity[n];
        fixed (Entity* p = es) World.CreateEntities(a, p, n);
        foreach (var chunk in World.Query().With<Position>().With<Velocity>().Build().GetChunkIterator())
        {
            var v = chunk.GetComponents<Velocity>(V);
            var pos = chunk.GetComponents<Position>(P);
            for (int i = 0; i < chunk.Count; i++) { v[i].X = 2; pos[i].X = chunk.Entities[i].Index; }
        }
        return es;
    }

    // ------------------------------------------------------------------ tests

    [Test]
    public void DefaultAndCombinedEmptyHandlesAreComplete()
    {
        JobHandle h = default;
        Assert.That(h.IsCompleted, Is.True);
        h.Complete();
        Assert.That(JobHandle.CombineDependencies(default(JobHandle), default(JobHandle)).IsCompleted, Is.True);
        Assert.That(JobHandle.CombineDependencies(stackalloc JobHandle[0]).IsCompleted, Is.True);
        Assert.That(World.JobsInFlight, Is.EqualTo(0));
        World.CompleteAllJobs(); // no tracker yet
    }

    [Test]
    public void ScheduleForEachThenCompleteGivesTheResult([Values(10, 100_000)] int n)
    {
        var es = MakeMovers(n);
        var q = World.Query().With<Position>().With<Velocity>().Build();
        JobHandle h = q.ScheduleForEach<Move, Position, Velocity>(default);
        h.Complete();
        Assert.That(h.IsCompleted, Is.True);
        for (int i = 0; i < n; i += 997)
        {
            Assert.That(World.GetComponent<Position>(es[i]).X, Is.EqualTo(es[i].Index + 2f));
            Assert.That(World.GetComponent<Position>(es[i]).Y, Is.EqualTo(1f));
        }
        // with entity, then chunk job, chained by the tracker (both write Position)
        q.ScheduleForEachWithEntity<MoveE, Position>(default);
        JobHandle c = q.Schedule(new Derive { Src = P, Dst = V, Mul = 1, Add = 0 }, ComponentAccess.Read<Position>().AndWrite<Velocity>());
        c.Complete();
        Assert.That(World.JobsInFlight, Is.EqualTo(0));
        for (int i = 0; i < n; i += 997)
        {
            Assert.That(World.GetComponent<Position>(es[i]).Z, Is.EqualTo((float)es[i].Index));
            Assert.That(World.GetComponent<Velocity>(es[i]).X, Is.EqualTo(es[i].Index + 2f));
        }
    }

    [Test]
    public void WriterThenReaderChainsInOrder()
    {
        Platform.RequireThreads();
        // X = Position, Y = Velocity, Z = Rotation (first float)
        var a = World.GetOrCreateArchetype(P, V, ComponentType<Rotation>.Value);
        World.CreateEntities(a, 50_000);
        var q = World.Query().With<Position>().Build();
        var R = ComponentType<Rotation>.Value;
        var opt = new ScheduleOptions { MinItemsPerThread = 1 };
        // A: X = 0*... + 5 (slow); B: Y = X * 2 (reads X); C: Z = Y + 1 (reads Y)
        JobHandle ha = q.Schedule(new Derive { Src = V, Dst = P, Mul = 0, Add = 5, DelayMs = 60 }, ComponentAccess.Write<Position>().AndRead<Velocity>(), default, opt);
        JobHandle hb = q.Schedule(new Derive { Src = P, Dst = V, Mul = 2, Add = 0 }, ComponentAccess.Read<Position>().AndWrite<Velocity>(), default, opt);
        JobHandle hc = q.Schedule(new Derive { Src = V, Dst = R, Mul = 1, Add = 1 }, ComponentAccess.Read<Velocity>().AndWrite<Rotation>(), default, opt);
        Assert.That(ha.IsCompleted && hc.IsCompleted, Is.False, "scheduling must not block");
        hc.Complete();
        Assert.That(ha.IsCompleted && hb.IsCompleted, Is.True);
        foreach (var chunk in q.GetChunkIterator())
        {
            var r = chunk.GetComponents<Rotation>(R);
            for (int i = 0; i < chunk.Count; i++) Assert.That(r[i].X, Is.EqualTo(11f));
        }
    }

    [Test]
    public void SingleThreadedRuntimeRunsJobsAsTheyAreScheduled()
    {
        // What a WebAssembly build without threads (Unity WebGL) does: no worker would ever pick a job up, so a job runs
        // on the scheduling thread as soon as its dependencies are done, and its handle reads complete right away.
        int saved = ThreadSupport.SetStateForTests(2);
        try
        {
            Assert.That(NativeJobs.IsMultithreaded, Is.False);
            var a = World.GetOrCreateArchetype(P, V, ComponentType<Rotation>.Value);
            World.CreateEntities(a, 50_000);
            var q = World.Query().With<Position>().Build();
            var R = ComponentType<Rotation>.Value;
            var opt = new ScheduleOptions { MinItemsPerThread = 1 };
            JobHandle ha = q.Schedule(new Derive { Src = V, Dst = P, Mul = 0, Add = 5 }, ComponentAccess.Write<Position>().AndRead<Velocity>(), default, opt);
            JobHandle hb = q.Schedule(new Derive { Src = P, Dst = V, Mul = 2, Add = 0 }, ComponentAccess.Read<Position>().AndWrite<Velocity>(), default, opt);
            JobHandle hc = q.Schedule(new Derive { Src = V, Dst = R, Mul = 1, Add = 1 }, ComponentAccess.Read<Velocity>().AndWrite<Rotation>(), default, opt);
            Assert.That(ha.IsCompleted && hb.IsCompleted && hc.IsCompleted, Is.True, "a scheduled job waited for a thread");
            using var f = new Flags();
            JobHandle first = NativeJobs.Schedule(new AddOne { Data = f.P }, 16);
            JobHandle second = NativeJobs.Schedule(new AddOne { Data = f.P }, 16, first);
            Assert.That(second.IsCompleted && f.P[0] == 2 && f.P[15] == 2, Is.True, "a chained job waited for a thread");
            hc.Complete();
            foreach (var chunk in q.GetChunkIterator())
            {
                var r = chunk.GetComponents<Rotation>(R);
                for (int i = 0; i < chunk.Count; i++) Assert.That(r[i].X, Is.EqualTo(11f));
            }
            Assert.That(World.JobsInFlight, Is.EqualTo(0));
        }
        finally
        {
            ThreadSupport.SetStateForTests(saved);
        }
    }

    [Test]
    public void ReaderThenWriterWaitsForTheReader()
    {
        var a = World.GetOrCreateArchetype(P, V);
        World.CreateEntities(a, 20_000);
        var q = World.Query().With<Position>().Build();
        // reader copies X into Velocity after a delay; a later writer of X must not run before it
        JobHandle r = q.Schedule(new Derive { Src = P, Dst = V, Mul = 1, Add = 0, DelayMs = 60 }, ComponentAccess.Read<Position>().AndWrite<Velocity>());
        JobHandle w = q.Schedule(new Derive { Src = V, Dst = P, Mul = 0, Add = 9 }, ComponentAccess.Write<Position>().AndRead<Velocity>());
        w.Complete();
        Assert.That(r.IsCompleted, Is.True);
        foreach (var chunk in q.GetChunkIterator())
        {
            var v = chunk.GetComponents<Velocity>(V);
            var p = chunk.GetComponents<Position>(P);
            for (int i = 0; i < chunk.Count; i++) { Assert.That(v[i].X, Is.EqualTo(0f)); Assert.That(p[i].X, Is.EqualTo(9f)); }
        }
    }

    [Test]
    public void JobsOnDisjointTypesRunAtTheSameTime()
    {
        Platform.RequireThreads();
        World.CreateEntities(World.GetOrCreateArchetype(P), 10);
        World.CreateEntities(World.GetOrCreateArchetype(H), 10);
        using var f = new Flags();
        var qa = World.Query().With<Position>().Build();
        var qb = World.Query().With<Health>().Build();
        JobHandle a = qa.Schedule(new Handshake { Mine = f.P, Theirs = f.P + 1, Saw = f.P + 2 }, ComponentAccess.Write<Position>());
        JobHandle b = qb.Schedule(new Handshake { Mine = f.P + 1, Theirs = f.P, Saw = f.P + 3 }, ComponentAccess.Write<Health>());
        JobHandle.CombineDependencies(a, b).Complete();
        Assert.That(f.P[2], Is.EqualTo(1), "job A never saw job B running");
        Assert.That(f.P[3], Is.EqualTo(1), "job B never saw job A running");
    }

    [Test]
    public void StructuralChangeOnUnrelatedArchetypeDoesNotWait()
    {
        Platform.RequireThreads();
        var es = MakeMovers(1000);
        var healthArch = World.GetOrCreateArchetype(H);
        var other = World.CreateEntity(new Health(1));
        using var f = new Flags();
        var q = World.Query().With<Position>().Build();
        JobHandle h = q.Schedule(new Hold { Started = f.P, Release = f.P + 1, Finished = f.P + 2, TimedOut = f.P + 3, Lookup = World.GetComponentLookup<Position>(true), Probe = es[5] },
            ComponentAccess.Write<Position>());
        Assert.That(SpinUntil(f.P, 5000), Is.True, "the job did not start");

        var sw = Stopwatch.StartNew();
        // structural changes on {Health} (and {Health, TagA}); bulk creation grows the entity and chunk tables
        World.AddComponent<TagA>(other);
        World.RemoveComponent<TagA>(other);
        var created = new Entity[50_000];
        fixed (Entity* p = created) World.CreateEntities(healthArch, p, created.Length);
        for (int i = 0; i < 1000; i++) World.DestroyEntity(created[i]);
        for (int i = 0; i < 1000; i++) World.CreateEntity(new Health(i));
        World.DestroyEntity(other);
        World.AddComponent<TagB>(World.Query().With<Health>().Build());
        var ecb = World.CreateCommandBuffer();
        ecb.AddComponent(created[2000], new Velocity(1, 1, 1)); // {Health, TagB} -> {Health, Velocity, TagB}: not Position
        ecb.CreateEntity(healthArch);
        ecb.Playback(ref World);
        ecb.Dispose();
        sw.Stop();

        Assert.That(Volatile.Read(ref f.P[2]), Is.EqualTo(0), "a structural change waited for an unrelated job");
        Assert.That(h.IsCompleted, Is.False);
        Assert.That(World.JobsInFlight, Is.EqualTo(1));
        Volatile.Write(ref f.P[1], 1);
        h.Complete();
        Assert.That(f.P[3], Is.EqualTo(0), "the job timed out");
        Assert.That(sw.ElapsedMilliseconds, Is.LessThan(5000));
        Assert.That(World.GetComponent<Position>(es[5]).X, Is.EqualTo(5f));
    }

    [Test]
    public void StructuralChangeOnTheJobsArchetypeWaits([Values(0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11)] int kind)
    {
        var es = MakeMovers(1000);
        using var f = new Flags();
        var q = World.Query().With<Position>().Build();
        JobHandle h = q.Schedule(new Derive { Src = P, Dst = V, Mul = 1, Add = 0, DelayMs = 50 }, ComponentAccess.Read<Position>().AndWrite<Velocity>());
        switch (kind)
        {
            case 0: World.AddComponent(es[3], new Health(1)); break;
            case 1: World.RemoveComponent<Velocity>(es[3]); break;
            case 2: World.DestroyEntity(es[3]); break;
            case 3: World.CreateEntity(new Position(1, 2, 3), new Velocity()); break;
            case 4: World.AddComponent<TagA>(q); break;
            case 5:
                var ecb = World.CreateCommandBuffer();
                ecb.SetComponent(es[3], new Velocity(7, 7, 7));
                ecb.Playback(ref World);
                ecb.Dispose();
                break;
            case 6: World.AddSharedComponent(es[3], new Team(1)); break;
            case 7: World.AddChunkComponent<ChunkTick>(es[3]); break;
            case 8: World.Instantiate(es[3]); break;
            case 9: World.AddSharedComponent(q, new Team(2)); break;
            case 10: World.AddChunkComponent<ChunkTick>(q); break;
            case 11:
                World.CompleteAllJobs();
                World.AddSharedComponent(es[3], new Team(1));
                h = q.Schedule(new Derive { Src = P, Dst = V, Mul = 1, Add = 0, DelayMs = 50 }, ComponentAccess.Read<Position>().AndWrite<Velocity>());
                World.SetSharedComponent(es[3], new Team(4));
                break;
        }
        Assert.That(h.IsCompleted, Is.True, "structural change did not complete the job first");
        Assert.That(World.GetComponent<Velocity>(es[10]).X, Is.EqualTo(10f));
    }

    [Test]
    public void EmptyAccessJobIsAlwaysCompletedByStructuralChanges()
    {
        World.CreateEntities(World.GetOrCreateArchetype(P), 100);
        using var f = new Flags();
        JobHandle h = World.ScheduleParallelFor(new Sleepy { Ms = 40, Mark = f.P }, 1, ComponentAccess.Everything);
        World.CreateEntity(new Health(3)); // unrelated archetype, but the job touches everything
        Assert.That(h.IsCompleted, Is.True);
        Assert.That(f.P[0], Is.EqualTo(1));
    }

    [Test]
    public void QueryWithoutTypesSyncsEveryStructuralChange()
    {
        World.CreateEntities(World.GetOrCreateArchetype(P), 100);
        var all = World.Query().Build();
        JobHandle h = all.Schedule(new Derive { Src = P, Dst = P, Mul = 1, Add = 0, DelayMs = 40 }, ComponentAccess.Write<Position>());
        World.CreateEntity(new Health(3));
        Assert.That(h.IsCompleted, Is.True);
    }

    [Test]
    public void CommandBufferPlaybackWaitsOnlyForAffectedJobs()
    {
        Platform.RequireThreads();
        MakeMovers(500);
        var healthArch = World.GetOrCreateArchetype(H);
        var hs = new Entity[100];
        fixed (Entity* p = hs) World.CreateEntities(healthArch, p, hs.Length);
        using var f = new Flags();
        var qp = World.Query().With<Position>().Build();
        var qh = World.Query().With<Health>().Build();
        JobHandle slowUnrelated = qp.Schedule(new Hold { Started = f.P, Release = f.P + 1, Finished = f.P + 2, TimedOut = f.P + 3 }, ComponentAccess.Write<Position>());
        JobHandle affected = World.ScheduleParallelFor(new Sleepy { Ms = 40, Mark = f.P + 4 }, 1, ComponentAccess.Write<Health>());
        Assert.That(SpinUntil(f.P, 5000), Is.True);

        var ecb = World.CreateCommandBuffer();
        ecb.AddComponent(hs[1], new TagA());
        ecb.SetComponent(hs[2], new Health(5));
        ecb.DestroyEntity(hs[3]);
        ecb.CreateEntity(healthArch);
        ecb.Playback(ref World);
        ecb.Dispose();

        Assert.That(affected.IsCompleted, Is.True, "playback did not complete the job on Health");
        Assert.That(f.P[4], Is.EqualTo(1));
        Assert.That(slowUnrelated.IsCompleted, Is.False, "playback waited for the job on Position");
        Volatile.Write(ref f.P[1], 1);
        World.CompleteAllJobs();
        Assert.That(slowUnrelated.IsCompleted, Is.True);
        Assert.That(f.P[3], Is.EqualTo(0));
        Assert.That(World.GetComponent<Health>(hs[2]).Value, Is.EqualTo(5));
    }

    [Test]
    public void ExceptionsAreRethrownOnce()
    {
        World.CreateEntities(World.GetOrCreateArchetype(P), 100);
        var q = World.Query().With<Position>().Build();
        JobHandle h = q.Schedule(new Throwing(), ComponentAccess.Write<Position>());
        var ex = Assert.Throws<AggregateException>(() => h.Complete());
        Assert.That(ex!.InnerExceptions.Single(), Is.TypeOf<InvalidOperationException>().With.Message.EqualTo("job boom"));
        Assert.DoesNotThrow(() => h.Complete());
        Assert.That(h.IsCompleted, Is.True);

        // detached parallel-for
        JobHandle d = NativeJobs.Schedule(new ThrowingFor(), 1);
        Assert.That(Assert.Throws<AggregateException>(() => d.Complete())!.InnerExceptions.Single(), Is.TypeOf<ArgumentException>());

        // a dependent absorbs an unobserved error; completing the dependent rethrows it
        JobHandle a = q.Schedule(new Throwing(), ComponentAccess.Write<Position>());
        JobHandle b = q.Schedule(new Derive { Src = P, Dst = P, Mul = 1 }, ComponentAccess.Write<Position>());
        var ex2 = Assert.Throws<AggregateException>(() => b.Complete());
        Assert.That(ex2!.InnerExceptions.Single().Message, Is.EqualTo("job boom"));
        Assert.DoesNotThrow(() => a.Complete());

        // combined handles carry their parts' errors
        JobHandle c1 = NativeJobs.Schedule(new ThrowingFor(), 1);
        JobHandle c2 = NativeJobs.Schedule(new ThrowingFor(), 1);
        var ex3 = Assert.Throws<AggregateException>(() => JobHandle.CombineDependencies(c1, c2).Complete());
        Assert.That(ex3!.InnerExceptions.Count, Is.EqualTo(2));

        // CompleteAllJobs sweeps errors nobody observed
        q.Schedule(new Throwing(), ComponentAccess.Write<Position>());
        Assert.Throws<AggregateException>(() => World.CompleteAllJobs());
        Assert.DoesNotThrow(() => World.CompleteAllJobs());
    }

    [Test]
    public void StaleHandlesReadComplete()
    {
        using var f = new Flags(1024);
        JobHandle first = NativeJobs.Schedule(new AddOne { Data = f.P }, 16);
        first.Complete();
        // churn the record pool so the record is reused
        for (int i = 0; i < 2000; i++)
        {
            JobHandle h = NativeJobs.Schedule(new AddOne { Data = f.P }, 16);
            Assert.That(first.IsCompleted, Is.True);
            h.Complete();
        }
        Assert.That(first.IsCompleted, Is.True);
        first.Complete();
        Assert.That(f.P[0], Is.EqualTo(2001));
        Assert.That(first.ToString(), Does.Contain("complete"));
    }

    [Test]
    public void CompleteFromInsideAnotherJobRunsItInline()
    {
        using var f = new Flags();
        using var data = new Flags(64);
        JobHandle slow = NativeJobs.Schedule(new Sleepy { Ms = 30 }, 1);
        JobHandle target = NativeJobs.Schedule(new AddOne { Data = data.P }, 64, slow);
        JobHandle outer = NativeJobs.Schedule(new CompleteOther { Other = target, OtherWasDone = f.P }, 1);
        outer.Complete();
        Assert.That(f.P[0], Is.EqualTo(1));
        Assert.That(target.IsCompleted && slow.IsCompleted, Is.True);
        for (int i = 0; i < 64; i++) Assert.That(data.P[i], Is.EqualTo(1));

        // Complete on the main thread runs an unstarted job inline (dependency still running elsewhere -> waits)
        JobHandle chainA = NativeJobs.Schedule(new Sleepy { Ms = 20 }, 1);
        JobHandle chainB = NativeJobs.Schedule(new AddOne { Data = data.P }, 64, chainA);
        chainB.Complete();
        Assert.That(data.P[63], Is.EqualTo(2));
    }

    [Test]
    public void CompleteJobsCompletesOnlyConflictingJobs()
    {
        Platform.RequireThreads();
        World.CreateEntities(World.GetOrCreateArchetype(P), 100);
        World.CreateEntities(World.GetOrCreateArchetype(H), 100);
        using var f = new Flags();
        var qp = World.Query().With<Position>().Build();
        JobHandle unrelated = qp.Schedule(new Hold { Started = f.P, Release = f.P + 1, Finished = f.P + 2, TimedOut = f.P + 3 }, ComponentAccess.Write<Position>());
        JobHandle writer = World.ScheduleParallelFor(new Sleepy { Ms = 30 }, 1, ComponentAccess.Write<Health>());
        World.CompleteJobs(ComponentAccess.Read<Health>());
        Assert.That(writer.IsCompleted, Is.True);
        Assert.That(unrelated.IsCompleted, Is.False);
        JobHandle reader = World.ScheduleParallelFor(new Sleepy { Ms = 30 }, 1, ComponentAccess.Read<Health>());
        World.CompleteJobs(ComponentAccess.Read<Health>()); // readers do not conflict with reads
        World.CompleteJobs(ComponentAccess.Write<Health>());
        Assert.That(reader.IsCompleted, Is.True);
        Assert.That(unrelated.IsCompleted, Is.False);
        Volatile.Write(ref f.P[1], 1);
        World.CompleteAllJobs();
        Assert.That(unrelated.IsCompleted, Is.True);
    }

    [Test]
    public void ComponentAccessSetsBehaveLikeSystemDescs()
    {
        var a = ComponentAccess.Read<Position>().AndRead<Velocity>().AndWrite<Velocity>();
        Assert.That(a.ReadCount, Is.EqualTo(1));
        Assert.That(a.WriteCount, Is.EqualTo(1));
        Assert.That(a.Writes(V) && a.Reads(P), Is.True);
        Assert.That(a.AndRead<Velocity>().ReadCount, Is.EqualTo(1), "a read of a written type stays a write");
        var b = ComponentAccess.Read<Velocity>();
        Assert.That(a.ConflictsWith(b), Is.True);
        Assert.That(ComponentAccess.Read<Position>().ConflictsWith(ComponentAccess.Read<Position>()), Is.False);
        Assert.That(ComponentAccess.Everything.ConflictsWith(b), Is.True);
        var u = ComponentAccess.Read<Position>() | ComponentAccess.Write<Position>() | ComponentAccess.Read<Health>();
        Assert.That(u.WriteCount, Is.EqualTo(1));
        Assert.That(u.ReadCount, Is.EqualTo(1));
        var fq = ComponentAccess.FromQuery(World.Query().With<Position>().WithAny<Health>().WithAny<Velocity>().Without<TagA>().Desc);
        Assert.That(fq.ReadCount, Is.EqualTo(3));
        var fs = ComponentAccess.FromSystem(SystemDesc.FromQuery(World.Query().With<Position>().Desc).Write<Velocity>());
        Assert.That(fs.ReadCount == 1 && fs.WriteCount == 1, Is.True);
        Assert.That(ComponentAccess.FromSystem(default(SystemDesc).Exclusive()).IsEverything, Is.True);
        Assert.That(a.Equals(ComponentAccess.Write<Velocity>().AndRead<Position>()), Is.True);
    }

    [Test]
    public void ManyJobsStress()
    {
        const int Types = 6, Jobs = 3000;
        using var counters = new Flags(Types);
        using var errors = new Flags(1);
        var types = new[] { P, V, H, ComponentType<Counter>.Value, ComponentType<Rotation>.Value, ComponentType<C0>.Value };
        var rng = new Random(1234);
        var expected = new int[Types];
        var handles = new List<JobHandle>();
        for (int j = 0; j < Jobs; j++)
        {
            int t = rng.Next(Types);
            bool write = rng.Next(3) == 0;
            var access = write ? ComponentAccess.Write(types[t]) : ComponentAccess.Read(types[t]);
            if (rng.Next(5) == 0) access = access.AndRead(types[(t + 1) % Types]);
            JobHandle extra = handles.Count > 0 && rng.Next(4) == 0 ? handles[rng.Next(handles.Count)] : default;
            var job = new Seq { Counter = counters.P + t, Errors = errors.P, Expect = expected[t], Write = write };
            handles.Add(World.ScheduleParallelFor(job, 1, access, extra));
            if (write) expected[t]++;
            if (rng.Next(200) == 0) handles[rng.Next(handles.Count)].Complete();
            if (rng.Next(500) == 0) World.CreateEntity(new Health(j)); // structural change while jobs run
        }
        JobHandle all = JobHandle.CombineDependencies(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(handles));
        all.Complete();
        Assert.That(errors.P[0], Is.EqualTo(0), "a job saw a counter out of order");
        for (int t = 0; t < Types; t++) Assert.That(counters.P[t], Is.EqualTo(expected[t]));
        foreach (var h in handles) Assert.That(h.IsCompleted, Is.True);
        World.CompleteAllJobs();
        Assert.That(World.JobsInFlight, Is.EqualTo(0));
    }

    [Test]
    public void SchedulingFromSeveralThreadsKeepsPerTypeOrder()
    {
        Platform.RequireThreads();
        const int Threads = 4, PerThread = 400;
        using var counters = new Flags(Threads);
        using var errors = new Flags(1);
        var types = new[] { P, V, H, ComponentType<Counter>.Value };
        var world = World;
        var threads = new Thread[Threads];
        for (int t = 0; t < Threads; t++)
        {
            int ti = t;
            threads[t] = new Thread(() =>
            {
                for (int j = 0; j < PerThread; j++)
                {
                    var job = new Seq { Counter = counters.P + ti, Errors = errors.P, Expect = j, Write = true };
                    // every thread also reads the shared type 0 sometimes (readers never conflict with readers)
                    var access = ComponentAccess.Write(types[ti]);
                    if (ti != 0 && j % 7 == 0) access = access.AndRead(types[0]);
                    world.ScheduleParallelFor(job, 1, access);
                }
            });
        }
        foreach (var th in threads) th.Start();
        foreach (var th in threads) th.Join();
        World.CompleteAllJobs();
        Assert.That(errors.P[0], Is.EqualTo(0));
        for (int t = 0; t < Threads; t++) Assert.That(counters.P[t], Is.EqualTo(PerThread));
    }

    [Test]
    public void DisposeWithRunningJobsIsSafe()
    {
        var w = NativeWorld.Create();
        try
        {
            var a = w.GetOrCreateArchetype(P, V);
            w.CreateEntities(a, 100_000);
            var q = w.Query().With<Position>().Build();
            using var f = new Flags();
            JobHandle h1 = q.Schedule(new Derive { Src = V, Dst = P, Mul = 1, Add = 3, DelayMs = 40 }, ComponentAccess.Write<Position>().AndRead<Velocity>());
            JobHandle h2 = q.ScheduleForEach<Move, Position, Velocity>(default);
            JobHandle h3 = w.ScheduleParallelFor(new Throwing2(), 1, ComponentAccess.Write<Health>());
            w.Dispose(); // completes the jobs (and drops the unobserved error) before freeing anything
            Assert.That(h1.IsCompleted && h2.IsCompleted && h3.IsCompleted, Is.True);
            Assert.DoesNotThrow(() => h3.Complete());
        }
        finally
        {
            if (w.IsCreated) w.Dispose();
        }
    }

    struct Throwing2 : IParallelForJob
    {
        public void Execute(int start, int end, int threadIndex) => throw new InvalidOperationException("dropped");
    }

    [Test]
    public void SnapshotSurvivesChunkCacheRebuild()
    {
        var es = MakeMovers(20_000);
        var q = World.Query().With<Position>().Build();
        JobHandle h = q.Schedule(new Derive { Src = V, Dst = P, Mul = 0, Add = 4, DelayMs = 30 }, ComponentAccess.Write<Position>().AndRead<Velocity>());
        // a structural change on another archetype plus cache rebuilds reallocate the query's flat chunk list
        for (int i = 0; i < 3000; i++) World.CreateEntity(new Health(i));
        var q2 = World.Query().With<Position>().Without<TagC>().Build();
        q.UpdateChunkCache();
        q2.UpdateChunkCache();
        h.Complete();
        Assert.That(World.GetComponent<Position>(es[19_999]).X, Is.EqualTo(4f));
    }

    [Test]
    public void ScheduleCostsNoAllocationsAfterWarmUp()
    {
        MakeMovers(30_000);
        var q = World.Query().With<Position>().With<Velocity>().Build();
        using var data = new Flags(256);
        var access = ComponentAccess.Read<Position>().AndWrite<Velocity>();
        Action body = () =>
        {
            for (int i = 0; i < 20; i++)
            {
                JobHandle a = q.ScheduleForEach<Move, Position, Velocity>(default);
                JobHandle b = q.Schedule(new Derive { Src = P, Dst = V, Mul = 1 }, access);
                JobHandle c = NativeJobs.Schedule(new AddOne { Data = data.P }, 256, b);
                JobHandle d = World.ScheduleParallelFor(new AddOne { Data = data.P + 1 }, 64, ComponentAccess.Write<Health>());
                JobHandle.CombineDependencies(a, c, d).Complete();
                World.CreateEntity(new Health(i)); // structural sync path
            }
            World.CompleteAllJobs();
        };
        body();
        body();
        // warm the blocking wait (the first Monitor wait of a thread allocates its waiter once)
        JobHandle running = NativeJobs.Schedule(new Sleepy { Ms = 20 }, 1);
        Thread.Sleep(5);
        running.Complete();
        body();
        long before = GC.GetAllocatedBytesForCurrentThread();
        body();
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        // compare before calling into NUnit: with the assert's arguments in the same expression the Release JIT has been
        // seen to charge 24 bytes of its own to the measured window
        if (bytes != 0) Assert.Fail("Schedule/Complete allocated on the calling thread: " + bytes + " bytes");
    }
}
