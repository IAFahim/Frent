using System;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using Unity.Mathematics;

namespace Frent.Native.Entities.Tests;

[TestFixture]
public class VectorLaneCompatibilityTests
{
    [Test]
    public void IndexedLanesPreserveLayoutAndRejectInvalidIndices()
    {
        Assert.That(Unsafe.SizeOf<bool4>(), Is.EqualTo(4));
        Assert.That(Unsafe.SizeOf<uint4>(), Is.EqualTo(16));
        var flags = new bool4(false, true, false, true);
        var values = new uint4(1u, 0x80000000u, 0xffffffffu, 4u);
        for (var lane = 0; lane < 4; lane++)
        {
            Assert.That(flags[lane], Is.EqualTo(lane % 2 == 1));
            flags[lane] = lane % 2 == 0;
            values[lane] ^= 0xffffffffu;
        }
        Assert.That(flags, Is.EqualTo(new bool4(true, false, true, false)));
        Assert.That(values, Is.EqualTo(new uint4(0xfffffffeu, 0x7fffffffu, 0, 0xfffffffbu)));
        foreach (int invalid in new[] { int.MinValue, -1, 4, int.MaxValue })
        {
            Assert.Throws<ArgumentException>(() => _ = flags[invalid]);
            Assert.Throws<ArgumentException>(() => flags[invalid] = false);
            Assert.Throws<ArgumentException>(() => _ = values[invalid]);
            Assert.Throws<ArgumentException>(() => values[invalid] = 0);
        }
        Assert.That(flags, Is.EqualTo(new bool4(true, false, true, false)));
        Assert.That(values, Is.EqualTo(new uint4(0xfffffffeu, 0x7fffffffu, 0, 0xfffffffbu)));
    }

    [Test]
    public void BooleanMasksAreComponentwiseForEveryPairAndScalar()
    {
        bool4 allTrue = true, allFalse = false;
        Assert.That(allTrue, Is.EqualTo(new bool4(true)));
        Assert.That(allFalse, Is.EqualTo(new bool4(false)));
        for (int am = 0; am < 16; am++)
        {
            var a = Mask(am);
            Assert.That(a & true, Is.EqualTo(a));
            Assert.That(true & a, Is.EqualTo(a));
            Assert.That(a | false, Is.EqualTo(a));
            Assert.That(false | a, Is.EqualTo(a));
            Assert.That(a & false, Is.EqualTo(allFalse));
            Assert.That(a | true, Is.EqualTo(allTrue));
            for (int bm = 0; bm < 16; bm++)
            {
                var b = Mask(bm);
                var and = a & b;
                var or = a | b;
                for (int lane = 0; lane < 4; lane++)
                {
                    bool av = (am & (1 << lane)) != 0;
                    bool bv = (bm & (1 << lane)) != 0;
                    Assert.That(and[lane], Is.EqualTo(av & bv));
                    Assert.That(or[lane], Is.EqualTo(av | bv));
                }
            }
        }
    }

