using Frent.Native;
using NUnit.Framework;

namespace Frent.Native.Docs.Samples.JobEntity
{
    public struct Position { public float X, Y; }
    public struct Velocity { public float X, Y; }
    public struct Ship { }
    public struct Frozen { }
    [InternalBufferCapacity(4)]
    public struct Trail : IBufferElementData { public float X, Y; }

    #region generated-job
    [WithAll(typeof(Ship))]      // extra query types: WithAll, WithNone, WithAny, WithDisabled, WithPresent, WithOptions
    [WithNone(typeof(Frozen))]
    public partial struct Fly : IJobEntity
    {
        public float Dt;
        public EntityCommandBuffer.ParallelWriter Commands;

        // ref = read and write, in = read only. The generator builds the query from this signature.
        void Execute(Entity ship, ref Position p, in Velocity v, DynamicBuffer<Trail> trail,
                     [ChunkIndexInQuery] int sortKey)
        {
            trail.Add(new Trail { X = p.X, Y = p.Y });
            p.X += v.X * Dt;
            p.Y += v.Y * Dt;
            if (p.X > 1000)
                Commands.DestroyEntity(sortKey, ship);
        }
    }
    #endregion

    public class JobEntitySamples
    {
        [Test]
        public void RunGenerated()
        {
            NativeWorld world = NativeWorld.Create();
            for (int i = 0; i < 1000; i++)
            {
                Entity e = world.CreateEntity(new Position { X = i * 2 }, new Velocity { X = 1 }, new Ship());
                world.AddBuffer<Trail>(e);
            }
            EntityCommandBuffer ecb = world.CreateCommandBuffer();
            #region generated-use
            var fly = new Fly { Dt = 1, Commands = ecb.AsParallelWriter() };

            fly.Run(world);                              // this thread; the query comes from the signature
            fly.ScheduleParallel(Fly.CreateQuery(world)); // every core, one chunk at a time, blocks
            ecb.Playback(ref world);

            QueryDesc query = Fly.GetQueryDesc();        // Position, Velocity, Trail, Ship; not Frozen
            SystemDesc access = Fly.GetSystemDesc();     // writes Position and Trail, reads the rest
            #endregion
            ecb.Dispose();
            Assert.That(world.EntityCount, Is.EqualTo(500));
            Assert.That(access.WriteCount, Is.EqualTo(2));
            Assert.That(query.AllCount, Is.EqualTo(4));
            world.Dispose();
        }
    }
}
