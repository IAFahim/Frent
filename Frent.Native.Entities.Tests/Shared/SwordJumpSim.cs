using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace FrentMiniGame
{
    public struct SwordJumpConfigBlob
    {
        public BlobArray<int> SlashDamages;
        public BlobPtr<float> Gravity;
        public BlobString WeaponName;
    }

    public struct SwordJumpConfig : IComponentData
    {
        public BlobAssetReference<SwordJumpConfigBlob> Blob;
        public float JumpSpeed;
        public int MaxJumps;
        public float SlashCooldown;
        public float SlashRange;
        public float SlashDuration;
        public Entity SlashPrefab;
        public FixedString64Bytes HeroTag;
        public global::Unity.Entities.Hash128 BuildId;
    }

    public struct HeroState : IComponentData
    {
        public float VelocityY;
        public int JumpsUsed;
        public int JumpCountTotal;
        public int SlashCountTotal;
        public int HitCountTotal;
        public float SlashTimer;
        public float CooldownTimer;
        public byte Grounded;
        public FixedList128Bytes<int> ActionLog;
    }

    public struct HeroInput : IComponentData
    {
        public byte JumpPressed;
        public byte SlashPressed;
    }

    public struct SlashActive : IComponentData, IEnableableComponent
    {
        public float Remaining;
    }

    public struct SlashHitbox : IComponentData
    {
        public int Damage;
        public float Lifetime;
        public Entity Owner;
    }

    public struct EnemyTag : IComponentData
    {
    }

    public struct EnemyHealth : IComponentData
    {
        public int Id;
        public int Hp;
        public int MaxHp;
        public byte Alive;
    }

    public struct TeamShared : ISharedComponentData, IEquatable<TeamShared>
    {
        public int TeamId;
        public bool Equals(TeamShared other) => TeamId == other.TeamId;
        public override int GetHashCode() => TeamId;
    }

    public struct ArenaChunkMeta : IComponentData
    {
        public int ZoneId;
    }

    [InternalBufferCapacity(4)]
    public struct HitEvent : IBufferElementData
    {
        public int Tick;
        public int Amount;
        public Entity Target;
    }

    public struct SimClock : IComponentData
    {
        public int Tick;
        public float Dt;
    }

    public static class SwordJumpScript
    {
        public const int TotalTicks = 180;

        public static HeroInput SampleInput(int tick)
        {
            return new HeroInput
            {
                JumpPressed = (tick == 5 || tick == 50 || tick == 95) ? (byte)1 : (byte)0,
                SlashPressed = (tick == 130 || tick == 155) ? (byte)1 : (byte)0
            };
        }

        public static ulong ComputeDigest(EntityManager em)
        {
            em.CompleteAllTrackedJobs();
            ulong h = 14695981039346656037UL;

            using (EntityQuery cq = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>()))
            {
                if (cq.CalculateEntityCount() == 1)
                {
                    SimClock clk = cq.GetSingleton<SimClock>();
                    Mix(ref h, (uint)clk.Tick);
                    MixFloat(ref h, clk.Dt);
                }
            }

            using (EntityQuery hq = em.CreateEntityQuery(
                ComponentType.ReadOnly<HeroState>(),
                ComponentType.ReadOnly<SwordJumpConfig>(),
                ComponentType.ReadOnly<LocalTransform>(),
                ComponentType.ReadOnly<HitEvent>()))
            {
                var hEnts = hq.ToEntityArray(Allocator.Temp);
                try
                {
                    for (int i = 0; i < hEnts.Length; i++)
                    {
                        Entity e = hEnts[i];
                        HeroState s = em.GetComponentData<HeroState>(e);
                        SwordJumpConfig cfg = em.GetComponentData<SwordJumpConfig>(e);
                        LocalTransform lt = em.GetComponentData<LocalTransform>(e);
                        MixFloat(ref h, lt.Position.x);
                        MixFloat(ref h, lt.Position.y);
                        MixFloat(ref h, lt.Position.z);
                        MixFloat(ref h, s.VelocityY);
                        Mix(ref h, (uint)s.JumpsUsed);
                        Mix(ref h, (uint)s.JumpCountTotal);
                        Mix(ref h, (uint)s.SlashCountTotal);
                        Mix(ref h, (uint)s.HitCountTotal);
                        MixFloat(ref h, s.SlashTimer);
                        MixFloat(ref h, s.CooldownTimer);
                        Mix(ref h, s.Grounded);
                        Mix(ref h, (uint)s.ActionLog.Length);
                        for (int a = 0; a < s.ActionLog.Length; a++)
                            Mix(ref h, (uint)s.ActionLog[a]);
                        Mix(ref h, em.IsComponentEnabled<SlashActive>(e) ? 1u : 0u);
                        Mix(ref h, (uint)em.GetSharedComponent<TeamShared>(e).TeamId);
                        Mix(ref h, (uint)em.GetChunkComponentData<ArenaChunkMeta>(e).ZoneId);
                        Mix(ref h, cfg.BuildId.Value.x);
                        Mix(ref h, cfg.BuildId.Value.y);
                        Mix(ref h, cfg.BuildId.Value.z);
                        Mix(ref h, cfg.BuildId.Value.w);
                        Mix(ref h, (uint)cfg.HeroTag.Length);
                        for (int b = 0; b < cfg.HeroTag.Length; b++)
                            Mix(ref h, cfg.HeroTag[b]);
                        if (cfg.Blob.IsCreated)
                        {
                            ref SwordJumpConfigBlob blob = ref cfg.Blob.Value;
                            MixFloat(ref h, blob.Gravity.Value);
                            Mix(ref h, (uint)blob.SlashDamages.Length);
                            for (int d = 0; d < blob.SlashDamages.Length; d++)
                                Mix(ref h, (uint)blob.SlashDamages[d]);
                            Mix(ref h, (uint)blob.WeaponName.Length);
                        }
                        DynamicBuffer<HitEvent> evs = em.GetBuffer<HitEvent>(e, true);
                        Mix(ref h, (uint)evs.Length);
                        for (int k = 0; k < evs.Length; k++)
                        {
                            Mix(ref h, (uint)evs[k].Tick);
                            Mix(ref h, (uint)evs[k].Amount);
                        }
                    }
                }
                finally
                {
                    hEnts.Dispose();
                }
            }

            using (EntityQuery eq = em.CreateEntityQuery(
                ComponentType.ReadOnly<EnemyTag>(),
                ComponentType.ReadOnly<EnemyHealth>(),
                ComponentType.ReadOnly<LocalTransform>()))
            {
                var healths = eq.ToComponentDataArray<EnemyHealth>(Allocator.Temp);
                var tfs = eq.ToComponentDataArray<LocalTransform>(Allocator.Temp);
                var order = new int[healths.Length];
                for (int i = 0; i < order.Length; i++) order[i] = i;
                Array.Sort(order, (a, b) => healths[a].Id.CompareTo(healths[b].Id));
                try
                {
                    Mix(ref h, (uint)order.Length);
                    for (int k = 0; k < order.Length; k++)
                    {
                        int idx = order[k];
                        Mix(ref h, (uint)healths[idx].Id);
                        Mix(ref h, (uint)healths[idx].Hp);
                        Mix(ref h, (uint)healths[idx].MaxHp);
                        Mix(ref h, healths[idx].Alive);
                        MixFloat(ref h, tfs[idx].Position.x);
                    }
                }
                finally
                {
                    healths.Dispose();
                    tfs.Dispose();
                }
            }

            EntityQueryDesc slashDesc = new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<SlashHitbox>() }
            };
            using (EntityQuery sq = em.CreateEntityQuery(slashDesc))
            {
                var boxes = sq.ToComponentDataArray<SlashHitbox>(Allocator.Temp);
                try
                {
                    Mix(ref h, (uint)boxes.Length);
                    for (int i = 0; i < boxes.Length; i++)
                    {
                        Mix(ref h, (uint)boxes[i].Damage);
                        MixFloat(ref h, boxes[i].Lifetime);
                    }
                }
                finally
                {
                    boxes.Dispose();
                }
            }

            return h;
        }

        private static void MixFloat(ref ulong h, float v)
        {
            uint bits = (uint)BitConverter.SingleToInt32Bits(v);
            Mix(ref h, bits);
        }

        private static void Mix(ref ulong h, uint v)
        {
            h ^= v;
            h *= 1099511628211UL;
        }
    }

    [DisableAutoCreation]
    [BurstCompile]
    public partial struct SwordJumpStepSystem : ISystem
    {
        private EntityQuery _heroQuery;
        private EntityQuery _enemyQuery;
        private EntityQuery _slashQuery;
        private EntityQuery _clockQuery;
        public int ManagedHits;

        [BurstDiscard]
        private static void RecordManagedHit(ref int hits) => hits++;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            _heroQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAllRW<HeroState, LocalTransform>()
                .WithAllRW<HitEvent>()
                .WithAll<HeroInput, SwordJumpConfig>()
                .Build(ref state);
            _enemyQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<EnemyTag, LocalTransform>()
                .WithAllRW<EnemyHealth>()
                .Build(ref state);
            _slashQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAllRW<SlashHitbox, LocalTransform>()
                .Build(ref state);
            _clockQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAllRW<SimClock>()
                .Build(ref state);
            state.RequireForUpdate(_heroQuery);
            state.RequireForUpdate(_clockQuery);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            RecordManagedHit(ref ManagedHits);
            state.Dependency.Complete();
            EntityManager em = state.EntityManager;
            Entity clockEntity = _clockQuery.GetSingletonEntity();
            SimClock clk = em.GetComponentData<SimClock>(clockEntity);
            float dt = clk.Dt;

            NativeArray<Entity> heroes = _heroQuery.ToEntityArray(Allocator.Temp);
            NativeArray<Entity> enemies = _enemyQuery.ToEntityArray(Allocator.Temp);
            NativeArray<Entity> slashes = _slashQuery.ToEntityArray(Allocator.Temp);
            var ecb = new EntityCommandBuffer(Allocator.Temp);
            try
            {
                for (int i = 0; i < heroes.Length; i++)
                {
                    Entity he = heroes[i];
                    HeroState hs = em.GetComponentData<HeroState>(he);
                    HeroInput inp = em.GetComponentData<HeroInput>(he);
                    SwordJumpConfig cfg = em.GetComponentData<SwordJumpConfig>(he);
                    LocalTransform lt = em.GetComponentData<LocalTransform>(he);
                    float gravity = cfg.Blob.Value.Gravity.Value;

                    if (hs.CooldownTimer > 0f)
                        hs.CooldownTimer = math.max(0f, hs.CooldownTimer - dt);
                    if (hs.SlashTimer > 0f)
                    {
                        hs.SlashTimer = math.max(0f, hs.SlashTimer - dt);
                        if (hs.SlashTimer <= 0f)
                            em.SetComponentEnabled<SlashActive>(he, false);
                    }

                    if (inp.JumpPressed != 0 && hs.JumpsUsed < cfg.MaxJumps && hs.Grounded != 0)
                    {
                        hs.VelocityY = cfg.JumpSpeed;
                        hs.Grounded = 0;
                        hs.JumpsUsed++;
                        hs.JumpCountTotal++;
                        if (hs.ActionLog.Length < hs.ActionLog.Capacity)
                            hs.ActionLog.Add(1000 + clk.Tick);
                    }

                    hs.VelocityY += gravity * dt;
                    lt.Position.y += hs.VelocityY * dt;
                    if (lt.Position.y <= 0f)
                    {
                        lt.Position.y = 0f;
                        hs.VelocityY = 0f;
                        hs.Grounded = 1;
                        hs.JumpsUsed = 0;
                    }

                    if (inp.SlashPressed != 0 && hs.CooldownTimer <= 0f)
                    {
                        int comboIdx = hs.SlashCountTotal % cfg.Blob.Value.SlashDamages.Length;
                        int dmg = cfg.Blob.Value.SlashDamages[comboIdx];
                        hs.SlashCountTotal++;
                        hs.SlashTimer = cfg.SlashDuration;
                        hs.CooldownTimer = cfg.SlashCooldown;
                        em.SetComponentEnabled<SlashActive>(he, true);
                        em.SetComponentData(he, new SlashActive { Remaining = cfg.SlashDuration });
                        if (hs.ActionLog.Length < hs.ActionLog.Capacity)
                            hs.ActionLog.Add(2000 + clk.Tick);

                        if (cfg.SlashPrefab != Entity.Null)
                        {
                            Entity spawned = ecb.Instantiate(cfg.SlashPrefab);
                            ecb.SetComponent(spawned, LocalTransform.FromPosition(lt.Position + new float3(cfg.SlashRange * 0.5f, 1f, 0f)));
                            ecb.SetComponent(spawned, new SlashHitbox { Damage = dmg, Lifetime = cfg.SlashDuration, Owner = he });
                        }

                        DynamicBuffer<HitEvent> evBuf = em.GetBuffer<HitEvent>(he);
                        for (int j = 0; j < enemies.Length; j++)
                        {
                            Entity ee = enemies[j];
                            EnemyHealth eh = em.GetComponentData<EnemyHealth>(ee);
                            if (eh.Alive == 0) continue;
                            LocalTransform elt = em.GetComponentData<LocalTransform>(ee);
                            float dist = math.distance(lt.Position.xz, elt.Position.xz);
                            if (dist <= cfg.SlashRange)
                            {
                                eh.Hp = math.max(0, eh.Hp - dmg);
                                if (eh.Hp == 0) eh.Alive = 0;
                                em.SetComponentData(ee, eh);
                                evBuf.Add(new HitEvent { Tick = clk.Tick, Amount = dmg, Target = ee });
                                hs.HitCountTotal++;
                            }
                        }
                    }

                    em.SetComponentData(he, hs);
                    em.SetComponentData(he, lt);
                }

                for (int i = 0; i < slashes.Length; i++)
                {
                    Entity se = slashes[i];
                    SlashHitbox hb = em.GetComponentData<SlashHitbox>(se);
                    hb.Lifetime -= dt;
                    if (hb.Lifetime <= 0f)
                        ecb.DestroyEntity(se);
                    else
                        em.SetComponentData(se, hb);
                }

                ecb.Playback(em);
                clk.Tick++;
                em.SetComponentData(clockEntity, clk);
            }
            finally
            {
                ecb.Dispose();
                heroes.Dispose();
                enemies.Dispose();
                slashes.Dispose();
            }
        }
    }
}
