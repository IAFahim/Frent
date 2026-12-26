using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace Unity.Collections
{
    public static unsafe class xxHash3
    {
        private const int SecretDefaultSize = 192;
        private const int SecretSizeMin = 136;
        private const int StripeLen = 64;
        private const int SecretConsumeRate = 8;
        private const int AccNb = StripeLen / 8;

        private const ulong Prime32_1 = 0x9E3779B1U;
        private const ulong Prime32_2 = 0x85EBCA77U;
        private const ulong Prime32_3 = 0xC2B2AE3DU;
        private const ulong Prime64_1 = 0x9E3779B185EBCA87UL;
        private const ulong Prime64_2 = 0xC2B2AE3D27D4EB4FUL;
        private const ulong Prime64_3 = 0x165667B19E3779F9UL;
        private const ulong Prime64_4 = 0x85EBCA77C2B2AE63UL;
        private const ulong Prime64_5 = 0x27D4EB2F165667C5UL;
        private const ulong PrimeMx1 = 0x165667919E3779F9UL;
        private const ulong PrimeMx2 = 0x9FB21C651E98DF25UL;

        private static ReadOnlySpan<byte> DefaultSecret =>
        [
            0xb8, 0xfe, 0x6c, 0x39, 0x23, 0xa4, 0x4b, 0xbe, 0x7c, 0x01, 0x81, 0x2c, 0xf7, 0x21, 0xad, 0x1c,
            0xde, 0xd4, 0x6d, 0xe9, 0x83, 0x90, 0x97, 0xdb, 0x72, 0x40, 0xa4, 0xa4, 0xb7, 0xb3, 0x67, 0x1f,
            0xcb, 0x79, 0xe6, 0x4e, 0xcc, 0xc0, 0xe5, 0x78, 0x82, 0x5a, 0xd0, 0x7d, 0xcc, 0xff, 0x72, 0x21,
            0xb8, 0x08, 0x46, 0x74, 0xf7, 0x43, 0x24, 0x8e, 0xe0, 0x35, 0x90, 0xe6, 0x81, 0x3a, 0x26, 0x4c,
            0x3c, 0x28, 0x52, 0xbb, 0x91, 0xc3, 0x00, 0xcb, 0x88, 0xd0, 0x65, 0x8b, 0x1b, 0x53, 0x2e, 0xa3,
            0x71, 0x64, 0x48, 0x97, 0xa2, 0x0d, 0xf9, 0x4e, 0x38, 0x19, 0xef, 0x46, 0xa9, 0xde, 0xac, 0xd8,
            0xa8, 0xfa, 0x76, 0x3f, 0xe3, 0x9c, 0x34, 0x3f, 0xf9, 0xdc, 0xbb, 0xc7, 0xc7, 0x0b, 0x4f, 0x1d,
            0x8a, 0x51, 0xe0, 0x4b, 0xcd, 0xb4, 0x59, 0x31, 0xc8, 0x9f, 0x7e, 0xc9, 0xd9, 0x78, 0x73, 0x64,
            0xea, 0xc5, 0xac, 0x83, 0x34, 0xd3, 0xeb, 0xc3, 0xc5, 0x81, 0xa0, 0xff, 0xfa, 0x13, 0x63, 0xeb,
            0x17, 0x0d, 0xdd, 0x51, 0xb7, 0xf0, 0xda, 0x49, 0xd3, 0x16, 0x55, 0x26, 0x29, 0xd4, 0x68, 0x9e,
            0x2b, 0x16, 0xbe, 0x58, 0x7d, 0x47, 0xa1, 0xfc, 0x8f, 0xf8, 0xb8, 0xd1, 0x7a, 0xd0, 0x31, 0xce,
            0x45, 0xcb, 0x3a, 0x8f, 0x95, 0x16, 0x04, 0x28, 0xaf, 0xd7, 0xfb, 0xca, 0xbb, 0x4b, 0x40, 0x7e
        ];

        public static uint2 Hash64(void* input, long length)
        {
            ulong h = Hash64Internal((byte*)input, length, 0UL);
            return new uint2((uint)h, (uint)(h >> 32));
        }

        public static uint2 Hash64(void* input, long length, uint2 seed)
        {
            ulong s = seed.x | ((ulong)seed.y << 32);
            ulong h = Hash64Internal((byte*)input, length, s);
            return new uint2((uint)h, (uint)(h >> 32));
        }

        private static ulong Hash64Internal(byte* input, long length, ulong seed)
        {
            fixed (byte* secret = DefaultSecret)
            {
                if (length <= 16) return HashLen0To16(input, length, secret, seed);
                if (length <= 128) return HashLen17To128(input, length, secret, seed);
                if (length <= 240) return HashLen129To240(input, length, secret, seed);
                if (seed == 0UL) return HashLong(input, length, secret, SecretDefaultSize);

                byte* customSecret = stackalloc byte[SecretDefaultSize];
                InitCustomSecret(customSecret, secret, seed);
                return HashLong(input, length, customSecret, SecretDefaultSize);
            }
        }

        private static ulong HashLen0To16(byte* input, long length, byte* secret, ulong seed)
        {
            if (length > 8) return HashLen9To16(input, length, secret, seed);
            if (length >= 4) return HashLen4To8(input, length, secret, seed);
            if (length > 0) return HashLen1To3(input, length, secret, seed);
            return Avalanche64(seed ^ (Read64(secret + 56) ^ Read64(secret + 64)));
        }

        private static ulong HashLen1To3(byte* input, long length, byte* secret, ulong seed)
        {
            uint c1 = input[0];
            uint c2 = input[length >> 1];
            uint c3 = input[length - 1];
            uint combined = (c1 << 16) | (c2 << 24) | c3 | ((uint)length << 8);
            ulong bitflip = (Read32(secret) ^ Read32(secret + 4)) + seed;
            return Avalanche64(combined ^ bitflip);
        }

        private static ulong HashLen4To8(byte* input, long length, byte* secret, ulong seed)
        {
            seed ^= (ulong)Swap32((uint)seed) << 32;
            uint input1 = Read32(input);
            uint input2 = Read32(input + length - 4);
            ulong bitflip = (Read64(secret + 8) ^ Read64(secret + 16)) - seed;
            ulong input64 = input2 + ((ulong)input1 << 32);
            ulong keyed = input64 ^ bitflip;
            return Rrmxmx(keyed, (ulong)length);
        }

        private static ulong HashLen9To16(byte* input, long length, byte* secret, ulong seed)
        {
            ulong bitflip1 = (Read64(secret + 24) ^ Read64(secret + 32)) + seed;
            ulong bitflip2 = (Read64(secret + 40) ^ Read64(secret + 48)) - seed;
            ulong inputLo = Read64(input) ^ bitflip1;
            ulong inputHi = Read64(input + length - 8) ^ bitflip2;
            ulong acc = (ulong)length + Swap64(inputLo) + inputHi + Mul128Fold64(inputLo, inputHi);
            return Avalanche(acc);
        }

        private static ulong HashLen17To128(byte* input, long length, byte* secret, ulong seed)
        {
            ulong acc = (ulong)length * Prime64_1;
            if (length > 32)
            {
                if (length > 64)
                {
                    if (length > 96)
                    {
                        acc += Mix16B(input + 48, secret + 96, seed);
                        acc += Mix16B(input + length - 64, secret + 112, seed);
                    }
                    acc += Mix16B(input + 32, secret + 64, seed);
                    acc += Mix16B(input + length - 48, secret + 80, seed);
                }
                acc += Mix16B(input + 16, secret + 32, seed);
                acc += Mix16B(input + length - 32, secret + 48, seed);
            }
            acc += Mix16B(input, secret, seed);
            acc += Mix16B(input + length - 16, secret + 16, seed);
            return Avalanche(acc);
        }

        private static ulong HashLen129To240(byte* input, long length, byte* secret, ulong seed)
        {
            ulong acc = (ulong)length * Prime64_1;
            int nbRounds = (int)length / 16;
            for (int i = 0; i < 8; i++)
                acc += Mix16B(input + 16 * i, secret + 16 * i, seed);
            acc = Avalanche(acc);
            for (int i = 8; i < nbRounds; i++)
                acc += Mix16B(input + 16 * i, secret + 16 * (i - 8) + 3, seed);
            acc += Mix16B(input + length - 16, secret + SecretSizeMin - 17, seed);
            return Avalanche(acc);
        }

        private static ulong HashLong(byte* input, long length, byte* secret, int secretSize)
        {
            ulong* acc = stackalloc ulong[AccNb];
            acc[0] = Prime32_3;
            acc[1] = Prime64_1;
            acc[2] = Prime64_2;
            acc[3] = Prime64_3;
            acc[4] = Prime64_4;
            acc[5] = Prime32_2;
            acc[6] = Prime64_5;
            acc[7] = Prime32_1;

            int nbStripesPerBlock = (secretSize - StripeLen) / SecretConsumeRate;
            long blockLen = StripeLen * nbStripesPerBlock;
            long nbBlocks = (length - 1) / blockLen;

            for (long n = 0; n < nbBlocks; n++)
            {
                Accumulate(acc, input + n * blockLen, secret, nbStripesPerBlock);
                ScrambleAcc(acc, secret + secretSize - StripeLen);
            }

            long nbStripes = (length - 1 - blockLen * nbBlocks) / StripeLen;
            Accumulate(acc, input + nbBlocks * blockLen, secret, (int)nbStripes);

            byte* p = input + length - StripeLen;
            Accumulate512(acc, p, secret + secretSize - StripeLen - 7);

            return MergeAccs(acc, secret + 11, (ulong)length * Prime64_1);
        }

        private static void InitCustomSecret(byte* customSecret, byte* defaultSecret, ulong seed)
        {
            int nbRounds = SecretDefaultSize / 16;
            for (int i = 0; i < nbRounds; i++)
            {
                ulong lo = Read64(defaultSecret + 16 * i) + seed;
                ulong hi = Read64(defaultSecret + 16 * i + 8) - seed;
                Write64(customSecret + 16 * i, lo);
                Write64(customSecret + 16 * i + 8, hi);
            }
        }

        private static void Accumulate(ulong* acc, byte* input, byte* secret, int nbStripes)
        {
            for (int n = 0; n < nbStripes; n++)
                Accumulate512(acc, input + n * StripeLen, secret + n * SecretConsumeRate);
        }

        private static void Accumulate512(ulong* acc, byte* input, byte* secret)
        {
            for (int i = 0; i < AccNb; i++)
            {
                ulong dataVal = Read64(input + 8 * i);
                ulong dataKey = dataVal ^ Read64(secret + 8 * i);
                acc[i ^ 1] += dataVal;
                acc[i] += (dataKey & 0xFFFFFFFFUL) * (dataKey >> 32);
            }
        }

        private static void ScrambleAcc(ulong* acc, byte* secret)
        {
            for (int i = 0; i < AccNb; i++)
            {
                ulong key64 = Read64(secret + 8 * i);
                ulong acc64 = acc[i];
                acc64 = XorShift64(acc64, 47);
                acc64 ^= key64;
                acc64 *= Prime32_1;
                acc[i] = acc64;
            }
        }

        private static ulong MergeAccs(ulong* acc, byte* secret, ulong start)
        {
            ulong result = start;
            for (int i = 0; i < 4; i++)
                result += Mix2Accs(acc + 2 * i, secret + 16 * i);
            return Avalanche(result);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static ulong Mix2Accs(ulong* acc, byte* secret)
            => Mul128Fold64(acc[0] ^ Read64(secret), acc[1] ^ Read64(secret + 8));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static ulong Mix16B(byte* input, byte* secret, ulong seed)
        {
            ulong inputLo = Read64(input);
            ulong inputHi = Read64(input + 8);
            return Mul128Fold64(inputLo ^ (Read64(secret) + seed), inputHi ^ (Read64(secret + 8) - seed));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static ulong Mul128Fold64(ulong lhs, ulong rhs)
        {
            UInt128 product = (UInt128)lhs * rhs;
            return (ulong)product ^ (ulong)(product >> 64);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static ulong Rrmxmx(ulong h64, ulong len)
        {
            h64 ^= BitOperations.RotateLeft(h64, 49) ^ BitOperations.RotateLeft(h64, 24);
            h64 *= PrimeMx2;
            h64 ^= (h64 >> 35) + len;
            h64 *= PrimeMx2;
            return XorShift64(h64, 28);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static ulong Avalanche64(ulong h64)
        {
            h64 ^= h64 >> 33;
            h64 *= Prime64_2;
            h64 ^= h64 >> 29;
            h64 *= Prime64_3;
            return h64 ^ (h64 >> 32);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static ulong Avalanche(ulong h64)
        {
            h64 = XorShift64(h64, 37);
            h64 *= PrimeMx1;
            h64 = XorShift64(h64, 32);
            return h64;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static ulong XorShift64(ulong v, int shift) => v ^ (v >> shift);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static uint Swap32(uint x)
            => ((x << 24) & 0xFF000000U) | ((x << 8) & 0x00FF0000U) | ((x >> 8) & 0x0000FF00U) | ((x >> 24) & 0x000000FFU);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static ulong Swap64(ulong x)
            => System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(x);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static uint Read32(byte* p) => Unsafe.ReadUnaligned<uint>(p);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static ulong Read64(byte* p) => Unsafe.ReadUnaligned<ulong>(p);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void Write64(byte* p, ulong v) => Unsafe.WriteUnaligned(p, v);
    }
}
