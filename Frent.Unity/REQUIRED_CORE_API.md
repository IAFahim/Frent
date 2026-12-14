# What Frent.Unity needs from Frent.Native

The Unity glue in `com.frent.native/Runtime` calls the Frent.Native API below. Every signature here is one the glue
compiles against.

Status, read from the Frent.Native working tree on branch `unmanaged-core` on 2026-12-14: every required signature
exists, and `CompileCheck/build.sh real` builds the glue, its tests and its sample against a copy of that tree for
netstandard2.1. The core was being written while this was checked, so rerun `build.sh real` after it lands.

| Item | Needed for | In the core |
|---|---|---|
| A1 `UpdateChunkCache` / `GetChunk` | chunk-indexed `IJobParallelFor` | yes (`Query.cs`) |
| A2 `NativeAllocator` | Burst-safe allocation inside jobs | yes (`NativeAllocator.cs`) |
| A3 `NativeWorld.Create(int, NativeAllocator)` | worlds that allocate through Unity | yes (`NativeWorld.cs`) |
| A4 `ParallelWriter` with `sortKey` and `ComponentType` | command buffers from Burst jobs | yes (`EntityCommandBuffer.cs`) |
| A5 command buffers are handles | `FrentWorldBehaviour` sync point | yes (holds `EcbData*`) |
| B1-B4 rules for job-callable code | Burst compiles the jobs | met today, keep them |
| C1 integer address fields | user-written Unity jobs holding Frent handles | no, optional |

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
`NativeQuery` into a native block, and run an `IJobParallelFor` of that length whose `Execute(i)` calls `GetChunk(i)`.
The glue depends on these properties:

- `GetChunk` only reads: it never refreshes a cache or writes anything another thread could read.
- The order is deterministic (archetype order, then chunk order), so `i` is a stable `sortKey` for command buffers.
- Copies of a `NativeQuery` share one cache (the struct is a handle).
- The flat list is only rebuilt by a main-thread call after a structural change. The glue's rule for users: complete
  every job before any structural change. `FrentWorldBehaviour` does this at its sync point.

### A2. A pluggable allocator

```csharp
public unsafe struct NativeAllocator
{
    public delegate* unmanaged[Cdecl]<nuint, nuint, void*> Allocate;     // size, alignment (power of two up to 64)
    public delegate* unmanaged[Cdecl]<void*, nuint, nuint, void> Free;   // pointer, size, alignment
}
```

`FrentUnityAllocator` fills both with Burst function pointers (`BurstCompiler.CompileFunctionPointer`) over
`UnsafeUtility.Malloc/Free(..., Allocator.Persistent)`. Burst cannot compile `Marshal.AllocHGlobal` or `NativeMemory`, and
a Linux CoreCLR Editor silently runs any job whose call graph reaches them as managed code. Command buffer growth
happens inside jobs, so it must go through these pointers.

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
  and appends under that lane's spin lock). Unity hands a job its thread index only through its own attribute, which the
  core cannot see. Optional: `ParallelWriter.ForThread(int threadIndex)` (now a `readonly struct` method) binds the
  writer to a per-thread buffer with no atomics; a Unity job may pass its `[NativeSetThreadIndex]` value when it is below
  `EntityCommandBuffer.ThreadSlotCount` (128); any other value gives the unbound writer. Use one kind of writer per key.
- The `ComponentType` argument is needed because `ComponentType<T>.Value` is main-thread only (DESIGN rule 4) and Burst
  cannot read that static. The core also has `AddComponent<T>(sortKey, e, value)`, `SetComponent<T>(sortKey, e, value)`
  and `RemoveComponent<T>(sortKey, e)`, which read the static: they are .NET-only and must not be used in Unity jobs.
  Consider naming them so that a Unity user cannot pick them by accident (for example an `...Managed` suffix), or
  marking them with an attribute that the README can point at.

### A5. Command buffers are handles

Copies of an `EntityCommandBuffer` and of its `ParallelWriter` share one native buffer: `Playback` on any copy plays it
back, and exactly one `Dispose` frees it. `FrentWorldBehaviour` keeps a copy in a list, plays that copy back at its sync
point and disposes it, while user code writes through its own copy and never disposes it.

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
