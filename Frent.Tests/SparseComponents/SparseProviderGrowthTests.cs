using Frent.Components;
using Frent.Core;

namespace Frent.Tests.SparseComponents;

internal sealed class SparseProviderGrowthTests
{
    [TestCase(0, false)]
    [TestCase(0, true)]
    [TestCase(1, false)]
    [TestCase(1, true)]
    [TestCase(2, false)]
    [TestCase(2, true)]
    [TestCase(3, false)]
    [TestCase(3, true)]
    public void ProviderCanGrowDeferredSparseStorageBeforeTheFirstWrite(int family, bool prime)
    {
        var provider = new DeferredUniformProvider(true);
        using var world = new World(provider, updateDeferredCreationEntities: true);
        world.Create(new SparseGrowthLeft(0), new SparseGrowthRight(0));
        world.CreateFromObjects([], [Tag<Disable>.ID]);

        object Owner() => family switch
        {
            0 => new SparseGrowthDirect(),
            1 => new SparseGrowthOrdinary(),
            2 => new SparseGrowthEntity(),
            _ => new SparseGrowthDirectEntity()
        };
        object[] Row() => [new SparseGrowthLeft(2), new SparseGrowthRight(3), Owner()];
        if (prime)
        {
            using var seed = new World();
            seed.CreateFromObjects(Row());
        }

        Entity child = default;
        bool grown = false;
        provider.OnRequest = () =>
        {
            if (grown || child == default) return;
            grown = true;
            for (int i = 0; i < 40; i++)
                world.CreateFromObjects(Row(), [Tag<Disable>.ID]);
        };
        bool queued = false;
        world.Create(new SparseComponent(() =>
        {
            if (queued) return;
            queued = true;
            world.Create(new DeferredUniformRelay(() => child = world.CreateFromObjects(Row())));
        }, 0));

        world.Update();
        int observed = family switch
        {
            0 => child.Get<SparseGrowthDirect>().Value,
            1 => child.Get<SparseGrowthOrdinary>().Value,
            2 => child.Get<SparseGrowthEntity>().Value,
            _ => child.Get<SparseGrowthDirectEntity>().Value
        };
        var args = (child.Get<SparseGrowthLeft>().Value, child.Get<SparseGrowthRight>().Value);
        Assert.Multiple(() =>
        {
            Assert.That(observed, Is.EqualTo(7));
            Assert.That(args, Is.EqualTo(family is 0 or 3 ? (2, 3) : (9, 10)));
            Assert.That(provider.Requests, Is.EqualTo(1));
        });
    }

    [Test]
    public void ProviderGrowthBeforeAnOrdinarySparseUpdatePreservesWrites(
        [Values] bool targeted, [Values] bool entityAware, [Values] bool preGrown)
    {
        var provider = new DeferredUniformProvider(true);
        using var world = new World(provider, updateDeferredCreationEntities: false);
        Entity Create(int value) => entityAware
            ? world.Create(new SparseGrowthDirectEntity { Value = value })
            : world.Create(new SparseGrowthDirect { Value = value });
        int Value(Entity entity) => entityAware
            ? entity.Get<SparseGrowthDirectEntity>().Value
            : entity.Get<SparseGrowthDirect>().Value;
        (int Count, int Capacity) Describe<T>() where T : ISparseComponent
        {
            int count = Frent.Marshalling.WorldMarshal.GetSparseSet<T>(world, out var rows, out _, out _);
            return (count, rows.Length);
        }
        (int Count, int Capacity) DescribeRows() => entityAware
            ? Describe<SparseGrowthDirectEntity>() : Describe<SparseGrowthDirect>();
        void Run()
        {
            if (targeted)
                world.UpdateComponent(entityAware ? Component<SparseGrowthDirectEntity>.ID : Component<SparseGrowthDirect>.ID);
            else
                world.Update();
        }

        Entity[] roots = [Create(1), Create(2), Create(3)];
        if (preGrown)
        {
            var first = Create(-1);
            var second = Create(-2);
            second.Delete();
            first.Delete();
        }
        Assert.That(DescribeRows(), Is.EqualTo((3, preGrown ? 8 : 4)));

        Entity[] children = new Entity[2];
        bool spawned = false;
        provider.OnRequest = () =>
        {
            if (spawned) return;
            spawned = true;
            children[0] = Create(40);
            children[1] = Create(50);
            Assert.That((Value(children[0]), Value(children[1])), Is.EqualTo((40, 50)));
        };

        Run();
        Assert.That(provider.Requests, Is.EqualTo(1));
        var firstRoots = roots.Select(Value).ToArray();
        var firstChildren = children.Select(Value).ToArray();
        var firstStorage = DescribeRows();
        Run();

        Assert.Multiple(() =>
        {
            Assert.That(firstStorage, Is.EqualTo((5, 8)));
            Assert.That(firstRoots, Is.EqualTo(new[] { 8, 9, 10 }));
            Assert.That(firstChildren, Is.EqualTo(new[] { 40, 50 }));
            Assert.That(provider.Requests, Is.EqualTo(2));
            Assert.That(DescribeRows(), Is.EqualTo((5, 8)));
            Assert.That(roots.Select(Value), Is.EqualTo(new[] { 15, 16, 17 }));
            Assert.That(children.Select(Value), Is.EqualTo(new[] { 47, 57 }));
        });
    }
}

internal readonly record struct SparseGrowthLeft(int Value) : ISparseComponent;
internal readonly record struct SparseGrowthRight(int Value) : ISparseComponent;

internal struct SparseGrowthDirect : ISparseComponent, IUniformUpdate<int>
{
    public int Value;
    public void Update(int uniform) => Value += uniform;
}

internal struct SparseGrowthOrdinary : ISparseComponent, IUniformUpdate<int, SparseGrowthLeft, SparseGrowthRight>
{
    public int Value;
    public void Update(int uniform, ref SparseGrowthLeft left, ref SparseGrowthRight right)
    {
        Value += uniform;
        left = new(left.Value + uniform);
        right = new(right.Value + uniform);
    }
}

internal struct SparseGrowthEntity : ISparseComponent, IEntityUniformUpdate<int, SparseGrowthLeft, SparseGrowthRight>
{
    public int Value;
    public void Update(Entity self, int uniform, ref SparseGrowthLeft left, ref SparseGrowthRight right)
    {
        Value += uniform;
        left = new(left.Value + uniform);
        right = new(right.Value + uniform);
    }
}

internal struct SparseGrowthDirectEntity : ISparseComponent, IEntityUniformUpdate<int>
{
    public int Value;
    public void Update(Entity self, int uniform) => Value += uniform;
}
