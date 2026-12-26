using Microsoft.CodeAnalysis;

namespace Frent.Native.Entities.Generator
{
    [Generator(LanguageNames.CSharp)]
    public sealed class UnityJobEntityGenerator : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            IncrementalValuesProvider<UnityJobModel> jobs = context.SyntaxProvider
                .CreateSyntaxProvider(static (node, _) => UnityJobParser.IsCandidate(node), static (ctx, ct) => UnityJobParser.Parse(ctx, ct))
                .Where(static m => m is not null)!;

            context.RegisterSourceOutput(jobs, static (spc, m) =>
            {
                foreach (DiagnosticInfo d in m.Diagnostics) spc.ReportDiagnostic(d.ToDiagnostic());
                if (m.HasErrors) return;
                spc.AddSource(UnityJobEmitter.HintName(m), UnityJobEmitter.Emit(m));
            });
        }
    }
}
