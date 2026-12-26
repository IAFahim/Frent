#!/usr/bin/env bash
# Builds the precompiled DLLs the two Unity packages need and copies them into their Runtime/Plugins folders:
#   native  Frent.Native (netstandard2.1, FrentBurst)  -> com.frent.native/Runtime/Plugins/Frent.Native.dll
#           Frent.Native.Generator (source generator)  -> com.frent.native/Runtime/Analyzers/Frent.Native.Generator.dll
#   views   Frent (netstandard2.1) and its dependencies -> com.frent.views/Runtime/Plugins/*.dll
#   all     both (default); the two builds run at the same time
#   clean   deletes the DLLs this script copies (keeps README.md and any .meta files)
#   --check native   builds nothing; fails when a committed DLL of com.frent.native is not the one its stamp names, or
#                    when the sources changed after it was built
# CONFIG=Debug builds Frent.Native with FRENT_NATIVE_CHECKS (bounds and liveness checks inside jobs); default Release.
#
# The build runs on a temporary copy of the core projects, so no bin/ or obj/ folder is written into Frent.Native/ or
# Frent/. Needs a .NET 8+ SDK; the first run restores Frent's NuGet packages.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
repo="$(cd "$here/.." && pwd)"
check_only=0
if [ "${1:-}" = "--check" ]; then
  check_only=1
  shift
fi
what="${1:-all}"
config="${CONFIG:-Release}"
native_plugins="$here/com.frent.native/Runtime/Plugins"
analyzers="$here/com.frent.native/Runtime/Analyzers"
native_stamp="$native_plugins/Frent.Native.stamp"
generator_stamp="$analyzers/Frent.Native.Generator.stamp"
views_plugins="$here/com.frent.views/Runtime/Plugins"
# Keep in step with com.frent.views/Runtime/Plugins/README.md; the views build fails when the publish output differs.
views_dlls=(Frent.dll CommunityToolkit.HighPerformance.dll Microsoft.Bcl.AsyncInterfaces.dll Microsoft.Bcl.HashCode.dll
  System.Collections.Immutable.dll System.IO.Pipelines.dll System.Runtime.CompilerServices.Unsafe.dll
  System.Text.Encodings.Web.dll System.Text.Json.dll)

# compute_sources_hash PROJECT: one hash over a project's sources, the same on every machine
compute_sources_hash() {
  (
    export LC_ALL=C
    cd "$repo"
    find "$1" -type f \( -name '*.cs' -o -name '*.csproj' \) ! -path '*/bin/*' ! -path '*/obj/*' | sort | while IFS= read -r f; do
      printf '%s\n' "$f"
      tr -d '\r' < "$f"
      printf '\0'
    done
  ) | git hash-object --stdin
}

# write_stamp PROJECT DLL STAMP CONFIG TFM
write_stamp() {
  local src_hash dll_hash
  src_hash="$(compute_sources_hash "$1")"
  dll_hash="$(sha256sum "$2" | awk '{print $1}')"
  cat > "$3" <<EOF
sources_hash=$src_hash
dll_sha256=$dll_hash
config=$4
tfm=$5
EOF
}

# check_stamp PROJECT DLL STAMP
check_stamp() {
  local name cur_src cur_dll exp_src exp_dll
  name="$(basename "$2")"
  if [ ! -f "$2" ] || [ ! -f "$2.meta" ] || [ ! -f "$3" ]; then
    echo "missing $name, its .meta or $(basename "$3") in $(dirname "${2#"$here"/}")" >&2
    return 1
  fi
  cur_src="$(compute_sources_hash "$1")"
  cur_dll="$(sha256sum "$2" | awk '{print $1}')"
  exp_src="$(grep '^sources_hash=' "$3" | cut -d= -f2 | tr -d '\r')"
  exp_dll="$(grep '^dll_sha256=' "$3" | cut -d= -f2 | tr -d '\r')"
  if [ "$cur_src" != "$exp_src" ]; then
    echo "$1 sources changed (expected $exp_src, got $cur_src); rerun Frent.Unity/build-plugins.sh native" >&2
    return 1
  fi
  if [ "$cur_dll" != "$exp_dll" ]; then
    echo "$name hash mismatch (expected $exp_dll, got $cur_dll); rerun Frent.Unity/build-plugins.sh native" >&2
    return 1
  fi
  echo "ok   $name stamp matches sources ($cur_src)"
}

check_native() {
  local status=0
  check_stamp Frent.Native "$native_plugins/Frent.Native.dll" "$native_stamp" || status=1
  check_stamp Frent.Native.Generator "$analyzers/Frent.Native.Generator.dll" "$generator_stamp" || status=1
  return $status
}

case "$what" in
  native|views|all) ;;
  clean)
    rm -f "$native_plugins/Frent.Native.dll" "$native_stamp" "$analyzers/Frent.Native.Generator.dll" "$generator_stamp"
    for dll in "${views_dlls[@]}"; do rm -f "$views_plugins/$dll"; done
    echo "removed the copied DLLs from both packages"
    exit 0
    ;;
  *) echo "usage: build-plugins.sh [--check] [native|views|all|clean]   (CONFIG=Debug for a checked Frent.Native)" >&2; exit 1 ;;
