using System.Runtime.CompilerServices;
using Frent.Native.Mathematics;
#if NET8_0_OR_GREATER
using System.Runtime.Intrinsics;
#endif

namespace Frent.Native.Transforms
{
    /// <summary>
    /// Pointer-based matrix kernels for the transform jobs. The netstandard2.1 build (the one Unity and Burst consume) is
    /// plain scalar float code; the net8.0+ builds use <c>Vector128</c> for the same operations in the same order (no fused
    /// multiply-add), so both give the same results.
    /// </summary>
    internal static unsafe class TransformMath
    {
        /// <summary><c>*dst = TRS(lt)</c>.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Trs(LocalTransform* lt, float4x4* dst) => *dst = lt->ToMatrix();

        /// <summary><c>*dst = *parent * TRS(lt)</c> (the TRS matrix is never built).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void MulTrs(float4x4* parent, LocalTransform* lt, float4x4* dst)
        {
            float x = lt->Rotation.value.x, y = lt->Rotation.value.y, z = lt->Rotation.value.z, w = lt->Rotation.value.w;
            float s = lt->Scale;
            float x2 = x + x, y2 = y + y, z2 = z + z;
            float xx = x * x2, yy = y * y2, zz = z * z2;
            float xy = x * y2, xz = x * z2, yz = y * z2;
            float wx = w * x2, wy = w * y2, wz = w * z2;
            float r00 = (1f - (yy + zz)) * s, r10 = (xy + wz) * s, r20 = (xz - wy) * s;
            float r01 = (xy - wz) * s, r11 = (1f - (xx + zz)) * s, r21 = (yz + wx) * s;
            float r02 = (xz + wy) * s, r12 = (yz - wx) * s, r22 = (1f - (xx + yy)) * s;
            float tx = lt->Position.x, ty = lt->Position.y, tz = lt->Position.z;
#if NET8_0_OR_GREATER
            float* p = (float*)parent;
            Vector128<float> c0 = Vector128.Load(p), c1 = Vector128.Load(p + 4), c2 = Vector128.Load(p + 8), c3 = Vector128.Load(p + 12);
            float* d = (float*)dst;
            (c0 * Vector128.Create(r00) + c1 * Vector128.Create(r10) + c2 * Vector128.Create(r20)).Store(d);
            (c0 * Vector128.Create(r01) + c1 * Vector128.Create(r11) + c2 * Vector128.Create(r21)).Store(d + 4);
            (c0 * Vector128.Create(r02) + c1 * Vector128.Create(r12) + c2 * Vector128.Create(r22)).Store(d + 8);
            (c0 * Vector128.Create(tx) + c1 * Vector128.Create(ty) + c2 * Vector128.Create(tz) + c3).Store(d + 12);
#else
            float4 c0 = parent->c0, c1 = parent->c1, c2 = parent->c2, c3 = parent->c3;
            dst->c0 = c0 * r00 + c1 * r10 + c2 * r20;
            dst->c1 = c0 * r01 + c1 * r11 + c2 * r21;
            dst->c2 = c0 * r02 + c1 * r12 + c2 * r22;
            dst->c3 = c0 * tx + c1 * ty + c2 * tz + c3;
#endif
        }

        /// <summary><c>*dst = *a * *b</c> (general 4x4 product; <paramref name="dst"/> must not alias <paramref name="a"/>).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Mul(float4x4* a, float4x4* b, float4x4* dst)
        {
#if NET8_0_OR_GREATER
            float* p = (float*)a, q = (float*)b, d = (float*)dst;
            Vector128<float> c0 = Vector128.Load(p), c1 = Vector128.Load(p + 4), c2 = Vector128.Load(p + 8), c3 = Vector128.Load(p + 12);
            for (int k = 0; k < 16; k += 4)
                (c0 * Vector128.Create(q[k]) + c1 * Vector128.Create(q[k + 1]) + c2 * Vector128.Create(q[k + 2])
                    + c3 * Vector128.Create(q[k + 3])).Store(d + k);
#else
            *dst = math.mul(*a, *b);
#endif
        }
    }
}
