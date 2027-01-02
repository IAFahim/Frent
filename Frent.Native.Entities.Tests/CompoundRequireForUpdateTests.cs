using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;

namespace UnityCompatTests
{
    public struct GateHitPoints : IComponentData { public int Value; }
    public struct GateFirst : IComponentData { }
    public struct GateSecond : IComponentData { }
    public struct GateReady : IComponentData { }
    public struct GateBackup : IComponentData { }
    public struct GateEnabled : IComponentData { }
    public struct GateSetup : IComponentData { public bool Reverse, Descriptors, Grow, Single; }
    public struct GateReport : IComponentData { public int Started, Ran, Stopped; }

    public struct CompoundRequirementSystem : ISystem, ISystemStartStop
    {
        EntityQuery _actors;
        EntityQuery _report;

        internal static EntityQuery Actors(ref SystemState state, GateSetup setup)
        {
            if (setup.Single)
                return setup.Reverse ? state.GetEntityQuery(ComponentType.ReadOnly<GateHitPoints>(), ComponentType.ReadOnly<GateSecond>())
                    : state.GetEntityQuery(ComponentType.ReadOnly<GateHitPoints>(), ComponentType.ReadOnly<GateFirst>());
            if (setup.Descriptors)
            {
                var a = new EntityQueryDesc { All = new[] { ComponentType.ReadOnly<GateHitPoints>(), ComponentType.ReadOnly<GateFirst>() } };
                var b = new EntityQueryDesc { All = new[] { ComponentType.ReadOnly<GateHitPoints>(), ComponentType.ReadOnly<GateSecond>() } };
                return setup.Reverse ? state.GetEntityQuery(b, a) : state.GetEntityQuery(a, b);
            }
            using var builder = new EntityQueryBuilder(Allocator.Temp);
            return setup.Reverse
                ? builder.WithAll<GateHitPoints, GateSecond>().AddAdditionalQuery().WithAll<GateHitPoints, GateFirst>().Build(ref state)
                : builder.WithAll<GateHitPoints, GateFirst>().AddAdditionalQuery().WithAll<GateHitPoints, GateSecond>().Build(ref state);
        }

        public void OnCreate(ref SystemState state)
        {
            GateSetup setup = state.GetEntityQuery(ComponentType.ReadOnly<GateSetup>()).GetSingleton<GateSetup>();
            _report = state.GetEntityQuery(ComponentType.ReadWrite<GateReport>());
            _actors = Actors(ref state, setup);
            state.RequireForUpdate(_actors);
            if (setup.Grow)
            {
                using var readiness = new EntityQueryBuilder(Allocator.Temp).WithAll<GateReady>()
                    .AddAdditionalQuery().WithAll<GateBackup>().Build(ref state);
                state.RequireForUpdate(readiness);
                state.RequireForUpdate<GateEnabled>();
                state.RequireForUpdate<GateEnabled>();
                state.RequireForUpdate<GateEnabled>();
            }
        }

        public void OnStartRunning(ref SystemState state)
        {
            GateReport report = _report.GetSingleton<GateReport>();
            report.Started++;
            _report.SetSingleton(report);
        }

        public void OnUpdate(ref SystemState state)
        {
            GateReport report = _report.GetSingleton<GateReport>();
            report.Ran++;
            _report.SetSingleton(report);
            using var actors = _actors.ToEntityArray(Allocator.Temp);
            EntityManager em = state.EntityManager;
            foreach (Entity actor in actors)
            {
                GateHitPoints hp = em.GetComponentData<GateHitPoints>(actor);
                hp.Value--;
                em.SetComponentData(actor, hp);
            }
        }

        public void OnStopRunning(ref SystemState state)
        {
            GateReport report = _report.GetSingleton<GateReport>();
            report.Stopped++;
            _report.SetSingleton(report);
        }
    }

    public class CompoundRequireForUpdateTests
    {
        private static void Set<T>(EntityManager em, Entity e, bool want) where T : unmanaged, IComponentData
        {
            bool has = em.HasComponent<T>(e);
            if (want && !has) em.AddComponent<T>(e);
            if (!want && has) em.RemoveComponent<T>(e);
        }

