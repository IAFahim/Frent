using System.Diagnostics;
using System.Reflection;

namespace Frent.AotTests;

/// <summary>
/// A small NUnit-compatible runner that works under NativeAOT: [Test], [TestCase], [Values], [Range], [SetUp],
/// [TearDown], [OneTimeSetUp], [OneTimeTearDown]. Exit code is the number of failed tests.
/// </summary>
internal static class AotRunner
{
    private static int Main(string[] args)
    {
        try { return Run(args); }
        catch (Exception ex)
        {
            Console.WriteLine($"Runner crashed: {ex}");
            return 1000;
        }
    }

    private static int Run(string[] args)
    {
        // Options also come as --name=value arguments, for hosts (WebAssembly) that do not pass environment variables.
        string? Option(string name) =>
            args.FirstOrDefault(a => a.StartsWith($"--{name}=", StringComparison.Ordinal))?[(name.Length + 3)..]
            ?? Environment.GetEnvironmentVariable("AOT_TESTS_" + name.ToUpperInvariant());
        string? filter = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
        bool verbose = Option("verbose") == "1";
        // Crash isolation for emulators: AOT_TESTS_TRACE=1 prints each test before it runs, AOT_TESTS_AFTER=<name> resumes
        // after that test, AOT_TESTS_SKIP=<name>|<name> leaves those tests out (reported as skipped).
        bool trace = Option("trace") == "1";
        string? resumeAfter = Option("after") is { Length: > 0 } after ? after : null;
        var skipNames = new HashSet<string>((Option("skip") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries));
        Console.WriteLine($"Frent.AotTests: {RuntimeDescription()}");

        int passed = 0, failed = 0, skipped = 0;
        var failures = new List<string>();
        var total = Stopwatch.StartNew();

        Type[] types = typeof(AotRunner).Assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && !t.ContainsGenericParameters && t != typeof(AotRunner))
            .OrderBy(t => t.FullName, StringComparer.Ordinal).ToArray();

        foreach (Type fixture in types)
        {
            var tests = new List<(string Name, MethodInfo Method, object?[] Args)>();
            foreach (MethodInfo m in fixture.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public)
                         .OrderBy(m => m.Name, StringComparer.Ordinal))
            {
                if (m.ContainsGenericParameters) continue;
                var cases = m.GetCustomAttributes<TestCaseAttribute>().ToArray();
                bool isTest = m.IsDefined(typeof(TestAttribute)) || cases.Length > 0;
                if (!isTest) continue;
                if (cases.Length > 0)
                    foreach (TestCaseAttribute c in cases)
                    {
                        object?[] a = Coerce(m, c.Arguments);
                        tests.Add(($"{fixture.Name}.{m.Name}({string.Join(", ", a.Select(Show))})", m, a));
                    }
                else
                    foreach (object?[] a in Combinations(m))
                        tests.Add((a.Length == 0 ? $"{fixture.Name}.{m.Name}" : $"{fixture.Name}.{m.Name}({string.Join(", ", a.Select(Show))})", m, a));
            }

            if (filter != null) tests.RemoveAll(t => !t.Name.Contains(filter, StringComparison.OrdinalIgnoreCase));
            if (tests.Count == 0) continue;

            object? instance = null;
            if (tests.Any(t => !t.Method.IsStatic))
            {
                try { instance = Activator.CreateInstance(fixture, nonPublic: true); }
                catch (Exception ex)
                {
                    foreach (var t in tests) Fail(t.Name, ex);
                    continue;
                }
            }

            // NUnit order: base-class setups first, derived teardowns first.
            MethodInfo[] setUps = Marked<SetUpAttribute>(fixture), tearDowns = Marked<TearDownAttribute>(fixture).Reverse().ToArray();
            MethodInfo[] oneSetUps = Marked<OneTimeSetUpAttribute>(fixture), oneTearDowns = Marked<OneTimeTearDownAttribute>(fixture).Reverse().ToArray();

