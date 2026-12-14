#!/usr/bin/env bash
# Builds the standalone `vltx` binaries (one file, no .NET needed) into dist/bin, with their checksums:
#
#   dist/bin/vltx-<rid>.tar.gz   (.zip for Windows)
#   dist/bin/SHA256SUMS
#
#   scripts/publish-binaries.sh                 every platform (cross-compiled from this machine)
#   scripts/publish-binaries.sh osx-arm64 ...   only these
set -euo pipefail
. "$(dirname "$0")/_lib.sh"

rids="${*:-linux-x64 linux-arm64 linux-musl-x64 linux-musl-arm64 osx-x64 osx-arm64 win-x64 win-arm64}"
out="$root/dist/bin"
version="$(current_version)"

rm -rf "$out"
mkdir -p "$out"

for rid in $rids; do
    echo "*** vltx $version for $rid"
    stage="$out/$rid"

    dotnet publish src/DotnetVltx.Cli/DotnetVltx.Cli.csproj -c Release -f net10.0 -r "$rid" \
        -p:Standalone=true -o "$stage" --nologo -v quiet

    cp LICENSE README.md "$stage/"

    case "$rid" in
        win-*)
            command -v zip >/dev/null 2>&1 || die "zip not found"
            (cd "$stage" && zip -q -9 "$out/vltx-$rid.zip" vltx.exe LICENSE README.md)
            ;;
        *)
            chmod +x "$stage/vltx"
            tar -czf "$out/vltx-$rid.tar.gz" -C "$stage" vltx LICENSE README.md
            ;;
    esac

    rm -rf "$stage"
done

if command -v sha256sum >/dev/null 2>&1; then
    (cd "$out" && sha256sum vltx-* > SHA256SUMS)
else
    (cd "$out" && shasum -a 256 vltx-* > SHA256SUMS)
fi

echo
ls -lh "$out"
