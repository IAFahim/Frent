using System;
using NUnit.Framework;
using Unity.Entities;

namespace Movement.Tests;

public struct Counter : IComponentData, IEnableableComponent
{
    public int Value;
    public Entity Self;
}

public partial struct Count : IJobEntity
{
    public int Step;

    void Execute(Entity entity, ref Counter counter, [EntityIndexInQuery] int index)
    {
        counter.Self = entity;
        counter.Value += Step + index;
    }
}

public partial struct CountSystem : ISystem
{
    private int _step;

    public void OnCreate(ref SystemState state) => state.RequireForUpdate<Counter>();

    public void OnUpdate(ref SystemState state)
        => state.Dependency = new Count { Step = ++_step }.ScheduleParallel(state.Dependency);
}

public partial struct IncrementSystem : ISystem
{
    public void OnUpdate(ref SystemState state)
    {
        foreach (var counter in SystemAPI.Query<RefRW<Counter>>())
            counter.ValueRW.Value++;
    }
}

public partial struct InvalidChange : ISystem
{
    public void OnUpdate(ref SystemState state)
    {
        foreach (var counter in SystemAPI.Query<RefRO<Counter>>())
            state.EntityManager.CreateEntity();
    }
}

public class HostTests
{
    [Test]
    public void RequiredSystemPersistsAndBothPathsRespectEnabledRows()
    {
        using var world = new World("Ticks");
        world.AddSystem<CountSystem>();
        world.AddSystem<IncrementSystem>();
        world.Update(1);
        var em = world.EntityManager;
        var first = em.CreateEntity();
        em.AddComponent<Counter>(first);
        var second = em.Instantiate(first);
        var third = em.Instantiate(first);
        em.SetComponentEnabled<Counter>(second, false);
        world.Update(1);
        world.Update(1);
        Assert.That(em.GetComponentData<Counter>(first).Value, Is.EqualTo(5));
        Assert.That(em.GetComponentData<Counter>(second).Value, Is.Zero);
        Assert.That(em.GetComponentData<Counter>(third).Value, Is.EqualTo(7));
        Assert.That(em.GetComponentData<Counter>(third).Self, Is.EqualTo(third));
    }

    [Test]
    public void QueryFailureReleasesTheWorldAndRestoresSystemScope()
    {
        using var world = new World("Lifetime");
        var em = world.EntityManager;
        var entity = em.CreateEntity();
        em.AddComponent<Counter>(entity);
        world.AddSystem<InvalidChange>();
        Assert.Throws<InvalidOperationException>(() => world.Update(0));
        Assert.Throws<InvalidOperationException>(() => _ = SystemAPI.Time);
        em.DestroyEntity(entity);
        world.Update(0);
        world.Dispose();
        Assert.Throws<ObjectDisposedException>(() => em.Exists(entity));
    }
}

public partial struct WaitForSignal : IJobEntity
{
    internal static readonly System.Threading.ManualResetEventSlim Signal = new();

    void Execute(ref Counter counter)
    {
        if (!Signal.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException();
        counter.Value = 4;
    }
}

public partial struct Double : IJobEntity
{
    void Execute(ref Counter counter) => counter.Value *= 2;
}

[UpdateBefore(typeof(IncrementSystem))]
public partial struct ChainSystem : ISystem
{
    public void OnUpdate(ref SystemState state)
    {
        WaitForSignal.Signal.Reset();
        try
        {
            var first = new WaitForSignal().Schedule(state.Dependency);
            state.Dependency = new Double().ScheduleParallel(first);
            Assert.That(state.Dependency.IsCompleted, Is.False);
        }
        finally { WaitForSignal.Signal.Set(); }
    }
}

public partial struct ChangedSystem : ISystem
{
    public void OnUpdate(ref SystemState state)
    {
        foreach (var (speed, counter, samples, entity) in
                 SystemAPI.Query<RefRO<Velocity>, RefRW<Counter>, DynamicBuffer<Sample>>()
                     .WithChangeFilter<Velocity>().WithEntityAccess())
        {
            counter.ValueRW.Self = entity;
            counter.ValueRW.Value += 1 + (int)speed.ValueRO.Value.x;
            samples.Add(new Sample { Value = counter.ValueRO.Value });
        }
    }
}

public partial struct FailOnce : IJobEntity
{
    public EntityCommandBuffer.ParallelWriter Commands;
    void Execute(Entity entity, ref Counter counter)
    {
        if (counter.Value++ == 0)
        {
            Commands.DestroyEntity(0, entity);
            throw new InvalidOperationException("worker failed");
        }
    }
}

public partial struct RecoverySystem : ISystem
{
    public void OnUpdate(ref SystemState state)
    {
        var end = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>();
        var commands = end.CreateCommandBuffer(state.WorldUnmanaged);
        new FailOnce { Commands = commands.AsParallelWriter() }.ScheduleParallel();
    }
}

public class SchedulingTests
{
    [Test]
    public void OrdersSystemsAndJoinsJobDependenciesBeforeInlineAccess()
    {
        using var world = new World("Chain");
        world.AddSystem<IncrementSystem>();
        world.AddSystem<ChainSystem>();
        var em = world.EntityManager;
        var entity = em.CreateEntity(typeof(Counter));
        world.Update(1);
        Assert.That(em.GetComponentData<Counter>(entity).Value, Is.EqualTo(9));
    }

    [Test]
    public void ChangeFilterUsesThePreviousSuccessfulSystemVersion()
    {
        using var world = new World("Changes");
        world.AddSystem<ChangedSystem>();
        var em = world.EntityManager;
        var entity = em.CreateEntity(typeof(Counter), typeof(Velocity), typeof(Sample));
        world.Update(1);
        world.Update(1);
        em.SetComponentData(entity, new Velocity { Value = new Unity.Mathematics.float3(2, 0, 0) });
        world.Update(1);
        var counter = em.GetComponentData<Counter>(entity);
        Assert.That(counter.Value, Is.EqualTo(4));
        Assert.That(counter.Self, Is.EqualTo(entity));
        var samples = em.GetBuffer<Sample>(entity);
        Assert.That(samples.Length, Is.EqualTo(2));
        em.AddComponent<Frozen>(entity);
        Assert.That(samples.IsCreated, Is.False);
    }

    [Test]
    public void WorkerFailureDiscardsCommandsBeforeReusingTheWorld()
    {
        using var world = new World("Recovery");
        world.AddSystem<RecoverySystem>();
        var em = world.EntityManager;
        var entity = em.CreateEntity(typeof(Counter));
        var error = Assert.Throws<AggregateException>(() => world.Update(1));
        Assert.That(error.Flatten().InnerExceptions[0].Message, Is.EqualTo("worker failed"));
        world.Update(1);
        Assert.That(em.GetComponentData<Counter>(entity).Value, Is.EqualTo(2));
    }
}
