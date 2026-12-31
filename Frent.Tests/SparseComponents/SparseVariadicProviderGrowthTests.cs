using Frent.Components;
using Frent.Core;
using Frent.Marshalling;

namespace Frent.Tests.SparseComponents;

internal sealed class SparseVariadicProviderGrowthTests
{
    [Test]
    public void ProviderGrowthBeforeAnOrdinaryVariadicSparseUpdatePreservesWrites(
        [Values] bool targeted, [Values] bool entityAware, [Values] bool preGrown,
        [Values] bool growReceiver)
    {
        var provider = new DeferredUniformProvider(true);
        using var world = new World(provider, updateDeferredCreationEntities: false);
        Assert.That(world.UseStableSparseUpdates, Is.False);

        Entity Create(int value, bool withReceiver = true)
        {
            var left = new SparseGrowthLeft(value * 10);
            var right = new SparseGrowthRight(value * 100);
            if (!withReceiver)
                return world.Create(left, right);
            return entityAware
                ? world.Create(left, right, new SparseGrowthEntity { Value = value })
                : world.Create(left, right, new SparseGrowthOrdinary { Value = value });
        }

        (int? Receiver, int Left, int Right) Read(Entity entity, bool withReceiver)
        {
            bool present = entityAware
                ? entity.TryGet<SparseGrowthEntity>(out _)
                : entity.TryGet<SparseGrowthOrdinary>(out _);
            Assert.That(present, Is.EqualTo(withReceiver));
            int? receiver = withReceiver
                ? entityAware ? entity.Get<SparseGrowthEntity>().Value : entity.Get<SparseGrowthOrdinary>().Value
                : null;
            return (receiver, entity.Get<SparseGrowthLeft>().Value, entity.Get<SparseGrowthRight>().Value);
        }

        (int? Receiver, int Left, int Right) Expected(int value, int writes, bool withReceiver)
        {
            int delta = writes * 7;
            return (withReceiver ? value + delta : null, value * 10 + delta, value * 100 + delta);
        }

        (int Count, int Capacity) Describe<T>() where T : ISparseComponent
        {
            int count = WorldMarshal.GetSparseSet<T>(world, out var rows, out _, out _);
            return (count, rows.Length);
        }

        ((int Count, int Capacity) Receiver, (int Count, int Capacity) Left,
            (int Count, int Capacity) Right) Storage() =>
            (entityAware ? Describe<SparseGrowthEntity>() : Describe<SparseGrowthOrdinary>(),
                Describe<SparseGrowthLeft>(), Describe<SparseGrowthRight>());

        void Run()
        {
            if (targeted)
                world.UpdateComponent(entityAware ? Component<SparseGrowthEntity>.ID : Component<SparseGrowthOrdinary>.ID);
            else
                world.Update();
        }

        Entity[] roots = [Create(1), Create(2), Create(3)];
        if (preGrown)
        {
            Entity first = Create(-1);
            Entity second = Create(-2);
            second.Delete();
            first.Delete();
        }
        int initialCapacity = preGrown ? 8 : 4;
        Assert.That(Storage(), Is.EqualTo(((3, initialCapacity), (3, initialCapacity), (3, initialCapacity))));

        Entity[] children = new Entity[2];
        bool spawned = false;
        provider.OnRequest = () =>
        {
            if (spawned)
                return;
            spawned = true;
            children[0] = Create(40, growReceiver);
            children[1] = Create(50, growReceiver);
            Assert.That(Read(children[0], growReceiver), Is.EqualTo(Expected(40, 0, growReceiver)));
            Assert.That(Read(children[1], growReceiver), Is.EqualTo(Expected(50, 0, growReceiver)));
        };

        Run();
        Assert.That(provider.Requests, Is.EqualTo(1));
        var firstRoots = roots.Select(entity => Read(entity, true)).ToArray();
        var firstChildren = children.Select(entity => Read(entity, growReceiver)).ToArray();
        var firstStorage = Storage();

        Run();
        var expectedStorage = (growReceiver ? (5, 8) : (3, initialCapacity), (5, 8), (5, 8));
        int childWrites = growReceiver ? 1 : 0;
        Assert.Multiple(() =>
        {
            Assert.That(firstStorage, Is.EqualTo(expectedStorage));
            Assert.That(firstRoots, Is.EqualTo(new[] { Expected(1, 1, true), Expected(2, 1, true), Expected(3, 1, true) }));
            Assert.That(firstChildren, Is.EqualTo(new[] { Expected(40, 0, growReceiver), Expected(50, 0, growReceiver) }));
            Assert.That(provider.Requests, Is.EqualTo(2));
            Assert.That(Storage(), Is.EqualTo(expectedStorage));
            Assert.That(roots.Select(entity => Read(entity, true)),
                Is.EqualTo(new[] { Expected(1, 2, true), Expected(2, 2, true), Expected(3, 2, true) }));
            Assert.That(children.Select(entity => Read(entity, growReceiver)),
                Is.EqualTo(new[] { Expected(40, childWrites, growReceiver), Expected(50, childWrites, growReceiver) }));
        });
    }
}
