"""Device looks, Fable's review sheet (T7.34 slice 2c): revised options drawn beside the originals they replace.
Reuses iso3d.py and reads device_set.py's originals; edits neither. The front is the face to the viewer's left (+z).
Unlike device_set.py, a hollow here is real geometry with a depth, and every fitting in it is a piece that touches
the hollow's walls, floor or roof, so "nothing floats in a hollow" can be checked from the numbers.
Bodies are plain steel on purpose: the body keeps paint and livery, so a kind must read by its pattern and accent alone.

    python device_set_fable.py out.png        (needs PyMuPDF for the PNG; add a second path to keep the SVG)"""
import math, re, sys
from iso3d import Scene, Piece, mix, sub, cross, norm, bounds, figure_svg, box_outline, card as card0, K, C30, S30, INK, L
import device_set as D0

ST, DK, DP = "#9aa3b1", "#4b525e", "#30353d"
HW, HB = "#3b414b", "#262b32"                      # a hollow's walls and its back
AMB, GRN, YEL, BLU, CYN, ORN, VIO, WHT = "#f0a020", "#3cbf6a", "#f2d43a", "#4f7dff", "#33d0e0", "#ff6a2a", "#b98cff", "#e8eef5"

def R(u0, v0, u1, v1): return [(u0, v0), (u1, v0), (u1, v1), (u0, v1)]
def disc(cu, cv, r, n=28): return [(cu + r * math.cos(2 * math.pi * i / n), cv + r * math.sin(2 * math.pi * i / n)) for i in range(n)]
def octagon(u0, v0, u1, v1, c): return [(u0 + c, v0), (u1 - c, v0), (u1, v0 + c), (u1, v1 - c), (u1 - c, v1), (u0 + c, v1), (u0, v1 - c), (u0, v0 + c)]

class FScene(Scene):
    """iso3d's Scene plus true hollows. Pieces paint by layer, then back to front: a hollow's walls (layer - 2),
    the fittings inside it (layer - 1), then the shell, whose holed face hides whatever isn't seen through the mouth."""
    def __init__(self): super().__init__(); self.layer = 0
    def box(self, *a, **k): pc = super().box(*a, **k); pc.layer = self.layer; return pc
    def frustum(self, *a, **k): pc = super().frustum(*a, **k); pc.layer = self.layer; return pc
    def hbox(self, x0, y0, z0, x1, y1, z1, col, hollows):
        """A box with hollows cut in. hollows: (face, outline, depth, wall colour, back colour); outline is a convex
        polygon in the face's (u, v) metres, as decal() reads them. Returns the hollows' pieces (for back-wall inlays)."""
        M = {"+z": lambda u, v, w: (x0 + u, y0 + v, z1 - w), "+x": lambda u, v, w: (x1 - w, y0 + v, z1 - u),
             "+y": lambda u, v, w: (x0 + u, y1 - w, z1 - v)}
        mouths, made = {}, []
        for face, outline, depth, wc, bc in hollows:
            m = M[face]; pc = Piece(); pc.layer = self.layer - 2; n = len(outline)
            faces = [([m(u, v, depth) for u, v in outline], bc)]
            faces += [([m(*outline[i], 0), m(*outline[(i + 1) % n], 0), m(*outline[(i + 1) % n], depth), m(*outline[i], depth)], wc) for i in range(n)]
            allp = [p for pts, _ in faces for p in pts]; cen = tuple(sum(p[i] for p in allp) / len(allp) for i in range(3))
            for pts, cl in faces:                                   # normals point into the hollow
                nrm = cross(sub(pts[1], pts[0]), sub(pts[2], pts[0])); mid = tuple(sum(p[i] for p in pts) / len(pts) for i in range(3))
                if sum(nrm[i] * (cen[i] - mid[i]) for i in range(3)) < 0: pts = pts[::-1]
                pc.faces.append((pts, cl, False))
            pc.back = (m, depth); self.pieces.append(pc); made.append(pc)
            mouths.setdefault(face, []).append([m(u, v, 0) for u, v in outline])
        shell = Scene.box(self, x0, y0, z0, x1, y1, z1, col); shell.layer = self.layer
        names = ["+x", "-x", "+y", "-y", "+z", "-z"]               # Scene.box's face order
        shell.faces = [(pts, cl, gl, mouths.get(names[i], [])) for i, (pts, cl, gl) in enumerate(shell.faces)]
        return made
    def back_inlay(self, hollow, pts_uv, col, glow=False):
        """An inlay on a hollow's back wall, in the mouth's (u, v)."""
        m, depth = hollow.back; hollow.decals.append(([m(u, v, depth - 0.004) for u, v in pts_uv], col, glow))
    def svg(self, ox, oy):
        P = lambda p: (ox + (p[0] - p[2]) * C30 * K, oy - p[1] * K + (p[0] + p[2]) * S30 * K)
        path = lambda pts: "M" + " L".join("%.1f,%.1f" % P(p) for p in pts) + " Z"
        lit = lambda nrm, glow: 1.0 if glow else 0.58 + 0.5 * max(0.0, sum(nrm[i] * L[i] for i in range(3)))
        out = []
        for pc in sorted(self.pieces, key=lambda q: (getattr(q, "layer", 0), sum(q.centroid()))):
            polys = []
            for face in pc.faces:
                pts, col, glow = face[:3]; holes = face[3] if len(face) > 3 else []
                nrm = norm(cross(sub(pts[1], pts[0]), sub(pts[2], pts[0])))
                if nrm[0] + nrm[1] + nrm[2] <= 1e-6: continue
                polys.append((sum(sum(p) for p in pts) / len(pts), pts, mix(col, lit(nrm, glow)), holes))
            polys.sort(key=lambda q: q[0])
            for _, pts, fill, holes in polys:
                d = " ".join(path(q) for q in [pts] + holes)
                out.append(f'<path d="{d}" fill="{fill}" fill-rule="evenodd" stroke="{INK}" stroke-width="0.7" stroke-linejoin="round"/>')
            for pts, col, glow in pc.decals:
                nrm = norm(cross(sub(pts[1], pts[0]), sub(pts[2], pts[0])))
                if nrm[0] + nrm[1] + nrm[2] <= 1e-6: continue
                out.append(f'<path d="{path(pts)}" fill="{mix(col, lit(nrm, glow))}" stroke="{INK}" stroke-width="0.5" stroke-linejoin="round"/>')
        return "".join(out), P

