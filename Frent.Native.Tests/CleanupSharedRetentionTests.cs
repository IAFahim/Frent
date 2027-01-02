namespace Frent.Native.Tests;

public struct RetainedCleanupGroup : ISharedComponentData, ICleanupComponent
{
    public int Value;
    public RetainedCleanupGroup(int value) => Value = value;
}

public sealed class CleanupSharedRetentionTests : WorldTest
{
    static RetainedCleanupGroup Group(int value) => new(value);

    Entity Member(int group, int seed, bool victim, bool withOtherCleanup)
    {
        var entity = victim ? World.CreateEntity(new Position(seed, 0, 0)) : World.CreateEntity();
        if (withOtherCleanup) World.AddComponent(entity, new CleanupA(seed));
        World.AddSharedComponent(entity, Group(group));
        if (victim) World.AddSharedComponent(entity, new Team(seed));
        return entity;
    }

    NativeQuery GroupQuery(int group, bool otherCleanup = false)
    {
        var builder = World.Query().WithSharedComponentFilter(Group(group));
        if (otherCleanup) builder = builder.With<CleanupA>();
        return builder.Build();
    }

    static Entity[] Rows(NativeQuery query)
    {
        var found = new List<Entity>();
        foreach (var chunk in query.GetChunkIterator())
            for (int i = 0; i < chunk.Count; i++) found.Add(chunk.Entities[i]);
        return found.ToArray();
    }

    void DestroyVictims(int route, Entity[] victims)
    {
        if (route == 0)
        {
            foreach (var entity in victims) World.DestroyEntity(entity);
        }
        else if (route == 1) World.DestroyEntities(World.Query().With<Position>().Build());
        else
        {
            var commands = World.CreateCommandBuffer();
            try
            {
                foreach (var entity in victims) commands.DestroyEntity(entity);
                commands.Playback(ref World);
            }
            finally { commands.Dispose(); }
        }
    }

    void RemoveSelected(int route, NativeQuery query, bool shared)
    {
        if (route == 1)
        {
            if (shared) World.RemoveSharedComponent<RetainedCleanupGroup>(query);
            else World.RemoveComponent<CleanupA>(query);
            return;
        }
        var rows = Rows(query);
        if (route == 0)
        {
            foreach (var entity in rows)
            {
                if (shared) World.RemoveSharedComponent<RetainedCleanupGroup>(entity);
                else World.RemoveComponent<CleanupA>(entity);
            }
        }
        else
        {
            var commands = World.CreateCommandBuffer();
            try
            {
                foreach (var entity in rows)
                {
                    if (shared) commands.RemoveSharedComponent<RetainedCleanupGroup>(entity);
                    else commands.RemoveComponent<CleanupA>(entity);
                }
                commands.Playback(ref World);
            }
            finally { commands.Dispose(); }
        }
    }

