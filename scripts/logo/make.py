"""
Draws the logo and writes every picture of it. Needs Pillow and numpy.

One white shape on OddSnap's tile in slate, in the language of its logo: chunky tapered rays with rounded ends, and one hole.
OddSnap's burst, whose lower half is a bin: the rays at the sides are its lid, and the hole is the app in it.
"""
import math
import pathlib
import shutil
import tempfile

import logo  # a copy of https://github.com/jasperdevs/odd-suite/blob/main/design/logo/logo.py

ROOT = pathlib.Path(__file__).resolve().parents[2]
TILE = "#4b5563"


def rounded(points):
    """A closed path through (x, y, radius), with every corner rounded."""
    out = []
    for i, (x, y, r) in enumerate(points):
        (ax, ay, _), (bx, by, _) = points[i - 1], points[(i + 1) % len(points)]
        ax, ay, bx, by = ax - x, ay - y, bx - x, by - y
        a, b = math.hypot(ax, ay), math.hypot(bx, by)
        angle = math.acos((ax * bx + ay * by) / a / b)
        cut = min(r / math.tan(angle / 2), a * 0.499, b * 0.499)
        r = cut * math.tan(angle / 2)
        start, end = (x + ax / a * cut, y + ay / a * cut), (x + bx / b * cut, y + by / b * cut)
        sweep = 0 if ax * by - ay * bx > 0 else 1
        out.append(f"{'L' if out else 'M'}{start[0]:.1f} {start[1]:.1f}A{r:.1f} {r:.1f} 0 0 {sweep} {end[0]:.1f} {end[1]:.1f}")
    return "".join(out) + "Z"


def both_sides(left):
    return left + [(512 - x, y, r) for x, y, r in reversed(left)]


BIN = rounded(both_sides([(225, 36, 14), (192, 118, 26), (66, 26, 14), (24, 66, 14), (110, 172, 26), (18, 184, 14), (18, 240, 14), (92, 254, 22), (124, 476, 28)]))
APP = rounded([(180, 236, 16), (332, 236, 16), (332, 392, 16), (180, 392, 16)])
LOGO = BIN + APP


def main():
    svg = ROOT / "assets/odduninstaller.svg"
    svg.write_text(f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512"><rect width="512" height="512" rx="116" fill="{TILE}"/>'
                   f'<path transform="translate(35.8 35.8) scale(0.86)" fill="#fff" fill-rule="evenodd" d="{LOGO}"/></svg>\n', encoding="utf-8", newline="\n")
    site = ROOT / "site/public/assets/site"
    with tempfile.TemporaryDirectory() as folder:
        logo.build(str(svg), folder, "OddUninstaller", TILE)
        made = pathlib.Path(folder)
        for file, to in {
            "odduninstaller-square.png": ROOT / "assets",
            "app/odduninstaller.ico": ROOT / "src/OddUninstaller/Assets",
            "app/odduninstaller_on_dark.png": ROOT / "src/OddUninstaller/Assets",
            "app/odduninstaller.icns": ROOT / "src/OddUninstaller.Desktop/Assets",
            "app/linux/512x512/odduninstaller.png": ROOT / "src/OddUninstaller.Desktop/Assets",
            **{f"site/{name}": site for name in ("favicon.ico", "favicon.svg", "icon-192.png", "icon-512.png", "icon-maskable-512.png", "apple-touch-icon.png", "burst.svg")},
        }.items():
            shutil.copy(made / file, to)
        # In light windows the app shows it in its color, not in black.
        logo.glyph(logo.Logo(str(svg)), 256, 256, logo.rgb(TILE), 0).save(ROOT / "src/OddUninstaller/Assets/odduninstaller_on_light.png", optimize=True)
    print(LOGO)


if __name__ == "__main__":
    main()
