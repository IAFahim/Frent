#region usings
using Frent.Native;
#endregion
using NUnit.Framework;

namespace Frent.Native.Docs.Samples.GettingStarted
{
    #region components
    // Components are unmanaged structs. An empty struct is a tag and takes no space.
    public struct Position { public float X, Y; }
    public struct Velocity { public float X, Y; }
    public struct Frozen { }
    #endregion

    #region move-job
    // A job that runs once per entity. Execute gets the components by ref.
    public struct Move : IForEach<Position, Velocity>
    {
        public float Dt;

        public void Execute(ref Position p, ref Velocity v)
        {
            p.X += v.X * Dt;
            p.Y += v.Y * Dt;
        }
    }
    #endregion

    public class GettingStartedSamples
    {
        [Test]
        public void FirstWorld()
        {
            #region first-world
            NativeWorld world = NativeWorld.Create();

            Entity ship = world.CreateEntity(new Position { X = 0 }, new Velocity { X = 2 });
            Entity rock = world.CreateEntity(new Position { X = 5 }, new Velocity { X = 1 });
            world.AddComponent<Frozen>(rock);                    // a tag: the rock stops taking part

            NativeQuery moving = world.Query()
                .With<Position>().With<Velocity>()
                .Without<Frozen>()
                .Build();

            var move = new Move { Dt = 0.5f };
            moving.ForEach<Move, Position, Velocity>(ref move);  // runs on this thread

            float shipX = world.GetComponent<Position>(ship).X;  // 1
            float rockX = world.GetComponent<Position>(rock).X;  // 5, the query skipped it

            world.Dispose();                                     // frees every chunk, query and table
            #endregion
            Assert.That(shipX, Is.EqualTo(1f));
            Assert.That(rockX, Is.EqualTo(5f));
        }

        [Test]
        public void EntityLife()
        {
            NativeWorld world = NativeWorld.Create();
            #region entity-life
            Entity e = world.CreateEntity(new Position { X = 1, Y = 2 });

            world.AddComponent(e, new Velocity { X = 3 });      // moves e to the archetype {Position, Velocity}
            ref Position p = ref world.GetComponent<Position>(e);
            p.Y = 10;                                           // writes in place
            world.SetComponent(e, new Velocity { X = 4 });      // writes and marks the column changed

            bool hasVelocity = world.HasComponent<Velocity>(e); // true
            world.RemoveComponent<Velocity>(e);

            world.DestroyEntity(e);
            bool alive = world.Exists(e);                       // false: the handle's version is stale now
            #endregion
            Assert.That(hasVelocity, Is.True);
            Assert.That(alive, Is.False);
            world.Dispose();
        }

        [Test]
        public void ParallelAndDeferred()
        {
            NativeWorld world = NativeWorld.Create();
            for (int i = 0; i < 1000; i++)
                world.CreateEntity(new Position { X = i }, new Velocity { X = 1 });
            NativeQuery moving = world.Query().With<Position>().With<Velocity>().Without<Frozen>().Build();
            #region parallel-and-deferred
            // The same job on every core. The call returns when every entity was processed.
            moving.ScheduleParallelForEach<Move, Position, Velocity>(new Move { Dt = 1 / 60f });

            // Structural changes from inside a loop go through a command buffer.
            EntityCommandBuffer ecb = world.CreateCommandBuffer();
            foreach (ChunkView chunk in moving.GetChunkIterator())
                for (int row = 0; row < chunk.Count; row++)
                    if (row % 2 == 0)
                        ecb.DestroyEntity(chunk.Entities[row]);
            ecb.Playback(ref world);                             // applies them, then empties the buffer
            ecb.Dispose();
            #endregion
            Assert.That(world.EntityCount, Is.EqualTo(500));
            world.Dispose();
        }
    }
}
