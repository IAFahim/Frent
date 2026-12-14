using System;
using System.Threading;

namespace Frent.Native
{
    /// <summary>
    /// Whether this runtime can run work on other threads. Single-threaded WebAssembly (a Unity WebGL build without
    /// threads, .NET's browser-wasm/WASI default) cannot start a thread, and its thread pool only runs between frames, if
    /// at all. There every job and parallel loop runs on the calling thread: a scheduled job runs as soon as its
    /// dependencies are done, so its handle reads complete right away and nothing waits on a thread that never comes.
    /// </summary>
    internal static class ThreadSupport
    {
        private static int s_state; // 0 = not probed, 1 = threads work, 2 = single-threaded

        public static bool Available
        {
            get
            {
                int s = Volatile.Read(ref s_state);
                if (s == 0) s = Probe();
                return s == 1;
            }
        }

        /// <summary><see cref="Environment.ProcessorCount"/>, or 1 when no other thread can run.</summary>
        public static int ProcessorCount => Available ? Math.Max(1, Environment.ProcessorCount) : 1;

        public static void ForceSingleThreaded() => Volatile.Write(ref s_state, 2);

        /// <summary>Tests: 1 = threads, 2 = single-threaded, 0 = probe again. Returns the previous state.</summary>
        internal static int SetStateForTests(int state) => Interlocked.Exchange(ref s_state, state);

        private static int Probe()
        {
            int result = 2;
            try
            {
                int ran = 0;
                var t = new Thread(() => Volatile.Write(ref ran, 1)) { IsBackground = true, Name = "Frent.Native thread probe" };
                t.Start();
                // a runtime that accepts the thread but never runs it is single-threaded too
                if (t.Join(2000) && Volatile.Read(ref ran) == 1) result = 1;
            }
            catch (PlatformNotSupportedException) { }
            catch (NotSupportedException) { }
            catch (ThreadStartException) { }
            catch (OutOfMemoryException) { }
            Interlocked.CompareExchange(ref s_state, result, 0);
            return Volatile.Read(ref s_state);
        }
    }

    public static partial class NativeJobs
    {
        /// <summary>
        /// True when jobs and parallel loops can use worker threads. False on single-threaded WebAssembly (Unity WebGL
        /// without threading support) or after <see cref="UseSingleThread"/>; then everything runs on the calling thread
        /// and a scheduled job runs as soon as it is scheduled (its dependencies first).
        /// </summary>
        public static bool IsMultithreaded => ThreadSupport.Available;

        /// <summary>
        /// Runs every job, parallel loop and system on the calling thread from now on. Frent detects runtimes that cannot
        /// start threads by itself; call this at startup (before scheduling anything) where threads start but never run,
        /// or to debug with one thread.
        /// </summary>
        public static void UseSingleThread() => ThreadSupport.ForceSingleThreaded();
    }
}
