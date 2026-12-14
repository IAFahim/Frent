using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Frent.Native.Tests;

/// <summary>Async jobs with enableable components and dynamic buffers: enable-aware ForEach and the selective syncs.</summary>
public unsafe class JobEnableBufferTests : WorldTest
{
    // ------------------------------------------------------------------ helpers

    private sealed class Flags : IDisposable
    {
        public readonly int* P;
        public Flags(int n = 32) => P = (int*)NativeMemory.AllocZeroed((nuint)(n * sizeof(int)));
        public void Dispose() => NativeMemory.Free(P);
    }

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
    private static ComponentType EA => ComponentType<EnA>.Value;
    private static ComponentType EB => ComponentType<EnB>.Value;
    private static ComponentType H => ComponentType<Health>.Value;
    private static ComponentType EL => ComponentType<Elem>.Value;

    struct Bump : IForEach<Position>
    {
        public void Execute(ref Position p) => p.X += 1;
    }

    struct MarkEntity : IForEachWithEntity<Position>
    {
        public void Execute(Entity e, ref Position p) => p.Y = e.Index + 1;
    }

    struct LengthToX : IForEach<Position, DynamicBuffer<HeapElem>>
    {
        public void Execute(ref Position p, ref DynamicBuffer<HeapElem> b)
        {
            int sum = 0;
            for (int i = 0; i < b.Length; i++) sum += b[i].V;
            p.X = sum;
        }
    }

    struct WrongKind : IForEach<Elem>
    {
        public void Execute(ref Elem e) { }
    }

    /// <summary>Counts the rows a chunk job sees through <see cref="ChunkView.GetEnabledMask"/>.</summary>
    struct MaskCount : IChunkJob
    {
        public int* Total;
        public void Execute(in ChunkView chunk, int index)
        {
            ulong* mask = stackalloc ulong[ChunkView.EnabledMaskWords];
            var rows = new ChunkEntityEnumerator(chunk.GetEnabledMask(mask), mask, chunk.Count);
            int n = 0;
            while (rows.NextEntityIndex(out _)) n++;
            Interlocked.Add(ref *Total, n);
        }
    }

    /// <summary>Chunk job that marks Started, spins until Release (or 10 s), then marks Finished.</summary>
    struct Hold : IChunkJob
    {
        public int* Started, Release, Finished, TimedOut;
        public void Execute(in ChunkView chunk, int index)
        {
            if (index != 0) return;
            Volatile.Write(ref *Started, 1);
            long end = Stopwatch.GetTimestamp() + 10 * Stopwatch.Frequency;
            while (Volatile.Read(ref *Release) == 0)
            {
                if (Stopwatch.GetTimestamp() > end) { Volatile.Write(ref *TimedOut, 1); break; }
                Thread.SpinWait(20);
            }
            Volatile.Write(ref *Finished, 1);
        }
    }

    /// <summary>Chunk job that spins for a while on its first chunk, then marks.</summary>
    struct Delay : IChunkJob
    {
        public int Ms;
        public int* Mark;
        public void Execute(in ChunkView chunk, int index)
        {
            if (index != 0) return;
            SpinFor(Ms);
            Volatile.Write(ref *Mark, 1);
        }
    }

    struct Sleepy : IParallelForJob
    {
        public int Ms;
        public int* Mark;
        public void Execute(int start, int end, int threadIndex) { SpinFor(Ms); Volatile.Write(ref *Mark, 1); }
    }

    /// <summary>
    /// n entities {Position, EnA}, n/2 {Position, EnB}, n/4 {Position}; EnA off for every third entity and for the first
    /// 700 (a whole chunk with no enabled row), EnB off for every second.
    /// </summary>
    private (Entity[] a, Entity[] b, Entity[] plain) MakeMixed(int n)
    {
        var a = new Entity[n];
        var b = new Entity[n / 2];
        var plain = new Entity[n / 4];
        fixed (Entity* p = a) World.CreateEntities(World.GetOrCreateArchetype(P, EA), p, a.Length);
        fixed (Entity* p = b) World.CreateEntities(World.GetOrCreateArchetype(P, EB), p, b.Length);
        fixed (Entity* p = plain) World.CreateEntities(World.GetOrCreateArchetype(P), p, plain.Length);
        for (int i = 0; i < a.Length; i++) if (i % 3 == 0 || i < 700) World.SetComponentEnabled<EnA>(a[i], false);
        for (int i = 0; i < b.Length; i++) if (i % 2 == 0) World.SetComponentEnabled<EnB>(b[i], false);
        return (a, b, plain);
    }

