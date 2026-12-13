"""Living fittings, greyed (T7.40 proof step 1): every piece of living-fittings-list.md in its first style, flat greys,
drawn at its real size at the bottom and front of its cells, beside a 1.8 m figure using it as the list says.
Reuses iso3d.py and device_set_full.py's scene (GScene) and decal helper; edits no other file. The front is +z (viewer's left).

Checks run on every card before it is drawn, and any failure stops the render:
  1. every part of a piece lies inside its cell box;
  2. no two parts pass through each other, and the figure passes through no part;
  3. no two faces lie in the same plane facing the same way while overlapping (no z-fighting);
  4. nothing floats: every part touches the floor or a part that does (a curtain's drop rods touch the ceiling).

    python living_sheet.py out-stem          (writes out-stem-1.png ... ; needs PyMuPDF)"""
import heapq, math, sys
from iso3d import Scene, Piece, cross, sub, norm, INK, C30, S30, K
from device_set_full import GScene, rc

TOP, BODY, FRAME, DARK, SOFT, SOIL = "#d3d7dc", "#a9afb7", "#7e848d", "#585e67", "#c3c8ce", "#6a645c"
WALL = "#bcc1c8"
FIG, GLASS, USE = "#93a7c4", "#dde2e8@0.30", "#7fb07f"
dot = lambda a, b: a[0] * b[0] + a[1] * b[1] + a[2] * b[2]
add = lambda a, b: (a[0] + b[0], a[1] + b[1], a[2] + b[2])
mul = lambda a, k: (a[0] * k, a[1] * k, a[2] * k)
dist = lambda a, b: math.sqrt(dot(sub(a, b), sub(a, b)))


class LScene(GScene):
    """GScene plus hexahedra (oriented boxes for limbs) and balls; pieces may be flagged fig, embed or ceiling."""
    def hexa(self, c8, col):
        pc = Piece(); cen = tuple(sum(p[i] for p in c8) / 8 for i in range(3))
        for ix in ([0, 1, 2, 3], [4, 5, 6, 7], [0, 1, 5, 4], [1, 2, 6, 5], [2, 3, 7, 6], [3, 0, 4, 7]):
            pts = [c8[i] for i in ix]; nrm = cross(sub(pts[1], pts[0]), sub(pts[2], pts[0]))
            mid = tuple(sum(p[i] for p in pts) / 4 for i in range(3))
            if dot(nrm, sub(mid, cen)) < 0: pts = pts[::-1]
            pc.faces.append((pts, col, False))
        pc.layer = self.layer; self.pieces.append(pc); self._last = pc; return pc
    def beam(self, a, b, tw, td, lat, col):
        d = norm(sub(b, a)); l = sub(lat, mul(d, dot(lat, d)))
        if dot(l, l) < 1e-6: l = sub((0, 1, 0), mul(d, d[1]))
        l = norm(l); m = cross(d, l); c = []
        for e in (a, b):
            for su, sv in ((-1, -1), (1, -1), (1, 1), (-1, 1)): c.append(add(e, add(mul(l, su * tw / 2), mul(m, sv * td / 2))))
        return self.hexa(c, col)
    def ball(self, c, r, col, n=6):
        ys = [c[1] - r + 2 * r * k / n for k in range(n + 1)]; rr = lambda y: math.sqrt(max(0.0, r * r - (y - c[1]) ** 2))
        return [self.frustum("y", (c[0], c[2]), max(rr(ys[k]), 0.012), max(rr(ys[k + 1]), 0.012), ys[k], ys[k + 1], col, n=14) for k in range(n)]


# ================================================================== the figure: 1.8 m, hip 0.9, seated eye 0.45 + 0.82
L1, L2 = 0.34, 0.44                                                       # upper arm; forearm and hand

def arm(S, T, side):
    hint = (side, -0.6, -0.2)
    if T is not None and len(T) == 2: T, hint = T
    if T is None: E = (S[0], S[1] - L1, S[2]); return E, (S[0], E[1] - L2, S[2])
    d = dist(S, T); u = norm(sub(T, S))
    if d >= L1 + L2 - 1e-6: return add(S, mul(u, L1)), add(S, mul(u, L1 + L2))
    a = (L1 * L1 - L2 * L2 + d * d) / (2 * d); h = math.sqrt(max(0.0, L1 * L1 - a * a))
    hint = norm(hint); p = sub(hint, mul(u, dot(hint, u)))
    p = norm(p) if dot(p, p) > 1e-6 else (1, 0, 0)
    return add(S, add(mul(u, a), mul(p, h))), T

def _upper(J, pelvis, lean, hands):
    up = (0, math.cos(lean), math.sin(lean)); neck = add(pelvis, mul(up, 0.64)); J.update(pelvis=pelvis, neck=neck)
    for sd, k in ((1, "r"), (-1, "l")):
        S = add(sub(neck, mul(up, 0.04)), (0.225 * sd, 0, 0)); E, H = arm(S, (hands or {}).get(k), sd)
        J["s" + k], J["e" + k], J["h" + k] = S, E, H
    return J

def stand(base=0.0, lean=0.0, hands=None):
    J = {}
    for sd, k in ((1, "r"), (-1, "l")):
        u = 0.09 * sd
        J.update({"hip" + k: (u, base + 0.9, 0), "knee" + k: (u, base + 0.5, 0), "ank" + k: (u, base + 0.09, 0),
                  "heel" + k: (u, base + 0.045, -0.06), "toe" + k: (u, base + 0.045, 0.2)})
    return _upper(J, (0, base + 0.86, 0), math.radians(lean), hands)

def sit(seat, lean=0.0, hands=None, legs="down"):
    a = math.radians(lean); J = {}
    for sd, k in ((1, "r"), (-1, "l")):
        u = 0.09 * sd; J["hip" + k] = (u, seat + 0.075, 0)
        if legs == "down":
            J.update({"knee" + k: (u, seat + 0.075, 0.47), "ank" + k: (u, 0.09, 0.47), "heel" + k: (u, 0.045, 0.41), "toe" + k: (u, 0.045, 0.67)})
        elif legs == "straight":
            J.update({"knee" + k: (u, seat + 0.075, 0.45), "ank" + k: (u, seat + 0.075, 0.82), "heel" + k: (u, seat + 0.03, 0.885), "toe" + k: (u, seat + 0.25, 0.885)})
        else:                                                             # knees up
            J.update({"knee" + k: (u, seat + 0.42, 0.33), "ank" + k: (u, seat + 0.1, 0.6), "heel" + k: (u, seat + 0.045, 0.55), "toe" + k: (u, seat + 0.045, 0.78)})
    if hands is None: hands = {"r": (0.2, seat + 0.3, 0.3), "l": (-0.2, seat + 0.3, 0.3)}
    return _upper(J, (0, seat + 0.01 + 0.11 * abs(math.sin(a)), 0), a, hands)

