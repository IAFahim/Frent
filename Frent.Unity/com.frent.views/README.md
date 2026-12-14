# Frent World Views for Unity (`com.frent.views`)

Runs Burst jobs over the unmanaged components of an ordinary, managed Frent `World` in place, without copying them:

- `ScheduleForEach` / `ScheduleForEachWithEntity` over a `NativeQueryView`: Frent `IAction<...>` / `IEntityAction<...>`
  per row, one parallel-for index per batch of rows.
- `ScheduleArchetypes` / `RunArchetypesBurst`: an `INativeArchetypeJob` once per archetype, as an `IJobParallelFor`.
- `ScheduleArchetypesSingleThreaded` / `RunArchetypesSingleThreaded`: the same job over every archetype in order, as one
  `IJob`, with one copy of your job struct for all archetypes.
- `NativeEntityLookup` and `NativeComponentLookup<T>` for random access by `Entity` from a job.

This package ships no `Frent.dll`; build it and its dependencies with `Frent.Unity/build-plugins.sh views` (see
`Runtime/Plugins/README.md`). It does not need `com.frent.native`. It has no job-safety integration yet.

## Install

From a local clone, after `Frent.Unity/build-plugins.sh views`, add to `Packages/manifest.json`:

```json
"com.frent.views": "file:/absolute/path/to/frent/Frent.Unity/com.frent.views"
```

Add `"testables": ["com.frent.views"]` to the manifest to see the package's tests.

From Git, once the DLLs and the `.meta` files Unity writes are committed to the fork you install from
(`Frent.Unity/.gitignore` lets git see them):

```
https://github.com/IAFahim/Frent.git?path=/Frent.Unity/com.frent.views#unmanaged-core
```

Needs Unity 2022.3 or newer, `com.unity.burst` 1.8.12+ and `com.unity.collections` 2.1.4+.

## Documentation

[`Frent.Unity/README.md`](../README.md), section "Frent World views": usage, rules and what only a Unity run can verify.
