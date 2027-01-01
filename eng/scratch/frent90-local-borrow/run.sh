#!/usr/bin/env bash
set -euo pipefail
export LC_ALL=C DOTNET_CLI_UI_LANGUAGE=en-US DOTNET_NOLOGO=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
phase=admission
evidence=
owned=0
owner_pid="$BASHPID"
stage() {
    phase="$1"
    printf 'STAGE %s\n' "$phase"
    if [ "$owned" = 1 ]; then printf '%s\n' "$phase" > "$evidence/current-stage.txt"; fi
}
terminal() {
    rc=$?
    if [ "$BASHPID" != "$owner_pid" ]; then return "$rc"; fi
    trap - EXIT
    set +e
    if [ "$owned" = 1 ] && [ -f "$evidence/current-stage.txt" ]; then read -r phase < "$evidence/current-stage.txt"; fi
    if ! [[ "$phase" =~ ^[a-z0-9-]+$ ]]; then phase=unknown; fi
    if [ "$owned" = 1 ]; then
        if ! printf 'status=%d stage=%s\n' "$rc" "$phase" > "$evidence/terminal.txt"; then
            if [ "$rc" = 0 ]; then rc=1; fi
            phase=terminal-receipt-write-failed
        fi
    fi
    printf 'TERMINAL status=%d stage=%s\n' "$rc" "$phase"
    exit "$rc"
}
trap terminal EXIT
stage admission
test "$#" = 3
test "${FRENT90_BORROW_APPROVED:-}" = 1
helper="$(cd "$1" && pwd -P)"
product="$(realpath "$2")"
fixture="$(realpath "$3")"
pin=5704b577b5185db0fc4cf8febba6ded61e95ef42
test "$(git -C "$helper" rev-parse "$pin^{tree}")" = d28e45bb0bce989fca3568a0912c73700a51a373
test "$(git -C "$helper" rev-parse "$pin:.github/workflows/package-tests.yml")" = 65bfac32c433d31224194f2e21df4318e4019d89
test "$(git hash-object "$product")" = e106954ec18561a92d94eac2e371196500cf026e
test "$(git hash-object "$fixture")" = 42b700e9152aa074fa857e639b71c897c43e6dfb
: "${RUNNER_TEMP:?}"
test "$(uname -m)" = x86_64
temp="$(realpath "$RUNNER_TEMP")"
root="$temp/frent90-local-borrow-5704-work"
evidence="$temp/frent90-local-borrow-5704-results"
test ! -e "$root" && test ! -e "$evidence"
mkdir "$root" "$evidence"
owned=1
stage sdk-install
export DOTNET_ROOT="$root/sdk" DOTNET_ROOT_X64="$root/sdk" DOTNET_CLI_HOME="$root/cli" NUGET_PACKAGES="$root/nuget"
export NUGET_HTTP_CACHE_PATH="$root/nuget-http" NUGET_SCRATCH="$root/nuget-scratch"
export PATH="$DOTNET_ROOT:$PATH"
mkdir "$DOTNET_ROOT" "$DOTNET_CLI_HOME" "$NUGET_PACKAGES" "$NUGET_HTTP_CACHE_PATH" "$NUGET_SCRATCH"
curl --fail --silent --show-error --location --proto '=https' --proto-redir '=https' --retry 3 --max-time 300 \
    -o "$DOTNET_ROOT/sdk.tgz" https://builds.dotnet.microsoft.com/dotnet/Sdk/10.0.403/dotnet-sdk-10.0.403-linux-x64.tar.gz
