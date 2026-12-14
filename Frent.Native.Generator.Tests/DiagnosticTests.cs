using Microsoft.CodeAnalysis;

namespace Frent.Native.Generator.Tests;

/// <summary>Every diagnostic: reported where expected, with a message that names the problem, and nothing generated.</summary>
public class DiagnosticTests
{
    private const string Prelude = @"
using Frent.Native;
public struct P { public float X; }
public struct V { public float X; }
public struct Tag { }
public struct Managed { public string Name; }
public class Klass { }
public struct Flag : IEnableableComponent { public int V; }
public struct W : IBufferElementData { public int V; }
public struct M : IBufferElementData { public object O; }
";

    private static Diagnostic Single(string body, string id, bool allowUnsafe = true)
    {
        var r = Harness.Generate(Prelude + body, allowUnsafe: allowUnsafe);
        var matching = r.GeneratorDiagnostics.Where(d => d.Id == id).ToList();
        Assert.That(matching, Has.Count.GreaterThanOrEqualTo(1), "expected " + id + ", got: " + string.Join("; ", r.GeneratorDiagnostics));
        Assert.That(matching[0].Location.GetLineSpan().Path, Is.EqualTo("Snippet.cs"), "the diagnostic points into the user file");
        if (matching[0].Severity == DiagnosticSeverity.Error)
            Assert.That(r.Run.GeneratedTrees, Is.Empty, "no code is generated for a job with errors");
        return matching[0];
    }

    [Test]
    public void NotPartial()
        => Assert.That(Single("public struct J : IJobEntity { void Execute(ref P p) { } }", "FNJE001").GetMessage(),
            Does.Contain("'J'").And.Contain("partial"));

    [Test]
    public void GenericJob()
        => Assert.That(Single("public partial struct J<T> : IJobEntity where T : unmanaged { void Execute(ref P p) { } }", "FNJE002").GetMessage(),
            Does.Contain("generic"));

    [Test]
    public void NestedInGenericType()
        => Assert.That(Single("public partial class Outer<T> { public partial struct J : IJobEntity { void Execute(ref P p) { } } }", "FNJE002").GetMessage(),
            Does.Contain("Outer<T>"));

    [Test]
    public void ContainingTypeNotPartial()
        => Assert.That(Single("public class Outer { public partial struct J : IJobEntity { void Execute(ref P p) { } } }", "FNJE003").GetMessage(),
            Does.Contain("Outer").And.Contain("partial"));

    [Test]
    public void NoExecute()
        => Assert.That(Single("public partial struct J : IJobEntity { void Run2(ref P p) { } }", "FNJE004").GetMessage(), Does.Contain("found 0"));

    [Test]
    public void TwoExecutes()
        => Assert.That(Single("public partial struct J : IJobEntity { void Execute(ref P p) { } void Execute(ref V v) { } }", "FNJE004").GetMessage(),
            Does.Contain("found 2"));

    [Test]
    public void ExecuteReturnsValue()
        => Assert.That(Single("public partial struct J : IJobEntity { int Execute(ref P p) => 0; }", "FNJE005").GetMessage(), Does.Contain("void"));

    [TestCase("ref Klass k", "Klass")]
    [TestCase("in string s", "string")]
    [TestCase("ref Managed m", "Managed")]
    [TestCase("DynamicBuffer<M> m", "M")]
    [TestCase("ref int[] a", "int[]")]
    public void ManagedParameter(string parameter, string type)
        => Assert.That(Single("public partial struct J : IJobEntity { void Execute(" + parameter + ") { } }", "FNJE006").GetMessage(),
            Does.Contain("'" + type + "'").And.Contain("unmanaged"));

    [TestCase("out P p", "'out'")]
    [TestCase("int i", "[EntityIndexInQuery]")]
    [TestCase("[EntityIndexInQuery] long i", "plain 'int'")]
    [TestCase("[ChunkIndexInQuery] ref int i", "plain 'int'")]
    [TestCase("ref Entity e", "read-only")]
    [TestCase("ref W w", "DynamicBuffer<W>")]
    [TestCase("DynamicBuffer<P> b", "IBufferElementData")]
    public void UnsupportedParameter(string parameter, string fragment)
    {
        string body = "public partial struct J : IJobEntity { void Execute(" + parameter + ") { " + (parameter.StartsWith("out") ? "p = default;" : "") + " } }";
        Assert.That(Single(body, "FNJE007").GetMessage(), Does.Contain(fragment));
    }

