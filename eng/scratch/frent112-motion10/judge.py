#!/usr/bin/env python3
"""Exact public Frent #112 / current-pin Motion ten-case evidence; no benchmark."""
import base64
import hashlib
import json
import os
from pathlib import Path
import re
import shlex
import subprocess
import sys
import urllib.parse
import uuid
import zipfile
import xml.etree.ElementTree as ET

FRENT = "18977c502efa896783a7813065835496a93af394"
TL = "fb42b4e9394d131dad67713746e15cb743c6725f"
MOTION = "6edbc1fb60aba06f270fcc272fac5a6cd4c21091"
TREES = ("a9cd8129e72ad98b5216ba8ba29ce8a57b53e232",
         "4f51581e40a2e1433ed3ad2a577550fa7d6207b9",
         "598afdf41999773e6e0d9a12bbc1c8456146ad60")
SDK_VERSION, RUNTIME = "10.0.405", "10.0.16"
FOLDER = "Frent.Native.Entities.StudioMotion.Tests"
COMPANION_SHA = "88f05f1826d0a6d35991f075706e40015223d028daa0b6e61514b1c2fc4bd2ef"
ANALYZER = "unity/com.tl.unity/Tl.Unity/Tl.Gen.Unity.dll"
TL_RUNTIME = "unity/com.tl.unity/Tl.Unity/"
MOTION_INPUTS = {
    "Tl.Pack.Motion.Tests/MotionPackTests.cs": "6b14cf53f25d2091360ec67411bb7aa725526b4d",
    "Tl.Pack.Motion.Tests/MotionLibraryBytes.cs": "9c81c57d8078b839e4af6c8d8c65be1d2695df27",
    "Tl.Pack.Motion/Motion.cs": "d342c74b673949e951f51aaf40a87d4e7a9e48e1",
}
PROJECTS = {
    "Frent.Native": ("Frent.Native/Frent.Native.csproj", {"net10.0", "net8.0", "netstandard2.1"}, ()),
    "Frent.Native.Entities": ("Frent.Native.Entities/Frent.Native.Entities.csproj", {"net10.0"}, ("Frent.Native",)),
    "Frent.Native.Entities.Generator": ("Frent.Native.Entities.Generator/Frent.Native.Entities.Generator.csproj", {"netstandard2.0"}, ()),
    "StudioTlCore": ("Frent.Native.Entities.StudioCompat/StudioTlCore.csproj", {"net10.0"}, ("Frent.Native.Entities",)),
    "Tl.Unity": ("Frent.Native.Entities.StudioCompat/StudioTl.csproj", {"net10.0"}, ("Frent.Native.Entities", "Frent.Native.Entities.Generator", "StudioTlCore")),
    "Tl.Pack.Motion": (FOLDER + "/MotionProduct.csproj", {"net10.0"}, ("Tl.Unity",)),
    "Tl.Pack.Motion.Tests": (FOLDER + "/MotionTests.csproj", {"net10.0"}, ("Tl.Pack.Motion",)),
}
PROJECT_BLOBS = {
    FOLDER + "/extract_fixture.py": "d5764527ec1b3c8dc673fa972d0c1b98afc4edaf",
    FOLDER + "/verify_run.py": "339c739448bc1c3025557fb908593e86a924fae9",
    FOLDER + "/MotionProduct.csproj": "904304c4b9f39075ceb310a454771d923e138022",
    FOLDER + "/MotionTests.csproj": "6e458e0b0c45fb7655e5d187dd3b06a0f41a3ed4",
    "Frent.Native.Entities.StudioCompat/StudioTl.csproj": "db4383c2a5bce95322536d71a893414bf8bb3fc8",
    "Frent.Native.Entities.StudioCompat/StudioTlCore.csproj": "f2578facef5f61b6f80c4a9fdf8ea810b9701e2d",
    "Frent.Native/Frent.Native.csproj": "30b6efbd864f6746cd83edfc8568cbdc15cabdc3",
    "Frent.Native.Entities/Frent.Native.Entities.csproj": "b0b014e782e0a49c076df9b859d21d4abe3a535d",
    "Frent.Native.Entities.Generator/Frent.Native.Entities.Generator.csproj": "af9fa974eed92bfe1a177ca1d8e2601d8f62886f",
}
TL_BLOBS = {
    ANALYZER: "a2bcf722f36b62f1629d193a8a3d7ae0265de484",
    "src/Tl.Core/LibraryAssembler.cs": "e346fe8b54349f25821233bf9b92b15e87343932",
    "LICENSE": "2425ddbb9fa2c422a55b6cd69c78d3b405b1ef11",
}
CORE_EXCLUDED = {"Editor", "Tests", "obj", "bin"}
RUNTIME_EXCLUDED = {
    "Api/ITlBaker.cs", "Api/TlBaker.cs", "Api/TlBakeReport.cs",
    "Api/TlBaking.cs", "Api/TlClipData.cs", "Api/TlMarkerData.cs",
    "Api/TlCurveAuthoring.cs", "TlFrameRecorderHost.cs",
}
ORIGINAL = "Tl.Pack.Motion.Tests.MotionPackTests"
MANAGED = "Tl.Pack.Motion.Tests.MotionStandaloneManagedProbeTests"
CASE_NAMES = {
    "ThreeLoopingObjectsGiveTheDotNetHashAndAllocateNothingWarm": ORIGINAL,
    "FiniteStepDeltaKeepsRepresentableLanesInStandaloneManagedJobs": MANAGED,
    "OrdinaryStepDeltasKeepOriginalBitsInStandaloneManagedJobs": MANAGED,
}
CASE_NAMES.update({
    f"OppositeFiniteEndpointsGiveFiniteInteriorSamplesInStandaloneManagedJobs({w})": MANAGED
    for w in ("0.25f", "0.5f", "0.75f")
})
CASE_NAMES.update({
    f"FiniteExtrapolationKeepsRepresentableLanesInStandaloneManagedJobs({w},{s})": MANAGED
    for w in ("2.0f", "-2.0f") for s in ("1", "-1")
})
NUGET_SOURCE = "https://api.nuget.org/v3/index.json"
NS = {"t": "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"}


