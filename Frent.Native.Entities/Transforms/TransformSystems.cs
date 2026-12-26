using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace Unity.Transforms
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public sealed class TransformSystemGroup : ComponentSystemGroup
    {
    }

    [UpdateInGroup(typeof(TransformSystemGroup))]
    public struct ParentSystem : ISystem
    {
        private EntityQuery _newParents;
        private EntityQuery _changedParents;
        private EntityQuery _removedParents;
        private EntityQuery _deletedParents;

        public void OnCreate(ref SystemState state)
        {
            _newParents = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<Parent>()
                .WithNone<PreviousParent>()
                .Build(ref state);

            _changedParents = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<Parent, PreviousParent>()
                .Build(ref state);

            _removedParents = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<PreviousParent>()
                .WithNone<Parent>()
                .Build(ref state);

            _deletedParents = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<Child>()
                .WithNone<LocalTransform>()
                .Build(ref state);
        }

        public void OnUpdate(ref SystemState state)
        {
            state.CompleteDependency();
            EntityManager em = state.EntityManager;
            BufferLookup<Child> childLookup = state.GetBufferLookup<Child>(false);
            ComponentLookup<PreviousParent> prevLookup = state.GetComponentLookup<PreviousParent>(false);

            if (!_deletedParents.IsEmptyIgnoreFilter)
            {
                using NativeArray<Entity> dead = _deletedParents.ToEntityArray(Allocator.Temp);
                for (int i = 0; i < dead.Length; i++)
                {
                    Entity p = dead[i];
                    if (childLookup.TryGetBuffer(p, out DynamicBuffer<Child> kids))
                    {
                        for (int k = 0; k < kids.Length; k++)
                        {
                            Entity c = kids[k].Value;
                            if (em.Exists(c))
                            {
                                if (em.HasComponent<Parent>(c)) em.RemoveComponent<Parent>(c);
                                if (em.HasComponent<PreviousParent>(c)) em.RemoveComponent<PreviousParent>(c);
                            }
                        }
                    }
                    em.RemoveComponent<Child>(p);
                }
            }

            if (!_removedParents.IsEmptyIgnoreFilter)
            {
                using NativeArray<Entity> removed = _removedParents.ToEntityArray(Allocator.Temp);
                for (int i = 0; i < removed.Length; i++)
                {
                    Entity e = removed[i];
                    Entity oldParent = prevLookup[e].Value;
                    RemoveChild(oldParent, e, ref childLookup, em);
                    em.RemoveComponent<PreviousParent>(e);
                }
            }

            if (!_newParents.IsEmptyIgnoreFilter)
            {
                using NativeArray<Entity> added = _newParents.ToEntityArray(Allocator.Temp);
                ComponentLookup<Parent> parentLookup = state.GetComponentLookup<Parent>(true);
                for (int i = 0; i < added.Length; i++)
                {
                    Entity e = added[i];
                    Entity p = parentLookup[e].Value;
                    em.AddComponentData(e, new PreviousParent { Value = p });
                    AddChild(p, e, ref childLookup, em);
                }
            }

            if (!_changedParents.IsEmptyIgnoreFilter)
            {
                EntityQuery changed = _changedParents;
                changed.SetChangedVersionFilter(ComponentType.ReadOnly<Parent>());
                changed.AddOrderVersionFilter();
                if (!changed.IsEmpty)
                {
                    using NativeArray<Entity> ents = changed.ToEntityArray(Allocator.Temp);
                    ComponentLookup<Parent> parentLookup = state.GetComponentLookup<Parent>(true);
                    prevLookup = state.GetComponentLookup<PreviousParent>(false);
                    for (int i = 0; i < ents.Length; i++)
                    {
                        Entity e = ents[i];
                        Entity newParent = parentLookup[e].Value;
                        Entity oldParent = prevLookup[e].Value;
                        if (newParent == oldParent) continue;
                        RemoveChild(oldParent, e, ref childLookup, em);
                        AddChild(newParent, e, ref childLookup, em);
                        prevLookup[e] = new PreviousParent { Value = newParent };
                    }
                }
            }
        }

        private static void AddChild(Entity parent, Entity child, ref BufferLookup<Child> childLookup, EntityManager em)
        {
            if (!em.Exists(parent)) return;
            if (!em.HasBuffer<Child>(parent))
            {
                em.AddBuffer<Child>(parent);
                childLookup = em.GetBufferLookup<Child>(false);
            }
            DynamicBuffer<Child> buf = childLookup[parent];
            for (int i = 0; i < buf.Length; i++)
                if (buf[i].Value == child) return;
            buf.Add(new Child { Value = child });
        }

        private static void RemoveChild(Entity parent, Entity child, ref BufferLookup<Child> childLookup, EntityManager em)
        {
            if (!childLookup.TryGetBuffer(parent, out DynamicBuffer<Child> buf)) return;
            for (int i = 0; i < buf.Length; i++)
            {
                if (buf[i].Value == child)
                {
                    buf.RemoveAtSwapBack(i);
                    break;
                }
            }
            if (buf.Length == 0 && em.Exists(parent))
                em.RemoveComponent<Child>(parent);
        }
    }

    [UpdateInGroup(typeof(TransformSystemGroup))]
    [UpdateAfter(typeof(ParentSystem))]
    public unsafe struct LocalToWorldSystem : ISystem
    {
        private EntityQuery _rootsQuery;
        private EntityQuery _hierarchyRootsQuery;
        private NativeList<Entity> _rootsBuffer;

        public void OnCreate(ref SystemState state)
        {
            _rootsQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<LocalTransform>()
                .WithAllRW<LocalToWorld>()
                .WithNone<Parent, Static>()
                .Build(ref state);

            _hierarchyRootsQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<LocalToWorld, Child>()
                .WithNone<Parent>()
                .Build(ref state);
        }

        public void OnDestroy(ref SystemState state)
        {
            if (_rootsBuffer.IsCreated) _rootsBuffer.Dispose();
        }

        public void OnUpdate(ref SystemState state)
        {
            ComponentTypeHandle<LocalTransform> ltHandle = state.GetComponentTypeHandle<LocalTransform>(true);
            ComponentTypeHandle<PostTransformMatrix> ptmHandle = state.GetComponentTypeHandle<PostTransformMatrix>(true);
            ComponentTypeHandle<LocalToWorld> ltwHandle = state.GetComponentTypeHandle<LocalToWorld>(false);
            uint lastVersion = state.LastSystemVersion;

            var rootsJob = new ComputeWorldSpaceLocalToWorldJob
            {
                LocalTransformHandle = ltHandle,
                PostTransformMatrixHandle = ptmHandle,
                LocalToWorldHandle = ltwHandle,
                LastSystemVersion = lastVersion
            };
            JobHandle dep;
            if (Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount <= 1 && state.Dependency.IsCompleted)
            {
                rootsJob.RunByRef(_rootsQuery);
                dep = default;
            }
            else
            {
                dep = rootsJob.ScheduleParallelByRef(_rootsQuery, state.Dependency);
            }

            if (!_hierarchyRootsQuery.IsEmptyIgnoreFilter)
            {
                if (!_rootsBuffer.IsCreated) _rootsBuffer = new NativeList<Entity>(64, Allocator.Persistent);
                int total = _hierarchyRootsQuery.CalculateEntityCount();
                _rootsBuffer.ResizeUninitialized(total);
                if (total > 0)
                    EntityQuery.CopyEntities(_hierarchyRootsQuery.Native, (Frent.Native.Entity*)_rootsBuffer.GetUnsafePtr(), total);
                var hierJob = new ComputeHierarchyLocalToWorldJob
                {
                    Roots = _rootsBuffer.AsDeferredJobArray(),
                    World = state._runtime->World._data,
                    LtType = Frent.Native.ComponentType<LocalTransform>.Value.TypeIndex,
                    PtmType = Frent.Native.ComponentType<PostTransformMatrix>.Value.TypeIndex,
                    LtwType = Frent.Native.ComponentType<LocalToWorld>.Value.TypeIndex,
                    ChildType = Frent.Native.ComponentType<Child>.Value.TypeIndex,
                    ParentType = Frent.Native.ComponentType<Parent>.Value.TypeIndex,
                    StaticType = Frent.Native.ComponentType<Static>.Value.TypeIndex,
                    LastSystemVersion = lastVersion,
                    GlobalVersion = state.GlobalSystemVersion
                };
                if (Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount <= 1 && dep.IsCompleted)
                {
                    for (int i = 0; i < total; i++) hierJob.Execute(i);
                    dep = default;
                }
                else
                {
                    dep = hierJob.Schedule(_rootsBuffer, 1, dep);
                }
            }
            state.Dependency = dep;
        }

        [BurstCompile]
        private struct ComputeWorldSpaceLocalToWorldJob : IJobChunk
        {
            [ReadOnly] public ComponentTypeHandle<LocalTransform> LocalTransformHandle;
            [ReadOnly] public ComponentTypeHandle<PostTransformMatrix> PostTransformMatrixHandle;
            public ComponentTypeHandle<LocalToWorld> LocalToWorldHandle;
            public uint LastSystemVersion;

            [SkipLocalsInit]
            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                bool ltChanged = chunk.DidChange(ref LocalTransformHandle, LastSystemVersion);
                bool ptmChanged = chunk.Has(ref PostTransformMatrixHandle) && chunk.DidChange(ref PostTransformMatrixHandle, LastSystemVersion);
                bool orderChanged = chunk.DidOrderChange(LastSystemVersion);
                if (!ltChanged && !ptmChanged && !orderChanged) return;

                var lts = (LocalTransform*)chunk.GetRequiredComponentDataPtrRO(ref LocalTransformHandle);
                var ltws = (LocalToWorld*)chunk.GetRequiredComponentDataPtrRW(ref LocalToWorldHandle);
                var ptms = chunk.GetComponentDataPtrRO(ref PostTransformMatrixHandle);
                int count = chunk.Count;
                if (ptms == null)
                {
                    if (Avx.IsSupported && Fma.IsSupported)
                    {
                        Vector256<float> one = Vector256.Create(1f);
                        Vector256<float> zero = Vector256<float>.Zero;
                        Vector256<float> wOne = Vector256.Create(0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f);
                        int i = 0;
                        for (; i + 1 < count; i += 2)
                            WriteTrsPairAvx2Fma(lts + i, &ltws[i].Value, one, zero, wOne);
                        if (i < count)
                            WriteTrs(lts + i, &ltws[i].Value);
                    }
                    else
                    {
                        for (int i = 0; i < count; i++)
                            WriteTrs(lts + i, &ltws[i].Value);
                    }
                }
                else
                {
                    for (int i = 0; i < count; i++)
                    {
                        float4x4 trs;
                        WriteTrs(lts + i, &trs);
                        MulMatrix(&trs, &ptms[i].Value, &ltws[i].Value);
                    }
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static void WriteTrsPairAvx2Fma(LocalTransform* lt, float4x4* dst, Vector256<float> one, Vector256<float> zero, Vector256<float> wOne)
        {
            Vector256<float> a = Avx.LoadVector256((float*)lt);
            Vector256<float> b = Avx.LoadVector256((float*)(lt + 1));
            Vector256<float> posScale = Avx.Permute2x128(a, b, 0x20);
            Vector256<float> q = Avx.Permute2x128(a, b, 0x31);

            Vector256<float> q2 = Avx.Add(q, q);
            Vector256<float> q2Yzx = Avx.Shuffle(q2, q2, 0xC9);
            Vector256<float> qYzx = Avx.Shuffle(q, q, 0xC9);
            Vector256<float> q2Zxy = Avx.Shuffle(q2, q2, 0xD2);
            Vector256<float> qZxy = Avx.Shuffle(q, q, 0xD2);
            Vector256<float> qW = Avx.Shuffle(q, q, 0xFF);
            Vector256<float> s = Avx.Shuffle(posScale, posScale, 0xFF);

            Vector256<float> diag = Avx.Multiply(
                Fma.MultiplyAddNegated(q2Yzx, qYzx, Fma.MultiplyAddNegated(q2Zxy, qZxy, one)), s);
            Vector256<float> plus = Avx.Multiply(
                Fma.MultiplyAdd(q2Yzx, q, Avx.Multiply(q2Zxy, qW)), s);
            Vector256<float> minus = Avx.Multiply(
                Fma.MultiplySubtract(q2Zxy, q, Avx.Multiply(q2Yzx, qW)), s);

            Vector256<float> d0p0 = Avx.UnpackLow(diag, plus);
            Vector256<float> m0z = Avx.Blend(minus, zero, 0x88);
            Vector256<float> c0 = Avx.Shuffle(d0p0, m0z, 0xC4);

            Vector256<float> m1d1 = Avx.UnpackLow(minus, diag);
            Vector256<float> p1z = Avx.Blend(Avx.Shuffle(plus, plus, 0x55), zero, 0x88);
            Vector256<float> c1 = Avx.Shuffle(m1d1, p1z, 0xCE);

            Vector256<float> p2m2 = Avx.UnpackHigh(plus, minus);
            Vector256<float> d2z = Avx.Blend(Avx.Shuffle(diag, diag, 0xAA), zero, 0x88);
            Vector256<float> c2 = Avx.Shuffle(p2m2, d2z, 0xC4);

            Vector256<float> c3 = Avx.Blend(posScale, wOne, 0x88);

            Avx.Store((float*)dst, Avx.Permute2x128(c0, c1, 0x20));
            Avx.Store((float*)dst + 8, Avx.Permute2x128(c2, c3, 0x20));
            Avx.Store((float*)dst + 16, Avx.Permute2x128(c0, c1, 0x31));
            Avx.Store((float*)dst + 24, Avx.Permute2x128(c2, c3, 0x31));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static void WriteTrs(LocalTransform* lt, float4x4* dst)
        {
            if (Sse.IsSupported)
            {
                Vector128<float> posScale = Sse.LoadVector128((float*)lt);
                Vector128<float> q = Sse.LoadVector128((float*)&lt->Rotation);
                Vector128<float> q2 = Sse.Add(q, q);
                Vector128<float> q2Yzx = Sse.Shuffle(q2, q2, 0xC9);
                Vector128<float> qYzx = Sse.Shuffle(q, q, 0xC9);
                Vector128<float> q2Zxy = Sse.Shuffle(q2, q2, 0xD2);
                Vector128<float> qZxy = Sse.Shuffle(q, q, 0xD2);
                Vector128<float> qXyz = q;
                Vector128<float> qW = Sse.Shuffle(q, q, 0xFF);
                Vector128<float> s = Sse.Shuffle(posScale, posScale, 0xFF);

                Vector128<float> diag;
                Vector128<float> plus;
                Vector128<float> minus;
                if (Fma.IsSupported)
                {
                    diag = Sse.Multiply(
                        Fma.MultiplyAddNegated(q2Yzx, qYzx, Fma.MultiplyAddNegated(q2Zxy, qZxy, Vector128.Create(1f))),
                        s);
                    plus = Sse.Multiply(Fma.MultiplyAdd(q2Yzx, qXyz, Sse.Multiply(q2Zxy, qW)), s);
                    minus = Sse.Multiply(Fma.MultiplySubtract(q2Zxy, qXyz, Sse.Multiply(q2Yzx, qW)), s);
                }
                else
                {
                    diag = Sse.Multiply(
                        Sse.Subtract(Vector128.Create(1f), Sse.Add(Sse.Multiply(q2Yzx, qYzx), Sse.Multiply(q2Zxy, qZxy))),
                        s);
                    plus = Sse.Multiply(Sse.Add(Sse.Multiply(q2Yzx, qXyz), Sse.Multiply(q2Zxy, qW)), s);
                    minus = Sse.Multiply(Sse.Subtract(Sse.Multiply(q2Zxy, qXyz), Sse.Multiply(q2Yzx, qW)), s);
                }

                Vector128<float> diagPlus = Sse.UnpackLow(diag, plus);
                Vector128<float> c0 = Sse.MoveLowToHigh(diagPlus, minus);
                Vector128<float> d1 = Sse.Shuffle(diag, diag, 0x55);
                Vector128<float> p1 = Sse.Shuffle(plus, plus, 0x55);
                Vector128<float> m1 = Sse.Shuffle(minus, minus, 0x55);
                Vector128<float> c1 = Sse.MoveLowToHigh(Sse.UnpackLow(m1, d1), p1);
                Vector128<float> d2 = Sse.Shuffle(diag, diag, 0xAA);
                Vector128<float> p2 = Sse.Shuffle(plus, plus, 0xAA);
                Vector128<float> m2 = Sse.Shuffle(minus, minus, 0xAA);
                Vector128<float> c2 = Sse.MoveLowToHigh(Sse.UnpackLow(p2, m2), d2);
                Vector128<float> maskXyz = Vector128.Create(0xFFFFFFFFu, 0xFFFFFFFFu, 0xFFFFFFFFu, 0u).AsSingle();
                c0 = Sse.And(c0, maskXyz);
                c1 = Sse.And(c1, maskXyz);
                c2 = Sse.And(c2, maskXyz);
                Vector128<float> c3 = Sse.Or(Sse.And(posScale, maskXyz), Vector128.Create(0f, 0f, 0f, 1f));

                Sse.Store((float*)dst, c0);
                Sse.Store((float*)dst + 4, c1);
                Sse.Store((float*)dst + 8, c2);
                Sse.Store((float*)dst + 12, c3);
                return;
            }
            float qx = lt->Rotation.value.x;
            float qy = lt->Rotation.value.y;
            float qz = lt->Rotation.value.z;
            float qw = lt->Rotation.value.w;
            float x2 = qx + qx;
            float y2 = qy + qy;
            float z2 = qz + qz;
            float sf = lt->Scale;
            dst->c0.x = (1f - (y2 * qy + z2 * qz)) * sf;
            dst->c0.y = (y2 * qx + z2 * qw) * sf;
            dst->c0.z = (z2 * qx - y2 * qw) * sf;
            dst->c0.w = 0f;
            dst->c1.x = (x2 * qy - z2 * qw) * sf;
            dst->c1.y = (1f - (z2 * qz + x2 * qx)) * sf;
            dst->c1.z = (z2 * qy + x2 * qw) * sf;
            dst->c1.w = 0f;
            dst->c2.x = (x2 * qz + y2 * qw) * sf;
            dst->c2.y = (y2 * qz - x2 * qw) * sf;
            dst->c2.z = (1f - (x2 * qx + y2 * qy)) * sf;
            dst->c2.w = 0f;
            dst->c3.x = lt->Position.x;
            dst->c3.y = lt->Position.y;
            dst->c3.z = lt->Position.z;
            dst->c3.w = 1f;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static void MulMatrix(float4x4* a, float4x4* b, float4x4* dst)
        {
            if (Fma.IsSupported)
            {
                Vector128<float> a0 = Sse.LoadVector128((float*)a);
                Vector128<float> a1 = Sse.LoadVector128((float*)a + 4);
                Vector128<float> a2 = Sse.LoadVector128((float*)a + 8);
                Vector128<float> a3 = Sse.LoadVector128((float*)a + 12);

                Vector128<float> bc0 = Sse.LoadVector128((float*)b);
                Vector128<float> r0 = Fma.MultiplyAdd(a3, Sse.Shuffle(bc0, bc0, 0xFF),
                    Fma.MultiplyAdd(a2, Sse.Shuffle(bc0, bc0, 0xAA),
                    Fma.MultiplyAdd(a1, Sse.Shuffle(bc0, bc0, 0x55),
                    Sse.Multiply(a0, Sse.Shuffle(bc0, bc0, 0x00)))));

                Vector128<float> bc1 = Sse.LoadVector128((float*)b + 4);
                Vector128<float> r1 = Fma.MultiplyAdd(a3, Sse.Shuffle(bc1, bc1, 0xFF),
                    Fma.MultiplyAdd(a2, Sse.Shuffle(bc1, bc1, 0xAA),
                    Fma.MultiplyAdd(a1, Sse.Shuffle(bc1, bc1, 0x55),
                    Sse.Multiply(a0, Sse.Shuffle(bc1, bc1, 0x00)))));

                Vector128<float> bc2 = Sse.LoadVector128((float*)b + 8);
                Vector128<float> r2 = Fma.MultiplyAdd(a3, Sse.Shuffle(bc2, bc2, 0xFF),
                    Fma.MultiplyAdd(a2, Sse.Shuffle(bc2, bc2, 0xAA),
                    Fma.MultiplyAdd(a1, Sse.Shuffle(bc2, bc2, 0x55),
                    Sse.Multiply(a0, Sse.Shuffle(bc2, bc2, 0x00)))));

                Vector128<float> bc3 = Sse.LoadVector128((float*)b + 12);
                Vector128<float> r3 = Fma.MultiplyAdd(a3, Sse.Shuffle(bc3, bc3, 0xFF),
                    Fma.MultiplyAdd(a2, Sse.Shuffle(bc3, bc3, 0xAA),
                    Fma.MultiplyAdd(a1, Sse.Shuffle(bc3, bc3, 0x55),
                    Sse.Multiply(a0, Sse.Shuffle(bc3, bc3, 0x00)))));

                Sse.Store((float*)dst, r0);
                Sse.Store((float*)dst + 4, r1);
                Sse.Store((float*)dst + 8, r2);
                Sse.Store((float*)dst + 12, r3);
                return;
            }
            if (Sse.IsSupported)
            {
                Vector128<float> a0 = Sse.LoadVector128((float*)a);
                Vector128<float> a1 = Sse.LoadVector128((float*)a + 4);
                Vector128<float> a2 = Sse.LoadVector128((float*)a + 8);
                Vector128<float> a3 = Sse.LoadVector128((float*)a + 12);

                Vector128<float> bc0 = Sse.LoadVector128((float*)b);
                Vector128<float> r0 = Sse.Add(
                    Sse.Add(Sse.Multiply(a0, Sse.Shuffle(bc0, bc0, 0x00)), Sse.Multiply(a1, Sse.Shuffle(bc0, bc0, 0x55))),
                    Sse.Add(Sse.Multiply(a2, Sse.Shuffle(bc0, bc0, 0xAA)), Sse.Multiply(a3, Sse.Shuffle(bc0, bc0, 0xFF))));

                Vector128<float> bc1 = Sse.LoadVector128((float*)b + 4);
                Vector128<float> r1 = Sse.Add(
                    Sse.Add(Sse.Multiply(a0, Sse.Shuffle(bc1, bc1, 0x00)), Sse.Multiply(a1, Sse.Shuffle(bc1, bc1, 0x55))),
                    Sse.Add(Sse.Multiply(a2, Sse.Shuffle(bc1, bc1, 0xAA)), Sse.Multiply(a3, Sse.Shuffle(bc1, bc1, 0xFF))));

                Vector128<float> bc2 = Sse.LoadVector128((float*)b + 8);
                Vector128<float> r2 = Sse.Add(
                    Sse.Add(Sse.Multiply(a0, Sse.Shuffle(bc2, bc2, 0x00)), Sse.Multiply(a1, Sse.Shuffle(bc2, bc2, 0x55))),
                    Sse.Add(Sse.Multiply(a2, Sse.Shuffle(bc2, bc2, 0xAA)), Sse.Multiply(a3, Sse.Shuffle(bc2, bc2, 0xFF))));

                Vector128<float> bc3 = Sse.LoadVector128((float*)b + 12);
                Vector128<float> r3 = Sse.Add(
                    Sse.Add(Sse.Multiply(a0, Sse.Shuffle(bc3, bc3, 0x00)), Sse.Multiply(a1, Sse.Shuffle(bc3, bc3, 0x55))),
                    Sse.Add(Sse.Multiply(a2, Sse.Shuffle(bc3, bc3, 0xAA)), Sse.Multiply(a3, Sse.Shuffle(bc3, bc3, 0xFF))));

                Sse.Store((float*)dst, r0);
                Sse.Store((float*)dst + 4, r1);
                Sse.Store((float*)dst + 8, r2);
                Sse.Store((float*)dst + 12, r3);
                return;
            }
            float a0x = a->c0.x, a0y = a->c0.y, a0z = a->c0.z, a0w = a->c0.w;
            float a1x = a->c1.x, a1y = a->c1.y, a1z = a->c1.z, a1w = a->c1.w;
            float a2x = a->c2.x, a2y = a->c2.y, a2z = a->c2.z, a2w = a->c2.w;
            float a3x = a->c3.x, a3y = a->c3.y, a3z = a->c3.z, a3w = a->c3.w;

            float bx = b->c0.x, by = b->c0.y, bz = b->c0.z, bw = b->c0.w;
            dst->c0.x = a0x * bx + a1x * by + a2x * bz + a3x * bw;
            dst->c0.y = a0y * bx + a1y * by + a2y * bz + a3y * bw;
            dst->c0.z = a0z * bx + a1z * by + a2z * bz + a3z * bw;
            dst->c0.w = a0w * bx + a1w * by + a2w * bz + a3w * bw;

            bx = b->c1.x; by = b->c1.y; bz = b->c1.z; bw = b->c1.w;
            dst->c1.x = a0x * bx + a1x * by + a2x * bz + a3x * bw;
            dst->c1.y = a0y * bx + a1y * by + a2y * bz + a3y * bw;
            dst->c1.z = a0z * bx + a1z * by + a2z * bz + a3z * bw;
            dst->c1.w = a0w * bx + a1w * by + a2w * bz + a3w * bw;

            bx = b->c2.x; by = b->c2.y; bz = b->c2.z; bw = b->c2.w;
            dst->c2.x = a0x * bx + a1x * by + a2x * bz + a3x * bw;
            dst->c2.y = a0y * bx + a1y * by + a2y * bz + a3y * bw;
            dst->c2.z = a0z * bx + a1z * by + a2z * bz + a3z * bw;
            dst->c2.w = a0w * bx + a1w * by + a2w * bz + a3w * bw;

            bx = b->c3.x; by = b->c3.y; bz = b->c3.z; bw = b->c3.w;
            dst->c3.x = a0x * bx + a1x * by + a2x * bz + a3x * bw;
            dst->c3.y = a0y * bx + a1y * by + a2y * bz + a3y * bw;
            dst->c3.z = a0z * bx + a1z * by + a2z * bz + a3z * bw;
            dst->c3.w = a0w * bx + a1w * by + a2w * bz + a3w * bw;
        }

        [BurstCompile]
        private struct ComputeHierarchyLocalToWorldJob : IJobParallelForDefer
        {
            [ReadOnly] public NativeArray<Entity> Roots;
            public Frent.Native.WorldData* World;
            public int LtType;
            public int PtmType;
            public int LtwType;
            public int ChildType;
            public int ParentType;
            public int StaticType;
            public uint LastSystemVersion;
            public uint GlobalVersion;

            private struct ArchCols
            {
                public Frent.Native.ArchetypeData* Arch;
                public int Lt, Ptm, Ltw, Child, Parent, Static, ChildStride;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private void ResolveCols(Frent.Native.ArchetypeData* a, ref ArchCols cols)
            {
                if (cols.Arch == a) return;
                cols.Arch = a;
                cols.Lt = Frent.Native.WorldOps.ColumnOf(a, LtType);
                cols.Ptm = Frent.Native.WorldOps.ColumnOf(a, PtmType);
                cols.Ltw = Frent.Native.WorldOps.ColumnOf(a, LtwType);
                cols.Child = Frent.Native.WorldOps.ColumnOf(a, ChildType);
                cols.Parent = Frent.Native.WorldOps.ColumnOf(a, ParentType);
                cols.Static = Frent.Native.WorldOps.ColumnOf(a, StaticType);
                cols.ChildStride = cols.Child >= 0 ? a->Sizes[cols.Child] : 0;
            }

            public void Execute(int index)
            {
                Entity root = Roots[index];
                Frent.Native.EntityRecord* r = Frent.Native.WorldOps.TryGetRecord(World, root.ToNative());
                if (r == null) return;
                Frent.Native.ChunkSlot s = World->ChunkTable[r->ChunkId];
                Frent.Native.ArchetypeData* a = s.Archetype;
                byte* ch = (byte*)s.Chunk;
                uint* vers = (uint*)(ch + Frent.Native.ChunkHeader.VersionsOffset);
                ArchCols cols = default;
                ResolveCols(a, ref cols);
                bool isStatic = cols.Static >= 0;
                bool dirty = !isStatic && ((cols.Lt >= 0 && (int)(vers[cols.Lt] - LastSystemVersion) > 0)
                    || (cols.Ptm >= 0 && (int)(vers[cols.Ptm] - LastSystemVersion) > 0));
                bool childListDirty = cols.Child >= 0 && (int)(vers[cols.Child] - LastSystemVersion) > 0;
                float4x4 rootWorld = ((LocalToWorld*)(ch + a->Offsets[cols.Ltw]))[r->Row].Value;
                if (cols.Child >= 0)
                {
                    var hdr = (Frent.Native.BufferHeader*)(ch + a->Offsets[cols.Child] + (long)r->Row * cols.ChildStride);
                    int n = hdr->Length;
                    if (n > 0)
                    {
                        var ptr = (Child*)(hdr->Pointer != null ? hdr->Pointer : (byte*)hdr + Frent.Native.BufferHeader.Size);
                        for (int i = 0; i < n; i++)
                            UpdateChild(ptr[i].Value, &rootWorld, dirty, childListDirty, ref cols);
                    }
                }
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            private void UpdateChild(Entity child, float4x4* parentWorld, bool parentDirty, bool parentChildListDirty, ref ArchCols cols)
            {
                Frent.Native.EntityRecord* r = Frent.Native.WorldOps.TryGetRecord(World, child.ToNative());
                if (r == null) return;
                Frent.Native.ChunkSlot s = World->ChunkTable[r->ChunkId];
                Frent.Native.ArchetypeData* a = s.Archetype;
                byte* ch = (byte*)s.Chunk;
                uint* vers = (uint*)(ch + Frent.Native.ChunkHeader.VersionsOffset);
                int row = r->Row;
                ResolveCols(a, ref cols);
                bool isStatic = cols.Static >= 0;
                uint since = LastSystemVersion;
                bool dirty = parentDirty
                    || parentChildListDirty
                    || (cols.Lt >= 0 && (int)(vers[cols.Lt] - since) > 0)
                    || (cols.Parent >= 0 && (int)(vers[cols.Parent] - since) > 0)
                    || (cols.Ptm >= 0 && (int)(vers[cols.Ptm] - since) > 0);
                bool childListDirty = cols.Child >= 0 && (int)(vers[cols.Child] - since) > 0;
                float4x4 world;
                if (!isStatic && dirty)
                {
                    float4x4 local;
                    if (cols.Lt >= 0)
                        WriteTrs((LocalTransform*)(ch + a->Offsets[cols.Lt]) + row, &local);
                    else
                        local = float4x4.identity;
                    if (cols.Ptm >= 0)
                    {
                        float4x4 combined;
                        MulMatrix(&local, (float4x4*)(ch + a->Offsets[cols.Ptm]) + row, &combined);
                        local = combined;
                    }
                    MulMatrix(parentWorld, &local, &world);
                    if (cols.Ltw >= 0)
                    {
                        ((LocalToWorld*)(ch + a->Offsets[cols.Ltw]))[row].Value = world;
                        vers[cols.Ltw] = GlobalVersion;
                    }
                }
                else
                {
                    world = cols.Ltw >= 0 ? ((LocalToWorld*)(ch + a->Offsets[cols.Ltw]))[row].Value : *parentWorld;
                    dirty = false;
                }
                if (cols.Child >= 0)
                {
                    var hdr = (Frent.Native.BufferHeader*)(ch + a->Offsets[cols.Child] + (long)row * cols.ChildStride);
                    int n = hdr->Length;
                    if (n > 0)
                    {
                        var ptr = (Child*)(hdr->Pointer != null ? hdr->Pointer : (byte*)hdr + Frent.Native.BufferHeader.Size);
                        for (int i = 0; i < n; i++)
                            UpdateChild(ptr[i].Value, &world, dirty, childListDirty, ref cols);
                    }
                }
            }
        }
    }
}
