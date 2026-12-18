using Frent.Components;
using Frent.Core;
using Frent.Core.Archetypes;

namespace Frent.Tests;

[NonParallelizable]
internal sealed partial class ArchetypeMoveRecipeTests
{
    private static readonly List<int> Destroyed = new();
    internal partial record struct DropNative<T>(int Mark) : IDestroyable
    {
        public void Destroy() => Destroyed.Add(Mark);
    }
    internal sealed partial class DropManaged(int mark) : IDestroyable
    {
        internal int Mark => mark;
        public void Destroy() => Destroyed.Add(mark);
    }

    [Test]
    public void ColdPureNativeDeleteUsesExistingColumnMetadata()
    {
        long bytes = 0;
        for (int i = 0; i < 64; i++)
        {
            using var world = new World();
            var first = world.Create((byte)0, 10, 20L, default(System.Numerics.Matrix4x4));
            var survivor = world.Create((byte)1, 11, 21L, System.Numerics.Matrix4x4.Identity);
            long before = GC.GetAllocatedBytesForCurrentThread();
            first.Delete();
            long used = GC.GetAllocatedBytesForCurrentThread() - before;
            if (i >= 32)
                bytes += used;
            Assert.That(first.IsAlive, Is.False);
            Assert.That(survivor.Get<byte>(), Is.EqualTo(1));
            Assert.That(survivor.Get<int>(), Is.EqualTo(11));
            Assert.That(survivor.Get<long>(), Is.EqualTo(21));
            Assert.That(survivor.Get<System.Numerics.Matrix4x4>(), Is.EqualTo(System.Numerics.Matrix4x4.Identity));
            Assert.That(world.EntityCount, Is.EqualTo(1));
        }
        Assert.That(bytes, Is.Zero);
    }

    [Test]
    public void NativeDestroyersStillRunOnSingleAndBulkDeletes()
    {
        using var world = new World();
        Component.RegisterComponent<DropNative<byte>>();
        Destroyed.Clear();
        var first = world.Create(new DropNative<byte>(1), 11);
        var second = world.Create(new DropNative<byte>(2), 22);
        var third = world.Create(new DropNative<byte>(3), 33);
        first.Delete();
        Assert.That(third.Get<int>(), Is.EqualTo(33));
        Assert.That(Destroyed, Is.EqualTo(new[] { 1 }));
        world.Query<DropNative<byte>>().DeleteAll();
        Assert.That(second.IsAlive || third.IsAlive, Is.False);
        Assert.That(Destroyed, Is.EqualTo(new[] { 1, 3, 2 }));
    }

    [Test]
    public void ColdNativePlanAllocatesOnlyItsResultAndExactOperations()
    {
        using var world = new World();
        var source = world.Create(1, (short)2, 3L);
        var destination = world.Create(4, (short)5, 6L, true);
        var from = world.EntityTable[source.EntityID].Archetype;
        var to = world.EntityTable[destination.EntityID].Archetype;
        for (int i = 0; i < 64; i++) GC.KeepAlive(ArchetypeMovePlan.Create(from, to));

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 64; i++) GC.KeepAlive(ArchetypeMovePlan.Create(from, to));
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.That(bytes, Is.LessThanOrEqualTo(128 * 64));

