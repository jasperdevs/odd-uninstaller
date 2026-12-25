"""
Measures OddUninstaller on Windows, beside Bulk Crap Uninstaller, and prints tables for docs-internal/SPEED.md.

    python scripts/speed/windows.py OddUninstaller.exe folder-of-the-other

speed.yml runs it on a clean machine of GitHub, after installing Notepad++ there. Nothing is removed: both only list, and
both only look for what belongs to Notepad++ in their dry run. Each runs once before it counts, and then they take
turns.
"""
import ctypes
import ctypes.wintypes as w
import json
import os
import pathlib
import platform
import statistics
import subprocess
import sys
import tempfile
import time

APP, OTHER = pathlib.Path(sys.argv[1]).resolve(), pathlib.Path(sys.argv[2]).resolve()
COMMAND = APP.parent / "command" / "odduninstaller.exe"
BCU = next(OTHER.rglob("win-x64/BCU-console.exe"), None) or next(OTHER.rglob("BCU-console.exe"))
WANTED = "Notepad++"
ROUNDS, LIMIT = 7, 600
sys.stdout.reconfigure(line_buffering=True)

FILTER = pathlib.Path(tempfile.mkdtemp()) / "one.bcul"
FILTER.write_text(f"""<?xml version="1.0"?>
<UninstallList><Filters><Filter><Name>one</Name><ComparisonEntries><FilterCondition><ComparisonMethod>Contains</ComparisonMethod>
<FilterText>{WANTED}</FilterText><TargetPropertyId>DisplayName</TargetPropertyId></FilterCondition></ComparisonEntries></Filter></Filters></UninstallList>""", encoding="utf-8")


def run(*words):
    begin = time.perf_counter()
    try:
        done = subprocess.run([str(word) for word in words], stdin=subprocess.DEVNULL, capture_output=True, timeout=LIMIT)
    except subprocess.TimeoutExpired as late:
        return LIMIT * 1000, "none, it took too long", ((late.stdout or b"") + (late.stderr or b"")).decode("utf-8", "replace")
    took = (time.perf_counter() - begin) * 1000
    text = done.stdout + done.stderr
    return took, done.returncode, text.decode("utf-16-le" if text[1:2] == b"\0" else "utf-8", "replace")


def table(title, **lanes):
    """Each lane is a command. The first round is not counted."""
    times = {name: [] for name in lanes}
    for i in range(ROUNDS + 1):
        for name, words in lanes.items():
            # What takes minutes is measured 3 times.
            if len(times[name]) >= 3 and min(times[name]) > 60_000:
                continue
            took, code, text = run(*words)
            if took >= LIMIT * 1000 and name in lanes:
                print(f"{name} did not end within {LIMIT} s. Its last words:\n{text[-1500:]}")
                return
            if i == 0:
                print(f"\n--- {name}: {' '.join(map(str, words))} (code {code})\n" + "\n".join(text.splitlines()[-25:]))
            else:
                times[name].append(took)
    print(f"\n| {title} | Time | From, to |\n|---|---|---|")
    for name, all_ in times.items():
        print(f"| {name.replace('_', ' ')} | {statistics.median(all_):.0f} ms | {min(all_):.0f}, {max(all_):.0f} |")


def windows_of(process):
    found = []

    @ctypes.WINFUNCTYPE(w.BOOL, w.HWND, w.LPARAM)
    def look(window, _):
        owner = w.DWORD()
        ctypes.windll.user32.GetWindowThreadProcessId(window, ctypes.byref(owner))
        if owner.value == process and ctypes.windll.user32.IsWindowVisible(window) and ctypes.windll.user32.GetWindowTextLengthW(window):
            found.append(window)
        return True

    ctypes.windll.user32.EnumWindows(look, 0)
    return found


def answers(window):
    """Whether the window takes a message now, and does not only stand there."""
    result = ctypes.c_size_t()
    return ctypes.windll.user32.SendMessageTimeoutW(window, 0, 0, 0, 2, 5000, ctypes.byref(result)) != 0


