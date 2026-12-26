using System.Collections.Immutable;
using System.Reflection;
using System.Runtime.Loader;
using Frent.Native.Generator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Frent.Native.Generator.Tests;

/// <summary>Compiles C# snippets with the generators and runs them against the real Frent.Native.</summary>
internal static class Harness
{
    private static readonly Lazy<MetadataReference[]> s_references = new(() =>
    {
        var paths = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator);
        var refs = new List<MetadataReference>();
        foreach (string p in paths)
        {
            string name = Path.GetFileNameWithoutExtension(p);
            if (name.StartsWith("System.", StringComparison.Ordinal) || name is "System" or "netstandard" or "mscorlib" or "Frent.Native")
                refs.Add(MetadataReference.CreateFromFile(p));
        }
        if (!refs.Any(r => r.Display!.EndsWith("Frent.Native.dll", StringComparison.Ordinal)))
            refs.Add(MetadataReference.CreateFromFile(typeof(NativeWorld).Assembly.Location));
        return refs.ToArray();
    });

    /// <summary>.NET and Frent.Native.</summary>
    public static MetadataReference[] References => s_references.Value;

    public sealed record Result(
        CSharpCompilation Input,
        Compilation Output,
        ImmutableArray<Diagnostic> GeneratorDiagnostics,
        GeneratorDriverRunResult Run,
        GeneratorDriver Driver)
    {
        public IEnumerable<Diagnostic> CompileErrors => Output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error);

        /// <summary>Warnings and errors the compiler reports inside generated files.</summary>
        public IEnumerable<Diagnostic> GeneratedFileDiagnostics => Output.GetDiagnostics()
            .Where(d => d.Severity >= DiagnosticSeverity.Warning && d.Location.SourceTree is { } t && t.FilePath.EndsWith(".g.cs", StringComparison.Ordinal));

        public string GeneratedText => string.Join("\n", Run.GeneratedTrees.Select(t => t.ToString()));
    }

    public static CSharpParseOptions Parse(LanguageVersion version = LanguageVersion.CSharp9) => new(version);

    /// <param name="frentNative">False: the source brings its own Frent.Native, as <see cref="BurstKernelTests"/> does for Unity's.</param>
    public static CSharpCompilation Compilation(string source, LanguageVersion version = LanguageVersion.CSharp9, bool allowUnsafe = true, bool frentNative = true)
        => CSharpCompilation.Create("Snippet" + Guid.NewGuid().ToString("N"),
            new[] { CSharpSyntaxTree.ParseText(source, Parse(version), path: "Snippet.cs") },
            s_references.Value.Where(r => frentNative || !r.Display!.EndsWith("Frent.Native.dll", StringComparison.Ordinal)),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: allowUnsafe,
                optimizationLevel: OptimizationLevel.Release, nullableContextOptions: NullableContextOptions.Disable));

    public static Result Generate(string source, LanguageVersion version = LanguageVersion.CSharp9, bool allowUnsafe = true, bool frentNative = true)
    {
        CSharpCompilation input = Compilation(source, version, allowUnsafe, frentNative);
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            new[] { new JobEntityGenerator().AsSourceGenerator(), new ForEachKernelGenerator().AsSourceGenerator() },
            parseOptions: Parse(version),
            driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));
        driver = driver.RunGeneratorsAndUpdateCompilation(input, out Compilation output, out ImmutableArray<Diagnostic> diags);
        return new Result(input, output, diags, driver.GetRunResult(), driver);
    }

    /// <summary>Generates, asserts a clean compile, emits and loads the snippet into a collectible context.</summary>
    public static Assembly Load(string source, LanguageVersion version = LanguageVersion.CSharp9, bool frentNative = true)
    {
        Result r = Generate(source, version, frentNative: frentNative);
        Assert.That(r.GeneratorDiagnostics.Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, "generator errors");
        Assert.That(r.CompileErrors.Select(d => d.ToString()), Is.Empty, "compile errors\n" + r.GeneratedText);
        Assert.That(r.GeneratedFileDiagnostics.Select(d => d.ToString()), Is.Empty, "warnings in generated code");
        using var ms = new MemoryStream();
        var emit = r.Output.Emit(ms);
        Assert.That(emit.Success, Is.True, string.Join("\n", emit.Diagnostics));
        ms.Position = 0;
        var alc = new AssemblyLoadContext("snippet", isCollectible: true);
        return alc.LoadFromStream(ms);
    }

    public static object? Invoke(Assembly asm, string type, string method, params object?[] args)
        => asm.GetType(type, throwOnError: true)!.GetMethod(method, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, args);
}
