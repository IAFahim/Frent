using System;
using System.Runtime.CompilerServices;

namespace Frent.Native
{
    /// <summary>Options of a <see cref="QueryDesc"/>.</summary>
    [Flags]
    public enum QueryOptions
    {
        /// <summary>Default: enableable components count only while enabled.</summary>
        Default = 0,
        /// <summary>
        /// Ignore the enabled state of enableable components: With and WithAny types match when present, Without types
        /// exclude when present (enabled or not), WithDisabled behaves like WithPresent.
        /// </summary>
        IgnoreEnabledState = 1,
        /// <summary>
        /// Match entities that carry the <see cref="Prefab"/> tag too. Without it a query leaves prefabs out, unless one of its
        /// type lists names <see cref="Prefab"/>.
        /// </summary>
        IncludePrefab = 2,
        /// <summary>Match entities that carry the disabled tag too when the world configures one.</summary>
        IncludeDisabled = 4,
    }

    /// <summary>
    /// Blittable description of a query: up to <see cref="MaxTypes"/> component types in each of the All, None, Any,
    /// Disabled and Present lists. An entity matches when it has every All type, no None type, and (if Any is non-empty)
    /// at least one Any type; every Disabled and Present type must be present too. For an enableable type
    /// (<see cref="IEnableableComponent"/>) "has" means "has it enabled": All and Any types must be enabled, a None type
    /// matches when absent or disabled, a Disabled type must be present and disabled, a Present type may be either.
    /// <see cref="QueryOptions.IgnoreEnabledState"/> turns the enabled state off for the whole query.
    /// <para>
    /// ChangeFilter types filter whole chunks: a chunk passes when the column of at least one of them was changed after the
    /// version the <see cref="NativeQuery"/> handle carries (<see cref="NativeQuery.WithChangeVersion"/>). A ChangeFilter type
    /// does not have to be in another list; a chunk whose archetype lacks every ChangeFilter type never passes.
    /// </para>
    /// </summary>
    public unsafe partial struct QueryDesc
    {
        /// <summary>Capacity of each type list.</summary>
        public const int MaxTypes = 16;

        private fixed int _all[MaxTypes];
        private fixed int _none[MaxTypes];
        private fixed int _absent[MaxTypes];
        private fixed int _any[MaxTypes];
        private fixed int _disabled[MaxTypes];
        private fixed int _present[MaxTypes];
        private fixed int _change[MaxTypes];
        private int _changeCount;
        private int _allCount;
        private int _noneCount;
        private int _absentCount;
        private int _anyCount;
        private int _disabledCount;
        private int _presentCount;
        private byte _orderFilter;
        private QueryOptions _options;
        // shared component value filters (Query.SharedComponents.cs); fields stay in this declaration for a defined layout
        private fixed int _sharedFilterType[MaxSharedFilters];
        private fixed int _sharedFilterValue[MaxSharedFilters];
        private int _sharedFilterCount;

