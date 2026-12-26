using System;
using System.Threading;
using NUnit.Framework;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;

namespace Frent.Native.UnityBridge.EditorTests
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    public struct UnitPosition { public float X; }
    public struct UnitVelocity { public float X; }
    public struct UnitArmor { public int Value; }
    public struct UnitShield { public int Value; }
    public struct UnitRank { public int Value; }
    public struct UnitScore { public int Value; }
    public struct UnitAwake : IEnableableComponent { public int Steps; }
    public struct UnitOrder { public int Index; }
    public struct UnitTarget { public Entity Value; }
    public struct UnitHit : IBufferElementData { public int Damage; }
    public struct Leader { }

    /// <summary>A per-entity job with several components, a filter and a changed field, written as Unity's own.</summary>
    [WithAll(typeof(Leader))]
    public partial struct MoveLeadersJob : IJobEntity
    {
        public float Seconds;
        public int Moved;

        void Execute(ref UnitPosition position, in UnitVelocity velocity)
        {
            position.X += velocity.X * Seconds;
            Moved++;
        }
    }

    public partial struct NumberEntitiesJob : IJobEntity
    {
        void Execute([EntityIndexInQuery] int index, ref UnitOrder order) => order.Index = index;
    }

    public partial struct TakeHitsJob : IJobEntity
    {
        public EntityCommandBuffer.ParallelWriter Commands;

        void Execute(Entity entity, [ChunkIndexInQuery] int chunkIndex, ref UnitArmor armor, DynamicBuffer<UnitHit> hits)
        {
            for (int i = 0; i < hits.Length; i++)
                armor.Value -= hits[i].Damage;
            hits.Clear();
            if (armor.Value <= 0)
                Commands.DestroyEntity(chunkIndex, entity);
        }
    }

    public partial struct FollowTargetJob : IJobEntity
    {
        [ReadOnly] public ComponentLookup<UnitVelocity> Velocities;

        void Execute(ref UnitPosition position, in UnitTarget target)
        {
            if (Velocities.TryGetComponent(target.Value, out UnitVelocity velocity))
                position.X += velocity.X;
        }
    }

    public struct StepIfAwake : IForEach<UnitAwake>
    {
        public void Execute(ref UnitAwake awake) => awake.Steps++;
    }

    public struct AddSix : IForEach<UnitPosition, UnitVelocity, UnitArmor, UnitShield, UnitRank, UnitScore>
    {
        public void Execute(ref UnitPosition a, ref UnitVelocity b, ref UnitArmor c, ref UnitShield d, ref UnitRank e, ref UnitScore f)
            => f.Value = (int)(a.X + b.X) + c.Value + d.Value + e.Value;
    }

    public struct PointAtSelf : IForEachWithEntity<UnitTarget>
    {
        public void Execute(Entity entity, ref UnitTarget target) => target.Value = entity;
    }

    public unsafe struct SumPositions : IChunkJob
    {
        public ComponentType Position;
        public float Sum;
        public int Chunks;

        public void Execute(in ChunkView chunk, int chunkIndexInQuery)
        {
            UnitPosition* positions = chunk.GetComponents<UnitPosition>(Position);
            for (int row = 0; row < chunk.Count; row++)
                Sum += positions[row].X;
            Chunks++;
        }
    }

    public struct DoubleRuns : IChunkJob<UnitPosition, UnitVelocity>
    {
        public int Rows;

        public void Execute(in ChunkRun<UnitPosition, UnitVelocity> run, int chunkIndexInQuery)
        {
            (Span<UnitPosition> positions, Span<UnitVelocity> velocities) = run;
            for (int i = 0; i < positions.Length; i++)
                positions[i].X = 2f * velocities[i].X;
            Rows += positions.Length;
        }
    }

    /// <summary>A job of the user's own, not scheduled through a query: it holds a lookup.</summary>
    public struct SetVelocityJob : IJob
    {
        [NativeDisableUnsafePtrRestriction] public ComponentLookup<UnitVelocity> Velocities;
        public Entity Target;
        public float X;

        public void Execute() => Velocities[Target] = new UnitVelocity { X = X };
    }

    /// <summary>Frent jobs behave as Unity jobs: the same verbs, the same rules about when they are done.</summary>
    public sealed class UnityJobsEditModeTests
    {
        const int UnitCount = 3000;

        NativeWorld world;
        Entity[] units;
        NativeQuery moving;

        [SetUp]
        public void CreateUnits()
        {
            world = new FrentUnityAllocator().CreateWorld(64);
            units = new Entity[UnitCount];
            for (int i = 0; i < UnitCount; i++)
            {
                units[i] = world.CreateEntity(new UnitPosition { X = i }, new UnitVelocity { X = 1 + i % 3 });
                if (i % 2 == 0)
                    world.AddComponent<Leader>(units[i]);
            }
            moving = world.Query().With<UnitPosition>().With<UnitVelocity>().Build();
        }

        [TearDown]
        public void DisposeWorld()
        {
            if (world.IsCreated)
                world.Dispose();
        }

        float X(int unit) => world.GetComponent<UnitPosition>(units[unit]).X;

        static float Speed(int unit) => 1 + unit % 3;

        // ---- the verbs ----

        [Test]
        public void AJobEntityRunsWithTheVerbsOfUnitysOwn()
        {
            NativeQuery leaders = MoveLeadersJob.CreateQuery(world);
            JobHandle first = new MoveLeadersJob { Seconds = 1f }.ScheduleParallel(leaders);
            JobHandle second = new MoveLeadersJob { Seconds = 1f }.Schedule(leaders, first);
            second.Complete();
            MoveLeadersJob job = new MoveLeadersJob { Seconds = 1f };
            job.Run(leaders);

            Assert.AreEqual(UnitCount / 2, job.Moved, "Run keeps what Execute counts in the job struct");
            for (int i = 0; i < UnitCount; i++)
                Assert.AreEqual(i % 2 == 0 ? i + 3 * Speed(i) : i, X(i));
        }

        [Test]
        public void AJobEntityGetsEntityIndicesAcrossChunksInEveryMode()
        {
            for (int i = 0; i < UnitCount; i++)
                world.AddComponent(units[i], new UnitOrder());
            NativeQuery query = NumberEntitiesJob.CreateQuery(world);
            foreach (string mode in new[] { "ScheduleParallel", "Schedule", "Run" })
            {
                NumberEntitiesJob job = new NumberEntitiesJob();
                if (mode == "ScheduleParallel") job.ScheduleParallel(query);
                else if (mode == "Schedule") job.Schedule(query);
                else job.Run(query);

                bool[] seen = new bool[UnitCount];
                for (int i = 0; i < UnitCount; i++)
                    seen[world.GetComponent<UnitOrder>(units[i]).Index] = true;
                Assert.IsFalse(Array.Exists(seen, s => !s), mode + " numbers every entity once");
                foreach (Entity unit in units)
                    world.SetComponent(unit, new UnitOrder());
            }
        }

        [Test]
        public void AJobEntityReadsBuffersAndRecordsCommands()
        {
            for (int i = 0; i < UnitCount; i++)
            {
                world.AddComponent(units[i], new UnitArmor { Value = 10 });
                DynamicBuffer<UnitHit> hits = world.AddBuffer<UnitHit>(units[i]);
                for (int h = 0; h < i % 4; h++)
                    hits.Add(new UnitHit { Damage = 4 });
            }
            EntityCommandBuffer commands = world.CreateCommandBuffer();
            new TakeHitsJob { Commands = commands.AsParallelWriter() }.ScheduleParallel(world);
            commands.Playback(ref world); // waits for the job that records into it
            commands.Dispose();

            for (int i = 0; i < UnitCount; i++)
            {
                Assert.AreEqual(i % 4 != 3, world.Exists(units[i]), "three hits of 4 destroy a unit with armor 10");
                if (i % 4 != 3)
                    Assert.AreEqual(10 - 4 * (i % 4), world.GetComponent<UnitArmor>(units[i]).Value);
            }
        }

        [Test]
        public void APerEntityJobNeedsNoTypeArguments()
        {
            JobHandle parallel = new AddVelocity { Seconds = 1f }.ScheduleParallel(moving);
            new AddVelocity { Seconds = 1f }.Schedule(moving, parallel);
            new AddVelocity { Seconds = 1f }.Run(moving);
            for (int i = 0; i < UnitCount; i++)
                Assert.AreEqual(i + 3 * Speed(i), X(i));
        }

        [Test]
        public void APerEntityJobGetsItsEntity()
        {
            foreach (Entity unit in units)
                world.AddComponent(unit, new UnitTarget());
            new PointAtSelf().ScheduleParallel(world.Query().With<UnitTarget>().Build());
            foreach (Entity unit in units)
                Assert.AreEqual(unit, world.GetComponent<UnitTarget>(unit).Value);
        }

        [Test]
        public void APerEntityJobTakesSixComponents()
        {
            for (int i = 0; i < UnitCount; i++)
            {
                world.AddComponent(units[i], new UnitArmor { Value = 100 });
                world.AddComponent(units[i], new UnitShield { Value = 1000 });
                world.AddComponent(units[i], new UnitRank { Value = i });
                world.AddComponent(units[i], new UnitScore());
            }
            new AddSix().ScheduleParallel(world.Query().With<UnitPosition>().With<UnitVelocity>().With<UnitArmor>().With<UnitShield>().With<UnitRank>().With<UnitScore>().Build());
            for (int i = 0; i < UnitCount; i++)
                Assert.AreEqual((int)(i + Speed(i)) + 1100 + i, world.GetComponent<UnitScore>(units[i]).Value);
        }

        [Test]
        public void AChunkJobSumsInItsOwnFieldsWhenItRunsByRef()
        {
            SumPositions sum = new SumPositions { Position = ComponentType<UnitPosition>.Value };
            sum.Run(moving);
            Assert.AreEqual(0, sum.Chunks, "Run works on a copy, as Unity's does");
            sum.RunByRef(moving, ComponentAccess.Read<UnitPosition>());
            Assert.AreEqual(moving.UpdateChunkCache(), sum.Chunks);
            Assert.AreEqual(UnitCount * (UnitCount - 1) / 2f, sum.Sum);
        }

        [Test]
        public void ATypedChunkJobRunsOnUnitysWorkers()
        {
            NativeQuery<UnitPosition, UnitVelocity> typed = world.Query<UnitPosition, UnitVelocity>().ReadOnly<UnitVelocity>().Build();
            new DoubleRuns().ScheduleParallel(typed);
            for (int i = 0; i < UnitCount; i++)
                Assert.AreEqual(2f * Speed(i), X(i));
            DoubleRuns job = new DoubleRuns();
            job.RunByRef(typed);
            Assert.AreEqual(UnitCount, job.Rows);
        }

        // ---- what the query filters ----

        [Test]
        public void APerEntityJobLeavesDisabledRowsAlone()
        {
            for (int i = 0; i < UnitCount; i++)
            {
                world.AddComponent(units[i], new UnitAwake());
                world.SetComponentEnabled<UnitAwake>(units[i], i % 5 != 0);
            }
            NativeQuery awake = world.Query().With<UnitAwake>().Build();
            JobHandle parallel = new StepIfAwake().ScheduleParallel(awake);
            new StepIfAwake().Schedule(awake, parallel);
            new StepIfAwake().Run(awake);
            for (int i = 0; i < UnitCount; i++)
                Assert.AreEqual(i % 5 != 0 ? 3 : 0, world.GetComponent<UnitAwake>(units[i]).Steps);
        }

        [Test]
        public void JobsSkipChunksThatTheChangeFilterRejects()
        {
            NativeQuery changed = world.Query().With<UnitPosition>().With<UnitVelocity>().WithChangeFilter<UnitVelocity>().Build();
            world.IncrementVersion();
            uint before = world.GlobalVersion - 1;
            world.SetComponent(units[0], new UnitVelocity { X = 100f });
            changed = changed.WithChangeVersion(before);

            SumPositions sum = new SumPositions { Position = ComponentType<UnitPosition>.Value };
            sum.RunByRef(changed, ComponentAccess.Read<UnitPosition>());
            Assert.AreEqual(1, sum.Chunks, "only the chunk of the unit that got a new velocity");

            new ShiftUnit { By = 1000f }.ScheduleParallel(changed);
            int shifted = 0;
            for (int i = 0; i < UnitCount; i++)
                if (X(i) >= 1000f + i)
                    shifted++;
            Assert.AreEqual(units.Length > 0 && shifted > 0 && shifted < UnitCount, true, "a per-entity job sees the same chunks: " + shifted);
        }

        // ---- when jobs are done ----

        [Test]
        public void TheMainThreadNeverSeesAHalfDoneWorld()
        {
            new AddVelocity { Seconds = 1f }.ScheduleParallel(moving);
            Assert.AreEqual(5 + Speed(5), X(5), "a component read waits for the job that writes it");

            new AddVelocity { Seconds = 1f }.ScheduleParallel(moving);
            world.SetComponent(units[5], new UnitPosition { X = -1f });
            Assert.AreEqual(-1f, X(5), "a component write waits too, so the job does not overwrite it");

            new AddVelocity { Seconds = 1f }.ScheduleParallel(moving);
            Entity spawned = world.CreateEntity(new UnitPosition { X = 0f }, new UnitVelocity { X = 1f });
            Assert.AreEqual(0f, world.GetComponent<UnitPosition>(spawned).X, "a structural change waits for every job, so the new entity is not moved");
            Assert.AreEqual(0, world.CountRunningJobs());

            JobHandle last = new AddVelocity { Seconds = 1f }.ScheduleParallel(moving);
            AddVelocity main = new AddVelocity { Seconds = 1f };
            moving.ForEach<AddVelocity, UnitPosition, UnitVelocity>(ref main);
            Assert.IsTrue(last.IsCompleted, "a loop on the main thread waits for the jobs on its components");
            Assert.AreEqual(7 + 5 * Speed(7), X(7));
        }

        [Test]
        public void AReadWaitsOnlyForJobsThatTouchTheComponent()
        {
            JobHandle job = new AddVelocity { Seconds = 1f }.ScheduleParallel(moving);
            world.AddDependency(ComponentAccess.Read<UnitScore>(), default);
            Assert.AreEqual(2, world.CountRunningJobs());
            _ = world.HasComponent<Leader>(units[0]);
            Assert.AreEqual(2, world.CountRunningJobs(), "asking what an entity has reads no component");
            _ = X(0);
            Assert.AreEqual(1, world.CountRunningJobs(), "the job on Position is done, the one on Score still counts");
            Assert.IsTrue(job.IsCompleted);
        }

        [Test]
        public void DisposingTheWorldWaitsForItsJobs()
        {
            JobHandle job = new AddVelocity { Seconds = 1f }.ScheduleParallel(moving);
            NativeWorld disposed = world;
            world.Dispose();
            Assert.IsTrue(job.IsCompleted);
            Assert.AreEqual(0, disposed.CountRunningJobs());
        }

        [Test]
        public void JobsOfOneWorldDoNotHoldUpAnother()
        {
            NativeWorld other = new FrentUnityAllocator().CreateWorld(64);
            try
            {
                new AddVelocity { Seconds = 1f }.ScheduleParallel(moving);
                Entity entity = other.CreateEntity(new UnitPosition { X = 1f });
                Assert.AreEqual(1f, other.GetComponent<UnitPosition>(entity).X);
                Assert.AreEqual(1, world.CountRunningJobs());
            }
            finally
            {
                other.Dispose();
            }
            Assert.AreEqual(1, world.CountRunningJobs());
        }

        [Test]
        public void AnotherThreadGetsAnErrorInsteadOfARace()
        {
            new AddVelocity { Seconds = 1f }.ScheduleParallel(moving);
            Exception thrown = null;
            NativeWorld shared = world;
            Entity unit = units[0];
            Thread thread = new Thread(() =>
            {
                try { shared.SetComponent(unit, new UnitPosition()); }
                catch (Exception e) { thrown = e; }
            });
            thread.Start();
            thread.Join();
            Assert.IsTrue(thrown is InvalidOperationException, "got " + thrown);
            world.CompleteAllJobs();
        }

        // ---- dependencies ----

        [Test]
        public void TheQueryKnowsTheJobsOnItsComponents()
        {
            JobHandle first = new AddVelocity { Seconds = 1f }.ScheduleParallel(moving);
            JobHandle second = new AddVelocity { Seconds = 1f }.ScheduleParallel(moving, moving.GetDependency());
            moving.CompleteDependency();
            Assert.IsTrue(first.IsCompleted && second.IsCompleted);
            Assert.AreEqual(9 + 2 * Speed(9), X(9));
            Assert.AreEqual(0, world.CountRunningJobs());
        }

        [Test]
        public void AJobOfTheUsersOwnJoinsIn()
        {
            JobHandle set = new SetVelocityJob { Velocities = world.GetComponentLookup<UnitVelocity>(), Target = units[3], X = 50f }.Schedule();
            world.AddDependency(ComponentAccess.Write<UnitVelocity>(), set);
            new AddVelocity { Seconds = 1f }.ScheduleParallel(moving, moving.GetDependency());
            Assert.AreEqual(3 + 50f, X(3));
        }

        [Test]
        public void ALookupInTheJobCountsAsAccess()
        {
            if (!FrentJobSafety.Enabled)
                Assert.Ignore("Job safety checks are off in this Editor");
            foreach (Entity unit in units)
                world.AddComponent(unit, new UnitTarget { Value = unit });
            NativeQuery following = FollowTargetJob.CreateQuery(world);
            NativeQuery velocities = world.Query().With<UnitVelocity>().Build();
            JobHandle faster = new SpeedUp { By = 1f }.ScheduleParallel(velocities);
            FollowTargetJob follow = new FollowTargetJob { Velocities = world.GetComponentLookup<UnitVelocity>(readOnly: true) };
            Assert.Catch<InvalidOperationException>(() => follow.ScheduleParallel(following), "the lookup reads Velocity, which the first job writes");
            follow.ScheduleParallel(following, faster);
            Assert.AreEqual(4 + Speed(4) + 1f, X(4));
        }

        [Test]
        public void WrongComponentsAreRefusedWithAReason()
        {
            Assert.Throws<ArgumentException>(() => moving.ScheduleForEach<AddVelocity, UnitPosition, UnitVelocity>(new AddVelocity(), default(NativeWorld)));
            Assert.Throws<InvalidOperationException>(() => new TouchLeader().ScheduleParallel(world.Query().With<Leader>().Build()));
        }
    }

    public struct AddVelocity : IForEach<UnitPosition, UnitVelocity>
    {
        public float Seconds;

        public void Execute(ref UnitPosition position, ref UnitVelocity velocity) => position.X += velocity.X * Seconds;
    }

    public struct ShiftUnit : IForEach<UnitPosition>
    {
        public float By;

        public void Execute(ref UnitPosition position) => position.X += By;
    }

    public struct SpeedUp : IForEach<UnitVelocity>
    {
        public float By;

        public void Execute(ref UnitVelocity velocity) => velocity.X += By;
    }

    public struct TouchLeader : IForEach<Leader>
    {
        public void Execute(ref Leader leader) { }
    }
}
