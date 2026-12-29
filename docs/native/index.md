# Frent.Native

<!-- on-this-page -->
**On this page:**

- [What you get](#what-you-get)
- [Frent.Native or managed Frent?](#frentnative-or-managed-frent)
- [Status](#status)
- [Pages](#pages)
<!-- /on-this-page -->

Frent.Native is an entity component system (ECS) whose data lives entirely in unmanaged memory. It is a separate
library with a separate API, next to managed Frent, and it does not depend on it.

Everything you hold is a small blittable struct that wraps a pointer: `NativeWorld`, `NativeQuery`, `Entity`,
`EntityCommandBuffer`, `ComponentLookup<T>`, `ChunkView`, `Archetype`. Components are `unmanaged` structs. The code that
runs inside jobs touches only pointers and unmanaged structs, which is what lets the Unity package compile it with Burst.

<!-- snippet: GettingStarted.cs#first-world -->
```csharp
NativeWorld world = NativeWorld.Create();

Entity ship = world.CreateEntity(new Position { X = 0 }, new Velocity { X = 2 });
Entity rock = world.CreateEntity(new Position { X = 5 }, new Velocity { X = 1 });
world.AddComponent<Frozen>(rock);                    // a tag: the rock stops taking part

NativeQuery moving = world.Query()
    .With<Position>().With<Velocity>()
    .Without<Frozen>()
    .Build();

var move = new Move { Dt = 0.5f };
moving.ForEach<Move, Position, Velocity>(ref move);  // runs on this thread

float shipX = world.GetComponent<Position>(ship).X;  // 1
float rockX = world.GetComponent<Position>(rock).X;  // 5, the query skipped it

world.Dispose();                                     // frees every chunk, query and table
```

## What you get

- **Archetype storage in 16 KiB chunks.** Entities with the same set of component types share chunks. Each component
  type is one contiguous column inside a chunk, so a loop over a query reads memory in order.
- **Small handles.** An `Entity` is 8 bytes (a 32-bit index and a 32-bit version). Each entity costs its component bytes
  plus 12 bytes of bookkeeping.
- **No garbage on hot paths.** Creating, destroying, adding, removing, getting, iterating, lookups, and recording and
  playing back command buffers do not allocate on the GC heap. The tests check this.
- **Bulk operations on whole chunks.** Create many entities at once, destroy by query, and add or remove a component for
  every entity of a query. A tag change relabels chunks without copying rows.
- **Component kinds for real games:** tags, enableable components, dynamic buffers, shared components, chunk
  components, cleanup components, prefabs with linked entity groups, and read-only blob assets.
- **Typed queries.** `world.Query<Position, Velocity>()` gives a query whose jobs and chunk loops know their types.
- **Jobs.** Per-entity jobs (`IForEach`), per-chunk jobs (`IChunkJob`), blocking parallel runs, and asynchronous jobs
  whose dependencies the world tracks from what each job reads and writes.
- **Command buffers** that jobs record into from many threads, played back in the same order whatever the thread count.
- **Systems** with declared reads and writes, run in parallel where they do not conflict, with groups, ordering
  attributes and playback points.
- **A transform hierarchy** (`LocalTransform`, `Parent`, `Child`, `LocalToWorld`) with its own small math library.
- **Save and load** of a whole world or part of it, with entity references remapped.
- **A source generator** that writes the chunk loop for `partial struct X : IJobEntity`.
- **A Unity 7 ECS compatibility layer and generator** (`Frent.Native.Entities` and `Frent.Native.Entities.Generator`) so you can write modern unmanaged Unity 7 ECS code once and run it unchanged on Unity 7 Burst and standalone `.NET 10`.
- **A Unity package**, `com.frent.native`, that schedules the same jobs on Unity's job system with Burst.

## Frent.Native or managed Frent?

Both live in this repository and you can use either, or both in one program. They do not share types.

| | Managed Frent | Frent.Native |
|---|---|---|
| Component types | any struct or class | `unmanaged` structs only |
| Where data lives | managed arrays | native memory you dispose |
| Behaviour | components can update themselves (`IUpdate<T>`, `world.Update()`) | jobs and systems run over queries |
| Threads | `world.Update()`, spread over threads for update types derived from `MultithreadUpdateTypeAttribute` | blocking parallel jobs, and async jobs whose dependencies the world tracks |
| Entity API | methods on `Entity` (`entity.Get<T>()`) | methods on `NativeWorld` (`world.GetComponent<T>(e)`) |
| Unity | `com.frent.views` runs Burst jobs over a managed `World` | `com.frent.native` runs jobs on Unity's job system with Burst |

Pick Frent.Native when you want many entities processed by parallel jobs, predictable memory with no GC pressure, or
Burst in Unity. Pick managed Frent when components hold references (strings, arrays, classes), when you like behaviour
on the components themselves, or when you do not need jobs. The [migration guide](migration.md) maps one to the
other.

## Status

- Frent.Native targets `netstandard2.1`, `net8.0` and `net10.0` with no package dependencies. Its test suite passes on
  .NET (Release and Debug, plus the generator tests).
- `Frent.Native.Entities` + `Frent.Native.Entities.Generator` target `.NET 10` (`38/38` Entities tests with `0` skipped, including `minigame.frentscene` 7/7 bit-exact parity against Unity `7000.0.0b2` Burst `2.0.0`, and `10/10` StudioCompat tests with `0` skipped, including `sv-columns.frentscene` and `StudioTl` / `StudioTlCore` / `StudioSa` / `StudioPy` / `StudioSv*` / `StudioGi` / `StudioInp` / `StudioBondCore` / `StudioNeedle`) and share an unmodified UPM benchmark package (`Frent.Native.Entities.Benchmarks`) with Unity `7000.0.0b2` Burst `2.0.0` (**28/28 bit-exact checksums**, **20/28 rows faster on `.NET 10`**; see [The Unity Way](unity-entities.md)).
- The Unity package (`com.frent.native`) installs from its Git link and runs in Unity `7000.0.0b2` with Burst `2.0.0` (**93/93 EditMode**, **5/5 PlayMode**, Burst main-thread scheduling, and `FrentSceneExporter` Scene/`SubScene` baking; see [Unity](unity.md#what-was-tested-in-unity) for exact counts and what remains unverified).

## Pages

Read them in this order, or jump to what you need.

<!-- native-doc-pages -->

**Start here**

- [Overview](index.md): what Frent.Native is, when to use it, and its status
- [Installation](installation.md): reference the library on .NET, or install the Unity package
- [Getting started](getting-started.md): a world, entities, a query and a job, step by step
- [Core concepts](concepts.md): archetypes, chunks, entity handles, versions, threads and limits

**Guides**

- [Components](components.md): tags, enableable components, buffers, shared, chunk and cleanup components
- [Queries](queries.md): building queries, typed queries, change filters, singletons and bulk changes
- [Jobs](jobs.md): per-entity and per-chunk jobs, parallel and async jobs, lookups, the IJobEntity generator
- [Command buffers](command-buffers.md): deferred structural changes from the main thread and from jobs
- [Systems](systems.md): systems, the scheduler, groups, ordering and playback points
- [Job safety](job-safety.md): the checks a Debug build makes, and what they miss
- [Prefabs and blob assets](prefabs-and-blobs.md): prefabs, linked entity groups and read-only blob assets
- [Transforms](transforms.md): the transform hierarchy and its math types
- [Saving and loading](serialization.md): saving and loading a world or part of one

**Unity**

- [The Unity Way: One Source on Unity 7 and .NET 10](unity-entities.md): write once in modern unmanaged Unity 7 ECS syntax and run unchanged on Unity 7 Burst and .NET 10
- [Unity](unity.md): the com.frent.native package: scheduling, systems, Burst rules, Editor safety

**Reference**

- [Performance](performance.md): measured numbers from the result files in the repository
- [Moving from Frent to Frent.Native](migration.md): moving code from managed Frent to Frent.Native
- [Frent.Native API reference](api-reference.md): every public type and member

<!-- /native-doc-pages -->

<!-- pager -->

---

Next: [Installation](installation.md)
