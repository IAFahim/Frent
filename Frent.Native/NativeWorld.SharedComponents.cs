using System.Runtime.CompilerServices;

namespace Frent.Native
{
    // Shared components: entities are grouped into chunks by value (see SharedComponentType<T> and ISharedComponentData).
    // The value is part of archetype identity and is stored once per world (interned bytewise, released when no archetype
    // holds it any more); queries can filter by value
    // (QueryBuilder.WithSharedComponentFilter, NativeQuery.SetSharedComponentFilter) and then never visit other values' chunks.
    public unsafe partial struct NativeWorld
    {
        // ------------------------------------------------------------------ per entity (main thread)

        /// <summary>
        /// Adds the shared component <typeparamref name="T"/> with <paramref name="value"/>: one move straight to the archetype
        /// (and chunks) of that value. When the entity already has it, this sets the value (see
        /// <see cref="SetSharedComponent{T}(Entity, T)"/>). Main thread.
        /// </summary>
        public readonly void AddSharedComponent<T>(Entity entity, T value) where T : unmanaged
            => SharedOps.AddComponent(_data, entity, SharedComponentType<T>.Value, &value);

        /// <summary>Adds the shared component <typeparamref name="T"/> with its default (all-zero) value. No-op when present. Main thread.</summary>
        public readonly void AddSharedComponent<T>(Entity entity) where T : unmanaged
            => SharedOps.AddComponent(_data, entity, SharedComponentType<T>.Value, null);

        /// <summary>
        /// Changes the entity's value of the shared component <typeparamref name="T"/>: the entity moves to the archetype of
        /// <paramref name="value"/> (a same-layout move; nothing happens when the value is unchanged). Throws when the entity
        /// is dead or lacks <typeparamref name="T"/>. Main thread.
        /// </summary>
        public readonly void SetSharedComponent<T>(Entity entity, T value) where T : unmanaged
            => SharedOps.Set(_data, entity, SharedComponentType<T>.Value, &value);

        /// <summary>The entity's value of the shared component <typeparamref name="T"/>. Throws when the entity is dead or lacks it.</summary>
        public readonly T GetSharedComponent<T>(Entity entity) where T : unmanaged
        {
            ComponentType t = SharedComponentType<T>.Value;
            int idx = SharedOps.IndexOf(_data, entity, t.TypeIndex);
            T* p = (T*)SharedOps.ValuePtr(_data, t.TypeIndex, idx);
            return p == null ? default : *p;
        }

        /// <summary>True when the entity is alive and has the shared component <typeparamref name="T"/>.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool HasSharedComponent<T>(Entity entity) where T : unmanaged
            => HasComponent(entity, SharedComponentType<T>.Value);

        /// <summary>Removes the shared component <typeparamref name="T"/> (structural). No-op when absent. Main thread.</summary>
        public readonly void RemoveSharedComponent<T>(Entity entity) where T : unmanaged
            => WorldOps.RemoveComponent(_data, entity, SharedComponentType<T>.Value);

        /// <summary>
        /// The world-specific index of the entity's value of <typeparamref name="T"/> (0 = the default value). Entities with
        /// equal indices share chunks. The index names the value while it is in use; a released index may be reused by another
        /// value. Throws when the entity is dead or lacks it.
        /// </summary>
        public readonly int GetSharedComponentIndex<T>(Entity entity) where T : unmanaged
            => SharedOps.IndexOf(_data, entity, SharedComponentType<T>.Value.TypeIndex);

        // ------------------------------------------------------------------ values

        /// <summary>
        /// The index of <paramref name="value"/> in this world, or -1 when it is not in use (no entity holds it and it is not
        /// pinned with <see cref="InternSharedValue{T}(T)"/>). The default value is always 0. An index names the value only
        /// while it is in use: once released, the index may be reused by another value.
        /// </summary>
        public readonly int GetSharedValueIndex<T>(T value) where T : unmanaged
            => SharedOps.Lookup(_data, SharedComponentType<T>.Value, &value);

