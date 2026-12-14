using System;

namespace Frent.Native
{
    // Shared component value filters on a query description (see SharedOps).
    public unsafe partial struct QueryDesc
    {
        /// <summary>Number of shared component value filters a query can hold (one per shared type).</summary>
        public const int MaxSharedFilters = 8;

        /// <summary>Number of shared component value filters (0..<see cref="MaxSharedFilters"/>).</summary>
        public readonly int SharedFilterCount => _sharedFilterCount;

        /// <summary>Type index of the i-th shared component value filter.</summary>
        public readonly int GetSharedFilterType(int i) => _sharedFilterType[i];

        /// <summary>
        /// World-specific value index (see <c>NativeWorld.GetSharedValueIndex</c>) of the i-th shared value filter. In the
        /// description of a filtered query it is the index the value has now, or -1 while no entity holds the value.
        /// </summary>
        public readonly int GetSharedFilterValue(int i) => _sharedFilterValue[i];

        internal void SetSharedFilterValueAt(int i, int valueIndex) => _sharedFilterValue[i] = valueIndex;

        /// <summary>
        /// Adds (or replaces, for a type already filtered) a filter: only archetypes whose shared component
        /// <paramref name="type"/> has the value with index <paramref name="valueIndex"/> in the world the query is created
        /// in match, so the chunks of every other value are never visited. Value indices are per world and name a value only
        /// while it is in use (held by an entity, or pinned with <c>InternSharedValue</c>): get one from
        /// <c>NativeWorld.GetSharedValueIndex</c> / <c>InternSharedValue</c>, or use <c>QueryBuilder.WithSharedComponentFilter</c>.
        /// Creating the query resolves the index to its value (an index not in use throws); from then on the query filters
        /// by the value, whatever index it has later.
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
            if (_sharedFilterCount >= MaxSharedFilters) throw new InvalidOperationException("A query holds at most 8 shared component value filters.");
            _sharedFilterType[_sharedFilterCount] = typeIndex;
            _sharedFilterValue[_sharedFilterCount] = valueIndex;
            _sharedFilterCount++;
        }

