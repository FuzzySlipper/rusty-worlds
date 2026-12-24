#!/usr/bin/env bash
# Packs RustyWorlds under a version of its own, never a released number, and prints the settings that make a game
# build use it instead of its pinned release:
#
#   scripts/pack.sh                 0.1.0-local.<time>, in local/packages/<version>/
#   scripts/pack.sh <kind> <dir>    0.1.0-<kind>.<time>, in <dir>; kind is local or check
#
# WORLDS_SOURCE packs another copy of this repository (scripts/check.sh packs a changed one).
set -euo pipefail

kind=${1:-local}
root=$(cd "${WORLDS_SOURCE:-$(dirname "$0")/..}" && pwd)
version=0.1.0-$kind.$(date -u +%Y%m%dT%H%M%S)Z
out=${2:-$root/local/packages/$version}

mkdir -p "$out"
out=$(cd "$out" && pwd)
dotnet pack "$root/src/package/RustyWorlds.Package.csproj" --nologo -v quiet -p:Version="$version" -o "$out" >&2
package=$out/RustyWorlds.$version.nupkg
echo "-p:WorldsVersion=$version -p:WorldsSha256=$(sha256sum "$package" | cut -d' ' -f1) -p:WorldsFeed=$out"
