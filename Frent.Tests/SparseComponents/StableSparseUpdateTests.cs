using Frent.Components;
using Frent.Core;
using Frent.Marshalling;
using Frent.Systems;
using Frent.Updating;
using System.Runtime.CompilerServices;

namespace Frent.Tests.SparseComponents;

internal sealed class StableSparseUpdateTests
{
    [Test]
    public void SparseWritesFollowProgramOrderThroughGrowth(
        [Values] bool optedIn, [Values] bool targeted, [Values] bool deferred,
        [Values] bool grow, [Values] bool queryWritesFirst)
    {
        using var world = new World(updateDeferredCreationEntities: deferred) { UseStableSparseUpdates = optedIn };
        var state = CreateUpdate(world, grow, queryWritesFirst);

        Run(world, targeted);

        bool aliases = optedIn || !grow;
        Assert.That(state.ReceiverAliasesArgument, Is.True);
        Assert.That(state.ReceiverAliasesQuery, Is.EqualTo(aliases));
        Assert.That(state.Root.Get<StableSparseWrite>().Value, Is.EqualTo(queryWritesFirst && aliases ? 83 : 71));
        Assert.That(state.RawSpanWasSplit, Is.EqualTo(optedIn && grow));
        Assert.That(state.ChildrenRan, Is.EqualTo(deferred ? state.Children : 0));
        Assert.That(state.LastChild.Get<StableSparseWrite>().Value, Is.EqualTo(state.Children));
        AssertContiguous(world, state.Children + 1);
    }

    [Test]
    public void AThrowingDeferredChildLeavesTheWorldUsable([Values] bool targeted, [Values] bool grow)
    {
        using var world = new World(updateDeferredCreationEntities: true) { UseStableSparseUpdates = true };
        var state = CreateUpdate(world, grow, queryWritesFirst: true);
        state.DeferredFailure = new InvalidOperationException("Test deferred callback failure.");

        Assert.That(Assert.Throws<InvalidOperationException>(() => Run(world, targeted)), Is.SameAs(state.DeferredFailure));
        Assert.That(state.NestedUpdateWasRejected, Is.True);
        Assert.That(state.DisposeWasRejected, Is.True);
        Assert.That(state.Root.IsAlive, Is.True);
        Assert.That(state.Root.Get<StableSparseWrite>().Value, Is.EqualTo(83));
        AssertContiguous(world, state.Children + 1);

        state.DeferredFailure = null;
        Run(world, targeted);
        Assert.That(state.ChildrenRan, Is.EqualTo(state.Children + 1));
    }

    [Test]
    public void RemovingTheReceiverUsesTheLastWrite([Values] bool targeted, [Values] bool delete)
    {
        using var world = new World { UseStableSparseUpdates = true };
        var state = CreateUpdate(world, grow: true, queryWritesFirst: true);
        state.RemoveReceiver = true;
        state.DeleteReceiver = delete;

        Run(world, targeted);

        Assert.That(state.Root.IsAlive, Is.EqualTo(!delete));
        Assert.That(state.Root.TryGet<StableSparseWrite>(out _), Is.False);
        Assert.That(state.DestroyedValue, Is.EqualTo(83));
        var rows = WorldMarshal.GetSparseRows<StableSparseWrite>(world);
        Assert.That(rows.IndexOfId(EntityMarshal.EntityID(state.Root)), Is.EqualTo(-1));
        Assert.That(rows.IndexOfId(EntityMarshal.EntityID(state.LastChild)), Is.EqualTo(0));
        AssertContiguous(world, state.Children);
    }

    [Test]
    public void ClearKeepsBufferedRowsIntactUntilAfterTheUpdate([Values] bool targeted)
    {
        using var world = new World { UseStableSparseUpdates = true };
        var state = CreateUpdate(world, grow: true, queryWritesFirst: true);
        var buffer = new CommandBuffer(world);
        Entity placeholder = buffer.Entity().With(42).End();
        placeholder.Add(new StableSparseWrite(state, -1, 7));
        state.DuringUpdate = () =>
        {
            Assert.Throws<InvalidOperationException>(new CommandBuffer(world).Clear);
            Assert.Throws<InvalidOperationException>(buffer.Clear);
            Assert.That(buffer.HasBufferItems, Is.True);
            Assert.That(placeholder.Get<StableSparseWrite>().Value, Is.EqualTo(7));
        };

        Run(world, targeted);

        Assert.That(buffer.HasBufferItems, Is.True);
        Assert.That(placeholder.IsAlive, Is.True);
        Assert.That(state.Root.Get<StableSparseWrite>().Value, Is.EqualTo(83));
        buffer.Clear();
        Assert.That(buffer.HasBufferItems, Is.False);
        Assert.That(placeholder.IsAlive, Is.False);
        Assert.That(state.LastChild.Get<StableSparseWrite>().Value, Is.EqualTo(state.Children));
        AssertContiguous(world, state.Children + 1);
    }

