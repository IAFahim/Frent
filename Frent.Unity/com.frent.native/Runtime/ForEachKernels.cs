// Written by Frent.Unity/tools/gen_foreach.py: change that script, not this file.
using System.ComponentModel;
using Unity.Burst;
using Unity.Jobs;

namespace Frent.Native.UnityBridge
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    // Burst turns the row loop of ForEachJob into vector code when Execute works on plain numbers. It does not when
    // Execute has an `if` or uses Unity's float3. Frent.Native.Generator writes such a job's arithmetic as a loop that
    // Burst does vectorize (an IForEachKernel) and registers it, and the schedule methods then run that loop inside a
    // ForEachKernelJob. Your job struct and the call stay as they are, and without the generator nothing changes.

    /// <summary>Generated: the row loop of <typeparamref name="TJob"/> for Burst.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public unsafe interface IForEachKernel<TJob, T1>
        where TJob : unmanaged, IForEach<T1>
        where T1 : unmanaged
    {
        /// <summary>Handles rows from the first on and returns how many; the rest go through <c>Execute</c>.</summary>
        int Rows([NoAlias] ref TJob job, [NoAlias] T1* rows1, int rowCount);
    }

    /// <summary>The kernel of a job without one: every row goes through <c>Execute</c>.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public unsafe struct NoForEachKernel<TJob, T1> : IForEachKernel<TJob, T1>
        where TJob : unmanaged, IForEach<T1>
        where T1 : unmanaged
    {
        public int Rows([NoAlias] ref TJob job, [NoAlias] T1* rows1, int rowCount) => 0;
    }

    /// <summary><see cref="ForEachJob{TJob, T1}"/> with a generated kernel; the schedule methods pick it by themselves.</summary>
    [BurstCompile]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public struct ForEachKernelJob<TJob, TKernel, T1> : IJobParallelFor
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        , IFrentSafetyJob
#endif
        where TJob : unmanaged, IForEach<T1>
        where TKernel : unmanaged, IForEachKernel<TJob, T1>
        where T1 : unmanaged
    {
        public ForEachJob<TJob, T1> Loop;
#if ENABLE_UNITY_COLLECTIONS_CHECKS

        void IFrentSafetyJob.SetSafety(in FrentJobSafetySlots slots) => Loop.Safety = slots;
#endif

        public void Execute(int batchIndex) => Loop.Execute<TKernel>(batchIndex);
    }

    /// <summary>How a job of these types with a kernel starts; null for the others.</summary>
    static class ForEachKernelOf<TJob, T1>
        where TJob : unmanaged, IForEach<T1>
        where T1 : unmanaged
    {
        public delegate JobHandle StartDelegate(in ForEachJob<TJob, T1> loop, ref JobPayload payload, in FrentJobStart start);

        [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // registered again only when the code is loaded again
        public static StartDelegate Start;
    }

    /// <summary>Generated: the row loop of <typeparamref name="TJob"/> for Burst.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public unsafe interface IForEachKernel<TJob, T1, T2>
        where TJob : unmanaged, IForEach<T1, T2>
        where T1 : unmanaged
        where T2 : unmanaged
    {
        /// <summary>Handles rows from the first on and returns how many; the rest go through <c>Execute</c>.</summary>
        int Rows([NoAlias] ref TJob job, [NoAlias] T1* rows1, [NoAlias] T2* rows2, int rowCount);
    }

    /// <summary>The kernel of a job without one: every row goes through <c>Execute</c>.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public unsafe struct NoForEachKernel<TJob, T1, T2> : IForEachKernel<TJob, T1, T2>
        where TJob : unmanaged, IForEach<T1, T2>
        where T1 : unmanaged
        where T2 : unmanaged
    {
        public int Rows([NoAlias] ref TJob job, [NoAlias] T1* rows1, [NoAlias] T2* rows2, int rowCount) => 0;
    }

    /// <summary><see cref="ForEachJob{TJob, T1, T2}"/> with a generated kernel; the schedule methods pick it by themselves.</summary>
    [BurstCompile]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public struct ForEachKernelJob<TJob, TKernel, T1, T2> : IJobParallelFor
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        , IFrentSafetyJob
#endif
        where TJob : unmanaged, IForEach<T1, T2>
        where TKernel : unmanaged, IForEachKernel<TJob, T1, T2>
        where T1 : unmanaged
        where T2 : unmanaged
    {
        public ForEachJob<TJob, T1, T2> Loop;
#if ENABLE_UNITY_COLLECTIONS_CHECKS

        void IFrentSafetyJob.SetSafety(in FrentJobSafetySlots slots) => Loop.Safety = slots;
#endif

        public void Execute(int batchIndex) => Loop.Execute<TKernel>(batchIndex);
    }

    /// <summary>How a job of these types with a kernel starts; null for the others.</summary>
    static class ForEachKernelOf<TJob, T1, T2>
        where TJob : unmanaged, IForEach<T1, T2>
        where T1 : unmanaged
        where T2 : unmanaged
    {
        public delegate JobHandle StartDelegate(in ForEachJob<TJob, T1, T2> loop, ref JobPayload payload, in FrentJobStart start);

        [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // registered again only when the code is loaded again
        public static StartDelegate Start;
    }

    /// <summary>Generated: the row loop of <typeparamref name="TJob"/> for Burst.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public unsafe interface IForEachKernel<TJob, T1, T2, T3>
        where TJob : unmanaged, IForEach<T1, T2, T3>
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
    {
        /// <summary>Handles rows from the first on and returns how many; the rest go through <c>Execute</c>.</summary>
        int Rows([NoAlias] ref TJob job, [NoAlias] T1* rows1, [NoAlias] T2* rows2, [NoAlias] T3* rows3, int rowCount);
    }

    /// <summary>The kernel of a job without one: every row goes through <c>Execute</c>.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public unsafe struct NoForEachKernel<TJob, T1, T2, T3> : IForEachKernel<TJob, T1, T2, T3>
        where TJob : unmanaged, IForEach<T1, T2, T3>
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
    {
        public int Rows([NoAlias] ref TJob job, [NoAlias] T1* rows1, [NoAlias] T2* rows2, [NoAlias] T3* rows3, int rowCount) => 0;
    }

    /// <summary><see cref="ForEachJob{TJob, T1, T2, T3}"/> with a generated kernel; the schedule methods pick it by themselves.</summary>
    [BurstCompile]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public struct ForEachKernelJob<TJob, TKernel, T1, T2, T3> : IJobParallelFor
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        , IFrentSafetyJob
#endif
        where TJob : unmanaged, IForEach<T1, T2, T3>
        where TKernel : unmanaged, IForEachKernel<TJob, T1, T2, T3>
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
    {
        public ForEachJob<TJob, T1, T2, T3> Loop;
#if ENABLE_UNITY_COLLECTIONS_CHECKS

        void IFrentSafetyJob.SetSafety(in FrentJobSafetySlots slots) => Loop.Safety = slots;
#endif

        public void Execute(int batchIndex) => Loop.Execute<TKernel>(batchIndex);
    }

    /// <summary>How a job of these types with a kernel starts; null for the others.</summary>
    static class ForEachKernelOf<TJob, T1, T2, T3>
        where TJob : unmanaged, IForEach<T1, T2, T3>
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
    {
        public delegate JobHandle StartDelegate(in ForEachJob<TJob, T1, T2, T3> loop, ref JobPayload payload, in FrentJobStart start);

        [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // registered again only when the code is loaded again
        public static StartDelegate Start;
    }

    /// <summary>Generated: the row loop of <typeparamref name="TJob"/> for Burst.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public unsafe interface IForEachKernel<TJob, T1, T2, T3, T4>
        where TJob : unmanaged, IForEach<T1, T2, T3, T4>
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
        where T4 : unmanaged
    {
        /// <summary>Handles rows from the first on and returns how many; the rest go through <c>Execute</c>.</summary>
        int Rows([NoAlias] ref TJob job, [NoAlias] T1* rows1, [NoAlias] T2* rows2, [NoAlias] T3* rows3, [NoAlias] T4* rows4, int rowCount);
    }

    /// <summary>The kernel of a job without one: every row goes through <c>Execute</c>.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public unsafe struct NoForEachKernel<TJob, T1, T2, T3, T4> : IForEachKernel<TJob, T1, T2, T3, T4>
        where TJob : unmanaged, IForEach<T1, T2, T3, T4>
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
        where T4 : unmanaged
    {
        public int Rows([NoAlias] ref TJob job, [NoAlias] T1* rows1, [NoAlias] T2* rows2, [NoAlias] T3* rows3, [NoAlias] T4* rows4, int rowCount) => 0;
    }

    /// <summary><see cref="ForEachJob{TJob, T1, T2, T3, T4}"/> with a generated kernel; the schedule methods pick it by themselves.</summary>
    [BurstCompile]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public struct ForEachKernelJob<TJob, TKernel, T1, T2, T3, T4> : IJobParallelFor
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        , IFrentSafetyJob
#endif
        where TJob : unmanaged, IForEach<T1, T2, T3, T4>
        where TKernel : unmanaged, IForEachKernel<TJob, T1, T2, T3, T4>
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
        where T4 : unmanaged
    {
        public ForEachJob<TJob, T1, T2, T3, T4> Loop;
#if ENABLE_UNITY_COLLECTIONS_CHECKS

        void IFrentSafetyJob.SetSafety(in FrentJobSafetySlots slots) => Loop.Safety = slots;
#endif

        public void Execute(int batchIndex) => Loop.Execute<TKernel>(batchIndex);
    }

    /// <summary>How a job of these types with a kernel starts; null for the others.</summary>
    static class ForEachKernelOf<TJob, T1, T2, T3, T4>
        where TJob : unmanaged, IForEach<T1, T2, T3, T4>
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
        where T4 : unmanaged
    {
        public delegate JobHandle StartDelegate(in ForEachJob<TJob, T1, T2, T3, T4> loop, ref JobPayload payload, in FrentJobStart start);

        [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // registered again only when the code is loaded again
        public static StartDelegate Start;
    }

    /// <summary>Generated: the row loop of <typeparamref name="TJob"/> for Burst.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public unsafe interface IForEachKernel<TJob, T1, T2, T3, T4, T5>
        where TJob : unmanaged, IForEach<T1, T2, T3, T4, T5>
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
        where T4 : unmanaged
        where T5 : unmanaged
    {
        /// <summary>Handles rows from the first on and returns how many; the rest go through <c>Execute</c>.</summary>
        int Rows([NoAlias] ref TJob job, [NoAlias] T1* rows1, [NoAlias] T2* rows2, [NoAlias] T3* rows3, [NoAlias] T4* rows4, [NoAlias] T5* rows5, int rowCount);
    }

    /// <summary>The kernel of a job without one: every row goes through <c>Execute</c>.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public unsafe struct NoForEachKernel<TJob, T1, T2, T3, T4, T5> : IForEachKernel<TJob, T1, T2, T3, T4, T5>
        where TJob : unmanaged, IForEach<T1, T2, T3, T4, T5>
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
        where T4 : unmanaged
        where T5 : unmanaged
    {
        public int Rows([NoAlias] ref TJob job, [NoAlias] T1* rows1, [NoAlias] T2* rows2, [NoAlias] T3* rows3, [NoAlias] T4* rows4, [NoAlias] T5* rows5, int rowCount) => 0;
    }

    /// <summary><see cref="ForEachJob{TJob, T1, T2, T3, T4, T5}"/> with a generated kernel; the schedule methods pick it by themselves.</summary>
    [BurstCompile]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public struct ForEachKernelJob<TJob, TKernel, T1, T2, T3, T4, T5> : IJobParallelFor
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        , IFrentSafetyJob
#endif
        where TJob : unmanaged, IForEach<T1, T2, T3, T4, T5>
        where TKernel : unmanaged, IForEachKernel<TJob, T1, T2, T3, T4, T5>
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
        where T4 : unmanaged
        where T5 : unmanaged
    {
        public ForEachJob<TJob, T1, T2, T3, T4, T5> Loop;
#if ENABLE_UNITY_COLLECTIONS_CHECKS

        void IFrentSafetyJob.SetSafety(in FrentJobSafetySlots slots) => Loop.Safety = slots;
#endif

        public void Execute(int batchIndex) => Loop.Execute<TKernel>(batchIndex);
    }

    /// <summary>How a job of these types with a kernel starts; null for the others.</summary>
    static class ForEachKernelOf<TJob, T1, T2, T3, T4, T5>
        where TJob : unmanaged, IForEach<T1, T2, T3, T4, T5>
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
        where T4 : unmanaged
        where T5 : unmanaged
    {
        public delegate JobHandle StartDelegate(in ForEachJob<TJob, T1, T2, T3, T4, T5> loop, ref JobPayload payload, in FrentJobStart start);

        [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // registered again only when the code is loaded again
        public static StartDelegate Start;
    }

    /// <summary>Generated: the row loop of <typeparamref name="TJob"/> for Burst.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public unsafe interface IForEachKernel<TJob, T1, T2, T3, T4, T5, T6>
        where TJob : unmanaged, IForEach<T1, T2, T3, T4, T5, T6>
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
        where T4 : unmanaged
        where T5 : unmanaged
        where T6 : unmanaged
    {
        /// <summary>Handles rows from the first on and returns how many; the rest go through <c>Execute</c>.</summary>
        int Rows([NoAlias] ref TJob job, [NoAlias] T1* rows1, [NoAlias] T2* rows2, [NoAlias] T3* rows3, [NoAlias] T4* rows4, [NoAlias] T5* rows5, [NoAlias] T6* rows6, int rowCount);
    }

    /// <summary>The kernel of a job without one: every row goes through <c>Execute</c>.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public unsafe struct NoForEachKernel<TJob, T1, T2, T3, T4, T5, T6> : IForEachKernel<TJob, T1, T2, T3, T4, T5, T6>
        where TJob : unmanaged, IForEach<T1, T2, T3, T4, T5, T6>
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
        where T4 : unmanaged
        where T5 : unmanaged
        where T6 : unmanaged
    {
        public int Rows([NoAlias] ref TJob job, [NoAlias] T1* rows1, [NoAlias] T2* rows2, [NoAlias] T3* rows3, [NoAlias] T4* rows4, [NoAlias] T5* rows5, [NoAlias] T6* rows6, int rowCount) => 0;
    }

    /// <summary><see cref="ForEachJob{TJob, T1, T2, T3, T4, T5, T6}"/> with a generated kernel; the schedule methods pick it by themselves.</summary>
    [BurstCompile]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public struct ForEachKernelJob<TJob, TKernel, T1, T2, T3, T4, T5, T6> : IJobParallelFor
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        , IFrentSafetyJob
#endif
        where TJob : unmanaged, IForEach<T1, T2, T3, T4, T5, T6>
        where TKernel : unmanaged, IForEachKernel<TJob, T1, T2, T3, T4, T5, T6>
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
        where T4 : unmanaged
        where T5 : unmanaged
        where T6 : unmanaged
    {
        public ForEachJob<TJob, T1, T2, T3, T4, T5, T6> Loop;
#if ENABLE_UNITY_COLLECTIONS_CHECKS

        void IFrentSafetyJob.SetSafety(in FrentJobSafetySlots slots) => Loop.Safety = slots;
#endif

        public void Execute(int batchIndex) => Loop.Execute<TKernel>(batchIndex);
    }

    /// <summary>How a job of these types with a kernel starts; null for the others.</summary>
    static class ForEachKernelOf<TJob, T1, T2, T3, T4, T5, T6>
        where TJob : unmanaged, IForEach<T1, T2, T3, T4, T5, T6>
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
        where T4 : unmanaged
        where T5 : unmanaged
        where T6 : unmanaged
    {
        public delegate JobHandle StartDelegate(in ForEachJob<TJob, T1, T2, T3, T4, T5, T6> loop, ref JobPayload payload, in FrentJobStart start);

        [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // registered again only when the code is loaded again
        public static StartDelegate Start;
    }

    /// <summary>Where Frent.Native.Generator registers the loops it wrote for Burst.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static class BurstForEachKernels
    {
        /// <summary>Makes a <typeparamref name="TJob"/> run <typeparamref name="TKernel"/>. Called by generated code when the project loads.</summary>
        public static void Register<TJob, TKernel, T1>()
            where TJob : unmanaged, IForEach<T1>
            where TKernel : unmanaged, IForEachKernel<TJob, T1>
            where T1 : unmanaged
            => ForEachKernelOf<TJob, T1>.Start = (in ForEachJob<TJob, T1> loop, ref JobPayload payload, in FrentJobStart start)
                => NativeQueryJobExtensions.Start(new ForEachKernelJob<TJob, TKernel, T1> { Loop = loop }, ref payload, in start);

        /// <summary>Makes a <typeparamref name="TJob"/> run <typeparamref name="TKernel"/>. Called by generated code when the project loads.</summary>
        public static void Register<TJob, TKernel, T1, T2>()
            where TJob : unmanaged, IForEach<T1, T2>
            where TKernel : unmanaged, IForEachKernel<TJob, T1, T2>
            where T1 : unmanaged
            where T2 : unmanaged
            => ForEachKernelOf<TJob, T1, T2>.Start = (in ForEachJob<TJob, T1, T2> loop, ref JobPayload payload, in FrentJobStart start)
                => NativeQueryJobExtensions.Start(new ForEachKernelJob<TJob, TKernel, T1, T2> { Loop = loop }, ref payload, in start);

        /// <summary>Makes a <typeparamref name="TJob"/> run <typeparamref name="TKernel"/>. Called by generated code when the project loads.</summary>
        public static void Register<TJob, TKernel, T1, T2, T3>()
            where TJob : unmanaged, IForEach<T1, T2, T3>
            where TKernel : unmanaged, IForEachKernel<TJob, T1, T2, T3>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            => ForEachKernelOf<TJob, T1, T2, T3>.Start = (in ForEachJob<TJob, T1, T2, T3> loop, ref JobPayload payload, in FrentJobStart start)
                => NativeQueryJobExtensions.Start(new ForEachKernelJob<TJob, TKernel, T1, T2, T3> { Loop = loop }, ref payload, in start);

        /// <summary>Makes a <typeparamref name="TJob"/> run <typeparamref name="TKernel"/>. Called by generated code when the project loads.</summary>
        public static void Register<TJob, TKernel, T1, T2, T3, T4>()
            where TJob : unmanaged, IForEach<T1, T2, T3, T4>
            where TKernel : unmanaged, IForEachKernel<TJob, T1, T2, T3, T4>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
            => ForEachKernelOf<TJob, T1, T2, T3, T4>.Start = (in ForEachJob<TJob, T1, T2, T3, T4> loop, ref JobPayload payload, in FrentJobStart start)
                => NativeQueryJobExtensions.Start(new ForEachKernelJob<TJob, TKernel, T1, T2, T3, T4> { Loop = loop }, ref payload, in start);

        /// <summary>Makes a <typeparamref name="TJob"/> run <typeparamref name="TKernel"/>. Called by generated code when the project loads.</summary>
        public static void Register<TJob, TKernel, T1, T2, T3, T4, T5>()
            where TJob : unmanaged, IForEach<T1, T2, T3, T4, T5>
            where TKernel : unmanaged, IForEachKernel<TJob, T1, T2, T3, T4, T5>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
            where T5 : unmanaged
            => ForEachKernelOf<TJob, T1, T2, T3, T4, T5>.Start = (in ForEachJob<TJob, T1, T2, T3, T4, T5> loop, ref JobPayload payload, in FrentJobStart start)
                => NativeQueryJobExtensions.Start(new ForEachKernelJob<TJob, TKernel, T1, T2, T3, T4, T5> { Loop = loop }, ref payload, in start);

        /// <summary>Makes a <typeparamref name="TJob"/> run <typeparamref name="TKernel"/>. Called by generated code when the project loads.</summary>
        public static void Register<TJob, TKernel, T1, T2, T3, T4, T5, T6>()
            where TJob : unmanaged, IForEach<T1, T2, T3, T4, T5, T6>
            where TKernel : unmanaged, IForEachKernel<TJob, T1, T2, T3, T4, T5, T6>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
            where T5 : unmanaged
            where T6 : unmanaged
            => ForEachKernelOf<TJob, T1, T2, T3, T4, T5, T6>.Start = (in ForEachJob<TJob, T1, T2, T3, T4, T5, T6> loop, ref JobPayload payload, in FrentJobStart start)
                => NativeQueryJobExtensions.Start(new ForEachKernelJob<TJob, TKernel, T1, T2, T3, T4, T5, T6> { Loop = loop }, ref payload, in start);
    }
}
