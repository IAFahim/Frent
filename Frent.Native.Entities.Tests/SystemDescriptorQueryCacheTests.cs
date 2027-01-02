using System;
using System.Linq;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;

namespace UnityCompatTests
{
    public struct DescCacheHealth : IComponentData { public int Value; }
    public struct DescCacheA : IComponentData { }
    public struct DescCacheB : IComponentData { }
    public struct DescCacheEnabled : IComponentData, IEnableableComponent { }

    public struct DescCacheSystem : ISystem
    {
        public EntityQuery Root;
        public int Runs, Reuses, Rows;
        public static int Destroyed, DestroyReuse;

        public void OnCreate(ref SystemState state)
            => Root = state.GetEntityQuery(SystemDescriptorQueryCacheTests.Descriptions());
        public void OnUpdate(ref SystemState state)
        {
            var q = state.GetEntityQuery(SystemDescriptorQueryCacheTests.Descriptions());
            Runs++; Rows += q.CalculateEntityCount();
            if (Root.Equals(q)) Reuses++;
        }
        public void OnDestroy(ref SystemState state)
        {
            Destroyed++;
            if (Root.Equals(state.GetEntityQuery(SystemDescriptorQueryCacheTests.Descriptions()))) DestroyReuse++;
        }
    }

    [NonParallelizable]
    public class SystemDescriptorQueryCacheTests
    {
        internal static EntityQueryDesc[] Descriptions(bool reverse = false, bool reorderTypes = false)
        {
            var a = new EntityQueryDesc { All = new[] { ComponentType.ReadOnly<DescCacheA>(),
                ComponentType.ReadWrite<DescCacheHealth>(), ComponentType.ReadOnly<DescCacheEnabled>() } };
            var b = new EntityQueryDesc { All = new[] { ComponentType.ReadOnly<DescCacheEnabled>(),
                ComponentType.ReadOnly<DescCacheB>(), ComponentType.ReadWrite<DescCacheHealth>() } };
            if (reorderTypes) { Array.Reverse(a.All); Array.Reverse(b.All); }
            return reverse ? new[] { b, a } : new[] { a, b };
        }

        private static Entity[] Spawn(EntityManager em)
        {
            Entity Create(bool enabled, params ComponentType[] tags)
            {
                var e = em.CreateEntity(new[] { ComponentType.ReadWrite<DescCacheHealth>(), ComponentType.ReadWrite<DescCacheEnabled>() }
                    .Concat(tags).ToArray());
                em.SetComponentEnabled<DescCacheEnabled>(e, enabled);
                return e;
            }
            return new[] { Create(true, ComponentType.ReadOnly<DescCacheA>()),
                Create(true, ComponentType.ReadOnly<DescCacheB>()),
                Create(true, ComponentType.ReadOnly<DescCacheA>(), ComponentType.ReadOnly<DescCacheB>()),
                Create(true), Create(true, ComponentType.ReadOnly<DescCacheA>(), ComponentType.ReadOnly<Disabled>()),
                Create(false, ComponentType.ReadOnly<DescCacheB>()) };
        }

        private static void Members(EntityQuery q, params Entity[] wanted)
        {
            Assert.That(q.CalculateEntityCount(), Is.EqualTo(wanted.Length));
            using var rows = q.ToEntityArray(Allocator.Temp);
            Assert.That(rows.ToArray(), Is.EquivalentTo(wanted));
        }

        [Test]
        public void DescriptorQueriesReuseOnlyTheirActualSystemOwnerIncludingDestroy()
        {
            DescCacheSystem.Destroyed = DescCacheSystem.DestroyReuse = 0;
            long bytes = Frent.Native.NativeAllocator.DefaultLiveBytes, blocks = Frent.Native.NativeAllocator.DefaultLiveBlocks;
            using var world = new World("descriptor_state_cache");
            Entity[] actors = Spawn(world.EntityManager);
            var h1 = world.CreateSystem<DescCacheSystem>();
            var h2 = world.CreateSystem<DescCacheSystem>();
            var group = world.GetOrCreateSystemManaged<SimulationSystemGroup>();
            group.AddSystemToUpdateList(h1); group.AddSystemToUpdateList(h2);
            Assert.That(world.Unmanaged.GetUnsafeSystemRef<DescCacheSystem>(h1).Root.Equals(
                world.Unmanaged.GetUnsafeSystemRef<DescCacheSystem>(h2).Root), Is.False);
            for (int i = 0; i < 32; i++) world.Update();
            world.EntityManager.SetComponentEnabled<DescCacheEnabled>(actors[0], false);
            for (int i = 0; i < 32; i++) world.Update();
            var a = world.Unmanaged.GetUnsafeSystemRef<DescCacheSystem>(h1);
            var b = world.Unmanaged.GetUnsafeSystemRef<DescCacheSystem>(h2);
            Assert.That((a.Runs, a.Rows, b.Runs, b.Rows), Is.EqualTo((64, 160, 64, 160)));
            Members(a.Root, actors[1], actors[2]); Members(b.Root, actors[1], actors[2]);
            int before = world._multiQueries?.Count ?? 0;
            world.Dispose(); // OnDestroy calls the same public state lookup before owner destruction
            int after = world._multiQueries?.Count ?? 0;
            Assert.That(Frent.Native.NativeAllocator.DefaultLiveBytes, Is.EqualTo(bytes));
            Assert.That(Frent.Native.NativeAllocator.DefaultLiveBlocks, Is.EqualTo(blocks));
            Assert.That(DescCacheSystem.Destroyed, Is.EqualTo(2));
            TestContext.Out.WriteLine($"roots={before}->{after}; reuses={a.Reuses + b.Reuses}; destroy={DescCacheSystem.DestroyReuse}");
            Assert.That((a.Reuses, b.Reuses, DescCacheSystem.DestroyReuse), Is.EqualTo((64, 64, 2)));
            Assert.That((before, after), Is.EqualTo((2, 2)));
        }

