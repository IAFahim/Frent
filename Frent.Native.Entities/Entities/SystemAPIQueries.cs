using System.Runtime.CompilerServices;
using Frent.Native;

namespace Unity.Entities
{
    public unsafe struct QueryEnumerable<T1, T2, T3, T4>
        where T1 : unmanaged, IQueryTypeParameter
        where T2 : unmanaged, IQueryTypeParameter
        where T3 : unmanaged, IQueryTypeParameter
        where T4 : unmanaged, IQueryTypeParameter
    {
        internal QueryDesc _desc;
        internal QueryEnumerable(QueryDesc desc) => _desc = desc;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public QueryEnumerable<T1, T2, T3, T4> WithAll<T>() where T : unmanaged { var type = ComponentType<T>.Value; if (!type.IsEnableable || (_desc.DisabledCount | _desc.PresentCount) == 0 || !(QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type || QueryArgInfo<T3>.Type == type || QueryArgInfo<T4>.Type == type) || !ForeachDisabledQuery.HasDisabledOrPresent(in _desc, type.TypeIndex)) _desc.AddAll(type); return this; }
        public QueryEnumerable<T1, T2, T3, T4> WithAny<T>() where T : unmanaged { _desc.AddAny(ComponentType<T>.Value); return this; }
        public QueryEnumerable<T1, T2, T3, T4> WithNone<T>() where T : unmanaged { _desc.AddNone(ComponentType<T>.Value); return this; }
        public QueryEnumerable<T1, T2, T3, T4> WithAbsent<T>() where T : unmanaged { _desc.AddAbsent(ComponentType<T>.Value); return this; }
        public QueryEnumerable<T1, T2, T3, T4> WithDisabled<T>() where T : unmanaged { var type = ComponentType<T>.Value; ForeachDisabledQuery.AddDisabled(ref _desc, type, QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type || QueryArgInfo<T3>.Type == type || QueryArgInfo<T4>.Type == type); return this; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public QueryEnumerable<T1, T2, T3, T4> WithPresent<T>() where T : unmanaged { var type = ComponentType<T>.Value; if (type.IsEnableable && (QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type || QueryArgInfo<T3>.Type == type || QueryArgInfo<T4>.Type == type)) ForeachDisabledQuery.AddPresent(ref _desc, type); else _desc.AddPresent(type); return this; }
        public QueryEnumerable<T1, T2, T3, T4> WithChangeFilter<T>() where T : unmanaged { _desc.AddChangeFilter(ComponentType<T>.Value); return this; }
        public QueryEnumerable<T1, T2, T3, T4> WithOptions(EntityQueryOptions opts)
        {
            if ((opts & EntityQueryOptions.IgnoreComponentEnabledState) != 0) _desc.Options |= QueryOptions.IgnoreEnabledState;
            if ((opts & EntityQueryOptions.IncludePrefab) != 0) _desc.Options |= QueryOptions.IncludePrefab;
            if ((opts & EntityQueryOptions.IncludeDisabledEntities) != 0) _desc.Options |= QueryOptions.IncludeDisabled;
            return this;
        }
        public QueryEnumerable<T1, T2, T3, T4> WithSharedComponentFilter<T>(T value) where T : unmanaged, ISharedComponentData
        {
            ref SystemState s = ref SystemAPI.RequireState();
            Frent.Native.ComponentType ct = ComponentType<T>.Value;
            _desc.AddAll(ct);
            _desc.AddSharedComponentFilter(ct, SharedOps.Intern(s._runtime->World._data, ct, &value));
            return this;
        }
        public readonly QueryEnumerableWithEntity<T1, T2, T3, T4> WithEntityAccess() => new QueryEnumerableWithEntity<T1, T2, T3, T4>(_desc);
        public readonly Enumerator GetEnumerator()
        {
            ref SystemState s = ref SystemAPI.RequireState();
            s._runtime->CompleteAllJobs();
            return new Enumerator(s._runtime->World._data, WorldOps.GetOrCreateQuery(s._runtime->World._data, _desc), s._lastSystemVersion, s.GlobalSystemVersion);
        }
        public struct Enumerator
        {
            private QueryRowCursor _cursor;
            private int _col1, _col2, _col3, _col4;
            internal Enumerator(WorldData* w, QueryData* q, uint since, uint ver) { _cursor = new QueryRowCursor(w, q, since, ver); _col1 = _col2 = _col3 = _col4 = -1; }
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public bool MoveNext()
            {
                if (!_cursor.MoveNext(out bool moved)) return false;
                if (moved)
                {
                    _col1 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T1>.Type.TypeIndex);
                    _col2 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T2>.Type.TypeIndex);
                    _col3 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T3>.Type.TypeIndex);
                    _col4 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T4>.Type.TypeIndex);
                    QueryArgInfo<T1>.MarkIfWritten(_cursor.Chunk, _col1, _cursor.Version);
                    QueryArgInfo<T2>.MarkIfWritten(_cursor.Chunk, _col2, _cursor.Version);
                    QueryArgInfo<T3>.MarkIfWritten(_cursor.Chunk, _col3, _cursor.Version);
                    QueryArgInfo<T4>.MarkIfWritten(_cursor.Chunk, _col4, _cursor.Version);
                }
                return true;
            }
            public readonly (T1, T2, T3, T4) Current => (
                QueryArgInfo<T1>.BuildValue(_cursor.Arch, _cursor.Chunk, _col1, _cursor.Row, _cursor.Version),
                QueryArgInfo<T2>.BuildValue(_cursor.Arch, _cursor.Chunk, _col2, _cursor.Row, _cursor.Version),
                QueryArgInfo<T3>.BuildValue(_cursor.Arch, _cursor.Chunk, _col3, _cursor.Row, _cursor.Version),
                QueryArgInfo<T4>.BuildValue(_cursor.Arch, _cursor.Chunk, _col4, _cursor.Row, _cursor.Version));
        }
    }

    public unsafe struct QueryEnumerableWithEntity<T1, T2, T3, T4>
        where T1 : unmanaged, IQueryTypeParameter
        where T2 : unmanaged, IQueryTypeParameter
        where T3 : unmanaged, IQueryTypeParameter
        where T4 : unmanaged, IQueryTypeParameter
    {
        internal QueryDesc _desc;
        internal QueryEnumerableWithEntity(QueryDesc desc) => _desc = desc;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public QueryEnumerableWithEntity<T1, T2, T3, T4> WithAll<T>() where T : unmanaged { var type = ComponentType<T>.Value; if (!type.IsEnableable || (_desc.DisabledCount | _desc.PresentCount) == 0 || !(QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type || QueryArgInfo<T3>.Type == type || QueryArgInfo<T4>.Type == type) || !ForeachDisabledQuery.HasDisabledOrPresent(in _desc, type.TypeIndex)) _desc.AddAll(type); return this; }
        public QueryEnumerableWithEntity<T1, T2, T3, T4> WithAny<T>() where T : unmanaged { _desc.AddAny(ComponentType<T>.Value); return this; }
        public QueryEnumerableWithEntity<T1, T2, T3, T4> WithNone<T>() where T : unmanaged { _desc.AddNone(ComponentType<T>.Value); return this; }
        public QueryEnumerableWithEntity<T1, T2, T3, T4> WithAbsent<T>() where T : unmanaged { _desc.AddAbsent(ComponentType<T>.Value); return this; }
        public QueryEnumerableWithEntity<T1, T2, T3, T4> WithDisabled<T>() where T : unmanaged { var type = ComponentType<T>.Value; ForeachDisabledQuery.AddDisabled(ref _desc, type, QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type || QueryArgInfo<T3>.Type == type || QueryArgInfo<T4>.Type == type); return this; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public QueryEnumerableWithEntity<T1, T2, T3, T4> WithPresent<T>() where T : unmanaged { var type = ComponentType<T>.Value; if (type.IsEnableable && (QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type || QueryArgInfo<T3>.Type == type || QueryArgInfo<T4>.Type == type)) ForeachDisabledQuery.AddPresent(ref _desc, type); else _desc.AddPresent(type); return this; }
        public QueryEnumerableWithEntity<T1, T2, T3, T4> WithChangeFilter<T>() where T : unmanaged { _desc.AddChangeFilter(ComponentType<T>.Value); return this; }
        public QueryEnumerableWithEntity<T1, T2, T3, T4> WithOptions(EntityQueryOptions opts)
        {
            if ((opts & EntityQueryOptions.IgnoreComponentEnabledState) != 0) _desc.Options |= QueryOptions.IgnoreEnabledState;
            if ((opts & EntityQueryOptions.IncludePrefab) != 0) _desc.Options |= QueryOptions.IncludePrefab;
            if ((opts & EntityQueryOptions.IncludeDisabledEntities) != 0) _desc.Options |= QueryOptions.IncludeDisabled;
            return this;
        }
        public QueryEnumerableWithEntity<T1, T2, T3, T4> WithSharedComponentFilter<T>(T value) where T : unmanaged, ISharedComponentData
        {
            ref SystemState s = ref SystemAPI.RequireState();
            Frent.Native.ComponentType ct = ComponentType<T>.Value;
            _desc.AddAll(ct);
            _desc.AddSharedComponentFilter(ct, SharedOps.Intern(s._runtime->World._data, ct, &value));
            return this;
        }
        public readonly Enumerator GetEnumerator()
        {
            ref SystemState s = ref SystemAPI.RequireState();
            s._runtime->CompleteAllJobs();
            return new Enumerator(s._runtime->World._data, WorldOps.GetOrCreateQuery(s._runtime->World._data, _desc), s._lastSystemVersion, s.GlobalSystemVersion);
        }
        public struct Enumerator
        {
            private QueryRowCursor _cursor;
            private int _col1, _col2, _col3, _col4;
            internal Enumerator(WorldData* w, QueryData* q, uint since, uint ver) { _cursor = new QueryRowCursor(w, q, since, ver); _col1 = _col2 = _col3 = _col4 = -1; }
            public bool MoveNext()
            {
                if (!_cursor.MoveNext(out bool moved)) return false;
                if (moved)
                {
                    _col1 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T1>.Type.TypeIndex);
                    _col2 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T2>.Type.TypeIndex);
                    _col3 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T3>.Type.TypeIndex);
                    _col4 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T4>.Type.TypeIndex);
                    QueryArgInfo<T1>.MarkIfWritten(_cursor.Chunk, _col1, _cursor.Version);
                    QueryArgInfo<T2>.MarkIfWritten(_cursor.Chunk, _col2, _cursor.Version);
                    QueryArgInfo<T3>.MarkIfWritten(_cursor.Chunk, _col3, _cursor.Version);
                    QueryArgInfo<T4>.MarkIfWritten(_cursor.Chunk, _col4, _cursor.Version);
                }
                return true;
            }
            public readonly (T1, T2, T3, T4, Entity) Current
            {
                get
                {
                    int idx = ((int*)((byte*)_cursor.Chunk + _cursor.Arch->EntityOffset))[_cursor.Row];
                    var e = new Entity(idx, _cursor.World->Entities[idx].Version);
                    return (
                        QueryArgInfo<T1>.BuildValue(_cursor.Arch, _cursor.Chunk, _col1, _cursor.Row, _cursor.Version),
                        QueryArgInfo<T2>.BuildValue(_cursor.Arch, _cursor.Chunk, _col2, _cursor.Row, _cursor.Version),
                        QueryArgInfo<T3>.BuildValue(_cursor.Arch, _cursor.Chunk, _col3, _cursor.Row, _cursor.Version),
                        QueryArgInfo<T4>.BuildValue(_cursor.Arch, _cursor.Chunk, _col4, _cursor.Row, _cursor.Version),
                        e);
                }
            }
        }
    }

    public unsafe struct QueryEnumerable<T1, T2, T3, T4, T5>
        where T1 : unmanaged, IQueryTypeParameter
        where T2 : unmanaged, IQueryTypeParameter
        where T3 : unmanaged, IQueryTypeParameter
        where T4 : unmanaged, IQueryTypeParameter
        where T5 : unmanaged, IQueryTypeParameter
    {
        internal QueryDesc _desc;
        internal QueryEnumerable(QueryDesc desc) => _desc = desc;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public QueryEnumerable<T1, T2, T3, T4, T5> WithAll<T>() where T : unmanaged { var type = ComponentType<T>.Value; if (!type.IsEnableable || (_desc.DisabledCount | _desc.PresentCount) == 0 || !(QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type || QueryArgInfo<T3>.Type == type || QueryArgInfo<T4>.Type == type || QueryArgInfo<T5>.Type == type) || !ForeachDisabledQuery.HasDisabledOrPresent(in _desc, type.TypeIndex)) _desc.AddAll(type); return this; }
        public QueryEnumerable<T1, T2, T3, T4, T5> WithAny<T>() where T : unmanaged { _desc.AddAny(ComponentType<T>.Value); return this; }
        public QueryEnumerable<T1, T2, T3, T4, T5> WithNone<T>() where T : unmanaged { _desc.AddNone(ComponentType<T>.Value); return this; }
        public QueryEnumerable<T1, T2, T3, T4, T5> WithAbsent<T>() where T : unmanaged { _desc.AddAbsent(ComponentType<T>.Value); return this; }
        public QueryEnumerable<T1, T2, T3, T4, T5> WithDisabled<T>() where T : unmanaged { var type = ComponentType<T>.Value; ForeachDisabledQuery.AddDisabled(ref _desc, type, QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type || QueryArgInfo<T3>.Type == type || QueryArgInfo<T4>.Type == type || QueryArgInfo<T5>.Type == type); return this; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public QueryEnumerable<T1, T2, T3, T4, T5> WithPresent<T>() where T : unmanaged { var type = ComponentType<T>.Value; if (type.IsEnableable && (QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type || QueryArgInfo<T3>.Type == type || QueryArgInfo<T4>.Type == type || QueryArgInfo<T5>.Type == type)) ForeachDisabledQuery.AddPresent(ref _desc, type); else _desc.AddPresent(type); return this; }
        public QueryEnumerable<T1, T2, T3, T4, T5> WithChangeFilter<T>() where T : unmanaged { _desc.AddChangeFilter(ComponentType<T>.Value); return this; }
        public QueryEnumerable<T1, T2, T3, T4, T5> WithOptions(EntityQueryOptions opts)
        {
            if ((opts & EntityQueryOptions.IgnoreComponentEnabledState) != 0) _desc.Options |= QueryOptions.IgnoreEnabledState;
            if ((opts & EntityQueryOptions.IncludePrefab) != 0) _desc.Options |= QueryOptions.IncludePrefab;
            if ((opts & EntityQueryOptions.IncludeDisabledEntities) != 0) _desc.Options |= QueryOptions.IncludeDisabled;
            return this;
        }
        public QueryEnumerable<T1, T2, T3, T4, T5> WithSharedComponentFilter<T>(T value) where T : unmanaged, ISharedComponentData
        {
            ref SystemState s = ref SystemAPI.RequireState();
            Frent.Native.ComponentType ct = ComponentType<T>.Value;
            _desc.AddAll(ct);
            _desc.AddSharedComponentFilter(ct, SharedOps.Intern(s._runtime->World._data, ct, &value));
            return this;
        }
        public readonly QueryEnumerableWithEntity<T1, T2, T3, T4, T5> WithEntityAccess() => new QueryEnumerableWithEntity<T1, T2, T3, T4, T5>(_desc);
        public readonly Enumerator GetEnumerator()
        {
            ref SystemState s = ref SystemAPI.RequireState();
            s._runtime->CompleteAllJobs();
            return new Enumerator(s._runtime->World._data, WorldOps.GetOrCreateQuery(s._runtime->World._data, _desc), s._lastSystemVersion, s.GlobalSystemVersion);
        }
        public struct Enumerator
        {
            private QueryRowCursor _cursor;
            private int _col1, _col2, _col3, _col4, _col5;
            internal Enumerator(WorldData* w, QueryData* q, uint since, uint ver) { _cursor = new QueryRowCursor(w, q, since, ver); _col1 = _col2 = _col3 = _col4 = _col5 = -1; }
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public bool MoveNext()
            {
                if (!_cursor.MoveNext(out bool moved)) return false;
                if (moved)
                {
                    _col1 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T1>.Type.TypeIndex);
                    _col2 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T2>.Type.TypeIndex);
                    _col3 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T3>.Type.TypeIndex);
                    _col4 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T4>.Type.TypeIndex);
                    _col5 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T5>.Type.TypeIndex);
                    QueryArgInfo<T1>.MarkIfWritten(_cursor.Chunk, _col1, _cursor.Version);
                    QueryArgInfo<T2>.MarkIfWritten(_cursor.Chunk, _col2, _cursor.Version);
                    QueryArgInfo<T3>.MarkIfWritten(_cursor.Chunk, _col3, _cursor.Version);
                    QueryArgInfo<T4>.MarkIfWritten(_cursor.Chunk, _col4, _cursor.Version);
                    QueryArgInfo<T5>.MarkIfWritten(_cursor.Chunk, _col5, _cursor.Version);
                }
                return true;
            }
            public readonly (T1, T2, T3, T4, T5) Current => (
                QueryArgInfo<T1>.BuildValue(_cursor.Arch, _cursor.Chunk, _col1, _cursor.Row, _cursor.Version),
                QueryArgInfo<T2>.BuildValue(_cursor.Arch, _cursor.Chunk, _col2, _cursor.Row, _cursor.Version),
                QueryArgInfo<T3>.BuildValue(_cursor.Arch, _cursor.Chunk, _col3, _cursor.Row, _cursor.Version),
                QueryArgInfo<T4>.BuildValue(_cursor.Arch, _cursor.Chunk, _col4, _cursor.Row, _cursor.Version),
                QueryArgInfo<T5>.BuildValue(_cursor.Arch, _cursor.Chunk, _col5, _cursor.Row, _cursor.Version));
        }
    }

    public unsafe struct QueryEnumerableWithEntity<T1, T2, T3, T4, T5>
        where T1 : unmanaged, IQueryTypeParameter
        where T2 : unmanaged, IQueryTypeParameter
        where T3 : unmanaged, IQueryTypeParameter
        where T4 : unmanaged, IQueryTypeParameter
        where T5 : unmanaged, IQueryTypeParameter
    {
        internal QueryDesc _desc;
        internal QueryEnumerableWithEntity(QueryDesc desc) => _desc = desc;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public QueryEnumerableWithEntity<T1, T2, T3, T4, T5> WithAll<T>() where T : unmanaged { var type = ComponentType<T>.Value; if (!type.IsEnableable || (_desc.DisabledCount | _desc.PresentCount) == 0 || !(QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type || QueryArgInfo<T3>.Type == type || QueryArgInfo<T4>.Type == type || QueryArgInfo<T5>.Type == type) || !ForeachDisabledQuery.HasDisabledOrPresent(in _desc, type.TypeIndex)) _desc.AddAll(type); return this; }
        public QueryEnumerableWithEntity<T1, T2, T3, T4, T5> WithAny<T>() where T : unmanaged { _desc.AddAny(ComponentType<T>.Value); return this; }
        public QueryEnumerableWithEntity<T1, T2, T3, T4, T5> WithNone<T>() where T : unmanaged { _desc.AddNone(ComponentType<T>.Value); return this; }
        public QueryEnumerableWithEntity<T1, T2, T3, T4, T5> WithAbsent<T>() where T : unmanaged { _desc.AddAbsent(ComponentType<T>.Value); return this; }
        public QueryEnumerableWithEntity<T1, T2, T3, T4, T5> WithDisabled<T>() where T : unmanaged { var type = ComponentType<T>.Value; ForeachDisabledQuery.AddDisabled(ref _desc, type, QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type || QueryArgInfo<T3>.Type == type || QueryArgInfo<T4>.Type == type || QueryArgInfo<T5>.Type == type); return this; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public QueryEnumerableWithEntity<T1, T2, T3, T4, T5> WithPresent<T>() where T : unmanaged { var type = ComponentType<T>.Value; if (type.IsEnableable && (QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type || QueryArgInfo<T3>.Type == type || QueryArgInfo<T4>.Type == type || QueryArgInfo<T5>.Type == type)) ForeachDisabledQuery.AddPresent(ref _desc, type); else _desc.AddPresent(type); return this; }
        public QueryEnumerableWithEntity<T1, T2, T3, T4, T5> WithChangeFilter<T>() where T : unmanaged { _desc.AddChangeFilter(ComponentType<T>.Value); return this; }
        public QueryEnumerableWithEntity<T1, T2, T3, T4, T5> WithOptions(EntityQueryOptions opts)
        {
            if ((opts & EntityQueryOptions.IgnoreComponentEnabledState) != 0) _desc.Options |= QueryOptions.IgnoreEnabledState;
            if ((opts & EntityQueryOptions.IncludePrefab) != 0) _desc.Options |= QueryOptions.IncludePrefab;
            if ((opts & EntityQueryOptions.IncludeDisabledEntities) != 0) _desc.Options |= QueryOptions.IncludeDisabled;
            return this;
        }
        public QueryEnumerableWithEntity<T1, T2, T3, T4, T5> WithSharedComponentFilter<T>(T value) where T : unmanaged, ISharedComponentData
        {
            ref SystemState s = ref SystemAPI.RequireState();
            Frent.Native.ComponentType ct = ComponentType<T>.Value;
            _desc.AddAll(ct);
            _desc.AddSharedComponentFilter(ct, SharedOps.Intern(s._runtime->World._data, ct, &value));
            return this;
        }
        public readonly Enumerator GetEnumerator()
        {
            ref SystemState s = ref SystemAPI.RequireState();
            s._runtime->CompleteAllJobs();
            return new Enumerator(s._runtime->World._data, WorldOps.GetOrCreateQuery(s._runtime->World._data, _desc), s._lastSystemVersion, s.GlobalSystemVersion);
        }
        public struct Enumerator
        {
            private QueryRowCursor _cursor;
            private int _col1, _col2, _col3, _col4, _col5;
            internal Enumerator(WorldData* w, QueryData* q, uint since, uint ver) { _cursor = new QueryRowCursor(w, q, since, ver); _col1 = _col2 = _col3 = _col4 = _col5 = -1; }
            public bool MoveNext()
            {
                if (!_cursor.MoveNext(out bool moved)) return false;
                if (moved)
                {
                    _col1 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T1>.Type.TypeIndex);
                    _col2 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T2>.Type.TypeIndex);
                    _col3 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T3>.Type.TypeIndex);
                    _col4 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T4>.Type.TypeIndex);
                    _col5 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T5>.Type.TypeIndex);
                    QueryArgInfo<T1>.MarkIfWritten(_cursor.Chunk, _col1, _cursor.Version);
                    QueryArgInfo<T2>.MarkIfWritten(_cursor.Chunk, _col2, _cursor.Version);
                    QueryArgInfo<T3>.MarkIfWritten(_cursor.Chunk, _col3, _cursor.Version);
                    QueryArgInfo<T4>.MarkIfWritten(_cursor.Chunk, _col4, _cursor.Version);
                    QueryArgInfo<T5>.MarkIfWritten(_cursor.Chunk, _col5, _cursor.Version);
                }
                return true;
            }
            public readonly (T1, T2, T3, T4, T5, Entity) Current
            {
                get
                {
                    int idx = ((int*)((byte*)_cursor.Chunk + _cursor.Arch->EntityOffset))[_cursor.Row];
                    var e = new Entity(idx, _cursor.World->Entities[idx].Version);
                    return (
                        QueryArgInfo<T1>.BuildValue(_cursor.Arch, _cursor.Chunk, _col1, _cursor.Row, _cursor.Version),
                        QueryArgInfo<T2>.BuildValue(_cursor.Arch, _cursor.Chunk, _col2, _cursor.Row, _cursor.Version),
                        QueryArgInfo<T3>.BuildValue(_cursor.Arch, _cursor.Chunk, _col3, _cursor.Row, _cursor.Version),
                        QueryArgInfo<T4>.BuildValue(_cursor.Arch, _cursor.Chunk, _col4, _cursor.Row, _cursor.Version),
                        QueryArgInfo<T5>.BuildValue(_cursor.Arch, _cursor.Chunk, _col5, _cursor.Row, _cursor.Version),
                        e);
                }
            }
        }
    }

    public unsafe struct QueryEnumerable<T1, T2, T3, T4, T5, T6>
        where T1 : unmanaged, IQueryTypeParameter
        where T2 : unmanaged, IQueryTypeParameter
        where T3 : unmanaged, IQueryTypeParameter
        where T4 : unmanaged, IQueryTypeParameter
        where T5 : unmanaged, IQueryTypeParameter
        where T6 : unmanaged, IQueryTypeParameter
    {
        internal QueryDesc _desc;
        internal QueryEnumerable(QueryDesc desc) => _desc = desc;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public QueryEnumerable<T1, T2, T3, T4, T5, T6> WithAll<T>() where T : unmanaged { var type = ComponentType<T>.Value; if (!type.IsEnableable || (_desc.DisabledCount | _desc.PresentCount) == 0 || !(QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type || QueryArgInfo<T3>.Type == type || QueryArgInfo<T4>.Type == type || QueryArgInfo<T5>.Type == type || QueryArgInfo<T6>.Type == type) || !ForeachDisabledQuery.HasDisabledOrPresent(in _desc, type.TypeIndex)) _desc.AddAll(type); return this; }
        public QueryEnumerable<T1, T2, T3, T4, T5, T6> WithAny<T>() where T : unmanaged { _desc.AddAny(ComponentType<T>.Value); return this; }
        public QueryEnumerable<T1, T2, T3, T4, T5, T6> WithNone<T>() where T : unmanaged { _desc.AddNone(ComponentType<T>.Value); return this; }
        public QueryEnumerable<T1, T2, T3, T4, T5, T6> WithAbsent<T>() where T : unmanaged { _desc.AddAbsent(ComponentType<T>.Value); return this; }
        public QueryEnumerable<T1, T2, T3, T4, T5, T6> WithDisabled<T>() where T : unmanaged { var type = ComponentType<T>.Value; ForeachDisabledQuery.AddDisabled(ref _desc, type, QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type || QueryArgInfo<T3>.Type == type || QueryArgInfo<T4>.Type == type || QueryArgInfo<T5>.Type == type || QueryArgInfo<T6>.Type == type); return this; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public QueryEnumerable<T1, T2, T3, T4, T5, T6> WithPresent<T>() where T : unmanaged { var type = ComponentType<T>.Value; if (type.IsEnableable && (QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type || QueryArgInfo<T3>.Type == type || QueryArgInfo<T4>.Type == type || QueryArgInfo<T5>.Type == type || QueryArgInfo<T6>.Type == type)) ForeachDisabledQuery.AddPresent(ref _desc, type); else _desc.AddPresent(type); return this; }
        public QueryEnumerable<T1, T2, T3, T4, T5, T6> WithChangeFilter<T>() where T : unmanaged { _desc.AddChangeFilter(ComponentType<T>.Value); return this; }
        public QueryEnumerable<T1, T2, T3, T4, T5, T6> WithOptions(EntityQueryOptions opts)
        {
            if ((opts & EntityQueryOptions.IgnoreComponentEnabledState) != 0) _desc.Options |= QueryOptions.IgnoreEnabledState;
            if ((opts & EntityQueryOptions.IncludePrefab) != 0) _desc.Options |= QueryOptions.IncludePrefab;
            if ((opts & EntityQueryOptions.IncludeDisabledEntities) != 0) _desc.Options |= QueryOptions.IncludeDisabled;
            return this;
        }
        public QueryEnumerable<T1, T2, T3, T4, T5, T6> WithSharedComponentFilter<T>(T value) where T : unmanaged, ISharedComponentData
        {
            ref SystemState s = ref SystemAPI.RequireState();
            Frent.Native.ComponentType ct = ComponentType<T>.Value;
            _desc.AddAll(ct);
            _desc.AddSharedComponentFilter(ct, SharedOps.Intern(s._runtime->World._data, ct, &value));
            return this;
        }
        public readonly QueryEnumerableWithEntity<T1, T2, T3, T4, T5, T6> WithEntityAccess() => new QueryEnumerableWithEntity<T1, T2, T3, T4, T5, T6>(_desc);
        public readonly Enumerator GetEnumerator()
        {
            ref SystemState s = ref SystemAPI.RequireState();
            s._runtime->CompleteAllJobs();
            return new Enumerator(s._runtime->World._data, WorldOps.GetOrCreateQuery(s._runtime->World._data, _desc), s._lastSystemVersion, s.GlobalSystemVersion);
        }
        public struct Enumerator
        {
            private QueryRowCursor _cursor;
            private int _col1, _col2, _col3, _col4, _col5, _col6;
            internal Enumerator(WorldData* w, QueryData* q, uint since, uint ver) { _cursor = new QueryRowCursor(w, q, since, ver); _col1 = _col2 = _col3 = _col4 = _col5 = _col6 = -1; }
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public bool MoveNext()
            {
                if (!_cursor.MoveNext(out bool moved)) return false;
                if (moved)
                {
                    _col1 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T1>.Type.TypeIndex);
                    _col2 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T2>.Type.TypeIndex);
                    _col3 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T3>.Type.TypeIndex);
                    _col4 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T4>.Type.TypeIndex);
                    _col5 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T5>.Type.TypeIndex);
                    _col6 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T6>.Type.TypeIndex);
                    QueryArgInfo<T1>.MarkIfWritten(_cursor.Chunk, _col1, _cursor.Version);
                    QueryArgInfo<T2>.MarkIfWritten(_cursor.Chunk, _col2, _cursor.Version);
                    QueryArgInfo<T3>.MarkIfWritten(_cursor.Chunk, _col3, _cursor.Version);
                    QueryArgInfo<T4>.MarkIfWritten(_cursor.Chunk, _col4, _cursor.Version);
                    QueryArgInfo<T5>.MarkIfWritten(_cursor.Chunk, _col5, _cursor.Version);
                    QueryArgInfo<T6>.MarkIfWritten(_cursor.Chunk, _col6, _cursor.Version);
                }
                return true;
            }
            public readonly (T1, T2, T3, T4, T5, T6) Current => (
                QueryArgInfo<T1>.BuildValue(_cursor.Arch, _cursor.Chunk, _col1, _cursor.Row, _cursor.Version),
                QueryArgInfo<T2>.BuildValue(_cursor.Arch, _cursor.Chunk, _col2, _cursor.Row, _cursor.Version),
                QueryArgInfo<T3>.BuildValue(_cursor.Arch, _cursor.Chunk, _col3, _cursor.Row, _cursor.Version),
                QueryArgInfo<T4>.BuildValue(_cursor.Arch, _cursor.Chunk, _col4, _cursor.Row, _cursor.Version),
                QueryArgInfo<T5>.BuildValue(_cursor.Arch, _cursor.Chunk, _col5, _cursor.Row, _cursor.Version),
                QueryArgInfo<T6>.BuildValue(_cursor.Arch, _cursor.Chunk, _col6, _cursor.Row, _cursor.Version));
        }
    }

    public unsafe struct QueryEnumerableWithEntity<T1, T2, T3, T4, T5, T6>
        where T1 : unmanaged, IQueryTypeParameter
        where T2 : unmanaged, IQueryTypeParameter
        where T3 : unmanaged, IQueryTypeParameter
        where T4 : unmanaged, IQueryTypeParameter
        where T5 : unmanaged, IQueryTypeParameter
        where T6 : unmanaged, IQueryTypeParameter
    {
        internal QueryDesc _desc;
        internal QueryEnumerableWithEntity(QueryDesc desc) => _desc = desc;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public QueryEnumerableWithEntity<T1, T2, T3, T4, T5, T6> WithAll<T>() where T : unmanaged { var type = ComponentType<T>.Value; if (!type.IsEnableable || (_desc.DisabledCount | _desc.PresentCount) == 0 || !(QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type || QueryArgInfo<T3>.Type == type || QueryArgInfo<T4>.Type == type || QueryArgInfo<T5>.Type == type || QueryArgInfo<T6>.Type == type) || !ForeachDisabledQuery.HasDisabledOrPresent(in _desc, type.TypeIndex)) _desc.AddAll(type); return this; }
        public QueryEnumerableWithEntity<T1, T2, T3, T4, T5, T6> WithAny<T>() where T : unmanaged { _desc.AddAny(ComponentType<T>.Value); return this; }
        public QueryEnumerableWithEntity<T1, T2, T3, T4, T5, T6> WithNone<T>() where T : unmanaged { _desc.AddNone(ComponentType<T>.Value); return this; }
        public QueryEnumerableWithEntity<T1, T2, T3, T4, T5, T6> WithAbsent<T>() where T : unmanaged { _desc.AddAbsent(ComponentType<T>.Value); return this; }
        public QueryEnumerableWithEntity<T1, T2, T3, T4, T5, T6> WithDisabled<T>() where T : unmanaged { var type = ComponentType<T>.Value; ForeachDisabledQuery.AddDisabled(ref _desc, type, QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type || QueryArgInfo<T3>.Type == type || QueryArgInfo<T4>.Type == type || QueryArgInfo<T5>.Type == type || QueryArgInfo<T6>.Type == type); return this; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public QueryEnumerableWithEntity<T1, T2, T3, T4, T5, T6> WithPresent<T>() where T : unmanaged { var type = ComponentType<T>.Value; if (type.IsEnableable && (QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type || QueryArgInfo<T3>.Type == type || QueryArgInfo<T4>.Type == type || QueryArgInfo<T5>.Type == type || QueryArgInfo<T6>.Type == type)) ForeachDisabledQuery.AddPresent(ref _desc, type); else _desc.AddPresent(type); return this; }
        public QueryEnumerableWithEntity<T1, T2, T3, T4, T5, T6> WithChangeFilter<T>() where T : unmanaged { _desc.AddChangeFilter(ComponentType<T>.Value); return this; }
        public QueryEnumerableWithEntity<T1, T2, T3, T4, T5, T6> WithOptions(EntityQueryOptions opts)
        {
            if ((opts & EntityQueryOptions.IgnoreComponentEnabledState) != 0) _desc.Options |= QueryOptions.IgnoreEnabledState;
            if ((opts & EntityQueryOptions.IncludePrefab) != 0) _desc.Options |= QueryOptions.IncludePrefab;
            if ((opts & EntityQueryOptions.IncludeDisabledEntities) != 0) _desc.Options |= QueryOptions.IncludeDisabled;
            return this;
        }
        public QueryEnumerableWithEntity<T1, T2, T3, T4, T5, T6> WithSharedComponentFilter<T>(T value) where T : unmanaged, ISharedComponentData
        {
            ref SystemState s = ref SystemAPI.RequireState();
            Frent.Native.ComponentType ct = ComponentType<T>.Value;
            _desc.AddAll(ct);
            _desc.AddSharedComponentFilter(ct, SharedOps.Intern(s._runtime->World._data, ct, &value));
            return this;
        }
        public readonly Enumerator GetEnumerator()
        {
            ref SystemState s = ref SystemAPI.RequireState();
            s._runtime->CompleteAllJobs();
            return new Enumerator(s._runtime->World._data, WorldOps.GetOrCreateQuery(s._runtime->World._data, _desc), s._lastSystemVersion, s.GlobalSystemVersion);
        }
        public struct Enumerator
        {
            private QueryRowCursor _cursor;
            private int _col1, _col2, _col3, _col4, _col5, _col6;
            internal Enumerator(WorldData* w, QueryData* q, uint since, uint ver) { _cursor = new QueryRowCursor(w, q, since, ver); _col1 = _col2 = _col3 = _col4 = _col5 = _col6 = -1; }
            public bool MoveNext()
            {
                if (!_cursor.MoveNext(out bool moved)) return false;
                if (moved)
                {
                    _col1 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T1>.Type.TypeIndex);
                    _col2 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T2>.Type.TypeIndex);
                    _col3 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T3>.Type.TypeIndex);
                    _col4 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T4>.Type.TypeIndex);
                    _col5 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T5>.Type.TypeIndex);
                    _col6 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T6>.Type.TypeIndex);
                    QueryArgInfo<T1>.MarkIfWritten(_cursor.Chunk, _col1, _cursor.Version);
                    QueryArgInfo<T2>.MarkIfWritten(_cursor.Chunk, _col2, _cursor.Version);
                    QueryArgInfo<T3>.MarkIfWritten(_cursor.Chunk, _col3, _cursor.Version);
                    QueryArgInfo<T4>.MarkIfWritten(_cursor.Chunk, _col4, _cursor.Version);
                    QueryArgInfo<T5>.MarkIfWritten(_cursor.Chunk, _col5, _cursor.Version);
                    QueryArgInfo<T6>.MarkIfWritten(_cursor.Chunk, _col6, _cursor.Version);
                }
                return true;
            }
            public readonly (T1, T2, T3, T4, T5, T6, Entity) Current
            {
                get
                {
                    int idx = ((int*)((byte*)_cursor.Chunk + _cursor.Arch->EntityOffset))[_cursor.Row];
                    var e = new Entity(idx, _cursor.World->Entities[idx].Version);
                    return (
                        QueryArgInfo<T1>.BuildValue(_cursor.Arch, _cursor.Chunk, _col1, _cursor.Row, _cursor.Version),
                        QueryArgInfo<T2>.BuildValue(_cursor.Arch, _cursor.Chunk, _col2, _cursor.Row, _cursor.Version),
                        QueryArgInfo<T3>.BuildValue(_cursor.Arch, _cursor.Chunk, _col3, _cursor.Row, _cursor.Version),
                        QueryArgInfo<T4>.BuildValue(_cursor.Arch, _cursor.Chunk, _col4, _cursor.Row, _cursor.Version),
                        QueryArgInfo<T5>.BuildValue(_cursor.Arch, _cursor.Chunk, _col5, _cursor.Row, _cursor.Version),
                        QueryArgInfo<T6>.BuildValue(_cursor.Arch, _cursor.Chunk, _col6, _cursor.Row, _cursor.Version),
                        e);
                }
            }
        }
    }

    public unsafe struct QueryEnumerable<T1, T2, T3, T4, T5, T6, T7>
        where T1 : unmanaged, IQueryTypeParameter
        where T2 : unmanaged, IQueryTypeParameter
        where T3 : unmanaged, IQueryTypeParameter
        where T4 : unmanaged, IQueryTypeParameter
        where T5 : unmanaged, IQueryTypeParameter
        where T6 : unmanaged, IQueryTypeParameter
        where T7 : unmanaged, IQueryTypeParameter
    {
        internal QueryDesc _desc;
        internal QueryEnumerable(QueryDesc desc) => _desc = desc;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public QueryEnumerable<T1, T2, T3, T4, T5, T6, T7> WithAll<T>() where T : unmanaged { var type = ComponentType<T>.Value; if (!type.IsEnableable || (_desc.DisabledCount | _desc.PresentCount) == 0 || !(QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type || QueryArgInfo<T3>.Type == type || QueryArgInfo<T4>.Type == type || QueryArgInfo<T5>.Type == type || QueryArgInfo<T6>.Type == type || QueryArgInfo<T7>.Type == type) || !ForeachDisabledQuery.HasDisabledOrPresent(in _desc, type.TypeIndex)) _desc.AddAll(type); return this; }
        public QueryEnumerable<T1, T2, T3, T4, T5, T6, T7> WithAny<T>() where T : unmanaged { _desc.AddAny(ComponentType<T>.Value); return this; }
        public QueryEnumerable<T1, T2, T3, T4, T5, T6, T7> WithNone<T>() where T : unmanaged { _desc.AddNone(ComponentType<T>.Value); return this; }
        public QueryEnumerable<T1, T2, T3, T4, T5, T6, T7> WithAbsent<T>() where T : unmanaged { _desc.AddAbsent(ComponentType<T>.Value); return this; }
        public QueryEnumerable<T1, T2, T3, T4, T5, T6, T7> WithDisabled<T>() where T : unmanaged { var type = ComponentType<T>.Value; ForeachDisabledQuery.AddDisabled(ref _desc, type, QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type || QueryArgInfo<T3>.Type == type || QueryArgInfo<T4>.Type == type || QueryArgInfo<T5>.Type == type || QueryArgInfo<T6>.Type == type || QueryArgInfo<T7>.Type == type); return this; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public QueryEnumerable<T1, T2, T3, T4, T5, T6, T7> WithPresent<T>() where T : unmanaged { var type = ComponentType<T>.Value; if (type.IsEnableable && (QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type || QueryArgInfo<T3>.Type == type || QueryArgInfo<T4>.Type == type || QueryArgInfo<T5>.Type == type || QueryArgInfo<T6>.Type == type || QueryArgInfo<T7>.Type == type)) ForeachDisabledQuery.AddPresent(ref _desc, type); else _desc.AddPresent(type); return this; }
        public QueryEnumerable<T1, T2, T3, T4, T5, T6, T7> WithChangeFilter<T>() where T : unmanaged { _desc.AddChangeFilter(ComponentType<T>.Value); return this; }
        public QueryEnumerable<T1, T2, T3, T4, T5, T6, T7> WithOptions(EntityQueryOptions opts)
        {
            if ((opts & EntityQueryOptions.IgnoreComponentEnabledState) != 0) _desc.Options |= QueryOptions.IgnoreEnabledState;
            if ((opts & EntityQueryOptions.IncludePrefab) != 0) _desc.Options |= QueryOptions.IncludePrefab;
            if ((opts & EntityQueryOptions.IncludeDisabledEntities) != 0) _desc.Options |= QueryOptions.IncludeDisabled;
            return this;
        }
        public QueryEnumerable<T1, T2, T3, T4, T5, T6, T7> WithSharedComponentFilter<T>(T value) where T : unmanaged, ISharedComponentData
        {
            ref SystemState s = ref SystemAPI.RequireState();
            Frent.Native.ComponentType ct = ComponentType<T>.Value;
            _desc.AddAll(ct);
            _desc.AddSharedComponentFilter(ct, SharedOps.Intern(s._runtime->World._data, ct, &value));
            return this;
        }
        public readonly QueryEnumerableWithEntity<T1, T2, T3, T4, T5, T6, T7> WithEntityAccess() => new QueryEnumerableWithEntity<T1, T2, T3, T4, T5, T6, T7>(_desc);
        public readonly Enumerator GetEnumerator()
        {
            ref SystemState s = ref SystemAPI.RequireState();
            s._runtime->CompleteAllJobs();
            return new Enumerator(s._runtime->World._data, WorldOps.GetOrCreateQuery(s._runtime->World._data, _desc), s._lastSystemVersion, s.GlobalSystemVersion);
        }
        public struct Enumerator
        {
            private QueryRowCursor _cursor;
            private int _col1, _col2, _col3, _col4, _col5, _col6, _col7;
            internal Enumerator(WorldData* w, QueryData* q, uint since, uint ver) { _cursor = new QueryRowCursor(w, q, since, ver); _col1 = _col2 = _col3 = _col4 = _col5 = _col6 = _col7 = -1; }
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public bool MoveNext()
            {
                if (!_cursor.MoveNext(out bool moved)) return false;
                if (moved)
                {
                    _col1 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T1>.Type.TypeIndex);
                    _col2 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T2>.Type.TypeIndex);
                    _col3 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T3>.Type.TypeIndex);
                    _col4 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T4>.Type.TypeIndex);
                    _col5 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T5>.Type.TypeIndex);
                    _col6 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T6>.Type.TypeIndex);
                    _col7 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T7>.Type.TypeIndex);
                    QueryArgInfo<T1>.MarkIfWritten(_cursor.Chunk, _col1, _cursor.Version);
                    QueryArgInfo<T2>.MarkIfWritten(_cursor.Chunk, _col2, _cursor.Version);
                    QueryArgInfo<T3>.MarkIfWritten(_cursor.Chunk, _col3, _cursor.Version);
                    QueryArgInfo<T4>.MarkIfWritten(_cursor.Chunk, _col4, _cursor.Version);
                    QueryArgInfo<T5>.MarkIfWritten(_cursor.Chunk, _col5, _cursor.Version);
                    QueryArgInfo<T6>.MarkIfWritten(_cursor.Chunk, _col6, _cursor.Version);
                    QueryArgInfo<T7>.MarkIfWritten(_cursor.Chunk, _col7, _cursor.Version);
                }
                return true;
            }
            public readonly (T1, T2, T3, T4, T5, T6, T7) Current => (
                QueryArgInfo<T1>.BuildValue(_cursor.Arch, _cursor.Chunk, _col1, _cursor.Row, _cursor.Version),
                QueryArgInfo<T2>.BuildValue(_cursor.Arch, _cursor.Chunk, _col2, _cursor.Row, _cursor.Version),
                QueryArgInfo<T3>.BuildValue(_cursor.Arch, _cursor.Chunk, _col3, _cursor.Row, _cursor.Version),
                QueryArgInfo<T4>.BuildValue(_cursor.Arch, _cursor.Chunk, _col4, _cursor.Row, _cursor.Version),
                QueryArgInfo<T5>.BuildValue(_cursor.Arch, _cursor.Chunk, _col5, _cursor.Row, _cursor.Version),
                QueryArgInfo<T6>.BuildValue(_cursor.Arch, _cursor.Chunk, _col6, _cursor.Row, _cursor.Version),
                QueryArgInfo<T7>.BuildValue(_cursor.Arch, _cursor.Chunk, _col7, _cursor.Row, _cursor.Version));
        }
    }

    public unsafe struct QueryEnumerableWithEntity<T1, T2, T3, T4, T5, T6, T7>
        where T1 : unmanaged, IQueryTypeParameter
        where T2 : unmanaged, IQueryTypeParameter
        where T3 : unmanaged, IQueryTypeParameter
        where T4 : unmanaged, IQueryTypeParameter
        where T5 : unmanaged, IQueryTypeParameter
        where T6 : unmanaged, IQueryTypeParameter
        where T7 : unmanaged, IQueryTypeParameter
    {
        internal QueryDesc _desc;
        internal QueryEnumerableWithEntity(QueryDesc desc) => _desc = desc;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public QueryEnumerableWithEntity<T1, T2, T3, T4, T5, T6, T7> WithAll<T>() where T : unmanaged { var type = ComponentType<T>.Value; if (!type.IsEnableable || (_desc.DisabledCount | _desc.PresentCount) == 0 || !(QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type || QueryArgInfo<T3>.Type == type || QueryArgInfo<T4>.Type == type || QueryArgInfo<T5>.Type == type || QueryArgInfo<T6>.Type == type || QueryArgInfo<T7>.Type == type) || !ForeachDisabledQuery.HasDisabledOrPresent(in _desc, type.TypeIndex)) _desc.AddAll(type); return this; }
        public QueryEnumerableWithEntity<T1, T2, T3, T4, T5, T6, T7> WithAny<T>() where T : unmanaged { _desc.AddAny(ComponentType<T>.Value); return this; }
        public QueryEnumerableWithEntity<T1, T2, T3, T4, T5, T6, T7> WithNone<T>() where T : unmanaged { _desc.AddNone(ComponentType<T>.Value); return this; }
        public QueryEnumerableWithEntity<T1, T2, T3, T4, T5, T6, T7> WithAbsent<T>() where T : unmanaged { _desc.AddAbsent(ComponentType<T>.Value); return this; }
        public QueryEnumerableWithEntity<T1, T2, T3, T4, T5, T6, T7> WithDisabled<T>() where T : unmanaged { var type = ComponentType<T>.Value; ForeachDisabledQuery.AddDisabled(ref _desc, type, QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type || QueryArgInfo<T3>.Type == type || QueryArgInfo<T4>.Type == type || QueryArgInfo<T5>.Type == type || QueryArgInfo<T6>.Type == type || QueryArgInfo<T7>.Type == type); return this; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public QueryEnumerableWithEntity<T1, T2, T3, T4, T5, T6, T7> WithPresent<T>() where T : unmanaged { var type = ComponentType<T>.Value; if (type.IsEnableable && (QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type || QueryArgInfo<T3>.Type == type || QueryArgInfo<T4>.Type == type || QueryArgInfo<T5>.Type == type || QueryArgInfo<T6>.Type == type || QueryArgInfo<T7>.Type == type)) ForeachDisabledQuery.AddPresent(ref _desc, type); else _desc.AddPresent(type); return this; }
        public QueryEnumerableWithEntity<T1, T2, T3, T4, T5, T6, T7> WithChangeFilter<T>() where T : unmanaged { _desc.AddChangeFilter(ComponentType<T>.Value); return this; }
        public QueryEnumerableWithEntity<T1, T2, T3, T4, T5, T6, T7> WithOptions(EntityQueryOptions opts)
        {
            if ((opts & EntityQueryOptions.IgnoreComponentEnabledState) != 0) _desc.Options |= QueryOptions.IgnoreEnabledState;
            if ((opts & EntityQueryOptions.IncludePrefab) != 0) _desc.Options |= QueryOptions.IncludePrefab;
            if ((opts & EntityQueryOptions.IncludeDisabledEntities) != 0) _desc.Options |= QueryOptions.IncludeDisabled;
            return this;
        }
        public QueryEnumerableWithEntity<T1, T2, T3, T4, T5, T6, T7> WithSharedComponentFilter<T>(T value) where T : unmanaged, ISharedComponentData
        {
            ref SystemState s = ref SystemAPI.RequireState();
            Frent.Native.ComponentType ct = ComponentType<T>.Value;
            _desc.AddAll(ct);
            _desc.AddSharedComponentFilter(ct, SharedOps.Intern(s._runtime->World._data, ct, &value));
            return this;
        }
        public readonly Enumerator GetEnumerator()
        {
            ref SystemState s = ref SystemAPI.RequireState();
            s._runtime->CompleteAllJobs();
            return new Enumerator(s._runtime->World._data, WorldOps.GetOrCreateQuery(s._runtime->World._data, _desc), s._lastSystemVersion, s.GlobalSystemVersion);
        }
        public struct Enumerator
        {
            private QueryRowCursor _cursor;
            private int _col1, _col2, _col3, _col4, _col5, _col6, _col7;
            internal Enumerator(WorldData* w, QueryData* q, uint since, uint ver) { _cursor = new QueryRowCursor(w, q, since, ver); _col1 = _col2 = _col3 = _col4 = _col5 = _col6 = _col7 = -1; }
            public bool MoveNext()
            {
                if (!_cursor.MoveNext(out bool moved)) return false;
                if (moved)
                {
                    _col1 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T1>.Type.TypeIndex);
                    _col2 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T2>.Type.TypeIndex);
                    _col3 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T3>.Type.TypeIndex);
                    _col4 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T4>.Type.TypeIndex);
                    _col5 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T5>.Type.TypeIndex);
                    _col6 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T6>.Type.TypeIndex);
                    _col7 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T7>.Type.TypeIndex);
                    QueryArgInfo<T1>.MarkIfWritten(_cursor.Chunk, _col1, _cursor.Version);
                    QueryArgInfo<T2>.MarkIfWritten(_cursor.Chunk, _col2, _cursor.Version);
                    QueryArgInfo<T3>.MarkIfWritten(_cursor.Chunk, _col3, _cursor.Version);
                    QueryArgInfo<T4>.MarkIfWritten(_cursor.Chunk, _col4, _cursor.Version);
                    QueryArgInfo<T5>.MarkIfWritten(_cursor.Chunk, _col5, _cursor.Version);
                    QueryArgInfo<T6>.MarkIfWritten(_cursor.Chunk, _col6, _cursor.Version);
                    QueryArgInfo<T7>.MarkIfWritten(_cursor.Chunk, _col7, _cursor.Version);
                }
                return true;
            }
            public readonly (T1, T2, T3, T4, T5, T6, T7, Entity) Current
            {
                get
                {
                    int idx = ((int*)((byte*)_cursor.Chunk + _cursor.Arch->EntityOffset))[_cursor.Row];
                    var e = new Entity(idx, _cursor.World->Entities[idx].Version);
                    return (
                        QueryArgInfo<T1>.BuildValue(_cursor.Arch, _cursor.Chunk, _col1, _cursor.Row, _cursor.Version),
                        QueryArgInfo<T2>.BuildValue(_cursor.Arch, _cursor.Chunk, _col2, _cursor.Row, _cursor.Version),
                        QueryArgInfo<T3>.BuildValue(_cursor.Arch, _cursor.Chunk, _col3, _cursor.Row, _cursor.Version),
                        QueryArgInfo<T4>.BuildValue(_cursor.Arch, _cursor.Chunk, _col4, _cursor.Row, _cursor.Version),
                        QueryArgInfo<T5>.BuildValue(_cursor.Arch, _cursor.Chunk, _col5, _cursor.Row, _cursor.Version),
                        QueryArgInfo<T6>.BuildValue(_cursor.Arch, _cursor.Chunk, _col6, _cursor.Row, _cursor.Version),
                        QueryArgInfo<T7>.BuildValue(_cursor.Arch, _cursor.Chunk, _col7, _cursor.Row, _cursor.Version),
                        e);
                }
            }
        }
    }

    public static unsafe partial class SystemAPI
    {
        public static QueryEnumerable<T1, T2, T3, T4> Query<T1, T2, T3, T4>()
            where T1 : unmanaged, IQueryTypeParameter
            where T2 : unmanaged, IQueryTypeParameter
            where T3 : unmanaged, IQueryTypeParameter
            where T4 : unmanaged, IQueryTypeParameter
        {
            var d = default(QueryDesc);
            d.AddAll(QueryArgInfo<T1>.Type);
            d.AddAll(QueryArgInfo<T2>.Type);
            d.AddAll(QueryArgInfo<T3>.Type);
            d.AddAll(QueryArgInfo<T4>.Type);
            return new QueryEnumerable<T1, T2, T3, T4>(d);
        }

        public static QueryEnumerable<T1, T2, T3, T4, T5> Query<T1, T2, T3, T4, T5>()
            where T1 : unmanaged, IQueryTypeParameter
            where T2 : unmanaged, IQueryTypeParameter
            where T3 : unmanaged, IQueryTypeParameter
            where T4 : unmanaged, IQueryTypeParameter
            where T5 : unmanaged, IQueryTypeParameter
        {
            var d = default(QueryDesc);
            d.AddAll(QueryArgInfo<T1>.Type);
            d.AddAll(QueryArgInfo<T2>.Type);
            d.AddAll(QueryArgInfo<T3>.Type);
            d.AddAll(QueryArgInfo<T4>.Type);
            d.AddAll(QueryArgInfo<T5>.Type);
            return new QueryEnumerable<T1, T2, T3, T4, T5>(d);
        }

        public static QueryEnumerable<T1, T2, T3, T4, T5, T6> Query<T1, T2, T3, T4, T5, T6>()
            where T1 : unmanaged, IQueryTypeParameter
            where T2 : unmanaged, IQueryTypeParameter
            where T3 : unmanaged, IQueryTypeParameter
            where T4 : unmanaged, IQueryTypeParameter
            where T5 : unmanaged, IQueryTypeParameter
            where T6 : unmanaged, IQueryTypeParameter
        {
            var d = default(QueryDesc);
            d.AddAll(QueryArgInfo<T1>.Type);
            d.AddAll(QueryArgInfo<T2>.Type);
            d.AddAll(QueryArgInfo<T3>.Type);
            d.AddAll(QueryArgInfo<T4>.Type);
            d.AddAll(QueryArgInfo<T5>.Type);
            d.AddAll(QueryArgInfo<T6>.Type);
            return new QueryEnumerable<T1, T2, T3, T4, T5, T6>(d);
        }

        public static QueryEnumerable<T1, T2, T3, T4, T5, T6, T7> Query<T1, T2, T3, T4, T5, T6, T7>()
            where T1 : unmanaged, IQueryTypeParameter
            where T2 : unmanaged, IQueryTypeParameter
            where T3 : unmanaged, IQueryTypeParameter
            where T4 : unmanaged, IQueryTypeParameter
            where T5 : unmanaged, IQueryTypeParameter
            where T6 : unmanaged, IQueryTypeParameter
            where T7 : unmanaged, IQueryTypeParameter
        {
            var d = default(QueryDesc);
            d.AddAll(QueryArgInfo<T1>.Type);
            d.AddAll(QueryArgInfo<T2>.Type);
            d.AddAll(QueryArgInfo<T3>.Type);
            d.AddAll(QueryArgInfo<T4>.Type);
            d.AddAll(QueryArgInfo<T5>.Type);
            d.AddAll(QueryArgInfo<T6>.Type);
            d.AddAll(QueryArgInfo<T7>.Type);
            return new QueryEnumerable<T1, T2, T3, T4, T5, T6, T7>(d);
        }
    }
}
