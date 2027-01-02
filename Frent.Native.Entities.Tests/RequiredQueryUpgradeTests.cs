using NativeAllocator = Frent.Native.NativeAllocator;
using NUnit.Framework;
using Unity.Entities;

namespace UnityCompatTests
{
    public struct UpgradeNeed0 : IComponentData { }
    public struct UpgradeNeed1 : IComponentData { }
    public struct UpgradeNeed2 : IComponentData { }
    public struct UpgradeNeed3 : IComponentData { }
    public struct UpgradeNeed4 : IComponentData { }
    public struct UpgradeNeed5 : IComponentData { }
    public struct UpgradeNeed6 : IComponentData { }
    public struct UpgradeNeed7 : IComponentData { }
    public struct UpgradePostNeed : IComponentData { }
    public struct UpgradeA : IComponentData { }
    public struct UpgradeB : IComponentData { }
    public struct UpgradeC : IComponentData { }
    public struct UpgradeSetup : IComponentData { public int BeforeCompound; }
    public struct UpgradeReport : IComponentData
    {
        public long First, Before, AfterFirst, AfterSecond, Final;
        public long FirstBlocks, BeforeBlocks, AfterFirstBlocks, AfterSecondBlocks, FinalBlocks;
        public int StateSize, Runs, Starts, Stops;
    }

    public struct UpgradeRequirementSystem : ISystem, ISystemStartStop
    {
        EntityQuery _report;

        internal static ComponentType[] Needs() => new[]
        {
            ComponentType.ReadWrite<UpgradeNeed0>(), ComponentType.ReadWrite<UpgradeNeed1>(),
            ComponentType.ReadWrite<UpgradeNeed2>(), ComponentType.ReadWrite<UpgradeNeed3>(),
            ComponentType.ReadWrite<UpgradeNeed4>(), ComponentType.ReadWrite<UpgradeNeed5>(),
            ComponentType.ReadWrite<UpgradeNeed6>(), ComponentType.ReadWrite<UpgradeNeed7>()
        };

        public void OnCreate(ref SystemState state)
        {
            int beforeCompound = state.GetEntityQuery(ComponentType.ReadOnly<UpgradeSetup>())
                .GetSingleton<UpgradeSetup>().BeforeCompound;
            bool plainOnly = beforeCompound < 0;
            int count = plainOnly ? 5 : beforeCompound;
            _report = state.GetEntityQuery(ComponentType.ReadWrite<UpgradeReport>());
            ComponentType[] types = Needs();
            var plain = new EntityQuery[count];
            for (int i = 0; i < count; i++) plain[i] = state.GetEntityQuery(types[i]);
            EntityQuery first = default, second = default, post = default;
            if (!plainOnly)
            {
                var a = new EntityQueryDesc { All = new[] { ComponentType.ReadOnly<UpgradeA>() } };
                var b = new EntityQueryDesc { All = new[] { ComponentType.ReadOnly<UpgradeB>() } };
                var c = new EntityQueryDesc { All = new[] { ComponentType.ReadOnly<UpgradeC>() } };
                first = state.GetEntityQuery(a, b);
                second = state.GetEntityQuery(a, c);
                post = state.GetEntityQuery(ComponentType.ReadOnly<UpgradePostNeed>());
            }

            long bytes = NativeAllocator.DefaultLiveBytes, blocks = NativeAllocator.DefaultLiveBlocks;
            var report = new UpgradeReport { StateSize = System.Runtime.CompilerServices.Unsafe.SizeOf<SystemState>() };
            for (int i = 0; i < count; i++)
            {
                state.RequireForUpdate(plain[i]);
                if (i == 0)
                {
                    report.First = NativeAllocator.DefaultLiveBytes - bytes;
                    report.FirstBlocks = NativeAllocator.DefaultLiveBlocks - blocks;
                }
            }
            report.Before = NativeAllocator.DefaultLiveBytes - bytes;
            report.BeforeBlocks = NativeAllocator.DefaultLiveBlocks - blocks;
            if (!plainOnly)
            {
                state.RequireForUpdate(first);
                report.AfterFirst = NativeAllocator.DefaultLiveBytes - bytes;
                report.AfterFirstBlocks = NativeAllocator.DefaultLiveBlocks - blocks;
                state.RequireForUpdate(second);
                report.AfterSecond = NativeAllocator.DefaultLiveBytes - bytes;
                report.AfterSecondBlocks = NativeAllocator.DefaultLiveBlocks - blocks;
                state.RequireForUpdate(post);
            }
            report.Final = NativeAllocator.DefaultLiveBytes - bytes;
            report.FinalBlocks = NativeAllocator.DefaultLiveBlocks - blocks;
            _report.SetSingleton(report);

            foreach (EntityQuery query in plain) query.Dispose();
            if (!plainOnly) { first.Dispose(); second.Dispose(); post.Dispose(); }
        }

        public void OnStartRunning(ref SystemState state)
        {
            UpgradeReport report = _report.GetSingleton<UpgradeReport>();
            report.Starts++;
            _report.SetSingleton(report);
        }

        public void OnUpdate(ref SystemState state)
        {
            UpgradeReport report = _report.GetSingleton<UpgradeReport>();
            report.Runs++;
            _report.SetSingleton(report);
        }

