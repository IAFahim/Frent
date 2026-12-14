using System.Runtime.InteropServices;
using Frent.Native.Mathematics;
using Frent.Native.Transforms;

namespace Frent.Native.Tests;

public unsafe class TransformMathTests
{
    static void Near(float4x4 a, float4x4 b, float tol = 1e-4f)
    {
        float* pa = (float*)&a, pb = (float*)&b;
        for (int i = 0; i < 16; i++)
            Assert.That(pa[i], Is.EqualTo(pb[i]).Within(tol), $"element {i}: {a} vs {b}");
    }

    static void Near(float3 a, float3 b, float tol = 1e-4f)
    {
        Assert.That(a.x, Is.EqualTo(b.x).Within(tol));
        Assert.That(a.y, Is.EqualTo(b.y).Within(tol));
        Assert.That(a.z, Is.EqualTo(b.z).Within(tol));
    }

    [Test]
    public void LayoutMatchesUnityMathematics()
    {
        Assert.That(sizeof(float3), Is.EqualTo(12));
        Assert.That(sizeof(float4), Is.EqualTo(16));
        Assert.That(sizeof(quaternion), Is.EqualTo(16));
        Assert.That(sizeof(float3x3), Is.EqualTo(36));
        Assert.That(sizeof(float4x4), Is.EqualTo(64));
        Assert.That(sizeof(LocalTransform), Is.EqualTo(32));
        Assert.That(sizeof(LocalToWorld), Is.EqualTo(64));
        Assert.That(sizeof(PostTransformMatrix), Is.EqualTo(64));
        Assert.That(sizeof(Parent), Is.EqualTo(8));
        Assert.That(sizeof(Child), Is.EqualTo(8));
        Assert.That(Marshal.OffsetOf<float4x4>("c3").ToInt32(), Is.EqualTo(48));
        Assert.That(Marshal.OffsetOf<quaternion>("value").ToInt32(), Is.EqualTo(0));
        Assert.That(Marshal.OffsetOf<LocalTransform>("Scale").ToInt32(), Is.EqualTo(12));
        Assert.That(Marshal.OffsetOf<LocalTransform>("Rotation").ToInt32(), Is.EqualTo(16));
        // column-major: the row-wise constructor puts m03 (row 0, column 3) into c3.x
        var m = new float4x4(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16);
        Assert.That(m.c3.x, Is.EqualTo(4f));
        Assert.That(m.c0.y, Is.EqualTo(5f));
    }

    [Test]
    public void QuaternionRotationMatchesMatrix()
    {
        var rng = new Random(3);
        for (int i = 0; i < 200; i++)
        {
            quaternion q = RandomRotation(rng);
            var v = new float3(rng.NextSingle() * 4 - 2, rng.NextSingle() * 4 - 2, rng.NextSingle() * 4 - 2);
            Near(math.rotate(q, v), math.mul(new float3x3(q), v));
            Near(math.rotate(q, v), math.rotate(new float4x4(q, default), v));
            // composition: mul(a, b) applies b first
            quaternion r = RandomRotation(rng);
            Near(math.rotate(math.mul(q, r), v), math.rotate(q, math.rotate(r, v)));
            // matrix -> quaternion round trip (q and -q are the same rotation)
            quaternion back = new quaternion(new float3x3(q));
            Near(math.rotate(back, v), math.rotate(q, v));
        }
        Near(math.rotate(quaternion.RotateZ(MathF.PI / 2), new float3(1, 0, 0)), new float3(0, 1, 0));
        Near(math.rotate(quaternion.EulerXYZ(new float3(MathF.PI / 2, 0, MathF.PI / 2)), new float3(0, 1, 0)), new float3(0, 0, 1));
    }

    [Test]
    public void TrsComposeAndInverse()
    {
        var rng = new Random(5);
        for (int i = 0; i < 200; i++)
        {
            LocalTransform a = RandomTransform(rng), b = RandomTransform(rng);
            float4x4 ma = a.ToMatrix(), mb = b.ToMatrix();
            // TRS equals T * R * S
            Near(ma, math.mul(float4x4.Translate(a.Position), math.mul(new float4x4(a.Rotation, default), float4x4.Scale(a.Scale))));
            Near(math.mul(ma, mb), a.TransformTransform(b).ToMatrix(), 1e-3f);
            Near(math.mul(ma, math.inverseuniformscale(ma)), float4x4.identity);
            Near(math.mul(ma, math.inverse(ma)), float4x4.identity, 1e-3f);
            Near(a.Inverse().ToMatrix(), math.inverseuniformscale(ma), 1e-3f);
            Near(math.mulaffine(ma, mb), math.mul(ma, mb), 1e-3f);
            var rigid = new float4x4(a.Rotation, a.Position);
            Near(math.mul(math.fastinverse(rigid), rigid), float4x4.identity);
            var p = new float3(1, 2, 3);
            Near(a.TransformPoint(p), math.transform(ma, p), 1e-3f);
            Near(a.InverseTransformPoint(a.TransformPoint(p)), p, 1e-3f);
            LocalTransform back = LocalTransform.FromMatrix(ma);
            Near(back.ToMatrix(), ma, 1e-3f);
            var nonUniform = float4x4.TRS(a.Position, a.Rotation, new float3(1, 2, 3));
            Near(math.mul(nonUniform, math.inverse(nonUniform)), float4x4.identity, 1e-3f);
        }
    }

    internal static quaternion RandomRotation(Random rng)
        => math.normalize(new quaternion(rng.NextSingle() * 2 - 1, rng.NextSingle() * 2 - 1, rng.NextSingle() * 2 - 1, rng.NextSingle() * 2 - 1 + 0.01f));

    internal static LocalTransform RandomTransform(Random rng)
        => LocalTransform.FromPositionRotationScale(
            new float3(rng.NextSingle() * 10 - 5, rng.NextSingle() * 10 - 5, rng.NextSingle() * 10 - 5),
            RandomRotation(rng), 0.6f + rng.NextSingle() * 0.8f);
}

public unsafe class TransformSystemTests : WorldTest
{
    ParentSystem _parents;
    LocalToWorldSystem _ltw;

    [OneTimeSetUp]
    public void RegisterTypes()
    {
        _ = ComponentType<LocalTransform>.Value;
        _ = ComponentType<LocalToWorld>.Value;
        _ = ComponentType<PostTransformMatrix>.Value;
        _ = ComponentType<Parent>.Value;
        _ = ComponentType<PreviousParent>.Value;
        _ = ComponentType<Child>.Value;
    }

    [SetUp]
    public void CreateSystems()
    {
        _parents = ParentSystem.Create(World);
        _ltw = LocalToWorldSystem.Create(World);
    }

    [TearDown]
    public void DisposeSystems()
    {
        _parents.Dispose();
        _ltw.Dispose();
    }

    void Update(ScheduleOptions options = default)
    {
        World.IncrementVersion();
        _parents.Run(World);
        _ltw.Run(World, options);
    }

    Entity Node(Random rng, Entity parent, bool ptm = false)
    {
        Entity e = World.CreateEntity(TransformMathTests.RandomTransform(rng), new LocalToWorld());
        if (!parent.IsNull) World.AddComponent(e, new Parent { Value = parent });
        if (ptm) World.AddComponent(e, PostTransformMatrix.Scale(new float3(0.5f + rng.NextSingle(), 1.5f, 0.75f + rng.NextSingle())));
        return e;
    }

