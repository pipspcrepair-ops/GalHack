"""Galley devices (device-sizes-table.md rows "Refrigeration" and "Replicator"), greyed, in the living-fittings style.
Reuses living_sheet.py's cards, figure, checks and drawing; edits no other file. The front is +z (viewer's left).
High-tech: a sealed built-in front, a recessed delivery bay at 1.0 to 1.25, a lit edge, pictograms only. Violet: what moves.
Replicator T1 is drawn as built (blocks: prototypes/slice/src/Vessels/Device.cs, Look(), the survival replicator), not redesigned.

    python galley_sheet.py out.png          (needs PyMuPDF)"""
import sys
import living_sheet as L
from living_sheet import Card, B, counter, stand, kneel, BZ, TOP, BODY, FRAME, DARK, SOFT, INK
from device_set_full import rc

VIO, LIT, SHELL, SEAM = "#b98cff", "#e6f3ff", "#c3c9d1", "#8f97a3"
GREEN, PURPLE = "#1f7a45", "#7a4fd0"

def as_built_t1(s):
    """Device.cs Look(Replicator), Godot -z front turned to +z, centred in its cell: shell 0.6 x 0.9 x 0.5, band 0.62 x 0.12 x 0.52
    at 0.7, front panel 0.34 x 0.22 at 0.42, plinth 0.66 x 0.06 x 0.56. Colours as built (teal shell, amber band)."""
    for a, col in (((0.2, 0, 0.25, 0.8, 0.9, 0.75), "#0a9396"), ((0.19, 0.64, 0.24, 0.81, 0.76, 0.76), "#f4a100"),
                   ((0.33, 0.31, 0.75, 0.67, 0.53, 0.77), "#1b263b"), ((0.17, 0, 0.22, 0.83, 0.06, 0.78), "#1b263b")):
        pc = B(s, *a, col); pc.embed = pc.asbuilt = True

def pictos(s, u0, v0):
    """Pictograms only: a bowl, a level bar, a drop; no text. On the last box's front."""
    s.decal("+z", "poly", [(u0, v0 + 0.08), (u0 + 0.14, v0 + 0.08), (u0 + 0.11, v0 + 0.01), (u0 + 0.03, v0 + 0.01)], DARK)
    rc(s, "+z", u0 + 0.2, v0 + 0.03, u0 + 0.42, v0 + 0.06, DARK); rc(s, "+z", u0 + 0.2, v0 + 0.03, u0 + 0.33, v0 + 0.06, LIT, True)
    s.decal("+z", "disc", (u0 + 0.5, v0 + 0.045, 0.03), DARK)

def replicator(W, deep):
    """A sealed built-in unit W wide, deep deep, 2 m tall, against the back of its cells, with a delivery bay at 1.0 to 1.25."""
    def build(s):
        b0, b1, x0, x1, bd = 1.0, 1.25, 0.2, W - 0.2, 0.3                  # bay: floor, roof, sides, depth
        B(s, 0, 0, 0, W, b0, deep, SHELL)                                     # lower body: the bay's floor is its top
        rc(s, "+z", 0.02, 0.0, 0.05, b0, LIT, True); rc(s, "+z", W - 0.05, 0.0, W - 0.02, b0, LIT, True)   # lit edges, both sides
        rc(s, "+z", 0.08, 0.06, W - 0.08, 0.1, DARK)                          # plinth seam
        for i in range(1, W): rc(s, "+z", i - 0.005, 0.1, i + 0.005, b0 - 0.04, SEAM)
        B(s, 0, b1, 0, W, 2.0, deep, SHELL)                                   # upper body
        rc(s, "+z", 0.02, 0, 0.05, 2.0 - b1 - 0.02, LIT, True); rc(s, "+z", W - 0.05, 0, W - 0.02, 2.0 - b1 - 0.02, LIT, True)
        rc(s, "+z", 0.02, 2.0 - b1 - 0.05, W - 0.02, 2.0 - b1 - 0.02, LIT, True)
        pictos(s, 0.2, 0.1)
        B(s, 0, b0, 0, x0, b1, deep, SHELL); B(s, x1, b0, 0, W, b1, deep, SHELL)   # bay cheeks
        B(s, x0, b0, 0, x1, b1, deep - bd, DARK)                               # bay back: a closed-back recess
        s.box(x0 + 0.05, b1 - 0.025, deep - bd + 0.04, x1 - 0.05, b1, deep - 0.06, VIO, glow=True)   # bay light, in the roof
        B(s, x0, b1 - 0.07, deep - 0.03, x1, b1 - 0.025, deep - 0.01, VIO)    # bay door, sliding up into the roof (shown nearly open)
        for k in range(W):                                                    # food delivered, on the bay floor
            cx = 0.5 if W == 1 else 0.55 + k * 0.9
            s.frustum("y", (cx, deep - 0.16), 0.08, 0.1, b0, b0 + 0.05, TOP, n=14)
    return build

def fridge_tall(s):
    """Refrigeration, 1x2x1: a sealed tall unit, 0.6 deep and flush with the counter's front; one door, hand-opened."""
    B(s, 0, 0, 0, 1, 2.0, 0.6, SHELL)
    rc(s, "+z", 0.02, 0, 0.05, 2.0, LIT, True); rc(s, "+z", 0.95, 0, 0.98, 2.0, LIT, True); rc(s, "+z", 0.08, 0.06, 0.92, 0.1, DARK)
    rc(s, "+z", 0.08, 1.2, 0.92, 1.21, SEAM)
    pictos(s, 0.2, 1.7)
    s.decal("+z", "rect", (0.8, 0.45, 0.86, 1.15), VIO); s.decal("+z", "rect", (0.8, 1.27, 0.86, 1.6), VIO)   # door pulls, inlaid

