# Queries

<!-- on-this-page -->
**On this page:**

- [Building a query](#building-a-query)
- [Iterating](#iterating)
- [Change filters](#change-filters)
- [Shared component filters](#shared-component-filters)
- [Singletons](#singletons)
- [Bulk operations](#bulk-operations)
- [Typed queries](#typed-queries)
- [Entities of a query](#entities-of-a-query)
<!-- /on-this-page -->

A `NativeQuery` describes which entities you want, by component type, and finds every chunk that holds them. It keeps
its list of matching archetypes up to date as new archetypes appear.

## Building a query

<!-- snippet: Queries.cs#build -->
```csharp
NativeQuery movers = world.Query()
    .With<Position>().With<Velocity>()   // has both
    .WithAny<Ship>().WithAny<Asteroid>() // and at least one of these
    .Without<Frozen>()                   // and not this
    .Build();

// Building the same description again returns the cached query.
NativeQuery same = world.Query().With<Position>().With<Velocity>()
    .WithAny<Ship>().WithAny<Asteroid>().Without<Frozen>().Build();

int entities = movers.CalculateEntityCount();   // 1
int chunks = movers.CalculateChunkCount();
bool empty = movers.IsEmpty;
```

| Builder call | Matches entities that |
|---|---|
| `With<T>()` | have `T` (and, if `T` is enableable, have it enabled) |
| `WithAny<T>()` | have at least one of the `WithAny` types |
| `Without<T>()` | do not have `T`, or have it disabled |
| `WithDisabled<T>()` | have `T` disabled |
| `WithPresent<T>()` | have `T`, enabled or not |
| `WithChangeFilter<T>()` | have `T`, in chunks whose `T` column changed ([below](#change-filters)) |
| `WithChunkComponent<T>()` | have the chunk component `T` |
| `WithSharedComponent<T>()` | have the shared component `T` |
| `WithSharedComponentFilter(value)` | have the shared component with that value |
| `WithOptions(QueryOptions...)` | `IgnoreEnabledState`, `IncludePrefab` |

Entities tagged `Prefab` are left out unless you pass `QueryOptions.IncludePrefab` ([Prefabs](prefabs-and-blobs.md)).

The same description always gives the same cached query. Keep the handle in a field rather than building it each frame.
A `QueryDesc` is the plain-data form, useful when the types are only known at run time:

<!-- snippet: Queries.cs#from-desc -->
```csharp
QueryDesc desc = default;
desc.AddAll(ComponentType<Position>.Value);
desc.AddNone(ComponentType<Frozen>.Value);
NativeQuery fromDesc = world.CreateQuery(desc);
```

## Iterating

There are three ways to walk a query on the calling thread. The [Jobs](jobs.md) page covers running them on other
threads.

**Per entity, with `IForEach`.** `Execute` gets the components by `ref`; `IForEachWithEntity` also gets the entity.
`ForEach` takes the job by `ref` and copies it back, so fields on the job can carry results out:

<!-- snippet: Queries.cs#with-entity-job -->
```csharp
public struct FindFarthest : IForEachWithEntity<Position>
{
    public Entity Farthest;
    public float Best;

    public void Execute(Entity entity, ref Position p)
    {
        if (p.X > Best) { Best = p.X; Farthest = entity; }
    }
}
```

<!-- snippet: Queries.cs#with-entity -->
```csharp
var find = new FindFarthest();
positions.ForEachWithEntity<FindFarthest, Position>(ref find);
// ForEach copies the job back, so the fields hold the result.
Entity farthest = find.Farthest;
```

`ForEach` takes up to six component types. A component type in the list can be a
`DynamicBuffer<T>` for a buffer element type.

**Per chunk, with `IChunkJob`** and `RunChunks`: see [Jobs](jobs.md#chunk-jobs).

**A plain loop over chunks.** `GetChunkIterator()` gives one `ChunkView` per matching chunk. `GetComponents<T>(type)`
returns a pointer to the column, `Count` rows long:

<!-- snippet: Queries.cs#chunk-loop -->
```csharp
ComponentType positionType = ComponentType<Position>.Value;
float sum = 0;
foreach (ChunkView chunk in positions.GetChunkIterator())
{
    Position* p = chunk.GetComponents<Position>(positionType);  // one column, Count rows
    for (int row = 0; row < chunk.Count; row++)
        sum += p[row].X;
}
```

A chunk loop sees every row of the chunk, including rows whose enableable components are disabled. Use
`ChunkView.GetEnabledMask` when that matters ([Jobs](jobs.md#enabled-masks-in-chunk-jobs)).

## Change filters

A query built with `WithChangeFilter<T>()` skips chunks whose `T` column was not written after the version you give it
with `WithChangeVersion`. The version lives on the query handle, so several users of one cached query can each keep their
own.

<!-- snippet: Queries.cs#redraw-job -->
```csharp
public struct CountRedraws : IForEach<Position>
{
    public int Count;
    public void Execute(ref Position p) => Count++;
}
```

<!-- snippet: Queries.cs#change-filter -->
```csharp
NativeQuery moved = world.Query().With<Position>().WithChangeFilter<Position>().Build();

uint since = world.GlobalVersion;   // remember where this frame starts
world.IncrementVersion();           // later writes are newer than `since`

world.SetComponent(e, new Position { X = 1 });   // marks e's chunk column

var redraw = new CountRedraws();
moved.WithChangeVersion(since).ForEach<CountRedraws, Position>(ref redraw);
// redraw.Count is 1: only chunks whose Position column changed after `since` ran.
```

[Core concepts](concepts.md#versions-and-change-tracking) lists which writes mark a column. A write through a `ref` from
`GetComponent` does not, so mark the chunk yourself:

<!-- snippet: Queries.cs#mark-changed -->
```csharp
// A write through a ref does not mark the column. Mark the chunk yourself.
world.IncrementVersion();
uint now = world.GlobalVersion;
world.GetComponent<Position>(e).X = 2;
foreach (ChunkView chunk in moved.GetChunkIterator())
    chunk.MarkChanged(ComponentType<Position>.Value, now);
```

- With several `WithChangeFilter` types, a chunk passes when any of them changed.
- Change filters combine with enabled-state filters: a row passes when its chunk passes the change filter and the row
  passes the enabled-state filters.
- Chunk jobs that call `GetChunk(i)` directly are not filtered; call `query.DidChunkChange(chunk)` there.
- In a system, pass `ctx.LastSystemVersion` to see what changed since that system last ran
  ([Systems](systems.md#reacting-to-changes)).

## Shared component filters

`WithSharedComponentFilter(value)` limits a query to the chunks of one shared value, and
`SetSharedComponentFilter`/`ResetFilter` switch it on an existing handle. See
[Components](components.md#shared-components).

## Singletons

A singleton is a component exactly one entity has, such as game settings:

<!-- snippet: Queries.cs#singletons -->
```csharp
world.CreateEntity(new GameConfig { Gravity = -9.8f });

GameConfig config = world.GetSingleton<GameConfig>();   // throws unless exactly one entity has it
world.GetSingletonRW<GameConfig>().Gravity = -1;        // ref, marks the column changed
world.SetSingleton(new GameConfig { Gravity = 0 });
if (world.TryGetSingleton(out GameConfig maybe)) { }
Entity holder = world.GetSingletonEntity<GameConfig>();
```

The same methods exist on `NativeQuery` for a query that matches one entity.

## Bulk operations

Operations by query work on whole chunks at once and are much faster than a loop over entities:

<!-- snippet: Queries.cs#bulk -->
```csharp
Archetype rock = world.GetOrCreateArchetype(ComponentType<Position>.Value, ComponentType<Asteroid>.Value);
world.CreateEntities(rock, 10_000);                  // zeroed rows, whole columns cleared at once

NativeQuery rocks = world.Query().With<Asteroid>().Build();
world.AddComponent<Frozen>(rocks);                   // a tag: chunks are relabelled, no row moves
world.AddComponent(rocks, new Velocity { X = 1 });   // data: one copy per column per run of rows
world.RemoveComponent<Frozen>(rocks);
world.DestroyEntities(rocks);                        // whole chunks go back to the pool
```

- `CreateEntities(archetype, count)` creates zeroed entities; an overload fills an `Entity*` with the handles.
- Adding or removing a tag relabels chunks in place. Adding or removing data copies each column once per run of rows.
- When the query filters rows (enabled bits, change filters), the passing rows move in one pass per archetype. Adding a
  chunk component, or destroying entities that have cleanup components or linked groups, still goes one entity at a time.
- Bulk operations run on the main thread. To change many entities from a job, use a
  [command buffer](command-buffers.md).

## Typed queries

`world.Query<T1, ...>()` (one to six types) returns a `NativeQuery<T1, ...>` whose jobs and
loops need no type arguments:

<!-- snippet: TypedQueries.cs#typed -->
```csharp
NativeQuery<Position, Velocity> moving = world.Query<Position, Velocity>().Without<Frozen>().Build();

moving.ForEach(new Move { Dt = 1 });                   // no type arguments
moving.ScheduleParallelForEach(new Move { Dt = 1 });
JobHandle h = moving.ScheduleForEach(new Move { Dt = 1 });
h.Complete();

foreach (var (pos, vel) in moving.Chunks)              // spans over runs of matching rows
    for (int i = 0; i < pos.Length; i++)
        pos[i].X += vel[i].X;

foreach (var run in moving.Chunks)                     // a run also gives its entities
    for (int i = 0; i < run.Length; i++)
        if (run.EntityAt(i).IsNull) throw new InvalidOperationException();

NativeQuery untyped = moving;                          // converts for every other API
```

- `Chunks` walks runs of matching rows as spans, with the enabled mask already applied. A run also gives `Length`,
  `EntityAt(i)` and `Span1`, `Span2`, ...
- The builder has the usual `Without`, `WithAny` and the rest, plus `ReadOnly<T>()` ([Jobs](jobs.md#typed-chunk-jobs)).
- `WithChangeVersion`, `WithSharedComponentFilter` and `WithoutFilter` keep the typed handle.
- A `NativeQuery<...>` converts to `NativeQuery`, and `new NativeQuery<T>(query)` wraps an existing one.

## Entities of a query

You can walk or copy a query's entities without a chunk loop, and get a `ref` that counts as a write:

<!-- snippet: TypedQueries.cs#entities -->
```csharp
int count = 0;
foreach (Entity e in alive.Entities)                  // allocates nothing; filters apply
    count++;

Span<Entity> copy = new Entity[alive.CalculateEntityCount()];
int written = alive.CopyEntitiesTo(copy);
```

<!-- snippet: TypedQueries.cs#write-ref -->
```csharp
// A ref you mean to write: marks the column changed and, in Debug builds, is checked as a write.
world.GetComponentForWrite<Position>(copy[0]).X = 42;
```

<!-- pager -->

---

Previous: [Components](components.md) · [All pages](index.md) · Next: [Jobs](jobs.md)
