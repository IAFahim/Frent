using System;
using System.Threading;
using NUnit.Framework;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Jobs;
using Unity.Jobs.LowLevel.Unsafe;

namespace UnityCompatTests
{
    public unsafe partial class ParityGapTests
    {
        [WithOptions(EntityQueryOptions.IncludeDisabledEntities)]
        public partial struct CountAllPosJob : IJobEntity
        {
            public NativeArray<int> Counter;
            public void Execute(in Pos p)
            {
                Counter[0] = Counter[0] + 1;
            }
        }

        [WithOptions(EntityQueryOptions.IncludeDisabledEntities)]
        public partial struct IndexInQueryPosJob : IJobEntity
        {
            public NativeArray<float> Output;
            public void Execute(in Pos p, [EntityIndexInQuery] int index)
            {
                Output[index] = p.X;
            }
        }

        public struct CountChunksJob : IJobChunk
        {
            public int Entities;
            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                Entities += chunk.Count;
            }
        }

        public struct ChangeFilterSystem : ISystem
        {
            public EntityQuery ChangedPosQuery;
            public EntityQuery OrderQuery;
            public int ChangedCount;
            public int ChangedEntityCount;
            public bool ChangedEmpty;
            public int ChunkJobEntities;
            public int OrderCount;

            public void OnCreate(ref SystemState state)
            {
                ChangedPosQuery = state.GetEntityQuery(ComponentType.ReadOnly<Pos>());
                ChangedPosQuery.SetChangedVersionFilter(ComponentType.ReadOnly<Pos>());
                OrderQuery = state.GetEntityQuery(ComponentType.ReadOnly<Pos>());
                OrderQuery.SetOrderVersionFilter();
            }

            public void OnUpdate(ref SystemState state)
            {
                ChangedEmpty = ChangedPosQuery.IsEmpty;
                ChangedCount = ChangedPosQuery.CalculateEntityCount();
                using NativeArray<Entity> ents = ChangedPosQuery.ToEntityArray(Allocator.Temp);
                ChangedEntityCount = ents.Length;
                var job = new CountChunksJob();
                job.RunByRef(ChangedPosQuery);
                ChunkJobEntities = job.Entities;
                OrderCount = OrderQuery.CalculateEntityCount();
            }
        }

        public struct DisabledSysApiSystem : ISystem
        {
            public int DefaultCount;
            public int IncludedCount;

            public void OnUpdate(ref SystemState state)
            {
                DefaultCount = 0;
                foreach (RefRO<Pos> _ in SystemAPI.Query<RefRO<Pos>>())
                    DefaultCount++;

                IncludedCount = 0;
                foreach (RefRO<Pos> _ in SystemAPI.Query<RefRO<Pos>>().WithOptions(EntityQueryOptions.IncludeDisabledEntities))
                    IncludedCount++;
            }
        }

