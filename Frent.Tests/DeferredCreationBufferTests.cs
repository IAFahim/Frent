using Frent.Core;
using Frent.Tests.Helpers;

namespace Frent.Tests;

internal sealed class DeferredCreationBufferTests
{
    private struct A;
    private struct B;
    private struct C;
    private struct D;
    private struct E;
    private struct F;

    [Test]
    public void DefaultWorldDoesNotAllocateOptionalCreationBuffers()
    {
        using var warmup = new World();
        warmup.UpdateDeferredCreationEntities = true;
        using var world = new World();
        long before = GC.GetAllocatedBytesForCurrentThread();
        world.UpdateDeferredCreationEntities = true;
        long firstEnable = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.That(firstEnable, Is.Positive);

        before = GC.GetAllocatedBytesForCurrentThread();
        world.UpdateDeferredCreationEntities = false;
        world.UpdateDeferredCreationEntities = true;
        long reenable = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.That(reenable, Is.Zero);
    }

    [Test]
    public void SwitchingOnSameTickCreationHandlesSuccessiveOverCapacityBatches()
    {
        using var world = new World();
        TagID[] tags = [Tag<A>.ID, Tag<B>.ID, Tag<C>.ID, Tag<D>.ID, Tag<E>.ID, Tag<F>.ID];
        var calls = new List<int>();
        var births = new List<Entity>();
        int tick = 0;
        world.Create(new DelegateBehavior(() =>
        {
            tick++;
            if (tick == 1)
                world.Create(new DelegateBehavior(() => calls.Add(-1)));
            else if (tick == 2)
                Spawn(0);
        }));

        void Spawn(int wave)
        {
            for (int i = 0; i < tags.Length; i++)
            {
                int child = i;
                births.Add(world.CreateFromObjects([new DelegateBehavior(() =>
                {
                    if (tick != 2) return;
                    calls.Add(wave * tags.Length + child);
                    if (child == 0 && wave < 2)
                        Spawn(wave + 1);
                })], [tags[i]]));
            }
        }

        world.Update();
        Assert.That(calls, Is.Empty);
        world.UpdateDeferredCreationEntities = true;
        world.Update();
        Assert.That(births.Count, Is.EqualTo(18));
        Assert.That(births.All(e => e.Has<DelegateBehavior>()), Is.True);
        Assert.That(calls, Is.EquivalentTo(new[] { -1 }.Concat(Enumerable.Range(0, 18))));
        Assert.That(calls.Where(x => x >= 0).Select(x => x / 6), Is.Ordered);
    }

    [Test]
    public void FirstSameTickFailureLeavesTheNextCreationBatchUsable()
    {
        using var world = new World(updateDeferredCreationEntities: true);
        int parents = 0, children = 0;
        Entity delayed = default;
        world.Create(new DelegateBehavior(() =>
        {
            int tick = ++parents;
            if (tick == 1)
                world.Create(new DelegateBehavior(() =>
                {
                    if (parents != 1) return;
                    delayed = world.Create(new DelegateBehavior(() => children++));
                    throw new InvalidOperationException("first deferred callback");
                }));
            else if (tick == 2)
                world.Create(new DelegateBehavior(() => children++));
        }));

        Assert.Throws<InvalidOperationException>(() => world.Update());
        Assert.That(delayed.Has<DelegateBehavior>(), Is.True);
        Assert.That(children, Is.Zero);
        world.Update();
        Assert.That(children, Is.EqualTo(2));
    }
}
