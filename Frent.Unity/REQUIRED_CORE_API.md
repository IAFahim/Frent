# What Frent.Unity needs from Frent.Native

The Unity glue in `com.frent.native/Runtime` calls the Frent.Native API below. Every signature here is one the glue
compiles against.

Status, read from the Frent.Native working tree on branch `unmanaged-core` (worktree branch `wave3-unity-safety`) on
2026-12-14: every signature in sections A and E exists, and `CompileCheck/build.sh real` builds the glue, its tests and
its samples against a copy of that tree for netstandard2.1, with and without `ENABLE_UNITY_COLLECTIONS_CHECKS`.
Section D lists hooks the job-safety glue would use if the core had them; the glue works without them, with the gaps
written there. Other work on the core was in progress while this was checked (enableable and buffer components), so
rerun `build.sh real` after it lands.

| Item | Needed for | In the core |
|---|---|---|
| A1 `UpdateChunkCache` / `GetChunk` | chunk-indexed `IJobParallelFor` | yes (`Query.cs`) |
| A2 `NativeAllocator` | Burst-safe allocation inside jobs | yes (`NativeAllocator.cs`) |
| A3 `NativeWorld.Create(int, NativeAllocator)` | worlds that allocate through Unity | yes (`NativeWorld.cs`) |
| A4 `ParallelWriter` with `sortKey`, `ComponentType`, `ForThread` | command buffers from Burst jobs | yes (`EntityCommandBuffer.cs`) |
| A5 command buffers are handles | `FrentWorldBehaviour` sync point | yes (holds `EcbData*`) |
| A6 `ChunkView.ThreadIndex` (settable field), `ChunkEntities` | Unity worker index for `ForThread` | yes (`ChunkView.cs`) |
| B1-B5 rules for job-callable code | Burst compiles the jobs | met today, keep them |
| C1 integer address fields | user-written Unity jobs holding Frent handles | no, optional |
| D1 structural-change hook | catch every structural change while a job runs | no, requested |
| D2 `NativeQuery.World` | drop the `world` argument of the schedule extensions, or check it | no, requested |
| D3 public `StructureVersion` | exact (not count-based) detection of structural changes | no, requested |
| D4 world identity | the safety registry's key | no, requested (glue uses `EmptyArchetype`) |
| D5 dependency graph without command buffers | `FrentSystemGroup` | no, optional |
| E1-E3 members the safety and systems glue reads | job safety, `FrentSystemGroup` | yes |

## A. API the glue calls

### A1. A chunk list a job can index

```csharp
public unsafe partial struct NativeQuery
{
    public readonly int UpdateChunkCache();                       // main thread: rebuilds the flat chunk list, returns its length
    public readonly int CachedChunkCount { get; }                 // job-callable
    public readonly ChunkView GetChunk(int chunkIndexInQuery);     // job-callable, valid until the next structural change
}
```

`ScheduleBurst`, `RunBurst` and every `ScheduleForEach*` call `UpdateChunkCache()` once when they schedule, copy the
`NativeQuery` as bytes into the wrapper struct (or a native block for a large job struct), and run an `IJobParallelFor`
over batches of consecutive chunks whose `Execute(batch)` calls `GetChunk(i)` for each chunk `i` of the batch.
`ScheduleBurstSingleThreaded` and `RunBurstSingleThreaded` do the same with one `IJob` that loops `i` from 0 to that
length. The glue depends on these properties:

- `GetChunk` only reads: it never refreshes a cache or writes anything another thread could read.
- The order is deterministic (archetype order, then chunk order), so `i` is a stable `sortKey` for command buffers.
- Copies of a `NativeQuery` share one cache (the struct is a handle).
- The flat list is only rebuilt by a main-thread call after a structural change. The glue's rule for users: complete
  every job before any structural change. `FrentWorldBehaviour` does this at its sync point.

### A2. A pluggable allocator

```csharp
public unsafe struct NativeAllocator
{
    public delegate* unmanaged[Cdecl]<nuint, nuint, void*> Allocate;     // size, alignment (power of two: up to 64, or 2 MiB for slabs and big tables)
    public delegate* unmanaged[Cdecl]<void*, nuint, nuint, void> Free;   // pointer, size, alignment
}
```