def need(ok, reason):
    if not ok:
        raise ValueError(reason)


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def blob(path):
    raw = path.read_bytes()
    return hashlib.sha1(b"blob " + str(len(raw)).encode() + b"\0" + raw).hexdigest()


def file_record(path):
    need(path.is_file() and not path.is_symlink() and path.resolve() == path, "missing/nonregular evidence file")
    return {"sha256": sha(path), "bytes": path.stat().st_size}


def run_git(path, *args):
    return subprocess.check_output(["git", "-C", str(path), *args])


def canon(path):
    path = Path(path)
    need(path.is_absolute() and path.resolve() == path, "noncanonical root path")
    need(path.is_dir() and not path.is_symlink(), "invalid root")
    return path


def source_entries(path, ref, tree):
    need(run_git(path, "rev-parse", "HEAD").decode().strip() == ref, "git HEAD mismatch")
    need(run_git(path, "rev-parse", "HEAD^{tree}").decode().strip() == tree, "git tree mismatch")
    need(run_git(path, "status", "--porcelain", "--untracked-files=all") == b"", "dirty or extra source input")
    entries = {}
    for rec in run_git(path, "ls-tree", "-rz", "HEAD").split(b"\0"):
        if not rec:
            continue
        meta, rel = rec.split(b"\t", 1)
        mode, kind, gitsha = meta.decode().split()
        rel = rel.decode()
        need(rel not in entries, "duplicate git tree leaf")
        entries[rel] = (mode, kind, gitsha)
    return entries


def must_blob(root, entries, rel, want):
    need(rel in entries and entries[rel] == ("100644", "blob", want), "pinned source tree identity mismatch")
    path = root / rel
    need(path.is_file() and path.resolve() == path and blob(path) == want, "actual pinned source bytes mismatch")
    return path