esac
case "$config" in Release|Debug) ;; *) echo "CONFIG must be Release or Debug" >&2; exit 1 ;; esac

if [ "$check_only" -eq 1 ]; then
  case "$what" in
    native|all) check_native ;;
    views) echo "--check is supported for native only" >&2; exit 1 ;;
  esac
  exit 0
fi

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
copy_project() {
  mkdir -p "$work/$1"
  (cd "$repo/$1" && tar --exclude=./bin --exclude=./obj -cf - .) | tar -xf - -C "$work/$1"
}
for file in README.md LICENSE.md .editorconfig; do
  if [ -f "$repo/$file" ]; then cp "$repo/$file" "$work/"; fi
done

build_native() {
  copy_project Frent.Native
  # FrentBurst: component types and the calls into Unity's job system are kept where Burst code can read them. It compiles
  # against a stand-in for Unity.Burst.dll, which stays in the temporary folder: in Unity the Burst package takes its place.
  dotnet build "$work/Frent.Native/Frent.Native.csproj" -c "$config" -f netstandard2.1 -p:FrentBurst=true -o "$work/out-native" -nologo -v:q
  cp "$work/out-native/Frent.Native.dll" "$native_plugins/"
  write_stamp Frent.Native "$native_plugins/Frent.Native.dll" "$native_stamp" "$config" netstandard2.1
  echo "copied Frent.Native.dll ($config, netstandard2.1) and Frent.Native.stamp to com.frent.native/Runtime/Plugins"

  copy_project Frent.Native.Generator
  dotnet build "$work/Frent.Native.Generator/Frent.Native.Generator.csproj" -c Release -o "$work/out-generator" -nologo -v:q
  mkdir -p "$analyzers"
  cp "$work/out-generator/Frent.Native.Generator.dll" "$analyzers/"
  write_analyzer_meta "$analyzers/Frent.Native.Generator.dll.meta"
  write_stamp Frent.Native.Generator "$analyzers/Frent.Native.Generator.dll" "$generator_stamp" Release netstandard2.0
  echo "copied Frent.Native.Generator.dll and Frent.Native.Generator.stamp to com.frent.native/Runtime/Analyzers"
}

# Unity runs a DLL as a source generator when no platform loads it and it has the label RoslynAnalyzer.
write_analyzer_meta() {
  [ -f "$1" ] || cat > "$1" <<'META'
fileFormatVersion: 2
guid: f11cc5a53e7b48f584154a5927dea658
labels:
- RoslynAnalyzer
PluginImporter:
  externalObjects: {}
  serializedVersion: 2
  iconMap: {}
  executionOrder: {}
  defineConstraints: []
  isPreloaded: 0
  isOverridable: 0
  isExplicitlyReferenced: 1
  validateReferences: 1
  platformData:
  - first:
      Any: 
    second:
      enabled: 0
      settings: {}
  - first:
      Editor: Editor
    second:
      enabled: 0
      settings:
        DefaultValueInitialized: true
  userData: 
  assetBundleName: 
  assetBundleVariant: 
META
}

build_views() {
  copy_project Frent
  copy_project Frent.Variadic.Generator
  dotnet publish "$work/Frent/Frent.csproj" -c "$config" -f netstandard2.1 -o "$work/out-views" \
    -p:GeneratePackageOnBuild=false -nologo -v:q
  local dll extra
  for dll in "${views_dlls[@]}"; do
    if [ ! -f "$work/out-views/$dll" ]; then
      echo "expected $dll in the publish output; Frent's dependencies changed, update views_dlls and Plugins/README.md" >&2
      return 1
    fi
  done
  extra="$(cd "$work/out-views" && ls *.dll | grep -vxF -f <(printf '%s\n' "${views_dlls[@]}") || true)"
  if [ -n "$extra" ]; then
    echo "the publish output has DLLs this script does not copy: $extra; update views_dlls and Plugins/README.md" >&2
    return 1
  fi
  for dll in "${views_dlls[@]}"; do cp "$work/out-views/$dll" "$views_plugins/"; done
  echo "copied ${#views_dlls[@]} DLLs (Frent $config, netstandard2.1, and its dependencies) to com.frent.views/Runtime/Plugins"
}

case "$what" in
  native) build_native ;;
  views) build_views ;;
  all)
    # Independent projects in separate temporary folders: build them side by side, then report each result.
    build_native > "$work/native.log" 2>&1 & native_pid=$!
    build_views > "$work/views.log" 2>&1 & views_pid=$!
    status=0
    if wait "$native_pid"; then cat "$work/native.log"; else cat "$work/native.log" >&2; echo "native build failed" >&2; status=1; fi
    if wait "$views_pid"; then cat "$work/views.log"; else cat "$work/views.log" >&2; echo "views build failed" >&2; status=1; fi
    exit $status
    ;;
esac