    [Test]
    public void ClearKeepsBufferedRowsIntactUntilAfterAStandaloneQuery([Values] bool enumerate)
    {
        using var world = new World { UseStableSparseUpdates = true };
        var state = new StableSparseWriteState(world, queryWritesFirst: false);
        var buffer = new CommandBuffer(world);
        Entity placeholder = buffer.Entity().With(42).End();
        placeholder.Add(new StableSparseWrite(state, -1, 7));
        Entity survivor = world.Create(new StableSparseWrite(state, -2, 31));

        int calls = 0;
        void Check()
        {
            calls++;
            Assert.Throws<InvalidOperationException>(new CommandBuffer(world).Clear);
            Assert.Throws<InvalidOperationException>(buffer.Clear);
            Assert.That(buffer.HasBufferItems, Is.True);
            Assert.That(placeholder.Get<StableSparseWrite>().Value, Is.EqualTo(7));
            Assert.That(survivor.Get<StableSparseWrite>().Value, Is.EqualTo(31));
        }

        if (enumerate)
        {
            foreach (ref var row in world.Query<StableSparseWrite>())
                if (row.Value == 7)
                    Check();
        }
        else
        {
            world.Query<StableSparseWrite>().Delegate<StableSparseWrite>((ref StableSparseWrite row) =>
            {
                if (row.Value == 7)
                    Check();
            });
        }

        Assert.That(calls, Is.EqualTo(1));
        Assert.That(buffer.HasBufferItems, Is.True);
        Assert.That(placeholder.IsAlive, Is.True);
        AssertContiguous(world, 2);

        buffer.Clear();

        Assert.That(buffer.HasBufferItems, Is.False);
        Assert.That(placeholder.IsAlive, Is.False);
        Assert.That(survivor.Get<StableSparseWrite>().Value, Is.EqualTo(31));
        AssertContiguous(world, 1);
    }

    [Test]
    public void ParallelDispatchIsRejectedOnlyForAnOptedInWorld([Values] bool optedIn, [Values] bool byType)
    {
        using var world = new World { UseStableSparseUpdates = optedIn };
        Entity entity = world.Create(new StableSparseParallelCounter());

        void Update()
        {
            if (byType)
                world.Update(typeof(StableSparseParallelAttribute));
            else
                world.Update<StableSparseParallelAttribute>();
        }

        if (optedIn)
            Assert.Throws<NotSupportedException>(Update);
        else
            Update();

        Assert.That(entity.Get<StableSparseParallelCounter>().Count, Is.EqualTo(optedIn ? 0 : 1));
        world.Update();
        Assert.That(entity.Get<StableSparseParallelCounter>().Count, Is.EqualTo(optedIn ? 1 : 2));
    }

    private static StableSparseWriteState CreateUpdate(World world, bool grow, bool queryWritesFirst)
    {
        var state = new StableSparseWriteState(world, queryWritesFirst);
        state.Root = world.Create(new StableSparseWrite(state, 0, 9));
        WorldMarshal.GetSparseSet<StableSparseWrite>(world, out Span<StableSparseWrite> storage, out _, out _);
        state.Children = grow ? storage.Length + 1 : 1;
        return state;
    }

    private static void Run(World world, bool targeted)
    {
        if (targeted)
            world.UpdateComponent(Component<StableSparseWrite>.ID);
        else
            world.Update();
    }

    private static void AssertContiguous(World world, int expected)
    {
        var rows = WorldMarshal.GetSparseRows<StableSparseWrite>(world);
        int count = WorldMarshal.GetSparseSet<StableSparseWrite>(world, out var raw, out var ids, out var sparse);
        Assert.That(rows.IsContiguous, Is.True);
        Assert.That(count, Is.EqualTo(expected));
        Assert.That(rows.Count, Is.EqualTo(count));
        for (int row = 0; row < count; row++)
        {
            Assert.That(rows.EntityIdAt(row), Is.EqualTo(ids[row]));
            Assert.That(rows.IndexOfId(ids[row]), Is.EqualTo(row));
            Assert.That(sparse[ids[row]], Is.EqualTo(row));
            Assert.That(Unsafe.AreSame(ref rows[row], ref raw[row]), Is.True);
        }
    }
}

