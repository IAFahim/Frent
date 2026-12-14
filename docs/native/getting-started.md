# Getting started

<!-- on-this-page -->
**On this page:**

- [Components](#components)
- [A job](#a-job)
- [A world, entities and a query](#a-world-entities-and-a-query)
- [Changing one entity](#changing-one-entity)
- [Parallel jobs and deferred changes](#parallel-jobs-and-deferred-changes)
- [Next](#next)
<!-- /on-this-page -->

This page builds a small program: a world, a few entities, a query and a job that moves them. Every sample on these
pages compiles and runs in `Frent.Native.Docs/Samples`.

## Components

A component is an `unmanaged` struct: no class, string or array fields. An empty struct is a tag: it costs no memory per
entity and only says which group an entity belongs to.

<!-- snippet: GettingStarted.cs#usings -->
```csharp
using Frent.Native;
```

<!-- snippet: GettingStarted.cs#components -->
```csharp
// Components are unmanaged structs. An empty struct is a tag and takes no space.
public struct Position { public float X, Y; }
public struct Velocity { public float X, Y; }
public struct Frozen { }
```

## A job

Work over many entities is a job struct. `IForEach<T1, T2>` runs `Execute` once for each entity of a query and hands it
the components by `ref`. Fields on the struct carry input in and results out.

<!-- snippet: GettingStarted.cs#move-job -->
```csharp
// A job that runs once per entity. Execute gets the components by ref.
public struct Move : IForEach<Position, Velocity>
{
    public float Dt;

    public void Execute(ref Position p, ref Velocity v)
    {
        p.X += v.X * Dt;
        p.Y += v.Y * Dt;
    }
}
```

## A world, entities and a query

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

- `NativeWorld.Create()` allocates the world in native memory. It is a handle: copies of the struct point at the same
  world. Call `Dispose` once when you are done, and do not use any copy after that.
- `CreateEntity` takes up to four components. To create an entity with more, add the rest with `AddComponent`, or create
  many at once from an [`Archetype`](queries.md#bulk-operations).
- `world.Query()` starts a `QueryBuilder`. `Build()` returns a `NativeQuery`; building the same description again returns
  the cached query, so building in a hot path is cheap but not free. Keep the query in a field.
- `ForEach<Move, Position, Velocity>(ref move)` runs on the calling thread. The type arguments name the job and the
  component types it takes, in order.

## Changing one entity

<!-- snippet: GettingStarted.cs#entity-life -->
```csharp
Entity e = world.CreateEntity(new Position { X = 1, Y = 2 });

world.AddComponent(e, new Velocity { X = 3 });      // moves e to the archetype {Position, Velocity}
ref Position p = ref world.GetComponent<Position>(e);
p.Y = 10;                                           // writes in place
world.SetComponent(e, new Velocity { X = 4 });      // writes and marks the column changed

bool hasVelocity = world.HasComponent<Velocity>(e); // true
world.RemoveComponent<Velocity>(e);

world.DestroyEntity(e);
bool alive = world.Exists(e);                       // false: the handle's version is stale now
```

Adding or removing a component is a *structural change*: the entity moves to the chunks of another archetype. A `ref`
you got from `GetComponent` before such a change points at the old place. Get it again afterwards.

`GetComponent` returns a `ref`, and writing through it does not mark the column changed. `SetComponent` does. This only
matters for [change filters](queries.md#change-filters).

## Parallel jobs and deferred changes

<!-- snippet: GettingStarted.cs#parallel-and-deferred -->
```csharp
// The same job on every core. The call returns when every entity was processed.
moving.ScheduleParallelForEach<Move, Position, Velocity>(new Move { Dt = 1 / 60f });

// Structural changes from inside a loop go through a command buffer.
EntityCommandBuffer ecb = world.CreateCommandBuffer();
foreach (ChunkView chunk in moving.GetChunkIterator())
    for (int row = 0; row < chunk.Count; row++)
        if (row % 2 == 0)
            ecb.DestroyEntity(chunk.Entities[row]);
ecb.Playback(ref world);                             // applies them, then empties the buffer
ecb.Dispose();
```

You cannot change the structure of the world while you iterate over it, and jobs on other threads cannot change it at
all. Record the change into an `EntityCommandBuffer` instead and play it back on the main thread when the loop is over.
[Command buffers](command-buffers.md) covers recording from parallel jobs.

## Next

- [Core concepts](concepts.md) explains what happens underneath.
- [Jobs](jobs.md) covers chunk jobs and jobs that run while the main thread goes on.
- [Systems](systems.md) organises jobs into a frame.

<!-- pager -->

---

Previous: [Installation](installation.md) · [All pages](index.md) · Next: [Core concepts](concepts.md)
