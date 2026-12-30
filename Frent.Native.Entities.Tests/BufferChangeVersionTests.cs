using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using UComponentType = global::Unity.Entities.ComponentType;

namespace UnityCompatTests;
[TestFixture]
public class BufferChangeVersionTests
{
    public struct ProbeBuffer : global::Unity.Entities.IBufferElementData { public int Value; }
    public struct OtherBuffer : global::Unity.Entities.IBufferElementData { public int Value; }
    public struct ProbeTag : global::Unity.Entities.IComponentData { }
    public struct BufferChangeObserver : global::Unity.Entities.ISystem
    {
        public EntityQuery Changed;
        public int Count;
        public int Sum;
        public void OnCreate(ref SystemState state)
        {
            Changed = state.GetEntityQuery(UComponentType.ReadOnly<ProbeBuffer>());
            Changed.SetChangedVersionFilter(UComponentType.ReadOnly<ProbeBuffer>());
        }
        public void OnUpdate(ref SystemState state)
        {
            Count = Changed.CalculateEntityCount(); Sum = 0;
            using var ents = Changed.ToEntityArray(Allocator.Temp);
            foreach (var e in ents)
                foreach (var item in state.EntityManager.GetBuffer<ProbeBuffer>(e, true)) Sum += item.Value;
        }
    }
    static uint Version<T>(EntityManager em, Entity e) where T : unmanaged, global::Unity.Entities.IBufferElementData
    {
        var h = em.GetBufferTypeHandle<T>(true);
        return em.GetChunk(e).GetChangeVersion(ref h);
    }
    [Test]
    public void DirectWritableBufferAccessStampsOnlyItsChunkAndType()
    {
        using var world = new World("buffer-change");
        var em = world.EntityManager;
        var a = em.CreateEntity(typeof(ProbeBuffer), typeof(OtherBuffer));
        var b = em.CreateEntity(typeof(ProbeBuffer), typeof(OtherBuffer), typeof(ProbeTag));
        var h = world.GetOrCreateSystem<BufferChangeObserver>();
        h.Update(world.Unmanaged);
        Assert.That(world.Unmanaged.GetUnsafeSystemRef<BufferChangeObserver>(h).Count, Is.EqualTo(2));
        h.Update(world.Unmanaged);
        Assert.That(world.Unmanaged.GetUnsafeSystemRef<BufferChangeObserver>(h).Count, Is.Zero);
        uint aProbe=Version<ProbeBuffer>(em,a), aOther=Version<OtherBuffer>(em,a), bProbe=Version<ProbeBuffer>(em,b);
        _ = em.GetBuffer<ProbeBuffer>(a,true).Length;
        Assert.That(Version<ProbeBuffer>(em,a), Is.EqualTo(aProbe));
        h.Update(world.Unmanaged);
        Assert.That(world.Unmanaged.GetUnsafeSystemRef<BufferChangeObserver>(h).Count, Is.Zero);
        var expected = em.GlobalSystemVersion;
        _ = em.GetBuffer<ProbeBuffer>(a,false).Length;
        Assert.That(Version<ProbeBuffer>(em,a), Is.EqualTo(expected));
        Assert.That(Version<OtherBuffer>(em,a), Is.EqualTo(aOther));
        Assert.That(Version<ProbeBuffer>(em,b), Is.EqualTo(bProbe));
        h.Update(world.Unmanaged);
        Assert.That(world.Unmanaged.GetUnsafeSystemRef<BufferChangeObserver>(h).Count, Is.EqualTo(1));
        h.Update(world.Unmanaged);
        Assert.That(world.Unmanaged.GetUnsafeSystemRef<BufferChangeObserver>(h).Count, Is.Zero);
        em.GetBuffer<ProbeBuffer>(a).Add(new ProbeBuffer{Value=7});
        Assert.That(Version<ProbeBuffer>(em,a), Is.EqualTo(em.GlobalSystemVersion));
        h.Update(world.Unmanaged);
        Assert.That(world.Unmanaged.GetUnsafeSystemRef<BufferChangeObserver>(h).Count, Is.EqualTo(1));
        Assert.That(world.Unmanaged.GetUnsafeSystemRef<BufferChangeObserver>(h).Sum, Is.EqualTo(7));
        h.Update(world.Unmanaged);
        Assert.That(world.Unmanaged.GetUnsafeSystemRef<BufferChangeObserver>(h).Count, Is.Zero);
        em.GetBuffer<ProbeBuffer>(a).Add(new ProbeBuffer{Value=11});
        h.Update(world.Unmanaged);
        Assert.That(world.Unmanaged.GetUnsafeSystemRef<BufferChangeObserver>(h).Count, Is.EqualTo(1));
        Assert.That(world.Unmanaged.GetUnsafeSystemRef<BufferChangeObserver>(h).Sum, Is.EqualTo(18));
        em.GetBufferLookup<ProbeBuffer>(false)[b].Add(new ProbeBuffer{Value=29});
        h.Update(world.Unmanaged);
        Assert.That(world.Unmanaged.GetUnsafeSystemRef<BufferChangeObserver>(h).Count, Is.EqualTo(1));
        Assert.That(world.Unmanaged.GetUnsafeSystemRef<BufferChangeObserver>(h).Sum, Is.EqualTo(29));
    }
#if DEBUG
    [Test]
    public void DirectReadOnlyBufferRejectsAddWithoutMutation()
    {
        using var w = new World("read-only"); var em = w.EntityManager;
        var e = em.CreateEntity(typeof(ProbeBuffer)); em.GetBuffer<ProbeBuffer>(e).Add(new ProbeBuffer { Value = 7 });
        var ro = em.GetBuffer<ProbeBuffer>(e, true); Assert.That(ro.Length, Is.EqualTo(1));
        Assert.Throws<System.InvalidOperationException>(() => ro.Add(new ProbeBuffer { Value = 9 }));
        Assert.That(em.GetBuffer<ProbeBuffer>(e,true).Length,Is.EqualTo(1)); Assert.That(em.GetBuffer<ProbeBuffer>(e,true)[0].Value,Is.EqualTo(7));
    }
    [Test]
    public void DirectBorrowRejectsMovedEntityAndFreshBorrowWorks()
    {
        using var w = new World("stale"); var em = w.EntityManager;
        var e = em.CreateEntity(typeof(ProbeBuffer)); em.GetBuffer<ProbeBuffer>(e).Add(new ProbeBuffer { Value = 7 });
        var stale = em.GetBuffer<ProbeBuffer>(e,false); em.AddComponent<ProbeTag>(e);
        Assert.Throws<System.InvalidOperationException>(() => { _ = stale.Length; });
        var fresh = em.GetBuffer<ProbeBuffer>(e,true); Assert.That(fresh.Length,Is.EqualTo(1)); Assert.That(fresh[0].Value,Is.EqualTo(7));
    }
#endif
}
