using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;

namespace UnityCompatTests
{
    public struct GateOptionalFlag : IComponentData, IEnableableComponent { }
    public struct GateSharedValue : ISharedComponentData { public int Team; }
    public struct GateOptionSetup : IComponentData { public int Mode; public bool Reverse, Ignore; }
    public struct GateOptionReport : IComponentData { public int Ran, Count; }

    public struct RequiredOptionSystem : ISystem
    {
        EntityQuery _report;
        public EntityQuery Required, Current;
        int _mode;

        public void OnCreate(ref SystemState state)
        {
            GateOptionSetup setup = state.GetEntityQuery(ComponentType.ReadOnly<GateOptionSetup>()).GetSingleton<GateOptionSetup>();
            _report = state.GetEntityQuery(ComponentType.ReadWrite<GateOptionReport>());
            _mode = setup.Mode;
            if (_mode == 0)
            {
                Required = state.GetEntityQuery(ComponentType.ReadOnly<GateHitPoints>(), ComponentType.ReadOnly<GateSharedValue>());
                Required.SetSharedComponentFilter(new GateSharedValue { Team = 1 });
            }
            else if (_mode == 1 || _mode == 2)
            {
                Required = state.GetEntityQuery(ComponentType.ReadOnly<GateHitPoints>());
            }
            else if (_mode == 3)
            {
                var first = new EntityQueryDesc { All = new[] { ComponentType.ReadOnly<GateHitPoints>(),
                    ComponentType.ReadOnly<GateFirst>(), ComponentType.ReadOnly<GateOptionalFlag>() } };
                var second = new EntityQueryDesc { All = new[] { ComponentType.ReadOnly<GateHitPoints>(),
                    ComponentType.ReadOnly<GateSecond>(), ComponentType.ReadOnly<GateOptionalFlag>() },
                    Options = EntityQueryOptions.IgnoreComponentEnabledState | EntityQueryOptions.IncludeDisabledEntities | EntityQueryOptions.IncludePrefab };
                Required = setup.Reverse ? state.GetEntityQuery(second, first) : state.GetEntityQuery(first, second);
            }
            else
            {
                Required = state.GetEntityQuery(new EntityQueryDesc
                {
                    All = new[] { ComponentType.ReadOnly<GateHitPoints>(), ComponentType.ReadOnly<GateOptionalFlag>() },
                    Options = setup.Ignore ? EntityQueryOptions.IgnoreComponentEnabledState : EntityQueryOptions.Default
                });
            }

            state.RequireForUpdate(Required);
            Current = Required;
            if (_mode == 0)
                Current.SetSharedComponentFilter(new GateSharedValue { Team = 2 });
            else if (_mode == 1)
                Current.SetChangedVersionFilter(ComponentType.ReadOnly<GateHitPoints>());
            else if (_mode == 2)
                Current.SetOrderVersionFilter();
        }

        public void OnUpdate(ref SystemState state)
        {
            GateOptionReport report = _report.GetSingleton<GateOptionReport>();
            report.Ran++;
            report.Count = Current.CalculateEntityCount();
            _report.SetSingleton(report);
            if (_mode == 0)
                Current.ResetFilter();
        }
    }

    public class RequiredQueryFilterTests
    {
        private static (SystemHandle Handle, Entity Report) Start(World world, GateOptionSetup setup)
        {
            world.EntityManager.CreateSingleton(setup);
            Entity report = world.EntityManager.CreateSingleton(new GateOptionReport());
            SystemHandle handle = world.GetOrCreateSystem<RequiredOptionSystem>();
            world.GetOrCreateSystemManaged<SimulationSystemGroup>().AddSystemToUpdateList(handle);
            return (handle, report);
        }

        private static GateOptionReport Step(World world, SystemHandle handle, Entity report, bool wantRun)
        {
            GateOptionReport prior = world.EntityManager.GetComponentData<GateOptionReport>(report);
            bool gate = world.Unmanaged.ResolveSystemStateRef(handle).ShouldRunSystem();
            world.Update();
            GateOptionReport after = world.EntityManager.GetComponentData<GateOptionReport>(report);
            TestContext.Out.WriteLine($"gate={gate}/{wantRun} runs={after.Ran - prior.Ran} current-count={after.Count}");
            Assert.That(gate, Is.EqualTo(wantRun));
            Assert.That(after.Ran - prior.Ran, Is.EqualTo(wantRun ? 1 : 0));
            return after;
        }

