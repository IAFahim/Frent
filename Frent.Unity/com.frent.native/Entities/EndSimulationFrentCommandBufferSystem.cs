using System.Collections.Generic;
using Unity.Entities;

namespace Frent.Native.UnityBridge
{
    /// <summary>
    /// Plays Frent command buffers back at the end of the <see cref="SimulationSystemGroup"/>, as
    /// <see cref="EndSimulationEntityCommandBufferSystem"/> does for Unity's. The playback waits for the jobs of the Frent
    /// world, so you hand over no job handle.
    /// </summary>
    [DisableAutoCreation]
    [global::Unity.Entities.UpdateInGroup(typeof(SimulationSystemGroup), OrderLast = true)]
    public sealed partial class EndSimulationFrentCommandBufferSystem : SystemBase
    {
        readonly List<EntityCommandBuffer> pending = new List<EntityCommandBuffer>();

        /// <summary>A command buffer that is played back, then disposed, at the end of this frame's simulation.</summary>
        public EntityCommandBuffer CreateCommandBuffer()
        {
            EntityCommandBuffer commands = World.GetOrCreateFrentWorld().CreateCommandBuffer();
            pending.Add(commands);
            return commands;
        }

        protected override void OnUpdate()
        {
            if (pending.Count == 0)
                return;
            NativeWorld world = World.GetOrCreateFrentWorld();
            try
            {
                foreach (EntityCommandBuffer commands in pending)
                    commands.Playback(ref world);
            }
            finally
            {
                DisposeAll();
            }
        }

        protected override void OnDestroy()
        {
            // ECS destroys the systems in reverse order of creation, so the Frent world is still there
            if (pending.Count > 0)
                World.GetExistingSystemManaged<FrentWorldSystem>()?.FrentWorld.CompleteAllJobs();
            DisposeAll();
        }

        void DisposeAll()
        {
            foreach (EntityCommandBuffer commands in pending)
                commands.Dispose();
            pending.Clear();
        }
    }
}
