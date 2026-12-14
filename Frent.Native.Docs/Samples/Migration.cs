#region usings
using Frent.Native;
#endregion
using NUnit.Framework;

namespace Frent.Native.Docs.Samples.Migration
{
    #region components
    // Plain data. The update logic that lived on the component moves into a job.
    public struct Position { public float X, Y; }
    public struct Velocity { public float X, Y; }
    public struct Frozen { }
    #endregion

    #region action
    public struct Move : IForEach<Position, Velocity>
    {
        public void Execute(ref Position p, ref Velocity v)
        {
            p.X += v.X;
            p.Y += v.Y;
        }
    }
    #endregion

    public class MigrationSamples
    {
        [Test]
        public void NativeFrent()
        {
            #region world
            NativeWorld world = NativeWorld.Create();

            Entity e = world.CreateEntity(new Position { X = 0, Y = 0 }, new Velocity { X = 1, Y = 0 });
            world.GetComponent<Position>(e).X = 5;
            world.AddComponent<Frozen>(e);         // a tag is an empty component
            world.RemoveComponent<Frozen>(e);
            world.RemoveComponent<Velocity>(e);
            world.AddComponent(e, new Velocity { X = 1, Y = 0 });
            #endregion

            #region update
            NativeQuery all = world.Query().With<Position>().With<Velocity>().Build();
            var move = new Move();
            all.ForEach<Move, Position, Velocity>(ref move);
            #endregion
            Assert.That(world.GetComponent<Position>(e).X, Is.EqualTo(6f));

            #region query
            NativeQuery moving = world.Query()
                .With<Position>()
                .With<Velocity>()
                .Without<Frozen>()
                .Build();

            moving.ForEach<Move, Position, Velocity>(ref move);
            moving.ScheduleParallelForEach<Move, Position, Velocity>(move);
            #endregion
            Assert.That(world.GetComponent<Position>(e).X, Is.EqualTo(8f));

            #region deferred
            EntityCommandBuffer buffer = world.CreateCommandBuffer();
            buffer.DestroyEntity(e);
            buffer.Playback(ref world);
            buffer.Dispose();

            bool alive = world.Exists(e);
            world.Dispose();
            #endregion
            Assert.That(alive, Is.False);
        }
    }
}
