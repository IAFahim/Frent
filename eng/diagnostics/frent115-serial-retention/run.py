#!/usr/bin/env python3
import hashlib
import json
import os
import pathlib
import re
import subprocess
import sys
import xml.etree.ElementTree as ET
import uuid
from collections import Counter

BASE = "18977c502efa896783a7813065835496a93af394"
CANDIDATE = "43d66cc561cdbdd2ce7feba1d19a2e0a9caef40c"
BRANCH = "refs/heads/ci/115-serial-retention-43d66cc5"
REPO = "IAFahim/Frent"
PREFIX = "eng/diagnostics/frent115-serial-retention"
WORKFLOW = ".github/workflows/frent115-serial-retention-diagnostic.yml"
FIXTURE = "Frent.Native.Entities.Tests/SerialForMixedPoolDiagnosticTests.cs"
OLD_FIXTURE = "Frent.Native.Entities.Tests/ScheduledForTempScopeTests.cs"
OLD_FIXTURE_SHA = "2c4a772e108da596e98cad7e3b301e17ec0ebc07b98bb7bad2ea91e1732bcdc5"
JOBS = "Frent.Native.Entities/Jobs/Jobs.cs"
CLASS = "UnityCompatTests.SerialForMixedPoolDiagnosticTests"
METHOD = "FirstMixedRouteAndWarmedRoutesReportActualPoolRetention"
PROJECT = "Frent.Native.Entities.Tests/Frent.Native.Entities.Tests.csproj"
FIXTURE_SHA = "79c4f825b0515ddf894035d8b1fc55d69f8f6d7414cc22f090ada877489ee4f0"
ARMS = {
    "prerequisite": (BASE, "a9cd8129e72ad98b5216ba8ba29ce8a57b53e232", "d055c24375c2d6312071b2bbda0faf3400c305d0", "4a382bb2b65f56420c5c8655590b3fd70702f6fd"),
    "candidate": (CANDIDATE, "ba30bea84c6f650d07aee62b96cdc64d29357993", "aafc5ed851ebcdc25fe9d9ee3627fa1be51beb36", "aa842c5853b0b7baa51e8da62c9b2eef58c127ce"),
}
GRAPH = json.loads(r'''{
  "Frent.Native": {
    "downloadDependencies": {
      "net10.0": [],
      "net8.0": [
        {
          "name": "Microsoft.AspNetCore.App.Ref",
          "version": "[8.0.33, 8.0.33]"
        },
        {
          "name": "Microsoft.NETCore.App.Ref",
          "version": "[8.0.33, 8.0.33]"
        }
      ],
      "netstandard2.1": [
        {
          "name": "NETStandard.Library.Ref",
          "version": "[2.1.0, 2.1.0]"
        }
      ]
    },
    "libraries": {
      "Microsoft.NET.ILLink.Tasks/10.0.14": [
        "package",
        "YlTamXppEQls6DYWt7RdUuwWDb0lyw/vXCaGeQpLCpsLmfwGuCkOz/vIGgMTV7ECsJcavkCOkxZXv9s8rdAHkQ=="
      ],
      "Microsoft.NET.ILLink.Tasks/8.0.33": [
        "package",
        "dG9SM/0/zOTIE1UvSrveD1iDyEJjThqPqSnreExgqQWSoGWvze0esDi0faRk3C44IO1kqCeEX6AeCxWmBOppfw=="
      ]
    },
    "targets": [
      "net10.0",
      "net8.0",
      "netstandard2.1"
    ]
  },
  "Frent.Native.Entities": {
    "downloadDependencies": {
      "net10.0": []
    },
    "libraries": {
      "Frent.Native/0.1.0-alpha": [
        "project",
        null
      ]
    },
    "targets": [
      "net10.0"
    ]
  },
  "Frent.Native.Entities.Generator": {
    "downloadDependencies": {
      "netstandard2.0": []
    },
    "libraries": {
      "Microsoft.CodeAnalysis.Analyzers/3.3.4": [
        "package",
        "AxkxcPR+rheX0SmvpLVIGLhOUXAKG56a64kV9VQZ4y9gR9ZmPXnqZvHJnmwLSwzrEP6junUF11vuc+aqo5r68g=="
      ],
      "Microsoft.CodeAnalysis.CSharp/4.3.0": [
        "package",
        "0PU4a2h7L6N9SlF/oNHwj2A/+n0LK/7n6PEGvXyIZq8hc7r/TztB+47mhVLvapT6bWSV7nMT78cNxbQuC6tk6g=="
      ],
      "Microsoft.CodeAnalysis.Common/4.3.0": [
        "package",
        "Hhaw6DKZHiR+vgOdIqvndfUntJhmDR7MjylUJ55EvWtDyJFLDf2eij8r9tcwXP35FLD+bVNNCO0+KIYuvJjNnA=="
      ],
      "Microsoft.NETCore.Platforms/1.1.0": [
        "package",
        "kz0PEW2lhqygehI/d6XsPCQzD7ff7gUJaVGPVETX611eadGsA3A877GdSlU0LRVMCTH/+P3o2iDTak+S08V2+A=="
      ],
      "NETStandard.Library/2.0.3": [
        "package",
        "st47PosZSHrjECdjeIzZQbzivYBJFv6P2nv4cj2ypdI204DO+vZ7l5raGMiX4eXMJ53RfOIg+/s4DHVZ54Nu2A=="
      ],
      "System.Buffers/4.5.1": [
        "package",
        "Rw7ijyl1qqRS0YQD/WycNst8hUUMgrMH4FCn1nNm27M4VxchZ1js3fVjQaANHO5f3sN4isvP4a+Met9Y4YomAg=="
      ],
      "System.Collections.Immutable/6.0.0": [
        "package",
        "l4zZJ1WU2hqpQQHXz1rvC3etVZN+2DLmQMO79FhOTZHMn8tDRr+WU287sbomD0BETlmKDn0ygUgVy9k5xkkJdA=="
      ],
      "System.Memory/4.5.4": [
        "package",
        "1MbJTHS1lZ4bS4FmsJjnuGJOu88ZzTT2rLvrhW7Ygic+pC0NWA+3hgAen0HRdsocuQXCkUTdFn9yHJJhsijDXw=="
      ],
      "System.Numerics.Vectors/4.4.0": [
        "package",
        "UiLzLW+Lw6HLed1Hcg+8jSRttrbuXv7DANVj0DkL9g6EnnzbL75EB7EWsw5uRbhxd/4YdG8li5XizGWepmG3PQ=="
      ],
      "System.Reflection.Metadata/5.0.0": [
        "package",
        "5NecZgXktdGg34rh1OenY1rFNDCI8xSjFr+Z4OU4cU06AQHUdRnIIEeWENu3Wl4YowbzkymAIMvi3WyK9U53pQ=="
      ],
      "System.Runtime.CompilerServices.Unsafe/6.0.0": [
        "package",
        "/iUeP3tq1S0XdNNoMz5C9twLSrM/TH+qElHkXWaPvuNOt+99G75NrV0OS2EqHx5wMN7popYjpc8oTjC1y16DLg=="
      ],
      "System.Text.Encoding.CodePages/6.0.0": [
        "package",
        "ZFCILZuOvtKPauZ/j/swhvw68ZRi9ATCfvGbk1QfydmcXBkIWecWKn/250UH7rahZ5OoDBaiAudJtPvLwzw85A=="
      ],
      "System.Threading.Tasks.Extensions/4.5.4": [
        "package",
        "zteT+G8xuGu6mS+mzDzYXbzS7rd3K6Fjb9RiZlYlJPam2/hU7JCBZBVEcywNuR+oZ1ncTvc/cq0faRr3P01OVg=="
      ]
    },
    "targets": [
      "netstandard2.0"
    ]
  },
  "Frent.Native.Entities.Tests": {
    "downloadDependencies": {
      "net10.0": []
    },
    "libraries": {
      "Frent.Native.Entities/1.0.0": [
        "project",
        null
      ],
      "Frent.Native/0.1.0-alpha": [
        "project",
        null
      ],
      "Microsoft.CodeCoverage/17.8.0": [
        "package",
        "KC8SXWbGIdoFVdlxKk9WHccm0llm9HypcHMLUUFabRiTS3SO2fQXNZfdiF3qkEdTJhbRrxhdRxjL4jbtwPq4Ew=="
      ],
      "Microsoft.NET.Test.Sdk/17.8.0": [
        "package",
        "BmTYGbD/YuDHmApIENdoyN1jCk0Rj1fJB0+B/fVekyTdVidr91IlzhqzytiUgaEAzL1ZJcYCme0MeBMYvJVzvw=="
      ],
      "Microsoft.NETCore.Platforms/1.1.0": [
        "package",
        "kz0PEW2lhqygehI/d6XsPCQzD7ff7gUJaVGPVETX611eadGsA3A877GdSlU0LRVMCTH/+P3o2iDTak+S08V2+A=="
      ],
      "Microsoft.TestPlatform.ObjectModel/17.8.0": [
        "package",
        "AYy6vlpGMfz5kOFq99L93RGbqftW/8eQTqjT9iGXW6s9MRP3UdtY8idJ8rJcjeSja8A18IhIro5YnH3uv1nz4g=="
      ],
      "Microsoft.TestPlatform.TestHost/17.8.0": [
        "package",
        "9ivcl/7SGRmOT0YYrHQGohWiT5YCpkmy/UEzldfVisLm6QxbLaK3FAJqZXI34rnRLmqqDCeMQxKINwmKwAPiDw=="
      ],
      "NETStandard.Library/2.0.0": [
        "package",
        "7jnbRU+L08FXKMxqUflxEXtVymWvNOrS8yHgu9s6EM8Anr6T/wIX4nZ08j/u3Asz+tCufp3YVwFSEvFTPYmBPA=="
      ],
      "NUnit.Analyzers/3.9.0": [
        "package",
        "8bGAEljlBnzR+uU8oGQhTVKnbgBw1Mo71qjVkgzHdvtUkiB5XOIDyjAcS4KUo/j+F2Zv/xBUZRkCWXmejx4bfA=="
      ],
      "NUnit/3.14.0": [
        "package",
        "R7iPwD7kbOaP3o2zldWJbWeMQAvDKD0uld27QvA3PAALl1unl7x0v2J7eGiJOYjimV/BuGT4VJmr45RjS7z4LA=="
      ],
      "NUnit3TestAdapter/4.5.0": [
        "package",
        "s8JpqTe9bI2f49Pfr3dFRfoVSuFQyraTj68c3XXjIS/MRGvvkLnrg6RLqnTjdShX+AdFUCCU/4Xex58AdUfs6A=="
      ],
      "Newtonsoft.Json/13.0.1": [
        "package",
        "ppPFpBcvxdsfUonNcvITKqLl3bqxWbDCZIzDWHzjpdAHRFfZe0Dw9HmA0+za13IdyrgJwpkDTDA9fHaxOrt20A=="
      ],
      "NuGet.Frameworks/6.5.0": [
        "package",
        "QWINE2x3MbTODsWT1Gh71GaGb5icBz4chS8VYvTgsBnsi8esgN6wtHhydd7fvToWECYGq7T4cgBBDiKD/363fg=="
      ]
    },
    "targets": [
      "net10.0"
    ]
  }
}''')
NS = "{http://microsoft.com/schemas/VisualStudio/TeamTest/2010}"

