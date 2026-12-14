using System.Collections.Generic;
using Frent;
using Frent.Systems;
using Frent.Unmanaged;
using Frent.Unmanaged.UnityBridge;
using Frent.Unmanaged.UnityBridge.EditorTests;
using NUnit.Framework;
using Unity.Jobs;

[assembly: RegisterGenericJobType(typeof(ViewForEachJob<AddVelocityTimesSeconds, ViewTestPosition, ViewTestVelocity>))]
[assembly: RegisterGenericJobType(typeof(ViewForEachWithEntityJob<StampEntityId, ViewTestStamp>))]
[assembly: RegisterGenericJobType(typeof(ArchetypeViewJobParallel<CopyHealthThroughLookup>))]

namespace Frent.Unmanaged.UnityBridge.EditorTests
{
    public struct ViewTestPosition { public float X; }

    public struct ViewTestVelocity { public float X; }

    public struct ViewTestStamp { public int EntityIdPlusOne; }

    public struct ViewTestHealth { public int Value; }

    public struct ViewTestTarget { public Entity Target; public int CopiedHealth; }

    public struct AddVelocityTimesSeconds : IAction<ViewTestPosition, ViewTestVelocity>
    {
        public float Seconds;

        public void Run(ref ViewTestPosition position, ref ViewTestVelocity velocity)
        {
            position.X += velocity.X * Seconds;
        }
    }

    public struct StampEntityId : IEntityAction<ViewTestStamp>
    {
        public void Run(Entity entity, ref ViewTestStamp stamp)
        {
            stamp.EntityIdPlusOne = 1;
        }
    }

    public unsafe struct CopyHealthThroughLookup : INativeArchetypeJob
    {
        public NativeComponentLookup<ViewTestHealth> Health;

        public void Execute(in NativeArchetypeView archetype)
        {
            NativeArchetypeView rows = archetype;
            ViewTestTarget* targets = rows.GetComponents<ViewTestTarget>(0);
            for (int row = 0; row < rows.Count; row++)
            {
                if (Health.TryGetComponent(targets[row].Target, out ViewTestHealth health))
                    targets[row].CopiedHealth = health.Value;
            }
        }
    }

    public sealed class WorldViewEditModeTests
    {
        [Test]
        public void ScheduleForEachMovesEveryEntityAcrossArchetypes()
        {
            using (World world = new World())
            {
                List<Entity> spawned = new List<Entity>();
                for (int i = 0; i < 5000; i++)
                {
                    spawned.Add(i % 2 == 0
                        ? world.Create(new ViewTestPosition { X = i }, new ViewTestVelocity { X = 1 + i % 3 })
                        : world.Create(new ViewTestPosition { X = i }, new ViewTestVelocity { X = 1 + i % 3 }, new ViewTestStamp()));
                }

                Query movers = world.CreateQuery().With<ViewTestPosition>().With<ViewTestVelocity>().Build();
                NativeQueryView view = movers.CreateNativeView<ViewTestPosition, ViewTestVelocity>(256);
                try
                {
                    view.ScheduleForEach<AddVelocityTimesSeconds, ViewTestPosition, ViewTestVelocity>(
                        new AddVelocityTimesSeconds { Seconds = 2f }).Complete();
                }
                finally
                {
                    view.Dispose();
                }

                for (int i = 0; i < spawned.Count; i++)
                    Assert.AreEqual(i + (1 + i % 3) * 2f, spawned[i].Get<ViewTestPosition>().X);
            }
        }

        [Test]
        public void ScheduleForEachWithEntityVisitsEveryRowOnce()
        {
            using (World world = new World())
            {
                List<Entity> spawned = new List<Entity>();
                for (int i = 0; i < 3000; i++)
                    spawned.Add(world.Create(new ViewTestStamp()));

                NativeQueryView view = world.CreateQuery().With<ViewTestStamp>().Build().CreateNativeView<ViewTestStamp>(100);
                try
                {
                    view.ScheduleForEachWithEntity<StampEntityId, ViewTestStamp>(new StampEntityId()).Complete();
                }
                finally
                {
                    view.Dispose();
                }

                foreach (Entity entity in spawned)
                    Assert.AreEqual(1, entity.Get<ViewTestStamp>().EntityIdPlusOne);
            }
        }

        [Test]
        public void ArchetypeJobReadsOtherEntitiesThroughALookup()
        {
            using (World world = new World())
            {
                List<Entity> sources = new List<Entity>();
                List<Entity> readers = new List<Entity>();
                for (int i = 0; i < 500; i++)
                {
                    Entity source = world.Create(new ViewTestHealth { Value = i * 7 });
                    sources.Add(source);
                    readers.Add(world.Create(new ViewTestTarget { Target = source }));
                }

                NativeEntityLookup entities = world.CreateNativeEntityLookup();
                NativeQueryView view = world.CreateQuery().With<ViewTestTarget>().Build().CreateNativeView<ViewTestTarget>();
                try
                {
                    view.ScheduleArchetypes(new CopyHealthThroughLookup { Health = entities.GetComponentLookup<ViewTestHealth>() }).Complete();
                }
                finally
                {
                    view.Dispose();
                    entities.Dispose();
                }

                for (int i = 0; i < readers.Count; i++)
                    Assert.AreEqual(i * 7, readers[i].Get<ViewTestTarget>().CopiedHealth);
            }
        }

        [Test]
        public void SchedulingAStaleViewThrows()
        {
            using (World world = new World())
            {
                world.Create(new ViewTestStamp());
                NativeQueryView view = world.CreateQuery().With<ViewTestStamp>().Build().CreateNativeView<ViewTestStamp>();
                try
                {
                    world.Create(new ViewTestStamp());
                    Assert.Throws<System.InvalidOperationException>(() =>
                        view.ScheduleForEachWithEntity<StampEntityId, ViewTestStamp>(new StampEntityId()));
                }
                finally
                {
                    view.Dispose();
                }
            }
        }
    }
}
