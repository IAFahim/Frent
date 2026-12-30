using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace Unity.Mathematics
{
    public static class math
    {
        public const float PI = 3.14159265358979323846f;
        public const float TAU = 6.28318530717958647692f;
        public const float EPSILON = 1.19209290e-07f;
        public const float FLT_MIN_NORMAL = 1.175494351e-38f;
        public const float TORADIANS = PI / 180f;
        public const float TODEGREES = 180f / PI;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float2 float2(float x, float y) => new float2(x, y);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 float3(float x, float y, float z) => new float3(x, y, z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4 float4(float x, float y, float z, float w) => new float4(x, y, z, w);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4 float4(float3 xyz, float w) => new float4(xyz, w);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int2 int2(int x, int y) => new int2(x, y);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int3 int3(int x, int y, int z) => new int3(x, y, z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int4 int4(int x, int y, int z, int w) => new int4(x, y, z, w);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static uint2 uint2(uint x, uint y) => new uint2(x, y);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static uint3 uint3(uint x, uint y, uint z) => new uint3(x, y, z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static uint4 uint4(uint x, uint y, uint z, uint w) => new uint4(x, y, z, w);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static quaternion quaternion(float x, float y, float z, float w) => new quaternion(x, y, z, w);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static quaternion quaternion(float4 v) => new quaternion(v);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float asfloat(uint x) => BitConverter.UInt32BitsToSingle(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float asfloat(int x) => BitConverter.Int32BitsToSingle(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static uint asuint(float x) => BitConverter.SingleToUInt32Bits(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int asint(float x) => BitConverter.SingleToInt32Bits(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int3 asint(float3 x) => new int3(asint(x.x), asint(x.y), asint(x.z));
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 asfloat(uint3 x) => new float3(asfloat(x.x), asfloat(x.y), asfloat(x.z));
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static uint3 asuint(float3 x) => new uint3(asuint(x.x), asuint(x.y), asuint(x.z));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float radians(float x) => x * TORADIANS;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float degrees(float x) => x * TODEGREES;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float abs(float x) => MathF.Abs(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int abs(int x) => Math.Abs(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 abs(float3 x) => new float3(MathF.Abs(x.x), MathF.Abs(x.y), MathF.Abs(x.z));
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float min(float a, float b) => a < b ? a : b;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float max(float a, float b) => a > b ? a : b;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int min(int a, int b) => a < b ? a : b;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int max(int a, int b) => a > b ? a : b;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static uint max(uint a, uint b) => a > b ? a : b;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 min(float3 a, float3 b) => new float3(min(a.x, b.x), min(a.y, b.y), min(a.z, b.z));
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 max(float3 a, float3 b) => new float3(max(a.x, b.x), max(a.y, b.y), max(a.z, b.z));
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float clamp(float x, float a, float b) => max(a, min(b, x));
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int clamp(int x, int a, int b) => max(a, min(b, x));
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float saturate(float x) => clamp(x, 0f, 1f);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float lerp(float a, float b, float s) => a + s * (b - a);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float2 lerp(float2 a, float2 b, float s) => a + s * (b - a);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 lerp(float3 a, float3 b, float s) => a + s * (b - a);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4 lerp(float4 a, float4 b, float s) => a + s * (b - a);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool isfinite(float x) => float.IsFinite(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool isfinite(double x) => double.IsFinite(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float mad(float a, float b, float c) => a * b + c;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float select(float a, float b, bool c) => c ? b : a;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 select(float3 a, float3 b, bool c) => c ? b : a;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 select(float3 a, float3 b, bool3 c) => new float3(c.x ? b.x : a.x, c.y ? b.y : a.y, c.z ? b.z : a.z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static uint4 select(uint4 a, uint4 b, bool4 c) => new uint4(c.x ? b.x : a.x, c.y ? b.y : a.y, c.z ? b.z : a.z, c.w ? b.w : a.w);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool any(bool2 x) => x.x || x.y;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool any(bool3 x) => x.x || x.y || x.z;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool any(bool4 x) => x.x || x.y || x.z || x.w;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool all(bool2 x) => x.x && x.y;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool all(bool3 x) => x.x && x.y && x.z;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool all(bool4 x) => x.x && x.y && x.z && x.w;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float sqrt(float x) => MathF.Sqrt(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float rsqrt(float x) => 1f / MathF.Sqrt(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float rcp(float x) => 1f / x;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float sin(float x) => MathF.Sin(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float cos(float x) => MathF.Cos(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void sincos(float x, out float s, out float c) { s = MathF.Sin(x); c = MathF.Cos(x); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float tan(float x) => MathF.Tan(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float atan2(float y, float x) => MathF.Atan2(y, x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float acos(float x) => MathF.Acos(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float asin(float x) => MathF.Asin(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float pow(float x, float y) => MathF.Pow(x, y);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float exp(float x) => MathF.Exp(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float log(float x) => MathF.Log(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float floor(float x) => MathF.Floor(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ceil(float x) => MathF.Ceiling(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float round(float x) => MathF.Round(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float trunc(float x) => MathF.Truncate(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float frac(float x) => x - MathF.Floor(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float fmod(float x, float y) => x % y;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int countbits(uint x) => BitOperations.PopCount(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int countbits(int x) => BitOperations.PopCount((uint)x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int countbits(ulong x) => BitOperations.PopCount(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int tzcnt(uint x) => BitOperations.TrailingZeroCount(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int tzcnt(int x) => BitOperations.TrailingZeroCount((uint)x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int tzcnt(ulong x) => BitOperations.TrailingZeroCount(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int lzcnt(uint x) => BitOperations.LeadingZeroCount(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int lzcnt(ulong x) => BitOperations.LeadingZeroCount(x);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float dot(float2 a, float2 b) => a.x * b.x + a.y * b.y;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float dot(float3 a, float3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float dot(float4 a, float4 b) => a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float lengthsq(float2 x) => dot(x, x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float lengthsq(float3 x) => dot(x, x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float lengthsq(float4 x) => dot(x, x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float length(float2 x) => sqrt(dot(x, x));
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float length(float3 x) => sqrt(dot(x, x));
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float length(float4 x) => sqrt(dot(x, x));
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float distancesq(float2 a, float2 b) => lengthsq(b - a);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float distancesq(float3 a, float3 b) => lengthsq(b - a);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float distance(float2 a, float2 b) => length(b - a);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float distance(float3 a, float3 b) => length(b - a);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 cross(float3 x, float3 y)
            => new float3(x.y * y.z - x.z * y.y, x.z * y.x - x.x * y.z, x.x * y.y - x.y * y.x);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 normalize(float3 x) => x * rsqrt(dot(x, x));
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4 normalize(float4 x) => x * rsqrt(dot(x, x));
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static quaternion normalize(quaternion q) => new quaternion(normalize(q.value));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 normalizesafe(float3 x, float3 defaultValue = default)
        {
            float lenSq = dot(x, x);
            return lenSq > FLT_MIN_NORMAL ? x * rsqrt(lenSq) : defaultValue;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static quaternion normalizesafe(quaternion q, quaternion defaultValue = default)
        {
            float lenSq = dot(q.value, q.value);
            return lenSq > FLT_MIN_NORMAL ? new quaternion(q.value * rsqrt(lenSq)) : defaultValue;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static quaternion nlerp(quaternion q1, quaternion q2, float t)
        {
            float dt = dot(q1.value, q2.value);
            if (dt < 0f) q2.value = -q2.value;
            return normalize(new quaternion(lerp(q1.value, q2.value, t)));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static quaternion conjugate(quaternion q) => new quaternion(-q.value.x, -q.value.y, -q.value.z, q.value.w);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static quaternion inverse(quaternion q)
            => new quaternion(conjugate(q).value * (1f / dot(q.value, q.value)));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int ceilpow2(int x)
        {
            x -= 1;
            x |= x >> 1;
            x |= x >> 2;
            x |= x >> 4;
            x |= x >> 8;
            x |= x >> 16;
            return x + 1;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static uint ceilpow2(uint x)
        {
            x -= 1;
            x |= x >> 1;
            x |= x >> 2;
            x |= x >> 4;
            x |= x >> 8;
            x |= x >> 16;
            return x + 1;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static quaternion mul(quaternion a, quaternion b)
            => new quaternion(
                a.value.w * b.value.x + a.value.x * b.value.w + a.value.y * b.value.z - a.value.z * b.value.y,
                a.value.w * b.value.y - a.value.x * b.value.z + a.value.y * b.value.w + a.value.z * b.value.x,
                a.value.w * b.value.z + a.value.x * b.value.y - a.value.y * b.value.x + a.value.z * b.value.w,
                a.value.w * b.value.w - a.value.x * b.value.x - a.value.y * b.value.y - a.value.z * b.value.z);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 mul(quaternion q, float3 v)
        {
            float3 t = 2f * cross(q.value.xyz, v);
            return v + q.value.w * t + cross(q.value.xyz, t);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 rotate(quaternion q, float3 v) => mul(q, v);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 transform(float4x4 a, float3 b)
            => a.c0.xyz * b.x + a.c1.xyz * b.y + a.c2.xyz * b.z + a.c3.xyz;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3x3 mul(float3x3 a, float3x3 b)
            => new float3x3(mul(a, b.c0), mul(a, b.c1), mul(a, b.c2));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 rotate(float4x4 a, float3 b)
            => a.c0.xyz * b.x + a.c1.xyz * b.y + a.c2.xyz * b.z;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4 mul(float4x4 a, float4 b)
        {
            if (Sse.IsSupported)
            {
                Vector128<float> c0 = Unsafe.As<float4, Vector128<float>>(ref a.c0);
                Vector128<float> c1 = Unsafe.As<float4, Vector128<float>>(ref a.c1);
                Vector128<float> c2 = Unsafe.As<float4, Vector128<float>>(ref a.c2);
                Vector128<float> c3 = Unsafe.As<float4, Vector128<float>>(ref a.c3);
                Vector128<float> r = Sse.Add(
                    Sse.Add(Sse.Multiply(c0, Vector128.Create(b.x)), Sse.Multiply(c1, Vector128.Create(b.y))),
                    Sse.Add(Sse.Multiply(c2, Vector128.Create(b.z)), Sse.Multiply(c3, Vector128.Create(b.w))));
                return Unsafe.As<Vector128<float>, float4>(ref r);
            }
            return a.c0 * b.x + a.c1 * b.y + a.c2 * b.z + a.c3 * b.w;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4x4 mul(float4x4 a, float4x4 b)
            => new float4x4(mul(a, b.c0), mul(a, b.c1), mul(a, b.c2), mul(a, b.c3));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 mul(float3x3 a, float3 b)
            => a.c0 * b.x + a.c1 * b.y + a.c2 * b.z;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4x4 transpose(float4x4 m)
            => new float4x4(
                new float4(m.c0.x, m.c1.x, m.c2.x, m.c3.x),
                new float4(m.c0.y, m.c1.y, m.c2.y, m.c3.y),
                new float4(m.c0.z, m.c1.z, m.c2.z, m.c3.z),
                new float4(m.c0.w, m.c1.w, m.c2.w, m.c3.w));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3x3 orthonormalize(float3x3 i)
        {
            float3 u = i.c0;
            float3 v = i.c1 - i.c0 * dot(i.c1, i.c0);
            float lenU = length(u);
            float lenV = length(v);
            float3 c0 = lenU > 0f ? u / lenU : new float3(1f, 0f, 0f);
            float3 c1 = lenV > 0f ? v / lenV : new float3(0f, 1f, 0f);
            float3 c2 = cross(c0, c1);
            return new float3x3(c0, c1, c2);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4x4 fastinverse(float4x4 m)
        {
            float3 c0 = m.c0.xyz, c1 = m.c1.xyz, c2 = m.c2.xyz, pos = m.c3.xyz;
            float3 t0 = new float3(c0.x, c1.x, c2.x);
            float3 t1 = new float3(c0.y, c1.y, c2.y);
            float3 t2 = new float3(c0.z, c1.z, c2.z);
            float3 invPos = -(t0 * pos.x + t1 * pos.y + t2 * pos.z);
            return new float4x4(new float4(t0, 0f), new float4(t1, 0f), new float4(t2, 0f), new float4(invPos, 1f));
        }

        public static float4x4 inverse(float4x4 m)
        {
            float4 c0 = m.c0, c1 = m.c1, c2 = m.c2, c3 = m.c3;
            float a00 = c0.x, a01 = c1.x, a02 = c2.x, a03 = c3.x;
            float a10 = c0.y, a11 = c1.y, a12 = c2.y, a13 = c3.y;
            float a20 = c0.z, a21 = c1.z, a22 = c2.z, a23 = c3.z;
            float a30 = c0.w, a31 = c1.w, a32 = c2.w, a33 = c3.w;

            float s0 = a00 * a11 - a10 * a01;
            float s1 = a00 * a12 - a10 * a02;
            float s2 = a00 * a13 - a10 * a03;
            float s3 = a01 * a12 - a11 * a02;
            float s4 = a01 * a13 - a11 * a03;
            float s5 = a02 * a13 - a12 * a03;

            float t5 = a22 * a33 - a32 * a23;
            float t4 = a21 * a33 - a31 * a23;
            float t3 = a21 * a32 - a31 * a22;
            float t2 = a20 * a33 - a30 * a23;
            float t1 = a20 * a32 - a30 * a22;
            float t0 = a20 * a31 - a30 * a21;

            float det = s0 * t5 - s1 * t4 + s2 * t3 + s3 * t2 - s4 * t1 + s5 * t0;
            float invDet = 1f / det;

            return new float4x4(
                new float4(
                    (a11 * t5 - a12 * t4 + a13 * t3) * invDet,
                    (-a10 * t5 + a12 * t2 - a13 * t1) * invDet,
                    (a10 * t4 - a11 * t2 + a13 * t0) * invDet,
                    (-a10 * t3 + a11 * t1 - a12 * t0) * invDet),
                new float4(
                    (-a01 * t5 + a02 * t4 - a03 * t3) * invDet,
                    (a00 * t5 - a02 * t2 + a03 * t1) * invDet,
                    (-a00 * t4 + a01 * t2 - a03 * t0) * invDet,
                    (a00 * t3 - a01 * t1 + a02 * t0) * invDet),
                new float4(
                    (a31 * s5 - a32 * s4 + a33 * s3) * invDet,
                    (-a30 * s5 + a32 * s2 - a33 * s1) * invDet,
                    (a30 * s4 - a31 * s2 + a33 * s0) * invDet,
                    (-a30 * s3 + a31 * s1 - a32 * s0) * invDet),
                new float4(
                    (-a21 * s5 + a22 * s4 - a23 * s3) * invDet,
                    (a20 * s5 - a22 * s2 + a23 * s1) * invDet,
                    (-a20 * s4 + a21 * s2 - a23 * s0) * invDet,
                    (a20 * s3 - a21 * s1 + a22 * s0) * invDet));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static uint hash(uint2 v) => (v.x * 0x9E3779B9u) ^ (v.y * 0x85EBCA6Bu);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static uint hash(uint4 v) => unchecked(v.x * 0xB492BF15u + v.y * 0xD37220E3u + v.z * 0x7AA2C2BDu + v.w * 0xE16BC89Du + 0x7AA07CD3u);
    }
}
