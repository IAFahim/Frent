using System.Runtime.CompilerServices;

namespace Frent.Native
{
    // Chunk components: one value per chunk, shared by every entity in the chunk (see ChunkComponentType<T>). The type takes
    // part in archetype identity like a tag; its value lives in the chunk's header region, so row moves never copy it.
    public unsafe partial struct NativeWorld
    {
        // ------------------------------------------------------------------ per entity, typed (main thread)

        /// <summary>
        /// Adds the chunk component <typeparamref name="T"/> to the entity (structural: the entity moves to the archetype
        /// with the type). The entity then sees the value of the chunk it lands in: an existing chunk keeps its value, a new
        /// chunk starts at default (or with the source chunk's values of chunk components both archetypes share). No-op when
        /// the entity already has it. Main thread.
        /// </summary>
        public readonly void AddChunkComponent<T>(Entity entity) where T : unmanaged
            => WorldOps.AddComponent(_data, entity, ChunkComponentType<T>.Value, null);

        /// <summary>
        /// Adds the chunk component <typeparamref name="T"/> (see <see cref="AddChunkComponent{T}(Entity)"/>) and writes
        /// <paramref name="value"/> to the chunk the entity ends up in, which changes it for every entity in that chunk.
        /// When the entity already has it, only the value is written. Main thread.
        /// </summary>
        public readonly void AddChunkComponent<T>(Entity entity, in T value) where T : unmanaged
        {
            T copy = value;
            WorldOps.AddComponent(_data, entity, ChunkComponentType<T>.Value, &copy);
        }

        /// <summary>Removes the chunk component <typeparamref name="T"/> from the entity (structural). No-op when absent. Main thread.</summary>
        public readonly void RemoveChunkComponent<T>(Entity entity) where T : unmanaged
            => WorldOps.RemoveComponent(_data, entity, ChunkComponentType<T>.Value);

        /// <summary>True when the entity is alive and its chunk has the chunk component <typeparamref name="T"/>. Main thread.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool HasChunkComponent<T>(Entity entity) where T : unmanaged
            => HasComponent(entity, ChunkComponentType<T>.Value);

        /// <summary>
        /// Reference to the value of <typeparamref name="T"/> in the entity's chunk (shared by every entity in the chunk).
        /// Throws when the entity is dead or lacks it. Does not bump the change version. Valid until the next structural
        /// change (which can move the entity to another chunk). Main thread.
        /// </summary>
        public readonly ref T GetChunkComponent<T>(Entity entity) where T : unmanaged
        {
            ComponentType type = ChunkComponentType<T>.Value;
            if (HostSync.Running(_data)) HostSync.Read(_data, type.TypeIndex);
#if FRENT_SAFETY
            SafetyRegistry.MainRead(_data, type.TypeIndex);
#endif
            EntityRecord* r = WorldOps.GetRecordChecked(_data, entity);
            ChunkSlot slot = _data->ChunkTable[r->ChunkId];
            byte* p = ChunkComponentOps.ValuePtr(slot.Chunk, slot.Archetype, type.TypeIndex);
            if (p == null) WorldOps.ThrowMissing(entity, type.TypeIndex);
            return ref *(T*)p;
        }

        /// <summary>The value of <typeparamref name="T"/> in the entity's chunk, when the entity is alive and has it. Main thread.</summary>
        public readonly bool TryGetChunkComponent<T>(Entity entity, out T value) where T : unmanaged
        {
            if (HostSync.Running(_data)) HostSync.Read(_data, ChunkComponentType<T>.Value.TypeIndex);
#if FRENT_SAFETY
            SafetyRegistry.MainRead(_data, ChunkComponentType<T>.Value.TypeIndex);
#endif
            T* p = (T*)ChunkComponentOps.ValuePtr(_data, entity, ChunkComponentType<T>.Value.TypeIndex);
            value = p != null ? *p : default;
            return p != null;
        }

        /// <summary>
        /// Writes the value of <typeparamref name="T"/> in the entity's chunk (every entity in the chunk sees it) and bumps
        /// that chunk's change version for the type. Throws when the entity is dead or lacks it. Main thread.
        /// </summary>
        public readonly void SetChunkComponent<T>(Entity entity, in T value) where T : unmanaged
        {
            ComponentType type = ChunkComponentType<T>.Value;
            if (JobSync.Pending(_data)) JobSync.Type(_data, type.TypeIndex);
#if FRENT_SAFETY
            SafetyRegistry.MainWrite(_data, type.TypeIndex);
#endif
            EntityRecord* r = WorldOps.GetRecordChecked(_data, entity);
            ChunkSlot slot = _data->ChunkTable[r->ChunkId];
            T copy = value;
            if (!ChunkComponentOps.Write(slot.Chunk, slot.Archetype, type.TypeIndex, &copy, _data->GlobalVersion))
                WorldOps.ThrowMissing(entity, type.TypeIndex);
        }