def known():
    """The first start asks a question. Somebody who has settings gets the app itself, which is what is measured."""
    settings = pathlib.Path(os.environ["LOCALAPPDATA"], "OddUninstaller", "settings.json")
    if not settings.exists():
        settings.parent.mkdir(parents=True, exist_ok=True)
        settings.write_text("{}")


def opening(name, *words):
    times, memory, busy, waits = [], 0, 0, []
    for i in range(6):
        begin = time.perf_counter()
        process = subprocess.Popen([str(word) for word in words])
        while not (found := windows_of(process.pid)) and time.perf_counter() - begin < 30:
            time.sleep(0.002)
        if found and answers(found[0]):
            times.append((time.perf_counter() - begin) * 1000)
        # How long a click would wait, while the list and the sizes are read.
        while found and time.perf_counter() - begin < 12:
            asked = time.perf_counter()
            answers(found[0])
            waits.append((time.perf_counter() - asked) * 1000)
            time.sleep(0.005)
        if i == 5:
            time.sleep(60)  # until every size is known
            ask = f"$a=(Get-Process -Id {process.pid}).TotalProcessorTime.TotalMilliseconds; Start-Sleep 20; $b=(Get-Process -Id {process.pid}).TotalProcessorTime.TotalMilliseconds; $m=(Get-CimInstance Win32_PerfFormattedData_PerfProc_Process -Filter 'IDProcess={process.pid}').WorkingSetPrivate/1MB; ConvertTo-Json @($m, (($b-$a)/200))"
            memory, busy = json.loads(run("powershell", "-NoProfile", "-Command", ask)[2])
        process.kill()
        process.wait()
        time.sleep(1)
    if times:
        print(f"| {name} | {times[0]:.0f} ms | {statistics.median(times[1:]):.0f} ms | {memory:.0f} MB | {busy:.1f} % | {max(waits):.0f} ms, over 100 ms: {sum(one > 100 for one in waits)} of {len(waits)} |")
    else:
        print(f"| {name} | no window | | {memory:.0f} MB | {busy:.1f} % |")


print(run("powershell", "-NoProfile", "-Command", "(Get-CimInstance Win32_Processor).Name; (Get-CimInstance Win32_OperatingSystem).Caption; (Get-CimInstance Win32_ComputerSystem).NumberOfLogicalProcessors")[2])
print(platform.platform(), run(COMMAND, "--version")[2])
apps = [json.loads(line) for line in run(COMMAND, "list", "--json", "--quiet")[2].splitlines()]
print(len(apps), "apps in OddUninstaller's list")

print("\n| Opening the window | First time | After that | Memory | Processor after 1 min | Longest wait for an answer in the first 12 s |\n|---|---|---|---|---|---|")
# Whoever is first on a new machine also waits for what both need. ODD_FIRST=other turns it around.
known()
both = [("OddUninstaller", APP)] + [(pathlib.Path(other).stem, other) for other in sys.argv[3:]]
for name, program in reversed(both) if os.environ.get("ODD_FIRST") == "other" else both:
    opening(name, program)
if os.environ.get("ODD_FIRST"):
    sys.exit()

table("Starting a command", OddUninstaller=(COMMAND, "--version"), Bulk_Crap_Uninstaller=(BCU, "help"))
table("The list of apps", OddUninstaller=(COMMAND, "list", "--json"), OddUninstaller_with_every_size=(COMMAND, "list", "--sizes", "--json"), Bulk_Crap_Uninstaller=(BCU, "list", "/F=json"))
table(f"What belongs to {WANTED}", OddUninstaller=(COMMAND, "remove", WANTED + "*", "--dry-run"), Bulk_Crap_Uninstaller=(BCU, "uninstall", FILTER, "/N", "/U", "/Q", "/J=VeryGood"))
