// s. World serialization: WorldSerializer.Write / Read of 1M entities (dotnet run -c Release --project Frent.Native.Perf -- --serialize [label]).
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Frent.Native;

namespace Frent.Native.Perf;

/// <summary>An entity reference that the loader remaps (found by reflection).</summary>
public struct SerTarget
{
    public Entity Value;
}

public static unsafe partial class Program
{
    private sealed record SerRow(Row Row, long Bytes);

    private static int SerializeMain(string[] args)
    {
        string label = args.Length > 0 && !args[0].StartsWith("--") ? args[0] : "serialize";
        if (args.Contains("--quick")) N = 100_000;
        var total = Stopwatch.StartNew();
        Console.Error.WriteLine($"Frent.Native.Perf serialize '{label}' N={N:N0} {RuntimeInformationString()}");
        var rows = new List<SerRow>();

        // source: N entities with Position, Velocity, Rotation (40 bytes of components, 48 bytes per entity in the stream)
        NativeWorld src = NativeWorld.Create(N);
        src.CreateEntities(src.GetOrCreateArchetype(ComponentType<Position>.Value, ComponentType<Velocity>.Value, ComponentType<Rotation>.Value), N);
        var writer = NativeByteWriter.Create(64L * N);
        rows.AddRange(SerializeScenarios("P+V+R", src, writer));
        src.Dispose();

        // with references: every entity points at another one (remapped on load)
        src = NativeWorld.Create(N);
        var handles = new Entity[N];
        fixed (Entity* h = handles)
            src.CreateEntities(src.GetOrCreateArchetype(ComponentType<Position>.Value, ComponentType<Velocity>.Value, ComponentType<SerTarget>.Value), h, N);
        for (int i = 0; i < N; i++) src.SetComponent(handles[i], new SerTarget { Value = handles[(i * 7 + 1) % N] });
        rows.AddRange(SerializeScenarios("P+V+Entity ref", src, writer));
        src.Dispose();
        writer.Dispose();

        total.Stop();
        string md = RenderSerialize(label, rows, total.Elapsed);
        Console.WriteLine(md);
        string path = Path.Combine(FindProjectDir(), $"results-{label}.md");
        File.WriteAllText(path, md);
        Console.Error.WriteLine($"Wrote {path}");
        return 0;
    }

    private static IEnumerable<SerRow> SerializeScenarios(string what, NativeWorld src, NativeByteWriter writer)
    {
        var list = new List<SerRow>();
        var noChecksum = new WorldWriteOptions { Checksum = false };
        var skipVerify = new WorldReadOptions { VerifyChecksum = false };

        writer.Clear();
        WorldSerializer.Write(src, writer);
        long bytes = writer.Length;

        list.Add(new SerRow(Measure($"s. Write {what}", "WorldSerializer.Write(world, writer), checksum on (writer reused)", N, 2, 11,
            setup: () => writer.Clear(),
            run: () => WorldSerializer.Write(src, writer),
            teardown: null, unit: "ns/entity"), bytes));
        list.Add(new SerRow(Measure($"s. Write {what}", "WorldSerializer.Write(world, writer), checksum off", N, 2, 11,
            setup: () => writer.Clear(),
            run: () => WorldSerializer.Write(src, writer, noChecksum),
            teardown: null, unit: "ns/entity"), bytes));
        list.Add(new SerRow(Measure($"s. Write {what}", "WorldSerializer.WriteToArray(world) (fresh native buffer + byte[] copy)", N, 2, 11,
            setup: null,
            run: () => WorldSerializer.WriteToArray(src),
            teardown: null, unit: "ns/entity"), bytes));

        writer.Clear();
        WorldSerializer.Write(src, writer);
        byte* data = writer.GetUnsafePtr();
        long length = writer.Length;
        NativeWorld dst = default;
        list.Add(new SerRow(Measure($"s. Read {what}", "WorldSerializer.Read into a fresh world, checksum verified", N, 2, 11,
            setup: () => dst = NativeWorld.Create(),
            run: () => WorldSerializer.Read(dst, data, length),
            teardown: () => dst.Dispose(), unit: "ns/entity"), bytes));
        list.Add(new SerRow(Measure($"s. Read {what}", "WorldSerializer.Read into a fresh world, checksum not verified", N, 2, 11,
            setup: () => dst = NativeWorld.Create(),
            run: () => WorldSerializer.Read(dst, data, length, skipVerify),
            teardown: () => dst.Dispose(), unit: "ns/entity"), bytes));

        // reused world: the previous load is destroyed by query (chunks pooled), then loaded again
        dst = NativeWorld.Create();
        NativeQuery all = dst.Query().With<Position>().Build();
        list.Add(new SerRow(Measure($"s. Read {what}", "Read into a reused world (DestroyEntities(query) first, untimed), checksum verified", N, 2, 11,
            setup: () => dst.DestroyEntities(all),
            run: () => WorldSerializer.Read(dst, data, length),
            teardown: null, unit: "ns/entity"), bytes));
        dst.Dispose();
        return list;
    }

    private static string RenderSerialize(string label, List<SerRow> rows, TimeSpan elapsed)
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine($"# Frent.Native.Perf results: `{label}` (world serialization)");
        sb.AppendLine();
        sb.AppendLine($"- Date (UTC): {DateTime.UtcNow:yyyy-MM-dd HH:mm}");
        sb.AppendLine($"- {RuntimeInformationString()}");
        sb.AppendLine($"- N = {N:N0} entities per iteration; harness wall time {elapsed.TotalSeconds:F1}s");
        sb.AppendLine("- Same harness as results-native.md (>= 600 ms warmup, median of 11 iterations, full GC before each iteration outside timing).");
        sb.AppendLine("- `MB/s` = stream bytes / median time (1 MB = 10^6 bytes). Reads into a fresh world include its chunk and entity-table page faults.");
        sb.AppendLine("- `alloc B/op` is managed allocation per entity (the serializer's small per-archetype bookkeeping; WriteToArray adds the byte[]).");
        sb.AppendLine();
        sb.AppendLine("| Scenario | API | entities | stream bytes | median ns/entity | min | max | MB/s (median) | alloc B/op |");
        sb.AppendLine("|---|---|---:|---:|---:|---:|---:|---:|---:|");
        foreach (var (r, bytes) in rows)
        {
            double mbs = bytes / (r.MedianNs * r.OpsPerIter) * 1e3;
            sb.AppendLine(string.Create(ci, $"| {r.Scenario} | `{r.Api}` | {r.OpsPerIter:N0} | {bytes:N0} | {r.MedianNs:F2} | {r.MinNs:F2} | {r.MaxNs:F2} | {mbs:F0} | {r.AllocPerOp:F2} |"));
        }
        return sb.ToString();
    }
}
