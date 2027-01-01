#!/usr/bin/env python3
import hashlib
import json
import os
import pathlib
import re
import signal
import stat
import subprocess
import time
import sys
import xml.etree.ElementTree as ET
import uuid
from collections import Counter

BASE = "18977c502efa896783a7813065835496a93af394"
CANDIDATE = "43d66cc561cdbdd2ce7feba1d19a2e0a9caef40c"
BRANCH = "refs/heads/ci/115-remote-temp-43d66cc5-r2"
REPO = "IAFahim/Frent"
PREFIX = "eng/diagnostics/frent115-remote-temp"
WORKFLOW = ".github/workflows/frent115-remote-temp-diagnostic.yml"
FIXTURE = "Frent.Native.Entities.Tests/TempContinuationOwnershipTests.cs"
OLD_FIXTURE = "Frent.Native.Entities.Tests/ScheduledForTempScopeTests.cs"
OLD_FIXTURE_SHA = "2c4a772e108da596e98cad7e3b301e17ec0ebc07b98bb7bad2ea91e1732bcdc5"
JOBS = "Frent.Native.Entities/Jobs/Jobs.cs"
CLASS = "UnityCompatTests.TempContinuationOwnershipTests"
METHOD = "RemoteDependentAndInlineSiblingRetireOnlyTheirOwnTempWhileDirectParentLives"
PROJECT = "Frent.Native.Entities.Tests/Frent.Native.Entities.Tests.csproj"
FIXTURE_SHA = "5e4aa1bcb667c442033ddadc5d1def28f8e23f21a7caf23dbcfbde42282895c1"
ARMS = {
    "prerequisite": (BASE, "a9cd8129e72ad98b5216ba8ba29ce8a57b53e232", "0160351c513423e991e77ccc2ea1c1f1ffba3a30", "4a382bb2b65f56420c5c8655590b3fd70702f6fd"),
    "candidate": (CANDIDATE, "ba30bea84c6f650d07aee62b96cdc64d29357993", "cc6b46cd7940d4295426a15daa67205f455ce26d", "aa842c5853b0b7baa51e8da62c9b2eef58c127ce"),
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

def host_topology():
    affinity=sorted(os.sched_getaffinity(0))
    count=os.cpu_count()
    controllers=pathlib.Path("/proc/self/cgroup").read_text().splitlines()
    entries=[x[3:] for x in controllers if x.startswith("0::")]
    cgroup=entries[0] if len(entries)==1 and entries[0].startswith("/") else None
    quotas={}
    base=pathlib.Path("/sys/fs/cgroup")
    evidence=False
    if cgroup is not None:
        child=base/cgroup.lstrip("/")
        require(child.resolve()==child and (child==base or base in child.parents),"CPU cgroup path")
        for p in (child,*child.parents):
            if p==base or base in p.parents:
                q=p/"cpu.max"
                if q.is_file():
                    require(q.resolve()==q,"noncanonical CPU quota")
                    raw=q.read_text().strip()
                    m=re.fullmatch(r"(max|[1-9][0-9]*) ([1-9][0-9]*)",raw)
                    require(m,("CPU quota format",str(q)))
                    quotas[str(q)]=raw
        evidence=str(child/"cpu.max") in quotas and bool(quotas)
    overrides=sorted(k for k in os.environ if re.sub(r"[_-]","",k).lower().startswith(
        ("dotnetprocessorcount","complusprocessorcount","dotnetthreadpool","complusthreadpool",
         "dotnetgc","complusgc","dotnetreadytorun","complusreadytorun","dotnettiered","complustiered")))
    enough=all(q.split()[0]=="max" or int(q.split()[0])>=2*int(q.split()[1]) for q in quotas.values())
    return {"affinity":affinity,"logical":count,"cpuCgroup":cgroup,"v2QuotaEvidence":evidence,
            "cpuQuotas":quotas,"profileOverrideNames":overrides,
            "admitted":count is not None and count>=2 and len(affinity)>=2 and evidence and enough and not overrides}

def proc_status(pid):
    try:
        raw=pathlib.Path(f"/proc/{pid}/stat").read_text()
    except (FileNotFoundError,ProcessLookupError):
        return None
    end=raw.rfind(")")
    require(end>0,("process stat delimiter",pid))
    fields=raw[end+2:].split()
    require(len(fields)>19,("process stat",pid))
    return {"state":fields[0],"parent":int(fields[1]),"group":int(fields[2]),
            "session":int(fields[3]),"start":int(fields[19])}

def session_scan(pid,identity):
    leader=proc_status(pid)
    require(leader is not None and leader["parent"]==os.getpid()
            and leader["group"]==leader["session"]==pid and leader["start"]==identity["start"],
            "test leader custody lost")
    live=[]
    for p in pathlib.Path("/proc").iterdir():
        if not p.name.isdecimal():
            continue
        stat=proc_status(int(p.name))
        if stat is not None and stat["session"]==pid and stat["state"] not in ("Z","X","x"):
            live.append((int(p.name),stat["group"]))
    require(all(g==pid for _,g in live),"other live process group in owned test session")
    return leader,sorted(live)

def run_test(args,cwd,log,env,expected):
    # Functional test-host deadline only; no runtime/worker setting changes.
    limit=120.0
    grace=5.0
    record=log.with_suffix(".session.json")
    pending=[]
    proc=None
    identity=None
    started=time.monotonic()
    signals=(signal.SIGINT,signal.SIGTERM)
    handlers={sig:signal.getsignal(sig) for sig in signals}
    require(signal.getsignal(signal.SIGCHLD)==signal.SIG_DFL,"expected unreaped direct child")
    def remember(sig,_frame):
        pending.append(sig)
    def unresolved(reason):
        try:
            with record.open("x") as fp:
                json.dump({"status":"UNRESOLVED-HOLD","reason":str(reason),
                           "leader":proc.pid if proc is not None else None,"identity":identity},fp)
                fp.write("\n")
                fp.flush()
                os.fsync(fp.fileno())
        except Exception:
            pass
        finally:
            os._exit(79)
    def stop_owned(pid):
        for sig in (signal.SIGTERM,signal.SIGKILL):
            leader,live=session_scan(pid,identity)
            if leader["state"] in ("Z","X","x") and not live:
                return
            try:
                os.killpg(pid,sig)
            except ProcessLookupError:
                pass
            until=time.monotonic()+grace
            while time.monotonic()<until:
                leader,live=session_scan(pid,identity)
                if leader["state"] in ("Z","X","x") and not live:
                    return
                time.sleep(0.1)
        leader,live=session_scan(pid,identity)
        if leader["state"] not in ("Z","X","x") or live:
            unresolved("owned test group did not drain")
    for sig in signals:
        signal.signal(sig,remember)
    try:
        reason=None
        with log.open("xb") as out:
            require(not pending,"signal before test-host admission")
            started=time.monotonic()
            proc=subprocess.Popen(args,cwd=cwd,env=env,stdout=out,stderr=subprocess.STDOUT,start_new_session=True)
            try:
                identity=proc_status(proc.pid)
                if identity is None or identity["parent"]!=os.getpid() or identity["group"]!=proc.pid or identity["session"]!=proc.pid:
                    unresolved("could not bind direct unreaped test leader")
                while True:
                    leader,live=session_scan(proc.pid,identity)
                    if pending or time.monotonic()-started>=limit:
                        reason="signal" if pending else "deadline"
                        stop_owned(proc.pid)
                        break
                    if leader["state"] in ("Z","X","x") and not live:
                        time.sleep(0.1)
                        leader,live=session_scan(proc.pid,identity)
                        if leader["state"] in ("Z","X","x") and not live:
                            if pending or time.monotonic()-started>=limit:
                                reason="signal" if pending else "deadline"
                            break
                    time.sleep(0.1)
                leader,live=session_scan(proc.pid,identity)
                if leader["state"] not in ("Z","X","x") or live:
                    unresolved("test session not terminal before reap")
            except BaseException as ex:
                unresolved(ex)
            rc=proc.wait()
        if pending and reason is None:
            reason="signal"
        write_json(record,{"leader":proc.pid,"identity":identity,"status":"HOLD" if reason else "DRAINED",
                          "reason":reason,"exit":rc,"elapsedSeconds":time.monotonic()-started,
                          "signals":[int(s) for s in pending],"deadlineSeconds":limit,
                          "terminalLeaderState":leader["state"],"terminalLiveCount":len(live)})
        write_json(log.with_suffix(".exit.json"),{"argv":[str(x) for x in args],"exit":rc})
        raw=log.read_text(errors="replace")
        print(raw,end="" if raw.endswith("\n") else "\n",flush=True)
        require(reason is None and not pending,"remote test-host HOLD: "+str(reason or "signal"))
        require(rc==expected,f"{log.name}: exit {rc}, expected {expected}")
        return raw
    finally:
        for sig in signals:
            signal.signal(sig,handlers[sig])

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

def exact_markers(fixed,stdout):
    marked = marker_text(stdout)
    lines = marked.splitlines()
    require(len(lines)==2 and lines[0].startswith("FRENT_TEMP_REMOTE_ROWS ")
            and lines[1].startswith("FRENT_TEMP_REMOTE_FINAL "),("missing exact remote markers",lines))
    words = lines[0].split(" ")
    require(len(words)==2,"row marker shape")
    c = words[1].split(",")
    require(len(c)==39 and all(re.fullmatch(r"-?(0|[1-9][0-9]*)",x) for x in c),"receipt word census")
    row = list(map(int,c))
    caller,a,b = row[0],row[1],row[7]
    require(min(caller,a,b)>0 and len({caller,a,b})==3 and row[21]==a and row[12]==b
            and row[36]==caller,("FRENT_TEMP_WORKER_ADMISSION distinct actual route",row))
    at = (2,4,8,10,13,15,18,22,24,27,33)
    blocks = (1,2,1,2,2,3,2,1,2,1,1)
    byte_counts = (256,268,256,320,320,340,320,256,292,256,256)
    want = {0:caller,1:a,6:41,7:b,12:b,17:57,20:73,21:a,26:89,
            29:1,30:1,31:1,32:1,35:207,36:caller,37:1,38:1}
    failures = []
    for k,(r,n,v) in enumerate(zip(at,blocks,byte_counts)):
        retained = not fixed and k>=2
        want[r],want[r+1] = n+int(retained),v+(12 if retained else 0)
        if retained:
            failures.extend([(f"scope blocks row {r}",n,n+1,223),
                             (f"scope bytes row {r}",v,v+12,224)])
    require(set(want)==set(range(39)) and row==[want[j] for j in range(39)],
            ("remote allocation ownership receipt",row))
    final = [0,0] if fixed else [1,12]
    require(lines[1]=="FRENT_TEMP_REMOTE_FINAL "+" ".join(map(str,final)),("remote terminal counters",lines[1]))
    if not fixed:
        failures.extend([("",0,1,226),("",0,12,227)])
    require(len(failures)==(0 if fixed else 20),"intended assertion census")
    return marked,row,failures

def assertion_sites(stack,image,failures):
    source = str(image.parents[4]/FIXTURE)
    lines = [line.strip() for line in stack.splitlines() if line.strip()]
    wanted = f"at {CLASS}.{METHOD}() in {source}:line 211"
    require(lines and lines[0]==wanted,("unexpected outer failure site",lines[:1]))
    require(len(lines)==1+3*len(failures),("wrong complete assertion frame census",lines))
    previous_lambda=None
    for i,(_,_,_,line_no) in enumerate(failures,1):
        at=1+3*(i-1)
        needle=(rf"{i}\)\s+at ("+re.escape(CLASS)+r"\.<>c__DisplayClass[0-9_]+\.<"+re.escape(METHOD)
                +r">b__[0-9]+\(\)) in "+re.escape(source)+rf":line {line_no}")
        m=re.fullmatch(needle,lines[at])
        require(m and (previous_lambda is None or m[1]==previous_lambda)
                and lines[at+1]=="at NUnit.Framework.Assert.Multiple(TestDelegate testDelegate)"
                and lines[at+2]==wanted,("wrong complete assertion frames",lines[at:at+3]))
        previous_lambda=m[1]

def parse_trx(path,image,fixed):
    image=image.resolve()
    require(str(image).endswith("/Frent.Native.Entities.Tests/bin/Release/net10.0/Frent.Native.Entities.Tests.dll"),"unexpected image layout")
    raw = path.read_bytes()
    root=ET.fromstring(raw)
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
                     "NUnit3TestExecutor discovered 1 of 1 NUnit test cases using Current Discovery mode, Non-Explicit run",
                     "NUnit Adapter 4.5.0.0: Test execution complete"],("discovery banner",banner))
    counters=singleton(summary,"Counters").attrib
    passed=1 if fixed else 0
    counter_keys={"total","executed","passed","failed","error","timeout","aborted","inconclusive","passedButRunAborted",
                  "notRunnable","notExecuted","disconnected","warning","completed","inProgress","pending"}
    require(set(counters)==counter_keys
            and all(int(counters[k])==v for k,v in {"total":1,"executed":1,"passed":passed,"failed":1-passed}.items())
            and all(int(v)==0 for k,v in counters.items() if k not in {"total","executed","passed","failed"}),counters)
    rows=singleton(root,"Results")
    defs=singleton(root,"TestDefinitions")
    entries=singleton(root,"TestEntries")
    require(child_tags(rows,["UnitTestResult"]) and child_tags(defs,["UnitTest"])
            and child_tags(entries,["TestEntry"]),"TRX result/definition/entry shape")
    row=singleton(rows,"UnitTestResult")
    definition=singleton(defs,"UnitTest")
    entry=singleton(entries,"TestEntry")
    tid,eid=canonical_guid(row.get("testId")),canonical_guid(row.get("executionId"))
    require(row.get("testName")==METHOD and canonical_guid(definition.get("id"))==tid
            and canonical_guid(entry.get("testId"))==tid and canonical_guid(entry.get("executionId"))==eid,
            ("TRX row identity",row.attrib))
    meth=singleton(definition,"TestMethod")
    require(child_tags(definition,["Execution","TestMethod"]) and definition.get("name")==METHOD
            and definition.get("storage")==str(image).lower()
            and canonical_guid(singleton(definition,"Execution").get("id"))==eid
            and meth.get("className")==CLASS and meth.get("name")==METHOD
            and meth.get("adapterTypeName")=="executor://nunit3testexecutor/"
            and meth.get("codeBase")==str(image),"TRX exact definition")
    require(row.get("outcome")==("Passed" if fixed else "Failed"),("unexpected outcome",row.get("outcome")))
    out=singleton(row,"Output")
    require(child_tags(out,["StdOut"] if fixed else ["StdOut","ErrorInfo"]),"unexpected row output fields")
    marked,values,failures=exact_markers(fixed,out.findtext(NS+"StdOut",""))
    if not fixed:
        error=singleton(out,"ErrorInfo")
        require(child_tags(error,["Message","StackTrace"]),"missing exact intended failure details")
        want="Multiple failures or warnings in test: "+" ".join(
            f"{i}) "+(label+" " if label else "")+f"Expected: {before} But was: {after}"
            for i,(label,before,after,_) in enumerate(failures,1))
        require(" ".join(error.findtext(NS+"Message","").split())==want,"not exact intended assertions")
        assertion_sites(error.findtext(NS+"StackTrace",""),image,failures)
    infos=singleton(summary,"RunInfos")
    require(child_tags(infos,["RunInfo"]) and root.findall(".//"+NS+"RunInfo")==list(infos),
            "unexpected RunInfo census")
    item=singleton(infos,"RunInfo")
    require(item.get("outcome")=="Warning" and child_tags(item,["Text"])
            and marker_text(item.findtext(NS+"Text",""))==marked,"unexpected Warning or marker multiset")
    raw_sha=hashlib.sha256(raw).hexdigest()
    require(sha(path)==raw_sha,"TRX changed during parse")
    return {"passed":passed,"failed":1-passed,"runId":run_id,"executionIds":[eid],
            "ids":{METHOD:tid},"rows":{METHOD:{"outcome":row.get("outcome"),"marker":marked,"receipt":values,
                   "expectedFailureSites":[x[3] for x in failures]}},"trxSha256":raw_sha}

