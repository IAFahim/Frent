using System;
using System.Runtime.CompilerServices;

namespace Frent.Native
{
    /// <summary>
    /// Handle over a fully unmanaged ECS world (a <c>WorldData*</c> in native memory). Copying the handle copies the pointer;
    /// <see cref="Dispose"/> frees all native memory of the world. Structural changes (create, destroy, add, remove) are
    /// main-thread only. <see cref="Exists"/> and the <see cref="ComponentType"/>-based accessors are job-callable;
    /// the generic accessors read <see cref="ComponentType{T}"/> (a managed static) and are therefore main-thread / .NET only.
    /// </summary>
    public unsafe partial struct NativeWorld : IDisposable, IEquatable<NativeWorld>
    {
        internal WorldData* _data;

        internal NativeWorld(WorldData* data) => _data = data;

        /// <summary>Creates a world with the default allocator.</summary>
        public static NativeWorld Create(int initialEntityCapacity = 1024)
            => new NativeWorld(WorldOps.CreateWorld(NativeAllocator.Default, initialEntityCapacity));

        /// <summary>Creates a world whose native memory comes from <paramref name="allocator"/>.</summary>
        public static NativeWorld Create(int initialEntityCapacity, NativeAllocator allocator)
            => new NativeWorld(WorldOps.CreateWorld(allocator, initialEntityCapacity));

        /// <summary>True until <see cref="Dispose"/> is called on this handle.</summary>
        public readonly bool IsCreated => _data != null;

        /// <summary>True when both handles mean the same world.</summary>
        public readonly bool Equals(NativeWorld other) => _data == other._data;
        /// <inheritdoc/>
        public override readonly bool Equals(object? obj) => obj is NativeWorld other && Equals(other);
        /// <inheritdoc/>
        public override readonly int GetHashCode() => ((IntPtr)_data).GetHashCode();
        /// <summary>True when both handles mean the same world.</summary>
        public static bool operator ==(NativeWorld a, NativeWorld b) => a._data == b._data;
        /// <summary>True when the handles mean different worlds.</summary>
        public static bool operator !=(NativeWorld a, NativeWorld b) => a._data != b._data;

        /// <summary>Number of live entities.</summary>
        public readonly int EntityCount => _data->EntityCount;

        /// <summary>Number of archetypes created so far (including the empty archetype).</summary>
        public readonly int ArchetypeCount => _data->ArchetypeCount;

        /// <summary>Number of 16 KiB chunks currently owned by the world (in use + pooled).</summary>
        public readonly int TotalChunkCount => _data->ChunkTableCount - _data->FreeChunkIdCount;

        /// <summary>Number of empty chunks waiting in the world's free pool.</summary>
        public readonly int FreeChunkCount => _data->FreeChunkCount;

        /// <summary>The global change version. Starts at 1; bumped by <see cref="IncrementVersion"/>.</summary>
        public readonly uint GlobalVersion => _data->GlobalVersion;

        /// <summary>Bumps <see cref="GlobalVersion"/> (call once per frame/system); used by change filters.</summary>
        public readonly void IncrementVersion()
        {
            uint v = _data->GlobalVersion + 1;
            _data->GlobalVersion = v == 0 ? 1 : v;
        }

        /// <summary>The allocator this world uses.</summary>
        public readonly NativeAllocator Allocator => _data->Allocator;

        /// <summary>Frees every native allocation of the world. Other copies of this handle become dangling.</summary>
        public void Dispose()
        {
            if (_data == null) return;
            WorldOps.DestroyWorld(_data);
            _data = null;
        }

        /// <summary>Releases the pooled empty chunks back to the allocator.</summary>
        public readonly void TrimFreeChunks() => WorldOps.TrimFreeChunks(_data);

        // ------------------------------------------------------------------ archetypes

        /// <summary>Finds or creates the archetype for a set of component types (any order; duplicates throw).</summary>
        public readonly Archetype GetOrCreateArchetype(params ComponentType[] types)
        {
            fixed (ComponentType* p = types)
                return new Archetype(WorldOps.GetOrCreateArchetype(_data, p, types.Length));
        }

