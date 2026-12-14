using System.Runtime.InteropServices;

namespace Frent.Native.Tests;

// ---------------------------------------------------------------- types used by the pipeline tests
// (one instance per system type in a pipeline, so each test uses its own small set of types)

public struct PCleanup : ICleanupComponent { public int Tag; }

public unsafe struct T1Sys : ISystem { public int* T; public void Update(ref SystemContext c) => PipelineTests.Log(T, 1); }
public unsafe struct T2Sys : ISystem { public int* T; public void Update(ref SystemContext c) => PipelineTests.Log(T, 2); }
public unsafe struct T3Sys : ISystem { public int* T; public void Update(ref SystemContext c) => PipelineTests.Log(T, 3); }

[UpdateBefore(typeof(B1Sys))] public unsafe struct B2Sys : ISystem { public int* T; public void Update(ref SystemContext c) => PipelineTests.Log(T, 2); }
public unsafe struct B1Sys : ISystem { public int* T; public void Update(ref SystemContext c) => PipelineTests.Log(T, 1); }
[UpdateAfter(typeof(B1Sys))] public unsafe struct B3Sys : ISystem { public int* T; public void Update(ref SystemContext c) => PipelineTests.Log(T, 3); }

[UpdateInGroup(typeof(SimulationGroup), OrderLast = true)] public unsafe struct LastSys : ISystem { public int* T; public void Update(ref SystemContext c) => PipelineTests.Log(T, 9); }
[UpdateInGroup(typeof(SimulationGroup), OrderFirst = true)] public unsafe struct FirstSys : ISystem { public int* T; public void Update(ref SystemContext c) => PipelineTests.Log(T, 0); }
public unsafe struct MidSys : ISystem { public int* T; public void Update(ref SystemContext c) => PipelineTests.Log(T, 5); }

[UpdateInGroup(typeof(PresentationGroup))] public unsafe struct PresSys : ISystem { public int* T; public void Update(ref SystemContext c) => PipelineTests.Log(T, 30); }
[UpdateInGroup(typeof(InitializationGroup))] public unsafe struct InitSys : ISystem { public int* T; public void Update(ref SystemContext c) => PipelineTests.Log(T, 10); }
public unsafe struct SimSys : ISystem { public int* T; public void Update(ref SystemContext c) => PipelineTests.Log(T, 20); }

// nested groups: Physics inside Simulation, AI inside Simulation; an AI system asks to run before a Physics system,
// so the whole AI group moves before the Physics group.
[UpdateInGroup(typeof(SimulationGroup))] public struct PhysicsGroup : ISystemGroup { }
[UpdateInGroup(typeof(SimulationGroup))] public struct AiGroup : ISystemGroup { }
[UpdateInGroup(typeof(PhysicsGroup))] public unsafe struct PhysSys : ISystem { public int* T; public void Update(ref SystemContext c) => PipelineTests.Log(T, 100); }
[UpdateInGroup(typeof(AiGroup)), UpdateBefore(typeof(PhysSys))] public unsafe struct AiSys : ISystem { public int* T; public void Update(ref SystemContext c) => PipelineTests.Log(T, 200); }

[UpdateAfter(typeof(CycB))] public unsafe struct CycA : ISystem { public int* T; public void Update(ref SystemContext c) { } }
[UpdateAfter(typeof(CycA))] public unsafe struct CycB : ISystem { public int* T; public void Update(ref SystemContext c) { } }

[UpdateBefore(typeof(string))] public unsafe struct UnknownTarget : ISystem { public void Update(ref SystemContext c) { } }
[UpdateInGroup(typeof(SimulationGroup), OrderLast = true), UpdateBefore(typeof(MidSys))] public unsafe struct Contradicts : ISystem { public void Update(ref SystemContext c) { } }

// playback points
[UpdateInGroup(typeof(InitializationGroup))]
public unsafe struct SpawnIntoBeginSim : ISystem
{
    public PlaybackPoint Point; public Archetype Arch;
    public void Update(ref SystemContext c) => c.GetCommandBuffer(Point).CreateEntity(Arch);
}

