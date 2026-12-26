using System.Runtime.CompilerServices;
using System.Threading;

namespace Frent.Native
{
    /// <summary>Bit tricks with a pure-C# fallback (Burst friendly, no tables) on netstandard2.1.</summary>
    internal static class Bits
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int PopCount(ulong v)
        {
#if NETCOREAPP3_0_OR_GREATER
            return System.Numerics.BitOperations.PopCount(v);
#else
            v -= (v >> 1) & 0x5555555555555555UL;
            v = (v & 0x3333333333333333UL) + ((v >> 2) & 0x3333333333333333UL);
            v = (v + (v >> 4)) & 0x0F0F0F0F0F0F0F0FUL;
            return (int)((v * 0x0101010101010101UL) >> 56);
#endif
        }

        /// <summary>Index of the lowest set bit; 64 for 0.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int TrailingZeroCount(ulong v)
        {
#if NETCOREAPP3_0_OR_GREATER
            return System.Numerics.BitOperations.TrailingZeroCount(v);
#else
            if (v == 0) return 64;
            return PopCount((v & (0UL - v)) - 1);
#endif
        }

        /// <summary>Sets bits [start, start + count) of a bitset.</summary>
        public static unsafe void SetRange(ulong* bits, int start, int count)
        {
            int end = start + count;
            while (start < end)
            {
                int w = start >> 6, b = start & 63;
                int n = 64 - b;
                if (n > end - start) n = end - start;
                ulong m = n == 64 ? ~0UL : ((1UL << n) - 1) << b;
                bits[w] |= m;
                start += n;
            }
        }
    }

    /// <summary>
    /// The filters of one query resolved against one archetype: which enable bitsets a row must have set or cleared, the
    /// enableable Any types of which a row needs at least one enabled, and the columns of the change-filter types (a chunk
    /// passes when one of them changed after <see cref="Since"/>).
    /// </summary>
    internal unsafe struct ArchFilter
    {
        public int Count;                // constraints in Slot/Kind
        public int AnyCount;             // enable slots of the archetype's enableable Any types; 0 = no Any check
        public int Active;               // 0 = every row of every chunk passes
        public int ChangeCount;          // 0 = no change filter; -1 = change filter whose types the archetype lacks (no chunk passes)
        public int OrderFilter;
        public uint Since;               // the handle's change version
        public fixed int ChangeCol[QueryDesc.MaxTypes];
        public fixed int Slot[EnableOps.MaxFilters];
        public fixed byte Kind[EnableOps.MaxFilters];
        public fixed int AnySlot[QueryDesc.MaxTypes];
    }

    /// <summary>
    /// One <see cref="ArchFilter"/> plus one chunk mask, held as a plain struct local by the generated ForEach loops.
    /// A struct local rather than stackalloc: a method with stackalloc cannot use on-stack replacement, so the JIT
    /// compiles it straight to optimized code without profile data and the job's Execute was then not inlined.
    /// </summary>
    internal unsafe struct FilterScratch
    {
        public ArchFilter Filter;
        public fixed ulong Mask[EnableOps.MaxMaskWords];
    }

    /// <summary>Enable-bit bookkeeping for chunk rows and the per-chunk query filter. Pointer code only (job-callable parts).</summary>
    internal static unsafe class EnableOps
    {
        /// <summary>Rows per chunk never exceed 4,096, so one chunk's mask has at most 64 words.</summary>
        public const int MaxMaskWords = 64;
        public const int MaxFilters = 3 * QueryDesc.MaxTypes;
        public const byte KindEnabled = 1;   // row must have the component enabled
        public const byte KindDisabled = 2;  // row must have it disabled (WithDisabled; Without of an enableable type when present)

        /// <summary>Stack bytes a caller reserves for one <see cref="ArchFilter"/> plus one chunk mask.</summary>
        public static int ScratchBytes => sizeof(ArchFilter) + MaxMaskWords * sizeof(ulong) + 8;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int* Counts(ArchetypeData* a, ChunkHeader* c) => (int*)((byte*)c + a->EnableOffset);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ulong* BitsOf(ArchetypeData* a, ChunkHeader* c, int slot)
            => (ulong*)((byte*)c + a->EnableBitsOffset) + (long)slot * a->EnableWords;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Get(ulong* bits, int row) => (bits[row >> 6] & (1UL << (row & 63))) != 0;

        // ------------------------------------------------------------------ row maintenance (main thread, structural)

        /// <summary>A new row (rows past the old count) starts with every enableable component enabled.</summary>
        public static void InitRow(ArchetypeData* a, ChunkHeader* c, int row)
        {
            ulong bit = 1UL << (row & 63);
            int w = row >> 6;
            for (int s = 0; s < a->EnableableCount; s++)
                BitsOf(a, c, s)[w] |= bit;
        }

        public static void InitRange(ArchetypeData* a, ChunkHeader* c, int start, int count)
        {
            for (int s = 0; s < a->EnableableCount; s++)
                Bits.SetRange(BitsOf(a, c, s), start, count);
        }

        /// <summary>Clears the disabled counts of a chunk that was just handed to <paramref name="a"/>.</summary>
        public static void InitChunk(ArchetypeData* a, ChunkHeader* c)
        {
            int* counts = Counts(a, c);
            for (int s = 0; s < a->EnableableCount; s++) counts[s] = 0;
        }

        /// <summary>
        /// Row <paramref name="row"/> of <paramref name="c"/> leaves; the archetype's last row (<paramref name="last"/>,
        /// <paramref name="lastRow"/>) moves into it unless it is that row.
        /// </summary>
        public static void RemoveRow(ArchetypeData* a, ChunkHeader* c, int row, ChunkHeader* last, int lastRow)
        {
            int* cc = Counts(a, c);
            int* lc = Counts(a, last);
            bool move = last != c || lastRow != row;
            ulong hbit = 1UL << (row & 63), lbit = 1UL << (lastRow & 63);
            for (int s = 0; s < a->EnableableCount; s++)
            {
                ulong* hb = BitsOf(a, c, s);
                if ((hb[row >> 6] & hbit) == 0) cc[s]--;
                if (!move) continue;
                ulong* lb = BitsOf(a, last, s);
                if ((lb[lastRow >> 6] & lbit) != 0) hb[row >> 6] |= hbit;
                else
                {
                    hb[row >> 6] &= ~hbit;
                    lc[s]--;
                    cc[s]++;
                }
            }
        }

        /// <summary>
        /// Writes the enable bits of new row <paramref name="dstRow"/> in <paramref name="dc"/> (archetype
        /// <paramref name="dst"/>) from row <paramref name="srcRow"/> of <paramref name="sc"/> (archetype <paramref name="src"/>);
        /// types src lacks start enabled. The source row is left as it is.
        /// </summary>
        public static void CopyRow(ArchetypeData* src, ChunkHeader* sc, int srcRow, ArchetypeData* dst, ChunkHeader* dc, int dstRow)
        {
            int* dcount = Counts(dst, dc);
            ulong dbit = 1UL << (dstRow & 63);
            for (int s = 0; s < dst->EnableableCount; s++)
            {
                ulong* db = BitsOf(dst, dc, s);
                int ss = SourceSlot(src, dst, s);
                if (ss < 0 || Get(BitsOf(src, sc, ss), srcRow)) db[dstRow >> 6] |= dbit;
                else
                {
                    db[dstRow >> 6] &= ~dbit;
                    dcount[s]++;
                }
            }
        }

        /// <summary>Like <see cref="CopyRow"/> for a run of new rows (bulk moves).</summary>
        public static void CopyRange(ArchetypeData* src, ChunkHeader* sc, int srcStart, ArchetypeData* dst, ChunkHeader* dc, int dstStart, int count)
        {
            int* dcount = Counts(dst, dc);
            for (int s = 0; s < dst->EnableableCount; s++)
            {
                ulong* db = BitsOf(dst, dc, s);
                int ss = SourceSlot(src, dst, s);
                if (ss < 0 || Counts(src, sc)[ss] == 0)
                {
                    Bits.SetRange(db, dstStart, count);
                    continue;
                }
                ulong* sb = BitsOf(src, sc, ss);
                int zeros = 0;
                for (int i = 0; i < count; i++)
                {
                    int d = dstStart + i;
                    ulong bit = 1UL << (d & 63);
                    if (Get(sb, srcStart + i)) db[d >> 6] |= bit;
                    else
                    {
                        db[d >> 6] &= ~bit;
                        zeros++;
                    }
                }
                dcount[s] += zeros;
            }
        }

        /// <summary>Recomputes a chunk's disabled counts from its bits over its current rows (after rows left or moved in bulk).</summary>
        public static void Recount(ArchetypeData* a, ChunkHeader* c)
        {
            int n = c->Count;
            int full = n >> 6, rest = n & 63;
            int* counts = Counts(a, c);
            for (int s = 0; s < a->EnableableCount; s++)
            {
                ulong* b = BitsOf(a, c, s);
                int ones = 0;
                for (int i = 0; i < full; i++) ones += Bits.PopCount(b[i]);
                if (rest != 0) ones += Bits.PopCount(b[full] & ((1UL << rest) - 1));
                counts[s] = n - ones;
            }
        }

        /// <summary>Moves the bits of a row between two chunks of one archetype: <paramref name="fromRow"/> already left <paramref name="from"/>.</summary>
        public static void MoveRowWithin(ArchetypeData* a, ChunkHeader* from, int fromRow, ChunkHeader* to, int toRow)
        {
            int* fc = Counts(a, from);
            int* tc = Counts(a, to);
            ulong tbit = 1UL << (toRow & 63);
            for (int s = 0; s < a->EnableableCount; s++)
            {
                ulong* tb = BitsOf(a, to, s);
                if (Get(BitsOf(a, from, s), fromRow)) tb[toRow >> 6] |= tbit;
                else
                {
                    tb[toRow >> 6] &= ~tbit;
                    fc[s]--;
                    tc[s]++;
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int SourceSlot(ArchetypeData* src, ArchetypeData* dst, int dstSlot)
        {
            int col = WorldOps.ColumnOf(src, dst->Types[dst->EnableColumns[dstSlot]]);
            return col < 0 ? -1 : src->EnableSlot[col];
        }

        // ------------------------------------------------------------------ per-entity toggling (job-callable)

        /// <summary>
        /// Sets one row's bit with a compare-and-swap (rows of one word may be toggled from several threads) and keeps the
        /// chunk's disabled count. Returns true when the bit changed.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool SetAtomic(ArchetypeData* a, ChunkHeader* c, int slot, int row, bool enabled)
        {
            long* word = (long*)(BitsOf(a, c, slot) + (row >> 6));
            long bit = (long)(1UL << (row & 63));
            long old = Volatile.Read(ref *word);
            while (true)
            {
                bool isSet = (old & bit) != 0;
                if (isSet == enabled) return false;
                long next = enabled ? old | bit : old & ~bit;
                long seen = Interlocked.CompareExchange(ref *word, next, old);
                if (seen == old) break;
                old = seen;
            }
            int* count = Counts(a, c) + slot;
            if (enabled) Interlocked.Decrement(ref *count);
            else Interlocked.Increment(ref *count);
            return true;
        }

        // ------------------------------------------------------------------ query filter

        /// <summary>
        /// Resolves the query's enabled-state constraints and its change filter (against <paramref name="since"/>) for an
        /// archetype the query matches.
        /// </summary>
        public static void Resolve(QueryData* q, ArchetypeData* a, ArchFilter* f, uint since)
        {
            Resolve(q, a, f);
            if (q->ChangeCount == 0 && q->OrderFilter == 0) return;
            int n = 0;
            for (int i = 0; i < q->ChangeCount; i++)
            {
                int col = WorldOps.ColumnOf(a, q->ChangeType[i]);
                if (col >= 0) f->ChangeCol[n++] = col;
            }
            f->ChangeCount = q->ChangeCount == 0 ? 0 : (n == 0 ? -1 : n);
            f->OrderFilter = q->OrderFilter;
            f->Since = since;
            f->Active = 1;
        }

        /// <summary>True when one of the resolved change-filter columns of the chunk changed after the filter's version.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool ChunkChanged(ArchFilter* f, ChunkHeader* c)
        {
            if (f->OrderFilter != 0 && (int)(c->OrderVersion - f->Since) > 0) return true;
            uint* versions = (uint*)((byte*)c + ChunkHeader.VersionsOffset);
            for (int i = 0; i < f->ChangeCount; i++) // -1: none
                if ((int)(versions[f->ChangeCol[i]] - f->Since) > 0) return true;
            return false;
        }

        /// <summary>Resolves only the query's enabled-state constraints against an archetype the query matches (no change filter).</summary>
        public static void Resolve(QueryData* q, ArchetypeData* a, ArchFilter* f)
        {
            f->Count = 0;
            f->AnyCount = 0;
            f->Active = 0;
            f->ChangeCount = 0;
            f->OrderFilter = 0;
            if ((q->FilterCount | q->HasEnableableAny) == 0 || a->EnableableCount == 0) return;
            for (int k = 0; k < q->FilterCount; k++)
            {
                int col = WorldOps.ColumnOf(a, q->FilterType[k]);
                if (col < 0) continue; // an enableable Without type the archetype lacks
                f->Slot[f->Count] = a->EnableSlot[col];
                f->Kind[f->Count] = q->FilterKind[k];
                f->Count++;
            }
            if (q->HasEnableableAny != 0)
            {
                bool always = false;
                int n = 0;
                for (int i = 0; i < q->Desc.AnyCount; i++)
                {
                    int col = WorldOps.ColumnOf(a, q->Desc.GetAny(i));
                    if (col < 0) continue;
                    int slot = a->EnableSlot[col];
                    if (slot < 0) { always = true; break; }
                    f->AnySlot[n++] = slot;
                }
                f->AnyCount = always ? 0 : n;
            }
            f->Active = f->Count > 0 || f->AnyCount > 0 ? 1 : 0;
        }

        /// <summary>
        /// Evaluates a resolved filter on one chunk (the change filter first: an unchanged chunk returns 0). Returns -1 when every row passes (no mask needed), 0 when no row
        /// passes, 1 when <paramref name="mask"/> (at least <see cref="MaxMaskWords"/> words) holds the passing rows, with
        /// the bits of rows past the count cleared.
        /// </summary>
        public static int Evaluate(ArchFilter* f, ArchetypeData* a, ChunkHeader* c, ulong* mask)
        {
            if (f->Active == 0) return -1;
            if (f->ChangeCount != 0 || f->OrderFilter != 0)
            {
                if (!ChunkChanged(f, c)) return 0;
                if ((f->Count | f->AnyCount) == 0) return -1;
            }
            int n = c->Count;
            int words = (n + 63) >> 6;
            int* counts = Counts(a, c);
            bool built = false;
            for (int k = 0; k < f->Count; k++)
            {
                int s = f->Slot[k];
                int d = counts[s];
                ulong* b = BitsOf(a, c, s);
                if (f->Kind[k] == KindEnabled)
                {
                    if (d == 0) continue;
                    if (d >= n) return 0;
                    if (!built) { for (int w = 0; w < words; w++) mask[w] = b[w]; built = true; }
                    else for (int w = 0; w < words; w++) mask[w] &= b[w];
                }
                else
                {
                    if (d >= n) continue;
                    if (d == 0) return 0;
                    if (!built) { for (int w = 0; w < words; w++) mask[w] = ~b[w]; built = true; }
                    else for (int w = 0; w < words; w++) mask[w] &= ~b[w];
                }
            }
            if (f->AnyCount > 0)
            {
                bool all = false, any = false;
                for (int k = 0; k < f->AnyCount; k++)
                {
                    int d = counts[f->AnySlot[k]];
                    if (d == 0) { all = true; break; }
                    if (d < n) any = true;
                }
                if (!all)
                {
                    if (!any) return 0;
                    if (!built)
                    {
                        for (int w = 0; w < words; w++) mask[w] = 0;
                        for (int k = 0; k < f->AnyCount; k++)
                        {
                            ulong* b = BitsOf(a, c, f->AnySlot[k]);
                            for (int w = 0; w < words; w++) mask[w] |= b[w];
                        }
                        built = true;
                    }
                    else
                    {
                        for (int w = 0; w < words; w++)
                        {
                            ulong acc = 0;
                            for (int k = 0; k < f->AnyCount; k++) acc |= BitsOf(a, c, f->AnySlot[k])[w];
                            mask[w] &= acc;
                        }
                    }
                }
            }
            if (!built) return -1;
            if ((n & 63) != 0) mask[words - 1] &= (1UL << (n & 63)) - 1;
            return 1;
        }

        /// <summary>Number of set bits in the first <paramref name="count"/> bits of a mask built by <see cref="Evaluate"/>.</summary>
        public static int CountMask(ulong* mask, int count)
        {
            int words = (count + 63) >> 6, n = 0;
            for (int w = 0; w < words; w++) n += Bits.PopCount(mask[w]);
            return n;
        }

        /// <summary>
        /// Finds the next run of set bits at or after <paramref name="pos"/> and below <paramref name="end"/>. Returns false
        /// when there is none. Advances <paramref name="pos"/> past the run.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool NextRun(ulong* mask, ref int pos, int end, out int runStart, out int runEnd)
        {
            runStart = runEnd = 0;
            if (pos >= end) return false;
            int w = pos >> 6;
            ulong m = mask[w] & (~0UL << (pos & 63));
            while (m == 0)
            {
                w++;
                if ((w << 6) >= end) { pos = end; return false; }
                m = mask[w];
            }
            int s = (w << 6) + Bits.TrailingZeroCount(m);
            if (s >= end) { pos = end; return false; }
            ulong z = ~m & (~0UL << (s & 63));
            while (z == 0)
            {
                w++;
                if ((w << 6) >= end) { runStart = s; runEnd = end; pos = end; return true; }
                z = ~mask[w];
            }
            int e = (w << 6) + Bits.TrailingZeroCount(z);
            if (e > end) e = end;
            runStart = s;
            runEnd = e;
            pos = e;
            return true;
        }
    }
}
