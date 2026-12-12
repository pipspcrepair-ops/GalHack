"""Device looks, the full set touched up from Fable's (T7.34 slice 2c): every device kind, grouped by system, A first in each row, each card
labelled with what seals. Reuses iso3d.py and device_set_fable.py's true-hollow scene; edits no other file.

The owner's seal rule (12 Dec): a closed-back hollow seals. A face leaks only where empty space inside the block runs
through to another face; a face seals only where solid parts cover all of it.
Every scene is checked on build: no vertex of any piece may lie outside the device's block box.
The front is the face to the viewer's left (+z). Bodies are one plain steel: the body keeps paint, so a kind reads by
its pattern and accent. Tiered sealed devices carry tier bars top-left of the front (13 by 40 cm each).

    python device_set_fable_full.py out.png        (needs PyMuPDF; add a second path to keep the SVG)"""
import math, sys
from iso3d import Scene, Piece, bounds, figure_svg, box_outline, cross, sub, norm, INK
from device_set_fable import (FScene, R, disc, octagon, tier, ST, DK, DP, HW, HB, AMB, GRN, YEL, BLU, CYN, ORN, VIO, WHT,
                              fold_n, warp_c2, ls_c2, comms_a2, gear)
RED, LT, GLASS, PANE, HOUSE = "#d8343a", "#b9c0cb", "#7fd0ff", "#9fd8ff@0.22", "#8b8f99"

class GScene(FScene):
    def prism(self, yz, x0, x1, col):
        """A convex (y, z) outline pushed along x: a wedge."""
        pc = Piece(); n = len(yz); A = [(x0, y, z) for y, z in yz]; B = [(x1, y, z) for y, z in yz]
        cen = tuple(sum(p[i] for p in A + B) / (2 * n) for i in range(3))
        for pts in [[A[i], A[(i + 1) % n], B[(i + 1) % n], B[i]] for i in range(n)] + [A, B]:               # normals point away from the middle
            nrm = cross(sub(pts[1], pts[0]), sub(pts[2], pts[0])); mid = tuple(sum(p[i] for p in pts) / len(pts) for i in range(3))
            if sum(nrm[i] * (mid[i] - cen[i]) for i in range(3)) < 0: pts = pts[::-1]
            pc.faces.append((pts, col, False))
        pc.layer = self.layer; self.pieces.append(pc); return pc
    def spike(self, base, d, r, length, col="#d5dae2"):
        """A four-sided spike: a square base of half-width r centred on base, its point length along direction d."""
        d = norm(d)
        if d[0] + d[1] + d[2] < -0.35: return None                     # faces away from the eye: hidden behind its own body
        a = norm(cross(d, (0, 1, 0) if abs(d[1]) < 0.9 else (1, 0, 0))); b = cross(d, a)
        q = [tuple(base[i] + r * (sa * a[i] + sb * b[i]) for i in range(3)) for sa, sb in ((1, 1), (-1, 1), (-1, -1), (1, -1))]
        tip = tuple(base[i] + length * d[i] for i in range(3)); pc = Piece()
        cen = tuple((sum(p[i] for p in q) + tip[i]) / 5 for i in range(3))
        for pts in [[q[i], q[(i + 1) % 4], tip] for i in range(4)] + [q[::-1]]:
            nrm = cross(sub(pts[1], pts[0]), sub(pts[2], pts[0])); mid = tuple(sum(p[i] for p in pts) / len(pts) for i in range(3))
            if sum(nrm[i] * (mid[i] - cen[i]) for i in range(3)) < 0: pts = pts[::-1]
            pc.faces.append((pts, col, False))
        pc.layer = self.layer; self.pieces.append(pc); return pc
    def drum(self, axis, c, t0, t1, r, big, teeth, w, col, tcol, n=14):
        """A shaft from t0 to t1 with wider tooth rings (or discs) of width w starting at each of teeth; one solid run."""
        edges = [t0] + [e for t in teeth for e in (t, min(t + w, t1))] + [t1]
        for i in range(len(edges) - 1):
            if edges[i + 1] - edges[i] > 1e-6: self.frustum(axis, c, big if i % 2 else r, big if i % 2 else r, edges[i], edges[i + 1], tcol if i % 2 else col, n=n)

def rc(s, face, u0, v0, u1, v1, col, glow=False): s.decal(face, "rect", (u0, v0, u1, v1), col, glow)
def body(s, W, H, D, hollows=None): return s.hbox(0, 0, 0, W, H, D, ST, hollows or [])

# ================================================================== POWER (amber)
def gen_a(s, W, H, D):                                                  # the rotor is the generator's alone: Life Support B gave up its fan
    h = body(s, W, H, D, [("+z", disc(1, 1, 0.62), 0.35, HW, HB)])[0]
    for i in range(8):
        a = math.radians(45 * i); s.back_inlay(h, [(1, 1), (1 + 0.56 * math.cos(a), 1 + 0.56 * math.sin(a)), (1 + 0.56 * math.cos(a + 0.45), 1 + 0.56 * math.sin(a + 0.45))], AMB)
    rc(s, "+z", 0, 0, W, 0.12, AMB); tier(s, 2, H)
    for i in range(5):
        z = 0.35 + i * 0.55; rc(s, "+x", z, 0.06, z + 0.14, H - 0.06, DK); rc(s, "+y", 0.06, z, W - 0.06, z + 0.14, DK)
    s.layer = -1; s.frustum("z", (1, 1), 0.15, 0.15, D - 0.35, D - 0.04, DK, n=12, glow_cap=AMB); s.layer = 0   # hub, on the recess's back
def gen_b(s, W, H, D):
    body(s, W, H, D); tier(s, 2, H); rc(s, "+z", 0.2, 0.2, 1.8, 1.3, DK); rc(s, "+z", 0.35, 0.35, 1.65, 0.6, AMB, True)
    for i in range(7): rc(s, "+x", 0.25, 0.25 + i * 0.22, D - 0.25, 0.35 + i * 0.22, DK)
    for x in (0.45, 1.15): rc(s, "+y", x, 2.2, x + 0.4, 2.6, DK); rc(s, "+y", x + 0.1, 2.3, x + 0.3, 2.5, AMB)
def gen_c(s, W, H, D):
    body(s, W, H, D, [("+z", R(0.25, 0.45, 1.75, 1.25), 0.5, HW, HB)]); tier(s, 2, H); rc(s, "+z", 0, 0, W, 0.12, AMB)
    rc(s, "+x", 0.3, 0.2, D - 0.3, 0.35, DK); rc(s, "+x", 0.3, 1.65, D - 0.3, 1.8, DK); rc(s, "+x", 0.3, 0.92, D - 0.3, 1.08, AMB)
    s.layer = -1
    for cy in (0.68, 1.02): s.frustum("x", (cy, D - 0.26), 0.13, 0.13, 0.25, 1.75, "#ffc04a", n=12)       # rods, wall to wall
    s.layer = 0

def cap_a(s, W, H, D):
    body(s, W, H, D); tier(s, 2, H)
    for i in range(5):
        u = 0.18 + i * 0.55; rc(s, "+z", u, 0.2, u + 0.42, 2.3, DK); rc(s, "+z", u + 0.12, 0.3, u + 0.3, 1.6, AMB, True)
