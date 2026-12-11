using Frent.Components;
using Frent.Core;

namespace Frent.Tests.SparseComponents;

internal sealed class DeferredSparseFirstTickTests
{
    [Test]
    public void NewSparseUpdaterRunsOnCreationTickInExistingArchetypes()
    {
        using var world = new World(updateDeferredCreationEntities: true);
        world.CreateFromObjects([], [Tag<Disable>.ID]);

        Entity disabled = default, enabled = default;
        bool created = false;
        world.Create(new SparseComponent(() =>
        {
            if (created) return;
            created = true;
            disabled = world.CreateFromObjects([new FirstTickChild()], [Tag<Disable>.ID]);
            enabled = world.Create(new FirstTickChild());
        }, 0));

        world.Update();
        Assert.That((enabled.Get<FirstTickChild>().Count, disabled.Get<FirstTickChild>().Count), Is.EqualTo((1, 0)));

        world.Update();
        Assert.That((enabled.Get<FirstTickChild>().Count, disabled.Get<FirstTickChild>().Count), Is.EqualTo((2, 0)));
    }
}

internal struct FirstTickChild : ISparseComponent, IUpdate
{
    public int Count;
    public void Update() => Count++;
}
