#!/usr/bin/env python3
"""Writes the per-entity job code of com.frent.native for 1 to 6 component types:

  Runtime/ForEachJobs.cs                       the Unity jobs that run an IForEach<...> or IForEachWithEntity<...>
  Runtime/ForEachKernels.cs                    what Frent.Native.Generator needs to give Burst its own row loops
  Runtime/NativeQueryJobExtensions.ForEach.cs  their schedule methods
  Runtime/TypedChunkJobExtensions.cs           the schedule methods of IChunkJob<...>

Run it after a change here; do not edit those files by hand."""
import os

MAX = 6
out_dir = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "com.frent.native", "Runtime")
HEADER = "// Written by Frent.Unity/tools/gen_foreach.py: change that script, not this file."


def rng(n):
    return range(1, n + 1)


def types(n):
    return ", ".join(f"T{i}" for i in rng(n))


def join(n, fmt, sep=", "):
    return sep.join(fmt.format(i=i) for i in rng(n))


def unmanaged(n, indent):
    return "\n".join(f"{' ' * indent}where T{i} : unmanaged" for i in rng(n))


def jobs():
    o = []
    w = o.append
    w(HEADER)
    w("""using System.Runtime.CompilerServices;
using Unity.Burst;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;

namespace Frent.Native.UnityBridge
{
    // The per-entity wrappers. Each parallel-for index is one batch of ChunksPerBatch consecutive chunks of the query
    // (FrentJobBatching). Per chunk: a fresh copy of your job struct, one call per row, then the columns you got by ref are
    // marked changed with the world version read at schedule time. Chunks without rows are skipped (no copy, no version
    // bump), and so is what the query filters out: rows whose enableable components do not match, and chunks that its
    // change filter rejects.
    //
    // The row loops take the columns as [NoAlias] pointers: distinct columns of one chunk never overlap (the schedule
    // methods refuse a job whose type arguments repeat), so Burst can vectorize without runtime overlap checks. Your
    // Execute must therefore not reach the columns it gets by ref through another pointer as well, for example a
    // ComponentLookup of one of those types (Unity's safety checks cannot see that: the job holds the write right once).
""")
    for entity in (False, True):
        for n in rng(MAX):
            name = "ForEachWithEntityJob" if entity else "ForEachJob"
            iface = "IForEachWithEntity" if entity else "IForEach"
            T = types(n)
            no_kernel = f"NoForEachKernel<TJob, {T}>"
            w(f"    /// <summary>Runs an <c>{iface}</c> job with {n} component type{'s' if n > 1 else ''} over the entities of a query.</summary>")
            w("    [BurstCompile]")
            w(f"    public unsafe struct {name}<TJob, {T}> : IJobParallelFor")
            w("""#if ENABLE_UNITY_COLLECTIONS_CHECKS
        , IFrentSafetyJob
#endif""")
            w(f"        where TJob : unmanaged, {iface}<{T}>")
            w(unmanaged(n, 8))
            w("    {")
            w("""        /// <summary>The query and your job struct (see <see cref="JobPayload"/>).</summary>
        public JobPayload Payload;
        public int ChunkCount;
        public int ChunksPerBatch;
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        public FrentJobSafetySlots Safety;

        void IFrentSafetyJob.SetSafety(in FrentJobSafetySlots slots) => Safety = slots;
#endif""")
            for i in rng(n):
                w(f"        public ComponentType Column{i};")
            w("        public uint ChangeVersion;")
            w("        /// <summary>1 when the query filters rows by enabled state or chunks by change.</summary>")
            w("        public byte Filtered;")
            w("")
            if entity:
                w("        public void Execute(int batchIndex)")
            else:
                w(f"        public void Execute(int batchIndex) => Execute<{no_kernel}>(batchIndex);")
                w("")
                w(f"        internal void Execute<TKernel>(int batchIndex) where TKernel : unmanaged, IForEachKernel<TJob, {T}>")
            K = "" if entity else "<TKernel>"
            ents = "chunk.Entities, " if entity else ""
            w("""        {
            int begin = batchIndex * ChunksPerBatch;
            int end = begin + ChunksPerBatch;
            if (end > ChunkCount)
                end = ChunkCount;""")
            for i in rng(n):
                w(f"            ComponentType column{i} = Column{i};")
            w("""            uint version = ChangeVersion;
            fixed (ulong* inline = Payload.Inline)
            {
                byte* data = Payload.External != null ? Payload.External : (byte*)inline;
                NativeQuery* query = (NativeQuery*)data;
                TJob* job = (TJob*)(data + JobPayload.JobOffset);
                for (int chunkIndexInQuery = begin; chunkIndexInQuery < end; chunkIndexInQuery++)
                {
                    ChunkView chunk = query->GetChunk(chunkIndexInQuery);
                    int rowCount = chunk.Count;
                    if (rowCount <= 0)
                        continue;
                    TJob jobForThisChunk = *job;
                    if (Filtered != 0)
                    {""")
            w(f"                        if (!FilteredRows{K}(query, in chunk, ref jobForThisChunk, {join(n, 'chunk.GetComponents<T{i}>(column{i})')}, rowCount))")
            w("""                            continue;
                    }
                    else
                    {""")
            w(f"                        Rows{K}(ref jobForThisChunk, {ents}{join(n, 'chunk.GetComponents<T{i}>(column{i})')}, 0, rowCount);")
            w("                    }")
            for i in rng(n):
                w(f"                    chunk.MarkChanged(column{i}, version);")
            w("""                }
            }
        }
""")
            kwhere = "" if entity else f" where TKernel : unmanaged, IForEachKernel<TJob, {T}>"
            ents_p = "ChunkEntities entities, " if entity else ""
            cols_p = join(n, "[NoAlias] T{i}* rows{i}")
            cols = join(n, "rows{i}")
            ents_a = "entities, " if entity else ""
            w("        /// <summary>The rows of one chunk that the query lets through; false when there is none.</summary>")
            w("        [MethodImpl(MethodImplOptions.NoInlining)]")
            w(f"        static bool FilteredRows{K}(NativeQuery* query, in ChunkView chunk, ref TJob job, {join(n, 'T{i}* rows{i}')}, int rowCount){kwhere}")
            w("        {")
            w("            if (!query->DidChunkChange(in chunk))")
            w("                return false;")
            if entity:
                w("            ChunkEntities entities = chunk.Entities;")
            w("            ulong* mask = stackalloc ulong[ChunkView.EnabledMaskWords];")
            w("            if (!chunk.GetEnabledMask(mask))")
            w("            {")
            w(f"                Rows{K}(ref job, {ents_a}{cols}, 0, rowCount);")
            w("                return true;")
            w("            }")
            w("            bool any = false;")
            w("            ChunkEntityEnumerator runs = new ChunkEntityEnumerator(true, mask, rowCount);")
            w("            while (runs.NextRun(out int start, out int end))")
            w("            {")
            w(f"                Rows{K}(ref job, {ents_a}{cols}, start, end);")
            w("                any = true;")
            w("            }")
            w("            return any;")
            w("        }")
            w("")
            w(f"        static void Rows{K}([NoAlias] ref TJob job, {ents_p}{cols_p}, int start, int end){kwhere}")
            w("        {")
            if entity:
                w("            for (int row = start; row < end; row++)")
                w(f"                job.Execute(entities[row], {join(n, 'ref rows{i}[row]')});")
            else:
                w(f"            for (int row = start + default(TKernel).Rows(ref job, {join(n, 'rows{i} + start')}, end - start); row < end; row++)")
                w(f"                job.Execute({join(n, 'ref rows{i}[row]')});")
            w("        }")
            w("    }")
            w("")
    o.pop()
    w("}")
    return "\n".join(o) + "\n"