def require(pred, detail):
    if not pred:
        raise RuntimeError(detail)

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def git(root, *args):
    return subprocess.check_output(["git", "-C", str(root), *args], text=True).rstrip("\n")

def write_json(path, data):
    with path.open("x") as out:
        json.dump(data, out, sort_keys=True, indent=2)
        out.write("\n")

def run(args, cwd, log, env, expected=0):
    with log.open("xb") as out:
        result = subprocess.run(args, cwd=cwd, env=env, stdout=out, stderr=subprocess.STDOUT)
    raw = log.read_text(errors="replace")
    print(raw, end="" if raw.endswith("\n") else "\n", flush=True)
    write_json(log.with_suffix(".exit.json"), {"argv": [str(x) for x in args], "exit": result.returncode})
    require(result.returncode == expected, f"{log.name}: exit {result.returncode}, expected {expected}")
    return raw

def marker_text(stdout):
    return "\n".join(" ".join(line.split()) for line in stdout.splitlines() if line.strip())

def canonical_guid(value):
    require(isinstance(value,str) and re.fullmatch(r"[0-9a-fA-F]{8}-(?:[0-9a-fA-F]{4}-){3}[0-9a-fA-F]{12}",value)
            and uuid.UUID(value).int != 0, ("invalid GUID",value))
    return str(uuid.UUID(value))

