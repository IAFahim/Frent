#region usings
using Frent.Native;
using Frent.Native.UnityBridge;
using Unity.Jobs;
using UnityEngine;
#endregion

namespace Frent.Native.Docs.UnitySamples
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    #region jobs
    public struct Position { public float X, Y; }
    public struct Velocity { public float X, Y; }

    public partial struct Drift : IJobEntity
    {
        public float DeltaTime;

        void Execute(ref Position p, in Velocity v)
        {
            p.X += v.X * DeltaTime;
            p.Y += v.Y * DeltaTime;
        }
    }

    public partial struct DespawnFar : IJobEntity
    {
        public float Radius;
        public EntityCommandBuffer.ParallelWriter Commands;

        void Execute(Entity entity, [ChunkIndexInQuery] int chunkIndex, in Position p)
        {
            if (p.X * p.X + p.Y * p.Y > Radius * Radius)
                Commands.DestroyEntity(chunkIndex, entity);   // sort key: the chunk index
        }
    }
    #endregion

    #region behaviour
    public sealed class Mover : MonoBehaviour
    {
        [SerializeField] public FrentWorldBehaviour frentWorld;   // assigned in the Inspector

        void Start()
        {
            NativeWorld world = frentWorld.World;
            for (int i = 0; i < 10000; i++)
                world.CreateEntity(new Position(), new Velocity { X = 1 + i % 7, Y = 1 });
        }

        void Update()
        {
            NativeWorld world = frentWorld.World;
            JobHandle moved = new Drift { DeltaTime = Time.deltaTime }.ScheduleParallel(world);
            new DespawnFar
            {
                Radius = 500,
                Commands = frentWorld.CreateCommandBufferPlayedBackAtSyncPoint().AsParallelWriter(),
            }.ScheduleParallel(world, moved);   // the sync point completes both and plays the commands back
        }
    }
    #endregion

    #region chunk-job
    public unsafe struct SumX : IChunkJob
    {
        public ComponentType PositionType;   // read on the main thread
        public float Sum;

        public void Execute(in ChunkView chunk, int chunkIndexInQuery)
        {
            Position* p = chunk.GetComponents<Position>(PositionType);
            for (int row = 0; row < chunk.Count; row++)
                Sum += p[row].X;
        }
    }
    #endregion

    #region foreach-job
    public struct Damp : IForEach<Velocity>
    {
        public float Factor;
        public void Execute(ref Velocity v) { v.X *= Factor; v.Y *= Factor; }
    }
    #endregion

    #region own-job
    public struct StopOne : IJob
    {
        [global::Unity.Collections.LowLevel.Unsafe.NativeDisableUnsafePtrRestriction]
        public ComponentLookup<Velocity> Velocities;
        public Entity Target;
        public void Execute() => Velocities[Target] = default;
    }
    #endregion
}
