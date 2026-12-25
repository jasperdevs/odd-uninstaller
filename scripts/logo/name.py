"""
Draws the name in the letters of OddSnap: d, d, n, a and s are its own, and the others are drawn to match. Prints the
path for site/src/components/Logo.tsx, where the logo is the O.
"""
import pathlib
import re

from make import rounded

ROOT = pathlib.Path(__file__).resolve().parents[2]
SNAP = re.search(r'NAME = "([^"]+)"', (ROOT / "external/odd-snap/site/src/components/Logo.tsx").read_text(encoding="utf-8")).group(1)
PARTS = ["M" + part for part in SNAP.split("M")[1:]]  # d and its hole, d and its hole, S, n, a and its hole, p and its hole


def moved(path, dx, wide=1.0, high=1.0):
    """A path with only absolute M, L, Q and Z, somewhere else and in another size."""
    numbers = iter(range(10 ** 6))
    return re.sub(r"-?\d+(?:\.\d+)?", lambda found: f"{float(found[0]) * high:.1f}" if next(numbers) % 2 else f"{float(found[0]) * wide + dx:.1f}", path)


def edges(path):
    xs = [float(x) for x in re.findall(r"-?\d+(?:\.\d+)?", re.sub(r"A[\d.]+ [\d.]+ 0 0 [01] ", " ", path))[::2]]
    return min(xs), max(xs)


def drawn(*shapes):
    return "".join(rounded([(x, y, r[0] if r else 9) for x, y, *r in shape]) for shape in shapes)


U = drawn([(0, -316), (80, -322), (84, -96), (98, -82, 6), (148, -84, 6), (162, -98), (159, -317), (238, -322), (243, -58), (184, 3), (60, -2), (4, -56)])
I = drawn([(2, -213), (80, -217), (83, 0), (4, 3)], [(1, -322), (80, -318), (78, -249), (3, -253)])
T = drawn([(42, -286), (118, -292), (121, -216), (172, -218), (174, -148), (122, -147), (124, -76, 6), (171, -78), (174, -5), (92, 3), (47, -40), (45, -146), (0, -145), (-2, -214), (43, -215)])
L = drawn([(0, -316), (78, -322), (83, 0), (4, 3)])
E = drawn([(48, -214), (162, -218), (212, -168), (214, -80), (82, -77, 6), (83, -62, 6), (204, -66), (201, -4), (54, 2), (2, -50), (6, -168)], [(76, -160, 5), (139, -163, 5), (141, -126, 5), (78, -123, 5)])
R = drawn([(0, -213), (74, -217), (78, -204, 4), (96, -214), (156, -218), (153, -138), (84, -134), (87, 0), (4, 3)])
D, N, A = PARTS[0] + PARTS[1], PARTS[5], PARTS[6] + PARTS[7]
S = moved(PARTS[4], 0, 0.76, 0.715)

GAP = 23


def name():
    out, x = [], 298.0  # where OddSnap's first d starts, so that the O fits
    for letter in (D, D, U, N, I, N, S, T, A, L, L, E, R):
        left, right = edges(letter)
        if "A" in letter:  # drawn here: arcs, which only move
            path = re.sub(r"([ML]|A[\d.]+ [\d.]+ 0 0 [01] )(-?[\d.]+) (-?[\d.]+)", lambda m: f"{m[1]}{float(m[2]) + x - left:.1f} {m[3]}", letter)
        else:
            path = moved(letter, x - left)
        out.append(path)
        x += right - left + (GAP - 8 if letter is T else GAP)
    return "".join(out), x - GAP


if __name__ == "__main__":
    path, end = name()
    print(path)
    print(round(end))