    [Test]
    public unsafe void PointerParameter()
        => Assert.That(Single("public unsafe partial struct J : IJobEntity { void Execute(ref P* p) { } }", "FNJE007").GetMessage(),
            Does.Contain("pointers"));

    [Test]
    public void ComponentByValue()
        => Assert.That(Single("public partial struct J : IJobEntity { void Execute(P p) { } }", "FNJE008").GetMessage(),
            Does.Contain("'ref'").And.Contain("'in'"));

    [Test]
    public void TagParameter()
        => Assert.That(Single("public partial struct J : IJobEntity { void Execute(ref P p, in Tag t) { } }", "FNJE009").GetMessage(),
            Does.Contain("[WithAll(typeof(Tag))]"));

    [Test]
    public void DuplicateParameter()
        => Assert.That(Single("public partial struct J : IJobEntity { void Execute(ref P p, in P q) { } }", "FNJE010").GetMessage(),
            Does.Contain("'q'"));

    [Test]
    public void BadAttributeType()
        => Assert.That(Single("[WithAll(typeof(string))] public partial struct J : IJobEntity { void Execute(ref P p) { } }", "FNJE011").GetMessage(),
            Does.Contain("WithAll").And.Contain("string"));

    [TestCase("WithNone")]
    [TestCase("WithAny")]
    public void ParameterConflict(string attribute)
        => Assert.That(Single("[" + attribute + "(typeof(P))] public partial struct J : IJobEntity { void Execute(ref P p) { } }", "FNJE012").GetMessage(),
            Does.Contain(attribute));

    [Test]
    public void TooManyTypes()
    {
        var types = string.Join("\n", Enumerable.Range(0, 17).Select(i => $"public struct T{i} {{ public int V; }}"));
        var pars = string.Join(", ", Enumerable.Range(0, 17).Select(i => $"ref T{i} t{i}"));
        Assert.That(Single(types + "\npublic partial struct J : IJobEntity { void Execute(" + pars + ") { } }", "FNJE013").GetMessage(),
            Does.Contain("17").And.Contain("16"));
    }

    [Test]
    public void SixteenComponentParameters_AreFine()
    {
        var types = string.Join("\n", Enumerable.Range(0, 16).Select(i => $"public struct T{i} {{ public int V; }}"));
        var pars = string.Join(", ", Enumerable.Range(0, 16).Select(i => $"ref T{i} t{i}"));
        var r = Harness.Generate(Prelude + types + "\npublic partial struct J : IJobEntity { void Execute(Entity e, " + pars + ") { } }");
        Assert.That(r.GeneratorDiagnostics, Is.Empty);
        Assert.That(r.CompileErrors, Is.Empty);
    }

    [TestCase("readonly partial struct")]
    [TestCase("ref partial struct")]
    public void ReadonlyOrRefStruct(string kind)
        => Single("public " + kind + " J : IJobEntity { void Execute(ref P p) { } }", "FNJE014");

    [Test]
    public void UnsafeRequired()
        => Assert.That(Single("public partial struct J : IJobEntity { void Execute(ref P p) { } }", "FNJE015", allowUnsafe: false).GetMessage(),
            Does.Contain("AllowUnsafeBlocks"));

    [Test]
    public void ManagedField_IsAWarning()
    {
        Diagnostic d = Single("public partial struct J : IJobEntity { public Klass K; void Execute(ref P p) { } }", "FNJE016");
        Assert.That(d.Severity, Is.EqualTo(DiagnosticSeverity.Warning));
        Assert.That(d.GetMessage(), Does.Contain("Burst"));
    }

    [Test]
    public void NotAJob_NoOutput()
    {
        // a type named IJobEntity in another namespace is not the marker
        var r = Harness.Generate(Prelude + "namespace X { public interface IJobEntity { } public partial struct J : IJobEntity { void Execute(ref P p) { } } }");
        Assert.That(r.GeneratorDiagnostics, Is.Empty);
        Assert.That(r.Run.GeneratedTrees, Is.Empty);
    }
}