        /// <summary>Finds or creates the archetype for a set of component types (any order; duplicates throw).</summary>
        public readonly Archetype GetOrCreateArchetype(ComponentType* types, int count)
            => new Archetype(WorldOps.GetOrCreateArchetype(_data, types, count));

        /// <summary>The archetype with no components.</summary>
        public readonly Archetype EmptyArchetype => new Archetype(_data->Archetypes[0]);

        /// <summary>Archetype by creation index (0 = empty archetype).</summary>
        public readonly Archetype GetArchetype(int index)
        {
            if ((uint)index >= (uint)_data->ArchetypeCount) throw new ArgumentOutOfRangeException(nameof(index));
            return new Archetype(_data->Archetypes[index]);
        }

        /// <summary>The archetype an entity currently belongs to.</summary>
        public readonly Archetype GetArchetype(Entity entity)
        {
            EntityRecord* r = WorldOps.GetRecordChecked(_data, entity);
            return new Archetype(_data->ChunkTable[r->ChunkId].Archetype);
        }

        // ------------------------------------------------------------------ entities

        /// <summary>Creates an entity in <paramref name="archetype"/> with zeroed components.</summary>
        public readonly Entity CreateEntity(Archetype archetype)
            => WorldOps.CreateEntity(_data, archetype._data, zero: true, out _, out _);

        /// <summary>Creates an entity with no components.</summary>
        public readonly Entity CreateEntity()
            => WorldOps.CreateEntity(_data, _data->Archetypes[0], zero: false, out _, out _);

        /// <summary>Bulk-creates <paramref name="count"/> zeroed entities, writing the handles to <paramref name="output"/> (may be null).</summary>
        public readonly void CreateEntities(Archetype archetype, Entity* output, int count)
            => WorldOps.CreateEntities(_data, archetype._data, output, count);

        /// <summary>Bulk-creates <paramref name="count"/> zeroed entities and discards the handles.</summary>
        public readonly void CreateEntities(Archetype archetype, int count)
            => WorldOps.CreateEntities(_data, archetype._data, null, count);

        /// <summary>Bulk-creates entities, one per element of <paramref name="output"/> (main-thread convenience).</summary>
        public readonly void CreateEntities(Archetype archetype, Span<Entity> output)
        {
            fixed (Entity* p = output)
                WorldOps.CreateEntities(_data, archetype._data, p, output.Length);
        }

        /// <summary>
        /// Destroys an entity. Throws when it does not exist. An entity holding cleanup components
        /// (<see cref="ICleanupComponent"/>) is not freed: it keeps only those components plus <see cref="CleanupEntity"/>
        /// and is freed once its last cleanup component is removed (destroying it again is a no-op).
        /// </summary>
        public readonly void DestroyEntity(Entity entity) => WorldOps.DestroyEntity(_data, entity);

        /// <summary>
        /// Destroys every entity matching <paramref name="query"/> without moving any component data. Archetypes with
        /// cleanup components move to their cleanup archetype in bulk instead (see <see cref="DestroyEntity"/>).
        /// </summary>
        public readonly void DestroyEntities(NativeQuery query)
            => WorldOps.DestroyForQuery(_data, QueryOf(query), query._changeVersion);

        // ------------------------------------------------------------------ bulk structural changes by query

        /// <summary>
        /// Adds <paramref name="type"/> to every entity matching <paramref name="query"/>, one archetype at a time. When the
        /// source and destination chunks have the same layout (adding a tag) whole chunks are relabelled without touching
        /// any row; otherwise rows move in contiguous runs (one memcpy per column per run). The new column is filled from
        /// <paramref name="value"/> (null = zeroed). Entities that already have the type keep their archetype; their value
        /// is overwritten when <paramref name="value"/> is not null. Main thread.
        /// </summary>
        public readonly void AddComponent(NativeQuery query, ComponentType type, void* value)
            => WorldOps.ChangeComponentForQuery(_data, QueryOf(query), query._changeVersion, type, value, add: true);

