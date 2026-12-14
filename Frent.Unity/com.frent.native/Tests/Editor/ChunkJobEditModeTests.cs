using Frent.Native;
using Frent.Native.UnityBridge;
using Frent.Native.UnityBridge.EditorTests;
using NUnit.Framework;
using Unity.Jobs;

[assembly: RegisterGenericJobType(typeof(ForEachJob<AddVelocityTimesSeconds, EditorTestPosition, EditorTestVelocity>))]
[assembly: RegisterGenericJobType(typeof(ChunkJobParallel<DestroyEntitiesWithNoHealth>))]
[assembly: RegisterGenericJobType(typeof(ChunkJobParallel<WriteChunkIndexIntoEveryRow>))]

namespace Frent.Native.UnityBridge.EditorTests
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    public struct EditorTestPosition { public float X; }

    public struct EditorTestVelocity { public float X; }

    public struct EditorTestHealth { public int Value; }

    public struct EditorTestChunkStamp { public int ChunkIndexPlusOne; }

    public struct AddVelocityTimesSeconds : IForEach<EditorTestPosition, EditorTestVelocity>
    {
        public float Seconds;

        public void Execute(ref EditorTestPosition position, ref EditorTestVelocity velocity)
        {
            position.X += velocity.X * Seconds;
        }
    }

    public unsafe struct DestroyEntitiesWithNoHealth : IChunkJob
    {
        public ComponentType HealthColumn;
        public EntityCommandBuffer.ParallelWriter Commands;

        public void Execute(in ChunkView chunk, int chunkIndexInQuery)
        {
            ChunkView rows = chunk;
            EditorTestHealth* health = rows.GetComponents<EditorTestHealth>(HealthColumn);
            for (int row = 0; row < rows.Count; row++)
            {
                if (health[row].Value <= 0)
                    Commands.DestroyEntity(chunkIndexInQuery, rows.Entities[row]);
            }
        }
    }

    public unsafe struct WriteChunkIndexIntoEveryRow : IChunkJob
    {
        public ComponentType StampColumn;

        public void Execute(in ChunkView chunk, int chunkIndexInQuery)
        {
            ChunkView rows = chunk;
            EditorTestChunkStamp* stamps = rows.GetComponents<EditorTestChunkStamp>(StampColumn);
            for (int row = 0; row < rows.Count; row++)
                stamps[row].ChunkIndexPlusOne = chunkIndexInQuery + 1;
        }
    }

    public sealed class ChunkJobEditModeTests
    {
        [Test]
        public void ScheduleForEachMovesEveryEntityByVelocityTimesSeconds()
        {
            FrentUnityAllocator allocator = new FrentUnityAllocator();
            NativeWorld world = allocator.CreateWorld(64);
            try
            {
                int entityCountSpanningManyChunks = 5000;
                Entity[] spawned = new Entity[entityCountSpanningManyChunks];
                for (int i = 0; i < spawned.Length; i++)
                    spawned[i] = world.CreateEntity(new EditorTestPosition { X = i }, new EditorTestVelocity { X = 1 + i % 3 });

                NativeQuery movers = world.Query().With<EditorTestPosition>().With<EditorTestVelocity>().Build();
                movers.ScheduleForEach<AddVelocityTimesSeconds, EditorTestPosition, EditorTestVelocity>(
                    new AddVelocityTimesSeconds { Seconds = 2f }, world).Complete();

                for (int i = 0; i < spawned.Length; i++)
                    Assert.AreEqual(i + (1 + i % 3) * 2f, world.GetComponent<EditorTestPosition>(spawned[i]).X);
            }
            finally
            {
                FrentJobSafety.DisposeWorld(ref world);
            }
        }

        [Test]
        public void ParallelWriterDestroysOnlyEntitiesWithNoHealthAfterPlayback()
        {
            FrentUnityAllocator allocator = new FrentUnityAllocator();
            NativeWorld world = allocator.CreateWorld(64);
            try
            {
                int entityCountSpanningManyChunks = 4000;
                Entity[] spawned = new Entity[entityCountSpanningManyChunks];
                for (int i = 0; i < spawned.Length; i++)
                    spawned[i] = world.CreateEntity(new EditorTestHealth { Value = i % 4 == 0 ? 0 : 10 });

                EntityCommandBuffer commands = world.CreateCommandBuffer();
                NativeQuery withHealth = world.Query().With<EditorTestHealth>().Build();
                withHealth.ScheduleBurst(new DestroyEntitiesWithNoHealth
                {
                    HealthColumn = ComponentType<EditorTestHealth>.Value,
                    Commands = commands.AsParallelWriter(),
                }, world).Complete();

                Assert.AreEqual(entityCountSpanningManyChunks, world.EntityCount, "commands must not apply before playback");
                commands.Playback(ref world);
                commands.Dispose();

                Assert.AreEqual(entityCountSpanningManyChunks - entityCountSpanningManyChunks / 4, world.EntityCount);
                for (int i = 0; i < spawned.Length; i++)
                    Assert.AreEqual(i % 4 != 0, world.Exists(spawned[i]));
            }
            finally
            {
                FrentJobSafety.DisposeWorld(ref world);
            }
        }

        [Test]
        public void RunBurstStampsEveryRowAndVisitsEveryChunkIndexInQuery()
        {
            FrentUnityAllocator allocator = new FrentUnityAllocator();
            NativeWorld world = allocator.CreateWorld(64);
            try
            {
                int entityCountSpanningManyChunks = 6000;
                Entity[] spawned = new Entity[entityCountSpanningManyChunks];
                for (int i = 0; i < spawned.Length; i++)
                    spawned[i] = world.CreateEntity(new EditorTestChunkStamp());

                NativeQuery stamped = world.Query().With<EditorTestChunkStamp>().Build();
                int chunkCountBeforeRun = stamped.CalculateChunkCount();
                stamped.RunBurst(new WriteChunkIndexIntoEveryRow { StampColumn = ComponentType<EditorTestChunkStamp>.Value }, world);

                bool[] chunkIndexSeen = new bool[chunkCountBeforeRun];
                for (int i = 0; i < spawned.Length; i++)
                {
                    int chunkIndexPlusOne = world.GetComponent<EditorTestChunkStamp>(spawned[i]).ChunkIndexPlusOne;
                    Assert.IsTrue(chunkIndexPlusOne >= 1 && chunkIndexPlusOne <= chunkCountBeforeRun, "every row is stamped with a valid chunk index");
                    chunkIndexSeen[chunkIndexPlusOne - 1] = true;
                }
                for (int chunkIndex = 0; chunkIndex < chunkCountBeforeRun; chunkIndex++)
                    Assert.IsTrue(chunkIndexSeen[chunkIndex], "every chunk index in the query was visited");
            }
            finally
            {
                FrentJobSafety.DisposeWorld(ref world);
            }
        }

        [Test]
        public void ScheduleOnEmptyQueryReturnsTheDependencyAndSchedulesNothing()
        {
            FrentUnityAllocator allocator = new FrentUnityAllocator();
            NativeWorld world = allocator.CreateWorld(64);
            try
            {
                NativeQuery nothingMatches = world.Query().With<EditorTestChunkStamp>().Build();
                JobHandle dependency = default;
                JobHandle returned = nothingMatches.ScheduleBurst(new WriteChunkIndexIntoEveryRow { StampColumn = ComponentType<EditorTestChunkStamp>.Value }, world, dependency);
                returned.Complete();
                Assert.AreEqual(0, nothingMatches.CalculateChunkCount());
            }
            finally
            {
                FrentJobSafety.DisposeWorld(ref world);
            }
        }
    }
}