    // ---- reference: naive recursion over Parent components
    float4x4 Reference(Entity e, int depth = 0)
    {
        Assert.That(depth, Is.LessThan(10_000), "cycle in reference");
        float4x4 local = float4x4.identity;
        bool hasLt = World.HasComponent<LocalTransform>(e);
        if (hasLt) local = World.GetComponent<LocalTransform>(e).ToMatrix();
        if (World.HasComponent<PostTransformMatrix>(e)) local = math.mul(local, World.GetComponent<PostTransformMatrix>(e).Value);
        if (World.HasComponent<Parent>(e)) return math.mul(Reference(World.GetComponent<Parent>(e).Value, depth + 1), local);
        return hasLt ? local : World.GetComponent<LocalToWorld>(e).Value;
    }

    List<Entity> AllWithLocalToWorld()
    {
        var list = new List<Entity>();
        foreach (ChunkView chunk in World.Query().With<LocalToWorld>().Build().GetChunkIterator())
            for (int i = 0; i < chunk.Count; i++) list.Add(chunk.Entities[i]);
        return list;
    }

    void CheckAgainstReference()
    {
        foreach (Entity e in AllWithLocalToWorld())
        {
            float4x4 expected = Reference(e);
            float4x4 actual = World.GetComponent<LocalToWorld>(e).Value;
            float* pa = (float*)&actual, pe = (float*)&expected;
            for (int k = 0; k < 16; k++)
                Assert.That(pa[k], Is.EqualTo(pe[k]).Within(1e-3f * (1 + MathF.Abs(pe[k]))), $"entity {e.Index} element {k}");
        }
    }

    /// <summary>Child buffers and Parent components agree exactly (each child once, in its live parent's buffer).</summary>
    void CheckInvariants()
    {
        var expected = new Dictionary<Entity, List<Entity>>();
        foreach (ChunkView chunk in World.Query().With<Parent>().Build().GetChunkIterator())
            for (int i = 0; i < chunk.Count; i++)
            {
                Entity e = chunk.Entities[i];
                Entity p = World.GetComponent<Parent>(e).Value;
                Assert.That(World.Exists(p), Is.True, "a child points at a dead parent after the sync");
                Assert.That(World.GetComponent<PreviousParent>(e).Value, Is.EqualTo(p));
                if (!expected.TryGetValue(p, out var l)) expected[p] = l = new List<Entity>();
                l.Add(e);
            }
        Assert.That(World.Query().With<PreviousParent>().Without<Parent>().Build().CalculateEntityCount(), Is.Zero);
        Assert.That(World.Query().With<CleanupEntity>().Build().CalculateEntityCount(), Is.Zero,
            "the sync frees every destroyed child and parent");
        int holders = 0;
        foreach (ChunkView chunk in World.Query().With<Child>().Build().GetChunkIterator())
            for (int i = 0; i < chunk.Count; i++)
            {
                holders++;
                Entity h = chunk.Entities[i];
                DynamicBuffer<Child> buf = World.GetBuffer<Child>(h);
                Assert.That(expected.ContainsKey(h), Is.True, "an entity without children keeps a Child buffer");
                var got = new List<Entity>();
                for (int j = 0; j < buf.Length; j++) got.Add(buf[j].Value);
                Assert.That(got, Is.EquivalentTo(expected[h]));
            }
        Assert.That(holders, Is.EqualTo(expected.Count));
    }

    List<Entity> Children(Entity e)
    {
        var list = new List<Entity>();
        if (!World.HasBuffer<Child>(e)) return list;
        var b = World.GetBuffer<Child>(e);
        for (int i = 0; i < b.Length; i++) list.Add(b[i].Value);
        return list;
    }

    [Test]
    public void RootsOnly()
    {
        var rng = new Random(1);
        for (int i = 0; i < 1000; i++) Node(rng, default, ptm: i % 3 == 0);
        Update();
        CheckAgainstReference();
        Assert.That(World.Query().With<Child>().Build().CalculateEntityCount(), Is.Zero);
    }

    [TestCase(1)] [TestCase(2)] [TestCase(3)] [TestCase(4)] [TestCase(5)] [TestCase(6)] [TestCase(7)] [TestCase(8)]
    public void HierarchyOfDepth(int depth)
    {
        var rng = new Random(depth);
        // 20 roots, each a random tree of the given depth with 1..3 children per node, some with non-uniform scale
        var level = new List<Entity>();
        for (int r = 0; r < 20; r++) level.Add(Node(rng, default, ptm: r % 4 == 0));
        for (int d = 1; d <= depth; d++)
        {
            var next = new List<Entity>();
            foreach (Entity p in level)
                for (int k = rng.Next(1, 4); k > 0; k--) next.Add(Node(rng, p, ptm: rng.Next(5) == 0));
            level = next;
        }
        Update();
        CheckInvariants();
        CheckAgainstReference();

        // move every leaf's parent chain a bit; only changed parts are recomputed, results stay exact
        for (int f = 0; f < 3; f++)
        {
            foreach (Entity e in AllWithLocalToWorld())
                if (rng.Next(10) == 0) World.SetComponent(e, TransformMathTests.RandomTransform(rng));
            Update();
            CheckAgainstReference();
        }
    }

    [Test]
    public void ChildBuffersFollowParentInOrder()
    {
        var rng = new Random(2);
        Entity root = Node(rng, default);
        var kids = new List<Entity>();
        for (int i = 0; i < 20; i++) kids.Add(Node(rng, root)); // more than the inline capacity (8)
        Update();
        Assert.That(Children(root), Is.EqualTo(kids));
        Assert.That(World.GetComponent<PreviousParent>(kids[3]).Value, Is.EqualTo(root));
        CheckAgainstReference();
    }

    [Test]
    public void Reparenting()
    {
        var rng = new Random(4);
        Entity a = Node(rng, default), b = Node(rng, default);
        Entity c = Node(rng, a), d = Node(rng, c), e = Node(rng, a);
        Update();
        Assert.That(Children(a), Is.EqualTo(new[] { c, e }));
        Assert.That(Children(c), Is.EqualTo(new[] { d }));

        World.SetComponent(c, new Parent { Value = b });   // move a subtree
        Update();
        CheckInvariants();
        Assert.That(Children(a), Is.EqualTo(new[] { e }));
        Assert.That(Children(b), Is.EqualTo(new[] { c }));
        CheckAgainstReference();

        World.SetComponent(e, new Parent { Value = d });   // under a grandchild of the other root
        World.SetComponent(c, new Parent { Value = a });   // and back
        Update();
        CheckInvariants();
        Assert.That(Children(a), Is.EqualTo(new[] { c }));
        Assert.That(World.HasBuffer<Child>(b), Is.False, "the last child left b");
        Assert.That(Children(d), Is.EqualTo(new[] { e }));
        CheckAgainstReference();
    }

    [Test]
    public void ManyChildrenLeaveOneParent()
    {
        var rng = new Random(6);
        Entity a = Node(rng, default), b = Node(rng, default);
        var kids = new List<Entity>();
        for (int i = 0; i < 100; i++) kids.Add(Node(rng, a));
        Update();
        for (int i = 0; i < 100; i += 2) World.SetComponent(kids[i], new Parent { Value = b });
        Update();
        CheckInvariants();
        Assert.That(Children(a), Is.EqualTo(kids.Where((_, i) => i % 2 == 1).ToList()), "survivors keep their order");
        Assert.That(Children(b), Is.EqualTo(kids.Where((_, i) => i % 2 == 0).ToList()));
        CheckAgainstReference();
    }