        /// <summary>Removes <paramref name="type"/> from every entity matching <paramref name="query"/> (bulk; see
        /// <see cref="AddComponent(NativeQuery, ComponentType, void*)"/>). Main thread.</summary>
        public readonly void RemoveComponent(NativeQuery query, ComponentType type)
            => WorldOps.ChangeComponentForQuery(_data, QueryOf(query), query._changeVersion, type, null, add: false);

        /// <summary>Adds a zeroed <typeparamref name="T"/> (or a tag) to every entity matching <paramref name="query"/> (bulk).</summary>
        public readonly void AddComponent<T>(NativeQuery query) where T : unmanaged
            => WorldOps.ChangeComponentForQuery(_data, QueryOf(query), query._changeVersion, ComponentType<T>.Value, null, add: true);

        /// <summary>Adds <typeparamref name="T"/> set to <paramref name="value"/> to every entity matching <paramref name="query"/> (bulk).</summary>
        public readonly void AddComponent<T>(NativeQuery query, in T value) where T : unmanaged
        {
            if (ComponentType<T>.Value.IsBuffer) WorldOps.ThrowBufferValue();
            T copy = value;
            WorldOps.ChangeComponentForQuery(_data, QueryOf(query), query._changeVersion, ComponentType<T>.Value, &copy, add: true);
        }

        /// <summary>Removes <typeparamref name="T"/> from every entity matching <paramref name="query"/> (bulk).</summary>
        public readonly void RemoveComponent<T>(NativeQuery query) where T : unmanaged
            => WorldOps.ChangeComponentForQuery(_data, QueryOf(query), query._changeVersion, ComponentType<T>.Value, null, add: false);

        private readonly QueryData* QueryOf(NativeQuery query)
        {
            if (query._query == null || query._world != _data)
                throw new ArgumentException("The query was not created by this world.", nameof(query));
            return query._query;
        }

        /// <summary>True when <paramref name="entity"/> is alive. Job-callable.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool Exists(Entity entity) => WorldOps.TryGetRecord(_data, entity) != null;

        // ------------------------------------------------------------------ untyped components (job-callable reads)

        /// <summary>True when the entity is alive and has <paramref name="type"/>. Job-callable.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool HasComponent(Entity entity, ComponentType type)
        {
            EntityRecord* r = WorldOps.TryGetRecord(_data, entity);
            return r != null && WorldOps.OffsetOf(_data->ChunkTable[r->ChunkId].Archetype, type.TypeIndex) >= 0;
        }

        /// <summary>Pointer to the entity's component, or null when the entity is dead or lacks it. Job-callable.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly void* GetComponentPtr(Entity entity, ComponentType type)
        {
            EntityRecord* r = WorldOps.TryGetRecord(_data, entity);
            if (r == null) return null;
            ChunkSlot slot = _data->ChunkTable[r->ChunkId];
            int off = WorldOps.OffsetOf(slot.Archetype, type.TypeIndex);
            return off < 0 ? null : (byte*)slot.Chunk + off + r->Row * type.Size;
        }

        /// <summary>Adds a component from raw bytes (copied; null = zeroed). Sets the value when already present.</summary>
        public readonly void AddComponent(Entity entity, ComponentType type, void* value)
            => WorldOps.AddComponent(_data, entity, type, value);

        /// <summary>Removes a component. No-op when absent. Removing the last cleanup component of a destroyed entity frees it.</summary>
        public readonly void RemoveComponent(Entity entity, ComponentType type)
            => WorldOps.RemoveComponent(_data, entity, type);

        // ------------------------------------------------------------------ typed components (main thread)

        /// <summary>Adds <typeparamref name="T"/> (moves the entity to another archetype). Sets the value when already present.</summary>
        public readonly void AddComponent<T>(Entity entity, in T value) where T : unmanaged
        {
            T copy = value;
            ComponentType t = ComponentType<T>.Value;
            if (t.IsBuffer) WorldOps.ThrowBufferValue();
            WorldOps.AddComponent(_data, entity, t, &copy);
        }

        /// <summary>Adds a zeroed <typeparamref name="T"/> (or a tag).</summary>
        public readonly void AddComponent<T>(Entity entity) where T : unmanaged
            => WorldOps.AddComponent(_data, entity, ComponentType<T>.Value, null);

