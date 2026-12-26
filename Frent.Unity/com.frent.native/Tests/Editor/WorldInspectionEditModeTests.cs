using System;
using System.Collections.Generic;
using System.Linq;
using Frent.Native.UnityBridge.EditorTools;
using NUnit.Framework;

namespace Frent.Native.UnityBridge.EditorTests
{
    public enum Mood { Calm, Angry }
    public struct Range { public float Min, Max; }
    public struct Exact : IFormattable
    {
        public int Whole;
        public override string ToString() => "exactly " + Whole;
        public string ToString(string format, IFormatProvider culture) => ToString();
    }
    public struct Everything
    {
        public int Count;
        public float Speed;
        public bool Ready;
        public Mood Mood;
        public Range Sight;
        public Exact Exact;
        public Entity Friend;
        public int Kills { get; set; }
    }
    public struct Asleep : IEnableableComponent { public int Hours; }
    public struct Team : ISharedComponentData { public int Id; }
    public struct Region { public int X; }
    public struct Hostile { }

    /// <summary>What the Frent Worlds window and the Inspector read of a world.</summary>
    public sealed class WorldInspectionEditModeTests
    {
        NativeWorld world;

        [SetUp]
        public void Create() => world = FrentWorlds.Create("Inspected", 64);

        [TearDown]
        public void DisposeWorld()
        {
            if (world.IsCreated)
                world.Dispose();
        }

        static string[] Read(NativeWorld world, Entity entity)
        {
            var lines = new List<DataLine>();
            Assert.IsTrue(WorldInspection.ReadEntity(world, entity, lines));
            return lines.Select(l => l.ToString()).ToArray();
        }

        static int Listed(NativeWorld world) => FrentWorlds.All.Count(w => w.World == world);

        [Test]
        public void AWorldIsListedByNameUntilItIsDisposed()
        {
            Assert.AreEqual("Inspected", world.GetName());
            Assert.AreEqual(1, Listed(world));
            NativeWorld second = new FrentUnityAllocator().CreateWorld(64);
            Assert.AreEqual("World", second.GetName());
            ulong number = FrentWorlds.All.Single(w => w.World == second).SequenceNumber;
            NativeWorld copy = second;
            second.Dispose();
            Assert.AreEqual(0, Listed(copy), "no job ever ran on it, and it still left the list");
            Assert.AreEqual(1, Listed(world));
            Assert.IsTrue(FrentWorlds.All.All(w => w.SequenceNumber != number));
        }

        [Test]
        public void AnEntityReadsAsItsComponentsAndTheirFields()
        {
            Entity friend = world.CreateEntity(new Hostile());
            Entity entity = world.CreateEntity(new Everything
            {
                Count = 3, Speed = 1.5f, Ready = true, Mood = Mood.Angry, Sight = new Range { Min = 0.1f, Max = 20f },
                Exact = new Exact { Whole = 7 }, Friend = friend, Kills = 2,
            });
            string friendName = "Entity (" + friend.Index + ":" + friend.Version + ")";
            Assert.AreEqual(string.Join("\n", "Everything", "  Count: 3", "  Speed: 1.5", "  Ready: True", "  Mood: Angry", "  Sight", "    Min: 0.1", "    Max: 20",
                "  Exact: exactly 7", "  Friend: " + friendName, "  Kills: 2"), string.Join("\n", Read(world, entity)));

            var lines = new List<DataLine>();
            WorldInspection.ReadEntity(world, entity, lines);
            Assert.AreEqual(friend, lines.Single(l => l.Name == "Friend").Entity, "the window follows it on a click");
            Assert.AreEqual("Hostile: tag", string.Join("\n", Read(world, friend)));
        }

