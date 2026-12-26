// What Frent.Native needs to know of Unity's Burst package to compile against it. This assembly has Burst's name and never
// ships: in a Unity project the real Unity.Burst takes its place. The bodies let the build for Unity run on plain .NET too,
// so that Frent.Native.Tests can test it (dotnet test Frent.Native.Tests -p:FrentBurst=true).
using System;
using System.Runtime.InteropServices;

namespace Unity.Burst
{
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Property)]
    public class BurstDiscardAttribute : Attribute
    {
    }

    public readonly unsafe struct SharedStatic<T> where T : struct
    {
        private readonly void* _data;

        private SharedStatic(void* data) => _data = data;

        public ref T Data => ref MemoryMarshal.GetReference(new Span<T>(_data, 1));

        public static SharedStatic<T> GetOrCreate<TContext>(uint alignment = 0) => new SharedStatic<T>(Memory<TContext>.Data);

        private static class Memory<TContext>
        {
            public static readonly void* Data = Allocate();

            private static void* Allocate()
            {
                int size = Marshal.SizeOf<T>();
                var data = (byte*)Marshal.AllocHGlobal(size);
                new Span<byte>(data, size).Clear();
                return data;
            }
        }
    }
}

namespace Unity.Burst.Intrinsics
{
    public static class Common
    {
        public static void Pause() => System.Threading.Thread.SpinWait(1);
    }
}