def child_tags(node,names):
    return node is not None and Counter(x.tag for x in node)==Counter(NS+n for n in names)

def singleton(parent, tag):
    found = parent.findall(NS+tag)
    require(len(found)==1, ("missing or duplicate TRX field", tag))
    return found[0]

def parse_decimal(word):
    require(re.fullmatch(r"0|[1-9][0-9]*",word) is not None, ("invalid nonnegative integer",word))
    value=int(word)
    require(value<=2**63-1, ("counter beyond Int64",value))
    return value

def exact_markers(stdout,fixed):
    marker=marker_text(stdout)
    lines=marker.splitlines()
    require(len(lines)==2, "two distinct ordered cohorts required")
    found={}
    previous_last=None
    for serial_first,line in zip((True,False),lines):
        words=line.split(" ")
        require(len(words)==16 and words[:3]==["FRENT115_POOL",str(serial_first),str(fixed)],
                ("cohort identity/shape",words))
        before,first,cross,last,first_id,second_id,first_slots,second_slots,first_cold,cross_cold,cross_repeat=map(parse_decimal,words[3:14])
        extra=1 if fixed else 0
        require(before>=1+extra and before<=2**31-4 and first==before+1 and cross==first+extra and last==cross
                and first_id==before and second_id==before+extra and first_slots==second_slots==64,
                ("unexpected pool/registry identity",words))
        require(previous_last is None or before==previous_last, ("unexpected intervening registry growth",words))
        previous_last=last
        pre=words[14].split(",")
        post=words[15].split(",")
        require(len(pre)==4 and len(post)==8 and all(parse_decimal(x)==0 for x in pre+post),
                ("warm scheduling allocation or sample census",words))
        found["serialFirst" if serial_first else "parallelFirst"]={
            "split":fixed,"registryBefore":before,"registryFirst":first,"registryCross":cross,"registryLast":last,
            "firstItemId":first_id,"secondItemId":second_id,"firstStackLength":first_slots,"secondStackLength":second_slots,
            "firstColdBytes":first_cold,"crossColdBytes":cross_cold,"crossRepeatBytes":cross_repeat,
            "firstWarmBytes":[int(x) for x in pre],"bothWarmBytes":[int(x) for x in post]}
    return marker,found