def cap_b(s, W, H, D):
    body(s, W, H, D); tier(s, 2, H)
    for i in range(3):
        for j in range(3):
            u, v = 0.2 + i * 0.9, 0.2 + j * 0.75; rc(s, "+z", u, v, u + 0.8, v + 0.62, DK); rc(s, "+z", u + 0.1, v + 0.08, u + 0.7, v + 0.36, AMB, True)
def cap_c(s, W, H, D):
    body(s, W, H, D); tier(s, 2, H)
    for i in range(9): rc(s, "+z", 0.15, 0.2 + i * 0.24, 2.3, 0.27 + i * 0.24, DK); rc(s, "+x", 0.15, 0.2 + i * 0.24, D - 0.15, 0.27 + i * 0.24, DK)
    rc(s, "+z", 2.5, 0.2, 2.85, 2.35, DP); rc(s, "+z", 2.56, 0.26, 2.79, 1.7, AMB, True)

def solar_a(s, W, H, D):
    s.box(0, 0, 0, W, 0.12, D, "#1d2e4d"); rc(s, "+z", 0, 0, W, 0.12, AMB)
    for i in range(1, 6): rc(s, "+y", i * W / 6 - 0.012, 0.04, i * W / 6 + 0.012, D - 0.04, "#4e6fa3")
    for j in range(1, 9): rc(s, "+y", 0.04, j * D / 9 - 0.012, W - 0.04, j * D / 9 + 0.012, "#4e6fa3")
def solar_b(s, W, H, D):
    s.box(0, 0, 0, W, 0.04, D, "#3d4450"); rc(s, "+z", 0, 0, W, 0.04, AMB)
    for i in range(2):
        for j in range(3): s.layer = 1; s.box(0.05 + i * 0.97, 0.04, 0.05 + j * 0.97, 0.95 + i * 0.97, 0.12, 0.95 + j * 0.97, "#203a66"); s.layer = 0
def solar_c(s, W, H, D):
    s.box(0, 0, 0, W, 0.04, D, "#3d4450"); rc(s, "+z", 0, 0, W, 0.04, AMB)
    for x in (0.06, 0.71, 1.36):
        s.layer = 1; s.box(x, 0.04, 0.06, x + 0.58, 0.12, D - 0.06, "#1d2e4d"); s.layer = 0
        for j in range(1, 6): rc(s, "+y", 0.03, j * 0.48 - 0.012, 0.55, j * 0.48 + 0.012, "#4e6fa3")

# ================================================================== DRIVE (orange)
def gyro_a(s, W, H, D):                                                 # the ring on a face is the gyro's alone
    body(s, W, H, D); tier(s, 2, H)
    for f in ("+z", "+x", "+y"): s.decal(f, "disc", (1, 1, 0.62), DK); s.decal(f, "disc", (1, 1, 0.46), ST); s.decal(f, "disc", (1, 1, 0.18), ORN, f == "+z")
def gyro_b(s, W, H, D):
    body(s, W, H, D, [("+z", octagon(0.3, 0.2, 1.7, 1.4, 0.2), 0.92, HW, HB)]); tier(s, 2, H); rc(s, "+z", 0.8, 1.6, 1.85, 1.74, ORN)
    s.layer = -1; s.frustum("y", (1, 1.55), 0.07, 0.07, 0.2, 0.42, LT, n=10)                                # axle, floor to wheel
    s.layer = -0.8; s.frustum("y", (1, 1.55), 0.44, 0.44, 0.42, 0.68, DK, n=20)                             # flywheel
    s.layer = -0.7; s.frustum("y", (1, 1.55), 0.3, 0.3, 0.68, 0.72, ORN, n=20)                              # its hub plate
    s.layer = -0.6; s.frustum("y", (1, 1.55), 0.07, 0.07, 0.72, 1.4, LT, n=10); s.layer = 0                 # axle, wheel to roof
def gyro_c(s, W, H, D):
    body(s, W, H, D); tier(s, 2, H); rc(s, "+z", 0, 0.85, 2, 1.15, ORN, True); rc(s, "+x", 0, 0.85, 2, 1.15, ORN)
    for f in ("+z", "+x"): rc(s, f, 0.1, 0.2, 1.9, 0.6, DK); rc(s, f, 0.7, 1.4, 1.9, 1.8, DK)
    rc(s, "+y", 0.3, 0.3, 1.7, 1.7, DK); rc(s, "+y", 0.75, 0.75, 1.25, 1.25, ORN)

def _plate(s, W, D, y0=0.45):                                           # the plate fills the top (mount) face
    s.layer = 2; s.box(0, y0, 0, W, 1, D, "#8b93a3"); tier(s, 2, 1 - y0); rc(s, "+z", 0.8, 0.12, W - 0.15, 0.24, ORN); s.layer = 0
def hov_a(s, W, H, D):
    _plate(s, W, D)
    for cx in (0.5, 1.5):
        for cz in (0.5, 1.5): s.frustum("y", (cx, cz), 0.19, 0.19, 0.0, 0.05, ORN); s.frustum("y", (cx, cz), 0.18, 0.36, 0.05, 0.45, DK)
def hov_b(s, W, H, D): _plate(s, W, D); s.frustum("y", (1, 1), 0.6, 0.6, 0.0, 0.1, ORN); s.frustum("y", (1, 1), 0.82, 0.9, 0.1, 0.45, DK)
def hov_c(s, W, H, D):
    _plate(s, W, D)
    for x in (0.2, 1.3): s.box(x + 0.08, 0, 0.25, x + 0.42, 0.1, 1.75, ORN, glow=True); s.box(x, 0.1, 0.15, x + 0.5, 0.45, 1.85, DK)

# ================================================================== CONTROL (red)
def _door(s, W, H, leaf, frame=DP, jamb=0.12, depth=0.3):               # the leaf is the back of a recess in the frame; lamp over it, as built
    h = s.hbox(0, 0, 0, W, H, 1, frame, [("+z", R(jamb, 0, W - jamb, H - jamb - 0.1), depth, HW, leaf)])[0]
    rc(s, "+z", W / 2 - 0.15, H - 0.17, W / 2 + 0.15, H - 0.07, RED, True); return h
def door_a(s, W, H, D):
    h = _door(s, W, H, "#8b93a3"); s.back_inlay(h, R(W / 2 - 0.02, 0, W / 2 + 0.02, H - 0.22), DP); s.back_inlay(h, R(0.12, 0.9, W - 0.12, 0.98), RED)
def door_b(s, W, H, D):
    h = _door(s, W, H, "#7d8697"); s.back_inlay(h, R(0.5, 1.05, 1.5, 1.55), "#9fd8ff", True); s.back_inlay(h, R(0.12, 0.6, W - 0.12, 0.65), DP)
    s.back_inlay(h, R(0.2, 0.1, 0.34, 0.5), RED)
def door_c(s, W, H, D):
    h = _door(s, W, H, "#8a8f97", "#5d646f", 0.2, 0.15)
    for v in (0.4, 0.9, 1.4): s.back_inlay(h, R(0.2, v, W - 0.2, v + 0.12), DK)
    s.back_inlay(h, R(0.86, 0.2, 1.14, 1.62), DP); s.back_inlay(h, R(0.93, 0.8, 1.07, 1.1), RED)

