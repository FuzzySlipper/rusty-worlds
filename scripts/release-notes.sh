#!/usr/bin/env bash
# Prints what the next release means for a game, from the files in next-release/. Each landing that a game could notice
# adds one, named after its task, with points under one or more of the three headings below. The release puts the result
# on its page. The commit that then moves Crossroads to the release deletes the files the release had.
set -euo pipefail
cd "$(dirname "$0")/.."

shopt -s nullglob
files=(next-release/*.md)
[[ ${#files[@]} -gt 0 ]] || { echo "next-release/ is empty. Say in it what the release means for a game, also when that is nothing." >&2; exit 1; }

headings=("What a game has to change" "What looks, behaves or costs differently" "What is new")
for file in "${files[@]}"; do
    awk -v file="$file" -v known="$(printf '%s|' "${headings[@]}")" '
        BEGIN { n = split(known, list, "|"); for (i = 1; i < n; i++) is[list[i]] = 1 }
        /^## / { on = substr($0, 4); if (!(on in is)) { print file ": no heading \"" on "\" is known." > "/dev/stderr"; bad = 1 }; next }
        /^- / { points++ }
        NF && on == "" { print file ": \"" $0 "\" stands under no heading." > "/dev/stderr"; bad = 1 }
        END { if (!points) { print file ": it has no point (\"- …\")." > "/dev/stderr"; bad = 1 }; exit bad }' "$file"
done

for heading in "${headings[@]}"; do
    points=$(awk -v heading="$heading" 'FNR == 1 { on = 0 } /^## / { on = substr($0, 4) == heading; next } on && NF' "${files[@]}")
    printf '## %s\n\n%s\n\n' "$heading" "${points:-Nothing.}"
done
