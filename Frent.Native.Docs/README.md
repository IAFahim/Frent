# Frent.Native.Docs

The documentation itself is in [docs/native](../docs/native/index.md). This folder holds the code that keeps it
correct. The pages, in reading order:

<!-- native-doc-pages -->

**Start here**

- [Overview](../docs/native/index.md): what Frent.Native is, when to use it, and its status
- [Installation](../docs/native/installation.md): reference the library on .NET, or install the Unity package
- [Getting started](../docs/native/getting-started.md): a world, entities, a query and a job, step by step
- [Core concepts](../docs/native/concepts.md): archetypes, chunks, entity handles, versions, threads and limits

**Guides**

- [Components](../docs/native/components.md): tags, enableable components, buffers, shared, chunk and cleanup components
- [Queries](../docs/native/queries.md): building queries, typed queries, change filters, singletons and bulk changes
- [Jobs](../docs/native/jobs.md): per-entity and per-chunk jobs, parallel and async jobs, lookups, the IJobEntity generator
- [Command buffers](../docs/native/command-buffers.md): deferred structural changes from the main thread and from jobs
- [Systems](../docs/native/systems.md): systems, the scheduler, groups, ordering and playback points
- [Job safety](../docs/native/job-safety.md): the checks a Debug build makes, and what they miss
- [Prefabs and blob assets](../docs/native/prefabs-and-blobs.md): prefabs, linked entity groups and read-only blob assets
- [Transforms](../docs/native/transforms.md): the transform hierarchy and its math types
- [Saving and loading](../docs/native/serialization.md): saving and loading a world or part of one

**Unity**

- [The Unity Way: One Source on Unity 7 and .NET 10](../docs/native/unity-entities.md): write once in modern unmanaged Unity 7 ECS syntax and run unchanged on Unity 7 Burst and .NET 10
- [Unity](../docs/native/unity.md): the com.frent.native package: scheduling, systems, Burst rules, Editor safety

**Reference**

- [Performance](../docs/native/performance.md): measured numbers from the result files in the repository
- [Moving from Frent to Frent.Native](../docs/native/migration.md): moving code from managed Frent to Frent.Native
- [Frent.Native API reference](../docs/native/api-reference.md): every public type and member

<!-- /native-doc-pages -->

## The code behind the pages

Code behind the Frent.Native pages in `docs/native`. Every C# block on those pages is copied from a `#region` in one of
these projects, and the projects build and run.

| Project | What it holds | Run it |
|---|---|---|
| `Samples` | the Frent.Native samples, plus `DocSnippetTests`, which checks that every block on the pages equals its region, and `DocNavigationTests`, which keeps the menu, page lists and previous and next links in step | `dotnet test Frent.Native.Docs/Samples` |
| `EntitiesSamples` | C# 9 Unity 7 ECS samples compiled and run on `.NET 10` against `Frent.Native.Entities` and `Frent.Native.Entities.Generator` (backs `docs/native/unity-entities.md`) | `dotnet test Frent.Native.Docs/EntitiesSamples` |
| `ManagedSamples` | the managed Frent side of the migration guide | `dotnet test Frent.Native.Docs/ManagedSamples` |
| `UnitySamples` | the `com.frent.native` samples, run on .NET against the Unity fakes of `Frent.Unity/CompileCheck/Smoke` | `dotnet run -c Release --project Frent.Native.Docs/UnitySamples -p:UnityCollectionsChecks=true` (and `=false`) |
| `ApiReference` | writes `docs/native/api-reference.md` from the public types and XML doc comments (refresh the pages afterwards to put back its previous and next links) | `dotnet run -c Release --project Frent.Native.Docs/ApiReference -- docs/native/api-reference.md` |

A page marks each block with `<!-- snippet: File.cs#region -->`; the path is relative to `Samples`. After changing a
sample, or the page list in `Samples/DocNavigationTests.cs`, refresh the pages, menus and lists with

```sh
FRENT_DOCS_UPDATE=1 dotnet test Frent.Native.Docs/Samples
```

`UnitySamples` targets `net8.0`; on a machine with only a newer runtime, set `DOTNET_ROLL_FORWARD=Major`.
