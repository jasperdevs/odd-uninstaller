#!/usr/bin/env bash
# Takes the pictures of the website on a Mac: the real window in the dark look, with made-up apps in it.
# It changes the look and the screen of the Mac, so it only runs on the clean machines of GitHub Actions.
#
#   scripts/site/mac.sh <folder for the pictures>
set -euo pipefail

[ "${GITHUB_ACTIONS:-}" = true ] || { echo "This is only for a machine that nobody uses." >&2; exit 1; }
mkdir -p "$1"
out=$(cd "$1" && pwd)
sw_vers -productVersion

defaults write -g AppleInterfaceStyle Dark
osascript -e 'tell application "System Events" to tell appearance preferences to set dark mode to true' || true
defaults write com.apple.dock autohide -bool true
killall Dock || true

clang -fobjc-arc -framework AppKit -Wl,-undefined,dynamic_lookup -o "$RUNNER_TEMP/screen" scripts/site/screen.m
"$RUNNER_TEMP/screen" & ground=$!
trap 'kill $ground 2>/dev/null || true' EXIT
sleep 6

dotnet build src/OddUninstaller.Photos -v q -nologo
"$(find src/OddUninstaller.Photos/bin -name OddUninstaller.Photos -type f | head -1)" "$out"
screencapture -x "$out/screen.png"
for picture in "$out"/*.png; do sips -g pixelWidth -g pixelHeight "$picture" | tr '\n' ' '; echo; done
