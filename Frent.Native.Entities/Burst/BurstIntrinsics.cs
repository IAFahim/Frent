using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using SysArm = System.Runtime.Intrinsics.Arm;
using SysX86 = System.Runtime.Intrinsics.X86;

namespace Unity.Burst.CompilerServices
{
    public static class Hint
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Likely(bool condition) => condition;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Unlikely(bool condition) => condition;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Assume(bool condition) { }
    }

    public static class Constant
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsConstantExpression<T>(T t) => false;
    }

    public static class Loop
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void ExpectVectorized() { }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void ExpectNotVectorized() { }
    }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Constructor | AttributeTargets.Method | AttributeTargets.Property | AttributeTargets.Event | AttributeTargets.Module, Inherited = false)]
    public sealed class SkipLocalsInitAttribute : Attribute
    {
    }
}

namespace Unity.Burst.Intrinsics
{
    [StructLayout(LayoutKind.Explicit, Size = 8)]
    public struct v64
    {
        [FieldOffset(0)] public byte Byte0;
        [FieldOffset(1)] public byte Byte1;
        [FieldOffset(2)] public byte Byte2;
        [FieldOffset(3)] public byte Byte3;
        [FieldOffset(4)] public byte Byte4;
        [FieldOffset(5)] public byte Byte5;
        [FieldOffset(6)] public byte Byte6;
        [FieldOffset(7)] public byte Byte7;
        [FieldOffset(0)] public sbyte SByte0;
        [FieldOffset(1)] public sbyte SByte1;
        [FieldOffset(2)] public sbyte SByte2;
        [FieldOffset(3)] public sbyte SByte3;
        [FieldOffset(4)] public sbyte SByte4;
        [FieldOffset(5)] public sbyte SByte5;
        [FieldOffset(6)] public sbyte SByte6;
        [FieldOffset(7)] public sbyte SByte7;
        [FieldOffset(0)] public ushort UShort0;
        [FieldOffset(2)] public ushort UShort1;
        [FieldOffset(4)] public ushort UShort2;
        [FieldOffset(6)] public ushort UShort3;
        [FieldOffset(0)] public short SShort0;
        [FieldOffset(2)] public short SShort1;
        [FieldOffset(4)] public short SShort2;
        [FieldOffset(6)] public short SShort3;
        [FieldOffset(0)] public uint UInt0;
        [FieldOffset(4)] public uint UInt1;
        [FieldOffset(0)] public int SInt0;
        [FieldOffset(4)] public int SInt1;
        [FieldOffset(0)] public float Float0;
        [FieldOffset(4)] public float Float1;
        [FieldOffset(0)] public ulong ULong0;
        [FieldOffset(0)] public long SLong0;
        [FieldOffset(0)] public double Double0;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public v64(ulong v) : this() => ULong0 = v;
    }

