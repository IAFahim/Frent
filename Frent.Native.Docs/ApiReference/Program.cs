using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

// Writes a Markdown reference of every public type in Frent.Native, with the summaries from its XML doc comments.
// Usage: dotnet run -c Release --project Frent.Native.Docs/ApiReference -- <output.md>

string output = args.Length > 0 ? args[0] : "api-reference.md";
Assembly asm = typeof(Frent.Native.NativeWorld).Assembly;
string xmlPath = Path.ChangeExtension(asm.Location, ".xml");
var docs = new Dictionary<string, XElement>();
if (File.Exists(xmlPath))
    foreach (XElement m in XDocument.Load(xmlPath).Descendants("member"))
        docs[(string)m.Attribute("name")!] = m;

Type[] types = asm.GetExportedTypes()
    .Where(t => !t.IsNested && !t.IsDefined(typeof(CompilerGeneratedAttribute)))
    .OrderBy(t => t.Namespace).ThenBy(t => Names.TypeDisplay(t, true))
    .ToArray();

var sb = new StringBuilder();
sb.AppendLine("# Frent.Native API reference");
sb.AppendLine();
sb.AppendLine("Generated from the public surface of `Frent.Native.dll` and its XML doc comments by");
sb.AppendLine("`Frent.Native.Docs/ApiReference`. Do not edit by hand; run");
sb.AppendLine();
sb.AppendLine("```sh");
sb.AppendLine("dotnet run -c Release --project Frent.Native.Docs/ApiReference -- docs/native/api-reference.md");
sb.AppendLine("```");
sb.AppendLine();
sb.AppendLine("Members whose doc comment says nothing are listed with their signature only. The guides in this folder explain");
sb.AppendLine("how the pieces fit together; this page is for looking up a signature.");
sb.AppendLine();

foreach (var ns in types.GroupBy(t => t.Namespace ?? ""))
{
    sb.AppendLine($"- [{ns.Key}](#{Names.Anchor("namespace " + ns.Key)})");
    foreach (Type t in ns)
        foreach (Type listed in new[] { t }.Concat(t.GetNestedTypes(BindingFlags.Public).Where(n => !Hidden(n)).OrderBy(n => n.Name)))
            sb.AppendLine($"  - [{Names.Escape(Names.TypeDisplay(listed, true))}](#{Names.Anchor(Names.Kind(listed) + " " + Names.TypeDisplay(listed, true))})");
}
sb.AppendLine();

foreach (var ns in types.GroupBy(t => t.Namespace ?? ""))
{
    sb.AppendLine($"## Namespace {ns.Key}");
    sb.AppendLine();
    foreach (Type t in ns)
        WriteType(sb, t);
}

Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
File.WriteAllText(output, sb.ToString().Replace("\r\n", "\n"));
Console.WriteLine($"wrote {types.Length} types to {output}");
return 0;

