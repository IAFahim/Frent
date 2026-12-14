using System;
using Frent.Native;
using NUnit.Framework;

namespace Frent.Native.Docs.Samples.Components
{
    public struct Position { public float X, Y; }
    public struct Velocity { public float X, Y; }

    #region tags
    public struct Player { }     // empty: a tag, zero bytes per entity
    public struct Health { public int Value; }
    #endregion

    #region enableable
    // Every row carries an enabled bit for this type. New rows start enabled.
    public struct Stunned : IEnableableComponent { public float Seconds; }
    #endregion

    #region buffer-type
    // The element type of a dynamic buffer. Up to 8 elements live inside the chunk;
    // a longer buffer moves to one heap block.
    [InternalBufferCapacity(8)]
    public struct Waypoint : IBufferElementData { public float X, Y; }
    #endregion

    #region shared-types
    // The marker makes ComponentType<Team> a shared type.
    public struct Team : ISharedComponentData { public int Id; }
    // Any struct can be shared through SharedComponentType<T>, without the marker.
    public struct Lod { public int Level; }
    #endregion

    #region chunk-type
    public struct ChunkBounds { public float MinX, MaxX; }
    #endregion

    #region cleanup-type
    // Survives DestroyEntity until you remove it.
    public struct SoundHandle : ICleanupComponent { public int Id; }
    #endregion

    #region follow-job
    // ForEach takes a buffer as ref DynamicBuffer<T>.
    public struct FollowFirstWaypoint : IForEach<Position, DynamicBuffer<Waypoint>>
    {
        public void Execute(ref Position pos, ref DynamicBuffer<Waypoint> path)
        {
            if (path.Length > 0)
                pos = new Position { X = path[0].X, Y = path[0].Y };
        }
    }
    #endregion

    #region bounds-job
    public unsafe struct ComputeBounds : IChunkJob
    {
        public ComponentType Position, Bounds;   // captured on the main thread

        public void Execute(in ChunkView chunk, int chunkIndexInQuery)
        {
            Position* p = chunk.GetComponents<Position>(Position);
            var bounds = new ChunkBounds { MinX = float.MaxValue, MaxX = float.MinValue };
            for (int i = 0; i < chunk.Count; i++)
            {
                bounds.MinX = Math.Min(bounds.MinX, p[i].X);
                bounds.MaxX = Math.Max(bounds.MaxX, p[i].X);
            }
            chunk.SetChunkComponent(Bounds, bounds);   // writes the value and marks it changed
        }
    }
    #endregion

    public unsafe class ComponentSamples
    {
        [Test]
        public void Tags()
        {
            NativeWorld world = NativeWorld.Create();
            Entity e = world.CreateEntity(new Health { Value = 10 });
            #region tags-use
            world.AddComponent<Player>(e);                        // moves e to {Health, Player}
            NativeQuery players = world.Query().With<Player>().Build();
            NativeQuery others = world.Query().With<Health>().Without<Player>().Build();

            world.RemoveComponent<Player>(players);               // bulk, by query: relabels whole chunks
            #endregion
            Assert.That(world.HasComponent<Player>(e), Is.False);
            Assert.That(others.CalculateEntityCount(), Is.EqualTo(1));
            world.Dispose();
        }

        [Test]
        public void Enableable()
        {
            NativeWorld world = NativeWorld.Create();
            #region enableable-use
            Entity e = world.CreateEntity(new Position(), new Stunned { Seconds = 2 });

            world.SetComponentEnabled<Stunned>(e, false);         // flips one bit: no structural change
            bool stunned = world.IsComponentEnabled<Stunned>(e);  // false

            NativeQuery active   = world.Query().With<Stunned>().Build();          // present and enabled
            NativeQuery inactive = world.Query().WithDisabled<Stunned>().Build();  // present and disabled
            NativeQuery either   = world.Query().WithPresent<Stunned>().Build();   // present, any state
            NativeQuery free     = world.Query().With<Position>().Without<Stunned>().Build(); // absent or disabled
            NativeQuery raw      = world.Query().With<Stunned>()
                                        .WithOptions(QueryOptions.IgnoreEnabledState).Build();

            int count = active.CalculateEntityCount();               // 0
            int all = active.CalculateEntityCountWithoutFiltering(); // 1
            #endregion
            Assert.That(stunned, Is.False);
            Assert.That(count, Is.EqualTo(0));
            Assert.That(all, Is.EqualTo(1));
            Assert.That(inactive.CalculateEntityCount(), Is.EqualTo(1));
            Assert.That(either.CalculateEntityCount(), Is.EqualTo(1));
            Assert.That(free.CalculateEntityCount(), Is.EqualTo(1));
            Assert.That(raw.CalculateEntityCount(), Is.EqualTo(1));
            world.Dispose();
        }