def tier(s, n, H, face="+z"):
    """Tier bars big enough to count at 30 m: 13 cm by 40 cm each, top-left of the front."""
    for i in range(n): s.decal(face, "rect", (0.15 + i * 0.24, H - 0.55, 0.28 + i * 0.24, H - 0.15), "#f2f2f2")

# ------------------------------------------------------------------ fabricator T2 3×3×3: A's bay, made real
def fab_a2(s, W, H, D):
    s.hbox(0, 0, 0, W, H, D, ST, [("+z", R(0.3, 0.9, 2.0, 2.4), 1.2, HW, HB)])           # bay: z 1.8 to 3.0
    s.decal("+z", "rect", (0, 0, W, 0.2), DP); s.decal("+z", "rect", (0.75, 2.58, 2.8, 2.72), YEL); tier(s, 2, H)
    s.decal("+z", "rect", (2.2, 1.5, 2.8, 2.2), DP); s.decal("+z", "rect", (2.25, 1.55, 2.75, 2.15), "#7fd0ff", True)   # screen set into the face
    s.layer = -1
    s.box(0.45, 0.9, 1.9, 1.85, 1.0, 2.9, DK)                                               # bed, on the bay floor
    s.box(1.0, 1.0, 2.72, 1.2, 1.18, 2.92, YEL, glow=True)                                  # the part being made, on the bed
    s.box(0.3, 2.0, 2.75, 2.0, 2.14, 2.9, "#7f8896")                                        # rail, wall to wall
    s.box(1.02, 1.45, 2.75, 1.18, 2.0, 2.9, YEL)                                            # arm, hung from the rail
    s.box(0.95, 1.33, 2.7, 1.25, 1.45, 2.95, DK)                                            # tool head, on the arm
    s.layer = 0

