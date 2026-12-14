#!/usr/bin/env sh
# Installs the standalone `vltx` binary (no .NET needed) from the latest GitHub release.
#
#   curl -fsSL https://raw.githubusercontent.com/Deividy/dotnet-vltx/main/install.sh | sh
#
#   VLTX_VERSION=1.0.0       a version instead of the latest
#   VLTX_INSTALL_DIR=~/bin   where to (default: ~/.local/bin)
set -eu

repo="Deividy/dotnet-vltx"
dir="${VLTX_INSTALL_DIR:-$HOME/.local/bin}"

case "$(uname -s)" in
    Linux) os="linux" ;;
    Darwin) os="osx" ;;
    *) echo "vltx: no binary for $(uname -s): use 'dotnet tool install -g dotnet-vltx'" >&2; exit 1 ;;
esac

case "$(uname -m)" in
    x86_64|amd64) arch="x64" ;;
    arm64|aarch64) arch="arm64" ;;
    *) echo "vltx: no binary for $(uname -m): use 'dotnet tool install -g dotnet-vltx'" >&2; exit 1 ;;
esac

# Alpine and friends.
if [ "$os" = "linux" ] && ldd --version 2>&1 | grep -qi musl; then
    os="linux-musl"
fi

asset="vltx-$os-$arch.tar.gz"
if [ -n "${VLTX_VERSION:-}" ]; then
    url="https://github.com/$repo/releases/download/v${VLTX_VERSION#v}"
else
    url="https://github.com/$repo/releases/latest/download"
fi

tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT

echo "downloading $url/$asset"
curl -fsSL "$url/$asset" -o "$tmp/$asset"
curl -fsSL "$url/SHA256SUMS" -o "$tmp/SHA256SUMS"

expected="$(grep " $asset\$" "$tmp/SHA256SUMS" | cut -d ' ' -f 1)"
if command -v sha256sum >/dev/null 2>&1; then
    actual="$(sha256sum "$tmp/$asset" | cut -d ' ' -f 1)"
else
    actual="$(shasum -a 256 "$tmp/$asset" | cut -d ' ' -f 1)"
fi
if [ -z "$expected" ] || [ "$expected" != "$actual" ]; then
    echo "vltx: checksum of $asset does not match" >&2
    exit 1
fi

tar -xzf "$tmp/$asset" -C "$tmp" vltx
mkdir -p "$dir"
mv "$tmp/vltx" "$dir/vltx"
chmod +x "$dir/vltx"

echo "installed $("$dir/vltx" --version) in $dir/vltx"
case ":$PATH:" in
    *":$dir:"*) ;;
    *) echo "add $dir to your PATH" ;;
esac
