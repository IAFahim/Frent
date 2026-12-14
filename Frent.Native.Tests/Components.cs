using System.Runtime.InteropServices;

namespace Frent.Native.Tests;

public struct Position { public float X, Y, Z; public Position(float x, float y, float z) { X = x; Y = y; Z = z; } }
public struct Velocity { public float X, Y, Z; public Velocity(float x, float y, float z) { X = x; Y = y; Z = z; } }
public struct Rotation { public float X, Y, Z, W; }
public struct Health { public int Value; public Health(int v) => Value = v; }
public struct Counter { public int Visits; }
public struct ByteComp { public byte B; }
public struct LongComp { public long L; }
public struct DoubleComp { public double D; }
public struct Mat4 { public float M00, M01, M02, M03, M10, M11, M12, M13, M20, M21, M22, M23, M30, M31, M32, M33; }
[StructLayout(LayoutKind.Sequential, Size = 100)] public struct Odd100 { public int First; }
public struct TagA { }
public struct TagB { }
public struct TagC { }
public struct C0 { public int V; }
public struct C1 { public int V; }
public struct C2 { public long V; }
public struct C3 { public short V; }
public struct C4 { public double V; }
public struct C5 { public int A, B, C; }
public struct C6 { public byte V; }
public struct C7 { public float V; }

public abstract class WorldTest
{
    protected NativeWorld World;
    private long _liveBefore;

    [SetUp]
    public void BaseSetUp()
    {
        // touch types so registration happens before measuring
        _ = ComponentType<Position>.Value;
        _liveBefore = NativeAllocator.DefaultLiveBytes;
        World = NativeWorld.Create();
    }

    [TearDown]
    public void BaseTearDown()
    {
        if (World.IsCreated) World.Dispose();
        Assert.That(NativeAllocator.DefaultLiveBytes, Is.EqualTo(_liveBefore), "native memory leaked by the test");
    }
}
