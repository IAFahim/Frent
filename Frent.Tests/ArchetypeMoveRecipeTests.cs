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

    [Test]
    public void ContiguousHandleAddsSkipRecipesAndKeepCallbackOrder()
    {
        using var world = new World();
        var first = world.Create(new Slot<decimal>(11), (short)22, 33L);
        var last = world.Create(new Slot<decimal>(44), (short)55, 66L);
        var marker = world.Create(new Slot<decimal>(77), 8d, true, 9m, (short)88, 99L);
        using var flag = ComponentHandle.Create(false);
        using var amount = ComponentHandle.Create(41m);
        using var weight = ComponentHandle.Create(5d);
        var added = new List<Type>();
        world.ComponentAdded += (entity, id) =>
        {
            Assert.That(entity.Get<double>(), Is.EqualTo(5d));
            Assert.That(entity.Get<decimal>(), Is.EqualTo(41m));
            Assert.That(entity.Get<bool>(), Is.False);
            added.Add(id.Type);
        };
        var from = world.EntityTable[first.EntityID].Archetype;
        var to = world.EntityTable[marker.EntityID].Archetype;
        first.AddFromHandles(flag, amount, weight);
        last.AddFromHandles(flag, amount, weight);
        Assert.That(added, Is.EqualTo(new[] { typeof(bool), typeof(decimal), typeof(double), typeof(bool), typeof(decimal), typeof(double) }));
        foreach (var (row, n) in new[] { (first, 11), (last, 44), (marker, 77) })
        {
            Assert.That(row.Get<Slot<decimal>>().Value, Is.EqualTo(n));
            Assert.That(row.Get<short>(), Is.EqualTo((short)(n + 11)));
            Assert.That(row.Get<long>(), Is.EqualTo(n + 22L));
        }
        Assert.That(marker.Get<bool>(), Is.True);
        Assert.That(marker.Get<decimal>(), Is.EqualTo(9m));
        Assert.That(marker.Get<double>(), Is.EqualTo(8d));
        for (int i = 0; i < 32; i++)
            GC.KeepAlive(ArchetypeMovePlan.Create(from, to));
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 32; i++)
            GC.KeepAlive(ArchetypeMovePlan.Create(from, to));
        Assert.That(GC.GetAllocatedBytesForCurrentThread() - start, Is.LessThanOrEqualTo(64 * 32));
    }

    [Test]
    public void NoncontiguousHandleAddsPreserveReorderedColumnsAndDestroyers()
    {
        using var world = new World();
        var first = world.Create(new Slot<byte>(1), 2UL, 3m);
        var last = world.Create(new Slot<byte>(4), 5UL, 6m);
        var marker = world.Create(false, 9m, new Slot<byte>(7), 8UL, 10d);
        using var flag = ComponentHandle.Create(true);
        using var weight = ComponentHandle.Create(12d);
        first.AddFromHandles(weight, flag);
        last.AddFromHandles(weight, flag);
        Assert.That(first.Get<decimal>(), Is.EqualTo(3m));
        Assert.That(first.Get<ulong>(), Is.EqualTo(2UL));
        Assert.That(last.Get<decimal>(), Is.EqualTo(6m));
        Assert.That(last.Get<ulong>(), Is.EqualTo(5UL));
        Assert.That(marker.Get<Slot<byte>>().Value, Is.EqualTo(7));
        Component.RegisterComponent<DropNative<byte>>();
        Component.RegisterComponent<DropNative<short>>();
        Destroyed.Clear();
        var owner = world.Create(new DropNative<byte>(1), new DropNative<short>(2), "kept");
        owner.AddFromHandles(flag, weight);
        Assert.That(owner.Get<string>(), Is.EqualTo("kept"));
        Assert.That(Destroyed, Is.Empty);
        owner.Remove<DropNative<byte>>();
        owner.Remove<DropNative<short>>();
        Assert.That(Destroyed, Is.EqualTo(new[] { 1, 2 }));
    }
}