def kneel(hands=None):
    J = {}
    for sd, k in ((1, "r"), (-1, "l")):
        u = 0.09 * sd
        J.update({"hip" + k: (u, 0.52, 0), "knee" + k: (u, 0.065, 0), "ank" + k: (u, 0.065, -0.42), "heel" + k: (u, 0.045, -0.42), "toe" + k: (u, 0.045, -0.6)})
    return _upper(J, (0, 0.47, 0), 0.0, hands)

def lie(s):
    """On the back along +w, head top at w = 0, heels at w = 1.8."""
    J = {"pelvis": (0, s + 0.115, 0.94), "neck": (0, s + 0.115, 0.30)}
    for sd, k in ((1, "r"), (-1, "l")):
        u, v = 0.09 * sd, 0.225 * sd
        J.update({"s" + k: (v, s + 0.05, 0.34), "e" + k: (v, s + 0.05, 0.68), "h" + k: (v, s + 0.05, 1.12),
                  "hip" + k: (u, s + 0.07, 0.9), "knee" + k: (u, s + 0.07, 1.32), "ank" + k: (u, s + 0.07, 1.72),
                  "heel" + k: (u, s + 0.05, 1.755), "toe" + k: (u, s + 0.25, 1.755)})
    return J

def figure(s, J, at, facing):
    """Draw pose J (local: u right, y up, w forward) standing at at = (x, z), facing (fx, fz)."""
    f = facing; l = (f[1], -f[0])
    W = lambda p: (at[0] + p[0] * l[0] + p[2] * f[0], p[1], at[1] + p[0] * l[1] + p[2] * f[1])
    lat = (l[0], 0, l[1]); made = []
    up = norm(sub(J["neck"], J["pelvis"]))
    made.append(s.beam(W(J["pelvis"]), W(J["neck"]), 0.36, 0.22, lat, FIG))
    made.append(s.beam(W(J["neck"]), W(add(J["neck"], mul(up, 0.08))), 0.1, 0.1, lat, FIG))
    made += s.ball(W(add(J["neck"], mul(up, 0.19))), 0.11, FIG)
    for k in "rl":
        for a, b, t, d in (("s", "e", 0.09, 0.09), ("e", "h", 0.08, 0.08), ("hip", "knee", 0.13, 0.13), ("knee", "ank", 0.11, 0.11), ("heel", "toe", 0.09, 0.08)):
            made.append(s.beam(W(J[a + k]), W(J[b + k]), t, d, lat, FIG))
    for pc in made: pc.fig = True


# ================================================================== pieces (each built at its own origin, front +z)
def B(s, x0, y0, z0, x1, y1, z1, col): return s.box(x0, y0, z0, x1, y1, z1, col)

def bed_level(s, mt, x0=0.05, x1=0.95):
    B(s, x0, mt - 0.14, 0.05, x1, mt - 0.08, 1.95, FRAME); B(s, x0 + 0.02, mt - 0.08, 0.05, x1 - 0.02, mt, 1.95, SOFT)

def posts(s, top, x0=0.05, x1=0.95):
    for x in (x0, x1 - 0.05):
        for z in (0, 1.95): B(s, x, 0, z, x + 0.05, top, z + 0.05, FRAME)

def bed(s): posts(s, 0.5); bed_level(s, 0.5)
def double_bed(s): posts(s, 0.5, 0.25, 1.75); bed_level(s, 0.5, 0.25, 1.75)

def bunk(n):
    def build(s):
        tops = [0.45, 1.6, 2.75][:n]; ptop = tops[-1] + 0.15
        posts(s, ptop)
        for t in tops: bed_level(s, t)
        B(s, 0.05, tops[-1] + 0.05, 0.05, 0.09, tops[-1] + 0.12, 1.95, FRAME)          # guard rail, post to post
        for z in (1.4, 1.86): B(s, 0.95, 0, z, 0.99, ptop, z + 0.04, DARK)                # ladder on the use side
        y = 0.28
        while y < tops[-1] - 0.1: B(s, 0.96, y, 1.44, 0.98, y + 0.03, 1.86, DARK); y += 0.3
    return build

def table(W, D):
    def build(s):
        B(s, 0, 0.71, 0, W, 0.75, D, TOP)
        for x in (0.04, W - 0.1):
            for z in (0.04, D - 0.1): B(s, x, 0, z, x + 0.06, 0.71, z + 0.06, FRAME)
        if W >= 3: s.frustum("y", (W / 2, D / 2), 0.07, 0.07, 0.03, 0.71, FRAME, n=12); s.frustum("y", (W / 2, D / 2), 0.3, 0.3, 0, 0.03, FRAME, n=20)
    return build

def seat(s):
    for x in (0.275, 0.685): B(s, x, 0, 0.5, x + 0.04, 0.9, 0.54, FRAME); B(s, x, 0, 0.93, x + 0.04, 0.41, 0.97, FRAME)
    B(s, 0.275, 0.41, 0.54, 0.725, 0.45, 0.97, SOFT); B(s, 0.315, 0.55, 0.505, 0.685, 0.88, 0.535, BODY)

def counter(W, D, sink=False, hob=False):
    def build(s):
        z0 = D - 0.6
        B(s, 0.03, 0, z0, W - 0.03, 0.1, D - 0.09, DARK)
        if not sink: B(s, 0, 0.1, z0, W, 0.86, D - 0.03, BODY)
        else:                                                              # a bowl let into the top: carcass, a ring round the bowl, bowl floor
            B(s, 0, 0.1, z0, W, 0.7, D - 0.03, BODY); B(s, 0.2, 0.7, D - 0.5, 0.8, 0.72, D - 0.12, DARK)
            for a in ((0, 0.7, z0, W, 0.86, D - 0.5), (0, 0.7, D - 0.12, W, 0.86, D - 0.03), (0, 0.7, D - 0.5, 0.2, 0.86, D - 0.12), (0.8, 0.7, D - 0.5, W, 0.86, D - 0.12)):
                B(s, *a, BODY)
        if not sink: B(s, 0, 0.86, z0, W, 0.9, D, TOP)
        else:
            for a in ((0, 0.86, z0, W, 0.9, D - 0.5), (0, 0.86, D - 0.12, W, 0.9, D), (0, 0.86, D - 0.5, 0.2, 0.9, D - 0.12), (0.8, 0.86, D - 0.5, W, 0.9, D - 0.12)):
                B(s, *a, TOP)
            s.frustum("y", (0.5, D - 0.55), 0.02, 0.02, 0.9, 0.95, DARK, n=8); B(s, 0.48, 0.95, D - 0.57, 0.52, 0.99, D - 0.38, DARK)
        n = int(round(W * 2))
        for i in range(n):                                                 # doors: one per half metre, a gap line and a pull each
            x = i * W / n
            s._box = (0, 0.1, z0, W, 0.86 if not sink else 0.7, D - 0.03); s._last = s.pieces[1]
            if i: rc(s, "+z", x - 0.006, 0.03, x + 0.006, 0.73 if not sink else 0.57, DARK)
            if hob: break
            hx = x + (W / n - 0.12 if i % 2 == 0 else 0.08); B(s, hx, 0.62 if not sink else 0.5, D - 0.03, hx + 0.04, 0.72 if not sink else 0.6, D - 0.01, DARK)
        if hob:                                                            # oven door, its window and bar; four rings on the top
            s._box = (0, 0.1, z0, W, 0.86, D - 0.03); s._last = s.pieces[1]
            rc(s, "+z", 0.12, 0.08, 0.88, 0.62, FRAME); rc(s, "+z", 0.22, 0.18, 0.78, 0.45, DARK)
            B(s, 0.15, 0.66, D - 0.03, 0.85, 0.69, D - 0.01, DARK)
            for cx in (0.3, 0.7):
                for cz in (D - 0.43, D - 0.17): s.frustum("y", (cx, cz), 0.1, 0.1, 0.9, 0.912, DARK, n=16)
    return build

