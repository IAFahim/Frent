#region usings
using Frent;
using Frent.Components;
using Frent.Core;
using Frent.Systems;
#endregion
using NUnit.Framework;

namespace Frent.Native.Docs.ManagedSamples
{
    #region components
    public struct Position { public float X, Y; }

    public struct Velocity : IUpdate<Position>
    {
        public float X, Y;

        public void Update(ref Position p)
        {
            p.X += X;
            p.Y += Y;
        }
    }

    public struct Frozen { }
    #endregion

    #region action
    struct Move : IAction<Position, Velocity>
    {
        public void Run(ref Position p, ref Velocity v)
        {
            p.X += v.X;
            p.Y += v.Y;
        }
    }
    #endregion

    public class Migration
    {
        [Test]
        public void ManagedFrent()
        {
            #region world
            using World world = new World();

            Entity e = world.Create(new Position { X = 0, Y = 0 }, new Velocity { X = 1, Y = 0 });
            e.Get<Position>().X = 5;
            e.Tag<Frozen>();
            e.Detach<Frozen>();
            e.Remove<Velocity>();
            e.Add(new Velocity { X = 1, Y = 0 });
            #endregion

            #region update
            world.Update();
            #endregion
            Assert.That(e.Get<Position>().X, Is.EqualTo(6f));

            #region query
            Query moving = world.CreateQuery()
                .With<Position>()
                .With<Velocity>()
                .Untagged<Frozen>()
                .Build();

            moving.Inline<Move, Position, Velocity>(default);
            moving.Delegate((ref Position p, ref Velocity v) => p.Y += 1);
            #endregion
            Assert.That(e.Get<Position>().X, Is.EqualTo(7f));
            Assert.That(e.Get<Position>().Y, Is.EqualTo(1f));

            #region deferred
            CommandBuffer buffer = new CommandBuffer(world);
            buffer.DeleteEntity(e);
            buffer.Playback();
            #endregion
            Assert.That(e.IsAlive, Is.False);
        }
    }
}
