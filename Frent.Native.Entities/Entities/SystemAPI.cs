using System;
using System.Runtime.CompilerServices;
using Frent.Native;
using Unity.Burst.Intrinsics;
using Unity.Core;

namespace Unity.Entities
{
    public unsafe struct SystemAPIQueryBuilder
    {
        internal QueryDesc _desc;

        public SystemAPIQueryBuilder WithAll<T>() where T : unmanaged { _desc.AddAll(ComponentType<T>.Value); return this; }
        public SystemAPIQueryBuilder WithAll<T1, T2>() where T1 : unmanaged where T2 : unmanaged
        { _desc.AddAll(ComponentType<T1>.Value); _desc.AddAll(ComponentType<T2>.Value); return this; }
        public SystemAPIQueryBuilder WithAll<T1, T2, T3>() where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged
        { _desc.AddAll(ComponentType<T1>.Value); _desc.AddAll(ComponentType<T2>.Value); _desc.AddAll(ComponentType<T3>.Value); return this; }
        public SystemAPIQueryBuilder WithAllRW<T>() where T : unmanaged { _desc.AddAll(ComponentType<T>.Value); return this; }
        public SystemAPIQueryBuilder WithAny<T>() where T : unmanaged { _desc.AddAny(ComponentType<T>.Value); return this; }
        public SystemAPIQueryBuilder WithNone<T>() where T : unmanaged { _desc.AddNone(ComponentType<T>.Value); return this; }
        public SystemAPIQueryBuilder WithAbsent<T>() where T : unmanaged { _desc.AddAbsent(ComponentType<T>.Value); return this; }
        public SystemAPIQueryBuilder WithDisabled<T>() where T : unmanaged { _desc.AddDisabled(ComponentType<T>.Value); return this; }
        public SystemAPIQueryBuilder WithPresent<T>() where T : unmanaged { _desc.AddPresent(ComponentType<T>.Value); return this; }
        public SystemAPIQueryBuilder WithAllChunkComponent<T>() where T : unmanaged, IComponentData { _desc.AddAll(ChunkComponentType<T>.Value); return this; }
        public SystemAPIQueryBuilder WithNoneChunkComponent<T>() where T : unmanaged, IComponentData { _desc.AddNone(ChunkComponentType<T>.Value); return this; }
        public SystemAPIQueryBuilder WithAbsentChunkComponent<T>() where T : unmanaged, IComponentData { _desc.AddAbsent(ChunkComponentType<T>.Value); return this; }
        public SystemAPIQueryBuilder WithOptions(EntityQueryOptions options)
        {
            QueryOptions opts = _desc.Options;
            if ((options & EntityQueryOptions.IgnoreComponentEnabledState) != 0) opts |= QueryOptions.IgnoreEnabledState;
            if ((options & EntityQueryOptions.IncludePrefab) != 0) opts |= QueryOptions.IncludePrefab;
            if ((options & EntityQueryOptions.IncludeDisabledEntities) != 0) opts |= QueryOptions.IncludeDisabled;
            _desc.Options = opts;
            return this;
        }

        public readonly EntityQuery Build()
        {
            ref SystemState s = ref SystemAPI.RequireState();
            return s.GetEntityQuery(in _desc);
        }
    }

    internal static unsafe class QueryArgInfo<T> where T : unmanaged, IQueryTypeParameter
    {
        public static readonly Frent.Native.ComponentType Type = Resolve(out IsReadOnly, out IsRefRO, out IsRefRW, out IsEnabledRO, out IsEnabledRW, out IsBuffer);
        public static readonly bool IsReadOnly;
        public static readonly bool IsRefRO;
        public static readonly bool IsRefRW;
        public static readonly bool IsEnabledRO;
        public static readonly bool IsEnabledRW;
        public static readonly bool IsBuffer;

