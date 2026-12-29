using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Frent.Native;
using Unity.Collections;
using Unity.Jobs;
using JobHandle = Unity.Jobs.JobHandle;

namespace Unity.Entities
{
    public enum PlaybackPolicy
    {
        SinglePlayback = 0,
        MultiPlayback = 1
    }

    public unsafe struct EntityCommandBuffer : IDisposable
    {
        internal Frent.Native.EntityCommandBuffer Inner;
        private readonly PlaybackPolicy _policy;
        private byte _playedBack;

        public EntityCommandBuffer(Allocator allocator, PlaybackPolicy playbackPolicy = PlaybackPolicy.SinglePlayback)
        {
            Inner = Frent.Native.EntityCommandBuffer.Create(NativeAllocator.Default);
            _policy = playbackPolicy;
            _playedBack = 0;
        }

        internal EntityCommandBuffer(Frent.Native.EntityCommandBuffer inner)
        {
            Inner = inner;
            _policy = PlaybackPolicy.SinglePlayback;
            _playedBack = 0;
        }

        public readonly bool IsCreated => Inner.IsCreated;
        public readonly bool IsEmpty => Inner.IsEmpty;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly Entity CreateEntity() => Entity.FromNative(EcbOps.WriteCreateEmpty(Inner._data, 0, 0));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly Entity CreateEntity(EntityArchetype archetype) => Entity.FromNative(Inner.CreateEntity(archetype.Native));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly Entity Instantiate(Entity entity) => Entity.FromNative(Inner.Instantiate(entity.ToNative()));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly void DestroyEntity(Entity entity) => Inner.DestroyEntity(entity.ToNative());

