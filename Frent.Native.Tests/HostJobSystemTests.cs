namespace Frent.Native.Tests;

/// <summary>
/// <see cref="HostJobSystem"/>: the world completes the jobs of the engine it runs in (Unity's) before main-thread work
/// that conflicts with them, and only then. The host here is a list of pretend jobs, so the tests need no engine.
/// </summary>
[NonParallelizable]
public unsafe class HostJobSystemTests : WorldTest
{
    private sealed class PretendJob
    {
        public required string Name;
        public required ComponentAccess Access;
        public bool Completed;
    }

    /// <summary>What an engine's bridge does: keep the running jobs with their access, complete those that conflict.</summary>
    private sealed class PretendHost : HostJobSystem
    {
        public readonly List<(NativeWorld World, PretendJob Job)> Running = new();
        public readonly List<NativeWorld> Disposed = new();
        public Func<Exception>? Refuse;

        public PretendJob Schedule(NativeWorld world, string name, ComponentAccess access)
        {
            BeforeSchedule(world, access);
            var job = new PretendJob { Name = name, Access = access };
            Running.Add((world, job));
            JobsRunning(world);
            return job;
        }

        protected internal override void Complete(NativeWorld world, in ComponentAccess access)
        {
            if (Refuse != null) throw Refuse();
            bool left = false;
            for (int i = Running.Count - 1; i >= 0; i--)
            {
                if (Running[i].World != world) continue;
                if (!Running[i].Job.Access.ConflictsWith(access)) { left = true; continue; }
                Running[i].Job.Completed = true;
                Running.RemoveAt(i);
            }
            if (!left) JobsCompleted(world);
        }

        protected internal override void WorldDisposing(NativeWorld world) => Disposed.Add(world);
    }

    private PretendHost _host = null!;
    private Entity _first;
    private NativeQuery _both, _positions, _healthy;
    private PretendJob _writesPosition = null!, _readsPosition = null!, _writesVelocity = null!, _readsHealth = null!;

    public struct Healthy : IEnableableComponent { public int Value; }
    public struct Item : IBufferElementData { public int Value; }

    [SetUp]
    public void ConnectHost()
    {
        HostJobSystem.Connect(_host = new PretendHost());
        for (int i = 0; i < 500; i++)
        {
            Entity e = World.CreateEntity(new Position(i, 0, 0), new Velocity(1, 0, 0), new Healthy { Value = i });
            if (i == 0) _first = e;
            World.AddBuffer<Item>(e);
        }
        World.CreateEntity(new Counter());
        _both = World.Query().With<Position>().With<Velocity>().Build();
        _positions = World.Query().With<Position>().Build();
        _healthy = World.Query().With<Position>().With<Healthy>().Build();
        _writesPosition = _host.Schedule(World, "writes Position", ComponentAccess.Write<Position>());
        _readsPosition = _host.Schedule(World, "reads Position", ComponentAccess.Read<Position>());
        _writesVelocity = _host.Schedule(World, "writes Velocity", ComponentAccess.Write<Velocity>());
        _readsHealth = _host.Schedule(World, "reads Healthy", ComponentAccess.Read<Healthy>());
    }

    struct Shift : IForEach<Position> { public void Execute(ref Position p) => p.X += 1; }
    struct Move : IForEach<Position, Velocity> { public void Execute(ref Position p, ref Velocity v) => p.X += v.X; }
    struct Touch : IChunkJob { public void Execute(in ChunkView chunk, int index) { } }

    private const string WritesP = "writes Position", ReadsP = "reads Position", WritesV = "writes Velocity", ReadsH = "reads Healthy";
    private static readonly string[] All = { WritesP, ReadsP, WritesV, ReadsH };

