"""Draws, checks and builds the logos of the Odd family. Needs Python 3.10+, Pillow and numpy.

    python logo.py draw  shape.json logo.svg --name OddZip   a logo from a list of corners (see oddsnap.json)
    python logo.py color old.svg new.svg --name OddZip       the same logo on the tile of that app
    python logo.py check logo.svg --name OddZip              holds a logo (svg or square png) against the rules in ../logo.md
    python logo.py build logo.svg folder --name OddZip       every file an app and its website need
    python logo.py compare a.svg b.svg ... out.png           several logos next to each other at 256, 32 and 16 px

The name decides the color. Without one, "check" looks the tile's color up in the table and says whose it is.
An app that is not in the table yet takes --color "#5f7a0a" as well.

All sizes are in pixels of a tile of 1024 x 1024. "check" ends with exit code 1 when a rule is broken.
"""
import argparse, io, json, math, os, re, struct, sys
import xml.etree.ElementTree as ET
import numpy as np
from PIL import Image, ImageDraw

# The tile of every app, and the shade for large shapes on it. ../build.py writes this from ../tokens.json.
COLORS = {
    "OddSnap": ("#0b2fb8", "#1b44d2"),
    "OddConverter": ("#d9480f", "#d54407"),
    "OddPDFs": ("#c2141b", "#d6302e"),
    "OddClipboard": ("#0a7d45", "#1e874f"),
    "OddZip": ("#b87900", "#a26a06"),
    "OddUninstaller": ("#4b5563", "#5a6473"),
    "OddVoice": ("#6d28c9", "#7c3ddc"),
    "OddExplorer": ("#067a94", "#18819c"),
    "OddDownloader": ("#c81e78", "#d63084"),
    "OddSuite": ("#15161a", "#272930"),
}
WHITE = (255, 255, 255)
TILE, TILE_RADIUS = 1024, 232
MAC_TILE, MAC_RADIUS = 824, 187          # Apple's grid: the same tile, smaller, in the middle of 1024
OUTER, INNER, HOLE = 21, 31, 24          # the three corner radii
ICO_SIZES = (16, 20, 24, 32, 40, 48, 64, 128, 256)


# ---------------------------------------------------------------- drawing

def corner_path(corners, radius, inner):
    """A closed path through [x, y] or [x, y, r], with every corner rounded. Corners that go in get the inner radius."""
    points = [(c[0], c[1]) for c in corners]
    area = sum(a[0] * b[1] - b[0] * a[1] for a, b in zip(points, points[1:] + points[:1]))
    out = []
    for i, c in enumerate(corners):
        (x0, y0), (x, y), (x1, y1) = points[i - 1], points[i], points[(i + 1) % len(points)]
        ax, ay, bx, by = x - x0, y - y0, x1 - x, y1 - y
        la, lb = math.hypot(ax, ay), math.hypot(bx, by)
        turn = math.atan2(ax * by - ay * bx, ax * bx + ay * by)
        r = c[2] if len(c) > 2 else radius if turn * area > 0 else inner
        cut = min(abs(math.tan(turn / 2)) * r, la * 0.499, lb * 0.499)
        r = cut / abs(math.tan(turn / 2)) if abs(turn) > 1e-6 else 0
        start, end = (x - ax / la * cut, y - ay / la * cut), (x + bx / lb * cut, y + by / lb * cut)
        out.append(f"{'L' if out else 'M'}{start[0]:.1f} {start[1]:.1f}A{r:.1f} {r:.1f} 0 0 {int(turn > 0)} {end[0]:.1f} {end[1]:.1f}")
    return "".join(out) + "Z"


def shape_path(shape):
    outline = shape["outline"]
    if shape.get("mirror") == "x":       # the right half was given, from top to bottom
        outline = outline + [[TILE - c[0], *c[1:]] for c in reversed(outline)]
    path = corner_path(outline, shape.get("outer", OUTER), shape.get("inner", INNER))
    for hole in shape.get("holes", []):
        path += corner_path(hole, shape.get("hole", HOLE), shape.get("hole", HOLE))
    return path


