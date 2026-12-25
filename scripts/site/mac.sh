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
"$RUNNER_TEMP/screen" ground "${GROUND:-26272B}" & ground=$!
trap 'kill $ground 2>/dev/null || true' EXIT
sleep 11

dotnet build src/OddUninstaller.Photos -v q -nologo
photos=$PWD/$(find src/OddUninstaller.Photos/bin -name OddUninstaller.Photos -type f | head -1)
if [ "${ONLY:-}" != terminal ]; then
    "$photos" "$out" & taking=$!
    sleep 25
    screencapture -x "$out/screen.png"
    wait $taking
fi

# Apple's own Terminal, while somebody types the command into it. After each step it waits until its picture is taken.
cat > "$RUNNER_TEMP/show.sh" <<SHOW
#!/bin/bash
export GITHUB_ACTIONS=true
cd "$RUNNER_TEMP"
step() { touch "shown-\$1"; until [ -e "taken-\$1" ]; do sleep 0.1; done; }
printf '\e]0;Terminal\a\e[H\e[2J\e[3J~ %% '
step 0
printf 'oddunin'; step 1
printf 'staller'; step 2
printf ' leftovers'; step 3
printf ' Inkwell'; step 4
printf '\n\n'
"$photos" cli leftovers Inkwell
printf '\n~ %% '
step 5
SHOW
chmod +x "$RUNNER_TEMP/show.sh"
"$RUNNER_TEMP/screen" terminal "$RUNNER_TEMP/Pictures.terminal" "$RUNNER_TEMP/show.sh"
shown() { for _ in $(seq 80); do [ -e "$RUNNER_TEMP/shown-$1" ] && return; sleep 0.5; done; return 1; }
open "$RUNNER_TEMP/Pictures.terminal"
if ! shown 0; then
    # Some Macs ask before they start what is in a profile.
    screencapture -x "$out/screen-terminal-1.png"
    osascript -e 'tell application "Terminal" to do script "exec bash '"$RUNNER_TEMP/show.sh"'"' -e 'tell application "Terminal" to set current settings of front window to settings set "Pictures"' || true
    shown 0 || { screencapture -x "$out/screen-terminal-2.png"; echo "Terminal did not start."; exit 1; }
fi
for step in 0 1 2 3 4 5; do
    shown $step
    sleep 1
    read -r number place <<< "$("$RUNNER_TEMP/screen" window Terminal)"
    echo "step $step: window $number at $place"
    # Not every Mac gives away the window of another app by itself. Then it is cut out of the screen.
    screencapture -x -o -l "$number" "$out/commands-$step.png" || screencapture -x -R "$place" "$out/commands-$step.png"
    [ $step = 5 ] && screencapture -x "$out/screen-terminal.png"
    touch "$RUNNER_TEMP/taken-$step"
done
for picture in "$out"/*.png; do sips -g pixelWidth -g pixelHeight "$picture" | tr '\n' ' '; echo; done