        /// <summary>Removes <typeparamref name="T"/>. No-op when absent.</summary>
        public readonly void RemoveComponent<T>(Entity entity) where T : unmanaged
            => WorldOps.RemoveComponent(_data, entity, ComponentType<T>.Value);

        /// <summary>True when the entity is alive and has <typeparamref name="T"/>.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool HasComponent<T>(Entity entity) where T : unmanaged
            => HasComponent(entity, ComponentType<T>.Value);

        /// <summary>
        /// Reference to the entity's <typeparamref name="T"/>. Throws when the entity is dead or lacks the component.
        /// Does not bump the change version (use <see cref="SetComponent{T}"/> or ChunkView.MarkChanged for that).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly ref T GetComponent<T>(Entity entity) where T : unmanaged
        {
            WorldData* w = _data;
            if (HostSync.Running(w)) HostSync.Read<T>(w); // first, while few registers are in use
            if ((uint)entity.Index >= (uint)w->EntityHighWater) WorldOps.ThrowDead(entity);
            EntityRecord* r = w->Entities + entity.Index;
            if (r->Version != entity.Version | entity.Version <= 0) WorldOps.ThrowDead(entity);
            uint loc = r->Location;
            ChunkSlot* slot = w->ChunkTable + (loc >> WorldOps.RowBits);
            ArchetypeData* a = slot->Archetype;
            ComponentType t = ComponentType<T>.Value;
            if (t.IsBuffer) ThrowBufferAccess();
            if (t.IsShared) SharedOps.ThrowSharedAccess(); // GetSharedComponent<T>
            int ti = t.TypeIndex;
#if FRENT_SAFETY
            SafetyRegistry.MainRead(w, ti); // the ref may be written: only SetComponent is checked as a write
#endif
            if ((uint)ti >= (uint)a->TypeLookupLength) WorldOps.ThrowMissing(entity, ti);
            int off = a->OffsetByType[ti];
            if (off < 0) WorldOps.ThrowMissing(entity, ti);
            return ref *(T*)((byte*)slot->Chunk + off + (nint)(loc & WorldOps.RowMask) * sizeof(T));
        }

        /// <summary>
        /// A reference to the entity's <typeparamref name="T"/> for changing it in place: bumps the column's change version
        /// now, and in Debug builds checks the access as a write (no uncompleted job may read or write the type), which
        /// <see cref="GetComponent{T}(Entity)"/> cannot do because it may only be read through. Throws when absent.
        /// </summary>
        public readonly ref T GetComponentForWrite<T>(Entity entity) where T : unmanaged
        {
            WorldData* w = _data;
            EntityRecord* r = WorldOps.GetRecordChecked(w, entity);
            ChunkSlot slot = w->ChunkTable[r->ChunkId];
            ComponentType t = ComponentType<T>.Value;
            if (t.IsBuffer) ThrowBufferAccess();
            if (t.IsShared) SharedOps.ThrowSharedAccess();
            if (HostSync.Running(w)) HostSync.Write(w, t.TypeIndex);
#if FRENT_SAFETY
            SafetyRegistry.MainWrite(w, t.TypeIndex);
#endif
            int col = WorldOps.ColumnOf(slot.Archetype, t.TypeIndex);
            if (col < 0) WorldOps.ThrowMissing(entity, t.TypeIndex);
            ((uint*)((byte*)slot.Chunk + ChunkHeader.VersionsOffset))[col] = w->GlobalVersion;
            return ref *(T*)((byte*)slot.Chunk + slot.Archetype->Offsets[col] + (nint)r->Row * sizeof(T));
        }

        /// <summary>Gets the component when present.</summary>
        public readonly bool TryGetComponent<T>(Entity entity, out T value) where T : unmanaged
        {
            if (ComponentType<T>.Value.IsBuffer) ThrowBufferAccess();
            if (ComponentType<T>.Value.IsShared) SharedOps.ThrowSharedAccess(); // GetSharedComponent<T>
            if (HostSync.Running(_data)) HostSync.Read(_data, ComponentType<T>.Value.TypeIndex);
#if FRENT_SAFETY
            SafetyRegistry.MainRead(_data, ComponentType<T>.Value.TypeIndex);
#endif
            T* p = (T*)GetComponentPtr(entity, ComponentType<T>.Value);
            if (p == null)
            {
                value = default;
                return false;
            }
            value = *p;
            return true;
        }

