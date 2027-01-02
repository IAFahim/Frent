using System;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;

namespace UnityCompatTests;

public struct OrderProbeIdleSystem : ISystem
{
    public void OnUpdate(ref SystemState state) { }
}

[TestFixture]
public sealed class ComponentOrderVersionLawTests
{
    private static ComponentType T<T>() where T : unmanaged => ComponentType.ReadWrite<T>();
    private static int[] Version(EntityManager em, ComponentType[] types)
    {
        var values = new int[types.Length];
        for (int i = 0; i < types.Length; ++i) values[i] = em.GetComponentOrderVersion(types[i]);
        return values;
    }

    private static void Change(EntityManager em, ComponentType[] types, int mask, Action action, string step)
    {
        var before = Version(em, types);
        action();
        var after = Version(em, types);
        for (int i = 0; i < types.Length; ++i)
        {
            if ((mask & (1 << i)) != 0)
                Assert.That(unchecked(after[i] - before[i]), Is.GreaterThan(0), step + " changed type " + types[i].TypeIndex);
            else
                Assert.That(after[i], Is.EqualTo(before[i]), step + " untouched type " + types[i].TypeIndex);
        }
    }

    [Test]
    public void SingleStructuralChangesArePerTypeEvenWithinOneSystemVersion()
    {
        using var w = new World("order-single");
        var m = w.EntityManager;
        var ts = new[] { T<Tiny>(), T<MarkerA>(), T<Health>(), T<IntElem>() };
        Entity a = default, b = default;
        Assert.Multiple(() =>
        {
            Change(m, ts, 0, () => m.CreateArchetype(T<Tiny>()), "archetype without rows");
            Change(m, ts, 1, () => a = m.CreateEntity(T<Tiny>()), "create tiny");
            Change(m, ts, 4, () => b = m.CreateEntity(T<Health>()), "create unrelated");
            Change(m, ts, 0, () => m.SetComponentData(a, new Tiny { Value = 42 }), "write tiny");
            Change(m, ts, 3, () => m.AddComponent<MarkerA>(a), "add tag with retained tiny");
            Change(m, ts, 0, () => m.AddComponent<MarkerA>(a), "repeat existing tag add");
            Change(m, ts, 0, () => m.RemoveComponent<Health>(a), "absent remove");
            Change(m, ts, 11, () => m.AddBuffer<IntElem>(a), "add buffer");
            Change(m, ts, 0, () => m.GetBuffer<IntElem>(a).Add(new IntElem { Value = 99 }), "buffer append");
            Assert.That(m.GetComponentOrderVersion<Tiny>(), Is.EqualTo(m.GetComponentOrderVersion(T<Tiny>())));
            Assert.That(m.GetComponentOrderVersion<MarkerA>(), Is.EqualTo(m.GetComponentOrderVersion(T<MarkerA>())));
            Assert.That(m.GetComponentOrderVersion<IntElem>(), Is.EqualTo(m.GetComponentOrderVersion(T<IntElem>())));
            Change(m, ts, 11, () => m.RemoveComponent<IntElem>(a), "remove buffer");
            Change(m, ts, 3, () => m.DestroyEntity(a), "destroy tiny and tag");
            Change(m, ts, 4, () => m.DestroyEntity(b), "destroy unrelated");
        });
        Assert.That(m.Exists(a), Is.False);
        Assert.That(m.Exists(b), Is.False);
    }

    [Test]
    public void SystemVersionAndEnableBitsAreNotComponentOrderChanges()
    {
        using var w = new World("order-system");
        var m = w.EntityManager;
        var e = m.CreateEntity(T<Tiny>(), T<ActiveFlag>());
        var other = m.CreateEntity(T<Health>());
        var idle = w.GetOrCreateSystem<OrderProbeIdleSystem>();
        var ts = new[] { T<Tiny>(), T<ActiveFlag>(), T<Health>(), T<MarkerB>() };
        Assert.Multiple(() =>
        {
            var global = m.GlobalSystemVersion;
            Change(m, ts, 0, () => idle.Update(w.Unmanaged), "no-op system update");
            Assert.That(m.GlobalSystemVersion, Is.Not.EqualTo(global));
            Change(m, ts, 0, () => m.SetComponentEnabled<ActiveFlag>(e, false), "disable bit only");
            Change(m, ts, 0, () => m.SetComponentEnabled<ActiveFlag>(e, true), "enable bit only");
            Change(m, ts, 12, () => m.AddComponent<MarkerB>(other), "unrelated move same world");
            Assert.That(m.HasComponent<MarkerB>(other), Is.True);
        });
    }

