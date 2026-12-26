# Rules Frent.Native keeps for Unity

Unity runs Frent.Native's `netstandard2.1` code as Burst code, in jobs and on the main thread. Changes to the core have to
keep these rules.

**Burst-callable code** is everything that a job or a `[BurstCompile]` method on the main thread may reach: all of
`NativeWorld`, `NativeQuery`, `QueryBuilder`, `EntityCommandBuffer`, `ComponentLookup<T>`, `BufferLookup<T>`, `DynamicBuffer<T>`
and `ChunkView`, and the generated chunk loops. Not part of it: creating, disposing, saving and loading a world, the loops
and jobs on .NET threads (`query.ForEach`, `query.Schedule...`, `SystemScheduler`), and registration.

1. It never refers to `NativeAllocator.Default`, `Marshal`, `NativeMemory`, `Stopwatch`, `ThreadPool`, `SpinWait`, `lock`,
   `catch`, arrays or string formatting, not even in a branch that never runs. Burst compiles the whole call graph.
2. Its exceptions have constant messages. A message with a name in it is thrown from a `[BurstDiscard]` method that is
   called just before.
3. It reads no managed static. What the process shares is in `SharedState`; the build for Unity (`FrentBurst=true`) keeps that,
   and the value of `ComponentType<T>.Value`, in a Burst `SharedStatic`.
4. Code with a managed half is split: a `[BurstDiscard]` method does the work and sets `ref bool managed`. When it did not,
   Burst is calling, and a function pointer in `SharedState` reaches the managed code instead (`HostSync.Complete`,
   `EntityReferences.CopyOffsets`). Only the main thread may do that.
5. Code that jobs reach fills no lazy cache. `NativeQuery.GetChunk` only reads the flat chunk list, which `UpdateChunkCache`
   rebuilds on the main thread and leaves alone when the structure did not change.
6. All memory goes through the world's `NativeAllocator`, and every `Free` passes the size and alignment of its
   `Allocate`. Only the main thread asks for 2 MiB alignment.
7. `NativeQuery`, `NativeWorld`, `EntityCommandBuffer` and `ComponentLookup<T>` are handles: a copy means the same thing.

`BurstReachTests` walks the calls of the DLL in `Runtime/Plugins` and names what breaks rules 1 and 3, without Unity.

**The main thread** tells Unity's side before it touches a world that jobs may be using. `HostJobSystem` is that
connection: beside each of the core's own safety checks for the main thread stands a `HostSync` call. A new main-thread
API that reads or writes components, or changes the structure, needs one too (`HostJobSystemTests` covers them).

## Open

- Unity refuses a job struct with raw pointer fields unless they carry `[NativeDisableUnsafePtrRestriction]`. Frent's own
  wrappers hide the user's job struct from that check. A hand-written Unity `IJob` with a `ComponentLookup<T>` field has
  to put the attribute on it.
- `FrentSystemGroup` uses the core's `SystemScheduler` for its dependency graph only.
