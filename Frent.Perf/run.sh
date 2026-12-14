#!/usr/bin/env bash
# Run the Frent.Perf harness.
#   Frent.Perf/run.sh <label> [repo-root] [--quick]
# repo-root defaults to the repository containing this script. Examples:
#   /home/claude/frent/Frent.Perf/run.sh branch                              # measure the working tree
#   /home/claude/frent/Frent.Perf/run.sh baseline /home/claude/frent-baseline  # measure master worktree
# Results: <repo-root>/Frent.Perf/results-<label>.md (also printed to stdout; progress on stderr).
set -euo pipefail
label="${1:?usage: run.sh <label> [repo-root] [--quick]}"
root="${2:-$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)}"
extra="${3:-}"
proj="$root/Frent.Perf"
if [[ ! -f "$proj/Frent.Perf.csproj" ]]; then
  echo "No Frent.Perf project in $root (copy the Frent.Perf folder there first)" >&2
  exit 1
fi
dotnet build -c Release "$proj" -nologo -v q
dotnet run -c Release --no-build --project "$proj" -- "$label" $extra
