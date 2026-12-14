using Frent.Native;
using NUnit.Framework;

namespace Frent.Native.Tests;

internal static class Platform
{
    /// <summary>
    /// Skips a test that needs jobs or threads to run at the same time as the test thread. Single-threaded runtimes
    /// (WebAssembly without threads, like a Unity WebGL build) run every job on the calling thread instead.
    /// </summary>
    public static void RequireThreads()
    {
        if (!NativeJobs.IsMultithreaded)
            Assert.Ignore("needs worker threads; this runtime runs jobs on the calling thread");
    }
}
