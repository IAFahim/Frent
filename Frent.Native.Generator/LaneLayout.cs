using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Frent.Native.Generator
{
    /// <summary>A struct seen as a row of equal numbers: <c>struct { float X, Y, Z; }</c> is three float lanes.</summary>
    internal sealed class LaneLayout
    {
        public SpecialType Element { get; }
        public int Lanes { get; }

        private LaneLayout(SpecialType element, int lanes)
        {
            Element = element;
            Lanes = lanes;
        }

        public int ElementSize => SizeOf(Element);

        public static int SizeOf(SpecialType element) => element == SpecialType.System_Double ? 8 : 4;

        public static bool IsElement(SpecialType t)
            => t is SpecialType.System_Single or SpecialType.System_Double or SpecialType.System_Int32;

        /// <summary>The layout of <paramref name="type"/>, or null when it is not all floats, all doubles or all ints.</summary>
        public static LaneLayout? Of(ITypeSymbol type)
        {
            if (IsElement(type.SpecialType)) return new LaneLayout(type.SpecialType, 1);
            if (type is not INamedTypeSymbol { TypeKind: TypeKind.Struct, SpecialType: SpecialType.None } s || !HasPlainLayout(s)) return null;
            SpecialType element = SpecialType.None;
            int lanes = 0;
            foreach (IFieldSymbol f in Fields(s))
            {
                if (f.IsFixedSizeBuffer || f.IsVolatile || Of(f.Type) is not { } inner) return null;
                if (element == SpecialType.None) element = inner.Element;
                if (inner.Element != element) return null;
                lanes += inner.Lanes;
            }
            return lanes == 0 ? null : new LaneLayout(element, lanes);
        }

        /// <summary>The first lane of <paramref name="field"/> in its struct.</summary>
        public static int OffsetOf(IFieldSymbol field)
        {
            int offset = 0;
            foreach (IFieldSymbol f in Fields(field.ContainingType))
            {
                if (SymbolEqualityComparer.Default.Equals(f, field)) return offset;
                offset += Of(f.Type)!.Lanes;
            }
            throw new NotVectorizable("the field '" + field.Name + "' was not found");
        }

        private static IEnumerable<IFieldSymbol> Fields(INamedTypeSymbol s) => s.GetMembers().OfType<IFieldSymbol>().Where(f => !f.IsStatic);

        /// <summary>Fields lie in declaration order. (A layout from metadata is checked again at run time, see <see cref="LaneEmitter"/>.)</summary>
        private static bool HasPlainLayout(INamedTypeSymbol s)
        {
            foreach (AttributeData a in s.GetAttributes())
            {
                string? name = a.AttributeClass?.ToDisplayString();
                if (name == "System.Runtime.CompilerServices.InlineArrayAttribute") return false;
                if (name != "System.Runtime.InteropServices.StructLayoutAttribute") continue;
                // LayoutKind.Sequential = 0; Pack and Size change nothing the size check does not see
                if (a.ConstructorArguments.Length != 1 || System.Convert.ToInt32(a.ConstructorArguments[0].Value) != 0) return false;
            }
            // fields spread over several partial declarations have no defined order
            return Fields(s).SelectMany(f => f.DeclaringSyntaxReferences).Select(r => r.SyntaxTree.FilePath + r.GetSyntax().FirstAncestorOrSelf<Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax>()?.SpanStart)
                .Distinct().Count() <= 1;
        }
    }
}
