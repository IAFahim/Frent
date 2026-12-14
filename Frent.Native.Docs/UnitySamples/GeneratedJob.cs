using Frent.Native;
using Frent.Native.UnityBridge;
using Frent.Native.Docs.UnitySamples;
using NUnit.Framework;
using Unity.Jobs;

#region generated-register
[assembly: RegisterGenericJobType(typeof(ChunkJobParallel<MoveJob.ChunkJob>))]
#endregion

namespace Frent.Native.Docs.UnitySamples
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    public partial struct MoveJob : IJobEntity
    {
        public float Dt;

        void Execute(ref Position p, in Velocity v)
        {
            p.X += v.X * Dt;
            p.Y += v.Y * Dt;
        }
    }

    public sealed class GeneratedJobTests
    {
        [Test]
        public void GeneratedJobThroughScheduleBurst()
        {
            var allocator = new FrentUnityAllocator();
            NativeWorld world = allocator.CreateWorld(1024);
            for (int i = 0; i < 1000; i++)
                world.CreateEntity(new Position(), new Velocity { X = 2 });
            NativeQuery query = MoveJob.CreateQuery(world);
            JobHandle dependsOn = default;
            float dt = 0.5f;
            #region generated-schedule
            // Prepare captures the component types and the world version on the main thread.
            JobHandle h = query.ScheduleBurst(new MoveJob { Dt = dt }.Prepare(query), world, MoveJob.GetSystemDesc(), dependsOn);
            h.Complete();
            #endregion
            float x = 0;
            NativeQuery all = world.Query().With<Position>().Build();
            foreach (ChunkView c in all.GetChunkIterator())
                unsafe { x = c.GetComponents<Position>(ComponentType<Position>.Value)[0].X; }
            Assert.AreEqual(1f, x);
            FrentJobSafety.DisposeWorld(ref world);
        }
    }
}
