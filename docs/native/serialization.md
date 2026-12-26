# Saving and loading

<!-- on-this-page -->
**On this page:**

- [Saving](#saving)
- [Loading](#loading)
- [Loading in sections](#loading-in-sections)
- [Limits](#limits)
<!-- /on-this-page -->

`WorldSerializer` writes the entities of a world, or of a query, to a binary stream, and loads them into an empty or a
live world. It runs on the main thread.

## Saving

<!-- snippet: Serialization.cs#save -->
```csharp
byte[] bytes = WorldSerializer.WriteToArray(world);                 // every entity, prefabs included
byte[] some = WorldSerializer.WriteToArray(world, world.Query().With<Saved>().Build());

using (var file = new MemoryStream())                                // or a FileStream
    WorldSerializer.Write(world, file);

NativeByteWriter writer = NativeByteWriter.Create();                 // native memory, grows
WorldSerializer.Write(world, writer);
writer.Dispose();
```

A save holds every component (data, tags, enableable bits, buffers, shared and chunk values) and the blob assets the
components reference. A query save applies the query's filters, enabled bits included.

## Loading

<!-- snippet: Serialization.cs#load -->
```csharp
NativeWorld other = NativeWorld.Create();
WorldReadResult loaded = WorldSerializer.Read(other, bytes);
// Fresh entity ids. Follow.Leader now points at the loaded copy of the leader.

if (!WorldSerializer.TryRead(other, bytes, out WorldReadResult again, out WorldReadFailure failure))
    Console.WriteLine($"{failure.Error}: {failure.TypeName}");      // for example TypeChanged
```

- **Fresh entities.** Loaded entities get new ids. Every `Entity` field of the loaded components and buffer elements is
  rewritten: a reference to a saved entity points at its copy, and any other non-null reference becomes `Entity.Null`.
- **Types by name and layout.** The stream names each component type by its namespace-qualified name and records its
  size, kind and a hash of its field layout. Loading finds the type (through `WorldReadOptions.TypeResolver` first, then
  the registered types, then the loaded assemblies) and compares size, kind and hash. The two programs may register
  their types in any order. A missing type fails with `MissingType`, a changed one with `TypeChanged`.
- **Renames.** A renamed type loads through `TypeResolver` as long as its layout is the same.
- **Generic component types** must be registered (read `ComponentType<T>.Value`) before loading.
- **Blobs.** Loaded blobs belong to the returned `WorldReadResult`. Dispose `result.Blobs` after the entities that use
  them are gone.
- `Read` advances a `NativeByteReader` past one world, so several saves can sit one after another in one stream.

## Loading in sections

Tag every loaded entity with a marker, and unload the section later by query:

<!-- snippet: Serialization.cs#sections -->
```csharp
// Load additively with a marker, and unload by query later.
WorldSerializer.Read(other, some, new WorldReadOptions().AddToEachEntity(new Section3()));
other.DestroyEntities(other.Query().With<Section3>().Build());
```

## Limits

- The stream uses the machine's byte order. A mismatch is detected, not converted.
- `Entity` values inside blob assets are not remapped.
- Loaded chunks get the loading world's current version as their change version.
- A query save does not follow `LinkedEntityGroup` members that the query leaves out; their references load as
  `Entity.Null`.
- The layout hash covers field names, offsets and types, not attributes such as `[InternalBufferCapacity]`.
- In Debug builds, `WorldSerializer` checks the types it saves as reads against running jobs, and loading waits for
  jobs per archetype like any other create.

[Performance](performance.md#saving-and-loading) has the measured costs.

<!-- pager -->

---

Previous: [Transforms](transforms.md) · [All pages](index.md) · Next: [The Unity Way: One Source on Unity 7 and .NET 10](unity-entities.md)
