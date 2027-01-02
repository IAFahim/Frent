using NUnit.Framework;
using Unity.Entities;

namespace UnityCompatTests
{
    public class SystemApiDisabledForeachTests
    {
        public struct AdvanceVersion : ISystem { public void OnUpdate(ref SystemState state) { } }

        private static void Mark(ref int mask, float x)
        {
            int i=(int)x;
            Assert.That(x, Is.EqualTo((float)i));
            Assert.That(i, Is.InRange(0, 15));
            int bit=1<<i;
            Assert.That(mask&bit, Is.Zero, "entity visited twice");
            mask|=bit;
        }

        private static void CheckDisabled(EnabledRefRO<ActiveFlag> f)
        {
            Assert.That(f.IsValid, Is.True);
            Assert.That(f.ValueRO, Is.False);
        }

        private static Entity Actor(EntityManager em,int key,bool enabled)
        {
            Entity e=em.CreateEntity(ComponentType.ReadWrite<Pos>(),ComponentType.ReadWrite<ActiveFlag>());
            em.SetComponentData(e,new Pos{X=key});
            em.SetComponentEnabled<ActiveFlag>(e,enabled);
            return e;
        }

        private static uint Version<T>(EntityManager em,Entity e) where T:unmanaged
        {
            var h=em.GetComponentTypeHandle<T>(true);
            return em.GetChunk(e).GetChangeVersion(ref h);
        }

        public struct SampleSystem : ISystem
        {
            public int Count,Mask;
            public void OnUpdate(ref SystemState state)
            {
                Count=Mask=0;
                foreach ((RefRO<Pos> p,EnabledRefRO<ActiveFlag> flag) in SystemAPI.Query<RefRO<Pos>,EnabledRefRO<ActiveFlag>>().WithDisabled<ActiveFlag>())
                {
                    CheckDisabled(flag);
                    Mark(ref Mask,p.ValueRO.X);
                    Count++;
                }
            }
        }

        [Test]
        public void SampleShapeCountsThreeDisabledActorsAndReadOnlyDoesNotStamp()
        {
            using var world=new World("disabled-sample-shape");
            var em=world.EntityManager;
            var e0=Actor(em,0,true);
            var e1=Actor(em,1,false);
            Actor(em,2,false);Actor(em,3,false);
            em.SetComponentData(em.CreateEntity(ComponentType.ReadWrite<Pos>()),new Pos{X=4});
            world.GetOrCreateSystem<AdvanceVersion>().Update(world.Unmanaged);
            uint pBefore=Version<Pos>(em,e1),flagBefore=Version<ActiveFlag>(em,e1);
            var h=world.GetOrCreateSystem<SampleSystem>();
            h.Update(world.Unmanaged);
            ref var system=ref world.Unmanaged.GetUnsafeSystemRef<SampleSystem>(h);
            Assert.That(system.Count,Is.EqualTo(3));
            Assert.That(system.Mask,Is.EqualTo(14));
            Assert.That(Version<Pos>(em,e1),Is.EqualTo(pBefore));
            Assert.That(Version<ActiveFlag>(em,e1),Is.EqualTo(flagBefore));
            Assert.That(em.IsComponentEnabled<ActiveFlag>(e0),Is.True);
            Assert.That(em.IsComponentEnabled<ActiveFlag>(e1),Is.False);
        }

        public struct DataWriteSystem : ISystem
        {
            public int Mask;
            public void OnUpdate(ref SystemState state)
            {
                Mask=0;
                foreach ((RefRW<Pos> p,EnabledRefRO<ActiveFlag> flag,Entity _) in SystemAPI.Query<RefRW<Pos>,EnabledRefRO<ActiveFlag>>().WithEntityAccess().WithDisabled<ActiveFlag>())
                {
                    CheckDisabled(flag);
                    Mark(ref Mask,p.ValueRO.X);
                    p.ValueRW.Y=17;
                }
            }
        }

        public struct EnableWriteSystem : ISystem
        {
            public int Mask;
            public void OnUpdate(ref SystemState state)
            {
                Mask=0;
                foreach ((RefRO<Pos> p,EnabledRefRW<ActiveFlag> flag,Entity entity) in SystemAPI.Query<RefRO<Pos>,EnabledRefRW<ActiveFlag>>().WithDisabled<ActiveFlag>().WithEntityAccess())
                {
                    Assert.That(flag.IsValid,Is.True);
                    Assert.That(flag.ValueRO,Is.False);
                    Assert.That(state.EntityManager.GetComponentData<Pos>(entity).X,Is.EqualTo(p.ValueRO.X));
                    Mark(ref Mask,p.ValueRO.X);
                    flag.ValueRW=true;
                }
            }
        }