# ------------------------------------------------------------------ deconstructor 2×2×2: a front mouth with two toothed drums
def dec_a2(s, W, H, D):
    s.hbox(0, 0, 0, W, H, D, ST, [("+z", R(0.25, 0.45, 1.75, 1.65), 0.8, HW, HB)])        # mouth: z 1.2 to 2.0
    s.decal("+z", "rect", (0, 0, W, 0.15), DP); s.decal("+z", "rect", (0.25, 1.74, 1.75, 1.86), YEL)
    for k, (cy, teeth) in enumerate(((0.82, (0.55, 1.05, 1.55)), (1.28, (0.3, 0.8, 1.3)))):   # lower drum, upper drum: teeth mesh
        s.layer = -1 + 0.2 * k
        edges = [0.25] + [e for t in teeth for e in (t, t + 0.2)] + [1.75]                  # the drum runs wall to wall
        for i in range(len(edges) - 1):
            r, col = ((0.22, DK) if i % 2 else (0.17, "#aab1bc"))
            if edges[i + 1] > edges[i]: s.frustum("x", (cy, 1.74), r, r, edges[i], edges[i + 1], col, n=16)
    s.layer = 0

# ------------------------------------------------------------------ fold drive T1 3×3×3: the crystal, clamped in a niche
def fold_n(s, W, H, D):
    s.hbox(0, 0, 0, W, H, D, ST, [("+z", octagon(0.6, 0.35, 2.4, 2.75, 0.3), 1.1, HW, HB)])   # niche: z 1.9 to 3.0
    s.decal("+z", "rect", (0.32, 0.75, 0.46, 2.25), BLU, True); s.decal("+z", "rect", (2.54, 0.75, 2.68, 2.25), BLU, True); tier(s, 1, H)
    s.decal("+x", "rect", (0.2, 0.2, 0.4, 2.8), DP); s.decal("+x", "rect", (2.6, 0.2, 2.8, 2.8), DP)
    s.layer = -1
    s.box(1.25, 0.35, 2.25, 1.75, 0.7, 2.75, DK)                                            # lower clamp, on the niche floor
    s.frustum("y", (1.5, 2.5), 0.14, 0.45, 0.7, 1.5, "#8fb0ff", n=6)
    s.frustum("y", (1.5, 2.5), 0.45, 0.14, 1.5, 2.3, "#c4d4ff", n=6)
    s.box(1.25, 2.3, 2.25, 1.75, 2.75, 2.75, DK)                                            # upper clamp, under the niche roof
    s.layer = 0

# ------------------------------------------------------------------ warp drive T1 3×2×5: C's two nacelles, as bores in a sealed hull
def warp_c2(s, W, H, D):
    s.hbox(0, 0, 0, W, H, D, "#8e98ad", [("+z", disc(cx, 1.0, 0.62), 1.4, HW, HB) for cx in (0.8, 2.2)])   # bores: z 3.6 to 5.0
    tier(s, 1, H)
    for z in (0.5, 1.5, 2.5, 3.5, 4.5):
        s.decal("+x", "rect", (D - z - 0.12, 0, D - z + 0.12, H), "#5d6a86"); s.decal("+y", "rect", (0, D - z - 0.12, W, D - z + 0.12), "#5d6a86")
    for cx in (0.8, 2.2):
        s.layer = -1; s.frustum("z", (cx, 1.0), 0.28, 0.28, 3.6, 4.85, "#a3aec4", glow_cap=BLU)   # coil core, fixed to the bore's back
        s.layer = -0.5
        for t in (4.2, 4.5): s.frustum("z", (cx, 1.0), 0.36, 0.36, t, t + 0.12, BLU, caps=False)
    s.layer = 0

# ------------------------------------------------------------------ Life Support T2 2×3×2: C's vent, slats wall to wall
def ls_c2(s, W, H, D):
    h = s.hbox(0, 0, 0, W, H, D, ST, [("+z", R(0.2, 0.3, 1.8, 2.35), 0.5, HW, HB)])[0]    # vent: z 1.5 to 2.0
    s.back_inlay(h, R(0.3, 0.4, 1.7, 2.25), "#2a8a4c", True)
    s.decal("+z", "rect", (0.7, 2.6, 1.8, 2.72), GRN, True); tier(s, 2, H)
    s.layer = -1
    for i in range(7): s.box(0.2, 0.5 + i * 0.27, 1.72, 1.8, 0.58 + i * 0.27, 1.96, "#8a968f")   # slats, wall to wall
    s.layer = 0

# ------------------------------------------------------------------ landing gear: the plate fills its face, so the mount face seals
def _leg(s, cx, cz, top, r=0.13):
    s.frustum("y", (cx, cz), r, r, 0.25, top, "#8b93a3"); s.layer = 1; s.frustum("y", (cx, cz), r + 0.04, r + 0.04, 0.9, 1.05, ORN, caps=False); s.layer = 0
