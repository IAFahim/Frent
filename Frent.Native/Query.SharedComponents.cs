using System;

namespace Frent.Native
{
    // Shared component value filters on a query description (see SharedOps).
    public unsafe partial struct QueryDesc
    {
        /// <summary>Number of shared component value filters a query can hold.</summary>
        public const int MaxSharedFilters = 2;

        /// <summary>Number of shared component value filters (0..<see cref="MaxSharedFilters"/>).</summary>
        public readonly int SharedFilterCount => _sharedFilterCount;

        /// <summary>Type index of the i-th shared component value filter.</summary>
        public readonly int GetSharedFilterType(int i) => _sharedFilterType[i];

        /// <summary>World-specific value index (see <c>NativeWorld.GetSharedValueIndex</c>) of the i-th shared value filter.</summary>
        public readonly int GetSharedFilterValue(int i) => _sharedFilterValue[i];

        /// <summary>
        /// Adds (or replaces, for a type already filtered) a filter: only archetypes whose shared component
        /// <paramref name="type"/> has the value with index <paramref name="valueIndex"/> in the world the query is created
        /// in match, so the chunks of every other value are never visited. Value indices are per world: get one from
        /// <c>NativeWorld.GetSharedValueIndex</c> / <c>InternSharedValue</c>, or use <c>QueryBuilder.WithSharedComponentFilter</c>.
        /// </summary>
        public void AddSharedComponentFilter(ComponentType type, int valueIndex)
        {
            if (type.TypeIndex <= 0 || !type.IsShared) throw new ArgumentException("ComponentType is not a shared component.", nameof(type));
            if (valueIndex < 0) throw new ArgumentOutOfRangeException(nameof(valueIndex));
            AddSharedFilterIndex(type.TypeIndex, valueIndex);
        }

        /// <summary>Returns a copy with a shared component value filter added (see <see cref="AddSharedComponentFilter"/>).</summary>
        public readonly QueryDesc WithSharedComponentFilter(ComponentType type, int valueIndex)
        {
            var c = this;
            c.AddSharedComponentFilter(type, valueIndex);
            return c;
        }

        /// <summary>Removes every shared component value filter.</summary>
        public void ClearSharedComponentFilters()
        {
            for (int i = 0; i < MaxSharedFilters; i++) { _sharedFilterType[i] = 0; _sharedFilterValue[i] = 0; }
            _sharedFilterCount = 0;
        }

        internal void AddSharedFilterIndex(int typeIndex, int valueIndex)
        {
            for (int i = 0; i < _sharedFilterCount; i++)
            {
                if (_sharedFilterType[i] != typeIndex) continue;
                _sharedFilterValue[i] = valueIndex;
                return;
            }
            if (_sharedFilterCount >= MaxSharedFilters) throw new InvalidOperationException("A query holds at most 2 shared component value filters.");
            _sharedFilterType[_sharedFilterCount] = typeIndex;
            _sharedFilterValue[_sharedFilterCount] = valueIndex;
            _sharedFilterCount++;
        }

        /// <summary>Sorts the filters by type index and zeroes the unused tail, so equal filter sets compare equal.</summary>
        internal void NormalizeSharedFilters()
        {
            if (_sharedFilterCount == 2 && _sharedFilterType[1] < _sharedFilterType[0])
            {
                int t = _sharedFilterType[0], v = _sharedFilterValue[0];
                _sharedFilterType[0] = _sharedFilterType[1]; _sharedFilterValue[0] = _sharedFilterValue[1];
                _sharedFilterType[1] = t; _sharedFilterValue[1] = v;
            }
            for (int i = _sharedFilterCount; i < MaxSharedFilters; i++) { _sharedFilterType[i] = 0; _sharedFilterValue[i] = 0; }
        }

        internal readonly bool SharedFiltersEqual(in QueryDesc other)
        {
            if (_sharedFilterCount != other._sharedFilterCount) return false;
            for (int i = 0; i < _sharedFilterCount; i++)
                if (_sharedFilterType[i] != other._sharedFilterType[i] || _sharedFilterValue[i] != other._sharedFilterValue[i]) return false;
            return true;
        }

        internal readonly int SharedFilterMaxTypeIndex()
        {
            int m = 0;
            for (int i = 0; i < _sharedFilterCount; i++) m = Math.Max(m, _sharedFilterType[i]);
            return m;
        }