        /// <summary>Writes the component and bumps its chunk column's change version. Throws when absent.</summary>
        public readonly void SetComponent<T>(Entity entity, in T value) where T : unmanaged
        {
            WorldData* w = _data;
            if (HostSync.Running(w)) HostSync.Write<T>(w);
            EntityRecord* r = WorldOps.GetRecordChecked(w, entity);
            ChunkSlot slot = w->ChunkTable[r->ChunkId];
            ComponentType t = ComponentType<T>.Value;
            if (t.IsBuffer) ThrowBufferAccess();
            if (t.IsShared) SharedOps.ThrowSharedAccess(); // SetSharedComponent<T>
#if FRENT_SAFETY
            SafetyRegistry.MainWrite(w, t.TypeIndex);
#endif
            int col = WorldOps.ColumnOf(slot.Archetype, t.TypeIndex);
            if (col < 0) WorldOps.ThrowMissing(entity, t.TypeIndex);
            if (t.Size > 0)
                *(T*)((byte*)slot.Chunk + slot.Archetype->Offsets[col] + (nint)r->Row * sizeof(T)) = value;
            ((uint*)((byte*)slot.Chunk + ChunkHeader.VersionsOffset))[col] = w->GlobalVersion;
        }

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowBufferAccess()
            => throw new InvalidOperationException("A dynamic buffer component is read through GetBuffer<T> / BufferLookup<T>, not as a plain component.");

        // ------------------------------------------------------------------ enableable components

        /// <summary>
        /// True when <paramref name="entity"/> has <paramref name="type"/> and it is enabled (a type that is not enableable
        /// counts as enabled). Throws when the entity is dead or lacks the component.
        /// </summary>
        public readonly bool IsComponentEnabled(Entity entity, ComponentType type)
        {
            EntityRecord* r = WorldOps.GetRecordChecked(_data, entity);
            ChunkSlot slot = _data->ChunkTable[r->ChunkId];
            ArchetypeData* a = slot.Archetype;
            int col = WorldOps.ColumnOf(a, type.TypeIndex);
            if (col < 0) WorldOps.ThrowMissing(entity, type.TypeIndex);
            int s = a->EnableSlot[col];
            return s < 0 || EnableOps.Get(EnableOps.BitsOf(a, slot.Chunk, s), r->Row);
        }

        /// <summary>True when the entity's <typeparamref name="T"/> is enabled (see <see cref="IsComponentEnabled(Entity, ComponentType)"/>).</summary>
        public readonly bool IsComponentEnabled<T>(Entity entity) where T : unmanaged
        {
            if (HostSync.Running(_data)) HostSync.Read(_data, ComponentType<T>.Value.TypeIndex);
#if FRENT_SAFETY
            SafetyRegistry.MainRead(_data, ComponentType<T>.Value.TypeIndex);
#endif
            return IsComponentEnabled(entity, ComponentType<T>.Value);
        }

        /// <summary>
        /// Enables or disables an enableable component (<see cref="IEnableableComponent"/>) of an entity. No structural
        /// change: the entity stays in its chunk and only its bit flips. Bumps the column's change version when the state
        /// changes. Throws when the entity is dead, lacks the component or the type is not enableable. Job-callable, so it
        /// does not complete scheduled jobs: on the main thread prefer <see cref="SetComponentEnabled{T}(Entity, bool)"/>,
        /// or call <see cref="CompleteJobs"/> with <see cref="ComponentAccess.Write(ComponentType)"/> first.
        /// </summary>
        public readonly void SetComponentEnabled(Entity entity, ComponentType type, bool enabled)
        {
            EntityRecord* r = WorldOps.GetRecordChecked(_data, entity);
            ChunkSlot slot = _data->ChunkTable[r->ChunkId];
            ArchetypeData* a = slot.Archetype;
            int col = WorldOps.ColumnOf(a, type.TypeIndex);
            if (col < 0) WorldOps.ThrowMissing(entity, type.TypeIndex);
            int s = a->EnableSlot[col];
            if (s < 0) WorldOps.ThrowNotEnableable(type.TypeIndex);
            if (EnableOps.SetAtomic(a, slot.Chunk, s, r->Row, enabled))
                ((uint*)((byte*)slot.Chunk + ChunkHeader.VersionsOffset))[col] = _data->GlobalVersion;
        }

