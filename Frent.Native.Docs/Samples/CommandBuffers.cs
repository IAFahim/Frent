using Frent.Native;
using NUnit.Framework;

namespace Frent.Native.Docs.Samples.CommandBuffers
{
    public struct Position { public float X, Y; }
    public struct Health { public int Value; }
    public struct Burning : IEnableableComponent { }
    public struct Hit : IBufferElementData { public int Damage; }

    #region spawn-job
    public struct SpawnDebris : IParallelForJob
    {
        public EntityCommandBuffer.ParallelWriter Writer;
        public Archetype Debris;
        public ComponentType Position;

        public void Execute(int start, int end, int threadIndex)
        {
            EntityCommandBuffer.ParallelWriter w = Writer.ForThread(threadIndex);
            for (int i = start; i < end; i++)
            {
                Entity piece = w.CreateEntity(i, Debris);                    // sort key: the item index
                w.SetComponent(i, piece, Position, new Position { X = i });  // ComponentType overloads work in Burst
            }
        }
    }
    #endregion

    public class CommandBufferSamples
    {
        [Test]
        public void MainThread()
        {
            NativeWorld world = NativeWorld.Create();
            Entity target = world.CreateEntity(new Health { Value = 5 }, new Burning());
            world.AddBuffer<Hit>(target);
            Entity old = world.CreateEntity(new Position());
            #region record
            EntityCommandBuffer ecb = world.CreateCommandBuffer();

            Archetype bullet = world.GetOrCreateArchetype(ComponentType<Position>.Value);
            Entity shot = ecb.CreateEntity(bullet);           // a deferred entity: usable by later commands
            ecb.SetComponent(shot, new Position { X = 3 });
            ecb.AddComponent(shot, new Health { Value = 1 });

            ecb.SetComponentEnabled<Burning>(target, false);
            ecb.AppendToBuffer(target, new Hit { Damage = 2 });
            ecb.DestroyEntity(old);

            ecb.Playback(ref world);   // main thread; the buffer is empty afterwards and can be reused
            ecb.Dispose();
            #endregion
            Assert.That(world.Exists(old), Is.False);
            Assert.That(world.IsComponentEnabled<Burning>(target), Is.False);
            Assert.That(world.GetBuffer<Hit>(target).Length, Is.EqualTo(1));
            Assert.That(world.Query().With<Position>().With<Health>().Build().CalculateEntityCount(), Is.EqualTo(1));
            world.Dispose();
        }

        [Test]
        public void FromJobs()
        {
            NativeWorld world = NativeWorld.Create();
            #region parallel
            EntityCommandBuffer ecb = world.CreateCommandBuffer();
            var spawn = new SpawnDebris
            {
                Writer = ecb.AsParallelWriter(),
                Debris = world.GetOrCreateArchetype(ComponentType<Position>.Value),
                Position = ComponentType<Position>.Value,
            };
            NativeJobs.ParallelFor(ref spawn, 10_000);
            ecb.Playback(ref world);   // the same result whatever the number of threads
            ecb.Dispose();
            #endregion
            Assert.That(world.EntityCount, Is.EqualTo(10_000));
            world.Dispose();
        }
    }
}
