namespace Frent.Native.Tests;

public class QueryReceiverOwnershipTests
{
    [Test]
    public void ForeignQueryCannotDestroyEntitiesThroughAnotherWorld()
    {
        using var source = NativeWorld.Create(8);
        using var receiver = NativeWorld.Create(8);
        Entity a = source.CreateEntity(new Position(11, 0, 0));
        Entity b = receiver.CreateEntity(new Position(22, 0, 0));
        var foreign = source.Query().With<Position>().Build();

        Assert.That(foreign.CalculateEntityCount(), Is.EqualTo(1));
        Assert.Throws<ArgumentException>(() => receiver.AddComponent<TagA>(foreign));
        Assert.Multiple(() =>
        {
            Assert.Throws<ArgumentException>(() => receiver.DestroyEntities(foreign));
            Assert.That(source.Exists(a), Is.True);
            Assert.That(receiver.Exists(b), Is.True);
            Assert.That(source.EntityCount, Is.EqualTo(1));
            Assert.That(receiver.EntityCount, Is.EqualTo(1));
            if (source.Exists(a)) Assert.That(source.GetComponent<Position>(a).X, Is.EqualTo(11));
            if (receiver.Exists(b)) Assert.That(receiver.GetComponent<Position>(b).X, Is.EqualTo(22));
        });
    }

    [Test]
    public void LocalReceiverAndQueryOwnedDestroyRemainValid()
    {
        using var source = NativeWorld.Create(8);
        using var receiver = NativeWorld.Create(8);
        Entity a = source.CreateEntity(new Position(11, 0, 0));
        Entity sourceNeighbor = source.CreateEntity(new Health(31));
        Entity b = receiver.CreateEntity(new Position(22, 0, 0));
        Entity receiverNeighbor = receiver.CreateEntity(new Health(32));
        var sourceQuery = source.Query().With<Position>().Build();
        var receiverQuery = receiver.Query().With<Position>().Build();

        receiver.DestroyEntities(receiverQuery);
        Assert.That(receiver.Exists(b), Is.False);
        Assert.That(receiver.Exists(receiverNeighbor), Is.True);
        Assert.That(source.Exists(a), Is.True);

        sourceQuery.DestroyAll();
        Assert.That(source.Exists(a), Is.False);
        Assert.That(source.Exists(sourceNeighbor), Is.True);
        Assert.That(receiver.GetComponent<Health>(receiverNeighbor).Value, Is.EqualTo(32));
        Assert.That(sourceQuery.CalculateEntityCount(), Is.Zero);
        Assert.That(receiverQuery.CalculateEntityCount(), Is.Zero);
    }
}
