namespace Frent.Native.Tests;

public unsafe class ChangeVersionTests : WorldTest
{
    struct Touch : IForEach<Health> { public void Execute(ref Health h) => h.Value++; }

    private static ChunkView ChunkOf(NativeWorld w, Entity e)
    {
        var arch = w.GetArchetype(e);
        for (int c = 0; c < arch.ChunkCount; c++)
        {
            var ch = arch.GetChunk(c);
            for (int i = 0; i < ch.Count; i++) if (ch.Entities[i] == e) return ch;
        }
        throw new Exception("not found");
    }

    [Test]
    public void CreationSetsVersion()
    {
        Assert.That(World.GlobalVersion, Is.EqualTo(1u));
        var e = World.CreateEntity(new Health(1), new Position());
        var ch = ChunkOf(World, e);
        Assert.That(ch.GetChangeVersion(ComponentType<Health>.Value), Is.EqualTo(1u));
        Assert.That(ch.DidChange(ComponentType<Health>.Value, 0), Is.True);
        Assert.That(ch.DidChange(ComponentType<Health>.Value, 1), Is.False);
        Assert.That(ch.DidChange(ComponentType<Velocity>.Value, 0), Is.False, "absent type never changed");
    }

    [Test]
    public void SetComponentAndForEachBumpOnlyTouchedColumns()
    {
        var e = World.CreateEntity(new Health(1), new Position());
        World.IncrementVersion();
        uint since = World.GlobalVersion - 1;
        World.IncrementVersion(); // now 3
        var ch = ChunkOf(World, e);
        Assert.That(ch.DidChange(ComponentType<Health>.Value, since), Is.False);

        World.SetComponent(e, new Health(5));
        Assert.That(ch.DidChange(ComponentType<Health>.Value, since), Is.True);
        Assert.That(ch.DidChange(ComponentType<Position>.Value, since), Is.False);

        World.IncrementVersion();
        uint since2 = World.GlobalVersion - 1;
        Assert.That(ch.DidChange(ComponentType<Health>.Value, since2), Is.False);
        var job = new Touch();
        World.Query().With<Health>().Build().ForEach<Touch, Health>(ref job);
        Assert.That(ch.DidChange(ComponentType<Health>.Value, since2), Is.True);
        Assert.That(ch.DidChange(ComponentType<Position>.Value, since2), Is.False);
    }

    [Test]
    public void MarkChangedAndStructuralChanges()
    {
        var e = World.CreateEntity(new Health(1));
        var other = World.CreateEntity(new Health(2));
        for (int i = 0; i < 5; i++) World.IncrementVersion();
        var ch = ChunkOf(World, e);
        ch.MarkChanged(ComponentType<Health>.Value, 3);
        Assert.That(ch.GetChangeVersion(ComponentType<Health>.Value), Is.EqualTo(3u));
        // destroying e swaps `other` into its row: chunk is marked changed at the current version
        World.DestroyEntity(e);
        Assert.That(ch.GetChangeVersion(ComponentType<Health>.Value), Is.EqualTo(World.GlobalVersion));
        Assert.That(World.GetComponent<Health>(other).Value, Is.EqualTo(2));
    }

    [Test]
    public void VersionsAreWrapSafe()
    {
        var e = World.CreateEntity(new Health(1));
        var ch = ChunkOf(World, e);
        ch.MarkChanged(ComponentType<Health>.Value, 2); // just after a wrap
        Assert.That(ch.DidChange(ComponentType<Health>.Value, uint.MaxValue - 1), Is.True);
        Assert.That(ch.DidChange(ComponentType<Health>.Value, 5), Is.False);
    }

    [Test]
    public void LookupSetBumpsVersion()
    {
        var e = World.CreateEntity(new Health(1));
        World.IncrementVersion();
        World.IncrementVersion();
        var lookup = World.GetComponentLookup<Health>();
        lookup.SetComponent(e, new Health(9));
        var ch = ChunkOf(World, e);
        Assert.That(ch.GetChangeVersion(ComponentType<Health>.Value), Is.EqualTo(World.GlobalVersion));
        Assert.That(World.GetComponent<Health>(e).Value, Is.EqualTo(9));
    }
}

public unsafe class ComponentLookupTests : WorldTest
{
    struct LookupJob : IChunkJob
    {
        public ComponentLookup<Health> Healths;
        public ComponentType Target;
        public void Execute(in ChunkView chunk, int index)
        {
            var targets = chunk.GetComponents<LongComp>(Target);
            for (int i = 0; i < chunk.Count; i++)
            {
                long packed = targets[i].L;
                var t = new Entity((int)(packed >> 32), (int)packed);
                if (Healths.HasComponent(t)) Healths[t].Value += 1;
            }
        }
    }

    [Test]
    public void HasTryGetIndexer()
    {
        var a = World.CreateEntity(new Health(1));
        var b = World.CreateEntity(new Position());
        var dead = World.CreateEntity(new Health(3));
        World.DestroyEntity(dead);
        var lookup = World.GetComponentLookup<Health>(readOnly: true);
        Assert.That(lookup.HasComponent(a));
        Assert.That(lookup.HasComponent(b), Is.False);
        Assert.That(lookup.HasComponent(dead), Is.False);
        Assert.That(lookup.HasComponent(Entity.Null), Is.False);
        Assert.That(lookup.TryGetComponent(a, out var h) && h.Value == 1);
        Assert.That(lookup.TryGetComponent(b, out _), Is.False);
        Assert.That(lookup[a].Value, Is.EqualTo(1));
        Assert.That(lookup.Exists(b));
        Assert.That(lookup.Exists(dead), Is.False);
        lookup[a].Value = 4;
        Assert.That(World.GetComponent<Health>(a).Value, Is.EqualTo(4));
#if DEBUG
        Assert.Throws<InvalidOperationException>(() => { var l = World.GetComponentLookup<Health>(); _ = l[b]; });
        Assert.Throws<InvalidOperationException>(() => lookup.SetComponent(a, new Health(1)));
#endif
    }

    [Test]
    public void LookupSeesTypesRegisteredAfterArchetype()
    {
        var e = World.CreateEntity(new Position());
        var lookup = World.GetComponentLookup<LateType>();
        Assert.That(lookup.HasComponent(e), Is.False);
        World.AddComponent(e, new LateType { V = 3 });
        Assert.That(World.GetComponentLookup<LateType>().TryGetComponent(e, out var v) && v.V == 3);
    }

    public struct LateType { public int V; }

    [Test]
    public void LookupFromParallelJob()
    {
        const int N = 20_000;
        var targets = new Entity[N];
        for (int i = 0; i < N; i++) targets[i] = World.CreateEntity(new Health(0));
        var rng = new Random(7);
        var order = targets.OrderBy(_ => rng.Next()).ToArray();
        // each source points at a distinct target, so parallel writes never collide
        for (int i = 0; i < N; i++)
            World.CreateEntity(new LongComp { L = ((long)order[i].Index << 32) | (uint)order[i].Version });
        var job = new LookupJob { Healths = World.GetComponentLookup<Health>(), Target = ComponentType<LongComp>.Value };
        World.Query().With<LongComp>().Build().ScheduleParallel(job);
        foreach (var t in targets) Assert.That(World.GetComponent<Health>(t).Value, Is.EqualTo(1));
    }
}
