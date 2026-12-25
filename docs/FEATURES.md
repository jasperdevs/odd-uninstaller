# Everything the window does, as a command

[COMMANDS.md](COMMANDS.md) explains each command. A test reads this table: it fails when a button, a page or a setting of
the window is not in it, and when a command in it does not exist.

| In the window | Command |
|---|---|
| `Apps`: the list | `list` |
| Search | `list TEXT` |
| `Look for its leftovers`, when nothing has that name | `leftovers`, `clean NAME` |
| `Show details` on an app or a double click, `Back to apps`, `Copy details` | `show NAME` |
| `Open its folder`, `Open its website`, `Look it up online` | `show NAME` shows the folder and the address |
| `Change or repair` | `change NAME` |
| `Remove without its uninstaller` | `remove NAME --force` |
| `Select all`, Ctrl+A, and Shift with a click | not needed: a pattern such as `'Contoso *'` names several |
| `Save the list` | `list --csv > apps.csv` |
| `Refresh the list` | not needed: a command always reads it |
| `Leftovers`: `Look for all of them` | `leftovers`, `clean` |
| `Show it`, for an app that is still installed | `list NAME` |
| `Look`, `Look for one app` | `clean NAME`. `--dry-run` only shows it |
| `Finish that first. You find it under {0}.` | not needed: commands run beside each other |
| `Name`, `Size`, `Date installed`, `Last used` | `list --sort name`, `size`, `installed`, `used` |
| `All apps` and the other sources | `list --from SOURCE` |
| Sizes that are measured | `list --sizes` |
| `Remove` on an app | `remove NAME` |
| Several apps ticked, then `Remove` | `remove NAME NAME` |
| `Clear` | not needed: a command starts with nothing chosen |
| `Copy as command` | not needed: it is one |
| An app dropped on the window, or on its icon in the Dock | `remove PATH` |
| The question before it starts, and what goes too | `remove NAME` asks the same. `--dry-run` only shows it, and `--also` allows it with `--yes` |
| `Close it`, for an app that is open | `remove NAME`, which asks |
| `End it`, for an app that does not close | `remove NAME --end` |
| `Stop` | Ctrl+C. What is running is finished first |
| `Stop waiting`, when an uninstaller takes long | Ctrl+C, two times |
| `Try again` | the same command again |
| `Remove it anyway` | `remove NAME --force` |
| `Continue` | not needed: `remove` goes on with the apps that are gone |
| Leftovers with their reasons | `leftovers NAME` |
| A tick on a leftover, `Select all` beside a group | `remove NAME --with PATH` |
| A tick taken away | `remove NAME --without PATH` |
| `Keep all`, `Cancel` | `remove NAME --keep`, or no to the question |
| `Back to apps`, `Back`, `Close`, `Close anyway` | not needed: there is no window |
| `This is what happened`, when something breaks | the error output |
| `History` | `history` |
| `Show details` | `history ID` |
| `Put it back`, `Put leftovers back`, `Put back` | `undo`, `undo ID` |
| `Forget`, `Forget this entry` | `forget ID` |
| `Settings` | `settings` |
| `Quiet uninstallers` | `settings silent on`, or `remove NAME --silent` for one time |
| `Language` | `settings language CODE` |
| `Size of the interface` | `settings size 125` |
| `No animations` | `settings animations off` |
| `In the right-click menu` (Windows) | `settings menu on` |
| `Use in the terminal`, `Use it` on a Mac's first start | `settings terminal on` |
| `Look for updates` in the settings | `settings updates off` |
| `Show what is new` | `settings news off`. The news themselves: `news` |
| `About` | `about` |
| `Look for updates` in About | `update --check` |
| `Update` | `update` |
| `Open`, `Open the website`: links and the `Data folder` | `about` shows the addresses and the path |

Two more have no button: `open` shows the window, and `completions` writes what a shell offers after Tab.

## What scripts can count on

- `--yes` takes what is certain. It never guesses a name and never takes a leftover that isn't certain. `--with` does that, one path at a time.
- When one of the names isn't there or isn't clear, nothing is removed. The same goes for a path after `--with` or `--without` that isn't among what belongs to the app.
- An app that others need stays with `--yes`, because they would go too. `--also` allows that.
- `--without` also keeps a leftover when the path is inside of it. Write `--with` and `--without` again for each path.
- An app that stays keeps its settings, also with `--force`.
- A pattern such as `'Contoso *'` needs 3 letters or more. `-` reads names from a pipe, one on each line.
- Ctrl+C lets the uninstaller that is running finish, because half an app is worse. The ones after it stay. With `--yes` the leftovers of the finished one still go. Without, they stay and are listed. A second Ctrl+C ends OddUninstaller at once. A Homebrew app from a cask hears Ctrl+C itself. It may have to ask for the password.
- With `--yes`, with several apps, or after `settings silent on`, uninstallers are asked to work without questions, as with `--silent`. Some show a window anyway.

## The fields of --json

Each result is one object on a line of its own. These fields stay. New ones can come.

| Command | Fields |
|---|---|
| `list` | `id`, `name`, `version`, `publisher`, `source`, `sizeBytes`, `installedOn`, `lastUsed`, `location`, `canBeRemoved`, `protectedBecause` |
| `show` | `app` (as in `list`), `website`, `systemName`, `registryKey`, `uninstallCommand`, `canBeChanged` |
| `clean` | `app` (as in `list`), `historyId`, `items` (as in `history`), `leftovers` (as below) |
| `leftovers` | `app` (as in `list`) and `leftovers`: `path`, `kind`, `sizeBytes`, `certainty` (`sure`, `likely`, `unsure`), `reason`, `needsAdmin`, `selected` |
| `remove` | `app`, `removed`, `alsoRemoved`, `problem`, `historyId`, `items` (as in `history`), `notSelected` (as in `leftovers`) |
| `remove --dry-run` | `app`, `wouldBeRemoved`, `problem`, `alsoRemoved`, `leftovers` (as above) |
| `history`, `undo` | `id`, `app`, `version`, `source`, `removedAt`, `appRemoved`, `canBePutBack`, `items`: `path`, `kind`, `removed`, `error`, `restored`, `canBePutBack` |
| `settings` | `name`, `value`, `values`, `about` |
| `about` | `version`, `dataFolder`, `website`, `source`, `discord`, `license` |

## Where the command is

- **Windows:** `command\odduninstaller.exe` in the folder of the app. Setup adds that folder to the person's own path, and removing OddUninstaller takes it out. It is a small Rust program that starts the app with `cli` in front and waits for it. A terminal doesn't wait for a program with windows.
- **Linux:** a small script in `~/.local/bin`, made when the window opens for the first time. It starts the AppImage with `cli` in front.
- **Mac:** the same script. With Homebrew it is in `/opt/homebrew/bin` or `/usr/local/bin`. Without, it is in `~/.local/bin`. The first start offers to add a line to `~/.zprofile`, so that the terminal looks there.
