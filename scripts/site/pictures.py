"""
Makes the pictures of the website from those that the window tests take of the app.

    ODDUNINSTALLER_TEST_PICTURES=folder  dotnet test ...    (the two projects with windows, and the engine's)
    python scripts/site/pictures.py folder

Needs Pillow and Playwright, whose browser stays hidden.
"""
import base64
import html
import io
import pathlib
import shutil
import sys
from concurrent.futures import ThreadPoolExecutor

from PIL import Image, ImageDraw
from playwright.sync_api import sync_playwright

ROOT = pathlib.Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts/logo"))
from make import LOGO, TILE  # noqa: E402
from name import name  # noqa: E402

SHOTS, OUT = pathlib.Path(sys.argv[1]), ROOT / "site/public/assets/site"
WORD, END = name()

# The system draws its own buttons on a window, which the tests have none of.
LIGHTS = "".join(f'<circle cx="{20 + i * 20}" cy="16" r="6" fill="{color}"/>' for i, color in enumerate(("#ff5f57", "#febc2e", "#28c840")))


def data(path):
    return f"data:image/png;base64,{base64.b64encode(pathlib.Path(path).read_bytes()).decode()}"


def window(shot, width, style=""):
    """The window of a picture. All were 940 by 680 units large."""
    buttons = f'<svg viewBox="0 0 940 680" style="position:absolute;inset:0">{LIGHTS}</svg>' if shot.startswith("mac") else ""
    return f'<div class="window" style="width:{width}px;{style}"><img src="{data(SHOTS / (shot + ".png"))}">{buttons}</div>'


def terminal(width, style=""):
    lines = (SHOTS / "commands.txt").read_text(encoding="utf-8").strip().split("\n")
    lines = lines[:8] + lines[-4:]
    text = "\n".join(f"<i>{html.escape(line)}</i>" if line.startswith("    ") else html.escape(line) for line in lines)
    return f'<div class="window terminal" style="width:{width}px;{style}"><b>Terminal</b><pre><u>&gt;</u> OddUninstaller leftovers Inkwell\n\n{text}</pre></div>'


# What each picture shows. A larger window runs over an edge, so that its text can be read.
PICTURES = {
    "apps": window("windows-dark-1-apps", 960),
    "search": window("windows-dark-12-search", 1320, "left:70px;top:70px"),
    "mac": window("mac-dark-1-apps", 960),
    "linux": window("linux-dark-1-apps", 960),
    "several": window("windows-dark-5-selected", 1300, "right:60px;bottom:60px"),
    "problems": window("windows-light-10-problems", 1300, "left:70px;top:70px"),
    "leftovers": window("windows-dark-2-leftovers", 1300, "right:60px;top:60px"),
    "unsure": window("windows-dark-13-unsure", 1300, "right:60px;bottom:60px"),
    "done": window("windows-dark-3-done", 960),
    "history": window("windows-dark-4-history", 1300, "right:60px;top:70px"),
    "settings": window("windows-dark-6-settings", 960),
    "commands": terminal(1040),
}
THREE = window("windows-dark-1-apps", 1010, "left:70px;top:70px") + window("linux-dark-1-apps", 1010, "right:70px;top:70px") + window("mac-dark-1-apps", 1100, "left:650px;top:290px")
BANNER = f"""<svg viewBox="16 16 480 480" style="position:absolute;left:-90px;bottom:-190px;width:560px;rotate:14deg" fill="#1b44d2"><path fill-rule="evenodd" d="{LOGO}"/></svg>
<svg viewBox="16 16 480 480" style="position:absolute;right:-120px;top:-170px;width:560px;rotate:-14deg" fill="#1b44d2"><path fill-rule="evenodd" d="{LOGO}"/></svg>"""
SOCIAL = f"""<div style="display:grid;justify-items:center;gap:26px;color:#fff;text-align:center;font:600 40px Onest,'Segoe UI',sans-serif">
<svg width="940" viewBox="-104 -338 {round(END) + 110} 436" fill="#fff"><g transform="translate(-111 -351) scale(0.8)"><path fill-rule="evenodd" d="{LOGO}"/></g><path fill-rule="evenodd" d="{WORD}"/></svg>
A free uninstaller for Windows, Mac, and Linux</div>"""

