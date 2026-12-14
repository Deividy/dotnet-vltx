#!/usr/bin/env bash
# Packs the NuGet packages into dist/nuget: DotnetVltx (the library) and dotnet-vltx (the `vltx` tool).
#
#   scripts/pack.sh
set -euo pipefail
. "$(dirname "$0")/_lib.sh"

out="dist/nuget"
rm -rf "$out"

dotnet pack src/DotnetVltx/DotnetVltx.csproj -c Release -o "$out"
dotnet pack src/DotnetVltx.Cli/DotnetVltx.Cli.csproj -c Release -o "$out"

echo
ls -1 "$out"
