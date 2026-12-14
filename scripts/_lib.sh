# Sourced by the other scripts. Portable: bash 3.2 (macOS) and bash 4/5 (Linux).

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$root"

# dotnet from PATH, or from the default folder of dotnet-install.sh.
if ! command -v dotnet >/dev/null 2>&1 && [ -d "$HOME/.dotnet" ]; then
    PATH="$HOME/.dotnet:$PATH"
fi
command -v dotnet >/dev/null 2>&1 || { echo "dotnet not found: https://dot.net/download" >&2; exit 1; }

export DOTNET_NOLOGO=1
export DOTNET_CLI_TELEMETRY_OPTOUT=1

solution="DotnetVltx.slnx"

die() { echo "error: $*" >&2; exit 1; }

# The version of everything: <Version> in Directory.Build.props.
current_version() {
    sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props | head -1
}