        // ------------------------------------------------------------------ per entity, explicit type

        /// <summary>Adds the chunk component <paramref name="type"/> (structural; keeps the value of the chunk the entity lands in). Main thread.</summary>
        public readonly void AddChunkComponent(Entity entity, ComponentType type)
        {
            ChunkChecks.Validate(type);
            WorldOps.AddComponent(_data, entity, type, null);
        }

        /// <summary>Adds the chunk component <paramref name="type"/> (structural) and writes <paramref name="value"/> (ElementSize bytes; null = keep) to the entity's chunk. Main thread.</summary>
        public readonly void AddChunkComponent(Entity entity, ComponentType type, void* value)
        {
            ChunkChecks.Validate(type);
            WorldOps.AddComponent(_data, entity, type, value);
        }

        /// <summary>Removes the chunk component <paramref name="type"/> (structural; no-op when absent). Main thread.</summary>
        public readonly void RemoveChunkComponent(Entity entity, ComponentType type)
        {
            ChunkChecks.Validate(type);
            WorldOps.RemoveComponent(_data, entity, type);
        }

        /// <summary>True when the entity is alive and its chunk has the chunk component <paramref name="type"/>. Job-callable.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool HasChunkComponent(Entity entity, ComponentType type)
            => ChunkComponentOps.ValuePtr(_data, entity, type.TypeIndex) != null;

        /// <summary>Pointer to the entity's chunk value of <paramref name="type"/>, or null when the entity is dead or lacks it. Job-callable.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly void* GetChunkComponentPtr(Entity entity, ComponentType type)
        {
            Checks.Assert(type.IsChunkComponent, "ComponentType is not a chunk component.");
            return ChunkComponentOps.ValuePtr(_data, entity, type.TypeIndex);
        }

        /// <summary>
        /// Reference to the entity's chunk value of <paramref name="type"/>. Job-callable: with FRENT_NATIVE_CHECKS a dead
        /// entity or a missing type throws; without checks the result is undefined then. Does not bump the change version.
        /// A job may only write the chunk values of chunks no other thread touches (prefer <see cref="ChunkView"/>).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly ref T GetChunkComponent<T>(Entity entity, ComponentType type) where T : unmanaged
        {
            ChunkChecks.Validate<T>(type);
            T* p = (T*)ChunkComponentOps.ValuePtr(_data, entity, type.TypeIndex);
            Checks.Assert(p != null, "GetChunkComponent: entity is dead or lacks the chunk component.");
            return ref *p;
        }

        /// <summary>
        /// Writes the entity's chunk value of <paramref name="type"/> and bumps the chunk's change version for it. Job-callable
        /// (see <see cref="GetChunkComponent{T}(Entity, ComponentType)"/> for the threading rule). With FRENT_NATIVE_CHECKS a
        /// dead entity or a missing type throws; without checks nothing is written then.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly void SetChunkComponent<T>(Entity entity, ComponentType type, in T value) where T : unmanaged
        {
            ChunkChecks.Validate<T>(type);
            EntityRecord* r = WorldOps.TryGetRecord(_data, entity);
            Checks.Assert(r != null, "SetChunkComponent: entity is dead.");
            if (r == null) return;
            ChunkSlot slot = _data->ChunkTable[r->ChunkId];
            T copy = value;
            bool written = ChunkComponentOps.Write(slot.Chunk, slot.Archetype, type.TypeIndex, &copy, _data->GlobalVersion);
            Checks.Assert(written, "SetChunkComponent: entity lacks the chunk component.");
        }

        // ------------------------------------------------------------------ bulk by query (main thread)

        /// <summary>
        /// Adds the chunk component <typeparamref name="T"/> to every entity matching <paramref name="query"/> (bulk; rows move
        /// in contiguous runs to the destination archetype's tail). Chunks keep their values: a destination chunk that
        /// already existed keeps its value, a new one starts at default (or with the source chunk's values of chunk components
        /// both archetypes share). Entities that already have it are untouched. Main thread.
        /// </summary>
        public readonly void AddChunkComponent<T>(NativeQuery query) where T : unmanaged
            => WorldOps.ChangeComponentForQuery(_data, QueryOf(query), query._changeVersion, ChunkComponentType<T>.Value, null, add: true);

