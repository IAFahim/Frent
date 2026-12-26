using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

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
        public v128(ulong lo, ulong hi) : this()
        {
            ULong0 = lo;
            ULong1 = hi;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public v128(int a, int b, int c, int d) : this()
        {
            SInt0 = a;
            SInt1 = b;
            SInt2 = c;
            SInt3 = d;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public v128(float a, float b, float c, float d) : this()
        {
            Float0 = a;
            Float1 = b;
            Float2 = c;
            Float3 = d;
        }
    }

    [StructLayout(LayoutKind.Explicit, Size = 32)]
    public struct v256
    {
        [FieldOffset(0)] public v128 Lo128;
        [FieldOffset(16)] public v128 Hi128;
        [FieldOffset(0)] public ulong ULong0;
        [FieldOffset(8)] public ulong ULong1;
        [FieldOffset(16)] public ulong ULong2;
        [FieldOffset(24)] public ulong ULong3;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public v256(v128 lo, v128 hi) : this()
        {
            Lo128 = lo;
            Hi128 = hi;
        }
    }

    public static class Common
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Pause() => System.Threading.Thread.SpinWait(1);
    }
}
