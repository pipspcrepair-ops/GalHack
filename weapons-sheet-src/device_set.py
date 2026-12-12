"""Device looks, full set in 3D with alternatives (T7.34 slice 2c). The front is the face to the viewer's left (+z),
the flank to the right (+x). Hollows are drawn dark: a face with a hollow never seals."""
import math, sys
from iso3d import card

ST, ST2, DK, DP, HO = "#9aa3b1", "#7f8896", "#4b525e", "#30353d", "#15181d"
AMB, GRN, YEL, BLU, CYN, ORN, VIO, RED, WHT = "#f0a020", "#3cbf6a", "#f2d43a", "#4f7dff", "#33d0e0", "#ff6a2a", "#b98cff", "#d8343a", "#e8eef5"

def bars(s, face, n, u=0.08, v=None, H=None):
    """Tier stencil: n white bars inlaid at the face's top-left."""
    for i in range(n): s.decal(face, "rect", (u + i * 0.09, (v if v is not None else H - 0.26), u + i * 0.09 + 0.05, (v if v is not None else H - 0.26) + 0.16), "#f2f2f2")

# ------------------------------------------------------------------ generator T2 2×2×3 (long along z)
def gen_a(s, W, H, D):
    s.box(0, 0, 0, W, H, D, "#8f98a6")
    for i in range(5):
        z = 0.35 + i * 0.55
        s.decal("+x", "rect", (z, 0.06, z + 0.14, H - 0.06), DK); s.decal("+y", "rect", (0.06, z, W - 0.06, z + 0.14), DK)
    s.decal("+z", "disc", (1, 1, 0.8), DK); s.decal("+z", "disc", (1, 1, 0.64), DP)
    for i in range(8):
        a = math.radians(45 * i); s.decal("+z", "poly", [(1, 1), (1 + 0.6 * math.cos(a), 1 + 0.6 * math.sin(a)), (1 + 0.6 * math.cos(a + 0.36), 1 + 0.6 * math.sin(a + 0.36))], AMB)
    s.decal("+z", "rect", (0, 0, W, 0.12), AMB); bars(s, "+x", 2, H=H)
def gen_b(s, W, H, D):
    s.box(0, 0, 0, W, H, D, "#7e8796")
    for i in range(7):
        v = 0.25 + i * 0.22; s.decal("+x", "rect", (0.25, v, D - 0.25, v + 0.1), HO)
    for x in (0.55, 1.35): s.decal("+y", "disc", (x, 2.4, 0.22), DK); s.decal("+y", "disc", (x, 2.4, 0.12), AMB, True)
    s.decal("+z", "rect", (0.2, 0.2, 1.8, 1.8), DK); s.decal("+z", "rect", (0.35, 0.35, 1.65, 0.6), AMB, True)
    s.decal("+y", "rect", (0, 0, W, 0.1), AMB); bars(s, "+z", 2, H=H)
def gen_c(s, W, H, D):
    s.box(0, 0, 0, W, H, D, "#a3acb8")
    s.decal("+z", "disc", (1, 1, 0.86), "#f2b53a"); s.decal("+z", "disc", (1, 1, 0.7), DK); s.decal("+z", "disc", (1, 1, 0.3), AMB, True)
    s.decal("+x", "rect", (0.3, 0.9, D - 0.3, 1.1), AMB, True); s.decal("+x", "rect", (0.3, 0.2, D - 0.3, 0.35), DK); s.decal("+x", "rect", (0.3, 1.65, D - 0.3, 1.8), DK)
    s.decal("+y", "rect", (0.2, 0.3, W - 0.2, D - 0.3), "#8e97a3"); bars(s, "+x", 2, H=H)

# ------------------------------------------------------------------ capacitor T2 3×3×2
def cap_a(s, W, H, D):
    s.box(0, 0, 0, W, H, D, "#8e97a5")
    for i in range(5):
        u = 0.18 + i * 0.55
        s.decal("+z", "rect", (u, 0.2, u + 0.42, H - 0.25), DK); s.decal("+z", "rect", (u + 0.12, 0.3, u + 0.3, 1.9), AMB, True)
    s.decal("+x", "rect", (0.15, 0.2, D - 0.15, H - 0.2), "#7a8391"); bars(s, "+x", 2, H=H)
def cap_b(s, W, H, D):
    s.box(0, 0, 0, W, H, D, "#9aa3b0")
    for cu in (0.8, 2.2):
        for cv in (0.8, 2.2):
            s.decal("+z", "disc", (cu, cv, 0.62), "#b8742e"); s.decal("+z", "disc", (cu, cv, 0.48), DK); s.decal("+z", "disc", (cu, cv, 0.36), "#b8742e"); s.decal("+z", "disc", (cu, cv, 0.15), AMB, True)
    s.decal("+x", "disc", (1, 1.5, 0.6), "#b8742e"); s.decal("+x", "disc", (1, 1.5, 0.45), DK); s.decal("+y", "rect", (0, 0, W, 0.12), AMB)
