# Job safety

<!-- on-this-page -->
**On this page:**

- [A job holds its access until it is completed](#a-job-holds-its-access-until-it-is-completed)
- [What throws](#what-throws)
- [Systems](#systems)
- [What it does not see](#what-it-does-not-see)
- [Checks that are always on in Debug](#checks-that-are-always-on-in-debug)
<!-- /on-this-page -->

A Debug build of Frent.Native (`FRENT_SAFETY` defined) watches what every scheduled job reads and writes, per world and
per component type, until the job is completed. When code would race with such a job, it throws an
`InvalidOperationException` that names the job, the system and the component type. A Release build compiles all of it
away: no field, branch or call is left. `JobSafety.Enabled` tells you which build you run.

These checks are for Frent.Native's own job system on .NET. The Unity package has its own checks on top of Unity's job
safety system ([Unity](unity.md#job-safety-in-the-editor)).

## A job holds its access until it is completed

A job counts as running from `Schedule` until something completes it, even when it has already finished on its thread.
A race that timing happened to avoid is therefore still reported, every time.

<!-- snippet: Safety.cs#race -->
```csharp
JobHandle move = moving.ScheduleForEach<Move, Position, Velocity>(new Move());

if (JobSafety.Enabled)   // Debug builds of Frent.Native
{
    // The job writes Position until something completes it, even if it already finished.
    Assert.Throws<InvalidOperationException>(() => world.GetComponent<Position>(e));
}

move.Complete();
float x = world.GetComponent<Position>(e).X;   // fine now
```

These complete a job: `Complete()` on its handle, on a handle combined from it or on a later job that depends on it;
`JobHandle.CompleteAll`; `world.CompleteJobs(access)` for the jobs that conflict with `access`;
`world.CompleteAllJobs()`; and a structural change or a write that waits for it (`SetComponentEnabled<T>`,
`GetBuffer<T>`, command buffer playback).

## What throws

- **Main-thread access** to a type an uncompleted job conflicts with. Reads (`GetComponent<T>`, `TryGetComponent<T>`,
  `IsComponentEnabled<T>`, singleton and chunk-component reads) throw while a job writes the type. Writes
  (`SetComponent<T>`, `SetSingleton`, `GetSingletonRW`, `SetChunkComponent<T>`) throw while a job reads or writes it.
  Blocking runs check their query's types and the lookups in the job struct the same way.
- **A lookup used outside its job** while an uncompleted job writes its type, or, for a writable lookup, reads it.
- **Scheduling a job that conflicts with an uncompleted job it does not depend on.** World jobs depend on each other by
  themselves, so this catches jobs from `NativeJobs.Schedule` whose lookups reach a world's types. Pass the earlier
  handle as `dependsOn`.
- **A world job whose struct holds a lookup it did not declare**: a writable lookup of a type it does not write, or a
  read-only lookup of a type it does not touch.
- **Writes through a read-only lookup**, and every change to a `DynamicBuffer<T>` taken from a read-only
  `BufferLookup`.
- **A scheduled chunk job that touches a column it did not declare**: reading one not in its `ComponentAccess`, or
  marking, enabling or setting one it did not declare as written. The error is thrown in the job and rethrown by
  `Complete`. An empty access set ("everything") is not checked.
- **`Playback` or `Dispose` of a command buffer** while an uncompleted job holds it or its parallel writer.
- **`world.Dispose()`** while a job from `NativeJobs.Schedule` that uses the world is uncompleted.

## Systems

A system run by `SystemScheduler` or `SystemPipeline` is checked against its `SystemDesc`: main-thread reads and writes,
the lookups it creates, the access of the jobs it schedules and the types of its blocking query runs. A non-exclusive
system that changes the world's structure, or schedules a job that touches everything, is reported too. The run fails
with an `AggregateException`.

<!-- snippet: Safety.cs#system-desc -->
```csharp
using var systems = new SystemScheduler();
// Declares Velocity only, then runs a query that also touches Position.
systems.Add(new SneakyMoveSystem { Query = moving }, default(SystemDesc).Write<Velocity>());

if (JobSafety.Enabled)
    Assert.Throws<AggregateException>(() => systems.Run(world));   // names the system and the type
```

Exclusive systems are not checked.

## What it does not see

- A write through a `ref` from `GetComponent<T>` or `GetChunkComponent<T>`, or through a column pointer from
  `ChunkView.GetComponents`, counts as a read.
- The job-callable `ComponentType` overloads on `NativeWorld` are not checked.
- A lookup handed to a system, rather than created in its `Update` or put in a job it schedules, is not recorded.
- A job struct is scanned for lookups and command buffers once per type, and at most 16 lookups and 4 command buffers
  are checked.

Use `world.GetComponentForWrite<T>(e)` when you mean to write through a `ref`: it is checked as a write and marks the
column changed ([Queries](queries.md#entities-of-a-query)). Shared-component changes count as structural changes, and
`WorldSerializer` checks the types it saves as reads; loading waits for jobs per archetype like any other create.

A `DynamicBuffer<T>` handle taken by entity (`GetBuffer`, `AddBuffer`, `BufferLookup`) remembers the entity's row. Using
it after the entity moved rows or was destroyed throws. Handles from `ForEach` rows, buffer accessors and singleton calls
are not checked.

The bookkeeping uses one process-wide lock, so scheduling in a Debug build is slower than in Release. It still
allocates nothing after warm-up.

## Checks that are always on in Debug

`FRENT_NATIVE_CHECKS`, also defined in Debug builds, adds index and bounds checks, checks that an entity is alive before
it is used, and the read-only checks of lookups. Release builds have none of these: a dead entity or a missing component
there is undefined behaviour, so run your tests against a Debug build.

<!-- pager -->

---

Previous: [Systems](systems.md) · [All pages](index.md) · Next: [Prefabs and blob assets](prefabs-and-blobs.md)
