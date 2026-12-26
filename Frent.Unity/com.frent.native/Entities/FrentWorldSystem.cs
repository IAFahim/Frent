using Unity.Burst;
using Unity.Entities;

namespace Frent.Native.UnityBridge
{
    /// <summary>
    /// The Frent world of an ECS world, as a singleton component. A system that asks for it (<c>SystemAPI.GetSingletonRW</c>
    /// to write Frent components, <c>GetSingleton</c> to read them) gets the Frent jobs of the systems before it in
    /// <c>state.Dependency</c>, as it does for Unity's own components:
    /// <code>
    /// SystemAPI.GetSingletonRW&lt;FrentWorldSingleton&gt;();
    /// state.Dependency = new MoveJob().ScheduleParallel(units, state.Dependency);
    /// </code>
    /// It exists once <see cref="FrentEntitiesExtensions.GetOrCreateFrentWorld"/> was called.
    /// </summary>
    public struct FrentWorldSingleton : IComponentData
    {
        /// <summary>The world. Do not dispose it: the ECS world does.</summary>
        public NativeWorld World;
    }

    /// <summary>
    /// Owns the Frent world of an ECS world: creates it, starts each frame with every job of the last one done and a new
    /// version for change filters, and disposes it with the ECS world. Made by
    /// <see cref="FrentEntitiesExtensions.GetOrCreateFrentWorld"/>.
    /// </summary>
    [DisableAutoCreation, BurstCompile]
    [global::Unity.Entities.UpdateInGroup(typeof(InitializationSystemGroup), OrderFirst = true)]
    public partial struct FrentWorldSystem : global::Unity.Entities.ISystem
    {
        NativeWorld frentWorld;

        public void OnCreate(ref SystemState state)
        {
            frentWorld = FrentWorlds.Create(state.WorldUnmanaged.Name.ToString());
            state.EntityManager.AddComponentData(state.SystemHandle, new FrentWorldSingleton { World = frentWorld });
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            frentWorld.CompleteAllJobs();
            frentWorld.IncrementVersion();
        }

        public void OnDestroy(ref SystemState state)
        {
            if (frentWorld.IsCreated)
                frentWorld.Dispose();
        }
    }
}
