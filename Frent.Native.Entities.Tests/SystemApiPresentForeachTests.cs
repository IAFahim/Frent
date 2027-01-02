using System;
using NUnit.Framework;
using Unity.Entities;

namespace UnityCompatTests
{
    public sealed class SystemApiPresentForeachTests
    {
        static void Need(bool ok,string text) {Assert.That(ok,Is.True,text);}
        static void Mark(ref int mask,int i)
        {
            Need(i>=0&&i<4,"absent or wrong actor visited");
            int bit=1<<i;Need((mask&bit)==0,"duplicate actor");mask|=bit;
        }
        static int Id(RefRO<Pos> p,EnabledRefRO<ActiveFlag> f)
        {
            Need(f.IsValid,"invalid enabled ref");
            int i=(int)p.ValueRO.X;
            Need(f.ValueRO==(i==0),"incorrect enabled state");
            return i;
        }
        static uint Version<T>(EntityManager em,Entity e) where T:unmanaged
        {
            var h=em.GetComponentTypeHandle<T>(true);
            return em.GetChunk(e).GetChangeVersion(ref h);
        }
        public struct Bump : ISystem {public void OnUpdate(ref SystemState state) {}}
        public struct Read : ISystem
        {
            public int Direct,EntityAccess,Payload,Before,After,OtherEnabled,Default,NonIterable,NonIterableBefore,NonIterableAfter,MixedNonIterable,GlobalIgnore,Disabled,PresentAndDisabled;
            public void OnUpdate(ref SystemState state)
            {
                foreach(var (p,f) in SystemAPI.Query<RefRO<Pos>,EnabledRefRO<ActiveFlag>>().WithPresent<ActiveFlag>())
                    Mark(ref Direct,Id(p,f));
                foreach(var (p,f,e) in SystemAPI.Query<RefRO<Pos>,EnabledRefRO<ActiveFlag>>().WithEntityAccess().WithPresent<ActiveFlag>())
                {
                    int i=Id(p,f);
                    Need(state.EntityManager.GetComponentData<ActiveFlag>(e).Weight==10+i,"wrong entity/payload");
                    Mark(ref EntityAccess,i);
                }
                foreach(var p in SystemAPI.Query<RefRO<ActiveFlag>>().WithPresent<ActiveFlag>())
                {
                    Need(p.IsValid,"invalid payload RO");
                    Mark(ref Payload,p.ValueRO.Weight-10);
                }
                foreach(var (p,f) in SystemAPI.Query<RefRO<Pos>,EnabledRefRO<ActiveFlag>>().WithAll<ActiveFlag>().WithPresent<ActiveFlag>())
                    Mark(ref Before,Id(p,f));
                foreach(var (p,f) in SystemAPI.Query<RefRO<Pos>,EnabledRefRO<ActiveFlag>>().WithPresent<ActiveFlag>().WithAll<ActiveFlag>())
                    Mark(ref After,Id(p,f));
                foreach(var (p,f,g) in SystemAPI.Query<RefRO<Pos>,EnabledRefRO<ActiveFlag>,EnabledRefRO<ActiveTag>>().WithPresent<ActiveFlag>())
                {
                    Need(g.IsValid&&g.ValueRO,"unrelated enabled requirement dropped");
                    Mark(ref OtherEnabled,Id(p,f));
                }
                foreach(var (p,f) in SystemAPI.Query<RefRO<Pos>,EnabledRefRO<ActiveFlag>>())
                    Mark(ref Default,Id(p,f));
                foreach(var p in SystemAPI.Query<RefRO<Pos>>().WithPresent<ActiveFlag>())
                    Mark(ref NonIterable,(int)p.ValueRO.X);
                foreach(var p in SystemAPI.Query<RefRO<Pos>>().WithAll<ActiveFlag>().WithPresent<ActiveFlag>())
                    Mark(ref NonIterableBefore,(int)p.ValueRO.X);
                foreach(var p in SystemAPI.Query<RefRO<Pos>>().WithPresent<ActiveFlag>().WithAll<ActiveFlag>())
                    Mark(ref NonIterableAfter,(int)p.ValueRO.X);
                foreach(var p in SystemAPI.Query<RefRO<Pos>>().WithPresent<ActiveFlag>().WithAll<ActiveTag>())
                    Mark(ref MixedNonIterable,(int)p.ValueRO.X);
                foreach(var (p,f,g) in SystemAPI.Query<RefRO<Pos>,EnabledRefRO<ActiveFlag>,EnabledRefRO<ActiveTag>>().WithOptions(EntityQueryOptions.IgnoreComponentEnabledState))
                {
                    int i=Id(p,f);
                    Need(g.IsValid&&g.ValueRO==(i==0||i==2),"wrong actual unrelated flag state");
                    Mark(ref GlobalIgnore,i);
                }
                foreach(var (p,f) in SystemAPI.Query<RefRO<Pos>,EnabledRefRO<ActiveFlag>>().WithDisabled<ActiveFlag>())
                    Mark(ref Disabled,Id(p,f));
                foreach(var (p,f) in SystemAPI.Query<RefRO<Pos>,EnabledRefRO<ActiveFlag>>().WithPresent<ActiveFlag>().WithDisabled<ActiveFlag>())
                    Mark(ref PresentAndDisabled,Id(p,f));
            }
        }
        public struct Write : ISystem
        {
            public int Mask;
            public void OnUpdate(ref SystemState state)
            {
                foreach(var (p,e) in SystemAPI.Query<RefRW<ActiveFlag>>().WithPresent<ActiveFlag>().WithEntityAccess())
                {
                    Need(p.IsValid,"invalid RW ref");
                    int i=p.ValueRO.Weight-10;
                    Need(state.EntityManager.GetComponentData<Pos>(e).X==i,"wrong RW identity");
                    Mark(ref Mask,i);p.ValueRW.Weight+=100;
                }
            }
        }
        static Entity[] Actors(EntityManager em)
        {
            var a=new Entity[5];
            for(int i=0;i<4;i++)
            {
                a[i]=em.CreateEntity(ComponentType.ReadWrite<Pos>(),ComponentType.ReadWrite<ActiveFlag>(),ComponentType.ReadWrite<ActiveTag>());
                em.SetComponentData(a[i],new Pos{X=i});
                em.SetComponentData(a[i],new ActiveFlag{Weight=10+i});
                em.SetComponentEnabled<ActiveFlag>(a[i],i==0);
                em.SetComponentEnabled<ActiveTag>(a[i],i==0||i==2);
            }
            a[4]=em.CreateEntity(ComponentType.ReadWrite<Pos>(),ComponentType.ReadWrite<ActiveTag>());
            em.SetComponentData(a[4],new Pos{X=4});
            return a;
        }
        [Test]
        public void TypedPresentOverridesOnlyItsMatchingIterableAndReadsBothStates()
        {
            using var world=new World("present-read");
            var em=world.EntityManager;var a=Actors(em);
            world.GetOrCreateSystem<Bump>().Update(world.Unmanaged);
            uint flag=Version<ActiveFlag>(em,a[0]),tag=Version<ActiveTag>(em,a[0]),pos=Version<Pos>(em,a[0]);
            var h=world.GetOrCreateSystem<Read>();h.Update(world.Unmanaged);
            var s=world.Unmanaged.GetUnsafeSystemRef<Read>(h);
            Assert.Multiple(() =>
            {
                Assert.That(s.Direct,Is.EqualTo(15),"typed present");
                Assert.That(s.EntityAccess,Is.EqualTo(15),"entity access");
                Assert.That(s.Payload,Is.EqualTo(15),"payload");
                Assert.That(s.Before,Is.EqualTo(15),"matching All before Present");
                Assert.That(s.After,Is.EqualTo(15),"matching All after Present");
                Assert.That(s.OtherEnabled,Is.EqualTo(5),"unrelated enabled filter retained");
                Assert.That(s.Default,Is.EqualTo(1));
                Assert.That(s.NonIterable,Is.EqualTo(15));
                Assert.That(s.NonIterableBefore,Is.EqualTo(1));
                Assert.That(s.NonIterableAfter,Is.EqualTo(1));
                Assert.That(s.MixedNonIterable,Is.EqualTo(5));
                Assert.That(s.GlobalIgnore,Is.EqualTo(15));
                Assert.That(s.Disabled,Is.EqualTo(14));
                Assert.That(s.PresentAndDisabled,Is.EqualTo(14));
                Assert.That(Version<ActiveFlag>(em,a[0]),Is.EqualTo(flag));
                Assert.That(Version<ActiveTag>(em,a[0]),Is.EqualTo(tag));
                Assert.That(Version<Pos>(em,a[0]),Is.EqualTo(pos));
                for(int i=0;i<4;i++)
                {
                    Assert.That(em.GetComponentData<ActiveFlag>(a[i]).Weight,Is.EqualTo(10+i));
                    Assert.That(em.IsComponentEnabled<ActiveFlag>(a[i]),Is.EqualTo(i==0));
                    Assert.That(em.IsComponentEnabled<ActiveTag>(a[i]),Is.EqualTo(i==0||i==2));
                }
                Assert.That(em.HasComponent<ActiveFlag>(a[4]),Is.False);
            });
        }
        [Test]
        public void TypedPresentWritablePayloadUpdatesBothStatesWithoutToggling()
        {
            using var world=new World("present-write");
            var em=world.EntityManager;var a=Actors(em);
            world.GetOrCreateSystem<Bump>().Update(world.Unmanaged);
            uint pos=Version<Pos>(em,a[0]),tag=Version<ActiveTag>(em,a[0]),before=Version<ActiveFlag>(em,a[0]),expected=em.GlobalSystemVersion;
            Assert.That(before,Is.Not.EqualTo(expected));
            var h=world.GetOrCreateSystem<Write>();h.Update(world.Unmanaged);
            var s=world.Unmanaged.GetUnsafeSystemRef<Write>(h);
            Assert.Multiple(() =>
            {
                Assert.That(s.Mask,Is.EqualTo(15));
                for(int i=0;i<4;i++)
                {
                    Assert.That(em.GetComponentData<ActiveFlag>(a[i]).Weight,Is.EqualTo(110+i),"payload "+i);
                    Assert.That(em.IsComponentEnabled<ActiveFlag>(a[i]),Is.EqualTo(i==0));
                    Assert.That(em.IsComponentEnabled<ActiveTag>(a[i]),Is.EqualTo(i==0||i==2));
                }
                Assert.That(Version<ActiveFlag>(em,a[0]),Is.EqualTo(expected));
                Assert.That(Version<Pos>(em,a[0]),Is.EqualTo(pos));
                Assert.That(Version<ActiveTag>(em,a[0]),Is.EqualTo(tag));
                Assert.That(em.HasComponent<ActiveFlag>(a[4]),Is.False);
            });
        }
        public struct WarmRead : ISystem
        {
            public int Mask,Count;
            public void OnUpdate(ref SystemState state)
            {
                Mask=Count=0;
                foreach(var p in SystemAPI.Query<RefRO<ActiveFlag>>().WithPresent<ActiveFlag>())
                {
                    Mask|=1<<(p.ValueRO.Weight-10);Count++;
                }
            }
        }
        [Test]
        public void WarmTypedPresentHasBothStatesAndNoCallerAllocation()
        {
            using var world=new World("warm-present");
            Actors(world.EntityManager);
            var h=world.GetOrCreateSystem<WarmRead>();
            for(int i=0;i<8;i++)h.Update(world.Unmanaged);
            long before=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<128;i++)h.Update(world.Unmanaged);
            long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
            var s=world.Unmanaged.GetUnsafeSystemRef<WarmRead>(h);
            Assert.Multiple(() =>
            {
                Assert.That(bytes,Is.Zero);
                Assert.That(s.Mask,Is.EqualTo(15));
                Assert.That(s.Count,Is.EqualTo(4));
            });
        }
    }
}