        /// <summary>Sorts the filters by type index and zeroes the unused tail, so equal filter sets compare equal.</summary>
        internal void NormalizeSharedFilters()
        {
            for (int i = 1; i < _sharedFilterCount; i++)
            {
                int t = _sharedFilterType[i], v = _sharedFilterValue[i], j = i - 1;
                while (j >= 0 && _sharedFilterType[j] > t)
                {
                    _sharedFilterType[j + 1] = _sharedFilterType[j];
                    _sharedFilterValue[j + 1] = _sharedFilterValue[j];
                    j--;
                }
                _sharedFilterType[j + 1] = t;
                _sharedFilterValue[j + 1] = v;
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
    }

    public unsafe partial struct QueryBuilder
    {
        /// <summary>Requires the shared component <typeparamref name="T"/> (any value).</summary>
        public QueryBuilder WithSharedComponent<T>() where T : unmanaged => With(SharedComponentType<T>.Value);

        /// <summary>Excludes the shared component <typeparamref name="T"/>.</summary>
        public QueryBuilder WithoutSharedComponent<T>() where T : unmanaged => Without(SharedComponentType<T>.Value);

        /// <summary>
        /// Requires the shared component <typeparamref name="T"/> with exactly <paramref name="value"/> (bytewise): the query
        /// matches only the archetypes holding that value, so chunks of other values are never visited. At most
        /// <see cref="QueryDesc.MaxSharedFilters"/> filters (one per type; a second filter on the same type replaces the
        /// first). The query follows the value, not an index: a value no entity has yet (or any more) matches nothing and
        /// starts matching once entities with it appear. Main thread; call <see cref="Build"/> before other structural
        /// changes of the world (the value is interned until the query exists).
        /// </summary>
        public QueryBuilder WithSharedComponentFilter<T>(T value) where T : unmanaged
        {
            ComponentType type = SharedComponentType<T>.Value;
            _desc.AddAll(type);
            int idx = SharedOps.Intern(_world._data, type, &value);
            _desc.AddSharedFilterIndex(type.TypeIndex, idx);
            for (int i = 0; i < _desc.SharedFilterCount; i++)
                if (_desc.GetSharedFilterType(i) == type.TypeIndex) _filterGen[i] = SharedOps.GenerationOf(_world._data, type.TypeIndex, idx);
            return this;
        }

        private readonly void CheckSharedFilters()
        {
            for (int i = 0; i < _desc.SharedFilterCount; i++)
            {
                int t = _desc.GetSharedFilterType(i), idx = _desc.GetSharedFilterValue(i);
                if (!SharedOps.IsLive(_world._data, t, idx) || SharedOps.GenerationOf(_world._data, t, idx) != _filterGen[i])
                    throw new InvalidOperationException("A shared component value filter's value was released before Build: build the query right after WithSharedComponentFilter.");
            }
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
        /// its own chunk cache. Other handles of the same query are not affected. The value is not interned: a value no entity
        /// has (yet, or any more) matches nothing until entities with it appear. Main thread; no managed allocation.
        /// </para>
        /// </summary>
        public void SetSharedComponentFilter<T>(T value) where T : unmanaged
        {
            int t = SharedComponentType<T>.Value.TypeIndex;
            byte* v = (byte*)&value;
            _query = SharedOps.GetVariant(_world, SharedOps.BaseOf(_query), 1, &t, &v);
        }

        /// <summary>
        /// Filters this handle by two shared component values at once (both must match; see
        /// <see cref="SetSharedComponentFilter{T}(T)"/>), replacing any shared value filter it had. Main thread.
        /// </summary>
        public void SetSharedComponentFilter<T1, T2>(T1 value1, T2 value2) where T1 : unmanaged where T2 : unmanaged
        {
            int* t = stackalloc int[2];
            byte** v = stackalloc byte*[2];
            t[0] = SharedComponentType<T1>.Value.TypeIndex;
            t[1] = SharedComponentType<T2>.Value.TypeIndex;
            v[0] = (byte*)&value1;
            v[1] = (byte*)&value2;
            _query = SharedOps.GetVariant(_world, SharedOps.BaseOf(_query), 2, t, v);
        }

        /// <summary>
        /// Filters this handle by three shared component values at once (all must match; see
        /// <see cref="SetSharedComponentFilter{T}(T)"/>), replacing any shared value filter it had. Main thread.
        /// </summary>
        public void SetSharedComponentFilter<T1, T2, T3>(T1 value1, T2 value2, T3 value3) where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged
        {
            int* t = stackalloc int[3];
            byte** v = stackalloc byte*[3];
            t[0] = SharedComponentType<T1>.Value.TypeIndex;
            t[1] = SharedComponentType<T2>.Value.TypeIndex;
            t[2] = SharedComponentType<T3>.Value.TypeIndex;
            v[0] = (byte*)&value1;
            v[1] = (byte*)&value2;
            v[2] = (byte*)&value3;
            _query = SharedOps.GetVariant(_world, SharedOps.BaseOf(_query), 3, t, v);
        }

        /// <summary>
        /// Adds a shared component value filter to this handle, keeping the filters it has on other types (a filter on
        /// <typeparamref name="T"/> is replaced). Up to <see cref="QueryDesc.MaxSharedFilters"/> filters; all must match. See
        /// <see cref="SetSharedComponentFilter{T}(T)"/>. Main thread.
        /// </summary>
        public void AddSharedComponentFilter<T>(T value) where T : unmanaged
        {
            int* t = stackalloc int[QueryDesc.MaxSharedFilters];
            byte** v = stackalloc byte*[QueryDesc.MaxSharedFilters];
            int n = SharedOps.GetFilters(_query, t, v);
            int type = SharedComponentType<T>.Value.TypeIndex;
            int k = 0;
            while (k < n && t[k] != type) k++;
            if (k == QueryDesc.MaxSharedFilters) throw new InvalidOperationException("A query holds at most 8 shared component value filters.");
            t[k] = type;
            v[k] = (byte*)&value;
            if (k == n) n++;
            _query = SharedOps.GetVariant(_world, SharedOps.BaseOf(_query), n, t, v);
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