        /// <summary>Query options (enabled-state handling).</summary>
        public QueryOptions Options { readonly get => _options; set => _options = value; }
        /// <summary>Number of types that must be present and disabled.</summary>
        public readonly int DisabledCount => _disabledCount;
        /// <summary>Number of types that must be present, enabled or not.</summary>
        public readonly int PresentCount => _presentCount;
        /// <summary>Type index of the i-th "present and disabled" type.</summary>
        public readonly int GetDisabled(int i) => _disabled[i];
        /// <summary>Type index of the i-th "present, any state" type.</summary>
        public readonly int GetPresent(int i) => _present[i];
        /// <summary>Adds a type that must be present and disabled (an enableable type).</summary>
        public void AddDisabled(ComponentType type) { Check(type, _disabledCount); _disabled[_disabledCount++] = type.TypeIndex; }
        /// <summary>Adds a type that must be present, whether enabled or not.</summary>
        public void AddPresent(ComponentType type) { Check(type, _presentCount); _present[_presentCount++] = type.TypeIndex; }
        /// <summary>Returns a copy with a "present and disabled" type added.</summary>
        public readonly QueryDesc WithDisabled(ComponentType type) { var c = this; c.AddDisabled(type); return c; }
        /// <summary>Returns a copy with a "present, any state" type added.</summary>
        public readonly QueryDesc WithPresent(ComponentType type) { var c = this; c.AddPresent(type); return c; }
        /// <summary>Number of change-filter types.</summary>
        public readonly int ChangeFilterCount => _changeCount;
        /// <summary>Type index of the i-th change-filter type.</summary>
        public readonly int GetChangeFilter(int i) => _change[i];
        /// <summary>Adds a change-filter type: only chunks whose column of it changed after the handle's change version pass.</summary>
        public void AddChangeFilter(ComponentType type) { Check(type, _changeCount); _change[_changeCount++] = type.TypeIndex; }
        /// <summary>Number of structurally absent types.</summary>
        public readonly int AbsentCount => _absentCount;
        /// <summary>True when chunks must also pass the order-version filter.</summary>
        public readonly byte OrderFilter => _orderFilter;
        /// <summary>Type index of the i-th structurally absent type.</summary>
        public readonly int GetAbsent(int i) => _absent[i];
        /// <summary>Adds a structurally absent component type (excludes archetypes even if enableable).</summary>
        public void AddAbsent(ComponentType type) { Check(type, _absentCount); _absent[_absentCount++] = type.TypeIndex; }
        /// <summary>Returns a copy with a structurally absent type added.</summary>
        public readonly QueryDesc WithAbsent(ComponentType type) { var c = this; c.AddAbsent(type); return c; }
        /// <summary>Enables order-version chunk filtering against the query handle's change version.</summary>
        public void SetOrderVersionFilter() => _orderFilter = 1;
        /// <summary>Returns a copy with the order-version filter enabled.</summary>
        public readonly QueryDesc WithOrderVersionFilter() { var c = this; c._orderFilter = 1; return c; }
        /// <summary>Returns a copy with a change-filter type added.</summary>
        public readonly QueryDesc WithChangeFilter(ComponentType type) { var c = this; c.AddChangeFilter(type); return c; }
        /// <summary>Returns a copy with options set.</summary>
        public readonly QueryDesc WithOptions(QueryOptions options) { var c = this; c._options = options; return c; }

        /// <summary>Number of required types.</summary>
        public readonly int AllCount => _allCount;
        /// <summary>Number of excluded types.</summary>
        public readonly int NoneCount => _noneCount;
        /// <summary>Number of "at least one of" types.</summary>
        public readonly int AnyCount => _anyCount;

        /// <summary>Type index of the i-th required type.</summary>
        public readonly int GetAll(int i) => _all[i];
        /// <summary>Type index of the i-th excluded type.</summary>
        public readonly int GetNone(int i) => _none[i];
        /// <summary>Type index of the i-th "any" type.</summary>
        public readonly int GetAny(int i) => _any[i];

        /// <summary>Adds a required component type.</summary>
        public void AddAll(ComponentType type) { Check(type, _allCount); _all[_allCount++] = type.TypeIndex; }
        /// <summary>Adds an excluded component type.</summary>
        public void AddNone(ComponentType type) { Check(type, _noneCount); _none[_noneCount++] = type.TypeIndex; }
        /// <summary>Adds an "at least one of" component type.</summary>
        public void AddAny(ComponentType type) { Check(type, _anyCount); _any[_anyCount++] = type.TypeIndex; }

        /// <summary>Returns a copy with a required type added.</summary>
        public readonly QueryDesc WithAll(ComponentType type) { var c = this; c.AddAll(type); return c; }
        /// <summary>Returns a copy with an excluded type added.</summary>
        public readonly QueryDesc WithNone(ComponentType type) { var c = this; c.AddNone(type); return c; }
        /// <summary>Returns a copy with an "any" type added.</summary>
        public readonly QueryDesc WithAny(ComponentType type) { var c = this; c.AddAny(type); return c; }

        private static void Check(ComponentType type, int count)
        {
            if (type.TypeIndex <= 0) throw new ArgumentException("Invalid component type.");
            if (count >= MaxTypes) throw new InvalidOperationException("QueryDesc list is full (16 types).");
        }