    [Test]
    public void RemovingParentMakesARoot()
    {
        var rng = new Random(7);
        Entity a = Node(rng, default), b = Node(rng, a), c = Node(rng, b);
        Update();
        World.RemoveComponent<Parent>(b);
        Update();
        CheckInvariants();
        Assert.That(World.HasComponent<PreviousParent>(b), Is.False);
        Assert.That(World.HasBuffer<Child>(a), Is.False);
        Assert.That(Children(b), Is.EqualTo(new[] { c }));
        // b's LocalTransform is now its world transform
        Assert.That(World.GetComponent<LocalToWorld>(b).Value.c3.xyz.x, Is.EqualTo(World.GetComponent<LocalTransform>(b).Position.x).Within(1e-5f));
        CheckAgainstReference();
    }

    [Test]
    public void AddAndRemoveParentInOneFrame()
    {
        var rng = new Random(8);
        Entity a = Node(rng, default), b = Node(rng, default);
        Update();
        World.AddComponent(b, new Parent { Value = a });
        World.RemoveComponent<Parent>(b);
        Update();
        CheckInvariants();
        Assert.That(World.HasBuffer<Child>(a), Is.False);
        CheckAgainstReference();
    }

    [Test]
    public void DestroyingAParentOrphansItsChildren([Values] bool keepWorld)
    {
        var rng = new Random(9);
        _parents.KeepWorldTransformOfOrphans = keepWorld;
        Entity a = Node(rng, default), b = Node(rng, a, ptm: true), c = Node(rng, b), d = Node(rng, a);
        Update();
        float4x4 bWorld = World.GetComponent<LocalToWorld>(b).Value;
        float4x4 cWorld = World.GetComponent<LocalToWorld>(c).Value;
        World.DestroyEntity(a);
        Update();
        CheckInvariants();
        Assert.That(World.HasComponent<Parent>(b), Is.False);
        Assert.That(World.HasComponent<Parent>(d), Is.False);
        Assert.That(World.GetComponent<Parent>(c).Value, Is.EqualTo(b), "grandchildren stay attached");
        CheckAgainstReference();
        if (keepWorld)
        {
            float4x4 bNow = World.GetComponent<LocalToWorld>(b).Value, cNow = World.GetComponent<LocalToWorld>(c).Value;
            float* p0 = (float*)&bWorld, p1 = (float*)&bNow, q0 = (float*)&cWorld, q1 = (float*)&cNow;
            for (int k = 0; k < 16; k++)
            {
                Assert.That(p1[k], Is.EqualTo(p0[k]).Within(1e-3f), "orphan keeps its world matrix");
                Assert.That(q1[k], Is.EqualTo(q0[k]).Within(1e-3f), "and so does its subtree");
            }
        }
    }

    [Test]
    public void DestroyingChildrenShrinksBuffers()
    {
        var rng = new Random(10);
        Entity a = Node(rng, default);
        var kids = new List<Entity>();
        for (int i = 0; i < 10; i++) kids.Add(Node(rng, a));
        Update();
        World.DestroyEntity(kids[9]); // last row: only the count changes
        World.DestroyEntity(kids[2]);
        Update();
        CheckInvariants();
        Assert.That(Children(a), Is.EqualTo(kids.Where((_, i) => i != 9 && i != 2).ToList()));
        foreach (Entity k in kids) if (World.Exists(k)) World.DestroyEntity(k);
        Update();
        CheckInvariants();
        Assert.That(World.HasBuffer<Child>(a), Is.False);
        CheckAgainstReference();
    }

    [Test]
    public void DestroyAndCopyInOneFrameIsDetected()
    {
        var rng = new Random(11);
        Entity a = Node(rng, default), b = Node(rng, a), c = Node(rng, a);
        Update();
        // "instantiate" b: a new entity with copies of all its components, PreviousParent included
        Entity copy = World.CreateEntity(World.GetComponent<LocalTransform>(b), new LocalToWorld(), World.GetComponent<Parent>(b),
            World.GetComponent<PreviousParent>(b));
        World.DestroyEntity(c); // the holder count stays the same
        Update();
        CheckInvariants();
        Assert.That(Children(a), Is.EqualTo(new[] { b, copy }));
        CheckAgainstReference();
    }

    [Test]
    public void CopiedParentDropsForeignChildren()
    {
        var rng = new Random(12);
        Entity a = Node(rng, default), b = Node(rng, a);
        Update();
        // copy a, Child buffer included (an instantiate that does not remap entity references)
        Entity copy = World.CreateEntity(World.GetComponent<LocalTransform>(a), new LocalToWorld());
        World.AddBuffer<Child>(copy).Add(new Child { Value = b });
        Update();
        CheckInvariants();
        Assert.That(World.HasBuffer<Child>(copy), Is.False);
        Assert.That(Children(a), Is.EqualTo(new[] { b }));
    }

    [Test]
    public void InvalidParentsAreDropped()
    {
        var rng = new Random(13);
        Entity a = Node(rng, default);
        Entity dead = World.CreateEntity();
        World.DestroyEntity(dead);
        Entity x = Node(rng, dead), y = Node(rng, a), z = World.CreateEntity(LocalTransform.Identity, new LocalToWorld());
        World.AddComponent(z, new Parent { Value = z });
        Update();
        Assert.That(World.HasComponent<Parent>(x), Is.False);
        Assert.That(World.HasComponent<Parent>(z), Is.False);
        Assert.That(Children(a), Is.EqualTo(new[] { y }));
        World.SetComponent(y, new Parent { Value = Entity.Null });
        Update();
        CheckInvariants();
        Assert.That(World.HasComponent<Parent>(y), Is.False);
        CheckAgainstReference();
    }

    [Test]
    public void NonUniformScale()
    {
        var rng = new Random(14);
        Entity a = World.CreateEntity(LocalTransform.FromPosition(1, 2, 3), new LocalToWorld(), PostTransformMatrix.Scale(new float3(2, 1, 0.5f)));
        Entity b = World.CreateEntity(LocalTransform.FromPositionRotation(new float3(1, 1, 1), quaternion.RotateY(0.7f)), new LocalToWorld(),
            new Parent { Value = a });
        Entity c = Node(rng, b, ptm: true);
        Update();
        CheckAgainstReference();
        // child's world position: the parent's non-uniform scale applies to the child's local position
        float3 bPos = World.GetComponent<LocalToWorld>(b).Position;
        Assert.That(bPos.x, Is.EqualTo(3f).Within(1e-5f));
        Assert.That(bPos.y, Is.EqualTo(3f).Within(1e-5f));
        Assert.That(bPos.z, Is.EqualTo(3.5f).Within(1e-5f));
        // removing the post-transform matrix is a structural change: picked up
        World.RemoveComponent<PostTransformMatrix>(a);
        Update();
        CheckAgainstReference();
        World.AddComponent(c, PostTransformMatrix.Scale(new float3(3, 3, 1)));
        Update();
        CheckAgainstReference();
    }

    [Test]
    public void RootWithoutLocalTransformKeepsItsMatrix()
    {
        var rng = new Random(15);
        Entity a = World.CreateEntity(new LocalToWorld { Value = float4x4.TRS(new float3(5, 0, 0), quaternion.identity, new float3(2, 2, 2)) });
        Entity b = Node(rng, a), c = World.CreateEntity(new LocalToWorld(), new Parent { Value = b }); // c: no LocalTransform
        Update();
        CheckAgainstReference();
        World.SetComponent(a, new LocalToWorld { Value = float4x4.Translate(new float3(0, 7, 0)) }); // bumps the version
        Update();
        CheckAgainstReference();
        Assert.That(World.GetComponent<LocalToWorld>(c).Value.Equals(World.GetComponent<LocalToWorld>(b).Value), Is.True);
    }

