using Frent.Native;
using NUnit.Framework;

namespace Frent.Native.Docs.Samples.Queries
{
    public struct Position { public float X, Y; }
    public struct Velocity { public float X, Y; }
    public struct Ship { }
    public struct Asteroid { }
    public struct Frozen { }
    public struct GameConfig { public float Gravity; }

    #region redraw-job
    public struct CountRedraws : IForEach<Position>
    {
        public int Count;
        public void Execute(ref Position p) => Count++;
    }
    #endregion

    #region with-entity-job
    public struct FindFarthest : IForEachWithEntity<Position>
    {
        public Entity Farthest;
        public float Best;

        public void Execute(Entity entity, ref Position p)
        {
            if (p.X > Best) { Best = p.X; Farthest = entity; }
        }
    }
    #endregion

    public unsafe class QuerySamples
    {
        [Test]
        public void Building()
        {
            NativeWorld world = NativeWorld.Create();
            world.CreateEntity(new Position(), new Velocity(), new Ship());
            world.CreateEntity(new Position(), new Asteroid());
            world.CreateEntity(new Position(), new Velocity(), new Asteroid(), new Frozen());
            #region build
            NativeQuery movers = world.Query()
                .With<Position>().With<Velocity>()   // has both
                .WithAny<Ship>().WithAny<Asteroid>() // and at least one of these
                .Without<Frozen>()                   // and not this
                .Build();

            // Building the same description again returns the cached query.
            NativeQuery same = world.Query().With<Position>().With<Velocity>()
                .WithAny<Ship>().WithAny<Asteroid>().Without<Frozen>().Build();

            int entities = movers.CalculateEntityCount();   // 1
            int chunks = movers.CalculateChunkCount();
            bool empty = movers.IsEmpty;
            #endregion
            Assert.That(entities, Is.EqualTo(1));
            Assert.That(empty, Is.False);
            #region from-desc
            QueryDesc desc = default;
            desc.AddAll(ComponentType<Position>.Value);
            desc.AddNone(ComponentType<Frozen>.Value);
            NativeQuery fromDesc = world.CreateQuery(desc);
            #endregion
            Assert.That(fromDesc.CalculateEntityCount(), Is.EqualTo(2));
            world.Dispose();
        }

        [Test]
        public void Iterating()
        {
            NativeWorld world = NativeWorld.Create();
            for (int i = 0; i < 100; i++)
                world.CreateEntity(new Position { X = i });
            NativeQuery positions = world.Query().With<Position>().Build();
            #region with-entity
            var find = new FindFarthest();
            positions.ForEachWithEntity<FindFarthest, Position>(ref find);
            // ForEach copies the job back, so the fields hold the result.
            Entity farthest = find.Farthest;
            #endregion
            Assert.That(world.GetComponent<Position>(farthest).X, Is.EqualTo(99f));
            #region chunk-loop
            ComponentType positionType = ComponentType<Position>.Value;
            float sum = 0;
            foreach (ChunkView chunk in positions.GetChunkIterator())
            {
                Position* p = chunk.GetComponents<Position>(positionType);  // one column, Count rows
                for (int row = 0; row < chunk.Count; row++)
                    sum += p[row].X;
            }
            #endregion
            Assert.That(sum, Is.EqualTo(4950f));
            world.Dispose();
        }

        [Test]
        public void ChangeFilter()
        {
            NativeWorld world = NativeWorld.Create();
            Entity e = world.CreateEntity(new Position());
            #region change-filter
            NativeQuery moved = world.Query().With<Position>().WithChangeFilter<Position>().Build();

            uint since = world.GlobalVersion;   // remember where this frame starts
            world.IncrementVersion();           // later writes are newer than `since`

            world.SetComponent(e, new Position { X = 1 });   // marks e's chunk column

            var redraw = new CountRedraws();
            moved.WithChangeVersion(since).ForEach<CountRedraws, Position>(ref redraw);
            // redraw.Count is 1: only chunks whose Position column changed after `since` ran.
            #endregion
            Assert.That(redraw.Count, Is.EqualTo(1));
            #region mark-changed
            // A write through a ref does not mark the column. Mark the chunk yourself.
            world.IncrementVersion();
            uint now = world.GlobalVersion;
            world.GetComponent<Position>(e).X = 2;
            foreach (ChunkView chunk in moved.GetChunkIterator())
                chunk.MarkChanged(ComponentType<Position>.Value, now);
            #endregion
            var again = new CountRedraws();
            moved.WithChangeVersion(now - 1).ForEach<CountRedraws, Position>(ref again);
            Assert.That(again.Count, Is.EqualTo(1));
            world.Dispose();
        }

        [Test]
        public void Singletons()
        {
            NativeWorld world = NativeWorld.Create();
            #region singletons
            world.CreateEntity(new GameConfig { Gravity = -9.8f });

            GameConfig config = world.GetSingleton<GameConfig>();   // throws unless exactly one entity has it
            world.GetSingletonRW<GameConfig>().Gravity = -1;        // ref, marks the column changed
            world.SetSingleton(new GameConfig { Gravity = 0 });
            if (world.TryGetSingleton(out GameConfig maybe)) { }
            Entity holder = world.GetSingletonEntity<GameConfig>();
            #endregion
            Assert.That(world.GetSingleton<GameConfig>().Gravity, Is.EqualTo(0f));
            Assert.That(world.Exists(holder), Is.True);
            world.Dispose();
        }

        [Test]
        public void Bulk()
        {
            NativeWorld world = NativeWorld.Create();
            #region bulk
            Archetype rock = world.GetOrCreateArchetype(ComponentType<Position>.Value, ComponentType<Asteroid>.Value);
            world.CreateEntities(rock, 10_000);                  // zeroed rows, whole columns cleared at once

            NativeQuery rocks = world.Query().With<Asteroid>().Build();
            world.AddComponent<Frozen>(rocks);                   // a tag: chunks are relabelled, no row moves
            world.AddComponent(rocks, new Velocity { X = 1 });   // data: one copy per column per run of rows
            world.RemoveComponent<Frozen>(rocks);
            world.DestroyEntities(rocks);                        // whole chunks go back to the pool
            #endregion
            Assert.That(world.EntityCount, Is.EqualTo(0));
            world.Dispose();
        }
    }
}
