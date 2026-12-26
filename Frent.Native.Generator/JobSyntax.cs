using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Frent.Native.Generator
{
    /// <summary>What the generators ask of a struct declaration before the compiler has bound it.</summary>
    internal static class JobSyntax
    {
        /// <summary>
        /// The simple name of an interface in a base list. A project that also uses Unity's Entities writes
        /// <c>using IFrentJobEntity = Frent.Native.IJobEntity;</c>, so a using alias of the same file is followed.
        /// </summary>
        public static string? NameOf(BaseTypeSyntax type)
        {
            string? name = LastName(type.Type);
            if (name is null || type.Type is not IdentifierNameSyntax) return name;
            for (SyntaxNode? scope = type.Parent; scope != null; scope = scope.Parent)
            {
                SyntaxList<UsingDirectiveSyntax> usings = scope switch
                {
                    BaseNamespaceDeclarationSyntax n => n.Usings,
                    CompilationUnitSyntax u => u.Usings,
                    _ => default,
                };
                foreach (UsingDirectiveSyntax u in usings)
                    if (u.Alias?.Name.Identifier.ValueText == name) return LastName(u.Name);
            }
            return name;
        }

        private static string? LastName(TypeSyntax type) => type switch
        {
            QualifiedNameSyntax q => q.Right.Identifier.ValueText,
            AliasQualifiedNameSyntax a => a.Name.Identifier.ValueText,
            SimpleNameSyntax s => s.Identifier.ValueText,
            _ => null,
        };
    }
}
