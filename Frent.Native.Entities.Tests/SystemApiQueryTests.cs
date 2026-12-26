using NUnit.Framework;
using Unity.Entities;

namespace UnityCompatTests
{
    public struct SystemApiTestSystem : ISystem
    {
        public int Count1;
        public int Count2;
        public int Count3;
        public int Count4;
        public int Count5;
        public int Count6;
        public int Count7;
        public int FilteredCount;
        public int WithEntityCount;
        public int BuilderCount;

        public void OnUpdate(ref SystemState state)
        {
            Count1 = 0;
            foreach (RefRW<Pos> p in SystemAPI.Query<RefRW<Pos>>()) { p.ValueRW.X += 1f; Count1++; }

            Count2 = 0;
            foreach ((RefRW<Pos> p, RefRO<Vel> v) in SystemAPI.Query<RefRW<Pos>, RefRO<Vel>>())
            { p.ValueRW.X += v.ValueRO.X; Count2++; }

            Count3 = 0;
            foreach ((RefRO<Pos> p, RefRO<Vel> v, RefRO<Acc> a) in SystemAPI.Query<RefRO<Pos>, RefRO<Vel>, RefRO<Acc>>())
            { _ = p.ValueRO.X + v.ValueRO.X + a.ValueRO.Value; Count3++; }

            Count4 = 0;
            foreach ((RefRO<Pos> _, RefRO<Vel> _, RefRO<Acc> _, RefRO<Mass> _) in SystemAPI.Query<RefRO<Pos>, RefRO<Vel>, RefRO<Acc>, RefRO<Mass>>())
                Count4++;

            Count5 = 0;
            foreach ((RefRO<Pos> _, RefRO<Vel> _, RefRO<Acc> _, RefRO<Mass> _, RefRO<Health> _) in SystemAPI.Query<RefRO<Pos>, RefRO<Vel>, RefRO<Acc>, RefRO<Mass>, RefRO<Health>>())
                Count5++;

            Count6 = 0;
            foreach ((RefRO<Pos> _, RefRO<Vel> _, RefRO<Acc> _, RefRO<Mass> _, RefRO<Health> _, RefRO<Score> _) in SystemAPI.Query<RefRO<Pos>, RefRO<Vel>, RefRO<Acc>, RefRO<Mass>, RefRO<Health>, RefRO<Score>>())
                Count6++;

            Count7 = 0;
            foreach ((RefRO<Pos> _, RefRO<Vel> _, RefRO<Acc> _, RefRO<Mass> _, RefRO<Health> _, RefRO<Score> _, RefRO<Energy> _) in SystemAPI.Query<RefRO<Pos>, RefRO<Vel>, RefRO<Acc>, RefRO<Mass>, RefRO<Health>, RefRO<Score>, RefRO<Energy>>())
                Count7++;

            FilteredCount = 0;
            foreach (RefRO<Pos> _ in SystemAPI.Query<RefRO<Pos>>().WithSharedComponentFilter(new TeamShared { TeamId = 2 }))
                FilteredCount++;

            WithEntityCount = 0;
            foreach ((RefRO<Pos> _, Entity e) in SystemAPI.Query<RefRO<Pos>>().WithEntityAccess().WithAll<Vel>())
            {
                Assert.That(SystemAPI.Exists(e), Is.True);
                WithEntityCount++;
            }

            EntityQuery qb = SystemAPI.QueryBuilder().WithAll<Pos, Vel>().WithNone<MarkerB>().Build();
            BuilderCount = qb.CalculateEntityCount();
        }
    }

