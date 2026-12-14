#!/usr/bin/env bash
# Releases a version: tests, bumps <Version>, moves the "Unreleased" notes of CHANGELOG.md under it, commits
# ("bump version to X"), tags (vX) and pushes. The tag starts .github/workflows/release.yml, which builds
# the binaries, creates the GitHub release and publishes the NuGet packages.
#
#   scripts/release.sh patch|minor|major|<x.y.z> [--yes] [--no-push]
#
#   --yes       do not ask before pushing
#   --no-push   stop after the local commit and tag (push later: git push origin main vX)
set -euo pipefail
. "$(dirname "$0")/_lib.sh"

bump=""
yes=0
push=1
for arg in "$@"; do
    case "$arg" in
        --yes) yes=1 ;;
        --no-push) push=0 ;;
        -h|--help) sed -n '2,10p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
        *) [ -z "$bump" ] || die "one version only"; bump="$arg" ;;
    esac
done
[ -n "$bump" ] || die "usage: scripts/release.sh patch|minor|major|<x.y.z> [--yes] [--no-push]"

current="$(current_version)"
IFS=. read -r major minor patch <<EOF2
$current
EOF2

case "$bump" in
    major) version="$((major + 1)).0.0" ;;
    minor) version="$major.$((minor + 1)).0" ;;
    patch) version="$major.$minor.$((patch + 1))" ;;
    *)
        echo "$bump" | grep -Eq '^[0-9]+\.[0-9]+\.[0-9]+$' || die "not a version: $bump"
        version="$bump"
        ;;
esac
tag="v$version"

[ -z "$(git status --porcelain)" ] || die "the working tree has changes: commit them first"
[ "$(git rev-parse --abbrev-ref HEAD)" = "main" ] || die "release from main"
git rev-parse -q --verify "refs/tags/$tag" >/dev/null && die "$tag already exists"

echo "*** $current -> $version"
scripts/test.sh

# The first release tags the version that is already there.
if [ "$version" != "$current" ]; then
    sed -i.bak "s:<Version>$current</Version>:<Version>$version</Version>:" Directory.Build.props
    rm Directory.Build.props.bak
fi

today="$(date +%Y-%m-%d)"
if grep -q '^## Unreleased' CHANGELOG.md; then
    sed -i.bak "s/^## Unreleased.*/## Unreleased\\
\\
## $version ($today)/" CHANGELOG.md
    rm CHANGELOG.md.bak
fi

if [ -n "$(git status --porcelain)" ]; then
    git add Directory.Build.props CHANGELOG.md
    git commit -q -m "bump version to $version"
fi
git tag -a "$tag" -m "$tag"
echo "*** committed and tagged $tag"

if [ "$push" = 0 ]; then
    echo "not pushed: git push origin main $tag"
    exit 0
fi

if [ "$yes" = 0 ]; then
    printf "push main and %s to origin (this publishes the release)? [y/N] " "$tag"
    read -r answer
    case "$answer" in
        y|Y|yes) ;;
        *) echo "not pushed: git push origin main $tag"; exit 0 ;;
    esac
fi

git push origin main "$tag"
echo "*** pushed: https://github.com/Deividy/dotnet-vltx/actions"