        /// <summary>Hash of the (normalized) filters; never <see cref="IntMap.EmptyKey"/>.</summary>
        internal readonly int SharedFilterHash()
        {
            uint h = 0x811C9DC5u ^ (uint)_sharedFilterCount;
            for (int i = 0; i < _sharedFilterCount; i++)
            {
                h = (h ^ (uint)_sharedFilterType[i]) * 0x01000193u;
                h = (h ^ (uint)_sharedFilterValue[i]) * 0x9E3779B1u;
                h ^= h >> 15;
            }
            int r = (int)h;
            return r == IntMap.EmptyKey ? 0 : r;
        }
    }

    public partial struct QueryBuilder
    {
        /// <summary>Requires the shared component <typeparamref name="T"/> (any value).</summary>
        public QueryBuilder WithSharedComponent<T>() where T : unmanaged => With(SharedComponentType<T>.Value);

        /// <summary>Excludes the shared component <typeparamref name="T"/>.</summary>
        public QueryBuilder WithoutSharedComponent<T>() where T : unmanaged => Without(SharedComponentType<T>.Value);

        /// <summary>
        /// Requires the shared component <typeparamref name="T"/> with exactly <paramref name="value"/> (bytewise): the query
        /// matches only the archetypes holding that value, so chunks of other values are never visited. At most
        /// <see cref="QueryDesc.MaxSharedFilters"/> filters (one per type; a second filter on the same type replaces the
        /// first). The value is interned in the world (it stays until the world is disposed), so a value no entity has yet
        /// matches nothing now and starts matching once entities with it appear. Main thread.
        /// </summary>
        public unsafe QueryBuilder WithSharedComponentFilter<T>(T value) where T : unmanaged
        {
            ComponentType type = SharedComponentType<T>.Value;
            _desc.AddAll(type);
            _desc.AddSharedFilterIndex(type.TypeIndex, SharedOps.Intern(_world._data, type, &value));
            return this;
        }
    }

    public unsafe partial struct NativeQuery
    {
        /// <summary>
        /// Filters this query handle to entities whose shared component <typeparamref name="T"/> equals
        /// <paramref name="value"/>, replacing any shared value filter it had. Only archetypes holding that value match, so
        /// every iteration API (ForEach, RunChunks, ScheduleParallel, counts, the chunk cache) skips the chunks of other
        /// values with no per-chunk cost. Entities without <typeparamref name="T"/> never match a filtered query.
        /// <para>
        /// The handle is re-pointed to a filtered variant of its query (this method mutates the struct: call it on a variable
        /// or a non-readonly field). Variants are cached per value in the unfiltered query: the first use of a value matches
        /// the archetypes once (O(archetypes)); switching back to a value used before is a hash lookup, and each variant has
        /// its own chunk cache. Other handles of the same query are not affected. The value is interned (it stays until the
        /// world is disposed), so a value no entity has yet matches nothing until entities with it appear. Main thread; no
        /// managed allocation.
        /// </para>
        /// </summary>
        public void SetSharedComponentFilter<T>(T value) where T : unmanaged
        {
            ComponentType t = SharedComponentType<T>.Value;
            QueryDesc d = default;
            d.AddSharedFilterIndex(t.TypeIndex, SharedOps.Intern(_world, t, &value));
            d.NormalizeSharedFilters();
            _query = SharedOps.GetVariant(_world, SharedOps.BaseOf(_query), d);
        }

        /// <summary>
        /// Filters this handle by two shared component values at once (both must match; see
        /// <see cref="SetSharedComponentFilter{T}(T)"/>), replacing any shared value filter it had. Main thread.
        /// </summary>
        public void SetSharedComponentFilter<T1, T2>(T1 value1, T2 value2) where T1 : unmanaged where T2 : unmanaged
        {
            ComponentType t1 = SharedComponentType<T1>.Value, t2 = SharedComponentType<T2>.Value;
            QueryDesc d = default;
            d.AddSharedFilterIndex(t1.TypeIndex, SharedOps.Intern(_world, t1, &value1));
            d.AddSharedFilterIndex(t2.TypeIndex, SharedOps.Intern(_world, t2, &value2));
            d.NormalizeSharedFilters();
            _query = SharedOps.GetVariant(_world, SharedOps.BaseOf(_query), d);
        }

        /// <summary>
        /// Removes every shared component value filter from this handle (including one set with
        /// <see cref="QueryBuilder.WithSharedComponentFilter{T}(T)"/>): the handle goes back to the unfiltered query.
        /// </summary>
        public void ResetFilter() => _query = SharedOps.BaseOf(_query);

        /// <summary>True when this handle carries shared component value filters.</summary>
        public readonly bool HasSharedComponentFilter => _query->FilterBase != null;
    }
}