printf '%s  %s\n' b7b3d8461cf98b07d2552ce9199702fa3ad010ac2671a5f8cd5136f7534e50f6855ba7bbb02b11494563f1d04156276a31cda1103b900e5eecd0d9473dc7b9c5 "$DOTNET_ROOT/sdk.tgz" | sha512sum --strict --check | tee "$evidence/sdk-archive.log"
tar -xzf "$DOTNET_ROOT/sdk.tgz" -C "$DOTNET_ROOT" --no-same-owner
test "$(command -v dotnet)" = "$DOTNET_ROOT/dotnet"
test "$(dotnet --version)" = 10.0.403
test "$(dotnet --list-runtimes | awk '$1 == "Microsoft.NETCore.App" {print $2}')" = 10.0.14
dotnet --info | tee "$evidence/sdk.log"
stage nuget-admission
python3 -I -B - <<'PY'
import os
forbidden={'restoresources','restoreadditionalprojectsources','restoreconfigfile','vss_nuget_external_feed_endpoints','artifacts_credentialprovider_feed_endpoints'}
unexpected=sum(k.lower() in forbidden or k.lower().startswith('nugetpackagesourcecredentials_') for k in os.environ)
print(f'unexpected_restore_or_credential_variables={unexpected}')
if unexpected: raise SystemExit(1)
PY
if dotnet nuget list source --format short > "$root/nuget-sources.raw" 2>&1; then
    python3 -I -B - "$root/nuget-sources.raw" <<'PY' | tee "$evidence/nuget-sources.log"
import pathlib, sys
rows = [x.split(None, 1) for x in pathlib.Path(sys.argv[1]).read_text().splitlines() if x.strip()]
ok=rows == [['E', 'https://api.nuget.org/v3/index.json']]
print(f'source_rows={len(rows)} sole_public_expected={int(ok)}')
if not ok: raise SystemExit(1)
PY
else
    printf 'NuGet source inspection failed; raw unexpected source output withheld.\n' | tee "$evidence/nuget-sources.log"
    exit 1
fi
test -z "${FRENT_DOCS_UPDATE:-}"
test -z "${NativeTfm:-}"
test -z "${FrentBurst:-}"
test -z "${FRENT_MINIGAME_SCENE+x}"
test -z "${FRENT_MINIGAME_UNITY_TXT+x}"
for arm in stock candidate; do
    stage "$arm-projection"
    git -C "$helper" worktree add --detach "$root/$arm" "$pin"
    (
        cd "$root/$arm"
        test "$(git rev-parse HEAD)" = "$pin"
        test "$(git write-tree)" = d28e45bb0bce989fca3568a0912c73700a51a373
        test -z "$(git status --porcelain --untracked-files=all)"
        git apply --check --index "$fixture"
        git apply --index "$fixture"
        if [ "$arm" = candidate ]; then
            git apply --check --index "$product"
            git apply --index "$product"
            expected=eb42e2e32cc02f05a8b60c6a80ec8dbdd48ae29f
        else
            expected=2c4dd7c255d6ffda2447a75c10f0b92bde62c454
        fi
        test "$(git write-tree)" = "$expected"
        test -z "$(git diff --name-only)"
        test -z "$(git ls-files --others --exclude-standard)"
        printf '%s\n' "$expected" > "$evidence/$arm-tree.txt"
    )
done