    public class SystemApiQueryTests
    {
        [Test]
        public void Query_Arities1To7_SharedFilter_EntityAccess_AndQueryBuilder()
        {
            using var world = new World("sysapi");
            EntityManager em = world.EntityManager;
            Entity e1 = em.CreateEntity(
                ComponentType.ReadWrite<Pos>(),
                ComponentType.ReadWrite<Vel>(),
                ComponentType.ReadWrite<Acc>(),
                ComponentType.ReadWrite<Mass>(),
                ComponentType.ReadWrite<Health>(),
                ComponentType.ReadWrite<Score>(),
                ComponentType.ReadWrite<Energy>());
            em.AddSharedComponent(e1, new TeamShared { TeamId = 1 });

            Entity e2 = em.CreateEntity(
                ComponentType.ReadWrite<Pos>(),
                ComponentType.ReadWrite<Vel>(),
                ComponentType.ReadWrite<Acc>(),
                ComponentType.ReadWrite<Mass>(),
                ComponentType.ReadWrite<Health>(),
                ComponentType.ReadWrite<Score>(),
                ComponentType.ReadWrite<Energy>());
            em.AddSharedComponent(e2, new TeamShared { TeamId = 2 });

            Entity e3 = em.CreateEntity(ComponentType.ReadWrite<Pos>());
            em.AddSharedComponent(e3, new TeamShared { TeamId = 2 });

            Entity e4 = em.CreateEntity(ComponentType.ReadWrite<Pos>(), ComponentType.ReadWrite<Vel>(), ComponentType.ReadWrite<MarkerB>());
            em.AddSharedComponent(e4, new TeamShared { TeamId = 2 });

            SystemHandle h = world.GetOrCreateSystem<SystemApiTestSystem>();
            h.Update(world.Unmanaged);
            ref SystemApiTestSystem sys = ref world.Unmanaged.World.GetEntry<SystemApiTestSystem>(h);

            Assert.That(sys.Count1, Is.EqualTo(4));
            Assert.That(sys.Count2, Is.EqualTo(3));
            Assert.That(sys.Count3, Is.EqualTo(2));
            Assert.That(sys.Count4, Is.EqualTo(2));
            Assert.That(sys.Count5, Is.EqualTo(2));
            Assert.That(sys.Count6, Is.EqualTo(2));
            Assert.That(sys.Count7, Is.EqualTo(2));
            Assert.That(sys.FilteredCount, Is.EqualTo(3));
            Assert.That(sys.WithEntityCount, Is.EqualTo(3));
            Assert.That(sys.BuilderCount, Is.EqualTo(2));

            EntityQuery qTwoShared = em.CreateEntityQuery(ComponentType.ReadOnly<Pos>(), ComponentType.ReadOnly<TeamShared>(), ComponentType.ReadOnly<BucketShared>());
            Entity s1 = em.CreateEntity(ComponentType.ReadOnly<Pos>());
            em.AddSharedComponent(s1, new TeamShared { TeamId = 10 });
            em.AddSharedComponent(s1, new BucketShared { Bucket = 1 });
            Entity s2 = em.CreateEntity(ComponentType.ReadOnly<Pos>());
            em.AddSharedComponent(s2, new TeamShared { TeamId = 10 });
            em.AddSharedComponent(s2, new BucketShared { Bucket = 2 });
            qTwoShared.SetSharedComponentFilter(new TeamShared { TeamId = 10 }, new BucketShared { Bucket = 2 });
            Assert.That(qTwoShared.CalculateEntityCount(), Is.EqualTo(1));
        }

        [Test]
        public void Singletons_CreateGetSetTry()
        {
            using var world = new World("singletons");
            EntityManager em = world.EntityManager;
            em.CreateSingleton(new GameConfig { Gravity = 1.62f });
            EntityQuery q = em.CreateEntityQuery(ComponentType.ReadWrite<GameConfig>());
            Assert.That(q.HasSingleton<GameConfig>(), Is.True);
            Assert.That(q.GetSingleton<GameConfig>().Gravity, Is.EqualTo(1.62f).Within(1e-5f));
            q.SetSingleton(new GameConfig { Gravity = 9.81f });
            Assert.That(q.TryGetSingleton(out GameConfig cfg), Is.True);
            Assert.That(cfg.Gravity, Is.EqualTo(9.81f).Within(1e-5f));
        }
    }
}