`FrentUnityAllocator` fills both with Burst function pointers (`BurstCompiler.CompileFunctionPointer`) over
`UnsafeUtility.Malloc/Free(..., Allocator.Persistent)`. Burst cannot compile `Marshal.AllocHGlobal` or `NativeMemory`, and
a Linux CoreCLR Editor silently runs any job whose call graph reaches them as managed code. Command buffer growth
happens inside jobs, so it must go through these pointers.

With `FrentHugePages.On` the pair routes every request aligned to 2 MiB to `NativeAllocator.Default` (2 MiB-aligned,
`madvise(MADV_HUGEPAGE)` on Linux) and everything else to `UnsafeUtility.Malloc`, deciding a free by its alignment
alone. That relies on B7.

### A3. A world created with that allocator

```csharp
public static NativeWorld Create(int initialEntityCapacity, NativeAllocator allocator);
```

Called from `FrentUnityAllocator.CreateWorld`. Every allocation for the world, its archetypes, chunks, queries and every
`EntityCommandBuffer` from `CreateCommandBuffer()` must go through `allocator`. Today `CreateCommandBuffer()` passes
`_data->Allocator`, which satisfies this.

### A4. A parallel command buffer writer for Burst

```csharp
public struct ParallelWriter
{
    public readonly Entity CreateEntity(int sortKey, Archetype archetype);
    public readonly void DestroyEntity(int sortKey, Entity e);
    public readonly void AddComponent<T>(int sortKey, Entity e, ComponentType type, in T value) where T : unmanaged;
    public readonly void AddComponent(int sortKey, Entity e, ComponentType type);
    public readonly void RemoveComponent(int sortKey, Entity e, ComponentType type);
    public readonly void SetComponent<T>(int sortKey, Entity e, ComponentType type, in T value) where T : unmanaged;
}
```

- `sortKey` is the `chunkIndexInQuery` the glue passes to `IChunkJob.Execute`. Playback runs main-thread commands first,
  then parallel commands stable-sorted by `sortKey`. One chunk runs on one thread, so commands with one key keep their
  record order and playback does not depend on the worker count.