        internal void Normalize()
        {
            fixed (int* a = _all) _allCount = SortUnique(a, _allCount);
            fixed (int* a = _none) _noneCount = SortUnique(a, _noneCount);
            fixed (int* a = _absent) _absentCount = SortUnique(a, _absentCount);
            fixed (int* a = _any) _anyCount = SortUnique(a, _anyCount);
            fixed (int* a = _disabled) _disabledCount = SortUnique(a, _disabledCount);
            fixed (int* a = _present) _presentCount = SortUnique(a, _presentCount);
            fixed (int* a = _change) _changeCount = SortUnique(a, _changeCount);
            // zero the unused tail so equality can compare whole lists
            for (int i = _allCount; i < MaxTypes; i++) _all[i] = 0;
            for (int i = _noneCount; i < MaxTypes; i++) _none[i] = 0;
            for (int i = _absentCount; i < MaxTypes; i++) _absent[i] = 0;
            for (int i = _anyCount; i < MaxTypes; i++) _any[i] = 0;
            for (int i = _disabledCount; i < MaxTypes; i++) _disabled[i] = 0;
            for (int i = _presentCount; i < MaxTypes; i++) _present[i] = 0;
            for (int i = _changeCount; i < MaxTypes; i++) _change[i] = 0;
            NormalizeSharedFilters(); // QueryDesc.SharedComponents.cs
        }

        private static int SortUnique(int* p, int n)
        {
            for (int i = 1; i < n; i++)
            {
                int v = p[i], j = i - 1;
                while (j >= 0 && p[j] > v) { p[j + 1] = p[j]; j--; }
                p[j + 1] = v;
            }
            int k = 0;
            for (int i = 0; i < n; i++)
                if (k == 0 || p[k - 1] != p[i]) p[k++] = p[i];
            return k;
        }

        internal readonly bool EqualsNormalized(in QueryDesc other)
        {
            if (_allCount != other._allCount || _noneCount != other._noneCount || _absentCount != other._absentCount || _anyCount != other._anyCount) return false;
            if (_disabledCount != other._disabledCount || _presentCount != other._presentCount || _orderFilter != other._orderFilter || _options != other._options) return false;
            for (int i = 0; i < _disabledCount; i++) if (_disabled[i] != other._disabled[i]) return false;
            for (int i = 0; i < _presentCount; i++) if (_present[i] != other._present[i]) return false;
            if (_changeCount != other._changeCount) return false;
            for (int i = 0; i < _changeCount; i++) if (_change[i] != other._change[i]) return false;
            for (int i = 0; i < _allCount; i++) if (_all[i] != other._all[i]) return false;
            for (int i = 0; i < _noneCount; i++) if (_none[i] != other._none[i]) return false;
            for (int i = 0; i < _absentCount; i++) if (_absent[i] != other._absent[i]) return false;
            for (int i = 0; i < _anyCount; i++) if (_any[i] != other._any[i]) return false;
            return SharedFiltersEqual(in other); // QueryDesc.SharedComponents.cs
        }

        /// <summary>True when any type list holds <paramref name="typeIndex"/>.</summary>
        internal readonly bool Mentions(int typeIndex)
        {
            for (int i = 0; i < _allCount; i++) if (_all[i] == typeIndex) return true;
            for (int i = 0; i < _noneCount; i++) if (_none[i] == typeIndex) return true;
            for (int i = 0; i < _absentCount; i++) if (_absent[i] == typeIndex) return true;
            for (int i = 0; i < _anyCount; i++) if (_any[i] == typeIndex) return true;
            for (int i = 0; i < _disabledCount; i++) if (_disabled[i] == typeIndex) return true;
            for (int i = 0; i < _presentCount; i++) if (_present[i] == typeIndex) return true;
            return false;
        }

        internal readonly int MaxTypeIndex()
        {
            int m = 0;
            for (int i = 0; i < _allCount; i++) m = Math.Max(m, _all[i]);
            for (int i = 0; i < _noneCount; i++) m = Math.Max(m, _none[i]);
            for (int i = 0; i < _absentCount; i++) m = Math.Max(m, _absent[i]);
            for (int i = 0; i < _anyCount; i++) m = Math.Max(m, _any[i]);
            for (int i = 0; i < _disabledCount; i++) m = Math.Max(m, _disabled[i]);
            for (int i = 0; i < _presentCount; i++) m = Math.Max(m, _present[i]);
            for (int i = 0; i < _changeCount; i++) m = Math.Max(m, _change[i]);
            return Math.Max(m, SharedFilterMaxTypeIndex()); // QueryDesc.SharedComponents.cs
        }
    }

    /// <summary>Fluent builder for a <see cref="NativeQuery"/>: <c>world.Query().With&lt;A&gt;().Without&lt;B&gt;().Build()</c>.</summary>
    public unsafe partial struct QueryBuilder
    {
        private readonly NativeWorld _world;
        private QueryDesc _desc;
        private fixed int _filterGen[QueryDesc.MaxSharedFilters]; // slot generations of the values WithSharedComponentFilter interned