def cap_c(s, W, H, D):
    s.box(0, 0, 0, W, H, D, "#a2abb8")
    for i in range(12):
        v = 0.15 + i * 0.22; s.decal("+z", "rect", (0.1, v, 2.4, v + 0.06), DK); s.decal("+x", "rect", (0.1, v, D - 0.1, v + 0.06), DK)
    s.decal("+z", "rect", (2.55, 0.2, 2.85, 2.8), DP); s.decal("+z", "rect", (2.6, 0.25, 2.8, 2.0), AMB, True)

# ------------------------------------------------------------------ Life Support T2 2×3×2
def ls_a(s, W, H, D):
    s.box(0, 0, 0, W, H, D, "#b8c4bd")
    for i in range(4):
        u = 0.15 + i * 0.45; s.decal("+z", "rect", (u, 0.35, u + 0.32, 2.55), "#7f8f86"); s.decal("+z", "rect", (u + 0.08, 2.35, u + 0.24, 2.45), GRN, True)
    s.decal("+z", "rect", (0, 0, W, 0.2), "#59645d"); s.decal("+y", "disc", (1, 1, 0.38), GRN)
    s.decal("+x", "rect", (0.2, 0.4, D - 0.2, 2.5), "#8f9d95")
def ls_b(s, W, H, D):
    s.box(0, 0, 0, W, H, D, "#a9b6af")
    s.decal("+z", "disc", (1, 2.1, 0.72), "#59645d"); s.decal("+z", "disc", (1, 2.1, 0.58), "#2f3732")
    for i in range(6):
        a = math.radians(60 * i); s.decal("+z", "poly", [(1, 2.1), (1 + 0.55 * math.cos(a), 2.1 + 0.55 * math.sin(a)), (1 + 0.55 * math.cos(a + 0.5), 2.1 + 0.55 * math.sin(a + 0.5))], "#c9d3cd")
    s.decal("+z", "disc", (1, 2.1, 0.12), GRN, True)
    for u in (0.25, 1.05): s.decal("+z", "rect", (u, 0.15, u + 0.7, 1.2), "#7f8f86"); s.decal("+z", "rect", (u + 0.1, 0.95, u + 0.6, 1.05), GRN, True)
    s.decal("+x", "rect", (0.15, 0.15, D - 0.15, H - 0.15), "#93a29a")
def ls_c(s, W, H, D):
    s.box(0, 0, 0, W, H, D, "#9fafa7")
    s.decal("+z", "rect", (0.2, 0.3, 1.8, 2.6), HO)
    for i in range(9):
        v = 0.42 + i * 0.24; s.decal("+z", "rect", (0.24, v, 1.76, v + 0.07), "#6f7d75")
    s.decal("+z", "rect", (0.24, 0.32, 1.76, 0.38), GRN, True); s.decal("+x", "rect", (0.3, 2.7, D - 0.3, 2.85), GRN, True)

# ------------------------------------------------------------------ cargo container T2 2×2×3
def cargo_a(s, W, H, D):
    s.box(0, 0, 0, W, H, D, "#b7a98f")
    for i in range(1, 12): s.decal("+x", "rect", (i * D / 12 - 0.03, 0.15, i * D / 12 + 0.03, H - 0.15), "#8a7d65")
    for cu in (0, W - 0.15):
        for cv in (0, H - 0.15): s.decal("+z", "rect", (cu, cv, cu + 0.15, cv + 0.15), DP)
    s.decal("+z", "rect", (0.3, 0.2, W - 0.3, H - 0.2), "#a39579"); s.decal("+z", "rect", (W / 2 - 0.03, 0.2, W / 2 + 0.03, H - 0.2), DP)
    s.decal("+x", "rect", (0.3, 0.85, D - 0.3, 1.0), YEL); bars(s, "+z", 2, H=H)
def cargo_b(s, W, H, D):
    s.box(0, 0, 0, W, H, D, "#8e8676")
    for f, w_ in (("+x", D), ("+z", W)):
        s.decal(f, "poly", [(0.1, 0.1), (0.25, 0.1), (w_ - 0.1, H - 0.25), (w_ - 0.1, H - 0.1), (w_ - 0.25, H - 0.1), (0.1, 0.25)], "#6d6658")
        s.decal(f, "rect", (0, 0, w_, 0.1), DP); s.decal(f, "rect", (0, H - 0.1, w_, H), DP)
    s.decal("+z", "rect", (0.6, 0.75, 1.4, 1.25), YEL)
