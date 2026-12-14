namespace Frent.Native.Tests;

[InternalBufferCapacity(4)] public struct Elem : IBufferElementData { public int V; public Elem(int v) => V = v; }
public struct BigElem : IBufferElementData { public long A, B; }
[InternalBufferCapacity(0)] public struct HeapElem : IBufferElementData { public int V; }
[InternalBufferCapacity(2)] public struct EnElem : IBufferElementData, IEnableableComponent { public int V; }

public unsafe class BufferTests : WorldTest
{
    [Test]
    public void TypesHaveBufferLayout()
    {
        var t = ComponentType<Elem>.Value;
        Assert.That(t.IsBuffer, Is.True);
        Assert.That(t.BufferElementSize, Is.EqualTo(4));
        Assert.That(t.BufferInlineCapacity, Is.EqualTo(4));
        Assert.That(t.Size, Is.EqualTo(32));
        Assert.That(ComponentType<BigElem>.Value.BufferInlineCapacity, Is.EqualTo(8), "default: 128 bytes of elements");
        Assert.That(ComponentType<HeapElem>.Value.Size, Is.EqualTo(16));
        Assert.That(ComponentType<DynamicBuffer<Elem>>.Value, Is.EqualTo(t), "DynamicBuffer<E> names the same component");
        Assert.That(ComponentType<EnElem>.Value.IsEnableable && ComponentType<EnElem>.Value.IsBuffer, Is.True);
    }

    [Test]
    public void AddGrowSpillShrink()
    {
        var e = World.CreateEntity(new Position());
        var b = World.AddBuffer<Elem>(e);
        Assert.That(b.Length, Is.EqualTo(0));
        Assert.That(b.Capacity, Is.EqualTo(4));
        for (int i = 0; i < 4; i++) b.Add(new Elem(i));
        Assert.That(b.IsInline, Is.True);
        long before = NativeAllocator.DefaultLiveBytes;
        b.Add(new Elem(4));
        Assert.That(b.IsInline, Is.False);
        Assert.That(NativeAllocator.DefaultLiveBytes, Is.GreaterThan(before));
        for (int i = 5; i < 100; i++) b.Add(new Elem(i));
        Assert.That(b.Length, Is.EqualTo(100));
        for (int i = 0; i < 100; i++) Assert.That(b[i].V, Is.EqualTo(i));

        b.RemoveAt(0);
        Assert.That(b[0].V, Is.EqualTo(1));
        b.RemoveAtSwapBack(0);
        Assert.That(b[0].V, Is.EqualTo(99));
        b.Insert(1, new Elem(-5));
        Assert.That(b[1].V, Is.EqualTo(-5));
        Assert.That(b[2].V, Is.EqualTo(2));
        b.RemoveRange(1, 2);
        Assert.That(b[1].V, Is.EqualTo(3));
        Assert.That(b.Length, Is.EqualTo(97));

        b.ResizeUninitialized(3);
        b.TrimExcess();
        Assert.That(b.IsInline, Is.True, "fits inline again");
        Assert.That(NativeAllocator.DefaultLiveBytes, Is.EqualTo(before));
        Assert.That(new[] { b[0].V, b[1].V, b[2].V }, Is.EqualTo(new[] { 99, 3, 4 }));
        b.Resize(6);
        Assert.That(b[5].V, Is.EqualTo(0));
        Elem* p = b.AsPointer();
        p[0].V = 1234;
        Assert.That(World.GetBuffer<Elem>(e)[0].V, Is.EqualTo(1234));
        b.Clear();
        Assert.That(World.GetBuffer<Elem>(e).Length, Is.EqualTo(0));
    }

    [Test]
    public void MovesCopyTheHeaderNotTheHeap()
    {
        var a = World.CreateEntity(new Position(1, 0, 0));
        var inl = World.CreateEntity(new Position(2, 0, 0));
        var ba = World.AddBuffer<Elem>(a);
        for (int i = 0; i < 50; i++) ba.Add(new Elem(i));
        Elem* heap = ba.AsPointer();
        World.AddBuffer<Elem>(inl).Add(new Elem(7));

        World.AddComponent(a, new Health(3));       // move
        World.AddComponent<TagA>(a);                // move
        World.RemoveComponent<Position>(a);         // move
        World.AddComponent(inl, new Health(3));
        World.DestroyEntity(World.CreateEntity(new Position()));

        var b = World.GetBuffer<Elem>(a);
        Assert.That(b.AsPointer() == heap, Is.True, "heap block stays put");
        for (int i = 0; i < 50; i++) Assert.That(b[i].V, Is.EqualTo(i));
        Assert.That(World.GetBuffer<Elem>(inl).Length, Is.EqualTo(1));
        Assert.That(World.GetBuffer<Elem>(inl)[0].V, Is.EqualTo(7));
    }

