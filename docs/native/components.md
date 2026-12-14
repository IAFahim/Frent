# Components

<!-- on-this-page -->
**On this page:**

- [Tags](#tags)
- [Enableable components](#enableable-components)
- [Dynamic buffers](#dynamic-buffers)
- [Shared components](#shared-components)
- [Chunk components](#chunk-components)
- [Cleanup components](#cleanup-components)
<!-- /on-this-page -->

A component is an `unmanaged` struct. Beyond plain data components, Frent.Native has six kinds, each picked by an
interface on the struct or by how you add it.

| Kind | How you declare it | Stored |
|---|---|---|
| Data | any unmanaged struct | one value per entity, in the chunk |
| Tag | an empty struct | nothing; only the archetype changes |
| Enableable | `IEnableableComponent` | one value and one enabled bit per entity |
| Dynamic buffer | `IBufferElementData` element type | a list per entity, inline in the chunk until it outgrows the capacity |
| Shared | `ISharedComponentData`, or `SharedComponentType<T>` | one value per chunk, entities grouped by value |
| Chunk | `ChunkComponentType<T>` | one value per chunk |
| Cleanup | `ICleanupComponent` | like data, but keeps a destroyed entity until removed |

## Tags

<!-- snippet: Components.cs#tags -->
```csharp
public struct Player { }     // empty: a tag, zero bytes per entity
public struct Health { public int Value; }
```

<!-- snippet: Components.cs#tags-use -->
```csharp
world.AddComponent<Player>(e);                        // moves e to {Health, Player}
NativeQuery players = world.Query().With<Player>().Build();
NativeQuery others = world.Query().With<Health>().Without<Player>().Build();

world.RemoveComponent<Player>(players);               // bulk, by query: relabels whole chunks
```

Adding a tag to one entity moves it to another archetype. Adding or removing a tag for a whole query relabels chunks in
place, which costs almost nothing per entity.

## Enableable components

An enableable component can be switched off and on for one entity without a structural change: each row has an
enabled bit. Queries treat a disabled component as missing unless you ask otherwise.

<!-- snippet: Components.cs#enableable -->
```csharp
// Every row carries an enabled bit for this type. New rows start enabled.
public struct Stunned : IEnableableComponent { public float Seconds; }
```

<!-- snippet: Components.cs#enableable-use -->
```csharp
Entity e = world.CreateEntity(new Position(), new Stunned { Seconds = 2 });

world.SetComponentEnabled<Stunned>(e, false);         // flips one bit: no structural change
bool stunned = world.IsComponentEnabled<Stunned>(e);  // false

NativeQuery active   = world.Query().With<Stunned>().Build();          // present and enabled
NativeQuery inactive = world.Query().WithDisabled<Stunned>().Build();  // present and disabled
NativeQuery either   = world.Query().WithPresent<Stunned>().Build();   // present, any state
NativeQuery free     = world.Query().With<Position>().Without<Stunned>().Build(); // absent or disabled
NativeQuery raw      = world.Query().With<Stunned>()
                            .WithOptions(QueryOptions.IgnoreEnabledState).Build();

int count = active.CalculateEntityCount();               // 0
int all = active.CalculateEntityCountWithoutFiltering(); // 1
```

- `With<T>()`: present and enabled. `WithDisabled<T>()`: present and disabled. `WithPresent<T>()`: present, either state.
  `Without<T>()`: absent, or present and disabled.
- `QueryOptions.IgnoreEnabledState` makes the query match by archetype only.
- `CalculateEntityCount()` applies the filters; `CalculateEntityCountWithoutFiltering()` counts every row of the matching
  chunks.
- `ComponentLookup<T>`, `ChunkView` and the command buffer can read and set the bit too.
- `ForEach` and its parallel variants skip disabled rows. Chunk jobs see every row; [Jobs](jobs.md#enabled-masks-in-chunk-jobs)
  shows how to read the mask.

## Dynamic buffers

A dynamic buffer is a resizable list per entity. The element type implements `IBufferElementData`. Up to
`[InternalBufferCapacity(n)]` elements live inside the chunk; a longer buffer moves to one block on the native heap.

<!-- snippet: Components.cs#buffer-type -->
```csharp
// The element type of a dynamic buffer. Up to 8 elements live inside the chunk;
// a longer buffer moves to one heap block.
[InternalBufferCapacity(8)]
public struct Waypoint : IBufferElementData { public float X, Y; }
```

<!-- snippet: Components.cs#follow-job -->
```csharp
// ForEach takes a buffer as ref DynamicBuffer<T>.
public struct FollowFirstWaypoint : IForEach<Position, DynamicBuffer<Waypoint>>
{
    public void Execute(ref Position pos, ref DynamicBuffer<Waypoint> path)
    {
        if (path.Length > 0)
            pos = new Position { X = path[0].X, Y = path[0].Y };
    }
}
```

<!-- snippet: Components.cs#buffer-use -->
```csharp
DynamicBuffer<Waypoint> path = world.AddBuffer<Waypoint>(e);   // structural: e moves
path.Add(new Waypoint { X = 4, Y = 2 });
path.Add(new Waypoint { X = 8, Y = 2 });

// The handle is valid until the next structural change. Get it again after one.
DynamicBuffer<Waypoint> again = world.GetBuffer<Waypoint>(e);
int length = again.Length;                                     // 2
bool inline = again.IsInline;                                  // true: 2 <= 8

var follow = new FollowFirstWaypoint();
world.Query().With<Position>().With<Waypoint>().Build()
    .ForEach<FollowFirstWaypoint, Position, DynamicBuffer<Waypoint>>(ref follow);
```

A `DynamicBuffer<T>` handle points into the chunk or the heap block. It becomes invalid when the entity changes
archetype or the buffer grows past its block. Get it again with `GetBuffer` after any structural change. Debug builds
catch the first case for a handle taken by entity (`GetBuffer`, `AddBuffer`, `BufferLookup`): using it after its entity
moved rows or was destroyed throws. Handles from `ForEach` rows, buffer accessors and singleton calls, and pointers from
`AsPointer`, are not checked.

From jobs, use a `BufferLookup<T>` for random access by entity, or `ChunkView.GetBufferAccessor<T>` for the buffers of
one chunk:

<!-- snippet: Components.cs#buffer-lookup -->
```csharp
BufferLookup<Waypoint> buffers = world.GetBufferLookup<Waypoint>();   // job-callable
if (buffers.TryGetBuffer(e, out DynamicBuffer<Waypoint> b))
    b.Add(new Waypoint { X = 9 });
```

A command buffer can add a buffer, append to it, and set or clear the whole buffer
([Command buffers](command-buffers.md#by-query-and-whole-buffers)).

## Shared components

A shared component value is stored once per chunk. Entities with equal values share chunks, and entities with different
values never do. Use it to group entities, for example by team, material or level of detail, so that a filtered query
visits only one group.

<!-- snippet: Components.cs#shared-types -->
```csharp
// The marker makes ComponentType<Team> a shared type.
public struct Team : ISharedComponentData { public int Id; }
// Any struct can be shared through SharedComponentType<T>, without the marker.
public struct Lod { public int Level; }
```

<!-- snippet: Components.cs#shared-use -->
```csharp
world.AddSharedComponent(e, new Team { Id = 2 });     // e moves to the chunks of Team 2
world.SetSharedComponent(e, new Team { Id = 3 });     // moves again, to Team 3's chunks
Team team = world.GetSharedComponent<Team>(e);
int index = world.GetSharedComponentIndex<Team>(e);   // equal index means the same chunks

// Bulk: a value change relabels whole chunks, no row is copied.
world.AddSharedComponent(positioned, new Lod { Level = 1 });

// A filtered query never visits the chunks of other values.
NativeQuery teamThree = world.Query().With<Position>()
    .WithSharedComponentFilter(new Team { Id = 3 }).Build();
int inTeamThree = teamThree.CalculateEntityCount();   // 1
```

- Values are compared byte by byte and must be unmanaged.
- Changing one entity's value moves it to other chunks. Changing the value for a whole query relabels chunks.
- Every distinct value an entity holds costs at least one chunk, so keep the number of values small.
- `ComponentLookup<T>` and `ForEach` do not read shared values. Read them from the world or a `ChunkView`.

A filter on a query handle can be switched between values. The filter belongs to that handle only:

<!-- snippet: Components.cs#shared-switch -->
```csharp
NativeQuery byTeam = world.Query().With<Position>().WithSharedComponent<Team>().Build();
for (int id = 0; id < 4; id++)
{
    byTeam.SetSharedComponentFilter(new Team { Id = id }); // changes this handle only
    int members = byTeam.CalculateEntityCount();
}
byTeam.ResetFilter();
```

## Chunk components

A chunk component is one value per chunk that no entity owns, for example the bounds of the chunk's positions. Any
struct can be one; `ChunkComponentType<T>.Value` is its type id.

<!-- snippet: Components.cs#chunk-type -->
```csharp
public struct ChunkBounds { public float MinX, MaxX; }
```

<!-- snippet: Components.cs#bounds-job -->
```csharp
public unsafe struct ComputeBounds : IChunkJob
{
    public ComponentType Position, Bounds;   // captured on the main thread

    public void Execute(in ChunkView chunk, int chunkIndexInQuery)
    {
        Position* p = chunk.GetComponents<Position>(Position);
        var bounds = new ChunkBounds { MinX = float.MaxValue, MaxX = float.MinValue };
        for (int i = 0; i < chunk.Count; i++)
        {
            bounds.MinX = Math.Min(bounds.MinX, p[i].X);
            bounds.MaxX = Math.Max(bounds.MaxX, p[i].X);
        }
        chunk.SetChunkComponent(Bounds, bounds);   // writes the value and marks it changed
    }
}
```

<!-- snippet: Components.cs#chunk-use -->
```csharp
ComponentType bounds = ChunkComponentType<ChunkBounds>.Value;   // capture on the main thread

NativeQuery positioned = world.Query().With<Position>().Build();
world.AddChunkComponent(positioned, new ChunkBounds());         // one value per chunk

NativeQuery withBounds = world.Query().With<Position>().WithChunkComponent<ChunkBounds>().Build();
withBounds.ScheduleParallel(new ComputeBounds
{
    Position = ComponentType<Position>.Value,
    Bounds = bounds,
});

ChunkBounds mine = world.GetChunkComponent<ChunkBounds>(e);    // the value of e's chunk
```

When rows move between chunks, an entity can end up in a chunk with another value. Treat a chunk value as derived data
that you recompute, not as per-entity state.

## Cleanup components

A cleanup component keeps an entity around after `DestroyEntity`, so that you can release what it owned: a sound, a
native handle, a slot in another system. Every other component is removed and the `CleanupEntity` tag is added. The
entity is freed when its last cleanup component is removed.

<!-- snippet: Components.cs#cleanup-type -->
```csharp
// Survives DestroyEntity until you remove it.
public struct SoundHandle : ICleanupComponent { public int Id; }
```

<!-- snippet: Components.cs#cleanup-use -->
```csharp
Entity e = world.CreateEntity(new Position(), new SoundHandle { Id = 42 });
world.DestroyEntity(e);   // e stays: only SoundHandle and the CleanupEntity tag are left
bool exists = world.Exists(e);                       // true

// Later, a cleanup pass releases what the dead entities own.
NativeQuery dead = world.Query().With<SoundHandle>().With<CleanupEntity>().Build();
ComponentType handleType = ComponentType<SoundHandle>.Value;
foreach (ChunkView chunk in dead.GetChunkIterator())
{
    SoundHandle* handles = chunk.GetComponents<SoundHandle>(handleType);
    for (int i = 0; i < chunk.Count; i++)
        released += handles[i].Id;                   // stop the sound here
}
world.RemoveComponent<SoundHandle>(dead);            // last cleanup component gone: freed
bool stillExists = world.Exists(e);                  // false
```

A buffer element type can be a cleanup type too, by implementing `ICleanupComponent`.

<!-- pager -->

---

Previous: [Core concepts](concepts.md) · [All pages](index.md) · Next: [Queries](queries.md)
