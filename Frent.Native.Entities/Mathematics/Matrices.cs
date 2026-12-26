using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Unity.Mathematics
{
    [StructLayout(LayoutKind.Sequential)]
    public struct quaternion : IEquatable<quaternion>
    {
        public float4 value;

        public static readonly quaternion identity = new quaternion(0f, 0f, 0f, 1f);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public quaternion(float x, float y, float z, float w) => value = new float4(x, y, z, w);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public quaternion(float4 value) => this.value = value;

        public quaternion(float3x3 m)
        {
            float3 u = m.c0;
            float3 v = m.c1;
            float3 w = m.c2;
            float trace = u.x + v.y + w.z;
            if (trace > 0f)
            {
                float s = MathF.Sqrt(trace + 1f) * 2f;
                value = new float4((v.z - w.y) / s, (w.x - u.z) / s, (u.y - v.x) / s, 0.25f * s);
            }
            else if (u.x > v.y && u.x > w.z)
            {
                float s = MathF.Sqrt(1f + u.x - v.y - w.z) * 2f;
                value = new float4(0.25f * s, (u.y + v.x) / s, (w.x + u.z) / s, (v.z - w.y) / s);
            }
            else if (v.y > w.z)
            {
                float s = MathF.Sqrt(1f + v.y - u.x - w.z) * 2f;
                value = new float4((u.y + v.x) / s, 0.25f * s, (v.z + w.y) / s, (w.x - u.z) / s);
            }
            else
            {
                float s = MathF.Sqrt(1f + w.z - u.x - v.y) * 2f;
                value = new float4((w.x + u.z) / s, (v.z + w.y) / s, 0.25f * s, (u.y - v.x) / s);
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static quaternion AxisAngle(float3 axis, float angle)
        {
            float half = angle * 0.5f;
            float s = MathF.Sin(half);
            float c = MathF.Cos(half);
            return new quaternion(new float4(axis * s, c));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static quaternion RotateX(float angle)
        {
            float half = angle * 0.5f;
            return new quaternion(MathF.Sin(half), 0f, 0f, MathF.Cos(half));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static quaternion RotateY(float angle)
        {
            float half = angle * 0.5f;
            return new quaternion(0f, MathF.Sin(half), 0f, MathF.Cos(half));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static quaternion RotateZ(float angle)
        {
            float half = angle * 0.5f;
            return new quaternion(0f, 0f, MathF.Sin(half), MathF.Cos(half));
        }

        public static quaternion EulerXYZ(float3 xyz)
        {
            float cx = MathF.Cos(xyz.x * 0.5f), sx = MathF.Sin(xyz.x * 0.5f);
            float cy = MathF.Cos(xyz.y * 0.5f), sy = MathF.Sin(xyz.y * 0.5f);
            float cz = MathF.Cos(xyz.z * 0.5f), sz = MathF.Sin(xyz.z * 0.5f);
            return new quaternion(
                sx * cy * cz + cx * sy * sz,
                cx * sy * cz - sx * cy * sz,
                cx * cy * sz + sx * sy * cz,
                cx * cy * cz - sx * sy * sz);
        }

        public static quaternion EulerZXY(float3 xyz)
        {
            float cx = MathF.Cos(xyz.x * 0.5f), sx = MathF.Sin(xyz.x * 0.5f);
            float cy = MathF.Cos(xyz.y * 0.5f), sy = MathF.Sin(xyz.y * 0.5f);
            float cz = MathF.Cos(xyz.z * 0.5f), sz = MathF.Sin(xyz.z * 0.5f);
            return new quaternion(
                sx * cy * cz - cx * sy * sz,
                cx * sy * cz + sx * cy * sz,
                cx * cy * sz + sx * sy * cz,
                cx * cy * cz - sx * sy * sz);
        }

        public static quaternion Euler(float x, float y, float z) => EulerZXY(new float3(x, y, z));

        public static quaternion LookRotation(float3 forward, float3 up)
        {
            float3 t = math.normalize(math.cross(up, forward));
            return new quaternion(new float3x3(t, math.cross(forward, t), forward));
        }

        public static quaternion LookRotationSafe(float3 forward, float3 up)
        {
            float forwardLenSq = math.dot(forward, forward);
            float upLenSq = math.dot(up, up);
            forward = forward * math.rsqrt(forwardLenSq);
            up = up * math.rsqrt(upLenSq);
            float3 t = math.cross(up, forward);
            float tLenSq = math.dot(t, t);
            t = t * math.rsqrt(tLenSq);
            float mn = math.min(math.min(forwardLenSq, upLenSq), tLenSq);
            if (!(mn > 1e-35f) || float.IsNaN(mn)) return identity;
            return new quaternion(new float3x3(t, math.cross(forward, t), forward));
        }

        public readonly bool Equals(quaternion o) => value.Equals(o.value);
        public override readonly bool Equals(object? o) => o is quaternion v && Equals(v);
        public override readonly int GetHashCode() => value.GetHashCode();
        public override readonly string ToString() => $"quaternion({value.x}f, {value.y}f, {value.z}f, {value.w}f)";
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct float3x3 : IEquatable<float3x3>
    {
        public float3 c0;
        public float3 c1;
        public float3 c2;

        public static readonly float3x3 identity = new float3x3(
            new float3(1f, 0f, 0f),
            new float3(0f, 1f, 0f),
            new float3(0f, 0f, 1f));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float3x3(float3 c0, float3 c1, float3 c2) { this.c0 = c0; this.c1 = c1; this.c2 = c2; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float3x3(quaternion q)
        {
            float4 v = q.value;
            float4 v2 = v + v;
            c0 = new float3(
                1f - (v2.y * v.y + v2.z * v.z),
                v2.y * v.x + v2.z * v.w,
                v2.z * v.x - v2.y * v.w);
            c1 = new float3(
                v2.x * v.y - v2.z * v.w,
                1f - (v2.z * v.z + v2.x * v.x),
                v2.z * v.y + v2.x * v.w);
            c2 = new float3(
                v2.x * v.z + v2.y * v.w,
                v2.y * v.z - v2.x * v.w,
                1f - (v2.x * v.x + v2.y * v.y));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float3x3(float4x4 m)
        {
            c0 = m.c0.xyz;
            c1 = m.c1.xyz;
            c2 = m.c2.xyz;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3x3 Scale(float3 s)
            => new float3x3(new float3(s.x, 0f, 0f), new float3(0f, s.y, 0f), new float3(0f, 0f, s.z));

        public readonly bool Equals(float3x3 o) => c0.Equals(o.c0) && c1.Equals(o.c1) && c2.Equals(o.c2);
        public override readonly bool Equals(object? o) => o is float3x3 v && Equals(v);
        public override readonly int GetHashCode() => HashCode.Combine(c0, c1, c2);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct float4x4 : IEquatable<float4x4>
    {
        public float4 c0;
        public float4 c1;
        public float4 c2;
        public float4 c3;

        public static readonly float4x4 identity = new float4x4(
            new float4(1f, 0f, 0f, 0f),
            new float4(0f, 1f, 0f, 0f),
            new float4(0f, 0f, 1f, 0f),
            new float4(0f, 0f, 0f, 1f));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float4x4(float4 c0, float4 c1, float4 c2, float4 c3)
        {
            this.c0 = c0;
            this.c1 = c1;
            this.c2 = c2;
            this.c3 = c3;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float4x4(float3x3 rotation, float3 translation)
        {
            c0 = new float4(rotation.c0, 0f);
            c1 = new float4(rotation.c1, 0f);
            c2 = new float4(rotation.c2, 0f);
            c3 = new float4(translation, 1f);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4x4 TRS(float3 translation, quaternion rotation, float3 scale)
        {
            float3x3 r = new float3x3(rotation);
            return new float4x4(
                new float4(r.c0 * scale.x, 0f),
                new float4(r.c1 * scale.y, 0f),
                new float4(r.c2 * scale.z, 0f),
                new float4(translation, 1f));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4x4 TRS(float3 translation, quaternion rotation, float scale)
        {
            float3x3 r = new float3x3(rotation);
            return new float4x4(
                new float4(r.c0 * scale, 0f),
                new float4(r.c1 * scale, 0f),
                new float4(r.c2 * scale, 0f),
                new float4(translation, 1f));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4x4 Translate(float3 t)
            => new float4x4(identity.c0, identity.c1, identity.c2, new float4(t, 1f));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4x4 Scale(float s)
            => new float4x4(
                new float4(s, 0f, 0f, 0f),
                new float4(0f, s, 0f, 0f),
                new float4(0f, 0f, s, 0f),
                new float4(0f, 0f, 0f, 1f));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4x4 Scale(float3 s)
            => new float4x4(
                new float4(s.x, 0f, 0f, 0f),
                new float4(0f, s.y, 0f, 0f),
                new float4(0f, 0f, s.z, 0f),
                new float4(0f, 0f, 0f, 1f));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4x4 Scale(float x, float y, float z) => Scale(new float3(x, y, z));

        public readonly bool Equals(float4x4 o)
            => c0.Equals(o.c0) && c1.Equals(o.c1) && c2.Equals(o.c2) && c3.Equals(o.c3);
        public override readonly bool Equals(object? o) => o is float4x4 v && Equals(v);
        public override readonly int GetHashCode() => HashCode.Combine(c0, c1, c2, c3);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RigidTransform : IEquatable<RigidTransform>
    {
        public quaternion rot;
        public float3 pos;

        public static readonly RigidTransform identity = new RigidTransform(quaternion.identity, float3.zero);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public RigidTransform(quaternion rotation, float3 translation)
        {
            rot = rotation;
            pos = translation;
        }

        public readonly bool Equals(RigidTransform o) => rot.Equals(o.rot) && pos.Equals(o.pos);
        public override readonly bool Equals(object? o) => o is RigidTransform v && Equals(v);
        public override readonly int GetHashCode() => HashCode.Combine(rot, pos);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Random
    {
        public uint state;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Random(uint seed) => state = seed == 0 ? 1u : seed;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Random CreateFromIndex(uint index)
        {
            uint s = index * 0x9E3779B9u + 0x7F4A7C15u;
            s ^= s >> 15;
            s *= 0x2C1B3C6Du;
            s ^= s >> 12;
            s *= 0x297A2D39u;
            s ^= s >> 15;
            return new Random(s == 0 ? 1u : s);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public uint NextUInt()
        {
            uint t = state;
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return t;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int NextInt(int min, int max)
        {
            uint range = (uint)(max - min);
            return min + (int)(((ulong)NextUInt() * range) >> 32);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float NextFloat() => (NextUInt() >> 8) * (1f / 16777216f);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float NextFloat(float min, float max) => NextFloat() * (max - min) + min;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float3 NextFloat3(float3 min, float3 max)
            => new float3(NextFloat(min.x, max.x), NextFloat(min.y, max.y), NextFloat(min.z, max.z));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public quaternion NextQuaternionRotation()
        {
            float3 u = new float3(NextFloat(), NextFloat(), NextFloat());
            float u1Sqrt = MathF.Sqrt(1f - u.x);
            float u1SqrtInv = MathF.Sqrt(u.x);
            float a = u.y * 2f * math.PI;
            float b = u.z * 2f * math.PI;
            return new quaternion(
                u1Sqrt * MathF.Sin(a),
                u1Sqrt * MathF.Cos(a),
                u1SqrtInv * MathF.Sin(b),
                u1SqrtInv * MathF.Cos(b));
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct float3x4 : IEquatable<float3x4>
    {
        public float3 c0;
        public float3 c1;
        public float3 c2;
        public float3 c3;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float3x4(float3 c0, float3 c1, float3 c2, float3 c3)
        {
            this.c0 = c0;
            this.c1 = c1;
            this.c2 = c2;
            this.c3 = c3;
        }

        public readonly bool Equals(float3x4 o) => c0.Equals(o.c0) && c1.Equals(o.c1) && c2.Equals(o.c2) && c3.Equals(o.c3);
        public override readonly bool Equals(object? o) => o is float3x4 v && Equals(v);
        public override readonly int GetHashCode() => HashCode.Combine(c0, c1, c2, c3);
        public static bool operator ==(float3x4 a, float3x4 b) => a.Equals(b);
        public static bool operator !=(float3x4 a, float3x4 b) => !a.Equals(b);
    }

    [StructLayout(LayoutKind.Sequential, Size = 2)]
    public struct half : IEquatable<half>
    {
        public ushort value;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public half(float v) => value = BitConverter.HalfToUInt16Bits((Half)v);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static implicit operator float(half h) => (float)BitConverter.UInt16BitsToHalf(h.value);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static explicit operator half(float v) => new half(v);

        public readonly bool Equals(half other) => value == other.value;
        public override readonly bool Equals(object? obj) => obj is half o && Equals(o);
        public override readonly int GetHashCode() => value;
        public override readonly string ToString() => ((float)this).ToString();
    }

    [StructLayout(LayoutKind.Sequential, Size = 6)]
    public struct half3 : IEquatable<half3>
    {
        public half x, y, z;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public half3(half x, half y, half z) { this.x = x; this.y = y; this.z = z; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public half3(float3 v) { x = new half(v.x); y = new half(v.y); z = new half(v.z); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static implicit operator float3(half3 v) => new float3(v.x, v.y, v.z);

        public readonly bool Equals(half3 o) => x.Equals(o.x) && y.Equals(o.y) && z.Equals(o.z);
        public override readonly bool Equals(object? obj) => obj is half3 o && Equals(o);
        public override readonly int GetHashCode() => HashCode.Combine(x, y, z);
    }

    [StructLayout(LayoutKind.Sequential, Size = 8)]
    public struct half4 : IEquatable<half4>
    {
        public half x, y, z, w;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public half4(half x, half y, half z, half w) { this.x = x; this.y = y; this.z = z; this.w = w; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public half4(float4 v) { x = new half(v.x); y = new half(v.y); z = new half(v.z); w = new half(v.w); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static implicit operator float4(half4 v) => new float4(v.x, v.y, v.z, v.w);

        public readonly bool Equals(half4 o) => x.Equals(o.x) && y.Equals(o.y) && z.Equals(o.z) && w.Equals(o.w);
        public override readonly bool Equals(object? obj) => obj is half4 o && Equals(o);
        public override readonly int GetHashCode() => HashCode.Combine(x, y, z, w);
    }
}
