using Frent.Components;
using Frent.Core;

namespace Frent.Tests.SparseComponents;

internal sealed class DeferredSparseUniformTests
{
    [Test]
    public void NewlyRegisteredUniformInAnotherWorldDoesNotResolveForAnEmptySet()
    {
        var provider = new DeferredUniformProvider(false);
        using var world = new World(provider, updateDeferredCreationEntities: true);
        using var other = new World();
        world.Create(new DeferredUniformMarker());
        Entity child = default;
        CreateOnce(world, () =>
        {
            other.Create(new DeferredUniformOtherWorld());
            child = world.Create(new DeferredUniformMarker());
        });

        Assert.DoesNotThrow(() => world.Update());
        Assert.That(child.Has<DeferredUniformMarker>(), Is.True);
        Assert.That(provider.Requests, Is.Zero);
    }

    [Test]
    public void NewlyRegisteredDisabledUniformDoesNotResolveForItsOwnRow()
    {
        var provider = new DeferredUniformProvider(false);
        using var world = new World(provider, updateDeferredCreationEntities: true);
        world.CreateFromObjects([], [Tag<Disable>.ID]);
        Entity child = default;
        CreateOnce(world, () =>
            child = world.CreateFromObjects([new DeferredUniformDisabled()], [Tag<Disable>.ID]));

        Assert.DoesNotThrow(() => world.Update());
        Assert.That(child.Get<DeferredUniformDisabled>().Count, Is.Zero);
        Assert.That(provider.Requests, Is.Zero);
    }

    [Test]
    public void EligibleRowsShareOneUniformOnTheirFirstTick()
    {
        var provider = new DeferredUniformProvider(true);
        using var world = new World(provider, updateDeferredCreationEntities: true);
        world.CreateFromObjects([], [Tag<Disable>.ID]);
        Entity a = default, b = default, disabled = default;
        CreateOnce(world, () =>
        {
            disabled = world.CreateFromObjects([new DeferredUniformPresent()], [Tag<Disable>.ID]);
            a = world.Create(new DeferredUniformPresent());
            b = world.Create(new DeferredUniformPresent());
        });

        world.Update();
        Assert.That((a.Get<DeferredUniformPresent>().Count, b.Get<DeferredUniformPresent>().Count,
            disabled.Get<DeferredUniformPresent>().Count), Is.EqualTo((7, 7, 0)));
        Assert.That(provider.Requests, Is.EqualTo(1));
    }