def parse_trx(path,image,fixed):
    image=image.resolve()
    require(str(image).endswith("/Frent.Native.Entities.Tests/bin/Release/net10.0/Frent.Native.Entities.Tests.dll"),"unexpected image layout")
    root=ET.parse(path).getroot()
    require(root.tag==NS+"TestRun","TRX namespace")
    run_id=canonical_guid(root.get("id"))
    summary=singleton(root,"ResultSummary")
    require(summary.get("outcome")=="Completed"
            and child_tags(summary,["Counters","Output","RunInfos"]),"TRX summary")
    summary_out=singleton(summary,"Output")
    require(child_tags(summary_out,["StdOut"]),"unexpected summary output fields")
    banner=[line.strip() for line in summary_out.findtext(NS+"StdOut","").splitlines() if line.strip()]
    require(banner==["NUnit Adapter 4.5.0.0: Test execution started",
                     f"Running selected tests in {image}",
                     "NUnit3TestExecutor discovered 1 of 1 NUnit test cases using Current Discovery mode, Non-Explicit run",
                     "NUnit Adapter 4.5.0.0: Test execution complete"], ("discovery banner",banner))
    counters=singleton(summary,"Counters").attrib
    counter_keys={"total","executed","passed","failed","error","timeout","aborted","inconclusive","passedButRunAborted",
                  "notRunnable","notExecuted","disconnected","warning","completed","inProgress","pending"}
    require(set(counters)==counter_keys
            and all(int(counters[k])==v for k,v in {"total":1,"executed":1,"passed":1,"failed":0}.items())
            and all(int(v)==0 for k,v in counters.items() if k not in {"total","executed","passed","failed"}),counters)
    rows=singleton(root,"Results")
    defs=singleton(root,"TestDefinitions")
    entries=singleton(root,"TestEntries")
    require(child_tags(rows,["UnitTestResult"]) and child_tags(defs,["UnitTest"])
            and child_tags(entries,["TestEntry"]),"TRX result/definition/entry shape")
    row,definition,entry=rows[0],defs[0],entries[0]
    tid,eid=canonical_guid(row.get("testId")),canonical_guid(row.get("executionId"))
    require(row.get("testName")==METHOD and row.get("outcome")=="Passed"
            and canonical_guid(definition.get("id"))==canonical_guid(entry.get("testId"))==tid
            and canonical_guid(entry.get("executionId"))==eid, "TRX row identity")
    meth=singleton(definition,"TestMethod")
    require(child_tags(definition,["Execution","TestMethod"]) and definition.get("name")==METHOD
            and definition.get("storage")==str(image).lower()
            and canonical_guid(singleton(definition,"Execution").get("id"))==eid
            and meth.get("className")==CLASS and meth.get("name")==METHOD
            and meth.get("adapterTypeName")=="executor://nunit3testexecutor/"
            and meth.get("codeBase")==str(image), "TRX definition")
    out=singleton(row,"Output")
    require(child_tags(out,["StdOut"]),"unexpected row output or error")
    marker,cohorts=exact_markers(out.findtext(NS+"StdOut",""),fixed)
    infos=singleton(summary,"RunInfos")
    require(child_tags(infos,["RunInfo"]) and root.findall(".//"+NS+"RunInfo")==list(infos),
            "unexpected RunInfo census")
    item=infos[0]
    require(item.get("outcome")=="Warning" and child_tags(item,["Text"])
            and marker_text(item.findtext(NS+"Text",""))==marker, ("unexpected warning/output",item.attrib))
    return {"passed":1,"failed":0,"runId":run_id,"executionIds":[eid],
            "ids":{METHOD:tid},"cohorts":cohorts,"marker":marker,"trxSha256":sha(path)}

