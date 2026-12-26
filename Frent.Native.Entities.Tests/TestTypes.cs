using Unity.Entities;
using Unity.Mathematics;

namespace UnityCompatTests
{
    public struct Pos : IComponentData
    {
        public float X;
        public float Y;
        public float Z;
    }

    public struct Vel : IComponentData
    {
        public float X;
        public float Y;
        public float Z;
    }

    public struct Acc : IComponentData { public float Value; }
    public struct Mass : IComponentData { public float Value; }
    public struct Health : IComponentData { public int Value; }
    public struct Score : IComponentData { public int Value; }
    public struct Energy : IComponentData { public float Value; }
    public struct MarkerA : IComponentData { }
    public struct MarkerB : IComponentData { }
    public struct Tiny : IComponentData { public int Value; }

    public struct ActiveFlag : IComponentData, IEnableableComponent
    {
        public int Weight;
    }

    public struct ActiveTag : IComponentData, IEnableableComponent
    {
    }

    [Unity.Entities.InternalBufferCapacity(4)]
    public struct IntElem : IBufferElementData
    {
        public int Value;
    }

    public struct TeamShared : ISharedComponentData
    {
        public int TeamId;
    }

    public struct BucketShared : ISharedComponentData
    {
        public int Bucket;
    }

    public struct CleanupTag : ICleanupComponentData
    {
        public int Token;
    }

    [Unity.Entities.InternalBufferCapacity(0)]
    public struct CleanupElem : ICleanupBufferElementData
    {
        public int Value;
    }

    public struct LinkHolder : IComponentData
    {
        public Entity Target;
    }

    public struct GameConfig : IComponentData
    {
        public float Gravity;
    }

    public struct ConfigBlob
    {
        public float Speed;
        public BlobArray<int> Levels;
        public BlobPtr<float3> Anchor;
        public BlobString Label;
    }

    public struct ConfigBlobRef : IComponentData
    {
        public BlobAssetReference<ConfigBlob> Value;
    }

    public struct OrderLog : IComponentData
    {
        public int Step;
        public int Sequence;
    }
}
