using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using NativeQuery = Frent.Native.NativeQuery;

namespace UnityCompatTests
{
    public struct IndexedHealth : IComponentData { public int Id; }
    public struct IndexedA : IComponentData { }
    public struct IndexedB : IComponentData { }
    public struct IndexedEnabled : IComponentData, IEnableableComponent { }
    public struct IndexedT0 : IComponentData { } public struct IndexedT1 : IComponentData { }
    public struct IndexedT2 : IComponentData { } public struct IndexedT3 : IComponentData { }
    public struct IndexedT4 : IComponentData { } public struct IndexedT5 : IComponentData { }
    public struct IndexedT6 : IComponentData { } public struct IndexedT7 : IComponentData { }
    public struct IndexedQueryOwner : ISystem { }

    [NonParallelizable]
    public class SystemDescriptorAdaptiveCacheTests
    {
        private static readonly ComponentType[] Tags = { ComponentType.ReadOnly<IndexedT0>(), ComponentType.ReadOnly<IndexedT1>(),
            ComponentType.ReadOnly<IndexedT2>(), ComponentType.ReadOnly<IndexedT3>(), ComponentType.ReadOnly<IndexedT4>(),
            ComponentType.ReadOnly<IndexedT5>(), ComponentType.ReadOnly<IndexedT6>(), ComponentType.ReadOnly<IndexedT7>() };

        internal static EntityQueryDesc[] Describe(int mask, EntityQueryOptions options = EntityQueryOptions.Default, bool reverse = false, bool normalize = false)
        {
            ComponentType[] any = mask == 0 ? Array.Empty<ComponentType>() : Tags.Where((_, i) => (mask & (1 << i)) != 0).ToArray();
            var a = new EntityQueryDesc { All = new[] { ComponentType.ReadWrite<IndexedHealth>(), ComponentType.ReadOnly<IndexedA>(), ComponentType.ReadOnly<IndexedEnabled>() } };
            var b = new EntityQueryDesc { All = new[] { ComponentType.ReadOnly<IndexedB>(), ComponentType.ReadOnly<IndexedEnabled>(), ComponentType.ReadWrite<IndexedHealth>() }, Any = any, Options = options };
            if (normalize) { Array.Reverse(a.All); Array.Reverse(b.All); Array.Reverse(b.Any); }
            return reverse ? new[] { b, a } : new[] { a, b };
        }

        private static Entity Actor(EntityManager em, int id, bool enabled, params ComponentType[] tags)
        {
            var e = em.CreateEntity(new[] { ComponentType.ReadWrite<IndexedHealth>(), ComponentType.ReadWrite<IndexedEnabled>() }.Concat(tags).ToArray());
            em.SetComponentData(e, new IndexedHealth { Id = id });
            em.SetComponentEnabled<IndexedEnabled>(e, enabled);
            return e;
        }

        internal static void Spawn(EntityManager em)
        {
            Actor(em, 0, true, ComponentType.ReadOnly<IndexedA>());
            Actor(em, 1, true, ComponentType.ReadOnly<IndexedA>(), ComponentType.ReadOnly<IndexedB>());
            for (int i = 0; i < 8; i++) Actor(em, i + 2, true, ComponentType.ReadOnly<IndexedB>(), Tags[i]);
            Actor(em, 10, true, ComponentType.ReadOnly<IndexedB>());
            Actor(em, 11, true);
            Actor(em, 12, true, ComponentType.ReadOnly<IndexedB>(), Tags[0], ComponentType.ReadOnly<Disabled>());
            Actor(em, 13, false, ComponentType.ReadOnly<IndexedB>(), Tags[0]);
            Actor(em, 14, true, ComponentType.ReadOnly<IndexedB>(), Tags[0], ComponentType.ReadOnly<Prefab>());
        }

        internal static ulong Want(int mask, EntityQueryOptions options = EntityQueryOptions.Default)
        {
            ulong result = mask == 0 ? (1UL << 11) - 1 : 3UL | ((ulong)mask << 2);
            if (mask == 0 || (mask & 1) != 0)
            {
                if ((options & EntityQueryOptions.IncludeDisabledEntities) != 0) result |= 1UL << 12;
                if ((options & EntityQueryOptions.IgnoreComponentEnabledState) != 0) result |= 1UL << 13;
                if ((options & EntityQueryOptions.IncludePrefab) != 0) result |= 1UL << 14;
            }
            return result;
        }

