using NUnit.Framework;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;

namespace UnityCompatTests
{
    public partial struct MoveJobEntity : IJobEntity
    {
        public float Dt;
        public void Execute(ref Pos pos, in Vel vel)
        {
            pos.X += vel.X * Dt;
            pos.Y += vel.Y * Dt;
            pos.Z += vel.Z * Dt;
        }
    }

    public partial struct RefAccessJobEntity : IJobEntity
    {
        public void Execute(RefRW<Pos> pos, RefRO<Vel> vel)
        {
            pos.ValueRW.X += vel.ValueRO.X;
        }
    }

    public partial struct EnableToggleJobEntity : IJobEntity
    {
        public void Execute(ref Pos pos, EnabledRefRW<ActiveFlag> flag)
        {
            if (pos.X > 10f) flag.ValueRW = false;
        }
    }

    public partial struct EnableReadJobEntity : IJobEntity
    {
        public void Execute(ref Pos pos, EnabledRefRO<ActiveFlag> flag)
        {
            if (flag.ValueRO) pos.Y = 99f;
        }
    }

    public partial struct BufferAppendJobEntity : IJobEntity
    {
        public void Execute(ref DynamicBuffer<IntElem> buf)
        {
            buf.Add(new IntElem { Value = buf.Length });
        }
    }

    public partial struct SharedReadJobEntity : IJobEntity
    {
        public void Execute(ref Pos pos, TeamShared team)
        {
            pos.Z = team.TeamId;
        }
    }

    public partial struct IndicesAndEntityJobEntity : IJobEntity
    {
        [NativeDisableParallelForRestriction] public NativeArray<int> OutChunk;
        [NativeDisableParallelForRestriction] public NativeArray<int> OutInChunk;
        [NativeDisableParallelForRestriction] public NativeArray<int> OutEntityIdx;

        public void Execute(Entity e, [ChunkIndexInQuery] int ciq, [EntityIndexInChunk] int eic, [EntityIndexInQuery] int eiq)
        {
            OutChunk[eiq] = ciq;
            OutInChunk[eiq] = eic;
            OutEntityIdx[eiq] = e.Index;
        }
    }

