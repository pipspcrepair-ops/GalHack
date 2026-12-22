#!/usr/bin/env python3
"""The sheet of stencil masks the blocks' shader paints from (shared/Signs/stencils.png).

Run: python stencils.py <the docs branch's signs folder> <a scratch folder>

Reads which stencils there are from Stencils.cs, the one list. A sign's mask is its svg-stencil drawing; the joins of a floor line are
drawn as wide as its band; the counted marks and the deck markers are drawn by signs/README.md, "Deck and zone markers" (signs/tools/build_zones.py): a bar 1, a block 5, blocks first.
"""
import re, subprocess, sys
from pathlib import Path
from PIL import Image, ImageDraw

HERE = Path(__file__).resolve().parent
CELL, COLS, T, K = 128, 16, 256, 4      # a cell's pixels, cells a row, the drawings' own size, how much finer they are drawn first
BAND, HIGH, BAR, BLOCK, GAP, TALL, ROOM = 92, 72, 24, 64, 16, 66, 240
BROWSERS = [Path(r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"), Path(r"C:\Program Files\Google\Chrome\Application\chrome.exe")]


def names():
    text = (HERE / "../../prototypes/building/src/Structures/Stencils.cs").read_text(encoding="utf-8")
    signs = re.search(r'const string Signs = @"(.*?)"', text, re.S).group(1).split()
    joins = re.search(r'const string Joins = "(.*?)"', text).group(1).split()
    wings = re.search(r'const string Wings = "(.*?)"', text).group(1).split()
    most = int(re.search(r"MostMarks = (\d+)", text).group(1))
    decks = [f"{w}_{d}" for w in wings for d in ["main"] + [f"up{n}" for n in range(1, most + 1)] + [f"down{n}" for n in range(1, most + 1)]]
    return signs, [f"count_{n}" for n in range(1, most + 1)], joins, decks


def drawn(paint):
    im = Image.new("L", (T * K, T * K))
    g = ImageDraw.Draw(im)
    rect = lambda x, y, w, h, c=255: g.rectangle((x * K, y * K, (x + w) * K - 1, (y + h) * K - 1), fill=c)
    poly = lambda pts, c=255: g.polygon([(x * K, y * K) for x, y in pts], fill=c)
    paint(rect, poly)
    return im.resize((CELL, CELL), Image.BOX)


def marks(rect, n, top, tall, size=1.0, whole=False):
    fit = (lambda w: round(w * size)) if whole else (lambda w: w * size)  # (whole units, as build_zones.py draws its tiles)
    widths, gap = [fit(BLOCK)] * (n // 5) + [fit(BAR)] * (n % 5), fit(GAP)
    x = (T - sum(widths) - gap * (len(widths) - 1)) / 2
    for w in widths:
        rect(x, top, w, tall)
        x += w + gap


def wide(n):
    return (n // 5) * BLOCK + (n % 5) * BAR + (n // 5 + n % 5 - 1) * GAP


def count(n):
    # As big as the face takes: at most the bar's own height over twice its width, all within the signs' margin.
    size = min(230 / wide(n), 2.0)
    return drawn(lambda rect, poly: marks(rect, n, (T - TALL * size) / 2, TALL * size, size))


def join(name):
    low, rest = BAND + HIGH, T - BAND

    def paint(rect, poly):
        rect(BAND, BAND, HIGH, rest)                                                          # from the middle down
        rect(BAND if name == "line_corner" else 0, BAND, rest if name == "line_corner" else T, HIGH)  # to its right, or side to side
        if name == "line_cross": rect(BAND, 0, HIGH, low)
    return drawn(paint)


def deck(name):
    wing, level = name.rsplit("_", 1)
    low, mid = BAND + HIGH, BAND + HIGH / 2

    def paint(rect, poly):
        rect(0, BAND, T, HIGH)
        for x in range(-128, T + 64, 64):
            if wing == "orange": rect(x, BAND + 28, 64, 16, 0)
            if wing == "yellow": rect(x, BAND, 32, 36, 0); rect(x + 32, BAND + 36, 32, 36, 0)
            if wing == "green": poly([(x, BAND), (x + 20, BAND), (x + 56, mid), (x + 20, low), (x, low), (x + 36, mid)], 0)
            if wing == "magenta": poly([(x, low), (x + 28, low), (x + 100, BAND), (x + 72, BAND)], 0)
            if wing == "white": rect(x + 16, low - 24, 32, 24, 0)
        if level != "main":
            up, n = level.startswith("up"), int(level.lstrip("updown"))
            marks(rect, n, 14 if up else 176, TALL, min(1.0, ROOM / wide(n)), whole=True)  # (13 and 14 are wider than a tile: drawn narrower)
    return drawn(paint)


def symbols(signs, art, scratch):
    """Each sign's drawing, black on white, photographed off one page."""
    scratch.mkdir(parents=True, exist_ok=True)
    page, shot = scratch / "stencils.html", scratch / "stencils-page.png"
    rows = -(-len(signs) // COLS)
    tiles = "".join(f'<img src="{(art / f"{s}.svg").resolve().as_uri()}">' for s in signs)
    page.write_text(f"<style>*{{margin:0}}body{{background:#fff;width:{COLS * T}px;font-size:0}}img{{width:{T}px;height:{T}px;filter:brightness(0)}}</style>{tiles}", encoding="utf-8")
    browser = next(b for b in BROWSERS if b.exists())
    subprocess.run([str(browser), "--headless", "--disable-gpu", "--hide-scrollbars", "--force-device-scale-factor=1", f"--user-data-dir={scratch / 'profile'}",
                    f"--window-size={COLS * T},{rows * T}", f"--screenshot={shot}", page.as_uri()], check=True, capture_output=True, timeout=60)
    im = Image.open(shot).convert("L")
    return [im.crop((i % COLS * T, i // COLS * T, i % COLS * T + T, i // COLS * T + T)).resize((CELL, CELL), Image.BOX).point(lambda v: 255 - v) for i in range(len(signs))]


def main():
    art, scratch = Path(sys.argv[1]) / "svg-stencil", Path(sys.argv[2]).resolve()
    signs, counts, joins, decks = names()
    drawnOnDocs = {f.stem for f in art.glob("*.svg")}
    if drawnOnDocs != set(signs):
        sys.exit(f"Stencils.cs and {art} differ: {sorted(drawnOnDocs ^ set(signs))}")
    cells = symbols(signs, art, scratch) + [count(int(n[6:])) for n in counts] + [join(j) for j in joins] + [deck(d) for d in decks]
    sheet = Image.new("L", (COLS * CELL, -(-len(cells) // COLS) * CELL))
    for i, c in enumerate(cells):
        if c.getextrema()[1] < 250:
            sys.exit(f"nothing drawn for {(signs + counts + joins + decks)[i]}")
        sheet.paste(c, (i % COLS * CELL, i // COLS * CELL))
    out = HERE / "stencils.png"
    sheet.save(out, optimize=True)
    print(f"{len(cells)} stencils, {sheet.size}, {out.stat().st_size // 1024} KB")


if __name__ == "__main__":
    main()