    void CheckResidue(Entity entity, int group, int seed, bool otherCleanup)
    {
        Assert.That(World.Exists(entity), Is.True);
        if (!World.Exists(entity)) return;
        Assert.That(World.HasComponent<CleanupEntity>(entity), Is.True);
        Assert.That(World.HasComponent<Position>(entity), Is.False);
        Assert.That(World.HasSharedComponent<Team>(entity), Is.False);
        Assert.That(World.HasSharedComponent<RetainedCleanupGroup>(entity), Is.True);
        if (World.HasSharedComponent<RetainedCleanupGroup>(entity))
            Assert.That(World.GetSharedComponent<RetainedCleanupGroup>(entity).Value, Is.EqualTo(group), $"group {group}, seed {seed}");
        Assert.That(World.HasComponent<CleanupA>(entity), Is.EqualTo(otherCleanup));
        if (otherCleanup && World.HasComponent<CleanupA>(entity))
            Assert.That(World.GetComponent<CleanupA>(entity).V, Is.EqualTo(seed));
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public void RetainedSharedGroupsSelectOnlyMatchingCleanupRows(int route)
    {
        var type = ComponentType<RetainedCleanupGroup>.Value;
        Assert.That(type.IsShared && type.IsCleanup, Is.True);
        Assert.That(SharedComponentType<RetainedCleanupGroup>.Value, Is.EqualTo(type));

        var a = Member(7, 41, true, true);
        var b = Member(7, 42, true, true);
        var other = Member(9, 43, true, true);
        var zero = Member(0, 44, true, true);
        var live = Member(7, 45, false, true);
        var group7WithCleanup = GroupQuery(7, true);
        var group7 = GroupQuery(7);
        var group9 = GroupQuery(9);
        var group0 = GroupQuery(0);

        Assert.That(Rows(group7WithCleanup), Is.EquivalentTo(new[] { a, b, live }));
        Assert.That(Rows(group9), Is.EquivalentTo(new[] { other }));
        Assert.That(Rows(group0), Is.EquivalentTo(new[] { zero }));
        DestroyVictims(route, new[] { a, b, other, zero });
        Assert.Multiple(() =>
        {
            CheckResidue(a, 7, 41, true);
            CheckResidue(b, 7, 42, true);
            CheckResidue(other, 9, 43, true);
            CheckResidue(zero, 0, 44, true);
            Assert.That(World.GetArchetype(a), Is.EqualTo(World.GetArchetype(b)));
            Assert.That(World.GetArchetype(a), Is.Not.EqualTo(World.GetArchetype(other)));
            Assert.That(Rows(group7WithCleanup), Is.EquivalentTo(new[] { a, b, live }));
            Assert.That(Rows(group9), Is.EquivalentTo(new[] { other }));
            Assert.That(Rows(group0), Is.EquivalentTo(new[] { zero }));

            RemoveSelected(route, group7WithCleanup, false);
            Assert.That(Rows(group7WithCleanup), Is.Empty);
            CheckResidue(a, 7, 41, false);
            CheckResidue(b, 7, 42, false);
            CheckResidue(other, 9, 43, true);
            CheckResidue(zero, 0, 44, true);
            Assert.That(World.Exists(live), Is.True);
            Assert.That(World.HasComponent<CleanupEntity>(live), Is.False);
            Assert.That(World.HasComponent<CleanupA>(live), Is.False);
            Assert.That(Rows(group7), Is.EquivalentTo(new[] { a, b, live }));

            RemoveSelected(route, group7, true);
            Assert.That(World.Exists(a), Is.False);
            Assert.That(World.Exists(b), Is.False);
            Assert.That(World.Exists(live), Is.True);
            Assert.That(World.HasSharedComponent<RetainedCleanupGroup>(live), Is.False);
            Assert.That(Rows(group7), Is.Empty);
            CheckResidue(other, 9, 43, true);
            CheckResidue(zero, 0, 44, true);
            Assert.That(Rows(group9), Is.EquivalentTo(new[] { other }));
            Assert.That(Rows(group0), Is.EquivalentTo(new[] { zero }));

            RemoveSelected(route, group9, true);
            Assert.That(World.Exists(other), Is.True);
            Assert.That(World.HasSharedComponent<RetainedCleanupGroup>(other), Is.False);
            Assert.That(World.GetComponent<CleanupA>(other).V, Is.EqualTo(43));
            World.RemoveComponent<CleanupA>(other);
            Assert.That(World.Exists(other), Is.False);
            RemoveSelected(route, group0, true);
            Assert.That(World.Exists(zero), Is.True);
            Assert.That(World.HasSharedComponent<RetainedCleanupGroup>(zero), Is.False);
            Assert.That(World.GetComponent<CleanupA>(zero).V, Is.EqualTo(44));
            World.RemoveComponent<CleanupA>(zero);
            Assert.That(World.Exists(zero), Is.False);
            Assert.That(World.Exists(live), Is.True);
        });
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public void SharedOnlyCleanupRetainsItsValueUntilFilteredRemoval(int route)
    {
        var entity = Member(51, 52, true, false);
        var peer = Member(52, 53, false, false);
        var selected = GroupQuery(51);
        var other = GroupQuery(52);
        Assert.That(Rows(selected), Is.EquivalentTo(new[] { entity }));
        DestroyVictims(route, new[] { entity });
        Assert.Multiple(() =>
        {
            CheckResidue(entity, 51, 52, false);
            World.DestroyEntity(entity);
            CheckResidue(entity, 51, 52, false);
            Assert.That(Rows(selected), Is.EquivalentTo(new[] { entity }));
            Assert.That(Rows(other), Is.EquivalentTo(new[] { peer }));

            RemoveSelected(route, selected, true);
            Assert.That(World.Exists(entity), Is.False);
            Assert.That(Rows(selected), Is.Empty);
            Assert.That(World.Exists(peer), Is.True);
            Assert.That(World.GetSharedComponent<RetainedCleanupGroup>(peer).Value, Is.EqualTo(52));
            Assert.That(Rows(other), Is.EquivalentTo(new[] { peer }));

            var later = Member(51, 54, false, false);
            Assert.That(World.Exists(later), Is.True);
            Assert.That(World.HasComponent<CleanupEntity>(later), Is.False);
            Assert.That(Rows(selected), Is.EquivalentTo(new[] { later }));
            RemoveSelected(route, selected, true);
            Assert.That(World.Exists(later), Is.True);
            Assert.That(World.HasSharedComponent<RetainedCleanupGroup>(later), Is.False);
            Assert.That(Rows(selected), Is.Empty);
            Assert.That(Rows(other), Is.EquivalentTo(new[] { peer }));
        });
    }
}