    [Test]
    public void WholeArchetypeMovesAndDestroyIncludeEveryAffectedType()
    {
        using var w = new World("order-whole");
        var m = w.EntityManager;
        var arch = m.CreateArchetype(T<Tiny>());
        var ts = new[] { T<Tiny>(), T<MarkerA>(), T<Health>(), T<Energy>() };
        using var q = m.CreateEntityQuery(T<Tiny>());
        Assert.Multiple(() =>
        {
            Change(m, ts, 1, () => m.CreateEntity(arch, 4200), "bulk create");
            Assert.That(q.CalculateEntityCount(), Is.EqualTo(4200));
            Change(m, ts, 3, () => m.AddComponent<MarkerA>(q), "whole tag relabel");
            Change(m, ts, 7, () => m.AddComponent<Health>(q), "whole data move");
            Change(m, ts, 7, () => m.RemoveComponent<MarkerA>(q), "whole tag remove");
            Change(m, ts, 5, () => m.DestroyEntity(q), "whole destroy");
            Assert.That(q.CalculateEntityCount(), Is.Zero);
            Change(m, ts, 0, () => m.DestroyEntity(q), "empty destroy");
        });
    }

    [Test]
    public void FilteredMovesOnlyChangeOrderWhenAnyEntityPasses()
    {
        using var w = new World("order-filter");
        var m = w.EntityManager;
        var arch = m.CreateArchetype(T<Tiny>(), T<ActiveFlag>());
        var ts = new[] { T<Tiny>(), T<ActiveFlag>(), T<Health>(), T<MarkerA>() };
        using var rows = new NativeArray<Entity>(4200, Allocator.Temp);
        m.CreateEntity(arch, rows);
        for (int i = 0; i < rows.Length; i++) m.SetComponentEnabled<ActiveFlag>(rows[i], false);
        using var q = m.CreateEntityQuery(T<ActiveFlag>(), T<Tiny>());
        using var moved = m.CreateEntityQuery(T<Health>());
        Assert.Multiple(() =>
        {
            Change(m, ts, 0, () => m.AddComponent<Health>(q), "all filtered out");
            for (int i = 0; i < rows.Length; i += 2) m.SetComponentEnabled<ActiveFlag>(rows[i], true);
            Change(m, ts, 7, () => m.AddComponent<Health>(q), "filtered data move");
            Assert.That(moved.CalculateEntityCount(), Is.EqualTo(2100));
            Change(m, ts, 7, () => m.DestroyEntity(q), "filtered destroy");
            Assert.That(moved.CalculateEntityCount(), Is.Zero);
            for (int i = 0; i < rows.Length; ++i) Assert.That(m.Exists(rows[i]), Is.EqualTo((i & 1) != 0));
        });
    }