# ================================================================== LIFE (green)
def ls_a(s, W, H, D):
    body(s, W, H, D); tier(s, 2, H); rc(s, "+z", 0, 0, W, 0.2, DP); rc(s, "+z", 0.7, 2.6, 1.85, 2.72, GRN, True); rc(s, "+y", 0.6, 0.6, 1.4, 1.4, GRN)
    for i in range(4):
        u = 0.15 + i * 0.45; rc(s, "+z", u, 0.35, u + 0.32, 2.3, "#6f7d75"); rc(s, "+z", u + 0.08, 2.1, u + 0.24, 2.2, GRN, True)
def ls_b(s, W, H, D):                                                   # tanks, no fan: the rotor stays the generator's
    body(s, W, H, D, [("+z", R(0.2, 0.3, 1.8, 2.3), 0.8, HW, HB)]); tier(s, 2, H); rc(s, "+z", 0.7, 2.6, 1.85, 2.72, GRN, True)
    for cx in (0.6, 1.36):
        s.layer = -1; s.frustum("y", (cx, 1.64), 0.32, 0.32, 0.3, 2.3, "#b9c7c0", n=16)                     # tank, floor to roof
        s.layer = -0.5; s.frustum("y", (cx, 1.64), 0.34, 0.34, 1.5, 1.68, GRN, n=16, caps=False)
    s.layer = 0

# ================================================================== LOGISTICS (yellow)
def cargo_a(s, W, H, D):
    body(s, W, H, D); tier(s, 2, H); rc(s, "+z", 0.3, 0.15, 1.7, 1.38, "#7f8896"); rc(s, "+z", 0.97, 0.15, 1.03, 1.38, DP); rc(s, "+z", 0.7, 1.6, 1.85, 1.72, YEL)
    for i in range(1, 12): rc(s, "+x", i * D / 12 - 0.03, 0.15, i * D / 12 + 0.03, 0.75, DK); rc(s, "+x", i * D / 12 - 0.03, 1.1, i * D / 12 + 0.03, 1.85, DK)
    rc(s, "+x", 0.3, 0.85, D - 0.3, 1.0, YEL)
def cargo_b(s, W, H, D):
    body(s, W, H, D); tier(s, 2, H)
    for f, w_ in (("+x", D), ("+z", W)):
        s.decal(f, "poly", [(0.1, 0.1), (0.25, 0.1), (w_ - 0.1, H - 0.25), (w_ - 0.1, H - 0.1), (w_ - 0.25, H - 0.1), (0.1, 0.25)], DK)
        rc(s, f, 0, 0, w_, 0.1, DP); rc(s, f, 0, H - 0.1, w_, H, DP)
    rc(s, "+z", 1.15, 0.2, 1.8, 0.5, YEL)
def cargo_c(s, W, H, D):
    body(s, W, H, D); tier(s, 2, H); rc(s, "+z", 0.4, 0.3, 1.6, 1.3, DK); rc(s, "+z", 0.55, 0.75, 1.45, 0.85, YEL)
    for z in (0.5, 1.5, 2.5): rc(s, "+x", z - 0.08, 0, z + 0.08, H, YEL); rc(s, "+y", 0, z - 0.08, W, z + 0.08, YEL)

def _glaze(s, u0, v0, u1, v1):                                          # glass set flush in a hollow's mouth
    rc(s, "+z", u0, v0, u1, v1, PANE, True); s.decal("+z", "poly", [(u0 + 0.2, v0 + 0.12), (u0 + 0.34, v0 + 0.12), (u0 + 0.74, v1 - 0.12), (u0 + 0.6, v1 - 0.12)], "#ffffff@0.25", True)
def fab_a(s, W, H, D):                                                  # assembly chamber: two arms on the side walls work a part, behind glass
    body(s, W, H, D, [("+z", R(0.3, 0.7, 2.7, 2.3), 1.2, HW, HB)]); tier(s, 2, H); rc(s, "+z", 0, 0, W, 0.2, DP)
    rc(s, "+z", 0.75, 2.58, 2.7, 2.72, YEL); rc(s, "+z", 0.3, 0.36, 1.7, 0.5, YEL, True)
    rc(s, "+z", 1.95, 0.27, 2.7, 0.59, DP); rc(s, "+z", 2.0, 0.31, 2.65, 0.55, GLASS, True); _glaze(s, 0.3, 0.7, 2.7, 2.3)
    s.layer = -1
    s.box(1.2, 0.7, 2.4, 1.8, 1.0, 2.95, DK); s.box(1.36, 1.0, 2.55, 1.64, 1.28, 2.83, YEL, glow=True)      # plinth on the chamber floor; the part on it
    for a, b, c, d in ((0.3, 0.55, 1.2, 1.36), (2.7, 2.45, 1.8, 1.64)):                                     # left arm, right arm
        s.box(min(a, b), 1.55, 2.7, max(a, b), 1.85, 2.92, LT)                                              # shoulder, on the side wall
        s.box(min(b, c), 1.64, 2.74, max(b, c), 1.76, 2.88, LT)                                             # upper arm, from the shoulder
        s.box(min(c, c + (0.12 if c > 1.5 else -0.12)), 1.1, 2.74, max(c, c + (0.12 if c > 1.5 else -0.12)), 1.64, 2.88, LT)   # forearm, down from it
        s.box(min(c, d), 1.1, 2.76, max(c, d), 1.2, 2.86, YEL)                                              # finger, to the part's side
    s.layer = 0
def fab_b(s, W, H, D):                                                  # module stack: three process modules, each a shallow recess with a status band
    hs = body(s, W, H, D, [("+z", R(0.3, 0.3 + i * 0.72, 2.7, 0.88 + i * 0.72), 0.15, HW, "#6f7886") for i in range(3)]); tier(s, 2, H)
    rc(s, "+z", 0.75, 2.58, 1.75, 2.72, YEL); rc(s, "+z", 1.95, 2.42, 2.8, 2.88, DP); rc(s, "+z", 2.0, 2.47, 2.75, 2.83, GLASS, True)
    for i, h in enumerate(hs):
        v = 0.3 + i * 0.72; s.back_inlay(h, R(0.45, v + 0.34, 0.45 + (1.5, 1.0, 0.55)[i], v + 0.46), YEL, True); s.back_inlay(h, R(0.45, v + 0.1, 1.95, v + 0.2), DK)
        for k in range(3): s.back_inlay(h, R(2.1 + k * 0.17, v + 0.1, 2.2 + k * 0.17, v + 0.46), DK)
