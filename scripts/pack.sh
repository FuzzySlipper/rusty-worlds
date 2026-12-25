#!/usr/bin/env bash
# Packs RustyWorlds and RustyWorlds.Land under one version of their own, never a released number, and prints the settings
# that make a build use them instead of its pinned release:
#
#   scripts/pack.sh                 0.1.0-local.<time>, in local/packages/<version>/
#   scripts/pack.sh <kind> <dir>    0.1.0-<kind>.<time>, in <dir>; kind is local or check
#
# The three settings with WorldsLand in their names are enough for a game that should only get this land.
#
# WORLDS_SOURCE packs another copy of this repository (scripts/check.sh packs a changed one).
set -euo pipefail

kind=${1:-local}
root=$(cd "${WORLDS_SOURCE:-$(dirname "$0")/..}" && pwd)
version=0.1.0-$kind.$(date -u +%Y%m%dT%H%M%S)Z
out=${2:-$root/local/packages/$version}

mkdir -p "$out"
out=$(cd "$out" && pwd)
for project in src/package/RustyWorlds.Package.csproj src/RustyWorlds.Land/RustyWorlds.Land.csproj; do
    dotnet pack "$root/$project" --nologo -v quiet -p:Version="$version" -o "$out" >&2
done
hash() { sha256sum "$out/$1.$version.nupkg" | cut -d' ' -f1; }
echo "-p:WorldsVersion=$version -p:WorldsSha256=$(hash RustyWorlds) -p:WorldsFeed=$out -p:WorldsLandVersion=$version -p:WorldsLandSha256=$(hash RustyWorlds.Land) -p:WorldsLandFeed=$out"
