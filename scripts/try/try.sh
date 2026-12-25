#!/usr/bin/env bash
# Installs the packaged OddUninstaller as somebody new would, removes real apps with it, updates it and removes it.
# This changes the computer it runs on, so it only runs on the clean machines of GitHub Actions.
#
#   scripts/try/try.sh <packages> <packages of an older version> <folder for the pictures>
set -euo pipefail

[ "${GITHUB_ACTIONS:-}" = true ] || { echo "This removes real apps, so it only runs on GitHub Actions." >&2; exit 1; }
new=$(cd "$1" && pwd) old=$(cd "$2" && pwd)
mkdir -p "$3"
out=$(cd "$3" && pwd)
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props)
failed=0

say() { echo; echo "== $*"; }
check() { # what, command...
    local what=$1; shift
    if "$@"; then echo "ok    $what"; else echo "WRONG $what"; failed=1; fi
}
not() { ! "$@"; }
listed() { "$app" list | grep -qi -- "$1"; }
until_version() { for _ in $(seq 60); do [ "$("$app" --version 2>/dev/null | tr -d '\r\n')" = "$1" ] && return 0; sleep 1; done; "$app" --version; return 1; }

case $RUNNER_OS in
Windows)
    look() {
        sleep "$2"
        powershell -NoProfile -Command "Add-Type -AssemblyName System.Windows.Forms,System.Drawing; \$s=[Windows.Forms.Screen]::PrimaryScreen.Bounds; \$b=New-Object Drawing.Bitmap \$s.Width,\$s.Height; [Drawing.Graphics]::FromImage(\$b).CopyFromScreen(0,0,0,0,\$b.Size); \$b.Save('$(cygpath -w "$out/$1.png")')" || true
    }
    say "Install the older version"
    "$old"/App-OddUninstaller-Setup-*.exe --silent
    home=$(cygpath "$LOCALAPPDATA")
    app=$home/JasperDevs.OddUninstaller/current/OddUninstaller.exe
    feed=$(cygpath -w "$new")
    sudo=()
    ;;
macOS)
    look() { sleep "$2"; screencapture -x "$out/$1.png" || true; }
    say "Install the older version"
    hdiutil attach "$old"/App-OddUninstaller-Mac-*.dmg -nobrowse -mountpoint "$RUNNER_TEMP/image"
    cp -R "$RUNNER_TEMP/image/OddUninstaller.app" /Applications/
    hdiutil detach "$RUNNER_TEMP/image"
    codesign --verify --deep --strict /Applications/OddUninstaller.app
    app=/Applications/OddUninstaller.app/Contents/MacOS/OddUninstaller
    feed=$new
    sudo=()
    ;;
Linux)
    openbox & sleep 1
    look() { sleep "$2"; import -window root "$out/$1.png" || true; }
    mkdir -p "$HOME/Applications"
    app=$HOME/Applications/OddUninstaller.AppImage
    cp "$old"/App-OddUninstaller-Linux-*.AppImage "$app"
    chmod +x "$app"
    feed=$new
    # There is nobody here to type a password, so the package manager is asked by an administrator.
    sudo=(sudo)
    ;;
esac

say "Start it"
check "the older version runs" until_version 0.0.1
"$app" & window=$!
look 1-window 15
check "the window stays open" kill -0 $window
kill $window || true
sleep 2

say "Update it"
ODDUNINSTALLER_UPDATES=$feed "$app" update
check "the update is in place" until_version "$version"
"$app" & window=$!
look 2-updated 12
check "the window of the new version stays open" kill -0 $window
kill $window || true
sleep 2

say "How fast it opens, and how much memory it takes after 15 seconds"
case $RUNNER_OS in
Windows)
    powershell -NoProfile -Command "foreach (\$i in 1..3) { \$t=[Diagnostics.Stopwatch]::StartNew(); \$p=Start-Process '$(cygpath -w "$app")' -PassThru; while (\$p.MainWindowHandle -eq 0 -and \$t.Elapsed.TotalSeconds -lt 30) { Start-Sleep -Milliseconds 5; \$p.Refresh() }; \$ms=\$t.ElapsedMilliseconds; Start-Sleep 15; \$m=(Get-CimInstance Win32_PerfFormattedData_PerfProc_Process -Filter \"IDProcess=\$(\$p.Id)\").WorkingSetPrivate/1MB; 'window after {0} ms, {1:n0} MB' -f \$ms,\$m; \$p.Kill(); \$p.WaitForExit() }"
    ;;
Linux)
    for _ in 1 2 3; do
        from=$(date +%s%N)
        "$app" & window=$!
        timeout 30 xdotool search --sync --onlyvisible --name OddUninstaller > /dev/null || true
        echo "window after $((($(date +%s%N) - from) / 1000000)) ms"
        sleep 15
        for id in $(pgrep -f OddUninstaller); do awk -v id="$id" '/^Pss:/{print "process " id ": " int($2 / 1024) " MB"}' "/proc/$id/smaps_rollup" 2>/dev/null || true; done
        kill $window || true
        sleep 2
    done
    ;;