def fab_c(s, W, H, D):                                                  # line window: a part grows over three stations on a bed, behind glass
    body(s, W, H, D, [("+z", R(0.3, 1.0, 2.7, 1.9), 0.9, HW, HB)]); tier(s, 2, H); rc(s, "+z", 0, 0, W, 0.2, DP); rc(s, "+z", 0.75, 2.58, 2.7, 2.72, YEL)
    for k, u1 in enumerate((2.7, 1.9)): rc(s, "+z", 0.9, 2.08 + k * 0.18, u1, 2.18 + k * 0.18, YEL, True)
    rc(s, "+z", 0.3, 0.32, 1.4, 0.86, DK); rc(s, "+z", 1.6, 0.32, 2.7, 0.86, DK); rc(s, "+z", 1.7, 0.4, 2.6, 0.78, GLASS, True); _glaze(s, 0.3, 1.0, 2.7, 1.9)
    s.layer = -1; s.box(0.3, 1.0, 2.35, 2.7, 1.12, 2.95, LT)                                                # bed, wall to wall on the floor
    s.layer = -0.9
    for x, w, h in ((0.7, 0.2, 0.1), (1.45, 0.3, 0.2), (2.1, 0.34, 0.3)):
        s.box(x, 1.12, 2.52, x + w, 1.12 + h, 2.52 + w, YEL, glow=True)                                     # the part at this station, on the bed
        s.box(x + w / 2 - 0.05, 1.18 + h, 2.6, x + w / 2 + 0.05, 1.9, 2.7, LT)                              # tool, down from the chamber roof
    s.layer = 0

def dec_a(s, W, H, D):                                                  # drum mouth: two meshing drums, spiked (owner, 12 Dec)
    s.hbox(0, 0, 0, W, H, D, ST, [("+z", R(0.25, 0.45, 1.75, 1.65), 0.8, HW, HB)])
    rc(s, "+z", 0, 0, W, 0.15, DP); rc(s, "+z", 0.25, 1.74, 1.75, 1.86, YEL)
    cz = 1.68
    for k, (cy, ph) in enumerate(((0.82, 0.0), (1.28, math.pi / 6))):                       # lower, upper: the spike rings interleave
        s.layer = -1 + 0.2 * k; s.frustum("x", (cy, cz), 0.13, 0.13, 0.25, 1.75, DK, n=16)
        for j in range(5):
            x = 0.4 + j * 0.3 + (0.15 if k else 0)
            if x > 1.66: continue
            s.frustum("x", (cy, cz), 0.17, 0.17, x - 0.06, x + 0.06, "#aab1bc", n=16)
            for i in range(6):
                a = ph + i * math.pi / 3; dy, dz = math.sin(a), math.cos(a)
                s.spike((x, cy + 0.16 * dy, cz + 0.16 * dz), (0, dy, dz), 0.05, 0.14, "#f2f4f7")
    s.layer = 0
def dec_b(s, W, H, D):                                                  # a jaw: toothed bars on the mouth's floor and roof; items go in, nothing comes out here
    body(s, W, H, D, [("+z", R(0.25, 0.45, 1.75, 1.65), 0.8, HW, HB)]); rc(s, "+z", 0, 0, W, 0.15, DP); rc(s, "+z", 0.25, 1.74, 1.75, 1.86, YEL)
    s.layer = -1; s.box(0.25, 0.45, 1.6, 1.75, 0.7, 1.98, DK)
    s.layer = -0.9
    for i in range(5): s.frustum("y", (0.45 + i * 0.275, 1.8), 0.13, 0.01, 0.7, 1.0, "#d5dae2", n=4)
    s.layer = -0.7
    for i in range(4): s.frustum("y", (0.5875 + i * 0.275, 1.8), 0.01, 0.13, 1.05, 1.35, "#d5dae2", n=4)
    s.layer = -0.5; s.box(0.25, 1.35, 1.6, 1.75, 1.65, 1.98, DK); s.layer = 0

# ================================================================== TRAVEL (blue)
def warp_a(s, W, H, D):                                                 # drawn 5 wide: its long side is the front
    body(s, W, H, D, [("+z", R(0.4, 0.45, W - 0.4, 1.4), 0.6, HW, HB)]); tier(s, 1, H); rc(s, "+z", 0.6, 1.6, W - 0.4, 1.72, BLU)
    s.layer = -1
    for i in range(7): s.box(0.7 + i * 0.57, 0.45, D - 0.45, 0.9 + i * 0.57, 1.4, D - 0.15, BLU, glow=True)   # coils, floor to roof
    s.layer = 0
def warp_b(s, W, H, D):
    body(s, W, H, D); tier(s, 1, H); rc(s, "+z", 0.3, 0.55, 2.7, 1.35, DK); rc(s, "+z", 0.5, 0.82, 2.5, 1.08, BLU, True)
    for z in (0.5, 1.5, 2.5, 3.5, 4.5): rc(s, "+x", D - z - 0.12, 0, D - z + 0.12, H, "#5d6a86"); rc(s, "+y", 0, D - z - 0.12, W, D - z + 0.12, "#5d6a86")

def fold_b(s, W, H, D):                                                 # the open cage, kept as the showy style: crystal seated in a socket
    s.box(0, 0, 0, W, 0.3, D, ST); rc(s, "+z", 0.6, 0.09, W - 0.3, 0.21, BLU, True)
    s.layer = 1
    for (x, z) in ((0, 0), (W - 0.25, 0), (0, D - 0.25), (W - 0.25, D - 0.25)): s.box(x, 0.3, z, x + 0.25, H, z + 0.25, DP)
    for (x0, z0, x1, z1) in ((0.25, 0, W - 0.25, 0.25), (0.25, D - 0.25, W - 0.25, D), (0, 0.25, 0.25, D - 0.25), (W - 0.25, 0.25, W, D - 0.25)):
        s.box(x0, H - 0.25, z0, x1, H, z1, "#6b7380")                                                       # top frame, post to post
    s.box(1.15, 0.3, 1.15, 1.85, 0.7, 1.85, DK)                                                             # socket, on the base
    s.frustum("y", (1.5, 1.5), 0.3, 0.85, 0.7, 1.5, "#8fb0ff", n=6); s.frustum("y", (1.5, 1.5), 0.85, 0.1, 1.5, 2.6, "#c4d4ff", n=6)
    s.layer = 0
def fold_c(s, W, H, D):
    body(s, W, H, D); tier(s, 1, H)
    for i in range(3):
        v = 0.3 + i * 0.82; dia = [(1.6, v), (2.5, v + 0.35), (1.6, v + 0.7), (0.7, v + 0.35)]
        s.decal("+z", "poly", dia, BLU, True); s.decal("+x", "poly", [(u - 0.1, w) for u, w in dia], DK)

# ================================================================== DEFENCE (cyan)
def _plinth(s, W, D, h): s.box(0, 0, 0, W, h, D, ST); tier(s, 2, h); rc(s, "+z", 0.8, h * 0.25, W - 0.2, h * 0.25 + 0.14, CYN, True)
def sh_a(s, W, H, D):
    _plinth(s, W, D, 1.0); s.frustum("y", (1.5, 1.5), 1.2, 0.9, 1.0, 1.45, CYN); s.frustum("y", (1.5, 1.5), 0.9, 0.35, 1.45, 1.9, "#8fe6ef")
