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
    /// Unity's job system: calls that use .NET threads, jobs that Unity cannot find, and job code that reads a managed
    /// static. Silent everywhere else.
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

        public static readonly DiagnosticDescriptor StaticInJob = new("FNU003",
            "Burst cannot read a component type inside a job",
            "'{0}' reads a managed static, which Burst code cannot: read ComponentType<{1}>.Value on the main thread, store it in a field of the job and {2}",
            Category, DiagnosticSeverity.Warning, isEnabledByDefault: true);

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(DotNetThreads, Unregistered, StaticInJob);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterCompilationStartAction(static start =>
            {
                if (ForEachKernelGenerator.Target(start.Compilation) != LoopTarget.Burst || start.Compilation.AssemblyName == "Frent.Native.Unity") return;
                var registered = new Lazy<HashSet<string>>(() => new HashSet<string>(UnityJobs.Registered(start.Compilation).Select(t => t.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat))));
                start.RegisterOperationAction(c => Invocation(c, registered), OperationKind.Invocation);
                start.RegisterOperationAction(PropertyRead, OperationKind.PropertyReference);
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
                else if (method.ContainingType.Name == "ParallelWriter" && method.TypeArguments.Length == 1 && !method.Parameters.Any(p => p.Type.Name == "ComponentType") && InsideJob(c.ContainingSymbol))
                    c.ReportDiagnostic(Diagnostic.Create(StaticInJob, call.Syntax.GetLocation(), $"{method.Name}<{method.TypeArguments[0].Name}>", method.TypeArguments[0].Name, $"pass it to {method.Name}"));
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

        private static void PropertyRead(OperationAnalysisContext c)
        {
            IPropertySymbol property = ((IPropertyReferenceOperation)c.Operation).Property;
            if (property.Name != "Value" || !property.IsStatic || property.ContainingType is not { TypeArguments.Length: 1, Name: "ComponentType" or "SharedComponentType" or "ChunkComponentType" } type
                || type.ContainingNamespace?.ToDisplayString() != "Frent.Native" || !InsideJob(c.ContainingSymbol)) return;
            c.ReportDiagnostic(Diagnostic.Create(StaticInJob, c.Operation.Syntax.GetLocation(), $"{type.Name}<{type.TypeArguments[0].Name}>.Value", type.TypeArguments[0].Name, "use the field"));
        }

        /// <summary>True in the Execute method of a job struct, Frent's or Unity's.</summary>
        private static bool InsideJob(ISymbol symbol)
        {
            if (symbol is not IMethodSymbol { Name: "Execute", IsStatic: false } method || method.ContainingType is not { TypeKind: TypeKind.Struct } type) return false;
            foreach (INamedTypeSymbol i in type.AllInterfaces)
            {
                string? ns = i.ContainingNamespace?.ToDisplayString();
                if (ns == "Frent.Native" && i.Name is "IChunkJob" or "IForEach" or "IForEachWithEntity" or "IJobEntity") return true;
                if (ns == "Unity.Jobs" && i.Name.StartsWith("IJob", StringComparison.Ordinal)) return true;
            }
            return false;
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