def input_snapshot(frent, libs, out, sdk):
    tl, motion = libs / "tl", libs / "tl.motion"
    roots = {"frent": frent, "tl": tl, "tl.motion": motion}
    maps = {k: source_entries(roots[k], ref, tree)
            for k, ref, tree in zip(roots, (FRENT, TL, MOTION), TREES)}
    for rel, v in PROJECT_BLOBS.items():
        must_blob(frent, maps["frent"], rel, v)
    for rel, v in TL_BLOBS.items():
        must_blob(tl, maps["tl"], rel, v)
    for rel, v in {**MOTION_INPUTS, "LICENSE.md": "2425ddbb9fa2c422a55b6cd69c78d3b405b1ef11"}.items():
        must_blob(motion, maps["tl.motion"], rel, v)
    need(maps["tl"].get("packs/Motion") == ("160000", "commit", "3c7293f7e308b0baf9f662c7bc88eb91774e7ee6"), "unexpected TL Motion gitlink")
    gitlink = tl / "packs/Motion"
    need(not gitlink.exists() or (gitlink.is_dir() and not any(gitlink.iterdir())), "unexpected submodule materialization")
    companion = out / "MotionStandaloneManagedProbe.cs"
    need(file_record(companion)["sha256"] == COMPANION_SHA, "wrong extractor output")
    chosen = {}
    def pick(project, rootkey, predicate):
        root, m = roots[rootkey], maps[rootkey]
        picked = set()
        for rel, (mode, kind, gitsha) in m.items():
            if kind == "blob" and rel.endswith(".cs") and predicate(rel):
                need(mode == "100644", "unexpected source mode")
                path = root / rel
                need(path.resolve() == path and path.is_file() and blob(path) == gitsha, "selected source byte mismatch")
                picked.add(path)
                chosen[str(path)] = {"git": gitsha, **file_record(path)}
        return picked
    def normal(p):
        return not {"obj", "bin"}.intersection(Path(p).parts)
    sources = {}
    for name in ("Frent.Native", "Frent.Native.Entities", "Frent.Native.Entities.Generator"):
        sources[name] = pick(name, "frent", lambda p, n=name:
                             p.startswith(n + "/") and normal(p)
                             and not (n == "Frent.Native" and p.startswith(n + "/Burst/")))
    def core(p):
        return (not CORE_EXCLUDED.intersection(Path(p).parts)
                and ((p.startswith("src/Tl.Core/") and p != "src/Tl.Core/BurstDiscard.cs")
                     or any(p.startswith("packs/" + n + "/") for n in ("Force", "Influence", "Inventory", "Stats"))))
    sources["StudioTlCore"] = pick("StudioTlCore", "tl", core)
    def unity(p):
        if not p.startswith(TL_RUNTIME):
            return False
        rel = p[len(TL_RUNTIME):]
        return not CORE_EXCLUDED.intersection(Path(rel).parts) and not rel.startswith("Panel/") and rel not in RUNTIME_EXCLUDED
    sources["Tl.Unity"] = pick("Tl.Unity", "tl", unity)
    sources["Tl.Pack.Motion"] = pick("Tl.Pack.Motion", "tl.motion", lambda p: p == "Tl.Pack.Motion/Motion.cs")
    sources["Tl.Pack.Motion.Tests"] = pick("Tl.Pack.Motion.Tests", "tl.motion",
                                          lambda p: p in MOTION_INPUTS and p != "Tl.Pack.Motion/Motion.cs")
    sources["Tl.Pack.Motion.Tests"].add(companion)
    chosen[str(companion)] = file_record(companion)
    counts = {k: len(v) for k, v in sources.items()}
    need(list(counts.values()) == [68, 42, 4, 47, 47, 1, 3], "unexpected source census")
    config = out / "NuGet.Config"
    config_tree = ET.parse(config).getroot()
    need(config_tree.tag == "configuration"
         and [x.tag for x in config_tree] == ["packageSources", "fallbackPackageFolders"]
         and [(x.tag, x.attrib) for x in config_tree.find("packageSources")] ==
             [("clear", {}), ("add", {"key": "nuget.org", "value": NUGET_SOURCE, "protocolVersion": "3"})]
         and [(x.tag, x.attrib) for x in config_tree.find("fallbackPackageFolders")] == [("clear", {})],
         "unexpected package config")
    files = {str(frent / p): file_record(frent / p) for p in PROJECT_BLOBS}
    files[str(config)] = file_record(config)
    files.update({str(tl / p): file_record(tl / p) for p in TL_BLOBS})
    files.update({str(motion / p): file_record(motion / p) for p in MOTION_INPUTS})
    for rel in ("dotnet", f"sdk/{SDK_VERSION}/Roslyn/bincore/csc.dll",
                f"shared/Microsoft.NETCore.App/{RUNTIME}/libcoreclr.so",
                f"shared/Microsoft.NETCore.App/{RUNTIME}/libclrjit.so"):
        files[str(sdk / rel)] = file_record(sdk / rel)
    apphost = sdk / "sdk" / SDK_VERSION / "Roslyn" / "bincore" / "csc"
    if apphost.exists():
        files[str(apphost)] = file_record(apphost)
    return {"sourceCounts": counts, "sourceFiles": chosen, "fixedInputs": files}, sources


