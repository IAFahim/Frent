using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Frent.Native.Generator
{
    /// <summary>
    /// The loop of a <see cref="LaneProgram"/> for Unity's Burst compiler: plain numbers read through number pointers, one
    /// statement per operation and no branches. Burst makes vectors of that by itself, which it does not when Execute goes
    /// through Unity's <c>float3</c> or has an <c>if</c>. Mostly 2 to 4 times as fast at 10,000 rows, see
    /// Frent.Unity/results/foreach-loops.md.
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

        /// <summary>The new value is, where some condition does not hold, what the component held.</summary>
        private static bool KeepsOld(Node n, int component, bool chosen) => n.Kind switch
        {
            "load" => chosen && n.Component == component,
            "select" => KeepsOld(n.Args[1], component, true) || KeepsOld(n.Args[2], component, true),
            "blend" => n.Args.Any(a => KeepsOld(a, component, chosen)), // the same for every row: Burst makes that a plain blend
            _ => false,
        };

        private static bool KeepsOld(Expr e, int component, bool chosen)
            => e.Kind == Expr.NodeKind.Load ? chosen && e.Component == component
                : e.Kind == Expr.NodeKind.Op && e.Text == "select" && (KeepsOld(e.Args[1], component, true) || KeepsOld(e.Args[2], component, true));

        private string Stored(Node root, int component, string name, List<string> body) => KeepsOld(root, component, false) ? Hidden(name, component, body) : name;

        /// <summary>
        /// <c>p = c ? x : p</c>: Burst writes that as a masked store, which AMD processors run up to ten times slower than a
        /// store of the whole vector. An exclusive or with 0 hides it.
        /// </summary>
        private string Hidden(string name, int component, List<string> body)
        {
            SpecialType element = _p.Layouts[component]!.Element;
            if (element == SpecialType.System_Int32) return name + " ^ " + Zero();
            string bits = Bits(element);
            return $"*({LaneEvaluator.Keyword(element)}*)&" + Local(bits, $"*({bits}*)&{name} ^ {Zero()}", "k" + name, body);
        }

        /// <summary>The low bits of a column's address, which is a multiple of 4: Burst would see through a constant.</summary>
        private string Zero() => ShareScalar("int", $"(int)((ulong)c{Touched()[0] + 1} & 3)");

        private static string Bits(SpecialType element) => element == SpecialType.System_Double ? "long" : "int";

        /// <summary>
        /// The value for one place of a row whose other values may differ from it. Measured in Unity 7: a choice between values
        /// that are already there is fastest on their bits (0.13 instead of 0.52 ns, and 0.31 instead of 0.45 for three values), and
        /// one with a computed value is fastest as it is, hidden when it does not write the whole component.
        /// </summary>
        private string Stored(Expr value, int component, bool whole, Dictionary<int, string> names, List<string> body)
        {
            if (!KeepsOld(value, component, false)) return Scalar(value, names, body);
            if (Copies(value)) return OnBits(value, names, body);
            string name = Scalar(value, names, body);
            return whole ? name : Hidden(name, component, body);
        }

        private static bool Copies(Expr e) => e.Kind != Expr.NodeKind.Op || e.Text == "select" && Copies(e.Args[1]) && Copies(e.Args[2]);

        /// <summary><c>c ? x : y</c> as <c>y ^ ((x ^ y) &amp; mask)</c>. The 0 keeps Burst from turning it back into a choice.</summary>
        private string OnBits(Expr e, Dictionary<int, string> names, List<string> body)
        {
            if (e.Kind != Expr.NodeKind.Op) return Scalar(e, names, body);
            string bits = Bits(e.Type), condition = Scalar(e.Args[0], names, body), one = e.Type == SpecialType.System_Double ? "1L" : "1";
            string mask = Local(bits, $"({condition} ? -{one} : 0) ^ {Zero()}", (bits == "long" ? "w" : "m") + condition, body);
            string x = OnBits(e.Args[1], names, body), y = OnBits(e.Args[2], names, body), name = "n" + e.Id;
            if (e.Type == SpecialType.System_Int32) return Local("int", $"{y} ^ (({x} ^ {y}) & {mask})", "b" + name, body);
            x = Local(bits, $"*({bits}*)&{x}", "b" + x, body);
            y = Local(bits, $"*({bits}*)&{y}", "b" + y, body);
            Local(bits, $"{y} ^ (({x} ^ {y}) & {mask})", "k" + name, body);
            return Local(LaneEvaluator.Keyword(e.Type), $"*({LaneEvaluator.Keyword(e.Type)}*)&k{name}", "f" + name, body);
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
                return Local("bool", $"((0x{bits:x}{(block * lanes > 32 ? "ul" : "u")} >> i) & 1) != 0", "at" + set.ToString("x"), body);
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
            int[] written = touched.Where(c => _p.Results[c] != null).ToArray();
            if (written.All(c => Partly(c) && _p.Results[c]!.All(l => l.Kind != Expr.NodeKind.Op))) throw new NotVectorizable("it only copies some values of a row");
            var lines = new List<string>();
            Guards(touched, typeNames, lines);
            foreach (string b in _p.Bailouts.Distinct()) lines.Add($"if ({b}) return 0;");

            var body = new List<string>();
            var names = new Dictionary<int, string>();
            var stores = new List<string>();
            foreach (int c in touched)
                if (_p.Results[c] is { } lanes)
                {
                    bool whole = lanes.Length > 1 && !Partly(c);
                    stores.AddRange(lanes.Select((lane, i) => $"{Pointer(c)}[{i}] = {Stored(lane, c, whole, names, body)};"));
                }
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

        /// <summary>Whether some value of a component always stays what it was.</summary>
        private bool Partly(int component)
            => _p.Results[component]!.Where((l, i) => l.Kind == Expr.NodeKind.Load && l.Component == component && l.Lane == i).Any();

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
