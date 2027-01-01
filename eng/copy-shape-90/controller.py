#!/usr/bin/env python3
import base64
import hashlib
import json
import os
import pathlib
import re
import shlex
import shutil
import signal
import subprocess
import sys
import time

P = pathlib.Path
BASE = "5704b577b5185db0fc4cf8febba6ded61e95ef42"
TREES = {"stock": "d28e45bb0bce989fca3568a0912c73700a51a373", "candidate": "eb13fcd81c6a63dac72bbfb49b3d02453bbb6ae0"}
PRODUCTS = {
    "stock": {"Frent.Native/Jobs.cs": "6fbe8e304363af8dddc007fcb0596f96c0be5001", "Frent.Native.Entities/Jobs/Jobs.cs": "1f6fef257db7564e0f32e54572e7d5ac57f2842f"},
    "candidate": {"Frent.Native/Jobs.cs": "ddbb187c811e5e1103f81fa969d86d3918aa6b23", "Frent.Native.Entities/Jobs/Jobs.cs": "0751aaebeec96b8bfc7205fed9aeef96636be47a"},
}
PROBE = {"Probe.cs": "12e04685ce702e3dbf8fc41f39ef42f396ef8f1b88707b8f063f8ef627a6886b", "FrentScheduleCopyProbe.csproj": "d372ecb56d4f62a67c9c7c62da6f5ac3cc0f2e498fd598c8ff91bb23e9e7a7ac"}
PATCH = "2bee86c31458d835986f123648a136d978a5d0b99434627cc73ac4732b8c9934"
SDK_ARCHIVE = "b7b3d8461cf98b07d2552ce9199702fa3ad010ac2671a5f8cd5136f7534e50f6855ba7bbb02b11494563f1d04156276a31cda1103b900e5eecd0d9473dc7b9c5"
NAMES = ("Frent.Native", "Frent.Native.Entities")
PROBE_NAME = "FrentScheduleCopyProbe"
LINK_PACKAGES = {
    "Microsoft.NET.ILLink.Tasks/8.0.33": "dG9SM/0/zOTIE1UvSrveD1iDyEJjThqPqSnreExgqQWSoGWvze0esDi0faRk3C44IO1kqCeEX6AeCxWmBOppfw==",
    "Microsoft.NET.ILLink.Tasks/10.0.14": "YlTamXppEQls6DYWt7RdUuwWDb0lyw/vXCaGeQpLCpsLmfwGuCkOz/vIGgMTV7ECsJcavkCOkxZXv9s8rdAHkQ==",
}
METHODS = {"public-pointer-schedule": 4, "nested-execute": 3, "growth-helper": 5, "prepare-helper": 4}
JIT_FILTER = "RunSmall RunLarge ScheduleWithInitialGrowth PrepareParallelFor Schedule Execute ExecuteRange RunBody Run Work Join RunClaimed"
JIT_ASSEMBLIES = "FrentScheduleCopyProbe Frent.Native Frent.Native.Entities"
FRESH_MEM = 5450000
ACTIVE_MEM = 4718592
DISK = 8388608
LOG_CAP = 64 * 1024 * 1024

class Hold(Exception):
    pass

def need(ok, reason):
    if not ok:
        raise Hold(reason)

def sha(p, algorithm="sha256"):
    need(p.is_file() and not p.is_symlink(), "missing ordinary evidence file")
    with p.open("rb") as f:
        return hashlib.file_digest(f, algorithm).hexdigest()

def dump(value):
    return json.dumps(value, sort_keys=True, separators=(",", ":"))

def digest(value):
    return hashlib.sha256(dump(value).encode()).hexdigest()

def read(p, limit=LOG_CAP):
    need(p.is_file() and not p.is_symlink() and p.stat().st_size <= limit, "missing or oversized diagnostic")
    return p.read_text(encoding="utf-8", errors="strict")

def memory():
    return int(re.search(r"^MemAvailable:\s+(\d+) kB$", P("/proc/meminfo").read_text(), re.M)[1])

def free_kib(p):
    s = os.statvfs(p)
    return s.f_bavail * s.f_frsize // 1024

def admit(fresh):
    avail = memory()
    need(avail >= (FRESH_MEM if fresh else ACTIVE_MEM), "memory floor")
    need(free_kib(STAGE) >= DISK and free_kib(P("/tmp")) >= 1048576, "disk floor")
    return avail

def make_dir(p):
    need(not p.exists() and not p.is_symlink(), "fresh stage collision")
    p.mkdir(mode=0o700)
    return p

def git(root, *args):
    return subprocess.check_output(["git", "-C", str(root), *args], text=True, timeout=20).strip()

