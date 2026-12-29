# Frent.Native API reference

Generated from the public surface of `Frent.Native.dll` and its XML doc comments by
`Frent.Native.Docs/ApiReference`. Do not edit by hand; run

```sh
dotnet run -c Release --project Frent.Native.Docs/ApiReference -- docs/native/api-reference.md
```

Members whose doc comment says nothing are listed with their signature only. The guides in this folder explain
how the pieces fit together; this page is for looking up a signature.

- [Frent.Native](#namespace-frentnative)
  - [Archetype](#struct-archetype)
  - [BeginInitializationCommandBuffer](#struct-begininitializationcommandbuffer)
  - [BeginPresentationCommandBuffer](#struct-beginpresentationcommandbuffer)
  - [BeginSimulationCommandBuffer](#struct-beginsimulationcommandbuffer)
  - [BlobArray&lt;T&gt;](#struct-blobarrayt)
  - [BlobAssetReference&lt;T&gt;](#struct-blobassetreferencet)
  - [BlobBuilder](#struct-blobbuilder)
  - [BlobBuilderArray&lt;T&gt;](#struct-blobbuilderarrayt)
  - [BlobHash](#static-class-blobhash)
  - [BlobPtr&lt;T&gt;](#struct-blobptrt)
  - [BlobString](#struct-blobstring)
  - [BufferAccessor&lt;T&gt;](#struct-bufferaccessort)
  - [BufferLookup&lt;T&gt;](#struct-bufferlookupt)
  - [ChunkComponentType&lt;T&gt;](#static-class-chunkcomponenttypet)
  - [ChunkEntities](#struct-chunkentities)
  - [ChunkEntityEnumerator](#struct-chunkentityenumerator)
  - [ChunkIndexInQueryAttribute](#class-chunkindexinqueryattribute)
  - [ChunkIterator](#struct-chunkiterator)
  - [ChunkRun&lt;T1, T2, T3, T4, T5, T6&gt;](#struct-chunkrunt1-t2-t3-t4-t5-t6)
  - [ChunkRun&lt;T1, T2, T3, T4, T5&gt;](#struct-chunkrunt1-t2-t3-t4-t5)
  - [ChunkRun&lt;T1, T2, T3, T4&gt;](#struct-chunkrunt1-t2-t3-t4)
  - [ChunkRun&lt;T1, T2, T3&gt;](#struct-chunkrunt1-t2-t3)
  - [ChunkRun&lt;T1, T2&gt;](#struct-chunkrunt1-t2)
  - [ChunkRun&lt;T1&gt;](#struct-chunkrunt1)
  - [ChunkRunEnumerator&lt;T1, T2, T3, T4, T5, T6&gt;](#struct-chunkrunenumeratort1-t2-t3-t4-t5-t6)
  - [ChunkRunEnumerator&lt;T1, T2, T3, T4, T5&gt;](#struct-chunkrunenumeratort1-t2-t3-t4-t5)
  - [ChunkRunEnumerator&lt;T1, T2, T3, T4&gt;](#struct-chunkrunenumeratort1-t2-t3-t4)
  - [ChunkRunEnumerator&lt;T1, T2, T3&gt;](#struct-chunkrunenumeratort1-t2-t3)
  - [ChunkRunEnumerator&lt;T1, T2&gt;](#struct-chunkrunenumeratort1-t2)
  - [ChunkRunEnumerator&lt;T1&gt;](#struct-chunkrunenumeratort1)
  - [ChunkRunJob&lt;TJob, T1, T2, T3, T4, T5, T6&gt;](#struct-chunkrunjobtjob-t1-t2-t3-t4-t5-t6)
  - [ChunkRunJob&lt;TJob, T1, T2, T3, T4, T5&gt;](#struct-chunkrunjobtjob-t1-t2-t3-t4-t5)
  - [ChunkRunJob&lt;TJob, T1, T2, T3, T4&gt;](#struct-chunkrunjobtjob-t1-t2-t3-t4)
  - [ChunkRunJob&lt;TJob, T1, T2, T3&gt;](#struct-chunkrunjobtjob-t1-t2-t3)
  - [ChunkRunJob&lt;TJob, T1, T2&gt;](#struct-chunkrunjobtjob-t1-t2)
  - [ChunkRunJob&lt;TJob, T1&gt;](#struct-chunkrunjobtjob-t1)
  - [ChunkRuns&lt;T1, T2, T3, T4, T5, T6&gt;](#struct-chunkrunst1-t2-t3-t4-t5-t6)
  - [ChunkRuns&lt;T1, T2, T3, T4, T5&gt;](#struct-chunkrunst1-t2-t3-t4-t5)
  - [ChunkRuns&lt;T1, T2, T3, T4&gt;](#struct-chunkrunst1-t2-t3-t4)
  - [ChunkRuns&lt;T1, T2, T3&gt;](#struct-chunkrunst1-t2-t3)
  - [ChunkRuns&lt;T1, T2&gt;](#struct-chunkrunst1-t2)
  - [ChunkRuns&lt;T1&gt;](#struct-chunkrunst1)
  - [ChunkView](#struct-chunkview)
  - [CleanupEntity](#struct-cleanupentity)
  - [ComponentAccess](#struct-componentaccess)
  - [ComponentKind](#enum-componentkind)
  - [ComponentLookup&lt;T&gt;](#struct-componentlookupt)
  - [ComponentType](#struct-componenttype)
  - [ComponentType&lt;T&gt;](#static-class-componenttypet)
  - [DependencyHandle](#struct-dependencyhandle)
  - [DynamicBuffer&lt;T&gt;](#struct-dynamicbuffert)
  - [EndInitializationCommandBuffer](#struct-endinitializationcommandbuffer)
  - [EndPresentationCommandBuffer](#struct-endpresentationcommandbuffer)
  - [EndSimulationCommandBuffer](#struct-endsimulationcommandbuffer)
  - [Entity](#struct-entity)
  - [EntityCommandBuffer](#struct-entitycommandbuffer)
  - [EntityCommandBuffer.ParallelWriter](#struct-entitycommandbufferparallelwriter)
  - [EntityIndexInChunkAttribute](#class-entityindexinchunkattribute)
  - [EntityIndexInQueryAttribute](#class-entityindexinqueryattribute)
  - [EntityReferences](#static-class-entityreferences)
  - [ForEachKernels](#static-class-foreachkernels)
  - [HostJobSystem](#class-hostjobsystem)
  - [IBufferElementData](#interface-ibufferelementdata)
  - [IChunkJob](#interface-ichunkjob)
  - [IChunkJob&lt;T1, T2, T3, T4, T5, T6&gt;](#interface-ichunkjobt1-t2-t3-t4-t5-t6)
  - [IChunkJob&lt;T1, T2, T3, T4, T5&gt;](#interface-ichunkjobt1-t2-t3-t4-t5)
  - [IChunkJob&lt;T1, T2, T3, T4&gt;](#interface-ichunkjobt1-t2-t3-t4)
  - [IChunkJob&lt;T1, T2, T3&gt;](#interface-ichunkjobt1-t2-t3)
  - [IChunkJob&lt;T1, T2&gt;](#interface-ichunkjobt1-t2)
  - [IChunkJob&lt;T1&gt;](#interface-ichunkjobt1)
  - [ICleanupComponent](#interface-icleanupcomponent)
  - [ICommandBufferPoint](#interface-icommandbufferpoint)
  - [IEnableableComponent](#interface-ienableablecomponent)
  - [IForEach&lt;T1, T2, T3, T4, T5, T6&gt;](#interface-iforeacht1-t2-t3-t4-t5-t6)
  - [IForEach&lt;T1, T2, T3, T4, T5&gt;](#interface-iforeacht1-t2-t3-t4-t5)
  - [IForEach&lt;T1, T2, T3, T4&gt;](#interface-iforeacht1-t2-t3-t4)
  - [IForEach&lt;T1, T2, T3&gt;](#interface-iforeacht1-t2-t3)
  - [IForEach&lt;T1, T2&gt;](#interface-iforeacht1-t2)
  - [IForEach&lt;T1&gt;](#interface-iforeacht1)
  - [IForEachWithEntity&lt;T1, T2, T3, T4, T5, T6&gt;](#interface-iforeachwithentityt1-t2-t3-t4-t5-t6)
  - [IForEachWithEntity&lt;T1, T2, T3, T4, T5&gt;](#interface-iforeachwithentityt1-t2-t3-t4-t5)
  - [IForEachWithEntity&lt;T1, T2, T3, T4&gt;](#interface-iforeachwithentityt1-t2-t3-t4)
  - [IForEachWithEntity&lt;T1, T2, T3&gt;](#interface-iforeachwithentityt1-t2-t3)
  - [IForEachWithEntity&lt;T1, T2&gt;](#interface-iforeachwithentityt1-t2)
  - [IForEachWithEntity&lt;T1&gt;](#interface-iforeachwithentityt1)
  - [IJobEntity](#interface-ijobentity)
  - [InitializationGroup](#struct-initializationgroup)
  - [InternalBufferCapacityAttribute](#class-internalbuffercapacityattribute)
  - [IParallelForJob](#interface-iparallelforjob)
  - [ISharedComponentData](#interface-isharedcomponentdata)
  - [ISystem](#interface-isystem)
  - [ISystemGroup](#interface-isystemgroup)
  - [JobEntityRuntime](#static-class-jobentityruntime)
  - [JobHandle](#struct-jobhandle)
  - [JobSafety](#static-class-jobsafety)
  - [LinkedEntityGroup](#struct-linkedentitygroup)
  - [LoadedBlobAssets](#struct-loadedblobassets)
  - [NativeAllocator](#struct-nativeallocator)
  - [NativeByteReader](#struct-nativebytereader)
  - [NativeByteWriter](#struct-nativebytewriter)
  - [NativeJobs](#static-class-nativejobs)
  - [NativeQuery](#struct-nativequery)
  - [NativeQuery&lt;T1, T2, T3, T4, T5, T6&gt;](#struct-nativequeryt1-t2-t3-t4-t5-t6)
  - [NativeQuery&lt;T1, T2, T3, T4, T5&gt;](#struct-nativequeryt1-t2-t3-t4-t5)
  - [NativeQuery&lt;T1, T2, T3, T4&gt;](#struct-nativequeryt1-t2-t3-t4)
  - [NativeQuery&lt;T1, T2, T3&gt;](#struct-nativequeryt1-t2-t3)
  - [NativeQuery&lt;T1, T2&gt;](#struct-nativequeryt1-t2)
  - [NativeQuery&lt;T1&gt;](#struct-nativequeryt1)
  - [NativeWorld](#struct-nativeworld)
  - [PipelineSystemId](#struct-pipelinesystemid)
  - [PlaybackPoint](#struct-playbackpoint)
  - [Prefab](#struct-prefab)
  - [PresentationGroup](#struct-presentationgroup)
  - [QueryBuilder](#struct-querybuilder)
  - [QueryBuilder&lt;T1, T2, T3, T4, T5, T6&gt;](#struct-querybuildert1-t2-t3-t4-t5-t6)
  - [QueryBuilder&lt;T1, T2, T3, T4, T5&gt;](#struct-querybuildert1-t2-t3-t4-t5)
  - [QueryBuilder&lt;T1, T2, T3, T4&gt;](#struct-querybuildert1-t2-t3-t4)
  - [QueryBuilder&lt;T1, T2, T3&gt;](#struct-querybuildert1-t2-t3)
  - [QueryBuilder&lt;T1, T2&gt;](#struct-querybuildert1-t2)
  - [QueryBuilder&lt;T1&gt;](#struct-querybuildert1)
  - [QueryDesc](#struct-querydesc)
  - [QueryEntities](#struct-queryentities)
  - [QueryEntityEnumerator](#struct-queryentityenumerator)
  - [QueryOptions](#enum-queryoptions)
  - [ScheduleOptions](#struct-scheduleoptions)
  - [SharedComponentType&lt;T&gt;](#static-class-sharedcomponenttypet)
  - [SimulationGroup](#struct-simulationgroup)
  - [SystemContext](#struct-systemcontext)
  - [SystemDesc](#struct-systemdesc)
  - [SystemId](#struct-systemid)
  - [SystemPipeline](#class-systempipeline)
  - [SystemScheduler](#class-systemscheduler)
  - [UpdateAfterAttribute](#class-updateafterattribute)
  - [UpdateBeforeAttribute](#class-updatebeforeattribute)
  - [UpdateInGroupAttribute](#class-updateingroupattribute)
  - [WithAllAttribute](#class-withallattribute)
  - [WithAnyAttribute](#class-withanyattribute)
  - [WithDisabledAttribute](#class-withdisabledattribute)
  - [WithNoneAttribute](#class-withnoneattribute)
  - [WithOptionsAttribute](#class-withoptionsattribute)
  - [WithPresentAttribute](#class-withpresentattribute)
  - [WorldReadError](#enum-worldreaderror)
  - [WorldReadFailure](#struct-worldreadfailure)
  - [WorldReadOptions](#class-worldreadoptions)
  - [WorldReadResult](#struct-worldreadresult)
  - [WorldSerializationException](#class-worldserializationexception)
  - [WorldSerializer](#static-class-worldserializer)
  - [WorldWriteOptions](#class-worldwriteoptions)
- [Frent.Native.Mathematics](#namespace-frentnativemathematics)
  - [float3](#struct-float3)
  - [float3x3](#struct-float3x3)
  - [float4](#struct-float4)
  - [float4x4](#struct-float4x4)
  - [math](#static-class-math)
  - [quaternion](#struct-quaternion)
- [Frent.Native.Transforms](#namespace-frentnativetransforms)
  - [Child](#struct-child)
  - [ChildLocalToWorldJob](#struct-childlocaltoworldjob)
  - [LocalToWorld](#struct-localtoworld)
  - [LocalToWorldPass](#struct-localtoworldpass)
  - [LocalToWorldSystem](#struct-localtoworldsystem)
  - [LocalTransform](#struct-localtransform)
  - [MarkTransformHierarchyJob](#struct-marktransformhierarchyjob)
  - [Parent](#struct-parent)
  - [ParentSystem](#struct-parentsystem)
  - [PostTransformMatrix](#struct-posttransformmatrix)
  - [PreviousParent](#struct-previousparent)
  - [RootLocalToWorldJob](#struct-rootlocaltoworldjob)
  - [Static](#struct-static)
  - [TransformHelpers](#static-class-transformhelpers)
  - [TransformSystemIds](#struct-transformsystemids)
  - [TransformSystems](#static-class-transformsystems)
  - [WideChildLocalToWorldJob](#struct-widechildlocaltoworldjob)
  - [WideTransformNode](#struct-widetransformnode)

## Namespace Frent.Native

### struct Archetype

```csharp
public readonly struct Archetype : IEquatable<Archetype>
```

Handle to an archetype (a unique set of component types). Valid until the world is disposed.

| Member | Description |
|---|---|
| `bool IsValid { get; }` | True when this handle refers to an archetype. |
| `int ChunkCapacity { get; }` | Entities per 16 KiB chunk. |
| `int ChunkCount { get; }` | Number of chunks currently owned. |
| `int ComponentCount { get; }` | Number of component types, tags included. |
| `int EntityCount { get; }` | Number of entities. |
| `int Index { get; }` | Index of the archetype in its world (creation order). |
| `ChunkView GetChunk(int i)` | The i-th chunk of the archetype. |
| `ComponentType GetComponentType(int i)` | The i-th component type (ascending type index order). |
| `bool Has(ComponentType type)` | True when the archetype contains `type`. |
| `static bool operator !=(Archetype a, Archetype b)` | Reference inequality. |
| `static bool operator ==(Archetype a, Archetype b)` | Reference equality. |

### struct BeginInitializationCommandBuffer

```csharp
public struct BeginInitializationCommandBuffer : ICommandBufferPoint
```

Plays back at the start of `InitializationGroup`.

### struct BeginPresentationCommandBuffer

```csharp
public struct BeginPresentationCommandBuffer : ICommandBufferPoint
```

Plays back at the start of `PresentationGroup`.

### struct BeginSimulationCommandBuffer

```csharp
public struct BeginSimulationCommandBuffer : ICommandBufferPoint
```

Plays back at the start of `SimulationGroup`.

### struct BlobArray&lt;T&gt;

```csharp
public struct BlobArray<T> where T : unmanaged
```

An array inside a blob: an offset relative to this field plus a length. Only valid where it lies, inside blob memory: always reach it by reference (`ref blob.Value.Items`) and never copy it into a local, since the offset counts from the field's own address. Filled through `BlobBuilder.Allocate`.

| Member | Description |
|---|---|
| `int Length { get; }` | Number of elements. |
| `ref T this[int index] { get; }` | Reference to element `index` (bounds checked with FRENT_NATIVE_CHECKS). Job-callable. |
| `T[] ToArray()` | Copies the elements into a managed array (main thread). |
| `void* GetUnsafePtr()` | Pointer to the first element (null when empty). Job-callable. |

### struct BlobAssetReference&lt;T&gt;

```csharp
public struct BlobAssetReference<T> : IEquatable<BlobAssetReference<T>> where T : unmanaged
```

Owner handle of an immutable blob whose root is a `T`. It is one pointer (8 bytes, blittable), so it can be a field of a component and be read from jobs (`BlobAssetReference.Value`). The memory comes from a `NativeAllocator` and lives until `BlobAssetReference.Dispose`; copies of the handle share it, so dispose once, after the last reader is done. Built with `BlobBuilder`, or loaded with `BlobAssetReference.Deserialize`.

| Member | Description |
|---|---|
| `bool IsCreated { get; }` | True when the handle points at a blob. |
| `int Length { get; }` | Payload bytes (root and everything it reaches). |
| `int SerializedSize { get; }` | Bytes written by `BlobAssetReference.Serialize`. |
| `ref T Value { get; }` | Reference to the root. Job-callable. Reach nested arrays, pointers and strings through this reference. |
| `static BlobAssetReference<T> Null { get; }` | The null reference. |
| `ulong Hash { get; }` | Content hash of the payload, computed when the blob was built or loaded. Identical contents give identical hashes. |
| `byte[] Serialize()` | The serialized blob as a managed array (main thread). |
| `static BlobAssetReference<T> Create(in T value, NativeAllocator allocator)` | A blob that holds a copy of `value` (for roots without arrays, pointers or strings). |
| `static BlobAssetReference<T> Deserialize(byte* data, int length, NativeAllocator allocator)` | Loads a serialized blob; throws (constant message) when it is invalid (see `BlobAssetReference.TryDeserialize`). |
| `static BlobAssetReference<T> Deserialize(byte[] data)` | Loads a serialized blob from a managed array with the default allocator (main thread). |
| `static BlobAssetReference<T> Deserialize(byte[] data, NativeAllocator allocator)` | Loads a serialized blob from a managed array (main thread). |
| `static bool TryDeserialize(byte* data, int length, NativeAllocator allocator, out BlobAssetReference<T> blob)` | Loads a serialized blob into new memory from `allocator`. False when the data is not a blob of a `T` root (magic, version, length or root size differ) or its content hash does not match. |
| `void Dispose()` | Frees the blob. Other copies of this handle dangle afterwards. |
| `void Serialize(byte* destination)` | Writes the blob to `destination` (`BlobAssetReference.SerializedSize` bytes): a 24-byte header (magic, format version, content hash, length, root size) and the payload as is, since every offset in a blob is relative. Byte order is the machine's. Job-callable. |
| `void* GetUnsafePtr()` | Pointer to the root. Job-callable. |
| `static bool operator !=(BlobAssetReference<T> a, BlobAssetReference<T> b)` | Different blobs. |
| `static bool operator ==(BlobAssetReference<T> a, BlobAssetReference<T> b)` | Same blob. |

### struct BlobBuilder

```csharp
public struct BlobBuilder : IDisposable
```

Builds a blob: `BlobBuilder.ConstructRoot` first, then `BlobBuilder.Allocate`, `BlobBuilder.Allocate` and `BlobBuilder.AllocateString` for fields that sit in memory this builder handed out (the root or an earlier allocation), and finally `BlobBuilder.CreateBlobAssetReference`, which lays every allocation out in one block, in allocation order, and writes the relative offsets. References returned by the builder stay valid until `BlobBuilder.Dispose` (memory comes in chunks that never move). All memory starts zeroed. Pointer code only, apart from the string overload.

| Member | Description |
|---|---|
| `BlobBuilder(NativeAllocator allocator, int chunkSize = 65536)` | Creates a builder whose scratch memory comes from `allocator`. |
| `const int DefaultChunkSize = 65536` | Default size of the builder's memory chunks. |
| `const int MaxAlignment = 16` | Largest supported alignment of a blob element type. |
| `bool IsCreated { get; }` | True until disposed. |
| `BlobAssetReference<T> CreateBlobAssetReference<T>(NativeAllocator allocator) where T : unmanaged` | Lays the allocations out in one block from `allocator` and returns the blob. The builder can be used again afterwards (more allocations make a bigger blob next time) or disposed. |
| `BlobBuilderArray<T> Allocate<T>(ref BlobArray<T> array, int length) where T : unmanaged` | Allocates `length` zeroed elements for `array`, which must lie in memory from this builder, and returns them for writing. |
| `BlobBuilderArray<T> Construct<T>(ref BlobArray<T> array, ReadOnlySpan<T> values) where T : unmanaged` | Allocates `array` from a span of values (main-thread convenience). |
| `BlobBuilderArray<T> Construct<T>(ref BlobArray<T> array, T* values, int length) where T : unmanaged` | Allocates `array` and copies `length` elements from `values`. |
| `ref T Allocate<T>(ref BlobPtr<T> ptr) where T : unmanaged` | Allocates the zeroed target of `ptr` (which must lie in memory from this builder) and returns it. |
| `ref T ConstructRoot<T>() where T : unmanaged` | Allocates the root (the first allocation of the blob) and returns a reference to it. |
| `void AllocateString(ref BlobString str, byte* utf8, int byteLength)` | Stores `byteLength` UTF-8 bytes (plus a terminating 0) in `str`. |
| `void AllocateString(ref BlobString str, string value)` | Stores `value` as UTF-8 in `str` (main thread). |
| `void Dispose()` | Frees the builder's scratch memory (not the blobs it created). |

### struct BlobBuilderArray&lt;T&gt;

```csharp
public readonly struct BlobBuilderArray<T> where T : unmanaged
```

The elements of an array allocated by a `BlobBuilder`, for writing them. Valid until the builder is disposed.

| Member | Description |
|---|---|
| `int Length { get; }` | Number of elements. |
| `ref T this[int index] { get; }` | Reference to element `index` in the builder's memory (bounds checked with FRENT_NATIVE_CHECKS). |
| `T* GetUnsafePtr()` | Pointer to the first element. |

### static class BlobHash

```csharp
public static class BlobHash
```

64-bit content hash of blob payloads (not cryptographic; pure pointer code, endian as stored).

| Member | Description |
|---|---|
| `static ulong Compute(void* data, long length)` | Hashes `length` bytes. Equal bytes give equal hashes on every machine of the same byte order. |

### struct BlobPtr&lt;T&gt;

```csharp
public struct BlobPtr<T> where T : unmanaged
```

A pointer inside a blob to one `T` elsewhere in the same blob (relative offset). Reach it by reference only (see `BlobArray`). Filled through `BlobBuilder.Allocate`.

| Member | Description |
|---|---|
| `bool IsValid { get; }` | True when the pointer was allocated. |
| `ref T Value { get; }` | Reference to the target. Job-callable. |
| `T* GetUnsafePtr()` | Pointer to the target (null when not allocated). Job-callable. |

### struct BlobString

```csharp
public struct BlobString
```

A UTF-8 string inside a blob (null-terminated). Reach it by reference only (see `BlobArray`); in particular do not pass it to string formatting, which copies the struct. Filled through `BlobBuilder.AllocateString`.

| Member | Description |
|---|---|
| `int Length { get; }` | Length in UTF-8 bytes, terminator excluded. |
| `byte* GetUnsafePtr()` | Pointer to the null-terminated UTF-8 bytes (null for a string never allocated). Job-callable. |
| `string ToString()` | Decodes the string (main thread). |

### struct BufferAccessor&lt;T&gt;

```csharp
public readonly struct BufferAccessor<T> where T : unmanaged
```

The buffers of one component type in one chunk, by row. Job-callable. Valid until the next structural change.

| Member | Description |
|---|---|
| `DynamicBuffer<T> this[int row] { get; }` | The buffer of row `row`. |
| `bool IsCreated { get; }` | False when the chunk lacks the buffer type. |
| `int Length { get; }` | Rows in the chunk. |

### struct BufferLookup&lt;T&gt;

```csharp
public struct BufferLookup<T> where T : unmanaged
```

Random access to one dynamic buffer type by entity, usable from jobs (pointer arithmetic only). Created on the main thread with `NativeWorld.GetBufferLookup`. Valid until the next structural change.

| Member | Description |
|---|---|
| `DynamicBuffer<T> this[Entity e] { get; }` | The entity's buffer. Throws (constant message) when the entity is dead or lacks it. Unless the lookup is read-only, bumps the chunk column's change version to the version captured at creation. |
| `bool IsReadOnly { get; }` | True when created read-only (the indexer then does not bump change versions). |
| `bool HasBuffer(Entity e)` | True when the entity is alive and has the buffer. |
| `bool IsBufferEnabled(Entity e)` | True when the entity has the buffer and it is enabled (always true for a buffer type that is not enableable). |
| `bool TryGetBuffer(Entity e, out DynamicBuffer<T> buffer)` | The entity's buffer when present. |
| `void SetBufferEnabled(Entity e, bool enabled)` | Enables or disables an enableable buffer (thread-safe for distinct entities). |

### static class ChunkComponentType&lt;T&gt;

```csharp
public static class ChunkComponentType<T> where T : unmanaged
```

Static cache of `T` registered as a chunk component: one value per chunk, shared by every entity in the chunk. A separate type index from `ComponentType`, so one struct can be both a regular and a chunk component. Main thread only.

| Member | Description |
|---|---|
| `static ComponentType Value { get; }` | The registered chunk component type for `T`. |

### struct ChunkEntities

```csharp
public readonly struct ChunkEntities
```

The entities of one chunk. A chunk stores only the 4-byte entity index per row; the indexer pairs it with the version from the world's entity table. Job-callable (pointer arithmetic only). Valid until the next structural change.

| Member | Description |
|---|---|
| `Entity this[int row] { get; }` | The entity in row `row`. No bounds check. |
| `int* Indices { get; }` | The raw entity index column (one `int` per row, 16-byte aligned). |

### struct ChunkEntityEnumerator

```csharp
public struct ChunkEntityEnumerator
```

Walks the rows of a chunk that pass the query's enabled-state filter (see `ChunkView.GetEnabledMask`). Job-callable. ulong* mask = stackalloc ulong[ChunkView.EnabledMaskWords]; var rows = new ChunkEntityEnumerator(chunk.GetEnabledMask(mask), mask, chunk.Count); while (rows.NextEntityIndex(out int i)) { ... }

| Member | Description |
|---|---|
| `ChunkEntityEnumerator(bool useEnabledMask, ulong* enabledMask, int chunkEntityCount)` | Starts before the first row. When `useEnabledMask` is false every row is visited. |
| `bool NextEntityIndex(out int index)` | The next row that passes; false when done. |
| `bool NextRun(out int start, out int end)` | The next run of consecutive rows that pass, [`start`, `end`); false when done. |

### class ChunkIndexInQueryAttribute

```csharp
public sealed class ChunkIndexInQueryAttribute : Attribute
```

On an `int` parameter of an `IJobEntity` Execute method: the index of the entity's chunk in the query (the `chunkIndexInQuery` of `IChunkJob`), a good command-buffer sort key.

| Member | Description |
|---|---|
| `ChunkIndexInQueryAttribute()` |  |

### struct ChunkIterator

```csharp
public struct ChunkIterator
```

Enumerator over the non-empty chunks of a query that pass its change filter. Also its own enumerable for `foreach`.

| Member | Description |
|---|---|
| `ChunkView Current { get; }` | The current chunk. |
| `int ChunkIndexInQuery { get; }` | Index of the current chunk within the query (0-based, archetype order then chunk order, skipped chunks counted). |
| `ChunkIterator GetEnumerator()` | Returns this iterator (for `foreach`). |
| `bool MoveNext()` | Advances to the next non-empty chunk. |

### struct ChunkRun&lt;T1, T2, T3, T4, T5, T6&gt;

```csharp
public readonly ref struct ChunkRun<T1, T2, T3, T4, T5, T6> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged where T6 : unmanaged
```

One run of consecutive matching rows in one chunk: typed spans of equal `ChunkRun.Length`, plus the chunk for entities, other columns and chunk components. Deconstructs into its spans: `foreach (var (c1, c2, c3, c4, c5, c6) in query.Chunks)`.

| Member | Description |
|---|---|
| `readonly ChunkView Chunk` | The chunk the run is in. |
| `readonly int Length` | Number of rows in the run. |
| `readonly int StartRow` | Row of the run's first entity in its chunk. |
| `Span<T1> Span1 { get; }` | The run's `T1` values. |
| `Span<T2> Span2 { get; }` | The run's `T2` values. |
| `Span<T3> Span3 { get; }` | The run's `T3` values. |
| `Span<T4> Span4 { get; }` | The run's `T4` values. |
| `Span<T5> Span5 { get; }` | The run's `T5` values. |
| `Span<T6> Span6 { get; }` | The run's `T6` values. |
| `Entity EntityAt(int i)` | The entity of row `i` of the run. |
| `void Deconstruct(out Span<T1> c1, out Span<T2> c2, out Span<T3> c3, out Span<T4> c4, out Span<T5> c5, out Span<T6> c6)` | The run's spans. |

### struct ChunkRun&lt;T1, T2, T3, T4, T5&gt;

```csharp
public readonly ref struct ChunkRun<T1, T2, T3, T4, T5> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged
```

One run of consecutive matching rows in one chunk: typed spans of equal `ChunkRun.Length`, plus the chunk for entities, other columns and chunk components. Deconstructs into its spans: `foreach (var (c1, c2, c3, c4, c5) in query.Chunks)`.

| Member | Description |
|---|---|
| `readonly ChunkView Chunk` | The chunk the run is in. |
| `readonly int Length` | Number of rows in the run. |
| `readonly int StartRow` | Row of the run's first entity in its chunk. |
| `Span<T1> Span1 { get; }` | The run's `T1` values. |
| `Span<T2> Span2 { get; }` | The run's `T2` values. |
| `Span<T3> Span3 { get; }` | The run's `T3` values. |
| `Span<T4> Span4 { get; }` | The run's `T4` values. |
| `Span<T5> Span5 { get; }` | The run's `T5` values. |
| `Entity EntityAt(int i)` | The entity of row `i` of the run. |
| `void Deconstruct(out Span<T1> c1, out Span<T2> c2, out Span<T3> c3, out Span<T4> c4, out Span<T5> c5)` | The run's spans. |

### struct ChunkRun&lt;T1, T2, T3, T4&gt;

```csharp
public readonly ref struct ChunkRun<T1, T2, T3, T4> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged
```

One run of consecutive matching rows in one chunk: typed spans of equal `ChunkRun.Length`, plus the chunk for entities, other columns and chunk components. Deconstructs into its spans: `foreach (var (c1, c2, c3, c4) in query.Chunks)`.

| Member | Description |
|---|---|
| `readonly ChunkView Chunk` | The chunk the run is in. |
| `readonly int Length` | Number of rows in the run. |
| `readonly int StartRow` | Row of the run's first entity in its chunk. |
| `Span<T1> Span1 { get; }` | The run's `T1` values. |
| `Span<T2> Span2 { get; }` | The run's `T2` values. |
| `Span<T3> Span3 { get; }` | The run's `T3` values. |
| `Span<T4> Span4 { get; }` | The run's `T4` values. |
| `Entity EntityAt(int i)` | The entity of row `i` of the run. |
| `void Deconstruct(out Span<T1> c1, out Span<T2> c2, out Span<T3> c3, out Span<T4> c4)` | The run's spans. |

### struct ChunkRun&lt;T1, T2, T3&gt;

```csharp
public readonly ref struct ChunkRun<T1, T2, T3> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged
```

One run of consecutive matching rows in one chunk: typed spans of equal `ChunkRun.Length`, plus the chunk for entities, other columns and chunk components. Deconstructs into its spans: `foreach (var (c1, c2, c3) in query.Chunks)`.

| Member | Description |
|---|---|
| `readonly ChunkView Chunk` | The chunk the run is in. |
| `readonly int Length` | Number of rows in the run. |
| `readonly int StartRow` | Row of the run's first entity in its chunk. |
| `Span<T1> Span1 { get; }` | The run's `T1` values. |
| `Span<T2> Span2 { get; }` | The run's `T2` values. |
| `Span<T3> Span3 { get; }` | The run's `T3` values. |
| `Entity EntityAt(int i)` | The entity of row `i` of the run. |
| `void Deconstruct(out Span<T1> c1, out Span<T2> c2, out Span<T3> c3)` | The run's spans. |

### struct ChunkRun&lt;T1, T2&gt;

```csharp
public readonly ref struct ChunkRun<T1, T2> where T1 : unmanaged where T2 : unmanaged
```

One run of consecutive matching rows in one chunk: typed spans of equal `ChunkRun.Length`, plus the chunk for entities, other columns and chunk components. Deconstructs into its spans: `foreach (var (c1, c2) in query.Chunks)`.

| Member | Description |
|---|---|
| `readonly ChunkView Chunk` | The chunk the run is in. |
| `readonly int Length` | Number of rows in the run. |
| `readonly int StartRow` | Row of the run's first entity in its chunk. |
| `Span<T1> Span1 { get; }` | The run's `T1` values. |
| `Span<T2> Span2 { get; }` | The run's `T2` values. |
| `Entity EntityAt(int i)` | The entity of row `i` of the run. |
| `void Deconstruct(out Span<T1> c1, out Span<T2> c2)` | The run's spans. |

### struct ChunkRun&lt;T1&gt;

```csharp
public readonly ref struct ChunkRun<T1> where T1 : unmanaged
```

One run of consecutive matching rows in one chunk: typed spans of equal `ChunkRun.Length`, plus the chunk for entities, other columns and chunk components. Deconstructs into its spans: `foreach (var (c1) in query.Chunks)`.

| Member | Description |
|---|---|
| `readonly ChunkView Chunk` | The chunk the run is in. |
| `readonly int Length` | Number of rows in the run. |
| `readonly int StartRow` | Row of the run's first entity in its chunk. |
| `Span<T1> Span1 { get; }` | The run's `T1` values. |
| `Entity EntityAt(int i)` | The entity of row `i` of the run. |
| `void Deconstruct(out Span<T1> c1)` | The run's spans. |

### struct ChunkRunEnumerator&lt;T1, T2, T3, T4, T5, T6&gt;

```csharp
public ref struct ChunkRunEnumerator<T1, T2, T3, T4, T5, T6> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged where T6 : unmanaged
```

Enumerator of `ChunkRun`; a ref struct, so it stays on the stack.

| Member | Description |
|---|---|
| `ChunkRun<T1, T2, T3, T4, T5, T6> Current { get; }` | The current run. |
| `bool MoveNext()` | Moves to the next run of passing rows. |

### struct ChunkRunEnumerator&lt;T1, T2, T3, T4, T5&gt;

```csharp
public ref struct ChunkRunEnumerator<T1, T2, T3, T4, T5> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged
```

Enumerator of `ChunkRun`; a ref struct, so it stays on the stack.

| Member | Description |
|---|---|
| `ChunkRun<T1, T2, T3, T4, T5> Current { get; }` | The current run. |
| `bool MoveNext()` | Moves to the next run of passing rows. |

### struct ChunkRunEnumerator&lt;T1, T2, T3, T4&gt;

```csharp
public ref struct ChunkRunEnumerator<T1, T2, T3, T4> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged
```

Enumerator of `ChunkRun`; a ref struct, so it stays on the stack.

| Member | Description |
|---|---|
| `ChunkRun<T1, T2, T3, T4> Current { get; }` | The current run. |
| `bool MoveNext()` | Moves to the next run of passing rows. |

### struct ChunkRunEnumerator&lt;T1, T2, T3&gt;

```csharp
public ref struct ChunkRunEnumerator<T1, T2, T3> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged
```

Enumerator of `ChunkRun`; a ref struct, so it stays on the stack.

| Member | Description |
|---|---|
| `ChunkRun<T1, T2, T3> Current { get; }` | The current run. |
| `bool MoveNext()` | Moves to the next run of passing rows. |

### struct ChunkRunEnumerator&lt;T1, T2&gt;

```csharp
public ref struct ChunkRunEnumerator<T1, T2> where T1 : unmanaged where T2 : unmanaged
```

Enumerator of `ChunkRun`; a ref struct, so it stays on the stack.

| Member | Description |
|---|---|
| `ChunkRun<T1, T2> Current { get; }` | The current run. |
| `bool MoveNext()` | Moves to the next run of passing rows. |

### struct ChunkRunEnumerator&lt;T1&gt;

```csharp
public ref struct ChunkRunEnumerator<T1> where T1 : unmanaged
```

Enumerator of `ChunkRun`; a ref struct, so it stays on the stack.

| Member | Description |
|---|---|
| `ChunkRun<T1> Current { get; }` | The current run. |
| `bool MoveNext()` | Moves to the next run of passing rows. |

### struct ChunkRunJob&lt;TJob, T1, T2, T3, T4, T5, T6&gt;

```csharp
public struct ChunkRunJob<TJob, T1, T2, T3, T4, T5, T6> : IChunkJob where TJob : struct, IChunkJob<T1, T2, T3, T4, T5, T6> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged where T6 : unmanaged
```

Wraps an `IChunkJob` as an `IChunkJob`. The typed schedule calls build it for you.

| Member | Description |
|---|---|
| `ChunkRunJob(TJob job, uint version, int readOnly)` | Wraps `job`. Main thread: it reads the component types' indices. |
| `TJob Job` | The wrapped job. After a serial run it holds the job's field changes. |
| `void Execute(in ChunkView chunk, int chunkIndexInQuery)` |  |

### struct ChunkRunJob&lt;TJob, T1, T2, T3, T4, T5&gt;

```csharp
public struct ChunkRunJob<TJob, T1, T2, T3, T4, T5> : IChunkJob where TJob : struct, IChunkJob<T1, T2, T3, T4, T5> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged
```

Wraps an `IChunkJob` as an `IChunkJob`. The typed schedule calls build it for you.

| Member | Description |
|---|---|
| `ChunkRunJob(TJob job, uint version, int readOnly)` | Wraps `job`. Main thread: it reads the component types' indices. |
| `TJob Job` | The wrapped job. After a serial run it holds the job's field changes. |
| `void Execute(in ChunkView chunk, int chunkIndexInQuery)` |  |

### struct ChunkRunJob&lt;TJob, T1, T2, T3, T4&gt;

```csharp
public struct ChunkRunJob<TJob, T1, T2, T3, T4> : IChunkJob where TJob : struct, IChunkJob<T1, T2, T3, T4> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged
```

Wraps an `IChunkJob` as an `IChunkJob`. The typed schedule calls build it for you.

| Member | Description |
|---|---|
| `ChunkRunJob(TJob job, uint version, int readOnly)` | Wraps `job`. Main thread: it reads the component types' indices. |
| `TJob Job` | The wrapped job. After a serial run it holds the job's field changes. |
| `void Execute(in ChunkView chunk, int chunkIndexInQuery)` |  |

### struct ChunkRunJob&lt;TJob, T1, T2, T3&gt;

```csharp
public struct ChunkRunJob<TJob, T1, T2, T3> : IChunkJob where TJob : struct, IChunkJob<T1, T2, T3> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged
```

Wraps an `IChunkJob` as an `IChunkJob`. The typed schedule calls build it for you.

| Member | Description |
|---|---|
| `ChunkRunJob(TJob job, uint version, int readOnly)` | Wraps `job`. Main thread: it reads the component types' indices. |
| `TJob Job` | The wrapped job. After a serial run it holds the job's field changes. |
| `void Execute(in ChunkView chunk, int chunkIndexInQuery)` |  |

### struct ChunkRunJob&lt;TJob, T1, T2&gt;

```csharp
public struct ChunkRunJob<TJob, T1, T2> : IChunkJob where TJob : struct, IChunkJob<T1, T2> where T1 : unmanaged where T2 : unmanaged
```

Wraps an `IChunkJob` as an `IChunkJob`. The typed schedule calls build it for you.

| Member | Description |
|---|---|
| `ChunkRunJob(TJob job, uint version, int readOnly)` | Wraps `job`. Main thread: it reads the component types' indices. |
| `TJob Job` | The wrapped job. After a serial run it holds the job's field changes. |
| `void Execute(in ChunkView chunk, int chunkIndexInQuery)` |  |

### struct ChunkRunJob&lt;TJob, T1&gt;

```csharp
public struct ChunkRunJob<TJob, T1> : IChunkJob where TJob : struct, IChunkJob<T1> where T1 : unmanaged
```

Wraps an `IChunkJob` as an `IChunkJob`. The typed schedule calls build it for you.

| Member | Description |
|---|---|
| `ChunkRunJob(TJob job, uint version, int readOnly)` | Wraps `job`. Main thread: it reads the component types' indices. |
| `TJob Job` | The wrapped job. After a serial run it holds the job's field changes. |
| `void Execute(in ChunkView chunk, int chunkIndexInQuery)` |  |

### struct ChunkRuns&lt;T1, T2, T3, T4, T5, T6&gt;

```csharp
public readonly struct ChunkRuns<T1, T2, T3, T4, T5, T6> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged where T6 : unmanaged
```

Enumerable over the typed row runs of a `NativeQuery` (main thread).

| Member | Description |
|---|---|
| `ChunkRunEnumerator<T1, T2, T3, T4, T5, T6> GetEnumerator()` | Starts the enumeration. |

### struct ChunkRuns&lt;T1, T2, T3, T4, T5&gt;

```csharp
public readonly struct ChunkRuns<T1, T2, T3, T4, T5> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged
```

Enumerable over the typed row runs of a `NativeQuery` (main thread).

| Member | Description |
|---|---|
| `ChunkRunEnumerator<T1, T2, T3, T4, T5> GetEnumerator()` | Starts the enumeration. |

### struct ChunkRuns&lt;T1, T2, T3, T4&gt;

```csharp
public readonly struct ChunkRuns<T1, T2, T3, T4> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged
```

Enumerable over the typed row runs of a `NativeQuery` (main thread).

| Member | Description |
|---|---|
| `ChunkRunEnumerator<T1, T2, T3, T4> GetEnumerator()` | Starts the enumeration. |

### struct ChunkRuns&lt;T1, T2, T3&gt;

```csharp
public readonly struct ChunkRuns<T1, T2, T3> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged
```

Enumerable over the typed row runs of a `NativeQuery` (main thread).

| Member | Description |
|---|---|
| `ChunkRunEnumerator<T1, T2, T3> GetEnumerator()` | Starts the enumeration. |

### struct ChunkRuns&lt;T1, T2&gt;

```csharp
public readonly struct ChunkRuns<T1, T2> where T1 : unmanaged where T2 : unmanaged
```

Enumerable over the typed row runs of a `NativeQuery` (main thread).

| Member | Description |
|---|---|
| `ChunkRunEnumerator<T1, T2> GetEnumerator()` | Starts the enumeration. |

### struct ChunkRuns&lt;T1&gt;

```csharp
public readonly struct ChunkRuns<T1> where T1 : unmanaged
```

Enumerable over the typed row runs of a `NativeQuery` (main thread).

| Member | Description |
|---|---|
| `ChunkRunEnumerator<T1> GetEnumerator()` | Starts the enumeration. |

### struct ChunkView

```csharp
public struct ChunkView
```

What a job sees for one chunk: the entity count, the entities and typed column pointers. All members are job-callable (pointer arithmetic only). Valid until the next structural change.

| Member | Description |
|---|---|
| `ChunkEntities Entities` | The entities of the chunk (`ChunkView.Count` rows); index with `Entities[row]`. |
| `const int EnabledMaskWords = 64` | Words a buffer passed to `ChunkView.GetEnabledMask` must hold (a chunk has at most 4,096 rows). |
| `int Count` | Number of entities in the chunk. |
| `int ThreadIndex` | Index of the thread that runs this chunk, in [0, `EntityCommandBuffer.ThreadSlotCount`), set by the .NET parallel scheduler (`NativeQuery.ScheduleParallel`, `NativeQuery.RunChunks`); -1 when unknown (for example a chunk from `NativeQuery.GetChunk`). Pass it to `EntityCommandBuffer.ParallelWriter.ForThread` to record into a per-thread buffer without atomics. |
| `Archetype Archetype { get; }` | The archetype the chunk belongs to. |
| `int Capacity { get; }` | Capacity of the chunk (entities). |
| `BufferAccessor<T> GetBufferAccessor<T>(ComponentType type) where T : unmanaged` | The dynamic buffers of `type` in this chunk (not created when absent). Job-callable. |
| `T GetSharedComponent<T>() where T : unmanaged` | The value of the shared component `T` in this chunk (see `ChunkView.GetSharedComponent`). .NET: reads `SharedComponentType`; under Burst pass the type captured on the main thread instead. |
| `T GetSharedComponent<T>(ComponentType type) where T : unmanaged` | The value of the shared component `type` (a `SharedComponentType` value) for every entity of this chunk, read from the world's value store without locks. Job-callable: with FRENT_NATIVE_CHECKS a missing type throws; without checks the result is default then. |
| `T* GetChunkComponentPtr<T>(ComponentType type) where T : unmanaged` | Pointer to this chunk's value of the chunk component `type`, or null when absent. Job-callable. |
| `T* GetComponents<T>(ComponentType type) where T : unmanaged` | Pointer to the column of `type`, or null when the chunk's archetype does not have it. |
| `bool DidChange(ComponentType type, uint sinceVersion)` | True when `type`'s column in this chunk was changed after `sinceVersion` (wrap-around safe). False when the type is absent. |
| `bool DidOrderChange(uint sinceVersion)` | True when this chunk's order version is newer than `sinceVersion`. |
| `bool GetEnabledMask(ulong* mask)` | Applies the enabled-state filter of the query this chunk came from (enableable components in With, Without, WithAny and WithDisabled). Returns false when every row passes: then `mask` is not written and the job processes rows 0..Count-1 as usual. Returns true when `mask` (at least `ChunkView.EnabledMaskWords` ulongs, bit `row` of word `row / 64`) holds the rows that pass; iterate it with `ChunkEntityEnumerator`. A chunk not obtained from a query (or from a query without enableable types) always returns false. Job-callable. |
| `bool Has(ComponentType type)` | True when the chunk's archetype has `type`. |
| `bool HasChunkComponent(ComponentType type)` | True when this chunk has the chunk component `type`. Job-callable. |
| `bool HasSharedComponent(ComponentType type)` | True when this chunk has the shared component `type`. Job-callable. |
| `bool IsComponentEnabled(ComponentType type, int row)` | True when row `row` has `type` enabled. True for a present type that is not enableable; false when the chunk lacks the type. Job-callable. |
| `int CountDisabled(ComponentType type)` | Number of rows whose `type` is disabled (0 when absent or not enableable). Job-callable. |
| `int GetSharedComponentIndex(ComponentType type)` | The value index of the shared component `type` for every entity of this chunk (all rows of a chunk share it; 0 = default), or -1 when the chunk lacks it. Job-callable (no locks). |
| `int GetSharedComponentIndex<T>() where T : unmanaged` | The value index of the shared component `T` in this chunk, or -1 when absent. Job-callable (.NET: reads `SharedComponentType`). |
| `ref T GetChunkComponent<T>(ComponentType type) where T : unmanaged` | Reference to this chunk's value of the chunk component `type` (a `ChunkComponentType` value), shared by every entity in the chunk. Job-callable: with FRENT_NATIVE_CHECKS a missing type throws; without checks the result is undefined then. Does not bump the change version: call `ChunkView.MarkChanged` after writing through it, or use `ChunkView.SetChunkComponent`. |
| `uint GetChangeVersion(ComponentType type)` | The change version of `type`'s column in this chunk (0 when absent). |
| `uint GetOrderVersion()` | The order version of this chunk (bumped on structural changes). |
| `ulong* GetEnableBits(ComponentType type)` | The raw enable bitset of `type` (bit set = enabled; bits past `ChunkView.Count` are undefined), or null when absent or not enableable. Read-only use: writing it directly breaks the chunk's disabled count. |
| `void MarkChanged(ComponentType type, uint version)` | Sets the change version of `type`'s column in this chunk. No-op when absent. |
| `void SetChunkComponent<T>(ComponentType type, in T value) where T : unmanaged` | Writes this chunk's value of the chunk component `type` and sets the chunk's change version for it to the world's current global version. Job-callable. With FRENT_NATIVE_CHECKS a missing type throws; without checks nothing is written then. |
| `void SetComponentEnabled(ComponentType type, int row, bool enabled, uint version)` | Enables or disables an enableable component of row `row`; bumps the column's change version to `version` when the state changes. Atomic per bit, so rows of one chunk may be toggled from several threads. Throws (constant message) when the type is absent or not enableable. Job-callable. |
| `void* GetComponentsRaw(ComponentType type)` | Untyped pointer to the column of `type`, or null when absent. |

### struct CleanupEntity

```csharp
public struct CleanupEntity
```

Tag that the world adds to a destroyed entity that still holds cleanup components (see `ICleanupComponent`). Queries may filter on it (`With<CleanupEntity>()`, `Without<CleanupEntity>()`), but user code cannot add or remove it, and an archetype cannot be created with it.

### struct ComponentAccess

```csharp
public struct ComponentAccess : IEquatable<ComponentAccess>
```

Blittable description of the component types a job reads and writes: two sorted lists of up to `ComponentAccess.MaxTypes` type indices (declaring a write removes the read). The world's dependency tracker makes a job wait for the last writer of each type it reads and for the last writer and the readers of each type it writes. An empty set (`default`, `ComponentAccess.Everything`) means "touches everything": the job waits for every job in flight, every later job waits for it, and every structural change completes it first.

| Member | Description |
|---|---|
| `const int MaxTypes = 32` | Capacity of the read list and of the write list. |
| `bool IsEverything { get; }` | True when no type is declared: the job is treated as touching everything. |
| `int ReadCount { get; }` | Number of read-only types. |
| `int WriteCount { get; }` | Number of written types. |
| `static ComponentAccess Everything { get; }` | The empty set: touches everything. |
| `ComponentAccess AndQuery(in QueryDesc query)` | A copy that also reads the query's types (see `ComponentAccess.FromQuery`). |
| `ComponentAccess AndRead(ComponentType type)` | A copy that also reads `type`. |
| `ComponentAccess AndRead<T>() where T : unmanaged` | A copy that also reads `T`. |
| `ComponentAccess AndWrite(ComponentType type)` | A copy that also writes `type`. |
| `ComponentAccess AndWrite<T>() where T : unmanaged` | A copy that also writes `T`. |
| `bool ConflictsWith(in ComponentAccess other)` | True when two jobs with these sets must not run at the same time. Pointer code only. |
| `bool Reads(ComponentType type)` | True when the type is in the read list. |
| `bool Writes(ComponentType type)` | True when the type is in the write list. |
| `int GetRead(int i)` | Type index of the i-th read-only type (ascending). |
| `int GetWrite(int i)` | Type index of the i-th written type (ascending). |
| `static ComponentAccess FromChunkJob(in QueryDesc query)` | What a chunk job over the query may do when it declares nothing: it writes every All and Any type and reads the other types the query looks at. `ComponentAccess.Everything` when they are more than `ComponentAccess.MaxTypes`. |
| `static ComponentAccess FromQuery(in QueryDesc query)` | Reads every type the query looks at: its All, Any, WithDisabled and WithPresent types, plus its enableable None types (it reads their enable bits) unless the query ignores the enabled state. The same set as `SystemDesc.ReadQuery`. |
| `static ComponentAccess FromSystem(in SystemDesc system)` | The reads and writes of a system description (an exclusive system touches everything). |
| `static ComponentAccess Read(ComponentType type)` | Reads `type`. |
| `static ComponentAccess Read<T>() where T : unmanaged` | Reads `T` (main thread: reads `ComponentType`). |
| `static ComponentAccess Write(ComponentType type)` | Writes `type`. |
| `static ComponentAccess Write<T>() where T : unmanaged` | Writes `T` (main thread: reads `ComponentType`). |
| `void AddQuery(in QueryDesc query)` | Adds the query's types as reads (see `ComponentAccess.FromQuery`; types already written stay written). |
| `void AddRead(ComponentType type)` | Adds a read-only type (no-op when already written). |
| `void AddWrite(ComponentType type)` | Adds a written type (moves it out of the read list). |
| `static ComponentAccess operator \|(in ComponentAccess a, in ComponentAccess b)` | Union (a type written by either side is written). |
| `static implicit operator ComponentAccess(in SystemDesc system)` | The access a system declares is what each of its jobs may touch. |

### enum ComponentKind

```csharp
public enum ComponentKind : byte
```

The storage kind of a component type.

- `Component = 0`: A regular per-entity component (or a tag when empty).
- `Shared = 1`: A shared component: entities are grouped into chunks by its value.
- `Chunk = 2`: A chunk component: one value per chunk.
- `Buffer = 3`: A dynamic buffer of elements per entity.

### struct ComponentLookup&lt;T&gt;

```csharp
public struct ComponentLookup<T> where T : unmanaged
```

Random access to one component type by entity, usable from jobs (pointer arithmetic only). Created on the main thread with `NativeWorld.GetComponentLookup`; it captures the component type and the world's global version at that time. Valid until the next structural change of the world. Concurrent reads are safe; concurrent writes are safe when every job writes distinct entities.

| Member | Description |
|---|---|
| `bool IsReadOnly { get; }` | True when created read-only (writes are rejected when checks are on). |
| `int TypeIndex { get; }` | The looked-up component type index. |
| `ref T this[Entity e] { get; }` | Reference to the component. With FRENT_NATIVE_CHECKS a dead entity or missing component throws; without checks it is undefined behaviour, so test with `ComponentLookup.HasComponent` first when unsure. Does not bump change versions. |
| `bool Exists(Entity e)` | True when the entity is alive. |
| `bool HasComponent(Entity e)` | True when the entity is alive and has the component. |
| `bool IsComponentEnabled(Entity e)` | True when the entity is alive, has the component and it is enabled. A component that is not enableable counts as enabled whenever present. Job-callable. |
| `bool TryGetComponent(Entity e, out T value)` | Copies the component out when present. |
| `void SetComponent(Entity e, in T value)` | Writes the component and bumps its chunk column's change version to the version captured at creation. |
| `void SetComponentEnabled(Entity e, bool enabled)` | Enables or disables the entity's enableable component without a structural change; bumps the chunk column's change version when the state changes. Thread-safe for distinct entities (the bit is set with a compare-and-swap, the chunk's disabled count with an interlocked add). Throws (constant message) when the entity is dead, lacks the component or the type is not enableable. Job-callable. |

### struct ComponentType

```csharp
public readonly struct ComponentType : IEquatable<ComponentType>
```

A registered component type: a dense global index plus its size and alignment. It is a plain value, so it can be captured on the main thread and carried into jobs.

| Member | Description |
|---|---|
| `readonly int Alignment` | Alignment in bytes (1 for tags). |
| `readonly int Size` | Size in bytes in a chunk. 0 for tag (empty) components. |
| `readonly int TypeIndex` | Global dense index, starting at 1. 0 means invalid. |
| `ComponentKind Kind { get; }` | The storage kind of this type. |
| `bool IsBuffer { get; }` | True for a dynamic buffer (the element type implements `IBufferElementData`). Its chunk column holds a 16-byte header plus the inline elements; `ComponentType.Size` is that column size. |
| `bool IsChunkComponent { get; }` | True for a chunk component (registered through `ChunkComponentType`): one value per chunk, stored in the chunk itself. It takes no per-entity column (`ComponentType.Size` is 0). |
| `bool IsCleanup { get; }` | True when the type implements `ICleanupComponent` (for a buffer: its element type does): a destroyed entity that holds it keeps it and stays alive until it is removed. |
| `bool IsEnableable { get; }` | True when the type implements `IEnableableComponent`: each entity can switch it on and off without a structural change, and queries skip entities whose instance is off. |
| `bool IsShared { get; }` | True for a shared component (the struct implements `ISharedComponentData`, or it was registered through `SharedComponentType`): entities with equal values share chunks, the value is stored once per world, and queries can filter by value. It takes no per-entity column (`ComponentType.Size` is 0). |
| `bool IsTag { get; }` | True for tag components (and shared and chunk components): no per-entity chunk space. |
| `bool IsValid { get; }` | True when this refers to a registered type (TypeIndex > 0). |
| `int BufferElementSize { get; }` | Size of one buffer element in bytes (0 when not a buffer). |
| `int BufferInlineCapacity { get; }` | Number of elements stored inside the chunk before the buffer moves to the heap (0 when not a buffer). |
| `int ElementSize { get; }` | Size of one value of the underlying struct: the value size of a shared or chunk component, the element size of a buffer, and `ComponentType.Size` for a regular component. |
| `static ComponentType Invalid { get; }` | The invalid component type (index 0). |
| `static int RegisteredCount { get; }` | Number of component types registered so far (the largest valid type index). |
| `static ComponentType FromType(Type type)` | Registers (or returns the existing registration of) `type`, which must be an unmanaged value type. Main thread / managed code only. Thread-safe. |
| `static Type GetManagedType(int typeIndex)` | Returns the managed `System.Type` a type index was registered for (diagnostics only). |
| `static bool operator !=(ComponentType a, ComponentType b)` | Inequality by type index. |
| `static bool operator ==(ComponentType a, ComponentType b)` | Equality by type index. |

### static class ComponentType&lt;T&gt;

```csharp
public static class ComponentType<T> where T : unmanaged
```

Static per-type cache of a component's `ComponentType`. Managed code registers the type on first use (thread-safe). In Unity, Burst code can read it too once managed code has used the type; a query that was built with it, or a job over it, is enough.

| Member | Description |
|---|---|
| `static ComponentType Value { get; }` | The registered component type for `T`. |

### struct DependencyHandle

```csharp
public readonly struct DependencyHandle
```

Waits on a set of systems of one `SystemScheduler` run. Blittable: it holds pointers to native completion counters, so a job can poll `DependencyHandle.IsCompleted`. `default` is always complete.

| Member | Description |
|---|---|
| `bool IsCompleted { get; }` | True once every system of the handle finished in this run (or a later one). Job-callable. |
| `int Count { get; }` | Number of systems this handle waits on. |
| `void Complete()` | Blocks the calling thread until `DependencyHandle.IsCompleted` (spins, then yields). .NET only. |

### struct DynamicBuffer&lt;T&gt;

```csharp
public struct DynamicBuffer<T> where T : unmanaged
```

A per-entity, variable-length list of `T` elements (a dynamic buffer component). The handle points at the buffer header inside the chunk, so it is valid only until the next structural change of the world (moving the entity moves the header; the elements on the heap stay put). In safety builds a handle taken by entity (`GetBuffer`, `AddBuffer`, `BufferLookup`) throws when used after its entity moved or died. Job-callable: growth allocates through the world's `NativeAllocator`. Different entities' buffers may be changed from different threads at once.

| Member | Description |
|---|---|
| `bool IsCreated { get; }` | True when the handle refers to a buffer. |
| `bool IsInline { get; }` | True while the elements live inside the chunk. |
| `int Capacity { get; }` | Number of elements that fit without growing. |
| `int InlineCapacity { get; }` | Elements stored inside the chunk before the buffer moves to the heap. |
| `int Length { get; }` | Number of elements. |
| `ref T this[int index] { get; }` | Reference to element `index` (bounds checked with FRENT_NATIVE_CHECKS). |
| `T* AsPointer()` | Pointer to the first element. Valid until the buffer grows or the entity moves (inline buffers). |
| `int Add(in T value)` | Appends an element; returns its index. |
| `void AddRange(T* values, int count)` | Appends `count` elements copied from `values`. |
| `void Clear()` | Sets the length to 0 (keeps the capacity). |
| `void CopyFrom(DynamicBuffer<T> other)` | Copies every element of `other` into this buffer (replacing its contents). |
| `void EnsureCapacity(int capacity)` | Makes room for at least `capacity` elements. |
| `void Insert(int index, in T value)` | Inserts an element at `index`, shifting the later ones up. |
| `void RemoveAt(int index)` | Removes element `index`, shifting the later ones down (keeps order). |
| `void RemoveAtSwapBack(int index)` | Removes element `index` by moving the last element into it (does not keep order). |
| `void RemoveRange(int index, int count)` | Removes `count` elements from `index`, keeping the order of the rest. |
| `void Resize(int length)` | Sets the length, growing when needed; new elements are zeroed. |
| `void ResizeUninitialized(int length)` | Sets the length, growing when needed. New elements are not initialised. |
| `void TrimExcess()` | Shrinks the heap block to the length, moving the elements back into the chunk when they fit. |

### struct EndInitializationCommandBuffer

```csharp
public struct EndInitializationCommandBuffer : ICommandBufferPoint
```

Plays back at the end of `InitializationGroup`.

### struct EndPresentationCommandBuffer

```csharp
public struct EndPresentationCommandBuffer : ICommandBufferPoint
```

Plays back at the end of `PresentationGroup`.

### struct EndSimulationCommandBuffer

```csharp
public struct EndSimulationCommandBuffer : ICommandBufferPoint
```

Plays back at the end of `SimulationGroup`.

### struct Entity

```csharp
public readonly struct Entity : IEquatable<Entity>
```

An 8-byte handle to an entity in a `NativeWorld`: a slot index plus a version that is bumped every time the slot is freed, so stale handles are detected. Version 0 is never a live version. Entities with a negative `Entity.Index` are deferred entities created by an `EntityCommandBuffer`; they are remapped to real entities during playback.

| Member | Description |
|---|---|
| `Entity(int index, int version)` | Creates an entity handle from raw parts. |
| `readonly int Index` | Slot in the world's entity table (negative for deferred command-buffer entities). |
| `readonly int Version` | Version of the slot this handle refers to. 0 is never live. |
| `bool IsDeferred { get; }` | True when this is a deferred entity created by an `EntityCommandBuffer` that has not been played back. |
| `bool IsNull { get; }` | True when this is `Entity.Null`. |
| `static Entity Null { get; }` | The null entity (index 0, version 0). Never refers to a live entity. |
| `static bool operator !=(Entity a, Entity b)` | Inequality by index and version. |
| `static bool operator ==(Entity a, Entity b)` | Equality by index and version. |

### struct EntityCommandBuffer

```csharp
public struct EntityCommandBuffer : IDisposable
```

Records structural changes (create, destroy, add, remove, set) to play back later on the main thread. The buffer is a handle over native memory: copy it freely, dispose it once. Every writer appends to its own contiguous native byte buffer: commands are stored unaligned as `{op, entity, component type, payload}`, with a sort key record only where the key changes. Commands recorded directly on the buffer play back first, in recording order; commands recorded through `EntityCommandBuffer.ParallelWriter` follow, stably sorted by their sort key (use the chunk index in the query), so playback order does not depend on thread timing or thread count as long as each sort key is written by one thread at a time. Playback groups the commands of each entity, so an entity changes archetype at most once however many components it gains or loses, and a buffer that only sets values takes a fast path with no grouping. `EntityCommandBuffer.Playback` empties the buffer and keeps its memory for reuse until `EntityCommandBuffer.Dispose` or `EntityCommandBuffer.ClearAndRelease`.

| Member | Description |
|---|---|
| `const int ThreadSlotCount = 128` | Number of per-thread buffers (valid thread indices for `EntityCommandBuffer.ParallelWriter.ForThread`). |
| `bool IsCreated { get; }` | True until disposed. |
| `bool IsEmpty { get; }` | True when nothing is recorded (main thread). |
| `int DeferredEntityCount { get; }` | Number of deferred entities created since the last playback. |
| `long RecordedBytes { get; }` | Bytes of recorded command data, sort key records included (main thread). |
| `Entity CreateEntity(Archetype archetype)` | Records creating an entity in `archetype`; returns a deferred entity usable in later commands of this buffer. |
| `Entity Instantiate(Entity prefab)` | Records instantiating `prefab` (see `NativeWorld.Instantiate`); returns a deferred entity for the copy (the root of the copied group) usable in later commands of this buffer. The source must be a real entity that is alive at playback; it is copied as it is when the copy's commands play. |
| `EntityCommandBuffer.ParallelWriter AsParallelWriter()` | A writer that many threads may use at once (see `EntityCommandBuffer.ParallelWriter`). |
| `int CountCommands()` | Number of recorded commands (main thread). |
| `static EntityCommandBuffer Create(NativeAllocator allocator)` | Creates a command buffer with the given allocator (usually the world's). |
| `void AddBuffer<T>(Entity e) where T : unmanaged` | Records adding an empty dynamic buffer of element type `T` (no-op at playback when present). |
| `void AddChunkComponent<T>(Entity e) where T : unmanaged` | Records adding the chunk component `T`; the entity sees the value of the chunk it lands in. Main thread. |
| `void AddChunkComponent<T>(Entity e, in T value) where T : unmanaged` | Records adding the chunk component `T` and writing `value` to the entity's final chunk. Main thread. |
| `void AddComponent(Entity e, ComponentType type)` | Records adding a zeroed component or tag. |
| `void AddComponent(NativeQuery query, ComponentType type)` | Records adding a zeroed component of `type` to every entity the query matches now (main thread). |
| `void AddComponent<T>(Entity e, ComponentType type, in T value) where T : unmanaged` | Records adding a component with an explicit type (job-safe). |
| `void AddComponent<T>(Entity e, in T value) where T : unmanaged` | Records adding a component (main thread: reads `ComponentType`). |
| `void AddComponent<T>(NativeQuery query) where T : unmanaged` | Records adding a zeroed `T` (or tag) to every entity the query matches now (main thread). |
| `void AddComponent<T>(NativeQuery query, in T value) where T : unmanaged` | Records adding `value` to every entity the query matches now (main thread). |
| `void AddSharedComponent<T>(Entity e) where T : unmanaged` | Records adding the shared component `T` at its default value (no-op when present). Main thread. |
| `void AddSharedComponent<T>(Entity e, T value) where T : unmanaged` | Records adding the shared component `T` with `value` (sets it when present). Main thread. |
| `void AppendToBuffer<T>(Entity e, ComponentType type, in T element) where T : unmanaged` | Records appending an element to the entity's dynamic buffer of `type`. |
| `void AppendToBuffer<T>(Entity e, in T element) where T : unmanaged` | Records appending an element to the entity's dynamic buffer (main thread: reads `ComponentType`). The buffer must exist when the command plays (it may be added earlier in this buffer). |
| `void Clear()` | Drops all recorded commands without playing them (keeps the buffer's memory for reuse). |
| `void ClearAndRelease()` | Drops all recorded commands and releases storage for later reallocation. All writers must be finished. |
| `void ClearBuffer(Entity e, ComponentType type)` | Records removing every element of the entity's dynamic buffer of `type`. |
| `void ClearBuffer<T>(Entity e) where T : unmanaged` | Records removing every element of the entity's dynamic buffer of `T` (it keeps its memory). Plays in order with the entity's other buffer commands. Main thread: reads `ComponentType`. |
| `void DestroyEntity(Entity e)` | Records destroying an entity (a no-op at playback when it no longer exists). |
| `void DestroyEntity(NativeQuery query)` | Records destroying every entity the query matches now (main thread). |
| `void Dispose()` | Frees the buffer's native memory. |
| `void Playback(ref NativeWorld world)` | Plays back all commands on `world` (main thread), then empties the buffer. |
| `void RemoveChunkComponent<T>(Entity e) where T : unmanaged` | Records removing the chunk component `T`. Main thread. |
| `void RemoveComponent(Entity e, ComponentType type)` | Records removing a component with an explicit type. |
| `void RemoveComponent(NativeQuery query, ComponentType type)` | Records removing `type` from every entity the query matches now (main thread). |
| `void RemoveComponent<T>(Entity e) where T : unmanaged` | Records removing a component (main thread: reads `ComponentType`). |
| `void RemoveComponent<T>(NativeQuery query) where T : unmanaged` | Records removing `T` from every entity the query matches now (main thread). |
| `void RemoveSharedComponent<T>(Entity e) where T : unmanaged` | Records removing the shared component `T`. Main thread. |
| `void SetBuffer<T>(Entity e, ComponentType type, ReadOnlySpan<T> elements) where T : unmanaged` | Records replacing the entity's dynamic buffer of `type` with `elements`. |
| `void SetBuffer<T>(Entity e, ReadOnlySpan<T> elements) where T : unmanaged` | Records replacing the entity's dynamic buffer of `T` with `elements` (copied now). The buffer must exist when the command plays (it may be added earlier in this buffer). |
| `void SetChunkComponent<T>(Entity e, in T value) where T : unmanaged` | Records writing `value` to the entity's (final) chunk; throws at playback when it lacks `T`. Main thread. |
| `void SetComponent<T>(Entity e, ComponentType type, in T value) where T : unmanaged` | Records setting a component with an explicit type. |
| `void SetComponent<T>(Entity e, in T value) where T : unmanaged` | Records setting a component (main thread: reads `ComponentType`). |
| `void SetComponent<T>(NativeQuery query, in T value) where T : unmanaged` | Records setting `value` on every entity the query matches now (main thread). |
| `void SetComponentEnabled(Entity e, ComponentType type, bool enabled)` | Records enabling or disabling an enableable component with an explicit type. |
| `void SetComponentEnabled(NativeQuery query, ComponentType type, bool enabled)` | Records enabling or disabling `type` on every entity the query matches now (main thread). |
| `void SetComponentEnabled<T>(Entity e, bool enabled) where T : unmanaged` | Records enabling or disabling an enableable component (main thread: reads `ComponentType`). |
| `void SetComponentEnabled<T>(NativeQuery query, bool enabled) where T : unmanaged` | Records enabling or disabling `T` on every entity the query matches now (main thread). |
| `void SetSharedComponent<T>(Entity e, T value) where T : unmanaged` | Records setting the shared component `T`; throws at playback when the entity lacks it. Main thread. |

### struct EntityCommandBuffer.ParallelWriter

```csharp
public readonly struct ParallelWriter
```

Recording handle for jobs. Every method takes a sort key; parallel commands play back stably sorted by it, and commands with one key keep their recording order. An unbound writer (`EntityCommandBuffer.AsParallelWriter`) needs no thread index, so it works from any thread, Burst jobs included: it appends to one of 64 buffers picked from the sort key, under a one-word spin lock. A writer bound with `EntityCommandBuffer.ParallelWriter.ForThread` appends to that thread's own buffer with no atomic operation at all; only one thread may use a given thread index at a time. Do not mix bound and unbound writers for one sort key. The overloads that take a `ComponentType` are Burst-safe; the others read `ComponentType`.

| Member | Description |
|---|---|
| `bool IsThreadBound { get; }` | True when bound to a per-thread buffer by `EntityCommandBuffer.ParallelWriter.ForThread`. |
| `Entity CreateEntity(int sortKey, Archetype archetype)` | Records creating an entity; returns a deferred entity. |
| `Entity Instantiate(int sortKey, Entity prefab)` | Records instantiating `prefab`; returns a deferred entity (Burst-safe). |
| `EntityCommandBuffer.ParallelWriter ForThread(int threadIndex)` | A writer bound to the per-thread buffer of `threadIndex` (for example `ChunkView.ThreadIndex`, or Unity's job worker thread index). Records without atomics. An index outside [0, `EntityCommandBuffer.ThreadSlotCount`) returns an unbound writer. |
| `void AddBuffer(int sortKey, Entity e, ComponentType type)` | Records adding an empty dynamic buffer of `type` (Burst-safe). |
| `void AddChunkComponent<T>(int sortKey, Entity e) where T : unmanaged` | Records adding the chunk component `T` (.NET only: reads `ChunkComponentType`). |
| `void AddChunkComponent<T>(int sortKey, Entity e, in T value) where T : unmanaged` | Records adding the chunk component `T` with a value for the entity's final chunk (.NET only). |
| `void AddComponent(int sortKey, Entity e, ComponentType type)` | Records adding a zeroed component or tag. |
| `void AddComponent<T>(int sortKey, Entity e, ComponentType type, in T value) where T : unmanaged` | Records adding a component with an explicit type (Burst-safe). |
| `void AddComponent<T>(int sortKey, Entity e, in T value) where T : unmanaged` | Records adding a component (.NET only: reads `ComponentType`). |
| `void AddSharedComponent<T>(int sortKey, Entity e) where T : unmanaged` | Records adding the shared component `T` at its default value (.NET only). |
| `void AddSharedComponent<T>(int sortKey, Entity e, T value) where T : unmanaged` | Records adding the shared component `T` with a value (.NET only: reads `SharedComponentType`). |
| `void AppendToBuffer<T>(int sortKey, Entity e, ComponentType type, in T element) where T : unmanaged` | Records appending an element to the entity's dynamic buffer of `type` (Burst-safe). |
| `void AppendToBuffer<T>(int sortKey, Entity e, in T element) where T : unmanaged` | Records appending an element to the entity's dynamic buffer (.NET only: reads `ComponentType`). |
| `void ClearBuffer(int sortKey, Entity e, ComponentType type)` | Records clearing the entity's dynamic buffer of `type` (Burst-safe). |
| `void ClearBuffer<T>(int sortKey, Entity e) where T : unmanaged` | Records clearing the entity's dynamic buffer of `T` (.NET only: reads `ComponentType`). |
| `void DestroyEntity(int sortKey, Entity e)` | Records destroying an entity. |
| `void RemoveChunkComponent<T>(int sortKey, Entity e) where T : unmanaged` | Records removing the chunk component `T` (.NET only). |
| `void RemoveComponent(int sortKey, Entity e, ComponentType type)` | Records removing a component. |
| `void RemoveComponent<T>(int sortKey, Entity e) where T : unmanaged` | Records removing a component (.NET only: reads `ComponentType`). |
| `void RemoveSharedComponent<T>(int sortKey, Entity e) where T : unmanaged` | Records removing the shared component `T` (.NET only). |
| `void SetBuffer<T>(int sortKey, Entity e, ComponentType type, ReadOnlySpan<T> elements) where T : unmanaged` | Records replacing the entity's dynamic buffer of `type` with `elements` (Burst-safe). |
| `void SetBuffer<T>(int sortKey, Entity e, ReadOnlySpan<T> elements) where T : unmanaged` | Records replacing the entity's dynamic buffer of `T` with `elements` (.NET only). |
| `void SetChunkComponent<T>(int sortKey, Entity e, in T value) where T : unmanaged` | Records writing the entity's (final) chunk value of `T` (.NET only). |
| `void SetComponent<T>(int sortKey, Entity e, ComponentType type, in T value) where T : unmanaged` | Records setting a component with an explicit type (Burst-safe). |
| `void SetComponent<T>(int sortKey, Entity e, in T value) where T : unmanaged` | Records setting a component (.NET only: reads `ComponentType`). |
| `void SetComponentEnabled(int sortKey, Entity e, ComponentType type, bool enabled)` | Records enabling or disabling an enableable component (Burst-safe). |
| `void SetComponentEnabled<T>(int sortKey, Entity e, bool enabled) where T : unmanaged` | Records enabling or disabling an enableable component (.NET only: reads `ComponentType`). |
| `void SetSharedComponent<T>(int sortKey, Entity e, T value) where T : unmanaged` | Records setting the shared component `T` (.NET only). |

### class EntityIndexInChunkAttribute

```csharp
public sealed class EntityIndexInChunkAttribute : Attribute
```

On an `int` parameter of an `IJobEntity` Execute method: the entity's row in its chunk.

| Member | Description |
|---|---|
| `EntityIndexInChunkAttribute()` |  |

### class EntityIndexInQueryAttribute

```csharp
public sealed class EntityIndexInQueryAttribute : Attribute
```

On an `int` parameter of an `IJobEntity` Execute method: the index of the entity among the entities the query passes (0..n-1, in chunk order), the same in serial and parallel runs.

| Member | Description |
|---|---|
| `EntityIndexInQueryAttribute()` |  |

### static class EntityReferences

```csharp
public static class EntityReferences
```

Declares where `Entity` values sit inside component types, so `NativeWorld.Instantiate` can redirect references between the entities it copies. When a group (or a single entity) is instantiated, every declared entity field of every copy whose value is one of the source entities is replaced with the copy of that entity; values that point outside the group are kept. Plain components are remapped only after they are registered: `EntityReferences.Register` finds the `Entity` fields of the type (nested structs included) by reflection, the other overloads take explicit byte offsets. Buffer element types (`IBufferElementData`) need no registration: their `Entity` fields are found automatically (so `LinkedEntityGroup` and any `struct Child : IBufferElementData { public Entity Value; }` are remapped); registering a buffer element type replaces the discovered offsets. Main thread / managed code; register before instantiating.

| Member | Description |
|---|---|
| `static int[] GetOffsets(ComponentType type)` | The byte offsets of the entity fields that Instantiate remaps for `type` (empty when none). |
| `static void Register(ComponentType type, int* byteOffsets, int count)` | Registers explicit byte offsets of `Entity` fields inside a component (or one buffer element) of `type`. |
| `static void Register<T>() where T : unmanaged` | Registers every `Entity` field of `T` (found by reflection, nested structs included). |
| `static void Register<T>(params int[] byteOffsets) where T : unmanaged` | Registers explicit byte offsets of `Entity` fields inside `T` (or inside one buffer element). |

### static class ForEachKernels

```csharp
public static class ForEachKernels
```

Called by code that Frent.Native.Generator writes. The .NET compiler runs a per-row `Execute` one row at a time; for jobs whose arithmetic allows it the generator writes a kernel that handles a vector of rows at once, with the same results bit for bit. Every ForEach row loop asks for the job's kernel first and runs the rows it leaves over through `Execute`. Not in the netstandard2.1 build: for Burst, com.frent.native has its own.

| Member | Description |
|---|---|
| `const int MaxStride = 16` | Most values per row (floats of one component) a kernel handles. |
| `static Vector<T> Max<T>(Vector<T> a, Vector<T> b)` | Math.Max for every value: NaN wins, and +0 is greater than -0. |
| `static Vector<T> Min<T>(Vector<T> a, Vector<T> b)` | Math.Min for every value: NaN wins, and -0 is less than +0 (Vector.Min differs per CPU before .NET 9). |
| `static Vector<int> LaneMask32(int stride, int lane, int vector)` | For rows of `stride` packed 4-byte values: all bits set where vector number `vector` holds value number `lane` of a row. |
| `static Vector<long> LaneMask64(int stride, int lane, int vector)` | `ForEachKernels.LaneMask32` for 8-byte values. |
| `static void Register(Assembly assembly, delegate*<Type, Type, void*> find)` |  |

### class HostJobSystem

```csharp
public abstract class HostJobSystem
```

Lets the job system of the engine that hosts the worlds (Unity's C# Job System, through the com.frent.native package) run jobs on a `NativeWorld` as safely as the world's own jobs. The engine schedules with its own handles, which the world's dependency tracker cannot see, so the two sides tell each other three things: the host calls `HostJobSystem.BeforeSchedule`, then schedules, then calls `HostJobSystem.JobsRunning`;while host jobs may be running, the world calls `HostJobSystem.Complete` before everything on the main thread that must not overlap them: a structural change, a command buffer playback, a dispose, a component read or write, a main-thread query loop, and a job of this library that conflicts with them;the host calls `HostJobSystem.JobsCompleted` once none of its jobs uses the world any more. A plain .NET program never connects a host and pays nothing for this. Main thread only, except where noted.

| Member | Description |
|---|---|
| `static HostJobSystem Current { get; }` | The connected host, or null (plain .NET). |
| `static bool HasJobs(NativeWorld world)` | True while the world's host jobs may still run (see `HostJobSystem.JobsRunning`). |
| `static void BeforeSchedule(NativeWorld world, in ComponentAccess access)` | Call before scheduling a host job that touches `access`: waits for the world's own .NET jobs that conflict with it and rethrows their errors. Cheap when none is running. |
| `static void Connect(HostJobSystem host)` | Connects `host` for every world of the process. A second host replaces the first one, which must have no job left on any world. |
| `static void JobsCompleted(NativeWorld world)` | No host job uses the world any more. No-op when none was announced. |
| `static void JobsRunning(NativeWorld world)` | The world has host jobs that may still run: from now on it calls `HostJobSystem.Complete` where they must be done first. No-op when it already does. |
| `static void SetNativeComplete(delegate* unmanaged<NativeWorld*, ComponentAccess*, void> complete)` |  |
| `static void SetState(NativeWorld world, void* state)` | Sets `HostJobSystem.GetState`. The host then hears of the world's dispose (`HostJobSystem.Watch`). |
| `static void Watch(NativeWorld world)` | The host keeps something about `world`, so it wants to hear of its dispose (`HostJobSystem.WorldDisposing`), whether a host job ever runs on it or not. |
| `static void* GetState(NativeWorld world)` | What the host keeps with `world`, or null: native memory of its own, which it frees in `HostJobSystem.WorldDisposing`. |

### interface IBufferElementData

```csharp
public interface IBufferElementData
```

Marks an unmanaged struct as the element type of a dynamic buffer component: each entity holds a variable-length list of elements, inline in the chunk up to `InternalBufferCapacityAttribute` elements (default 128 bytes worth) and on the world allocator's heap beyond that. Access it with `DynamicBuffer`.

### interface IChunkJob

```csharp
public interface IChunkJob
```

A job run once per chunk. Implement on a struct so calls are devirtualized and inlined.

| Member | Description |
|---|---|
| `void Execute(in ChunkView chunk, int chunkIndexInQuery)` | Processes one chunk. `chunkIndexInQuery` is stable for a given world state and is a good command-buffer sort key. |

### interface IChunkJob&lt;T1, T2, T3, T4, T5, T6&gt;

```csharp
public interface IChunkJob<T1, T2, T3, T4, T5, T6> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged where T6 : unmanaged
```

A job over runs of matching rows with typed spans: the typed counterpart of `IChunkJob`. Scheduled through `NativeQuery` (`RunChunks`, `ScheduleParallelChunks`, `ScheduleChunks`), which captures the component types, applies the enabled-state filter (rows that fail it are never in a run) and marks the columns changed, so the job holds only its own data.

| Member | Description |
|---|---|
| `void Execute(in ChunkRun<T1, T2, T3, T4, T5, T6> run, int chunkIndexInQuery)` | Processes one run of consecutive passing rows. A chunk may hand out several runs, all with the same `chunkIndexInQuery` (a good command buffer sort key); `run.Chunk.ThreadIndex` names the thread. |

### interface IChunkJob&lt;T1, T2, T3, T4, T5&gt;

```csharp
public interface IChunkJob<T1, T2, T3, T4, T5> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged
```

A job over runs of matching rows with typed spans: the typed counterpart of `IChunkJob`. Scheduled through `NativeQuery` (`RunChunks`, `ScheduleParallelChunks`, `ScheduleChunks`), which captures the component types, applies the enabled-state filter (rows that fail it are never in a run) and marks the columns changed, so the job holds only its own data.

| Member | Description |
|---|---|
| `void Execute(in ChunkRun<T1, T2, T3, T4, T5> run, int chunkIndexInQuery)` | Processes one run of consecutive passing rows. A chunk may hand out several runs, all with the same `chunkIndexInQuery` (a good command buffer sort key); `run.Chunk.ThreadIndex` names the thread. |

### interface IChunkJob&lt;T1, T2, T3, T4&gt;

```csharp
public interface IChunkJob<T1, T2, T3, T4> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged
```

A job over runs of matching rows with typed spans: the typed counterpart of `IChunkJob`. Scheduled through `NativeQuery` (`RunChunks`, `ScheduleParallelChunks`, `ScheduleChunks`), which captures the component types, applies the enabled-state filter (rows that fail it are never in a run) and marks the columns changed, so the job holds only its own data.

| Member | Description |
|---|---|
| `void Execute(in ChunkRun<T1, T2, T3, T4> run, int chunkIndexInQuery)` | Processes one run of consecutive passing rows. A chunk may hand out several runs, all with the same `chunkIndexInQuery` (a good command buffer sort key); `run.Chunk.ThreadIndex` names the thread. |

### interface IChunkJob&lt;T1, T2, T3&gt;

```csharp
public interface IChunkJob<T1, T2, T3> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged
```

A job over runs of matching rows with typed spans: the typed counterpart of `IChunkJob`. Scheduled through `NativeQuery` (`RunChunks`, `ScheduleParallelChunks`, `ScheduleChunks`), which captures the component types, applies the enabled-state filter (rows that fail it are never in a run) and marks the columns changed, so the job holds only its own data.

| Member | Description |
|---|---|
| `void Execute(in ChunkRun<T1, T2, T3> run, int chunkIndexInQuery)` | Processes one run of consecutive passing rows. A chunk may hand out several runs, all with the same `chunkIndexInQuery` (a good command buffer sort key); `run.Chunk.ThreadIndex` names the thread. |

### interface IChunkJob&lt;T1, T2&gt;

```csharp
public interface IChunkJob<T1, T2> where T1 : unmanaged where T2 : unmanaged
```

A job over runs of matching rows with typed spans: the typed counterpart of `IChunkJob`. Scheduled through `NativeQuery` (`RunChunks`, `ScheduleParallelChunks`, `ScheduleChunks`), which captures the component types, applies the enabled-state filter (rows that fail it are never in a run) and marks the columns changed, so the job holds only its own data.

| Member | Description |
|---|---|
| `void Execute(in ChunkRun<T1, T2> run, int chunkIndexInQuery)` | Processes one run of consecutive passing rows. A chunk may hand out several runs, all with the same `chunkIndexInQuery` (a good command buffer sort key); `run.Chunk.ThreadIndex` names the thread. |

### interface IChunkJob&lt;T1&gt;

```csharp
public interface IChunkJob<T1> where T1 : unmanaged
```

A job over runs of matching rows with typed spans: the typed counterpart of `IChunkJob`. Scheduled through `NativeQuery` (`RunChunks`, `ScheduleParallelChunks`, `ScheduleChunks`), which captures the component types, applies the enabled-state filter (rows that fail it are never in a run) and marks the columns changed, so the job holds only its own data.

| Member | Description |
|---|---|
| `void Execute(in ChunkRun<T1> run, int chunkIndexInQuery)` | Processes one run of consecutive passing rows. A chunk may hand out several runs, all with the same `chunkIndexInQuery` (a good command buffer sort key); `run.Chunk.ThreadIndex` names the thread. |

### interface ICleanupComponent

```csharp
public interface ICleanupComponent
```

Marks a component struct as a cleanup component. When an entity that holds cleanup components is destroyed, it is not freed: it keeps its handle and its cleanup component values, loses every other component and gains the `CleanupEntity` tag. It is freed for real once its last cleanup component is removed. Use this to run teardown logic (release native resources, unregister from external systems) for entities destroyed anywhere. A cleanup component may also implement `IEnableableComponent` (its enabled state survives the destroy), and a buffer element type that implements it makes a cleanup buffer (kept, contents included, on destroy).

### interface ICommandBufferPoint

```csharp
public interface ICommandBufferPoint
```

Marks a type (usually an empty struct) as a command buffer playback point of a `SystemPipeline`. It is sorted like a system; when the pipeline reaches it, it plays back every system's buffer for this point (`SystemContext.GetCommandBuffer`).

### interface IEnableableComponent

```csharp
public interface IEnableableComponent
```

Marks a component type as enableable: every entity holds an enabled bit for it (one bit per row in the chunk), which `NativeWorld.SetComponentEnabled`, `ComponentLookup.SetComponentEnabled` and `EntityCommandBuffer.SetComponentEnabled` flip without moving the entity. Queries treat a disabled component as absent unless built with `QueryOptions.IgnoreEnabledState`. A component starts enabled when added. Works for data components, tags and buffers.

### interface IForEach&lt;T1, T2, T3, T4, T5, T6&gt;

```csharp
public interface IForEach<T1, T2, T3, T4, T5, T6> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged where T6 : unmanaged
```

Per-entity job over 6 component(s); implement on a struct so the call is inlined.

| Member | Description |
|---|---|
| `void Execute(ref T1 c1, ref T2 c2, ref T3 c3, ref T4 c4, ref T5 c5, ref T6 c6)` | Processes one entity's components. |

### interface IForEach&lt;T1, T2, T3, T4, T5&gt;

```csharp
public interface IForEach<T1, T2, T3, T4, T5> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged
```

Per-entity job over 5 component(s); implement on a struct so the call is inlined.

| Member | Description |
|---|---|
| `void Execute(ref T1 c1, ref T2 c2, ref T3 c3, ref T4 c4, ref T5 c5)` | Processes one entity's components. |

### interface IForEach&lt;T1, T2, T3, T4&gt;

```csharp
public interface IForEach<T1, T2, T3, T4> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged
```

Per-entity job over 4 component(s); implement on a struct so the call is inlined.

| Member | Description |
|---|---|
| `void Execute(ref T1 c1, ref T2 c2, ref T3 c3, ref T4 c4)` | Processes one entity's components. |

### interface IForEach&lt;T1, T2, T3&gt;

```csharp
public interface IForEach<T1, T2, T3> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged
```

Per-entity job over 3 component(s); implement on a struct so the call is inlined.

| Member | Description |
|---|---|
| `void Execute(ref T1 c1, ref T2 c2, ref T3 c3)` | Processes one entity's components. |

### interface IForEach&lt;T1, T2&gt;

```csharp
public interface IForEach<T1, T2> where T1 : unmanaged where T2 : unmanaged
```

Per-entity job over 2 component(s); implement on a struct so the call is inlined.

| Member | Description |
|---|---|
| `void Execute(ref T1 c1, ref T2 c2)` | Processes one entity's components. |

### interface IForEach&lt;T1&gt;

```csharp
public interface IForEach<T1> where T1 : unmanaged
```

Per-entity job over 1 component(s); implement on a struct so the call is inlined.

| Member | Description |
|---|---|
| `void Execute(ref T1 c1)` | Processes one entity's components. |

### interface IForEachWithEntity&lt;T1, T2, T3, T4, T5, T6&gt;

```csharp
public interface IForEachWithEntity<T1, T2, T3, T4, T5, T6> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged where T6 : unmanaged
```

Per-entity job over 6 component(s) that also receives the entity.

| Member | Description |
|---|---|
| `void Execute(Entity entity, ref T1 c1, ref T2 c2, ref T3 c3, ref T4 c4, ref T5 c5, ref T6 c6)` | Processes one entity's components. |

### interface IForEachWithEntity&lt;T1, T2, T3, T4, T5&gt;

```csharp
public interface IForEachWithEntity<T1, T2, T3, T4, T5> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged
```

Per-entity job over 5 component(s) that also receives the entity.

| Member | Description |
|---|---|
| `void Execute(Entity entity, ref T1 c1, ref T2 c2, ref T3 c3, ref T4 c4, ref T5 c5)` | Processes one entity's components. |

### interface IForEachWithEntity&lt;T1, T2, T3, T4&gt;

```csharp
public interface IForEachWithEntity<T1, T2, T3, T4> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged
```

Per-entity job over 4 component(s) that also receives the entity.

| Member | Description |
|---|---|
| `void Execute(Entity entity, ref T1 c1, ref T2 c2, ref T3 c3, ref T4 c4)` | Processes one entity's components. |

### interface IForEachWithEntity&lt;T1, T2, T3&gt;

```csharp
public interface IForEachWithEntity<T1, T2, T3> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged
```

Per-entity job over 3 component(s) that also receives the entity.

| Member | Description |
|---|---|
| `void Execute(Entity entity, ref T1 c1, ref T2 c2, ref T3 c3)` | Processes one entity's components. |

### interface IForEachWithEntity&lt;T1, T2&gt;

```csharp
public interface IForEachWithEntity<T1, T2> where T1 : unmanaged where T2 : unmanaged
```

Per-entity job over 2 component(s) that also receives the entity.

| Member | Description |
|---|---|
| `void Execute(Entity entity, ref T1 c1, ref T2 c2)` | Processes one entity's components. |

### interface IForEachWithEntity&lt;T1&gt;

```csharp
public interface IForEachWithEntity<T1> where T1 : unmanaged
```

Per-entity job over 1 component(s) that also receives the entity.

| Member | Description |
|---|---|
| `void Execute(Entity entity, ref T1 c1)` | Processes one entity's components. |

### interface IJobEntity

```csharp
public interface IJobEntity
```

Marks a `partial struct` as a per-entity job for the Frent.Native.Generator source generator (Unity: IJobEntity). Declare one `Execute` method whose parameters say what the job reads and writes: `ref T` (read-write component), `in T` (read-only component), `DynamicBuffer` (by value or `ref`: read-write, `in`: read-only), `Entity`, and `int` parameters marked `EntityIndexInQueryAttribute`, `ChunkIndexInQueryAttribute` or `EntityIndexInChunkAttribute`. The generator adds a chunk-level implementation of `IChunkJob` plus `Run`, `ScheduleParallel`, `GetQueryDesc`, `CreateQuery`, `GetSystemDesc` and `Prepare`. Without the generator this interface does nothing.

### struct InitializationGroup

```csharp
public struct InitializationGroup : ISystemGroup
```

Root group that runs first (setup, input, spawning).

### class InternalBufferCapacityAttribute

```csharp
public sealed class InternalBufferCapacityAttribute : Attribute
```

Number of buffer elements stored inline in the chunk (default: 128 bytes / element size). 0 = always on the heap.

| Member | Description |
|---|---|
| `InternalBufferCapacityAttribute(int capacity)` | Sets the inline element count. |
| `int Capacity { get; }` | Inline element count. |

### interface IParallelForJob

```csharp
public interface IParallelForJob
```

A job over an index range, run by `NativeJobs.ParallelFor`. Implement on a struct. `threadIndex` in `IParallelForJob.Execute` is the running thread's index (see `ChunkView.ThreadIndex`), usable with `EntityCommandBuffer.ParallelWriter.ForThread`.

| Member | Description |
|---|---|
| `void Execute(int start, int end, int threadIndex)` | Processes indices [`start`, `end`). |

### interface ISharedComponentData

```csharp
public interface ISharedComponentData
```

Marks an unmanaged struct as a shared component: `ComponentType` registers it as shared. Entities with equal values (compared bytewise) are grouped into the same chunks, the value is stored once per world, and a query can be filtered by value so it skips every chunk with another value. Any struct can also be used as a shared component without this marker through `SharedComponentType`.

### interface ISystem

```csharp
public interface ISystem
```

A system: a struct functor the scheduler calls once per run. State in the struct persists between runs.

| Member | Description |
|---|---|
| `void Update(ref SystemContext context)` | Runs the system. Touch only the components declared in its `SystemDesc`. |

### interface ISystemGroup

```csharp
public interface ISystemGroup
```

Marks a type (usually an empty struct) as a system group of a `SystemPipeline`. A group's children are systems, other groups and playback points, sorted once by the ordering attributes. A group may sit in another group with `UpdateInGroupAttribute`; without it, it sits at the root.

### static class JobEntityRuntime

```csharp
public static class JobEntityRuntime
```

Helpers called by code that Frent.Native.Generator writes for `IJobEntity` structs. Main thread only.

| Member | Description |
|---|---|
| `static ComponentType RequireColumn(ComponentType type)` | Throws when `type` is a tag; Execute parameters need a column. |
| `static bool HasEnabledFilter(in NativeQuery query)` | True when the query filters rows by the enabled state of enableable components. |
| `static int FillEntityIndexBases(in NativeQuery query, int* bases)` | Refreshes the query's chunk cache and writes, for each cached chunk, the number of entities that pass the query in the chunks before it; `bases[count]` is the total. `bases` must hold `NativeQuery.UpdateChunkCache`() + 1 ints. Returns the chunk count. |
| `static int* AllocEntityIndexBases(in NativeQuery query, out int chunkCount)` | Refreshes the query's chunk cache and allocates (from the world's allocator) room for the entity index bases of `JobEntityRuntime.FillEntityIndexBases`: `chunkCount` + 1 ints. Free with `JobEntityRuntime.FreeEntityIndexBases` and the same `chunkCount`. |
| `static uint GetGlobalVersion(in NativeQuery query)` | The world's global version (the version that ForEach marks written columns with). |
| `static void FreeEntityIndexBases(in NativeQuery query, int* bases, int chunkCount)` | Frees memory from `JobEntityRuntime.AllocEntityIndexBases`. |

### struct JobHandle

```csharp
public readonly struct JobHandle : IEquatable<JobHandle>
```

A handle to an asynchronously scheduled job. Blittable: a pointer to a native job record plus the record's generation, so a handle that outlived its job (the record was recycled) reads as complete. `default` is complete. `JobHandle.IsCompleted` is job-callable (pointer code only); `JobHandle.Complete` runs on .NET threads: it runs the job (and any dependency nobody started yet) on the calling thread, or waits for the thread that runs it, and rethrows the job's exceptions (and those of finished dependencies nobody observed yet) in an `System.AggregateException`.

| Member | Description |
|---|---|
| `bool IsCompleted { get; }` | True when the job finished (or the handle is `default` or stale). Job-callable. |
| `static JobHandle CombineDependencies(JobHandle a, JobHandle b)` | A handle that completes when both complete. |
| `static JobHandle CombineDependencies(JobHandle a, JobHandle b, JobHandle c)` | A handle that completes when all three complete. |
| `static JobHandle CombineDependencies(JobHandle* handles, int count)` | A handle that completes when every handle in [`handles`, +`count`) completes. |
| `static JobHandle CombineDependencies(ReadOnlySpan<JobHandle> handles)` | A handle that completes when every handle in `handles` completes (main-thread convenience). |
| `static void CompleteAll(JobHandle* handles, int count)` | Completes every handle and rethrows all their exceptions together. |
| `static void CompleteAll(ReadOnlySpan<JobHandle> handles)` | Completes every handle and rethrows all their exceptions together (main-thread convenience). |
| `void Complete()` | Makes sure the job finished: claims and runs it (and its unstarted dependencies) on this thread when no thread started it yet, otherwise waits. Rethrows its exceptions once (later calls return normally). .NET only; may be called from inside another job. |
| `static bool operator !=(JobHandle a, JobHandle b)` | Different record or generation. |
| `static bool operator ==(JobHandle a, JobHandle b)` | Same record and generation. |

### static class JobSafety

```csharp
public static class JobSafety
```

Job conflict detection. Builds compiled with `FRENT_SAFETY` (Debug builds of Frent.Native) track, per world and per component type, which scheduled jobs read and write what until they are completed, and throw `System.InvalidOperationException` when code would race with such a job: main-thread component access, a job scheduled without a dependency on a conflicting job, a lookup used for a write it was not created for, a scheduled job touching a type its `ComponentAccess` does not declare, a command buffer played back while a job still records into it, and systems that touch types their `SystemDesc` does not declare. Release builds compile all of it away: no field, branch or call is left on any path.

| Member | Description |
|---|---|
| `static bool Enabled { get; }` | True when this build of Frent.Native was compiled with `FRENT_SAFETY` (Debug builds). |

### struct LinkedEntityGroup

```csharp
public struct LinkedEntityGroup : IBufferElementData
```

Dynamic buffer element that ties a group of entities to a root entity (put the buffer on the root; by convention its first element is the root itself). Instantiating the root instantiates every entity of the group, and `Entity` fields inside the copies that point at members of the source group are redirected to the matching copies (see `EntityReferences`). Destroying the root destroys every entity of its group.

| Member | Description |
|---|---|
| `LinkedEntityGroup(Entity value)` | Wraps an entity. |
| `Entity Value` | A member of the group. |
| `static implicit operator Entity(LinkedEntityGroup g)` | Unwraps the entity. |
| `static implicit operator LinkedEntityGroup(Entity e)` | Wraps an entity. |

### struct LoadedBlobAssets

```csharp
public struct LoadedBlobAssets : IDisposable
```

Owner of the blob assets that `WorldSerializer` loaded: every `BlobAssetReference` inside the loaded components points into a blob held here, and `LoadedBlobAssets.Dispose` frees them all. Dispose it after the last entity that refers to its blobs is destroyed (typically right after disposing the world). The world does not own loaded blobs. Pass the same set to later loads through `WorldReadOptions.Blobs` and blobs with equal contents are shared instead of loaded again. A blittable handle (one pointer); copies share the set.

| Member | Description |
|---|---|
| `bool IsCreated { get; }` | True until `LoadedBlobAssets.Dispose`. |
| `int Count { get; }` | Number of distinct blobs held. |
| `BlobAssetReference<T> Get<T>(int index) where T : unmanaged` | The blob at `index` viewed with root type `T` (the caller knows the type). |
| `static LoadedBlobAssets Create(NativeAllocator allocator)` | Creates an empty set whose blobs (and bookkeeping) come from `allocator`. |
| `void Dispose()` | Frees every blob of the set and the set itself. References to them dangle afterwards. |

### struct NativeAllocator

```csharp
public unsafe struct NativeAllocator
```

A blittable allocator made of two unmanaged function pointers. Every native allocation of a world or command buffer goes through the allocator it was created with, so job code never calls a managed allocation API. Unity glue can supply Burst-compiled function pointers that wrap `UnsafeUtility.Malloc/Free`.

| Member | Description |
|---|---|
| `delegate* unmanaged<nuint, nuint, void*> Allocate` | Allocates `size` bytes aligned to `alignment` (a power of two up to 64). Returns null on failure. |
| `delegate* unmanaged<void*, nuint, nuint, void> Free` | Frees a block returned by `NativeAllocator.Allocate`; receives the original size and alignment. |
| `bool IsValid { get; }` | True when both function pointers are set. |
| `static NativeAllocator Default { get; }` | The default allocator: `NativeMemory.AlignedAlloc` on .NET 8+, `Marshal.AllocHGlobal` with manual alignment on netstandard2.1. It tracks live bytes in `NativeAllocator.DefaultLiveBytes`. On Linux, blocks of 2 MiB or more that are requested with 2 MiB alignment (chunk slabs) are advised as transparent huge pages (`madvise(MADV_HUGEPAGE)`), which cuts first-touch page-fault cost and TLB misses. |
| `static long DefaultLiveBlocks { get; }` | Number of blocks currently allocated through `NativeAllocator.Default`, process-wide. |
| `static long DefaultLiveBytes { get; }` | Bytes currently allocated (and not yet freed) through `NativeAllocator.Default`, process-wide. |

### struct NativeByteReader

```csharp
public struct NativeByteReader
```

A read cursor over bytes in memory the caller owns (a pointer and a length). Every read is bounds checked: the `Try` methods return false, the others throw `System.IO.EndOfStreamException` with a constant message.

| Member | Description |
|---|---|
| `NativeByteReader(byte* data, long length)` | Reads `length` bytes starting at `data`. |
| `byte* Current { get; }` | Pointer to the current position. |
| `long Length { get; }` | Total bytes. |
| `long Position { get; set; }` | Bytes consumed so far. |
| `long Remaining { get; }` | Bytes left. |
| `T Read<T>() where T : unmanaged` | Reads a value; throws when fewer than sizeof(T) bytes are left. |
| `bool TryAlign(int alignment)` | Skips padding until `NativeByteReader.Position` is a multiple of `alignment`; false when the data ends first. |
| `bool TryRead<T>(out T value) where T : unmanaged` | Reads a value; false (position unchanged) when fewer than sizeof(T) bytes are left. |
| `byte* GetUnsafePtr()` | Pointer to the first byte. |
| `byte* ReadBytes(long length)` | Returns a pointer to the next `length` bytes and skips them; throws when they are not there. |
| `byte* TryReadBytes(long length)` | Returns a pointer to the next `length` bytes and skips them; null (position unchanged) when they are not there. |

### struct NativeByteWriter

```csharp
public struct NativeByteWriter : IDisposable
```

A growable byte stream in native memory (a pointer, a length and a capacity). Copies of the handle share the same stream. Values are written in the machine's byte order without alignment padding unless `NativeByteWriter.Align` is called. `WorldSerializer` writes into it; `NativeByteWriter.ToArray` and `NativeByteWriter.CopyTo` hand the bytes to managed code. Free it with `NativeByteWriter.Dispose`.

| Member | Description |
|---|---|
| `bool IsCreated { get; }` | True until `NativeByteWriter.Dispose`. |
| `long Capacity { get; }` | Bytes the stream can hold before it grows. |
| `long Length { get; }` | Bytes written so far. |
| `byte* Allocate(long length)` | Appends `length` uninitialized bytes and returns a pointer to them, valid until the next write. |
| `byte* GetUnsafePtr()` | Pointer to the first byte (16-byte aligned). Valid until the stream grows or is disposed. |
| `byte[] ToArray()` | Copies the contents into a managed array (main thread). |
| `static NativeByteWriter Create(long initialCapacity = 4096)` | Creates an empty stream with the default allocator. |
| `static NativeByteWriter Create(long initialCapacity, NativeAllocator allocator)` | Creates an empty stream whose memory comes from `allocator`. |
| `void Align(int alignment)` | Appends zero bytes until `NativeByteWriter.Length` is a multiple of `alignment` (a power of two). |
| `void Clear()` | Forgets the contents (the memory is kept). |
| `void CopyTo(Stream stream)` | Writes the contents to a managed stream (main thread). |
| `void Dispose()` | Frees the stream. |
| `void EnsureCapacity(long capacity)` | Makes room for at least `capacity` bytes in total. |
| `void Write<T>(in T value) where T : unmanaged` | Appends a value (its raw bytes). |
| `void WriteBytes(void* data, long length)` | Appends `length` bytes from `data`. |

### static class NativeJobs

```csharp
public static class NativeJobs
```

.NET thread-pool parallel loops over plain index ranges (main thread entry points).

| Member | Description |
|---|---|
| `static bool IsMultithreaded { get; }` | True when jobs and parallel loops can use worker threads. False on single-threaded WebAssembly (Unity WebGL without threading support) or after `NativeJobs.UseSingleThread`; then everything runs on the calling thread and a scheduled job runs as soon as it is scheduled (its dependencies first). |
| `static int CurrentThreadIndex { get; }` | The calling thread's index (see `ChunkView.ThreadIndex`); -1 when none is free. .NET only. |
| `static JobHandle Schedule<TJob>(TJob job, int count, JobHandle dependsOn = default) where TJob : struct, IParallelForJob` | Schedules `job` over [0, `count`) to run asynchronously after `dependsOn`, fanned out over thread-pool threads like `NativeJobs.ParallelFor`. No world tracks it: complete it before any structural change of a world it touches (or use `NativeWorld.ScheduleParallelFor`). |
| `static JobHandle Schedule<TJob>(TJob job, int count, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IParallelForJob` | `NativeJobs.Schedule` with explicit split options. |
| `static void ParallelFor<TJob>(ref TJob job, int count) where TJob : struct, IParallelForJob` | `NativeJobs.ParallelFor` with default options. |
| `static void ParallelFor<TJob>(ref TJob job, int count, in ScheduleOptions options) where TJob : struct, IParallelForJob` | Runs `job` over [0, `count`) on the calling thread plus thread-pool threads and blocks until done. Each thread works on its own copy of the job. Exceptions are rethrown in an `System.AggregateException`. |
| `static void UseSingleThread()` | Runs every job, parallel loop and system on the calling thread from now on. Frent detects runtimes that cannot start threads by itself; call this at startup (before scheduling anything) where threads start but never run, or to debug with one thread. |

### struct NativeQuery

```csharp
public struct NativeQuery
```

A cached query over a `NativeWorld`. Blittable; valid until the world is disposed. The list of matching archetypes is cached and extended lazily when new archetypes appear. Main-thread entry points (ForEach, RunChunks, ScheduleParallel, counts, `NativeQuery.UpdateChunkCache`) refresh the cache; `NativeQuery.GetChunk` is job-callable.

| Member | Description |
|---|---|
| `NativeWorld World { get; }` | The world this query belongs to (not created for a default handle). |
| `QueryDesc Desc { get; }` | The normalized description of this query. |
| `QueryEntities Entities { get; }` | The matching entities, enabled-state and change filters included, in chunk order (main thread). Supports `foreach` and allocates nothing. Valid until the next structural change, so record changes in a command buffer rather than making them in the loop. |
| `bool HasChangeFilter { get; }` | True when the query has change-filter types. |
| `bool HasSharedComponentFilter { get; }` | True when this handle carries shared component value filters. |
| `bool IsCreated { get; }` | True when this query was created by a world. |
| `bool IsEmpty { get; }` | True when no entity matches (main thread). |
| `int CachedChunkCount { get; }` | Length of the flat chunk list as of the last `NativeQuery.UpdateChunkCache`. Job-callable. |
| `uint ChangeVersion { get; }` | The version the change filter compares against: a chunk passes when one of the query's change-filter columns was changed after it (wrap-around safe). Part of this handle, not of the shared query, so several users of one query can each keep their own. 0 (the default) lets every chunk written since the world was created pass. |
| `ChunkIterator GetChunkIterator()` | Enumerates matching non-empty chunks (main thread). Supports `foreach`. |
| `ChunkView GetChunk(int chunkIndexInQuery)` | Job-callable: the chunk at `chunkIndexInQuery` of the flat list built by `NativeQuery.UpdateChunkCache`. Valid until the next structural change. |
| `DynamicBuffer<T> GetSingletonBuffer<T>(ComponentType type, bool readOnly = false) where T : unmanaged` | The singleton's dynamic buffer of `type` (see `NativeQuery.GetSingletonBuffer`). |
| `DynamicBuffer<T> GetSingletonBuffer<T>(bool readOnly = false) where T : unmanaged` | The singleton's dynamic buffer of element type `T`. Unless `readOnly`, bumps the buffer column's change version. Throws unless exactly one entity matches and it has the buffer. |
| `Entity GetSingletonEntity()` | The only matching entity. Throws when the query matches zero or several entities (main thread). |
| `JobHandle Schedule<TJob>(TJob job, in ComponentAccess access, JobHandle dependsOn = default) where TJob : struct, IChunkJob` | Schedules `job` over the query's chunks to run asynchronously, fanned out over thread-pool threads like `NativeQuery.ScheduleParallel`, and returns at once. The chunk list is copied now (chunk indices refer to that copy). The job runs after `dependsOn` and after the jobs that `access` conflicts with (the world tracks it: last writer of each read type, last writer and readers of each written type). Structural changes complete it first when they touch its types or its query's types. An empty `access` touches everything. .NET threads; thread-safe against other schedules (not against structural changes). |
| `JobHandle Schedule<TJob>(TJob job, in ComponentAccess access, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IChunkJob` | `NativeQuery.Schedule` with explicit split options. |
| `JobHandle ScheduleForEach<TJob, T1, T2, T3, T4, T5, T6>(TJob job, JobHandle dependsOn = default) where TJob : struct, IForEach<T1, T2, T3, T4, T5, T6> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged where T6 : unmanaged` | Asynchronous `NativeQuery.ScheduleParallelForEach`: see `NativeQuery.ScheduleForEach`. |
| `JobHandle ScheduleForEach<TJob, T1, T2, T3, T4, T5, T6>(TJob job, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEach<T1, T2, T3, T4, T5, T6> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged where T6 : unmanaged` | Asynchronous ForEach with explicit split options: see `NativeQuery.ScheduleForEach`. |
| `JobHandle ScheduleForEach<TJob, T1, T2, T3, T4, T5, T6>(TJob job, in ComponentAccess extraAccess, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEach<T1, T2, T3, T4, T5, T6> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged where T6 : unmanaged` | Schedules `job` for every matching entity to run asynchronously (fanned out over thread-pool threads, entity batches that may split chunks) and returns at once. The chunk list is copied now. Dependencies: `dependsOn` plus what the world's tracker derives from the access set, which is the query's types (read), T1..T6 (written: ForEach passes them by ref and marks their columns changed) and `extraAccess` (for example types the job reads through a ComponentLookup). Marks the visited columns with the global version captured now. |
| `JobHandle ScheduleForEach<TJob, T1, T2, T3, T4, T5>(TJob job, JobHandle dependsOn = default) where TJob : struct, IForEach<T1, T2, T3, T4, T5> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged` | Asynchronous `NativeQuery.ScheduleParallelForEach`: see `NativeQuery.ScheduleForEach`. |
| `JobHandle ScheduleForEach<TJob, T1, T2, T3, T4, T5>(TJob job, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEach<T1, T2, T3, T4, T5> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged` | Asynchronous ForEach with explicit split options: see `NativeQuery.ScheduleForEach`. |
| `JobHandle ScheduleForEach<TJob, T1, T2, T3, T4, T5>(TJob job, in ComponentAccess extraAccess, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEach<T1, T2, T3, T4, T5> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged` | Schedules `job` for every matching entity to run asynchronously (fanned out over thread-pool threads, entity batches that may split chunks) and returns at once. The chunk list is copied now. Dependencies: `dependsOn` plus what the world's tracker derives from the access set, which is the query's types (read), T1..T5 (written: ForEach passes them by ref and marks their columns changed) and `extraAccess` (for example types the job reads through a ComponentLookup). Marks the visited columns with the global version captured now. |
| `JobHandle ScheduleForEach<TJob, T1, T2, T3, T4>(TJob job, JobHandle dependsOn = default) where TJob : struct, IForEach<T1, T2, T3, T4> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged` | Asynchronous `NativeQuery.ScheduleParallelForEach`: see `NativeQuery.ScheduleForEach`. |
| `JobHandle ScheduleForEach<TJob, T1, T2, T3, T4>(TJob job, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEach<T1, T2, T3, T4> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged` | Asynchronous ForEach with explicit split options: see `NativeQuery.ScheduleForEach`. |
| `JobHandle ScheduleForEach<TJob, T1, T2, T3, T4>(TJob job, in ComponentAccess extraAccess, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEach<T1, T2, T3, T4> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged` | Schedules `job` for every matching entity to run asynchronously (fanned out over thread-pool threads, entity batches that may split chunks) and returns at once. The chunk list is copied now. Dependencies: `dependsOn` plus what the world's tracker derives from the access set, which is the query's types (read), T1..T4 (written: ForEach passes them by ref and marks their columns changed) and `extraAccess` (for example types the job reads through a ComponentLookup). Marks the visited columns with the global version captured now. |
| `JobHandle ScheduleForEach<TJob, T1, T2, T3>(TJob job, JobHandle dependsOn = default) where TJob : struct, IForEach<T1, T2, T3> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged` | Asynchronous `NativeQuery.ScheduleParallelForEach`: see `NativeQuery.ScheduleForEach`. |
| `JobHandle ScheduleForEach<TJob, T1, T2, T3>(TJob job, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEach<T1, T2, T3> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged` | Asynchronous ForEach with explicit split options: see `NativeQuery.ScheduleForEach`. |
| `JobHandle ScheduleForEach<TJob, T1, T2, T3>(TJob job, in ComponentAccess extraAccess, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEach<T1, T2, T3> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged` | Schedules `job` for every matching entity to run asynchronously (fanned out over thread-pool threads, entity batches that may split chunks) and returns at once. The chunk list is copied now. Dependencies: `dependsOn` plus what the world's tracker derives from the access set, which is the query's types (read), T1..T3 (written: ForEach passes them by ref and marks their columns changed) and `extraAccess` (for example types the job reads through a ComponentLookup). Marks the visited columns with the global version captured now. |
| `JobHandle ScheduleForEach<TJob, T1, T2>(TJob job, JobHandle dependsOn = default) where TJob : struct, IForEach<T1, T2> where T1 : unmanaged where T2 : unmanaged` | Asynchronous `NativeQuery.ScheduleParallelForEach`: see `NativeQuery.ScheduleForEach`. |
| `JobHandle ScheduleForEach<TJob, T1, T2>(TJob job, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEach<T1, T2> where T1 : unmanaged where T2 : unmanaged` | Asynchronous ForEach with explicit split options: see `NativeQuery.ScheduleForEach`. |
| `JobHandle ScheduleForEach<TJob, T1, T2>(TJob job, in ComponentAccess extraAccess, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEach<T1, T2> where T1 : unmanaged where T2 : unmanaged` | Schedules `job` for every matching entity to run asynchronously (fanned out over thread-pool threads, entity batches that may split chunks) and returns at once. The chunk list is copied now. Dependencies: `dependsOn` plus what the world's tracker derives from the access set, which is the query's types (read), T1..T2 (written: ForEach passes them by ref and marks their columns changed) and `extraAccess` (for example types the job reads through a ComponentLookup). Marks the visited columns with the global version captured now. |
| `JobHandle ScheduleForEach<TJob, T1>(TJob job, JobHandle dependsOn = default) where TJob : struct, IForEach<T1> where T1 : unmanaged` | Asynchronous `NativeQuery.ScheduleParallelForEach`: see `NativeQuery.ScheduleForEach`. |
| `JobHandle ScheduleForEach<TJob, T1>(TJob job, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEach<T1> where T1 : unmanaged` | Asynchronous ForEach with explicit split options: see `NativeQuery.ScheduleForEach`. |
| `JobHandle ScheduleForEach<TJob, T1>(TJob job, in ComponentAccess extraAccess, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEach<T1> where T1 : unmanaged` | Schedules `job` for every matching entity to run asynchronously (fanned out over thread-pool threads, entity batches that may split chunks) and returns at once. The chunk list is copied now. Dependencies: `dependsOn` plus what the world's tracker derives from the access set, which is the query's types (read), T1 (written: ForEach passes them by ref and marks their columns changed) and `extraAccess` (for example types the job reads through a ComponentLookup). Marks the visited columns with the global version captured now. |
| `JobHandle ScheduleForEachWithEntity<TJob, T1, T2, T3, T4, T5, T6>(TJob job, JobHandle dependsOn = default) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4, T5, T6> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged where T6 : unmanaged` | Asynchronous `NativeQuery.ScheduleParallelForEachWithEntity`: see `NativeQuery.ScheduleForEachWithEntity`. |
| `JobHandle ScheduleForEachWithEntity<TJob, T1, T2, T3, T4, T5, T6>(TJob job, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4, T5, T6> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged where T6 : unmanaged` | Asynchronous ForEach with explicit split options: see `NativeQuery.ScheduleForEachWithEntity`. |
| `JobHandle ScheduleForEachWithEntity<TJob, T1, T2, T3, T4, T5, T6>(TJob job, in ComponentAccess extraAccess, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4, T5, T6> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged where T6 : unmanaged` | Schedules `job` for every matching entity to run asynchronously (fanned out over thread-pool threads, entity batches that may split chunks) and returns at once. The chunk list is copied now. Dependencies: `dependsOn` plus what the world's tracker derives from the access set, which is the query's types (read), T1..T6 (written: ForEach passes them by ref and marks their columns changed) and `extraAccess` (for example types the job reads through a ComponentLookup). Marks the visited columns with the global version captured now. |
| `JobHandle ScheduleForEachWithEntity<TJob, T1, T2, T3, T4, T5>(TJob job, JobHandle dependsOn = default) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4, T5> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged` | Asynchronous `NativeQuery.ScheduleParallelForEachWithEntity`: see `NativeQuery.ScheduleForEachWithEntity`. |
| `JobHandle ScheduleForEachWithEntity<TJob, T1, T2, T3, T4, T5>(TJob job, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4, T5> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged` | Asynchronous ForEach with explicit split options: see `NativeQuery.ScheduleForEachWithEntity`. |
| `JobHandle ScheduleForEachWithEntity<TJob, T1, T2, T3, T4, T5>(TJob job, in ComponentAccess extraAccess, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4, T5> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged` | Schedules `job` for every matching entity to run asynchronously (fanned out over thread-pool threads, entity batches that may split chunks) and returns at once. The chunk list is copied now. Dependencies: `dependsOn` plus what the world's tracker derives from the access set, which is the query's types (read), T1..T5 (written: ForEach passes them by ref and marks their columns changed) and `extraAccess` (for example types the job reads through a ComponentLookup). Marks the visited columns with the global version captured now. |
| `JobHandle ScheduleForEachWithEntity<TJob, T1, T2, T3, T4>(TJob job, JobHandle dependsOn = default) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged` | Asynchronous `NativeQuery.ScheduleParallelForEachWithEntity`: see `NativeQuery.ScheduleForEachWithEntity`. |
| `JobHandle ScheduleForEachWithEntity<TJob, T1, T2, T3, T4>(TJob job, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged` | Asynchronous ForEach with explicit split options: see `NativeQuery.ScheduleForEachWithEntity`. |
| `JobHandle ScheduleForEachWithEntity<TJob, T1, T2, T3, T4>(TJob job, in ComponentAccess extraAccess, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged` | Schedules `job` for every matching entity to run asynchronously (fanned out over thread-pool threads, entity batches that may split chunks) and returns at once. The chunk list is copied now. Dependencies: `dependsOn` plus what the world's tracker derives from the access set, which is the query's types (read), T1..T4 (written: ForEach passes them by ref and marks their columns changed) and `extraAccess` (for example types the job reads through a ComponentLookup). Marks the visited columns with the global version captured now. |
| `JobHandle ScheduleForEachWithEntity<TJob, T1, T2, T3>(TJob job, JobHandle dependsOn = default) where TJob : struct, IForEachWithEntity<T1, T2, T3> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged` | Asynchronous `NativeQuery.ScheduleParallelForEachWithEntity`: see `NativeQuery.ScheduleForEachWithEntity`. |
| `JobHandle ScheduleForEachWithEntity<TJob, T1, T2, T3>(TJob job, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEachWithEntity<T1, T2, T3> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged` | Asynchronous ForEach with explicit split options: see `NativeQuery.ScheduleForEachWithEntity`. |
| `JobHandle ScheduleForEachWithEntity<TJob, T1, T2, T3>(TJob job, in ComponentAccess extraAccess, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEachWithEntity<T1, T2, T3> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged` | Schedules `job` for every matching entity to run asynchronously (fanned out over thread-pool threads, entity batches that may split chunks) and returns at once. The chunk list is copied now. Dependencies: `dependsOn` plus what the world's tracker derives from the access set, which is the query's types (read), T1..T3 (written: ForEach passes them by ref and marks their columns changed) and `extraAccess` (for example types the job reads through a ComponentLookup). Marks the visited columns with the global version captured now. |
| `JobHandle ScheduleForEachWithEntity<TJob, T1, T2>(TJob job, JobHandle dependsOn = default) where TJob : struct, IForEachWithEntity<T1, T2> where T1 : unmanaged where T2 : unmanaged` | Asynchronous `NativeQuery.ScheduleParallelForEachWithEntity`: see `NativeQuery.ScheduleForEachWithEntity`. |
| `JobHandle ScheduleForEachWithEntity<TJob, T1, T2>(TJob job, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEachWithEntity<T1, T2> where T1 : unmanaged where T2 : unmanaged` | Asynchronous ForEach with explicit split options: see `NativeQuery.ScheduleForEachWithEntity`. |
| `JobHandle ScheduleForEachWithEntity<TJob, T1, T2>(TJob job, in ComponentAccess extraAccess, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEachWithEntity<T1, T2> where T1 : unmanaged where T2 : unmanaged` | Schedules `job` for every matching entity to run asynchronously (fanned out over thread-pool threads, entity batches that may split chunks) and returns at once. The chunk list is copied now. Dependencies: `dependsOn` plus what the world's tracker derives from the access set, which is the query's types (read), T1..T2 (written: ForEach passes them by ref and marks their columns changed) and `extraAccess` (for example types the job reads through a ComponentLookup). Marks the visited columns with the global version captured now. |
| `JobHandle ScheduleForEachWithEntity<TJob, T1>(TJob job, JobHandle dependsOn = default) where TJob : struct, IForEachWithEntity<T1> where T1 : unmanaged` | Asynchronous `NativeQuery.ScheduleParallelForEachWithEntity`: see `NativeQuery.ScheduleForEachWithEntity`. |
| `JobHandle ScheduleForEachWithEntity<TJob, T1>(TJob job, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEachWithEntity<T1> where T1 : unmanaged` | Asynchronous ForEach with explicit split options: see `NativeQuery.ScheduleForEachWithEntity`. |
| `JobHandle ScheduleForEachWithEntity<TJob, T1>(TJob job, in ComponentAccess extraAccess, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEachWithEntity<T1> where T1 : unmanaged` | Schedules `job` for every matching entity to run asynchronously (fanned out over thread-pool threads, entity batches that may split chunks) and returns at once. The chunk list is copied now. Dependencies: `dependsOn` plus what the world's tracker derives from the access set, which is the query's types (read), T1 (written: ForEach passes them by ref and marks their columns changed) and `extraAccess` (for example types the job reads through a ComponentLookup). Marks the visited columns with the global version captured now. |
| `NativeQuery WithChangeVersion(uint sinceVersion)` | A copy of this handle whose change filter compares against `sinceVersion`, for example `SystemContext.LastSystemVersion` or a `NativeWorld.GlobalVersion` read earlier. |
| `T GetSingleton<T>() where T : unmanaged` | The singleton's `T` by value. Throws (constant message) unless exactly one entity matches and it has the component. Main thread (reads `ComponentType`). |
| `T GetSingleton<T>(ComponentType type) where T : unmanaged` | The singleton's component of `type` by value (pointer code; Burst-compatible on the main thread). |
| `bool DidChunkChange(in ChunkView chunk)` | Job-callable: true when the chunk passes the query's change filter with this handle's `NativeQuery.ChangeVersion` (always true without change-filter types). For chunk jobs over `NativeQuery.GetChunk`, which does not filter. |
| `bool HasSingleton()` | True when exactly one entity matches (main thread). |
| `bool Matches(Archetype archetype)` | True when the archetype matches this query. |
| `bool TryGetSingleton<T>(ComponentType type, out T value) where T : unmanaged` | The singleton's component of `type` when exactly one entity matches and has it. |
| `bool TryGetSingleton<T>(out T value) where T : unmanaged` | The singleton's `T` when exactly one entity matches and has it; false otherwise (never throws for the count). |
| `bool TryGetSingletonBuffer<T>(out DynamicBuffer<T> buffer, bool readOnly = false) where T : unmanaged` | The singleton's dynamic buffer when exactly one entity matches and has it. |
| `bool TryGetSingletonEntity(out Entity entity)` | The only matching entity, when exactly one matches. |
| `int CalculateArchetypeCount()` | Number of matching archetypes (main thread). |
| `int CalculateChunkCount()` | Number of chunks holding at least one matching entity, enabled-state and change filters included (main thread). |
| `int CalculateChunkCountWithoutFiltering()` | Number of non-empty chunks of the matching archetypes, ignoring enabled-state and change filters (main thread). |
| `int CalculateEntityCount()` | Number of entities matching the query, enabled-state and change filters included (main thread). |
| `int CalculateEntityCountWithoutFiltering()` | Number of entities in the matching archetypes, ignoring enabled-state and change filters (main thread). |
| `int CopyEntitiesTo(Span<Entity> destination)` | Copies the matching entities, filters included, into `destination` in chunk order and returns how many it wrote (main thread). Throws when `destination` is shorter than the match count; size it with `NativeQuery.CalculateEntityCount`. |
| `int UpdateChunkCache()` | Main thread: refreshes the flat chunk list used by `NativeQuery.GetChunk` and returns its length. Call this before scheduling a job that walks chunks by index (for example a Unity `IJobParallelFor` over chunk indices). |
| `ref T GetSingletonRW<T>() where T : unmanaged` | Reference to the singleton's `T` for writing; bumps the column's change version. Valid until the next structural change. Throws unless exactly one entity matches and it has the component. |
| `ref T GetSingletonRW<T>(ComponentType type) where T : unmanaged` | Reference to the singleton's component of `type` for writing (bumps the change version). |
| `void AddSharedComponentFilter<T>(T value) where T : unmanaged` | Adds a shared component value filter to this handle, keeping the filters it has on other types (a filter on `T` is replaced). Up to `QueryDesc.MaxSharedFilters` filters; all must match. See `NativeQuery.SetSharedComponentFilter`. Main thread. |
| `void DestroyAll()` | Destroys every entity matching this query, enabled-state and change filters included (main thread). |
| `void ForEach<TJob, T1, T2, T3, T4, T5, T6>(ref TJob job) where TJob : struct, IForEach<T1, T2, T3, T4, T5, T6> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged where T6 : unmanaged` | Runs `job` for every matching entity on the calling thread (main thread). Archetypes of the query that lack one of the types are skipped, and so are rows filtered out by the enabled state of enableable components and chunks the change filter rejects (against this handle's `NativeQuery.ChangeVersion`). Marks the columns of every visited chunk as changed with the current global version. Tag (zero-size) types are not allowed; pass a dynamic buffer as `DynamicBuffer<TElement>`. |
| `void ForEach<TJob, T1, T2, T3, T4, T5>(ref TJob job) where TJob : struct, IForEach<T1, T2, T3, T4, T5> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged` | Runs `job` for every matching entity on the calling thread (main thread). Archetypes of the query that lack one of the types are skipped, and so are rows filtered out by the enabled state of enableable components and chunks the change filter rejects (against this handle's `NativeQuery.ChangeVersion`). Marks the columns of every visited chunk as changed with the current global version. Tag (zero-size) types are not allowed; pass a dynamic buffer as `DynamicBuffer<TElement>`. |
| `void ForEach<TJob, T1, T2, T3, T4>(ref TJob job) where TJob : struct, IForEach<T1, T2, T3, T4> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged` | Runs `job` for every matching entity on the calling thread (main thread). Archetypes of the query that lack one of the types are skipped, and so are rows filtered out by the enabled state of enableable components and chunks the change filter rejects (against this handle's `NativeQuery.ChangeVersion`). Marks the columns of every visited chunk as changed with the current global version. Tag (zero-size) types are not allowed; pass a dynamic buffer as `DynamicBuffer<TElement>`. |
| `void ForEach<TJob, T1, T2, T3>(ref TJob job) where TJob : struct, IForEach<T1, T2, T3> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged` | Runs `job` for every matching entity on the calling thread (main thread). Archetypes of the query that lack one of the types are skipped, and so are rows filtered out by the enabled state of enableable components and chunks the change filter rejects (against this handle's `NativeQuery.ChangeVersion`). Marks the columns of every visited chunk as changed with the current global version. Tag (zero-size) types are not allowed; pass a dynamic buffer as `DynamicBuffer<TElement>`. |
| `void ForEach<TJob, T1, T2>(ref TJob job) where TJob : struct, IForEach<T1, T2> where T1 : unmanaged where T2 : unmanaged` | Runs `job` for every matching entity on the calling thread (main thread). Archetypes of the query that lack one of the types are skipped, and so are rows filtered out by the enabled state of enableable components and chunks the change filter rejects (against this handle's `NativeQuery.ChangeVersion`). Marks the columns of every visited chunk as changed with the current global version. Tag (zero-size) types are not allowed; pass a dynamic buffer as `DynamicBuffer<TElement>`. |
| `void ForEach<TJob, T1>(ref TJob job) where TJob : struct, IForEach<T1> where T1 : unmanaged` | Runs `job` for every matching entity on the calling thread (main thread). Archetypes of the query that lack one of the types are skipped, and so are rows filtered out by the enabled state of enableable components and chunks the change filter rejects (against this handle's `NativeQuery.ChangeVersion`). Marks the columns of every visited chunk as changed with the current global version. Tag (zero-size) types are not allowed; pass a dynamic buffer as `DynamicBuffer<TElement>`. |
| `void ForEachWithEntity<TJob, T1, T2, T3, T4, T5, T6>(ref TJob job) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4, T5, T6> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged where T6 : unmanaged` | Runs `job` for every matching entity on the calling thread (main thread). Archetypes of the query that lack one of the types are skipped, and so are rows filtered out by the enabled state of enableable components and chunks the change filter rejects (against this handle's `NativeQuery.ChangeVersion`). Marks the columns of every visited chunk as changed with the current global version. Tag (zero-size) types are not allowed; pass a dynamic buffer as `DynamicBuffer<TElement>`. |
| `void ForEachWithEntity<TJob, T1, T2, T3, T4, T5>(ref TJob job) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4, T5> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged` | Runs `job` for every matching entity on the calling thread (main thread). Archetypes of the query that lack one of the types are skipped, and so are rows filtered out by the enabled state of enableable components and chunks the change filter rejects (against this handle's `NativeQuery.ChangeVersion`). Marks the columns of every visited chunk as changed with the current global version. Tag (zero-size) types are not allowed; pass a dynamic buffer as `DynamicBuffer<TElement>`. |
| `void ForEachWithEntity<TJob, T1, T2, T3, T4>(ref TJob job) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged` | Runs `job` for every matching entity on the calling thread (main thread). Archetypes of the query that lack one of the types are skipped, and so are rows filtered out by the enabled state of enableable components and chunks the change filter rejects (against this handle's `NativeQuery.ChangeVersion`). Marks the columns of every visited chunk as changed with the current global version. Tag (zero-size) types are not allowed; pass a dynamic buffer as `DynamicBuffer<TElement>`. |
| `void ForEachWithEntity<TJob, T1, T2, T3>(ref TJob job) where TJob : struct, IForEachWithEntity<T1, T2, T3> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged` | Runs `job` for every matching entity on the calling thread (main thread). Archetypes of the query that lack one of the types are skipped, and so are rows filtered out by the enabled state of enableable components and chunks the change filter rejects (against this handle's `NativeQuery.ChangeVersion`). Marks the columns of every visited chunk as changed with the current global version. Tag (zero-size) types are not allowed; pass a dynamic buffer as `DynamicBuffer<TElement>`. |
| `void ForEachWithEntity<TJob, T1, T2>(ref TJob job) where TJob : struct, IForEachWithEntity<T1, T2> where T1 : unmanaged where T2 : unmanaged` | Runs `job` for every matching entity on the calling thread (main thread). Archetypes of the query that lack one of the types are skipped, and so are rows filtered out by the enabled state of enableable components and chunks the change filter rejects (against this handle's `NativeQuery.ChangeVersion`). Marks the columns of every visited chunk as changed with the current global version. Tag (zero-size) types are not allowed; pass a dynamic buffer as `DynamicBuffer<TElement>`. |
| `void ForEachWithEntity<TJob, T1>(ref TJob job) where TJob : struct, IForEachWithEntity<T1> where T1 : unmanaged` | Runs `job` for every matching entity on the calling thread (main thread). Archetypes of the query that lack one of the types are skipped, and so are rows filtered out by the enabled state of enableable components and chunks the change filter rejects (against this handle's `NativeQuery.ChangeVersion`). Marks the columns of every visited chunk as changed with the current global version. Tag (zero-size) types are not allowed; pass a dynamic buffer as `DynamicBuffer<TElement>`. |
| `void ResetFilter()` | Removes every shared component value filter from this handle (including one set with `QueryBuilder.WithSharedComponentFilter`): the handle goes back to the unfiltered query. |
| `void RunChunks<TJob>(ref TJob job) where TJob : struct, IChunkJob` | Runs `job` once per matching chunk on the calling thread. Chunks the change filter rejects are skipped (their index is still counted, so indices match `NativeQuery.GetChunk` after `NativeQuery.UpdateChunkCache`); enabled-state filters are left to the job (`ChunkView.GetEnabledMask`). |
| `void ScheduleParallel<TJob>(TJob job) where TJob : struct, IChunkJob` | Runs `job` over all matching chunks on the calling thread plus .NET thread-pool threads and blocks until every chunk was processed, with default `ScheduleOptions`. |
| `void ScheduleParallel<TJob>(TJob job, in ScheduleOptions options) where TJob : struct, IChunkJob` | Runs `job` over all matching chunks on the calling thread plus .NET thread-pool threads and blocks until every chunk was processed. Threads are only woken when the query holds at least twice `ScheduleOptions.MinItemsPerThread` entities; chunks are handed out in batches (about `ScheduleOptions.BatchesPerThread` per thread) through one atomic counter. Each thread works on its own copy of the job; `ChunkView.ThreadIndex` tells which thread runs a chunk. Chunks the change filter rejects are skipped (indices stay those of the flat list). Exceptions are rethrown in an `System.AggregateException`. No structural changes may happen while it runs (use an `EntityCommandBuffer.ParallelWriter`). |
| `void ScheduleParallelForEach<TJob, T1, T2, T3, T4, T5, T6>(TJob job) where TJob : struct, IForEach<T1, T2, T3, T4, T5, T6> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged where T6 : unmanaged` | Runs `job` for every matching entity on all threads with default `ScheduleOptions`. See `NativeQuery.ScheduleParallelForEach`. |
| `void ScheduleParallelForEach<TJob, T1, T2, T3, T4, T5, T6>(TJob job, in ScheduleOptions options) where TJob : struct, IForEach<T1, T2, T3, T4, T5, T6> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged where T6 : unmanaged` | Runs `job` for every matching entity on the calling thread plus .NET thread-pool threads and blocks until done (main thread). The query's chunks form one entity range that threads take in batches, so a query with few chunks still spreads; work below twice `ScheduleOptions.MinItemsPerThread` runs on the calling thread. Each thread works on its own copy of the job. Enabled-state and change filters apply as in ForEach. Marks the visited columns as changed. Exceptions are rethrown in an `System.AggregateException`. No structural changes while it runs. |
| `void ScheduleParallelForEach<TJob, T1, T2, T3, T4, T5>(TJob job) where TJob : struct, IForEach<T1, T2, T3, T4, T5> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged` | Runs `job` for every matching entity on all threads with default `ScheduleOptions`. See `NativeQuery.ScheduleParallelForEach`. |
| `void ScheduleParallelForEach<TJob, T1, T2, T3, T4, T5>(TJob job, in ScheduleOptions options) where TJob : struct, IForEach<T1, T2, T3, T4, T5> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged` | Runs `job` for every matching entity on the calling thread plus .NET thread-pool threads and blocks until done (main thread). The query's chunks form one entity range that threads take in batches, so a query with few chunks still spreads; work below twice `ScheduleOptions.MinItemsPerThread` runs on the calling thread. Each thread works on its own copy of the job. Enabled-state and change filters apply as in ForEach. Marks the visited columns as changed. Exceptions are rethrown in an `System.AggregateException`. No structural changes while it runs. |
| `void ScheduleParallelForEach<TJob, T1, T2, T3, T4>(TJob job) where TJob : struct, IForEach<T1, T2, T3, T4> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged` | Runs `job` for every matching entity on all threads with default `ScheduleOptions`. See `NativeQuery.ScheduleParallelForEach`. |
| `void ScheduleParallelForEach<TJob, T1, T2, T3, T4>(TJob job, in ScheduleOptions options) where TJob : struct, IForEach<T1, T2, T3, T4> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged` | Runs `job` for every matching entity on the calling thread plus .NET thread-pool threads and blocks until done (main thread). The query's chunks form one entity range that threads take in batches, so a query with few chunks still spreads; work below twice `ScheduleOptions.MinItemsPerThread` runs on the calling thread. Each thread works on its own copy of the job. Enabled-state and change filters apply as in ForEach. Marks the visited columns as changed. Exceptions are rethrown in an `System.AggregateException`. No structural changes while it runs. |
| `void ScheduleParallelForEach<TJob, T1, T2, T3>(TJob job) where TJob : struct, IForEach<T1, T2, T3> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged` | Runs `job` for every matching entity on all threads with default `ScheduleOptions`. See `NativeQuery.ScheduleParallelForEach`. |
| `void ScheduleParallelForEach<TJob, T1, T2, T3>(TJob job, in ScheduleOptions options) where TJob : struct, IForEach<T1, T2, T3> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged` | Runs `job` for every matching entity on the calling thread plus .NET thread-pool threads and blocks until done (main thread). The query's chunks form one entity range that threads take in batches, so a query with few chunks still spreads; work below twice `ScheduleOptions.MinItemsPerThread` runs on the calling thread. Each thread works on its own copy of the job. Enabled-state and change filters apply as in ForEach. Marks the visited columns as changed. Exceptions are rethrown in an `System.AggregateException`. No structural changes while it runs. |
| `void ScheduleParallelForEach<TJob, T1, T2>(TJob job) where TJob : struct, IForEach<T1, T2> where T1 : unmanaged where T2 : unmanaged` | Runs `job` for every matching entity on all threads with default `ScheduleOptions`. See `NativeQuery.ScheduleParallelForEach`. |
| `void ScheduleParallelForEach<TJob, T1, T2>(TJob job, in ScheduleOptions options) where TJob : struct, IForEach<T1, T2> where T1 : unmanaged where T2 : unmanaged` | Runs `job` for every matching entity on the calling thread plus .NET thread-pool threads and blocks until done (main thread). The query's chunks form one entity range that threads take in batches, so a query with few chunks still spreads; work below twice `ScheduleOptions.MinItemsPerThread` runs on the calling thread. Each thread works on its own copy of the job. Enabled-state and change filters apply as in ForEach. Marks the visited columns as changed. Exceptions are rethrown in an `System.AggregateException`. No structural changes while it runs. |
| `void ScheduleParallelForEach<TJob, T1>(TJob job) where TJob : struct, IForEach<T1> where T1 : unmanaged` | Runs `job` for every matching entity on all threads with default `ScheduleOptions`. See `NativeQuery.ScheduleParallelForEach`. |
| `void ScheduleParallelForEach<TJob, T1>(TJob job, in ScheduleOptions options) where TJob : struct, IForEach<T1> where T1 : unmanaged` | Runs `job` for every matching entity on the calling thread plus .NET thread-pool threads and blocks until done (main thread). The query's chunks form one entity range that threads take in batches, so a query with few chunks still spreads; work below twice `ScheduleOptions.MinItemsPerThread` runs on the calling thread. Each thread works on its own copy of the job. Enabled-state and change filters apply as in ForEach. Marks the visited columns as changed. Exceptions are rethrown in an `System.AggregateException`. No structural changes while it runs. |
| `void ScheduleParallelForEachWithEntity<TJob, T1, T2, T3, T4, T5, T6>(TJob job) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4, T5, T6> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged where T6 : unmanaged` | Runs `job` for every matching entity on all threads with default `ScheduleOptions`. See `NativeQuery.ScheduleParallelForEachWithEntity`. |
| `void ScheduleParallelForEachWithEntity<TJob, T1, T2, T3, T4, T5, T6>(TJob job, in ScheduleOptions options) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4, T5, T6> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged where T6 : unmanaged` | Runs `job` for every matching entity on the calling thread plus .NET thread-pool threads and blocks until done (main thread). The query's chunks form one entity range that threads take in batches, so a query with few chunks still spreads; work below twice `ScheduleOptions.MinItemsPerThread` runs on the calling thread. Each thread works on its own copy of the job. Enabled-state and change filters apply as in ForEach. Marks the visited columns as changed. Exceptions are rethrown in an `System.AggregateException`. No structural changes while it runs. |
| `void ScheduleParallelForEachWithEntity<TJob, T1, T2, T3, T4, T5>(TJob job) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4, T5> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged` | Runs `job` for every matching entity on all threads with default `ScheduleOptions`. See `NativeQuery.ScheduleParallelForEachWithEntity`. |
| `void ScheduleParallelForEachWithEntity<TJob, T1, T2, T3, T4, T5>(TJob job, in ScheduleOptions options) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4, T5> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged` | Runs `job` for every matching entity on the calling thread plus .NET thread-pool threads and blocks until done (main thread). The query's chunks form one entity range that threads take in batches, so a query with few chunks still spreads; work below twice `ScheduleOptions.MinItemsPerThread` runs on the calling thread. Each thread works on its own copy of the job. Enabled-state and change filters apply as in ForEach. Marks the visited columns as changed. Exceptions are rethrown in an `System.AggregateException`. No structural changes while it runs. |
| `void ScheduleParallelForEachWithEntity<TJob, T1, T2, T3, T4>(TJob job) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged` | Runs `job` for every matching entity on all threads with default `ScheduleOptions`. See `NativeQuery.ScheduleParallelForEachWithEntity`. |
| `void ScheduleParallelForEachWithEntity<TJob, T1, T2, T3, T4>(TJob job, in ScheduleOptions options) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged` | Runs `job` for every matching entity on the calling thread plus .NET thread-pool threads and blocks until done (main thread). The query's chunks form one entity range that threads take in batches, so a query with few chunks still spreads; work below twice `ScheduleOptions.MinItemsPerThread` runs on the calling thread. Each thread works on its own copy of the job. Enabled-state and change filters apply as in ForEach. Marks the visited columns as changed. Exceptions are rethrown in an `System.AggregateException`. No structural changes while it runs. |
| `void ScheduleParallelForEachWithEntity<TJob, T1, T2, T3>(TJob job) where TJob : struct, IForEachWithEntity<T1, T2, T3> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged` | Runs `job` for every matching entity on all threads with default `ScheduleOptions`. See `NativeQuery.ScheduleParallelForEachWithEntity`. |
| `void ScheduleParallelForEachWithEntity<TJob, T1, T2, T3>(TJob job, in ScheduleOptions options) where TJob : struct, IForEachWithEntity<T1, T2, T3> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged` | Runs `job` for every matching entity on the calling thread plus .NET thread-pool threads and blocks until done (main thread). The query's chunks form one entity range that threads take in batches, so a query with few chunks still spreads; work below twice `ScheduleOptions.MinItemsPerThread` runs on the calling thread. Each thread works on its own copy of the job. Enabled-state and change filters apply as in ForEach. Marks the visited columns as changed. Exceptions are rethrown in an `System.AggregateException`. No structural changes while it runs. |
| `void ScheduleParallelForEachWithEntity<TJob, T1, T2>(TJob job) where TJob : struct, IForEachWithEntity<T1, T2> where T1 : unmanaged where T2 : unmanaged` | Runs `job` for every matching entity on all threads with default `ScheduleOptions`. See `NativeQuery.ScheduleParallelForEachWithEntity`. |
| `void ScheduleParallelForEachWithEntity<TJob, T1, T2>(TJob job, in ScheduleOptions options) where TJob : struct, IForEachWithEntity<T1, T2> where T1 : unmanaged where T2 : unmanaged` | Runs `job` for every matching entity on the calling thread plus .NET thread-pool threads and blocks until done (main thread). The query's chunks form one entity range that threads take in batches, so a query with few chunks still spreads; work below twice `ScheduleOptions.MinItemsPerThread` runs on the calling thread. Each thread works on its own copy of the job. Enabled-state and change filters apply as in ForEach. Marks the visited columns as changed. Exceptions are rethrown in an `System.AggregateException`. No structural changes while it runs. |
| `void ScheduleParallelForEachWithEntity<TJob, T1>(TJob job) where TJob : struct, IForEachWithEntity<T1> where T1 : unmanaged` | Runs `job` for every matching entity on all threads with default `ScheduleOptions`. See `NativeQuery.ScheduleParallelForEachWithEntity`. |
| `void ScheduleParallelForEachWithEntity<TJob, T1>(TJob job, in ScheduleOptions options) where TJob : struct, IForEachWithEntity<T1> where T1 : unmanaged` | Runs `job` for every matching entity on the calling thread plus .NET thread-pool threads and blocks until done (main thread). The query's chunks form one entity range that threads take in batches, so a query with few chunks still spreads; work below twice `ScheduleOptions.MinItemsPerThread` runs on the calling thread. Each thread works on its own copy of the job. Enabled-state and change filters apply as in ForEach. Marks the visited columns as changed. Exceptions are rethrown in an `System.AggregateException`. No structural changes while it runs. |
| `void SetSharedComponentFilter<T1, T2, T3>(T1 value1, T2 value2, T3 value3) where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged` | Filters this handle by three shared component values at once (all must match; see `NativeQuery.SetSharedComponentFilter`), replacing any shared value filter it had. Main thread. |
| `void SetSharedComponentFilter<T1, T2>(T1 value1, T2 value2) where T1 : unmanaged where T2 : unmanaged` | Filters this handle by two shared component values at once (both must match; see `NativeQuery.SetSharedComponentFilter`), replacing any shared value filter it had. Main thread. |
| `void SetSharedComponentFilter<T>(T value) where T : unmanaged` | Filters this query handle to entities whose shared component `T` equals `value`, replacing any shared value filter it had. Only archetypes holding that value match, so every iteration API (ForEach, RunChunks, ScheduleParallel, counts, the chunk cache) skips the chunks of other values with no per-chunk cost. Entities without `T` never match a filtered query. The handle is re-pointed to a filtered variant of its query (this method mutates the struct: call it on a variable or a non-readonly field). Variants are cached per value in the unfiltered query: the first use of a value matches the archetypes once (O(archetypes)); switching back to a value used before is a hash lookup, and each variant has its own chunk cache. Other handles of the same query are not affected. The value is not interned: a value no entity has (yet, or any more) matches nothing until entities with it appear. Main thread; no managed allocation. |
| `void SetSingleton<T>(ComponentType type, in T value) where T : unmanaged` | Writes the singleton's component of `type` and bumps its change version. |
| `void SetSingleton<T>(in T value) where T : unmanaged` | Writes the singleton's `T` and bumps its change version. Throws unless exactly one entity matches and has it. |

### struct NativeQuery&lt;T1, T2, T3, T4, T5, T6&gt;

```csharp
public readonly struct NativeQuery<T1, T2, T3, T4, T5, T6> : IEquatable<NativeQuery<T1, T2, T3, T4, T5, T6>> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged where T6 : unmanaged
```

A `NativeQuery` that knows the component types it hands to jobs, so per-entity jobs need no type arguments (`query.ForEach(ref job)`) and `NativeQuery.Chunks` yields typed spans. Blittable, one handle wide; converts to `NativeQuery` for every other API.

| Member | Description |
|---|---|
| `NativeQuery(NativeQuery query)` | Wraps an untyped query that requires every type argument (checked). |
| `readonly NativeQuery Query` | The untyped query. |
| `ChunkRuns<T1, T2, T3, T4, T5, T6> Chunks { get; }` | Main thread: the matching entities as runs of consecutive rows with typed spans, so a plain `for` loop over `run.Span1`... needs no enabled-bit or change-filter checks (rows that fail them are never in a run). Each visited chunk's columns of T1, T2, T3, T4, T5, T6 are marked changed with the world's current version, like `NativeQuery.ForEach`. No structural change may happen while enumerating. Buffer and tag types are not allowed. |
| `bool IsCreated { get; }` | True when this query was created by a world. |
| `bool IsEmpty { get; }` | True when no entity matches (main thread). |
| `int ReadOnlyMask { get; }` | Bit i-1 set: type argument Ti is read-only for chunk runs and chunk jobs (see `QueryBuilder.ReadOnly`). |
| `uint ChangeVersion { get; }` | The version the change filter compares against. |
| `JobHandle ScheduleChunks<TJob>(TJob job, JobHandle dependsOn = default) where TJob : struct, IChunkJob<T1, T2, T3, T4, T5, T6>` | Schedules `job` asynchronously, tracked by the world: it reads the query's types and writes T1, T2, T3, T4, T5, T6, so it waits for the jobs that conflict with that and structural changes complete it first. |
| `JobHandle ScheduleChunks<TJob>(TJob job, in ComponentAccess extraAccess, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IChunkJob<T1, T2, T3, T4, T5, T6>` | Schedules `job` asynchronously; `extraAccess` adds what the job touches through lookups or other columns. |
| `JobHandle ScheduleForEach<TJob>(TJob job, JobHandle dependsOn = default) where TJob : struct, IForEach<T1, T2, T3, T4, T5, T6>` | Schedules `job` asynchronously, tracked by the world (see `NativeQuery.ScheduleForEach`). |
| `JobHandle ScheduleForEach<TJob>(TJob job, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEach<T1, T2, T3, T4, T5, T6>` | Schedules `job` asynchronously with explicit options. |
| `JobHandle ScheduleForEachWithEntity<TJob>(TJob job, JobHandle dependsOn = default) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4, T5, T6>` | Schedules `job` with the entity asynchronously, tracked by the world. |
| `JobHandle ScheduleForEachWithEntity<TJob>(TJob job, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4, T5, T6>` | Schedules `job` with the entity asynchronously with explicit options. |
| `NativeQuery<T1, T2, T3, T4, T5, T6> WithChangeVersion(uint sinceVersion)` | A copy whose change filter compares against `sinceVersion`. |
| `NativeQuery<T1, T2, T3, T4, T5, T6> WithSharedComponentFilter<TShared>(TShared value) where TShared : unmanaged` | A copy filtered to entities whose shared component `TShared` equals `value` (see `NativeQuery.SetSharedComponentFilter`). |
| `NativeQuery<T1, T2, T3, T4, T5, T6> WithoutFilter()` | A copy without shared component value filters. |
| `bool Equals(NativeQuery<T1, T2, T3, T4, T5, T6> other)` | Same query handle and change version. |
| `int CalculateEntityCount()` | Number of matching entities (main thread). |
| `void ForEach<TJob>(TJob job) where TJob : struct, IForEach<T1, T2, T3, T4, T5, T6>` | Runs a copy of `job` for every matching entity on the calling thread. |
| `void ForEach<TJob>(ref TJob job) where TJob : struct, IForEach<T1, T2, T3, T4, T5, T6>` | Runs `job` for every matching entity on the calling thread (see `NativeQuery.ForEach`). |
| `void ForEachWithEntity<TJob>(TJob job) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4, T5, T6>` | Runs a copy of `job` with the entity for every matching entity on the calling thread. |
| `void ForEachWithEntity<TJob>(ref TJob job) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4, T5, T6>` | Runs `job` with the entity for every matching entity on the calling thread. |
| `void RunChunks<TJob>(TJob job) where TJob : struct, IChunkJob<T1, T2, T3, T4, T5, T6>` | Runs a copy of `job` over every matching chunk on the calling thread. |
| `void RunChunks<TJob>(ref TJob job) where TJob : struct, IChunkJob<T1, T2, T3, T4, T5, T6>` | Runs `job` over every matching chunk on the calling thread (see `IChunkJob`). |
| `void ScheduleParallelChunks<TJob>(TJob job) where TJob : struct, IChunkJob<T1, T2, T3, T4, T5, T6>` | Runs `job` over all cores and blocks until done (see `NativeQuery.ScheduleParallel`). |
| `void ScheduleParallelChunks<TJob>(TJob job, in ScheduleOptions options) where TJob : struct, IChunkJob<T1, T2, T3, T4, T5, T6>` | Runs `job` over all cores with explicit options and blocks until done. |
| `void ScheduleParallelForEach<TJob>(TJob job) where TJob : struct, IForEach<T1, T2, T3, T4, T5, T6>` | Runs `job` over all cores and blocks until done (see `NativeQuery.ScheduleParallelForEach`). |
| `void ScheduleParallelForEach<TJob>(TJob job, in ScheduleOptions options) where TJob : struct, IForEach<T1, T2, T3, T4, T5, T6>` | Runs `job` over all cores with explicit options and blocks until done. |
| `void ScheduleParallelForEachWithEntity<TJob>(TJob job) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4, T5, T6>` | Runs `job` with the entity over all cores and blocks until done. |
| `void ScheduleParallelForEachWithEntity<TJob>(TJob job, in ScheduleOptions options) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4, T5, T6>` | Runs `job` with the entity over all cores with explicit options and blocks until done. |
| `static implicit operator NativeQuery(NativeQuery<T1, T2, T3, T4, T5, T6> query)` | The untyped query. |

### struct NativeQuery&lt;T1, T2, T3, T4, T5&gt;

```csharp
public readonly struct NativeQuery<T1, T2, T3, T4, T5> : IEquatable<NativeQuery<T1, T2, T3, T4, T5>> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged
```

A `NativeQuery` that knows the component types it hands to jobs, so per-entity jobs need no type arguments (`query.ForEach(ref job)`) and `NativeQuery.Chunks` yields typed spans. Blittable, one handle wide; converts to `NativeQuery` for every other API.

| Member | Description |
|---|---|
| `NativeQuery(NativeQuery query)` | Wraps an untyped query that requires every type argument (checked). |
| `readonly NativeQuery Query` | The untyped query. |
| `ChunkRuns<T1, T2, T3, T4, T5> Chunks { get; }` | Main thread: the matching entities as runs of consecutive rows with typed spans, so a plain `for` loop over `run.Span1`... needs no enabled-bit or change-filter checks (rows that fail them are never in a run). Each visited chunk's columns of T1, T2, T3, T4, T5 are marked changed with the world's current version, like `NativeQuery.ForEach`. No structural change may happen while enumerating. Buffer and tag types are not allowed. |
| `bool IsCreated { get; }` | True when this query was created by a world. |
| `bool IsEmpty { get; }` | True when no entity matches (main thread). |
| `int ReadOnlyMask { get; }` | Bit i-1 set: type argument Ti is read-only for chunk runs and chunk jobs (see `QueryBuilder.ReadOnly`). |
| `uint ChangeVersion { get; }` | The version the change filter compares against. |
| `JobHandle ScheduleChunks<TJob>(TJob job, JobHandle dependsOn = default) where TJob : struct, IChunkJob<T1, T2, T3, T4, T5>` | Schedules `job` asynchronously, tracked by the world: it reads the query's types and writes T1, T2, T3, T4, T5, so it waits for the jobs that conflict with that and structural changes complete it first. |
| `JobHandle ScheduleChunks<TJob>(TJob job, in ComponentAccess extraAccess, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IChunkJob<T1, T2, T3, T4, T5>` | Schedules `job` asynchronously; `extraAccess` adds what the job touches through lookups or other columns. |
| `JobHandle ScheduleForEach<TJob>(TJob job, JobHandle dependsOn = default) where TJob : struct, IForEach<T1, T2, T3, T4, T5>` | Schedules `job` asynchronously, tracked by the world (see `NativeQuery.ScheduleForEach`). |
| `JobHandle ScheduleForEach<TJob>(TJob job, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEach<T1, T2, T3, T4, T5>` | Schedules `job` asynchronously with explicit options. |
| `JobHandle ScheduleForEachWithEntity<TJob>(TJob job, JobHandle dependsOn = default) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4, T5>` | Schedules `job` with the entity asynchronously, tracked by the world. |
| `JobHandle ScheduleForEachWithEntity<TJob>(TJob job, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4, T5>` | Schedules `job` with the entity asynchronously with explicit options. |
| `NativeQuery<T1, T2, T3, T4, T5> WithChangeVersion(uint sinceVersion)` | A copy whose change filter compares against `sinceVersion`. |
| `NativeQuery<T1, T2, T3, T4, T5> WithSharedComponentFilter<TShared>(TShared value) where TShared : unmanaged` | A copy filtered to entities whose shared component `TShared` equals `value` (see `NativeQuery.SetSharedComponentFilter`). |
| `NativeQuery<T1, T2, T3, T4, T5> WithoutFilter()` | A copy without shared component value filters. |
| `bool Equals(NativeQuery<T1, T2, T3, T4, T5> other)` | Same query handle and change version. |
| `int CalculateEntityCount()` | Number of matching entities (main thread). |
| `void ForEach<TJob>(TJob job) where TJob : struct, IForEach<T1, T2, T3, T4, T5>` | Runs a copy of `job` for every matching entity on the calling thread. |
| `void ForEach<TJob>(ref TJob job) where TJob : struct, IForEach<T1, T2, T3, T4, T5>` | Runs `job` for every matching entity on the calling thread (see `NativeQuery.ForEach`). |
| `void ForEachWithEntity<TJob>(TJob job) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4, T5>` | Runs a copy of `job` with the entity for every matching entity on the calling thread. |
| `void ForEachWithEntity<TJob>(ref TJob job) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4, T5>` | Runs `job` with the entity for every matching entity on the calling thread. |
| `void RunChunks<TJob>(TJob job) where TJob : struct, IChunkJob<T1, T2, T3, T4, T5>` | Runs a copy of `job` over every matching chunk on the calling thread. |
| `void RunChunks<TJob>(ref TJob job) where TJob : struct, IChunkJob<T1, T2, T3, T4, T5>` | Runs `job` over every matching chunk on the calling thread (see `IChunkJob`). |
| `void ScheduleParallelChunks<TJob>(TJob job) where TJob : struct, IChunkJob<T1, T2, T3, T4, T5>` | Runs `job` over all cores and blocks until done (see `NativeQuery.ScheduleParallel`). |
| `void ScheduleParallelChunks<TJob>(TJob job, in ScheduleOptions options) where TJob : struct, IChunkJob<T1, T2, T3, T4, T5>` | Runs `job` over all cores with explicit options and blocks until done. |
| `void ScheduleParallelForEach<TJob>(TJob job) where TJob : struct, IForEach<T1, T2, T3, T4, T5>` | Runs `job` over all cores and blocks until done (see `NativeQuery.ScheduleParallelForEach`). |
| `void ScheduleParallelForEach<TJob>(TJob job, in ScheduleOptions options) where TJob : struct, IForEach<T1, T2, T3, T4, T5>` | Runs `job` over all cores with explicit options and blocks until done. |
| `void ScheduleParallelForEachWithEntity<TJob>(TJob job) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4, T5>` | Runs `job` with the entity over all cores and blocks until done. |
| `void ScheduleParallelForEachWithEntity<TJob>(TJob job, in ScheduleOptions options) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4, T5>` | Runs `job` with the entity over all cores with explicit options and blocks until done. |
| `static implicit operator NativeQuery(NativeQuery<T1, T2, T3, T4, T5> query)` | The untyped query. |

### struct NativeQuery&lt;T1, T2, T3, T4&gt;

```csharp
public readonly struct NativeQuery<T1, T2, T3, T4> : IEquatable<NativeQuery<T1, T2, T3, T4>> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged
```

A `NativeQuery` that knows the component types it hands to jobs, so per-entity jobs need no type arguments (`query.ForEach(ref job)`) and `NativeQuery.Chunks` yields typed spans. Blittable, one handle wide; converts to `NativeQuery` for every other API.

| Member | Description |
|---|---|
| `NativeQuery(NativeQuery query)` | Wraps an untyped query that requires every type argument (checked). |
| `readonly NativeQuery Query` | The untyped query. |
| `ChunkRuns<T1, T2, T3, T4> Chunks { get; }` | Main thread: the matching entities as runs of consecutive rows with typed spans, so a plain `for` loop over `run.Span1`... needs no enabled-bit or change-filter checks (rows that fail them are never in a run). Each visited chunk's columns of T1, T2, T3, T4 are marked changed with the world's current version, like `NativeQuery.ForEach`. No structural change may happen while enumerating. Buffer and tag types are not allowed. |
| `bool IsCreated { get; }` | True when this query was created by a world. |
| `bool IsEmpty { get; }` | True when no entity matches (main thread). |
| `int ReadOnlyMask { get; }` | Bit i-1 set: type argument Ti is read-only for chunk runs and chunk jobs (see `QueryBuilder.ReadOnly`). |
| `uint ChangeVersion { get; }` | The version the change filter compares against. |
| `JobHandle ScheduleChunks<TJob>(TJob job, JobHandle dependsOn = default) where TJob : struct, IChunkJob<T1, T2, T3, T4>` | Schedules `job` asynchronously, tracked by the world: it reads the query's types and writes T1, T2, T3, T4, so it waits for the jobs that conflict with that and structural changes complete it first. |
| `JobHandle ScheduleChunks<TJob>(TJob job, in ComponentAccess extraAccess, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IChunkJob<T1, T2, T3, T4>` | Schedules `job` asynchronously; `extraAccess` adds what the job touches through lookups or other columns. |
| `JobHandle ScheduleForEach<TJob>(TJob job, JobHandle dependsOn = default) where TJob : struct, IForEach<T1, T2, T3, T4>` | Schedules `job` asynchronously, tracked by the world (see `NativeQuery.ScheduleForEach`). |
| `JobHandle ScheduleForEach<TJob>(TJob job, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEach<T1, T2, T3, T4>` | Schedules `job` asynchronously with explicit options. |
| `JobHandle ScheduleForEachWithEntity<TJob>(TJob job, JobHandle dependsOn = default) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4>` | Schedules `job` with the entity asynchronously, tracked by the world. |
| `JobHandle ScheduleForEachWithEntity<TJob>(TJob job, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4>` | Schedules `job` with the entity asynchronously with explicit options. |
| `NativeQuery<T1, T2, T3, T4> WithChangeVersion(uint sinceVersion)` | A copy whose change filter compares against `sinceVersion`. |
| `NativeQuery<T1, T2, T3, T4> WithSharedComponentFilter<TShared>(TShared value) where TShared : unmanaged` | A copy filtered to entities whose shared component `TShared` equals `value` (see `NativeQuery.SetSharedComponentFilter`). |
| `NativeQuery<T1, T2, T3, T4> WithoutFilter()` | A copy without shared component value filters. |
| `bool Equals(NativeQuery<T1, T2, T3, T4> other)` | Same query handle and change version. |
| `int CalculateEntityCount()` | Number of matching entities (main thread). |
| `void ForEach<TJob>(TJob job) where TJob : struct, IForEach<T1, T2, T3, T4>` | Runs a copy of `job` for every matching entity on the calling thread. |
| `void ForEach<TJob>(ref TJob job) where TJob : struct, IForEach<T1, T2, T3, T4>` | Runs `job` for every matching entity on the calling thread (see `NativeQuery.ForEach`). |
| `void ForEachWithEntity<TJob>(TJob job) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4>` | Runs a copy of `job` with the entity for every matching entity on the calling thread. |
| `void ForEachWithEntity<TJob>(ref TJob job) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4>` | Runs `job` with the entity for every matching entity on the calling thread. |
| `void RunChunks<TJob>(TJob job) where TJob : struct, IChunkJob<T1, T2, T3, T4>` | Runs a copy of `job` over every matching chunk on the calling thread. |
| `void RunChunks<TJob>(ref TJob job) where TJob : struct, IChunkJob<T1, T2, T3, T4>` | Runs `job` over every matching chunk on the calling thread (see `IChunkJob`). |
| `void ScheduleParallelChunks<TJob>(TJob job) where TJob : struct, IChunkJob<T1, T2, T3, T4>` | Runs `job` over all cores and blocks until done (see `NativeQuery.ScheduleParallel`). |
| `void ScheduleParallelChunks<TJob>(TJob job, in ScheduleOptions options) where TJob : struct, IChunkJob<T1, T2, T3, T4>` | Runs `job` over all cores with explicit options and blocks until done. |
| `void ScheduleParallelForEach<TJob>(TJob job) where TJob : struct, IForEach<T1, T2, T3, T4>` | Runs `job` over all cores and blocks until done (see `NativeQuery.ScheduleParallelForEach`). |
| `void ScheduleParallelForEach<TJob>(TJob job, in ScheduleOptions options) where TJob : struct, IForEach<T1, T2, T3, T4>` | Runs `job` over all cores with explicit options and blocks until done. |
| `void ScheduleParallelForEachWithEntity<TJob>(TJob job) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4>` | Runs `job` with the entity over all cores and blocks until done. |
| `void ScheduleParallelForEachWithEntity<TJob>(TJob job, in ScheduleOptions options) where TJob : struct, IForEachWithEntity<T1, T2, T3, T4>` | Runs `job` with the entity over all cores with explicit options and blocks until done. |
| `static implicit operator NativeQuery(NativeQuery<T1, T2, T3, T4> query)` | The untyped query. |

### struct NativeQuery&lt;T1, T2, T3&gt;

```csharp
public readonly struct NativeQuery<T1, T2, T3> : IEquatable<NativeQuery<T1, T2, T3>> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged
```

A `NativeQuery` that knows the component types it hands to jobs, so per-entity jobs need no type arguments (`query.ForEach(ref job)`) and `NativeQuery.Chunks` yields typed spans. Blittable, one handle wide; converts to `NativeQuery` for every other API.

| Member | Description |
|---|---|
| `NativeQuery(NativeQuery query)` | Wraps an untyped query that requires every type argument (checked). |
| `readonly NativeQuery Query` | The untyped query. |
| `ChunkRuns<T1, T2, T3> Chunks { get; }` | Main thread: the matching entities as runs of consecutive rows with typed spans, so a plain `for` loop over `run.Span1`... needs no enabled-bit or change-filter checks (rows that fail them are never in a run). Each visited chunk's columns of T1, T2, T3 are marked changed with the world's current version, like `NativeQuery.ForEach`. No structural change may happen while enumerating. Buffer and tag types are not allowed. |
| `bool IsCreated { get; }` | True when this query was created by a world. |
| `bool IsEmpty { get; }` | True when no entity matches (main thread). |
| `int ReadOnlyMask { get; }` | Bit i-1 set: type argument Ti is read-only for chunk runs and chunk jobs (see `QueryBuilder.ReadOnly`). |
| `uint ChangeVersion { get; }` | The version the change filter compares against. |
| `JobHandle ScheduleChunks<TJob>(TJob job, JobHandle dependsOn = default) where TJob : struct, IChunkJob<T1, T2, T3>` | Schedules `job` asynchronously, tracked by the world: it reads the query's types and writes T1, T2, T3, so it waits for the jobs that conflict with that and structural changes complete it first. |
| `JobHandle ScheduleChunks<TJob>(TJob job, in ComponentAccess extraAccess, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IChunkJob<T1, T2, T3>` | Schedules `job` asynchronously; `extraAccess` adds what the job touches through lookups or other columns. |
| `JobHandle ScheduleForEach<TJob>(TJob job, JobHandle dependsOn = default) where TJob : struct, IForEach<T1, T2, T3>` | Schedules `job` asynchronously, tracked by the world (see `NativeQuery.ScheduleForEach`). |
| `JobHandle ScheduleForEach<TJob>(TJob job, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEach<T1, T2, T3>` | Schedules `job` asynchronously with explicit options. |
| `JobHandle ScheduleForEachWithEntity<TJob>(TJob job, JobHandle dependsOn = default) where TJob : struct, IForEachWithEntity<T1, T2, T3>` | Schedules `job` with the entity asynchronously, tracked by the world. |
| `JobHandle ScheduleForEachWithEntity<TJob>(TJob job, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEachWithEntity<T1, T2, T3>` | Schedules `job` with the entity asynchronously with explicit options. |
| `NativeQuery<T1, T2, T3> WithChangeVersion(uint sinceVersion)` | A copy whose change filter compares against `sinceVersion`. |
| `NativeQuery<T1, T2, T3> WithSharedComponentFilter<TShared>(TShared value) where TShared : unmanaged` | A copy filtered to entities whose shared component `TShared` equals `value` (see `NativeQuery.SetSharedComponentFilter`). |
| `NativeQuery<T1, T2, T3> WithoutFilter()` | A copy without shared component value filters. |
| `bool Equals(NativeQuery<T1, T2, T3> other)` | Same query handle and change version. |
| `int CalculateEntityCount()` | Number of matching entities (main thread). |
| `void ForEach<TJob>(TJob job) where TJob : struct, IForEach<T1, T2, T3>` | Runs a copy of `job` for every matching entity on the calling thread. |
| `void ForEach<TJob>(ref TJob job) where TJob : struct, IForEach<T1, T2, T3>` | Runs `job` for every matching entity on the calling thread (see `NativeQuery.ForEach`). |
| `void ForEachWithEntity<TJob>(TJob job) where TJob : struct, IForEachWithEntity<T1, T2, T3>` | Runs a copy of `job` with the entity for every matching entity on the calling thread. |
| `void ForEachWithEntity<TJob>(ref TJob job) where TJob : struct, IForEachWithEntity<T1, T2, T3>` | Runs `job` with the entity for every matching entity on the calling thread. |
| `void RunChunks<TJob>(TJob job) where TJob : struct, IChunkJob<T1, T2, T3>` | Runs a copy of `job` over every matching chunk on the calling thread. |
| `void RunChunks<TJob>(ref TJob job) where TJob : struct, IChunkJob<T1, T2, T3>` | Runs `job` over every matching chunk on the calling thread (see `IChunkJob`). |
| `void ScheduleParallelChunks<TJob>(TJob job) where TJob : struct, IChunkJob<T1, T2, T3>` | Runs `job` over all cores and blocks until done (see `NativeQuery.ScheduleParallel`). |
| `void ScheduleParallelChunks<TJob>(TJob job, in ScheduleOptions options) where TJob : struct, IChunkJob<T1, T2, T3>` | Runs `job` over all cores with explicit options and blocks until done. |
| `void ScheduleParallelForEach<TJob>(TJob job) where TJob : struct, IForEach<T1, T2, T3>` | Runs `job` over all cores and blocks until done (see `NativeQuery.ScheduleParallelForEach`). |
| `void ScheduleParallelForEach<TJob>(TJob job, in ScheduleOptions options) where TJob : struct, IForEach<T1, T2, T3>` | Runs `job` over all cores with explicit options and blocks until done. |
| `void ScheduleParallelForEachWithEntity<TJob>(TJob job) where TJob : struct, IForEachWithEntity<T1, T2, T3>` | Runs `job` with the entity over all cores and blocks until done. |
| `void ScheduleParallelForEachWithEntity<TJob>(TJob job, in ScheduleOptions options) where TJob : struct, IForEachWithEntity<T1, T2, T3>` | Runs `job` with the entity over all cores with explicit options and blocks until done. |
| `static implicit operator NativeQuery(NativeQuery<T1, T2, T3> query)` | The untyped query. |

### struct NativeQuery&lt;T1, T2&gt;

```csharp
public readonly struct NativeQuery<T1, T2> : IEquatable<NativeQuery<T1, T2>> where T1 : unmanaged where T2 : unmanaged
```

A `NativeQuery` that knows the component types it hands to jobs, so per-entity jobs need no type arguments (`query.ForEach(ref job)`) and `NativeQuery.Chunks` yields typed spans. Blittable, one handle wide; converts to `NativeQuery` for every other API.

| Member | Description |
|---|---|
| `NativeQuery(NativeQuery query)` | Wraps an untyped query that requires every type argument (checked). |
| `readonly NativeQuery Query` | The untyped query. |
| `ChunkRuns<T1, T2> Chunks { get; }` | Main thread: the matching entities as runs of consecutive rows with typed spans, so a plain `for` loop over `run.Span1`... needs no enabled-bit or change-filter checks (rows that fail them are never in a run). Each visited chunk's columns of T1, T2 are marked changed with the world's current version, like `NativeQuery.ForEach`. No structural change may happen while enumerating. Buffer and tag types are not allowed. |
| `bool IsCreated { get; }` | True when this query was created by a world. |
| `bool IsEmpty { get; }` | True when no entity matches (main thread). |
| `int ReadOnlyMask { get; }` | Bit i-1 set: type argument Ti is read-only for chunk runs and chunk jobs (see `QueryBuilder.ReadOnly`). |
| `uint ChangeVersion { get; }` | The version the change filter compares against. |
| `JobHandle ScheduleChunks<TJob>(TJob job, JobHandle dependsOn = default) where TJob : struct, IChunkJob<T1, T2>` | Schedules `job` asynchronously, tracked by the world: it reads the query's types and writes T1, T2, so it waits for the jobs that conflict with that and structural changes complete it first. |
| `JobHandle ScheduleChunks<TJob>(TJob job, in ComponentAccess extraAccess, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IChunkJob<T1, T2>` | Schedules `job` asynchronously; `extraAccess` adds what the job touches through lookups or other columns. |
| `JobHandle ScheduleForEach<TJob>(TJob job, JobHandle dependsOn = default) where TJob : struct, IForEach<T1, T2>` | Schedules `job` asynchronously, tracked by the world (see `NativeQuery.ScheduleForEach`). |
| `JobHandle ScheduleForEach<TJob>(TJob job, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEach<T1, T2>` | Schedules `job` asynchronously with explicit options. |
| `JobHandle ScheduleForEachWithEntity<TJob>(TJob job, JobHandle dependsOn = default) where TJob : struct, IForEachWithEntity<T1, T2>` | Schedules `job` with the entity asynchronously, tracked by the world. |
| `JobHandle ScheduleForEachWithEntity<TJob>(TJob job, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEachWithEntity<T1, T2>` | Schedules `job` with the entity asynchronously with explicit options. |
| `NativeQuery<T1, T2> WithChangeVersion(uint sinceVersion)` | A copy whose change filter compares against `sinceVersion`. |
| `NativeQuery<T1, T2> WithSharedComponentFilter<TShared>(TShared value) where TShared : unmanaged` | A copy filtered to entities whose shared component `TShared` equals `value` (see `NativeQuery.SetSharedComponentFilter`). |
| `NativeQuery<T1, T2> WithoutFilter()` | A copy without shared component value filters. |
| `bool Equals(NativeQuery<T1, T2> other)` | Same query handle and change version. |
| `int CalculateEntityCount()` | Number of matching entities (main thread). |
| `void ForEach<TJob>(TJob job) where TJob : struct, IForEach<T1, T2>` | Runs a copy of `job` for every matching entity on the calling thread. |
| `void ForEach<TJob>(ref TJob job) where TJob : struct, IForEach<T1, T2>` | Runs `job` for every matching entity on the calling thread (see `NativeQuery.ForEach`). |
| `void ForEachWithEntity<TJob>(TJob job) where TJob : struct, IForEachWithEntity<T1, T2>` | Runs a copy of `job` with the entity for every matching entity on the calling thread. |
| `void ForEachWithEntity<TJob>(ref TJob job) where TJob : struct, IForEachWithEntity<T1, T2>` | Runs `job` with the entity for every matching entity on the calling thread. |
| `void RunChunks<TJob>(TJob job) where TJob : struct, IChunkJob<T1, T2>` | Runs a copy of `job` over every matching chunk on the calling thread. |
| `void RunChunks<TJob>(ref TJob job) where TJob : struct, IChunkJob<T1, T2>` | Runs `job` over every matching chunk on the calling thread (see `IChunkJob`). |
| `void ScheduleParallelChunks<TJob>(TJob job) where TJob : struct, IChunkJob<T1, T2>` | Runs `job` over all cores and blocks until done (see `NativeQuery.ScheduleParallel`). |
| `void ScheduleParallelChunks<TJob>(TJob job, in ScheduleOptions options) where TJob : struct, IChunkJob<T1, T2>` | Runs `job` over all cores with explicit options and blocks until done. |
| `void ScheduleParallelForEach<TJob>(TJob job) where TJob : struct, IForEach<T1, T2>` | Runs `job` over all cores and blocks until done (see `NativeQuery.ScheduleParallelForEach`). |
| `void ScheduleParallelForEach<TJob>(TJob job, in ScheduleOptions options) where TJob : struct, IForEach<T1, T2>` | Runs `job` over all cores with explicit options and blocks until done. |
| `void ScheduleParallelForEachWithEntity<TJob>(TJob job) where TJob : struct, IForEachWithEntity<T1, T2>` | Runs `job` with the entity over all cores and blocks until done. |
| `void ScheduleParallelForEachWithEntity<TJob>(TJob job, in ScheduleOptions options) where TJob : struct, IForEachWithEntity<T1, T2>` | Runs `job` with the entity over all cores with explicit options and blocks until done. |
| `static implicit operator NativeQuery(NativeQuery<T1, T2> query)` | The untyped query. |

### struct NativeQuery&lt;T1&gt;

```csharp
public readonly struct NativeQuery<T1> : IEquatable<NativeQuery<T1>> where T1 : unmanaged
```

A `NativeQuery` that knows the component types it hands to jobs, so per-entity jobs need no type arguments (`query.ForEach(ref job)`) and `NativeQuery.Chunks` yields typed spans. Blittable, one handle wide; converts to `NativeQuery` for every other API.

| Member | Description |
|---|---|
| `NativeQuery(NativeQuery query)` | Wraps an untyped query that requires every type argument (checked). |
| `readonly NativeQuery Query` | The untyped query. |
| `ChunkRuns<T1> Chunks { get; }` | Main thread: the matching entities as runs of consecutive rows with typed spans, so a plain `for` loop over `run.Span1`... needs no enabled-bit or change-filter checks (rows that fail them are never in a run). Each visited chunk's columns of T1 are marked changed with the world's current version, like `NativeQuery.ForEach`. No structural change may happen while enumerating. Buffer and tag types are not allowed. |
| `bool IsCreated { get; }` | True when this query was created by a world. |
| `bool IsEmpty { get; }` | True when no entity matches (main thread). |
| `int ReadOnlyMask { get; }` | Bit i-1 set: type argument Ti is read-only for chunk runs and chunk jobs (see `QueryBuilder.ReadOnly`). |
| `uint ChangeVersion { get; }` | The version the change filter compares against. |
| `JobHandle ScheduleChunks<TJob>(TJob job, JobHandle dependsOn = default) where TJob : struct, IChunkJob<T1>` | Schedules `job` asynchronously, tracked by the world: it reads the query's types and writes T1, so it waits for the jobs that conflict with that and structural changes complete it first. |
| `JobHandle ScheduleChunks<TJob>(TJob job, in ComponentAccess extraAccess, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IChunkJob<T1>` | Schedules `job` asynchronously; `extraAccess` adds what the job touches through lookups or other columns. |
| `JobHandle ScheduleForEach<TJob>(TJob job, JobHandle dependsOn = default) where TJob : struct, IForEach<T1>` | Schedules `job` asynchronously, tracked by the world (see `NativeQuery.ScheduleForEach`). |
| `JobHandle ScheduleForEach<TJob>(TJob job, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEach<T1>` | Schedules `job` asynchronously with explicit options. |
| `JobHandle ScheduleForEachWithEntity<TJob>(TJob job, JobHandle dependsOn = default) where TJob : struct, IForEachWithEntity<T1>` | Schedules `job` with the entity asynchronously, tracked by the world. |
| `JobHandle ScheduleForEachWithEntity<TJob>(TJob job, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IForEachWithEntity<T1>` | Schedules `job` with the entity asynchronously with explicit options. |
| `NativeQuery<T1> WithChangeVersion(uint sinceVersion)` | A copy whose change filter compares against `sinceVersion`. |
| `NativeQuery<T1> WithSharedComponentFilter<TShared>(TShared value) where TShared : unmanaged` | A copy filtered to entities whose shared component `TShared` equals `value` (see `NativeQuery.SetSharedComponentFilter`). |
| `NativeQuery<T1> WithoutFilter()` | A copy without shared component value filters. |
| `bool Equals(NativeQuery<T1> other)` | Same query handle and change version. |
| `int CalculateEntityCount()` | Number of matching entities (main thread). |
| `void ForEach<TJob>(TJob job) where TJob : struct, IForEach<T1>` | Runs a copy of `job` for every matching entity on the calling thread. |
| `void ForEach<TJob>(ref TJob job) where TJob : struct, IForEach<T1>` | Runs `job` for every matching entity on the calling thread (see `NativeQuery.ForEach`). |
| `void ForEachWithEntity<TJob>(TJob job) where TJob : struct, IForEachWithEntity<T1>` | Runs a copy of `job` with the entity for every matching entity on the calling thread. |
| `void ForEachWithEntity<TJob>(ref TJob job) where TJob : struct, IForEachWithEntity<T1>` | Runs `job` with the entity for every matching entity on the calling thread. |
| `void RunChunks<TJob>(TJob job) where TJob : struct, IChunkJob<T1>` | Runs a copy of `job` over every matching chunk on the calling thread. |
| `void RunChunks<TJob>(ref TJob job) where TJob : struct, IChunkJob<T1>` | Runs `job` over every matching chunk on the calling thread (see `IChunkJob`). |
| `void ScheduleParallelChunks<TJob>(TJob job) where TJob : struct, IChunkJob<T1>` | Runs `job` over all cores and blocks until done (see `NativeQuery.ScheduleParallel`). |
| `void ScheduleParallelChunks<TJob>(TJob job, in ScheduleOptions options) where TJob : struct, IChunkJob<T1>` | Runs `job` over all cores with explicit options and blocks until done. |
| `void ScheduleParallelForEach<TJob>(TJob job) where TJob : struct, IForEach<T1>` | Runs `job` over all cores and blocks until done (see `NativeQuery.ScheduleParallelForEach`). |
| `void ScheduleParallelForEach<TJob>(TJob job, in ScheduleOptions options) where TJob : struct, IForEach<T1>` | Runs `job` over all cores with explicit options and blocks until done. |
| `void ScheduleParallelForEachWithEntity<TJob>(TJob job) where TJob : struct, IForEachWithEntity<T1>` | Runs `job` with the entity over all cores and blocks until done. |
| `void ScheduleParallelForEachWithEntity<TJob>(TJob job, in ScheduleOptions options) where TJob : struct, IForEachWithEntity<T1>` | Runs `job` with the entity over all cores with explicit options and blocks until done. |
| `static implicit operator NativeQuery(NativeQuery<T1> query)` | The untyped query. |

### struct NativeWorld

```csharp
public struct NativeWorld : IDisposable, IEquatable<NativeWorld>
```

Handle over a fully unmanaged ECS world (a `WorldData*` in native memory). Copying the handle copies the pointer; `NativeWorld.Dispose` frees all native memory of the world. Structural changes (create, destroy, add, remove) are main-thread only. `NativeWorld.Exists` and the `ComponentType`-based accessors are job-callable; the generic accessors read `ComponentType` (a managed static) and are therefore main-thread / .NET only.

| Member | Description |
|---|---|
| `Archetype EmptyArchetype { get; }` | The archetype with no components. |
| `NativeAllocator Allocator { get; }` | The allocator this world uses. |
| `bool IsCreated { get; }` | True until `NativeWorld.Dispose` is called on this handle. |
| `int ArchetypeCount { get; }` | Number of archetypes created so far (including the empty archetype). |
| `int EntityCount { get; }` | Number of live entities. |
| `int FreeChunkCount { get; }` | Number of empty chunks waiting in the world's free pool. |
| `int JobsInFlight { get; }` | Number of jobs scheduled on this world that have not finished yet (without the host engine's, see `HostJobSystem`). |
| `int TotalChunkCount { get; }` | Number of 16 KiB chunks currently owned by the world (in use + pooled). |
| `uint GlobalVersion { get; }` | The global change version. Starts at 1; bumped by `NativeWorld.IncrementVersion`. |
| `Archetype GetArchetype(Entity entity)` | The archetype an entity currently belongs to. |
| `Archetype GetArchetype(int index)` | Archetype by creation index (0 = empty archetype). |
| `Archetype GetOrCreateArchetype(ComponentType* types, int count)` | Finds or creates the archetype for a set of component types (any order; duplicates throw). |
| `Archetype GetOrCreateArchetype(params ComponentType[] types)` | Finds or creates the archetype for a set of component types (any order; duplicates throw). |
| `BufferLookup<T> GetBufferLookup<T>(ComponentType type, bool readOnly = false) where T : unmanaged` | Random-access dynamic buffer lookup with an explicit (job-safe) component type. |
| `BufferLookup<T> GetBufferLookup<T>(bool readOnly = false) where T : unmanaged` | Random-access dynamic buffer lookup for jobs (main thread: reads `ComponentType`). |
| `ComponentLookup<T> GetComponentLookup<T>(ComponentType type, bool readOnly = false) where T : unmanaged` | Random-access lookup with an explicit (job-safe) component type. |
| `ComponentLookup<T> GetComponentLookup<T>(bool readOnly = false) where T : unmanaged` | Random-access component lookup for jobs. Captures the type and the current `NativeWorld.GlobalVersion`. |
| `DynamicBuffer<T> AddBuffer<T>(Entity entity) where T : unmanaged` | Adds an empty buffer of element type `T` (no-op when present) and returns it. Structural change. |
| `DynamicBuffer<T> GetBuffer<T>(Entity entity) where T : unmanaged` | The entity's buffer of element type `T`. Throws when dead or absent. Valid until the next structural change. Main thread: first completes the scheduled jobs of this world that read or write the buffer type (growing the buffer may reallocate memory they read), and no other job. |
| `DynamicBuffer<T> GetBuffer<T>(Entity entity, ComponentType type) where T : unmanaged` | The entity's buffer of `type` (job-callable with a captured type). Throws when dead or absent. |
| `DynamicBuffer<T> GetSingletonBuffer<T>(bool readOnly = false) where T : unmanaged` | The only dynamic buffer of element type `T` in the world (bumps its change version unless `readOnly`). |
| `Entity CreateEntity()` | Creates an entity with no components. |
| `Entity CreateEntity(Archetype archetype)` | Creates an entity in `archetype` with zeroed components. |
| `Entity CreateEntity<T1, T2, T3, T4>(in T1 c1, in T2 c2, in T3 c3, in T4 c4) where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged` | Creates an entity with four components. |
| `Entity CreateEntity<T1, T2, T3>(in T1 c1, in T2 c2, in T3 c3) where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged` | Creates an entity with three components. |
| `Entity CreateEntity<T1, T2>(in T1 c1, in T2 c2) where T1 : unmanaged where T2 : unmanaged` | Creates an entity with two components. |
| `Entity CreateEntity<T1>(in T1 c1) where T1 : unmanaged` | Creates an entity with one component. |
| `Entity GetSingletonEntity<T>() where T : unmanaged` | The only entity with `T`. Throws (constant message) when there are zero or several. |
| `Entity Instantiate(Entity prefab)` | Creates a copy of `prefab` with every component, enabled bit and dynamic buffer (heap-spilled buffers get their own copy). The copy does not get the `Prefab` tag. When the source has a `LinkedEntityGroup` buffer the whole group is copied and the returned entity is the root's copy; entity fields that point inside the group are redirected to the copies (see `EntityReferences`). A reference to the source itself is redirected to the copy too. Main thread. |
| `EntityCommandBuffer CreateCommandBuffer()` | Creates a command buffer that uses this world's allocator. Play it back with `EntityCommandBuffer.Playback`. |
| `JobHandle ScheduleParallelFor<TJob>(TJob job, int count, in ComponentAccess access, JobHandle dependsOn = default) where TJob : struct, IParallelForJob` | Schedules an `IParallelForJob` over [0, `count`) that the world's dependency tracker knows about: it runs after `dependsOn` and after the jobs `access` conflicts with, and structural changes that touch its types complete it first. |
| `JobHandle ScheduleParallelFor<TJob>(TJob job, int count, in ComponentAccess access, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IParallelForJob` | `NativeWorld.ScheduleParallelFor` with explicit split options. |
| `NativeQuery CreateQuery(QueryDesc desc)` | Creates (or returns the cached identical) query. |
| `QueryBuilder Query()` | Starts a fluent query builder. |
| `QueryBuilder<T1, T2, T3, T4, T5, T6> Query<T1, T2, T3, T4, T5, T6>() where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged where T6 : unmanaged` | Starts a typed query that requires `T1`, `T2`, `T3`, `T4`, `T5`, `T6`. The built `NativeQuery` knows its component types, so `ForEach(ref job)` needs no type arguments and `foreach (var run in query.Chunks)` hands out typed spans. |
| `QueryBuilder<T1, T2, T3, T4, T5> Query<T1, T2, T3, T4, T5>() where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged` | Starts a typed query that requires `T1`, `T2`, `T3`, `T4`, `T5`. The built `NativeQuery` knows its component types, so `ForEach(ref job)` needs no type arguments and `foreach (var run in query.Chunks)` hands out typed spans. |
| `QueryBuilder<T1, T2, T3, T4> Query<T1, T2, T3, T4>() where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged` | Starts a typed query that requires `T1`, `T2`, `T3`, `T4`. The built `NativeQuery` knows its component types, so `ForEach(ref job)` needs no type arguments and `foreach (var run in query.Chunks)` hands out typed spans. |
| `QueryBuilder<T1, T2, T3> Query<T1, T2, T3>() where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged` | Starts a typed query that requires `T1`, `T2`, `T3`. The built `NativeQuery` knows its component types, so `ForEach(ref job)` needs no type arguments and `foreach (var run in query.Chunks)` hands out typed spans. |
| `QueryBuilder<T1, T2> Query<T1, T2>() where T1 : unmanaged where T2 : unmanaged` | Starts a typed query that requires `T1`, `T2`. The built `NativeQuery` knows its component types, so `ForEach(ref job)` needs no type arguments and `foreach (var run in query.Chunks)` hands out typed spans. |
| `QueryBuilder<T1> Query<T1>() where T1 : unmanaged` | Starts a typed query that requires `T1`. The built `NativeQuery` knows its component types, so `ForEach(ref job)` needs no type arguments and `foreach (var run in query.Chunks)` hands out typed spans. |
| `T GetSharedComponent<T>(Entity entity) where T : unmanaged` | The entity's value of the shared component `T`. Throws when the entity is dead or lacks it. |
| `T GetSharedValue<T>(int valueIndex) where T : unmanaged` | The value with index `valueIndex` (see `NativeWorld.GetSharedValueIndex`); throws when the index is not in use. |
| `T GetSingleton<T>() where T : unmanaged` | The value of the only `T` in the world. Throws when there are zero or several. |
| `bool Equals(NativeWorld other)` | True when both handles mean the same world. |
| `bool Exists(Entity entity)` | True when `entity` is alive. Job-callable. |
| `bool HasBuffer<T>(Entity entity) where T : unmanaged` | True when the entity is alive and has a buffer of element type `T`. |
| `bool HasChunkComponent(Entity entity, ComponentType type)` | True when the entity is alive and its chunk has the chunk component `type`. Job-callable. |
| `bool HasChunkComponent<T>(Entity entity) where T : unmanaged` | True when the entity is alive and its chunk has the chunk component `T`. Main thread. |
| `bool HasComponent(Entity entity, ComponentType type)` | True when the entity is alive and has `type`. Job-callable. |
| `bool HasComponent<T>(Entity entity) where T : unmanaged` | True when the entity is alive and has `T`. |
| `bool HasSharedComponent<T>(Entity entity) where T : unmanaged` | True when the entity is alive and has the shared component `T`. |
| `bool HasSingleton<T>() where T : unmanaged` | True when exactly one entity has `T` (enabled). |
| `bool IsComponentEnabled(Entity entity, ComponentType type)` | True when `entity` has `type` and it is enabled (a type that is not enableable counts as enabled). Throws when the entity is dead or lacks the component. |
| `bool IsComponentEnabled<T>(Entity entity) where T : unmanaged` | True when the entity's `T` is enabled (see `NativeWorld.IsComponentEnabled`). |
| `bool ReleaseSharedValue<T>(T value) where T : unmanaged` | Drops one reference taken by `NativeWorld.InternSharedValue`. The value is released once no entity holds it and no pin is left. Returns false when `value` has no pin. Main thread. |
| `bool TryGetChunkComponent<T>(Entity entity, out T value) where T : unmanaged` | The value of `T` in the entity's chunk, when the entity is alive and has it. Main thread. |
| `bool TryGetComponent<T>(Entity entity, out T value) where T : unmanaged` | Gets the component when present. |
| `bool TryGetSingleton<T>(out T value) where T : unmanaged` | The only `T` in the world, when exactly one entity has it. |
| `bool TryGetSingletonBuffer<T>(out DynamicBuffer<T> buffer, bool readOnly = false) where T : unmanaged` | The only dynamic buffer of element type `T`, when exactly one entity has it. |
| `bool TryGetSingletonEntity<T>(out Entity entity) where T : unmanaged` | The only entity with `T`, when exactly one has it. |
| `int GetSharedComponentIndex<T>(Entity entity) where T : unmanaged` | The world-specific index of the entity's value of `T` (0 = the default value). Entities with equal indices share chunks. The index names the value while it is in use; a released index may be reused by another value. Throws when the entity is dead or lacks it. |
| `int GetSharedValueCount<T>() where T : unmanaged` | Number of distinct values of `T` in use in this world, the default value (index 0) included. |
| `int GetSharedValueIndex<T>(T value) where T : unmanaged` | The index of `value` in this world, or -1 when it is not in use (no entity holds it and it is not pinned with `NativeWorld.InternSharedValue`). The default value is always 0. An index names the value only while it is in use: once released, the index may be reused by another value. |
| `int InternSharedValue<T>(T value) where T : unmanaged` | Interns `value` (when new), pins it with one reference and returns its index: the value and its index stay valid until a matching `NativeWorld.ReleaseSharedValue`, even when no entity holds it. Main thread. |
| `ref T GetChunkComponent<T>(Entity entity) where T : unmanaged` | Reference to the value of `T` in the entity's chunk (shared by every entity in the chunk). Throws when the entity is dead or lacks it. Does not bump the change version. Valid until the next structural change (which can move the entity to another chunk). Main thread. |
| `ref T GetChunkComponent<T>(Entity entity, ComponentType type) where T : unmanaged` | Reference to the entity's chunk value of `type`. Job-callable: with FRENT_NATIVE_CHECKS a dead entity or a missing type throws; without checks the result is undefined then. Does not bump the change version. A job may only write the chunk values of chunks no other thread touches (prefer `ChunkView`). |
| `ref T GetComponent<T>(Entity entity) where T : unmanaged` | Reference to the entity's `T`. Throws when the entity is dead or lacks the component. Does not bump the change version (use `NativeWorld.SetComponent` or ChunkView.MarkChanged for that). |
| `ref T GetComponentForWrite<T>(Entity entity) where T : unmanaged` | A reference to the entity's `T` for changing it in place: bumps the column's change version now, and in Debug builds checks the access as a write (no uncompleted job may read or write the type), which `NativeWorld.GetComponent` cannot do because it may only be read through. Throws when absent. |
| `ref T GetSingletonRW<T>() where T : unmanaged` | Reference to the only `T` in the world for writing (bumps its change version). |
| `static NativeWorld Create(int initialEntityCapacity = 1024)` | Creates a world with the default allocator. |
| `static NativeWorld Create(int initialEntityCapacity, NativeAllocator allocator)` | Creates a world whose native memory comes from `allocator`. |
| `void AddChunkComponent(Entity entity, ComponentType type)` | Adds the chunk component `type` (structural; keeps the value of the chunk the entity lands in). Main thread. |
| `void AddChunkComponent(Entity entity, ComponentType type, void* value)` | Adds the chunk component `type` (structural) and writes `value` (ElementSize bytes; null = keep) to the entity's chunk. Main thread. |
| `void AddChunkComponent(NativeQuery query, ComponentType type)` | Untyped bulk add of the chunk component `type`, keeping chunk values (see `NativeWorld.AddChunkComponent`). Main thread. |
| `void AddChunkComponent(NativeQuery query, ComponentType type, void* value)` | Untyped bulk add of the chunk component `type` (see `NativeWorld.AddChunkComponent`; null = keep values). Main thread. |
| `void AddChunkComponent<T>(Entity entity) where T : unmanaged` | Adds the chunk component `T` to the entity (structural: the entity moves to the archetype with the type). The entity then sees the value of the chunk it lands in: an existing chunk keeps its value, a new chunk starts at default (or with the source chunk's values of chunk components both archetypes share). No-op when the entity already has it. Main thread. |
| `void AddChunkComponent<T>(Entity entity, in T value) where T : unmanaged` | Adds the chunk component `T` (see `NativeWorld.AddChunkComponent`) and writes `value` to the chunk the entity ends up in, which changes it for every entity in that chunk. When the entity already has it, only the value is written. Main thread. |
| `void AddChunkComponent<T>(NativeQuery query) where T : unmanaged` | Adds the chunk component `T` to every entity matching `query` (bulk; rows move in contiguous runs to the destination archetype's tail). Chunks keep their values: a destination chunk that already existed keeps its value, a new one starts at default (or with the source chunk's values of chunk components both archetypes share). Entities that already have it are untouched. Main thread. |
| `void AddChunkComponent<T>(NativeQuery query, in T value) where T : unmanaged` | Adds the chunk component `T` to every entity matching `query` (bulk) and writes `value` to every chunk that holds a matched entity afterwards: all chunks of matched archetypes that already had it, and every destination chunk that received moved rows. The destination's previously partial last chunk is one of those, so entities already in it (which may not match the query) see the value too. When the query's enabled-state filter lets only some rows of an archetype through, those entities are changed one by one and the value goes to the chunk each of them ends up in. Main thread. |
| `void AddComponent(Entity entity, ComponentType type, void* value)` | Adds a component from raw bytes (copied; null = zeroed). Sets the value when already present. |
| `void AddComponent(NativeQuery query, ComponentType type, void* value)` | Adds `type` to every entity matching `query`, one archetype at a time. When the source and destination chunks have the same layout (adding a tag) whole chunks are relabelled without touching any row; otherwise rows move in contiguous runs (one memcpy per column per run). The new column is filled from `value` (null = zeroed). Entities that already have the type keep their archetype; their value is overwritten when `value` is not null. Main thread. |
| `void AddComponent<T>(Entity entity) where T : unmanaged` | Adds a zeroed `T` (or a tag). |
| `void AddComponent<T>(Entity entity, in T value) where T : unmanaged` | Adds `T` (moves the entity to another archetype). Sets the value when already present. |
| `void AddComponent<T>(NativeQuery query) where T : unmanaged` | Adds a zeroed `T` (or a tag) to every entity matching `query` (bulk). |
| `void AddComponent<T>(NativeQuery query, in T value) where T : unmanaged` | Adds `T` set to `value` to every entity matching `query` (bulk). |
| `void AddSharedComponent<T>(Entity entity) where T : unmanaged` | Adds the shared component `T` with its default (all-zero) value. No-op when present. Main thread. |
| `void AddSharedComponent<T>(Entity entity, T value) where T : unmanaged` | Adds the shared component `T` with `value`: one move straight to the archetype (and chunks) of that value. When the entity already has it, this sets the value (see `NativeWorld.SetSharedComponent`). Main thread. |
| `void AddSharedComponent<T>(NativeQuery query) where T : unmanaged` | Adds the shared component `T` at its default value to every matching entity that lacks it. Main thread. |
| `void AddSharedComponent<T>(NativeQuery query, T value) where T : unmanaged` | Adds the shared component `T` with `value` to every entity matching `query`; entities that already have it get the value. Each matched archetype moves as a whole (rows in contiguous runs; a pure value change relabels whole chunks without copying rows). When the query's enabled-state filter lets only some rows of an archetype through, those entities move one by one. Main thread. |
| `void CompleteAllJobs()` | Completes every job scheduled on this world and rethrows, in one `System.AggregateException`, every exception those jobs threw that no `JobHandle.Complete` observed yet. Main thread. |
| `void CompleteJobs(in ComponentAccess access)` | Completes the jobs that conflict with `access`: the writers of its read types, the writers and readers of its written types, and jobs with an empty access set (an empty `access` completes everything). Use it before touching components from the main thread. Rethrows their exceptions. |
| `void CreateEntities(Archetype archetype, Entity* output, int count)` | Bulk-creates `count` zeroed entities, writing the handles to `output` (may be null). |
| `void CreateEntities(Archetype archetype, Span<Entity> output)` | Bulk-creates entities, one per element of `output` (main-thread convenience). |
| `void CreateEntities(Archetype archetype, int count)` | Bulk-creates `count` zeroed entities and discards the handles. |
| `void DestroyEntities(NativeQuery query)` | Destroys every entity matching `query` without moving any component data. Archetypes with cleanup components move to their cleanup archetype in bulk instead (see `NativeWorld.DestroyEntity`). |
| `void DestroyEntity(Entity entity)` | Destroys an entity. Throws when it does not exist. An entity holding cleanup components (`ICleanupComponent`) is not freed: it keeps only those components plus `CleanupEntity` and is freed once its last cleanup component is removed (destroying it again is a no-op). |
| `void Dispose()` | Frees every native allocation of the world. Other copies of this handle become dangling. |
| `void IncrementVersion()` | Bumps `NativeWorld.GlobalVersion` (call once per frame/system); used by change filters. |
| `void Instantiate(Entity prefab, Entity* output, int count)` | Creates `count` copies of `prefab` (see `NativeWorld.Instantiate`), writing the handles of the root copies to `output` (may be null). The copies fill whole chunk ranges: one block copy per column per chunk. Main thread. |
| `void Instantiate(Entity prefab, Span<Entity> output)` | Creates one copy of `prefab` per element of `output` (main-thread convenience). |
| `void Instantiate(Entity prefab, int count)` | Creates `count` copies of `prefab` and discards the handles. |
| `void RemoveChunkComponent(Entity entity, ComponentType type)` | Removes the chunk component `type` (structural; no-op when absent). Main thread. |
| `void RemoveChunkComponent(NativeQuery query, ComponentType type)` | Untyped bulk remove of the chunk component `type`. Main thread. |
| `void RemoveChunkComponent<T>(Entity entity) where T : unmanaged` | Removes the chunk component `T` from the entity (structural). No-op when absent. Main thread. |
| `void RemoveChunkComponent<T>(NativeQuery query) where T : unmanaged` | Removes the chunk component `T` from every entity matching `query` (bulk). Main thread. |
| `void RemoveComponent(Entity entity, ComponentType type)` | Removes a component. No-op when absent. Removing the last cleanup component of a destroyed entity frees it. |
| `void RemoveComponent(NativeQuery query, ComponentType type)` | Removes `type` from every entity matching `query` (bulk; see `NativeWorld.AddComponent`). Main thread. |
| `void RemoveComponent<T>(Entity entity) where T : unmanaged` | Removes `T`. No-op when absent. |
| `void RemoveComponent<T>(NativeQuery query) where T : unmanaged` | Removes `T` from every entity matching `query` (bulk). |
| `void RemoveSharedComponent<T>(Entity entity) where T : unmanaged` | Removes the shared component `T` (structural). No-op when absent. Main thread. |
| `void RemoveSharedComponent<T>(NativeQuery query) where T : unmanaged` | Removes the shared component `T` from every entity matching `query` (bulk). Main thread. |
| `void SetChunkComponent(NativeQuery query, ComponentType type, void* value)` | Untyped `NativeWorld.SetChunkComponent`: copies `type`.ElementSize bytes. Main thread. |
| `void SetChunkComponent<T>(Entity entity, ComponentType type, in T value) where T : unmanaged` | Writes the entity's chunk value of `type` and bumps the chunk's change version for it. Job-callable (see `NativeWorld.GetChunkComponent` for the threading rule). With FRENT_NATIVE_CHECKS a dead entity or a missing type throws; without checks nothing is written then. |
| `void SetChunkComponent<T>(Entity entity, in T value) where T : unmanaged` | Writes the value of `T` in the entity's chunk (every entity in the chunk sees it) and bumps that chunk's change version for the type. Throws when the entity is dead or lacks it. Main thread. |
| `void SetChunkComponent<T>(NativeQuery query, in T value) where T : unmanaged` | Writes `value` to every chunk that holds an entity matching `query`, in the archetypes that have the chunk component `T` (others are skipped), and bumps those chunks' change version for it. A chunk whose rows all fail the query's enabled-state filter, or that its change filter rejects, is skipped; any other chunk is written whole (the value is shared by its rows, matched or not). Not structural. Main thread. |
| `void SetComponent<T>(Entity entity, in T value) where T : unmanaged` | Writes the component and bumps its chunk column's change version. Throws when absent. |
| `void SetComponentEnabled(Entity entity, ComponentType type, bool enabled)` | Enables or disables an enableable component (`IEnableableComponent`) of an entity. No structural change: the entity stays in its chunk and only its bit flips. Bumps the column's change version when the state changes. Throws when the entity is dead, lacks the component or the type is not enableable. Job-callable, so it does not complete scheduled jobs: on the main thread prefer `NativeWorld.SetComponentEnabled`, or call `NativeWorld.CompleteJobs` with `ComponentAccess.Write` first. |
| `void SetComponentEnabled<T>(Entity entity, bool enabled) where T : unmanaged` | Enables or disables the entity's `T` (see `NativeWorld.SetComponentEnabled`). Main thread: first completes the scheduled jobs of this world that read or write `T` (they may read its enable bits), and no other job. |
| `void SetSharedComponent<T>(Entity entity, T value) where T : unmanaged` | Changes the entity's value of the shared component `T`: the entity moves to the archetype of `value` (a same-layout move; nothing happens when the value is unchanged). Throws when the entity is dead or lacks `T`. Main thread. |
| `void SetSharedComponent<T>(NativeQuery query, T value) where T : unmanaged` | Sets the shared component `T` to `value` on every entity matching `query` that has it (archetypes without it are skipped). A value change keeps the chunk layout, so whole chunks are relabelled to the value's archetype: no row is copied (only the two partial tail chunks may merge). Rows filtered out by the query's enabled-state filter stay. Main thread. |
| `void SetSingleton<T>(in T value) where T : unmanaged` | Writes the only `T` in the world (bumps its change version). Throws when there are zero or several. |
| `void TrimFreeChunks()` | Releases the pooled empty chunks back to the allocator. |
| `void* GetChunkComponentPtr(Entity entity, ComponentType type)` | Pointer to the entity's chunk value of `type`, or null when the entity is dead or lacks it. Job-callable. |
| `void* GetComponentPtr(Entity entity, ComponentType type)` | Pointer to the entity's component, or null when the entity is dead or lacks it. Job-callable. |
| `static bool operator !=(NativeWorld a, NativeWorld b)` | True when the handles mean different worlds. |
| `static bool operator ==(NativeWorld a, NativeWorld b)` | True when both handles mean the same world. |

### struct PipelineSystemId

```csharp
public readonly struct PipelineSystemId : IEquatable<PipelineSystemId>
```

Handle to a system registered in a `SystemPipeline`.

| Member | Description |
|---|---|
| `readonly int Index` | Registration index in the pipeline. |

### struct PlaybackPoint

```csharp
public readonly struct PlaybackPoint : IEquatable<PlaybackPoint>
```

A playback point of one `SystemPipeline` (blittable; pass it into systems).

| Member | Description |
|---|---|
| `readonly int Index` | Index among the pipeline's playback points. |

### struct Prefab

```csharp
public struct Prefab
```

Tag that marks an entity as a prefab: a template that `NativeWorld.Instantiate` copies. Queries leave entities with this tag out unless they name `Prefab` in one of their type lists or are built with `QueryOptions.IncludePrefab`. Copies made by `Instantiate` do not get the tag.

### struct PresentationGroup

```csharp
public struct PresentationGroup : ISystemGroup
```

Root group that runs last (rendering, UI, output).

### struct QueryBuilder

```csharp
public struct QueryBuilder
```

Fluent builder for a `NativeQuery`: `world.Query().With<A>().Without<B>().Build()`.

| Member | Description |
|---|---|
| `QueryDesc Desc { get; }` | The description built so far. |
| `NativeQuery Build()` | Creates (or returns the cached) query in the world. |
| `QueryBuilder With(ComponentType type)` | Requires `type`. |
| `QueryBuilder With<T>() where T : unmanaged` | Requires `T`. |
| `QueryBuilder WithAny(ComponentType type)` | Requires at least one of the WithAny types. |
| `QueryBuilder WithAny<T>() where T : unmanaged` | Requires at least one of the WithAny types. |
| `QueryBuilder WithAnyChunkComponent<T>() where T : unmanaged` | Requires at least one of the WithAny types; this one is the chunk component `T`. |
| `QueryBuilder WithChangeFilter(ComponentType type)` | Only chunks whose `type` column changed after the handle's change version pass. |
| `QueryBuilder WithChangeFilter<T>() where T : unmanaged` | Only chunks whose `T` column changed after the handle's change version pass. |
| `QueryBuilder WithChunkComponent<T>() where T : unmanaged` | Requires the chunk component `T` (a `ChunkComponentType` type). |
| `QueryBuilder WithDisabled(ComponentType type)` | Requires `type` (enableable) to be present and disabled. |
| `QueryBuilder WithDisabled<T>() where T : unmanaged` | Requires `T` (enableable) to be present and disabled. |
| `QueryBuilder WithOptions(QueryOptions options)` | Sets query options, for example `QueryOptions.IgnoreEnabledState`. |
| `QueryBuilder WithPresent(ComponentType type)` | Requires `type` to be present, enabled or not. |
| `QueryBuilder WithPresent<T>() where T : unmanaged` | Requires `T` to be present, enabled or not. |
| `QueryBuilder WithSharedComponent<T>() where T : unmanaged` | Requires the shared component `T` (any value). |
| `QueryBuilder WithSharedComponentFilter<T>(T value) where T : unmanaged` | Requires the shared component `T` with exactly `value` (bytewise): the query matches only the archetypes holding that value, so chunks of other values are never visited. At most `QueryDesc.MaxSharedFilters` filters (one per type; a second filter on the same type replaces the first). The query follows the value, not an index: a value no entity has yet (or any more) matches nothing and starts matching once entities with it appear. Main thread; call `QueryBuilder.Build` before other structural changes of the world (the value is interned until the query exists). |
| `QueryBuilder Without(ComponentType type)` | Excludes `type`. |
| `QueryBuilder Without<T>() where T : unmanaged` | Excludes `T`. |
| `QueryBuilder WithoutChunkComponent<T>() where T : unmanaged` | Excludes the chunk component `T`. |
| `QueryBuilder WithoutSharedComponent<T>() where T : unmanaged` | Excludes the shared component `T`. |

### struct QueryBuilder&lt;T1, T2, T3, T4, T5, T6&gt;

```csharp
public struct QueryBuilder<T1, T2, T3, T4, T5, T6> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged where T6 : unmanaged
```

Fluent builder for a `NativeQuery`: `world.Query<T1,T2,T3,T4,T5,T6>().Without<Frozen>().Build()`.

| Member | Description |
|---|---|
| `QueryDesc Desc { get; }` | The description built so far. |
| `NativeQuery<T1, T2, T3, T4, T5, T6> Build()` | Creates (or returns the cached) query in the world. |
| `QueryBuilder<T1, T2, T3, T4, T5, T6> ReadOnly<T>() where T : unmanaged` | Declares that chunk runs and chunk jobs only read the type argument `T` (one of T1, T2, T3, T4, T5, T6): its columns are not marked changed and `ScheduleChunks` declares a read, so jobs that also read it run together. Writing through its span is then not tracked. `ForEach` still marks every column it passes by ref. |
| `QueryBuilder<T1, T2, T3, T4, T5, T6> With(ComponentType type)` | Also requires `type`. |
| `QueryBuilder<T1, T2, T3, T4, T5, T6> With<T>() where T : unmanaged` | Also requires `T` (a filter: it is not handed to jobs). |
| `QueryBuilder<T1, T2, T3, T4, T5, T6> WithAny(ComponentType type)` | Requires at least one of the WithAny types. |
| `QueryBuilder<T1, T2, T3, T4, T5, T6> WithAny<T>() where T : unmanaged` | Requires at least one of the WithAny types. |
| `QueryBuilder<T1, T2, T3, T4, T5, T6> WithChangeFilter(ComponentType type)` | Only chunks whose `type` column changed after the handle's change version pass. |
| `QueryBuilder<T1, T2, T3, T4, T5, T6> WithChangeFilter<T>() where T : unmanaged` | Only chunks whose `T` column changed after the handle's change version pass. |
| `QueryBuilder<T1, T2, T3, T4, T5, T6> WithDisabled(ComponentType type)` | Requires `type` (enableable) to be present and disabled. |
| `QueryBuilder<T1, T2, T3, T4, T5, T6> WithDisabled<T>() where T : unmanaged` | Requires `T` (enableable) to be present and disabled. |
| `QueryBuilder<T1, T2, T3, T4, T5, T6> WithOptions(QueryOptions options)` | Sets query options, for example `QueryOptions.IgnoreEnabledState`. |
| `QueryBuilder<T1, T2, T3, T4, T5, T6> WithPresent(ComponentType type)` | Requires `type` to be present, enabled or not. |
| `QueryBuilder<T1, T2, T3, T4, T5, T6> WithPresent<T>() where T : unmanaged` | Requires `T` to be present, enabled or not. |
| `QueryBuilder<T1, T2, T3, T4, T5, T6> WithSharedComponent<T>() where T : unmanaged` | Requires the shared component `T` (any value). |
| `QueryBuilder<T1, T2, T3, T4, T5, T6> WithSharedComponentFilter<T>(T value) where T : unmanaged` | Requires the shared component `T` with exactly `value` (see `QueryBuilder.WithSharedComponentFilter`). |
| `QueryBuilder<T1, T2, T3, T4, T5, T6> Without(ComponentType type)` | Excludes `type`. |
| `QueryBuilder<T1, T2, T3, T4, T5, T6> Without<T>() where T : unmanaged` | Excludes `T`. |
| `QueryBuilder<T1, T2, T3, T4, T5, T6> WithoutSharedComponent<T>() where T : unmanaged` | Excludes the shared component `T`. |

### struct QueryBuilder&lt;T1, T2, T3, T4, T5&gt;

```csharp
public struct QueryBuilder<T1, T2, T3, T4, T5> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged
```

Fluent builder for a `NativeQuery`: `world.Query<T1,T2,T3,T4,T5>().Without<Frozen>().Build()`.

| Member | Description |
|---|---|
| `QueryDesc Desc { get; }` | The description built so far. |
| `NativeQuery<T1, T2, T3, T4, T5> Build()` | Creates (or returns the cached) query in the world. |
| `QueryBuilder<T1, T2, T3, T4, T5> ReadOnly<T>() where T : unmanaged` | Declares that chunk runs and chunk jobs only read the type argument `T` (one of T1, T2, T3, T4, T5): its columns are not marked changed and `ScheduleChunks` declares a read, so jobs that also read it run together. Writing through its span is then not tracked. `ForEach` still marks every column it passes by ref. |
| `QueryBuilder<T1, T2, T3, T4, T5> With(ComponentType type)` | Also requires `type`. |
| `QueryBuilder<T1, T2, T3, T4, T5> With<T>() where T : unmanaged` | Also requires `T` (a filter: it is not handed to jobs). |
| `QueryBuilder<T1, T2, T3, T4, T5> WithAny(ComponentType type)` | Requires at least one of the WithAny types. |
| `QueryBuilder<T1, T2, T3, T4, T5> WithAny<T>() where T : unmanaged` | Requires at least one of the WithAny types. |
| `QueryBuilder<T1, T2, T3, T4, T5> WithChangeFilter(ComponentType type)` | Only chunks whose `type` column changed after the handle's change version pass. |
| `QueryBuilder<T1, T2, T3, T4, T5> WithChangeFilter<T>() where T : unmanaged` | Only chunks whose `T` column changed after the handle's change version pass. |
| `QueryBuilder<T1, T2, T3, T4, T5> WithDisabled(ComponentType type)` | Requires `type` (enableable) to be present and disabled. |
| `QueryBuilder<T1, T2, T3, T4, T5> WithDisabled<T>() where T : unmanaged` | Requires `T` (enableable) to be present and disabled. |
| `QueryBuilder<T1, T2, T3, T4, T5> WithOptions(QueryOptions options)` | Sets query options, for example `QueryOptions.IgnoreEnabledState`. |
| `QueryBuilder<T1, T2, T3, T4, T5> WithPresent(ComponentType type)` | Requires `type` to be present, enabled or not. |
| `QueryBuilder<T1, T2, T3, T4, T5> WithPresent<T>() where T : unmanaged` | Requires `T` to be present, enabled or not. |
| `QueryBuilder<T1, T2, T3, T4, T5> WithSharedComponent<T>() where T : unmanaged` | Requires the shared component `T` (any value). |
| `QueryBuilder<T1, T2, T3, T4, T5> WithSharedComponentFilter<T>(T value) where T : unmanaged` | Requires the shared component `T` with exactly `value` (see `QueryBuilder.WithSharedComponentFilter`). |
| `QueryBuilder<T1, T2, T3, T4, T5> Without(ComponentType type)` | Excludes `type`. |
| `QueryBuilder<T1, T2, T3, T4, T5> Without<T>() where T : unmanaged` | Excludes `T`. |
| `QueryBuilder<T1, T2, T3, T4, T5> WithoutSharedComponent<T>() where T : unmanaged` | Excludes the shared component `T`. |

### struct QueryBuilder&lt;T1, T2, T3, T4&gt;

```csharp
public struct QueryBuilder<T1, T2, T3, T4> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged
```

Fluent builder for a `NativeQuery`: `world.Query<T1,T2,T3,T4>().Without<Frozen>().Build()`.

| Member | Description |
|---|---|
| `QueryDesc Desc { get; }` | The description built so far. |
| `NativeQuery<T1, T2, T3, T4> Build()` | Creates (or returns the cached) query in the world. |
| `QueryBuilder<T1, T2, T3, T4> ReadOnly<T>() where T : unmanaged` | Declares that chunk runs and chunk jobs only read the type argument `T` (one of T1, T2, T3, T4): its columns are not marked changed and `ScheduleChunks` declares a read, so jobs that also read it run together. Writing through its span is then not tracked. `ForEach` still marks every column it passes by ref. |
| `QueryBuilder<T1, T2, T3, T4> With(ComponentType type)` | Also requires `type`. |
| `QueryBuilder<T1, T2, T3, T4> With<T>() where T : unmanaged` | Also requires `T` (a filter: it is not handed to jobs). |
| `QueryBuilder<T1, T2, T3, T4> WithAny(ComponentType type)` | Requires at least one of the WithAny types. |
| `QueryBuilder<T1, T2, T3, T4> WithAny<T>() where T : unmanaged` | Requires at least one of the WithAny types. |
| `QueryBuilder<T1, T2, T3, T4> WithChangeFilter(ComponentType type)` | Only chunks whose `type` column changed after the handle's change version pass. |
| `QueryBuilder<T1, T2, T3, T4> WithChangeFilter<T>() where T : unmanaged` | Only chunks whose `T` column changed after the handle's change version pass. |
| `QueryBuilder<T1, T2, T3, T4> WithDisabled(ComponentType type)` | Requires `type` (enableable) to be present and disabled. |
| `QueryBuilder<T1, T2, T3, T4> WithDisabled<T>() where T : unmanaged` | Requires `T` (enableable) to be present and disabled. |
| `QueryBuilder<T1, T2, T3, T4> WithOptions(QueryOptions options)` | Sets query options, for example `QueryOptions.IgnoreEnabledState`. |
| `QueryBuilder<T1, T2, T3, T4> WithPresent(ComponentType type)` | Requires `type` to be present, enabled or not. |
| `QueryBuilder<T1, T2, T3, T4> WithPresent<T>() where T : unmanaged` | Requires `T` to be present, enabled or not. |
| `QueryBuilder<T1, T2, T3, T4> WithSharedComponent<T>() where T : unmanaged` | Requires the shared component `T` (any value). |
| `QueryBuilder<T1, T2, T3, T4> WithSharedComponentFilter<T>(T value) where T : unmanaged` | Requires the shared component `T` with exactly `value` (see `QueryBuilder.WithSharedComponentFilter`). |
| `QueryBuilder<T1, T2, T3, T4> Without(ComponentType type)` | Excludes `type`. |
| `QueryBuilder<T1, T2, T3, T4> Without<T>() where T : unmanaged` | Excludes `T`. |
| `QueryBuilder<T1, T2, T3, T4> WithoutSharedComponent<T>() where T : unmanaged` | Excludes the shared component `T`. |

### struct QueryBuilder&lt;T1, T2, T3&gt;

```csharp
public struct QueryBuilder<T1, T2, T3> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged
```

Fluent builder for a `NativeQuery`: `world.Query<T1,T2,T3>().Without<Frozen>().Build()`.

| Member | Description |
|---|---|
| `QueryDesc Desc { get; }` | The description built so far. |
| `NativeQuery<T1, T2, T3> Build()` | Creates (or returns the cached) query in the world. |
| `QueryBuilder<T1, T2, T3> ReadOnly<T>() where T : unmanaged` | Declares that chunk runs and chunk jobs only read the type argument `T` (one of T1, T2, T3): its columns are not marked changed and `ScheduleChunks` declares a read, so jobs that also read it run together. Writing through its span is then not tracked. `ForEach` still marks every column it passes by ref. |
| `QueryBuilder<T1, T2, T3> With(ComponentType type)` | Also requires `type`. |
| `QueryBuilder<T1, T2, T3> With<T>() where T : unmanaged` | Also requires `T` (a filter: it is not handed to jobs). |
| `QueryBuilder<T1, T2, T3> WithAny(ComponentType type)` | Requires at least one of the WithAny types. |
| `QueryBuilder<T1, T2, T3> WithAny<T>() where T : unmanaged` | Requires at least one of the WithAny types. |
| `QueryBuilder<T1, T2, T3> WithChangeFilter(ComponentType type)` | Only chunks whose `type` column changed after the handle's change version pass. |
| `QueryBuilder<T1, T2, T3> WithChangeFilter<T>() where T : unmanaged` | Only chunks whose `T` column changed after the handle's change version pass. |
| `QueryBuilder<T1, T2, T3> WithDisabled(ComponentType type)` | Requires `type` (enableable) to be present and disabled. |
| `QueryBuilder<T1, T2, T3> WithDisabled<T>() where T : unmanaged` | Requires `T` (enableable) to be present and disabled. |
| `QueryBuilder<T1, T2, T3> WithOptions(QueryOptions options)` | Sets query options, for example `QueryOptions.IgnoreEnabledState`. |
| `QueryBuilder<T1, T2, T3> WithPresent(ComponentType type)` | Requires `type` to be present, enabled or not. |
| `QueryBuilder<T1, T2, T3> WithPresent<T>() where T : unmanaged` | Requires `T` to be present, enabled or not. |
| `QueryBuilder<T1, T2, T3> WithSharedComponent<T>() where T : unmanaged` | Requires the shared component `T` (any value). |
| `QueryBuilder<T1, T2, T3> WithSharedComponentFilter<T>(T value) where T : unmanaged` | Requires the shared component `T` with exactly `value` (see `QueryBuilder.WithSharedComponentFilter`). |
| `QueryBuilder<T1, T2, T3> Without(ComponentType type)` | Excludes `type`. |
| `QueryBuilder<T1, T2, T3> Without<T>() where T : unmanaged` | Excludes `T`. |
| `QueryBuilder<T1, T2, T3> WithoutSharedComponent<T>() where T : unmanaged` | Excludes the shared component `T`. |

### struct QueryBuilder&lt;T1, T2&gt;

```csharp
public struct QueryBuilder<T1, T2> where T1 : unmanaged where T2 : unmanaged
```

Fluent builder for a `NativeQuery`: `world.Query<T1,T2>().Without<Frozen>().Build()`.

| Member | Description |
|---|---|
| `QueryDesc Desc { get; }` | The description built so far. |
| `NativeQuery<T1, T2> Build()` | Creates (or returns the cached) query in the world. |
| `QueryBuilder<T1, T2> ReadOnly<T>() where T : unmanaged` | Declares that chunk runs and chunk jobs only read the type argument `T` (one of T1, T2): its columns are not marked changed and `ScheduleChunks` declares a read, so jobs that also read it run together. Writing through its span is then not tracked. `ForEach` still marks every column it passes by ref. |
| `QueryBuilder<T1, T2> With(ComponentType type)` | Also requires `type`. |
| `QueryBuilder<T1, T2> With<T>() where T : unmanaged` | Also requires `T` (a filter: it is not handed to jobs). |
| `QueryBuilder<T1, T2> WithAny(ComponentType type)` | Requires at least one of the WithAny types. |
| `QueryBuilder<T1, T2> WithAny<T>() where T : unmanaged` | Requires at least one of the WithAny types. |
| `QueryBuilder<T1, T2> WithChangeFilter(ComponentType type)` | Only chunks whose `type` column changed after the handle's change version pass. |
| `QueryBuilder<T1, T2> WithChangeFilter<T>() where T : unmanaged` | Only chunks whose `T` column changed after the handle's change version pass. |
| `QueryBuilder<T1, T2> WithDisabled(ComponentType type)` | Requires `type` (enableable) to be present and disabled. |
| `QueryBuilder<T1, T2> WithDisabled<T>() where T : unmanaged` | Requires `T` (enableable) to be present and disabled. |
| `QueryBuilder<T1, T2> WithOptions(QueryOptions options)` | Sets query options, for example `QueryOptions.IgnoreEnabledState`. |
| `QueryBuilder<T1, T2> WithPresent(ComponentType type)` | Requires `type` to be present, enabled or not. |
| `QueryBuilder<T1, T2> WithPresent<T>() where T : unmanaged` | Requires `T` to be present, enabled or not. |
| `QueryBuilder<T1, T2> WithSharedComponent<T>() where T : unmanaged` | Requires the shared component `T` (any value). |
| `QueryBuilder<T1, T2> WithSharedComponentFilter<T>(T value) where T : unmanaged` | Requires the shared component `T` with exactly `value` (see `QueryBuilder.WithSharedComponentFilter`). |
| `QueryBuilder<T1, T2> Without(ComponentType type)` | Excludes `type`. |
| `QueryBuilder<T1, T2> Without<T>() where T : unmanaged` | Excludes `T`. |
| `QueryBuilder<T1, T2> WithoutSharedComponent<T>() where T : unmanaged` | Excludes the shared component `T`. |

### struct QueryBuilder&lt;T1&gt;

```csharp
public struct QueryBuilder<T1> where T1 : unmanaged
```

Fluent builder for a `NativeQuery`: `world.Query<T1>().Without<Frozen>().Build()`.

| Member | Description |
|---|---|
| `QueryDesc Desc { get; }` | The description built so far. |
| `NativeQuery<T1> Build()` | Creates (or returns the cached) query in the world. |
| `QueryBuilder<T1> ReadOnly<T>() where T : unmanaged` | Declares that chunk runs and chunk jobs only read the type argument `T` (one of T1): its columns are not marked changed and `ScheduleChunks` declares a read, so jobs that also read it run together. Writing through its span is then not tracked. `ForEach` still marks every column it passes by ref. |
| `QueryBuilder<T1> With(ComponentType type)` | Also requires `type`. |
| `QueryBuilder<T1> With<T>() where T : unmanaged` | Also requires `T` (a filter: it is not handed to jobs). |
| `QueryBuilder<T1> WithAny(ComponentType type)` | Requires at least one of the WithAny types. |
| `QueryBuilder<T1> WithAny<T>() where T : unmanaged` | Requires at least one of the WithAny types. |
| `QueryBuilder<T1> WithChangeFilter(ComponentType type)` | Only chunks whose `type` column changed after the handle's change version pass. |
| `QueryBuilder<T1> WithChangeFilter<T>() where T : unmanaged` | Only chunks whose `T` column changed after the handle's change version pass. |
| `QueryBuilder<T1> WithDisabled(ComponentType type)` | Requires `type` (enableable) to be present and disabled. |
| `QueryBuilder<T1> WithDisabled<T>() where T : unmanaged` | Requires `T` (enableable) to be present and disabled. |
| `QueryBuilder<T1> WithOptions(QueryOptions options)` | Sets query options, for example `QueryOptions.IgnoreEnabledState`. |
| `QueryBuilder<T1> WithPresent(ComponentType type)` | Requires `type` to be present, enabled or not. |
| `QueryBuilder<T1> WithPresent<T>() where T : unmanaged` | Requires `T` to be present, enabled or not. |
| `QueryBuilder<T1> WithSharedComponent<T>() where T : unmanaged` | Requires the shared component `T` (any value). |
| `QueryBuilder<T1> WithSharedComponentFilter<T>(T value) where T : unmanaged` | Requires the shared component `T` with exactly `value` (see `QueryBuilder.WithSharedComponentFilter`). |
| `QueryBuilder<T1> Without(ComponentType type)` | Excludes `type`. |
| `QueryBuilder<T1> Without<T>() where T : unmanaged` | Excludes `T`. |
| `QueryBuilder<T1> WithoutSharedComponent<T>() where T : unmanaged` | Excludes the shared component `T`. |

### struct QueryDesc

```csharp
public struct QueryDesc
```

Blittable description of a query: up to `QueryDesc.MaxTypes` component types in each of the All, None, Any, Disabled and Present lists. An entity matches when it has every All type, no None type, and (if Any is non-empty) at least one Any type; every Disabled and Present type must be present too. For an enableable type (`IEnableableComponent`) "has" means "has it enabled": All and Any types must be enabled, a None type matches when absent or disabled, a Disabled type must be present and disabled, a Present type may be either. `QueryOptions.IgnoreEnabledState` turns the enabled state off for the whole query. ChangeFilter types filter whole chunks: a chunk passes when the column of at least one of them was changed after the version the `NativeQuery` handle carries (`NativeQuery.WithChangeVersion`). A ChangeFilter type does not have to be in another list; a chunk whose archetype lacks every ChangeFilter type never passes.

| Member | Description |
|---|---|
| `const int MaxSharedFilters = 8` | Number of shared component value filters a query can hold (one per shared type). |
| `const int MaxTypes = 16` | Capacity of each type list. |
| `QueryOptions Options { get; set; }` | Query options (enabled-state handling). |
| `byte OrderFilter { get; }` | True when chunks must also pass the order-version filter. |
| `int AbsentCount { get; }` | Number of structurally absent types. |
| `int AllCount { get; }` | Number of required types. |
| `int AnyCount { get; }` | Number of "at least one of" types. |
| `int ChangeFilterCount { get; }` | Number of change-filter types. |
| `int DisabledCount { get; }` | Number of types that must be present and disabled. |
| `int NoneCount { get; }` | Number of excluded types. |
| `int PresentCount { get; }` | Number of types that must be present, enabled or not. |
| `int SharedFilterCount { get; }` | Number of shared component value filters (0..`QueryDesc.MaxSharedFilters`). |
| `QueryDesc WithAbsent(ComponentType type)` | Returns a copy with a structurally absent type added. |
| `QueryDesc WithAll(ComponentType type)` | Returns a copy with a required type added. |
| `QueryDesc WithAny(ComponentType type)` | Returns a copy with an "any" type added. |
| `QueryDesc WithChangeFilter(ComponentType type)` | Returns a copy with a change-filter type added. |
| `QueryDesc WithDisabled(ComponentType type)` | Returns a copy with a "present and disabled" type added. |
| `QueryDesc WithNone(ComponentType type)` | Returns a copy with an excluded type added. |
| `QueryDesc WithOptions(QueryOptions options)` | Returns a copy with options set. |
| `QueryDesc WithOrderVersionFilter()` | Returns a copy with the order-version filter enabled. |
| `QueryDesc WithPresent(ComponentType type)` | Returns a copy with a "present, any state" type added. |
| `QueryDesc WithSharedComponentFilter(ComponentType type, int valueIndex)` | Returns a copy with a shared component value filter added (see `QueryDesc.AddSharedComponentFilter`). |
| `int GetAbsent(int i)` | Type index of the i-th structurally absent type. |
| `int GetAll(int i)` | Type index of the i-th required type. |
| `int GetAny(int i)` | Type index of the i-th "any" type. |
| `int GetChangeFilter(int i)` | Type index of the i-th change-filter type. |
| `int GetDisabled(int i)` | Type index of the i-th "present and disabled" type. |
| `int GetNone(int i)` | Type index of the i-th excluded type. |
| `int GetPresent(int i)` | Type index of the i-th "present, any state" type. |
| `int GetSharedFilterType(int i)` | Type index of the i-th shared component value filter. |
| `int GetSharedFilterValue(int i)` | World-specific value index (see `NativeWorld.GetSharedValueIndex`) of the i-th shared value filter. In the description of a filtered query it is the index the value has now, or -1 while no entity holds the value. |
| `void AddAbsent(ComponentType type)` | Adds a structurally absent component type (excludes archetypes even if enableable). |
| `void AddAll(ComponentType type)` | Adds a required component type. |
| `void AddAny(ComponentType type)` | Adds an "at least one of" component type. |
| `void AddChangeFilter(ComponentType type)` | Adds a change-filter type: only chunks whose column of it changed after the handle's change version pass. |
| `void AddDisabled(ComponentType type)` | Adds a type that must be present and disabled (an enableable type). |
| `void AddNone(ComponentType type)` | Adds an excluded component type. |
| `void AddPresent(ComponentType type)` | Adds a type that must be present, whether enabled or not. |
| `void AddSharedComponentFilter(ComponentType type, int valueIndex)` | Adds (or replaces, for a type already filtered) a filter: only archetypes whose shared component `type` has the value with index `valueIndex` in the world the query is created in match, so the chunks of every other value are never visited. Value indices are per world and name a value only while it is in use (held by an entity, or pinned with `InternSharedValue`): get one from `NativeWorld.GetSharedValueIndex` / `InternSharedValue`, or use `QueryBuilder.WithSharedComponentFilter`. Creating the query resolves the index to its value (an index not in use throws); from then on the query filters by the value, whatever index it has later. |
| `void ClearSharedComponentFilters()` | Removes every shared component value filter. |
| `void SetOrderVersionFilter()` | Enables order-version chunk filtering against the query handle's change version. |

### struct QueryEntities

```csharp
public readonly struct QueryEntities
```

The matching entities of a query (see `NativeQuery.Entities`).

| Member | Description |
|---|---|
| `QueryEntityEnumerator GetEnumerator()` | Starts the enumeration. |
| `int CopyTo(Span<Entity> destination)` | Same as `NativeQuery.CopyEntitiesTo`. |

### struct QueryEntityEnumerator

```csharp
public ref struct QueryEntityEnumerator
```

Enumerator of `QueryEntities`.

| Member | Description |
|---|---|
| `Entity Current { get; }` | The current entity. |
| `bool MoveNext()` | Moves to the next matching entity. |

### enum QueryOptions

```csharp
public enum QueryOptions
```

Options of a `QueryDesc`.

- `Default = 0`: Default: enableable components count only while enabled.
- `IgnoreEnabledState = 1`: Ignore the enabled state of enableable components: With and WithAny types match when present, Without types exclude when present (enabled or not), WithDisabled behaves like WithPresent.
- `IncludePrefab = 2`: Match entities that carry the `Prefab` tag too. Without it a query leaves prefabs out, unless one of its type lists names `Prefab`.

### struct ScheduleOptions

```csharp
public struct ScheduleOptions
```

How a parallel call splits its work. `default` means: up to `System.Environment.ProcessorCount` threads, at least `ScheduleOptions.DefaultMinItemsPerThread` entities (or items) per thread, about `ScheduleOptions.DefaultBatchesPerThread` batches per thread. Blittable; a plain value.

| Member | Description |
|---|---|
| `const int DefaultBatchesPerThread = 8` | Default number of batches per thread (more batches balance better, fewer cost less). |
| `const int DefaultMinItemsPerThread = 16384` | Default minimum number of entities (items) a thread must get before another thread joins. |
| `int BatchesPerThread` | Batches handed out per thread. 0 = `ScheduleOptions.DefaultBatchesPerThread`. |
| `int MaxThreads` | Upper bound on threads, the calling thread included. 0 = `System.Environment.ProcessorCount`. |
| `int MinItemsPerThread` | Minimum entities (items) per thread before a sleeping helper thread is woken. Work below twice this runs on the calling thread only, so small queries do not pay for waking threads, unless helpers are still awake from a parallel call just before (or a stream of small calls keeps them awake): those join from 1/`ScheduleOptions.AwakeDivisor` of this. 0 = `ScheduleOptions.DefaultMinItemsPerThread`; 1 = always split. |
| `static ScheduleOptions Threads(int maxThreads)` | Options with a thread limit and default thresholds. |
| `static ScheduleOptions Threads(int maxThreads, int minItemsPerThread)` | Options with a thread limit and a minimum amount of work per thread. |

### static class SharedComponentType&lt;T&gt;

```csharp
public static class SharedComponentType<T> where T : unmanaged
```

Static cache of `T` registered as a shared component (the same registration as `ComponentType` when `T` implements `ISharedComponentData`; otherwise a separate type index, so the struct can also be used as a regular component). Main thread only.

| Member | Description |
|---|---|
| `static ComponentType Value { get; }` | The registered shared component type for `T`. |

### struct SimulationGroup

```csharp
public struct SimulationGroup : ISystemGroup
```

Root group for game logic. Systems without `UpdateInGroupAttribute` go here.

### struct SystemContext

```csharp
public struct SystemContext
```

What a running system gets: the world, its own command buffer and the handle of its dependencies.

| Member | Description |
|---|---|
| `DependencyHandle Dependency` | The systems this one depends on. Complete when `ISystem.Update` starts. |
| `EntityCommandBuffer CommandBuffer` | This system's command buffer. Record directly from the system's own thread, or through `EntityCommandBuffer.AsParallelWriter` from its jobs. Played back after the run, in system order. |
| `NativeWorld World` | The world the scheduler runs on. |
| `ScheduleOptions Options` | Options the system should pass to its own parallel calls (the scheduler's thread limit). |
| `SystemId System` | This system. |
| `uint LastSystemVersion` | The world's `NativeWorld.GlobalVersion` when this system last finished (0 before its first run). Pass it to `NativeQuery.WithChangeVersion` to see only chunks written since then, by other systems, the main thread or command buffer playback; the system's own writes of its previous run are not reported again. The scheduler advances the version after every system, so later writes always carry a newer version than this. |
| `EntityCommandBuffer GetCommandBuffer(PlaybackPoint point)` | This system's buffer for a playback point of a `SystemPipeline`: the commands play back when the pipeline reaches the point (the next time it does, so a point sorted before this system plays them in the next update). Each system has its own buffer per point, so systems running at the same time never share one; the point plays the buffers in system order. Pointer code only after the first call per point (which allocates the buffer). |
| `void AddJobHandleForProducer(JobHandle job)` | Registers a job that writes into this system's command buffers (its own or a playback point's). The scheduler completes it before it plays those buffers back. Combine several jobs, or call this once per job. |

### struct SystemDesc

```csharp
public struct SystemDesc
```

Blittable description of what a system touches: the component types it reads and writes, whether it must run alone (structural changes, or anything else outside the declared sets), and systems it must run after. Two systems conflict when either is exclusive, or one writes a type the other reads or writes; the scheduler orders conflicting systems by registration order and lets the others run at the same time.

| Member | Description |
|---|---|
| `const int MaxAfter = 8` | Capacity of the explicit run-after list. |
| `const int MaxTypes = 32` | Capacity of the read list and of the write list. |
| `bool IsExclusive { get; }` | True when the system conflicts with every other system. |
| `int AfterCount { get; }` | Number of explicit predecessors. |
| `int ReadCount { get; }` | Number of read-only types. |
| `int WriteCount { get; }` | Number of written types. |
| `SystemDesc After(SystemId system)` | Makes the system run after `system` (which must be registered earlier). |
| `SystemDesc Exclusive()` | Makes the system run alone: every other system finishes before it starts or starts after it ends. |
| `SystemDesc Read(ComponentType type)` | Declares a read-only type (no-op when already written). Returns the updated copy for chaining. |
| `SystemDesc Read<T>() where T : unmanaged` | Declares a read-only type (main thread: reads `ComponentType`). |
| `SystemDesc ReadQuery(in QueryDesc query)` | Adds the query's All, Any, WithDisabled, WithPresent and change-filter types as reads, plus its None types that are enableable (the query reads their enable bits). Types already written stay written. Main thread. |
| `SystemDesc Write(ComponentType type)` | Declares a written type (moves it out of the read list). Returns the updated copy for chaining. |
| `SystemDesc Write<T>() where T : unmanaged` | Declares a written type (main thread: reads `ComponentType`). |
| `SystemId GetAfter(int i)` | The i-th explicit predecessor. |
| `bool ConflictsWith(in SystemDesc other)` | True when the two systems may not run at the same time. Pointer and integer code only. |
| `int GetRead(int i)` | Type index of the i-th read-only type (ascending). |
| `int GetWrite(int i)` | Type index of the i-th written type (ascending). |
| `static SystemDesc FromQuery(in QueryDesc query)` | A description that reads every type the query requires or filters on (All and Any lists). Upgrade the types the system changes with `SystemDesc.Write`. None types only filter archetypes, which only structural changes affect, and structural changes need `SystemDesc.Exclusive` anyway. |

### struct SystemId

```csharp
public readonly struct SystemId : IEquatable<SystemId>
```

Identifies a system inside one `SystemScheduler` (its registration index).

| Member | Description |
|---|---|
| `readonly int Index` | Registration index (0-based). |

### class SystemPipeline

```csharp
public sealed class SystemPipeline : IDisposable
```

Runs systems in a tree of groups, ordered by `UpdateInGroupAttribute` (with OrderFirst / OrderLast), `UpdateBeforeAttribute` and `UpdateAfterAttribute`, with command buffer playback points between them. The order is sorted once (on the first update after a change) and cached as a flat plan of stages: a segment: the consecutive systems of one group with no subgroup or playback point between them. A segment runs on a `SystemScheduler`, so its systems run in parallel where their `SystemDesc`s allow it; conflicting systems keep the sorted order, and the ordering attributes between two systems of the segment become graph edges. Each system's own `SystemContext.CommandBuffer` plays back when its segment ends, so the next group (and the next subgroup) sees the structural changes;a playback point: plays every system's buffer for that point (see `SystemContext.GetCommandBuffer`), in the order the systems recorded them: systems after the point (recorded in the previous update) first, then the systems before it. Orders between systems of different groups apply to their ancestors under the closest common group. Unknown order targets and orders that contradict OrderFirst / OrderLast are ignored and listed in `SystemPipeline.Warnings`; cycles throw. Before a system starts, async jobs (see `JobHandle`) that touch what it declares are completed; jobs registered with `SystemContext.AddJobHandleForProducer` complete before their buffers play back. .NET-side orchestration (managed class, boxes the systems); every per-system and per-point state that systems and jobs see is native. `SystemPipeline.Update` does not allocate after the first update.

| Member | Description |
|---|---|
| `SystemPipeline()` | Creates a pipeline that uses the default allocator. |
| `SystemPipeline(NativeAllocator allocator)` | Creates a pipeline whose native data uses `allocator`. |
| `IReadOnlyList<string> Warnings { get; }` | Orders that were ignored at the last build (unknown targets, contradictions with OrderFirst/OrderLast). |
| `int StageCount { get; }` | Number of stages of the cached plan (segments plus playback points). |
| `int SystemCount { get; }` | Number of registered systems. |
| `PipelineSystemId Add<T>(T system, in SystemDesc desc) where T : struct, ISystem` | Registers a system. Its group and order come from the attributes on `T`; without `UpdateInGroupAttribute` it goes into `SimulationGroup`. One instance per system type. |
| `PipelineSystemId Add<T>(T system, in SystemDesc desc, Type group) where T : struct, ISystem` | Registers a system in `group`, overriding its `UpdateInGroupAttribute` group. |
| `PlaybackPoint GetPlaybackPoint<TPoint>() where TPoint : struct, ICommandBufferPoint` | The playback point for `TPoint`, registering it (and its group) on first use. Pass the value to systems, which record with `SystemContext.GetCommandBuffer`. |
| `SystemScheduler GetScheduler(PipelineSystemId id)` | The segment scheduler a system runs on (its level and dependencies inside the segment). |
| `ref T Get<T>(PipelineSystemId id) where T : struct, ISystem` | The system's struct, by reference (to read or change its state between updates). |
| `string[] GetExecutionOrder()` | Names of the systems and playback points in the order they run (diagnostics; allocates). |
| `string[] GetGroupOrder<TGroup>() where TGroup : struct, ISystemGroup` | The sorted children (systems, groups, points) of `TGroup` (diagnostics; allocates). |
| `void AddGroup<TGroup>() where TGroup : struct, ISystemGroup` | Registers a group type (groups named by attributes are registered on their own). |
| `void Build()` | Sorts every group and builds the stage plan now (done on the first update otherwise). |
| `void Dispose()` | Frees the plan, every system's playback point buffers and the segment schedulers. |
| `void Update(NativeWorld world, in ScheduleOptions options = null)` | Runs every stage once: segments in parallel inside, playback points in between. |
| `void Update<TGroup>(NativeWorld world, in ScheduleOptions options = null) where TGroup : struct, ISystemGroup` | Runs only the stages of `TGroup` (and its subgroups), e.g. a root group per frame phase. |

### class SystemScheduler

```csharp
public sealed class SystemScheduler : IDisposable, IThreadPoolWorkItem
```

Runs a set of `ISystem` struct functors over one world. Each system declares what it touches in a `SystemDesc`; conflicting systems run in registration order, the others run at the same time on the .NET thread pool (plus the calling thread in `SystemScheduler.Run`). A system starts as soon as every system it depends on has finished; there is no barrier between levels. Each system has its own `EntityCommandBuffer`; the buffers are played back after the run in registration order, so the result equals running the systems one after another in registration order. The dependency graph (`SystemScheduler.GetDependencies`, `SystemScheduler.GetLevel`) is native data built with pointer code, so a Unity system group can read it to chain JobHandles. This class itself is .NET-side orchestration: it holds the systems in managed boxes and uses a lock; nothing it calls from a job is managed. Rules for systems: create queries before the run (creating one changes the world); make structural changes through `SystemContext.CommandBuffer`, or directly only in a system declared `SystemDesc.Exclusive`; do not call `NativeWorld.IncrementVersion` from a non-exclusive system. Query caches are refreshed before the run and after each exclusive system, so systems running at the same time only read shared queries. Change versions: the scheduler bumps `NativeWorld.GlobalVersion` each time a system finishes and hands every system its `SystemContext.LastSystemVersion`, so `query.WithChangeVersion(ctx.LastSystemVersion)` sees exactly the chunks written since the system last ran. Declare change-filtered types as reads (`SystemDesc.ReadQuery` does), so their writers run strictly before or after the system.

| Member | Description |
|---|---|
| `SystemScheduler()` | Creates a scheduler that uses the default allocator. |
| `SystemScheduler(NativeAllocator allocator)` | Creates a scheduler whose native data (graph, command buffers) uses `allocator`. |
| `int Count { get; }` | Number of registered systems. |
| `int LevelCount { get; }` | Number of levels: level 0 holds the systems with no dependency; systems on one level never conflict. |
| `DependencyHandle GetHandle(SystemId id)` | A handle that completes when `id` has finished in the current (or latest) run. Valid until the scheduler changes (Add) or is disposed. |
| `DependencyHandle GetHandleForAll()` | A handle that completes when every system has finished in the current (or latest) run. |
| `DependencyHandle Schedule(NativeWorld world, in ScheduleOptions options = null)` | Starts a run on the thread pool and returns at once; the systems with no dependency start first. Call `SystemScheduler.Complete` before touching the world, then the command buffers are played back. |
| `SystemDesc GetDesc(SystemId id)` | The description a system was registered with. |
| `SystemId Add<T>(T system, in SystemDesc desc) where T : struct, ISystem` | Registers a system. Systems registered later run after the earlier ones they conflict with. |
| `SystemId[] GetDependencies(SystemId id)` | The direct dependencies of a system (transitively reduced), in registration order. |
| `SystemId[] GetSystemsOnLevel(int level)` | The systems on `level`, in registration order. |
| `int GetLevel(SystemId id)` | The level of a system (longest dependency chain before it). |
| `ref T Get<T>(SystemId id) where T : struct, ISystem` | The system's struct, by reference (to read or change its state between runs). |
| `void Build()` | Builds the dependency graph now (it is built on demand otherwise). |
| `void Complete()` | Waits for the run started by `SystemScheduler.Schedule`, rethrows the first system exception (in an `System.AggregateException`), and plays back every system's command buffer in registration order. |
| `void Dispose()` | Frees the graph, the descriptions and every system's command buffer. |
| `void Run(NativeWorld world, in ScheduleOptions options = null)` | Runs every system once (the calling thread helps), waits, and plays back the command buffers. |

### class UpdateAfterAttribute

```csharp
public sealed class UpdateAfterAttribute : Attribute
```

Runs this system, group or point after `UpdateAfterAttribute.Target`. When the two are in different groups, the order applies to their ancestors under the closest common group.

| Member | Description |
|---|---|
| `UpdateAfterAttribute(Type target)` | Creates the attribute. |
| `Type Target { get; }` | The system, group or point type to run after. |

### class UpdateBeforeAttribute

```csharp
public sealed class UpdateBeforeAttribute : Attribute
```

Runs this system, group or point before `UpdateBeforeAttribute.Target`. When the two are in different groups, the order applies to their ancestors under the closest common group.

| Member | Description |
|---|---|
| `UpdateBeforeAttribute(Type target)` | Creates the attribute. |
| `Type Target { get; }` | The system, group or point type to run before. |

### class UpdateInGroupAttribute

```csharp
public sealed class UpdateInGroupAttribute : Attribute
```

Puts a system, group or playback point in a group, optionally first or last among its siblings.

| Member | Description |
|---|---|
| `UpdateInGroupAttribute(Type groupType)` | Creates the attribute. |
| `Type GroupType { get; }` | The parent group (a type implementing `ISystemGroup`). |
| `bool OrderFirst { get; set; }` | Runs before every sibling that is not also `UpdateInGroupAttribute.OrderFirst`. |
| `bool OrderLast { get; set; }` | Runs after every sibling that is not also `UpdateInGroupAttribute.OrderLast`. |

### class WithAllAttribute

```csharp
public sealed class WithAllAttribute : Attribute
```

Extra types the job's query requires (enabled, for enableable types), on top of the Execute parameters.

| Member | Description |
|---|---|
| `WithAllAttribute(params Type[] types)` | Requires every type in `types`. |
| `Type[] Types { get; }` | The component types. |

### class WithAnyAttribute

```csharp
public sealed class WithAnyAttribute : Attribute
```

The job's query requires at least one of these types (enabled, for enableable types).

| Member | Description |
|---|---|
| `WithAnyAttribute(params Type[] types)` | Requires at least one type in `types`. |
| `Type[] Types { get; }` | The component types. |

### class WithDisabledAttribute

```csharp
public sealed class WithDisabledAttribute : Attribute
```

Enableable types that must be present and disabled. An Execute parameter of such a type reads or writes the disabled component.

| Member | Description |
|---|---|
| `WithDisabledAttribute(params Type[] types)` | Requires every type in `types` to be present and disabled. |
| `Type[] Types { get; }` | The component types. |

### class WithNoneAttribute

```csharp
public sealed class WithNoneAttribute : Attribute
```

Types that exclude an entity from the job's query (absent, or present and disabled for enableable types).

| Member | Description |
|---|---|
| `WithNoneAttribute(params Type[] types)` | Excludes every type in `types`. |
| `Type[] Types { get; }` | The component types. |

### class WithOptionsAttribute

```csharp
public sealed class WithOptionsAttribute : Attribute
```

Options of the job's query, for example `QueryOptions.IgnoreEnabledState`.

| Member | Description |
|---|---|
| `WithOptionsAttribute(QueryOptions options)` | Sets the query options. |
| `QueryOptions Options { get; }` | The query options. |

### class WithPresentAttribute

```csharp
public sealed class WithPresentAttribute : Attribute
```

Types that must be present, enabled or not. An Execute parameter of such a type is passed whatever its enabled state.

| Member | Description |
|---|---|
| `WithPresentAttribute(params Type[] types)` | Requires every type in `types` to be present. |
| `Type[] Types { get; }` | The component types. |

### enum WorldReadError

```csharp
public enum WorldReadError
```

Why `WorldSerializer.TryRead` rejected its input.

- `None = 0`: No error.
- `InvalidHeader = 1`: The data does not start with the world magic number or its header is malformed.
- `UnsupportedVersion = 2`: The data was written by a format version this build cannot read.
- `ByteOrderMismatch = 3`: The data was written on a machine with the other byte order.
- `Truncated = 4`: The data ends before the length its header announces.
- `ChecksumMismatch = 5`: The stored checksum does not match the data.
- `CorruptData = 6`: A count, length, offset, entity id or blob reference is out of range or inconsistent.
- `MissingType = 7`: A component type of the data does not exist in this process (see `WorldReadFailure.TypeName`).
- `TypeChanged = 8`: A component type exists but its size, kind or field layout differs (see `WorldReadFailure.TypeName`).
- `InvalidBlob = 9`: A blob asset is malformed (lengths or content hash).

### struct WorldReadFailure

```csharp
public struct WorldReadFailure
```

Details of a rejected load: the error, the stable name of the component type involved (if any) and a message.

| Member | Description |
|---|---|
| `WorldReadError Error` | The error. |
| `string TypeName` | Stable name of the missing or changed component type (null for other errors). |
| `string Message { get; }` | The constant message for `WorldReadFailure.Error`. |

### class WorldReadOptions

```csharp
public sealed class WorldReadOptions
```

Options of `WorldSerializer` reads.

| Member | Description |
|---|---|
| `WorldReadOptions()` |  |
| `Func<string, Type> TypeResolver { get; set; }` | Maps a stored stable type name (namespace-qualified, generic arguments in brackets) to a managed type, before the default lookup (types registered so far, then the loaded assemblies). Use it for renamed or moved types; the layout must still match. |
| `LoadedBlobAssets Blobs { get; set; }` | An existing blob set to load into: blobs whose contents it already holds are shared, new ones are added to it. When not created, the read makes a new set with the world's allocator (`WorldReadResult.Blobs`). |
| `bool CollectEntities { get; set; }` | Return the loaded entities, in the stored order, in `WorldReadResult.Entities`. |
| `bool VerifyChecksum { get; set; }` | Verify the checksum when the data has one (default true). |
| `WorldReadOptions AddToEachEntity<T>(in T value) where T : unmanaged` | Adds `value` as component `T` to every loaded entity (it overwrites the stored value when the entity already has `T`). A "scene section" marker: a per-section tag lets `DestroyEntities(query)` unload exactly the entities of one load. Not for buffer types. |

### struct WorldReadResult

```csharp
public struct WorldReadResult
```

What a `WorldSerializer` read loaded.

| Member | Description |
|---|---|
| `Entity[] Entities` | The created entities in stored order when `WorldReadOptions.CollectEntities` is set, else null. |
| `LoadedBlobAssets Blobs` | The set that owns the blobs the loaded components point to (the options' set, or a new one). Not created when the data holds no blob and none was passed in. The caller disposes it after the entities that use it are gone. |
| `int ArchetypeCount` | Number of stored archetypes (groups of entities with the same component types). |
| `int BlobCount` | Number of stored blob assets; `WorldReadResult.NewBlobCount` of them were not already in the blob set. |
| `int EntityCount` | Number of entities created. |
| `int NewBlobCount` | Number of blobs added to `WorldReadResult.Blobs` by this read. |

### class WorldSerializationException

```csharp
public sealed class WorldSerializationException : IOException
```

Thrown by `WorldSerializer` reads. The message is constant per `WorldSerializationException.Error`; `WorldSerializationException.TypeName` names the type involved.

| Member | Description |
|---|---|
| `WorldSerializationException(WorldReadError error, string typeName)` | Creates the exception. |
| `WorldReadError Error { get; }` | The error. |
| `string TypeName { get; }` | Stable name of the missing or changed component type (null for other errors). |

### static class WorldSerializer

```csharp
public static class WorldSerializer
```

Saves and loads the entities of a `NativeWorld` as a versioned binary stream, like a subscene or a save game. Main thread only (it uses reflection for type identities); it adds no managed state to the world. The stream holds a type table (stable name, size, kind and a layout hash computed from field names, offsets and types, so the reading process may have registered its types in another order), the blob assets referenced by components (each distinct blob once), and per archetype the entity ids followed by every column as one block (raw copies of the chunk rows), dynamic buffers (lengths, then the elements) and enabled bits. Loading creates fresh entities, in an empty or a live world, and rewrites every `Entity` field of the loaded components and buffer elements (found by reflection, plus `EntityReferences` offsets): a reference to a stored entity becomes the new entity, any other non-null reference becomes `Entity.Null`. `Prefab` and `LinkedEntityGroup` are ordinary types here, so prefabs and groups survive a round trip. Loads validate everything before they touch the world: a rejected stream changes nothing.

| Member | Description |
|---|---|
| `const int FormatVersion = 2` | Format version written by this build. |
| `const uint Magic = 1146572358` | First four bytes of a serialized world ("FNWD"). |
| `static WorldReadResult Read(NativeWorld world, Stream stream, WorldReadOptions options = null)` | Loads one serialized world from the stream's current position (reads exactly its length). |
| `static WorldReadResult Read(NativeWorld world, byte* data, long length, WorldReadOptions options = null)` | Loads a serialized world from `length` bytes at `data`. |
| `static WorldReadResult Read(NativeWorld world, byte[] data, WorldReadOptions options = null)` | Loads a serialized world from a managed array. |
| `static WorldReadResult Read(NativeWorld world, ref NativeByteReader reader, WorldReadOptions options = null)` | Loads one serialized world from the reader's position into `world` (empty or live) and advances the reader past it. Throws `WorldSerializationException` (constant message, the type in `WorldSerializationException.TypeName`) when the data is rejected; the world is then unchanged. |
| `static bool TryRead(NativeWorld world, Stream stream, out WorldReadResult result, out WorldReadFailure failure, WorldReadOptions options = null)` | Like `WorldSerializer.Read` but reports errors instead of throwing. |
| `static bool TryRead(NativeWorld world, byte[] data, out WorldReadResult result, out WorldReadFailure failure, WorldReadOptions options = null)` | Like `WorldSerializer.TryRead` over a managed array. |
| `static bool TryRead(NativeWorld world, ref NativeByteReader reader, out WorldReadResult result, out WorldReadFailure failure, WorldReadOptions options = null)` | Like `WorldSerializer.Read` but returns false and reports the error and the missing or changed type instead of throwing. On failure the world and the reader are unchanged. |
| `static byte[] WriteToArray(NativeWorld world, NativeQuery query, WorldWriteOptions options = null)` | The entities matching `query` as a managed array. |
| `static byte[] WriteToArray(NativeWorld world, WorldWriteOptions options = null)` | Every entity of the world as a managed array. |
| `static string MessageOf(WorldReadError error)` | The constant message of an error. |
| `static void Write(NativeWorld world, NativeByteWriter writer, WorldWriteOptions options = null)` | Appends every entity of `world` (prefabs included) to `writer`. |
| `static void Write(NativeWorld world, NativeQuery query, NativeByteWriter writer, WorldWriteOptions options = null)` | Appends the entities that match `query` (its enabled-state filter included; prefabs only when the query includes them). References to entities that are not saved load as `Entity.Null`. |
| `static void Write(NativeWorld world, NativeQuery query, Stream stream, WorldWriteOptions options = null)` | Writes the entities matching `query` to `stream`. |
| `static void Write(NativeWorld world, Stream stream, WorldWriteOptions options = null)` | Writes every entity of the world to `stream`. |

### class WorldWriteOptions

```csharp
public sealed class WorldWriteOptions
```

Options of `WorldSerializer` writes.

| Member | Description |
|---|---|
| `WorldWriteOptions()` |  |
| `bool Checksum { get; set; }` | Store a 64-bit checksum of the data in the header (default true). Reads verify it unless told not to. |

## Namespace Frent.Native.Mathematics

### struct float3

```csharp
public struct float3 : IEquatable<float3>
```

A 3-component float vector (12 bytes; same layout as `Unity.Mathematics.float3`).

| Member | Description |
|---|---|
| `float3(float v)` | Creates a vector with all components set to `v`. |
| `float3(float x, float y, float z)` | Creates a vector. |
| `float x` | X component. |
| `float y` | Y component. |
| `float z` | Z component. |
| `static float3 zero { get; }` | (0, 0, 0). |
| `static float3 operator *(float s, float3 a)` | Scales a vector. |
| `static float3 operator *(float3 a, float s)` | Scales a vector. |
| `static float3 operator *(float3 a, float3 b)` | Component-wise product. |
| `static float3 operator +(float3 a, float3 b)` | Component-wise sum. |
| `static float3 operator -(float3 a)` | Negation. |
| `static float3 operator -(float3 a, float3 b)` | Component-wise difference. |
| `static float3 operator /(float3 a, float s)` | Divides every component by a scalar. |
| `static float3 operator /(float3 a, float3 b)` | Component-wise quotient. |

### struct float3x3

```csharp
public struct float3x3 : IEquatable<float3x3>
```

A column-major 3x3 float matrix (36 bytes; same layout as `Unity.Mathematics.float3x3`).

| Member | Description |
|---|---|
| `float3x3(float3 c0, float3 c1, float3 c2)` | Creates a matrix from its columns. |
| `float3x3(quaternion q)` | The rotation matrix of a unit quaternion. |
| `float3 c0` | Column 0. |
| `float3 c1` | Column 1. |
| `float3 c2` | Column 2. |
| `static float3x3 identity { get; }` | The identity matrix. |

### struct float4

```csharp
public struct float4 : IEquatable<float4>
```

A 4-component float vector (16 bytes; same layout as `Unity.Mathematics.float4`).

| Member | Description |
|---|---|
| `float4(float x, float y, float z, float w)` | Creates a vector. |
| `float4(float3 xyz, float w)` | Creates a vector from a float3 and a w component. |
| `float w` | W component. |
| `float x` | X component. |
| `float y` | Y component. |
| `float z` | Z component. |
| `float3 xyz { get; set; }` | The x, y and z components. |
| `static float4 operator *(float s, float4 a)` | Scales a vector. |
| `static float4 operator *(float4 a, float s)` | Scales a vector. |
| `static float4 operator *(float4 a, float4 b)` | Component-wise product. |
| `static float4 operator +(float4 a, float4 b)` | Component-wise sum. |
| `static float4 operator -(float4 a)` | Negation. |
| `static float4 operator -(float4 a, float4 b)` | Component-wise difference. |

### struct float4x4

```csharp
public struct float4x4 : IEquatable<float4x4>
```

A column-major 4x4 float matrix (64 bytes; same layout as `Unity.Mathematics.float4x4`). Points are column vectors: `math.mul(m, new float4(p, 1))`; the translation is in `float4x4.c3`. `math.mul(a, b)` applies b first. Unlike Unity there is no `*` operator on matrices (Unity's is component-wise); use `math.mul`.

| Member | Description |
|---|---|
| `float4x4(float m00, float m01, float m02, float m03, float m10, float m11, float m12, float m13, float m20, float m21, float m22, float m23, float m30, float m31, float m32, float m33)` | Creates a matrix from 16 values given row by row (mXY = row X, column Y), as Unity's constructor. |
| `float4x4(float3x3 rotation, float3 translation)` | An affine transform with a 3x3 rotation/scale part and a translation. |
| `float4x4(float4 c0, float4 c1, float4 c2, float4 c3)` | Creates a matrix from its columns. |
| `float4x4(quaternion rotation, float3 translation)` | A rigid transform: rotation then translation. |
| `float4 c0` | Column 0. |
| `float4 c1` | Column 1. |
| `float4 c2` | Column 2. |
| `float4 c3` | Column 3 (translation in xyz for an affine transform). |
| `static float4x4 identity { get; }` | The identity matrix. |
| `static float4x4 Scale(float s)` | A uniform scale matrix. |
| `static float4x4 Scale(float3 s)` | A (possibly non-uniform) scale matrix. |
| `static float4x4 TRS(float3 translation, quaternion rotation, float scale)` | Translation * rotation * uniform scale. |
| `static float4x4 TRS(float3 translation, quaternion rotation, float3 scale)` | Translation * rotation * scale: scales, then rotates, then translates (non-uniform scale allowed). |
| `static float4x4 Translate(float3 t)` | A translation matrix. |

### static class math

```csharp
public static class math
```

Static math functions over the types above, named as in `Unity.Mathematics.math`. Pure float arithmetic (System.Math for square roots and trigonometry), Burst-compatible.

| Member | Description |
|---|---|
| `static float cmax(float3 v)` | Largest component. |
| `static float distance(float3 a, float3 b)` | Distance between two points. |
| `static float dot(float3 a, float3 b)` | Dot product. |
| `static float dot(float4 a, float4 b)` | Dot product. |
| `static float dot(quaternion a, quaternion b)` | Dot product of two quaternions (as 4-vectors). |
| `static float length(float3 v)` | Length. |
| `static float lengthsq(float3 v)` | Squared length. |
| `static float sqrt(float x)` | Square root. |
| `static float3 abs(float3 v)` | Component-wise absolute value. |
| `static float3 cross(float3 a, float3 b)` | Cross product. |
| `static float3 lerp(float3 a, float3 b, float t)` | Linear interpolation. |
| `static float3 max(float3 a, float3 b)` | Component-wise maximum. |
| `static float3 min(float3 a, float3 b)` | Component-wise minimum. |
| `static float3 mul(float3x3 m, float3 v)` | Matrix times column vector. |
| `static float3 mul(quaternion q, float3 v)` | Rotates a vector by a unit quaternion (same as `math.rotate`). |
| `static float3 normalize(float3 v)` | Unit vector (undefined for a zero vector). |
| `static float3 normalizesafe(float3 v, float3 fallback = default)` | Unit vector, or `fallback` when the vector is (near) zero. |
| `static float3 rotate(float4x4 m, float3 d)` | Transforms a direction by the upper 3x3 part of a matrix (w = 0). |
| `static float3 rotate(quaternion q, float3 v)` | Rotates a vector by a unit quaternion. |
| `static float3 transform(float4x4 m, float3 p)` | Transforms a point by an affine matrix (w = 1; the bottom row is ignored). |
| `static float3x3 mul(float3x3 a, float3x3 b)` | Matrix product. |
| `static float3x3 transpose(float3x3 m)` | Transpose. |
| `static float4 mul(float4x4 m, float4 v)` | Matrix times column vector. |
| `static float4 normalize(float4 v)` | Unit 4-vector (undefined for a zero vector). |
| `static float4x4 fastinverse(float4x4 m)` | Inverse of a rigid transform (orthonormal rotation plus translation), as Unity's `fastinverse`. |
| `static float4x4 inverse(float4x4 m)` | General 4x4 inverse (cofactors). The result is undefined for a singular matrix. |
| `static float4x4 inverseuniformscale(float4x4 m)` | Inverse of an affine matrix whose 3x3 part is a rotation times a uniform scale (what `float4x4.TRS` builds): the transposed 3x3 part divided by the squared scale, and the matching translation. Exact for such matrices and much cheaper than `math.inverse`; wrong for non-uniform scale, shear or projection. |
| `static float4x4 mul(float4x4 a, float4x4 b)` | Matrix product: the transform that applies `b`, then `a`. |
| `static float4x4 mulaffine(in float4x4 a, in float4x4 b)` | Product of two affine matrices (bottom rows assumed (0, 0, 0, 1)): 36 multiplies instead of 64. The result's bottom row is (0, 0, 0, 1). |
| `static float4x4 transpose(float4x4 m)` | Transpose. |
| `static quaternion conjugate(quaternion q)` | Conjugate of a quaternion (the inverse of a unit quaternion). |
| `static quaternion inverse(quaternion q)` | Inverse of a quaternion (any length). |
| `static quaternion mul(quaternion a, quaternion b)` | Quaternion product: the rotation that applies `b`, then `a`. |
| `static quaternion normalize(quaternion q)` | Unit quaternion. |
| `static quaternion normalizesafe(quaternion q)` | Unit quaternion, or identity when the quaternion is (near) zero. |

### struct quaternion

```csharp
public struct quaternion : IEquatable<quaternion>
```

A rotation quaternion (16 bytes; same layout as `Unity.Mathematics.quaternion`: one float4 `quaternion.value` holding x, y, z, w with w the scalar part). Rotations compose as in Unity: `math.mul(a, b)` applies b, then a.

| Member | Description |
|---|---|
| `quaternion(float x, float y, float z, float w)` | Creates a quaternion from its components (not normalized). |
| `quaternion(float3x3 m)` | The rotation of an orthonormal 3x3 matrix (columns are the rotated x, y and z axes). |
| `quaternion(float4 value)` | Creates a quaternion from a float4 (not normalized). |
| `float4 value` | The components (x, y, z vector part; w scalar part). |
| `static quaternion identity { get; }` | The identity rotation (0, 0, 0, 1). |
| `static quaternion AxisAngle(float3 axis, float angle)` | A rotation of `angle` radians around the unit vector `axis`. |
| `static quaternion EulerXYZ(float3 xyz)` | Euler angles in radians applied in x, y, z order (rotate around x first, z last), as Unity's `EulerXYZ`. |
| `static quaternion EulerZXY(float3 xyz)` | Euler angles in radians applied in z, x, y order (Unity's default `Euler` order, as for GameObjects). |
| `static quaternion RotateX(float angle)` | A rotation of `angle` radians around the x axis. |
| `static quaternion RotateY(float angle)` | A rotation of `angle` radians around the y axis. |
| `static quaternion RotateZ(float angle)` | A rotation of `angle` radians around the z axis. |

## Namespace Frent.Native.Transforms

### struct Child

```csharp
public struct Child : IBufferElementData, ICleanupComponent
```

One child of the entity. The `ParentSystem` owns this buffer: it adds the buffer to an entity when the first child names it as `Parent`, keeps the children in the order they were attached, and removes the buffer when the last child leaves. Read it; do not write it. It is a cleanup buffer (`ICleanupComponent`): a destroyed parent keeps it until the ParentSystem has orphaned its children, which then frees the parent.

| Member | Description |
|---|---|
| `Entity Value` | The child entity. |

### struct ChildLocalToWorldJob

```csharp
public struct ChildLocalToWorldJob : IChunkJob
```

Pass 3 of `LocalToWorldSystem`: for each root that has children (`LocalTransform` is not required on the root; its `LocalToWorld` is read), walks the hierarchy depth-first through the `Child` buffers and writes `LocalToWorld(child) = LocalToWorld(parent) * local(child)`. A child is recomputed when its parent was recomputed or its own chunk's LocalTransform, PostTransformMatrix or Parent column changed (a `Static` child only for the latter); its subtree is entered only when it was recomputed or pass 1 marked it, so unchanged subtrees are skipped. Every root's tree is independent, so chunks of roots run in parallel. When the pass was begun with wide splitting, a parent (root or not) with at least the split threshold of children is not walked here but handed to the wide pass, which splits its children over the threads. Run it over `LocalToWorldPass.RootsWithChildrenQuery`. Burst-compatible: an explicit stack (32 frames inline, then a block from the world's allocator), pointers only, one atomic increment per handed-over parent.

| Member | Description |
|---|---|
| `void Execute(in ChunkView chunk, int chunkIndexInQuery)` |  |

### struct LocalToWorld

```csharp
public struct LocalToWorld
```

The entity's world matrix, written by the `LocalToWorldSystem`: `LocalToWorld(parent) * LocalTransform.ToMatrix() * PostTransformMatrix` (missing parts count as identity). An entity without `LocalTransform` and without `Parent` keeps whatever its owner writes here (call `ChunkView.MarkChanged` or use `NativeWorld.SetComponent` so its children see the change).

| Member | Description |
|---|---|
| `float4x4 Value` | The world matrix. |
| `float3 Forward { get; }` | The local z axis in world space (scaled). |
| `float3 Position { get; }` | World position (translation column). |
| `float3 Right { get; }` | The local x axis in world space (scaled). |
| `float3 Up { get; }` | The local y axis in world space (scaled). |
| `quaternion Rotation { get; }` | World rotation (from the normalized axes; meaningful when the matrix has no shear). |

### struct LocalToWorldPass

```csharp
public struct LocalToWorldPass
```

One update of `LocalToWorldSystem` split into its three chunk jobs, for callers that schedule the jobs themselves (for example as Unity `IJobParallelFor` over `NativeQuery.GetChunk`, after `NativeQuery.UpdateChunkCache`). Run the passes in order, each to completion: `LocalToWorldPass.MarkJob` over `LocalToWorldPass.ChildrenQuery` (skip when `LocalToWorldPass.RunMark` is false), `LocalToWorldPass.RootJob` over `LocalToWorldPass.RootsQuery`, `LocalToWorldPass.ChildJob` over `LocalToWorldPass.RootsWithChildrenQuery`; when the pass was begun with wide splitting, then, while `LocalToWorldSystem.NextWideBatch` returns true, `LocalToWorldPass.WideJob` over [0, count); then call `LocalToWorldSystem.EndUpdate`. No structural change may happen in between.

| Member | Description |
|---|---|
| `ChildLocalToWorldJob ChildJob` | Pass 3. |
| `MarkTransformHierarchyJob MarkJob` | Pass 1. |
| `NativeQuery ChildrenQuery` | Entities with `Parent`. |
| `NativeQuery RootsQuery` | Entities with LocalTransform and LocalToWorld and no Parent. |
| `NativeQuery RootsWithChildrenQuery` | Entities with a Child buffer and LocalToWorld and no Parent. |
| `RootLocalToWorldJob RootJob` | Pass 2. |
| `WideChildLocalToWorldJob WideJob` | Pass 3, wide rounds (only with wide splitting; set up by `LocalToWorldSystem.NextWideBatch`). |
| `bool Full` | True when this update recomputes every LocalToWorld (first update, or after `LocalToWorldSystem.RequestFullUpdate`). |
| `bool RunMark` | False on a full update (everything is recomputed, so pass 1 has nothing to do). |

### struct LocalToWorldSystem

```csharp
public struct LocalToWorldSystem : ISystem, IDisposable
```

Computes `LocalToWorld` for every entity with LocalToWorld: roots from their LocalTransform (and PostTransformMatrix), children from their parent's LocalToWorld through the `Child` buffers that `ParentSystem` maintains (run that system first). Only chunks whose LocalTransform, PostTransformMatrix or Parent column changed since the previous update are recomputed, plus everything below them; unchanged subtrees are skipped. Change detection uses chunk change versions, so call `NativeWorld.IncrementVersion` once per frame and mark columns you write through raw pointers with `ChunkView.MarkChanged`. The struct is a handle to native state shared by its copies (the scheduler keeps a copy); create it with `LocalToWorldSystem.Create` and call `LocalToWorldSystem.Dispose` once on any copy. As a scheduler system it reads LocalTransform, PostTransformMatrix, Parent and Child and writes LocalToWorld (`LocalToWorldSystem.Describe`).

| Member | Description |
|---|---|
| `const int DefaultWideSplitThreshold = 256` | The default of `LocalToWorldSystem.WideSplitThreshold`. |
| `bool IsCreated { get; }` | True until `LocalToWorldSystem.Dispose`. |
| `int WideSplitThreshold { get; set; }` | `LocalToWorldSystem.Run` hands a parent with at least this many children to the wide pass, which splits its children over the threads (a hierarchy whose fan-out is under one root or one node is otherwise walked by one thread). 0 turns splitting off; it is also off when the options allow one thread. Default `LocalToWorldSystem.DefaultWideSplitThreshold`. |
| `LocalToWorldPass BeginUpdate(NativeWorld world)` | Main thread: prepares one update (sizes the dirty table, captures versions) and returns its jobs and queries. Schedule them as `LocalToWorldPass` describes, then call `LocalToWorldSystem.EndUpdate`. No wide splitting. |
| `LocalToWorldPass BeginUpdate(NativeWorld world, bool splitWide)` | Main thread: like `LocalToWorldSystem.BeginUpdate`; with `splitWide` the walk hands parents with at least `LocalToWorldSystem.WideSplitThreshold` children to the wide pass, and the caller must run the wide rounds (`LocalToWorldSystem.NextWideBatch`) after `LocalToWorldPass.ChildJob`. |
| `bool NextWideBatch(ref LocalToWorldPass pass, out int count)` | Main thread, wide splitting only: prepares the next wide round from the parents the previous round (first the `LocalToWorldPass.ChildJob`) handed over. Returns false when there is none; otherwise `count` is the number of their children, and `LocalToWorldPass.WideJob` must be run over [0, count) to completion (for example with `NativeJobs.ParallelFor`) before the next call. |
| `static LocalToWorldSystem Create(NativeWorld world)` | Creates the system for `world` (creates its queries; main thread). |
| `static SystemDesc Describe()` | The scheduler description: reads LocalTransform, PostTransformMatrix, Parent and Child, writes LocalToWorld. Main thread. |
| `void Dispose()` | Frees the native state (call once, on any copy; the queries belong to the world). |
| `void EndUpdate(in LocalToWorldPass pass)` | Main thread: finishes an update started with `LocalToWorldSystem.BeginUpdate` (clears the dirty marks, records the version). |
| `void RequestFullUpdate()` | Makes the next update recompute every LocalToWorld. |
| `void Run(NativeWorld world)` | Runs one update with default `ScheduleOptions` (all cores, small work inline). |
| `void Run(NativeWorld world, in ScheduleOptions options)` | Runs one update: the three passes with `NativeQuery.ScheduleParallel` (blocking). `ScheduleOptions.Threads` with 1 runs everything on the calling thread. |
| `void Update(ref SystemContext context)` |  |

### struct LocalTransform

```csharp
public struct LocalTransform
```

Position, rotation and uniform scale of an entity relative to its `Parent` (or to the world when it has none). 32 bytes: Position (12), Scale (4), Rotation (16). The local matrix is `TRS(Position, Rotation, Scale)`, optionally followed by a `PostTransformMatrix`. Unity's LocalTransform has the same three fields; convert field by field.

| Member | Description |
|---|---|
| `float Scale` | Uniform scale. |
| `float3 Position` | Translation. |
| `quaternion Rotation` | Rotation (unit quaternion). |
| `static LocalTransform Identity { get; }` | No translation, no rotation, scale 1. |
| `LocalTransform ApplyScale(float scale)` | A copy whose scale is multiplied by `scale`. |
| `LocalTransform Inverse()` | The inverse transform (exact: uniform scale composes without shear). |
| `LocalTransform Rotate(quaternion rotation)` | A copy rotated by `rotation` (applied after the current rotation, in the parent space). |
| `LocalTransform TransformTransform(in LocalTransform child)` | Composes this transform with a child transform: the child's transform in this transform's parent space (`this.ToMatrix() * child.ToMatrix()`). |
| `LocalTransform Translate(float3 translation)` | A copy moved by `translation` (in the parent space). |
| `LocalTransform WithPosition(float3 position)` | A copy with another position. |
| `LocalTransform WithRotation(quaternion rotation)` | A copy with another rotation. |
| `LocalTransform WithScale(float scale)` | A copy with another scale. |
| `float3 Forward()` | The local z axis in the parent space (unit length). |
| `float3 InverseTransformDirection(float3 direction)` | Rotates a direction from the parent space to this space (no scale). |
| `float3 InverseTransformPoint(float3 point)` | Transforms a point from the parent space to this space. |
| `float3 Right()` | The local x axis in the parent space (unit length). |
| `float3 TransformDirection(float3 direction)` | Rotates a direction from this space to the parent space (no scale). |
| `float3 TransformPoint(float3 point)` | Transforms a point from this space to the parent space. |
| `float3 Up()` | The local y axis in the parent space (unit length). |
| `float4x4 ToInverseMatrix()` | The inverse of `LocalTransform.ToMatrix`. |
| `float4x4 ToMatrix()` | The local matrix `TRS(Position, Rotation, Scale)`. |
| `quaternion TransformRotation(quaternion rotation)` | Rotates a rotation from this space to the parent space. |
| `static LocalTransform FromMatrix(in float4x4 m)` | Decomposes an affine matrix whose 3x3 part is a rotation times a uniform scale. For a matrix with non-uniform scale or shear the result is an approximation (scale = length of the first column). |
| `static LocalTransform FromPosition(float x, float y, float z)` | A transform with only a translation. |
| `static LocalTransform FromPosition(float3 position)` | A transform with only a translation. |
| `static LocalTransform FromPositionRotation(float3 position, quaternion rotation)` | A transform with a translation and a rotation. |
| `static LocalTransform FromPositionRotationScale(float3 position, quaternion rotation, float scale)` | A transform with a translation, a rotation and a uniform scale. |
| `static LocalTransform FromRotation(quaternion rotation)` | A transform with only a rotation. |
| `static LocalTransform FromScale(float scale)` | A transform with only a uniform scale. |

### struct MarkTransformHierarchyJob

```csharp
public struct MarkTransformHierarchyJob : IChunkJob
```

Pass 1 of `LocalToWorldSystem`: for every chunk of children (entities with `Parent`) whose LocalTransform, PostTransformMatrix or Parent column changed, marks each row's ancestors in a per-entity dirty table, climbing until it reaches a root or an ancestor that is already marked. The walk (pass 3) uses the marks to skip subtrees in which nothing changed. Run it over `LocalToWorldPass.ChildrenQuery`. Burst-compatible: pointers and integers only; concurrent marking is a benign race (every writer stores 1).

| Member | Description |
|---|---|
| `void Execute(in ChunkView chunk, int chunkIndexInQuery)` |  |

### struct Parent

```csharp
public struct Parent
```

Makes the entity a child of `Parent.Value`. Add, set or remove it freely; the `ParentSystem` keeps the parents' `Child` buffers in step on its next update. The parent needs a `LocalToWorld` for the child's world matrix to be computed.

| Member | Description |
|---|---|
| `Entity Value` | The parent entity. |

### struct ParentSystem

```csharp
public struct ParentSystem : ISystem, IDisposable
```

Keeps the `Child` buffers in step with the `Parent` components. On each update it finds entities whose Parent was added, changed or removed, children whose parent was destroyed, and destroyed children, and then makes the structural changes itself on the calling thread: it adds or removes the internal `PreviousParent`, adds a Child buffer to an entity when its first child arrives, removes the buffer when the last child leaves, and appends or removes entries. It must run before `LocalToWorldSystem`. Rules: A child whose parent is destroyed, is `Entity.Null` or is the child itself loses its Parent (and PreviousParent) and becomes a root. Its LocalTransform is left as it was, so it is now read as a world transform, unless `ParentSystem.KeepWorldTransformOfOrphans` is set: then LocalTransform is set from the child's last LocalToWorld (uniform-scale decomposition, keeping its PostTransformMatrix). Its own children stay attached.A destroyed child is removed from its parent's buffer; a parent that has no child left loses the buffer.Children are kept in the order in which this system attached them (query order within one update).Cycles (A under B under A) are not detected; entities in a cycle are not updated by LocalToWorldSystem. PreviousParent and Child are cleanup components (`ICleanupComponent`): a destroyed child keeps its PreviousParent and a destroyed parent keeps its Child buffer until this system has run, so destroys are found directly from the pending entities (`CleanupEntity`), with no scan of the hierarchy. This system removes both from pending entities, which frees them (unless they hold other cleanup components). Until it runs, a destroyed child or parent still exists (`NativeWorld.Exists` is true, with `CleanupEntity`). Steady frames with no hierarchy change cost a few chunk version checks. As a scheduler system it is `SystemDesc.Exclusive` (`ParentSystem.Describe`). The struct is a handle to native state shared by its copies; create it with `ParentSystem.Create`, call `ParentSystem.Dispose` once.

| Member | Description |
|---|---|
| `bool IsCreated { get; }` | True until `ParentSystem.Dispose`. |
| `bool KeepWorldTransformOfOrphans { get; set; }` | When true, a child that loses its parent because the parent was destroyed (or Parent points at a dead entity) gets its LocalTransform set from its last LocalToWorld, so it stays where it was. Default false (the LocalTransform is kept and read as a world transform from then on). |
| `static ParentSystem Create(NativeWorld world)` | Creates the system for `world` (creates its queries; main thread). |
| `static SystemDesc Describe()` | The scheduler description: exclusive (the system makes structural changes). Main thread. |
| `void Dispose()` | Frees the native state (call once, on any copy; the queries belong to the world). |
| `void RequestFullUpdate()` | Makes the next update check every child and every Child buffer. |
| `void Run(NativeWorld world)` | Runs one update on the calling thread (main thread: it makes structural changes). |
| `void Update(ref SystemContext context)` |  |

### struct PostTransformMatrix

```csharp
public struct PostTransformMatrix
```

An extra matrix applied after `LocalTransform`: the entity's local matrix is `LocalTransform.ToMatrix() * PostTransformMatrix.Value`. Use it for non-uniform scale (or shear). It is part of the entity's `LocalToWorld` and therefore also affects its children.

| Member | Description |
|---|---|
| `float4x4 Value` | The matrix. |
| `static PostTransformMatrix Scale(float3 scale)` | A non-uniform scale. |

### struct PreviousParent

```csharp
public struct PreviousParent : ICleanupComponent
```

Bookkeeping of the `ParentSystem`: the parent whose `Child` buffer lists this entity. The system adds, updates and removes it; do not add, write or remove it yourself. It also records the entity it was written for, so a copy made by instantiating an entity (which copies every component) is recognized as not yet registered with its parent. It is a cleanup component (`ICleanupComponent`): a destroyed child keeps it until the ParentSystem has removed the child from its parent's buffer, which then frees the child.

| Member | Description |
|---|---|
| `Entity Value` | The parent the entity is registered with. |

### struct RootLocalToWorldJob

```csharp
public struct RootLocalToWorldJob : IChunkJob
```

Pass 2 of `LocalToWorldSystem`: computes `LocalToWorld` of roots (entities with LocalTransform and LocalToWorld and no Parent) in chunks whose LocalTransform or PostTransformMatrix changed, and marks the LocalToWorld column changed. Run it over `LocalToWorldPass.RootsQuery`. Burst-compatible.

| Member | Description |
|---|---|
| `void Execute(in ChunkView chunk, int chunkIndexInQuery)` |  |

### struct Static

```csharp
public struct Static
```

Opt-in tag for entities that do not move. The `LocalToWorldSystem` computes the LocalToWorld of a static entity when it first sees it and afterwards only when the entity's own chunk changes (its LocalTransform, PostTransformMatrix, Parent or Static column, for example after an edit, a reparent or a move to another chunk): a moving ancestor does not move it, and the walk skips its subtree unless something below changed. Its own children follow it as usual. Put it on level geometry and other fixed parts of a hierarchy, ideally on whole subtrees. A static root behaves like any root (recomputed when its own LocalTransform or PostTransformMatrix changes). Remove the tag (or edit the entity) to have it follow its parent again.

### static class TransformHelpers

```csharp
public static class TransformHelpers
```

Helpers for moving entities in the transform hierarchy. The pure functions (`ComputeLocalTransform`) are job-callable; the `NativeWorld` overloads run on the main thread.

| Member | Description |
|---|---|
| `static LocalTransform ComputeLocalTransform(in float4x4 worldMatrix, in float4x4 parentWorld)` | The `LocalTransform` that puts an entity with world matrix `worldMatrix` under a parent with world matrix `parentWorld`: `FromMatrix(inverse(parentWorld) * worldMatrix)`. Exact when both matrices are rotation, uniform scale and translation; otherwise the nearest uniform-scale transform (see `LocalTransform.FromMatrix`). Job-callable. |
| `static LocalTransform ComputeLocalTransform(in float4x4 worldMatrix, in float4x4 parentWorld, in float4x4 postTransform)` | `TransformHelpers.ComputeLocalTransform` for an entity that also has a `PostTransformMatrix` (kept as it is): `FromMatrix(inverse(parentWorld) * worldMatrix * inverse(postTransform))`. |
| `static float4x4 ComputeWorldMatrix(NativeWorld world, Entity entity)` | The world matrix of `entity` computed now from the components, walking up the `Parent` chain: `world(parent) * TRS(LocalTransform) * PostTransformMatrix`; a root without LocalTransform contributes its `LocalToWorld`. Unlike reading LocalToWorld, the result includes edits made since the transform systems last ran. Throws for a dead entity, a dead parent or a cycle. |
| `static void SetParentKeepWorld(NativeWorld world, Entity child, Entity newParent)` | Main thread: makes `child` a child of `newParent` (or a root, for `Entity.Null`) without moving it in the world: its `LocalTransform` is set from its current world matrix and the new parent's (both computed now with `TransformHelpers.ComputeWorldMatrix`, so edits made since the transform systems ran count), and its `Parent` is added, set or removed. Its PostTransformMatrix is kept. The `ParentSystem` updates the Child buffers on its next run. A child without LocalTransform only gets its Parent changed. Throws when `newParent` is the child, one of its descendants, dead or pending cleanup. |

### struct TransformSystemIds

```csharp
public readonly struct TransformSystemIds
```

The two transform systems registered in a `SystemScheduler` by `TransformSystems.Add`.

| Member | Description |
|---|---|
| `readonly SystemId LocalToWorld` | The `LocalToWorldSystem` (runs after it). |
| `readonly SystemId Parent` | The `ParentSystem` (exclusive). |

### static class TransformSystems

```csharp
public static class TransformSystems
```

Registration helpers for the transform systems (main thread). Register them after the systems that write `LocalTransform`, `Parent` or `PostTransformMatrix` and before those that read `LocalToWorld`: the scheduler orders conflicting systems by registration order, and the parent system is exclusive.

| Member | Description |
|---|---|
| `static TransformSystemIds Add(SystemScheduler scheduler, NativeWorld world)` | Creates a `ParentSystem` and a `LocalToWorldSystem` for `world` and adds them to `scheduler`, the second declared to run after the first. Dispose them with `TransformSystems.Dispose` when the scheduler is done with them. |
| `static void Dispose(SystemScheduler scheduler, in TransformSystemIds ids)` | Frees the native state of the two systems added by `TransformSystems.Add`. |
| `static void Run(NativeWorld world, ParentSystem parents, LocalToWorldSystem localToWorld, in ScheduleOptions options = null)` | Runs both systems once on the calling thread pool without a scheduler: the parent sync, then the LocalToWorld passes (parallel per `options`). |

### struct WideChildLocalToWorldJob

```csharp
public struct WideChildLocalToWorldJob : IParallelForJob
```

The wide pass of `LocalToWorldSystem`: walks the children of the parents that the walk (`ChildLocalToWorldJob`) handed over, as one flat index range split over the threads (an `IParallelForJob`, run with `NativeJobs.ParallelFor`). It may hand over parents again, for the next round. See `LocalToWorldSystem.NextWideBatch`. Burst-compatible.

| Member | Description |
|---|---|
| `void Execute(int start, int end, int threadIndex)` |  |

### struct WideTransformNode

```csharp
public struct WideTransformNode
```

A parent whose children the walk handed to the wide pass (`WideChildLocalToWorldJob`) because its Child buffer is long: the children, the parent's world matrix and whether it was recomputed. 32 bytes.

<!-- pager -->

---

Previous: [Moving from Frent to Frent.Native](migration.md) · [All pages](index.md)
