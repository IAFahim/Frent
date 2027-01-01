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

BASE = "43d66cc561cdbdd2ce7feba1d19a2e0a9caef40c"
BASE_TREE = "ba30bea84c6f650d07aee62b96cdc64d29357993"
BRANCH = "refs/heads/ci/115-shared-for-e02b6412"
REPO = "IAFahim/Frent"
PREFIX = "eng/diagnostics/frent115-shared-for"
WORKFLOW = ".github/workflows/frent115-shared-for-diagnostic.yml"
FIXTURE = "Frent.Native.Entities.Tests/SerialForMixedPoolDiagnosticTests.cs"
SERIAL_FIXTURE = "Frent.Native.Entities.Tests/ScheduledForTempScopeTests.cs"
SERIAL_FIXTURE_SHA = "2c4a772e108da596e98cad7e3b301e17ec0ebc07b98bb7bad2ea91e1732bcdc5"
FAULT_FIXTURE = "Frent.Native.Entities.Tests/SerialScheduledForFaultScopeTests.cs"
ROUTE_FIXTURE = "Frent.Native.Entities.Tests/SharedScheduledForRouteTests.cs"
JOBS = "Frent.Native.Entities/Jobs/Jobs.cs"
CLASS = "UnityCompatTests.SerialForMixedPoolDiagnosticTests"
METHOD = "FirstMixedRouteAndWarmedRoutesReportActualPoolRetention"
SERIAL_CLASS = "UnityCompatTests.ScheduledForTempScopeTests"
SERIAL_METHODS = ("SerialScheduledForOwnsTempAcrossIndicesUntilCompletion", "SerialScheduledForReleasesIndependentTempAtCompletion")
FAULT_CLASS = "UnityCompatTests.SerialScheduledForFaultScopeTests"
FAULT_METHODS = ("ScheduledSerialThrowReleasesTempAndKeepsCaller", "ADirectParentKeepsScopeAfterFaultingSerialChild")
ROUTE_CLASS = "UnityCompatTests.SharedScheduledForRouteTests"
ROUTE_LABELS = {"ParallelOnlyKeepsOrdinaryTempEvenForOneRange(0,1)", "ParallelOnlyKeepsOrdinaryTempEvenForOneRange(1,1)",
                "ParallelOnlyKeepsOrdinaryTempEvenForOneRange(4,128)", "ParallelOnlyKeepsOrdinaryTempEvenForOneRange(4,1)",
                "AlternatingRoutesKeepTheirOwnScopeAcrossScheduledFaults(False)", "AlternatingRoutesKeepTheirOwnScopeAcrossScheduledFaults(True)",
                "TwoPendingRoutesOfOneJobTypeKeepIndependentModes"}
