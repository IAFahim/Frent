#if !NETCOREAPP3_0_OR_GREATER
using System.Threading;

namespace Frent.Native
{
    /// <summary>Work that <see cref="BackgroundThreads"/> runs.</summary>
    internal interface IBackgroundWork
    {
        void RunBackground();
    }

    /// <summary>
    /// netstandard2.1 stand-in for <c>ThreadPool.UnsafeQueueUserWorkItem(IThreadPoolWorkItem)</c>, which that target lacks:
    /// its <c>WaitCallback</c> overload allocates a work item per call. Posting here stores the item in a ring and wakes a
    /// parked background thread, which allocates nothing once the threads exist.
    /// <para>
    /// <see cref="BaseThreads"/> threads start with the first post. Like the .NET thread pool, a watchdog adds a thread when
    /// work has waited for a few milliseconds with no thread free and none taking work (for example every thread is blocked
    /// on something that queued work must do), up to <see cref="MaxThreads"/>; threads never exit.
    /// </para>
    /// </summary>
    internal static class BackgroundThreads
    {
        private const int MaxThreads = 128;
        private const int WatchMilliseconds = 3;
        private static readonly int BaseThreads = System.Math.Max(2, System.Environment.ProcessorCount);
        private static readonly object s_lock = new object();
        private static readonly object s_watch = new object();
        private static IBackgroundWork?[] s_ring = new IBackgroundWork?[256];
        private static int s_head, s_count, s_idle, s_threads;
        private static long s_taken;
        private static bool s_watchWanted, s_started;

        public static void Post(IBackgroundWork item)
        {
            bool needWatch = false, start = false;
            lock (s_lock)
            {
                if (s_count == s_ring.Length) Grow();
                int tail = s_head + s_count;
                if (tail >= s_ring.Length) tail -= s_ring.Length;
                s_ring[tail] = item;
                s_count++;
                if (!s_started) { s_started = true; start = true; }
                else if (s_idle > 0)
                {
                    s_idle--;
                    Monitor.Pulse(s_lock);
                }
                else needWatch = true;
            }
            if (start)
            {
                for (int i = 0; i < BaseThreads; i++) StartThread();
                var watchdog = new Thread(Watch) { IsBackground = true, Name = "Frent.Native background watch" };
                watchdog.Start();
            }
            else if (needWatch)
            {
                lock (s_watch)
                {
                    s_watchWanted = true;
                    Monitor.Pulse(s_watch);
                }
            }
        }

        private static void Grow()
        {
            var ring = new IBackgroundWork?[s_ring.Length * 2];
            for (int i = 0; i < s_count; i++)
            {
                int at = s_head + i;
                if (at >= s_ring.Length) at -= s_ring.Length;
                ring[i] = s_ring[at];
            }
            s_ring = ring;
            s_head = 0;
        }

        private static void StartThread()
        {
            lock (s_lock) s_threads++;
            var t = new Thread(Loop) { IsBackground = true, Name = "Frent.Native background" };
            t.Start();
        }

        private static void Loop()
        {
            while (true)
            {
                IBackgroundWork item;
                lock (s_lock)
                {
                    while (s_count == 0)
                    {
                        s_idle++;
                        Monitor.Wait(s_lock); // the poster took this thread off s_idle when it pulsed
                    }
                    item = s_ring[s_head]!;
                    s_ring[s_head] = null;
                    s_head = s_head + 1 == s_ring.Length ? 0 : s_head + 1;
                    s_count--;
                    s_taken++;
                }
                item.RunBackground();
            }
        }

        private static void Watch()
        {
            while (true)
            {
                lock (s_watch)
                {
                    while (!s_watchWanted) Monitor.Wait(s_watch);
                    s_watchWanted = false;
                }
                long seen;
                lock (s_lock) seen = s_taken;
                while (true)
                {
                    Thread.Sleep(WatchMilliseconds);
                    bool add = false;
                    lock (s_lock)
                    {
                        if (s_count == 0) break;
                        add = s_idle == 0 && s_taken == seen && s_threads < MaxThreads;
                        seen = s_taken;
                    }
                    if (add) StartThread();
                }
            }
        }
    }
}
#endif
