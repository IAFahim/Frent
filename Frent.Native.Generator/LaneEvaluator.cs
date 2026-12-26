using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Frent.Native.Generator
{
    /// <summary>What a job's Execute does to one row: the final value of every lane it writes.</summary>
    internal sealed class LaneProgram
    {
        /// <summary>The body uses vector types or runs parts of itself conditionally: what keeps Burst from vectorizing the row loop itself.</summary>
        public bool StopsBurst;
        /// <summary>One entry per component parameter, in kernel order; null when the body never touches it.</summary>
        public LaneLayout?[] Layouts = Array.Empty<LaneLayout?>();
        /// <summary>Per component: the value of each lane after Execute, or null when no lane is written.</summary>
        public Expr[]?[] Results = Array.Empty<Expr[]?>();
        /// <summary>Scalar conditions (C#) under which Execute would throw; the kernel leaves the rows alone then.</summary>
        public List<string> Bailouts = new();
        /// <summary>Component fields from other assemblies, as C# paths with their first lane: checked against the real layout.</summary>
        public SortedDictionary<string, int>[] UsedFields = Array.Empty<SortedDictionary<string, int>>();
        /// <summary>Private job fields the kernel reads through an accessor: field name and type.</summary>
        public SortedDictionary<string, string> PrivateFields = new(StringComparer.Ordinal);
    }

    /// <summary>
    /// Runs the body of an Execute method on symbols instead of numbers. Anything whose result, order or side effects a
    /// vector of rows could change throws <see cref="NotVectorizable"/>, and the job keeps its row-by-row loop.
    /// </summary>
    internal sealed class LaneEvaluator
    {
        /// <summary>ForEachKernels.MaxStride of Frent.Native.</summary>
        private const int MaxStride = 16;

        /// <summary>A place that can be read and written: some lanes of a component or of a local.</summary>
        private readonly struct Place
        {
            public readonly int Component; // -1: a local
            public readonly ILocalSymbol? Local;
            public readonly int First, Count;
            public readonly string Path;
            /// <summary>A struct on the path comes from another assembly, whose metadata does not say how its fields lie.</summary>
            public readonly bool CheckLayout;

            public Place(int component, ILocalSymbol? local, int first, int count, string path, bool checkLayout = false)
            {
                CheckLayout = checkLayout;
                Component = component;
                Local = local;
                First = first;
                Count = count;
                Path = path;
            }
        }

        private sealed class State
        {
            public Expr[]?[] Components = Array.Empty<Expr[]?>();
            public Dictionary<ILocalSymbol, Expr[]> Locals = new(SymbolEqualityComparer.Default);

            public State Clone() => new()
            {
                Components = Components.Select(c => (Expr[]?)c?.Clone()).ToArray(),
                Locals = Locals.ToDictionary(p => p.Key, p => (Expr[])p.Value.Clone(), (IEqualityComparer<ILocalSymbol>)SymbolEqualityComparer.Default),
            };
        }

        private readonly Compilation _compilation;
        private readonly IMethodSymbol _execute;
        private readonly Dictionary<ISymbol, int> _components = new(SymbolEqualityComparer.Default);
        private readonly bool _insideJob;
        private readonly bool _burst;
        private int _conditional; // > 0 while the statements only run for some rows
        private readonly ExprPool _pool = new();
        private readonly LaneProgram _program = new();
        private readonly Dictionary<ILocalSymbol, Place> _refLocals = new(SymbolEqualityComparer.Default);
        private State _state = new();

        /// <param name="components">The parameters that are component columns, in kernel order.</param>
        /// <param name="insideJob">The kernel is written inside the job struct, so it can read private fields.</param>
        /// <param name="burst">For a Unity job: Unity's math types and functions, and calls that .NET has no vector form for.</param>
        private LaneEvaluator(Compilation compilation, IMethodSymbol execute, IReadOnlyList<IParameterSymbol> components, bool insideJob, bool burst)
        {
            _burst = burst;
            _compilation = compilation;
            _execute = execute;
            _insideJob = insideJob;
            for (int i = 0; i < components.Count; i++) _components.Add(components[i], i);
            _program.Layouts = new LaneLayout?[components.Count];
            _program.UsedFields = components.Select(_ => new SortedDictionary<string, int>(StringComparer.Ordinal)).ToArray();
            _state.Components = new Expr[]?[components.Count];
        }

        /// <summary>The arithmetic of <paramref name="execute"/>. Throws <see cref="NotVectorizable"/> with the reason when there is no vector form.</summary>
        public static LaneProgram Evaluate(Compilation compilation, IMethodSymbol execute, IReadOnlyList<IParameterSymbol> components, bool insideJob, bool burst, CancellationToken ct)
        {
            if (execute.IsAsync || execute.IsGenericMethod || execute.DeclaringSyntaxReferences.Length != 1) throw new NotVectorizable("Execute has no plain body");
            SyntaxNode node = execute.DeclaringSyntaxReferences[0].GetSyntax(ct);
            if (node is not MethodDeclarationSyntax { Body: not null } and not MethodDeclarationSyntax { ExpressionBody: not null }) throw new NotVectorizable("Execute has no plain body");
            var method = (IMethodBodyOperation?)compilation.GetSemanticModel(node.SyntaxTree).GetOperation(node, ct);
            IBlockOperation? block = method?.BlockBody ?? method?.ExpressionBody;
            if (block is null) throw new NotVectorizable("Execute has no plain body");

            var e = new LaneEvaluator(compilation, execute, components, insideJob, burst);
            e.Statements(block.Operations, 0, top: true);

            LaneProgram p = e._program;
            p.Results = new Expr[]?[components.Count];
            for (int c = 0; c < components.Count; c++)
            {
                if (e._state.Components[c] is not { } lanes) continue;
                for (int i = 0; i < lanes.Length; i++)
                {
                    if (lanes[i].Kind == Expr.NodeKind.Load && lanes[i].Component == c && lanes[i].Lane == i) continue;
                    p.Results[c] = lanes;
                    break;
                }
            }
            if (p.Results.All(r => r is null)) throw new NotVectorizable("it writes no component");
            return p;
        }

        // ------------------------------------------------------------------ statements

        private void Statements(IReadOnlyList<IOperation> statements, int from, bool top)
        {
            for (int i = from; i < statements.Count; i++)
            {
                switch (statements[i])
                {
                    case IReturnOperation { ReturnedValue: null } when top:
                        return;
                    // `if (x) return;` in the method body: the rest of the body is the other branch
                    case IConditionalOperation { WhenFalse: null } guard when top && EndsWithReturn(guard.WhenTrue):
                    {
                        int next = i + 1;
                        Branch(guard.Condition, () => Statement(guard.WhenTrue, dropReturn: true), () => Statements(statements, next, top: true));
                        return;
                    }
                    default:
                        Statement(statements[i], dropReturn: false);
                        break;
                }
            }
        }

        private static bool EndsWithReturn(IOperation op) => op switch
        {
            IReturnOperation { ReturnedValue: null } => true,
            IBlockOperation b => b.Operations.Length > 0 && b.Operations[b.Operations.Length - 1] is IReturnOperation { ReturnedValue: null },
            _ => false,
        };

        private void Statement(IOperation op, bool dropReturn)
        {
            switch (op)
            {
                case IBlockOperation block:
                    int count = block.Operations.Length;
                    if (dropReturn && count > 0 && block.Operations[count - 1] is IReturnOperation) count--;
                    for (int i = 0; i < count; i++) Statement(block.Operations[i], dropReturn: false);
                    break;
                case IReturnOperation when dropReturn:
                case IEmptyOperation:
                    break;
                case IExpressionStatementOperation e:
                    Value(e.Operation);
                    break;
                case IVariableDeclarationGroupOperation group:
                    foreach (IVariableDeclarationOperation d in group.Declarations)
                        foreach (IVariableDeclaratorOperation v in d.Declarators)
                            Declare(v, v.Initializer ?? d.Initializer);
                    break;
                case IConditionalOperation c:
                    Branch(c.Condition, () => Statement(c.WhenTrue, dropReturn: false), () => { if (c.WhenFalse != null) Statement(c.WhenFalse, dropReturn: false); });
                    break;
                default:
                    throw Unsupported(op);
            }
        }

        private void Declare(IVariableDeclaratorOperation v, IVariableInitializerOperation? init)
        {
            if (v.Symbol.IsFixed) throw Unsupported(v);
            if (v.Symbol.IsRef)
            {
                if (init is null || PlaceOf(init.Value) is not { } place) throw Unsupported(v);
                _refLocals.Add(v.Symbol, place);
                return;
            }
            if (init is null) return;
            Expr[] value = Value(init.Value);
            if (value.Length != LanesOf(v.Symbol.Type)) throw Unsupported(v);
            _state.Locals[v.Symbol] = (Expr[])value.Clone();
        }

        private void Branch(IOperation condition, Action whenTrue, Action whenFalse)
        {
            Expr c = Scalar(condition);
            State before = _state;
            _program.StopsBurst = true;
            _conditional++;
            _state = before.Clone();
            whenTrue();
            State a = _state;
            _state = before.Clone();
            whenFalse();
            State b = _state;
            _conditional--;

            var merged = new State { Components = new Expr[]?[a.Components.Length] };
            for (int i = 0; i < merged.Components.Length; i++)
            {
                Expr[]? x = a.Components[i], y = b.Components[i];
                merged.Components[i] = x is null && y is null ? null : Merge(c, x ?? Loads(i), y ?? Loads(i));
            }
            foreach (ILocalSymbol l in before.Locals.Keys.Concat(a.Locals.Keys.Where(k => b.Locals.ContainsKey(k) && !before.Locals.ContainsKey(k))))
                merged.Locals[l] = Merge(c, a.Locals[l], b.Locals[l]);
            _state = merged;
        }

        private Expr[] Merge(Expr condition, Expr[] a, Expr[] b)
        {
            var r = new Expr[a.Length];
            for (int i = 0; i < r.Length; i++) r[i] = Select(condition, a[i], b[i]);
            return r;
        }

        private Expr Select(Expr condition, Expr a, Expr b)
        {
            if (a == b) return a;
            if (a.Type != b.Type) throw new NotVectorizable("two branches give different types");
            if (condition.IsUniform && a.IsUniform && b.IsUniform) return _pool.Uniform("(" + condition.Text + " ? " + a.Text + " : " + b.Text + ")", a.Type);
            return _pool.Op("select", a.Type, condition, a, b);
        }

        // ------------------------------------------------------------------ places

        private Expr[] Loads(int component)
        {
            LaneLayout layout = LayoutOf(component);
            var r = new Expr[layout.Lanes];
            for (int i = 0; i < r.Length; i++) r[i] = _pool.Load(component, i, layout.Element);
            return r;
        }

        private LaneLayout LayoutOf(int component)
        {
            if (_program.Layouts[component] is { } known) return known;
            IParameterSymbol p = (IParameterSymbol)_components.First(x => x.Value == component).Key;
            LaneLayout layout = LaneLayout.Of(p.Type) ?? throw new NotVectorizable(Name(p.Type) + " is not all floats, all doubles or all ints");
            if (layout.Lanes > MaxStride) throw new NotVectorizable(Name(p.Type) + " has more than " + MaxStride + " values");
            if (_burst && HoldsVector(p.Type)) _program.StopsBurst = true;
            return _program.Layouts[component] = layout;
        }

        /// <summary>Burst reads such a component as whole vectors, even where the job only names one value of them.</summary>
        private static bool HoldsVector(ITypeSymbol type)
            => UnityMath.IsVector(type) || !LaneLayout.IsElement(type.SpecialType) && type.GetMembers().OfType<IFieldSymbol>().Any(f => !f.IsStatic && HoldsVector(f.Type));

        /// <summary>The component or local lanes that <paramref name="op"/> names, or null when it is not such a place.</summary>
        private Place? PlaceOf(IOperation op)
        {
            switch (op)
            {
                case IParenthesizedOperation p:
                    return PlaceOf(p.Operand);
                case IParameterReferenceOperation p when _components.TryGetValue(p.Parameter, out int component):
                    return new Place(component, null, 0, LayoutOf(component).Lanes, "");
                case ILocalReferenceOperation l:
                    if (_refLocals.TryGetValue(l.Local, out Place alias)) return alias;
                    return new Place(-1, l.Local, 0, LanesOf(l.Local.Type), "");
                case IFieldReferenceOperation { Instance: { } instance } f:
                    if (PlaceOf(instance) is not { } outer) return null;
                    if (f.Field.IsVolatile || LaneLayout.Of(f.Field.Type) is not { } inner) throw Unsupported(op);
                    bool check = outer.CheckLayout || f.Field.DeclaringSyntaxReferences.IsEmpty;
                    if (check && outer.Local is null && !_compilation.IsSymbolAccessibleWithin(f.Field, _compilation.Assembly))
                        throw new NotVectorizable("the generated code cannot reach the field '" + f.Field.Name + "'");
                    return new Place(outer.Component, outer.Local, outer.First + LaneLayout.OffsetOf(f.Field), inner.Lanes, outer.Path + "." + Escape(f.Field.Name), check);
                default:
                    return null;
            }
        }

        private static int LanesOf(ITypeSymbol type) => LaneLayout.Of(type)?.Lanes ?? 1;

        private Expr[] Read(in Place place)
        {
            Expr[] all;
            if (place.Local != null)
            {
                if (!_state.Locals.TryGetValue(place.Local, out all!)) throw new NotVectorizable("a local is read before it is set as a whole");
            }
            else
            {
                Use(place);
                all = _state.Components[place.Component] ??= Loads(place.Component);
            }
            var r = new Expr[place.Count];
            Array.Copy(all, place.First, r, 0, r.Length);
            return r;
        }

        private void Write(in Place place, Expr[] value)
        {
            if (value.Length != place.Count) throw new NotVectorizable("an assignment changes the shape of a value");
            Expr[] all;
            if (place.Local != null)
            {
                if (!_state.Locals.TryGetValue(place.Local, out all!))
                {
                    if (place.First != 0 || place.Count != LanesOf(place.Local.Type)) throw new NotVectorizable("a local is set field by field");
                    _state.Locals[place.Local] = (Expr[])value.Clone();
                    return;
                }
            }
            else
            {
                Use(place);
                all = _state.Components[place.Component] ??= Loads(place.Component);
            }
            Array.Copy(value, 0, all, place.First, value.Length);
        }

        private void Use(in Place place)
        {
            if (place.Path.Length > 0 && place.CheckLayout) _program.UsedFields[place.Component][place.Path] = place.First;
        }

        // ------------------------------------------------------------------ values

        private Expr Scalar(IOperation op)
        {
            Expr[] v = Value(op);
            return v.Length == 1 ? v[0] : throw Unsupported(op);
        }

        private Expr[] Value(IOperation op)
        {
            if (op.ConstantValue is { HasValue: true, Value: { } constant } && op.Type is { } ct && Literal(constant, ct.SpecialType) is { } text)
                return One(_pool.Uniform(text, ct.SpecialType));

            switch (op)
            {
                case IParenthesizedOperation p:
                    return Value(p.Operand);
                case IParameterReferenceOperation or ILocalReferenceOperation or IFieldReferenceOperation:
                    if (JobField(op) is { } field) return field;
                    if (PlaceOf(op) is { } place) return Read(place);
                    if (_burst && op is IFieldReferenceOperation { Field: { IsStatic: true, Name: "zero" } z } && UnityMath.IsVector(z.ContainingType)) return Zero(op.Type!, op);
                    throw Unsupported(op);
                case IPropertyReferenceOperation { Instance: { } whole, Arguments.Length: 0 } swizzle when _burst && UnityMath.Swizzle(swizzle.Property) is { } order:
                {
                    Expr[] v = Value(whole);
                    return order.Select(i => v[i]).ToArray();
                }
                case IConversionOperation c:
                    return Convert(c);
                case ISimpleAssignmentOperation { IsRef: false } a:
                {
                    if (PlaceOf(a.Target) is not { } target) throw Unsupported(a.Target);
                    Expr[] v = Value(a.Value);
                    Write(target, v);
                    return v;
                }
                case ICompoundAssignmentOperation a:
                {
                    if (PlaceOf(a.Target) is not { } target) throw Unsupported(a.Target);
                    if (!a.InConversion.IsIdentity || !a.OutConversion.IsIdentity) throw Unsupported(op);
                    Expr[] left = Read(target);
                    Expr[] v = Binary(a, a.OperatorKind, a.OperatorMethod, a.IsChecked, a.IsLifted, left, a.Target.Type!, Value(a.Value), a.Value.Type!, a.Type!);
                    Write(target, v);
                    return v;
                }
                case IIncrementOrDecrementOperation i:
                {
                    if (PlaceOf(i.Target) is not { } target || i.OperatorMethod != null || i.IsLifted || i.Type is null || !LaneLayout.IsElement(i.Type.SpecialType)) throw Unsupported(op);
                    CheckOverflow(i.IsChecked, i.Type, op);
                    Expr[] old = Read(target);
                    Expr one = _pool.Uniform(i.Type.SpecialType switch { SpecialType.System_Single => "1f", SpecialType.System_Double => "1d", _ => "1" }, i.Type.SpecialType);
                    Expr[] v = One(Arithmetic(i.Kind == OperationKind.Increment ? "+" : "-", old[0], one));
                    Write(target, v);
                    return i.IsPostfix ? old : v;
                }
                case IUnaryOperation u:
                    return Unary(u);
                case IBinaryOperation b:
                {
                    if (b.OperatorKind is BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr)
                    {
                        if (b.OperatorMethod != null) throw Unsupported(op);
                        // the right side may assign (rare) only when the left side lets it run
                        Expr left = Scalar(b.LeftOperand);
                        RequirePure(b.RightOperand);
                        return One(Logic(b.OperatorKind == BinaryOperatorKind.ConditionalAnd ? "&&" : "||", left, Scalar(b.RightOperand)));
                    }
                    return Binary(b, b.OperatorKind, b.OperatorMethod, b.IsChecked, b.IsLifted, Value(b.LeftOperand), b.LeftOperand.Type!, Value(b.RightOperand), b.RightOperand.Type!, b.Type!);
                }
                case IConditionalOperation { WhenFalse: { } whenFalse } c when c.Type != null && !c.IsRef:
                {
                    Expr condition = Scalar(c.Condition);
                    RequirePure(c.WhenTrue);
                    RequirePure(whenFalse);
                    _program.StopsBurst = true;
                    _conditional++;
                    Expr[] a = Value(c.WhenTrue), b = Value(whenFalse);
                    _conditional--;
                    return Merge(condition, a, b);
                }
                case IInvocationOperation call:
                    return Call(call);
                case IObjectCreationOperation creation:
                    return Create(creation);
                case IDefaultValueOperation d when d.Type != null:
                    return Zero(d.Type, op);
                default:
                    throw Unsupported(op);
            }
        }

        private static Expr[] One(Expr e) => new[] { e };

        private Expr[] Zero(ITypeSymbol type, IOperation op)
        {
            if (LaneLayout.Of(type) is not { } layout) throw Unsupported(op);
            Expr zero = _pool.Uniform(layout.Element switch { SpecialType.System_Single => "0f", SpecialType.System_Double => "0d", _ => "0" }, layout.Element);
            return Enumerable.Repeat(zero, layout.Lanes).ToArray();
        }

        /// <summary>A field of the job itself (<c>Dt</c>, <c>Settings.Drag</c>): the same for every row, so read once.</summary>
        private Expr[]? JobField(IOperation op)
        {
            var path = new Stack<IFieldSymbol>();
            IOperation? o = op;
            while (o is IFieldReferenceOperation f)
            {
                path.Push(f.Field);
                o = f.Instance;
            }
            if (path.Count == 0 || o is not IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance }) return null;

            IFieldSymbol first = path.Peek();
            string text = "job";
            foreach (IFieldSymbol f in path)
            {
                if (f.IsVolatile) throw Unsupported(op);
                if (_insideJob || _compilation.IsSymbolAccessibleWithin(f, _compilation.Assembly)) text += "." + Escape(f.Name);
                else if (!_burst && ReferenceEquals(f, first) && _compilation.IsSymbolAccessibleWithin(f.Type, _compilation.Assembly))
                {
                    _program.PrivateFields[f.Name] = f.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                    text = AccessorName(f.Name) + "(ref job)";
                }
                else throw new NotVectorizable("the generated code cannot reach the field '" + f.Name + "'" + (_burst ? " (make it public)" : ""));
            }

            ITypeSymbol type = ((IFieldReferenceOperation)op).Field.Type;
            if (IsScalar(type.SpecialType)) return One(_pool.Uniform(text, type.SpecialType));
            var lanes = new List<Expr>();
            Flatten(type, text, lanes, op);
            return lanes.ToArray();
        }

        private void Flatten(ITypeSymbol type, string text, List<Expr> lanes, IOperation op)
        {
            if (LaneLayout.IsElement(type.SpecialType))
            {
                lanes.Add(_pool.Uniform(text, type.SpecialType));
                return;
            }
            if (LaneLayout.Of(type) is null) throw Unsupported(op);
            foreach (IFieldSymbol f in type.GetMembers().OfType<IFieldSymbol>().Where(f => !f.IsStatic))
            {
                if (f.IsImplicitlyDeclared || !_compilation.IsSymbolAccessibleWithin(f, _insideJob ? _execute.ContainingType : (ISymbol)_compilation.Assembly))
                    throw new NotVectorizable("the generated code cannot reach the field '" + f.Name + "'");
                Flatten(f.Type, text + "." + Escape(f.Name), lanes, op);
            }
        }

        public static string AccessorName(string field) => "Field_" + field.TrimStart('@');

        private static string Escape(string name)
            => Microsoft.CodeAnalysis.CSharp.SyntaxFacts.GetKeywordKind(name) != Microsoft.CodeAnalysis.CSharp.SyntaxKind.None ? "@" + name : name;

        /// <summary>Numbers and bools that a job field may hold and arithmetic before the loop may use.</summary>
        private static bool IsScalar(SpecialType t) => t is SpecialType.System_Boolean or (>= SpecialType.System_SByte and <= SpecialType.System_Double and not SpecialType.System_Decimal);

        private Expr[] Convert(IConversionOperation c)
        {
            if (c.IsTryCast || c.Type is null || c.Operand.Type is null) throw Unsupported(c);
            Expr[] v = Value(c.Operand);
            if (c.OperatorMethod != null)
            {
                // Unity: `float3 v = 1f` sets every value, and Vector3 and float3 convert into each other value by value
                if (!_burst || LaneLayout.Of(c.Type) is not { } layout || !IsVector(c.Type) || v[0].Type != layout.Element) throw Unsupported(c);
                _program.StopsBurst = true;
                if (v.Length == layout.Lanes && IsVector(c.Operand.Type)) return v;
                if (v.Length == 1 && LaneLayout.IsElement(c.Operand.Type.SpecialType)) return Enumerable.Repeat(v[0], layout.Lanes).ToArray();
                throw Unsupported(c);
            }
            if (SymbolEqualityComparer.Default.Equals(c.Type, c.Operand.Type)) return v;
            SpecialType to = c.Type.SpecialType;
            if (_burst && v.Length == 1 && !v[0].IsUniform && LaneLayout.IsElement(v[0].Type) && IsFloating(to))
                return One(_pool.Op("(" + Keyword(to) + ")", to, v[0]));
            if (v.Length == 1 && v[0].IsUniform && IsScalar(to) && IsScalar(v[0].Type) && to != SpecialType.System_Boolean)
            {
                CheckOverflow(c.IsChecked, c.Type, c);
                return One(_pool.Uniform("((" + Keyword(to) + ")" + v[0].Text + ")", to));
            }
            throw Unsupported(c);
        }

        private Expr[] Unary(IUnaryOperation u)
        {
            if (u.IsLifted || u.Type is null) throw Unsupported(u);
            Expr[] v = Value(u.Operand);
            if (u.OperatorMethod != null)
            {
                // System.Numerics negates as 0 - x on some runtimes, which keeps +0 where the sign flip gives -0
                if (u.OperatorKind != UnaryOperatorKind.Minus || !(IsFrentVector(u.OperatorMethod.ContainingType) || _burst && IsVector(u.OperatorMethod.ContainingType))) throw Unsupported(u);
                _program.StopsBurst = true;
                return v.Select(x => Negate(x)).ToArray();
            }
            switch (u.OperatorKind)
            {
                case UnaryOperatorKind.Plus:
                    return v;
                case UnaryOperatorKind.Minus:
                    CheckOverflow(u.IsChecked, u.Type, u);
                    return One(Negate(v[0]));
                case UnaryOperatorKind.Not when v[0].Type == SpecialType.System_Boolean:
                    return One(v[0].IsUniform ? _pool.Uniform("(!" + v[0].Text + ")", SpecialType.System_Boolean) : _pool.Op("!", SpecialType.System_Boolean, v[0]));
                case UnaryOperatorKind.BitwiseNegation when v[0].Type == SpecialType.System_Int32:
                    return One(v[0].IsUniform ? _pool.Uniform("(~" + v[0].Text + ")", v[0].Type) : _pool.Op("~", v[0].Type, v[0]));
                default:
                    throw Unsupported(u);
            }
        }

        private Expr Negate(Expr x) => x.IsUniform ? _pool.Uniform("(-" + x.Text + ")", x.Type)
            : LaneLayout.IsElement(x.Type) ? _pool.Op("neg", x.Type, x) : throw new NotVectorizable("it negates a " + Keyword(x.Type));

        private Expr[] Binary(IOperation op, BinaryOperatorKind kind, IMethodSymbol? method, bool isChecked, bool isLifted,
            Expr[] left, ITypeSymbol leftType, Expr[] right, ITypeSymbol rightType, ITypeSymbol type)
        {
            if (isLifted) throw Unsupported(op);
            string? symbol = kind switch
            {
                BinaryOperatorKind.Add => "+",
                BinaryOperatorKind.Subtract => "-",
                BinaryOperatorKind.Multiply => "*",
                BinaryOperatorKind.Divide => "/",
                BinaryOperatorKind.And => "&",
                BinaryOperatorKind.Or => "|",
                BinaryOperatorKind.ExclusiveOr => "^",
                BinaryOperatorKind.LessThan => "<",
                BinaryOperatorKind.LessThanOrEqual => "<=",
                BinaryOperatorKind.GreaterThan => ">",
                BinaryOperatorKind.GreaterThanOrEqual => ">=",
                BinaryOperatorKind.Equals => "==",
                BinaryOperatorKind.NotEquals => "!=",
                _ => null,
            };
            if (symbol is null) throw Unsupported(op);

            if (method != null)
            {
                // vector types: + - * / work value by value, and a scalar side goes to every value
                bool compared = _burst && symbol is "<" or "<=" or ">" or ">=" or "==" or "!=" && UnityMath.IsVector(method.ContainingType) && UnityMath.IsBools(type);
                if (!compared && (symbol is not ("+" or "-" or "*" or "/") || !IsVector(method.ContainingType) || !IsVector(type))) throw Unsupported(op);
                int n = Math.Max(left.Length, right.Length);
                if ((left.Length != n && left.Length != 1) || (right.Length != n && right.Length != 1)) throw Unsupported(op);
                if (symbol == "/" && !IsFloating(left[0].Type)) throw new NotVectorizable("it divides integers");
                _program.StopsBurst = true;
                var r = new Expr[n];
                for (int i = 0; i < n; i++)
                {
                    Expr x = left[left.Length == 1 ? 0 : i], y = right[right.Length == 1 ? 0 : i];
                    r[i] = compared ? Compare(symbol, x, y) : Arithmetic(symbol, x, y);
                }
                return r;
            }

            if (left.Length != 1 || right.Length != 1) throw Unsupported(op);
            Expr a = left[0], b = right[0];
            if (a.Type != b.Type) throw Unsupported(op);
            if (a.Type == SpecialType.System_Boolean)
            {
                if (symbol is "&" or "|") return One(Logic(symbol + symbol, a, b));
                throw Unsupported(op);
            }
            bool compares = symbol is "<" or "<=" or ">" or ">=" or "==" or "!=";
            if (!compares) CheckOverflow(isChecked, type, op);
            if (symbol == "/" && !IsFloating(a.Type)) throw new NotVectorizable("it divides integers");
            if (a.IsUniform && b.IsUniform)
            {
                // `(float)` keeps the exact type of the original expression
                string t = "(" + a.Text + " " + symbol + " " + b.Text + ")";
                return One(_pool.Uniform(compares ? t : "((" + Keyword(type.SpecialType) + ")" + t + ")", type.SpecialType));
            }
            if (compares) return One(_pool.Op(symbol, SpecialType.System_Boolean, a, b));
            if (symbol is "&" or "|" or "^" && a.Type != SpecialType.System_Int32) throw Unsupported(op);
            return One(Arithmetic(symbol, a, b));
        }

        private Expr Compare(string symbol, Expr a, Expr b)
        {
            if (a.Type != b.Type) throw new NotVectorizable("it mixes number types");
            return a.IsUniform && b.IsUniform ? _pool.Uniform("(" + a.Text + " " + symbol + " " + b.Text + ")", SpecialType.System_Boolean)
                : _pool.Op(symbol, SpecialType.System_Boolean, a, b);
        }

        private Expr Arithmetic(string symbol, Expr a, Expr b)
        {
            if (a.Type != b.Type || !LaneLayout.IsElement(a.Type)) throw new NotVectorizable("it mixes number types");
            if (a.IsUniform && b.IsUniform) return _pool.Uniform("((" + Keyword(a.Type) + ")(" + a.Text + " " + symbol + " " + b.Text + "))", a.Type);
            return _pool.Op(symbol, a.Type, a, b);
        }

        private Expr Logic(string symbol, Expr a, Expr b)
            => a.IsUniform && b.IsUniform ? _pool.Uniform("(" + a.Text + " " + symbol + " " + b.Text + ")", SpecialType.System_Boolean)
                : _pool.Op(symbol, SpecialType.System_Boolean, a, b);

        private Expr[] Call(IInvocationOperation call)
        {
            IMethodSymbol m = call.TargetMethod;
            string owner = m.ContainingType.ToDisplayString();
            if (_burst && !(owner == "System.Math" || owner == "System.MathF") || _burst && m.Name != "Clamp") return UnityCall(call, m, owner);
            if (!m.IsStatic || owner is not ("System.Math" or "System.MathF")) throw Unsupported(call);
            var args = new Expr[call.Arguments.Length];
            foreach (IArgumentOperation a in call.Arguments) args[a.Parameter!.Ordinal] = Scalar(a.Value);
            SpecialType type = m.ReturnType.SpecialType;
            if (!LaneLayout.IsElement(type) || args.Any(a => a.Type != type)) throw Unsupported(call);

            bool floating = IsFloating(type);
            switch (m.Name)
            {
                // Math.Abs(int) throws for int.MinValue
                case "Abs" or "Sqrt" or "Floor" or "Ceiling" when args.Length == 1 && floating:
                case "Min" or "Max" when args.Length == 2:
                    break;
                // Math.Clamp throws when min > max; with values that are the same for every row one check before the loop does
                case "Clamp" when args.Length == 3 && args[1].IsUniform && args[2].IsUniform:
                    if (args[0].IsUniform) throw Unsupported(call);
                    _program.Bailouts.Add(args[1].Text + " > " + args[2].Text);
                    Expr below = _pool.Op("<", SpecialType.System_Boolean, args[0], args[1]);
                    Expr above = _pool.Op(">", SpecialType.System_Boolean, args[0], args[2]);
                    return One(Select(below, args[1], Select(above, args[2], args[0])));
                default:
                    throw Unsupported(call);
            }
            if (args.All(a => a.IsUniform)) return One(_pool.Uniform("global::" + owner + "." + m.Name + "(" + string.Join(", ", args.Select(a => a.Text)) + ")", type));
            return One(_pool.Op(m.Name.ToLowerInvariant(), type, args));
        }

        /// <summary>Unity.Mathematics.math, UnityEngine.Mathf and System.Math inside a Burst job.</summary>
        private Expr[] UnityCall(IInvocationOperation call, IMethodSymbol m, string owner)
        {
            if (!m.IsStatic || m.IsGenericMethod || m.Parameters.Any(p => p.RefKind != RefKind.None) || !UnityMath.IsOwner(owner)) throw Unsupported(call);
            var args = new Expr[m.Parameters.Length][];
            foreach (IArgumentOperation a in call.Arguments)
            {
                if (a.ArgumentKind is not (ArgumentKind.Explicit or ArgumentKind.DefaultValue)) throw Unsupported(call);
                args[a.Parameter!.Ordinal] = Value(a.Value);
            }
            if (args.Any(a => a.Length > 1)) _program.StopsBurst = true;

            if (UnityMath.ByValue(owner, m.Name, args.Length) is { } cost)
            {
                if (cost == UnityMath.Cost.High && _conditional > 0) throw new NotVectorizable("`" + m.Name + "` runs only for some rows");
                // Math.Abs(int) throws for int.MinValue
                if (LaneLayout.Of(m.ReturnType) is not { } result || (owner is "System.Math" && m.Name == "Abs" && !IsFloating(result.Element))) throw Unsupported(call);
                var r = new Expr[result.Lanes];
                for (int i = 0; i < r.Length; i++)
                {
                    int lane = i;
                    Expr[] at = args.Select(a => a.Length == 1 ? a[0] : a.Length == r.Length ? a[lane] : throw Unsupported(call)).ToArray();
                    if (at.Any(x => x.Type != result.Element)) throw Unsupported(call);
                    string function = "global::" + owner + "." + m.Name;
                    r[i] = at.All(x => x.IsUniform) ? _pool.Uniform(function + "(" + string.Join(", ", at.Select(x => x.Text)) + ")", result.Element) : _pool.Op("@" + function, result.Element, at);
                }
                return r;
            }
            if (owner != UnityMath.Functions) throw Unsupported(call);

            Expr Call1(string name, Expr x)
            {
                string function = "global::" + UnityMath.Functions + "." + name;
                return x.IsUniform ? _pool.Uniform(function + "(" + x.Text + ")", x.Type) : _pool.Op("@" + function, x.Type, x);
            }
            Expr[] Each(string symbol, Expr[] x, Expr[] y) => Enumerable.Range(0, Math.Max(x.Length, y.Length)).Select(i => Arithmetic(symbol, x[x.Length == 1 ? 0 : i], y[y.Length == 1 ? 0 : i])).ToArray();
            Expr Fold(string symbol, Expr[] x) => x.Aggregate((a, b) => Arithmetic(symbol, a, b));
            Expr Dot(Expr[] x, Expr[] y) => Fold("+", Each("*", x, y));

            bool floating = args.Length > 0 && IsFloating(args[0][0].Type);
            switch (m.Name)
            {
                case "float2" or "float3" or "float4" or "double2" or "double3" or "double4" or "int2" or "int3" or "int4":
                {
                    LaneLayout made = LaneLayout.Of(m.ReturnType) ?? throw Unsupported(call);
                    Expr[] lanes = args.SelectMany(a => a).ToArray();
                    if (lanes.Length == 1) lanes = Enumerable.Repeat(lanes[0], made.Lanes).ToArray();
                    if (lanes.Length != made.Lanes || lanes.Any(l => l.Type != made.Element)) throw Unsupported(call);
                    return lanes;
                }
                case "select" when args.Length == 3 && args[0].Length == args[1].Length && args[2][0].Type == SpecialType.System_Boolean && (args[2].Length == 1 || args[2].Length == args[0].Length):
                    return args[0].Select((a, i) => Select(args[2][args[2].Length == 1 ? 0 : i], args[1][i], a)).ToArray();
                case "any" or "all" when args.Length == 1 && args[0][0].Type == SpecialType.System_Boolean:
                    return One(args[0].Aggregate((a, b) => Logic(m.Name == "any" ? "||" : "&&", a, b)));
                case "csum" when args.Length == 1:
                    return One(Fold("+", args[0]));
                case "dot" when args.Length == 2 && args[0].Length == args[1].Length:
                    return One(Dot(args[0], args[1]));
                case "lengthsq" when args.Length == 1:
                    return One(Dot(args[0], args[0]));
                case "length" when args.Length == 1 && args[0].Length > 1 && floating:
                    return One(Call1("sqrt", Dot(args[0], args[0])));
                case "distancesq" or "distance" when args.Length == 2 && args[0].Length > 1 && floating:
                {
                    Expr[] d = Each("-", args[1], args[0]);
                    Expr square = Dot(d, d);
                    return One(m.Name == "distance" ? Call1("sqrt", square) : square);
                }
                case "normalize" when args.Length == 1 && floating && UnityMath.IsVector(m.Parameters[0].Type):
                    return Each("*", One(Call1("rsqrt", Dot(args[0], args[0]))), args[0]);
                case "normalizesafe" when args.Length == 2 && args[0][0].Type == SpecialType.System_Single && args[1].Length == args[0].Length && UnityMath.IsVector(m.Parameters[0].Type):
                {
                    Expr square = Dot(args[0], args[0]);
                    Expr[] scaled = Each("*", args[0], One(Call1("rsqrt", square)));
                    Expr enough = Compare(">", square, _pool.Uniform("1.175494351e-38F", SpecialType.System_Single));
                    return scaled.Select((x, i) => Select(enough, x, args[1][i])).ToArray();
                }
                case "cross" when args.Length == 2 && args[0].Length == 3 && args[1].Length == 3:
                {
                    Expr[] x = args[0], y = args[1];
                    Expr Part(int i, int j) => Arithmetic("-", Arithmetic("*", x[i], y[j]), Arithmetic("*", x[j], y[i]));
                    return new[] { Part(1, 2), Part(2, 0), Part(0, 1) };
                }
                default:
                    throw Unsupported(call);
            }
        }

        private Expr[] Create(IObjectCreationOperation creation)
        {
            if (creation.Type is not INamedTypeSymbol type || LaneLayout.Of(type) is not { } layout) throw Unsupported(creation);
            Expr[] value;
            if (creation.Arguments.Length == 0 && (creation.Constructor is null || creation.Constructor.IsImplicitlyDeclared)) value = Zero(type, creation);
            else if (IsVector(type))
            {
                // new Vector3(x, y, z), new Vector4(xyz, w), new Vector3(all): the arguments' values in order
                var lanes = new List<Expr>();
                foreach (IArgumentOperation a in creation.Arguments.OrderBy(a => a.Parameter!.Ordinal))
                {
                    if (a.ArgumentKind != ArgumentKind.Explicit || LaneLayout.Of(a.Value.Type!) is not { } part || part.Element != layout.Element) throw Unsupported(creation);
                    lanes.AddRange(Value(a.Value));
                }
                _program.StopsBurst = true;
                if (lanes.Count == 1) lanes = Enumerable.Repeat(lanes[0], layout.Lanes).ToList();
                if (lanes.Count != layout.Lanes) throw Unsupported(creation);
                value = lanes.ToArray();
            }
            else throw Unsupported(creation);

            if (creation.Initializer != null)
            {
                value = (Expr[])value.Clone();
                foreach (IOperation i in creation.Initializer.Initializers)
                {
                    if (i is not ISimpleAssignmentOperation { Target: IFieldReferenceOperation { Instance: IInstanceReferenceOperation } f } set) throw Unsupported(creation);
                    Expr[] v = Value(set.Value);
                    Array.Copy(v, 0, value, LaneLayout.OffsetOf(f.Field), v.Length);
                }
            }
            return value;
        }

        // ------------------------------------------------------------------ rules

        /// <summary>Operands that run only sometimes in the original must not assign: the vector form always runs them.</summary>
        private static void RequirePure(IOperation op)
        {
            foreach (IOperation o in op.DescendantsAndSelf())
                if (o is IAssignmentOperation or IIncrementOrDecrementOperation) throw new NotVectorizable("it assigns inside a condition");
        }

        private static void CheckOverflow(bool isChecked, ITypeSymbol type, IOperation op)
        {
            if (isChecked && !IsFloating(type.SpecialType)) throw new NotVectorizable("its integer arithmetic is checked for overflow");
        }

        private static bool IsFloating(SpecialType t) => t is SpecialType.System_Single or SpecialType.System_Double;

        private bool IsVector(ITypeSymbol t)
            => _burst && UnityMath.IsVector(t) || t.ToDisplayString() is "System.Numerics.Vector2" or "System.Numerics.Vector3" or "System.Numerics.Vector4" || IsFrentVector(t);

        private static bool IsFrentVector(ITypeSymbol t)
            => t.ToDisplayString() is "Frent.Native.Mathematics.float3" or "Frent.Native.Mathematics.float4";

        private static string? Literal(object value, SpecialType type) => value switch
        {
            bool b => b ? "true" : "false",
            float f when float.IsNaN(f) => "float.NaN",
            float f when float.IsInfinity(f) => f > 0 ? "float.PositiveInfinity" : "float.NegativeInfinity",
            float f => "(" + (f == 0 && 1 / f < 0 ? "-0" : f.ToString("R", CultureInfo.InvariantCulture)) + "f)",
            double d when double.IsNaN(d) => "double.NaN",
            double d when double.IsInfinity(d) => d > 0 ? "double.PositiveInfinity" : "double.NegativeInfinity",
            double d => "(" + (d == 0 && 1 / d < 0 ? "-0" : d.ToString("R", CultureInfo.InvariantCulture)) + "d)",
            int i when type == SpecialType.System_Int32 => "(" + i.ToString(CultureInfo.InvariantCulture) + ")",
            _ => null,
        };

        public static string Keyword(SpecialType t) => t switch
        {
            SpecialType.System_Boolean => "bool",
            SpecialType.System_SByte => "sbyte",
            SpecialType.System_Byte => "byte",
            SpecialType.System_Int16 => "short",
            SpecialType.System_UInt16 => "ushort",
            SpecialType.System_Int32 => "int",
            SpecialType.System_UInt32 => "uint",
            SpecialType.System_Int64 => "long",
            SpecialType.System_UInt64 => "ulong",
            SpecialType.System_Single => "float",
            SpecialType.System_Double => "double",
            _ => throw new NotVectorizable("it uses " + t),
        };

        private static string Name(ITypeSymbol t) => t.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);

        private static NotVectorizable Unsupported(IOperation op)
        {
            string text = op.Syntax.ToString();
            int line = text.IndexOfAny(new[] { '\r', '\n' });
            if (line >= 0) text = text.Substring(0, line);
            if (text.Length > 60) text = text.Substring(0, 60) + "...";
            return new NotVectorizable("no vector form for `" + text + "`");
        }
    }
}
