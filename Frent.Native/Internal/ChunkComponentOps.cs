using System.Runtime.CompilerServices;

namespace Frent.Native
{
    /// <summary>
    /// Chunk component operations (one value per chunk, see <see cref="ChunkComponentType{T}"/>) and the hooks the core uses
    /// for them. A chunk component column has no per-entity cell (<c>Sizes[col]</c> is 0): <c>Offsets[col]</c> is the byte
    /// offset of the chunk's value inside the per-chunk region (<see cref="ArchetypeData.ChunkDataOffset"/>), and the value
    /// size is the high 24 bits of <c>Infos[col]</c>. Values live and die with chunks: row moves (swap-back, edge moves,
    /// bulk runs) never copy them, a chunk opened at row 0 to receive moved rows inherits the source chunk's values.
    /// </summary>
    internal static unsafe class ChunkComponentOps
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsChunkColumn(ArchetypeData* a, int col) => (a->Infos[col] & ComponentType.FlagChunk) != 0;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int ValueSize(ArchetypeData* a, int col) => (int)((uint)a->Infos[col] >> 8);

        // ------------------------------------------------------------------ job-callable value access

        /// <summary>Column of the chunk component <paramref name="typeIndex"/>, or -1 when absent or not a chunk component.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int ChunkColumnOf(ArchetypeData* a, int typeIndex)
        {
            if ((uint)typeIndex >= (uint)a->TypeLookupLength) return -1;
            int col = a->ColumnByType[typeIndex];
            return col >= 0 && IsChunkColumn(a, col) ? col : -1;
        }

        /// <summary>Pointer to the chunk's value of <paramref name="typeIndex"/>, or null when the archetype lacks it.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static byte* ValuePtr(ChunkHeader* c, ArchetypeData* a, int typeIndex)
        {
            int col = ChunkColumnOf(a, typeIndex);
            return col < 0 ? null : (byte*)c + a->Offsets[col];
        }

        /// <summary>The entity's chunk value of <paramref name="typeIndex"/>, or null when it is dead or lacks the type.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static byte* ValuePtr(WorldData* w, Entity e, int typeIndex)
        {
            EntityRecord* r = WorldOps.TryGetRecord(w, e);
            if (r == null) return null;
            ChunkSlot slot = w->ChunkTable[r->ChunkId];
            return ValuePtr(slot.Chunk, slot.Archetype, typeIndex);
        }

        /// <summary>
        /// Writes the chunk's value of <paramref name="typeIndex"/> and sets that column's change version. Returns false
        /// (writing nothing) when the archetype lacks the type.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Write(ChunkHeader* c, ArchetypeData* a, int typeIndex, void* value, uint version)
        {
            int col = ChunkColumnOf(a, typeIndex);
            if (col < 0) return false;
            WriteColumn((byte*)c, a, col, value, version);
            return true;
        }

        /// <summary>Writes the value of chunk column <paramref name="col"/> (null = leave it) and sets its change version.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void WriteColumn(byte* chunk, ArchetypeData* a, int col, void* value, uint version)
        {
            if (value != null) Mem.CopySmall(chunk + a->Offsets[col], value, ValueSize(a, col));
            ((uint*)(chunk + ChunkHeader.VersionsOffset))[col] = version;
        }

        // ------------------------------------------------------------------ core hooks (main thread)

        /// <summary>
        /// A chunk that was just opened in <paramref name="dst"/> to receive rows moved out of <paramref name="srcChunk"/>
        /// takes that chunk's values for the chunk components both archetypes have (the others stay at default). Called by
        /// <see cref="WorldOps.MoveEntity"/> and the bulk different-layout move when the destination row is 0.
        /// </summary>
        public static void Inherit(ArchetypeData* src, ChunkHeader* srcChunk, ArchetypeData* dst, ChunkHeader* dstChunk)
        {
            for (int i = 0; i < dst->TypeCount; i++)
            {
                if (!IsChunkColumn(dst, i)) continue;
                int sc = ChunkColumnOf(src, dst->Types[i]);
                if (sc >= 0) Mem.CopySmall((byte*)dstChunk + dst->Offsets[i], (byte*)srcChunk + src->Offsets[sc], ValueSize(dst, i));
            }
        }