    [Test]
    public void UnsignedOperationsMatchWrappingScalarOracleAndBroadcast()
    {
        var rng = new System.Random(0x5147);
        uint[] edges = { 0u, 1u, 2u, 0x7fffffffu, 0x80000000u, 0xfffffffeu, uint.MaxValue, 0xdeadbeefu };
        int[] shifts = { -1, 0, 1, 15, 31, 32, 33, 63 };
        for (int i = 0; i < 1024; i++)
        {
            uint At(int offset) => i < edges.Length ? edges[(i + offset) % edges.Length] : (uint)rng.NextInt64(0, 1L << 32);
            var a = new uint4(At(0), At(1), At(2), At(3));
            var b = new uint4(At(4), At(5), a.z, At(6));
            uint scalar = i % 2 == 0 ? a.y : At(7);
            uint4 scalarVector = scalar;
            int shift = shifts[i % shifts.Length];
            uint4 product, rightProduct, leftProduct;
            checked
            {
                product = a * b;
                rightProduct = a * scalar;
                leftProduct = scalar * a;
            }
            var xor = a ^ b;
            var rightXor = a ^ scalar;
            var leftXor = scalar ^ a;
            var shifted = a >> shift;
            var eq = a == b;
            var neq = a != b;
            var rightEq = a == scalar;
            var rightNeq = a != scalar;
            var leftEq = scalar == a;
            var leftNeq = scalar != a;
            for (int lane = 0; lane < 4; lane++)
            {
                uint x = a[lane], y = b[lane];
                Assert.That(scalarVector[lane], Is.EqualTo(scalar));
                Assert.That(product[lane], Is.EqualTo(unchecked(x * y)));
                Assert.That(rightProduct[lane], Is.EqualTo(unchecked(x * scalar)));
                Assert.That(leftProduct[lane], Is.EqualTo(unchecked(scalar * x)));
                Assert.That(xor[lane], Is.EqualTo(x ^ y));
                Assert.That(rightXor[lane], Is.EqualTo(x ^ scalar));
                Assert.That(leftXor[lane], Is.EqualTo(scalar ^ x));
                Assert.That(shifted[lane], Is.EqualTo(x >> shift));
                Assert.That(eq[lane], Is.EqualTo(x == y));
                Assert.That(neq[lane], Is.EqualTo(x != y));
                Assert.That(rightEq[lane], Is.EqualTo(x == scalar));
                Assert.That(rightNeq[lane], Is.EqualTo(x != scalar));
                Assert.That(leftEq[lane], Is.EqualTo(scalar == x));
                Assert.That(leftNeq[lane], Is.EqualTo(scalar != x));
            }
        }
    }

    [Test]
    public void UnsignedSelectUsesEveryMaskWithoutFloatConversion()
    {
        var a = new uint4(0xffffffffu, 0x80000001u, 0x01000001u, 0xabcdef01u);
        var b = new uint4(0xfffffffeu, 0x80000002u, 0x01000002u, 0xabcdef02u);
        for (int mask = 0; mask < 16; mask++)
        {
            var result = math.select(a, b, Mask(mask));
            for (int lane = 0; lane < 4; lane++)
                Assert.That(result[lane], Is.EqualTo((mask & (1 << lane)) != 0 ? b[lane] : a[lane]));
        }
    }

    [Test]
    public void AsInt3PreservesRawFloatBitsIncludingZerosAndNaNPayloads()
    {
        int[] known = {
            0, int.MinValue, 1, unchecked((int)0x80000001), 0x007fffff, 0x00800000,
            0x3f800000, unchecked((int)0xbf800000), 0x7f7fffff, unchecked((int)0xff7fffff),
            0x7f800000, unchecked((int)0xff800000), 0x7fc00001, unchecked((int)0xffc12345), 0x7f812345
        };
        var rng = new System.Random(0x1249);
        for (int i = 0; i < 1024; i++)
        {
            int Raw(int offset) => i < known.Length ? known[(i + offset) % known.Length] : unchecked((int)rng.NextInt64(0, 1L << 32));
            int x = Raw(0), y = Raw(1), z = Raw(2);
            var f = new float3(BitConverter.Int32BitsToSingle(x), BitConverter.Int32BitsToSingle(y), BitConverter.Int32BitsToSingle(z));
            var bits = math.asint(f);
            Assert.That(bits, Is.EqualTo(new int3(x, y, z)));
        }
        var positiveZero = new float3(0f, 0f, BitConverter.Int32BitsToSingle(0x7fc00001));
        var negativeZero = new float3(0f, BitConverter.Int32BitsToSingle(int.MinValue), BitConverter.Int32BitsToSingle(0x7fc00002));
        Assert.That(math.all(math.asint(positiveZero) == math.asint(negativeZero)), Is.False);
    }

    private static bool4 Mask(int m) => new bool4((m & 1) != 0, (m & 2) != 0, (m & 4) != 0, (m & 8) != 0);
}
