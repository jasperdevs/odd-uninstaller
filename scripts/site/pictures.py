"""
Makes the pictures and films of the website and the README from pictures of the real app.

    python scripts/site/pictures.py <mac> <linux> <windows>

<mac> and <linux> are what the workflow Pictures saves. <windows> is a folder with what the window tests save on Windows:

    ODDUNINSTALLER_TEST_PICTURES=<windows>  dotnet test src/OddUninstaller.Windows.Tests

What it adds is the ground with the logo, the shadow and the mouse. Needs Pillow, numpy, and Playwright, whose browser stays hidden.
"""
import base64
import io
import json
import math
import re
import sys
from concurrent.futures import ProcessPoolExecutor
from functools import lru_cache
from pathlib import Path

import numpy
from PIL import Image, ImageChops, ImageDraw, ImageFilter
from playwright.sync_api import sync_playwright

ROOT = Path(__file__).resolve().parents[2]
OUT, DATA = ROOT / "site/public/assets/site", ROOT / "site/src/data/films.json"
MAC, LINUX, WINDOWS = map(Path, sys.argv[1:4]) if len(sys.argv) > 3 else (Path(),) * 3
SOLID, LIGHT = (0x4B, 0x55, 0x63), (0x5A, 0x64, 0x73)  # --brand-solid and --brand-light in site/src/index.css
SIDEBAR = (0x26, 0x27, 0x2B)  # What every picture of the family has where a Mac has its glass.
FPS, WIDTH, HEIGHT, WIDE = 30, 1200, 800, 1000


def grey_sidebar(picture):
    """The glass of a Mac is a little different on each version. Its one grey becomes that of the family, and what is on it stays."""
    pixels = numpy.asarray(picture.convert("RGBA")).astype(float)
    edge = round(picture.width * 0.2468)
    side = pixels[:, :edge, :3]
    ground = numpy.median(side.reshape(-1, 3), axis=0)
    assert ground.max() - ground.min() < 8, f"The sidebar has a color: {ground}"
    much = (side - ground) / (255 - ground)
    plain = (side.max(axis=2) - side.min(axis=2) < 14)[..., None]
    # Lighter than the ground is something white on it. The little that is darker is its edge.
    changed = numpy.where(much >= 0, numpy.array(SIDEBAR) + much * (255 - numpy.array(SIDEBAR)), side * numpy.array(SIDEBAR) / ground)
    pixels[:, :edge, :3] = numpy.where(plain, changed, side)
    return Image.fromarray(pixels.round().clip(0, 255).astype("uint8"), "RGBA")


def with_corners(picture, radius):
    mask = Image.new("L", (picture.width * 2, picture.height * 2))
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, mask.width - 1, mask.height - 1), radius * 2, fill=255)
    picture = picture.convert("RGBA")
    picture.putalpha(ImageChops.multiply(picture.getchannel("A"), mask.resize(picture.size, Image.Resampling.LANCZOS)))
    return picture


@lru_cache(maxsize=64)
def shot(name, width):
    """A window, as wide as it is needed."""
    system, name = name.split("/")
    if system == "mac":
        picture = Image.open(MAC / f"{name}.png").convert("RGBA")
        if not name.startswith("commands"):
            picture = grey_sidebar(picture)
    elif system == "linux":
        # Around the window is the room for its shadow, which the picture of the screen has in black.
        picture = Image.open(LINUX / f"{name}.png").convert("RGB")
        picture = with_corners(picture.crop((48, 48, picture.width - 48, picture.height - 48)), 28)
    else:
        picture = Image.open(WINDOWS / f"windows-dark-{name}.png")
        picture = with_corners(picture, 8 * picture.height / 680)
    return picture.resize((width, round(width * picture.height / picture.width)), Image.Resampling.LANCZOS)


def put(back, window, at, blur=34):
    """A window with a thin light edge and a soft shadow."""
    shape = window.getchannel("A").point(lambda alpha: 255 if alpha > 200 else alpha)
    shade = Image.new("L", back.size)
    shade.paste(shape.point(lambda alpha: round(alpha * 0.5)), (round(at[0]), round(at[1] + blur * 0.6)))
    back.paste((8, 11, 16), (0, 0), shade.filter(ImageFilter.GaussianBlur(blur * 0.7)))
    back.paste(window.convert("RGB"), tuple(map(round, at)), window.getchannel("A"))