        /// <summary>
        /// Single-entity add of a chunk component (<see cref="WorldOps.AddComponent"/> dispatches here). Present: a non-null
        /// value overwrites the entity's chunk value. Absent: the entity moves to the archetype with the type and sees the
        /// value of the chunk it lands in; a non-null value then overwrites that chunk's value.
        /// </summary>
        public static void AddComponent(WorldData* w, Entity e, ComponentType type, void* value)
        {
            EntityRecord* r = WorldOps.GetRecordChecked(w, e);
            ChunkSlot slot = w->ChunkTable[r->ChunkId];
            ArchetypeData* src = slot.Archetype;
            WorldOps.BeforeSpecialAdd(w, src, type);
            if (WorldOps.ColumnOf(src, type.TypeIndex) >= 0)
            {
                if (value != null) Write(slot.Chunk, src, type.TypeIndex, value, w->GlobalVersion);
                return;
            }
            ArchetypeEdge* edge = WorldOps.GetAddEdge(w, src, type);
            ChunkHeader* dc = WorldOps.MoveEntity(w, r, e, slot.Chunk, src, edge, out _);
            if (value != null) Write(dc, edge->Dst, type.TypeIndex, value, w->GlobalVersion);
        }

        /// <summary>Writes <paramref name="value"/> to every chunk of <paramref name="a"/> (null = keep the values) and bumps the column's versions.</summary>
        public static void FillChunks(WorldData* w, ArchetypeData* a, ComponentType type, void* value)
        {
            int col = ChunkColumnOf(a, type.TypeIndex);
            if (col < 0 || value == null) return;
            uint gv = w->GlobalVersion;
            for (int ci = 0; ci < a->ChunkCount; ci++) WriteColumn((byte*)a->Chunks[ci], a, col, value, gv);
        }

        /// <summary>
        /// Bulk add of a chunk component to every entity of <paramref name="a"/> (which lacks it). Rows move to the
        /// destination's tail; when <paramref name="value"/> is not null it is written to every destination chunk that
        /// received rows, which includes the destination's previously partial last chunk (if any).
        /// </summary>
        public static void AddToArchetype(WorldData* w, ArchetypeData* a, ComponentType type, void* value)
        {
            ArchetypeEdge* edge = WorldOps.GetAddEdge(w, a, type);
            ArchetypeData* dst = edge->Dst;
            int first = dst->ChunkCount;
            if (first > 0 && dst->Chunks[first - 1]->Count < dst->ChunkCapacity) first--;
            WorldOps.MoveAllInArchetype(w, a, edge, null);
            if (value == null) return;
            int col = ChunkColumnOf(dst, type.TypeIndex);
            uint gv = w->GlobalVersion;
            for (int ci = first; ci < dst->ChunkCount; ci++) WriteColumn((byte*)dst->Chunks[ci], dst, col, value, gv);
        }

        /// <summary>
        /// Writes <paramref name="value"/> to every chunk that holds at least one entity matching the query, in the archetypes
        /// that have the chunk component (archetypes without it are skipped), and bumps the column's version in those chunks.
        /// A chunk whose rows all fail the query's enabled-state filter, or that its change filter (against
        /// <paramref name="since"/>) rejects, is left untouched.
        /// </summary>
        public static void SetForQuery(WorldData* w, QueryData* q, uint since, ComponentType type, void* value)
        {
            if (value == null) return;
            if (w->Jobs != null && w->Jobs->InFlight != 0) JobSync.Type(w, type.TypeIndex); // jobs that read or write the chunk value
            WorldOps.UpdateMatches(w, q);
            byte* scratch = stackalloc byte[EnableOps.ScratchBytes];
            var filter = (ArchFilter*)scratch;
            var mask = (ulong*)Mem.AlignUp8(scratch + sizeof(ArchFilter));
            uint gv = w->GlobalVersion;
            for (int i = 0; i < q->MatchCount; i++)
            {
                ArchetypeData* a = q->Matches[i];
                int col = ChunkColumnOf(a, type.TypeIndex);
                if (col < 0 || a->ChunkCount == 0) continue;
                if (!WorldOps.HasFilter(q, a))
                {
                    for (int ci = 0; ci < a->ChunkCount; ci++) WriteColumn((byte*)a->Chunks[ci], a, col, value, gv);
                    continue;
                }
                EnableOps.Resolve(q, a, filter, since);
                for (int ci = 0; ci < a->ChunkCount; ci++)
                {
                    ChunkHeader* c = a->Chunks[ci];
                    if (AnyRowPasses(filter, a, c, mask)) WriteColumn((byte*)c, a, col, value, gv);
                }
            }
        }

        /// <summary>True when at least one row of the chunk passes the resolved enabled-state filter.</summary>
        private static bool AnyRowPasses(ArchFilter* f, ArchetypeData* a, ChunkHeader* c, ulong* mask)
        {
            int r = EnableOps.Evaluate(f, a, c, mask);
            if (r <= 0) return r < 0;
            int words = (c->Count + 63) >> 6;
            for (int i = 0; i < words; i++) if (mask[i] != 0) return true;
            return false;
        }
    }
}
