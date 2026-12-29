using System;
using System.Runtime.CompilerServices;

namespace Frent.Native
{
    /// <summary>Checks behind the typed queries (main thread).</summary>
    internal static unsafe class TypedQueryChecks
    {
        /// <summary>Throws unless the query requires <paramref name="type"/> (its All list holds it).</summary>
        public static void Require(in NativeQuery query, ComponentType type)
        {
            if (!query.IsCreated) throw new ArgumentException("The query was not created by a world.", nameof(query));
            QueryDesc d = query.Desc;
            for (int i = 0; i < d.AllCount; i++)
                if (d.GetAll(i) == type.TypeIndex) return;
            ThrowNotRequired(type);
            throw new ArgumentException("The query does not require one of its typed form's types, so it cannot hand that type to jobs.", nameof(query));
        }

        [BurstDiscard]
        private static void ThrowNotRequired(ComponentType type)
            => throw new ArgumentException($"The query does not require {type}, so it cannot hand that type to jobs.", "query");

        /// <summary>The bit of <typeparamref name="T"/> among a typed query's type arguments (throws when it is none of them).</summary>
        public static int Bit<T, T1>() where T : unmanaged where T1 : unmanaged
            => First<T>(Is<T, T1>());
        public static int Bit<T, T1, T2>() where T : unmanaged where T1 : unmanaged where T2 : unmanaged
            => First<T>(Is<T, T1>() | Is<T, T2>() << 1);
        public static int Bit<T, T1, T2, T3>() where T : unmanaged where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged
            => First<T>(Is<T, T1>() | Is<T, T2>() << 1 | Is<T, T3>() << 2);
        public static int Bit<T, T1, T2, T3, T4>() where T : unmanaged where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged
            => First<T>(Is<T, T1>() | Is<T, T2>() << 1 | Is<T, T3>() << 2 | Is<T, T4>() << 3);
        public static int Bit<T, T1, T2, T3, T4, T5>() where T : unmanaged where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged
            => First<T>(Is<T, T1>() | Is<T, T2>() << 1 | Is<T, T3>() << 2 | Is<T, T4>() << 3 | Is<T, T5>() << 4);
        public static int Bit<T, T1, T2, T3, T4, T5, T6>() where T : unmanaged where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged where T6 : unmanaged
            => First<T>(Is<T, T1>() | Is<T, T2>() << 1 | Is<T, T3>() << 2 | Is<T, T4>() << 3 | Is<T, T5>() << 4 | Is<T, T6>() << 5);

        private static int Is<T, TArgument>() where T : unmanaged where TArgument : unmanaged
            => ComponentType<T>.Value.TypeIndex == ComponentType<TArgument>.Value.TypeIndex ? 1 : 0;

        private static int First<T>(int bits) where T : unmanaged
        {
            if (bits != 0) return bits & -bits;
            ThrowNoArgument<T>();
            throw new ArgumentException("The type is not one of the typed query's type arguments.");
        }

        [BurstDiscard]
        private static void ThrowNoArgument<T>() => throw new ArgumentException($"{typeof(T).Name} is not one of the typed query's type arguments.");

        /// <summary>The type index of a column that typed spans can cover: not a tag, buffer, shared or chunk component.</summary>
        public static int Column<T>() where T : unmanaged
        {
            ComponentType t = ComponentType<T>.Value;
            if (t.Size == 0 || t.IsBuffer || t.IsShared || t.IsChunkComponent)
            {
                ThrowColumn(t);
                throw new InvalidOperationException("Typed chunk runs need plain data columns, not a tag, buffer, shared or chunk component (use ForEach or ChunkView).");
            }
            return t.TypeIndex;
        }

        [BurstDiscard]
        private static void ThrowColumn(ComponentType t)
            => throw new InvalidOperationException($"Typed chunk runs need plain data columns; {t} is a tag, buffer, shared or chunk component (use ForEach or ChunkView).");
    }

    /// <summary>
    /// Walks a query's matching rows as runs of consecutive passing rows: archetype by archetype, chunk by chunk, applying
    /// the enabled-state constraints and the change filter. A field of a ref struct enumerator, so its scratch stays on the
    /// stack.
    /// </summary>
    internal unsafe struct RunCursor
    {
        public WorldData* World;
        public QueryData* Query;
        public ArchetypeData* Archetype;
        public ChunkHeader* Chunk;
        public int RunStart, RunEnd;
        public bool NewArchetype, NewChunk;

        private readonly uint _since;
        private readonly bool _mayFilter;
        private int _ai, _ci, _pos, _count;
        private bool _filtered, _masked;
        private FilterScratch _scratch;

        public RunCursor(NativeQuery query)
        {
            World = query._world;
            Query = query._query;
            _since = query._changeVersion;
            if (HostSync.Running(World)) HostSync.Entities(World, Query);
            WorldOps.UpdateMatches(World, Query);
            _mayFilter = (Query->FilterCount | Query->HasEnableableAny | Query->ChangeCount) != 0;
            Archetype = null;
            Chunk = null;
            RunStart = RunEnd = 0;
            NewArchetype = NewChunk = false;
            _ai = -1;
            _ci = 0;
            _pos = _count = 0;
            _filtered = _masked = false;
            _scratch = default;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool MoveNext()
        {
            NewArchetype = NewChunk = false;
            if (Chunk != null && _masked && NextMaskedRun()) return true;
            return NextChunk();
        }

        private bool NextMaskedRun()
        {
            fixed (FilterScratch* s = &_scratch)
            {
                if (!EnableOps.NextRun(s->Mask, ref _pos, _count, out int a, out int b)) return false;
                RunStart = a;
                RunEnd = b;
                return true;
            }
        }

        private bool NextChunk()
        {
            QueryData* q = Query;
            while (true)
            {
                if (Archetype == null || ++_ci >= Archetype->ChunkCount)
                {
                    // next archetype with chunks
                    do
                    {
                        if (++_ai >= q->MatchCount)
                        {
                            Archetype = null;
                            Chunk = null;
                            return false;
                        }
                        Archetype = q->Matches[_ai];
                    }
                    while (Archetype->ChunkCount == 0);
                    _ci = 0;
                    NewArchetype = true;
                    _filtered = false;
                    if (_mayFilter && (Archetype->EnableableCount | q->ChangeCount) != 0)
                    {
                        fixed (FilterScratch* s = &_scratch)
                        {
                            EnableOps.Resolve(q, Archetype, &s->Filter, _since);
                            _filtered = s->Filter.Active != 0;
                        }
                    }
                }

                ChunkHeader* c = Archetype->Chunks[_ci];
                _count = c->Count;
                if (_count == 0) continue;
                _masked = false;
                if (_filtered)
                {
                    int r;
                    fixed (FilterScratch* s = &_scratch) r = EnableOps.Evaluate(&s->Filter, Archetype, c, s->Mask);
                    if (r == 0) continue;
                    _masked = r > 0;
                }
                Chunk = c;
                NewChunk = true;
                if (!_masked)
                {
                    RunStart = 0;
                    RunEnd = _count;
                    return true;
                }
                _pos = 0;
                if (NextMaskedRun()) return true;
            }
        }
    }
}

namespace Frent.Native
{
    /// <summary>Stack room for one chunk's enabled mask.</summary>
    internal unsafe struct EnabledMaskBuffer
    {
        public fixed ulong Words[EnableOps.MaxMaskWords];
    }
}
