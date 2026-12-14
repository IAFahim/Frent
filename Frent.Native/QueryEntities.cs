using System;
using System.Runtime.CompilerServices;

namespace Frent.Native
{
    public unsafe partial struct NativeQuery
    {
        /// <summary>
        /// The matching entities, enabled-state and change filters included, in chunk order (main thread). Supports
        /// <c>foreach</c> and allocates nothing. Valid until the next structural change, so record changes in a command
        /// buffer rather than making them in the loop.
        /// </summary>
        public readonly QueryEntities Entities => new QueryEntities(this);

        /// <summary>
        /// Copies the matching entities, filters included, into <paramref name="destination"/> in chunk order and returns how
        /// many it wrote (main thread). Throws when <paramref name="destination"/> is shorter than the match count; size it
        /// with <see cref="CalculateEntityCount"/>.
        /// </summary>
        public readonly int CopyEntitiesTo(Span<Entity> destination)
        {
            if (_query == null) throw new InvalidOperationException("The query is not created.");
            var c = new RunCursor(this);
            int n = 0;
            ChunkEntities ents = default;
            while (c.MoveNext())
            {
                if (c.NewChunk) ents = new ChunkView(c.Chunk, c.Query).Entities;
                int len = c.RunEnd - c.RunStart;
                if (len > destination.Length - n) throw new ArgumentException("The destination is shorter than the number of matching entities.", nameof(destination));
                for (int r = c.RunStart; r < c.RunEnd; r++) destination[n++] = ents[r];
            }
            return n;
        }
    }

    /// <summary>The matching entities of a query (see <see cref="NativeQuery.Entities"/>).</summary>
    public readonly struct QueryEntities
    {
        private readonly NativeQuery _query;

        internal QueryEntities(NativeQuery query) => _query = query;

        /// <summary>Starts the enumeration.</summary>
        public QueryEntityEnumerator GetEnumerator() => new QueryEntityEnumerator(_query);

        /// <summary>Same as <see cref="NativeQuery.CopyEntitiesTo"/>.</summary>
        public int CopyTo(Span<Entity> destination) => _query.CopyEntitiesTo(destination);
    }

    /// <summary>Enumerator of <see cref="QueryEntities"/>.</summary>
    public unsafe ref struct QueryEntityEnumerator
    {
        private RunCursor _cursor;
        private ChunkEntities _entities;
        private int _row, _end;

        internal QueryEntityEnumerator(NativeQuery query)
        {
            if (query._query == null) throw new InvalidOperationException("The query is not created.");
            _cursor = new RunCursor(query);
            _entities = default;
            _row = _end = 0;
        }

        /// <summary>The current entity.</summary>
        public readonly Entity Current
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => _entities[_row];
        }

        /// <summary>Moves to the next matching entity.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool MoveNext()
        {
            if (++_row < _end) return true;
            return NextRun();
        }

        private bool NextRun()
        {
            while (_cursor.MoveNext())
            {
                if (_cursor.NewChunk) _entities = new ChunkView(_cursor.Chunk, _cursor.Query).Entities;
                if (_cursor.RunEnd <= _cursor.RunStart) continue;
                _row = _cursor.RunStart;
                _end = _cursor.RunEnd;
                return true;
            }
            _row = _end = 0;
            return false;
        }
    }

    public unsafe partial struct EntityCommandBuffer
    {
        // Query commands: the query is read now, on the main thread, and one command is recorded per matching entity, so
        // they group with per-entity commands at playback (an entity still changes archetype once) and see the matches as
        // they are when recorded, enabled-state and change filters included.

        /// <summary>Records adding <paramref name="value"/> to every entity the query matches now (main thread).</summary>
        public readonly void AddComponent<T>(NativeQuery query, in T value) where T : unmanaged
        {
            T copy = value;
            ForQuery(query, EcbOps.OpAdd, ComponentType<T>.Value, &copy);
        }

        /// <summary>Records adding a zeroed <typeparamref name="T"/> (or tag) to every entity the query matches now (main thread).</summary>
        public readonly void AddComponent<T>(NativeQuery query) where T : unmanaged
            => ForQuery(query, EcbOps.OpAddZero, ComponentType<T>.Value, null);

        /// <summary>Records adding a zeroed component of <paramref name="type"/> to every entity the query matches now (main thread).</summary>
        public readonly void AddComponent(NativeQuery query, ComponentType type) => ForQuery(query, EcbOps.OpAddZero, type, null);

        /// <summary>Records removing <typeparamref name="T"/> from every entity the query matches now (main thread).</summary>
        public readonly void RemoveComponent<T>(NativeQuery query) where T : unmanaged
            => ForQuery(query, EcbOps.OpRemove, ComponentType<T>.Value, null);

        /// <summary>Records removing <paramref name="type"/> from every entity the query matches now (main thread).</summary>
        public readonly void RemoveComponent(NativeQuery query, ComponentType type) => ForQuery(query, EcbOps.OpRemove, type, null);

        /// <summary>Records setting <paramref name="value"/> on every entity the query matches now (main thread).</summary>
        public readonly void SetComponent<T>(NativeQuery query, in T value) where T : unmanaged
        {
            T copy = value;
            ForQuery(query, EcbOps.OpSet, ComponentType<T>.Value, &copy);
        }

        /// <summary>Records enabling or disabling <typeparamref name="T"/> on every entity the query matches now (main thread).</summary>
        public readonly void SetComponentEnabled<T>(NativeQuery query, bool enabled) where T : unmanaged
            => SetComponentEnabled(query, ComponentType<T>.Value, enabled);

        /// <summary>Records enabling or disabling <paramref name="type"/> on every entity the query matches now (main thread).</summary>
        public readonly void SetComponentEnabled(NativeQuery query, ComponentType type, bool enabled)
        {
            var c = new RunCursor(Created(query));
            ChunkEntities ents = default;
            while (c.MoveNext())
            {
                if (c.NewChunk) ents = new ChunkView(c.Chunk, c.Query).Entities;
                for (int r = c.RunStart; r < c.RunEnd; r++) EcbOps.WriteSetEnabled(_data, 0, 0, ents[r], type, enabled);
            }
        }

        /// <summary>Records destroying every entity the query matches now (main thread).</summary>
        public readonly void DestroyEntity(NativeQuery query)
        {
            var c = new RunCursor(Created(query));
            ChunkEntities ents = default;
            while (c.MoveNext())
            {
                if (c.NewChunk) ents = new ChunkView(c.Chunk, c.Query).Entities;
                for (int r = c.RunStart; r < c.RunEnd; r++) EcbOps.WriteDestroy(_data, 0, 0, ents[r]);
            }
        }

        private readonly void ForQuery(NativeQuery query, byte op, ComponentType type, void* value)
        {
            var c = new RunCursor(Created(query));
            ChunkEntities ents = default;
            while (c.MoveNext())
            {
                if (c.NewChunk) ents = new ChunkView(c.Chunk, c.Query).Entities;
                for (int r = c.RunStart; r < c.RunEnd; r++) EcbOps.WriteTyped(_data, 0, 0, op, ents[r], type, value);
            }
        }

        private static NativeQuery Created(NativeQuery query)
            => query._query != null ? query : throw new ArgumentException("The query is not created.", nameof(query));
    }
}
