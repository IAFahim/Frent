using System;

namespace Frent.Native
{
    public unsafe partial struct NativeWorld
    {
        public static NativeWorld Create(int initialEntityCapacity, NativeAllocator allocator) => throw new NotImplementedException();
    }

    public unsafe partial struct EntityCommandBuffer
    {
        public unsafe struct ParallelWriter
        {
            private void* data;

            public Entity CreateEntity(int sortKey, Archetype archetype) => throw new NotImplementedException();
            public void DestroyEntity(int sortKey, Entity e) => throw new NotImplementedException();
            public void AddComponent<T>(int sortKey, Entity e, ComponentType type, in T value) where T : unmanaged => throw new NotImplementedException();
            public void RemoveComponent(int sortKey, Entity e, ComponentType type) => throw new NotImplementedException();
            public void SetComponent<T>(int sortKey, Entity e, ComponentType type, in T value) where T : unmanaged => throw new NotImplementedException();
        }
    }
}