def graph_snapshot(frent, out):
    objects, cache = out / "artifacts" / "obj", out / "nuget"
    project_by_path = {str(frent / rel): n for n, (rel, _, _) in PROJECTS.items()}
    graphs, archives = {}, {}
    for path in sorted(objects.rglob("project.assets.json")):
        need(path.resolve() == path and path.is_file(), "redirected assets file")
        doc = json.loads(path.read_text())
        project = doc["project"]["restore"]
        name = project_by_path.get(project["projectPath"])
        need(name in PROJECTS and name not in graphs, "extra/duplicate restore project")
        _, tfms, references = PROJECTS[name]
        need(set(project["originalTargetFrameworks"]) == tfms, "restore TFM mismatch")
        need(set(project["frameworks"]) == tfms and set(doc["targets"]) == tfms, "restore target graph mismatch")
        need(Path(project["packagesPath"]).resolve() == cache
             and set(Path(p).resolve() for p in doc["packageFolders"]) == {cache}, "wrong package root")
        need(set(project["sources"]) == {NUGET_SOURCE}, "unexpected NuGet source")
        need({Path(p).resolve() for p in project["configFilePaths"]} == {out / "NuGet.Config"}, "unexpected restore config")
        need(not project.get("fallbackFolders"), "unexpected package fallback")
        for tfm in tfms:
            refs = project["frameworks"][tfm].get("projectReferences", {})
            need(set(refs) == {str(frent / PROJECTS[r][0]) for r in references}, "wrong project reference edges")
        libraries = doc["libraries"]
        for key, data in libraries.items():
            if data["type"] == "project":
                continue
            need(data["type"] == "package", "unexpected NuGet library kind")
            package, version = key.rsplit("/", 1)
            loc = cache / package.lower() / version.lower()
            need(loc.resolve() == loc and loc.is_dir(), "package root redirected")
            need(data["path"] == f"{package.lower()}/{version.lower()}", "package path mismatch")
            nupkg = loc / f"{package.lower()}.{version.lower()}.nupkg"
            stamp = loc / f"{package.lower()}.{version.lower()}.nupkg.sha512"
            metadata = loc / ".nupkg.metadata"
            value = base64.b64encode(hashlib.sha512(nupkg.read_bytes()).digest()).decode()
            need(data["sha512"].removeprefix("sha512-") == value and stamp.read_text().strip() == value, "package archive identity mismatch")
            meta = json.loads(metadata.read_text())
            need(meta["contentHash"] == value and meta["source"] == NUGET_SOURCE, "wrong package extraction receipt")
            record = {"archive": file_record(nupkg), "sha512": value, "metadata": file_record(metadata)}
            need(key not in archives or archives[key] == record, "package identity differs across projects")
            archives[key] = record
        graphs[name] = {"assets": file_record(path), "targets": sorted(tfms),
                        "references": sorted(references), "libraries": sorted(libraries)}
    need(set(graphs) == set(PROJECTS), "missing restore project")
    direct = {
        "Tl.Pack.Motion.Tests": {"NUnit/3.14.0", "Microsoft.NET.Test.Sdk/17.12.0", "NUnit3TestAdapter/4.5.0"},
        "Frent.Native.Entities.Generator": {"Microsoft.CodeAnalysis.CSharp/4.3.0", "Microsoft.CodeAnalysis.Analyzers/3.3.4"},
    }
    for name, required in direct.items():
        need(required <= set(graphs[name]["libraries"]), "explicit package declaration missing")
    return {"projects": graphs, "archives": archives}


