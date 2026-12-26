using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace UnityCompatTests
{
    public class LookupCleanupPrefabBlobTests
    {
        [Test]
        public void Lookups_Component_Buffer_AndStorageInfo()
        {
            using var world = new World("lookups");
            EntityManager em = world.EntityManager;
            Entity e = em.CreateEntity(ComponentType.ReadWrite<Pos>(), ComponentType.ReadWrite<IntElem>(), ComponentType.ReadWrite<ActiveFlag>());
            em.SetComponentData(e, new Pos { X = 12f });
            em.GetBuffer<IntElem>(e).Add(new IntElem { Value = 77 });

            ComponentLookup<Pos> posLookup = em.GetComponentLookup<Pos>(false);
            Assert.That(posLookup.EntityExists(e), Is.True);
            Assert.That(posLookup.HasComponent(e), Is.True);
            Assert.That(posLookup[e].X, Is.EqualTo(12f));
            posLookup[e] = new Pos { X = 24f };
            Assert.That(posLookup.TryGetComponent(e, out Pos p), Is.True);
            Assert.That(p.X, Is.EqualTo(24f));

            ComponentLookup<ActiveFlag> flagLookup = em.GetComponentLookup<ActiveFlag>(false);
            Assert.That(flagLookup.IsComponentEnabled(e), Is.True);
            flagLookup.SetComponentEnabled(e, false);
            Assert.That(flagLookup.IsComponentEnabled(e), Is.False);

            BufferLookup<IntElem> bufLookup = em.GetBufferLookup<IntElem>(false);
            Assert.That(bufLookup.HasBuffer(e), Is.True);
            Assert.That(bufLookup.TryGetBuffer(e, out DynamicBuffer<IntElem> buf), Is.True);
            Assert.That(buf[0].Value, Is.EqualTo(77));

            EntityStorageInfoLookup infoLookup = em.GetEntityStorageInfoLookup();
            Assert.That(infoLookup.Exists(e), Is.True);
            EntityStorageInfo info = infoLookup[e];
            Assert.That(info.IndexInChunk, Is.InRange(0, info.Chunk.Count - 1));
        }

        [Test]
        public void CleanupComponentsAndBuffers_KeepEntityAliveUntilRemoved()
        {
            using var world = new World("cleanup");
            EntityManager em = world.EntityManager;
            Entity e = em.CreateEntity(ComponentType.ReadWrite<Pos>(), ComponentType.ReadWrite<CleanupTag>(), ComponentType.ReadWrite<CleanupElem>());
            em.SetComponentData(e, new CleanupTag { Token = 55 });
            em.GetBuffer<CleanupElem>(e).Add(new CleanupElem { Value = 99 });

            em.DestroyEntity(e);
            Assert.That(em.Exists(e), Is.True);
            Assert.That(em.HasComponent<Pos>(e), Is.False);
            Assert.That(em.HasComponent<CleanupTag>(e), Is.True);
            Assert.That(em.GetComponentData<CleanupTag>(e).Token, Is.EqualTo(55));
            Assert.That(em.GetBuffer<CleanupElem>(e)[0].Value, Is.EqualTo(99));

            em.RemoveComponent<CleanupTag>(e);
            Assert.That(em.Exists(e), Is.True);
            em.RemoveComponent<CleanupElem>(e);
            Assert.That(em.Exists(e), Is.False);
        }

        [Test]
        public void Prefab_LinkedEntityGroup_Instantiate_RemapsInternalEntityRefs()
        {
            using var world = new World("prefab");
            EntityManager em = world.EntityManager;
            Entity root = em.CreateEntity(ComponentType.ReadWrite<Prefab>(), ComponentType.ReadWrite<LinkHolder>(), ComponentType.ReadWrite<LinkedEntityGroup>());
            Entity child = em.CreateEntity(ComponentType.ReadWrite<Prefab>(), ComponentType.ReadWrite<Pos>());
            em.SetComponentData(child, new Pos { X = 33f });
            em.SetComponentData(root, new LinkHolder { Target = child });

            DynamicBuffer<LinkedEntityGroup> leg = em.GetBuffer<LinkedEntityGroup>(root);
            leg.Add(new LinkedEntityGroup { Value = root });
            leg.Add(new LinkedEntityGroup { Value = child });

            Entity inst = em.Instantiate(root);
            Assert.That(em.HasComponent<Prefab>(inst), Is.False);
            Entity instTarget = em.GetComponentData<LinkHolder>(inst).Target;
            Assert.That(instTarget, Is.Not.EqualTo(child));
            Assert.That(em.Exists(instTarget), Is.True);
            Assert.That(em.GetComponentData<Pos>(instTarget).X, Is.EqualTo(33f));
        }

        [Test]
        public void BlobBuilder_AndBlobAssetReference()
        {
            using var builder = new BlobBuilder(Allocator.Temp);
            ref ConfigBlob root = ref builder.ConstructRoot<ConfigBlob>();
            root.Speed = 12.5f;
            BlobBuilderArray<int> arr = builder.Allocate(ref root.Levels, 3);
            arr[0] = 10;
            arr[1] = 20;
            arr[2] = 30;
            ref float3 anchor = ref builder.Allocate(ref root.Anchor);
            anchor = new float3(1f, 2f, 3f);
            builder.AllocateString(ref root.Label, "frent-unity7");

            using BlobAssetReference<ConfigBlob> blob = builder.CreateBlobAssetReference<ConfigBlob>(Allocator.Persistent);
            Assert.That(blob.IsCreated, Is.True);
            Assert.That(blob.Value.Speed, Is.EqualTo(12.5f));
            Assert.That(blob.Value.Levels.Length, Is.EqualTo(3));
            Assert.That(blob.Value.Levels[2], Is.EqualTo(30));
            Assert.That(blob.Value.Anchor.Value.y, Is.EqualTo(2f));
            Assert.That(blob.Value.Label.ToString(), Is.EqualTo("frent-unity7"));
        }
    }
}