    [Test]
    public void UnchangedSubtreesAreSkipped()
    {
        var rng = new Random(16);
        Entity r1 = Node(rng, default), r2 = Node(rng, default);
        Entity a = Node(rng, r1), b = Node(rng, a), c = Node(rng, b);
        Entity d = Node(rng, r2), e = Node(rng, d);
        Entity f = Node(rng, r1);
        World.AddComponent<Frent.Native.Tests.TagA>(b); // b alone in its chunk (change detection is per chunk)
        Update();
        Update(); // settles: changes made at the previous update's version are seen once more

        // poison values that only a recompute would overwrite (raw writes do not bump versions)
        var poison = new LocalToWorld { Value = float4x4.Scale(-1f) };
        World.GetComponent<LocalToWorld>(e) = poison;
        World.GetComponent<LocalToWorld>(f) = poison;
        World.GetComponent<LocalToWorld>(a) = poison;
        // change b (deep in r1's tree): b and c are recomputed, a and f are not, r2's tree is not even entered
        World.SetComponent(b, TransformMathTests.RandomTransform(rng));
        Update();
        Assert.That(World.GetComponent<LocalToWorld>(e).Value.Equals(poison.Value), Is.True, "r2's subtree was skipped");
        Assert.That(World.GetComponent<LocalToWorld>(f).Value.Equals(poison.Value), Is.True, "sibling subtree was skipped");
        Assert.That(World.GetComponent<LocalToWorld>(a).Value.Equals(poison.Value), Is.True, "unchanged ancestor was not rewritten");

        _ltw.RequestFullUpdate();
        Update();
        CheckAgainstReference();
    }

    [Test]
    public void WritesAfterTheUpdateAtTheSameVersionAreSeen()
    {
        // later systems of a frame, or command buffer playback, write at the version the transform update ran at
        var rng = new Random(22);
        Entity a = Node(rng, default), b = Node(rng, a);
        Update();
        Update();
        World.SetComponent(a, LocalTransform.FromPosition(9, 9, 9)); // same GlobalVersion as the last update
        var ecb = World.CreateCommandBuffer();
        Entity late = ecb.CreateEntity(World.GetOrCreateArchetype(ComponentType<LocalTransform>.Value, ComponentType<LocalToWorld>.Value));
        ecb.SetComponent(late, LocalTransform.FromPosition(4, 5, 6));
        ecb.AddComponent(late, new Parent { Value = b });
        ecb.Playback(ref World);
        ecb.Dispose();
        Update();
        CheckInvariants();
        CheckAgainstReference();
        Assert.That(World.GetComponent<LocalToWorld>(b).Position.x, Is.GreaterThan(5f));
    }

