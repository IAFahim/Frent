using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Frent.Native.Generator
{
    /// <summary>What the generator found out about one <c>IForEach&lt;...&gt;</c> implementation.</summary>
    /// <param name="Job">The job struct, fully qualified.</param>
    /// <param name="Loop">The interface, fully qualified.</param>
    /// <param name="Types">Its component types.</param>
    /// <param name="Body">The kernel's statements; empty when the job stays row by row.</param>
    /// <param name="Fields">Private job fields the kernel reads: name, then type, alternating.</param>
    /// <param name="Reason">Why there is no vector kernel, or empty.</param>
    internal sealed record KernelModel(string Job, string Loop, EquatableArray<string> Types, EquatableArray<string> Body, EquatableArray<string> Fields, string Reason);

    /// <summary>Which compiler turns the generated loops into machine code.</summary>
    internal enum LoopTarget { None, DotNet, Burst }

    /// <summary>
    /// Speeds up <c>IForEach&lt;...&gt;</c> jobs without a change to them. On .NET: When the arithmetic of an Execute method
    /// treats every value of a row on its own (<c>p.X += v.X * Dt; p.Y += v.Y * Dt; ...</c>), a kernel does it for a
    /// vector of rows at a time (see <see cref="LaneEvaluator"/> and <see cref="LaneEmitter"/>). A job that sums into its
    /// own fields gets a loop that keeps them in registers. Frent.Native runs the kernel first and the remaining rows
    /// through Execute. Nothing is generated for builds without optimization (breakpoints in Execute keep working).
    /// In Unity, with the com.frent.native package: Burst vectorizes the row loop of a job on plain numbers by itself, but
    /// not one with an <c>if</c> or with Unity's <c>float3</c>; those get a loop it does vectorize.
    /// </summary>
    [Generator(LanguageNames.CSharp)]
    public sealed class ForEachKernelGenerator : IIncrementalGenerator
    {
        /// <summary>Tracking name of the parsed jobs (tests check that unrelated edits leave them cached).</summary>
        public const string TrackingName = "FrentForEachKernelModels";

        private static readonly SymbolDisplayFormat Full = SymbolDisplayFormat.FullyQualifiedFormat;

        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            IncrementalValuesProvider<KernelModel> jobs = context.SyntaxProvider
                .CreateSyntaxProvider(static (node, _) => IsCandidate(node), static (ctx, ct) => Parse(ctx, ct))
                .SelectMany(static (models, _) => models)
                .WithTrackingName(TrackingName);

            IncrementalValueProvider<(LoopTarget Target, string Assembly)> assembly = context.CompilationProvider.Select(static (c, _) => (Target(c), c.AssemblyName ?? ""));

            context.RegisterSourceOutput(jobs.Collect().Combine(assembly), static (spc, pair) =>
            {
                if (pair.Right.Target != LoopTarget.None && pair.Left.Length > 0) spc.AddSource("ForEachKernels.g.cs", Emit(pair.Left, pair.Right.Target, pair.Right.Assembly));
            });
        }

        /// <summary>What the compilation can hold kernels for, judged by what it references and its options.</summary>
        internal static LoopTarget Target(Compilation c)
        {
            if (c is not CSharpCompilation { LanguageVersion: >= LanguageVersion.CSharp9, Options: { AllowUnsafe: true } options }) return LoopTarget.None;
            bool Has(string type) => c.GetTypeByMetadataName(type) is { DeclaredAccessibility: Accessibility.Public };
            // Unity: Burst optimizes in every configuration, and without Burst the package runs Execute itself
            if (Has("Frent.Native.UnityBridge.BurstForEachKernels") && Has("Unity.Burst.NoAliasAttribute") && Has("Unity.Jobs.RegisterGenericJobTypeAttribute")
                && Has("UnityEngine.RuntimeInitializeOnLoadMethodAttribute")) return LoopTarget.Burst;
            return Has("Frent.Native.ForEachKernels") && options.OptimizationLevel == OptimizationLevel.Release ? LoopTarget.DotNet : LoopTarget.None;
        }

        private static bool IsCandidate(SyntaxNode node)
        {
            if (node is not StructDeclarationSyntax { BaseList: { } list, TypeParameterList: null }) return false;
            foreach (BaseTypeSyntax t in list.Types)
                if (JobSyntax.NameOf(t) == "IForEach") return true;
            return false;
        }

        private static ImmutableArray<KernelModel> Parse(GeneratorSyntaxContext ctx, CancellationToken ct)
        {
            Compilation compilation = ctx.SemanticModel.Compilation;
            LoopTarget target = Target(compilation);
            if (target == LoopTarget.None || ctx.SemanticModel.GetDeclaredSymbol(ctx.Node, ct) is not INamedTypeSymbol job) return ImmutableArray<KernelModel>.Empty;
            // a job in several partial declarations is parsed once
            SyntaxNode? first = job.DeclaringSyntaxReferences.Select(r => r.GetSyntax(ct)).FirstOrDefault(IsCandidate);
            if (first != ctx.Node) return ImmutableArray<KernelModel>.Empty;

            var models = ImmutableArray.CreateBuilder<KernelModel>();
            foreach (INamedTypeSymbol loop in job.AllInterfaces)
            {
                if (loop.Name != "IForEach" || loop.ContainingNamespace?.ToDisplayString() != "Frent.Native") continue;
                models.Add(Parse(compilation, target, job, loop, ct));
            }
            return models.ToImmutable();
        }

        private static KernelModel Parse(Compilation compilation, LoopTarget target, INamedTypeSymbol job, INamedTypeSymbol loop, CancellationToken ct)
        {
            string jobName = job.ToDisplayString(Full);
            string[] types = loop.TypeArguments.Select(t => t.ToDisplayString(Full)).ToArray();
            KernelModel Model(string[] body, IEnumerable<string> fields, string reason)
                => new(jobName, loop.ToDisplayString(Full), new(types), new(body), new(fields.ToArray()), reason);
            KernelModel No(string reason) => Model(Array.Empty<string>(), Array.Empty<string>(), reason);

            for (INamedTypeSymbol? c = job; c != null; c = c.ContainingType)
                if (c.TypeParameters.Length > 0) return No("it is nested in a generic type");
            if (job.IsRefLikeType || !Reachable(compilation, job) || !loop.TypeArguments.All(t => Reachable(compilation, t))) return No("the job or a component is private");
            if (loop.GetMembers("Execute").FirstOrDefault() is not { } declared || job.FindImplementationForInterfaceMember(declared) is not IMethodSymbol execute
                || !SymbolEqualityComparer.Default.Equals(execute.ContainingType, job)) return No("Execute has no plain body");

            try
            {
                bool burst = target == LoopTarget.Burst;
                LaneProgram program = LaneEvaluator.Evaluate(compilation, execute, execute.Parameters, insideJob: false, burst, ct);
                if (burst) return program.StopsBurst ? Model(LaneEmitter.EmitBurst(program, types), Array.Empty<string>(), "") : No("Burst vectorizes that loop itself");
                return Model(LaneEmitter.Emit(program, types), program.PrivateFields.SelectMany(f => new[] { f.Key, f.Value }), "");
            }
            catch (NotVectorizable e)
            {
                if (target == LoopTarget.Burst || !RegisterLoop.Applies(compilation, job, execute, ct)) return No(e.Message);
                return Model(RegisterLoop.Emit(types.Length), Array.Empty<string>(), e.Message + "; its own fields stay in registers");
            }
        }

        /// <summary>The struct with the row loop that this generator writes for Burst for <paramref name="job"/> as a <paramref name="loop"/>; empty when it writes none.</summary>
        internal static string BurstKernel(Compilation compilation, INamedTypeSymbol job, INamedTypeSymbol loop, CancellationToken ct)
        {
            KernelModel model = Parse(compilation, LoopTarget.Burst, job, loop, ct);
            return model.Body.Length == 0 ? "" : $"global::Frent.Native.Generated.{ClassName(compilation.AssemblyName ?? "")}.{BurstKernelName(model)}";
        }

        private static string BurstKernelName(KernelModel j) => "Kernel_" + UnityLoad.Identifier(j.Job + "_" + string.Join("_", j.Types));

        private static string ClassName(string assembly) => "ForEachKernels_" + UnityLoad.Identifier(assembly);

        private static bool Reachable(Compilation compilation, ITypeSymbol type)
        {
            if (!compilation.IsSymbolAccessibleWithin(type, compilation.Assembly)) return false;
            return type is not INamedTypeSymbol n || n.TypeArguments.All(a => Reachable(compilation, a));
        }

        private static string Emit(ImmutableArray<KernelModel> jobs, LoopTarget target, string assembly)
        {
            string name = ClassName(assembly);
            var s = new StringBuilder();
            void Line(int indent, string text) => s.Append(' ', indent * 4).Append(text).Append('\n');

            Line(0, "// <auto-generated> Frent.Native.Generator: row loops for IForEach jobs. Do not edit. </auto-generated>");
            foreach (KernelModel j in jobs)
                Line(0, "// " + Plain(j.Job) + ": " + (j.Reason.Length == 0 ? (target == LoopTarget.Burst ? "a loop that Burst vectorizes" : "a vector of rows at a time") : "row by row, " + j.Reason.Replace('\n', ' ').Replace('\r', ' ')));
            KernelModel[] kernels = jobs.Where(j => j.Body.Length > 0).ToArray();
            if (kernels.Length == 0) return s.ToString();
            if (target == LoopTarget.Burst)
            {
                EmitBurst(kernels, name, Line);
                return s.ToString();
            }

            Line(0, "#nullable disable");
            Line(0, "#pragma warning disable");
            Line(0, "namespace Frent.Native.Generated");
            Line(0, "{");
            foreach (string u in LaneEmitter.Usings) Line(1, u);
            Line(0, "");
            Line(1, "[global::System.Runtime.CompilerServices.CompilerGenerated]");
            Line(1, "[global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]");
            Line(1, "internal static unsafe class " + name);
            Line(1, "{");
            Line(2, "[global::System.Runtime.CompilerServices.ModuleInitializer]");
            Line(2, $"internal static void Register() => global::Frent.Native.ForEachKernels.Register(typeof({name}).Assembly, &Find);");
            Line(0, "");
            Line(2, "private static void* Find(global::System.Type job, global::System.Type loop)");
            Line(2, "{");
            for (int k = 0; k < kernels.Length; k++)
                Line(3, $"if (job == typeof({kernels[k].Job}) && loop == typeof({kernels[k].Loop})) return (delegate*<ref {kernels[k].Job}, {string.Join(", ", kernels[k].Types.Select(t => t + "*"))}, int, int>)&Kernel{k};");
            Line(3, "return null;");
            Line(2, "}");
            var fields = new HashSet<string>();
            for (int k = 0; k < kernels.Length; k++)
            {
                KernelModel j = kernels[k];
                Line(0, "");
                for (int f = 0; f < j.Fields.Length; f += 2)
                {
                    if (!fields.Add(j.Job + "." + j.Fields[f])) continue;
                    Line(2, $"[global::System.Runtime.CompilerServices.UnsafeAccessor(global::System.Runtime.CompilerServices.UnsafeAccessorKind.Field, Name = \"{j.Fields[f]}\")]");
                    Line(2, $"private static extern ref {j.Fields[f + 1]} {LaneEvaluator.AccessorName(j.Fields[f])}(ref {j.Job} job);");
                    Line(0, "");
                }
                Line(2, "// " + Plain(j.Job));
                Line(2, "[global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]");
                Line(2, $"private static int Kernel{k}(ref {j.Job} job, {string.Join(", ", j.Types.Select((t, i) => $"{t}* c{i + 1}"))}, int count)");
                Line(2, "{");
                Line(3, "unchecked");
                Line(3, "{");
                foreach (string b in j.Body) Line(4, b);
                Line(3, "}");
                Line(2, "}");
            }
            Line(1, "}");
            Line(0, "}");
            return s.ToString();
        }

        private static void EmitBurst(KernelModel[] kernels, string name, Action<int, string> line)
        {
            const string unity = "global::Frent.Native.UnityBridge.", noAlias = "[global::Unity.Burst.NoAlias] ";
            string Arguments(int k) => $"{kernels[k].Job}, global::Frent.Native.Generated.{name}.{BurstKernelName(kernels[k])}, {string.Join(", ", kernels[k].Types)}";

            line(0, "#nullable disable");
            line(0, "#pragma warning disable");
            for (int k = 0; k < kernels.Length; k++)
                line(0, $"[assembly: global::Unity.Jobs.RegisterGenericJobType(typeof({unity}ForEachKernelJob<{Arguments(k)}>))]");
            line(0, "namespace Frent.Native.Generated");
            line(0, "{");
            line(1, "[global::System.Runtime.CompilerServices.CompilerGenerated]");
            line(1, "[global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]");
            line(1, "internal static unsafe class " + name);
            line(1, "{");
            foreach (string a in UnityLoad.OnLoad) line(a[0] == '#' ? 0 : 2, a);
            line(2, "private static void Register()");
            line(2, "{");
            for (int k = 0; k < kernels.Length; k++) line(3, $"{unity}BurstForEachKernels.Register<{Arguments(k)}>();");
            line(2, "}");
            for (int k = 0; k < kernels.Length; k++)
            {
                KernelModel j = kernels[k];
                line(0, "");
                line(2, "// " + Plain(j.Job));
                line(2, $"internal struct {BurstKernelName(j)} : {unity}IForEachKernel<{j.Job}, {string.Join(", ", j.Types)}>");
                line(2, "{");
                line(3, $"public int Rows({noAlias}ref {j.Job} job, {string.Join(", ", j.Types.Select((t, i) => $"{noAlias}{t}* c{i + 1}"))}, int count)");
                line(3, "{");
                line(4, "unchecked");
                line(4, "{");
                foreach (string b in j.Body) line(5, b);
                line(4, "}");
                line(3, "}");
                line(2, "}");
            }
            line(1, "}");
            line(0, "}");
        }

        private static string Plain(string type) => type.Replace("global::", "");
    }
}
