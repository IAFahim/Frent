using System.Runtime.CompilerServices;

namespace Frent.Tests.Helpers;

internal static class Memory
{
    [ThreadStatic]
    private static long _bytesAllocated;

    public static void Record()
    {
        GC.Collect();
        _bytesAllocated = GC.GetAllocatedBytesForCurrentThread();
    }

    public static void AllocatedAtLeast(long bytes) =>
        Check(GC.GetAllocatedBytesForCurrentThread() - _bytesAllocated, bytes, long.MaxValue);

    public static void NotAllocated() =>
        Check(GC.GetAllocatedBytesForCurrentThread() - _bytesAllocated, 0, 0);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Check(long actual, long min, long max)
    {
        TestContext.WriteLine($"{TestContext.CurrentContext.Test.Name} Allocated: {actual}");
        Assert.That(actual, Is.InRange(min, max));
    }
}