packages=(
    Frent.Unity/com.frent.native/Runtime/Plugins/Frent.Native.dll
    Frent.Unity/com.frent.native/Runtime/Plugins/Frent.Native.stamp
    Frent.Unity/com.frent.native/Runtime/Analyzers/Frent.Native.Generator.dll
    Frent.Unity/com.frent.native/Runtime/Analyzers/Frent.Native.Generator.stamp
)
run_logged() {
    local out="$1"; shift
    local -a status
    if "$@" 2>&1 | tee "$out"; then status=("${PIPESTATUS[@]}"); else status=("${PIPESTATUS[@]}"); fi
    printf 'COMMAND status=%s logger=%s\n' "${status[0]}" "${status[1]}"
    local receipt=0
    printf '%s %s\n' "${status[0]}" "${status[1]}" > "$out.exit" || receipt=$?
    if [ "${status[0]}" != 0 ]; then return "${status[0]}"; fi
    if [ "${status[1]}" != 0 ]; then return "${status[1]}"; fi
    return "$receipt"
}
clean_summary() {
    python3 -I -B - "$1" "$2" <<'PY'
import pathlib, re, sys
text = pathlib.Path(sys.argv[1]).read_text()
pairs = [re.findall(r'(?m)^\s*(\d+) '+which+r'\(s\)\s*$', text) for which in ('Warning', 'Error')]
for rows in pairs:
    assert len(rows) >= int(sys.argv[2]) and set(rows) <= {'0'}, (sys.argv[1], rows)
assert not re.search(r'(?im)^.*\b(?:warning|error)\s+(?:CS|NU|MSB|IL|NETSDK|UAL)\d+\b',text),sys.argv[1]
PY
}
stamp_custody() {
    local out="$1"
    for f in "${packages[@]}"; do
        test -f "$f"
        sha256sum "$f"
        printf '%s  %s\n' "$(git hash-object "$f")" "$f"
    done > "$out"
    python3 -I -B - "${packages[1]}" "${packages[3]}" <<'PY'
import pathlib,re,sys
for p,tfm in zip(sys.argv[1:],('netstandard2.1','netstandard2.0')):
    rows=pathlib.Path(p).read_text().splitlines()
    assert len(rows)==4 and all('=' in x for x in rows), 'stamp shape'
    pairs=[x.split('=',1) for x in rows]; stamp=dict(pairs)
    assert set(stamp)=={'sources_hash','dll_sha256','config','tfm'} and len(stamp)==len(pairs)
    assert stamp['config']=='Release' and stamp['tfm']==tfm
    assert re.fullmatch('[0-9a-f]{40}',stamp['sources_hash']) and re.fullmatch('[0-9a-f]{64}',stamp['dll_sha256'])
PY
    cat "${packages[1]}" "${packages[3]}" > "$out.stamps"
}
tree_custody() {
    local expected="$1"
    test "$(git write-tree)" = "$expected"
    test -z "$(git ls-files --others --exclude-standard)"
    local changes
    changes="$(git diff --name-only)"
    while IFS= read -r changed; do
        [ -z "$changed" ] && continue
        case "$changed" in
            "${packages[0]}"|"${packages[1]}"|"${packages[2]}"|"${packages[3]}") ;;
            *) printf 'Unexpected working tree change: %s\n' "$changed" >&2; return 1 ;;
        esac
    done <<< "$changes"
}
receipt_one() {
    python3 -I -B - "$1" "$2" <<'PY'
import collections, hashlib, pathlib, sys, xml.etree.ElementTree as ET
p=pathlib.Path(sys.argv[1]); tag=sys.argv[2]
if not p.is_file():
    print(f'TRX {tag} absent')
else:
    try: data=p.read_bytes()
    except OSError:
        print(f'TRX {tag} unreadable')
        raise SystemExit(0)
    digest=hashlib.sha256(data).hexdigest()
    try:
        tree=ET.fromstring(data)
        rows=tree.findall('./{*}Results/{*}UnitTestResult')
        count=collections.Counter(x.get('outcome') for x in rows)
        print(f'TRX {tag} sha256={digest} rows={len(rows)} passed={count["Passed"]} failed={count["Failed"]} not_executed={count["NotExecuted"]} other={len(rows)-count["Passed"]-count["Failed"]-count["NotExecuted"]}')
    except ET.ParseError:
        print(f'TRX {tag} sha256={digest} malformed')
PY
}
test_one() {
    local dir="$1" name="$2" config="$3" tag="$4"
    local bin="$dir/bin/$config/net10.0"
    local project="$dir/$name.csproj" out="$E/$tag"
    test -f "$project"
    stage "$arm-$tag-build"
    run_logged "$out-build.log" dotnet build "$project" -c "$config" -warnaserror
    clean_summary "$out-build.log" 1
    stage "$arm-$tag-carrier"
    test -f "$bin/$name.dll"
    cmp "$bin/Frent.Native.dll" "Frent.Native/bin/$config/net10.0/Frent.Native.dll"
    case "$name" in
        Frent.Native.Entities.Tests)
            cmp "$bin/Frent.Native.Entities.dll" "Frent.Native.Entities/bin/$config/net10.0/Frent.Native.Entities.dll"
            test "$(git hash-object "$dir/Fixtures/minigame.frentscene")" = 37da805dc183c1430898cc991630dc8dbeeb2600
            test "$(git hash-object "$dir/Fixtures/minigame-unity.txt")" = cb44ab3ea8de9582598f40f7775e142a60d35206
            cmp "$dir/Fixtures/minigame.frentscene" "$bin/Fixtures/minigame.frentscene"
            cmp "$dir/Fixtures/minigame-unity.txt" "$bin/Fixtures/minigame-unity.txt"
            sha256sum "$bin/Fixtures/minigame.frentscene" "$bin/Fixtures/minigame-unity.txt" > "$out-public-fixtures.txt"
            ;;
        EntitiesSamples) cmp "$bin/Frent.Native.Entities.dll" "Frent.Native.Entities/bin/$config/net10.0/Frent.Native.Entities.dll" ;;
        Frent.Native.Generator.Tests) cmp "$bin/Frent.Native.Generator.dll" "Frent.Native.Generator/bin/$config/netstandard2.0/Frent.Native.Generator.dll" ;;
    esac
    test -f "$bin/NUnit3.TestAdapter.dll" && test -f "$bin/nunit.framework.dll" && test -f "$bin/testhost.dll"
    find "$bin" -maxdepth 1 -type f \( -name '*.dll' -o -name '*.json' \) -print0 | sort -z | xargs -0 sha256sum > "$out-carrier-before.txt"
    stage "$arm-$tag-test"
    local test_exit=0
    run_logged "$out-test.log" dotnet test "$project" -c "$config" --no-build --no-restore \
        --logger "trx;LogFileName=$tag.trx" --results-directory "$E" -- RunConfiguration.TreatNoTestsAsError=true || test_exit=$?
    local receipt_exit=0
    receipt_one "$out.trx" "$arm-$tag" | tee "$out-summary.txt" || receipt_exit=$?
    if [ "$test_exit" != 0 ]; then return "$test_exit"; fi
    if [ "$receipt_exit" != 0 ]; then return "$receipt_exit"; fi
    stage "$arm-$tag-postflight"
    test -f "$out.trx"
    find "$bin" -maxdepth 1 -type f \( -name '*.dll' -o -name '*.json' \) -print0 | sort -z | xargs -0 sha256sum > "$out-carrier-after.txt"
    cmp "$out-carrier-before.txt" "$out-carrier-after.txt"
}
graphs() {
    local p
    for p in Frent.Native Frent.Native/Burst Frent.Native.Entities Frent.Native.Generator Frent.Native.Entities.Generator \
        Frent.Native.Tests Frent.Native.Generator.Tests Frent.Native.Entities.Tests Frent.Native.Docs/Samples Frent.Native.Docs/EntitiesSamples; do
        mkdir -p "$E/graphs/$p"
        python3 -I -B - "$p/obj/project.assets.json" "$E/graphs/$p/project.assets.json" <<'PY'
import hashlib, json, pathlib, sys
src,dst=map(pathlib.Path,sys.argv[1:])
data=src.read_bytes()
try: graph=json.loads(data)
except (ValueError,UnicodeError): raise SystemExit('unexpected graph encoding; raw graph withheld')
expected='https://api.nuget.org/v3/index.json'
def strings(v):
    if isinstance(v,str): yield v
    elif isinstance(v,list):
        for x in v: yield from strings(x)
    elif isinstance(v,dict):
        for k,x in v.items(): yield k; yield from strings(x)
restore=graph.get('project',{}).get('restore',{})
sources=restore.get('sources',{})
ok=sources=={expected:{}} and all(x==expected for x in strings(graph) if '://' in x)
print(f'graph sha256={hashlib.sha256(data).hexdigest()} expected_public_source={int(ok)}')
if not ok: raise SystemExit('unexpected restore graph source; raw graph withheld')
dst.write_bytes(data)
PY
    done
}
for arm in stock candidate; do
    (
        cd "$root/$arm"
        E="$evidence/$arm"; mkdir "$E"
        expected="$(cat "$evidence/$arm-tree.txt")"
        stage "$arm-original-stamp"
        stamp_custody "$E/package-original.txt"
        if [ "$arm" = stock ]; then
            run_logged "$E/stamp-original.log" bash Frent.Unity/build-plugins.sh --check native
        else
            set +e
            run_logged "$E/stamp-original.log" bash Frent.Unity/build-plugins.sh --check native
            stale=$?
            set -e
            test "$stale" = 1
            test "$(cat "$E/stamp-original.log.exit")" = "1 0"
            grep -F 'Frent.Native sources changed (expected ' "$E/stamp-original.log"
            grep -F 'ok   Frent.Native.Generator.dll stamp matches sources (' "$E/stamp-original.log"
        fi
        stage "$arm-plugin-build"
        run_logged "$E/plugin-build.log" env CONFIG=Release bash Frent.Unity/build-plugins.sh native
        clean_summary "$E/plugin-build.log" 2
        stage "$arm-plugin-stamp"
        run_logged "$E/stamp-before.log" bash Frent.Unity/build-plugins.sh --check native
        stamp_custody "$E/package-before.txt"
        tree_custody "$expected"
        stage "$arm-native-build"
        run_logged "$E/native-build.log" dotnet build Frent.Native/Frent.Native.csproj -c Release -warnaserror
        stage "$arm-entities-build"
        run_logged "$E/entities-build.log" dotnet build Frent.Native.Entities/Frent.Native.Entities.csproj -c Release -warnaserror
        stage "$arm-entities-generator-build"
        run_logged "$E/entities-generator-build.log" dotnet build Frent.Native.Entities.Generator/Frent.Native.Entities.Generator.csproj -c Release -warnaserror
        for f in native entities entities-generator; do clean_summary "$E/$f-build.log" 1; done
        test_one Frent.Native.Tests Frent.Native.Tests Release native-release
        test_one Frent.Native.Tests Frent.Native.Tests Debug native-debug
        test_one Frent.Native.Generator.Tests Frent.Native.Generator.Tests Release generator-release
        test_one Frent.Native.Entities.Tests Frent.Native.Entities.Tests Release entities-release
        export DOTNET_ROLL_FORWARD=Major
        test_one Frent.Native.Docs/Samples Samples Release docs-samples
        test_one Frent.Native.Docs/EntitiesSamples EntitiesSamples Release docs-entities
        stage "$arm-graph-custody"
        graphs
        for checks in true false; do
            stage "$arm-unity-samples-$checks"
            run_logged "$E/unity-samples-$checks.log" dotnet run --project Frent.Native.Docs/UnitySamples/UnitySamples.csproj -c Release -p:UnityCollectionsChecks="$checks"
            clean_summary "$E/unity-samples-$checks.log" 0
        done
        for mode in compile smoke; do
            stage "$arm-compilecheck-$mode"
            run_logged "$E/compilecheck-$mode.log" bash Frent.Unity/CompileCheck/build.sh "$mode"
            clean_summary "$E/compilecheck-$mode.log" 0
        done
        stage "$arm-final-custody"
        run_logged "$E/stamp-after.log" bash Frent.Unity/build-plugins.sh --check native
        stamp_custody "$E/package-after.txt"
        cmp "$E/package-before.txt" "$E/package-after.txt"
        cmp "$E/package-before.txt.stamps" "$E/package-after.txt.stamps"
        tree_custody "$expected"
        git status --short --untracked-files=all > "$E/final-status.txt"
    )
