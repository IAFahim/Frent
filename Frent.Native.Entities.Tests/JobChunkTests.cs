using System.Collections.Generic;
using NUnit.Framework;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;

namespace UnityCompatTests
{
    public unsafe struct IntegrateChunkJob : IJobChunk
    {
        public ComponentTypeHandle<Pos> PosHandle;
        [ReadOnly] public ComponentTypeHandle<Vel> VelHandle;
        public float Dt;

        public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
        {
            var p = (Pos*)chunk.GetRequiredComponentDataPtrRW(ref PosHandle);
            var v = (Vel*)chunk.GetRequiredComponentDataPtrRO(ref VelHandle);
            var enumerator = new ChunkEntityEnumerator(useEnabledMask, chunkEnabledMask, chunk.Count);
            while (enumerator.NextEntityIndex(out int i))
            {
                p[i].X += v[i].X * Dt;
                p[i].Y += v[i].Y * Dt;
                p[i].Z += v[i].Z * Dt;
            }
        }
    }

    public unsafe struct RecordSubChunksJob : IJobChunk
    {
        public EntityTypeHandle EntityHandle;
        public ComponentTypeHandle<Tiny> TinyHandle;
        [NativeDisableParallelForRestriction] public NativeArray<int> Counts;
        [NativeDisableParallelForRestriction] public NativeArray<int> Observed;

        public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
        {
            NativeArray<Entity> entities = chunk.GetNativeArray(EntityHandle);
            var tinies = (Tiny*)chunk.GetRequiredComponentDataPtrRO(ref TinyHandle);
            Counts[unfilteredChunkIndex] = chunk.Count;
            for (int i = 0; i < chunk.Count; i++)
            {
                Assert.That(entities[i].Index, Is.GreaterThanOrEqualTo(0));
                Observed[tinies[i].Value] = unfilteredChunkIndex;
            }
        }
    }

    public struct VersionProbeJob : IJobChunk
    {
        [ReadOnly] public ComponentTypeHandle<Pos> PosHandle;
        public uint LastSystemVersion;
        [NativeDisableParallelForRestriction] public NativeArray<int> Result;

        public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
        {
            if (chunk.DidChange(ref PosHandle, LastSystemVersion)) Result[0]++;
            if (chunk.DidOrderChange(LastSystemVersion)) Result[1]++;
        }
    }

    public class JobChunkTests
    {
        [Test]
        public void Run_Schedule_ScheduleParallel_AndEnabledMask()
        {
            using var world = new World("jobchunk");
            EntityManager em = world.EntityManager;
            EntityArchetype arch = em.CreateArchetype(ComponentType.ReadWrite<Pos>(), ComponentType.ReadOnly<Vel>(), ComponentType.ReadWrite<ActiveFlag>());
            const int n = 1000;
            using var entities = new NativeArray<Entity>(n, Allocator.Temp);
            em.CreateEntity(arch, entities);
            for (int i = 0; i < n; i++)
            {
                em.SetComponentData(entities[i], new Pos { X = i, Y = 0, Z = 0 });
                em.SetComponentData(entities[i], new Vel { X = 1, Y = 2, Z = 3 });
                em.SetComponentEnabled<ActiveFlag>(entities[i], (i & 1) == 0);
            }

            EntityQuery q = em.CreateEntityQuery(ComponentType.ReadWrite<Pos>(), ComponentType.ReadOnly<Vel>(), ComponentType.ReadOnly<ActiveFlag>());
            var job = new IntegrateChunkJob
            {
                PosHandle = em.GetComponentTypeHandle<Pos>(false),
                VelHandle = em.GetComponentTypeHandle<Vel>(true),
                Dt = 1f
            };
            job.Run(q);

            job.PosHandle = em.GetComponentTypeHandle<Pos>(false);
            JobHandle h1 = job.Schedule(q);
            h1.Complete();

            job.PosHandle = em.GetComponentTypeHandle<Pos>(false);
            JobHandle h2 = job.ScheduleParallel(q);
            h2.Complete();

            for (int i = 0; i < n; i++)
            {
                Pos p = em.GetComponentData<Pos>(entities[i]);
                float expectedX = (i & 1) == 0 ? i + 3f : i;
                Assert.That(p.X, Is.EqualTo(expectedX).Within(1e-5f));
                Assert.That(p.Y, Is.EqualTo((i & 1) == 0 ? 6f : 0f).Within(1e-5f));
            }
        }

        [Test]
        public void SubChunking_SlicesPhysicalChunksLargerThan128()
        {
            using var world = new World("subchunk");
            EntityManager em = world.EntityManager;
            EntityArchetype arch = em.CreateArchetype(ComponentType.ReadWrite<Tiny>());
            const int n = 500;
            using var entities = new NativeArray<Entity>(n, Allocator.Temp);
            em.CreateEntity(arch, entities);
            for (int i = 0; i < n; i++) em.SetComponentData(entities[i], new Tiny { Value = i });

            EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<Tiny>());
            int subCount = q.CalculateChunkCountWithoutFiltering();
            Assert.That(subCount, Is.EqualTo(4));

            using var counts = new NativeArray<int>(subCount, Allocator.Temp);
            using var observed = new NativeArray<int>(n, Allocator.Temp);
            for (int i = 0; i < n; i++) observed[i] = -1;

            var job = new RecordSubChunksJob
            {
                EntityHandle = em.GetEntityTypeHandle(),
                TinyHandle = em.GetComponentTypeHandle<Tiny>(true),
                Counts = counts,
                Observed = observed
            };
            job.Run(q);

            var seen = new HashSet<int>();
            int total = 0;
            for (int i = 0; i < subCount; i++)
            {
                Assert.That(counts[i], Is.InRange(1, ArchetypeChunk.MaxEntitiesPerChunk));
                total += counts[i];
                seen.Add(i);
            }
            Assert.That(total, Is.EqualTo(n));
            Assert.That(seen.Count, Is.EqualTo(subCount));
            for (int i = 0; i < n; i++)
                Assert.That(observed[i], Is.InRange(0, subCount - 1));
        }

        [Test]
        public unsafe void DidChange_AndDidOrderChange_DetectStructuralMove()
        {
            using var world = new World("versions");
            EntityManager em = world.EntityManager;
            Entity e = em.CreateEntity(ComponentType.ReadWrite<Pos>());
            em.SetComponentData(e, new Pos { X = 42 });

            world.Unmanaged.Runtime->World.IncrementVersion();
            uint v = world.Unmanaged.Runtime->World.GlobalVersion;
            world.Unmanaged.Runtime->World.IncrementVersion();

            em.AddComponent<MarkerA>(e);

            EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<Pos>(), ComponentType.ReadOnly<MarkerA>());
            using var res = new NativeArray<int>(2, Allocator.Temp);
            new VersionProbeJob
            {
                PosHandle = em.GetComponentTypeHandle<Pos>(true),
                LastSystemVersion = v,
                Result = res
            }.Run(q);

            Assert.That(res[1], Is.EqualTo(1));
        }
    }
}
