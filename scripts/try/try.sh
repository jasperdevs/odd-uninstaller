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
until_version() { for _ in $(seq 60); do [ "$("$app" --version 2>/dev/null | tr -d '\r\n')" = "odduninstaller $1" ] && return 0; sleep 1; done; "$app" --version; return 1; }

# "Start" on the first start, as a person or a screen reader presses it.
press_start() {
    case $RUNNER_OS in
    Windows) powershell -NoProfile -Command "Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes; \$name=[Windows.Automation.AutomationElement]::NameProperty; \$find={ param(\$in,\$how,\$what) \$in.FindFirst(\$how,(New-Object Windows.Automation.PropertyCondition(\$name,\$what))) }; \$window=& \$find ([Windows.Automation.AutomationElement]::RootElement) Children OddUninstaller; \$button=& \$find \$window Descendants Start; \$button.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()" ;;
    macOS) osascript -e 'tell application "System Events" to set frontmost of process "OddUninstaller" to true' -e 'delay 1' -e 'tell application "System Events" to key code 36' ;;
    Linux) xdotool search --sync --onlyvisible --name OddUninstaller windowactivate --sync key Return ;;
    esac || echo "nobody pressed it"
}
welcomed() {
    local data
    case $RUNNER_OS in Windows) data=$(cygpath "$LOCALAPPDATA") ;; macOS) data="$HOME/Library/Application Support" ;; *) data=${XDG_DATA_HOME:-$HOME/.local/share} ;; esac
    grep -q '"Welcomed": true' "$data/OddUninstaller/settings.json"
}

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
    command=$home/JasperDevs.OddUninstaller/current/command/odduninstaller.exe
    in_path() { powershell -NoProfile -Command "[Environment]::GetEnvironmentVariable('Path','User')" | grep -qi 'JasperDevs.OddUninstaller.current.command'; }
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
    in_path() { bash -lc 'command -v odduninstaller' > /dev/null; }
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
    # A new account has this folder in its PATH as soon as it is there.
    in_path() { PATH="$HOME/.local/bin:/usr/bin:/bin" command -v odduninstaller > /dev/null; }
    # There is nobody here to type a password, so the package manager is asked by an administrator.
    sudo=(sudo)
    ;;
esac

say "Start it"
check "the older version runs" until_version 0.0.1
"$app" & window=$!
look 0-first-start 15
press_start
look 1-window 8
check "the window stays open" kill -0 $window
check "the first start was the last one" welcomed
kill $window || true
sleep 2

say "The command that comes with it"
for file in "$HOME/.local/bin/odduninstaller" /usr/local/bin/odduninstaller /opt/homebrew/bin/odduninstaller; do
    [ ! -x "$file" ] || command=$file
done
echo "It is ${command:?The app made no command.}"
check "a new terminal finds it" in_path
check "it answers" test "$("$command" --version | tr -d '\r\n')" = "odduninstaller 0.0.1"
"$command" settings terminal off
check "it can be turned off" not in_path
"$app" cli settings terminal on
check "it can be turned on again" in_path

