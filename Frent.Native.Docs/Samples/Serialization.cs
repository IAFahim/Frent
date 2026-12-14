using System;
using System.IO;
using Frent.Native;
using NUnit.Framework;

namespace Frent.Native.Docs.Samples.Serialization
{
    public struct Position { public float X, Y; }
    public struct Saved { }
    public struct Follow { public Entity Leader; }
    public struct Section3 { }

    public class SerializationSamples
    {
        [Test]
        public void SaveAndLoad()
        {
            NativeWorld world = NativeWorld.Create();
            Entity leader = world.CreateEntity(new Position { X = 1 }, new Saved());
            world.CreateEntity(new Position { X = 2 }, new Follow { Leader = leader }, new Saved());
            #region save
            byte[] bytes = WorldSerializer.WriteToArray(world);                 // every entity, prefabs included
            byte[] some = WorldSerializer.WriteToArray(world, world.Query().With<Saved>().Build());

            using (var file = new MemoryStream())                                // or a FileStream
                WorldSerializer.Write(world, file);

            NativeByteWriter writer = NativeByteWriter.Create();                 // native memory, grows
            WorldSerializer.Write(world, writer);
            writer.Dispose();
            #endregion
            #region load
            NativeWorld other = NativeWorld.Create();
            WorldReadResult loaded = WorldSerializer.Read(other, bytes);
            // Fresh entity ids. Follow.Leader now points at the loaded copy of the leader.

            if (!WorldSerializer.TryRead(other, bytes, out WorldReadResult again, out WorldReadFailure failure))
                Console.WriteLine($"{failure.Error}: {failure.TypeName}");      // for example TypeChanged
            #endregion
            Assert.That(loaded.EntityCount, Is.EqualTo(2));
            var followers = other.Query().With<Follow>().Build();
            foreach (ChunkView c in followers.GetChunkIterator())
                for (int i = 0; i < c.Count; i++)
                {
                    Entity lead = other.GetComponent<Follow>(c.Entities[i]).Leader;
                    Assert.That(other.GetComponent<Position>(lead).X, Is.EqualTo(1f));
                }
            Assert.That(other.EntityCount, Is.EqualTo(4));
            #region sections
            // Load additively with a marker, and unload by query later.
            WorldSerializer.Read(other, some, new WorldReadOptions().AddToEachEntity(new Section3()));
            other.DestroyEntities(other.Query().With<Section3>().Build());
            #endregion
            Assert.That(other.EntityCount, Is.EqualTo(4));
            other.Dispose();
            world.Dispose();
        }
    }
}
