using System;
using System.Diagnostics;
using System.Threading;
using NUnit.Framework;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Jobs;
using Unity.Jobs.LowLevel.Unsafe;
using Unity.Mathematics;
using Unity.Transforms;

namespace UnityCompatTests
{
    [NonParallelizable]
    public sealed class HierarchyDeferredRouteAllocationTests
    {
        internal struct GateProducer : IJob
        {
            public NativeList<int> Gate;
            public void Execute() => WaitForGate(Gate, Stopwatch.GetTimestamp() + 10 * Stopwatch.Frequency);
        }

        internal static void WaitForGate(NativeList<int> gate, long deadline)
        {
            SpinWait spin = default;
            while (Volatile.Read(ref gate.ElementAt(0)) == 0)
            {
                if (Stopwatch.GetTimestamp() >= deadline)
                    throw new TimeoutException("Hierarchy deferred producer gate was not released");
                spin.SpinOnce();
            }
        }

        internal sealed class Scene : IDisposable
        {
            private readonly World _world = new World("hierarchy-deferred-route");
            private readonly EntityManager _em;
            private readonly Entity _child;
            private readonly SystemHandle _system;

            public Scene()
            {
                try
                {
                    _em = _world.EntityManager;
                    var root = _em.CreateEntity(ComponentType.ReadWrite<LocalTransform>(), ComponentType.ReadWrite<LocalToWorld>(), ComponentType.ReadOnly<Static>());
                    _em.SetComponentData(root, LocalTransform.FromPosition(10f, 0f, 0f));
                    _em.SetComponentData(root, new LocalToWorld { Value = float4x4.Translate(new float3(10f, 0f, 0f)) });
                    _child = _em.CreateEntity(ComponentType.ReadWrite<LocalTransform>(), ComponentType.ReadWrite<LocalToWorld>(), ComponentType.ReadWrite<Parent>());
                    _em.SetComponentData(_child, LocalTransform.FromPosition(0f, 3f, 0f));
                    _em.SetComponentData(_child, new Parent { Value = root });
                    var parent = _world.GetOrCreateSystem<ParentSystem>();
                    _system = _world.GetOrCreateSystem<LocalToWorldSystem>();
                    _world.Unmanaged.UpdateSystem(parent);
                    _em.CompleteAllTrackedJobs();
                    var children = _em.GetBuffer<Child>(root);
                    Assert.That(children.Length, Is.EqualTo(1));
                    Assert.That(children[0].Value, Is.EqualTo(_child));
                    using var roots = _em.CreateEntityQuery(new EntityQueryDesc
                    {
                        All = new[] { ComponentType.ReadOnly<LocalTransform>(), ComponentType.ReadWrite<LocalToWorld>() },
                        None = new[] { ComponentType.ReadOnly<Parent>(), ComponentType.ReadOnly<Static>() }
                    });
                    using var hierarchy = _em.CreateEntityQuery(new EntityQueryDesc
                    {
                        All = new[] { ComponentType.ReadOnly<LocalToWorld>(), ComponentType.ReadOnly<Child>() },
                        None = new[] { ComponentType.ReadOnly<Parent>() }
                    });
                    Assert.That(roots.CalculateChunkCount(), Is.Zero);
                    Assert.That(hierarchy.CalculateEntityCount(), Is.EqualTo(1));
                }
                catch
                {
                    _world.Dispose();
                    throw;
                }
            }

            public void Prepare(int step)
            {
                _em.CompleteAllTrackedJobs();
                _em.SetComponentData(_child, LocalTransform.FromPosition(0f, 3f + step, 0f));
            }

            public JobHandle Submit(JobHandle parent)
            {
                ref SystemState state = ref _world.Unmanaged.ResolveSystemStateRef(_system);
                state.Dependency = parent;
                _world.Unmanaged.UpdateSystem(_system);
                return state.Dependency;
            }

            public void Verify(int step, JobHandle job)
            {
                Assert.That(job.IsCompleted, Is.True);
                var actual = _em.GetComponentData<LocalToWorld>(_child).Position;
                Assert.That((actual.x, actual.y, actual.z), Is.EqualTo((10f, 3f + step, 0f)));
                _em.CompleteAllTrackedJobs();
            }

