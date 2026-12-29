using Unity.Entities;
using UnityTransforms = global::Unity.Transforms;
using FrentTransforms = global::Frent.Native.Transforms;

namespace Frent.Native.UnityBridge
{
    /// <summary>Frent worlds beside Unity's Entities in one project. Compiled only when the Entities package is installed.</summary>
    public static class FrentEntitiesExtensions
    {
        /// <summary>
        /// The Frent world that belongs to <paramref name="world"/>, made on the first call. It lives as long as the ECS
        /// world, and its jobs and frames follow the ECS world's systems (<see cref="FrentWorldSystem"/>). Main thread, for
        /// example in a system's <c>OnCreate</c>: <c>state.World.GetOrCreateFrentWorld()</c>.
        /// </summary>
        public static NativeWorld GetOrCreateFrentWorld(this World world)
        {
            GetOrAdd<EndSimulationFrentCommandBufferSystem, SimulationSystemGroup>(world);
            return FrentWorldOf(world);
        }

        /// <summary>The world alone. The command buffer system asks for it while it is created, so the world outlives that system.</summary>
        internal static NativeWorld FrentWorldOf(World world)
        {
            SystemHandle system = GetOrAdd<FrentWorldSystem, InitializationSystemGroup>(world);
            return world.EntityManager.GetComponentData<FrentWorldSingleton>(system).World;
        }

        /// <summary>
        /// A Frent command buffer that <see cref="EndSimulationFrentCommandBufferSystem"/> plays back and disposes at the end
        /// of this frame's simulation, for managed code. Burst code takes it from the system's <c>Singleton</c>.
        /// </summary>
        public static EntityCommandBuffer CreateEndSimulationFrentCommandBuffer(this World world)
        {
            SystemHandle system = GetOrAdd<EndSimulationFrentCommandBufferSystem, SimulationSystemGroup>(world);
            return world.EntityManager.GetComponentData<EndSimulationFrentCommandBufferSystem.Singleton>(system).CreateCommandBuffer();
        }

        static SystemHandle GetOrAdd<TSystem, TGroup>(World world)
            where TSystem : unmanaged, global::Unity.Entities.ISystem where TGroup : ComponentSystemGroup
        {
            SystemHandle system = world.GetExistingSystem<TSystem>();
            if (system != SystemHandle.Null)
                return system;
            system = world.CreateSystem<TSystem>();
            // a world without the standard groups (a test's, for example) updates the system itself
            TGroup group = world.GetExistingSystemManaged<TGroup>();
            if (group != null)
                group.AddSystemToUpdateList(system);
            return system;
        }

        /// <summary>The same transform for Unity's Entities.</summary>
        public static UnityTransforms.LocalTransform ToUnity(this FrentTransforms.LocalTransform transform)
            => UnityTransforms.LocalTransform.FromPositionRotationScale(transform.Position.ToUnity(), transform.Rotation.ToUnity(), transform.Scale);

        /// <summary>The same transform for Frent.</summary>
        public static FrentTransforms.LocalTransform ToFrent(this UnityTransforms.LocalTransform transform)
            => new FrentTransforms.LocalTransform { Position = transform.Position.ToFrent(), Rotation = transform.Rotation.ToFrent(), Scale = transform.Scale };
    }
}
