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
    /// <summary>
    /// Writes what has to happen when a Unity project loads, so that its Burst code can use Frent on the main thread too.
    /// Burst code can look a component type up, but only managed code can register one, so every type that the project's
    /// code names in a call to Frent.Native is registered up front. And a <c>FrentSystemGroup</c> can only call a system's
    /// <c>[BurstCompile]</c> <c>OnUpdate</c> as Burst code through a static method, which is written here.
    /// Nothing is written outside Unity.
    /// </summary>
    [Generator(LanguageNames.CSharp)]
    public sealed class UnityLoad : IIncrementalGenerator
    {
        /// <summary>Tracking name of the component types found (tests check that unrelated edits leave them cached).</summary>
        public const string TrackingName = "FrentUnityComponentTypes";

        private static readonly SymbolDisplayFormat Full = SymbolDisplayFormat.FullyQualifiedFormat;

        // one of these is in the name of every method of Frent.Native that takes a component type as its type argument
        private static readonly string[] s_words = { "Component", "Buffer", "Singleton", "Shared", "CreateEntity", "Query", "ForEach", "Read", "Write" };

        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            IncrementalValuesProvider<string> types = context.SyntaxProvider
                .CreateSyntaxProvider(static (node, _) => NamesComponents(node), static (ctx, ct) => ParseTypes(ctx, ct))
                .SelectMany(static (found, _) => found)
                .WithTrackingName(TrackingName);
            IncrementalValuesProvider<string> systems = context.SyntaxProvider
                .CreateSyntaxProvider(static (node, _) => node is StructDeclarationSyntax { BaseList: { } list, TypeParameterList: null } && list.Types.Any(t => JobSyntax.NameOf(t) == "IFrentJobSystem"),
                    static (ctx, ct) => ParseSystem(ctx, ct))
                .Where(static s => s != null)!;
            IncrementalValueProvider<string> assembly = context.CompilationProvider.Select(static (c, _) => c.AssemblyName ?? "");

            context.RegisterSourceOutput(types.Collect().Combine(systems.Collect()).Combine(assembly), static (spc, x) =>
            {
                string[] registrations = x.Left.Left.Distinct().OrderBy(t => t, StringComparer.Ordinal).ToArray();
                string[] updates = x.Left.Right.Distinct().OrderBy(t => t, StringComparer.Ordinal).ToArray();
                if (registrations.Length + updates.Length > 0) spc.AddSource("FrentUnityLoad.g.cs", Emit(registrations, updates, x.Right));
            });
        }

        /// <summary>The attributes that make Unity call a static method when a project's code is loaded, in the Editor and in a player.</summary>
        internal static readonly string[] OnLoad =
        {
            "#if UNITY_EDITOR",
            "[global::UnityEditor.InitializeOnLoadMethod]",
            "#endif",
            "[global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]",
        };

        internal static string Identifier(string name) => new string(name.Replace("global::", "").Select(ch => char.IsLetterOrDigit(ch) ? ch : '_').ToArray());

        /// <summary>A guess from the text alone: <c>x.AddComponent(...)</c>, <c>ComponentType&lt;T&gt;.Value</c> and the like.</summary>
        private static bool NamesComponents(SyntaxNode node)
        {
            string? name = node switch
            {
                InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax m } => m.Name.Identifier.ValueText,
                MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Value" } v => v.Expression switch
                {
                    GenericNameSyntax g => g.Identifier.ValueText,
                    MemberAccessExpressionSyntax { Name: GenericNameSyntax g } => g.Identifier.ValueText,
                    _ => null,
                },
                _ => null,
            };
            return name != null && (s_words.Any(name.Contains) || name.StartsWith("With", StringComparison.Ordinal));
        }

        private static ImmutableArray<string> ParseTypes(GeneratorSyntaxContext ctx, CancellationToken ct)
        {
            ISymbol? symbol = ctx.SemanticModel.GetSymbolInfo(ctx.Node, ct).Symbol;
            Compilation compilation = ctx.SemanticModel.Compilation;
            if (symbol?.ContainingNamespace?.ToDisplayString() is not ("Frent.Native" or "Frent.Native.UnityBridge") || !InUnity(compilation)) return ImmutableArray<string>.Empty;
            (ImmutableArray<ITypeSymbol> arguments, ImmutableArray<ITypeParameterSymbol> parameters) = symbol is IMethodSymbol method
                ? (method.TypeArguments, method.TypeParameters) : (symbol.ContainingType.TypeArguments, symbol.ContainingType.TypeParameters);
            string name = symbol is IMethodSymbol ? symbol.Name : symbol.ContainingType.Name;
            string kind = name.Contains("Shared") ? "Shared" : name.Contains("ChunkComponent") ? "Chunk" : "";
            return arguments
                .Where((t, i) => parameters[i].ConstraintTypes.IsEmpty // a job's parameter asks for an interface
                    && t is { IsUnmanagedType: true, TypeKind: TypeKind.Struct } && !HasTypeParameter(t) && UnityJobInfo.Reachable(compilation, t))
                .Select(t => kind + "<" + t.ToDisplayString(Full) + ">").ToImmutableArray();
        }

        /// <summary>Registering a type needs no unsafe code, unlike everything else that is written for Unity.</summary>
        private static bool InUnity(Compilation c) => c.GetTypeByMetadataName("Frent.Native.UnityBridge.FrentComponentTypes") != null && c.AssemblyName != "Frent.Native.Unity";

        private static bool HasTypeParameter(ITypeSymbol type)
        {
            for (ITypeSymbol? t = type; t != null; t = t.ContainingType)
                if (t is ITypeParameterSymbol || t is INamedTypeSymbol n && n.TypeArguments.Any(HasTypeParameter)) return true;
            return false;
        }

        /// <summary>The system's name when a group can run its OnUpdate as Burst code.</summary>
        private static string? ParseSystem(GeneratorSyntaxContext ctx, CancellationToken ct)
        {
            Compilation compilation = ctx.SemanticModel.Compilation;
            if (ForEachKernelGenerator.Target(compilation) != LoopTarget.Burst || ctx.SemanticModel.GetDeclaredSymbol(ctx.Node, ct) is not INamedTypeSymbol system) return null;
            INamedTypeSymbol? contract = system.AllInterfaces.FirstOrDefault(i => i.ToDisplayString() == "Frent.Native.UnityBridge.IFrentJobSystem");
            if (contract is null || !system.IsUnmanagedType || HasTypeParameter(system) || !UnityJobInfo.Reachable(compilation, system)) return null;
            return system.FindImplementationForInterfaceMember(contract.GetMembers("OnUpdate")[0]) is IMethodSymbol { MethodKind: MethodKind.Ordinary } update
                && update.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "Unity.Burst.BurstCompileAttribute") ? system.ToDisplayString(Full) : null;
        }

        private static string Emit(string[] types, string[] systems, string assembly)
        {
            const string bridge = UnityJobs.Bridge;
            var s = new StringBuilder();
            void Line(int indent, string text) => s.Append(' ', text.StartsWith("#", StringComparison.Ordinal) ? 0 : indent * 4).Append(text).Append('\n');

            Line(0, "// <auto-generated> Frent.Native.Generator: what Burst code needs before it runs. Do not edit. </auto-generated>");
            Line(0, "#nullable disable");
            Line(0, "#pragma warning disable");
            Line(0, "namespace Frent.Native.Generated");
            Line(0, "{");
            Line(1, "[global::System.Runtime.CompilerServices.CompilerGenerated]");
            Line(1, "[global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]");
            if (systems.Length > 0) Line(1, "[global::Unity.Burst.BurstCompile]");
            Line(1, "internal static " + (systems.Length > 0 ? "unsafe " : "") + "class FrentLoad_" + Identifier(assembly));
            Line(1, "{");
            foreach (string a in OnLoad) Line(2, a);
            Line(2, "private static void Register()");
            Line(2, "{");
            foreach (string t in types) Line(3, $"{bridge}FrentComponentTypes.Register{t}();");
            for (int i = 0; i < systems.Length; i++) Line(3, $"{bridge}FrentBurstSystems.Register<{systems[i]}>(Update{i});");
            Line(2, "}");
            for (int i = 0; i < systems.Length; i++)
            {
                Line(0, "");
                Line(2, "// " + systems[i].Replace("global::", ""));
                Line(2, "[global::Unity.Burst.BurstCompile]");
                Line(2, $"[global::AOT.MonoPInvokeCallback(typeof({bridge}FrentSystemUpdate))]");
                Line(2, $"internal static void Update{i}(void* system, {bridge}FrentSystemContext* context, global::Unity.Jobs.JobHandle* jobs)");
                Line(3, $"=> *jobs = (({systems[i]}*)system)->OnUpdate(ref *context);");
            }
            Line(1, "}");
            Line(0, "}");
            return s.ToString();
        }
    }
}