    [Test]
    public void SwapBackMovesBuffersBetweenRows()
    {
        var es = new List<Entity>();
        for (int i = 0; i < 2000; i++)
        {
            var e = World.CreateEntity(new Position(i, 0, 0));
            var b = World.AddBuffer<Elem>(e);
            for (int k = 0; k < i % 9; k++) b.Add(new Elem(i * 100 + k));
            es.Add(e);
        }
        for (int i = 0; i < 2000; i += 3) World.DestroyEntity(es[i]);
        for (int i = 0; i < 2000; i++)
        {
            if (i % 3 == 0) continue;
            var b = World.GetBuffer<Elem>(es[i]);
            Assert.That(b.Length, Is.EqualTo(i % 9));
            for (int k = 0; k < b.Length; k++) Assert.That(b[k].V, Is.EqualTo(i * 100 + k));
        }
    }

    [Test]
    public void RemovingOrDestroyingFreesTheHeap()
    {
        // grow the entity free stack first, so destroying does not allocate
        var warm = new Entity[64];
        for (int i = 0; i < warm.Length; i++) warm[i] = World.CreateEntity(new Position());
        foreach (var w in warm) World.DestroyEntity(w);
        long baseline = NativeAllocator.DefaultLiveBytes;
        var e = World.CreateEntity(new Position());
        var b = World.AddBuffer<HeapElem>(e);
        long afterAdd = NativeAllocator.DefaultLiveBytes;
        b.Add(default);
        Assert.That(NativeAllocator.DefaultLiveBytes, Is.GreaterThan(afterAdd));
        World.RemoveComponent<HeapElem>(e);
        Assert.That(NativeAllocator.DefaultLiveBytes, Is.EqualTo(afterAdd));
        var e2 = World.CreateEntity(new Position());
        World.AddBuffer<HeapElem>(e2).Add(default);
        World.DestroyEntity(e2);
        Assert.That(NativeAllocator.DefaultLiveBytes, Is.EqualTo(afterAdd));
        _ = baseline;
        // and the world frees what is still alive (checked by the teardown leak assert)
        for (int i = 0; i < 100; i++) World.AddBuffer<BigElem>(World.CreateEntity(new Position())).ResizeUninitialized(40);
    }

    [Test]
    public void BulkByQueryFreesAndAdds()
    {
        var es = new List<Entity>();
        for (int i = 0; i < 3000; i++)
        {
            var e = World.CreateEntity(new Position(i, 0, 0));
            World.AddBuffer<Elem>(e).ResizeUninitialized(i % 11);
            es.Add(e);
        }
        Elem* heap = World.GetBuffer<Elem>(es[10]).AsPointer();
        var q = World.Query().With<Position>().Build();
        World.AddComponent(q, new Health(1));                     // copy runs: buffers move with their header
        for (int i = 0; i < 3000; i += 97) Assert.That(World.GetBuffer<Elem>(es[i]).Length, Is.EqualTo(i % 11));
        Assert.That(World.GetBuffer<Elem>(es[10]).AsPointer() == heap, Is.True, "the heap block is not copied");
        World.RemoveComponent<Elem>(q);                           // frees the spilled blocks
        Assert.That(World.HasBuffer<Elem>(es[5]), Is.False);
        World.AddComponent<Elem>(q);                              // bulk add: empty buffers
        Assert.That(World.GetBuffer<Elem>(es[5]).Length, Is.EqualTo(0));
        World.GetBuffer<Elem>(es[5]).ResizeUninitialized(30);
        World.DestroyEntities(q);
        Assert.That(World.EntityCount, Is.EqualTo(0));
        Assert.Throws<InvalidOperationException>(() => World.AddComponent(q, new Elem(1)));
    }

