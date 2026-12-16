using Frent.Core;

namespace Frent.Tests;

[NonParallelizable]
internal sealed class ArchetypeEdgeTests
{
    [OneTimeSetUp]
    public void Register()
    {
        Component.RegisterComponent<int>();
        Component.RegisterComponent<long>();
        Component.RegisterComponent<byte>();
        Component.RegisterComponent<bool>();
    }

    [Test]
    public void FirstLookupOfRegisteredEdgesUsesNoManagedScratch()
    {
        var tag = Tag<ArchetypeEdgeTests>.ID;
        var other = Tag<byte>.ID;
        var flag = Component<bool>.ID;
        object value = true;
        long bytes = 0;
        for (int i = 0; i < 64; i++)
        {
            using var world = new World();
            var mover = world.CreateFromObjects([10, 20L], [other]);
            var tagged = world.CreateFromObjects([11, 21L], [other, tag]);
            var added = world.CreateFromObjects([false, 22L, 12], [other]);
            var from = world.EntityTable[mover.EntityID].Archetype;
            var toTag = world.EntityTable[tagged.EntityID].Archetype;
            var toFlag = world.EntityTable[added.EntityID].Archetype;
            from.GetMovePlan(toTag);
            from.GetMovePlan(toFlag);
            toTag.GetMovePlan(from);
            toFlag.GetMovePlan(from);
            world.EnsureCapacity(tagged.Type, 2);
            world.EnsureCapacity(added.Type, 2);
            var original = mover.Type;

            long before = GC.GetAllocatedBytesForCurrentThread();
            bool changed = mover.Tag(tag);
            var taggedType = mover.Type;
            bool restored = mover.Untag(tag);
            mover.AddAs(flag, value);
            var addedType = mover.Type;
            bool result = mover.Get<bool>();
            mover.Remove(flag);
            long used = GC.GetAllocatedBytesForCurrentThread() - before;
            if (i >= 32)
                bytes += used;

            Assert.That(changed && restored && result, Is.True);
            Assert.That(taggedType, Is.EqualTo(tagged.Type));
            Assert.That(addedType, Is.EqualTo(added.Type));
            Assert.That(mover.Type, Is.EqualTo(original));
            Assert.That(mover.Get<int>(), Is.EqualTo(10));
            Assert.That(mover.Get<long>(), Is.EqualTo(20));
            Assert.That(added.Get<bool>(), Is.False);
            Assert.That(world.ArchetypeGraphEdges.Count, Is.EqualTo(4));
        }
        Assert.That(bytes, Is.Zero);
    }

    [Test]
    public void RemovingMiddleIdKeepsOtherColumnsAndTags()
    {
        using var world = new World();
        var first = Tag<short>.ID;
        var middle = Tag<int>.ID;
        var last = Tag<long>.ID;
        var row = world.CreateFromObjects([1, 2L, (byte)3], [first, middle, last]);
        row.Remove(Component<long>.ID);
        Assert.That(row.Untag(middle), Is.True);
        Assert.That(row.Type.HasTag(first) && row.Type.HasTag(last), Is.True);
        Assert.That(row.Type.HasTag(middle) || row.Has<long>(), Is.False);
        Assert.Throws<ComponentNotFoundException>(() => row.Remove(Component<long>.ID));
        Assert.Throws<InvalidOperationException>(() => row.AddAs(Component<int>.ID, 99));
        Assert.That(row.Get<int>(), Is.EqualTo(1));
        Assert.That(row.Get<byte>(), Is.EqualTo(3));
    }
}
