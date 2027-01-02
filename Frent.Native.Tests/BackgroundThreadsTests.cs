#if NATIVE_NETSTANDARD
using Frent.Native;
using System.Runtime.CompilerServices;

namespace Frent.Native.Tests;

/// <summary>The netstandard2.1 stand-in for the thread pool's allocation-free work items.</summary>
public class BackgroundThreadsTests
{
    private sealed class Rendezvous : IBackgroundWork
    {
        public CountdownEvent All = null!;
        public void RunBackground()
        {
            All.Signal();
            All.Wait(TimeSpan.FromSeconds(20)); // every item has to be running at once to get past this
        }
    }

    private sealed class Counter : IBackgroundWork
    {
        public int Runs;
        public void RunBackground() => Interlocked.Increment(ref Runs);
    }

    [Test]
    public void Adds_threads_when_every_thread_is_blocked()
    {
        int n = Math.Max(2, Environment.ProcessorCount) + 3;
        var all = new CountdownEvent(n);
        var items = new Rendezvous[n];
        for (int i = 0; i < n; i++) items[i] = new Rendezvous { All = all };
        foreach (var item in items) BackgroundThreads.Post(item);
        Assert.That(all.Wait(TimeSpan.FromSeconds(15)), Is.True, "items queued behind blocked threads never ran");
    }

    [Test]
    public void Runs_every_post_past_the_ring_size()
    {
        var c = new Counter();
        for (int i = 0; i < 5000; i++) BackgroundThreads.Post(c);
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (Volatile.Read(ref c.Runs) < 5000 && DateTime.UtcNow < deadline) Thread.Sleep(1);
        Assert.That(Volatile.Read(ref c.Runs), Is.EqualTo(5000));
    }

    [Test]
    public void Posting_does_not_allocate_once_threads_run()
    {
        var c = new Counter();
        for (int i = 0; i < 64; i++) BackgroundThreads.Post(c); // starts the threads and grows nothing further
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 64; i++) BackgroundThreads.Post(c);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        AssertZeroBytes(bytes);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AssertZeroBytes(long bytes) => Assert.That(bytes, Is.EqualTo(0));
}
#endif
