using Frent.Core;
using Frent.Core.Archetypes;
using Frent.Systems;
using Frent.Unmanaged;

namespace Frent.Tests;

internal unsafe class ArchetypeHeaderTests
{
    [Test]
    public void PackedTablesStayPutAcrossDeferredGrowth()
    {
        using var world = new World();
        using var lookup = world.CreateNativeEntityLookup();
        Check(lookup.Find(world.Create(), out _), 0);
        Check(lookup.Find(world.Create(true), out _), 1);
        var first = world.Create("seed", 11L);
        var live = lookup.Find(first, out _);
        var deferred = world.WorldArchetypeTable[first.Type.RawIndex].DeferredCreationArchetype
            ?? throw new InvalidOperationException("Expected an eager mixed archetype.");
        var temporary = deferred.Header;
        Check(live, 2);
        Check(temporary, 2);
        var values = lookup.GetComponentLookup<long>();
        var spawned = new Entity[17];
        world.Query<bool>().Delegate<bool>((ref bool trigger) =>
        {
            for (int i = 0; i < spawned.Length; i++)
            {
                spawned[i] = world.Create("spill", 100L + i);
                Assert.That(lookup.Find(spawned[i], out _) == temporary, Is.True);
                Assert.That(values[spawned[i]], Is.EqualTo(100L + i));
            }
            Check(temporary, 2);
        });
        for (int i = 0; i < spawned.Length; i++)
        {
            Assert.That(lookup.Find(spawned[i], out _) == live, Is.True);
            Assert.That(values[spawned[i]], Is.EqualTo(100L + i));
            Assert.That(spawned[i].Get<string>(), Is.EqualTo("spill"));
        }
        Assert.That(values[first], Is.EqualTo(11L));
        int managed = live->FindColumn(Component<string>.ID.RawIndex);
        Assert.That(managed, Is.Positive);
        Assert.That(live->ColumnSizes[managed], Is.Zero);
        Assert.That(live->Columns[managed] == null, Is.True);
        Check(live, 2);
        Check(temporary, 2);
    }

    private static void Check(ArchetypeHeader* header, int count)
    {
        Assert.That(header != null, Is.True);
        Assert.That(header->ColumnCount, Is.EqualTo(count));
        int slots = count + 1;
        Assert.That(header->Columns == (void**)(header + 1), Is.True);
        Assert.That(header->ColumnSizes == (int*)(header->Columns + slots), Is.True);
        Assert.That(header->ColumnComponentIds == (ushort*)(header->ColumnSizes + slots), Is.True);
        Assert.That(header->Columns[0] == null, Is.True);
        Assert.That(header->ColumnSizes[0], Is.Zero);
        Assert.That(header->ColumnComponentIds[0], Is.Zero);
    }
}
