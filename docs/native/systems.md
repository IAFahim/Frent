# Systems

<!-- on-this-page -->
**On this page:**

- [Writing systems](#writing-systems)
- [Running systems with SystemScheduler](#running-systems-with-systemscheduler)
- [Reacting to changes](#reacting-to-changes)
- [Groups and ordering](#groups-and-ordering)
- [Playback points](#playback-points)
- [Cost](#cost)
<!-- /on-this-page -->

A system is a struct that implements `ISystem`. You register it with a `SystemDesc` that says which component types it
reads and writes. The scheduler runs systems that do not conflict at the same time, and the rest in the order you
registered them.

## Writing systems

<!-- snippet: Systems.cs#systems -->
```csharp
public struct MoveSystem : ISystem
{
    public NativeQuery Query;

    public void Update(ref SystemContext ctx)
        => Query.ScheduleParallelForEach<Move, Position, Velocity>(new Move { Dt = 1 / 60f }, ctx.Options);
}

public unsafe struct ReapSystem : ISystem
{
    public NativeQuery Query;

    public void Update(ref SystemContext ctx)
    {
        // Structural changes go into the system's own command buffer.
        ComponentType health = ComponentType<Health>.Value;
        foreach (ChunkView chunk in Query.GetChunkIterator())
        {
            Health* h = chunk.GetComponents<Health>(health);
            for (int i = 0; i < chunk.Count; i++)
                if (h[i].Value <= 0)
                    ctx.CommandBuffer.DestroyEntity(chunk.Entities[i]);
        }
    }
}
```

`Update` gets a `SystemContext`:

| Member | What it is |
|---|---|
| `ctx.CommandBuffer` | this system's own buffer, played back after the run |
| `ctx.GetCommandBuffer(point)` | a buffer played back at a named [playback point](#playback-points) |
| `ctx.Options` | `ScheduleOptions` for parallel calls inside the system |
| `ctx.LastSystemVersion` | the world version when this system last finished (0 before its first run), for change filters |
| `ctx.AddJobHandleForProducer(handle)` | a job that records into this system's buffers; it is completed before they play back |
| `ctx.World`, `ctx.System`, `ctx.Dependency` | the world, this system's id, and the systems it depends on (complete when `Update` starts) |

## Running systems with `SystemScheduler`

<!-- snippet: Systems.cs#scheduler -->
```csharp
NativeQuery moving = world.Query().With<Position>().With<Velocity>().Build();
NativeQuery living = world.Query().With<Health>().Build();

using var systems = new SystemScheduler();
SystemId move = systems.Add(new MoveSystem { Query = moving },
    SystemDesc.FromQuery(moving.Desc).Write<Position>());   // reads Velocity, writes Position
SystemId reap = systems.Add(new ReapSystem { Query = living },
    SystemDesc.FromQuery(living.Desc));                     // reads Health only

systems.Run(world);   // move and reap run at the same time; then the command buffers play back
```

- `SystemDesc.FromQuery(desc)` reads every type of a query. `Read<T>()` and `Write<T>()` add types, `After(id)` adds an
  ordering edge, and `Exclusive()` makes the system conflict with everything.
- Two systems conflict when either is exclusive, or one writes a type the other reads or writes. A conflicting pair
  runs in registration order. Everything else may run at the same time.
- `systems.GetDependencies(id)` lists the systems one waits for. `systems.Get<T>(id)` returns a `ref` to the stored
  system struct.
- Before a system starts, the scheduler completes the async jobs that touch its declared types.
- `Run(world)` blocks until every system is done and every system's command buffer is played back.

A `SystemDesc` is checked in Debug builds: a system that touches a type it did not declare fails the run
([Job safety](job-safety.md#systems)).

## Reacting to changes

`ctx.LastSystemVersion` lets a system see only the chunks written since it last ran, by other systems, the main thread
or command buffer playback. Its own writes from its previous run are not reported again.

<!-- snippet: Systems.cs#changed-system -->
```csharp
public struct RedrawSystem : ISystem
{
    public NativeQuery Moved;   // built with WithChangeFilter<Position>()
    public int LastCount;

    public void Update(ref SystemContext ctx)
    {
        // Only chunks whose Position changed since this system last finished.
        var count = new CountChanged();
        Moved.WithChangeVersion(ctx.LastSystemVersion).ForEach<CountChanged, Position>(ref count);
        LastCount = count.Count;
    }
}
```

<!-- snippet: Systems.cs#changed-use -->
```csharp
SystemId redraw = systems.Add(new RedrawSystem { Moved = moved }, SystemDesc.FromQuery(moved.Desc));

systems.Run(world);                              // first run: every chunk counts as changed
systems.Run(world);                              // nothing written since: 0
int quiet = systems.Get<RedrawSystem>(redraw).LastCount;

world.SetComponent(e, new Position { X = 1 });
systems.Run(world);                              // 1
int afterWrite = systems.Get<RedrawSystem>(redraw).LastCount;
```

## Groups and ordering

A `SystemPipeline` orders systems into groups with attributes, and runs each group through a scheduler. Three groups
exist from the start, in this order: `InitializationGroup`, `SimulationGroup`, `PresentationGroup`. A system without
`[UpdateInGroup]` goes into `SimulationGroup`.

<!-- snippet: Systems.cs#groups -->
```csharp
[UpdateInGroup(typeof(SimulationGroup))]
public struct PhysicsGroup : ISystemGroup { }

[UpdateInGroup(typeof(SimulationGroup)), UpdateAfter(typeof(PhysicsGroup))]
public struct GameplayGroup : ISystemGroup { }

[UpdateInGroup(typeof(PhysicsGroup), OrderFirst = true)]
public struct Integrate : ISystem
{
    public NativeQuery Bodies;
    public void Update(ref SystemContext ctx)
        => Bodies.ScheduleParallelForEach<Move, Position, Velocity>(new Move { Dt = 1 / 60f }, ctx.Options);
}

[UpdateInGroup(typeof(GameplayGroup))]
public struct Spawner : ISystem
{
    public PlaybackPoint EndOfSimulation;
    public Archetype Rock;

    public void Update(ref SystemContext ctx)
        => ctx.GetCommandBuffer(EndOfSimulation).CreateEntity(Rock);   // plays at the end of SimulationGroup
}
```

- `[UpdateInGroup(typeof(G))]` puts a system or a group into a group.
- `[UpdateBefore(typeof(X))]` and `[UpdateAfter(typeof(X))]` order siblings in the same group.
- `OrderFirst = true` and `OrderLast = true` on `[UpdateInGroup]` pin a system to the start or the end of its group.

## Playback points

A playback point is a place in the frame where the pipeline plays back command buffers. Systems anywhere in the frame
record into a point with `ctx.GetCommandBuffer(point)`, each into its own buffer, and nothing is applied until the
pipeline reaches the point. A point sorted before the recording system plays the commands in the next update. There is
a `Begin` and an `End` point for each of the three groups, for example `EndSimulationCommandBuffer` at the end of
`SimulationGroup`.

<!-- snippet: Systems.cs#pipeline -->
```csharp
using var pipeline = new SystemPipeline();
PlaybackPoint endSim = pipeline.GetPlaybackPoint<EndSimulationCommandBuffer>();

NativeQuery bodies = world.Query().With<Position>().With<Velocity>().Build();
pipeline.Add(new Integrate { Bodies = bodies }, SystemDesc.FromQuery(bodies.Desc).Write<Position>());
pipeline.Add(new Spawner
{
    EndOfSimulation = endSim,
    Rock = world.GetOrCreateArchetype(ComponentType<Health>.Value),
}, default);

pipeline.Update(world);   // or pipeline.Update<SimulationGroup>(world) for one phase
string[] order = pipeline.GetExecutionOrder();
```

`GetExecutionOrder()` returns the flattened order, here `Integrate, Spawner, EndSimulationCommandBuffer`.
`pipeline.Update<SimulationGroup>(world)` runs one top-level group.

## Cost

The scheduler and the pipeline are .NET-side orchestration, not job code. A run costs about 17 ns per empty system on
one thread, and a few microseconds per run when helper threads join. It decides whether a system is worth a helper
thread from how long it took in earlier runs. See [Performance](performance.md#systems).

<!-- pager -->

---

Previous: [Command buffers](command-buffers.md) · [All pages](index.md) · Next: [Job safety](job-safety.md)