def sh_b(s, W, H, D):
    _plinth(s, W, D, 0.6); s.frustum("y", (1.5, 1.5), 0.45, 0.2, 0.6, 1.8, "#b7c8cc"); s.frustum("y", (1.5, 1.5), 0.18, 0.0, 1.8, 2.0, CYN)
    s.layer = 1
    for t in (0.9, 1.25, 1.6): s.frustum("y", (1.5, 1.5), 0.47 - (t - 0.6) * 0.21, 0.46 - (t - 0.6) * 0.21, t, t + 0.06, CYN, caps=False)
    s.layer = 0
def sh_c(s, W, H, D):
    _plinth(s, W, D, 1.0)
    s.layer = 1
    for cx, cz in ((0.8, 0.8), (2.2, 0.8), (1.5, 2.2)): s.frustum("y", (cx, cz), 0.36, 0.2, 1.0, 1.7, LT, n=12); s.frustum("y", (cx, cz), 0.2, 0.12, 1.7, 1.95, CYN, n=12)
    s.layer = 0
def emit(s, W, H, D):
    s.box(0.33, 0, 0.33, 0.67, 0.34, 0.67, DP); s.decal("+z", "disc", (0.17, 0.17, 0.09), CYN, True); s.decal("+y", "disc", (0.17, 0.17, 0.09), CYN, True)

# ================================================================== SENSORS (white)
def scan_a(s, W, H, D):
    s.box(0.3, 0, 0.3, 0.7, 0.18, 0.7, DP); s.frustum("y", (0.5, 0.5), 0.08, 0.08, 0.18, 0.5, DK, n=10)
    s.frustum("y", (0.5, 0.5), 0.12, 0.46, 0.5, 0.75, "#c3cad5"); s.frustum("y", (0.5, 0.5), 0.04, 0.04, 0.75, 0.95, WHT, n=8)
def scan_b(s, W, H, D):
    s.box(0.3, 0, 0.3, 0.7, 0.2, 0.7, DP); s.frustum("y", (0.5, 0.5), 0.08, 0.08, 0.2, 0.6, DK, n=10)
    s.box(0.05, 0.6, 0.38, 0.95, 0.86, 0.62, "#c3cad5"); rc(s, "+z", 0.06, 0.06, 0.84, 0.2, WHT)
def scan_c(s, W, H, D):                                                 # a real ball now: six slices of a 30 cm sphere
    s.box(0.25, 0, 0.25, 0.75, 0.2, 0.75, DP); s.frustum("y", (0.5, 0.5), 0.1, 0.1, 0.2, 0.36, DK, n=10)
    ys = [0.32 + 0.1 * k for k in range(7)]; rr = lambda y: math.sqrt(max(0.0, 0.09 - (y - 0.62) ** 2))
    for k in range(6): s.frustum("y", (0.5, 0.5), rr(ys[k]), rr(ys[k + 1]), ys[k], ys[k + 1], WHT if k == 3 else "#c9d0da", n=16)

def _mast(s): s.box(0.25, 0, 0.25, 0.75, 0.25, 0.75, DP); s.frustum("y", (0.5, 0.5), 0.11, 0.07, 0.25, 2.85, DK, n=12)
def _tip(s): s.layer = 2; s.frustum("y", (0.5, 0.5), 0.1, 0.1, 2.85, 3.0, WHT, n=8, glow_cap=WHT); s.layer = 0
def comms_b(s, W, H, D):                                                # the dish faces the front now
    _mast(s); s.layer = 1; s.frustum("z", (0.5, 2.0), 0.1, 0.42, 0.5, 0.8, "#c3cad5", n=20); s.frustum("z", (0.5, 2.0), 0.04, 0.04, 0.8, 0.96, WHT, n=8); _tip(s)
def comms_c(s, W, H, D):
    _mast(s); s.layer = 1; s.box(0.08, 1.6, 0.52, 0.92, 2.7, 0.64, "#c3cad5")
    for i in range(1, 4): rc(s, "+z", i * 0.21 - 0.015, 0.05, i * 0.21 + 0.015, 1.05, DK)
    for j in range(1, 5): rc(s, "+z", 0.05, j * 0.22 - 0.015, 0.79, j * 0.22 + 0.015, DK)
    _tip(s)

# ================================================================== UTILITY (violet)
def _housing(s, W, H, depth, bars):                                     # whole blocks; tier bars and trim on the flank, the front being the bit
    s.box(0, 0, 0, W, H, depth, HOUSE); tier(s, bars, H, "+x"); rc(s, "+x", 0.15, 0.2, depth - 0.15, 0.34, VIO)
def _spikes(s, c, rad, t0, t1, rows, per, size):                       # spikes round a bit, row by row, raked forward (owner, 12 Dec)
    for j in range(rows):
        t = t0 + (t1 - t0) * (j + 0.5) / rows; r = rad(t)
        for i in range(per):
            a = 2 * math.pi * (i + 0.5 * (j % 2)) / per; dx, dy = math.cos(a), math.sin(a)
            s.spike((c[0] + r * dx, c[1] + r * dy, t), (dx, dy, 0.8), size * 0.4, size, "#e3e7ee")
def drill_a(s, W, H, D):
    _housing(s, W, H, 1, 1); s.frustum("z", (1.5, 1.5), 1.35, 0.06, 1.0, 4.0, "#c8b89a"); s.layer = 1
    for t in (1.6, 2.3, 3.0): s.frustum("z", (1.5, 1.5), 1.38 * (4 - t) / 3, 1.38 * (4 - t - 0.08) / 3, t, t + 0.08, "#8a7b62", caps=False)
    s.layer = 2; _spikes(s, (1.5, 1.5), lambda t: 1.35 * (4 - t) / 3, 1.2, 3.7, 6, 10, 0.16); s.layer = 0
def drill_b(s, W, H, D):
    _housing(s, W, H, 1, 1)
    for (cx, cy) in ((0.85, 0.85), (2.15, 0.85), (1.5, 2.15)):
        s.frustum("z", (cx, cy), 0.62, 0.04, 1.0, 4.0, "#c8b89a"); s.layer = 1
        _spikes(s, (cx, cy), lambda t: 0.62 - 0.58 * (t - 1) / 3, 1.2, 3.6, 5, 6, 0.1); s.layer = 0
def drill_c(s, W, H, D):
    _housing(s, W, H, 1, 1)
    for r0, r1, t0, t1, col in ((1.3, 1.3, 1.0, 1.8, "#c8b89a"), (1.3, 0.9, 1.8, 2.0, "#8a7b62"), (0.9, 0.9, 2.0, 2.8, "#c8b89a"),
                                (0.9, 0.5, 2.8, 3.0, "#8a7b62"), (0.5, 0.5, 3.0, 3.6, "#c8b89a"), (0.5, 0.05, 3.6, 4.0, "#8a7b62")):
        s.frustum("z", (1.5, 1.5), r0, r1, t0, t1, col)
    s.layer = 1
    for r, t0, t1 in ((1.3, 1.0, 1.8), (0.9, 2.0, 2.8), (0.5, 3.0, 3.6)): _spikes(s, (1.5, 1.5), lambda t, r=r: r, t0, t1, 2, 12, 0.14)
    s.layer = 0
