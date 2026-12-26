namespace Frent.Native.Tests;

public struct KernelPos { public float X, Y, Z; }
public struct KernelVel { public float X, Y, Z; }
public struct KernelOn : IEnableableComponent { public int Value; }

/// <summary>Lane-wise, so a Release build of these tests runs it through a generated vector kernel.</summary>
public struct KernelMove : IForEach<KernelPos, KernelVel>
{
    public float Dt, Floor;

    public void Execute(ref KernelPos p, ref KernelVel v)
    {
        v.Y -= 9.81f * Dt;
        p.X += v.X * Dt;
        p.Y += v.Y * Dt;
        p.Z += v.Z * Dt;
        if (p.Y < Floor)
        {
            p.Y = Floor;
            v.Y = -v.Y;
        }
    }
}

public struct KernelSum : IForEach<KernelPos>
{
    public double Sum;
    public int Rows;

    public void Execute(ref KernelPos p)
    {
        Sum += p.X;
        Rows++;
    }
}

public partial struct KernelMoveEntity : IJobEntity
{
    public float Dt;
    private void Execute(ref KernelPos p, in KernelVel v, [EntityIndexInQuery] int index) => p.X += v.X * Dt;
}

/// <summary>Every ForEach entry point gives the rows Execute gives, whether a kernel handles them or not.</summary>
public class ForEachKernelTests
{
    private const int N = 5003; // several chunks, the last one with rows left over

    private static NativeWorld World(float disabled, out Entity[] entities, out KernelPos[] pos, out KernelVel[] vel, out bool[] on)
    {
        var r = new Random(7);
        NativeWorld world = NativeWorld.Create();
        entities = new Entity[N];
        pos = new KernelPos[N];
        vel = new KernelVel[N];
        on = new bool[N];
        for (int i = 0; i < N; i++)
        {
            pos[i] = new KernelPos { X = r.NextSingle(), Y = r.NextSingle(), Z = r.NextSingle() };
            vel[i] = new KernelVel { X = r.NextSingle(), Y = r.NextSingle() - 1, Z = r.NextSingle() };
            entities[i] = world.CreateEntity(pos[i], vel[i], new KernelOn());
            on[i] = r.NextSingle() >= disabled || i is > 1000 and < 1400; // scattered rows and one long run
            if (!on[i]) world.SetComponentEnabled<KernelOn>(entities[i], false);
        }
        return world;
    }

    private static readonly KernelMove s_move = new() { Dt = 0.25f, Floor = 0.1f };

    public static IEnumerable<TestCaseData> EntryPoints()
    {
        foreach (float disabled in new[] { 0f, 0.05f, 0.5f })
        {
            TestCaseData Case(string name, Action<NativeWorld, NativeQuery> run) => new TestCaseData(disabled, run).SetArgDisplayNames(name, disabled.ToString());
            yield return Case("ForEach", (w, q) => { var job = s_move; q.ForEach<KernelMove, KernelPos, KernelVel>(ref job); });
            yield return Case("Typed ForEach", (w, q) => w.Query<KernelPos, KernelVel>().With<KernelOn>().Build().ForEach(s_move));
            yield return Case("ScheduleParallelForEach", (w, q) => q.ScheduleParallelForEach<KernelMove, KernelPos, KernelVel>(s_move, new ScheduleOptions { MinItemsPerThread = 1 }));
            yield return Case("ScheduleForEach", (w, q) => q.ScheduleForEach<KernelMove, KernelPos, KernelVel>(s_move).Complete());
        }
    }

    [TestCaseSource(nameof(EntryPoints))]
    public void MovesEveryEnabledRow(float disabled, Action<NativeWorld, NativeQuery> run)
    {
        using NativeWorld world = World(disabled, out Entity[] entities, out KernelPos[] pos, out KernelVel[] vel, out bool[] on);
        run(world, world.Query().With<KernelPos>().With<KernelVel>().With<KernelOn>().Build());
        KernelMove expected = s_move;
        for (int i = 0; i < N; i++)
        {
            if (on[i]) expected.Execute(ref pos[i], ref vel[i]);
            Assert.That(world.GetComponent<KernelPos>(entities[i]), Is.EqualTo(pos[i]), "row " + i);
            Assert.That(world.GetComponent<KernelVel>(entities[i]), Is.EqualTo(vel[i]), "row " + i);
        }
    }

    [Test]
    public void SumsEveryEnabledRowInOrder([Values(0f, 0.5f)] float disabled)
    {
        using NativeWorld world = World(disabled, out _, out KernelPos[] pos, out _, out bool[] on);
        var expected = default(KernelSum);
        for (int i = 0; i < N; i++) if (on[i]) expected.Execute(ref pos[i]);
        var job = default(KernelSum);
        world.Query().With<KernelPos>().With<KernelOn>().Build().ForEach<KernelSum, KernelPos>(ref job);
        Assert.That(job, Is.EqualTo(expected));
    }

    [Test]
    public void JobEntity([Values(0f, 0.5f)] float disabled, [Values] bool parallel)
    {
        using NativeWorld world = World(disabled, out Entity[] entities, out KernelPos[] pos, out KernelVel[] vel, out bool[] on);
        NativeQuery query = world.Query().With<KernelPos>().With<KernelVel>().With<KernelOn>().Build();
        var job = new KernelMoveEntity { Dt = 0.5f };
        if (parallel) job.ScheduleParallel(query, new ScheduleOptions { MinItemsPerThread = 1 });
        else job.Run(query);
        for (int i = 0; i < N; i++)
            Assert.That(world.GetComponent<KernelPos>(entities[i]).X, Is.EqualTo(on[i] ? pos[i].X + vel[i].X * 0.5f : pos[i].X), "row " + i);
    }

#if !DEBUG && !NATIVE_NETSTANDARD
    [Test]
    public unsafe void ReleaseBuilds_FindTheKernels()
    {
        Assert.That(ForEachKernel<KernelMove, KernelPos, KernelVel>.Rows != null);
        Assert.That(ForEachKernel<KernelSum, KernelPos>.Rows != null);
        Assert.That(ForEachKernel<NoKernel, KernelPos>.Rows == null);
    }

    private struct NoKernel : IForEach<KernelPos>
    {
        public void Execute(ref KernelPos p) => p.X += p.Y;
    }
#endif
}
