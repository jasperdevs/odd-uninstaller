# What people do with the best uninstallers, and whether ours does it as easily

Read in December 2026 from the pages of the makers and the open wishes of their users:
[Revo Uninstaller](https://www.revouninstaller.com/products/revo-uninstaller-free/) (Free and Pro),
[Bulk Crap Uninstaller](https://github.com/BCUninstaller/Bulk-Crap-Uninstaller) (README and issues by reactions),
[Geek Uninstaller](https://geekuninstaller.com/),
and for the Mac [Pearcleaner](https://github.com/alienator88/Pearcleaner) and [AppCleaner](https://freemacsoft.net/appcleaner/).
None of them was installed here, so how well they do it is what they say themselves. Not read: the manual of Bulk Crap
Uninstaller and the page of Geek Pro. Which cells of Revo's table are only in Pro is not certain, because the page draws
them as pictures.

## What people do weekly

| Job | The best other one | OddUninstaller | Where |
| --- | --- | --- | --- |
| Remove an app and what it leaves behind | Revo, Geek, AppCleaner | Yes. Each leftover says why it belongs to the app | `Remove` in the list |
| See what would go before anything goes | AppCleaner, Pearcleaner | Yes, and nothing is changed by looking | `Show details` |
| Remove several at once | Bulk Crap Uninstaller, free. Revo in Pro | Yes, one after another, with one question at the start | Tick them, Ctrl+A, Shift and a click |
| Remove an app whose uninstaller is broken or gone | Geek, free. Revo in Pro | Yes. A missing one is noticed, and its files are shown right away | By itself, or in the menu of the app |
| Clean up after apps that are gone already | Bulk Crap Uninstaller, Pearcleaner | Yes, all of them or one by its name | `Leftovers` |
| Put back what was removed | Revo in Pro, with a restore point. Pearcleaner | Yes, each file and setting, also weeks later | `Put it back`, `Put leftovers back`, `History` |
| Find a big or forgotten app | All sort by size. Few know when an app was used | Yes, by size, date and last use | `Sort by` |
| Find an app by typing | Geek | Yes | The field at the top left |
| Remove Store apps | Revo, Geek, Bulk Crap Uninstaller | Yes, in the same list | The same `Remove` |
| Look an app up online, open its folder | Geek, Revo | Yes | The menu of the app |
| Change or repair an app | Revo, Geek | Yes, when its maker allows it | The menu of the app |
| Save the list | Geek, Bulk Crap Uninstaller, Pearcleaner | Yes, as a table or as names | The menu above the list |
| Start from the app itself | Pearcleaner in Finder, Revo with its Hunter Mode | Yes. Drop it on the window, or use the menu of files | `In the right-click menu` in the settings |
| Use it in scripts | Bulk Crap Uninstaller, Pearcleaner | Yes, everything has a command and `--json` | `odduninstaller` |
| Use it on another system | None of them | Yes, Windows, Mac and Linux | |

## What their users wish for most, and whether ours has it

| Wish | Here |
| --- | --- |
| Dark mode (Bulk Crap Uninstaller, issue 228) | Yes |
| A newer window (issue 338) | Yes |
| Look for leftovers without removing something (issue 736) | Yes |
| No .NET to install first (issue 813) | Nearly. The installer adds it on Windows when it is missing. On a Mac and on Linux it is in the package |
| Fewer missed leftovers (issues 182 and 198) | Partly. See below |

## Left out, and why

| What | Why |
| --- | --- |
| Watching an installation (Revo Pro) | A program would have to run all the time. Ours reads what is there instead |
| Restore point before a removal (Revo) | It needs an administrator and rolls back everything else too. The history puts back exactly what went |
| List of what starts with the computer | Task Manager and the settings of a Mac do that in one click |
| Resetting an app that stays (Revo Pro) | An app that stays keeps its data. That is a rule here |
| Pointing at a window to remove its app (Revo) | Dropping the shortcut on the window does the same |
| Cleaning browsers, Office and Windows, deleting for good | Another job, and the one where such programs lose files |
| Updating apps (Pearcleaner) | winget, Homebrew and the package manager do that for what they know. Here it would be a second app |
| Thinning apps (Pearcleaner) | Another job. It changes the files of an app that stays |
| Browser extensions ([HiBit Uninstaller](https://www.hibitsoft.ir/Uninstaller.html)) | They belong to the browser, which has a page that removes them. Taking their files away from outside would change the profile of an app that stays |
| Filters for large, new and never used | `Sort by` puts them on top, with the size of all of them above the list. A filter would hide the rest |
| A filter for apps without a publisher | The row shows the publisher where there is one, so a missing one can be seen. That alone says nothing bad about an app |
| Opening the entry in the registry | The details show its address, to paste into the Registry Editor |
| Windows features and hidden parts of the system (Bulk Crap Uninstaller) | Removing those breaks the system |
| Asking after an app was put in the Trash (Pearcleaner) | A program would have to run all the time. `Leftovers` finds it afterwards |
| Settings of removed packages of Debian and Ubuntu | They could not be put back |

## Where another one is still better

- **What an installation wrote.** Revo Pro can record it. Things with no name, no folder and no publisher in them are
  only found that way.
- **Many quiet removals at once.** Bulk Crap Uninstaller runs several uninstallers side by side and knows more ways to
  silence them. Ours goes one after another.
- **Languages.** Geek has more than 40. Ours has English only until people translate it.
- **Size.** Geek is one small file. Ours needs .NET on Windows, and brings it along on a Mac and on Linux.
- **Years of use.** All of them know odd installers that ours has not met.
- **Signature.** Ours has none yet, so Windows and the Mac warn at the first start.
