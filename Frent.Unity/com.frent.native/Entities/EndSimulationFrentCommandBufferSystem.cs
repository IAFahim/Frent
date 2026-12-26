using Unity.Collections;
using Unity.Entities;

namespace Frent.Native.UnityBridge
{
    /// <summary>
    /// Plays Frent command buffers back at the end of the <see cref="SimulationSystemGroup"/>, as
    /// <see cref="EndSimulationEntityCommandBufferSystem"/> does for Unity's. The playback waits for the jobs of the Frent
    /// world, so you hand over no job handle. It exists once <see cref="FrentEntitiesExtensions.GetOrCreateFrentWorld"/> was
    /// called. Get a buffer from its <see cref="Singleton"/>, in Burst code too:
    /// <code>
    /// var commands = SystemAPI.GetSingleton&lt;EndSimulationFrentCommandBufferSystem.Singleton&gt;().CreateCommandBuffer();
    /// </code>
    /// </summary>
    [DisableAutoCreation]
    [global::Unity.Entities.UpdateInGroup(typeof(SimulationSystemGroup), OrderLast = true)]
    public partial struct EndSimulationFrentCommandBufferSystem : global::Unity.Entities.ISystem
    {
        /// <summary>Makes the command buffers of this system.</summary>
        public struct Singleton : IComponentData
        {
            internal NativeWorld World;
            internal NativeList<EntityCommandBuffer> Pending;

            /// <summary>
            /// A buffer that is played back and disposed at the end of this frame's simulation. Record into it from jobs
            /// through <c>AsParallelWriter()</c>. Main thread.
            /// </summary>
            public EntityCommandBuffer CreateCommandBuffer()
            {
                EntityCommandBuffer commands = World.CreateCommandBuffer();
                Pending.Add(commands);
                return commands;
            }
        }

        NativeWorld frentWorld;
        NativeList<EntityCommandBuffer> pending;

        public void OnCreate(ref SystemState state)
        {
            frentWorld = FrentEntitiesExtensions.FrentWorldOf(state.World);
            pending = new NativeList<EntityCommandBuffer>(4, Allocator.Persistent);
            state.EntityManager.AddComponentData(state.SystemHandle, new Singleton { World = frentWorld, Pending = pending });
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