            public void Dispose() => _world.Dispose();
        }

        private static (long Submission, long Completion) Call(Scene scene, NativeList<int> gate, int step, bool pending)
        {
            scene.Prepare(step);
            Volatile.Write(ref gate.ElementAt(0), pending ? 0 : 1);
            JobHandle parent = default, dep = default;
            try
            {
                parent = new GateProducer { Gate = gate }.Schedule();
                if (!pending) parent.Complete();
                Assert.That(parent.IsCompleted, Is.EqualTo(!pending));
                long before = GC.GetAllocatedBytesForCurrentThread();
                dep = scene.Submit(parent);
                long submitted = GC.GetAllocatedBytesForCurrentThread() - before;
                if (pending)
                {
                    Assert.That(parent.IsCompleted, Is.False);
                    Assert.That(dep.IsCompleted, Is.False);
                }
                before = GC.GetAllocatedBytesForCurrentThread();
                Volatile.Write(ref gate.ElementAt(0), 1);
                dep.Complete();
                long completed = GC.GetAllocatedBytesForCurrentThread() - before;
                parent.Complete();
                scene.Verify(step, dep);
                Assert.That(parent.IsCompleted, Is.True);
                return (submitted, completed);
            }
            finally
            {
                Volatile.Write(ref gate.ElementAt(0), 1);
                try { dep.Complete(); }
                finally { parent.Complete(); }
            }
        }

        [Test]
        public void WarmPendingHierarchyThenCompletedRouteAllocatesZero()
            => CheckRoute(true);

        [Test]
        public void WarmCompletedHierarchyThenPendingRouteAllocatesZero()
            => CheckRoute(false);

        private static void CheckRoute(bool pendingFirst)
        {
            Assert.That(Frent.Native.NativeJobs.IsMultithreaded, Is.True, "Requires a supported multithreaded native scheduler");
            int oldWorkers = JobsUtility.JobWorkerCount;
            JobsUtility.JobWorkerCount = 2;
            try
            {
                Assert.That(JobsUtility.JobWorkerCount, Is.EqualTo(2));
                _ = GC.GetAllocatedBytesForCurrentThread();
                long before = GC.GetAllocatedBytesForCurrentThread();
                var allocated = new byte[64];
                long positive = GC.GetAllocatedBytesForCurrentThread() - before;
                GC.KeepAlive(allocated);
                Assert.That(positive, Is.EqualTo(88L));
                long blocks = UnsafeUtility.LiveBlocks;
                long native = Frent.Native.NativeAllocator.DefaultLiveBytes;
                var records = new (long Submission, long Completion)[11];
                using (var scene = new Scene())
                using (var gate = new NativeList<int>(1, Allocator.Persistent))
                {
                    gate.Add(0);
                    for (int i = 0; i < 8; i++) records[i] = Call(scene, gate, i, pendingFirst);
                    records[8] = Call(scene, gate, 8, !pendingFirst);
                    records[9] = Call(scene, gate, 9, !pendingFirst);
                    records[10] = Call(scene, gate, 10, pendingFirst);
                }
                Assert.That(UnsafeUtility.LiveBlocks, Is.EqualTo(blocks));
                Assert.That(Frent.Native.NativeAllocator.DefaultLiveBytes, Is.EqualTo(native));
                for (int i = 0; i < records.Length; i++)
                    TestContext.Out.WriteLine($"hierarchy {(i == 8 || i == 9 ? !pendingFirst : pendingFirst)} pending; step={i}; submit={records[i].Submission}; complete={records[i].Completion}");
                Assert.That(records[8], Is.EqualTo((0L, 0L)), "first opposite route");
                Assert.That(records[9], Is.EqualTo((0L, 0L)), "repeated opposite route");
                Assert.That(records[10], Is.EqualTo((0L, 0L)), "return to initial route");
            }
            finally
            {
                JobsUtility.JobWorkerCount = oldWorkers;
            }
        }
    }
}
