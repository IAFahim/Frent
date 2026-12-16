using System.Text;

namespace Frent.Native.Tests;

public unsafe class SystemTests : WorldTest
{
    /// <summary>Shared native log: per system, the tick when it started and ended (from one atomic clock).</summary>
    sealed class Log : IDisposable
    {
        public readonly int* Data; // [0] = clock, then start/end pairs
        public readonly int Count;
        public Log(int count)
        {
            Count = count;
            Data = (int*)System.Runtime.InteropServices.NativeMemory.AllocZeroed((nuint)((1 + 2 * count) * sizeof(int)));
        }
        public int Start(int i) => Data[1 + 2 * i];
        public int End(int i) => Data[2 + 2 * i];
        public void Dispose() => System.Runtime.InteropServices.NativeMemory.Free(Data);
    }

    struct Logged : ISystem
    {
        public int* Log;
        public int Runs;
        public int SpinMicros;
        public void Update(ref SystemContext ctx)
        {
            Assert.That(ctx.Dependency.IsCompleted, Is.True, "dependencies finished before the system starts");
            int i = ctx.System.Index;
            Log[1 + 2 * i] = Interlocked.Increment(ref Log[0]);
            if (SpinMicros > 0)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                while (sw.Elapsed.TotalMilliseconds * 1000 < SpinMicros) Thread.SpinWait(20);
            }
            Log[2 + 2 * i] = Interlocked.Increment(ref Log[0]);
            Runs++;
        }
    }

    /// <summary>Two of these meet: each waits until the other has started (or gives up after 5 s).</summary>
    struct Rendezvous : ISystem
    {
        public int* Started;
        public int* Met;
        public void Update(ref SystemContext ctx)
        {
            Interlocked.Increment(ref *Started);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (Volatile.Read(ref *Started) < 2 && sw.ElapsedMilliseconds < 5000) Thread.Yield();
            if (Volatile.Read(ref *Started) >= 2) Interlocked.Increment(ref *Met);
        }
    }

    struct Throws : ISystem
    {
        public void Update(ref SystemContext ctx) => throw new InvalidOperationException("boom");
    }

    static SystemDesc D() => default;

    [Test]
    public void ConflictsBecomeEdgesInRegistrationOrder()
    {
        using var s = new SystemScheduler();
        using var log = new Log(5);
        var a = s.Add(new Logged { Log = log.Data }, D().Write<Position>());                 // 0
        var b = s.Add(new Logged { Log = log.Data }, D().Read<Position>());                  // 1 after a
        var c = s.Add(new Logged { Log = log.Data }, D().Write<Velocity>());                 // 2 independent
        var d = s.Add(new Logged { Log = log.Data }, D().Read<Position>().Write<Velocity>()); // 3 after a, c (b only reads)
        var e = s.Add(new Logged { Log = log.Data }, D().Read<Position>().Read<Velocity>());  // 4 after d (a via d)

        Assert.That(s.GetDependencies(a), Is.Empty);
        Assert.That(s.GetDependencies(b), Is.EqualTo(new[] { a }));
        Assert.That(s.GetDependencies(c), Is.Empty);
        Assert.That(s.GetDependencies(d), Is.EqualTo(new[] { a, c }));
        Assert.That(s.GetDependencies(e), Is.EqualTo(new[] { d }), "transitive edge to a and c reduced away");
        Assert.That(s.LevelCount, Is.EqualTo(3));
        Assert.That(s.GetSystemsOnLevel(0), Is.EqualTo(new[] { a, c }));
        Assert.That(s.GetSystemsOnLevel(1), Is.EqualTo(new[] { b, d }));
        Assert.That(s.GetSystemsOnLevel(2), Is.EqualTo(new[] { e }));

        foreach (int threads in new[] { 1, 2, 4 })
            for (int round = 0; round < 20; round++)
            {
                s.Run(World, ScheduleOptions.Threads(threads));
                Assert.That(log.Start(1), Is.GreaterThan(log.End(0)), "reader after writer");
                Assert.That(log.Start(3), Is.GreaterThan(log.End(0)));
                Assert.That(log.Start(3), Is.GreaterThan(log.End(2)));
                Assert.That(log.Start(4), Is.GreaterThan(log.End(3)));
            }
        Assert.That(s.Get<Logged>(a).Runs, Is.EqualTo(60), "system state persists between runs");
    }

    [Test]
    public void ReadersDoNotConflictAndWritersOfOneTypeChain()
    {
        using var s = new SystemScheduler();
        using var log = new Log(4);
        var r1 = s.Add(new Logged { Log = log.Data }, D().Read<Position>());
        var r2 = s.Add(new Logged { Log = log.Data }, D().Read<Position>());
        var w1 = s.Add(new Logged { Log = log.Data }, D().Write<Health>());
        var w2 = s.Add(new Logged { Log = log.Data }, D().Write<Health>());
        Assert.That(s.GetDependencies(r2), Is.Empty);
        Assert.That(s.GetDependencies(w1), Is.Empty);
        Assert.That(s.GetDependencies(w2), Is.EqualTo(new[] { w1 }));
        Assert.That(s.GetLevel(r1), Is.EqualTo(0));
        Assert.That(s.GetLevel(w2), Is.EqualTo(1));
    }

    [Test]
    public void ExclusiveAndAfterAddEdges()
    {
        using var s = new SystemScheduler();
        using var log = new Log(5);
        var a = s.Add(new Logged { Log = log.Data }, D().Write<Position>());
        var b = s.Add(new Logged { Log = log.Data }, D().Write<Velocity>());
        var x = s.Add(new Logged { Log = log.Data }, D().Exclusive());
        var c = s.Add(new Logged { Log = log.Data }, D().Write<Health>());
        var f = s.Add(new Logged { Log = log.Data }, D().Write<Counter>().After(c));
        Assert.That(s.GetDependencies(x), Is.EqualTo(new[] { a, b }));
        Assert.That(s.GetDependencies(c), Is.EqualTo(new[] { x }));
        Assert.That(s.GetDependencies(f), Is.EqualTo(new[] { c }), "x is reached through c");
        s.Run(World, ScheduleOptions.Threads(4));
        Assert.That(log.Start(2), Is.GreaterThan(Math.Max(log.End(0), log.End(1))));
        Assert.That(log.Start(3), Is.GreaterThan(log.End(2)));
        Assert.That(log.Start(4), Is.GreaterThan(log.End(3)));
    }

    [Test]
    public void AfterMustNameEarlierSystem()
    {
        using var s = new SystemScheduler();
        using var log = new Log(1);
        Assert.Throws<ArgumentException>(() => s.Add(new Logged { Log = log.Data }, D().After(new SystemId())));
    }

    [Test]
    public void NonConflictingSystemsRunAtTheSameTime()
    {
        Platform.RequireThreads();
        using var s = new SystemScheduler();
        int* state = stackalloc int[2];
        state[0] = state[1] = 0;
        s.Add(new Rendezvous { Started = state, Met = state + 1 }, D().Write<Position>());
        s.Add(new Rendezvous { Started = state, Met = state + 1 }, D().Write<Velocity>());
        s.Run(World, ScheduleOptions.Threads(2));
        Assert.That(state[1], Is.EqualTo(2), "both systems saw the other one running");
    }

    [Test]
    public void OneThreadRunsEverythingInline()
    {
        using var s = new SystemScheduler();
        using var log = new Log(3);
        for (int i = 0; i < 3; i++) s.Add(new Logged { Log = log.Data }, D().Read<Position>());
        s.Run(World, ScheduleOptions.Threads(1));
        // registration order on a single thread
        Assert.That(log.End(0), Is.LessThan(log.Start(1)));
        Assert.That(log.End(1), Is.LessThan(log.Start(2)));
    }

    [Test]
    public void HandlesTrackCompletion()
    {
        using var s = new SystemScheduler();
        using var log = new Log(3);
        var a = s.Add(new Logged { Log = log.Data, SpinMicros = 2000 }, D().Write<Position>());
        var b = s.Add(new Logged { Log = log.Data }, D().Read<Position>());
        s.Add(new Logged { Log = log.Data }, D().Write<Velocity>());

        DependencyHandle all = s.Schedule(World, ScheduleOptions.Threads(4));
        Assert.That(default(DependencyHandle).IsCompleted, Is.True);
        Assert.Throws<InvalidOperationException>(() => s.Run(World));
        s.GetHandle(b).Complete();
        Assert.That(s.GetHandle(a).IsCompleted, Is.True);
        all.Complete();
        Assert.That(all.Count, Is.EqualTo(3));
        s.Complete();
        Assert.That(s.GetHandleForAll().IsCompleted, Is.True);

        // a new run makes the old generation's handle stale only for handles taken during it
        s.Run(World);
        Assert.That(s.GetHandleForAll().IsCompleted, Is.True);
    }

    [Test]
    public void ExceptionStopsDependentsAndSchedulerStaysUsable()
    {
        using var s = new SystemScheduler();
        using var log = new Log(3);
        s.Add(new Logged { Log = log.Data }, D().Write<Position>());
        s.Add(new Throws(), D().Write<Position>());
        var after = s.Add(new Logged { Log = log.Data }, D().Write<Position>());
        foreach (int threads in new[] { 1, 4 })
        {
            int before = s.Get<Logged>(after).Runs;
            var ex = Assert.Throws<AggregateException>(() => s.Run(World, ScheduleOptions.Threads(threads)));
            Assert.That(ex!.InnerException, Is.TypeOf<InvalidOperationException>());
            Assert.That(s.Get<Logged>(after).Runs, Is.EqualTo(before), "dependent of the failed system did not run");
        }
        // with Schedule, the handles of a failed run still complete (no hang); Complete rethrows
        DependencyHandle all = s.Schedule(World, ScheduleOptions.Threads(2));
        all.Complete();
        Assert.Throws<AggregateException>(() => s.Complete());
        Assert.Throws<AggregateException>(() => s.Run(World, ScheduleOptions.Threads(2)), "usable again after a failed run");
    }

    // ---- command buffers and determinism -------------------------------------------------------------------------

    struct Integrate : IForEach<Position, Velocity>
    {
        public void Execute(ref Position p, ref Velocity v) { p.X += v.X; p.Y += v.Y; }
    }

    struct MoveSystem : ISystem
    {
        public NativeQuery Query;
        public void Update(ref SystemContext ctx) => Query.ScheduleParallelForEach<Integrate, Position, Velocity>(default, ctx.Options);
    }

    struct Damage : IForEachWithEntity<Position, Health>
    {
        public void Execute(Entity e, ref Position p, ref Health h) => h.Value -= (int)Math.Abs(p.X) % 7;
    }

    struct DamageSystem : ISystem
    {
        public NativeQuery Query;
        public void Update(ref SystemContext ctx) => Query.ScheduleParallelForEachWithEntity<Damage, Position, Health>(default, ctx.Options);
    }

    /// <summary>Records structural changes for entities with low health, from parallel chunk jobs (sort key = entity).</summary>
    struct Reap : IChunkJob
    {
        public EntityCommandBuffer.ParallelWriter Writer;
        public ComponentType HealthType;
        public Archetype Spawn;
        public void Execute(in ChunkView chunk, int index)
        {
            var h = chunk.GetComponents<Health>(HealthType);
            for (int i = 0; i < chunk.Count; i++)
            {
                Entity e = chunk.Entities[i];
                if (h[i].Value < 0) Writer.DestroyEntity(e.Index, e);
                else if (h[i].Value < 40)
                {
                    Writer.AddComponent(e.Index, e, new Counter { Visits = h[i].Value });
                    Entity spawned = Writer.CreateEntity(e.Index, Spawn);
                    Writer.AddComponent(e.Index, spawned, new Health(1000 + e.Index));
                }
            }
        }
    }

    struct ReapSystem : ISystem
    {
        public NativeQuery Query;
        public Archetype Spawn;
        public void Update(ref SystemContext ctx)
            => Query.ScheduleParallel(new Reap { Writer = ctx.CommandBuffer.AsParallelWriter(), HealthType = ComponentType<Health>.Value, Spawn = Spawn }, ctx.Options);
    }

    struct Bump : IForEach<Counter>
    {
        public void Execute(ref Counter c) => c.Visits += 1;
    }

    struct BumpSystem : ISystem
    {
        public NativeQuery Query;
        public void Update(ref SystemContext ctx) => Query.ScheduleParallelForEach<Bump, Counter>(default, ctx.Options);
    }

    /// <summary>Sets Health on one entity from its command buffer; two of these show playback in system order.</summary>
    struct SetHealthLater : ISystem
    {
        public Entity Target;
        public int Value;
        public void Update(ref SystemContext ctx) => ctx.CommandBuffer.SetComponent(Target, new Health(Value));
    }

    [Test]
    public void CommandBuffersPlayBackInSystemOrder()
    {
        Entity e = World.CreateEntity(new Health(0));
        using var s = new SystemScheduler();
        s.Add(new SetHealthLater { Target = e, Value = 1 }, D().Read<Position>());
        s.Add(new SetHealthLater { Target = e, Value = 2 }, D().Read<Position>());
        s.Add(new SetHealthLater { Target = e, Value = 3 }, D().Read<Velocity>());
        for (int i = 0; i < 10; i++)
        {
            World.GetComponent<Health>(e).Value = 0;
            s.Run(World, ScheduleOptions.Threads(4));
            Assert.That(World.GetComponent<Health>(e).Value, Is.EqualTo(3));
        }
    }

    static string RunSimulation(int threads, bool serial)
    {
        var w = NativeWorld.Create();
        try
        {
            var rng = new Random(42);
            for (int i = 0; i < 30_000; i++)
            {
                var p = new Position(rng.Next(-100, 100), rng.Next(-100, 100), 0);
                var v = new Velocity(rng.Next(-3, 4), rng.Next(-3, 4), 0);
                if (i % 3 == 0) w.CreateEntity(p, v, new Health(rng.Next(0, 300)));
                else if (i % 3 == 1) w.CreateEntity(p, new Health(rng.Next(0, 300)));
                else w.CreateEntity(p, v);
            }
            var move = w.Query().With<Position>().With<Velocity>().Build();
            var damage = w.Query().With<Position>().With<Health>().Build();
            var reap = w.Query().With<Health>().Build();
            var bump = w.Query().With<Counter>().Build();

            using var s = new SystemScheduler();
            SystemDesc Desc(SystemDesc d) => serial ? d.Exclusive() : d;
            s.Add(new MoveSystem { Query = move }, Desc(SystemDesc.FromQuery(move.Desc).Write<Position>()));
            s.Add(new DamageSystem { Query = damage }, Desc(SystemDesc.FromQuery(damage.Desc).Write<Health>()));
            s.Add(new ReapSystem { Query = reap, Spawn = w.GetOrCreateArchetype(ComponentType<Health>.Value) }, Desc(SystemDesc.FromQuery(reap.Desc)));
            s.Add(new BumpSystem { Query = bump }, Desc(SystemDesc.FromQuery(bump.Desc).Write<Counter>()));
            if (!serial)
            {
                Assert.That(s.GetDependencies(new SystemId()), Is.Empty);
                Assert.That(s.LevelCount, Is.EqualTo(3), "move -> damage -> reap; bump runs beside move");
            }
            for (int frame = 0; frame < 8; frame++) s.Run(w, ScheduleOptions.Threads(threads));

            var sb = new StringBuilder();
            foreach (var chunk in w.Query().Build().GetChunkIterator())
                for (int i = 0; i < chunk.Count; i++)
                {
                    Entity e = chunk.Entities[i];
                    sb.Append(e).Append(':');
                    if (w.TryGetComponent<Position>(e, out var p)) sb.Append(" p").Append(p.X).Append(',').Append(p.Y);
                    if (w.TryGetComponent<Health>(e, out var h)) sb.Append(" h").Append(h.Value);
                    if (w.TryGetComponent<Counter>(e, out var c)) sb.Append(" c").Append(c.Visits);
                    sb.Append('\n');
                }
            return sb.ToString();
        }
        finally
        {
            w.Dispose();
        }
    }

    [Test]
    public void ParallelSystemsMatchSerialExecution()
    {
        string reference = RunSimulation(1, serial: true);
        Assert.That(reference, Does.Contain(" c"), "the simulation reaches the command-buffer paths");
        foreach (int threads in new[] { 1, 2, 4, 3, 4 })
            Assert.That(RunSimulation(threads, serial: false), Is.EqualTo(reference), $"threads={threads}");
    }

    [Test]
    public void SystemDescConflictRules()
    {
        var reader = D().Read<Position>();
        var writer = D().Write<Position>();
        var other = D().Write<Velocity>().Read<Health>();
        Assert.That(reader.ConflictsWith(reader), Is.False);
        Assert.That(reader.ConflictsWith(writer), Is.True);
        Assert.That(writer.ConflictsWith(reader), Is.True);
        Assert.That(writer.ConflictsWith(writer), Is.True);
        Assert.That(other.ConflictsWith(writer), Is.False);
        Assert.That(D().Exclusive().ConflictsWith(D()), Is.True);
        var upgraded = D().Read<Position>().Write<Position>();
        Assert.That(upgraded.ReadCount, Is.EqualTo(0));
        Assert.That(upgraded.WriteCount, Is.EqualTo(1));
        var stays = D().Write<Position>().Read<Position>();
        Assert.That(stays.ReadCount, Is.EqualTo(0));
        Assert.That(stays.WriteCount, Is.EqualTo(1));
    }

    struct OnThread : ISystem
    {
        public int* Log; public int* Threads;
        public void Update(ref SystemContext ctx)
        {
            int i = ctx.System.Index;
            Log[1 + 2 * i] = Interlocked.Increment(ref Log[0]);
            Threads[i] = Environment.CurrentManagedThreadId;
        }
    }

    struct ThrowsOnce : ISystem
    {
        public int* Armed;
        public void Update(ref SystemContext ctx)
        {
            if (*Armed != 0) { *Armed = 0; throw new InvalidOperationException("once"); }
        }
    }

    [Test]
    public void OneWorkerRunsOnTheCallerInDispatchOrder()
    {
        using var s = new SystemScheduler();
        using var log = new Log(5);
        int* threads = stackalloc int[5];
        s.Add(new OnThread { Log = log.Data, Threads = threads }, D().Write<Position>());                 // 0
        s.Add(new OnThread { Log = log.Data, Threads = threads }, D().Read<Position>());                  // 1 after 0
        s.Add(new OnThread { Log = log.Data, Threads = threads }, D().Write<Velocity>());                 // 2
        s.Add(new OnThread { Log = log.Data, Threads = threads }, D().Read<Position>().Write<Velocity>()); // 3 after 0, 2
        s.Add(new OnThread { Log = log.Data, Threads = threads }, D().Read<Position>().Read<Velocity>());  // 4 after 3
        for (int round = 0; round < 3; round++)
        {
            log.Data[0] = 0;
            s.Run(World, ScheduleOptions.Threads(1));
            // ready systems in FIFO order: 0 and 2 start ready, 0 releases 1, 2 releases 3, 3 releases 4
            int[] order = Enumerable.Range(0, 5).OrderBy(i => log.Start(i)).ToArray();
            Assert.That(order, Is.EqualTo(new[] { 0, 2, 1, 3, 4 }));
            for (int i = 0; i < 5; i++) Assert.That(threads[i], Is.EqualTo(Environment.CurrentManagedThreadId));
            Assert.That(s.GetHandleForAll().IsCompleted);
        }
    }

    [Test]
    public void OneWorkerStopsAtAnExceptionAndRunsAgain()
    {
        using var s = new SystemScheduler();
        using var log = new Log(3);
        int armed = 1;
        s.Add(new Logged { Log = log.Data }, D().Write<Position>());
        s.Add(new ThrowsOnce { Armed = &armed }, D().Write<Position>());
        var last = s.Add(new Logged { Log = log.Data }, D().Write<Position>());
        var ex = Assert.Throws<AggregateException>(() => s.Run(World, ScheduleOptions.Threads(1)));
        Assert.That(ex!.InnerException, Is.InstanceOf<InvalidOperationException>());
        Assert.That(s.Get<Logged>(last).Runs, Is.EqualTo(0), "systems after the failure are skipped");
        Assert.That(s.GetHandleForAll().IsCompleted, "every handle of the failed run is released");
        s.Run(World, ScheduleOptions.Threads(1));
        Assert.That(s.Get<Logged>(last).Runs, Is.EqualTo(1));
    }

    [Test]
    public void ScheduledOneWorkerTraversesAndRebuildsTheReadyQueue()
    {
        if (!ThreadSupport.Available) Assert.Ignore("requires a background worker");
        using var scheduler = new SystemScheduler();
        using var log = new Log(73);
        var ids = new SystemId[73];
        for (int i = 0; i < ids.Length; i++)
        {
            var desc = D();
            if (i >= 3) desc = desc.After(ids[i - 3]);
            ids[i] = scheduler.Add(new Logged { Log = log.Data }, desc);
            if (i != 31 && i != ids.Length - 1) continue;
            for (int round = 0; round < 3; round++)
            {
                log.Data[0] = 0;
                var handle = scheduler.Schedule(World, ScheduleOptions.Threads(1));
                scheduler.Complete();
                Assert.That(handle.IsCompleted);
                for (int j = 1; j <= i; j++) Assert.That(log.Start(j), Is.GreaterThan(log.Start(j - 1)));
            }
        }
    }

    [Test]
    public void FailedBackgroundRunDoesNotDispatchAbandonedReadySystems()
    {
        if (!ThreadSupport.Available) Assert.Ignore("requires a background worker");
        using var scheduler = new SystemScheduler();
        using var log = new Log(2);
        int armed = 1;
        scheduler.Add(new ThrowsOnce { Armed = &armed }, D());
        var pending = scheduler.Add(new Logged { Log = log.Data }, D());
        for (int i = 0; i < 256; i++)
        {
            armed = 1;
            var handle = scheduler.Schedule(World, ScheduleOptions.Threads(1));
            Assert.Throws<AggregateException>(scheduler.Complete);
            Assert.That(handle.IsCompleted);
            Assert.That(scheduler.Get<Logged>(pending).Runs, Is.Zero);
        }
        scheduler.Schedule(World, ScheduleOptions.Threads(1));
        scheduler.Complete();
        Assert.That(scheduler.Get<Logged>(pending).Runs, Is.EqualTo(1));
    }

    [Test]
    public void TinySystemsStayOnTheCallerOnceMeasured()
    {
        using var s = new SystemScheduler();
        using var log = new Log(8);
        int* threads = stackalloc int[8];
        for (int i = 0; i < 8; i++) s.Add(new OnThread { Log = log.Data, Threads = threads }, D()); // no conflicts: all ready at once
        int caller = Environment.CurrentManagedThreadId, inline = 0;
        for (int round = 0; round < 20; round++)
        {
            s.Run(World, ScheduleOptions.Threads(4));
            bool all = true;
            for (int i = 0; i < 8; i++) all &= threads[i] == caller;
            if (round >= 10 && all) inline++;
        }
        Assert.That(inline, Is.GreaterThan(0), "measured tiny systems do not wake pool threads");
    }

    [Test]
    public void BigSystemsStillRunTogetherOnceMeasured()
    {
        Platform.RequireThreads();
        using var s = new SystemScheduler();
        using var log = new Log(2);
        s.Add(new Logged { Log = log.Data, SpinMicros = 3000 }, D().Write<Position>());
        s.Add(new Logged { Log = log.Data, SpinMicros = 3000 }, D().Write<Velocity>());
        int overlapped = 0;
        for (int round = 0; round < 6; round++)
        {
            s.Run(World, ScheduleOptions.Threads(2));
            if (round >= 2 && log.Start(1) < log.End(0) && log.Start(0) < log.End(1)) overlapped++;
        }
        Assert.That(overlapped, Is.GreaterThan(0));
    }
}
