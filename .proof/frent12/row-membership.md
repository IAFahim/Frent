# Frent #12: read membership, not just read sums

**Moment.** A benchmark that substitutes three wrong rows must fail before anyone trusts its timing.

**Pin:** `2d0abb32a1feb690c933bae9034fdd9e2a474363`; isolated .NET SDK 10.0.403/CoreCLR 10.0.14. Benchmarks, runtime, and workflow are unchanged by the proposed patch. This file is a scratch proof, not a PR change or CI receipt.

| Replay | Clean controls accepted | Balanced substitutions rejected |
| --- | ---: | ---: |
| Pinned linear check | 4/4 | 0/16 |
| Linear plus quadratic check | 2/2 | 0/16 |
| Linear plus radix membership | 4/4 | 16/16 |

Each plant applied to exactly one actual read method through `Program.Main("--check")`; four methods × two translated triples × two creation orders. Offset sets {2,10,12} and {4,6,14} have equal count, sum (24), and sum of squares (248). Translation by 1200 and 16200 preserves both moments and keeps every affected row eligible for the even-only filter. The plant uses a separate stable row key so the result cannot depend on the test's reweighting. The four uninstrumented stock/candidate controls use byte-identical original `Program.cs`; the matrix also has ordinary/reverse controls with the instrumented row key. GNU/Linux reports the expected unhandled test exception as return code -6; acceptance also checks its method-specific message.

Each prospective radix check keeps the old payload tests and runs the same read methods on 5,462 disjoint windows, plus one all-ones cardinality check. With fixed, nonnegative visit counts and the all-ones total at most 16,384, each digit is below radix 16,385 and no digit can carry. The maximum A payload (268,468,225) fits int; total weighted output fits long. This proves A-row multiplicities for a stable traversal of the controlled fixture, not payload-dependent changes, B/C/D lane identity, traversal order, arbitrary arithmetic defects, or typical benchmark timing. The increased verifier work is outside the timed path. A second GPT-6.2 Astra Ultra reviewer independently inspected the source and receipt and replayed a clean candidate and reverse-created late filter mutation; no P1/P2 in the bounded claim.