        /// <summary>
        /// Enables or disables the entity's <typeparamref name="T"/> (see <see cref="SetComponentEnabled(Entity, ComponentType, bool)"/>).
        /// Main thread: first completes the scheduled jobs of this world that read or write <typeparamref name="T"/> (they
        /// may read its enable bits), and no other job.
        /// </summary>
        public readonly void SetComponentEnabled<T>(Entity entity, bool enabled) where T : unmanaged
        {
            ComponentType t = ComponentType<T>.Value;
            if (JobSync.Pending(_data)) JobSync.Type(_data, t.TypeIndex);
#if FRENT_SAFETY
            SafetyRegistry.MainWrite(_data, t.TypeIndex);
#endif
            SetComponentEnabled(entity, t, enabled);
        }

        // ------------------------------------------------------------------ dynamic buffers

        /// <summary>Adds an empty buffer of element type <typeparamref name="T"/> (no-op when present) and returns it. Structural change.</summary>
        public readonly DynamicBuffer<T> AddBuffer<T>(Entity entity) where T : unmanaged
        {
            ComponentType t = ComponentType<T>.Value;
            if (!t.IsBuffer) ThrowNotBuffer();
            WorldOps.AddComponent(_data, entity, t, null);
            return GetBuffer<T>(entity, t);
        }

        /// <summary>
        /// The entity's buffer of element type <typeparamref name="T"/>. Throws when dead or absent. Valid until the next
        /// structural change. Main thread: first completes the scheduled jobs of this world that read or write the buffer
        /// type (growing the buffer may reallocate memory they read), and no other job.
        /// </summary>
        public readonly DynamicBuffer<T> GetBuffer<T>(Entity entity) where T : unmanaged
        {
            ComponentType t = ComponentType<T>.Value;
            if (!t.IsBuffer) ThrowNotBuffer();
            if (JobSync.Pending(_data)) JobSync.Type(_data, t.TypeIndex);
#if FRENT_SAFETY
            SafetyRegistry.MainWrite(_data, t.TypeIndex);
#endif
            return GetBuffer<T>(entity, t);
        }

        /// <summary>The entity's buffer of <paramref name="type"/> (job-callable with a captured type). Throws when dead or absent.</summary>
        public readonly DynamicBuffer<T> GetBuffer<T>(Entity entity, ComponentType type) where T : unmanaged
        {
            Checks.Assert(type.IsBuffer && type.BufferElementSize == sizeof(T), "ComponentType is not a buffer of T.");
            EntityRecord* r = WorldOps.TryGetRecord(_data, entity);
            if (r == null) ThrowBufferMissing();
            ChunkSlot slot = _data->ChunkTable[r->ChunkId];
            ArchetypeData* a = slot.Archetype;
            int col = WorldOps.ColumnOf(a, type.TypeIndex);
            if (col < 0) ThrowBufferMissing();
            var b = new DynamicBuffer<T>(BufferOps.HeaderAt(a, slot.Chunk, col, r->Row), _data, a->Sizes[col]);
            b.Stamp(entity.Index);
            return b;
        }

        /// <summary>True when the entity is alive and has a buffer of element type <typeparamref name="T"/>.</summary>
        public readonly bool HasBuffer<T>(Entity entity) where T : unmanaged => HasComponent(entity, ComponentType<T>.Value);

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowNotBuffer()
            => throw new InvalidOperationException("The type is not a buffer element type (IBufferElementData).");

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowBufferMissing()
            => throw new InvalidOperationException("The entity is dead or has no such buffer.");

