using Frent.Native;
using Frent.Native.UnityBridge;
using Frent.Native.UnityBridge.EditorTests;
using NUnit.Framework;
using Unity.Jobs;

[assembly: RegisterGenericJobType(typeof(ForEachJob<AddVelocityTimesSeconds, EditorTestPosition, EditorTestVelocity>))]
[assembly: RegisterGenericJobType(typeof(ChunkJobParallel<DestroyEntitiesWithNoHealth>))]
[assembly: RegisterGenericJobType(typeof(ChunkJobParallel<WriteChunkIndexIntoEveryRow>))]
[assembly: RegisterGenericJobType(typeof(ChunkJobParallel<WriteChunkIndexFromALargeJobStruct>))]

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

    /// <summary>A 64-byte component, so that a test reaches 2 MiB chunk slabs with few entities.</summary>
    public unsafe struct EditorTestWideRow { public fixed float Values[16]; }

    /// <summary>Repeats a type argument on purpose: the schedule must refuse it.</summary>
    public struct AddPositionToItself : IForEach<EditorTestPosition, EditorTestPosition>
    {
        public void Execute(ref EditorTestPosition a, ref EditorTestPosition b) { a.X += b.X; }
    }

    /// <summary><see cref="WriteChunkIndexIntoEveryRow"/> with 512 bytes of ballast: too large for the inline payload.</summary>
    public unsafe struct WriteChunkIndexFromALargeJobStruct : IChunkJob
    {
        public ComponentType StampColumn;
        public fixed ulong Ballast[64];

        public void Execute(in ChunkView chunk, int chunkIndexInQuery)
        {
            ChunkView rows = chunk;
            EditorTestChunkStamp* stamps = rows.GetComponents<EditorTestChunkStamp>(StampColumn);
            for (int row = 0; row < rows.Count; row++)
                stamps[row].ChunkIndexPlusOne = chunkIndexInQuery + 1 + (int)Ballast[63];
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

        [Test]
        public void EveryBatchSizeVisitsEveryChunkOnceWithItsIndexAcrossArchetypes()
        {
            int savedChunksPerBatch = FrentJobBatching.ChunksPerBatch;
            FrentUnityAllocator allocator = new FrentUnityAllocator();
            NativeWorld world = allocator.CreateWorld(64);
            try
            {
                // Two archetypes, so batches cross an archetype boundary.
                Entity[] spawned = new Entity[9000];
                for (int i = 0; i < spawned.Length; i++)
                    spawned[i] = i % 2 == 0
                        ? world.CreateEntity(new EditorTestChunkStamp(), new EditorTestPosition { X = i }, new EditorTestVelocity { X = 1 })
                        : world.CreateEntity(new EditorTestChunkStamp(), new EditorTestPosition { X = i }, new EditorTestVelocity { X = 1 }, new EditorTestHealth());
                NativeQuery stamped = world.Query().With<EditorTestChunkStamp>().Build();
                NativeQuery movers = world.Query().With<EditorTestPosition>().With<EditorTestVelocity>().Build();
                int chunkCount = stamped.CalculateChunkCount();
                Assert.IsTrue(chunkCount > 8, "the test needs many chunks");

                int[] batchSizes = { 1, 3, chunkCount + 5, 0 };
                for (int pass = 0; pass < batchSizes.Length; pass++)
                {
                    FrentJobBatching.ChunksPerBatch = batchSizes[pass];
                    int perBatch = FrentJobBatching.GetChunksPerBatch(chunkCount);
                    Assert.IsTrue(perBatch >= 1 && (batchSizes[pass] == 0 || perBatch == batchSizes[pass]), "the batch size in use");

                    stamped.ScheduleBurst(new WriteChunkIndexIntoEveryRow { StampColumn = ComponentType<EditorTestChunkStamp>.Value }, world).Complete();
                    movers.ScheduleForEach<AddVelocityTimesSeconds, EditorTestPosition, EditorTestVelocity>(new AddVelocityTimesSeconds { Seconds = 1f }, world).Complete();

                    int[] rowsPerChunk = new int[chunkCount];
                    for (int i = 0; i < spawned.Length; i++)
                    {
                        int chunkIndexPlusOne = world.GetComponent<EditorTestChunkStamp>(spawned[i]).ChunkIndexPlusOne;
                        Assert.IsTrue(chunkIndexPlusOne >= 1 && chunkIndexPlusOne <= chunkCount, "every row is stamped with a valid chunk index");
                        rowsPerChunk[chunkIndexPlusOne - 1]++;
                        Assert.AreEqual(i + pass + 1f, world.GetComponent<EditorTestPosition>(spawned[i]).X, "the ForEach moved every row exactly once per pass");
                        world.SetComponent(spawned[i], new EditorTestChunkStamp());
                    }
                    int chunkIndex = 0;
                    foreach (ChunkView chunk in stamped.GetChunkIterator())
                        Assert.AreEqual(chunk.Count, rowsPerChunk[chunkIndex++], "each chunk index stamps exactly its own chunk's rows");
                    Assert.AreEqual(chunkCount, chunkIndex);
                }
            }
            finally
            {
                FrentJobBatching.ChunksPerBatch = savedChunksPerBatch;
                FrentJobSafety.DisposeWorld(ref world);
            }
        }

        [Test]
        public void DefaultBatchingCutsAQueryIntoAFewBatchesPerJobThread()
        {
            int savedChunksPerBatch = FrentJobBatching.ChunksPerBatch;
            int savedBatchesPerWorker = FrentJobBatching.BatchesPerWorker;
            try
            {
                FrentJobBatching.ChunksPerBatch = 0;
                FrentJobBatching.BatchesPerWorker = 4;
                int threads = global::Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount + 1;
                int perBatch = FrentJobBatching.GetChunksPerBatch(1719);
                int batches = FrentJobBatching.BatchCount(1719, perBatch);
                Assert.IsTrue(batches <= threads * 4 && batches > (threads * 4) / 2 - 1, "about BatchesPerWorker batches per job thread");
                Assert.AreEqual(1, FrentJobBatching.GetChunksPerBatch(1));
                Assert.AreEqual(1, FrentJobBatching.GetChunksPerBatch(3), "never less than one chunk per batch");
                FrentJobBatching.ChunksPerBatch = 7;
                Assert.AreEqual(7, FrentJobBatching.GetChunksPerBatch(1719));
                Assert.AreEqual(246, FrentJobBatching.BatchCount(1719, 7));
            }
            finally
            {
                FrentJobBatching.ChunksPerBatch = savedChunksPerBatch;
                FrentJobBatching.BatchesPerWorker = savedBatchesPerWorker;
            }
        }

        [Test]
        public unsafe void AJobStructTooLargeForTheInlinePayloadRunsFromATempJobBlock()
        {
            Assert.IsTrue(JobPayload.FitsInline<WriteChunkIndexIntoEveryRow>(), "a small job travels inside the wrapper struct");
            Assert.IsFalse(JobPayload.FitsInline<WriteChunkIndexFromALargeJobStruct>(), "512 bytes of ballast do not fit");

            FrentUnityAllocator allocator = new FrentUnityAllocator();
            NativeWorld world = allocator.CreateWorld(64);
            try
            {
                Entity[] spawned = new Entity[3000];
                for (int i = 0; i < spawned.Length; i++)
                    spawned[i] = world.CreateEntity(new EditorTestChunkStamp());
                NativeQuery stamped = world.Query().With<EditorTestChunkStamp>().Build();
                WriteChunkIndexFromALargeJobStruct job = new WriteChunkIndexFromALargeJobStruct { StampColumn = ComponentType<EditorTestChunkStamp>.Value };
                job.Ballast[63] = 1000;
                stamped.ScheduleBurst(job, world).Complete();
                for (int i = 0; i < spawned.Length; i++)
                    Assert.IsTrue(world.GetComponent<EditorTestChunkStamp>(spawned[i]).ChunkIndexPlusOne > 1000, "the job read its ballast from the block");
            }
            finally
            {
                FrentJobSafety.DisposeWorld(ref world);
            }
        }

        [Test]
        public void ScheduleForEachRefusesARepeatedTypeArgument()
        {
            FrentUnityAllocator allocator = new FrentUnityAllocator();
            NativeWorld world = allocator.CreateWorld(64);
            try
            {
                world.CreateEntity(new EditorTestPosition { X = 1 });
                NativeQuery positions = world.Query().With<EditorTestPosition>().Build();
                Assert.Throws<System.InvalidOperationException>(() =>
                    positions.ScheduleForEach<AddPositionToItself, EditorTestPosition, EditorTestPosition>(new AddPositionToItself(), world));
            }
            finally
            {
                FrentJobSafety.DisposeWorld(ref world);
            }
        }

        [Test]
        public void HugePagesOnPutsSlabsOnTheDefaultAllocatorAndFreesThemWithTheWorld()
        {
            long defaultBlocksBefore = NativeAllocator.DefaultLiveBlocks;
            FrentUnityAllocator off = new FrentUnityAllocator(FrentHugePages.Off);
            FrentUnityAllocator on = new FrentUnityAllocator(FrentHugePages.On);
            Assert.IsFalse(off.UsesHugePages);
            Assert.IsTrue(on.UsesHugePages);

            NativeWorld world = off.CreateWorld(64);
            try
            {
                // 64-byte rows: about 240 per 16 KiB chunk, so 40,000 entities carve more than 128 chunks and reach the
                // 2 MiB slabs.
                for (int i = 0; i < 40000; i++)
                    world.CreateEntity(new EditorTestWideRow());
                Assert.AreEqual(defaultBlocksBefore, NativeAllocator.DefaultLiveBlocks, "Off keeps every block on UnsafeUtility.Malloc");
            }
            finally
            {
                FrentJobSafety.DisposeWorld(ref world);
            }

            world = on.CreateWorld(64);
            try
            {
                for (int i = 0; i < 20000; i++)
                    world.CreateEntity(new EditorTestWideRow());
                Assert.AreEqual(defaultBlocksBefore, NativeAllocator.DefaultLiveBlocks, "small slabs and tables stay on UnsafeUtility.Malloc");
                for (int i = 0; i < 20000; i++)
                    world.CreateEntity(new EditorTestWideRow());
                Assert.IsTrue(NativeAllocator.DefaultLiveBlocks > defaultBlocksBefore, "2 MiB slabs come from the default allocator");
            }
            finally
            {
                FrentJobSafety.DisposeWorld(ref world);
            }
            Assert.AreEqual(defaultBlocksBefore, NativeAllocator.DefaultLiveBlocks, "the world gives every 2 MiB slab back to the default allocator");
        }
    }
}