    [Test]
    public void CommandBufferAndInstantiationMarkActualRows()
    {
        using var w = new World("order-ecb");
        var m = w.EntityManager;
        var e = m.CreateEntity(T<Tiny>());
        var ts = new[] { T<Tiny>(), T<Health>(), T<Score>(), T<MarkerA>() };
        Assert.Multiple(() =>
        {
            using (var cb = new EntityCommandBuffer(Allocator.Temp))
            {
                cb.AddComponent(e, new Health { Value = 9 });
                cb.AddComponent<MarkerA>(e);
                Change(m, ts, 11, () => cb.Playback(m), "batched add");
            }
            Assert.That(m.GetComponentData<Health>(e).Value, Is.EqualTo(9));
            Assert.That(m.HasComponent<MarkerA>(e), Is.True);
            using (var cb = new EntityCommandBuffer(Allocator.Temp))
            {
                cb.SetComponent(e, new Health { Value = 7 });
                Change(m, ts, 0, () => cb.Playback(m), "batched value only");
            }
            Entity copy = default;
            Change(m, ts, 11, () => copy = m.Instantiate(e), "single instantiate");
            Assert.That(m.GetComponentData<Health>(copy).Value, Is.EqualTo(7));
            using var copies = new NativeArray<Entity>(300, Allocator.Temp);
            Change(m, ts, 11, () => m.Instantiate(e, copies), "bulk instantiate");
            using (var cb = new EntityCommandBuffer(Allocator.Temp))
            {
                cb.RemoveComponent<Health>(copy);
                Change(m, ts, 11, () => cb.Playback(m), "batched remove");
            }
            Assert.That(m.HasComponent<Health>(copy), Is.False);
        });
    }

    [Test]
    public void SharedValueRelocationAndCleanupAffectOrdinaryTypes()
    {
        using var w = new World("order-cleanup");
        var m = w.EntityManager;
        var e = m.CreateEntity(T<Tiny>(), T<TeamShared>(), T<CleanupTag>());
        var ts = new[] { T<Tiny>(), T<CleanupTag>(), T<Health>() };
        Assert.Multiple(() =>
        {
            Change(m, ts, 3, () => m.SetSharedComponent(e, new TeamShared { TeamId = 3 }), "shared variant relocation");
            Change(m, ts, 0, () => m.SetSharedComponent(e, new TeamShared { TeamId = 3 }), "same shared value");
            Change(m, ts, 3, () => m.DestroyEntity(e), "detach retained cleanup");
            Assert.That(m.Exists(e), Is.True);
            Assert.That(m.HasComponent<Tiny>(e), Is.False);
            Assert.That(m.HasComponent<CleanupTag>(e), Is.True);
            Change(m, ts, 2, () => m.RemoveComponent<CleanupTag>(e), "last cleanup destroy");
            Assert.That(m.Exists(e), Is.False);
        });
    }

    [Test]
    public void WorldVersionsAreIndependentAndLastRemovalIsNotForgotten()
    {
        using var a = new World("order-a");
        using var b = new World("order-b");
        var am = a.EntityManager;
        var bm = b.EntityManager;
        var ts = new[] { T<Tiny>(), T<Health>() };
        var baseline = Version(bm, ts);
        Assert.Multiple(() =>
        {
            Entity e = default;
            Change(am, ts, 1, () => e = am.CreateEntity(T<Tiny>()), "a create");
            Assert.That(Version(bm, ts), Is.EqualTo(baseline));
            Change(am, ts, 1, () => am.DestroyEntity(e), "a last destroy");
            var saved = Version(am, ts);
            Change(bm, ts, 1, () => bm.CreateEntity(T<Tiny>()), "b create");
            Assert.That(Version(am, ts), Is.EqualTo(saved));
        });
    }

    [Test]
    public void PartialDestroyAndRemoveInvalidateOnlyTheAffectedEntityTypes()
    {
        using var w = new World("order-partial-destroy");
        var m = w.EntityManager;
        var arch = m.CreateArchetype(T<Tiny>(), T<ActiveFlag>(), T<Health>());
        var ts = new[] { T<Tiny>(), T<ActiveFlag>(), T<Health>(), T<MarkerA>() };
        using var rows = new NativeArray<Entity>(4200, Allocator.Temp);
        m.CreateEntity(arch, rows);
        for (int i = 0; i < rows.Length; ++i)
        {
            m.SetComponentData(rows[i], new Tiny { Value = i });
            m.SetComponentEnabled<ActiveFlag>(rows[i], (i & 1) == 0);
        }
        using var q = m.CreateEntityQuery(T<ActiveFlag>(), T<Tiny>());
        Assert.Multiple(() =>
        {
            Change(m, ts, 7, () => m.DestroyEntity(q), "partial filtered destroy");
            for (int i = 0; i < rows.Length; ++i)
            {
                Assert.That(m.Exists(rows[i]), Is.EqualTo((i & 1) != 0));
                if ((i & 1) != 0)
                {
                    Assert.That(m.GetComponentData<Tiny>(rows[i]).Value, Is.EqualTo(i));
                    m.SetComponentEnabled<ActiveFlag>(rows[i], (i & 3) == 1);
                }
            }
            Change(m, ts, 7, () => m.RemoveComponent<Health>(q), "partial filtered remove");
            for (int i = 1; i < rows.Length; i += 2)
            {
                Assert.That(m.HasComponent<Health>(rows[i]), Is.EqualTo((i & 3) != 1));
                m.SetComponentEnabled<ActiveFlag>(rows[i], false);
            }
            Change(m, ts, 0, () => m.RemoveComponent<Health>(q), "no matching rows");
        });
    }

