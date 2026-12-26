# Changelog

All notable changes to this package are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this package adheres to
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- Unity's verbs for every job: `job.ScheduleParallel(query, dependsOn)`, `Schedule` and `Run` (and `RunByRef` for chunk
  jobs), without type arguments, for `IJobEntity`, `IForEach`, `IForEachWithEntity`, `IChunkJob` and typed chunk jobs. An
  `IJobEntity` runs on Unity's job system instead of .NET threads.
- No `RegisterGenericJobType` lines: the source generator writes them. Lines written by hand stay valid.
- A Frent world knows the Unity jobs that run on it. Component reads and writes on the main thread wait for the jobs in the
  way; structural changes, playback and `world.Dispose()` wait for all of them. `query.GetDependency()`,
  `AddDependency` and `CompleteDependency`, as on Unity's `EntityQuery`, and the same on a world with a `ComponentAccess`.
- Per-entity jobs with four to six components, and typed chunk jobs.
- Per-entity jobs skip disabled rows, and every job skips chunks that the query's change filter rejects.
- Lookup fields of a job count as access to their component type.
- Burst code on the main thread, for example a `[BurstCompile]` `ISystem.OnUpdate`: it starts every kind of job, builds
  queries, changes a world's structure, and plays command buffers back. `ComponentType<T>.Value` and the command buffer calls
  without a `ComponentType` work in Burst code, in jobs too. The source generator registers the component types that your
  code names when the project loads.
- `FrentSystemGroup` runs a system's `OnUpdate` as Burst code when it has `[BurstCompile]`.
- `EndSimulationFrentCommandBufferSystem.Singleton`, for command buffers in Burst-compiled ECS systems.
- Installs from a Git URL: `Frent.Native.dll` and the source generator are in the repository, each with a stamp that
  `build-plugins.sh --check native` compares with the sources.
- Warnings for code that compiles but would not run as Burst code: FNU001 (.NET threads), FNU002 (Unity cannot find the
  job).
- Window > Entities > Frent Worlds, an Inspector for `FrentWorldBehaviour`, and Profiler markers for systems.
- `FrentWorlds.Create` and `FrentWorlds.All`.
- With the Entities package: `world.GetOrCreateFrentWorld()`, `FrentWorldSingleton`,
  `CreateEndSimulationFrentCommandBuffer()` and transform conversions (`Frent.Native.Unity.Entities`).
- `ToUnity()` and `ToFrent()` between Frent's and Unity's vector types.
- `ScheduleForEach` runs a loop that Burst vectorizes for jobs that use `float3` or have an `if`, when
  `Frent.Native.Generator` is in the package (`build-plugins.sh native` puts it into `Runtime/Analyzers`). The job and its
  results stay the same. On one thread at 10,000 entities in a Unity 7 IL2CPP player, 29 of 32 test jobs are 1.4 to 5
  times as fast and none is slower. Generated code registers the loops (`BurstForEachKernels`, `IForEachKernel`,
  `ForEachKernelJob`). With Burst off, `Execute` runs.
- `.meta` files for the package's assets, written by Unity 7000.0.0a23.
- `FrentJobBatching` (`BatchesPerWorker`, default 4; `ChunksPerBatch`, default 0 = derived): the parallel wrappers
  (`ChunkJobParallel`, `ForEachJob`, `ForEachWithEntityJob`) run one batch of consecutive chunks per parallel-for index,
  about 4 batches per job thread, instead of one 16 KiB chunk per index (about 1,700 work items at 1M 24-byte
  entities). Your job still runs once per chunk with a fresh copy and its own `chunkIndexInQuery`.
