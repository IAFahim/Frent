using System;
using NUnit.Framework;
using Unity.Burst;
using Unity.Collections;

[assembly: global::Unity.Jobs.RegisterGenericJobType(typeof(Frent.Native.UnityBridge.ForEachJob<Frent.Native.UnityBridge.EditorTests.SeeGeneric<int>, Frent.Native.UnityBridge.EditorTests.RanIn>))]

namespace Frent.Native.UnityBridge.EditorTests
{
    /// <summary>1 when managed code ran the job, 2 when Burst's did.</summary>
    public struct RanIn { public int Value; }

    public static class Witness
    {
        public static int Code()
        {
            int code = 2;
            Managed(ref code);
            return code;
        }

        [BurstDiscard]
        static void Managed(ref int code) => code = 1;
    }

    public struct SeeEach : IForEach<RanIn> { public void Execute(ref RanIn ran) => ran.Value = Witness.Code(); }
    public struct SeeEntity : IForEachWithEntity<RanIn> { public void Execute(Entity entity, ref RanIn ran) => ran.Value = Witness.Code(); }
    public struct SeeRun : IChunkJob<RanIn> { public void Execute(in ChunkRun<RanIn> run, int chunkIndex) { foreach (ref RanIn ran in run.Span1) ran.Value = Witness.Code(); } }
    public struct SeeGeneric<T> : IForEach<RanIn> where T : unmanaged { public T Unused; public void Execute(ref RanIn ran) => ran.Value = Witness.Code(); }
    public partial struct SeeJobEntity : IJobEntity { void Execute(ref RanIn ran) => ran.Value = Witness.Code(); }
    public partial struct SeeIndexed : IJobEntity { void Execute([EntityIndexInQuery] int index, ref RanIn ran) => ran.Value = index < 0 ? 0 : Witness.Code(); }
    public partial struct SeeCommands : IJobEntity
    {
        public EntityCommandBuffer.ParallelWriter Commands;
        public ComponentType RanInType;
        void Execute(Entity entity, [ChunkIndexInQuery] int chunkIndex) => Commands.AddComponent(chunkIndex, entity, RanInType, new RanIn { Value = Witness.Code() });
    }
    public partial struct SeeLookup : IJobEntity
    {
        [ReadOnly] public ComponentLookup<UnitVelocity> Velocities;
        void Execute(Entity entity, ref RanIn ran) => ran.Value = Velocities.HasComponent(entity) ? Witness.Code() : 0;
    }
    public unsafe struct SeeChunk : IChunkJob
    {
        public ComponentType RanInType;
        public void Execute(in ChunkView chunk, int chunkIndex)
        {
            RanIn* ran = chunk.GetComponents<RanIn>(RanInType);
            for (int row = 0; row < chunk.Count; row++)
                ran[row].Value = Witness.Code();
        }
    }

    /// <summary>Every kind of Frent job really runs as Burst code, whichever verb starts it and with no setup line.</summary>
    public sealed class BurstEditModeTests
    {
        NativeWorld world;
        NativeQuery all;
        bool synchronous;

        [SetUp]
        public void CreateWorld()
        {
            if (!BurstCompiler.IsEnabled)
                Assert.Ignore("Burst is off in this Editor");
            synchronous = BurstCompiler.Options.EnableBurstCompileSynchronously;
            BurstCompiler.Options.EnableBurstCompileSynchronously = true; // the Editor compiles in the background otherwise
            world = FrentWorlds.Create("Burst", 64);
            for (int i = 0; i < 2000; i++)
                world.CreateEntity(new RanIn(), new UnitVelocity());
            all = world.Query().With<RanIn>().Build();
        }

        [TearDown]
        public void DisposeWorld()
        {
            if (!world.IsCreated)
                return;
            BurstCompiler.Options.EnableBurstCompileSynchronously = synchronous;
            world.Dispose();
        }

        void Check(string job, params (string Verb, Action Start)[] starts)
        {
            foreach ((string verb, Action start) in starts)
            {
                new ForgetWhoRan().Run(all);
                start();
                int managed = 0, burst = 0;
                foreach (ChunkRun<RanIn> run in world.Query<RanIn>().Build().Chunks)
                    foreach (ref RanIn ran in run.Span1)
                    {
                        managed += ran.Value == 1 ? 1 : 0;
                        burst += ran.Value == 2 ? 1 : 0;
                    }
                Assert.AreEqual("managed 0, Burst 2000", "managed " + managed + ", Burst " + burst, job + "." + verb);
            }
        }

        [Test]
        public void PerEntityJobs()
        {
            Check("IForEach", ("ScheduleParallel", () => new SeeEach().ScheduleParallel(all)), ("Schedule", () => new SeeEach().Schedule(all)), ("Run", () => new SeeEach().Run(all)));
            Check("IForEachWithEntity", ("ScheduleParallel", () => new SeeEntity().ScheduleParallel(all)), ("Schedule", () => new SeeEntity().Schedule(all)), ("Run", () => new SeeEntity().Run(all)));
            Check("generic IForEach", ("ScheduleForEach", () => all.ScheduleForEach<SeeGeneric<int>, RanIn>(new SeeGeneric<int>(), world)));
        }

        [Test]
        public void JobEntities()
        {
            Check("IJobEntity", ("ScheduleParallel", () => new SeeJobEntity().ScheduleParallel(all)), ("Schedule", () => new SeeJobEntity().Schedule(all)), ("Run", () => new SeeJobEntity().Run(all)));
            Check("IJobEntity with an index", ("ScheduleParallel", () => new SeeIndexed().ScheduleParallel(all)), ("Schedule", () => new SeeIndexed().Schedule(all)), ("Run", () => new SeeIndexed().Run(all)));
            Check("IJobEntity with a lookup", ("ScheduleParallel", () => new SeeLookup { Velocities = world.GetComponentLookup<UnitVelocity>(readOnly: true) }.ScheduleParallel(all)));
            Check("IJobEntity that records commands", ("ScheduleParallel", () =>
            {
                EntityCommandBuffer commands = world.CreateCommandBuffer();
                new SeeCommands { Commands = commands.AsParallelWriter(), RanInType = ComponentType<RanIn>.Value }.ScheduleParallel(all);
                commands.Playback(ref world);
                commands.Dispose();
            }));
        }

        [Test]
        public void ChunkJobs()
        {
            var chunk = new SeeChunk { RanInType = ComponentType<RanIn>.Value };
            Check("IChunkJob", ("ScheduleParallel", () => chunk.ScheduleParallel(all)), ("Schedule", () => chunk.Schedule(all)), ("Run", () => chunk.Run(all)));
            NativeQuery<RanIn> typed = world.Query<RanIn>().Build();
            Check("typed IChunkJob", ("ScheduleParallel", () => new SeeRun().ScheduleParallel(typed)), ("Schedule", () => new SeeRun().Schedule(typed)), ("Run", () => new SeeRun().Run(typed)));
        }
    }

    public struct ForgetWhoRan : IForEach<RanIn> { public void Execute(ref RanIn ran) => ran.Value = 0; }
}