FONT = next((ROOT / "site/node_modules/@fontsource-variable/onest/files").glob("onest-latin-wght-normal.woff2"))
STYLE = f"""
@font-face {{ font-family: Onest; src: url(data:font/woff2;base64,{base64.b64encode(FONT.read_bytes()).decode()}); font-weight: 100 900; }}
body {{ margin: 0; height: 100vh; display: grid; place-items: center; overflow: hidden; background: {TILE}; position: relative; }}
.back {{ position: absolute; width: 135%; left: -17%; top: 50%; translate: 0 -50%; rotate: -14deg; opacity: 0.07; fill: #fff; }}
.window {{ position: relative; border-radius: 12px; overflow: hidden; box-shadow: 0 30px 70px rgb(3 10 60 / 0.55), 0 0 0 1px rgb(255 255 255 / 0.16); }}
.window[style*="top:"], .window[style*="bottom:"] {{ position: absolute; }}
.window > img {{ display: block; width: 100%; }}
.terminal {{ background: #14171a; color: #f1f3f5; font: 19px/1.55 "Cascadia Mono", Consolas, monospace; }}
.terminal b {{ display: block; padding: 12px 20px; background: #24282d; font: 600 16px "Segoe UI", sans-serif; }}
.terminal pre {{ margin: 0; padding: 22px 26px 30px; font: inherit; white-space: pre-wrap; }}
.terminal i {{ color: #a2abb5; font-style: normal; }} .terminal u {{ color: #8ea6ff; text-decoration: none; }}
"""


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    work = ThreadPoolExecutor(4)
    waiting = []
    for system in ("windows", "mac", "linux"):
        for look in ("light", "dark"):
            for i, page in enumerate(("1-apps", "2-leftovers", "13-unsure", "3-done", "4-history"), 1):
                shot = Image.open(SHOTS / f"{system}-{look}-{page}.png").convert("RGB")
                if system == "mac":
                    large = shot.resize((shot.width * 2, shot.height * 2))
                    draw = ImageDraw.Draw(large)
                    for n, color in enumerate(("#ff5f57", "#febc2e", "#28c840")):
                        x, y, r = (20 + n * 20) * 3, 16 * 3, 18
                        draw.ellipse((x - r, y - r, x + r, y + r), fill=color)
                    shot.paste(large.crop((0, 0, 260, 96)).resize((130, 48), Image.LANCZOS), (0, 0))
                waiting.append(work.submit(shot.save, OUT / f"demo-{system}-{look}-{i}.webp", quality=88, method=5))
    with sync_playwright() as playwright:
        browser = playwright.chromium.launch(headless=True)

        def take(what, width, height, back=True):
            page = browser.new_page(viewport={"width": width, "height": height})
            page.set_content(f'<style>{STYLE}</style>{f"""<svg class="back" viewBox="16 16 480 480"><path fill-rule="evenodd" d="{LOGO}"/></svg>""" if back else ""}{what}')
            page.evaluate("document.fonts.ready")
            taken = Image.open(io.BytesIO(page.screenshot())).convert("RGB")
            page.close()
            return taken

        for id, what in PICTURES.items():
            waiting.append(work.submit(take(what, 1200, 800).save, OUT / f"{id}.webp", quality=86, method=5))
        waiting.append(work.submit(take(THREE, 2400, 1240).save, OUT / "all-three.webp", quality=84, method=5))
        take(SOCIAL, 1280, 640).save(OUT / "social.png", optimize=True)
        take(BANNER + SOCIAL.replace("940", "1240", 1).replace("600 40px", "500 48px").replace('style="display', 'style="position:relative;display'), 1920, 720, back=False).save(ROOT / "assets/readme/banner.webp", quality=88, method=5)
        browser.close()
    for one in waiting:
        one.result()
    # The logo files come from scripts/logo/make.py.
    square = Image.open(ROOT / "assets/odduninstaller-square.png").convert("RGBA")
    for size in (192, 512):
        square.resize((size, size), Image.LANCZOS).save(OUT / f"icon-{size}.png", optimize=True)
    shutil.copy(ROOT / "src/OddUninstaller/Assets/odduninstaller.ico", OUT / "favicon.ico")


if __name__ == "__main__":
    main()