        private static Frent.Native.ComponentType Resolve(out bool ro, out bool refRo, out bool refRw, out bool enRo, out bool enRw, out bool buf)
        {
            ro = false; refRo = false; refRw = false; enRo = false; enRw = false; buf = false;
            Type t = typeof(T);
            if (t.IsGenericType)
            {
                Type def = t.GetGenericTypeDefinition();
                Type arg = t.GetGenericArguments()[0];
                if (def == typeof(RefRO<>)) { ro = true; refRo = true; return Frent.Native.ComponentType.FromType(arg); }
                if (def == typeof(RefRW<>)) { refRw = true; return Frent.Native.ComponentType.FromType(arg); }
                if (def == typeof(EnabledRefRO<>)) { ro = true; enRo = true; return Frent.Native.ComponentType.FromType(arg); }
                if (def == typeof(EnabledRefRW<>)) { enRw = true; return Frent.Native.ComponentType.FromType(arg); }
                if (def == typeof(DynamicBuffer<>)) { buf = true; return Frent.Native.ComponentType.FromType(arg); }
            }
            return Frent.Native.ComponentType.FromType(t);
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct RawEnabledRO { public ulong* Words; public int Row; }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct RawEnabledRW { public ulong* Words; public int* Disabled; public uint* VerPtr; public uint Ver; public int Row; }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct RawBuffer { public BufferHeader* Header; public WorldData* World; public int Stride; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static T BuildValue(ArchetypeData* a, ChunkHeader* c, int col, int row, uint version)
        {
            if (default(T) is IRefQueryParam)
            {
                nint addr = (nint)((byte*)c + a->Offsets[col] + (long)row * a->Sizes[col]);
                return Unsafe.As<nint, T>(ref addr);
            }
            if (IsEnabledRO)
            {
                int slot = a->EnableSlot[col];
                var raw = new RawEnabledRO { Words = EnableOps.BitsOf(a, c, slot), Row = row };
                return Unsafe.As<RawEnabledRO, T>(ref raw);
            }
            if (IsEnabledRW)
            {
                int slot = a->EnableSlot[col];
                var raw = new RawEnabledRW
                {
                    Words = EnableOps.BitsOf(a, c, slot),
                    Disabled = EnableOps.Counts(a, c) + slot,
                    VerPtr = (uint*)((byte*)c + ChunkHeader.VersionsOffset) + col,
                    Ver = version,
                    Row = row
                };
                return Unsafe.As<RawEnabledRW, T>(ref raw);
            }
            if (IsBuffer)
            {
                int stride = a->Sizes[col];
                var raw = new RawBuffer
                {
                    Header = (BufferHeader*)((byte*)c + a->Offsets[col] + (long)row * stride),
                    World = a->World,
                    Stride = stride
                };
                return Unsafe.As<RawBuffer, T>(ref raw);
            }
            return *(T*)((byte*)c + a->Offsets[col] + (long)row * a->Sizes[col]);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static T BuildFromPtr(byte* p, ArchetypeData* a, ChunkHeader* c, int col, int row, uint version)
        {
            if (default(T) is IRefQueryParam)
            {
                nint addr = (nint)p;
                return Unsafe.As<nint, T>(ref addr);
            }
            if (IsEnabledRO)
            {
                int slot = a->EnableSlot[col];
                var raw = new RawEnabledRO { Words = EnableOps.BitsOf(a, c, slot), Row = row };
                return Unsafe.As<RawEnabledRO, T>(ref raw);
            }
            if (IsEnabledRW)
            {
                int slot = a->EnableSlot[col];
                var raw = new RawEnabledRW
                {
                    Words = EnableOps.BitsOf(a, c, slot),
                    Disabled = EnableOps.Counts(a, c) + slot,
                    VerPtr = (uint*)((byte*)c + ChunkHeader.VersionsOffset) + col,
                    Ver = version,
                    Row = row
                };
                return Unsafe.As<RawEnabledRW, T>(ref raw);
            }
            if (IsBuffer)
            {
                int stride = a->Sizes[col];
                var raw = new RawBuffer
                {
                    Header = (BufferHeader*)p,
                    World = a->World,
                    Stride = stride
                };
                return Unsafe.As<RawBuffer, T>(ref raw);
            }
            return *(T*)p;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void MarkIfWritten(ChunkHeader* c, int col, uint version)
        {
            if (!IsReadOnly && col >= 0)
                ((uint*)((byte*)c + ChunkHeader.VersionsOffset))[col] = version;
        }
    }

    internal static class ForeachDisabledQuery
    {
        private static Frent.Native.ComponentType TypeAt(int index)
            => ComponentType.FromTypeIndex(new TypeIndex { Value = index }).Native;

        internal static bool HasDisabledOrPresent(in QueryDesc desc, int typeIndex)
        {
            for (int i = 0; i < desc.DisabledCount; i++)
                if (desc.GetDisabled(i) == typeIndex) return true;
            for (int i = 0; i < desc.PresentCount; i++)
                if (desc.GetPresent(i) == typeIndex) return true;
            return false;
        }

        internal static void AddPresent(ref QueryDesc desc, Frent.Native.ComponentType type)
        {
            for (int i = 0; i < desc.AllCount; i++)
                if (desc.GetAll(i) == type.TypeIndex)
                {
                    var next = WithoutAll(in desc, type.TypeIndex);
                    next.AddPresent(type);
                    desc = next;
                    return;
                }
            desc.AddPresent(type);
        }

        internal static void AddDisabled(ref QueryDesc desc, Frent.Native.ComponentType type, bool iterable)
        {
            if (iterable && type.IsEnableable)
                for (int i = 0; i < desc.AllCount; i++)
                    if (desc.GetAll(i) == type.TypeIndex)
                    {
                        var next = WithoutAll(in desc, type.TypeIndex);
                        next.AddDisabled(type);
                        desc = next;
                        return;
                    }
            desc.AddDisabled(type);
        }

        private static QueryDesc WithoutAll(in QueryDesc source, int removed)
        {
            var result = new QueryDesc { Options = source.Options };
            for (int i = 0; i < source.AllCount; i++)
                if (source.GetAll(i) != removed) result.AddAll(TypeAt(source.GetAll(i)));
            for (int i = 0; i < source.NoneCount; i++) result.AddNone(TypeAt(source.GetNone(i)));
            for (int i = 0; i < source.AbsentCount; i++) result.AddAbsent(TypeAt(source.GetAbsent(i)));
            for (int i = 0; i < source.AnyCount; i++) result.AddAny(TypeAt(source.GetAny(i)));
            for (int i = 0; i < source.DisabledCount; i++) result.AddDisabled(TypeAt(source.GetDisabled(i)));
            for (int i = 0; i < source.PresentCount; i++) result.AddPresent(TypeAt(source.GetPresent(i)));
            for (int i = 0; i < source.ChangeFilterCount; i++) result.AddChangeFilter(TypeAt(source.GetChangeFilter(i)));
            for (int i = 0; i < source.SharedFilterCount; i++)
                result.AddSharedComponentFilter(TypeAt(source.GetSharedFilterType(i)), source.GetSharedFilterValue(i));
            if (source.OrderFilter != 0) result.SetOrderVersionFilter();
            return result;
        }
    }

    internal unsafe struct QueryRowCursor
    {
        public WorldData* World;
        public QueryData* Query;
        public ArchetypeData* Arch;
        public ChunkHeader* Chunk;
        public int Row;
        public int EndRow;
        public uint Version;
        private int _ai;
        private int _ci;
        private int _pos;
        private int _physCount;
        private bool _hasFilter;
        private bool _masked;
        private FilterScratch _scratch;

        public QueryRowCursor(WorldData* world, QueryData* query, uint since, uint version)
        {
            World = world;
            Query = query;
            Version = version;
            WorldOps.UpdateMatches(world, query);
            Arch = null;
            Chunk = null;
            Row = 0;
            EndRow = 0;
            _ai = -1;
            _ci = 0;
            _pos = 0;
            _physCount = 0;
            _hasFilter = false;
            _masked = false;
            _scratch = default;
            _since = since;
        }

        private readonly uint _since;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool MoveNext(out bool movedChunk)
        {
            movedChunk = false;
            int next = Row + 1;
            if (next < EndRow)
            {
                Row = next;
                return true;
            }
            return MoveNextSlow(out movedChunk);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal bool MoveNextSlow(out bool movedChunk)
        {
            movedChunk = false;
            if (_masked)
            {
                fixed (FilterScratch* fs = &_scratch)
                {
                    if (EnableOps.NextRun(fs->Mask, ref _pos, _physCount, out int a, out int b))
                    {
                        Row = a;
                        EndRow = b;
                        return true;
                    }
                }
            }
            while (true)
            {
                while (_ai < 0 || _ci >= Arch->ChunkCount)
                {
                    _ai++;
                    if (_ai >= Query->MatchCount) return false;
                    Arch = Query->Matches[_ai];
                    _ci = 0;
                    _hasFilter = WorldOps.HasFilter(Query, Arch);
                    if (_hasFilter)
                    {
                        fixed (FilterScratch* fs = &_scratch)
                            EnableOps.Resolve(Query, Arch, &fs->Filter, _since);
                    }
                }
                Chunk = Arch->Chunks[_ci++];
                _physCount = Chunk->Count;
                if (_physCount == 0) continue;
                if (!_hasFilter)
                {
                    _masked = false;
                    Row = 0;
                    EndRow = _physCount;
                    movedChunk = true;
                    return true;
                }
                fixed (FilterScratch* fs = &_scratch)
                {
                    int r = EnableOps.Evaluate(&fs->Filter, Arch, Chunk, fs->Mask);
                    if (r == 0) continue;
                    if (r < 0)
                    {
                        _masked = false;
                        Row = 0;
                        EndRow = _physCount;
                        movedChunk = true;
                        return true;
                    }
                    _masked = true;
                    _pos = 0;
                    if (EnableOps.NextRun(fs->Mask, ref _pos, _physCount, out int a, out int b))
                    {
                        Row = a;
                        EndRow = b;
                        movedChunk = true;
                        return true;
                    }
                }
            }
        }
    }

    public unsafe struct QueryEnumerable<T1> where T1 : unmanaged, IQueryTypeParameter
    {
        internal QueryDesc _desc;
        internal bool _withEntity;

        internal QueryEnumerable(QueryDesc desc, bool withEntity) { _desc = desc; _withEntity = withEntity; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public QueryEnumerable<T1> WithAll<T>() where T : unmanaged { var type = ComponentType<T>.Value; if (!type.IsEnableable || (_desc.DisabledCount | _desc.PresentCount) == 0 || !(QueryArgInfo<T1>.Type == type) || !ForeachDisabledQuery.HasDisabledOrPresent(in _desc, type.TypeIndex)) _desc.AddAll(type); return this; }
        public QueryEnumerable<T1> WithAny<T>() where T : unmanaged { _desc.AddAny(ComponentType<T>.Value); return this; }
        public QueryEnumerable<T1> WithNone<T>() where T : unmanaged { _desc.AddNone(ComponentType<T>.Value); return this; }
        public QueryEnumerable<T1> WithAbsent<T>() where T : unmanaged { _desc.AddAbsent(ComponentType<T>.Value); return this; }
        public QueryEnumerable<T1> WithDisabled<T>() where T : unmanaged { var type = ComponentType<T>.Value; ForeachDisabledQuery.AddDisabled(ref _desc, type, QueryArgInfo<T1>.Type == type); return this; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public QueryEnumerable<T1> WithPresent<T>() where T : unmanaged { var type = ComponentType<T>.Value; if (type.IsEnableable && (QueryArgInfo<T1>.Type == type)) ForeachDisabledQuery.AddPresent(ref _desc, type); else _desc.AddPresent(type); return this; }
        public QueryEnumerable<T1> WithChangeFilter<T>() where T : unmanaged { _desc.AddChangeFilter(ComponentType<T>.Value); return this; }
        public QueryEnumerable<T1> WithOptions(EntityQueryOptions opts)
        {
            if ((opts & EntityQueryOptions.IgnoreComponentEnabledState) != 0) _desc.Options |= QueryOptions.IgnoreEnabledState;
            if ((opts & EntityQueryOptions.IncludePrefab) != 0) _desc.Options |= QueryOptions.IncludePrefab;
            if ((opts & EntityQueryOptions.IncludeDisabledEntities) != 0) _desc.Options |= QueryOptions.IncludeDisabled;
            return this;
        }
        public QueryEnumerable<T1> WithSharedComponentFilter<T>(T value) where T : unmanaged, ISharedComponentData
        {
            ref SystemState s = ref SystemAPI.RequireState();
            Frent.Native.ComponentType ct = ComponentType<T>.Value;
            _desc.AddAll(ct);
            _desc.AddSharedComponentFilter(ct, SharedOps.Intern(s._runtime->World._data, ct, &value));
            return this;
        }

        public readonly QueryEnumerableWithEntity<T1> WithEntityAccess() => new QueryEnumerableWithEntity<T1>(_desc);

        public readonly Enumerator GetEnumerator()
        {
            ref SystemState s = ref SystemAPI.RequireState();
            s._runtime->CompleteAllJobs();
            QueryData* q = WorldOps.GetOrCreateQuery(s._runtime->World._data, _desc);
            return new Enumerator(s._runtime->World._data, q, s._lastSystemVersion, s.GlobalSystemVersion);
        }

        public struct Enumerator
        {
            private QueryRowCursor _cursor;
            private int _col1;
            private int _rem;
            private nint _stride1;
            private byte* _base1;
            private byte* _ptr1;
            internal Enumerator(WorldData* w, QueryData* q, uint since, uint ver)
            {
                _cursor = new QueryRowCursor(w, q, since, ver);
                _col1 = -1;
                _rem = 0;
                _stride1 = 0;
                _base1 = null;
                _ptr1 = null;
            }
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public bool MoveNext()
            {
                if (--_rem > 0)
                {
                    if (!(default(T1) is IRefQueryParam)) _cursor.Row++;
                    _ptr1 += _stride1;
                    return true;
                }
                return MoveNextSlow();
            }
            [MethodImpl(MethodImplOptions.NoInlining)]
            private bool MoveNextSlow()
            {
                _cursor.Row = _cursor.EndRow - 1;
                if (!_cursor.MoveNextSlow(out bool moved)) return false;
                if (moved)
                {
                    _col1 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T1>.Type.TypeIndex);
                    _base1 = (byte*)_cursor.Chunk + _cursor.Arch->Offsets[_col1];
                    _stride1 = _cursor.Arch->Sizes[_col1];
                    QueryArgInfo<T1>.MarkIfWritten(_cursor.Chunk, _col1, _cursor.Version);
                }
                _ptr1 = _base1 + (nint)_cursor.Row * _stride1;
                _rem = _cursor.EndRow - _cursor.Row;
                return true;
            }
            public readonly T1 Current
            {
                [MethodImpl(MethodImplOptions.AggressiveInlining)]
                get => QueryArgInfo<T1>.BuildFromPtr(_ptr1, _cursor.Arch, _cursor.Chunk, _col1, _cursor.Row, _cursor.Version);
            }
        }
    }

    public unsafe struct QueryEnumerableWithEntity<T1> where T1 : unmanaged, IQueryTypeParameter
    {
        internal QueryDesc _desc;
        internal QueryEnumerableWithEntity(QueryDesc desc) => _desc = desc;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public QueryEnumerableWithEntity<T1> WithAll<T>() where T : unmanaged { var type = ComponentType<T>.Value; if (!type.IsEnableable || (_desc.DisabledCount | _desc.PresentCount) == 0 || !(QueryArgInfo<T1>.Type == type) || !ForeachDisabledQuery.HasDisabledOrPresent(in _desc, type.TypeIndex)) _desc.AddAll(type); return this; }
        public QueryEnumerableWithEntity<T1> WithAny<T>() where T : unmanaged { _desc.AddAny(ComponentType<T>.Value); return this; }
        public QueryEnumerableWithEntity<T1> WithNone<T>() where T : unmanaged { _desc.AddNone(ComponentType<T>.Value); return this; }
        public QueryEnumerableWithEntity<T1> WithAbsent<T>() where T : unmanaged { _desc.AddAbsent(ComponentType<T>.Value); return this; }
        public QueryEnumerableWithEntity<T1> WithDisabled<T>() where T : unmanaged { var type = ComponentType<T>.Value; ForeachDisabledQuery.AddDisabled(ref _desc, type, QueryArgInfo<T1>.Type == type); return this; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public QueryEnumerableWithEntity<T1> WithPresent<T>() where T : unmanaged { var type = ComponentType<T>.Value; if (type.IsEnableable && (QueryArgInfo<T1>.Type == type)) ForeachDisabledQuery.AddPresent(ref _desc, type); else _desc.AddPresent(type); return this; }
        public QueryEnumerableWithEntity<T1> WithChangeFilter<T>() where T : unmanaged { _desc.AddChangeFilter(ComponentType<T>.Value); return this; }
        public QueryEnumerableWithEntity<T1> WithOptions(EntityQueryOptions opts)
        {
            if ((opts & EntityQueryOptions.IgnoreComponentEnabledState) != 0) _desc.Options |= QueryOptions.IgnoreEnabledState;
            if ((opts & EntityQueryOptions.IncludePrefab) != 0) _desc.Options |= QueryOptions.IncludePrefab;
            if ((opts & EntityQueryOptions.IncludeDisabledEntities) != 0) _desc.Options |= QueryOptions.IncludeDisabled;
            return this;
        }
        public QueryEnumerableWithEntity<T1> WithSharedComponentFilter<T>(T value) where T : unmanaged, ISharedComponentData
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
            private int _col1;
            internal Enumerator(WorldData* w, QueryData* q, uint since, uint ver) { _cursor = new QueryRowCursor(w, q, since, ver); _col1 = -1; }
            public bool MoveNext()
            {
                if (!_cursor.MoveNext(out bool moved)) return false;
                if (moved)
                {
                    _col1 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T1>.Type.TypeIndex);
                    QueryArgInfo<T1>.MarkIfWritten(_cursor.Chunk, _col1, _cursor.Version);
                }
                return true;
            }
            public readonly (T1, Entity) Current
            {
                get
                {
                    int idx = ((int*)((byte*)_cursor.Chunk + _cursor.Arch->EntityOffset))[_cursor.Row];
                    var e = new Entity(idx, _cursor.World->Entities[idx].Version);
                    return (QueryArgInfo<T1>.BuildValue(_cursor.Arch, _cursor.Chunk, _col1, _cursor.Row, _cursor.Version), e);
                }
            }
        }
    }

    public unsafe struct QueryEnumerable<T1, T2>
        where T1 : unmanaged, IQueryTypeParameter
        where T2 : unmanaged, IQueryTypeParameter
    {
        internal QueryDesc _desc;
        internal QueryEnumerable(QueryDesc desc) => _desc = desc;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public QueryEnumerable<T1, T2> WithAll<T>() where T : unmanaged { var type = ComponentType<T>.Value; if (!type.IsEnableable || (_desc.DisabledCount | _desc.PresentCount) == 0 || !(QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type) || !ForeachDisabledQuery.HasDisabledOrPresent(in _desc, type.TypeIndex)) _desc.AddAll(type); return this; }
        public QueryEnumerable<T1, T2> WithAny<T>() where T : unmanaged { _desc.AddAny(ComponentType<T>.Value); return this; }
        public QueryEnumerable<T1, T2> WithNone<T>() where T : unmanaged { _desc.AddNone(ComponentType<T>.Value); return this; }
        public QueryEnumerable<T1, T2> WithAbsent<T>() where T : unmanaged { _desc.AddAbsent(ComponentType<T>.Value); return this; }
        public QueryEnumerable<T1, T2> WithDisabled<T>() where T : unmanaged { var type = ComponentType<T>.Value; ForeachDisabledQuery.AddDisabled(ref _desc, type, QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type); return this; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public QueryEnumerable<T1, T2> WithPresent<T>() where T : unmanaged { var type = ComponentType<T>.Value; if (type.IsEnableable && (QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type)) ForeachDisabledQuery.AddPresent(ref _desc, type); else _desc.AddPresent(type); return this; }
        public QueryEnumerable<T1, T2> WithChangeFilter<T>() where T : unmanaged { _desc.AddChangeFilter(ComponentType<T>.Value); return this; }
        public QueryEnumerable<T1, T2> WithOptions(EntityQueryOptions opts)
        {
            if ((opts & EntityQueryOptions.IgnoreComponentEnabledState) != 0) _desc.Options |= QueryOptions.IgnoreEnabledState;
            if ((opts & EntityQueryOptions.IncludePrefab) != 0) _desc.Options |= QueryOptions.IncludePrefab;
            if ((opts & EntityQueryOptions.IncludeDisabledEntities) != 0) _desc.Options |= QueryOptions.IncludeDisabled;
            return this;
        }
        public QueryEnumerable<T1, T2> WithSharedComponentFilter<T>(T value) where T : unmanaged, ISharedComponentData
        {
            ref SystemState s = ref SystemAPI.RequireState();
            Frent.Native.ComponentType ct = ComponentType<T>.Value;
            _desc.AddAll(ct);
            _desc.AddSharedComponentFilter(ct, SharedOps.Intern(s._runtime->World._data, ct, &value));
            return this;
        }
        public readonly QueryEnumerableWithEntity<T1, T2> WithEntityAccess() => new QueryEnumerableWithEntity<T1, T2>(_desc);
        public readonly Enumerator GetEnumerator()
        {
            ref SystemState s = ref SystemAPI.RequireState();
            s._runtime->CompleteAllJobs();
            return new Enumerator(s._runtime->World._data, WorldOps.GetOrCreateQuery(s._runtime->World._data, _desc), s._lastSystemVersion, s.GlobalSystemVersion);
        }
        public struct Enumerator
        {
            private QueryRowCursor _cursor;
            private int _col1, _col2;
            private int _rem;
            private nint _stride1, _stride2;
            private byte* _base1, _base2;
            private byte* _ptr1, _ptr2;
            internal Enumerator(WorldData* w, QueryData* q, uint since, uint ver)
            {
                _cursor = new QueryRowCursor(w, q, since, ver);
                _col1 = _col2 = -1;
                _rem = 0;
                _stride1 = _stride2 = 0;
                _base1 = _base2 = _ptr1 = _ptr2 = null;
            }
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public bool MoveNext()
            {
                if (--_rem > 0)
                {
                    if (!(default(T1) is IRefQueryParam && default(T2) is IRefQueryParam)) _cursor.Row++;
                    _ptr1 += _stride1;
                    _ptr2 += _stride2;
                    return true;
                }
                return MoveNextSlow();
            }
            [MethodImpl(MethodImplOptions.NoInlining)]
            private bool MoveNextSlow()
            {
                _cursor.Row = _cursor.EndRow - 1;
                if (!_cursor.MoveNextSlow(out bool moved)) return false;
                if (moved)
                {
                    ArchetypeData* a = _cursor.Arch;
                    byte* ch = (byte*)_cursor.Chunk;
                    _col1 = WorldOps.ColumnOf(a, QueryArgInfo<T1>.Type.TypeIndex);
                    _col2 = WorldOps.ColumnOf(a, QueryArgInfo<T2>.Type.TypeIndex);
                    _base1 = ch + a->Offsets[_col1];
                    _base2 = ch + a->Offsets[_col2];
                    _stride1 = a->Sizes[_col1];
                    _stride2 = a->Sizes[_col2];
                    QueryArgInfo<T1>.MarkIfWritten(_cursor.Chunk, _col1, _cursor.Version);
                    QueryArgInfo<T2>.MarkIfWritten(_cursor.Chunk, _col2, _cursor.Version);
                }
                nint r = _cursor.Row;
                _ptr1 = _base1 + r * _stride1;
                _ptr2 = _base2 + r * _stride2;
                _rem = _cursor.EndRow - _cursor.Row;
                return true;
            }
            public readonly (T1, T2) Current
            {
                [MethodImpl(MethodImplOptions.AggressiveInlining)]
                get => (
                    QueryArgInfo<T1>.BuildFromPtr(_ptr1, _cursor.Arch, _cursor.Chunk, _col1, _cursor.Row, _cursor.Version),
                    QueryArgInfo<T2>.BuildFromPtr(_ptr2, _cursor.Arch, _cursor.Chunk, _col2, _cursor.Row, _cursor.Version));
            }
        }
    }

    public unsafe struct QueryEnumerableWithEntity<T1, T2>
        where T1 : unmanaged, IQueryTypeParameter
        where T2 : unmanaged, IQueryTypeParameter
    {
        internal QueryDesc _desc;
        internal QueryEnumerableWithEntity(QueryDesc desc) => _desc = desc;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public QueryEnumerableWithEntity<T1, T2> WithAll<T>() where T : unmanaged { var type = ComponentType<T>.Value; if (!type.IsEnableable || (_desc.DisabledCount | _desc.PresentCount) == 0 || !(QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type) || !ForeachDisabledQuery.HasDisabledOrPresent(in _desc, type.TypeIndex)) _desc.AddAll(type); return this; }
        public QueryEnumerableWithEntity<T1, T2> WithAny<T>() where T : unmanaged { _desc.AddAny(ComponentType<T>.Value); return this; }
        public QueryEnumerableWithEntity<T1, T2> WithNone<T>() where T : unmanaged { _desc.AddNone(ComponentType<T>.Value); return this; }
        public QueryEnumerableWithEntity<T1, T2> WithAbsent<T>() where T : unmanaged { _desc.AddAbsent(ComponentType<T>.Value); return this; }
        public QueryEnumerableWithEntity<T1, T2> WithDisabled<T>() where T : unmanaged { var type = ComponentType<T>.Value; ForeachDisabledQuery.AddDisabled(ref _desc, type, QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type); return this; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public QueryEnumerableWithEntity<T1, T2> WithPresent<T>() where T : unmanaged { var type = ComponentType<T>.Value; if (type.IsEnableable && (QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type)) ForeachDisabledQuery.AddPresent(ref _desc, type); else _desc.AddPresent(type); return this; }
        public QueryEnumerableWithEntity<T1, T2> WithChangeFilter<T>() where T : unmanaged { _desc.AddChangeFilter(ComponentType<T>.Value); return this; }
        public QueryEnumerableWithEntity<T1, T2> WithOptions(EntityQueryOptions opts)
        {
            if ((opts & EntityQueryOptions.IgnoreComponentEnabledState) != 0) _desc.Options |= QueryOptions.IgnoreEnabledState;
            if ((opts & EntityQueryOptions.IncludePrefab) != 0) _desc.Options |= QueryOptions.IncludePrefab;
            if ((opts & EntityQueryOptions.IncludeDisabledEntities) != 0) _desc.Options |= QueryOptions.IncludeDisabled;
            return this;
        }
        public QueryEnumerableWithEntity<T1, T2> WithSharedComponentFilter<T>(T value) where T : unmanaged, ISharedComponentData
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
            private int _col1, _col2;
            internal Enumerator(WorldData* w, QueryData* q, uint since, uint ver) { _cursor = new QueryRowCursor(w, q, since, ver); _col1 = _col2 = -1; }
            public bool MoveNext()
            {
                if (!_cursor.MoveNext(out bool moved)) return false;
                if (moved)
                {
                    _col1 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T1>.Type.TypeIndex);
                    _col2 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T2>.Type.TypeIndex);
                    QueryArgInfo<T1>.MarkIfWritten(_cursor.Chunk, _col1, _cursor.Version);
                    QueryArgInfo<T2>.MarkIfWritten(_cursor.Chunk, _col2, _cursor.Version);
                }
                return true;
            }
            public readonly (T1, T2, Entity) Current
            {
                get
                {
                    int idx = ((int*)((byte*)_cursor.Chunk + _cursor.Arch->EntityOffset))[_cursor.Row];
                    var e = new Entity(idx, _cursor.World->Entities[idx].Version);
                    return (
                        QueryArgInfo<T1>.BuildValue(_cursor.Arch, _cursor.Chunk, _col1, _cursor.Row, _cursor.Version),
                        QueryArgInfo<T2>.BuildValue(_cursor.Arch, _cursor.Chunk, _col2, _cursor.Row, _cursor.Version),
                        e);
                }
            }
        }
    }

    public unsafe struct QueryEnumerable<T1, T2, T3>
        where T1 : unmanaged, IQueryTypeParameter
        where T2 : unmanaged, IQueryTypeParameter
        where T3 : unmanaged, IQueryTypeParameter
    {
        internal QueryDesc _desc;
        internal QueryEnumerable(QueryDesc desc) => _desc = desc;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public QueryEnumerable<T1, T2, T3> WithAll<T>() where T : unmanaged { var type = ComponentType<T>.Value; if (!type.IsEnableable || (_desc.DisabledCount | _desc.PresentCount) == 0 || !(QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type || QueryArgInfo<T3>.Type == type) || !ForeachDisabledQuery.HasDisabledOrPresent(in _desc, type.TypeIndex)) _desc.AddAll(type); return this; }
        public QueryEnumerable<T1, T2, T3> WithAny<T>() where T : unmanaged { _desc.AddAny(ComponentType<T>.Value); return this; }
        public QueryEnumerable<T1, T2, T3> WithNone<T>() where T : unmanaged { _desc.AddNone(ComponentType<T>.Value); return this; }
        public QueryEnumerable<T1, T2, T3> WithAbsent<T>() where T : unmanaged { _desc.AddAbsent(ComponentType<T>.Value); return this; }
        public QueryEnumerable<T1, T2, T3> WithDisabled<T>() where T : unmanaged { var type = ComponentType<T>.Value; ForeachDisabledQuery.AddDisabled(ref _desc, type, QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type || QueryArgInfo<T3>.Type == type); return this; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public QueryEnumerable<T1, T2, T3> WithPresent<T>() where T : unmanaged { var type = ComponentType<T>.Value; if (type.IsEnableable && (QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type || QueryArgInfo<T3>.Type == type)) ForeachDisabledQuery.AddPresent(ref _desc, type); else _desc.AddPresent(type); return this; }
        public QueryEnumerable<T1, T2, T3> WithChangeFilter<T>() where T : unmanaged { _desc.AddChangeFilter(ComponentType<T>.Value); return this; }
        public QueryEnumerable<T1, T2, T3> WithOptions(EntityQueryOptions opts)
        {
            if ((opts & EntityQueryOptions.IgnoreComponentEnabledState) != 0) _desc.Options |= QueryOptions.IgnoreEnabledState;
            if ((opts & EntityQueryOptions.IncludePrefab) != 0) _desc.Options |= QueryOptions.IncludePrefab;
            if ((opts & EntityQueryOptions.IncludeDisabledEntities) != 0) _desc.Options |= QueryOptions.IncludeDisabled;
            return this;
        }
        public QueryEnumerable<T1, T2, T3> WithSharedComponentFilter<T>(T value) where T : unmanaged, ISharedComponentData
        {
            ref SystemState s = ref SystemAPI.RequireState();
            Frent.Native.ComponentType ct = ComponentType<T>.Value;
            _desc.AddAll(ct);
            _desc.AddSharedComponentFilter(ct, SharedOps.Intern(s._runtime->World._data, ct, &value));
            return this;
        }
        public readonly QueryEnumerableWithEntity<T1, T2, T3> WithEntityAccess() => new QueryEnumerableWithEntity<T1, T2, T3>(_desc);
        public readonly Enumerator GetEnumerator()
        {
            ref SystemState s = ref SystemAPI.RequireState();
            s._runtime->CompleteAllJobs();
            return new Enumerator(s._runtime->World._data, WorldOps.GetOrCreateQuery(s._runtime->World._data, _desc), s._lastSystemVersion, s.GlobalSystemVersion);
        }
        public struct Enumerator
        {
            private QueryRowCursor _cursor;
            private int _col1, _col2, _col3;
            private int _rem;
            private nint _stride1, _stride2, _stride3;
            private byte* _base1, _base2, _base3;
            private byte* _ptr1, _ptr2, _ptr3;
            internal Enumerator(WorldData* w, QueryData* q, uint since, uint ver)
            {
                _cursor = new QueryRowCursor(w, q, since, ver);
                _col1 = _col2 = _col3 = -1;
                _rem = 0;
                _stride1 = _stride2 = _stride3 = 0;
                _base1 = _base2 = _base3 = _ptr1 = _ptr2 = _ptr3 = null;
            }
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public bool MoveNext()
            {
                if (--_rem > 0)
                {
                    if (!(default(T1) is IRefQueryParam && default(T2) is IRefQueryParam && default(T3) is IRefQueryParam)) _cursor.Row++;
                    _ptr1 += _stride1;
                    _ptr2 += _stride2;
                    _ptr3 += _stride3;
                    return true;
                }
                return MoveNextSlow();
            }
            [MethodImpl(MethodImplOptions.NoInlining)]
            private bool MoveNextSlow()
            {
                _cursor.Row = _cursor.EndRow - 1;
                if (!_cursor.MoveNextSlow(out bool moved)) return false;
                if (moved)
                {
                    ArchetypeData* a = _cursor.Arch;
                    byte* ch = (byte*)_cursor.Chunk;
                    _col1 = WorldOps.ColumnOf(a, QueryArgInfo<T1>.Type.TypeIndex);
                    _col2 = WorldOps.ColumnOf(a, QueryArgInfo<T2>.Type.TypeIndex);
                    _col3 = WorldOps.ColumnOf(a, QueryArgInfo<T3>.Type.TypeIndex);
                    _base1 = ch + a->Offsets[_col1];
                    _base2 = ch + a->Offsets[_col2];
                    _base3 = ch + a->Offsets[_col3];
                    _stride1 = a->Sizes[_col1];
                    _stride2 = a->Sizes[_col2];
                    _stride3 = a->Sizes[_col3];
                    QueryArgInfo<T1>.MarkIfWritten(_cursor.Chunk, _col1, _cursor.Version);
                    QueryArgInfo<T2>.MarkIfWritten(_cursor.Chunk, _col2, _cursor.Version);
                    QueryArgInfo<T3>.MarkIfWritten(_cursor.Chunk, _col3, _cursor.Version);
                }
                nint r = _cursor.Row;
                _ptr1 = _base1 + r * _stride1;
                _ptr2 = _base2 + r * _stride2;
                _ptr3 = _base3 + r * _stride3;
                _rem = _cursor.EndRow - _cursor.Row;
                return true;
            }
            public readonly (T1, T2, T3) Current
            {
                [MethodImpl(MethodImplOptions.AggressiveInlining)]
                get => (
                    QueryArgInfo<T1>.BuildFromPtr(_ptr1, _cursor.Arch, _cursor.Chunk, _col1, _cursor.Row, _cursor.Version),
                    QueryArgInfo<T2>.BuildFromPtr(_ptr2, _cursor.Arch, _cursor.Chunk, _col2, _cursor.Row, _cursor.Version),
                    QueryArgInfo<T3>.BuildFromPtr(_ptr3, _cursor.Arch, _cursor.Chunk, _col3, _cursor.Row, _cursor.Version));
            }
        }
    }

    public unsafe struct QueryEnumerableWithEntity<T1, T2, T3>
        where T1 : unmanaged, IQueryTypeParameter
        where T2 : unmanaged, IQueryTypeParameter
        where T3 : unmanaged, IQueryTypeParameter
    {
        internal QueryDesc _desc;
        internal QueryEnumerableWithEntity(QueryDesc desc) => _desc = desc;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public QueryEnumerableWithEntity<T1, T2, T3> WithAll<T>() where T : unmanaged { var type = ComponentType<T>.Value; if (!type.IsEnableable || (_desc.DisabledCount | _desc.PresentCount) == 0 || !(QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type || QueryArgInfo<T3>.Type == type) || !ForeachDisabledQuery.HasDisabledOrPresent(in _desc, type.TypeIndex)) _desc.AddAll(type); return this; }
        public QueryEnumerableWithEntity<T1, T2, T3> WithAny<T>() where T : unmanaged { _desc.AddAny(ComponentType<T>.Value); return this; }
        public QueryEnumerableWithEntity<T1, T2, T3> WithNone<T>() where T : unmanaged { _desc.AddNone(ComponentType<T>.Value); return this; }
        public QueryEnumerableWithEntity<T1, T2, T3> WithAbsent<T>() where T : unmanaged { _desc.AddAbsent(ComponentType<T>.Value); return this; }
        public QueryEnumerableWithEntity<T1, T2, T3> WithDisabled<T>() where T : unmanaged { var type = ComponentType<T>.Value; ForeachDisabledQuery.AddDisabled(ref _desc, type, QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type || QueryArgInfo<T3>.Type == type); return this; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public QueryEnumerableWithEntity<T1, T2, T3> WithPresent<T>() where T : unmanaged { var type = ComponentType<T>.Value; if (type.IsEnableable && (QueryArgInfo<T1>.Type == type || QueryArgInfo<T2>.Type == type || QueryArgInfo<T3>.Type == type)) ForeachDisabledQuery.AddPresent(ref _desc, type); else _desc.AddPresent(type); return this; }
        public QueryEnumerableWithEntity<T1, T2, T3> WithChangeFilter<T>() where T : unmanaged { _desc.AddChangeFilter(ComponentType<T>.Value); return this; }
        public QueryEnumerableWithEntity<T1, T2, T3> WithOptions(EntityQueryOptions opts)
        {
            if ((opts & EntityQueryOptions.IgnoreComponentEnabledState) != 0) _desc.Options |= QueryOptions.IgnoreEnabledState;
            if ((opts & EntityQueryOptions.IncludePrefab) != 0) _desc.Options |= QueryOptions.IncludePrefab;
            if ((opts & EntityQueryOptions.IncludeDisabledEntities) != 0) _desc.Options |= QueryOptions.IncludeDisabled;
            return this;
        }
        public QueryEnumerableWithEntity<T1, T2, T3> WithSharedComponentFilter<T>(T value) where T : unmanaged, ISharedComponentData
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
            private int _col1, _col2, _col3;
            internal Enumerator(WorldData* w, QueryData* q, uint since, uint ver) { _cursor = new QueryRowCursor(w, q, since, ver); _col1 = _col2 = _col3 = -1; }
            public bool MoveNext()
            {
                if (!_cursor.MoveNext(out bool moved)) return false;
                if (moved)
                {
                    _col1 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T1>.Type.TypeIndex);
                    _col2 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T2>.Type.TypeIndex);
                    _col3 = WorldOps.ColumnOf(_cursor.Arch, QueryArgInfo<T3>.Type.TypeIndex);
                    QueryArgInfo<T1>.MarkIfWritten(_cursor.Chunk, _col1, _cursor.Version);
                    QueryArgInfo<T2>.MarkIfWritten(_cursor.Chunk, _col2, _cursor.Version);
                    QueryArgInfo<T3>.MarkIfWritten(_cursor.Chunk, _col3, _cursor.Version);
                }
                return true;
            }
            public readonly (T1, T2, T3, Entity) Current
            {
                get
                {
                    int idx = ((int*)((byte*)_cursor.Chunk + _cursor.Arch->EntityOffset))[_cursor.Row];
                    var e = new Entity(idx, _cursor.World->Entities[idx].Version);
                    return (
                        QueryArgInfo<T1>.BuildValue(_cursor.Arch, _cursor.Chunk, _col1, _cursor.Row, _cursor.Version),
                        QueryArgInfo<T2>.BuildValue(_cursor.Arch, _cursor.Chunk, _col2, _cursor.Row, _cursor.Version),
                        QueryArgInfo<T3>.BuildValue(_cursor.Arch, _cursor.Chunk, _col3, _cursor.Row, _cursor.Version),
                        e);
                }
            }
        }
    }

    public static unsafe partial class SystemAPI
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static ref SystemState RequireState()
        {
            SystemState* ptr = SystemStateContext.Current;
            if (ptr == null)
                throw new InvalidOperationException("SystemAPI requires an active ISystem OnCreate/OnUpdate/OnDestroy context.");
            return ref *ptr;
        }

        public static ref readonly TimeData Time => ref RequireState()._runtime->Time;

        public static SystemAPIQueryBuilder QueryBuilder() => default;

        public static QueryEnumerable<T1> Query<T1>()
            where T1 : unmanaged, IQueryTypeParameter
        {
            var d = default(QueryDesc);
            d.AddAll(QueryArgInfo<T1>.Type);
            return new QueryEnumerable<T1>(d, false);
        }

        public static QueryEnumerable<T1, T2> Query<T1, T2>()
            where T1 : unmanaged, IQueryTypeParameter
            where T2 : unmanaged, IQueryTypeParameter
        {
            var d = default(QueryDesc);
            d.AddAll(QueryArgInfo<T1>.Type);
            d.AddAll(QueryArgInfo<T2>.Type);
            return new QueryEnumerable<T1, T2>(d);
        }

        public static QueryEnumerable<T1, T2, T3> Query<T1, T2, T3>()
            where T1 : unmanaged, IQueryTypeParameter
            where T2 : unmanaged, IQueryTypeParameter
            where T3 : unmanaged, IQueryTypeParameter
        {
            var d = default(QueryDesc);
            d.AddAll(QueryArgInfo<T1>.Type);
            d.AddAll(QueryArgInfo<T2>.Type);
            d.AddAll(QueryArgInfo<T3>.Type);
            return new QueryEnumerable<T1, T2, T3>(d);
        }

        public static bool HasSingleton<T>() where T : unmanaged, IComponentData
            => RequireState()._runtime->World.HasSingleton<T>();
        public static T GetSingleton<T>() where T : unmanaged, IComponentData
            => RequireState()._runtime->World.GetSingleton<T>();
        public static RefRW<T> GetSingletonRW<T>() where T : unmanaged, IComponentData
        {
            ref SystemState s = ref RequireState();
            ref T r = ref s._runtime->World.GetSingletonRW<T>();
            return new RefRW<T>((T*)Unsafe.AsPointer(ref r));
        }
        public static bool TryGetSingleton<T>(out T value) where T : unmanaged, IComponentData
            => RequireState()._runtime->World.TryGetSingleton(out value);
        public static void SetSingleton<T>(T value) where T : unmanaged, IComponentData
            => RequireState()._runtime->World.SetSingleton(in value);
        public static Entity GetSingletonEntity<T>() where T : unmanaged, IComponentData
            => Entity.FromNative(RequireState()._runtime->World.GetSingletonEntity<T>());
        public static bool TryGetSingletonEntity<T>(out Entity entity) where T : unmanaged, IComponentData
        {
            bool ok = RequireState()._runtime->World.TryGetSingletonEntity<T>(out Frent.Native.Entity ne);
            entity = Entity.FromNative(ne);
            return ok;
        }
        public static DynamicBuffer<T> GetSingletonBuffer<T>(bool isReadOnly = false) where T : unmanaged, IBufferElementData
            => new DynamicBuffer<T>(RequireState()._runtime->World.GetSingletonBuffer<T>(isReadOnly));
        public static bool TryGetSingletonBuffer<T>(out DynamicBuffer<T> buffer, bool isReadOnly = false) where T : unmanaged, IBufferElementData
        {
            bool ok = RequireState()._runtime->World.TryGetSingletonBuffer<T>(out Frent.Native.DynamicBuffer<T> nb, isReadOnly);
            buffer = new DynamicBuffer<T>(nb);
            return ok;
        }

        public static ComponentLookup<T> GetComponentLookup<T>(bool isReadOnly = false) where T : unmanaged, IComponentData
            => RequireState().GetComponentLookup<T>(isReadOnly);
        public static BufferLookup<T> GetBufferLookup<T>(bool isReadOnly = false) where T : unmanaged, IBufferElementData
            => RequireState().GetBufferLookup<T>(isReadOnly);
        public static ComponentTypeHandle<T> GetComponentTypeHandle<T>(bool isReadOnly = false) where T : unmanaged
            => RequireState().GetComponentTypeHandle<T>(isReadOnly);
        public static BufferTypeHandle<T> GetBufferTypeHandle<T>(bool isReadOnly = false) where T : unmanaged, IBufferElementData
            => RequireState().GetBufferTypeHandle<T>(isReadOnly);
        public static EntityTypeHandle GetEntityTypeHandle() => RequireState().GetEntityTypeHandle();
        public static SharedComponentTypeHandle<T> GetSharedComponentTypeHandle<T>() where T : unmanaged, ISharedComponentData
            => RequireState().GetSharedComponentTypeHandle<T>();
        public static EntityStorageInfoLookup GetEntityStorageInfoLookup() => RequireState().GetEntityStorageInfoLookup();

        public static T GetComponent<T>(Entity entity) where T : unmanaged, IComponentData
            => RequireState().EntityManager.GetComponentData<T>(entity);
        public static RefRO<T> GetComponentRO<T>(Entity entity) where T : unmanaged, IComponentData
            => RequireState().GetComponentLookup<T>(true).GetRefRO(entity);
        public static RefRW<T> GetComponentRW<T>(Entity entity) where T : unmanaged, IComponentData
            => RequireState().GetComponentLookup<T>(false).GetRefRW(entity);
        public static bool TryGetComponent<T>(Entity entity, out T value) where T : unmanaged, IComponentData
            => RequireState().GetComponentLookup<T>(true).TryGetComponent(entity, out value);
        public static void SetComponent<T>(Entity entity, T value) where T : unmanaged, IComponentData
            => RequireState().EntityManager.SetComponentData(entity, value);
        public static bool HasComponent<T>(Entity entity) where T : unmanaged
            => RequireState().EntityManager.HasComponent<T>(entity);
        public static bool IsComponentEnabled<T>(Entity entity) where T : unmanaged, IEnableableComponent
            => RequireState().EntityManager.IsComponentEnabled<T>(entity);
        public static void SetComponentEnabled<T>(Entity entity, bool value) where T : unmanaged, IEnableableComponent
            => RequireState().EntityManager.SetComponentEnabled<T>(entity, value);
        public static DynamicBuffer<T> GetBuffer<T>(Entity entity, bool isReadOnly = false) where T : unmanaged, IBufferElementData
            => RequireState().EntityManager.GetBuffer<T>(entity, isReadOnly);
        public static bool HasBuffer<T>(Entity entity) where T : unmanaged, IBufferElementData
            => RequireState().EntityManager.HasBuffer<T>(entity);
        public static bool Exists(Entity entity) => RequireState().EntityManager.Exists(entity);
    }
}
