using Frent.Collections;
using System.Runtime.CompilerServices;
using Frent.Components;
using Frent.Systems;

namespace Frent.Tests;

internal class NativeRowTests
{
    internal readonly record struct Flag(int Value) : ISparseComponent;
    internal struct Edge : ILink;
    internal struct Added;

    [TestCase(true, false)]
    [TestCase(false, true)]
    [TestCase(true, true)]
    public void MovingRowsIntoReservedDenseStorageDoesNotAllocateManagedMetadata(bool sparse, bool linked)
    {
        const int count = 2048;
        using World world = new();
        var warm = world.Create(-1);
        warm.Add(default(Added));
        world.EnsureCapacity(warm.Type, count);
        warm.Delete();

        Entity[] rows = new Entity[count];
        for (int i = 0; i < count; i++)
            rows[i] = sparse ? world.Create(i, new Flag(~i)) : world.Create(i);
        if (linked)
            for (int i = 0; i < count; i += 2)
                rows[i].Link<Edge>(rows[i + 1]);

        long before = GC.GetAllocatedBytesForCurrentThread();
        foreach (var row in rows)
            row.Add(default(Added));
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;

        var query = world.CreateQuery().With<int>().With<Flag>().With<Added>().Build();
        int matched = 0;
        foreach (var row in query.EnumerateWithEntities())
        {
            Assert.That(row.Get<Flag>().Value, Is.EqualTo(~row.Get<int>()));
            matched++;
        }
        Assert.That(matched, Is.EqualTo(sparse ? count : 0));
        for (int i = 0; i < count; i++)
        {
            Assert.That(rows[i].Get<int>(), Is.EqualTo(i));
            Assert.That(rows[i].Has<Added>(), Is.True);
            if (linked && (i & 1) == 0)
                Assert.That(rows[i].HasOutgoingLink<Edge>(rows[i + 1]), Is.True);
        }
        Assert.That(bytes, Is.Zero);
    }

    [Test]
    public void NativeRowsAreAlignedZeroFilledAndRejectOverflowBeforeChangingState()
    {
        NativeArray<Bitset> rows = default;
        try
        {
            Assert.That(RuntimeHelpers.IsReferenceOrContainsReferences<NativeArray<Bitset>>(), Is.False);
            rows.GetOrGrow(0).Set(251);
            rows.GetOrGrow(1024).Set(3);
            Assert.That(rows.Address, Is.Not.EqualTo((nuint)0));
            Assert.That(rows.Address & 63, Is.EqualTo((nuint)0));
            nuint address = rows.Address;
            Assert.Throws<OverflowException>(() => rows.GetOrGrow(int.MaxValue));
            Assert.That(rows.Address, Is.EqualTo(address));
            Assert.That(rows[0].IsSet(251), Is.True);
            Assert.That(rows[1024].IsSet(3), Is.True);
            for (int i = 1; i < 1024; i++)
                Assert.That(rows[i].IsDefault, Is.True);
        }
        finally
        {
            rows.Dispose();
        }
        rows.Dispose();
        Assert.That(rows.Address, Is.EqualTo((nuint)0));
        Assert.That(rows.Length, Is.Zero);
        Assert.Throws<ObjectDisposedException>(() => rows.GetOrGrow(0));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void QueriesFollowGrowthAndWorldReleasesLiveAndSpillRows(bool abort)
    {
        using World world = new();
        var seed = world.Create(0, new Flag(~0));
        world.EnsureCapacity(seed.Type, 4);
        var pair = world.WorldArchetypeTable[seed.Type.RawIndex];
        var live = pair.Archetype.SparseBits;
        Assert.That(pair.DeferredCreationArchetype, Is.Null);
        var query = world.CreateQuery().With<int>().With<Flag>().Build();
        int calls = 0;
        foreach (var current in query.EnumerateWithEntities())
        {
            Assert.That(current, Is.EqualTo(seed));
            calls++;
            for (int i = 1; i <= 129; i++)
            {
                if ((i & 1) == 0) world.Create(i, new Flag(~i));
                else world.Create(i);
            }
        }
        var deferred = world.WorldArchetypeTable[seed.Type.RawIndex].DeferredCreationArchetype
            ?? throw new InvalidOperationException("Expected deferred storage after the spill.");
        var spill = deferred.SparseBits;
        Assert.That(calls, Is.EqualTo(1));
        Assert.That(live.Length, Is.GreaterThan(4));
        Assert.That(spill.Length, Is.GreaterThan(4));
        int matched = 0;
        foreach (var row in query.EnumerateWithEntities())
        {
            Assert.That(row.Get<int>(), Is.EqualTo(matched * 2));
            Assert.That(row.Get<Flag>().Value, Is.EqualTo(~(matched * 2)));
            matched++;
        }
        Assert.That(matched, Is.EqualTo(65));
        if (abort)
        {
            seed.OnDelete += _ => throw new InvalidOperationException("interrupted");
            Assert.Throws<InvalidOperationException>(world.Dispose);
        }
        else world.Dispose();
        Assert.That(live.Length, Is.Zero);
        Assert.That(spill.Length, Is.Zero);
        Assert.Throws<ObjectDisposedException>(() => pair.Archetype.GetBitset(0));
        Assert.Throws<ObjectDisposedException>(() => deferred.GetBitset(0));
    }

    private sealed class Visitor : Frent.Core.IGenericAction
    {
        internal int Seen;
        public void Invoke<T>(ref T value) => Seen++;
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void EmptyMaskStaysUnallocatedAfterLastSparseComponentMovesAway(int operation)
    {
        using World world = new();
        Entity row = world.Create(42, new Flag(7));
        row.Remove<Flag>();
        row.Add(default(Added));
        var masks = world.EntityTable[row.EntityID].Archetype.SparseBits;
        Assert.That(masks.Length, Is.Zero);
        switch (operation)
        {
            case 0:
                int seen = 0;
                foreach (var component in row) seen++;
                Assert.That(seen, Is.EqualTo(2));
                break;
            case 1:
                Assert.That(row.ComponentTypes.Length, Is.EqualTo(2));
                break;
            case 2:
                var visitor = new Visitor();
                row.EnumerateComponents(visitor);
                Assert.That(visitor.Seen, Is.EqualTo(2));
                break;
            case 3:
                row.Delete();
                Assert.That(row.IsAlive, Is.False);
                break;
        }
        Assert.That(masks.Length, Is.Zero);
    }
}
