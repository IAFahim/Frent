using Frent.Core;
using Frent.Tests.Helpers;

namespace Frent.Tests.Framework;

internal class EnabledArchetypeOrderTests
{
    private sealed class First;
    private sealed class Last;

    [Test]
    public void ColdFiltersUseWorldRegistrationOrderAndSkipDisabledArchetypes()
    {
        TagID first = Tag<First>.ID;
        TagID last = Tag<Last>.ID;
        TagID disabled = Tag<Disable>.ID;
        var seen = new List<int>();
        using var orderSeed = new World();
        using var world = new World();

        Add(orderSeed, first, 0);
        Add(orderSeed, last, 0);
        Add(world, last, 2);
        Add(world, disabled, 3);
        Add(world, first, 1);

        world.UpdateComponent(Component<DelegateBehavior>.ID);
        Assert.That(seen, Is.EqualTo(new[] { 2, 1 }));
        seen.Clear();
        world.Update();
        Assert.That(seen, Is.EqualTo(new[] { 2, 1 }));

        void Add(World owner, TagID tag, int value)
        {
            var handle = ComponentHandle.Create(new DelegateBehavior(() => seen.Add(value)));
            try
            {
                owner.CreateFromHandles([handle], [tag]);
            }
            finally
            {
                handle.Dispose();
            }
        }
    }
}
