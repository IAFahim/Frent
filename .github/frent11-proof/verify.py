from collections import Counter
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import xml.etree.ElementTree as ET


BASE = "88e388ad3de7b2d7f5add30d97136d7db94b5732"
PATCH_SHA256 = "b39050549daef55188f1a4ecda6b16239de8ed74f92517b4e139bea3043be6fd"
PROJECT = "Frent.Tests/Frent.Tests.csproj"
REGRESSION = "Update_DoesNotRepeatAnEntityCreatedDuringAnEarlierQuery"
REGRESSION_PATH = "Frent.Tests/DeferredQueryUpdateTests.cs"
HELPER = "Frent.Tests/Helpers/Memory.cs"
HANDLE = "Frent.Tests/ComponentHandleTests.cs"
LIB = "Frent.Tests/bin/Release/net10.0/Frent.dll"
CASES = ("ComponentHandle_Disposes", "EnsureCapacityGeneric_Allocates")
NS = {"t": "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"}


def assure(condition, reason):
    if not condition:
        raise RuntimeError(reason)


def sha256(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def case_name(text):
    return text.split("(", 1)[0].rsplit(".", 1)[-1]


def records(path):
    doc = ET.parse(path)
    return [
        (case_name(t.attrib["testName"]), t.attrib["outcome"],
         tuple(map(int, re.findall(r"Allocated: (\d+)",
                 t.findtext("t:Output/t:StdOut", default="", namespaces=NS)))))
        for t in doc.findall(".//t:UnitTestResult", NS)
    ]


def check(arm, rows, total, fail_set, counts=None):
    outcomes = Counter(outcome for _, outcome, _ in rows)
    failed = Counter(name for name, outcome, _ in rows if outcome == "Failed")
    assure(len(rows) == total and set(outcomes) <= {"Passed", "Failed"} and
           set(failed) == set(fail_set) and (counts is None or failed == counts),
           f"{arm} unexpected results: total={len(rows)}, outcomes={outcomes}, failed={failed}")
    return {"passed": outcomes["Passed"], "failed": dict(failed)}


def warnings(log, source):
    result = set()
    for line in log.read_text().splitlines():
        if match := re.search(r"^(.*?)\s*:\s*warning ([A-Z]+\d+)\s*:\s*(.*)$", line):
            origin, code, message = match.groups()
            origin = re.sub(r"\(\d+,\d+(?:,\d+,\d+)?\)$", "", origin.strip())
            origin = origin.removeprefix(str(source) + "/")
            message = message.removeprefix(" ").replace(str(source) + "/", "")
            result.add((origin, code, message))
    return sorted(result)


def main(source, evidence):
    evidence.mkdir(parents=True, exist_ok=False)
    patch = Path(__file__).with_name("deferred.patch")
    assure(sha256(patch) == PATCH_SHA256, "wrong deferred patch bytes")
    dotnet = Path(os.environ["DOTNET_INSTALL_DIR"]) / "dotnet"

    def run(args, log=None, allow_fail=False):
        result = subprocess.run(list(map(str, args)), cwd=source,
                                stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
        if log:
            (evidence / log).write_bytes(result.stdout)
        if not allow_fail and result.returncode:
            raise RuntimeError(f"{args}: exit {result.returncode}\n{result.stdout[-4000:].decode(errors='replace')}")
        return result

    def tracked(expected=()):
        actual = tuple(run(["git", "diff", "--name-only", "HEAD"]).stdout.decode().splitlines())
        assure(set(actual) == set(expected), f"unexpected tracked changes: {actual}")

    def apply(*args):
        run(["git", "apply", *args, "--check", patch])
        run(["git", "apply", *args, patch])

    def build(label, rebuild=False):
        args = ["--no-restore", "--configuration", "Release"]
        if rebuild:
            args += ["-t:Rebuild"]
        log = label + "-build.log"
        run([dotnet, "build", PROJECT, *args], log)
        return warnings(evidence / log, source)

    def test(label, *args):
        proc = run([dotnet, "test", PROJECT, "--configuration", "Release",
                    "--no-restore", "--no-build", "--logger", f"trx;LogFileName={label}.trx",
                    "--results-directory", evidence, *args],
                   f"{label}.log", allow_fail=True)
        rows = records(evidence / f"{label}.trx")
        assure(proc.returncode == int(any(row[1] == "Failed" for row in rows)),
               f"{label}: CLI exit {proc.returncode} does not match TRX")
        return rows

    assure(run(["git", "rev-parse", "HEAD"]).stdout.decode().strip() == BASE, "wrong source checkout")
    tracked()
    assure(not (source / REGRESSION_PATH).exists(), "regression already in baseline")
    (source / "global.json").write_text('{"sdk":{"version":"10.0.403","rollForward":"disable"}}\n')
    run([dotnet, "--info"], "dotnet.txt")
    assure(run([dotnet, "--version"]).stdout.decode().strip() == "10.0.403", "SDK drift")
    runtimes = run([dotnet, "--list-runtimes"], "runtimes.txt").stdout.decode().splitlines()
    assure([line.split()[1] for line in runtimes if line.startswith("Microsoft.NETCore.App ")]
           == ["10.0.14"], "this diagnostic needs the bundled 10.0.14 runtime only")
    report = {"base": BASE, "deferred_patch_sha256": PATCH_SHA256}
    (evidence / "inputs.json").write_text(json.dumps(report, indent=2) + "\n")
    run([dotnet, "restore", PROJECT], "restore.log")

    stock_warn = build("stock", rebuild=True)
    stock = test("stock")
    failed_stock = {name for name, outcome, _ in stock if outcome == "Failed"}
    assure(failed_stock in (set(), set(CASES)), f"unexpected stock failures: {failed_stock}")
    report["stock"] = check("stock", stock, 458, failed_stock)
    report["stock"]["runtime_sha256"] = sha256(source / LIB)
    report["stock"]["deltas"] = allocation_deltas(stock, 24 if failed_stock else 0)

    helper = source / HELPER
    helper_before = helper.read_bytes()
    assure(helper_before.count(b"Is.EqualTo(0)") == 1, "expected one boxed-zero assertion")
    helper.write_bytes(helper_before.replace(b"Is.EqualTo(0)", b"Is.Zero"))
    tracked((HELPER,))
    helper_warn = build("helper", rebuild=True)
    helper_rows = test("helper")
    report["helper"] = check("helper", helper_rows, 458, set())
    report["helper"]["runtime_sha256"] = sha256(source / LIB)
    assure(report["stock"]["runtime_sha256"] == report["helper"]["runtime_sha256"],
           "helper-only arm changed Frent runtime bytes")
    report["helper"]["deltas"] = allocation_deltas(helper_rows, 0)

    handle = source / HANDLE
    handle_before = handle.read_bytes()
    assure(handle_before.count(b"Memory.NotAllocated();") == 1, "unexpected plant site")
    handle.write_bytes(handle_before.replace(
        b"Memory.NotAllocated();", b"GC.KeepAlive(new object()); Memory.NotAllocated();"))
    try:
        tracked((HELPER, HANDLE))
        build("allocation-plant")
        planted = test("allocation-plant", "--filter", f"FullyQualifiedName~{CASES[0]}")
        report["allocation_plant"] = check("allocation-plant", planted, 1, {CASES[0]})
        assure(planted[0][2] == (24,), f"plant did not fail at precisely 24 B: {planted}")
        report["allocation_plant"]["bytes"] = 24
    finally:
        handle.write_bytes(handle_before)

    apply("--include=" + REGRESSION_PATH)
    try:
        tracked((HELPER,))
        assure((source / REGRESSION_PATH).is_file(), "exact regression fixture not applied")
        build("regression-plant")
        report["regression_plant"] = check(
            "regression-plant", test("regression-plant", "--filter",
                                     f"FullyQualifiedName~{REGRESSION}"),
            2, {REGRESSION}, Counter({REGRESSION: 2}))
        witness = ET.parse(evidence / "regression-plant.trx").findall(".//t:ErrorInfo/t:Message", NS)
        assure(len(witness) == 2 and all(re.search(r"Expected:\s*1\s+But was:\s*2", x.text or "")
                                        for x in witness),
               "regression witness did not show the duplicate count in both cases")
    finally:
        apply("--reverse", "--include=" + REGRESSION_PATH)

    apply()
    tracked((HELPER, "Frent/World.cs"))
    combined_warn = build("combined", rebuild=True)
    combined = test("combined")
    report["combined"] = check("combined", combined, 460, set())
    assure(sum(name == REGRESSION for name, _, _ in combined) == 2, "combined lost regression cases")
    report["combined"]["deltas"] = allocation_deltas(combined, 0)
    report["combined"]["runtime_sha256"] = sha256(source / LIB)
    assure(report["helper"]["runtime_sha256"] != report["combined"]["runtime_sha256"],
           "combined arm did not change Frent runtime bytes")
    report["warnings"] = {"stock": stock_warn, "helper": helper_warn, "combined": combined_warn}
    assure(set(map(tuple, helper_warn + combined_warn)) <= set(map(tuple, stock_warn)),
           "new source warnings in helper or combined")
    report["source_sha256"] = {name: sha256(source / name)
                               for name in (HELPER, REGRESSION_PATH, "Frent/World.cs")}
    summary = evidence / "report.json"
    summary.write_text(json.dumps(report, indent=2) + "\n")
    (evidence / "manifest.sha256").write_text("".join(f"{sha256(path)}  {path.name}\n"
        for path in sorted(evidence.iterdir()) if path.is_file()))
    print(summary.read_text())


def allocation_deltas(rows, expect):
    matches = {name: deltas for name, _, deltas in rows if name in CASES}
    assure(set(matches) == set(CASES) and all(values and values[-1] == expect
           for values in matches.values()), f"unexpected zero-allocation deltas: {matches}")
    return matches


if __name__ == "__main__":
    main(*(Path(arg).resolve() for arg in sys.argv[1:]))
