---
title: How to remove apps on Linux, with their leftovers
description: Remove apps with apt, dnf, pacman, zypper, Flatpak, or Snap, delete an AppImage, and find the settings that stay in your home folder.
date: 2026-12-25
order: 4
group: Guides
picture: linux
---
Open your software manager, find the app, and press the button that removes it. In a terminal on Ubuntu, Debian, or Mint, it's `sudo apt remove` and the name of the package.

Use the same way to remove an app that you used to install it. apt doesn't know about Flatpaks, and Flatpak doesn't know about snaps.

## Packages of your distribution

| System | Remove | Remove more |
|---|---|---|
| Debian, Ubuntu, Mint | `sudo apt remove NAME` | `sudo apt purge NAME` |
| Fedora | `sudo dnf remove NAME` | |
| Arch | `sudo pacman -R NAME` | `sudo pacman -Rns NAME` |
| openSUSE | `sudo zypper remove NAME` | `sudo zypper rm --clean-deps NAME` |

"More" isn't the same everywhere:

- **apt purge** also deletes the settings for the whole computer. It works even after you removed the package. It doesn't touch your home folder.
- **pacman -Rns** also removes packages that came with the app and that nothing else needs. It keeps no copy of changed settings files either.
- **zypper rm --clean-deps** removes packages that are no longer needed. On Fedora, dnf does that by itself.

On Debian and Ubuntu, `sudo apt autoremove` clears out packages that nothing needs anymore. Read its list before you agree.

## Read the list before you press yes

With apt and dnf, removing one package also removes the ones that need it. You see the list first. If your desktop or half the system is in it, answer no.

- To only see what would happen, use `apt-get -s remove NAME`, `pacman -Rp NAME`, or `zypper remove --dry-run NAME`. None of them changes anything.
- **Never force it.** Options such as `--allow-remove-essential` for apt and `-Rdd` for pacman switch the safety checks off. The apt manual says that its option can destroy your system.

## Flatpak

Run `flatpak list --app` to see the names. Then:

- `flatpak uninstall org.gimp.GIMP` removes the app and keeps its data.
- `flatpak uninstall --delete-data org.gimp.GIMP` removes its data in `~/.var/app` too. That can include saved files, and they don't go to the Trash.
- `flatpak uninstall --unused` removes shared parts that no app needs anymore.

## Snap

Run `snap list` to see the names. `sudo snap remove NAME` removes the app and its data, but keeps a copy of the data for 31 days first. `snap saved` lists those copies.

With `sudo snap remove --purge NAME`, no copy is made. Only use it when you're sure that you don't need anything.

## AppImage

An AppImage is one file, and it isn't really installed. Delete the file, and the app is gone. If you used AppImageLauncher to add it to your menu, remove it with that, so that the menu entry goes too. Settings stay in your home folder, just as with other apps.

## What stays in your home folder

Package managers leave your own files alone, so the settings are still there if you install the app again.

| Folder | What is in it |
|---|---|
| `~/.config` | Settings |
| `~/.local/share` | Data, such as profiles or saves |
| `~/.cache` | Files the app can make again |
| `~/.local/state` | History and similar |

These folders are hidden. In GNOME's file manager, press [[Ctrl+H]] to see them.

Look for the name of the app, and look inside before you delete. `~/.local/share` can hold real work or saved games. Move the folder to the Trash instead of using `rm`, which can't be undone.

## One list for all of it: OddUninstaller

[OddUninstaller](/downloads/) puts the packages of your distribution, Flatpaks, snaps, and AppImages in one list. It's our own app, free and open source, and still new.

![OddUninstaller on Linux, with apps from different sources in one list](linux)

1. Find the app and press **Remove**. If other packages need it, it tells you.
2. Look through what is left in your home folder. Each line has a reason, and only what is certain is selected.
3. Press **Remove** again. Folders go to the Trash.

It refuses when your system would lose something it needs. The history can put back what went to the Trash, but not the package itself, and not what `apt purge` deleted.

## Questions

### What is the difference between remove and purge?

Both remove the app. `purge` also deletes its settings in system folders such as `/etc`. Neither one deletes the settings in your home folder.

### I don't know the name of the package. How do I find it?

On Debian and Ubuntu, use `apt list --installed`. On Arch, use `pacman -Qe`. Both can be long. Your software manager is often quicker.

### Can I get the data of a removed snap back?

Yes, within 31 days and if you didn't use `--purge`. Run `snap saved` to find the number of the copy, then `sudo snap restore` and that number. It replaces the data that is there now.

### It says the app can't be removed. What now?

Something else needs it, or an earlier installation was cut off. See [when an app won't uninstall](/blog/app-will-not-uninstall/).

## Sources

- [apt](https://manpages.debian.org/trixie/apt/apt.8.en.html) and [apt-get](https://manpages.debian.org/trixie/apt/apt-get.8.en.html), Debian
- [The remove command of dnf](https://dnf5.readthedocs.io/en/latest/commands/remove.8.html), [its settings](https://dnf5.readthedocs.io/en/latest/dnf5.conf.5.html), and [the older manual](https://dnf.readthedocs.io/en/latest/command_ref.html), DNF
- [pacman, Arch Linux](https://man.archlinux.org/man/pacman.8.en)
- [Managing software with command line tools, openSUSE](https://doc.opensuse.org/documentation/leap/reference/html/book-reference/cha-sw-cl.html)
- [Using Flatpak](https://docs.flatpak.org/en/latest/using-flatpak.html) and [its command reference](https://docs.flatpak.org/en/latest/flatpak-command-reference.html), Flatpak
- [Get started](https://snapcraft.io/docs/tutorials/get-started/) and [data snapshots](https://snapcraft.io/docs/how-to-guides/manage-snaps/create-data-snapshots/), Snap
- [Running AppImages](https://docs.appimage.org/user-guide/run-appimages.html) and [where they keep data](https://docs.appimage.org/user-guide/portable-mode.html), AppImage
- [Base directory specification, freedesktop.org](https://specifications.freedesktop.org/basedir/latest/)
- [Hidden files, GNOME](https://help.gnome.org/users/gnome-help/stable/files-hidden.html)
