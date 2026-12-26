using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Frent.Native.Generator
{
    /// <summary>Turns an IJobEntity struct declaration into a <see cref="JobModel"/> (semantic checks and diagnostics).</summary>
    internal static class JobParser
    {
        public const string Ns = "Frent.Native";
        public const string IJobEntityName = Ns + ".IJobEntity";
        private const string EntityName = Ns + ".Entity";
        private const string DynamicBufferName = Ns + ".DynamicBuffer`1";
        private const string BufferElementName = Ns + ".IBufferElementData";

        private static readonly SymbolDisplayFormat TypeFormat = SymbolDisplayFormat.FullyQualifiedFormat;

        /// <summary>Syntax filter: a struct whose base list names something called IJobEntity.</summary>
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
            _ => null,
        };

        public static JobModel? Parse(GeneratorSyntaxContext ctx, CancellationToken ct)
        {
            var decl = (StructDeclarationSyntax)ctx.Node;
            if (ctx.SemanticModel.GetDeclaredSymbol(decl, ct) is not INamedTypeSymbol job) return null;
            Compilation compilation = ctx.SemanticModel.Compilation;
            INamedTypeSymbol? marker = compilation.GetTypeByMetadataName(IJobEntityName);
            if (marker is null || !job.AllInterfaces.Contains(marker, SymbolEqualityComparer.Default)) return null;

            // A job split over several partial declarations is parsed once, from the first one that names IJobEntity.
            foreach (SyntaxReference r in job.DeclaringSyntaxReferences)
            {
                if (r.GetSyntax(ct) is StructDeclarationSyntax other && IsCandidate(other))
                {
                    if (other != decl) return null;
                    break;
                }
            }

            var diags = new List<DiagnosticInfo>();
            Location nameLoc = decl.Identifier.GetLocation();
            string display = job.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);

            if (!decl.Modifiers.Any(SyntaxKind.PartialKeyword))
                diags.Add(DiagnosticInfo.Create(Diagnostics.NotPartial, nameLoc, display));
            if (job.IsReadOnly || job.IsRefLikeType)
                diags.Add(DiagnosticInfo.Create(Diagnostics.ReadonlyOrRefStruct, nameLoc, display));
            if (job.TypeParameters.Length > 0)
                diags.Add(DiagnosticInfo.Create(Diagnostics.GenericJob, nameLoc, display, "is generic"));

            // enclosing types
            var containing = new List<ContainingTypeModel>();
            for (INamedTypeSymbol? c = job.ContainingType; c != null; c = c.ContainingType)
            {
                if (c.TypeParameters.Length > 0)
                    diags.Add(DiagnosticInfo.Create(Diagnostics.GenericJob, nameLoc, display,
                        "is nested inside generic type '" + c.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat) + "'"));
                bool partial = c.DeclaringSyntaxReferences.Any(r => r.GetSyntax(ct) is TypeDeclarationSyntax t && t.Modifiers.Any(SyntaxKind.PartialKeyword));
                if (!partial)
                    diags.Add(DiagnosticInfo.Create(Diagnostics.ContainingNotPartial, nameLoc, c.Name, display));
                containing.Insert(0, new ContainingTypeModel(Keyword(c), c.Name));
            }

            // fields (Burst warning only)
            foreach (IFieldSymbol f in job.GetMembers().OfType<IFieldSymbol>())
            {
                if (f.IsStatic || f.IsConst || f.Type.IsUnmanagedType) continue;
                diags.Add(DiagnosticInfo.Create(Diagnostics.ManagedField, f.Locations.FirstOrDefault() ?? nameLoc,
                    f.Name, display, f.Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
            }

            // query attributes
            var withAll = new List<string>();
            var withNone = new List<string>();
            var withAny = new List<string>();
            var withDisabled = new List<string>();
            var withPresent = new List<string>();
            int options = 0;
            bool hasOptions = false;
            foreach (AttributeData a in job.GetAttributes())
            {
                string? name = a.AttributeClass?.ToDisplayString();
                List<string>? target = name switch
                {
                    Ns + ".WithAllAttribute" => withAll,
                    Ns + ".WithNoneAttribute" => withNone,
                    Ns + ".WithAnyAttribute" => withAny,
                    Ns + ".WithDisabledAttribute" => withDisabled,
                    Ns + ".WithPresentAttribute" => withPresent,
                    _ => null,
                };
                Location attrLoc = a.ApplicationSyntaxReference?.GetSyntax(ct).GetLocation() ?? nameLoc;
                if (name == Ns + ".WithOptionsAttribute")
                {
                    if (a.ConstructorArguments.Length == 1 && a.ConstructorArguments[0].Value is int o)
                    {
                        options |= o;
                        hasOptions = true;
                    }
                    continue;
                }
                if (target is null) continue;
                string shortName = a.AttributeClass!.Name.Substring(0, a.AttributeClass.Name.Length - "Attribute".Length);
                foreach (TypedConstant arg in a.ConstructorArguments)
                {
                    IEnumerable<TypedConstant> values = arg.Kind == TypedConstantKind.Array ? arg.Values : new[] { arg };
                    foreach (TypedConstant v in values)
                    {
                        if (v.Value is not ITypeSymbol t || !IsComponentType(t))
                        {
                            diags.Add(DiagnosticInfo.Create(Diagnostics.BadAttributeType, attrLoc, shortName,
                                (v.Value as ITypeSymbol)?.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat) ?? "null"));
                            continue;
                        }
                        string tn = t.ToDisplayString(TypeFormat);
                        if (!target.Contains(tn)) target.Add(tn);
                    }
                }
            }

            // Execute
            var parameters = new List<ParamModel>();
            List<IMethodSymbol> executes = job.GetMembers("Execute").OfType<IMethodSymbol>()
                .Where(m => m.MethodKind == MethodKind.Ordinary && !m.IsStatic).ToList();
            if (executes.Count != 1)
            {
                diags.Add(DiagnosticInfo.Create(Diagnostics.NoExecute, nameLoc, display, executes.Count.ToString()));
            }
            else
            {
                IMethodSymbol exec = executes[0];
                Location execLoc = exec.Locations.FirstOrDefault() ?? nameLoc;
                if (!exec.ReturnsVoid)
                    diags.Add(DiagnosticInfo.Create(Diagnostics.BadExecute, execLoc, display, "must return void"));
                if (exec.IsGenericMethod)
                    diags.Add(DiagnosticInfo.Create(Diagnostics.BadExecute, execLoc, display, "must not be generic"));
                if (exec.Parameters.Length == 0)
                    diags.Add(DiagnosticInfo.Create(Diagnostics.BadExecute, execLoc, display, "must take at least one parameter"));
                ParseParameters(compilation, exec, parameters, diags, withNone, withAny, withDisabled, withPresent);
            }

            string[] vectorLoop = System.Array.Empty<string>();
            LoopTarget loops = ForEachKernelGenerator.Target(compilation);
            bool unity = loops == LoopTarget.Burst;
            if (diags.Count == 0 && loops != LoopTarget.None) vectorLoop = VectorLoop(compilation, loops, executes[0], parameters, ct);

            // QueryDesc capacity
            var all = new HashSet<string>(withAll);
            foreach (ParamModel p in parameters)
                if (p.HasColumn && !withDisabled.Contains(p.TypeName) && !withPresent.Contains(p.TypeName)) all.Add(p.TypeName);
            CheckCount(all.Count, "All", display, nameLoc, diags);
            CheckCount(withNone.Count, "None", display, nameLoc, diags);
            CheckCount(withAny.Count, "Any", display, nameLoc, diags);
            CheckCount(withDisabled.Count, "Disabled", display, nameLoc, diags);
            CheckCount(withPresent.Count, "Present", display, nameLoc, diags);

            if (unity && !diags.Any(d => Diagnostics.ById(d.Id).DefaultSeverity == DiagnosticSeverity.Error) && !UnityJobInfo.Reachable(compilation, job))
                diags.Add(DiagnosticInfo.Create(Diagnostics.UnityCannotReachJob, nameLoc, display));

            DiagnosticInfo? unsafeDiag = DiagnosticInfo.Create(Diagnostics.UnsafeRequired, nameLoc, display);

            return new JobModel(
                job.ContainingNamespace.IsGlobalNamespace ? "" : job.ContainingNamespace.ToDisplayString(),
                containing.ToEquatable(),
                job.Name,
                job.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                parameters.ToEquatable(),
                withAll.ToEquatable(), withNone.ToEquatable(), withAny.ToEquatable(), withDisabled.ToEquatable(), withPresent.ToEquatable(),
                options, hasOptions,
                diags.ToEquatable(),
                unsafeDiag,
                new EquatableArray<string>(vectorLoop),
                unity,
                unity ? UnityJobInfo.Of(compilation, job) : UnityJobInfo.None);
        }

        private static string[] VectorLoop(Compilation compilation, LoopTarget target, IMethodSymbol execute, List<ParamModel> parameters, CancellationToken ct)
        {
            var columns = new List<IParameterSymbol>();
            for (int i = 0; i < parameters.Count; i++)
                if (parameters[i].Kind == ParamKind.Component) columns.Add(execute.Parameters[i]);
            if (columns.Count == 0) return System.Array.Empty<string>();
            try
            {
                LaneProgram program = LaneEvaluator.Evaluate(compilation, execute, columns, insideJob: true, target == LoopTarget.Burst, ct);
                string[] types = columns.Select(c => c.Type.ToDisplayString(TypeFormat)).ToArray();
                if (target == LoopTarget.DotNet) return LaneEmitter.Emit(program, types);
                return program.StopsBurst ? LaneEmitter.EmitBurst(program, types) : System.Array.Empty<string>();
            }
            catch (NotVectorizable)
            {
                return System.Array.Empty<string>();
            }
        }

        private static void CheckCount(int n, string list, string display, Location loc, List<DiagnosticInfo> diags)
        {
            if (n > 16) diags.Add(DiagnosticInfo.Create(Diagnostics.TooManyTypes, loc, display, n.ToString(), list));
        }

        private static void ParseParameters(Compilation compilation, IMethodSymbol exec, List<ParamModel> parameters, List<DiagnosticInfo> diags,
            List<string> withNone, List<string> withAny, List<string> withDisabled, List<string> withPresent)
        {
            INamedTypeSymbol? entity = compilation.GetTypeByMetadataName(EntityName);
            INamedTypeSymbol? buffer = compilation.GetTypeByMetadataName(DynamicBufferName);
            INamedTypeSymbol? bufferElement = compilation.GetTypeByMetadataName(BufferElementName);
            var seen = new HashSet<string>();
            int slot = 0;

            foreach (IParameterSymbol p in exec.Parameters)
            {
                Location loc = p.Locations.FirstOrDefault() ?? exec.Locations.First();
                string typeDisplay = p.Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
                PassKind pass = p.RefKind switch
                {
                    RefKind.Ref => PassKind.Ref,
                    RefKind.In => PassKind.In,
                    RefKind.None => PassKind.Value,
                    _ => (PassKind)(-1),
                };
                if ((int)pass < 0)
                {
                    diags.Add(DiagnosticInfo.Create(Diagnostics.UnsupportedParameter, loc, p.Name, typeDisplay, "'out' parameters are not supported"));
                    continue;
                }
                if (p.IsParams)
                {
                    diags.Add(DiagnosticInfo.Create(Diagnostics.UnsupportedParameter, loc, p.Name, typeDisplay, "'params' parameters are not supported"));
                    continue;
                }

                // [EntityIndexInQuery] / [ChunkIndexInQuery] / [EntityIndexInChunk] int
                ParamKind? indexKind = null;
                foreach (AttributeData a in p.GetAttributes())
                {
                    switch (a.AttributeClass?.ToDisplayString())
                    {
                        case Ns + ".EntityIndexInQueryAttribute": indexKind = ParamKind.EntityIndexInQuery; break;
                        case Ns + ".ChunkIndexInQueryAttribute": indexKind = ParamKind.ChunkIndexInQuery; break;
                        case Ns + ".EntityIndexInChunkAttribute": indexKind = ParamKind.EntityIndexInChunk; break;
                    }
                }
                if (indexKind is ParamKind k)
                {
                    if (p.Type.SpecialType != SpecialType.System_Int32 || pass != PassKind.Value)
                        diags.Add(DiagnosticInfo.Create(Diagnostics.UnsupportedParameter, loc, p.Name, typeDisplay,
                            $"[{k}] parameters must be plain 'int' passed by value"));
                    else
                        parameters.Add(new ParamModel(k, PassKind.Value, "int", -1));
                    continue;
                }

                if (p.Type.SpecialType == SpecialType.System_Int32 && pass == PassKind.Value)
                {
                    diags.Add(DiagnosticInfo.Create(Diagnostics.UnsupportedParameter, loc, p.Name, typeDisplay,
                        "a plain 'int' must be marked [EntityIndexInQuery], [ChunkIndexInQuery] or [EntityIndexInChunk]; pass an int component by 'ref' or 'in'"));
                    continue;
                }

                if (entity != null && SymbolEqualityComparer.Default.Equals(p.Type, entity))
                {
                    if (pass == PassKind.Ref)
                        diags.Add(DiagnosticInfo.Create(Diagnostics.UnsupportedParameter, loc, p.Name, typeDisplay, "an Entity parameter is read-only; pass it by value or 'in'"));
                    else
                        parameters.Add(new ParamModel(ParamKind.Entity, pass, "global::Frent.Native.Entity", -1));
                    continue;
                }

                if (p.Type is INamedTypeSymbol { IsGenericType: true } named && buffer != null &&
                    SymbolEqualityComparer.Default.Equals(named.OriginalDefinition, buffer))
                {
                    ITypeSymbol element = named.TypeArguments[0];
                    string elementName = element.ToDisplayString(TypeFormat);
                    if (!IsComponentType(element))
                    {
                        diags.Add(DiagnosticInfo.Create(Diagnostics.ManagedParameter, loc, p.Name, element.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
                        continue;
                    }
                    if (bufferElement != null && !element.AllInterfaces.Contains(bufferElement, SymbolEqualityComparer.Default))
                    {
                        diags.Add(DiagnosticInfo.Create(Diagnostics.UnsupportedParameter, loc, p.Name, typeDisplay,
                            $"'{element.Name}' does not implement IBufferElementData"));
                        continue;
                    }
                    if (!CheckColumn(p, elementName, element.Name, loc, seen, diags, withNone, withAny)) continue;
                    parameters.Add(new ParamModel(ParamKind.Buffer, pass, elementName, slot++));
                    continue;
                }

                // a component
                if (p.Type is IPointerTypeSymbol or IFunctionPointerTypeSymbol or ITypeParameterSymbol or IArrayTypeSymbol || p.Type.TypeKind == TypeKind.Dynamic)
                {
                    if (p.Type is IArrayTypeSymbol || p.Type.TypeKind == TypeKind.Dynamic)
                        diags.Add(DiagnosticInfo.Create(Diagnostics.ManagedParameter, loc, p.Name, typeDisplay));
                    else
                        diags.Add(DiagnosticInfo.Create(Diagnostics.UnsupportedParameter, loc, p.Name, typeDisplay,
                            "pointers and type parameters cannot be components; use an unmanaged struct"));
                    continue;
                }
                if (!IsComponentType(p.Type))
                {
                    diags.Add(DiagnosticInfo.Create(Diagnostics.ManagedParameter, loc, p.Name, typeDisplay));
                    continue;
                }
                if (bufferElement != null && p.Type.AllInterfaces.Contains(bufferElement, SymbolEqualityComparer.Default))
                {
                    diags.Add(DiagnosticInfo.Create(Diagnostics.UnsupportedParameter, loc, p.Name, typeDisplay,
                        $"'{p.Type.Name}' is a buffer element type; take the buffer as DynamicBuffer<{p.Type.Name}>"));
                    continue;
                }
                if (IsTag(p.Type))
                {
                    diags.Add(DiagnosticInfo.Create(Diagnostics.TagParameter, loc, p.Name, typeDisplay));
                    continue;
                }
                if (pass == PassKind.Value)
                {
                    diags.Add(DiagnosticInfo.Create(Diagnostics.ComponentByValue, loc, p.Name, typeDisplay));
                    continue;
                }
                string typeName = p.Type.ToDisplayString(TypeFormat);
                if (!CheckColumn(p, typeName, typeDisplay, loc, seen, diags, withNone, withAny)) continue;
                parameters.Add(new ParamModel(ParamKind.Component, pass, typeName, slot++));
            }
        }

        private static bool CheckColumn(IParameterSymbol p, string typeName, string typeDisplay, Location loc, HashSet<string> seen,
            List<DiagnosticInfo> diags, List<string> withNone, List<string> withAny)
        {
            if (!seen.Add(typeName))
            {
                diags.Add(DiagnosticInfo.Create(Diagnostics.DuplicateParameter, loc, p.Name, typeDisplay));
                return false;
            }
            if (withNone.Contains(typeName))
            {
                diags.Add(DiagnosticInfo.Create(Diagnostics.ParameterConflict, loc, p.Name, typeDisplay, "WithNone", "a parameter requires the component, so the job would never run"));
                return false;
            }
            if (withAny.Contains(typeName))
            {
                diags.Add(DiagnosticInfo.Create(Diagnostics.ParameterConflict, loc, p.Name, typeDisplay, "WithAny",
                    "a parameter requires the component, so it cannot be optional; remove it from WithAny"));
                return false;
            }
            return true;
        }

        /// <summary>An unmanaged, non-generic-parameter value type that ComponentType&lt;T&gt; accepts.</summary>
        private static bool IsComponentType(ITypeSymbol t)
            => t.IsUnmanagedType && t.IsValueType && t is INamedTypeSymbol && t.TypeKind != TypeKind.Pointer && !(t is INamedTypeSymbol { IsUnboundGenericType: true });

        /// <summary>A struct with no instance field or property: a zero-size tag component.</summary>
        private static bool IsTag(ITypeSymbol t)
        {
            // Only source types: a referenced assembly may hide private fields. Prepare() checks the size at run time anyway.
            if (t.TypeKind != TypeKind.Struct || t.SpecialType != SpecialType.None || !t.Locations.Any(l => l.IsInSource)) return false;
            foreach (ISymbol m in t.GetMembers())
            {
                if (m.IsStatic) continue;
                if (m is IFieldSymbol or IPropertySymbol { IsIndexer: false }) return false;
            }
            return true;
        }

        private static string Keyword(INamedTypeSymbol c)
        {
            string kind = c.TypeKind switch
            {
                TypeKind.Struct => c.IsRecord ? "record struct" : "struct",
                TypeKind.Interface => "interface",
                _ => c.IsRecord ? "record" : "class",
            };
            return (c.IsStatic ? "static " : "") + "partial " + kind;
        }
    }
}