    [Test]
    public void ForEachTakesDynamicBuffer()
    {
        var es = new Entity[3000];
        for (int i = 0; i < es.Length; i++)
        {
            es[i] = World.CreateEntity(new Health(i));
            World.AddBuffer<Elem>(es[i]);
        }
        var q = World.Query().With<Health>().With<Elem>().Build();
        var job = new AppendHealth();
        q.ForEach<AppendHealth, Health, DynamicBuffer<Elem>>(ref job);
        q.ScheduleParallelForEach<AppendHealth, Health, DynamicBuffer<Elem>>(new AppendHealth(), ScheduleOptions.Threads(4, 1));
        var withE = new CountWithEntity();
        q.ForEachWithEntity<CountWithEntity, DynamicBuffer<Elem>>(ref withE);
        Assert.That(withE.Total, Is.EqualTo(2 * es.Length));
        for (int i = 0; i < es.Length; i++)
        {
            var b = World.GetBuffer<Elem>(es[i]);
            Assert.That(b.Length, Is.EqualTo(2));
            Assert.That(b[0].V, Is.EqualTo(i));
            Assert.That(b[1].V, Is.EqualTo(i));
        }
        Assert.Throws<InvalidOperationException>(() =>
        {
            var bad = new BadElem();
            q.ForEach<BadElem, Elem>(ref bad);
        });
    }

    [Test]
    public void LookupAndAccessorFromParallelJobs()
    {
        var es = new Entity[20_000];
        var arch = World.GetOrCreateArchetype(ComponentType<Position>.Value, ComponentType<Elem>.Value);
        World.CreateEntities(arch, es.AsSpan());
        var q = World.Query().With<Position>().With<Elem>().Build();
        var job = new FillViaLookup { Lookup = World.GetBufferLookup<Elem>() };
        q.ScheduleParallelForEachWithEntity<FillViaLookup, Position>(job, ScheduleOptions.Threads(4, 1));
        q.ScheduleParallel(new AppendViaAccessor { ElemType = ComponentType<Elem>.Value }, ScheduleOptions.Threads(4, 1));
        var ro = World.GetBufferLookup<Elem>(readOnly: true);
        foreach (var e in es)
        {
            Assert.That(ro.TryGetBuffer(e, out var b), Is.True);
            Assert.That(b.Length, Is.EqualTo(e.Index % 13 + 1));
            for (int k = 0; k < b.Length - 1; k++) Assert.That(b[k].V, Is.EqualTo(e.Index + k));
            Assert.That(b[b.Length - 1].V, Is.EqualTo(-1));
        }
        Assert.That(ro.HasBuffer(Entity.Null), Is.False);
    }

    [Test]
    public void CommandBufferAddsAndAppends()
    {
        var e = World.CreateEntity(new Position());
        var withBuf = World.CreateEntity(new Position());
        World.AddBuffer<Elem>(withBuf).ResizeUninitialized(20);
        var ecb = World.CreateCommandBuffer();
        try
        {
            ecb.AddBuffer<Elem>(e);
            for (int i = 0; i < 10; i++) ecb.AppendToBuffer(e, new Elem(i));
            var d = ecb.CreateEntity(World.GetOrCreateArchetype(ComponentType<Health>.Value));
            ecb.AddBuffer<Elem>(d);
            ecb.AppendToBuffer(d, new Elem(42));
            // remove then add again: old elements and heap go away, later appends stay
            ecb.AppendToBuffer(withBuf, new Elem(-1));
            ecb.RemoveComponent<Elem>(withBuf);
            ecb.AddBuffer<Elem>(withBuf);
            ecb.AppendToBuffer(withBuf, new Elem(5));
            ecb.Playback(ref World);
            var b = World.GetBuffer<Elem>(e);
            Assert.That(b.Length, Is.EqualTo(10));
            for (int i = 0; i < 10; i++) Assert.That(b[i].V, Is.EqualTo(i));
            var created = World.Query().With<Health>().With<Elem>().Build();
            Assert.That(created.CalculateEntityCount(), Is.EqualTo(1));
            var it = created.GetChunkIterator(); it.MoveNext();
            var acc = it.Current.GetBufferAccessor<Elem>(ComponentType<Elem>.Value);
            Assert.That(acc[0].Length, Is.EqualTo(1));
            Assert.That(acc[0][0].V, Is.EqualTo(42));
            var wb = World.GetBuffer<Elem>(withBuf);
            Assert.That(wb.Length, Is.EqualTo(1));
            Assert.That(wb[0].V, Is.EqualTo(5));

            // append-only buffers play in place, also from parallel writers
            var w = ecb.AsParallelWriter();
            for (int k = 0; k < 5; k++) w.AppendToBuffer(k, e, ComponentType<Elem>.Value, new Elem(100 + k));
            ecb.Playback(ref World);
            b = World.GetBuffer<Elem>(e);
            Assert.That(b.Length, Is.EqualTo(15));
            Assert.That(b[14].V, Is.EqualTo(104));

            Assert.Throws<InvalidOperationException>(() => ecb.AddComponent(e, new Elem(1)));
            Assert.Throws<InvalidOperationException>(() => ecb.SetComponent(e, new Elem(1)));
            ecb.AppendToBuffer(World.CreateEntity(new Position()), new Elem(1));
            Assert.Throws<InvalidOperationException>(() => ecb.Playback(ref World), "the entity has no buffer");
        }
        finally { ecb.Dispose(); }
    }