def laser(s, W, H, D):
    """T2 and T3 mining lasers (mine and salvage; alt mode repairs): a housing two whole blocks deep, then a round ribbed
    barrel to a focusing head. m is half the width: every radius scales with it, the widest (the collar) 0.85 m of it."""
    m, c = W / 2, (W / 2, H / 2)
    _housing(s, W, H, 2, int(round(m * 2)))
    rc(s, "+x", 0.75, 0.32 * H, 1.75, 0.62 * H, DK)                                                         # vent panel
    rc(s, "+x", 1.3, 0.7 * H, 1.45, 0.7 * H + 0.14, VIO, True); rc(s, "+x", 1.55, 0.7 * H, 1.7, 0.7 * H + 0.14, GRN)   # mode lights: mine/salvage lit, repair dark
    s.decal("+z", "disc", (W / 2, H / 2, 0.9 * m), DK)                                                       # the barrel's seat, inlaid in the front
    s.layer = 1; s.frustum("z", c, 0.85 * m, 0.85 * m, 2.0, 2.0 + 0.25 * m, DP, n=24)                        # collar
    tip = D - 0.4 * m
    s.frustum("z", c, 0.6 * m, 0.45 * m, 2.0 + 0.25 * m, tip, "#a8adb7", n=24)                               # barrel
    s.layer = 2
    k, t = 0, 2.0 + 0.45 * m
    while t + 0.06 < tip - 0.1:                                                                              # cooling ribs
        r = 0.6 * m - 0.15 * m * (t - 2.0 - 0.25 * m) / (tip - 2.0 - 0.25 * m)
        s.frustum("z", c, r + 0.07 * m, r + 0.07 * m, t, t + 0.06, DK, n=24, caps=False); t += 0.3 * m
    s.layer = 3; s.frustum("z", c, 0.58 * m, 0.58 * m, tip, D - 0.1 * m, DP, n=24)                           # focusing head
    s.layer = 4; s.frustum("z", c, 0.3 * m, 0.3 * m, D - 0.1 * m, D, DK, n=20, glow_cap="#c9a2ff"); s.layer = 0   # lens

def harv(style):
    """Harvester: a mount plate fills the back (the only face it seals); a shaped arm at each end runs from the plate to a
    bearing that holds the drum's shaft. Nothing walls the ends or the top. Every drum, wheel and disc carries cutting blades
    round its rim (owner, 12 Dec), inside the box. A bladed rings on a drum, B bladed hub wheels on a shaft, C toothed saw discs."""
    def build(s, W, H, D):
        m = H; big = 0.42 * m; cy, cz = big + 0.03 * m, D - big - 0.02 * m; pl, ak = 0.13 * m, 0.14 * m
        s.layer = -1; s.box(0, 0, 0, W, H, pl, HOUSE)                                                       # mount plate, the whole back
        rc(s, "+y", 0.15, 0.03, W - 0.15, 0.06, VIO)
        for i in range(int(m)): rc(s, "+y", 0.15 + i * 0.24, pl - 0.1, 0.28 + i * 0.24, pl - 0.07, "#f2f2f2")   # tier bars along the plate's top
        arm = [(0.1 * m, pl), (cy - 0.5 * big, cz - 0.1 * big), (cy, cz + 0.5 * big), (cy + 0.5 * big, cz - 0.1 * big), (0.9 * m, pl)]
        s.layer = 0; s.prism(arm, 0, ak, HOUSE); s.frustum("x", (cy, cz), 0.3 * big, 0.3 * big, 0.0, ak, DP, n=16)   # far arm and its bearing
        run = W - 2 * ak; p = {"A": 0.22 + 0.14 * m, "B": 0.2 + 0.1 * m, "C": 0.18 + 0.1 * m}[style]; cnt = int((run - 0.1 * m) / p)  # B and C packed close (owner, 12 Dec)
        teeth = [ak + (run - (cnt - 1) * p) / 2 - 0.2 * p + p * k for k in range(cnt)]
        s.layer = 1
        def blades(x0, x1, r0, n, ph=0.0):                                                               # raked cutting teeth round a rim, fixed to it
            for k in range(n):
                a = ph + 2 * math.pi * k / n; d = math.pi / n
                tri = [(cy + r0 * math.sin(a - d), cz + r0 * math.cos(a - d)), (cy + r0 * math.sin(a + d), cz + r0 * math.cos(a + d)),
                       (cy + big * math.sin(a + 1.3 * d), cz + big * math.cos(a + 1.3 * d))]
                s.prism(tri, x0, x1, "#e3e7ee")
        if style == "A":                                                                                     # rings of blades on a drum
            s.drum("x", (cy, cz), ak, W - ak, 0.6 * big, 0.8 * big, teeth, 0.4 * p, DK, "#c8ccd4")
            for i, t in enumerate(teeth): blades(t, t + 0.4 * p, 0.78 * big, 10, i * 0.3)
        if style == "B":                                                                                     # bladed hub wheels on a shaft
            s.drum("x", (cy, cz), ak, W - ak, 0.3 * big, 0.55 * big, [t + 0.1 * p for t in teeth], 0.08 * p, DK, "#8b93a3", n=16)
            for i, t in enumerate(teeth): blades(t + 0.1 * p, t + 0.18 * p, 0.53 * big, 6, i * 0.5)
        if style == "C":                                                                                     # saw discs, toothed round the rim
            s.drum("x", (cy, cz), ak, W - ak, 0.25 * big, 0.84 * big, [t + 0.12 * p for t in teeth], 0.16 * p, DK, "#c8ccd4", n=18)
            for t in teeth: blades(t + 0.12 * p, t + 0.28 * p, 0.82 * big, 16)
        s.layer = 2; s.prism(arm, W - ak, W, HOUSE); s.layer = 3; s.frustum("x", (cy, cz), 0.3 * big, 0.3 * big, W - ak, W, DP, n=16, glow_cap=VIO); s.layer = 0
    return build

def light_a(s, W, H, D): s.box(0.15, 0, 0.15, 0.85, 0.08, 0.85, DP); s.box(0.25, 0.08, 0.25, 0.75, 0.12, 0.75, "#fff3c2", glow=True)
def light_b(s, W, H, D): s.box(0.3, 0, 0.3, 0.7, 0.1, 0.7, DP); s.frustum("y", (0.5, 0.5), 0.17, 0.17, 0.1, 0.45, "#fff3c2", glow_cap="#fff3c2")
def ladder(s, W, H, D):                                                 # against the back (mount) side of its block
    for x in (0.12, 0.8): s.box(x, 0, 0.04, x + 0.08, 1, 0.12, DK)
    for y in (0.12, 0.37, 0.62, 0.87): s.box(0.2, y, 0.05, 0.8, y + 0.05, 0.11, DK)

