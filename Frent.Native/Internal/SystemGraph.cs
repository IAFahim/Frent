using System;

namespace Frent.Native
{
    /// <summary>
    /// The dependency graph of a set of systems, in one native block. Built from <see cref="SystemDesc"/> values with
    /// pointer and integer code only. Edge i -> j (i &lt; j) exists when j conflicts with i or runs after it explicitly;
    /// the stored edges are the transitive reduction. Level = longest path from a root; systems on one level never conflict.
    /// </summary>
    internal unsafe struct SystemGraphData
    {
        public int Count;
        public int LevelCount;
        public long Bytes;
        public int* DepStart;    // [Count + 1] CSR offsets into Deps
        public int* Deps;        // direct predecessors (reduced)
        public int* SuccStart;   // [Count + 1] CSR offsets into Succs
        public int* Succs;       // direct successors (reduced)
        public int* Level;       // [Count]
        public int* ByLevel;     // [Count] systems sorted by level, then index
        public int* LevelStart;  // [LevelCount + 1]
        public int* Identity;    // [Count] 0..Count-1 (handles over all or single systems)
        public int* Done;        // [Count] generation that last completed each system
        public int* Serial;
        public long* Cost;
        public int* Ready;
        public int* Remaining;   // [Count] predecessors left in the current run
    }

    internal static unsafe class SystemGraph
    {
        public static SystemGraphData* Build(in NativeAllocator alloc, SystemDesc* descs, int n)
            => Build(alloc, descs, n, null, 0);

        /// <summary>Builds the graph; <paramref name="extraEdges"/> holds <paramref name="extraCount"/> (before, after) pairs, before &lt; after.</summary>
        public static SystemGraphData* Build(in NativeAllocator alloc, SystemDesc* descs, int n, int* extraEdges, int extraCount)
        {
            int words = (n + 63) >> 6;
            long matBytes = (long)n * words * sizeof(ulong);
            var deps = (ulong*)Mem.AllocZeroed(alloc, Math.Max(8, matBytes));
            var reach = (ulong*)Mem.AllocZeroed(alloc, Math.Max(8, matBytes));
            try
            {
                // direct edges, in registration order
                for (int j = 0; j < n; j++)
                {
                    ulong* dj = deps + (long)j * words;
                    for (int i = 0; i < j; i++)
                        if (descs[j].ConflictsWith(descs[i]) || descs[j].RunsAfter(i))
                            dj[i >> 6] |= 1UL << (i & 63);
                    for (int a = 0; a < descs[j].AfterCount; a++)
                        if (descs[j].GetAfter(a).Index >= j) throw new InvalidOperationException("SystemDesc.After must name a system registered earlier.");
                }

                for (int e2 = 0; e2 < extraCount; e2++)
                {
                    int i = extraEdges[2 * e2], j = extraEdges[2 * e2 + 1];
                    if ((uint)i >= (uint)j || j >= n) throw new InvalidOperationException("Invalid order edge.");
                    deps[(long)j * words + (i >> 6)] |= 1UL << (i & 63);
                }

                // reach[j] = every system j transitively depends on
                for (int j = 0; j < n; j++)
                {
                    ulong* dj = deps + (long)j * words;
                    ulong* rj = reach + (long)j * words;
                    for (int i = 0; i < j; i++)
                    {
                        if ((dj[i >> 6] & (1UL << (i & 63))) == 0) continue;
                        ulong* ri = reach + (long)i * words;
                        for (int w = 0; w < words; w++) rj[w] |= ri[w];
                        rj[i >> 6] |= 1UL << (i & 63);
                    }
                }

                // transitive reduction: drop i from deps[j] when another direct dependency k already reaches i
                int edges = 0;
                for (int j = 0; j < n; j++)
                {
                    ulong* dj = deps + (long)j * words;
                    for (int k = 0; k < j; k++)
                    {
                        if ((dj[k >> 6] & (1UL << (k & 63))) == 0) continue;
                        ulong* rk = reach + (long)k * words;
                        for (int w = 0; w < words; w++) dj[w] &= ~rk[w];
                    }
                    for (int w = 0; w < words; w++) edges += PopCount(dj[w]);
                }

                long bytes = Mem.AlignUp(sizeof(SystemGraphData), 16)
                    + (long)sizeof(long) * n + (long)sizeof(int) * (2L * (n + 1) + 2 * edges + 7L * n + (n + 1));
                var g = (SystemGraphData*)Mem.AllocZeroed(alloc, bytes, 64);
                g->Bytes = bytes;
                g->Count = n;
                g->Cost = (long*)((byte*)g + Mem.AlignUp(sizeof(SystemGraphData), 16));
                int* p = (int*)(g->Cost + n);
                g->DepStart = p; p += n + 1;
                g->Deps = p; p += edges;
                g->SuccStart = p; p += n + 1;
                g->Succs = p; p += edges;
                g->Level = p; p += n;
                g->ByLevel = p; p += n;
                g->Identity = p; p += n;
                g->Done = p; p += n;
                g->Remaining = p; p += n;
                g->Serial = p; p += n;
                g->Ready = p; p += n;
                g->LevelStart = p; // n + 1 at most

                int e = 0;
                int maxLevel = -1;
                for (int j = 0; j < n; j++)
                {
                    g->DepStart[j] = e;
                    ulong* dj = deps + (long)j * words;
                    int level = 0;
                    for (int i = 0; i < j; i++)
                    {
                        if ((dj[i >> 6] & (1UL << (i & 63))) == 0) continue;
                        g->Deps[e++] = i;
                        if (g->Level[i] + 1 > level) level = g->Level[i] + 1;
                        g->SuccStart[i + 1]++; // count successors of i
                    }
                    g->Level[j] = level;
                    if (level > maxLevel) maxLevel = level;
                    g->Identity[j] = j;
                }
                g->DepStart[n] = e;

                // successors (CSR from the counts)
                for (int i = 0; i < n; i++) g->SuccStart[i + 1] += g->SuccStart[i];
                int* fill = g->Remaining;
                for (int j = 0; j < n; j++)
                    for (int k = g->DepStart[j]; k < g->DepStart[j + 1]; k++)
                    {
                        int i = g->Deps[k];
                        g->Succs[g->SuccStart[i] + fill[i]++] = j;
                    }

                // systems grouped by level (counting sort keeps registration order within a level)
                g->LevelCount = maxLevel + 1;
                for (int j = 0; j < n; j++) g->LevelStart[g->Level[j] + 1]++;
                for (int l = 0; l < g->LevelCount; l++) g->LevelStart[l + 1] += g->LevelStart[l];
                for (int l = 0; l < g->LevelCount; l++) g->Remaining[l] = g->LevelStart[l]; // temp cursors
                for (int j = 0; j < n; j++) g->ByLevel[g->Remaining[g->Level[j]]++] = j;
                for (int j = 0; j < n; j++) g->Remaining[j] = 0;
                return g;
            }
            finally
            {
                Mem.Free(alloc, deps, Math.Max(8, matBytes));
                Mem.Free(alloc, reach, Math.Max(8, matBytes));
            }
        }

        public static void Free(in NativeAllocator alloc, SystemGraphData* g)
        {
            if (g != null) Mem.Free(alloc, g, g->Bytes, 64);
        }

        private static int PopCount(ulong v)
        {
            int c = 0;
            while (v != 0) { v &= v - 1; c++; }
            return c;
        }
    }
}