def source(arm):
    root = STAGE / arm
    need(git(root, "rev-parse", "HEAD") == BASE and git(root, "write-tree") == TREES[arm], "source tree identity")
    expected = "" if arm == "stock" else "\n".join("M  " + x for x in sorted(PRODUCTS[arm]))
    need(git(root, "status", "--porcelain=v1", "--untracked-files=all") == expected, "unexpected source paths")
    for path, git_id in PRODUCTS[arm].items():
        need(git(root, "hash-object", path) == git_id, "product leaf identity")
    need(git(root, "diff", "--name-only") == "", "unstaged source changes")

def probe_source():
    for name, h in PROBE.items():
        need(sha(PROBE_ROOT / name) == h, "probe source changed")
    need(sha(HELPER / "product.patch") == PATCH, "patch literal changed")
    need({p.name for p in PROBE_ROOT.iterdir() if p.is_file()} == set(PROBE) | {"Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props", ".editorconfig"}, "probe top-level file census")
    for name in ("Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props"):
        need((PROBE_ROOT / name).read_bytes() == b"<Project />\n", "probe build barrier changed")
    need((PROBE_ROOT / ".editorconfig").read_bytes() == b"root = true\n", "probe editorconfig barrier changed")

def console_receipt():
    phases={k:{"exit":v["exit"],"logSHA256":v["logSHA256"],"terminalSessionEmpty":v["terminalSessionEmpty"]} for k,v in REPORT["phases"].items()}
    arms={k:{field:v[field] for field in ("captures","stdoutSHA256","traceSHA256","jitSHA256","jitSanitizedSHA256") if field in v} for k,v in REPORT["probeArms"].items()}
    return {"status":REPORT["status"],"reason":REPORT.get("reason"),"activePhase":REPORT.get("activePhase"),"phases":phases,"arms":arms}

def receipt(reason=None):
    if reason is not None:
        REPORT["status"] = "HOLD"
        REPORT["reason"] = reason
    p = PUBLIC / "receipt.new"
    with p.open("w", encoding="utf-8") as f:
        f.write(dump(REPORT) + "\n")
        f.flush()
        os.fsync(f.fileno())
    os.replace(p, PUBLIC / "receipt.json")

def unresolved(reason):
    try:
        receipt(reason)
        print("COPY_SHAPE_RECEIPT "+dump(console_receipt()), flush=True)
    finally:
        os._exit(79)

def proc(pid):
    try:
        s = P(f"/proc/{pid}/stat").read_text()
    except (FileNotFoundError, ProcessLookupError):
        return None
    a = s[s.rfind(")") + 2:].split()
    return (a[0], int(a[1]), int(a[2]), int(a[3]), int(a[19]))

def members(sid):
    rows = []
    for p in P("/proc").iterdir():
        if not p.name.isdigit():
            continue
        try:
            v = proc(int(p.name))
        except PermissionError:
            continue
        if v is not None and v[3] == sid and v[0] not in ("Z", "X"):
            rows.append((int(p.name), v[2]))
    return rows

interrupted = False
def mark(*_):
    global interrupted
    interrupted = True

def leader(p, ident):
    q = proc(p.pid)
    if q is None or q[1:] != ident[1:]:
        unresolved("lost unreaped leader identity")
    return q

def finish(p, ident):
    q = leader(p, ident)
    if q[0] not in ("Z", "X") or members(p.pid):
        return None
    q = leader(p, ident)
    if q[0] not in ("Z", "X") or members(p.pid):
        return None
    return p.wait()

def kill_owned(p, ident, sig):
    leader(p, ident)
    try:
        os.killpg(p.pid, sig)
    except ProcessLookupError:
        pass

def cleanup(p, ident):
    try:
        kill_owned(p, ident, signal.SIGTERM)
        for _ in range(20):
            if finish(p, ident) is not None:
                return
            time.sleep(.25)
        kill_owned(p, ident, signal.SIGKILL)
        for _ in range(40):
            if finish(p, ident) is not None:
                return
            time.sleep(.25)
    except BaseException:
        pass
    unresolved("owned session cleanup unresolved")