def counter_corner(s):
    """The joined unit where like neighbours sit on two perpendicular sides (-x and +z): top and carcass turn an L along the back and +x walls."""
    B(s, 0, 0, 0, 1, 0.1, 0.51, DARK); B(s, 0.49, 0, 0.51, 1, 0.1, 1.0, DARK)
    B(s, 0, 0.1, 0, 1, 0.86, 0.57, BODY); B(s, 0.43, 0.1, 0.57, 1, 0.86, 1.0, BODY)
    B(s, 0, 0.86, 0, 1, 0.9, 0.6, TOP); B(s, 0.4, 0.86, 0.6, 1, 0.9, 1.0, TOP)
    B(s, 0.2, 0.62, 0.57, 0.24, 0.72, 0.59, DARK); B(s, 0.41, 0.62, 0.8, 0.43, 0.72, 0.84, DARK)

def desk(W, ped="+x", leg=True):
    """Top 0.75, 0.7 deep; a drawer pedestal at one end, an end panel at the other (none where it joins), a back panel, knee room."""
    def build(s):
        B(s, 0, 0.72, 0, W, 0.75, 0.7, TOP)
        px = (W - 0.42, W) if ped == "+x" else (0, 0.42)
        B(s, px[0], 0, 0, px[1], 0.72, 0.66, BODY)
        s._box = (px[0], 0, 0, px[1], 0.72, 0.66); s._last = s.pieces[-1]
        for v in (0.24, 0.48): rc(s, "+z", 0.02, v - 0.006, 0.4, v + 0.006, DARK)
        for v in (0.12, 0.36, 0.6): B(s, px[0] + 0.17, v - 0.015, 0.66, px[0] + 0.25, v + 0.015, 0.68, DARK)
        k0, k1 = (0, px[0]) if ped == "+x" else (px[1], W)
        if leg:
            lx = (0, 0.04) if ped == "+x" else (W - 0.04, W); B(s, lx[0], 0, 0, lx[1], 0.72, 0.66, FRAME)
            k0, k1 = (0.04, px[0]) if ped == "+x" else (px[1], W - 0.04)
        B(s, k0, 0.15, 0.02, k1, 0.72, 0.04, FRAME)
    return build

def desk_corner(s):
    """The joined unit where desks meet on two perpendicular sides (+x and +z): the top turns an L along the back and -x walls."""
    B(s, 0, 0.72, 0, 1, 0.75, 0.7, TOP); B(s, 0, 0.72, 0.7, 0.7, 0.75, 1.0, TOP)
    B(s, 0, 0, 0, 0.06, 0.72, 0.06, FRAME)
    B(s, 0.06, 0.15, 0.02, 1, 0.72, 0.04, FRAME); B(s, 0.02, 0.15, 0.06, 0.04, 0.72, 1.0, FRAME)

def screen(n):
    """Wall screens joined into one bank: one panel, a frame only round the outside; pictograms and graphs, no text."""
    def build(s):
        W = n; y0, y1 = 0.92, 1.88
        B(s, 0.02, y0, 0, W - 0.02, y1, 0.035, DARK)
        for i in range(n):
            u = i + 0.06 - 0.02
            if i: rc(s, "+z", i - 0.02 - 0.004, 0.02, i - 0.02 + 0.004, y1 - y0 - 0.02, FRAME)
            for k, h in enumerate((0.18, 0.32, 0.24, 0.42, 0.3)): rc(s, "+z", u + 0.06 + k * 0.08, 0.1, u + 0.11 + k * 0.08, 0.1 + h, SOFT)
            s.decal("+z", "poly", [(u + 0.5, 0.12), (u + 0.62, 0.3), (u + 0.72, 0.22), (u + 0.86, 0.5), (u + 0.86, 0.54), (u + 0.72, 0.27), (u + 0.62, 0.35), (u + 0.5, 0.17)], TOP)
            s.decal("+z", "disc", (u + 0.25 + 0.4 * (i % 2), 0.72, 0.11), BODY); s.decal("+z", "disc", (u + 0.25 + 0.4 * (i % 2), 0.72, 0.05), DARK)
            rc(s, "+z", u + 0.5 - 0.4 * (i % 2), 0.66, u + 0.82 - 0.4 * (i % 2), 0.7, SOFT); rc(s, "+z", u + 0.5 - 0.4 * (i % 2), 0.75, u + 0.72 - 0.4 * (i % 2), 0.79, SOFT)
        for a in ((0, y0 - 0.02, 0, W, y0, 0.045), (0, y1, 0, W, y1 + 0.02, 0.045), (0, y0, 0, 0.02, y1, 0.045), (W - 0.02, y0, 0, W, y1, 0.045)): B(s, *a, FRAME)
    return build

def toilet(s):
    B(s, 0.3, 0, 0.3, 0.7, 0.75, 0.48, BODY)                                # cistern
    B(s, 0.38, 0, 0.48, 0.62, 0.2, 0.85, BODY); B(s, 0.3, 0.2, 0.48, 0.7, 0.37, 1.0, BODY)   # pedestal, bowl
    B(s, 0.31, 0.37, 0.5, 0.69, 0.4, 0.99, SOFT); B(s, 0.31, 0.37, 0.48, 0.69, 0.74, 0.5, SOFT)   # seat, raised lid

def basin(s):
    B(s, 0.225, 0.66, 0.55, 0.775, 0.7, 1.0, BODY)
    for a in ((0.225, 0.7, 0.55, 0.775, 0.85, 0.62), (0.225, 0.7, 0.96, 0.775, 0.85, 1.0), (0.225, 0.7, 0.62, 0.265, 0.85, 0.96), (0.735, 0.7, 0.62, 0.775, 0.85, 0.96)):
        B(s, *a, BODY)
    s.frustum("y", (0.5, 0.585), 0.02, 0.02, 0.85, 0.91, DARK, n=8); B(s, 0.48, 0.91, 0.565, 0.52, 0.95, 0.72, DARK)

