using Frent.Native;
using Frent.Native.Mathematics;
using Frent.Native.Transforms;
using NUnit.Framework;

namespace Frent.Native.Docs.Samples.Transforms
{
    public class TransformSamples
    {
        [Test]
        public void Hierarchy()
        {
            NativeWorld world = NativeWorld.Create();
            #region hierarchy
            Entity ship = world.CreateEntity(LocalTransform.FromPosition(0, 0, 10), new LocalToWorld());
            Entity turret = world.CreateEntity(
                LocalTransform.FromPositionRotation(new float3(0, 1, 0), quaternion.RotateY(0.5f)),
                new LocalToWorld(),
                new Parent { Value = ship });
            world.AddComponent(turret, PostTransformMatrix.Scale(new float3(1, 2, 1)));   // non-uniform scale

            using var systems = new SystemScheduler();
            TransformSystemIds ids = TransformSystems.Add(systems, world);   // after the systems that move things

            world.IncrementVersion();   // once per frame: the systems recompute what changed since their last run
            systems.Run(world);

            float3 turretInWorld = world.GetComponent<LocalToWorld>(turret).Position;   // (0, 1, 10)
            bool hasChildren = world.HasBuffer<Child>(ship);                           // ParentSystem added it
            TransformSystems.Dispose(systems, ids);
            #endregion
            Assert.That(turretInWorld.y, Is.EqualTo(1f).Within(1e-5));
            Assert.That(turretInWorld.z, Is.EqualTo(10f).Within(1e-5));
            Assert.That(hasChildren, Is.True);
            world.Dispose();
        }

        [Test]
        public void ByHand()
        {
            NativeWorld world = NativeWorld.Create();
            Entity a = world.CreateEntity(LocalTransform.FromPosition(5, 0, 0), new LocalToWorld());
            Entity b = world.CreateEntity(LocalTransform.FromPosition(1, 0, 0), new LocalToWorld(), new Parent { Value = a });
            #region by-hand
            ParentSystem parents = ParentSystem.Create(world);
            LocalToWorldSystem localToWorld = LocalToWorldSystem.Create(world);

            parents.Run(world);        // main thread: keeps the Child buffers in step with Parent
            localToWorld.Run(world);   // parallel chunk jobs, blocks until done

            // Reparent without moving: b keeps its place in the world.
            TransformHelpers.SetParentKeepWorld(world, b, Entity.Null);

            parents.Dispose();
            localToWorld.Dispose();
            #endregion
            Assert.That(world.GetComponent<LocalTransform>(b).Position.x, Is.EqualTo(6f).Within(1e-5));
            world.Dispose();
        }
    }
}
