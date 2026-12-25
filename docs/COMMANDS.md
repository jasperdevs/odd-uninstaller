# The commands of OddUninstaller

Made from the commands themselves. Don't edit it by hand.

`odduninstaller` removes apps, and what they leave behind.

| Command | |
|---|---|
| [`list`](#list) | Lists what is installed, or the apps and makers with this text in their name. |
| [`leftovers`](#leftovers) | Shows what belongs to an app, and why. Changes nothing. |
| [`remove`](#remove) | Removes apps with their own uninstallers, and then what they leave behind. |
| [`history`](#history) | Lists what was removed, or shows one removal in full. |
| [`undo`](#undo) | Puts back what was removed last, or what an earlier removal took. |
| [`forget`](#forget) | Takes removals out of the history. What they moved stays in the Recycle Bin or Trash. |
| [`settings`](#settings) | Shows the settings, or changes one. |
| [`open`](#open) | Opens the window. With a path, it starts removing that app. |
| [`update`](#update) | Gets the newest version of OddUninstaller. |
| [`news`](#news) | Shows what is new in this version. |
| [`about`](#about) | Shows the version, the data folder, and where to get help. |
| [`completions`](#completions) | Writes completions for powershell, bash, zsh, or fish. |

Ends with 0 when it is done, 1 when something did not work, 2 when the command is wrong, 3 when nobody said yes, and 130 when it was stopped.

## list

Lists what is installed, or the apps and makers with this text in their name.

```
odduninstaller list [TEXT...]
```

| Option | |
|---|---|
| `--sort name\|size\|installed\|used` | in which order |
| `--from program\|store\|scoop\|portable\|macapp\|brewcask\|brewformula\|package\|flatpak\|snap\|appimage` | only apps from there |
| `--sizes` | measure apps that don't say how large they are |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
odduninstaller list
odduninstaller list mail
odduninstaller list --sizes --sort size
odduninstaller list --json
```

## leftovers

Shows what belongs to an app, and why. Changes nothing.

```
odduninstaller leftovers NAME...
```

| Option | |
|---|---|
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
odduninstaller leftovers Inkwell
odduninstaller leftovers Inkwell --json
```

## remove

Removes apps with their own uninstallers, and then what they leave behind.

```
odduninstaller remove NAME...
```

| Option | |
|---|---|
| `--dry-run` | show what would happen, and change nothing |
| `--yes` | don't ask. Only what is certain is removed |
| `--silent` | ask the uninstallers to work without questions |
| `--force` | leave out the app's own uninstaller, when it is broken |
| `--end` | end an app that is open and doesn't close |
| `--keep` | leave the leftovers where they are |
| `--also` | with --yes, let apps go too that need this one |
| `--with PATH...` | also remove this leftover, though it isn't certain. Write --with again for each one |
| `--without PATH...` | keep this leftover. Write --without again for each one |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
odduninstaller remove Inkwell --dry-run
odduninstaller remove Inkwell 'Kiln Editor'
odduninstaller remove 'Contoso *' --yes
cat names.txt | odduninstaller remove - --yes
```

## history

Lists what was removed, or shows one removal in full.

```
odduninstaller history [ID...]
```

| Option | |
|---|---|
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
odduninstaller history
odduninstaller history --json
```

## undo

Puts back what was removed last, or what an earlier removal took.

```
odduninstaller undo [ID]
```

| Option | |
|---|---|
| `--yes` | don't ask, the answer is yes |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
odduninstaller undo
odduninstaller undo 20261224-153000-ab12
```

## forget

Takes removals out of the history. What they moved stays in the Recycle Bin or Trash.

```
odduninstaller forget ID...
```

| Option | |
|---|---|
| `--yes` | don't ask, the answer is yes |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
odduninstaller forget 20261224-153000-ab12
```

## settings

Shows the settings, or changes one.

```
odduninstaller settings [NAME] [VALUE]
```

| Option | |
|---|---|
| `--json` | write the result as JSON, one object on each line |
| `-h, --help` | show how it works |

```
odduninstaller settings
odduninstaller settings animations off
```

## open

Opens the window. With a path, it starts removing that app.

```
odduninstaller open [PATH]
```

| Option | |
|---|---|
| `-h, --help` | show how it works |

```
odduninstaller open
```

## update

Gets the newest version of OddUninstaller.

```
odduninstaller update
```

| Option | |
|---|---|
| `--check` | only say if there is a newer version |
| `-h, --help` | show how it works |

```
odduninstaller update
odduninstaller update --check
```

## news

Shows what is new in this version.

```
odduninstaller news
```

| Option | |
|---|---|
| `-h, --help` | show how it works |

```
odduninstaller news
```

## about

Shows the version, the data folder, and where to get help.

```
odduninstaller about
```

| Option | |
|---|---|
| `--json` | write the result as JSON, one object on each line |
| `-h, --help` | show how it works |

```
odduninstaller about
```

## completions

Writes completions for powershell, bash, zsh, or fish.

```
odduninstaller completions SHELL
```

| Option | |
|---|---|
| `-h, --help` | show how it works |

```
odduninstaller completions powershell >> $PROFILE
odduninstaller completions bash > ~/.local/share/bash-completion/completions/odduninstaller
odduninstaller completions zsh > ~/.zfunc/_odduninstaller
odduninstaller completions fish > ~/.config/fish/completions/odduninstaller.fish
```
