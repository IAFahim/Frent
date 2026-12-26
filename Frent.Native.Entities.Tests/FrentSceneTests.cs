using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using NUnit.Framework;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StudioFrentSceneTests
{
    public unsafe class FrentSceneTests
    {
        public struct SampleBlob
        {
            public int Magic;
            public BlobArray<int> Values;
            public BlobPtr<float> Scale;
            public BlobString Label;
        }

        public struct SampleData : IComponentData
        {
            public int Id;
            public Entity Target;
            public BlobAssetReference<SampleBlob> Blob;
            public FixedString64Bytes Name;
            public FixedList128Bytes<int> Numbers;
            public global::Unity.Entities.Hash128 Guid;
        }

        public struct SampleToggle : IComponentData, IEnableableComponent
        {
            public int Value;
        }

        [InternalBufferCapacity(2)]
        public struct SampleItem : IBufferElementData
        {
            public int Code;
            public Entity Owner;
            public BlobAssetReference<SampleBlob> Blob;
        }

        public struct SampleShared : ISharedComponentData, IEquatable<SampleShared>
        {
            public int Group;
            public bool Equals(SampleShared other) => Group == other.Group;
            public override int GetHashCode() => Group;
        }

        public struct SampleChunkMeta : IComponentData
        {
            public int ChunkTag;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct AlignProbe<T> where T : unmanaged
        {
            public byte Lead;
            public T Value;
        }

        [Test]
        public void FixedListLayoutsMatchUnity7AlignmentAndPadding()
        {
            Assert.That(sizeof(AlignProbe<FixedList32Bytes<byte>>) - sizeof(FixedList32Bytes<byte>), Is.EqualTo(8));
            Assert.That(sizeof(AlignProbe<FixedList64Bytes<int>>) - sizeof(FixedList64Bytes<int>), Is.EqualTo(8));
            Assert.That(sizeof(AlignProbe<FixedList128Bytes<int>>) - sizeof(FixedList128Bytes<int>), Is.EqualTo(8));
            Assert.That(sizeof(AlignProbe<FixedList512Bytes<long>>) - sizeof(FixedList512Bytes<long>), Is.EqualTo(8));
            Assert.That(sizeof(AlignProbe<FixedList4096Bytes<float4>>) - sizeof(FixedList4096Bytes<float4>), Is.EqualTo(8));
            Assert.That(sizeof(AlignProbe<Entity>) - sizeof(Entity), Is.EqualTo(8));

            FixedList128Bytes<byte> bytes = default;
            bytes.Add(0x5A);
            Assert.That(((byte*)&bytes)[2], Is.EqualTo(0x5A));
            Assert.That(bytes.Capacity, Is.EqualTo(126));

            FixedList128Bytes<int> ints = default;
            ints.Add(0x11223344);
            Assert.That(*(int*)((byte*)&ints + 4), Is.EqualTo(0x11223344));
            Assert.That(ints.Capacity, Is.EqualTo(31));

            FixedList128Bytes<long> longs = default;
            longs.Add(0x0102030405060708L);
            Assert.That(*(long*)((byte*)&longs + 8), Is.EqualTo(0x0102030405060708L));
            Assert.That(longs.Capacity, Is.EqualTo(15));
        }

        [Test]
        public void FrentSceneLoaderRestoresComponentsBuffersSharedChunkEnableablesPrefabsAndBlobsWithoutLeaks()
        {
            long liveBefore = UnsafeUtility.LiveBlocks;
            byte[] blobPayload;
            int blobRootSize = sizeof(SampleBlob);
            using (var bb = new BlobBuilder(Allocator.Temp))
            {
                ref SampleBlob root = ref bb.ConstructRoot<SampleBlob>();
                root.Magic = 777;
                BlobBuilderArray<int> arr = bb.Allocate(ref root.Values, 3);
                arr[0] = 10; arr[1] = 20; arr[2] = 30;
                ref float scale = ref bb.Allocate(ref root.Scale);
                scale = 2.5f;
                bb.AllocateString(ref root.Label, "hero");
                using BlobAssetReference<SampleBlob> bref = bb.CreateBlobAssetReference<SampleBlob>(Allocator.Temp);
                byte[] serialized = bref.Inner.Serialize();
                blobPayload = new byte[serialized.Length - global::Frent.Native.BlobHeader.SerializedHeader];
                Array.Copy(serialized, global::Frent.Native.BlobHeader.SerializedHeader, blobPayload, 0, blobPayload.Length);
            }

            byte[] sceneBytes = BuildSyntheticScene(blobPayload, blobRootSize);

            using var world = new World("SceneTest");
            using FrentSceneInstance scene = FrentSceneLoader.Load(world, sceneBytes);

            Assert.That(scene.Entities.Length, Is.EqualTo(2));
            Assert.That(scene.SkippedTypes, Is.EqualTo(new[] { "Unity.Rendering.FakeRenderTag" }));
            Entity e0 = scene.GetEntity("Player");
            Entity e1 = scene.GetEntity("SwordPrefab");
            Assert.That(world.EntityManager.Exists(e0), Is.True);
            Assert.That(world.EntityManager.Exists(e1), Is.True);

            SampleData d0 = world.EntityManager.GetComponentData<SampleData>(e0);
            Assert.That(d0.Id, Is.EqualTo(42));
            Assert.That(d0.Target, Is.EqualTo(e1));
            Assert.That(d0.Name.ToString(), Is.EqualTo("Hero"));
            Assert.That(d0.Numbers.Length, Is.EqualTo(2));
            Assert.That(d0.Numbers[0], Is.EqualTo(11));
            Assert.That(d0.Numbers[1], Is.EqualTo(22));
            Assert.That(d0.Guid, Is.EqualTo(new global::Unity.Entities.Hash128(1, 2, 3, 4)));
            Assert.That(d0.Blob.IsCreated, Is.True);
            Assert.That(d0.Blob.Value.Magic, Is.EqualTo(777));
            Assert.That(d0.Blob.Value.Values[2], Is.EqualTo(30));
            Assert.That(d0.Blob.Value.Scale.Value, Is.EqualTo(2.5f));
            Assert.That(d0.Blob.Value.Label.ToString(), Is.EqualTo("hero"));

            Assert.That(world.EntityManager.IsComponentEnabled<SampleToggle>(e0), Is.False);
            Assert.That(world.EntityManager.GetComponentData<SampleToggle>(e0).Value, Is.EqualTo(9));
            Assert.That(world.EntityManager.GetSharedComponent<SampleShared>(e0).Group, Is.EqualTo(7));
            Assert.That(world.EntityManager.GetChunkComponentData<SampleChunkMeta>(e0).ChunkTag, Is.EqualTo(99));

            DynamicBuffer<SampleItem> buf = world.EntityManager.GetBuffer<SampleItem>(e0);
            Assert.That(buf.Length, Is.EqualTo(4));
            Assert.That(buf[0].Code, Is.EqualTo(100));
            Assert.That(buf[3].Code, Is.EqualTo(103));
            Assert.That(buf[3].Owner, Is.EqualTo(e0));
            Assert.That(buf[3].Blob.Value.Magic, Is.EqualTo(777));

            Entity spawned = world.EntityManager.Instantiate(e1);
            Assert.That(world.EntityManager.HasComponent<Prefab>(spawned), Is.False);
            Assert.That(world.EntityManager.GetComponentData<LocalTransform>(spawned).Position.x, Is.EqualTo(5f));

            scene.Dispose();
            world.Dispose();
            Assert.That(UnsafeUtility.LiveBlocks, Is.EqualTo(liveBefore));
        }

        [Test]
        public void FrentSceneLoaderRejectsSizeMismatch()
        {
            using var ms = new MemoryStream();
            using (var bw = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
            {
                bw.Write(FrentSceneFormat.Magic);
                bw.Write(FrentSceneFormat.Version);
                bw.Write(1);
                bw.Write(0);
                bw.Write(0);
                bw.Write(0);
                bw.Write(0);
                bw.Write(0);
                bw.Write(typeof(SampleToggle).FullName!);
                bw.Write(FrentSceneFormat.CategoryComponent);
                bw.Write(FrentSceneFormat.FlagEnableable);
                bw.Write(sizeof(SampleToggle) + 4);
                bw.Write(0);
                bw.Write(0);
            }
            using var world = new World("MismatchTest");
            Assert.Throws<InvalidDataException>(() => FrentSceneLoader.Load(world, ms.ToArray()));
        }

        private static byte[] BuildSyntheticScene(byte[] blobPayload, int blobRootSize)
        {
            int dataSize = sizeof(SampleData);
            int targetOff = (int)Marshal.OffsetOf<SampleData>(nameof(SampleData.Target));
            int blobOff = (int)Marshal.OffsetOf<SampleData>(nameof(SampleData.Blob));
            int itemOwnerOff = (int)Marshal.OffsetOf<SampleItem>(nameof(SampleItem.Owner));
            int itemBlobOff = (int)Marshal.OffsetOf<SampleItem>(nameof(SampleItem.Blob));

            var d0 = new SampleData
            {
                Id = 42,
                Target = default,
                Blob = default,
                Name = "Hero",
                Guid = new global::Unity.Entities.Hash128(1, 2, 3, 4)
            };
            d0.Numbers.Add(11);
            d0.Numbers.Add(22);
            byte[] d0Bytes = StructBytes(d0);
            BitConverter.GetBytes(1).CopyTo(d0Bytes, targetOff);
            BitConverter.GetBytes(FrentSceneFormat.RemapEntityVersion).CopyTo(d0Bytes, targetOff + 4);
            BitConverter.GetBytes(0UL).CopyTo(d0Bytes, blobOff);

            var toggleBytes = StructBytes(new SampleToggle { Value = 9 });
            var sharedBytes = StructBytes(new SampleShared { Group = 7 });
            var chunkMetaBytes = StructBytes(new SampleChunkMeta { ChunkTag = 99 });
            var ltBytes = StructBytes(LocalTransform.FromPosition(5f, 1f, 0f));
            var bufRaw = new byte[4 * sizeof(SampleItem)];
            for (int i = 0; i < 4; i++)
            {
                byte[] item = StructBytes(new SampleItem { Code = 100 + i });
                BitConverter.GetBytes(0).CopyTo(item, itemOwnerOff);
                BitConverter.GetBytes(FrentSceneFormat.RemapEntityVersion).CopyTo(item, itemOwnerOff + 4);
                BitConverter.GetBytes(0UL).CopyTo(item, itemBlobOff);
                Array.Copy(item, 0, bufRaw, i * sizeof(SampleItem), item.Length);
            }
            var legRaw = new byte[sizeof(LinkedEntityGroup)];
            BitConverter.GetBytes(1).CopyTo(legRaw, 0);
            BitConverter.GetBytes(FrentSceneFormat.RemapEntityVersion).CopyTo(legRaw, 4);

            using var ms = new MemoryStream();
            using var bw = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true);
            bw.Write(FrentSceneFormat.Magic);
            bw.Write(FrentSceneFormat.Version);
            bw.Write(8);
            bw.Write(1);
            bw.Write(1);
            bw.Write(2);
            bw.Write(1);
            bw.Write(2);

            WriteType(bw, typeof(SampleData).FullName!, FrentSceneFormat.CategoryComponent, 0, dataSize, new[] { targetOff }, new[] { blobOff });
            WriteType(bw, typeof(SampleToggle).FullName!, FrentSceneFormat.CategoryComponent, FrentSceneFormat.FlagEnableable, sizeof(SampleToggle), Array.Empty<int>(), Array.Empty<int>());
            WriteType(bw, typeof(SampleItem).FullName!, FrentSceneFormat.CategoryBuffer, 0, sizeof(SampleItem), new[] { itemOwnerOff }, new[] { itemBlobOff });
            WriteType(bw, typeof(SampleShared).FullName!, FrentSceneFormat.CategoryShared, 0, sizeof(SampleShared), Array.Empty<int>(), Array.Empty<int>());
            WriteType(bw, typeof(SampleChunkMeta).FullName!, FrentSceneFormat.CategoryChunk, 0, sizeof(SampleChunkMeta), Array.Empty<int>(), Array.Empty<int>());
            WriteType(bw, typeof(Prefab).FullName!, FrentSceneFormat.CategoryComponent, FrentSceneFormat.FlagZeroSized, 0, Array.Empty<int>(), Array.Empty<int>());
            WriteType(bw, typeof(LinkedEntityGroup).FullName!, FrentSceneFormat.CategoryBuffer, 0, sizeof(LinkedEntityGroup), new[] { 0 }, Array.Empty<int>());
            WriteType(bw, typeof(LocalTransform).FullName!, FrentSceneFormat.CategoryComponent, 0, sizeof(LocalTransform), Array.Empty<int>(), Array.Empty<int>());
            WriteType(bw, "Unity.Rendering.FakeRenderTag", FrentSceneFormat.CategoryComponent, FrentSceneFormat.FlagZeroSized, 0, Array.Empty<int>(), Array.Empty<int>());

            long pos = ms.Position;
            ms.Position = 8;
            bw.Write(9);
            ms.Position = pos;

            bw.Write(12345UL);
            bw.Write(blobRootSize);
            bw.Write(blobPayload.Length);
            bw.Write(blobPayload);

            bw.Write(3);
            bw.Write(sharedBytes.Length);
            bw.Write(sharedBytes);

            bw.Write(6);
            bw.Write(0); bw.Write(1); bw.Write(2); bw.Write(3); bw.Write(4); bw.Write(8);
            bw.Write(1);
            bw.Write(0);

            bw.Write(3);
            bw.Write(5); bw.Write(6); bw.Write(7);
            bw.Write(0);

            bw.Write(0);
            bw.Write(1);
            bw.Write(4);
            bw.Write(chunkMetaBytes.Length);
            bw.Write(chunkMetaBytes);
            bw.Write(1);
            bw.Write(0);

            bw.Write(0);
            bw.Write("Player");
            bw.Write((byte)0);
            bw.Write(d0Bytes.Length); bw.Write(d0Bytes);
            bw.Write(toggleBytes.Length); bw.Write(toggleBytes);
            bw.Write(4);
            bw.Write(bufRaw.Length); bw.Write(bufRaw);

            bw.Write(1);
            bw.Write("SwordPrefab");
            bw.Write(ltBytes.Length); bw.Write(ltBytes);
            bw.Write(1);
            bw.Write(legRaw.Length); bw.Write(legRaw);

            return ms.ToArray();
        }

        private static void WriteType(BinaryWriter bw, string name, byte category, byte flags, int size, int[] eOff, int[] bOff)
        {
            bw.Write(name);
            bw.Write(category);
            bw.Write(flags);
            bw.Write(size);
            bw.Write(eOff.Length);
            for (int i = 0; i < eOff.Length; i++) bw.Write(eOff[i]);
            bw.Write(bOff.Length);
            for (int i = 0; i < bOff.Length; i++) bw.Write(bOff[i]);
        }

        private static byte[] StructBytes<T>(T value) where T : unmanaged
        {
            var bytes = new byte[sizeof(T)];
            fixed (byte* p = bytes) *(T*)p = value;
            return bytes;
        }
    }
}
