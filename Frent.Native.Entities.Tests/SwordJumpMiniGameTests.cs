using System;
using System.IO;
using FrentMiniGame;
using NUnit.Framework;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Transforms;

namespace StudioFrentSceneTests
{
    public unsafe class SwordJumpMiniGameTests
    {
        [Test]
        public void SwordJumpMiniGameRunsThreeJumpsAndTwoSlashesInFrent()
        {
            long liveBefore = UnsafeUtility.LiveBlocks;
            using var world = new World("SwordJumpLocal");
            EntityManager em = world.EntityManager;

            BlobAssetReference<SwordJumpConfigBlob> blob;
            using (var bb = new BlobBuilder(Allocator.Temp))
            {
                ref SwordJumpConfigBlob root = ref bb.ConstructRoot<SwordJumpConfigBlob>();
                BlobBuilderArray<int> dmgs = bb.Allocate(ref root.SlashDamages, 3);
                dmgs[0] = 25;
                dmgs[1] = 35;
                dmgs[2] = 50;
                ref float grav = ref bb.Allocate(ref root.Gravity);
                grav = -20f;
                bb.AllocateString(ref root.WeaponName, "IronBlade");
                blob = bb.CreateBlobAssetReference<SwordJumpConfigBlob>(Allocator.Persistent);
            }

            try
            {
                Entity slashPrefab = em.CreateEntity(
                    ComponentType.ReadWrite<Prefab>(),
                    ComponentType.ReadWrite<LocalTransform>(),
                    ComponentType.ReadWrite<SlashHitbox>());
                em.SetComponentData(slashPrefab, LocalTransform.Identity);
                em.SetComponentData(slashPrefab, new SlashHitbox { Damage = 0, Lifetime = 0.25f, Owner = Entity.Null });
                DynamicBuffer<LinkedEntityGroup> leg = em.AddBuffer<LinkedEntityGroup>(slashPrefab);
                leg.Add(new LinkedEntityGroup { Value = slashPrefab });

                Entity hero = em.CreateEntity(
                    ComponentType.ReadWrite<LocalTransform>(),
                    ComponentType.ReadWrite<HeroState>(),
                    ComponentType.ReadWrite<HeroInput>(),
                    ComponentType.ReadWrite<SwordJumpConfig>(),
                    ComponentType.ReadWrite<SlashActive>());
                em.AddBuffer<HitEvent>(hero);
                em.AddSharedComponent(hero, new TeamShared { TeamId = 1 });
                em.AddChunkComponentData<ArenaChunkMeta>(hero);
                em.SetChunkComponentData(hero, new ArenaChunkMeta { ZoneId = 42 });
                em.SetName(hero, "Hero");
                em.SetComponentData(hero, LocalTransform.Identity);
                em.SetComponentData(hero, new HeroState { Grounded = 1 });
                em.SetComponentEnabled<SlashActive>(hero, false);
                em.SetComponentData(hero, new SwordJumpConfig
                {
                    Blob = blob,
                    JumpSpeed = 6f,
                    MaxJumps = 3,
                    SlashCooldown = 0.25f,
                    SlashRange = 3.5f,
                    SlashDuration = 0.2f,
                    SlashPrefab = slashPrefab,
                    HeroTag = "Knight",
                    BuildId = new global::Unity.Entities.Hash128(0x11u, 0x22u, 0x33u, 0x44u)
                });

                Entity e0 = CreateEnemy(em, 1, 2.0f, 50);
                Entity e1 = CreateEnemy(em, 2, 3.0f, 60);
                Entity e2 = CreateEnemy(em, 3, 10.0f, 50);
                _ = e0; _ = e1; _ = e2;

                em.CreateSingleton(new SimClock { Tick = 0, Dt = 1f / 60f });
                SystemHandle sys = world.GetOrCreateSystem<SwordJumpStepSystem>();

                for (int t = 0; t < SwordJumpScript.TotalTicks; t++)
                {
                    em.SetComponentData(hero, SwordJumpScript.SampleInput(t));
                    sys.Update(world.Unmanaged);
                    if (t == 0 || t == 5 || t == 50 || t == 95 || t == 130 || t == 155 || t == 179)
                        TestContext.Out.WriteLine($"FRENT_MINIGAME_TICK_{t + 1}={SwordJumpScript.ComputeDigest(em):X16}");
                }

                HeroState finalHero = em.GetComponentData<HeroState>(hero);
                Assert.That(finalHero.JumpCountTotal, Is.EqualTo(3));
                Assert.That(finalHero.SlashCountTotal, Is.EqualTo(2));
                Assert.That(finalHero.HitCountTotal, Is.EqualTo(4));
                Assert.That(finalHero.ActionLog.Length, Is.EqualTo(5));
                Assert.That(em.IsComponentEnabled<SlashActive>(hero), Is.False);
                Assert.That(em.GetComponentData<EnemyHealth>(e0).Alive, Is.EqualTo(0));
                Assert.That(em.GetComponentData<EnemyHealth>(e1).Alive, Is.EqualTo(0));
                Assert.That(em.GetComponentData<EnemyHealth>(e2).Hp, Is.EqualTo(50));
            }
            finally
            {
                blob.Dispose();
            }

            world.Dispose();
            Assert.That(UnsafeUtility.LiveBlocks, Is.EqualTo(liveBefore));
        }

