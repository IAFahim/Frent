# Unity Entities parity benchmark

The same ten workloads as `Frent.Baseline`, written against Unity Entities so both can run on one machine.

| Frent workload | Unity Entities equivalent |
|---|---|
| `Reads.One/Two/Four` over 16,384 entities with A, B, C, D (half also tagged `Skip`) | Burst `IJobChunk` with `.Run(query)` summing the same fields |
| `Reads.Filter` (with A, without Skip) | Same job over `WithAll<A>().WithNone<Skip>()` |
| `Structural.Create` one entity at a time | `EntityManager.CreateEntity(archetype)` in a loop |
| `Structural.Destroy`, `Add`, `Remove` one entity at a time | `DestroyEntity`, `AddComponent<Extra>`, `RemoveComponent<Extra>` in a loop |
| `Updates.Single` and `Updates.Parallel` adding 1 to a counter | Burst `IJobChunk` with `.Run` and `.ScheduleParallel(...).Complete()` |

`Structural.CreateBatch` is an extra Unity row for its batch API; Frent has no matching row.

Each structural sample uses a fresh `World`, set up off the clock. Every row checks its result (sums, entity counts, first and last entity) and the CSV marks it `pass` or `FAIL`. Timings are Stopwatch microseconds per batch over 15 samples after 3 warmups, reported as median, mean and minimum.

## Run

The `Unity Entities parity benchmark` workflow runs only when started by hand, on the self-hosted `unity` runners. It builds a release player, runs it, then runs `Frent.Baseline` on the same runner and uploads both results.

By hand, with a Unity 6 editor:

```sh
Unity -batchmode -nographics -quit -projectPath Frent.UnityBench -executeMethod FrentParity.Editor.FrentParityBuild.BuildPlayer -frentBuildOut Build/FrentParity -logFile -
Frent.UnityBench/Build/FrentParity -batchmode -nographics -frentBenchOut results/unity.csv
```

`FrentParity.Editor.FrentParityBuild.RunInEditor` runs the same code inside the editor, where Unity's safety checks make it slower than a player.

This project has not been opened in Unity yet. Package versions in `Packages/manifest.json` may need to match the installed editor.
