#region usings
using Frent.Native;
using Frent.Native.UnityBridge;
using Unity.Jobs;
using UnityEngine;
#endregion
using Frent.Native.Docs.UnitySamples;

#region register
// One line per wrapper type you schedule, once per assembly. Without it the job runs as managed code
// and an IL2CPP player may lack its code.
[assembly: RegisterGenericJobType(typeof(ForEachJob<Drift, Position, Velocity>))]
[assembly: RegisterGenericJobType(typeof(ChunkJobParallel<DespawnFar>))]
[assembly: RegisterGenericJobType(typeof(ChunkJob<SumX>))]
#endregion

namespace Frent.Native.Docs.UnitySamples
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    #region jobs
    public struct Position { public float X, Y; }
    public struct Velocity { public float X, Y; }

    public struct Drift : IForEach<Position, Velocity>
    {
        public float DeltaTime;

        public void Execute(ref Position p, ref Velocity v)
        {
            p.X += v.X * DeltaTime;
            p.Y += v.Y * DeltaTime;
        }
    }

    public unsafe struct DespawnFar : IChunkJob
    {
        public float Radius;
        public ComponentType PositionType;                     // read on the main thread
        public EntityCommandBuffer.ParallelWriter Commands;

        public void Execute(in ChunkView chunk, int chunkIndexInQuery)
        {
            Position* p = chunk.GetComponents<Position>(PositionType);
            EntityCommandBuffer.ParallelWriter w = Commands.ForThread(chunk.ThreadIndex);
            for (int row = 0; row < chunk.Count; row++)
                if (p[row].X * p[row].X + p[row].Y * p[row].Y > Radius * Radius)
                    w.DestroyEntity(chunkIndexInQuery, chunk.Entities[row]);   // sort key: the chunk index
        }
    }
    #endregion

    #region behaviour
    public sealed class Mover : MonoBehaviour
    {
        [SerializeField] public FrentWorldBehaviour frentWorld;   // assigned in the Inspector
        NativeQuery movers;
        SystemDesc despawnReads;

        void Start()
        {
            ref NativeWorld world = ref frentWorld.World;
            for (int i = 0; i < 10000; i++)
                world.CreateEntity(new Position(), new Velocity { X = 1 + i % 7, Y = 1 });
            movers = world.Query().With<Position>().With<Velocity>().Build();
            despawnReads = default(SystemDesc).Read<Position>();   // the despawn job only reads Position
        }

        void Update()
        {
            ref NativeWorld world = ref frentWorld.World;
            JobHandle moved = movers.ScheduleForEach<Drift, Position, Velocity>(
                new Drift { DeltaTime = Time.deltaTime }, world);
            JobHandle despawned = movers.ScheduleBurst(new DespawnFar
            {
                Radius = 500,
                PositionType = ComponentType<Position>.Value,
                Commands = frentWorld.CreateCommandBufferPlayedBackAtSyncPoint().AsParallelWriter(),
            }, world, despawnReads, moved);
            frentWorld.CompleteAtSyncPoint(despawned);   // completed and played back at the sync point
        }
    }
    #endregion

    #region single-threaded
    public unsafe struct SumX : IChunkJob
    {
        public ComponentType PositionType;
        public float Sum;   // carried from chunk to chunk: one copy of the job sees every chunk in order

        public void Execute(in ChunkView chunk, int chunkIndexInQuery)
        {
            Position* p = chunk.GetComponents<Position>(PositionType);
            for (int row = 0; row < chunk.Count; row++)
                Sum += p[row].X;
        }
    }
    #endregion
}
