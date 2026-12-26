using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Frent.Native.Generator
{
    /// <summary>What Unity needs to know about a job struct beyond its Execute method.</summary>
    /// <param name="IsReachable">False for a private job: no attribute of the assembly can name it.</param>
    /// <param name="LookupReads">Component types behind the job's lookup fields marked <c>[ReadOnly]</c>.</param>
    /// <param name="LookupWrites">Component types behind its other lookup fields.</param>
    internal sealed record UnityJobInfo(bool IsReachable, EquatableArray<string> LookupReads, EquatableArray<string> LookupWrites)
    {
        public static readonly UnityJobInfo None = new(true, EquatableArray<string>.Empty, EquatableArray<string>.Empty);

        public bool HasLookups => LookupReads.Length + LookupWrites.Length > 0;

        public static UnityJobInfo Of(Compilation compilation, INamedTypeSymbol job)
        {
            var reads = new List<string>();
            var writes = new List<string>();
            foreach (IFieldSymbol f in job.GetMembers().OfType<IFieldSymbol>())
            {
                if (f.IsStatic || f.Type is not INamedTypeSymbol { Name: "ComponentLookup" or "BufferLookup", TypeArguments.Length: 1 } lookup
                    || lookup.ContainingNamespace?.ToDisplayString() != "Frent.Native" || lookup.TypeArguments[0] is ITypeParameterSymbol) continue;
                bool readOnly = f.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "Unity.Collections.ReadOnlyAttribute");
                string type = lookup.TypeArguments[0].ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                List<string> list = readOnly ? reads : writes;
                if (!list.Contains(type)) list.Add(type);
            }
            reads.RemoveAll(writes.Contains);
            return new UnityJobInfo(Reachable(compilation, job), reads.ToEquatable(), writes.ToEquatable());
        }

        public static bool Reachable(Compilation compilation, ITypeSymbol type)
        {
            if (!compilation.IsSymbolAccessibleWithin(type, compilation.Assembly)) return false;
            return type is not INamedTypeSymbol n || n.TypeArguments.All(a => Reachable(compilation, a));
        }
    }

    /// <summary>Which of Frent.Native's job interfaces a struct implements.</summary>
    internal enum UnityJobKind { Chunk, TypedChunk, ForEach, ForEachWithEntity }

    /// <summary>One job interface of one job struct.</summary>
    /// <param name="Kernel">The row loop that <see cref="ForEachKernelGenerator"/> writes for it, or empty.</param>
    internal sealed record UnityJobModel(string Job, string Namespace, string ClassName, UnityJobKind Kind, EquatableArray<string> Types, bool IsPublic, bool HasVerbs, UnityJobInfo Info, string Kernel);

    /// <summary>
    /// Makes Frent.Native's jobs plain Unity jobs, in projects that use the com.frent.native package. For every
    /// <c>IChunkJob</c>, <c>IForEach</c> and <c>IForEachWithEntity</c> struct it writes the
    /// <c>[assembly: RegisterGenericJobType(...)]</c> lines without which Burst and IL2CPP do not find the job, and gives
    /// per-entity jobs <c>job.ScheduleParallel(query)</c>, <c>Schedule</c> and <c>Run</c> without type arguments.
    /// (<see cref="JobEntityGenerator"/> does the same for <c>IJobEntity</c>.) Nothing is written outside Unity.
    /// </summary>
    [Generator(LanguageNames.CSharp)]
    public sealed class UnityJobs : IIncrementalGenerator
    {
        /// <summary>Tracking name of the parsed jobs (tests check that unrelated edits leave them cached).</summary>
        public const string TrackingName = "FrentUnityJobModels";

        internal const string Bridge = "global::Frent.Native.UnityBridge.";
        internal const string Register = "global::Unity.Jobs.RegisterGenericJobType";
        private const string N = "global::Frent.Native.";
        private const string Handle = "global::Unity.Jobs.JobHandle";

        private static readonly SymbolDisplayFormat Full = SymbolDisplayFormat.FullyQualifiedFormat;

        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            IncrementalValuesProvider<UnityJobModel> jobs = context.SyntaxProvider
                .CreateSyntaxProvider(static (node, _) => IsCandidate(node), static (ctx, ct) => Parse(ctx, ct))
                .SelectMany(static (models, _) => models)
                .WithTrackingName(TrackingName);

            // lines written by hand stay valid: the same type is not registered twice
            IncrementalValueProvider<EquatableArray<string>> registered = context.CompilationProvider.Select(static (c, _) => ForEachKernelGenerator.Target(c) == LoopTarget.Burst
                ? new EquatableArray<string>(Registered(c).Select(t => t.ToDisplayString(Full)).ToArray()) : EquatableArray<string>.Empty);

            context.RegisterSourceOutput(jobs.Collect().Combine(registered), static (spc, pair) =>
            {
                if (pair.Left.Length > 0) spc.AddSource("FrentUnityJobs.g.cs", Emit(pair.Left, new HashSet<string>(pair.Right)));
            });
        }

        /// <summary>The wrapper types this assembly registers with <c>RegisterGenericJobType</c> itself.</summary>
        internal static IEnumerable<ITypeSymbol> Registered(Compilation c)
        {
            foreach (AttributeData a in c.Assembly.GetAttributes())
                if (a.AttributeClass?.Name == "RegisterGenericJobTypeAttribute" && a.ConstructorArguments.Length == 1 && a.ConstructorArguments[0].Value is ITypeSymbol t)
                    yield return t;
        }

        private static bool IsCandidate(SyntaxNode node)
        {
            if (node is not StructDeclarationSyntax { BaseList: { } list, TypeParameterList: null }) return false;
            foreach (BaseTypeSyntax t in list.Types)
                if (JobSyntax.NameOf(t) is "IChunkJob" or "IForEach" or "IForEachWithEntity") return true;
            return false;
        }

        /// <summary>The job interface <paramref name="i"/> is, or null.</summary>
        internal static UnityJobKind? KindOf(INamedTypeSymbol i)
        {
            if (i.ContainingNamespace?.ToDisplayString() != "Frent.Native") return null;
            return i.Name switch
            {
                "IChunkJob" => i.TypeArguments.Length == 0 ? UnityJobKind.Chunk : UnityJobKind.TypedChunk,
                "IForEach" => UnityJobKind.ForEach,
                "IForEachWithEntity" => UnityJobKind.ForEachWithEntity,
                _ => null,
            };
        }

        private static ImmutableArray<UnityJobModel> Parse(GeneratorSyntaxContext ctx, CancellationToken ct)
        {
            Compilation compilation = ctx.SemanticModel.Compilation;
            if (ForEachKernelGenerator.Target(compilation) != LoopTarget.Burst || ctx.SemanticModel.GetDeclaredSymbol(ctx.Node, ct) is not INamedTypeSymbol job)
                return ImmutableArray<UnityJobModel>.Empty;
            // a job in several partial declarations is parsed once
            if (job.DeclaringSyntaxReferences.Select(r => r.GetSyntax(ct)).FirstOrDefault(IsCandidate) != ctx.Node) return ImmutableArray<UnityJobModel>.Empty;
            for (INamedTypeSymbol? c = job.ContainingType; c != null; c = c.ContainingType)
                if (c.TypeParameters.Length > 0) return ImmutableArray<UnityJobModel>.Empty;
            // a private job cannot be named here; UnityJobAnalyzer says so where it is scheduled
            if (job.IsRefLikeType || !job.IsUnmanagedType || !UnityJobInfo.Reachable(compilation, job)) return ImmutableArray<UnityJobModel>.Empty;

            var found = job.AllInterfaces.Select(i => (Interface: i, Kind: KindOf(i))).Where(x => x.Kind != null && x.Interface.TypeArguments.All(t => UnityJobInfo.Reachable(compilation, t))).ToArray();
            string className = job.Name + "Scheduling";
            for (INamedTypeSymbol? c = job.ContainingType; c != null; c = c.ContainingType) className = c.Name + "_" + className;
            UnityJobInfo info = UnityJobInfo.Of(compilation, job);
            return found.Select(x => new UnityJobModel(
                job.ToDisplayString(Full),
                job.ContainingNamespace.IsGlobalNamespace ? "" : job.ContainingNamespace.ToDisplayString(),
                className,
                x.Kind!.Value,
                new EquatableArray<string>(x.Interface.TypeArguments.Select(t => t.ToDisplayString(Full)).ToArray()),
                IsPublic(job) && x.Interface.TypeArguments.All(IsPublic),
                // with two job interfaces, job.ScheduleParallel(query) would not say which Execute to run
                found.Length == 1 && (x.Kind is UnityJobKind.ForEach or UnityJobKind.ForEachWithEntity || x.Kind == UnityJobKind.Chunk && info.HasLookups),
                info,
                x.Kind == UnityJobKind.ForEach ? ForEachKernelGenerator.BurstKernel(compilation, job, x.Interface, ct) : "")).ToImmutableArray();
        }

        private static bool IsPublic(ITypeSymbol type)
        {
            for (ITypeSymbol? t = type; t != null; t = t.ContainingType)
                if (t.DeclaredAccessibility != Accessibility.Public) return false;
            return type is not INamedTypeSymbol n || n.TypeArguments.All(IsPublic);
        }

        /// <summary>The Unity jobs a job struct can become.</summary>
        internal static IEnumerable<string> Wrappers(string job, UnityJobKind kind, IReadOnlyList<string> types)
        {
            string arguments = job + string.Concat(types.Select(t => ", " + t));
            switch (kind)
            {
                case UnityJobKind.Chunk:
                    yield return Bridge + "ChunkJobParallel<" + job + ">";
                    yield return Bridge + "ChunkJob<" + job + ">";
                    break;
                case UnityJobKind.TypedChunk:
                    yield return Bridge + "ChunkJobParallel<" + N + "ChunkRunJob<" + arguments + ">>";
                    yield return Bridge + "ChunkJob<" + N + "ChunkRunJob<" + arguments + ">>";
                    break;
                case UnityJobKind.ForEach:
                    yield return Bridge + "ForEachJob<" + arguments + ">";
                    break;
                default:
                    yield return Bridge + "ForEachWithEntityJob<" + arguments + ">";
                    break;
            }
        }

        private static string Emit(ImmutableArray<UnityJobModel> jobs, HashSet<string> registered)
        {
            var s = new StringBuilder();
            void Line(int indent, string text) => s.Append(' ', text.Length == 0 ? 0 : indent * 4).Append(text).Append('\n');

            Line(0, "// <auto-generated> Frent.Native.Generator: the project's Frent jobs as Unity jobs. Do not edit. </auto-generated>");
            Line(0, "#nullable disable");
            foreach (UnityJobModel j in jobs)
                foreach (string wrapper in Wrappers(j.Job, j.Kind, j.Types.ToArray()))
                    if (registered.Add(wrapper)) Line(0, $"[assembly: {Register}(typeof({wrapper}))]");
            EmitComponentTypes(jobs, Line);
            foreach (UnityJobModel j in jobs.Where(j => j.HasVerbs))
            {
                Line(0, "");
                int indent = 0;
                if (j.Namespace.Length > 0)
                {
                    Line(0, "namespace " + j.Namespace);
                    Line(0, "{");
                    indent = 1;
                }
                EmitVerbs(j, indent, Line);
                if (indent == 1) Line(0, "}");
            }
            return s.ToString();
        }

        /// <summary>Burst code that schedules a job looks its component types up, so they are registered when the project loads.</summary>
        private static void EmitComponentTypes(ImmutableArray<UnityJobModel> jobs, Action<int, string> line)
        {
            string[] types = jobs.SelectMany(j => j.Types.Concat(j.Info.LookupReads).Concat(j.Info.LookupWrites)).Distinct().OrderBy(t => t, StringComparer.Ordinal).ToArray();
            if (types.Length == 0) return;
            line(0, "namespace Frent.Native.Generated");
            line(0, "{");
            line(1, "[global::System.Runtime.CompilerServices.CompilerGenerated]");
            line(1, "internal static class FrentJobTypes_" + UnityLoad.Identifier(jobs[0].Job));
            line(1, "{");
            foreach (string a in UnityLoad.OnLoad) line(a[0] == '#' ? 0 : 2, a);
            line(2, "private static void Register()");
            line(2, "{");
            foreach (string t in types) line(3, $"{Bridge}FrentComponentTypes.Register<{t}>();");
            line(2, "}");
            line(1, "}");
            line(0, "}");
        }

        private static void EmitVerbs(UnityJobModel j, int indent, Action<int, string> line)
        {
            bool chunk = j.Kind == UnityJobKind.Chunk;
            string what = chunk ? "chunk" : "entity";
            line(indent, $"/// <summary>Runs <see cref=\"{j.Job}\"/> on Unity's job system, as Burst code.</summary>");
            line(indent, "[global::System.Runtime.CompilerServices.CompilerGenerated]");
            line(indent, $"{(j.IsPublic ? "public" : "internal")} static class {j.ClassName}");
            line(indent, "{");
            bool first = true;
            foreach ((string name, string mode, string summary) in new[]
            {
                ("ScheduleParallel", "Parallel", $"Schedules the job for every {what} of <paramref name=\"query\"/>, many chunks at the same time on Unity's workers."),
                ("Schedule", "SingleWorker", $"Schedules the job for every {what} of <paramref name=\"query\"/>, in order on one worker."),
                ("Run", "MainThread", $"Runs the job now on the main thread, for every {what} of <paramref name=\"query\"/>."),
            })
            {
                bool schedules = name != "Run";
                string returns = schedules ? Handle : "void", depends = schedules ? $", {Handle} dependsOn = default" : "", dependsOn = schedules ? "dependsOn" : "default";
                if (!first) line(0, "");
                first = false;
                line(indent + 1, $"/// <summary>{summary}</summary>");
                if (chunk)
                {
                    // the generic verbs of the package take any chunk job; this one also declares what the job's lookups reach
                    line(indent + 1, $"public static {returns} {name}(this {j.Job} job, {N}NativeQuery query{depends})");
                    line(indent + 2, $"=> {Bridge}NativeQueryJobExtensions.{name}(job, query, {N}ComponentAccess.FromChunkJob(query.Desc){Lookups(j.Info, "And")}{(schedules ? ", dependsOn" : "")});");
                    continue;
                }
                // the loop is named here because Burst code cannot look it up by the job's type
                (string method, string kernel) = j.Kernel.Length > 0 ? ("StartForEachKernel", j.Kernel + ", ") : ("Start" + j.Kind, "");
                string start = $"{Bridge}NativeQueryJobExtensions.{method}<{j.Job}, {kernel}{string.Join(", ", j.Types)}>(query, in job, ";
                line(indent + 1, $"public static {returns} {name}(this {j.Job} job, {N}NativeQuery query{depends})");
                line(indent + 2, $"=> {start}default({N}SystemDesc){Lookups(j.Info, "")}, {Bridge}FrentJobMode.{mode}, {dependsOn});");
                line(0, "");
                line(indent + 1, "/// <summary>The same, for a job that also reaches the types of <paramref name=\"additionalAccess\"/>.</summary>");
                line(indent + 1, $"public static {returns} {name}(this {j.Job} job, {N}NativeQuery query, in {N}SystemDesc additionalAccess{depends})");
                line(indent + 2, $"=> {start}{(j.Info.HasLookups ? $"Copy(in additionalAccess){Lookups(j.Info, "")}" : "in additionalAccess")}, {Bridge}FrentJobMode.{mode}, {dependsOn});");
            }
            if (!chunk && j.Info.HasLookups)
            {
                line(0, "");
                line(indent + 1, $"static {N}SystemDesc Copy(in {N}SystemDesc access) => access;");
            }
            line(indent, "}");
        }

        private static string Lookups(UnityJobInfo info, string prefix)
            => string.Concat(info.LookupReads.Select(t => $".{prefix}Read<{t}>()")) + string.Concat(info.LookupWrites.Select(t => $".{prefix}Write<{t}>()"));
    }
}