        [Test]
        public void EveryKindOfComponentReads()
        {
            Entity entity = world.CreateEntity(new Asleep { Hours = 8 });
            world.SetComponentEnabled<Asleep>(entity, false);
            world.AddSharedComponent(entity, new Team { Id = 4 });
            world.AddChunkComponent<Region>(entity);
            world.SetChunkComponent(entity, new Region { X = 9 });
            DynamicBuffer<UnitHit> hits = world.AddBuffer<UnitHit>(entity);
            hits.Add(new UnitHit { Damage = 5 });
            hits.Add(new UnitHit { Damage = 6 });
            Assert.AreEqual(string.Join("\n", "Asleep: disabled", "  Hours: 8", "Region: one per chunk", "  X: 9", "Team: shared", "  Id: 4",
                "UnitHit: 2 elements", "  [0]", "    Damage: 5", "  [1]", "    Damage: 6"), string.Join("\n", Read(world, entity)));
        }

        [Test]
        public void ALongBufferIsCutShort()
        {
            Entity entity = world.CreateEntity(new Hostile());
            DynamicBuffer<UnitHit> hits = world.AddBuffer<UnitHit>(entity);
            for (int i = 0; i < 1000; i++)
                hits.Add(new UnitHit());
            string[] lines = Read(world, entity);
            Assert.AreEqual("UnitHit: 1000 elements", lines[1]);
            Assert.AreEqual("  …: 968 more", lines[lines.Length - 1]);
        }

        [Test]
        public void ReadingWaitsForTheJobsThatWrite()
        {
            Entity entity = world.CreateEntity(new UnitPosition { X = 1f }, new UnitVelocity { X = 2f });
            new AddVelocity { Seconds = 1f }.ScheduleParallel(world.Query().With<UnitPosition>().With<UnitVelocity>().Build());
            Assert.IsTrue(Read(world, entity).Contains("  X: 3"));
        }

        [Test]
        public void ADeadEntityReadsAsNothing()
        {
            Entity entity = world.CreateEntity(new Hostile());
            world.DestroyEntity(entity);
            var lines = new List<DataLine> { new DataLine(0, "old", "") };
            Assert.IsFalse(WorldInspection.ReadEntity(world, entity, lines));
            Assert.AreEqual(0, lines.Count);
            Assert.IsFalse(WorldInspection.ReadEntity(world, Entity.Null, lines));
        }

        [Test]
        public void ArchetypesAreFoundByPartsOfComponentNames()
        {
            for (int i = 0; i < 5; i++)
                world.CreateEntity(new UnitPosition(), new UnitVelocity());
            world.CreateEntity(new UnitPosition());
            world.CreateEntity(new Hostile());
            var found = new List<Archetype>();
            string Search(string words)
            {
                WorldInspection.FindArchetypes(world, words, found);
                return string.Join(" | ", found.Select(a => string.Join(" ", WorldInspection.ComponentNames(a)) + " " + a.EntityCount));
            }
            Assert.AreEqual("UnitPosition UnitVelocity 5 | UnitPosition 1", Search("position"));
            Assert.AreEqual("UnitPosition UnitVelocity 5", Search("POSITION, vel"));
            Assert.AreEqual("", Search("position hostile"));
            Assert.AreEqual(3, Search("").Split('|').Length);
        }

        [Test]
        public void EntitiesAreFoundByPlaceAndByIndex()
        {
            var entities = new Entity[2500]; // several chunks
            for (int i = 0; i < entities.Length; i++)
                entities[i] = world.CreateEntity(new UnitPosition { X = i });
            Archetype archetype = world.GetArchetype(entities[0]);
            Assert.IsTrue(archetype.ChunkCount > 1);
            var seen = new HashSet<Entity>();
            for (int i = 0; i < archetype.EntityCount; i++)
                Assert.IsTrue(seen.Add(WorldInspection.EntityAt(archetype, i)));
            Assert.IsTrue(entities.All(seen.Contains));
            Assert.AreEqual(Entity.Null, WorldInspection.EntityAt(archetype, archetype.EntityCount));
            Assert.AreEqual(entities[2222], WorldInspection.EntityWithIndex(world, entities[2222].Index));
            Assert.AreEqual(Entity.Null, WorldInspection.EntityWithIndex(world, 1 << 28));
        }
    }
}