def cargo_c(s, W, H, D):
    s.box(0, 0, 0, W, H, D, "#9aa0a8")
    for z in (0.5, 1.5, 2.5): s.decal("+x", "rect", (z - 0.08, 0, z + 0.08, H), YEL); s.decal("+y", "rect", (0, z - 0.08, W, z + 0.08), YEL)
    s.decal("+z", "rect", (0.4, 0.4, 1.6, 1.6), DK); s.decal("+z", "rect", (0.55, 0.95, 1.45, 1.05), YEL)

# ------------------------------------------------------------------ fabricator T2 3×3×3
def fab_a(s, W, H, D):
    s.box(0, 0, 0, W, H, D, "#c8a43a")
    s.decal("+z", "rect", (0.3, 0.8, 1.95, 2.35), HO); s.decal("+z", "rect", (0.32, 2.15, 1.93, 2.22), DK)
    s.decal("+z", "rect", (0.9, 1.7, 1.08, 2.15), YEL); s.decal("+z", "rect", (2.15, 1.5, 2.75, 2.2), DP); s.decal("+z", "rect", (2.2, 1.55, 2.7, 2.15), "#7fd0ff", True)
    s.decal("+z", "rect", (0, 0, W, 0.2), DP); s.decal("+y", "rect", (0.4, 0.4, W - 0.4, D - 0.4), DK); bars(s, "+x", 2, H=H)
def fab_b(s, W, H, D):
    s.box(0, 0, 0, W, H, D, "#d0b04c")
    s.decal("+y", "rect", (0.35, 0.35, W - 0.35, D - 0.35), HO)                         # the bay is on top: the top doesn't seal
    s.decal("+y", "rect", (0.4, 1.4, W - 0.4, 1.55), DK); s.decal("+y", "rect", (1.3, 1.3, 1.6, 1.65), YEL)
    s.decal("+z", "rect", (1.0, 1.3, 2.0, 2.2), DP); s.decal("+z", "rect", (1.05, 1.35, 1.95, 2.15), "#7fd0ff", True)
    s.decal("+z", "rect", (0.3, 0.3, W - 0.3, 0.8), DK); s.decal("+x", "rect", (0.3, 0.3, D - 0.3, 0.8), DK)
def fab_c(s, W, H, D):
    s.box(0, 0, 0, W, H, D, "#b89a40")
    s.decal("+z", "rect", (0.25, 0.25, 1.35, 2.75), HO); s.decal("+z", "rect", (1.55, 0.25, 2.75, 1.35), HO)
    s.decal("+z", "rect", (0.27, 2.55, 1.33, 2.62), DK); s.decal("+z", "rect", (0.7, 2.1, 0.86, 2.55), YEL)
    s.decal("+z", "rect", (1.6, 1.7, 2.7, 2.6), DP); s.decal("+z", "rect", (1.66, 1.76, 2.64, 2.54), "#7fd0ff", True)

# ------------------------------------------------------------------ deconstructor 2×2×2
def dec_a(s, W, H, D):
    s.box(0, 0, 0, W, H, D, "#b08f4a")
    s.decal("+z", "rect", (0.2, 0.55, 1.8, 1.45), HO)
    for u in (0.5, 1.0, 1.5): s.decal("+z", "disc", (u, 1.0, 0.24), DK); s.decal("+z", "disc", (u, 1.0, 0.08), "#8a8f98")
    s.decal("+z", "rect", (0.2, 1.6, 1.8, 1.72), YEL)
def dec_b(s, W, H, D):
    s.box(0, 0, 0, W, H, D, "#a8884a")
    s.decal("+y", "poly", [(0.2, 0.2), (1.8, 0.2), (1.8, 1.8), (0.2, 1.8)], HO)
    for v in (0.55, 0.85, 1.15, 1.45): s.decal("+y", "poly", [(0.25, v), (0.4, v + 0.1), (0.55, v), (0.7, v + 0.1), (0.85, v), (1.0, v + 0.1), (1.15, v), (1.3, v + 0.1), (1.45, v), (1.6, v + 0.1), (1.75, v)], "#8a8f98")
    s.decal("+z", "rect", (0.3, 0.3, 1.7, 0.7), DK); s.decal("+z", "rect", (0.3, 1.5, 1.7, 1.62), YEL)

# ------------------------------------------------------------------ gyro T2 2×2×2
def gyro_a(s, W, H, D):
    s.box(0, 0, 0, W, H, D, DP)
    for f in ("+z", "+x", "+y"):
        s.decal(f, "disc", (1, 1, 0.82), DK); s.decal(f, "disc", (1, 1, 0.6), DP); s.decal(f, "disc", (1, 1, 0.2), ORN, True)
