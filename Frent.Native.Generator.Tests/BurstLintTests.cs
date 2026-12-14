using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Frent.Native.Generator.Tests;

/// <summary>
/// Checks the generated job-callable code (the nested ChunkJob) against the Burst rules of Frent.Native/DESIGN.md:
/// no managed allocation, delegate, lambda, boxing, managed static or non-constant string, and no call into the
/// main-thread-only <c>ComponentType&lt;T&gt;</c> cache. A throw with a constant message is allowed.
/// </summary>
public class BurstLintTests
{
    [Test]
    public void ChunkJob_UsesOnlyBurstCompatibleOperations()
    {
        var r = Harness.Generate(@"
using Frent.Native;
public struct P { public float X; }
public struct V { public float X; }
public struct Flag : IEnableableComponent { public int V; }
[InternalBufferCapacity(2)] public struct W : IBufferElementData { public int V; }
[WithNone(typeof(V))]
public partial struct Job : IJobEntity
{
    public float K;
    void Execute(Entity e, ref P p, in Flag f, DynamicBuffer<W> w, ref DynamicBuffer<W> w2Same, [EntityIndexInQuery] int i, [ChunkIndexInQuery] int c, [EntityIndexInChunk] int row) { }
}
public partial struct Job2 : IJobEntity
{
    public float K;
    void Execute(Entity e, ref P p, in Flag f, DynamicBuffer<W> w, [EntityIndexInQuery] int i, [ChunkIndexInQuery] int c, [EntityIndexInChunk] int row) { p.X += K; }
}");
        Assert.That(r.CompileErrors, Is.Empty);
        SyntaxTree tree = r.Output.SyntaxTrees.Single(t => t.FilePath.EndsWith("Job2.JobEntity.g.cs", StringComparison.Ordinal));
        SemanticModel model = r.Output.GetSemanticModel(tree);
        StructDeclarationSyntax chunkJob = tree.GetRoot().DescendantNodes().OfType<StructDeclarationSyntax>().Single(s => s.Identifier.Text == "ChunkJob");

        var problems = new List<string>();
        int checkedOps = 0;
        foreach (MethodDeclarationSyntax method in chunkJob.Members.OfType<MethodDeclarationSyntax>())
        {
            IOperation? body = model.GetOperation((SyntaxNode?)method.Body ?? method.ExpressionBody!);
            Assert.That(body, Is.Not.Null);
            foreach (IOperation op in body!.DescendantsAndSelf())
            {
                checkedOps++;
                bool inThrow = InThrow(op);
                switch (op)
                {
                    case IObjectCreationOperation create when create.Type!.IsReferenceType && !inThrow:
                        problems.Add("managed allocation: " + op.Syntax);
                        break;
                    case IAnonymousFunctionOperation or IDelegateCreationOperation:
                        problems.Add("delegate: " + op.Syntax);
                        break;
                    case IConversionOperation conv when conv.Operand.Type is { IsValueType: true } && conv.Type is { IsReferenceType: true }:
                        problems.Add("boxing: " + op.Syntax);
                        break;
                    case IFieldReferenceOperation field when field.Field.IsStatic && !field.Field.IsConst:
                        problems.Add("static field: " + op.Syntax);
                        break;
                    case ILiteralOperation lit when lit.Type?.SpecialType == SpecialType.System_String && !inThrow:
                        problems.Add("string: " + op.Syntax);
                        break;
                    case IInterpolatedStringOperation:
                        problems.Add("interpolated string: " + op.Syntax);
                        break;
                    case IInvocationOperation call when call.TargetMethod.ContainingType.Name == "ComponentType" && call.TargetMethod.ContainingType.IsGenericType:
                    case IPropertyReferenceOperation prop when prop.Property.ContainingType.Name == "ComponentType" && prop.Property.ContainingType.IsGenericType:
                        problems.Add("main-thread ComponentType<T>: " + op.Syntax);
                        break;
                    case IInvocationOperation call when call.TargetMethod.ContainingType.SpecialType == SpecialType.System_Object
                                                    || call.TargetMethod.ContainingType.ContainingNamespace?.ToDisplayString() == "System.Threading":
                        problems.Add("managed call: " + op.Syntax);
                        break;
                }
                if (op.Type is { IsReferenceType: true } t && !inThrow && op is not IThrowOperation)
                    problems.Add("reference-typed expression (" + t + "): " + op.Syntax);
            }
        }
        Assert.That(checkedOps, Is.GreaterThan(50));
        Assert.That(problems, Is.Empty);

        // the job-callable struct holds only unmanaged fields
        var type = (INamedTypeSymbol)model.GetDeclaredSymbol(chunkJob)!;
        Assert.That(type.IsUnmanagedType, Is.True);
    }

    private static bool InThrow(IOperation op)
    {
        for (IOperation? p = op; p != null; p = p.Parent)
            if (p is IThrowOperation) return true;
        return false;
    }
}