    [Test]
    public void ChunkComponentDescriptorAndOrdinaryTypeHaveSeparateOrderVersions()
    {
        using var w = new World("order-chunk");
        var m = w.EntityManager;
        var e = m.CreateEntity(T<Tiny>());
        var chunk = ComponentType.ChunkComponent<Acc>();
        var ts = new[] { T<Tiny>(), chunk, T<Acc>(), T<Health>() };
        Assert.Multiple(() =>
        {
            Change(m, ts, 3, () => m.AddChunkComponentData(e, new Acc { Value = 3 }), "add chunk component");
            Assert.That(m.GetChunkComponentData<Acc>(e).Value, Is.EqualTo(3));
            Change(m, ts, 0, () => m.SetChunkComponentData(e, new Acc { Value = 7 }), "write chunk");
            Change(m, ts, 0, () => m.AddChunkComponentData(e, new Acc { Value = 9 }), "present chunk add");
            Assert.That(m.GetChunkComponentData<Acc>(e).Value, Is.EqualTo(9));
            Assert.That(m.GetComponentOrderVersion<Acc>(), Is.EqualTo(m.GetComponentOrderVersion(T<Acc>())));
            Change(m, ts, 3, () => m.RemoveComponent(e, chunk), "remove chunk");
            Assert.That(m.HasChunkComponent<Acc>(e), Is.False);
        });
    }

    [Test]
    public void SharedQueryRelocationAffectsOrdinaryAndSharedTypeOrder()
    {
        using var w = new World("order-shared-query");
        var m = w.EntityManager;
        var a = m.CreateArchetype(T<Tiny>(), T<ActiveFlag>(), T<TeamShared>());
        var ts = new[] { T<Tiny>(), T<ActiveFlag>(), T<TeamShared>(), T<Health>() };
        using var rows = new NativeArray<Entity>(130, Allocator.Temp);
        m.CreateEntity(a, rows);
        using var q = m.CreateEntityQuery(T<Tiny>(), T<ActiveFlag>());
        Assert.Multiple(() =>
        {
            Change(m, ts, 7, () => m.NativeWorld.SetSharedComponent(q.EffectiveNative, new TeamShared { TeamId = 5 }), "whole shared relocation");
            Change(m, ts, 0, () => m.NativeWorld.SetSharedComponent(q.EffectiveNative, new TeamShared { TeamId = 5 }), "same shared value");
            for (int i = 0; i < rows.Length; ++i)
                m.SetComponentEnabled<ActiveFlag>(rows[i], (i & 1) == 0);
            Change(m, ts, 7, () => m.NativeWorld.SetSharedComponent(q.EffectiveNative, new TeamShared { TeamId = 9 }), "partial shared relocation");
            Assert.That(m.GetComponentOrderVersion<TeamShared>(), Is.EqualTo(m.GetComponentOrderVersion(T<TeamShared>())));
            for (int i = 0; i < rows.Length; ++i)
                Assert.That(m.GetSharedComponent<TeamShared>(rows[i]).TeamId, Is.EqualTo((i & 1) == 0 ? 9 : 5));
            Change(m, ts, 0, () =>
            {
                var value = new TeamShared { TeamId = 11 };
                m.NativeWorld.InternSharedValue(value);
                Assert.That(m.NativeWorld.ReleaseSharedValue(value), Is.True);
            }, "shared value only");
        });
    }

