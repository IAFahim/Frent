// Transform hierarchy benchmarks: `dotnet run -c Release --project Frent.Native.Perf -- --transforms [label]`
// (writes results-transforms-<label>.md, label defaults to "native"). One update = ParentSystem.Run + LocalToWorldSystem.Run,
// timed together; the version bump and the change marking happen in the untimed setup.
using System.Globalization;
using System.Runtime;
using System.Text;
using Frent.Native.Mathematics;
using Frent.Native.Transforms;

namespace Frent.Native.Perf;

public static unsafe partial class Program
{
    private sealed class TransformScene : IDisposable
    {
        public NativeWorld World;
        public ParentSystem Parents;
        public LocalToWorldSystem Ltw;
        public NativeQuery All;      // every LocalTransform
        public NativeQuery Roots;    // LocalTransform without Parent
        public NativeQuery Leaves;   // LocalTransform with Parent
        public int Entities;
        public readonly Random Rng = new Random(1);
        public readonly List<Entity> RootList = new();    // roots built by the constructor (destroy cases keep it current)
        public readonly List<Entity> ChildList = new();   // their direct children
        public readonly List<Entity> Orphans = new();     // children of roots destroyed by the previous setup

        public TransformScene(int roots, int childrenPerRoot, int chain, int grandchildren = 0, bool staticChildren = false)
        {
            World = NativeWorld.Create(Math.Max(1024, roots * (childrenPerRoot + 1) * (grandchildren + 1) + chain + 1));
            Parents = ParentSystem.Create(World);
            Ltw = LocalToWorldSystem.Create(World);
            All = World.Query().With<LocalTransform>().Build();
            Roots = World.Query().With<LocalTransform>().Without<Parent>().Build();
            Leaves = World.Query().With<LocalTransform>().With<Parent>().Build();
            var rng = Rng;
            for (int r = 0; r < roots; r++)
            {
                Entity root = World.CreateEntity(RandomLocal(rng), new LocalToWorld());
                RootList.Add(root);
                for (int c = 0; c < childrenPerRoot; c++)
                {
                    Entity child = World.CreateEntity(RandomLocal(rng), new LocalToWorld(), new Parent { Value = root });
                    if (staticChildren) World.AddComponent<Static>(child);
                    ChildList.Add(child);
                    for (int g = 0; g < grandchildren; g++)
                        World.CreateEntity(RandomLocal(rng), new LocalToWorld(), new Parent { Value = child });
                }
            }
            if (chain > 0)
            {
                Entity p = World.CreateEntity(RandomLocal(rng), new LocalToWorld());
                for (int i = 0; i < chain - 1; i++)
                    p = World.CreateEntity(LocalTransform.FromPositionRotation(new float3(0.01f, 0, 0), quaternion.RotateZ(0.001f)),
                        new LocalToWorld(), new Parent { Value = p });
            }
            Entities = World.EntityCount;
            // settle: the first update attaches everything, the next ones see the attach once more
            for (int i = 0; i < 3; i++) Update(default);
        }

        public void Update(in ScheduleOptions options)
        {
            Parents.Run(World);
            Ltw.Run(World, options);
        }

        /// <summary>Destroys <paramref name="n"/> random direct children and attaches as many new ones to random roots.</summary>
        public void ChurnChildren(int n)
        {
            for (int i = 0; i < n; i++)
            {
                int k = Rng.Next(ChildList.Count);
                World.DestroyEntity(ChildList[k]);
                ChildList[k] = World.CreateEntity(RandomLocal(Rng), new LocalToWorld(),
                    new Parent { Value = RootList[Rng.Next(RootList.Count)] });
            }
        }

