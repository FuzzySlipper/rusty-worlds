#!/usr/bin/env bash
# Plays Crossroads by typing, with nothing drawn. Without arguments it says how.
# It is built from this checkout, Worlds included, whenever something in it has changed.
set -euo pipefail
root=$(cd "$(dirname "$0")/.." && pwd)
program=$root/words/bin/Release/net10.0/Crossroads.Words.dll
if [[ ! -e $program ]] || [[ -n $(find "$root/src" "$root/crossroads" "$root/words" -name obj -prune -o -name bin -prune -o -newer "$program" -type f \( -name '*.cs' -o -name '*.csproj' -o -name '*.props' \) -print -quit) ]]; then
    MSBUILDDISABLENODEREUSE=1 WorldsSource=$root dotnet build "$root/words/Crossroads.Words.csproj" -c Release -m:2 -nr:false --nologo -v quiet </dev/null >&2
    touch "$program"
fi
exec dotnet "$program" "$@"