macOS)
    "$app" & window=$!
    sleep 15
    footprint $window 2>/dev/null | grep -i "footprint:" | head -1 || true
    kill $window || true
    sleep 2
    ;;
esac
du -m "$new"/App-*

say "The list"
"$app" list | tail -3

# Removes a real app, checks that it and its leftover are gone and its neighbour is not, and puts the leftover back.
remove() { # name, leftover, how to see that it is there...
    local name=$1 leftover=$2; shift 2
    say "Remove $name"
    check "$name is there" "$@"
    check "$name is in the list" listed "$name"
    mkdir -p "$leftover" "$leftover-of-somebody-else"
    echo hello > "$leftover/settings.txt"
    "$app" leftovers "$name" || true
    # Only the package manager of Linux needs an administrator. Everything else stays with this account.
    check "it was removed" ${as[@]+"${as[@]}"} "$app" remove "$name" --yes
    check "$name is gone" not "$@"
    check "$name is not in the list" not listed "$name"
    check "its settings are gone" not test -e "$leftover"
    check "the folder with a similar name is still there" test -d "$leftover-of-somebody-else"
    check "it can be put back" ${as[@]+"${as[@]}"} "$app" undo --yes
    check "its settings are back" test "$(cat "$leftover/settings.txt" 2>/dev/null)" = hello
}
as=()

case $RUNNER_OS in
Windows)
    roaming=$(cygpath "$APPDATA")
    choco install -y --no-progress notepadplusplus.install > /dev/null || true
    if [ -e "/c/Program Files/Notepad++/notepad++.exe" ]; then
        remove "Notepad++" "$roaming/Notepad++" test -e "/c/Program Files/Notepad++/notepad++.exe"
    fi
    # Windows Installer, and it needs an administrator.
    msi=$(cygpath -w "$RUNNER_TEMP/putty.msi")
    if curl -fsSL --retry 3 -o "$RUNNER_TEMP/putty.msi" "https://the.earth.li/~sgtatham/putty/0.83/w64/putty-64bit-0.83-installer.msi" && MSYS_NO_PATHCONV=1 msiexec /i "$msi" /qn; then
        remove "PuTTY" "$roaming/PuTTY" test -e "/c/Program Files/PuTTY/putty.exe"
    fi
    ;;
macOS)
    brew install --cask rectangle > /dev/null
    remove "Rectangle" "$HOME/Library/Application Support/Rectangle" test -e /Applications/Rectangle.app
    brew install cowsay > /dev/null
    say "Remove cowsay"
    tool=$(brew --prefix)/bin/cowsay
    mkdir -p "$HOME/.config/cowsay"
    check "it is there" test -e "$tool"
    check "it was removed" "$app" remove cowsay --yes
    check "it is gone" not test -e "$tool"
    check "its settings stay, because macOS could have it too" test -d "$HOME/.config/cowsay"
    # An app that nothing installed, with a bundle id of its own.
    mkdir -p "/Applications/Odd Sample.app/Contents/MacOS"
    printf '#!/bin/sh\nsleep 100\n' > "/Applications/Odd Sample.app/Contents/MacOS/sample"
    chmod +x "/Applications/Odd Sample.app/Contents/MacOS/sample"
    cat > "/Applications/Odd Sample.app/Contents/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?><plist version="1.0"><dict><key>CFBundleIdentifier</key><string>com.example.oddsample</string><key>CFBundleName</key><string>Odd Sample</string><key>CFBundleExecutable</key><string>sample</string></dict></plist>
PLIST
    say "Remove an app that is only its files"
    mkdir -p "$HOME/Library/Caches/com.example.oddsample"
    check "it was removed" "$app" remove "Odd Sample" --yes
    check "it is gone" not test -e "/Applications/Odd Sample.app"
    check "its cache is gone" not test -e "$HOME/Library/Caches/com.example.oddsample"
    check "it can be put back" "$app" undo --yes
    check "it is back" test -x "/Applications/Odd Sample.app/Contents/MacOS/sample"
    ;;
Linux)
    # As an administrator, with the folders of this account.
    as=(sudo --preserve-env=HOME,DISPLAY,XDG_DATA_HOME,XDG_CONFIG_HOME,DBUS_SESSION_BUS_ADDRESS)
    sudo apt-get install -yq galculator > /dev/null
    remove "galculator" "$HOME/.config/galculator" test -e /usr/bin/galculator
    if sudo snap install hello-world > /dev/null; then
        say "Remove a snap"
        check "it was removed" "${as[@]}" "$app" remove hello-world --yes
        check "it is gone" not snap list hello-world
    fi
    say "Never remove what the system needs"
    check "it says no to the C library" not "${as[@]}" "$app" remove libc6 --yes
    check "it is still there" dpkg -s libc6 > /dev/null
    ;;
esac

say "Remove OddUninstaller itself"
case $RUNNER_OS in
Windows)
    "$home/JasperDevs.OddUninstaller/Update.exe" --uninstall --silent || true
    for _ in $(seq 30); do [ -e "$app" ] || break; sleep 1; done
    check "it is gone" not test -e "$app"
    check "Windows does not list it" not reg query 'HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\JasperDevs.OddUninstaller'
    ;;
*) ls -l "$app" ;;
esac

exit $failed