def color_of(name, color=None):
    """The color of an app as #rrggbb, or None without a name."""
    if color:
        if not rgb(color): sys.exit(f"{color} is not a color like #0b2fb8")
        return hexa(rgb(color))
    if not name: return None
    known = {n.lower(): c for n, (c, _) in COLORS.items()}
    if name.lower() not in known: sys.exit(f"{name} has no color yet. Known: {', '.join(COLORS)}. For a new app add --color.")
    return known[name.lower()]


def logo_svg(path, color, size=TILE):
    ground = f'<rect width="{TILE}" height="{TILE}" rx="{TILE_RADIUS}" fill="{color}"/>'
    return (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {TILE} {TILE}" width="{size}" height="{size}">{ground}'
            f'<path fill="#fff" fill-rule="evenodd" d="{path}"/></svg>\n')


# ---------------------------------------------------------------- reading

def arc(x0, y0, rx, ry, angle, large, sweep, x, y):
    """Points of an SVG arc."""
    if not rx or not ry or (x0 == x and y0 == y):
        return [(x, y)]
    rx, ry, f = abs(rx), abs(ry), math.radians(angle)
    c, s = math.cos(f), math.sin(f)
    dx, dy = (x0 - x) / 2, (y0 - y) / 2
    a, b = c * dx + s * dy, -s * dx + c * dy
    k = (a / rx) ** 2 + (b / ry) ** 2
    if k > 1:
        rx, ry = rx * k ** 0.5, ry * k ** 0.5
    q = max(0, (rx * ry) ** 2 / ((rx * b) ** 2 + (ry * a) ** 2) - 1) ** 0.5 * (-1 if large == sweep else 1)
    cx1, cy1 = q * rx * b / ry, -q * ry * a / rx
    cx, cy = c * cx1 - s * cy1 + (x0 + x) / 2, s * cx1 + c * cy1 + (y0 + y) / 2
    t0 = math.atan2((b - cy1) / ry, (a - cx1) / rx)
    t1 = math.atan2((-b - cy1) / ry, (-a - cx1) / rx)
    d = t1 - t0
    if sweep and d < 0: d += 2 * math.pi
    if not sweep and d > 0: d -= 2 * math.pi
    n = max(2, int(abs(d) * 16))
    return [(cx + rx * math.cos(t0 + d * i / n) * c - ry * math.sin(t0 + d * i / n) * s,
             cy + rx * math.cos(t0 + d * i / n) * s + ry * math.sin(t0 + d * i / n) * c) for i in range(1, n + 1)]


def flatten(d):
    """The closed lines of an SVG path."""
    tokens = re.findall(r"[MmLlHhVvCcSsQqTtAaZz]|[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?", d)
    lines, line, i, command, x, y, last = [], [], 0, "", 0.0, 0.0, None
    need = dict(M=2, L=2, H=1, V=1, C=6, S=4, Q=4, T=2, A=7, Z=0)
    while i < len(tokens):
        if tokens[i].isalpha():
            command = tokens[i]; i += 1
        kind, relative = command.upper(), command.islower()
        v = [float(t) for t in tokens[i:i + need[kind]]]; i += need[kind]
        ox, oy = (x, y) if relative else (0, 0)
        if kind == "Z":
            if line: lines.append(line); x, y = line[0]
            line, last = [], None
            continue
        if kind == "M":
            if line: lines.append(line)
            x, y = v[0] + ox, v[1] + oy; line, last = [(x, y)], None
            command = "l" if relative else "L"
            continue
        if not line: line = [(x, y)]
        if kind == "L": x, y, last = v[0] + ox, v[1] + oy, None; line.append((x, y))
        elif kind == "H": x, last = v[0] + ox, None; line.append((x, y))
        elif kind == "V": y, last = v[0] + oy, None; line.append((x, y))
        elif kind == "A": line += arc(x, y, v[0], v[1], v[2], int(v[3]), int(v[4]), v[5] + ox, v[6] + oy); (x, y), last = line[-1], None
        else:
            p = [(v[j] + ox, v[j + 1] + oy) for j in range(0, len(v), 2)]
            if kind in "ST": p.insert(0, (2 * x - last[0], 2 * y - last[1]) if last else (x, y))
            start = (x, y)
            for j in range(1, 17):
                t = j / 16; u = 1 - t
                w = (u ** 3, 3 * u * u * t, 3 * u * t * t, t ** 3) if len(p) == 3 else (u * u, 2 * u * t, t * t)
                line.append(tuple(sum(a * q[k] for a, q in zip(w, [start, *p])) for k in (0, 1)))
            (x, y), last = p[-1], p[-2]
    if line: lines.append(line)
    return lines


