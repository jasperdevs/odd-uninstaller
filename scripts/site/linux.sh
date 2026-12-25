#!/usr/bin/env bash
# Takes the pictures of the window on Linux, dark and with made-up apps in it. Only for the clean machines of GitHub Actions:
#
#   xvfb-run -a -s '-screen 0 2400x1800x24' dbus-run-session -- bash scripts/site/linux.sh <folder for the pictures>
set -euo pipefail

[ "${GITHUB_ACTIONS:-}" = true ] || { echo "This is only for a machine that nobody uses." >&2; exit 1; }
mkdir -p "$1"
gsettings set org.gnome.desktop.interface gtk-theme Adwaita-dark
openbox &
xcompmgr &
sleep 2
dotnet build src/OddUninstaller.Photos -v q -nologo
AVALONIA_GLOBAL_SCALE_FACTOR=2 "$(find src/OddUninstaller.Photos/bin -name OddUninstaller.Photos -type f | head -1)" "$1"
identify "$1"/*.png
