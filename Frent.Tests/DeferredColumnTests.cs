using Frent.Core;
using Frent.Core.Memory;
using Frent.Core.Archetypes;
using Frent.Systems;
using Frent.Unmanaged;
using Frent.Updating;

namespace Frent.Tests;

[NonParallelizable]
internal unsafe class DeferredColumnTests
{
    [TestCase(false)]
    [TestCase(true)]
    public void OnlyOverflowMaterializesDeferredColumns(bool runtime)
    {
        using var world = new World();
        var seed = runtime ? world.CreateFromObjects([11, "seed"]) : world.Create(11, "seed");
        var pair = world.WorldArchetypeTable[seed.Type.RawIndex];
        var spill = pair.DeferredCreationArchetype
            ?? throw new InvalidOperationException("Expected an eager mixed archetype.");
        var header = spill.Header;
        int scalar = header->FindColumn(Component<int>.ID.RawIndex);
        int label = header->FindColumn(Component<string>.ID.RawIndex);
        Assert.That(header->ColumnCount, Is.EqualTo(2));
        Assert.That(spill.ComponentTypeCount, Is.EqualTo(2));
        Assert.That(scalar, Is.Positive);
        Assert.That(label, Is.Positive);
        Assert.That(header->Capacity, Is.Zero);
        Assert.That(header->Columns[scalar] == ComponentStorageRecord.EmptyColumn, Is.True);
        Assert.That(header->Columns[label] == null, Is.True);
        Assert.That(header->ColumnSizes[scalar], Is.EqualTo(sizeof(int)));
        Assert.That(header->ColumnSizes[label], Is.Zero);
        Assert.That(header->NeedsDeletePlan, Is.EqualTo(1));
        world.EnsureCapacity(seed.Type, 2);
        using var lookup = world.CreateNativeEntityLookup();
        var numbers = lookup.GetComponentLookup<int>();
        var query = world.Query<int>();
        Entity direct = default, overflow = default;
        int calls = 0;
        query.Delegate<int>((ref int borrowed) =>
        {
            ++calls;
            direct = runtime ? world.CreateFromObjects([12, "direct"]) : world.Create(12, "direct");
            Assert.That(lookup.Find(direct, out _) == pair.Archetype.Header, Is.True);
            Assert.That(spill.Capacity, Is.Zero);
            Assert.That(spill.Components.Length, Is.EqualTo(1));
            overflow = runtime ? world.CreateFromObjects([13, "spill"]) : world.Create(13, "spill");
            Assert.That(lookup.Find(overflow, out _) == header, Is.True);
            Assert.That(spill.Components.Length, Is.EqualTo(3));
            Assert.That(ArchetypeRegistry.GetEntry(spill.RegistrySlot).Components, Is.SameAs(spill.Components));
            Assert.That(header->Columns[scalar] == spill.Components[scalar].Native, Is.True);
            Assert.That(numbers[overflow], Is.EqualTo(13));
            Assert.That(overflow.Get<string>(), Is.EqualTo("spill"));
            borrowed += overflow.Get<int>();
        });
        Assert.That(calls, Is.EqualTo(1));
        Assert.That(seed.Get<int>(), Is.EqualTo(24));
        Assert.That(direct.Get<string>(), Is.EqualTo("direct"));
        Assert.That(numbers[overflow], Is.EqualTo(13));
        Assert.That(overflow.Get<string>(), Is.EqualTo("spill"));
        Assert.That(lookup.Find(overflow, out _) == pair.Archetype.Header, Is.True);
        Assert.That(spill.Components[label].Buffer.GetValue(0), Is.Null);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void FailedFirstSpillReleasesInitializedColumnsAndPreservesPendingRows(bool direct)
    {
        using var world = new World();
        var seed = world.Create(11, 22L, 33u);
        world.Create(true);
        var pair = world.WorldArchetypeTable[seed.Type.RawIndex];
        Assert.That(pair.DeferredCreationArchetype, Is.Null);
        var spill = world.EnsureDeferredCreationArchetype(pair.Archetype);
        Assert.That(spill.Capacity, Is.Zero);
        var empty = spill.Components;
        var version = spill.Header->StructureVersion;
        if (direct)
            world.EnsureCapacity(seed.Type, 2);
        var query = world.Query<bool>();
        Entity pending = default, retry = default;
        query.Delegate<bool>((ref bool _) =>
        {
            if (direct)
                pending = world.Create(12, 23L, 34u);
            var records = pair.Archetype.Components;
            var last = records[3];
            int count = world.EntityCount;
            GC.Collect();
            GC.WaitForPendingFinalizers();
            long bytes = NativeAlloc.LiveBytes;
            try
            {
                records[3] = default;
                Assert.Throws<NullReferenceException>(() => world.Create(13, 24L, 35u));
            }
            finally
            {
                records[3] = last;
            }
            Assert.That(NativeAlloc.LiveBytes, Is.EqualTo(bytes));
            Assert.That(world.EntityCount, Is.EqualTo(count));
            Assert.That(spill.Header->Count, Is.EqualTo(direct ? 1 : 0));
            Assert.That(spill.Capacity, Is.Zero);
            Assert.That(spill.Header->Entities == null, Is.True);
            Assert.That(spill.Header->StructureVersion, Is.EqualTo(version));
            Assert.That(spill.Components, Is.SameAs(empty));
            Assert.That(ArchetypeRegistry.GetEntry(spill.RegistrySlot).Components, Is.SameAs(empty));
            Assert.That(world.DeferredCreationArchetypes.Count, Is.EqualTo(direct ? 1 : 0));
            retry = world.Create(14, 25L, 36u);
            Assert.That(retry.Get<long>(), Is.EqualTo(25L));
        });
        Assert.That(world.EntityCount, Is.EqualTo(direct ? 4 : 3));
        Assert.That(seed.Get<int>(), Is.EqualTo(11));
        if (direct)
            Assert.That(pending.Get<uint>(), Is.EqualTo(34u));
        Assert.That(retry.Get<uint>(), Is.EqualTo(36u));
    }
}
