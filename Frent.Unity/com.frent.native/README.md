# Frent Native for Unity (`com.frent.native`)

[Frent.Native](../../Frent.Native/README.md), an unmanaged archetype ECS, as part of a Unity 7 project:

- **Jobs as you know them:** `job.ScheduleParallel(query, dependsOn)`, `Schedule` and `Run` for `IJobEntity`, `IForEach`
  and chunk jobs. They are Burst code on Unity's job system, with no attribute and no registration line to write.
- **Worlds that know their jobs:** the main thread waits for the jobs in the way before it reads a component or changes
  the structure, and the Editor's safety checks catch a forgotten dependency.
- **Beside Unity's Entities:** an ECS world can own a Frent world, and systems of both wait for each other through
  `state.Dependency`.
- **In the Editor:** Window > Entities > Frent Worlds, an Inspector for the Frent World component, and system names in the
  Profiler.
- **Without Unity:** the same job structs run in plain .NET, for tests and servers.

Samples: Package Manager > Frent Native for Unity > Samples.

- [Install](../README.md#install)
- [Guide](../../docs/native/unity.md)
- [Changelog](CHANGELOG.md)
