namespace Frent.Native.Tests;

/// <summary>Safety builds: a DynamicBuffer handle taken by entity throws when used after its entity moved or died.</summary>
public class StaleBufferTests : WorldTest
{
    [SetUp]
    public void RequireSafety()
    {
        if (!JobSafety.Enabled) Assert.Ignore("Stale-handle checks are compiled only into Debug builds (FRENT_SAFETY).");
    }

    private (Entity A, Entity B) Two()
    {
        Entity a = World.CreateEntity(new Health(1));
        World.AddBuffer<Elem>(a).Add(new Elem(10));
        Entity b = World.CreateEntity(new Health(2));
        World.AddBuffer<Elem>(b).Add(new Elem(20));
        return (a, b);
    }

    [Test]
    public void Handle_throws_after_its_entity_moves()
    {
        var (a, _) = Two();
        var buf = World.GetBuffer<Elem>(a);
        World.AddComponent(a, new Velocity(1, 0, 0));
        Assert.Throws<InvalidOperationException>(() => _ = buf.Length);
        Assert.Throws<InvalidOperationException>(() => buf.Add(new Elem(1)));
        Assert.That(World.GetBuffer<Elem>(a)[0].V, Is.EqualTo(10), "a fresh handle works");
    }

    [Test]
    public void Handle_throws_when_another_entity_is_swapped_into_its_row()
    {
        var (a, b) = Two();
        var bufB = World.GetBuffer<Elem>(b);
        World.DestroyEntity(a); // b moves into a's row
        Assert.Throws<InvalidOperationException>(() => _ = bufB[0]);
        Assert.That(World.GetBuffer<Elem>(b)[0].V, Is.EqualTo(20));
    }

    [Test]
    public void Handle_throws_after_its_entity_dies()
    {
        var (_, b) = Two();
        var buf = World.GetBuffer<Elem>(b);
        World.DestroyEntity(b);
        Assert.Throws<InvalidOperationException>(() => buf.Clear());
    }

    [Test]
    public void Handle_survives_changes_that_leave_its_row_alone()
    {
        var (a, b) = Two();
        var buf = World.GetBuffer<Elem>(a);
        for (int i = 0; i < 100; i++) World.CreateEntity(new Health(i)); // other archetype
        World.AddBuffer<Elem>(World.CreateEntity(new Health(3))); // same archetype, appended after a
        World.AddComponent(b, new Velocity(0, 0, 0)); // b was last: nothing swaps into a's row
        for (int i = 0; i < 40; i++) buf.Add(new Elem(i)); // grows to the heap: the header stays in the chunk
        Assert.That(buf.Length, Is.EqualTo(41));
        Assert.That(World.GetBuffer<Elem>(a)[40].V, Is.EqualTo(39));
    }

    [Test]
    public void Lookup_handles_are_checked_too()
    {
        var (a, _) = Two();
        var lookup = World.GetBufferLookup<Elem>();
        var buf = lookup[a];
        Assert.That(lookup.TryGetBuffer(a, out var buf2), Is.True);
        World.AddComponent(a, new Velocity(1, 0, 0));
        Assert.Throws<InvalidOperationException>(() => _ = buf.Length);
        Assert.Throws<InvalidOperationException>(() => _ = buf2.Length);
    }
}
