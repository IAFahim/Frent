# Moving from Frent to Frent.Native

<!-- on-this-page -->
**On this page:**

- [What changes first](#what-changes-first)
- [Namespaces](#namespaces)
- [Components and update logic](#components-and-update-logic)
- [World and entities](#world-and-entities)
- [Updating](#updating)
- [Queries](#queries)
- [Deferred changes](#deferred-changes)
- [Name by name](#name-by-name)
- [Frent features with no counterpart](#frent-features-with-no-counterpart)
<!-- /on-this-page -->

Frent.Native is a separate library with its own API, not a newer version of Frent. Both can live in one solution. This
page shows the same small program in each and lists what changes. The Frent side of each pair builds and runs in
`Frent.Native.Docs/ManagedSamples`, the Frent.Native side in `Frent.Native.Docs/Samples`.

## What changes first

- **Components are `unmanaged`.** No strings, arrays, lists or class references inside a component. Text and fixed
  data go in blob assets ([Prefabs and blobs](prefabs-and-blobs.md)), lists go in dynamic buffers
  ([Components](components.md#dynamic-buffers)).
- **Components hold data only.** Logic that lived in `IUpdate<T>.Update` moves into a job struct that a query runs.
- **The world owns the calls.** `Entity` is an 8-byte handle with no methods for components: you write
  `world.GetComponent<Position>(e)`, not `e.Get<Position>()`.
- **You free memory.** `NativeWorld`, queries, command buffers and blobs hold native memory. `world.Dispose()` frees the
  world and everything it created; buffers and blob results you create yourself are disposed by you.
- **Tags are empty components.** There is no separate tag API.

## Namespaces

Frent:

<!-- snippet: ../ManagedSamples/Migration.cs#usings -->
```csharp
using Frent;
using Frent.Components;
using Frent.Core;
using Frent.Systems;
```

Frent.Native:

<!-- snippet: Migration.cs#usings -->
```csharp
using Frent.Native;
```

## Components and update logic

Frent puts the update on the component:

<!-- snippet: ../ManagedSamples/Migration.cs#components -->
```csharp
public struct Position { public float X, Y; }

public struct Velocity : IUpdate<Position>
{
    public float X, Y;

    public void Update(ref Position p)
    {
        p.X += X;
        p.Y += Y;
    }
}

public struct Frozen { }
```

Frent.Native keeps the structs as plain data:

<!-- snippet: Migration.cs#components -->
```csharp
// Plain data. The update logic that lived on the component moves into a job.
public struct Position { public float X, Y; }
public struct Velocity { public float X, Y; }
public struct Frozen { }
```

and the logic becomes a job. A Frent `IAction<T1, T2>` turns into an `IForEach<T1, T2>`:

<!-- snippet: ../ManagedSamples/Migration.cs#action -->
```csharp
struct Move : IAction<Position, Velocity>
{
    public void Run(ref Position p, ref Velocity v)
    {
        p.X += v.X;
        p.Y += v.Y;
    }
}
```

<!-- snippet: Migration.cs#action -->
```csharp
public struct Move : IForEach<Position, Velocity>
{
    public void Execute(ref Position p, ref Velocity v)
    {
        p.X += v.X;
        p.Y += v.Y;
    }
}
```

## World and entities

<!-- snippet: ../ManagedSamples/Migration.cs#world -->
```csharp
using World world = new World();

Entity e = world.Create(new Position { X = 0, Y = 0 }, new Velocity { X = 1, Y = 0 });
e.Get<Position>().X = 5;
e.Tag<Frozen>();
e.Detach<Frozen>();
e.Remove<Velocity>();
e.Add(new Velocity { X = 1, Y = 0 });
```

<!-- snippet: Migration.cs#world -->
```csharp
NativeWorld world = NativeWorld.Create();

Entity e = world.CreateEntity(new Position { X = 0, Y = 0 }, new Velocity { X = 1, Y = 0 });
world.GetComponent<Position>(e).X = 5;
world.AddComponent<Frozen>(e);         // a tag is an empty component
world.RemoveComponent<Frozen>(e);
world.RemoveComponent<Velocity>(e);
world.AddComponent(e, new Velocity { X = 1, Y = 0 });
```

`NativeWorld` is a struct handle. Copies of it point at the same world, so pass it around freely, but call `Dispose`
once.

## Updating

Frent runs every `IUpdate` component with one call:

<!-- snippet: ../ManagedSamples/Migration.cs#update -->
```csharp
world.Update();
```

Frent.Native has no world-wide update. You run jobs over queries, either by hand as here or through a
[system scheduler](systems.md) that orders them and runs independent ones at the same time.

<!-- snippet: Migration.cs#update -->
```csharp
NativeQuery all = world.Query().With<Position>().With<Velocity>().Build();
var move = new Move();
all.ForEach<Move, Position, Velocity>(ref move);
```

## Queries

<!-- snippet: ../ManagedSamples/Migration.cs#query -->
```csharp
Query moving = world.CreateQuery()
    .With<Position>()
    .With<Velocity>()
    .Untagged<Frozen>()
    .Build();

moving.Inline<Move, Position, Velocity>(default);
moving.Delegate((ref Position p, ref Velocity v) => p.Y += 1);
```

<!-- snippet: Migration.cs#query -->
```csharp
NativeQuery moving = world.Query()
    .With<Position>()
    .With<Velocity>()
    .Without<Frozen>()
    .Build();

moving.ForEach<Move, Position, Velocity>(ref move);
moving.ScheduleParallelForEach<Move, Position, Velocity>(move);
```

`Untagged<T>` becomes `Without<T>`, and `Tagged<T>` becomes `With<T>`. `ForEach` runs on the calling thread;
`ScheduleParallelForEach` splits the same job over every core and returns when it is done. There is no delegate form,
because a job struct is what lets the loop be inlined and run on worker threads. See [Queries](queries.md) and
[Jobs](jobs.md).

## Deferred changes

<!-- snippet: ../ManagedSamples/Migration.cs#deferred -->
```csharp
CommandBuffer buffer = new CommandBuffer(world);
buffer.DeleteEntity(e);
buffer.Playback();
```

<!-- snippet: Migration.cs#deferred -->
```csharp
EntityCommandBuffer buffer = world.CreateCommandBuffer();
buffer.DestroyEntity(e);
buffer.Playback(ref world);
buffer.Dispose();

bool alive = world.Exists(e);
world.Dispose();
```

An `EntityCommandBuffer` can also be written from many jobs at once through its parallel writer, and playback order
stays the same on every run ([Command buffers](command-buffers.md)).

## Name by name

| Frent | Frent.Native |
|---|---|
| `new World()` | `NativeWorld.Create()` |
| `world.Create(a, b)` | `world.CreateEntity(a, b)` |
| `e.Get<T>()` | `world.GetComponent<T>(e)` (a `ref`) |
| `e.Has<T>()` | `world.HasComponent<T>(e)` |
| `e.Add(value)` / `e.Remove<T>()` | `world.AddComponent(e, value)` / `world.RemoveComponent<T>(e)` |
| `e.Tag<T>()` / `e.Detach<T>()` | `world.AddComponent<T>(e)` / `world.RemoveComponent<T>(e)` with an empty struct |
| `e.Delete()` | `world.DestroyEntity(e)` |
| `e.IsAlive` | `world.Exists(e)` |
| `IUpdate<T>` and `world.Update()` | an `IForEach` job run by a query or a system |
| `world.CreateQuery().With<T>().Build()` | `world.Query().With<T>().Build()` |
| `Tagged<T>()` / `Untagged<T>()` | `With<T>()` / `Without<T>()` |
| `query.Inline<TAction, ...>(action)` | `query.ForEach<TJob, ...>(ref job)` |
| `new CommandBuffer(world)` | `world.CreateCommandBuffer()` |
| `buffer.DeleteEntity(e)` | `buffer.DestroyEntity(e)` |
| `buffer.Playback()` | `buffer.Playback(ref world)` |

## Frent features with no counterpart

Frent.Native has no component or entity events, no uniforms, no sparse components and no components that hold managed
references. Where you used events to react to changes, use change filters on queries ([Queries](queries.md)) or cleanup
components to react to destruction ([Components](components.md#cleanup-components)).

<!-- pager -->

---

Previous: [Performance](performance.md) · [All pages](index.md) · Next: [Frent.Native API reference](api-reference.md)