- `FrentHugePages` (`Auto`, `On`, `Off`), `new FrentUnityAllocator(FrentHugePages)`, `FrentUnityAllocator.UsesHugePages`
  and `HugePagesByDefault`, and a Huge Pages field on `FrentWorldBehaviour`: with `On`, requests aligned to 2 MiB (the
  core's 2 MiB chunk slabs and its tables of 2 MiB or more) go to `NativeAllocator.Default`, which returns 2 MiB-aligned
  blocks advised with `madvise(MADV_HUGEPAGE)` on Linux; everything else stays on `UnsafeUtility.Malloc(Persistent)`.
  `Auto` is `On` in the Linux Editor and Linux players only. The default allocator is reached from the Burst function
  pointers through `FrentHugePageSlabs.Allocator`, a `SharedStatic<NativeAllocator>`.
- EditMode tests: every batch size visits every chunk once across archetypes (chunk and ForEach jobs), the default batch
  count, a job struct too large for the inline payload, a ForEach with a repeated type argument refused,
  `FrentHugePages.On` puts slabs on the default allocator and frees them with the world (29 EditMode tests in all).

### Changed

- Needs Unity 7 (it declared 2022.3, but was only ever run on 7).
- A job that the sync point did not know about no longer throws there: the world knows it and completes it.
- `FrentWorldBehaviour.CompleteAtSyncPoint` and `FrentUnityAllocator` are only needed in special cases.
- The older `ScheduleBurst...` and `ScheduleForEach...` calls forward to the new ones.
- No `TempJob` allocation and no `FreeJobBlockJob` per schedule when your job struct is at most 224 bytes: the query
  copy and the job travel inside the wrapper struct (`JobPayload`, 256 bytes inline), and the returned handle is the
  work's own. Larger job structs keep the `TempJob` block and its free job; `RunBurstSingleThreaded` always uses a block
  (it reads the job back from it). `JobBlock<TJob>` is replaced by `JobPayload`, and the wrappers' `JobData`/`Query`
  pointer fields by `Payload`, `ChunkCount` and `ChunksPerBatch` (preview API break).
- ForEach wrappers skip chunks with no rows (no job copy, no change-version bump) and pass the column pointers to the row
  loop as `[NoAlias]` parameters. `ScheduleForEach`/`ScheduleForEachWithEntity` throw `InvalidOperationException` for
  repeated type arguments, which would alias.
- Frent.Native: `CreateEntity<T1..T4>` reads each `ComponentType<T>.Value` once (IL2CPP checks class initialization on
  every read of a generic static); `NativeAllocator.Default` falls back to `"libc.so.6"` when `madvise` in `"libc"` does
  not resolve.

### Fixed

- No compiler warnings in Unity 7, and statics behave without a domain reload.
- The sync-point PlayMode test waits one frame after switching to `EndOfFrame`: Unity runs a player loop set during a
  frame from the next frame on, so the destroy it recorded in that frame played back at the next frame's `Update` and
  the test failed on Unity 7000.0.0a23. The test probe's `Entity` field is `[NonSerialized]` (Unity 7 warning UAC1001).
- `NativeAllocator.Default` (`DefaultAllocatorImpl.Alloc` and `FreeImpl` on `netstandard2.1`) now carries
  `[AOT.MonoPInvokeCallback]`, fixing `NotSupportedException` from `Marshal.GetFunctionPointerForDelegate` in IL2CPP AOT
  builds when creating a `NativeWorld` with the default allocator.

## [0.1.0-preview.1] - 2026-12-14

### Added

- `ChunkJobParallel<TJob>` and the `ScheduleBurst` / `RunBurst` extensions: an `IChunkJob` once per chunk of a
  `NativeQuery`, as an `IJobParallelFor`, with an optional `SystemDesc` that declares the job's access.
- `ChunkJob<TJob>` and the `ScheduleBurstSingleThreaded` / `RunBurstSingleThreaded` extensions: an `IChunkJob` over
  every chunk in order as one `IJob`, with one copy of the job struct for all chunks (copied back by the `Run` form), and
  the same job-safety registration as the parallel path.
- `ForEachJob<TJob, T1..T3>`, `ForEachWithEntityJob<TJob, T1..T2>` and the `ScheduleForEach` /
  `ScheduleForEachWithEntity` extensions, which mark written columns changed.
- `FrentJobSafety`: Unity `AtomicSafetyHandle`s per world and component type, a structural handle and an exclusive
  handle, so the job debugger reports conflicting jobs; checks for structural changes, playback and world dispose while
  jobs run; main-thread read and write checks. Compiled out without `ENABLE_UNITY_COLLECTIONS_CHECKS`.
- `FrentSystemGroup` and `IFrentJobSystem`: systems that schedule Unity jobs, chained with `JobHandle` dependencies from
  Frent.Native's `SystemDesc` dependency graph, with one command buffer per system played back at the sync point;
  exclusive systems as in-frame sync points.
- `FrentPlayerLoop`: an end-of-frame sync point at the end of `PostLateUpdate`, added while a behaviour uses it.
- `FrentUnityAllocator`: Burst function pointers over `UnsafeUtility.Malloc/Free(Persistent)` for `NativeWorld.Create`.
- `FrentWorldBehaviour`: owns a `NativeWorld` and a `FrentSystemGroup`, schedules the systems in `LateUpdate`, completes
  registered jobs and plays back command buffers at the start of the next frame or at the end of this one, increments
  the world version, and disposes everything on destroy.
- EditMode tests (chunk jobs, single-threaded chunk jobs, job safety, system group) and PlayMode tests (sync points,
  systems, Burst witnesses for the parallel and the single-threaded chunk job).
- Samples: Burst Movement (ForEach and chunk jobs by hand) and Job Systems (three systems, end-of-frame sync).
