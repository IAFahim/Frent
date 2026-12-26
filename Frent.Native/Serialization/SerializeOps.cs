using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace Frent.Native
{
    /// <summary>
    /// Header of a serialized world (64 bytes, machine byte order). The rest of the stream, at 8-byte aligned positions
    /// relative to the header: the type table, the blob table and one block per archetype (see DESIGN.md, "World
    /// serialization").
    /// </summary>
    [StructLayout(LayoutKind.Explicit, Size = SerializeOps.HeaderSize)]
    internal struct WorldFileHeader
    {
        [FieldOffset(0)] public uint Magic;
        [FieldOffset(4)] public ushort Version;
        [FieldOffset(6)] public ushort HeaderSize;
        [FieldOffset(8)] public uint ByteOrder;
        [FieldOffset(12)] public uint Flags;
        [FieldOffset(16)] public long TotalLength;
        [FieldOffset(24)] public ulong Checksum;     // BlobHash of bytes [HeaderSize, TotalLength) when Flags has FlagChecksum
        [FieldOffset(32)] public int TypeCount;
        [FieldOffset(36)] public int ArchetypeCount;
        [FieldOffset(40)] public int BlobCount;
        [FieldOffset(44)] public int Reserved;
        [FieldOffset(48)] public long EntityCount;
        [FieldOffset(56)] public long Reserved2;
    }

    /// <summary>Saved entity index -> the entity created for it (SavedVersion 0 = the index was not saved).</summary>
    internal struct LoadRemapEntry
    {
        public int SavedVersion;
        public int NewIndex;
        public int NewVersion;
        public int Key;          // sparse table: saved index, -1 = empty slot
    }

    /// <summary>
    /// Saved entity index -> <see cref="LoadRemapEntry"/>: a dense array when the saved indices are compact (a whole world),
    /// an open-addressing table when they are sparse (a subset, or indices far above the entity count).
    /// </summary>
    internal unsafe struct LoadRemapTable
    {
        public LoadRemapEntry* Entries;
        public int Length;       // dense: max index + 1; sparse: capacity (power of two)
        public bool Sparse;
        public long Bytes;

        public static LoadRemapTable Create(in NativeAllocator alloc, int maxIndex, long entityCount)
        {
            var t = new LoadRemapTable();
            long dense = (long)maxIndex + 1;
            if (dense <= Math.Max(4 * entityCount, 1 << 16))
            {
                t.Length = (int)dense;
            }
            else
            {
                t.Sparse = true;
                long cap = 16;
                while (cap < 2 * entityCount) cap *= 2;
                t.Length = (int)cap;
            }
            t.Bytes = Math.Max(t.Length, 1) * (long)sizeof(LoadRemapEntry);
            t.Entries = (LoadRemapEntry*)Mem.AllocZeroed(alloc, t.Bytes);
            if (t.Sparse)
                for (int i = 0; i < t.Length; i++) t.Entries[i].Key = -1;
            return t;
        }

        /// <summary>The entry of a saved index (created empty when absent).</summary>
        public readonly LoadRemapEntry* GetOrAdd(int index)
        {
            if (!Sparse) return Entries + index;
            int mask = Length - 1;
            int i = (int)(((uint)index * 0x9E3779B1u) >> 7) & mask;
            while (true)
            {
                LoadRemapEntry* e = Entries + i;
                if (e->Key == index) return e;
                if (e->Key == -1)
                {
                    e->Key = index;
                    return e;
                }
                i = (i + 1) & mask;
            }
        }

        /// <summary>The entry of a saved index, or null.</summary>
        public readonly LoadRemapEntry* Find(int index)
        {
            if (!Sparse) return (uint)index < (uint)Length ? Entries + index : null;
            int mask = Length - 1;
            int i = (int)(((uint)index * 0x9E3779B1u) >> 7) & mask;
            while (true)
            {
                LoadRemapEntry* e = Entries + i;
                if (e->Key == index) return e;
                if (e->Key == -1) return null;
                i = (i + 1) & mask;
            }
        }

        public void Dispose(in NativeAllocator alloc)
        {
            if (Entries != null) Mem.Free(alloc, Entries, Bytes);
            Entries = null;
        }
    }

    /// <summary>World save/load (main thread). See <see cref="WorldSerializer"/>.</summary>
    internal static unsafe class SerializeOps
    {
        public const int HeaderSize = 64;
        public const uint ByteOrderMark = 0x01020304;
        public const uint SwappedByteOrderMark = 0x04030201;
        public const uint FlagChecksum = 1;

        private struct Run
        {
            public ChunkHeader* Chunk;
            public int Start;     // write: first row of the run in the chunk; read: row in the chunk
            public int Count;
            public int Done;      // read: rows of the archetype block before this run
        }

        private struct Selection
        {
            public ArchetypeData* A;
            public int RunStart;
            public int RunCount;
            public int Count;
        }

        private ref struct SaveScratch<T> where T : unmanaged
        {
            private Span<T> _values;
            private T* _native;
            public int Count { get; private set; }
            public readonly ReadOnlySpan<T> Values => _values[..Count];

            public SaveScratch(Span<T> values) => _values = values;

            public void Add(in T value)
            {
                if (Count == _values.Length) Grow();
                _values[Count++] = value;
            }

            private void Grow()
            {
                int length = checked(_values.Length * 2);
                var a = NativeAllocator.Default;
                var p = (T*)Mem.Alloc(a, (long)length * sizeof(T));
                var values = new Span<T>(p, length);
                _values.CopyTo(values);
                Mem.Free(a, _native, (long)_values.Length * sizeof(T));
                _values = values;
                _native = p;
            }

            public readonly void Dispose() => Mem.Free(NativeAllocator.Default, _native, (long)_values.Length * sizeof(T));
        }

        // ================================================================== write

        public static void Write(WorldData* w, QueryData* q, NativeByteWriter writer, bool checksum)
        {
            if (w->Jobs != null && w->Jobs->InFlight != 0) JobSync.CompleteAll(w); // a running job could change rows while they are copied
            var selections = new SaveScratch<Selection>(stackalloc Selection[16]);
            var runs = new SaveScratch<Run>(stackalloc Run[64]);
            try
            {
                Select(w, q, ref selections, ref runs);
                WriteSelected(w, writer, checksum, selections.Values, runs.Values);
            }
            finally
            {
                runs.Dispose();
                selections.Dispose();
            }
        }

        private static void WriteSelected(WorldData* w, NativeByteWriter writer, bool checksum,
            ReadOnlySpan<Selection> sels, ReadOnlySpan<Run> runs)
        {
#if FRENT_SAFETY
            // the world waited for its own jobs; a job it does not track (NativeJobs with a lookup) must not write what is copied
            foreach (Selection s in sels)
                for (int i = 0; i < s.A->TypeCount; i++) SafetyRegistry.MainRead(w, s.A->Types[i]);
#endif

            var typeIds = new Dictionary<int, int>();
            var types = new List<TypeIdentity>();
            long estimate = HeaderSize;
            foreach (Selection s in sels)
            {
                ArchetypeData* a = s.A;
                estimate += 64 + (long)s.Count * (sizeof(Entity) + 8);
                for (int col = 0; col < a->TypeCount; col++)
                {
                    int ti = a->Types[col];
                    if (!typeIds.TryGetValue(ti, out int fid))
                    {
                        fid = types.Count;
                        typeIds.Add(ti, fid);
                        types.Add(TypeIdentity.Get(ti));
                    }
                    TypeIdentity id = types[fid];
                    if ((id.Kind & TypeIdentity.KindShared) != 0) estimate += id.Size + 8;
                    else if ((id.Kind & TypeIdentity.KindChunk) != 0) estimate += (long)(s.RunCount + 1) * (id.Size + 16);
                    else estimate += (long)s.Count * ((id.Kind & TypeIdentity.KindBuffer) != 0 ? sizeof(int) : id.Size);
                }
            }

            var blobs = new BlobTable();
            foreach (Selection s in sels)
            {
                ArchetypeData* a = s.A;
                for (int col = 0; col < a->TypeCount; col++)
                {
                    TypeIdentity id = types[typeIds[a->Types[col]]];
                    if (id.BlobOffsets.Length == 0) continue;
                    if ((id.Kind & TypeIdentity.KindShared) != 0)
                    {
                        byte* v = SharedOps.ValuePtr(w, a->Types[col], a->SharedValues[col]);
                        if (v != null) foreach (int o in id.BlobOffsets) blobs.Add(*(byte**)(v + o));
                    }
                    else if ((id.Kind & TypeIdentity.KindChunk) != 0)
                    {
                        foreach (Run run in runs.Slice(s.RunStart, s.RunCount))
                            foreach (int o in id.BlobOffsets) blobs.Add(*(byte**)((byte*)run.Chunk + a->Offsets[col] + o));
                    }
                    else ScanBlobs(a, runs.Slice(s.RunStart, s.RunCount), col, id, blobs);
                }
            }
            estimate += types.Count * 160L + blobs.Bytes;

            long start = writer.Length;
            writer.EnsureCapacity(start + estimate);
            Mem.Clear(writer.Allocate(HeaderSize), HeaderSize);

            // type table
            foreach (TypeIdentity id in types)
            {
                WriteString(writer, id.Name);
                WriteString(writer, id.Assembly);
                Align8(writer, start);
                writer.Write(id.Size);
                writer.Write(id.Kind);
                writer.Write(id.LayoutHash);
                writer.Write(id.EntityOffsets.Length);
                writer.Write(id.BlobOffsets.Length);
                foreach (int o in id.EntityOffsets) writer.Write(o);
                foreach (int o in id.BlobOffsets) writer.Write(o);
                Align8(writer, start);
            }

            // blob table: each distinct blob once
            foreach (IntPtr root in blobs.Roots)
            {
                var h = (BlobHeader*)((byte*)root - BlobHeader.Size);
                writer.Write(h->Hash);
                writer.Write(h->Length);
                writer.Write(h->RootSize);
                writer.WriteBytes((byte*)root, h->Length);
                Align8(writer, start);
            }

            long entities = 0;
            foreach (Selection s in sels)
            {
                WriteArchetype(w, writer, start, s, runs.Slice(s.RunStart, s.RunCount), types, typeIds, blobs);
                entities += s.Count;
            }

            long total = writer.Length - start;
            var hdr = (WorldFileHeader*)(writer.GetUnsafePtr() + start);
            hdr->Magic = WorldSerializer.Magic;
            hdr->Version = WorldSerializer.FormatVersion;
            hdr->HeaderSize = HeaderSize;
            hdr->ByteOrder = ByteOrderMark;
            hdr->Flags = checksum ? FlagChecksum : 0;
            hdr->TotalLength = total;
            hdr->TypeCount = types.Count;
            hdr->ArchetypeCount = sels.Length;
            hdr->BlobCount = blobs.Roots.Count;
            hdr->EntityCount = entities;
            if (checksum) hdr->Checksum = Checksum((byte*)hdr + HeaderSize, total - HeaderSize);
        }

        private static void Select(WorldData* w, QueryData* q, scoped ref SaveScratch<Selection> result, scoped ref SaveScratch<Run> runs)
        {
            if (q == null)
            {
                for (int i = 0; i < w->ArchetypeCount; i++)
                {
                    ArchetypeData* a = w->Archetypes[i];
                    if (a->EntityCount == 0) continue;
                    var s = new Selection { A = a, RunStart = runs.Count, Count = a->EntityCount };
                    for (int ci = 0; ci < a->ChunkCount; ci++)
                        runs.Add(new Run { Chunk = a->Chunks[ci], Start = 0, Count = a->Chunks[ci]->Count });
                    s.RunCount = runs.Count - s.RunStart;
                    result.Add(s);
                }
                return;
            }

            WorldOps.UpdateMatches(w, q);
            byte* scratch = stackalloc byte[EnableOps.ScratchBytes];
            var filter = (ArchFilter*)scratch;
            var mask = (ulong*)Mem.AlignUp8(scratch + sizeof(ArchFilter));
            for (int i = 0; i < q->MatchCount; i++)
            {
                ArchetypeData* a = q->Matches[i];
                if (a->EntityCount == 0) continue;
                var s = new Selection { A = a, RunStart = runs.Count };
                bool filtered = WorldOps.HasFilter(q, a);
                if (filtered) EnableOps.Resolve(q, a, filter);
                for (int ci = 0; ci < a->ChunkCount; ci++)
                {
                    ChunkHeader* c = a->Chunks[ci];
                    int r = filtered ? EnableOps.Evaluate(filter, a, c, mask) : -1;
                    if (r == 0) continue;
                    if (r < 0)
                    {
                        runs.Add(new Run { Chunk = c, Start = 0, Count = c->Count });
                        s.Count += c->Count;
                        continue;
                    }
                    int pos = 0;
                    while (EnableOps.NextRun(mask, ref pos, c->Count, out int rs, out int re))
                    {
                        runs.Add(new Run { Chunk = c, Start = rs, Count = re - rs });
                        s.Count += re - rs;
                    }
                }
                s.RunCount = runs.Count - s.RunStart;
                if (s.Count > 0) result.Add(s);
            }
        }

        /// <summary>Distinct blobs referenced by the saved components: deduplicated by pointer, then by content.</summary>
        private sealed class BlobTable
        {
            public readonly List<IntPtr> Roots = new List<IntPtr>();
            public long Bytes;
            private readonly Dictionary<IntPtr, int> _byPointer = new Dictionary<IntPtr, int>();
            private readonly Dictionary<ulong, List<int>> _byHash = new Dictionary<ulong, List<int>>();

            /// <summary>File id of the blob at <paramref name="root"/> (adding it if new); -1 for null.</summary>
            public int Add(byte* root)
            {
                if (root == null) return -1;
                if (_byPointer.TryGetValue((IntPtr)root, out int id)) return id;
                var h = (BlobHeader*)(root - BlobHeader.Size);
                if (_byHash.TryGetValue(h->Hash, out List<int>? same))
                {
                    foreach (int other in same)
                    {
                        var oh = (BlobHeader*)((byte*)Roots[other] - BlobHeader.Size);
                        if (oh->Length == h->Length && oh->RootSize == h->RootSize
                            && new ReadOnlySpan<byte>(root, h->Length).SequenceEqual(new ReadOnlySpan<byte>((byte*)Roots[other], h->Length)))
                        {
                            _byPointer.Add((IntPtr)root, other);
                            return other;
                        }
                    }
                }
                else
                {
                    same = new List<int>(1);
                    _byHash.Add(h->Hash, same);
                }
                id = Roots.Count;
                Roots.Add((IntPtr)root);
                same.Add(id);
                _byPointer.Add((IntPtr)root, id);
                Bytes += 24 + h->Length;
                return id;
            }

            public int IdOf(byte* root) => root == null ? -1 : _byPointer[(IntPtr)root];
        }

        private static void ScanBlobs(ArchetypeData* a, ReadOnlySpan<Run> runs, int col, TypeIdentity id, BlobTable blobs)
        {
            int off = a->Offsets[col], stride = a->Sizes[col];
            bool buffer = (id.Kind & TypeIdentity.KindBuffer) != 0;
            int elem = id.Size;
            int[] offsets = id.BlobOffsets;
            foreach (Run run in runs)
            {
                byte* p = (byte*)run.Chunk + off + (long)run.Start * stride;
                for (int r = 0; r < run.Count; r++, p += stride)
                {
                    if (!buffer)
                    {
                        foreach (int o in offsets) blobs.Add(*(byte**)(p + o));
                        continue;
                    }
                    var h = (BufferHeader*)p;
                    byte* data = h->Pointer != null ? h->Pointer : p + BufferHeader.Size;
                    for (int e = 0; e < h->Length; e++)
                        foreach (int o in offsets) blobs.Add(*(byte**)(data + (long)e * elem + o));
                }
            }
        }

        /// <summary>Replaces blob pointers in <paramref name="count"/> copied elements by file ids + 1 (0 = null).</summary>
        private static void PatchBlobsOut(byte* p, int count, int stride, int[] offsets, BlobTable blobs)
        {
            for (int r = 0; r < count; r++, p += stride)
                foreach (int o in offsets)
                    *(nuint*)(p + o) = (nuint)(blobs.IdOf(*(byte**)(p + o)) + 1); // pointer-sized: an 8-byte store would overwrite the next field on 32-bit
        }

        private static void WriteArchetype(WorldData* w, NativeByteWriter writer, long start, Selection s, ReadOnlySpan<Run> runs,
            List<TypeIdentity> types, Dictionary<int, int> typeIds, BlobTable blobs)
        {
            ArchetypeData* a = s.A;
            int n = s.Count, tc = a->TypeCount;
            writer.Write(tc);
            writer.Write(n);
            long sizePos = writer.Length;
            writer.Write(0L);
            for (int col = 0; col < tc; col++) writer.Write(typeIds[a->Types[col]]);
            Align8(writer, start);

            // format 2: the block's shared values (one per shared column, in column order), then the chunk component values
            // of every saved chunk (segments: the first block row of each saved chunk, then per segment one value per chunk
            // column in column order). Values are 8-byte aligned; blob pointers become blob ids + 1.
            if (a->SharedCount != 0)
            {
                for (int col = 0; col < tc; col++)
                {
                    if (a->SharedValues[col] < 0) continue;
                    TypeIdentity id = types[typeIds[a->Types[col]]];
                    byte* dst = writer.Allocate(id.Size);
                    byte* v = SharedOps.ValuePtr(w, a->Types[col], a->SharedValues[col]);
                    if (v != null) Mem.Copy(dst, v, id.Size);
                    else Mem.Clear(dst, id.Size);
                    if (id.BlobOffsets.Length != 0) PatchBlobsOut(dst, 1, id.Size, id.BlobOffsets, blobs);
                    Align8(writer, start);
                }
            }
            if (a->ChunkColumnCount != 0) WriteChunkValues(writer, start, a, runs, types, typeIds, blobs);

            // entity ids as saved (index and version); references inside components are remapped against them on load
            var ep = (Entity*)writer.Allocate((long)n * sizeof(Entity));
            EntityRecord* table = w->Entities;
            foreach (Run run in runs)
            {
                int* ents = (int*)((byte*)run.Chunk + a->EntityOffset) + run.Start;
                for (int r = 0; r < run.Count; r++)
                {
                    int idx = ents[r];
                    *ep++ = new Entity(idx, table[idx].Version);
                }
            }
            Align8(writer, start);

            for (int col = 0; col < tc; col++)
            {
                TypeIdentity id = types[typeIds[a->Types[col]]];
                int off = a->Offsets[col], stride = a->Sizes[col];
                if ((id.Kind & TypeIdentity.KindBuffer) != 0)
                {
                    int elem = id.Size;
                    var lens = (int*)writer.Allocate((long)n * sizeof(int));
                    long totalElems = 0;
                    foreach (Run run in runs)
                    {
                        byte* p = (byte*)run.Chunk + off + (long)run.Start * stride;
                        for (int r = 0; r < run.Count; r++, p += stride)
                        {
                            int len = ((BufferHeader*)p)->Length;
                            *lens++ = len;
                            totalElems += len;
                        }
                    }
                    Align8(writer, start);
                    writer.Write(totalElems);
                    byte* dst = writer.Allocate(totalElems * elem);
                    foreach (Run run in runs)
                    {
                        byte* p = (byte*)run.Chunk + off + (long)run.Start * stride;
                        for (int r = 0; r < run.Count; r++, p += stride)
                        {
                            var h = (BufferHeader*)p;
                            long bytes = (long)h->Length * elem;
                            Mem.Copy(dst, h->Pointer != null ? h->Pointer : p + BufferHeader.Size, bytes);
                            if (id.BlobOffsets.Length != 0) PatchBlobsOut(dst, h->Length, elem, id.BlobOffsets, blobs);
                            dst += bytes;
                        }
                    }
                    Align8(writer, start);
                }
                else if (stride > 0)
                {
                    byte* dst = writer.Allocate((long)n * stride);
                    foreach (Run run in runs)
                    {
                        long bytes = (long)run.Count * stride;
                        Mem.Copy(dst, (byte*)run.Chunk + off + (long)run.Start * stride, bytes);
                        if (id.BlobOffsets.Length != 0) PatchBlobsOut(dst, run.Count, stride, id.BlobOffsets, blobs);
                        dst += bytes;
                    }
                    Align8(writer, start);
                }
            }

            int words = (n + 63) >> 6;
            for (int col = 0; col < tc; col++)
            {
                int slot = a->EnableSlot[col];
                if (slot < 0) continue;
                var bits = (ulong*)writer.Allocate((long)words * sizeof(ulong));
                Mem.Clear(bits, (long)words * sizeof(ulong));
                long pos = 0;
                foreach (Run run in runs)
                {
                    CopyBits(bits, pos, EnableOps.BitsOf(a, run.Chunk, slot), run.Start, run.Count);
                    pos += run.Count;
                }
            }

            *(long*)(writer.GetUnsafePtr() + sizePos) = writer.Length - (sizePos + sizeof(long));
        }

        /// <summary>The chunk component values of a block: one segment per saved chunk (runs of one chunk are consecutive).</summary>
        private static void WriteChunkValues(NativeByteWriter writer, long start, ArchetypeData* a, ReadOnlySpan<Run> runs, List<TypeIdentity> types, Dictionary<int, int> typeIds, BlobTable blobs)
        {
            int segments = 0;
            ChunkHeader* prev = null;
            foreach (Run run in runs)
            {
                if (run.Chunk != prev) segments++;
                prev = run.Chunk;
            }
            writer.Write(segments);
            writer.Write(0);
            var starts = (int*)writer.Allocate((long)segments * sizeof(int));
            int rows = 0, k = 0;
            prev = null;
            foreach (Run run in runs)
            {
                if (run.Chunk != prev) starts[k++] = rows;
                prev = run.Chunk;
                rows += run.Count;
            }
            Align8(writer, start);
            prev = null;
            foreach (Run run in runs)
            {
                if (run.Chunk == prev) continue;
                prev = run.Chunk;
                for (int col = 0; col < a->TypeCount; col++)
                {
                    if (!ChunkComponentOps.IsChunkColumn(a, col)) continue;
                    TypeIdentity id = types[typeIds[a->Types[col]]];
                    byte* dst = writer.Allocate(id.Size);
                    Mem.Copy(dst, (byte*)run.Chunk + a->Offsets[col], id.Size);
                    if (id.BlobOffsets.Length != 0) PatchBlobsOut(dst, 1, id.Size, id.BlobOffsets, blobs);
                    Align8(writer, start);
                }
            }
        }

        private static void WriteString(NativeByteWriter writer, string s)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(s);
            if (bytes.Length > ushort.MaxValue) throw new ArgumentException("A type name is too long to serialize.");
            writer.Write((ushort)bytes.Length);
            fixed (byte* b = bytes) writer.WriteBytes(b, bytes.Length);
        }

        private static void Align8(NativeByteWriter writer, long start)
        {
            long pad = (-(writer.Length - start)) & 7;
            if (pad > 0) Mem.Clear(writer.Allocate(pad), pad);
        }

        // ================================================================== checksum

        private const ulong C1 = 0x87C37B91114253D5UL, C2 = 0x4CF5AD432745937FUL;

        private static ulong Rotl(ulong v, int r) => (v << r) | (v >> (64 - r));

        /// <summary>
        /// 64-bit checksum of the stream (corruption detection, not cryptographic): four independent lanes over 32-byte
        /// blocks, each word multiplied by an odd constant, added and rotated (one multiply per 8 bytes, so it runs at
        /// memory speed), the tail through <see cref="BlobHash.Compute"/>, then a final avalanche. Plain scalar code, so
        /// every target framework computes the same value.
        /// </summary>
        public static ulong Checksum(byte* p, long length)
        {
            ulong h0 = 0x9E3779B97F4A7C15UL ^ (ulong)length * C1, h1 = h0 + C2, h2 = h0 ^ C1, h3 = h0 - C2;
            long blocks = length >> 5;
            ulong* q = (ulong*)p;
            for (long i = 0; i < blocks; i++, q += 4)
            {
                h0 = Rotl(h0 + q[0] * C1, 29);
                h1 = Rotl(h1 + q[1] * C1, 29);
                h2 = Rotl(h2 + q[2] * C1, 29);
                h3 = Rotl(h3 + q[3] * C1, 29);
            }
            ulong h = (h0 * C2) ^ Rotl(h1 * C1, 17) ^ Rotl(h2 * C2, 31) ^ Rotl(h3 * C1, 47);
            h ^= BlobHash.Compute(p + (blocks << 5), length - (blocks << 5));
            h ^= h >> 33;
            h *= 0xFF51AFD7ED558CCDUL;
            h ^= h >> 33;
            h *= 0xC4CEB9FE1A85EC53UL;
            h ^= h >> 33;
            return h;
        }

        // ================================================================== bits

        /// <summary>Copies <paramref name="count"/> bits from src[srcStart..] to dst[dstStart..].</summary>
        public static void CopyBits(ulong* dst, long dstStart, ulong* src, long srcStart, long count)
        {
            while (count > 0)
            {
                int db = (int)(dstStart & 63), sb = (int)(srcStart & 63);
                long n = 64 - (db > sb ? db : sb);
                if (n > count) n = count;
                ulong m = n == 64 ? ~0UL : (1UL << (int)n) - 1;
                ulong v = (src[srcStart >> 6] >> sb) & m;
                ulong* d = dst + (dstStart >> 6);
                *d = (*d & ~(m << db)) | (v << db);
                dstStart += n;
                srcStart += n;
                count -= n;
            }
        }

        /// <summary>Number of set bits in bits[start..start+count).</summary>
        public static int CountBits(ulong* bits, long start, long count)
        {
            int total = 0;
            while (count > 0)
            {
                int b = (int)(start & 63);
                long n = 64 - b;
                if (n > count) n = count;
                ulong m = n == 64 ? ~0UL : (1UL << (int)n) - 1;
                total += Bits.PopCount((bits[start >> 6] >> b) & m);
                start += n;
                count -= n;
            }
            return total;
        }

        // ================================================================== read

        private sealed class ReadFail : Exception
        {
            public readonly WorldReadError Error;
            public readonly string? TypeName;

            public ReadFail(WorldReadError error, string? typeName) : base(WorldSerializer.MessageOf(error))
            {
                Error = error;
                TypeName = typeName;
            }
        }

        private static ReadFail Fail(WorldReadError e, string? typeName = null) => new ReadFail(e, typeName);

        private sealed class FileType
        {
            public string Name = "";
            public ComponentType Type;
            public int Size;
            public int Kind;
            public int[] EntityOffsets = Array.Empty<int>();
            public int[] BlobOffsets = Array.Empty<int>();
            public bool IsBuffer => (Kind & TypeIdentity.KindBuffer) != 0;
            public bool IsEnableable => (Kind & TypeIdentity.KindEnableable) != 0;
            public bool IsShared => (Kind & TypeIdentity.KindShared) != 0;
            public bool IsChunk => (Kind & TypeIdentity.KindChunk) != 0;
            public bool HasColumn => !IsBuffer && !IsShared && !IsChunk && Size > 0;
        }

        private sealed class FileArch
        {
            public int[] Types = Array.Empty<int>();
            public int Count;
            public long EntityPos;
            public long[] DataPos = Array.Empty<long>();     // data column (or buffer lengths) position, -1 = tag
            public long[] ElemPos = Array.Empty<long>();     // buffer elements, -1 = not a buffer
            public long[] EnablePos = Array.Empty<long>();   // enable bitset, -1 = not enableable
            public long[] SharedPos = Array.Empty<long>();   // shared value (format 2), -1 = not shared or not stored
            public int[] ChunkOff = Array.Empty<int>();      // chunk value offset inside a segment (format 2), -1 = none
            public int SegCount;                             // saved chunks of the block (format 2, chunk components only)
            public long SegPos;                              // first block row of each saved chunk
            public long ChunkValPos;                         // segment values
            public int SegStride;                            // bytes per segment
            public bool Cleanup;                             // a cleanup-pending block (CleanupEntity)
            public ComponentType[] Sorted = Array.Empty<ComponentType>(); // local archetype types, sorted
            public int[] SortedToFile = Array.Empty<int>();  // file type position of each sorted column, -1 = the extra type
            public ArchetypeData* Local;
            public int Start;                                // first row of the loaded block in the local archetype
            public readonly List<Run> Runs = new List<Run>();
        }

        private static readonly WorldReadOptions s_defaultOptions = new WorldReadOptions();

        /// <summary>Validates the header in front of <paramref name="r"/> and returns the announced total length.</summary>
        public static WorldReadError PeekLength(ref NativeByteReader r, out long total)
        {
            total = 0;
            WorldReadError e = CheckHeader(r.Current, r.Remaining, out WorldFileHeader h);
            if (e != WorldReadError.None) return e;
            total = h.TotalLength;
            return WorldReadError.None;
        }

        private static WorldReadError CheckHeader(byte* p, long available, out WorldFileHeader h)
        {
            h = default;
            if (available < sizeof(uint)) return WorldReadError.Truncated;
            if (*(uint*)p != WorldSerializer.Magic) return WorldReadError.InvalidHeader;
            if (available < HeaderSize) return WorldReadError.Truncated;
            h = *(WorldFileHeader*)p;
            if (h.ByteOrder == SwappedByteOrderMark) return WorldReadError.ByteOrderMismatch;
            if (h.ByteOrder != ByteOrderMark) return WorldReadError.InvalidHeader;
            if (h.Version != WorldSerializer.FormatVersion && h.Version != 1) return WorldReadError.UnsupportedVersion; // 1: no shared or chunk values
            if (h.HeaderSize != HeaderSize || h.TotalLength < HeaderSize || (h.Flags & ~FlagChecksum) != 0) return WorldReadError.InvalidHeader;
            if (h.TypeCount < 0 || h.ArchetypeCount < 0 || h.BlobCount < 0 || h.EntityCount < 0) return WorldReadError.InvalidHeader;
            return WorldReadError.None;
        }

        public static bool Read(WorldData* w, ref NativeByteReader reader, WorldReadOptions? options, out WorldReadResult result, out WorldReadFailure failure)
        {
            options ??= s_defaultOptions;
            result = default;
            failure = default;
            byte* basePtr = reader.Current;
            WorldReadError he = CheckHeader(basePtr, reader.Remaining, out WorldFileHeader h);
            if (he == WorldReadError.None && h.TotalLength > reader.Remaining) he = WorldReadError.Truncated;
            if (he != WorldReadError.None)
            {
                failure.Error = he;
                return false;
            }

            LoadRemapTable remap = default;
            NativeAllocator alloc = w->Allocator;
            List<int>? interned = null; // (type, value) pairs interned by this load: released at the end when nothing holds them
            try
            {
                if ((h.Flags & FlagChecksum) != 0 && options.VerifyChecksum
                    && Checksum(basePtr + HeaderSize, h.TotalLength - HeaderSize) != h.Checksum)
                    throw Fail(WorldReadError.ChecksumMismatch);

                var r = new NativeByteReader(basePtr, h.TotalLength);
                r.Position = HeaderSize;

                // ---- pass 1: validate everything; nothing in the world changes except (empty) archetypes
                FileType[] types = ReadTypes(ref r, h.TypeCount, options, h.Version);
                LoadedBlobAssets blobSet = options.Blobs;
                var blobRoots = new IntPtr[h.BlobCount];     // existing blob, or zero when it has to be loaded
                var blobPos = new long[h.BlobCount];
                var blobLen = new int[h.BlobCount];
                var blobRootSize = new int[h.BlobCount];
                var blobHash = new ulong[h.BlobCount];
                for (int i = 0; i < h.BlobCount; i++)
                {
                    if (!r.TryRead(out ulong hash) || !r.TryRead(out int len) || !r.TryRead(out int rootSize)) throw Fail(WorldReadError.CorruptData);
                    if (len < 0 || rootSize < 0 || rootSize > len) throw Fail(WorldReadError.InvalidBlob);
                    byte* payload = r.TryReadBytes(len);
                    if (payload == null && len != 0) throw Fail(WorldReadError.CorruptData);
                    if (payload == null) payload = r.Current;
                    if (BlobHash.Compute(payload, len) != hash) throw Fail(WorldReadError.InvalidBlob);
                    blobPos[i] = payload - basePtr;
                    blobLen[i] = len;
                    blobRootSize[i] = rootSize;
                    blobHash[i] = hash;
                    if (blobSet.IsCreated) blobRoots[i] = (IntPtr)blobSet.Find(hash, payload, len);
                    if (!r.TryAlign(8)) throw Fail(WorldReadError.CorruptData);
                }

                var archs = new FileArch[h.ArchetypeCount];
                long entityTotal = 0;
                int maxIndex = -1;
                for (int i = 0; i < archs.Length; i++)
                {
                    archs[i] = ReadArchetype(ref r, basePtr, types, h.BlobCount, ref maxIndex, h.Version);
                    entityTotal += archs[i].Count;
                }
                if (r.Position != h.TotalLength || entityTotal != h.EntityCount || (long)w->EntityCount + entityTotal > int.MaxValue)
                    throw Fail(WorldReadError.CorruptData);

                // saved id -> new entity, needed only when some loaded type holds Entity fields (a saved id appearing twice
                // is corrupt only then: without references the loader never looks ids up)
                bool needRemap = false;
                foreach (FileType ft in types) needRemap |= ft.EntityOffsets.Length != 0;
                if (needRemap) remap = LoadRemapTable.Create(alloc, maxIndex, entityTotal);
                int maxCount = 0;
                foreach (FileArch fa in archs)
                {
                    var ents = (Entity*)(basePtr + fa.EntityPos);
                    for (int i = 0; needRemap && i < fa.Count; i++)
                    {
                        LoadRemapEntry* m = remap.GetOrAdd(ents[i].Index);
                        if (m->SavedVersion != 0) throw Fail(WorldReadError.CorruptData); // the same entity saved twice
                        m->SavedVersion = ents[i].Version;
                    }
                    if (fa.Count > maxCount) maxCount = fa.Count;
                }

                // local archetypes (may throw when the types no longer fit into a chunk here)
                ComponentType extra = options.ExtraType;
                foreach (FileArch fa in archs) PrepareArchetype(w, fa, types, extra);

                // ---- pass 2: apply (allocation failures are the only errors left)
                if (h.BlobCount > 0 && !blobSet.IsCreated) blobSet = LoadedBlobAssets.Create(alloc);
                int newBlobs = 0;
                for (int i = 0; i < h.BlobCount; i++)
                {
                    if (blobRoots[i] != IntPtr.Zero) continue;
                    byte* payload = basePtr + blobPos[i];
                    byte* existing = blobSet.Find(blobHash[i], payload, blobLen[i]); // duplicates inside the stream
                    blobRoots[i] = (IntPtr)(existing != null ? existing : blobSet.Add(payload, blobLen[i], blobRootSize[i]));
                    if (existing == null) newBlobs++;
                }

                Entity[]? collected = options.CollectEntities ? new Entity[entityTotal] : null;
                interned = new List<int>();
                long collectedCount = 0;
                bool writeCollectedDirect = collected != null && maxCount >= 4096;
                long tmpBytes = (long)Math.Max(maxCount, 1) * sizeof(Entity);
                var tmp = writeCollectedDirect ? null : (Entity*)Mem.Alloc(alloc, tmpBytes);
                try
                {
                    foreach (FileArch fa in archs)
                    {
                        if (fa.Local->SharedCount != 0) ResolveSharedValues(w, fa, basePtr, types, blobRoots, options, interned);
                        fixed (Entity* collectedStart = writeCollectedDirect ? collected : null)
                        {
                            var created = collectedStart != null ? collectedStart + collectedCount : tmp;
                            Apply(w, fa, basePtr, types, blobRoots, created, options);
                            var ents = (Entity*)(basePtr + fa.EntityPos);
                            for (int i = 0; needRemap && i < fa.Count; i++)
                            {
                                LoadRemapEntry* m = remap.Find(ents[i].Index);
                                m->NewIndex = created[i].Index;
                                m->NewVersion = created[i].Version;
                            }
                            if (collected != null)
                            {
                                if (collectedStart == null)
                                    for (int i = 0; i < fa.Count; i++) collected[collectedCount + i] = tmp[i];
                                collectedCount += fa.Count;
                            }
                        }
                    }
                }
                finally
                {
                    if (tmp != null) Mem.Free(alloc, tmp, tmpBytes);
                }

                if (needRemap)
                {
                    foreach (FileArch fa in archs)
                        RemapEntities(fa, types, remap);
                    foreach (FileArch fa in archs)
                        if (fa.Local->SharedCount != 0) RemapSharedValues(w, fa, basePtr, types, blobRoots, remap, options.ExtraType.TypeIndex);
                }
                for (int i = 0; i < interned.Count; i += 2) SharedOps.ReleaseIfUnused(w, interned[i], interned[i + 1]);
                interned.Clear();

                result.EntityCount = (int)entityTotal;
                result.ArchetypeCount = archs.Length;
                result.BlobCount = h.BlobCount;
                result.NewBlobCount = newBlobs;
                result.Blobs = blobSet;
                result.Entities = collected;
                reader.Position += h.TotalLength;
                return true;
            }
            catch (ReadFail f)
            {
                failure.Error = f.Error;
                failure.TypeName = f.TypeName;
                return false;
            }
            finally
            {
                if (interned != null)
                    for (int i = 0; i < interned.Count; i += 2) SharedOps.ReleaseIfUnused(w, interned[i], interned[i + 1]);
                remap.Dispose(alloc);
            }
        }

        private static string ReadString(ref NativeByteReader r)
        {
            if (!r.TryRead(out ushort len)) throw Fail(WorldReadError.CorruptData);
            byte* p = r.TryReadBytes(len);
            if (p == null && len != 0) throw Fail(WorldReadError.CorruptData);
            return len == 0 ? "" : Encoding.UTF8.GetString(p, len);
        }

        private static FileType[] ReadTypes(ref NativeByteReader r, int count, WorldReadOptions options, int version)
        {
            var types = new FileType[count];
            var seen = new HashSet<int>();
            for (int i = 0; i < count; i++)
            {
                string name = ReadString(ref r);
                string asm = ReadString(ref r);
                if (!r.TryAlign(8) || !r.TryRead(out int size) || !r.TryRead(out int kind) || !r.TryRead(out ulong hash)
                    || !r.TryRead(out int ec) || !r.TryRead(out int bc))
                    throw Fail(WorldReadError.CorruptData);
                if (size < 0 || ec < 0 || bc < 0 || ec > size / 4 + 1 || bc > size / 4 + 1) throw Fail(WorldReadError.CorruptData);
                var fileEntity = new int[ec];
                var fileBlob = new int[bc];
                for (int k = 0; k < ec; k++) if (!r.TryRead(out fileEntity[k])) throw Fail(WorldReadError.CorruptData);
                for (int k = 0; k < bc; k++) if (!r.TryRead(out fileBlob[k])) throw Fail(WorldReadError.CorruptData);
                if (!r.TryAlign(8)) throw Fail(WorldReadError.CorruptData);

                Type? t = TypeIdentity.Resolve(name, asm, options.TypeResolver);
                if (t == null) throw Fail(WorldReadError.MissingType, name);
                ComponentType ct;
                try { ct = TypeRegistry.Register(t); }
                catch (ArgumentException) { throw Fail(WorldReadError.TypeChanged, name); }
                TypeIdentity local = TypeIdentity.Get(ct.TypeIndex);
                bool legacy = version == 1; // version 1 stored shared and chunk components as tags (their values load as default)
                if ((legacy ? local.LegacySize : local.Size) != size || (legacy ? local.LegacyKind : local.Kind) != kind
                    || (legacy ? local.LegacyHash : local.LayoutHash) != hash || !Same(legacy ? local.LegacyBlobOffsets : local.BlobOffsets, fileBlob))
                    throw Fail(WorldReadError.TypeChanged, name);
                if (!seen.Add(ct.TypeIndex)) throw Fail(WorldReadError.CorruptData, name); // two stored types resolve to one
                if (legacy && (ct.IsShared || ct.IsChunkComponent))
                {
                    types[i] = new FileType { Name = name, Type = ct, Size = 0, Kind = kind };
                    continue;
                }

                // entity fields: this process's offsets plus the stored ones (EntityReferences registrations may differ)
                var merged = new List<int>(local.EntityOffsets);
                foreach (int o in fileEntity)
                {
                    if (o < 0 || o > size - sizeof(Entity) || (o & 3) != 0) throw Fail(WorldReadError.CorruptData, name);
                    if (!merged.Contains(o)) merged.Add(o);
                }
                merged.Sort();
                for (int k = 1; k < merged.Count; k++)
                    if (merged[k] < merged[k - 1] + sizeof(Entity)) throw Fail(WorldReadError.TypeChanged, name);

                types[i] = new FileType
                {
                    Name = name,
                    Type = ct,
                    Size = size,
                    Kind = kind,
                    EntityOffsets = merged.ToArray(),
                    BlobOffsets = local.BlobOffsets,
                };
            }
            return types;
        }

        private static bool Same(int[] a, int[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        private static FileArch ReadArchetype(ref NativeByteReader r, byte* basePtr, FileType[] types, int blobCount, ref int maxIndex, int version)
        {
            if (!r.TryRead(out int tc) || !r.TryRead(out int n) || !r.TryRead(out long blockBytes)) throw Fail(WorldReadError.CorruptData);
            long blockStart = r.Position;
            if (tc < 0 || tc > WorldOps.MaxComponentsPerArchetype || n < 0 || blockBytes < 0 || blockBytes > r.Remaining)
                throw Fail(WorldReadError.CorruptData);
            var fa = new FileArch
            {
                Types = new int[tc],
                Count = n,
                DataPos = new long[tc],
                ElemPos = new long[tc],
                EnablePos = new long[tc],
                SharedPos = new long[tc],
                ChunkOff = new int[tc],
            };
            for (int k = 0; k < tc; k++)
            {
                if (!r.TryRead(out int id) || (uint)id >= (uint)types.Length) throw Fail(WorldReadError.CorruptData);
                for (int j = 0; j < k; j++) if (fa.Types[j] == id) throw Fail(WorldReadError.CorruptData);
                fa.Types[k] = id;
            }
            if (!r.TryAlign(8)) throw Fail(WorldReadError.CorruptData);
            ReadValues(ref r, fa, types, blobCount, version);

            var ents = (Entity*)r.TryReadBytes((long)n * sizeof(Entity));
            if (ents == null && n != 0) throw Fail(WorldReadError.CorruptData);
            fa.EntityPos = (byte*)ents - basePtr;
            for (int i = 0; i < n; i++)
            {
                Entity e = ents[i];
                if (e.Index < 0 || e.Version <= 0) throw Fail(WorldReadError.CorruptData);
                if (e.Index > maxIndex) maxIndex = e.Index;
            }
            if (n == 0) fa.EntityPos = r.Position;
            if (!r.TryAlign(8)) throw Fail(WorldReadError.CorruptData);

            for (int k = 0; k < tc; k++)
            {
                FileType ft = types[fa.Types[k]];
                fa.DataPos[k] = fa.ElemPos[k] = fa.EnablePos[k] = -1;
                if (ft.IsBuffer)
                {
                    fa.DataPos[k] = r.Position;
                    var lens = (int*)r.TryReadBytes((long)n * sizeof(int));
                    if (lens == null && n != 0) throw Fail(WorldReadError.CorruptData);
                    long sum = 0;
                    for (int i = 0; i < n; i++)
                    {
                        if (lens[i] < 0) throw Fail(WorldReadError.CorruptData);
                        sum += lens[i];
                    }
                    if (!r.TryAlign(8) || !r.TryRead(out long total) || total != sum) throw Fail(WorldReadError.CorruptData);
                    fa.ElemPos[k] = r.Position;
                    if (sum > r.Remaining / Math.Max(ft.Size, 1)) throw Fail(WorldReadError.CorruptData);
                    byte* elems = r.TryReadBytes(sum * ft.Size);
                    if (ft.BlobOffsets.Length != 0) CheckBlobIds(elems, sum, ft.Size, ft.BlobOffsets, blobCount);
                    if (!r.TryAlign(8)) throw Fail(WorldReadError.CorruptData);
                }
                else if (ft.HasColumn)
                {
                    fa.DataPos[k] = r.Position;
                    if (n > r.Remaining / ft.Size) throw Fail(WorldReadError.CorruptData);
                    byte* data = r.TryReadBytes((long)n * ft.Size);
                    if (ft.BlobOffsets.Length != 0) CheckBlobIds(data, n, ft.Size, ft.BlobOffsets, blobCount);
                    if (!r.TryAlign(8)) throw Fail(WorldReadError.CorruptData);
                }
            }
            long words = (n + 63L) >> 6;
            for (int k = 0; k < tc; k++)
            {
                if (!types[fa.Types[k]].IsEnableable) continue;
                fa.EnablePos[k] = r.Position;
                if (r.TryReadBytes(words * sizeof(ulong)) == null && words != 0) throw Fail(WorldReadError.CorruptData);
            }
            if (r.Position - blockStart != blockBytes) throw Fail(WorldReadError.CorruptData);
            return fa;
        }

        /// <summary>Format 2: the block's shared values and the chunk component values of each saved chunk.</summary>
        private static void ReadValues(ref NativeByteReader r, FileArch fa, FileType[] types, int blobCount, int version)
        {
            int tc = fa.Types.Length, n = fa.Count, stride = 0;
            for (int k = 0; k < tc; k++)
            {
                FileType ft = types[fa.Types[k]];
                fa.SharedPos[k] = -1;
                fa.ChunkOff[k] = -1;
                if (version < 2) continue;
                if (ft.IsShared)
                {
                    fa.SharedPos[k] = r.Position;
                    byte* v = r.TryReadBytes(ft.Size);
                    if (v == null && ft.Size != 0) throw Fail(WorldReadError.CorruptData);
                    if (ft.BlobOffsets.Length != 0) CheckBlobIds(v, 1, ft.Size, ft.BlobOffsets, blobCount);
                    if (!r.TryAlign(8)) throw Fail(WorldReadError.CorruptData);
                }
                else if (ft.IsChunk)
                {
                    fa.ChunkOff[k] = stride;
                    stride += (ft.Size + 7) & ~7;
                }
            }
            bool anyChunk = false;
            for (int k = 0; k < tc; k++) anyChunk |= fa.ChunkOff[k] >= 0;
            if (!anyChunk) return;

            if (!r.TryRead(out int segs) || !r.TryRead(out int pad) || pad != 0 || segs < 0 || segs > n || (segs == 0) != (n == 0))
                throw Fail(WorldReadError.CorruptData);
            fa.SegPos = r.Position;
            var starts = (int*)r.TryReadBytes((long)segs * sizeof(int));
            if (starts == null && segs != 0) throw Fail(WorldReadError.CorruptData);
            for (int i = 0; i < segs; i++)
                if (i == 0 ? starts[0] != 0 : starts[i] <= starts[i - 1] || starts[i] >= n) throw Fail(WorldReadError.CorruptData);
            if (!r.TryAlign(8)) throw Fail(WorldReadError.CorruptData);
            fa.SegCount = segs;
            fa.SegStride = stride;
            fa.ChunkValPos = r.Position;
            if (stride != 0 && segs > r.Remaining / stride) throw Fail(WorldReadError.CorruptData);
            byte* vals = r.TryReadBytes((long)segs * stride);
            if (vals == null && (long)segs * stride != 0) throw Fail(WorldReadError.CorruptData);
            for (int k = 0; k < tc; k++)
            {
                FileType ft = types[fa.Types[k]];
                if (fa.ChunkOff[k] < 0 || ft.BlobOffsets.Length == 0) continue;
                for (int i = 0; i < segs; i++) CheckBlobIds(vals + (long)i * stride + fa.ChunkOff[k], 1, ft.Size, ft.BlobOffsets, blobCount);
            }
        }

        /// <summary>
        /// Pass 1: the block's local archetype with every shared value at default (creating it validates the layout; pass 2
        /// picks the archetype of the stored values). A cleanup-pending block (CleanupEntity) may hold cleanup types only.
        /// </summary>
        private static void PrepareArchetype(WorldData* w, FileArch fa, FileType[] types, ComponentType extra)
        {
            int n = fa.Types.Length;
            for (int k = 0; k < n; k++) fa.Cleanup |= types[fa.Types[k]].Type.TypeIndex == w->CleanupEntityType;
            if (fa.Cleanup)
            {
                if (n == 1) throw Fail(WorldReadError.CorruptData);
                for (int k = 0; k < n; k++)
                {
                    FileType ft = types[fa.Types[k]];
                    if (ft.Type.TypeIndex != w->CleanupEntityType && !ft.Type.IsCleanup) throw Fail(WorldReadError.TypeChanged, ft.Name);
                }
            }
            bool addExtra = extra.IsValid && (!fa.Cleanup || extra.IsCleanup);
            for (int k = 0; k < n && addExtra; k++) if (types[fa.Types[k]].Type.TypeIndex == extra.TypeIndex) addExtra = false;
            int count = addExtra ? n + 1 : n;
            var sorted = new ComponentType[count];
            var map = new int[count];
            for (int k = 0; k < count; k++)
            {
                ComponentType t = k < n ? types[fa.Types[k]].Type : extra;
                int j = k - 1;
                while (j >= 0 && sorted[j].TypeIndex > t.TypeIndex)
                {
                    sorted[j + 1] = sorted[j];
                    map[j + 1] = map[j];
                    j--;
                }
                sorted[j + 1] = t;
                map[j + 1] = k < n ? k : -1;
            }
            fa.Sorted = sorted;
            fa.SortedToFile = map;
            try
            {
                fixed (ComponentType* p = sorted) fa.Local = WorldOps.GetOrCreateArchetypeSorted(w, p, count);
            }
            catch (ArgumentException)
            {
                throw Fail(WorldReadError.CorruptData);
            }
        }

        /// <summary>
        /// Pass 2: interns the block's shared values (blob ids resolved; the extra type's value overrides a stored one) and
        /// switches the block to their archetype. Values with Entity fields are interned as stored and fixed after the remap.
        /// </summary>
        private static void ResolveSharedValues(WorldData* w, FileArch fa, byte* basePtr, FileType[] types, IntPtr[] blobRoots,
            WorldReadOptions options, List<int> interned)
        {
            int count = fa.Sorted.Length;
            int* values = stackalloc int[count];
            bool any = false;
            for (int i = 0; i < count; i++)
            {
                values[i] = -1;
                ComponentType t = fa.Sorted[i];
                if (!t.IsShared) continue;
                int k = fa.SortedToFile[i];
                int size = t.ElementSize;
                byte[] tmp = new byte[size == 0 ? 1 : size];
                fixed (byte* v = tmp)
                {
                    bool set = false;
                    if (t.TypeIndex == options.ExtraType.TypeIndex && options.ExtraValue != null)
                    {
                        fixed (byte* e = options.ExtraValue) Mem.Copy(v, e, Math.Min(size, options.ExtraValue.Length));
                        set = true;
                    }
                    else if (k >= 0 && fa.SharedPos[k] >= 0)
                    {
                        FileType ft = types[fa.Types[k]];
                        Mem.Copy(v, basePtr + fa.SharedPos[k], size);
                        if (ft.BlobOffsets.Length != 0) PatchBlobsIn(v, 1, size, ft.BlobOffsets, blobRoots);
                        // Entity fields: a placeholder value (versions negated) until the remap; it cannot equal a value in
                        // use, so the block cannot share chunks (and chunk values) with other entities in the meantime
                        foreach (int o in ft.EntityOffsets)
                        {
                            var version = (int*)(v + o + sizeof(int));
                            if (*version > 0) *version = -*version;
                        }
                        set = true;
                    }
                    values[i] = set ? SharedOps.Intern(w, t, v) : 0;
                }
                if (values[i] > 0)
                {
                    interned.Add(t.TypeIndex);
                    interned.Add(values[i]);
                    any = true;
                }
            }
            if (!any) return;
            fixed (ComponentType* p = fa.Sorted) fa.Local = WorldOps.GetOrCreateArchetypeSorted(w, p, count, values);
        }

        /// <summary>
        /// After the remap: a shared value with Entity fields holds a placeholder. The block's entities move to the stored
        /// value with its fields rewritten (rare: one move per entity, in order, so chunk values follow the rows).
        /// </summary>
        private static void RemapSharedValues(WorldData* w, FileArch fa, byte* basePtr, FileType[] types, IntPtr[] blobRoots,
            in LoadRemapTable map, int extraType)
        {
            if (fa.Count == 0) return;
            var ents = (Entity*)(basePtr + fa.EntityPos);
            LoadRemapEntry* first = map.Find(ents[0].Index);
            var e0 = new Entity(first->NewIndex, first->NewVersion);
            for (int k = 0; k < fa.Types.Length; k++)
            {
                FileType ft = types[fa.Types[k]];
                if (!ft.IsShared || ft.EntityOffsets.Length == 0 || fa.SharedPos[k] < 0 || ft.Type.TypeIndex == extraType) continue;
                int idx = SharedOps.IndexOf(w, e0, ft.Type.TypeIndex);
                byte[] tmp = new byte[ft.Size];
                fixed (byte* v = tmp)
                {
                    Mem.Copy(v, basePtr + fa.SharedPos[k], ft.Size);
                    if (ft.BlobOffsets.Length != 0) PatchBlobsIn(v, 1, ft.Size, ft.BlobOffsets, blobRoots);
                    foreach (int o in ft.EntityOffsets) Remap((Entity*)(v + o), map);
                    if (SharedOps.Lookup(w, ft.Type, v) == idx) continue;
                    for (int i = 0; i < fa.Count; i++)
                    {
                        LoadRemapEntry* m = map.Find(ents[i].Index);
                        SharedOps.Set(w, new Entity(m->NewIndex, m->NewVersion), ft.Type, v);
                    }
                }
            }
        }

        private static void CheckBlobIds(byte* p, long count, int stride, int[] offsets, int blobCount)
        {
            for (long i = 0; i < count; i++, p += stride)
                foreach (int o in offsets)
                    if (*(nuint*)(p + o) > (nuint)blobCount) throw Fail(WorldReadError.CorruptData);
        }

        /// <summary>Creates the block's entities at the end of the local archetype and fills every column from the stream.</summary>
        private static void Apply(WorldData* w, FileArch fa, byte* basePtr, FileType[] types, IntPtr[] blobRoots, Entity* created, WorldReadOptions options)
        {
            ArchetypeData* a = fa.Local;
            int n = fa.Count;
            fa.Start = a->EntityCount;
            WorldOps.CreateEntities(w, a, created, n, clear: false);

            // rows of the block: every chunk but the archetype's last is full, so they are the tail [Start, Start + n)
            int cap = a->ChunkCapacity;
            long g = fa.Start;
            int done = 0;
            while (done < n)
            {
                int ci = (int)(g / cap), row = (int)(g % cap);
                int k = cap - row;
                if (k > n - done) k = n - done;
                fa.Runs.Add(new Run { Chunk = a->Chunks[ci], Start = row, Count = k, Done = done });
                done += k;
                g += k;
            }

            for (int t = 0; t < fa.Types.Length; t++)
            {
                FileType ft = types[fa.Types[t]];
                int col = WorldOps.ColumnOf(a, ft.Type.TypeIndex);
                int off = a->Offsets[col], stride = a->Sizes[col];
                if (ft.IsBuffer)
                {
                    var lens = (int*)(basePtr + fa.DataPos[t]);
                    byte* src = basePtr + fa.ElemPos[t];
                    int elem = ft.Size;
                    int inline = (stride - BufferHeader.Size) / elem;
                    int align = BufferOps.HeapAlign(a, col);
                    foreach (Run run in fa.Runs)
                    {
                        byte* p = (byte*)run.Chunk + off + (long)run.Start * stride;
                        for (int i = 0; i < run.Count; i++, p += stride)
                        {
                            var hd = (BufferHeader*)p;
                            int len = lens[run.Done + i];
                            long bytes = (long)len * elem;
                            byte* dst;
                            if (len <= inline)
                            {
                                hd->Pointer = null;
                                hd->Capacity = 0;
                                dst = p + BufferHeader.Size;
                            }
                            else
                            {
                                dst = (byte*)Mem.Alloc(w->Allocator, bytes, align);
                                hd->Pointer = dst;
                                hd->Capacity = len;
                            }
                            hd->Length = len;
                            Mem.Copy(dst, src, bytes);
                            if (ft.BlobOffsets.Length != 0) PatchBlobsIn(dst, len, elem, ft.BlobOffsets, blobRoots);
                            src += bytes;
                        }
                    }
                }
                else if (stride > 0)
                {
                    byte* src = basePtr + fa.DataPos[t];
                    foreach (Run run in fa.Runs)
                    {
                        byte* dst = (byte*)run.Chunk + off + (long)run.Start * stride;
                        Mem.Copy(dst, src + (long)run.Done * stride, (long)run.Count * stride);
                        if (ft.BlobOffsets.Length != 0) PatchBlobsIn(dst, run.Count, stride, ft.BlobOffsets, blobRoots);
                    }
                }

                if (ft.IsChunk && fa.ChunkOff[t] >= 0)
                {
                    // one value per saved chunk: a chunk opened by this load takes the value of the saved chunk its first row
                    // came from (rows appended to a chunk that already held entities keep that chunk's value)
                    var starts = (int*)(basePtr + fa.SegPos);
                    int seg = 0;
                    foreach (Run run in fa.Runs)
                    {
                        while (seg + 1 < fa.SegCount && starts[seg + 1] <= run.Done) seg++;
                        if (run.Start != 0) continue;
                        byte* dst = (byte*)run.Chunk + off;
                        Mem.Copy(dst, basePtr + fa.ChunkValPos + (long)seg * fa.SegStride + fa.ChunkOff[t], ft.Size);
                        if (ft.BlobOffsets.Length != 0) PatchBlobsIn(dst, 1, ft.Size, ft.BlobOffsets, blobRoots);
                    }
                }

                if (ft.IsEnableable)
                {
                    int slot = a->EnableSlot[col];
                    var fileBits = (ulong*)(basePtr + fa.EnablePos[t]);
                    foreach (Run run in fa.Runs)
                    {
                        ulong* bits = EnableOps.BitsOf(a, run.Chunk, slot);
                        CopyBits(bits, run.Start, fileBits, run.Done, run.Count);
                        int disabled = run.Count - CountBits(bits, run.Start, run.Count);
                        EnableOps.Counts(a, run.Chunk)[slot] += disabled;
                    }
                }
            }

            ComponentType extra = options.ExtraType;
            if (extra.IsValid && extra.Size > 0)
            {
                int col = WorldOps.ColumnOf(a, extra.TypeIndex);
                if (col < 0) return; // a cleanup-pending block takes no extra type (unless it is a cleanup type)
                int off = a->Offsets[col], stride = a->Sizes[col];
                fixed (byte* v = options.ExtraValue)
                {
                    foreach (Run run in fa.Runs)
                    {
                        byte* p = (byte*)run.Chunk + off + (long)run.Start * stride;
                        for (int i = 0; i < run.Count; i++, p += stride) Mem.CopySmall(p, v, stride);
                    }
                }
            }
        }

        private static void PatchBlobsIn(byte* p, long count, int stride, int[] offsets, IntPtr[] roots)
        {
            for (long i = 0; i < count; i++, p += stride)
            {
                foreach (int o in offsets)
                {
                    ulong id = *(nuint*)(p + o);
                    *(byte**)(p + o) = id == 0 ? null : (byte*)roots[(int)id - 1];
                }
            }
        }

        /// <summary>Rewrites the Entity fields of a loaded block: saved entities -> their copies, other references -> Null.</summary>
        private static void RemapEntities(FileArch fa, FileType[] types, LoadRemapTable map)
        {
            ArchetypeData* a = fa.Local;
            for (int t = 0; t < fa.Types.Length; t++)
            {
                FileType ft = types[fa.Types[t]];
                int[] offsets = ft.EntityOffsets;
                if (offsets.Length == 0) continue;
                if (ft.IsShared) continue; // RemapSharedValues
                int col = WorldOps.ColumnOf(a, ft.Type.TypeIndex);
                int off = a->Offsets[col], stride = a->Sizes[col];
                if (ft.IsChunk)
                {
                    if (fa.ChunkOff[t] < 0) continue;
                    foreach (Run run in fa.Runs)
                        if (run.Start == 0)
                            foreach (int o in offsets) Remap((Entity*)((byte*)run.Chunk + off + o), map);
                    continue;
                }
                foreach (Run run in fa.Runs)
                {
                    byte* p = (byte*)run.Chunk + off + (long)run.Start * stride;
                    for (int i = 0; i < run.Count; i++, p += stride)
                    {
                        if (!ft.IsBuffer)
                        {
                            foreach (int o in offsets) Remap((Entity*)(p + o), map);
                            continue;
                        }
                        var hd = (BufferHeader*)p;
                        byte* data = hd->Pointer != null ? hd->Pointer : p + BufferHeader.Size;
                        for (int e = 0; e < hd->Length; e++)
                            foreach (int o in offsets) Remap((Entity*)(data + (long)e * ft.Size + o), map);
                    }
                }
            }
        }

        private static void Remap(Entity* field, in LoadRemapTable map)
        {
            Entity e = *field;
            if (e.Version <= 0 || e.Index < 0) return; // null, deferred or never-live values stay as they are
            LoadRemapEntry* m = map.Find(e.Index);
            *field = m != null && m->SavedVersion == e.Version ? new Entity(m->NewIndex, m->NewVersion) : Entity.Null;
        }
    }
}
