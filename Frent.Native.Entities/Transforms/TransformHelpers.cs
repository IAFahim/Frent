using System.Runtime.CompilerServices;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Unity.Transforms
{
    public static class TransformHelpers
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 Translation(this in float4x4 m) => m.c3.xyz;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 Right(this in float4x4 m) => m.c0.xyz;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 Up(this in float4x4 m) => m.c1.xyz;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 Forward(this in float4x4 m) => m.c2.xyz;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 TransformPoint(this in float4x4 m, float3 point) => math.transform(m, point);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 TransformDirection(this in float4x4 m, float3 dir) => math.rotate(m, dir);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 InverseTransformPoint(this in float4x4 m, float3 point) => math.transform(math.inverse(m), point);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 InverseTransformDirection(this in float4x4 m, float3 dir) => math.rotate(math.inverse(m), dir);

        public static quaternion LookAtRotation(float3 sourcePosition, float3 targetPosition, float3 up)
            => quaternion.LookRotationSafe(targetPosition - sourcePosition, up);

        public static unsafe void ComputeWorldTransformMatrix(
            Entity entity,
            out float4x4 worldMatrix,
            ref ComponentLookup<LocalTransform> localTransformLookup,
            ref ComponentLookup<Parent> parentLookup,
            ref ComponentLookup<PostTransformMatrix> postTransformLookup)
        {
            const int StackCap = 16;
            Entity* stack = stackalloc Entity[StackCap];
            int count = 0;
            NativeList<Entity> spill = default;
            Entity current = entity;
            while (true)
            {
                if (count < StackCap) stack[count++] = current;
                else
                {
                    if (!spill.IsCreated) spill = new NativeList<Entity>(16, Allocator.Temp);
                    spill.Add(in current);
                    count++;
                }
                if (!parentLookup.TryGetComponent(current, out Parent p)) break;
                current = p.Value;
            }
            float4x4 acc = float4x4.identity;
            for (int i = count - 1; i >= 0; i--)
            {
                Entity e = i < StackCap ? stack[i] : spill[i - StackCap];
                float4x4 local = localTransformLookup.TryGetComponent(e, out LocalTransform lt) ? lt.ToMatrix() : float4x4.identity;
                if (postTransformLookup.TryGetComponent(e, out PostTransformMatrix ptm))
                    local = math.mul(local, ptm.Value);
                acc = math.mul(acc, local);
            }
            if (spill.IsCreated) spill.Dispose();
            worldMatrix = acc;
        }
    }
}
