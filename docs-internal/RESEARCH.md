# Research

What was studied before OddUninstaller was built, and what it decided. Written 2026-12-24.
Items marked *(not checked)* come from general knowledge and were not confirmed against a primary source.

## 1. Why OddSnap works

From reading its code, README, changelog and website:

- **One job.** Everything in it serves taking and using a capture. Nothing is there to be sold.
- **No account, no ads, nothing leaves the computer** unless you send it.
- **Small and instant.** 19 MB, about 35 MB idle, ready in 0.1 s, and the README says so with numbers.
- **It looks like the system.** Windows 11 controls on Windows, Apple's own controls on a Mac, GNOME style on Linux, from one set of windows (`ARCHITECTURE.md`, section 1). No brand color in the window: the accent is the user's.
- **One obvious first action**, and sensible defaults so that Settings is optional.
- **Plain words.** Short sentences, no jargon, problems said as they are ("One row and one column of pixels were missing").
- **Honest numbers.** Claims are measured, and the changelog says what was tested.
- **Restraint as a rule**, written down: one size table (`Sizes`), one palette (`Theme`), no gradients, no decoration.

For an uninstaller the same things mean: the list is the app, removing is the one action, nothing is called a
"problem" to scare anyone, and nothing is deleted that can't be put back.

## 2. The competition

| App | System | Liked for | Complaints |
|---|---|---|---|
| [Bulk Crap Uninstaller](https://github.com/Klocman/Bulk-Crap-Uninstaller) | Windows | Open source, thorough, registry backup, bulk and quiet removal, rates each leftover | Dense, intimidating window. Leftover false positives are still reported ([issues](https://github.com/Klocman/Bulk-Crap-Uninstaller/issues)). "Very good" still needs judgement |
| [Revo](https://www.techradar.com/reviews/revo-uninstaller-free) | Windows | Finds the most leftovers in forum tests ([MalwareTips](https://malwaretips.com/threads/uninstaller-clean-up-comparison-free-edition.100666/post-898669)), three scan levels | The deepest level is documented as raising false positives. Best features are in the paid version *(not checked)* |
| IObit Uninstaller | Windows | Features | Bundled offers, pop-ups even when paid, flagged as unwanted by some antivirus ([Trustpilot](https://ca.trustpilot.com/review/www.iobit.com?page=3), [PortableApps](https://portableapps.com/node/62515)) |
| Geek Uninstaller | Windows | Tiny, portable, fast | Several at once is paid, shallow leftover search ([TechSpot](https://techspot.com/article/3153-windows-uninstallers)) |
| HiBit Uninstaller | Windows | Free and full of features | Dense. Still leaves things in tests |
| Settings, `winget uninstall` | Windows | Built in | Only runs the app's uninstaller. No leftover search. `winget list` has no machine-readable output ([#3051](https://github.com/microsoft/winget-cli/issues/3051)) |
| AppCleaner | Mac | Drag an app on it, done | Closed source. Said to miss helpers and group containers (competitor blogs only) |
| [Pearcleaner](https://github.com/alienator88/Pearcleaner) | Mac | Open source, many locations | Matches by name too: a review cites `operations.pdf` flagged for Opera ([Nektony](https://nektony.com/reviews/pearcleaner-vs-app-cleaner-uninstaller), a competitor). Its location list has no protected paths. Reported on hold since October 2026 |
| `brew uninstall --zap` | Mac | Leftover lists written and reviewed by people ([Cask Cookbook](https://docs.brew.sh/Cask-Cookbook)) | Command line only. Docs warn it may remove shared things |
| GNOME Software, `apt`, `flatpak`, `snap`, [Gear Lever](https://github.com/mijorus/gearlever) | Linux | Each does its own format well | Nothing shows all formats in one list, and nothing shows what stays in the home folder |

### What went wrong elsewhere

These are the cases the engine is designed against.

- **Deleting a whole folder that was not only the app's.** [Myth II](https://www.gamespot.com/articles/myth-ii-total-recall/1100-2465957/) wiped the drive when installed to its root. [Minecraft Dungeons](https://www.tomshardware.com/news/minecraft-dungeons-bug-could-wipe-data-during-uninstall) did the same to a games drive in 2020. [Firefox bug 233625](https://bugzilla.mozilla.org/show_bug.cgi?id=233625): the rule should be never to touch files you did not install.
- **Empty variables.** [Steam for Linux](https://www.theregister.com/2015/01/17/scary_code_of_the_week_steam_cleans_linux_pcs) ran `rm -rf "$STEAMROOT/"*` with nothing in the variable.
- **Following links.** [Tomcat's uninstaller](https://bz.apache.org/bugzilla/show_bug.cgi?id=59031) followed a symlink and deleted what it pointed to. [Blender](https://developer.blender.org/T99766) emptied junctioned add-on folders. Windows junctions are [not reported as symlinks](https://bugreports.qt-project.org/browse/QTBUG-45344), so both have to be checked.
- **Registry cleaning.** Microsoft [does not support it](https://support.microsoft.com/kb/2563254).

### Every good one must have

- One complete list with size, date and publisher, search and sorting.
- The app's own uninstaller first, then a leftover search.
- A reason and a rating for each leftover, and only the safe ones ticked.
- Several at once, and waiting until an uninstaller and the programs it starts have really finished ([job objects](https://devblogs.microsoft.com/oldnewthing/20130405-00/?p=4743)).
- System apps and essential packages that can't be removed by accident.

### What they all get wrong

- Matching by a piece of the name, and not saying why something matched.
- Shared and vendor folders are a warning, not a refusal.
- No real undo. A restore point or a `.reg` file does not bring files back.
- Windows that are dense, or that sell something.
- One system only. Linux has no single list at all.

### What would make someone switch

- The same calm app on all three systems.
- An undo that works: files from the Recycle Bin or Trash, registry keys from a backup, from a history.
- Reasons in plain words, and careful defaults.
- Using what the system already knows (Homebrew's lists, the package managers) instead of guessing.
- Finding the big and forgotten apps: size and last use.
- Nothing paid, nothing bundled.

## 3. What this changed in the first version

- **winget is not a separate list.** What winget installs is a normal program or a Store app, and both are listed already. Its text output can't be read reliably, so OddUninstaller does not call it.
- **Portable apps are not guessed.** Nothing registers them, so scanning for them means guessing which folders are apps. You drop a program or its folder on the window instead, on every system.
- **Leftover rating follows evidence, not names.** "Sure" needs something that points at the app itself: a shortcut or startup entry that opens a program in its folder, its own registry entry, its bundle or Flatpak id, a Homebrew list, or a folder named exactly like a distinctive app name that no other installed app could claim. A name that only resembles it is "Likely" and not ticked. A vendor folder is never offered unless it is empty.
- **Refusals are in the engine**, not in the window: drive roots, known folders, the user's documents, system folders, shared names, and anything another installed app lives in can't be removed whatever asks for it. Links are removed as links and never entered.
- **Homebrew's zap lists are used** for apps it installed, as the strongest evidence there is on a Mac.
- **Linux asks the package manager what would happen** before removing, refuses when that includes a package the system needs, and keeps its own list of those in addition to the distribution's.
- **No tray icon, no shortcut, no first-start wizard.** OddSnap needs them because it waits in the background. An uninstaller is opened, used and closed.
- **Last use** comes from Windows' own record of started programs and from Spotlight on a Mac. Linux does not record it, so the column is empty there.

## 4. Name

A search for "OddUninstaller" and "Odd Uninstaller" found no existing app. App stores, domains and trademarks were not checked.