say "Update it"
check "it sees the newer version" grep -q "$version" <(ODDUNINSTALLER_UPDATES=$feed "$command" update --check)
ODDUNINSTALLER_UPDATES=$feed "$command" update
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

    say "At home on a Mac"
    ask() { osascript -e "tell application \"System Events\" to tell process \"OddUninstaller\" to $1"; }
    press() { osascript -e "tell application \"System Events\" to keystroke \"$1\" using command down"; sleep 2; }
    has() { ask "$1" | tee /dev/stderr | grep -q "$2"; }
    mkdir -p "/Applications/Odd Dock.app/Contents/MacOS"
    printf '#!/bin/sh\ntouch "$HOME/odd-dock-started"\nsleep 5\n' > "/Applications/Odd Dock.app/Contents/MacOS/dock"
    chmod +x "/Applications/Odd Dock.app/Contents/MacOS/dock"
    echo '<?xml version="1.0" encoding="UTF-8"?><plist version="1.0"><dict><key>CFBundleIdentifier</key><string>com.example.odddock</string><key>CFBundleName</key><string>Odd Dock</string><key>CFBundleExecutable</key><string>dock</string></dict></plist>' > "/Applications/Odd Dock.app/Contents/Info.plist"
    open -a /Applications/OddUninstaller.app
    sleep 12
    check "it is in the Dock" has "get background only" false
    check "it has its menus" has "get name of every menu bar item of menu bar 1" "OddUninstaller, Edit, Window"
    check "the first menu is its own" has "get name of every menu item of menu 1 of menu bar item 2 of menu bar 1" "About OddUninstaller, .*Settings.*Quit OddUninstaller"
    printf 'odd dock' | pbcopy
    press f
    press v
    look menu 2
    press a
    press x
    check "cutting out of the search box works" test "$(pbpaste)" = "odd dock"
    press ,
    look menu-settings 2
    open -a /Applications/OddUninstaller.app "/Applications/Odd Dock.app"
    look dock-drop 5
    osascript -e 'tell application "System Events" to key code 53'
    sleep 2
    press q
    check "Command and Q ends it" not pgrep -x OddUninstaller
    open "/Applications/Odd Dock.app"
    sleep 4
    check "opening an app still starts it" test -e "$HOME/odd-dock-started"
    rm -r "/Applications/Odd Dock.app"
    ;;
esac
du -m "$new"/App-*

# From here on, what is typed is what people type.
app_file=$app app=$command

say "Every command"
code() { local expected=$1; shift; "$app" "$@" < /dev/null > "$RUNNER_TEMP/out.txt" 2> "$RUNNER_TEMP/err.txt"; local got=$?; [ $got = "$expected" ] || { echo "code $got"; head -5 "$RUNNER_TEMP/out.txt" "$RUNNER_TEMP/err.txt"; return 1; }; }
json() { [ "$RUNNER_OS" = Windows ] && local python=python || local python=python3; "$app" "$@" --json | "$python" -c 'import json,sys; [json.loads(line) for line in sys.stdin]' > /dev/null; }
check "no words show the help" code 2
check "a word it doesn't know is a mistake" code 2 frobnicate
check "a name that isn't there" code 1 remove "Nothing like this" --yes
for word in list leftovers remove history undo forget settings update news open about completions; do
    check "help $word" code 0 help $word
done
for words in list "list --sizes --sort size" history settings about; do
    check "$words as JSON" json $words
done
check "about" code 0 about
check "history" code 0 history
check "nothing to put back" code 1 undo --yes
check "nothing to forget" code 1 forget nothing --yes
check "a setting" code 0 settings animations off
check "it stays" test "$("$app" settings animations | tr -d '\r\n')" = off
check "and back" code 0 settings animations on
for shell in powershell bash zsh fish; do check "completions $shell" code 0 completions $shell; done
check "bash takes its completions" bash -n <("$app" completions bash | tr -d '\r')
news() { code 0 news > /dev/null || code 1 news; } # a version that isn't out has none
check "news" news
"$app" open
sleep 8
running() { if [ "$RUNNER_OS" = Windows ]; then tasklist | grep -qi OddUninstaller.exe; else pgrep -f "[O]ddUninstaller" > /dev/null; fi; }
check "open shows the window" running
if [ "$RUNNER_OS" = Windows ]; then taskkill //F //IM OddUninstaller.exe > /dev/null || true; else pkill -f "[O]ddUninstaller" || true; fi
sleep 2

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
    check "a script that doesn't say yes gets no" code 3 remove "$name"
    check "it shows what it would do" code 0 remove "$name" --dry-run
    check "that changed nothing" "$@"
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
    for _ in $(seq 30); do [ -e "$app_file" ] || break; sleep 1; done
    check "it is gone" not test -e "$app_file"
    check "the command is gone" not in_path
    check "Windows does not list it" not reg query 'HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\JasperDevs.OddUninstaller'
    ;;
*)
    "$app" settings terminal off
    check "the command is gone" not in_path
    ls -l "$app_file"
    ;;
esac

exit $failed