void WriteType(StringBuilder sb, Type t)
{
    sb.AppendLine($"### {Names.Kind(t)} {Names.Escape(Names.TypeDisplay(t, true))}");
    sb.AppendLine();
    sb.AppendLine("```csharp");
    sb.AppendLine(Names.TypeDeclaration(t));
    sb.AppendLine("```");
    sb.AppendLine();
    string? summary = Summary("T:" + DocIds.Type(t));
    if (summary != null) { sb.AppendLine(summary); sb.AppendLine(); }

    if (t.IsEnum)
    {
        foreach (FieldInfo f in t.GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            string? s = Summary("F:" + DocIds.Type(t) + "." + f.Name);
            object? raw = f.GetRawConstantValue();
            sb.AppendLine($"- `{f.Name} = {raw}`" + (s != null ? $": {s}" : ""));
        }
        sb.AppendLine();
        return;
    }
    if (typeof(Delegate).IsAssignableFrom(t)) return;

    const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
    var rows = new List<(int order, string sig, string? doc)>();

    foreach (ConstructorInfo c in t.GetConstructors(flags))
        rows.Add((0, Names.Constructor(t, c), Summary("M:" + DocIds.Method(c))));
    foreach (FieldInfo f in t.GetFields(flags).Where(f => !f.IsSpecialName))
        rows.Add((1, Names.Field(f), Summary("F:" + DocIds.Type(t) + "." + f.Name)));
    foreach (PropertyInfo p in t.GetProperties(flags))
    {
        if (!(p.GetMethod?.IsPublic ?? false) && !(p.SetMethod?.IsPublic ?? false)) continue;
        rows.Add((2, Names.Property(p), Summary("P:" + DocIds.Property(p))));
    }
    foreach (EventInfo e in t.GetEvents(flags))
        rows.Add((3, $"event {Names.TypeDisplay(e.EventHandlerType!, false)} {e.Name}", Summary("E:" + DocIds.Type(t) + "." + e.Name)));
    foreach (MethodInfo m in t.GetMethods(flags))
    {
        if (m.IsSpecialName && !m.Name.StartsWith("op_")) continue;
        if (m.IsDefined(typeof(CompilerGeneratedAttribute))) continue;
        if (m.Name is "Equals" or "GetHashCode" or "ToString" or "Deconstruct" or "<Clone>$" or "PrintMembers")
        {
            if (Summary("M:" + DocIds.Method(m)) == null) continue;
        }
        rows.Add((m.Name.StartsWith("op_") ? 5 : 4, Names.Method(m), Summary("M:" + DocIds.Method(m))));
    }
    if (rows.Count == 0) return;

    sb.AppendLine("| Member | Description |");
    sb.AppendLine("|---|---|");
    foreach (var row in rows.OrderBy(r => r.order).ThenBy(r => r.sig, StringComparer.Ordinal))
        sb.AppendLine($"| `{row.sig.Replace("|", "\\|")}` | {(row.doc ?? "").Replace("|", "\\|")} |");
    sb.AppendLine();

    foreach (Type nested in t.GetNestedTypes(BindingFlags.Public).Where(n => !Hidden(n)).OrderBy(n => n.Name))
        WriteType(sb, nested);
}

// Compiler-made types, such as the buffers behind `fixed` fields, are not part of the API.
static bool Hidden(Type t) => t.IsDefined(typeof(CompilerGeneratedAttribute)) || t.Name.Contains('<');

string? Summary(string id)
{
    if (!docs.TryGetValue(id, out XElement? member)) return null;
    XElement? summary = member.Element("summary");
    if (summary == null) return null;
    string text = Render(summary);
    text = Regex.Replace(text, @"\s+", " ").Trim();
    return text.Length == 0 ? null : text;
}

static string Render(XElement e)
{
    var sb = new StringBuilder();
    foreach (XNode node in e.Nodes())
    {
        switch (node)
        {
            case XText text: sb.Append(text.Value); break;
            case XElement el when el.Name == "see" || el.Name == "seealso":
                string? cref = (string?)el.Attribute("cref") ?? (string?)el.Attribute("langword") ?? (string?)el.Attribute("href");
                if (cref != null)
                {
                    string name = cref.Length > 2 && cref[1] == ':' ? cref[2..] : cref;
                    name = Regex.Replace(name, @"\(.*\)$", "");
                    name = Regex.Replace(name, @"`+\d+", "");
                    name = name.Replace("Frent.Native.Transforms.", "").Replace("Frent.Native.Mathematics.", "").Replace("Frent.Native.", "");
                    sb.Append('`').Append(name).Append('`');
                }
                else sb.Append(el.Value);
                break;
            case XElement el when el.Name == "paramref" || el.Name == "typeparamref":
                sb.Append('`').Append((string?)el.Attribute("name")).Append('`');
                break;
            case XElement el when el.Name == "c":
                sb.Append('`').Append(el.Value).Append('`');
                break;
            case XElement el when el.Name == "para":
                sb.Append(' ').Append(Render(el)).Append(' ');
                break;
            case XElement el:
                sb.Append(Render(el));
                break;
        }
    }
    return sb.ToString();
}

