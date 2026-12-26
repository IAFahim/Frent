using System;
using System.Collections.Generic;
using System.Diagnostics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Jobs.LowLevel.Unsafe;
using Unity.Transforms;

namespace FrentEntitiesBenchmarks
{
    public struct BenchRow
    {
        public string Name;
        public int N;
        public int Threads;
        public double NsPerEntity;
        public double MedianMs;
        public double Checksum;
        public int WitnessHits;
    }

    public static class BenchSuite
    {
        public static List<BenchRow> RunAll(bool quick)
        {
            var rows = new List<BenchRow>();
            int[] sizes = quick ? new int[] { 100_000 } : new int[] { 100_000, 1_000_000 };
            int[] threadCounts = new int[] { 1, 8 };

            for (int si = 0; si < sizes.Length; si++)
            {
                int n = sizes[si];
                int iters = n >= 1_000_000 ? 15 : 40;
                int warm = n >= 1_000_000 ? 4 : 10;

                for (int ti = 0; ti < threadCounts.Length; ti++)
                {
                    int threads = threadCounts[ti];
                    JobsUtility.JobWorkerCount = threads;

                    rows.Add(RunIntegrateChunk(n, threads, warm, iters, masked: false));
                    rows.Add(RunIntegrateEntity(n, threads, warm, iters, masked: false));
                    rows.Add(RunIntegrateChunk(n, threads, warm, iters, masked: true));
                    rows.Add(RunIntegrateEntity(n, threads, warm, iters, masked: true));
                    rows.Add(RunRandomLookup(n, threads, warm, iters));
                }

                JobsUtility.JobWorkerCount = 1;
                rows.Add(RunSysApiQuery(n, warm, iters));
            }

            JobsUtility.JobWorkerCount = 8;
            rows.Add(RunEcbParallel(100_000, 8));

            for (int ti = 0; ti < threadCounts.Length; ti++)
            {
                int threads = threadCounts[ti];
                JobsUtility.JobWorkerCount = threads;
                rows.Add(RunTransformsRoots(100_000, threads, noChange: false));
                rows.Add(RunTransformsHierarchies(10_000, 10, threads));
            }
            JobsUtility.JobWorkerCount = 8;
            rows.Add(RunTransformsRoots(100_000, 8, noChange: true));

            return rows;
        }

        private static double MedianMs(long[] ticks)
        {
            Array.Sort(ticks);
            return ticks[ticks.Length / 2] * 1000.0 / Stopwatch.Frequency;
        }

        private static double ChecksumPos(World world)
        {
            EntityQuery q = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<BenchPos>());
            int chunks = q.CalculateChunkCountWithoutFiltering();
            var partial = new NativeArray<double>(chunks, Allocator.TempJob);
            new SumPosJob
            {
                PosHandle = world.EntityManager.GetComponentTypeHandle<BenchPos>(true),
                Partial = partial
            }.Run(q);
            double sum = 0.0;
            for (int i = 0; i < chunks; i++) sum += partial[i];
            partial.Dispose();
            return sum;
        }

        private static double ChecksumLtw(World world, EntityQuery q)
        {
            int chunks = q.CalculateChunkCountWithoutFiltering();
            var partial = new NativeArray<double>(chunks, Allocator.TempJob);
            new SumLtwJob
            {
                LtwHandle = world.EntityManager.GetComponentTypeHandle<LocalToWorld>(true),
                Partial = partial
            }.Run(q);
            double sum = 0.0;
            for (int i = 0; i < chunks; i++) sum += partial[i];
            partial.Dispose();
            return sum;
        }

        private static void PopulateMove(EntityManager em, int n, bool withActive, bool runsOf64)
        {
            EntityArchetype arch = withActive
                ? em.CreateArchetype(ComponentType.ReadWrite<BenchPos>(), ComponentType.ReadWrite<BenchVel>(), ComponentType.ReadWrite<BenchActive>())
                : em.CreateArchetype(ComponentType.ReadWrite<BenchPos>(), ComponentType.ReadWrite<BenchVel>());
            var entities = new NativeArray<Entity>(n, Allocator.Temp);
            em.CreateEntity(arch, entities);
            for (int i = 0; i < n; i++)
            {
                em.SetComponentData(entities[i], new BenchPos { X = i * 0.001f, Y = 1f, Z = 2f });
                em.SetComponentData(entities[i], new BenchVel { X = 0.5f, Y = -0.25f, Z = 0.125f });
                if (withActive && runsOf64)
                    em.SetComponentEnabled<BenchActive>(entities[i], ((i >> 6) & 1) == 0);
            }
            entities.Dispose();
        }

