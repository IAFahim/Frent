using System;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace StudioParity
{
    public struct ParityBody : IComponentData
    {
        public float3 Position;
        public float3 Velocity;
        public quaternion Rotation;
        public float Health;
        public uint Id;
    }

    public struct ParityActive : IComponentData, IEnableableComponent
    {
    }

    public struct ParityTag : IComponentData
    {
        public FixedString64Bytes Label;
        public Unity.Entities.Hash128 Key;
    }

    [InternalBufferCapacity(4)]
    public struct ParityEvent : IBufferElementData
    {
        public int Tick;
        public int Delta;
    }

    public struct ParityConfig : IComponentData
    {
        public int Tick;
        public float DeltaTime;
        public uint Seed;
    }

    public struct ParityCounters : IComponentData
    {
        public int Starts;
        public int Updates;
        public int Stops;
        public ulong LastJobFold;
    }

    [BurstCompile]
    public struct ParityStepJob : IJobChunk
    {
        public ComponentTypeHandle<ParityBody> BodyHandle;
        public ComponentTypeHandle<ParityActive> ActiveHandle;
        [ReadOnly] public DynamicComponentTypeHandle EventDynamicHandle;
        public float DeltaTime;
        public int Tick;

        public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
        {
            var bodies = chunk.GetNativeArray(ref BodyHandle);
            var enabled = chunk.GetEnabledMask(ref ActiveHandle);
            var events = chunk.GetUntypedBufferAccessor(ref EventDynamicHandle);
            var enumerator = new ChunkEntityEnumerator(useEnabledMask, chunkEnabledMask, chunk.Count);
            while (enumerator.NextEntityIndex(out int i))
            {
                ParityBody b = bodies[i];
                float3 gravity = new float3(0f, -9.81f, 0f);
                b.Velocity += gravity * DeltaTime;
                b.Position += b.Velocity * DeltaTime;
                if (b.Position.y < 0f)
                {
                    b.Position.y = 0f;
                    b.Velocity.y = math.abs(b.Velocity.y) * 0.65f;
                }
                quaternion spin = quaternion.AxisAngle(new float3(0f, 1f, 0f), 0.1f * DeltaTime);
                b.Rotation = math.nlerp(b.Rotation, math.mul(b.Rotation, spin), math.isfinite(DeltaTime) ? 1f : 0f);

                int bufLen = events.GetBufferLength(i);
                int sumDelta = 0;
                if (bufLen > 0)
                {
                    unsafe
                    {
                        var evPtr = (ParityEvent*)events.GetUnsafeReadOnlyPtr(i);
                        for (int e = 0; e < bufLen; e++) sumDelta += evPtr[e].Delta;
                    }
                }
                b.Health = math.max(0f, b.Health - (sumDelta * 0.01f) - (Tick % 17 == 0 ? 0.25f : 0f));
                bodies[i] = b;

                if (b.Health <= 0f)
                    chunk.SetComponentEnabled(ref ActiveHandle, i, false);
            }
        }
    }

    public struct ParityForJob : IJobFor
    {
        public NativeArray<float> Values;
        public int Tick;

        public void Execute(int index)
        {
            float v = Values[index] + (Tick & 7) * 0.125f + index * 0.03125f;
            Values[index] = v - math.floor(v);
        }
    }

    public struct ParityThreadIndexJob : IJobParallelFor
    {
        [NativeSetThreadIndex] public int ThreadIndex;
        public NativeArray<int> Seen;

        public void Execute(int index)
        {
            Seen[index] = ThreadIndex >= 0 ? 1 : 0;
        }
    }

    public struct ParityDeferWriter : IJob
    {
        public NativeList<int> Indices;
        public int Count;

        public void Execute()
        {
            for (int i = 0; i < Count; i++) Indices.Add(i);
        }
    }

    public struct ParityDeferKernel : IJobParallelForDefer
    {
        [ReadOnly] public NativeList<int> Indices;
        [NativeDisableParallelForRestriction] public NativeArray<float> Values;

        public void Execute(int index)
        {
            int slot = Indices[index];
            half3 h = new half3(new float3(Values[slot], Values[slot] * 0.5f, 1f));
            float3 back = h;
            Values[slot] = back.x + back.y * 0.25f;
        }
    }

    [DisableAutoCreation]
    public partial class ParityGroup : ComponentSystemGroup
    {
        protected override void OnUpdate()
        {
            base.OnUpdate();
        }
    }

    [DisableAutoCreation]
    public partial struct ParitySimSystem : ISystem, ISystemStartStop
    {
        private EntityQuery _query;
        private ComponentTypeHandle<ParityBody> _bodyHandle;
        private ComponentTypeHandle<ParityActive> _activeHandle;
        private DynamicComponentTypeHandle _eventDynamicHandle;

        public void OnCreate(ref SystemState state)
        {
            _query = state.GetEntityQuery(
                ComponentType.ReadWrite<ParityBody>(),
                ComponentType.ReadWrite<ParityActive>(),
                ComponentType.ReadOnly<ParityEvent>());
            _bodyHandle = state.GetComponentTypeHandle<ParityBody>(false);
            _activeHandle = state.GetComponentTypeHandle<ParityActive>(false);
            _eventDynamicHandle = state.GetDynamicComponentTypeHandle(ComponentType.ReadOnly<ParityEvent>());
            state.RequireForUpdate<ParityConfig>();
            state.EntityManager.AddComponentData(state.SystemHandle, new ParityCounters());
        }

        public void OnStartRunning(ref SystemState state)
        {
            var c = state.EntityManager.GetComponentData<ParityCounters>(state.SystemHandle);
            c.Starts++;
            state.EntityManager.SetComponentData(state.SystemHandle, c);
        }

        public void OnStopRunning(ref SystemState state)
        {
            var c = state.EntityManager.GetComponentData<ParityCounters>(state.SystemHandle);
            c.Stops++;
            state.EntityManager.SetComponentData(state.SystemHandle, c);
        }

        public void OnUpdate(ref SystemState state)
        {
            var cfg = state.EntityManager.GetComponentData<ParityConfig>(state.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<ParityConfig>()).GetSingletonEntity());
            _bodyHandle.Update(ref state);
            _activeHandle.Update(ref state);
            _eventDynamicHandle.Update(ref state);

            var job = new ParityStepJob
            {
                BodyHandle = _bodyHandle,
                ActiveHandle = _activeHandle,
                EventDynamicHandle = _eventDynamicHandle,
                DeltaTime = cfg.DeltaTime,
                Tick = cfg.Tick
            };
            state.Dependency = job.ScheduleParallel(_query, state.Dependency);
            state.Dependency.Complete();

            var c = state.EntityManager.GetComponentData<ParityCounters>(state.SystemHandle);
            c.Updates++;
            state.EntityManager.SetComponentData(state.SystemHandle, c);
        }
    }

    public readonly struct ParityResult
    {
        public readonly ulong Tick1;
        public readonly ulong Tick30;
        public readonly ulong Tick60;
        public readonly ulong Tick120;
        public readonly ulong Tick180;
        public readonly ulong Tick240;
        public readonly ulong FoldAll;
        public readonly ulong ContainersAndSimd;
        public readonly ulong SoftmaxDigest;
        public readonly ulong HashDigest;
        public readonly int Starts;
        public readonly int Updates;
        public readonly int ActiveCount;
        public readonly ParityBody FirstBodyTick1;
        public readonly ParityBody SecondBodyTick1;

        public ParityResult(ulong t1, ulong t30, ulong t60, ulong t120, ulong t180, ulong t240, ulong fold, ulong simd, ulong softmax, ulong hash, int starts, int updates, int active, ParityBody first, ParityBody second)
        {
            Tick1 = t1; Tick30 = t30; Tick60 = t60; Tick120 = t120; Tick180 = t180; Tick240 = t240;
            FoldAll = fold; ContainersAndSimd = simd; SoftmaxDigest = softmax; HashDigest = hash;
            Starts = starts; Updates = updates; ActiveCount = active;
            FirstBodyTick1 = first; SecondBodyTick1 = second;
        }
    }

    public static unsafe class StudioParityScene
    {
        private const ulong FnvOffset = 14695981039346656037UL;
        private const ulong FnvPrime = 1099511628211UL;

        private static ulong MixU32(ulong h, uint v)
        {
            h ^= v;
            h *= FnvPrime;
            return h;
        }

        private static ulong MixF32(ulong h, float v) => MixU32(h, (uint)BitConverter.SingleToInt32Bits(v == 0f ? 0f : v));

        private static ulong DigestEntities(EntityManager em, EntityQuery q, out ParityBody first, out ParityBody second)
        {
            first = default;
            second = default;
            var entities = q.ToEntityArray(Allocator.Temp);
            var bodies = new NativeArray<ParityBody>(entities.Length, Allocator.Temp);
            try
            {
                for (int i = 0; i < entities.Length; i++) bodies[i] = em.GetComponentData<ParityBody>(entities[i]);
                for (int i = 1; i < bodies.Length; i++)
                {
                    ParityBody cur = bodies[i];
                    int j = i - 1;
                    while (j >= 0 && bodies[j].Id > cur.Id)
                    {
                        bodies[j + 1] = bodies[j];
                        j--;
                    }
                    bodies[j + 1] = cur;
                }
                if (bodies.Length >= 2)
                {
                    first = bodies[0];
                    second = bodies[1];
                }
                ulong h = FnvOffset;
                for (int i = 0; i < bodies.Length; i++)
                {
                    ParityBody b = bodies[i];
                    h = MixU32(h, b.Id);
                    h = MixF32(h, b.Position.x);
                    h = MixF32(h, b.Position.y);
                    h = MixF32(h, b.Position.z);
                    h = MixF32(h, b.Velocity.x);
                    h = MixF32(h, b.Velocity.y);
                    h = MixF32(h, b.Velocity.z);
                    h = MixF32(h, b.Rotation.value.x);
                    h = MixF32(h, b.Rotation.value.y);
                    h = MixF32(h, b.Rotation.value.z);
                    h = MixF32(h, b.Rotation.value.w);
                    h = MixF32(h, b.Health);
                }
                return h;
            }
            finally
            {
                bodies.Dispose();
                entities.Dispose();
            }
        }

        public static string FormatBody(string tag, in ParityBody b)
        {
            static uint Bits(float f) => (uint)BitConverter.SingleToInt32Bits(f == 0f ? 0f : f);
            return $"{tag} id={b.Id} pos=({Bits(b.Position.x):X8},{Bits(b.Position.y):X8},{Bits(b.Position.z):X8}) vel=({Bits(b.Velocity.x):X8},{Bits(b.Velocity.y):X8},{Bits(b.Velocity.z):X8}) rot=({Bits(b.Rotation.value.x):X8},{Bits(b.Rotation.value.y):X8},{Bits(b.Rotation.value.z):X8},{Bits(b.Rotation.value.w):X8}) hp={Bits(b.Health):X8}";
        }

        private static ulong RunContainersAndSimd()
        {
            ulong h = FnvOffset;
            var fixedList = new FixedList128Bytes<int>();
            fixedList.Add(7);
            fixedList.Add(3);
            fixedList.Add(9);
            fixedList.Add(1);
            INativeList<int> listIface = fixedList;
            h = MixU32(h, (uint)listIface.Length);
            h = MixU32(h, (uint)math.ceilpow2(19));

            var label = new FixedString64Bytes("studio-parity");
            for (int i = 0; i < label.Length; i++) h = MixU32(h, label[i]);

            using var map = new NativeHashMap<int, int>(16, Allocator.TempJob);
            for (int i = 0; i < 12; i++) map.TryAdd(i, i * 11 + 3);
            h = MixU32(h, (uint)map[7]);

            using var queue = new NativeQueue<int>(Allocator.TempJob);
            queue.Enqueue(42);
            queue.Enqueue(99);
            while (queue.TryDequeue(out int qv)) h = MixU32(h, (uint)qv);

            var values = new NativeArray<float>(64, Allocator.TempJob);
            for (int i = 0; i < 64; i++) values[i] = (i % 13) * 0.07f;
            new ParityForJob { Values = values, Tick = 5 }.ScheduleParallel(64, 8, default).Complete();

            var seen = new NativeArray<int>(64, Allocator.TempJob);
            new ParityThreadIndexJob { Seen = seen }.Schedule(64, 8).Complete();
            int seenSum = 0;
            for (int i = 0; i < 64; i++) seenSum += seen[i];
            h = MixU32(h, (uint)seenSum);

            var indices = new NativeList<int>(16, Allocator.TempJob);
            var w = new ParityDeferWriter { Indices = indices, Count = 32 }.Schedule();
            var k = new ParityDeferKernel { Indices = indices, Values = values }.Schedule(indices, 4, w);
            k.Complete();
            for (int i = 0; i < 32; i++) h = MixF32(h, values[i]);
            indices.Dispose(k).Complete();
            seen.Dispose();
            values.Dispose();

            var vec = new v256(1f, 2f, 3f, 4f, 5f, 6f, 7f, 8f);
            if (X86.Avx2.IsAvx2Supported && X86.Fma.IsFmaSupported)
            {
                var scale = new v256(0.5f);
                vec = X86.Fma.mm256_fmadd_ps(vec, scale, new v256(10f));
            }
            else
            {
                vec.Float0 = vec.Float0 * 0.5f + 10f;
                vec.Float1 = vec.Float1 * 0.5f + 10f;
                vec.Float2 = vec.Float2 * 0.5f + 10f;
                vec.Float3 = vec.Float3 * 0.5f + 10f;
                vec.Float4 = vec.Float4 * 0.5f + 10f;
                vec.Float5 = vec.Float5 * 0.5f + 10f;
                vec.Float6 = vec.Float6 * 0.5f + 10f;
                vec.Float7 = vec.Float7 * 0.5f + 10f;
            }
            h = MixF32(h, vec.Float0);
            h = MixF32(h, vec.Float3);
            h = MixF32(h, vec.Float7);

            var m = new float3x4(new float3(1f, 0f, 0f), new float3(0f, 1f, 0f), new float3(0f, 0f, 1f), new float3(2f, 3f, 4f));
            h = MixF32(h, m.c3.x + m.c3.y + m.c3.z);

            var id = new Unity.Entities.Hash128(1u, 2u, 3u, 4u);
            h = MixU32(h, id.Value.x ^ id.Value.w);
            return h;
        }

        private static ulong RunReferenceSoftmaxDigest()
        {
            const int n = 64;
            float* data = stackalloc float[n];
            for (int i = 0; i < n; i++) data[i] = ((i * 17) % 31 - 15) * 0.125f;
            float peak = float.NegativeInfinity;
            for (int i = 0; i < n; i++) if (data[i] > peak) peak = data[i];
            float total = 0f;
            for (int i = 0; i < n; i++) { data[i] = MathF.Exp(data[i] - peak); total += data[i]; }
            for (int i = 0; i < n; i++) data[i] /= total;
            ulong h = FnvOffset;
            for (int i = 0; i < n; i++) h = MixF32(h, data[i]);
            return h;
        }

        public static ParityResult Run(int ticks = 240, int entityCount = 128)
        {
            using var world = new World("StudioParity");
            var em = world.EntityManager;
            Entity cfgEntity = em.CreateSingleton(new ParityConfig { Tick = 0, DeltaTime = 1f / 60f, Seed = 1337u });
            var group = world.GetOrCreateSystemManaged<ParityGroup>();
            SystemHandle simHandle = world.GetOrCreateSystem<ParitySimSystem>();
            group.AddSystemToUpdateList(simHandle);

            var ecb = new EntityCommandBuffer(Allocator.Temp);
            for (int i = 0; i < entityCount; i++)
            {
                Entity e = ecb.CreateEntity();
                ecb.AddComponent(e, new ParityBody
                {
                    Id = (uint)i,
                    Position = new float3((i % 16) * 0.5f, 1.0f + (i / 16) * 0.75f, (i % 7) * 0.25f),
                    Velocity = new float3((i % 5 - 2) * 0.25f, (i % 3) * 0.5f, 0f),
                    Rotation = quaternion.identity,
                    Health = 1.0f + (i % 11) * 0.5f
                });
                ecb.AddComponent(e, new ParityActive());
                ecb.AddComponent(e, new ParityTag { Label = new FixedString64Bytes("body"), Key = new Unity.Entities.Hash128((uint)i, 1u, 2u, 3u) });
                ecb.AddBuffer<ParityEvent>(e);
            }
            ecb.Playback(em);
            ecb.Dispose();

            var allQuery = em.CreateEntityQuery(ComponentType.ReadOnly<ParityBody>());
            using (var spawned = allQuery.ToEntityArray(Allocator.Temp))
            {
                for (int i = 0; i < spawned.Length; i++)
                {
                    var b = em.GetComponentData<ParityBody>(spawned[i]);
                    em.GetBuffer<ParityEvent>(spawned[i]).Add(new ParityEvent { Tick = 0, Delta = (int)(b.Id % 9) });
                }
            }
            var activeQuery = em.CreateEntityQuery(ComponentType.ReadOnly<ParityBody>(), ComponentType.ReadOnly<ParityActive>());

            ulong t1 = 0, t30 = 0, t60 = 0, t120 = 0, t180 = 0, t240 = 0, fold = 0;
            ParityBody firstTick1 = default, secondTick1 = default;
            for (int tick = 1; tick <= ticks; tick++)
            {
                em.SetComponentData(cfgEntity, new ParityConfig { Tick = tick, DeltaTime = 1f / 60f, Seed = 1337u });
                group.Update();
                ulong d = DigestEntities(em, allQuery, out ParityBody f0, out ParityBody f1);
                if (tick == 1) { firstTick1 = f0; secondTick1 = f1; }
                fold ^= d + (ulong)tick * FnvPrime;
                if (tick == 1) t1 = d;
                if (tick == 30) t30 = d;
                if (tick == 60) t60 = d;
                if (tick == 120) t120 = d;
                if (tick == 180) t180 = d;
                if (tick == 240) t240 = d;
            }

            bool valid = world.Unmanaged.IsSystemValid(simHandle);
            var counters = em.GetComponentData<ParityCounters>(simHandle);
            int activeCount = activeQuery.CalculateEntityCount();
            ulong simd = RunContainersAndSimd();
            ulong softmax = RunReferenceSoftmaxDigest();

            byte* hashInput = stackalloc byte[6] { (byte)'s', (byte)'t', (byte)'u', (byte)'d', (byte)'i', (byte)'o' };
            uint2 xx = xxHash3.Hash64(hashInput, 6);
            ulong hashDigest = valid ? (xx.x | ((ulong)xx.y << 32)) : 0UL;

            return new ParityResult(t1, t30, t60, t120, t180, t240, fold, simd, softmax, hashDigest, counters.Starts, counters.Updates, activeCount, firstTick1, secondTick1);
        }
    }
}
