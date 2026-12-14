using Frent.Core;
using Frent.Systems;
using Frent.Tests.SparseComponents;

namespace Frent.Tests.Framework;

internal sealed class EmptyDenseStorageTests
{
    private sealed class Marker;

    [Test]
    public void TaggedSparseRowsKeepTheirDataAcrossSpillAndWorldDisposal()
    {
        using var first = new World();
        var second = new World();
        var tag = Tag<Marker>.ID;
        var trigger = first.Create(true);
        List<Entity> rows = [];
        var handle = ComponentHandle.Create(new SimpleSparseComponent(31));
        try
        {
            var other = second.CreateFromHandles([handle], [tag]);
            first.Query<bool>().Delegate<bool>((ref bool _) =>
            {
                for (var i = 0; i < 24; i++)
                    rows.Add(first.CreateFromHandles([handle], [tag]));
            });
            Assert.That(other.Get<SimpleSparseComponent>().Value, Is.EqualTo(31));
        }
        finally
        {
            handle.Dispose();
            second.Dispose();
        }

        Assert.That(trigger.IsAlive, Is.True);
        Assert.That(first.EntityCount, Is.EqualTo(25));
        foreach (var row in rows)
        {
            Assert.That(row.Get<SimpleSparseComponent>().Value, Is.EqualTo(31));
            Assert.That(row.Has<int>(), Is.False);
            row.Add(42);
            Assert.That(row.Get<int>(), Is.EqualTo(42));
            row.Remove<int>();
            Assert.That(row.Has<int>(), Is.False);
            Assert.That(row.Get<SimpleSparseComponent>().Value, Is.EqualTo(31));
        }
    }
}