def matrix(text):
    m = np.eye(3)
    for name, args in re.findall(r"(\w+)\s*\(([^)]*)\)", text or ""):
        v = [float(t) for t in re.findall(r"[-+.\deE]+", args)]
        t = np.eye(3)
        if name == "translate": t[0, 2], t[1, 2] = v[0], v[1] if len(v) > 1 else 0
        elif name == "scale": t[0, 0], t[1, 1] = v[0], v[-1]
        elif name == "matrix": t[:2] = np.array(v).reshape(3, 2).T
        elif name == "rotate":
            a = math.radians(v[0]); c, s = math.cos(a), math.sin(a)
            t[:2, :2] = [[c, -s], [s, c]]
            if len(v) == 3:
                move, back = np.eye(3), np.eye(3)
                move[:2, 2], back[:2, 2] = v[1:], [-v[1], -v[2]]
                t = move @ t @ back
        else: sys.exit(f"transform {name}() is not supported: write the points out")
        m = m @ t
    return m


class Logo:
    """The white shape as closed lines on a 1024 tile, or the pixels of a png."""

    def __init__(self, file):
        self.lines, self.colors, self.problems, self.pixels, self.ground = [], set(), [], None, None
        if file.lower().endswith(".svg"): self.read_svg(file)
        else:
            self.pixels = Image.open(file).convert("RGBA")
            p = np.asarray(self.pixels).reshape(-1, 4)
            found, count = np.unique(p[(p[:, 3] == 255) & (p[:, :3].min(1) < 200)][:, :3], axis=0, return_counts=True)
            self.ground = tuple(int(v) for v in found[count.argmax()]) if len(found) else (0, 0, 0)

    def read_svg(self, file):
        root = ET.parse(file).getroot()
        box = [float(v) for v in re.findall(r"[-.\d]+", root.get("viewBox", ""))] or [0, 0, TILE, TILE]
        to_tile = np.diag([TILE / box[2], TILE / box[3], 1]) @ np.array([[1, 0, -box[0]], [0, 1, -box[1]], [0, 0, 1]])
        self.radius = None

        def walk(node, m, fill):
            tag = node.tag.split("}")[-1]
            if node.get("id") == "guides" or tag in ("defs", "title", "desc"): return
            style = dict(p.split(":", 1) for p in node.get("style", "").replace(" ", "").split(";") if ":" in p)
            fill = style.get("fill", node.get("fill", fill))
            m = m @ matrix(node.get("transform"))
            for bad in ("filter", "opacity", "stroke", "mask"):
                if (node.get(bad) or style.get(bad) or "none") != "none": self.problems.append(f'<{tag}> has {bad}: a logo is only filled shapes')
            if tag not in ("svg", "g"):
                self.colors.add(fill)
                if tag == "rect" and self.ground is None and not self.lines and rgb(fill) not in (None, WHITE):
                    self.ground = rgb(fill)
                    self.radius = float(node.get("rx", 0)) * m[0, 0]
                    size = [float(node.get(k, 0)) for k in ("width", "height")]
                    if abs(size[0] * m[0, 0] - TILE) > 1 or abs(size[1] * m[1, 1] - TILE) > 1: self.problems.append("the tile does not fill the picture")
                elif tag == "path":
                    if self.ground is None and not self.lines and rgb(fill) not in (None, WHITE): self.ground, self.radius = rgb(fill), self.path_radius(node.get("d"), m)
                    elif rgb(fill) == WHITE:
                        self.lines += [[tuple((m @ [x, y, 1])[:2]) for x, y in line] for line in flatten(node.get("d"))]
                    else: self.problems.append(f"a path in {fill}: cut the hole out of the white shape (fill-rule evenodd) instead of painting over it")
                else: self.problems.append(f"<{tag}> is not a path: join everything into one white path")
            for child in node: walk(child, m, fill)
        walk(root, to_tile, "#000")

    def path_radius(self, d, m):
        points = [m @ [x, y, 1] for line in flatten(d) for x, y in line]
        top = [p[0] for p in points if p[1] < 0.5]
        return min(top) if top else None

    def mask(self, size=TILE, scale=(1, 1), move=(0, 0), oversample=4):
        """How much of every pixel is white, 0 to 1. scale is around the middle, move is in pixels of the result."""
        if self.pixels is not None:
            p = np.asarray(self.pixels.resize((size, size), Image.LANCZOS)).astype(float)
            return toward_white(p[..., :3], self.ground) * (p[..., 3] / 255)
        k = size / TILE * oversample
        half = size * oversample / 2
        total = np.zeros((size * oversample,) * 2, bool)
        for line in self.lines:
            im = Image.new("1", total.shape)
            ImageDraw.Draw(im).polygon([((x - TILE / 2) * k * scale[0] + half + move[0] * oversample - 0.5,
                                         (y - TILE / 2) * k * scale[1] + half + move[1] * oversample - 0.5) for x, y in line], fill=1)
            total ^= np.asarray(im)
        return total.reshape(size, oversample, size, oversample).mean((1, 3))


