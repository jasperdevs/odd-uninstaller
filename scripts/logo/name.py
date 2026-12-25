"""
The name in the letters of the family, for site/src/components/Logo.tsx and the pictures. The logo is its O.

    python scripts/logo/name.py Oddface-Regular.otf    writes name.txt again, from https://github.com/jasperdevs/odd-suite

Writing it needs fontTools and Playwright, which knows how close together the letters of a font go.
"""
import pathlib
import re
import sys

FILE = pathlib.Path(__file__).with_name("name.txt")
START, TALL = 298, 321  # where the first letter begins next to the logo, and how tall a "d" is, as in OddSnap's name


def name():
    """The path, and where it ends."""
    path = FILE.read_text(encoding="utf-8").strip()
    points = [(kind, re.findall(r"-?[\d.]+", numbers)) for kind, numbers in re.findall(r"([MLHC])([^A-Z]*)", path)]
    return path, max(float(x) for kind, numbers in points for x in (numbers if kind == "H" else numbers[::2]))


def draw(font, text="ddUninstaller"):
    import base64

    from fontTools.pens.boundsPen import BoundsPen
    from fontTools.pens.svgPathPen import SVGPathPen
    from fontTools.pens.transformPen import TransformPen
    from fontTools.ttLib import TTFont
    from playwright.sync_api import sync_playwright

    known = TTFont(font)
    glyphs, names, unit = known.getGlyphSet(), known.getBestCmap(), known["head"].unitsPerEm
    with sync_playwright() as playwright:
        browser = playwright.chromium.launch(headless=True)
        page = browser.new_page()
        page.set_content(f"""<style>@font-face{{font-family:O;src:url(data:font/otf;base64,{base64.b64encode(pathlib.Path(font).read_bytes()).decode()})}}</style><span style="font:{unit}px O;white-space:pre">{text}</span>""")
        page.evaluate("document.fonts.ready")
        lefts = page.evaluate("""() => { const text = document.querySelector("span").firstChild, range = document.createRange();
            return [...text.data].map((_, i) => { range.setStart(text, i); range.setEnd(text, i + 1); return range.getBoundingClientRect().left; }); }""")
        browser.close()
    bounds = BoundsPen(glyphs)
    glyphs[names[ord(text[0])]].draw(bounds)
    scale = TALL / bounds.bounds[3]
    pen = SVGPathPen(glyphs, ntos=lambda n: f"{n:.1f}".rstrip("0").rstrip("."))
    for letter, left in zip(text, lefts):
        glyphs[names[ord(letter)]].draw(TransformPen(pen, (scale, 0, 0, -scale, START + (left - lefts[0] - bounds.bounds[0]) * scale, 0)))
    return pen.getCommands()


if __name__ == "__main__":
    FILE.write_text(draw(sys.argv[1]) + "\n", encoding="utf-8")
    print(FILE.read_text(encoding="utf-8"))