        [Test]
        public void SingleRequiredSharedFilterSurvivesLocalHandleChanges()
        {
            using var world = new World("required_shared_filter");
            EntityManager em = world.EntityManager;
            Entity e = em.CreateEntity(ComponentType.ReadWrite<GateHitPoints>());
            em.AddSharedComponent(e, new GateSharedValue { Team = 2 });
            var (handle, report) = Start(world, new GateOptionSetup { Mode = 0 });
            ref var system = ref world.Unmanaged.GetUnsafeSystemRef<RequiredOptionSystem>(handle);
            Assert.That(system.Required.IsEmpty, Is.True);
            Assert.That(system.Current.CalculateEntityCount(), Is.EqualTo(1));
            Step(world, handle, report, false);
            em.SetSharedComponent(e, new GateSharedValue { Team = 1 });
            Assert.That(system.Required.CalculateEntityCount(), Is.EqualTo(1));
            Assert.That(system.Current.IsEmpty, Is.True);
            Assert.That(Step(world, handle, report, true).Count, Is.Zero);
            Assert.That(system.Current.CalculateEntityCount(), Is.EqualTo(1));
            em.SetSharedComponent(e, new GateSharedValue { Team = 2 });
            Assert.That(system.Current.CalculateEntityCount(), Is.EqualTo(1));
            Step(world, handle, report, false);
            em.SetSharedComponent(e, new GateSharedValue { Team = 1 });
            Assert.That(Step(world, handle, report, true).Count, Is.EqualTo(1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ChangingLocalVersionFilterDoesNotAlterRegisteredSingleRequirement(bool order)
        {
            using var world = new World("required_version_filter");
            EntityManager em = world.EntityManager;
            Entity e = em.CreateEntity(ComponentType.ReadWrite<GateHitPoints>());
            var (handle, report) = Start(world, new GateOptionSetup { Mode = order ? 2 : 1 });
            Assert.That(Step(world, handle, report, true).Count, Is.EqualTo(1));
            Step(world, handle, report, true);
            Assert.That(Step(world, handle, report, true).Count, Is.Zero);
            if (order)
                em.AddComponent<GateFirst>(e);
            else
                em.SetComponentData(e, new GateHitPoints { Value = 99 });
            Assert.That(Step(world, handle, report, true).Count, Is.EqualTo(1));
            em.DestroyEntity(e);
            Step(world, handle, report, false);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SingleRequiredEnableableRespectsExistingOptions(bool ignore)
        {
            using var world = new World("required_enableable");
            EntityManager em = world.EntityManager;
            Entity e = em.CreateEntity(ComponentType.ReadWrite<GateHitPoints>(), ComponentType.ReadWrite<GateOptionalFlag>());
            em.SetComponentEnabled<GateOptionalFlag>(e, false);
            var (handle, report) = Start(world, new GateOptionSetup { Mode = 4, Ignore = ignore });
            Step(world, handle, report, ignore);
            em.SetComponentEnabled<GateOptionalFlag>(e, true);
            Assert.That(Step(world, handle, report, true).Count, Is.EqualTo(1));
            em.SetComponentEnabled<GateOptionalFlag>(e, false);
            Step(world, handle, report, ignore);
            em.DestroyEntity(e);
            Step(world, handle, report, false);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CompoundRequiredEnableableUsesEachClausesOwnOptions(bool reverse)
        {
            using var world = new World("required_compound_enableable");
            EntityManager em = world.EntityManager;
            Entity a = em.CreateEntity(ComponentType.ReadWrite<GateHitPoints>(),
                ComponentType.ReadWrite<GateFirst>(), ComponentType.ReadWrite<GateOptionalFlag>());
            Entity b = em.CreateEntity(ComponentType.ReadWrite<GateHitPoints>(),
                ComponentType.ReadWrite<GateSecond>(), ComponentType.ReadWrite<GateOptionalFlag>(), ComponentType.ReadWrite<Disabled>());
            em.SetComponentEnabled<GateOptionalFlag>(a, false);
            em.SetComponentEnabled<GateOptionalFlag>(b, false);
            var (handle, report) = Start(world, new GateOptionSetup { Mode = 3, Reverse = reverse });
            ref var system = ref world.Unmanaged.GetUnsafeSystemRef<RequiredOptionSystem>(handle);
            Assert.That(system.Required.CalculateEntityCount(), Is.EqualTo(1));
            Assert.That(Step(world, handle, report, true).Count, Is.EqualTo(1));
            em.SetComponentEnabled<GateOptionalFlag>(a, true);
            Assert.That(Step(world, handle, report, true).Count, Is.EqualTo(2));
            em.RemoveComponent<GateSecond>(b);
            Assert.That(Step(world, handle, report, true).Count, Is.EqualTo(1));
            em.SetComponentEnabled<GateOptionalFlag>(a, false);
            Assert.That(system.Required.IsEmpty, Is.True);
            Step(world, handle, report, false);
            em.AddComponent<GateSecond>(b);
            em.AddComponent<Prefab>(b);
            Assert.That(system.Required.CalculateEntityCount(), Is.EqualTo(1));
            Assert.That(Step(world, handle, report, true).Count, Is.EqualTo(1));
            em.SetComponentEnabled<GateOptionalFlag>(a, true);
            em.AddComponent<Disabled>(a);
            Assert.That(Step(world, handle, report, true).Count, Is.EqualTo(1));
        }
    }
}

