using System;
using System.Threading;
using Frent.Native;
using NUnit.Framework;

namespace Frent.Native.Docs.Samples.Jobs
{
    public struct Position { public float X, Y; }
    public struct Velocity { public float X, Y; }
    public struct Health { public int Value; }
    public struct Target { public Entity Value; }
    public struct Alive : IEnableableComponent { }

    public struct Move : IForEach<Position, Velocity>
    {
        public float Dt;
        public void Execute(ref Position p, ref Velocity v) { p.X += v.X * Dt; p.Y += v.Y * Dt; }
    }

    public struct Damp : IForEach<Velocity>
    {
        public void Execute(ref Velocity v) { v.X *= 0.5f; v.Y *= 0.5f; }
    }

    #region chunk-job
    public unsafe struct MoveChunks : IChunkJob
    {
        // Read ComponentType<T>.Value once on the main thread and pass it in, which saves a lookup per chunk.
        public ComponentType Position, Velocity;
        public float Dt;
        public uint Version;

        public void Execute(in ChunkView chunk, int chunkIndexInQuery)
        {
            Position* p = chunk.GetComponents<Position>(Position);
            Velocity* v = chunk.GetComponents<Velocity>(Velocity);
            for (int i = 0; i < chunk.Count; i++)
            {
                p[i].X += v[i].X * Dt;
                p[i].Y += v[i].Y * Dt;
            }
            chunk.MarkChanged(Position, Version);   // raw pointer writes do not mark the column
        }
    }
    #endregion

    #region masked-job
    public unsafe struct CountAlive : IChunkJob
    {
        public int* Total;   // shared result, added atomically

        public void Execute(in ChunkView chunk, int chunkIndexInQuery)
        {
            ulong* mask = stackalloc ulong[ChunkView.EnabledMaskWords];
            bool useMask = chunk.GetEnabledMask(mask);   // false: every row passes and no mask was written
            var rows = new ChunkEntityEnumerator(useMask, mask, chunk.Count);
            int passing = 0;
            while (rows.NextRun(out int start, out int end))
                passing += end - start;                  // rows [start, end) pass the query
            Interlocked.Add(ref *Total, passing);
        }
    }
    #endregion

    #region lookup-job
    public struct ChaseTarget : IForEach<Position, Target>
    {
        public ComponentLookup<Position> Positions;   // created read-only on the main thread

        public void Execute(ref Position p, ref Target t)
        {
            if (Positions.TryGetComponent(t.Value, out Position goal))
                p.X += (goal.X - p.X) * 0.1f;
        }
    }
    #endregion

    #region parallel-for
    public unsafe struct Square : IParallelForJob
    {
        public float* Values;

        public void Execute(int start, int end, int threadIndex)
        {
            for (int i = start; i < end; i++)
                Values[i] *= Values[i];
        }
    }
    #endregion

    public unsafe class JobSamples
    {
        static NativeWorld World(int n)
        {
            NativeWorld world = NativeWorld.Create();
            for (int i = 0; i < n; i++)
                world.CreateEntity(new Position { X = i }, new Velocity { X = 1 }, new Health { Value = i % 3 });
            return world;
        }

        [Test]
        public void Blocking()
        {
            NativeWorld world = World(50_000);
            NativeQuery moving = world.Query().With<Position>().With<Velocity>().Build();
            #region blocking
            var move = new Move { Dt = 1 / 60f };
            moving.ForEach<Move, Position, Velocity>(ref move);                 // this thread
            moving.ScheduleParallelForEach<Move, Position, Velocity>(move);     // every core, blocks
            moving.ScheduleParallelForEach<Move, Position, Velocity>(move, ScheduleOptions.Threads(2));

            var chunks = new MoveChunks
            {
                Position = ComponentType<Position>.Value,
                Velocity = ComponentType<Velocity>.Value,
                Dt = 1 / 60f,
                Version = world.GlobalVersion,
            };
            moving.RunChunks(ref chunks);       // this thread, one call per chunk
            moving.ScheduleParallel(chunks);    // every core, one chunk at a time, blocks
            #endregion
            float last = 0;
            foreach (ChunkView c in moving.GetChunkIterator())
                last = c.GetComponents<Position>(ComponentType<Position>.Value)[0].X;
            Assert.That(last, Is.GreaterThan(0f));
            world.Dispose();
        }