def phase(label, args, cwd, env, seconds, sidecars=()):
    for arm in TREES:
        source(arm)
    probe_source()
    minimum = admit(True)
    need(not interrupted, "interrupted before phase")
    log = LOGS / (label + ".log")
    REPORT["activePhase"] = label
    with log.open("xb") as stream:
        p = subprocess.Popen([str(a) for a in args], cwd=cwd, env=env, stdout=stream, stderr=subprocess.STDOUT, start_new_session=True)
        try:
            ident = proc(p.pid)
        except BaseException:
            unresolved("unproved own session")
        if ident is None or ident[1:4] != (os.getpid(), p.pid, p.pid):
            unresolved("unproved own session")
        now = last = time.monotonic()
        deadline = now + seconds
        stop = None
        kill_at = None
        samples = 0
        try:
            while True:
                leader(p, ident)
                live = members(p.pid)
                now = time.monotonic()
                try:
                    minimum = min(minimum, admit(False))
                    samples += 1
                    need(all(not x.exists() or x.stat().st_size <= LOG_CAP for x in (log, *sidecars)), "diagnostic size floor")
                except (Hold, OSError):
                    stop = stop or ("resource or log cap", now)
                if interrupted:
                    stop = stop or ("interrupted", now)
                if now - last > 2:
                    stop = stop or ("sample gap", now)
                last = now
                if now >= deadline:
                    stop = stop or ("phase timeout", now)
                if any(group != p.pid for _, group in live):
                    stop = stop or ("unexpected own session subgroup", now)
                rc = finish(p, ident)
                if rc is not None:
                    break
                if stop is not None and kill_at is None:
                    kill_owned(p, ident, signal.SIGTERM)
                    kill_at = now + 5
                elif kill_at is not None and now >= kill_at:
                    kill_owned(p, ident, signal.SIGKILL)
                    kill_at = float("inf")
                if stop is not None and now - stop[1] >= 15:
                    unresolved("owned session did not terminate")
                time.sleep(.25)
        except BaseException:
            cleanup(p, ident)
            raise Hold("phase monitor failure")
    REPORT["phases"][label] = {"exit": rc, "samples": samples, "minMemAvailableKiB": minimum,
                              "terminalSessionEmpty": True, "logSHA256": sha(log)}
    REPORT.pop("activePhase", None)
    need(stop is None and rc == 0, "phase did not complete normally: " + label)
    admit(True)
    for arm in TREES:
        source(arm)
    probe_source()
    return log

def normalize(x, root):
    if isinstance(x, str):
        return x.replace(str(root), "<ARM_ROOT>")
    if isinstance(x, list):
        return [normalize(v, root) for v in x]
    if isinstance(x, dict):
        return {normalize(k, root): normalize(v, root) for k, v in x.items()}
    return x

def project_graph(root, rel, tfms, refs, packages):
    f = root / rel / "obj/project.assets.json"
    x = json.loads(read(f))
    r = x["project"]["restore"]
    need(r["projectName"] == rel, "restore project name")
    need(P(r["projectPath"]).resolve() == (root / rel / (rel + ".csproj")).resolve(), "restore project path")
    need(P(r["outputPath"]).resolve() == (root / rel / "obj").resolve(), "restore output path")
    need(set(r["originalTargetFrameworks"]) == set(tfms) == set(x["targets"]) == set(r["frameworks"]), "restore TFM identity")
    need({P(k).resolve() for k in x["packageFolders"]} == {CACHE}, "wrong package location")
    need(set(r["sources"]) == {"https://api.nuget.org/v3/index.json"}, "wrong package source")
    for v in r["frameworks"].values():
        need({P(k).resolve() for k in v["projectReferences"]} == {root / q for q in refs}, "project reference graph")
    actual = {k: v["sha512"] for k, v in x["libraries"].items() if v["type"] == "package"}
    need(actual == packages, "package graph differs from prior pinned SDK contract")
    for key, content in actual.items():
        name, version = key.lower().split("/")
        meta = json.loads(read(CACHE / name / version / ".nupkg.metadata"))
        need(meta.get("contentHash") == content and meta.get("source") == "https://api.nuget.org/v3/index.json", "package metadata/source")
    norm = normalize({k: x[k] for k in ("targets", "libraries", "projectFileDependencyGroups", "project")}, root)
    return {"logical": digest(norm), "raw": sha(f), "tfms": sorted(tfms), "packages": actual}

def product_graph(arm):
    root = STAGE / arm
    return {
        "Native": project_graph(root, "Frent.Native", ("netstandard2.1", "net8.0", "net10.0"), (), LINK_PACKAGES),
        "Entities": project_graph(root, "Frent.Native.Entities", ("net10.0",), ("Frent.Native/Frent.Native.csproj",), {})
    }

def cache_seal():
    rows = {}
    archives = {}
    for p in sorted(CACHE.rglob("*")):
        need(not p.is_symlink(), "package symlink")
        if not p.is_file():
            continue
        rel = str(p.relative_to(CACHE))
        rows[rel] = sha(p)
        if p.suffix == ".nupkg":
            archives[rel] = rows[rel]
    need(archives, "no real restored archives")
    return {"all": digest(rows), "archives": archives, "files": len(rows)}