def gear_std2(s, W, H, D):
    s.box(0, H - 0.18, 0, W, H, D, DP); _leg(s, W / 2, D / 2, H - 0.18, 0.12); s.frustum("y", (W / 2, D / 2), 0.42, 0.3, 0.0, 0.25, DK)
def gear_heavy2(s, W, H, D):
    s.box(0, H - 0.2, 0, W, H, D, DP); s.box(0.05, 0.0, 0.1, W - 0.05, 0.25, D - 0.1, DK)
    for cx in (0.5, 1.5): _leg(s, cx, D / 2, H - 0.2)
def gear_long2(s, W, H, D):                                                                 # 2 wide, 1 deep, 4 tall: 8 cells, as the table has it
    s.box(0, H - 0.2, 0, W, H, D, DP); s.box(0.05, 0.0, 0.1, W - 0.05, 0.25, D - 0.1, DK)
    for cx in (0.5, 1.5): _leg(s, cx, D / 2, H - 0.2, 0.14)
    s.layer = 1; s.box(0.5, 2.0, 0.42, 1.5, 2.14, 0.58, DK); s.layer = 0                    # brace, leg to leg

# ------------------------------------------------------------------ comms T1 1×3×1: A's mast, thick enough for 30 m
def comms_a2(s, W, H, D):
    s.box(0.25, 0, 0.25, 0.75, 0.25, 0.75, DP); s.frustum("y", (0.5, 0.5), 0.11, 0.07, 0.25, 2.85, DK)
    s.layer = 1
    for y, half in ((1.1, 0.44), (1.7, 0.34), (2.3, 0.24)): s.box(0.5 - half, y, 0.38, 0.5 + half, y + 0.1, 0.62, "#6b7380")
    s.layer = 2; s.frustum("y", (0.5, 0.5), 0.1, 0.1, 2.85, 3.0, WHT, n=8, glow_cap=WHT); s.layer = 0

# ------------------------------------------------------------------ T2 mining laser 2×2×4: housing two whole blocks deep
def laser_t2b(s, W, H, D):
    s.box(0, 0, 0, W, H, 2, "#8b8f99"); s.decal("+x", "rect", (0.1, 1.7, 1.9, 1.85), VIO)
    s.frustum("z", (1, 1), 0.75, 0.5, 2.0, 3.3, "#a8adb7"); s.frustum("z", (1, 1), 0.36, 0.36, 3.3, 4.0, DK, glow_cap=VIO)
    s.layer = 1
    for t in (2.25, 2.6, 2.95): s.frustum("z", (1, 1), 0.78 - (t - 2.0) * 0.19, 0.76 - (t - 2.0) * 0.19, t, t + 0.08, DK, caps=False)
    s.layer = 0