        [Test]
        public void DisabledForeachWritesOnlyIntendedTypeAndReevaluates()
        {
            using var world=new World("disabled-read-write");
            var em=world.EntityManager;
            var enabled=Actor(em,0,true);
            var actors=new[]{Actor(em,1,false),Actor(em,2,false),Actor(em,3,false)};
            var other=em.CreateEntity(ComponentType.ReadWrite<ActiveFlag>());
            em.SetComponentEnabled<ActiveFlag>(other,false);
            world.GetOrCreateSystem<AdvanceVersion>().Update(world.Unmanaged);
            uint roFlag=Version<ActiveFlag>(em,actors[0]),otherFlag=Version<ActiveFlag>(em,other);
            uint writingData=em.GlobalSystemVersion;
            var data=world.GetOrCreateSystem<DataWriteSystem>();data.Update(world.Unmanaged);
            Assert.That(world.Unmanaged.GetUnsafeSystemRef<DataWriteSystem>(data).Mask,Is.EqualTo(14));
            Assert.That(Version<Pos>(em,actors[0]),Is.EqualTo(writingData));
            Assert.That(Version<ActiveFlag>(em,actors[0]),Is.EqualTo(roFlag));
            foreach(var e in actors)
            {
                Assert.That(em.GetComponentData<Pos>(e).Y,Is.EqualTo(17));
                Assert.That(em.IsComponentEnabled<ActiveFlag>(e),Is.False);
            }
            Assert.That(em.GetComponentData<Pos>(enabled).Y,Is.Zero);
            uint posBefore=Version<Pos>(em,actors[0]),writingFlag=em.GlobalSystemVersion;
            var toggle=world.GetOrCreateSystem<EnableWriteSystem>();toggle.Update(world.Unmanaged);
            Assert.That(world.Unmanaged.GetUnsafeSystemRef<EnableWriteSystem>(toggle).Mask,Is.EqualTo(14));
            foreach(var e in actors) Assert.That(em.IsComponentEnabled<ActiveFlag>(e),Is.True);
            Assert.That(Version<ActiveFlag>(em,actors[0]),Is.EqualTo(writingFlag));
            Assert.That(Version<Pos>(em,actors[0]),Is.EqualTo(posBefore));
            Assert.That(em.IsComponentEnabled<ActiveFlag>(other),Is.False);
            Assert.That(Version<ActiveFlag>(em,other),Is.EqualTo(otherFlag));
            toggle.Update(world.Unmanaged);
            Assert.That(world.Unmanaged.GetUnsafeSystemRef<EnableWriteSystem>(toggle).Mask,Is.Zero);
            Assert.That(Version<ActiveFlag>(em,actors[0]),Is.EqualTo(writingFlag));
        }