- Callable from any number of Unity worker threads with no thread index (the core picks one of 64 lanes from the key
  and appends under that lane's spin lock). `ParallelWriter` is a `readonly struct`; `ForThread(int threadIndex)` binds a
  copy to a per-thread buffer with no atomics, for indices below `EntityCommandBuffer.ThreadSlotCount` (128); any other
  value gives the unbound writer. The glue's `ChunkJobParallel` stores Unity's `[NativeSetThreadIndex]` value in
  `ChunkView.ThreadIndex` (A6), so a chunk job writes `Commands.ForThread(chunk.ThreadIndex)`. Use one kind of writer per
  key.
- The `ComponentType` argument is needed because `ComponentType<T>.Value` is main-thread only (DESIGN rule 4) and Burst
  cannot read that static. The core also has `AddComponent<T>(sortKey, e, value)`, `SetComponent<T>(sortKey, e, value)`
  and `RemoveComponent<T>(sortKey, e)`, which read the static: they are .NET-only and must not be used in Unity jobs.
  Consider naming them so that a Unity user cannot pick them by accident (for example an `...Managed` suffix), or
  marking them with an attribute that the README can point at.

### A5. Command buffers are handles

Copies of an `EntityCommandBuffer` and of its `ParallelWriter` share one native buffer: `Playback` on any copy plays it
back, and exactly one `Dispose` frees it. `FrentWorldBehaviour` keeps a copy in a list, plays that copy back at its sync
point and disposes it, while user code writes through its own copy and never disposes it.

### A6. The worker index on the chunk

```csharp
public unsafe struct ChunkView
{
    public int Count;
    public ChunkEntities Entities;   // Entities[row] -> Entity; Entities.Indices -> int*
    public int ThreadIndex;          // a plain field: the glue overwrites the -1 that GetChunk puts there
}
```

`ChunkJobParallel` writes Unity's worker index into the copy of the `ChunkView` it hands to `IChunkJob.Execute`. The
glue relies on `ThreadIndex` staying a writable field (not a get-only property) and on `GetChunk` returning a copy.

## B. Rules for job-callable code (Burst needs them; no API change)

The job-callable set: `ChunkView.*`, `NativeQuery.GetChunk`, `NativeQuery.CachedChunkCount`, `ComponentLookup<T>.*`,
`EntityCommandBuffer.ParallelWriter` (the `ComponentType` overloads), `NativeWorld.Exists`,
`NativeWorld.HasComponent(Entity, ComponentType)`, `NativeWorld.GetComponentPtr`.

- B1. Nothing reachable from that set may reference `NativeAllocator.Default`, `DefaultAllocatorImpl`, `Marshal`,
  `NativeMemory`, `Stopwatch`, `ThreadPool`, `lock`/`Monitor` or string formatting, not even in a branch that never runs,
  because Burst resolves the whole call graph of a job. Met today: only `NativeWorld.Create(int)` (main thread) uses
  `NativeAllocator.Default`, and command buffer growth uses the buffer's own allocator.
- B2. Throw helpers reachable from that set use constant strings. Met today: `ComponentLookup<T>` throws with constant
  messages. `WorldOps.ThrowDead` and `WorldOps.ThrowMissing` build interpolated messages. They are reached from
  `GetRecordChecked`, `NativeWorld.GetArchetype(Entity)`, typed `NativeWorld.GetComponent<T>`/`SetComponent<T>`, the
  structural `WorldOps` calls and command buffer playback, which are all main-thread paths. Keep them off the job-callable set.
- B3. No lazy cache is filled by a job-callable read (archetype add/remove edges, query match lists, type lookup growth).
  Met today by `GetChunk`, `ComponentLookup<T>` and the untyped `NativeWorld` reads.
- B4. `ComponentLookup<T>` reads the entity table through `WorldData*` on every access, so a lookup survives a table
  reallocation. Met today.
- B5. Unity loads the netstandard2.1 build. The net8/net10 builds use `Unsafe.InitBlockUnaligned` and
  `Buffer.MemoryCopy` in `Mem`; they are not for Unity.
- B6. `UpdateChunkCache` (main thread) writes nothing when no structural change happened since the last call. The
  glue calls it at every schedule, and with `FrentSystemGroup` a system often schedules on a query whose earlier job
  (same frame, other system) is still reading the flat chunk list through `GetChunk`. Met today: `WorldOps.UpdateChunkCache`
  returns early when `FlatStructureVersion == StructureVersion`, and `UpdateMatches` only appends archetypes created since
  the last call. Keep both.
- B7. Every `Free` passes the size and alignment that the block's `Allocate` used (slabs keep theirs in `ChunkSlab`;
  the entity table and the free stack recompute it from the same byte count; retired blocks keep theirs). Only the main
  thread asks for 2 MiB alignment. Met today and tested by `MemoryTests.EveryFreeMatchesTheSizeAndAlignmentOfItsAllocation`
  (a tracking allocator over 700,000 entities, trimmed and disposed). `NativeMemory.AlignedFree` and
  `UnsafeUtility.Free` ignore both arguments, so nothing else would catch a mismatch.

## C. Recommended (the glue works without it)

### C1. Integer address fields in public handle structs

Unity's job scheduler refuses a job struct that contains a raw pointer, `IntPtr` or `nint` field anywhere in its nested
fields ("... uses unsafe Pointers which is not allowed") unless the field carries Unity's
`[NativeDisableUnsafePtrRestriction]`, which Frent.Native cannot reference. `NativeWorld`, `NativeQuery`, `ChunkView`,
`ComponentLookup<T>` and `EntityCommandBuffer.ParallelWriter` all hold raw pointers.

The glue avoids this for its own wrappers: it copies the user's job struct and the query into one native block and keeps
only marked pointers in the Unity job struct. So a user job scheduled with `ScheduleBurst` or `ScheduleForEach` may hold
a `ComponentLookup<T>` or a `ParallelWriter`. A user who puts one of them into a hand-written Unity `IJob` gets the error
at schedule time. To allow that too, store the addresses in those structs as `ulong` fields and cast on use; Unity
accepts plain integers, and Burst and the JIT generate the same loads.

## D. Requested for job safety (the glue works without them)

