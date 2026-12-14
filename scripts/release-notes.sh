#!/usr/bin/env bash
# Prints the notes of a version from CHANGELOG.md (for the GitHub release).
#
#   scripts/release-notes.sh [x.y.z]    default: the current version
set -euo pipefail
. "$(dirname "$0")/_lib.sh"

version="${1:-$(current_version)}"

awk -v version="$version" '
    /^## / { printing = ($2 == version); next }
    printing { print }
' CHANGELOG.md | sed -e '/./,$!d'
