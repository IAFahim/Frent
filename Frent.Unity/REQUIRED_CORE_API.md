# Rules Frent.Native keeps for Unity

Unity runs Frent.Native's `netstandard2.1` code inside Burst jobs. Changes to the core have to keep these rules; the
tests in `com.frent.native` fail in Unity when one is broken, but nothing on .NET does.

**Job-callable code** is what a job may reach: `ChunkView`, `ChunkRun`, `NativeQuery.GetChunk` and `CachedChunkCount`,
`ComponentLookup<T>`, `BufferLookup<T>`, `DynamicBuffer<T>`, `EntityCommandBuffer.ParallelWriter` (the overloads with a
`ComponentType`), `NativeWorld.Exists`, `HasComponent(Entity, ComponentType)` and `GetComponentPtr`, and the generated
chunk loops.

1. It never refers to `NativeAllocator.Default`, `Marshal`, `NativeMemory`, `Stopwatch`, `ThreadPool`, `lock` or string
   formatting, not even in a branch that never runs. Burst compiles the whole call graph; on Linux a job that reaches one
   of them silently runs as managed code.
2. Its exceptions have constant messages.
3. It reads no managed static. `ComponentType<T>.Value` is one, so component types travel as fields.
4. It fills no lazy cache. `NativeQuery.GetChunk` only reads the flat chunk list, which `UpdateChunkCache` rebuilds on
   the main thread and leaves alone when the structure did not change.
5. All memory goes through the world's `NativeAllocator`, and every `Free` passes the size and alignment of its
   `Allocate`. Only the main thread asks for 2 MiB alignment.
6. `NativeQuery`, `NativeWorld`, `EntityCommandBuffer` and `ComponentLookup<T>` are handles: a copy means the same thing.

**The main thread** tells Unity's side before it touches a world that jobs may be using. `HostJobSystem` is that
connection: beside each of the core's own safety checks for the main thread stands a `HostSync` call. A new main-thread
API that reads or writes components, or changes the structure, needs one too (`HostJobSystemTests` covers them).

## Open

- Unity refuses a job struct with raw pointer fields unless they carry `[NativeDisableUnsafePtrRestriction]`. Frent's own
  wrappers hide the user's job struct from that check. A hand-written Unity `IJob` with a `ComponentLookup<T>` field has
  to put the attribute on it.
- The `EntityCommandBuffer.ParallelWriter` overloads without a `ComponentType` cannot run in Burst code (rule 3). The
  analyzer warns about them (FNU003).
- `FrentSystemGroup` uses the core's `SystemScheduler` for its dependency graph only.