`FrentJobSafety` gives every world a structural-change handle and one Unity `AtomicSafetyHandle` per component type.
The schedule extensions put the job's access on those handles, so Unity catches races between jobs. What the glue cannot
see is a structural change made directly on the core (`world.CreateEntity`, `AddComponent`, `Playback`, ...) while a job
runs: the core does not tell anyone. Today the glue checks at the structural changes it makes itself (sync point,
`FrentJobSafety.PlayBack`, `FrentJobSafety.DisposeWorld`, `FrentSystemGroup.Add`), at `FrentJobSafety.CheckStructuralChange`
calls in user code, and, best effort, at every schedule and check by comparing entity, archetype and chunk counts.

### D1. A structural-change hook

```csharp
public unsafe partial struct NativeWorld
{
    // Called on the calling (main) thread before every structural change of this world: create, destroy, add, remove
    // (per entity and bulk), command buffer playback, CreateQuery, TrimFreeChunks, Dispose. Return 0 to allow it; any
    // other value makes the core throw InvalidOperationException("Structural change refused: jobs that use this world
    // are still running.") before it touches anything. null (the default) costs one predictable branch.
    public void SetStructuralChangeGuard(delegate* unmanaged[Cdecl]<void*, int> guard, void* userData);
}
```

The glue's guard would run `AtomicSafetyHandle.CheckWriteAndThrow` on the world's structural handle inside a
try/catch, log Unity's own message (which names the running job) with `Debug.LogException`, and return 1. A return code,
not an exception through the function pointer, because an exception must not unwind through an unmanaged frame. The
core stores the pair in `WorldData`; it is main-thread only, so `ParallelWriter` and job-callable reads never call it.

### D2. `NativeQuery.World`

```csharp
public readonly NativeWorld World { get; }   // the world the query belongs to (the handle's _world)
```

Every schedule extension takes `in NativeWorld world` because a query cannot tell which world it belongs to. With D2
the glue either drops the argument or asserts that it matches, so that a job scheduled with the wrong world's safety
handles is caught.

### D3. A public structure version

```csharp
public readonly uint StructureVersion { get; }   // WorldData.StructureVersion: bumped by every structural change
```

The best-effort check in `FrentJobSafety` compares `EntityCount`, `ArchetypeCount`, `TotalChunkCount` and
`FreeChunkCount` taken when the last job was scheduled with the values at the next check, while jobs are still running.
A move of one entity to another archetype can leave all four unchanged; `StructureVersion` would not.

### D4. A world identity

```csharp
public readonly bool Equals(NativeWorld other);   // same WorldData*
public override int GetHashCode();                 // and IEquatable<NativeWorld>
```

The safety registry is keyed by `world.EmptyArchetype` (an `Archetype`, which already compares by pointer, and whose
`ArchetypeData` never moves while the world lives). It works, but says nothing about intent.

### D5. A dependency graph without per-system command buffers (optional)

`FrentSystemGroup` registers each system's `SystemDesc` in a `SystemScheduler` and reads `GetDependencies`; it never
calls `Run` or `Schedule`. `SystemScheduler.Add` still creates one `EntityCommandBuffer` per system (about 9 KiB of
slot headers each) that the Unity group does not use, since it keeps its own buffers for the end-of-frame playback. A
public `SystemGraph` builder (`Add(in SystemDesc)`, `GetDependencies`, `GetLevel`), or a scheduler constructor flag that
skips the buffers, would avoid that.

## E. Members the safety and systems glue reads

All exist today; `CompileCheck/FrentNativeContractStub/AlreadyInCore.cs` mirrors the ones DESIGN.md does not list.

- E1. Access sets: `NativeQuery.Desc`; `QueryDesc.AllCount/GetAll/AnyCount/GetAny`; `SystemDesc.ReadCount/GetRead/
  WriteCount/GetWrite/IsExclusive`, the builders `Read<T>()`, `Write<T>()`, `Exclusive()`, `After(SystemId)`;
  `ComponentType.GetManagedType(int)` (to name a component's safety handle after its type in Unity's messages).
- E2. World: `EmptyArchetype` (registry key, D4), `EntityCount`, `ArchetypeCount`, `TotalChunkCount`, `FreeChunkCount`
  (best-effort structure check, D3), `Allocator` (the systems graph allocates with the world's allocator).
- E3. Systems: `SystemScheduler(NativeAllocator)`, `Add<T>(T, in SystemDesc)` with a never-run `ISystem` node,
  `GetDependencies(SystemId)`, `Dispose()`; `SystemId.Index` equals the registration index.