        internal QueryBuilder(NativeWorld world)
        {
            _world = world;
            _desc = default;
        }

        /// <summary>Requires <typeparamref name="T"/>.</summary>
        public QueryBuilder With<T>() where T : unmanaged { _desc.AddAll(ComponentType<T>.Value); return this; }
        /// <summary>Excludes <typeparamref name="T"/>.</summary>
        public QueryBuilder Without<T>() where T : unmanaged { _desc.AddNone(ComponentType<T>.Value); return this; }
        /// <summary>Requires at least one of the WithAny types.</summary>
        public QueryBuilder WithAny<T>() where T : unmanaged { _desc.AddAny(ComponentType<T>.Value); return this; }
        /// <summary>Requires <paramref name="type"/>.</summary>
        public QueryBuilder With(ComponentType type) { _desc.AddAll(type); return this; }
        /// <summary>Excludes <paramref name="type"/>.</summary>
        public QueryBuilder Without(ComponentType type) { _desc.AddNone(type); return this; }
        /// <summary>Requires at least one of the WithAny types.</summary>
        public QueryBuilder WithAny(ComponentType type) { _desc.AddAny(type); return this; }
        /// <summary>Requires <typeparamref name="T"/> (enableable) to be present and disabled.</summary>
        public QueryBuilder WithDisabled<T>() where T : unmanaged { _desc.AddDisabled(ComponentType<T>.Value); return this; }
        /// <summary>Requires <typeparamref name="T"/> to be present, enabled or not.</summary>
        public QueryBuilder WithPresent<T>() where T : unmanaged { _desc.AddPresent(ComponentType<T>.Value); return this; }
        /// <summary>Requires <paramref name="type"/> (enableable) to be present and disabled.</summary>
        public QueryBuilder WithDisabled(ComponentType type) { _desc.AddDisabled(type); return this; }
        /// <summary>Requires <paramref name="type"/> to be present, enabled or not.</summary>
        public QueryBuilder WithPresent(ComponentType type) { _desc.AddPresent(type); return this; }
        /// <summary>Only chunks whose <typeparamref name="T"/> column changed after the handle's change version pass.</summary>
        public QueryBuilder WithChangeFilter<T>() where T : unmanaged { _desc.AddChangeFilter(ComponentType<T>.Value); return this; }
        /// <summary>Only chunks whose <paramref name="type"/> column changed after the handle's change version pass.</summary>
        public QueryBuilder WithChangeFilter(ComponentType type) { _desc.AddChangeFilter(type); return this; }
        /// <summary>Sets query options, for example <see cref="QueryOptions.IgnoreEnabledState"/>.</summary>
        public QueryBuilder WithOptions(QueryOptions options) { _desc.Options = options; return this; }
        /// <summary>The description built so far.</summary>
        public readonly QueryDesc Desc => _desc;
        /// <summary>Creates (or returns the cached) query in the world.</summary>
        public readonly NativeQuery Build()
        {
            if (_desc.SharedFilterCount != 0) CheckSharedFilters(); // Query.SharedComponents.cs
            return _world.CreateQuery(_desc);
        }
    }

    /// <summary>
    /// A cached query over a <see cref="NativeWorld"/>. Blittable; valid until the world is disposed. The list of matching
    /// archetypes is cached and extended lazily when new archetypes appear. Main-thread entry points (ForEach, RunChunks,
    /// ScheduleParallel, counts, <see cref="UpdateChunkCache"/>) refresh the cache; <see cref="GetChunk"/> is job-callable.
    /// </summary>
    public unsafe partial struct NativeQuery
    {
        internal WorldData* _world;
        internal QueryData* _query;
        internal uint _changeVersion;

        internal NativeQuery(WorldData* world, QueryData* query)
        {
            _world = world;
            _query = query;
            _changeVersion = 0;
        }

        /// <summary>
        /// The version the change filter compares against: a chunk passes when one of the query's change-filter columns was
        /// changed after it (wrap-around safe). Part of this handle, not of the shared query, so several users of one query
        /// can each keep their own. 0 (the default) lets every chunk written since the world was created pass.
        /// </summary>
        public readonly uint ChangeVersion => _changeVersion;

        /// <summary>
        /// A copy of this handle whose change filter compares against <paramref name="sinceVersion"/>, for example
        /// <see cref="SystemContext.LastSystemVersion"/> or a <see cref="NativeWorld.GlobalVersion"/> read earlier.
        /// </summary>
        public readonly NativeQuery WithChangeVersion(uint sinceVersion)
        {
            var c = this;
            c._changeVersion = sinceVersion;
            return c;
        }

