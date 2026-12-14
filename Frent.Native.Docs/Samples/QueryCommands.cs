using System;
using Frent.Native;
using NUnit.Framework;

namespace Frent.Native.Docs.Samples.QueryCommands
{
    public struct Position { public float X, Y; }
    public struct Doomed { }
    public struct Alive : IEnableableComponent { }
    public struct Hit : IBufferElementData { public int Damage; }

    public class QueryCommandSamples
    {
        [Test]
        public void ByQuery()
        {
            NativeWorld world = NativeWorld.Create();
            for (int i = 0; i < 100; i++)
            {
                Entity e = world.CreateEntity(new Position { X = i }, new Alive());
                world.AddBuffer<Hit>(e);
            }
            Entity one = world.CreateEntity(new Position(), new Alive());
            world.AddBuffer<Hit>(one);
            NativeQuery positioned = world.Query().With<Position>().Build();
            #region by-query
            EntityCommandBuffer ecb = world.CreateCommandBuffer();

            // The query is read now, filters included: one command per entity that matches at this call.
            ecb.SetComponentEnabled<Alive>(positioned, false);
            ecb.AddComponent<Doomed>(positioned);
            ecb.SetComponent(positioned, new Position { X = -1 });

            ecb.ClearBuffer<Hit>(one);
            ecb.SetBuffer<Hit>(one, stackalloc Hit[] { new Hit { Damage = 3 }, new Hit { Damage = 4 } });

            ecb.Playback(ref world);
            ecb.DestroyEntity(world.Query().With<Doomed>().Build());
            ecb.Playback(ref world);
            ecb.Dispose();
            #endregion
            Assert.That(world.EntityCount, Is.EqualTo(0));
            world.Dispose();
        }
    }
}
