# Transforms

<!-- on-this-page -->
**On this page:**

- [With a scheduler](#with-a-scheduler)
- [By hand](#by-hand)
- [Parents and children](#parents-and-children)
- [What gets recomputed](#what-gets-recomputed)
- [Math](#math)
<!-- /on-this-page -->

`Frent.Native.Transforms` is a transform hierarchy built on Frent.Native: positions, rotations and scales, parents and
children, and a world matrix per entity that two systems keep up to date. Its math types are in
`Frent.Native.Mathematics`.

| Component | Who writes it | What it holds |
|---|---|---|
| `LocalTransform` | you | position, rotation and uniform scale, relative to the parent |
| `PostTransformMatrix` | you, optional | a matrix applied after `LocalTransform`, for non-uniform scale |
| `Parent` | you | the parent entity |
| `Child` (buffer) | `ParentSystem` | the children, in the order they were attached |
| `PreviousParent` | `ParentSystem` | its own bookkeeping; leave it alone |
| `LocalToWorld` | `LocalToWorldSystem` | the world matrix; `.Position` is its translation |
| `Static` (tag, optional) | you | the entity does not follow its parent when only the parent moves |

`LocalToWorld(child) = LocalToWorld(parent) * TRS(LocalTransform) * PostTransformMatrix`.

## With a scheduler

<!-- snippet: Transforms.cs#hierarchy -->
```csharp
Entity ship = world.CreateEntity(LocalTransform.FromPosition(0, 0, 10), new LocalToWorld());
Entity turret = world.CreateEntity(
    LocalTransform.FromPositionRotation(new float3(0, 1, 0), quaternion.RotateY(0.5f)),
    new LocalToWorld(),
    new Parent { Value = ship });
world.AddComponent(turret, PostTransformMatrix.Scale(new float3(1, 2, 1)));   // non-uniform scale

using var systems = new SystemScheduler();
TransformSystemIds ids = TransformSystems.Add(systems, world);   // after the systems that move things

world.IncrementVersion();   // once per frame: the systems recompute what changed since their last run
systems.Run(world);

float3 turretInWorld = world.GetComponent<LocalToWorld>(turret).Position;   // (0, 1, 10)
bool hasChildren = world.HasBuffer<Child>(ship);                           // ParentSystem added it
TransformSystems.Dispose(systems, ids);
```

`TransformSystems.Add` registers `ParentSystem` (exclusive) and then `LocalToWorldSystem`. Register them after the
systems that move things, and increment the world version once per frame: the systems recompute only what changed since
their last run.

## By hand

<!-- snippet: Transforms.cs#by-hand -->
```csharp
ParentSystem parents = ParentSystem.Create(world);
LocalToWorldSystem localToWorld = LocalToWorldSystem.Create(world);

parents.Run(world);        // main thread: keeps the Child buffers in step with Parent
localToWorld.Run(world);   // parallel chunk jobs, blocks until done

// Reparent without moving: b keeps its place in the world.
TransformHelpers.SetParentKeepWorld(world, b, Entity.Null);

parents.Dispose();
localToWorld.Dispose();
```

`TransformHelpers.SetParentKeepWorld(world, child, newParent)` reparents without moving the child: it sets the child's
`LocalTransform` from its current world matrix and the new parent's. `Entity.Null` makes it a root. It throws on a cycle.
`TransformHelpers.ComputeWorldMatrix` computes a world matrix from the components as they are now, without waiting for
the systems.

## Parents and children

- `Parent` is yours to add, set or remove, directly or through a command buffer. `ParentSystem` adds a `Child` buffer to
  a new parent and removes it when the last child leaves.
- `Child` and `PreviousParent` are cleanup components. A destroyed child or parent stays pending until the next
  `ParentSystem` run, which repairs the hierarchy and frees it.
- Destroying a parent turns its children into roots. They keep their `LocalTransform`, now read as a world transform,
  unless you set `parents.KeepWorldTransformOfOrphans = true`, which sets it from their last world matrix instead.
- A `Parent` that is `Entity.Null`, dead, pending or the entity itself is removed the same way. Cycles are not detected.
- A root without `LocalTransform` keeps the `LocalToWorld` you write. Write it with `SetComponent` or call `MarkChanged`
  so the children see the change.

## What gets recomputed

`LocalToWorldSystem` recomputes roots in chunks whose `LocalTransform` or `PostTransformMatrix` changed, and children
whose parent was recomputed or whose own chunk changed. It skips subtrees where nothing changed. Trees of different
roots run in parallel, and a parent with at least `WideSplitThreshold` children (default 256) has its children split
over the threads.

Tag fixed parts of a hierarchy `Static`: a static entity is recomputed when its own chunk changes, not when an ancestor
moves.

The three passes are chunk jobs, so you can schedule them on another job system: call `localToWorld.BeginUpdate(world)`,
run the passes it returns, then `localToWorld.EndUpdate(pass)`. The API reference lists the members.

## Math

`float3`, `float4`, `quaternion`, `float3x3`, `float4x4` and the static class `math` cover what the transforms need,
not a full math library. Do not import `Frent.Native.Mathematics` in a file that imports another math namespace with the
same type names; use an alias.

[Performance](performance.md#transforms) has the measured costs.

<!-- pager -->

---

Previous: [Prefabs and blob assets](prefabs-and-blobs.md) · [All pages](index.md) · Next: [Saving and loading](serialization.md)
