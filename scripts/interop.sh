#!/usr/bin/env bash
# The proof that this port and the original are one format: each CLI reads what the other writes.
# Needs node (npx) and dotnet. CI runs it on every push.
#
#   scripts/interop.sh
#   VLTX_NODE_VERSION=2.0.0 scripts/interop.sh    another version of @brpvieira/vltx (default: latest)
set -euo pipefail
. "$(dirname "$0")/_lib.sh"

command -v npx >/dev/null 2>&1 || die "npx not found: install Node.js"

dotnet build src/DotnetVltx.Cli/DotnetVltx.Cli.csproj -c Release -f net10.0 -v quiet
dll="$root/src/DotnetVltx.Cli/bin/Release/net10.0/vltx.dll"

work="$(mktemp -d "${TMPDIR:-/tmp}/vltx-interop.XXXXXX")"
trap 'rm -rf "$work"' EXIT
cd "$work"

net() { dotnet "$dll" "$@"; }
node_vltx() { npx --yes "@brpvieira/vltx@${VLTX_NODE_VERSION:-latest}" "$@"; }

small="smtp-secret ção"
large="$(printf 'x%.0s' $(seq 1 600)) çã€"

expect() { # expect <what> <actual> <expected>
    [ "$2" = "$3" ] || die "$1: got '$2', expected '$3'"
    echo "ok  $1"
}

for passphrase in "" "interop passphrase"; do
    label="${passphrase:+ (passphrase)}"
    export VLTX_PASSPHRASE="$passphrase"
    [ -n "$passphrase" ] || unset VLTX_PASSPHRASE

    # 1. Node creates the vault and the key; .NET reads, then adds; Node reads what .NET added.
    export VLTX_FILE="$work/node${passphrase:+-pp}.vltx" VLTX_KEY_FILE="$work/node${passphrase:+-pp}.rsa"
    node_vltx init >/dev/null
    node_vltx add small "$small" >/dev/null
    node_vltx add large "$large" >/dev/null
    expect "node -> .net, secret$label" "$(net get small)" "$small"
    expect "node -> .net, large$label" "$(net get large)" "$large"
    net add dotnet.small "$small" >/dev/null
    net add dotnet.large "$large" >/dev/null
    expect ".net -> node, secret$label" "$(node_vltx get dotnet.small)" "$small"
    expect ".net -> node, large$label" "$(node_vltx get dotnet.large)" "$large"

    # 2. .NET creates the vault and the key; Node reads, then adds; .NET reads what Node added.
    export VLTX_FILE="$work/net${passphrase:+-pp}.vltx" VLTX_KEY_FILE="$work/net${passphrase:+-pp}.rsa"
    net init >/dev/null
    net add small "$small" >/dev/null
    net add large "$large" >/dev/null
    expect ".net vault and key -> node, secret$label" "$(node_vltx get small)" "$small"
    expect ".net vault and key -> node, large$label" "$(node_vltx get large)" "$large"
    node_vltx add node.small "$small" >/dev/null
    expect "node on a .net vault -> .net$label" "$(net get node.small)" "$small"

    # 3. The file itself: Node rewrites the vault .NET wrote, and only the secret it replaced changes
    #    (same key order, same layout, same bytes).
    net add zz.last "value" >/dev/null
    net add _first "value" >/dev/null
    cp "$VLTX_FILE" before.vltx
    node_vltx replace Middle "value" >/dev/null
    expect "node rewrites a .net vault: same bytes$label" \
        "$(grep -v '"Middle": ' "$VLTX_FILE" | sed 's/,$//')" "$(sed 's/,$//' before.vltx)"
    net delete Middle >/dev/null
    expect ".net rewrites it back: same bytes$label" "$(cat "$VLTX_FILE")" "$(cat before.vltx)"
done

echo
echo "vltx (.NET) and @brpvieira/vltx (Node) read each other."