        /// <summary>
        /// Interns <paramref name="value"/> (when new), pins it with one reference and returns its index: the value and its
        /// index stay valid until a matching <see cref="ReleaseSharedValue{T}(T)"/>, even when no entity holds it. Main thread.
        /// </summary>
        public readonly int InternSharedValue<T>(T value) where T : unmanaged
            => SharedOps.Pin(_data, SharedComponentType<T>.Value, &value);

        /// <summary>
        /// Drops one reference taken by <see cref="InternSharedValue{T}(T)"/>. The value is released once no entity holds it
        /// and no pin is left. Returns false when <paramref name="value"/> has no pin. Main thread.
        /// </summary>
        public readonly bool ReleaseSharedValue<T>(T value) where T : unmanaged
            => SharedOps.Unpin(_data, SharedComponentType<T>.Value, &value);

        /// <summary>Number of distinct values of <typeparamref name="T"/> in use in this world, the default value (index 0) included.</summary>
        public readonly int GetSharedValueCount<T>() where T : unmanaged
            => SharedOps.Count(_data, SharedComponentType<T>.Value.TypeIndex);

        /// <summary>The value with index <paramref name="valueIndex"/> (see <see cref="GetSharedValueIndex{T}(T)"/>); throws when the index is not in use.</summary>
        public readonly T GetSharedValue<T>(int valueIndex) where T : unmanaged
        {
            ComponentType t = SharedComponentType<T>.Value;
            if (!SharedOps.IsLive(_data, t.TypeIndex, valueIndex)) throw new System.ArgumentOutOfRangeException(nameof(valueIndex));
            T* p = (T*)SharedOps.ValuePtr(_data, t.TypeIndex, valueIndex);
            return p == null ? default : *p;
        }

        // ------------------------------------------------------------------ bulk by query (main thread)

        /// <summary>
        /// Adds the shared component <typeparamref name="T"/> with <paramref name="value"/> to every entity matching
        /// <paramref name="query"/>; entities that already have it get the value. Each matched archetype moves as a whole
        /// (rows in contiguous runs; a pure value change relabels whole chunks without copying rows). When the query's
        /// enabled-state filter lets only some rows of an archetype through, those entities move one by one. Main thread.
        /// </summary>
        public readonly void AddSharedComponent<T>(NativeQuery query, T value) where T : unmanaged
            => SharedOps.ChangeForQuery(_data, QueryOf(query), query._changeVersion, SharedComponentType<T>.Value, &value, addMissing: true);

        /// <summary>Adds the shared component <typeparamref name="T"/> at its default value to every matching entity that lacks it. Main thread.</summary>
        public readonly void AddSharedComponent<T>(NativeQuery query) where T : unmanaged
            => SharedOps.ChangeForQuery(_data, QueryOf(query), query._changeVersion, SharedComponentType<T>.Value, null, addMissing: true);

        /// <summary>
        /// Sets the shared component <typeparamref name="T"/> to <paramref name="value"/> on every entity matching
        /// <paramref name="query"/> that has it (archetypes without it are skipped). A value change keeps the chunk layout, so
        /// whole chunks are relabelled to the value's archetype: no row is copied (only the two partial tail chunks may
        /// merge). Rows filtered out by the query's enabled-state filter stay. Main thread.
        /// </summary>
        public readonly void SetSharedComponent<T>(NativeQuery query, T value) where T : unmanaged
            => SharedOps.ChangeForQuery(_data, QueryOf(query), query._changeVersion, SharedComponentType<T>.Value, &value, addMissing: false);

        /// <summary>Removes the shared component <typeparamref name="T"/> from every entity matching <paramref name="query"/> (bulk). Main thread.</summary>
        public readonly void RemoveSharedComponent<T>(NativeQuery query) where T : unmanaged
            => WorldOps.ChangeComponentForQuery(_data, QueryOf(query), query._changeVersion, SharedComponentType<T>.Value, null, add: false);
    }
}