public unsafe struct CountPositions : ISystem
{
    public NativeQuery Query; public int* Seen;
    public void Update(ref SystemContext c) => *Seen = Query.CalculateEntityCount();
}

[UpdateAfter(typeof(CountPositions))]
public unsafe struct SpawnLateIntoBeginSim : ISystem
{
    public PlaybackPoint Point; public Archetype Arch;
    public void Update(ref SystemContext c) => c.GetCommandBuffer(Point).CreateEntity(Arch);
}

[UpdateInGroup(typeof(InitializationGroup))]
public unsafe struct SpawnOwnBuffer : ISystem
{
    public Archetype Arch;
    public void Update(ref SystemContext c) => c.CommandBuffer.CreateEntity(Arch);
}

// parallel segment: two systems on disjoint types meet; an explicit order serializes a third pair
public unsafe struct MeetA : ISystem
{
    public int* Started; public int* Met;
    public void Update(ref SystemContext c) => PipelineTests.Meet(Started, Met);
}
public unsafe struct MeetB : ISystem
{
    public int* Started; public int* Met;
    public void Update(ref SystemContext c) => PipelineTests.Meet(Started, Met);
}

// async jobs inside systems
public struct AddOne : IForEach<Health> { public void Execute(ref Health h) => h.Value++; }

public unsafe struct ScheduleHealthJob : ISystem
{
    public NativeQuery Query;
    public void Update(ref SystemContext c) => Query.ScheduleForEach<AddOne, Health>(new AddOne()); // not completed here
}

[UpdateAfter(typeof(ScheduleHealthJob))]
public unsafe struct ReadHealth : ISystem
{
    public NativeQuery Query; public long* Sum;
    public void Update(ref SystemContext c)
    {
        long s = 0;
        var it = Query.GetChunkIterator();
        var ht = ComponentType<Health>.Value;
        while (it.MoveNext())
        {
            Health* h = it.Current.GetComponents<Health>(ht);
            for (int i = 0; i < it.Current.Count; i++) s += h[i].Value;
        }
        *Sum = s;
    }
}

/// <summary>A job that spins until a flag is set (or 5 s pass) and records whether it saw the flag.</summary>
public unsafe struct WaitForFlag : IChunkJob
{
    public int* Flag; public int* SawFlag;
    public void Execute(in ChunkView chunk, int chunkIndexInQuery)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (Volatile.Read(ref *Flag) == 0 && sw.ElapsedMilliseconds < 5000) Thread.Yield();
        if (Volatile.Read(ref *Flag) != 0) *SawFlag = 1;
    }
}

public unsafe struct StartSlowJob : ISystem
{
    public NativeQuery Query; public int* Flag; public int* SawFlag; public JobHandle* Out;
    public void Update(ref SystemContext c)
        => *Out = Query.Schedule(new WaitForFlag { Flag = Flag, SawFlag = SawFlag }, ComponentAccess.Write<Health>());
}

/// <summary>Touches only Velocity, so it must not wait for the Health job.</summary>
[UpdateAfter(typeof(StartSlowJob))]
public unsafe struct SetFlag : ISystem
{
    public int* Flag;
    public void Update(ref SystemContext c) => Volatile.Write(ref *Flag, 1);
}

public unsafe struct RecordFromJob : IParallelForJob
{
    public EntityCommandBuffer.ParallelWriter Writer; public Archetype Arch;
    public void Execute(int start, int end, int threadIndex)
    {
        Thread.Sleep(20); // still running when the system returns
        for (int i = start; i < end; i++) Writer.CreateEntity(i, Arch);
    }
}

[UpdateInGroup(typeof(InitializationGroup))]
public unsafe struct ProducerSystem : ISystem
{
    public PlaybackPoint Point; public Archetype Arch;
    public void Update(ref SystemContext c)
    {
        var job = new RecordFromJob { Writer = c.GetCommandBuffer(Point).AsParallelWriter(), Arch = Arch };
        c.AddJobHandleForProducer(NativeJobs.Schedule(job, 10));
    }
}

