namespace Frent.Native.Tests;

public struct GameConfig { public int Level; public float Gravity; }
public struct SingletonTag { }
[InternalBufferCapacity(2)] public struct ScoreEntry : IBufferElementData { public int Points; }

public unsafe class SingletonTests : WorldTest
{
    [Test]
    public void WorldSingletonRoundTrip()
    {
        Assert.That(World.HasSingleton<GameConfig>(), Is.False);
        Assert.That(World.TryGetSingleton<GameConfig>(out _), Is.False);
        Assert.That(World.TryGetSingletonEntity<GameConfig>(out Entity none), Is.False);
        Assert.That(none, Is.EqualTo(Entity.Null));
        var ex = Assert.Throws<InvalidOperationException>(() => World.GetSingleton<GameConfig>());
        Assert.That(ex!.Message, Is.EqualTo("Singleton access requires the query to match exactly one entity."));

        Entity e = World.CreateEntity(new GameConfig { Level = 3, Gravity = 9.8f });
        World.CreateEntity(new Position()); // unrelated
        Assert.That(World.HasSingleton<GameConfig>(), Is.True);
        Assert.That(World.GetSingletonEntity<GameConfig>(), Is.EqualTo(e));
        Assert.That(World.GetSingleton<GameConfig>().Level, Is.EqualTo(3));
        World.SetSingleton(new GameConfig { Level = 4 });
        Assert.That(World.GetComponent<GameConfig>(e).Level, Is.EqualTo(4));
        World.GetSingletonRW<GameConfig>().Level++;
        Assert.That(World.TryGetSingleton(out GameConfig cfg) && cfg.Level == 5, Is.True);

        World.CreateEntity(new GameConfig());
        Assert.Throws<InvalidOperationException>(() => World.GetSingleton<GameConfig>());
        Assert.Throws<InvalidOperationException>(() => World.SetSingleton(new GameConfig()));
        Assert.Throws<InvalidOperationException>(() => World.GetSingletonEntity<GameConfig>());
        Assert.That(World.TryGetSingleton<GameConfig>(out _), Is.False);
        Assert.That(World.HasSingleton<GameConfig>(), Is.False);
    }

    [Test]
    public void SingletonBumpsChangeVersionOnWrite()
    {
        Entity e = World.CreateEntity(new GameConfig());
        var q = World.Query().With<GameConfig>().Build();
        World.IncrementVersion();
        uint v = World.GlobalVersion;
        _ = q.GetSingleton<GameConfig>();
        Assert.That(ChunkChangedSince(q, v), Is.False, "reads do not bump");
        q.SetSingleton(new GameConfig { Level = 1 });
        Assert.That(ChunkChangedSince(q, v), Is.True);
        World.IncrementVersion();
        v = World.GlobalVersion;
        q.GetSingletonRW<GameConfig>().Level = 2;
        Assert.That(ChunkChangedSince(q, v), Is.True);
        Assert.That(World.GetComponent<GameConfig>(e).Level, Is.EqualTo(2));
    }

    private static bool ChunkChangedSince(NativeQuery q, uint version)
    {
        var it = q.GetChunkIterator();
        it.MoveNext();
        return it.Current.DidChange(ComponentType<GameConfig>.Value, version - 1);
    }

    [Test]
    public void QuerySingletonFollowsFiltersAndPrefabs()
    {
        // several entities exist, but the query narrows them to one: by tag, by enabled state, prefab left out
        World.CreateEntity(new GameConfig { Level = 1 });
        Entity tagged = World.CreateEntity(new GameConfig { Level = 2 }, new SingletonTag());
        Entity prefab = World.CreateEntity(new GameConfig { Level = 3 }, new SingletonTag());
        World.AddComponent<Prefab>(prefab);
        var q = World.Query().With<GameConfig>().With<SingletonTag>().Build();
        Assert.That(q.GetSingletonEntity(), Is.EqualTo(tagged));
        Assert.That(q.GetSingleton<GameConfig>().Level, Is.EqualTo(2));

        var en = World.Query().With<EnA>().Build();
        var ents = new Entity[700];
        for (int i = 0; i < ents.Length; i++) ents[i] = World.CreateEntity(new EnA(i));
        Assert.Throws<InvalidOperationException>(() => en.GetSingleton<EnA>());
        for (int i = 0; i < ents.Length; i++) if (i != 613) World.SetComponentEnabled<EnA>(ents[i], false);
        Assert.That(en.GetSingletonEntity(), Is.EqualTo(ents[613]), "the only enabled row, in the second chunk");
        Assert.That(en.GetSingleton<EnA>().V, Is.EqualTo(613));
        Assert.That(World.GetSingleton<EnA>().V, Is.EqualTo(613));
        Assert.Throws<InvalidOperationException>(() => en.GetSingleton<Position>(), "the singleton lacks the component");
        Assert.That(en.TryGetSingleton<Position>(out _), Is.False);
        World.SetComponentEnabled<EnA>(ents[613], false);
        Assert.That(en.HasSingleton(), Is.False);
        Assert.That(en.TryGetSingletonEntity(out _), Is.False);
    }

    [Test]
    public void SingletonBuffer()
    {
        Assert.Throws<InvalidOperationException>(() => World.GetSingletonBuffer<ScoreEntry>());
        Entity e = World.CreateEntity(new Health(1));
        World.AddBuffer<ScoreEntry>(e);
        var b = World.GetSingletonBuffer<ScoreEntry>();
        for (int i = 0; i < 5; i++) b.Add(new ScoreEntry { Points = i });
        Assert.That(World.GetBuffer<ScoreEntry>(e).Length, Is.EqualTo(5));
        Assert.That(World.TryGetSingletonBuffer(out DynamicBuffer<ScoreEntry> rb, readOnly: true) && rb[4].Points == 4, Is.True);
        var q = World.Query().With<Health>().Build();
        Assert.That(q.GetSingletonBuffer<ScoreEntry>()[2].Points, Is.EqualTo(2));
        Assert.Throws<InvalidOperationException>(() => q.GetSingleton<ScoreEntry>(), "a buffer is read with GetSingletonBuffer");
        World.AddBuffer<ScoreEntry>(World.CreateEntity());
        Assert.That(World.TryGetSingletonBuffer<ScoreEntry>(out _), Is.False);
    }

    [Test]
    public void TagSingleton()
    {
        Entity e = World.CreateEntity(new SingletonTag());
        Assert.That(World.GetSingletonEntity<SingletonTag>(), Is.EqualTo(e));
        Assert.That(World.TryGetSingleton<SingletonTag>(out _), Is.True);
        World.SetSingleton(new SingletonTag());
    }
}
