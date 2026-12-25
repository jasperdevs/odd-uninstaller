#!/usr/bin/env bash
# Builds OddUninstaller and makes what people download, and the files that automatic updates use.
#
#   scripts/pack/pack.sh win-x64|win-arm64|linux-x64|linux-arm64|osx-arm64|osx-x64 [folder for the result] [version]
#
# Those for Windows are made on Windows (in Git Bash) and those for macOS on a Mac. Needs the .NET SDK, Python and
# "dotnet tool install -g vpk --version 0.0.1298".
#
# It deletes nothing: every run works in a new folder in artifacts/, and only what is finished is moved to the result.
# With the "-full.nupkg" of the last release in the result folder, it also makes a small update from that version.
#
# Without certificates, Windows and macOS warn about the packages. To sign for a Mac, set MAC_SIGN_APP to the name of the
# "Developer ID Application" certificate and MAC_NOTARY_PROFILE to a notarytool profile. To sign for Windows, set
# WINDOWS_SIGN_PARAMS to what signtool needs.
set -euo pipefail

rid=${1:?which system: win-x64, win-arm64, linux-x64, linux-arm64, osx-arm64 or osx-x64}
cd "$(dirname "$0")/../.."
out=${2:-artifacts/$rid}
version=${3:-$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props | head -1)}
processor=${rid#*-}
python=$(command -v python3 || command -v python)

mkdir -p "$out" artifacts
work=$(mktemp -d "artifacts/build-$rid-XXXXXX")
made=$work/made
mkdir "$made"
for last in "$out"/*-full.nupkg; do
    [ ! -e "$last" ] || cp "$last" "$made/"
done

"$python" scripts/pack/notes.py "$work/notes.md"
options=(--packId JasperDevs.OddUninstaller --packVersion "$version" --packTitle OddUninstaller --packAuthors jasperdevs
    --channel "$rid" --runtime "$rid" --releaseNotes "$work/notes.md" --outputDir "$made")

case $rid in
win-*)
    download=App-OddUninstaller-Setup-$processor.exe
    dotnet publish src/OddUninstaller -c Release -r "$rid" -p:PublishSingleFile=true "-p:Version=$version" -o "$work/publish"
    # What people type in a terminal. In a folder of its own, because Windows takes its name for that of the app.
    [ "$processor" = arm64 ] && target=aarch64-pc-windows-msvc || target=x86_64-pc-windows-msvc
    rustup target add "$target"
    (cd core && cargo build --release --locked --target "$target" -p odduninstaller)
    mkdir "$work/publish/command"
    cp "core/target/$target/release/odduninstaller.exe" "$work/publish/command/"
    [ -z "${WINDOWS_SIGN_PARAMS:-}" ] || options+=(--signParams "$WINDOWS_SIGN_PARAMS")
    vpk pack "${options[@]}" --packDir "$work/publish" --mainExe OddUninstaller.exe --icon src/OddUninstaller/Assets/odduninstaller.ico --framework "net9.0-$processor-desktop"
    mv "$made"/*-Setup.exe "$out/$download"
    ;;
linux-*)
    download=App-OddUninstaller-Linux-$processor.AppImage
    dotnet publish src/OddUninstaller.Desktop -c Release -r "$rid" --self-contained "-p:Version=$version" -o "$work/publish"
    vpk '[linux]' pack "${options[@]}" --packDir "$work/publish" --mainExe OddUninstaller --icon src/OddUninstaller.Desktop/Assets/odduninstaller.png --categories 'System;Utility'
    mv "$made"/*.AppImage "$out/$download"
    ;;
osx-*)
    download=App-OddUninstaller-Mac-$processor.dmg
    dotnet publish src/OddUninstaller.Desktop -c Release -r "$rid" --self-contained "-p:Version=$version" -o "$work/publish"
    app=$work/OddUninstaller.app
    mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
    cp -R "$work/publish/." "$app/Contents/MacOS/"
    # macOS gives its newest look only to programs that say they were made for it. This number is where it looks, and
    # the one of .NET is older.
    vtool -set-build-version macos 13.0 26.0 -replace -output "$app/Contents/MacOS/OddUninstaller" "$app/Contents/MacOS/OddUninstaller"
    cp src/OddUninstaller.Desktop/Assets/odduninstaller.icns "$app/Contents/Resources/"
    sed "s/@VERSION@/$version/" scripts/pack/Info.plist > "$app/Contents/Info.plist"
    # "-" signs without a certificate, so that the program runs under the same rules everywhere.
    options+=(--mainExe OddUninstaller --noInst --signAppIdentity "${MAC_SIGN_APP:--}" --signEntitlements scripts/pack/OddUninstaller.entitlements)
    [ -z "${MAC_NOTARY_PROFILE:-}" ] || options+=(--notaryProfile "$MAC_NOTARY_PROFILE")
    [ -z "${MAC_KEYCHAIN:-}" ] || options+=(--keychain "$MAC_KEYCHAIN")
    vpk pack "${options[@]}" --packDir "$app"

    # The download: a disk image with the app and the Applications folder to drag it to.
    mkdir "$work/image"
    ditto -x -k "$made"/*-Portable.zip "$work/image"
    ln -s /Applications "$work/image/Applications"
    # macOS sometimes still holds the disk it has just made: "Resource busy". A moment later it works.
    for try in 1 2 3 4 5; do
        hdiutil create -ov -volname OddUninstaller -srcfolder "$work/image" -fs HFS+ -format ULFO "$work/$download" && break
        [ $try -lt 5 ] || exit 1
        sleep 10
    done
    if [ -n "${MAC_SIGN_APP:-}" ]; then
        codesign --sign "$MAC_SIGN_APP" --timestamp ${MAC_KEYCHAIN:+--keychain "$MAC_KEYCHAIN"} "$work/$download"
    fi
    if [ -n "${MAC_NOTARY_PROFILE:-}" ]; then
        xcrun notarytool submit "$work/$download" --wait --keychain-profile "$MAC_NOTARY_PROFILE" ${MAC_KEYCHAIN:+--keychain "$MAC_KEYCHAIN"}
        xcrun stapler staple "$work/$download"
    fi
    mv "$work/$download" "$out/$download"
    ;;
*)
    echo "There is no package for $rid." >&2
    exit 1
    ;;
esac

# Names that say what a file is, for whoever looks through a release.
list=$(cat "$made/releases.$rid.json")
for kind in full delta; do
    for package in "$made"/*"$version"*-"$kind".nupkg; do
        [ -e "$package" ] || continue
        name=OddUninstaller-Update-$version-$rid-$kind.nupkg
        list=${list//"$(basename "$package")"/$name}
        mv "$package" "$out/$name"
    done
done
printf '%s\n' "$list" > "$out/releases.$rid.json"
cp "$work/notes.md" "$out/notes.md"
ls -l "$out"
