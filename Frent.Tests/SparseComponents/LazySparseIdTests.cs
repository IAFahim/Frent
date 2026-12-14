using Frent.Components;
using Frent.Core;
using Frent.Marshalling;

namespace Frent.Tests.SparseComponents;

internal sealed partial class LazySparseIdTests
{
    private partial struct Late(int value) : ISparseComponent
    {
        public int Value = value;
    }

    private partial struct Raw : ISparseComponent;

    [Test]
    public void RawEmptyIdBufferIsWritableIsolatedAndCreatedOnlyOnFirstRead()
    {
        _ = Component<Raw>.ID;
        using var warm = new World();
        _ = WorldMarshal.GetSparseSet<Raw>(warm, out _, out _, out _);
        using var left = new World();
        using var right = new World();

        long before = GC.GetAllocatedBytesForCurrentThread();
        int count = WorldMarshal.GetSparseSet<Raw>(left, out var payload, out var ids, out var sparse);
        long first = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.That(first, Is.Positive);
        Assert.That(count, Is.Zero);
        Assert.That(payload.Length, Is.EqualTo(4));
        Assert.That(ids.Length, Is.EqualTo(4));
        Assert.That(sparse.Length, Is.Zero);
        ids[0] = 42;

        before = GC.GetAllocatedBytesForCurrentThread();
        _ = WorldMarshal.GetSparseSet<Raw>(left, out _, out var again, out _);
        long second = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.That(second, Is.Zero);
        Assert.That(again[0], Is.EqualTo(42));

        _ = WorldMarshal.GetSparseSet<Raw>(right, out _, out var otherIds, out _);
        Assert.That(otherIds[0], Is.Zero);
    }

    [Test]
    public void LateRegisteredSetSupportsFirstCopyAndDenseRowSwap()
    {
        using var source = new World();
        using var destination = new World();
        var a = source.Create(new Late(21));
        var copy = destination.CopyEntityFrom(source, source.EntityTable[a.EntityID], a.EntityID, true, true);
        Assert.That(copy.Get<Late>().Value, Is.EqualTo(21));

        var extra = new Entity[7];
        for (int i = 0; i < extra.Length; i++)
            extra[i] = destination.Create(new Late(i));
        int removedId = copy.EntityID;
        copy.Remove<Late>();

        var rows = WorldMarshal.GetSparseRows<Late>(destination);
        Assert.That(rows.Count, Is.EqualTo(7));
        Assert.That(rows.IndexOfId(removedId), Is.EqualTo(-1));
        for (int i = 0; i < extra.Length; i++)
        {
            int id = extra[i].EntityID;
            Assert.That(rows[rows.IndexOfId(id)].Value, Is.EqualTo(i));
            Assert.That(rows.EntityIdAt(rows.IndexOfId(id)), Is.EqualTo(id));
        }
        Assert.That(a.Get<Late>().Value, Is.EqualTo(21));
    }
}
