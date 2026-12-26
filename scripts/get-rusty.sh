#!/usr/bin/env bash
# For the workflows: installs `rusty` and one Engine pair on a machine that has neither.
#   get-rusty.sh <engine version>
# One of GitHub's machines may get nothing but 503 from the file server for as long as it asks, while others get the file.
# So the API is asked next, which needs GH_TOKEN.
set -euo pipefail
version=${1:?the Engine version is missing}
# RUSTY_FILES names another file server, to try what happens when it doesn't answer.
from=${RUSTY_FILES:-https://raw.githubusercontent.com}/FuzzySlipper/rusty-engine/main/scripts/install-rusty.sh
install=$(mktemp)
trap 'rm -f -- "$install"' EXIT

curl -fsSL --retry 3 --retry-all-errors -o "$install" "$from" || {
    echo "The file server didn't give install-rusty.sh, so GitHub's API is asked." >&2
    gh api -H 'Accept: application/vnd.github.raw' 'repos/FuzzySlipper/rusty-engine/contents/scripts/install-rusty.sh?ref=main' >"$install"
} || { echo "::error::Neither GitHub's file server nor its API gave install-rusty.sh. That says nothing about this commit."; exit 1; }
bash "$install" --version "$version"
