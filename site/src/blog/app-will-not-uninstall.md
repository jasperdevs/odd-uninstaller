---
title: What to do when an app won't uninstall
description: The app is still running, its uninstaller is missing, or an installer is broken. What to try on Windows, Mac, and Linux, safest first.
date: 2026-12-25
order: 5
group: Guides
picture: problems
---
Close the app completely, restart the computer, and uninstall it again. Often a part of the app was simply still running.

If it still won't go, work down this list. The safest steps come first.

## Windows: the app is still running

Closing the window isn't always enough. Look for its icon next to the clock and quit it there. Then press [[Ctrl+Shift+Esc]] to open Task Manager, find the app, and choose **End task**. What you haven't saved is lost, so save first.

## Windows: the uninstaller is missing or broken

This happens when somebody deleted the program's folder by hand, or when an update was cut off. Try these in order:

1. **Try the other list.** If Settings fails, open Control Panel, then **Programs and Features**, and uninstall from there.
2. **Repair it.** In **Installed apps**, click the three dots and open **Advanced options**. Choose **Repair** if it's there. In Programs and Features, right-click the program and look for **Repair** or **Change**.
3. **Install it again, then uninstall it.** Get the same version from the maker's site and install it to the same folder. That often puts the missing uninstaller back. Copy your data from the app first, because an installer may replace it.
4. **Ask the maker for a removal tool.** Antivirus programs and drivers often have one. Use it, and don't force those out by hand.

**Reset**, next to Repair, starts the app over. Expect to lose its settings.

## Windows: an MSI package is broken

Many programs use Windows Installer, whose files end in `.msi`. If the message says that the installation source or package can't be found, Windows has lost the file it needs to uninstall.

If you have the original `.msi` file of the same version, open Terminal and run `msiexec.exe /x "C:\path\to\app.msi"`, with the real path.

Microsoft also has the **Program Install and Uninstall troubleshooter**. It repairs broken registry entries that block an uninstall. Know this before you use it:

- As of December 2026, Microsoft's page still offers the download, but only in its part about Windows 10. The part about Windows 11 doesn't mention it.
- Microsoft is retiring its older troubleshooters on Windows 11. That plan doesn't name this one, so we can't say how long it will work.
- In Microsoft's forum, one person said it worked on Windows 11. Another had to use System Restore afterward.

So on Windows 11, make a restore point first. Search for **Create a restore point** in Start, and click **Create...**. System protection may be off, and then you have to turn it on.

## Windows: remove it by force

This is the last step: leaving out the uninstaller and deleting the files and entries. The risk is taking something that another program needs.

[OddUninstaller](/downloads/) can do this part for you. It's our own app, free and open source, and still new.

![An app that is still installed, with the choice to try again or remove it anyway](problems)

1. Find the app and press **Remove**. It asks to close the app if it's running, then starts the normal uninstaller.
2. If that fails, press **Try again**, or **Remove it anyway** to leave the uninstaller out.
3. Look through its folder, registry keys, services, and startup entries. Each one has a reason. Only what is certain is selected.
4. Press **Remove**.

Files go to the Recycle Bin and registry keys to a backup, so the history can put them back. It refuses what belongs to Windows or to another app.

## Mac

- **"The app is in use."** Press [[Option+Cmd+Esc]], select the app, and click **Force Quit**. Unsaved work may be lost. Then drag it to the Trash again.
- **It's still in use.** Restart. If that doesn't help, [start up in safe mode](https://support.apple.com/en-us/116946) and delete it there.
- **It comes back or keeps running.** Look for the maker's own uninstaller, and check **Login Items & Extensions** in System Settings.

The leftovers are covered in [how to uninstall apps completely on a Mac](/blog/uninstall-apps-completely-mac/).

## Linux

- **Other packages need it.** Read the list. If your desktop is in it, keep the app. Don't force it.
- **An installation was cut off.** On Debian and Ubuntu, run `sudo dpkg --configure -a`, then `sudo apt-get --fix-broken install`. Read what it wants to remove before you agree.
- **A Flatpak is still running.** `flatpak ps` shows it, and `flatpak kill` with its name ends it. Unsaved work is lost.
- **A Flatpak is damaged.** Run `sudo flatpak repair`, or `flatpak repair --user` if you installed it only for yourself.

All the normal commands are in [how to remove apps on Linux](/blog/remove-apps-linux/).

## Questions

### Can I just delete the program's folder?

Not as the first step. The uninstaller is often in that folder, and the entry in the list stays. Settings, services, and shortcuts stay too.

### The app is gone but still in the list. What now?

Try to uninstall it once more. Some uninstallers notice that the files are missing and remove the entry. If not, install the app again and uninstall it, or remove it by force as above.

### Could it be malware?

If you never installed it and it won't go away, scan your PC with Windows Security before you do anything else. Remove the app after that.

## Sources

- [Fix problems that block programs from being installed or removed, Microsoft](https://support.microsoft.com/en-us/topic/fix-problems-that-block-programs-from-being-installed-or-removed-cca7d1b6-65a9-3d98-426b-e9f927e1eb4d)
- [The end of older troubleshooters, Microsoft](https://support.microsoft.com/en-us/windows/deprecation-of-microsoft-support-diagnostic-tool-msdt-and-msdt-troubleshooters-0c5ac9a2-1600-4539-b9d0-069e71f9040a)
- [The troubleshooter on Windows 11, Microsoft Q&A](https://learn.microsoft.com/en-us/answers/questions/4131184/is-there-a-program-install-and-uninstall-troublesh)
- [Repair apps and programs, Microsoft](https://support.microsoft.com/en-us/windows/repair-apps-and-programs-in-windows-e90eefe4-d0a2-7c1b-dd59-949a9030f317)
- [msiexec](https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/msiexec) and [missing installer files](https://learn.microsoft.com/en-us/troubleshoot/windows-client/application-management/missing-windows-installer-cache), Microsoft
- [System Protection, Microsoft](https://support.microsoft.com/en-us/windows/experience/backup-recovery/system-protection)
- [Delete or uninstall apps](https://support.apple.com/en-us/102610) and [force an app to quit](https://support.apple.com/en-us/102586), Apple
- [dpkg](https://manpages.debian.org/trixie/dpkg/dpkg.1.en.html) and [apt-get](https://manpages.debian.org/trixie/apt/apt-get.8.en.html), Debian
- [Debugging](https://docs.flatpak.org/en/latest/debugging.html) and [command reference](https://docs.flatpak.org/en/latest/flatpak-command-reference.html), Flatpak