def gyro_b(s, W, H, D):
    s.box(0, 0, 0, W, H, D, "#58606c")
    for f in ("+z", "+x", "+y"):
        s.decal(f, "rect", (0.9, 0.08, 1.1, 1.92), ORN); s.decal(f, "rect", (0.08, 0.9, 1.92, 1.1), DK)
    for f in ("+z", "+x"): s.decal(f, "disc", (1, 1, 0.22), ORN, True)
def gyro_c(s, W, H, D):
    s.box(0, 0, 0, W, H, D, "#6c7480")
    for f in ("+z", "+x"): s.decal(f, "rect", (0, 0.85, 2, 1.15), ORN, True); s.decal(f, "rect", (0.1, 0.2, 1.9, 0.6), DK); s.decal(f, "rect", (0.1, 1.4, 1.9, 1.8), DK)
    s.decal("+y", "disc", (1, 1, 0.75), DK); s.decal("+y", "disc", (1, 1, 0.3), ORN)

# ------------------------------------------------------------------ thruster T2 2×2×3 (body 2, nozzle 1), as built
def thr_built(s, W, H, D):
    s.box(0, 0, 0, W, H, 2, "#7d8697"); bars(s, "+x", 2, H=H, u=0.1)
    s.frustum("z", (1, 1), 0.7, 0.7, 2.0, 2.06, DP)
    s.frustum("z", (1, 1), 0.42, 0.95, 2.06, 3.0, "#b8bfca", glow_cap=YEL)
    for t in (2.3, 2.55, 2.8):
        r = 0.42 + (0.95 - 0.42) * (t - 2.06) / 0.94; s.frustum("z", (1, 1), r + 0.03, r + 0.06, t, t + 0.05, DK, caps=False)

# ------------------------------------------------------------------ hover plate T2 2×1×2
def hov_a(s, W, H, D):
    s.box(0, 0.45, 0, W, H, D, "#8b93a3"); s.decal("+y", "rect", (0.1, 0.1, W - 0.1, D - 0.1), "#7a8292")
    for cx in (0.5, 1.5):
        for cz in (0.5, 1.5): s.frustum("y", (cx, cz), 0.18, 0.36, 0.05, 0.45, DK, glow_cap=None); s.frustum("y", (cx, cz), 0.19, 0.19, 0.0, 0.05, ORN)
def hov_b(s, W, H, D):
    s.box(0, 0.4, 0, W, H, D, "#7e8696"); s.decal("+z", "rect", (0, 0.45, W, 0.55), ORN)
    s.frustum("y", (1, 1), 0.82, 0.9, 0.1, 0.4, DK); s.frustum("y", (1, 1), 0.6, 0.6, 0.0, 0.1, ORN)

# ------------------------------------------------------------------ landing gear styles
def gear_std(s, W, H, D):
    s.box(0.1, H - 0.18, 0.1, W - 0.1, H, D - 0.1, DP)
    s.frustum("y", (W / 2, D / 2), 0.12, 0.12, 0.25, H - 0.18, "#8b93a3"); s.frustum("y", (W / 2, D / 2), 0.16, 0.16, 0.9, 1.05, ORN, caps=False)
    s.frustum("y", (W / 2, D / 2), 0.42, 0.3, 0.0, 0.25, DK)
def gear_heavy(s, W, H, D):
    s.box(0.05, H - 0.2, 0.05, W - 0.05, H, D - 0.05, DP)
    for cx in (0.5, 1.5): s.frustum("y", (cx, D / 2), 0.13, 0.13, 0.25, H - 0.2, "#8b93a3"); s.frustum("y", (cx, D / 2), 0.17, 0.17, 0.9, 1.05, ORN, caps=False)
    s.box(0.05, 0.0, 0.1, W - 0.05, 0.25, D - 0.1, DK)
def gear_long(s, W, H, D):
    s.box(0.05, H - 0.2, 0.05, W - 0.05, H, D - 0.05, DP)
    for cz in (0.6, 3.4): s.frustum("y", (W / 2, cz), 0.13, 0.13, 0.25, H - 0.2, "#8b93a3")
    s.box(0.1, 0.0, 0.1, W - 0.1, 0.25, D - 0.1, DK); s.decal("+x", "rect", (0.2, 0.05, D - 0.2, 0.15), ORN)

