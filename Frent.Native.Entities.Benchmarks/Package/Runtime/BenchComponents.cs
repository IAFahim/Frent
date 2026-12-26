using Unity.Burst;
using Unity.Collections;
using Unity.Entities;

namespace FrentEntitiesBenchmarks
{
    public struct BenchPos : IComponentData
    {
        public float X;
        public float Y;
        public float Z;
    }

    public struct BenchVel : IComponentData
    {
        public float X;
        public float Y;
        public float Z;
    }

    public struct BenchActive : IComponentData, IEnableableComponent
    {
    }

    public struct BenchTarget : IComponentData
    {
        public Entity Target;
    }

    public struct BenchScore : IComponentData
    {
        public int Value;
    }

    public struct BenchWitness
    {
        [NativeDisableParallelForRestriction] public NativeArray<int> Hits;

        [BurstDiscard]
        public void Mark()
        {
            if (Hits.IsCreated && Hits[0] == 0) Hits[0] = 1;
        }
    }
}
