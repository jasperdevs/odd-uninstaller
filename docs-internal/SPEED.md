# Speed

Measured on a release build, a few times, with the middle value. What was moved to Rust, and why, is at the end.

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
