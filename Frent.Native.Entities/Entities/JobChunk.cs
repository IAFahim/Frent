using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Frent.Native;
using Unity.Burst.Intrinsics;
using Unity.Jobs;
using Unity.Jobs.LowLevel.Unsafe;
using JobHandle = Unity.Jobs.JobHandle;

namespace Unity.Entities
{
    public interface IJobChunk
    {
        void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask);
    }

    internal unsafe struct ChunkJobRunner<T> : IParallelForJob where T : struct, IJobChunk
    {
        public T Job;
        public ChunkHeader** FlatChunks;
        public int* SubPrefixes;
        public QueryData* Query;
        public uint Since;
        public int HasAnyFilter;
        public int* BaseEntityIndices;

        [SkipLocalsInit]
        public void Execute(int start, int end, int threadIndex)
        {
            bool prev = JobsUtility.s_isExecutingJob;
            JobsUtility.s_isExecutingJob = true;
            try
            {
                if (HasAnyFilter == 0)
                {
                    ExecuteUnfiltered(start, end);
                }
                else
                {
                    ExecuteFiltered(start, end);
                }
            }
            finally
            {
                JobsUtility.s_isExecutingJob = prev;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void ExecuteUnfiltered(int start, int end)
        {
            ChunkHeader** chunks = FlatChunks;
            int* prefixes = SubPrefixes;
            T job = Job;
            v128 zeroMask = default;
            for (int ci = start; ci < end; ci++)
            {
                ChunkHeader* c = chunks[ci];
                int physCount = c->Count;
                if (physCount == 0) continue;
                ArchetypeData* a = c->Archetype;
                int subIdx = prefixes[ci];
                if (physCount <= ArchetypeChunk.MaxEntitiesPerChunk)
                {
                    var chunk = new ArchetypeChunk(c, a, 0, physCount);
                    job.Execute(in chunk, subIdx, false, in zeroMask);
                }
                else
                {
                    for (int baseRow = 0; baseRow < physCount; baseRow += ArchetypeChunk.MaxEntitiesPerChunk)
                    {
                        int take = physCount - baseRow;
                        if (take > ArchetypeChunk.MaxEntitiesPerChunk) take = ArchetypeChunk.MaxEntitiesPerChunk;
                        var chunk = new ArchetypeChunk(c, a, baseRow, take);
                        job.Execute(in chunk, subIdx++, false, in zeroMask);
                    }
                }
            }
            Job = job;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void ExecuteFiltered(int start, int end)
        {
            ChunkHeader** chunks = FlatChunks;
            int* prefixes = SubPrefixes;
            QueryData* q = Query;
            uint since = Since;
            T job = Job;
            v128 zeroMask = default;
            FilterScratch scratch = default;
            ArchetypeData* lastArch = null;
            bool archFiltered = false;
            for (int ci = start; ci < end; ci++)
            {
                ChunkHeader* c = chunks[ci];
                int physCount = c->Count;
                if (physCount == 0) continue;
                ArchetypeData* a = c->Archetype;
                if (a != lastArch)
                {
                    lastArch = a;
                    archFiltered = WorldOps.HasFilter(q, a);
                    if (archFiltered) EnableOps.Resolve(q, a, &scratch.Filter, since);
                }
                int subIdx = prefixes[ci];
                int eval = archFiltered ? EnableOps.Evaluate(&scratch.Filter, a, c, scratch.Mask) : -1;
                if (eval == 0) continue;
                if (eval < 0)
                {
                    for (int baseRow = 0; baseRow < physCount; baseRow += ArchetypeChunk.MaxEntitiesPerChunk)
                    {
                        int take = physCount - baseRow;
                        if (take > ArchetypeChunk.MaxEntitiesPerChunk) take = ArchetypeChunk.MaxEntitiesPerChunk;
                        var chunk = new ArchetypeChunk(c, a, baseRow, take);
                        job.Execute(in chunk, subIdx++, false, in zeroMask);
                    }
                }
                else
                {
                    int words = (physCount + 63) >> 6;
                    for (int baseRow = 0, wIdx = 0; baseRow < physCount; baseRow += ArchetypeChunk.MaxEntitiesPerChunk, wIdx += 2, subIdx++)
                    {
                        int take = physCount - baseRow;
                        if (take > ArchetypeChunk.MaxEntitiesPerChunk) take = ArchetypeChunk.MaxEntitiesPerChunk;
                        ulong m0 = scratch.Mask[wIdx];
                        ulong m1 = (wIdx + 1) < words ? scratch.Mask[wIdx + 1] : 0UL;
                        if (take < 64) m0 &= (1UL << take) - 1;
                        else if (take < 128) m1 &= (1UL << (take - 64)) - 1;
                        if ((m0 | m1) == 0) continue;
                        var chunk = new ArchetypeChunk(c, a, baseRow, take);
                        if (BitOperations.PopCount(m0) + BitOperations.PopCount(m1) == take)
                            job.Execute(in chunk, subIdx, false, in zeroMask);
                        else
                        {
                            var vm = new v128(m0, m1);
                            job.Execute(in chunk, subIdx, true, in vm);
                        }
                    }
                }
            }
            Job = job;
        }
    }

    public static unsafe class JobChunkExtensions
    {
        private static int* EnsureSubPrefixes(WorldRuntime* rt, QueryData* q, int physCount, out int totalSubChunks)
        {
            if (rt->SubPrefixCapacity < physCount)
            {
                int next = rt->SubPrefixCapacity == 0 ? 256 : rt->SubPrefixCapacity;
                while (next < physCount) next *= 2;
                if (rt->SubPrefixes != null)
                    Frent.Native.Mem.Free(rt->World._data->Allocator, rt->SubPrefixes, (long)rt->SubPrefixCapacity * sizeof(int));
                rt->SubPrefixes = (int*)Frent.Native.Mem.Alloc(rt->World._data->Allocator, (long)next * sizeof(int));
                rt->SubPrefixCapacity = next;
            }
            int* p = rt->SubPrefixes;
            ChunkHeader** chunks = q->FlatChunks;
            int running = 0;
            for (int i = 0; i < physCount; i++)
            {
                p[i] = running;
                int c = chunks[i]->Count;
                running += (c + ArchetypeChunk.MaxEntitiesPerChunk - 1) >> 7;
            }
            totalSubChunks = running;
            return p;
        }

        private static bool QueryHasAnyFilter(QueryData* q)
        {
            if (q->ChangeCount != 0 || q->OrderFilter != 0) return true;
            if ((q->FilterCount | q->HasEnableableAny) == 0) return false;
            for (int i = 0; i < q->MatchCount; i++)
                if (q->Matches[i]->EnableableCount != 0) return true;
            return false;
        }

        public static void Run<T>(this T jobData, EntityQuery query) where T : struct, IJobChunk
            => RunByRef(ref jobData, query);

        public static void RunByRef<T>(this ref T jobData, EntityQuery query) where T : struct, IJobChunk
        {
            int physCount = WorldOps.UpdateChunkCache(query.Native._world, query.Native._query);
            if (physCount == 0) return;
            uint since = (query.Native.HasChangeFilter || query.Native._query->OrderFilter != 0) && query.Runtime != null
                ? query.Runtime->CurrentLastSystemVersion
                : (query.Native._changeVersion != 0 ? query.Native._changeVersion : query.Runtime->CurrentLastSystemVersion);
            int* prefixes = EnsureSubPrefixes(query.Runtime, query.Native._query, physCount, out _);
            var runner = new ChunkJobRunner<T>
            {
                Job = jobData,
                FlatChunks = query.Native._query->FlatChunks,
                SubPrefixes = prefixes,
                Query = query.Native._query,
                Since = since,
                HasAnyFilter = QueryHasAnyFilter(query.Native._query) ? 1 : 0
            };
            runner.Execute(0, physCount, 0);
            jobData = runner.Job;
        }

        public static JobHandle Schedule<T>(this T jobData, EntityQuery query, JobHandle dependsOn = default) where T : struct, IJobChunk
            => ScheduleByRef(ref jobData, query, dependsOn);

        public static JobHandle ScheduleByRef<T>(this ref T jobData, EntityQuery query, JobHandle dependsOn = default) where T : struct, IJobChunk
        {
            int physCount = WorldOps.UpdateChunkCache(query.Native._world, query.Native._query);
            if (physCount == 0) return dependsOn;
            uint since = (query.Native.HasChangeFilter || query.Native._query->OrderFilter != 0) && query.Runtime != null
                ? query.Runtime->CurrentLastSystemVersion
                : (query.Native._changeVersion != 0 ? query.Native._changeVersion : query.Runtime->CurrentLastSystemVersion);
            int* prefixes = EnsureSubPrefixes(query.Runtime, query.Native._query, physCount, out _);
            var runner = new ChunkJobRunner<T>
            {
                Job = jobData,
                FlatChunks = query.Native._query->FlatChunks,
                SubPrefixes = prefixes,
                Query = query.Native._query,
                Since = since,
                HasAnyFilter = QueryHasAnyFilter(query.Native._query) ? 1 : 0
            };
            var h = new JobHandle(NativeJobs.Schedule(runner, physCount, dependsOn.Inner, new ScheduleOptions { MaxThreads = 1 }));
            query.Runtime->TrackJob(h, dependsOn);
            return h;
        }

        public static JobHandle ScheduleParallel<T>(this T jobData, EntityQuery query, JobHandle dependsOn = default) where T : struct, IJobChunk
            => ScheduleParallelByRef(ref jobData, query, dependsOn);

        public static JobHandle ScheduleParallelByRef<T>(this ref T jobData, EntityQuery query, JobHandle dependsOn = default) where T : struct, IJobChunk
        {
            int physCount = WorldOps.UpdateChunkCache(query.Native._world, query.Native._query);
            if (physCount == 0) return dependsOn;
            uint since = (query.Native.HasChangeFilter || query.Native._query->OrderFilter != 0) && query.Runtime != null
                ? query.Runtime->CurrentLastSystemVersion
                : (query.Native._changeVersion != 0 ? query.Native._changeVersion : query.Runtime->CurrentLastSystemVersion);
            int* prefixes = EnsureSubPrefixes(query.Runtime, query.Native._query, physCount, out _);
            var runner = new ChunkJobRunner<T>
            {
                Job = jobData,
                FlatChunks = query.Native._query->FlatChunks,
                SubPrefixes = prefixes,
                Query = query.Native._query,
                Since = since,
                HasAnyFilter = QueryHasAnyFilter(query.Native._query) ? 1 : 0
            };
            int maxT = Math.Max(1, JobsUtility.JobWorkerCount);
            int minPer = Math.Max(1, physCount / (maxT * 4));
            var opts = new ScheduleOptions { MaxThreads = maxT, MinItemsPerThread = minPer };
            var h = new JobHandle(NativeJobs.Schedule(runner, physCount, dependsOn.Inner, opts));
            query.Runtime->TrackJob(h, dependsOn);
            return h;
        }
    }
}
