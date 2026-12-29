using System;
using System.IO;
using Frent.Native.UnityBridge.EntitiesEditor;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Scenes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FrentUnityEntitiesExporterTests
{
    public class FrentSceneExporterEditModeTests
    {
        public struct ExportTestConfigBlob
        {
            public int MagicNumber;
            public BlobArray<int> Values;
        }

        public struct ExportTestPayload : IComponentData
        {
            public int Code;
            public Entity Target;
            public BlobAssetReference<ExportTestConfigBlob> Blob;
        }

        public struct ExportTestEnableable : IComponentData, IEnableableComponent
        {
            public int State;
        }

        public struct ExportTestBuffer : IBufferElementData
        {
            public int Item;
        }

        public struct ExportTestShared : ISharedComponentData, IEquatable<ExportTestShared>
        {
            public int Group;
            public bool Equals(ExportTestShared other) => Group == other.Group;
            public override int GetHashCode() => Group;
        }

        public struct ExportTestChunk : IComponentData
        {
            public int Zone;
        }

        public class ExportTestAuthoring : MonoBehaviour
        {
            public int Code;
            public int Zone;
            public int Group;
            public bool EnableFlag;
        }

        public class ExportTestBaker : Baker<ExportTestAuthoring>
        {
            public override void Bake(ExportTestAuthoring authoring)
            {
                Entity entity = GetEntity(TransformUsageFlags.None);
                var builder = new BlobBuilder(Allocator.Temp);
                ref ExportTestConfigBlob root = ref builder.ConstructRoot<ExportTestConfigBlob>();
                root.MagicNumber = 77;
                BlobBuilderArray<int> arr = builder.Allocate(ref root.Values, 2);
                arr[0] = 11;
                arr[1] = 22;
                BlobAssetReference<ExportTestConfigBlob> blob = builder.CreateBlobAssetReference<ExportTestConfigBlob>(Allocator.Persistent);
                builder.Dispose();
                AddBlobAsset(ref blob, out _);

                AddComponent(entity, new ExportTestPayload
                {
                    Code = authoring.Code,
                    Target = entity,
                    Blob = blob
                });
                AddComponent(entity, new ExportTestEnableable { State = 3 });
                SetComponentEnabled<ExportTestEnableable>(entity, authoring.EnableFlag);
                DynamicBuffer<ExportTestBuffer> buf = AddBuffer<ExportTestBuffer>(entity);
                buf.Add(new ExportTestBuffer { Item = 5 });
                AddSharedComponent(entity, new ExportTestShared { Group = authoring.Group });
                AddComponent(entity, ComponentType.ChunkComponent<ExportTestChunk>());
            }
        }

        private static void AssertValidHeader(byte[] bytes, out int typeCount, out int blobCount, out int sharedCount, out int chunkCount, out int entityCount)
        {
            Assert.That(bytes, Is.Not.Null);
            Assert.That(bytes.Length, Is.GreaterThanOrEqualTo(32));
            Assert.That(BitConverter.ToUInt32(bytes, 0), Is.EqualTo(0x43534E46U));
            Assert.That(BitConverter.ToInt32(bytes, 4), Is.EqualTo(1));
            typeCount = BitConverter.ToInt32(bytes, 8);
            blobCount = BitConverter.ToInt32(bytes, 12);
            sharedCount = BitConverter.ToInt32(bytes, 16);
            chunkCount = BitConverter.ToInt32(bytes, 24);
            entityCount = BitConverter.ToInt32(bytes, 28);
        }

        [Test]
        public void ExportWorldToBytes_IncludesAllDataCategories()
        {
            var blobStore = new BlobAssetStore(16);
            var go = new GameObject("DirectBaked");
            var authoring = go.AddComponent<ExportTestAuthoring>();
            authoring.Code = 123;
            authoring.Zone = 9;
            authoring.Group = 4;
            authoring.EnableFlag = false;
            try
            {
                using (var world = new World("DirectExportTest"))
                {
                    FrentSceneExporter.BakeGameObjectsIntoWorld(world, new[] { go }, blobStore);
                    EntityManager em = world.EntityManager;
                    using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<ExportTestPayload>()))
                    {
                        using (var ents = q.ToEntityArray(Allocator.Temp))
                        {
                            if (ents.Length > 0)
                                em.SetChunkComponentData(em.GetChunk(ents[0]), new ExportTestChunk { Zone = authoring.Zone });
                        }
                    }
                    Entity prefab = em.CreateEntity(typeof(Prefab));
                    em.SetName(prefab, "TestPrefab");
                    byte[] bytes = FrentSceneExporter.ExportWorldToBytes(world);
                    AssertValidHeader(bytes, out int typeCount, out int blobCount, out int sharedCount, out int chunkCount, out int entityCount);
                    Assert.That(typeCount, Is.GreaterThanOrEqualTo(5));
                    Assert.That(blobCount, Is.GreaterThanOrEqualTo(1));
                    Assert.That(sharedCount, Is.GreaterThanOrEqualTo(1));
                    Assert.That(chunkCount, Is.GreaterThanOrEqualTo(1));
                    Assert.That(entityCount, Is.GreaterThanOrEqualTo(2));
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
                blobStore.Dispose();
            }
        }

        [Test]
        public void ExportSceneAndSubScene_BakesSubSceneAssetEntities()
        {
            const string tempFolder = "Assets/_FrentExporterTestTemp";
            const string childPath = tempFolder + "/ChildSubScene.unity";
            const string outFile = "Temp/frent_exporter_subscene_test.frentscene";
            Scene parentPreview = default;
            try
            {
                if (!AssetDatabase.IsValidFolder(tempFolder))
                    AssetDatabase.CreateFolder("Assets", "_FrentExporterTestTemp");

                Scene childScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var childGo = new GameObject("SubSceneHero");
                var authoring = childGo.AddComponent<ExportTestAuthoring>();
                authoring.Code = 456;
                authoring.Zone = 17;
                authoring.Group = 8;
                authoring.EnableFlag = true;
                SceneManager.MoveGameObjectToScene(childGo, childScene);
                Assert.That(EditorSceneManager.SaveScene(childScene, childPath), Is.True);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

                AssetDatabase.ImportAsset(childPath, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                var sceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(childPath);
                Assert.That(sceneAsset, Is.Not.Null);

                parentPreview = EditorSceneManager.NewPreviewScene();
                var container = new GameObject("WorldSubScene");
                var sub = container.AddComponent<SubScene>();
                sub.SceneAsset = sceneAsset;
                SceneManager.MoveGameObjectToScene(container, parentPreview);

                byte[] sceneBytes = FrentSceneExporter.ExportSceneToBytes(parentPreview);
                AssertValidHeader(sceneBytes, out _, out int blobCount, out int sharedCount, out int chunkCount, out int entityCount);
                Assert.That(blobCount, Is.GreaterThanOrEqualTo(1));
                Assert.That(sharedCount, Is.GreaterThanOrEqualTo(1));
                Assert.That(chunkCount, Is.GreaterThanOrEqualTo(1));
                Assert.That(entityCount, Is.GreaterThanOrEqualTo(1));
                string decoded = System.Text.Encoding.UTF8.GetString(sceneBytes);
                Assert.That(decoded, Does.Contain("SubSceneHero"));
                Assert.That(decoded, Does.Contain("ExportTestPayload"));

                FrentSceneExporter.ExportSubScene(sub, outFile);
                Assert.That(File.Exists(outFile), Is.True);
                byte[] subBytes = File.ReadAllBytes(outFile);
                AssertValidHeader(subBytes, out _, out int subBlobs, out _, out _, out int subEntities);
                Assert.That(subBlobs, Is.GreaterThanOrEqualTo(1));
                Assert.That(subEntities, Is.GreaterThanOrEqualTo(1));
            }
            finally
            {
                if (parentPreview.IsValid())
                    EditorSceneManager.ClosePreviewScene(parentPreview);
                if (File.Exists(outFile))
                    File.Delete(outFile);
                if (AssetDatabase.IsValidFolder(tempFolder))
                    AssetDatabase.DeleteAsset(tempFolder);
            }
        }
    }
}