// cleanup through the pipeline
[UpdateInGroup(typeof(InitializationGroup))]
public unsafe struct DestroyAll : ISystem
{
    public NativeQuery Query; // With<Position>
    public void Update(ref SystemContext c)
    {
        var it = Query.GetChunkIterator();
        while (it.MoveNext())
            for (int i = 0; i < it.Current.Count; i++) c.CommandBuffer.DestroyEntity(it.Current.Entities[i]);
    }
}

public unsafe struct ReleaseCleanup : ISystem
{
    public NativeQuery Pending; // With<PCleanup>().Without<Position>()
    public int* Released;
    public void Update(ref SystemContext c)
    {
        var it = Pending.GetChunkIterator();
        var ct = ComponentType<PCleanup>.Value;
        while (it.MoveNext())
            for (int i = 0; i < it.Current.Count; i++)
            {
                c.CommandBuffer.RemoveComponent<PCleanup>(it.Current.Entities[i]);
                (*Released)++;
            }
    }
}

public unsafe class PipelineTests : WorldTest
{
    internal static void Log(int* t, int id) { int i = Interlocked.Increment(ref t[0]); t[i] = id; }

    internal static void Meet(int* started, int* met)
    {
        Interlocked.Increment(ref *started);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (Volatile.Read(ref *started) < 2 && sw.ElapsedMilliseconds < 5000) Thread.Yield();
        if (Volatile.Read(ref *started) >= 2) Interlocked.Increment(ref *met);
    }

    static int[] Ids(int* t) { var r = new int[t[0]]; for (int i = 0; i < r.Length; i++) r[i] = t[1 + i]; return r; }

    int* _trace;

    [SetUp]
    public void Alloc() => _trace = (int*)NativeMemory.AllocZeroed(1024 * sizeof(int));

    [TearDown]
    public void Free() => NativeMemory.Free(_trace);

    [Test]
    public void DefaultGroupKeepsRegistrationOrder()
    {
        using var p = new SystemPipeline();
        p.Add(new T2Sys { T = _trace }, default);
        p.Add(new T1Sys { T = _trace }, default);
        p.Add(new T3Sys { T = _trace }, default);
        // one thread: the systems touch nothing in common, so with more threads they may overlap in any order
        p.Update(World, new ScheduleOptions { MaxThreads = 1 });
        Assert.That(Ids(_trace), Is.EqualTo(new[] { 2, 1, 3 }));
    }

    [Test]
    public void BeforeAndAfterReorderSiblings()
    {
        using var p = new SystemPipeline();
        p.Add(new B3Sys { T = _trace }, default); // after B1
        p.Add(new B1Sys { T = _trace }, default);
        p.Add(new B2Sys { T = _trace }, default); // before B1
        Assert.That(p.GetExecutionOrder(), Is.EqualTo(new[] { "B2Sys", "B1Sys", "B3Sys" }));
        p.Update(World);
        Assert.That(Ids(_trace), Is.EqualTo(new[] { 2, 1, 3 }));
    }

    [Test]
    public void OrderFirstAndLastWin()
    {
        using var p = new SystemPipeline();
        p.Add(new LastSys { T = _trace }, default);
        p.Add(new MidSys { T = _trace }, default);
        p.Add(new FirstSys { T = _trace }, default);
        for (int i = 0; i < 20; i++)
        {
            _trace[0] = 0;
            p.Update(World, new ScheduleOptions { MaxThreads = 4 });
            Assert.That(Ids(_trace), Is.EqualTo(new[] { 0, 5, 9 }), "kept although the three touch nothing in common");
        }
    }

    [Test]
    public void RootGroupsRunInitializationSimulationPresentation()
    {
        using var p = new SystemPipeline();
        p.Add(new PresSys { T = _trace }, default);
        p.Add(new SimSys { T = _trace }, default);
        p.Add(new InitSys { T = _trace }, default);
        p.Update(World);
        Assert.That(Ids(_trace), Is.EqualTo(new[] { 10, 20, 30 }));
        Assert.That(p.GetGroupOrder<SimulationGroup>(), Is.EqualTo(new[] { "SimSys" }));
    }