        [Test]
        public void Masked()
        {
            NativeWorld world = NativeWorld.Create();
            for (int i = 0; i < 1000; i++)
            {
                Entity e = world.CreateEntity(new Position(), new Alive());
                if (i % 4 == 0) world.SetComponentEnabled<Alive>(e, false);
            }
            #region masked-use
            int total = 0;
            var count = new CountAlive { Total = &total };
            world.Query().With<Alive>().Build().ScheduleParallel(count);
            // total is 750: chunk jobs see every row and filter with the mask themselves.
            #endregion
            Assert.That(total, Is.EqualTo(750));
            world.Dispose();
        }

        [Test]
        public void Lookups()
        {
            NativeWorld world = NativeWorld.Create();
            Entity leader = world.CreateEntity(new Position { X = 100 });
            for (int i = 0; i < 100; i++)
                world.CreateEntity(new Position(), new Target { Value = leader });
            #region lookup-use
            var chase = new ChaseTarget { Positions = world.GetComponentLookup<Position>(readOnly: true) };
            world.Query().With<Position>().With<Target>().Build()
                .ScheduleParallelForEach<ChaseTarget, Position, Target>(chase);
            #endregion
            Assert.That(world.Query().With<Target>().Build().CalculateEntityCount(), Is.EqualTo(100));
            world.Dispose();
        }

        [Test]
        public void Async()
        {
            NativeWorld world = World(20_000);
            world.CreateEntity(new Health { Value = 0 });
            NativeQuery moving = world.Query().With<Position>().With<Velocity>().Build();
            NativeQuery living = world.Query().With<Health>().Build();
            EntityCommandBuffer ecb = world.CreateCommandBuffer();
            #region async
            // Each Schedule call returns at once. The world knows what each job reads and writes.
            JobHandle move = moving.ScheduleForEach<Move, Position, Velocity>(new Move { Dt = 0.1f });
            JobHandle damp = moving.ScheduleForEach<Damp, Velocity>(new Damp());   // waits for move by itself
            JobHandle reap = living.Schedule(
                new Reap { Writer = ecb.AsParallelWriter(), Health = ComponentType<Health>.Value },
                ComponentAccess.Read<Health>());                                    // may run next to both

            world.CreateEntity(new Target());   // another archetype: waits for no job

            JobHandle.CombineDependencies(damp, reap).Complete();
            ecb.Playback(ref world);            // complete the jobs that record into a buffer first
            world.CompleteAllJobs();            // end of frame: wait for the rest, rethrow their exceptions
            #endregion
            ecb.Dispose();
            Assert.That(living.CalculateEntityCount(), Is.EqualTo(13_333));
            world.Dispose();
        }

        [Test]
        public void SelectiveComplete()
        {
            NativeWorld world = World(20_000);
            Entity some = world.CreateEntity(new Position(), new Velocity());
            NativeQuery moving = world.Query().With<Position>().With<Velocity>().Build();
            #region complete-some
            JobHandle move = moving.ScheduleForEach<Move, Position, Velocity>(new Move { Dt = 0.1f });

            // Before reading Position on the main thread, finish only the jobs that write it.
            world.CompleteJobs(ComponentAccess.Read<Position>());
            float x = world.GetComponent<Position>(some).X;
            #endregion
            Assert.That(move.IsCompleted, Is.True);
            world.Dispose();
        }

        [Test]
        public void ParallelFor()
        {
            #region parallel-for-use
            float[] values = new float[100_000];
            for (int i = 0; i < values.Length; i++) values[i] = i;
            fixed (float* p = values)
            {
                var square = new Square { Values = p };
                NativeJobs.ParallelFor(ref square, values.Length);   // blocks; no world involved
            }
            #endregion
            Assert.That(values[300], Is.EqualTo(90_000f));
        }
    }

    #region reap-job
    public unsafe struct Reap : IChunkJob
    {
        public EntityCommandBuffer.ParallelWriter Writer;
        public ComponentType Health;

        public void Execute(in ChunkView chunk, int chunkIndexInQuery)
        {
            EntityCommandBuffer.ParallelWriter w = Writer.ForThread(chunk.ThreadIndex);   // no atomics
            Health* h = chunk.GetComponents<Health>(Health);
            for (int i = 0; i < chunk.Count; i++)
                if (h[i].Value <= 0)
                    w.DestroyEntity(chunkIndexInQuery, chunk.Entities[i]);   // sort key: the chunk index
        }
    }
    #endregion
}
