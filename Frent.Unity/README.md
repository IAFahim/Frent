# Frent in Unity

| Package | What it is |
|---|---|
| [`com.frent.native`](com.frent.native) | Frent.Native, the unmanaged ECS, on Unity's job system with Burst. Start at the [Unity guide](../docs/native/unity.md). |
| [`com.frent.views`](com.frent.views) | Burst jobs over a managed Frent `World`. Separate: install it only if you use managed Frent. |

Nothing here comes from Unity's Entities, Collections or Burst package sources. The packages only call Unity's public
API.

## Install

The packages need Unity 7. `com.frent.native` works with or without the Entities package. Add it to
`Packages/manifest.json` from its Git link (`testables` shows its tests in the Test Runner):

```json
{
  "dependencies": {
    "com.frent.native": "https://github.com/IAFahim/Frent.git?path=/Frent.Unity/com.frent.native"
  },
  "testables": [ "com.frent.native" ]
}
```

Its DLLs are in the repository. After a change to `Frent.Native` or `Frent.Native.Generator`, build them again (needs a
.NET 8 or newer SDK) and commit them with their stamps; CI checks that they match the sources:

```sh
Frent.Unity/build-plugins.sh native           # Frent.Native.dll and its source generator
Frent.Unity/build-plugins.sh --check native   # builds nothing: do the DLLs match the sources?
```

`CONFIG=Debug` builds Frent.Native with its own bounds and liveness checks. `clean` deletes the copied DLLs.

`com.frent.views` has no DLLs in the repository: run `Frent.Unity/build-plugins.sh views` and add it with a `file:` path.

## Layout

```
com.frent.native/
  Runtime/             job wrappers and verbs, worlds, systems, safety checks (Frent.Native.Unity)
  Runtime/Plugins/     Frent.Native.dll and its stamp, from build-plugins.sh
  Runtime/Analyzers/   the source generator and its stamp, from build-plugins.sh
  Entities/            Frent worlds inside ECS worlds, compiled only when the Entities package is installed
  Editor/              the Frent Worlds window and the Inspector of a Frent World component
  Tests/               Editor, Runtime (Play mode) and Entities tests
  Samples~/            Burst Movement and Job Systems, imported from the Package Manager
com.frent.views/       the same for managed Frent, smaller
CompileCheck/          both packages without Unity: a C# 9 compile check and the EditMode tests on stand-ins
tools/                 gen_foreach.py writes the wrappers for 1 to 6 components; write_metas.py writes missing .meta files
results/               what was measured in Unity
REQUIRED_CORE_API.md   rules that Frent.Native's code keeps so that Burst can compile it
```

`Runtime/ForEachJobs.cs`, `ForEachKernels.cs`, `NativeQueryJobExtensions.ForEach.cs` and `TypedChunkJobExtensions.cs`
are written by `tools/gen_foreach.py`: change the script, not the files. After adding a file to a package, run
`python3 Frent.Unity/tools/write_metas.py`, so that every checkout has the same asset GUIDs.

## Testing

Without Unity, on any machine with a .NET SDK:

```sh
Frent.Unity/CompileCheck/build.sh          # compiles packages, tests and samples as C# 9, as the Editor and as a player sees them
Frent.Unity/CompileCheck/build.sh smoke    # runs the EditMode tests on .NET against stand-ins for Unity's API
```

The stand-ins follow Unity's documented rules (jobs run late, handles refuse races) but they are not Unity. In a Unity 7
project with the package in `testables`:

```sh
unity -batchmode -projectPath <project> -runTests -testPlatform EditMode -testResults edit.xml
unity -batchmode -projectPath <project> -runTests -testPlatform PlayMode -testResults play.xml
```

Expect no compiler warnings from the package and no skipped tests. The tests of the safety checks need Jobs > Burst >
Safety Checks on. [What was tested in Unity](../docs/native/unity.md#what-was-tested-in-unity) lists the runs so far.

## Frent World views (`com.frent.views`)

The managed Frent library keeps unmanaged component columns and entity rows in native memory, behind one native
header per archetype. `Frent.Unmanaged.NativeQueryView` (in `Frent.dll`) is a blittable handle over the headers of the
archetypes that match a `Query`, with the column index of each requested component per archetype and a split of the
rows into batches that never cross an archetype. A Burst job reads and writes the columns in place; nothing is copied.

```csharp
[assembly: RegisterGenericJobType(typeof(ViewForEachJob<Move, Position, Velocity>))]

public struct Move : IAction<Position, Velocity>          // Frent.Systems.IAction, the same functor as query.Inline
{
    public float Seconds;
    public void Run(ref Position p, ref Velocity v) { p.X += v.X * Seconds; }
}

Query movers = world.CreateQuery().With<Position>().With<Velocity>().Build();
NativeQueryView view = movers.CreateNativeView<Position, Velocity>(rowsPerBatch: 1024); // slot 0 = Position, 1 = Velocity
JobHandle handle = view.ScheduleForEach<Move, Position, Velocity>(new Move { Seconds = Time.deltaTime });
handle.Complete();          // before any structural change of the world
view.Dispose();             // main thread, after the jobs, before the world
```

Wrappers (namespace `Frent.Unmanaged.UnityBridge`):

- `ScheduleForEach<TJob, T1..T3>` / `ViewForEachJob<TJob, T1..T3>`: `IAction<T1..>` per row, one parallel-for index
  per batch of rows.
- `ScheduleForEachWithEntity<TJob, T1..T3>` / `ViewForEachWithEntityJob<...>`: `IEntityAction<T1..>`, with the row's
  `Entity`.
- `ScheduleArchetypes<TJob>`, `RunArchetypesBurst<TJob>` / `ArchetypeViewJobParallel<TJob>`: an `INativeArchetypeJob`
  once per archetype; it gets a `NativeArchetypeView` with `Count`, `GetComponents<T>(slot)`,
  `GetComponents<T>(ComponentID)`, `GetEntity(row)`.
- `ScheduleArchetypesSingleThreaded<TJob>`, `RunArchetypesSingleThreaded<TJob>(ref job)` / `ArchetypeViewJob<TJob>`:
  the same job over every archetype in view order as one `IJob`, one job copy for all archetypes (copied back by `Run`).
- `NativeEntityLookup` (`world.CreateNativeEntityLookup()`) and `NativeComponentLookup<T>`
  (`lookup.GetComponentLookup<T>()`): random access by `Entity` from a job. The lookup reads the world's live entity
  table in native memory (12 bytes per entity id): creating one is O(1), allocates nothing and stays correct across
  frames and structural changes, as long as no structural change happens while a job that uses it is running. Component
  values are read and written in place.

Rules, on top of the [rules for job structs](../docs/native/unity.md#rules-for-job-structs):

- Components in a view must be unmanaged and not sparse. Types with managed references keep managed arrays and are
  rejected; queries with sparse rules are rejected.
- A view or lookup is valid until the next structural change of the world (create, delete, add or remove a component
  or tag, anything that grows an archetype). Complete the jobs first, then change the world, then make a new view.
  Every schedule throws on the main thread when `view.IsValid()` is false; that check sees every moved buffer and
  every changed row count, not a set of changes that leaves all row counts as they were.
- Archetypes created after the view are not in it.
- Read `Component<T>.ID` and call `GetComponentLookup<T>` on the main thread; jobs use only the captured values.
- Dispose views and lookups on the main thread, before the world. Copies share one block; dispose one of them once.
- Frent's own safety (the world's structural-change lock during queries) does not see jobs, and `FrentJobSafety`
  covers Frent.Native worlds only. For views, nothing detects two jobs writing the same component or a structural
  change while a job runs.