def compiler(log, root, expected):
    native = (SDK / "sdk/10.0.403/Roslyn/bincore/csc").resolve()
    managed = (SDK / "sdk/10.0.403/Roslyn/bincore/csc.dll").resolve()
    calls = {}
    txt = read(log)
    for line in txt.splitlines():
        if "/Roslyn/bincore/csc" not in line:
            continue
        try:
            a = shlex.split(line.strip())
        except ValueError:
            continue
        if not a:
            continue
        if P(a[0]).resolve() == native:
            v = a[1:]
        elif len(a) >= 3 and P(a[0]).resolve() == DOTNET and a[1] == "exec" and P(a[2]).resolve() == managed:
            v = a[3:]
        else:
            continue
        outs = [q[5:].replace("\\", "/") for q in v if q.startswith("/out:")]
        defs = [q[8:].split(";") for q in v if q.startswith("/define:")]
        need(len(outs) == len(defs) == 1 and outs[0] in expected and outs[0] not in calls, "unexpected compiler target")
        d = set(defs[0])
        need("/optimize+" in v and {"RELEASE", "NET10_0"} <= d and not d.intersection({"DEBUG", "FRENT_NATIVE_CHECKS", "FRENT_SAFETY", "FRENT_BURST"}), "not ordinary Release net10")
        calls[outs[0]] = v
    need(set(calls) == set(expected), "wrong actual compiler target census")
    for target, value in expected.items():
        source_root, leaf = value
        args = calls[target]
        need(sum((source_root / q).resolve() == (source_root / leaf).resolve() for q in args if q.endswith(".cs")) == 1, "changed source not compiled exactly once")
    for kind in ("Warning", "Error"):
        need(re.findall(r"^\s*(\d+) " + kind + r"\(s\)\s*$", txt, re.M) == ["0"], "compiler diagnostics")
    return calls

def build_product(arm):
    root = STAGE / arm
    proj = root / "Frent.Native.Entities/Frent.Native.Entities.csproj"
    env = build_env(root)
    phase(arm+"-restore", [DOTNET, "restore", proj, "--configfile", CONFIG, "--disable-parallel", "--disable-build-servers", "-m:1", "-nr:false", "-warnaserror"], root, env, 180)
    graph = product_graph(arm)
    cache = cache_seal()
    log = phase(arm+"-build", [DOTNET, "build", proj, "-c", "Release", "--no-restore", "--disable-build-servers", "-warnaserror", "-m:1", "-nr:false", "-p:UseSharedCompilation=false", "-v:normal"], root, env, 240)
    a, b = ("obj/Release/net10.0/" + n + ".dll" for n in NAMES)
    calls = compiler(log, root, {a: (root / NAMES[0], "Jobs.cs"), b: (root / NAMES[1], "Jobs/Jobs.cs")})
    need("/reference:" + str(root / NAMES[0] / "obj/Release/net10.0/ref/Frent.Native.dll") in calls[b], "wrong native compiler reference")
    need(product_graph(arm) == graph and cache_seal() == cache, "graph/cache changed during build")
    dst = root / NAMES[1] / "bin/Release/net10.0"
    binary = {}
    for n in NAMES:
        for ext in (".dll", ".pdb"):
            origin = root / n / "bin/Release/net10.0" / (n + ext)
            target = dst / (n + ext)
            need(sha(origin) == sha(target), "dependency copy identity")
            binary[n+ext] = sha(target)
    return {"graph": graph, "cache": cache, "binary": binary, "compilerArgSHA256": {k: digest(normalize(v, root)) for k,v in calls.items()}}, dst

def build_env(root):
    e = dict(BASE_ENV)
    e["NUGET_PACKAGES"] = str(CACHE)
    return e

def file_inventory(p):
    return {str(f.relative_to(p)): sha(f) for f in sorted(p.rglob("*")) if f.is_file()}

def probe_build(stock_dir):
    proj = PROBE_ROOT / (PROBE_NAME + ".csproj")
    env = build_env(PROBE_ROOT)
    phase("probe-restore", [DOTNET, "restore", proj, "--configfile", CONFIG, "--disable-parallel", "--disable-build-servers", "-m:1", "-nr:false", "-warnaserror", "-p:ProbeProductDir="+str(stock_dir)], PROBE_ROOT, env, 120)
    graph = json.loads(read(PROBE_ROOT / "obj/project.assets.json"))
    need(set(graph["targets"]) == {"net10.0"} and not graph["libraries"] and {P(x).resolve() for x in graph["packageFolders"]} == {CACHE}, "probe not framework-only")
    r = graph["project"]["restore"]
    need(P(r["projectPath"]).resolve() == proj and set(r["sources"]) == {"https://api.nuget.org/v3/index.json"} and not r["frameworks"]["net10.0"]["projectReferences"], "probe restore identity")
    raw_graph = sha(PROBE_ROOT / "obj/project.assets.json")
    log = phase("probe-build", [DOTNET, "build", proj, "-c", "Release", "--no-restore", "--disable-build-servers", "-warnaserror", "-m:1", "-nr:false", "-p:UseSharedCompilation=false", "-p:ProbeProductDir="+str(stock_dir), "-v:normal"], PROBE_ROOT, env, 120)
    target = "obj/Release/net10.0/" + PROBE_NAME + ".dll"
    args = compiler(log, PROBE_ROOT, {target: (PROBE_ROOT, "Probe.cs")})[target]
    for n in NAMES:
        need("/reference:" + str(stock_dir / (n+".dll")) in args, "probe compiled against wrong product")
    source_args = [q for q in args if q.endswith(".cs")]
    need(len(source_args) == 3 and sum(q.endswith("AssemblyInfo.cs") for q in source_args) == 1 and sum(q.endswith("AssemblyAttributes.cs") for q in source_args) == 1, "unexpected probe source inputs")
    need(sha(PROBE_ROOT / "obj/project.assets.json") == raw_graph, "probe graph changed")
    dst = PROBE_ROOT / "bin/Release/net10.0"
    for n in NAMES:
        for ext in (".dll", ".pdb"):
            need(sha(dst / (n+ext)) == sha(stock_dir / (n+ext)), "probe copied stock wrong")
    return dst, {"graphSHA256": raw_graph, "compilerArgSHA256": digest(args), "files": file_inventory(dst)}