def shower(s):
    B(s, 0, 0, 0, 2, 0.06, 2, BODY)                                        # tray
    B(s, 0, 0.06, 0, 2, 2.3, 0.04, BODY); B(s, 0, 0.06, 0.04, 0.04, 2.3, 1.995, BODY)   # back and side walls
    B(s, 0.04, 2.26, 1.955, 1.955, 2.3, 1.995, FRAME); B(s, 1.955, 2.26, 0.04, 1.995, 2.3, 1.955, FRAME)   # top rails
    B(s, 1.955, 0.06, 1.955, 1.995, 2.3, 1.995, FRAME)                      # corner post
    B(s, 0.04, 0.06, 1.955, 1.955, 0.1, 1.995, FRAME); rc(s, "+z", 0, 0.04, 1.915, 2.16, GLASS); rc(s, "+z", 0.95, 0.04, 0.97, 2.16, FRAME)
    B(s, 1.955, 0.06, 0.04, 1.995, 0.1, 1.955, FRAME); rc(s, "+x", 0, 0.04, 1.915, 2.16, GLASS)
    s.frustum("y", (1.0, 0.06), 0.02, 0.02, 0.06, 2.2, DARK, n=8); B(s, 0.98, 2.2, 0.04, 1.02, 2.24, 0.5, DARK)
    s.frustum("y", (1.0, 0.45), 0.08, 0.08, 2.1, 2.2, DARK, n=16)

def bath(s):
    B(s, 0.125, 0, 0.3, 0.875, 0.08, 2.0, BODY)
    for a in ((0.125, 0.08, 0.3, 0.875, 0.55, 0.38), (0.125, 0.08, 1.92, 0.875, 0.55, 2.0), (0.125, 0.08, 0.38, 0.185, 0.55, 1.92), (0.815, 0.08, 0.38, 0.875, 0.55, 1.92)):
        B(s, *a, BODY)
    s.frustum("y", (0.5, 1.96), 0.02, 0.02, 0.55, 0.65, DARK, n=8); B(s, 0.48, 0.65, 1.81, 0.52, 0.69, 1.98, DARK)

def locker(W=1):
    def build(s):
        B(s, 0.05, 0, 0.45, W - 0.05, 1.9, 0.98, BODY)
        for i in range(W):
            if i: rc(s, "+z", i - 0.058, 0, i - 0.042, 1.9, DARK)                     # the joint between doors
            for k in range(3): rc(s, "+z", i + 0.1, 1.55 + k * 0.08, i + 0.55, 1.58 + k * 0.08, DARK)
        for i in range(W): B(s, i + 0.73, 0.95, 0.98, i + 0.77, 1.15, 1.0, DARK)
    return build

def cabinet(s):
    B(s, 0.27, 0, 0.52, 0.73, 0.04, 0.98, DARK); B(s, 0.27, 0.04, 0.5, 0.73, 0.51, 0.98, BODY); B(s, 0.25, 0.51, 0.5, 0.75, 0.55, 1.0, TOP)
    s._box = (0.27, 0.04, 0.5, 0.73, 0.51, 0.98); s._last = s.pieces[1]
    for v in (0.23, 0.45): rc(s, "+z", 0.02, v - 0.006, 0.44, v + 0.006, DARK)
    for y in (0.14, 0.34): B(s, 0.47, y, 0.98, 0.53, y + 0.03, 1.0, DARK)

def chest(s):
    B(s, 0.1, 0, 0.55, 0.9, 0.41, 1.0, BODY); rc(s, "+z", 0.12, 0, 0.18, 0.41, FRAME); rc(s, "+z", 0.62, 0, 0.68, 0.41, FRAME); rc(s, "+z", 0.36, 0.28, 0.44, 0.38, DARK)
    B(s, 0.1, 0.41, 0.55, 0.9, 0.45, 1.0, TOP)
    for x in (0.06, 0.9): B(s, x, 0.28, 0.7, x + 0.04, 0.32, 0.85, DARK)

def shelf(s):
    for x in (0.05, 0.92): B(s, x, 0, 0.6, x + 0.03, 1.9, 1.0, FRAME)
    B(s, 0.08, 0, 0.6, 0.92, 1.9, 0.62, BODY)
    for y0, y1 in ((0, 0.06), (0.45, 0.48), (0.9, 0.93), (1.35, 1.38), (1.78, 1.82)): B(s, 0.08, y0, 0.62, 0.92, y1, 0.98, TOP)
    import random; rnd = random.Random(7)                                    # books, blank spines
    for yb in (0.06, 0.48, 0.93, 1.38):
        x = 0.1 if yb < 1 else 0.6
        while x < 0.8:
            w = rnd.choice((0.03, 0.04, 0.05, 0.06)); h = rnd.choice((0.2, 0.24, 0.27, 0.3)); zf = rnd.choice((0.95, 0.94))
            if x + w > 0.9: break
            B(s, x, yb, zf - 0.24, x + w, yb + h, zf, rnd.choice((BODY, FRAME, SOFT, DARK))); x += w
            if rnd.random() < 0.15: x += 0.08

def bench(n=1, arms=True):
    def build(s):
        B(s, 0.10, 0.40, 0.5, n - 0.10, 0.45, 1.0, SOFT)
        for x in (0.04, n - 0.10): B(s, x, 0, 0.5, x + 0.06, 0.65, 1.0, FRAME)
        for i in range(1, n): B(s, i - 0.02, 0, 0.55, i + 0.02, 0.40, 0.95, FRAME)
    return build

def console(s):
    B(s, 0.1, 0, 0.5, 0.9, 0.8, 0.98, BODY)
    s.prism([(0.8, 0.5), (0.8, 1.0), (0.88, 1.0), (0.995, 0.5)], 0.1, 0.9, BODY)
    p = lambda t: (0.88 + 0.115 * t, 1.0 - 0.5 * t); n = norm((0.0, 0.5, 0.115)); n = (n[1], n[2])
    a, b = p(0.15), p(0.85); s.prism([a, b, (b[0] + n[0] * 0.008, b[1] + n[1] * 0.008), (a[0] + n[0] * 0.008, a[1] + n[1] * 0.008)], 0.2, 0.8, DARK)
    for i in range(4): B(s, 0.2 + i * 0.17, 0.6, 0.98, 0.3 + i * 0.17, 0.66, 1.0, DARK)

def med_bed(s):
    for x in (0.05, 0.9):
        B(s, x, 0, 0, x + 0.05, 0.95, 0.05, FRAME); B(s, x, 0, 1.95, x + 0.05, 0.62, 2.0, FRAME)
    B(s, 0.1, 0.5, 0.0, 0.9, 0.95, 0.04, BODY)                                # head board, post to post
    bed_level(s, 0.7)
    for z in (0.5, 1.5): B(s, 0.05, 0.62, z, 0.07, 0.85, z + 0.03, DARK)
    B(s, 0.05, 0.85, 0.45, 0.07, 0.89, 1.58, DARK)

def med_stand(s):
    s.frustum("y", (0.5, 0.7), 0.29, 0.29, 0, 0.04, FRAME, n=20); s.frustum("y", (0.5, 0.7), 0.015, 0.015, 0.04, 1.86, DARK, n=8)
    B(s, 0.35, 1.86, 0.685, 0.65, 1.89, 0.715, DARK)
    for x in (0.36, 0.54): B(s, x + 0.04, 1.83, 0.69, x + 0.06, 1.86, 0.71, DARK); B(s, x, 1.55, 0.67, x + 0.1, 1.83, 0.73, SOFT)