        public struct AritySystem : ISystem
        {
            public int Count1,Mask2,Mask3,Mask4,Mask5,Mask6,Mask7;
            public int EntityMask1,EntityMask2,EntityMask3,EntityMask4,EntityMask5,EntityMask6,EntityMask7;
            public int DefaultMask;
            public void OnUpdate(ref SystemState state)
            {
                foreach (EnabledRefRO<ActiveFlag> f in SystemAPI.Query<EnabledRefRO<ActiveFlag>>().WithDisabled<ActiveFlag>())
                { CheckDisabled(f); Count1++; }
                foreach ((EnabledRefRO<ActiveFlag> f, Entity e) in SystemAPI.Query<EnabledRefRO<ActiveFlag>>().WithEntityAccess().WithDisabled<ActiveFlag>())
                { CheckDisabled(f); Mark(ref EntityMask1, state.EntityManager.GetComponentData<Pos>(e).X); }
                foreach ((EnabledRefRO<ActiveFlag> f, RefRO<Pos> p) in SystemAPI.Query<EnabledRefRO<ActiveFlag>, RefRO<Pos>>().WithDisabled<ActiveFlag>())
                { CheckDisabled(f); Mark(ref Mask2, p.ValueRO.X); }
                foreach ((EnabledRefRO<ActiveFlag> f, RefRO<Pos> _, Entity e) in SystemAPI.Query<EnabledRefRO<ActiveFlag>, RefRO<Pos>>().WithDisabled<ActiveFlag>().WithEntityAccess())
                { CheckDisabled(f); Mark(ref EntityMask2, state.EntityManager.GetComponentData<Pos>(e).X); }
                foreach ((EnabledRefRO<ActiveFlag> f, RefRO<Pos> p, RefRO<Vel> _) in SystemAPI.Query<EnabledRefRO<ActiveFlag>, RefRO<Pos>, RefRO<Vel>>().WithDisabled<ActiveFlag>())
                { CheckDisabled(f); Mark(ref Mask3, p.ValueRO.X); }
                foreach ((EnabledRefRO<ActiveFlag> f, RefRO<Pos> _, RefRO<Vel> _, Entity e) in SystemAPI.Query<EnabledRefRO<ActiveFlag>, RefRO<Pos>, RefRO<Vel>>().WithEntityAccess().WithDisabled<ActiveFlag>())
                { CheckDisabled(f); Mark(ref EntityMask3, state.EntityManager.GetComponentData<Pos>(e).X); }
                foreach ((EnabledRefRO<ActiveFlag> f, RefRO<Pos> p, RefRO<Vel> _, RefRO<Acc> _) in SystemAPI.Query<EnabledRefRO<ActiveFlag>, RefRO<Pos>, RefRO<Vel>, RefRO<Acc>>().WithDisabled<ActiveFlag>())
                { CheckDisabled(f); Mark(ref Mask4, p.ValueRO.X); }
                foreach ((EnabledRefRO<ActiveFlag> f, RefRO<Pos> _, RefRO<Vel> _, RefRO<Acc> _, Entity e) in SystemAPI.Query<EnabledRefRO<ActiveFlag>, RefRO<Pos>, RefRO<Vel>, RefRO<Acc>>().WithDisabled<ActiveFlag>().WithEntityAccess())
                { CheckDisabled(f); Mark(ref EntityMask4, state.EntityManager.GetComponentData<Pos>(e).X); }
                foreach ((EnabledRefRO<ActiveFlag> f, RefRO<Pos> p, RefRO<Vel> _, RefRO<Acc> _, RefRO<Mass> _) in SystemAPI.Query<EnabledRefRO<ActiveFlag>, RefRO<Pos>, RefRO<Vel>, RefRO<Acc>, RefRO<Mass>>().WithDisabled<ActiveFlag>())
                { CheckDisabled(f); Mark(ref Mask5, p.ValueRO.X); }
                foreach ((EnabledRefRO<ActiveFlag> f, RefRO<Pos> _, RefRO<Vel> _, RefRO<Acc> _, RefRO<Mass> _, Entity e) in SystemAPI.Query<EnabledRefRO<ActiveFlag>, RefRO<Pos>, RefRO<Vel>, RefRO<Acc>, RefRO<Mass>>().WithEntityAccess().WithDisabled<ActiveFlag>())
                { CheckDisabled(f); Mark(ref EntityMask5, state.EntityManager.GetComponentData<Pos>(e).X); }
                foreach ((EnabledRefRO<ActiveFlag> f, RefRO<Pos> p, RefRO<Vel> _, RefRO<Acc> _, RefRO<Mass> _, RefRO<Health> _) in SystemAPI.Query<EnabledRefRO<ActiveFlag>, RefRO<Pos>, RefRO<Vel>, RefRO<Acc>, RefRO<Mass>, RefRO<Health>>().WithDisabled<ActiveFlag>())
                { CheckDisabled(f); Mark(ref Mask6, p.ValueRO.X); }
                foreach ((EnabledRefRO<ActiveFlag> f, RefRO<Pos> _, RefRO<Vel> _, RefRO<Acc> _, RefRO<Mass> _, RefRO<Health> _, Entity e) in SystemAPI.Query<EnabledRefRO<ActiveFlag>, RefRO<Pos>, RefRO<Vel>, RefRO<Acc>, RefRO<Mass>, RefRO<Health>>().WithDisabled<ActiveFlag>().WithEntityAccess())
                { CheckDisabled(f); Mark(ref EntityMask6, state.EntityManager.GetComponentData<Pos>(e).X); }
                foreach ((EnabledRefRO<ActiveFlag> f, RefRO<Pos> p, RefRO<Vel> _, RefRO<Acc> _, RefRO<Mass> _, RefRO<Health> _, RefRO<Score> _) in SystemAPI.Query<EnabledRefRO<ActiveFlag>, RefRO<Pos>, RefRO<Vel>, RefRO<Acc>, RefRO<Mass>, RefRO<Health>, RefRO<Score>>().WithDisabled<ActiveFlag>())
                { CheckDisabled(f); Mark(ref Mask7, p.ValueRO.X); }
                foreach ((EnabledRefRO<ActiveFlag> f, RefRO<Pos> _, RefRO<Vel> _, RefRO<Acc> _, RefRO<Mass> _, RefRO<Health> _, RefRO<Score> _, Entity e) in SystemAPI.Query<EnabledRefRO<ActiveFlag>, RefRO<Pos>, RefRO<Vel>, RefRO<Acc>, RefRO<Mass>, RefRO<Health>, RefRO<Score>>().WithEntityAccess().WithDisabled<ActiveFlag>())
                { CheckDisabled(f); Mark(ref EntityMask7, state.EntityManager.GetComponentData<Pos>(e).X); }
                foreach ((RefRO<Pos> p,EnabledRefRO<ActiveFlag> flag) in SystemAPI.Query<RefRO<Pos>,EnabledRefRO<ActiveFlag>>())
                {
                    Assert.That(flag.ValueRO,Is.True);
                    Mark(ref DefaultMask,p.ValueRO.X);
                }
            }
        }

