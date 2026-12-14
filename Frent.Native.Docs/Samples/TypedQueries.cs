using System;
using Frent.Native;
using NUnit.Framework;

namespace Frent.Native.Docs.Samples.TypedQueries
{
    public struct Position { public float X, Y; }
    public struct Velocity { public float X, Y; }
    public struct Frozen { }
    public struct Alive : IEnableableComponent { }

    public struct Move : IForEach<Position, Velocity>
    {
        public float Dt;
        public void Execute(ref Position p, ref Velocity v) { p.X += v.X * Dt; p.Y += v.Y * Dt; }
    }

    #region typed-chunk-job
    public struct MoveRuns : IChunkJob<Position, Velocity>
    {
        public float Dt;

        // The query captured the types, applied the enabled mask and marks the written columns.
        public void Execute(in ChunkRun<Position, Velocity> run, int chunkIndexInQuery)
        {
            var (pos, vel) = run;   // Span<Position>, Span<Velocity> of equal length
            for (int i = 0; i < pos.Length; i++)
            {
                pos[i].X += vel[i].X * Dt;
                pos[i].Y += vel[i].Y * Dt;
            }
        }
    }
    #endregion

    public class TypedQuerySamples
    {
        [Test]
        public void Typed()
        {
            NativeWorld world = NativeWorld.Create();
            for (int i = 0; i < 100; i++)
                world.CreateEntity(new Position(), new Velocity { X = 1 });
            world.CreateEntity(new Position(), new Velocity { X = 1 }, new Frozen());
            #region typed
            NativeQuery<Position, Velocity> moving = world.Query<Position, Velocity>().Without<Frozen>().Build();

            moving.ForEach(new Move { Dt = 1 });                   // no type arguments
            moving.ScheduleParallelForEach(new Move { Dt = 1 });
            JobHandle h = moving.ScheduleForEach(new Move { Dt = 1 });
            h.Complete();

            foreach (var (pos, vel) in moving.Chunks)              // spans over runs of matching rows
                for (int i = 0; i < pos.Length; i++)
                    pos[i].X += vel[i].X;

            foreach (var run in moving.Chunks)                     // a run also gives its entities
                for (int i = 0; i < run.Length; i++)
                    if (run.EntityAt(i).IsNull) throw new InvalidOperationException();

            NativeQuery untyped = moving;                          // converts for every other API
            #endregion
            Assert.That(untyped.CalculateEntityCount(), Is.EqualTo(100));
            float x = 0;
            foreach (var (pos, vel) in moving.Chunks) x = pos[0].X;
            Assert.That(x, Is.EqualTo(4f));
            world.Dispose();
        }

        [Test]
        public void TypedJobs()
        {
            NativeWorld world = NativeWorld.Create();
            for (int i = 0; i < 1000; i++)
                world.CreateEntity(new Position(), new Velocity { X = 1 });
            #region typed-jobs
            NativeQuery<Position, Velocity> moving = world.Query<Position, Velocity>()
                .ReadOnly<Velocity>()   // runs leave Velocity's change version alone; ScheduleChunks reads it
                .Build();

            moving.RunChunks(new MoveRuns { Dt = 1 });                    // this thread
            moving.ScheduleParallelChunks(new MoveRuns { Dt = 1 });       // every core, blocks
            JobHandle h = moving.ScheduleChunks(new MoveRuns { Dt = 1 }); // async, tracked by the world
            h.Complete();
            #endregion
            float x = 0;
            foreach (var (pos, vel) in moving.Chunks) x = pos[0].X;
            Assert.That(x, Is.EqualTo(3f));
            world.Dispose();
        }

        [Test]
        public void Entities()
        {
            NativeWorld world = NativeWorld.Create();
            for (int i = 0; i < 10; i++)
                world.CreateEntity(new Position { X = i }, new Alive());
            NativeQuery alive = world.Query().With<Alive>().Build();
            #region entities
            int count = 0;
            foreach (Entity e in alive.Entities)                  // allocates nothing; filters apply
                count++;

            Span<Entity> copy = new Entity[alive.CalculateEntityCount()];
            int written = alive.CopyEntitiesTo(copy);
            #endregion
            Assert.That(count, Is.EqualTo(10));
            Assert.That(written, Is.EqualTo(10));
            #region write-ref
            // A ref you mean to write: marks the column changed and, in Debug builds, is checked as a write.
            world.GetComponentForWrite<Position>(copy[0]).X = 42;
            #endregion
            Assert.That(world.GetComponent<Position>(copy[0]).X, Is.EqualTo(42f));
            world.Dispose();
        }
    }
}
