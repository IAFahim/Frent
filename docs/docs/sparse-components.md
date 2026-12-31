# Sparse Components

Also known as non-fragmenting components, sparse components are stored differently compared to regular components.

Sparse components can be added and removed from entities much faster but have slower iteration speeds.

To make a component sparse, simply implement `ISparseComponent`.

## Creating entities inside an update

An update on a sparse component can create entities that have the same component. Its own component and its sparse `ref` arguments stay valid while it does:

```csharp
struct Spawner(World world) : ISparseComponent, IUpdate
{
    public int Spawned;

    public void Update()
    {
        if (Spawned != 0)
            return;
        for (int i = 0; i < 100; i++)
            world.Create(new Spawner(world) { Spawned = -1 });
        Spawned = 100;
    }
}
```

This covers `World.Update` and `World.UpdateComponent` on one thread. It does not cover parallel updates or creating entities from a query callback.

Two calls break it. `WorldMarshal.GetSparseSet<T>` returns one contiguous span, so if the update has just added rows, it has to move them. Anything the update then writes to its own component is lost. Use `WorldMarshal.GetSparseRows<T>` inside an update instead. `CommandBuffer.Clear` does the same when it removes an entity that has the component. To get an exception rather than a lost write, create the world with `UseStableSparseUpdates = true`. That mode also refuses parallel updates.

An update that adds thousands of its own kind at once is about 13% slower than it was before this guarantee. Other updates cost the same.