@lru_cache
def pointer(size):
    """The big black one of a Mac."""
    points = [(1, 1), (1, 17), (4.8, 13.4), (7.3, 19.3), (9.8, 18.2), (7.3, 12.5), (12.5, 12.5)]
    big = Image.new("RGBA", (size * 3, size * 3))
    at = [(x * size * 3 / 21, y * size * 3 / 21) for x, y in points]
    ImageDraw.Draw(big).polygon([(x + size * 0.06, y + size * 0.16) for x, y in at], fill=(0, 0, 0, 110))
    big = big.filter(ImageFilter.GaussianBlur(size * 0.1))
    draw = ImageDraw.Draw(big)
    draw.polygon(at, fill=(0, 0, 0, 255))
    draw.line([*at, at[0], at[1]], fill=(255, 255, 255, 255), width=round(size * 0.19), joint="curve")
    return big.resize((size, size), Image.Resampling.LANCZOS)


class Film:
    """The window on its ground, and a mouse that shows what is pressed."""

    def __init__(self, id, start=(1.02, 1.0)):
        self.id, self.frames, self.still, self.dragged = id, [], None, None
        self.mouse = self.place(start) if start else None

    def place(self, at):
        height = WIDE * 680 / 940
        return (WIDTH - WIDE) / 2 + at[0] * WIDE, (HEIGHT - height) / 2 + at[1] * height

    def show(self, name, seconds=0.0):
        window = shot(name, WIDE)
        self.base = ground().copy()
        put(self.base, window, ((WIDTH - WIDE) / 2, (HEIGHT - window.height) / 2))
        if seconds:
            self.hold(seconds)
        return self

    def hold(self, seconds, press=0.0):
        shown = self.base.copy()
        if self.mouse:
            x, y = self.mouse
            if press:
                ring, r = Image.new("L", shown.size), 14 + press * 32
                ImageDraw.Draw(ring).ellipse((x - r, y - r, x + r, y + r), fill=round(110 * (1 - press)))
                shown.paste((255, 255, 255), (0, 0), ring)
            if self.dragged:
                shown.paste(self.dragged, (round(x + 14), round(y + 20)), self.dragged)
            arrow = pointer(58)
            shown.paste(arrow, (round(x - 3), round(y - 3)), arrow)
        self.frames.append((shown, seconds))
        return self

    def move(self, at, seconds=0.6):
        start, to, steps = self.mouse, self.place(at), max(2, round(seconds * FPS))
        for step in range(1, steps + 1):
            t = step / steps
            t = t * t * (3 - 2 * t)
            self.mouse = (start[0] + (to[0] - start[0]) * t, start[1] + (to[1] - start[1]) * t - abs(math.sin(t * math.pi) * 0.05 * (to[0] - start[0])))
            self.hold(1 / FPS)
        return self.hold(0.1)

    def press(self):
        for part in (0.15, 0.4, 0.7, 0.95):
            self.hold(1 / FPS, part)
        return self

    def keep(self, seconds):
        """The picture for people who don't want anything to move."""
        self.hold(seconds)
        self.still = len(self.frames) - 1
        return self

    def save(self):
        kept = [list(self.frames[0])]
        for picture, seconds in self.frames[1:]:
            if ImageChops.difference(picture, kept[-1][0]).getbbox():
                kept.append([picture, seconds])
            else:
                kept[-1][1] += seconds
        self.frames[self.still][0].save(OUT / f"{self.id}-still.webp", quality=88, method=6)
        file = OUT / f"{self.id}.webp"
        times = [round(seconds * 1000) for _, seconds in kept]
        kept[0][0].save(file, save_all=True, append_images=[picture for picture, _ in kept[1:]], duration=times, loop=0, quality=84, method=4, kmin=200, kmax=400)
        print(self.id, sum(times), "ms,", len(kept), "pictures,", file.stat().st_size // 1000, "KB", flush=True)
        return sum(times)


@lru_cache
def ground():
    return Image.open(io.BytesIO(GROUND)).convert("RGB")


GROUND = b""
HISTORY, SEARCH = (0.07, 0.294), (0.12, 0.109)  # The Mac draws these two itself.


def film(id):
    # Not in the middle of a button, where the mouse would hide its word.
    aside = {"Sort by": 0.03, "Cadence Player": 0.003, "Fieldbook": 0.003, "Unsure": 0.003, "Quiet uninstallers": 0.003}
    at = {name: (x + aside.get(name, 0.026), y + 0.008) for name, (x, y) in json.loads((MAC / "places.json").read_text()).items()}
    if id == "apps":
        made = Film(id, (0.6, 0.62)).show("mac/apps").keep(1.6)
        for way in (range(1, 9), range(7, 0, -1)):
            for i in way:
                made.show(f"mac/apps-{i}", 0.09)
            made.hold(1.4 if way.start == 1 else 0)
        made.show("mac/apps", 0.8)
    elif id == "search":
        made = Film(id, (0.45, 0.5)).show("mac/apps", 0.7).move(SEARCH).press().hold(0.4)
        made.show("mac/search-1", 0.35).show("mac/search", 0.3).move((0.6, 0.7), 0.5).keep(1.6)
        made.show("mac/apps", 0.4).move(at["Sort by"]).press().hold(0.2).show("mac/sorted", 0.3).move((0.66, 0.4)).hold(1.8)
    elif id == "mac":
        made = Film(id, (1.03, 1.02)).show("mac/apps")
        icon = shot("mac/apps", 1880).crop((616, 1008, 680, 1072)).resize((76, 76), Image.Resampling.LANCZOS)
        made.dragged = with_corners(icon, 17)
        made.hold(0.6).move((0.82, 0.56), 1.0).hold(0.3)
        made.dragged = None
        made.show("mac/leftovers").keep(3.2)
    elif id == "details":
        made = Film(id, (0.6, 0.75)).show("mac/apps", 0.7).move(at["More Inkwell"]).press().show("mac/details", 0.3).move((0.62, 0.7)).keep(3.2)
    elif id == "gone":
        made = Film(id, (0.6, 0.75)).show("mac/leftovers-page", 0.9).move(at["Look"]).press().show("mac/gone", 0.3).move((0.82, 0.62)).keep(3.2)
    elif id == "linux":
        made = Film(id, (0.6, 0.62)).show("linux/apps").keep(1.6)
        for way in (range(1, 9), range(7, 0, -1)):
            for i in way:
                made.show(f"linux/apps-{i}", 0.09)
            made.hold(1.4 if way.start == 1 else 0)
        made.show("linux/apps", 0.8)
    elif id == "several":
        made = Film(id, (0.45, 0.7)).show("mac/apps", 0.6).move(at["Cadence Player"]).press().show("mac/selected-1", 0.4)
        made.move(at["Fieldbook"], 0.4).press().show("mac/selected", 0.3).move((at["Remove"][0], at["Remove"][1])).keep(2.2)
    elif id == "leftovers":
        made = Film(id, (0.7, 0.4)).show("mac/apps", 0.8).move(at["Remove Inkwell"]).press().show("mac/leftovers", 0.3).move((0.82, 0.56)).keep(3.0)
    elif id == "unsure":
        made = Film(id, (0.82, 0.56)).show("mac/unsure").keep(1.8).move(at["Unsure"]).press().show("mac/unsure-on", 1.3).press().show("mac/unsure", 0.4).move((0.82, 0.56)).hold(0.4)
    elif id == "done":
        made = Film(id, (0.82, 0.56)).show("mac/unsure", 0.7).move(at["Remove"]).press().show("mac/done", 0.6).move(at["Put it back"]).keep(1.1).press().show("mac/restored", 2.4)
    elif id == "history":
        made = Film(id, (0.45, 0.5)).show("mac/done", 0.7).move(HISTORY).press().show("mac/history", 0.6).move(at["Put back"]).keep(2.6)
    elif id == "settings":
        made = Film(id, (0.62, 0.7)).show("mac/settings").keep(1.5).move(at["Quiet uninstallers"]).press().show("mac/settings-on", 1.6).press().show("mac/settings", 0.5).move((0.62, 0.7)).hold(0.4)
    else:
        made = Film(id, None)
        for i, long in enumerate((0.8, 0.3, 0.3, 0.3, 0.5)):
            made.show(f"mac/commands-{i}", long)
        made.show("mac/commands-5").keep(3.4)
    return id, made.save()


FILMS = ("apps", "search", "details", "mac", "linux", "several", "leftovers", "unsure", "gone", "done", "history", "settings", "commands")


def prepare(ground_file):
    global GROUND
    GROUND = ground_file


def main():
    sys.path.insert(0, str(ROOT / "scripts/logo"))
    from make import LOGO
    OUT.mkdir(parents=True, exist_ok=True)

    def data(kind, content):
        return f"data:{kind};base64,{base64.b64encode(content).decode()}"

    def png(picture):
        file = io.BytesIO()
        picture.save(file, "PNG")
        return file.getvalue()

    # One very large logo, a shade lighter than the ground and cut off at the edge.
    large = f'<svg viewBox="16 16 480 480" style="position:absolute;width:115%;left:34%;top:50%;translate:0 -46%;rotate:14deg" fill="rgb{LIGHT}"><path fill-rule="evenodd" d="{LOGO}"/></svg>'
    font = next((ROOT / "site/node_modules/@fontsource-variable/onest/files").glob("onest-latin-wght-normal.woff2"))
    name = re.sub(r"<title>.*?</title>", "", (ROOT / "assets/odduninstaller-name.svg").read_text(encoding="utf-8"))
    style = f"""<style>@font-face {{ font-family: Onest; src: url({data("font/woff2", font.read_bytes())}); font-weight: 100 900; }}
        body {{ margin: 0; height: 100vh; overflow: hidden; position: relative; background: rgb{SOLID}; color: #fff; font-family: Onest; }}</style>"""

    with sync_playwright() as playwright:
        browser = playwright.chromium.launch(headless=True)

        def draw(width, height, what=""):
            page = browser.new_page(viewport={"width": width, "height": height})
            page.set_content(style + large + what)
            page.evaluate("document.fonts.ready")
            taken = page.screenshot()
            page.close()
            return taken

        back = draw(WIDTH, HEIGHT)
        prepare(back)
        with ProcessPoolExecutor(4, initializer=prepare, initargs=(back,)) as work:
            times = dict(work.map(film, FILMS))
        DATA.write_text(json.dumps(times, indent=2) + "\n", encoding="utf-8", newline="\n")

        # What only Windows has.
        for file in ("problems", "problems-still"):
            Film("problems", (0.925, 0.175)).show("windows/10-problems").keep(0).frames[0][0].save(OUT / f"{file}.webp", quality=88, method=6)

        # Windows behind at the left, Linux behind at the right, and a Mac in front. The same for every app of the family.
        three = Image.open(io.BytesIO(draw(2400, 1240))).convert("RGB")
        put(three, shot("windows/20-three", 1059), (70, 70), 60)
        put(three, shot("linux/three", 1059), (1270, 70), 60)
        put(three, shot("mac/three", 1239), (580, 291), 60)
        three.save(OUT / "all-three.webp", quality=86, method=6)

        # Five pictures of one window, for the app at work at the top of the website.
        for i, one in enumerate(("apps", "leftovers", "unsure", "done", "restored"), 1):
            whole = Image.new("RGB", (1880, 1360), SIDEBAR)
            window = shot(f"mac/{one}", 1880)
            whole.paste(window.convert("RGB"), (0, 0), window.getchannel("A"))
            whole.save(OUT / f"demo-{i}.webp", quality=88, method=6)

        # The one that shows when a link is shared, and the top of the README.
        app = data("image/png", png(shot("mac/apps", 1880)))

        def words(width, height):
            unit = width / 1280
            return f"""<div style="position:absolute;left:{70 * unit}px;top:0;height:100%;width:{560 * unit}px;display:grid;align-content:center;gap:{30 * unit}px;font:600 {42 * unit}px/1.25 Onest">
                {name.replace("<svg ", '<svg style="width:100%;height:auto;display:block" ', 1)}
                <div>A free uninstaller for Windows, Mac, and Linux</div></div>
                <img src="{app}" style="position:absolute;left:{700 * unit}px;top:{height * 0.14}px;width:{940 * unit}px;border-radius:{14 * unit}px;box-shadow:0 {20 * unit}px {60 * unit}px rgb(8 11 16 / 0.55)">"""

        Image.open(io.BytesIO(draw(1280, 640, words(1280, 640)))).convert("RGB").save(OUT / "social.png", optimize=True)
        Image.open(io.BytesIO(draw(1920, 720, words(1920, 720)))).convert("RGB").save(ROOT / "assets/readme/banner.webp", quality=90, method=6)
        browser.close()


if __name__ == "__main__":
    main()
