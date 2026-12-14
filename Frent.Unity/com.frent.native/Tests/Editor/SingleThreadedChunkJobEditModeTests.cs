using System;
using Frent.Native;
using Frent.Native.UnityBridge;
using Frent.Native.UnityBridge.EditorTests;
using NUnit.Framework;
using Unity.Jobs;

[assembly: RegisterGenericJobType(typeof(ChunkJob<NumberRowsInVisitOrder>))]
[assembly: RegisterGenericJobType(typeof(ChunkJob<TouchPositionsReadOnly>))]

namespace Frent.Native.UnityBridge.EditorTests
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    public struct EditorTestSequence { public int Number; }

    /// <summary>Numbers rows from one running count, so a second job copy (a count restarting at 1) shows as a repeat.</summary>
    public unsafe struct NumberRowsInVisitOrder : IChunkJob
    {
        public ComponentType SequenceColumn;
        public int RowsNumberedSoFar;
        public int ChunksVisited;
        public int ChunkIndexOutOfOrder;

        public void Execute(in ChunkView chunk, int chunkIndexInQuery)
        {
            if (chunkIndexInQuery != ChunksVisited)
                ChunkIndexOutOfOrder = 1;
            ChunksVisited++;
            ChunkView rows = chunk;
            EditorTestSequence* sequence = rows.GetComponents<EditorTestSequence>(SequenceColumn);
            for (int row = 0; row < rows.Count; row++)
                sequence[row].Number = ++RowsNumberedSoFar;
        }
    }

    /// <summary>
    /// The single-threaded IJob path (<see cref="ChunkJob{TJob}"/>, <c>ScheduleBurstSingleThreaded</c>,
    /// <c>RunBurstSingleThreaded</c>): one job copy over every chunk in order, and the same access registration with
    /// FrentJobSafety as the parallel path. The safety tests are ignored without ENABLE_UNITY_COLLECTIONS_CHECKS.
    /// </summary>
    public sealed class SingleThreadedChunkJobEditModeTests
    {
        static NumberRowsInVisitOrder Numbering() => new NumberRowsInVisitOrder { SequenceColumn = ComponentType<EditorTestSequence>.Value };

        static TouchPositionsReadOnly PositionReader() => new TouchPositionsReadOnly { PositionColumn = ComponentType<EditorTestPosition>.Value };

        static SystemDesc ReadsPosition() => default(SystemDesc).Read<EditorTestPosition>();

        [Test]
        public void ScheduleBurstSingleThreadedNumbersEveryRowOnceWithOneJobCopyForAllChunks()
        {
            FrentUnityAllocator allocator = new FrentUnityAllocator();
            NativeWorld world = allocator.CreateWorld(64);
            try
            {
                int entityCountSpanningManyChunks = 5000;
                Entity[] spawned = new Entity[entityCountSpanningManyChunks];
                for (int i = 0; i < spawned.Length; i++)
                    spawned[i] = world.CreateEntity(new EditorTestSequence());

                NativeQuery numbered = world.Query().With<EditorTestSequence>().Build();
                Assert.IsTrue(numbered.CalculateChunkCount() > 1, "the test needs more than one chunk");
                numbered.ScheduleBurstSingleThreaded(Numbering(), world).Complete();

                bool[] numberSeen = new bool[entityCountSpanningManyChunks + 1];
                for (int i = 0; i < spawned.Length; i++)
                {
                    int number = world.GetComponent<EditorTestSequence>(spawned[i]).Number;
                    Assert.IsTrue(number >= 1 && number <= entityCountSpanningManyChunks, "every row is numbered from one running count");
                    Assert.IsFalse(numberSeen[number], "no number repeats, so one job copy ran over all chunks");
                    numberSeen[number] = true;
                }
            }
            finally
            {
                FrentJobSafety.DisposeWorld(ref world);
            }
        }

        [Test]
        public void RunBurstSingleThreadedVisitsChunksInOrderAndCopiesJobStateBack()
        {
            FrentUnityAllocator allocator = new FrentUnityAllocator();
            NativeWorld world = allocator.CreateWorld(64);
            try
            {
                int entityCountSpanningManyChunks = 6000;
                for (int i = 0; i < entityCountSpanningManyChunks; i++)
                    world.CreateEntity(new EditorTestSequence());

                NativeQuery numbered = world.Query().With<EditorTestSequence>().Build();
                int chunkCountBeforeRun = numbered.CalculateChunkCount();
                NumberRowsInVisitOrder job = Numbering();
                numbered.RunBurstSingleThreaded(ref job, world);

                Assert.AreEqual(entityCountSpanningManyChunks, job.RowsNumberedSoFar, "the final job state comes back to the caller");
                Assert.AreEqual(chunkCountBeforeRun, job.ChunksVisited);
                Assert.AreEqual(0, job.ChunkIndexOutOfOrder, "chunks run in chunkIndexInQuery order");
            }
            finally
            {
                FrentJobSafety.DisposeWorld(ref world);
            }
        }

        [Test]
        public void SingleThreadedOnEmptyQueryReturnsTheDependencyAndLeavesTheJobUnchanged()
        {
            FrentUnityAllocator allocator = new FrentUnityAllocator();
            NativeWorld world = allocator.CreateWorld(64);
            try
            {
                NativeQuery nothingMatches = world.Query().With<EditorTestSequence>().Build();
                NumberRowsInVisitOrder job = Numbering();
                job.RowsNumberedSoFar = 7;
                nothingMatches.ScheduleBurstSingleThreaded(job, world, default(JobHandle)).Complete();
                nothingMatches.RunBurstSingleThreaded(ref job, world);
                Assert.AreEqual(7, job.RowsNumberedSoFar);
                Assert.AreEqual(0, job.ChunksVisited);
            }
            finally
            {
                FrentJobSafety.DisposeWorld(ref world);
            }
        }

        [Test]
        public void SingleThreadedJobTakesPartInJobSafetyLikeTheParallelPath()
        {
            if (!FrentJobSafety.Enabled)
                Assert.Ignore("Job safety checks are off in this Editor (ENABLE_UNITY_COLLECTIONS_CHECKS is not defined)");
            FrentUnityAllocator allocator = new FrentUnityAllocator();
            NativeWorld world = allocator.CreateWorld(64);
            try
            {
                for (int i = 0; i < 3000; i++)
                    world.CreateEntity(new EditorTestPosition { X = i });
                NativeQuery positions = world.Query().With<EditorTestPosition>().Build();

                JobHandle parallelReader = positions.ScheduleBurst(PositionReader(), world, ReadsPosition());
                JobHandle singleThreadedReader = default;
                try
                {
                    Assert.DoesNotThrow(() =>
                        singleThreadedReader = positions.ScheduleBurstSingleThreaded(PositionReader(), world, ReadsPosition()),
                        "a declared reader runs next to another reader");
                    Assert.Catch<InvalidOperationException>(() =>
                        positions.ScheduleBurstSingleThreaded(PositionReader(), world).Complete(),
                        "an undeclared single-threaded chunk job writes its query types, like ScheduleBurst");
                    Assert.Catch<InvalidOperationException>(() => FrentJobSafety.CheckStructuralChange(world),
                        "a running single-threaded job blocks structural changes");
                }
                finally
                {
                    JobHandle.CombineDependencies(parallelReader, singleThreadedReader).Complete();
                }

                JobHandle writer = positions.ScheduleBurstSingleThreaded(PositionReader(), world);
                JobHandle chained = default;
                try
                {
                    Assert.DoesNotThrow(() =>
                        chained = positions.ScheduleBurstSingleThreaded(PositionReader(), world, writer),
                        "a second writer chained by dependsOn is accepted");
                }
                finally
                {
                    JobHandle.CombineDependencies(writer, chained).Complete();
                }
                Assert.DoesNotThrow(() => FrentJobSafety.CheckStructuralChange(world));
            }
            finally
            {
                FrentJobSafety.DisposeWorld(ref world);
            }
        }
    }
}
