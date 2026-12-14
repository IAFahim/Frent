using System;
using System.Runtime.CompilerServices;

namespace Frent.Native
{
    /// <summary>
    /// Blittable description of a query: up to <see cref="MaxTypes"/> component types in each of the All, None and Any lists.
    /// An archetype matches when it has every All type, no None type, and (if Any is non-empty) at least one Any type.
    /// </summary>
    public unsafe struct QueryDesc
    {
        /// <summary>Capacity of each of the All, None and Any lists.</summary>
        public const int MaxTypes = 16;

        private fixed int _all[MaxTypes];
        private fixed int _none[MaxTypes];
        private fixed int _any[MaxTypes];
        private int _allCount;
        private int _noneCount;
        private int _anyCount;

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
            fixed (int* a = _any) _anyCount = SortUnique(a, _anyCount);
            // zero the unused tail so equality can compare whole lists
            for (int i = _allCount; i < MaxTypes; i++) _all[i] = 0;
            for (int i = _noneCount; i < MaxTypes; i++) _none[i] = 0;
            for (int i = _anyCount; i < MaxTypes; i++) _any[i] = 0;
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
            if (_allCount != other._allCount || _noneCount != other._noneCount || _anyCount != other._anyCount) return false;
            for (int i = 0; i < _allCount; i++) if (_all[i] != other._all[i]) return false;
            for (int i = 0; i < _noneCount; i++) if (_none[i] != other._none[i]) return false;
            for (int i = 0; i < _anyCount; i++) if (_any[i] != other._any[i]) return false;
            return true;
        }

        internal readonly int MaxTypeIndex()
        {
            int m = 0;
            for (int i = 0; i < _allCount; i++) m = Math.Max(m, _all[i]);
            for (int i = 0; i < _noneCount; i++) m = Math.Max(m, _none[i]);
            for (int i = 0; i < _anyCount; i++) m = Math.Max(m, _any[i]);
            return m;
        }
    }

    /// <summary>Fluent builder for a <see cref="NativeQuery"/>: <c>world.Query().With&lt;A&gt;().Without&lt;B&gt;().Build()</c>.</summary>
    public struct QueryBuilder
    {
        private readonly NativeWorld _world;
        private QueryDesc _desc;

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
        /// <summary>The description built so far.</summary>
        public readonly QueryDesc Desc => _desc;
        /// <summary>Creates (or returns the cached) query in the world.</summary>
        public readonly NativeQuery Build() => _world.CreateQuery(_desc);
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

        internal NativeQuery(WorldData* world, QueryData* query)
        {
            _world = world;
            _query = query;
        }

        /// <summary>True when this query was created by a world.</summary>
        public readonly bool IsCreated => _query != null;

        /// <summary>The normalized description of this query.</summary>
        public readonly QueryDesc Desc => _query->Desc;

        /// <summary>Number of entities matching the query (main thread).</summary>
        public readonly int CalculateEntityCount()
        {
            WorldOps.UpdateMatches(_world, _query);
            int n = 0;
            for (int i = 0; i < _query->MatchCount; i++) n += _query->Matches[i]->EntityCount;
            return n;
        }

        /// <summary>Number of non-empty chunks matching the query (main thread).</summary>
        public readonly int CalculateChunkCount()
        {
            WorldOps.UpdateMatches(_world, _query);
            int n = 0;
            for (int i = 0; i < _query->MatchCount; i++) n += _query->Matches[i]->ChunkCount;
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
            return new ChunkView(_query->FlatChunks[chunkIndexInQuery]);
        }

        /// <summary>Enumerates matching non-empty chunks (main thread). Supports <c>foreach</c>.</summary>
        public readonly ChunkIterator GetChunkIterator()
        {
            WorldOps.UpdateMatches(_world, _query);
            return new ChunkIterator(_query);
        }

        /// <summary>Destroys every entity matching this query (main thread).</summary>
        public readonly void DestroyAll()
        {
            WorldOps.UpdateMatches(_world, _query);
            for (int i = 0; i < _query->MatchCount; i++)
                WorldOps.DestroyAllInArchetype(_world, _query->Matches[i]);
        }

        /// <summary>Runs <paramref name="job"/> once per matching chunk on the calling thread.</summary>
        public readonly void RunChunks<TJob>(ref TJob job) where TJob : struct, IChunkJob
        {
            WorldOps.UpdateMatches(_world, _query);
            QueryData* q = _query;
            int index = 0;
            for (int ai = 0; ai < q->MatchCount; ai++)
            {
                ArchetypeData* a = q->Matches[ai];
                for (int ci = 0; ci < a->ChunkCount; ci++)
                {
                    var view = new ChunkView(a->Chunks[ci]);
                    job.Execute(in view, index++);
                }
            }
        }

        /// <summary>
        /// Runs <paramref name="job"/> over all matching chunks on the .NET thread pool plus the calling thread and blocks
        /// until every chunk was processed. Each worker gets its own copy of the job struct. Chunks are handed out in small
        /// batches through an atomic counter. No structural changes may happen while it runs (use an
        /// <see cref="EntityCommandBuffer.ParallelWriter"/>).
        /// </summary>
        public readonly void ScheduleParallel<TJob>(TJob job) where TJob : struct, IChunkJob
        {
            int count = WorldOps.UpdateChunkCache(_world, _query);
            if (count == 0) return;
            ParallelRunner<TJob>.Run(ref job, _query->FlatChunks, count);
        }

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowTag() => throw new InvalidOperationException("ForEach cannot pass tag (zero-size) components by ref; filter tags with With<T>() on the query instead.");

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowDuplicate() => throw new InvalidOperationException("ForEach type parameters must be distinct.");
    }

    /// <summary>Enumerator over the non-empty chunks of a query. Also its own enumerable for <c>foreach</c>.</summary>
    public unsafe struct ChunkIterator
    {
        private readonly QueryData* _query;
        private int _archetype;
        private int _chunk;
        private int _index;
        private ChunkView _current;

        internal ChunkIterator(QueryData* query)
        {
            _query = query;
            _archetype = 0;
            _chunk = -1;
            _index = -1;
            _current = default;
        }

        /// <summary>The current chunk.</summary>
        public readonly ChunkView Current => _current;

        /// <summary>Index of the current chunk within the query (0-based, archetype order then chunk order).</summary>
        public readonly int ChunkIndexInQuery => _index;

        /// <summary>Advances to the next non-empty chunk.</summary>
        public bool MoveNext()
        {
            while (_archetype < _query->MatchCount)
            {
                ArchetypeData* a = _query->Matches[_archetype];
                if (++_chunk < a->ChunkCount)
                {
                    _current = new ChunkView(a->Chunks[_chunk]);
                    _index++;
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
