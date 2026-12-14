using System;
using Frent.Native;
using NUnit.Framework;

namespace Frent.Native.Docs.Samples.Safety
{
    public struct Position { public float X, Y; }
    public struct Velocity { public float X, Y; }

    public struct Move : IForEach<Position, Velocity>
    {
        public void Execute(ref Position p, ref Velocity v) { p.X += v.X; }
    }

    public struct SneakyMoveSystem : ISystem
    {
        public NativeQuery Query;
        public void Update(ref SystemContext ctx)
        {
            var move = new Move();
            Query.ForEach<Move, Position, Velocity>(ref move);   // writes Position, Velocity
        }
    }

    public class SafetySamples
    {
        [Test]
        public void MainThreadRace()
        {
            NativeWorld world = NativeWorld.Create();
            Entity e = world.CreateEntity(new Position(), new Velocity { X = 1 });
            NativeQuery moving = world.Query().With<Position>().With<Velocity>().Build();
            #region race
            JobHandle move = moving.ScheduleForEach<Move, Position, Velocity>(new Move());

            if (JobSafety.Enabled)   // Debug builds of Frent.Native
            {
                // The job writes Position until something completes it, even if it already finished.
                Assert.Throws<InvalidOperationException>(() => world.GetComponent<Position>(e));
            }

            move.Complete();
            float x = world.GetComponent<Position>(e).X;   // fine now
            #endregion
            Assert.That(x, Is.EqualTo(1f));
            world.Dispose();
        }

        [Test]
        public void SystemOutsideItsDesc()
        {
            NativeWorld world = NativeWorld.Create();
            world.CreateEntity(new Position(), new Velocity { X = 1 });
            NativeQuery moving = world.Query().With<Position>().With<Velocity>().Build();
            #region system-desc
            using var systems = new SystemScheduler();
            // Declares Velocity only, then runs a query that also touches Position.
            systems.Add(new SneakyMoveSystem { Query = moving }, default(SystemDesc).Write<Velocity>());

            if (JobSafety.Enabled)
                Assert.Throws<AggregateException>(() => systems.Run(world));   // names the system and the type
            #endregion
            world.Dispose();
        }
    }
}
