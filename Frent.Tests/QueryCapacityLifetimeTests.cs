using Frent.Components;
using Frent.Systems;

namespace Frent.Tests;

internal sealed class QueryCapacityLifetimeTests
{
    [TestCase(false)]
    [TestCase(true)]
    public void ReservationWaitsUntilTheOutermostQueryEnds(bool nested)
    {
        using var world = new World();
        var entity = world.Create(17);
        world.Create(true);
        var type = entity.Type;
        var archetype = world.EntityTable[entity.EntityID].Archetype;
        var originalCapacity = archetype.Capacity;
        var requested = originalCapacity + 32;

        world.Query<int>().Delegate<int>((ref int value) =>
        {
            if (nested)
                world.Query<bool>().Delegate<bool>((ref bool _) => world.EnsureCapacity(type, requested));
            else
                world.EnsureCapacity(type, requested);

            Assert.That(archetype.Capacity, Is.EqualTo(originalCapacity));
            world.EnsureCapacity(type, requested - 1);
            Assert.That(archetype.Capacity, Is.EqualTo(originalCapacity));
            value += 3;
        });

        Assert.That(archetype.Capacity, Is.GreaterThanOrEqualTo(requested));
        Assert.That(entity.Get<int>(), Is.EqualTo(20));
    }

    [Test]
    public void ThrownCallbackStillAppliesQueuedReservation()
    {
        using var world = new World();
        var entity = world.Create(17);
        var type = entity.Type;
        var archetype = world.EntityTable[entity.EntityID].Archetype;
        var originalCapacity = archetype.Capacity;

        Assert.Throws<InvalidOperationException>(() => world.Query<int>().Delegate<int>((ref int value) =>
        {
            world.EnsureCapacity(type, originalCapacity + 32);
            Assert.That(archetype.Capacity, Is.EqualTo(originalCapacity));
            throw new InvalidOperationException();
        }));

        Assert.That(archetype.Capacity, Is.GreaterThanOrEqualTo(originalCapacity + 32));
        Assert.That(entity.Get<int>(), Is.EqualTo(17));
    }
}