def event_guard(helper):
    event = json.loads(pathlib.Path(os.environ["GITHUB_EVENT_PATH"]).read_text())
    head = os.environ["GITHUB_SHA"]
    require(os.environ.get("GITHUB_REPOSITORY") == REPO and os.environ.get("GITHUB_EVENT_NAME") == "push"
            and os.environ.get("GITHUB_REF") == BRANCH and os.environ.get("GITHUB_RUN_ATTEMPT") == "1"
            and re.fullmatch(r"[1-9][0-9]*",os.environ.get("GITHUB_RUN_ID",""))
            and event.get("ref") == BRANCH and event.get("created") is True and event.get("forced") is False
            and event.get("deleted") is False and event.get("before") == "0"*40 and event.get("after") == head,
            "not the single permitted first-push event")
    require(git(helper,"rev-list","--parents","-n","1","HEAD").split() == [head,BASE]
            and git(helper,"rev-parse",BASE+"^{tree}") == ARMS["prerequisite"][1], "helper sole parent")
    require(not git(helper,"status","--porcelain","--untracked-files=all"), "helper checkout dirty")
    expected = {"A\t"+p for p in [WORKFLOW,PREFIX+"/run.py",PREFIX+"/fixture.cs.txt"]}
    require(set(git(helper,"diff-tree","-r","--no-commit-id","--name-status",BASE,head).splitlines()) == expected,
            "helper must add exactly three diagnostic files")
    for path in (WORKFLOW,PREFIX+"/run.py",PREFIX+"/fixture.cs.txt"):
        require(re.fullmatch(r"100644 blob [0-9a-f]{40}\t"+re.escape(path),git(helper,"ls-tree","HEAD","--",path))
                and (helper/path).resolve()==helper/path and (helper/path).is_file(),("helper leaf",path))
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
               "image-before.json","image-after.json","verdict.json","test.session.json"} | {name+".project.assets.json" for name in GRAPH}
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

