#!/usr/bin/env bash
# Creates the detached git worktree of Frent master that Frent.HeadToHead compares against.
# Usage: ./setup-master.sh [target-dir]   (default: <repo>/../frent-master, the default of the FrentMasterDir property)
set -euo pipefail
COMMIT=f7ded64
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO="$(cd "$HERE/.." && pwd)"
DIR="${1:-${FRENT_MASTER_DIR:-$REPO/../frent-master}}"

if [ -d "$DIR/.git" ] || [ -f "$DIR/.git" ]; then
  have="$(git -C "$DIR" rev-parse --short=7 HEAD)"
  if [ "$have" = "$COMMIT" ]; then
    echo "Master worktree already at $COMMIT: $DIR"
    exit 0
  fi
  echo "error: $DIR exists but is at $have, expected $COMMIT" >&2
  exit 1
fi

if ! git -C "$REPO" cat-file -e "$COMMIT^{commit}" 2>/dev/null; then
  echo "commit $COMMIT not in the local repository, fetching master from origin..."
  git -C "$REPO" fetch --quiet origin master
  git -C "$REPO" cat-file -e "$COMMIT^{commit}" || { echo "error: commit $COMMIT not found after fetching master" >&2; exit 1; }
fi
git -C "$REPO" worktree add --detach "$DIR" "$COMMIT"
echo "Created master worktree at $DIR ($COMMIT)."
if [ "$DIR" != "$(cd "$REPO/.." && pwd)/frent-master" ]; then
  echo "Build with: dotnet run -c Release --project $HERE -p:FrentMasterDir=$DIR   (or export FRENT_MASTER_DIR=$DIR)"
fi