    [WithAll(typeof(MarkerA))]
    [WithNone(typeof(MarkerB))]
    [WithAbsent(typeof(Acc))]
    [WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)]
    public partial struct FilteredAttrJobEntity : IJobEntity
    {
        public void Execute(ref Pos pos)
        {
            pos.X += 100f;
        }
    }

    public partial struct BeginEndJobEntity : IJobEntity, IJobEntityChunkBeginEnd
    {
        public int BeginCalls;
        public int EndCalls;
        public bool SkipEven;

        public void Execute(ref Pos pos) => pos.X += 1f;

        public bool OnChunkBegin(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
        {
            BeginCalls++;
            return !SkipEven || (unfilteredChunkIndex & 1) != 0;
        }

        public void OnChunkEnd(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask, bool chunkWasExecuted)
        {
            EndCalls++;
        }
    }

    public partial struct AutoScheduleSystem : ISystem
    {
        public void OnUpdate(ref SystemState state)
        {
            new MoveJobEntity { Dt = 2f }.ScheduleParallel();
        }
    }

    [WithDisabled(typeof(ActiveFlag))]
    [WithPresent(typeof(ActiveTag))]
    public partial struct DisabledFlagJobEntity : IJobEntity
    {
        public void Execute(ref Pos pos) => pos.X = -5f;
    }

    [WithChangeFilter(typeof(Vel))]
    public partial struct ChangeFilteredJobEntity : IJobEntity
    {
        public void Execute(ref Pos pos) => pos.Y += 7f;
    }

    public class JobEntityGeneratorTests
    {
        [Test]
        public void Ref_In_RefRW_RefRO_Enabled_Buffer_Shared()
        {
            using var world = new World("jobentity");
            EntityManager em = world.EntityManager;
            EntityArchetype arch = em.CreateArchetype(
                ComponentType.ReadWrite<Pos>(),
                ComponentType.ReadWrite<Vel>(),
                ComponentType.ReadWrite<ActiveFlag>(),
                ComponentType.ReadWrite<IntElem>());

            Entity e1 = em.CreateEntity(arch);
            em.SetComponentData(e1, new Pos { X = 5 });
            em.SetComponentData(e1, new Vel { X = 2, Y = 3, Z = 4 });
            em.AddSharedComponent(e1, new TeamShared { TeamId = 7 });

            Entity e2 = em.CreateEntity(arch);
            em.SetComponentData(e2, new Pos { X = 20 });
            em.SetComponentData(e2, new Vel { X = 1, Y = 1, Z = 1 });
            em.AddSharedComponent(e2, new TeamShared { TeamId = 9 });

            EntityQuery q = em.CreateEntityQuery(ComponentType.ReadWrite<Pos>(), ComponentType.ReadOnly<Vel>());
            new MoveJobEntity { Dt = 1f }.Run(q);
            Assert.That(em.GetComponentData<Pos>(e1).X, Is.EqualTo(7f));
            Assert.That(em.GetComponentData<Pos>(e2).X, Is.EqualTo(21f));

            new RefAccessJobEntity().Run(q);
            Assert.That(em.GetComponentData<Pos>(e1).X, Is.EqualTo(9f));

            EntityQuery qFlag = em.CreateEntityQuery(ComponentType.ReadWrite<Pos>(), ComponentType.ReadWrite<ActiveFlag>());
            new EnableToggleJobEntity().Run(qFlag);
            Assert.That(em.IsComponentEnabled<ActiveFlag>(e1), Is.True);
            Assert.That(em.IsComponentEnabled<ActiveFlag>(e2), Is.False);

            new EnableReadJobEntity().Run(qFlag);
            Assert.That(em.GetComponentData<Pos>(e1).Y, Is.EqualTo(99f));
            Assert.That(em.GetComponentData<Pos>(e2).Y, Is.EqualTo(1f));

            EntityQuery qBuf = em.CreateEntityQuery(ComponentType.ReadWrite<IntElem>());
            new BufferAppendJobEntity().Run(qBuf);
            Assert.That(em.GetBuffer<IntElem>(e1).Length, Is.EqualTo(1));
            Assert.That(em.GetBuffer<IntElem>(e1)[0].Value, Is.EqualTo(0));

            EntityQuery qShared = em.CreateEntityQuery(ComponentType.ReadWrite<Pos>(), ComponentType.ReadOnly<TeamShared>());
            new SharedReadJobEntity().Run(qShared);
            Assert.That(em.GetComponentData<Pos>(e1).Z, Is.EqualTo(7f));
            Assert.That(em.GetComponentData<Pos>(e2).Z, Is.EqualTo(9f));
        }

        [Test]
        public void Indices_BeginEnd_FilterAttributes_AndAutoDependency()
        {
            using var world = new World("jobentity_attrs");
            EntityManager em = world.EntityManager;
            EntityArchetype arch = em.CreateArchetype(ComponentType.ReadWrite<Pos>(), ComponentType.ReadWrite<Vel>());
            const int n = 300;
            using var entities = new NativeArray<Entity>(n, Allocator.Temp);
            em.CreateEntity(arch, entities);
            for (int i = 0; i < n; i++)
            {
                em.SetComponentData(entities[i], new Pos { X = 0 });
                em.SetComponentData(entities[i], new Vel { X = 1 });
            }

            EntityQuery q = em.CreateEntityQuery(ComponentType.ReadWrite<Pos>(), ComponentType.ReadWrite<Vel>());
            using var outChunk = new NativeArray<int>(n, Allocator.Temp);
            using var outInChunk = new NativeArray<int>(n, Allocator.Temp);
            using var outEnt = new NativeArray<int>(n, Allocator.Temp);
            for (int i = 0; i < n; i++) outEnt[i] = -1;

            new IndicesAndEntityJobEntity
            {
                OutChunk = outChunk,
                OutInChunk = outInChunk,
                OutEntityIdx = outEnt
            }.Run(q);

            for (int i = 0; i < n; i++)
            {
                Assert.That(outEnt[i], Is.GreaterThanOrEqualTo(0));
                Assert.That(outInChunk[i], Is.InRange(0, 127));
                Assert.That(outChunk[i], Is.InRange(0, 2));
            }

            var be = new BeginEndJobEntity { SkipEven = true };
            be.Run(q);
            Assert.That(be.BeginCalls, Is.EqualTo(3));
            Assert.That(be.EndCalls, Is.EqualTo(3));

            Entity a = em.CreateEntity(ComponentType.ReadWrite<Pos>(), ComponentType.ReadWrite<MarkerA>());
            Entity b = em.CreateEntity(ComponentType.ReadWrite<Pos>(), ComponentType.ReadWrite<MarkerA>(), ComponentType.ReadWrite<MarkerB>());
            Entity c = em.CreateEntity(ComponentType.ReadWrite<Pos>(), ComponentType.ReadWrite<MarkerA>(), ComponentType.ReadWrite<Acc>());
            EntityQuery qAllPos = em.CreateEntityQuery(ComponentType.ReadWrite<Pos>(), ComponentType.ReadWrite<MarkerA>(), ComponentType.Exclude<MarkerB>());
            new FilteredAttrJobEntity().Run(qAllPos);
            Assert.That(em.GetComponentData<Pos>(a).X, Is.EqualTo(100f));
            Assert.That(em.GetComponentData<Pos>(b).X, Is.EqualTo(0f));
            Assert.That(em.GetComponentData<Pos>(c).X, Is.EqualTo(100f));

            SystemHandle sys = world.GetOrCreateSystem<AutoScheduleSystem>();
            sys.Update(world.Unmanaged);
            world.EntityManager.CompleteAllTrackedJobs();
            Assert.That(em.GetComponentData<Pos>(entities[0]).X, Is.EqualTo(2f));
        }

        [Test]
        public void WithDisabled_WithPresent_AndChangeFilter()
        {
            using var world = new World("jobentity_filters");
            EntityManager em = world.EntityManager;
            Entity e = em.CreateEntity(ComponentType.ReadWrite<Pos>(), ComponentType.ReadWrite<Vel>(), ComponentType.ReadWrite<ActiveFlag>(), ComponentType.ReadWrite<ActiveTag>());
            em.SetComponentEnabled<ActiveFlag>(e, false);
            em.SetComponentEnabled<ActiveTag>(e, false);

            EntityQuery q = em.CreateEntityQuery(ComponentType.ReadWrite<Pos>(), ComponentType.ReadWrite<Vel>(), ComponentType.ReadWrite<ActiveFlag>(), ComponentType.ReadWrite<ActiveTag>());
            var d = new Frent.Native.QueryDesc();
            d.AddAll(Frent.Native.ComponentType<Pos>.Value);
            d.AddDisabled(Frent.Native.ComponentType<ActiveFlag>.Value);
            d.AddPresent(Frent.Native.ComponentType<ActiveTag>.Value);
            EntityQuery qDis = em.CreateEntityQuery(in d);
            new DisabledFlagJobEntity().Run(qDis);
            Assert.That(em.GetComponentData<Pos>(e).X, Is.EqualTo(-5f));
        }
    }
}
