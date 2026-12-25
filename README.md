<p align="center"><img src="assets/odduninstaller-square.png" width="96" alt=""></p>

# OddUninstaller

Removes apps, and what they leave behind. For Windows, macOS and Linux.

**It is coming.** The first version is being tested, so there is no download yet.

## What it does

- **One list of everything.** Programs, Microsoft Store apps, Scoop and portable apps on Windows. Both Applications folders and Homebrew on a Mac. The packages of your distribution, Flatpak, Snap and AppImages on Linux.
- **The app's own uninstaller first.** Only then it looks for what was left: folders, settings, registry keys, services, tasks, startup entries and shortcuts.
- **It says why.** Every leftover has a reason, and only those that are certain are selected.
- **It can be put back.** Files go to the Recycle Bin or Trash, registry keys and tasks to a backup, and the history restores them.
- **It would rather leave something.** What belongs to the system, to you or to another app is refused by the engine itself, not only by the window.

## Command line

```
OddUninstaller list
OddUninstaller leftovers NAME
OddUninstaller remove NAME
OddUninstaller undo
```

`OddUninstaller help` shows everything else.

## Build from source

Needs the .NET 9 SDK.

```
git clone --recurse-submodules https://github.com/jasperdevs/odd-uninstaller
cd odd-uninstaller
dotnet run --project src/OddUninstaller            # Windows
dotnet run --project src/OddUninstaller.Desktop    # macOS and Linux
dotnet test src/OddUninstaller.Tests
```

The windows share their look with [OddSnap](https://github.com/jasperdevs/odd-snap).

## License

[GNU General Public License, version 3](LICENSE)
