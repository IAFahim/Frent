namespace Frent.Native.Tests;

public unsafe class MemoryTests
{
    [Test]
    public void DisposeFreesEverything()
    {
        long before = NativeAllocator.DefaultLiveBytes;
        long blocksBefore = NativeAllocator.DefaultLiveBlocks;
        var w = NativeWorld.Create(16);
        Assert.That(NativeAllocator.DefaultLiveBytes, Is.GreaterThan(before));
        var es = new List<Entity>();
        for (int i = 0; i < 20_000; i++) es.Add(w.CreateEntity(new Position(i, 0, 0), new Velocity()));
        for (int i = 0; i < 5_000; i++) w.AddComponent(es[i], new Health(i));
        for (int i = 0; i < 2_000; i++) w.AddComponent<TagA>(es[i]);
        for (int i = 0; i < 3_000; i++) w.DestroyEntity(es[i * 5]);
        w.CreateEntities(w.GetOrCreateArchetype(ComponentType<Mat4>.Value), 10_000);
        _ = w.Query().With<Position>().Build().CalculateEntityCount();
        _ = w.Query().With<Position>().Without<TagA>().Build().UpdateChunkCache();
        var ecb = w.CreateCommandBuffer();
        var pw = ecb.AsParallelWriter();
        for (int i = 0; i < 10_000; i++) pw.CreateEntity(i, w.GetOrCreateArchetype(ComponentType<Health>.Value));
        Assert.That(NativeAllocator.DefaultLiveBytes, Is.GreaterThan(before + 1_000_000));
        ecb.Playback(ref w);
        ecb.Dispose();
        w.DestroyEntities(w.Query().Build());
        w.Dispose();
        Assert.That(w.IsCreated, Is.False);
        Assert.That(NativeAllocator.DefaultLiveBytes, Is.EqualTo(before));
        Assert.That(NativeAllocator.DefaultLiveBlocks, Is.EqualTo(blocksBefore));
    }

    [Test]
    public void DisposeWithLiveEntitiesAndTrim()
    {
        long before = NativeAllocator.DefaultLiveBytes;
        var w = NativeWorld.Create();
        w.CreateEntities(w.GetOrCreateArchetype(ComponentType<Position>.Value), 100_000);
        w.DestroyEntities(w.Query().Build());
        w.TrimFreeChunks();
        w.CreateEntities(w.GetOrCreateArchetype(ComponentType<Position>.Value), 1000);
        w.Dispose();
        Assert.That(NativeAllocator.DefaultLiveBytes, Is.EqualTo(before));
    }

    [Test]
    public void CustomAllocatorIsUsed()
    {
        long before = NativeAllocator.DefaultLiveBytes;
        var a = NativeAllocator.Default; // same functions, proves the parameterized path
        var w = NativeWorld.Create(64, a);
        Assert.That((nint)w.Allocator.Allocate, Is.EqualTo((nint)a.Allocate));
        w.CreateEntity(new Position());
        w.Dispose();
        Assert.That(NativeAllocator.DefaultLiveBytes, Is.EqualTo(before));
        Assert.Throws<ArgumentException>(() => NativeWorld.Create(64, default));
    }

    // A custom allocator may route blocks by (size, alignment), as the Unity glue's huge-page allocator routes 2 MiB-aligned
    // requests to another allocator; that only works if the core frees every block with the size and alignment it
    // allocated it with. NativeMemory.AlignedFree and UnsafeUtility.Free ignore both, so nothing else catches a mismatch.
    private static readonly Dictionary<nint, (nuint Size, nuint Align)> s_tracked = new();
    private static readonly List<string> s_mismatches = new();
    private static int s_hugeAligned;

