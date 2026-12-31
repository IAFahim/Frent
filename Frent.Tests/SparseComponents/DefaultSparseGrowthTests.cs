using Frent.Components;
using Frent.Core;
using Frent.Marshalling;
using Frent.Systems;
using Frent.Updating;

namespace Frent.Tests.SparseComponents;

internal sealed class DefaultSparseGrowthTests
{
    [Test]
    public void EveryRootWriteSurvivesGrowth(
        [Values] bool targeted, [Values] bool stable, [Values] bool deferred, [Values] bool query,
        [Values(1, 3, 9)] int roots, [Values(2, 40)] int children)
    {
        using var world = new World(updateDeferredCreationEntities: deferred) { UseStableSparseUpdates = stable };
        var run = new GrowRun(world) { Children = children };
        if (query)
            run.BeforeLastWrite = () =>
            {
                int seen = 0;
                foreach (ref var row in world.Query<GrowCounter>())
                    seen += row.Before;
                Assert.That(seen, Is.EqualTo(run.RootsRun));
            };
        Entity[] all = CreateRoots(world, run, roots);

        Run(world, targeted);

        foreach (Entity root in all)
            AssertCounts(root, 1, 1);
        Assert.That(run.Calls, Is.EqualTo(deferred ? roots * (1 + children) : roots));
        AssertRows(world, roots * (1 + children));
    }

    [Test]
    public void ASparseArgumentKeepsWritesThroughGrowth([Values] bool stable, [Values] bool sparseReceiver)
    {
        using var world = new World { UseStableSparseUpdates = stable };
        var run = new GrowRun(world) { Children = 40 };
        var all = new Entity[5];
        for (int i = 0; i < all.Length; i++)
            all[i] = sparseReceiver
                ? world.Create(new SparseReceiver(run), new GrowCounter(run, false))
                : world.Create(new DenseReceiver(run), new GrowCounter(run, false));

        if (sparseReceiver)
            world.UpdateComponent(Component<SparseReceiver>.ID);
        else
            world.UpdateComponent(Component<DenseReceiver>.ID);

        foreach (Entity entity in all)
            AssertCounts(entity, 1, 1);
        AssertRows(world, 5 * 41);
    }

    [Test]
    public void TheRawSpanStaysAvailableAndHoldsEveryEarlierWrite([Values] bool targeted)
    {
        using var world = new World();
        var run = new GrowRun(world) { Children = 40 };
        run.BeforeLastWrite = () =>
        {
            int count = WorldMarshal.GetSparseSet<GrowCounter>(world, out var rows, out _, out _);
            Assert.That(count, Is.EqualTo(41));
            Assert.That(rows.Length, Is.GreaterThanOrEqualTo(count));
            Assert.That(rows[0].Before, Is.EqualTo(1));
            rows[count - 1].After = 7;
        };
        Entity root = CreateRoots(world, run, 1)[0];

        Run(world, targeted);

        Assert.That(root.Get<GrowCounter>().Before, Is.EqualTo(1));
        Assert.That(run.LastChild.Get<GrowCounter>().After, Is.EqualTo(7));
        AssertRows(world, 41);
    }

    [Test]
    public void ClearingACommandBufferDuringASplitUpdateRemovesOnlyItsRow()
    {
        using var world = new World();
        var run = new GrowRun(world) { Children = 40 };
        Entity root = CreateRoots(world, run, 1)[0];
        var buffer = new CommandBuffer(world);
        Entity placeholder = default;
        run.BeforeLastWrite = () =>
        {
            placeholder = buffer.Entity().With(42).End();
            placeholder.Add(new GrowCounter(run, false));
            buffer.Clear();
        };

        world.Update();

        Assert.That(placeholder.IsAlive, Is.False);
        Assert.That(root.Get<GrowCounter>().Before, Is.EqualTo(1));
        AssertRows(world, 41);
    }