        /// <summary>
        /// Gives the orphans of the previous call new roots (same fan-out), then destroys <paramref name="n"/> random roots
        /// (their children become orphans in the timed update). Keeps the root and child counts constant.
        /// </summary>
        public void ChurnRoots(int n, int fanOut)
        {
            for (int i = 0; i < Orphans.Count; i += fanOut)
            {
                Entity root = World.CreateEntity(RandomLocal(Rng), new LocalToWorld());
                RootList.Add(root);
                for (int j = i; j < Math.Min(Orphans.Count, i + fanOut); j++) World.AddComponent(Orphans[j], new Parent { Value = root });
            }
            Orphans.Clear();
            for (int i = 0; i < n; i++)
            {
                int k = Rng.Next(RootList.Count);
                Entity root = RootList[k];
                RootList[k] = RootList[^1];
                RootList.RemoveAt(RootList.Count - 1);
                if (World.HasBuffer<Child>(root))
                {
                    DynamicBuffer<Child> kids = World.GetBuffer<Child>(root);
                    for (int j = 0; j < kids.Length; j++) Orphans.Add(kids[j].Value);
                }
                World.DestroyEntity(root);
            }
        }

        public void Mark(NativeQuery q)
        {
            uint v = World.GlobalVersion;
            var lt = ComponentType<LocalTransform>.Value;
            foreach (ChunkView chunk in q.GetChunkIterator()) chunk.MarkChanged(lt, v);
        }

        public void Dispose()
        {
            Parents.Dispose();
            Ltw.Dispose();
            World.Dispose();
        }
    }

    private static LocalTransform RandomLocal(Random rng)
        => LocalTransform.FromPositionRotationScale(new float3(rng.NextSingle(), rng.NextSingle(), rng.NextSingle()),
            math.normalize(new quaternion(rng.NextSingle(), rng.NextSingle(), rng.NextSingle(), 1f)), 0.5f + rng.NextSingle());