def package_member(out, package, version, path):
    location = out / "nuget" / package / version
    need(path.is_relative_to(location), "archive member outside exact package")
    member = str(path.relative_to(location))
    archive = location / f"{package}.{version}.nupkg"
    with zipfile.ZipFile(archive) as z:
        need(sum(i.filename == member for i in z.infolist()) == 1, "missing or duplicate archive member")
        raw = z.read(member)
    need(path.read_bytes() == raw, "extracted package member differs from verified archive")
    return raw


def compiler_snapshot(frent, libs, out, sdk, expected):
    log = (out / "build.log").read_text()
    need(not re.search(r"(?m)\b(?:warning|error)(?: [A-Z]+\d+)?\s*:", log), "build diagnostics")
    for word in ("Warning", "Error"):
        need(re.findall(rf"(?m)^\s*(\d+) {word}\(s\)\s*$", log)[-1:] == ["0"], "missing zero diagnostic summary")
    compiler = sdk / "sdk" / SDK_VERSION / "Roslyn" / "bincore" / "csc"
    compiler_dll = compiler.with_suffix(".dll")
    actual = {}
    for line in log.splitlines():
        if str(compiler) not in line or "/out:" not in line or "/noconfig" not in line:
            continue
        args = shlex.split(line.strip())
        need(args and (Path(args[0]) == compiler or args[:3] == [str(sdk / "dotnet"), "exec", str(compiler_dll)]), "unrecognized actual compiler")
        opts = [v[len("/out:"):] for v in args if v.startswith("/out:")]
        need(len(opts) == 1, "compiler missing output")
        name = Path(opts[0]).stem
        need(name in PROJECTS and name not in actual, "extra/duplicate compilation")
        base = (frent / PROJECTS[name][0]).parent
        output = (base / opts[0]).resolve()
        need(output.is_relative_to(out / "artifacts" / "obj"), "unexpected compiler output location")
        define = [v[len("/define:"):] for v in args if v.startswith("/define:")]
        need(len(define) == 1, "missing compiler constants")
        defines = set(define[0].split(";"))
        need("RELEASE" in defines and not {"DEBUG", "FRENT_BURST", "FRENT_SAFETY", "FRENT_NATIVE_CHECKS"}.intersection(defines)
             and "/optimize+" in args, "not ordinary Release compilation")
        sources = [(base / a).resolve() for a in args if a.endswith(".cs") and not a.startswith(("/analyzer:", "/reference:", "/additionalfile:", "/analyzerconfig:", "/doc:", "/out:"))]
        need(len(sources) == len(set(sources)), "duplicate compiler source")
        tracked = {p for p in sources if p in expected[name]}
        generated = set(sources) - tracked
        need(tracked == expected[name], "compiler source membership mismatch")
        package_generated = {}
        if name == "Tl.Pack.Motion.Tests":
            # The ordinary Test SDK 17.12.0 target supplies its one C# entry point.
            package = "microsoft.net.test.sdk"
            version = "17.12.0"
            prefix = out / "nuget" / package / version / "build" / "netcoreapp3.1"
            program = prefix / "Microsoft.NET.Test.Sdk.Program.cs"
            target = prefix / "Microsoft.NET.Test.Sdk.targets"
            need(program in generated, "missing exact Test SDK entry-point source")
            generated.remove(program)
            for p, public_source_hash in (
                (program, "9d28ffbd4a3497d3476a81d222fc0bf20b39290fc8cd0b57aeff3393627343d4"),
                (target, "29b6917f457a85ebb328e0f1d20a1400dcc7ca4085f37e976245670b248d30ac"),
            ):
                raw = package_member(out, package, version, p)
                need(hashlib.sha256(raw.replace(b"\r\n", b"\n")).hexdigest() == public_source_hash,
                     "Test SDK archive source differs from official v17.12.0")
                package_generated[str(p)] = file_record(p)
        generated_names = {f"{Path(PROJECTS[name][0]).stem}.AssemblyInfo.cs",
                           f"{Path(PROJECTS[name][0]).stem}.GlobalUsings.g.cs",
                           ".NETCoreApp,Version=v10.0.AssemblyAttributes.cs",
                           ".NETStandard,Version=v2.0.AssemblyAttributes.cs"}
        need(all(p.is_relative_to(out / "artifacts" / "obj") and p.parent == output.parent
                 and p.name in generated_names and p.is_file() for p in generated), "unexpected generated compile source")
        need(any(p.name.endswith(".AssemblyInfo.cs") for p in generated)
             and any(p.name.endswith(".AssemblyAttributes.cs") for p in generated), "missing ordinary SDK generated inputs")
        analyzers = [(base / a[len("/analyzer:"):]).resolve() for a in args if a.startswith("/analyzer:")]
        if name == "Tl.Pack.Motion":
            need(analyzers.count(libs / "tl" / ANALYZER) == 1, "wrong shipped TL analyzer")
        if name == "Tl.Unity":
            need(sum(p.name == "Frent.Native.Entities.Generator.dll" and p.is_relative_to(out / "artifacts" / "bin") for p in analyzers) == 1, "wrong source-built Frent generator")
        actual[name] = {"compilerArgvSha256": hashlib.sha256("\0".join(args).encode()).hexdigest(),
                        "trackedCount": len(tracked), "generated": {str(p): file_record(p) for p in sorted(generated)},
                        "testSdkInputs": package_generated,
                        "output": file_record(output)}
    need(set(actual) == set(PROJECTS), "missing actual compiler command")
    return actual


