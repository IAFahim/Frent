using Frent.Native;
using NUnit.Framework;

namespace Frent.Native.Docs.Samples.Prefabs
{
    public struct Position { public float X, Y; }
    public struct Health { public int Value; }

    #region turret-type
    // A component that points at another entity. Register it so that copies point at copies.
    public struct Mount { public Entity Hull; }
    #endregion

    #region curve-type
    public struct CurveMeta { public bool Loop; }
    public struct Curve
    {
        public BlobArray<float> Keys;
        public BlobString Name;
        public BlobPtr<CurveMeta> Meta;
    }
    public struct UsesCurve { public BlobAssetReference<Curve> Curve; }   // a blob reference is a plain field
    #endregion

    public unsafe class PrefabSamples
    {
        [Test]
        public void Instantiate()
        {
            NativeWorld world = NativeWorld.Create();
            #region prefab
            Entity prefab = world.CreateEntity(new Position(), new Health { Value = 100 });
            world.AddComponent<Prefab>(prefab);       // queries skip it from now on

            Entity one = world.Instantiate(prefab);   // a copy without the Prefab tag
            Entity* some = stackalloc Entity[256];
            world.Instantiate(prefab, some, 256);     // a batch: whole chunk ranges at once
            world.Instantiate(prefab, 1000);          // a batch whose handles you do not need

            int live = world.Query().With<Health>().Build().CalculateEntityCount();   // 1257, not the prefab
            int withPrefab = world.Query().With<Health>()
                .WithOptions(QueryOptions.IncludePrefab).Build().CalculateEntityCount(); // 1258
            #endregion
            Assert.That(live, Is.EqualTo(1257));
            Assert.That(withPrefab, Is.EqualTo(1258));
            world.Dispose();
        }

        [Test]
        public void Groups()
        {
            NativeWorld world = NativeWorld.Create();
            #region group
            EntityReferences.Register<Mount>();       // once, before instantiating

            Entity hull = world.CreateEntity(new Position(), new Health { Value = 50 });
            Entity gun = world.CreateEntity(new Position { X = 1 }, new Mount { Hull = hull });
            world.AddComponent<Prefab>(hull);
            world.AddComponent<Prefab>(gun);

            DynamicBuffer<LinkedEntityGroup> group = world.AddBuffer<LinkedEntityGroup>(hull);
            group.Add(hull);                          // the root comes first
            group.Add(gun);

            Entity ship = world.Instantiate(hull);    // copies hull and gun
            Entity shipGun = world.GetBuffer<LinkedEntityGroup>(ship)[1].Value;
            Entity mountedOn = world.GetComponent<Mount>(shipGun).Hull;   // == ship, not hull

            world.DestroyEntity(ship);                // destroys the gun too
            #endregion
            Assert.That(mountedOn, Is.EqualTo(ship));
            Assert.That(world.Exists(shipGun), Is.False);
            world.Dispose();
        }

        [Test]
        public void Blobs()
        {
            NativeWorld world = NativeWorld.Create();
            #region blob
            var builder = new BlobBuilder(NativeAllocator.Default);
            ref Curve root = ref builder.ConstructRoot<Curve>();
            BlobBuilderArray<float> keys = builder.Allocate(ref root.Keys, 3);
            keys[0] = 0; keys[1] = 0.5f; keys[2] = 1;
            builder.AllocateString(ref root.Name, "fade");
            builder.Allocate(ref root.Meta).Loop = true;
            BlobAssetReference<Curve> blob = builder.CreateBlobAssetReference<Curve>(NativeAllocator.Default);
            builder.Dispose();

            Entity e = world.CreateEntity(new UsesCurve { Curve = blob });
            // Read through ref: the arrays store offsets relative to themselves, so never copy them out.
            float middle = world.GetComponent<UsesCurve>(e).Curve.Value.Keys[1];   // 0.5

            byte[] bytes = blob.Serialize();
            BlobAssetReference<Curve> copy = BlobAssetReference<Curve>.Deserialize(bytes);
            #endregion
            Assert.That(middle, Is.EqualTo(0.5f));
            Assert.That(copy.Value.Keys.Length, Is.EqualTo(3));
            Assert.That(copy.Value.Meta.Value.Loop, Is.True);
            world.Dispose();
            #region blob-dispose
            // A blob is not reference counted: its owner frees it once, after the last user is gone.
            blob.Dispose();
            copy.Dispose();
            #endregion
        }
    }
}
