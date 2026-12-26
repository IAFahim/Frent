using System;
using System.Collections.Generic;
using FrentEntitiesBenchmarks;

namespace FrentNativeEntitiesBenchmarksHost
{
    public static class Program
    {
        public static int Main(string[] args)
        {
            bool quick = false;
            for (int i = 0; i < args.Length; i++)
                if (args[i] == "--quick") quick = true;

            Console.WriteLine("runtime=dotnet10-frent-native-entities quick=" + quick);
            List<BenchRow> rows = BenchSuite.RunAll(quick);
            Console.WriteLine("name,n,threads,median_ms,ns_per_entity,checksum,witness_hits");
            for (int i = 0; i < rows.Count; i++)
            {
                BenchRow r = rows[i];
                Console.WriteLine(string.Format(
                    System.Globalization.CultureInfo.InvariantCulture,
                    "{0},{1},{2},{3:F4},{4:F3},{5:F4},{6}",
                    r.Name, r.N, r.Threads, r.MedianMs, r.NsPerEntity, r.Checksum, r.WitnessHits));
            }
            return 0;
        }
    }
}