def rgb(text):
    text = (text or "").lower().lstrip("#")
    if text == "white": return WHITE
    if len(text) == 3: text = "".join(c * 2 for c in text)
    return tuple(int(text[i:i + 2], 16) for i in (0, 2, 4)) if re.fullmatch("[0-9a-f]{6}", text) else None


def hexa(color):
    return "#" + "".join(f"{v:02x}" for v in color)


def toward_white(pixels, ground):
    """How far every pixel is on the way from the ground to white, 0 to 1."""
    way = np.array(WHITE) - np.array(ground, float)
    return np.clip(((pixels - np.array(ground)) @ way) / (way @ way), 0, 1)


# ---------------------------------------------------------------- checking

def count_near(mask, radius):
    """For every pixel, how many pixels of mask are within radius."""
    n = mask.shape[0] + 2 * int(radius) + 4
    n = 1 << math.ceil(math.log2(n))
    r = int(radius)
    y, x = np.ogrid[-r:r + 1, -r:r + 1]
    disk = (x * x + y * y <= radius * radius).astype(float)
    a = np.zeros((n, n)); a[:mask.shape[0], :mask.shape[1]] = mask
    b = np.zeros((n, n)); b[:2 * r + 1, :2 * r + 1] = disk
    full = np.fft.irfft2(np.fft.rfft2(a) * np.fft.rfft2(b), (n, n))
    return full[r:r + mask.shape[0], r:r + mask.shape[1]], disk.sum()


def grow(mask, radius):
    return count_near(mask, radius)[0] > 0.5


def opened(mask, radius):
    """What is left of mask where a disk of that radius fits into it."""
    near, full = count_near(mask, radius)
    return grow(near > full - 0.5, radius) & mask


def parts(mask):
    """The connected parts of a mask, as (size, middle x, middle y), the largest first."""
    ys, xs = np.nonzero(mask)
    todo = set(zip(ys.tolist(), xs.tolist()))
    found = []
    while todo:
        start = todo.pop(); stack, seen = [start], [start]
        while stack:
            y, x = stack.pop()
            for q in ((y + 1, x), (y - 1, x), (y, x + 1), (y, x - 1)):
                if q in todo: todo.remove(q); stack.append(q); seen.append(q)
        a = np.array(seen); found.append((len(seen), a[:, 1].mean(), a[:, 0].mean()))
    return sorted(found, reverse=True)


def widest_gap(mask, limits):
    """The largest of the limits at which every part of mask is still that wide."""
    for width in limits:
        lost = mask & ~opened(mask, width / 2)
        # Corners are always lost. A part that is too thin loses pieces that a disk of a third of the width has no room to miss.
        if not any(size > width * width * 0.35 for size, *_ in parts(lost)): return width
    return 0