        /// <summary>True when the query has change-filter types.</summary>
        public readonly bool HasChangeFilter => _query->ChangeCount != 0;

        /// <summary>
        /// Job-callable: true when the chunk passes the query's change filter with this handle's <see cref="ChangeVersion"/>
        /// (always true without change-filter types). For chunk jobs over <see cref="GetChunk"/>, which does not filter.
        /// </summary>
        public readonly bool DidChunkChange(in ChunkView chunk) => WorldOps.ChunkPassesChange(_query, chunk._archetype, chunk._chunk, _changeVersion);

        /// <summary>True when this query was created by a world.</summary>
        public readonly bool IsCreated => _query != null;

        /// <summary>The world this query belongs to (not created for a default handle).</summary>
        public readonly NativeWorld World => new NativeWorld(_world);

        /// <summary>The normalized description of this query.</summary>
        public readonly QueryDesc Desc => _query->Desc;

        /// <summary>Number of entities matching the query, enabled-state and change filters included (main thread).</summary>
        public readonly int CalculateEntityCount() => Count(chunks: false);

        /// <summary>Number of entities in the matching archetypes, ignoring enabled-state and change filters (main thread).</summary>
        public readonly int CalculateEntityCountWithoutFiltering()
        {
            WorldOps.UpdateMatches(_world, _query);
            int n = 0;
            for (int i = 0; i < _query->MatchCount; i++) n += _query->Matches[i]->EntityCount;
            return n;
        }

        /// <summary>Number of chunks holding at least one matching entity, enabled-state and change filters included (main thread).</summary>
        public readonly int CalculateChunkCount() => Count(chunks: true);

        /// <summary>Number of non-empty chunks of the matching archetypes, ignoring enabled-state and change filters (main thread).</summary>
        public readonly int CalculateChunkCountWithoutFiltering()
        {
            WorldOps.UpdateMatches(_world, _query);
            int n = 0;
            for (int i = 0; i < _query->MatchCount; i++) n += _query->Matches[i]->ChunkCount;
            return n;
        }

        /// <summary>True when no entity matches (main thread).</summary>
        public readonly bool IsEmpty => CalculateEntityCount() == 0;

        private readonly int Count(bool chunks)
        {
            if (HostSync.Running(_world)) HostSync.Entities(_world, _query);
            WorldOps.UpdateMatches(_world, _query);
            QueryData* q = _query;
            byte* scratch = stackalloc byte[EnableOps.ScratchBytes];
            var f = (ArchFilter*)scratch;
            var mask = (ulong*)Mem.AlignUp8(scratch + sizeof(ArchFilter));
            int n = 0;
            for (int i = 0; i < q->MatchCount; i++)
            {
                ArchetypeData* a = q->Matches[i];
                if (!WorldOps.HasFilter(q, a))
                {
                    n += chunks ? a->ChunkCount : a->EntityCount;
                    continue;
                }
                EnableOps.Resolve(q, a, f, _changeVersion);
                for (int ci = 0; ci < a->ChunkCount; ci++)
                {
                    ChunkHeader* c = a->Chunks[ci];
                    int r = EnableOps.Evaluate(f, a, c, mask);
                    int k = r < 0 ? c->Count : r == 0 ? 0 : EnableOps.CountMask(mask, c->Count);
                    n += chunks ? (k > 0 ? 1 : 0) : k;
                }
            }
            return n;
        }

        /// <summary>Number of matching archetypes (main thread).</summary>
        public readonly int CalculateArchetypeCount()
        {
            WorldOps.UpdateMatches(_world, _query);
            return _query->MatchCount;
        }

        /// <summary>True when the archetype matches this query.</summary>
        public readonly bool Matches(Archetype archetype) => WorldOps.Matches(_query, archetype._data);

        /// <summary>
        /// Main thread: refreshes the flat chunk list used by <see cref="GetChunk"/> and returns its length. Call this before
        /// scheduling a job that walks chunks by index (for example a Unity <c>IJobParallelFor</c> over chunk indices).
        /// </summary>
        public readonly int UpdateChunkCache() => WorldOps.UpdateChunkCache(_world, _query);