    [Test]
    public void ChangeFilteredStructuralOperationsRespectActualPassingRows()
    {
        using var w = new World("order-changed-query");
        var m = w.EntityManager;
        var a = m.CreateEntity(T<Tiny>(), T<MarkerA>(), T<ActiveFlag>());
        var b = m.CreateEntity(T<Tiny>(), T<MarkerB>(), T<ActiveFlag>());
        var c = m.CreateEntity(T<Tiny>(), T<MarkerA>(), T<ActiveFlag>());
        m.SetComponentEnabled<ActiveFlag>(c, false);
        var native = m.NativeWorld;
        uint since = native.GlobalVersion;
        native.IncrementVersion();
        m.SetComponentData(a, new Tiny { Value = 3 });
        var q = native.Query().With<Tiny>().With<ActiveFlag>().WithChangeFilter<Tiny>().Build().WithChangeVersion(since);
        var ts = new[] { T<Tiny>(), T<MarkerA>(), T<MarkerB>(), T<ActiveFlag>(), T<Health>() };
        Assert.Multiple(() =>
        {
            Assert.That(q.CalculateEntityCount(), Is.EqualTo(1));
            Change(m, ts, 27, () => native.AddComponent<Health>(q), "changed and enabled move");
            Assert.That(m.HasComponent<Health>(a), Is.True);
            Assert.That(m.HasComponent<Health>(b), Is.False);
            Assert.That(m.HasComponent<Health>(c), Is.False);
            Change(m, ts, 0, () => native.AddComponent<Health>(q), "changed query already present");
            Change(m, ts, 27, () => native.RemoveComponent<Health>(q), "changed query remove");
            Assert.That(m.HasComponent<Health>(a), Is.False);
            Assert.That(m.GetComponentData<Tiny>(a).Value, Is.EqualTo(3));
        });
    }

    [Test]
    public void LinkedPrefabInstantiationAndDestroyMarkNewRowsNotSourcePrefabs()
    {
        using var w = new World("order-linked-prefab");
        var m = w.EntityManager;
        var root = m.CreateEntity(T<Prefab>(), T<LinkedEntityGroup>(), T<LinkHolder>());
        var child = m.CreateEntity(T<Prefab>(), T<Pos>());
        var group = m.GetBuffer<LinkedEntityGroup>(root);
        group.Add(new LinkedEntityGroup { Value = root });
        group.Add(new LinkedEntityGroup { Value = child });
        m.SetComponentData(root, new LinkHolder { Target = child });
        m.SetComponentData(child, new Pos { X = 17 });
        var ts = new[] { T<LinkedEntityGroup>(), T<LinkHolder>(), T<Pos>(), T<Prefab>(), T<Health>() };
        Entity instance = default, copiedChild = default;
        Assert.Multiple(() =>
        {
            Change(m, ts, 7, () => instance = m.Instantiate(root), "linked clone");
            Assert.That(m.HasComponent<Prefab>(instance), Is.False);
            copiedChild = m.GetComponentData<LinkHolder>(instance).Target;
            Assert.That(m.Exists(copiedChild), Is.True);
            Assert.That(copiedChild, Is.Not.EqualTo(child));
            Assert.That(m.GetComponentData<Pos>(copiedChild).X, Is.EqualTo(17));
            Change(m, ts, 7, () => m.DestroyEntity(instance), "linked destroy");
            Assert.That(m.Exists(instance), Is.False);
            Assert.That(m.Exists(copiedChild), Is.False);
            Assert.That(m.Exists(root), Is.True);
            Assert.That(m.Exists(child), Is.True);
        });
    }