        [Test]
        public void DisabledTag_ExcludedByDefault_IncludedByOptionAndGetAll()
        {
            using var world = new World("disabled_test");
            EntityManager em = world.EntityManager;
            Entity a = em.CreateEntity(ComponentType.ReadWrite<Pos>());
            Entity b = em.CreateEntity(ComponentType.ReadWrite<Pos>(), ComponentType.ReadWrite<Disabled>());
            Entity c = em.CreateEntity(ComponentType.ReadWrite<Pos>(), ComponentType.ReadWrite<Prefab>());
            em.SetComponentData(a, new Pos { X = 1f });
            em.SetComponentData(b, new Pos { X = 2f });
            em.SetComponentData(c, new Pos { X = 3f });

            EntityQuery qDefault = em.CreateEntityQuery(ComponentType.ReadOnly<Pos>());
            Assert.That(qDefault.CalculateEntityCount(), Is.EqualTo(1));

            EntityQuery qDescInc = em.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Pos>() },
                Options = EntityQueryOptions.IncludeDisabledEntities
            });
            Assert.That(qDescInc.CalculateEntityCount(), Is.EqualTo(2));

            EntityQuery qBuilderInc = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<Pos>()
                .WithOptions(EntityQueryOptions.IncludeDisabledEntities)
                .Build(em);
            Assert.That(qBuilderInc.CalculateEntityCount(), Is.EqualTo(2));

            EntityQuery qExplicitDisabled = em.CreateEntityQuery(ComponentType.ReadOnly<Pos>(), ComponentType.ReadOnly<Disabled>());
            Assert.That(qExplicitDisabled.CalculateEntityCount(), Is.EqualTo(1));

            using NativeArray<Entity> allEnts = em.GetAllEntities(Allocator.Temp);
            Assert.That(allEnts.Length, Is.GreaterThanOrEqualTo(3));
            Assert.That(allEnts.ToArray(), Does.Contain(a));
            Assert.That(allEnts.ToArray(), Does.Contain(b));
            Assert.That(allEnts.ToArray(), Does.Contain(c));

            using NativeArray<ArchetypeChunk> allChunks = em.GetAllChunks(Allocator.Temp);
            int chunkEntitySum = 0;
            for (int i = 0; i < allChunks.Length; i++) chunkEntitySum += allChunks[i].Count;
            Assert.That(chunkEntitySum, Is.EqualTo(allEnts.Length));

            using var counter = new NativeArray<int>(1, Allocator.TempJob);
            new CountAllPosJob { Counter = counter }.Run(qBuilderInc);
            Assert.That(counter[0], Is.EqualTo(2));

            SystemHandle sh = world.GetOrCreateSystem<DisabledSysApiSystem>();
            sh.Update(world.Unmanaged);
            ref DisabledSysApiSystem sys = ref world.Unmanaged.GetUnsafeSystemRef<DisabledSysApiSystem>(sh);
            Assert.That(sys.DefaultCount, Is.EqualTo(1));
            Assert.That(sys.IncludedCount, Is.EqualTo(2));
        }

        [Test]
        public void EntityQueryBuilder_AddAdditionalQuery_DeduplicatesOverlappingClauses()
        {
            using var world = new World("multi_query");
            EntityManager em = world.EntityManager;
            Entity onlyA = em.CreateEntity(ComponentType.ReadWrite<MarkerA>(), ComponentType.ReadWrite<Pos>());
            Entity onlyB = em.CreateEntity(ComponentType.ReadWrite<MarkerB>(), ComponentType.ReadWrite<Pos>());
            Entity both = em.CreateEntity(ComponentType.ReadWrite<MarkerA>(), ComponentType.ReadWrite<MarkerB>(), ComponentType.ReadWrite<Pos>());
            em.CreateEntity(ComponentType.ReadWrite<Score>());
            em.SetComponentData(onlyA, new Pos { X = 1f });
            em.SetComponentData(onlyB, new Pos { X = 2f });
            em.SetComponentData(both, new Pos { X = 3f });

            EntityQuery q = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<MarkerA>()
                .AddAdditionalQuery()
                .WithAll<MarkerB>()
                .Build(em);

            Assert.That(q.IsEmpty, Is.False);
            Assert.That(q.CalculateEntityCount(), Is.EqualTo(3));
            Assert.That(q.CalculateEntityCountWithoutFiltering(), Is.EqualTo(3));
            Assert.That(q.CalculateChunkCount(), Is.EqualTo(3));
            Assert.That(q.CalculateChunkCountWithoutFiltering(), Is.EqualTo(3));

            using NativeArray<Entity> ents = q.ToEntityArray(Allocator.Temp);
            Assert.That(ents.Length, Is.EqualTo(3));

            using NativeArray<Pos> posArr = q.ToComponentDataArray<Pos>(Allocator.Temp);
            float sum = 0f;
            for (int i = 0; i < posArr.Length; i++) sum += posArr[i].X;
            Assert.That(sum, Is.EqualTo(6f));

            using NativeArray<ArchetypeChunk> chunks = q.ToArchetypeChunkArray(Allocator.Temp);
            Assert.That(chunks.Length, Is.EqualTo(3));

            em.DestroyEntity(q);
            Assert.That(q.IsEmpty, Is.True);
            Assert.That(q.CalculateEntityCount(), Is.EqualTo(0));
            Assert.That(em.Exists(onlyA), Is.False);
            Assert.That(em.Exists(onlyB), Is.False);
            Assert.That(em.Exists(both), Is.False);
        }

        [Test]
        public void ChangeAndOrderFilters_TrackLiveLastSystemVersionAcrossTicks()
        {
            using var world = new World("change_ver");
            EntityManager em = world.EntityManager;
            Entity e = em.CreateEntity(ComponentType.ReadWrite<Pos>());
            em.SetComponentData(e, new Pos { X = 1f });

            SystemHandle sh = world.GetOrCreateSystem<ChangeFilterSystem>();

            sh.Update(world.Unmanaged);
            ref ChangeFilterSystem s1 = ref world.Unmanaged.GetUnsafeSystemRef<ChangeFilterSystem>(sh);
            Assert.That(s1.ChangedEmpty, Is.False);
            Assert.That(s1.ChangedCount, Is.EqualTo(1));
            Assert.That(s1.ChangedEntityCount, Is.EqualTo(1));
            Assert.That(s1.ChunkJobEntities, Is.EqualTo(1));
            Assert.That(s1.OrderCount, Is.EqualTo(1));

            sh.Update(world.Unmanaged);
            ref ChangeFilterSystem s2 = ref world.Unmanaged.GetUnsafeSystemRef<ChangeFilterSystem>(sh);
            Assert.That(s2.ChangedEmpty, Is.True);
            Assert.That(s2.ChangedCount, Is.EqualTo(0));
            Assert.That(s2.ChangedEntityCount, Is.EqualTo(0));
            Assert.That(s2.ChunkJobEntities, Is.EqualTo(0));
            Assert.That(s2.OrderCount, Is.EqualTo(0));

            em.SetComponentData(e, new Pos { X = 5f });
            sh.Update(world.Unmanaged);
            ref ChangeFilterSystem s3 = ref world.Unmanaged.GetUnsafeSystemRef<ChangeFilterSystem>(sh);
            Assert.That(s3.ChangedEmpty, Is.False);
            Assert.That(s3.ChangedCount, Is.EqualTo(1));
            Assert.That(s3.ChangedEntityCount, Is.EqualTo(1));
            Assert.That(s3.ChunkJobEntities, Is.EqualTo(1));
            Assert.That(s3.OrderCount, Is.EqualTo(0));

            Entity e2 = em.CreateEntity(ComponentType.ReadWrite<Pos>());
            em.SetComponentData(e2, new Pos { X = 9f });
            sh.Update(world.Unmanaged);
            ref ChangeFilterSystem s4 = ref world.Unmanaged.GetUnsafeSystemRef<ChangeFilterSystem>(sh);
            Assert.That(s4.OrderCount, Is.EqualTo(2));
        }

        [Test]
        public void EntityCommandBuffer_StagedBuffers_AndMultiPlayback_NoLeaks()
        {
            long liveBefore = UnsafeUtility.LiveBlocks;
            using var world = new World("ecb_staged");
            EntityManager em = world.EntityManager;

            Entity existing = em.CreateEntity(ComponentType.ReadWrite<Pos>());
            DynamicBuffer<IntElem> existingBuf = em.AddBuffer<IntElem>(existing);
            existingBuf.Add(new IntElem { Value = 999 });

            using (var ecb = new EntityCommandBuffer(Allocator.Temp))
            {
                Entity deferred = ecb.CreateEntity();
                DynamicBuffer<IntElem> added = ecb.AddBuffer<IntElem>(deferred);
                for (int i = 0; i < 12; i++) added.Add(new IntElem { Value = i });
                ecb.AppendToBuffer(deferred, new IntElem { Value = 100 });

                DynamicBuffer<IntElem> replaced = ecb.SetBuffer<IntElem>(existing);
                replaced.Add(new IntElem { Value = 10 });
                replaced.Add(new IntElem { Value = 20 });

                var pw = ecb.AsParallelWriter();
                Entity deferredPar = pw.CreateEntity(3);
                DynamicBuffer<IntElem> parAdd = pw.AddBuffer<IntElem>(3, deferredPar);
                for (int i = 0; i < 6; i++) parAdd.Add(new IntElem { Value = 50 + i });

                ecb.Playback(em);
            }

            DynamicBuffer<IntElem> afterExisting = em.GetBuffer<IntElem>(existing);
            Assert.That(afterExisting.Length, Is.EqualTo(2));
            Assert.That(afterExisting[0].Value, Is.EqualTo(10));
            Assert.That(afterExisting[1].Value, Is.EqualTo(20));

            EntityQuery bufQ = em.CreateEntityQuery(ComponentType.ReadOnly<IntElem>());
            using (NativeArray<Entity> bufEnts = bufQ.ToEntityArray(Allocator.Temp))
            {
                Assert.That(bufEnts.Length, Is.EqualTo(3));
                bool found13 = false;
                bool found6 = false;
                for (int i = 0; i < bufEnts.Length; i++)
                {
                    DynamicBuffer<IntElem> b = em.GetBuffer<IntElem>(bufEnts[i]);
                    if (b.Length == 13)
                    {
                        found13 = true;
                        Assert.That(b[0].Value, Is.EqualTo(0));
                        Assert.That(b[11].Value, Is.EqualTo(11));
                        Assert.That(b[12].Value, Is.EqualTo(100));
                    }
                    else if (b.Length == 6)
                    {
                        found6 = true;
                        Assert.That(b[0].Value, Is.EqualTo(50));
                        Assert.That(b[5].Value, Is.EqualTo(55));
                    }
                }
                Assert.That(found13, Is.True);
                Assert.That(found6, Is.True);
            }

            using (var multi = new EntityCommandBuffer(Allocator.Temp, PlaybackPolicy.MultiPlayback))
            {
                Entity spawned = multi.CreateEntity();
                multi.AddComponent(spawned, new Score { Value = 7 });
                DynamicBuffer<IntElem> mb = multi.AddBuffer<IntElem>(spawned);
                mb.Add(new IntElem { Value = 42 });

                multi.Playback(em);
                multi.Playback(em);
            }

            EntityQuery scoreQ = em.CreateEntityQuery(ComponentType.ReadOnly<Score>());
            Assert.That(scoreQ.CalculateEntityCount(), Is.EqualTo(2));
            using (NativeArray<Entity> scoreEnts = scoreQ.ToEntityArray(Allocator.Temp))
            {
                for (int i = 0; i < scoreEnts.Length; i++)
                {
                    Assert.That(em.GetComponentData<Score>(scoreEnts[i]).Value, Is.EqualTo(7));
                    Assert.That(em.GetBuffer<IntElem>(scoreEnts[i])[0].Value, Is.EqualTo(42));
                }
            }

            world.Dispose();
            Assert.That(UnsafeUtility.LiveBlocks, Is.EqualTo(liveBefore));
        }

        [Test]
        public void ArmNeonAndAvxRounding_AllMethodsExecuteWithAccurateSemantics()
        {
            v128 a = new v128(-1.5f, 2.5f, 3.5f, -4.25f);
            v128 b = new v128(1f, 2f, 3f, 4f);
            v128 c = new v128(0.5f, -0.5f, 1.5f, 2f);

            Assert.That(Arm.Neon.vabsq_f32(a).Float0, Is.EqualTo(1.5f));
            Assert.That(Arm.Neon.vaddq_f32(a, b).Float0, Is.EqualTo(-0.5f));
            Assert.That(Arm.Neon.vsubq_f32(b, a).Float0, Is.EqualTo(2.5f));
            Assert.That(Arm.Neon.vmulq_f32(a, b).Float1, Is.EqualTo(5f));
            Assert.That(Arm.Neon.vdivq_f32(b, new v128(2f)).Float3, Is.EqualTo(2f));
            Assert.That(Arm.Neon.vnegq_f32(b).Float2, Is.EqualTo(-3f));
            Assert.That(Arm.Neon.vfmaq_f32(a, b, c).Float0, Is.EqualTo(-1f));
            Assert.That(Arm.Neon.vgetq_lane_f32(b, 2), Is.EqualTo(3f));
            Assert.That(Arm.Neon.vmaxq_f32(a, b).Float0, Is.EqualTo(1f));
            Assert.That(Arm.Neon.vminq_f32(a, b).Float0, Is.EqualTo(-1.5f));
            Assert.That(float.IsNaN(Arm.Neon.vmaxq_f32(new v128(float.NaN), b).Float0), Is.True);
            Assert.That(float.IsNaN(Arm.Neon.vminq_f32(b, new v128(float.NaN)).Float0), Is.True);
            Assert.That(Arm.Neon.vmaxvq_f32(b), Is.EqualTo(4f));
            Assert.That(Arm.Neon.vpaddq_f32(b, c).Float0, Is.EqualTo(3f));
            Assert.That(Arm.Neon.vpaddq_f32(b, c).Float3, Is.EqualTo(3.5f));

            v128 rnd = Arm.Neon.vrndnq_f32(new v128(0.5f, 1.5f, 2.5f, -2.5f));
            Assert.That(rnd.Float0, Is.EqualTo(0f));
            Assert.That(rnd.Float1, Is.EqualTo(2f));
            Assert.That(rnd.Float2, Is.EqualTo(2f));
            Assert.That(rnd.Float3, Is.EqualTo(-2f));

            v128 cvtN = Arm.Neon.vcvtnq_s32_f32(new v128(2.5f, -2.5f, float.NaN, 1e20f));
            Assert.That(cvtN.SInt0, Is.EqualTo(2));
            Assert.That(cvtN.SInt1, Is.EqualTo(-2));
            Assert.That(cvtN.SInt2, Is.EqualTo(0));
            Assert.That(cvtN.SInt3, Is.EqualTo(int.MaxValue));

            v128 cvtU = Arm.Neon.vcvtnq_u32_f32(new v128(-3f, 2.5f, float.NaN, 1e20f));
            Assert.That(cvtU.UInt0, Is.EqualTo(0u));
            Assert.That(cvtU.UInt1, Is.EqualTo(2u));
            Assert.That(cvtU.UInt2, Is.EqualTo(0u));
            Assert.That(cvtU.UInt3, Is.EqualTo(uint.MaxValue));

            Assert.That(Arm.Neon.vcvtq_f32_s32(new v128(-3, 0, 5, 7)).Float2, Is.EqualTo(5f));
            Assert.That(Arm.Neon.vcvtq_s32_f32(new v128(2.9f, -2.9f, float.NaN, -1e20f)).SInt1, Is.EqualTo(-2));
            Assert.That(Arm.Neon.vcvtq_s32_f32(new v128(2.9f, -2.9f, float.NaN, -1e20f)).SInt3, Is.EqualTo(int.MinValue));

            v128 i1 = new v128(1, 2, 3, 4);
            v128 i2 = new v128(10, 20, 30, 40);
            Assert.That(Arm.Neon.vaddq_s32(i1, i2).SInt2, Is.EqualTo(33));
            Assert.That(Arm.Neon.vaddq_u32(i1, i2).UInt3, Is.EqualTo(44u));
            Assert.That(Arm.Neon.vaddvq_s32(i1), Is.EqualTo(10));
            Assert.That(Arm.Neon.vandq_u32(new v128(0xFFu), new v128(0x0Fu)).UInt0, Is.EqualTo(0x0Fu));
            Assert.That(Arm.Neon.vandq_u8(new v128((byte)0xF0), new v128((byte)0x3C)).Byte0, Is.EqualTo(0x30));
            Assert.That(Arm.Neon.vorrq_u32(new v128(1u), new v128(2u)).UInt0, Is.EqualTo(3u));
            Assert.That(Arm.Neon.vorrq_u8(new v128((byte)1), new v128((byte)4)).Byte0, Is.EqualTo(5));
            Assert.That(Arm.Neon.vsubq_u8(new v128((byte)1), new v128((byte)3)).Byte0, Is.EqualTo(254));
            Assert.That(Arm.Neon.vshlq_n_s32(i1, 2).SInt1, Is.EqualTo(8));
            Assert.That(Arm.Neon.vshlq_n_u32(i1, 3).UInt2, Is.EqualTo(24u));
            Assert.That(Arm.Neon.vshrq_n_u8(new v128((byte)0x80), 4).Byte0, Is.EqualTo(8));

            v128 dot = Arm.Neon.vdotq_s32(new v128(10, 0, 0, 0), new v128((sbyte)2), new v128((sbyte)-3));
            Assert.That(dot.SInt0, Is.EqualTo(-14));

            v64 s8lo = new v64(0x000000000000FE05UL);
            v128 widened = Arm.Neon.vmovl_s8(s8lo);
            Assert.That(widened.SShort0, Is.EqualTo(5));
            Assert.That(widened.SShort1, Is.EqualTo(-2));
            Assert.That(Arm.Neon.vmovl_high_s8(new v128(0UL, 0x000000000000FD04UL)).SShort1, Is.EqualTo(-3));
            Assert.That(Arm.Neon.vmovl_u16(new v64(0x0003000200010007UL)).UInt0, Is.EqualTo(7u));

            v64 l = Arm.Neon.vget_low_s16(widened);
            Assert.That(l.SShort0, Is.EqualTo(5));
            Assert.That(Arm.Neon.vget_low_s8(new v128(s8lo.ULong0, 0UL)).SByte0, Is.EqualTo(5));
            Assert.That(Arm.Neon.vcombine_s16(l, l).SShort4, Is.EqualTo(5));

            v64 sat8 = Arm.Neon.vqmovn_s16(new v128(0x00000000FF000100UL, 0UL));
            Assert.That(sat8.SByte0, Is.EqualTo(127));
            Assert.That(sat8.SByte1, Is.EqualTo(-128));
            v64 sat16 = Arm.Neon.vqmovn_s32(new v128(100000, -100000, 12, -34));
            Assert.That(sat16.SShort0, Is.EqualTo(short.MaxValue));
            Assert.That(sat16.SShort1, Is.EqualTo(short.MinValue));
            Assert.That(sat16.SShort2, Is.EqualTo(12));

            v128 mlalLo = Arm.Neon.vmlal_s16(new v128(1, 2, 3, 4), new v64(0x0001000200030004UL), new v64(0x0002000200020002UL));
            Assert.That(mlalLo.SInt0, Is.EqualTo(9));
            v128 mlalHi = Arm.Neon.vmlal_high_s16(new v128(1, 2, 3, 4), new v128(0UL, 0x0001000200030004UL), new v128(0UL, 0x0002000200020002UL));
            Assert.That(mlalHi.SInt0, Is.EqualTo(9));

            v128 tbl = new v128(10, 20, 30, 40);
            v128 tRes = Arm.Neon.vqtbl1q_u8(tbl, new v128(0, 4, 16, 255));
            Assert.That(tRes.Byte0, Is.EqualTo(10));
            Assert.That(tRes.Byte4, Is.EqualTo(20));
            Assert.That(tRes.Byte8, Is.EqualTo(0));
            Assert.That(tRes.Byte12, Is.EqualTo(0));

            Assert.That(Arm.Neon.vdupq_n_f32(3f).Float3, Is.EqualTo(3f));
            Assert.That(Arm.Neon.vdupq_n_s32(-7).SInt3, Is.EqualTo(-7));
            Assert.That(Arm.Neon.vdupq_n_u32(9u).UInt3, Is.EqualTo(9u));
            Assert.That(Arm.Neon.vdupq_n_u8(77).Byte15, Is.EqualTo(77));

            byte* scratch = stackalloc byte[32];
            Arm.Neon.vst1_s8(scratch, sat8);
            Assert.That(Arm.Neon.vld1_u16(scratch).UShort0, Is.EqualTo(sat8.UShort0));
            Arm.Neon.vst1q_f32(scratch, b);
            Assert.That(Arm.Neon.vld1q_f32(scratch).Float3, Is.EqualTo(4f));
            Arm.Neon.vst1q_s32(scratch, i1);
            Assert.That(Arm.Neon.vld1q_s8(scratch).SByte0, Is.EqualTo(1));
            Arm.Neon.vst1q_u32(scratch, i2);
            Assert.That(Arm.Neon.vld1q_u8(scratch).Byte0, Is.EqualTo(10));
            Arm.Neon.vst1q_u8(scratch, tbl);
            Assert.That(Arm.Neon.vld1q_u8(scratch).Byte4, Is.EqualTo(20));

            if (X86.Avx.IsAvxSupported)
            {
                v256 rv = new v256(1.4f, 1.6f, -1.4f, -1.6f, 2.5f, 3.5f, -2.5f, -3.5f);
                Assert.That(X86.Avx.mm256_round_ps(rv, 0).Float4, Is.EqualTo(2f));
                Assert.That(X86.Avx.mm256_round_ps(rv, 1).Float2, Is.EqualTo(-2f));
                Assert.That(X86.Avx.mm256_round_ps(rv, 2).Float0, Is.EqualTo(2f));
                Assert.That(X86.Avx.mm256_round_ps(rv, 3).Float3, Is.EqualTo(-1f));
            }

            if (X86.Sse2.IsSse2Supported)
            {
                v128 s = default;
                s.SShort0 = -16;
                s.SShort1 = 16;
                v128 sr = X86.Sse2.srai_epi16(s, 2);
                Assert.That(sr.SShort0, Is.EqualTo(-4));
                Assert.That(sr.SShort1, Is.EqualTo(4));
            }
        }

        private struct FillListJob : IJob
        {
            public NativeList<int> List;
            public int Count;
            public void Execute()
            {
                List.ResizeUninitialized(Count);
                for (int i = 0; i < Count; i++) List[i] = i + 1;
            }
        }

        private struct DeferWriteJob : IJobParallelForDefer
        {
            [ReadOnly] public NativeArray<int> Input;
            public NativeArray<int> Output;
            public NativeArray<int> ThreadMask;
            public NativeArray<int> Handshake;

            private static void WaitFor(ref int ready, int* gate)
            {
                long deadline = System.Diagnostics.Stopwatch.GetTimestamp() + 5 * System.Diagnostics.Stopwatch.Frequency;
                SpinWait spin = default;
                while (Volatile.Read(ref ready) == 0)
                {
                    if (System.Diagnostics.Stopwatch.GetTimestamp() >= deadline)
                    {
                        Interlocked.Increment(ref gate[6]);
                        return;
                    }
                    spin.SpinOnce();
                }
            }

            public void Execute(int index)
            {
                Output[index] = Input[index] * 2;
                int threadIndex = JobsUtility.ThreadIndex;
                int slot = threadIndex & 31;
                int* maskPtr = (int*)ThreadMask.GetUnsafePtr();
                Interlocked.Or(ref maskPtr[0], 1 << slot);
                int* gate = (int*)Handshake.GetUnsafePtr();
                int tid = Environment.CurrentManagedThreadId;
                int first = Interlocked.CompareExchange(ref gate[0], tid, 0);
                if (first == 0)
                {
                    Volatile.Write(ref gate[2], threadIndex);
                    Volatile.Write(ref gate[4], 1);
                    WaitFor(ref gate[5], gate);
                }
                else if (first != tid && Interlocked.CompareExchange(ref gate[1], tid, 0) == 0)
                {
                    Volatile.Write(ref gate[3], threadIndex);
                    Volatile.Write(ref gate[5], 1);
                    WaitFor(ref gate[4], gate);
                }
            }
        }

        [Test]
        [NonParallelizable]
        public void ParallelForDefer_AndAsyncEntityIndexInQuery_NoLeaks()
        {
            const int n = 4096;
            long liveBefore = UnsafeUtility.LiveBlocks;
            int prevWorkers = JobsUtility.JobWorkerCount;
            JobsUtility.JobWorkerCount = Math.Max(2, Math.Min(4, Environment.ProcessorCount));
            bool requireParallel = JobsUtility.JobWorkerCount >= 2;
            int[] actual = Array.Empty<int>();
            int[] overlap = Array.Empty<int>();
            uint observedMask = 0;
            try
            {
                var list = default(NativeList<int>);
                var output = default(NativeArray<int>);
                var mask = default(NativeArray<int>);
                var handshake = default(NativeArray<int>);
                JobHandle scheduled = default;
                bool finished = false;
                try
                {
                    list = new NativeList<int>(4, Allocator.TempJob);
                    output = new NativeArray<int>(n, Allocator.TempJob);
                    mask = new NativeArray<int>(1, Allocator.TempJob);
                    handshake = new NativeArray<int>(7, Allocator.TempJob);
                    JobHandle h1 = new FillListJob { List = list, Count = n }.Schedule();
                    scheduled = h1;
                    JobHandle h2 = new DeferWriteJob { Input = list.AsDeferredJobArray(), Output = output, ThreadMask = mask, Handshake = handshake }.Schedule(list, 64, h1);
                    scheduled = h2;
                    h2.Complete();
                    finished = true;
                    actual = output.ToArray();
                    observedMask = (uint)mask[0];
                    overlap = handshake.ToArray();
                }
                finally
                {
                    try { if (!finished) scheduled.Complete(); }
                    finally
                    {
                        JobHandle d1 = list.Dispose(default);
                        JobHandle d2 = output.Dispose(d1);
                        JobHandle d3 = mask.Dispose(d2);
                        JobHandle d4 = handshake.Dispose(d3);
                        d4.Complete();
                    }
                }
                using var world = new World("eiq_async");
                EntityManager em = world.EntityManager;
                var ents = new NativeArray<Entity>(200, Allocator.Temp);
                em.CreateEntity(em.CreateArchetype(ComponentType.ReadWrite<Pos>()), ents);
                for (int i = 0; i < ents.Length; i++) em.SetComponentData(ents[i], new Pos { X = i + 1 });
                ents.Dispose();
                EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<Pos>());
                var eiqOut = new NativeArray<float>(200, Allocator.TempJob);
                JobHandle jh = new IndexInQueryPosJob { Output = eiqOut }.ScheduleParallel(q, default);
                JobHandle dh = eiqOut.Dispose(jh);
                dh.Complete();
            }
            finally { JobsUtility.JobWorkerCount = prevWorkers; }
            TestContext.WriteLine($"records={actual.Length}; mask=0x{observedMask:X8}; tids={overlap[0]},{overlap[1]}; indices={overlap[2]},{overlap[3]}; timeouts={overlap[6]}");
            Assert.Multiple(() =>
            {
                Assert.That(actual.Length, Is.EqualTo(n));
                for (int i = 0; i < n; i++) Assert.That(actual[i], Is.EqualTo((i + 1) * 2));
                if (requireParallel)
                {
                    Assert.That(overlap[6], Is.Zero, "INCONCLUSIVE host overlap: no second concurrent worker before bounded deadline; this attempt is a failure, not a qualification");
                    Assert.That(overlap[0], Is.Positive); Assert.That(overlap[1], Is.Positive);
                    Assert.That(overlap[1], Is.Not.EqualTo(overlap[0]), "two actual managed threads must overlap");
                    Assert.That(overlap[4], Is.EqualTo(1)); Assert.That(overlap[5], Is.EqualTo(1));
                    Assert.That(overlap[3], Is.Not.EqualTo(overlap[2]), "overlapping workers must have distinct actual job indices");
                    Assert.That(System.Numerics.BitOperations.PopCount(observedMask), Is.GreaterThanOrEqualTo(2));
                }
                Assert.That(UnsafeUtility.LiveBlocks, Is.EqualTo(liveBefore));
            });
        }
    }
}