    private NativeQuery FilterQuery(int variant) => variant switch
    {
        0 => World.Query().With<Position>().With<EnA>().Build(),
        1 => World.Query().With<Position>().WithDisabled<EnA>().Build(),
        2 => World.Query().With<Position>().Without<EnA>().Build(),
        3 => World.Query().With<Position>().WithAny<EnA>().WithAny<EnB>().Build(),
        4 => World.Query().With<Position>().With<EnA>().WithOptions(QueryOptions.IgnoreEnabledState).Build(),
        5 => World.Query().With<Position>().WithPresent<EnA>().Build(),
        _ => World.Query().With<Position>().Without<EnB>().Without<EnA>().Build(),
    };

    // ------------------------------------------------------------------ enable-aware async ForEach

    [Test]
    public void AsyncForEachVisitsExactlyTheRowsTheBlockingForEachVisits([Values(0, 1, 2, 3, 4, 5, 6)] int variant, [Values(1000, 40_000)] int n)
    {
        var (a, b, plain) = MakeMixed(n);
        var q = FilterQuery(variant);
        var opts = ScheduleOptions.Threads(4, 1);

        JobHandle h = q.ScheduleForEach<Bump, Position>(new Bump(), default, opts);
        h = q.ScheduleForEachWithEntity<MarkEntity, Position>(new MarkEntity(), h, opts);
        h.Complete();
        q.ScheduleParallelForEach<Bump, Position>(new Bump(), opts);

        int expected = q.CalculateEntityCount();
        int visited = 0;
        foreach (var arr in new[] { a, b, plain })
            foreach (var e in arr)
            {
                var p = World.GetComponent<Position>(e);
                Assert.That(p.X == 0 || p.X == 2, Is.True, $"variant {variant}: entity {e} was visited by only one of async and blocking ForEach (X = {p.X})");
                if (p.X == 2)
                {
                    visited++;
                    Assert.That(p.Y, Is.EqualTo(e.Index + 1), "the async ForEachWithEntity skipped a row the ForEach visited");
                }
                else Assert.That(p.Y, Is.EqualTo(0f), "the async ForEachWithEntity visited a filtered row");
            }
        Assert.That(visited, Is.EqualTo(expected));
        Assert.That(expected, Is.GreaterThan(0));
        Assert.That(expected, Is.LessThan(a.Length + b.Length + plain.Length));
    }

    [Test]
    public void AsyncChunkJobSeesTheQuerysEnabledMask([Values(0, 1, 2, 3, 4)] int variant)
    {
        MakeMixed(3000);
        var q = FilterQuery(variant);
        using var f = new Flags();
        q.Schedule(new MaskCount { Total = f.P }, ComponentAccess.Read<Position>()).Complete();
        Assert.That(f.P[0], Is.EqualTo(q.CalculateEntityCount()));
    }

    [Test]
    public void AsyncForEachTakesBuffersAndChecksTheParameterKind()
    {
        var es = new Entity[2000];
        fixed (Entity* p = es) World.CreateEntities(World.GetOrCreateArchetype(P), p, es.Length);
        for (int i = 0; i < es.Length; i++)
        {
            var buf = World.AddBuffer<HeapElem>(es[i]);
            for (int k = 0; k <= i % 5; k++) buf.Add(new HeapElem { V = k + 1 });
        }
        var q = World.Query().With<Position>().With<HeapElem>().Build();
        q.ScheduleForEach<LengthToX, Position, DynamicBuffer<HeapElem>>(new LengthToX(), default, ScheduleOptions.Threads(4, 1)).Complete();
        for (int i = 0; i < es.Length; i++)
        {
            int m = i % 5 + 1;
            Assert.That(World.GetComponent<Position>(es[i]).X, Is.EqualTo(m * (m + 1) / 2));
        }
        var qe = World.Query().With<Elem>().Build();
        Assert.Throws<InvalidOperationException>(() => qe.ScheduleForEach<WrongKind, Elem>(new WrongKind()));
        Assert.That(World.JobsInFlight, Is.EqualTo(0));
    }