    /// <summary>Each main-thread action with the host jobs it must complete; every other job must be left alone.</summary>
    private static IEnumerable<TestCaseData> Actions()
    {
        static TestCaseData Case(string name, Action<HostJobSystemTests> act, params string[] completes)
            => new TestCaseData(act, completes).SetName("{m}: " + name);

        // reads complete the writers of the type
        yield return Case("GetComponent", t => _ = t.World.GetComponent<Position>(t._first).X, WritesP);
        yield return Case("TryGetComponent", t => t.World.TryGetComponent(t._first, out Position _), WritesP);
        yield return Case("IsComponentEnabled", t => t.World.IsComponentEnabled<Healthy>(t._first));
        yield return Case("GetSingleton", t => t.World.GetSingleton<Counter>());

        // writes complete its readers too
        yield return Case("SetComponent", t => t.World.SetComponent(t._first, new Position(1, 2, 3)), WritesP, ReadsP);
        yield return Case("GetComponentForWrite", t => t.World.GetComponentForWrite<Position>(t._first).X = 1, WritesP, ReadsP);
        yield return Case("SetComponentEnabled", t => t.World.SetComponentEnabled<Healthy>(t._first, false), ReadsH);
        yield return Case("GetBuffer", t => t.World.GetBuffer<Item>(t._first).Add(new Item { Value = 1 }));

        // query loops: the types passed by ref are written, the rest of the query is read
        yield return Case("ForEach", t => { var j = new Shift(); t._both.ForEach<Shift, Position>(ref j); }, WritesP, ReadsP, WritesV);
        yield return Case("ForEach over one type", t => { var j = new Shift(); t._positions.ForEach<Shift, Position>(ref j); }, WritesP, ReadsP);
        yield return Case("ScheduleParallelForEach", t => t._positions.ScheduleParallelForEach<Shift, Position>(new Shift()), WritesP, ReadsP);
        yield return Case("RunChunks", t => { var j = new Touch(); t._positions.RunChunks(ref j); }, WritesP, ReadsP);
        yield return Case("ScheduleParallel", t => t._positions.ScheduleParallel(new Touch()), WritesP, ReadsP);
        yield return Case("GetChunkIterator", t => { foreach (ChunkView _ in t._positions.GetChunkIterator()) break; }, WritesP, ReadsP);
        yield return Case("counting reads only filtered enable bits", t => t._both.CalculateEntityCount());
        yield return Case("counting a filtered query", t => t._healthy.CalculateEntityCount());
        yield return Case("listing entities", t => { foreach (Entity _ in t._both.Entities) break; });

        // jobs on .NET threads
        yield return Case("Schedule", t => t._positions.Schedule(new Touch(), ComponentAccess.Read<Position>()).Complete(), WritesP);
        yield return Case("CompleteJobs", t => t.World.CompleteJobs(ComponentAccess.Write<Velocity>()), WritesV);
        yield return Case("CompleteAllJobs", t => t.World.CompleteAllJobs(), All);

        // structural changes complete everything
        yield return Case("CreateEntity", t => t.World.CreateEntity(new C0()), All);
        yield return Case("CreateEntities", t => t.World.CreateEntities(t.World.EmptyArchetype, 3), All);
        yield return Case("DestroyEntity", t => t.World.DestroyEntity(t._first), All);
        yield return Case("AddComponent", t => t.World.AddComponent(t._first, new C1()), All);
        yield return Case("RemoveComponent", t => t.World.RemoveComponent<Velocity>(t._first), All);
        yield return Case("AddComponent to a query", t => t.World.AddComponent<TagA>(t._both), All);
        yield return Case("DestroyAll", t => t._both.DestroyAll(), All);
        yield return Case("Playback", t =>
        {
            EntityCommandBuffer ecb = t.World.CreateCommandBuffer();
            ecb.DestroyEntity(t._first);
            ecb.Playback(ref t.World);
            ecb.Dispose();
        }, All);
    }

    [TestCaseSource(nameof(Actions))]
    public void MainThreadWorkCompletesTheHostJobsItConflictsWith(object action, string[] completes)
    {
        ((Action<HostJobSystemTests>)action)(this);
        string[] done = new[] { _writesPosition, _readsPosition, _writesVelocity, _readsHealth }.Where(j => j.Completed).Select(j => j.Name).ToArray();
        Assert.That(done, Is.EquivalentTo(completes));
        Assert.That(HostJobSystem.HasJobs(World), Is.EqualTo(completes.Length < All.Length), "the world knows whether host jobs are left");
    }

    [Test]
    public void ReadsThatDoNotTouchAHostJobsTypeCompleteNothing()
    {
        Entity other = World.Query().With<Counter>().Build().GetSingletonEntity();
        Assert.That(World.GetComponent<Counter>(other).Visits, Is.Zero);
        Assert.That(World.Exists(_first) && World.HasComponent<Position>(_first), Is.True);
        Assert.That(_host.Running, Has.Count.EqualTo(4));
    }

    [Test]
    public void DisposingTheWorldCompletesTheHostJobsAndTellsTheHost()
    {
        NativeWorld copy = World;
        World.Dispose();
        Assert.That(_host.Running, Is.Empty);
        Assert.That(_host.Disposed, Is.EqualTo(new[] { copy }));
        World = NativeWorld.Create(); // the base class disposes one
    }

    [Test]
    public void AWatchedWorldTellsTheHostOfItsDisposeWithoutAnyJob()
    {
        NativeWorld watched = NativeWorld.Create(), other = NativeWorld.Create(), copy = watched;
        HostJobSystem.Watch(watched);
        Assert.That(HostJobSystem.HasJobs(watched), Is.False);
        other.Dispose();
        watched.Dispose();
        Assert.That(_host.Disposed, Is.EqualTo(new[] { copy }));
    }

