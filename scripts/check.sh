#!/usr/bin/env bash
# The default check, the same here and on GitHub: Worlds' own tests, then a project that makes land, and Crossroads built,
# staged and tested, both from freshly packed packages rather than from the source. It needs no game data, GPU or window.
#   check.sh [worlds|crossroads]
# With a word it runs one of its two halves, which need nothing of each other: what is tried from the source, and what is
# tried from the packages. GitHub runs them on two machines at once.
set -euo pipefail
cd "$(dirname "$0")/.."
half=${1:-both}
[[ $half =~ ^(both|worlds|crossroads)$ ]] || { echo "There is no half named $half, only worlds and crossroads." >&2; exit 1; }
# A check never uses local source.
unset WorldsSource

work=$(mktemp -d)
clean() {
    # The packages under test have a version of their own; nothing uses it again.
    if [[ -s $work/version ]]; then rm -rf -- "${NUGET_PACKAGES:-$HOME/.nuget/packages}"/rustyworlds{,.land}/"$(tr '[:upper:]' '[:lower:]' <"$work/version")"; fi
    rm -rf -- "$work"
}
trap clean EXIT

# Parts that share no build folder run beside each other: `beside <name> <command>` starts one, `together` waits for all
# of them and shows what each said.
names=() pids=()
beside() {
    names+=("$1")
    "${@:2}" >"$work/log-${#pids[@]}" 2>&1 &
    pids+=($!)
}
together() {
    local failed=0 i
    for i in "${!pids[@]}"; do
        local result=passed
        wait "${pids[i]}" || { result=FAILED; failed=1; }
        printf '\n== %s: %s\n' "${names[i]}" "$result"
        cat "$work/log-$i"
    done
    names=() pids=()
    return $failed
}

page_controls() {
    [[ -x node_modules/.bin/tsc ]] || npm ci --no-audit --no-fund
    npm test
}

# The RustyWorlds package under test says something no release says, so finding that text in the staged game proves
# where the game got its C# and its TypeScript.
proof="Packed by check $(date -u +%H%M%S)-$RANDOM"
pack_changed_source() {
    mkdir "$work/source"
    git ls-files -z --cached --others --exclude-standard -- Directory.Build.props global.json src |
        while IFS= read -r -d '' file; do if [[ -e $file ]]; then cp --parents "$file" "$work/source"; fi; done
    sed -i -E "s/(Greeting => \").*(\";)/\1$proof value\2/" "$work/source/src/RustyWorlds/Sample.cs"
    sed -i -E "s/(NOTICE_TITLE = ').*(';)/\1$proof page\2/" "$work/source/src/ui/worlds-notice.ts"
    WORLDS_SOURCE=$work/source scripts/pack.sh check "$work/feed" >"$work/settings"
    sed -E 's/.*WorldsVersion=([^ ]+).*/\1/' "$work/settings" | tee "$work/version"
}

if [[ $half != crossroads ]]; then
    # Both suites build the land package. So it is built once before them, and the land tests then build nothing.
    dotnet build tests/RustyWorlds.Land.Tests --nologo
    # Right after a release there are none.
    if [[ -d next-release ]]; then beside "Notes for the next release" scripts/release-notes.sh; fi
    beside "Worlds from source" dotnet test tests/RustyWorlds.Tests --nologo
    beside "Land from source" dotnet test tests/RustyWorlds.Land.Tests --nologo --no-build
    beside "Shared page controls" page_controls
fi
if [[ $half != worlds ]]; then
    beside "A package of this source, its sample value and page text changed" pack_changed_source
    # Downloads the pinned release if this machine lacks it, checks its hash and Engine version, and refuses a committed
    # local path. It also leaves the previous release in NuGet's cache, where a build that wrongly used it would find it.
    beside "Crossroads' pinned release" env CI=true dotnet restore crossroads/Crossroads.csproj
fi
together
if [[ $half == worlds ]]; then exit; fi

printf '\n== What each wrong setting says\n'
tests/delivery.sh

printf '\n== A project that uses the packed land and nothing else\n'
read -ra settings <"$work/settings"
tests/land-alone.sh "${settings[@]}"

printf '\n== Crossroads from the package just packed\n'
settings+=("-p:RustyEnginePackageVersion=$(sed -nE 's|.*<RustyEnginePackageVersion>(.*)</RustyEnginePackageVersion>.*|\1|p' Directory.Build.props)")
dotnet test tests/Crossroads.Tests --nologo "${settings[@]}"
dotnet build crossroads/Crossroads.csproj --nologo -t:StageRustyEngineCoreClrProduct "${settings[@]}"

staged=crossroads/obj/Rusty.Engine/Product
LC_ALL=C grep -qaP "$(sed 's/./&\\x00/g' <<<"$proof value")" "$staged/coreclr/RustyWorlds.dll" ||
    { echo "The staged RustyWorlds.dll is not from the package just packed." >&2; exit 1; }
grep -q "$proof page" "$staged/ui/worlds/worlds-notice.js" ||
    { echo "The staged page is not compiled from the package just packed." >&2; exit 1; }
echo "The staged Crossroads has the C# value and the page text of $(cat "$work/version")."