        /// <summary>
        /// Adds the chunk component <typeparamref name="T"/> to every entity matching <paramref name="query"/> (bulk) and
        /// writes <paramref name="value"/> to every chunk that holds a matched entity afterwards: all chunks of matched
        /// archetypes that already had it, and every destination chunk that received moved rows. The destination's previously
        /// partial last chunk is one of those, so entities already in it (which may not match the query) see the value too.
        /// When the query's enabled-state filter lets only some rows of an archetype through, those entities are changed one
        /// by one and the value goes to the chunk each of them ends up in. Main thread.
        /// </summary>
        public readonly void AddChunkComponent<T>(NativeQuery query, in T value) where T : unmanaged
        {
            T copy = value;
            WorldOps.ChangeComponentForQuery(_data, QueryOf(query), query._changeVersion, ChunkComponentType<T>.Value, &copy, add: true);
        }

        /// <summary>Untyped bulk add of the chunk component <paramref name="type"/>, keeping chunk values (see <see cref="AddChunkComponent{T}(NativeQuery)"/>). Main thread.</summary>
        public readonly void AddChunkComponent(NativeQuery query, ComponentType type) => AddChunkComponent(query, type, null);

        /// <summary>Untyped bulk add of the chunk component <paramref name="type"/> (see <see cref="AddChunkComponent{T}(NativeQuery, in T)"/>; null = keep values). Main thread.</summary>
        public readonly void AddChunkComponent(NativeQuery query, ComponentType type, void* value)
        {
            ChunkChecks.Validate(type);
            WorldOps.ChangeComponentForQuery(_data, QueryOf(query), query._changeVersion, type, value, add: true);
        }

        /// <summary>Untyped bulk remove of the chunk component <paramref name="type"/>. Main thread.</summary>
        public readonly void RemoveChunkComponent(NativeQuery query, ComponentType type)
        {
            ChunkChecks.Validate(type);
            WorldOps.ChangeComponentForQuery(_data, QueryOf(query), query._changeVersion, type, null, add: false);
        }

        /// <summary>Removes the chunk component <typeparamref name="T"/> from every entity matching <paramref name="query"/> (bulk). Main thread.</summary>
        public readonly void RemoveChunkComponent<T>(NativeQuery query) where T : unmanaged
            => WorldOps.ChangeComponentForQuery(_data, QueryOf(query), query._changeVersion, ChunkComponentType<T>.Value, null, add: false);

        /// <summary>
        /// Writes <paramref name="value"/> to every chunk that holds an entity matching <paramref name="query"/>, in the
        /// archetypes that have the chunk component <typeparamref name="T"/> (others are skipped), and bumps those chunks'
        /// change version for it. A chunk whose rows all fail the query's enabled-state filter, or that its change filter rejects,
        /// is skipped; any other chunk is
        /// written whole (the value is shared by its rows, matched or not). Not structural. Main thread.
        /// </summary>
        public readonly void SetChunkComponent<T>(NativeQuery query, in T value) where T : unmanaged
        {
            T copy = value;
            ChunkComponentOps.SetForQuery(_data, QueryOf(query), query._changeVersion, ChunkComponentType<T>.Value, &copy);
        }

        /// <summary>Untyped <see cref="SetChunkComponent{T}(NativeQuery, in T)"/>: copies <paramref name="type"/>.ElementSize bytes. Main thread.</summary>
        public readonly void SetChunkComponent(NativeQuery query, ComponentType type, void* value)
        {
            ChunkChecks.Validate(type);
            ChunkComponentOps.SetForQuery(_data, QueryOf(query), query._changeVersion, type, value);
        }
    }

    public partial struct QueryBuilder
    {
        /// <summary>Requires the chunk component <typeparamref name="T"/> (a <see cref="ChunkComponentType{T}"/> type).</summary>
        public QueryBuilder WithChunkComponent<T>() where T : unmanaged => With(ChunkComponentType<T>.Value);

        /// <summary>Excludes the chunk component <typeparamref name="T"/>.</summary>
        public QueryBuilder WithoutChunkComponent<T>() where T : unmanaged => Without(ChunkComponentType<T>.Value);

        /// <summary>Requires at least one of the WithAny types; this one is the chunk component <typeparamref name="T"/>.</summary>
        public QueryBuilder WithAnyChunkComponent<T>() where T : unmanaged => WithAny(ChunkComponentType<T>.Value);
    }

    internal static unsafe class ChunkChecks
    {
        /// <summary>Main-thread validation of an explicit chunk component type (always on).</summary>
        public static void Validate(ComponentType type)
        {
            if (!type.IsChunkComponent)
                throw new System.ArgumentException("ComponentType is not a chunk component.", nameof(type));
        }

        /// <summary>Job-callable validation (behind FRENT_NATIVE_CHECKS).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Validate<T>(ComponentType type) where T : unmanaged
            => Checks.Assert(type.IsChunkComponent && (type.ElementSize == sizeof(T) || type.ElementSize == 0), "ComponentType is not a chunk component of T.");
    }
}
