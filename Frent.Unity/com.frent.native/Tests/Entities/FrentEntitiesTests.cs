using NUnit.Framework;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;
//#region ecs-usings
// Unity's names stay plain. Frent's get an alias where both libraries have one.
using Frent.Native.UnityBridge;
using FrentEntity = Frent.Native.Entity;
using IFrentJobEntity = Frent.Native.IJobEntity;
using NativeQuery = Frent.Native.NativeQuery;
using NativeWorld = Frent.Native.NativeWorld;
//#endregion

namespace FrentWithEntities
{
    public struct Heat : IComponentData { public float Value; }        // on Unity's entities
    public struct Spin : IComponentData { public float Value; }        // on both sides
    public struct Mark { public int Value; }                           // on Frent's
    public struct Partner : IComponentData { public FrentEntity Value; } // a Frent entity named by a Unity one

    /// <summary>Unity's per-entity job and Frent's, in one assembly.</summary>
    [Unity.Burst.BurstCompile]
    public partial struct HeatUp : IJobEntity
    {
        public float By;
        void Execute(ref Heat heat) => heat.Value += By;
    }

    [Unity.Burst.BurstCompile]
    public partial struct SpinUp : IFrentJobEntity
    {
        public float By;
        void Execute(ref Spin spin) => spin.Value += By;
    }

    /// <summary>The same with the full name in place of an alias.</summary>
    public partial struct SpinDown : Frent.Native.IJobEntity
    {
        public float By;
        void Execute(ref Spin spin) => spin.Value -= By;
    }

    /// <summary>Unity's job reads a Frent world through a lookup.</summary>
    [Unity.Burst.BurstCompile]
    public partial struct TakeHeatFromPartner : IJobEntity
    {
        [ReadOnly, NativeDisableUnsafePtrRestriction] public Frent.Native.ComponentLookup<Spin> Spins;
        void Execute(ref Heat heat, in Partner partner)
        {
            if (Spins.TryGetComponent(partner.Value, out Spin spin))
                heat.Value = spin.Value;
        }
    }

    //#region ecs-system
    [DisableAutoCreation, Unity.Burst.BurstCompile]
    public partial struct SpinUpSystem : ISystem
    {
        NativeQuery spinning;

        public void OnCreate(ref SystemState state) => spinning = state.World.GetOrCreateFrentWorld().Query().With<Spin>().Build();

        [Unity.Burst.BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            SystemAPI.GetSingletonRW<FrentWorldSingleton>();
            state.Dependency = new SpinUp { By = 1f }.ScheduleParallel(spinning, state.Dependency);
        }
    }
    //#endregion

    [DisableAutoCreation]
    public partial struct HeatUpSystem : ISystem
    {
        public void OnUpdate(ref SystemState state) => state.Dependency = new HeatUp { By = 4f }.ScheduleParallel(state.Dependency);
    }

    [DisableAutoCreation, Unity.Burst.BurstCompile]
    public partial struct TakeHeatSystem : ISystem
    {
        [Unity.Burst.BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            NativeWorld world = SystemAPI.GetSingleton<FrentWorldSingleton>().World;
            var job = new TakeHeatFromPartner { Spins = world.GetComponentLookup<Spin>(readOnly: true) };
            state.Dependency = job.ScheduleParallel(state.Dependency);
            world.AddDependency(Frent.Native.ComponentAccess.Read<Spin>(), state.Dependency);
        }
    }

    /// <summary>Makes an entity each frame through a command buffer, and tells who ran it: 2 is Burst, 1 is managed code.</summary>
    [DisableAutoCreation, Unity.Burst.BurstCompile]
    public partial struct MarkSystem : ISystem
    {
        [Unity.Burst.BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            NativeWorld world = SystemAPI.GetSingletonRW<FrentWorldSingleton>().ValueRO.World;
            var commands = SystemAPI.GetSingleton<EndSimulationFrentCommandBufferSystem.Singleton>().CreateCommandBuffer();
            FrentEntity entity = commands.CreateEntity(world.EmptyArchetype);
            int ranAs = 2;
            Managed(ref ranAs);
            commands.AddComponent(entity, new Mark { Value = ranAs });
        }

        [Unity.Burst.BurstDiscard]
        static void Managed(ref int ranAs) => ranAs = 1;
    }

    public sealed class FrentEntitiesTests
    {
        World ecs;

        [SetUp]
        public void CreateWorld()
        {
            ecs = new World("Both");
            ecs.CreateSystemManaged<InitializationSystemGroup>();
            ecs.CreateSystemManaged<SimulationSystemGroup>();
        }

        [TearDown]
        public void DisposeWorld()
        {
            if (ecs.IsCreated)
                ecs.Dispose();
        }

