# [Frent](https://itsbuggingme.github.io/Frent/)

[![NuGet](https://img.shields.io/nuget/v/Frent.svg)](https://www.nuget.org/packages/Frent/) [![NuGet](https://img.shields.io/nuget/dt/Frent.svg)](https://www.nuget.org/packages/Frent/) ![GitHub commit activity (branch)](https://img.shields.io/github/commit-activity/m/itsBuggingMe/Frent/master) [![Help](https://img.shields.io/discord/1341196126291759188?label=help&color=5865F2&logo=discord)](https://discord.gg/TPWQQEvtg4) ![GitHub Repo stars](https://img.shields.io/github/stars/ItsBuggingMe/Frent)

Write modern unmanaged **Unity 7 ECS** code once as a UPM package. Inside Unity 7 it compiles directly against real `com.unity.entities` `7.0.0` and Burst `2.0.0` with zero glue. Outside Unity it compiles the **exact same `.cs` files** on `.NET 10` against `Frent.Native.Entities` + `Frent.Native.Entities.Generator`, backed by unmanaged 16 KiB chunks, 0 B warm GC allocations, and Burst-level speed (**28/28 bit-exact checksums**, **20/28 rows faster than Unity Burst 2.0.0**).

This fork also ships `Frent.Native` (standalone unmanaged ECS + `com.frent.native` UPM package verified in Unity `7000.0.0b2`) alongside upstream [managed Frent](https://itsbuggingme.github.io/Frent/).

| Track | What you write | Inside Unity 7 | Outside Unity (.NET) |
|---|---|---|---|
| **The Unity Way** (`Frent.Native.Entities` + `Frent.Native.Entities.Generator`) | `ISystem`, `IJobEntity`, `IJobChunk`, `SystemAPI.Query`, `EntityCommandBuffer`, `Unity.Transforms`, `BlobAssetReference` | Real `com.unity.entities` 7.0.0 + Burst 2.0.0 (zero glue, zero `CS0433`) | Exact same `.cs` files on `Frent.Native` chunks (`0 B` warm alloc) |
| **Direct `Frent.Native`** (`Frent.Native` + `Frent.Unity/com.frent.native`) | `NativeWorld`, `NativeQuery`, `IChunkJob`, `IForEach`, `SystemScheduler` | `com.frent.native` Burst 2.0.0 (`93/93` EditMode, `5/5` PlayMode, coexists with Entities 7) | Zero-dependency `netstandard2.1` / `net8.0` / `net10.0` core |
| **Managed `Frent`** (`Frent` + `Frent.Unity/com.frent.views`) | `World`, `Entity`, `IUpdate<T>`, classes and structs | `com.frent.views` Burst jobs over unmanaged columns | Hybrid archetype / sparse-set EC framework for C# |

> [!WARNING]
> Frent and `Frent.Native` are still in beta/alpha; expect API changes.

- **[The Unity way: write once, run in Unity 7 and .NET 10](#the-unity-way-write-once-run-in-unity-7-and-net-10)**
- **[One-source package layout](#one-source-package-layout)**
- **[What's supported in the Unity way](#whats-supported-in-the-unity-way)**
- **[Head-to-head: Unity 7 Burst 2.0.0 vs .NET 10](#head-to-head-unity-7-burst-200-vs-net-10)**
- **[`Frent.Native` in Unity (`com.frent.native`)](#frentnative-in-unity-comfrentnative)**
- **[Documentation](#documentation)**
- **[Build and verify](#build-and-verify)**
- **[Managed Frent](#managed-frent)**

## The Unity way: write once, run in Unity 7 and .NET 10

Put your simulation inside a standard UPM package in C# 9 using modern unmanaged Unity 7 ECS syntax. The snippet below is compiled and tested under `LangVersion=9.0` and `TreatWarningsAsErrors=true` in [UnityWaySamples.cs](Frent.Native.Docs/EntitiesSamples/UnityWaySamples.cs) (walked through step by step in [docs/native/unity-entities.md](docs/native/unity-entities.md)):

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

- **Inside Unity 7**: Unity's `JobEntityGenerator`, `SystemGenerator`, and Burst `2.0.0` compile these types straight onto `com.unity.entities` `7.0.0`.
- **Outside Unity (.NET 10)**: `Frent.Native.Entities` supplies the same namespaces (`Unity.Entities`, `Unity.Burst`, `Unity.Collections`, `Unity.Jobs`, `Unity.Mathematics`, `Unity.Transforms`), and `Frent.Native.Entities.Generator` lowers `partial struct : IJobEntity` into 4x-unrolled chunk jobs backed by `Frent.Native`.

See [docs/native/unity-entities.md](docs/native/unity-entities.md) for the matching `IJobChunk`, `EntityCommandBuffer.ParallelWriter`, `ComponentLookup<T>`, `BlobBuilder`/`BlobAssetReference<T>`, and `LocalTransform`/`Parent`/`LocalToWorld` examples.

## One-source package layout

`Frent.Native.Entities.Benchmarks/` demonstrates the exact dual-host layout: Unity loads `Package/` directly, and `.NET 10` compiles `Package/Runtime/**/*.cs` without copying or `#if` guards.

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

> `Frent.Native.Entities` is `.NET 10`-only and is **never** imported into Unity, so there are no duplicate types or `CS0433` collisions with `com.unity.entities`.

## What's supported in the Unity way

Click any section to expand the verified API surface:

<details>
<summary>Components, storage, buffers, shared, chunk, cleanup, prefabs, blobs</summary>

- `IComponentData`, zero-size tag structs, `IEnableableComponent` (per-row enabled bits)
- `IBufferElementData`, `DynamicBuffer<T>`, `[InternalBufferCapacity]` (inline in chunk, spills to native heap)
- `ISharedComponentData` (bytewise interning, ref-counted archetypes, value filters)
- Chunk components (`ChunkComponentType<T>`) and `ICleanupComponentData`
- `Prefab` and `LinkedEntityGroup` (`Instantiate` remaps internal `Entity` references)
- `BlobBuilder`, `BlobAssetReference<T>`, `BlobArray<T>`, `BlobPtr<T>`, `BlobString`
- Unmanaged 16 KiB archetype chunks (128-entity sub-chunking in `ArchetypeChunk` / `IJobChunk`), multi-world safe, 0 B warm GC allocations

</details>

<details>
<summary>Queries and SystemAPI</summary>

- `EntityQuery`, `EntityQueryBuilder`, `EntityQueryDesc`, `ArchetypeChunk`
- `WithAll`, `WithAllRW` (1–2 type arguments, matching Unity 7), `WithAny`, `WithNone` (matches disabled enableables, matching Unity 7), `WithAbsent` (structural only), `WithDisabled`, `WithPresent`, `WithChangeFilter`, `WithSharedComponentFilter`, `WithOptions` (`IncludeDisabledEntities`, `IncludePrefab`, `IgnoreComponentEnabledState`), `AddAdditionalQuery()`
- `SystemAPI.Query<T1..T7>` with `RefRO<T>`, `RefRW<T>`, `EnabledRefRO<T>`, `EnabledRefRW<T>`, `DynamicBuffer<T>`, and `WithEntityAccess()`
- `SystemAPI.GetSingleton<T>`, `SystemAPI.TryGetSingleton<T>`, `SystemAPI.SetSingleton<T>`, `SystemAPI.QueryBuilder()`
- Fast compile-time folded `IRefQueryParam` + stride-pointer `Enumerator` path

</details>

<details>
<summary>Jobs, generator, Burst attributes, lookups, command buffers</summary>

- `IJob`, `IJobParallelFor`, `IJobParallelForBatch`, `IJobParallelForDefer` (true parallel slices + lazy deferred job arrays), `IJobChunk`, `JobHandle`
- `IJobEntity` source generator (`Frent.Native.Entities.Generator`): 4x-unrolled chunk loops, `IJobEntityChunkBeginEnd`, `[WithAll]`/`[WithAny]`/`[WithNone]`/`[WithAbsent]`/`[WithDisabled]`/`[WithPresent]`/`[WithOptions]`/`[WithChangeFilter]`, `[EntityIndexInQuery]`/`[EntityIndexInChunk]`/`[ChunkIndexInQuery]`
- `[BurstCompile]`, `[BurstDiscard]`, `Unity.Burst.Intrinsics` (`Arm.Neon`, `X86.Avx`/`Sse2`), `v128`, `ChunkEntityEnumerator`, `EnabledMask`
- `ComponentTypeHandle<T>`, `BufferTypeHandle<T>`, `EntityTypeHandle`, `SharedComponentTypeHandle<T>`, `DynamicComponentTypeHandle`
- `ComponentLookup<T>`, `BufferLookup<T>`, `EntityStorageInfoLookup`
- `EntityCommandBuffer` (`AddBuffer`/`SetBuffer` returning `DynamicBuffer<T>`, `MultiPlayback` and `SinglePlayback`), `ParallelWriter` (deterministic sort-key playback), `Begin`/`End` Initialization, FixedStepSimulation, Simulation, and Presentation ECB systems
- Baked scene export/load (`.frentscene` v1): `FrentSceneExporter` in `com.frent.native` exports Unity Scenes and `SubScene` assets (entities, components, buffers, shared/chunk/enableable components, prefabs, `LinkedEntityGroup`, blob assets); `FrentSceneLoader` loads them directly into a `.NET 10` `World`

</details>

<details>
<summary>Systems, groups, transforms, math, and collections</summary>

- `ISystem`, `ISystemStartStop`, `SystemState`, `SystemHandle`, `World`, `WorldUnmanaged`, `EntityManager`
- `ComponentSystemGroup`, `InitializationSystemGroup`, `SimulationSystemGroup`, `FixedStepSimulationSystemGroup`, `LateSimulationSystemGroup`, `PresentationSystemGroup`, `OrderFirst`/`OrderLast`, `UpdateBefore`/`UpdateAfter`, `DisableAutoCreation`
- `Unity.Transforms`: `LocalTransform` (32 B), `LocalToWorld` (64 B), `PostTransformMatrix`, `Parent`, `PreviousParent`, `Child`, `Static`, `TransformSystemGroup`, `ParentSystem`, `LocalToWorldSystem` (AVX2/FMA 2-wide pair transforms on x64 with SSE and scalar fallbacks)
- `Unity.Mathematics`: `float2`/`3`/`4`, `quaternion`, `float3x3`/`4x4`, `math`
- `Unity.Collections`: `NativeArray<T>`, `NativeList<T>`, `NativeParallelHashMap<K,V>`, `NativeQueue<T>`, `UnsafeUtility`

</details>

<details>
<summary>Intentionally omitted (legacy or managed APIs)</summary>

- `SystemBase`
- Managed `IComponentData` classes
- `IAspect`
- `Entities.ForEach`
- `SystemAPI.ManagedAPI`

</details>

## Head-to-head: Unity 7 Burst 2.0.0 vs .NET 10

Single unmodified UPM package ([Frent.Native.Entities.Benchmarks](Frent.Native.Entities.Benchmarks/Package/Runtime/BenchSuite.cs)), pinned to P-cores `0,2,4,6,8,10,12,14` on Linux x64 (i9-14900K):

- **.NET 10**: `DOTNET_TieredCompilation=0`, Release build of `Frent.Native.Entities`.
- **Unity `7000.0.0b2`**: Burst `2.0.0`, safety checks and job debugger off, `[BurstDiscard]` witness verified (`witness_failures=0`; negative control with `--burst-disable-compilation` exited `3` with `witness_failures=12` and slowed `ComponentLookup_Random` 100k 1T from `0.5895` to `12.2225 ms`).

**28/28 checksums match bit-for-bit**, and `.NET 10` beats Unity Burst on **20/28 rows** (re-verified `28/28` bit-exact after PR #82 and parity updates, with parallel `IJobParallelForDefer` improving `Transforms_10kx10_Chg` 8T from `0.2800` to `0.2064 ms`; checked-in real Unity `SubScene` fixtures verify `minigame.frentscene` 7/7 bit-exact across 180 ticks under Burst `2.0.0` with `ManagedHits = 0`, and `sv-columns.frentscene` decoding `com.sv.columns.entities` pack blobs and lane overrides):

| Benchmark | N | T | .NET 10 (ms) | Unity 7 Burst (ms) | Checksum |
|---|---:|---:|---:|---:|---:|
| `IJobEntity_PosVel` | 1M | 1 | **0.8934** | 1.5180 | `503113456.0090` |
| `IJobChunk_PosVel` | 1M | 1 | **1.1535** | 1.5568 | `503113456.0090` |
| `IJobChunk_Mask50` | 1M | 1 | **0.5569** | 0.7366 | `503056493.5249` |
| `ComponentLookup_Random` | 1M | 1 | **11.3948** | 20.0995 | `5002994964.5000` |
| `ComponentLookup_Random` | 1M | 8 | **1.4668** | 2.5869 | `5002994964.5000` |
| `SystemAPI_Query_PosVel` | 1M | 1 | **1.4794** | 1.8326 | `503113456.0090` |
| `ECB_Parallel_AddPlay` | 100k | 8 | **7.2426** | 11.4912 | `100000.0000` |
| `Transforms_Roots_Chg` | 100k | 8 | **0.0290** | 0.0564 | `50324515.5135` |
| `Transforms_10kx10_Chg` | 100k | 8 | **0.2800** | 0.5554 | `50549514.4523` |
| `Transforms_Roots_NoChg` | 100k | 8 | **0.0042** | 0.0084 | `50299498.8816` |
| `Transforms_Roots_Chg` | 100k | 1 | 0.1786 | 0.1139 | `50324515.5135` |
| `SystemAPI_Query_PosVel` | 100k | 1 | 0.1490 | 0.1049 | `5329955.2476` |

<details>
<summary>All 28 benchmark rows</summary>

| Benchmark | N | T | .NET 10 (ms) | Unity 7 Burst (ms) | Checksum |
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

</details>

```sh
taskset -c 0,2,4,6,8,10,12,14 env DOTNET_TieredCompilation=0 dotnet run -c Release --project Frent.Native.Entities.Benchmarks
```

## `Frent.Native` in Unity (`com.frent.native`)

To use `Frent.Native`'s own API directly inside Unity on Unity's job system with Burst, install [Frent.Unity/com.frent.native](Frent.Unity/README.md) from its Git link: `https://github.com/IAFahim/Frent.git?path=/Frent.Unity/com.frent.native`. After a change to `Frent.Native` or `Frent.Native.Generator`, rebuild its two DLLs and verify their CR-stripped source-hash stamps with:

```sh
Frent.Unity/build-plugins.sh native
Frent.Unity/build-plugins.sh --check native
```

Verified on Unity `7000.0.0b2` (Linux x64 CoreCLR Editor, Burst `2.0.0`) alongside `com.unity.entities` `7.0.0` (including PR #82 Burst main-thread scheduling, Git-link install, and `FrentSceneExporter` Scene/`SubScene` baking):

- Offline `bcl.dll` (AVX2, `Strict`/`High`): `exit=0`
- Batch compile: `errorCS=0`, `errorBurst=0`, `warnings=0`, `CS0433=0`
- EditMode: **93/93 passed** (91 core/Burst/Entities + 2 `FrentSceneExporter` Scene/`SubScene` tests), `Burst is disabled for` = `0`
- PlayMode: **5/5 passed** (including `ChunkJobRunsAsBurstCodeAndManagedControlIsDetected` and `SingleThreadedChunkJobRunsAsBurstCode`), `Burst is disabled for` = `0`
- Negative control (`--burst-disable-compilation`): `exit=3`, `witness_failures=12/12`

Not yet verified in Unity: Windows, ARM64, and IL2CPP/CoreCLR standalone player builds, `com.frent.views`, and importing `Frent.Native.Generator` as a `RoslynAnalyzer` asset.

## Documentation

- **Managed Frent:** the [docs site](https://itsbuggingme.github.io/Frent/index.html) and the [Interactive Demo](https://itsbuggingme.github.io/Frent/interactive-game.html).
- **Deep dives:** [Frent.Native README](Frent.Native/README.md) · [DESIGN.md](Frent.Native/DESIGN.md) · [Frent.Unity README](Frent.Unity/README.md) · [Frent.Native.Docs README](Frent.Native.Docs/README.md)
- **Frent.Native & Unity 7 guide:** start at [docs/native](docs/native/index.md). Every code block is compiled and checked against its sample project by `DocSnippetTests` and `DocNavigationTests`:

<!-- native-doc-pages -->

**Start here**

- [Overview](docs/native/index.md): what Frent.Native is, when to use it, and its status
- [Installation](docs/native/installation.md): reference the library on .NET, or install the Unity package
- [Getting started](docs/native/getting-started.md): a world, entities, a query and a job, step by step
- [Core concepts](docs/native/concepts.md): archetypes, chunks, entity handles, versions, threads and limits

**Guides**

- [Components](docs/native/components.md): tags, enableable components, buffers, shared, chunk and cleanup components
- [Queries](docs/native/queries.md): building queries, typed queries, change filters, singletons and bulk changes
- [Jobs](docs/native/jobs.md): per-entity and per-chunk jobs, parallel and async jobs, lookups, the IJobEntity generator
- [Command buffers](docs/native/command-buffers.md): deferred structural changes from the main thread and from jobs
- [Systems](docs/native/systems.md): systems, the scheduler, groups, ordering and playback points
- [Job safety](docs/native/job-safety.md): the checks a Debug build makes, and what they miss
- [Prefabs and blob assets](docs/native/prefabs-and-blobs.md): prefabs, linked entity groups and read-only blob assets
- [Transforms](docs/native/transforms.md): the transform hierarchy and its math types
- [Saving and loading](docs/native/serialization.md): saving and loading a world or part of one

**Unity**

- [The Unity Way: One Source on Unity 7 and .NET 10](docs/native/unity-entities.md): write once in modern unmanaged Unity 7 ECS syntax and run unchanged on Unity 7 Burst and .NET 10
- [Unity](docs/native/unity.md): the com.frent.native package: scheduling, systems, Burst rules, Editor safety

**Reference**

- [Performance](docs/native/performance.md): measured numbers from the result files in the repository
- [Moving from Frent to Frent.Native](docs/native/migration.md): moving code from managed Frent to Frent.Native
- [Frent.Native API reference](docs/native/api-reference.md): every public type and member

<!-- /native-doc-pages -->

## Build and verify

```sh
dotnet test Frent.Native.Tests -c Release
dotnet test Frent.Native.Generator.Tests -c Release
dotnet test Frent.Native.Entities.Tests -c Release
dotnet test Frent.Native.Docs/Samples -c Release
dotnet test Frent.Native.Docs/EntitiesSamples -c Release
dotnet run -c Release --project Frent.Native.Docs/UnitySamples -p:UnityCollectionsChecks=true
dotnet run -c Release --project Frent.Native.Docs/UnitySamples -p:UnityCollectionsChecks=false
Frent.Unity/CompileCheck/build.sh real
Frent.Unity/CompileCheck/build.sh smoke
Frent.Unity/build-plugins.sh --check native
```

Refresh `docs/native` navigation and snippet regions after editing any sample or page list:

```sh
FRENT_DOCS_UPDATE=1 dotnet test Frent.Native.Docs/Samples -c Release
```

## Managed Frent

Upstream Frent is a hybrid archetype- and sparse-set-based **EC framework** where components can carry behavior, lifetime management, and events, with a Systems API when you prefer ECS style.

```csharp
using System;
using Frent;
using Frent.Components;
using System.Numerics;

using World world = new World();
Entity entity = world.Create<Position, Velocity>(new(Vector2.Zero), new(Vector2.One));

// Call Update to run the update functions of your components.
world.Update();

// Position is (1, 1)
Console.WriteLine(entity.Get<Position>());

record struct Position(Vector2 Value);
record struct Velocity(Vector2 Delta) : IUpdate<Position>
{
    public void Update(ref Position position) => position.Value += Delta;
}
```

<details>
<summary>Managed Frent features and samples</summary>

- Tiny entity struct the size of 8 bytes
- Up to 127 components per entity, `struct` and `class` components
- Uniform data passed automatically (such as `deltaTime`), links, tags, events, command buffer, multithreading
- AOT compatible and zero reflection, seamless sparse-set or archetype storage, automatic structural change management
- Samples for [MonoGame](https://github.com/itsBuggingMe/Frent/blob/master/Frent.Sample/Asteroids/AsteroidsGame.cs), [Unity](https://github.com/itsBuggingMe/Frent.Unity.Sample), and [Godot](https://github.com/itsBuggingMe/FrentGodotSample)
- Upstream benchmark: [Ecs.CSharp.Benchmark](https://github.com/Doraku/Ecs.CSharp.Benchmark)

</details>

## Contributing

Report bugs, suggest APIs, and give feedback on [itsBuggingMe/Frent](https://github.com/itsBuggingMe/Frent/issues?q=is%3Aissue%20state%3Aopen%20label%3A%22open%20for%20feedback%22). Just open an issue before starting a large feature.

### Standalone Studio Timeline verification

The compatibility adapter compiles the actual TL Core and ECS runtime sources (not the Unity authoring/editor UI). To run the original pinned TL playback and snapshot regressions on .NET 10, provide a Studio `libs` directory containing TL at `fe0d4ab39226c10af20fc7c74e05b584195abafd`:

```sh
dotnet test Frent.Native.Entities.StudioTl.Tests/StudioTl.Tests.csproj \
  -c Release --artifacts-path /tmp/frent-studio-tl-artifacts \
  -p:StudioLibsRoot=/path/to/studio/libs \
  -- RunConfiguration.TreatNoTestsAsError=true
```

Separate artifacts are necessary because sibling compatibility projects share a source directory. Missing required sources fail the build instead of yielding empty assemblies. `NativeList<T>.GetUnsafeList()` borrows the actual shared list header; its lifetime ends with the owning list. This lane validates standalone ECS playback, capture/restore, rewind and the original allocation assertions; it does not replace native Unity Editor, baking, graphics or Burst qualification.

The hosted compatibility matrix also validates TL `92195bc3728a8f7664a9078c908bf83e711e3744` (Studio's proposed graph) and `fb42b4e9394d131dad67713746e15cb743c6725f` (Bond's accepted dependency graph), 30 original tests apiece. The 26-test accepted Studio baseline remains independent. SV `92931c84d77fcb506e6279326bf9fb72852cd9d6` (legacy Studio layout) and `e311892959449399dcb2b53166bc37576bc44616` (Bond's accepted asmdef layout) each validate two original Arena health/death methods, extracted byte-for-byte from their respective Unity fixtures with only the Editor-dependent third method omitted. Set `-p:SvColumnsLayout=asmdef` for the latter pin; the default is `legacy`. The actual runtime sources execute on Frent, not Burst. No claims of native Unity graphics, Editor or Burst parity.

The combined Bond graph uses Bond `817f62fc0e2b266b90d1a8bf24e2449c597b48f7` and its locked SV `e311892959449399dcb2b53166bc37576bc44616` and TL `fb42b4e9394d131dad67713746e15cb743c6725f`. It compiles the real Bond Core, SV glue, generated catalog and ECS timeline host: an SV LowHealth entry starts the standalone catalog's named IntroClip on the affected actor only; shield, threshold, no-repeat, neighbor isolation and rewind/replay are checked. This is a combined runtime test, not the authored Retreat scene or Editor path.

```sh
dotnet test Frent.Native.Entities.StudioBondTl.Tests/StudioBondTl.Tests.csproj \
  -c Release -warnaserror -p:StudioLibsRoot=/path/to/studio/libs \
  -p:StudioBondLayout=asmdef -p:ExpectedBondCoreSources=13
```

Motion's accepted Bond graph (TL `fb42b4e9394d131dad67713746e15cb743c6725f`, Motion `6edbc1fb60aba06f270fcc272fac5a6cd4c21091`) adds its original 600-tick hash and zero-warm-allocation playback test, plus nine separately named standalone managed direct/scheduled job controls from a source-hash-checked companion. The original nine native Burst cases remain unchanged and require actual Unity/Burst; they are not counted in the standalone lane. The raw pinned TL analyzer's known generated `TimelineJobs.Fused.Skip` CS0649 warning remains visible; the Motion lane accepts only that specific upstream warning, not a blanket CS0649 suppression.
