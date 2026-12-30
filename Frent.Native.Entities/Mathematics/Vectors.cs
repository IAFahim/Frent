using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Unity.Mathematics
{
    [StructLayout(LayoutKind.Sequential)]
    public struct bool2 : IEquatable<bool2>
    {
        [MarshalAs(UnmanagedType.U1)] public bool x;
        [MarshalAs(UnmanagedType.U1)] public bool y;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool2(bool x, bool y) { this.x = x; this.y = y; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool2(bool v) { x = v; y = v; }

        public readonly bool Equals(bool2 o) => x == o.x && y == o.y;
        public override readonly bool Equals(object? o) => o is bool2 v && Equals(v);
        public override readonly int GetHashCode() => HashCode.Combine(x, y);
        public override readonly string ToString() => $"bool2({x}, {y})";
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct bool3 : IEquatable<bool3>
    {
        [MarshalAs(UnmanagedType.U1)] public bool x;
        [MarshalAs(UnmanagedType.U1)] public bool y;
        [MarshalAs(UnmanagedType.U1)] public bool z;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool3(bool x, bool y, bool z) { this.x = x; this.y = y; this.z = z; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool3(bool v) { x = v; y = v; z = v; }

        public readonly bool Equals(bool3 o) => x == o.x && y == o.y && z == o.z;
        public override readonly bool Equals(object? o) => o is bool3 v && Equals(v);
        public override readonly int GetHashCode() => HashCode.Combine(x, y, z);
        public override readonly string ToString() => $"bool3({x}, {y}, {z})";
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct bool4 : IEquatable<bool4>
    {
        [MarshalAs(UnmanagedType.U1)] public bool x;
        [MarshalAs(UnmanagedType.U1)] public bool y;
        [MarshalAs(UnmanagedType.U1)] public bool z;
        [MarshalAs(UnmanagedType.U1)] public bool w;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool4(bool x, bool y, bool z, bool w) { this.x = x; this.y = y; this.z = z; this.w = w; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool4(bool v) { x = v; y = v; z = v; w = v; }

        public bool this[int index]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            readonly get => index switch
            {
                0 => x, 1 => y, 2 => z, 3 => w,
                _ => throw new ArgumentException("Index must be between 0 and 3.", nameof(index))
            };
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            set
            {
                switch (index)
                {
                    case 0: x = value; break;
                    case 1: y = value; break;
                    case 2: z = value; break;
                    case 3: w = value; break;
                    default: throw new ArgumentException("Index must be between 0 and 3.", nameof(index));
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static implicit operator bool4(bool v) => new bool4(v);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool4 operator &(bool4 a, bool4 b) => new bool4(a.x & b.x, a.y & b.y, a.z & b.z, a.w & b.w);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool4 operator &(bool4 a, bool b) => a & new bool4(b);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool4 operator &(bool a, bool4 b) => new bool4(a) & b;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool4 operator |(bool4 a, bool4 b) => new bool4(a.x | b.x, a.y | b.y, a.z | b.z, a.w | b.w);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool4 operator |(bool4 a, bool b) => a | new bool4(b);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool4 operator |(bool a, bool4 b) => new bool4(a) | b;

        public readonly bool Equals(bool4 o) => x == o.x && y == o.y && z == o.z && w == o.w;
        public override readonly bool Equals(object? o) => o is bool4 v && Equals(v);
        public override readonly int GetHashCode() => HashCode.Combine(x, y, z, w);
        public override readonly string ToString() => $"bool4({x}, {y}, {z}, {w})";
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct int2 : IEquatable<int2>
    {
        public int x;
        public int y;

        public static readonly int2 zero = default;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int2(int x, int y) { this.x = x; this.y = y; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int2(int v) { x = v; y = v; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int2 operator +(int2 a, int2 b) => new int2(a.x + b.x, a.y + b.y);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int2 operator -(int2 a, int2 b) => new int2(a.x - b.x, a.y - b.y);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int2 operator *(int2 a, int2 b) => new int2(a.x * b.x, a.y * b.y);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int2 operator *(int2 a, int s) => new int2(a.x * s, a.y * s);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool2 operator ==(int2 a, int2 b) => new bool2(a.x == b.x, a.y == b.y);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool2 operator !=(int2 a, int2 b) => new bool2(a.x != b.x, a.y != b.y);

        public readonly bool Equals(int2 o) => x == o.x && y == o.y;
        public override readonly bool Equals(object? o) => o is int2 v && Equals(v);
        public override readonly int GetHashCode() => HashCode.Combine(x, y);
        public override readonly string ToString() => $"int2({x}, {y})";
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct int3 : IEquatable<int3>
    {
        public int x;
        public int y;
        public int z;

        public static readonly int3 zero = default;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int3(int x, int y, int z) { this.x = x; this.y = y; this.z = z; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int3(int v) { x = v; y = v; z = v; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int3 operator +(int3 a, int3 b) => new int3(a.x + b.x, a.y + b.y, a.z + b.z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int3 operator -(int3 a, int3 b) => new int3(a.x - b.x, a.y - b.y, a.z - b.z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int3 operator *(int3 a, int3 b) => new int3(a.x * b.x, a.y * b.y, a.z * b.z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool3 operator ==(int3 a, int3 b) => new bool3(a.x == b.x, a.y == b.y, a.z == b.z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool3 operator !=(int3 a, int3 b) => new bool3(a.x != b.x, a.y != b.y, a.z != b.z);

        public readonly bool Equals(int3 o) => x == o.x && y == o.y && z == o.z;
        public override readonly bool Equals(object? o) => o is int3 v && Equals(v);
        public override readonly int GetHashCode() => HashCode.Combine(x, y, z);
        public override readonly string ToString() => $"int3({x}, {y}, {z})";
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct int4 : IEquatable<int4>
    {
        public int x;
        public int y;
        public int z;
        public int w;

        public static readonly int4 zero = default;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int4(int x, int y, int z, int w) { this.x = x; this.y = y; this.z = z; this.w = w; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int4(int v) { x = v; y = v; z = v; w = v; }

        public readonly bool Equals(int4 o) => x == o.x && y == o.y && z == o.z && w == o.w;
        public override readonly bool Equals(object? o) => o is int4 v && Equals(v);
        public override readonly int GetHashCode() => HashCode.Combine(x, y, z, w);
        public override readonly string ToString() => $"int4({x}, {y}, {z}, {w})";
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct uint2 : IEquatable<uint2>
    {
        public uint x;
        public uint y;

        public static readonly uint2 zero = default;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public uint2(uint x, uint y) { this.x = x; this.y = y; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public uint2(uint v) { x = v; y = v; }

        public readonly bool Equals(uint2 o) => x == o.x && y == o.y;
        public override readonly bool Equals(object? o) => o is uint2 v && Equals(v);
        public override readonly int GetHashCode() => HashCode.Combine(x, y);
        public override readonly string ToString() => $"uint2({x}, {y})";
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct uint3 : IEquatable<uint3>
    {
        public uint x;
        public uint y;
        public uint z;

        public static readonly uint3 zero = default;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public uint3(uint x, uint y, uint z) { this.x = x; this.y = y; this.z = z; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public uint3(uint v) { x = v; y = v; z = v; }

        public readonly bool Equals(uint3 o) => x == o.x && y == o.y && z == o.z;
        public override readonly bool Equals(object? o) => o is uint3 v && Equals(v);
        public override readonly int GetHashCode() => HashCode.Combine(x, y, z);
        public override readonly string ToString() => $"uint3({x}, {y}, {z})";
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct uint4 : IEquatable<uint4>
    {
        public uint x;
        public uint y;
        public uint z;
        public uint w;

        public static readonly uint4 zero = default;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public uint4(uint x, uint y, uint z, uint w) { this.x = x; this.y = y; this.z = z; this.w = w; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public uint4(uint v) { x = v; y = v; z = v; w = v; }

        public uint this[int index]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            readonly get => index switch
            {
                0 => x, 1 => y, 2 => z, 3 => w,
                _ => throw new ArgumentException("Index must be between 0 and 3.", nameof(index))
            };
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            set
            {
                switch (index)
                {
                    case 0: x = value; break;
                    case 1: y = value; break;
                    case 2: z = value; break;
                    case 3: w = value; break;
                    default: throw new ArgumentException("Index must be between 0 and 3.", nameof(index));
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static implicit operator uint4(uint v) => new uint4(v);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool4 operator ==(uint4 a, uint4 b) => new bool4(a.x == b.x, a.y == b.y, a.z == b.z, a.w == b.w);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool4 operator ==(uint4 a, uint b) => a == new uint4(b);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool4 operator ==(uint a, uint4 b) => new uint4(a) == b;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool4 operator !=(uint4 a, uint4 b) => new bool4(a.x != b.x, a.y != b.y, a.z != b.z, a.w != b.w);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool4 operator !=(uint4 a, uint b) => a != new uint4(b);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool4 operator !=(uint a, uint4 b) => new uint4(a) != b;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static uint4 operator ^(uint4 a, uint4 b) => new uint4(a.x ^ b.x, a.y ^ b.y, a.z ^ b.z, a.w ^ b.w);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static uint4 operator ^(uint4 a, uint b) => a ^ new uint4(b);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static uint4 operator ^(uint a, uint4 b) => new uint4(a) ^ b;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static uint4 operator *(uint4 a, uint4 b) => unchecked(new uint4(a.x * b.x, a.y * b.y, a.z * b.z, a.w * b.w));
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static uint4 operator *(uint4 a, uint b) => a * new uint4(b);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static uint4 operator *(uint a, uint4 b) => new uint4(a) * b;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static uint4 operator >>(uint4 a, int n) => new uint4(a.x >> n, a.y >> n, a.z >> n, a.w >> n);

        public readonly bool Equals(uint4 o) => x == o.x && y == o.y && z == o.z && w == o.w;
        public override readonly bool Equals(object? o) => o is uint4 v && Equals(v);
        public override readonly int GetHashCode() => HashCode.Combine(x, y, z, w);
        public override readonly string ToString() => $"uint4({x}, {y}, {z}, {w})";
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct float2 : IEquatable<float2>
    {
        public float x;
        public float y;

        public static readonly float2 zero = default;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float2(float x, float y) { this.x = x; this.y = y; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float2(float v) { x = v; y = v; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float2 operator +(float2 a, float2 b) => new float2(a.x + b.x, a.y + b.y);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float2 operator -(float2 a, float2 b) => new float2(a.x - b.x, a.y - b.y);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float2 operator *(float2 a, float2 b) => new float2(a.x * b.x, a.y * b.y);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float2 operator /(float2 a, float2 b) => new float2(a.x / b.x, a.y / b.y);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float2 operator *(float2 a, float s) => new float2(a.x * s, a.y * s);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float2 operator *(float s, float2 a) => new float2(s * a.x, s * a.y);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float2 operator /(float2 a, float s) => new float2(a.x / s, a.y / s);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float2 operator -(float2 a) => new float2(-a.x, -a.y);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool2 operator ==(float2 a, float2 b) => new bool2(a.x == b.x, a.y == b.y);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool2 operator !=(float2 a, float2 b) => new bool2(a.x != b.x, a.y != b.y);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static implicit operator float2(float v) => new float2(v);

        public readonly bool Equals(float2 o) => x == o.x && y == o.y;
        public override readonly bool Equals(object? o) => o is float2 v && Equals(v);
        public override readonly int GetHashCode() => HashCode.Combine(x, y);
        public override readonly string ToString() => string.Format(CultureInfo.InvariantCulture, "float2({0}f, {1}f)", x, y);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct float3 : IEquatable<float3>
    {
        public float x;
        public float y;
        public float z;

        public static readonly float3 zero = default;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float3(float v) { x = v; y = v; z = v; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float3(float2 xy, float z) { x = xy.x; y = xy.y; this.z = z; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float3(half3 v) { x = v.x; y = v.y; z = v.z; }

        public float2 xy
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            readonly get => new float2(x, y);
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            set { x = value.x; y = value.y; }
        }

        public float2 xz
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            readonly get => new float2(x, z);
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            set { x = value.x; z = value.y; }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 operator +(float3 a, float3 b) => new float3(a.x + b.x, a.y + b.y, a.z + b.z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 operator -(float3 a, float3 b) => new float3(a.x - b.x, a.y - b.y, a.z - b.z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 operator *(float3 a, float3 b) => new float3(a.x * b.x, a.y * b.y, a.z * b.z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 operator /(float3 a, float3 b) => new float3(a.x / b.x, a.y / b.y, a.z / b.z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 operator *(float3 a, float s) => new float3(a.x * s, a.y * s, a.z * s);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 operator *(float s, float3 a) => new float3(s * a.x, s * a.y, s * a.z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 operator /(float3 a, float s) => new float3(a.x / s, a.y / s, a.z / s);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 operator -(float3 a) => new float3(-a.x, -a.y, -a.z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool3 operator ==(float3 a, float3 b) => new bool3(a.x == b.x, a.y == b.y, a.z == b.z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool3 operator !=(float3 a, float3 b) => new bool3(a.x != b.x, a.y != b.y, a.z != b.z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool3 operator >(float3 a, float3 b) => new bool3(a.x > b.x, a.y > b.y, a.z > b.z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool3 operator <(float3 a, float3 b) => new bool3(a.x < b.x, a.y < b.y, a.z < b.z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static implicit operator float3(float v) => new float3(v);

        public readonly bool Equals(float3 o) => x == o.x && y == o.y && z == o.z;
        public override readonly bool Equals(object? o) => o is float3 v && Equals(v);
        public override readonly int GetHashCode() => HashCode.Combine(x, y, z);
        public override readonly string ToString() => string.Format(CultureInfo.InvariantCulture, "float3({0}f, {1}f, {2}f)", x, y, z);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct float4 : IEquatable<float4>
    {
        public float x;
        public float y;
        public float z;
        public float w;

        public static readonly float4 zero = default;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float4(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float4(float3 xyz, float w) { x = xyz.x; y = xyz.y; z = xyz.z; this.w = w; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float4(float v) { x = v; y = v; z = v; w = v; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float4(half4 v) { x = v.x; y = v.y; z = v.z; w = v.w; }

        public float3 xyz
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            readonly get => new float3(x, y, z);
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            set { x = value.x; y = value.y; z = value.z; }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4 operator +(float4 a, float4 b) => new float4(a.x + b.x, a.y + b.y, a.z + b.z, a.w + b.w);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4 operator -(float4 a, float4 b) => new float4(a.x - b.x, a.y - b.y, a.z - b.z, a.w - b.w);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4 operator *(float4 a, float4 b) => new float4(a.x * b.x, a.y * b.y, a.z * b.z, a.w * b.w);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4 operator /(float4 a, float4 b) => new float4(a.x / b.x, a.y / b.y, a.z / b.z, a.w / b.w);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4 operator *(float4 a, float s) => new float4(a.x * s, a.y * s, a.z * s, a.w * s);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4 operator *(float s, float4 a) => new float4(s * a.x, s * a.y, s * a.z, s * a.w);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4 operator /(float4 a, float s) => new float4(a.x / s, a.y / s, a.z / s, a.w / s);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4 operator -(float4 a) => new float4(-a.x, -a.y, -a.z, -a.w);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool4 operator ==(float4 a, float4 b) => new bool4(a.x == b.x, a.y == b.y, a.z == b.z, a.w == b.w);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool4 operator !=(float4 a, float4 b) => new bool4(a.x != b.x, a.y != b.y, a.z != b.z, a.w != b.w);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static implicit operator float4(float v) => new float4(v);

        public readonly bool Equals(float4 o) => x == o.x && y == o.y && z == o.z && w == o.w;
        public override readonly bool Equals(object? o) => o is float4 v && Equals(v);
        public override readonly int GetHashCode() => HashCode.Combine(x, y, z, w);
        public override readonly string ToString() => string.Format(CultureInfo.InvariantCulture, "float4({0}f, {1}f, {2}f, {3}f)", x, y, z, w);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct double2 : IEquatable<double2>
    {
        public double x;
        public double y;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public double2(double x, double y) { this.x = x; this.y = y; }
        public readonly bool Equals(double2 o) => x == o.x && y == o.y;
        public override readonly bool Equals(object? o) => o is double2 v && Equals(v);
        public override readonly int GetHashCode() => HashCode.Combine(x, y);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct double3 : IEquatable<double3>
    {
        public double x;
        public double y;
        public double z;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public double3(double x, double y, double z) { this.x = x; this.y = y; this.z = z; }
        public readonly bool Equals(double3 o) => x == o.x && y == o.y && z == o.z;
        public override readonly bool Equals(object? o) => o is double3 v && Equals(v);
        public override readonly int GetHashCode() => HashCode.Combine(x, y, z);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct double4 : IEquatable<double4>
    {
        public double x;
        public double y;
        public double z;
        public double w;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public double4(double x, double y, double z, double w) { this.x = x; this.y = y; this.z = z; this.w = w; }
        public readonly bool Equals(double4 o) => x == o.x && y == o.y && z == o.z && w == o.w;
        public override readonly bool Equals(object? o) => o is double4 v && Equals(v);
        public override readonly int GetHashCode() => HashCode.Combine(x, y, z, w);
    }
}
