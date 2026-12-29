using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Loader;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Frent.Native.Tests;

/// <summary>
/// Burst refuses a method when anything it can reach is managed. This walks the calls of the DLL that Unity gets, from the
/// public API that Burst code may call on the main thread, and names what Burst would refuse. Unity's own tests prove that
/// it runs; this one tells you without Unity.
/// </summary>
public class BurstReachTests
{
    // what Burst code calls
    private static readonly Regex Types = new(@"^Frent\.Native\.(NativeWorld|NativeQuery(`\d)?|QueryBuilder(`\d)?|TypedChunks.*|EntityCommandBuffer(\+ParallelWriter)?|DynamicBuffer`1|ComponentLookup`1|BufferLookup`1|ChunkView|ChunkIterator|ComponentAccess|SystemDesc|Archetype|HostJobSystem|Singletons)$");

    // and what stays managed: loops and jobs on .NET threads, creating and disposing a world, saving it, registration
    private static readonly Regex Managed = new(@"^(NativeQuery(`\d)?\.(Schedule|ForEach|ParallelFor|RunChunks).*|NativeWorld\.(Create|Dispose|Schedule.*|ParallelFor.*)|HostJobSystem\.(Connect|SetNativeComplete|get_Current|WorldDisposing)|.*\.(Equals|ToString))$");

    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
    private static readonly Dictionary<int, OpCode> s_opCodes = typeof(OpCodes).GetFields().Select(f => (OpCode)f.GetValue(null)!).ToDictionary(o => (int)(ushort)o.Value);

    [Test]
    public void BurstCodeReachesNoManagedCode()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Frent.slnx"))) root = Path.GetDirectoryName(root)!;
        var context = new AssemblyLoadContext("Unity", isCollectible: true);
        Assembly dll = context.LoadFromAssemblyPath(Path.Combine(root, "Frent.Unity/com.frent.native/Runtime/Plugins/Frent.Native.dll"));

        var callers = new Dictionary<MethodBase, MethodBase?>();
        var queue = new Queue<MethodBase>();
        var refused = new SortedSet<string>(StringComparer.Ordinal);
        void Visit(MethodBase method, MethodBase? caller)
        {
            if (!Managed.IsMatch(Name(method)) && !method.CustomAttributes.Any(a => a.AttributeType.Name == "BurstDiscardAttribute") && callers.TryAdd(method, caller)) queue.Enqueue(method);
        }

        foreach (Type type in dll.GetTypes().Where(t => Types.IsMatch(t.FullName!)))
            foreach (MethodBase method in type.GetMembers(All).OfType<MethodBase>().Where(m => m.IsPublic))
                Visit(method, null);
        while (queue.TryDequeue(out MethodBase? method))
        {
            var path = new List<string>();
            for (MethodBase? m = method; m != null; m = callers[m]) path.Add(Name(m));
            foreach (object found in Read(method))
            {
                if (found is MethodBase call && call.DeclaringType!.Assembly == dll) Visit(call, method);
                else if (Problem(found, dll) is { } problem) refused.Add(problem + " in " + string.Join(" < ", path));
            }
        }
        context.Unload();
        Assert.That(callers, Has.Count.GreaterThan(500), "the walk found the API");
        Assert.That(refused, Is.Empty, "split what is managed into a [BurstDiscard] method (see HostSync.Complete)\n" + string.Join("\n", refused));
    }

    private static string Name(MethodBase method) => method.DeclaringType!.Name + "." + method.Name;

    private static string? Problem(object found, Assembly dll) => found switch
    {
        string problem => problem,
        FieldInfo field when field.DeclaringType!.Assembly == dll && !field.FieldType.Name.StartsWith("SharedStatic") && !field.DeclaringType.Name.Contains("PrivateImplementationDetails")
            => "static " + field.DeclaringType.Name + "." + field.Name,
        MethodBase call when Regex.IsMatch(call.DeclaringType!.FullName!, @"^System\.(Threading\.(Thread|SpinWait|Monitor|ThreadPool)|Environment|String|Array|Type|Runtime\.InteropServices\.Marshal|Diagnostics\.|Collections\.|Reflection\.|Text\.)")
            => call.DeclaringType.Name + "." + call.Name,
        _ => null,
    };

    /// <summary>The methods a method calls, the static fields it uses, and in words what Burst has no form of.</summary>
    private static IEnumerable<object> Read(MethodBase method)
    {
        MethodBody? body = method.GetMethodBody();
        if (body == null) yield break;
        if (body.ExceptionHandlingClauses.Any(c => c.Flags is ExceptionHandlingClauseOptions.Clause or ExceptionHandlingClauseOptions.Filter)) yield return "catch";
        Type[]? typeArguments = method.DeclaringType!.IsGenericType ? method.DeclaringType.GetGenericArguments() : null;
        Type[]? methodArguments = method.IsGenericMethod ? method.GetGenericArguments() : null;
        byte[] il = body.GetILAsByteArray()!;
        for (int i = 0; i < il.Length;)
        {
            OpCode code = s_opCodes[il[i] == 0xFE ? 0xFE00 | il[i + 1] : il[i]];
            int operand = i + code.Size;
            i = operand + code.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, operand),
                _ => 4,
            };
            if (code == OpCodes.Newarr) yield return "new array";
            else if (code == OpCodes.Box) yield return "box";
            else if (code == OpCodes.Ldtoken) yield return "typeof";
            else if (code == OpCodes.Isinst || code == OpCodes.Castclass) yield return "cast";
            else if (code == OpCodes.Ldftn) yield return "delegate";
            else if (code == OpCodes.Ldsfld || code == OpCodes.Ldsflda || code == OpCodes.Stsfld) yield return method.Module.ResolveField(BitConverter.ToInt32(il, operand), typeArguments, methodArguments)!;
            else if (code.OperandType == OperandType.InlineMethod)
            {
                MethodBase call = Definition(method.Module.ResolveMethod(BitConverter.ToInt32(il, operand), typeArguments, methodArguments)!);
                if (code != OpCodes.Newobj || call.DeclaringType!.IsValueType) yield return call;
                else if (!typeof(Exception).IsAssignableFrom(call.DeclaringType)) yield return "new " + call.DeclaringType.Name;
            }
        }
    }

    private static MethodBase Definition(MethodBase method)
    {
        if (method is MethodInfo { IsGenericMethod: true } generic) method = generic.GetGenericMethodDefinition();
        return method.DeclaringType is { IsGenericType: true, IsGenericTypeDefinition: false } type
            ? MethodBase.GetMethodFromHandle(method.MethodHandle, type.GetGenericTypeDefinition().TypeHandle)! : method;
    }
}