def probe_output(raw, arm, binaries, probe_sha):
    lines = raw.splitlines()
    need(len(lines) >= 40 and lines[-1] == "FRENT_COPY_SHAPE_DONE" and lines.count("FRENT_COPY_SHAPE_DONE") == 1, "missing sole probe completion")
    expected_prefix = [
        f"ENV arm={arm} runtime=.NET 10.0.14 arch=X64 pointer=8",
        "IMAGE name=Frent.Native sha256="+binaries["Frent.Native.dll"]+" tfm=.NETCoreApp,Version=v10.0",
        "IMAGE name=Frent.Native.Entities sha256="+binaries["Frent.Native.Entities.dll"]+" tfm=.NETCoreApp,Version=v10.0",
        "PROBE_SHA "+probe_sha,
        "OUTPUT type=small route=completed count=4 digest=166",
        "OUTPUT type=small route=pending-nested count=4 digest=166",
        "OUTPUT type=large route=completed count=4 digest=15626894",
        "OUTPUT type=large route=pending-nested count=4 digest=15626894",
    ]
    need(lines[:8] == expected_prefix, "wrong runtime, product, probe or digest rows")
    at = 8
    table = {}
    for kind, size_line in (("small", "SIZE type=small user=16 adapter=32 pooled_body=32"),
                            ("large", "SIZE type=large user=6464 adapter=6480 pooled_body=6480")):
        need(lines[at] == size_line, "wrong exact body size")
        at += 1
        for k, nparam in METHODS.items():
            label = kind + ":" + k
            h = re.fullmatch(r"IL_BEGIN label=(\S+) owner=(.+) method=(.+) token=([0-9a-f]{8}) len=(\d+) raw=([0-9a-f]+) maxstack=(\d+) initlocals=(True|False)", lines[at])
            need(h is not None and h[1] == label and int(h[5])*2 == len(h[6]), "wrong closed IL header")
            owner = {"public-pointer-schedule":"Unity.Jobs.JobExtensions", "nested-execute":"Unity.Jobs.ParallelForDeferAdapter", "growth-helper":"Frent.Native.NativeJobs", "prepare-helper":"Frent.Native.NativeJobs"}[k]
            method = {"public-pointer-schedule":"Schedule", "nested-execute":"Execute", "growth-helper":"ScheduleWithInitialGrowth", "prepare-helper":"PrepareParallelFor"}[k]
            need(h[2].startswith(owner) and method in h[3], "wrong method identity")
            need((kind.title()+"Body") in (h[2]+h[3]), "wrong closed user type")
            at += 1
            params = []
            for i in range(nparam):
                p = re.fullmatch(r"IL_PARAM index=(\d+) type=(.+) byref=(True|False) in=(True|False) out=(True|False)", lines[at])
                need(p is not None and int(p[1]) == i, "wrong IL parameter census")
                params.append(p.groups())
                at += 1
            if k == "public-pointer-schedule":
                need(params[0][1].endswith(kind.title()+"Body") and [p[1] for p in params[1:]] == ["System.Int32*", "System.Int32", "Unity.Jobs.JobHandle"], "wrong public pointer signature")
            elif k == "nested-execute":
                need([p[1] for p in params] == ["System.Int32"]*3, "wrong nested Execute signature")
            if k in ("growth-helper", "prepare-helper"):
                need(params[0][1].startswith("Unity.Jobs.ParallelForDeferAdapter") and kind.title()+"Body" in params[0][1], "wrong closed adapter parameter")
                tail = ["System.Int32", "Frent.Native.JobHandle", "Frent.Native.ScheduleOptions&", "Frent.Native.InitialPoolGrowth"] if k=="growth-helper" else ["System.Int32", "Frent.Native.ScheduleOptions&", "Frent.Native.InitialPoolGrowth"]
                need([p[1] for p in params[1:]]==tail, "wrong exact helper signature")
                need(params[0][2:] == ("True" if arm=="candidate" else "False",
                                        "True" if arm=="candidate" and k=="prepare-helper" else "False", "False"), "wrong ref/in metadata")
            while at < len(lines) and lines[at].startswith("IL_LOCAL index="):
                at += 1
            offsets = []
            while at < len(lines) and lines[at].startswith("IL "):
                v = re.match(r"^IL ([0-9a-f]+) \S+", lines[at])
                need(v is not None, "invalid IL operation")
                offsets.append(int(v[1],16))
                at += 1
            need(offsets and offsets[0] == 0 and offsets == sorted(set(offsets)) and offsets[-1] < int(h[5]) and lines[at] == "IL_END label="+label, "IL dump incomplete")
            at += 1
            table[label] = {"token":h[4], "length":int(h[5]), "rawSHA256":hashlib.sha256(bytes.fromhex(h[6])).hexdigest()}
    need(at == len(lines)-1 and len(table)==8, "extra or missing probe output")
    return table