# ------------------------------------------------------------------ warp drive T1 3×2×5
def warp_a(s, W, H, D):
    s.box(0, 0, 0, W, H, D, "#9aa6bd")
    s.decal("+x", "rect", (0.4, 0.5, D - 0.4, 1.5), HO)
    for i in range(7): s.decal("+x", "rect", (0.55 + i * 0.6, 0.5, 0.75 + i * 0.6, 1.5), BLU, True)
    s.decal("+x", "rect", (0, 1.75, D, 1.85), DP); s.decal("+y", "rect", (0.3, 0.3, W - 0.3, D - 0.3), "#8692a9")
def warp_b(s, W, H, D):
    s.box(0, 0, 0, W, H, D, "#7f8aa3")
    for z in (0.7, 1.7, 2.7, 3.7, 4.3):
        s.decal("+x", "rect", (D - z - 0.12, 0, D - z + 0.12, H), "#5d6a86"); s.decal("+y", "rect", (0, z - 0.12, W, z + 0.12), "#5d6a86")
    s.decal("+x", "rect", (0.3, 0.85, D - 0.3, 1.15), BLU, True); s.decal("+z", "disc", (1.5, 1, 0.7), DK); s.decal("+z", "disc", (1.5, 1, 0.35), BLU, True)
def warp_c(s, W, H, D):
    s.box(0, 0, 0, W, 0.4, D, "#6f7a92")                         # cradle
    for cx in (0.75, 2.25):
        s.frustum("z", (cx, 1.2), 0.7, 0.7, 0.2, D - 0.2, "#a3aec4")
        for t in (0.9, 1.9, 2.9, 3.9): s.frustum("z", (cx, 1.2), 0.74, 0.74, t, t + 0.12, BLU, caps=False)
        s.frustum("z", (cx, 1.2), 0.5, 0.5, D - 0.2, D, DK, glow_cap=BLU)

# ------------------------------------------------------------------ fold drive T1 3×3×3
def fold_a(s, W, H, D):
    s.box(0, 0, 0, W, H, D, "#8d86a8")
    s.decal("+z", "disc", (1.5, 1.5, 1.05), HO); s.decal("+z", "disc", (1.5, 1.5, 0.6), VIO, True); s.decal("+z", "disc", (1.5, 1.5, 0.25), "#efe6ff", True)
    s.decal("+x", "rect", (0.2, 0.2, 0.4, 2.8), DP); s.decal("+x", "rect", (2.6, 0.2, 2.8, 2.8), DP)
def fold_b(s, W, H, D):
    for (x, z) in ((0, 0), (W - 0.25, 0), (0, D - 0.25), (W - 0.25, D - 0.25)): s.box(x, 0, z, x + 0.25, H, z + 0.25, DP)
    s.box(0, 0, 0, W, 0.3, D, "#6d6688")
    for (x0, z0, x1, z1) in ((0, 0, W, 0.25), (0, D - 0.25, W, D), (0, 0.25, 0.25, D - 0.25), (W - 0.25, 0.25, W, D - 0.25)): s.box(x0, H - 0.25, z0, x1, H, z1, "#6d6688")
    s.frustum("y", (1.5, 1.5), 0.0, 0.95, 0.3, 1.5, VIO); s.frustum("y", (1.5, 1.5), 0.95, 0.0, 1.5, 2.7, "#c9b8ff")
def fold_c(s, W, H, D):
    s.box(0, 0, 0, W, H, D, "#7d7698")
    for i in range(3):
        v = 0.3 + i * 0.9; s.decal("+z", "poly", [(1.5, v), (2.4, v + 0.35), (1.5, v + 0.7), (0.6, v + 0.35)], VIO, True); s.decal("+x", "poly", [(1.5, v), (2.4, v + 0.35), (1.5, v + 0.7), (0.6, v + 0.35)], "#5d5680")

# ------------------------------------------------------------------ shield generator T2 3×2×3
def sh_a(s, W, H, D):
    s.box(0, 0, 0, W, 1.0, D, "#9fb3b8")
    s.frustum("y", (1.5, 1.5), 1.2, 0.9, 1.0, 1.45, CYN); s.frustum("y", (1.5, 1.5), 0.9, 0.35, 1.45, 1.9, "#8fe6ef")
    s.decal("+z", "rect", (0.2, 0.3, W - 0.2, 0.45), CYN, True)
def sh_b(s, W, H, D):
    s.box(0, 0, 0, W, 0.6, D, "#8fa3a8"); s.decal("+z", "rect", (0.2, 0.2, W - 0.2, 0.35), CYN, True)
    s.frustum("y", (1.5, 1.5), 0.45, 0.2, 0.6, 1.8, "#b7c8cc")
    for t in (0.9, 1.25, 1.6): s.frustum("y", (1.5, 1.5), 0.45 - (t - 0.6) * 0.21, 0.44 - (t - 0.6) * 0.21, t, t + 0.06, CYN, caps=False)
    s.frustum("y", (1.5, 1.5), 0.18, 0.0, 1.8, 2.0, CYN)