def binary_snapshot(out):
    root = out / "artifacts" / "bin"
    tests = list(root.rglob("Tl.Pack.Motion.Tests.dll"))
    need(len(tests) == 1, "ambiguous test assembly")
    test = tests[0]
    carriers = {}
    for name in PROJECTS:
        if name == "Frent.Native.Entities.Generator":
            continue
        path = test.parent / f"{name}.dll"
        candidates = [p for p in root.rglob(f"{name}.dll") if p != path and p.is_file()
                      and (p.parent.parent.name == Path(PROJECTS[name][0]).stem
                           or p.parent.parent.name == name)]
        if name != "Tl.Pack.Motion.Tests":
            need(len(candidates) == 1 and sha(candidates[0]) == sha(path), "test carrier is not exact fresh product output")
        carriers[name] = file_record(path)
    for filename in ("Tl.Pack.Motion.Tests.deps.json", "Tl.Pack.Motion.Tests.runtimeconfig.json", "nunit.framework.dll", "NUnit3.TestAdapter.dll", "testhost.dll"):
        carriers[filename] = file_record(test.parent / filename)
    adapter = out / "nuget" / "nunit3testadapter" / "4.5.0"
    matches = [p for p in adapter.rglob("NUnit3.TestAdapter.dll") if p.is_file() and sha(p) == carriers["NUnit3.TestAdapter.dll"]["sha256"]]
    need(len(matches) == 1 and "netcoreapp3.1" in matches[0].parts, "wrong actual NUnit adapter bytes")
    package_member(out, "nunit3testadapter", "4.5.0", matches[0])
    for package, version, filename in (
        ("nunit", "3.14.0", "nunit.framework.dll"),
        ("microsoft.testplatform.testhost", "17.12.0", "testhost.dll"),
    ):
        paths = list((out / "nuget" / package / version).rglob(filename))
        matching = [p for p in paths if p.is_file() and file_record(p) == carriers[filename]]
        need(len(matching) == 1, "wrong or ambiguous actual test dependency bytes")
        package_member(out, package, version, matching[0])
    runtimeconfig = json.loads((test.parent / "Tl.Pack.Motion.Tests.runtimeconfig.json").read_text())
    need(runtimeconfig["runtimeOptions"]["tfm"] == "net10.0", "wrong test runtime config")
    return test, carriers


def canonical_codebase(value, expected, storage=False):
    if value.startswith("file://"):
        uri = urllib.parse.urlparse(value)
        if uri.scheme != "file" or uri.netloc not in ("", "localhost"):
            return False
        value = urllib.parse.unquote(uri.path)
    if storage and value == str(expected).lower():
        return True
    return value == str(expected) and Path(value).resolve() == expected