def jit_content(raw):
    parts = re.split(r"^; Assembly listing for method (.+)$", raw, flags=re.M)
    need(len(parts) >= 3 and len(parts)%2 == 1, "no actual JIT listing")
    headers = parts[1::2]
    profiles = set()
    sizes = []
    for header, body in zip(headers,parts[2::2]):
        profile = re.findall(r"^; Emitting (.+)$", body, re.M)
        totals = list(re.finditer(r"^; Total bytes of code (\d+)[ \t]*$", body, re.M))
        need(len(profile)==1 and len(totals)==1 and int(totals[0][1])>0, "incomplete JIT listing boundary")
        need(not body[totals[0].end():].strip(), "unexpected data after JIT listing end")
        need(re.search(r"^[ \t]{4,}[a-z][a-z0-9.]+(?:[ \t]+[^\r\n]*)?$",body[:totals[0].start()],re.M) is not None, "JIT listing lacks actual instruction")
        profiles.add(profile[0])
        sizes.append({"header":header,"codeBytes":int(totals[0][1])})
    for method in ("RunSmall", "RunLarge"):
        matching = [h for h in headers if "FrentScheduleCopyProbe.Program:"+method+"(" in h]
        need(len(matching)==1 and "(FullOpts)" in matching[0], "missing FullOpts caller listing")
    need(all("(FullOpts)" in h for h in headers), "mixed JIT listing tiers")
    return {"listingCount":len(headers), "profiles":sorted(profiles), "closedHeadersSHA256":digest(headers),"listingSizeSHA256":digest(sizes)}

def redact(s):
    for a,b in sorted(((str(STAGE),"<STAGE>"), (str(WORKSPACE),"<WORKSPACE>"), (str(P.home()),"<HOME>")), key=lambda x:-len(x[0])):
        if a != "/":
            s=s.replace(a,b)
    return s

def actual_host(trace, image):
    raw = read(trace)
    paths = set(re.findall(r"^Chose FX version \[([^\r\n]+)\]$", raw, re.M))
    need(paths == {str(SDK / "shared/Microsoft.NETCore.App/10.0.14")}, "wrong selected real runtime path")
    tpa = re.findall(r"^Adding tpa entry: (.+?), AssemblyVersion: [^\r\n]*?, FileVersion: [^\r\n]*$", raw, re.M)
    for n in (*NAMES, PROBE_NAME):
        need({p for p in tpa if P(p).name == n+".dll"} == {str(image/(n+".dll"))}, "wrong real host assembly path")

