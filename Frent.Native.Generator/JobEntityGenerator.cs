using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Frent.Native.Generator
{
    /// <summary>
    /// Finds <c>partial struct X : IJobEntity</c> declarations and writes their chunk loop, Run, ScheduleParallel, Prepare,
    /// GetQueryDesc, CreateQuery and GetSystemDesc (see <see cref="JobEmitter"/>).
    /// </summary>
    [Generator(LanguageNames.CSharp)]
    public sealed class JobEntityGenerator : IIncrementalGenerator
    {
        /// <summary>Tracking name of the parsed job models (tests check that unrelated edits leave them cached).</summary>
        public const string TrackingName = "FrentJobEntityModels";

        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            var host = context.CompilationProvider.Select(static (c, _) => c.AssemblyName == "Frent.Entities");
            context.RegisterSourceOutput(host, static (spc, enabled) =>
            {
                if (enabled) spc.AddSource("SystemAPI.Query.g.cs", QueryEmitter.Emit());
            });

            IncrementalValuesProvider<JobModel> jobs = context.SyntaxProvider
                .CreateSyntaxProvider(static (node, _) => JobParser.IsCandidate(node), static (ctx, ct) => JobParser.Parse(ctx, ct))
                .Where(static m => m is not null)
                .WithTrackingName(TrackingName)!;

            IncrementalValueProvider<bool> allowUnsafe = context.CompilationProvider
                .Select(static (c, _) => c.Options is CSharpCompilationOptions { AllowUnsafe: true });

            context.RegisterSourceOutput(jobs.Combine(allowUnsafe), static (spc, pair) =>
            {
                JobModel m = pair.Left;
                foreach (DiagnosticInfo d in m.Diagnostics) spc.ReportDiagnostic(d.ToDiagnostic());
                if (!pair.Right && m.UnsafeDiagnostic is { } u)
                {
                    spc.ReportDiagnostic(u.ToDiagnostic());
                    return;
                }
                if (m.HasErrors) return;
                spc.AddSource(JobEmitter.HintName(m), JobEmitter.Emit(m));
            });
        }
    }
}
