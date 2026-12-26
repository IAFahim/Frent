using System.Reflection;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Frent.Native.Generator.Tests;

/// <summary>
/// The kernels that <see cref="ForEachKernelGenerator"/> writes for IForEach jobs: which jobs get one, and that a kernel
/// gives the same numbers as Execute row by row.
/// </summary>
public class ForEachKernelTests
{
    private const string Types = @"
using System;
using System.Numerics;
using Frent.Native;
using Frent.Native.Mathematics;
public struct P { public float X, Y, Z; }
public struct V { public float X, Y, Z; }
public struct Age { public float Value; }
public struct Hp { public int Value; }
public struct D3 { public double X, Y, Z; }
public struct W { public Vector3 Value; }
public struct F3 { public float3 Value; }
public struct Mixed { public float X; public int N; }
";

    private static string Job(string body, string fields = "public float Dt;", string loop = "IForEach<P, V>", string args = "ref P p, ref V v")
        => Types + "public struct Job : " + loop + " { " + fields + " public void Execute(" + args + ") { " + body + " } }";

    private static string Kernels(string source) => Harness.Generate(source, LanguageVersion.Latest).GeneratedText;

    [TestCase("p.X += v.X; p.Y += v.Y; p.Z += v.Z;")]
    [TestCase("p.X += v.X * Dt; p.Y += v.Y * Dt; p.Z += v.Z * Dt;")]
    [TestCase("v.Y -= 9.81f * Dt;")]
    [TestCase("float dt = Dt * 0.5f; var next = p.X + v.X * dt; p.X = next;")]
    [TestCase("ref float y = ref p.Y; y = MathF.Max(y, 0f);")]
    [TestCase("if (p.Y < 0f) { p.Y = 0f; v.Y = -v.Y; } else v.Y *= 0.99f;")]
    [TestCase("if (p.X == 0f && !(v.X > 1f)) return; p.X = v.X > 0f ? p.X + v.X : p.X;")]
    [TestCase("p = v.X > 0 ? p : p; p.X = Math.Clamp(p.X, -Dt, Dt);", TestName = "Whole component and clamp")]
    [TestCase("p = default; v = new V { X = 1f };")]
    [TestCase("p.X = MathF.Sqrt(MathF.Abs(p.X)); p.Y++; p.Z = MathF.Floor(p.Z);")]
    public void LaneWiseJobs_GetAVectorKernel(string body)
    {
        string text = Kernels(Job(body));
        Assert.That(text, Does.Contain("// Job: a vector of rows at a time"), text);
    }

    [TestCase("p.X += v.Y;", "one value of a row depends on another")]
    [TestCase("float len = MathF.Sqrt(p.X * p.X + p.Y * p.Y); p.X /= len;", "one value of a row depends on another")]
    [TestCase("p.X = MathF.Sin(p.X);", "no vector form for `MathF.Sin(p.X)`")]
    [TestCase("for (int i = 0; i < 3; i++) p.X += v.X;", "no vector form for `for (int i = 0")]
    [TestCase("p.X += Environment.TickCount;", "no vector form")]
    [TestCase("p.X += (float)(v.X * 0.5);", "no vector form for")]
    [TestCase("p.X += Math.Clamp(v.X, p.X, 1f);", "no vector form")]
    [TestCase("float y = 0; if ((y = p.X) > 1f && (y = 2f) > 1f) p.X = y;", "it assigns inside a condition")]
    [TestCase("var q = p; p.X = q.Y;", "one value of a row depends on another")]
    [TestCase("throw new InvalidOperationException();", "no vector form")]
    public void OtherJobs_KeepTheRowLoop(string body, string reason)
    {
        string text = Kernels(Job(body));
        Assert.That(text, Does.Contain("// Job: row by row, ").And.Contain(reason), text);
        Assert.That(text, Does.Not.Contain("Kernel0"));
    }

