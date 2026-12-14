# Changelog

All notable changes to this package are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this package adheres to
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- `.meta` files for the package's assets, written by Unity 7000.0.0a23 (the DLLs and their `.meta` files stay out of git).

### Fixed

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