        [Test]
        public void Buffers()
        {
            NativeWorld world = NativeWorld.Create();
            Entity e = world.CreateEntity(new Position());
            #region buffer-use
            DynamicBuffer<Waypoint> path = world.AddBuffer<Waypoint>(e);   // structural: e moves
            path.Add(new Waypoint { X = 4, Y = 2 });
            path.Add(new Waypoint { X = 8, Y = 2 });

            // The handle is valid until the next structural change. Get it again after one.
            DynamicBuffer<Waypoint> again = world.GetBuffer<Waypoint>(e);
            int length = again.Length;                                     // 2
            bool inline = again.IsInline;                                  // true: 2 <= 8

            var follow = new FollowFirstWaypoint();
            world.Query().With<Position>().With<Waypoint>().Build()
                .ForEach<FollowFirstWaypoint, Position, DynamicBuffer<Waypoint>>(ref follow);
            #endregion
            Assert.That(length, Is.EqualTo(2));
            Assert.That(inline, Is.True);
            Assert.That(world.GetComponent<Position>(e).X, Is.EqualTo(4f));
            #region buffer-lookup
            BufferLookup<Waypoint> buffers = world.GetBufferLookup<Waypoint>();   // job-callable
            if (buffers.TryGetBuffer(e, out DynamicBuffer<Waypoint> b))
                b.Add(new Waypoint { X = 9 });
            #endregion
            Assert.That(world.GetBuffer<Waypoint>(e).Length, Is.EqualTo(3));
            world.Dispose();
        }

        [Test]
        public void Shared()
        {
            NativeWorld world = NativeWorld.Create();
            for (int i = 0; i < 30; i++)
                world.CreateEntity(new Position { X = i });
            NativeQuery positioned = world.Query().With<Position>().Build();
            Entity e = world.CreateEntity(new Position());
            #region shared-use
            world.AddSharedComponent(e, new Team { Id = 2 });     // e moves to the chunks of Team 2
            world.SetSharedComponent(e, new Team { Id = 3 });     // moves again, to Team 3's chunks
            Team team = world.GetSharedComponent<Team>(e);
            int index = world.GetSharedComponentIndex<Team>(e);   // equal index means the same chunks

            // Bulk: a value change relabels whole chunks, no row is copied.
            world.AddSharedComponent(positioned, new Lod { Level = 1 });

            // A filtered query never visits the chunks of other values.
            NativeQuery teamThree = world.Query().With<Position>()
                .WithSharedComponentFilter(new Team { Id = 3 }).Build();
            int inTeamThree = teamThree.CalculateEntityCount();   // 1
            #endregion
            Assert.That(team.Id, Is.EqualTo(3));
            Assert.That(index, Is.GreaterThan(0));
            Assert.That(inTeamThree, Is.EqualTo(1));
            Assert.That(world.GetSharedComponent<Lod>(e).Level, Is.EqualTo(1));
            #region shared-switch
            NativeQuery byTeam = world.Query().With<Position>().WithSharedComponent<Team>().Build();
            for (int id = 0; id < 4; id++)
            {
                byTeam.SetSharedComponentFilter(new Team { Id = id }); // changes this handle only
                int members = byTeam.CalculateEntityCount();
            }
            byTeam.ResetFilter();
            #endregion
            world.Dispose();
        }

        [Test]
        public void ChunkComponents()
        {
            NativeWorld world = NativeWorld.Create();
            for (int i = 0; i < 1000; i++)
                world.CreateEntity(new Position { X = i });
            Entity e = world.CreateEntity(new Position { X = -5 });
            #region chunk-use
            ComponentType bounds = ChunkComponentType<ChunkBounds>.Value;   // capture on the main thread

            NativeQuery positioned = world.Query().With<Position>().Build();
            world.AddChunkComponent(positioned, new ChunkBounds());         // one value per chunk

            NativeQuery withBounds = world.Query().With<Position>().WithChunkComponent<ChunkBounds>().Build();
            withBounds.ScheduleParallel(new ComputeBounds
            {
                Position = ComponentType<Position>.Value,
                Bounds = bounds,
            });

            ChunkBounds mine = world.GetChunkComponent<ChunkBounds>(e);    // the value of e's chunk
            #endregion
            Assert.That(mine.MinX, Is.EqualTo(-5f));
            world.Dispose();
        }

        [Test]
        public void Cleanup()
        {
            NativeWorld world = NativeWorld.Create();
            int released = 0;
            #region cleanup-use
            Entity e = world.CreateEntity(new Position(), new SoundHandle { Id = 42 });
            world.DestroyEntity(e);   // e stays: only SoundHandle and the CleanupEntity tag are left
            bool exists = world.Exists(e);                       // true

            // Later, a cleanup pass releases what the dead entities own.
            NativeQuery dead = world.Query().With<SoundHandle>().With<CleanupEntity>().Build();
            ComponentType handleType = ComponentType<SoundHandle>.Value;
            foreach (ChunkView chunk in dead.GetChunkIterator())
            {
                SoundHandle* handles = chunk.GetComponents<SoundHandle>(handleType);
                for (int i = 0; i < chunk.Count; i++)
                    released += handles[i].Id;                   // stop the sound here
            }
            world.RemoveComponent<SoundHandle>(dead);            // last cleanup component gone: freed
            bool stillExists = world.Exists(e);                  // false
            #endregion
            Assert.That(exists, Is.True);
            Assert.That(stillExists, Is.False);
            Assert.That(released, Is.EqualTo(42));
            world.Dispose();
        }
    }
}