internal sealed class StableSparseWriteState(World world, bool queryWritesFirst)
{
    public readonly World World = world;
    public readonly bool QueryWritesFirst = queryWritesFirst;
    public bool Spawned, ReceiverAliasesArgument, ReceiverAliasesQuery, RawSpanWasSplit;
    public bool DisposeWasRejected, NestedUpdateWasRejected, RemoveReceiver, DeleteReceiver;
    public int Children, ChildrenRan, DestroyedValue;
    public Entity Root, LastChild;
    public InvalidOperationException? DeferredFailure;
    public Action? DuringUpdate;
}

internal struct StableSparseWrite(StableSparseWriteState state, int key, int value)
    : ISparseComponent, IUpdate<StableSparseWrite>, IDestroyable
{
    public int Value = value;

    public void Update(ref StableSparseWrite argument)
    {
        var run = state;
        if (key != 0)
        {
            run.ChildrenRan++;
            if (run.DeferredFailure is { } failure)
            {
                run.DisposeWasRejected = Assert.Throws<InvalidOperationException>(run.World.Dispose) is not null;
                run.NestedUpdateWasRejected = Assert.Throws<InvalidOperationException>(() => run.World.Update()) is not null;
                throw failure;
            }
            return;
        }
        if (run.Spawned)
            return;
        run.Spawned = true;

        var rows = WorldMarshal.GetSparseRows<StableSparseWrite>(run.World);
        for (int i = 1; i <= run.Children; i++)
        {
            run.LastChild = run.World.Create(new StableSparseWrite(run, i, 0));
            int row = rows.IndexOfId(EntityMarshal.EntityID(run.LastChild));
            rows[row].Value = i;
            Assert.That(run.LastChild.TryGet<StableSparseWrite>(out var typed), Is.True);
            Assert.That(Unsafe.AreSame(ref typed.Value, ref rows[row]), Is.True);
            run.LastChild.Deconstruct<StableSparseWrite>(out var unpacked);
            Assert.That(Unsafe.AreSame(ref unpacked.Value, ref rows[row]), Is.True);
        }

        run.ReceiverAliasesArgument = Unsafe.AreSame(ref argument, ref this);
        int rootIndex = rows.IndexOfId(EntityMarshal.EntityID(run.Root));
        run.ReceiverAliasesQuery = Unsafe.AreSame(ref rows[rootIndex], ref this);

        if (!run.QueryWritesFirst)
            argument.Value = 83;
        int rootWrites = 0;
        run.World.Query<StableSparseWrite>().Delegate<StableSparseWrite>((Entity entity, ref StableSparseWrite row) =>
        {
            if (entity != run.Root)
                return;
            Assert.That(row.Value, Is.EqualTo(!run.QueryWritesFirst && run.ReceiverAliasesQuery ? 83 : 9));
            row.Value = 71;
            rootWrites++;
        });
        Assert.That(rootWrites, Is.EqualTo(1));
        if (run.QueryWritesFirst)
            argument.Value = 83;

        try
        {
            WorldMarshal.GetSparseSet<StableSparseWrite>(run.World, out _, out _, out _);
            Assert.That(rows.IsContiguous, Is.True);
        }
        catch (InvalidOperationException ex) when (ex.Message == "Sparse rows are split during an update.")
        {
            run.RawSpanWasSplit = true;
            Assert.That(rows.IsContiguous, Is.False);
        }

        run.DuringUpdate?.Invoke();
        if (run.RemoveReceiver)
        {
            if (run.DeleteReceiver)
                run.Root.Delete();
            else
                run.Root.Remove<StableSparseWrite>();
            Assert.That(run.Root.Get<StableSparseWrite>().Value, Is.EqualTo(83));
        }
    }

    public void Destroy() => state.DestroyedValue = Value;
}

internal struct StableSparseParallelCounter : ISparseComponent, IUpdate
{
    public int Count;

    [StableSparseParallel]
    public void Update() => Count++;
}

internal sealed class StableSparseParallelAttribute : MultithreadUpdateTypeAttribute;