    [Test]
    public void ComponentsWithOtherShapes()
    {
        Assert.That(Kernels(Job("p.X += a.Value;", "", "IForEach<P, Age>", "ref P p, ref Age a")), Does.Contain("components with different numbers of values"));
        Assert.That(Kernels(Job("p.X += 1f; a.Value += Dt;", loop: "IForEach<P, Age>", args: "ref P p, ref Age a")), Does.Contain("a vector of rows"), "each on its own is fine");
        Assert.That(Kernels(Job("m.X += 1f;", "", "IForEach<Mixed>", "ref Mixed m")), Does.Contain("Mixed is not all floats, all doubles or all ints"));
        Assert.That(Kernels(Job("p.X += 1f;", "", "IForEach<P, Mixed>", "ref P p, ref Mixed m")), Does.Contain("a vector of rows"), "an unused component may be anything");
        Assert.That(Kernels(Job("p.X += 1f; d.X += 1;", "", "IForEach<P, D3>", "ref P p, ref D3 d")), Does.Contain("it mixes 4-byte and 8-byte values"));
        Assert.That(Kernels(Job("h.Value += 1;", "", "IForEach<Hp>", "ref Hp h")), Does.Contain("a vector of rows"));
        Assert.That(Kernels(Job("h.Value /= 2;", "", "IForEach<Hp>", "ref Hp h")), Does.Contain("it divides integers"));
        Assert.That(Kernels(Job("checked { h.Value += 1; }", "", "IForEach<Hp>", "ref Hp h")), Does.Contain("checked for overflow"));
        Assert.That(Kernels(Job("w.Value += w.Value * Dt;", loop: "IForEach<W>", args: "ref W w")), Does.Contain("a vector of rows"));
        Assert.That(Kernels(Job("f.Value = -f.Value / Dt + new float3(1, 2, 3);", loop: "IForEach<F3>", args: "ref F3 f")), Does.Contain("a vector of rows"));
    }

    [Test]
    public void Accumulator_KeepsItsFieldsInRegisters_OnlyWhenItCannotThrow()
    {
        Assert.That(Kernels(Job("Sum += p.X; Count++;", "public float Sum; public int Count;")), Does.Contain("its own fields stay in registers").And.Contain("var local = job;"));
        Assert.That(Kernels(Job("Sum += p.X; if (p.X < 0) throw new Exception();", "public float Sum;")), Does.Not.Contain("Kernel0"));
        Assert.That(Kernels(Job("Sum += 10 / Count;", "public int Sum, Count;")), Does.Not.Contain("Kernel0"));
        Assert.That(Kernels(Job("A += p.X;", "public float A, B, C, D, E;")), Does.Not.Contain("Kernel0"), "more fields than the compiler keeps in registers");
    }

