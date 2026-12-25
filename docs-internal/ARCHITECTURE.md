# How it is built

```
src/OddUninstaller.Engine         finding, removing and undoing. No window code. Also the command line
src/OddUninstaller                the app. WPF on Windows
src/OddUninstaller.Desktop        the same windows on Linux and macOS
src/OddUninstaller.Toolkit        OddSnap's Toolkit, which draws WPF's controls with Skia there
src/OddUninstaller.Generator      OddSnap's generator, which connects the XAML files to their code there
src/OddUninstaller.Tests          the engine on stand-in computers, and a few tests for real ones that only run in Actions
src/OddUninstaller.Windows.Tests  the windows on Windows, in memory, with pictures
src/OddUninstaller.Desktop.Tests  the windows as on Linux and macOS, in memory, with pictures
scripts/pack, scripts/try         make the packages, and use them on a real computer (Actions only: it installs and removes)
core                              the slow work, in Rust, and odduninstaller.exe for the terminal of Windows
cli/Odd.Commands                  how commands look and answer, the same in every Odd app
external/odd-snap                 OddSnap, pinned. See SHARED-CODE.md
```

## The engine

Everything it touches goes through `Computer`: files, registry, commands, trash, clock. A test gives it a folder and a
dictionary instead of the real ones, for any of the three systems.

1. **List.** One `IAppSource` per place apps come from (`Windows/`, `Mac/`, `Linux/`). A source that fails is left out.
2. **Remember.** Before anything is removed, `Footprint` writes down what only the installed app can say: its folder, its
   identifier, its programs, and what other apps are called.
3. **Remove.** `UninstallerRunner` starts the app's own uninstaller. Many start a second process and return at once, so it
   watches the whole family of processes and then looks whether the app is still in the list.
4. **Find.** `LeftoverFinder` looks where each system keeps things, and rates each by its name, its publisher and where it
   leads. `Sure` is ticked, `Likely` and `Unsure` are not. Every result has a reason in words.
5. **Clean.** `Cleaner` asks `Protection` again for every single item, then moves files to the trash and copies registry keys,
   services and tasks to a backup before it deletes them.
6. **History.** Every removal is a file in the data folder. Undo reads it. It is written as soon as the app is gone, before the
   leftovers are touched, and after every one of them. When it can't be written, nothing more is removed.

`Protection` is the part that says no. It knows the folders of the system and the person, resolves links before it answers, and
lives below the window and the command line, so neither can go around it. When it is unsure it says no.

### Rust

What takes long is in `core/engine`, a library that lies beside the program as `odd_engine`. For now that is measuring folders.
It was moved because it is many times faster there, see [SPEED.md](SPEED.md), and what isn't faster stays in C#. `core/border`
and `core/csharp/Odd.Core` are the way between the two. A panic becomes an exception and never ends the app. `dotnet build`
builds the library too, so Rust has to be installed.

### Commands

`Commands.cs` has every command, over the same engine as the windows. `docs/COMMANDS.md` is made from it (run the tests with
`UPDATE_COMMANDS=1`), and `docs/FEATURES.md` has every part of the window beside its command.

### Administrator

What the part with administrator rights removes on Windows, it also keeps itself, in `HKLM\Software\OddUninstaller\Backups`,
where only an administrator can write. So nobody can make it put back something else. Uninstalling OddUninstaller leaves that
key, because its uninstaller runs without those rights.

The app runs as the person who started it. Only the step that needs more gets more, after the system has asked for the password:

- **Windows** starts the program a second time with `--as-administrator`, only for this list of items. The list goes through a
  pipe and its fingerprint is on the command line. The second one checks every item with `Protection` again, and ends.
- **macOS** runs one short script that moves the items to the trash. It never moves something over a file that is there.
- **Linux** runs one command of the package manager with polkit. Nothing outside the home folder is touched in another way.

## The windows

`MainWindow` is one class in several files, one per page. `Removal` leads one or more apps through the steps and knows no
controls. Files that end in `.Windows.cs` are Windows only, and have a counterpart that ends in `.Desktop.cs`.

Texts are English in the code. `Localization/en.json` lists them, and a file next to it with the same keys is another language:
the app offers every language that has a file. `TextTests` fails when a text is missing. To add new ones to `en.json`, run it with
`ODDUNINSTALLER_WRITE_TEXTS=1`. The command line is English only.

## Switches for tests

| Variable | |
|---|---|
| `ODDUNINSTALLER_DATA` | another folder for settings, history and backups |
| `ODDUNINSTALLER_UPDATES` | a folder or address to update from |
| `ODDUNINSTALLER_TEST_PICTURES` | where the window tests put their pictures |
| `ODDUNINSTALLER_REAL` | lets the tests for a real computer run. Only on one that may be broken |

## A release

Set `<Version>` in `Directory.Build.props`, write what is new in `CHANGELOG.md`, and push a tag such as `v0.1.1`. `release.yml`
tests, packages and tries everything on six computers, publishes it, and builds the website again.