        [Test]
        public void LoadedUnityMiniGameSceneMatchesUnityBurstDigestsBitExact()
        {
            string scenePath = Environment.GetEnvironmentVariable("FRENT_MINIGAME_SCENE")
                ?? Path.Combine(AppContext.BaseDirectory, "Fixtures", "minigame.frentscene");
            string expectedPath = Environment.GetEnvironmentVariable("FRENT_MINIGAME_UNITY_TXT")
                ?? Path.Combine(AppContext.BaseDirectory, "Fixtures", "minigame-unity.txt");
            Assert.That(File.Exists(scenePath), Is.True, $"Missing fixture: {scenePath}");
            Assert.That(File.Exists(expectedPath), Is.True, $"Missing fixture: {expectedPath}");

            long liveBefore = UnsafeUtility.LiveBlocks;
            using var world = new World("SwordJumpFromUnity");
            using FrentSceneInstance scene = FrentSceneLoader.Load(world, scenePath);
            EntityManager em = world.EntityManager;
            Entity hero = scene.GetEntity("Hero");

            SwordJumpConfig cfg = em.GetComponentData<SwordJumpConfig>(hero);
            Assert.That(cfg.HeroTag.ToString(), Is.EqualTo("Knight"));
            Assert.That(cfg.BuildId, Is.EqualTo(new global::Unity.Entities.Hash128(0x11u, 0x22u, 0x33u, 0x44u)));
            Assert.That(cfg.Blob.IsCreated, Is.True);
            Assert.That(cfg.Blob.Value.WeaponName.ToString(), Is.EqualTo("IronBlade"));
            Assert.That(cfg.Blob.Value.Gravity.Value, Is.EqualTo(-20f));
            Assert.That(cfg.Blob.Value.SlashDamages.Length, Is.EqualTo(3));
            Assert.That(cfg.Blob.Value.SlashDamages[0], Is.EqualTo(25));
            Assert.That(cfg.Blob.Value.SlashDamages[1], Is.EqualTo(35));
            Assert.That(cfg.Blob.Value.SlashDamages[2], Is.EqualTo(50));
            Assert.That(cfg.SlashPrefab, Is.Not.EqualTo(Entity.Null));
            Assert.That(em.HasComponent<Prefab>(cfg.SlashPrefab), Is.True);
            Assert.That(em.IsComponentEnabled<SlashActive>(hero), Is.False);
            Assert.That(em.GetSharedComponent<TeamShared>(hero).TeamId, Is.EqualTo(1));
            Assert.That(em.GetChunkComponentData<ArenaChunkMeta>(hero).ZoneId, Is.EqualTo(42));

            var expected = new System.Collections.Generic.Dictionary<int, string>();
            foreach (string line in File.ReadAllLines(expectedPath))
            {
                if (!line.StartsWith("UNITY_MINIGAME_TICK_", StringComparison.Ordinal)) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                int tickNum = int.Parse(line.Substring("UNITY_MINIGAME_TICK_".Length, eq - "UNITY_MINIGAME_TICK_".Length));
                expected[tickNum] = line.Substring(eq + 1).Trim();
            }

            SystemHandle sys = world.GetOrCreateSystem<SwordJumpStepSystem>();
            for (int t = 0; t < SwordJumpScript.TotalTicks; t++)
            {
                em.SetComponentData(hero, SwordJumpScript.SampleInput(t));
                sys.Update(world.Unmanaged);
                int tickNum = t + 1;
                if (expected.TryGetValue(tickNum, out string? want))
                {
                    string got = SwordJumpScript.ComputeDigest(em).ToString("X16");
                    TestContext.Out.WriteLine($"MATCH_CHECK_TICK_{tickNum} FRENT={got} UNITY={want}");
                    Assert.That(got, Is.EqualTo(want), $"Digest mismatch at tick {tickNum}");
                }
            }

            HeroState finalHero = em.GetComponentData<HeroState>(hero);
            Assert.That(finalHero.JumpCountTotal, Is.EqualTo(3));
            Assert.That(finalHero.SlashCountTotal, Is.EqualTo(2));
            Assert.That(finalHero.HitCountTotal, Is.EqualTo(4));
            Assert.That(em.GetComponentData<EnemyHealth>(scene.GetEntity("Enemy_1")).Alive, Is.EqualTo(0));
            Assert.That(em.GetComponentData<EnemyHealth>(scene.GetEntity("Enemy_2")).Alive, Is.EqualTo(0));
            Assert.That(em.GetComponentData<EnemyHealth>(scene.GetEntity("Enemy_3")).Hp, Is.EqualTo(50));

            scene.Dispose();
            world.Dispose();
            Assert.That(UnsafeUtility.LiveBlocks, Is.EqualTo(liveBefore));
        }

        private static Entity CreateEnemy(EntityManager em, int id, float x, int hp)
        {
            Entity e = em.CreateEntity(
                ComponentType.ReadWrite<EnemyTag>(),
                ComponentType.ReadWrite<EnemyHealth>(),
                ComponentType.ReadWrite<LocalTransform>());
            em.SetName(e, $"Enemy_{id}");
            em.SetComponentData(e, new EnemyHealth { Id = id, Hp = hp, MaxHp = hp, Alive = 1 });
            em.SetComponentData(e, LocalTransform.FromPosition(x, 0f, 0f));
            return e;
        }
    }
}
