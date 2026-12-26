using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace Frent.Native.Generator
{
    /// <summary>
    /// Writes the vector loop of a <see cref="LaneProgram"/>. Columns are read as flat arrays of numbers: with three floats
    /// per row, vector v holds lanes v * width % 3, ... and the pattern repeats every three vectors. A lane may only use
    /// the same lane of components with the same number of lanes, so no value ever has to move inside a vector. Lanes with
    /// different arithmetic are computed side by side and picked with a lane mask.
    /// </summary>
    internal sealed partial class LaneEmitter
    {
        /// <summary>A node of the vector form: one operation on a whole vector.</summary>
        private sealed class Node
        {
            public string Kind = "";     // load, uniform, blend or an Expr operation
            public int Component = -1;
            public string[] Texts = Array.Empty<string>(); // uniform: the scalar of each lane
            public int LaneSet;          // blend: lanes that take Args[0]
            public Node[] Args = Array.Empty<Node>();
            public SpecialType Type;
            public int Id;
            public int Uses;
        }

        // aliases declared by the file that holds the kernel (see Usings)
        private const string K = "FrentKernels.";
        private const string V = "FrentVec";

        /// <summary>The using directives a kernel's text needs, inside a namespace of its own or at the top of the file.</summary>
        public static readonly string[] Usings =
        {
            "using FrentKernels = global::Frent.Native.ForEachKernels;",
            "using FrentVec = global::System.Numerics.Vector;",
            "using FrentVecFloat = global::System.Numerics.Vector<float>;",
            "using FrentVecDouble = global::System.Numerics.Vector<double>;",
            "using FrentVecInt = global::System.Numerics.Vector<int>;",
            "using FrentVecLong = global::System.Numerics.Vector<long>;",
        };

        private readonly LaneProgram _p;
        private readonly Dictionary<string, Node> _nodes = new();
        private readonly Dictionary<string, Node> _unified = new();
        private readonly List<(int[] Lanes, Node Node)> _wider = new();
        private readonly List<string> _setup = new();
        private readonly Dictionary<string, string> _shared = new();

        private LaneEmitter(LaneProgram program) => _p = program;

        /// <summary>
        /// The body of <c>int Kernel(ref TJob job, T1* c1, ..., int count)</c>: handles whole vectors of rows from the
        /// first on and returns how many rows that was.
        /// </summary>
        public static string[] Emit(LaneProgram program, string[] typeNames) => new LaneEmitter(program).Emit(typeNames);

        private string[] Emit(string[] typeNames)
        {
            var lines = new List<string>();
            int[] touched = Enumerable.Range(0, _p.Layouts.Length).Where(c => _p.Layouts[c] != null).ToArray();
            int size = _p.Layouts[touched[0]]!.ElementSize;
            if (touched.Any(c => _p.Layouts[c]!.ElementSize != size)) throw new NotVectorizable("it mixes 4-byte and 8-byte values");

            SortedDictionary<int, List<(int Component, Node Root)>> strands = Strands(touched);
            int widest = strands.Keys.Max();
            int unroll = widest == 1 ? 4 : widest == 2 ? 2 : 1;

            Guards(touched, typeNames, lines);
            string element = LaneEvaluator.Keyword(size == 8 ? SpecialType.System_Double : SpecialType.System_Single);
            lines.Add($"int width = {Vec(element)}.Count, step = {(unroll == 1 ? "width" : "width * " + unroll)};");
            lines.Add("int done = count - count % step;");
            lines.Add($"if (done <= 0 || !{V}.IsHardwareAccelerated) return 0;");
            foreach (string b in _p.Bailouts.Distinct()) lines.Add($"if ({b}) return 0;");

            var body = new List<string>();
            foreach (KeyValuePair<int, List<(int Component, Node Root)>> strand in strands)
            {
                foreach ((_, Node root) in strand.Value) CountUses(root);
                for (int v = 0; v < strand.Key * unroll; v++)
                {
                    var names = new Dictionary<int, string>();
                    var stores = new List<string>();
                    foreach ((int c, Node root) in strand.Value)
                        stores.Add($"*({Vec(_p.Layouts[c]!.Element)}*)({Pointer(c)} + {Index(v)}) = {Trim(Text(root, v, strand.Key, names, body))};");
                    body.AddRange(stores);
                }
                foreach (Node n in _nodes.Values) n.Uses = 0;
            }

            lines.AddRange(_setup);
            int[] columns = touched.Where(c => _nodes.Values.Any(n => n.Kind == "load" && n.Component == c) || _p.Results[c] != null).ToArray();
            foreach (int c in columns)
                lines.Add($"var {Pointer(c)} = ({LaneEvaluator.Keyword(_p.Layouts[c]!.Element)}*)c{c + 1};");
            lines.Add("for (int row = 0; row < done; row += step)");
            lines.Add("{");
            foreach (string b in body) lines.Add("    " + b);
            foreach (int c in columns)
                lines.Add($"    {Pointer(c)} += {(_p.Layouts[c]!.Lanes == 1 ? "step" : _p.Layouts[c]!.Lanes + " * step")};");
            lines.Add("}");
            lines.Add("return done;");
            return lines.ToArray();
        }

        /// <summary>The components lie in memory as the generator thinks they do; the compiler folds these checks away.</summary>
        private void Guards(int[] touched, string[] typeNames, List<string> lines)
        {
            foreach (int c in touched)
            {
                LaneLayout l = _p.Layouts[c]!;
                string checks = $"sizeof({typeNames[c]}) != {l.Lanes * l.ElementSize}";
                foreach (KeyValuePair<string, int> f in _p.UsedFields[c])
                    checks += $" || (byte*)&c{c + 1}->{f.Key.Substring(1)} - (byte*)c{c + 1} != {f.Value * l.ElementSize}";
                lines.Add($"if ({checks}) return 0;");
            }
        }

        /// <summary>Written components with the same number of lanes share one set of vectors.</summary>
        private SortedDictionary<int, List<(int Component, Node Root)>> Strands(int[] touched)
        {
            var strands = new SortedDictionary<int, List<(int Component, Node Root)>>();
            foreach (int c in touched)
            {
                if (_p.Results[c] is not { } lanes) continue;
                Node root = Unify(lanes, (1 << lanes.Length) - 1, lanes.Length);
                if (!strands.TryGetValue(lanes.Length, out var list)) strands.Add(lanes.Length, list = new());
                list.Add((c, root));
            }
            return strands;
        }

        private static string Pointer(int component) => "p" + (component + 1);
        private static string Index(int v) => v == 0 ? "0" : v == 1 ? "width" : v + " * width";

        // ------------------------------------------------------------------ one vector operation for many lanes

        /// <summary>One vector expression whose lane i equals <paramref name="lanes"/>[i] for every i in <paramref name="care"/>.</summary>
        private Node Unify(Expr[] lanes, int care, int stride)
        {
            // shared subexpressions are reached over many paths: do each combination once
            int[] ids = lanes.Select((l, i) => (care & (1 << i)) != 0 ? l.Id : -1).ToArray();
            string key = string.Join(",", ids);
            if (_unified.TryGetValue(key, out Node? node)) return node;
            // a vector that has these lanes right already may hold anything in the others
            foreach ((int[] known, Node wider) in _wider)
                if (known.Length == ids.Length && Enumerable.Range(0, ids.Length).All(i => ids[i] < 0 || ids[i] == known[i])) node = wider;
            node ??= UnifyNew(lanes, care, stride);
            _unified.Add(key, node);
            _wider.Add((ids, node));
            return node;
        }

        private Node UnifyNew(Expr[] lanes, int care, int stride)
        {
            if (SplitCondition(lanes, care, stride) is { } split) return split;
            int first = 0;
            while ((care & (1 << first)) == 0) first++;
            Expr lead = lanes[first];
            int same = 0;
            for (int i = first; i < lanes.Length; i++)
                if ((care & (1 << i)) != 0 && SameShape(lead, lanes[i])) same |= 1 << i;

            Node node;
            switch (lead.Kind)
            {
                case Expr.NodeKind.Load:
                    if (_p.Layouts[lead.Component]!.Lanes != stride) throw new NotVectorizable("it combines components with different numbers of values");
                    for (int i = first; i < lanes.Length; i++)
                        if ((same & (1 << i)) != 0 && lanes[i].Lane != i) throw new NotVectorizable("one value of a row depends on another value of the row (for example Y on X)");
                    node = Get("load", lead.Type, component: lead.Component);
                    break;
                case Expr.NodeKind.Uniform:
                    var texts = new string[stride];
                    for (int i = 0; i < stride; i++) texts[i] = (same & (1 << i)) != 0 ? lanes[i].Text : lead.Text;
                    node = Get("uniform", lead.Type, texts: texts);
                    break;
                default:
                    var args = new Node[lead.Args.Length];
                    for (int a = 0; a < args.Length; a++)
                    {
                        int arg = a;
                        args[a] = Unify(lanes.Select(l => l.Kind == Expr.NodeKind.Op && l.Args.Length > arg ? l.Args[arg] : lead.Args[arg]).ToArray(), same, stride);
                    }
                    node = Get(lead.Text, lead.Type, args: args);
                    break;
            }
            int rest = care & ~same;
            if (rest == 0) return node;
            return Get("blend", lead.Type, laneSet: rest, args: new[] { Unify(lanes, rest, stride), node });
        }

        /// <summary>
        /// Some lanes choose (<c>if (p.Y &lt; 0) p.Y = 0;</c>) and the others do what one of the two choices does anyway: one
        /// choice for all lanes, with the lane mask in its condition, instead of doing the arithmetic twice.
        /// </summary>
        private Node? SplitCondition(Expr[] lanes, int care, int stride)
        {
            bool Chooses(Expr e) => e.Kind == Expr.NodeKind.Op && e.Text == "select";
            int choosing = 0;
            for (int i = 0; i < lanes.Length; i++)
                if ((care & (1 << i)) != 0 && Chooses(lanes[i])) choosing |= 1 << i;
            if (choosing == 0 || choosing == care) return null;
            Expr choice = lanes[Enumerable.Range(0, lanes.Length).First(i => (choosing & (1 << i)) != 0)];
            Expr other = lanes[Enumerable.Range(0, lanes.Length).First(i => (care & ~choosing & (1 << i)) != 0)];
            int kept = SameShape(choice.Args[2], other) ? 2 : SameShape(choice.Args[1], other) ? 1 : 0;
            if (kept == 0) return null;

            Expr[] Argument(int a) => lanes.Select(l => Chooses(l) ? l.Args[a] : a == kept ? l : choice.Args[a]).ToArray();
            Node shared = Unify(Argument(kept), care, stride); // first: the condition often tests the same values
            Node condition = Unify(Argument(0), choosing, stride), taken = Unify(Argument(3 - kept), choosing, stride);
            // lanes that do not choose take the shared side: `mask && c ? taken : shared` or `!mask || c ? shared : taken`
            Node mask = Get("lanes", SpecialType.System_Boolean, laneSet: kept == 2 ? choosing : (1 << stride) - 1 & ~choosing);
            condition = Get(kept == 2 ? "&&" : "||", SpecialType.System_Boolean, args: new[] { mask, condition });
            return Get("select", other.Type, args: kept == 2 ? new[] { condition, taken, shared } : new[] { condition, shared, taken });
        }

        private static bool SameShape(Expr a, Expr b)
            => a.Kind == b.Kind && a.Type == b.Type
                && (a.Kind == Expr.NodeKind.Uniform || (a.Kind == Expr.NodeKind.Load ? a.Component == b.Component : a.Text == b.Text));

        private Node Get(string kind, SpecialType type, int component = -1, string[]? texts = null, int laneSet = 0, Node[]? args = null)
        {
            string key = kind + "|" + (int)type + "|" + component + "|" + laneSet + "|" + string.Join("\u0001", texts ?? Array.Empty<string>()) + "|" + string.Join(",", (args ?? Array.Empty<Node>()).Select(a => a.Id));
            if (_nodes.TryGetValue(key, out Node? n)) return n;
            n = new Node { Kind = kind, Type = type, Component = component, Texts = texts ?? Array.Empty<string>(), LaneSet = laneSet, Args = args ?? Array.Empty<Node>(), Id = _nodes.Count };
            _nodes.Add(key, n);
            return n;
        }

        private static void CountUses(Node n)
        {
            if (n.Uses++ > 0) return;
            foreach (Node a in n.Args) CountUses(a);
        }

        // ------------------------------------------------------------------ text

        private static string Vec(SpecialType element) => Vec(LaneEvaluator.Keyword(element));
        private static string Vec(string keyword) => V + char.ToUpperInvariant(keyword[0]) + keyword.Substring(1);

        /// <summary>The integer type whose vectors hold a condition over values of the strand.</summary>
        private string MaskInt => _p.Layouts.First(l => l != null)!.ElementSize == 8 ? "long" : "int";

        private string Text(Node n, int v, int stride, Dictionary<int, string> names, List<string> body)
        {
            if (names.TryGetValue(n.Id, out string? name)) return name;
            string text;
            switch (n.Kind)
            {
                case "load":
                    text = $"*({Vec(n.Type)}*)({Pointer(n.Component)} + {Index(v)})";
                    break;
                case "uniform":
                    return Uniform(n, v, stride);
                case "lanes":
                    return LaneSet(n.LaneSet, v, stride);
                case "blend":
                    text = $"{V}.ConditionalSelect({LaneSet(n.LaneSet, v, stride)}, {Arg(0)}, {Arg(1)})";
                    break;
                case "select":
                    text = $"{V}.ConditionalSelect({Arg(0)}, {Arg(1)}, {Arg(2)})";
                    break;
                case "neg":
                    // floats: flip the sign bit (0 - x would lose the sign of zero)
                    text = n.Type == SpecialType.System_Int32 ? $"-({Arg(0)})" : $"({Arg(0)} ^ {Share($"new {Vec(n.Type)}(-0{(n.Type == SpecialType.System_Double ? "d" : "f")})")})";
                    break;
                case "~" or "!":
                    text = $"~({Arg(0)})";
                    break;
                case "sqrt":
                    text = $"{V}.SquareRoot({Arg(0)})";
                    break;
                case "abs" or "floor" or "ceiling":
                    text = $"{V}.{char.ToUpperInvariant(n.Kind[0])}{n.Kind.Substring(1)}({Arg(0)})";
                    break;
                case "min" or "max":
                    // integers have one meaning of Min and Max; floats need Math's rules for NaN and -0
                    text = $"{(n.Type == SpecialType.System_Int32 ? V + "." : K)}{(n.Kind == "min" ? "Min" : "Max")}({Arg(0)}, {Arg(1)})";
                    break;
                case "&&" or "||":
                    text = $"({Arg(0)} {n.Kind[0]} {Arg(1)})";
                    break;
                case "!=":
                    text = $"~{V}.Equals({Arg(0)}, {Arg(1)})";
                    break;
                case "<" or "<=" or ">" or ">=" or "==":
                    string compare = n.Kind switch { "<" => "LessThan", "<=" => "LessThanOrEqual", ">" => "GreaterThan", ">=" => "GreaterThanOrEqual", _ => "Equals" };
                    text = $"{V}.{compare}({Arg(0)}, {Arg(1)})";
                    break;
                default:
                    text = $"({Arg(0)} {n.Kind} {Arg(1)})";
                    break;
            }
            if (n.Uses < 2) return text;
            name = $"t{stride}_{v}_{n.Id}";
            body.Add($"var {name} = {Trim(text)};");
            names.Add(n.Id, name);
            return name;

            string Arg(int i) => Text(n.Args[i], v, stride, names, body);
        }

        /// <summary>Drops the parentheses around a whole expression.</summary>
        private static string Trim(string text)
        {
            if (text[0] != '(') return text;
            int depth = 0;
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] == '(') depth++;
                else if (text[i] == ')' && --depth == 0) return i == text.Length - 1 ? text.Substring(1, i - 1) : text;
            }
            return text;
        }

        /// <summary>Before the loop: a vector with the scalar of every lane it holds.</summary>
        private string Uniform(Node n, int v, int stride)
        {
            bool mask = n.Type == SpecialType.System_Boolean;
            string type = mask ? MaskInt : LaneEvaluator.Keyword(n.Type);
            string Splat(string text) => Share($"new {Vec(type)}({(mask ? "(" + text + " ? -1 : 0)" : text)})");

            string value = Splat(n.Texts[0]);
            foreach (IGrouping<string, int> g in Enumerable.Range(0, stride).GroupBy(i => n.Texts[i]))
            {
                if (g.Key == n.Texts[0]) continue;
                value = Share($"{V}.ConditionalSelect({LaneSet(g.Aggregate(0, (s, i) => s | (1 << i)), v, stride)}, {Splat(g.Key)}, {value})");
            }
            return value;
        }

        /// <summary>Before the loop: all bits set where vector <paramref name="v"/> holds a lane of <paramref name="set"/>.</summary>
        private string LaneSet(int set, int v, int stride)
        {
            string masks = string.Join(" | ", Enumerable.Range(0, stride).Where(i => (set & (1 << i)) != 0)
                .Select(i => $"{K}LaneMask{(MaskInt == "long" ? "64" : "32")}({stride}, {i}, {v % stride})"));
            return Share(masks);
        }

        private string Share(string text)
        {
            if (_shared.TryGetValue(text, out string? name)) return name;
            name = "u" + _shared.Count;
            _shared.Add(text, name);
            _setup.Add($"var {name} = {text};");
            return name;
        }
    }
}