        void Add<TSystem>() where TSystem : unmanaged, ISystem
            => ecs.GetExistingSystemManaged<SimulationSystemGroup>().AddSystemToUpdateList(ecs.CreateSystem<TSystem>());

        void Frame()
        {
            ecs.GetExistingSystemManaged<InitializationSystemGroup>().Update();
            ecs.GetExistingSystemManaged<SimulationSystemGroup>().Update();
        }

        [Test]
        public void AnEcsWorldOwnsOneFrentWorld()
        {
            NativeWorld world = ecs.GetOrCreateFrentWorld();
            Assert.AreEqual(world, ecs.GetOrCreateFrentWorld());
            Assert.AreEqual("Both", world.GetName());
            uint version = world.GlobalVersion;
            Frame();
            Assert.AreEqual(version + 1, world.GlobalVersion, "a new frame is a new version for change filters");
            ecs.Dispose();
            foreach (FrentWorldInfo info in FrentWorlds.All)
                Assert.AreNotEqual("Both", info.Name, "disposed with the ECS world");
        }

        [Test]
        public void SystemsOfBothLibrariesWaitForEachOther()
        {
            NativeWorld world = ecs.GetOrCreateFrentWorld();
            Add<SpinUpSystem>();
            Add<TakeHeatSystem>();
            const int count = 5000;
            var entities = new Entity[count];
            for (int i = 0; i < count; i++)
            {
                FrentEntity spinning = world.CreateEntity(new Spin { Value = i });
                entities[i] = ecs.EntityManager.CreateEntity();
                ecs.EntityManager.AddComponentData(entities[i], new Heat());
                ecs.EntityManager.AddComponentData(entities[i], new Partner { Value = spinning });
            }
            for (int frame = 1; frame <= 3; frame++)
            {
                Frame();
                for (int i = 0; i < count; i += 499)
                    Assert.AreEqual(i + frame, ecs.EntityManager.GetComponentData<Heat>(entities[i]).Value, "the ECS job read what the Frent job of this frame wrote");
            }
        }

        [Test]
        public void BothPerEntityJobsRunInOneAssembly()
        {
            NativeWorld world = ecs.GetOrCreateFrentWorld();
            FrentEntity spinning = world.CreateEntity(new Spin { Value = 1f });
            JobHandle spun = new SpinUp { By = 3f }.ScheduleParallel(world);
            new SpinDown { By = 1f }.ScheduleParallel(world, spun);
            Assert.AreEqual(3f, world.GetComponent<Spin>(spinning).Value);

            Entity hot = ecs.EntityManager.CreateEntity(typeof(Heat));
            Add<HeatUpSystem>();
            Frame();
            Assert.AreEqual(4f, ecs.EntityManager.GetComponentData<Heat>(hot).Value);
        }

        [Test]
        public void FrentCommandBuffersPlayBackAtTheEndOfTheSimulation()
        {
            NativeWorld world = ecs.GetOrCreateFrentWorld();
            bool synchronous = Unity.Burst.BurstCompiler.Options.EnableBurstCompileSynchronously;
            Unity.Burst.BurstCompiler.Options.EnableBurstCompileSynchronously = true;
            try
            {
                Add<MarkSystem>();
                Frame();
                Frame();
            }
            finally
            {
                Unity.Burst.BurstCompiler.Options.EnableBurstCompileSynchronously = synchronous;
            }
            int marks = 0;
            foreach (Frent.Native.ChunkRun<Mark> run in world.Query<Mark>().Build().Chunks)
                foreach (ref Mark mark in run.Span1)
                {
                    marks++;
                    if (Unity.Burst.BurstCompiler.IsEnabled)
                        Assert.AreEqual(2, mark.Value, "the system's update ran as Burst code");
                }
            Assert.AreEqual(2, marks);

            // recorded after the last frame: discarded with the world, not leaked
            ecs.CreateEndSimulationFrentCommandBuffer().CreateEntity(world.EmptyArchetype);
        }

        [Test]
        public void TransformsConvertBothWays()
        {
            LocalTransform unity = LocalTransform.FromPositionRotationScale(new float3(1f, 2f, 3f), quaternion.RotateY(0.5f), 2f);
            Frent.Native.Transforms.LocalTransform frent = unity.ToFrent();
            Assert.AreEqual(unity, frent.ToUnity());
            float4x4 expected = unity.ToMatrix(), actual = frent.ToMatrix().ToUnity();
            for (int column = 0; column < 4; column++)
                Assert.IsTrue(math.all(math.abs(expected[column] - actual[column]) < 1e-5f), "column " + column);
            Assert.AreEqual(expected, expected.ToFrent().ToUnity());
        }
    }
}
