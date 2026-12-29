using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Entities.LowLevel.Unsafe;
using Unity.Scenes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Frent.Native.UnityBridge.EntitiesEditor
{
    using Entity = global::Unity.Entities.Entity;
    using ComponentType = global::Unity.Entities.ComponentType;

    public static unsafe class FrentSceneExporter
    {
        private const uint FormatMagic = 0x43534E46U;
        private const int FormatVersion = 1;
        private const int NullEntityVersion = 0;
        private const int RemapEntityVersion = -1;
        private const ulong NullBlobSentinel = ulong.MaxValue;
        private const int UnityBlobHeaderSize = 32;

        private const byte CategoryComponent = 0;
        private const byte CategoryBuffer = 1;
        private const byte CategoryShared = 2;
        private const byte CategoryChunk = 3;

        private const byte FlagEnableable = 1;
        private const byte FlagCleanup = 2;
        private const byte FlagZeroSized = 4;

        private sealed class ExportType
        {
            public int Index;
            public Type ManagedType;
            public ComponentType UnityType;
            public TypeManager.TypeInfo Info;
            public byte Category;
            public byte Flags;
            public int ValueSize;
            public int[] EntityOffsets;
            public BlobOffsetInfo[] BlobOffsets;
            public int[] RawBlobOffsets;
        }

        private readonly struct BlobOffsetInfo
        {
            public readonly int Offset;
            public readonly int RootSize;

            public BlobOffsetInfo(int offset, int rootSize)
            {
                Offset = offset;
                RootSize = rootSize;
            }
        }

        private sealed class BlobEntry
        {
            public ulong Hash;
            public int RootSize;
            public byte[] Payload;
        }

        private sealed class SharedEntry
        {
            public int TypeIndex;
            public byte[] RawBytes;
        }

        private sealed class SharedKey : IEquatable<SharedKey>
        {
            private readonly int _typeIndex;
            private readonly byte[] _bytes;
            private readonly int _hash;

            public SharedKey(int typeIndex, byte[] bytes)
            {
                _typeIndex = typeIndex;
                _bytes = bytes;
                unchecked
                {
                    int h = typeIndex * 397;
                    for (int i = 0; i < bytes.Length; i++)
                        h = h * 31 + bytes[i];
                    _hash = h;
                }
            }

            public bool Equals(SharedKey other)
            {
                if (other == null || _typeIndex != other._typeIndex || _bytes.Length != other._bytes.Length)
                    return false;
                for (int i = 0; i < _bytes.Length; i++)
                    if (_bytes[i] != other._bytes[i]) return false;
                return true;
            }

            public override bool Equals(object obj) => obj is SharedKey other && Equals(other);
            public override int GetHashCode() => _hash;
        }

        private sealed class ArchetypeEntry
        {
            public List<int> TypeIndices = new List<int>();
            public List<int> SharedTypeIndices = new List<int>();
            public List<int> SharedValueIndices = new List<int>();
            public List<int> ComponentTypeIndices = new List<int>();
            public List<int> BufferTypeIndices = new List<int>();
            public List<int> EnableableTypeIndices = new List<int>();
            public List<int> ChunkTypeIndices = new List<int>();
        }

        private sealed class ChunkEntry
        {
            public int ArchetypeIndex;
            public List<int> ChunkTypeIndices = new List<int>();
            public List<byte[]> ChunkPayloads = new List<byte[]>();
            public List<int> EntityIndices = new List<int>();
        }

        private sealed class EntityPayload
        {
            public int ArchetypeIndex;
            public string Name;
            public bool[] EnableBits;
            public byte[][] ComponentPayloads;
            public int[] BufferCounts;
            public byte[][] BufferPayloads;
        }

        private readonly struct ArchetypeKey : IEquatable<ArchetypeKey>
        {
            private readonly int[] _items;
            private readonly int _hash;

            public ArchetypeKey(int[] items)
            {
                _items = items;
                unchecked
                {
                    int h = 17;
                    for (int i = 0; i < items.Length; i++)
                        h = h * 31 + items[i];
                    _hash = h;
                }
            }

            public bool Equals(ArchetypeKey other)
            {
                if (other._items == null || _items.Length != other._items.Length)
                    return false;
                for (int i = 0; i < _items.Length; i++)
                    if (_items[i] != other._items[i]) return false;
                return true;
            }

            public override bool Equals(object obj) => obj is ArchetypeKey other && Equals(other);
            public override int GetHashCode() => _hash;
        }

        private readonly struct ComponentKey : IEquatable<ComponentKey>
        {
            public readonly int TypeIndex;
            public readonly bool IsChunk;

            public ComponentKey(int typeIndex, bool isChunk)
            {
                TypeIndex = typeIndex;
                IsChunk = isChunk;
            }

            public bool Equals(ComponentKey other) => TypeIndex == other.TypeIndex && IsChunk == other.IsChunk;
            public override bool Equals(object obj) => obj is ComponentKey other && Equals(other);
            public override int GetHashCode() => TypeIndex * 397 ^ (IsChunk ? 1 : 0);
        }

        [MenuItem("Frent/Export Active Scene (.frentscene)")]
        public static void ExportActiveSceneMenu()
        {
            Scene active = SceneManager.GetActiveScene();
            if (!active.IsValid())
            {
                Debug.LogError("No active scene to export.");
                return;
            }
            string defaultName = string.IsNullOrEmpty(active.name) ? "scene.frentscene" : active.name + ".frentscene";
            string path = EditorUtility.SaveFilePanel("Export Frent Baked Scene", "", defaultName, "frentscene");
            if (string.IsNullOrEmpty(path)) return;
            ExportScene(active, path);
            Debug.Log("Exported Frent scene to " + path);
        }

        public static void ExportScene(Scene scene, string outputPath)
        {
            byte[] data = ExportSceneToBytes(scene);
            string dir = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllBytes(outputPath, data);
        }

        public static byte[] ExportSceneToBytes(Scene scene)
        {
            if (!scene.IsValid()) throw new ArgumentException("Scene is invalid.", nameof(scene));
            var collectedRoots = new List<GameObject>();
            var openedPreviews = new List<Scene>();
            var visitedPaths = new HashSet<string>(StringComparer.Ordinal);
            if (!string.IsNullOrEmpty(scene.path))
                visitedPaths.Add(scene.path);
            var blobStore = new BlobAssetStore(64);
            try
            {
                CollectSceneRoots(scene, collectedRoots, openedPreviews, visitedPaths);
                using (var tempWorld = new World("FrentBakeExport"))
                {
                    BakeGameObjectsIntoWorld(tempWorld, collectedRoots.ToArray(), blobStore);
                    return ExportWorldToBytes(tempWorld);
                }
            }
            finally
            {
                for (int i = openedPreviews.Count - 1; i >= 0; i--)
                    EditorSceneManager.ClosePreviewScene(openedPreviews[i]);
                blobStore.Dispose();
            }
        }

        public static void ExportSubScene(SubScene subScene, string outputPath)
        {
            if (subScene == null) throw new ArgumentNullException(nameof(subScene));
            var collectedRoots = new List<GameObject>();
            var openedPreviews = new List<Scene>();
            var visitedPaths = new HashSet<string>(StringComparer.Ordinal);
            var blobStore = new BlobAssetStore(64);
            try
            {
                Scene resolved = ResolveSubScene(subScene, openedPreviews, visitedPaths);
                if (!resolved.IsValid())
                    throw new InvalidOperationException("SubScene '" + subScene.name + "' does not reference a valid SceneAsset.");
                CollectSceneRoots(resolved, collectedRoots, openedPreviews, visitedPaths);
                using (var tempWorld = new World("FrentBakeExport"))
                {
                    BakeGameObjectsIntoWorld(tempWorld, collectedRoots.ToArray(), blobStore);
                    ExportWorld(tempWorld, outputPath);
                }
            }
            finally
            {
                for (int i = openedPreviews.Count - 1; i >= 0; i--)
                    EditorSceneManager.ClosePreviewScene(openedPreviews[i]);
                blobStore.Dispose();
            }
        }

        private static Scene ResolveSubScene(SubScene subScene, List<Scene> openedPreviews, HashSet<string> visitedPaths)
        {
            Scene editing = subScene.EditingScene;
            if (editing.IsValid() && editing.isLoaded)
            {
                if (!string.IsNullOrEmpty(editing.path) && !visitedPaths.Add(editing.path))
                    return default;
                return editing;
            }
            string subPath = !string.IsNullOrEmpty(subScene.EditableScenePath)
                ? subScene.EditableScenePath
                : (subScene.SceneAsset != null ? AssetDatabase.GetAssetPath(subScene.SceneAsset) : null);
            if (string.IsNullOrEmpty(subPath) || !visitedPaths.Add(subPath))
                return default;
            Scene existing = SceneManager.GetSceneByPath(subPath);
            if (existing.IsValid() && existing.isLoaded)
                return existing;
            Scene preview = EditorSceneManager.OpenPreviewScene(subPath);
            if (preview.IsValid())
                openedPreviews.Add(preview);
            return preview;
        }

        private static void CollectSceneRoots(Scene scene, List<GameObject> collectedRoots, List<Scene> openedPreviews, HashSet<string> visitedPaths)
        {
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                GameObject root = roots[i];
                if (root == null) continue;
                SubScene[] subScenes = root.GetComponentsInChildren<SubScene>(true);
                for (int s = 0; s < subScenes.Length; s++)
                {
                    SubScene sub = subScenes[s];
                    if (sub == null) continue;
                    Scene subTarget = ResolveSubScene(sub, openedPreviews, visitedPaths);
                    if (subTarget.IsValid())
                        CollectSceneRoots(subTarget, collectedRoots, openedPreviews, visitedPaths);
                }
                bool isPureSubSceneContainer = root.GetComponent<SubScene>() != null
                    && root.GetComponents<Component>().Length <= 2
                    && root.transform.childCount == 0;
                if (!isPureSubSceneContainer)
                    collectedRoots.Add(root);
            }
        }

        public static void BakeGameObjectsIntoWorld(World targetWorld, GameObject[] roots, BlobAssetStore blobAssetStore)
        {
            if (roots == null || roots.Length == 0) return;
            Assembly hybrid = typeof(Unity.Entities.Baker<>).Assembly;
            Type bakingUtilityType = hybrid.GetType("Unity.Entities.BakingUtility", throwOnError: true);
            Type settingsType = hybrid.GetType("Unity.Entities.BakingSettings", throwOnError: true);
            Type flagsType = bakingUtilityType.GetNestedType("BakingFlags", BindingFlags.Public | BindingFlags.NonPublic);
            object flagVal = flagsType != null ? Enum.ToObject(flagsType, 0) : (object)0u;
            object settings = flagsType != null
                ? Activator.CreateInstance(settingsType, flagVal, blobAssetStore)
                : Activator.CreateInstance(settingsType);
            FieldInfo filterField = settingsType.GetField("FilterFlags", BindingFlags.Public | BindingFlags.Instance);
            if (filterField != null)
                filterField.SetValue(settings, WorldSystemFilterFlags.BakingSystem);

            MethodInfo bakeMethod = bakingUtilityType.GetMethod(
                "BakeGameObjects",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                null,
                new[] { typeof(World), typeof(GameObject[]), settingsType },
                null);
            if (bakeMethod == null)
                throw new MissingMethodException("Unity.Entities.BakingUtility.BakeGameObjects(World, GameObject[], BakingSettings) was not found.");
            bakeMethod.Invoke(null, new object[] { targetWorld, roots, settings });
            targetWorld.EntityManager.CompleteAllTrackedJobs();
        }

        public static void ExportWorld(World world, string outputPath)
        {
            byte[] data = ExportWorldToBytes(world);
            string dir = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllBytes(outputPath, data);
        }

        public static byte[] ExportWorldToBytes(World world)
        {
            if (world == null || !world.IsCreated)
                throw new ArgumentException("World is null or disposed.", nameof(world));

            EntityManager em = world.EntityManager;
            em.CompleteAllTrackedJobs();

            EntityQueryDesc desc = new EntityQueryDesc
            {
                Options = EntityQueryOptions.IncludePrefab | EntityQueryOptions.IncludeDisabledEntities
            };
            using (EntityQuery query = em.CreateEntityQuery(desc))
            {
                return ExportQueryToBytes(em, query);
            }
        }

        public static byte[] ExportQueryToBytes(EntityManager em, EntityQuery query)
        {
            em.CompleteAllTrackedJobs();
            var chunks = query.ToArchetypeChunkArray(Allocator.Temp);
            try
            {
                var entityMap = new Dictionary<Entity, int>(128);
                var rawEntities = new List<Entity>(128);
                var rawChunks = new List<(ArchetypeChunk Chunk, int StartIndex, int Count)>(chunks.Length);
                EntityTypeHandle entityHandle = em.GetEntityTypeHandle();

                for (int ci = 0; ci < chunks.Length; ci++)
                {
                    ArchetypeChunk chunk = chunks[ci];
                    int count = chunk.Count;
                    if (count <= 0) continue;
                    NativeArray<Entity> ents = chunk.GetNativeArray(entityHandle);
                    int start = rawEntities.Count;
                    for (int i = 0; i < count; i++)
                    {
                        Entity e = ents[i];
                        entityMap[e] = rawEntities.Count;
                        rawEntities.Add(e);
                    }
                    rawChunks.Add((chunk, start, count));
                }

                var typeDict = new Dictionary<ComponentKey, ExportType>();
                var types = new List<ExportType>();
                var blobDict = new Dictionary<IntPtr, int>();
                var blobs = new List<BlobEntry>();
                var sharedDict = new Dictionary<SharedKey, int>();
                var sharedValues = new List<SharedEntry>();
                var archDict = new Dictionary<ArchetypeKey, int>();
                var archetypes = new List<ArchetypeEntry>();
                var chunkEntries = new List<ChunkEntry>();
                var entityPayloads = new List<EntityPayload>(rawEntities.Count);

                for (int ci = 0; ci < rawChunks.Count; ci++)
                {
                    ArchetypeChunk chunk = rawChunks[ci].Chunk;
                    int start = rawChunks[ci].StartIndex;
                    int count = rawChunks[ci].Count;

                    NativeArray<ComponentType> ctypes = chunk.Archetype.GetComponentTypes(Allocator.Temp);
                    var exportTypes = new List<ExportType>(ctypes.Length);
                    var sharedPairTypes = new List<ExportType>();
                    var sharedPairValues = new List<int>();
                    var chunkOnlyTypes = new List<ExportType>();
                    var chunkOnlyPayloads = new List<byte[]>();

                    try
                    {
                        for (int ti = 0; ti < ctypes.Length; ti++)
                        {
                            ComponentType ct = ctypes[ti];
                            if (ct.TypeIndex == TypeIndex.Null) continue;
                            TypeManager.TypeInfo info = TypeManager.GetTypeInfo(ct.TypeIndex);
                            if (info.Category == TypeManager.TypeCategory.UnityEngineObject) continue;
                            Type managedType = TypeManager.GetType(ct.TypeIndex);
                            if (managedType == null || !managedType.IsValueType) continue;
                            if (managedType.FullName == "Unity.Entities.ChunkHeader") continue;

                            ExportType et = GetOrAddType(typeDict, types, ct, info, managedType);
                            exportTypes.Add(et);

                            if (et.Category == CategoryShared)
                            {
                                byte[] raw = ReadSharedBytes(em, chunk, et);
                                RewriteRefs(raw, et, entityMap, blobDict, blobs);
                                int sIdx = InternShared(sharedDict, sharedValues, et.Index, raw);
                                sharedPairTypes.Add(et);
                                sharedPairValues.Add(sIdx);
                            }
                            else if (et.Category == CategoryChunk)
                            {
                                byte[] raw = ReadChunkComponentBytes(em, chunk, et);
                                RewriteRefs(raw, et, entityMap, blobDict, blobs);
                                chunkOnlyTypes.Add(et);
                                chunkOnlyPayloads.Add(raw);
                            }
                        }
                    }
                    finally
                    {
                        ctypes.Dispose();
                    }

                    exportTypes.Sort((a, b) => a.Index.CompareTo(b.Index));
                    var archKeyList = new List<int>(exportTypes.Count + sharedPairValues.Count * 2);
                    for (int i = 0; i < exportTypes.Count; i++) archKeyList.Add(exportTypes[i].Index);
                    for (int i = 0; i < sharedPairTypes.Count; i++)
                    {
                        archKeyList.Add(sharedPairTypes[i].Index);
                        archKeyList.Add(sharedPairValues[i]);
                    }
                    var archKey = new ArchetypeKey(archKeyList.ToArray());
                    int archIndex;
                    if (!archDict.TryGetValue(archKey, out archIndex))
                    {
                        var ae = new ArchetypeEntry();
                        var sharedLookup = new Dictionary<int, int>();
                        for (int i = 0; i < sharedPairTypes.Count; i++)
                            sharedLookup[sharedPairTypes[i].Index] = sharedPairValues[i];
                        for (int i = 0; i < exportTypes.Count; i++)
                        {
                            ExportType et = exportTypes[i];
                            ae.TypeIndices.Add(et.Index);
                            if (et.Category == CategoryComponent)
                            {
                                if ((et.Flags & FlagZeroSized) == 0) ae.ComponentTypeIndices.Add(et.Index);
                                if ((et.Flags & FlagEnableable) != 0) ae.EnableableTypeIndices.Add(et.Index);
                            }
                            else if (et.Category == CategoryBuffer)
                            {
                                ae.BufferTypeIndices.Add(et.Index);
                                if ((et.Flags & FlagEnableable) != 0) ae.EnableableTypeIndices.Add(et.Index);
                            }
                            else if (et.Category == CategoryShared)
                            {
                                ae.SharedTypeIndices.Add(et.Index);
                                ae.SharedValueIndices.Add(sharedLookup[et.Index]);
                            }
                            else if (et.Category == CategoryChunk)
                            {
                                ae.ChunkTypeIndices.Add(et.Index);
                            }
                        }
                        archIndex = archetypes.Count;
                        archetypes.Add(ae);
                        archDict[archKey] = archIndex;
                    }

                    ArchetypeEntry archEntry = archetypes[archIndex];
                    var chunkEnt = new ChunkEntry { ArchetypeIndex = archIndex };
                    for (int i = 0; i < chunkOnlyTypes.Count; i++)
                    {
                        chunkEnt.ChunkTypeIndices.Add(chunkOnlyTypes[i].Index);
                        chunkEnt.ChunkPayloads.Add(chunkOnlyPayloads[i]);
                    }
                    for (int i = 0; i < count; i++) chunkEnt.EntityIndices.Add(start + i);
                    if (chunkEnt.ChunkTypeIndices.Count > 0)
                        chunkEntries.Add(chunkEnt);

                    var compHandles = new DynamicComponentTypeHandle[archEntry.ComponentTypeIndices.Count];
                    for (int k = 0; k < compHandles.Length; k++)
                        compHandles[k] = em.GetDynamicComponentTypeHandle(ComponentType.ReadOnly(types[archEntry.ComponentTypeIndices[k]].UnityType.TypeIndex));

                    var bufHandles = new DynamicComponentTypeHandle[archEntry.BufferTypeIndices.Count];
                    for (int k = 0; k < bufHandles.Length; k++)
                        bufHandles[k] = em.GetDynamicComponentTypeHandle(ComponentType.ReadOnly(types[archEntry.BufferTypeIndices[k]].UnityType.TypeIndex));

                    var enHandles = new DynamicComponentTypeHandle[archEntry.EnableableTypeIndices.Count];
                    for (int k = 0; k < enHandles.Length; k++)
                        enHandles[k] = em.GetDynamicComponentTypeHandle(ComponentType.ReadOnly(types[archEntry.EnableableTypeIndices[k]].UnityType.TypeIndex));

                    for (int i = 0; i < count; i++)
                    {
                        Entity e = rawEntities[start + i];
                        string eName = em.GetName(e) ?? string.Empty;
                        var enBits = new bool[enHandles.Length];
                        for (int k = 0; k < enHandles.Length; k++)
                            enBits[k] = chunk.IsComponentEnabled(ref enHandles[k], i);

                        var cPayloads = new byte[compHandles.Length][];
                        for (int k = 0; k < compHandles.Length; k++)
                        {
                            ExportType et = types[archEntry.ComponentTypeIndices[k]];
                            byte* basePtr = (byte*)chunk.GetComponentDataPtrRO(ref compHandles[k]);
                            var raw = new byte[et.ValueSize];
                            if (basePtr != null && et.ValueSize > 0)
                            {
                                fixed (byte* dst = raw)
                                    UnsafeUtility.MemCpy(dst, basePtr + (long)i * et.ValueSize, et.ValueSize);
                                RewriteRefs(raw, et, entityMap, blobDict, blobs);
                            }
                            cPayloads[k] = raw;
                        }

                        var bCounts = new int[bufHandles.Length];
                        var bPayloads = new byte[bufHandles.Length][];
                        for (int k = 0; k < bufHandles.Length; k++)
                        {
                            ExportType et = types[archEntry.BufferTypeIndices[k]];
                            UnsafeUntypedBufferAccessor acc = chunk.GetUntypedBufferAccessor(ref bufHandles[k]);
                            int elemCount = i < acc.Length ? acc.GetBufferLength(i) : 0;
                            bCounts[k] = elemCount;
                            if (elemCount <= 0)
                            {
                                bPayloads[k] = Array.Empty<byte>();
                                continue;
                            }
                            int totalBytes = elemCount * et.ValueSize;
                            var raw = new byte[totalBytes];
                            void* src = acc.GetUnsafeReadOnlyPtr(i);
                            if (src != null)
                            {
                                fixed (byte* dst = raw)
                                {
                                    UnsafeUtility.MemCpy(dst, src, totalBytes);
                                    for (int ei = 0; ei < elemCount; ei++)
                                        RewriteRefsAt(dst + (long)ei * et.ValueSize, et.ValueSize, et, entityMap, blobDict, blobs);
                                }
                            }
                            bPayloads[k] = raw;
                        }

                        entityPayloads.Add(new EntityPayload
                        {
                            ArchetypeIndex = archIndex,
                            Name = eName,
                            EnableBits = enBits,
                            ComponentPayloads = cPayloads,
                            BufferCounts = bCounts,
                            BufferPayloads = bPayloads
                        });
                    }
                }

                return WriteBinary(types, blobs, sharedValues, archetypes, chunkEntries, entityPayloads);
            }
            finally
            {
                chunks.Dispose();
            }
        }

        private static byte[] ReadSharedBytes(EntityManager em, ArchetypeChunk chunk, ExportType et)
        {
            if ((et.Flags & FlagZeroSized) != 0 || et.ValueSize <= 0)
                return Array.Empty<byte>();
            DynamicSharedComponentTypeHandle h = em.GetDynamicSharedComponentTypeHandle(ComponentType.ReadOnly(et.UnityType.TypeIndex));
            void* ptr = chunk.GetDynamicSharedComponentDataAddress(ref h);
            var raw = new byte[et.ValueSize];
            if (ptr != null)
            {
                fixed (byte* dst = raw)
                    UnsafeUtility.MemCpy(dst, ptr, et.ValueSize);
            }
            return raw;
        }

        private static byte[] ReadChunkComponentBytes(EntityManager em, ArchetypeChunk chunk, ExportType et)
        {
            if ((et.Flags & FlagZeroSized) != 0 || et.ValueSize <= 0)
                return Array.Empty<byte>();
            MethodInfo generic = typeof(FrentSceneExporter).GetMethod(nameof(ReadChunkComponentBytesGeneric), BindingFlags.NonPublic | BindingFlags.Static);
            MethodInfo closed = generic.MakeGenericMethod(et.ManagedType);
            return (byte[])closed.Invoke(null, new object[] { em, chunk });
        }

        private static byte[] ReadChunkComponentBytesGeneric<T>(EntityManager em, ArchetypeChunk chunk) where T : unmanaged, IComponentData
        {
            T value = em.GetChunkComponentData<T>(chunk);
            var raw = new byte[sizeof(T)];
            fixed (byte* dst = raw)
                *(T*)dst = value;
            return raw;
        }

        private static int InternShared(Dictionary<SharedKey, int> dict, List<SharedEntry> list, int typeIdx, byte[] raw)
        {
            var key = new SharedKey(typeIdx, raw);
            int idx;
            if (dict.TryGetValue(key, out idx)) return idx;
            idx = list.Count;
            list.Add(new SharedEntry { TypeIndex = typeIdx, RawBytes = raw });
            dict[key] = idx;
            return idx;
        }

        private static ExportType GetOrAddType(
            Dictionary<ComponentKey, ExportType> dict,
            List<ExportType> list,
            ComponentType ct,
            TypeManager.TypeInfo info,
            Type managedType)
        {
            var key = new ComponentKey(ct.TypeIndex.Value, ct.IsChunkComponent);
            ExportType existing;
            if (dict.TryGetValue(key, out existing)) return existing;

            byte cat;
            int valueSize;
            byte flags = 0;
            if (ct.IsChunkComponent)
            {
                cat = CategoryChunk;
                valueSize = info.TypeSize;
                if (valueSize <= 0) flags |= FlagZeroSized;
            }
            else if (info.Category == TypeManager.TypeCategory.BufferData)
            {
                cat = CategoryBuffer;
                valueSize = info.ElementSize;
                if (info.EnableableType) flags |= FlagEnableable;
            }
            else if (info.Category == TypeManager.TypeCategory.ISharedComponentData)
            {
                cat = CategoryShared;
                valueSize = info.TypeSize;
                if (valueSize <= 0) flags |= FlagZeroSized;
            }
            else
            {
                cat = CategoryComponent;
                valueSize = info.IsZeroSized ? 0 : info.TypeSize;
                if (info.IsZeroSized) flags |= FlagZeroSized;
                if (info.EnableableType) flags |= FlagEnableable;
            }

            if (TypeManager.IsCleanupComponent(ct.TypeIndex) || TypeManager.IsCleanupSharedComponent(ct.TypeIndex))
                flags |= FlagCleanup;

            var entityOffsets = new List<int>();
            var blobOffsets = new List<BlobOffsetInfo>();
            if (valueSize > 0)
                DiscoverOffsets(managedType, valueSize, entityOffsets, blobOffsets);
            entityOffsets.Sort();
            blobOffsets.Sort((a, b) => a.Offset.CompareTo(b.Offset));
            var rawBlobOffsets = new int[blobOffsets.Count];
            for (int i = 0; i < rawBlobOffsets.Length; i++) rawBlobOffsets[i] = blobOffsets[i].Offset;

            var et = new ExportType
            {
                Index = list.Count,
                ManagedType = managedType,
                UnityType = ct,
                Info = info,
                Category = cat,
                Flags = flags,
                ValueSize = valueSize,
                EntityOffsets = entityOffsets.ToArray(),
                BlobOffsets = blobOffsets.ToArray(),
                RawBlobOffsets = rawBlobOffsets
            };
            list.Add(et);
            dict[key] = et;
            return et;
        }

        private static void DiscoverOffsets(Type rootType, int valueSize, List<int> entityOffsets, List<BlobOffsetInfo> blobOffsets)
        {
            var ePaths = new List<FieldInfo[]>();
            var bPaths = new List<(FieldInfo[] Path, int RootSize)>();
            CollectFieldPaths(rootType, new List<FieldInfo>(), ePaths, bPaths, 0);

            for (int i = 0; i < ePaths.Count; i++)
            {
                object boxed = Activator.CreateInstance(rootType);
                Entity sentinel = default;
                *(int*)&sentinel = 0x5EAD1234;
                *((int*)&sentinel + 1) = 0x7A5EBEEF;
                SetFieldPath(boxed, ePaths[i], 0, sentinel);
                IntPtr mem = Marshal.AllocHGlobal(valueSize);
                try
                {
                    Marshal.StructureToPtr(boxed, mem, false);
                    byte* p = (byte*)mem;
                    for (int o = 0; o + 8 <= valueSize; o++)
                    {
                        if (*(int*)(p + o) == 0x5EAD1234 && *(int*)(p + o + 4) == 0x7A5EBEEF)
                        {
                            entityOffsets.Add(o);
                            break;
                        }
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(mem);
                }
            }

            for (int i = 0; i < bPaths.Count; i++)
            {
                FieldInfo[] path = bPaths[i].Path;
                Type blobRefType = path[path.Length - 1].FieldType;
                object boxed = Activator.CreateInstance(rootType);
                object sentinel = CreateSentinelBlobRef(blobRefType, 0x5B10B0A712345678UL);
                SetFieldPath(boxed, path, 0, sentinel);
                IntPtr mem = Marshal.AllocHGlobal(valueSize);
                try
                {
                    Marshal.StructureToPtr(boxed, mem, false);
                    byte* p = (byte*)mem;
                    for (int o = 0; o + 8 <= valueSize; o++)
                    {
                        if (*(ulong*)(p + o) == 0x5B10B0A712345678UL)
                        {
                            blobOffsets.Add(new BlobOffsetInfo(o, bPaths[i].RootSize));
                            break;
                        }
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(mem);
                }
            }
        }

        private static object CreateSentinelBlobRef(Type blobRefType, ulong sentinel)
        {
            object box = Activator.CreateInstance(blobRefType);
            FieldInfo dataField = blobRefType.GetField("m_data", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (dataField != null)
            {
                object dataBox = Activator.CreateInstance(dataField.FieldType);
                FieldInfo unionField = dataField.FieldType.GetField("m_Align8Union", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (unionField != null)
                {
                    unionField.SetValue(dataBox, unchecked((long)sentinel));
                    dataField.SetValue(box, dataBox);
                    return box;
                }
                FieldInfo ptrField = dataField.FieldType.GetField("m_Ptr", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (ptrField != null)
                {
                    ptrField.SetValue(dataBox, Pointer.Box((void*)sentinel, typeof(byte*)));
                    dataField.SetValue(box, dataBox);
                    return box;
                }
            }
            throw new InvalidOperationException("Could not determine BlobAssetReference field layout for " + blobRefType.FullName);
        }

        private static void CollectFieldPaths(
            Type type,
            List<FieldInfo> prefix,
            List<FieldInfo[]> entityPaths,
            List<(FieldInfo[] Path, int RootSize)> blobPaths,
            int depth)
        {
            if (depth > 16) return;
            FieldInfo[] fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            for (int i = 0; i < fields.Length; i++)
            {
                FieldInfo f = fields[i];
                Type ft = f.FieldType;
                if (ft == typeof(Entity))
                {
                    prefix.Add(f);
                    entityPaths.Add(prefix.ToArray());
                    prefix.RemoveAt(prefix.Count - 1);
                }
                else if (ft.IsGenericType && ft.GetGenericTypeDefinition() == typeof(global::Unity.Entities.BlobAssetReference<>))
                {
                    Type rootArg = ft.GetGenericArguments()[0];
                    int rootSize = UnsafeUtility.SizeOf(rootArg);
                    prefix.Add(f);
                    blobPaths.Add((prefix.ToArray(), rootSize));
                    prefix.RemoveAt(prefix.Count - 1);
                }
                else if (ft.IsValueType && !ft.IsPrimitive && !ft.IsEnum && !ft.IsPointer)
                {
                    prefix.Add(f);
                    CollectFieldPaths(ft, prefix, entityPaths, blobPaths, depth + 1);
                    prefix.RemoveAt(prefix.Count - 1);
                }
            }
        }

        private static void SetFieldPath(object target, FieldInfo[] path, int i, object value)
        {
            if (i == path.Length - 1)
            {
                path[i].SetValue(target, value);
                return;
            }
            object inner = path[i].GetValue(target);
            SetFieldPath(inner, path, i + 1, value);
            path[i].SetValue(target, inner);
        }

        private static void RewriteRefs(
            byte[] raw,
            ExportType et,
            Dictionary<Entity, int> entityMap,
            Dictionary<IntPtr, int> blobDict,
            List<BlobEntry> blobs)
        {
            if (raw.Length == 0 || (et.EntityOffsets.Length == 0 && et.BlobOffsets.Length == 0))
                return;
            fixed (byte* p = raw)
                RewriteRefsAt(p, raw.Length, et, entityMap, blobDict, blobs);
        }

        private static void RewriteRefsAt(
            byte* p,
            int size,
            ExportType et,
            Dictionary<Entity, int> entityMap,
            Dictionary<IntPtr, int> blobDict,
            List<BlobEntry> blobs)
        {
            for (int i = 0; i < et.EntityOffsets.Length; i++)
            {
                int off = et.EntityOffsets[i];
                if (off < 0 || off + 8 > size) continue;
                Entity e = *(Entity*)(p + off);
                int mapped;
                if (e != Entity.Null && entityMap.TryGetValue(e, out mapped))
                {
                    *(int*)(p + off) = mapped;
                    *(int*)(p + off + 4) = RemapEntityVersion;
                }
                else
                {
                    *(int*)(p + off) = -1;
                    *(int*)(p + off + 4) = NullEntityVersion;
                }
            }

            for (int i = 0; i < et.BlobOffsets.Length; i++)
            {
                BlobOffsetInfo bi = et.BlobOffsets[i];
                if (bi.Offset < 0 || bi.Offset + 8 > size) continue;
                byte* blobPtr = *(byte**)(p + bi.Offset);
                if (blobPtr == null)
                {
                    *(ulong*)(p + bi.Offset) = NullBlobSentinel;
                    continue;
                }
                var key = (IntPtr)blobPtr;
                int blobIdx;
                if (!blobDict.TryGetValue(key, out blobIdx))
                {
                    byte* header = blobPtr - UnityBlobHeaderSize;
                    int length = *(int*)(header + 8);
                    ulong hash = *(ulong*)(header + 16);
                    var payload = new byte[length];
                    if (length > 0)
                    {
                        fixed (byte* dst = payload)
                            UnsafeUtility.MemCpy(dst, blobPtr, length);
                    }
                    blobIdx = blobs.Count;
                    blobs.Add(new BlobEntry { Hash = hash, RootSize = bi.RootSize, Payload = payload });
                    blobDict[key] = blobIdx;
                }
                *(ulong*)(p + bi.Offset) = (ulong)blobIdx;
            }
        }

        private static byte[] WriteBinary(
            List<ExportType> types,
            List<BlobEntry> blobs,
            List<SharedEntry> sharedValues,
            List<ArchetypeEntry> archetypes,
            List<ChunkEntry> chunks,
            List<EntityPayload> entities)
        {
            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
            {
                bw.Write(FormatMagic);
                bw.Write(FormatVersion);
                bw.Write(types.Count);
                bw.Write(blobs.Count);
                bw.Write(sharedValues.Count);
                bw.Write(archetypes.Count);
                bw.Write(chunks.Count);
                bw.Write(entities.Count);

                for (int i = 0; i < types.Count; i++)
                {
                    ExportType et = types[i];
                    bw.Write(et.ManagedType.FullName ?? et.ManagedType.Name);
                    bw.Write(et.Category);
                    bw.Write(et.Flags);
                    bw.Write(et.ValueSize);
                    bw.Write(et.EntityOffsets.Length);
                    for (int k = 0; k < et.EntityOffsets.Length; k++) bw.Write(et.EntityOffsets[k]);
                    bw.Write(et.RawBlobOffsets.Length);
                    for (int k = 0; k < et.RawBlobOffsets.Length; k++) bw.Write(et.RawBlobOffsets[k]);
                }

                for (int i = 0; i < blobs.Count; i++)
                {
                    BlobEntry be = blobs[i];
                    bw.Write(be.Hash);
                    bw.Write(be.RootSize);
                    bw.Write(be.Payload.Length);
                    if (be.Payload.Length > 0) bw.Write(be.Payload);
                }

                for (int i = 0; i < sharedValues.Count; i++)
                {
                    SharedEntry se = sharedValues[i];
                    bw.Write(se.TypeIndex);
                    bw.Write(se.RawBytes.Length);
                    if (se.RawBytes.Length > 0) bw.Write(se.RawBytes);
                }

                for (int i = 0; i < archetypes.Count; i++)
                {
                    ArchetypeEntry ae = archetypes[i];
                    bw.Write(ae.TypeIndices.Count);
                    for (int k = 0; k < ae.TypeIndices.Count; k++) bw.Write(ae.TypeIndices[k]);
                    bw.Write(ae.SharedValueIndices.Count);
                    for (int k = 0; k < ae.SharedValueIndices.Count; k++) bw.Write(ae.SharedValueIndices[k]);
                }

                for (int i = 0; i < chunks.Count; i++)
                {
                    ChunkEntry ce = chunks[i];
                    bw.Write(ce.ArchetypeIndex);
                    bw.Write(ce.ChunkTypeIndices.Count);
                    for (int k = 0; k < ce.ChunkTypeIndices.Count; k++)
                    {
                        bw.Write(ce.ChunkTypeIndices[k]);
                        byte[] raw = ce.ChunkPayloads[k];
                        bw.Write(raw.Length);
                        if (raw.Length > 0) bw.Write(raw);
                    }
                    bw.Write(ce.EntityIndices.Count);
                    for (int k = 0; k < ce.EntityIndices.Count; k++) bw.Write(ce.EntityIndices[k]);
                }

                for (int i = 0; i < entities.Count; i++)
                {
                    EntityPayload ep = entities[i];
                    bw.Write(ep.ArchetypeIndex);
                    bw.Write(ep.Name);
                    for (int k = 0; k < ep.EnableBits.Length; k++) bw.Write(ep.EnableBits[k] ? (byte)1 : (byte)0);
                    for (int k = 0; k < ep.ComponentPayloads.Length; k++)
                    {
                        byte[] raw = ep.ComponentPayloads[k];
                        bw.Write(raw.Length);
                        if (raw.Length > 0) bw.Write(raw);
                    }
                    for (int k = 0; k < ep.BufferCounts.Length; k++)
                    {
                        bw.Write(ep.BufferCounts[k]);
                        byte[] raw = ep.BufferPayloads[k];
                        bw.Write(raw.Length);
                        if (raw.Length > 0) bw.Write(raw);
                    }
                }

                bw.Flush();
                return ms.ToArray();
            }
        }
    }
}