def measure(logo):
    white = logo.mask() > 0.5
    ys, xs = np.nonzero(white)
    left, right, top, bottom = xs.min(), TILE - 1 - xs.max(), ys.min(), TILE - 1 - ys.max()
    small = logo.mask(256) > 0.5
    # Ground that is closed in by white.
    flood = Image.fromarray((np.pad(small, 1) * 255).astype("uint8")).copy()
    ImageDraw.floodfill(flood, (0, 0), 128)
    inside = (np.asarray(flood) == 0)[1:-1, 1:-1]
    holes = [p for p in parts(inside) if p[0] > 8]
    rays = parts((lambda m: m & ~opened(m, 17))(small | inside))
    # Raster corners always lose a pixel or two, so only pieces of some size are sharp corners.
    sharp_out = [p for p in parts(white & ~opened(white, 13)) if p[0] > 14]
    ground = ~white
    sharp_in = [p for p in parts(ground & ~opened(np.pad(ground, 60, constant_values=True), 9)[60:-60, 60:-60]) if p[0] > 10]
    return dict(margins=(int(left), int(right), int(top), int(bottom)), size=(int(xs.max() - xs.min() + 1), int(ys.max() - ys.min() + 1)),
                share=float(white.mean()), middle=(float(xs.mean()), float(ys.mean())), parts=parts(small), holes=holes,
                rays=[p for p in rays if p[0] > 90], sharp_out=sharp_out, sharp_in=sharp_in, thin=widest_gap(small, (16, 14, 12, 10, 8, 6, 4)) * 4)


def check(file, color=None, say=print):
    """Prints what is right and wrong. Without a color the tile may have that of any app. Returns whether no rule is broken."""
    logo = Logo(file)
    broken = []
    has = hexa(logo.ground) if logo.ground else None
    owner = next((n for n, (c, _) in COLORS.items() if c == has), None)

    def rule(good, text, strict=True):
        say(f"  {'ok  ' if good else 'FAIL' if strict else 'look'}  {text}")
        if strict and not good: broken.append(text)

    say(file)
    if color: rule(has == color, f"the tile is {has}" + ("" if has == color else f", must be {color}: logo.py color changes it"))
    else: rule(owner, f"the tile is {has}, " + (f"the color of {owner}" if owner else "which no app has. Say which app it is with --name"))
    if logo.pixels is None:
        others = sorted(str(c) for c in logo.colors if rgb(c) not in (logo.ground, WHITE))
        rule(not others, "only the color of the tile and white" + (f", but found {', '.join(others)}" if others else ""))
        for p in logo.problems: rule(False, p)
        rule(logo.radius is not None and abs(logo.radius - TILE_RADIUS) <= 6, f"tile: corner radius {logo.radius and round(logo.radius)}, must be {TILE_RADIUS} (22.66 %)")
        if not logo.lines: sys.exit("  FAIL  no white path found")
    else:
        w, h = logo.pixels.size
        rule(w == h, f"square: {w} x {h}")
        p = np.asarray(logo.pixels).astype(int).reshape(-1, 4)
        solid = p[p[:, 3] == 255][:, :3]
        # Pixels on an edge are a mix of the two colors: they have to lie on the line between them.
        t = toward_white(solid, logo.ground)[:, None]
        off = np.abs(solid - (np.array(logo.ground) + t * (np.array(WHITE) - logo.ground))).max(1)
        rule((off > 12).mean() < 0.005, f"only the color of the tile and white: {(off > 12).mean():.2%} of the pixels are another color")
        exact = (solid == logo.ground).all(1).mean()
        rule(exact > 0.5, f"one flat color: {exact:.0%} of the picture is exactly {has}")
        opaque = np.asarray(logo.pixels)[..., 3] > 127
        r = math.sqrt(max(0, 1 - opaque.mean()) / (4 - math.pi)) * TILE
        rule(abs(r - TILE_RADIUS) <= 8, f"tile: corner radius {r:.0f}, must be {TILE_RADIUS} (22.66 %)")
    m = measure(logo)
    l, r, t, b = m["margins"]
    rule(len(m["parts"]) == 1, f"one white shape: {len(m['parts'])}")
    rule(len(m["holes"]) >= 1, f"a hole: {len(m['holes'])}")
    rule(min(l, r) >= 92 and min(t, b) >= 92, f"margins at least 92: left {l}, right {r}, top {t}, bottom {b}")
    rule(m["size"][0] >= 700 or m["size"][1] >= 700, f"large enough: {m['size'][0]} x {m['size'][1]}, one side at least 700")
    rule(0.22 <= m["share"] <= 0.38, f"weight: {m['share']:.0%} of the tile is white, 22 to 38 % (OddSnap 29 %)")
    rule(len(m["rays"]) >= 4, f"rays that stick out: {len(m['rays'])}, at least 4 (OddSnap 8)")
    rule(m["thin"] >= 40, f"thinnest white part: about {m['thin']}, at least 40")
    rule(not m["sharp_out"], "rounded corners outside" + "".join(f", sharp at {x:.0f} {y:.0f}" for _, x, y in m["sharp_out"][:4]))
    rule(not m["sharp_in"], "rounded corners inside" + "".join(f", sharp at {x:.0f} {y:.0f}" for _, x, y in m["sharp_in"][:4]))
    if m["holes"]:
        hole = sum(p[0] for p in m["holes"]) * 16
        rule(hole >= 20000, f"the hole stays open at 16 px: {hole / TILE ** 2:.1%} of the tile, at least 1.9 % (OddSnap 7.2 %)")
        rule(len(m["holes"]) <= 2, f"not more than two holes: {len(m['holes'])} (OddSuite's four are the one exception)", strict=False)
    rule(abs(l - r) <= 60 and abs(t - b) <= 60, "in the middle of the tile", strict=False)
    x, y = m["middle"]
    rule(abs(x - 512) <= 30 and abs(y - 512) <= 45, f"the weight is in the middle: {x:.0f} {y:.0f}", strict=False)
    say(f"  {'This logo passes.' if not broken else f'{len(broken)} broken.'}" + " Now look at it beside OddSnap's: logo.py compare")
    return not broken


