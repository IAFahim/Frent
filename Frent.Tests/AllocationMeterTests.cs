using Frent.Tests.Helpers;

namespace Frent.Tests;

public class AllocationMeterTests
{
    [Test]
    public void EmptyIntervalAllocatesNothing()
    {
        Memory.Record();
        Memory.NotAllocated();
    }

    [Test]
    public void CountsAnEscapingAllocation()
    {
        Memory.Record();
        var bytes = new byte[128];
        Memory.AllocatedAtLeast(128);
        GC.KeepAlive(bytes);
    }
}