# ------------------------------------------------------------------ the sheet
# (row title, why, [original: (name, its own note, dims, fn)], [revised: (name, what seals, note, dims, fn)])
ROWS = [
    ("Fabricator · T2 · 3×3×3 · option A, corrected",
     ["As drawn: the rail (u 0.32 to 1.93) stops 2 cm short of the bay's walls (0.30, 1.95), so rail and arm float; the bay has no depth; the yellow is the whole body.",
      "Revised: a 1.2 m deep bay; bed on its floor, rail wall to wall, arm on the rail; steel body with yellow trim; tier bars on the front; top and flank plain."],
     [("A · front bay", "bay face doesn't seal", (3, 3, 3), D0.fab_a)],
     [("A · front bay, fixed", "Seals 5 faces: all but the front", "Front too, if dead-end hollows seal", (3, 3, 3), fab_a2)]),
    ("Deconstructor · 2×2×2 · one option in place of A and B",
     ["As drawn: A's three discs sit free in the mouth and read as dials; B's hopper is on top, off the front, above eye height on a 2 m block, its teeth 5 cm short of the walls.",
      "Revised: the hopper's idea moved to the front. Two toothed drums run wall to wall across a 0.8 m deep mouth, one over the other."],
     [("A · roller mouth", "front doesn't seal", (2, 2, 2), D0.dec_a), ("B · top hopper", "top doesn't seal", (2, 2, 2), D0.dec_b)],
     [("A · drum mouth", "Seals 5 faces: all but the front", "Front too, if dead-end hollows seal", (2, 2, 2), dec_a2)]),
    ("Fold drive · T1 · 3×3×3 · the crystal, sealed",
     ["As drawn: A's lens hangs free in a round hollow and reads as a washing machine; B's crystal balances on a point, 5 cm under the frame, and the cage seals nothing.",
      "Revised: B's crystal clamped floor and roof in a 1.1 m deep niche, inside a whole box. Travel blue, not utility violet."],
     [("A · lens", "front hollow: doesn't seal", (3, 3, 3), D0.fold_a), ("B · caged crystal", "open frame: seals nothing", (3, 3, 3), D0.fold_b)],
     [("crystal niche", "Seals 5 faces: all but the front", "Front too, if dead-end hollows seal", (3, 3, 3), fold_n)]),
    ("Warp drive · T1 · 3×2×5 · option C, sealed",
     ["As drawn: the nacelles (bottom at y 0.50, rings 0.46) hover over the cradle (top 0.40); 30 cells that seal nothing.",
      "Revised: the two nacelles become two 1.4 m bores in the front end of a whole hull, each with a coil core fixed to its back; evenly spaced inlaid bands."],
     [("C · twin nacelles", "open: seals nothing", (3, 2, 5), D0.warp_c)],
     [("C · twin bores", "Seals 5 faces: all but the front", "Front too, if dead-end hollows seal", (3, 2, 5), warp_c2)]),
    ("Life Support · T2 · 2×3×2 · option C, corrected",
     ["As drawn: the slats (u 0.24 to 1.76) stop 4 cm short of the vent's walls (0.20, 1.80) and float; a glow strip sits on the flank.",
      "Revised: a 0.5 m deep vent, slats wall to wall, green glow inlaid in its back; flank plain; tier bars added."],
     [("C · louvred vent", "front hollow: doesn't seal", (2, 3, 2), D0.ls_c)],
     [("C · louvred vent, fixed", "Seals 5 faces: all but the front", "Front too, if dead-end hollows seal", (2, 3, 2), ls_c2)]),
    ("Landing gear · styles · plate fills the mount face",
     ["As drawn: each plate is inset 5 to 10 cm, so no gear seals its mount face, though T7.34's seal list says gear does. Long is drawn 2×2×4 (16 cells); the table has 2×1×4 (8).",
      "Revised: plates fill the face. Long is drawn 4 tall, reading 2×1×4 height-last like the other two; to confirm with the owner."],
     [("gear · 1×1×2", "seals nothing (plate inset)", (1, 2, 1), D0.gear_std), ("heavy · 2×1×2", "seals nothing (plate inset)", (2, 2, 1), D0.gear_heavy),
      ("long · 2×1×4", "seals nothing (plate inset)", (2, 2, 4), D0.gear_long)],
     [("gear", "Seals its mount (top) face", "", (1, 2, 1), gear_std2), ("heavy", "Seals its mount (top) face", "", (2, 2, 1), gear_heavy2),
      ("long · 4 tall", "Seals its mount (top) face", "", (2, 4, 1), gear_long2)]),
    ("Comms array · T1 · 1×3×1 · option A, thicker",
     ["As drawn: a 10 cm mast and 5 cm spars; at 30 m on a 1080p screen (70° view) that is about 2.6 px and 1.3 px, so it shimmers.",
      "Revised: mast 22 cm tapering to 14, spars 10 by 24 cm and stepped in length."],
     [("A · mast and spars", "seals nothing", (1, 3, 1), D0.comms_a)],
     [("A · mast, thicker", "Seals nothing", "", (1, 3, 1), comms_a2)]),
    ("T2 mining laser · 2×2×4 · housing in whole blocks",
     ["As drawn: the housing is 1.5 blocks deep, so the second row of blocks is half filled and its sides can't seal; the glow is pink, off the palette.",
      "Revised: housing 2 blocks, barrel 2 blocks, utility violet."],
     [("T2 mining laser", "seals its mount face", (2, 2, 4), D0.laser_t2)],
     [("T2 mining laser", "Housing's 8 blocks seal fully", "Barrel blocks seal nothing", (2, 2, 4), laser_t2b)]),
]

FONT = 'font-family="Helvetica, Arial, sans-serif"'

