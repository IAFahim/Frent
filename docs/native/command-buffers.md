# Command buffers

<!-- on-this-page -->
**On this page:**

- [On the main thread](#on-the-main-thread)
- [From jobs](#from-jobs)
- [What playback does](#what-playback-does)
- [By query and whole buffers](#by-query-and-whole-buffers)
- [Playback cost](#playback-cost)
<!-- /on-this-page -->

An `EntityCommandBuffer` records structural changes (create, destroy, add, remove, set, enable, append, instantiate) and
applies them later, on the main thread, with `Playback`. Use one whenever the change is decided inside a loop over a
query or inside a job, where changing the world directly is not allowed.

## On the main thread

<!-- snippet: CommandBuffers.cs#record -->
```csharp
EntityCommandBuffer ecb = world.CreateCommandBuffer();

Archetype bullet = world.GetOrCreateArchetype(ComponentType<Position>.Value);
Entity shot = ecb.CreateEntity(bullet);           // a deferred entity: usable by later commands
ecb.SetComponent(shot, new Position { X = 3 });
ecb.AddComponent(shot, new Health { Value = 1 });

ecb.SetComponentEnabled<Burning>(target, false);
ecb.AppendToBuffer(target, new Hit { Damage = 2 });
ecb.DestroyEntity(old);

ecb.Playback(ref world);   // main thread; the buffer is empty afterwards and can be reused
ecb.Dispose();
```

- `world.CreateCommandBuffer()` uses the world's allocator; `EntityCommandBuffer.Create(allocator)` takes another.
- `ecb.CreateEntity(archetype)` and `ecb.Instantiate(prefab)` return a *deferred* entity. Later commands in the same
  buffer can use it; playback turns it into a real one.
- `Playback(ref world)` applies the commands and empties the buffer, which keeps its memory for the next frame.
  `Dispose` frees it.
- `IsEmpty` and `CountCommands()` tell you whether there is anything to play back.

The buffer can also add, set and remove shared and chunk components, add a dynamic buffer, and append to one.

## From jobs

`AsParallelWriter()` gives a writer that any thread can use. Every call takes a *sort key* first:

<!-- snippet: CommandBuffers.cs#spawn-job -->
```csharp
public struct SpawnDebris : IParallelForJob
{
    public EntityCommandBuffer.ParallelWriter Writer;
    public Archetype Debris;
    public ComponentType Position;

    public void Execute(int start, int end, int threadIndex)
    {
        EntityCommandBuffer.ParallelWriter w = Writer.ForThread(threadIndex);
        for (int i = start; i < end; i++)
        {
            Entity piece = w.CreateEntity(i, Debris);                    // sort key: the item index
            w.SetComponent(i, piece, Position, new Position { X = i });  // ComponentType overloads work in Burst
        }
    }
}
```

<!-- snippet: CommandBuffers.cs#parallel -->
```csharp
EntityCommandBuffer ecb = world.CreateCommandBuffer();
var spawn = new SpawnDebris
{
    Writer = ecb.AsParallelWriter(),
    Debris = world.GetOrCreateArchetype(ComponentType<Position>.Value),
    Position = ComponentType<Position>.Value,
};
NativeJobs.ParallelFor(ref spawn, 10_000);
ecb.Playback(ref world);   // the same result whatever the number of threads
ecb.Dispose();
```

- **Sort keys make playback deterministic.** Commands recorded on the main thread play first, then the parallel ones
  sorted by sort key, keeping the recording order inside one key. Use one key per chunk (`chunkIndexInQuery`) or per
  item index, so that only one thread records each key. The result is then the same whatever the number of threads.
- **`ForThread(threadIndex)`** binds the writer to the thread's own buffer, which needs no atomic operations. Pass
  `chunk.ThreadIndex` in a chunk job or the `threadIndex` argument of an `IParallelForJob`. An index outside
  `0..ThreadSlotCount-1` gives an unbound writer that still works.
- **Use the `ComponentType` overloads in jobs.** The generic overloads read `ComponentType<T>.Value`, a static field
  that job code (and Burst) must not read.
- **Complete first.** Every job that records into a buffer must be complete before you call `Playback`.

## What playback does

Playback groups the commands of each entity, so an entity that gains three components moves to its final archetype
once. A buffer that only sets values takes a fast path without grouping.

The [Systems](systems.md) page shows buffers that a system gets for free and buffers played back at a named point in
the frame.

## By query and whole buffers

A command buffer also takes a query in place of an entity, and can set or clear a whole dynamic buffer. Both the buffer
and its parallel writer have the buffer commands. `SetBuffer` stores the elements as one block, and playback sizes the
buffer once.

<!-- snippet: QueryCommands.cs#by-query -->
```csharp
EntityCommandBuffer ecb = world.CreateCommandBuffer();

// The query is read now, filters included: one command per entity that matches at this call.
ecb.SetComponentEnabled<Alive>(positioned, false);
ecb.AddComponent<Doomed>(positioned);
ecb.SetComponent(positioned, new Position { X = -1 });

ecb.ClearBuffer<Hit>(one);
ecb.SetBuffer<Hit>(one, stackalloc Hit[] { new Hit { Damage = 3 }, new Hit { Damage = 4 } });

ecb.Playback(ref world);
ecb.DestroyEntity(world.Query().With<Doomed>().Build());
ecb.Playback(ref world);
ecb.Dispose();
```

A query command reads the query when you record it, filters included, and records one command per entity that matches
at that moment. Entities that start to match before playback are not included.

## Playback cost

Commands written with a sort key from the parallel writer are stored in runs that record their own count and length,
so playback jumps from run to run, and a buffer of only `SetComponent` commands applies them straight from the runs. On
the benchmark machine, recording and playing back took 10.0 ns per command through per-thread writers and 18.7 ns
through one shared writer ([Performance](performance.md#hardware-level-speedups)).

<!-- pager -->

---

Previous: [Jobs](jobs.md) · [All pages](index.md) · Next: [Systems](systems.md)