static class Names
{
    static readonly Dictionary<Type, string> Keywords = new()
    {
        [typeof(void)] = "void", [typeof(bool)] = "bool", [typeof(byte)] = "byte", [typeof(sbyte)] = "sbyte",
        [typeof(short)] = "short", [typeof(ushort)] = "ushort", [typeof(int)] = "int", [typeof(uint)] = "uint",
        [typeof(long)] = "long", [typeof(ulong)] = "ulong", [typeof(float)] = "float", [typeof(double)] = "double",
        [typeof(char)] = "char", [typeof(string)] = "string", [typeof(object)] = "object", [typeof(nint)] = "nint",
        [typeof(nuint)] = "nuint", [typeof(decimal)] = "decimal",
    };

    public static string Escape(string s) => s.Replace("<", "&lt;").Replace(">", "&gt;");

    public static string Anchor(string heading)
    {
        string s = heading.ToLowerInvariant();
        s = Regex.Replace(s, @"[^a-z0-9 \-_]", "");
        return s.Replace(' ', '-');
    }

    public static string Kind(Type t)
    {
        if (t.IsEnum) return "enum";
        if (t.IsInterface) return "interface";
        if (typeof(Delegate).IsAssignableFrom(t)) return "delegate";
        if (t.IsValueType) return "struct";
        if (t.IsAbstract && t.IsSealed) return "static class";
        return "class";
    }

    public static string TypeDisplay(Type t, bool withDeclaring)
    {
        if (t.IsByRef) return TypeDisplay(t.GetElementType()!, withDeclaring);
        if (t.IsPointer) return TypeDisplay(t.GetElementType()!, withDeclaring) + "*";
        if (t.IsArray) return TypeDisplay(t.GetElementType()!, withDeclaring) + "[" + new string(',', t.GetArrayRank() - 1) + "]";
        if (Keywords.TryGetValue(t, out string? kw)) return kw;
        if (t.IsGenericParameter) return t.Name;
        if (t.IsFunctionPointer) return FunctionPointer(t);
        Type? underlying = Nullable.GetUnderlyingType(t);
        if (underlying != null) return TypeDisplay(underlying, withDeclaring) + "?";

        string prefix = "";
        Type[] args = t.GetGenericArguments();
        int consumed = 0;
        if (t.IsNested && withDeclaring)
        {
            Type decl = t.DeclaringType!;
            int declCount = decl.GetGenericArguments().Length;
            Type declUse = decl.IsGenericTypeDefinition && args.Length >= declCount && declCount > 0 && !t.IsGenericTypeDefinition
                ? decl.MakeGenericType(args.Take(declCount).ToArray())
                : decl;
            prefix = TypeDisplay(declUse, true) + ".";
            consumed = declCount;
        }
        else if (t.IsNested)
        {
            consumed = t.DeclaringType!.GetGenericArguments().Length;
        }
        string name = t.Name;
        int tick = name.IndexOf('`');
        if (tick >= 0) name = name[..tick];
        Type[] own = args.Skip(consumed).ToArray();
        if (own.Length > 0) name += "<" + string.Join(", ", own.Select(a => TypeDisplay(a, false))) + ">";
        return prefix + name;
    }

    static string FunctionPointer(Type t)
    {
        try
        {
            var parts = t.GetFunctionPointerParameterTypes().Select(p => TypeDisplay(p, false)).ToList();
            parts.Add(TypeDisplay(t.GetFunctionPointerReturnType(), false));
            string conv = t.IsUnmanagedFunctionPointer ? " unmanaged" : "";
            Type[] callConvs = t.IsUnmanagedFunctionPointer ? t.GetFunctionPointerCallingConventions() : Array.Empty<Type>();
            if (callConvs.Length > 0)
                conv += "[" + string.Join(", ", callConvs.Select(c => c.Name.Replace("CallConv", ""))) + "]";
            return $"delegate*{conv}<{string.Join(", ", parts)}>";
        }
        catch { return "delegate*<...>"; }
    }

