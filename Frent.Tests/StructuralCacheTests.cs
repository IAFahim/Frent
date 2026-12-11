namespace Frent.Tests;

public class StructuralCacheTests
{
    [Test]
    public void TransitionCachesContainNoManagedReferences()
    {
        static bool HasReferences<T>(in T _) => System.Runtime.CompilerServices.RuntimeHelpers.IsReferenceOrContainsReferences<T>();

        using var world = new World();
        Assert.That(HasReferences(in world.AddComponentLookup) || HasReferences(in world.RemoveComponentLookup) ||
            HasReferences(in world.AddTagLookup) || HasReferences(in world.RemoveTagLookup), Is.False);
    }

    [Test]
    public void DynamicTransitionsKeepValuesAndEventsAcrossCacheRollover()
    {
        static object Registered<T>(T value) where T : struct
        {
            Frent.Core.Component.RegisterComponent<T>();
            return value;
        }
        object[] values = [Registered((byte)1), Registered((sbyte)-2), Registered((short)-3), Registered((ushort)4),
            Registered(5), Registered(6u), Registered(-7L), Registered(8UL), Registered(9f), Registered(10d), Registered('k'), Registered(12m)];
        using var first = new World();
        using var second = new World();
        foreach (var world in new[] { first, second })
        {
            var anchor = new object();
            var e = world.Create(anchor);
            var events = new List<(Entity, Type, int)>();
            world.ComponentAdded += (entity, id) => events.Add((entity, id.Type, 0));
            world.TagTagged += (entity, id) => events.Add((entity, id.Type, 1));
            world.ComponentRemoved += (entity, id) => events.Add((entity, id.Type, 2));
            world.TagUntagged += (entity, id) => events.Add((entity, id.Type, 3));
            for (int pass = 0; pass < 2; pass++)
                foreach (var value in values)
                    for (int repeat = 0; repeat < 4; repeat++)
                    {
                        var type = value.GetType();
                        e.AddAs(type, value);
                        Assert.That(e.Tag(type), Is.True);
                        Assert.That(e.Tag(type), Is.False);
                        Assert.That(e.Get(type), Is.EqualTo(value));
                        e.Remove(type);
                        Assert.That(e.Has(type), Is.False);
                        Assert.That(e.Tagged(type), Is.True);
                        Assert.That(e.Untag(type), Is.True);
                        Assert.That(e.Untag(type), Is.False);
                        Assert.That(e.Get<object>(), Is.SameAs(anchor));
                        Assert.That(events, Is.EqualTo(new[] { (e, type, 0), (e, type, 1), (e, type, 2), (e, type, 3) }));
                        events.Clear();
                    }
        }
    }
}
