using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Frent.Native.Entities.Generator
{
    internal static class UnityJobParser
    {
        public const string Ns = "Unity.Entities";
        private static readonly SymbolDisplayFormat Fq = SymbolDisplayFormat.FullyQualifiedFormat;

        public static bool IsCandidate(SyntaxNode node)
        {
            if (node is not StructDeclarationSyntax { BaseList: { } list }) return false;
            foreach (BaseTypeSyntax t in list.Types)
                if (LastName(t.Type) == "IJobEntity") return true;
            return false;
        }

        private static string? LastName(TypeSyntax type) => type switch
        {
            IdentifierNameSyntax i => i.Identifier.ValueText,
            QualifiedNameSyntax q => q.Right.Identifier.ValueText,
            AliasQualifiedNameSyntax a => a.Name.Identifier.ValueText,
            _ => null
        };

        public static UnityJobModel? Parse(GeneratorSyntaxContext ctx, CancellationToken ct)
        {
            var decl = (StructDeclarationSyntax)ctx.Node;
            if (ctx.SemanticModel.GetDeclaredSymbol(decl, ct) is not INamedTypeSymbol job) return null;
            Compilation comp = ctx.SemanticModel.Compilation;
            INamedTypeSymbol? marker = comp.GetTypeByMetadataName(Ns + ".IJobEntity");
            if (marker is null || !job.AllInterfaces.Contains(marker, SymbolEqualityComparer.Default)) return null;

            foreach (SyntaxReference r in job.DeclaringSyntaxReferences)
            {
                if (r.GetSyntax(ct) is StructDeclarationSyntax other && IsCandidate(other))
                {
                    if (other != decl) return null;
                    break;
                }
            }

            INamedTypeSymbol? beginEnd = comp.GetTypeByMetadataName(Ns + ".IJobEntityChunkBeginEnd");
            bool hasBeginEnd = beginEnd != null && job.AllInterfaces.Contains(beginEnd, SymbolEqualityComparer.Default);

            var diags = new List<DiagnosticInfo>();
            Location loc = decl.Identifier.GetLocation();
            string display = job.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);

            if (!decl.Modifiers.Any(SyntaxKind.PartialKeyword))
                diags.Add(DiagnosticInfo.Create(Diagnostics.NotPartial, loc, display));
            if (job.TypeParameters.Length > 0)
                diags.Add(DiagnosticInfo.Create(Diagnostics.GenericJob, loc, display));

            var containing = new List<ContainingTypeModel>();
            for (INamedTypeSymbol? c = job.ContainingType; c != null; c = c.ContainingType)
            {
                bool partial = c.DeclaringSyntaxReferences.Any(r => r.GetSyntax(ct) is TypeDeclarationSyntax t && t.Modifiers.Any(SyntaxKind.PartialKeyword));
                if (!partial)
                    diags.Add(DiagnosticInfo.Create(Diagnostics.ContainingNotPartial, loc, c.Name, display));
                containing.Insert(0, new ContainingTypeModel(Keyword(c), c.Name));
            }

            var withAll = new List<string>();
            var withNone = new List<string>();
            var withAbsent = new List<string>();
            var withAny = new List<string>();
            var withDisabled = new List<string>();
            var withPresent = new List<string>();
            var withChange = new List<string>();
            int options = 0;
            bool hasOptions = false;

            foreach (AttributeData a in job.GetAttributes())
            {
                string? name = a.AttributeClass?.ToDisplayString();
                if (name == Ns + ".WithOptionsAttribute")
                {
                    foreach (TypedConstant arg in a.ConstructorArguments)
                    {
                        if (arg.Kind == TypedConstantKind.Array)
                        {
                            foreach (TypedConstant v in arg.Values)
                                if (v.Value is int ov) { options |= ov; hasOptions = true; }
                        }
                        else if (arg.Value is int o)
                        {
                            options |= o;
                            hasOptions = true;
                        }
                    }
                    continue;
                }
                List<string>? target = name switch
                {
                    Ns + ".WithAllAttribute" => withAll,
                    Ns + ".WithNoneAttribute" => withNone,
                    Ns + ".WithAbsentAttribute" => withAbsent,
                    Ns + ".WithAnyAttribute" => withAny,
                    Ns + ".WithDisabledAttribute" => withDisabled,
                    Ns + ".WithPresentAttribute" => withPresent,
                    Ns + ".WithChangeFilterAttribute" => withChange,
                    _ => null
                };
                if (target == null) continue;
                foreach (TypedConstant arg in a.ConstructorArguments)
                {
                    IEnumerable<TypedConstant> vals = arg.Kind == TypedConstantKind.Array ? arg.Values : new[] { arg };
                    foreach (TypedConstant v in vals)
                    {
                        if (v.Value is ITypeSymbol ts)
                        {
                            string tn = ts.ToDisplayString(Fq);
                            if (!target.Contains(tn)) target.Add(tn);
                        }
                    }
                }
            }

            var parameters = new List<ParamModel>();
            List<IMethodSymbol> executes = job.GetMembers("Execute").OfType<IMethodSymbol>()
                .Where(m => m.MethodKind == MethodKind.Ordinary && !m.IsStatic).ToList();
            if (executes.Count != 1)
            {
                diags.Add(DiagnosticInfo.Create(Diagnostics.NoExecute, loc, display, executes.Count.ToString()));
            }
            else
            {
                IMethodSymbol exec = executes[0];
                Location execLoc = exec.Locations.FirstOrDefault() ?? loc;
                if (!exec.ReturnsVoid)
                    diags.Add(DiagnosticInfo.Create(Diagnostics.BadExecute, execLoc, display, "must return void"));
                if (exec.IsGenericMethod)
                    diags.Add(DiagnosticInfo.Create(Diagnostics.BadExecute, execLoc, display, "must not be generic"));
                ParseParameters(comp, exec, parameters, withChange, diags);
            }

            return new UnityJobModel(
                job.ContainingNamespace.IsGlobalNamespace ? "" : job.ContainingNamespace.ToDisplayString(),
                containing.ToEquatable(),
                job.Name,
                parameters.ToEquatable(),
                withAll.ToEquatable(),
                withNone.ToEquatable(),
                withAbsent.ToEquatable(),
                withAny.ToEquatable(),
                withDisabled.ToEquatable(),
                withPresent.ToEquatable(),
                withChange.ToEquatable(),
                options,
                hasOptions,
                hasBeginEnd,
                diags.ToEquatable());
        }

        private static void ParseParameters(Compilation comp, IMethodSymbol exec, List<ParamModel> parameters, List<string> withChange, List<DiagnosticInfo> diags)
        {
            INamedTypeSymbol? entitySym = comp.GetTypeByMetadataName(Ns + ".Entity");
            INamedTypeSymbol? refRoSym = comp.GetTypeByMetadataName(Ns + ".RefRO`1");
            INamedTypeSymbol? refRwSym = comp.GetTypeByMetadataName(Ns + ".RefRW`1");
            INamedTypeSymbol? enRoSym = comp.GetTypeByMetadataName(Ns + ".EnabledRefRO`1");
            INamedTypeSymbol? enRwSym = comp.GetTypeByMetadataName(Ns + ".EnabledRefRW`1");
            INamedTypeSymbol? bufSym = comp.GetTypeByMetadataName(Ns + ".DynamicBuffer`1");
            INamedTypeSymbol? sharedSym = comp.GetTypeByMetadataName(Ns + ".ISharedComponentData");

            var handleByKey = new Dictionary<string, int>();
            int nextSlot = 0;

            int SlotFor(string key)
            {
                if (!handleByKey.TryGetValue(key, out int slot))
                {
                    slot = nextSlot++;
                    handleByKey[key] = slot;
                }
                return slot;
            }

            foreach (IParameterSymbol p in exec.Parameters)
            {
                Location ploc = p.Locations.FirstOrDefault() ?? exec.Locations.First();
                string typeDisplay = p.Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
                PassKind pass = p.RefKind switch
                {
                    RefKind.Ref => PassKind.Ref,
                    RefKind.In => PassKind.In,
                    RefKind.None => PassKind.Value,
                    _ => (PassKind)(-1)
                };
                if ((int)pass < 0)
                {
                    diags.Add(DiagnosticInfo.Create(Diagnostics.UnsupportedParam, ploc, p.Name, typeDisplay, "'out' not supported"));
                    continue;
                }

                ParamKind? idxKind = null;
                bool paramChange = false;
                foreach (AttributeData a in p.GetAttributes())
                {
                    switch (a.AttributeClass?.ToDisplayString())
                    {
                        case Ns + ".ChunkIndexInQueryAttribute": idxKind = ParamKind.ChunkIndexInQuery; break;
                        case Ns + ".EntityIndexInChunkAttribute": idxKind = ParamKind.EntityIndexInChunk; break;
                        case Ns + ".EntityIndexInQueryAttribute": idxKind = ParamKind.EntityIndexInQuery; break;
                        case Ns + ".WithChangeFilterAttribute": paramChange = true; break;
                    }
                }
                if (idxKind is ParamKind ik)
                {
                    parameters.Add(new ParamModel(ik, PassKind.Value, "int", -1, false));
                    continue;
                }
                if (entitySym != null && SymbolEqualityComparer.Default.Equals(p.Type, entitySym))
                {
                    parameters.Add(new ParamModel(ParamKind.Entity, pass, "global::Unity.Entities.Entity", -1, false));
                    continue;
                }
                if (p.Type is INamedTypeSymbol { IsGenericType: true } named)
                {
                    ITypeSymbol arg = named.TypeArguments[0];
                    string argFq = arg.ToDisplayString(Fq);
                    if (refRoSym != null && SymbolEqualityComparer.Default.Equals(named.OriginalDefinition, refRoSym))
                    {
                        if (paramChange && !withChange.Contains(argFq)) withChange.Add(argFq);
                        parameters.Add(new ParamModel(ParamKind.RefRO, pass, argFq, SlotFor("C:" + argFq), paramChange));
                        continue;
                    }
                    if (refRwSym != null && SymbolEqualityComparer.Default.Equals(named.OriginalDefinition, refRwSym))
                    {
                        if (paramChange && !withChange.Contains(argFq)) withChange.Add(argFq);
                        parameters.Add(new ParamModel(ParamKind.RefRW, pass, argFq, SlotFor("C:" + argFq), paramChange));
                        continue;
                    }
                    if (enRoSym != null && SymbolEqualityComparer.Default.Equals(named.OriginalDefinition, enRoSym))
                    {
                        if (paramChange && !withChange.Contains(argFq)) withChange.Add(argFq);
                        parameters.Add(new ParamModel(ParamKind.EnabledRefRO, pass, argFq, SlotFor("C:" + argFq), paramChange));
                        continue;
                    }
                    if (enRwSym != null && SymbolEqualityComparer.Default.Equals(named.OriginalDefinition, enRwSym))
                    {
                        if (paramChange && !withChange.Contains(argFq)) withChange.Add(argFq);
                        parameters.Add(new ParamModel(ParamKind.EnabledRefRW, pass, argFq, SlotFor("C:" + argFq), paramChange));
                        continue;
                    }
                    if (bufSym != null && SymbolEqualityComparer.Default.Equals(named.OriginalDefinition, bufSym))
                    {
                        if (paramChange && !withChange.Contains(argFq)) withChange.Add(argFq);
                        parameters.Add(new ParamModel(ParamKind.Buffer, pass, argFq, SlotFor("B:" + argFq), paramChange));
                        continue;
                    }
                }
                if (sharedSym != null && p.Type.AllInterfaces.Contains(sharedSym, SymbolEqualityComparer.Default))
                {
                    string shFq = p.Type.ToDisplayString(Fq);
                    parameters.Add(new ParamModel(ParamKind.SharedComponent, pass, shFq, SlotFor("S:" + shFq), false));
                    continue;
                }
                if (p.Type.IsUnmanagedType && p.Type.IsValueType)
                {
                    string cFq = p.Type.ToDisplayString(Fq);
                    if (paramChange && !withChange.Contains(cFq)) withChange.Add(cFq);
                    parameters.Add(new ParamModel(ParamKind.Component, pass, cFq, SlotFor("C:" + cFq), paramChange));
                    continue;
                }
                diags.Add(DiagnosticInfo.Create(Diagnostics.UnsupportedParam, ploc, p.Name, typeDisplay, "type must be an unmanaged component"));
            }
        }

        private static string Keyword(INamedTypeSymbol c)
        {
            string kind = c.TypeKind switch
            {
                TypeKind.Struct => c.IsRecord ? "record struct" : "struct",
                TypeKind.Interface => "interface",
                _ => c.IsRecord ? "record" : "class"
            };
            return (c.IsStatic ? "static " : "") + "partial " + kind;
        }
    }
}