        private static BenchRow RunIntegrateChunk(int n, int threads, int warm, int iters, bool masked)
        {
            using var world = new World("bench_chunk");
            EntityManager em = world.EntityManager;
            PopulateMove(em, n, masked, masked);
            EntityQuery q = masked
                ? em.CreateEntityQuery(ComponentType.ReadWrite<BenchPos>(), ComponentType.ReadOnly<BenchVel>(), ComponentType.ReadOnly<BenchActive>())
                : em.CreateEntityQuery(ComponentType.ReadWrite<BenchPos>(), ComponentType.ReadOnly<BenchVel>());
            var witness = new NativeArray<int>(1, Allocator.Persistent);
            var posH = em.GetComponentTypeHandle<BenchPos>(false);
            var velH = em.GetComponentTypeHandle<BenchVel>(true);
            var job = new IntegrateChunkJob { PosHandle = posH, VelHandle = velH, Witness = new BenchWitness { Hits = witness }, Dt = 0.016f };

            for (int i = 0; i < warm; i++)
            {
                if (threads == 1) job.Run(q);
                else job.ScheduleParallel(q, default).Complete();
            }
            witness[0] = 0;
            var ticks = new long[iters];
            for (int i = 0; i < iters; i++)
            {
                long t0 = Stopwatch.GetTimestamp();
                if (threads == 1) job.Run(q);
                else job.ScheduleParallel(q, default).Complete();
                ticks[i] = Stopwatch.GetTimestamp() - t0;
            }
            double med = MedianMs(ticks);
            double sum = ChecksumPos(world);
            int hits = witness[0];
            witness.Dispose();
            return new BenchRow
            {
                Name = masked ? "IJobChunk_Mask50" : "IJobChunk_PosVel",
                N = n,
                Threads = threads,
                MedianMs = med,
                NsPerEntity = med * 1_000_000.0 / n,
                Checksum = sum,
                WitnessHits = hits
            };
        }

        private static BenchRow RunIntegrateEntity(int n, int threads, int warm, int iters, bool masked)
        {
            using var world = new World("bench_entity");
            EntityManager em = world.EntityManager;
            PopulateMove(em, n, masked, masked);
            EntityQuery q = masked
                ? em.CreateEntityQuery(ComponentType.ReadWrite<BenchPos>(), ComponentType.ReadOnly<BenchVel>(), ComponentType.ReadOnly<BenchActive>())
                : em.CreateEntityQuery(ComponentType.ReadWrite<BenchPos>(), ComponentType.ReadOnly<BenchVel>());
            var witness = new NativeArray<int>(1, Allocator.Persistent);
            SystemHandle sh = world.GetOrCreateSystem<EntityJobBenchSystem>();
            ref EntityJobBenchSystem sys = ref world.Unmanaged.GetUnsafeSystemRef<EntityJobBenchSystem>(sh);
            sys.Query = q;
            sys.Witness = new BenchWitness { Hits = witness };
            sys.Masked = masked;
            sys.Threads = threads;
            sys.Warm = warm;
            sys.Iters = iters;
            sh.Update(world.Unmanaged);
            double med = world.Unmanaged.GetUnsafeSystemRef<EntityJobBenchSystem>(sh).MedianMs;
            double sum = ChecksumPos(world);
            int hits = witness[0];
            witness.Dispose();
            return new BenchRow
            {
                Name = masked ? "IJobEntity_Mask50" : "IJobEntity_PosVel",
                N = n,
                Threads = threads,
                MedianMs = med,
                NsPerEntity = med * 1_000_000.0 / n,
                Checksum = sum,
                WitnessHits = hits
            };
        }