    [Test]
    public void WholeWorldLoadAppendsFreshRowsAndDoesNotInstallSavedVersions()
    {
        using var source = Frent.Native.NativeWorld.Create(32);
        var saved = source.CreateEntity(new Tiny { Value = 47 });
        source.AddBuffer<IntElem>(saved).Add(new IntElem { Value = 81 });
        source.AddSharedComponent(saved, new TeamShared { TeamId = 13 });
        var image = Frent.Native.WorldSerializer.WriteToArray(source);
        using var emptySource = Frent.Native.NativeWorld.Create(16);
        var emptyImage = Frent.Native.WorldSerializer.WriteToArray(emptySource);
        using var target = new World("order-world-load");
        var m = target.EntityManager;
        var other = m.CreateEntity(T<Health>());
        m.SetComponentData(other, new Health { Value = 93 });
        var ts = new[] { T<Tiny>(), T<IntElem>(), T<TeamShared>(), T<Health>(), T<Score>() };
        Frent.Native.WorldReadResult result = default;
        var opts = new Frent.Native.WorldReadOptions { CollectEntities = true }.AddToEachEntity(new Score { Value = 19 });
        Assert.Multiple(() =>
        {
            Change(m, ts, 0, () => Frent.Native.WorldSerializer.Read(m.NativeWorld, emptyImage), "empty world load");
            for (int i = 0; i < 2; ++i)
            {
                Change(m, ts, 23, () => result = Frent.Native.WorldSerializer.Read(m.NativeWorld, image, opts), "whole world append");
                Assert.That(result.EntityCount, Is.EqualTo(1));
                Assert.That(result.Entities, Has.Length.EqualTo(1));
                var loaded = Entity.FromNative(result.Entities![0]);
                Assert.That(m.GetComponentData<Tiny>(loaded).Value, Is.EqualTo(47));
                Assert.That(m.GetBuffer<IntElem>(loaded)[0].Value, Is.EqualTo(81));
                Assert.That(m.GetSharedComponent<TeamShared>(loaded).TeamId, Is.EqualTo(13));
                Assert.That(m.GetComponentData<Score>(loaded).Value, Is.EqualTo(19));
            }
            Assert.That(m.Exists(other), Is.True);
            Assert.That(m.GetComponentData<Health>(other).Value, Is.EqualTo(93));
            Assert.That(Frent.Native.WorldSerializer.WriteToArray(source), Is.EqualTo(image));
        });
    }

    [Test]
    public void CoalescedCommandBufferDoesNotInvalidateAnUnchangedArchetype()
    {
        using var w = new World("order-coalesced");
        var m = w.EntityManager;
        var e = m.CreateEntity(T<Tiny>());
        var ts = new[] { T<Tiny>(), T<Health>(), T<Score>() };
        Assert.Multiple(() =>
        {
            using (var cb = new EntityCommandBuffer(Allocator.Temp))
            {
                cb.AddComponent(e, new Health { Value = 3 });
                cb.RemoveComponent<Health>(e);
                Change(m, ts, 0, () => cb.Playback(m), "coalesced add/remove");
            }
            Assert.That(m.HasComponent<Health>(e), Is.False);
            using (var cb = new EntityCommandBuffer(Allocator.Temp))
            {
                cb.AddComponent(e, new Score { Value = 5 });
                Change(m, ts, 5, () => cb.Playback(m), "real coalesced add");
            }
            Assert.That(m.GetComponentData<Score>(e).Value, Is.EqualTo(5));
        });
    }