    [Test]
    public void AHostThatCannotCompleteItsJobsKeepsTheWorldIntact()
    {
        int entities = World.EntityCount;
        _host.Refuse = () => new InvalidOperationException("not on this thread");
        Assert.Throws<InvalidOperationException>(() => World.DestroyEntity(_first));
        Assert.Throws<InvalidOperationException>(() => World.Dispose());
        Assert.That(World.IsCreated && World.EntityCount == entities && World.Exists(_first), Is.True);
        _host.Refuse = null;
        World.DestroyEntity(_first);
        Assert.That(World.EntityCount, Is.EqualTo(entities - 1));
    }

    [Test]
    public void AHostJobWaitsForTheWorldsOwnJobsItConflictsWith()
    {
        World.CompleteAllJobs();
        var gate = new Gate { Release = new ManualResetEventSlim() };
        JobHandle own = _positions.Schedule(new WaitForGate { Id = Gate.Register(gate) }, ComponentAccess.Write<Position>());
        _host.Schedule(World, "reads Velocity", ComponentAccess.Read<Velocity>()); // no conflict: must not wait
        Assert.That(own.IsCompleted, Is.False);
        Task release = Task.Run(() => { Thread.Sleep(20); gate.Release.Set(); });
        _host.Schedule(World, "reads Position again", ComponentAccess.Read<Position>());
        Assert.That(own.IsCompleted, Is.True, "BeforeSchedule waited for the writer");
        release.Wait();
        Assert.That(World.JobsInFlight, Is.Zero, "host jobs are not counted as the world's own");
    }

    [Test]
    public void ASecondWorldWithoutHostJobsNeverAsksTheHost()
    {
        using NativeWorld other = NativeWorld.Create();
        _host.Refuse = () => new InvalidOperationException("the wrong world asked");
        Entity e = other.CreateEntity(new Position(1, 0, 0));
        other.SetComponent(e, new Position(2, 0, 0));
        other.DestroyEntity(e);
        _host.Refuse = null;
    }

    [Test]
    public void TablesReplacedWhileHostJobsRunAreFreedOnceTheyEnd()
    {
        // query lists grow without a structural change; nothing may leak (the base class compares the live bytes)
        for (int i = 0; i < 40; i++)
        {
            World.GetOrCreateArchetype(ComponentType<Position>.Value, ArchetypeSalt(i));
            _positions.UpdateChunkCache();
        }
        Assert.That(_host.Running, Has.Count.EqualTo(4), "creating empty archetypes is no structural change of any entity");
        World.CompleteAllJobs();
        Assert.That(HostJobSystem.HasJobs(World), Is.False);
    }

    private static ComponentType ArchetypeSalt(int i) => (i % 8) switch
    {
        0 => ComponentType<C0>.Value, 1 => ComponentType<C1>.Value, 2 => ComponentType<C2>.Value, 3 => ComponentType<C3>.Value,
        4 => ComponentType<C4>.Value, 5 => ComponentType<C5>.Value, 6 => ComponentType<C6>.Value, _ => ComponentType<C7>.Value,
    };

    [Test]
    public void JobsRunningNeedsAConnectedHostAndIsIdempotent()
    {
        HostJobSystem.JobsRunning(World);
        HostJobSystem.JobsRunning(World);
        World.CompleteAllJobs();
        HostJobSystem.JobsCompleted(World);
        HostJobSystem.JobsCompleted(World);
        Assert.That(HostJobSystem.HasJobs(World), Is.False);
        Assert.Throws<ArgumentNullException>(() => HostJobSystem.Connect(null!));
    }

    [Test]
    public void AQueryKnowsItsWorldAndWorldsCompareByIdentity()
    {
        NativeWorld copy = World;
        using NativeWorld other = NativeWorld.Create();
        Assert.That(_positions.World, Is.EqualTo(World));
        Assert.That(copy == World && copy.GetHashCode() == World.GetHashCode(), Is.True);
        Assert.That(other != World && !other.Equals(World) && !other.Equals("a string"), Is.True);
        Assert.That(default(NativeQuery).World.IsCreated, Is.False);
    }

    private sealed class Gate
    {
        private static readonly List<Gate> s_all = new();
        public required ManualResetEventSlim Release;
        public static int Register(Gate gate) { lock (s_all) { s_all.Add(gate); return s_all.Count - 1; } }
        public static Gate Get(int id) { lock (s_all) return s_all[id]; }
    }

    struct WaitForGate : IChunkJob
    {
        public int Id;
        public void Execute(in ChunkView chunk, int index) => Gate.Get(Id).Release.Wait(TimeSpan.FromSeconds(10));
    }
}