def curtain(s):
    for x in (0.08, 0.9): B(s, x, 1.97, 0.94, x + 0.02, 2.0, 0.96, DARK)
    B(s, 0.02, 1.94, 0.93, 0.98, 1.97, 0.97, DARK)
    for i in range(8):
        x = 0.04 + i * 0.115; z0 = 0.935 if i % 2 == 0 else 0.95
        B(s, x, 0.1, z0, x + 0.115, 1.94, z0 + 0.015, SOFT)
    s.pieces[0].ceiling = s.pieces[1].ceiling = True

def rug(s):
    B(s, 0.03, 0, 0.03, 0.97, 0.02, 0.97, SOFT); rc(s, "+y", 0.06, 0.06, 0.88, 0.88, BODY); rc(s, "+y", 0.14, 0.14, 0.80, 0.80, SOFT)

def planter(s):
    c = (0.5, 0.72)
    s.frustum("y", c, 0.2, 0.25, 0, 0.46, BODY, n=20); s.frustum("y", c, 0.27, 0.27, 0.46, 0.5, BODY, n=20); s.frustum("y", c, 0.24, 0.24, 0.5, 0.51, SOIL, n=20)
    for dx, dz, h in ((0, 0, 0.98), (0.1, 0.08, 0.86), (-0.12, 0.05, 0.8), (0.06, -0.12, 0.92), (-0.08, -0.1, 0.76)):
        cx, cz = c[0] + dx, c[1] + dz
        s.frustum("y", (cx, cz), 0.014, 0.008, 0.51, h, FRAME, n=6)
        for j, y in enumerate((h - 0.06, h - 0.2, h - 0.32)):
            for k in range(3):
                a = 2.1 * k + j + dx * 9
                pc = s.spike((cx, y, cz), (math.cos(a), 0.6, math.sin(a)), 0.025, 0.15, SOFT)
                if pc: pc.embed = True
    for k in range(7):                                                     # blades from the soil
        a = 2 * math.pi * k / 7; r = 0.16
        pc = s.spike((c[0] + r * math.cos(a), 0.505, c[1] + r * math.sin(a)), (0.25 * math.cos(a), 1, 0.25 * math.sin(a)), 0.02, 0.36, BODY)
        if pc: pc.embed = True

def bin_(s):
    s.frustum("y", (0.5, 0.78), 0.18, 0.2, 0, 0.46, BODY, n=18); s.frustum("y", (0.5, 0.78), 0.21, 0.21, 0.46, 0.5, FRAME, n=18)


# ================================================================== cards
class Card:
    def __init__(self, name, value):
        self.name, self.value, self.s, self.boxes, self.uses, self.lines = name, value, LScene(), [], [], []
    def put(self, build, dims, at=(0, 0), rot=0, box=True, wall=False):
        """Build a piece in its own cell box, check it lies inside, then turn it (quarter turns: 1 faces -x, 2 faces -z) and set it down.
        wall: the piece stands against the back of its cells, on a thin wall slab drawn just outside the box."""
        W, H, D = dims; sub_ = LScene(); build(sub_)
        if wall:
            dz = min(p[2] for pc in sub_.pieces for f in pc.faces for p in f[0])
            for pc in sub_.pieces:
                pc.faces = [([(p[0], p[1], p[2] - dz) for p in f[0]],) + tuple(f[1:]) for f in pc.faces]
                pc.decals = [([(p[0], p[1], p[2] - dz) for p in d[0]],) + tuple(d[1:]) for d in pc.decals]
        for pc in sub_.pieces:
            for pts, *_ in pc.faces:
                for p in pts:
                    if not all(-1e-6 <= p[i] <= dims[i] + 1e-6 for i in range(3)): raise ValueError(f"{self.name}: {p} is outside its cell box {dims}")
        T = {0: lambda x, z: (x, z), 1: lambda x, z: (D - z, x), 2: lambda x, z: (W - x, D - z), 3: lambda x, z: (z, W - x)}[rot]
        mv = lambda p: (T(p[0], p[2])[0] + at[0], p[1], T(p[0], p[2])[1] + at[1])
        for pc in sub_.pieces:
            pc.faces = [([mv(p) for p in f[0]],) + tuple(f[1:]) for f in pc.faces]
            pc.decals = [([mv(p) for p in d[0]],) + tuple(d[1:]) for d in pc.decals]
            pc.top = H; self.s.pieces.append(pc)
        if wall:
            ws = LScene(); ws.box(0, 0, -0.06, W, H, 0, WALL)
            for pc in ws.pieces: pc.faces = [([mv(p) for p in f[0]],) + tuple(f[1:]) for f in pc.faces]; pc.top = H; self.s.pieces.append(pc)
        if box: self.boxes.append((at, (D, H, W) if rot in (1, 3) else (W, H, D)))
        return self
    def slab(self, x0, z0, x1, z1, H):
        self.s.box(x0, 0, z0, x1, H, z1, WALL).top = H; return self
    def on_wall(self):
        """A wall-hung piece: it must touch the wall slab (the screen's back face lies on the wall's face at z = 0)."""
        assert any(abs(min(p[2] for f in pc.faces for p in f[0])) < 1e-9 for pc in self.s.pieces if pc.faces[0][1] != WALL), self.name
        return self
    def box(self, at, dims): self.boxes.append((at, dims)); return self
    def use(self, x, z): self.uses.append((x, z)); return self
    def fig(self, J, at, facing): figure(self.s, J, at, facing); return self


# ---------------------------------------------------------------- checks
def planes(pc):
    if not hasattr(pc, "_pl"):
        pc._pl = []
        for pts, *_ in pc.faces:
            n = cross(sub(pts[1], pts[0]), sub(pts[2], pts[0]))
            if dot(n, n) < 1e-14: continue
            n = norm(n); pc._pl.append((n, dot(n, pts[0])))
    return pc._pl

def samples(pc):
    if not hasattr(pc, "_sm"):
        out = []
        for pts, *_ in pc.faces:
            if len(pts) == 4:
                for i in range(7):
                    for j in range(7):
                        a, b = i / 6, j / 6
                        out.append(tuple((1 - a) * (1 - b) * pts[0][k] + a * (1 - b) * pts[1][k] + a * b * pts[2][k] + (1 - a) * b * pts[3][k] for k in range(3)))
            else:
                c = tuple(sum(p[k] for p in pts) / len(pts) for k in range(3)); out.append(c)
                for p in pts: out += [p, tuple((p[k] + c[k]) / 2 for k in range(3))]
        out.append(pc.centroid()); pc._sm = out
    return pc._sm

def aabb(pc):
    if not hasattr(pc, "_bb"):
        pts = [p for f in pc.faces for p in f[0]]
        pc._bb = (tuple(min(p[i] for p in pts) for i in range(3)), tuple(max(p[i] for p in pts) for i in range(3)))
    return pc._bb

def bb_meet(a, b, e): return all(a[0][i] < b[1][i] + e and b[0][i] < a[1][i] + e for i in range(3))
def inside(p, pc, e): return all(dot(n, p) - d < -e for n, d in planes(pc))
def near(p, pc, e): return all(dot(n, p) - d <= e for n, d in planes(pc))