    public static string TypeDeclaration(Type t)
    {
        var mods = new List<string> { t.IsPublic || t.IsNestedPublic ? "public" : "" };
        string kind = Kind(t);
        if (kind == "static class") { mods.Add("static"); kind = "class"; }
        else if (kind == "class" && t.IsAbstract) mods.Add("abstract");
        else if (kind == "class" && t.IsSealed) mods.Add("sealed");
        if (t.IsValueType && !t.IsEnum)
        {
            if (t.IsDefined(typeof(IsReadOnlyAttribute))) mods.Add("readonly");
            if (t.IsByRefLike) mods.Add("ref");
            if (IsUnsafe(t)) mods.Insert(1, "unsafe");
        }
        string head = string.Join(" ", mods.Where(m => m.Length > 0)) + " " + kind + " " + TypeDisplay(t, false);
        if (typeof(Delegate).IsAssignableFrom(t))
        {
            MethodInfo invoke = t.GetMethod("Invoke")!;
            return $"public delegate {TypeDisplay(invoke.ReturnType, false)} {TypeDisplay(t, false)}({Parameters(invoke.GetParameters())});";
        }
        var bases = new List<string>();
        if (t.IsEnum)
        {
            Type u = Enum.GetUnderlyingType(t);
            if (u != typeof(int)) bases.Add(TypeDisplay(u, false));
        }
        else
        {
            if (t.BaseType != null && t.BaseType != typeof(object) && t.BaseType != typeof(ValueType) && t.BaseType != typeof(Enum))
                bases.Add(TypeDisplay(t.BaseType, false));
            IEnumerable<Type> ifaces = t.GetInterfaces();
            if (t.BaseType != null) ifaces = ifaces.Except(t.BaseType.GetInterfaces());
            foreach (Type i in ifaces.Where(i => i.IsPublic || i.IsNestedPublic))
                if (!t.GetInterfaces().Any(o => o != i && o.GetInterfaces().Contains(i)))
                    bases.Add(TypeDisplay(i, false));
        }
        string decl = head + (bases.Count > 0 ? " : " + string.Join(", ", bases) : "");
        foreach (Type ga in t.GetGenericArguments().Where(a => a.IsGenericParameter && a.DeclaringType == t))
        {
            string c = Constraints(ga);
            if (c.Length > 0) decl += $" where {ga.Name} : {c}";
        }
        return decl;
    }

    static bool IsUnsafe(Type t) =>
        t.GetFields(BindingFlags.Public | BindingFlags.Instance).Any(f => f.FieldType.IsPointer || f.FieldType.IsFunctionPointer);

    static string Constraints(Type ga)
    {
        var list = new List<string>();
        GenericParameterAttributes a = ga.GenericParameterAttributes;
        bool unmanaged = ga.GetCustomAttributesData().Any(d => d.AttributeType.Name == "IsUnmanagedAttribute");
        if (unmanaged) list.Add("unmanaged");
        else if ((a & GenericParameterAttributes.NotNullableValueTypeConstraint) != 0) list.Add("struct");
        else if ((a & GenericParameterAttributes.ReferenceTypeConstraint) != 0) list.Add("class");
        foreach (Type c in ga.GetGenericParameterConstraints())
            if (c != typeof(ValueType)) list.Add(TypeDisplay(c, false));
        if ((a & GenericParameterAttributes.DefaultConstructorConstraint) != 0 && !unmanaged
            && (a & GenericParameterAttributes.NotNullableValueTypeConstraint) == 0)
            list.Add("new()");
        return string.Join(", ", list);
    }

    static string GenericWhere(MethodInfo m)
    {
        if (!m.IsGenericMethodDefinition) return "";
        var sb = new StringBuilder();
        foreach (Type ga in m.GetGenericArguments())
        {
            string c = Constraints(ga);
            if (c.Length > 0) sb.Append($" where {ga.Name} : {c}");
        }
        return sb.ToString();
    }