    private static int TransformsMain(string[] args)
    {
        string label = args.Length > 0 && !args[0].StartsWith("--") ? args[0] : "native";
        var started = DateTime.UtcNow;
        Console.Error.WriteLine($"Frent.Native.Perf transforms '{label}' {RuntimeInformationString()}");
        var rows = new List<Row>();
        var threadings = new (string Name, ScheduleOptions Options)[]
        {
            ("1 thread", ScheduleOptions.Threads(1)),
            ($"{Environment.ProcessorCount} threads", default),
        };

        void Scene(string name, int roots, int children, int chain, params (string What, Action<TransformScene>? Change)[] cases)
            => SceneG(name, roots, children, chain, 0, cases);

        void SceneG(string name, int roots, int children, int chain, int grandchildren, params (string What, Action<TransformScene>? Change)[] cases)
        {
            using var scene = new TransformScene(roots, children, chain, grandchildren);
            foreach (var (what, change) in cases)
                foreach (var (tname, opts) in threadings)
                {
                    var o = opts;
                    rows.Add(Measure($"t. {name}", $"{what}, {tname}", scene.Entities, warmup: 3, iters: 21,
                        setup: () => { scene.World.IncrementVersion(); change?.Invoke(scene); },
                        run: () => scene.Update(o),
                        teardown: null, unit: "ns/entity"));
                    Console.Error.WriteLine($"  {rows[^1].Scenario} | {rows[^1].Api}: {rows[^1].MedianNs:F2} ns/entity");
                }
        }

        Scene("100k roots, no children", 100_000, 0, 0,
            ("no change", null),
            ("all changed", s => s.Mark(s.All)));
        Scene("10k roots x 10 children", 10_000, 10, 0,
            ("no change", null),
            ("all changed", s => s.Mark(s.All)),
            ("roots changed (children follow)", s => s.Mark(s.Roots)),
            ("children changed", s => s.Mark(s.Leaves)));
        // destroy-heavy frames: 1% of the children destroyed and replaced, or 10 roots destroyed (100 orphans) and the
        // previous frame's orphans attached to 10 new roots
        Scene("10k roots x 10 children, destroys", 10_000, 10, 0,
            ("1k children destroyed + 1k attached", s => s.ChurnChildren(1000)),
            ("10 roots destroyed + 100 orphans reattached", s => s.ChurnRoots(10, 10)));
        // wide: one root with 100k children; and 10 roots, each with one child that has 10k children
        Scene("1 root x 100k children", 1, 100_000, 0,
            ("no change", null),
            ("root changed", s => s.Mark(s.Roots)),
            ("children changed", s => s.Mark(s.Leaves)));
        SceneG("10 roots x 1 x 10k grandchildren", 10, 1, 0, 10_000,
            ("root changed", s => s.Mark(s.Roots)));
        // the same wide scene with Static children: a moving root no longer moves them
        {
            using var scene = new TransformScene(1, 100_000, 0, 0, staticChildren: true);
            foreach (var (tname, opts) in threadings)
            {
                var o = opts;
                rows.Add(Measure("t. 1 root x 100k Static children", $"root changed, {tname}", scene.Entities, warmup: 3, iters: 21,
                    setup: () => { scene.World.IncrementVersion(); scene.Mark(scene.Roots); },
                    run: () => scene.Update(o), teardown: null, unit: "ns/entity"));
                Console.Error.WriteLine($"  {rows[^1].Scenario} | {rows[^1].Api}: {rows[^1].MedianNs:F2} ns/entity");
            }
        }
        Scene("chain of 1000", 0, 0, 1000,
            ("no change", null),
            ("root changed", s => s.Mark(s.Roots)));

        // first update of a fresh scene: attach 100k children (bulk PreviousParent add, buffers) and compute everything
        foreach (var (tname, opts) in threadings)
        {
            NativeWorld w = default;
            ParentSystem ps = default;
            LocalToWorldSystem ls = default;
            var o = opts;
            rows.Add(Measure("t. 10k roots x 10 children", $"first update (attach + full), {tname}", 110_000, warmup: 2, iters: 11,
                setup: () =>
                {
                    w = NativeWorld.Create(110_000);
                    ps = ParentSystem.Create(w);
                    ls = LocalToWorldSystem.Create(w);
                    var rng = new Random(2);
                    for (int r = 0; r < 10_000; r++)
                    {
                        Entity root = w.CreateEntity(RandomLocal(rng), new LocalToWorld());
                        for (int c = 0; c < 10; c++) w.CreateEntity(RandomLocal(rng), new LocalToWorld(), new Parent { Value = root });
                    }
                    w.IncrementVersion();
                },
                run: () => { ps.Run(w); ls.Run(w, o); },
                teardown: () => { ps.Dispose(); ls.Dispose(); w.Dispose(); },
                unit: "ns/entity"));
            Console.Error.WriteLine($"  {rows[^1].Scenario} | {rows[^1].Api}: {rows[^1].MedianNs:F2} ns/entity");
        }

        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine($"# Frent.Native.Perf transform results: `{label}`");
        sb.AppendLine();
        sb.AppendLine($"- Date (UTC): {started:yyyy-MM-dd HH:mm}");
        sb.AppendLine($"- {RuntimeInformationString()}");
        sb.AppendLine($"- GC: {(GCSettings.IsServerGC ? "server" : "workstation")}");
        sb.AppendLine("- One op = one entity with LocalTransform and LocalToWorld; time = ParentSystem.Run + LocalToWorldSystem.Run per update, divided by the entity count.");
        sb.AppendLine("- Changes are made in the untimed setup by marking LocalTransform chunks changed (no data rewrite). Median of 21 iterations after >= 600 ms warmup; full GC before each iteration.");
        sb.AppendLine();
        sb.AppendLine("| Scenario | Case | entities | median | min | max | unit | alloc B/op |");
        sb.AppendLine("|---|---|---:|---:|---:|---:|---|---:|");
        foreach (var r in rows)
            sb.AppendLine(string.Create(ci, $"| {r.Scenario} | {r.Api} | {r.OpsPerIter:N0} | {r.MedianNs:F2} | {r.MinNs:F2} | {r.MaxNs:F2} | {r.Unit} | {r.AllocPerOp:F2} |"));
        string md = sb.ToString();
        Console.WriteLine(md);
        string path = Path.Combine(FindProjectDir(), $"results-transforms-{label}.md");
        File.WriteAllText(path, md);
        Console.Error.WriteLine($"Wrote {path}");
        return 0;
    }
}