def owned_directory(path):
    require(path.resolve()==path,("noncanonical receipt directory",str(path)))
    st=path.stat(follow_symlinks=False)
    require(stat.S_ISDIR(st.st_mode) and st.st_uid==os.getuid(),("unowned receipt directory",str(path)))
    return {"dev":st.st_dev,"ino":st.st_ino,"uid":st.st_uid}

def owned_read(path):
    require(path.resolve()==path,("noncanonical receipt file",str(path)))
    def signature(st):
        require(stat.S_ISREG(st.st_mode) and st.st_uid==os.getuid() and st.st_nlink==1,
                ("unowned/nonregular receipt",str(path)))
        return (st.st_dev,st.st_ino,st.st_uid,st.st_nlink,st.st_size,st.st_mtime_ns,st.st_ctime_ns)
    before=signature(path.stat(follow_symlinks=False))
    fd=os.open(path,os.O_RDONLY|os.O_NOFOLLOW|os.O_CLOEXEC)
    with os.fdopen(fd,"rb") as fp:
        require(signature(os.fstat(fp.fileno()))==before,("receipt identity changed on open",str(path)))
        raw=fp.read()
        require(signature(os.fstat(fp.fileno()))==before,("receipt changed during read",str(path)))
    require(signature(path.stat(follow_symlinks=False))==before and len(raw)==before[4],
            ("receipt path changed during read",str(path)))
    return raw,{"dev":before[0],"ino":before[1],"uid":before[2],"size":before[4]}