        [Test]
        public void OrderedCanonicalDescriptorsFlagsAndLengthKeepIndependentManagerIdentity()
        {
            using var world = new World("ordered_descriptor_cache");
            EntityManager em = world.EntityManager; Entity[] actors = Spawn(em);
            var owner = world.CreateSystem<DescCacheSystem>();
            ref SystemState state = ref world.Unmanaged.ResolveSystemStateRef(owner);
            EntityQuery root = state.GetEntityQuery(Descriptions());
            Assert.That(root.Equals(state.GetEntityQuery(Descriptions(reorderTypes: true))), Is.True);
            Members(root, actors[0], actors[1], actors[2]);
            EntityQuery reversed = state.GetEntityQuery(Descriptions(reverse: true));
            Assert.That(root.Equals(reversed), Is.False);
            Assert.That(reversed.Equals(state.GetEntityQuery(Descriptions(reverse: true, reorderTypes: true))), Is.True);
            Members(reversed, actors[0], actors[1], actors[2]);

            var options = Descriptions();
            options[0].Options = EntityQueryOptions.IncludeDisabledEntities;
            options[1].Options = EntityQueryOptions.IgnoreComponentEnabledState;
            EntityQuery variant = state.GetEntityQuery(options);
            Assert.That(variant.Equals(root), Is.False);
            Members(variant, actors[0], actors[1], actors[2], actors[4], actors[5]);
            options[0].Options = options[1].Options = EntityQueryOptions.Default;
            Assert.That(state.GetEntityQuery(options).Equals(root), Is.True);
            Members(variant, actors[0], actors[1], actors[2], actors[4], actors[5]);

            EntityQuery m1 = em.CreateEntityQuery(Descriptions()), m2 = em.CreateEntityQuery(Descriptions());
            Assert.That(m1.Equals(m2) || m1.Equals(root) || m2.Equals(root), Is.False);
            Members(m1, actors[0], actors[1], actors[2]); m1.Dispose(); m2.Dispose();
            var wide = new EntityQueryDesc[17]; var pair = Descriptions();
            for (int i = 0; i < wide.Length; i++) wide[i] = pair[i & 1];
            EntityQuery many = state.GetEntityQuery(wide);
            Assert.That(many.Equals(state.GetEntityQuery(wide)), Is.True);
            Assert.That(many.Equals(root), Is.False); Members(many, actors[0], actors[1], actors[2]);
            Assert.That(world._multiQueries?.Count, Is.EqualTo(6));
        }

        [Test]
        public void WarmPrebuiltDescriptorLookupsAllocateNoManagedBytesOrRoots()
        {
            using var world = new World("warm_descriptor_cache"); _ = Spawn(world.EntityManager);
            var owner = world.CreateSystem<DescCacheSystem>(); ref SystemState state = ref world.Unmanaged.ResolveSystemStateRef(owner);
            EntityQueryDesc[] desc = Descriptions(); EntityQuery first = state.GetEntityQuery(desc);
            for (int i = 0; i < 256; i++) _ = state.GetEntityQuery(desc);
            int before = world._multiQueries?.Count ?? 0;
            int reused = 0; long bytes = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 256; i++) if (state.GetEntityQuery(desc).Equals(first)) reused++;
            long allocated = GC.GetAllocatedBytesForCurrentThread() - bytes;
            int after = world._multiQueries?.Count ?? 0;
            TestContext.Out.WriteLine($"roots={before}->{after}; equality={reused}; warmManaged={allocated}");
            Assert.That((before, after, reused), Is.EqualTo((1, 1, 256)));
            Assert.That(allocated, Is.Zero);
        }

        [Test]
        public void WorldOwnershipAndOrdinarySingleAndEmptyDescriptorRoutesAreUnchanged()
        {
            using var world = new World("descriptor_first_world"); using var other = new World("descriptor_second_world");
            _ = Spawn(world.EntityManager); _ = Spawn(other.EntityManager);
            var a = world.CreateSystem<DescCacheSystem>(); var b = other.CreateSystem<DescCacheSystem>();
            Assert.That(world.Unmanaged.GetUnsafeSystemRef<DescCacheSystem>(a).Root.Equals(
                other.Unmanaged.GetUnsafeSystemRef<DescCacheSystem>(b).Root), Is.False);
            ref SystemState state = ref world.Unmanaged.ResolveSystemStateRef(a);
            EntityQueryDesc one = Descriptions()[0];
            EntityQuery first = state.GetEntityQuery(new[] { one });
            Assert.That(first.Equals(state.GetEntityQuery(one)), Is.True);
            var copy = first; copy.SetChangedVersionFilter(ComponentType.ReadOnly<DescCacheHealth>());
            Assert.That(copy.Equals(first), Is.False);
            Assert.That(first.Equals(state.GetEntityQuery(new[] { one })), Is.True);
            Assert.That(state.GetEntityQuery(Array.Empty<EntityQueryDesc>()).Equals(state.GetEntityQuery(Array.Empty<ComponentType>())), Is.True);
            Assert.That((world._multiQueries?.Count, other._multiQueries?.Count), Is.EqualTo((1, 1)));
        }
    }
}
