# Frent Native for Unity (`com.frent.native`)

Runs [Frent.Native](../../Frent.Native/README.md), the fully unmanaged archetype ECS core of Frent, on Unity's job
system with Burst:

- `ScheduleBurst` / `RunBurst`: your `IChunkJob` once per chunk of a `NativeQuery`, as an `IJobParallelFor` over batches
  of chunks (`FrentJobBatching`), with no allocation per schedule for job structs up to 224 bytes.
- `ScheduleBurstSingleThreaded` / `RunBurstSingleThreaded`: the same job over every chunk in order, as one `IJob`, with
  one copy of your job struct for all chunks.
- `ScheduleForEach` / `ScheduleForEachWithEntity`: per-row `IForEach<...>` and `IForEachWithEntity<...>` jobs that mark
  the columns they write changed.
- `FrentJobSafety`: one `AtomicSafetyHandle` per world and component type, so the Editor's job debugger reports jobs that
  race on a component, and structural changes, playback or dispose while jobs run.
- `FrentSystemGroup` and `IFrentJobSystem`: systems that schedule Unity jobs, chained with `JobHandle` dependencies from
  Frent.Native's `SystemDesc` graph, each with its own command buffer.
- `FrentWorldBehaviour`: owns one `NativeWorld` and its systems, with a sync point at the start of the next frame or, through
  `FrentPlayerLoop`, at the end of `PostLateUpdate`.
- `FrentUnityAllocator`: Burst function pointers over `UnsafeUtility.Malloc/Free`, so the core never calls a .NET
  allocator from a job; with `FrentHugePages.On` (the default on Linux) the 2 MiB chunk slabs are 2 MiB-aligned
  transparent huge pages from `NativeAllocator.Default`.
- Samples (Package Manager > Frent Native for Unity > Samples): Burst Movement and Job Systems.

This package ships no `Frent.Native.dll`; build it with `Frent.Unity/build-plugins.sh native` (see
`Runtime/Plugins/README.md`).

## Install

From a local clone, after `Frent.Unity/build-plugins.sh native`, add to `Packages/manifest.json`:

```json
"com.frent.native": "file:/absolute/path/to/frent/Frent.Unity/com.frent.native"
```

Add `"testables": ["com.frent.native"]` to the manifest to see the package's tests.

From Git, once `Frent.Native.dll` and the `.meta` files Unity writes are committed to the fork you install from
(`Frent.Unity/.gitignore` lets git see them):

```
https://github.com/IAFahim/Frent.git?path=/Frent.Unity/com.frent.native#unmanaged-core
```

Needs Unity 2022.3 or newer, `com.unity.burst` 1.8.12+ and `com.unity.collections` 2.1.4+.

## Documentation

[`Frent.Unity/README.md`](../README.md): usage, systems, Burst rules for your job structs, job safety, the verification
checklist and what only a Unity run can verify.