def event_guard(helper):
    event = json.loads(pathlib.Path(os.environ["GITHUB_EVENT_PATH"]).read_text())
    head = os.environ["GITHUB_SHA"]
    require(os.environ.get("GITHUB_REPOSITORY") == REPO and os.environ.get("GITHUB_EVENT_NAME") == "push"
            and os.environ.get("GITHUB_REF") == BRANCH and os.environ.get("GITHUB_RUN_ATTEMPT") == "1"
            and event.get("ref") == BRANCH and event.get("created") is True and event.get("forced") is False
            and event.get("deleted") is False and event.get("before") == "0"*40 and event.get("after") == head,
            "not the single permitted first-push event")
    require(git(helper,"rev-list","--parents","-n","1","HEAD").split() == [head,BASE], "helper sole parent")
    require(not git(helper,"status","--porcelain","--untracked-files=all"), "helper checkout dirty")
    expected = {"A\t"+p for p in [WORKFLOW,PREFIX+"/run.py",PREFIX+"/fixture.cs.txt"]}
    require(set(git(helper,"diff-tree","-r","--no-commit-id","--name-status",BASE,head).splitlines()) == expected,
            "helper must add exactly three diagnostic files")
    return head

def image_inventory(root):
    require(root.is_dir() and not root.is_symlink(), "missing image")
    files = {}
    for p in root.rglob("*"):
        require(not p.is_symlink(), ("symlink in image",str(p)))
        if p.is_file():
            files[str(p.relative_to(root))] = [p.stat().st_size,sha(p)]
    require(all(x in files for x in ["Frent.Native.Entities.Tests.dll","Frent.Native.Entities.Tests.deps.json",
                "Frent.Native.Entities.Tests.runtimeconfig.json","Frent.Native.Entities.dll","Frent.Native.dll",
                "nunit.framework.dll","NUnit3.TestAdapter.dll","testhost.dll"]), "test image incomplete")
    return files

def verify_graph(source, receipt, cache, config, capture):
    projections, hashes = {}, {}
    restore_edges = {"Frent.Native":[], "Frent.Native.Entities":["Frent.Native"],
                     "Frent.Native.Entities.Generator":[], "Frent.Native.Entities.Tests":["Frent.Native.Entities"]}
    source_refs = {
        "Frent.Native": [{"Include":"Burst/Unity.Burst.csproj","PrivateAssets":"all"}],
        "Frent.Native.Entities":[{"Include":"..\\Frent.Native\\Frent.Native.csproj","SetTargetFramework":"TargetFramework=net10.0"}],
        "Frent.Native.Entities.Generator":[],
        "Frent.Native.Entities.Tests":[{"Include":"..\\Frent.Native.Entities\\Frent.Native.Entities.csproj"},
               {"Include":"..\\Frent.Native.Entities.Generator\\Frent.Native.Entities.Generator.csproj",
                "OutputItemType":"Analyzer","ReferenceOutputAssembly":"false"}],
    }
    for name,want in GRAPH.items():
        project = source/name/(name+".csproj")
        project_xml = ET.parse(project).getroot()
        require([x.attrib for x in project_xml.findall(".//ProjectReference")] == source_refs[name],
                ("source project-reference graph drift",name))
        if name == "Frent.Native":
            groups = [g for g in project_xml.findall("./ItemGroup") if g.find("ProjectReference") is not None]
            require(len(groups)==1 and groups[0].get("Condition") == "'$(FrentBurst)' == 'true'", "Burst conditional edge drift")
        path = source/name/"obj/project.assets.json"
        raw = path.read_bytes()
        value = json.loads(raw)
        got = {"targets":sorted(value["targets"]),
               "libraries":{k:[v["type"],v.get("sha512")] for k,v in value["libraries"].items()},
               "downloadDependencies":{k:v.get("downloadDependencies",[]) for k,v in value["project"]["frameworks"].items()}}
        require(got == want, ("restore graph drift",name))
        restore = value["project"]["restore"]
        require({pathlib.Path(x).resolve() for x in value["packageFolders"]} == {cache}
                and pathlib.Path(restore["packagesPath"]).resolve() == cache
                and {pathlib.Path(x).resolve() for x in restore["configFilePaths"]} == {config}
                and not restore.get("fallbackFolders")
                and set(restore["sources"]) == {"https://api.nuget.org/v3/index.json"}
                and restore["projectName"] == name
                and restore["projectPath"] == restore["projectUniqueName"] == str(project)
                and restore["outputPath"].rstrip("/") == str(source/name/"obj"), ("restore source/cache/project drift",name))
        frameworks = restore["frameworks"]
        require(set(frameworks) == set(want["downloadDependencies"]), ("restore framework census",name))
        for tfm, framework in frameworks.items():
            refs = {str(source/ref/(ref+".csproj")):{"projectPath":str(source/ref/(ref+".csproj"))}
                    for ref in restore_edges[name]}
            require(framework.get("framework") == framework.get("targetAlias") == tfm
                    and framework.get("projectReferences") == refs, ("restore project references",name,tfm))
        projections[name] = value["targets"]
        dest = receipt/(name+".project.assets.json")
        if capture:
            with dest.open("xb") as f:
                f.write(raw)
        else:
            require(dest.read_bytes() == raw, ("retained/actual project assets differ",name))
        hashes[name] = hashlib.sha256(raw).hexdigest()
    return projections,hashes