    [Test]
    public void SteadyUpdatesDoNotAllocate()
    {
        var rng = new Random(23);
        var all = BuildForest(World, rng, 200, 3);
        for (int i = 0; i < 4; i++) Update();
        var options = ScheduleOptions.Threads(1);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 20; i++)
        {
            World.SetComponent(all[i * 7 % all.Count], LocalTransform.FromPosition(i, 0, 0));
            Update(options);
        }
        Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);
        CheckAgainstReference();
    }

    [Test]
    public void DeepChain()
    {
        var rng = new Random(17);
        Entity p = World.CreateEntity(LocalTransform.FromPosition(0, 0, 0), new LocalToWorld());
        Entity first = p;
        var chain = new List<Entity> { p };
        for (int i = 0; i < 1000; i++)
        {
            p = World.CreateEntity(LocalTransform.FromPositionRotation(new float3(0.01f, 0, 0), quaternion.RotateZ(0.001f)), new LocalToWorld(),
                new Parent { Value = p });
            chain.Add(p);
        }
        Update();
        // iterative reference along the chain
        float4x4 m = float4x4.identity;
        foreach (Entity e in chain)
        {
            m = math.mul(m, World.GetComponent<LocalTransform>(e).ToMatrix());
            Assert.That(World.GetComponent<LocalToWorld>(e).Value.Equals(m), Is.True);
        }
        // a change at the top reaches the bottom
        World.SetComponent(first, LocalTransform.FromPosition(0, 100, 0));
        Update();
        Assert.That(World.GetComponent<LocalToWorld>(chain[^1]).Position.y, Is.GreaterThan(99f));
    }

    [Test]
    public void CycleDoesNotHang()
    {
        var rng = new Random(18);
        Entity a = Node(rng, default), b = Node(rng, a), c = Node(rng, b);
        Update();
        World.AddComponent(a, new Parent { Value = c }); // cycle a -> c -> b -> a
        Update();
        World.SetComponent(b, TransformMathTests.RandomTransform(rng));
        Update(); // the mark pass climbs the cycle once and stops
        World.RemoveComponent<Parent>(a);
        Update();
        CheckInvariants();
        CheckAgainstReference();
    }

    [Test]
    public void ParallelEqualsSerial()
    {
        // two identical worlds; one updated on one thread, the other split as finely as possible over all cores
        var other = NativeWorld.Create();
        var parents2 = ParentSystem.Create(other);
        var ltw2 = LocalToWorldSystem.Create(other);
        try
        {
            var rngA = new Random(19);
            var rngB = new Random(19);
            var listA = BuildForest(World, rngA, 300, 4);
            var listB = BuildForest(other, rngB, 300, 4);
            var serial = ScheduleOptions.Threads(1);
            var parallel = new ScheduleOptions { MinItemsPerThread = 1, BatchesPerThread = 64 };
            for (int frame = 0; frame < 6; frame++)
            {
                // same random edits on both
                for (int i = 0; frame > 0 && i < listA.Count; i += 7 + frame)
                {
                    var t = TransformMathTests.RandomTransform(rngA);
                    World.SetComponent(listA[i], t);
                    other.SetComponent(listB[i], t);
                }
                World.IncrementVersion();
                other.IncrementVersion();
                _parents.Run(World);
                _ltw.Run(World, serial);
                parents2.Run(other);
                ltw2.Run(other, parallel);
                for (int i = 0; i < listA.Count; i++)
                {
                    float4x4 x = World.GetComponent<LocalToWorld>(listA[i]).Value;
                    float4x4 y = other.GetComponent<LocalToWorld>(listB[i]).Value;
                    Assert.That(x.Equals(y), Is.True, $"entity {i} frame {frame}");
                }
            }
            CheckAgainstReference();
        }
        finally
        {
            parents2.Dispose();
            ltw2.Dispose();
            other.Dispose();
        }
    }

    static List<Entity> BuildForest(NativeWorld w, Random rng, int roots, int depth)
    {
        var all = new List<Entity>();
        var level = new List<Entity>();
        for (int i = 0; i < roots; i++)
        {
            Entity e = w.CreateEntity(TransformMathTests.RandomTransform(rng), new LocalToWorld());
            level.Add(e);
            all.Add(e);
        }
        for (int d = 0; d < depth; d++)
        {
            var next = new List<Entity>();
            foreach (Entity p in level)
                for (int k = rng.Next(0, 4); k > 0; k--)
                {
                    Entity e = w.CreateEntity(TransformMathTests.RandomTransform(rng), new LocalToWorld(), new Parent { Value = p });
                    if (rng.Next(6) == 0) w.AddComponent(e, PostTransformMatrix.Scale(new float3(1, 2, 0.5f)));
                    next.Add(e);
                    all.Add(e);
                }
            level = next;
        }
        return all;
    }

    [Test]
    public void RandomEditsMatchReference([Values(1, 2)] int seed)
    {
        var rng = new Random(100 + seed);
        _ltw.WideSplitThreshold = seed == 2 ? 3 : 0;
        var live = BuildForest(World, rng, 40, 4);
        Update();
        for (int frame = 0; frame < 40; frame++)
        {
            for (int op = 0; op < 12; op++)
            {
                live.RemoveAll(e => !IsLive(e));
                if (live.Count < 10) live.AddRange(BuildForest(World, rng, 5, 2));
                Entity e = live[rng.Next(live.Count)];
                switch (rng.Next(9))
                {
                    case 0: World.SetComponent(e, TransformMathTests.RandomTransform(rng)); break;
                    case 1: // reparent, avoiding cycles
                    {
                        Entity p = live[rng.Next(live.Count)];
                        if (!IsDescendantOrSelf(p, e)) World.AddComponent(e, new Parent { Value = p });
                        break;
                    }
                    case 2: World.RemoveComponent<Parent>(e); break;
                    case 3: World.DestroyEntity(e); break;
                    case 4: World.AddComponent(e, PostTransformMatrix.Scale(new float3(1 + rng.NextSingle(), 1, 2))); break;
                    case 5: World.RemoveComponent<PostTransformMatrix>(e); break;
                    case 6: // instantiate-like copy of a registered child
                        if (World.HasComponent<PreviousParent>(e) && World.HasComponent<Parent>(e))
                            live.Add(World.CreateEntity(World.GetComponent<LocalTransform>(e), new LocalToWorld(),
                                World.GetComponent<Parent>(e), World.GetComponent<PreviousParent>(e)));
                        break;
                    case 7: World.AddComponent<Frent.Native.Tests.TagA>(e); break; // unrelated structural change
                    default: live.Add(Node(rng, e)); break;
                }
            }
            Update(frame % 2 == 0 ? default : new ScheduleOptions { MinItemsPerThread = 1 });
            CheckInvariants();
            CheckAgainstReference();
        }
    }

    [Test]
    public void DestroyedChildrenAndParentsWaitForTheSync()
    {
        var rng = new Random(30);
        Entity a = Node(rng, default), b = Node(rng, a), c = Node(rng, b), d = Node(rng, c);
        Update();
        World.DestroyEntity(b); // mid-chain: child of a, parent of c
        Assert.That(World.Exists(b), Is.True, "pending: PreviousParent and Child are cleanup components");
        Assert.That(World.HasComponent<CleanupEntity>(b), Is.True);
        Assert.That(World.HasComponent<PreviousParent>(b), Is.True);
        Assert.That(World.HasBuffer<Child>(b), Is.True);
        Assert.That(World.HasComponent<LocalToWorld>(b), Is.False);
        Update();
        Assert.That(World.Exists(b), Is.False, "the sync frees it");
        Assert.That(World.HasBuffer<Child>(a), Is.False, "a lost its only child");
        Assert.That(World.HasComponent<Parent>(c), Is.False, "c is a root now");
        Assert.That(World.GetComponent<Parent>(d).Value, Is.EqualTo(c));
        CheckInvariants();
        CheckAgainstReference();
    }

    [Test]
    public void OtherCleanupComponentsKeepTheEntityPending()
    {
        var rng = new Random(31);
        Entity a = Node(rng, default), b = Node(rng, a), c = Node(rng, b);
        World.AddComponent(b, new CleanupA(7));
        Update();
        World.DestroyEntity(b);
        Update();
        Assert.That(World.Exists(b), Is.True);
        Assert.That(World.HasComponent<PreviousParent>(b) || World.HasBuffer<Child>(b), Is.False, "the transform state is freed");
        Assert.That(World.GetComponent<CleanupA>(b).V, Is.EqualTo(7));
        Assert.That(World.HasBuffer<Child>(a), Is.False);
        Assert.That(World.HasComponent<Parent>(c), Is.False);
        World.RemoveComponent<CleanupA>(b);
        Assert.That(World.Exists(b), Is.False);
        CheckInvariants();
    }

    [Test]
    public void AttachingToADestroyedParentOrphans()
    {
        var rng = new Random(32);
        Entity a = Node(rng, default), b = Node(rng, a), x = Node(rng, default), y = Node(rng, default);
        Update();
        World.DestroyEntity(a);                                 // pending: holds b in its Child buffer
        World.AddComponent(x, new Parent { Value = a });        // new child of a pending parent
        World.SetComponent(b, new Parent { Value = y });        // b moves away from a in the same frame
        Update();
        Assert.That(World.HasComponent<Parent>(x), Is.False);
        Assert.That(World.GetComponent<Parent>(b).Value, Is.EqualTo(y));
        Assert.That(Children(y), Is.EqualTo(new[] { b }));
        Assert.That(World.Exists(a), Is.False);
        CheckInvariants();
        CheckAgainstReference();
    }

    [Test]
    public void DestroyingAWholeSubtreeAndCommandBufferDestroys()
    {
        var rng = new Random(33);
        Entity a = Node(rng, default), b = Node(rng, a), c = Node(rng, b), d = Node(rng, b), e = Node(rng, a);
        Update();
        var ecb = World.CreateCommandBuffer();
        try
        {
            ecb.DestroyEntity(b);
            ecb.DestroyEntity(c);
            ecb.DestroyEntity(d);
            ecb.Playback(ref World);
        }
        finally { ecb.Dispose(); }
        Update();
        Assert.That(World.Exists(b) || World.Exists(c) || World.Exists(d), Is.False);
        Assert.That(Children(a), Is.EqualTo(new[] { e }));
        CheckInvariants();
        // destroy by query: every entity of the hierarchy at once
        World.DestroyEntities(World.Query().With<LocalToWorld>().Build());
        Assert.That(World.EntityCount, Is.GreaterThan(0), "a and e wait for the sync");
        Update();
        Assert.That(World.EntityCount, Is.Zero);
    }

    [Test]
    public void InstantiatedChildAndParentRegisterCorrectly()
    {
        var rng = new Random(34);
        Entity a = Node(rng, default), b = Node(rng, a);
        Update();
        Entity b2 = World.Instantiate(b);   // copies Parent and the (cleanup) PreviousParent
        Entity a2 = World.Instantiate(a);   // copies the (cleanup) Child buffer, which names b
        Update();
        CheckInvariants();
        Assert.That(Children(a), Is.EqualTo(new[] { b, b2 }));
        Assert.That(World.HasBuffer<Child>(a2), Is.False, "the copy's foreign entries are dropped");
        World.DestroyEntity(b);
        Update();
        Assert.That(Children(a), Is.EqualTo(new[] { b2 }));
        CheckInvariants();
        CheckAgainstReference();

        // a copy of a parent that one of the original's children moves to in the same frame: the copied entry and the
        // appended one name the same child
        Entity c = Node(rng, a);
        Update();
        Entity a3 = World.Instantiate(a);   // a3's buffer: b2, c (registered with a)
        World.SetComponent(b2, new Parent { Value = a3 });
        Update();
        CheckInvariants();
        Assert.That(Children(a3), Is.EqualTo(new[] { b2 }));
        Assert.That(Children(a), Is.EqualTo(new[] { c }));
        CheckAgainstReference();
    }

    /// <summary>
    /// Random edits, destroys included (leaves, parents, mid-chain nodes, whole subtrees, by command buffer), checked
    /// after every update against a plain model of the Parent relation: which entities exist, who is whose parent, and
    /// the children of every parent. With <paramref name="keepWorld"/> (no PostTransformMatrix, so world matrices stay
    /// decomposable) orphans of destroyed parents must keep their world matrix.
    /// </summary>
    [Test]
    public void FuzzAgainstModel([Values(1, 2, 3, 4)] int seed, [Values] bool keepWorld)
    {
        var rng = new Random(500 + seed);
        _parents.KeepWorldTransformOfOrphans = keepWorld;
        _ltw.WideSplitThreshold = seed % 2 == 0 ? 2 : LocalToWorldSystem.DefaultWideSplitThreshold;
        var model = new Dictionary<Entity, Entity>();   // live entity -> declared Parent (Entity.Null: none)
        var keep = new HashSet<Entity>();               // entities that also hold a user cleanup component
        var hasParent = new HashSet<Entity>();
        Entity NewNode(Entity parent)
        {
            Entity e = World.CreateEntity(TransformMathTests.RandomTransform(rng), new LocalToWorld());
            model[e] = Entity.Null;
            if (!parent.IsNull) { World.AddComponent(e, new Parent { Value = parent }); model[e] = parent; hasParent.Add(e); }
            if (!keepWorld && rng.Next(8) == 0) World.AddComponent(e, PostTransformMatrix.Scale(new float3(1, 2, 0.5f)));
            if (rng.Next(10) == 0) { World.AddComponent(e, new CleanupA(1)); keep.Add(e); }
            return e;
        }
        Entity Pick() { var l = model.Keys.ToList(); return l[rng.Next(l.Count)]; }
        bool ModelCycle(Entity child, Entity parent)
        {
            for (Entity x = parent; !x.IsNull && model.ContainsKey(x); x = model[x])
                if (x == child) return true;
            return false;
        }
        void Destroy(Entity e, EntityCommandBuffer? ecb)
        {
            if (ecb.HasValue) ecb.Value.DestroyEntity(e); else World.DestroyEntity(e);
            model.Remove(e);
        }

        for (int i = 0; i < 30; i++) NewNode(model.Count > 0 && rng.Next(3) > 0 ? Pick() : Entity.Null);
        Update();
        for (int frame = 0; frame < 50; frame++)
        {
            var ecb = World.CreateCommandBuffer();
            try
            {
                for (int op = 0; op < 14; op++)
                {
                    if (model.Count < 15) { NewNode(model.Count > 0 ? Pick() : Entity.Null); continue; }
                    Entity e = Pick();
                    switch (rng.Next(12))
                    {
                        case 0: NewNode(Entity.Null); break;
                        case 1: NewNode(e); break;
                        case 2: // reparent (no cycles)
                        {
                            Entity p = Pick();
                            if (ModelCycle(e, p)) break;
                            World.AddComponent(e, new Parent { Value = p });
                            model[e] = p;
                            break;
                        }
                        case 3: World.RemoveComponent<Parent>(e); model[e] = Entity.Null; break;
                        case 4: Destroy(e, null); break;                                   // any node
                        case 5: Destroy(e, ecb); break;                                    // by command buffer
                        case 6: // a whole subtree in one frame
                        {
                            var sub = model.Keys.Where(x => IsUnder(model, x, e)).ToList();
                            foreach (Entity x in sub) Destroy(x, null);
                            Destroy(e, null);
                            break;
                        }
                        case 7: // a parent that is destroyed and named as a new parent in the same frame
                        {
                            Entity other = Pick();
                            if (other == e) break;
                            Destroy(e, null);
                            World.AddComponent(other, new Parent { Value = e });
                            model[other] = e; // resolved to Null by the sync
                            break;
                        }
                        case 8: // copy (instantiate): Parent, PreviousParent and Child are copied
                        {
                            Entity copy = World.Instantiate(e);
                            model[copy] = model[e];
                            if (World.HasComponent<CleanupA>(copy)) keep.Add(copy);
                            break;
                        }
                        case 9: // a Parent set to Null
                            if (World.HasComponent<Parent>(e)) { World.SetComponent(e, new Parent { Value = Entity.Null }); model[e] = Entity.Null; }
                            break;
                        case 10: World.SetComponent(e, TransformMathTests.RandomTransform(rng)); break;
                        default: World.AddComponent<Frent.Native.Tests.TagA>(e); break;
                    }
                    // Remove/Set of Parent on an entity without it is a no-op in the model too
                    if (model.TryGetValue(e, out Entity declared) && !World.HasComponent<Parent>(e) && !declared.IsNull)
                        model[e] = Entity.Null;
                }
                ecb.Playback(ref World);
            }
            finally { ecb.Dispose(); }

            // the model's sync: a Parent that is null, itself or not alive is dropped (one pass: orphaning kills nobody)
            var orphansOfDestroyed = new Dictionary<Entity, float4x4>();
            foreach (Entity e in model.Keys.ToList())
            {
                Entity p = model[e];
                if (p.IsNull) continue;
                if (p == e || !model.ContainsKey(p))
                {
                    model[e] = Entity.Null;
                    // registered last frame under a parent that is gone now: keeps its world matrix with keepWorld
                    if (World.HasComponent<PreviousParent>(e) && World.GetComponent<PreviousParent>(e).Value == p
                        && World.GetComponent<PreviousParent>(e).IsFor(e) && World.GetComponent<Parent>(e).Value == p)
                        orphansOfDestroyed[e] = World.GetComponent<LocalToWorld>(e).Value;
                }
            }

            Update(frame % 3 == 0 ? new ScheduleOptions { MinItemsPerThread = 1 } : default);

            // compare with the model
            foreach (var (e, p) in model)
            {
                Assert.That(IsLive(e), Is.True, $"frame {frame}: {e} should be live");
                if (p.IsNull) Assert.That(World.HasComponent<Parent>(e), Is.False, $"frame {frame}: {e} should be a root");
                else Assert.That(World.GetComponent<Parent>(e).Value, Is.EqualTo(p), $"frame {frame}: parent of {e}");
                var expectedKids = model.Where(kv => kv.Value == e).Select(kv => kv.Key).ToList();
                Assert.That(Children(e), Is.EquivalentTo(expectedKids), $"frame {frame}: children of {e}");
            }
            foreach (ChunkView chunk in World.Query().With<CleanupEntity>().Build().GetChunkIterator())
                for (int i = 0; i < chunk.Count; i++)
                {
                    Entity x = chunk.Entities[i];
                    Assert.That(keep.Contains(x), Is.True, "only user cleanup components keep a destroyed entity");
                    Assert.That(World.HasComponent<PreviousParent>(x) || World.HasBuffer<Child>(x), Is.False);
                }
            CheckInvariantsLive();
            CheckAgainstReference();
            if (keepWorld)
                foreach (var (e, before) in orphansOfDestroyed)
                {
                    float4x4 now = World.GetComponent<LocalToWorld>(e).Value;
                    float* p0 = (float*)&before, p1 = (float*)&now;
                    for (int k = 0; k < 16; k++)
                        Assert.That(p1[k], Is.EqualTo(p0[k]).Within(2e-3f * (1 + MathF.Abs(p0[k]))), $"frame {frame}: orphan {e} keeps its world matrix");
                }
        }
        // free the user cleanup components of destroyed entities
        World.RemoveComponent<CleanupA>(World.Query().With<CleanupA>().With<CleanupEntity>().Build());
    }

    static bool IsUnder(Dictionary<Entity, Entity> model, Entity x, Entity root)
    {
        for (int guard = 0; model.TryGetValue(x, out Entity p) && !p.IsNull && guard < 10_000; guard++)
        {
            if (p == root) return true;
            x = p;
        }
        return false;
    }

    /// <summary><see cref="CheckInvariants"/> for worlds that may hold pending entities with user cleanup components.</summary>
    void CheckInvariantsLive()
    {
        var expected = new Dictionary<Entity, List<Entity>>();
        foreach (ChunkView chunk in World.Query().With<Parent>().Build().GetChunkIterator())
            for (int i = 0; i < chunk.Count; i++)
            {
                Entity e = chunk.Entities[i];
                Entity p = World.GetComponent<Parent>(e).Value;
                Assert.That(IsLive(p), Is.True, "a child points at a dead parent after the sync");
                Assert.That(World.GetComponent<PreviousParent>(e).Value, Is.EqualTo(p));
                if (!expected.TryGetValue(p, out var l)) expected[p] = l = new List<Entity>();
                l.Add(e);
            }
        Assert.That(World.Query().With<PreviousParent>().Without<Parent>().Build().CalculateEntityCount(), Is.Zero);
        foreach (ChunkView chunk in World.Query().With<Child>().Build().GetChunkIterator())
            for (int i = 0; i < chunk.Count; i++)
            {
                Entity h = chunk.Entities[i];
                Assert.That(expected.ContainsKey(h), Is.True, "an entity without children keeps a Child buffer");
                Assert.That(Children(h), Is.EquivalentTo(expected[h]));
            }
    }

    // ---- wide splitting

    [TestCase(0)] [TestCase(1)] [TestCase(2)] [TestCase(3)] [TestCase(50)]
    public void WideSplittingEqualsSerial(int threshold)
    {
        // same forest, edits and order in two worlds: one serial without splitting, one split at every level possible
        var other = NativeWorld.Create();
        var parents2 = ParentSystem.Create(other);
        var ltw2 = LocalToWorldSystem.Create(other);
        try
        {
            _ltw.WideSplitThreshold = 0;
            ltw2.WideSplitThreshold = threshold;
            var rngA = new Random(40);
            var rngB = new Random(40);
            var listA = BuildForest(World, rngA, 20, 5);
            var listB = BuildForest(other, rngB, 20, 5);
            // plus one wide root and a wide node below a narrow one
            Entity wa = World.CreateEntity(LocalTransform.FromPosition(1, 2, 3), new LocalToWorld());
            Entity wb = other.CreateEntity(LocalTransform.FromPosition(1, 2, 3), new LocalToWorld());
            Entity na = World.CreateEntity(LocalTransform.FromPosition(0, 1, 0), new LocalToWorld(), new Parent { Value = wa });
            Entity nb = other.CreateEntity(LocalTransform.FromPosition(0, 1, 0), new LocalToWorld(), new Parent { Value = wb });
            for (int i = 0; i < 300; i++)
            {
                var t = TransformMathTests.RandomTransform(rngA);
                rngB.NextSingle(); rngB.NextSingle(); rngB.NextSingle(); rngB.NextSingle(); rngB.NextSingle(); rngB.NextSingle(); rngB.NextSingle(); rngB.NextSingle();
                listA.Add(World.CreateEntity(t, new LocalToWorld(), new Parent { Value = i % 2 == 0 ? wa : na }));
                listB.Add(other.CreateEntity(t, new LocalToWorld(), new Parent { Value = i % 2 == 0 ? wb : nb }));
            }
            listA.Add(wa); listA.Add(na); listB.Add(wb); listB.Add(nb);
            var serial = ScheduleOptions.Threads(1);
            var parallel = new ScheduleOptions { MinItemsPerThread = 1, BatchesPerThread = 64 };
            for (int frame = 0; frame < 6; frame++)
            {
                for (int i = 0; frame > 0 && i < listA.Count; i += 5 + frame)
                {
                    var t = TransformMathTests.RandomTransform(rngA);
                    World.SetComponent(listA[i], t);
                    other.SetComponent(listB[i], t);
                }
                World.IncrementVersion();
                other.IncrementVersion();
                _parents.Run(World);
                _ltw.Run(World, serial);
                parents2.Run(other);
                ltw2.Run(other, frame % 2 == 0 ? parallel : serial);
                for (int i = 0; i < listA.Count; i++)
                    Assert.That(World.GetComponent<LocalToWorld>(listA[i]).Value.Equals(other.GetComponent<LocalToWorld>(listB[i]).Value),
                        Is.True, $"entity {i} frame {frame}");
            }
            CheckAgainstReference();
        }
        finally
        {
            parents2.Dispose();
            ltw2.Dispose();
            other.Dispose();
        }
    }

    [Test]
    public void WideRootAndDeepWideNode()
    {
        var rng = new Random(41);
        Entity root = Node(rng, default);
        for (int i = 0; i < 3000; i++) Node(rng, root);
        Entity mid = Node(rng, Node(rng, root));
        for (int i = 0; i < 2000; i++) Node(rng, i % 10 == 0 ? mid : Node(rng, mid));
        _ltw.WideSplitThreshold = 64;
        Update(new ScheduleOptions { MinItemsPerThread = 16 });
        CheckAgainstReference();
        World.SetComponent(root, LocalTransform.FromPosition(5, 0, 0));
        Update(new ScheduleOptions { MinItemsPerThread = 16 });
        CheckAgainstReference();
        World.SetComponent(mid, LocalTransform.FromPosition(0, 5, 0));
        Update(new ScheduleOptions { MinItemsPerThread = 16 });
        CheckAgainstReference();
    }

    [Test]
    public void BeginEndUpdateWithWideRounds()
    {
        var rng = new Random(42);
        Entity root = Node(rng, default);
        for (int i = 0; i < 600; i++) Node(rng, i % 3 == 0 ? root : default);
        BuildForest(World, rng, 10, 3);
        _ltw.WideSplitThreshold = 8;
        for (int frame = 0; frame < 3; frame++)
        {
            World.IncrementVersion();
            if (frame > 0) World.SetComponent(root, LocalTransform.FromPosition(frame, 0, 0));
            _parents.Run(World);
            LocalToWorldPass pass = _ltw.BeginUpdate(World, splitWide: true);
            if (pass.RunMark) pass.ChildrenQuery.ScheduleParallel(pass.MarkJob, ScheduleOptions.Threads(1));
            int n = pass.RootsQuery.UpdateChunkCache();
            for (int i = 0; i < n; i++) pass.RootJob.Execute(pass.RootsQuery.GetChunk(i), i);
            n = pass.RootsWithChildrenQuery.UpdateChunkCache();
            for (int i = 0; i < n; i++) pass.ChildJob.Execute(pass.RootsWithChildrenQuery.GetChunk(i), i);
            int rounds = 0;
            while (_ltw.NextWideBatch(ref pass, out int count))
            {
                rounds++;
                for (int start = 0; start < count; start += 7) pass.WideJob.Execute(start, Math.Min(count, start + 7), 0);
            }
            Assert.That(rounds, Is.GreaterThan(0));
            _ltw.EndUpdate(pass);
            CheckAgainstReference();
        }
    }

    [Test]
    public void WideUpdatesDoNotAllocate()
    {
        var rng = new Random(43);
        Entity root = Node(rng, default);
        var kids = new List<Entity>();
        for (int i = 0; i < 2000; i++) kids.Add(Node(rng, root));
        _ltw.WideSplitThreshold = 16;
        var options = new ScheduleOptions { MinItemsPerThread = 64 };
        for (int i = 0; i < 4; i++) { World.SetComponent(root, LocalTransform.FromPosition(i, 0, 0)); Update(options); }
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 20; i++)
        {
            World.SetComponent(root, LocalTransform.FromPosition(i, 1, 0));
            Update(options);
        }
        Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);
        CheckAgainstReference();
    }

    // ---- static

    [Test]
    public void StaticChildrenIgnoreMovingAncestors()
    {
        var rng = new Random(44);
        Entity root = Node(rng, default);
        Entity fixedChild = Node(rng, root);
        World.AddComponent<Static>(fixedChild);
        Entity underFixed = Node(rng, fixedChild);        // dynamic child of a static entity
        Entity moving = Node(rng, root);
        Update();
        CheckAgainstReference();                         // computed once, under the root as it was
        Update();                                        // (a change is seen by two updates, see WritesAfterTheUpdate..)
        float4x4 fixedWorld = World.GetComponent<LocalToWorld>(fixedChild).Value;
        float4x4 underWorld = World.GetComponent<LocalToWorld>(underFixed).Value;

        World.SetComponent(root, LocalTransform.FromPosition(10, 0, 0));
        Update();
        Assert.That(World.GetComponent<LocalToWorld>(fixedChild).Value.Equals(fixedWorld), Is.True, "a static entity does not follow");
        Assert.That(World.GetComponent<LocalToWorld>(underFixed).Value.Equals(underWorld), Is.True, "and neither does its subtree");
        Assert.That(World.GetComponent<LocalToWorld>(moving).Value.Equals(Reference(moving)), Is.True);

        // its own edit is applied, under the parent as it is now; its dynamic child follows it
        World.SetComponent(fixedChild, LocalTransform.FromPosition(0, 2, 0));
        Update();
        CheckAgainstReference();
        // a change below a static entity is still seen (the mark pass climbs through it)
        World.SetComponent(root, LocalTransform.FromPosition(20, 0, 0));
        World.SetComponent(underFixed, LocalTransform.FromPosition(0, 0, 3));
        Update();
        float4x4 expected = math.mul(World.GetComponent<LocalToWorld>(fixedChild).Value, World.GetComponent<LocalTransform>(underFixed).ToMatrix());
        Assert.That(World.GetComponent<LocalToWorld>(underFixed).Value.Equals(expected), Is.True);
        // without the tag it follows again
        World.RemoveComponent<Static>(fixedChild);
        Update();
        CheckAgainstReference();
        // a full update recomputes statics too
        World.AddComponent<Static>(fixedChild);
        Update();
        World.SetComponent(root, LocalTransform.FromPosition(30, 0, 0));
        Update();
        _ltw.RequestFullUpdate();
        Update();
        CheckAgainstReference();
    }

    // ---- reparent keeping the world transform

    [Test]
    public void SetParentKeepWorldKeepsTheWorldMatrix([Values] bool ptm)
    {
        var rng = new Random(45);
        Entity a = Node(rng, default), b = Node(rng, a), c = Node(rng, b, ptm), d = Node(rng, default), e = Node(rng, d);
        Update();
        // edits since the last update count: move a first, then reparent c under e
        World.SetComponent(a, LocalTransform.FromPositionRotation(new float3(1, 2, 3), quaternion.RotateY(0.3f)));
        float4x4 before = TransformHelpers.ComputeWorldMatrix(World, c);
        TransformHelpers.SetParentKeepWorld(World, c, e);
        Assert.That(World.GetComponent<Parent>(c).Value, Is.EqualTo(e));
        Update();
        CheckInvariants();
        CheckAgainstReference();
        AssertClose(World.GetComponent<LocalToWorld>(c).Value, before);
        // to a root
        before = World.GetComponent<LocalToWorld>(c).Value;
        TransformHelpers.SetParentKeepWorld(World, c, Entity.Null);
        Update();
        Assert.That(World.HasComponent<Parent>(c), Is.False);
        AssertClose(World.GetComponent<LocalToWorld>(c).Value, before);
        // back under a, which has no children left but b
        TransformHelpers.SetParentKeepWorld(World, c, b);
        Update();
        AssertClose(World.GetComponent<LocalToWorld>(c).Value, before);
        Assert.Throws<InvalidOperationException>(() => TransformHelpers.SetParentKeepWorld(World, a, c), "cycle");
        Assert.Throws<InvalidOperationException>(() => TransformHelpers.SetParentKeepWorld(World, a, a), "self");
        CheckInvariants();
    }

    static void AssertClose(float4x4 actual, float4x4 expected)
    {
        float* pa = (float*)&actual, pe = (float*)&expected;
        for (int k = 0; k < 16; k++) Assert.That(pa[k], Is.EqualTo(pe[k]).Within(1e-3f * (1 + MathF.Abs(pe[k]))), $"element {k}");
    }

    /// <summary>Exists and is not pending cleanup (a destroyed child or parent waits for the ParentSystem).</summary>
    bool IsLive(Entity e) => World.Exists(e) && !World.HasComponent<CleanupEntity>(e);

    bool IsDescendantOrSelf(Entity candidate, Entity root)
    {
        for (Entity x = candidate; ; )
        {
            if (x == root) return true;
            if (!IsLive(x) || !World.HasComponent<Parent>(x)) return false;
            x = World.GetComponent<Parent>(x).Value;
        }
    }

    struct Mover : ISystem
    {
        public NativeQuery Query;
        public void Update(ref SystemContext ctx)
        {
            foreach (ChunkView chunk in Query.GetChunkIterator())
            {
                var lt = chunk.GetComponents<LocalTransform>(ComponentType<LocalTransform>.Value);
                for (int i = 0; i < chunk.Count; i++) lt[i].Position.x += 1f;
                chunk.MarkChanged(ComponentType<LocalTransform>.Value, ctx.World.GlobalVersion);
            }
        }
    }

    [Test]
    public void RunsInTheScheduler()
    {
        var rng = new Random(20);
        Entity root = World.CreateEntity(LocalTransform.Identity, new LocalToWorld());
        Entity kid = World.CreateEntity(LocalTransform.FromPosition(0, 1, 0), new LocalToWorld(), new Parent { Value = root });
        using var scheduler = new SystemScheduler();
        var roots = World.Query().With<LocalTransform>().Without<Parent>().Build();
        scheduler.Add(new Mover { Query = roots }, SystemDesc.FromQuery(roots.Desc).Write<LocalTransform>());
        TransformSystemIds ids = TransformSystems.Add(scheduler, World);
        Assert.That(scheduler.GetDependencies(ids.LocalToWorld), Does.Contain(ids.Parent));
        for (int f = 1; f <= 3; f++)
        {
            World.IncrementVersion();
            scheduler.Run(World);
            Assert.That(World.GetComponent<LocalToWorld>(kid).Position.x, Is.EqualTo((float)f));
            Assert.That(World.GetComponent<LocalToWorld>(kid).Position.y, Is.EqualTo(1f));
        }
        TransformSystems.Dispose(scheduler, ids);
    }

    [Test]
    public void BeginEndUpdateByChunkIndex()
    {
        // the path a Unity IJobParallelFor would take: chunk caches plus GetChunk(i)
        var rng = new Random(21);
        BuildForest(World, rng, 50, 3);
        World.IncrementVersion();
        _parents.Run(World);
        LocalToWorldPass pass = _ltw.BeginUpdate(World);
        Assert.That(pass.Full, Is.True);
        int n = pass.RootsQuery.UpdateChunkCache();
        for (int i = 0; i < n; i++) pass.RootJob.Execute(pass.RootsQuery.GetChunk(i), i);
        n = pass.RootsWithChildrenQuery.UpdateChunkCache();
        for (int i = 0; i < n; i++) pass.ChildJob.Execute(pass.RootsWithChildrenQuery.GetChunk(i), i);
        _ltw.EndUpdate(pass);
        CheckAgainstReference();
    }
}