# ================================================================== the sheet
FULL, K_, F_, N_ = "Seals fully", "KEPT", "FIXED", "NEW"
def kind(title, dims, *cards): return (title, [(n, t, seal, note, d if d else dims, fn) for (n, t, seal, note, fn, *rest) in cards for d in [rest[0] if rest else None]])
GROUPS = [
    ("Power", AMB, [
        kind("Generator · T2 · 2×2×3", (2, 2, 3),
             ("A · turbine", F_, FULL, "rotor in a 35 cm recess, hub on its back", gen_a),
             ("B · engine block", F_, FULL, "flank fins inlaid, not hollow", gen_b),
             ("C · rod window", N_, FULL, "replaces the reactor drum's disc", gen_c)),
        kind("Capacitor · T2 · 3×3×2", (3, 3, 2),
             ("A · cell rack", K_, FULL, "bars show charge", cap_a),
             ("B · cell grid", N_, FULL, "replaces the coil bank's four discs", cap_b),
             ("C · plate stack", K_, FULL, "gauge shows charge", cap_c)),
        kind("Solar panel · T1 · 2×1×3 · flat, 12 cm", (2, 1, 3),
             ("A · one sheet", K_, "Seals its mount (bottom) face", "the sheet covers that face whole", solar_a),
             ("B · six tiles", F_, "Seals its mount (bottom) face", "tray and tiles 12 cm, was 14", solar_b),
             ("C · three strips", N_, "Seals its mount (bottom) face", "tier shows by area", solar_c)),
    ]),
    ("Drive", ORN, [
        kind("Gyro · T2 · 2×2×2", (2, 2, 2),
             ("A · ring faces", K_, FULL, "the ring is the gyro's alone; glow on the front only", gyro_a),
             ("B · flywheel", N_, FULL, "replaces cross bands; wheel on an axle, floor to roof", gyro_b),
             ("C · belted drum", F_, FULL, "top disc now a square cap", gyro_c)),
        kind("Hover plate · T2 · 2×1×2", (2, 1, 2),
             ("A · four emitters", K_, "Seals its mount (top) face", "", hov_a),
             ("B · ring emitter", K_, "Seals its mount (top) face", "", hov_b),
             ("C · twin bars", N_, "Seals its mount (top) face", "", hov_c)),
        kind("Landing gear · styles · all 1 block tall", (1, 1, 2),
             ("gear · 1×1×2", F_, "Seals its mount (top) face", "plate fills the face", gear),
             ("heavy · 2×1×2", F_, "Seals its mount (top) face", "plate fills the face", gear, (2, 1, 2)),
             ("long · 2×1×4", F_, "Seals its mount (top) face", "plate fills the face", gear, (2, 1, 4))),
    ]),
    ("Control", RED, [
        kind("Door · 2×2×1 · styles", (2, 2, 1),
             ("A · split", K_, "Seals when closed", "leaf set back 30 cm; both faces alike", door_a),
             ("B · windowed slide", K_, "Seals when closed", "leaf set back 30 cm; both faces alike", door_b),
             ("C · heavy hatch", F_, "Seals when closed", "no hazard stripes on a person's door", door_c)),
    ]),
    ("Life", GRN, [
        kind("Life Support · T2 · 2×3×2", (2, 3, 2),
             ("A · scrubber stack", K_, FULL, "", ls_a),
             ("B · tank pair", N_, FULL, "replaces fan and tanks: no fan", ls_b),
             ("C · louvred vent", F_, FULL, "slats wall to wall", ls_c2)),
    ]),
    ("Logistics", YEL, [
        kind("Cargo container · T2 · 2×2×3", (2, 2, 3),
             ("A · corrugated", K_, FULL, "", cargo_a), ("B · braced crate", K_, FULL, "", cargo_b), ("C · banded", K_, FULL, "", cargo_c)),
        kind("Fabricator · T2 · 3×3×3 · sealed factory units; goods move through the structure's cargo", (3, 3, 3),
             ("A · assembly chamber", N_, FULL, "glazed; arms on the side walls", fab_a),
             ("B · module stack", N_, FULL, "three modules, a status band each", fab_b),
             ("C · line window", N_, FULL, "glazed; three stations on one bed", fab_c)),
        kind("Deconstructor · 2×2×2", (2, 2, 2),
             ("A · drum mouth", N_, FULL, "spiked drums; feed mouth only, output to cargo", dec_a),
             ("B · jaw", N_, FULL, "replaces the top hopper; feed mouth only", dec_b)),
    ]),
    ("Travel", BLU, [
        kind("Warp drive · T1 · 3×2×5", (3, 2, 5),
             ("A · coil channel", F_, FULL, "its long side is the front; coils floor to roof", warp_a, (5, 2, 3)),
             ("B · ring hull", F_, FULL, "even bands; a slit, not a disc", warp_b),
             ("C · twin bores", N_, FULL, "replaces the hovering nacelles", warp_c2)),
        kind("Fold drive · T1 · 3×3×3", (3, 3, 3),
             ("A · crystal niche", N_, FULL, "replaces the lens", fold_n),
             ("B · caged crystal", F_, "Seals its mount (bottom) face only", "open cage; crystal seated in a 70 cm socket", fold_b),
             ("C · stacked prisms", K_, FULL, "travel blue", fold_c)),
    ]),
    ("Defence", CYN, [
        kind("Shield generator · T2 · 3×2×3", (3, 2, 3),
             ("A · dome on a plinth", K_, "Bottom layer (9 blocks) seals fully", "dome layer seals nothing", sh_a),
             ("B · ringed spire", K_, "Seals its mount (bottom) face", "60 cm plinth: no side face covered whole", sh_b),
             ("C · three pylons", N_, "Bottom layer (9 blocks) seals fully", "replaces the top grid", sh_c)),
    ]),
    ("Sensors", WHT, [
        kind("Scanner · T1 · 1×1×1", (1, 1, 1),
             ("A · dish", K_, "Seals nothing", "", scan_a), ("B · radar bar", K_, "Seals nothing", "", scan_b), ("C · sensor ball", F_, "Seals nothing", "a true ball", scan_c)),
        kind("Comms array · T1 · 1×3×1", (1, 3, 1),
             ("A · mast and spars", F_, "Seals nothing", "thicker, for 30 m", comms_a2),
             ("B · mast and dish", F_, "Seals nothing", "dish faces the front", comms_b),
             ("C · panel", N_, "Seals nothing", "", comms_c)),
    ]),
    ("Utility", VIO, [
        kind("Drill · T1 · 3×3×4 · 1-block housing, 3-block bit", (3, 3, 4),
             ("A · cone", K_, "Housing (9 blocks) seals fully", "bit blocks seal nothing", drill_a),
             ("B · three bits", K_, "Housing (9 blocks) seals fully", "bit blocks seal nothing", drill_b),
             ("C · stepped auger", N_, "Housing (9 blocks) seals fully", "bit blocks seal nothing", drill_c)),
        kind("Mining lasers · T2 2×2×4 and T3 3×3×5 · mine and salvage, alt mode repairs", (2, 2, 4),
             ("T2 mining laser", N_, "Housing (8 blocks) seals fully", "barrel blocks seal nothing; mode lights", laser),
             ("T3 mining laser", N_, "Housing (18 blocks) seals fully", "barrel blocks seal nothing", laser, (3, 3, 5))),
        kind("Harvester · T1 · 3×1×1 · drum held on arms", (3, 1, 1),
             ("A · toothed drum", F_, "Seals its back (mount) face", "", harv("A")),
             ("B · bladed wheels", N_, "Seals its back (mount) face", "replaces the hooded drum", harv("B")),
             ("C · disc gang", F_, "Seals its back (mount) face", "", harv("C"))),
        kind("Harvester · T2 · 5×2×2 · drum held on arms", (5, 2, 2),
             ("A · toothed drum", F_, "Seals its back (mount) face", "", harv("A")),
             ("B · bladed wheels", N_, "Seals its back (mount) face", "replaces the hooded drum", harv("B")),
             ("C · disc gang", F_, "Seals its back (mount) face", "", harv("C"))),
        kind("Harvester · T3 · 7×3×3 · drum held on arms", (7, 3, 3),
             ("A · toothed drum", F_, "Seals its back (mount) face", "", harv("A")),
             ("B · bladed wheels", N_, "Seals its back (mount) face", "replaces the hooded drum", harv("B")),
             ("C · disc gang", F_, "Seals its back (mount) face", "", harv("C"))),
        kind("Light and ladder · 1×1×1", (1, 1, 1),
             ("light A · panel", K_, "Seals nothing", "", light_a), ("light B · lamp", K_, "Seals nothing", "", light_b),
             ("ladder", F_, "Seals nothing", "on the mount side", ladder)),
    ]),
]
TAGS = {K_: "#6b7280", F_: "#b3591b", N_: "#1d4f9c"}

