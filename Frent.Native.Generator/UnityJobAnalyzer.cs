using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Frent.Native.Generator
{
    /// <summary>
    /// Points out, in projects that use the com.frent.native package, code that compiles but would not run as Burst code on
    /// Unity's job system: calls that use .NET threads, and jobs that Unity cannot find. Silent everywhere else.
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class UnityJobAnalyzer : DiagnosticAnalyzer
    {
        private const string Category = "Frent.Native.Unity";

        public static readonly DiagnosticDescriptor DotNetThreads = new("FNU001",
            "This call uses .NET threads, not Unity's job system",
            "'{0}' runs on .NET threads: Burst does not compile the work, and Unity's Profiler and job safety checks do not see it. In Unity use {1}.",
            Category, DiagnosticSeverity.Warning, isEnabledByDefault: true);

        public static readonly DiagnosticDescriptor Unregistered = new("FNU002",
            "Unity cannot find this job",
            "Unity's job system and Burst cannot find '{0}': {1}",
            Category, DiagnosticSeverity.Warning, isEnabledByDefault: true);

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(DotNetThreads, Unregistered);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterCompilationStartAction(static start =>
            {
                if (ForEachKernelGenerator.Target(start.Compilation) != LoopTarget.Burst || start.Compilation.AssemblyName == "Frent.Native.Unity") return;
                var registered = new Lazy<HashSet<string>>(() => new HashSet<string>(UnityJobs.Registered(start.Compilation).Select(t => t.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat))));
                start.RegisterOperationAction(c => Invocation(c, registered), OperationKind.Invocation);
            });
        }

        private static void Invocation(OperationAnalysisContext c, Lazy<HashSet<string>> registered)
        {
            var call = (IInvocationOperation)c.Operation;
            IMethodSymbol method = call.TargetMethod;
            string? ns = method.ContainingNamespace?.ToDisplayString();
            if (ns == "Frent.Native")
            {
                if (Replacement(method) is { } instead)
                    c.ReportDiagnostic(Diagnostic.Create(DotNetThreads, call.Syntax.GetLocation(), method.ContainingType.Name + "." + method.Name, instead));
            }
            else if (ns == "Frent.Native.UnityBridge" && method.TypeArguments.Length > 0)
            {
                CheckRegistered(c, call, method, registered);
            }
        }

        /// <summary>What to write in Unity instead of a call that uses .NET threads; null when it uses none.</summary>
        private static string? Replacement(IMethodSymbol method)
        {
            const string job = "job.ScheduleParallel(query, dependsOn)";
            switch (method.ContainingType.Name)
            {
                case "NativeQuery":
                    return method.Name.StartsWith("Schedule", StringComparison.Ordinal) ? job : null;
                case "NativeWorld":
                    return method.Name == "ScheduleParallelFor" ? "an IJobParallelFor, and world.AddDependency(access, handle) so that the world knows it" : null;
                case "NativeJobs":
                    return method.Name is "Schedule" or "ParallelFor" ? "an IJobParallelFor" : null;
                case "SystemScheduler":
                    return method.Name is "Run" or "Schedule" ? "a FrentSystemGroup" : null;
                case "SystemPipeline":
                    return method.Name == "Update" ? "a FrentSystemGroup" : null;
                default:
                    return null;
            }
        }

        private static void CheckRegistered(OperationAnalysisContext c, IInvocationOperation call, IMethodSymbol method, Lazy<HashSet<string>> registered)
        {
            // the job is the first type argument of every schedule call
            if (method.TypeParameters[0].Name != "TJob" || method.TypeArguments[0] is not INamedTypeSymbol job) return;
            for (INamedTypeSymbol? t = job; t != null; t = t.ContainingType)
                if (t.TypeArguments.Any(a => a is ITypeParameterSymbol)) return; // registered where the type argument is known
            INamedTypeSymbol? loop = job.AllInterfaces.FirstOrDefault(i => UnityJobs.KindOf(i) != null);
            if (loop is null) return;

            string name = job.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
            Compilation compilation = c.Compilation;
            if (!UnityJobInfo.Reachable(compilation, job))
            {
                c.ReportDiagnostic(Diagnostic.Create(Unregistered, call.Syntax.GetLocation(), name, "it is private. Declare it internal or public."));
                return;
            }
            bool generic = false;
            for (INamedTypeSymbol? t = job; t != null; t = t.ContainingType) generic |= t.TypeArguments.Length > 0;
            bool here = SymbolEqualityComparer.Default.Equals(job.ContainingAssembly, compilation.Assembly);
            if (!generic && here) return; // the generator wrote its lines

            string full = job.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            string[] wrappers = UnityJobs.Wrappers(full, UnityJobs.KindOf(loop)!.Value, loop.TypeArguments.Select(t => t.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)).ToArray()).ToArray();
            if (wrappers.Any(registered.Value.Contains)) return;
            if (!generic && job.ContainingAssembly.GetAttributes().Any(a => a.AttributeClass?.Name == "RegisterGenericJobTypeAttribute")) return; // its own assembly registered its jobs
            string plain = (wrappers[method.Name is "Schedule" or "Run" or "RunByRef" && wrappers.Length > 1 ? 1 : 0]).Replace("global::Frent.Native.UnityBridge.", "").Replace("global::Frent.Native.", "").Replace("global::", "");
            c.ReportDiagnostic(Diagnostic.Create(Unregistered, call.Syntax.GetLocation(), name,
                (generic ? "it is generic, so its assembly cannot list every version of it." : "its assembly does not register it.") + $" Add [assembly: RegisterGenericJobType(typeof({plain}))]."));
        }
    }
}