def sdk_identity(sdk):
    paths = ["dotnet","host/fxr/10.0.14/libhostfxr.so","shared/Microsoft.NETCore.App/10.0.14/libcoreclr.so",
             "shared/Microsoft.NETCore.App/10.0.14/libhostpolicy.so","sdk/10.0.403/Roslyn/bincore/csc.dll"]
    return {p: [ (sdk/p).stat().st_size, sha(sdk/p) ] for p in paths}

def source_custody(source, arm):
    commit,tree,projected,jobs_sha = ARMS[arm]
    require(git(source,"rev-parse","HEAD") == commit and git(source,"rev-parse","HEAD^{tree}") == tree
            and git(source,"write-tree") == projected and not git(source,"diff","--name-only")
            and not git(source,"ls-files","--others","--exclude-standard")
            and git(source,"hash-object",JOBS) == jobs_sha and sha(source/FIXTURE) == FIXTURE_SHA,
            ("post-build source custody",arm))

def raw_custody(out):
    allowed = {"restore.log","restore.exit.json","build.log","build.exit.json","test.log","test.exit.json","focused.trx",
               "image-before.json","image-after.json","verdict.json"} | {name+".project.assets.json" for name in GRAPH}
    actual = {p.name for p in out.iterdir() if p.is_file() and not p.is_symlink()}
    require(actual == allowed and len(list(out.iterdir())) == len(allowed), ("unexpected receipt files",out,actual))
    return {name:sha(out/name) for name in sorted(allowed)}

def accept_run_identity(verdict, runs, executions):
    run_id = canonical_guid(verdict["runId"])
    ids = {canonical_guid(x) for x in verdict["executionIds"]}
    require(len(ids)==len(verdict["executionIds"])==1 and run_id not in runs and not executions.intersection(ids),
            "testhost run or execution IDs were reused")
    runs.add(run_id)
    executions.update(ids)

def ordinary_runtime_env(env):
    allowed={"DOTNET_ROOT","DOTNET_ROOT_X64","DOTNET_HOST_PATH","DOTNET_CLI_USE_MSBUILD_SERVER",
             "DOTNET_CLI_HOME","DOTNET_CLI_TELEMETRY_OPTOUT","DOTNET_NOLOGO","DOTNET_CLI_UI_LANGUAGE",
             "DOTNET_SKIP_FIRST_TIME_EXPERIENCE","DOTNET_MULTILEVEL_LOOKUP","DOTNET_INSTALL_DIR"}
    require(not env.get("LD_PRELOAD"),"unexpected runtime library preload")
    profile={}
    for key,value in env.items():
        upper=key.upper()
        if upper.startswith(("DOTNET_","COMPLUS_","CORECLR_","COREHOST_","COR_")):
            require(key==upper and upper in allowed, ("nonordinary runtime override",key))
            profile[key]=value
    return profile