def verify_upload(receipt,head,expected_terminal,run_id):
    require(re.fullmatch(r"[0-9a-f]{64}",expected_terminal),"missing completed producer terminal hash")
    root_owner=owned_directory(receipt)
    files={}
    def bound(path,digest):
        raw,stamp=owned_read(path)
        actual=hashlib.sha256(raw).hexdigest()
        require(actual==digest,("completed receipt hash changed",str(path)))
        key=path.relative_to(receipt).as_posix()
        require(key not in files,"duplicate seal path")
        files[key]={"sha256":actual,**stamp}
        return raw
    terminal=json.loads(bound(receipt/"TERMINAL.json",expected_terminal))
    require(terminal["helper"]==head and terminal["runId"]==run_id and terminal["attempt"]==1
            and terminal["receiptDirectory"]==root_owner and set(terminal["arms"])==set(ARMS)
            and set(terminal["verifiedRaw"])==set(ARMS) and set(terminal["armDirectories"])==set(ARMS),
            "terminal run/owner/arm binding")
    root_names={"START.json","sdk-info.log","sdk-info.exit.json","topology.json"}
    require(set(terminal["rootRaw"])==root_names,"root receipt census")
    root_raw={}
    for name in sorted(root_names):
        root_raw[name]=bound(receipt/name,terminal["rootRaw"][name])
    start=json.loads(root_raw["START.json"])
    require(start["helper"]==head and start["runId"]==run_id and start["attempt"]==1
            and start["receiptDirectory"]==root_owner and start["fixtureSha256"]==FIXTURE_SHA,
            "START run/owner binding")
    topology=json.loads(root_raw["topology.json"])
    require(topology["admitted"] is True and topology["v2QuotaEvidence"] is True and topology["cpuQuotas"],
            "missing admitted CPU evidence")
    arm_names={"restore.log","restore.exit.json","build.log","build.exit.json","test.log","test.exit.json","focused.trx",
               "image-before.json","image-after.json","verdict.json","test.session.json"} | {name+".project.assets.json" for name in GRAPH}
    require({p.name for p in receipt.iterdir()}==root_names|set(ARMS)|{"TERMINAL.json"},"unexpected upload root paths")
    for arm in ARMS:
        out=receipt/arm
        stamp=owned_directory(out)
        require(stamp==terminal["armDirectories"][arm] and set(terminal["verifiedRaw"][arm])==arm_names
                and {p.name for p in out.iterdir()}==arm_names,("unowned or incomplete arm",arm))
        expected=0 if arm=="candidate" else 1
        raw={}
        for name in sorted(arm_names):
            raw[name]=bound(out/name,terminal["verifiedRaw"][arm][name])
        host=json.loads(raw["test.session.json"])
        leader=host["leader"]
        identity=host["identity"]
        require(host["status"]=="DRAINED" and host["reason"] is None and host["signals"]==[]
                and host["exit"]==expected and host["deadlineSeconds"]==120.0
                and host["terminalLeaderState"] in ("Z","X","x") and host["terminalLiveCount"]==0
                and isinstance(leader,int) and leader>0 and identity["group"]==identity["session"]==leader
                and identity["parent"]>0 and identity["start"]>0
                and json.loads(raw["test.exit.json"])["exit"]==expected,
                ("test session not proven terminal",arm))
        verdict=json.loads(raw["verdict.json"])
        want=1 if arm=="candidate" else 0
        require(verdict["passed"]==want and verdict["failed"]==1-want
                and verdict["trxSha256"]==hashlib.sha256(raw["focused.trx"]).hexdigest()
                and terminal["arms"][arm]=={"passed":want,"failed":1-want,"tree":ARMS[arm][2],
                    "trxSha256":verdict["trxSha256"],"runId":verdict["runId"]},
                ("arm verdict binding",arm))
        require(owned_directory(out)==stamp and {p.name for p in out.iterdir()}==arm_names,
                ("arm directory changed",arm))
    require(len(files)==35 and len({(x["dev"],x["ino"]) for x in files.values()})==35
            and owned_directory(receipt)==root_owner
            and {p.name for p in receipt.iterdir()}==root_names|set(ARMS)|{"TERMINAL.json"},
            "completed upload file identity/census")
    return {"status":"COMPLETE_OWNED_ONLY","helper":head,"runId":run_id,"attempt":1,
            "receiptDirectory":root_owner,"terminalSha256":expected_terminal,"files":files}