    [StructLayout(LayoutKind.Explicit, Size = 16)]
    public struct v128
    {
        [FieldOffset(0)] public byte Byte0;
        [FieldOffset(1)] public byte Byte1;
        [FieldOffset(2)] public byte Byte2;
        [FieldOffset(3)] public byte Byte3;
        [FieldOffset(4)] public byte Byte4;
        [FieldOffset(5)] public byte Byte5;
        [FieldOffset(6)] public byte Byte6;
        [FieldOffset(7)] public byte Byte7;
        [FieldOffset(8)] public byte Byte8;
        [FieldOffset(9)] public byte Byte9;
        [FieldOffset(10)] public byte Byte10;
        [FieldOffset(11)] public byte Byte11;
        [FieldOffset(12)] public byte Byte12;
        [FieldOffset(13)] public byte Byte13;
        [FieldOffset(14)] public byte Byte14;
        [FieldOffset(15)] public byte Byte15;
        [FieldOffset(0)] public sbyte SByte0;
        [FieldOffset(1)] public sbyte SByte1;
        [FieldOffset(2)] public sbyte SByte2;
        [FieldOffset(3)] public sbyte SByte3;
        [FieldOffset(4)] public sbyte SByte4;
        [FieldOffset(5)] public sbyte SByte5;
        [FieldOffset(6)] public sbyte SByte6;
        [FieldOffset(7)] public sbyte SByte7;
        [FieldOffset(8)] public sbyte SByte8;
        [FieldOffset(9)] public sbyte SByte9;
        [FieldOffset(10)] public sbyte SByte10;
        [FieldOffset(11)] public sbyte SByte11;
        [FieldOffset(12)] public sbyte SByte12;
        [FieldOffset(13)] public sbyte SByte13;
        [FieldOffset(14)] public sbyte SByte14;
        [FieldOffset(15)] public sbyte SByte15;
        [FieldOffset(0)] public ushort UShort0;
        [FieldOffset(2)] public ushort UShort1;
        [FieldOffset(4)] public ushort UShort2;
        [FieldOffset(6)] public ushort UShort3;
        [FieldOffset(8)] public ushort UShort4;
        [FieldOffset(10)] public ushort UShort5;
        [FieldOffset(12)] public ushort UShort6;
        [FieldOffset(14)] public ushort UShort7;
        [FieldOffset(0)] public short SShort0;
        [FieldOffset(2)] public short SShort1;
        [FieldOffset(4)] public short SShort2;
        [FieldOffset(6)] public short SShort3;
        [FieldOffset(8)] public short SShort4;
        [FieldOffset(10)] public short SShort5;
        [FieldOffset(12)] public short SShort6;
        [FieldOffset(14)] public short SShort7;
        [FieldOffset(0)] public uint UInt0;
        [FieldOffset(4)] public uint UInt1;
        [FieldOffset(8)] public uint UInt2;
        [FieldOffset(12)] public uint UInt3;
        [FieldOffset(0)] public int SInt0;
        [FieldOffset(4)] public int SInt1;
        [FieldOffset(8)] public int SInt2;
        [FieldOffset(12)] public int SInt3;
        [FieldOffset(0)] public float Float0;
        [FieldOffset(4)] public float Float1;
        [FieldOffset(8)] public float Float2;
        [FieldOffset(12)] public float Float3;
        [FieldOffset(0)] public ulong ULong0;
        [FieldOffset(8)] public ulong ULong1;
        [FieldOffset(0)] public long SLong0;
        [FieldOffset(8)] public long SLong1;
        [FieldOffset(0)] public double Double0;
        [FieldOffset(8)] public double Double1;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public v128(ulong lo, ulong hi) : this() { ULong0 = lo; ULong1 = hi; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public v128(int a, int b, int c, int d) : this() { SInt0 = a; SInt1 = b; SInt2 = c; SInt3 = d; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public v128(uint a, uint b, uint c, uint d) : this() { UInt0 = a; UInt1 = b; UInt2 = c; UInt3 = d; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public v128(float a, float b, float c, float d) : this() { Float0 = a; Float1 = b; Float2 = c; Float3 = d; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public v128(byte v) : this() { ulong w = (ulong)v * 0x0101010101010101UL; ULong0 = w; ULong1 = w; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public v128(sbyte v) : this((byte)v) { }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public v128(short v) : this() { ushort u = (ushort)v; ulong w = (ulong)u | ((ulong)u << 16) | ((ulong)u << 32) | ((ulong)u << 48); ULong0 = w; ULong1 = w; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public v128(ushort v) : this((short)v) { }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public v128(int v) : this() { SInt0 = SInt1 = SInt2 = SInt3 = v; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public v128(uint v) : this() { UInt0 = UInt1 = UInt2 = UInt3 = v; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public v128(float v) : this() { Float0 = Float1 = Float2 = Float3 = v; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public v128(long v) : this() { SLong0 = SLong1 = v; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public v128(ulong v) : this() { ULong0 = ULong1 = v; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public v128(double v) : this() { Double0 = Double1 = v; }
    }

    [StructLayout(LayoutKind.Explicit, Size = 32)]
    public struct v256
    {
        [FieldOffset(0)] public v128 Lo128;
        [FieldOffset(16)] public v128 Hi128;
        [FieldOffset(0)] public float Float0;
        [FieldOffset(4)] public float Float1;
        [FieldOffset(8)] public float Float2;
        [FieldOffset(12)] public float Float3;
        [FieldOffset(16)] public float Float4;
        [FieldOffset(20)] public float Float5;
        [FieldOffset(24)] public float Float6;
        [FieldOffset(28)] public float Float7;
        [FieldOffset(0)] public int SInt0;
        [FieldOffset(4)] public int SInt1;
        [FieldOffset(8)] public int SInt2;
        [FieldOffset(12)] public int SInt3;
        [FieldOffset(16)] public int SInt4;
        [FieldOffset(20)] public int SInt5;
        [FieldOffset(24)] public int SInt6;
        [FieldOffset(28)] public int SInt7;
        [FieldOffset(0)] public uint UInt0;
        [FieldOffset(4)] public uint UInt1;
        [FieldOffset(8)] public uint UInt2;
        [FieldOffset(12)] public uint UInt3;
        [FieldOffset(16)] public uint UInt4;
        [FieldOffset(20)] public uint UInt5;
        [FieldOffset(24)] public uint UInt6;
        [FieldOffset(28)] public uint UInt7;
        [FieldOffset(0)] public ulong ULong0;
        [FieldOffset(8)] public ulong ULong1;
        [FieldOffset(16)] public ulong ULong2;
        [FieldOffset(24)] public ulong ULong3;
        [FieldOffset(0)] public long SLong0;
        [FieldOffset(8)] public long SLong1;
        [FieldOffset(16)] public long SLong2;
        [FieldOffset(24)] public long SLong3;
        [FieldOffset(0)] public double Double0;
        [FieldOffset(8)] public double Double1;
        [FieldOffset(16)] public double Double2;
        [FieldOffset(24)] public double Double3;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public v256(v128 lo, v128 hi) : this() { Lo128 = lo; Hi128 = hi; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public v256(float a, float b, float c, float d, float e, float f, float g, float h) : this()
        {
            Float0 = a; Float1 = b; Float2 = c; Float3 = d;
            Float4 = e; Float5 = f; Float6 = g; Float7 = h;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public v256(byte v) : this() { Lo128 = new v128((ulong)v * 0x0101010101010101UL, (ulong)v * 0x0101010101010101UL); Hi128 = Lo128; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public v256(sbyte v) : this((byte)v) { }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public v256(short v) : this() { ushort u = (ushort)v; ulong w = (ulong)u | ((ulong)u << 16) | ((ulong)u << 32) | ((ulong)u << 48); Lo128 = new v128(w, w); Hi128 = Lo128; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public v256(ushort v) : this((short)v) { }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public v256(int v) : this() { SInt0 = SInt1 = SInt2 = SInt3 = SInt4 = SInt5 = SInt6 = SInt7 = v; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public v256(uint v) : this() { UInt0 = UInt1 = UInt2 = UInt3 = UInt4 = UInt5 = UInt6 = UInt7 = v; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public v256(float v) : this() { Float0 = Float1 = Float2 = Float3 = Float4 = Float5 = Float6 = Float7 = v; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public v256(long v) : this() { SLong0 = SLong1 = SLong2 = SLong3 = v; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public v256(ulong v) : this() { ULong0 = ULong1 = ULong2 = ULong3 = v; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public v256(double v) : this() { Double0 = Double1 = Double2 = Double3 = v; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public v256(
            byte b0, byte b1, byte b2, byte b3, byte b4, byte b5, byte b6, byte b7,
            byte b8, byte b9, byte b10, byte b11, byte b12, byte b13, byte b14, byte b15,
            byte b16, byte b17, byte b18, byte b19, byte b20, byte b21, byte b22, byte b23,
            byte b24, byte b25, byte b26, byte b27, byte b28, byte b29, byte b30, byte b31) : this()
        {
            ulong l0 = b0 | ((ulong)b1 << 8) | ((ulong)b2 << 16) | ((ulong)b3 << 24) | ((ulong)b4 << 32) | ((ulong)b5 << 40) | ((ulong)b6 << 48) | ((ulong)b7 << 56);
            ulong l1 = b8 | ((ulong)b9 << 8) | ((ulong)b10 << 16) | ((ulong)b11 << 24) | ((ulong)b12 << 32) | ((ulong)b13 << 40) | ((ulong)b14 << 48) | ((ulong)b15 << 56);
            ulong l2 = b16 | ((ulong)b17 << 8) | ((ulong)b18 << 16) | ((ulong)b19 << 24) | ((ulong)b20 << 32) | ((ulong)b21 << 40) | ((ulong)b22 << 48) | ((ulong)b23 << 56);
            ulong l3 = b24 | ((ulong)b25 << 8) | ((ulong)b26 << 16) | ((ulong)b27 << 24) | ((ulong)b28 << 32) | ((ulong)b29 << 40) | ((ulong)b30 << 48) | ((ulong)b31 << 56);
            ULong0 = l0; ULong1 = l1; ULong2 = l2; ULong3 = l3;
        }
    }

    public static unsafe class Common
    {
        public enum ReadWrite
        {
            Read = 0,
            ReadOnly = 0,
            ReadWrite = 1
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Pause() => System.Threading.Thread.SpinWait(1);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Prefetch(void* v, ReadWrite rw) { }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ulong umul128(ulong x, ulong y, out ulong high)
        {
            high = (ulong)(((UInt128)x * y) >> 64);
            return x * y;
        }
    }

    public static unsafe class X86
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static Vector128<T> As128<T>(v128 v) where T : unmanaged => Unsafe.As<v128, Vector128<T>>(ref v);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static v128 From128<T>(Vector128<T> v) where T : unmanaged => Unsafe.As<Vector128<T>, v128>(ref v);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static Vector256<T> As256<T>(v256 v) where T : unmanaged => Unsafe.As<v256, Vector256<T>>(ref v);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static v256 From256<T>(Vector256<T> v) where T : unmanaged => Unsafe.As<Vector256<T>, v256>(ref v);

        public static class Sse
        {
            public static bool IsSseSupported => SysX86.Sse.IsSupported;
            public static bool IsSupported => SysX86.Sse.IsSupported;
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v128 loadu_ps(void* p) => From128(SysX86.Sse.LoadVector128((float*)p));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static void storeu_ps(void* p, v128 a) => SysX86.Sse.Store((float*)p, As128<float>(a));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v128 set1_ps(float a) => From128(Vector128.Create(a));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v128 add_ps(v128 a, v128 b) => From128(SysX86.Sse.Add(As128<float>(a), As128<float>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v128 sub_ps(v128 a, v128 b) => From128(SysX86.Sse.Subtract(As128<float>(a), As128<float>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v128 mul_ps(v128 a, v128 b) => From128(SysX86.Sse.Multiply(As128<float>(a), As128<float>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v128 div_ps(v128 a, v128 b) => From128(SysX86.Sse.Divide(As128<float>(a), As128<float>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v128 max_ps(v128 a, v128 b) => From128(SysX86.Sse.Max(As128<float>(a), As128<float>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v128 min_ps(v128 a, v128 b) => From128(SysX86.Sse.Min(As128<float>(a), As128<float>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float cvtss_f32(v128 a) => a.Float0;
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 shuffle_ps(v128 a, v128 b, int imm8)
            {
                float* pa = &a.Float0;
                float* pb = &b.Float0;
                return new v128(pa[imm8 & 3], pa[(imm8 >> 2) & 3], pb[(imm8 >> 4) & 3], pb[(imm8 >> 6) & 3]);
            }
        }

        public static class Sse2
        {
            public static bool IsSse2Supported => SysX86.Sse2.IsSupported;
            public static bool IsSupported => SysX86.Sse2.IsSupported;
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v128 loadu_si128(void* p) => From128(SysX86.Sse2.LoadVector128((byte*)p));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static void storeu_si128(void* p, v128 a) => SysX86.Sse2.Store((byte*)p, As128<byte>(a));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v128 add_epi32(v128 a, v128 b) => From128(SysX86.Sse2.Add(As128<int>(a), As128<int>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v128 sub_epi16(v128 a, v128 b) => From128(SysX86.Sse2.Subtract(As128<short>(a), As128<short>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v128 and_si128(v128 a, v128 b) => From128(SysX86.Sse2.And(As128<int>(a), As128<int>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v128 andnot_si128(v128 a, v128 b) => From128(SysX86.Sse2.AndNot(As128<int>(a), As128<int>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v128 or_si128(v128 a, v128 b) => From128(SysX86.Sse2.Or(As128<int>(a), As128<int>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v128 cmpgt_epi16(v128 a, v128 b) => From128(SysX86.Sse2.CompareGreaterThan(As128<short>(a), As128<short>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v128 min_epi16(v128 a, v128 b) => From128(SysX86.Sse2.Min(As128<short>(a), As128<short>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static int movemask_epi8(v128 a) => SysX86.Sse2.MoveMask(As128<sbyte>(a));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v128 packs_epi16(v128 a, v128 b) => From128(SysX86.Sse2.PackSignedSaturate(As128<short>(a), As128<short>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v128 packs_epi32(v128 a, v128 b) => From128(SysX86.Sse2.PackSignedSaturate(As128<int>(a), As128<int>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 shuffle_epi32(v128 a, int imm8)
            {
                int* pa = &a.SInt0;
                return new v128(pa[imm8 & 3], pa[(imm8 >> 2) & 3], pa[(imm8 >> 4) & 3], pa[(imm8 >> 6) & 3]);
            }
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 srai_epi16(v128 a, int imm8)
            {
                int s = imm8 > 15 ? 15 : (imm8 < 0 ? 0 : imm8);
                return From128(Vector128.ShiftRightArithmetic(As128<short>(a), s));
            }
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static int cvtsi128_si32(v128 a) => a.SInt0;
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static long cvtsi128_si64(v128 a) => a.SLong0;
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v128 cvtsi64_si128(long a) => new v128((ulong)a, 0UL);
        }

        public static class Sse3
        {
            public static bool IsSse3Supported => SysX86.Sse3.IsSupported;
            public static bool IsSupported => SysX86.Sse3.IsSupported;
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v128 hadd_ps(v128 a, v128 b) => From128(SysX86.Sse3.HorizontalAdd(As128<float>(a), As128<float>(b)));
        }

        public static class Ssse3
        {
            public static bool IsSsse3Supported => SysX86.Ssse3.IsSupported;
            public static bool IsSupported => SysX86.Ssse3.IsSupported;
        }

        public static class Sse4_1
        {
            public static bool IsSse41Supported => SysX86.Sse41.IsSupported;
            public static bool IsSupported => SysX86.Sse41.IsSupported;
        }

        public static class Sse4_2
        {
            public static bool IsSse42Supported => SysX86.Sse42.IsSupported;
            public static bool IsSupported => SysX86.Sse42.IsSupported;
        }

        public static class Avx
        {
            public static bool IsAvxSupported => SysX86.Avx.IsSupported;
            public static bool IsSupported => SysX86.Avx.IsSupported;
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_loadu_ps(void* p) => From256(SysX86.Avx.LoadVector256((float*)p));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_loadu_si256(void* p) => From256(SysX86.Avx.LoadVector256((byte*)p));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static void mm256_storeu_ps(void* p, v256 a) => SysX86.Avx.Store((float*)p, As256<float>(a));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static void mm256_storeu_si256(void* p, v256 a) => SysX86.Avx.Store((byte*)p, As256<byte>(a));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_set1_ps(float a) => From256(Vector256.Create(a));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_set1_epi32(int a) => From256(Vector256.Create(a));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_set1_epi16(short a) => From256(Vector256.Create(a));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_set1_epi8(sbyte a) => From256(Vector256.Create(a));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_set1_epi8(byte a) => From256(Vector256.Create(a));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_setzero_ps() => default;
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_broadcast_ss(float* p) => From256(Vector256.Create(*p));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_add_ps(v256 a, v256 b) => From256(SysX86.Avx.Add(As256<float>(a), As256<float>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_sub_ps(v256 a, v256 b) => From256(SysX86.Avx.Subtract(As256<float>(a), As256<float>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_mul_ps(v256 a, v256 b) => From256(SysX86.Avx.Multiply(As256<float>(a), As256<float>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_div_ps(v256 a, v256 b) => From256(SysX86.Avx.Divide(As256<float>(a), As256<float>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_max_ps(v256 a, v256 b) => From256(SysX86.Avx.Max(As256<float>(a), As256<float>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_min_ps(v256 a, v256 b) => From256(SysX86.Avx.Min(As256<float>(a), As256<float>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_hadd_ps(v256 a, v256 b) => From256(SysX86.Avx.HorizontalAdd(As256<float>(a), As256<float>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_andnot_ps(v256 a, v256 b) => From256(SysX86.Avx.AndNot(As256<float>(a), As256<float>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v128 mm256_castps256_ps128(v256 a) => a.Lo128;
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_castsi256_ps(v256 a) => a;
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v128 mm256_castsi256_si128(v256 a) => a.Lo128;
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_cvtepi32_ps(v256 a) => From256(SysX86.Avx.ConvertToVector256Single(As256<int>(a)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_cvtps_epi32(v256 a) => From256(SysX86.Avx.ConvertToVector256Int32(As256<float>(a)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v128 mm256_extractf128_ps(v256 a, int imm8) => (imm8 & 1) == 0 ? a.Lo128 : a.Hi128;
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v128 mm256_extractf128_si256(v256 a, int imm8) => (imm8 & 1) == 0 ? a.Lo128 : a.Hi128;
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v256 mm256_permute2f128_ps(v256 a, v256 b, int imm8)
            {
                static v128 Pick(v256 x, v256 y, int sel) => (sel & 8) != 0 ? default : (sel & 3) switch { 0 => x.Lo128, 1 => x.Hi128, 2 => y.Lo128, _ => y.Hi128 };
                return new v256(Pick(a, b, imm8 & 0xF), Pick(a, b, (imm8 >> 4) & 0xF));
            }
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v256 mm256_permute_ps(v256 a, int imm8)
            {
                float* lo = &a.Float0;
                float* hi = &a.Float4;
                return new v256(
                    lo[imm8 & 3], lo[(imm8 >> 2) & 3], lo[(imm8 >> 4) & 3], lo[(imm8 >> 6) & 3],
                    hi[imm8 & 3], hi[(imm8 >> 2) & 3], hi[(imm8 >> 4) & 3], hi[(imm8 >> 6) & 3]);
            }
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v256 mm256_round_ps(v256 a, int rounding) => (rounding & 3) switch
            {
                1 => From256(SysX86.Avx.RoundToNegativeInfinity(As256<float>(a))),
                2 => From256(SysX86.Avx.RoundToPositiveInfinity(As256<float>(a))),
                3 => From256(SysX86.Avx.RoundToZero(As256<float>(a))),
                _ => From256(SysX86.Avx.RoundToNearestInteger(As256<float>(a)))
            };
        }

        public static class Avx2
        {
            public static bool IsAvx2Supported => SysX86.Avx2.IsSupported;
            public static bool IsSupported => SysX86.Avx2.IsSupported;
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_add_epi32(v256 a, v256 b) => From256(SysX86.Avx2.Add(As256<int>(a), As256<int>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_sub_epi16(v256 a, v256 b) => From256(SysX86.Avx2.Subtract(As256<short>(a), As256<short>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_and_si256(v256 a, v256 b) => From256(SysX86.Avx2.And(As256<int>(a), As256<int>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_andnot_si256(v256 a, v256 b) => From256(SysX86.Avx2.AndNot(As256<int>(a), As256<int>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_or_si256(v256 a, v256 b) => From256(SysX86.Avx2.Or(As256<int>(a), As256<int>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_cmpeq_epi32(v256 a, v256 b) => From256(SysX86.Avx2.CompareEqual(As256<int>(a), As256<int>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_cmpgt_epi16(v256 a, v256 b) => From256(SysX86.Avx2.CompareGreaterThan(As256<short>(a), As256<short>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_cvtepi8_epi16(v128 a) => From256(SysX86.Avx2.ConvertToVector256Int16(As128<sbyte>(a)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_cvtepi8_epi32(v128 a) => From256(SysX86.Avx2.ConvertToVector256Int32(As128<sbyte>(a)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_cvtepu16_epi32(v128 a) => From256(SysX86.Avx2.ConvertToVector256Int32(As128<ushort>(a)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_madd_epi16(v256 a, v256 b) => From256(SysX86.Avx2.MultiplyAddAdjacent(As256<short>(a), As256<short>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_maddubs_epi16(v256 a, v256 b) => From256(SysX86.Avx2.MultiplyAddAdjacent(As256<byte>(a), As256<sbyte>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_min_epu16(v256 a, v256 b) => From256(SysX86.Avx2.Min(As256<ushort>(a), As256<ushort>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static int mm256_movemask_epi8(v256 a) => SysX86.Avx2.MoveMask(As256<sbyte>(a));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_packs_epi16(v256 a, v256 b) => From256(SysX86.Avx2.PackSignedSaturate(As256<short>(a), As256<short>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_packs_epi32(v256 a, v256 b) => From256(SysX86.Avx2.PackSignedSaturate(As256<int>(a), As256<int>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v256 mm256_permute4x64_epi64(v256 a, int imm8)
            {
                long* p = &a.SLong0;
                v256 r = default;
                r.SLong0 = p[imm8 & 3];
                r.SLong1 = p[(imm8 >> 2) & 3];
                r.SLong2 = p[(imm8 >> 4) & 3];
                r.SLong3 = p[(imm8 >> 6) & 3];
                return r;
            }
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_permutevar8x32_epi32(v256 a, v256 b) => From256(SysX86.Avx2.PermuteVar8x32(As256<int>(a), As256<int>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_shuffle_epi8(v256 a, v256 b) => From256(SysX86.Avx2.Shuffle(As256<sbyte>(a), As256<sbyte>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v256 mm256_slli_epi32(v256 a, int imm8) => (uint)imm8 >= 32 ? default : From256(Vector256.ShiftLeft(As256<int>(a), imm8));
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v256 mm256_srai_epi16(v256 a, int imm8) => From256(Vector256.ShiftRightArithmetic(As256<short>(a), imm8 > 15 ? 15 : (imm8 < 0 ? 0 : imm8)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v256 mm256_srli_epi16(v256 a, int imm8) => (uint)imm8 >= 16 ? default : From256(Vector256.ShiftRightLogical(As256<ushort>(a), imm8));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_unpackhi_epi32(v256 a, v256 b) => From256(SysX86.Avx2.UnpackHigh(As256<int>(a), As256<int>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_unpackhi_epi64(v256 a, v256 b) => From256(SysX86.Avx2.UnpackHigh(As256<long>(a), As256<long>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_unpacklo_epi32(v256 a, v256 b) => From256(SysX86.Avx2.UnpackLow(As256<int>(a), As256<int>(b)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_unpacklo_epi64(v256 a, v256 b) => From256(SysX86.Avx2.UnpackLow(As256<long>(a), As256<long>(b)));
        }

        public static class Fma
        {
            public static bool IsFmaSupported => SysX86.Fma.IsSupported;
            public static bool IsSupported => SysX86.Fma.IsSupported;
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_fmadd_ps(v256 a, v256 b, v256 c) => From256(SysX86.Fma.MultiplyAdd(As256<float>(a), As256<float>(b), As256<float>(c)));
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static v256 mm256_fnmadd_ps(v256 a, v256 b, v256 c) => From256(SysX86.Fma.MultiplyAddNegated(As256<float>(a), As256<float>(b), As256<float>(c)));
        }

        public static class Popcnt
        {
            public static bool IsPopcntSupported => SysX86.Popcnt.IsSupported;
            public static bool IsSupported => SysX86.Popcnt.IsSupported;
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static int popcnt_u32(uint a) => (int)SysX86.Popcnt.PopCount(a);
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static long popcnt_u64(ulong a) => (long)SysX86.Popcnt.X64.PopCount(a);
        }
    }

    public static unsafe class Arm
    {
        public static class Neon
        {
            public static bool IsNeonSupported => SysArm.AdvSimd.IsSupported;
            public static bool IsNeonDotProdSupported => SysArm.Dp.IsSupported;

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private static Vector128<T> As128<T>(v128 v) where T : unmanaged => Unsafe.As<v128, Vector128<T>>(ref v);
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private static v128 From128<T>(Vector128<T> v) where T : unmanaged => Unsafe.As<Vector128<T>, v128>(ref v);
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private static Vector64<T> As64<T>(v64 v) where T : unmanaged => Unsafe.As<v64, Vector64<T>>(ref v);
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private static v64 From64<T>(Vector64<T> v) where T : unmanaged => Unsafe.As<Vector64<T>, v64>(ref v);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private static int SatRoundEvenS32(float x)
            {
                if (float.IsNaN(x)) return 0;
                float r = MathF.Round(x, MidpointRounding.ToEven);
                if (r >= 2147483648f) return int.MaxValue;
                if (r <= -2147483648f) return int.MinValue;
                return (int)r;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private static uint SatRoundEvenU32(float x)
            {
                if (float.IsNaN(x) || x <= 0f) return 0u;
                float r = MathF.Round(x, MidpointRounding.ToEven);
                if (r >= 4294967296f) return uint.MaxValue;
                return (uint)r;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private static int SatTruncS32(float x)
            {
                if (float.IsNaN(x)) return 0;
                if (x >= 2147483648f) return int.MaxValue;
                if (x <= -2147483648f) return int.MinValue;
                return (int)x;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private static float FMax(float a, float b)
            {
                if (float.IsNaN(a) || float.IsNaN(b)) return float.NaN;
                if (a == b) return BitConverter.SingleToInt32Bits(a) >= 0 ? a : b;
                return a > b ? a : b;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private static float FMin(float a, float b)
            {
                if (float.IsNaN(a) || float.IsNaN(b)) return float.NaN;
                if (a == b) return BitConverter.SingleToInt32Bits(a) < 0 ? a : b;
                return a < b ? a : b;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private static sbyte SatS8(int v) => v < -128 ? (sbyte)-128 : (v > 127 ? (sbyte)127 : (sbyte)v);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private static short SatS16(int v) => v < -32768 ? (short)-32768 : (v > 32767 ? (short)32767 : (short)v);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vabsq_f32(v128 a)
                => SysArm.AdvSimd.IsSupported
                    ? From128(SysArm.AdvSimd.Abs(As128<float>(a)))
                    : new v128(MathF.Abs(a.Float0), MathF.Abs(a.Float1), MathF.Abs(a.Float2), MathF.Abs(a.Float3));

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vaddq_f32(v128 a, v128 b)
                => SysArm.AdvSimd.IsSupported
                    ? From128(SysArm.AdvSimd.Add(As128<float>(a), As128<float>(b)))
                    : new v128(a.Float0 + b.Float0, a.Float1 + b.Float1, a.Float2 + b.Float2, a.Float3 + b.Float3);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vaddq_s32(v128 a, v128 b)
                => SysArm.AdvSimd.IsSupported
                    ? From128(SysArm.AdvSimd.Add(As128<int>(a), As128<int>(b)))
                    : new v128(a.SInt0 + b.SInt0, a.SInt1 + b.SInt1, a.SInt2 + b.SInt2, a.SInt3 + b.SInt3);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vaddq_u32(v128 a, v128 b)
                => SysArm.AdvSimd.IsSupported
                    ? From128(SysArm.AdvSimd.Add(As128<uint>(a), As128<uint>(b)))
                    : new v128(a.UInt0 + b.UInt0, a.UInt1 + b.UInt1, a.UInt2 + b.UInt2, a.UInt3 + b.UInt3);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static int vaddvq_s32(v128 a)
                => SysArm.AdvSimd.Arm64.IsSupported
                    ? SysArm.AdvSimd.Arm64.AddAcross(As128<int>(a)).ToScalar()
                    : unchecked(a.SInt0 + a.SInt1 + a.SInt2 + a.SInt3);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vandq_u32(v128 a, v128 b) => new v128(a.ULong0 & b.ULong0, a.ULong1 & b.ULong1);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vandq_u8(v128 a, v128 b) => new v128(a.ULong0 & b.ULong0, a.ULong1 & b.ULong1);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vcombine_s16(v64 a, v64 b) => new v128(a.ULong0, b.ULong0);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vcvtnq_s32_f32(v128 a)
                => new v128(SatRoundEvenS32(a.Float0), SatRoundEvenS32(a.Float1), SatRoundEvenS32(a.Float2), SatRoundEvenS32(a.Float3));

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vcvtnq_u32_f32(v128 a)
                => new v128(SatRoundEvenU32(a.Float0), SatRoundEvenU32(a.Float1), SatRoundEvenU32(a.Float2), SatRoundEvenU32(a.Float3));

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vcvtq_f32_s32(v128 a)
                => SysArm.AdvSimd.IsSupported
                    ? From128(SysArm.AdvSimd.ConvertToSingle(As128<int>(a)))
                    : new v128((float)a.SInt0, (float)a.SInt1, (float)a.SInt2, (float)a.SInt3);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vcvtq_s32_f32(v128 a)
                => SysArm.AdvSimd.IsSupported
                    ? From128(SysArm.AdvSimd.ConvertToInt32RoundToZero(As128<float>(a)))
                    : new v128(SatTruncS32(a.Float0), SatTruncS32(a.Float1), SatTruncS32(a.Float2), SatTruncS32(a.Float3));

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vdivq_f32(v128 a, v128 b)
                => SysArm.AdvSimd.Arm64.IsSupported
                    ? From128(SysArm.AdvSimd.Arm64.Divide(As128<float>(a), As128<float>(b)))
                    : new v128(a.Float0 / b.Float0, a.Float1 / b.Float1, a.Float2 / b.Float2, a.Float3 / b.Float3);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vdotq_s32(v128 a, v128 b, v128 c)
            {
                if (SysArm.Dp.IsSupported)
                    return From128(SysArm.Dp.DotProduct(As128<int>(a), As128<sbyte>(b), As128<sbyte>(c)));
                sbyte* pb = &b.SByte0;
                sbyte* pc = &c.SByte0;
                v128 r = default;
                int* pa = &a.SInt0;
                int* pr = &r.SInt0;
                for (int g = 0; g < 4; g++)
                {
                    int o = g * 4;
                    pr[g] = unchecked(pa[g] + pb[o] * pc[o] + pb[o + 1] * pc[o + 1] + pb[o + 2] * pc[o + 2] + pb[o + 3] * pc[o + 3]);
                }
                return r;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vdupq_n_f32(float a) => new v128(a);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vdupq_n_s32(int a) => new v128(a);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vdupq_n_u32(uint a) => new v128(a);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vdupq_n_u8(byte a) => new v128(a);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vfmaq_f32(v128 a, v128 b, v128 c)
                => SysArm.AdvSimd.IsSupported
                    ? From128(SysArm.AdvSimd.FusedMultiplyAdd(As128<float>(a), As128<float>(b), As128<float>(c)))
                    : new v128(
                        MathF.FusedMultiplyAdd(b.Float0, c.Float0, a.Float0),
                        MathF.FusedMultiplyAdd(b.Float1, c.Float1, a.Float1),
                        MathF.FusedMultiplyAdd(b.Float2, c.Float2, a.Float2),
                        MathF.FusedMultiplyAdd(b.Float3, c.Float3, a.Float3));

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v64 vget_low_s16(v128 a) => new v64(a.ULong0);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v64 vget_low_s8(v128 a) => new v64(a.ULong0);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static float vgetq_lane_f32(v128 a, int lane) => (lane & 3) switch
            {
                0 => a.Float0,
                1 => a.Float1,
                2 => a.Float2,
                _ => a.Float3
            };

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v64 vld1_u16(void* p) => Unsafe.ReadUnaligned<v64>(p);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vld1q_f32(void* p) => Unsafe.ReadUnaligned<v128>(p);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vld1q_s8(void* p) => Unsafe.ReadUnaligned<v128>(p);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vld1q_u8(void* p) => Unsafe.ReadUnaligned<v128>(p);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vmaxq_f32(v128 a, v128 b)
                => SysArm.AdvSimd.IsSupported
                    ? From128(SysArm.AdvSimd.Max(As128<float>(a), As128<float>(b)))
                    : new v128(FMax(a.Float0, b.Float0), FMax(a.Float1, b.Float1), FMax(a.Float2, b.Float2), FMax(a.Float3, b.Float3));

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static float vmaxvq_f32(v128 a)
                => SysArm.AdvSimd.Arm64.IsSupported
                    ? SysArm.AdvSimd.Arm64.MaxAcross(As128<float>(a)).ToScalar()
                    : FMax(FMax(a.Float0, a.Float1), FMax(a.Float2, a.Float3));

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vminq_f32(v128 a, v128 b)
                => SysArm.AdvSimd.IsSupported
                    ? From128(SysArm.AdvSimd.Min(As128<float>(a), As128<float>(b)))
                    : new v128(FMin(a.Float0, b.Float0), FMin(a.Float1, b.Float1), FMin(a.Float2, b.Float2), FMin(a.Float3, b.Float3));

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vmlal_high_s16(v128 a, v128 b, v128 c)
                => SysArm.AdvSimd.IsSupported
                    ? From128(SysArm.AdvSimd.MultiplyWideningUpperAndAdd(As128<int>(a), As128<short>(b), As128<short>(c)))
                    : new v128(
                        unchecked(a.SInt0 + b.SShort4 * c.SShort4),
                        unchecked(a.SInt1 + b.SShort5 * c.SShort5),
                        unchecked(a.SInt2 + b.SShort6 * c.SShort6),
                        unchecked(a.SInt3 + b.SShort7 * c.SShort7));

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vmlal_s16(v128 a, v64 b, v64 c)
                => SysArm.AdvSimd.IsSupported
                    ? From128(SysArm.AdvSimd.MultiplyWideningLowerAndAdd(As128<int>(a), As64<short>(b), As64<short>(c)))
                    : new v128(
                        unchecked(a.SInt0 + b.SShort0 * c.SShort0),
                        unchecked(a.SInt1 + b.SShort1 * c.SShort1),
                        unchecked(a.SInt2 + b.SShort2 * c.SShort2),
                        unchecked(a.SInt3 + b.SShort3 * c.SShort3));

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vmovl_high_s8(v128 a)
            {
                if (SysArm.AdvSimd.IsSupported)
                    return From128(SysArm.AdvSimd.SignExtendWideningUpper(As128<sbyte>(a)));
                v128 r = default;
                sbyte* src = &a.SByte8;
                short* dst = &r.SShort0;
                for (int i = 0; i < 8; i++) dst[i] = src[i];
                return r;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vmovl_s8(v64 a)
            {
                if (SysArm.AdvSimd.IsSupported)
                    return From128(SysArm.AdvSimd.SignExtendWideningLower(As64<sbyte>(a)));
                v128 r = default;
                sbyte* src = &a.SByte0;
                short* dst = &r.SShort0;
                for (int i = 0; i < 8; i++) dst[i] = src[i];
                return r;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vmovl_u16(v64 a)
                => SysArm.AdvSimd.IsSupported
                    ? From128(SysArm.AdvSimd.ZeroExtendWideningLower(As64<ushort>(a)))
                    : new v128((uint)a.UShort0, (uint)a.UShort1, (uint)a.UShort2, (uint)a.UShort3);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vmulq_f32(v128 a, v128 b)
                => SysArm.AdvSimd.IsSupported
                    ? From128(SysArm.AdvSimd.Multiply(As128<float>(a), As128<float>(b)))
                    : new v128(a.Float0 * b.Float0, a.Float1 * b.Float1, a.Float2 * b.Float2, a.Float3 * b.Float3);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vnegq_f32(v128 a)
                => SysArm.AdvSimd.IsSupported
                    ? From128(SysArm.AdvSimd.Negate(As128<float>(a)))
                    : new v128(-a.Float0, -a.Float1, -a.Float2, -a.Float3);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vorrq_u32(v128 a, v128 b) => new v128(a.ULong0 | b.ULong0, a.ULong1 | b.ULong1);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vorrq_u8(v128 a, v128 b) => new v128(a.ULong0 | b.ULong0, a.ULong1 | b.ULong1);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vpaddq_f32(v128 a, v128 b)
                => SysArm.AdvSimd.Arm64.IsSupported
                    ? From128(SysArm.AdvSimd.Arm64.AddPairwise(As128<float>(a), As128<float>(b)))
                    : new v128(a.Float0 + a.Float1, a.Float2 + a.Float3, b.Float0 + b.Float1, b.Float2 + b.Float3);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v64 vqmovn_s16(v128 a)
            {
                if (SysArm.AdvSimd.IsSupported)
                    return From64(SysArm.AdvSimd.ExtractNarrowingSaturateLower(As128<short>(a)));
                v64 r = default;
                short* src = &a.SShort0;
                sbyte* dst = &r.SByte0;
                for (int i = 0; i < 8; i++) dst[i] = SatS8(src[i]);
                return r;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v64 vqmovn_s32(v128 a)
            {
                if (SysArm.AdvSimd.IsSupported)
                    return From64(SysArm.AdvSimd.ExtractNarrowingSaturateLower(As128<int>(a)));
                v64 r = default;
                r.SShort0 = SatS16(a.SInt0);
                r.SShort1 = SatS16(a.SInt1);
                r.SShort2 = SatS16(a.SInt2);
                r.SShort3 = SatS16(a.SInt3);
                return r;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vqtbl1q_u8(v128 a, v128 b)
            {
                if (SysArm.AdvSimd.Arm64.IsSupported)
                    return From128(SysArm.AdvSimd.Arm64.VectorTableLookup(As128<byte>(a), As128<byte>(b)));
                v128 r = default;
                byte* tbl = &a.Byte0;
                byte* idx = &b.Byte0;
                byte* dst = &r.Byte0;
                for (int i = 0; i < 16; i++)
                {
                    byte k = idx[i];
                    dst[i] = k < 16 ? tbl[k] : (byte)0;
                }
                return r;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vrndnq_f32(v128 a)
                => SysArm.AdvSimd.IsSupported
                    ? From128(SysArm.AdvSimd.RoundToNearest(As128<float>(a)))
                    : new v128(
                        MathF.Round(a.Float0, MidpointRounding.ToEven),
                        MathF.Round(a.Float1, MidpointRounding.ToEven),
                        MathF.Round(a.Float2, MidpointRounding.ToEven),
                        MathF.Round(a.Float3, MidpointRounding.ToEven));

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vshlq_n_s32(v128 a, int imm8)
            {
                if ((uint)imm8 >= 32) return default;
                return new v128(a.SInt0 << imm8, a.SInt1 << imm8, a.SInt2 << imm8, a.SInt3 << imm8);
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vshlq_n_u32(v128 a, int imm8)
            {
                if ((uint)imm8 >= 32) return default;
                return new v128(a.UInt0 << imm8, a.UInt1 << imm8, a.UInt2 << imm8, a.UInt3 << imm8);
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vshrq_n_u8(v128 a, int imm8)
            {
                if ((uint)imm8 >= 8) return default;
                v128 r = default;
                byte* src = &a.Byte0;
                byte* dst = &r.Byte0;
                for (int i = 0; i < 16; i++) dst[i] = (byte)(src[i] >> imm8);
                return r;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static void vst1_s8(void* p, v64 a) => Unsafe.WriteUnaligned(p, a);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static void vst1q_f32(void* p, v128 a) => Unsafe.WriteUnaligned(p, a);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static void vst1q_s32(void* p, v128 a) => Unsafe.WriteUnaligned(p, a);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static void vst1q_u32(void* p, v128 a) => Unsafe.WriteUnaligned(p, a);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static void vst1q_u8(void* p, v128 a) => Unsafe.WriteUnaligned(p, a);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vsubq_f32(v128 a, v128 b)
                => SysArm.AdvSimd.IsSupported
                    ? From128(SysArm.AdvSimd.Subtract(As128<float>(a), As128<float>(b)))
                    : new v128(a.Float0 - b.Float0, a.Float1 - b.Float1, a.Float2 - b.Float2, a.Float3 - b.Float3);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static v128 vsubq_u8(v128 a, v128 b)
            {
                if (SysArm.AdvSimd.IsSupported)
                    return From128(SysArm.AdvSimd.Subtract(As128<byte>(a), As128<byte>(b)));
                v128 r = default;
                byte* pa = &a.Byte0;
                byte* pb = &b.Byte0;
                byte* pr = &r.Byte0;
                for (int i = 0; i < 16; i++) pr[i] = unchecked((byte)(pa[i] - pb[i]));
                return r;
            }
        }
    }
}