def old_card(name, note, dims, fn):
    m = re.match(r'<svg width="(\d+)" height="(\d+)"[^>]*>(.*)</svg>$', card0(name, note, dims, fn), re.S)
    return max(int(m.group(1)), 150), int(m.group(2)) + 14, f'<g transform="translate(0,14)">{m.group(3)}</g>'

def new_card(name, seal, note, dims, fn):
    W, H, D = dims
    sc = FScene(); fn(sc, W, H, D)
    corner = Scene(); corner.box(0, 0, 0, W, max(H, 1.9), D, "#000000"); corner.box(W + 0.6, 0, 0, W + 1.4, 1.9, 0.4, "#000000")
    x0, x1, y0, y1 = bounds(corner)
    wpx, hpx = max(x1 - x0 + 40, 7.0 * max(len(seal), len(note)) + 24), y1 - y0 + 88
    body, P = sc.svg(20 - x0, 70 - y0)
    s = f'<text x="10" y="19" font-size="13" font-weight="bold" fill="{INK}">{name}</text>'
    s += f'<text x="10" y="35" font-size="11.5" font-weight="bold" fill="#1f7a45">{seal}</text><text x="10" y="50" font-size="11" fill="#6b7280">{note}</text>'
    return wpx, hpx, s + box_outline(P, W, H, D) + body + figure_svg(P, (W + 1.0, 0, 0.2))

def sheet():
    out, y, width = [], 108, 1340
    for title, why, olds, news in ROWS:
        out.append(f'<text x="22" y="{y}" font-size="16" font-weight="bold" fill="{INK}">{title}</text>'); y += 20
        for k, line in enumerate(why):
            out.append(f'<text x="22" y="{y}" font-size="12" fill="{"#a13a2a" if k == 0 else "#1d4f9c"}">{line}</text>'); y += 17
        cards = [(old_card(*o), False) for o in olds] + [(new_card(*n), True) for n in news]
        rowh, x = max(c[0][1] for c in cards), 22
        for i, ((w, h, inner), new) in enumerate(cards):
            if new and (i == 0 or not cards[i - 1][1]):
                out.append(f'<path d="M{x + 4},{y + rowh / 2} h22 m-9,-8 l9,8 l-9,8" fill="none" stroke="#1d4f9c" stroke-width="2.5"/>'); x += 40
            edge, tag, tagc = ("#1d4f9c", "REVISED", "#1d4f9c") if new else ("#c9ced6", "AS DRAWN", "#8a909b")
            out.append(f'<g transform="translate({x},{y + rowh - h})"><rect width="{w:.0f}" height="{h:.0f}" fill="#fff" stroke="{edge}" stroke-width="{2 if new else 1}"/>'
                       f'<text x="{w - 8:.0f}" y="{h - 8:.0f}" font-size="9.5" font-weight="bold" text-anchor="end" fill="{tagc}">{tag}</text>{inner}</g>')
            x += w + 12
        width = max(width, x + 10); y += rowh + 34
    head = (f'<text x="22" y="34" font-size="21" font-weight="bold" fill="{INK}">Device looks · Fable revisions beside the originals they replace · 1 m blocks · 1.8 m figure</text>'
            f'<text x="22" y="56" font-size="13" fill="{INK}">Red line: what breaks a rule as drawn. Blue line and blue frame: the revision. Green: what the revision seals.</text>'
            f'<text x="22" y="74" font-size="13" fill="{INK}">Hollows here have real depth, and every fitting in one touches its walls, floor or roof. Bodies are plain steel: the body keeps paint, so a kind must read by pattern and accent alone.</text>')
    return (f'<svg xmlns="http://www.w3.org/2000/svg" width="{width:.0f}" height="{y:.0f}"><rect width="{width:.0f}" height="{y:.0f}" fill="#f6f7f9"/>'
            + head + "".join(out) + "</svg>").replace("<text ", f"<text {FONT} ")   # MuPDF doesn't inherit the root's font

if __name__ == "__main__":
    svg = sheet()
    if len(sys.argv) > 2: open(sys.argv[2], "w", encoding="utf-8").write(svg)
    import pymupdf
    pymupdf.open(stream=svg.encode("utf-8"), filetype="svg")[0].get_pixmap(matrix=pymupdf.Matrix(1.5, 1.5), alpha=False).save(sys.argv[1])