        public readonly void DestroyEntity(NativeArray<Entity> entities)
        {
            for (int i = 0; i < entities.Length; i++) Inner.DestroyEntity(entities[i].ToNative());
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly void AddComponent<T>(Entity entity) where T : unmanaged, IComponentData
        {
            T v = default;
            Inner.AddComponent(entity.ToNative(), in v);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly void AddComponent<T>(Entity entity, T component) where T : unmanaged, IComponentData
            => Inner.AddComponent(entity.ToNative(), in component);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly void SetComponent<T>(Entity entity, T component) where T : unmanaged, IComponentData
            => Inner.SetComponent(entity.ToNative(), in component);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly void RemoveComponent<T>(Entity entity) where T : unmanaged
            => Inner.RemoveComponent<T>(entity.ToNative());

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly void SetComponentEnabled<T>(Entity entity, bool value) where T : unmanaged, IEnableableComponent
            => Inner.SetComponentEnabled<T>(entity.ToNative(), value);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly void AddSharedComponent<T>(Entity entity, T component) where T : unmanaged, ISharedComponentData
            => Inner.AddSharedComponent(entity.ToNative(), component);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly void SetSharedComponent<T>(Entity entity, T component) where T : unmanaged, ISharedComponentData
            => Inner.SetSharedComponent(entity.ToNative(), component);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly DynamicBuffer<T> AddBuffer<T>(Entity entity) where T : unmanaged, IBufferElementData
        {
            Frent.Native.Entity ne = entity.ToNative();
            Inner.AddBuffer<T>(ne);
            StagedBuffer* sb = EcbOps.WriteStagedBuffer<T>(Inner._data, 0, 0, ne, ComponentType<T>.Value, isSet: false);
            return new DynamicBuffer<T>(new Frent.Native.DynamicBuffer<T>(&sb->Header, (WorldData*)Inner._data, BufferHeader.Size));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly void AppendToBuffer<T>(Entity entity, T element) where T : unmanaged, IBufferElementData
            => Inner.AppendToBuffer(entity.ToNative(), in element);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly DynamicBuffer<T> SetBuffer<T>(Entity entity) where T : unmanaged, IBufferElementData
        {
            StagedBuffer* sb = EcbOps.WriteStagedBuffer<T>(Inner._data, 0, 0, entity.ToNative(), ComponentType<T>.Value, isSet: true);
            return new DynamicBuffer<T>(new Frent.Native.DynamicBuffer<T>(&sb->Header, (WorldData*)Inner._data, BufferHeader.Size));
        }

        public readonly void AddComponent<T>(NativeArray<Entity> entities) where T : unmanaged, IComponentData
        {
            T v = default;
            for (int i = 0; i < entities.Length; i++) Inner.AddComponent(entities[i].ToNative(), in v);
        }

        public readonly void RemoveComponent<T>(NativeArray<Entity> entities) where T : unmanaged
        {
            for (int i = 0; i < entities.Length; i++) Inner.RemoveComponent<T>(entities[i].ToNative());
        }

        public readonly void DestroyEntity(EntityQuery query)
        {
            using NativeArray<Entity> arr = query.ToEntityArray(Allocator.Temp);
            DestroyEntity(arr);
        }

        public readonly void AddComponent<T>(EntityQuery query) where T : unmanaged, IComponentData
        {
            using NativeArray<Entity> arr = query.ToEntityArray(Allocator.Temp);
            AddComponent<T>(arr);
        }

        public readonly void RemoveComponent<T>(EntityQuery query) where T : unmanaged
        {
            using NativeArray<Entity> arr = query.ToEntityArray(Allocator.Temp);
            RemoveComponent<T>(arr);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly ParallelWriter AsParallelWriter() => new ParallelWriter(Inner.AsParallelWriter());

        public void Playback(EntityManager entityManager)
        {
            if (_policy == PlaybackPolicy.SinglePlayback && _playedBack != 0)
                throw new InvalidOperationException("EntityCommandBuffer created with SinglePlayback cannot be played back more than once.");
            entityManager.CompleteAllTrackedJobs();
            NativeWorld w = entityManager.NativeWorld;
            EcbOps.Playback(Inner._data, w._data, reset: _policy == PlaybackPolicy.SinglePlayback);
            _playedBack = 1;
        }

        public void Dispose() => Inner.Dispose();

        public JobHandle Dispose(JobHandle inputDeps)
        {
            if (!Inner.IsCreated) return inputDeps;
            Frent.Native.EntityCommandBuffer inner = Inner;
            Inner = default;
            return new DisposeEcbJob { Buffer = inner }.Schedule(inputDeps);
        }

        private struct DisposeEcbJob : IJob
        {
            public Frent.Native.EntityCommandBuffer Buffer;
            public void Execute() => Buffer.Dispose();
        }

        public readonly unsafe struct ParallelWriter
        {
            internal readonly Frent.Native.EntityCommandBuffer.ParallelWriter Inner;

            internal ParallelWriter(Frent.Native.EntityCommandBuffer.ParallelWriter inner) => Inner = inner;

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public Entity CreateEntity(int sortKey) => Entity.FromNative(EcbOps.WriteCreateEmpty(Inner._data, Inner.Slot(sortKey), sortKey));

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public Entity CreateEntity(int sortKey, EntityArchetype archetype) => Entity.FromNative(Inner.CreateEntity(sortKey, archetype.Native));

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public Entity Instantiate(int sortKey, Entity entity) => Entity.FromNative(Inner.Instantiate(sortKey, entity.ToNative()));

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void DestroyEntity(int sortKey, Entity entity) => Inner.DestroyEntity(sortKey, entity.ToNative());

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void AddComponent<T>(int sortKey, Entity entity) where T : unmanaged, IComponentData
                => Inner.AddComponent(sortKey, entity.ToNative(), ComponentType<T>.Value, default(T));

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void AddComponent<T>(int sortKey, Entity entity, T component) where T : unmanaged, IComponentData
                => Inner.AddComponent(sortKey, entity.ToNative(), ComponentType<T>.Value, in component);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void AddComponent<T>(int sortKey, Entity entity, Frent.Native.ComponentType type, in T component) where T : unmanaged
                => Inner.AddComponent(sortKey, entity.ToNative(), type, in component);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void SetComponent<T>(int sortKey, Entity entity, T component) where T : unmanaged, IComponentData
                => Inner.SetComponent(sortKey, entity.ToNative(), ComponentType<T>.Value, in component);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void SetComponent<T>(int sortKey, Entity entity, Frent.Native.ComponentType type, in T component) where T : unmanaged
                => Inner.SetComponent(sortKey, entity.ToNative(), type, in component);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void RemoveComponent<T>(int sortKey, Entity entity) where T : unmanaged
                => Inner.RemoveComponent(sortKey, entity.ToNative(), ComponentType<T>.Value);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void RemoveComponent(int sortKey, Entity entity, ComponentType type)
                => Inner.RemoveComponent(sortKey, entity.ToNative(), type.Native);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void SetComponentEnabled<T>(int sortKey, Entity entity, bool value) where T : unmanaged, IEnableableComponent
                => Inner.SetComponentEnabled(sortKey, entity.ToNative(), ComponentType<T>.Value, value);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public DynamicBuffer<T> AddBuffer<T>(int sortKey, Entity entity) where T : unmanaged, IBufferElementData
            {
                Frent.Native.Entity ne = entity.ToNative();
                int slot = Inner.Slot(sortKey);
                Inner.AddBuffer(sortKey, ne, ComponentType<T>.Value);
                StagedBuffer* sb = EcbOps.WriteStagedBuffer<T>(Inner._data, slot, sortKey, ne, ComponentType<T>.Value, isSet: false);
                return new DynamicBuffer<T>(new Frent.Native.DynamicBuffer<T>(&sb->Header, (WorldData*)Inner._data, BufferHeader.Size));
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public DynamicBuffer<T> SetBuffer<T>(int sortKey, Entity entity) where T : unmanaged, IBufferElementData
            {
                int slot = Inner.Slot(sortKey);
                StagedBuffer* sb = EcbOps.WriteStagedBuffer<T>(Inner._data, slot, sortKey, entity.ToNative(), ComponentType<T>.Value, isSet: true);
                return new DynamicBuffer<T>(new Frent.Native.DynamicBuffer<T>(&sb->Header, (WorldData*)Inner._data, BufferHeader.Size));
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void AppendToBuffer<T>(int sortKey, Entity entity, T element) where T : unmanaged, IBufferElementData
                => Inner.AppendToBuffer(sortKey, entity.ToNative(), ComponentType<T>.Value, in element);
        }
    }

    internal sealed class EcbBucket : IDisposable
    {
        public readonly List<Frent.Native.EntityCommandBuffer> Buffers = new List<Frent.Native.EntityCommandBuffer>();
        public JobHandle PendingHandles;

        public Frent.Native.EntityCommandBuffer CreateBuffer()
        {
            var ecb = Frent.Native.EntityCommandBuffer.Create(NativeAllocator.Default);
            Buffers.Add(ecb);
            return ecb;
        }

        public void AddJobHandleForProducer(JobHandle handle)
            => PendingHandles = JobHandle.CombineDependencies(PendingHandles, handle);

        public void Playback(EntityManager em)
        {
            PendingHandles.Complete();
            PendingHandles = default;
            if (Buffers.Count == 0) return;
            NativeWorld w = em.NativeWorld;
            for (int i = 0; i < Buffers.Count; i++)
            {
                Frent.Native.EntityCommandBuffer b = Buffers[i];
                b.Playback(ref w);
                b.Dispose();
            }
            Buffers.Clear();
        }

        public void Dispose()
        {
            PendingHandles.Complete();
            for (int i = 0; i < Buffers.Count; i++) Buffers[i].Dispose();
            Buffers.Clear();
        }
    }

    public abstract class EntityCommandBufferSystem
    {
        internal EcbBucket Bucket { get; } = new EcbBucket();

        public EntityCommandBuffer CreateCommandBuffer() => new EntityCommandBuffer(Bucket.CreateBuffer());

        public void AddJobHandleForProducer(JobHandle producerDependency)
            => Bucket.AddJobHandleForProducer(producerDependency);

        internal void Playback(EntityManager em) => Bucket.Playback(em);
    }

    internal static class EcbSingletonHelper
    {
        public static EntityCommandBuffer CreateFromSlot(WorldUnmanaged world, int slot)
            => new EntityCommandBuffer(world.World.GetEcbBucket(slot).CreateBuffer());
    }

    [UpdateInGroup(typeof(InitializationSystemGroup), OrderFirst = true)]
    public sealed class BeginInitializationEntityCommandBufferSystem : EntityCommandBufferSystem
    {
        public struct Singleton : IComponentData
        {
            public readonly EntityCommandBuffer CreateCommandBuffer(WorldUnmanaged world)
                => EcbSingletonHelper.CreateFromSlot(world, World.EcbBeginInit);
        }
    }

    [UpdateInGroup(typeof(InitializationSystemGroup), OrderLast = true)]
    public sealed class EndInitializationEntityCommandBufferSystem : EntityCommandBufferSystem
    {
        public struct Singleton : IComponentData
        {
            public readonly EntityCommandBuffer CreateCommandBuffer(WorldUnmanaged world)
                => EcbSingletonHelper.CreateFromSlot(world, World.EcbEndInit);
        }
    }

    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup), OrderFirst = true)]
    public sealed class BeginFixedStepSimulationEntityCommandBufferSystem : EntityCommandBufferSystem
    {
        public struct Singleton : IComponentData
        {
            public readonly EntityCommandBuffer CreateCommandBuffer(WorldUnmanaged world)
                => EcbSingletonHelper.CreateFromSlot(world, World.EcbBeginFixed);
        }
    }

    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup), OrderLast = true)]
    public sealed class EndFixedStepSimulationEntityCommandBufferSystem : EntityCommandBufferSystem
    {
        public struct Singleton : IComponentData
        {
            public readonly EntityCommandBuffer CreateCommandBuffer(WorldUnmanaged world)
                => EcbSingletonHelper.CreateFromSlot(world, World.EcbEndFixed);
        }
    }

