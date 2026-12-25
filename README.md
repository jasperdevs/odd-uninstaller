<p align="center">
  <img src="assets/readme/banner.webp" alt="OddUninstaller, a free uninstaller for Windows, Mac, and Linux" width="100%" />
</p>

<p align="center">
  Removes apps, and what they leave behind.
  <br />
  OddUninstaller is fast, free, open source, and modern. No account, no ads.
</p>

<p align="center">
  <a href="https://jasperdevs.github.io/odd-uninstaller/downloads/"><img src="assets/readme/windows.svg" alt="Download for Windows" height="48" /></a>
  &nbsp;
  <a href="https://jasperdevs.github.io/odd-uninstaller/downloads/"><img src="assets/readme/mac.svg" alt="Download for Mac" height="48" /></a>
  &nbsp;
  <a href="https://jasperdevs.github.io/odd-uninstaller/downloads/"><img src="assets/readme/linux.svg" alt="Download for Linux" height="48" /></a>
  &nbsp;
  <a href="https://jasperdevs.github.io/odd-uninstaller/"><img src="assets/readme/website.png" alt="Website" height="48" /></a>
</p>

## Install

<p align="center">
  <img src="site/public/assets/site/all-three.webp" alt="OddUninstaller on Windows, Mac, and Linux" width="100%" />
</p>

### Windows

<p>
  <a href="https://github.com/jasperdevs/odd-uninstaller/releases/latest/download/App-OddUninstaller-Setup-x64.exe"><img src="assets/readme/windows-x64.svg" alt="Windows: most PCs (x64)" height="48" /></a>
  &nbsp;
  <a href="https://github.com/jasperdevs/odd-uninstaller/releases/latest/download/App-OddUninstaller-Setup-arm64.exe"><img src="assets/readme/windows-arm64.svg" alt="Windows: Arm64" height="48" /></a>
</p>

For Windows 11, and Windows 10 from version 2004. OddUninstaller has no certificate yet, so Windows may say that it protected your PC. Choose **More info**, then **Run anyway**.

### Mac

<p>
  <a href="https://github.com/jasperdevs/odd-uninstaller/releases/latest/download/App-OddUninstaller-Mac-arm64.dmg"><img src="assets/readme/mac-arm64.svg" alt="Mac with Apple silicon" height="48" /></a>
  &nbsp;
  <a href="https://github.com/jasperdevs/odd-uninstaller/releases/latest/download/App-OddUninstaller-Mac-x64.dmg"><img src="assets/readme/mac-x64.svg" alt="Mac with Intel" height="48" /></a>
</p>

For macOS 13 and newer. Open the file and drag OddUninstaller into Applications. It isn't signed by Apple yet, so macOS blocks it the first time. Open **System Settings**, then **Privacy & Security**, and choose **Open Anyway**.

### Linux

<p>
  <a href="https://github.com/jasperdevs/odd-uninstaller/releases/latest/download/App-OddUninstaller-Linux-x64.AppImage"><img src="assets/readme/linux-x64.svg" alt="Linux: most computers (x64)" height="48" /></a>
  &nbsp;
  <a href="https://github.com/jasperdevs/odd-uninstaller/releases/latest/download/App-OddUninstaller-Linux-arm64.AppImage"><img src="assets/readme/linux-arm64.svg" alt="Linux: Arm64" height="48" /></a>
</p>

For most distributions. Allow the file to run as a program, then open it:

```bash
chmod +x App-OddUninstaller-Linux-x64.AppImage
./App-OddUninstaller-Linux-x64.AppImage
```

## Everything it does

