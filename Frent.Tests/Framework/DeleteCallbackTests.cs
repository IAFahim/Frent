using Frent.Components;
using static NUnit.Framework.Assert;

namespace Frent.Tests.Framework;

internal class DeleteCallbackTests
{
    internal struct SparseDestroy(Action action) : ISparseComponent, IDestroyable
    {
        public void Destroy() => action();
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Delete_CallbackGrowsEntityTable(bool sparse)
    {
        using World world = new();
        void Spawn()
        {
            for (int i = 0; i < 300; i++)
                world.Create((long)i);
        }

        Entity removed = sparse ? world.Create(11, new SparseDestroy(Spawn)) : world.Create(11);
        if (!sparse)
            removed.OnDelete += _ => Spawn();
        Entity survivor = world.Create(22);

        removed.Delete();
        Entity replacement = world.Create(33);

        That(removed.IsAlive, Is.False);
        That(replacement.EntityID, Is.EqualTo(removed.EntityID));
        removed.Delete();
        That(replacement.Get<int>(), Is.EqualTo(33));
        That(survivor.Get<int>(), Is.EqualTo(22));
        That(world.EntityCount, Is.EqualTo(302));
    }

    [Test]
    public void Delete_CallbackDeletesAndRecreates_KeepsReplacement()
    {
        using World world = new();
        Entity target = world.Create(22);
        Entity last = world.Create(33);
        Entity replacement = default;
        bool entered = false;
        target.OnDelete += e =>
        {
            if (entered)
                return;
            entered = true;
            e.Delete();
            replacement = world.Create(44L);
        };

        target.Delete();

        That(target.IsAlive, Is.False);
        That(replacement.IsAlive, Is.True);
        That(replacement.Get<long>(), Is.EqualTo(44L));
        That(last.Get<int>(), Is.EqualTo(33));
        That(world.EntityCount, Is.EqualTo(2));
    }
}
