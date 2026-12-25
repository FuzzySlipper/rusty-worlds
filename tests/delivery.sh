#!/usr/bin/env bash
# Each way of pointing a game at the wrong Worlds stops the build and says what to do about it.
set -euo pipefail
cd "$(dirname "$0")/.."

work=$(mktemp -d)
trap 'rm -rf -- "$work"' EXIT
root=$PWD

# refuses <name> <text the message must contain> <command...>
# Each stops before it writes anything in a build folder, so they run beside each other.
pids=()
refuses() {
    local name=$1 text=$2
    shift 2
    if "$@" >"$work/$name" 2>&1; then
        echo "FAILED $name: it was accepted"
        return 1
    elif ! grep -qF -- "$text" "$work/$name"; then
        echo "FAILED $name: it was refused without saying \"$text\""
        tail -n 5 "$work/$name"
        return 1
    fi
    echo "ok $name"
}

restore=(dotnet msbuild crossroads/Crossroads.csproj -nologo -t:Restore)

refuses wrong-hash "Copy the version and hash together" \
    "${restore[@]}" -p:WorldsSha256=1111111111111111111111111111111111111111111111111111111111111111 & pids+=($!)
refuses wrong-engine "The two move together" \
    "${restore[@]}" -p:RustyEnginePackageVersion=0.1.0-dev.000000000000 & pids+=($!)
refuses local-path-in-a-check "take it out of the committed files" \
    env CI=true WorldsSource="$root" "${restore[@]}" & pids+=($!)
refuses path-that-is-not-worlds "is not a rusty-worlds checkout" \
    env CI= WorldsSource="$work" "${restore[@]}" & pids+=($!)
refuses released-number-packed-by-hand "only the release workflow makes numbered versions" \
    dotnet pack src/package/RustyWorlds.Package.csproj --nologo -p:Version=0.1.1-dev -o "$work/out" & pids+=($!)
refuses released-number-of-the-land "only the release workflow makes numbered versions" \
    dotnet pack src/RustyWorlds.Land/RustyWorlds.Land.csproj --nologo -p:Version=0.1.1-dev -o "$work/out" & pids+=($!)

failed=0
for pid in "${pids[@]}"; do wait "$pid" || failed=1; done
exit $failed