            Exception? fixtureError = null;
            try { foreach (var m in oneSetUps) Call(m, instance, Array.Empty<object?>()); }
            catch (Exception ex) { fixtureError = Unwrap(ex); }

            foreach (var t in tests)
            {
                if (resumeAfter != null) { if (t.Name == resumeAfter) resumeAfter = null; continue; }
                if (skipNames.Contains(t.Name)) { skipped++; Console.WriteLine($"  skip {t.Name}: skipped by AOT_TESTS_SKIP"); continue; }
                if (trace) { Console.WriteLine($"  run  {t.Name}"); Console.Out.Flush(); }
                if (fixtureError != null) { Fail(t.Name, fixtureError); continue; }
                var sw = Stopwatch.StartNew();
                Exception? error = null;
                // A fresh NUnit context per test, so Assert.Multiple results do not carry over.
                using var context = new NUnit.Framework.Internal.TestExecutionContext.IsolatedContext();
                try
                {
                    foreach (var m in setUps) Call(m, instance, Array.Empty<object?>());
                    try { Call(t.Method, instance, t.Args); }
                    finally { foreach (var m in tearDowns) Call(m, instance, Array.Empty<object?>()); }
                }
                catch (Exception ex) { error = Unwrap(ex); }

                switch (error)
                {
                    case null:
                    case SuccessException:
                        passed++;
                        if (verbose) Console.WriteLine($"  ok   {t.Name} ({sw.ElapsedMilliseconds} ms)");
                        break;
                    case IgnoreException:
                    case InconclusiveException:
                        skipped++;
                        if (verbose) Console.WriteLine($"  skip {t.Name}: {FirstLine(error.Message)}");
                        break;
                    default:
                        Fail(t.Name, error);
                        break;
                }
            }