    [Test]
    public void ComponentAccessFromQueryMatchesSystemDescReadQuery()
    {
        var descs = new[]
        {
            World.Query().With<Position>().With<EnA>().Desc,
            World.Query().With<Position>().WithDisabled<EnA>().Desc,
            World.Query().With<Position>().WithPresent<EnB>().Without<Health>().Desc,
            World.Query().With<Position>().Without<EnA>().Without<Health>().Desc,
            World.Query().With<Position>().Without<EnA>().WithOptions(QueryOptions.IgnoreEnabledState).Desc,
            World.Query().WithAny<EnA>().WithAny<Health>().Without<EnB>().Desc,
        };
        foreach (var d in descs)
        {
            var access = ComponentAccess.FromQuery(d);
            var sys = default(SystemDesc).ReadQuery(d);
            Assert.That(access.WriteCount, Is.EqualTo(0));
            Assert.That(access.ReadCount, Is.EqualTo(sys.ReadCount));
            for (int i = 0; i < sys.ReadCount; i++) Assert.That(access.Reads(TypeRegistry.Get(sys.GetRead(i))), Is.True);
        }
        var plainNone = ComponentAccess.FromQuery(descs[2]);
        Assert.That(plainNone.Reads(H), Is.False, "a plain Without type is never read");
        Assert.That(plainNone.Reads(EB), Is.True, "WithPresent is read");
        Assert.That(ComponentAccess.FromQuery(descs[3]).Reads(EA), Is.True, "an enableable Without type is read (its enable bits)");
        Assert.That(ComponentAccess.FromQuery(descs[4]).Reads(EA), Is.False, "IgnoreEnabledState reads no Without type");
        Assert.That(ComponentAccess.FromQuery(descs[1]).Reads(EA), Is.True, "WithDisabled is read");
    }

    // ------------------------------------------------------------------ enable-bit sync

    [Test]
    public void SetComponentEnabledCompletesOnlyJobsThatTouchTheType()
    {
        Platform.RequireThreads();
        var a = new Entity[2000];
        fixed (Entity* p = a) World.CreateEntities(World.GetOrCreateArchetype(P, EA), p, a.Length);
        var hs = new Entity[200];
        fixed (Entity* p = hs) World.CreateEntities(World.GetOrCreateArchetype(H), p, hs.Length);
        using var f = new Flags();

        // unrelated: writes Position over a query that does not mention EnA (its archetype holds EnA, but no bit is read)
        JobHandle onPosition = World.Query().With<Position>().Build().Schedule(
            new Hold { Started = f.P, Release = f.P + 1, Finished = f.P + 2, TimedOut = f.P + 3 }, ComponentAccess.Write<Position>());
        // unrelated: the query ignores the enabled state, so its Without<EnA> reads no bit
        JobHandle ignoring = World.Query().With<Health>().Without<EnA>().WithOptions(QueryOptions.IgnoreEnabledState).Build().Schedule(
            new Hold { Started = f.P + 4, Release = f.P + 1, Finished = f.P + 5, TimedOut = f.P + 6 }, ComponentAccess.Write<Health>());
        Assert.That(SpinUntil(f.P, 5000) && SpinUntil(f.P + 4, 5000), Is.True, "the holding jobs did not start");

        // related: declared access, a WithDisabled filter, an enableable Without filter (access names other types)
        JobHandle reads = World.ScheduleParallelFor(new Sleepy { Ms = 40, Mark = f.P + 10 }, 1, ComponentAccess.Read<EnA>());
        JobHandle disabledFilter = World.Query().With<Position>().WithDisabled<EnA>().Build().Schedule(
            new Delay { Ms = 40, Mark = f.P + 11 }, ComponentAccess.Read<Velocity>());
        JobHandle withoutFilter = World.Query().With<Health>().Without<EnA>().Build().Schedule(
            new Delay { Ms = 40, Mark = f.P + 12 }, ComponentAccess.Read<TagA>());

        World.SetComponentEnabled<EnA>(a[5], false);

        Assert.That(reads.IsCompleted && f.P[10] == 1, Is.True, "a job reading EnA was not completed");
        Assert.That(disabledFilter.IsCompleted && f.P[11] == 1, Is.True, "a job filtering on disabled EnA was not completed");
        Assert.That(withoutFilter.IsCompleted && f.P[12] == 1, Is.True, "a job filtering on Without<EnA> was not completed");
        Assert.That(onPosition.IsCompleted, Is.False, "SetComponentEnabled waited for a job on Position");
        Assert.That(ignoring.IsCompleted, Is.False, "SetComponentEnabled waited for a job that ignores enable bits");

        World.SetComponentEnabled<EnA>(a[6], false); // cached: no job touches EnA now
        Assert.That(onPosition.IsCompleted, Is.False);
        Volatile.Write(ref f.P[1], 1);
        World.CompleteAllJobs();
        Assert.That(f.P[3] + f.P[6], Is.EqualTo(0), "a holding job timed out");
        Assert.That(World.IsComponentEnabled<EnA>(a[5]) || World.IsComponentEnabled<EnA>(a[6]), Is.False);
        EnableInvariants.Check(World);
    }

