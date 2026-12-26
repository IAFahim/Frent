# Jobs

<!-- on-this-page -->
**On this page:**

- [Per-entity jobs](#per-entity-jobs)
- [Chunk jobs](#chunk-jobs)
- [Random access: lookups](#random-access-lookups)
- [Async jobs and dependencies](#async-jobs-and-dependencies)
- [Parallel for over plain data](#parallel-for-over-plain-data)
- [Generated per-entity jobs](#generated-per-entity-jobs)
- [Typed chunk jobs](#typed-chunk-jobs)
<!-- /on-this-page -->

A job is a struct with an `Execute` method. You hand it to a query, and the query calls `Execute` for each entity or for
each chunk, on the calling thread, on several threads, or on the thread pool while you go on.

| | Calling thread | Every core, blocks | Thread pool, returns a `JobHandle` |
|---|---|---|---|
| Per entity, `IForEach<...>` | `query.ForEach<TJob, T...>(ref job)` | `query.ScheduleParallelForEach<TJob, T...>(job)` | `query.ScheduleForEach<TJob, T...>(job)` |
| Per entity with the `Entity`, `IForEachWithEntity<...>` | `ForEachWithEntity` | `ScheduleParallelForEachWithEntity` | `ScheduleForEachWithEntity` |
| Per chunk, `IChunkJob` | `query.RunChunks(ref job)` | `query.ScheduleParallel(job)` | `query.Schedule(job, access, dependsOn)` |
| A range of indices, `IParallelForJob` | | `NativeJobs.ParallelFor(ref job, count)` | `NativeJobs.Schedule(job, count, dependsOn)`, `world.ScheduleParallelFor(...)` |
| Generated, `IJobEntity` | `job.Run(world)` | `job.ScheduleParallel(query)` | through `Prepare` and `query.Schedule` |

The blocking and async calls take an optional `ScheduleOptions`, for example `ScheduleOptions.Threads(2)`. By default a
call splits work only when there is enough of it (16 Ki entities per thread), so a small query stays on the calling
thread.

Each thread works on its own copy of the job struct, so fields changed in `Execute` are only carried back by the
calling-thread variants (`ForEach(ref job)`, `RunChunks(ref job)`, `Run`).

## Per-entity jobs

<!-- snippet: Jobs.cs#blocking -->
```csharp
var move = new Move { Dt = 1 / 60f };
moving.ForEach<Move, Position, Velocity>(ref move);                 // this thread
moving.ScheduleParallelForEach<Move, Position, Velocity>(move);     // every core, blocks
moving.ScheduleParallelForEach<Move, Position, Velocity>(move, ScheduleOptions.Threads(2));

var chunks = new MoveChunks
{
    Position = ComponentType<Position>.Value,
    Velocity = ComponentType<Velocity>.Value,
    Dt = 1 / 60f,
    Version = world.GlobalVersion,
};
moving.RunChunks(ref chunks);       // this thread, one call per chunk
moving.ScheduleParallel(chunks);    // every core, one chunk at a time, blocks
```

`ForEach` and its variants:

- pass each component by `ref`, up to six types;
- skip rows whose enableable components are disabled;
- mark the columns they pass as changed;
- take a `DynamicBuffer<T>` in the type list for a buffer element type.

## Chunk jobs

An `IChunkJob` gets one `ChunkView` per call and works on raw column pointers. It is the fastest loop and the one to
use when you need the chunk itself: chunk components, shared values, the enabled mask, buffers through
`GetBufferAccessor`, or one decision per chunk.

<!-- snippet: Jobs.cs#chunk-job -->
```csharp
public unsafe struct MoveChunks : IChunkJob
{
    // Read ComponentType<T>.Value once on the main thread and pass it in, which saves a lookup per chunk.
    public ComponentType Position, Velocity;
    public float Dt;
    public uint Version;

    public void Execute(in ChunkView chunk, int chunkIndexInQuery)
    {
        Position* p = chunk.GetComponents<Position>(Position);
        Velocity* v = chunk.GetComponents<Velocity>(Velocity);
        for (int i = 0; i < chunk.Count; i++)
        {
            p[i].X += v[i].X * Dt;
            p[i].Y += v[i].Y * Dt;
        }
        chunk.MarkChanged(Position, Version);   // raw pointer writes do not mark the column
    }
}
```

- `ComponentType<T>.Value` works inside a job too, as Burst code in Unity as well. A field that holds it is a little faster.
- A pointer write does not mark the column. Call `chunk.MarkChanged(type, version)` with a version you captured on the
  main thread.
- `chunkIndexInQuery` is the chunk's index in the query's flat chunk list. It is the same whatever the number of
  threads, which makes it the right sort key for command buffers.
- `chunk.ThreadIndex` is the index of the thread running the chunk, for `ParallelWriter.ForThread`.

### Enabled masks in chunk jobs

A chunk job gets whole chunks, including rows whose enableable components the query would skip. Ask the chunk for the
query's row mask:

<!-- snippet: Jobs.cs#masked-job -->
```csharp
public unsafe struct CountAlive : IChunkJob
{
    public int* Total;   // shared result, added atomically

    public void Execute(in ChunkView chunk, int chunkIndexInQuery)
    {
        ulong* mask = stackalloc ulong[ChunkView.EnabledMaskWords];
        bool useMask = chunk.GetEnabledMask(mask);   // false: every row passes and no mask was written
        var rows = new ChunkEntityEnumerator(useMask, mask, chunk.Count);
        int passing = 0;
        while (rows.NextRun(out int start, out int end))
            passing += end - start;                  // rows [start, end) pass the query
        Interlocked.Add(ref *Total, passing);
    }
}
```

<!-- snippet: Jobs.cs#masked-use -->
```csharp
int total = 0;
var count = new CountAlive { Total = &total };
world.Query().With<Alive>().Build().ScheduleParallel(count);
// total is 750: chunk jobs see every row and filter with the mask themselves.
```

`GetEnabledMask` returns `false` when every row passes; it then writes no mask and the enumerator yields one run.

## Random access: lookups

A job that needs another entity's component uses a `ComponentLookup<T>`, created on the main thread. Create it with
`readOnly: true` when the job only reads; in a Debug build a write through a read-only lookup throws.

<!-- snippet: Jobs.cs#lookup-job -->
```csharp
public struct ChaseTarget : IForEach<Position, Target>
{
    public ComponentLookup<Position> Positions;   // created read-only on the main thread

    public void Execute(ref Position p, ref Target t)
    {
        if (Positions.TryGetComponent(t.Value, out Position goal))
            p.X += (goal.X - p.X) * 0.1f;
    }
}
```

<!-- snippet: Jobs.cs#lookup-use -->
```csharp
var chase = new ChaseTarget { Positions = world.GetComponentLookup<Position>(readOnly: true) };
world.Query().With<Position>().With<Target>().Build()
    .ScheduleParallelForEach<ChaseTarget, Position, Target>(chase);
```

`BufferLookup<T>` does the same for dynamic buffers. Lookups can also read and set enabled bits.

## Async jobs and dependencies

The `Schedule*` calls return a `JobHandle` at once and run the job on the thread pool. The world records what each job
reads and writes. A later job that writes a type an earlier job reads or writes, or reads a type an earlier job writes,
waits for it without you passing a handle.

<!-- snippet: Jobs.cs#reap-job -->
```csharp
public unsafe struct Reap : IChunkJob
{
    public EntityCommandBuffer.ParallelWriter Writer;
    public ComponentType Health;

    public void Execute(in ChunkView chunk, int chunkIndexInQuery)
    {
        EntityCommandBuffer.ParallelWriter w = Writer.ForThread(chunk.ThreadIndex);   // no atomics
        Health* h = chunk.GetComponents<Health>(Health);
        for (int i = 0; i < chunk.Count; i++)
            if (h[i].Value <= 0)
                w.DestroyEntity(chunkIndexInQuery, chunk.Entities[i]);   // sort key: the chunk index
    }
}
```

<!-- snippet: Jobs.cs#async -->
```csharp
// Each Schedule call returns at once. The world knows what each job reads and writes.
JobHandle move = moving.ScheduleForEach<Move, Position, Velocity>(new Move { Dt = 0.1f });
JobHandle damp = moving.ScheduleForEach<Damp, Velocity>(new Damp());   // waits for move by itself
JobHandle reap = living.Schedule(
    new Reap { Writer = ecb.AsParallelWriter(), Health = ComponentType<Health>.Value },
    ComponentAccess.Read<Health>());                                    // may run next to both

world.CreateEntity(new Target());   // another archetype: waits for no job

JobHandle.CombineDependencies(damp, reap).Complete();
ecb.Playback(ref world);            // complete the jobs that record into a buffer first
world.CompleteAllJobs();            // end of frame: wait for the rest, rethrow their exceptions
```

- `ScheduleForEach` declares the query's types as reads and the job's `T1...` as writes. A chunk job declares its access
  with a `ComponentAccess`: `Read<T>()`, `Write<T>()`, `FromQuery(desc)`, combined with `AndRead`, `AndWrite` or `|`.
  An empty access set means "touches everything".
- Types you reach through a `ComponentLookup<T>` are invisible to the query. Add them to the access set.
- `handle.Complete()` runs the job here if no thread has started it, or waits for it, then rethrows its exceptions in an
  `AggregateException`. `JobHandle.CombineDependencies` joins handles.
- Structural changes complete only the jobs whose types meet the archetypes being changed. Jobs on other archetypes keep
  running.
- The main-thread calls `GetComponent`, `SetComponent`, `ForEach` and the blocking parallel calls do not wait for async
  jobs. Complete the jobs that write what you are about to read:

<!-- snippet: Jobs.cs#complete-some -->
```csharp
JobHandle move = moving.ScheduleForEach<Move, Position, Velocity>(new Move { Dt = 0.1f });

// Before reading Position on the main thread, finish only the jobs that write it.
world.CompleteJobs(ComponentAccess.Read<Position>());
float x = world.GetComponent<Position>(some).X;
```

- Complete every job that records into a command buffer before you play the buffer back.
- `world.CompleteAllJobs()` waits for everything and rethrows exceptions nobody observed. `Dispose` does it too.
- An empty async job costs about a microsecond end to end, so give each job tens of microseconds of work at least.

## Parallel for over plain data

`IParallelForJob` runs over a range of indices in batches, with no world involved:

<!-- snippet: Jobs.cs#parallel-for -->
```csharp
public unsafe struct Square : IParallelForJob
{
    public float* Values;

    public void Execute(int start, int end, int threadIndex)
    {
        for (int i = start; i < end; i++)
            Values[i] *= Values[i];
    }
}
```

<!-- snippet: Jobs.cs#parallel-for-use -->
```csharp
float[] values = new float[100_000];
for (int i = 0; i < values.Length; i++) values[i] = i;
fixed (float* p = values)
{
    var square = new Square { Values = p };
    NativeJobs.ParallelFor(ref square, values.Length);   // blocks; no world involved
}
```

## Generated per-entity jobs

With the [source generator](installation.md#the-source-generator) referenced, a `partial struct`
that implements `IJobEntity` and has one `Execute` method becomes a chunk job. It is not limited to six component
types, and it knows from the signature which columns it reads and which it writes.

<!-- snippet: JobEntity.cs#generated-job -->
```csharp
[WithAll(typeof(Ship))]      // extra query types: WithAll, WithNone, WithAny, WithDisabled, WithPresent, WithOptions
[WithNone(typeof(Frozen))]
public partial struct Fly : IJobEntity
{
    public float Dt;
    public EntityCommandBuffer.ParallelWriter Commands;

    // ref = read and write, in = read only. The generator builds the query from this signature.
    void Execute(Entity ship, ref Position p, in Velocity v, DynamicBuffer<Trail> trail,
                 [ChunkIndexInQuery] int sortKey)
    {
        trail.Add(new Trail { X = p.X, Y = p.Y });
        p.X += v.X * Dt;
        p.Y += v.Y * Dt;
        if (p.X > 1000)
            Commands.DestroyEntity(sortKey, ship);
    }
}
```

<!-- snippet: JobEntity.cs#generated-use -->
```csharp
var fly = new Fly { Dt = 1, Commands = ecb.AsParallelWriter() };

fly.Run(world);                              // this thread; the query comes from the signature
fly.ScheduleParallel(Fly.CreateQuery(world)); // every core, one chunk at a time, blocks
ecb.Playback(ref world);

QueryDesc query = Fly.GetQueryDesc();        // Position, Velocity, Trail, Ship; not Frozen
SystemDesc access = Fly.GetSystemDesc();     // writes Position and Trail, reads the rest
```

| `Execute` parameter | Meaning |
|---|---|
| `ref T` | component, read and write; the column is marked changed |
| `in T` | component, read only |
| `DynamicBuffer<T>` or `ref DynamicBuffer<T>` | the entity's buffer, read and write |
| `in DynamicBuffer<T>` | the buffer, declared read-only |
| `Entity` | the entity |
| `[EntityIndexInQuery] int` | 0 to n-1 over the entities that pass the query, the same serially and in parallel |
| `[ChunkIndexInQuery] int` | the chunk's index in the query: a command-buffer sort key |
| `[EntityIndexInChunk] int` | the row in the chunk |

The generator adds these members to the struct:

- `GetQueryDesc()`, `CreateQuery(world)` and `GetSystemDesc()` (reads every query type, writes `ref` components and
  buffers not passed by `in`).
- `Run(world)` or `Run(query)`: the calling thread, with field changes copied back.
- `ScheduleParallel(world)` or `ScheduleParallel(query)`, with optional `ScheduleOptions`: every core, blocks.
  In Unity, `Run`, `Schedule` and `ScheduleParallel` use Unity's job system and return its `JobHandle`
  ([Unity](unity.md#scheduling-jobs)).
- `Prepare(query)`: returns a nested `ChunkJob : IChunkJob` with the component types and world version captured, for
  `query.RunChunks` or `query.Schedule`. A job with an `[EntityIndexInQuery]`
  parameter has `Prepare(query, int* entityIndexBases)` instead, with room for `query.UpdateChunkCache() + 1` ints.

Generated jobs run within a few percent of hand-written loops ([Performance](performance.md#generated-jobs)). They have
no change filters yet. A job cannot declare members named `Run`, `ScheduleParallel`, `Prepare`, `GetQueryDesc`,
`CreateQuery`, `GetSystemDesc` or `ChunkJob`, and record structs are not supported.

Diagnostics (all errors except FNJE016 and FNJE017):

| Id | Problem |
|---|---|
| FNJE001 | the job struct is not `partial` |
| FNJE002 | the job is generic, or nested in a generic type |
| FNJE003 | a type that contains the job is not `partial` |
| FNJE004, FNJE005 | not exactly one instance `Execute`, or it returns a value, is generic or takes no parameter |
| FNJE006 | a parameter or buffer element type is managed |
| FNJE007 | an unsupported parameter (`out`, `params`, a pointer, `ref Entity`, a plain `int` without an index attribute, ...) |
| FNJE008 | a component passed by value; use `ref` or `in` |
| FNJE009 | a tag as a parameter; use `[WithAll(typeof(T))]` |
| FNJE010 | the same component type twice |
| FNJE011 | a `[With...]` attribute lists a managed type |
| FNJE012 | a parameter type is also in `[WithNone]` or `[WithAny]` |
| FNJE013 | more than 16 types in one query list |
| FNJE014 | a `readonly struct` or `ref struct` job |
| FNJE015 | the project does not allow unsafe code |
| FNJE016 (warning) | a job field of a managed type: runs on .NET, but not under Burst |
| FNJE017 (warning) | in Unity only: the job is private, so Unity cannot find it |

## Typed chunk jobs

With a [typed query](queries.md#typed-queries), a chunk job implements `IChunkJob<T1, ...>` and gets a `ChunkRun` with spans
instead of pointers. The query has already captured the types, applied the enabled mask and marked the written columns:

<!-- snippet: TypedQueries.cs#typed-chunk-job -->
```csharp
public struct MoveRuns : IChunkJob<Position, Velocity>
{
    public float Dt;

    // The query captured the types, applied the enabled mask and marks the written columns.
    public void Execute(in ChunkRun<Position, Velocity> run, int chunkIndexInQuery)
    {
        var (pos, vel) = run;   // Span<Position>, Span<Velocity> of equal length
        for (int i = 0; i < pos.Length; i++)
        {
            pos[i].X += vel[i].X * Dt;
            pos[i].Y += vel[i].Y * Dt;
        }
    }
}
```

<!-- snippet: TypedQueries.cs#typed-jobs -->
```csharp
NativeQuery<Position, Velocity> moving = world.Query<Position, Velocity>()
    .ReadOnly<Velocity>()   // runs leave Velocity's change version alone; ScheduleChunks reads it
    .Build();

moving.RunChunks(new MoveRuns { Dt = 1 });                    // this thread
moving.ScheduleParallelChunks(new MoveRuns { Dt = 1 });       // every core, blocks
JobHandle h = moving.ScheduleChunks(new MoveRuns { Dt = 1 }); // async, tracked by the world
h.Complete();
```

`ReadOnly<T>()` on the builder declares a type as read-only: chunk runs do not mark its column changed, and
`ScheduleChunks` declares it as a read, so jobs that only read it can run side by side.

<!-- pager -->

---

Previous: [Queries](queries.md) · [All pages](index.md) · Next: [Command buffers](command-buffers.md)