def kernels():
    o = []
    w = o.append
    w(HEADER)
    w("""using System.ComponentModel;
using Unity.Burst;
using Unity.Jobs;

namespace Frent.Native.UnityBridge
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    // Burst turns the row loop of ForEachJob into vector code when Execute works on plain numbers. It does not when
    // Execute has an `if` or uses Unity's float3. Frent.Native.Generator writes such a job's arithmetic as a loop that
    // Burst does vectorize (an IForEachKernel) and registers it, and the schedule methods then run that loop inside a
    // ForEachKernelJob. Your job struct and the call stay as they are, and without the generator nothing changes.
""")
    for n in rng(MAX):
        T = types(n)
        rows = join(n, "[NoAlias] T{i}* rows{i}")
        w(f"""    /// <summary>Generated: the row loop of <typeparamref name="TJob"/> for Burst.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public unsafe interface IForEachKernel<TJob, {T}>
        where TJob : unmanaged, IForEach<{T}>
{unmanaged(n, 8)}
    {{
        /// <summary>Handles rows from the first on and returns how many; the rest go through <c>Execute</c>.</summary>
        int Rows([NoAlias] ref TJob job, {rows}, int rowCount);
    }}

    /// <summary>The kernel of a job without one: every row goes through <c>Execute</c>.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public unsafe struct NoForEachKernel<TJob, {T}> : IForEachKernel<TJob, {T}>
        where TJob : unmanaged, IForEach<{T}>
{unmanaged(n, 8)}
    {{
        public int Rows([NoAlias] ref TJob job, {rows}, int rowCount) => 0;
    }}

    /// <summary><see cref="ForEachJob{{TJob, {T}}}"/> with a generated kernel; the schedule methods pick it by themselves.</summary>
    [BurstCompile]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public struct ForEachKernelJob<TJob, TKernel, {T}> : IJobParallelFor
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        , IFrentSafetyJob
#endif
        where TJob : unmanaged, IForEach<{T}>
        where TKernel : unmanaged, IForEachKernel<TJob, {T}>
{unmanaged(n, 8)}
    {{
        public ForEachJob<TJob, {T}> Loop;
#if ENABLE_UNITY_COLLECTIONS_CHECKS

        void IFrentSafetyJob.SetSafety(in FrentJobSafetySlots slots) => Loop.Safety = slots;
#endif

        public void Execute(int batchIndex) => Loop.Execute<TKernel>(batchIndex);
    }}

    /// <summary>How a job of these types with a kernel starts; null for the others.</summary>
    static class ForEachKernelOf<TJob, {T}>
        where TJob : unmanaged, IForEach<{T}>
{unmanaged(n, 8)}
    {{
        public delegate JobHandle StartDelegate(in ForEachJob<TJob, {T}> loop, ref JobPayload payload, in FrentJobStart start);

        [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // registered again only when the code is loaded again
        public static StartDelegate Start;
    }}
""")
    w("""    /// <summary>Where Frent.Native.Generator registers the loops it wrote for Burst.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static class BurstForEachKernels
    {""")
    for n in rng(MAX):
        T = types(n)
        w(f"""        /// <summary>Makes a <typeparamref name="TJob"/> run <typeparamref name="TKernel"/>. Called by generated code when the project loads.</summary>
        public static void Register<TJob, TKernel, {T}>()
            where TJob : unmanaged, IForEach<{T}>
            where TKernel : unmanaged, IForEachKernel<TJob, {T}>
{unmanaged(n, 12)}
            => ForEachKernelOf<TJob, {T}>.Start = (in ForEachJob<TJob, {T}> loop, ref JobPayload payload, in FrentJobStart start)
                => NativeQueryJobExtensions.Start(new ForEachKernelJob<TJob, TKernel, {T}> {{ Loop = loop }}, ref payload, in start);
""")
    o[-1] = o[-1].rstrip("\n")
    w("    }")
    w("}")
    return "\n".join(o) + "\n"


