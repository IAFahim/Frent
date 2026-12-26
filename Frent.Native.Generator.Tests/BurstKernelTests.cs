using System.Reflection;
using System.Text;
using Microsoft.CodeAnalysis.CSharp;

namespace Frent.Native.Generator.Tests;

/// <summary>
/// The loops that <see cref="ForEachKernelGenerator"/> writes for Unity's Burst compiler. Unity is not here, so a small
/// stand-in brings the types the generator looks for and the math functions it takes apart; the loops run on .NET and must
/// give the numbers of Execute. How fast Burst makes them is measured in Unity (docs/native/performance.md).
/// </summary>
public class BurstKernelTests
{
    private const string Unity = @"
using System;
using System.Collections.Generic;
using Frent.Native;
using Unity.Mathematics;
using UnityEngine;

namespace Frent.Native
{
    public interface IForEach<T1> where T1 : unmanaged { void Execute(ref T1 c1); }
    public interface IForEach<T1, T2> where T1 : unmanaged where T2 : unmanaged { void Execute(ref T1 c1, ref T2 c2); }
    public interface IForEach<T1, T2, T3, T4> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged { void Execute(ref T1 c1, ref T2 c2, ref T3 c3, ref T4 c4); }
}
namespace Frent.Native.UnityBridge
{
    public unsafe interface IForEachKernel<TJob, T1> where T1 : unmanaged { int Rows(ref TJob job, T1* rows1, int count); }
    public unsafe interface IForEachKernel<TJob, T1, T2> where T1 : unmanaged where T2 : unmanaged { int Rows(ref TJob job, T1* rows1, T2* rows2, int count); }
    public unsafe interface IForEachKernel<TJob, T1, T2, T3, T4> where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged { int Rows(ref TJob job, T1* rows1, T2* rows2, T3* rows3, T4* rows4, int count); }
    public struct ForEachKernelJob<TJob, TKernel, T1> where TKernel : IForEachKernel<TJob, T1> where T1 : unmanaged { }
    public struct ForEachKernelJob<TJob, TKernel, T1, T2> where TKernel : IForEachKernel<TJob, T1, T2> where T1 : unmanaged where T2 : unmanaged { }
    public static class BurstForEachKernels
    {
        public static readonly Dictionary<Type, object> All = new Dictionary<Type, object>();
        public static void Register<TJob, TKernel, T1>() where TKernel : unmanaged, IForEachKernel<TJob, T1> where T1 : unmanaged => All.Add(typeof(TJob), default(TKernel));
        public static void Register<TJob, TKernel, T1, T2>() where TKernel : unmanaged, IForEachKernel<TJob, T1, T2> where T1 : unmanaged where T2 : unmanaged => All.Add(typeof(TJob), default(TKernel));
    }
}
namespace Unity.Burst { [AttributeUsage(AttributeTargets.Parameter)] public class NoAliasAttribute : Attribute { } }
namespace Unity.Jobs { [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)] public class RegisterGenericJobTypeAttribute : Attribute { public RegisterGenericJobTypeAttribute(Type type) { } } }
namespace UnityEngine
{
    public enum RuntimeInitializeLoadType { SubsystemRegistration }
    public class RuntimeInitializeOnLoadMethodAttribute : Attribute { public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType type) { } }
    public static class Mathf { public static float Sin(float x) => MathF.Sin(x); public static float Clamp01(float x) => x < 0 ? 0 : x > 1 ? 1 : x; public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t); }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 operator +(Vector3 a, Vector3 b) => new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vector3 operator *(Vector3 a, float b) => new Vector3(a.x * b, a.y * b, a.z * b);
        public static bool operator ==(Vector3 a, Vector3 b) => (a.x - b.x) * (a.x - b.x) < 1e-9f;
        public static bool operator !=(Vector3 a, Vector3 b) => !(a == b);
        public override bool Equals(object o) => false;
        public override int GetHashCode() => 0;
    }
}
namespace Unity.Mathematics
{
    public struct bool3 { public bool x, y, z; public bool3(bool x, bool y, bool z) { this.x = x; this.y = y; this.z = z; } }
    public struct float2 { public float x, y; public float2(float x, float y) { this.x = x; this.y = y; } public static float2 operator +(float2 a, float2 b) => new float2(a.x + b.x, a.y + b.y); }
    public struct int3 { public int x, y, z; public int3(int v) { x = y = z = v; } public static int3 operator /(int3 a, int3 b) => a; }
    public struct float3
    {
        public float x, y, z;
        public static readonly float3 zero;
        public float3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public float3(float2 xy, float z) { x = xy.x; y = xy.y; this.z = z; }
        public float3(float v) { x = y = z = v; }
        public float3(int v) { x = y = z = v; }
        public float2 xz => new float2(x, z);
        public float3 zyx => new float3(z, y, x);
        public float this[int i] => i == 0 ? x : i == 1 ? y : z;
        public static implicit operator float3(float v) => new float3(v);
        public static implicit operator float3(Vector3 v) => new float3(v.x, v.y, v.z);
        public static implicit operator Vector3(float3 v) => new Vector3(v.x, v.y, v.z);
        public static float3 operator +(float3 a, float3 b) => new float3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static float3 operator -(float3 a, float3 b) => new float3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static float3 operator *(float3 a, float3 b) => new float3(a.x * b.x, a.y * b.y, a.z * b.z);
        public static float3 operator *(float3 a, float b) => new float3(a.x * b, a.y * b, a.z * b);
        public static float3 operator *(float a, float3 b) => new float3(a * b.x, a * b.y, a * b.z);
        public static float3 operator /(float3 a, float b) => new float3(a.x / b, a.y / b, a.z / b);
        public static float3 operator -(float3 a) => new float3(-a.x, -a.y, -a.z);
        public static bool3 operator <(float3 a, float3 b) => new bool3(a.x < b.x, a.y < b.y, a.z < b.z);
        public static bool3 operator >(float3 a, float3 b) => new bool3(a.x > b.x, a.y > b.y, a.z > b.z);
    }
    public static class math
    {
        public const float PI = 3.14159265f;
        public static float3 float3(float x, float y, float z) => new float3(x, y, z);
        public static float3 up() => new float3(0, 1, 0);
        public static float abs(float x) => MathF.Abs(x);
        public static float3 abs(float3 v) => new float3(abs(v.x), abs(v.y), abs(v.z));
        public static float sqrt(float x) => MathF.Sqrt(x);
        public static float rsqrt(float x) => 1f / sqrt(x);
        public static float sin(float x) => MathF.Sin(x);
        public static float cos(float x) => MathF.Cos(x);
        public static float3 sin(float3 v) => new float3(sin(v.x), sin(v.y), sin(v.z));
        public static float min(float a, float b) => float.IsNaN(b) || a < b ? a : b;
        public static float max(float a, float b) => float.IsNaN(b) || a > b ? a : b;
        public static float3 max(float3 a, float3 b) => new float3(max(a.x, b.x), max(a.y, b.y), max(a.z, b.z));
        public static float clamp(float v, float a, float b) => max(a, min(b, v));
        public static float3 clamp(float3 v, float3 a, float3 b) => new float3(clamp(v.x, a.x, b.x), clamp(v.y, a.y, b.y), clamp(v.z, a.z, b.z));
        public static float saturate(float v) => clamp(v, 0f, 1f);
        public static float lerp(float a, float b, float t) => a + t * (b - a);
        public static float3 lerp(float3 a, float3 b, float t) => a + t * (b - a);
        public static float dot(float3 a, float3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        public static float csum(float3 a) => a.x + a.y + a.z;
        public static float lengthsq(float3 v) => dot(v, v);
        public static float length(float3 v) => sqrt(dot(v, v));
        public static float distance(float3 a, float3 b) => length(b - a);
        public static float distancesq(float3 a, float3 b) => lengthsq(b - a);
        public static float3 normalize(float3 v) => rsqrt(dot(v, v)) * v;
        public static float3 normalizesafe(float3 v, float3 d = new float3()) { float len = dot(v, v); return select(d, v * rsqrt(len), len > 1.175494351e-38F); }
        public static float3 cross(float3 a, float3 b) => new float3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
        public static float select(float a, float b, bool c) => c ? b : a;
        public static float3 select(float3 a, float3 b, bool c) => c ? b : a;
        public static float3 select(float3 a, float3 b, bool3 c) => new float3(c.x ? b.x : a.x, c.y ? b.y : a.y, c.z ? b.z : a.z);
        public static bool any(bool3 c) => c.x || c.y || c.z;
        public static bool all(bool3 c) => c.x && c.y && c.z;
    }
}
";

