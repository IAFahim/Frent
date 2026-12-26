#!/usr/bin/env bash
set -euo pipefail
export DOTNET_ROLL_FORWARD="${DOTNET_ROLL_FORWARD:-Major}" # the net8.0 smoke programs run on whatever newer .NET is installed
here="$(cd "$(dirname "$0")" && pwd)"
mode="${1:-compile}"
extra=()
copy_core() {
  core_copy="$(mktemp -d)"
  trap 'rm -rf "$core_copy"' EXIT
  (cd "$here/../../Frent.Native" && tar --exclude=./bin --exclude=./obj -cf - .) | tar -xf - -C "$core_copy"
}
case "$mode" in
  compile)
    copy_core
    extra=("-p:FrentNativeProject=$core_copy/Frent.Native.csproj")
    ;;
  smoke)
    # Runs the EditMode tests on .NET against a copy of the real core with working Unity fakes (Smoke/), with and
    # without ENABLE_UNITY_COLLECTIONS_CHECKS. A model of Unity, not Unity: see Smoke/Smoke.csproj.
    copy_core
    status=0
    for checks in true false; do
      if dotnet run --project "$here/Smoke/Smoke.csproj" -c Release -p:UnityCollectionsChecks=$checks \
          "-p:FrentNativeProject=$core_copy/Frent.Native.csproj" -nologo -v:q; then
        echo "ok   smoke run, collections checks $checks"
      else
        echo "FAIL smoke run, collections checks $checks"
        status=1
      fi
    done
    # The com.frent.views EditMode tests, on the same fakes and runner (ViewsSmoke/); views have no safety integration.
    if dotnet run --project "$here/ViewsSmoke/ViewsSmoke.csproj" -c Release -nologo -v:q; then
      echo "ok   views smoke run"
    else
      echo "FAIL views smoke run"
      status=1
    fi
    exit $status
    ;;
  *) echo "usage: build.sh [compile|smoke]" >&2; exit 1 ;;
esac
status=0
# com.frent.native compiles twice: as the Editor sees it (ENABLE_UNITY_COLLECTIONS_CHECKS) and as a player build does.
for checks in true false; do
  for project in "$here/Runtime/CompileCheck.Runtime.csproj" "$here/TestsAndSamples/CompileCheck.TestsAndSamples.csproj"; do
    if dotnet build "$project" -c Release "${extra[@]}" -p:UnityCollectionsChecks=$checks -nologo -v:q; then
      echo "ok   $(basename "$project"), collections checks $checks"
    else
      echo "FAIL $(basename "$project"), collections checks $checks"
      status=1
    fi
  done
done
# com.frent.views compiles against the Frent project itself (netstandard2.1) in both modes; it does not use Frent.Native.
for project in "$here/ViewsRuntime/CompileCheck.ViewsRuntime.csproj" "$here/ViewsTests/CompileCheck.ViewsTests.csproj"; do
  if dotnet build "$project" -c Release -nologo -v:q; then
    echo "ok   $(basename "$project") against Frent"
  else
    echo "FAIL $(basename "$project") against Frent"
    status=1
  fi
done
exit $status
