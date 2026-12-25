#!/usr/bin/env bash
# A project that has nothing but the packed land: no Engine and nothing else of Worlds. It takes the settings that
# scripts/pack.sh prints.
set -euo pipefail
cd "$(dirname "$0")/land-alone"

work=$(mktemp -d)
trap 'rm -rf -- "$work"' EXIT
version=$(sed -nE 's/.*-p:WorldsVersion=([^ ]+).*/\1/p' <<<"$*")

wrong=1111111111111111111111111111111111111111111111111111111111111111
if dotnet msbuild LandAlone.csproj -nologo -t:Restore "$@" -p:WorldsLandSha256=$wrong >"$work/wrong-hash" 2>&1 ||
    ! grep -qF "but WorldsLandSha256 pins $wrong" "$work/wrong-hash"; then
    echo "A wrong hash was not refused:" >&2
    tail -n 5 "$work/wrong-hash" >&2
    exit 1
fi
echo "ok wrong-hash"

dotnet build LandAlone.csproj --nologo -v quiet -o "$work/out" "$@"
"$work/out/LandAlone" | tee "$work/said"
grep -qF "RustyWorlds.Land $version" "$work/said" || { echo "That is not the package just packed, $version." >&2; exit 1; }

# The land from one release beside another version of Worlds, which isn't there and isn't asked for.
mapfile -t land < <(grep -oE -- '-p:WorldsLand[^ ]+' <<<"$*")
dotnet build LandAlone.csproj --nologo -v quiet -o "$work/apart" "${land[@]}" -p:WorldsVersion=0.0.1-none
"$work/apart/LandAlone" | grep -qF "RustyWorlds.Land $version" || { echo "WorldsLandVersion alone doesn't decide which land is used." >&2; exit 1; }
echo "ok a-version-of-its-own"

others=$(find "$work/out" -name '*.dll' ! -name LandAlone.dll ! -name RustyWorlds.Land.dll)
[[ -z $others ]] || { echo "The land brought more than itself:" $others >&2; exit 1; }
echo "It needs nothing else."
