using System.ComponentModel;
using Frent.Native;
using JobHandle = Unity.Jobs.JobHandle;

namespace Unity.Entities;

// These members are implemented by Frent's existing chunk generator.
public interface IJobEntity : Frent.Native.IJobEntity
{
    [EditorBrowsable(EditorBrowsableState.Never)]
    static abstract QueryDesc GetQueryDesc();
    [EditorBrowsable(EditorBrowsableState.Never)]
    void Run(NativeQuery query);
    [EditorBrowsable(EditorBrowsableState.Never)]
    static abstract SystemDesc GetSystemDesc();
    [EditorBrowsable(EditorBrowsableState.Never)]
    static abstract bool RequiresIndices { get; }
    [EditorBrowsable(EditorBrowsableState.Never)]
    void ValidateLookups(World world, bool parallel);
    [EditorBrowsable(EditorBrowsableState.Never)]
    Frent.Native.JobHandle Enqueue(NativeQuery query, in ComponentAccess access,
        Frent.Native.JobHandle dependency, ScheduleOptions options, IntPtr indices);
}

public static class IJobEntityExtensions
{
    public static void Run<T>(this T job) where T : unmanaged, IJobEntity
    {
        var world = SystemAPI.Current;
        world.CompleteJobs();
        job.ValidateLookups(world, false);
        var query = world.JobQuery<T>();
        world.ActiveQueries++;
        SystemAPI.Swap(null);
        try { job.Run(query); }
        finally
        {
            SystemAPI.Swap(world);
            world.ActiveQueries--;
        }
    }

    public static void Schedule<T>(this T job) where T : unmanaged, IJobEntity
    {
        var world = SystemAPI.Current;
        world.Dependency = world.Schedule(job, world.Dependency, ScheduleOptions.Threads(1));
    }

    public static void ScheduleParallel<T>(this T job) where T : unmanaged, IJobEntity
    {
        var world = SystemAPI.Current;
        world.Dependency = world.Schedule(job, world.Dependency, default);
    }

    public static JobHandle Schedule<T>(this T job, JobHandle dependsOn) where T : unmanaged, IJobEntity
        => SystemAPI.Current.Schedule(job, dependsOn, ScheduleOptions.Threads(1));

    public static JobHandle ScheduleParallel<T>(this T job, JobHandle dependsOn) where T : unmanaged, IJobEntity
        => SystemAPI.Current.Schedule(job, dependsOn, default);
}

public sealed partial class World
{
    private bool _pending;
    private IntPtr _indexBases;
    private int _indexCount;
    private NativeQuery _indexQuery;
    internal JobHandle Dependency;

    private static class Access<T> where T : unmanaged, IJobEntity
    {
        internal static readonly ComponentAccess Value = ComponentAccess.FromSystem(T.GetSystemDesc());
    }

    internal unsafe JobHandle Schedule<T>(T job, JobHandle dependency, ScheduleOptions options) where T : unmanaged, IJobEntity
    {
        if (ActiveQueries != 0)
            throw new InvalidOperationException("Finish the active query before scheduling a job.");

        job.ValidateLookups(this, options.MaxThreads != 1);
        NativeQuery query = JobQuery<T>();
        // Enabled masks must be up to date when computing prefix sums. Keep them alive until the workers join.
        if (T.RequiresIndices)
        {
            CompleteJobs();
            _indexQuery = query;
            _indexBases = (IntPtr)JobEntityRuntime.AllocEntityIndexBases(query, out _indexCount);
        }
        BufferVersion++;
        _pending = true;
        var previous = SystemAPI.Swap(null);
        try { return new(job.Enqueue(query, Access<T>.Value, dependency.Native, options, _indexBases)); }
        finally { SystemAPI.Swap(previous); }
    }

    internal unsafe void CompleteJobs()
    {
        if (!_pending) return;
        var previous = SystemAPI.Swap(null);
        try { _storage.CompleteAllJobs(); }
        finally
        {
            SystemAPI.Swap(previous);
            Dependency = default;
            _pending = false;
            if (_indexBases != IntPtr.Zero)
            {
                JobEntityRuntime.FreeEntityIndexBases(_indexQuery, (int*)_indexBases, _indexCount);
                _indexBases = IntPtr.Zero;
            }
        }
    }
}

[AttributeUsage(AttributeTargets.Struct, AllowMultiple = true)]
public sealed class WithAllAttribute : Attribute { public WithAllAttribute(params Type[] types) { } }
[AttributeUsage(AttributeTargets.Struct, AllowMultiple = true)]
public sealed class WithNoneAttribute : Attribute { public WithNoneAttribute(params Type[] types) { } }
[AttributeUsage(AttributeTargets.Struct, AllowMultiple = true)]
public sealed class WithAnyAttribute : Attribute { public WithAnyAttribute(params Type[] types) { } }
[AttributeUsage(AttributeTargets.Struct, AllowMultiple = true)]
public sealed class WithDisabledAttribute : Attribute { public WithDisabledAttribute(params Type[] types) { } }
[AttributeUsage(AttributeTargets.Struct, AllowMultiple = true)]
public sealed class WithPresentAttribute : Attribute { public WithPresentAttribute(params Type[] types) { } }
[AttributeUsage(AttributeTargets.Parameter)]
public sealed class EntityIndexInQuery : Attribute { }
[AttributeUsage(AttributeTargets.Parameter)]
public sealed class EntityIndexInChunk : Attribute { }
[AttributeUsage(AttributeTargets.Parameter)]
public sealed class ChunkIndexInQuery : Attribute { }