    [Test]
    public void UpdateOfOneGroupRunsOnlyItsStages()
    {
        using var p = new SystemPipeline();
        p.Add(new PresSys { T = _trace }, default);
        p.Add(new SimSys { T = _trace }, default);
        p.Add(new InitSys { T = _trace }, default);
        p.Update<PresentationGroup>(World);
        p.Update<InitializationGroup>(World);
        Assert.That(Ids(_trace), Is.EqualTo(new[] { 30, 10 }));
    }

    [Test]
    public void CrossGroupOrderMovesTheAncestorGroups()
    {
        using var p = new SystemPipeline();
        p.Add(new PhysSys { T = _trace }, default); // registers PhysicsGroup first
        p.Add(new AiSys { T = _trace }, default);   // AiGroup, before PhysSys
        Assert.That(p.GetGroupOrder<SimulationGroup>(), Is.EqualTo(new[] { "AiGroup", "PhysicsGroup" }));
        p.Update(World);
        Assert.That(Ids(_trace), Is.EqualTo(new[] { 200, 100 }));
        Assert.That(p.Warnings, Is.Empty);
    }

    [Test]
    public void CycleThrowsWithNames()
    {
        using var p = new SystemPipeline();
        p.Add(new CycA(), default);
        p.Add(new CycB(), default);
        var ex = Assert.Throws<InvalidOperationException>(() => p.Build());
        Assert.That(ex!.Message, Does.Contain("CycA").And.Contain("CycB"));
    }

    [Test]
    public void UnknownTargetsAndContradictionsAreWarnings()
    {
        using var p = new SystemPipeline();
        p.Add(new UnknownTarget(), default);
        p.Add(new MidSys { T = _trace }, default);
        p.Add(new Contradicts(), default);
        Assert.That(p.Warnings.Count, Is.EqualTo(2));
        Assert.That(p.GetExecutionOrder(), Is.EqualTo(new[] { "UnknownTarget", "MidSys", "Contradicts" }));
    }

    [Test]
    public void DuplicatesAndSchedulerAfterAreRejected()
    {
        using var p = new SystemPipeline();
        p.Add(new T1Sys { T = _trace }, default);
        Assert.Throws<InvalidOperationException>(() => p.Add(new T1Sys { T = _trace }, default));
        using var s = new SystemScheduler();
        var other = s.Add(new T3Sys(), default);
        Assert.Throws<ArgumentException>(() => p.Add(new T2Sys { T = _trace }, default(SystemDesc).After(other)));
    }

    [Test]
    public void PlanIsSortedOnceAndRebuiltAfterAdd()
    {
        using var p = new SystemPipeline();
        p.Add(new T1Sys { T = _trace }, default);
        p.Update(World);
        int stages = p.StageCount;
        var sched = p.GetScheduler(new PipelineSystemId(0));
        p.Update(World);
        Assert.That(p.GetScheduler(new PipelineSystemId(0)), Is.SameAs(sched), "cached plan reused");
        p.Add(new InitSys { T = _trace }, default);
        Assert.That(p.StageCount, Is.EqualTo(stages + 1));
        Assert.That(p.GetScheduler(new PipelineSystemId(0)), Is.Not.SameAs(sched), "plan rebuilt after Add");
        _trace[0] = 0;
        p.Update(World);
        Assert.That(Ids(_trace), Is.EqualTo(new[] { 10, 1 }));
    }

    [Test]
    public void SystemStateSurvivesRebuild()
    {
        using var p = new SystemPipeline();
        var id = p.Add(new CountPositions { Query = World.Query().With<Position>().Build(), Seen = _trace }, default);
        p.Get<CountPositions>(id).Seen = _trace + 5;
        p.Add(new InitSys { T = _trace + 100 }, default);
        p.Update(World);
        Assert.That(p.Get<CountPositions>(id).Seen == _trace + 5, Is.True);
    }