    [Test]
    public void PlainAccessorsRejectBuffers()
    {
        var e = World.CreateEntity(new Position());
        World.AddBuffer<Elem>(e);
        Assert.Throws<InvalidOperationException>(() => World.GetComponent<Elem>(e));
        Assert.Throws<InvalidOperationException>(() => World.SetComponent(e, new Elem(1)));
        Assert.Throws<InvalidOperationException>(() => World.AddComponent(e, new Elem(1)));
        Assert.Throws<InvalidOperationException>(() => World.CreateEntity(new Elem(1)));
        Assert.Throws<ArgumentException>(() => World.GetComponentLookup<Elem>());
        Assert.Throws<InvalidOperationException>(() => World.GetBuffer<Position>(e));
    }

    [Test]
    public void EnableableBuffer()
    {
        var es = new Entity[100];
        for (int i = 0; i < es.Length; i++)
        {
            es[i] = World.CreateEntity(new Position());
            World.AddBuffer<EnElem>(es[i]).Add(new EnElem { V = i });
        }
        var lookup = World.GetBufferLookup<EnElem>();
        for (int i = 0; i < es.Length; i += 4) lookup.SetBufferEnabled(es[i], false);
        Assert.That(lookup.IsBufferEnabled(es[0]), Is.False);
        Assert.That(lookup.IsBufferEnabled(es[1]), Is.True);
        var q = World.Query().With<EnElem>().Build();
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(75));
        var job = new SumEnElem();
        q.ForEach<SumEnElem, DynamicBuffer<EnElem>>(ref job);
        Assert.That(job.Count, Is.EqualTo(75));
        EnableInvariants.Check(World);
    }

    private struct AppendHealth : IForEach<Health, DynamicBuffer<Elem>>
    {
        public void Execute(ref Health h, ref DynamicBuffer<Elem> b) => b.Add(new Elem(h.Value));
    }

    private struct CountWithEntity : IForEachWithEntity<DynamicBuffer<Elem>>
    {
        public int Total;
        public void Execute(Entity e, ref DynamicBuffer<Elem> b) => Total += b.Length;
    }

    private struct BadElem : IForEach<Elem>
    {
        public void Execute(ref Elem e) { }
    }

    private struct SumEnElem : IForEach<DynamicBuffer<EnElem>>
    {
        public int Count;
        public void Execute(ref DynamicBuffer<EnElem> b) => Count += b.Length;
    }

    private struct FillViaLookup : IForEachWithEntity<Position>
    {
        public BufferLookup<Elem> Lookup;
        public void Execute(Entity e, ref Position p)
        {
            var b = Lookup[e];
            for (int k = 0; k < e.Index % 13; k++) b.Add(new Elem(e.Index + k));
        }
    }

    private struct AppendViaAccessor : IChunkJob
    {
        public ComponentType ElemType;
        public void Execute(in ChunkView chunk, int chunkIndexInQuery)
        {
            var acc = chunk.GetBufferAccessor<Elem>(ElemType);
            for (int i = 0; i < chunk.Count; i++) acc[i].Add(new Elem(-1));
        }
    }
}