<table>
  <tr>
    <td width="33%" valign="top">
      <img src="site/public/assets/site/apps.webp" alt="" width="100%" />
      <strong>One list of everything</strong>
      <br />
      Programs, Store apps, Scoop, and portable apps on Windows. Applications and Homebrew on a Mac. Packages, Flatpak, Snap, and AppImages on Linux.
    </td>
    <td width="33%" valign="top">
      <img src="site/public/assets/site/search.webp" alt="" width="100%" />
      <strong>Find what you don't use</strong>
      <br />
      Search by name or maker. Sort by size or date, and on Windows and Mac by when you last opened it.
    </td>
    <td width="33%" valign="top">
      <img src="site/public/assets/site/details.webp" alt="" width="100%" />
      <strong>Everything about an app</strong>
      <br />
      Its version, its folder, when you last used it, and all that belongs to it. Looking changes nothing.
    </td>
  </tr>
  <tr>
    <td width="33%" valign="top">
      <img src="site/public/assets/site/mac.webp" alt="" width="100%" />
      <strong>Drag an app onto it</strong>
      <br />
      On a Mac, drop an app on the window or on the icon in the Dock to see everything that belongs to it.
    </td>
    <td width="33%" valign="top">
      <img src="site/public/assets/site/linux.webp" alt="" width="100%" />
      <strong>Your package manager does the work</strong>
      <br />
      On Linux it uses the commands of your distribution, and won't remove a package your system needs.
    </td>
    <td width="33%" valign="top">
      <img src="site/public/assets/site/several.webp" alt="" width="100%" />
      <strong>Several at once</strong>
      <br />
      Tick all you want gone. They are removed one after another, without questions where their uninstallers allow it.
    </td>
  </tr>
  <tr>
    <td width="33%" valign="top">
      <img src="site/public/assets/site/problems.webp" alt="" width="100%" />
      <strong>Broken uninstallers</strong>
      <br />
      If a Windows program's own uninstaller fails, OddUninstaller can remove the program without it.
    </td>
    <td width="33%" valign="top">
      <img src="site/public/assets/site/leftovers.webp" alt="" width="100%" />
      <strong>It tells you why</strong>
      <br />
      Folders, settings, registry keys, services, tasks, startup entries, and shortcuts. Each comes with the reason why it belongs to the app.
    </td>
    <td width="33%" valign="top">
      <img src="site/public/assets/site/unsure.webp" alt="" width="100%" />
      <strong>Only what is certain is ticked</strong>
      <br />
      What only looks like it belongs to the app is shown too, but it stays unless you tick it.
    </td>
  </tr>
  <tr>
    <td width="33%" valign="top">
      <img src="site/public/assets/site/gone.webp" alt="" width="100%" />
      <strong>Also for apps that are gone</strong>
      <br />
      Deleted an app by hand? It finds the shortcuts, startup entries, and settings that are still there.
    </td>
    <td width="33%" valign="top">
      <img src="site/public/assets/site/done.webp" alt="" width="100%" />
      <strong>Changed your mind?</strong>
      <br />
      One click puts the leftovers back where they were. The history can do it later, too.
    </td>
    <td width="33%" valign="top">
      <img src="site/public/assets/site/commands.webp" alt="" width="100%" />
      <strong>Works in a terminal</strong>
      <br />
      Everything the window does has a command. Results can be JSON for your scripts.
    </td>
  </tr>
</table>

## How fast it is

| Finding what belongs to Notepad++ | Time |
|---|---|
| OddUninstaller 0.1.0 | 1.4 s |
| Bulk Crap Uninstaller 6.3 | 30.7 s |

Bulk Crap Uninstaller does more in that time. It also searches all drives for programs that have no uninstaller. Measured on December 25, 2026, on a clean GitHub machine with 4 processors, Windows Server 2025, and 62 apps. The middle of 7 runs. [How to repeat it](docs-internal/SPEED.md)

## What it never removes

It would rather leave something behind than remove too much. What belongs to the system, to you, or to another app stays. The engine itself refuses it.

## In the terminal too

Everything the window does, a script can do as well. The command is `odduninstaller`, and it works in every new terminal.

See what belongs to an app, and why:

```bash
odduninstaller leftovers Inkwell
```

Remove two apps, with their leftovers:

```bash
odduninstaller remove Inkwell 'Kiln Editor'
```

Clean up after apps that are gone already:

```bash
odduninstaller clean
```

Only look at what would happen:

```bash
odduninstaller remove Inkwell --dry-run
```

Put back what was removed last:

```bash
odduninstaller undo
```

Everything that is installed, the largest first, for your scripts:

```bash
odduninstaller list --sizes --sort size --json
```

It asks before it removes anything, unless you add `--yes`. [All commands](docs/COMMANDS.md), and [what the window does beside them](docs/FEATURES.md).

## Build from source

You need the [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0) and [Rust](https://rustup.rs).

```bash
git clone --recurse-submodules https://github.com/jasperdevs/odd-uninstaller
cd odd-uninstaller
dotnet run --project src/OddUninstaller            # Windows
dotnet run --project src/OddUninstaller.Desktop    # Linux and macOS
dotnet test src/OddUninstaller.Tests
```

All three come from the same code, and the windows share their look with [OddSnap](https://github.com/jasperdevs/odd-snap). [ARCHITECTURE.md](docs-internal/ARCHITECTURE.md) explains how that works.

## Help

Ask in the [Discord](https://discord.gg/SbqR2C2wBC). It is one server for all apps. A bug goes to the [Issues](https://github.com/jasperdevs/odd-uninstaller/issues/new/choose), so that it doesn't get lost.

## Contributing

Pull requests are welcome. For a larger change, please open an issue first. Donations help keep OddUninstaller free.

<p>
  <a href="https://github.com/jasperdevs/odd-uninstaller/issues/new/choose"><img src="assets/readme/report.png" alt="Report a problem" height="48" /></a>
  &nbsp;
  <a href="https://ko-fi.com/T6T71X9ZAM"><img src="assets/readme/kofi.png" alt="Donate on Ko-fi" height="48" /></a>
  &nbsp;
  <a href="https://www.paypal.com/paypalme/9KGFX"><img src="assets/readme/paypal.png" alt="Donate with PayPal" height="48" /></a>
</p>

## License

[GNU General Public License, version 3](LICENSE). What others made is in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