    /// <summary>The runner of <see cref="ForEachKernelTests"/>, with the generated loop called directly and Execute for the rows it leaves.</summary>
    private static readonly string Runner = ForEachKernelTests.Runner[..ForEachKernelTests.Runner.IndexOf("    public static void Run<", StringComparison.Ordinal)] + @"
    public static int Missing;

    public static void Run<TJob, T1, T2>(TJob job, int rows, int seed) where TJob : struct, IForEach<T1, T2> where T1 : unmanaged where T2 : unmanaged
    {
        var r = new System.Random(seed);
        var a = new T1[rows]; var b = new T2[rows];
        Fill(a, r); Fill(b, r);
        var a2 = (T1[])a.Clone(); var b2 = (T2[])b.Clone();
        string thrown = null, thrownByKernel = null; // Math.Clamp with min > max
        TJob before = job;
        try { for (int i = 0; i < rows; i++) job.Execute(ref a[i], ref b[i]); } catch (ArgumentException e) { thrown = e.Message; }
        if (!Frent.Native.UnityBridge.BurstForEachKernels.All.TryGetValue(typeof(TJob), out object found)) { Missing++; return; }
        var kernel = (Frent.Native.UnityBridge.IForEachKernel<TJob, T1, T2>)found;
        fixed (T1* p1 = a2) fixed (T2* p2 = b2)
            try { for (int i = kernel.Rows(ref before, p1, p2, rows); i < rows; i++) before.Execute(ref p1[i], ref p2[i]); } catch (ArgumentException e) { thrownByKernel = e.Message; }
        if (thrown != thrownByKernel) throw new Exception(typeof(TJob).Name + "": throws "" + thrownByKernel + "" instead of "" + thrown);
        Same(a, a2, typeof(TJob).Name);
        Same(b, b2, typeof(TJob).Name);
    }
}
";

    private const string Types = @"