def schedules():
    o = []
    w = o.append
    w(HEADER)
    w("""using System.ComponentModel;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;

namespace Frent.Native.UnityBridge
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    public static unsafe partial class NativeQueryJobExtensions
    {""")
    for entity in (False, True):
        method = "ScheduleForEachWithEntity" if entity else "ScheduleForEach"
        start = "StartForEachWithEntity" if entity else "StartForEach"
        wrapper = "ForEachWithEntityJob" if entity else "ForEachJob"
        iface = "IForEachWithEntity" if entity else "IForEach"
        for n in rng(MAX):
            T = types(n)
            where = f"            where TJob : unmanaged, {iface}<{T}>\n{unmanaged(n, 12)}"
            w(f"""        /// <summary>Schedules <paramref name="job"/> for every entity of <paramref name="query"/> on Unity's workers, as Burst code.</summary>
        public static JobHandle {method}<TJob, {T}>(this NativeQuery query, TJob job, in NativeWorld world, JobHandle dependsOn = default)
{where}
            => {method}<TJob, {T}>(query, job, in world, default(SystemDesc), dependsOn);

        /// <summary>The same, for a job that also reaches the types of <paramref name="additionalAccess"/> through lookups.</summary>
        public static JobHandle {method}<TJob, {T}>(this NativeQuery query, TJob job, in NativeWorld world, in SystemDesc additionalAccess, JobHandle dependsOn = default)
{where}
        {{
            CheckWorld(in query, in world);
            return {start}<TJob, {T}>(query, in job, in additionalAccess, FrentJobMode.Parallel, dependsOn);
        }}

        /// <summary>What the generated <c>job.ScheduleParallel</c>, <c>job.Schedule</c> and <c>job.Run</c> call.</summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static JobHandle {start}<TJob, {T}>(NativeQuery query, in TJob job, in SystemDesc additionalAccess, FrentJobMode mode, JobHandle dependsOn)
{where}
        {{
            if (!Build{start[5:]}<TJob, {T}>(query, in job, in additionalAccess, mode, dependsOn, out {wrapper}<TJob, {T}> wrapper, out FrentJobStart start))
                return dependsOn;""")
            if not entity:
                w(f"""            bool started = false;
            JobHandle handle = default;
            StartRegisteredKernel(ref wrapper, in start, ref handle, ref started);
            if (started)
                return handle;""")
            w("            return Start(wrapper, ref wrapper.Payload, in start);")
            w("        }")
            w("")
            if not entity:
                w(f"""        /// <summary>The same for a job whose row loop the generator wrote (<typeparamref name="TKernel"/>).</summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static JobHandle StartForEachKernel<TJob, TKernel, {T}>(NativeQuery query, in TJob job, in SystemDesc additionalAccess, FrentJobMode mode, JobHandle dependsOn)
            where TJob : unmanaged, IForEach<{T}>
            where TKernel : unmanaged, IForEachKernel<TJob, {T}>
{unmanaged(n, 12)}
        {{
            if (!BuildForEach<TJob, {T}>(query, in job, in additionalAccess, mode, dependsOn, out ForEachJob<TJob, {T}> wrapper, out FrentJobStart start))
                return dependsOn;
            return UsesBurst()
                ? Start(new ForEachKernelJob<TJob, TKernel, {T}> {{ Loop = wrapper }}, ref wrapper.Payload, in start)
                : Start(wrapper, ref wrapper.Payload, in start);
        }}

        /// <summary>Managed code finds the row loop of a job by the job's type. Burst code cannot, and runs <c>Execute</c>.</summary>
        [BurstDiscard]
        static void StartRegisteredKernel<TJob, {T}>(ref ForEachJob<TJob, {T}> wrapper, in FrentJobStart start, ref JobHandle handle, ref bool started)
{where}
        {{
            if (ForEachKernelOf<TJob, {T}>.Start == null || !BurstCompiler.IsEnabled)
                return;
            started = true;
            handle = ForEachKernelOf<TJob, {T}>.Start(in wrapper, ref wrapper.Payload, in start);
        }}
""")
            w(f"""        /// <summary>False when the query has no chunk. Otherwise the jobs in the way are done, and the Unity job is ready to start.</summary>
        static bool Build{start[5:]}<TJob, {T}>(NativeQuery query, in TJob job, in SystemDesc additionalAccess, FrentJobMode mode, JobHandle dependsOn, out {wrapper}<TJob, {T}> wrapper, out FrentJobStart start)
{where}
        {{
            wrapper = default;
            start = default;
            ComponentType* columns = stackalloc ComponentType[{n}];""")
            for i in rng(n):
                w(f"            columns[{i - 1}] = CheckColumn<T{i}>(ComponentType<T{i}>.Value);")
            if n > 1:
                w(f"            CheckDistinct(columns, {n});")
            w(f"""            if (query.UpdateChunkCache() <= 0)
                return false;
            NativeWorld world = query.World;
            ComponentAccess access = ForEachAccess(query.Desc, in additionalAccess, columns, {n});
            FrentJobStart.Prepare(in world, in access, mode);
            JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount);
            int chunksPerBatch = mode == FrentJobMode.Parallel ? FrentJobBatching.GetChunksPerBatch(chunkCount) : chunkCount;
            wrapper = new {wrapper}<TJob, {T}>""")
            w("""            {
                Payload = payload,
                ChunkCount = chunkCount,
                ChunksPerBatch = chunksPerBatch,""")
            for i in rng(n):
                w(f"                Column{i} = columns[{i - 1}],")
            w("""                ChangeVersion = world.GlobalVersion,
                Filtered = IsFiltered(in query),
            };""")
            w("            start = new FrentJobStart(in world, in access, FrentJobBatching.BatchCount(chunkCount, chunksPerBatch), mode, dependsOn);")
            w("            return true;")
            w("        }")
            w("")
    o.pop()
    w("    }")
    w("}")
    return "\n".join(o) + "\n"


