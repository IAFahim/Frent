using System;
using NUnit.Framework;
using Unity.Burst;
using Unity.Collections;

[assembly: global::Unity.Jobs.RegisterGenericJobType(typeof(Frent.Native.UnityBridge.ForEachJob<Frent.Native.UnityBridge.EditorTests.TallyGeneric<int>, Frent.Native.UnityBridge.EditorTests.Tally>))]

namespace Frent.Native.UnityBridge.EditorTests
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    public struct Tally { public int Value; }
    public struct TallyStep { public int Value; }
    public struct TallyTeam { public byte Id; public int Color; } // three bytes of padding
    public struct TallyNote : IBufferElementData { public int Value; }
    public struct TallyFriend { public Entity Value; }
    public struct TallyOn : IEnableableComponent { public int Value; }
    public struct TallyBounds { public int Low; }
    public struct TallyExtra { public int Value; }
    public struct TallyRules { public int Limit; }

    // Each job adds 2 to every Tally when Burst runs it and 1 when managed code does.
    public struct TallyEach : IForEach<Tally> { public void Execute(ref Tally tally) => tally.Value += Witness.Code(); }
    public struct TallyEntity : IForEachWithEntity<Tally, TallyStep> { public void Execute(Entity entity, ref Tally tally, ref TallyStep step) => tally.Value += entity.Index >= 0 ? step.Value * Witness.Code() : 0; }
    public struct TallyGeneric<T> : IForEach<Tally> where T : unmanaged { public T Unused; public void Execute(ref Tally tally) => tally.Value += Witness.Code(); }
    public struct TallyRun : IChunkJob<Tally> { public void Execute(in ChunkRun<Tally> run, int chunkIndex) { foreach (ref Tally tally in run.Span1) tally.Value += Witness.Code(); } }
    public partial struct TallyJobEntity : IJobEntity { void Execute(ref Tally tally, in TallyStep step) => tally.Value += step.Value * Witness.Code(); }
    public partial struct TallyIndexed : IJobEntity { void Execute([EntityIndexInQuery] int index, ref Tally tally) => tally.Value += index < 0 ? 0 : Witness.Code(); }
    public partial struct TallyLookup : IJobEntity
    {
        [ReadOnly] public ComponentLookup<TallyStep> Steps;
        void Execute(Entity entity, ref Tally tally) => tally.Value += Steps[entity].Value * Witness.Code();
    }
    public partial struct TallyCommands : IJobEntity
    {
        public EntityCommandBuffer.ParallelWriter Commands;
        void Execute(Entity entity, [ChunkIndexInQuery] int chunkIndex, in Tally tally) => Commands.SetComponent(chunkIndex, entity, new Tally { Value = tally.Value + Witness.Code() });
    }
    public unsafe struct TallyChunk : IChunkJob
    {
        public void Execute(in ChunkView chunk, int chunkIndex)
        {
            Tally* tally = chunk.GetComponents<Tally>(ComponentType<Tally>.Value);
            for (int row = 0; row < chunk.Count; row++)
                tally[row].Value += Witness.Code();
        }
    }

    /// <summary>Main-thread code as Burst compiles it. Every method returns what <see cref="Witness.Code"/> says, or a negative number that names the step that failed.</summary>
    [BurstCompile]
    public static unsafe class FromBurst
    {
        [BurstCompile]
        public static int StartEach(ref NativeQuery all, ref JobHandle done)
        {
            done = new TallyEach().ScheduleParallel(all);
            done = new TallyEach().Schedule(all, done);
            new TallyEach().Run(all);
            return Witness.Code();
        }

        [BurstCompile]
        public static int StartEntity(ref NativeQuery all, ref JobHandle done)
        {
            done = new TallyEntity().ScheduleParallel(all);
            done = new TallyEntity().Schedule(all, done);
            new TallyEntity().Run(all);
            return Witness.Code();
        }

        [BurstCompile]
        public static int StartGeneric(ref NativeWorld world, ref NativeQuery all, ref JobHandle done)
        {
            done = all.ScheduleForEach<TallyGeneric<int>, Tally>(new TallyGeneric<int>(), world);
            done = all.ScheduleForEach<TallyGeneric<int>, Tally>(new TallyGeneric<int>(), world, done);
            done = all.ScheduleForEach<TallyGeneric<int>, Tally>(new TallyGeneric<int>(), world, done);
            return Witness.Code();
        }

        [BurstCompile]
        public static int StartJobEntity(ref NativeWorld world, ref NativeQuery all, ref JobHandle done)
        {
            done = new TallyJobEntity().ScheduleParallel(world);
            done = new TallyJobEntity().Schedule(all, done);
            new TallyJobEntity().Run(all);
            return Witness.Code();
        }

        [BurstCompile]
        public static int StartIndexed(ref NativeQuery all, ref JobHandle done)
        {
            done = new TallyIndexed().ScheduleParallel(all);
            done = new TallyIndexed().Schedule(all, done);
            new TallyIndexed().Run(all);
            return Witness.Code();
        }

        [BurstCompile]
        public static int StartLookup(ref NativeWorld world, ref NativeQuery all, ref JobHandle done)
        {
            var job = new TallyLookup { Steps = world.GetComponentLookup<TallyStep>(readOnly: true) };
            done = job.ScheduleParallel(all);
            done = job.Schedule(all, done);
            job.Run(all);
            return Witness.Code();
        }

        [BurstCompile]
        public static int StartChunk(ref NativeQuery all, ref JobHandle done)
        {
            done = new TallyChunk().ScheduleParallel(all);
            done = new TallyChunk().Schedule(all, done);
            new TallyChunk().Run(all);
            return Witness.Code();
        }

        [BurstCompile]
        public static int StartRuns(ref NativeWorld world, ref JobHandle done)
        {
            NativeQuery<Tally> typed = world.Query<Tally>().Build();
            done = new TallyRun().ScheduleParallel(typed);
            done = new TallyRun().Schedule(typed, done);
            new TallyRun().Run(typed);
            return Witness.Code();
        }

        [BurstCompile]
        public static int StartCommands(ref NativeWorld world, ref NativeQuery all)
        {
            for (int i = 0; i < 3; i++)
            {
                EntityCommandBuffer commands = world.CreateCommandBuffer();
                new TallyCommands { Commands = commands.AsParallelWriter() }.ScheduleParallel(all);
                commands.Playback(ref world);
                commands.Dispose();
            }
            return Witness.Code();
        }

        [BurstCompile]
        public static int Dependencies(ref NativeWorld world, ref NativeQuery all)
        {
            JobHandle first = new TallyEach().ScheduleParallel(all);
            JobHandle second = new TallyEach().ScheduleParallel(all, all.GetDependency());
            if (world.CountRunningJobs() < 1) return -1;
            all.AddDependency(JobHandle.CombineDependencies(first, second));
            new TallyEach().ScheduleParallel(all, world.GetDependency(ComponentAccess.Write<Tally>()));
            all.CompleteDependency();
            if (world.CountRunningJobs() != 0) return -2;
            return Witness.Code();
        }

        /// <summary>A read on the main thread waits for the job that writes, without a word from the caller.</summary>
        [BurstCompile]
        public static int ReadWaits(ref NativeWorld world, ref NativeQuery all, ref Entity one)
        {
            int before = world.GetComponent<Tally>(one).Value;
            new TallyEach().ScheduleParallel(all);
            new TallyEach().ScheduleParallel(all, all.GetDependency());
            new TallyEach().ScheduleParallel(all, all.GetDependency());
            return world.GetComponent<Tally>(one).Value == before + 6 ? Witness.Code() : -1;
        }

        [BurstCompile]
        public static int Entities(ref NativeWorld world)
        {
            int count = world.EntityCount;
            Entity entity = world.CreateEntity(new TallyExtra { Value = 3 });
            if (!world.Exists(entity) || world.GetComponent<TallyExtra>(entity).Value != 3) return -1;
            world.GetComponent<TallyExtra>(entity).Value++;
            if (!world.TryGetComponent(entity, out TallyExtra extra) || extra.Value != 4) return -2;
            world.SetComponent(entity, new TallyExtra { Value = 7 });
            world.AddComponent(entity, new TallyStep { Value = 5 });
            if (!world.HasComponent<TallyStep>(entity) || world.GetComponent<TallyExtra>(entity).Value != 7) return -3;
            world.RemoveComponent<TallyExtra>(entity);
            if (world.HasComponent<TallyExtra>(entity) || world.TryGetComponent(entity, out extra)) return -4;
            world.DestroyEntity(entity);
            if (world.Exists(entity) || world.EntityCount != count) return -5;
            Entity empty = world.CreateEntity();
            world.DestroyEntity(empty);
            return Witness.Code();
        }

        [BurstCompile]
        public static int ManyEntities(ref NativeWorld world)
        {
            ComponentType* types = stackalloc ComponentType[2];
            types[0] = ComponentType<TallyExtra>.Value;
            types[1] = ComponentType<TallyStep>.Value;
            world.CreateEntities(world.GetOrCreateArchetype(types, 2), 700);
            NativeQuery extras = world.Query().With<TallyExtra>().Build();
            if (extras.CalculateEntityCount() != 700) return -1;
            world.AddComponent(extras, new TallyFriend());
            world.RemoveComponent<TallyStep>(extras);
            if (world.Query().With<TallyFriend>().With<TallyExtra>().Without<TallyStep>().Build().CalculateEntityCount() != 700) return -2;
            world.DestroyEntities(extras);
            return extras.IsEmpty ? Witness.Code() : -3;
        }

        [BurstCompile]
        public static int Buffers(ref NativeWorld world, ref Entity one)
        {
            DynamicBuffer<TallyNote> notes = world.AddBuffer<TallyNote>(one);
            for (int i = 0; i < 100; i++)
                notes.Add(new TallyNote { Value = i });
            int sum = 0;
            notes = world.GetBuffer<TallyNote>(one);
            for (int i = 0; i < notes.Length; i++)
                sum += notes[i].Value;
            world.RemoveComponent<TallyNote>(one);
            return sum == 4950 ? Witness.Code() : -1;
        }

        [BurstCompile]
        public static int Enabled(ref NativeWorld world, ref Entity one)
        {
            world.AddComponent(one, new TallyOn { Value = 1 });
            world.SetComponentEnabled<TallyOn>(one, false);
            if (world.IsComponentEnabled<TallyOn>(one)) return -1;
            if (!world.Query().With<TallyOn>().Build().IsEmpty) return -2;
            world.RemoveComponent<TallyOn>(one);
            return Witness.Code();
        }

        [BurstCompile]
        public static int SharedValues(ref NativeWorld world, ref Entity one, ref Entity other)
        {
            if (world.GetSharedValueIndex(new TallyTeam()) != 0) return -1;
            world.AddSharedComponent(one, new TallyTeam { Id = 1, Color = 5 });
            world.AddSharedComponent(other, new TallyTeam { Id = 2, Color = 5 });
            if (world.GetSharedComponent<TallyTeam>(other).Id != 2 || world.GetSharedValueCount<TallyTeam>() != 3) return -2;
            if (world.Query().WithSharedComponentFilter(new TallyTeam { Id = 1, Color = 5 }).Build().CalculateEntityCount() != 1) return -3;
            world.RemoveSharedComponent<TallyTeam>(one);
            world.RemoveSharedComponent<TallyTeam>(other);
            return Witness.Code();
        }

        [BurstCompile]
        public static int ChunkValues(ref NativeWorld world, ref Entity one)
        {
            world.AddChunkComponent(one, new TallyBounds { Low = 4 });
            world.GetChunkComponent<TallyBounds>(one).Low++;
            if (world.GetChunkComponent<TallyBounds>(one).Low != 5) return -1;
            world.RemoveChunkComponent<TallyBounds>(one);
            return Witness.Code();
        }

        [BurstCompile]
        public static int Singletons(ref NativeWorld world)
        {
            Entity rules = world.CreateEntity(new TallyRules { Limit = 9 });
            world.SetSingleton(new TallyRules { Limit = 10 });
            world.GetSingletonRW<TallyRules>().Limit++;
            if (world.GetSingleton<TallyRules>().Limit != 11 || world.GetSingletonEntity<TallyRules>() != rules) return -1;
            world.DestroyEntity(rules);
            return world.HasSingleton<TallyRules>() ? -2 : Witness.Code();
        }

        [BurstCompile]
        public static int Loops(ref NativeWorld world, ref NativeQuery all)
        {
            int chunks = 0, rows = 0, typed = 0;
            foreach (ChunkView chunk in all.GetChunkIterator())
            {
                chunks++;
                rows += chunk.Count;
            }
            foreach (ChunkRun<Tally, TallyStep> run in world.Query<Tally, TallyStep>().ReadOnly<TallyStep>().Build().Chunks)
                foreach (ref readonly TallyStep step in run.Span2)
                    typed += step.Value;
            return chunks == all.CalculateChunkCount() && rows == all.CalculateEntityCount() && typed == rows ? Witness.Code() : -1;
        }

        /// <summary>A command buffer that makes, links, copies and destroys, played back by Burst code.</summary>
        [BurstCompile]
        public static int Playback(ref NativeWorld world, ref Entity one)
        {
            EntityCommandBuffer commands = world.CreateCommandBuffer();
            Entity made = commands.CreateEntity(world.EmptyArchetype);
            commands.AddComponent(made, new TallyExtra { Value = 6 });
            commands.AddBuffer<TallyNote>(made);
            commands.AppendToBuffer(made, new TallyNote { Value = 8 });
            Entity copy = commands.Instantiate(one);
            commands.AddComponent(copy, new TallyExtra { Value = 6 });
            commands.Playback(ref world);
            commands.Dispose();
            int sum = 0;
            foreach (ChunkRun<TallyExtra> run in world.Query<TallyExtra>().Build().Chunks)
                foreach (ref TallyExtra extra in run.Span1)
                    sum += extra.Value;
            world.DestroyEntities(world.Query().With<TallyExtra>().Build());
            return sum == 12 ? Witness.Code() : -1;
        }

        /// <summary>A copied group keeps its inner references: the copy's friend is the copy of the friend.</summary>
        [BurstCompile]
        public static int Instantiate(ref NativeWorld world)
        {
            Entity friend = world.CreateEntity(new TallyExtra { Value = 1 });
            Entity root = world.CreateEntity(new TallyFriend { Value = friend }, new Prefab());
            DynamicBuffer<LinkedEntityGroup> group = world.AddBuffer<LinkedEntityGroup>(root);
            group.Add(new LinkedEntityGroup { Value = root });
            group.Add(new LinkedEntityGroup { Value = friend });
            Entity copy = world.Instantiate(root);
            Entity copiedFriend = world.GetComponent<TallyFriend>(copy).Value;
            if (copiedFriend == friend || world.GetComponent<TallyExtra>(copiedFriend).Value != 1) return -1;
            world.DestroyEntity(copy);
            if (world.Exists(copiedFriend)) return -2;
            world.DestroyEntity(root);
            return world.Exists(friend) ? -3 : Witness.Code();
        }

        [BurstCompile]
        public static int Frame(ref NativeWorld world, ref NativeQuery all)
        {
            uint version = world.GlobalVersion;
            new TallyEach().ScheduleParallel(all);
            world.CompleteAllJobs();
            world.IncrementVersion();
            return world.CountRunningJobs() == 0 && world.GlobalVersion == version + 1 ? Witness.Code() : -1;
        }

        [BurstCompile]
        public static int ReadDead(ref NativeWorld world, ref Entity dead) => world.GetComponent<Tally>(dead).Value;
    }

    /// <summary>A system whose update is Burst code, state and dependency included.</summary>
    [BurstCompile]
    public struct BurstTallySystem : IFrentJobSystem
    {
        public NativeQuery All;
        public int RanAs;
        public int Frames;

        public void OnCreate(ref FrentSystemContext context) => All = context.World.Query().With<Tally>().Build();

        [BurstCompile]
        public JobHandle OnUpdate(ref FrentSystemContext context)
        {
            RanAs = Witness.Code();
            Frames++;
            context.CommandBuffer.AddComponent(context.CommandBuffer.CreateEntity(context.World.EmptyArchetype), new TallyExtra { Value = Frames });
            return new TallyEach().ScheduleParallel(All, context.Access, context.Dependency);
        }

        public void OnDestroy(ref FrentSystemContext context) { }
    }

    /// <summary>
    /// Burst code on the main thread does with a world what managed code does: it starts every kind of job, changes the
    /// structure, reads and writes components, and waits for the jobs in the way.
    /// </summary>
    public sealed class BurstMainThreadEditModeTests
    {
        const int Count = 2000;
        NativeWorld world;
        NativeQuery all;
        Entity one, other;
        bool synchronous;

        [SetUp]
        public void CreateWorld()
        {
            if (!BurstCompiler.IsEnabled)
                Assert.Ignore("Burst is off in this Editor");
            synchronous = BurstCompiler.Options.EnableBurstCompileSynchronously;
            BurstCompiler.Options.EnableBurstCompileSynchronously = true;
            world = FrentWorlds.Create("Burst main thread", 64);
            for (int i = 0; i < Count; i++)
                one = world.CreateEntity(new Tally(), new TallyStep { Value = 1 });
            other = world.CreateEntity(new TallyStep());
            all = world.Query().With<Tally>().Build();
        }

        [TearDown]
        public void DisposeWorld()
        {
            if (!world.IsCreated)
                return;
            BurstCompiler.Options.EnableBurstCompileSynchronously = synchronous;
            world.Dispose();
        }

        /// <summary>Burst started three jobs and ran them: every Tally is 6 (less when managed code ran one of them).</summary>
        void AllTallied(int ranAs, JobHandle done)
        {
            Assert.AreEqual(2, ranAs, "2: Burst code started the jobs");
            done.Complete();
            foreach (ChunkRun<Tally> run in world.Query<Tally>().Build().Chunks)
                foreach (ref Tally tally in run.Span1)
                    Assert.AreEqual(6, tally.Value, "three jobs, each as Burst code");
        }

        [Test] public void StartsForEachJobs() { JobHandle done = default; AllTallied(FromBurst.StartEach(ref all, ref done), done); }
        [Test] public void StartsForEachJobsWithEntities() { JobHandle done = default; AllTallied(FromBurst.StartEntity(ref all, ref done), done); }
        [Test] public void StartsGenericJobs() { JobHandle done = default; AllTallied(FromBurst.StartGeneric(ref world, ref all, ref done), done); }
        [Test] public void StartsJobEntities() { JobHandle done = default; AllTallied(FromBurst.StartJobEntity(ref world, ref all, ref done), done); }
        [Test] public void StartsJobEntitiesWithAnIndex() { JobHandle done = default; AllTallied(FromBurst.StartIndexed(ref all, ref done), done); }
        [Test] public void StartsJobEntitiesWithALookup() { JobHandle done = default; AllTallied(FromBurst.StartLookup(ref world, ref all, ref done), done); }
        [Test] public void StartsChunkJobs() { JobHandle done = default; AllTallied(FromBurst.StartChunk(ref all, ref done), done); }
        [Test] public void StartsTypedChunkJobs() { JobHandle done = default; AllTallied(FromBurst.StartRuns(ref world, ref done), done); }
        [Test] public void StartsJobsThatRecordCommands() => AllTallied(FromBurst.StartCommands(ref world, ref all), default);
        [Test] public void ChainsJobs() => AllTallied(FromBurst.Dependencies(ref world, ref all), default);
        [Test] public void WaitsForJobsInTheWay() => AllTallied(FromBurst.ReadWaits(ref world, ref all, ref one), default);

        [Test] public void ChangesEntities() => Assert.AreEqual(2, FromBurst.Entities(ref world));
        [Test] public void ChangesManyEntities() => Assert.AreEqual(2, FromBurst.ManyEntities(ref world));
        [Test] public void UsesBuffers() => Assert.AreEqual(2, FromBurst.Buffers(ref world, ref one));
        [Test] public void EnablesComponents() => Assert.AreEqual(2, FromBurst.Enabled(ref world, ref one));
        [Test] public void UsesSharedComponents() => Assert.AreEqual(2, FromBurst.SharedValues(ref world, ref one, ref other));
        [Test] public void UsesChunkComponents() => Assert.AreEqual(2, FromBurst.ChunkValues(ref world, ref one));
        [Test] public void UsesSingletons() => Assert.AreEqual(2, FromBurst.Singletons(ref world));
        [Test] public void LoopsOverChunks() => Assert.AreEqual(2, FromBurst.Loops(ref world, ref all));
        [Test] public void PlaysCommandsBack() => Assert.AreEqual(2, FromBurst.Playback(ref world, ref one));
        [Test] public void StartsAFrame() => Assert.AreEqual(2, FromBurst.Frame(ref world, ref all));

        [Test]
        public void CopiesPrefabs()
        {
            EntityReferences.Register<TallyFriend>();
            Assert.AreEqual(2, FromBurst.Instantiate(ref world));
        }

        [Test]
        public void AMistakeIsAnException()
        {
            Entity dead = other;
            world.DestroyEntity(dead);
            Assert.Throws<InvalidOperationException>(() => FromBurst.ReadDead(ref world, ref dead));
        }

        [Test]
        public void ASystemGroupCallsABurstCompiledUpdateAsBurstCode()
        {
            var group = new FrentSystemGroup(world);
            try
            {
                SystemId id = group.Add(new BurstTallySystem(), default(SystemDesc).Write<Tally>());
                for (int frame = 0; frame < 3; frame++)
                {
                    group.Update(0f);
                    group.CompleteAndPlayBack();
                }
                BurstTallySystem system = group.Get<BurstTallySystem>(id);
                Assert.AreEqual(3, system.Frames, "the system keeps its fields");
                Assert.AreEqual(3, world.Query().With<TallyExtra>().Build().CalculateEntityCount(), "its commands were played back");
                AllTallied(system.RanAs, default);
            }
            finally
            {
                group.Dispose();
            }
        }
    }
}