PROJECT = "Frent.Native.Entities.Tests/Frent.Native.Entities.Tests.csproj"
PAYLOADS = {
    "retention.cs.txt": (FIXTURE, "11dae750cb664cf8f25078f90f0cfd849441d627", "79c4f825b0515ddf894035d8b1fc55d69f8f6d7414cc22f090ada877489ee4f0"),
    "fault.cs.txt": (FAULT_FIXTURE, "e8a4f9ecbe8a02e329b11e6b1b17593e3a796ada", "9924170bf0c01cab69235bf76ac4c12e3d10a1ab83e2efc4f6074a897601311a"),
    "routes.cs.txt": (ROUTE_FIXTURE, "309416490db2f92539aaae57ea1127e3ce516a2e", "ba3b3801ab72a47c828aacdf25e81680d4d069508b577f0458b3d9dafbc73724"),
    "shared-jobs.cs.txt": (JOBS, "e02b6412600334081c08b1512215a521e73c05d1", "e0e6f17d3f7dcb76ec64ada846e78c53cabda0eb338ac945ece5d492d708dfe5"),
}
STOCK_JOBS = "aa842c5853b0b7baa51e8da62c9b2eef58c127ce"
STOCK_JOBS_SHA = "2107207f0673b6cfc114d388f1ebb2a0f9fa90a3d3f64b32f39a436edfe859cd"
ARMS = {
    "stock": ("f985afc0cf62da7dd92dee53a997387bdadde4a7", STOCK_JOBS, True),
    "shared": ("94a6e47f60467a791112760a113aeadb6125b5e2", "e02b6412600334081c08b1512215a521e73c05d1", False),
}
SUITES = {
    "retention": (CLASS, 1),
    "serial": (SERIAL_CLASS, 8),
    "fault": (FAULT_CLASS, 6),
    "routes": (ROUTE_CLASS, 7),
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
    write_json(log.with_suffix(".exit.json"), {"argv": [str(x) for x in args], "exit": result.returncode})
    print(f"{log.name}: exit {result.returncode}, sha256 {sha(log)}",flush=True)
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

def retention_markers(stdout,fixed):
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

def parse_retention(path,image,fixed):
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
    marker,cohorts=retention_markers(out.findtext(NS+"StdOut",""),fixed)
    infos=singleton(summary,"RunInfos")
    require(child_tags(infos,["RunInfo"]) and root.findall(".//"+NS+"RunInfo")==list(infos),
            "unexpected RunInfo census")
    item=infos[0]
    require(item.get("outcome")=="Warning" and child_tags(item,["Text"])
            and marker_text(item.findtext(NS+"Text",""))==marker, ("unexpected warning/output",item.attrib))
    return {"passed":1,"failed":0,"runId":run_id,"executionIds":[eid],
            "ids":{METHOD:tid},"cohorts":cohorts,"marker":marker,"trxSha256":sha(path)}

def serial_case_name(method, byref, dispose):
    return f"{method}({byref},{dispose})"

def serial_markers(method, byref, dispose, fixed, stdout):
    lines = [x.strip().split() for x in stdout.splitlines() if x.strip()]
    assert_end = [0, 0] if dispose else [1, 12]
    final = [0, 0] if (fixed or dispose) else [1, 12]
    arg = [str(byref), str(dispose)]
    if method == SERIAL_METHODS[0]:
        require(len(lines) == 4, ("multi row marker count", lines))
        thread = None
        for i, value in enumerate((101, 103, 106)):
            line = lines[i]
            require(line[:4] == ["FRENT_SERIAL_FOR_STEP", *arg, str(i)] and len(line) == 13,
                    ("multi marker identity", line))
            values = list(map(int, line[4:]))
            require(values[:7] == [0 if i == 0 else 1, 0 if i == 0 else 12, 1, 12, value, 1, 12]
                    and values[7] > 0 and values[8] == 1, ("multi in-job receipt", line))
            if thread is None:
                thread = values[7]
            require(values[7] == thread, ("multi thread changed", line))
        line = lines[-1]
        require(line[:3] == ["FRENT_SERIAL_FOR_END", *arg] and len(line) == 8
                and list(map(int, line[3:])) == assert_end + final + [17], ("multi end receipt", line))
    else:
        require(method == SERIAL_METHODS[1] and len(lines) == 1, ("single row marker count", lines))
        line = lines[0]
        require(line[:3] == ["FRENT_SERIAL_FOR_SINGLE", *arg] and len(line) == 15, ("single marker identity", line))
        values = list(map(int, line[3:]))
        require(values[:2] == [1, 0] and values[2] > 0 and values[3:7] == [1, 1, 12, 81]
                and values[7:] == assert_end + final + [17], ("single receipt", line))
    return lines

def serial_assertion_sites(method, stack, image):
    outer, first, second, param = (93,113,114,"disposeLast") if method == SERIAL_METHODS[0] else (167,180,181,"dispose")
    source = str(image.parents[4]/SERIAL_FIXTURE)
    lines = [line.strip() for line in stack.splitlines() if line.strip()]
    wanted = f"at {SERIAL_CLASS}.{method}(Boolean byRef, Boolean {param}) in {source}:line {outer}"
    require(lines and lines[0] == wanted, ("unexpected outer failure site",method,lines[:1]))
    numbered = [line for line in lines if re.match(r"^\d+\)",line)]
    require(len(numbered) == 2, ("expected two numbered assertions",method,numbered))
    for index, line_no in enumerate((first,second),1):
        needle = (rf"{index}\)\s+at "+re.escape(SERIAL_CLASS)+r"\.<>c__DisplayClass[0-9_]+\.<"+re.escape(method)
                  +r">b__[0-9]+\(\) in "+re.escape(source)+rf":line {line_no}")
        require(re.fullmatch(needle,numbered[index-1]), ("wrong assertion site",method,numbered[index-1]))

def parse_serial(path, image, fixed):
    image = image.resolve()
    require(str(image).endswith("/Frent.Native.Entities.Tests/bin/Release/net10.0/Frent.Native.Entities.Tests.dll"),
            "unexpected image layout")
    root = ET.parse(path).getroot()
    require(root.tag == NS + "TestRun", "TRX namespace")
    run_id = canonical_guid(root.get("id"))
    summary = root.find(NS + "ResultSummary")
    require(summary is not None and summary.get("outcome") == ("Completed" if fixed else "Failed")
            and child_tags(summary,["Counters","Output","RunInfos"]), "TRX summary")
    summary_out = summary.find(NS+"Output")
    require(child_tags(summary_out,["StdOut"]), "unexpected summary output fields")
    banner = [line.strip() for line in summary_out.findtext(NS+"StdOut","").splitlines() if line.strip()]
    require(banner == ["NUnit Adapter 4.5.0.0: Test execution started",
                        f"Running selected tests in {image}",
                        "NUnit3TestExecutor discovered 8 of 8 NUnit test cases using Current Discovery mode, Non-Explicit run",
                        "NUnit Adapter 4.5.0.0: Test execution complete"], ("discovery banner",banner))
    counters = summary.find(NS + "Counters").attrib
    passed = 8 if fixed else 4
    counter_keys = {"total","executed","passed","failed","error","timeout","aborted","inconclusive","passedButRunAborted",
                    "notRunnable","notExecuted","disconnected","warning","completed","inProgress","pending"}
    require(set(counters)==counter_keys
            and all(int(counters[k]) == v for k,v in {"total":8,"executed":8,"passed":passed,"failed":8-passed}.items())
            and all(int(v) == 0 for k,v in counters.items() if k not in {"total","executed","passed","failed"}), counters)
    expected = {serial_case_name(m,b,d):(m,b,d) for m in SERIAL_METHODS for b in (False,True) for d in (False,True)}
    rows = root.findall(NS+"Results/"+NS+"UnitTestResult")
    defs = root.findall(NS+"TestDefinitions/"+NS+"UnitTest")
    entries = root.findall(NS+"TestEntries/"+NS+"TestEntry")
    require(len(rows) == len(defs) == len(entries) == 8, "TRX row/definition/entry count")
    dm = {canonical_guid(d.get("id")): d for d in defs}
    require(len(dm) == 8, "TRX definition IDs")
    pairset = {(canonical_guid(e.get("testId")), canonical_guid(e.get("executionId"))) for e in entries}
    require(len(pairset) == 8, "TRX entry IDs")
    ids, found, execution, row_outputs = {}, {}, set(), Counter()
    for row in rows:
        name, tid, eid = row.get("testName"), canonical_guid(row.get("testId")), canonical_guid(row.get("executionId"))
        require(name in expected and name not in ids and tid in dm and eid not in execution
                and tid not in ids.values() and (tid,eid) in pairset, ("TRX row identity", name, tid, eid))
        m,b,d = expected[name]
        definition = dm[tid]
        meth = definition.find(NS+"TestMethod")
        require(child_tags(definition,["Execution","TestMethod"]) and definition.get("name") == name
                and definition.get("storage") == str(image).lower()
                and canonical_guid(definition.find(NS+"Execution").get("id")) == eid
                and meth.get("className") == SERIAL_CLASS and meth.get("name") == name
                and meth.get("adapterTypeName") == "executor://nunit3testexecutor/"
                and meth.get("codeBase") == str(image), ("TRX definition", name))
        green = fixed or d
        require(row.get("outcome") == ("Passed" if green else "Failed"), ("unexpected outcome", name))
        out = row.find(NS+"Output")
        require(child_tags(out,["StdOut"] if green else ["StdOut","ErrorInfo"]), ("unexpected row output fields",name))
        stdout = out.findtext(NS+"StdOut", "")
        markers = serial_markers(m,b,d,fixed,stdout)
        row_outputs[marker_text(stdout)] += 1
        error = out.find(NS+"ErrorInfo")
        if not green:
            require(child_tags(error,["Message","StackTrace"]), ("no exact intended failure details", name))
            prefix = "serial scheduled scope" if m == SERIAL_METHODS[0] else "independent serial scheduled scope"
            want = ("Multiple failures or warnings in test: 1) " + prefix +
                    " remaining blocks Expected: 0 But was: 1 2) " + prefix +
                    " remaining requested bytes Expected: 0 But was: 12")
            require(" ".join(error.findtext(NS+"Message","").split()) == want, ("not exact two intended assertions", name))
            serial_assertion_sites(m,error.findtext(NS+"StackTrace",""),image)
        ids[name] = tid
        execution.add(eid)
        found[name] = {"outcome":row.get("outcome"),"markers":markers}
    require(set(ids) == set(expected), "incomplete census")
    infos = summary.find(NS+"RunInfos")
    require(child_tags(infos,["RunInfo"]*8), "unexpected RunInfo census")
    warnings = Counter()
    for item in infos:
        require(item.get("outcome") == "Warning" and child_tags(item,["Text"]),
                ("non-marker RunInfo",item.attrib))
        warning = marker_text(item.findtext(NS+"Text",""))
        require(warning and warning in row_outputs, ("unexpected Warning text",warning))
        warnings[warning] += 1
    require(warnings == row_outputs, ("RunInfo marker multiset differs",warnings,row_outputs))
    return {"passed":passed,"failed":8-passed,"runId":run_id,"executionIds":sorted(execution),
            "ids":ids,"rows":found,"trxSha256":sha(path)}

def fault_labels():
    return {**{f"{FAULT_METHODS[0]}({b},{d})":(FAULT_METHODS[0],b,d) for b in (False,True) for d in (False,True)},
            **{f"{FAULT_METHODS[1]}({b})":(FAULT_METHODS[1],b,False) for b in (False,True)}}

def fault_markers(method,byref,dispose,fixed,stdout):
    marked = marker_text(stdout)
    require(marked and "\n" not in marked, "missing or extra row marker")
    words = marked.split(" ")
    require(len(words)==(12 if method==FAULT_METHODS[0] else 9), ("marker arity",words))
    c = words[-1].split(",")
    require(len(c)==40 and all(re.fullmatch(r"-?(0|[1-9][0-9]*)",x) for x in c), "receipt word census")
    row = list(map(int,c))
    before = [0,0] if dispose else [2,24]
    thread = row[1]
    require(thread>0 and row[:15]==[2,thread,1,1,8,thread,1,1,8,31,53,2,24,*before], ("fault body receipt",row))
    failures = []
    if method==FAULT_METHODS[0]:
        final = [0,0] if fixed or dispose else [2,24]
        require(words[:-1]==["FRENT_SERIAL_THROW",str(byref),str(dispose),"True","True","False","False",
                            *map(str,final),"True","17"] and row[15:]==[-1]*25, ("fault terminal marker",words))
        if not fixed and not dispose:
            failures = [("throwing serial scope remaining blocks",0,2,167),
                        ("throwing serial scope remaining requested bytes",0,24,168)]
        outer,param=158,f"Boolean byRef, Boolean dispose"
    else:
        require(method==FAULT_METHODS[1] and not dispose,"parent marker method")
        parent = row[15]
        require(parent>0, "parent thread")
        local = [1,32] if fixed else [3,56]
        later = [2,96] if fixed else [4,120]
        final = [0,0] if fixed or thread==parent else [2,24]
        require(words[:-1]==["FRENT_SERIAL_PARENT",str(byref),"False","False",*map(str,final),"True","17"]
                and row[15:]==[parent,0,1,32,3,1,1,parent,0,*local,67,71,*later,-1,1,1,67,71,1,*later,-1,-1],
                ("parent filter/handler receipt",words))
        if not fixed:
            failures = [("only parent survives child completion",1,3,285),
                        ("only parent bytes survive child completion",32,56,286),
                        ("parent scope still owns later allocation",2,4,289),
                        ("later parent requested bytes",96,120,290),
                        ("only parent allocations after catch",2,4,296),
                        ("only parent requested bytes after catch",96,120,297)]
            if final != [0,0]:
                failures += [("direct parent scope remaining blocks",0,2,300),
                             ("direct parent scope remaining requested bytes",0,24,301)]
        outer,param=271,"Boolean byRef"
    return marked,row,failures,outer,param

def fault_assertion_sites(method,stack,image,failures,outer,param):
    source = str(image.parents[4]/FAULT_FIXTURE)
    lines = [line.strip() for line in stack.splitlines() if line.strip()]
    wanted = f"at {FAULT_CLASS}.{method}({param}) in {source}:line {outer}"
    require(lines and lines[0]==wanted, ("unexpected outer failure site",method,lines[:1]))
    numbered = [line for line in lines if re.match(r"^\d+\)",line)]
    require(len(numbered)==len(failures), ("wrong numbered assertion census",method,numbered))
    for i,(_,_,_,line_no) in enumerate(failures,1):
        needle=(rf"{i}\)\s+at "+re.escape(FAULT_CLASS)+r"\.<>c__DisplayClass[0-9_]+\.<"+re.escape(method)
                +r">b__[0-9]+\(\) in "+re.escape(source)+rf":line {line_no}")
        require(re.fullmatch(needle,numbered[i-1]), ("wrong assertion site",method,numbered[i-1]))

def parse_fault(path,image,fixed):
    image=image.resolve()
    require(str(image).endswith("/Frent.Native.Entities.Tests/bin/Release/net10.0/Frent.Native.Entities.Tests.dll"),"unexpected image layout")
    root=ET.parse(path).getroot()
    require(root.tag==NS+"TestRun","TRX namespace")
    run_id=canonical_guid(root.get("id"))
    summary=singleton(root,"ResultSummary")
    require(summary.get("outcome")==("Completed" if fixed else "Failed")
            and child_tags(summary,["Counters","Output","RunInfos"]),"TRX summary")
    summary_out=singleton(summary,"Output")
    require(child_tags(summary_out,["StdOut"]),"unexpected summary output fields")
    banner=[line.strip() for line in summary_out.findtext(NS+"StdOut","").splitlines() if line.strip()]
    require(banner==["NUnit Adapter 4.5.0.0: Test execution started",
                     f"Running selected tests in {image}",
                     "NUnit3TestExecutor discovered 6 of 6 NUnit test cases using Current Discovery mode, Non-Explicit run",
                     "NUnit Adapter 4.5.0.0: Test execution complete"], ("discovery banner",banner))
    counters=singleton(summary,"Counters").attrib
    passed=6 if fixed else 2
    counter_keys={"total","executed","passed","failed","error","timeout","aborted","inconclusive","passedButRunAborted",
                  "notRunnable","notExecuted","disconnected","warning","completed","inProgress","pending"}
    require(set(counters)==counter_keys
            and all(int(counters[k])==v for k,v in {"total":6,"executed":6,"passed":passed,"failed":6-passed}.items())
            and all(int(v)==0 for k,v in counters.items() if k not in {"total","executed","passed","failed"}),counters)
    expected=fault_labels()
    rows=singleton(root,"Results")
    defs=singleton(root,"TestDefinitions")
    entries=singleton(root,"TestEntries")
    require(child_tags(rows,["UnitTestResult"]*6) and child_tags(defs,["UnitTest"]*6)
            and child_tags(entries,["TestEntry"]*6),"TRX result/definition/entry shape")
    dm={canonical_guid(d.get("id")):d for d in defs}
    require(len(dm)==6,"TRX definition IDs")
    pairset={(canonical_guid(e.get("testId")),canonical_guid(e.get("executionId"))) for e in entries}
    require(len(pairset)==6,"TRX entry IDs")
    ids,found,execution,row_outputs={},{},set(),Counter()
    for row in rows:
        name,tid,eid=row.get("testName"),canonical_guid(row.get("testId")),canonical_guid(row.get("executionId"))
        require(name in expected and name not in ids and tid in dm and eid not in execution and tid not in ids.values()
                and (tid,eid) in pairset,("TRX row identity",name,tid,eid))
        m,b,d=expected[name]
        definition=dm[tid]
        meth=singleton(definition,"TestMethod")
        require(child_tags(definition,["Execution","TestMethod"]) and definition.get("name")==name
                and definition.get("storage")==str(image).lower()
                and canonical_guid(singleton(definition,"Execution").get("id"))==eid
                and meth.get("className")==FAULT_CLASS and meth.get("name")==name
                and meth.get("adapterTypeName")=="executor://nunit3testexecutor/"
                and meth.get("codeBase")==str(image),("TRX definition",name))
        green=fixed or (m==FAULT_METHODS[0] and d)
        require(row.get("outcome")==("Passed" if green else "Failed"),("unexpected outcome",name))
        out=singleton(row,"Output")
        require(child_tags(out,["StdOut"] if green else ["StdOut","ErrorInfo"]),("unexpected row output fields",name))
        marked,values,failures,outer,param=fault_markers(m,b,d,fixed,out.findtext(NS+"StdOut",""))
        require(bool(failures)!=green,("incorrect failure law",name))
        row_outputs[marked]+=1
        if not green:
            error=singleton(out,"ErrorInfo")
            require(child_tags(error,["Message","StackTrace"]),("missing exact intended failure details",name))
            want="Multiple failures or warnings in test: "+" ".join(f"{i}) {label} Expected: {before} But was: {after}"
                    for i,(label,before,after,_) in enumerate(failures,1))
            require(" ".join(error.findtext(NS+"Message","").split())==want,("not exact intended assertions",name))
            fault_assertion_sites(m,error.findtext(NS+"StackTrace",""),image,failures,outer,param)
        ids[name]=tid
        execution.add(eid)
        found[name]={"outcome":row.get("outcome"),"marker":marked,"receipt":values,"expectedFailureSites":[x[3] for x in failures]}
    require(set(ids)==set(expected),"incomplete census")
    infos=singleton(summary,"RunInfos")
    require(child_tags(infos,["RunInfo"]*6),"unexpected RunInfo census")
    require(root.findall(".//"+NS+"RunInfo")==list(infos),"unexpected additional RunInfo")
    warnings=Counter()
    for item in infos:
        require(item.get("outcome")=="Warning" and child_tags(item,["Text"]),("non-marker RunInfo",item.attrib))
        warning=marker_text(item.findtext(NS+"Text",""))
        require(warning and warning in row_outputs,("unexpected Warning text",warning))
        warnings[warning]+=1
    require(warnings==row_outputs,("RunInfo marker multiset differs",warnings,row_outputs))
    return {"passed":passed,"failed":6-passed,"runId":run_id,"executionIds":sorted(execution),
            "ids":ids,"rows":found,"trxSha256":sha(path)}


def parse_routes(path,image):
    image=image.resolve()
    require(str(image).endswith("/Frent.Native.Entities.Tests/bin/Release/net10.0/Frent.Native.Entities.Tests.dll"),"unexpected image layout")
    root=ET.parse(path).getroot()
    require(root.tag==NS+"TestRun","TRX namespace")
    run_id=canonical_guid(root.get("id"))
    summary=singleton(root,"ResultSummary")
    require(summary.get("outcome")=="Completed", "route summary outcome")
    require(child_tags(summary,["Counters","Output"]) or child_tags(summary,["Counters","Output","RunInfos"]),
            "unexpected route summary fields")
    summary_out=singleton(summary,"Output")
    require(child_tags(summary_out,["StdOut"]),"unexpected route summary output fields")
    banner=[line.strip() for line in summary_out.findtext(NS+"StdOut","").splitlines() if line.strip()]
    require(banner==["NUnit Adapter 4.5.0.0: Test execution started",
                     f"Running selected tests in {image}",
                     "NUnit3TestExecutor discovered 7 of 7 NUnit test cases using Current Discovery mode, Non-Explicit run",
                     "NUnit Adapter 4.5.0.0: Test execution complete"], ("route discovery banner",banner))
    counters=singleton(summary,"Counters").attrib
    counter_keys={"total","executed","passed","failed","error","timeout","aborted","inconclusive","passedButRunAborted",
                  "notRunnable","notExecuted","disconnected","warning","completed","inProgress","pending"}
    require(set(counters)==counter_keys
            and all(int(counters[k])==v for k,v in {"total":7,"executed":7,"passed":7,"failed":0}.items())
            and all(int(v)==0 for k,v in counters.items() if k not in {"total","executed","passed","failed"}),counters)
    infos=summary.findall(NS+"RunInfos")
    require(len(infos)<=1 and all(not list(x) and not (x.text or "").strip() for x in infos)
            and not root.findall(".//"+NS+"RunInfo"), "unexpected route RunInfo")
    rows=singleton(root,"Results")
    defs=singleton(root,"TestDefinitions")
    entries=singleton(root,"TestEntries")
    require(child_tags(rows,["UnitTestResult"]*7) and child_tags(defs,["UnitTest"]*7)
            and child_tags(entries,["TestEntry"]*7),"route TRX row/definition/entry shape")
    dm={canonical_guid(d.get("id")):d for d in defs}
    require(len(dm)==7,"route definition IDs")
    pairs={(canonical_guid(e.get("testId")),canonical_guid(e.get("executionId"))) for e in entries}
    require(len(pairs)==7,"route entry IDs")
    ids,execution={},set()
    for row in rows:
        name,tid,eid=row.get("testName"),canonical_guid(row.get("testId")),canonical_guid(row.get("executionId"))
        require(name in ROUTE_LABELS and name not in ids and tid in dm and tid not in ids.values() and eid not in execution
                and (tid,eid) in pairs and row.get("outcome")=="Passed" and not list(row),"route row identity/outcome")
        definition=dm[tid]
        meth=singleton(definition,"TestMethod")
        require(child_tags(definition,["Execution","TestMethod"]) and definition.get("name")==name
                and definition.get("storage")==str(image).lower()
                and canonical_guid(singleton(definition,"Execution").get("id"))==eid
                and meth.get("className")==ROUTE_CLASS and meth.get("name")==name
                and meth.get("adapterTypeName")=="executor://nunit3testexecutor/"
                and meth.get("codeBase")==str(image),"route definition identity")
        ids[name]=tid
        execution.add(eid)
    require(set(ids)==ROUTE_LABELS,"route result census")
    return {"passed":7,"failed":0,"runId":run_id,"executionIds":sorted(execution),"ids":ids,"trxSha256":sha(path)}

def parse_suite(suite,path,image,split):
    root=ET.parse(path).getroot()
    size=SUITES[suite][1]
    require(root.tag==NS+"TestRun" and child_tags(singleton(root,"Results"),["UnitTestResult"]*size)
            and child_tags(singleton(root,"TestDefinitions"),["UnitTest"]*size)
            and child_tags(singleton(root,"TestEntries"),["TestEntry"]*size), "suite full direct child census")
    if suite=="retention":
        result=parse_retention(path,image,split)
        for cohort,row in result["cohorts"].items():
            require(row["crossRepeatBytes"]==0, ("warm crossover repeat allocated",cohort,row["crossRepeatBytes"]))
            require(row["crossColdBytes"]==(608 if split else 0),
                    ("cold crossover not exact matched 608→0; retain raw result",cohort,split,row["crossColdBytes"]))
        return result
    if suite=="serial":
        return parse_serial(path,image,True)
    if suite=="fault":
        return parse_fault(path,image,True)
    require(suite=="routes","unknown suite")
    return parse_routes(path,image)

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
    require(git(helper,"rev-parse","HEAD^1^{tree}")==BASE_TREE,"helper parent tree")
    expected = {"A\t"+p for p in [WORKFLOW,PREFIX+"/run.py",*(PREFIX+"/"+x for x in PAYLOADS)]}
    require(set(git(helper,"diff-tree","-r","--no-commit-id","--name-status",BASE,head).splitlines()) == expected,
            "helper must add exactly six diagnostic files")
    for name,(_,blob,digest) in PAYLOADS.items():
        path=helper/PREFIX/name
        require(path.is_file() and not path.is_symlink() and sha(path)==digest
                and git(helper,"hash-object",str(path))==blob,("helper payload pin",name))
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
    projected,jobs_sha,split=ARMS[arm]
    require(git(source,"rev-parse","HEAD")==BASE and git(source,"rev-parse","HEAD^{tree}")==BASE_TREE
            and git(source,"write-tree")==projected and not git(source,"diff","--name-only")
            and not git(source,"ls-files","--others","--exclude-standard")
            and git(source,"hash-object",JOBS)==jobs_sha
            and sha(source/SERIAL_FIXTURE)==SERIAL_FIXTURE_SHA, ("post-build source custody",arm))
    for name,(path,blob,digest) in PAYLOADS.items():
        if path==JOBS and split:
            require(sha(source/path)==STOCK_JOBS_SHA,"stock product digest")
        else:
            require(git(source,"hash-object",path)==blob and sha(source/path)==digest,
                    ("post-build staged payload custody",arm,name))

def stage_arm(helper,source,arm):
    projected,jobs_sha,split=ARMS[arm]
    require(git(source,"rev-parse","HEAD")==BASE and git(source,"rev-parse","HEAD^{tree}")==BASE_TREE
            and not git(source,"status","--porcelain","--untracked-files=all")
            and git(source,"hash-object",JOBS)==STOCK_JOBS and sha(source/JOBS)==STOCK_JOBS_SHA
            and sha(source/SERIAL_FIXTURE)==SERIAL_FIXTURE_SHA,("fresh exact checkout",arm))
    require(all(not (source/name/k).exists() for name in GRAPH for k in ("obj","bin")),("stale build state",arm))
    staged=[]
    for name,(path,blob,digest) in PAYLOADS.items():
        if path==JOBS and split:
            continue
        target=source/path
        require(not target.is_symlink() and (target.is_file() if path==JOBS else not target.exists()),
                ("unexpected destination",arm,name))
        with target.open("wb" if path==JOBS else "xb") as f:
            f.write((helper/PREFIX/name).read_bytes())
        require(git(source,"hash-object",path)==blob and sha(target)==digest,("staged payload digest",arm,name))
        staged.append(path)
    git(source,"add","--",*staged)
    source_custody(source,arm)

def raw_custody(out):
    allowed={"restore.log","restore.exit.json","build.log","build.exit.json","image-before.json"} | {name+".project.assets.json" for name in GRAPH}
    entries={p.name:p for p in out.iterdir()}
    require(set(entries)==allowed|set(SUITES),"unexpected arm receipt census")
    require(all(entries[name].is_file() and not entries[name].is_symlink() for name in allowed),"unexpected arm receipt type")
    digests={name:sha(entries[name]) for name in sorted(allowed)}
    suite_files={"test.log","test.exit.json","focused.trx","image-after.json","verdict.json"}
    for suite in SUITES:
        where=entries[suite]
        require(where.is_dir() and not where.is_symlink(),"suite receipt directory")
        actual={p.name:p for p in where.iterdir()}
        require(set(actual)==suite_files and all(p.is_file() and not p.is_symlink() for p in actual.values()),
                "unexpected suite receipt census/type")
        digests.update({suite+"/"+name:sha(actual[name]) for name in sorted(suite_files)})
    return digests

def accept_run_identity(verdict,size,runs,executions):
    run_id=canonical_guid(verdict["runId"])
    ids={canonical_guid(x) for x in verdict["executionIds"]}
    tests={canonical_guid(x) for x in verdict["ids"].values()}
    require(len(ids)==len(verdict["executionIds"])==size and len(tests)==len(verdict["ids"])==size
            and run_id not in runs and not executions.intersection(ids),"testhost run or execution IDs were reused")
    runs.add(run_id)
    executions.update(ids)

def compact_suite(verdict):
    return {"passed":verdict["passed"],"failed":verdict["failed"],"trxSha256":verdict["trxSha256"],
            "testIdsSha256":hashlib.sha256(json.dumps(verdict["ids"],sort_keys=True,separators=(",",":")).encode()).hexdigest(),
            "names":sorted(verdict["ids"])}

def ordinary_runtime_env(env):
    allowed={"DOTNET_ROOT","DOTNET_ROOT_X64","DOTNET_HOST_PATH","DOTNET_CLI_USE_MSBUILD_SERVER",
             "DOTNET_CLI_HOME","DOTNET_CLI_TELEMETRY_OPTOUT","DOTNET_NOLOGO","DOTNET_CLI_UI_LANGUAGE",
             "DOTNET_SKIP_FIRST_TIME_EXPERIENCE","DOTNET_MULTILEVEL_LOOKUP","DOTNET_INSTALL_DIR"}
    require(not env.get("LD_PRELOAD") and not env.get("LD_AUDIT"),"unexpected runtime library preload/audit")
    profile={}
    for key,value in env.items():
        upper=key.upper()
        if upper.startswith(("DOTNET_","COMPLUS_","CORECLR_","COREHOST_","COR_")):
            require(key==upper and upper in allowed, ("nonordinary runtime override",key))
            profile[key]=value
    for key,value in {"DOTNET_SKIP_FIRST_TIME_EXPERIENCE":"1","DOTNET_MULTILEVEL_LOOKUP":"0"}.items():
        require(key not in profile or profile[key]==value,("unexpected hosted legacy runtime setting",key))
    return profile

def verify_carriers(source,image_inventory_value):
    for assembly in ("Frent.Native","Frent.Native.Entities"):
        own=source/assembly/"bin/Release/net10.0"/(assembly+".dll")
        require(sha(own)==image_inventory_value[assembly+".dll"][1],("not same-arm product output",assembly))

def main():
    global phase,owned_receipt
    workspace=pathlib.Path(os.environ["GITHUB_WORKSPACE"]).resolve()
    helper=workspace/"diagnostic"
    head=event_guard(helper)
    temp=pathlib.Path(os.environ["RUNNER_TEMP"]).resolve()
    sdk=temp/"frent115-shared-sdk"
    dotnet=sdk/"dotnet"
    receipt=temp/"frent115-shared-receipts"
    require(receipt.is_dir() and not receipt.is_symlink() and not any(receipt.iterdir()),"receipt not fresh")
    owned_receipt=receipt
    cache=temp/"frent115-shared-packages"
    config=temp/"frent115-shared-nuget.config"
    cache.mkdir()
    with config.open("x") as f:
        f.write('<configuration><packageSources><clear/><add key="nuget.org" value="https://api.nuget.org/v3/index.json"/></packageSources><fallbackPackageFolders><clear/></fallbackPackageFolders></configuration>\n')
    env=os.environ.copy()
    env.update({"DOTNET_ROOT":str(sdk),"DOTNET_ROOT_X64":str(sdk),"DOTNET_HOST_PATH":str(dotnet),
                "DOTNET_CLI_USE_MSBUILD_SERVER":"0","MSBUILDDISABLENODEREUSE":"1","DOTNET_CLI_HOME":str(temp/"frent115-shared-home"),
                "NUGET_PACKAGES":str(cache),"NUGET_HTTP_CACHE_PATH":str(temp/"frent115-shared-http"),
                "DOTNET_CLI_TELEMETRY_OPTOUT":"1","DOTNET_NOLOGO":"1","DOTNET_CLI_UI_LANGUAGE":"en-US",
                "LC_ALL":"C.UTF-8","LANG":"C.UTF-8"})
    runtime_profile=ordinary_runtime_env(env)
    require(os.uname().sysname=="Linux" and os.uname().machine=="x86_64","wrong host architecture")
    phase="sdk"
    run([str(dotnet),"--info"],helper,receipt/"sdk-info.log",env)
    versions=subprocess.check_output([str(dotnet),"--list-sdks"],cwd=helper,env=env,text=True)
    runtimes=subprocess.check_output([str(dotnet),"--list-runtimes"],cwd=helper,env=env,text=True)
    require([x.split()[0] for x in versions.splitlines()]==["10.0.403"]
            and [x.split()[1] for x in runtimes.splitlines() if x.startswith("Microsoft.NETCore.App ")]==["10.0.14"]
            and subprocess.check_output([str(dotnet),"--version"],cwd=helper,env=env,text=True).strip()=="10.0.403",
            "pinned SDK/runtime mismatch")
    sdk_hashes=sdk_identity(sdk)
    write_json(receipt/"START.json",{"sdkHashes":sdk_hashes,"helper":head,"helperTree":git(helper,"rev-parse","HEAD^{tree}"),
               "sdk":versions,"runtimes":runtimes,"runtimeProfile":runtime_profile,
               "payloadSha256":{name:digest for name,(_,_,digest) in PAYLOADS.items()},"arms":ARMS})
    root_raw={name:sha(receipt/name) for name in ["START.json","sdk-info.log","sdk-info.exit.json"]}
    config_hash=sha(config)
    previous_graph,previous_adapter=None,None
    previous_ids,retained,compact={}, {}, {}
    run_ids,execution_ids=set(),set()
    args=["--disable-build-servers","-m:1","-nr:false","-p:UseSharedCompilation=false","-warnaserror"]
    for arm,(projected,jobs_sha,split) in ARMS.items():
        phase=arm+"-source"
        source=workspace/arm
        out=receipt/arm
        out.mkdir()
        stage_arm(helper,source,arm)
        phase=arm+"-restore"
        run([str(dotnet),"restore",PROJECT,"--configfile",str(config),"--disable-parallel","-p:Configuration=Release",*args],source,out/"restore.log",env)
        graph,asset_hashes=verify_graph(source,out,cache,config,True)
        if previous_graph is not None:
            require(previous_graph==graph,"resolved package target graph differs across arms")
        previous_graph=graph
        phase=arm+"-build"
        buildlog=run([str(dotnet),"build",PROJECT,"-c","Release","--no-restore",*args],source,out/"build.log",env)
        require(re.search(r"(?m)^\s*0 Warning\(s\)\s*$",buildlog) and re.search(r"(?m)^\s*0 Error\(s\)\s*$",buildlog),
                ("missing clean build summary",arm))
        image=source/"Frent.Native.Entities.Tests/bin/Release/net10.0"
        test_dll=image/"Frent.Native.Entities.Tests.dll"
        before=image_inventory(image)
        verify_carriers(source,before)
        adapter={k:before[k] for k in ("NUnit3.TestAdapter.dll","nunit.framework.dll","testhost.dll")}
        if previous_adapter is not None:
            require(adapter==previous_adapter,"adapter/framework image changed")
        previous_adapter=adapter
        source_custody(source,arm)
        require(verify_graph(source,out,cache,config,False)==(graph,asset_hashes),"post-build graph drift")
        write_json(out/"image-before.json",before)
        verdicts={}
        all_ids=set()
        for suite,(class_name,size) in SUITES.items():
            phase=arm+"-"+suite
            where=out/suite
            where.mkdir()
            require(image_inventory(image)==before,"pre-test image drift")
            run([str(dotnet),"test",PROJECT,"-c","Release","--no-build","--no-restore",*args,
                 "--filter","FullyQualifiedName~"+class_name,"--logger","trx;LogFileName=focused.trx",
                 "--results-directory",str(where),"--","RunConfiguration.TreatNoTestsAsError=true"],
                source,where/"test.log",env,expected=0)
            after=image_inventory(image)
            require(after==before,("post-test image custody changed",arm,suite))
            source_custody(source,arm)
            require(verify_graph(source,out,cache,config,False)==(graph,asset_hashes),"post-test graph drift")
            write_json(where/"image-after.json",after)
            verdict=parse_suite(suite,where/"focused.trx",test_dll,split)
            require(verdict["passed"]==size and verdict["failed"]==0,"unexpected suite result")
            if suite in previous_ids:
                require(previous_ids[suite]==verdict["ids"],"test IDs differ across arms")
            else:
                previous_ids[suite]=verdict["ids"]
            accept_run_identity(verdict,size,run_ids,execution_ids)
            ids=set(verdict["ids"].values())
            require(not all_ids.intersection(ids),"test IDs reused across suites")
            all_ids.update(ids)
            write_json(where/"verdict.json",verdict)
            verdicts[suite]=verdict
            print(json.dumps({"arm":arm,"suite":suite,**compact_suite(verdict)},sort_keys=True),flush=True)
        require(len(all_ids)==22,"arm distinct test ID census")
        retained[arm]={"verdicts":verdicts,"raw":raw_custody(out),"graph":graph,"assetHashes":asset_hashes,"image":before}
        compact[arm]={"sourceCommit":BASE,"sourceTree":BASE_TREE,"fixtureTree":projected,"jobsGit":jobs_sha,
                      "suites":{s:compact_suite(v) for s,v in verdicts.items()},"cohorts":verdicts["retention"]["cohorts"]}
    terminal_runs,terminal_executions=set(),set()
    for arm,(_,_,split) in ARMS.items():
        phase=arm+"-terminal"
        source,out=workspace/arm,receipt/arm
        source_custody(source,arm)
        state=retained[arm]
        require(raw_custody(out)==state["raw"],("retained raw receipt drift",arm))
        require(verify_graph(source,out,cache,config,False)==(state["graph"],state["assetHashes"]),"terminal graph drift")
        image=source/"Frent.Native.Entities.Tests/bin/Release/net10.0"
        actual=image_inventory(image)
        require(actual==state["image"]==json.loads((out/"image-before.json").read_text()),"terminal image drift")
        verify_carriers(source,actual)
        for suite,(_,size) in SUITES.items():
            where=out/suite
            require(json.loads((where/"image-after.json").read_text())==actual,"terminal suite image drift")
            rendered=parse_suite(suite,where/"focused.trx",image/"Frent.Native.Entities.Tests.dll",split)
            require(rendered==state["verdicts"][suite]==json.loads((where/"verdict.json").read_text())
                    and rendered["ids"]==previous_ids[suite],"terminal raw verdict drift")
            accept_run_identity(rendered,size,terminal_runs,terminal_executions)
    require(terminal_runs==run_ids and terminal_executions==execution_ids and len(run_ids)==8 and len(execution_ids)==44
            and sdk_identity(sdk)==sdk_hashes and event_guard(helper)==head and sha(config)==config_hash
            and ordinary_runtime_env(env)==runtime_profile
            and set(p.name for p in receipt.iterdir())==set(ARMS)|set(root_raw)
            and all(sha(receipt/name)==digest for name,digest in root_raw.items()),"terminal host/helper/run custody")
    comparisons={}
    for cohort in ("serialFirst","parallelFirst"):
        stock=compact["stock"]["cohorts"][cohort]
        shared=compact["shared"]["cohorts"][cohort]
        require(stock["split"] is True and shared["split"] is False,"cohort arm mismatch")
        comparisons[cohort]={"stockFirstColdBytes":stock["firstColdBytes"],"sharedFirstColdBytes":shared["firstColdBytes"],
                             "stockCrossColdBytes":stock["crossColdBytes"],"sharedCrossColdBytes":shared["crossColdBytes"]}
    phase="terminal"
    terminal={"status":"STOCK_SPLIT_SHARED_MODE_MATCHED","scope":"standalone managed correctness and same-T sequential caller Schedule allocation only",
              "arms":compact,"comparisons":comparisons,"noWallTiming":True,"noMergeQualification":True,
              "noFullSuite":True,"noNativeOrUnity":True,"helper":head,"sdkHashes":sdk_hashes,
              "runtimeProfile":runtime_profile,"rootRaw":root_raw,"nugetConfigSha256":config_hash,
              "verifiedRaw":{a:v["raw"] for a,v in retained.items()}}
    write_json(receipt/"TERMINAL.json",terminal)
    print(json.dumps({"status":terminal["status"],"arms":compact,"comparisons":comparisons,
                      "noWallTiming":True,"noMergeQualification":True,"terminalSha256":sha(receipt/"TERMINAL.json")},
                     sort_keys=True),flush=True)

phase="admission"
owned_receipt=None
if __name__=="__main__":
    try:
        main()
    except Exception as error:
        print(json.dumps({"status":"HOLD","phase":phase,"errorType":type(error).__name__}),flush=True)
        # The owned hosted-only artifact stores diagnostic details; never include an environment dump.
        if owned_receipt is not None and owned_receipt.is_dir() and not owned_receipt.is_symlink() and not (owned_receipt/"HOLD.json").exists():
            write_json(owned_receipt/"HOLD.json",{"phase":phase,"type":type(error).__name__,"detail":str(error)})
        raise SystemExit(1)
