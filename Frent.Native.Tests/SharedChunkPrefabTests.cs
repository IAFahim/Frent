namespace Frent.Native.Tests;

/// <summary>Prefabs carry their shared value and chunk components into instances.</summary>
public unsafe class SharedChunkPrefabTests : WorldTest
{
    [Test]
    public void InstantiateKeepsSharedValueAndChunkComponent()
    {
        Entity prefab = World.CreateEntity(new Position(1, 2, 0));
        World.AddSharedComponent(prefab, new Team(7));
        World.AddChunkComponent(prefab, new ChunkTick(3));
        World.AddComponent<Prefab>(prefab);

        Entity one = World.Instantiate(prefab);
        var many = new Entity[300];
        World.Instantiate(prefab, many);
        var ecb = World.CreateCommandBuffer();
        Entity deferred = ecb.Instantiate(prefab);
        ecb.Playback(ref World);
        ecb.Dispose();

        Assert.That(World.HasComponent<Prefab>(one), Is.False);
        Assert.That(World.GetSharedComponent<Team>(one).Id, Is.EqualTo(7));
        Assert.That(World.HasChunkComponent<ChunkTick>(one), Is.True);
        foreach (Entity e in many)
        {
            Assert.That(World.GetSharedComponent<Team>(e).Id, Is.EqualTo(7));
            Assert.That(World.GetComponent<Position>(e).X, Is.EqualTo(1));
            Assert.That(World.HasChunkComponent<ChunkTick>(e), Is.True);
        }

        NativeQuery q = World.Query().WithSharedComponentFilter(new Team(7)).Build();
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(302)); // the prefab itself is excluded
        q.SetSharedComponentFilter(new Team(8));
        Assert.That(q.CalculateEntityCount(), Is.EqualTo(0));
    }
}