def strict_trx(path, test):
    root = ET.parse(path).getroot()
    need(root.tag == "{" + NS["t"] + "}TestRun", "unexpected test result schema")
    summary = root.find("t:ResultSummary", NS)
    need(summary is not None and summary.get("outcome") == "Completed", "incomplete test run")
    counts = summary.find("t:Counters", NS)
    need(counts is not None and all(counts.get(k) == "10" for k in ("total", "executed", "passed")), "missing ten passing cases")
    need(all(v == "0" for k, v in counts.attrib.items() if k not in ("total", "executed", "passed")), "nonpassing counter")
    for info in summary.findall(".//t:RunInfo", NS):
        text = "".join(info.itertext())
        need(info.get("outcome") in {"Information", "Info", "Passed"} and not re.search(r"\b(error|fail(?:ed|ure)?|warning|abort(?:ed)?)\b", text, re.I), "unexpected run diagnostic")
    rows = root.findall("t:Results/t:UnitTestResult", NS)
    definitions = root.findall("t:TestDefinitions/t:UnitTest", NS)
    entries = root.findall("t:TestEntries/t:TestEntry", NS)
    need(len(rows) == len(definitions) == len(entries) == 10, "wrong exact result/definition/entry census")
    defs, joined = {}, {}
    for d in definitions:
        ex, m = d.find("t:Execution", NS), d.find("t:TestMethod", NS)
        need(ex is not None and m is not None, "missing test definition detail")
        tid, eid = d.get("id"), ex.get("id")
        need(tid and eid and tid not in defs, "duplicate test definition")
        need(uuid.UUID(tid).int != 0 and uuid.UUID(eid).int != 0, "invalid ID")
        need(canonical_codebase(m.get("codeBase", ""), test) and canonical_codebase(d.get("storage", ""), test, True), "wrong test carrier identity")
        need(m.get("adapterTypeName", "").lower().rstrip("/") == "executor://nunit3testexecutor", "wrong actual executor")
        defs[tid] = (eid, m, d.get("name"))
    for e in entries:
        tid, eid = e.get("testId"), e.get("executionId")
        need(tid in defs and eid == defs[tid][0] and tid not in joined, "test entry mismatch")
        joined[tid] = eid
    result, execution_ids, test_ids = {}, set(), set()
    for r in rows:
        name, tid, eid = r.get("testName"), r.get("testId"), r.get("executionId")
        need(name in CASE_NAMES and name not in result and r.get("outcome") == "Passed", "unexpected or repeated result")
        need(tid in joined and eid == joined[tid] and tid not in test_ids and eid not in execution_ids, "raw test ID mismatch")
        m, label = defs[tid][1:]
        clazz = CASE_NAMES[name]
        method = name.split("(")[0]
        need(m.get("className") == clazz and label in {name, clazz + "." + name}, "wrong test class/display")
        need(m.get("name") in {name, method, clazz + "." + name, clazz + "." + method}, "wrong method definition")
        need(r.find("t:Output/t:ErrorInfo", NS) is None, "unexpected test error")
        result[name] = {"class": clazz, "method": method, "testId": tid, "executionId": eid}
        test_ids.add(tid)
        execution_ids.add(eid)
    need(set(result) == set(CASE_NAMES) and len(test_ids) == len(execution_ids) == 10, "incomplete exact test identity")
    return result


