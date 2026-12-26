using System;

namespace Unity.Entities
{
    public interface IQueryTypeParameter
    {
    }

    public interface IComponentData : IQueryTypeParameter
    {
    }

    public interface IEnableableComponent : global::Frent.Native.IEnableableComponent
    {
    }

    public interface IBufferElementData : global::Frent.Native.IBufferElementData
    {
    }

    public interface ISharedComponentData : IQueryTypeParameter, global::Frent.Native.ISharedComponentData
    {
    }

    public interface ICleanupComponentData : IComponentData, global::Frent.Native.ICleanupComponent
    {
    }

    public interface ICleanupBufferElementData : IBufferElementData, global::Frent.Native.ICleanupComponent
    {
    }

    [AttributeUsage(AttributeTargets.Struct)]
    public sealed class InternalBufferCapacityAttribute : Attribute
    {
        public int Capacity { get; }
        public InternalBufferCapacityAttribute(int capacity) => Capacity = capacity;
    }

    [AttributeUsage(AttributeTargets.Struct)]
    public sealed class MaximumChunkCapacityAttribute : Attribute
    {
        public int Capacity { get; }
        public MaximumChunkCapacityAttribute(int capacity) => Capacity = capacity;
    }

    public struct Prefab : IComponentData
    {
    }

    public struct Disabled : IComponentData
    {
    }

    [InternalBufferCapacity(8)]
    public struct LinkedEntityGroup : IBufferElementData
    {
        public Entity Value;
    }

    public struct RequestEntityPrefabLoaded : IComponentData
    {
    }

    internal struct ChunkComponentMarker<T> where T : unmanaged, IComponentData
    {
    }
}