        public void OnStopRunning(ref SystemState state)
        {
            UpgradeReport report = _report.GetSingleton<UpgradeReport>();
            report.Stops++;
            _report.SetSingleton(report);
        }
    }

    public class RequiredQueryUpgradeTests
    {
        private static int Capacity(int n)
        {
            int capacity = 0;
            while (capacity < n) capacity = capacity == 0 ? 4 : 2 * capacity;
            return capacity;
        }

        [TestCase(-1)]
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        [TestCase(5)]
        [TestCase(8)]
        public void PlainStorageAndCompoundUpgradeRetainAllRequirementsAndDispose(int beforeCompound)
        {
            long baseBytes = NativeAllocator.DefaultLiveBytes;
            long baseBlocks = NativeAllocator.DefaultLiveBlocks;
            using (var world = new World("requirement_upgrade"))
            {
                EntityManager em = world.EntityManager;
                ComponentType[] needTypes = UpgradeRequirementSystem.Needs();
                Entity needs = em.CreateEntity(needTypes);
                em.AddComponent<UpgradePostNeed>(needs);
                Entity b = em.CreateEntity(ComponentType.ReadWrite<UpgradeB>());
                Entity c = em.CreateEntity(ComponentType.ReadWrite<UpgradeC>());
                Entity a = em.CreateEntity();
                em.CreateSingleton(new UpgradeSetup { BeforeCompound = beforeCompound });
                Entity reportEntity = em.CreateSingleton(new UpgradeReport());
                SystemHandle handle = world.GetOrCreateSystem<UpgradeRequirementSystem>();
                world.GetOrCreateSystemManaged<SimulationSystemGroup>().AddSystemToUpdateList(handle);
                UpgradeReport report = em.GetComponentData<UpgradeReport>(reportEntity);
                bool plainOnly = beforeCompound < 0;
                int count = plainOnly ? 5 : beforeCompound;
                int ptr = System.IntPtr.Size, record = System.Runtime.CompilerServices.Unsafe.SizeOf<RequiredQuery>();
                Assert.That(report.First, Is.EqualTo(count == 0 ? 0 : 4L * ptr));
                Assert.That(report.FirstBlocks, Is.EqualTo(count == 0 ? 0 : 1));
                Assert.That(report.Before, Is.EqualTo((long)Capacity(count) * ptr));
                Assert.That(report.BeforeBlocks, Is.EqualTo(count == 0 ? 0 : 1));
                if (!plainOnly)
                {
                    Assert.That(report.AfterFirst, Is.EqualTo((long)Capacity(count + 1) * record));
                    Assert.That(report.AfterSecond, Is.EqualTo((long)Capacity(count + 2) * record));
                    Assert.That(report.AfterFirstBlocks, Is.EqualTo(1));
                    Assert.That(report.AfterSecondBlocks, Is.EqualTo(1));
                }
                Assert.That(report.Final, Is.EqualTo((long)Capacity(count + (plainOnly ? 0 : 3)) * (plainOnly ? ptr : record)));
                Assert.That(report.FinalBlocks, Is.EqualTo(1));
                TestContext.Out.WriteLine($"plain={beforeCompound} first={report.First} before={report.Before} upgrade={report.AfterFirst} second={report.AfterSecond} final={report.Final} state-size={report.StateSize}");

                int runs = 0, starts = 0, stops = 0;
                bool running = false;
                void Step(bool should)
                {
                    if (should) runs++;
                    if (should && !running) starts++;
                    if (!should && running) stops++;
                    running = should;
                    Assert.That(world.Unmanaged.ResolveSystemStateRef(handle).ShouldRunSystem(), Is.EqualTo(should));
                    world.Update();
                    UpgradeReport got = em.GetComponentData<UpgradeReport>(reportEntity);
                    Assert.That((got.Runs, got.Starts, got.Stops), Is.EqualTo((runs, starts, stops)));
                }

                Step(true);
                for (int i = 0; i < count; i++)
                {
                    em.RemoveComponent(needs, needTypes[i]);
                    Step(false);
                    em.AddComponent(needs, needTypes[i]);
                    Step(true);
                }
                if (!plainOnly)
                {
                    em.RemoveComponent<UpgradeC>(c);
                    Step(false);
                    em.AddComponent<UpgradeC>(c);
                    Step(true);
                    em.RemoveComponent<UpgradeB>(b);
                    Step(false);
                    em.AddComponent<UpgradeA>(a);
                    Step(true);
                    em.RemoveComponent<UpgradePostNeed>(needs);
                    Step(false);
                    em.AddComponent<UpgradePostNeed>(needs);
                    Step(true);
                    em.RemoveComponent<UpgradeA>(a);
                    Step(false);
                    em.AddComponent<UpgradeB>(b);
                    Step(true);
                }
                world.Unmanaged.ResolveSystemStateRef(handle).Enabled = false;
                Step(false);
                world.Unmanaged.ResolveSystemStateRef(handle).Enabled = true;
                Step(true);
            }
            Assert.That(NativeAllocator.DefaultLiveBytes, Is.EqualTo(baseBytes));
            Assert.That(NativeAllocator.DefaultLiveBlocks, Is.EqualTo(baseBlocks));
        }
    }
}