public struct Pos { public float3 Value; }
public struct Vel { public float3 Value; }
public struct P { public float X, Y, Z; }
public struct V { public float X, Y, Z; }
public struct Hp { public float Value; }
public struct Unit { public float3 Value; public float Speed; }
public struct Old { public Vector3 Value; }
public struct Wide { public float3 A, B; }
public struct Cell { public int3 Value; }
";

    private static string Job(string body, string fields = "public float Dt;", string loop = "IForEach<Pos, Vel>", string args = "ref Pos p, ref Vel v")
        => Unity + Types + "public struct Job : " + loop + " { " + fields + " public void Execute(" + args + ") { " + body + " } }";

    private static Harness.Result Generate(string source) => Harness.Generate(source, LanguageVersion.CSharp9, frentNative: false);

    private static readonly string[] Bodies =
    {
        "p.Value += v.Value * Dt;",
        "v.Value += new float3(0f, -9.81f, 0f) * Dt; p.Value += v.Value * Dt; if (p.Value.y < 0f) { p.Value.y = 0f; v.Value.y = -v.Value.y * 0.5f; }",
        "p.Value = math.sin(p.Value + v.Value * Dt);",
        "p.Value = math.normalize(p.Value + v.Value * Dt);",
        "p.Value = math.normalizesafe(v.Value);",
        "p.Value = math.normalizesafe(v.Value, math.float3(0f, 1f, 0f));",
        "p.Value = math.cross(p.Value, v.Value);",
        "float3 d = Target - p.Value; float len = math.length(d); if (len > Dt) p.Value += d / len * Dt; else p.Value = Target;",
        "p.Value = math.lerp(p.Value, Target, math.saturate(Dt));",
        "p.Value = math.clamp(p.Value, -10f, 10f);",
        "p.Value = math.select(p.Value, -p.Value, p.Value < float3.zero);",
        "if (math.any(p.Value > Target)) v.Value = -v.Value;",
        "if (math.all(p.Value > Target)) v.Value *= 0.5f;",
        "p.Value = new float3(v.Value.xz + p.Value.xz, math.csum(v.Value));",
        "p.Value = v.Value.zyx;",
        "p.Value.x = math.dot(p.Value, v.Value) + math.distance(p.Value, Target) + math.distancesq(p.Value, v.Value);",
        "p.Value.x = math.sin(p.Value.x); p.Value.y = math.cos(p.Value.y);",
        "Vector3 q = p.Value; q += (Vector3)v.Value * Dt; p.Value = q;",
        "p.Value.y = Mathf.Lerp(p.Value.y, v.Value.y, Dt);",
        "p.Value = math.abs(math.max(p.Value, v.Value));",
        "ref float3 a = ref p.Value; a.z = a.x > 0f ? a.y : a.z;",
        "p.Value += Dt > 0f ? v.Value : 1f;",
        "p.Value.x += (float)Math.Sqrt(v.Value.y) * math.PI; if (p.Value.x > 3f) p.Value.x = 3f;",
    };

    [Test]
    public void UnityMath_GivesTheNumbersOfExecute()
    {
        var s = new StringBuilder(Unity).Append(Types).Append(Runner);
        var run = new StringBuilder("public static class Program { public static void Main() {\n");
        for (int j = 0; j < Bodies.Length; j++)
        {
            s.AppendLine($"public struct Job{j} : IForEach<Pos, Vel> {{ public float Dt; public float3 Target; public void Execute(ref Pos p, ref Vel v) {{ {Bodies[j]} }} }}");
            foreach (int rows in new[] { 0, 1, 8, 13, 100 })
                run.AppendLine($"Check.Run<Job{j}, Pos, Vel>(new Job{j} {{ Dt = 0.25f, Target = new float3(1, -2, 3) }}, {rows}, {j + rows});");
        }
        s.Append(run).Append("} }");
        Assert.That(RunMain(s.ToString()), Is.Zero, "jobs without a kernel");
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void RandomJobs_GiveTheBitsOfExecute(int seed)
    {
        const int Jobs = 120;
        var r = new Random(seed);
        var s = new StringBuilder(Unity).Append(Runner);
        foreach ((string number, char tag) in new[] { ("float", 'F'), ("double", 'D'), ("int", 'I') })
            foreach (string set in new[] { "A", "B" })
                for (int k = 1; k <= 4; k++)
                    s.AppendLine($"public struct {tag}{set}{k} {{ public {number} {string.Join(", ", Enumerable.Range(0, k).Select(i => "L" + i))}; }}");
        var run = new StringBuilder("public static class Program { public static void Main() {\n");
        for (int j = 0; j < Jobs; j++)
        {
            string number = new[] { "float", "float", "double", "int" }[r.Next(4)];
            char tag = char.ToUpperInvariant(number[0]);
            int k1 = r.Next(1, 5), k2 = r.Next(2) == 0 ? k1 : r.Next(1, 5);
            string t1 = $"{tag}A{k1}", t2 = $"{tag}B{k2}";
            string body = new ForEachKernelTests.BodyWriter(r, number, k1, k2, mix: r.Next(2) == 0).Body() + " if (On) a.L0 = b.L0;"; // the `if` alone makes it a job Burst needs help with
            if (k1 != k2 && r.Next(2) == 0) body = body.Replace(" if (On) a.L0 = b.L0;", " if (On) a.L0 = K1;");
            s.AppendLine($"public struct Job{j} : IForEach<{t1}, {t2}> {{ public {number} K1, K2, Lo; public bool On; public void Execute(ref {t1} a, ref {t2} b) {{ {body} }} }}");
            string cast = number == "int" ? "" : number == "float" ? "f" : "d";
            for (int n = 0; n < 3; n++)
                run.AppendLine($"Check.Run<Job{j}, {t1}, {t2}>(new Job{j} {{ K1 = {r.Next(-3, 4)}{cast}, K2 = {r.Next(-3, 4)}{cast}, Lo = {r.Next(0, 9)}{cast}, On = {(r.Next(2) == 0 ? "true" : "false")} }}, {new[] { 0, 1, 7, 8, 31, 33, 64, 100, 700 }[r.Next(9)]}, {r.Next()});");
        }
        s.Append(run).Append("} }");
        Assert.That(RunMain(s.ToString()), Is.LessThan(Jobs * 3 / 4), "runs without a kernel, of " + Jobs * 3);
    }

    private static int RunMain(string source)
    {
        Assembly asm = Harness.Load(source, LanguageVersion.CSharp9, frentNative: false);
        // Unity calls Register when the project loads
        asm.GetTypes().Single(t => t.Name.StartsWith("ForEachKernels_", StringComparison.Ordinal)).GetMethod("Register", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null);
        try
        {
            Harness.Invoke(asm, "Program", "Main");
            return (int)asm.GetType("Check")!.GetField("Missing")!.GetValue(null)!;
        }
        catch (TargetInvocationException e)
        {
            string job = e.InnerException!.Message.Split(':')[0];
            throw new AssertionException(e.InnerException.Message + "\n" + source.Split('\n').FirstOrDefault(l => l.Contains("struct " + job + " ")) + "\n"
                + string.Join("\n", Generate(source).GeneratedText.Split('\n').Where(l => l.Contains("// " + job + ":"))));
        }
    }

    [TestCase("p.X += v.X * Dt; p.Y += v.Y * Dt;", "Burst vectorizes that loop itself")]
    [TestCase("float s = v.X * Dt; p.X += s; p.Y -= s; p.Z += math.sin(s);", "Burst vectorizes that loop itself")]
    [TestCase("if (p.X > 0f) p.X = math.sin(p.X);", "`sin` runs only for some rows")]
    [TestCase("p.X = p.X > 0f ? Mathf.Sin(p.X) : 0f;", "`Sin` runs only for some rows")]
    [TestCase("if (Hidden > 0f) p.X = 1f;", "cannot reach the field 'Hidden' (make it public)")]
    [TestCase("Count++; if (p.X > 0f) p.X = 0f;", "no vector form for `Count++`")]
    [TestCase("while (p.X > 1f) p.X -= 1f;", "no vector form for `while")]
    public void JobsThatKeepTheRowLoop(string body, string reason)
    {
        string text = Generate(Job(body, "public float Dt; public int Count; private float Hidden;", "IForEach<P, V>", "ref P p, ref V v")).GeneratedText;
        Assert.That(text, Does.Contain("// Job: row by row, ").And.Contain(reason), text);
        Assert.That(text, Does.Not.Contain("Kernel0"));
    }

    [TestCase("if (o.Value == (Vector3)v.Value) o.Value.x = 1f;", "IForEach<Old, Vel>", "ref Old o, ref Vel v")] // == of Vector3 is approximate
    [TestCase("c.Value = c.Value / c.Value;", "IForEach<Cell>", "ref Cell c")]
    [TestCase("float3 a = new float3(c.Value.x); v.Value = a;", "IForEach<Vel, Cell>", "ref Vel v, ref Cell c")] // float3(int)
    [TestCase("v.Value.x = v.Value[1];", "IForEach<Vel>", "ref Vel v")]
    [TestCase("w.A = w.B * 2f;", "IForEach<Wide>", "ref Wide w")] // six values that depend on each other
    public void NotTakenApart(string body, string loop, string args)
        => Assert.That(Generate(Job(body, "", loop, args)).GeneratedText, Does.Contain("// Job: row by row, ").And.Not.Contain("Kernel0"));

    [Test]
    public void FourComponentsAreTakenApartToo()
    {
        string text = Generate(Job("v.Value += p.Value; h.Value += 1f; if (o.Value.x > 0f) h.Value = 0f;", "", "IForEach<Vel, Pos, Hp, Old>", "ref Vel v, ref Pos p, ref Hp h, ref Old o")).GeneratedText;
        Assert.That(text, Does.Contain("int Rows(").And.Contain("BurstForEachKernels.Register<global::Job, "), text);
        Assert.That(text, Does.Contain("global::Old* c4"));
    }

    [Test]
    public void LoopShapes()
    {
        string text = Generate(Job(Bodies[0])).GeneratedText;
        Assert.That(text, Does.Contain("for (int i = 0; i < count * 3; i++)").And.Contain("[global::Unity.Burst.NoAlias] global::Pos* c1"), "every value alike: one flat loop");
        Assert.That(text, Does.Contain("RegisterGenericJobType(typeof(global::Frent.Native.UnityBridge.ForEachKernelJob<global::Job, ").And.Contain("BurstForEachKernels.Register<global::Job, "));
        text = Generate(Job(Bodies[1])).GeneratedText;
        Assert.That(text, Does.Contain("int done = count & ~7;").And.Contain("((0x492492u >> i) & 1) != 0"), "Y differs: blocks of 8 rows");
        text = Generate(Job("if (h.Value < 1f) h.Value = 1f;", "", "IForEach<Hp>", "ref Hp h")).GeneratedText;
        Assert.That(text, Does.Contain("for (int i = 0; i < count; i++)").And.Not.Contain(" * 1"));
        Assert.That(text, Does.Contain("*(int*)&").And.Contain("(int)((ulong)c1 & 3)"), "a value that is only written sometimes");
        text = Generate(Job("if (p.X < 0f) h.Value = 1f;", "", "IForEach<P, Hp>", "ref P p, ref Hp h")).GeneratedText;
        Assert.That(text, Does.Contain("? -1 : 0) ^ "), "a choice between values that are there: on their bits");
        text = Generate(Job("if (p.X < 0f) h.Value += 1f;", "", "IForEach<P, Hp>", "ref P p, ref Hp h")).GeneratedText;
        Assert.That(text, Does.Contain("*(int*)&").And.Not.Contain("? -1 : 0) ^ "), "a choice with a computed value: hidden");
        text = Generate(Job("p.Y = h.Value;", "", "IForEach<P, Hp>", "ref P p, ref Hp h")).GeneratedText;
        Assert.That(text, Does.Not.Contain("int Rows("), "copies one value: Burst's own loop is as fast");
        text = Generate(Job(Bodies[3])).GeneratedText;
        Assert.That(text, Does.Contain("for (int row = 0; row < count; row++, p1 += 3, p2 += 3)"), "values depend on each other: row by row");
        text = Generate(Job(Bodies[16])).GeneratedText;
        Assert.That(text, Does.Contain("row++, p1 += 3"), "sine and cosine for every value would cost more than taking rows apart");
        text = Generate(Job("u.Value += math.up() * u.Speed;", "", "IForEach<Unit>", "ref Unit u")).GeneratedText;
        Assert.That(text, Does.Contain("no vector form for `math.up()`"));
        text = Generate(Job("u.Value += u.Value * u.Speed;", "", "IForEach<Unit>", "ref Unit u")).GeneratedText;
        Assert.That(text, Does.Contain("p1 += 4"));
    }
}