MOVES = {   # what animates in the game: everything seen through a window or open mouth, and anything that turns in the open
    "A · turbine": "rotor spins", "C · rod window": "rods pulse in turn", "B · flywheel": "flywheel spins",
    "A · four emitters": "", "B · tank pair": "level bands rise and fall",
    "A · assembly chamber": "arms work, the part builds up", "B · module stack": "status bands fill in turn",
    "C · line window": "tools rise and fall; parts step along the bed", "A · drum mouth": "drums turn", "B · jaw": "jaws chew",
    "A · coil channel": "coils pulse in a running wave", "C · twin bores": "rings in the bores turn", "A · crystal niche": "crystal turns, glow pulses",
    "B · caged crystal": "crystal turns, glow pulses", "A · dish": "dish turns", "B · radar bar": "bar sweeps round",
    "A · cone": "bit spins", "B · three bits": "bits spin", "C · stepped auger": "auger spins",
    "A · toothed drum": "drum spins", "B · bladed wheels": "wheels spin", "C · disc gang": "discs spin",
    "T2 mining laser": "beam from the lens", "T3 mining laser": "beam from the lens"}

def card(name, tag, seal, note, dims, fn):
    W, H, D = dims
    sc = GScene(); fn(sc, W, H, D)
    for pc in sc.pieces:                                                # rule 1: everything inside the box
        for face in pc.faces:
            for p in face[0]:
                if not all(-1e-6 <= p[i] <= dims[i] + 1e-6 for i in range(3)): raise ValueError(f"{name}: {p} is outside {dims}")
    corner = Scene(); corner.box(0, 0, 0, W, max(H, 1.9), D, "#000000"); corner.box(W + 0.6, 0, 0, W + 1.4, 1.9, 0.4, "#000000")
    x0, x1, y0, y1 = bounds(corner)
    mv = MOVES.get(name, '')
    wpx, hpx = max(x1 - x0 + 40, 6.6 * max(len(seal), len(note), len(name) + 8, len(mv) + 8) + 24), y1 - y0 + 102
    body_, P = sc.svg(20 - x0, 84 - y0)
    s = (f'<rect width="{wpx:.0f}" height="{hpx:.0f}" fill="#fff" stroke="#c9ced6"/><text x="10" y="19" font-size="13" font-weight="bold" fill="{INK}">{name}</text>'
         f'<text x="{wpx - 8:.0f}" y="18" font-size="9.5" font-weight="bold" text-anchor="end" fill="{TAGS[tag]}">{tag}</text>'
         f'<text x="10" y="35" font-size="11.5" font-weight="bold" fill="#1f7a45">{seal}</text><text x="10" y="50" font-size="11" fill="#6b7280">{note}</text>'
         + (f'<text x="10" y="65" font-size="11" font-weight="bold" fill="#7a4fd0">Moves: {mv}</text>' if mv else ''))
    return wpx, hpx, s + box_outline(P, W, H, D) + body_ + figure_svg(P, (W + 1.0, 0, 0.2))

def sheet(maxw=1720):
    out, y = [], 118
    for system, accent, kinds in GROUPS:
        out.append(f'<rect x="22" y="{y}" width="{maxw - 44}" height="26" fill="#e7eaef"/><rect x="22" y="{y}" width="26" height="26" fill="{accent}" stroke="{INK}" stroke-width="0.7"/>'
                   f'<text x="58" y="{y + 18}" font-size="15" font-weight="bold" fill="{INK}">{system}</text>'); y += 40
        line, x = [], 22
        def flush():
            nonlocal y, line, x
            if not line: return
            rowh = max(h for _, _, cards in line for _, h, _ in cards)
            for bx, title, cards in line:
                out.append(f'<text x="{bx}" y="{y + 14 + rowh - max(h for _, h, _ in cards)}" font-size="14" font-weight="bold" fill="{INK}">{title}</text>'); cx = bx
                for w, h, inner in cards: out.append(f'<g transform="translate({cx:.0f},{y + 24 + rowh - h:.0f})">{inner}</g>'); cx += w + 10
            y += rowh + 46; line, x = [], 22
        for title, cards in kinds:
            made = [card(*c) for c in cards]; bw = sum(w for w, _, _ in made) + 10 * (len(made) - 1)
            if x > 22 and x + bw > maxw - 22: flush()
            line.append((x, title, made)); x += bw + 34
        flush(); y += 4
    head = (f'<text x="22" y="34" font-size="21" font-weight="bold" fill="{INK}">Device looks · full set · by system, A first · 1 m blocks · 1.8 m figure</text>'
            f'<text x="22" y="56" font-size="13" fill="{INK}">Seal rule (owner, 12 Dec): a closed-back hollow seals. A face leaks only where empty space runs through to another face; a face seals only where solid parts cover all of it. Green line: what each card seals.</text>'
            f'<text x="22" y="74" font-size="13" fill="{INK}">KEPT, FIXED, NEW: against device-looks-3d.png. Violet line: what moves in the game. Anything seen through a window or an open mouth is animated. The front is the face on the left.</text>'
            f'<text x="22" y="92" font-size="13" fill="{INK}">Every piece is checked to lie inside the dashed block box. Bodies are one steel, so each kind reads by pattern and accent. Core, command chair, thruster and force field emitter stay as built; turrets and guns have their own sheet.</text>')
    return (f'<svg xmlns="http://www.w3.org/2000/svg" width="{maxw}" height="{y:.0f}"><rect width="{maxw}" height="{y:.0f}" fill="#f6f7f9"/>'
            + head + "".join(out) + "</svg>").replace("<text ", '<text font-family="Helvetica, Arial, sans-serif" ')

if __name__ == "__main__":
    svg = sheet()
    if len(sys.argv) > 2: open(sys.argv[2], "w", encoding="utf-8").write(svg)
    import pymupdf
    pymupdf.open(stream=svg.encode("utf-8"), filetype="svg")[0].get_pixmap(matrix=pymupdf.Matrix(1.5, 1.5), alpha=False).save(sys.argv[1])