def seal():
    workspace=pathlib.Path(os.environ["GITHUB_WORKSPACE"]).resolve()
    head=event_guard(workspace/"diagnostic")
    receipt=pathlib.Path(os.environ["RUNNER_TEMP"]).resolve()/"frent115-remote-receipts"
    data=verify_upload(receipt,head,os.environ["EXPECT_TERMINAL_SHA"],os.environ["GITHUB_RUN_ID"])
    dest=receipt/"SEAL.json"
    write_json(dest,data)
    raw,stamp=owned_read(dest)
    require(json.loads(raw)==data and (stamp["dev"],stamp["ino"]) not in {(v["dev"],v["ino"]) for v in data["files"].values()}
            and owned_directory(receipt)==data["receiptDirectory"]
            and {p.name for p in receipt.iterdir()}==set(ARMS)|{"START.json","sdk-info.log","sdk-info.exit.json",
                    "topology.json","TERMINAL.json","SEAL.json"},"seal readback/identity")
    print("COMPLETE_OWNED_ONLY",hashlib.sha256(raw).hexdigest(),flush=True)

def main():
    workspace = pathlib.Path(os.environ["GITHUB_WORKSPACE"]).resolve()
    helper = workspace/"diagnostic"
    head = event_guard(helper)
    payload = helper/PREFIX
    fixture = payload/"fixture.cs.txt"
    require(sha(fixture) == FIXTURE_SHA, "fixture pin")
    temp = pathlib.Path(os.environ["RUNNER_TEMP"]).resolve()
    sdk = temp/"frent115-remote-sdk"
    dotnet = sdk/"dotnet"
    receipt = temp/"frent115-remote-receipts"
    require(receipt.is_dir() and not receipt.is_symlink() and not any(receipt.iterdir()), "receipt not fresh")
    receipt_owner=owned_directory(receipt)
    cache = temp/"frent115-remote-packages"
    config = temp/"frent115-remote-nuget.config"
    cache.mkdir()
    with config.open("x") as f:
        f.write('<configuration><packageSources><clear/><add key="nuget.org" value="https://api.nuget.org/v3/index.json"/></packageSources><fallbackPackageFolders><clear/></fallbackPackageFolders></configuration>\n')
    env = os.environ.copy()
    env.update({"DOTNET_ROOT":str(sdk),"DOTNET_ROOT_X64":str(sdk),"DOTNET_HOST_PATH":str(dotnet),
                "DOTNET_CLI_USE_MSBUILD_SERVER":"0","MSBUILDDISABLENODEREUSE":"1","DOTNET_CLI_HOME":str(temp/"frent115-remote-home"),
                "NUGET_PACKAGES":str(cache),"NUGET_HTTP_CACHE_PATH":str(temp/"frent115-remote-http"),
                "DOTNET_CLI_TELEMETRY_OPTOUT":"1","DOTNET_NOLOGO":"1","DOTNET_CLI_UI_LANGUAGE":"en-US",
                "LC_ALL":"C.UTF-8","LANG":"C.UTF-8"})
    require(os.uname().sysname == "Linux" and os.uname().machine == "x86_64", "wrong host architecture")
    topology = host_topology()
    write_json(receipt/"topology.json",topology)
    require(topology["admitted"],"FRENT_TEMP_WORKER_ADMISSION insufficient natural hosted topology")
    info = run([str(dotnet),"--info"],helper,receipt/"sdk-info.log",env)
    versions = subprocess.check_output([str(dotnet),"--list-sdks"],cwd=helper,env=env,text=True)
    runtimes = subprocess.check_output([str(dotnet),"--list-runtimes"],cwd=helper,env=env,text=True)
    require([x.split()[0] for x in versions.splitlines()] == ["10.0.403"]
            and [x.split()[1] for x in runtimes.splitlines() if x.startswith("Microsoft.NETCore.App ")] == ["10.0.14"]
            and subprocess.check_output([str(dotnet),"--version"],cwd=helper,env=env,text=True).strip() == "10.0.403",
            "pinned SDK/runtime mismatch")
    sdk_hashes = sdk_identity(sdk)
    write_json(receipt/"START.json",{"sdkHashes":sdk_hashes,"helper":head,"helperTree":git(helper,"rev-parse","HEAD^{tree}"),
               "sdk":versions,"runtimes":runtimes,"fixtureSha256":sha(fixture),
               "runId":os.environ["GITHUB_RUN_ID"],"attempt":1,"receiptDirectory":receipt_owner})
    root_raw = {name:sha(receipt/name) for name in ["START.json","sdk-info.log","sdk-info.exit.json","topology.json"]}
    config_hash = sha(config)
    previous_graph, previous_ids, previous_adapter = None,None,None
    verdicts, retained, run_ids, execution_ids = {}, {}, set(), set()
    arm_owners={}
    args = ["--disable-build-servers","-m:1","-nr:false","-p:UseSharedCompilation=false","-warnaserror"]
    for arm,(commit,tree,projected,jobs_sha) in ARMS.items():
        source = workspace/arm
        out = receipt/arm
        out.mkdir()
        arm_owners[arm]=owned_directory(out)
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
        run_test([str(dotnet),"test",PROJECT,"-c","Release","--no-build","--no-restore",*args,
             "--filter","FullyQualifiedName="+CLASS+"."+METHOD,"--logger","trx;LogFileName=focused.trx",
             "--results-directory",str(out),"--","RunConfiguration.TreatNoTestsAsError=true"],
            source,out/"test.log",env,expected=0 if fixed else 1)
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
                         "trxSha256":verdict["trxSha256"],"runId":verdict["runId"]}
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
            and host_topology()==topology and owned_directory(receipt)==receipt_owner
            and all(owned_directory(receipt/arm)==stamp for arm,stamp in arm_owners.items())
            and set(p.name for p in receipt.iterdir()) == (set(ARMS)|set(root_raw))
            and all(sha(receipt/name)==digest for name,digest in root_raw.items()), "terminal host/helper/run custody")
    write_json(receipt/"TERMINAL.json",{"scope":"standalone distinct worker dependency Temp ownership only","arms":verdicts,
                                        "noFullSuite":True,"noNativeOrUnity":True,"helper":head,
                                        "runId":os.environ["GITHUB_RUN_ID"],"attempt":1,"receiptDirectory":receipt_owner,
                                        "armDirectories":arm_owners,"sdkHashes":sdk_hashes,"rootRaw":root_raw,"nugetConfigSha256":config_hash,
                                        "verifiedRaw":{a:v["raw"] for a,v in retained.items()}})
    print("Exact focused diagnostic: unchanged #112 0/1 known serial leak, published #115 1/1 actual separate-worker continuation",flush=True)

if __name__ == "__main__":
    if sys.argv[1:]==[]:
        main()
    elif sys.argv[1:]==["seal"]:
        seal()
    else:
        raise RuntimeError("unexpected command")
