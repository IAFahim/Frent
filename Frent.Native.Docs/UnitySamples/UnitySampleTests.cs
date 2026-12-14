using System;
using System.Reflection;
using Frent.Native;
using Frent.Native.UnityBridge;
using NUnit.Framework;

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
            var allocator = new FrentUnityAllocator();               // keep it alive as long as the world
            NativeWorld world = allocator.CreateWorld(1024);
            var systems = new FrentSystemGroup(world);
            systems.Add(new MoveSystem(), MoveSystem.Access);
            world.CreateEntity(new Position(), new Velocity { X = 60 });

            for (int frame = 0; frame < 3; frame++)
            {
                systems.Update(1f / 60f);            // every system schedules its jobs
                systems.CompleteAndPlayBack();       // before the next Update, or it throws
                world.IncrementVersion();
            }

            systems.Dispose();                       // before the world
            FrentJobSafety.DisposeWorld(ref world);  // throws instead of freeing a world a job still uses
            #endregion
        }

        [Test]
        public unsafe void SingleThreadedSum()
        {
            var allocator = new FrentUnityAllocator();
            NativeWorld world = allocator.CreateWorld(1024);
            for (int i = 0; i < 2000; i++)
                world.CreateEntity(new Position { X = 1 }, new Velocity());
            NativeQuery positions = world.Query().With<Position>().Build();
            #region single-threaded-use
            var sum = new SumX { PositionType = ComponentType<Position>.Value };
            positions.RunBurstSingleThreaded(ref sum, world, default(SystemDesc).Read<Position>());
            // sum.Sum now holds the total: Run copies the job's final state back.
            #endregion
            Assert.AreEqual(2000f, sum.Sum);
            FrentJobSafety.DisposeWorld(ref world);
        }

        [Test]
        public void StructuralChangeCheck()
        {
            var allocator = new FrentUnityAllocator();
            NativeWorld world = allocator.CreateWorld(1024);
            for (int i = 0; i < 100; i++)
                world.CreateEntity(new Position(), new Velocity { X = 1 });
            NativeQuery movers = world.Query().With<Position>().With<Velocity>().Build();
            #region structural-check
            JobHandle moving = movers.ScheduleForEach<Drift, Position, Velocity>(new Drift { DeltaTime = 1 }, world);

            if (FrentJobSafety.Enabled)   // the Editor with safety checks on
                Assert.Catch<InvalidOperationException>(() => FrentJobSafety.CheckStructuralChange(world));

            moving.Complete();
            FrentJobSafety.CheckStructuralChange(world);   // fine now
            world.CreateEntity(new Position());
            #endregion
            FrentJobSafety.DisposeWorld(ref world);
        }
    }
}