# ---------------------------------------------------------------- building

def fitted(logo, size):
    """The white shape for a small size: a little larger, and moved so that its edges lie on whole pixels, as in OddSnap's icon."""
    if size > 32 or logo.pixels is not None: return logo.mask(size, oversample=max(4, 512 // size))
    plain = logo.mask(TILE, oversample=1) > 0.5
    ys, xs = np.nonzero(plain)
    room = min((TILE / 2 - 64) / max(512 - xs.min(), xs.max() - 511), 1.11), min((TILE / 2 - 64) / max(512 - ys.min(), ys.max() - 511), 1.11)
    symmetric = [np.mean(plain != np.flip(plain, a)) < 0.004 for a in (1, 0)]
    best = None
    for sx in np.linspace(1, max(1, room[0]), 8):
        for sy in np.linspace(1, max(1, room[1]), 8):
            for dx in (0,) if symmetric[0] else (-0.4, -0.2, 0, 0.2, 0.4):
                for dy in (0,) if symmetric[1] else (-0.4, -0.2, 0, 0.2, 0.4):
                    a = logo.mask(size, (sx, sy), (dx, dy), 8)
                    if symmetric[0]: a = (a + a[:, ::-1]) / 2
                    if symmetric[1]: a = (a + a[::-1]) / 2
                    middle = a[size // 5:-size // 5, size // 5:-size // 5]
                    blur = (a * (1 - a)).sum() + 2 * (middle * (1 - middle)).sum() + 0.6 * size * abs(sx - sy) + 0.05 * size * (1.11 - sx)
                    if best is None or blur < best[0]: best = blur, a
    # A small push away from grey keeps the hole open.
    return np.clip((best[1] - 0.5) * 1.35 + 0.5, 0, 1)


def corners(size, side, radius, oversample=8):
    """A rounded square of side in the middle of size."""
    n = size * oversample
    im = Image.new("L", (n, n))
    a = (size - side) / 2 * oversample
    ImageDraw.Draw(im).rounded_rectangle((a, a, n - a - 1, n - a - 1), radius * oversample, 255)
    return np.asarray(im.resize((size, size), Image.BOX)) / 255


def tile(logo, size, mac=False, full=False):
    """The logo on its tile. mac: with Apple's margin. full: no round corners, for systems that cut them themselves."""
    side = size * MAC_TILE / TILE if mac else size
    white = fitted(logo, size) if not mac else logo.mask(size, (MAC_TILE / TILE,) * 2, oversample=4 if size > 128 else 8)
    alpha = np.ones((size, size)) if full else corners(size, side, side * TILE_RADIUS / TILE)
    out = np.zeros((size, size, 4))
    ground = np.array(logo.ground or (0, 0, 0))
    out[..., :3] = ground + white[..., None] * (np.array(WHITE) - ground)
    out[..., 3] = alpha * 255
    return Image.fromarray(out.round().astype("uint8"))


def glyph(logo, width, height, color, margin):
    """Only the shape, for trays and menu bars, as wide or as high as fits. It has no tile, so it uses the whole room."""
    big = logo.mask(TILE)
    ys, xs = np.nonzero(big > 0.5)
    crop = Image.fromarray((big[ys.min():ys.max() + 1, xs.min():xs.max() + 1] * 255).astype("uint8"))
    k = min((width - 2 * margin) / crop.width, (height - 2 * margin) / crop.height)
    w, h = max(1, round(crop.width * k)), max(1, round(crop.height * k))
    small = crop.resize((w, h), Image.LANCZOS)
    alpha = Image.new("L", (width, height)); alpha.paste(small, ((width - w) // 2, (height - h) // 2))
    out = Image.new("RGBA", (width, height), (*color, 0)); out.putalpha(alpha)
    return out


def png(image):
    f = io.BytesIO(); image.save(f, "PNG", optimize=True); return f.getvalue()


def ico(images):
    data = [png(i) for i in images]
    head, at = struct.pack("<HHH", 0, 1, len(data)), 6 + 16 * len(data)
    for i, d in zip(images, data):
        head += struct.pack("<BBBBHHII", i.width % 256, i.height % 256, 0, 0, 1, 32, len(d), at); at += len(d)
    return head + b"".join(data)


def icns(logo):
    kinds = [(b"icp4", 16), (b"icp5", 32), (b"icp6", 64), (b"ic07", 128), (b"ic08", 256), (b"ic09", 512), (b"ic10", 1024),
             (b"ic11", 32), (b"ic12", 64), (b"ic13", 256), (b"ic14", 512)]
    made = {s: png(tile(logo, s, mac=True)) for s in {s for _, s in kinds}}
    body = b"".join(k + struct.pack(">I", len(made[s]) + 8) + made[s] for k, s in kinds)
    return b"icns" + struct.pack(">I", len(body) + 8) + body


def path_of(logo):
    return "".join("M" + "L".join(f"{x:.1f} {y:.1f}" for x, y in line) + "Z" for line in logo.lines)


def build(file, folder, name, color):
    logo, low = Logo(file), name.lower()
    if logo.pixels is not None: sys.exit("build needs the svg")
    if not check(file, color): sys.exit("Fix what is broken first.")
    lighter = next((l for c, l in COLORS.values() if c == color), hexa(round(v + (255 - v) * 0.1) for v in rgb(color)))
    path = path_of(logo)
    ys, xs = np.nonzero(logo.mask() > 0.5)
    x0, x1, y0, y1 = xs.min(), xs.max() + 1, ys.min(), ys.max() + 1
    bare = f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="{x0} {y0} {x1 - x0} {y1 - y0}"><path fill="currentColor" fill-rule="evenodd" d="{path}"/></svg>\n'
    files = {
        f"{low}-square.svg": logo_svg(path, color), f"{low}-square.png": png(tile(logo, 1024)),
        f"app/{low}.ico": ico([tile(logo, s) for s in ICO_SIZES]), f"app/{low}.icns": icns(logo),
        **{f"app/linux/{s}x{s}/{low}.png": png(tile(logo, s)) for s in (16, 24, 32, 48, 64, 128, 256, 512)},
        f"app/linux/scalable/{low}.svg": logo_svg(path, color), f"app/linux/symbolic/{low}-symbolic.svg": bare.replace("currentColor", "#000"),
        f"app/{low}_on_dark.png": png(glyph(logo, 256, 256, WHITE, 0)), f"app/{low}_on_light.png": png(glyph(logo, 256, 256, (0, 0, 0), 0)),
        **{f"app/tray/{shade}-{s}.png": png(glyph(logo, s, s, color, 0)) for s in (16, 20, 24, 32, 48) for shade, color in (("white", WHITE), ("black", (0, 0, 0)))},
        "app/mac/menuTemplate.png": png(glyph(logo, 22, 18, (0, 0, 0), 1)), "app/mac/menuTemplate@2x.png": png(glyph(logo, 44, 36, (0, 0, 0), 2)),
        "site/logo.svg": bare.replace("currentColor", "#fff"), "site/burst.svg": bare.replace("currentColor", lighter), "site/favicon.svg": logo_svg(path, color),
        "site/favicon.ico": ico([tile(logo, s) for s in (16, 32, 48)]), "site/icon-192.png": png(tile(logo, 192)), "site/icon-512.png": png(tile(logo, 512)),
        "site/icon-maskable-512.png": png(tile(logo, 512, full=True)), "site/apple-touch-icon.png": png(tile(logo, 180, full=True)),
        "logo-path.txt": path + "\n",
    }
    for where, data in files.items():
        target = os.path.join(folder, *where.split("/"))
        os.makedirs(os.path.dirname(target), exist_ok=True)
        with open(target, "wb") as f: f.write(data if isinstance(data, bytes) else data.encode())
    print(f"{len(files)} files in {folder}")


def compare(files, out):
    sheet = Image.new("RGB", (len(files) * 290 + 20, 700), (255, 255, 255))
    ImageDraw.Draw(sheet).rectangle((0, 350, sheet.width, 700), fill=(16, 18, 20))
    for i, f in enumerate(files):
        logo = Logo(f)
        for y in (15, 365):
            for size, x, dy in ((256, 0, 0), (64, 0, 268), (32, 84, 284), (24, 134, 288), (16, 178, 292)):
                im = tile(logo, size); sheet.paste(im, (20 + i * 290 + x, y + dy), im)
            im = glyph(logo, 40, 40, WHITE if y > 100 else (0, 0, 0), 0); sheet.paste(im, (20 + i * 290 + 212, y + 280), im)
    sheet.save(out)
    print(out)


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = p.add_subparsers(dest="do", required=True)
    for do, args in dict(draw=("shape", "out"), color=("logo", "out"), check=(), build=("logo", "folder"), compare=()).items():
        a = sub.add_parser(do)
        for name in args: a.add_argument(name)
        if do in ("check", "compare"): a.add_argument("files", nargs="+")
        if do != "compare": a.add_argument("--name", required=do == "build"); a.add_argument("--color")
    o = p.parse_args()
    color = color_of(o.name, o.color) if o.do != "compare" else None
    if o.do in ("draw", "color"):
        if not color: sys.exit("Say which app it is with --name, or give --color.")
        if o.do == "draw":
            with open(o.shape, encoding="utf-8") as f: made = logo_svg(shape_path(json.load(f)), color)
        else:
            old, ground = open(o.logo, encoding="utf-8").read(), Logo(o.logo).ground
            made = re.sub(r"#[0-9a-fA-F]{6}\b|#[0-9a-fA-F]{3}\b", lambda m: color if rgb(m[0]) == ground else m[0], old)
        with open(o.out, "w", encoding="utf-8", newline="\n") as f: f.write(made)
        sys.exit(0 if check(o.out, color) else 1)
    if o.do == "check": sys.exit(0 if all([check(f, color) for f in o.files]) else 1)
    if o.do == "build": build(o.logo, o.folder, o.name, color)
    if o.do == "compare": compare(o.files[:-1], o.files[-1])