        private static BenchRow RunSysApiQuery(int n, int warm, int iters)
        {
            using var world = new World("bench_sysapi");
            PopulateMove(world.EntityManager, n, false, false);
            var witness = new NativeArray<int>(1, Allocator.Persistent);
            SystemHandle sh = world.GetOrCreateSystem<BenchSysApiSystem>();
            world.Unmanaged.GetUnsafeSystemRef<BenchSysApiSystem>(sh).Witness = new BenchWitness { Hits = witness };
            for (int i = 0; i < warm; i++) sh.Update(world.Unmanaged);
            witness[0] = 0;
            var ticks = new long[iters];
            for (int i = 0; i < iters; i++)
            {
                long t0 = Stopwatch.GetTimestamp();
                sh.Update(world.Unmanaged);
                ticks[i] = Stopwatch.GetTimestamp() - t0;
            }
            double med = MedianMs(ticks);
            int hits = witness[0];
            witness.Dispose();
            EntityQuery q = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<BenchPos>());
            return new BenchRow
            {
                Name = "SystemAPI_Query_PosVel",
                N = n,
                Threads = 1,
                MedianMs = med,
                NsPerEntity = med * 1_000_000.0 / n,
                Checksum = ChecksumPos(world),
                WitnessHits = hits
            };
        }

        private static BenchRow RunRandomLookup(int n, int threads, int warm, int iters)
        {
            using var world = new World("bench_lookup");
            EntityManager em = world.EntityManager;
            EntityArchetype arch = em.CreateArchetype(ComponentType.ReadWrite<BenchPos>(), ComponentType.ReadWrite<BenchVel>());
            var entities = new NativeArray<Entity>(n, Allocator.Persistent);
            em.CreateEntity(arch, entities);
            for (int i = 0; i < n; i++)
                em.SetComponentData(entities[i], new BenchPos { X = i * 0.01f, Y = 1f, Z = 2f });

            uint rng = 0x9E3779B9u;
            for (int i = n - 1; i > 0; i--)
            {
                rng ^= rng << 13;
                rng ^= rng >> 17;
                rng ^= rng << 5;
                int j = (int)(rng % (uint)(i + 1));
                Entity tmp = entities[i];
                entities[i] = entities[j];
                entities[j] = tmp;
            }

            int stride = 256;
            int groups = (n + stride - 1) / stride;
            var outSums = new NativeArray<float>(groups, Allocator.Persistent);
            var witness = new NativeArray<int>(1, Allocator.Persistent);
            SystemHandle sh = world.GetOrCreateSystem<LookupBenchSystem>();
            ref LookupBenchSystem sys = ref world.Unmanaged.GetUnsafeSystemRef<LookupBenchSystem>(sh);
            sys.Targets = entities;
            sys.OutSums = outSums;
            sys.Witness = new BenchWitness { Hits = witness };
            sys.Stride = stride;
            sys.Groups = groups;
            sys.Threads = threads;
            sys.Warm = warm;
            sys.Iters = iters;
            sh.Update(world.Unmanaged);
            double med = world.Unmanaged.GetUnsafeSystemRef<LookupBenchSystem>(sh).MedianMs;
            double sum = 0.0;
            for (int i = 0; i < groups; i++) sum += outSums[i];
            int hits = witness[0];
            entities.Dispose();
            outSums.Dispose();
            witness.Dispose();
            return new BenchRow
            {
                Name = "ComponentLookup_Random",
                N = n,
                Threads = threads,
                MedianMs = med,
                NsPerEntity = med * 1_000_000.0 / n,
                Checksum = sum,
                WitnessHits = hits
            };
        }

        private static BenchRow RunEcbParallel(int n, int threads)
        {
            const int iters = 7;
            var ticks = new long[iters];
            int hits = 0;
            double sum = 0.0;
            var witness = new NativeArray<int>(1, Allocator.Persistent);
            for (int it = 0; it < iters; it++)
            {
                using var world = new World("bench_ecb");
                EntityManager em = world.EntityManager;
                var entities = new NativeArray<Entity>(n, Allocator.Persistent);
                em.CreateEntity(em.CreateArchetype(ComponentType.ReadWrite<BenchPos>()), entities);
                using var ecb = new EntityCommandBuffer(Allocator.TempJob);
                int batch = 256;
                int groups = (n + batch - 1) / batch;
                var job = new EcbRecordJob
                {
                    Entities = entities,
                    Ecb = ecb.AsParallelWriter(),
                    Witness = new BenchWitness { Hits = witness },
                    Batch = batch
                };
                if (it == 0) witness[0] = 0;
                long t0 = Stopwatch.GetTimestamp();
                job.Schedule(groups, 4).Complete();
                ecb.Playback(em);
                ticks[it] = Stopwatch.GetTimestamp() - t0;
                EntityQuery qs = em.CreateEntityQuery(ComponentType.ReadOnly<BenchScore>());
                sum = qs.CalculateEntityCount();
                hits = witness[0];
                entities.Dispose();
            }
            witness.Dispose();
            double med = MedianMs(ticks);
            return new BenchRow
            {
                Name = "ECB_Parallel_AddPlay",
                N = n,
                Threads = threads,
                MedianMs = med,
                NsPerEntity = med * 1_000_000.0 / n,
                Checksum = sum,
                WitnessHits = hits
            };
        }

        private static BenchRow RunTransformsRoots(int n, int threads, bool noChange)
        {
            using var world = new World("bench_tr_roots");
            EntityManager em = world.EntityManager;
            TransformSystemGroup tsg = world.GetOrCreateSystemManaged<TransformSystemGroup>();
            tsg.AddSystemToUpdateList(world.GetOrCreateSystem<ParentSystem>());
            tsg.AddSystemToUpdateList(world.GetOrCreateSystem<LocalToWorldSystem>());

            EntityArchetype arch = em.CreateArchetype(ComponentType.ReadWrite<LocalTransform>(), ComponentType.ReadWrite<LocalToWorld>());
            var entities = new NativeArray<Entity>(n, Allocator.Temp);
            em.CreateEntity(arch, entities);
            for (int i = 0; i < n; i++)
                em.SetComponentData(entities[i], LocalTransform.FromPosition(i * 0.01f, 1f, 2f));
            entities.Dispose();

            EntityQuery ltQ = em.CreateEntityQuery(ComponentType.ReadWrite<LocalTransform>());
            EntityQuery ltwQ = em.CreateEntityQuery(ComponentType.ReadOnly<LocalToWorld>());
            for (int w = 0; w < 5; w++)
            {
                if (!noChange)
                    new PerturbRootsJob { LtHandle = em.GetComponentTypeHandle<LocalTransform>(false), Offset = 0.01f }.ScheduleParallel(ltQ, default).Complete();
                tsg.Update();
            }

            const int iters = 20;
            var ticks = new long[iters];
            for (int i = 0; i < iters; i++)
            {
                if (!noChange)
                    new PerturbRootsJob { LtHandle = em.GetComponentTypeHandle<LocalTransform>(false), Offset = 0.01f }.ScheduleParallel(ltQ, default).Complete();
                long t0 = Stopwatch.GetTimestamp();
                tsg.Update();
                em.CompleteAllTrackedJobs();
                ticks[i] = Stopwatch.GetTimestamp() - t0;
            }
            double med = MedianMs(ticks);
            return new BenchRow
            {
                Name = noChange ? "Transforms_Roots_NoChg" : "Transforms_Roots_Chg",
                N = n,
                Threads = threads,
                MedianMs = med,
                NsPerEntity = med * 1_000_000.0 / n,
                Checksum = ChecksumLtw(world, ltwQ),
                WitnessHits = 0
            };
        }

        private static BenchRow RunTransformsHierarchies(int rootCount, int chainLen, int threads)
        {
            using var world = new World("bench_tr_hier");
            EntityManager em = world.EntityManager;
            TransformSystemGroup tsg = world.GetOrCreateSystemManaged<TransformSystemGroup>();
            tsg.AddSystemToUpdateList(world.GetOrCreateSystem<ParentSystem>());
            tsg.AddSystemToUpdateList(world.GetOrCreateSystem<LocalToWorldSystem>());

            EntityArchetype rootArch = em.CreateArchetype(ComponentType.ReadWrite<LocalTransform>(), ComponentType.ReadWrite<LocalToWorld>());
            EntityArchetype childArch = em.CreateArchetype(ComponentType.ReadWrite<LocalTransform>(), ComponentType.ReadWrite<LocalToWorld>(), ComponentType.ReadWrite<Parent>());
            var roots = new NativeArray<Entity>(rootCount, Allocator.Temp);
            em.CreateEntity(rootArch, roots);
            var prev = new NativeArray<Entity>(rootCount, Allocator.Temp);
            for (int r = 0; r < rootCount; r++)
            {
                em.SetComponentData(roots[r], LocalTransform.FromPosition(r * 0.1f, 0f, 0f));
                prev[r] = roots[r];
            }
            var layer = new NativeArray<Entity>(rootCount, Allocator.Temp);
            for (int d = 1; d < chainLen; d++)
            {
                em.CreateEntity(childArch, layer);
                for (int r = 0; r < rootCount; r++)
                {
                    em.SetComponentData(layer[r], LocalTransform.FromPosition(0f, 1f, 0f));
                    em.SetComponentData(layer[r], new Parent { Value = prev[r] });
                    prev[r] = layer[r];
                }
            }
            roots.Dispose();
            prev.Dispose();
            layer.Dispose();

            EntityQuery ltQ = em.CreateEntityQuery(ComponentType.ReadWrite<LocalTransform>());
            EntityQuery ltwQ = em.CreateEntityQuery(ComponentType.ReadOnly<LocalToWorld>());
            for (int w = 0; w < 4; w++)
            {
                new PerturbRootsJob { LtHandle = em.GetComponentTypeHandle<LocalTransform>(false), Offset = 0.01f }.ScheduleParallel(ltQ, default).Complete();
                tsg.Update();
            }

            const int iters = 15;
            var ticks = new long[iters];
            for (int i = 0; i < iters; i++)
            {
                new PerturbRootsJob { LtHandle = em.GetComponentTypeHandle<LocalTransform>(false), Offset = 0.01f }.ScheduleParallel(ltQ, default).Complete();
                long t0 = Stopwatch.GetTimestamp();
                tsg.Update();
                em.CompleteAllTrackedJobs();
                ticks[i] = Stopwatch.GetTimestamp() - t0;
            }
            int total = rootCount * chainLen;
            double med = MedianMs(ticks);
            return new BenchRow
            {
                Name = "Transforms_10kx10_Chg",
                N = total,
                Threads = threads,
                MedianMs = med,
                NsPerEntity = med * 1_000_000.0 / total,
                Checksum = ChecksumLtw(world, ltwQ),
                WitnessHits = 0
            };
        }
    }
}