def run_arm(arm, common, actual, product_dir):
    image = STAGE / "images" / arm
    need(not image.exists(), "stale arm image")
    shutil.copytree(common, image)
    if arm == "candidate":
        for name in actual["binary"]:
            shutil.copy2(product_dir/name, image/name)
    inv = file_inventory(image)
    expected = file_inventory(common)
    expected.update(actual["binary"])
    need(inv == expected, "candidate image changed unrelated files")
    jit = LOGS / (arm+"-jit.raw")
    trace = LOGS / (arm+"-hosttrace.raw")
    need(not jit.exists() and not trace.exists(), "stale JIT/host log")
    e = dict(BASE_ENV)
    e.update({"COMPlus_TieredCompilation":"0", "COMPlus_JitDisasm":JIT_FILTER,
              "COMPlus_JitDisasmAssemblies":JIT_ASSEMBLIES, "COMPlus_JitStdOutFile":str(jit),
              "COREHOST_TRACE":"1", "COREHOST_TRACEFILE":str(trace)})
    log = phase(arm+"-probe", [DOTNET, image/(PROBE_NAME+".dll"), arm,
                    actual["binary"]["Frent.Native.dll"], actual["binary"]["Frent.Native.Entities.dll"]],
                    image, e, 120, (jit, trace))
    stdout = read(log)
    markers = probe_output(stdout, arm, actual["binary"], inv[PROBE_NAME+".dll"])
    actual_host(trace, image)
    need(file_inventory(image)==inv, "runtime image changed")
    captures=[]
    for line in stdout.splitlines()[4:8]:
        match=re.fullmatch(r"OUTPUT type=(small|large) route=(completed|pending-nested) count=(\d+) digest=(\d+)",line)
        need(match is not None,"missing verified capture row")
        captures.append({"type":match[1],"route":match[2],"count":int(match[3]),"digest":int(match[4])})
    result = {"probeSHA256":inv[PROBE_NAME+".dll"], "stdoutSHA256":sha(log), "traceSHA256":sha(trace),
              "methods":markers, "image":inv, "captures":captures}
    REPORT["probeArms"][arm] = result
    (PUBLIC/(arm+"-probe.txt")).write_text(redact(stdout), encoding="utf-8")
    raw=read(jit)
    result["jitSHA256"]=sha(jit)
    (PUBLIC/(arm+"-jit.txt")).write_text(redact(raw), encoding="utf-8")
    result["jitSanitizedSHA256"]=sha(PUBLIC/(arm+"-jit.txt"))
    result["stdoutSanitizedSHA256"]=sha(PUBLIC/(arm+"-probe.txt"))
    result.update(jit_content(raw))
    return result

def main():
    need(os.environ.get("GITHUB_ACTIONS")=="true" and os.environ.get("CI")=="true" and os.uname().machine=="x86_64", "requires ordinary hosted Linux x64")
    need(signal.getsignal(signal.SIGCHLD)==signal.SIG_DFL, "unexpected SIGCHLD")
    signal.signal(signal.SIGINT, mark)
    signal.signal(signal.SIGTERM, mark)
    admit(True)
    for arm in TREES:
        source(arm)
    probe_source()
    need(sha(SDK/"sdk.tgz","sha512")==SDK_ARCHIVE, "SDK archive mismatch")
    need(DOTNET.is_file() and (SDK/"sdk/10.0.403/Roslyn/bincore/csc.dll").is_file(), "exact SDK absent")
    sdklog=phase("sdk-version",[DOTNET,"--version"],PROBE_ROOT,BASE_ENV,30)
    need(read(sdklog).strip()=="10.0.403","unexpected SDK")
    rlog=phase("sdk-runtimes",[DOTNET,"--list-runtimes"],PROBE_ROOT,BASE_ENV,30)
    need([l.split()[1] for l in read(rlog).splitlines() if l.startswith("Microsoft.NETCore.App ")]==["10.0.14"],"wrong dedicated runtime inventory")
    REPORT["toolchain"]={"sdk":"10.0.403","runtime":"10.0.14","sdkArchiveSHA512":SDK_ARCHIVE,
        "dotnet":sha(DOTNET),"cscNative":sha(SDK/"sdk/10.0.403/Roslyn/bincore/csc"),
        "cscManaged":sha(SDK/"sdk/10.0.403/Roslyn/bincore/csc.dll"),
        "runtimeCoreCLR":sha(SDK/"shared/Microsoft.NETCore.App/10.0.14/libcoreclr.so"),
        "runtimeJIT":sha(SDK/"shared/Microsoft.NETCore.App/10.0.14/libclrjit.so")}
    products={}
    for arm in TREES:
        actual, folder = build_product(arm)
        products[arm]=(actual,folder)
        REPORT["products"][arm]=actual
    a,b=(products[k][0] for k in TREES)
    need({k:v["logical"] for k,v in a["graph"].items()} == {k:v["logical"] for k,v in b["graph"].items()}, "different fresh graph")
    need(a["cache"]==b["cache"], "package cache changed between arms")
    need(a["compilerArgSHA256"]==b["compilerArgSHA256"], "normalized ordinary compiler argv differs between arms")
    need(all(a["binary"][n+".dll"] != b["binary"][n+".dll"] for n in NAMES), "candidate DLL not rebuilt")
    common, pv=probe_build(products["stock"][1])
    REPORT["probeBuild"]=pv
    need(cache_seal()==a["cache"], "probe introduced package drift")
    make_dir(STAGE/"images")
    results={}
    for arm in TREES:
        results[arm]=run_arm(arm,common,*products[arm])
    need(results["stock"]["probeSHA256"]==results["candidate"]["probeSHA256"], "probe host differs")
    need(results["stock"]["profiles"]==results["candidate"]["profiles"], "JIT ISA/profile differs")
    for arm in TREES:
        source(arm)
        need(product_graph(arm)==products[arm][0]["graph"], "terminal graph drift")
        need(all(sha(products[arm][1]/name)==h for name,h in products[arm][0]["binary"].items()), "terminal compiled product drift")
    for arm in TREES:
        result=results[arm]
        image=STAGE/"images"/arm
        stdout=LOGS/(arm+"-probe.log")
        jit=LOGS/(arm+"-jit.raw")
        trace=LOGS/(arm+"-hosttrace.raw")
        need(file_inventory(image)==result["image"] and sha(stdout)==result["stdoutSHA256"] and sha(jit)==result["jitSHA256"] and sha(trace)==result["traceSHA256"],"terminal actual probe carrier drift")
        need(probe_output(read(stdout),arm,products[arm][0]["binary"],result["probeSHA256"])==result["methods"],"terminal probe reparse")
        actual_host(trace,image)
        need(all(result[k]==v for k,v in jit_content(read(jit)).items()), "terminal JIT reparse")
        need(sha(PUBLIC/(arm+"-probe.txt"))==result["stdoutSanitizedSHA256"] and sha(PUBLIC/(arm+"-jit.txt"))==result["jitSanitizedSHA256"], "terminal sanitized evidence drift")
    need(file_inventory(common)==pv["files"] and cache_seal()==a["cache"], "terminal probe/cache drift")
    need(sha(DOTNET)==REPORT["toolchain"]["dotnet"] and sha(SDK/"sdk/10.0.403/Roslyn/bincore/csc")==REPORT["toolchain"]["cscNative"] and sha(SDK/"sdk/10.0.403/Roslyn/bincore/csc.dll")==REPORT["toolchain"]["cscManaged"] and sha(SDK/"shared/Microsoft.NETCore.App/10.0.14/libcoreclr.so")==REPORT["toolchain"]["runtimeCoreCLR"] and sha(SDK/"shared/Microsoft.NETCore.App/10.0.14/libclrjit.so")==REPORT["toolchain"]["runtimeJIT"], "terminal SDK carrier drift")
    probe_source()
    admit(True)
    need(not interrupted, "interrupted before terminal")
    REPORT["status"]="CLOSED_PROBE_EXECUTED_JIT_REVIEW_REQUIRED"
    print("COPY_SHAPE_RECEIPT "+dump(console_receipt()),flush=True)
    receipt()

