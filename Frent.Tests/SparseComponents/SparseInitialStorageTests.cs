using Frent.Collections;
using Frent.Components;
using Frent.Core;
using Frent.Marshalling;

namespace Frent.Tests.SparseComponents;

internal sealed partial class SparseInitialStorageTests
{
    internal partial record struct Cold(int Value) : ISparseComponent;

    [Test]
    public void RegisteredButUnusedSetsHaveNoPayloadOrIdArrays()
    {
        _ = Component<Cold>.ID;
        using var empty = new World();
        using var used = new World();
        used.Create(new Cold(9));
        var set = empty.WorldSparseSetTable[Component<Cold>.SparseSetComponentIndex];
        Assert.That(set.Components, Is.Empty);
        Assert.That(set.IDSpan().Length, Is.Zero);
        Assert.That(empty.Create(8).Has<Cold>(), Is.False);
    }

    [Test]
    public void FirstUseInsideStableBorrowPreservesRowsThroughGrowth()
    {
        _ = Component<Cold>.ID;
        using var world = new World { UseStableSparseUpdates = true };
        Entity root;
        using (ComponentSparseSet<Cold>.Borrow(world))
        {
            root = world.Create(new Cold(51));
            ref var value = ref root.Get<Cold>();
            for (int i = 0; i < 9; i++)
                world.Create(new Cold(i));
            value.Value = 73;
        }
        var rows = WorldMarshal.GetSparseRows<Cold>(world);
        Assert.That(rows.IsContiguous, Is.True);
        Assert.That(rows.Count, Is.EqualTo(10));
        Assert.That(rows[0].Value, Is.EqualTo(73));
        Assert.That(root.Get<Cold>().Value, Is.EqualTo(73));
        root.Remove<Cold>();
        Assert.That(root.Has<Cold>(), Is.False);
        Assert.That(rows.Count, Is.EqualTo(9));
        Assert.That(rows[0].Value, Is.EqualTo(8));
    }

    [Test]
    public void ExplicitRawAccessStillReturnsWritablePerWorldInitialSpans()
    {
        _ = Component<Cold>.ID;
        using var world = new World();
        using var other = new World();
        Assert.That(WorldMarshal.GetSparseSet<Cold>(world, out var cells, out var ids, out var sparse), Is.Zero);
        Assert.That(WorldMarshal.GetSparseSet<Cold>(other, out var otherCells, out var otherIds, out _), Is.Zero);
        Assert.That(cells.Length, Is.EqualTo(4));
        Assert.That(ids.Length, Is.EqualTo(4));
        Assert.That(sparse.Length, Is.Zero);
        cells[3] = new Cold(41);
        ids[3] = 28;
        Assert.That(otherCells[3].Value, Is.Zero);
        Assert.That(otherIds[3], Is.Zero);
        var created = world.Create(new Cold(91));
        Assert.That(WorldMarshal.GetSparseSet<Cold>(world, out var filledCells, out var filledIds, out var filledSparse), Is.EqualTo(1));
        var id = EntityMarshal.EntityID(created);
        Assert.That(filledCells[0].Value, Is.EqualTo(91));
        Assert.That(filledIds[0], Is.EqualTo(id));
        Assert.That(filledSparse[id], Is.Zero);
    }

    [Test]
    public void ArchetypeCapacityHintDoesNotMaterializeSparseRows()
    {
        _ = Component<Cold>.ID;
        using var world = new World();
        var dense = world.Create(18);
        var archetype = world.EntityTable[dense.EntityID].Archetype;
        var requested = archetype.Capacity + 96;
        world.EnsureCapacity(dense.Type, requested);
        Assert.That(archetype.Capacity, Is.GreaterThanOrEqualTo(requested));
        Assert.That(WorldMarshal.GetSparseRows<Cold>(world).Count, Is.Zero);
        var set = world.WorldSparseSetTable[Component<Cold>.SparseSetComponentIndex];
        Assert.That(set.Components, Is.Empty);
        Assert.That(set.IDSpan().Length, Is.Zero);
        var sparse = world.Create(new Cold(60));
        Assert.That(WorldMarshal.GetSparseSet<Cold>(world, out var cells, out var ids, out _), Is.EqualTo(1));
        Assert.That(cells.Length, Is.EqualTo(4));
        Assert.That(ids.Length, Is.EqualTo(4));
        Assert.That(cells[0].Value, Is.EqualTo(60));
        Assert.That(sparse.Get<Cold>().Value, Is.EqualTo(60));
        Assert.That(dense.Get<int>(), Is.EqualTo(18));
    }

    [Test]
    public void DisposeSkipsColdManagersAndDestroysMaterializedRowsOnce()
    {
        _ = Component<ColdTracked>.ID;
        using var cold = new World();
        using var warm = new World();
        int destroyed = 0;
        Entity e = warm.Create(new ColdTracked(() => destroyed++));
        cold.Dispose();
        Assert.That(destroyed, Is.Zero);
        Assert.That(e.IsAlive, Is.True);
        warm.Dispose();
        warm.Dispose();
        Assert.That(destroyed, Is.EqualTo(1));
        Assert.That(e.IsAlive, Is.False);
    }

    internal readonly partial record struct ColdTracked(Action OnDestroy) : ISparseComponent, IDestroyable
    {
        public void Destroy() => OnDestroy();
    }
}