    public static string Parameters(ParameterInfo[] ps, bool extension = false)
    {
        var parts = new List<string>();
        for (int i = 0; i < ps.Length; i++)
        {
            ParameterInfo p = ps[i];
            string mod = "";
            if (p.ParameterType.IsByRef)
            {
                if (p.IsOut) mod = "out ";
                else if (p.IsIn || p.IsDefined(typeof(IsReadOnlyAttribute)) || p.GetCustomAttributesData().Any(d => d.AttributeType.Name == "RequiresLocationAttribute"))
                    mod = p.GetCustomAttributesData().Any(d => d.AttributeType.Name == "RequiresLocationAttribute") ? "ref readonly " : "in ";
                else mod = "ref ";
            }
            if (p.IsDefined(typeof(ParamArrayAttribute))) mod = "params " + mod;
            if (i == 0 && extension) mod = "this " + mod;
            string s = mod + TypeDisplay(p.ParameterType, true) + " " + p.Name;
            if (p.HasDefaultValue) s += " = " + Literal(p.DefaultValue, p.ParameterType);
            parts.Add(s);
        }
        return string.Join(", ", parts);
    }

    static string Literal(object? v, Type t)
    {
        if (v == null) return t.IsValueType && !t.IsByRef ? "default" : "null";
        return v switch
        {
            bool b => b ? "true" : "false",
            string s => "\"" + s + "\"",
            float f => f.ToString(System.Globalization.CultureInfo.InvariantCulture) + "f",
            _ when v.GetType().IsEnum => v.GetType().Name + "." + v,
            _ => Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) ?? "",
        };
    }

    static string Prefix(MethodBase m)
    {
        var mods = new List<string>();
        if (m.IsStatic) mods.Add("static");
        if (m is MethodInfo mi && mi.ReturnParameter.ParameterType.IsByRef)
        {
            bool ro = mi.ReturnParameter.IsDefined(typeof(IsReadOnlyAttribute));
            mods.Add(ro ? "ref readonly" : "ref");
        }
        return mods.Count > 0 ? string.Join(" ", mods) + " " : "";
    }

    public static string Constructor(Type t, ConstructorInfo c)
    {
        string name = t.Name;
        int tick = name.IndexOf('`');
        if (tick >= 0) name = name[..tick];
        return $"{name}({Parameters(c.GetParameters())})";
    }

    public static string Field(FieldInfo f)
    {
        string mods = f.IsLiteral ? "const " : (f.IsStatic ? "static " : "") + (f.IsInitOnly ? "readonly " : "");
        string s = $"{mods}{TypeDisplay(f.FieldType, true)} {f.Name}";
        if (f.IsLiteral) s += " = " + Literal(f.GetRawConstantValue(), f.FieldType);
        return s;
    }

    public static string Property(PropertyInfo p)
    {
        MethodInfo? any = p.GetMethod ?? p.SetMethod;
        string stat = any != null && any.IsStatic ? "static " : "";
        string refMod = "";
        if (p.PropertyType.IsByRef)
            refMod = p.GetMethod?.ReturnParameter.IsDefined(typeof(IsReadOnlyAttribute)) == true ? "ref readonly " : "ref ";
        ParameterInfo[] idx = p.GetIndexParameters();
        string name = idx.Length > 0 ? $"this[{Parameters(idx)}]" : p.Name;
        string acc = "{ ";
        if (p.GetMethod?.IsPublic == true) acc += "get; ";
        if (p.SetMethod?.IsPublic == true)
            acc += p.SetMethod.ReturnParameter.GetRequiredCustomModifiers().Any(m => m.Name == "IsExternalInit") ? "init; " : "set; ";
        acc += "}";
        return $"{stat}{refMod}{TypeDisplay(p.PropertyType, true)} {name} {acc}";
    }

    public static string Method(MethodInfo m)
    {
        bool ext = m.IsDefined(typeof(ExtensionAttribute));
        string name = m.Name;
        if (name.StartsWith("op_"))
        {
            string op = name switch
            {
                "op_Equality" => "operator ==", "op_Inequality" => "operator !=", "op_Addition" => "operator +",
                "op_Subtraction" => "operator -", "op_Multiply" => "operator *", "op_Division" => "operator /",
                "op_UnaryNegation" => "operator -", "op_BitwiseOr" => "operator |", "op_BitwiseAnd" => "operator &",
                "op_LessThan" => "operator <", "op_GreaterThan" => "operator >", "op_Implicit" => "implicit operator",
                "op_Explicit" => "explicit operator", "op_UnaryPlus" => "operator +", "op_Modulus" => "operator %",
                "op_LessThanOrEqual" => "operator <=", "op_GreaterThanOrEqual" => "operator >=",
                "op_True" => "operator true", "op_False" => "operator false", "op_LogicalNot" => "operator !",
                "op_ExclusiveOr" => "operator ^", "op_OnesComplement" => "operator ~",
                _ => name,
            };
            if (op.EndsWith("plicit operator"))
                return $"static {op} {TypeDisplay(m.ReturnType, true)}({Parameters(m.GetParameters())})";
            return $"static {TypeDisplay(m.ReturnType, true)} {op}({Parameters(m.GetParameters())})";
        }
        if (m.IsGenericMethodDefinition)
            name += "<" + string.Join(", ", m.GetGenericArguments().Select(a => a.Name)) + ">";
        string ret = TypeDisplay(m.ReturnType, true);
        return $"{Prefix(m)}{ret} {name}({Parameters(m.GetParameters(), ext)}){GenericWhere(m)}";
    }
}