    [Test]
    public void PlaybackPointPlaysBeforeLaterSystemsAndWrapsAround()
    {
        var arch = World.GetOrCreateArchetype(ComponentType<Position>.Value);
        var query = World.Query().With<Position>().Build();
        using var p = new SystemPipeline();
        var begin = p.GetPlaybackPoint<BeginSimulationCommandBuffer>();
        p.Add(new SpawnIntoBeginSim { Point = begin, Arch = arch }, default);   // Initialization
        p.Add(new CountPositions { Query = query, Seen = _trace }, SystemDesc.FromQuery(query.Desc));
        p.Add(new SpawnLateIntoBeginSim { Point = begin, Arch = arch }, default); // after the point: plays next update
        Assert.That(p.GetExecutionOrder(), Is.EqualTo(new[] { "SpawnIntoBeginSim", "BeginSimulationCommandBuffer", "CountPositions", "SpawnLateIntoBeginSim" }));

        p.Update(World);
        Assert.That(*_trace, Is.EqualTo(1), "Initialization's entity was played at BeginSimulation");
        Assert.That(World.EntityCount, Is.EqualTo(1), "the late system's entity waits for the next update");
        p.Update(World);
        Assert.That(*_trace, Is.EqualTo(3));
        Assert.That(World.EntityCount, Is.EqualTo(3));
    }

    [Test]
    public void OwnBufferPlaysAtTheEndOfItsGroup()
    {
        var arch = World.GetOrCreateArchetype(ComponentType<Position>.Value);
        var query = World.Query().With<Position>().Build();
        using var p = new SystemPipeline();
        p.Add(new SpawnOwnBuffer { Arch = arch }, default);
        p.Add(new CountPositions { Query = query, Seen = _trace }, SystemDesc.FromQuery(query.Desc));
        p.Update(World);
        Assert.That(*_trace, Is.EqualTo(1));
    }

    [Test]
    public void SystemsOfOneSegmentRunInParallel()
    {
        Platform.RequireThreads();
        using var p = new SystemPipeline();
        int* s = _trace; int* met = _trace + 1;
        p.Add(new MeetA { Started = s, Met = met }, default(SystemDesc).Write<Position>());
        p.Add(new MeetB { Started = s, Met = met }, default(SystemDesc).Write<Velocity>());
        p.Update(World, new ScheduleOptions { MaxThreads = 4 });
        Assert.That(*met, Is.EqualTo(2), "both systems were running at the same time");
    }

    [Test]
    public void ExplicitOrderInsideASegmentIsAnEdge()
    {
        using var p = new SystemPipeline();
        p.Add(new B3Sys { T = _trace }, default(SystemDesc).Write<C0>());
        p.Add(new B1Sys { T = _trace }, default(SystemDesc).Write<C1>());
        p.Add(new B2Sys { T = _trace }, default(SystemDesc).Write<C2>());
        var sched = p.GetScheduler(new PipelineSystemId(1));
        Assert.That(sched.LevelCount, Is.EqualTo(3), "B2 -> B1 -> B3 although they touch different types");
        for (int i = 0; i < 20; i++)
        {
            _trace[0] = 0;
            p.Update(World, new ScheduleOptions { MaxThreads = 4 });
            Assert.That(Ids(_trace), Is.EqualTo(new[] { 2, 1, 3 }));
        }
    }

    [Test]
    public void SystemWaitsForAsyncJobsOnItsTypes()
    {
        var arch = World.GetOrCreateArchetype(ComponentType<Health>.Value);
        World.CreateEntities(arch, 10_000);
        var q = World.Query().With<Health>().Build();
        long sum = 0;
        using var p = new SystemPipeline();
        p.Add(new ScheduleHealthJob { Query = q }, default(SystemDesc).Write<Health>());
        p.Add(new ReadHealth { Query = q, Sum = &sum }, default(SystemDesc).Read<Health>());
        p.Update(World);
        Assert.That(sum, Is.EqualTo(10_000));
        p.Update(World);
        Assert.That(sum, Is.EqualTo(20_000));
        World.CompleteAllJobs();
    }

    [Test]
    public void SystemDoesNotWaitForUnrelatedJobs()
    {
        Platform.RequireThreads();
        var arch = World.GetOrCreateArchetype(ComponentType<Health>.Value);
        World.CreateEntities(arch, 10);
        var q = World.Query().With<Health>().Build();
        int* flag = _trace; int* saw = _trace + 1;
        JobHandle h;
        using var p = new SystemPipeline();
        p.Add(new StartSlowJob { Query = q, Flag = flag, SawFlag = saw, Out = &h }, default(SystemDesc).Write<Health>());
        p.Add(new SetFlag { Flag = flag }, default(SystemDesc).Write<Velocity>());
        p.Update(World);
        h.Complete();
        Assert.That(*saw, Is.EqualTo(1), "the Velocity system ran while the Health job was still running");
    }

