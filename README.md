<p align="center">
  <img src="assets/readme/banner.webp" alt="OddUninstaller, a free uninstaller for Windows, Mac, and Linux" width="100%" />
</p>

<p align="center">
  Removes apps, and what they leave behind.
  <br />
  Free and open source. No account, no ads.
</p>

<p align="center">
  <a href="https://jasperdevs.github.io/odd-uninstaller/"><img src="assets/readme/website.png" alt="Website" height="48" /></a>
</p>

**It is coming.** The first version is being tested, so there is no download yet.

<p align="center">
  <img src="site/public/assets/site/all-three.webp" alt="OddUninstaller on Windows, Mac, and Linux" width="100%" />
</p>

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
      <img src="site/public/assets/site/mac.webp" alt="" width="100%" />
      <strong>Drag an app onto it</strong>
      <br />
      On a Mac, drop an app on the window to see everything that belongs to it.
    </td>
  </tr>
  <tr>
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
    <td width="33%" valign="top">
      <img src="site/public/assets/site/problems.webp" alt="" width="100%" />
      <strong>Broken uninstallers</strong>
      <br />
      If a Windows program's own uninstaller fails, OddUninstaller can remove the program without it.
    </td>
  </tr>
  <tr>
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
    <td width="33%" valign="top">
      <img src="site/public/assets/site/done.webp" alt="" width="100%" />
      <strong>Changed your mind?</strong>
      <br />
      One click puts the leftovers back where they were.
    </td>
  </tr>
  <tr>
    <td width="33%" valign="top">
      <img src="site/public/assets/site/history.webp" alt="" width="100%" />
      <strong>A history of what you removed</strong>
      <br />
      Files are in the Recycle Bin or Trash, and registry keys in a backup. Put them back later, too.
    </td>
    <td width="33%" valign="top">
      <img src="site/public/assets/site/settings.webp" alt="" width="100%" />
      <strong>Few settings</strong>
      <br />
      Quiet uninstallers, the size of the interface, animations, and updates. That's all.
    </td>
    <td width="33%" valign="top">
      <img src="site/public/assets/site/commands.webp" alt="" width="100%" />
      <strong>Works in a terminal</strong>
      <br />
      List, remove, look for leftovers, and undo with commands. Lists can be JSON for your scripts.
    </td>
  </tr>
</table>

It would rather leave something behind than remove too much. What belongs to the system, to you, or to another app is refused by the engine itself, not only by the window.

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
