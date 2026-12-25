#!/usr/bin/env bash
# Takes the pictures of the website on a Mac: the real window in the dark look, with made-up apps in it.
# It changes the look and the screen of the Mac, so it only runs on the clean machines of GitHub Actions.
#
#   scripts/site/mac.sh <folder for the pictures>
#   ONLY=terminal scripts/site/mac.sh <folder>      Terminal does not start on a machine that took the others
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
    exit 0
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
shown() { for _ in $(seq "${2:-80}"); do [ -e "$RUNNER_TEMP/shown-$1" ] && return; sleep 0.5; done; return 1; }
# On a slow machine its first start can take minutes, or hang. Then it is ended and starts in another way.
for try in 1 2 3; do
    case $try in
        1) open "$RUNNER_TEMP/Pictures.terminal" ;;
        2) open -a Terminal; sleep 20; open "$RUNNER_TEMP/Pictures.terminal" ;;
        3) open -a Terminal "$RUNNER_TEMP/show.sh" ;;
    esac
    shown 0 240 && break
    screencapture -x "$out/screen-terminal-$try.png"
    ps -axo pid,etime,stat,command | grep -i "terminal\|show.sh\|login" | grep -v grep || true
    "$RUNNER_TEMP/screen" window Terminal || true
    sample Terminal 1 2>/dev/null | head -60 || true
    [ $try = 3 ] && { echo "Terminal did not start."; exit 1; }
    killall Terminal || true
    sleep 5
done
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