        // ------------------------------------------------------------------ CreateEntity<T1..T4>
        // Each ComponentType<T>.Value is read once into a local: under IL2CPP every read of a generic class's static is a
        // class-initialization check (and, with full generic sharing, a runtime generic-context lookup); the JIT folds the
        // repeated reads, IL2CPP does not.

        /// <summary>Creates an entity with one component.</summary>
        public readonly Entity CreateEntity<T1>(in T1 c1) where T1 : unmanaged
        {
            ComponentType t1 = ComponentType<T1>.Value;
            ComponentType* types = stackalloc ComponentType[1];
            types[0] = t1;
            if (t1.IsBuffer) WorldOps.ThrowBufferValue();
            ArchetypeData* a = WorldOps.GetCreateArchetype(_data, types, 1);
            Entity e = WorldOps.CreateEntity(_data, a, zero: false, out ChunkHeader* c, out int row);
            byte* cb = (byte*)c;
            int* offsetByType = a->OffsetByType;
            if (t1.Size > 0) ((T1*)(cb + offsetByType[t1.TypeIndex]))[row] = c1;
            if (t1.IsShared) SharedOps.SetCreated(_data, e, types, c1); // shared components: move to the value's archetype
            return e;
        }

        /// <summary>Creates an entity with two components.</summary>
        public readonly Entity CreateEntity<T1, T2>(in T1 c1, in T2 c2) where T1 : unmanaged where T2 : unmanaged
        {
            ComponentType t1 = ComponentType<T1>.Value;
            ComponentType t2 = ComponentType<T2>.Value;
            ComponentType* types = stackalloc ComponentType[2];
            types[0] = t1;
            types[1] = t2;
            if (t1.IsBuffer || t2.IsBuffer) WorldOps.ThrowBufferValue();
            ArchetypeData* a = WorldOps.GetCreateArchetype(_data, types, 2);
            Entity e = WorldOps.CreateEntity(_data, a, zero: false, out ChunkHeader* c, out int row);
            byte* cb = (byte*)c;
            int* offsetByType = a->OffsetByType;
            if (t1.Size > 0) ((T1*)(cb + offsetByType[t1.TypeIndex]))[row] = c1;
            if (t2.Size > 0) ((T2*)(cb + offsetByType[t2.TypeIndex]))[row] = c2;
            if (t1.IsShared | t2.IsShared) SharedOps.SetCreated(_data, e, types, c1, c2); // shared components: move to the value's archetype
            return e;
        }

        /// <summary>Creates an entity with three components.</summary>
        public readonly Entity CreateEntity<T1, T2, T3>(in T1 c1, in T2 c2, in T3 c3)
            where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged
        {
            ComponentType t1 = ComponentType<T1>.Value;
            ComponentType t2 = ComponentType<T2>.Value;
            ComponentType t3 = ComponentType<T3>.Value;
            ComponentType* types = stackalloc ComponentType[3];
            types[0] = t1;
            types[1] = t2;
            types[2] = t3;
            if (t1.IsBuffer || t2.IsBuffer || t3.IsBuffer) WorldOps.ThrowBufferValue();
            ArchetypeData* a = WorldOps.GetCreateArchetype(_data, types, 3);
            Entity e = WorldOps.CreateEntity(_data, a, zero: false, out ChunkHeader* c, out int row);
            byte* cb = (byte*)c;
            int* offsetByType = a->OffsetByType;
            if (t1.Size > 0) ((T1*)(cb + offsetByType[t1.TypeIndex]))[row] = c1;
            if (t2.Size > 0) ((T2*)(cb + offsetByType[t2.TypeIndex]))[row] = c2;
            if (t3.Size > 0) ((T3*)(cb + offsetByType[t3.TypeIndex]))[row] = c3;
            if (t1.IsShared | t2.IsShared | t3.IsShared) SharedOps.SetCreated(_data, e, types, c1, c2, c3); // shared components: move to the value's archetype
            return e;
        }

