using System;
using Frent.Native;
using Frent.Native.UnityBridge;
using Frent.Native.UnityBridge.EditorTests;
using NUnit.Framework;
using Unity.Jobs;

[assembly: RegisterGenericJobType(typeof(ForEachJob<ScaleVelocity, EditorTestVelocity>))]
[assembly: RegisterGenericJobType(typeof(ForEachJob<ShiftPosition, EditorTestPosition>))]
[assembly: RegisterGenericJobType(typeof(ChunkJobParallel<TouchPositionsReadOnly>))]

namespace Frent.Native.UnityBridge.EditorTests
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    public struct ScaleVelocity : IForEach<EditorTestVelocity>
    {
        public float Factor;

        public void Execute(ref EditorTestVelocity velocity)
        {
            velocity.X *= Factor;
        }
    }

    public struct ShiftPosition : IForEach<EditorTestPosition>
    {
        public float By;

        public void Execute(ref EditorTestPosition position)
        {
            position.X += By;
        }
    }

    /// <summary>Stands for a job that only reads positions: what it reads does not matter, its declared access does.</summary>
    public unsafe struct TouchPositionsReadOnly : IChunkJob
    {
        public ComponentType PositionColumn;

        public void Execute(in ChunkView chunk, int chunkIndexInQuery)
        {
            ChunkView rows = chunk;
            _ = rows.GetComponents<EditorTestPosition>(PositionColumn);
        }
    }

    /// <summary>
    /// The Unity job-safety integration (FrentJobSafety). Each test schedules real jobs and expects Unity's job debugger, or
    /// a FrentJobSafety check, to throw. Ignored when the Editor runs without ENABLE_UNITY_COLLECTIONS_CHECKS (Jobs > Burst >
    /// Safety Checks off).
    /// </summary>
    public sealed class JobSafetyEditModeTests
    {
        const int EntityCountSpanningManyChunks = 3000;

        FrentUnityAllocator allocator;
        NativeWorld world;
        NativeQuery movers;
        NativeQuery positionsOnly;
        NativeQuery velocitiesOnly;
        Entity firstEntity;

        [SetUp]
        public void CreateWorldWithMovers()
        {
            if (!FrentJobSafety.Enabled)
                Assert.Ignore("Job safety checks are off in this Editor (ENABLE_UNITY_COLLECTIONS_CHECKS is not defined)");
            allocator = new FrentUnityAllocator();
            world = allocator.CreateWorld(64);
            firstEntity = world.CreateEntity(new EditorTestPosition { X = 0 }, new EditorTestVelocity { X = 1 });
            for (int i = 1; i < EntityCountSpanningManyChunks; i++)
                world.CreateEntity(new EditorTestPosition { X = i }, new EditorTestVelocity { X = 1 });
            movers = world.Query().With<EditorTestPosition>().With<EditorTestVelocity>().Build();
            positionsOnly = world.Query().With<EditorTestPosition>().Build();
            velocitiesOnly = world.Query().With<EditorTestVelocity>().Build();
        }

        [TearDown]
        public void DisposeWorld()
        {
            if (world.IsCreated)
                FrentJobSafety.DisposeWorld(ref world);
        }

        static SystemDesc ReadsPosition() => default(SystemDesc).Read<EditorTestPosition>();

        TouchPositionsReadOnly PositionReader() => new TouchPositionsReadOnly { PositionColumn = ComponentType<EditorTestPosition>.Value };

        [Test]
        public void TwoWritersOfOneComponentWithoutDependencyAreReportedWhenTheSecondIsScheduled()
        {
            JobHandle first = movers.ScheduleForEach<AddVelocityTimesSeconds, EditorTestPosition, EditorTestVelocity>(
                new AddVelocityTimesSeconds { Seconds = 1f }, world);
            try
            {
                Assert.Catch<InvalidOperationException>(() =>
                    positionsOnly.ScheduleForEach<ShiftPosition, EditorTestPosition>(new ShiftPosition { By = 1f }, world).Complete());
            }
            finally
            {
                first.Complete();
            }
        }

        [Test]
        public void TwoWritersOfOneComponentChainedByDependencyAreAccepted()
        {
            JobHandle first = movers.ScheduleForEach<AddVelocityTimesSeconds, EditorTestPosition, EditorTestVelocity>(
                new AddVelocityTimesSeconds { Seconds = 1f }, world);
            JobHandle second = default;
            try
            {
                Assert.DoesNotThrow(() =>
                    second = positionsOnly.ScheduleForEach<ShiftPosition, EditorTestPosition>(new ShiftPosition { By = 1f }, world, first));
            }
            finally
            {
                JobHandle.CombineDependencies(first, second).Complete();
            }
            Assert.AreEqual(0f + 1f + 1f, world.GetComponent<EditorTestPosition>(firstEntity).X, "both jobs ran");
        }

        [Test]
        public void TwoReadersOfOneComponentRunTogether()
        {
            JobHandle first = positionsOnly.ScheduleBurst(PositionReader(), world, ReadsPosition());
            JobHandle second = default;
            try
            {
                Assert.DoesNotThrow(() => second = positionsOnly.ScheduleBurst(PositionReader(), world, ReadsPosition()));
            }
            finally
            {
                JobHandle.CombineDependencies(first, second).Complete();
            }
        }

        [Test]
        public void AReaderScheduledWhileAWriterOfItsComponentRunsIsReported()
        {
            JobHandle writer = positionsOnly.ScheduleForEach<ShiftPosition, EditorTestPosition>(new ShiftPosition { By = 1f }, world);
            try
            {
                Assert.Catch<InvalidOperationException>(() =>
                    positionsOnly.ScheduleBurst(PositionReader(), world, ReadsPosition()).Complete());
            }
            finally
            {
                writer.Complete();
            }
        }

        [Test]
        public void AChunkJobWithoutDeclaredAccessWritesItsQueryTypes()
        {
            JobHandle reader = positionsOnly.ScheduleBurst(PositionReader(), world, ReadsPosition());
            try
            {
                Assert.Catch<InvalidOperationException>(() =>
                    positionsOnly.ScheduleBurst(PositionReader(), world).Complete(), "undeclared chunk jobs count as writers of Position");
            }
            finally
            {
                reader.Complete();
            }
        }

        [Test]
        public void WritersOfDifferentComponentsRunTogether()
        {
            JobHandle positions = positionsOnly.ScheduleForEach<ShiftPosition, EditorTestPosition>(new ShiftPosition { By = 1f }, world);
            JobHandle velocities = default;
            try
            {
                Assert.DoesNotThrow(() =>
                    velocities = velocitiesOnly.ScheduleForEach<ScaleVelocity, EditorTestVelocity>(new ScaleVelocity { Factor = 2f }, world));
            }
            finally
            {
                JobHandle.CombineDependencies(positions, velocities).Complete();
            }
        }

        [Test]
        public void TheSameComponentInTwoWorldsIsNotAConflict()
        {
            NativeWorld other = allocator.CreateWorld(64);
            JobHandle here = default;
            JobHandle there = default;
            try
            {
                for (int i = 0; i < 100; i++)
                    other.CreateEntity(new EditorTestPosition { X = i });
                NativeQuery otherPositions = other.Query().With<EditorTestPosition>().Build();
                here = positionsOnly.ScheduleForEach<ShiftPosition, EditorTestPosition>(new ShiftPosition { By = 1f }, world);
                Assert.DoesNotThrow(() =>
                    there = otherPositions.ScheduleForEach<ShiftPosition, EditorTestPosition>(new ShiftPosition { By = 1f }, other));
            }
            finally
            {
                JobHandle.CombineDependencies(here, there).Complete();
                FrentJobSafety.DisposeWorld(ref other);
            }
        }

        [Test]
        public void AnExclusiveJobConflictsWithAnyOtherJobOfTheWorld()
        {
            JobHandle reader = positionsOnly.ScheduleBurst(PositionReader(), world, ReadsPosition());
            try
            {
                Assert.Catch<InvalidOperationException>(() =>
                    velocitiesOnly.ScheduleBurst(PositionReader(), world, default(SystemDesc).Exclusive()).Complete());
            }
            finally
            {
                reader.Complete();
            }
        }

        [Test]
        public void StructuralChangeCheckReportsARunningJobUntilItIsCompleted()
        {
            JobHandle reader = positionsOnly.ScheduleBurst(PositionReader(), world, ReadsPosition());
            try
            {
                Assert.Catch<InvalidOperationException>(() => FrentJobSafety.CheckStructuralChange(world));
            }
            finally
            {
                reader.Complete();
            }
            Assert.DoesNotThrow(() => FrentJobSafety.CheckStructuralChange(world));
        }

        [Test]
        public void PlaybackThroughFrentJobSafetyReportsARunningJobAndAppliesNothing()
        {
            EntityCommandBuffer commands = world.CreateCommandBuffer();
            try
            {
                commands.DestroyEntity(firstEntity);
                JobHandle reader = positionsOnly.ScheduleBurst(PositionReader(), world, ReadsPosition());
                try
                {
                    Assert.Catch<InvalidOperationException>(() => FrentJobSafety.PlayBack(commands, ref world));
                    Assert.AreEqual(EntityCountSpanningManyChunks, world.EntityCount, "the refused playback changed nothing");
                }
                finally
                {
                    reader.Complete();
                }
                FrentJobSafety.PlayBack(commands, ref world);
                Assert.AreEqual(EntityCountSpanningManyChunks - 1, world.EntityCount);
            }
            finally
            {
                commands.Dispose();
            }
        }

        [Test]
        public void DisposingTheWorldWhileAJobRunsIsReportedAndKeepsTheWorld()
        {
            JobHandle reader = positionsOnly.ScheduleBurst(PositionReader(), world, ReadsPosition());
            try
            {
                Assert.Catch<InvalidOperationException>(() => FrentJobSafety.DisposeWorld(ref world));
                Assert.IsTrue(world.IsCreated, "a refused dispose frees nothing");
            }
            finally
            {
                reader.Complete();
            }
        }

        [Test]
        public void MainThreadAccessChecksFollowTheRunningJobsAccess()
        {
            ComponentType position = ComponentType<EditorTestPosition>.Value;
            ComponentType velocity = ComponentType<EditorTestVelocity>.Value;
            JobHandle reader = positionsOnly.ScheduleBurst(PositionReader(), world, ReadsPosition());
            try
            {
                Assert.DoesNotThrow(() => FrentJobSafety.CheckReadComponent(world, position), "reading what a job reads is fine");
                Assert.Catch<InvalidOperationException>(() => FrentJobSafety.CheckWriteComponent(world, position), "writing what a job reads is not");
                Assert.DoesNotThrow(() => FrentJobSafety.CheckWriteComponent(world, velocity), "the job does not touch Velocity");
            }
            finally
            {
                reader.Complete();
            }
            Assert.DoesNotThrow(() => FrentJobSafety.CheckWriteComponent(world, position));
        }
    }
}