    [Test]
    public void AsyncForEachRacesNoEnableToggleFromTheMainThread()
    {
        // the job reads EnA's bits through its filter; every toggle from the main thread completes it first, so each
        // ForEach sees one consistent state
        var a = new Entity[20_000];
        fixed (Entity* p = a) World.CreateEntities(World.GetOrCreateArchetype(P, EA), p, a.Length);
        var q = World.Query().With<Position>().With<EnA>().Build();
        var opts = ScheduleOptions.Threads(4, 1);
        int enabled = a.Length;
        for (int round = 0; round < 20; round++)
        {
            JobHandle h = q.ScheduleForEach<Bump, Position>(new Bump(), default, opts);
            World.SetComponentEnabled<EnA>(a[round * 7], false);
            Assert.That(h.IsCompleted, Is.True);
            enabled--;
        }
        World.CompleteAllJobs();
        float total = 0;
        foreach (var e in a) total += World.GetComponent<Position>(e).X;
        // round r visits the entities still enabled before its toggle: 20000 - r
        float expected = 0;
        for (int r = 0; r < 20; r++) expected += a.Length - r;
        Assert.That(total, Is.EqualTo(expected));
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(enabled));
    }

    [Test]
    public void CommandBufferInPlaceCommandsCompleteOnlyJobsOnTheirType()
    {
        Platform.RequireThreads();
        var a = new Entity[1000];
        fixed (Entity* p = a) World.CreateEntities(World.GetOrCreateArchetype(P, EA), p, a.Length);
        for (int i = 0; i < 10; i++) World.AddBuffer<Elem>(a[i]);
        using var f = new Flags();
        JobHandle onPosition = World.Query().With<Position>().Build().Schedule(
            new Hold { Started = f.P, Release = f.P + 1, Finished = f.P + 2, TimedOut = f.P + 3 }, ComponentAccess.Write<Position>());
        Assert.That(SpinUntil(f.P, 5000), Is.True);
        JobHandle onEnA = World.ScheduleParallelFor(new Sleepy { Ms = 40, Mark = f.P + 10 }, 1, ComponentAccess.Read<EnA>());
        JobHandle onElem = World.ScheduleParallelFor(new Sleepy { Ms = 40, Mark = f.P + 11 }, 1, ComponentAccess.Read(EL));

        var ecb = World.CreateCommandBuffer();
        ecb.SetComponentEnabled<EnA>(a[3], false);
        for (int k = 0; k < 20; k++) ecb.AppendToBuffer(a[4], new Elem(k)); // grows past the inline capacity
        ecb.Playback(ref World);
        ecb.Dispose();

        Assert.That(onEnA.IsCompleted && f.P[10] == 1, Is.True, "SetComponentEnabled playback did not complete the job on EnA");
        Assert.That(onElem.IsCompleted && f.P[11] == 1, Is.True, "AppendToBuffer playback did not complete the job on the buffer");
        Assert.That(onPosition.IsCompleted, Is.False, "in-place playback waited for a job on another type of the same archetype");

        // a structural command on the same entities still completes the job on its archetype
        var ecb2 = World.CreateCommandBuffer();
        ecb2.AddComponent(a[3], ComponentType<TagA>.Value);
        ecb2.SetComponentEnabled<EnA>(a[3], true);
        Volatile.Write(ref f.P[1], 1); // let it finish once the playback waits for it
        ecb2.Playback(ref World);
        ecb2.Dispose();
        Assert.That(onPosition.IsCompleted, Is.True);
        Assert.That(f.P[3], Is.EqualTo(0));
        Assert.That(World.IsComponentEnabled<EnA>(a[3]), Is.True);
        Assert.That(World.GetBuffer<Elem>(a[4]).Length, Is.EqualTo(20));
        EnableInvariants.Check(World);
    }

    // ------------------------------------------------------------------ buffer sync

    [Test]
    public void GetBufferCompletesOnlyJobsOnTheBufferType()
    {
        Platform.RequireThreads();
        var es = new Entity[3000];
        fixed (Entity* p = es) World.CreateEntities(World.GetOrCreateArchetype(P), p, es.Length);
        for (int i = 0; i < es.Length; i++)
        {
            var b = World.AddBuffer<HeapElem>(es[i]);
            b.Add(new HeapElem { V = 1 });
            b.Add(new HeapElem { V = 2 });
        }
        var hs = new Entity[100];
        fixed (Entity* p = hs) World.CreateEntities(World.GetOrCreateArchetype(H), p, hs.Length);
        using var f = new Flags();
        JobHandle onHealth = World.Query().With<Health>().Build().Schedule(
            new Hold { Started = f.P, Release = f.P + 1, Finished = f.P + 2, TimedOut = f.P + 3 }, ComponentAccess.Write<Health>());
        Assert.That(SpinUntil(f.P, 5000), Is.True);

        var q = World.Query().With<Position>().With<HeapElem>().Build();
        for (int round = 0; round < 10; round++)
        {
            // the ForEach reads every buffer's heap block; growing one reallocates it, so GetBuffer completes the job first
            JobHandle h = q.ScheduleForEach<LengthToX, Position, DynamicBuffer<HeapElem>>(new LengthToX(), default, ScheduleOptions.Threads(4, 1));
            var buf = World.GetBuffer<HeapElem>(es[round]);
            Assert.That(h.IsCompleted, Is.True, "GetBuffer did not complete the job reading the buffers");
            for (int k = 0; k < 100; k++) buf.Add(new HeapElem { V = 0 });
            buf.TrimExcess();
        }
        Assert.That(onHealth.IsCompleted, Is.False, "GetBuffer waited for a job on another type");
        Volatile.Write(ref f.P[1], 1);
        World.CompleteAllJobs();
        Assert.That(f.P[3], Is.EqualTo(0));
        foreach (var e in es) Assert.That(World.GetComponent<Position>(e).X, Is.EqualTo(3f));
    }

    [Test]
    public void DestroyAllOnAFilteredQueryCompletesItsJobsFirst()
    {
        var (a, _, _) = MakeMixed(3000);
        using var f = new Flags();
        var q = World.Query().With<Position>().With<EnA>().Build();
        int before = World.EntityCount, matching = q.CalculateEntityCount();
        // the job writes EnA (it could flip bits the destroy reads); access names EnA only
        JobHandle h = World.ScheduleParallelFor(new Sleepy { Ms = 40, Mark = f.P }, 1, ComponentAccess.Write<EnA>());
        q.DestroyAll();
        Assert.That(h.IsCompleted && f.P[0] == 1, Is.True);
        Assert.That(World.EntityCount, Is.EqualTo(before - matching));
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(0));
        int alive = 0;
        foreach (var e in a) if (World.Exists(e)) alive++;
        Assert.That(alive, Is.EqualTo(a.Length - matching));
        EnableInvariants.Check(World);
    }
}