static class DocIds
{
    public static string Type(Type t)
    {
        if (t.IsGenericType && !t.IsGenericTypeDefinition) t = t.GetGenericTypeDefinition();
        string name = t.FullName ?? (t.Namespace + "." + t.Name);
        return name.Replace('+', '.');
    }

    public static string Property(PropertyInfo p)
    {
        string s = Type(p.DeclaringType!) + "." + p.Name;
        ParameterInfo[] idx = p.GetIndexParameters();
        if (idx.Length > 0) s += "(" + string.Join(",", idx.Select(i => Param(i.ParameterType, p.DeclaringType!, null))) + ")";
        return s;
    }

    public static string Method(MethodBase m)
    {
        string name = m is ConstructorInfo ? (m.IsStatic ? "#cctor" : "#ctor") : m.Name;
        string s = Type(m.DeclaringType!) + "." + name;
        if (m.IsGenericMethodDefinition) s += "``" + m.GetGenericArguments().Length;
        ParameterInfo[] ps = m.GetParameters();
        if (ps.Length > 0)
            s += "(" + string.Join(",", ps.Select(p => Param(p.ParameterType, m.DeclaringType!, m))) + ")";
        if (m.Name is "op_Implicit" or "op_Explicit" && m is MethodInfo mi)
            s += "~" + Param(mi.ReturnType, m.DeclaringType!, m);
        return s;
    }

    static string Param(Type t, Type declaring, MethodBase? method)
    {
        if (t.IsByRef) return Param(t.GetElementType()!, declaring, method) + "@";
        if (t.IsPointer) return Param(t.GetElementType()!, declaring, method) + "*";
        if (t.IsArray) return Param(t.GetElementType()!, declaring, method) + "[]";
        if (t.IsGenericParameter)
            return t.DeclaringMethod != null ? "``" + t.GenericParameterPosition : "`" + t.GenericParameterPosition;
        if (t.IsFunctionPointer) return "function pointer";
        if (t.IsGenericType)
        {
            Type def = t.GetGenericTypeDefinition();
            string full = (def.FullName ?? def.Name).Replace('+', '.');
            full = System.Text.RegularExpressions.Regex.Replace(full, @"`\d+", "");
            return full + "{" + string.Join(",", t.GetGenericArguments().Select(a => Param(a, declaring, method))) + "}";
        }
        return (t.FullName ?? t.Name).Replace('+', '.');
    }
}
