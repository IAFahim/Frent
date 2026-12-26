using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Unity.Entities;
using Unity.Mathematics;

namespace Unity.Transforms
{
    [StructLayout(LayoutKind.Sequential, Size = 32)]
    public struct LocalTransform : IComponentData
    {
        public float3 Position;
        public float Scale;
        public quaternion Rotation;

        public static LocalTransform Identity => new LocalTransform
        {
            Position = float3.zero,
            Scale = 1f,
            Rotation = quaternion.identity
        };

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static LocalTransform FromPosition(float3 position)
            => new LocalTransform { Position = position, Scale = 1f, Rotation = quaternion.identity };

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static LocalTransform FromPosition(float x, float y, float z)
            => FromPosition(new float3(x, y, z));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static LocalTransform FromRotation(quaternion rotation)
            => new LocalTransform { Position = float3.zero, Scale = 1f, Rotation = rotation };

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static LocalTransform FromScale(float scale)
            => new LocalTransform { Position = float3.zero, Scale = scale, Rotation = quaternion.identity };

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static LocalTransform FromPositionRotation(float3 position, quaternion rotation)
            => new LocalTransform { Position = position, Scale = 1f, Rotation = rotation };

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static LocalTransform FromPositionRotationScale(float3 position, quaternion rotation, float scale)
            => new LocalTransform { Position = position, Scale = scale, Rotation = rotation };

        public static LocalTransform FromMatrix(in float4x4 m)
        {
            float s = math.length(m.c0.xyz);
            float inv = s > 0f ? 1f / s : 0f;
            var r = new float3x3(m.c0.xyz * inv, m.c1.xyz * inv, m.c2.xyz * inv);
            return new LocalTransform { Position = m.c3.xyz, Scale = s, Rotation = new quaternion(r) };
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly float4x4 ToMatrix() => float4x4.TRS(Position, Rotation, Scale);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly float4x4 ToInverseMatrix() => Inverse().ToMatrix();

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly LocalTransform Inverse()
        {
            quaternion inv = math.conjugate(Rotation);
            float invScale = 1f / Scale;
            return new LocalTransform { Position = math.rotate(inv, -Position) * invScale, Scale = invScale, Rotation = inv };
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly float3 TransformPoint(float3 point) => Position + math.rotate(Rotation, point) * Scale;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly float3 InverseTransformPoint(float3 point) => math.rotate(math.conjugate(Rotation), point - Position) / Scale;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly float3 TransformDirection(float3 direction) => math.rotate(Rotation, direction);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly float3 InverseTransformDirection(float3 direction) => math.rotate(math.conjugate(Rotation), direction);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly LocalTransform TransformTransform(LocalTransform local)
            => new LocalTransform
            {
                Position = TransformPoint(local.Position),
                Rotation = math.mul(Rotation, local.Rotation),
                Scale = Scale * local.Scale
            };

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly LocalTransform Translate(float3 translation)
            => new LocalTransform { Position = Position + translation, Scale = Scale, Rotation = Rotation };

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly LocalTransform RotateX(float angle)
            => new LocalTransform { Position = Position, Scale = Scale, Rotation = math.mul(Rotation, quaternion.RotateX(angle)) };

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly LocalTransform RotateY(float angle)
            => new LocalTransform { Position = Position, Scale = Scale, Rotation = math.mul(Rotation, quaternion.RotateY(angle)) };

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly LocalTransform RotateZ(float angle)
            => new LocalTransform { Position = Position, Scale = Scale, Rotation = math.mul(Rotation, quaternion.RotateZ(angle)) };

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly LocalTransform WithPosition(float3 position)
            => new LocalTransform { Position = position, Scale = Scale, Rotation = Rotation };

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly LocalTransform WithRotation(quaternion rotation)
            => new LocalTransform { Position = Position, Scale = Scale, Rotation = rotation };

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly LocalTransform WithScale(float scale)
            => new LocalTransform { Position = Position, Scale = scale, Rotation = Rotation };

        public readonly float3 Right() => math.rotate(Rotation, new float3(1f, 0f, 0f));
        public readonly float3 Up() => math.rotate(Rotation, new float3(0f, 1f, 0f));
        public readonly float3 Forward() => math.rotate(Rotation, new float3(0f, 0f, 1f));
    }

    [StructLayout(LayoutKind.Sequential, Size = 64)]
    public struct LocalToWorld : IComponentData
    {
        public float4x4 Value;

        public readonly float3 Right => Value.c0.xyz;
        public readonly float3 Up => Value.c1.xyz;
        public readonly float3 Forward => Value.c2.xyz;
        public readonly float3 Position => Value.c3.xyz;
        public readonly quaternion Rotation => new quaternion(math.orthonormalize(new float3x3(Value)));
    }

    [StructLayout(LayoutKind.Sequential, Size = 64)]
    public struct PostTransformMatrix : IComponentData
    {
        public float4x4 Value;
    }

    [StructLayout(LayoutKind.Sequential, Size = 8)]
    public struct Parent : IComponentData
    {
        public Entity Value;
    }

    [StructLayout(LayoutKind.Sequential, Size = 8)]
    public struct PreviousParent : ICleanupComponentData
    {
        public Entity Value;
    }

    [InternalBufferCapacity(0)]
    [StructLayout(LayoutKind.Sequential, Size = 8)]
    public struct Child : ICleanupBufferElementData
    {
        public Entity Value;
    }

    public struct Static : IComponentData
    {
    }
}