    [System.Runtime.InteropServices.UnmanagedCallersOnly(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
    private static void* TrackedAlloc(nuint size, nuint align)
    {
        void* p = NativeAllocator.Default.Allocate(size, align);
        lock (s_tracked)
        {
            s_tracked[(nint)p] = (size, align);
            if (align >= 2 * 1024 * 1024) s_hugeAligned++;
        }
        return p;
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
    private static void TrackedFree(void* p, nuint size, nuint align)
    {
        lock (s_tracked)
        {
            if (!s_tracked.Remove((nint)p, out var allocated))
                s_mismatches.Add($"free of an unknown block ({size} bytes, alignment {align})");
            else if (allocated.Size != size || allocated.Align != align)
                s_mismatches.Add($"allocated {allocated.Size} bytes aligned {allocated.Align}, freed as {size} aligned {align}");
        }
        NativeAllocator.Default.Free(p, size, align);
    }

    [Test]
    public void EveryFreeMatchesTheSizeAndAlignmentOfItsAllocation()
    {
        lock (s_tracked) { s_tracked.Clear(); s_mismatches.Clear(); s_hugeAligned = 0; }
        NativeAllocator tracking;
        tracking.Allocate = &TrackedAlloc;
        tracking.Free = &TrackedFree;
        var w = NativeWorld.Create(16, tracking);
        var arch = w.GetOrCreateArchetype(ComponentType<Position>.Value);
        // 700,000 rows: 2 MiB chunk slabs, an entity table and a free stack of more than 2 MiB (both 2 MiB aligned).
        w.CreateEntities(arch, 700_000);
        var all = w.Query().Build();
        for (int i = 0; i < 1000; i++) w.CreateEntity(new Position(i, 0, 0), new Velocity());
        w.DestroyEntities(all);
        w.TrimFreeChunks();
        w.CreateEntities(arch, 50_000);
        var ecb = w.CreateCommandBuffer();
        for (int i = 0; i < 1000; i++) ecb.CreateEntity(arch);
        ecb.Playback(ref w);
        ecb.Dispose();
        w.Dispose();
        lock (s_tracked)
        {
            Assert.That(s_hugeAligned, Is.GreaterThan(2), "the test reaches the 2 MiB-aligned slabs and tables");
            Assert.That(s_mismatches, Is.Empty);
            Assert.That(s_tracked, Is.Empty, "every block was freed");
        }
    }
}

public unsafe class AllocationTests : WorldTest
{
    struct Move : IForEach<Position, Velocity>
    {
        public void Execute(ref Position p, ref Velocity v) { p.X += v.X; }
    }

    struct MoveE : IForEachWithEntity<Position, Velocity>
    {
        public void Execute(Entity e, ref Position p, ref Velocity v) { p.X += v.X; }
    }

    struct ChunkMove : IChunkJob
    {
        public ComponentType P, V;
        public void Execute(in ChunkView chunk, int index)
        {
            var p = chunk.GetComponents<Position>(P);
            var v = chunk.GetComponents<Velocity>(V);
            for (int i = 0; i < chunk.Count; i++) p[i].X += v[i].X;
        }
    }

    private static long Measure(Action a)
    {
        a(); // warm (JIT, first-time pools)
        a();
        long before = GC.GetAllocatedBytesForCurrentThread();
        a();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    [Test]
    public void HotPathsDoNotAllocate()
    {
        var w = World;
        var arch = w.GetOrCreateArchetype(ComponentType<Position>.Value, ComponentType<Velocity>.Value);
        var handles = new Entity[5000];
        var q = w.Query().With<Position>().With<Velocity>().Build();
        var lookup = w.GetComponentLookup<Position>();
        var ecb = w.CreateCommandBuffer();
        try
        {
            Assert.That(Measure(() =>
            {
                for (int i = 0; i < handles.Length; i++) handles[i] = w.CreateEntity(new Position(i, 0, 0), new Velocity(1, 1, 1));
            }), Is.EqualTo(0), "CreateEntity<T1,T2>");

            Assert.That(Measure(() =>
            {
                for (int i = 0; i < handles.Length; i++) w.AddComponent(handles[i], new Health(i));
                for (int i = 0; i < handles.Length; i++) w.AddComponent<TagA>(handles[i]);
                for (int i = 0; i < handles.Length; i++) w.RemoveComponent<Health>(handles[i]);
                for (int i = 0; i < handles.Length; i++) w.RemoveComponent<TagA>(handles[i]);
            }), Is.EqualTo(0), "Add/Remove");

            float sink = 0;
            Assert.That(Measure(() =>
            {
                for (int i = 0; i < handles.Length; i++) sink += w.GetComponent<Position>(handles[i]).X;
                for (int i = 0; i < handles.Length; i++) sink += w.HasComponent<Velocity>(handles[i]) ? 1 : 0;
                for (int i = 0; i < handles.Length; i++) w.SetComponent(handles[i], new Velocity(2, 2, 2));
                for (int i = 0; i < handles.Length; i++) sink += lookup[handles[i]].Y;
                for (int i = 0; i < handles.Length; i++) sink += lookup.TryGetComponent(handles[i], out var p) ? p.Z : 0;
            }), Is.EqualTo(0), "Get/Has/Set/Lookup");

            Assert.That(Measure(() =>
            {
                var job = new Move();
                q.ForEach<Move, Position, Velocity>(ref job);
                var job2 = new MoveE();
                q.ForEachWithEntity<MoveE, Position, Velocity>(ref job2);
                var cj = new ChunkMove { P = ComponentType<Position>.Value, V = ComponentType<Velocity>.Value };
                q.RunChunks(ref cj);
                foreach (var chunk in q.GetChunkIterator()) sink += chunk.Count;
                sink += q.CalculateEntityCount();
            }), Is.EqualTo(0), "iteration");

            // a small query runs inline, or on helpers that are still awake from a call just before (see ScheduleOptions):
            // warm the split path too, so the one-time runner and worker-pool setup is not counted
            q.ScheduleParallel(new ChunkMove { P = ComponentType<Position>.Value, V = ComponentType<Velocity>.Value }, ScheduleOptions.Threads(2, 1));
            long parallelBytes = Measure(() =>
            {
                q.ScheduleParallel(new ChunkMove { P = ComponentType<Position>.Value, V = ComponentType<Velocity>.Value });
            });
            if (ParallelRunnerInfo.AllocationFree)
                Assert.That(parallelBytes, Is.EqualTo(0), "ScheduleParallel (calling thread)");
            else
                Assert.That(parallelBytes, Is.LessThanOrEqualTo(64 * Environment.ProcessorCount), "netstandard2.1: one thread-pool callback per helper");

            var pw = ecb.AsParallelWriter();
            var hp = ComponentType<Health>.Value;
            // warm block allocation path once, then measure recording into existing + new blocks
            Assert.That(Measure(() =>
            {
                for (int i = 0; i < handles.Length; i++)
                {
                    ecb.SetComponent(handles[i], new Position(1, 1, 1));
                    pw.AddComponent(i, handles[i], hp, new Health(i));
                    pw.CreateEntity(i, arch);
                }
                ecb.Clear();
            }), Is.EqualTo(0), "ECB record");

            Assert.That(Measure(() =>
            {
                for (int i = 0; i < handles.Length; i++) w.DestroyEntity(handles[i]);
                for (int i = 0; i < handles.Length; i++) handles[i] = w.CreateEntity(new Position(i, 0, 0), new Velocity(1, 1, 1));
                fixed (Entity* p = handles) w.CreateEntities(arch, p, handles.Length);
                w.DestroyEntities(q);
                for (int i = 0; i < handles.Length; i++) handles[i] = w.CreateEntity(new Position(i, 0, 0), new Velocity(1, 1, 1));
            }), Is.EqualTo(0), "Destroy/bulk create/bulk destroy");
            GC.KeepAlive(sink);
        }
        finally { ecb.Dispose(); }
    }
}