    [Test]
    public void SharedTypeOrderTracksActualStructuralMovesButNotValuePins()
    {
        using var w = new World("order-shared-only");
        var m = w.EntityManager;
        var ts = new[] { T<TeamShared>(), T<BucketShared>(), T<Health>() };
        Entity e = default, copy = default;
        Assert.Multiple(() =>
        {
            Change(m, ts, 1, () => e = m.CreateEntity(T<TeamShared>()), "create shared-only row");
            Change(m, ts, 3, () => m.AddSharedComponent(e, new BucketShared { Bucket = 7 }), "add second shared type");
            Change(m, ts, 3, () => m.SetSharedComponent(e, new TeamShared { TeamId = 5 }), "actual shared-only relocation");
            Change(m, ts, 0, () => m.SetSharedComponent(e, new TeamShared { TeamId = 5 }), "same shared value");
            Change(m, ts, 0, () =>
            {
                var unused = new TeamShared { TeamId = 101 };
                m.NativeWorld.InternSharedValue(unused);
                Assert.That(m.NativeWorld.ReleaseSharedValue(unused), Is.True);
            }, "pin and release value without rows");
            using var empty = m.CreateEntityQuery(T<TeamShared>(), T<BucketShared>());
            empty.SetSharedComponentFilter(new TeamShared { TeamId = 101 });
            Assert.That(empty.CalculateEntityCount(), Is.Zero);
            Change(m, ts, 0, () => m.RemoveComponent<BucketShared>(empty), "empty shared-value query");
            Change(m, ts, 3, () => copy = m.Instantiate(e), "instantiate shared-only row");
            Assert.That(m.GetSharedComponent<TeamShared>(copy).TeamId, Is.EqualTo(5));
            Assert.That(m.GetSharedComponent<BucketShared>(copy).Bucket, Is.EqualTo(7));
            Change(m, ts, 3, () => m.RemoveComponent<BucketShared>(copy), "remove shared type from clone");
            Assert.That(m.HasComponent<BucketShared>(copy), Is.False);
            Change(m, ts, 1, () => m.DestroyEntity(copy), "destroy one shared-type row");
            Change(m, ts, 3, () => m.DestroyEntity(e), "destroy both shared-types row");
            Change(m, ts, 4, () => m.CreateEntity(T<Health>()), "unrelated row");
            Assert.That(m.GetComponentOrderVersion<TeamShared>(), Is.EqualTo(m.GetComponentOrderVersion(ts[0])));
            Assert.That(m.GetComponentOrderVersion<BucketShared>(), Is.EqualTo(m.GetComponentOrderVersion(ts[1])));
        });
    }

    private static Entity SpawnOrderShared(EntityManager m, int id, int team)
    {
        var e = m.CreateEntity(T<Tiny>(), T<Health>(), T<ActiveFlag>(), T<TeamShared>());
        m.SetComponentData(e, new Tiny { Value = id });
        m.SetComponentData(e, new Health { Value = id * 10 });
        m.SetSharedComponent(e, new TeamShared { TeamId = team });
        return e;
    }