        [TestCase(false, false, false, false)]
        [TestCase(true, false, false, false)]
        [TestCase(false, true, false, false)]
        [TestCase(true, true, false, false)]
        [TestCase(false, false, true, false)]
        [TestCase(true, false, true, false)]
        [TestCase(false, true, true, false)]
        [TestCase(true, true, true, false)]
        [TestCase(false, false, false, true)]
        [TestCase(true, true, true, true)]
        public void RequiredQueryMatchesUnionAndKeepsIndependentRequirementsAndLifecycle(
            bool reverse, bool descriptors, bool grow, bool single)
        {
            using var world = new World("compound_require_for_update");
            EntityManager em = world.EntityManager;
            var setup = new GateSetup { Reverse = reverse, Descriptors = descriptors, Grow = grow, Single = single };
            em.CreateSingleton(setup);
            Entity reportEntity = em.CreateSingleton(new GateReport());
            var actors = new Entity[4];
            for (int i = 0; i < actors.Length; i++)
            {
                actors[i] = em.CreateEntity(ComponentType.ReadWrite<GateHitPoints>());
                em.SetComponentData(actors[i], new GateHitPoints { Value = 100 * (i + 1) });
            }
            Entity readiness = em.CreateEntity();
            Entity enabled = em.CreateEntity();
            SystemHandle handle = world.GetOrCreateSystem<CompoundRequirementSystem>();
            world.GetOrCreateSystemManaged<SimulationSystemGroup>().AddSystemToUpdateList(handle);
            using var control = CompoundRequirementSystem.Actors(ref world.Unmanaged.ResolveSystemStateRef(handle), setup);
            var errors = new List<string>();
            bool wasRunning = false;

            void Step(string label, bool first, bool second, bool both, int ready = 1, bool gate = true, bool runEnabled = true)
            {
                Set<GateFirst>(em, actors[0], reverse ? false : first);
                Set<GateSecond>(em, actors[0], reverse ? first : false);
                Set<GateFirst>(em, actors[1], reverse ? second : false);
                Set<GateSecond>(em, actors[1], reverse ? false : second);
                Set<GateFirst>(em, actors[2], both);
                Set<GateSecond>(em, actors[2], both);
                Set<GateReady>(em, readiness, ready == 1);
                Set<GateBackup>(em, readiness, ready == 2);
                Set<GateEnabled>(em, enabled, gate);
                world.Unmanaged.ResolveSystemStateRef(handle).Enabled = runEnabled;
                bool[] selected = { first, !single && second, both, false };
                using var matching = control.ToEntityArray(Allocator.Temp);
                Entity[] expected = actors.Where((_, i) => selected[i]).ToArray();
                Assert.That(matching.Length == control.CalculateEntityCount(), Is.True, label + " count");
                Assert.That(matching.ToArray(), Is.EquivalentTo(expected), label + " membership");
                Assert.That(control.IsEmpty, Is.EqualTo(expected.Length == 0), label + " emptiness");

                bool wantRun = expected.Length != 0 && runEnabled && (!grow || ready != 0 && gate);
                bool should = world.Unmanaged.ResolveSystemStateRef(handle).ShouldRunSystem();
                int[] before = actors.Select(e => em.GetComponentData<GateHitPoints>(e).Value).ToArray();
                GateReport prior = em.GetComponentData<GateReport>(reportEntity);
                world.Update();
                int[] after = actors.Select(e => em.GetComponentData<GateHitPoints>(e).Value).ToArray();
                GateReport next = em.GetComponentData<GateReport>(reportEntity);
                int[] got = before.Zip(after, (a, b) => a - b).ToArray();
                int[] want = selected.Select(x => x && wantRun ? 1 : 0).ToArray();
                int start = next.Started - prior.Started;
                int run = next.Ran - prior.Ran;
                int stop = next.Stopped - prior.Stopped;
                int wantStart = wantRun && !wasRunning ? 1 : 0;
                int wantStop = !wantRun && wasRunning ? 1 : 0;
                string line = $"{label}: query={expected.Length}, gate={should}/{wantRun}, hits={string.Join(",", got)}/{string.Join(",", want)}, lifecycle={start},{run},{stop}/{wantStart},{(wantRun ? 1 : 0)},{wantStop}";
                TestContext.Out.WriteLine(line);
                if (should != wantRun || !got.SequenceEqual(want) || run != (wantRun ? 1 : 0)
                    || start != wantStart || stop != wantStop)
                    errors.Add(line);
                wasRunning = wantRun;
            }

            Step("neither", false, false, false);
            Step("only-second", false, true, false);
            Step("first-and-second", true, true, false);
            Step("overlap", true, true, true);
            Step("only-first", true, false, false);
            Step("second-again", false, true, false);
            Step("neither-again", false, false, false);
            Step("disabled", true, true, true, runEnabled: false);
            Step("reenabled", true, true, true);
            if (grow)
            {
                Step("missing-independent-union", true, true, true, ready: 0);
                Step("second-of-independent-union", true, true, true, ready: 2);
                Step("missing-independent-single", true, true, true, ready: 2, gate: false);
                Step("independent-restored", true, true, true);
            }
            Assert.That(errors, Is.Empty, string.Join(Environment.NewLine, errors));
        }
    }
}