def main():
    workspace = pathlib.Path(os.environ["GITHUB_WORKSPACE"]).resolve()
    helper = workspace/"diagnostic"
    head = event_guard(helper)
    payload = helper/PREFIX
    fixture = payload/"fixture.cs.txt"
    require(sha(fixture) == FIXTURE_SHA, "fixture pin")
    temp = pathlib.Path(os.environ["RUNNER_TEMP"]).resolve()
    sdk = temp/"frent115-retention-sdk"
    dotnet = sdk/"dotnet"
    receipt = temp/"frent115-retention-receipts"
    require(receipt.is_dir() and not receipt.is_symlink() and not any(receipt.iterdir()), "receipt not fresh")
    cache = temp/"frent115-retention-packages"
    config = temp/"frent115-retention-nuget.config"
    cache.mkdir()
    with config.open("x") as f:
        f.write('<configuration><packageSources><clear/><add key="nuget.org" value="https://api.nuget.org/v3/index.json"/></packageSources><fallbackPackageFolders><clear/></fallbackPackageFolders></configuration>\n')
    env = os.environ.copy()
    env.update({"DOTNET_ROOT":str(sdk),"DOTNET_ROOT_X64":str(sdk),"DOTNET_HOST_PATH":str(dotnet),
                "DOTNET_CLI_USE_MSBUILD_SERVER":"0","MSBUILDDISABLENODEREUSE":"1","DOTNET_CLI_HOME":str(temp/"frent115-retention-home"),
                "NUGET_PACKAGES":str(cache),"NUGET_HTTP_CACHE_PATH":str(temp/"frent115-retention-http"),
                "DOTNET_CLI_TELEMETRY_OPTOUT":"1","DOTNET_NOLOGO":"1","DOTNET_CLI_UI_LANGUAGE":"en-US",
                "LC_ALL":"C.UTF-8","LANG":"C.UTF-8"})
    runtime_profile=ordinary_runtime_env(env)
    require(os.uname().sysname == "Linux" and os.uname().machine == "x86_64", "wrong host architecture")
    info = run([str(dotnet),"--info"],helper,receipt/"sdk-info.log",env)
    versions = subprocess.check_output([str(dotnet),"--list-sdks"],cwd=helper,env=env,text=True)
    runtimes = subprocess.check_output([str(dotnet),"--list-runtimes"],cwd=helper,env=env,text=True)
    require([x.split()[0] for x in versions.splitlines()] == ["10.0.403"]
            and [x.split()[1] for x in runtimes.splitlines() if x.startswith("Microsoft.NETCore.App ")] == ["10.0.14"]
            and subprocess.check_output([str(dotnet),"--version"],cwd=helper,env=env,text=True).strip() == "10.0.403",
            "pinned SDK/runtime mismatch")
    sdk_hashes = sdk_identity(sdk)
    write_json(receipt/"START.json",{"sdkHashes":sdk_hashes,"helper":head,"helperTree":git(helper,"rev-parse","HEAD^{tree}"),
               "sdk":versions,"runtimes":runtimes,"runtimeProfile":runtime_profile,"fixtureSha256":sha(fixture)})
    root_raw = {name:sha(receipt/name) for name in ["START.json","sdk-info.log","sdk-info.exit.json"]}
    config_hash = sha(config)
    previous_graph, previous_ids, previous_adapter = None,None,None
    verdicts, retained, run_ids, execution_ids = {}, {}, set(), set()
    args = ["--disable-build-servers","-m:1","-nr:false","-p:UseSharedCompilation=false","-warnaserror"]
    for arm,(commit,tree,projected,jobs_sha) in ARMS.items():
        source = workspace/arm
        out = receipt/arm
        out.mkdir()
        require(git(source,"rev-parse","HEAD") == commit and git(source,"rev-parse","HEAD^{tree}") == tree
                and not git(source,"status","--porcelain","--untracked-files=all"), ("invalid checkout",arm))
        require(not (source/FIXTURE).exists() and all(not (source/name/k).exists() for name in GRAPH for k in ("obj","bin")),
                ("stale source/build state",arm))
        with (source/FIXTURE).open("xb") as f:
            f.write(fixture.read_bytes())
        require(git(source,"hash-object",JOBS) == jobs_sha and sha(source/FIXTURE) == FIXTURE_SHA, ("arm source identity",arm))
        if arm == "candidate":
            require(sha(source/OLD_FIXTURE)==OLD_FIXTURE_SHA, "published eight-case fixture drift")
        else:
            require(not (source/OLD_FIXTURE).exists(), "unexpected old fixture in prerequisite")
        git(source,"add","--",FIXTURE)
        require(git(source,"write-tree") == projected and not git(source,"diff","--name-only")
                and not git(source,"ls-files","--others","--exclude-standard"), ("arm staged projection",arm))
        run([str(dotnet),"restore",PROJECT,"--configfile",str(config),"--disable-parallel","-p:Configuration=Release",*args],source,out/"restore.log",env)
        graph, asset_hashes = verify_graph(source,out,cache,config,True)
        if previous_graph is not None:
            require(previous_graph == graph, "resolved package target graph differs across arms")
        previous_graph = graph
        buildlog = run([str(dotnet),"build",PROJECT,"-c","Release","--no-restore",*args],source,out/"build.log",env)
        require(re.search(r"(?m)^\s*0 Warning\(s\)\s*$",buildlog) and re.search(r"(?m)^\s*0 Error\(s\)\s*$",buildlog),
                ("missing clean build summary",arm))
        image = source/"Frent.Native.Entities.Tests/bin/Release/net10.0"
        before = image_inventory(image)
        for assembly in ("Frent.Native","Frent.Native.Entities"):
            own = source/assembly/"bin/Release/net10.0"/(assembly+".dll")
            require(sha(own) == before[assembly+".dll"][1], ("not same-arm product output",assembly))
        adapter = {k:before[k] for k in ("NUnit3.TestAdapter.dll","nunit.framework.dll","testhost.dll")}
        if previous_adapter is not None:
            require(adapter == previous_adapter, "adapter/framework image changed")
        previous_adapter = adapter
        write_json(out/"image-before.json",before)
        fixed = arm == "candidate"
        run([str(dotnet),"test",PROJECT,"-c","Release","--no-build","--no-restore",*args,
             "--filter","FullyQualifiedName~"+CLASS,"--logger","trx;LogFileName=focused.trx",
             "--results-directory",str(out),"--","RunConfiguration.TreatNoTestsAsError=true"],
            source,out/"test.log",env,expected=0)
        after = image_inventory(image)
        require(after == before, ("post-test image custody changed",arm))
        source_custody(source,arm)
        graph_after, assets_after = verify_graph(source,out,cache,config,False)
        require(graph_after == graph and assets_after == asset_hashes, ("post-test restore custody changed",arm))
        write_json(out/"image-after.json",after)
        verdict = parse_trx(out/"focused.trx",image/"Frent.Native.Entities.Tests.dll",fixed)
        if previous_ids is not None:
            require(previous_ids == verdict["ids"], "test IDs differ across arms")
        accept_run_identity(verdict,run_ids,execution_ids)
        previous_ids = verdict["ids"]
        verdict.update({"sourceCommit":commit,"sourceTree":tree,"fixtureTree":projected,"jobsGit":jobs_sha,
                        "image":before,"assetHashes":asset_hashes})
        write_json(out/"verdict.json",verdict)
        retained[arm] = {"verdict":verdict,"raw":raw_custody(out),"graph":graph}
        verdicts[arm] = {"passed":verdict["passed"],"failed":verdict["failed"],"tree":projected,
                         "trxSha256":verdict["trxSha256"],"runId":verdict["runId"],"cohorts":verdict["cohorts"]}
    terminal_runs, terminal_executions = set(), set()
    for arm in ARMS:
        source, out = workspace/arm, receipt/arm
        source_custody(source,arm)
        old = retained[arm]
        require(raw_custody(out) == old["raw"], ("retained raw receipt drift",arm))
        graph, hashes = verify_graph(source,out,cache,config,False)
        require(graph == old["graph"] and hashes == old["verdict"]["assetHashes"], ("terminal restore graph drift",arm))
        image = source/"Frent.Native.Entities.Tests/bin/Release/net10.0"
        actual = image_inventory(image)
        require(actual == old["verdict"]["image"] == json.loads((out/"image-before.json").read_text())
                == json.loads((out/"image-after.json").read_text()), ("terminal image drift",arm))
        for assembly in ("Frent.Native","Frent.Native.Entities"):
            require(sha(source/assembly/"bin/Release/net10.0"/(assembly+".dll")) == actual[assembly+".dll"][1],
                    ("terminal same-arm output drift",arm,assembly))
        rerendered = parse_trx(out/"focused.trx",image/"Frent.Native.Entities.Tests.dll",arm=="candidate")
        require(all(old["verdict"][key] == value for key,value in rerendered.items())
                and json.loads((out/"verdict.json").read_text()) == old["verdict"]
                and rerendered["ids"] == previous_ids, ("terminal raw verdict drift",arm))
        accept_run_identity(rerendered,terminal_runs,terminal_executions)
    require(terminal_runs == run_ids and terminal_executions == execution_ids and len(run_ids)==2 and len(execution_ids)==2
            and sdk_identity(sdk)==sdk_hashes and event_guard(helper)==head and sha(config)==config_hash
            and ordinary_runtime_env(env)==runtime_profile
            and set(p.name for p in receipt.iterdir()) == (set(ARMS)|set(root_raw))
            and all(sha(receipt/name)==digest for name,digest in root_raw.items()), "terminal host/helper/run custody")
    comparisons={}
    for cohort in ("serialFirst","parallelFirst"):
        old=verdicts["prerequisite"]["cohorts"][cohort]
        new=verdicts["candidate"]["cohorts"][cohort]
        require(old["split"] is False and new["split"] is True, "cohort arm mismatch")
        comparisons[cohort]={"prerequisiteCrossColdBytes":old["crossColdBytes"],
                             "candidateCrossColdBytes":new["crossColdBytes"],
                             "candidateMinusPrerequisiteCrossColdBytes":new["crossColdBytes"]-old["crossColdBytes"]}
    write_json(receipt/"TERMINAL.json",{"scope":"same-T serial/parallel standalone retained pool and warm scheduling allocation only",
                                        "arms":verdicts,"crossColdScheduleComparison":comparisons,
                                        "noWallTiming":True,"noMergeQualification":True,
                                        "noFullSuite":True,"noNativeOrUnity":True,"helper":head,
                                        "sdkHashes":sdk_hashes,"runtimeProfile":runtime_profile,"rootRaw":root_raw,"nugetConfigSha256":config_hash,
                                        "verifiedRaw":{a:v["raw"] for a,v in retained.items()}})
    print("Exact structural diagnostic: unchanged #112 shared, published #115 split, both strict warm Schedule windows zero; no timing or adoption claim",flush=True)

if __name__ == "__main__":
    main()
