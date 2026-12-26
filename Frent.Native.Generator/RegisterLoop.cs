using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Frent.Native.Generator
{
    /// <summary>
    /// The loop for a job that writes its own fields (a sum, a count, a maximum). ForEach passes the job by reference, so
    /// every row would load and store the field in memory, and each row waits for the store of the row before. A local
    /// copy of the job stays in registers. That is only the same when Execute cannot throw halfway (the caller would then
    /// miss the rows already counted), so every operation has to be one that cannot.
    /// </summary>
    internal static class RegisterLoop
    {
        /// <summary>The .NET compiler keeps a struct in registers up to this many fields.</summary>
        private const int MaxFields = 4;

        public static bool Applies(Compilation compilation, INamedTypeSymbol job, IMethodSymbol execute, CancellationToken ct)
        {
            if (execute.MethodKind != MethodKind.Ordinary || execute.DeclaringSyntaxReferences.Length != 1) return false; // not an explicit implementation
            IFieldSymbol[] fields = job.GetMembers().OfType<IFieldSymbol>().Where(f => !f.IsStatic).ToArray();
            if (fields.Length > MaxFields || !fields.All(f => IsNumber(f.Type.SpecialType) && !f.IsVolatile)) return false;
            if (execute.DeclaringSyntaxReferences[0].GetSyntax(ct) is not MethodDeclarationSyntax node) return false;
            var method = compilation.GetSemanticModel(node.SyntaxTree).GetOperation(node, ct) as IMethodBodyOperation;
            if ((method?.BlockBody ?? method?.ExpressionBody) is not { } body) return false;

            bool writesField = false;
            foreach (IOperation op in body.DescendantsAndSelf())
            {
                if (!CannotThrow(op)) return false;
                IOperation? target = op switch { IAssignmentOperation a => a.Target, IIncrementOrDecrementOperation i => i.Target, _ => null };
                if (target is IFieldReferenceOperation { Instance: IInstanceReferenceOperation }) writesField = true;
            }
            return writesField;
        }

        public static string[] Emit(int components) => new[]
        {
            "var local = job;",
            $"for (int row = 0; row < count; row++) local.Execute({string.Join(", ", Enumerable.Range(1, components).Select(i => $"ref c{i}[row]"))});",
            "job = local;",
            "return count;",
        };

        private static bool CannotThrow(IOperation op) => op switch
        {
            IBlockOperation or IExpressionStatementOperation or IEmptyOperation or IReturnOperation or IParenthesizedOperation => true,
            IVariableDeclarationGroupOperation or IVariableDeclarationOperation or IVariableDeclaratorOperation or IVariableInitializerOperation => true,
            ILiteralOperation or IDefaultValueOperation or IParameterReferenceOperation or ILocalReferenceOperation or IInstanceReferenceOperation => true,
            IFieldReferenceOperation f => !f.Field.IsStatic && !f.Field.IsVolatile || f.Field.IsConst,
            IConditionalOperation or ISimpleAssignmentOperation or IArgumentOperation => true,
            ICompoundAssignmentOperation a => Plain(a.OperatorKind, a.OperatorMethod, a.IsChecked, a.IsLifted, a.Type),
            IIncrementOrDecrementOperation i => i.OperatorMethod is null && !i.IsChecked && !i.IsLifted,
            IBinaryOperation b => Plain(b.OperatorKind, b.OperatorMethod, b.IsChecked, b.IsLifted, b.Type),
            IUnaryOperation u => u.OperatorMethod is null && !u.IsLifted && !(u.IsChecked && !IsFloating(u.Type)),
            IConversionOperation c => c.OperatorMethod is null && !c.IsChecked && c.Type is { } t && IsNumber(t.SpecialType),
            IInvocationOperation c => c.TargetMethod.IsStatic && c.TargetMethod.ContainingType.ToDisplayString() is "System.Math" or "System.MathF"
                && c.TargetMethod.Name is "Abs" or "Sqrt" or "Min" or "Max" or "Floor" or "Ceiling" or "Sin" or "Cos" && (IsFloating(c.Type) || c.TargetMethod.Name is "Min" or "Max"),
            _ => false,
        };

        private static bool Plain(BinaryOperatorKind kind, IMethodSymbol? method, bool isChecked, bool isLifted, ITypeSymbol? type)
            => method is null && !isLifted && !(isChecked && !IsFloating(type))
                && (kind is not (BinaryOperatorKind.Divide or BinaryOperatorKind.IntegerDivide or BinaryOperatorKind.Remainder) || IsFloating(type));

        private static bool IsFloating(ITypeSymbol? t) => t?.SpecialType is SpecialType.System_Single or SpecialType.System_Double;

        private static bool IsNumber(SpecialType t) => t is SpecialType.System_Boolean or (>= SpecialType.System_SByte and <= SpecialType.System_Double and not SpecialType.System_Decimal);
    }
}
