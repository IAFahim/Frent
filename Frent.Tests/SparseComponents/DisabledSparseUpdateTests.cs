using Frent.Components;
using Frent.Core;

namespace Frent.Tests.SparseComponents;

internal class DisabledSparseUpdateTests
{
    [Test]
    public void Update_SkipsDisabledSparseComponent()
    {
        using World world = new();
        Entity enabled = world.Create(new SparseCounter());
        Entity disabled = world.Create(new SparseCounter());
        disabled.Tag<Disable>();

        world.Update();

        Assert.That(enabled.Get<SparseCounter>().Count, Is.EqualTo(1));
        Assert.That(disabled.Get<SparseCounter>().Count, Is.EqualTo(0));
    }

    [Test]
    public void DeferredUpdate_SkipsDisabledSparseComponent()
    {
        using World world = new(updateDeferredCreationEntities: true);
        world.Create(new SparseSpawner());

        world.Update();

        Entity enabled = SparseSpawner.Enabled;
        Entity disabled = SparseSpawner.Disabled;
        Assert.That(enabled.Get<SparseCounter>().Count, Is.EqualTo(1));
        Assert.That(disabled.Get<SparseCounter>().Count, Is.EqualTo(0));
    }

    internal struct SparseCounter : ISparseComponent, IUpdate
    {
        public int Count;
        public void Update() => Count++;
    }

    internal struct SparseSpawner : ISparseComponent, IEntityUpdate
    {
        public static Entity Enabled;
        public static Entity Disabled;
        private bool _spawned;

        public void Update(Entity self)
        {
            if (_spawned)
                return;
            _spawned = true;
            Disabled = self.World.CreateFromObjects([new SparseCounter()], [Tag<Disable>.ID]);
            Enabled = self.World.Create(new SparseCounter());
        }
    }
}