done

stage paired-receipt-validation
python3 -I -B - "$root" "$evidence" <<'PY'
import collections, hashlib, json, pathlib, re, sys, xml.etree.ElementTree as ET
root, evidence = map(pathlib.Path, sys.argv[1:])
cases = {
 'native-release': ('Frent.Native.Tests','Frent.Native.Tests','Release',710,684,26),
 'native-debug': ('Frent.Native.Tests','Frent.Native.Tests','Debug',709,709,0),
 'generator-release': ('Frent.Native.Generator.Tests','Frent.Native.Generator.Tests','Release',108,108,0),
 'entities-release': ('Frent.Native.Entities.Tests','Frent.Native.Entities.Tests','Release',219,219,0),
 'docs-samples': ('Frent.Native.Docs/Samples','Samples','Release',43,43,0),
 'docs-entities': ('Frent.Native.Docs/EntitiesSamples','EntitiesSamples','Release',1,1,0),
}
ns = {'t':'http://microsoft.com/schemas/VisualStudio/TeamTest/2010'}
fixture_cls='Frent.Native.Tests.JobSafetyTests'
fixture_names={f'SchedulingMarksOnlyThePrivateJobSnapshot({v})' for v in ('False','True')}
safety='Job safety checks are compiled only into Debug builds (FRENT_SAFETY).'
stale='Stale-handle checks are compiled only into Debug builds (FRENT_SAFETY).'
def parse(arm, tag):
    project, name, config, total, passed, skipped = cases[tag]
    file=evidence/arm/(tag+'.trx')
    tree=ET.parse(file).getroot()
    assert tree.tag=='{'+ns['t']+'}TestRun'
    summary=tree.find('t:ResultSummary',ns); assert summary is not None and summary.get('outcome')=='Completed'
    assert summary.find('t:Output/t:ErrorInfo',ns) is None,(tag,'aggregate test error')
    assert all(info.get('outcome')=='Warning' for info in summary.findall('t:RunInfos/t:RunInfo',ns)),(tag,'unexpected run-level outcome')
    counters=summary.find('t:Counters',ns); assert counters is not None
    counters=counters.attrib
    assert all(int(counters[k])==v for k,v in (('total',total),('executed',passed),('passed',passed)))
    assert all(int(v)==0 for k,v in counters.items() if k not in ('total','executed','passed')),(tag,'nonzero unexpected counter')
    defs=tree.findall('t:TestDefinitions/t:UnitTest',ns)
    byid={x.attrib['id']:x for x in defs}
    rows=tree.findall('t:Results/t:UnitTestResult',ns)
    entries=tree.findall('t:TestEntries/t:TestEntry',ns)
    assert len(defs)==len(byid)==len(rows)==len(entries)==total
    join=lambda x: tuple(x.attrib[k] for k in ('testId','executionId','testListId'))
    assert len({join(x) for x in entries})==total and {join(x) for x in entries}=={join(x) for x in rows}
    assert len({x.attrib['testId'] for x in rows})==total and len({x.attrib['executionId'] for x in rows})==total
    assert {x.attrib['testId'] for x in rows}==set(byid)
    expected_dll=(root/arm/project/'bin'/config/'net10.0'/(name+'.dll')).resolve()
    assert expected_dll.is_file()
    stdout=summary.findtext('t:Output/t:StdOut','',ns).splitlines()
    for line in ('NUnit Adapter 4.5.0.0: Test execution started',
                 f'Running all tests in {expected_dll}',
                 f'   NUnit3TestExecutor discovered {total} of {total} NUnit test cases using Current Discovery mode, Non-Explicit run',
                 'NUnit Adapter 4.5.0.0: Test execution complete'):
        assert stdout.count(line)==1,(tag,'adapter/discovery census missing or duplicated')
    assert sum(x.startswith('Running all tests in ') for x in stdout)==1
    assert sum(x.startswith('   NUnit3TestExecutor discovered ') for x in stdout)==1
    result={}
    reasons=collections.Counter()
    for row in rows:
        tid=row.attrib['testId']; definition=byid[tid]
        assert definition.attrib['name']==row.attrib['testName']
        assert definition.attrib['storage']==str(expected_dll).lower()
        assert definition.find('t:Execution',ns).attrib['id']==row.attrib['executionId']
        m=definition.find('t:TestMethod',ns).attrib
        assert m['adapterTypeName']=='executor://nunit3testexecutor/' and pathlib.Path(m['codeBase']).resolve()==expected_dll
        key=(m['className'], row.attrib['testName'])
        assert key not in result,key
        outcome=row.attrib['outcome']; assert outcome in ('Passed','NotExecuted'),(tag,'unexpected row outcome')
        msg=row.findtext('t:Output/t:ErrorInfo/t:Message','',ns)
        if outcome=='NotExecuted':
            assert tag=='native-release' and msg in (safety,stale),(tag,'unexpected ignore reason')
            reasons[msg]+=1
        else: assert not msg,(tag,'passed row contains error text')
        result[key]=(tid,m['name'],outcome,msg)
    assert sum(v[2]=='Passed' for v in result.values())==passed and sum(v[2]=='NotExecuted' for v in result.values())==skipped
    seen={k[1] for k in result if k[0]==fixture_cls and k[1].startswith('SchedulingMarksOnlyThePrivateJobSnapshot(')}
    if tag.startswith('native-'):
        assert seen==fixture_names,seen
        for n in fixture_names:
            info=result[(fixture_cls,n)]
            assert info[2:]==(('Passed','') if tag=='native-debug' else ('NotExecuted',safety))
    else: assert not seen
    assert reasons==(collections.Counter({safety:21,stale:5}) if tag=='native-release' else collections.Counter()),reasons
    return result