def fridge_under(s):
    """The fridge, 1x1x1: an under-counter unit, its top flush with the counter's."""
    B(s, 0.03, 0, 0, 0.97, 0.1, 0.51, DARK); B(s, 0, 0.1, 0, 1, 0.86, 0.57, SHELL)
    rc(s, "+z", 0.02, 0, 0.05, 0.76, LIT, True); rc(s, "+z", 0.95, 0, 0.98, 0.76, LIT, True); pictos(s, 0.2, 0.62)
    s.decal("+z", "rect", (0.12, 0.5, 0.88, 0.55), VIO)
    B(s, 0, 0.86, 0, 1, 0.9, 0.6, TOP)

SEAL_BACK = ("Seals its back face", GREEN)
def cards():
    reach = lambda u, w: stand(hands={"l": ((u, 1.1, w), (-0.6, -1, 0.3)), "r": None})
    t1 = Card("Replicator T1 · 1×1×1 · as built", "survival · set down anywhere · 0.6 × 0.9 × 0.5").put(as_built_t1, (1, 1, 1)).use(0, 1)
    t1.fig(kneel(hands={"r": (0.0, 0.47, 0.37), "l": None}), (0.5, 1.2), BZ)
    t1.lines = [("Seals nothing", GREEN), ("Moves: band lit while it has fuel", PURPLE)]
    t2 = (Card("Replicator T2 · 1×2×1", "galley · in a counter run · 0.6 deep · bay 1.0–1.25")
          .put(counter(1, 1), (1, 1, 1), at=(-1, 0), wall=True).put(replicator(1, 0.6), (1, 2, 1), wall=True).put(counter(1, 1), (1, 1, 1), at=(1, 0), wall=True)
          .use(0, 1).fig(reach(-0.55, 0.37), (-0.15, 0.82), BZ))
    t2.lines = [SEAL_BACK, ("Moves: bay light; bay door slides up", PURPLE)]
    t3 = (Card("Replicator T3 · 2×2×1", "advanced · 0.8 deep · bay 1.0–1.25").put(replicator(2, 0.8), (2, 2, 1), wall=True)
          .use(0, 1).use(1, 1).fig(reach(-0.6, 0.4), (-0.15, 1.02), BZ))
    t3.lines = [SEAL_BACK, ("Moves: bay light; bay door slides up", PURPLE)]
    rf = (Card("Refrigeration · 1×2×1", "in a counter run · 0.6 deep")
          .put(counter(1, 1), (1, 1, 1), at=(-1, 0), wall=True).put(fridge_tall, (1, 2, 1), wall=True).put(counter(1, 1), (1, 1, 1), at=(1, 0), wall=True)
          .use(0, 1).fig(stand(hands={"l": ((-0.33, 1.1, 0.17), (-0.1, -1, 0.3))}), (0.5, 0.82), BZ))
    rf.lines = [SEAL_BACK, ("Moves: door, by hand", PURPLE)]
    fr = (Card("Fridge · 1×1×1", "under-counter · top flush at 0.9")
          .put(counter(1, 1), (1, 1, 1), at=(-1, 0), wall=True).put(fridge_under, (1, 1, 1), wall=True).put(counter(1, 1), (1, 1, 1), at=(1, 0), wall=True)
          .use(0, 1).fig(stand(hands={"r": (0.18, 0.95, 0.42), "l": (-0.18, 0.95, 0.42)}), (0.5, 0.77), BZ))
    fr.lines = [SEAL_BACK, ("Moves: door, by hand", PURPLE)]
    return [("Replicators", [t1, t2, t3]), ("Refrigeration", [rf, fr])]

def sheet(maxw=1500):
    out, y, right = [], 112, 0
    for title, cs in cards():
        out.append(f'<rect x="22" y="{y}" width="{maxw - 44}" height="26" fill="#e7eaef"/><text x="34" y="{y + 18}" font-size="15" font-weight="bold" fill="{INK}">{title}</text>'); y += 38
        x, rowh = 22, 0
        for w, h, inner in [L.render(c) for c in cs]:
            if x > 22 and x + w > maxw - 22: y += rowh + 14; x, rowh = 22, 0
            out.append(f'<g transform="translate({x:.0f},{y:.0f})">{inner}</g>'); x += w + 12; rowh = max(rowh, h)
        y += rowh + 22
    head = (f'<text x="22" y="34" font-size="21" font-weight="bold" fill="{INK}">Galley devices · replicators and refrigeration · 1 m cells · 1.8 m figure</text>'
            f'<text x="22" y="58" font-size="13" fill="{INK}">Cells w×h×d · sizes in metres · dashed: cell box · green square: use cell · green line: what seals · violet: what moves · front: the face on the left</text>'
            f'<text x="22" y="78" font-size="13" fill="{INK}">Checked: every part inside its cell box, nothing floats, nothing passes through, no coplanar faces (T1 is drawn as built and not re-checked).</text>')
    return (f'<svg xmlns="http://www.w3.org/2000/svg" width="{maxw}" height="{y:.0f}"><rect width="{maxw}" height="{y:.0f}" fill="#f6f7f9"/>'
            + head + "".join(out) + "</svg>").replace("<text ", '<text font-family="Helvetica, Arial, sans-serif" ')

if __name__ == "__main__":
    import pymupdf
    pymupdf.open(stream=sheet().encode("utf-8"), filetype="svg")[0].get_pixmap(matrix=pymupdf.Matrix(1.5, 1.5), alpha=False).save(sys.argv[1] if len(sys.argv) > 1 else "galley-devices-sheet.png")