    [Test]
    public void AThrowingUpdateLeavesTheRowsJoined([Values] bool targeted)
    {
        using var world = new World();
        var run = new GrowRun(world) { Children = 20 };
        var failure = new InvalidOperationException("Test callback failure.");
        run.BeforeLastWrite = () => throw failure;
        Entity root = CreateRoots(world, run, 1)[0];

        Assert.That(Assert.Throws<InvalidOperationException>(() => Run(world, targeted)), Is.SameAs(failure));
        AssertCounts(root, 1, 0);
        AssertRows(world, 21);

        run.BeforeLastWrite = null;
        Run(world, targeted);
        AssertCounts(root, 2, 1);
        AssertRows(world, 41);
    }

    [Test]
    public void AParallelUpdateStillRunsEveryRowOnce()
    {
        using var world = new World();
        var entities = new Entity[500];
        for (int i = 0; i < entities.Length; i++)
            entities[i] = world.Create(new ParallelRow(), new ParallelArgument());

        world.Update<ParallelRowAttribute>();
        world.Update();

        foreach (Entity entity in entities)
        {
            Assert.That(entity.Get<ParallelRow>().Count, Is.EqualTo(2));
            Assert.That(entity.Get<ParallelArgument>().Count, Is.EqualTo(2));
        }
    }

    private static Entity[] CreateRoots(World world, GrowRun run, int count)
    {
        var roots = new Entity[count];
        for (int i = 0; i < count; i++)
            roots[i] = world.Create(new GrowCounter(run, true));
        return roots;
    }

    private static void Run(World world, bool targeted)
    {
        if (targeted)
            world.UpdateComponent(Component<GrowCounter>.ID);
        else
            world.Update();
    }

    private static void AssertCounts(Entity entity, int before, int after)
    {
        Assert.That(entity.Get<GrowCounter>().Before, Is.EqualTo(before));
        Assert.That(entity.Get<GrowCounter>().After, Is.EqualTo(after));
    }

    private static void AssertRows(World world, int expected)
    {
        Assert.That(WorldMarshal.GetSparseRows<GrowCounter>(world).IsContiguous, Is.True);
        int count = WorldMarshal.GetSparseSet<GrowCounter>(world, out _, out var ids, out var sparse);
        Assert.That(count, Is.EqualTo(expected));
        for (int row = 0; row < count; row++)
            Assert.That(sparse[ids[row]], Is.EqualTo(row));
    }
}

internal sealed class GrowRun(World world)
{
    public readonly World World = world;
    public int Children, Calls, RootsRun;
    public Entity LastChild;
    public Action? BeforeLastWrite;

    public void Grow(ref GrowCounter row)
    {
        RootsRun++;
        row.Before++;
        for (int i = 0; i < Children; i++)
            LastChild = World.Create(new GrowCounter(this, false));
        BeforeLastWrite?.Invoke();
        row.After++;
    }
}

internal struct GrowCounter(GrowRun run, bool root) : ISparseComponent, IUpdate
{
    public int Before, After;

    public void Update()
    {
        run.Calls++;
        if (root)
            run.Grow(ref this);
    }
}

internal struct DenseReceiver(GrowRun run) : IUpdate<GrowCounter>
{
    public readonly void Update(ref GrowCounter argument) => run.Grow(ref argument);
}

internal struct SparseReceiver(GrowRun run) : ISparseComponent, IUpdate<GrowCounter>
{
    public readonly void Update(ref GrowCounter argument) => run.Grow(ref argument);
}

internal struct ParallelArgument : ISparseComponent
{
    public int Count;
}

internal struct ParallelRow : ISparseComponent, IUpdate<ParallelArgument>
{
    public int Count;

    [ParallelRow]
    public void Update(ref ParallelArgument argument)
    {
        Count++;
        argument.Count++;
    }
}

internal sealed class ParallelRowAttribute : MultithreadUpdateTypeAttribute;