for tag in cases:
    a,b=parse('stock',tag),parse('candidate',tag)
    assert a==b,(tag,'cross-arm identity/outcome mismatch')
    for dll in ('NUnit3.TestAdapter.dll','nunit.framework.dll','testhost.dll'):
        def carrier(arm):
            lines=(evidence/arm/(tag+'-carrier-before.txt')).read_text().splitlines()
            rows=[x.split(None,1)[0] for x in lines if x.endswith('/'+dll)]
            assert len(rows)==1,(tag,dll)
            return rows[0]
        assert carrier('stock')==carrier('candidate'),(tag,dll)
    print(tag, cases[tag][3:], 'exact matched identities and outcomes')

def smoke_groups(path):
    rows=[]; groups=[]
    for line in path.read_text().splitlines():
        assert not line.startswith('FAILED  '), 'modeled test failure row'
        if line.startswith(('passed  ','ignored ')): rows.append(line)
        m=re.fullmatch(r'passed (\d+), failed (\d+), ignored (\d+), UnsafeUtility blocks still allocated (\d+)',line)
        if m:
            count=tuple(map(int,m.groups()))
            assert len(set(rows))==len(rows)
            assert sum(x.startswith('passed  ') for x in rows)==count[0]
            assert sum(x.startswith('ignored ') for x in rows)==count[2]
            digest=hashlib.sha256(('\n'.join(sorted(rows))+'\n').encode()).hexdigest()
            groups.append((count,digest)); rows=[]
    assert not rows
    return groups
