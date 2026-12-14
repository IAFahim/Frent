#!/usr/bin/env bash
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
mode="${1:-stub}"
extra=()
case "$mode" in
  stub) extra=(-p:UseRealFrentNative=false) ;;
  real)
    core_copy="$(mktemp -d)"
    trap 'rm -rf "$core_copy"' EXIT
    (cd "$here/../../Frent.Native" && tar --exclude=./bin --exclude=./obj -cf - .) | tar -xf - -C "$core_copy"
    extra=(-p:UseRealFrentNative=true "-p:FrentNativeProject=$core_copy/Frent.Native.csproj")
    ;;
  *) echo "usage: build.sh [stub|real]" >&2; exit 1 ;;
esac
status=0
for project in "$here/Runtime/CompileCheck.Runtime.csproj" "$here/TestsAndSamples/CompileCheck.TestsAndSamples.csproj"; do
  if dotnet build "$project" -c Release "${extra[@]}" -nologo -v:q; then
    echo "ok   $(basename "$project") against $mode Frent.Native"
  else
    echo "FAIL $(basename "$project") against $mode Frent.Native"
    status=1
  fi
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
