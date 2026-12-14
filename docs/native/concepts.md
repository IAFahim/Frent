# Core concepts

<!-- on-this-page -->
**On this page:**

- [Archetypes and chunks](#archetypes-and-chunks)
- [Entities](#entities)
- [Handles and ownership](#handles-and-ownership)
- [Component types](#component-types)
- [Versions and change tracking](#versions-and-change-tracking)
- [Main thread and jobs](#main-thread-and-jobs)
- [Limits](#limits)
- [Known gaps](#known-gaps)
<!-- /on-this-page -->

## Archetypes and chunks

An *archetype* is a set of component types. Every entity belongs to exactly one archetype: the set of components it has
right now. `{Position, Velocity}` and `{Position, Velocity, Frozen}` are two archetypes.

Each archetype stores its entities in *chunks* of 16 KiB. Inside a chunk, each component type is one column: all the
`Position` values one after another, then all the `Velocity` values. A loop over a query therefore walks a few long
arrays in order, which is what makes iteration fast.

- Adding or removing a component moves the entity to another archetype, which copies its row into a chunk of that
  archetype. This is a *structural change*.
- Removing a row fills the hole with the chunk's last row, so the order of entities in a chunk changes.
- Changing only a tag on many entities at once can relabel whole chunks without copying rows
  ([bulk operations](queries.md#bulk-operations)).
- Empty chunks go to a pool and are reused. `world.TrimFreeChunks()` gives the pooled memory back.
- Archetypes and queries are kept until the world is disposed.

## Entities

An `Entity` is 8 bytes: a 32-bit index into the world's entity table and a 32-bit version. Destroying an entity bumps
the version stored in the table, so an old handle no longer matches and `world.Exists(e)` returns `false`. The index can
be reused by a later entity with a new version. `Entity.Null` is the empty handle.

Each entity costs its component bytes plus 12 bytes: 4 bytes in its chunk and an 8-byte record in the table.

## Handles and ownership

`NativeWorld`, `NativeQuery`, `EntityCommandBuffer` and the others are structs that wrap a pointer. Copying one copies
the pointer, not the data. Whatever you create, dispose once:

- `world.Dispose()` frees every chunk, query, archetype and table of that world.
- `EntityCommandBuffer`, `SystemScheduler`, `SystemPipeline`, `BlobBuilder`, `BlobAssetReference<T>`,
  `NativeByteWriter`, `ParentSystem` and `LocalToWorldSystem` have their own `Dispose`.
- A query belongs to its world. Do not dispose it yourself.

Memory comes from a `NativeAllocator`, a pair of function pointers. `NativeWorld.Create()` uses
`NativeAllocator.Default`; `NativeWorld.Create(capacity, allocator)` takes your own. The Unity package passes one that
calls Unity's allocator.

## Component types

`ComponentType<T>.Value` is the runtime id of `T`. It is registered the first time you read it, and the generic helpers
such as `world.GetComponent<T>(e)` read it for you. It is a static field, so code that may run in a job (and in Unity,
under Burst) must not read it: read it once on the main thread, store it in a field of the job, and use the
overloads that take a `ComponentType`. The samples on these pages do this.

## Versions and change tracking

The world has a version, `world.GlobalVersion`, which you advance with `world.IncrementVersion()`, usually once per
frame. Every chunk keeps one *change version* per column: the world version at the last write to that column in that
chunk.

These mark a column: creating an entity or moving it into the chunk (every column of the destination),
`SetComponent`, `GetComponentForWrite`, `ForEach` and its parallel variants (the columns passed by `ref`), typed chunk
loops and chunk jobs (every type argument not marked `ReadOnly`), writes through a `ComponentLookup<T>`, command buffer
`SetComponent` and `SetComponentEnabled`, and `ChunkView.MarkChanged`. A `ref` from `GetComponent` and a
raw column pointer do not; call `MarkChanged` after such writes.

A query with a change filter then skips chunks whose column did not change since a version you give it
([change filters](queries.md#change-filters)). Tracking is per chunk, not per entity: one write marks the whole chunk.

## Main thread and jobs

Structural changes (create, destroy, add, remove, set shared values, play back a command buffer) and building queries
happen on the main thread. Jobs read and write component data and record commands; they never change the structure.

There are two kinds of parallel work:

- **Blocking calls** such as `ScheduleParallelForEach` and `ScheduleParallel` split the work over threads and return when
  it is done.
- **Async jobs** such as `ScheduleForEach` and `Schedule` return a `JobHandle` at once. The world records what each job
  reads and writes, and a later job that touches the same types waits for it by itself. The main-thread calls
  (`GetComponent`, `SetComponent`, `ForEach`, blocking parallel calls) do *not* wait for async jobs: call
  `world.CompleteJobs(access)` or `world.CompleteAllJobs()` first. Systems run by the scheduler do this for you.

[Jobs](jobs.md) has the details, and [Job safety](job-safety.md) describes the checks a Debug build makes.

## Limits

| Limit | Value |
|---|---|
| Chunk size | 16 KiB |
| Component types per archetype | 128 |
| Types per query list (`With`, `Without`, `WithAny`, ...) | 16 |
| Enabled-state constraints per query | 48 (16 per list) |
| Shared component value filters per query | 8 |
| Registered component types | 65,535 |
| Chunks per world | 1,048,576 (16 GiB of chunk memory) |
| One dynamic buffer column or chunk component | at most half a chunk |
| Command buffer thread slots | `EntityCommandBuffer.ThreadSlotCount` |

## Known gaps

These come from the library's own list of what is not done yet.

- Job safety in Debug builds has gaps: a write through a `ref` from `GetComponent<T>` or a raw column pointer counts as a
  read (use `GetComponentForWrite<T>` for a checked write), and the job-callable `ComponentType` overloads are not
  checked.
- Bulk add, remove and destroy on a query that filters rows (enabled bits, change filters) move the passing rows in one
  pass per archetype. Adds of chunk components, removes that end a destroyed entity's cleanup, and destroys of entities
  with cleanup components or linked groups still go one entity at a time.
- Untyped chunk jobs (`RunChunks`, `ScheduleParallel`, `GetChunk`) do not apply the enabled-state filter for you; read
  the mask ([Jobs](jobs.md#enabled-masks-in-chunk-jobs)). Typed chunk jobs and typed chunk loops do.
- A `DynamicBuffer<T>` handle becomes invalid when its entity changes archetype or the buffer grows. Debug builds catch
  a stale handle taken by entity (`GetBuffer`, `AddBuffer`, `BufferLookup`); handles from `ForEach` rows,
  `BufferAccessor` and singleton calls, and pointers from `AsPointer`, are not checked.
- A chunk component value belongs to its chunk, so when rows move between chunks an entity can end up with another
  chunk's value.
- Every shared component value an entity holds costs at least one chunk. Values are compared byte by byte.
- `Entity` values inside ordinary components are remapped by `Instantiate` only for types registered with
  `EntityReferences`. Blob assets are not reference counted.
- A save uses the machine's byte order; a mismatch is detected, not converted.

<!-- pager -->

---

Previous: [Getting started](getting-started.md) · [All pages](index.md) · Next: [Components](components.md)
