#!/usr/bin/env bash
# The default check, the same here and on GitHub: Worlds' own tests, then a project that makes land, and Crossroads built,
# staged and tested, both from freshly packed packages rather than from the source. It needs no game data, GPU or window.
#   check.sh [worlds|crossroads|scenes|towns|playing]
# With a word it runs one of its five parts, which need nothing of each other. GitHub runs them on five machines at once.
#   worlds      what is tried from the source
#   crossroads  what is tried from the packages, but for the folders below:
#   scenes      Crossroads' tests in the folder Scenes, many of which go through every scene
#   towns       Crossroads' tests in the folders Towns, Trade, Village, Street, Houses, Parish and Island
#   playing     Crossroads' tests in the folder Playing, most of which go through every scene
set -euo pipefail
cd "$(dirname "$0")/.."
parts="worlds crossroads scenes towns playing"
only=${1:-all}
[[ " all $parts " == *" $only "* ]] || { echo "There is no part named $only, only $parts." >&2; exit 1; }
runs() { [[ $only == all || $only == "$1" ]]; }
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

if runs worlds; then
    # Both suites build the land package. So it is built once before them, and the land tests then build nothing.
    dotnet build tests/RustyWorlds.Land.Tests --nologo
    # Right after a release there are none.
    if [[ -d next-release ]]; then beside "Notes for the next release" scripts/release-notes.sh; fi
    beside "Worlds from source" dotnet test tests/RustyWorlds.Tests --nologo
    beside "Land from source" dotnet test tests/RustyWorlds.Land.Tests --nologo --no-build
    beside "Shared page controls" page_controls
fi
if runs crossroads || runs scenes || runs towns || runs playing; then
    beside "A package of this source, its sample value and page text changed" pack_changed_source
fi
if runs crossroads; then
    # Downloads the pinned release if this machine lacks it, checks its hash and Engine version, and refuses a committed
    # local path. It also leaves the previous release in NuGet's cache, where a build that wrongly used it would find it.
    beside "Crossroads' pinned release" env CI=true dotnet restore crossroads/Crossroads.csproj
fi
together
if [[ $only == worlds ]]; then exit; fi

read -ra settings <"$work/settings"
if runs crossroads; then
    printf '\n== What each wrong setting says\n'
    tests/delivery.sh

    printf '\n== A project that uses the packed land and nothing else\n'
    tests/land-alone.sh "${settings[@]}"
fi

printf '\n== Crossroads from the package just packed\n'
settings+=("-p:RustyEnginePackageVersion=$(sed -nE 's|.*<RustyEnginePackageVersion>(.*)</RustyEnginePackageVersion>.*|\1|p' Directory.Build.props)")
dotnet build tests/Crossroads.Tests --nologo -v quiet "${settings[@]}"
crossroads_tests() { dotnet test tests/Crossroads.Tests --nologo --no-build "$@"; }
# A test is in one of the four Crossroads parts by where it lies. Nobody has to list it.
playing=FullyQualifiedName~Crossroads.Tests.Playing.
scenes=FullyQualifiedName~Crossroads.Tests.Scenes.
town_groups=(Towns Trade Village Street Houses Parish Island)
towns=""
others="FullyQualifiedName!~Crossroads.Tests.Playing.&FullyQualifiedName!~Crossroads.Tests.Scenes."
for g in "${town_groups[@]}"; do
    towns+="${towns:+|}FullyQualifiedName~Crossroads.Tests.${g}."
    others+="&FullyQualifiedName!~Crossroads.Tests.${g}."
done
case $only in
    all) crossroads_tests ;;
    playing) crossroads_tests --filter "$playing"; exit ;;
    scenes) crossroads_tests --filter "$scenes"; exit ;;
    towns) crossroads_tests --filter "$towns"; exit ;;
    crossroads) crossroads_tests --filter "$others" ;;
esac

printf '\n== Every test of Crossroads is in one of the parts, and GitHub runs them all\n'
names() { crossroads_tests --list-tests "$@" | grep '^    ' | LC_ALL=C sort; }
names >"$work/tests"
names --filter "$playing" >"$work/playing"
names --filter "$scenes" >"$work/scenes"
names --filter "$towns" >"$work/towns"
names --filter "$others" >"$work/others"
LC_ALL=C sort "$work/playing" "$work/scenes" "$work/towns" "$work/others" | diff "$work/tests" - >&2 || { echo "These tests run in no part of the check, or in two." >&2; exit 1; }
[[ -s $work/playing && -s $work/scenes && -s $work/towns && -s $work/others ]] || { echo "One of the parts has no tests." >&2; exit 1; }
echo "$(wc -l <"$work/tests") tests: $(wc -l <"$work/playing") in playing, $(wc -l <"$work/scenes") in scenes, $(wc -l <"$work/towns") in towns, $(wc -l <"$work/others") in crossroads."
grep -qF "part: [${parts// /, }]" .github/workflows/check.yml || { echo ".github/workflows/check.yml doesn't run just these parts: $parts." >&2; exit 1; }

dotnet build crossroads/Crossroads.csproj --nologo -t:StageRustyEngineCoreClrProduct "${settings[@]}"

staged=crossroads/obj/Rusty.Engine/Product
LC_ALL=C grep -qaP "$(sed 's/./&\\x00/g' <<<"$proof value")" "$staged/coreclr/RustyWorlds.dll" ||
    { echo "The staged RustyWorlds.dll is not from the package just packed." >&2; exit 1; }
grep -q "$proof page" "$staged/ui/worlds/worlds-notice.js" ||
    { echo "The staged page is not compiled from the package just packed." >&2; exit 1; }
echo "The staged Crossroads has the C# value and the page text of $(cat "$work/version")."
