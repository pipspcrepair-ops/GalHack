"""Teleporter looks, A/B/C, in the device-looks-3d style (F33, owner 13 Dec: "We missed the teleporter").
2x3x2, fixed, no tiers (device-sizes-table.md): a pad a person stands on, with headroom. Utility system, violet accent.
Reuses device_set_full.py's scene, card and checks (everything inside the box); edits no other file.

    python teleporter_sheet.py out.png"""
import math, sys
import device_set_full as D
from iso3d import Piece
from device_set_full import GScene, rc, body, card, R, ST, DK, DP, LT, HW, HB, VIO, PANE

GLOW = "#c9a6ff"

def tp_a(s, W, H, D_):                                                  # booth: an alcove open at the front, pad on its floor
    body(s, W, H, D_, [("+z", R(0.15, 0.2, 1.85, 2.6), 1.8, HW, HB)])
    rc(s, "+z", 0.15, 2.72, 1.85, 2.86, VIO, True)                      # accent over the mouth
    s.layer = -1
    s.frustum("y", (1.0, 1.1), 0.7, 0.7, 0.2, 0.26, DK, n=28)
    s.frustum("y", (1.0, 1.1), 0.58, 0.58, 0.26, 0.28, GLOW, n=28, glow_cap=GLOW)   # pad, on the floor
    s.frustum("y", (1.0, 1.1), 0.5, 0.5, 2.52, 2.6, GLOW, n=28, glow_cap=GLOW)      # emitter, in the roof
    for x0, x1 in ((0.15, 0.21), (1.79, 1.85)):                         # light strips inlaid in the inner side walls
        for y in (0.7, 1.3, 1.9): s.box(x0, y, 0.5, x1, y + 0.08, 1.8, GLOW, glow=True)
    s.layer = 0

def band(s, c, r, t0, t1, a0, a1, col, n):                              # a curved strip of a tube's side about y, both faces drawn
    pc = Piece(); P = lambda t, a: (c[0] + r * math.cos(a), t, c[1] + r * math.sin(a))
    for i in range(n):
        u, w = a0 + (a1 - a0) * i / n, a0 + (a1 - a0) * (i + 1) / n
        q = [P(t0, u), P(t0, w), P(t1, w), P(t1, u)]; pc.faces += [(q, col, False), (q[::-1], col, False)]
    pc.layer = s.layer; s.pieces.append(pc); return pc

def tp_b(s, W, H, D_):                                                  # glass tube between a plinth and a cap, on four posts
    s.box(0, 0, 0, W, 0.25, D_, ST); rc(s, "+z", 0.3, 0.08, 1.7, 0.17, VIO, True)
    s.box(0, 2.65, 0, W, H, D_, ST); rc(s, "+z", 0.3, 0.13, 1.7, 0.22, VIO, True)
    for x, z in ((0, 0), (W - 0.2, 0), (0, D_ - 0.2), (W - 0.2, D_ - 0.2)): s.box(x, 0.25, z, x + 0.2, 2.65, z + 0.2, DP)
    s.layer = -1
    s.frustum("y", (1.0, 1.0), 0.7, 0.7, 0.25, 0.29, GLOW, n=28, glow_cap=GLOW)    # pad, on the plinth
    s.layer = 1
    band(s, (1.0, 1.0), 0.9, 0.25, 2.65, math.pi, 2 * math.pi, PANE, 16)              # the two glass doors, parked open round the back
    s.layer = 0

def tp_c(s, W, H, D_):                                                  # ring gate: three halos on two side posts over an open pad
    s.box(0, 0, 0, W, 0.2, D_, ST); rc(s, "+z", 0.3, 0.06, 1.7, 0.14, VIO, True)
    s.box(0, 0.2, 0.85, 0.15, 2.9, 1.15, DP); s.box(W - 0.15, 0.2, 0.85, W, 2.9, 1.15, DP)          # side posts
    s.box(0, 2.9, 0.85, W, 3.0, 1.15, DP)                                                             # crossbar, post to post
    s.frustum("y", (1.0, 1.0), 0.7, 0.7, 0.2, 0.24, GLOW, n=28, glow_cap=GLOW)                      # pad
    s.layer = 1
    for y in (2.15, 2.45, 2.75):                                                         # halos over a 1.8 m head on the pad, each touching both posts
        s.frustum("y", (1.0, 1.0), 0.85, 0.85, y, y + 0.1, LT, n=32, caps=False)
        s.frustum("y", (1.0, 1.0), 0.84, 0.84, y + 0.03, y + 0.07, GLOW, n=32, caps=False)
    s.layer = 0

D.MOVES.update({"A · booth": "pad and roof emitter glow; the wall strips run down when sending",
                "B · glass tube": "light column rises when sending",
                "C · ring gate": "halos spin and run up when sending"})
CARDS = [("A · booth", D.N_, "Seals fully", "a closed-back alcove: the front is a dead end", (2, 3, 2), tp_a),
         ("B · glass tube", D.N_, "Seals its top and bottom faces", "air runs round the tube between the posts", (2, 3, 2), tp_b),
         ("C · ring gate", D.N_, "Seals its bottom face", "open on four sides", (2, 3, 2), tp_c)]

def sheet(maxw=1400):
    made = [card(*c) for c in CARDS]; x, out = 22, []
    for w, h, inner in made: out.append(f'<g transform="translate({x:.0f},120)">{inner}</g>'); x += w + 14
    hmax = max(h for _, h, _ in made); y = 120 + hmax + 24
    INK = "#1f2430"
    head = (f'<text x="22" y="34" font-size="21" font-weight="bold" fill="{INK}">Teleporter · 2×3×2 · fixed, no tiers · utility (violet) · 1 m blocks · 1.8 m figure</text>'
            f'<text x="22" y="56" font-size="13" fill="{INK}">A pad a person stands on, with headroom. Every teleporter the sleepers built is a destination, no range limit; power only at the moment of sending.</text>'
            f'<text x="22" y="74" font-size="13" fill="{INK}">Seal rule: a face leaks only where empty space runs through to another face. Violet line: what moves in the game. The front is the face on the left.</text>'
            f'<text x="22" y="92" font-size="13" fill="{INK}">Every piece is checked to lie inside the dashed block box. Empyrion\'s teleporter (one 2 m pad) is reference only.</text>')
    return (f'<svg xmlns="http://www.w3.org/2000/svg" width="{x + 10:.0f}" height="{y:.0f}"><rect width="{x + 10:.0f}" height="{y:.0f}" fill="#f6f7f9"/>'
            + head + "".join(out) + "</svg>").replace("<text ", '<text font-family="Helvetica, Arial, sans-serif" ')

if __name__ == "__main__":
    svg = sheet()
    import pymupdf
    pymupdf.open(stream=svg.encode("utf-8"), filetype="svg")[0].get_pixmap(matrix=pymupdf.Matrix(1.5, 1.5), alpha=False).save(sys.argv[1])
