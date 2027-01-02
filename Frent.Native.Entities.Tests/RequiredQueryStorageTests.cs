using NativeAllocator = Frent.Native.NativeAllocator;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;

namespace UnityCompatTests
{
    public struct GateAllocationReport : IComponentData
    {
        public long First, Fourth, Fifth, FirstBlocks, FifthBlocks, WarmBytes, WarmBlocks;
        public int StateSize;
        public bool Ran;
    }

    public struct GateStorageSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            using var actors = new EntityQueryBuilder(Allocator.Temp).WithAll<GateFirst>()
                .AddAdditionalQuery().WithAll<GateSecond>().Build(ref state);
            using var ready = state.GetEntityQuery(ComponentType.ReadOnly<GateEnabled>());
            using var report = state.GetEntityQuery(ComponentType.ReadWrite<GateAllocationReport>());
            long start = NativeAllocator.DefaultLiveBytes;
            long baseBlocks = NativeAllocator.DefaultLiveBlocks;
            state.RequireForUpdate(actors);
            var result = new GateAllocationReport
            {
                First = NativeAllocator.DefaultLiveBytes - start,
                FirstBlocks = NativeAllocator.DefaultLiveBlocks - baseBlocks,
                StateSize = System.Runtime.CompilerServices.Unsafe.SizeOf<SystemState>()
            };
            state.RequireForUpdate(ready);
            state.RequireForUpdate(ready);
            state.RequireForUpdate(ready);
            result.Fourth = NativeAllocator.DefaultLiveBytes - start;
            state.RequireForUpdate(ready);
            result.Fifth = NativeAllocator.DefaultLiveBytes - start;
            result.FifthBlocks = NativeAllocator.DefaultLiveBlocks - baseBlocks;
            result.Ran = state.ShouldRunSystem();
            long warmBytes = NativeAllocator.DefaultLiveBytes;
            long warmBlocks = NativeAllocator.DefaultLiveBlocks;
            for (int i = 0; i < 16; i++)
                result.Ran |= state.ShouldRunSystem();
            result.WarmBytes = NativeAllocator.DefaultLiveBytes - warmBytes;
            result.WarmBlocks = NativeAllocator.DefaultLiveBlocks - warmBlocks;
            report.SetSingleton(result);
        }

        public void OnUpdate(ref SystemState state) { }
    }

    public class RequiredQueryStorageTests
    {
        [Test]
        public void GrownRequiredStorageReturnsToNativeBaseline()
        {
            long before = NativeAllocator.DefaultLiveBytes;
            long blocks = NativeAllocator.DefaultLiveBlocks;
            using (var world = new World("compound_requirement_storage"))
            {
                Entity e = world.EntityManager.CreateSingleton(new GateAllocationReport());
                world.GetOrCreateSystem<GateStorageSystem>();
                GateAllocationReport report = world.EntityManager.GetComponentData<GateAllocationReport>(e);
                Assert.That(report.First, Is.GreaterThan(0));
                Assert.That(report.FirstBlocks, Is.EqualTo(1));
                Assert.That(report.Fourth, Is.EqualTo(report.First));
                Assert.That(report.Fifth, Is.EqualTo(2 * report.First));
                Assert.That(report.FifthBlocks, Is.EqualTo(1));
                Assert.That(report.Ran, Is.False);
                Assert.That(report.WarmBytes, Is.Zero);
                Assert.That(report.WarmBlocks, Is.Zero);
                TestContext.Out.WriteLine($"first={report.First} fifth={report.Fifth} state-size={report.StateSize}");
            }
            Assert.That(NativeAllocator.DefaultLiveBytes, Is.EqualTo(before));
            Assert.That(NativeAllocator.DefaultLiveBlocks, Is.EqualTo(blocks));
        }
    }
}