        internal static Entity[] Verify(EntityManager em, EntityQuery q, ulong expected)
        {
            using var rows = q.ToEntityArray(Allocator.Temp);
            ulong actual = 0;
            foreach (Entity e in rows)
            {
                int id = em.GetComponentData<IndexedHealth>(e).Id;
                Assert.That(id, Is.InRange(0, 14)); Assert.That((actual & (1UL << id)), Is.Zero);
                actual |= 1UL << id;
            }
            Assert.That(actual, Is.EqualTo(expected));
            Assert.That((q.CalculateEntityCount(), rows.Length), Is.EqualTo((BitOperations.PopCount(expected), BitOperations.PopCount(expected))));
            return rows.ToArray();
        }

        internal static EntityQueryDesc[][] Prepare(EntityManager em)
        {
            var descs = new EntityQueryDesc[256][];
            for (int i = 0; i < descs.Length; i++)
            {
                descs[i] = Describe(i);
                var first = em.CreateEntityQuery(descs[i][0]); first.Dispose();
                var second = em.CreateEntityQuery(descs[i][1]); second.Dispose();
            }
            return descs;
        }

        private static unsafe void SameVector(NativeQuery[] actual, NativeQuery[] expected)
        {
            Assert.That(actual.Length, Is.EqualTo(expected.Length));
            for (int i = 0; i < actual.Length; i++)
            {
                Assert.That((actual[i]._query == expected[i]._query && actual[i]._world == expected[i]._world &&
                    actual[i].ChangeVersion == expected[i].ChangeVersion), Is.True);
            }
        }