def sh_c(s, W, H, D):
    s.box(0, 0, 0, W, H, D, "#9fb3b8")
    s.decal("+y", "rect", (0.25, 0.25, W - 0.25, D - 0.25), HO)
    for i in range(5):
        for j in range(5): s.decal("+y", "disc", (0.55 + i * 0.47, 0.55 + j * 0.47, 0.15), CYN, True)
    s.decal("+z", "rect", (0.2, 0.3, W - 0.2, 0.45), CYN)

# ------------------------------------------------------------------ solar T1 2×1×3: thin panel on the floor of its cells
def solar_a(s, W, H, D):
    s.box(0, 0, 0, W, 0.12, D, "#1d2e4d")
    for i in range(1, 6): s.decal("+y", "rect", (i * W / 6 - 0.01, 0.04, i * W / 6 + 0.01, D - 0.04), "#4e6fa3")
    for j in range(1, 9): s.decal("+y", "rect", (0.04, j * D / 9 - 0.01, W - 0.04, j * D / 9 + 0.01), "#4e6fa3")
    s.decal("+z", "rect", (0, 0, W, 0.12), AMB)
def solar_b(s, W, H, D):
    s.box(0, 0, 0, W, 0.06, D, "#3d4450")
    for i in range(2):
        for j in range(3): s.box(0.05 + i * 0.97, 0.06, 0.05 + j * 0.97, 0.95 + i * 0.97, 0.14, 0.95 + j * 0.97, "#203a66")

# ------------------------------------------------------------------ scanner T1 1×1×1
def scan_a(s, W, H, D):
    s.box(0.35, 0, 0.35, 0.65, 0.15, 0.65, DP); s.frustum("y", (0.5, 0.5), 0.06, 0.06, 0.15, 0.5, DK)
    s.frustum("y", (0.5, 0.5), 0.12, 0.46, 0.5, 0.75, "#c3cad5"); s.frustum("y", (0.5, 0.5), 0.03, 0.03, 0.75, 0.95, WHT)
def scan_b(s, W, H, D):
    s.box(0.3, 0, 0.3, 0.7, 0.2, 0.7, DP); s.frustum("y", (0.5, 0.5), 0.07, 0.07, 0.2, 0.6, DK)
    s.box(0.05, 0.6, 0.4, 0.95, 0.85, 0.6, "#c3cad5"); s.decal("+z", "rect", (0.05, 0.05, 0.85, 0.2), WHT)
def scan_c(s, W, H, D):
    s.box(0.25, 0, 0.25, 0.75, 0.2, 0.75, DP)
    s.frustum("y", (0.5, 0.5), 0.2, 0.38, 0.2, 0.55, "#d9dee6"); s.frustum("y", (0.5, 0.5), 0.38, 0.0, 0.55, 0.95, "#e8edf3")

# ------------------------------------------------------------------ comms T1 1×3×1
def comms_a(s, W, H, D):
    s.box(0.3, 0, 0.3, 0.7, 0.2, 0.7, DP); s.frustum("y", (0.5, 0.5), 0.05, 0.05, 0.2, 2.95, DK)
    for y in (1.0, 1.6, 2.2): s.box(0.1, y, 0.47, 0.9, y + 0.05, 0.53, DK)
    s.frustum("y", (0.5, 0.5), 0.06, 0.06, 2.85, 3.0, WHT)
def comms_b(s, W, H, D):
    s.box(0.3, 0, 0.3, 0.7, 0.2, 0.7, DP); s.frustum("y", (0.5, 0.5), 0.05, 0.05, 0.2, 2.95, DK)
    s.frustum("x", (1.6, 0.5), 0.05, 0.38, 0.45, 0.7, "#c3cad5")

# ------------------------------------------------------------------ drill T1 3×3×4: housing 1 deep, bit 3 long
def drill_a(s, W, H, D):
    s.box(0, 0, 0, W, H, 1, "#8b8f99"); s.decal("+y", "rect", (0, 0.85, W, 1.0), VIO)
    s.frustum("z", (1.5, 1.5), 1.35, 0.06, 1.0, 4.0, "#c8b89a")
    for t in (1.6, 2.3, 3.0): s.frustum("z", (1.5, 1.5), 1.38 * (4 - t) / 3, 1.38 * (4 - t - 0.08) / 3, t, t + 0.08, "#8a7b62", caps=False)
def drill_b(s, W, H, D):
    s.box(0, 0, 0, W, H, 1, "#7f838d"); s.decal("+y", "rect", (0, 0.85, W, 1.0), VIO)
    for (cx, cy) in ((0.85, 0.85), (2.15, 0.85), (1.5, 2.15)): s.frustum("z", (cx, cy), 0.62, 0.04, 1.0, 4.0, "#c8b89a")
