namespace Unity.Burst
{
    // Unity consumes this hint. The standalone build uses the .NET compiler.
    [AttributeUsage(AttributeTargets.Struct | AttributeTargets.Method)]
    public sealed class BurstCompileAttribute : Attribute { }
}

namespace Unity.Core
{
    public readonly struct TimeData(double elapsedTime, float deltaTime)
    {
        public readonly double ElapsedTime = elapsedTime;
        public readonly float DeltaTime = deltaTime;
    }
}

namespace Unity.Jobs
{
    public readonly struct JobHandle
    {
        internal readonly Frent.Native.JobHandle Native;
        internal JobHandle(Frent.Native.JobHandle native) => Native = native;
        public bool IsCompleted => Native.IsCompleted;
        public void Complete()
        {
            var previous = Entities.SystemAPI.Swap(null);
            try { Native.Complete(); }
            finally { Entities.SystemAPI.Swap(previous); }
        }
        public static JobHandle CombineDependencies(JobHandle a, JobHandle b)
            => new(Frent.Native.JobHandle.CombineDependencies(a.Native, b.Native));
        public static JobHandle CombineDependencies(JobHandle a, JobHandle b, JobHandle c)
            => new(Frent.Native.JobHandle.CombineDependencies(a.Native, b.Native, c.Native));
    }
}

namespace Unity.Collections
{
    public enum Allocator { Temp, TempJob, Persistent }

    [AttributeUsage(AttributeTargets.Field)]
    public sealed class ReadOnlyAttribute : Attribute { }
}
