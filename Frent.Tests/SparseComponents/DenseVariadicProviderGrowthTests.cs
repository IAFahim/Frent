using Frent.Components;
using Frent.Core;
using Frent.Marshalling;

namespace Frent.Tests.SparseComponents;

internal sealed class DenseVariadicProviderGrowthTests
{
    [Test]
    public void ProviderGrowthOfOnlySparseArgumentsPreservesDenseOwnerAndArgumentWrites(
        [Values] bool targeted, [Values] bool entityAware, [Values] bool preGrown)
    {
        var provider = new DeferredUniformProvider(true);
        using var world = new World(provider, updateDeferredCreationEntities: false);
        Assert.That(world.UseStableSparseUpdates, Is.False);

        Entity CreateRoot(int value)
        {
            var left = new SparseGrowthLeft(value * 10);
            var right = new SparseGrowthRight(value * 100);
            return entityAware
                ? world.Create(left, right, new DenseProviderGrowthEntity { Value = value })
                : world.Create(left, right, new DenseProviderGrowthOrdinary { Value = value });
        }

        Entity CreateArgs(int value) =>
            world.Create(new SparseGrowthLeft(value * 10), new SparseGrowthRight(value * 100));

        (int Receiver, int Left, int Right) ReadRoot(Entity entity)
        {
            if (entityAware)
                Assert.That(entity.Get<DenseProviderGrowthEntity>().Self, Is.EqualTo(entity));
            int value = entityAware
                ? entity.Get<DenseProviderGrowthEntity>().Value
                : entity.Get<DenseProviderGrowthOrdinary>().Value;
            return (value, entity.Get<SparseGrowthLeft>().Value, entity.Get<SparseGrowthRight>().Value);
        }

        (int Left, int Right) ReadArgs(Entity entity) =>
            (entity.Get<SparseGrowthLeft>().Value, entity.Get<SparseGrowthRight>().Value);

        (int Receiver, int Left, int Right) ExpectedRoot(int value, int writes)
        {
            int delta = writes * 7;
            return (value + delta, value * 10 + delta, value * 100 + delta);
        }

        (int Count, int Capacity) Describe<T>() where T : ISparseComponent
        {
            int count = WorldMarshal.GetSparseSet<T>(world, out var rows, out _, out _);
            return (count, rows.Length);
        }

        void Run()
        {
            if (targeted)
                world.UpdateComponent(entityAware ? Component<DenseProviderGrowthEntity>.ID : Component<DenseProviderGrowthOrdinary>.ID);
            else
                world.Update();
        }

        Entity[] roots = [CreateRoot(1), CreateRoot(2), CreateRoot(3)];
        var ownerType = roots[0].Type;
        int ReceiverCapacity() => entityAware
            ? WorldMarshal.GetRawBuffer<DenseProviderGrowthEntity>(world, roots[0], out _).Length
            : WorldMarshal.GetRawBuffer<DenseProviderGrowthOrdinary>(world, roots[0], out _).Length;
        int receiverCapacity = ReceiverCapacity();

        if (preGrown)
        {
            Entity first = CreateArgs(-1);
            Entity second = CreateArgs(-2);
            second.Delete();
            first.Delete();
        }
        int initialCapacity = preGrown ? 8 : 4;
        Assert.That(Describe<SparseGrowthLeft>(), Is.EqualTo((3, initialCapacity)));
        Assert.That(Describe<SparseGrowthRight>(), Is.EqualTo((3, initialCapacity)));
        Assert.That(ReceiverCapacity(), Is.EqualTo(receiverCapacity));

        Entity[] children = new Entity[2];
        bool spawned = false;
        provider.OnRequest = () =>
        {
            if (spawned)
                return;
            spawned = true;
            children[0] = CreateArgs(40);
            children[1] = CreateArgs(50);
            Assert.That(ReadArgs(children[0]), Is.EqualTo((400, 4000)));
            Assert.That(ReadArgs(children[1]), Is.EqualTo((500, 5000)));
            Assert.That(ReceiverCapacity(), Is.EqualTo(receiverCapacity));
        };

        void CheckChildren()
        {
            foreach (var child in children)
            {
                Assert.That(child.Type, Is.Not.EqualTo(ownerType));
                bool hasOwner = entityAware
                    ? child.TryGet<DenseProviderGrowthEntity>(out _)
                    : child.TryGet<DenseProviderGrowthOrdinary>(out _);
                Assert.That(hasOwner, Is.False);
            }
        }

        Run();
        Assert.That(provider.Requests, Is.EqualTo(1));
        CheckChildren();
        Assert.That(roots.Select(entity => entity.Type), Is.All.EqualTo(ownerType));
        Assert.That(ReceiverCapacity(), Is.EqualTo(receiverCapacity));
        Assert.That(Describe<SparseGrowthLeft>(), Is.EqualTo((5, 8)));
        Assert.That(Describe<SparseGrowthRight>(), Is.EqualTo((5, 8)));
        var firstRoots = roots.Select(ReadRoot).ToArray();
        var firstChildren = children.Select(ReadArgs).ToArray();

        Run();
        CheckChildren();
        Assert.Multiple(() =>
        {
            Assert.That(firstRoots, Is.EqualTo(new[] { ExpectedRoot(1, 1), ExpectedRoot(2, 1), ExpectedRoot(3, 1) }));
            Assert.That(firstChildren, Is.EqualTo(new[] { (400, 4000), (500, 5000) }));
            Assert.That(provider.Requests, Is.EqualTo(2));
            Assert.That(ReceiverCapacity(), Is.EqualTo(receiverCapacity));
            Assert.That(Describe<SparseGrowthLeft>(), Is.EqualTo((5, 8)));
            Assert.That(Describe<SparseGrowthRight>(), Is.EqualTo((5, 8)));
            Assert.That(roots.Select(ReadRoot), Is.EqualTo(new[] { ExpectedRoot(1, 2), ExpectedRoot(2, 2), ExpectedRoot(3, 2) }));
            Assert.That(children.Select(ReadArgs), Is.EqualTo(new[] { (400, 4000), (500, 5000) }));
        });
    }
}

internal struct DenseProviderGrowthOrdinary : IUniformUpdate<int, SparseGrowthLeft, SparseGrowthRight>
{
    public int Value;
    public void Update(int uniform, ref SparseGrowthLeft left, ref SparseGrowthRight right)
    {
        Value += uniform;
        left = new(left.Value + uniform);
        right = new(right.Value + uniform);
    }
}

internal struct DenseProviderGrowthEntity : IEntityUniformUpdate<int, SparseGrowthLeft, SparseGrowthRight>
{
    public int Value;
    public Entity Self;
    public void Update(Entity self, int uniform, ref SparseGrowthLeft left, ref SparseGrowthRight right)
    {
        Self = self;
        Value += uniform;
        left = new(left.Value + uniform);
        right = new(right.Value + uniform);
    }
}
