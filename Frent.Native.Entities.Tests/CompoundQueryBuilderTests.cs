using System;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;

namespace UnityCompatTests
{
    public struct UnionHealth : IComponentData { public int Value; }
    public struct UnionMelee : IComponentData { }
    public struct UnionRanged : IComponentData { }
    public struct UnionActive : IComponentData, IEnableableComponent { }

    public struct UnionForwardSystem : ISystem
    {
        private EntityQuery _query;

        public void OnCreate(ref SystemState state)
            => _query = CompoundQueryBuilderTests.StateQuery(ref state, false);

        public void OnUpdate(ref SystemState state)
            => CompoundQueryBuilderTests.Damage(state.EntityManager, _query);

        public void OnDestroy(ref SystemState state) => _query.Dispose();
    }

    public struct UnionReverseSystem : ISystem
    {
        private EntityQuery _query;

        public void OnCreate(ref SystemState state)
            => _query = CompoundQueryBuilderTests.StateQuery(ref state, true);

        public void OnUpdate(ref SystemState state)
            => CompoundQueryBuilderTests.Damage(state.EntityManager, _query);

        public void OnDestroy(ref SystemState state) => _query.Dispose();
    }

    public struct UnionSmallQueriesSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            var builder = new EntityQueryBuilder(Allocator.Temp);
            using var empty = state.GetEntityQuery(builder);
            builder.WithAll<UnionHealth, UnionMelee, UnionActive>();
            using var single = state.GetEntityQuery(builder);
            builder = builder.AddAdditionalQuery().WithAll<UnionHealth, UnionMelee, UnionActive>();
            using var duplicate = state.GetEntityQuery(builder);
            builder = builder.Reset().WithAll<UnionHealth, UnionRanged, UnionActive>();
            using var reset = state.GetEntityQuery(builder);
            builder.Dispose();

