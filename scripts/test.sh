#!/usr/bin/env bash
# Builds everything and runs the tests.
#
#   scripts/test.sh              on every target framework whose runtime is installed
#   scripts/test.sh -f net10.0   on one (any other argument goes to `dotnet test`)
set -euo pipefail
. "$(dirname "$0")/_lib.sh"

dotnet build "$solution" -c Release

if [ $# -gt 0 ]; then
    dotnet test "$solution" -c Release --no-build "$@"
    exit
fi

for framework in net8.0 net10.0; do
    if dotnet --list-runtimes | grep -q "^Microsoft.NETCore.App ${framework#net}"; then
        dotnet test "$solution" -c Release --no-build -f "$framework"
    else
        echo "skipped $framework: runtime not installed"
    fi
done
