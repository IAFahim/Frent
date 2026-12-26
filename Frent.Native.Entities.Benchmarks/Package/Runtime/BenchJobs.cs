using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace FrentEntitiesBenchmarks
{
    [BurstCompile(CompileSynchronously = true)]
    public unsafe struct IntegrateChunkJob : IJobChunk
    {
        public ComponentTypeHandle<BenchPos> PosHandle;
        [ReadOnly] public ComponentTypeHandle<BenchVel> VelHandle;
        public BenchWitness Witness;
        public float Dt;

        public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
        {
            Witness.Mark();
            BenchPos* p = (BenchPos*)chunk.GetRequiredComponentDataPtrRW(ref PosHandle);
            BenchVel* v = (BenchVel*)chunk.GetRequiredComponentDataPtrRO(ref VelHandle);
            int count = chunk.Count;
            if (!useEnabledMask)
            {
                for (int i = 0; i < count; i++)
                {
                    p[i].X += v[i].X * Dt;
                    p[i].Y += v[i].Y * Dt;
                    p[i].Z += v[i].Z * Dt;
                }
            }
            else
            {
                var en = new ChunkEntityEnumerator(true, chunkEnabledMask, count);
                while (en.NextEntityIndexBatch(out int bs, out int bc))
                {
                    int be = bs + bc;
                    for (int i = bs; i < be; i++)
                    {
                        p[i].X += v[i].X * Dt;
                        p[i].Y += v[i].Y * Dt;
                        p[i].Z += v[i].Z * Dt;
                    }
                }
            }
        }
    }

    [BurstCompile(CompileSynchronously = true)]
    public partial struct IntegrateEntityJob : IJobEntity
    {
        public BenchWitness Witness;
        public float Dt;

        public void Execute(ref BenchPos pos, in BenchVel vel)
        {
            Witness.Mark();
            pos.X += vel.X * Dt;
            pos.Y += vel.Y * Dt;
            pos.Z += vel.Z * Dt;
        }
    }

    [BurstCompile(CompileSynchronously = true)]
    [WithAll(typeof(BenchActive))]
    public partial struct IntegrateMaskedEntityJob : IJobEntity
    {
        public BenchWitness Witness;
        public float Dt;

        public void Execute(ref BenchPos pos, in BenchVel vel)
        {
            Witness.Mark();
            pos.X += vel.X * Dt;
            pos.Y += vel.Y * Dt;
            pos.Z += vel.Z * Dt;
        }
    }

    [BurstCompile(CompileSynchronously = true)]
    public struct RandomLookupJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<Entity> Targets;
        [ReadOnly] public ComponentLookup<BenchPos> PosLookup;
        [NativeDisableParallelForRestriction] public NativeArray<float> OutSums;
        public BenchWitness Witness;
        public int Stride;

        public void Execute(int index)
        {
            Witness.Mark();
            float sum = 0f;
            int n = Targets.Length;
            int start = index * Stride;
            int end = start + Stride;
            if (end > n) end = n;
            for (int i = start; i < end; i++)
            {
                BenchPos p = PosLookup[Targets[i]];
                sum += p.X + p.Y + p.Z;
            }
            OutSums[index] = sum;
        }
    }

    [BurstCompile(CompileSynchronously = true)]
    public struct EcbRecordJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<Entity> Entities;
        public EntityCommandBuffer.ParallelWriter Ecb;
        public BenchWitness Witness;
        public int Batch;

        public void Execute(int index)
        {
            Witness.Mark();
            int start = index * Batch;
            int end = start + Batch;
            if (end > Entities.Length) end = Entities.Length;
            for (int i = start; i < end; i++)
            {
                Ecb.AddComponent(i, Entities[i], new BenchScore { Value = i });
            }
        }
    }

    [DisableAutoCreation]
    public partial struct LookupBenchSystem : ISystem
    {
        public NativeArray<Entity> Targets;
        public NativeArray<float> OutSums;
        public BenchWitness Witness;
        public int Stride;
        public int Groups;
        public int Threads;
        public int Warm;
        public int Iters;
        public double MedianMs;

        public void OnUpdate(ref SystemState state)
        {
            ComponentLookup<BenchPos> lookup = state.GetComponentLookup<BenchPos>(true);
            var job = new RandomLookupJob
            {
                Targets = Targets,
                PosLookup = lookup,
                OutSums = OutSums,
                Witness = Witness,
                Stride = Stride
            };
            for (int i = 0; i < Warm; i++)
            {
                if (Threads == 1) job.Run(Groups);
                else job.Schedule(Groups, 4).Complete();
            }
            Witness.Hits[0] = 0;
            var ticks = new long[Iters];
            for (int i = 0; i < Iters; i++)
            {
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                if (Threads == 1) job.Run(Groups);
                else job.Schedule(Groups, 4).Complete();
                ticks[i] = System.Diagnostics.Stopwatch.GetTimestamp() - t0;
            }
            System.Array.Sort(ticks);
            MedianMs = ticks[ticks.Length / 2] * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        }
    }

    [DisableAutoCreation]
    public partial struct EntityJobBenchSystem : ISystem
    {
        public EntityQuery Query;
        public BenchWitness Witness;
        public bool Masked;
        public int Threads;
        public int Warm;
        public int Iters;
        public double MedianMs;

        public void OnUpdate(ref SystemState state)
        {
            for (int i = 0; i < Warm; i++)
            {
                if (Masked)
                {
                    var j = new IntegrateMaskedEntityJob { Witness = Witness, Dt = 0.016f };
                    if (Threads == 1) j.Run(Query);
                    else j.ScheduleParallel(Query, default).Complete();
                }
                else
                {
                    var j = new IntegrateEntityJob { Witness = Witness, Dt = 0.016f };
                    if (Threads == 1) j.Run(Query);
                    else j.ScheduleParallel(Query, default).Complete();
                }
            }
            Witness.Hits[0] = 0;
            var ticks = new long[Iters];
            for (int i = 0; i < Iters; i++)
            {
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                if (Masked)
                {
                    var j = new IntegrateMaskedEntityJob { Witness = Witness, Dt = 0.016f };
                    if (Threads == 1) j.Run(Query);
                    else j.ScheduleParallel(Query, default).Complete();
                }
                else
                {
                    var j = new IntegrateEntityJob { Witness = Witness, Dt = 0.016f };
                    if (Threads == 1) j.Run(Query);
                    else j.ScheduleParallel(Query, default).Complete();
                }
                ticks[i] = System.Diagnostics.Stopwatch.GetTimestamp() - t0;
            }
            System.Array.Sort(ticks);
            MedianMs = ticks[ticks.Length / 2] * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        }
    }

    [BurstCompile(CompileSynchronously = true)]
    [DisableAutoCreation]
    public partial struct BenchSysApiSystem : ISystem
    {
        public BenchWitness Witness;
        public double Checksum;

        [BurstCompile(CompileSynchronously = true)]
        public void OnUpdate(ref SystemState state)
        {
            Witness.Mark();
            float dt = 0.016f;
            double sum = 0.0;
            foreach ((RefRW<BenchPos> p, RefRO<BenchVel> v) in SystemAPI.Query<RefRW<BenchPos>, RefRO<BenchVel>>())
            {
                p.ValueRW.X += v.ValueRO.X * dt;
                p.ValueRW.Y += v.ValueRO.Y * dt;
                p.ValueRW.Z += v.ValueRO.Z * dt;
                sum += p.ValueRO.X;
            }
            Checksum = sum;
        }
    }

    [DisableAutoCreation]
    public partial struct BenchTouchSystem : ISystem
    {
        public int Count;

        public void OnUpdate(ref SystemState state)
        {
            int c = 0;
            foreach ((RefRO<BenchPos> _, RefRO<BenchVel> _) in SystemAPI.Query<RefRO<BenchPos>, RefRO<BenchVel>>())
                c++;
            Count = c;
        }
    }

    [BurstCompile(CompileSynchronously = true)]
    public unsafe struct SumPosJob : IJobChunk
    {
        [ReadOnly] public ComponentTypeHandle<BenchPos> PosHandle;
        [NativeDisableParallelForRestriction] public NativeArray<double> Partial;

        public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
        {
            BenchPos* p = (BenchPos*)chunk.GetRequiredComponentDataPtrRO(ref PosHandle);
            double s = 0.0;
            for (int i = 0; i < chunk.Count; i++)
                s += (double)p[i].X + (double)p[i].Y + (double)p[i].Z;
            Partial[unfilteredChunkIndex] = s;
        }
    }

    [BurstCompile(CompileSynchronously = true)]
    public unsafe struct PerturbRootsJob : IJobChunk
    {
        public ComponentTypeHandle<Unity.Transforms.LocalTransform> LtHandle;
        public float Offset;

        public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
        {
            var lt = (Unity.Transforms.LocalTransform*)chunk.GetRequiredComponentDataPtrRW(ref LtHandle);
            for (int i = 0; i < chunk.Count; i++)
                lt[i].Position = new float3(lt[i].Position.x + Offset, lt[i].Position.y, lt[i].Position.z);
        }
    }

    [BurstCompile(CompileSynchronously = true)]
    public unsafe struct SumLtwJob : IJobChunk
    {
        [ReadOnly] public ComponentTypeHandle<Unity.Transforms.LocalToWorld> LtwHandle;
        [NativeDisableParallelForRestriction] public NativeArray<double> Partial;

        public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
        {
            var ltw = (Unity.Transforms.LocalToWorld*)chunk.GetRequiredComponentDataPtrRO(ref LtwHandle);
            double s = 0.0;
            for (int i = 0; i < chunk.Count; i++)
            {
                float3 pos = ltw[i].Position;
                s += (double)pos.x + (double)pos.y + (double)pos.z;
            }
            Partial[unfilteredChunkIndex] = s;
        }
    }
}