        source.Add(true);
        Assert.That(source.Get<int>(), Is.EqualTo(1));
        Assert.That(source.Get<bool>(), Is.True);
    }

    [Test]
    public void FirstMoveCachesOnlyThePlanAndKeepsItOnPromotion()
    {
        long bytes = 0;
        for (int i = 0; i < 64; i++)
        {
            using var world = new World();
            var mover = world.Create(1, (short)2, 3L);
            var other = world.Create(4, (short)5, 6L);
            var target = world.Create(7, (short)8, 9L, false);
            var from = world.EntityTable[mover.EntityID].Archetype;
            var to = world.EntityTable[target.EntityID].Archetype;

            long before = GC.GetAllocatedBytesForCurrentThread();
            mover.Add(true);
            long used = GC.GetAllocatedBytesForCurrentThread() - before;
            if (i >= 32)
                bytes += used;
            var first = from.GetMovePlan(to);

            mover.Remove<bool>();
            mover.Add(4.5);
            mover.Remove<double>();
            Assert.That(from.GetMovePlan(to), Is.SameAs(first));
            mover.Add(true);
            Assert.That(mover.Get<bool>(), Is.True);
            Assert.That(mover.Get<long>(), Is.EqualTo(3L));
            Assert.That(other.Get<short>(), Is.EqualTo((short)5));
            Assert.That(target.Get<bool>(), Is.False);
        }
        Assert.That(bytes, Is.LessThanOrEqualTo(128 * 32));
    }

    [Test]
    public void FirstMoveAndDeleteKeepMixedPayloadsAndDestructionOrder()
    {
        using var world = new World();
        Component.RegisterComponent<DropNative<byte>>();
        Component.RegisterComponent<DropNative<short>>();
        Component.RegisterComponent<DropNative<int>>();
        Component.RegisterComponent<DropNative<long>>();
        Component.RegisterComponent<DropNative<uint>>();
        Component.RegisterComponent<DropNative<ulong>>();
        Component.RegisterComponent<DropNative<bool>>();
        Component.RegisterComponent<DropNative<ushort>>();
        Component.RegisterComponent<DropNative<char>>();
        Component.RegisterComponent<DropManaged>();
        Component.RegisterComponent<long>();
        Component.RegisterComponent<string>();
        var marks = new object[] {
            new DropNative<byte>(1), new DropNative<short>(2), new DropNative<int>(3),
            new DropNative<long>(4), new DropNative<uint>(5), new DropNative<ulong>(6),
            new DropNative<bool>(7), new DropNative<ushort>(8), new DropNative<char>(9),
            new DropManaged(10), 917L, "first"
        };
        var first = world.CreateFromObjects(marks);
        var other = world.CreateFromObjects(marks[..^2].Concat(new object[] {111L, "second"}).ToArray());
        var order = marks.Take(10).Select((v,i)=>(v.GetType(),i+1)).ToDictionary(p=>p.Item1,p=>p.Item2);
        Destroyed.Clear();
        first.Add(true);
        Assert.That(Destroyed, Is.Empty);
        Assert.That(first.Get<long>(), Is.EqualTo(917));
        Assert.That(other.Get<long>(), Is.EqualTo(111));
        Assert.That(first.Get<string>(), Is.EqualTo("first"));
        Assert.That(other.Get<string>(), Is.EqualTo("second"));
        first.Remove<DropNative<int>>();
        Assert.That(Destroyed, Is.EqualTo(new[] {3}));
        var types = world.EntityTable[first.EntityID].Archetype.ArchetypeTypeArray;
        var expected = types.Skip(8).Concat(types.Take(8).Reverse()).Where(c=>order.ContainsKey(c.Type)).Select(c=>order[c.Type]);
        Destroyed.Clear();
        first.Delete();
        Assert.That(Destroyed, Is.EqualTo(expected));
        Assert.That(other.Get<DropNative<int>>().Mark, Is.EqualTo(3));
        Assert.That(other.Get<DropManaged>().Mark, Is.EqualTo(10));
    }

    private readonly record struct Slot<T>(int Value);

    [Test]
    public void SingleNativeSlotUsesOnlyThePlanForAnyGap()
    {
        using var world = new World();
        var first = world.Create(new Slot<int>(31), (byte)7, 9L);
        var survivor = world.Create(new Slot<int>(41), (byte)8, 10L);
        var front = world.Create(true, new Slot<int>(51), (byte)9, 11L);
        var middle = world.Create(new Slot<int>(61), 6m, (byte)10, 12L);
        var end = world.Create(new Slot<int>(71), (byte)11, 13L, 7d);
        var source = world.EntityTable[first.EntityID].Archetype;
        foreach (var target in new[] { front, middle, end })
        {
            var destination = world.EntityTable[target.EntityID].Archetype;
            long bytes = 0;
            for (int i = 0; i < 64; i++)
            {
                long start = GC.GetAllocatedBytesForCurrentThread();
                GC.KeepAlive(ArchetypeMovePlan.Create(source, destination));
                GC.KeepAlive(ArchetypeMovePlan.Create(destination, source));
                if (i >= 32)
                    bytes += GC.GetAllocatedBytesForCurrentThread() - start;
            }
            Assert.That(bytes, Is.LessThanOrEqualTo(128 * 32));
        }
        first.Add(false);
        front.Remove<bool>();
        Assert.That(first.Get<bool>(), Is.False);
        Assert.That(first.Get<long>(), Is.EqualTo(9L));
        Assert.That(front.Get<byte>(), Is.EqualTo(9));
        Assert.That(survivor.Get<Slot<int>>().Value, Is.EqualTo(41));
        first.Remove<bool>();
        first.Add(8m);
        middle.Remove<decimal>();
        Assert.That(first.Get<decimal>(), Is.EqualTo(8m));
        Assert.That(first.Get<Slot<int>>().Value, Is.EqualTo(31));
        Assert.That(middle.Get<long>(), Is.EqualTo(12L));
        first.Remove<decimal>();
        first.Add(2d);
        Assert.That(end.Get<double>(), Is.EqualTo(7d));
        Assert.That(first.Get<double>(), Is.EqualTo(2d));
        first.Remove<double>();
        Assert.That(first.Get<byte>(), Is.EqualTo(7));
    }

    [Test]
    public void NativeBulkCopiesBothSidesOfAGapAndFallsBackOnReordering()
    {
        using var world = new World();
        var marker = world.Create(new Slot<long>(100), 33m, (short)3, 456UL);
        var rows = Enumerable.Range(0, 70).Select(i => world.Create(new Slot<long>(i), (short)(i + 2), 1000UL + (ulong)i)).ToArray();
        world.Query<Slot<long>>().AddComponent(99m);
        Assert.That(marker.Get<decimal>(), Is.EqualTo(33m));
        foreach (var row in rows)
            Assert.That(row.Get<decimal>(), Is.EqualTo(99m));
        world.Query<Slot<long>>().RemoveComponent<decimal>();
        Assert.That(marker.Get<ulong>(), Is.EqualTo(456UL));
        foreach (var row in rows)
        {
            var index = row.Get<Slot<long>>().Value;
            Assert.That(row.Get<short>(), Is.EqualTo((short)(index + 2)));
            Assert.That(row.Get<ulong>(), Is.EqualTo(1000UL + (ulong)index));
        }
        var reversed = world.Create(new Slot<long>(120), false, 800UL, (short)34);
        marker.Add(true);
        Assert.That(marker.Get<ulong>(), Is.EqualTo(456UL));
        Assert.That(marker.Get<short>(), Is.EqualTo(3));
        reversed.Remove<bool>();
        Assert.That(reversed.Get<ulong>(), Is.EqualTo(800UL));
        Assert.That(reversed.Get<short>(), Is.EqualTo(34));
    }

    private struct IdentityTag;
    private struct IdentityReversedTag;
    internal partial record struct IdentityDense(int Value);
    internal partial record struct IdentitySparse(int Value) : ISparseComponent;

    [Test]
    public void ExactLayoutTagOmitsRecipeAndPreservesMixedRows()
    {
        using var world = new World();
        Component.RegisterComponent<DropNative<IdentityDense>>();
        Component.RegisterComponent<IdentitySparse>();
        Destroyed.Clear();
        var first = world.Create("first", new IdentityDense(10), new DropNative<IdentityDense>(1), new IdentitySparse(100));
        var second = world.Create("second", new IdentityDense(20), new DropNative<IdentityDense>(2), new IdentitySparse(200));
        var third = world.Create("third", new IdentityDense(30), new DropNative<IdentityDense>(3), new IdentitySparse(300));
        var origin = world.EntityTable[first.EntityID].Archetype;
        var reordered = world.CreateFromObjects([new IdentityDense(90), "reordered", new DropNative<IdentityDense>(9)], [Tag<IdentityReversedTag>.ID]);
        var reorderedTarget = world.EntityTable[reordered.EntityID].Archetype;

        Assert.That(first.Tag(Tag<IdentityTag>.ID), Is.True);
        var target = world.EntityTable[first.EntityID].Archetype;
        Assert.That(origin.ArchetypeTypeArray == target.ArchetypeTypeArray, Is.True);
        Assert.That(origin.ArchetypeTypeArray == reorderedTarget.ArchetypeTypeArray, Is.False);
        Assert.That(third.Get<string>(), Is.EqualTo("third"));
        Assert.That(third.Get<IdentityDense>().Value, Is.EqualTo(30));
        Assert.That(third.Get<IdentitySparse>().Value, Is.EqualTo(300));

        Assert.That(third.Tag(Tag<IdentityReversedTag>.ID), Is.True);
        Assert.That(third.Get<string>(), Is.EqualTo("third"));
        Assert.That(third.Get<IdentityDense>().Value, Is.EqualTo(30));
        Assert.That(third.Get<IdentitySparse>().Value, Is.EqualTo(300));
        Assert.That(reordered.Get<string>(), Is.EqualTo("reordered"));

        world.CreateQuery().With<IdentityDense>().Untagged<IdentityTag>().Untagged<IdentityReversedTag>().Build().Tag<IdentityTag>();
        Assert.That(second.Tagged<IdentityTag>(), Is.True);
        Assert.That(first.Get<string>(), Is.EqualTo("first"));
        Assert.That(first.Get<IdentityDense>().Value, Is.EqualTo(10));
        Assert.That(first.Get<IdentitySparse>().Value, Is.EqualTo(100));
        Assert.That(second.Get<string>(), Is.EqualTo("second"));
        Assert.That(second.Get<IdentityDense>().Value, Is.EqualTo(20));
        Assert.That(second.Get<IdentitySparse>().Value, Is.EqualTo(200));
        Assert.That(second.Get<DropNative<IdentityDense>>().Mark, Is.EqualTo(2));
        Assert.That(Destroyed, Is.Empty);
        second.Delete();
        third.Delete();
        first.Delete();
        Assert.That(Destroyed, Is.EqualTo(new[] { 2, 3, 1 }));

        var field = typeof(ArchetypeMovePlan).GetField("_ops", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        Assert.That(field.GetValue(origin.GetMovePlan(target)), Is.SameAs(Array.Empty<int>()));
        Assert.That(((int[])field.GetValue(origin.GetMovePlan(reorderedTarget))!).Length, Is.GreaterThan(0));
    }

    internal partial record struct InlineDense(int Value);
    internal partial record struct InlineSparse(int Value) : ISparseComponent;
    internal partial record struct InlineTail(int Value);
    internal partial record struct InlineBulk(int Value);

    [Test]
    public void SmallMixedAddOmitsRecipeForNoncontiguousDestinations()
    {
        using var world = new World();
        Component.RegisterComponent<InlineDense>();
        Component.RegisterComponent<InlineSparse>();
        Component.RegisterComponent<InlineTail>();
        Component.RegisterComponent<bool>();
        Component.RegisterComponent<InlineBulk>();
        Component.RegisterComponent<DropNative<InlineDense>>();
        Component.RegisterComponent<DropManaged>();
        Destroyed.Clear();
        var first = world.Create("one", new InlineDense(10), new DropNative<InlineDense>(1), new DropManaged(11), new InlineSparse(100));
        var second = world.Create("two", new InlineDense(20), new DropNative<InlineDense>(2), new DropManaged(12), new InlineSparse(200));
        var third = world.Create("three", new InlineDense(30), new DropNative<InlineDense>(3), new DropManaged(13), new InlineSparse(300));
        var source = world.EntityTable[first.EntityID].Archetype;
        var occupied = world.CreateFromObjects([new DropManaged(19), new InlineTail(90), new InlineDense(90), true, "occupied", new DropNative<InlineDense>(9)]);
        var added = world.EntityTable[occupied.EntityID].Archetype;
        var occupiedBulk = world.CreateFromObjects([new InlineBulk(70), new DropNative<InlineDense>(7), "bulk target", new DropManaged(17), new InlineDense(70)]);
        var bulk = world.EntityTable[occupiedBulk.EntityID].Archetype;
        Assert.That(source.ArchetypeTypeArray.Length, Is.EqualTo(4));
        Assert.That(added.ArchetypeTypeArray.Select(c => c.Type), Is.EqualTo(new[] { typeof(DropManaged), typeof(InlineTail), typeof(InlineDense), typeof(bool), typeof(string), typeof(DropNative<InlineDense>) }));

        using var tail = ComponentHandle.Create(new InlineTail(47));
        using var flag = ComponentHandle.Create(false);
        first.AddFromHandles(tail, flag);
        Assert.That(world.EntityTable[first.EntityID].Archetype, Is.SameAs(added));
        Assert.That(first.Get<InlineTail>().Value, Is.EqualTo(47));
        Assert.That(first.Get<bool>(), Is.False);
        Assert.That(first.Get<string>(), Is.EqualTo("one"));
        Assert.That(first.Get<InlineDense>().Value, Is.EqualTo(10));
        Assert.That(first.Get<InlineSparse>().Value, Is.EqualTo(100));
        Assert.That(first.Get<DropNative<InlineDense>>().Mark, Is.EqualTo(1));
        Assert.That(first.Get<DropManaged>().Mark, Is.EqualTo(11));
        Assert.That(third.Get<string>(), Is.EqualTo("three"));
        Assert.That(third.Get<DropManaged>().Mark, Is.EqualTo(13));
        Assert.That(occupied.Get<string>(), Is.EqualTo("occupied"));

        world.CreateQuery().With<InlineDense>().Without<InlineTail>().Without<InlineBulk>().Build().AddComponent(new InlineBulk(41));
        Assert.That(world.EntityTable[second.EntityID].Archetype, Is.SameAs(bulk));
        Assert.That(world.EntityTable[third.EntityID].Archetype, Is.SameAs(bulk));
        Assert.That(second.Get<string>(), Is.EqualTo("two"));
        Assert.That(second.Get<InlineDense>().Value, Is.EqualTo(20));
        Assert.That(second.Get<InlineSparse>().Value, Is.EqualTo(200));
        Assert.That(second.Get<InlineBulk>().Value, Is.EqualTo(41));
        Assert.That(second.Get<DropNative<InlineDense>>().Mark, Is.EqualTo(2));
        Assert.That(second.Get<DropManaged>().Mark, Is.EqualTo(12));
        Assert.That(third.Get<InlineDense>().Value, Is.EqualTo(30));
        Assert.That(third.Get<InlineSparse>().Value, Is.EqualTo(300));
        Assert.That(third.Get<InlineBulk>().Value, Is.EqualTo(41));
        Assert.That(occupiedBulk.Get<InlineBulk>().Value, Is.EqualTo(70));
        Assert.That(Destroyed, Is.Empty);
        second.Delete();
        Assert.That(third.Get<DropManaged>().Mark, Is.EqualTo(13));
        Assert.That(Destroyed, Is.EquivalentTo(new[] { 2, 12 }));

        var field = typeof(ArchetypeMovePlan).GetField("_ops", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        Assert.That(field.GetValue(source.GetMovePlan(added)), Is.SameAs(Array.Empty<int>()));
        Assert.That(field.GetValue(source.GetMovePlan(bulk)), Is.SameAs(Array.Empty<int>()));
        Assert.That(((int[])field.GetValue(added.GetMovePlan(source))!).Length, Is.GreaterThan(0));
    }

    internal partial record struct PackedA(int Value);
    internal partial record struct PackedB(short Value);
    internal partial record struct PackedC(long Value);
    internal partial record struct PackedD(byte Value);
    internal partial record struct PackedE(uint Value);
    internal partial record struct PackedAdded(int Value);

    [Test]
    public void ReorderedNativeAddPacksRecipeAndPreservesOccupiedRows()
    {
        using var world = new World();
        Component.RegisterComponent<PackedAdded>();
        Entity New(int n) => world.Create(new PackedA(n), new PackedB((short)(n + 1)), new PackedC(n + 2),
            new PackedD((byte)(n + 3)), new PackedE((uint)(n + 4)));

        var first = New(10);
        var second = New(20);
        var third = New(30);
        var source = world.EntityTable[first.EntityID].Archetype;
        var occupied = world.CreateFromObjects([new PackedE(94), new PackedC(92), new PackedAdded(95),
            new PackedA(90), new PackedD(93), new PackedB(91)]);
        var target = world.EntityTable[occupied.EntityID].Archetype;

        first.Add(new PackedAdded(51));
        Check(first, 10, 51);
        Assert.That(world.EntityTable[first.EntityID].Archetype, Is.SameAs(target));
        Assert.That(third.Get<PackedC>().Value, Is.EqualTo(32));
        world.Query<PackedA>().AddComponent(new PackedAdded(61));
        Check(second, 20, 61);
        Check(third, 30, 61);
        Check(occupied, 90, 95);
        Assert.That(world.EntityTable[second.EntityID].Archetype, Is.SameAs(target));
        Assert.That(world.EntityTable[third.EntityID].Archetype, Is.SameAs(target));

        var field = typeof(ArchetypeMovePlan).GetField("_ops", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        Assert.That(((int[])field.GetValue(source.GetMovePlan(target))!).Length, Is.EqualTo(5));

        static void Check(Entity e, int n, int added)
        {
            Assert.That(e.Get<PackedA>().Value, Is.EqualTo(n));
            Assert.That(e.Get<PackedB>().Value, Is.EqualTo(n + 1));
            Assert.That(e.Get<PackedC>().Value, Is.EqualTo(n + 2));
            Assert.That(e.Get<PackedD>().Value, Is.EqualTo(n + 3));
            Assert.That(e.Get<PackedE>().Value, Is.EqualTo(n + 4));
            Assert.That(e.Get<PackedAdded>().Value, Is.EqualTo(added));
        }
    }

}