def check(card):
    errs, P = [], card.s.pieces
    solid = [pc for pc in P if not getattr(pc, "fig", False)]; figs = [pc for pc in P if getattr(pc, "fig", False)]
    for i, a in enumerate(solid):                                           # 2: nothing passes through another part
        for b in solid[i + 1:]:
            if getattr(a, "embed", False) or getattr(b, "embed", False) or not bb_meet(aabb(a), aabb(b), -1e-3): continue
            if any(inside(p, b, 1e-3) for p in samples(a)) or any(inside(p, a, 1e-3) for p in samples(b)): errs.append(f"parts overlap near {tuple(round(v, 2) for v in a.centroid())}")
    for f in figs:                                                          # 2: the figure passes through nothing
        for b in solid:
            if not bb_meet(aabb(f), aabb(b), -1e-3): continue
            if any(inside(p, b, 2e-3) for p in samples(f)) or any(inside(p, f, 2e-3) for p in samples(b)):
                errs.append(f"figure part at {tuple(round(v, 2) for v in f.centroid())} passes through a part near {tuple(round(v, 2) for v in b.centroid())}")
    groups = {}                                                             # 3: no coplanar overlapping faces
    for k, pc in enumerate(solid):
        if getattr(pc, "asbuilt", False): continue                       # an existing game model is drawn as built, not re-checked here
        for pts, *_ in pc.faces:
            n = cross(sub(pts[1], pts[0]), sub(pts[2], pts[0]))
            if dot(n, n) < 1e-14: continue
            n = norm(n); groups.setdefault((round(n[0], 3), round(n[1], 3), round(n[2], 3), round(dot(n, pts[0]), 3)), []).append((k, pts, n))
    def in_poly(p, pts, n): return all(dot(cross(sub(pts[(i + 1) % len(pts)], pts[i]), sub(p, pts[i])), n) > 1e-4 for i in range(len(pts)))
    for g in groups.values():
        for i, (ka, pa, n) in enumerate(g):
            ca = tuple(sum(p[k] for p in pa) / len(pa) for k in range(3))
            probe = [ca] + [tuple(ca[k] + 0.8 * (p[k] - ca[k]) for k in range(3)) for p in pa]
            for kb, pb, _ in g[i + 1:]:
                if ka != kb and (any(in_poly(p, pb, n) for p in probe) or any(in_poly(p, pa, n) for p in [tuple(sum(q[k] for q in pb) / len(pb) for k in range(3))])):
                    errs.append(f"coplanar faces near {tuple(round(v, 2) for v in ca)}")
    held = {k for k, pc in enumerate(solid) if aabb(pc)[0][1] < 2e-3 or (getattr(pc, "ceiling", False) and aabb(pc)[1][1] > pc.top - 2e-3)}
    grow = True                                                             # 4: nothing floats
    while grow:
        grow = False
        for k, pc in enumerate(solid):
            if k in held: continue
            for j in list(held):
                o = solid[j]
                if bb_meet(aabb(pc), aabb(o), 4e-3) and (any(near(p, o, 3e-3) for p in samples(pc)) or any(near(p, pc, 3e-3) for p in samples(o))):
                    held.add(k); grow = True; break
    for k, pc in enumerate(solid):
        if k not in held: errs.append(f"part floats near {tuple(round(v, 2) for v in pc.centroid())}")
    if errs: raise ValueError(card.name + ": " + "; ".join(sorted(set(errs))[:8]))


# ---------------------------------------------------------------- drawing
def scr(p): return ((p[0] - p[2]) * C30 * K, -p[1] * K + (p[0] + p[2]) * S30 * K)

def paint_order(s):
    """Back-to-front order for convex parts: if two parts are apart along an axis, the one on the far side is drawn first."""
    P = s.pieces; n = len(P); bb = [aabb(pc) for pc in P]
    sb = []
    for pc in P:
        q = [scr(p) for f in pc.faces for p in f[0]]; sb.append((min(a for a, _ in q), max(a for a, _ in q), min(b for _, b in q), max(b for _, b in q)))
    cs = [sum(pc.centroid()) for pc in P]; after = [[] for _ in range(n)]; indeg = [0] * n
    for i in range(n):
        for j in range(i + 1, n):
            a, b = sb[i], sb[j]
            if a[1] <= b[0] or b[1] <= a[0] or a[3] <= b[2] or b[3] <= a[2]: continue
            ib = any(bb[i][1][k] <= bb[j][0][k] + 1e-6 for k in range(3)); jb = any(bb[j][1][k] <= bb[i][0][k] + 1e-6 for k in range(3))
            if ib and jb: continue
            first = i if ib else j if jb else (i if cs[i] <= cs[j] else j)
            second = j if first == i else i; after[first].append(second); indeg[second] += 1
    heap = [(cs[i], i) for i in range(n) if indeg[i] == 0]; heapq.heapify(heap); done, rank = set(), 0
    while len(done) < n:
        if not heap:
            k = min((i for i in range(n) if i not in done), key=lambda i: cs[i]); indeg[k] = 0; heap = [(cs[k], k)]
        _, i = heapq.heappop(heap)
        if i in done: continue
        done.add(i); P[i].layer = rank; rank += 1
        for j in after[i]:
            indeg[j] -= 1
            if indeg[j] == 0 and j not in done: heapq.heappush(heap, (cs[j], j))

def dashed(P, at, dims):
    W, H, D = dims; o = (at[0], 0, at[1])
    edges = [((0, H, 0), (W, H, 0)), ((W, H, 0), (W, H, D)), ((W, H, D), (0, H, D)), ((0, H, D), (0, H, 0)),
             ((W, 0, D), (W, H, D)), ((0, 0, D), (0, H, D)), ((W, 0, 0), (W, H, 0)), ((W, 0, D), (0, 0, D)), ((W, 0, 0), (W, 0, D))]
    s = ""
    for a, b in edges:
        A, Bp = P(add(o, a)), P(add(o, b)); s += f'<line x1="{A[0]:.1f}" y1="{A[1]:.1f}" x2="{Bp[0]:.1f}" y2="{Bp[1]:.1f}" stroke="#5577aa" stroke-width="1" stroke-dasharray="5 4"/>'
    return s

