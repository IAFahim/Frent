using Unity.Collections;
using Unity.Jobs;

namespace Frent.Native.UnityBridge
{
    public static unsafe class NativeQueryJobExtensions
    {
        public static JobHandle ScheduleBurst<TJob>(this NativeQuery query, TJob job, JobHandle dependsOn = default)
            where TJob : unmanaged, IChunkJob
        {
            if (!JobBlock<TJob>.TryCreate(query, in job, Allocator.TempJob, out JobBlock<TJob> block))
                return dependsOn;
            JobHandle chunkWork = new ChunkJobParallel<TJob>
            {
                JobData = block.JobData,
                Query = block.Query,
            }.Schedule(block.ChunkCount, 1, dependsOn);
            return block.FreeAfter(chunkWork);
        }

        public static void RunBurst<TJob>(this NativeQuery query, TJob job)
            where TJob : unmanaged, IChunkJob
        {
            if (!JobBlock<TJob>.TryCreate(query, in job, Allocator.TempJob, out JobBlock<TJob> block))
                return;
            new ChunkJobParallel<TJob>
            {
                JobData = block.JobData,
                Query = block.Query,
            }.Run(block.ChunkCount);
            block.FreeNow();
        }

        public static JobHandle ScheduleForEach<TJob, T1>(this NativeQuery query, TJob job, in NativeWorld world, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEach<T1>
            where T1 : unmanaged
        {
            if (!JobBlock<TJob>.TryCreate(query, in job, Allocator.TempJob, out JobBlock<TJob> block))
                return dependsOn;
            JobHandle chunkWork = new ForEachJob<TJob, T1>
            {
                JobData = block.JobData,
                Query = block.Query,
                Column1 = ComponentType<T1>.Value,
                ChangeVersion = world.GlobalVersion,
            }.Schedule(block.ChunkCount, 1, dependsOn);
            return block.FreeAfter(chunkWork);
        }

        public static JobHandle ScheduleForEach<TJob, T1, T2>(this NativeQuery query, TJob job, in NativeWorld world, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEach<T1, T2>
            where T1 : unmanaged
            where T2 : unmanaged
        {
            if (!JobBlock<TJob>.TryCreate(query, in job, Allocator.TempJob, out JobBlock<TJob> block))
                return dependsOn;
            JobHandle chunkWork = new ForEachJob<TJob, T1, T2>
            {
                JobData = block.JobData,
                Query = block.Query,
                Column1 = ComponentType<T1>.Value,
                Column2 = ComponentType<T2>.Value,
                ChangeVersion = world.GlobalVersion,
            }.Schedule(block.ChunkCount, 1, dependsOn);
            return block.FreeAfter(chunkWork);
        }

        public static JobHandle ScheduleForEach<TJob, T1, T2, T3>(this NativeQuery query, TJob job, in NativeWorld world, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEach<T1, T2, T3>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
        {
            if (!JobBlock<TJob>.TryCreate(query, in job, Allocator.TempJob, out JobBlock<TJob> block))
                return dependsOn;
            JobHandle chunkWork = new ForEachJob<TJob, T1, T2, T3>
            {
                JobData = block.JobData,
                Query = block.Query,
                Column1 = ComponentType<T1>.Value,
                Column2 = ComponentType<T2>.Value,
                Column3 = ComponentType<T3>.Value,
                ChangeVersion = world.GlobalVersion,
            }.Schedule(block.ChunkCount, 1, dependsOn);
            return block.FreeAfter(chunkWork);
        }

        public static JobHandle ScheduleForEachWithEntity<TJob, T1>(this NativeQuery query, TJob job, in NativeWorld world, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEachWithEntity<T1>
            where T1 : unmanaged
        {
            if (!JobBlock<TJob>.TryCreate(query, in job, Allocator.TempJob, out JobBlock<TJob> block))
                return dependsOn;
            JobHandle chunkWork = new ForEachWithEntityJob<TJob, T1>
            {
                JobData = block.JobData,
                Query = block.Query,
                Column1 = ComponentType<T1>.Value,
                ChangeVersion = world.GlobalVersion,
            }.Schedule(block.ChunkCount, 1, dependsOn);
            return block.FreeAfter(chunkWork);
        }

        public static JobHandle ScheduleForEachWithEntity<TJob, T1, T2>(this NativeQuery query, TJob job, in NativeWorld world, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEachWithEntity<T1, T2>
            where T1 : unmanaged
            where T2 : unmanaged
        {
            if (!JobBlock<TJob>.TryCreate(query, in job, Allocator.TempJob, out JobBlock<TJob> block))
                return dependsOn;
            JobHandle chunkWork = new ForEachWithEntityJob<TJob, T1, T2>
            {
                JobData = block.JobData,
                Query = block.Query,
                Column1 = ComponentType<T1>.Value,
                Column2 = ComponentType<T2>.Value,
                ChangeVersion = world.GlobalVersion,
            }.Schedule(block.ChunkCount, 1, dependsOn);
            return block.FreeAfter(chunkWork);
        }
    }
}
