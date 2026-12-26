using System.Reflection;
using Frent.Native;
using Frent.Native.UnityBridge;
using NUnit.Framework;
using Unity.Jobs;

namespace Frent.Native.Docs.UnitySamples
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    /// <summary>Drives the samples the way Unity would call them, on the fakes.</summary>
    public sealed class UnitySampleTests
    {
        static void Call(object target, string method)
            => target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                     .Invoke(target, null);

        [Test]
        public void MoverRunsFramesThroughTheWorldBehaviour()
        {
            var frentWorld = new FrentWorldBehaviour();
            Call(frentWorld, "Awake");
            Call(frentWorld, "OnEnable");
            var mover = new Mover { frentWorld = frentWorld };
            try
            {
                Call(mover, "Start");
                for (int frame = 0; frame < 3; frame++)
                {
                    Call(frentWorld, "Update");   // sync point of the previous frame
                    Call(mover, "Update");
                    Call(frentWorld, "LateUpdate");
                }
                Call(frentWorld, "Update");
                Assert.AreEqual(10000, frentWorld.World.EntityCount);

                // Far entities go at the sync point after the frame that recorded them.
                NativeWorld world = frentWorld.World;
                world.CreateEntity(new Position { X = 10000 }, new Velocity());
                Call(mover, "Update");
                Call(frentWorld, "LateUpdate");
                Call(frentWorld, "Update");
                Assert.AreEqual(10000, frentWorld.World.EntityCount);
            }
            finally
            {
                Call(frentWorld, "OnDisable");
                Call(frentWorld, "OnDestroy");
            }
        }

        [Test]
        public void SystemsChainAndDespawnAtTheSyncPoint()
        {
            var frentWorld = new FrentWorldBehaviour();
            Call(frentWorld, "Awake");
            Call(frentWorld, "OnEnable");
            var game = new GameSystems { frentWorld = frentWorld };
            try
            {
                Call(game, "Start");
                for (int i = 0; i < 100; i++)
                    frentWorld.World.CreateEntity(new Position(), new Velocity { X = 1 }, new Lifetime { Seconds = i % 2 == 0 ? 0.01f : 10f });
                Call(frentWorld, "Update");
                Call(frentWorld, "LateUpdate");   // systems schedule their jobs
                Call(frentWorld, "Update");       // sync point: the despawn commands play back
                Assert.AreEqual(50, frentWorld.World.EntityCount);
            }
            finally
            {
                Call(frentWorld, "OnDisable");
                Call(frentWorld, "OnDestroy");
            }
        }

        [Test]
        public void GroupWithoutABehaviour()
        {
            #region group-by-hand
            NativeWorld world = FrentWorlds.Create("Simulation");
            var systems = new FrentSystemGroup(world);
            systems.Add(new MoveSystem(), Drift.GetSystemDesc());
            world.CreateEntity(new Position(), new Velocity { X = 60 });

            for (int frame = 0; frame < 3; frame++)
            {
                systems.Update(1f / 60f);            // every system schedules its jobs
                systems.CompleteAndPlayBack();       // before the next Update, or it throws
                world.IncrementVersion();
            }

            systems.Dispose();                       // before the world
            world.Dispose();                         // completes the jobs that still run on it
            #endregion
        }

        [Test]
        public void VerbsOfEveryKindOfJob()
        {
            NativeWorld world = FrentWorlds.Create("Verbs");
            Entity entity = default;
            for (int i = 0; i < 2000; i++)
                entity = world.CreateEntity(new Position { X = 1 }, new Velocity { X = 1 });
            float deltaTime = 1f;

            #region verbs
            NativeQuery movers = world.Query().With<Position>().With<Velocity>().Build();
            var drift = new Drift { DeltaTime = deltaTime };

            JobHandle first = drift.ScheduleParallel(movers);          // many chunks at the same time
            JobHandle second = drift.Schedule(movers, first);          // in order, on one worker
            drift.Run(movers);                                         // now, on the main thread (waits for both)

            new Damp { Factor = 0.5f }.ScheduleParallel(movers);       // an IForEach job: no type arguments
            #endregion
            Assert.AreEqual(4f, world.GetComponent<Position>(entity).X);
            Assert.AreEqual(0.5f, world.GetComponent<Velocity>(entity).X);

            #region chunk-job-use
            var sum = new SumX();
            sum.RunByRef(movers, ComponentAccess.Read<Position>());    // one copy of the job sees every chunk in order
            float total = sum.Sum;
            #endregion
            Assert.AreEqual(8000f, total);

            #region waiting
            new Drift { DeltaTime = 1f }.ScheduleParallel(movers);
            float x = world.GetComponent<Position>(entity).X;          // waits for the job, then reads

            new Drift { DeltaTime = 1f }.ScheduleParallel(movers);
            world.DestroyEntity(entity);                               // waits for every job of the world
            #endregion
            Assert.AreEqual(4.5f, x);

            Entity target = world.CreateEntity(new Position(), new Velocity { X = 9 });
            #region own-job-use
            JobHandle stop = new StopOne { Velocities = world.GetComponentLookup<Velocity>(), Target = target }.Schedule();
            world.AddDependency(ComponentAccess.Write<Velocity>(), stop);           // now the world knows about it

            new Drift { DeltaTime = 1f }.ScheduleParallel(movers, movers.GetDependency());   // runs after StopOne
            #endregion
            Assert.AreEqual(0f, world.GetComponent<Position>(target).X);

            int before = world.EntityCount;
            Waves.Spawn(ref world, ref movers, 100, 1f);
            Assert.AreEqual(before + 100, world.EntityCount);
            world.Dispose();
        }
    }
}