def render(card):
    check(card); s = card.s; paint_order(s)
    pts = [p for pc in s.pieces for f in pc.faces for p in f[0]]
    for at, (W, H, D) in card.boxes: pts += [(at[0] + x, y, at[1] + z) for x in (0, W) for y in (0, H) for z in (0, D)]
    for x, z in card.uses: pts += [(x + a, 0, z + b) for a in (0, 1) for b in (0, 1)]
    q = [scr(p) for p in pts]; x0, x1, y0, y1 = min(a for a, _ in q), max(a for a, _ in q), min(b for _, b in q), max(b for _, b in q)
    top = 50 + 15 * len(card.lines)
    wpx = max([x1 - x0 + 36, 7.4 * len(card.name) + 24, 6.4 * len(card.value) + 24] + [6.6 * len(t) + 24 for t, _ in card.lines]); hpx = y1 - y0 + top + 16
    body, P = s.svg(wpx / 2 - (x0 + x1) / 2, top - y0)
    use = ""
    for x, z in card.uses:
        c = [P((x + a, 0, z + b)) for a, b in ((0.04, 0.04), (0.96, 0.04), (0.96, 0.96), (0.04, 0.96))]
        use += '<polygon points="' + " ".join(f"{a:.1f},{b:.1f}" for a, b in c) + f'" fill="{USE}" fill-opacity="0.28" stroke="{USE}" stroke-width="0.8"/>'
    out = (f'<rect width="{wpx:.0f}" height="{hpx:.0f}" fill="#fff" stroke="#c9ced6"/>'
           f'<text x="10" y="19" font-size="13" font-weight="bold" fill="{INK}">{card.name}</text>'
           f'<text x="10" y="35" font-size="11" fill="#6b7280">{card.value}</text>'
           + "".join(f'<text x="10" y="{50 + 15 * i}" font-size="11.5" font-weight="bold" fill="{c}">{t}</text>' for i, (t, c) in enumerate(card.lines))
           + use + "".join(dashed(P, at, d) for at, d in card.boxes) + body)
    return wpx, hpx, out


# ================================================================== the list
FZ, BZ, FX = (0, 1), (0, -1), (1, 0)
def C(name, value): return Card(name, value)

def cards():
    sleep = [
        C("Bed · 1×1×2", "0.9 × 0.5 × 2.0 · mattress top 0.5").put(bed, (1, 1, 2)).use(1, 1).fig(lie(0.505), (0.5, 0.1), FZ),
        C("Bed, stacked · 1×2×2", "mattress tops 0.45, 1.6 · clear 1.01").put(bunk(2), (1, 2, 2)).use(1, 1).fig(sit(0.45, legs="straight", hands={"r": (0.2, 0.7, 0.45), "l": (-0.2, 0.7, 0.45)}), (0.5, 0.42), FZ),
        C("Bed, stacked · 1×3×2", "mattress tops 0.45, 1.6, 2.75 · clear 1.01").put(bunk(3), (1, 3, 2)).use(1, 1).fig(sit(1.6, legs="straight", hands={"r": (0.2, 1.85, 0.45), "l": (-0.2, 1.85, 0.45)}), (0.5, 0.42), FZ),
        C("Double bed · 2×1×2", "1.5 × 0.5 × 2.0").put(double_bed, (2, 1, 2)).use(2, 1).use(-1, 1).fig(lie(0.505), (0.62, 0.1), FZ).fig(lie(0.505), (1.38, 0.1), FZ),
    ]
    sit_t = lambda W, D: sit(0.45, hands={"r": (0.2, 0.8, 0.7), "l": (-0.2, 0.8, 0.6)})
    eat = [
        C("Table · 1×1×1", "top 0.75 · 0.71 clear").put(table(1, 1), (1, 1, 1)).put(seat, (1, 1, 1), at=(0, 1), rot=2).use(0, 1).fig(sit_t(1, 1), (0.5, 1.34), BZ),
        C("Table · 2×1×2", "top 0.75 · 0.71 clear").put(table(2, 2), (2, 1, 2)).put(seat, (1, 1, 1), at=(0, 2), rot=2).use(0, 2).fig(sit_t(2, 2), (0.5, 2.34), BZ),
        C("Table · 3×1×3", "top 0.75 · 0.71 clear").put(table(3, 3), (3, 1, 3)).put(seat, (1, 1, 1), at=(1, 3), rot=2).use(1, 3).fig(sit_t(3, 3), (1.5, 3.34), BZ),
        C("Counter · 1×1×1", "0.6 deep · top 0.9").put(counter(1, 1), (1, 1, 1), wall=True).use(0, 1).fig(stand(hands={"r": (0.18, 0.95, 0.42), "l": (-0.18, 0.95, 0.42)}), (0.5, 0.77), BZ),
        C("Counter · 2×1×3 · island", "two 0.6 runs back to back · top 0.9").put(counter(3, 0.6), (3, 1, 0.6), at=(0.4, 0), rot=1, box=False).put(counter(3, 0.6), (3, 1, 0.6), at=(1.0, 0), rot=3, box=False).box((0, 0), (2, 1, 3)).use(-1, 1).use(2, 1).fig(stand(hands={"r": (0.18, 0.95, 0.42), "l": (-0.18, 0.95, 0.42)}), (1.77, 1.5), (-1, 0)),
        C("Sink unit · 1×1×1", "bowl in a top at 0.9").put(counter(1, 1, sink=True), (1, 1, 1), wall=True).use(0, 1).fig(stand(hands={"r": (0.1, 0.84, 0.5), "l": (-0.1, 0.84, 0.5)}), (0.5, 0.77), BZ),
        C("Hob unit · 1×1×1", "hob 0.9 · oven under").put(counter(1, 1, hob=True), (1, 1, 1), wall=True).use(0, 1).fig(stand(hands={"r": (0.18, 0.96, 0.4), "l": None}), (0.5, 0.77), BZ),
    ]
    wash = [
        C("Toilet · 1×1×1", "0.4 × 0.75 × 0.7 · seat 0.4").put(toilet, (1, 1, 1)).use(0, 1).fig(sit(0.4), (0.5, 0.72), FZ),
        C("Basin · 1×1×1", "0.55 wide · rim 0.85").put(basin, (1, 1, 1), wall=True).use(0, 1).fig(stand(hands={"r": (0.08, 0.78, 0.45), "l": (-0.08, 0.78, 0.45)}), (0.5, 0.62), BZ),
        C("Shower · 2×3×2", "stall 2 × 2 · head 2.1").put(shower, (2, 3, 2)).fig(stand(base=0.065), (1.0, 0.85), FZ),
        C("Bath · 1×1×2", "0.75 × 0.55 × 1.7").put(bath, (1, 1, 2)).use(1, 1).fig(sit(0.08, lean=-45, legs="up", hands={"r": (0.15, 0.6, 0.36), "l": (-0.15, 0.6, 0.36)}), (0.5, 1.1), FZ),
    ]
    store = [
        C("Locker · 1×2×1", "0.9 × 1.9 × 0.55").put(locker(1), (1, 2, 1), wall=True).use(0, 1).fig(stand(hands={"l": (-0.28, 1.05, 0.16)}), (0.5, 0.77), BZ),
        C("Cabinet · 1×1×1", "nightstand · 0.5 × 0.55 × 0.5").put(cabinet, (1, 1, 1), wall=True).use(0, 1).fig(stand(lean=40, hands={"r": (0.12, 0.6, 0.42), "l": (-0.3, 0.75, 0.3)}), (0.5, 0.72), BZ),
        C("Chest · 1×1×1", "0.8 × 0.45 × 0.45").put(chest, (1, 1, 1)).use(0, 1).fig(kneel(hands={"r": (0.2, 0.5, 0.35), "l": (-0.2, 0.5, 0.35)}), (0.5, 1.2), BZ),
        C("Shelf · 1×2×1", "0.9 × 1.9 × 0.4 · top shelf 1.8").put(shelf, (1, 2, 1), wall=True).use(0, 1).fig(stand(hands={"r": ((0.2, 1.86, 0.16), (0.2, -1, -0.6))}), (0.5, 0.62), BZ),
    ]
    sitting = [
        C("Seat · 1×1×1", "seat 0.45").put(seat, (1, 1, 1)).use(0, 1).fig(sit(0.45), (0.5, 0.66), FZ),
        C("Bench · 1×1×1", "seat 0.45 · 0.5 deep").put(bench(1), (1, 1, 1)).use(0, 1).fig(sit(0.45), (0.5, 0.72), FZ),
    ]
    work = [
        C("Desk · 1×1×1", "top 0.75 · 0.7 deep").put(desk(1), (1, 1, 1), wall=True).put(seat, (1, 1, 1), at=(-0.19, 0.7), rot=2, box=False).use(0, 1).fig(sit(0.45, hands={"r": (0.2, 0.8, 0.6), "l": (-0.2, 0.8, 0.6)}), (0.31, 1.04), BZ),
        C("Desk · 2×1×1", "top 0.75 · 0.7 deep").put(desk(2), (2, 1, 1), wall=True).put(seat, (1, 1, 1), at=(0.29, 0.7), rot=2, box=False).use(0, 1).use(1, 1).fig(sit(0.45, hands={"r": (0.2, 0.8, 0.6), "l": (-0.2, 0.8, 0.6)}), (0.79, 1.04), BZ),
        C("Desk · corner", "two desks joined into an L").put(desk_corner, (1, 1, 1), wall=True).slab(-0.06, -0.06, 0, 1, 1).put(desk(1, ped="+x", leg=False), (1, 1, 1), at=(1, 0), wall=True)
            .put(desk(1, ped="-x", leg=False), (1, 1, 1), at=(0, 1), rot=3, wall=True)
            .put(seat, (1, 1, 1), at=(0.6, 0.7), rot=2, box=False).use(1, 1).fig(sit(0.45, hands={"r": (0.2, 0.8, 0.6), "l": (-0.2, 0.8, 0.6)}), (1.1, 1.04), BZ),
        C("Wall screen · 1×1", "centre 1.4 · 0.045 proud").slab(0, -0.06, 1, 0, 2.2).put(screen(1), (1, 2, 0.05), box=False).on_wall().fig(stand(), (0.5, 0.62), BZ),
        C("Wall screen · bank of 3", "centre 1.4 · 0.045 proud").slab(0, -0.06, 3, 0, 2.2).put(screen(3), (3, 2, 0.05), box=False).on_wall().fig(stand(), (1.5, 0.62), BZ),
        C("Console · 1×1×1", "sloped panel at 0.94").put(console, (1, 1, 1), wall=True).use(0, 1).fig(stand(hands={"r": (0.15, 0.99, 0.42), "l": (-0.15, 0.99, 0.42)}), (0.5, 0.72), BZ)]
    med = [
        C("Medical bed · 1×1×2", "ward · top 0.7").put(med_bed, (1, 1, 2)).use(1, 1).fig(lie(0.705), (0.5, 0.1), FZ),
        C("Medical stand · 1×2×1", "drip stand · 0.58 base · 1.89").put(med_stand, (1, 2, 1)).use(0, 1).fig(stand(hands={"r": (0.06, 1.2, 0.47)}), (0.5, 1.2), BZ),
    ]
    anyroom = [
        C("Curtain · 1×2×1", "rail 1.95 · hem 0.1").put(curtain, (1, 2, 1)).use(0, 1).fig(stand(hands={"l": (-0.4, 1.3, 0.19)}), (0.5, 1.22), BZ),
        C("Rug · floor face 1×1", "0.02").put(rug, (1, 0.02, 1)).fig(stand(base=0.025), (0.5, 0.5), FZ),
        C("Planter · 1×1×1", "pot 0.5 · plants to 0.98").put(planter, (1, 1, 1)).use(0, 1).fig(stand(), (0.5, 1.25), BZ),
        C("Bin · 1×1×1", "0.5").put(bin_, (1, 1, 1)).use(0, 1).fig(stand(), (0.5, 1.25), BZ),
    ]
    joins = [C("Joins", "bench ×4 · counters round a corner, joined corner unit · lockers ×3")
             .put(bench(4), (4, 1, 1)).fig(sit(0.45), (1.5, 0.72), FZ)
             .put(counter(1, 1), (1, 1, 1), at=(5, 0), wall=True).put(counter_corner, (1, 1, 1), at=(6, 0), wall=True).slab(7, -0.06, 7.06, 1, 1).put(counter(1, 1), (1, 1, 1), at=(6, 1), rot=1, wall=True)
             .put(locker(3), (3, 2, 1), at=(8, 0), wall=True)]
    return [[("Sleeping", sleep), ("Washing", wash)], [("Eating", eat)],
            [("Storing", store), ("Sitting", sitting), ("Working", work), ("Medical", med)], [("Any room", anyroom), ("Joins", joins)]]