            CompoundQueryBuilderTests.AssertSmallQueries(state.EntityManager, empty, single, duplicate, reset);
        }
    }

    public class CompoundQueryBuilderTests
    {
        private static EntityQueryBuilder Melee(EntityQueryBuilder builder)
            => builder.WithAll<UnionHealth, UnionMelee, UnionActive>()
                .WithOptions(EntityQueryOptions.IncludeDisabledEntities);

        private static EntityQueryBuilder Ranged(EntityQueryBuilder builder)
            => builder.WithAll<UnionHealth, UnionRanged, UnionActive>()
                .WithOptions(EntityQueryOptions.IncludePrefab | EntityQueryOptions.IgnoreComponentEnabledState);

        private static EntityQueryBuilder Union(bool reverse)
        {
            var builder = new EntityQueryBuilder(Allocator.Temp);
            return reverse
                ? Melee(Ranged(builder).AddAdditionalQuery())
                : Ranged(Melee(builder).AddAdditionalQuery());
        }

        internal static EntityQuery StateQuery(ref SystemState state, bool reverse)
        {
            var builder = Union(reverse);
            var query = state.GetEntityQuery(builder);
            builder.Reset().WithAll<UnionHealth>();
            builder.Dispose();
            return query;
        }

        internal static void Damage(EntityManager manager, EntityQuery query)
        {
            using var rows = query.ToEntityArray(Allocator.Temp);
            foreach (Entity entity in rows)
            {
                UnionHealth health = manager.GetComponentData<UnionHealth>(entity);
                health.Value--;
                manager.SetComponentData(entity, health);
            }
        }

        private static Entity Actor(EntityManager manager, int value, bool enabled, params ComponentType[] tags)
        {
            var types = new ComponentType[tags.Length + 2];
            types[0] = ComponentType.ReadWrite<UnionHealth>();
            types[1] = ComponentType.ReadWrite<UnionActive>();
            Array.Copy(tags, 0, types, 2, tags.Length);
            Entity entity = manager.CreateEntity(types);
            manager.SetComponentData(entity, new UnionHealth { Value = value });
            manager.SetComponentEnabled<UnionActive>(entity, enabled);
            return entity;
        }

        private static Entity[] Actors(EntityManager manager)
        {
            var melee = ComponentType.ReadWrite<UnionMelee>();
            var ranged = ComponentType.ReadWrite<UnionRanged>();
            var disabled = ComponentType.ReadWrite<Disabled>();
            var prefab = ComponentType.ReadWrite<Prefab>();
            return new[]
            {
                Actor(manager, 100, true, melee),
                Actor(manager, 200, true, ranged),
                Actor(manager, 300, true, melee, ranged),
                Actor(manager, 400, true),
                Actor(manager, 500, true, melee, disabled),
                Actor(manager, 600, true, ranged, prefab),
                Actor(manager, 700, true, melee, prefab),
                Actor(manager, 800, true, ranged, disabled),
                Actor(manager, 900, false, melee),
                Actor(manager, 1000, false, ranged),
                Actor(manager, 1100, false, melee, ranged)
            };
        }

        private static Entity[] Expected(Entity[] actors)
            => new[] { actors[0], actors[1], actors[2], actors[4], actors[5], actors[9], actors[10] };

        private static void AssertRows(EntityQuery query, Entity[] expected)
        {
            Assert.That(query.CalculateEntityCount(), Is.EqualTo(expected.Length));
            using var rows = query.ToEntityArray(Allocator.Temp);
            Assert.That(rows.ToArray(), Is.EquivalentTo(expected));
        }

        private static void AssertDamage(EntityManager manager, Entity[] actors, Entity[] expected, int times)
        {
            var selected = new HashSet<Entity>(expected);
            for (int i = 0; i < actors.Length; i++)
                Assert.That(manager.GetComponentData<UnionHealth>(actors[i]).Value,
                    Is.EqualTo((i + 1) * 100 - (selected.Contains(actors[i]) ? times : 0)), $"actor {i}");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ManagerBuilderUsesEveryClauseWithoutConsumingBuilder(bool reverse)
        {
            using var world = new World("manager-builder");
            var manager = world.EntityManager;
            Entity[] actors = Actors(manager);
            Entity[] expected = Expected(actors);

            var builder = Union(reverse);
            using var control = builder.Build(manager);
            var melee = new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<UnionHealth>(), ComponentType.ReadOnly<UnionMelee>(), ComponentType.ReadOnly<UnionActive>() },
                Options = EntityQueryOptions.IncludeDisabledEntities
            };
            var ranged = new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<UnionHealth>(), ComponentType.ReadOnly<UnionRanged>(), ComponentType.ReadOnly<UnionActive>() },
                Options = EntityQueryOptions.IncludePrefab | EntityQueryOptions.IgnoreComponentEnabledState
            };
            using var descriptors = reverse
                ? manager.CreateEntityQuery(ranged, melee)
                : manager.CreateEntityQuery(melee, ranged);
            using var first = manager.CreateEntityQuery(builder);
            using var second = manager.CreateEntityQuery(builder);
            builder.Reset().WithAll<UnionHealth>();
            builder.Dispose();

            AssertRows(control, expected);
            AssertRows(descriptors, expected);
            AssertRows(first, expected);
            AssertRows(second, expected);
            Damage(manager, first);
            AssertDamage(manager, actors, expected, 1);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void StateBuilderAppliesEveryClauseExactlyOnceAfterBuilderDisposal(bool reverse)
        {
            using var world = new World("state-builder");
            var manager = world.EntityManager;
            Entity[] actors = Actors(manager);
            Entity[] expected = Expected(actors);
            var handle = reverse
                ? world.GetOrCreateSystem<UnionReverseSystem>()
                : world.GetOrCreateSystem<UnionForwardSystem>();

            handle.Update(world.Unmanaged);
            AssertDamage(manager, actors, expected, 1);
            handle.Update(world.Unmanaged);
            AssertDamage(manager, actors, expected, 2);

            manager.AddComponent<UnionMelee>(actors[3]);
            manager.RemoveComponent<UnionMelee>(actors[0]);
            handle.Update(world.Unmanaged);
            var selected = new HashSet<Entity>(expected) { actors[3] };
            selected.Remove(actors[0]);
            for (int i = 0; i < actors.Length; i++)
            {
                int prior = Array.IndexOf(expected, actors[i]) >= 0 ? 2 : 0;
                int extra = selected.Contains(actors[i]) ? 1 : 0;
                Assert.That(manager.GetComponentData<UnionHealth>(actors[i]).Value,
                    Is.EqualTo((i + 1) * 100 - prior - extra), $"actor {i} after structural edit");
            }
        }

        internal static void AssertSmallQueries(EntityManager manager, EntityQuery empty, EntityQuery single,
            EntityQuery duplicate, EntityQuery reset)
        {
            using var expectedEmpty = manager.CreateEntityQuery(Array.Empty<ComponentType>());
            using var expectedSingle = manager.CreateEntityQuery(ComponentType.ReadOnly<UnionHealth>(),
                ComponentType.ReadOnly<UnionMelee>(), ComponentType.ReadOnly<UnionActive>());
            using var expectedReset = manager.CreateEntityQuery(ComponentType.ReadOnly<UnionHealth>(),
                ComponentType.ReadOnly<UnionRanged>(), ComponentType.ReadOnly<UnionActive>());
            using var emptyRows = expectedEmpty.ToEntityArray(Allocator.Temp);
            using var singleRows = expectedSingle.ToEntityArray(Allocator.Temp);
            using var resetRows = expectedReset.ToEntityArray(Allocator.Temp);
            Assert.That(singleRows.Length, Is.EqualTo(2));
            Assert.That(resetRows.Length, Is.EqualTo(2));
            AssertRows(empty, emptyRows.ToArray());
            AssertRows(single, singleRows.ToArray());
            AssertRows(duplicate, singleRows.ToArray());
            AssertRows(reset, resetRows.ToArray());
        }

        [Test]
        public void ManagerBuilderEmptySingleDuplicateAndResetRetainSemantics()
        {
            using var world = new World("small-manager-builder");
            var manager = world.EntityManager;
            Actors(manager);
            var builder = new EntityQueryBuilder(Allocator.Temp);
            using var empty = manager.CreateEntityQuery(builder);
            builder.WithAll<UnionHealth, UnionMelee, UnionActive>();
            using var single = manager.CreateEntityQuery(builder);
            builder = builder.AddAdditionalQuery().WithAll<UnionHealth, UnionMelee, UnionActive>();
            using var duplicate = manager.CreateEntityQuery(builder);
            builder = builder.Reset().WithAll<UnionHealth, UnionRanged, UnionActive>();
            using var reset = manager.CreateEntityQuery(builder);
            builder.Dispose();

            AssertSmallQueries(manager, empty, single, duplicate, reset);
        }

        [Test]
        public void StateBuilderEmptySingleDuplicateAndResetRetainSemantics()
        {
            using var world = new World("small-state-builder");
            Actors(world.EntityManager);
            world.GetOrCreateSystem<UnionSmallQueriesSystem>();
        }
    }
}