    [Test]
    public void ProducerJobsCompleteBeforeThePointPlays()
    {
        var arch = World.GetOrCreateArchetype(ComponentType<Position>.Value);
        using var p = new SystemPipeline();
        var end = p.GetPlaybackPoint<EndInitializationCommandBuffer>();
        p.Add(new ProducerSystem { Point = end, Arch = arch }, default);
        p.Update(World);
        Assert.That(World.EntityCount, Is.EqualTo(10));
    }

    [Test]
    public void CleanupEntitiesFlowThroughGroups()
    {
        var arch = World.GetOrCreateArchetype(ComponentType<Position>.Value, ComponentType<PCleanup>.Value);
        World.CreateEntities(arch, 100);
        int released = 0;
        using var p = new SystemPipeline();
        p.Add(new DestroyAll { Query = World.Query().With<Position>().Build() }, default(SystemDesc).Read<Position>());
        p.Add(new ReleaseCleanup { Pending = World.Query().With<PCleanup>().Without<Position>().Build(), Released = &released },
            default(SystemDesc).Read<PCleanup>());
        p.Update(World);
        Assert.That(released, Is.EqualTo(100), "Simulation saw the entities Initialization destroyed, still holding cleanup");
        Assert.That(World.EntityCount, Is.EqualTo(0), "removing the cleanup component freed them at the end of Simulation");
    }

    [Test]
    public void ExceptionStopsTheUpdateAndTheNextUpdateWorks()
    {
        using var p = new SystemPipeline();
        p.Add(new InitSys { T = _trace }, default);
        p.Add(new ThrowingSys(), default);
        p.Add(new PresSys { T = _trace }, default);
        Assert.Throws<AggregateException>(() => p.Update(World));
        Assert.That(Ids(_trace), Is.EqualTo(new[] { 10 }));
        p.Get<ThrowingSys>(new PipelineSystemId(1)).Off = true;
        _trace[0] = 0;
        p.Update(World);
        Assert.That(Ids(_trace), Is.EqualTo(new[] { 10, 30 }));
    }

    [Test]
    public void UpdateDoesNotAllocateAfterWarmUp()
    {
        var tfm = typeof(SystemPipeline).Assembly.GetCustomAttributes(typeof(System.Runtime.Versioning.TargetFrameworkAttribute), false);
        Assume.That(tfm.Length == 1 && ((System.Runtime.Versioning.TargetFrameworkAttribute)tfm[0]).FrameworkName.StartsWith(".NETStandard"), Is.False,
            "netstandard2.1 queues pool helpers with WaitCallback, which allocates (documented)");
        var arch = World.GetOrCreateArchetype(ComponentType<Position>.Value);
        var query = World.Query().With<Position>().Build();
        using var p = new SystemPipeline();
        var begin = p.GetPlaybackPoint<BeginSimulationCommandBuffer>();
        p.Add(new SpawnIntoBeginSim { Point = begin, Arch = arch }, default);
        p.Add(new CountPositions { Query = query, Seen = _trace }, SystemDesc.FromQuery(query.Desc));
        p.Add(new T1Sys { T = _trace + 10 }, default(SystemDesc).Write<C0>());
        p.Add(new PresSys { T = _trace + 10 }, default);
        // tiered JIT and first-time pools allocate during warm-up; the steady state must not
        long best = long.MaxValue;
        for (int round = 0; round < 8 && best != 0; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 300; i++) { _trace[10] = 0; p.Update(World); }
            best = Math.Min(best, GC.GetAllocatedBytesForCurrentThread() - before);
            if (best != 0) Thread.Sleep(50); // let tier-1 code install
        }
        Assert.That(best, Is.EqualTo(0));
    }
}

public struct ThrowingSys : ISystem
{
    public bool Off;
    public void Update(ref SystemContext c) { if (!Off) throw new InvalidOperationException("boom"); }
}
