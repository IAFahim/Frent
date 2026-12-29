# The Unity Way: One Source on Unity 7 and .NET 10

<!-- on-this-page -->
**On this page:**

- [How one source works](#how-one-source-works)
- [Project layout (UPM + .NET 10)](#project-layout-upm--net-10)
- [Components](#components)
- [Jobs (IJobEntity and IJobChunk)](#jobs-ijobentity-and-ijobchunk)
- [Systems and SystemAPI.Query](#systems-and-systemapiquery)
- [Command buffers and lookups](#command-buffers-and-lookups)
- [Transforms and blob assets](#transforms-and-blob-assets)
- [Running standalone in .NET 10](#running-standalone-in-net-10)
- [Supported Unity 7 API surface and intentional omissions](#supported-unity-7-api-surface-and-intentional-omissions)
- [Head-to-head performance (Unity 7 Burst 2.0.0 vs .NET 10)](#head-to-head-performance-unity-7-burst-200-vs-net-10)
<!-- /on-this-page -->

You can write modern unmanaged Unity 7 ECS code once inside a UPM package and compile the exact same `.cs` files in two places with zero glue code:

- **Inside Unity `7000.0.0b2`**: directly against `com.unity.entities` `7.0.0`, `com.unity.burst` `2.0.0`, `com.unity.collections` `7.0.0`, and `com.unity.mathematics` `1.4.0`.
- **Outside Unity on `.NET 10`**: directly against `Frent.Native.Entities` and its Roslyn source generator `Frent.Native.Entities.Generator`, backed by `Frent.Native` unmanaged 16 KiB chunks with 0 B warm GC allocations.

Every C# snippet on this page comes from `Frent.Native.Docs/EntitiesSamples/UnityWaySamples.cs`, which compiles with `LangVersion=9.0` and `TreatWarningsAsErrors=true` and runs as an NUnit test.

## How one source works

`Frent.Native.Entities` implements the modern unmanaged Unity 7 ECS API surface (`Unity.Entities`, `Unity.Burst`, `Unity.Collections`, `Unity.Jobs`, `Unity.Mathematics`, `Unity.Transforms`) on top of `Frent.Native`. `Frent.Native.Entities.Generator` lowers `partial struct : IJobEntity` types into chunk jobs at compile time.

`Frent.Native.Entities` is `.NET 10`-only and is **never** imported into Unity, so inside Unity your package compiles straight against Unity's real packages with zero `CS0433` type collisions and zero wrapper overhead.

## Project layout (UPM + .NET 10)

Keep your simulation code inside a standard UPM package folder (`Package/Runtime/`), then point a `.NET 10` `.csproj` at the same files (`Frent.Native.Entities.Benchmarks/` follows this exact layout):

```text
MySim/
  MySim.csproj
  Program.cs
  Package/
    package.json
    Runtime/
      MySim.asmdef
      Components.cs
      Jobs.cs
      Systems.cs
```

`Package/package.json`:

```json
{
  "name": "com.example.mysim",
  "displayName": "My Simulation",
  "version": "0.1.0",
  "unity": "7000.0",
  "dependencies": {
    "com.unity.entities": "7.0.0",
    "com.unity.burst": "2.0.0",
    "com.unity.collections": "7.0.0",
    "com.unity.mathematics": "1.4.0"
  }
}
```

`Package/Runtime/MySim.asmdef`:

```json
{
  "name": "MySim",
  "references": [
    "Unity.Burst",
    "Unity.Collections",
    "Unity.Entities",
    "Unity.Mathematics",
    "Unity.Transforms"
  ],
  "allowUnsafeCode": true
}
```

`MySim.csproj` (compiles the exact UPM runtime files unchanged on `.NET 10`):

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
    <LangVersion>9.0</LangVersion>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="Program.cs" />
    <Compile Include="Package\Runtime\**\*.cs" />
  </ItemGroup>
  <ItemGroup>
    <ProjectReference Include="..\Frent.Native.Entities\Frent.Native.Entities.csproj" />
    <ProjectReference Include="..\Frent.Native.Entities.Generator\Frent.Native.Entities.Generator.csproj"
                      OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
  </ItemGroup>
</Project>
```

## Components

Declare unmanaged data components, enableable flags, inline-capable dynamic buffers, shared components, cleanup components, and blob layouts in standard Unity 7 syntax:

<!-- snippet: ../EntitiesSamples/UnityWaySamples.cs#components -->
```csharp
public struct Position : IComponentData
{
    public float3 Value;
}

public struct Velocity : IComponentData
{
    public float3 Value;
}

public struct Frozen : IComponentData, IEnableableComponent
{
}

[InternalBufferCapacity(8)]
public struct Waypoint : IBufferElementData
{
    public float3 Value;
}

public struct Team : ISharedComponentData
{
    public int Id;
}

public struct LifetimeCleanup : ICleanupComponentData
{
    public int Tag;
}

public struct MovementStats
{
    public float SpeedScale;
    public BlobArray<float> Multipliers;
}
```

## Jobs (`IJobEntity` and `IJobChunk`)

`partial struct : IJobEntity` is lowered to a chunk loop with 4x unrolling by Unity's `JobEntityGenerator` in Unity 7 and by `Frent.Native.Entities.Generator` on `.NET 10`:

<!-- snippet: ../EntitiesSamples/UnityWaySamples.cs#job-entity -->
```csharp
[BurstCompile]
[WithAll(typeof(Position))]
public partial struct MoveUnitsJob : IJobEntity
{
    public float DeltaTime;

    public void Execute(ref Position pos, in Velocity vel)
    {
        pos.Value += vel.Value * DeltaTime;
    }
}
```

For raw pointer chunk control and enabled-bit masking, write `IJobChunk` with `ComponentTypeHandle<T>`, `ArchetypeChunk`, and `ChunkEntityEnumerator`:

<!-- snippet: ../EntitiesSamples/UnityWaySamples.cs#job-chunk -->
```csharp
[BurstCompile]
public unsafe struct MoveUnitsChunkJob : IJobChunk
{
    public ComponentTypeHandle<Position> PositionHandle;
    [ReadOnly] public ComponentTypeHandle<Velocity> VelocityHandle;
    public float DeltaTime;

    public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
    {
        Position* positions = (Position*)chunk.GetRequiredComponentDataPtrRW(ref PositionHandle);
        Velocity* velocities = (Velocity*)chunk.GetRequiredComponentDataPtrRO(ref VelocityHandle);
        var enumerator = new ChunkEntityEnumerator(useEnabledMask, chunkEnabledMask, chunk.Count);
        while (enumerator.NextEntityIndexBatch(out int start, out int count))
        {
            int end = start + count;
            for (int i = start; i < end; i++)
            {
                positions[i].Value += velocities[i].Value * DeltaTime;
            }
        }
    }
}
```

## Systems and `SystemAPI.Query`

Write unmanaged `partial struct : ISystem` systems with `[UpdateInGroup]`, `EntityQueryBuilder`, `SystemAPI.Query` (arities 1 to 7, with `WithEntityAccess()`, `WithAll`/`WithAny`/`WithNone`/`WithAbsent`/`WithDisabled`/`WithPresent`, `WithChangeFilter`, and `WithSharedComponentFilter`), and `ScheduleParallel`:

<!-- snippet: ../EntitiesSamples/UnityWaySamples.cs#system-and-query -->
```csharp
[BurstCompile]
[UpdateInGroup(typeof(SimulationSystemGroup))]
public partial struct MovementSystem : ISystem
{
    public float DeltaTime;
    public int DisabledCount;
    private EntityQuery _activeQuery;

    public void OnCreate(ref SystemState state)
    {
        _activeQuery = new EntityQueryBuilder(Allocator.Temp)
            .WithAllRW<Position>()
            .WithAll<Velocity>()
            .WithNone<Frozen>()
            .Build(ref state);
    }

    public void OnUpdate(ref SystemState state)
    {
        int disabled = 0;
        foreach ((RefRO<Position> _, EnabledRefRO<Frozen> _) in SystemAPI.Query<RefRO<Position>, EnabledRefRO<Frozen>>().WithDisabled<Frozen>())
        {
            disabled++;
        }
        DisabledCount = disabled;

        var job = new MoveUnitsJob { DeltaTime = DeltaTime };
        state.Dependency = job.ScheduleParallel(_activeQuery, state.Dependency);
    }
}
```

## Command buffers and lookups

Use `EntityCommandBuffer.ParallelWriter`, built-in ECB system singletons (`BeginSimulationEntityCommandBufferSystem.Singleton`, `EndSimulationEntityCommandBufferSystem.Singleton`, and the initialization/fixed-step/presentation equivalents), and `state.GetComponentLookup<T>` / `GetBufferLookup<T>` inside `ISystem`:

<!-- snippet: ../EntitiesSamples/UnityWaySamples.cs#ecb-and-lookups -->
```csharp
[BurstCompile]
public struct SpawnCleanupJob : IJobParallelFor
{
    [ReadOnly] public NativeArray<Entity> Entities;
    [ReadOnly] public ComponentLookup<Position> Positions;
    public EntityCommandBuffer.ParallelWriter Ecb;
    public float MaxX;

    public void Execute(int index)
    {
        Entity entity = Entities[index];
        if (Positions.HasComponent(entity) && Positions[entity].Value.x > MaxX)
        {
            Ecb.AddComponent(index, entity, new LifetimeCleanup { Tag = 1 });
        }
    }
}

[DisableAutoCreation]
public partial struct TagFarUnitsSystem : ISystem
{
    public float MaxX;
    private EntityQuery _query;

    public void OnCreate(ref SystemState state)
    {
        _query = state.GetEntityQuery(ComponentType.ReadOnly<Position>());
    }

    public void OnUpdate(ref SystemState state)
    {
        if (_query.IsEmptyIgnoreFilter) return;
        var ecbSingleton = SystemAPI.GetSingleton<BeginSimulationEntityCommandBufferSystem.Singleton>();
        EntityCommandBuffer ecb = ecbSingleton.CreateCommandBuffer(state.WorldUnmanaged);
        NativeArray<Entity> entities = _query.ToEntityArray(Allocator.TempJob);
        var job = new SpawnCleanupJob
        {
            Entities = entities,
            Positions = state.GetComponentLookup<Position>(true),
            Ecb = ecb.AsParallelWriter(),
            MaxX = MaxX
        };
        JobHandle handle = job.Schedule(entities.Length, 16, state.Dependency);
        entities.Dispose(handle);
        state.Dependency = handle;
    }
}
```

## Transforms and blob assets

`Unity.Transforms` (`LocalTransform`, `LocalToWorld`, `PostTransformMatrix`, `Parent`, `PreviousParent`, `Child`, `Static`, `TransformSystemGroup`, `ParentSystem`, `LocalToWorldSystem`) matches Unity 7 struct sizes and offsets exactly (`LocalTransform` = 32 B, `LocalToWorld` = 64 B), and uses AVX2/FMA 2-wide pair transforms on x64 when supported. `BlobBuilder` and `BlobAssetReference<T>` work with `BlobArray<T>`, `BlobPtr<T>`, and `BlobString`:

<!-- snippet: ../EntitiesSamples/UnityWaySamples.cs#transforms-and-blobs -->
```csharp
public static class TransformAndBlobExample
{
    public static BlobAssetReference<MovementStats> BuildStats(float speedScale, float[] values)
    {
        var builder = new BlobBuilder(Allocator.Temp);
        ref MovementStats root = ref builder.ConstructRoot<MovementStats>();
        root.SpeedScale = speedScale;
        BlobBuilderArray<float> arr = builder.Allocate(ref root.Multipliers, values.Length);
        for (int i = 0; i < values.Length; i++) arr[i] = values[i];
        BlobAssetReference<MovementStats> blob = builder.CreateBlobAssetReference<MovementStats>(Allocator.Persistent);
        builder.Dispose();
        return blob;
    }

    public static Entity CreateChild(EntityManager em, Entity parent, float3 localOffset)
    {
        Entity child = em.CreateEntity(
            ComponentType.ReadWrite<LocalTransform>(),
            ComponentType.ReadWrite<LocalToWorld>(),
            ComponentType.ReadWrite<Parent>());
        em.SetComponentData(child, LocalTransform.FromPosition(localOffset));
        em.SetComponentData(child, new Parent { Value = parent });
        return child;
    }
}
```

## Running standalone in .NET 10

Create isolated worlds, register system groups, run jobs and transforms, and assert zero managed allocations after warm-up:

<!-- snippet: ../EntitiesSamples/UnityWaySamples.cs#run-world -->
```csharp
public class UnityWaySamplesTests
{
    [Test]
    public void FullUnityWay_RunsStandaloneInDotNet10_WithZeroWarmAlloc()
    {
        using var world = new World("unity-way-docs");
        EntityManager em = world.EntityManager;

        SimulationSystemGroup sim = world.GetOrCreateSystemManaged<SimulationSystemGroup>();
        TransformSystemGroup tsg = world.GetOrCreateSystemManaged<TransformSystemGroup>();
        tsg.AddSystemToUpdateList(world.GetOrCreateSystem<ParentSystem>());
        tsg.AddSystemToUpdateList(world.GetOrCreateSystem<LocalToWorldSystem>());

        SystemHandle moveHandle = world.GetOrCreateSystem<MovementSystem>();
        world.Unmanaged.GetUnsafeSystemRef<MovementSystem>(moveHandle).DeltaTime = 0.5f;
        sim.AddSystemToUpdateList(moveHandle);

        SystemHandle tagHandle = world.GetOrCreateSystem<TagFarUnitsSystem>();
        world.Unmanaged.GetUnsafeSystemRef<TagFarUnitsSystem>(tagHandle).MaxX = 5f;
        sim.AddSystemToUpdateList(tagHandle);

        EntityArchetype unitArch = em.CreateArchetype(
            ComponentType.ReadWrite<Position>(),
            ComponentType.ReadWrite<Velocity>(),
            ComponentType.ReadWrite<Frozen>(),
            ComponentType.ReadWrite<Waypoint>());

        using var units = new NativeArray<Entity>(4, Allocator.Temp);
        em.CreateEntity(unitArch, units);
        for (int i = 0; i < units.Length; i++)
        {
            em.SetComponentData(units[i], new Position { Value = new float3(i * 2f, 0f, 0f) });
            em.SetComponentData(units[i], new Velocity { Value = new float3(2f, 0f, 0f) });
            em.SetComponentEnabled<Frozen>(units[i], i == 0);
            em.AddSharedComponent(units[i], new Team { Id = i % 2 });
            DynamicBuffer<Waypoint> buf = em.GetBuffer<Waypoint>(units[i]);
            buf.Add(new Waypoint { Value = new float3(10f, 0f, 0f) });
        }

        Entity root = em.CreateEntity(
            ComponentType.ReadWrite<LocalTransform>(),
            ComponentType.ReadWrite<LocalToWorld>());
        em.SetComponentData(root, LocalTransform.FromPosition(10f, 0f, 0f));
        Entity child = TransformAndBlobExample.CreateChild(em, root, new float3(0f, 3f, 0f));

        using BlobAssetReference<MovementStats> stats = TransformAndBlobExample.BuildStats(2f, new[] { 1f, 1.5f });
        Assert.That(stats.Value.SpeedScale, Is.EqualTo(2f));
        Assert.That(stats.Value.Multipliers[1], Is.EqualTo(1.5f));

        world.Update();
        em.CompleteAllTrackedJobs();

        Assert.That(em.GetComponentData<Position>(units[0]).Value.x, Is.EqualTo(0f).Within(1e-4f));
        Assert.That(em.GetComponentData<Position>(units[1]).Value.x, Is.EqualTo(3f).Within(1e-4f));
        Assert.That(em.GetComponentData<LocalToWorld>(child).Position.x, Is.EqualTo(10f).Within(1e-4f));
        Assert.That(em.GetComponentData<LocalToWorld>(child).Position.y, Is.EqualTo(3f).Within(1e-4f));

        world.Update();
        em.CompleteAllTrackedJobs();
        Assert.That(em.HasComponent<LifetimeCleanup>(units[3]), Is.True);

        var chunkJob = new MoveUnitsChunkJob
        {
            PositionHandle = em.GetComponentTypeHandle<Position>(false),
            VelocityHandle = em.GetComponentTypeHandle<Velocity>(true),
            DeltaTime = 1f
        };
        EntityQuery movingQuery = em.CreateEntityQuery(
            ComponentType.ReadWrite<Position>(),
            ComponentType.ReadOnly<Velocity>());
        chunkJob.Run(movingQuery);

        for (int w = 0; w < 20; w++)
        {
            world.Update();
            em.CompleteAllTrackedJobs();
        }

        world.Unmanaged.GetUnsafeSystemRef<TagFarUnitsSystem>(tagHandle).MaxX = 100000f;
        sim.RemoveSystemFromUpdateList(tagHandle);
        for (int w = 0; w < 10; w++)
        {
            world.Update();
            em.CompleteAllTrackedJobs();
        }

        _ = GC.GetAllocatedBytesForCurrentThread();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 50; i++)
        {
            world.Update();
            em.CompleteAllTrackedJobs();
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        if (allocated != 0) Assert.Fail($"Expected 0 allocated bytes, got {allocated}.");
    }
}
```

## Supported Unity 7 API surface and intentional omissions

| Area | Supported in `Frent.Native.Entities` |
|---|---|
| Core ECS | `World`, `WorldUnmanaged`, `EntityManager`, `Entity`, `EntityArchetype`, `ComponentType`, `EntityQuery`, `EntityQueryBuilder`, `EntityQueryDesc`, `ArchetypeChunk` |
| Component kinds | `IComponentData`, `IEnableableComponent`, `IBufferElementData` (`DynamicBuffer<T>`, `[InternalBufferCapacity]`), `ISharedComponentData`, `ICleanupComponentData`, chunk components, `Prefab`, `LinkedEntityGroup` |
| Systems & groups | `ISystem`, `ISystemStartStop`, `SystemState`, `SystemHandle`, `ComponentSystemGroup`, `InitializationSystemGroup`, `SimulationSystemGroup`, `FixedStepSimulationSystemGroup`, `LateSimulationSystemGroup`, `PresentationSystemGroup`, `OrderFirst`/`OrderLast`, `UpdateBefore`/`UpdateAfter`, `DisableAutoCreation` |
| Queries | `SystemAPI.Query<T1..T7>`, `WithEntityAccess()`, `WithAll`/`WithAllRW` (1–2 type arguments)/`WithAny`/`WithNone`/`WithAbsent`/`WithDisabled`/`WithPresent`/`WithChangeFilter`/`WithSharedComponentFilter`/`WithOptions` (`IncludeDisabledEntities`)/`AddAdditionalQuery()`, `SystemAPI.GetSingleton*`, `QueryBuilder` |
| Jobs & Burst | `IJob`, `IJobParallelFor`, `IJobParallelForBatch`, `IJobParallelForDefer` (parallel slices + lazy deferred job arrays), `IJobChunk`, `IJobEntity` (+ `IJobEntityChunkBeginEnd`, `[WithAll]`/`[WithNone]`/`[WithAbsent]`/`[WithAny]`/`[WithDisabled]`/`[WithPresent]`/`[WithOptions]`/`[WithChangeFilter]`, `[EntityIndexInQuery]`/`[EntityIndexInChunk]`/`[ChunkIndexInQuery]`), `JobHandle`, `[BurstCompile]`, `[BurstDiscard]`, `Unity.Burst.Intrinsics` (`Arm.Neon`, `X86.Avx`/`Sse2`) |
| Lookups & handles | `ComponentTypeHandle<T>`, `BufferTypeHandle<T>`, `EntityTypeHandle`, `SharedComponentTypeHandle<T>`, `DynamicComponentTypeHandle`, `ComponentLookup<T>`, `BufferLookup<T>`, `EntityStorageInfoLookup`, `EnabledMask`, `ChunkEntityEnumerator` |
| Command buffers | `EntityCommandBuffer` (`AddBuffer`/`SetBuffer` returning `DynamicBuffer<T>`, `MultiPlayback` and `SinglePlayback`), `ParallelWriter`, `Begin`/`End` initialization, fixed-step, simulation, and presentation ECB systems |
| Scene baking & loading | `FrentSceneExporter` in `com.frent.native` (exports Unity Scenes and `SubScene` assets to `.frentscene` v1 binary) and `FrentSceneLoader` in `Frent.Native.Entities` (restores components, buffers, shared/chunk/enableable components, prefabs, `LinkedEntityGroup`, and blob assets; checked-in fixtures `minigame.frentscene` and `sv-columns.frentscene`) |
| Collections, blobs, math, transforms | `NativeArray<T>`, `NativeList<T>`, `NativeParallelHashMap<K,V>`, `NativeQueue<T>`, `UnsafeUtility`, `BlobBuilder`, `BlobAssetReference<T>`, `BlobArray<T>`, `BlobPtr<T>`, `BlobString`, `float2`/`3`/`4`, `quaternion`, `float3x3`/`4x4`, `math`, `LocalTransform`, `LocalToWorld`, `PostTransformMatrix`, `Parent`, `PreviousParent`, `Child`, `Static`, `TransformSystemGroup`, `ParentSystem`, `LocalToWorldSystem` |

Intentionally omitted (legacy/managed APIs): `SystemBase`, managed `IComponentData` classes, `IAspect`, `Entities.ForEach`, and `SystemAPI.ManagedAPI`.

Verified Unity `7000.0.0b2` rules to follow so one source compiles everywhere:

- Declare `ISystem` structs and `IJobEntity` structs as `partial struct`. Calling `IJobEntity.Run(query)` or `ScheduleParallel(query, dep)` outside a `partial struct : ISystem` leaves Unity's `__ThrowCodeGenException()` stub throwing at runtime.
- Pass `dependsOn` to `IJobChunkExtensions.ScheduleParallel(query, dep)` (the 1-arg overload exists only on `IJobEntityExtensions`).
- Read lookups via `state.GetComponentLookup<T>` inside an `ISystem` (`EntityManager.GetComponentLookup<T>` is removed in Entities 7.0.0). Configure test/harness systems via `world.Unmanaged.GetUnsafeSystemRef<T>(handle)`.
- Use `WithAbsent<T>()` for structural absence; `WithNone<T>()` also matches disabled instances of an `IEnableableComponent`.
- Chain `EntityQueryBuilder.WithAllRW<T1, T2>()` / `WithAllRW<T1>()` for 3+ writable components (`com.unity.entities` `7.0.0` exposes at most 2 type arguments).
- In `Baker<T>`, add chunk components with `AddComponent(entity, ComponentType.ChunkComponent<T>())` and initialize chunk values in a `[WorldSystemFilter(WorldSystemFilterFlags.BakingSystem)]` system (`Baker<T>` has no `AddChunkComponent`).
- Checked-in Unity `7000.0.0b2` `SubScene` fixtures verify end-to-end baking: `Frent.Native.Entities.Tests/Fixtures/minigame.frentscene` (180 ticks under Burst `2.0.0` with `ManagedHits = 0`, 7/7 bit-exact 64-bit digests matching `.NET 10`) and `Frent.Native.Entities.StudioCompat.Tests/Fixtures/sv-columns.frentscene` (`com.sv.columns.entities` pack JSON blob + lane overrides decoded to `Player HP = 80`, `Ally HP = 100`).
- Keep all state per world (no mutable statics); `MultiWorldAndAllocTests` verifies isolated worlds and full native reclamation on `Dispose()`.
- Guard zero-allocation checks in `.NET 10` tests with `if (allocated != 0) Assert.Fail(...)` instead of `Assert.That(allocated, Is.EqualTo(0))` (RyuJIT can hoist `box System.Int32` above `GC.GetAllocatedBytesForCurrentThread()`).

## Head-to-head performance (Unity 7 Burst 2.0.0 vs .NET 10)

Both columns run the exact same unmodified package (`Frent.Native.Entities.Benchmarks/Package/Runtime/*.cs`) on pinned P-cores (`taskset -c 0,2,4,6,8,10,12,14`, Linux x64, i9-14900K):

- **.NET 10**: `DOTNET_TieredCompilation=0`, Release build of `Frent.Native.Entities`.
- **Unity `7000.0.0b2`**: Burst 2.0.0, safety checks and job debugger disabled, `[BurstDiscard]` witness verified (`witness_failures=0`). A negative control with `--burst-disable-compilation` flipped all 12 witnessed jobs to managed (`exit=3`, `witness_failures=12`; `ComponentLookup_Random` 100k 1T rose from `0.5895 ms` to `12.2225 ms`).

**28/28 checksums match bit-for-bit**, and `.NET 10` beats Unity Burst on **20/28 rows** (re-verified `28/28` bit-exact after PR #82 and parity updates; parallel `IJobParallelForDefer` improved `Transforms_10kx10_Chg` 8T from `0.2800` to `0.2064 ms`, with the idle baseline table retained below):

| Benchmark | N | Threads | .NET 10 (ms) | Unity 7 Burst (ms) | Checksum |
|---|---:|---:|---:|---:|---:|
| `IJobChunk_PosVel` | 100k | 1 | 0.0774 | 0.0640 | `5329955.2476` |
| `IJobEntity_PosVel` | 100k | 1 | 0.0801 | 0.0604 | `5329955.2476` |
| `IJobChunk_Mask50` | 100k | 1 | 0.0680 | 0.0462 | `5314957.5428` |
| `IJobEntity_Mask50` | 100k | 1 | 0.0486 | 0.0464 | `5314957.5428` |
| `ComponentLookup_Random` | 100k | 1 | **0.4098** | 0.5895 | `50299499.9688` |
| `IJobChunk_PosVel` | 100k | 8 | 0.0182 | 0.0169 | `5329955.2476` |
| `IJobEntity_PosVel` | 100k | 8 | **0.0125** | 0.0195 | `5329955.2476` |
| `IJobChunk_Mask50` | 100k | 8 | **0.0110** | 0.0177 | `5314957.5428` |
| `IJobEntity_Mask50` | 100k | 8 | **0.0098** | 0.0170 | `5314957.5428` |
| `ComponentLookup_Random` | 100k | 8 | **0.0517** | 0.1104 | `50299499.9688` |
| `SystemAPI_Query_PosVel` | 100k | 1 | 0.1490 | 0.1049 | `5329955.2476` |
| `IJobChunk_PosVel` | 1M | 1 | **1.1535** | 1.5568 | `503113456.0090` |
| `IJobEntity_PosVel` | 1M | 1 | **0.8934** | 1.5180 | `503113456.0090` |
| `IJobChunk_Mask50` | 1M | 1 | **0.5569** | 0.7366 | `503056493.5249` |
| `IJobEntity_Mask50` | 1M | 1 | **0.6344** | 0.8261 | `503056493.5249` |
| `ComponentLookup_Random` | 1M | 1 | **11.3948** | 20.0995 | `5002994964.5000` |
| `IJobChunk_PosVel` | 1M | 8 | **0.1272** | 0.1303 | `503113456.0090` |
| `IJobEntity_PosVel` | 1M | 8 | **0.1281** | 0.1698 | `503113456.0090` |
| `IJobChunk_Mask50` | 1M | 8 | 0.1041 | 0.0911 | `503056493.5249` |
| `IJobEntity_Mask50` | 1M | 8 | **0.0976** | 0.1065 | `503056493.5249` |
| `ComponentLookup_Random` | 1M | 8 | **1.4668** | 2.5869 | `5002994964.5000` |
| `SystemAPI_Query_PosVel` | 1M | 1 | **1.4794** | 1.8326 | `503113456.0090` |
| `ECB_Parallel_AddPlay` | 100k | 8 | **7.2426** | 11.4912 | `100000.0000` |
| `Transforms_Roots_Chg` | 100k | 1 | 0.1786 | 0.1139 | `50324515.5135` |
| `Transforms_10kx10_Chg` | 100k | 1 | **1.4585** | 1.8672 | `50549514.4523` |
| `Transforms_Roots_Chg` | 100k | 8 | **0.0290** | 0.0564 | `50324515.5135` |
| `Transforms_10kx10_Chg` | 100k | 8 | **0.2800** | 0.5554 | `50549514.4523` |
| `Transforms_Roots_NoChg` | 100k | 8 | **0.0042** | 0.0084 | `50299498.8816` |

Run the standalone `.NET 10` benchmark:

```sh
taskset -c 0,2,4,6,8,10,12,14 env DOTNET_TieredCompilation=0 dotnet run -c Release --project Frent.Native.Entities.Benchmarks
```

Not yet run on this branch: Windows, ARM64, and IL2CPP standalone player builds; `SystemAPI.Query` Roslyn chunk-loop lowering (which could close the remaining `0.1490` vs `0.1049 ms` 100k 1T gap).

<!-- pager -->

---

Previous: [Saving and loading](serialization.md) · [All pages](index.md) · Next: [Unity](unity.md)