        /// <summary>Creates an entity with four components.</summary>
        public readonly Entity CreateEntity<T1, T2, T3, T4>(in T1 c1, in T2 c2, in T3 c3, in T4 c4)
            where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged
        {
            ComponentType t1 = ComponentType<T1>.Value;
            ComponentType t2 = ComponentType<T2>.Value;
            ComponentType t3 = ComponentType<T3>.Value;
            ComponentType t4 = ComponentType<T4>.Value;
            ComponentType* types = stackalloc ComponentType[4];
            types[0] = t1;
            types[1] = t2;
            types[2] = t3;
            types[3] = t4;
            if (t1.IsBuffer || t2.IsBuffer || t3.IsBuffer || t4.IsBuffer) WorldOps.ThrowBufferValue();
            ArchetypeData* a = WorldOps.GetCreateArchetype(_data, types, 4);
            Entity e = WorldOps.CreateEntity(_data, a, zero: false, out ChunkHeader* c, out int row);
            byte* cb = (byte*)c;
            int* offsetByType = a->OffsetByType;
            if (t1.Size > 0) ((T1*)(cb + offsetByType[t1.TypeIndex]))[row] = c1;
            if (t2.Size > 0) ((T2*)(cb + offsetByType[t2.TypeIndex]))[row] = c2;
            if (t3.Size > 0) ((T3*)(cb + offsetByType[t3.TypeIndex]))[row] = c3;
            if (t4.Size > 0) ((T4*)(cb + offsetByType[t4.TypeIndex]))[row] = c4;
            if (t1.IsShared | t2.IsShared | t3.IsShared | t4.IsShared) SharedOps.SetCreated(_data, e, types, c1, c2, c3, c4); // shared components: move to the value's archetype
            return e;
        }

        // ------------------------------------------------------------------ queries / jobs

        /// <summary>Creates (or returns the cached identical) query.</summary>
        public readonly NativeQuery CreateQuery(QueryDesc desc)
            => new NativeQuery(_data, WorldOps.GetOrCreateQuery(_data, desc));

        /// <summary>Starts a fluent query builder.</summary>
        public readonly QueryBuilder Query() => new QueryBuilder(this);

        /// <summary>Random-access component lookup for jobs. Captures the type and the current <see cref="GlobalVersion"/>.</summary>
        public readonly ComponentLookup<T> GetComponentLookup<T>(bool readOnly = false) where T : unmanaged
        {
#if FRENT_SAFETY
            SafetyRegistry.LookupCreated(_data, ComponentType<T>.Value.TypeIndex, readOnly);
#endif
            return new ComponentLookup<T>(_data, ComponentType<T>.Value, readOnly);
        }

        /// <summary>Random-access lookup with an explicit (job-safe) component type.</summary>
        public readonly ComponentLookup<T> GetComponentLookup<T>(ComponentType type, bool readOnly = false) where T : unmanaged
        {
#if FRENT_SAFETY
            SafetyRegistry.LookupCreated(_data, type.TypeIndex, readOnly);
#endif
            return new ComponentLookup<T>(_data, type, readOnly);
        }

        /// <summary>Random-access dynamic buffer lookup for jobs (main thread: reads <see cref="ComponentType{T}"/>).</summary>
        public readonly BufferLookup<T> GetBufferLookup<T>(bool readOnly = false) where T : unmanaged
        {
#if FRENT_SAFETY
            SafetyRegistry.LookupCreated(_data, ComponentType<T>.Value.TypeIndex, readOnly);
#endif
            return new BufferLookup<T>(_data, ComponentType<T>.Value, readOnly);
        }

        /// <summary>Random-access dynamic buffer lookup with an explicit (job-safe) component type.</summary>
        public readonly BufferLookup<T> GetBufferLookup<T>(ComponentType type, bool readOnly = false) where T : unmanaged
        {
#if FRENT_SAFETY
            SafetyRegistry.LookupCreated(_data, type.TypeIndex, readOnly);
#endif
            return new BufferLookup<T>(_data, type, readOnly);
        }

        /// <summary>Creates a command buffer that uses this world's allocator. Play it back with <see cref="EntityCommandBuffer.Playback"/>.</summary>
        public readonly EntityCommandBuffer CreateCommandBuffer() => new EntityCommandBuffer(_data->Allocator);
    }
}
