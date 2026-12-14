namespace Frent.Native
{
    /// <summary>
    /// Orders the children of one system group. Pointer and integer code only, so a Unity system group can call it too.
    /// Each child has a bucket (0 = OrderFirst, 1 = middle, 2 = OrderLast); an edge (a, b) means a runs before b. Children
    /// are placed bucket by bucket; inside a bucket, the ready child with the smallest index goes next (Kahn's algorithm
    /// with registration order as the tie break), so the result is deterministic and keeps registration order wherever
    /// the edges allow it. An edge between two buckets is dropped when the buckets already order it and reported when
    /// they contradict it.
    /// </summary>
    internal static unsafe class SystemSorter
    {
        /// <summary>Scratch ints needed for <paramref name="n"/> children and <paramref name="edgeCount"/> edges.</summary>
        public static int ScratchInts(int n, int edgeCount) => 3 * n + 1 + edgeCount;

        /// <summary>
        /// Writes the order into <paramref name="order"/>. Returns -1 on success; otherwise the index of a child that is part
        /// of a cycle (the children still unplaced then have a nonzero in-degree, see <paramref name="stuck"/>).
        /// <paramref name="ignored"/> receives the number of edges dropped because their buckets contradict them.
        /// </summary>
        public static int Sort(int n, byte* bucket, int* edges, int edgeCount, int* order, int* scratch, byte* stuck, out int ignored)
        {
            int* indeg = scratch;            // [n]
            int* start = indeg + n;          // [n + 1]
            int* fill = start + n + 1;       // [n]
            int* succ = fill + n;            // [edgeCount]
            for (int i = 0; i < n; i++) { indeg[i] = 0; start[i] = 0; fill[i] = 0; }
            start[n] = 0;
            ignored = 0;

            // keep the edges inside one bucket; count successors
            for (int e = 0; e < edgeCount; e++)
            {
                int a = edges[2 * e], b = edges[2 * e + 1];
                if (a == b) continue;
                if (bucket[a] != bucket[b])
                {
                    if (bucket[a] > bucket[b]) ignored++;
                    continue;
                }
                start[a + 1]++;
            }
            for (int i = 0; i < n; i++) start[i + 1] += start[i];
            for (int e = 0; e < edgeCount; e++)
            {
                int a = edges[2 * e], b = edges[2 * e + 1];
                if (a == b || bucket[a] != bucket[b]) continue;
                succ[start[a] + fill[a]++] = b;
                indeg[b]++;
            }

            int placed = 0;
            for (int i = 0; i < n; i++) stuck[i] = 1;
            for (int bk = 0; bk < 3; bk++)
            {
                while (true)
                {
                    int next = -1;
                    for (int i = 0; i < n; i++)
                        if (stuck[i] != 0 && bucket[i] == bk && indeg[i] == 0) { next = i; break; }
                    if (next < 0) break;
                    stuck[next] = 0;
                    order[placed++] = next;
                    for (int k = start[next]; k < start[next + 1]; k++) indeg[succ[k]]--;
                }
                for (int i = 0; i < n; i++)
                    if (stuck[i] != 0 && bucket[i] == bk) return i; // a cycle inside this bucket
            }
            return -1;
        }
    }
}
