// Minimal blittable math for the transform system. The type names, field names, field order and sizes follow the public
// API of Unity.Mathematics (float3, float4, quaternion, float3x3, float4x4: column-major, columns c0..c3, quaternion holds
// one float4 `value` as x, y, z, w), so Unity code can reinterpret them with UnsafeUtility.As / pointer casts. Everything
// here is plain float arithmetic on structs: no System.Numerics, no managed state, Burst-compatible. The lower-case names
// mirror Unity.Mathematics on purpose; do not import Frent.Native.Mathematics and Unity.Mathematics in the same file
// (use an alias instead).
#pragma warning disable CS8981 // lower-case type names, as in Unity.Mathematics

using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

#if FRENT_ENTITIES
namespace Unity.Mathematics
#else
namespace Frent.Native.Mathematics
#endif
{
    /// <summary>A 3-component float vector (12 bytes; same layout as <c>Unity.Mathematics.float3</c>).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct float3 : IEquatable<float3>
    {
        /// <summary>X component.</summary>
        public float x;
        /// <summary>Y component.</summary>
        public float y;
        /// <summary>Z component.</summary>
        public float z;

        /// <summary>Creates a vector.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }

        /// <summary>Creates a vector with all components set to <paramref name="v"/>.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float3(float v) { x = v; y = v; z = v; }

        /// <summary>(0, 0, 0).</summary>
        public static float3 zero => default;

        /// <summary>Component-wise sum.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 operator +(float3 a, float3 b) => new float3(a.x + b.x, a.y + b.y, a.z + b.z);
        /// <summary>Component-wise difference.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 operator -(float3 a, float3 b) => new float3(a.x - b.x, a.y - b.y, a.z - b.z);
        /// <summary>Component-wise product.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 operator *(float3 a, float3 b) => new float3(a.x * b.x, a.y * b.y, a.z * b.z);
        /// <summary>Component-wise quotient.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 operator /(float3 a, float3 b) => new float3(a.x / b.x, a.y / b.y, a.z / b.z);
        /// <summary>Scales a vector.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 operator *(float3 a, float s) => new float3(a.x * s, a.y * s, a.z * s);
        /// <summary>Scales a vector.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 operator *(float s, float3 a) => new float3(a.x * s, a.y * s, a.z * s);
        /// <summary>Divides every component by a scalar.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 operator /(float3 a, float s) => new float3(a.x / s, a.y / s, a.z / s);
        /// <summary>Negation.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 operator -(float3 a) => new float3(-a.x, -a.y, -a.z);

        /// <inheritdoc/>
        public readonly bool Equals(float3 other) => x == other.x && y == other.y && z == other.z;
        /// <inheritdoc/>
        public override readonly bool Equals(object? obj) => obj is float3 o && Equals(o);
        /// <inheritdoc/>
        public override readonly int GetHashCode() => HashCode.Combine(x, y, z);
        /// <inheritdoc/>
        public override readonly string ToString() => string.Format(CultureInfo.InvariantCulture, "float3({0}f, {1}f, {2}f)", x, y, z);
    }

    /// <summary>A 4-component float vector (16 bytes; same layout as <c>Unity.Mathematics.float4</c>).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct float4 : IEquatable<float4>
    {
        /// <summary>X component.</summary>
        public float x;
        /// <summary>Y component.</summary>
        public float y;
        /// <summary>Z component.</summary>
        public float z;
        /// <summary>W component.</summary>
        public float w;

        /// <summary>Creates a vector.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float4(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }

        /// <summary>Creates a vector from a float3 and a w component.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float4(float3 xyz, float w) { x = xyz.x; y = xyz.y; z = xyz.z; this.w = w; }

        /// <summary>The x, y and z components.</summary>
        public float3 xyz
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            readonly get => new float3(x, y, z);
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            set { x = value.x; y = value.y; z = value.z; }
        }

        /// <summary>Component-wise sum.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4 operator +(float4 a, float4 b) => new float4(a.x + b.x, a.y + b.y, a.z + b.z, a.w + b.w);
        /// <summary>Component-wise difference.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4 operator -(float4 a, float4 b) => new float4(a.x - b.x, a.y - b.y, a.z - b.z, a.w - b.w);
        /// <summary>Component-wise product.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4 operator *(float4 a, float4 b) => new float4(a.x * b.x, a.y * b.y, a.z * b.z, a.w * b.w);
        /// <summary>Scales a vector.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4 operator *(float4 a, float s) => new float4(a.x * s, a.y * s, a.z * s, a.w * s);
        /// <summary>Scales a vector.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4 operator *(float s, float4 a) => new float4(a.x * s, a.y * s, a.z * s, a.w * s);
        /// <summary>Negation.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4 operator -(float4 a) => new float4(-a.x, -a.y, -a.z, -a.w);

        /// <inheritdoc/>
        public readonly bool Equals(float4 other) => x == other.x && y == other.y && z == other.z && w == other.w;
        /// <inheritdoc/>
        public override readonly bool Equals(object? obj) => obj is float4 o && Equals(o);
        /// <inheritdoc/>
        public override readonly int GetHashCode() => HashCode.Combine(x, y, z, w);
        /// <inheritdoc/>
        public override readonly string ToString() => string.Format(CultureInfo.InvariantCulture, "float4({0}f, {1}f, {2}f, {3}f)", x, y, z, w);
    }

    /// <summary>
    /// A rotation quaternion (16 bytes; same layout as <c>Unity.Mathematics.quaternion</c>: one float4 <see cref="value"/>
    /// holding x, y, z, w with w the scalar part). Rotations compose as in Unity: <c>math.mul(a, b)</c> applies b, then a.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct quaternion : IEquatable<quaternion>
    {
        /// <summary>The components (x, y, z vector part; w scalar part).</summary>
        public float4 value;

        /// <summary>Creates a quaternion from its components (not normalized).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public quaternion(float x, float y, float z, float w) { value = new float4(x, y, z, w); }

        /// <summary>Creates a quaternion from a float4 (not normalized).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public quaternion(float4 value) { this.value = value; }

        /// <summary>The rotation of an orthonormal 3x3 matrix (columns are the rotated x, y and z axes).</summary>
        public quaternion(float3x3 m)
        {
            float3 u = m.c0, v = m.c1, w = m.c2;
            float trace = u.x + v.y + w.z;
            if (trace > 0f)
            {
                float s = (float)Math.Sqrt(trace + 1f) * 2f;
                value = new float4((v.z - w.y) / s, (w.x - u.z) / s, (u.y - v.x) / s, 0.25f * s);
            }
            else if (u.x > v.y && u.x > w.z)
            {
                float s = (float)Math.Sqrt(1f + u.x - v.y - w.z) * 2f;
                value = new float4(0.25f * s, (v.x + u.y) / s, (w.x + u.z) / s, (v.z - w.y) / s);
            }
            else if (v.y > w.z)
            {
                float s = (float)Math.Sqrt(1f + v.y - u.x - w.z) * 2f;
                value = new float4((v.x + u.y) / s, 0.25f * s, (w.y + v.z) / s, (w.x - u.z) / s);
            }
            else
            {
                float s = (float)Math.Sqrt(1f + w.z - u.x - v.y) * 2f;
                value = new float4((w.x + u.z) / s, (w.y + v.z) / s, 0.25f * s, (u.y - v.x) / s);
            }
            value = math.normalize(value);
        }

        /// <summary>The identity rotation (0, 0, 0, 1).</summary>
        public static quaternion identity => new quaternion(0f, 0f, 0f, 1f);

        /// <summary>A rotation of <paramref name="angle"/> radians around the unit vector <paramref name="axis"/>.</summary>
        public static quaternion AxisAngle(float3 axis, float angle)
        {
            float h = 0.5f * angle;
            float s = (float)Math.Sin(h), c = (float)Math.Cos(h);
            return new quaternion(axis.x * s, axis.y * s, axis.z * s, c);
        }

        /// <summary>A rotation of <paramref name="angle"/> radians around the x axis.</summary>
        public static quaternion RotateX(float angle) => AxisAngle(new float3(1f, 0f, 0f), angle);
        /// <summary>A rotation of <paramref name="angle"/> radians around the y axis.</summary>
        public static quaternion RotateY(float angle) => AxisAngle(new float3(0f, 1f, 0f), angle);
        /// <summary>A rotation of <paramref name="angle"/> radians around the z axis.</summary>
        public static quaternion RotateZ(float angle) => AxisAngle(new float3(0f, 0f, 1f), angle);

        /// <summary>Euler angles in radians applied in x, y, z order (rotate around x first, z last), as Unity's <c>EulerXYZ</c>.</summary>
        public static quaternion EulerXYZ(float3 xyz) => math.mul(RotateZ(xyz.z), math.mul(RotateY(xyz.y), RotateX(xyz.x)));

        /// <summary>Euler angles in radians applied in z, x, y order (Unity's default <c>Euler</c> order, as for GameObjects).</summary>
        public static quaternion EulerZXY(float3 xyz) => math.mul(RotateY(xyz.y), math.mul(RotateX(xyz.x), RotateZ(xyz.z)));

        /// <inheritdoc/>
        public readonly bool Equals(quaternion other) => value.Equals(other.value);
        /// <inheritdoc/>
        public override readonly bool Equals(object? obj) => obj is quaternion o && Equals(o);
        /// <inheritdoc/>
        public override readonly int GetHashCode() => value.GetHashCode();
        /// <inheritdoc/>
        public override readonly string ToString() => string.Format(CultureInfo.InvariantCulture, "quaternion({0}f, {1}f, {2}f, {3}f)", value.x, value.y, value.z, value.w);
    }

    /// <summary>A column-major 3x3 float matrix (36 bytes; same layout as <c>Unity.Mathematics.float3x3</c>).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct float3x3 : IEquatable<float3x3>
    {
        /// <summary>Column 0.</summary>
        public float3 c0;
        /// <summary>Column 1.</summary>
        public float3 c1;
        /// <summary>Column 2.</summary>
        public float3 c2;

        /// <summary>Creates a matrix from its columns.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float3x3(float3 c0, float3 c1, float3 c2) { this.c0 = c0; this.c1 = c1; this.c2 = c2; }

        /// <summary>The rotation matrix of a unit quaternion.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float3x3(quaternion q)
        {
            float x = q.value.x, y = q.value.y, z = q.value.z, w = q.value.w;
            float x2 = x + x, y2 = y + y, z2 = z + z;
            float xx = x * x2, yy = y * y2, zz = z * z2;
            float xy = x * y2, xz = x * z2, yz = y * z2;
            float wx = w * x2, wy = w * y2, wz = w * z2;
            c0 = new float3(1f - (yy + zz), xy + wz, xz - wy);
            c1 = new float3(xy - wz, 1f - (xx + zz), yz + wx);
            c2 = new float3(xz + wy, yz - wx, 1f - (xx + yy));
        }

        /// <summary>The identity matrix.</summary>
        public static float3x3 identity => new float3x3(new float3(1f, 0f, 0f), new float3(0f, 1f, 0f), new float3(0f, 0f, 1f));

        /// <inheritdoc/>
        public readonly bool Equals(float3x3 o) => c0.Equals(o.c0) && c1.Equals(o.c1) && c2.Equals(o.c2);
        /// <inheritdoc/>
        public override readonly bool Equals(object? obj) => obj is float3x3 o && Equals(o);
        /// <inheritdoc/>
        public override readonly int GetHashCode() => HashCode.Combine(c0, c1, c2);
    }

    /// <summary>
    /// A column-major 4x4 float matrix (64 bytes; same layout as <c>Unity.Mathematics.float4x4</c>). Points are column
    /// vectors: <c>math.mul(m, new float4(p, 1))</c>; the translation is in <see cref="c3"/>. <c>math.mul(a, b)</c> applies b
    /// first. Unlike Unity there is no <c>*</c> operator on matrices (Unity's is component-wise); use <see cref="math.mul(float4x4, float4x4)"/>.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct float4x4 : IEquatable<float4x4>
    {
        /// <summary>Column 0.</summary>
        public float4 c0;
        /// <summary>Column 1.</summary>
        public float4 c1;
        /// <summary>Column 2.</summary>
        public float4 c2;
        /// <summary>Column 3 (translation in xyz for an affine transform).</summary>
        public float4 c3;

        /// <summary>Creates a matrix from its columns.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float4x4(float4 c0, float4 c1, float4 c2, float4 c3) { this.c0 = c0; this.c1 = c1; this.c2 = c2; this.c3 = c3; }

        /// <summary>Creates a matrix from 16 values given row by row (mXY = row X, column Y), as Unity's constructor.</summary>
        public float4x4(float m00, float m01, float m02, float m03,
                        float m10, float m11, float m12, float m13,
                        float m20, float m21, float m22, float m23,
                        float m30, float m31, float m32, float m33)
        {
            c0 = new float4(m00, m10, m20, m30);
            c1 = new float4(m01, m11, m21, m31);
            c2 = new float4(m02, m12, m22, m32);
            c3 = new float4(m03, m13, m23, m33);
        }

        /// <summary>An affine transform with a 3x3 rotation/scale part and a translation.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float4x4(float3x3 rotation, float3 translation)
        {
            c0 = new float4(rotation.c0, 0f);
            c1 = new float4(rotation.c1, 0f);
            c2 = new float4(rotation.c2, 0f);
            c3 = new float4(translation, 1f);
        }

        /// <summary>A rigid transform: rotation then translation.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float4x4(quaternion rotation, float3 translation) : this(new float3x3(rotation), translation) { }

        /// <summary>The identity matrix.</summary>
        public static float4x4 identity => new float4x4(new float4(1f, 0f, 0f, 0f), new float4(0f, 1f, 0f, 0f),
            new float4(0f, 0f, 1f, 0f), new float4(0f, 0f, 0f, 1f));

        /// <summary>A translation matrix.</summary>
        public static float4x4 Translate(float3 t)
            => new float4x4(new float4(1f, 0f, 0f, 0f), new float4(0f, 1f, 0f, 0f), new float4(0f, 0f, 1f, 0f), new float4(t, 1f));

        /// <summary>A uniform scale matrix.</summary>
        public static float4x4 Scale(float s) => Scale(new float3(s));

        /// <summary>A (possibly non-uniform) scale matrix.</summary>
        public static float4x4 Scale(float3 s)
            => new float4x4(new float4(s.x, 0f, 0f, 0f), new float4(0f, s.y, 0f, 0f), new float4(0f, 0f, s.z, 0f), new float4(0f, 0f, 0f, 1f));

        /// <summary>Translation * rotation * scale: scales, then rotates, then translates (non-uniform scale allowed).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4x4 TRS(float3 translation, quaternion rotation, float3 scale)
        {
            var r = new float3x3(rotation);
            return new float4x4(new float4(r.c0 * scale.x, 0f), new float4(r.c1 * scale.y, 0f), new float4(r.c2 * scale.z, 0f),
                new float4(translation, 1f));
        }

        /// <summary>Translation * rotation * uniform scale.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4x4 TRS(float3 translation, quaternion rotation, float scale)
        {
            var r = new float3x3(rotation);
            return new float4x4(new float4(r.c0 * scale, 0f), new float4(r.c1 * scale, 0f), new float4(r.c2 * scale, 0f),
                new float4(translation, 1f));
        }

        /// <inheritdoc/>
        public readonly bool Equals(float4x4 o) => c0.Equals(o.c0) && c1.Equals(o.c1) && c2.Equals(o.c2) && c3.Equals(o.c3);
        /// <inheritdoc/>
        public override readonly bool Equals(object? obj) => obj is float4x4 o && Equals(o);
        /// <inheritdoc/>
        public override readonly int GetHashCode() => HashCode.Combine(c0, c1, c2, c3);
        /// <inheritdoc/>
        public override readonly string ToString() => $"float4x4({c0}, {c1}, {c2}, {c3})";
    }

    /// <summary>
    /// Static math functions over the types above, named as in <c>Unity.Mathematics.math</c>. Pure float arithmetic
    /// (System.Math for square roots and trigonometry), Burst-compatible.
    /// </summary>
    public static class math
    {
        /// <summary>Dot product.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float dot(float3 a, float3 b) => a.x * b.x + a.y * b.y + a.z * b.z;

        /// <summary>Dot product.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float dot(float4 a, float4 b) => a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w;

        /// <summary>Dot product of two quaternions (as 4-vectors).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float dot(quaternion a, quaternion b) => dot(a.value, b.value);

        /// <summary>Cross product.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 cross(float3 a, float3 b) => new float3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);

        /// <summary>Squared length.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float lengthsq(float3 v) => dot(v, v);

        /// <summary>Length.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float length(float3 v) => (float)Math.Sqrt(dot(v, v));

        /// <summary>Distance between two points.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float distance(float3 a, float3 b) => length(a - b);

        /// <summary>Unit vector (undefined for a zero vector).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 normalize(float3 v) => v * (1f / length(v));

        /// <summary>Unit vector, or <paramref name="fallback"/> when the vector is (near) zero.</summary>
        public static float3 normalizesafe(float3 v, float3 fallback = default)
        {
            float l2 = dot(v, v);
            return l2 > 1e-35f ? v * (1f / (float)Math.Sqrt(l2)) : fallback;
        }

        /// <summary>Unit 4-vector (undefined for a zero vector).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4 normalize(float4 v) => v * (1f / (float)Math.Sqrt(dot(v, v)));

        /// <summary>Unit quaternion.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static quaternion normalize(quaternion q) => new quaternion(normalize(q.value));

        /// <summary>Unit quaternion, or identity when the quaternion is (near) zero.</summary>
        public static quaternion normalizesafe(quaternion q)
        {
            float l2 = dot(q.value, q.value);
            return l2 > 1e-35f ? new quaternion(q.value * (1f / (float)Math.Sqrt(l2))) : quaternion.identity;
        }

        /// <summary>Component-wise absolute value.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 abs(float3 v) => new float3(Math.Abs(v.x), Math.Abs(v.y), Math.Abs(v.z));

        /// <summary>Component-wise minimum.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 min(float3 a, float3 b) => new float3(Math.Min(a.x, b.x), Math.Min(a.y, b.y), Math.Min(a.z, b.z));

        /// <summary>Component-wise maximum.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 max(float3 a, float3 b) => new float3(Math.Max(a.x, b.x), Math.Max(a.y, b.y), Math.Max(a.z, b.z));

        /// <summary>Largest component.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float cmax(float3 v) => Math.Max(v.x, Math.Max(v.y, v.z));

        /// <summary>Linear interpolation.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 lerp(float3 a, float3 b, float t) => a + (b - a) * t;

        /// <summary>Square root.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float sqrt(float x) => (float)Math.Sqrt(x);

        /// <summary>Conjugate of a quaternion (the inverse of a unit quaternion).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static quaternion conjugate(quaternion q) => new quaternion(-q.value.x, -q.value.y, -q.value.z, q.value.w);

        /// <summary>Inverse of a quaternion (any length).</summary>
        public static quaternion inverse(quaternion q)
        {
            float l2 = dot(q.value, q.value);
            return new quaternion(conjugate(q).value * (1f / l2));
        }

        /// <summary>Quaternion product: the rotation that applies <paramref name="b"/>, then <paramref name="a"/>.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static quaternion mul(quaternion a, quaternion b)
        {
            float4 p = a.value, q = b.value;
            return new quaternion(
                p.w * q.x + p.x * q.w + p.y * q.z - p.z * q.y,
                p.w * q.y - p.x * q.z + p.y * q.w + p.z * q.x,
                p.w * q.z + p.x * q.y - p.y * q.x + p.z * q.w,
                p.w * q.w - p.x * q.x - p.y * q.y - p.z * q.z);
        }

        /// <summary>Rotates a vector by a unit quaternion.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 rotate(quaternion q, float3 v)
        {
            float3 u = new float3(q.value.x, q.value.y, q.value.z);
            float3 t = cross(u, v) * 2f;
            return v + t * q.value.w + cross(u, t);
        }

        /// <summary>Rotates a vector by a unit quaternion (same as <see cref="rotate(quaternion, float3)"/>).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 mul(quaternion q, float3 v) => rotate(q, v);

        /// <summary>Matrix times column vector.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4 mul(float4x4 m, float4 v) => m.c0 * v.x + m.c1 * v.y + m.c2 * v.z + m.c3 * v.w;

        /// <summary>Matrix times column vector.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 mul(float3x3 m, float3 v) => m.c0 * v.x + m.c1 * v.y + m.c2 * v.z;

        /// <summary>Matrix product: the transform that applies <paramref name="b"/>, then <paramref name="a"/>.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4x4 mul(float4x4 a, float4x4 b)
            => new float4x4(mul(a, b.c0), mul(a, b.c1), mul(a, b.c2), mul(a, b.c3));

        /// <summary>Matrix product.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3x3 mul(float3x3 a, float3x3 b) => new float3x3(mul(a, b.c0), mul(a, b.c1), mul(a, b.c2));

        /// <summary>Transforms a point by an affine matrix (w = 1; the bottom row is ignored).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 transform(float4x4 m, float3 p) => (m.c0 * p.x + m.c1 * p.y + m.c2 * p.z + m.c3).xyz;

        /// <summary>Transforms a direction by the upper 3x3 part of a matrix (w = 0).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3 rotate(float4x4 m, float3 d) => (m.c0 * d.x + m.c1 * d.y + m.c2 * d.z).xyz;

        /// <summary>Transpose.</summary>
        public static float4x4 transpose(float4x4 m)
            => new float4x4(new float4(m.c0.x, m.c1.x, m.c2.x, m.c3.x), new float4(m.c0.y, m.c1.y, m.c2.y, m.c3.y),
                new float4(m.c0.z, m.c1.z, m.c2.z, m.c3.z), new float4(m.c0.w, m.c1.w, m.c2.w, m.c3.w));

        /// <summary>Transpose.</summary>
        public static float3x3 transpose(float3x3 m)
            => new float3x3(new float3(m.c0.x, m.c1.x, m.c2.x), new float3(m.c0.y, m.c1.y, m.c2.y), new float3(m.c0.z, m.c1.z, m.c2.z));

        /// <summary>
        /// Inverse of an affine matrix whose 3x3 part is a rotation times a uniform scale (what <see cref="float4x4.TRS(float3, quaternion, float)"/>
        /// builds): the transposed 3x3 part divided by the squared scale, and the matching translation. Exact for such
        /// matrices and much cheaper than <see cref="inverse(float4x4)"/>; wrong for non-uniform scale, shear or projection.
        /// </summary>
        public static float4x4 inverseuniformscale(float4x4 m)
        {
            float s2 = lengthsq(m.c0.xyz);
            float k = 1f / s2;
            var c0 = new float3(m.c0.x, m.c1.x, m.c2.x) * k;
            var c1 = new float3(m.c0.y, m.c1.y, m.c2.y) * k;
            var c2 = new float3(m.c0.z, m.c1.z, m.c2.z) * k;
            float3 t = m.c3.xyz;
            float3 it = -(c0 * t.x + c1 * t.y + c2 * t.z);
            return new float4x4(new float4(c0, 0f), new float4(c1, 0f), new float4(c2, 0f), new float4(it, 1f));
        }

        /// <summary>Inverse of a rigid transform (orthonormal rotation plus translation), as Unity's <c>fastinverse</c>.</summary>
        public static float4x4 fastinverse(float4x4 m)
        {
            var c0 = new float3(m.c0.x, m.c1.x, m.c2.x);
            var c1 = new float3(m.c0.y, m.c1.y, m.c2.y);
            var c2 = new float3(m.c0.z, m.c1.z, m.c2.z);
            float3 t = m.c3.xyz;
            float3 it = -(c0 * t.x + c1 * t.y + c2 * t.z);
            return new float4x4(new float4(c0, 0f), new float4(c1, 0f), new float4(c2, 0f), new float4(it, 1f));
        }

        /// <summary>General 4x4 inverse (cofactors). The result is undefined for a singular matrix.</summary>
        public static unsafe float4x4 inverse(float4x4 m)
        {
            // works on the 16 floats in memory order; inverse(transpose(M)) = transpose(inverse(M)), so the formula holds for
            // column-major storage as well as row-major.
            float* a = (float*)&m;
            float4x4 r;
            float* o = (float*)&r;
            o[0] = a[5] * a[10] * a[15] - a[5] * a[11] * a[14] - a[9] * a[6] * a[15] + a[9] * a[7] * a[14] + a[13] * a[6] * a[11] - a[13] * a[7] * a[10];
            o[4] = -a[4] * a[10] * a[15] + a[4] * a[11] * a[14] + a[8] * a[6] * a[15] - a[8] * a[7] * a[14] - a[12] * a[6] * a[11] + a[12] * a[7] * a[10];
            o[8] = a[4] * a[9] * a[15] - a[4] * a[11] * a[13] - a[8] * a[5] * a[15] + a[8] * a[7] * a[13] + a[12] * a[5] * a[11] - a[12] * a[7] * a[9];
            o[12] = -a[4] * a[9] * a[14] + a[4] * a[10] * a[13] + a[8] * a[5] * a[14] - a[8] * a[6] * a[13] - a[12] * a[5] * a[10] + a[12] * a[6] * a[9];
            o[1] = -a[1] * a[10] * a[15] + a[1] * a[11] * a[14] + a[9] * a[2] * a[15] - a[9] * a[3] * a[14] - a[13] * a[2] * a[11] + a[13] * a[3] * a[10];
            o[5] = a[0] * a[10] * a[15] - a[0] * a[11] * a[14] - a[8] * a[2] * a[15] + a[8] * a[3] * a[14] + a[12] * a[2] * a[11] - a[12] * a[3] * a[10];
            o[9] = -a[0] * a[9] * a[15] + a[0] * a[11] * a[13] + a[8] * a[1] * a[15] - a[8] * a[3] * a[13] - a[12] * a[1] * a[11] + a[12] * a[3] * a[9];
            o[13] = a[0] * a[9] * a[14] - a[0] * a[10] * a[13] - a[8] * a[1] * a[14] + a[8] * a[2] * a[13] + a[12] * a[1] * a[10] - a[12] * a[2] * a[9];
            o[2] = a[1] * a[6] * a[15] - a[1] * a[7] * a[14] - a[5] * a[2] * a[15] + a[5] * a[3] * a[14] + a[13] * a[2] * a[7] - a[13] * a[3] * a[6];
            o[6] = -a[0] * a[6] * a[15] + a[0] * a[7] * a[14] + a[4] * a[2] * a[15] - a[4] * a[3] * a[14] - a[12] * a[2] * a[7] + a[12] * a[3] * a[6];
            o[10] = a[0] * a[5] * a[15] - a[0] * a[7] * a[13] - a[4] * a[1] * a[15] + a[4] * a[3] * a[13] + a[12] * a[1] * a[7] - a[12] * a[3] * a[5];
            o[14] = -a[0] * a[5] * a[14] + a[0] * a[6] * a[13] + a[4] * a[1] * a[14] - a[4] * a[2] * a[13] - a[12] * a[1] * a[6] + a[12] * a[2] * a[5];
            o[3] = -a[1] * a[6] * a[11] + a[1] * a[7] * a[10] + a[5] * a[2] * a[11] - a[5] * a[3] * a[10] - a[9] * a[2] * a[7] + a[9] * a[3] * a[6];
            o[7] = a[0] * a[6] * a[11] - a[0] * a[7] * a[10] - a[4] * a[2] * a[11] + a[4] * a[3] * a[10] + a[8] * a[2] * a[7] - a[8] * a[3] * a[6];
            o[11] = -a[0] * a[5] * a[11] + a[0] * a[7] * a[9] + a[4] * a[1] * a[11] - a[4] * a[3] * a[9] - a[8] * a[1] * a[7] + a[8] * a[3] * a[5];
            o[15] = a[0] * a[5] * a[10] - a[0] * a[6] * a[9] - a[4] * a[1] * a[10] + a[4] * a[2] * a[9] + a[8] * a[1] * a[6] - a[8] * a[2] * a[5];
            float det = a[0] * o[0] + a[1] * o[4] + a[2] * o[8] + a[3] * o[12];
            float inv = 1f / det;
            for (int i = 0; i < 16; i++) o[i] *= inv;
            return r;
        }

        /// <summary>
        /// Product of two affine matrices (bottom rows assumed (0, 0, 0, 1)): 36 multiplies instead of 64. The result's
        /// bottom row is (0, 0, 0, 1).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4x4 mulaffine(in float4x4 a, in float4x4 b)
        {
            float3 a0 = a.c0.xyz, a1 = a.c1.xyz, a2 = a.c2.xyz;
            return new float4x4(
                new float4(a0 * b.c0.x + a1 * b.c0.y + a2 * b.c0.z, 0f),
                new float4(a0 * b.c1.x + a1 * b.c1.y + a2 * b.c1.z, 0f),
                new float4(a0 * b.c2.x + a1 * b.c2.y + a2 * b.c2.z, 0f),
                new float4(a0 * b.c3.x + a1 * b.c3.y + a2 * b.c3.z + a.c3.xyz, 1f));
        }
    }
}