            try { foreach (var m in oneTearDowns) Call(m, instance, Array.Empty<object?>()); }
            catch (Exception ex) { Fail($"{fixture.Name} [OneTimeTearDown]", Unwrap(ex)); }
            (instance as IDisposable)?.Dispose();
        }

        Console.WriteLine();
        foreach (string f in failures) Console.WriteLine(f);
        Console.WriteLine($"Passed {passed}, failed {failed}, skipped {skipped} in {total.Elapsed.TotalSeconds:0.0} s");
        return failed;

        void Fail(string name, Exception ex)
        {
            failed++;
            string msg = $"FAIL {name}";
            for (Exception? e = ex; e != null; e = e.InnerException)
                msg += $"\n     {e.GetType().Name}: {e.Message.Trim().Replace("\n", "\n     ")}\n{Indent(e.StackTrace)}";
            failures.Add(msg);
            Console.WriteLine($"  FAIL {name}: {FirstLine(ex.Message)}");
        }
    }

    private static string RuntimeDescription() =>
        $"{System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}, {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}, " +
        $"{(System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported ? "JIT" : "AOT (no dynamic code)")}, {IntPtr.Size * 8}-bit, {Environment.ProcessorCount} cpus";

    private static MethodInfo[] Marked<TAttr>(Type t) where TAttr : Attribute
    {
        var list = new List<MethodInfo>();
        for (Type? c = t; c != null && c != typeof(object); c = c.BaseType)
            list.InsertRange(0, c.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                .Where(m => m.IsDefined(typeof(TAttr), false)));
        return list.ToArray();
    }

    private static void Call(MethodInfo m, object? instance, object?[] args)
    {
        object? r = m.Invoke(m.IsStatic ? null : instance, args);
        if (r is Task task) task.GetAwaiter().GetResult();
    }

    private static Exception Unwrap(Exception ex)
    {
        while (ex is TargetInvocationException { InnerException: not null } tie) ex = tie.InnerException;
        return ex;
    }

    private static object?[] Coerce(MethodInfo m, object?[] raw)
    {
        ParameterInfo[] ps = m.GetParameters();
        var a = new object?[ps.Length];
        for (int i = 0; i < ps.Length; i++)
        {
            if (ps[i].IsDefined(typeof(ParamArrayAttribute)))
            {
                Type et = ps[i].ParameterType.GetElementType()!;
                int n = Math.Max(0, raw.Length - i);
                var arr = Array.CreateInstance(et, n);
                for (int j = 0; j < n; j++) arr.SetValue(Convert1(raw[i + j], et), j);
                a[i] = arr;
                break;
            }
            a[i] = i < raw.Length ? Convert1(raw[i], ps[i].ParameterType) : ps[i].DefaultValue;
        }
        return a;
    }

    private static object? Convert1(object? v, Type to)
    {
        if (v == null || to.IsInstanceOfType(v)) return v;
        Type target = Nullable.GetUnderlyingType(to) ?? to;
        if (target.IsEnum) return Enum.ToObject(target, v);
        if (v is not IConvertible) throw new InvalidCastException($"Cannot pass a {v.GetType()} ({v}) as {to}");
        return Convert.ChangeType(v, target, System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Cartesian product of [Values]/[Range] parameters (NUnit's default combinatorial strategy).</summary>
    private static IEnumerable<object?[]> Combinations(MethodInfo m)
    {
        ParameterInfo[] ps = m.GetParameters();
        var sets = new List<object?[]>();
        foreach (ParameterInfo p in ps) sets.Add(ValuesFor(m, p));
        IEnumerable<object?[]> acc = new[] { Array.Empty<object?>() };
        foreach (object?[] set in sets)
            acc = acc.SelectMany(prefix => set.Select(v => prefix.Append(v).ToArray()));
        return acc;
    }

    private static object?[] ValuesFor(MethodInfo m, ParameterInfo p)
    {
        Type t = p.ParameterType;
        foreach (CustomAttributeData cad in p.GetCustomAttributesData())
        {
            string name = cad.AttributeType.Name;
            var ca = cad.ConstructorArguments;
            if (name == nameof(ValuesAttribute))
            {
                if (ca.Count == 0)
                {
                    if (t == typeof(bool)) return new object?[] { false, true };
                    if (t.IsEnum) return Enum.GetValuesAsUnderlyingType(t).Cast<object>().Select(v => Enum.ToObject(t, v)).ToArray();
                    throw new NotSupportedException($"{m.Name}: [Values] without arguments on {t}");
                }
                var items = new List<object?>();
                foreach (var arg in ca)
                {
                    if (arg.Value is IReadOnlyCollection<CustomAttributeTypedArgument> nested)
                        items.AddRange(nested.Select(x => Convert1(x.Value, t)));
                    else if (arg.Value is object?[] array) // Mono hands params arrays back as object[]
                        items.AddRange(array.Select(x => Convert1(x is CustomAttributeTypedArgument c ? c.Value : x, t)));
                    else
                        items.Add(Convert1(arg.Value, t));
                }
                return items.ToArray();
            }
            if (name == nameof(RangeAttribute))
            {
                long from = Convert.ToInt64(ca[0].Value), to = Convert.ToInt64(ca[1].Value);
                long step = ca.Count > 2 ? Convert.ToInt64(ca[2].Value) : (from <= to ? 1 : -1);
                var items = new List<object?>();
                for (long v = from; step > 0 ? v <= to : v >= to; v += step) items.Add(Convert1(v, t));
                return items.ToArray();
            }
        }
        throw new NotSupportedException($"{m.DeclaringType?.Name}.{m.Name}: parameter {p.Name} has no [Values]/[Range]");
    }

    private static string Show(object? v) => v switch
    {
        null => "null",
        string s => $"\"{s}\"",
        Array a => $"[{string.Join(", ", a.Cast<object?>().Select(Show))}]",
        _ => Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) ?? "?",
    };

    private static string FirstLine(string s) => s.Trim().Split('\n')[0];
    private static string Indent(string? s) => s == null ? "" : string.Join("\n", s.Split('\n').Take(12).Select(l => "       " + l.Trim()));
}
