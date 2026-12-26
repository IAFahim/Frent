using Unity.Collections;
using Unity.Entities;

namespace Frent.Native.UnityBridge
{
    /// <summary>
    /// Plays Frent command buffers back at the end of the <see cref="SimulationSystemGroup"/>, as
    /// <see cref="EndSimulationEntityCommandBufferSystem"/> does for Unity's. The playback waits for the jobs of the Frent
    /// world, so you hand over no job handle. Get a buffer from
    /// <see cref="FrentEntitiesExtensions.CreateEndSimulationFrentCommandBuffer"/>.
    /// </summary>
    [DisableAutoCreation]
    [global::Unity.Entities.UpdateInGroup(typeof(SimulationSystemGroup), OrderLast = true)]
    public partial struct EndSimulationFrentCommandBufferSystem : global::Unity.Entities.ISystem
    {
        internal struct Pending : IComponentData
        {
            public NativeList<EntityCommandBuffer> Buffers;
        }

        NativeWorld frentWorld;
        NativeList<EntityCommandBuffer> pending;

        public void OnCreate(ref SystemState state)
        {
            // asked for here, so that the Frent world is created first and destroyed after this system
            frentWorld = state.World.GetOrCreateFrentWorld();
            pending = new NativeList<EntityCommandBuffer>(4, Allocator.Persistent);
            state.EntityManager.AddComponentData(state.SystemHandle, new Pending { Buffers = pending });
        }

        public void OnUpdate(ref SystemState state)
        {
            try
            {
                for (int i = 0; i < pending.Length; i++)
                    pending[i].Playback(ref frentWorld);
            }
            finally
            {
                DisposeAll();
            }
        }

        public void OnDestroy(ref SystemState state)
        {
            if (pending.Length > 0)
                frentWorld.CompleteAllJobs();
            DisposeAll();
            pending.Dispose();
        }

        void DisposeAll()
        {
            for (int i = 0; i < pending.Length; i++)
            {
                EntityCommandBuffer commands = pending[i];
                commands.Dispose();
            }
            pending.Clear();
        }
    }
}