    [Test]
    public void NothingIsGenerated_WithoutOptimizationOrUnsafeCode()
    {
        string source = Job("p.X += v.X;");
        foreach (CSharpCompilationOptions options in new[]
        {
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true, optimizationLevel: OptimizationLevel.Debug),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: false, optimizationLevel: OptimizationLevel.Release),
        })
        {
            CSharpCompilation input = Harness.Compilation(source, LanguageVersion.Latest).WithOptions(options);
            GeneratorDriver driver = CSharpGeneratorDriver.Create(new[] { new ForEachKernelGenerator().AsSourceGenerator() }, parseOptions: Harness.Parse(LanguageVersion.Latest));
            Assert.That(driver.RunGenerators(input).GetRunResult().GeneratedTrees, Is.Empty);
        }
    }

    [Test]
    public void NestedPrivateAndPartialJobs()
    {
        string text = Kernels(Types + @"
public class Game
{
    public partial struct Shown : IForEach<P> { private float _k; public Shown(float k) { _k = k; } }
    public partial struct Shown { public void Execute(ref P p) => p.X += _k; }
    private struct Hidden : IForEach<P> { public void Execute(ref P p) => p.X += 1; }
    internal struct Explicit : IForEach<P>, IForEach<P, V>
    {
        void IForEach<P>.Execute(ref P p) => p.X += 1;
        void IForEach<P, V>.Execute(ref P p, ref V v) => p.X += v.X;
    }
}
public class Generic<T> { public struct Inner : IForEach<P> { public void Execute(ref P p) => p.X += 1; } }");
        Assert.That(text, Does.Contain("// Game.Shown: a vector of rows").And.Contain("UnsafeAccessor"));
        Assert.That(text, Does.Contain("// Game.Hidden: row by row, the job or a component is private"));
        Assert.That(text.Split("// Game.Explicit: a vector of rows").Length, Is.EqualTo(3), "one kernel per interface");
        Assert.That(text, Does.Contain("Inner: row by row, it is nested in a generic type"));
    }

    // ------------------------------------------------------------------ the numbers

    /// <summary>Runs the kernel (through NativeQuery.ForEach) and Execute row by row over the same values, and compares the bits.</summary>
    internal const string Runner = @"
public static unsafe class Check
{
    static readonly uint[] Special = { 0, 0x80000000, 0x7FC00000, 0xFFC00001, 0x7F800000, 0xFF800000, 1, 0x3F800000, 0xBF800000, 0x7F7FFFFF, 0x80000001, 0x7FFFFFFF };

    static void Fill<T>(T[] rows, Random r) where T : unmanaged
    {
        fixed (T* p = rows)
        {
            uint* w = (uint*)p;
            int n = rows.Length * sizeof(T) / 4;
            bool wide = typeof(T).Name.StartsWith(""D"");
            for (int i = 0; i < n; i++)
            {
                if (wide && i % 2 == 0) { double d = r.Next(8) == 0 ? BitConverter.Int64BitsToDouble((long)Special[r.Next(Special.Length)] << 32) : r.NextDouble() * 200 - 100; *(double*)(w + i) = d; i++; }
                else w[i] = r.Next(8) == 0 ? Special[r.Next(Special.Length)] : typeof(T).Name.StartsWith(""I"") ? (uint)r.Next(-100, 100) : BitConverter.SingleToUInt32Bits((float)(r.NextDouble() * 200 - 100));
            }
        }
    }

    static void Same<T>(T[] expected, T[] actual, string job) where T : unmanaged
    {
        fixed (T* e = expected) fixed (T* a = actual)
        {
            int size = typeof(T).Name.StartsWith(""D"") ? 8 : 4;
            for (int i = 0; i < expected.Length * sizeof(T) / size; i++)
            {
                bool same = size == 8 ? ((long*)e)[i] == ((long*)a)[i] || (double.IsNaN(((double*)e)[i]) && double.IsNaN(((double*)a)[i]))
                    : ((int*)e)[i] == ((int*)a)[i] || (!typeof(T).Name.StartsWith(""I"") && float.IsNaN(((float*)e)[i]) && float.IsNaN(((float*)a)[i]));
                if (!same) throw new Exception(job + "": value "" + i + "" of "" + typeof(T).Name + "" is "" + (size == 8 ? ((double*)a)[i].ToString(""R"") : ((float*)a)[i].ToString(""R"")) + "" and should be "" + (size == 8 ? ((double*)e)[i].ToString(""R"") : ((float*)e)[i].ToString(""R"")));
            }
        }
    }

    public static void Run<TJob, T1, T2>(TJob job, int rows, int seed) where TJob : struct, IForEach<T1, T2> where T1 : unmanaged where T2 : unmanaged
    {
        var r = new Random(seed);
        var a = new T1[rows]; var b = new T2[rows];
        Fill(a, r); Fill(b, r);
        using var world = NativeWorld.Create();
        for (int i = 0; i < rows; i++) world.CreateEntity(a[i], b[i]);
        NativeQuery q = world.Query().With<T1>().With<T2>().Build();
        TJob expected = job;
        string thrown = null, thrownByKernel = null; // Math.Clamp with min > max
        try { for (int i = 0; i < rows; i++) expected.Execute(ref a[i], ref b[i]); } catch (ArgumentException e) { thrown = e.Message; }
        try { q.ForEach<TJob, T1, T2>(ref job); } catch (ArgumentException e) { thrownByKernel = e.Message; }
        if (thrown != thrownByKernel) throw new Exception(typeof(TJob).Name + "": throws "" + thrownByKernel + "" instead of "" + thrown);
        var a2 = new T1[rows]; var b2 = new T2[rows];
        int at = 0;
        foreach (ChunkView c in q.GetChunkIterator())
        {
            T1* p1 = c.GetComponents<T1>(ComponentType<T1>.Value); T2* p2 = c.GetComponents<T2>(ComponentType<T2>.Value);
            for (int i = 0; i < c.Count; i++) { a2[at] = p1[i]; b2[at++] = p2[i]; }
        }
        Same(a, a2, typeof(TJob).Name);
        Same(b, b2, typeof(TJob).Name);
        if (!expected.Equals(job)) throw new Exception(typeof(TJob).Name + "": the job's own fields differ"");
    }
}
";

    /// <summary>Writes random lane-wise Execute bodies.</summary>
    /// <param name="mix">Now and then a value depends on other values of its row, which only the loops for Burst can do.</param>
    internal sealed class BodyWriter(Random r, string number, int stride1, int stride2, bool mix = false)
    {
        private readonly List<string> _locals = new();
        private int _depth;

        private string Literal() => number switch
        {
            "int" => r.Next(-9, 10).ToString(),
            _ => new[] { "0", "1", "-0.0", "0.5", "2", "-3.25", "9.81" }[r.Next(7)] + (number == "float" ? "f" : "d"),
        };

        private string Uniform() => r.Next(3) switch { 0 => Literal(), 1 => "K1", _ => "(K1 * K2 - " + Literal() + ")" };

        private string Lane(int lane, bool first)
        {
            if (mix && r.Next(5) == 0) return r.Next(2) == 0 ? "a.L" + r.Next(stride1) : "b.L" + r.Next(stride2);
            bool a = stride1 == stride2 ? r.Next(2) == 0 : first;
            return (a ? "a.L" : "b.L") + lane;
        }

        private string Expression(int lane, bool first)
        {
            if (_depth > 3) return r.Next(3) == 0 ? Uniform() : Lane(lane, first);
            _depth++;
            string E() => Expression(lane, first);
            string text = r.Next(11) switch
            {
                0 or 1 => Lane(lane, first),
                2 => Uniform(),
                3 or 4 => $"({E()} {"+-*"[r.Next(3)]} {E()})",
                5 => number == "int" ? $"({E()} {"&|^"[r.Next(3)]} {E()})" : $"({E()} / {E()})",
                6 => $"(-({E()}))",
                7 => $"Math.{(r.Next(2) == 0 ? "Min" : "Max")}({E()}, {E()})",
                8 => number == "int" ? $"(~({E()}))" : number == "float" ? $"MathF.{new[] { "Abs", "Sqrt", "Floor", "Ceiling" }[r.Next(4)]}({E()})" : $"Math.{new[] { "Abs", "Sqrt", "Floor", "Ceiling" }[r.Next(4)]}({E()})",
                9 => $"({Condition(lane, first)} ? {E()} : {E()})",
                _ => $"Math.Clamp({E()} + {Lane(lane, first)}, {(r.Next(4) == 0 ? "K1, K2" : "-Lo, Lo")})",
            };
            _depth--;
            return text;
        }

        private string Condition(int lane, bool first)
        {
            string c = $"{Expression(lane, first)} {new[] { "<", "<=", ">", ">=", "==", "!=" }[r.Next(6)]} {Expression(lane, first)}";
            return r.Next(5) switch { 0 => $"!({c})", 1 => $"({c}) && {Lane(lane, first)} < {Uniform()}", 2 => $"({c}) || On", 3 => "On", _ => c };
        }

        private string Statement(int lane, bool first, int nesting)
        {
            switch (r.Next(nesting > 1 ? 4 : 6))
            {
                case 0:
                    return $"{Lane(lane, first)} = {Expression(lane, first)};";
                case 1:
                case 2:
                    return $"{Lane(lane, first)} {"+-*"[r.Next(3)]}= {Expression(lane, first)};";
                case 3:
                    return $"{Lane(lane, first)}{(r.Next(2) == 0 ? "++" : "--")};";
                case 4:
                    return $"if ({Condition(lane, first)}) {{ {Statement(lane, first, nesting + 1)} {Statement(lane, first, nesting + 1)} }}" + (r.Next(2) == 0 ? $" else {{ {Statement(lane, first, nesting + 1)} }}" : "");
                default:
                    string local = "x" + _locals.Count;
                    _locals.Add(local);
                    return $"var {local} = {Expression(lane, first)}; {Lane(lane, first)} = {local} + {local} * {Uniform()};";
            }
        }

        public string Body()
        {
            var s = new StringBuilder();
            for (int i = r.Next(1, 7); i > 0; i--)
            {
                bool first = r.Next(2) == 0;
                s.Append(Statement(r.Next(first ? stride1 : stride2), first, 0)).Append(' ');
            }
            return s.ToString();
        }
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void RandomJobs_GiveTheSameBitsAsExecute(int seed)
    {
        const int Jobs = 120;
        var r = new Random(seed);
        var s = new StringBuilder("using System; using Frent.Native;\n").Append(Runner);
        foreach ((string number, char tag) in new[] { ("float", 'F'), ("double", 'D'), ("int", 'I') })
            foreach (string set in new[] { "A", "B" })
                for (int k = 1; k <= 5; k++)
                    s.AppendLine($"public struct {tag}{set}{k} {{ public {number} {string.Join(", ", Enumerable.Range(0, k).Select(i => "L" + i))}; }}");
        var run = new StringBuilder("public static class Program { public static void Main() {\n");
        for (int j = 0; j < Jobs; j++)
        {
            string number = new[] { "float", "float", "double", "int" }[r.Next(4)];
            char tag = char.ToUpperInvariant(number[0]);
            int k1 = r.Next(1, 6), k2 = r.Next(2) == 0 ? k1 : r.Next(1, 6);
            string t1 = $"{tag}A{k1}", t2 = $"{tag}B{k2}";
            string body = new BodyWriter(r, number, k1, k2).Body();
            s.AppendLine($"public struct Job{j} : IForEach<{t1}, {t2}> {{ public {number} K1, K2, Lo; public bool On; public void Execute(ref {t1} a, ref {t2} b) {{ {body} }} }}");
            string cast = number == "int" ? "" : number == "float" ? "f" : "d";
            for (int n = 0; n < 3; n++)
                run.AppendLine($"Check.Run<Job{j}, {t1}, {t2}>(new Job{j} {{ K1 = {r.Next(-3, 4)}{cast}, K2 = {r.Next(-3, 4)}{cast}, Lo = {r.Next(0, 9)}{cast}, On = {(r.Next(2) == 0 ? "true" : "false")} }}, {new[] { 0, 1, 7, 8, 31, 33, 64, 100, 700 }[r.Next(9)]}, {r.Next()});");
        }
        s.Append(run).Append("} }");

        Harness.Result g = Harness.Generate(s.ToString(), LanguageVersion.Latest);
        int vector = g.GeneratedText.Split("a vector of rows at a time").Length - 1;
        Assert.That(vector, Is.GreaterThan(Jobs * 3 / 4), string.Join("\n", g.GeneratedText.Split('\n').Where(l => l.Contains("row by row"))));
        Assembly asm = Harness.Load(s.ToString(), LanguageVersion.Latest);
        try
        {
            Harness.Invoke(asm, "Program", "Main");
        }
        catch (TargetInvocationException e)
        {
            string job = e.InnerException!.Message.Split(':')[0];
            Assert.Fail(e.InnerException.Message + "\n" + s.ToString().Split('\n').FirstOrDefault(l => l.Contains("struct " + job + " ")));
        }
    }
}