def main():
    need(len(sys.argv) == 6 and sys.argv[1] in ("pre", "built", "post"), "usage: judge.py pre|built|post FRENT LIBS OUT SDK")
    mode = sys.argv[1]
    frent, libs, out, sdk = (canon(p) for p in sys.argv[2:])
    need(not out.is_relative_to(frent) and not out.is_relative_to(libs), "evidence inside source")
    inputs, sources = input_snapshot(frent, libs, out, sdk)
    if mode == "pre":
        target = out / "inputs.json"
        need(not target.exists(), "input receipt already exists")
        target.write_text(json.dumps(inputs, sort_keys=True, indent=2) + "\n")
        print("MOTION10_INPUTS_OK sources=212 projects=7")
        return
    need(inputs == json.loads((out / "inputs.json").read_text()), "source/toolchain drift")
    graphs = graph_snapshot(frent, out)
    compilers = compiler_snapshot(frent, libs, out, sdk, sources)
    test, binaries = binary_snapshot(out)
    for name in PROJECTS:
        if name == "Frent.Native.Entities.Generator":
            continue
        need(compilers[name]["output"] == binaries[name], "test product not identical to emitted compiler output")
    compiled_generator = list((out / "artifacts" / "bin" / "Frent.Native.Entities.Generator").rglob("Frent.Native.Entities.Generator.dll"))
    need(len(compiled_generator) == 1 and file_record(compiled_generator[0]) == compilers["Frent.Native.Entities.Generator"]["output"],
         "emitted generator not identical to source-built output")
    built = {"graphs": graphs, "compilers": compilers, "binaries": binaries,
             "buildLog": file_record(out / "build.log"), "buildExit": file_record(out / "build.exit"),
             "compilerGenerator": file_record(compiled_generator[0])}
    need((out / "build.exit").read_text().strip() == "0", "nonzero actual build")
    if mode == "built":
        target = out / "built.json"
        need(not target.exists(), "build receipt already exists")
        target.write_text(json.dumps(built, sort_keys=True, indent=2) + "\n")
        print("MOTION10_BUILD_OK projects=7 sources=212")
        return
    need(built == json.loads((out / "built.json").read_text()), "built graph or carrier changed during testing")
    result = strict_trx(out / "motion-results" / "motion-runtime.trx", test)
    log = (out / "test.log").read_text()
    need(re.search(r"NUnit Adapter v?4\.5\.0(?:\.0)?", log), "missing actual NUnit adapter banner")
    trace = (out / "hosttrace.log").read_text(errors="strict")
    selected = set(re.findall(r"(?m)^Chose FX version \[([^\r\n]+)\]$", trace))
    need(selected == {str(sdk / "shared" / "Microsoft.NETCore.App" / RUNTIME)}, "wrong actual selected host runtime")
    tpa = re.findall(r"(?m)^Adding tpa entry: (.+?), AssemblyVersion: [^\r\n]*?, FileVersion: [^\r\n]*$", trace)
    for name in ("Frent.Native", "Frent.Native.Entities", "StudioTlCore", "Tl.Unity", "Tl.Pack.Motion", "Tl.Pack.Motion.Tests"):
        filename = name + ".dll"
        need({p for p in tpa if Path(p).name == filename} == {str(test.parent / filename)},
             "wrong actual resolved test product carrier")
    need("testhost.dll" in trace, "missing actual testhost entry")
    for r in ("build.exit", "test.exit"):
        need((out / r).read_text().strip() == "0", "nonzero actual phase exit")
    receipt = {
        "result": "CURRENT_PIN_MANAGED_MOTION_ONLY_10_OF_10",
        "refs": {"frent": FRENT, "tl": TL, "tl.motion": MOTION},
        "trees": TREES, "sdk": SDK_VERSION, "runtime": RUNTIME,
        "inputs": file_record(out / "inputs.json"), "preTest": file_record(out / "built.json"),
        "graphs": graphs, "compilers": compilers, "binaries": binaries, "cases": result,
        "raw": {str(p.relative_to(out)): file_record(p) for p in
                (out/"build.log", out/"test.log", out/"build.exit", out/"test.exit",
                 out/"sdk.log", out/"hosttrace.log", out/"motion-results"/"motion-runtime.trx")},
    }
    final = out / "verdict.json"
    need(not final.exists(), "verdict already exists")
    final.write_text(json.dumps(receipt, sort_keys=True, indent=2) + "\n")
    for name, info in sorted(result.items()):
        print("MOTION10_CASE", info["class"] + "." + name, info["testId"], info["executionId"])
    print("MOTION10_PASS 10/10 sha256=" + sha(final))


if __name__ == "__main__":
    try:
        main()
    except (ValueError, OSError, KeyError, ET.ParseError, subprocess.CalledProcessError, TypeError, zipfile.BadZipFile) as exc:
        print("MOTION10_HOLD " + type(exc).__name__ + (": " + str(exc) if type(exc) is ValueError else ""), file=sys.stderr)
        raise SystemExit(1)
