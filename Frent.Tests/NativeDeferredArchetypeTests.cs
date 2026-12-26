using Frent.Core;
using Frent.Components;
using Frent.Core.Archetypes;

namespace Frent.Tests;

[NonParallelizable]
internal sealed class NativeDeferredArchetypeTests
{
    private readonly record struct QueryKey(int Value);
    private readonly record struct NativeValue(int Value);
    private readonly record struct NativeTail(int Value);

    private static Archetype? Deferred(World world, Entity entity)
    {
        var normal = entity.AssertIsAlive(out _).Archetype;
        return world.WorldArchetypeTable[normal.ID.RawIndex].DeferredCreationArchetype;
    }

    [Test]
    public void NativeArchetypeLazilyReusesAndDisposesOneDeferredTwin()
    {
        Component.RegisterComponent<QueryKey>();
        Component.RegisterComponent<NativeValue>();
        Component.RegisterComponent<NativeTail>();

        int deferredSlot = 0;
        var results = new Entity[128];
        var marker = new string('m', 3);

        using (var world = new World())
        {
            var querySeed = world.Create(new QueryKey(1));
            var nativeSeed = world.Create(new NativeValue(7), new NativeTail(8));
            var managedSeed = world.Create(marker, new NativeTail(9));
            var eagerManaged = Deferred(world, managedSeed);
            Assert.That(Deferred(world, nativeSeed), Is.Null);
            Assert.That(eagerManaged, Is.Not.Null);

            foreach (var current in world.Query<QueryKey>().Entities)
            {
                Assert.That(current, Is.EqualTo(querySeed));
                Archetype? deferred = null;
                for (int i = 0; i < results.Length; i++)
                {
                    results[i] = world.Create(new NativeValue(i), new NativeTail(i + 100));
                    var next = Deferred(world, nativeSeed);
                    Assert.That(next, Is.Not.Null);
                    if (deferred is null)
                        deferred = next;
                    Assert.That(next, Is.SameAs(deferred));
                }
                deferredSlot = deferred!.RegistrySlot;
                Assert.That(deferredSlot, Is.GreaterThan(0));
                Assert.That(ArchetypeRegistry.Entries[deferredSlot].Archetype, Is.SameAs(deferred));
            }

            for (int i = 0; i < results.Length; i++)
            {
                Assert.That(results[i].Get<NativeValue>().Value, Is.EqualTo(i));
                Assert.That(results[i].Get<NativeTail>().Value, Is.EqualTo(i + 100));
            }
            Assert.That(nativeSeed.Get<NativeValue>().Value, Is.EqualTo(7));
            Assert.That(nativeSeed.Get<NativeTail>().Value, Is.EqualTo(8));
            Assert.That(managedSeed.Get<string>(), Is.SameAs(marker));
            Assert.That(managedSeed.Get<NativeTail>().Value, Is.EqualTo(9));
            Assert.That(Deferred(world, managedSeed), Is.SameAs(eagerManaged));
        }

        Assert.That(deferredSlot, Is.GreaterThan(0));
        Assert.That(ArchetypeRegistry.Entries[deferredSlot].Archetype, Is.Null);
        Assert.That(ArchetypeRegistry.Entries[deferredSlot].Components, Is.Null);
        Assert.That(ArchetypeRegistry.Entries[deferredSlot].ComponentTagTable, Is.Null);
    }
}

