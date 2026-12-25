# Speed

Everything here was measured on a release build. Nothing on the website or in the README about speed is from anywhere else.

## Against another app

<!-- speed -->
| Finding what belongs to Notepad++ | Time |
|---|---|
| OddUninstaller 0.2.0 | 0.7 s |
| Bulk Crap Uninstaller 6.3 | 24.2 s |

Measured on December 25, 2026, on a clean GitHub machine with 4 processors, Windows Server 2025, and 62 apps. The middle of 7 runs. Bulk Crap Uninstaller does more in that time. It also searches all drives for programs that have no uninstaller.
<!-- /speed -->

Both only looked, in their dry run, and took turns. Each ran once before it counted. The processor was an AMD EPYC 9V45.

| | OddUninstaller 0.2.0 | From, to | Bulk Crap Uninstaller 6.3 | From, to |
|---|---|---|---|---|
| Starting a command | 146 ms | 143, 153 | 40 ms | 39, 41 |
| The list of apps | 293 ms | 286, 304 | 12.7 s | 12.5, 13.0 |
| The list with every size measured | 453 ms | 445, 467 | in the 12.7 s | |
| What belongs to Notepad++ | 660 ms | 643, 679 | 24.2 s | 23.9, 24.7 |

What to know about it:

- Bulk Crap Uninstaller listed 661 entries there, and OddUninstaller 62. The machine is full of tools for developers. The other one lists each folder with a program in it, which OddUninstaller doesn't look for. On a usual PC the difference will be smaller.
- For Notepad++ both found its folder, its shortcut, and its registry keys. OddUninstaller also found the folder with its settings. Bulk Crap Uninstaller also found its entry in Chocolatey.
- Bulk Crap Uninstaller starts its command quicker.
- Version 0.1.0 took 1.4 s, and the other one 30.7 s, on a machine with a slower processor, an AMD EPYC 9V74.

To repeat it, start [speed.yml](../.github/workflows/speed.yml), or run it on a machine of your own where Notepad++ is installed:

```
python scripts/speed/windows.py path\OddUninstaller.exe folder-of-Bulk-Crap-Uninstaller
```

## The goals

Beside OddSnap 0.11.0, on 4 machines of GitHub. Each window was opened 6 times.

| Goal | OddUninstaller | OddSnap | |
|---|---|---|---|
| Opens as quickly as OddSnap | 736 to 942 ms | 761 to 956 ms | Met |
| At most 0.5 s when it was open before | 736 to 942 ms | 761 to 956 ms | Not met on these machines |
| At most 1.5 s the first time | 965 and 1,014 ms, or 3.4 to 4.9 s as the first of both | 951 and 1,070 ms, or 3.1 and 3.4 s | Met only when something else opened before |
| An answer within 100 ms | longest 116 to 276 ms, 2 to 5 times in 6 openings | 14 to 34 ms | Nearly met |
| 0 % processor in the background | 0.0 % | 0.0 % | Met |
| No more memory than OddSnap | 52 to 57 MB | 46 to 48 MB | Not met |

- **The first time:** whichever app comes first on a new machine waits for .NET and the windows of Windows to be read from the disk. In the other order it is the other app. Both need them.
- **An answer within 100 ms:** this is how long the window took to answer Windows in its first 12 seconds. It was late less than once per opening, most likely when the list appears. Real clicks and scrolling were not measured.
- **Memory:** it shows 60 apps with their icons at once, and OddSnap opens on a page of settings.
- The goals are meant for the owner's computer. It was busy with other work all day, so a number from there would say nothing. That is still to be done.

Size of the download: 8.4 MB on Windows, 48 to 50 MB on a Mac, and 45 to 47 MB on Linux. OddSnap's are 18, 71, and 69 MB. On Windows both need Microsoft's .NET 9, which the installer adds when it is missing.

Version 0.2.0 was measured once more, on one machine with an AMD EPYC 9V45, and opened first there:

| | OddUninstaller 0.2.0 | OddSnap |
|---|---|---|
| The first time | 2,682 ms | 638 ms |
| After that | 603 ms | 566 ms |
| Longest wait for an answer | 97 ms | 28 ms |
| Memory | 54 MB | 47 MB |
| Processor after a minute | 0.0 % | 0.1 % |

## Measuring a folder: C# or Rust

`Files.Size` adds up every file in a folder. It is what takes longest: a list with all sizes reads every file of every app.

| 10,911 files in `C:\Program Files\dotnet`, read before | Time |
|---|---|
| Rust, 8 threads (`core/engine`) | 128 ms |
| The quickest way of .NET, 1 thread (`FileSystemEnumerable`) | 343 ms |
| Before, in C# | 2,970 ms |

Measured on December 24, 2026, on an Intel Core Ultra 7 265K with an SSD and Windows 11. The middle of 5 runs. The computer was
busy with other work, so all three are slower than they would be. All three give the same sum.

To repeat it, on any folder. It only reads:

```
$env:ODDUNINSTALLER_SPEED = "C:\Program Files\dotnet"
dotnet test src/OddUninstaller.Tests -c Release --filter ComparesBothWaysOfMeasuring --logger "console;verbosity=detailed"
```
