"""
Draws the logo and writes every picture of it. Needs Pillow and Playwright with Chromium.

One white shape on OddSnap's blue tile, in the language of its logo: chunky tapered rays with rounded ends, and one hole.
OddSnap's burst, whose lower half is a bin: the rays at the sides are its lid, and the hole is the app in it.
"""
import io
import math
import pathlib

from PIL import Image
from playwright.sync_api import sync_playwright

ROOT = pathlib.Path(__file__).resolve().parents[2]
TILE = "#0B2FB8"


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


def shape(color, box="16 16 480 480"):
    return f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="{box}"><path fill="{color}" fill-rule="evenodd" d="{LOGO}"/></svg>'


def tile(margin=0.0):
    """The tile fills the picture, or leaves the room around it that macOS wants."""
    side = 512 / (1 - 2 * margin)
    offset = -(side - 512) / 2
    return (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="{offset} {offset} {side} {side}"><rect width="512" height="512" rx="116" fill="{TILE}"/>'
            f'<path transform="translate(35.8 35.8) scale(0.86)" fill="#fff" fill-rule="evenodd" d="{LOGO}"/></svg>')


def main():
    with sync_playwright() as playwright:
        browser = playwright.chromium.launch(headless=True)
        page = browser.new_page()

        def draw(svg, size):
            page.set_viewport_size({"width": size, "height": size})
            page.set_content(f"<style>*{{margin:0}}svg{{display:block;width:{size}px;height:{size}px}}</style>{svg}")
            return Image.open(io.BytesIO(page.screenshot(omit_background=True))).convert("RGBA")

        app, desktop = ROOT / "src/OddUninstaller/Assets", ROOT / "src/OddUninstaller.Desktop/Assets"
        sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
        pictures = [draw(tile(), size) for size in sizes]
        pictures[-1].save(app / "odduninstaller.ico", sizes=[(size, size) for size in sizes], append_images=pictures[:-1])
        draw(shape("#FFFFFF"), 128).save(app / "odduninstaller_on_dark.png", optimize=True)
        draw(shape(TILE), 128).save(app / "odduninstaller_on_light.png", optimize=True)
        draw(tile(), 512).save(desktop / "odduninstaller.png", optimize=True)
        mac = [draw(tile(100 / 1024), size) for size in (16, 32, 64, 128, 256, 512, 1024)]
        mac[-1].save(desktop / "odduninstaller.icns", append_images=mac[:-1])
        draw(tile(), 1024).save(ROOT / "assets/odduninstaller-square.png", optimize=True)
        browser.close()
    (ROOT / "assets/odduninstaller.svg").write_text(tile() + "\n", encoding="utf-8", newline="\n")
    print(LOGO)


if __name__ == "__main__":
    main()