    [Test]
    public void EmptyRetainedFilterCannotInvalidateRecycledValueAndResumedFilterMovesOnlyItsOwnRows()
    {
        using var w = new World("retained-order-shared");
        var m = w.EntityManager;
        var a = SpawnOrderShared(m, 1, 2);
        var b = SpawnOrderShared(m, 2, 2);
        var c = SpawnOrderShared(m, 3, 3);
        var other = m.CreateEntity(T<MarkerB>());
        var types = new[] { T<Tiny>(), T<Health>(), T<ActiveFlag>(), T<TeamShared>(), T<MarkerB>() };
        using var query = m.CreateEntityQuery(T<Tiny>(), T<Health>(), T<ActiveFlag>(), T<TeamShared>());
        query.SetSharedComponentFilter(new TeamShared { TeamId = 2 });
        Assert.That(query.CalculateEntityCount(), Is.EqualTo(2));
        int oldIndex = m.NativeWorld.GetSharedValueIndex(new TeamShared { TeamId = 2 });
        Assert.That(oldIndex, Is.GreaterThan(0));
        Assert.Multiple(() =>
        {
            Change(m, types, 15, () => m.SetSharedComponent(a, new TeamShared { TeamId = 3 }), "nonlast old holder moves");
            Assert.That(query.CalculateEntityCount(), Is.EqualTo(1));
            Change(m, types, 15, () => m.SetSharedComponent(b, new TeamShared { TeamId = 3 }), "last old holder moves");
            Assert.That(m.NativeWorld.GetSharedValueIndex(new TeamShared { TeamId = 2 }), Is.EqualTo(-1));
            Assert.That(query.CalculateEntityCount(), Is.Zero);
            Change(m, types, 15, () => m.SetSharedComponent(c, new TeamShared { TeamId = 50 }), "recycled shared index receives another value");
            Assert.That(m.NativeWorld.GetSharedValueIndex(new TeamShared { TeamId = 50 }), Is.EqualTo(oldIndex));
            Assert.That(query.CalculateEntityCount(), Is.Zero);
            Change(m, types, 0, () => m.RemoveComponent<Health>(query), "empty cached old-value query");
            Assert.That(m.HasComponent<Health>(c), Is.True);
            Change(m, types, 15, () => m.SetSharedComponent(a, new TeamShared { TeamId = 2 }), "old value returns at new index");
            Assert.That(m.NativeWorld.GetSharedValueIndex(new TeamShared { TeamId = 2 }), Is.GreaterThan(0).And.Not.EqualTo(oldIndex));
            Assert.That(query.CalculateEntityCount(), Is.EqualTo(1));
            Change(m, types, 15, () => m.RemoveComponent<Health>(query), "actual resumed cached query move");
            Assert.That(m.HasComponent<Health>(a), Is.False);
            Assert.That(m.GetComponentData<Health>(b).Value, Is.EqualTo(20));
            Assert.That(m.GetComponentData<Health>(c).Value, Is.EqualTo(30));
            Assert.That(m.GetSharedComponent<TeamShared>(b).TeamId, Is.EqualTo(3));
            Assert.That(m.GetSharedComponent<TeamShared>(c).TeamId, Is.EqualTo(50));
            Assert.That(m.Exists(other), Is.True);
            Assert.That(query.CalculateEntityCount(), Is.Zero);
            Assert.That(m.GetComponentOrderVersion<Tiny>(), Is.EqualTo(m.GetComponentOrderVersion(types[0])));
            Assert.That(m.GetComponentOrderVersion<Health>(), Is.EqualTo(m.GetComponentOrderVersion(types[1])));
        });
    }

    [Test]
    public void EnableOnlyCommandPlaybackDoesNotInvalidateOrderOrMoveAnEntity()
    {
        using var w = new World("retained-order-enable");
        var m = w.EntityManager;
        var a = SpawnOrderShared(m, 1, 2);
        var b = SpawnOrderShared(m, 2, 2);
        var types = new[] { T<Tiny>(), T<Health>(), T<ActiveFlag>(), T<TeamShared>(), T<MarkerB>() };
        using var query = m.CreateEntityQuery(T<Tiny>(), T<ActiveFlag>(), T<TeamShared>());
        query.SetSharedComponentFilter(new TeamShared { TeamId = 2 });
        Assert.That(query.CalculateEntityCount(), Is.EqualTo(2));
        var chunk = m.GetChunk(a);
        Assert.Multiple(() =>
        {
            using (var cb = new EntityCommandBuffer(Allocator.Temp))
            {
                cb.SetComponentEnabled<ActiveFlag>(a, false);
                Change(m, types, 0, () => cb.Playback(m), "enable-only ECB fast path");
            }
            Assert.That(m.IsComponentEnabled<ActiveFlag>(a), Is.False);
            Assert.That(query.CalculateEntityCount(), Is.EqualTo(1));
            Assert.That(m.GetChunk(a).Equals(chunk), Is.True);
            using (var cb = new EntityCommandBuffer(Allocator.Temp))
            {
                cb.SetComponentEnabled<ActiveFlag>(a, true);
                cb.SetComponent(a, new Health { Value = 91 });
                cb.SetComponentEnabled<ActiveFlag>(b, false);
                Change(m, types, 0, () => cb.Playback(m), "grouped enable-plus-value no structural move");
            }
            Assert.That(m.IsComponentEnabled<ActiveFlag>(a), Is.True);
            Assert.That(m.IsComponentEnabled<ActiveFlag>(b), Is.False);
            Assert.That(query.CalculateEntityCount(), Is.EqualTo(1));
            Assert.That(m.GetComponentData<Health>(a).Value, Is.EqualTo(91));
            Assert.That(m.GetChunk(a).Equals(chunk), Is.True);
        });
    }
}
