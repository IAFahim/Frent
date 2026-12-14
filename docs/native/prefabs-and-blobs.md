# Prefabs and blob assets

<!-- on-this-page -->
**On this page:**

- [Prefabs](#prefabs)
- [Groups of entities](#groups-of-entities)
- [Singletons](#singletons)
- [Blob assets](#blob-assets)
<!-- /on-this-page -->

## Prefabs

A prefab is an ordinary entity with the `Prefab` tag. Queries leave it out, so it never takes part in your systems, and
`Instantiate` copies it without the tag.

<!-- snippet: Prefabs.cs#prefab -->
```csharp
Entity prefab = world.CreateEntity(new Position(), new Health { Value = 100 });
world.AddComponent<Prefab>(prefab);       // queries skip it from now on

Entity one = world.Instantiate(prefab);   // a copy without the Prefab tag
Entity* some = stackalloc Entity[256];
world.Instantiate(prefab, some, 256);     // a batch: whole chunk ranges at once
world.Instantiate(prefab, 1000);          // a batch whose handles you do not need

int live = world.Query().With<Health>().Build().CalculateEntityCount();   // 1257, not the prefab
int withPrefab = world.Query().With<Health>()
    .WithOptions(QueryOptions.IncludePrefab).Build().CalculateEntityCount(); // 1258
```

- `Instantiate` copies every component, the enabled bits and the dynamic buffers. A buffer on the heap gets a new heap
  block, or goes back into the chunk when it fits the inline capacity.
- The batch overloads fill whole chunk ranges with one copy per column, about twice as fast per entity as single calls
  ([Performance](performance.md#prefabs-and-singletons)).
- A query that names `Prefab` itself, or uses `QueryOptions.IncludePrefab`, sees prefabs.
- `ecb.Instantiate(prefab)` records a copy that is made when the buffer plays back, so the copy shows the prefab as it is
  then.

## Groups of entities

A prefab made of several entities, such as a ship with a turret, lists its members in a `LinkedEntityGroup` buffer on
the root, root first. Instantiating the root copies the whole group, and destroying the root destroys the members.

<!-- snippet: Prefabs.cs#turret-type -->
```csharp
// A component that points at another entity. Register it so that copies point at copies.
public struct Mount { public Entity Hull; }
```

<!-- snippet: Prefabs.cs#group -->
```csharp
EntityReferences.Register<Mount>();       // once, before instantiating

Entity hull = world.CreateEntity(new Position(), new Health { Value = 50 });
Entity gun = world.CreateEntity(new Position { X = 1 }, new Mount { Hull = hull });
world.AddComponent<Prefab>(hull);
world.AddComponent<Prefab>(gun);

DynamicBuffer<LinkedEntityGroup> group = world.AddBuffer<LinkedEntityGroup>(hull);
group.Add(hull);                          // the root comes first
group.Add(gun);

Entity ship = world.Instantiate(hull);    // copies hull and gun
Entity shipGun = world.GetBuffer<LinkedEntityGroup>(ship)[1].Value;
Entity mountedOn = world.GetComponent<Mount>(shipGun).Hull;   // == ship, not hull

world.DestroyEntity(ship);                // destroys the gun too
```

- Inside a group copy, an `Entity` value that points at a member of the group is replaced by that member's copy. Values
  that point outside the group are kept.
- This happens in buffer elements automatically, and in components registered with `EntityReferences.Register<T>()`
  (or `Register<T>(byteOffsets)`). A component that is not registered is copied as it is.
- Every member must be alive when the root is instantiated. Destroying the root destroys its members one level deep.
- An `Entity` inside a component value recorded into a command buffer is not remapped when it is a deferred entity.

## Singletons

See [Queries](queries.md#singletons).

## Blob assets

A blob asset is read-only data, built once, in one allocation that can be shared by many entities and read from jobs.
Its pieces are `BlobArray<T>`, `BlobString` and `BlobPtr<T>`. A `BlobAssetReference<T>` is a plain component field.

<!-- snippet: Prefabs.cs#curve-type -->
```csharp
public struct CurveMeta { public bool Loop; }
public struct Curve
{
    public BlobArray<float> Keys;
    public BlobString Name;
    public BlobPtr<CurveMeta> Meta;
}
public struct UsesCurve { public BlobAssetReference<Curve> Curve; }   // a blob reference is a plain field
```

<!-- snippet: Prefabs.cs#blob -->
```csharp
var builder = new BlobBuilder(NativeAllocator.Default);
ref Curve root = ref builder.ConstructRoot<Curve>();
BlobBuilderArray<float> keys = builder.Allocate(ref root.Keys, 3);
keys[0] = 0; keys[1] = 0.5f; keys[2] = 1;
builder.AllocateString(ref root.Name, "fade");
builder.Allocate(ref root.Meta).Loop = true;
BlobAssetReference<Curve> blob = builder.CreateBlobAssetReference<Curve>(NativeAllocator.Default);
builder.Dispose();

Entity e = world.CreateEntity(new UsesCurve { Curve = blob });
// Read through ref: the arrays store offsets relative to themselves, so never copy them out.
float middle = world.GetComponent<UsesCurve>(e).Curve.Value.Keys[1];   // 0.5

byte[] bytes = blob.Serialize();
BlobAssetReference<Curve> copy = BlobAssetReference<Curve>.Deserialize(bytes);
```

- `BlobArray`, `BlobPtr` and `BlobString` store offsets relative to their own address. Read them through `ref`
  (`blob.Value.Keys[i]`) and never copy them into a local variable.
- `Serialize()` writes a header and the payload in the machine's byte order. `Deserialize` checks a content hash.
- A blob is not reference counted. Its owner disposes it once, after the last entity that uses it is gone:

<!-- snippet: Prefabs.cs#blob-dispose -->
```csharp
// A blob is not reference counted: its owner frees it once, after the last user is gone.
blob.Dispose();
copy.Dispose();
```

<!-- pager -->

---

Previous: [Job safety](job-safety.md) · [All pages](index.md) · Next: [Transforms](transforms.md)
