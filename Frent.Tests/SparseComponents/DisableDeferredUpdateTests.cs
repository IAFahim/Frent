using Frent.Components;
using Frent.Core;

namespace Frent.Tests.SparseComponents;

internal sealed class DisableDeferredUpdateTests
{
    [Test]
    public void FirstSeenOnDisabledArchetypeDoesNotSkipEnabledSparseChild()
    {
        using var world = new World(updateDeferredCreationEntities: true);
        var children = new DeferredDisableChildren(world);
        world.Create(new DeferredDisableParent { Children = children });

        world.Update();
        Assert.That((children.Enabled.Get<DeferredDisableChild>().Count,
            children.Disabled.Get<DeferredDisableChild>().Count), Is.EqualTo((1, 0)));

        world.Update();
        Assert.That((children.Enabled.Get<DeferredDisableChild>().Count,
            children.Disabled.Get<DeferredDisableChild>().Count), Is.EqualTo((2, 0)));
    }
}

internal sealed class DeferredDisableChildren(World world)
{
    public readonly World World = world;
    public Entity Enabled;
    public Entity Disabled;
}

internal struct DeferredDisableParent : ISparseComponent, IUpdate
{
    public DeferredDisableChildren? Children;

    public void Update()
    {
        if (Children is not { } children)
            return;

        Children = null;
        children.Disabled = children.World.CreateFromObjects([new DeferredDisableChild()], [Tag<Disable>.ID]);
        children.Enabled = children.World.Create(new DeferredDisableChild());
    }
}

internal struct DeferredDisableChild : ISparseComponent, IUpdate
{
    public int Count;

    public void Update() => Count++;
}
