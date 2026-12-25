# What comes from OddSnap

`external/odd-snap` is OddSnap at a fixed commit. Its files are compiled from there and never changed here. To take a newer one:

```
git -C external/odd-snap fetch && git -C external/odd-snap checkout <commit>
dotnet test src/OddUninstaller.Windows.Tests && dotnet test src/OddUninstaller.Desktop.Tests
```

Then look at the pictures the tests make, and commit the submodule.

| What | Where it is listed | Why |
|---|---|---|
| Colors, sizes, looks of each system | `src/Shared.props` | The family looks the same |
| Title bar, dialogs, window parts, motion, scaling | `src/Shared.props` | " |
| `App.xaml` | both app projects | Styles and fonts. Its class is `OddSnap.App`, so ours is a part of that class, with its own `Main` |
| Windows chrome, reveal, snap layouts, native calls | `src/OddUninstaller/OddUninstaller.csproj` | " |
| `OddSnap.Toolkit`, `OddSnap.Generator` | `OddUninstaller.Toolkit`, `OddUninstaller.Generator` | The same windows on Linux and macOS |
| What Linux and macOS need | `src/OddUninstaller.Desktop/OddUninstaller.Desktop.csproj` | Trays, themes, native windows |
| Translation | `src/Shared.props` | Same languages, same way to add one |

## Written again here

| OddSnap's | Ours | Why |
|---|---|---|
| `AppSettings`, `AppDiagnostics`, `AppStoragePaths`, `UninstallService` | `src/OddUninstaller/Shared`, `Shims.Desktop.cs` | Shared files ask for them. Only the few things they use are there |
| `UpdateService` | `Services/Updates.cs` | OddSnap's addresses are in its code |
| `WhatsNewWindow` | `UI/NewsWindow.cs` | " |
| `ThemedConfirmDialog` for dangerous questions and messages | `UI/Question.cs`, around OddSnap's | OddSnap's puts the keyboard on the dangerous button, and always has 2 buttons |
| `App.Desktop.cs` | `src/OddUninstaller.Desktop/App.Desktop.cs` | It also starts OddSnap's tray and shortcuts |

## What would help in OddSnap

- `ThemedConfirmDialog` with the keyboard on Cancel when `danger` is set, as the family's window guide wants, and with a
  message that has only one button. Then `Question.cs` can go.
- `AutomationControlType.ListItem` in the Toolkit, so that rows are read as rows on Linux and macOS too.
- An `App.xaml` whose class name can be chosen, so that a sibling does not have to be a part of `OddSnap.App`.
- The addresses and the name of the app in one place, so that `UpdateService` and `WhatsNewWindow` could be shared.
- On macOS 26 the main answer of a window is as grey as the others. `SetButton` in `MacControls.cs` only sets `setTintProminence:` there,
  and an app that isn't built for the new look seems not to show it. Setting `setBezelColor:` too would help, as before macOS 26.
- `MacDesktop` starts every app without the Dock, and so without menus and without Command and Tab. An app with a window needs all of
  them: `src/OddUninstaller.Desktop/OwnApp.Desktop.cs`. Without an Edit menu, not even pasting works in the search box of the sidebar.
- `LinuxDesktop` calls the window of every app `OddSnap`, so the bar of the desktop groups them. The same file changes that.
- `ApplyFluentControlTheme` sets the accent after the new look, so buttons that are there keep the color of the old mode. `App.ApplyLook`
  here calls it twice.

These are copies from [odd-suite](https://github.com/jasperdevs/odd-suite): `site/src/tokens.css`, `site/src/fonts/`, `scripts/logo/logo.py`, and `assets/odduninstaller-name.svg`, which its `font/wordmark.py` writes. After a change of the logo, run `scripts/logo/make.py` and make the name again.

The Rust start and the commands are copies too: `core/border`, `core/walk`, `core/csharp`, `cli/Odd.Commands`, and `.github/workflows/core.yml`. Change them there, not here. `core/engine` and `core/command` are ours.

What could be better there:

- `PATH...` after an option means "write the option again". People read it like `NAME...`, and in `--without A B` the B became an app to remove. `Commands.cs` refuses that here. Help should say it in another way.
- `Terminal` sets the encoding of the console's input and never puts it back.
- `OnPath` treats a user `Path` in the registry that is no text as empty, and then writes over it.
- After Ctrl+C, `Run.Confirm` still asks and then throws the answer away.
- `OnPath` can add and remove, but not say whether the command is on. `TerminalCommand.Windows.cs` reads that itself.
- On Linux and macOS `OnPath` makes a link. An app that has its window and its commands in one program can't tell from a link that nobody wants a window, so a script puts `cli` in front here.
- `scripts/site/check_site.py` is a copy too.

Where this app differs from the rules for windows, and why:

- A search without a result has a button here, "Look for its leftovers". Who types the name of an app that is gone looks for just that.
- `Welcomed` in the settings is true when it is missing. So nobody who used an older version sees the first start, also not after an update.

What the rules for pictures don't say yet:

- `screencapture -l` of one window shows the glass of the sidebar without what is behind it. On macOS 26 that is an even `#383838`,
  whatever lies behind. `pictures.py` here makes it the `#26272B` of the family, and leaves everything on it as it was.
- On GitHub's Intel machines with macOS 26, Apple's Terminal waits for its icon for ever. With macOS 15 it starts.
- The Macs of GitHub have a small screen with one pixel per point. `scripts/site/screen.m` makes a sharp one.
