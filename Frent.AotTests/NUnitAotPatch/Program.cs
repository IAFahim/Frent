using Mono.Cecil;
using Mono.Cecil.Cil;

// usage: NUnitAotPatch <nunit.framework.dll in> <nunit.framework.dll out>
//
// NUnit 3 compares values through reflection: EquatablesComparer walks GetInterfaceMap and invokes IEquatable<T>.Equals
// through MethodInfo.Invoke, and the tuple / KeyValuePair comparers read members through FieldInfo/PropertyInfo.GetValue.
// NativeAOT has no invoke stubs for those, so every Assert.That(a, Is.EqualTo(b)) on a struct throws. The patch makes the
// three comparers step aside ("not mine") so NUnit's final object.Equals fallback decides. Equality semantics
// stay the same for types whose Equals(object) agrees with IEquatable<T>.Equals, which holds for every type Frent tests.
if (args.Length != 2) { Console.Error.WriteLine("usage: NUnitAotPatch <in> <out>"); return 2; }

var resolver = new DefaultAssemblyResolver();
resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(args[0]))!);
using var asm = AssemblyDefinition.ReadAssembly(args[0], new ReaderParameters { AssemblyResolver = resolver });
ModuleDefinition module = asm.MainModule;
int patched = 0;

TypeDefinition Type(string name) => module.GetType(name) ?? throw new InvalidOperationException($"{name} not found");

// EquatablesComparer / TupleComparerBase / KeyValuePairsComparer .Equal => null ("not mine"), so the chain falls through to object.Equals
foreach (string name in new[] { "NUnit.Framework.Constraints.Comparers.EquatablesComparer", "NUnit.Framework.Constraints.Comparers.TupleComparerBase", "NUnit.Framework.Constraints.Comparers.KeyValuePairsComparer" })
{
    MethodDefinition m = Type(name).Methods.Single(x => x.Name == "Equal" && x.Parameters.Count == 4);
    TypeReference ret = m.ReturnType; // Nullable<bool>
    m.Body.Instructions.Clear();
    m.Body.ExceptionHandlers.Clear();
    m.Body.Variables.Clear();
    var local = new VariableDefinition(ret);
    m.Body.Variables.Add(local);
    m.Body.InitLocals = true;
    ILProcessor il = m.Body.GetILProcessor();
    il.Emit(OpCodes.Ldloca_S, local);
    il.Emit(OpCodes.Initobj, ret);
    il.Emit(OpCodes.Ldloc_0);
    il.Emit(OpCodes.Ret);
    patched++;
}

Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(args[1]))!);
asm.Write(args[1]);
Console.WriteLine($"NUnitAotPatch: patched {patched} methods -> {args[1]}");
return 0;