        [Test]
        public void AllSevenAritiesAndBothEntityAccessOrdersMatchSameDisabledRows()
        {
            using var world=new World("disabled-arities");
            var em=world.EntityManager;
            for(int i=0;i<4;i++)
            {
                Entity e=em.CreateEntity(ComponentType.ReadWrite<Pos>(),ComponentType.ReadWrite<Vel>(),ComponentType.ReadWrite<Acc>(),ComponentType.ReadWrite<Mass>(),ComponentType.ReadWrite<Health>(),ComponentType.ReadWrite<Score>(),ComponentType.ReadWrite<ActiveFlag>());
                em.SetComponentData(e,new Pos{X=i});
                em.SetComponentEnabled<ActiveFlag>(e,i==0);
            }
            em.CreateEntity(ComponentType.ReadWrite<Pos>(),ComponentType.ReadWrite<Vel>(),ComponentType.ReadWrite<Acc>(),ComponentType.ReadWrite<Mass>(),ComponentType.ReadWrite<Health>(),ComponentType.ReadWrite<Score>());
            var h=world.GetOrCreateSystem<AritySystem>(); h.Update(world.Unmanaged);
            ref var s=ref world.Unmanaged.GetUnsafeSystemRef<AritySystem>(h);
            Assert.That(s.Count1,Is.EqualTo(3));
            Assert.That(new[]{s.Mask2,s.Mask3,s.Mask4,s.Mask5,s.Mask6,s.Mask7},Is.EqualTo(new[]{14,14,14,14,14,14}));
            Assert.That(new[]{s.EntityMask1,s.EntityMask2,s.EntityMask3,s.EntityMask4,s.EntityMask5,s.EntityMask6,s.EntityMask7},Is.EqualTo(new[]{14,14,14,14,14,14,14}));
            Assert.That(s.DefaultMask,Is.EqualTo(1));
        }

        public struct QualifierOrderSystem : ISystem
        {
            public int Before,After,Unrelated,NonIterable,Two;
            public void OnUpdate(ref SystemState state)
            {
                foreach ((RefRO<Pos> p,EnabledRefRO<ActiveFlag> f) in SystemAPI.Query<RefRO<Pos>,EnabledRefRO<ActiveFlag>>().WithAll<ActiveFlag>().WithDisabled<ActiveFlag>())
                {CheckDisabled(f);Mark(ref Before,p.ValueRO.X);}
                foreach ((RefRO<Pos> p,EnabledRefRO<ActiveFlag> f) in SystemAPI.Query<RefRO<Pos>,EnabledRefRO<ActiveFlag>>().WithDisabled<ActiveFlag>().WithAll<ActiveFlag>())
                {CheckDisabled(f);Mark(ref After,p.ValueRO.X);}
                foreach (RefRO<Pos> p in SystemAPI.Query<RefRO<Pos>>().WithAll<ActiveFlag>().WithDisabled<ActiveFlag>())
                    Mark(ref Unrelated,p.ValueRO.X);
                foreach (RefRO<Pos> p in SystemAPI.Query<RefRO<Pos>>().WithDisabled<ActiveFlag>())
                    Mark(ref NonIterable,p.ValueRO.X);
                foreach ((RefRO<Pos> p,EnabledRefRO<ActiveFlag> f,EnabledRefRO<ActiveTag> t) in SystemAPI.Query<RefRO<Pos>,EnabledRefRO<ActiveFlag>,EnabledRefRO<ActiveTag>>().WithDisabled<ActiveFlag>().WithDisabled<ActiveTag>())
                {
                    CheckDisabled(f);Assert.That(t.IsValid,Is.True);Assert.That(t.ValueRO,Is.False);Mark(ref Two,p.ValueRO.X);
                }
            }
        }