        /// <summary>Length of the flat chunk list as of the last <see cref="UpdateChunkCache"/>. Job-callable.</summary>
        public readonly int CachedChunkCount => _query->FlatCount;

        /// <summary>
        /// Job-callable: the chunk at <paramref name="chunkIndexInQuery"/> of the flat list built by <see cref="UpdateChunkCache"/>.
        /// Valid until the next structural change.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly ChunkView GetChunk(int chunkIndexInQuery)
        {
            Checks.Assert((uint)chunkIndexInQuery < (uint)_query->FlatCount, "Chunk index out of range of the query's chunk cache.");
            return new ChunkView(_query->FlatChunks[chunkIndexInQuery], _query);
        }

        /// <summary>Enumerates matching non-empty chunks (main thread). Supports <c>foreach</c>.</summary>
        public readonly ChunkIterator GetChunkIterator()
        {
            if (HostSync.Running(_world)) HostSync.Chunks(_world, _query);
            WorldOps.UpdateMatches(_world, _query);
            return new ChunkIterator(_query, _changeVersion);
        }

        /// <summary>Destroys every entity matching this query, enabled-state and change filters included (main thread).</summary>
        public readonly void DestroyAll() => WorldOps.DestroyForQuery(_world, _query, _changeVersion);

        /// <summary>
        /// Runs <paramref name="job"/> once per matching chunk on the calling thread. Chunks the change filter rejects are
        /// skipped (their index is still counted, so indices match <see cref="GetChunk"/> after <see cref="UpdateChunkCache"/>);
        /// enabled-state filters are left to the job (<see cref="ChunkView.GetEnabledMask"/>).
        /// </summary>
        public readonly void RunChunks<TJob>(ref TJob job) where TJob : struct, IChunkJob
        {
            if (HostSync.Running(_world)) HostSync.Chunks(_world, _query);
#if FRENT_SAFETY
            SafetyRegistry.MainRun(_world, _query, 0, 0, 0, 0, ref job);
#endif
            WorldOps.UpdateMatches(_world, _query);
            QueryData* q = _query;
            int index = 0;
            int thread = JobThreadIndex.Current;
            for (int ai = 0; ai < q->MatchCount; ai++)
            {
                ArchetypeData* a = q->Matches[ai];
                bool change = q->ChangeCount != 0;
                for (int ci = 0; ci < a->ChunkCount; ci++, index++)
                {
                    if (change && !WorldOps.ChunkPassesChange(q, a, a->Chunks[ci], _changeVersion)) continue;
                    var view = new ChunkView(a->Chunks[ci], q);
                    view.ThreadIndex = thread;
                    job.Execute(in view, index);
                }
            }
        }

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowTag() => throw new InvalidOperationException("ForEach cannot pass tag (zero-size) components by ref; filter tags with With<T>() on the query instead.");

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowDuplicate() => throw new InvalidOperationException("ForEach type parameters must be distinct.");
    }

    /// <summary>
    /// Enumerator over the non-empty chunks of a query that pass its change filter. Also its own enumerable for <c>foreach</c>.
    /// </summary>
    public unsafe struct ChunkIterator
    {
        private readonly QueryData* _query;
        private readonly uint _since;
        private int _archetype;
        private int _chunk;
        private int _index;
        private ChunkView _current;

        internal ChunkIterator(QueryData* query, uint since)
        {
            _query = query;
            _since = since;
            _archetype = 0;
            _chunk = -1;
            _index = -1;
            _current = default;
        }

        /// <summary>The current chunk.</summary>
        public readonly ChunkView Current => _current;

        /// <summary>Index of the current chunk within the query (0-based, archetype order then chunk order, skipped chunks counted).</summary>
        public readonly int ChunkIndexInQuery => _index;

        /// <summary>Advances to the next non-empty chunk.</summary>
        public bool MoveNext()
        {
            while (_archetype < _query->MatchCount)
            {
                ArchetypeData* a = _query->Matches[_archetype];
                while (++_chunk < a->ChunkCount)
                {
                    _index++;
                    if (_query->ChangeCount != 0 && !WorldOps.ChunkPassesChange(_query, a, a->Chunks[_chunk], _since)) continue;
                    _current = new ChunkView(a->Chunks[_chunk], _query);
                    return true;
                }
                _archetype++;
                _chunk = -1;
            }
            return false;
        }

        /// <summary>Returns this iterator (for <c>foreach</c>).</summary>
        public readonly ChunkIterator GetEnumerator() => this;
    }
}