        [TestCase(0)]
        [TestCase(91)]
        public void Rotated256RootsKeepExactMembershipIdentityAndRegistryArraysAcrossPromotion(int rotation)
        {
            using var world = new World("adaptive_descriptor_owner"); EntityManager em = world.EntityManager;
            Spawn(em); var descs = Prepare(em);
            var owner = world.CreateSystem<IndexedQueryOwner>(); ref SystemState state = ref world.Unmanaged.ResolveSystemStateRef(owner);
            var secondOwner = world.CreateSystem<IndexedQueryOwner>(); ref SystemState other = ref world.Unmanaged.ResolveSystemStateRef(secondOwner);
            var roots = new EntityQuery[256]; var sequences = new Entity[256][]; var arrays = new NativeQuery[256][]; var copies = new NativeQuery[256][];
            var inserted = new List<int>(); var membership = new HashSet<ulong>();
            EntityQuery manager = em.CreateEntityQuery(descs[0]);
            for (int i = 0; i < 256; i++)
            {
                int mask = (i * 73 + rotation) & 255;
                EntityQuery q = state.GetEntityQuery(descs[mask]); roots[mask] = q; sequences[mask] = Verify(em, q, Want(mask));
                Assert.That(membership.Add(Want(mask)), Is.True);
                arrays[mask] = world.GetMultiQuery(q.MultiSlot); copies[mask] = (NativeQuery[])arrays[mask].Clone(); inserted.Add(mask);
                if (i == 7 || i == 8 || i == 15 || i == 63 || i == 255)
                {
                    foreach (int prior in inserted)
                    {
                        EntityQuery again = state.GetEntityQuery(Describe(prior, normalize: true));
                        Assert.That(again.Equals(roots[prior]), Is.True);
                        Assert.That(Verify(em, again, Want(prior)), Is.EqualTo(sequences[prior]));
                        Assert.That(ReferenceEquals(world.GetMultiQuery(again.MultiSlot), arrays[prior]), Is.True);
                        SameVector(arrays[prior], copies[prior]);
                    }
                    Assert.That(world.GetEntry(owner).CompoundQuerySlots?.Count, Is.EqualTo(i + 1));
                }
                if (i < 9)
                {
                    EntityQuery owned = other.GetEntityQuery(descs[mask]);
                    Assert.That(owned.Equals(q), Is.False);
                    Assert.That(owned.Equals(other.GetEntityQuery(Describe(mask, normalize: true))), Is.True);
                }
            }
            Assert.That(membership.Count, Is.EqualTo(256));
            Assert.That(manager.Equals(roots[0]), Is.False); manager.Dispose();
            Assert.That((world.GetEntry(owner).CompoundQuerySlots!.Count, world.GetEntry(owner).CompoundQuerySlots!.Capacity), Is.EqualTo((256, 256)));
            Assert.That(world.GetEntry(secondOwner).CompoundQuerySlots!.Count, Is.EqualTo(9));
            Assert.That(world.GetEntry(owner).CompoundQuerySlots!, Is.EquivalentTo(roots.Select(q => q.MultiSlot)));

            var variants = new[] { EntityQueryOptions.IncludeDisabledEntities, EntityQueryOptions.IgnoreComponentEnabledState,
                EntityQueryOptions.IncludePrefab, EntityQueryOptions.IncludeDisabledEntities | EntityQueryOptions.IgnoreComponentEnabledState | EntityQueryOptions.IncludePrefab };
            var different = new HashSet<int> { roots[1].MultiSlot };
            foreach (var option in variants)
            {
                var q = state.GetEntityQuery(Describe(1, option));
                Assert.That(different.Add(q.MultiSlot), Is.True); Verify(em, q, Want(1, option));
                Assert.That(q.Equals(state.GetEntityQuery(Describe(1, option, normalize: true))), Is.True);
            }
            var reversed = state.GetEntityQuery(Describe(1, reverse: true)); Assert.That(different.Add(reversed.MultiSlot), Is.True); Verify(em, reversed, Want(1));
            var wider = new EntityQueryDesc[17]; for (int i = 0; i < wider.Length; i++) wider[i] = descs[1][i & 1];
            var wide = state.GetEntityQuery(wider); Assert.That(different.Add(wide.MultiSlot), Is.True); Verify(em, wide, Want(1));
            Assert.That(wide.Equals(state.GetEntityQuery(wider)), Is.True);
            Assert.That(world.GetEntry(owner).CompoundQuerySlots!.Count, Is.EqualTo(262));
            foreach (int mask in inserted)
            {
                Assert.That(state.GetEntityQuery(descs[mask]).Equals(roots[mask]), Is.True);
                SameVector(world.GetMultiQuery(roots[mask].MultiSlot), copies[mask]);
            }
            TestContext.Out.WriteLine($"rotation={rotation}, distinct-memberships=256, threshold8/9 retained, owner-count=262, second-owner=9, array-ids-and-row-order-retained");
        }

        [Test]
        public void WarmLargeOwnerRepeatedLookupsHaveNoNewAllocationOrPersistentSlots()
        {
            using var world = new World("adaptive_warm_owner"); Spawn(world.EntityManager); var descs = Prepare(world.EntityManager);
            SystemHandle owner = world.CreateSystem<IndexedQueryOwner>(); ref SystemState state = ref world.Unmanaged.ResolveSystemStateRef(owner);
            var roots = new EntityQuery[256];
            for (int i = 0; i < roots.Length; i++) { int mask = (i * 73 + 91) & 255; roots[mask] = state.GetEntityQuery(descs[mask]); }
            for (int i = 0; i < 1024; i++) _ = state.GetEntityQuery(descs[(i * 73 + 11) & 255]);
            var list = world.GetEntry(owner).CompoundQuerySlots!;
            int count = list.Count, capacity = list.Capacity, matched = 0;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 4096; i++) { int mask = (i * 73 + 5) & 255; if (state.GetEntityQuery(descs[mask]).Equals(roots[mask])) matched++; }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            TestContext.Out.WriteLine($"roots={count}->{list.Count}; capacity={capacity}->{list.Capacity}; int-payload={capacity * sizeof(int)} bytes; matches={matched}; warm-managed={allocated}");
            Assert.That((count, list.Count, capacity, list.Capacity, matched, world._multiQueries!.Count), Is.EqualTo((256, 256, 256, 256, 4096, 256)));
            Assert.That(allocated, Is.Zero);
        }
    }
}