    [Test]
    public void EligibleRowStillRequiresItsUniform()
    {
        var provider = new DeferredUniformProvider(false);
        using var world = new World(provider, updateDeferredCreationEntities: true);
        CreateOnce(world, () => world.Create(new DeferredUniformMissing()));

        Assert.Throws<InvalidOperationException>(() => world.Update());
        Assert.That(provider.Requests, Is.EqualTo(1));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void VariadicRunnersResolveOnlyForEligibleDeferredRows(bool enabled)
    {
        var provider = new DeferredUniformProvider(enabled);
        using var world = new World(provider, updateDeferredCreationEntities: true);
        world.Create(new DeferredUniformArgA(0), new DeferredUniformArgB(0));
        Entity a = default, b = default, disabled = default;
        CreateOnce(world, () =>
        {
            object[] Row() => [new DeferredUniformArgA(2), new DeferredUniformArgB(3),
                new DeferredUniformVariadic(), new DeferredEntityUniformVariadic()];
            disabled = world.CreateFromObjects(Row(), [Tag<Disable>.ID]);
            if (!enabled) return;
            a = world.CreateFromObjects(Row());
            b = world.CreateFromObjects(Row());
        });

        world.Update();
        Assert.That(provider.Requests, Is.EqualTo(enabled ? 2 : 0));
        Assert.That(disabled.Get<DeferredUniformVariadic>().Count, Is.Zero);
        Assert.That(disabled.Get<DeferredEntityUniformVariadic>().Count, Is.Zero);
        if (!enabled) return;
        foreach (var row in new[] { a, b })
        {
            Assert.That(row.Get<DeferredUniformVariadic>().Count, Is.EqualTo(12));
            Assert.That(row.Get<DeferredEntityUniformVariadic>().Count, Is.EqualTo(12));
            Assert.That(row.Get<DeferredEntityUniformVariadic>().Self, Is.EqualTo(row));
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ProviderCanGrowDenseArgumentsBeforeTheFirstDeferredWrite(bool entityAware)
    {
        var provider = new DeferredUniformProvider(true);
        using var world = new World(provider, updateDeferredCreationEntities: true);
        var archetype = EntityType.EntityTypeOf([Component<DeferredUniformArgA>.ID, Component<DeferredUniformArgB>.ID], []);
        provider.OnRequest = () => world.EnsureCapacity(archetype, 512);
        Entity child = default;
        CreateOnce(world, () =>
        {
            object updater = entityAware ? new DeferredResizeEntity() : new DeferredResizePlain();
            child = world.CreateFromObjects([new DeferredUniformArgA(2), new DeferredUniformArgB(3), updater]);
        });

        world.Update();
        Assert.That(provider.Requests, Is.EqualTo(1));
        Assert.That((child.Get<DeferredUniformArgA>().Value, child.Get<DeferredUniformArgB>().Value), Is.EqualTo((9, 10)));
    }

    private static void CreateOnce(World world, Action callback)
    {
        bool first = true;
        world.Create(new SparseComponent(() =>
        {
            if (!first) return;
            first = false;
            world.Create(new DeferredUniformRelay(callback));
        }, 0));
    }
}

internal struct DeferredUniformRelay(Action callback) : IUpdate
{
    public void Update() => callback();
}

internal readonly struct DeferredUniformMarker;

internal struct DeferredUniformOtherWorld : ISparseComponent, IUniformUpdate<int>
{
    public void Update(int uniform) { }
}

internal struct DeferredUniformDisabled : ISparseComponent, IUniformUpdate<int>
{
    public int Count;
    public void Update(int uniform) => Count += uniform;
}

internal struct DeferredUniformPresent : ISparseComponent, IEntityUniformUpdate<int>
{
    public int Count;
    public void Update(Entity entity, int uniform) => Count += uniform;
}

internal struct DeferredUniformMissing : ISparseComponent, IUniformUpdate<int>
{
    public void Update(int uniform) { }
}

internal readonly record struct DeferredUniformArgA(int Value);
internal readonly record struct DeferredUniformArgB(int Value);

internal struct DeferredUniformVariadic : ISparseComponent, IUniformUpdate<int, DeferredUniformArgA, DeferredUniformArgB>
{
    public int Count;
    public void Update(int uniform, ref DeferredUniformArgA a, ref DeferredUniformArgB b) => Count += uniform + a.Value + b.Value;
}

internal struct DeferredEntityUniformVariadic : ISparseComponent, IEntityUniformUpdate<int, DeferredUniformArgA, DeferredUniformArgB>
{
    public int Count;
    public Entity Self;
    public void Update(Entity self, int uniform, ref DeferredUniformArgA a, ref DeferredUniformArgB b)
    {
        Self = self;
        Count += uniform + a.Value + b.Value;
    }
}

internal struct DeferredResizePlain : ISparseComponent, IUniformUpdate<int, DeferredUniformArgA, DeferredUniformArgB>
{
    public void Update(int uniform, ref DeferredUniformArgA a, ref DeferredUniformArgB b)
    {
        a = new(a.Value + uniform);
        b = new(b.Value + uniform);
    }
}

internal struct DeferredResizeEntity : ISparseComponent, IEntityUniformUpdate<int, DeferredUniformArgA, DeferredUniformArgB>
{
    public void Update(Entity self, int uniform, ref DeferredUniformArgA a, ref DeferredUniformArgB b)
    {
        a = new(a.Value + uniform);
        b = new(b.Value + uniform);
    }
}

internal sealed class DeferredUniformProvider(bool hasUniform) : IUniformProvider
{
    public int Requests { get; private set; }
    public Action? OnRequest { get; set; }

    public T GetUniform<T>()
    {
        Requests++;
        OnRequest?.Invoke();
        return hasUniform && typeof(T) == typeof(int)
            ? (T)(object)7
            : throw new InvalidOperationException("Missing deferred uniform.");
    }
}
