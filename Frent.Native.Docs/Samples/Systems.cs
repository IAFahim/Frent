using System;
using Frent.Native;
using NUnit.Framework;

namespace Frent.Native.Docs.Samples.Systems
{
    public struct Position { public float X, Y; }
    public struct Velocity { public float X, Y; }
    public struct Health { public int Value; }

    public struct Move : IForEach<Position, Velocity>
    {
        public float Dt;
        public void Execute(ref Position p, ref Velocity v) { p.X += v.X * Dt; p.Y += v.Y * Dt; }
    }

    public struct CountChanged : IForEach<Position>
    {
        public int Count;
        public void Execute(ref Position p) => Count++;
    }

    #region systems
    public struct MoveSystem : ISystem
    {
        public NativeQuery Query;

        public void Update(ref SystemContext ctx)
            => Query.ScheduleParallelForEach<Move, Position, Velocity>(new Move { Dt = 1 / 60f }, ctx.Options);
    }

    public unsafe struct ReapSystem : ISystem
    {
        public NativeQuery Query;

        public void Update(ref SystemContext ctx)
        {
            // Structural changes go into the system's own command buffer.
            ComponentType health = ComponentType<Health>.Value;
            foreach (ChunkView chunk in Query.GetChunkIterator())
            {
                Health* h = chunk.GetComponents<Health>(health);
                for (int i = 0; i < chunk.Count; i++)
                    if (h[i].Value <= 0)
                        ctx.CommandBuffer.DestroyEntity(chunk.Entities[i]);
            }
        }
    }
    #endregion

    #region changed-system
    public struct RedrawSystem : ISystem
    {
        public NativeQuery Moved;   // built with WithChangeFilter<Position>()
        public int LastCount;

        public void Update(ref SystemContext ctx)
        {
            // Only chunks whose Position changed since this system last finished.
            var count = new CountChanged();
            Moved.WithChangeVersion(ctx.LastSystemVersion).ForEach<CountChanged, Position>(ref count);
            LastCount = count.Count;
        }
    }
    #endregion

    #region groups
    [UpdateInGroup(typeof(SimulationGroup))]
    public struct PhysicsGroup : ISystemGroup { }

    [UpdateInGroup(typeof(SimulationGroup)), UpdateAfter(typeof(PhysicsGroup))]
    public struct GameplayGroup : ISystemGroup { }

    [UpdateInGroup(typeof(PhysicsGroup), OrderFirst = true)]
    public struct Integrate : ISystem
    {
        public NativeQuery Bodies;
        public void Update(ref SystemContext ctx)
            => Bodies.ScheduleParallelForEach<Move, Position, Velocity>(new Move { Dt = 1 / 60f }, ctx.Options);
    }

    [UpdateInGroup(typeof(GameplayGroup))]
    public struct Spawner : ISystem
    {
        public PlaybackPoint EndOfSimulation;
        public Archetype Rock;

        public void Update(ref SystemContext ctx)
            => ctx.GetCommandBuffer(EndOfSimulation).CreateEntity(Rock);   // plays at the end of SimulationGroup
    }
    #endregion

    public class SystemSamples
    {
        [Test]
        public void Scheduler()
        {
            NativeWorld world = NativeWorld.Create();
            for (int i = 0; i < 100; i++)
                world.CreateEntity(new Position(), new Velocity { X = 1 }, new Health { Value = i % 2 });
            #region scheduler
            NativeQuery moving = world.Query().With<Position>().With<Velocity>().Build();
            NativeQuery living = world.Query().With<Health>().Build();

            using var systems = new SystemScheduler();
            SystemId move = systems.Add(new MoveSystem { Query = moving },
                SystemDesc.FromQuery(moving.Desc).Write<Position>());   // reads Velocity, writes Position
            SystemId reap = systems.Add(new ReapSystem { Query = living },
                SystemDesc.FromQuery(living.Desc));                     // reads Health only

            systems.Run(world);   // move and reap run at the same time; then the command buffers play back
            #endregion
            Assert.That(systems.GetDependencies(reap), Is.Empty);
            Assert.That(world.EntityCount, Is.EqualTo(50));
            world.Dispose();
        }

        [Test]
        public void Changed()
        {
            NativeWorld world = NativeWorld.Create();
            Entity e = world.CreateEntity(new Position(), new Velocity());
            NativeQuery moved = world.Query().With<Position>().WithChangeFilter<Position>().Build();
            using var systems = new SystemScheduler();
            #region changed-use
            SystemId redraw = systems.Add(new RedrawSystem { Moved = moved }, SystemDesc.FromQuery(moved.Desc));

            systems.Run(world);                              // first run: every chunk counts as changed
            systems.Run(world);                              // nothing written since: 0
            int quiet = systems.Get<RedrawSystem>(redraw).LastCount;

            world.SetComponent(e, new Position { X = 1 });
            systems.Run(world);                              // 1
            int afterWrite = systems.Get<RedrawSystem>(redraw).LastCount;
            #endregion
            Assert.That(quiet, Is.EqualTo(0));
            Assert.That(afterWrite, Is.EqualTo(1));
            world.Dispose();
        }

        [Test]
        public void Pipeline()
        {
            NativeWorld world = NativeWorld.Create();
            world.CreateEntity(new Position(), new Velocity { X = 60 });
            #region pipeline
            using var pipeline = new SystemPipeline();
            PlaybackPoint endSim = pipeline.GetPlaybackPoint<EndSimulationCommandBuffer>();

            NativeQuery bodies = world.Query().With<Position>().With<Velocity>().Build();
            pipeline.Add(new Integrate { Bodies = bodies }, SystemDesc.FromQuery(bodies.Desc).Write<Position>());
            pipeline.Add(new Spawner
            {
                EndOfSimulation = endSim,
                Rock = world.GetOrCreateArchetype(ComponentType<Health>.Value),
            }, default);

            pipeline.Update(world);   // or pipeline.Update<SimulationGroup>(world) for one phase
            string[] order = pipeline.GetExecutionOrder();
            #endregion
            Assert.That(world.EntityCount, Is.EqualTo(2));
            Assert.That(order.Length, Is.GreaterThan(0));
            TestContext.WriteLine(string.Join(", ", order));
            world.Dispose();
        }
    }
}
