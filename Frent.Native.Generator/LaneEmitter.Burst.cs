using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Frent.Native.Generator
{
    /// <summary>
    /// The loop of a <see cref="LaneProgram"/> for Unity's Burst compiler: plain numbers read through number pointers, one
    /// statement per operation and no branches. Burst makes vectors of that by itself, which it does not when Execute goes
    /// through Unity's <c>float3</c> or has an <c>if</c> (measured in Unity 7: 2.3 to 3.4 times as fast at 10,000 rows).
    /// </summary>
    internal sealed partial class LaneEmitter
    {
        /// <summary>Wider rows cost Burst more to take apart than vectors save.</summary>
        private const int MaxMixedLanes = 4;

        /// <summary>The body of <c>int Rows(ref TJob job, T1* c1, ..., int count)</c>, which returns how many rows it handled.</summary>
        public static string[] EmitBurst(LaneProgram program, string[] typeNames)
        {
            try
            {
                return new LaneEmitter(program).ByLane(typeNames);
            }
            catch (NotVectorizable)
            {
                return new LaneEmitter(program).ByRow(typeNames);
            }
        }

        private int[] Touched() => Enumerable.Range(0, _p.Layouts.Length).Where(c => _p.Layouts[c] != null).ToArray();

        /// <summary>
        /// Every value of a row uses only the same value of the other columns. Then the columns are flat arrays of numbers, in
        /// blocks of 32 or fewer so that Burst knows for each place in a block which value of a row it holds.
        /// </summary>
        private string[] ByLane(string[] typeNames)
        {
            int[] touched = Touched();
            SortedDictionary<int, List<(int Component, Node Root)>> strands = Strands(touched);
            if (strands.Values.Any(s => s.Any(x => PicksCostly(x.Root)))) throw new NotVectorizable("each value of a row has a costly function of its own");
            int block = strands.Keys.Max() switch { <= 4 => 8, <= 8 => 4, _ => 2 };
            bool AllAlike(int lanes) => strands[lanes].All(s => Alike(s.Root, new HashSet<int>()));
            bool blocks = strands.Keys.Any(l => !AllAlike(l));

            var lines = new List<string>();
            Guards(touched, typeNames, lines);
            foreach (string b in _p.Bailouts.Distinct()) lines.Add($"if ({b}) return 0;");
            var loops = new List<string>();
            string rows = blocks ? "done" : "count";
            foreach (KeyValuePair<int, List<(int Component, Node Root)>> strand in strands)
            {
                int lanes = strand.Key;
                bool alike = AllAlike(lanes);
                int[] columns = touched.Where(c => _p.Layouts[c]!.Lanes == lanes && (_p.Results[c] != null || Loads(strand.Value.Select(s => s.Root), c))).ToArray();
                loops.Add("{");
                foreach (int c in columns)
                    loops.Add($"    {LaneEvaluator.Keyword(_p.Layouts[c]!.Element)}* {Pointer(c)} = ({LaneEvaluator.Keyword(_p.Layouts[c]!.Element)}*)c{c + 1};");
                string indent = "    ";
                if (alike) loops.Add($"    for (int i = 0; i < {rows}{(lanes == 1 ? "" : " * " + lanes)}; i++)");
                else
                {
                    loops.Add($"    for (int row = 0; row < done; row += {block}, {string.Join(", ", columns.Select(c => $"{Pointer(c)} += {block * lanes}"))})");
                    loops.Add($"        for (int i = 0; i < {block * lanes}; i++)");
                    indent += "    ";
                }
                loops.Add(indent + "{");
                var body = new List<string>();
                var names = new Dictionary<int, string>();
                var stores = strand.Value.Select(s => $"{Pointer(s.Component)}[i] = {Stored(s.Root, s.Component, Scalar(s.Root, lanes, block, names, body), body)};").ToList();
                loops.AddRange(body.Concat(stores).Select(b => indent + "    " + b));
                loops.Add(indent + "}");
                loops.Add("}");
            }
            if (blocks) lines.Add($"int done = count & ~{block - 1};");
            lines.AddRange(_setup);
            lines.AddRange(loops);
            lines.Add($"return {rows};");
            return lines.ToArray();
        }

        /// <summary>
        /// "Write x where the condition holds, else what was there": Burst makes that a masked store, which AMD processors run
        /// ten times slower than writing whole vectors. An exclusive or with 0 (<c>count >> 31</c>) hides the pattern.
        /// </summary>
        private string Stored(Node root, int component, string name, List<string> body)
        {
            bool KeepsOld(Node n) => n.Kind is "select" or "blend" && n.Args.Skip(n.Args.Length - 2).Any(a => a.Kind == "load" && a.Component == component || KeepsOld(a));
            if (!KeepsOld(root)) return name;
            string zero = ShareScalar("int", "count >> 31");
            if (root.Type == SpecialType.System_Int32) return name + " ^ " + zero;
            string bits = root.Type == SpecialType.System_Double ? "long" : "int", kept = "b" + (component + 1);
            body.Add($"{bits} {kept} = *({bits}*)&{name} ^ {zero};");
            return $"*({LaneEvaluator.Keyword(root.Type)}*)&{kept}";
        }

        private static bool Alike(Node n, HashSet<int> seen)
            => !seen.Add(n.Id) || n.Kind is not ("blend" or "lanes") && n.Texts.Distinct().Count() <= 1 && n.Args.All(a => Alike(a, seen));

        /// <summary>Two values of a row need different costly functions: doing both for every value would waste one.</summary>
        private static bool PicksCostly(Node n)
            => n.Kind == "blend" ? n.Args.Any(Costly) : n.Kind == "select" && n.Args[0].Args.Any(a => a.Kind == "lanes") ? n.Args.Any(Costly) : n.Args.Any(PicksCostly);

        private static bool Costly(Node n)
            => n.Kind[0] == '@' && UnityMath.ByValue(n.Kind.Substring(9, n.Kind.LastIndexOf('.') - 9), n.Kind.Substring(n.Kind.LastIndexOf('.') + 1), n.Args.Length) == UnityMath.Cost.High || n.Args.Any(Costly);

        private static bool Loads(IEnumerable<Node> roots, int component)
            => roots.Any(r => r.Kind == "load" ? r.Component == component : Loads(r.Args, component));

        private string Scalar(Node n, int lanes, int block, Dictionary<int, string> names, List<string> body)
        {
            if (names.TryGetValue(n.Id, out string? name)) return name;
            string InLanes(int set)
            {
                ulong bits = 0;
                for (int i = 0; i < block * lanes; i++)
                    if ((set & (1 << i % lanes)) != 0) bits |= 1ul << i;
                // `count >> 31` is 0. It hides the bits from Burst, which would otherwise write out the 24 places of a small
                // block one by one, each with its own branch, before it looks for vectors.
                string places = block * lanes > 32 ? ShareScalar("ulong", $"0x{bits:x}ul | (uint)(count >> 31)") : ShareScalar("uint", $"0x{bits:x}u | (uint)(count >> 31)");
                return Local("bool", $"(({places} >> i) & 1) != 0", "at" + set.ToString("x"), body);
            }

            string text;
            if (n.Kind == "lanes") return InLanes(n.LaneSet);
            if (n.Kind == "load") text = $"{Pointer(n.Component)}[i]";
            else if (n.Kind == "blend") text = $"{InLanes(n.LaneSet)} ? {Scalar(n.Args[0], lanes, block, names, body)} : {Scalar(n.Args[1], lanes, block, names, body)}";
            else if (n.Kind == "uniform")
            {
                string type = LaneEvaluator.Keyword(n.Type);
                text = ShareScalar(type, n.Texts[0]);
                IGrouping<string, int>[] others = Enumerable.Range(0, lanes).GroupBy(i => n.Texts[i]).Where(g => g.Key != n.Texts[0]).ToArray();
                if (others.Length == 0) return names[n.Id] = text;
                foreach (IGrouping<string, int> g in others)
                    text = $"{InLanes(g.Aggregate(0, (s, i) => s | (1 << i)))} ? {ShareScalar(type, g.Key)} : {(text.Contains(' ') ? "(" + text + ")" : text)}";
            }
            else text = Operation(n.Kind, n.Args.Select(a => Scalar(a, lanes, block, names, body)).ToArray());
            name = "n" + n.Id;
            body.Add($"{LaneEvaluator.Keyword(n.Type)} {name} = {text};");
            return names[n.Id] = name;
        }

        private static string Local(string type, string text, string name, List<string> body)
        {
            string line = $"{type} {name} = {text};";
            if (!body.Contains(line)) body.Add(line);
            return name;
        }

        /// <summary>A value of a row uses other values of the row: whole rows, one after the other.</summary>
        private string[] ByRow(string[] typeNames)
        {
            int[] touched = Touched();
            if (touched.Any(c => _p.Layouts[c]!.Lanes > MaxMixedLanes)) throw new NotVectorizable("a component has more than " + MaxMixedLanes + " values and they depend on each other");
            var lines = new List<string>();
            Guards(touched, typeNames, lines);
            foreach (string b in _p.Bailouts.Distinct()) lines.Add($"if ({b}) return 0;");

            var body = new List<string>();
            var names = new Dictionary<int, string>();
            var stores = new List<string>();
            foreach (int c in touched)
                if (_p.Results[c] is { } lanes)
                    for (int i = 0; i < lanes.Length; i++) stores.Add($"{Pointer(c)}[{i}] = {Scalar(lanes[i], names, body)};");
            lines.AddRange(_setup);
            foreach (int c in touched)
                lines.Add($"{LaneEvaluator.Keyword(_p.Layouts[c]!.Element)}* {Pointer(c)} = ({LaneEvaluator.Keyword(_p.Layouts[c]!.Element)}*)c{c + 1};");
            lines.Add($"for (int row = 0; row < count; row++, {string.Join(", ", touched.Select(c => $"{Pointer(c)} += {_p.Layouts[c]!.Lanes}"))})");
            lines.Add("{");
            foreach (string b in body.Concat(stores)) lines.Add("    " + b);
            lines.Add("}");
            lines.Add("return count;");
            return lines.ToArray();
        }

        private string Scalar(Expr e, Dictionary<int, string> names, List<string> body)
        {
            if (names.TryGetValue(e.Id, out string? name)) return name;
            if (e.IsUniform) return names[e.Id] = ShareScalar(LaneEvaluator.Keyword(e.Type), e.Text);
            string text = e.Kind == Expr.NodeKind.Load ? $"{Pointer(e.Component)}[{e.Lane}]" : Operation(e.Text, e.Args.Select(a => Scalar(a, names, body)).ToArray());
            name = "n" + e.Id;
            body.Add($"{LaneEvaluator.Keyword(e.Type)} {name} = {text};");
            return names[e.Id] = name;
        }

        /// <summary>One operation on scalars that are already in locals, so that nothing runs only sometimes.</summary>
        private static string Operation(string kind, string[] args) => kind switch
        {
            "select" => $"{args[0]} ? {args[1]} : {args[2]}",
            "neg" => "-" + args[0],
            "~" or "!" => kind + args[0],
            "&&" or "||" => $"{args[0]} {kind[0]} {args[1]}",
            _ when kind[0] == '@' => kind.Substring(1) + "(" + string.Join(", ", args) + ")",
            _ when kind[0] == '(' => kind + args[0],
            _ => $"{args[0]} {kind} {args[1]}",
        };

        private string ShareScalar(string type, string text)
        {
            string key = type + " " + text;
            if (_shared.TryGetValue(key, out string? name)) return name;
            name = "u" + _shared.Count;
            _shared.Add(key, name);
            _setup.Add($"{type} {name} = {Trim(text)};");
            return name;
        }
    }
}
