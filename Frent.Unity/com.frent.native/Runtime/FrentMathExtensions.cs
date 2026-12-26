using UnityMath = global::Unity.Mathematics;
using FrentMath = global::Frent.Native.Mathematics;

namespace Frent.Native.UnityBridge
{
    /// <summary>
    /// Between the vector types of Frent's transforms and Unity.Mathematics, which have the same layout. Your own components
    /// need none of this: they can hold <c>Unity.Mathematics</c> types directly. Works in Burst jobs.
    /// </summary>
    public static class FrentMathExtensions
    {
        public static UnityMath.float3 ToUnity(this FrentMath.float3 value) => new UnityMath.float3(value.x, value.y, value.z);

        public static FrentMath.float3 ToFrent(this UnityMath.float3 value) => new FrentMath.float3(value.x, value.y, value.z);

        public static UnityMath.quaternion ToUnity(this FrentMath.quaternion value)
            => new UnityMath.quaternion(value.value.x, value.value.y, value.value.z, value.value.w);

        public static FrentMath.quaternion ToFrent(this UnityMath.quaternion value)
            => new FrentMath.quaternion(value.value.x, value.value.y, value.value.z, value.value.w);

        public static UnityMath.float4x4 ToUnity(this FrentMath.float4x4 value)
            => new UnityMath.float4x4(ToUnity(value.c0), ToUnity(value.c1), ToUnity(value.c2), ToUnity(value.c3));

        public static FrentMath.float4x4 ToFrent(this UnityMath.float4x4 value)
            => new FrentMath.float4x4(ToFrent(value.c0), ToFrent(value.c1), ToFrent(value.c2), ToFrent(value.c3));

        static UnityMath.float4 ToUnity(FrentMath.float4 value) => new UnityMath.float4(value.x, value.y, value.z, value.w);

        static FrentMath.float4 ToFrent(UnityMath.float4 value) => new FrentMath.float4(value.x, value.y, value.z, value.w);
    }
}