expected_sample=[((4,0,0,0),'9fb6027374c2e39e9193b598b6a95102f15f8a3df884299744572209c9427f84')]
expected_smoke=[
 ((57,0,27,0),'d785746221a01303502b2696f5bfd2f77504115cc8deb4b2e6972dd674e4a4ef'),
 ((42,0,42,0),'a8cc7640ea4cd7d0ea75ab9563fa79ce9beb338c90019cf8cf670cb3a5c07667'),
 ((5,0,0,0),'07744fb592b9b6af74ed003cb385f8faef5e09a6fbcd47cf428282d8f8cae13d')]
expected_compile=[
 'ok   CompileCheck.Runtime.csproj, collections checks true',
 'ok   CompileCheck.TestsAndSamples.csproj, collections checks true',
 'ok   CompileCheck.Runtime.csproj, collections checks false',
 'ok   CompileCheck.TestsAndSamples.csproj, collections checks false',
 'ok   CompileCheck.ViewsRuntime.csproj against Frent',
 'ok   CompileCheck.ViewsTests.csproj against Frent']
expected_smoke_markers=['ok   smoke run, collections checks true','ok   smoke run, collections checks false','ok   views smoke run']
for arm in ('stock','candidate'):
    for checks in ('true','false'):
        assert smoke_groups(evidence/arm/('unity-samples-'+checks+'.log'))==expected_sample, (arm,checks,'sample census')
    assert smoke_groups(evidence/arm/'compilecheck-smoke.log')==expected_smoke,(arm,'smoke census')
    for mode,expected in [('compile',expected_compile),('smoke',expected_smoke_markers)]:
        lines=(evidence/arm/('compilecheck-'+mode+'.log')).read_text().splitlines()
        assert [x for x in lines if x.startswith('ok   ')]==expected and not any(x.startswith('FAIL ') for x in lines),(arm,mode)
    print(arm,'modeled samples 4+4 and smoke 57+42+5 passed; expected 27+42 ignores; compile markers 6')

def normalize(obj, source):
    if isinstance(obj,str): return obj.replace(str(source),'<exact-arm-root>')
    if isinstance(obj,list): return [normalize(x,source) for x in obj]
    if isinstance(obj,dict): return {normalize(k,source):normalize(v,source) for k,v in obj.items()}
    return obj
sa=evidence/'stock'/'graphs'; sb=evidence/'candidate'/'graphs'
paths={p.relative_to(sa) for p in sa.rglob('project.assets.json')}
assert len(paths)==10 and paths=={p.relative_to(sb) for p in sb.rglob('project.assets.json')}
for p in paths:
    a=normalize(json.loads((sa/p).read_text()),root/'stock')
    b=normalize(json.loads((sb/p).read_text()),root/'candidate')
    assert a==b,p
print('PASS: exact pair; 10 selected restored graphs, all six full test suites plus exact modeled sample/smoke controls; ordinary .NET only')
PY
stage qualification-pass