    [UpdateInGroup(typeof(SimulationSystemGroup), OrderFirst = true)]
    public sealed class BeginSimulationEntityCommandBufferSystem : EntityCommandBufferSystem
    {
        public struct Singleton : IComponentData
        {
            public readonly EntityCommandBuffer CreateCommandBuffer(WorldUnmanaged world)
                => EcbSingletonHelper.CreateFromSlot(world, World.EcbBeginSim);
        }
    }

    [UpdateInGroup(typeof(SimulationSystemGroup), OrderLast = true)]
    public sealed class EndSimulationEntityCommandBufferSystem : EntityCommandBufferSystem
    {
        public struct Singleton : IComponentData
        {
            public readonly EntityCommandBuffer CreateCommandBuffer(WorldUnmanaged world)
                => EcbSingletonHelper.CreateFromSlot(world, World.EcbEndSim);
        }
    }

    [UpdateInGroup(typeof(PresentationSystemGroup), OrderFirst = true)]
    public sealed class BeginPresentationEntityCommandBufferSystem : EntityCommandBufferSystem
    {
        public struct Singleton : IComponentData
        {
            public readonly EntityCommandBuffer CreateCommandBuffer(WorldUnmanaged world)
                => EcbSingletonHelper.CreateFromSlot(world, World.EcbBeginPresentation);
        }
    }
}
