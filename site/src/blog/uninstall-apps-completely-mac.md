---
title: How to uninstall apps completely on a Mac
description: When dragging an app to the Trash is enough, which Library folders keep its leftovers, and how to remove Homebrew apps and login items.
date: 2026-12-25
order: 3
group: Guides
picture: mac
---
Quit the app, open **Applications** in Finder, and drag the app to the Trash. If it came with its own uninstaller, use that instead.

That only removes the app itself. Its settings and caches stay in your Library folder.

## Uninstaller or Trash?

Look in the app's folder first. If there's something called **Uninstall** or **Uninstaller** next to it, open that. Apple calls this the best way, because it can also take login items, extensions, and other data along. Some apps have the option in their own menu or settings.

If there is none:

1. Quit the app.
2. In Finder, open **Applications**. Some apps are in the Applications folder inside your home folder instead.
3. Drag the app to the Trash, or select it and choose **File**, then **Move to Trash**.
4. Enter an administrator's name and password if your Mac asks.

Wait before you empty the Trash. Until then, you can still put the app back.

**Two things to know first.** Deleting an app doesn't cancel a subscription you bought in it. And your documents stay, but you may need the app to open them. Export them to a common format before you remove it.

Apps that macOS needs, such as Mail and Music, can't be deleted.

## Where apps leave things

Your Library folder is hidden. In Finder, open the **Go** menu, hold [[Option]], and choose **Library**. Then look in these folders:

| Folder in Library | What is in it |
|---|---|
| Application Support | Data the app made for you |
| Caches | Files the app can make again |
| Preferences | Settings |
| Containers | All data of apps that run in a sandbox |
| Logs | Notes about what the app did |
| LaunchAgents | Small files that start something in the background |

The names are often not the app's name but its identifier, such as `com.example.MyApp`. Search for the maker's name too.

**Look before you delete.** Application Support and Containers can hold real work: notes, mail, saved games, or a whole photo library. If you're not sure, copy the folder somewhere else first. Move things to the Trash, and don't empty it for a while.

Leave these alone:

- **Group Containers**, unless you're sure. Several apps of the same maker can share one.
- **Keychains.** Your passwords are in there.
- **Mobile Documents.** That's iCloud Drive. What you delete there is deleted on your other devices too.
- **Anything that begins with `com.apple`.**

## Apps from Homebrew

If you installed an app with Homebrew, remove it with Homebrew as well. `brew list --cask` shows which ones those are.

| What you want | Command |
|---|---|
| See what would happen | `brew uninstall --dry-run firefox` |
| Remove the app | `brew uninstall firefox` |
| Remove its settings and data too | `brew uninstall --zap firefox` |

Be careful with `--zap`. It removes preferences and caches, and Homebrew warns that it may remove files that other apps share. For a browser, that can include your bookmarks. Back up what you want to keep first.

## Login items

An app can be gone while its entry in the startup list is still there.

1. Open **System Settings**, then **General**, then **Login Items & Extensions**.
2. Under **Open at Login**, select the app and click the remove button below the list.
3. Look at **App Background Activity** too, and turn off what you no longer need.

A yellow triangle means that the item was moved or deleted, so it won't open anymore.

## See what is left with OddUninstaller

[OddUninstaller](/downloads/) looks through these folders for you. It's our own app, free and open source, and still new. It lists both Applications folders and what Homebrew installed.

1. Find the app and press **Remove**.
2. Look through what belongs to it. Each line has a reason, such as "It has the identifier of the app, which no other app has." Only what is certain is selected.
3. Press **Remove** again.

![OddUninstaller on a Mac](mac)

Files go to the Trash, and the history can put them back while they're still there. Homebrew apps are removed by Homebrew, so those you'd have to install again.

One limit: it doesn't run an uninstaller that a maker put next to the app. If there is one, use that first.

![The history, from where removed things can be put back](history)

## Questions

### Is dragging an app to the Trash enough?

For most apps, yes. What stays behind is usually settings and caches, and nothing uses them. If you install the app again, it may even find your old settings.

### Why does my Mac say the app is in use?

It's still open, or a part of it runs in the background. Quit it and try again. If that doesn't help, restart. More in [when an app won't uninstall](/blog/app-will-not-uninstall/).

### Can I delete the whole Caches folder?

Better not. Only remove the folder of the app you uninstalled. Other apps would have to make theirs again.

## Sources

- [Delete or uninstall apps on Mac, Apple](https://support.apple.com/en-us/102610)
- [Go directly to a specific folder on Mac, Apple](https://support.apple.com/guide/mac-help/go-directly-to-a-specific-folder-on-mac-mchlp1236/mac)
- [Change Login Items & Extensions settings on Mac, Apple](https://support.apple.com/guide/mac-help/change-login-items-extensions-settings-mtusr003/mac)
- [macOS Library directory details, Apple](https://developer.apple.com/library/archive/documentation/FileManagement/Conceptual/FileSystemProgrammingGuide/MacOSXDirectories/MacOSXDirectories.html)
- [The brew manual, Homebrew](https://docs.brew.sh/Manpage)
- [What zap removes, Homebrew](https://docs.brew.sh/Cask-Cookbook)
