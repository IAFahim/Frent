using Frent.Components;
using Frent.Core;
using Frent.Tests.Helpers;
using Frent.Updating;

namespace Frent.Tests.SparseComponents;

internal sealed class SparseCreationTickTests
{
    private readonly record struct DenseBirth(int Value);

    [TestCase(false)]
    [TestCase(true)]
    public void DeferredBirthIdsKeepSparseBirthOrder(bool enableBeforeBirths)
    {
        using var world = new World(updateDeferredCreationEntities: enableBeforeBirths);
        var order = new List<int>();
        world.Create(new SparseComponent(null, 0));
        world.Create(new DelegateBehavior(() =>
        {
            world.Create(new SparseComponent(() => order.Add(1), 0), new DenseBirth(1));
            for (int i = 0; i < 128; i++)
                world.Create(new DenseBirth(i));
            var second = world.CreateFromObjects([new SparseComponent(() => order.Add(2), 0)]);
            second.Clone();
            Assert.That(world.DeferredCreationEntities.Count, Is.EqualTo(3));
            world.UpdateDeferredCreationEntities = true;
        }));

        world.Update();

        Assert.That(order, Is.EqualTo(new[] { 1, 2, 2 }));
    }

    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void ExistingSparseUpdaterWaitsForDeferredCreation(bool sparseParent, bool updateDeferred)
    {
        using var world = new World(updateDeferredCreationEntities: updateDeferred);
        world.EnsureCapacity(EntityType.EntityTypeOf([], []), 8);
        var children = new Entity[17];
        Entity disabled = default;
        int ticks = 0;
        void Spawn()
        {
            if (++ticks != 1) return;
            for (int i = 0; i < children.Length; i++)
                children[i] = world.Create(new SparseBirthCounter());
            disabled = world.CreateFromObjects([new SparseBirthCounter()], [Tag<Disable>.ID]);
        }

        world.Create(new SparseComponent(sparseParent ? Spawn : null, 0));
        if (!sparseParent) world.Create(new DelegateBehavior(Spawn));
        var existing = world.Create(new SparseBirthCounter());

        for (int tick = 1; tick <= 2; tick++)
        {
            world.Update();
            Assert.That(ticks, Is.EqualTo(tick));
            Assert.That(existing.Get<SparseBirthCounter>().Count, Is.EqualTo(tick));
            Assert.That(disabled.Get<SparseBirthCounter>().Count, Is.Zero);
            Assert.That(children.Select(e => e.Get<SparseBirthCounter>().Count),
                Is.All.EqualTo(updateDeferred ? tick : tick - 1));
        }
    }

    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void SparseBirthWaitsAcrossMethods(bool parallel, bool updateDeferred)
    {
        using var world = new World(updateDeferredCreationEntities: updateDeferred);
        var parent = new SparseBirthPair();
        var child = new SparseBirthPair();
        parent.Birth = () => world.Create(child);
        world.Create(parent);

        for (int tick = 1; tick <= 2; tick++)
        {
            if (parallel)
                world.Update<SparseBirthPhase>();
            else
                world.UpdateComponent(Component<SparseBirthPair>.ID);

            int expected = updateDeferred ? tick : tick - 1;
            Assert.That((parent.First, parent.Second), Is.EqualTo((tick, tick)));
            Assert.That((child.First, child.Second), Is.EqualTo((expected, expected)));
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void FilteredUpdateDoesNotRunUnrelatedSparseMethods(bool updateDeferred)
    {
        using var world = new World(updateDeferredCreationEntities: updateDeferred);
        int unrelated = 0;
        Entity child = default;
        world.Create(new FilteredBehavior1(() =>
        {
            if (child != default) return;
            child = world.Create(new SparseComponent(() => unrelated++, 0), new SparseBirthCounter());
        }));
        world.Create(new SparseComponent(null, 0));
        world.Create(new SparseBirthCounter());

        world.Update<FilterAttribute1>();
        Assert.That(child.Get<SparseBirthCounter>().Count, Is.EqualTo(updateDeferred ? 1 : 0));
        world.Update(typeof(FilterAttribute1));
        Assert.That(child.Get<SparseBirthCounter>().Count, Is.EqualTo(updateDeferred ? 2 : 1));
        Assert.That(unrelated, Is.Zero);
    }
}

internal struct SparseBirthCounter : ISparseComponent, IUpdate
{
    public int Count;
    [FilterAttribute1]
    public void Update() => Count++;
}

internal class SparseBirthPhase : MultithreadUpdateTypeAttribute;

internal sealed class SparseBirthPair : ISparseComponent, IUpdate, IEntityUpdate
{
    public Action? Birth;
    public int First;
    public int Second;

    [SparseBirthPhase]
    public void Update() => Tick(ref First);

    [SparseBirthPhase]
    public void Update(Entity _) => Tick(ref Second);

    private void Tick(ref int count)
    {
        count++;
        var birth = Birth;
        Birth = null;
        birth?.Invoke();
    }
}