if __name__ == "__main__":
    if len(sys.argv)!=2:
        raise SystemExit("usage: controller.py ABSOLUTE_STAGE")
    STAGE=P(sys.argv[1]).resolve(strict=True)
    WORKSPACE=P(os.environ["GITHUB_WORKSPACE"]).resolve(strict=True)
    need(STAGE.parent==P(os.environ["RUNNER_TEMP"]).resolve() and STAGE.name=="frent90-copy-shape-5704b577", "wrong stage")
    HELPER=STAGE/"helper"
    PROBE_ROOT=STAGE/"probe"
    SDK=STAGE/"sdk"
    DOTNET=(SDK/"dotnet").resolve(strict=True)
    PUBLIC=make_dir(STAGE/"public")
    LOGS=make_dir(STAGE/"logs")
    CACHE=make_dir(STAGE/"packages")
    home=make_dir(STAGE/"home")
    temp=make_dir(STAGE/"tmp")
    cli=make_dir(STAGE/"dotnet-home")
    http=make_dir(STAGE/"http-cache")
    CONFIG=STAGE/"NuGet.Config"
    CONFIG.write_text('<?xml version="1.0"?><configuration><packageSources><clear/><add key="nuget.org" value="https://api.nuget.org/v3/index.json" protocolVersion="3"/></packageSources></configuration>\n',encoding="utf-8")
    BASE_ENV={"PATH":str(SDK)+":/usr/bin:/bin","HOME":str(home),"DOTNET_ROOT":str(SDK),"DOTNET_ROOT_X64":str(SDK),
        "DOTNET_CLI_HOME":str(cli),"TMPDIR":str(temp),"TMP":str(temp),"TEMP":str(temp),"NUGET_HTTP_CACHE_PATH":str(http),
        "LANG":"C.UTF-8","LC_ALL":"C.UTF-8","TZ":"UTC","DOTNET_CLI_TELEMETRY_OPTOUT":"1",
        "DOTNET_SKIP_FIRST_TIME_EXPERIENCE":"1","DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER":"1",
        "MSBUILDDISABLENODEREUSE":"1","DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE":"1",
        "UseSharedCompilation":"false","BuildInParallel":"false","RestoreBuildInParallel":"false"}
    REPORT={"status":"HOLD","base":BASE,"trees":TREES,"phases":{},"products":{},"probeArms":{}}
    try:
        main()
    except BaseException as exc:
        reason=str(exc) if isinstance(exc,Hold) else type(exc).__name__
        try:
            receipt(reason)
        finally:
            print("COPY_SHAPE_RECEIPT "+dump(console_receipt()),file=sys.stderr,flush=True)
        raise SystemExit(1)
