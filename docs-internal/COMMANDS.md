# Everything the window does, as a command

`odduninstaller help` lists the commands, and `odduninstaller help remove` explains one with its options and examples.
`CommandTests` reads this table. It fails when a button, a page or a setting of the window is not in it, and when a command
in it does not exist.

| In the window | Command |
|---|---|
| `Apps`: the list | `list` |
| Search | `list TEXT` |
| `Name`, `Size`, `Date installed`, `Last used` | `list --sort name`, `size`, `installed`, `used` |
| `All apps` and the other sources | `list --from SOURCE` |
| Sizes that are measured | `list --sizes` |
| `Remove` on an app | `remove NAME` |
| Several apps ticked, then `Remove` | `remove NAME NAME` |
| `Clear` | not needed: a command starts with nothing chosen |
| `Copy as command` | not needed: it is one |
| An app dropped on the window | `remove PATH` |
| The question before it starts, and what goes too | `remove NAME --dry-run` |
| `Close it`, for an app that is open | `remove NAME`, which asks |
| `End it`, for an app that does not close | `remove NAME --end` |
| `Stop` | Ctrl+C. What is running is finished first |
| `Try again` | the same command again |
| `Remove it anyway` | `remove NAME --force` |
| `Continue` | not needed: `remove` goes on with the apps that are gone |
| Leftovers with their reasons | `leftovers NAME` |
| A tick on a leftover | `remove NAME --with PATH` |
| A tick taken away | `remove NAME --without PATH` |
| `Keep all`, `Cancel` | `remove NAME --keep`, or no to the question |
| `Back to apps`, `Close`, `Close anyway` | not needed: there is no window |
| `This is what happened`, when something breaks | the error output |
| `History` | `history` |
| `Show details` | `history ID` |
| `Put it back`, `Put back` | `undo`, `undo ID` |
| `Forget`, `Forget this entry` | `forget ID` |
| `Settings` | `settings` |
| `Quiet uninstallers` | `settings silent on`, or `remove NAME --silent` for one time |
| `Language` | `settings language CODE` |
| `Size of the interface` | `settings size 125` |
| `No animations` | `settings animations off` |
| `Command in every terminal` | `settings command off` |
| `Look for updates` in the settings | `settings updates off` |
| `Show what is new` | `settings news off`. The news themselves: `news` |
| `About` | `about` |
| `Look for updates` in About | `update --check` |
| `Update` | `update` |
| `Open`, `Open the website`: links and the `Data folder` | `about` shows the addresses and the path |

Two more have no button: `open` shows the window, and `completions` writes what a shell offers after Tab.

## What scripts can count on

- Results go to the normal output. Questions, progress and problems go to the error output.
- `--json` works with `list`, `leftovers`, `remove`, `history`, `undo`, `settings` and `about`. The fields below stay. New ones can come.
- Exit codes: 0 done, 1 something did not work, 2 the command is wrong or needs a yes that nobody can give, 3 somebody said no, 130 stopped with Ctrl+C.
- It only asks in a terminal. In a script, `remove`, `undo` and `forget` need `--yes`, or they change nothing and end with 2.
- `--yes` takes what is certain. It never guesses a name and never takes a leftover that isn't certain. `--with` does that, one path at a time.
- A pattern such as `"Contoso *"` needs 3 letters or more. `-` reads names from a pipe, one on each line.
- There are no colors and no progress bars.

| Command | Fields |
|---|---|
| `list` | an array of `id`, `name`, `version`, `publisher`, `source`, `sizeBytes`, `installedOn`, `lastUsed`, `location`, `canBeRemoved`, `protectedBecause` |
| `leftovers` | an array of `app` (as in `list`) and `leftovers`: `path`, `kind`, `sizeBytes`, `certainty` (`sure`, `likely`, `unsure`), `reason`, `needsAdmin`, `selected` |
| `remove` | an array of `app`, `removed`, `problem`, `historyId`, `items` (as in `history`), `notSelected` |
| `remove --dry-run` | an array of `app`, `wouldBeRemoved`, `problem`, `alsoRemoved`, `leftovers` |
| `history`, `undo` | `id`, `app`, `version`, `source`, `removedAt`, `appRemoved`, `canBePutBack`, `items`: `path`, `kind`, `removed`, `error`, `restored`, `canBePutBack` |
| `settings` | one field for each setting |
| `about` | `version`, `dataFolder`, `website`, `source`, `discord`, `license` |

## Where the command is

- **Windows:** `command\odduninstaller.exe` in the folder of the app. Setup adds that folder to the person's own PATH, and removing OddUninstaller takes it out. It has a folder of its own because Windows takes `odduninstaller.exe` and `OddUninstaller.exe` for the same file. It is a small Rust program that starts the app with `cli` in front and waits for it.
- **Mac and Linux:** a small script named `odduninstaller`, made when the window opens for the first time. On a Mac it is in `/opt/homebrew/bin` or `/usr/local/bin` when those can be written to, else and on Linux in `~/.local/bin`. The terminal of a Mac doesn't look in `~/.local/bin` by itself.