def laser_t2(s, W, H, D):
    s.box(0, 0, 0, W, H, 1.5, "#8b8f99"); s.decal("+x", "rect", (0.1, 1.7, 1.4, 1.85), VIO)
    s.frustum("z", (1, 1), 0.75, 0.5, 1.5, 3.2, "#a8adb7")
    for t in (1.8, 2.2, 2.6): s.frustum("z", (1, 1), 0.78 - (t - 1.5) * 0.15, 0.76 - (t - 1.5) * 0.15, t, t + 0.08, DK, caps=False)
    s.frustum("z", (1, 1), 0.36, 0.36, 3.2, 4.0, DK, glow_cap="#ff8fd0")

# ------------------------------------------------------------------ doors 2×2×1 styles
def door_a(s, W, H, D):
    s.box(0, 0, 0, W, H, D, DP); s.decal("+z", "rect", (0.1, 0.0, W - 0.1, H - 0.1), "#8b93a3"); s.decal("+z", "rect", (W / 2 - 0.02, 0, W / 2 + 0.02, H - 0.1), DP)
    s.decal("+z", "rect", (0.1, 0.9, W - 0.1, 0.98), RED)
def door_b(s, W, H, D):
    s.box(0, 0, 0, W, H, D, DP); s.decal("+z", "rect", (0.1, 0.0, W - 0.1, H - 0.1), "#7d8697"); s.decal("+z", "rect", (0.5, 1.1, 1.5, 1.6), "#9fd8ff")
    s.decal("+z", "rect", (0.15, 0.1, 0.3, 1.0), RED)
def door_c(s, W, H, D):
    s.box(0, 0, 0, W, H, D, "#5d646f")
    s.decal("+z", "rect", (0.12, 0.0, W - 0.12, H - 0.12), "#8a8f97")
    for i in range(5): s.decal("+z", "poly", [(0.12 + i * 0.38, 0.0), (0.3 + i * 0.38, 0.0), (0.12 + i * 0.38 - 0.0, 0.18)], YEL)
    s.decal("+z", "disc", (1, 1.1, 0.3), DK)

# ------------------------------------------------------------------ small fittings
def light_a(s, W, H, D): s.box(0.15, 0, 0.15, 0.85, 0.08, 0.85, DP); s.box(0.25, 0.08, 0.25, 0.75, 0.12, 0.75, "#fff3c2")
def light_b(s, W, H, D): s.box(0.3, 0, 0.3, 0.7, 0.1, 0.7, DP); s.frustum("y", (0.5, 0.5), 0.17, 0.17, 0.1, 0.45, "#fff3c2", glow_cap="#fff3c2")
def ladder_a(s, W, H, D):
    for x in (0.12, 0.8): s.box(x, 0, 0.8, x + 0.08, 1, 0.88, DK)
    for y in (0.12, 0.37, 0.62, 0.87): s.box(0.12, y, 0.82, 0.88, y + 0.05, 0.86, DK)
def emit_a(s, W, H, D): s.box(0.33, 0, 0.33, 0.67, 0.34, 0.67, DP); s.decal("+z", "disc", (0.17, 0.17, 0.08), CYN, True); s.decal("+y", "disc", (0.17, 0.17, 0.08), CYN, True)