**Build boundary.** In the local direct-Roslyn replay, actual Frent and its variadic generator were compiled from the pin. Only the local copy of the component generator split an invalid definite-assignment pattern to build; no tracked generator was edited. BenchmarkDotNet bindings were unused stubs that throw if the timing entry is invoked. This is not the native all-target/strict build. [The actual hosted job](https://github.com/IAFahim/Frent/actions/runs/48758866363/job/149893293243) stopped on two inherited CS1591 errors before the workload verifier. No waiver, dispatch, or merge.

## Reproduce

Use Bash, Python 3, Git, and the pinned SDK exposed as `DOTNET_ROOT`. In a disposable directory, fetch and check out the pinned PR ref:

```bash
git init repo
git -C repo fetch --depth=1 https://github.com/IAFahim/Frent.git refs/pull/12/head
git -C repo checkout --detach FETCH_HEAD
test "$(git -C repo rev-parse HEAD)" = 2d0abb32a1feb690c933bae9034fdd9e2a474363
```

Save the four named replay files below beside `repo`, then run:

```bash
python3 make.py
for mode in stock candidate stock.plant quadratic.plant candidate.plant; do bash build.sh "$mode" || exit; done
ulimit -c 0
set -o pipefail
python3 matrix.py | tee matrix.log
```

## radix-membership.patch.txt

SHA-256: `736d7d1f89a6606f66366b7fce6901be91a96b1b4cf3a7716c5836740126a6dc`

```diff
--- a/Frent.Baseline/CorrectnessOracle.cs
+++ b/Frent.Baseline/CorrectnessOracle.cs
@@ -29,6 +29,7 @@
         {
             var items = ReadWorld(reads).Query<A,B,C,D>();
             long expectedOne = 0, expectedTwo = 0, expectedFour = 0, expectedFilter = 0;
+            var members = new Entity[N];
             var seen = new bool[N];
             var filtered = new bool[N];
             foreach (var (entity,a,b,c,d) in items.EnumerateWithEntities<A,B,C,D>())
@@ -38,6 +39,7 @@
                 Require(entity.Has<Skip>() == ((i & 1) != 0), "skip membership", i);
                 Require(b.Value.Value == i && c.Value.Value == i && d.Value.Value == i, "read setup payload", i);
                 seen[i] = true;
+                members[i] = entity;
                 b.Value = new B(7 * i - 13);
                 c.Value = new C(11 * i + 47);
                 d.Value = new D(13 * i - 19);
@@ -60,10 +62,52 @@
             Require(reads.Two() == expectedTwo, "two-component sum", -1);
             Require(reads.Four() == expectedFour, "four-component sum", -1);
             Require(reads.Filter() == expectedFilter, "filter sum", -1);
+            CheckReadRows(reads, members);
         }
         finally { reads.Cleanup(); }
     }
 
+    static void CheckReadRows(Reads reads, Entity[] members)
+    {
+        const int radix = N + 1;
+        int[] weights = [1, radix, radix * radix];
+
+        foreach (var entity in members)
+        {
+            entity.Get<A>() = new A(1);
+            entity.Get<B>() = default;
+            entity.Get<C>() = default;
+            entity.Get<D>() = default;
+        }
+        Check(N, N / 2, -1);
+        foreach (var entity in members) entity.Get<A>() = default;
+
+        for (int start = 0; start < N; start += weights.Length)
+        {
+            int length = Math.Min(weights.Length, N - start);
+            long all = 0, filtered = 0;
+            for (int digit = 0; digit < length; digit++)
+            {
+                int row = start + digit;
+                int weight = weights[digit];
+                members[row].Get<A>() = new A(weight);
+                all += weight;
+                if ((row & 1) == 0) filtered += weight;
+            }
+            Check(all, filtered, start);
+            for (int digit = 0; digit < length; digit++)
+                members[start + digit].Get<A>() = default;
+        }
+
+        void Check(long all, long filtered, int row)
+        {
+            Require(reads.One() == all, "one-component membership", row);
+            Require(reads.Two() == all, "two-component membership", row);
+            Require(reads.Four() == all, "four-component membership", row);
+            Require(reads.Filter() == filtered, "filter membership", row);
+        }
+    }
+
     static void CheckStructural()
     {
         var ops = new Structural();
```

## build.sh

SHA-256: `195013abd8733abdee77f72e5bbd63292378db731b0a3f6a816a2274825b38e6`

```bash
#!/usr/bin/env bash
set -euo pipefail
root=$(dirname "$(realpath "$0")")
cd "$root"
sdk="${DOTNET_ROOT:?Set DOTNET_ROOT to the .NET 10.0.403 SDK root}"
export DOTNET_PROCESSOR_COUNT=2
roslyn="$sdk/sdk/10.0.403/Roslyn/bincore"
ref="$sdk/packs/Microsoft.NETCore.App.Ref/10.0.14/ref/net10.0"
printf -- '-r:%s\n' "$ref"/*.dll > refs.rsp
cat > Global.cs <<'CS'
global using System;
global using System.Collections.Generic;
global using System.IO;
global using System.Linq;
global using System.Net.Http;
global using System.Threading;
global using System.Threading.Tasks;
CS
csc() { "$sdk/dotnet" "$roslyn/csc.dll" @refs.rsp -nologo -langversion:latest -nullable:enable -optimize+ "$@"; }
if [[ ! -s Frent.dll ]]; then
  csc -target:library -out:Variadic.dll -r:"$roslyn/Microsoft.CodeAnalysis.dll" -r:"$roslyn/Microsoft.CodeAnalysis.CSharp.dll" -unsafe $(find repo/Frent.Variadic.Generator -name '*.cs' -not -path '*/obj/*')
  mkdir -p lab-generator
  cp -R repo/Frent.Generator/. lab-generator/
  python3 - <<'GEN'
from pathlib import Path
p=Path("lab-generator/ComponentUpdateTypeRegistryGenerator.cs")
s=p.read_text()
a="method.Name.ToString() != RegistryHelpers.UpdateMethodName ||"
b="method.GetAttributes() is { IsDefaultOrEmpty: true } attributes)"
assert s.count(a)==s.count(b)==1
s=s.replace(a, "method.Name.ToString() != RegistryHelpers.UpdateMethodName)")
s=s.replace(b+"\n                return false;", "    return false;\n\n            var attributes = method.GetAttributes();\n            if (attributes.IsDefaultOrEmpty) return false;")
p.write_text(s)
GEN
  csc -target:library -out:Component.dll -r:"$roslyn/Microsoft.CodeAnalysis.dll" -r:"$roslyn/Microsoft.CodeAnalysis.CSharp.dll" -unsafe $(find lab-generator -name "*.cs" -not -path "*/obj/*") repo/Frent.Variadic.Generator/EquatableArray.cs
  find repo/Frent -name '*.cs' -not -path '*/obj/*' > lib.rsp
  find repo/Frent -name '*.template' -printf '-additionalfile:%p\n' >> lib.rsp
  csc -target:library -out:Frent.dll -unsafe -define:NET,NET10_0,NET10_0_OR_GREATER,NET9_0_OR_GREATER,NET8_0_OR_GREATER,NET7_0_OR_GREATER,NET6_0_OR_GREATER,NET5_0_OR_GREATER -analyzer:Variadic.dll @lib.rsp Global.cs
fi
if [[ $# -gt 0 ]]; then
 csc -target:exe -out:"$1.dll" -r:Frent.dll -analyzer:Component.dll -warnaserror "$1.oracle.cs" "$1.program.cs" Global.cs BdnStubs.cs
 printf '%s\n' '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.14"}}}' > "$1.runtimeconfig.json"
fi
```

## BdnStubs.cs

SHA-256: `40c731c396920d0f8adc371ad15d01bf670e678b283574f32d8f008009d27d2f`

```csharp
namespace BenchmarkDotNet.Attributes {
    class MemoryDiagnoserAttribute : Attribute;
    class BenchmarkAttribute : Attribute;
    class GlobalSetupAttribute : Attribute;
    class GlobalCleanupAttribute : Attribute;
    class IterationCleanupAttribute : Attribute;
    class IterationSetupAttribute : Attribute { public string? Target { get; set; } public string[]? Targets { get; set; } }
}
namespace BenchmarkDotNet.Toolchains { public interface IToolchain; }
namespace BenchmarkDotNet.Toolchains.InProcess.Emit {
    public class InProcessEmitToolchain : BenchmarkDotNet.Toolchains.IToolchain { public static InProcessEmitToolchain Instance => throw new NotSupportedException(); }
}
namespace BenchmarkDotNet.Toolchains.DotNetCli { public class NetCoreAppSettings(string a, string? b, string c) { public string Value => a + b + c; } }
namespace BenchmarkDotNet.Toolchains.CsProj {
    public static class CsProjCoreToolchain { public static BenchmarkDotNet.Toolchains.IToolchain From(BenchmarkDotNet.Toolchains.DotNetCli.NetCoreAppSettings s) => throw new NotSupportedException(); }
}
namespace Perfolizer.Horology { public class TimeInterval { public static TimeInterval FromMilliseconds(int n) => throw new NotSupportedException(); } }
namespace BenchmarkDotNet.Jobs {
    public class Job {
        public static Job ShortRun => throw new NotSupportedException();
        public Job WithToolchain(BenchmarkDotNet.Toolchains.IToolchain i) => throw new NotSupportedException();
        public Job WithWarmupCount(int n) => throw new NotSupportedException();
        public Job WithIterationCount(int n) => throw new NotSupportedException();
        public Job WithIterationTime(Perfolizer.Horology.TimeInterval i) => throw new NotSupportedException();
        public Job WithId(string id) => throw new NotSupportedException();
    }
}
namespace BenchmarkDotNet.Configs {
    public class DefaultConfig { public static DefaultConfig Instance => throw new NotSupportedException(); }
    public class ManualConfig {
        public static ManualConfig Create(DefaultConfig c) => throw new NotSupportedException();
        public ManualConfig AddJob(BenchmarkDotNet.Jobs.Job j) => throw new NotSupportedException();
    }
}
namespace BenchmarkDotNet.Running {
    public class BenchmarkSwitcher {
        public static BenchmarkSwitcher FromAssembly(System.Reflection.Assembly a) => throw new NotSupportedException();
        public IEnumerable<Summary> Run(string[] a, BenchmarkDotNet.Configs.ManualConfig c) => throw new NotSupportedException();
    }
    public class Summary { public bool HasCriticalValidationErrors { get; } public Report[] Reports => throw new NotSupportedException(); }
    public class Report { public bool Success { get; } }
}
```

## make.py

SHA-256: `7504ecd6d8a628eb7ca2b399f20eb8a5bd8c117feca0101a48a8e686dece1b62`

```python
from pathlib import Path
o = Path("repo/Frent.Baseline/CorrectnessOracle.cs").read_text()
p = Path("repo/Frent.Baseline/Program.cs").read_text()
c = o.replace("var seen = new bool[N];", "var members = new Entity[N];\n            var seen = new bool[N];",1)
c = c.replace("seen[i] = true;", "seen[i] = true;\n                members[i] = entity;",1)
line = '            Require(reads.Filter() == expectedFilter, "filter sum", -1);'
assert c.count(line) == 1
c = c.replace(line, line + """
            CheckReadRows(reads, members);""")
mark = "    static void CheckStructural()"
assert c.count(mark) == 1
c = c.replace(mark, """    static void CheckReadRows(Reads reads, Entity[] members)
    {
        const int radix = N + 1;
        int[] weights = [1, radix, radix * radix];

        foreach (var entity in members)
        {
            entity.Get<A>() = new A(1);
            entity.Get<B>() = default;
            entity.Get<C>() = default;
            entity.Get<D>() = default;
        }
        Check(N, N / 2, -1);
        foreach (var entity in members) entity.Get<A>() = default;

        for (int start = 0; start < N; start += weights.Length)
        {
            int length = Math.Min(weights.Length, N - start);
            long all = 0, filtered = 0;
            for (int digit = 0; digit < length; digit++)
            {
                int row = start + digit;
                int weight = weights[digit];
                members[row].Get<A>() = new A(weight);
                all += weight;
                if ((row & 1) == 0) filtered += weight;
            }
            Check(all, filtered, start);
            for (int digit = 0; digit < length; digit++)
                members[start + digit].Get<A>() = default;
        }

        void Check(long all, long filtered, int row)
        {
            Require(reads.One() == all, "one-component membership", row);
            Require(reads.Two() == all, "two-component membership", row);
            Require(reads.Four() == all, "four-component membership", row);
            Require(reads.Filter() == filtered, "filter membership", row);
        }
    }

""" + mark)
Path("candidate.oracle.cs").write_text(c)
Path("candidate.program.cs").write_text(p)
Path("stock.oracle.cs").write_text(o)
Path("stock.program.cs").write_text(p)
# Lab-only stable row key; production patch does not alter A, Setup or timed methods.
p = p.replace("A(int Value);", "A(int Value, int Row = 0);")
p = p.replace("for (int i=0;i<N;i++)\n        {","""bool reverse = Environment.GetEnvironmentVariable("REVERSE") == "1";
        for (int offset=0;offset<N;offset++)
        {
            int i = reverse ? N-1-offset : offset;""",1)
p = p.replace("new A(i),new B(i)", "new A(i,i),new B(i)")
for method, loop, val in [
    ("One", "foreach (ref var a in one)", "a.Value"),
    ("Two", "foreach(var (a,b) in two)", "a.Value.Value+b.Value.Value"),
    ("Four", "foreach(var (a,b,c,d) in four)", "a.Value.Value+b.Value.Value+c.Value.Value+d.Value.Value"),
    ("Filter", "foreach(ref var a in filtered.Enumerate<A>())", "a.Value")
]:
    row = "a.Value.Row" if method in ("Two", "Four") else "a.Row"
    old = f"[Benchmark] public long {method}() {{ long sum=0; {loop} sum+={val}; return sum; }}"
    assert p.count(old) == 1
    p = p.replace(old, f"""[Benchmark] public long {method}()
    {{
        int plant = Environment.GetEnvironmentVariable("METHOD") == "{method}" ? int.Parse(Environment.GetEnvironmentVariable("PLANT") ?? "0") : 0;
        long sum = 0;
        {loop} sum += (long)({val}) * Multiplicity({row}, plant);
        return sum;
    }}""")
p = p.replace("    [GlobalCleanup] public void Cleanup() => world.Dispose();","""    static int Multiplicity(int row, int plant)
    {
        if (plant == 0) return 1;
        int x = row - (plant == 1 ? 1200 : 16200);
        if (x is 2 or 10 or 12) return 0;
        if (x is 4 or 6 or 14) return 2;
        return 1;
    }
    [GlobalCleanup] public void Cleanup() => world.Dispose();""",1)
# The previously bounded quadratic strategy is isolated from the original linear check.
q = o.replace("            Require(reads.Filter() == expectedFilter, \"filter sum\", -1);","""            Require(reads.Filter() == expectedFilter, "filter sum", -1);
            long all = 0, even = 0;
            foreach (var (_, a, b, cc, d) in items.EnumerateWithEntities<A,B,C,D>())
            {
                int i = a.Value.Value;
                int weight = i * i;
                a.Value = new A(weight, i);
                b.Value = default;
                cc.Value = default;
                d.Value = default;
                all += weight;
                if ((i & 1) == 0) even += weight;
            }
            Require(reads.One() == all, "one-component quadratic", -1);
            Require(reads.Two() == all, "two-component quadratic", -1);
            Require(reads.Four() == all, "four-component quadratic", -1);
            Require(reads.Filter() == even, "filter quadratic", -1);""")
assert q != o
for mode, src in (("stock", o), ("quadratic", q), ("candidate", c)):
    if mode == "candidate":
        src = src.replace("        foreach (var entity in members)\n        {\n            entity.Get<A>() = new A(1);", "        for (int key = 0; key < members.Length; key++)\n        {\n            var entity = members[key];\n            entity.Get<A>() = new A(1, key);")
        src = src.replace("        foreach (var entity in members) entity.Get<A>() = default;", "        for (int key = 0; key < members.Length; key++) members[key].Get<A>() = new A(0, key);")
        src = src.replace("new A(weight);", "new A(weight, row);")
        src = src.replace("members[start + digit].Get<A>() = default;", "members[start + digit].Get<A>() = new A(0, start + digit);")
    Path(mode+".plant.oracle.cs").write_text(src)
    Path(mode+".plant.program.cs").write_text(p)
```

## matrix.py

SHA-256: `461de794fe49bb6de6fab306df410041e2c60901f527510cbefc394eedf81e1b`

```python
import os, subprocess, time
from pathlib import Path
from concurrent.futures import ThreadPoolExecutor
dotnet = str(Path(os.environ["DOTNET_ROOT"], "dotnet").resolve())
meth = ("One","Two","Four","Filter")
modes = ("stock.plant","quadratic.plant","candidate.plant")
cases = [(m,d,0,"",0) for m in ("stock","candidate") for d in (1,4)]
cases += [(m,d,r,method,plant) for m in modes for d,r in ((1,0),(4,1)) for method,plant in [("",0)]+[(n,p) for n in meth for p in (1,2)]]
def run(case):
 m,d,r,n,p=case
 env=os.environ|dict(DOTNET_PROCESSOR_COUNT=str(d),REVERSE=str(r),METHOD=n,PLANT=str(p),DOTNET_DbgEnableMiniDump="0")
 begin=time.monotonic()
 x=subprocess.run([dotnet,m+".dll","--check"],env=env,capture_output=True,text=True,timeout=90)
 sec=time.monotonic()-begin
 target={"One":"one-component","Two":"two-component","Four":"four-component","Filter":"filter"}.get(n,"")
 ok=(x.returncode!=0 and target+" membership" in x.stderr) if m=="candidate.plant" and p else (x.returncode==0 and x.stdout.startswith("PASS:"))
 Path(f"run-{m}-{d}-{r}-{n or 'clean'}-{p}.log").write_text(f"exit={x.returncode}\n"+x.stdout+x.stderr)
 return (ok,m,d,r,n or "clean",p,x.returncode,round(sec,3))
with ThreadPoolExecutor(max_workers=2) as pool:
 rows=list(pool.map(run,cases))
for row in rows: print(*row,sep="\t")
assert all(row[0] for row in rows)
print(f"PASS {len(rows)}/{len(rows)}")
```

## Saved outcome rows (wall seconds omitted)

```text
True	stock	1	0	clean	0	0
True	stock	4	0	clean	0	0
True	candidate	1	0	clean	0	0
True	candidate	4	0	clean	0	0
True	stock.plant	1	0	clean	0	0
True	stock.plant	1	0	One	1	0
True	stock.plant	1	0	One	2	0
True	stock.plant	1	0	Two	1	0
True	stock.plant	1	0	Two	2	0
True	stock.plant	1	0	Four	1	0
True	stock.plant	1	0	Four	2	0
True	stock.plant	1	0	Filter	1	0
True	stock.plant	1	0	Filter	2	0
True	stock.plant	4	1	clean	0	0
True	stock.plant	4	1	One	1	0
True	stock.plant	4	1	One	2	0
True	stock.plant	4	1	Two	1	0
True	stock.plant	4	1	Two	2	0
True	stock.plant	4	1	Four	1	0
True	stock.plant	4	1	Four	2	0
True	stock.plant	4	1	Filter	1	0
True	stock.plant	4	1	Filter	2	0
True	quadratic.plant	1	0	clean	0	0
True	quadratic.plant	1	0	One	1	0
True	quadratic.plant	1	0	One	2	0
True	quadratic.plant	1	0	Two	1	0
True	quadratic.plant	1	0	Two	2	0
True	quadratic.plant	1	0	Four	1	0
True	quadratic.plant	1	0	Four	2	0
True	quadratic.plant	1	0	Filter	1	0
True	quadratic.plant	1	0	Filter	2	0
True	quadratic.plant	4	1	clean	0	0
True	quadratic.plant	4	1	One	1	0
True	quadratic.plant	4	1	One	2	0
True	quadratic.plant	4	1	Two	1	0
True	quadratic.plant	4	1	Two	2	0
True	quadratic.plant	4	1	Four	1	0
True	quadratic.plant	4	1	Four	2	0
True	quadratic.plant	4	1	Filter	1	0
True	quadratic.plant	4	1	Filter	2	0
True	candidate.plant	1	0	clean	0	0
True	candidate.plant	1	0	One	1	-6
True	candidate.plant	1	0	One	2	-6
True	candidate.plant	1	0	Two	1	-6
True	candidate.plant	1	0	Two	2	-6
True	candidate.plant	1	0	Four	1	-6
True	candidate.plant	1	0	Four	2	-6
True	candidate.plant	1	0	Filter	1	-6
True	candidate.plant	1	0	Filter	2	-6
True	candidate.plant	4	1	clean	0	0
True	candidate.plant	4	1	One	1	-6
True	candidate.plant	4	1	One	2	-6
True	candidate.plant	4	1	Two	1	-6
True	candidate.plant	4	1	Two	2	-6
True	candidate.plant	4	1	Four	1	-6
True	candidate.plant	4	1	Four	2	-6
True	candidate.plant	4	1	Filter	1	-6
True	candidate.plant	4	1	Filter	2	-6
PASS 58/58
```