def typed_chunks():
    o = []
    w = o.append
    w(HEADER)
    w("""using Unity.Jobs;

namespace Frent.Native.UnityBridge
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    /// <summary>
    /// Runs <c>IChunkJob&lt;T1, ...&gt;</c> jobs over a typed query on Unity's job system, as Burst code. They read the
    /// query's types and write its type arguments, except those that the query declares with <c>ReadOnly&lt;T&gt;()</c>.
    /// </summary>
    public static unsafe class TypedChunkJobExtensions
    {""")
    for n in rng(MAX):
        T = types(n)
        where = f"            where TJob : unmanaged, IChunkJob<{T}>\n{unmanaged(n, 12)}"
        body = f"new ChunkRunJob<TJob, {T}>(job, query.Query.World.GlobalVersion, query.ReadOnlyMask)"
        access = f"Access(query.Query.Desc, query.ReadOnlyMask, columns, {n})"
        columns = f"ComponentType* columns = stackalloc ComponentType[{n}];\n" + "\n".join(f"            columns[{i - 1}] = ComponentType<T{i}>.Value;" for i in rng(n))
        w(f"""        /// <summary>Schedules the job over the chunks of <paramref name="query"/>, many at the same time on Unity's workers.</summary>
        public static JobHandle ScheduleParallel<TJob, {T}>(this TJob job, NativeQuery<{T}> query, JobHandle dependsOn = default)
{where}
        {{
            {columns}
            ComponentAccess access = {access};
            return {body}.ScheduleParallel(query.Query, in access, dependsOn);
        }}

        /// <summary>Schedules the job on one worker: every chunk in order, with one copy of the job struct.</summary>
        public static JobHandle Schedule<TJob, {T}>(this TJob job, NativeQuery<{T}> query, JobHandle dependsOn = default)
{where}
        {{
            {columns}
            ComponentAccess access = {access};
            return {body}.Schedule(query.Query, in access, dependsOn);
        }}

        /// <summary>Runs the job now on the main thread over every chunk in order.</summary>
        public static void Run<TJob, {T}>(this TJob job, NativeQuery<{T}> query)
{where}
            => RunByRef(ref job, query);

        /// <summary>The same, and hands you back the job struct as <c>Execute</c> left it.</summary>
        public static void RunByRef<TJob, {T}>(this ref TJob job, NativeQuery<{T}> query)
{where}
        {{
            {columns}
            ComponentAccess access = {access};
            ChunkRunJob<TJob, {T}> runs = {body};
            runs.RunByRef(query.Query, in access);
            job = runs.Job;
        }}
""")
    w("""        static ComponentAccess Access(in QueryDesc query, int readOnly, ComponentType* arguments, int count)
        {
            ComponentAccess access = ComponentAccess.FromQuery(in query);
            for (int i = 0; i < count; i++)
                if ((readOnly >> i & 1) == 0)
                    access.AddWrite(arguments[i]);
            return access;
        }
    }
}""")
    return "\n".join(o) + "\n"


for name, text in (("TypedChunkJobExtensions.cs", typed_chunks()), ("ForEachJobs.cs", jobs()), ("ForEachKernels.cs", kernels()), ("NativeQueryJobExtensions.ForEach.cs", schedules())):
    with open(os.path.join(out_dir, name), "w", newline="\n") as f:
        f.write(text)
    print("wrote", os.path.normpath(os.path.join(out_dir, name)))