        [Test]
        public void DisabledIterableOrderIsIndependentAndUnrelatedExplicitConjunctionRetained()
        {
            using var world=new World("disabled-order");
            var em=world.EntityManager;
            for(int i=0;i<4;i++)
            {
                Entity e=Actor(em,i,i==0);
                em.AddComponent<ActiveTag>(e);
                em.SetComponentEnabled<ActiveTag>(e,i<2);
            }
            var h=world.GetOrCreateSystem<QualifierOrderSystem>();h.Update(world.Unmanaged);
            ref var s=ref world.Unmanaged.GetUnsafeSystemRef<QualifierOrderSystem>(h);
            Assert.That(s.Before,Is.EqualTo(14));
            Assert.That(s.After,Is.EqualTo(14));
            Assert.That(s.Unrelated,Is.Zero);
            Assert.That(s.NonIterable,Is.EqualTo(14));
            Assert.That(s.Two,Is.EqualTo(12));
        }

        public struct StaticQualifierSystem : ISystem
        {
            public int Strict,Ignore,IgnoreEnabled;
            public void OnUpdate(ref SystemState state)
            {
                foreach((RefRO<Pos> p,EnabledRefRO<ActiveFlag> f) in SystemAPI.Query<RefRO<Pos>,EnabledRefRO<ActiveFlag>>().WithAll<MarkerA>().WithAny<MarkerB>().WithNone<LinkHolder>().WithAbsent<Tiny>().WithPresent<ActiveTag>().WithSharedComponentFilter(new TeamShared{TeamId=2}).WithDisabled<ActiveFlag>())
                { CheckDisabled(f);Mark(ref Strict,p.ValueRO.X); }
                foreach((RefRO<Pos> p,EnabledRefRO<ActiveFlag> f) in SystemAPI.Query<RefRO<Pos>,EnabledRefRO<ActiveFlag>>().WithDisabled<ActiveFlag>().WithAll<MarkerA>().WithAny<MarkerB>().WithNone<LinkHolder>().WithAbsent<Tiny>().WithPresent<ActiveTag>().WithSharedComponentFilter(new TeamShared{TeamId=2}).WithOptions(EntityQueryOptions.IgnoreComponentEnabledState))
                { Mark(ref Ignore,p.ValueRO.X);if(f.ValueRO) Mark(ref IgnoreEnabled,p.ValueRO.X); }
            }
        }

        [Test]
        public void DisabledOverridePreservesStaticQualifierListsAndOptions()
        {
            using var world=new World("disabled-static-qualifiers");
            var em=world.EntityManager;
            for(int i=0;i<9;i++)
            {
                var e=Actor(em,i,i==1);
                if(i!=2) em.AddComponent<MarkerA>(e);
                if(i!=3) em.AddComponent<MarkerB>(e);
                if(i==4) em.AddComponent<LinkHolder>(e);
                if(i==5) em.AddComponent<Tiny>(e);
                if(i!=6)
                {
                    em.AddComponent<ActiveTag>(e);
                    em.SetComponentEnabled<ActiveTag>(e,false);
                }
                em.AddSharedComponent(e,new TeamShared{TeamId=i==7?3:2});
                if(i==8) em.RemoveComponent<ActiveFlag>(e);
            }
            var h=world.GetOrCreateSystem<StaticQualifierSystem>();h.Update(world.Unmanaged);
            ref var s=ref world.Unmanaged.GetUnsafeSystemRef<StaticQualifierSystem>(h);
            Assert.That(s.Strict,Is.EqualTo(1));
            Assert.That(s.Ignore,Is.EqualTo(3));
            Assert.That(s.IgnoreEnabled,Is.EqualTo(2));
        }
    }
}
