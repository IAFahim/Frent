using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Movement
{
    public struct Velocity : IComponentData { public float3 Value; }
    public struct Frozen : IComponentData { }

    [BurstCompile, WithNone(typeof(Frozen))]
    public partial struct Move : IJobEntity
    {
        public float Dt;

        void Execute(ref LocalTransform transform, in Velocity velocity)
            => transform.Position += velocity.Value * Dt;
    }

    [BurstCompile]
    public partial struct MoveSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            new Move { Dt = SystemAPI.Time.DeltaTime }.ScheduleParallel();
        }
    }
}
