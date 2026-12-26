using System.Runtime.InteropServices;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace UnityCompatTests
{
    public class TransformTests
    {
        [Test]
        public unsafe void Layout_MatchesUnity7ExactSizesAndOffsets()
        {
            Assert.That(sizeof(LocalTransform), Is.EqualTo(32));
            Assert.That((int)Marshal.OffsetOf<LocalTransform>(nameof(LocalTransform.Position)), Is.EqualTo(0));
            Assert.That((int)Marshal.OffsetOf<LocalTransform>(nameof(LocalTransform.Scale)), Is.EqualTo(12));
            Assert.That((int)Marshal.OffsetOf<LocalTransform>(nameof(LocalTransform.Rotation)), Is.EqualTo(16));
            Assert.That(sizeof(LocalToWorld), Is.EqualTo(64));
            Assert.That(sizeof(PostTransformMatrix), Is.EqualTo(64));
            Assert.That(sizeof(Parent), Is.EqualTo(8));
            Assert.That(sizeof(PreviousParent), Is.EqualTo(8));
            Assert.That(sizeof(Child), Is.EqualTo(8));
        }

        [Test]
        public void ParentSystem_AndLocalToWorldSystem_FullHierarchyLifecycle()
        {
            using var world = new World("transforms");
            EntityManager em = world.EntityManager;
            TransformSystemGroup tsg = world.GetOrCreateSystemManaged<TransformSystemGroup>();
            tsg.AddSystemToUpdateList(world.GetOrCreateSystem<ParentSystem>());
            tsg.AddSystemToUpdateList(world.GetOrCreateSystem<LocalToWorldSystem>());

            Entity root = em.CreateEntity(ComponentType.ReadWrite<LocalTransform>(), ComponentType.ReadWrite<LocalToWorld>());
            em.SetComponentData(root, LocalTransform.FromPosition(10f, 0f, 0f));

            Entity mid = em.CreateEntity(ComponentType.ReadWrite<LocalTransform>(), ComponentType.ReadWrite<LocalToWorld>(), ComponentType.ReadWrite<Parent>(), ComponentType.ReadWrite<PostTransformMatrix>());
            em.SetComponentData(mid, LocalTransform.FromPosition(0f, 5f, 0f));
            em.SetComponentData(mid, new Parent { Value = root });
            em.SetComponentData(mid, new PostTransformMatrix { Value = float4x4.Scale(2f) });

            Entity leaf = em.CreateEntity(ComponentType.ReadWrite<LocalTransform>(), ComponentType.ReadWrite<LocalToWorld>(), ComponentType.ReadWrite<Parent>());
            em.SetComponentData(leaf, LocalTransform.FromPosition(1f, 0f, 0f));
            em.SetComponentData(leaf, new Parent { Value = mid });

            Entity staticRoot = em.CreateEntity(ComponentType.ReadWrite<LocalTransform>(), ComponentType.ReadWrite<LocalToWorld>(), ComponentType.ReadWrite<Static>());
            em.SetComponentData(staticRoot, LocalTransform.FromPosition(100f, 0f, 0f));
            em.SetComponentData(staticRoot, new LocalToWorld { Value = float4x4.Translate(new float3(777f, 0f, 0f)) });

            world.Update();

            Assert.That(em.GetComponentData<LocalToWorld>(root).Position.x, Is.EqualTo(10f).Within(1e-4f));
            Assert.That(em.GetComponentData<LocalToWorld>(mid).Position.x, Is.EqualTo(10f).Within(1e-4f));
            Assert.That(em.GetComponentData<LocalToWorld>(mid).Position.y, Is.EqualTo(5f).Within(1e-4f));
            Assert.That(em.GetComponentData<LocalToWorld>(leaf).Position.x, Is.EqualTo(12f).Within(1e-4f));
            Assert.That(em.GetComponentData<LocalToWorld>(leaf).Position.y, Is.EqualTo(5f).Within(1e-4f));
            Assert.That(em.GetComponentData<LocalToWorld>(staticRoot).Position.x, Is.EqualTo(777f).Within(1e-4f));

            Entity root2 = em.CreateEntity(ComponentType.ReadWrite<LocalTransform>(), ComponentType.ReadWrite<LocalToWorld>());
            em.SetComponentData(root2, LocalTransform.FromPosition(50f, 0f, 0f));
            em.SetComponentData(leaf, new Parent { Value = root2 });
            world.Update();
            Assert.That(em.GetComponentData<LocalToWorld>(leaf).Position.x, Is.EqualTo(51f).Within(1e-4f));
            Assert.That(em.GetComponentData<LocalToWorld>(leaf).Position.y, Is.EqualTo(0f).Within(1e-4f));

            Entity staticChild = em.CreateEntity(ComponentType.ReadWrite<LocalTransform>(), ComponentType.ReadWrite<LocalToWorld>(), ComponentType.ReadWrite<Parent>(), ComponentType.ReadWrite<Static>());
            em.SetComponentData(staticChild, LocalTransform.FromPosition(1f, 2f, 3f));
            em.SetComponentData(staticChild, new LocalToWorld { Value = float4x4.Translate(new float3(999f, 0f, 0f)) });
            em.SetComponentData(staticChild, new Parent { Value = root2 });
            world.Update();
            Assert.That(em.GetComponentData<LocalToWorld>(staticChild).Position.x, Is.EqualTo(999f).Within(1e-4f));

            em.SetComponentData(root2, LocalTransform.FromPosition(60f, 0f, 0f));
            world.Update();
            Assert.That(em.GetComponentData<LocalToWorld>(leaf).Position.x, Is.EqualTo(61f).Within(1e-4f));
            Assert.That(em.GetComponentData<LocalToWorld>(staticChild).Position.x, Is.EqualTo(999f).Within(1e-4f));

            world.Update();
            Assert.That(em.GetComponentData<LocalToWorld>(leaf).Position.x, Is.EqualTo(61f).Within(1e-4f));

            em.DestroyEntity(root2);
            world.Update();
            Assert.That(em.Exists(root2), Is.False);
            Assert.That(em.HasComponent<Parent>(leaf), Is.False);
            Assert.That(em.HasComponent<PreviousParent>(leaf), Is.False);
        }
    }
}
