namespace Frent.Native.Tests;

internal sealed class SchedulerGraphAllocationTests : WorldTest
{
    private unsafe struct Record : ISystem
    {
        public int* Next;
        public int* Order;
        public void Update(ref SystemContext context) => Order[(*Next)++] = context.System.Index;
    }

    [Test]
    public unsafe void BuildAndRebuildKeepFifoOrderWithoutManagedGraphArrays()
    {
        using (var warm = new SystemScheduler())
        {
            warm.Add(default(Record), default);
            warm.Build();
        }
        int next = 0;
        int* order = stackalloc int[5];
        long memory = NativeAllocator.DefaultLiveBytes;
        using (var scheduler = new SystemScheduler())
        {
            var system = new Record { Next = &next, Order = order };
            var a = scheduler.Add(system, default);
            scheduler.Add(system, default(SystemDesc).After(a));
            var c = scheduler.Add(system, default);
            scheduler.Add(system, default(SystemDesc).After(c));
            long before = GC.GetAllocatedBytesForCurrentThread();
            scheduler.Build();
            long first = GC.GetAllocatedBytesForCurrentThread() - before;
            scheduler.Run(World, ScheduleOptions.Threads(1));
            Assert.That(new Span<int>(order, next).ToArray(), Is.EqualTo(new[] { 0, 2, 1, 3 }));
            Assert.That(scheduler.GetHandleForAll().IsCompleted, Is.True);

            scheduler.Add(system, default);
            next = 0;
            before = GC.GetAllocatedBytesForCurrentThread();
            scheduler.Build();
            long second = GC.GetAllocatedBytesForCurrentThread() - before;
            scheduler.Run(World, ScheduleOptions.Threads(1));
            Assert.That(new Span<int>(order, next).ToArray(), Is.EqualTo(new[] { 0, 2, 4, 1, 3 }));
            Assert.That(scheduler.GetHandleForAll().IsCompleted, Is.True);
            Assert.That((first, second), Is.EqualTo((0L, 0L)));
        }
        Assert.That(NativeAllocator.DefaultLiveBytes, Is.EqualTo(memory));
    }
}