ROWS = [
    ("Generator · T2 · 2×2×3", (2, 2, 3), [("A · turbine", "seals fully", gen_a), ("B · engine block", "finned flank is hollow: doesn't seal", gen_b), ("C · reactor drum", "seals fully", gen_c)]),
    ("Capacitor · T2 · 3×3×2", (3, 3, 2), [("A · cell rack", "seals fully; bars show charge", cap_a), ("B · coil bank", "seals fully", cap_b), ("C · plate stack", "seals fully; gauge shows charge", cap_c)]),
    ("Life Support · T2 · 2×3×2", (2, 3, 2), [("A · scrubber stack", "seals fully", ls_a), ("B · fan and tanks", "seals fully", ls_b), ("C · louvred vent", "front hollow: doesn't seal", ls_c)]),
    ("Cargo container · T2 · 2×2×3", (2, 2, 3), [("A · corrugated", "seals fully", cargo_a), ("B · braced crate", "seals fully", cargo_b), ("C · banded drum box", "seals fully", cargo_c)]),
    ("Fabricator · T2 · 3×3×3", (3, 3, 3), [("A · front bay", "bay face doesn't seal", fab_a), ("B · top bay", "top doesn't seal", fab_b), ("C · tall bay and hatch", "front doesn't seal", fab_c)]),
    ("Deconstructor · 2×2×2", (2, 2, 2), [("A · roller mouth", "front doesn't seal", dec_a), ("B · top hopper", "top doesn't seal", dec_b)]),
    ("Gyro · T2 · 2×2×2", (2, 2, 2), [("A · ring faces", "seals fully", gyro_a), ("B · cross bands", "seals fully", gyro_b), ("C · belted drum", "seals fully", gyro_c)]),
    ("Thruster · T2 · 2×2×3", (2, 2, 3), [("as built: body 2, ribbed bell 1", "body seals, nozzle doesn't", thr_built)]),
    ("Hover plate · T2 · 2×1×2", (2, 1, 2), [("A · four emitters", "seals its mount (top) face", hov_a), ("B · ring emitter", "seals its mount (top) face", hov_b)]),
    ("Landing gear · styles", (1, 2, 1), [("gear · 1×1×2", "seals its mount face", gear_std)]),
    ("", (2, 2, 1), [("heavy · 2×1×2", "seals its mount face", gear_heavy)]),
    ("", (2, 2, 4), [("long · 2×1×4", "seals its mount face", gear_long)]),
    ("Warp drive · T1 · 3×2×5", (3, 2, 5), [("A · coil channel", "flank hollow: doesn't seal", warp_a), ("B · ring hull", "seals fully", warp_b), ("C · twin nacelles", "open: seals nothing", warp_c)]),
    ("Fold drive · T1 · 3×3×3", (3, 3, 3), [("A · lens", "front hollow: doesn't seal", fold_a), ("B · caged crystal", "open frame: seals nothing", fold_b), ("C · stacked prisms", "seals fully", fold_c)]),
    ("Shield generator · T2 · 3×2×3", (3, 2, 3), [("A · dome on a plinth", "seals its mount face", sh_a), ("B · ringed spire", "seals its mount face", sh_b), ("C · emitter grid", "top hollow: doesn't seal", sh_c)]),
    ("Solar panel · T1 · 2×1×3 · flat", (2, 1, 3), [("A · one sheet, 12 cm", "seals nothing", solar_a), ("B · six tiles on a tray", "seals nothing", solar_b)]),
    ("Scanner · T1 · 1×1×1", (1, 1, 1), [("A · dish", "seals its mount face", scan_a), ("B · radar bar", "seals its mount face", scan_b), ("C · sensor ball", "seals its mount face", scan_c)]),
    ("Comms array · T1 · 1×3×1", (1, 3, 1), [("A · mast and spars", "seals its mount face", comms_a), ("B · mast and dish", "seals its mount face", comms_b)]),
    ("Drill · T1 · 3×3×4 and the T2 laser", (3, 3, 4), [("A · cone, 1-deep base", "seals its mount face", drill_a), ("B · three bits", "seals its mount face", drill_b)]),
    ("", (2, 2, 4), [("T2 mining laser · 2×2×4", "seals its mount face", laser_t2)]),
    ("Door · 2×2×1 · styles", (2, 2, 1), [("A · split", "seals when closed", door_a), ("B · windowed slide", "seals when closed", door_b), ("C · heavy hatch", "seals when closed", door_c)]),
    ("Light, ladder, field emitter · 1×1×1", (1, 1, 1), [("light A · panel", "seals nothing", light_a), ("light B · lamp", "seals nothing", light_b), ("ladder", "seals nothing", ladder_a), ("field emitter", "seals nothing", emit_a)]),
]

def page():
    out = ['<html><head><meta charset="utf-8"><title>Device looks, full set with alternatives</title><style>'
           'body{background:#f6f7f9;font-family:Segoe UI,sans-serif;margin:22px;color:#262a31}h2{font-size:16px;margin:16px 0 6px}'
           '.row{display:flex;gap:12px;flex-wrap:wrap;align-items:flex-end}.card{background:#fff;border:1px solid #dde1e7}</style></head><body>'
           '<h1 style="font-size:21px;margin:0 0 4px">Device looks · full set with alternatives · 1 m blocks · beside a 1.8 m figure</h1>'
           '<div style="font-size:13px">Core and command chair stay as built. Dashed lines are the device\'s block box; nothing passes it. Dark patches are hollows, which never seal. White bars show the tier.</div>']
    cur = None
    for title, dims, opts in ROWS:
        if title:
            if cur is not None: out.append('</div>')
            out.append(f'<h2>{title}</h2><div class="row">'); cur = title
        for name, note, fn in opts: out.append(f'<div class="card">{card(name, note, dims, fn)}</div>')
    out.append('</div></body></html>')
    return "".join(out)

if __name__ == "__main__":
    open(sys.argv[1], "w", encoding="utf-8").write(page())
