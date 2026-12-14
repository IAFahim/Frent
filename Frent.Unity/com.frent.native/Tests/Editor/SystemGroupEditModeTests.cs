using System;
using Frent.Native;
using Frent.Native.UnityBridge;
using Frent.Native.UnityBridge.EditorTests;
using NUnit.Framework;
using Unity.Jobs;

[assembly: RegisterGenericJobType(typeof(ForEachJob<CountDownLifetime, EditorTestLifetime>))]
[assembly: RegisterGenericJobType(typeof(ChunkJobParallel<DestroyExpired>))]

namespace Frent.Native.UnityBridge.EditorTests
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    public struct EditorTestLifetime { public float Seconds; }

    public struct CountDownLifetime : IForEach<EditorTestLifetime>
    {
        public float Seconds;

        public void Execute(ref EditorTestLifetime lifetime)
        {
            lifetime.Seconds -= Seconds;
        }
    }

    public unsafe struct DestroyExpired : IChunkJob
    {
        public ComponentType LifetimeColumn;
        public EntityCommandBuffer.ParallelWriter Commands;

        public void Execute(in ChunkView chunk, int chunkIndexInQuery)
        {
            ChunkView rows = chunk;
            EditorTestLifetime* lifetimes = rows.GetComponents<EditorTestLifetime>(LifetimeColumn);
            EntityCommandBuffer.ParallelWriter commands = Commands.ForThread(rows.ThreadIndex);
            for (int row = 0; row < rows.Count; row++)
                if (lifetimes[row].Seconds <= 0f)
                    commands.DestroyEntity(chunkIndexInQuery, rows.Entities[row]);
        }
    }

    /// <summary>Writes Position and Velocity (a ForEach writes every type it passes by ref).</summary>
    public struct MoveSystem : IFrentJobSystem
    {
        NativeQuery movers;

        public static SystemDesc Access => default(SystemDesc).Write<EditorTestPosition>().Write<EditorTestVelocity>();

        public void OnCreate(ref FrentSystemContext context)
        {
            movers = context.World.Query().With<EditorTestPosition>().With<EditorTestVelocity>().Build();
        }

        public JobHandle OnUpdate(ref FrentSystemContext context)
        {
            return movers.ScheduleForEach<AddVelocityTimesSeconds, EditorTestPosition, EditorTestVelocity>(
                new AddVelocityTimesSeconds { Seconds = context.DeltaTime }, context.World, context.Dependency);
        }

        public void OnDestroy(ref FrentSystemContext context) { }
    }

    /// <summary>Writes Lifetime only: independent of <see cref="MoveSystem"/>.</summary>
    public struct AgeSystem : IFrentJobSystem
    {
        NativeQuery aging;

        public static SystemDesc Access => default(SystemDesc).Write<EditorTestLifetime>();

        public void OnCreate(ref FrentSystemContext context)
        {
            aging = context.World.Query().With<EditorTestLifetime>().Build();
        }

        public JobHandle OnUpdate(ref FrentSystemContext context)
        {
            return aging.ScheduleForEach<CountDownLifetime, EditorTestLifetime>(
                new CountDownLifetime { Seconds = context.DeltaTime }, context.World, context.Dependency);
        }

        public void OnDestroy(ref FrentSystemContext context) { }
    }

    /// <summary>Reads Position and Lifetime, so it depends on both systems above; destroys through its command buffer.</summary>
    public struct DespawnSystem : IFrentJobSystem
    {
        NativeQuery expiring;
        ComponentType lifetimeColumn;

        public static SystemDesc Access => default(SystemDesc).Read<EditorTestPosition>().Read<EditorTestLifetime>();

        public void OnCreate(ref FrentSystemContext context)
        {
            expiring = context.World.Query().With<EditorTestPosition>().With<EditorTestLifetime>().Build();
            lifetimeColumn = ComponentType<EditorTestLifetime>.Value;
        }

        public JobHandle OnUpdate(ref FrentSystemContext context)
        {
            DestroyExpired job = new DestroyExpired { LifetimeColumn = lifetimeColumn, Commands = context.CommandBuffer.AsParallelWriter() };
            return expiring.ScheduleBurst(job, context.World, context.Access, context.Dependency);
        }

        public void OnDestroy(ref FrentSystemContext context) { }
    }

    /// <summary>Declares that it only reads Position, then schedules a ForEach that writes it.</summary>
    public struct UnderDeclaredPositionWriterSystem : IFrentJobSystem
    {
        NativeQuery positions;

        public static SystemDesc Access => default(SystemDesc).Read<EditorTestPosition>();

        public void OnCreate(ref FrentSystemContext context)
        {
            positions = context.World.Query().With<EditorTestPosition>().Build();
        }

        public JobHandle OnUpdate(ref FrentSystemContext context)
        {
            return positions.ScheduleForEach<ShiftPosition, EditorTestPosition>(new ShiftPosition { By = 1f }, context.World, context.Dependency);
        }

        public void OnDestroy(ref FrentSystemContext context) { }
    }

    public struct PositionReaderSystem : IFrentJobSystem
    {
        NativeQuery positions;
        ComponentType positionColumn;

        public static SystemDesc Access => default(SystemDesc).Read<EditorTestPosition>();

        public void OnCreate(ref FrentSystemContext context)
        {
            positions = context.World.Query().With<EditorTestPosition>().Build();
            positionColumn = ComponentType<EditorTestPosition>.Value;
        }

        public JobHandle OnUpdate(ref FrentSystemContext context)
        {
            return positions.ScheduleBurst(new TouchPositionsReadOnly { PositionColumn = positionColumn }, context.World, context.Access, context.Dependency);
        }

        public void OnDestroy(ref FrentSystemContext context) { }
    }

    /// <summary>Exclusive: creates an entity directly on the main thread, which needs every earlier job to be complete.</summary>
    public struct SpawnOneExclusiveSystem : IFrentJobSystem
    {
        public int Spawned;

        public void OnCreate(ref FrentSystemContext context) { }

        public JobHandle OnUpdate(ref FrentSystemContext context)
        {
            FrentJobSafety.CheckStructuralChange(context.World);
            context.World.CreateEntity(new EditorTestPosition { X = -1f }, new EditorTestVelocity { X = 0f }, new EditorTestLifetime { Seconds = 100f });
            Spawned++;
            return context.Dependency;
        }

        public void OnDestroy(ref FrentSystemContext context) { }
    }

    public sealed class SystemGroupEditModeTests
    {
        [Test]
        public void TwoIndependentSystemsAndOneDependentRunAsChainedJobsAndPlayBackAtTheSyncPoint()
        {
            FrentUnityAllocator allocator = new FrentUnityAllocator();
            NativeWorld world = allocator.CreateWorld(64);
            FrentSystemGroup group = new FrentSystemGroup(world);
            try
            {
                int entityCount = 4000;
                Entity[] spawned = new Entity[entityCount];
                for (int i = 0; i < entityCount; i++)
                    spawned[i] = world.CreateEntity(new EditorTestPosition { X = i }, new EditorTestVelocity { X = 2f },
                        new EditorTestLifetime { Seconds = i % 2 == 0 ? 0.5f : 5f });

                SystemId move = group.Add(new MoveSystem(), MoveSystem.Access);
                SystemId age = group.Add(new AgeSystem(), AgeSystem.Access);
                SystemId despawn = group.Add(new DespawnSystem(), DespawnSystem.Access);

                Assert.AreEqual(0, group.GetDependencies(move).Length, "Move depends on nothing");
                Assert.AreEqual(0, group.GetDependencies(age).Length, "Age is independent of Move");
                SystemId[] despawnDependsOn = group.GetDependencies(despawn);
                Assert.AreEqual(2, despawnDependsOn.Length, "Despawn depends on Move and Age");
                Assert.AreEqual(move, despawnDependsOn[0]);
                Assert.AreEqual(age, despawnDependsOn[1]);

                group.Update(1f);
                Assert.IsTrue(group.HasScheduledFrame);
                group.CompleteAndPlayBack();

                Assert.AreEqual(entityCount / 2, world.EntityCount, "entities whose lifetime ran out were destroyed at the sync point");
                for (int i = 0; i < entityCount; i++)
                {
                    bool shouldLive = i % 2 != 0;
                    Assert.AreEqual(shouldLive, world.Exists(spawned[i]));
                    if (shouldLive)
                    {
                        Assert.AreEqual(i + 2f, world.GetComponent<EditorTestPosition>(spawned[i]).X);
                        Assert.AreEqual(4f, world.GetComponent<EditorTestLifetime>(spawned[i]).Seconds);
                    }
                }
            }
            finally
            {
                group.Dispose();
                FrentJobSafety.DisposeWorld(ref world);
            }
        }

        [Test]
        public void UpdateBeforeTheSyncPointOfThePreviousFrameThrows()
        {
            FrentUnityAllocator allocator = new FrentUnityAllocator();
            NativeWorld world = allocator.CreateWorld(64);
            FrentSystemGroup group = new FrentSystemGroup(world);
            try
            {
                world.CreateEntity(new EditorTestLifetime { Seconds = 10f });
                group.Add(new AgeSystem(), AgeSystem.Access);
                group.Update(1f);
                Assert.Catch<InvalidOperationException>(() => group.Update(1f));
                group.CompleteAndPlayBack();
                Assert.DoesNotThrow(() => group.Update(1f));
                group.CompleteAndPlayBack();
            }
            finally
            {
                group.Dispose();
                FrentJobSafety.DisposeWorld(ref world);
            }
        }

        [Test]
        public void AnExclusiveSystemRunsAfterEveryEarlierJobCompletedAndMayChangeTheStructure()
        {
            FrentUnityAllocator allocator = new FrentUnityAllocator();
            NativeWorld world = allocator.CreateWorld(64);
            FrentSystemGroup group = new FrentSystemGroup(world);
            try
            {
                for (int i = 0; i < 2000; i++)
                    world.CreateEntity(new EditorTestPosition { X = i }, new EditorTestVelocity { X = 1f }, new EditorTestLifetime { Seconds = 10f });
                group.Add(new MoveSystem(), MoveSystem.Access);
                group.Add(new AgeSystem(), AgeSystem.Access);
                SystemId spawner = group.Add(new SpawnOneExclusiveSystem(), default(SystemDesc).Exclusive());
                group.Add(new DespawnSystem(), DespawnSystem.Access);

                Assert.DoesNotThrow(() => group.Update(1f));
                group.CompleteAndPlayBack();
                Assert.AreEqual(1, group.Get<SpawnOneExclusiveSystem>(spawner).Spawned);
                Assert.AreEqual(2001, world.EntityCount);
            }
            finally
            {
                group.Dispose();
                FrentJobSafety.DisposeWorld(ref world);
            }
        }

        [Test]
        public void ASystemThatWritesWhatItDeclaredReadOnlyIsReportedAgainstAConcurrentReader()
        {
            if (!FrentJobSafety.Enabled)
                Assert.Ignore("Job safety checks are off in this Editor (ENABLE_UNITY_COLLECTIONS_CHECKS is not defined)");
            FrentUnityAllocator allocator = new FrentUnityAllocator();
            NativeWorld world = allocator.CreateWorld(64);
            FrentSystemGroup group = new FrentSystemGroup(world);
            try
            {
                for (int i = 0; i < 2000; i++)
                    world.CreateEntity(new EditorTestPosition { X = i });
                SystemId writer = group.Add(new UnderDeclaredPositionWriterSystem(), UnderDeclaredPositionWriterSystem.Access);
                SystemId reader = group.Add(new PositionReaderSystem(), PositionReaderSystem.Access);
                Assert.AreEqual(0, group.GetDependencies(reader).Length, "both declared reads, so the graph runs them together");

                Assert.Catch<InvalidOperationException>(() => group.Update(1f), "the writer's real access conflicts with the reader");
                group.CompleteAndPlayBack();
                Assert.AreEqual(0, group.GetDependencies(writer).Length);
            }
            finally
            {
                group.Dispose();
                FrentJobSafety.DisposeWorld(ref world);
            }
        }
    }
}