def sheet(groups, part, maxw=1500):
    out, y, right = [], 112, 0
    for title, cs in groups:
        out.append(f'<rect x="22" y="{y}" width="{maxw - 44}" height="26" fill="#e7eaef"/><text x="34" y="{y + 18}" font-size="15" font-weight="bold" fill="{INK}">{title}</text>'); y += 38
        made = [render(c) for c in cs]; x, rowh = 22, 0
        for w, h, inner in made:
            if x > 22 and x + w > maxw - 22: y += rowh + 14; x, rowh = 22, 0
            out.append(f'<g transform="translate({x:.0f},{y:.0f})">{inner}</g>'); x += w + 12; rowh = max(rowh, h); right = max(right, x)
        y += rowh + 22
    head = (f'<text x="22" y="34" font-size="21" font-weight="bold" fill="{INK}">Living fittings · first style, greyed · 1 m cells · 1.8 m figure · sheet {part} of 4</text>'
            f'<text x="22" y="58" font-size="13" fill="{INK}">Cells w×h×d · sizes in metres · dashed: cell box · green square: use cell · front: the face on the left</text>'
            f'<text x="22" y="78" font-size="13" fill="{INK}">Checked: every part inside its cell box, nothing floats, nothing passes through, no coplanar faces. Empyrion is reference only.</text>')
    return (f'<svg xmlns="http://www.w3.org/2000/svg" width="{maxw}" height="{y:.0f}"><rect width="{maxw}" height="{y:.0f}" fill="#f6f7f9"/>'
            + head + "".join(out) + "</svg>").replace("<text ", '<text font-family="Helvetica, Arial, sans-serif" ')

if __name__ == "__main__":
    import pymupdf
    stem = sys.argv[1] if len(sys.argv) > 1 else "living-fittings-sheet"
    for i, g in enumerate(cards(), 1):
        svg = sheet(g, i)
        pymupdf.open(stream=svg.encode("utf-8"), filetype="svg")[0].get_pixmap(matrix=pymupdf.Matrix(1.5, 1.5), alpha=False).save(f"{stem}-{i}.png")
        print("wrote", f"{stem}-{i}.png")
