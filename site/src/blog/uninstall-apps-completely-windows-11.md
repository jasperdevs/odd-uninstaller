---
title: How to uninstall apps completely on Windows 11
description: Remove a program or Store app on Windows 11, find the folders and registry keys it left behind, and know which ones to leave alone.
date: 2026-12-25
order: 2
group: Guides
picture: apps
---
Open **Settings**, then **Apps**, then **Installed apps**. Find the app, click the three dots next to it, and choose **Uninstall**.

For most apps, that's all you need. Some leave settings, caches, or an empty folder behind. That's rarely a problem, but you can clear it out by hand.

## Uninstall the app first

Always start with the app's own uninstaller. It knows what it installed. Deleting its folder first often breaks the uninstaller.

| Where | What to do |
|---|---|
| Settings | **Apps**, **Installed apps**, the three dots, **Uninstall** |
| Start menu | Right-click the app, then **Uninstall** |
| Control Panel | **Programs**, **Programs and Features**, right-click the program, **Uninstall** |
| Terminal | `winget uninstall` and the name of the app |

Try Control Panel when Settings can't remove a program. Some apps are part of Windows and can't be uninstalled at all.

For winget, run `winget list` first to see the exact names. Then put the name in quotes, like this: `winget uninstall "App name"`. It also works for apps you didn't install with winget. If the name fits several apps, it asks you to be more exact.

## Store apps clean up after themselves

Apps from the Microsoft Store keep their settings in a place that Windows manages. When you uninstall the app, Windows removes that data too.

So if you made something in the app, export or save it somewhere else first.

## Where other programs leave things

Restart your PC, then look in these places for a folder with the name of the app or its maker. Paste the path into the address bar of File Explorer.

| Place | What is in it |
|---|---|
| `C:\Program Files` and `C:\Program Files (x86)` | The program itself |
| `%ProgramData%` | Data for everyone who uses the PC |
| `%AppData%` | Your settings |
| `%LocalAppData%` | Caches and larger files |
| `%UserProfile%\AppData\LocalLow` | Data of some games and other apps |

Look inside before you delete. Games may keep saves there, and other apps keep profiles, notes, or mail. If you want any of it, copy it to another folder first. Then delete the app's folder normally, so that it goes to the Recycle Bin, and leave it there for a week or two.

Programs also keep settings in the registry, mostly under `HKEY_CURRENT_USER\Software` and `HKEY_LOCAL_MACHINE\Software`. You can leave them there. If you do want to remove a key, select it in Registry Editor and choose **File**, then **Export** first. The file you get can bring it back.

## What not to delete

- **`C:\Windows\Installer`.** It can be large, but Windows needs its files to update and uninstall programs. Microsoft says not to delete it.
- **Folders of a maker whose other apps you still use.** Only take the folder of the one app inside.
- **Shared folders**, such as `Common Files`, `Package Cache`, and anything called Microsoft or Windows.
- **Anything you don't recognize.** A strange name isn't proof that it's a leftover.

## You don't need a registry cleaner

Registry cleaners promise a faster PC. Microsoft's support policy was clear about them: "Microsoft does not support the use of registry cleaners." It warned that a wrong change can mean you have to install Windows again.

A few forgotten keys take up almost no space. A wrongly deleted one can stop another program from working.

## See what is left with OddUninstaller

Looking through five folders for every app gets old. [OddUninstaller](/downloads/) does it for you. It's our own app, free and open source, and still new.

1. Find the app in the list and press **Remove**. Its own uninstaller runs first.
2. Look through what it left. Each line says why it belongs to the app, and only what is certain is selected.
3. Press **Remove** again.

![Leftovers of a removed app, each with the reason why it belongs to the app](leftovers)

Folders go to the Recycle Bin, and registry keys to a backup. You can put them back from the history, as long as the Recycle Bin still has the files. The program itself doesn't come back that way. You'd have to install it again.

## Questions

### Does uninstalling an app delete my documents?

Usually not the files you saved in Documents or on the desktop. What the app keeps in its own folders can be deleted, and with Store apps it always is. Save a copy of what matters first.

### Do leftovers slow down my PC?

A folder that nothing opens doesn't slow anything down. It only takes space. It's different when the app left something that still starts with Windows.

### What if the app refuses to uninstall?

Close it, restart, and try once more. If that doesn't help, see [what to do when an app won't uninstall](/blog/app-will-not-uninstall/).

## Sources

- [Uninstall or remove apps and programs in Windows, Microsoft](https://support.microsoft.com/en-us/windows/uninstall-or-remove-apps-and-programs-in-windows-4b55f974-2cc6-2d2b-d092-5905080eaf98)
- [The uninstall command of winget, Microsoft](https://learn.microsoft.com/en-us/windows/package-manager/winget/uninstall)
- [Store and retrieve settings and other app data, Microsoft](https://learn.microsoft.com/en-us/windows/apps/develop/data/store-and-retrieve-app-data)
- [Known folders and their paths, Microsoft](https://learn.microsoft.com/en-us/windows/win32/shell/knownfolderid)
- [Back up and restore the registry, Microsoft](https://support.microsoft.com/en-us/windows/how-to-back-up-and-restore-the-registry-in-windows-855140ad-e318-2a13-2829-d428a2ab0692)
- [Missing Windows Installer cache files, Microsoft](https://learn.microsoft.com/en-us/troubleshoot/windows-client/application-management/missing-windows-installer-cache)
- [Microsoft's policy on registry cleaners, quoted in Microsoft Q&A](https://learn.microsoft.com/en-us/answers/questions/3252962/registry-cleaning), because the original link now leads to a general help page
