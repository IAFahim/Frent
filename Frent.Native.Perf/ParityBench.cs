// i. Unity-parity component kinds: enableable components and dynamic buffers.
using Frent.Native;

namespace Frent.Native.Perf;

/// <summary>4-byte enableable component used to filter the iteration scenarios.</summary>
public struct Alive : IEnableableComponent
{
    public int Value;
}

/// <summary>Buffer element, inline capacity 8 (32 bytes of inline storage).</summary>
[InternalBufferCapacity(8)]
public struct Waypoint : IBufferElementData
{
    public int Value;
}

public struct SumBufferJob : IForEach<DynamicBuffer<Waypoint>>
{
    public long Sum;

    public void Execute(ref DynamicBuffer<Waypoint> b)
    {
        int n = b.Length;
        long s = 0;
        for (int i = 0; i < n; i++) s += b[i].Value;
        Sum += s;
    }
}

public static unsafe partial class Program
{
    private static IEnumerable<Row> Parity()
    {
        const int warm = 5, iters = 101;
        var list = new List<Row>();

        // Same Pos+Vel data and MoveJob as "b. Iterate", plus an enableable Alive in the archetype and the query.
        var world = NativeWorld.Create();
        var ents = new Entity[N];
        for (int i = 0; i < N; i++)
            ents[i] = world.CreateEntity(new Position(i, 0, 0), new Velocity(1, 1, 1), new Alive { Value = i });
        var query = world.Query().With<Position>().With<Velocity>().With<Alive>().Build();
        var ignoring = world.Query().With<Position>().With<Velocity>().With<Alive>().WithOptions(QueryOptions.IgnoreEnabledState).Build();

        void SetPattern(Func<int, bool> disabled)
        {
            var w = world;
            for (int i = 0; i < N; i++) w.SetComponentEnabled<Alive>(ents[i], !disabled(i));
        }

        Row Iter(string what)
            => Measure("i. Iterate enableable", $"query.ForEach<MoveJob, Position, Velocity>, With<Alive>, {what} (ns per entity in world)", N, warm, iters, null, () =>
            {
                var job = new MoveJob();
                query.ForEach<MoveJob, Position, Velocity>(ref job);
            }, null, "ns/entity");

        SetPattern(_ => false);
        list.Add(Iter("0% disabled"));
        list.Add(Measure("i. Iterate enableable", "same query, IgnoreEnabledState", N, warm, iters, null, () =>
        {
            var job = new MoveJob();
            ignoring.ForEach<MoveJob, Position, Velocity>(ref job);
        }, null, "ns/entity"));

        var rng = new Random(42);
        var coin = new bool[N];
        for (int i = 0; i < N; i++) coin[i] = rng.Next(2) == 0;
        SetPattern(i => coin[i]);
        list.Add(Iter("50% disabled, random rows"));
        SetPattern(i => ((i >> 6) & 1) != 0);
        list.Add(Iter("50% disabled, runs of 64"));
        SetPattern(i => (i & 1) != 0);
        list.Add(Iter("50% disabled, every other row"));
        SetPattern(_ => true);
        list.Add(Iter("100% disabled (chunks skipped by count)"));

        SetPattern(i => coin[i]);
        list.Add(Measure("i. Iterate enableable", "ScheduleParallelForEach<MoveJob, Position, Velocity>, 50% random disabled, 4 threads", N, warm, iters, null, () =>
        {
            query.ScheduleParallelForEach<MoveJob, Position, Velocity>(new MoveJob());
        }, null, "ns/entity"));
        list.Add(Measure("i. Count", "query.CalculateEntityCount(), 50% random disabled", N, warm, iters, null, () =>
        {
            Sink += query.CalculateEntityCount();
        }, null, "ns/entity"));

        // Toggle cost, sequential order (flip every entity each iteration so every call changes a bit).
        bool state = false;
        list.Add(Measure("i. Toggle", "world.SetComponentEnabled<Alive>(e, bool), creation order", N, 3, 31, null, () =>
        {
            var w = world; var es = ents; bool s = state;
            for (int i = 0; i < es.Length; i++) w.SetComponentEnabled<Alive>(es[i], s);
        }, () => state = !state, "ns/op"));
        var lookup = world.GetComponentLookup<Alive>();
        list.Add(Measure("i. Toggle", "ComponentLookup<Alive>.SetComponentEnabled(e, bool), creation order", N, 3, 31, null, () =>
        {
            var l = lookup; var es = ents; bool s = state;
            for (int i = 0; i < es.Length; i++) l.SetComponentEnabled(es[i], s);
        }, () => state = !state, "ns/op"));
        var shuffled = (Entity[])ents.Clone();
        new Random(7).Shuffle(shuffled);
        list.Add(Measure("i. Toggle", "ComponentLookup<Alive>.SetComponentEnabled(e, bool), shuffled", N, 3, 31, null, () =>
        {
            var l = lookup; var es = shuffled; bool s = state;
            for (int i = 0; i < es.Length; i++) l.SetComponentEnabled(es[i], s);
        }, () => state = !state, "ns/op"));
        list.Add(Measure("i. IsEnabled", "ComponentLookup<Alive>.IsComponentEnabled(e), shuffled", N, 3, 31, null, () =>
        {
            var l = lookup; var es = shuffled; int c = 0;
            for (int i = 0; i < es.Length; i++) c += l.IsComponentEnabled(es[i]) ? 1 : 0;
            Sink += c;
        }, null, "ns/op"));

        // ECB SetEnabled: record + playback (in-place fast path, no structural change).
        var ecb = world.CreateCommandBuffer();
        var aliveType = ComponentType<Alive>.Value;
        var ecbEnts = ents.AsSpan(0, AddRemoveN).ToArray();
        list.Add(Measure("i. ECB SetEnabled", "ParallelWriter.SetComponentEnabled(sortKey, e, type, bool) + Playback", AddRemoveN, 3, 31, null, () =>
        {
            var pw = ecb.AsParallelWriter(); var es = ecbEnts; bool s = state;
            for (int i = 0; i < es.Length; i++) pw.SetComponentEnabled(i >> 9, es[i], aliveType, s);
            ecb.Playback(ref world);
        }, () => state = !state, "ns/op"));
        ecb.Dispose();
        world.Dispose();

        // Dynamic buffers.
        var bw = NativeWorld.Create();
        var bents = new Entity[N];
        for (int i = 0; i < N; i++)
        {
            bents[i] = bw.CreateEntity(new Position(i, 0, 0));
            bw.AddBuffer<Waypoint>(bents[i]);
        }
        var bquery = bw.Query().With<Waypoint>().Build();
        var blookup = bw.GetBufferLookup<Waypoint>();
        list.Add(Measure("i. Buffer append", "BufferLookup<Waypoint>[e].Add x4 (inline, cap 8), then Clear untimed", N, 3, 21, null, () =>
        {
            var l = blookup; var es = bents;
            for (int i = 0; i < es.Length; i++)
            {
                var b = l[es[i]];
                b.Add(new Waypoint { Value = 1 }); b.Add(new Waypoint { Value = 2 });
                b.Add(new Waypoint { Value = 3 }); b.Add(new Waypoint { Value = 4 });
            }
        }, () => { var l = blookup; foreach (var e in bents) l[e].Clear(); }, "ns/entity"));

        for (int i = 0; i < N; i++)
        {
            var b = blookup[bents[i]];
            for (int k = 0; k < 4; k++) b.Add(new Waypoint { Value = k });
        }
        list.Add(Measure("i. Buffer iterate", "query.ForEach<SumBufferJob, DynamicBuffer<Waypoint>> (4 inline elements each)", N, warm, iters, null, () =>
        {
            var job = new SumBufferJob();
            bquery.ForEach<SumBufferJob, DynamicBuffer<Waypoint>>(ref job);
            Sink += job.Sum;
        }, null, "ns/entity"));

        // Spill: 12 elements each (beyond inline 8) - one heap block per entity.
        for (int i = 0; i < N; i++)
        {
            var b = blookup[bents[i]];
            for (int k = 0; k < 8; k++) b.Add(new Waypoint { Value = k });
        }
        list.Add(Measure("i. Buffer iterate", "same, 12 elements each (spilled to native heap)", N, warm, iters, null, () =>
        {
            var job = new SumBufferJob();
            bquery.ForEach<SumBufferJob, DynamicBuffer<Waypoint>>(ref job);
            Sink += job.Sum;
        }, null, "ns/entity"));

        // Destroy entities with spilled buffers (frees each heap block).
        NativeWorld dw = default;
        list.Add(Measure("i. Buffer destroy", "world.DestroyEntities(query), each buffer spilled (12 elements)", AddRemoveN, 2, 11, () =>
        {
            dw = NativeWorld.Create();
            for (int i = 0; i < AddRemoveN; i++)
            {
                var e = dw.CreateEntity(new Position(i, 0, 0));
                var b = dw.AddBuffer<Waypoint>(e);
                for (int k = 0; k < 12; k++) b.Add(new Waypoint { Value = k });
            }
        }, () =>
        {
            var q = dw.Query().With<Waypoint>().Build();
            q.DestroyAll();
        }, () => dw.Dispose(), "ns/entity"));

        bw.Dispose();
        return list;
    }
}
