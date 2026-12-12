"""Device looks outline sheet (T7.34 slice 2c): each device kind's front face at one tier beside a 1.8 m figure,
its accent, its seal class, and the same faces drawn small to show what reads at about 30 m.
Units are metres; elevations are the face a builder sees (x across, y up)."""
import math, sys

INK = "#2f343d"; BODY = "#a9b0bc"; DARK = "#5f6774"; DEEP = "#3a404a"; HOLLOW = "#1f2329"; GRID = "#e3e6eb"

# accents by system
ACC = {"power": "#f0a020", "drive": "#ff6a2a", "control": "#d8343a", "life": "#3cbf6a", "logistics": "#f2d43a",
       "travel": "#4f7dff", "defence": "#33d0e0", "sensors": "#e8eef5", "utility": "#b98cff"}
SEALC = {"full": "#2e9e5b", "front open": "#d98c1a", "mount face": "#2b7bd0", "none": "#c0392b"}

class Svg:
    def __init__(self, wpx, hpx): self.w, self.h, self.el = wpx, hpx, []
    def r(self, x, y, w, h, fill=BODY, stroke=INK, sw=1.0, rx=0, op=1):
        self.el.append(f'<rect x="{x:.1f}" y="{y:.1f}" width="{w:.1f}" height="{h:.1f}" rx="{rx}" fill="{fill}" stroke="{stroke}" stroke-width="{sw}" opacity="{op}"/>')
    def c(self, x, y, rad, fill=BODY, stroke=INK, sw=1.0):
        self.el.append(f'<circle cx="{x:.1f}" cy="{y:.1f}" r="{rad:.1f}" fill="{fill}" stroke="{stroke}" stroke-width="{sw}"/>')
    def p(self, pts, fill=BODY, stroke=INK, sw=1.0):
        self.el.append('<polygon points="' + " ".join(f"{a:.1f},{b:.1f}" for a, b in pts) + f'" fill="{fill}" stroke="{stroke}" stroke-width="{sw}"/>')
    def l(self, x1, y1, x2, y2, stroke=INK, sw=1.0, dash=None):
        d = f' stroke-dasharray="{dash}"' if dash else ""
        self.el.append(f'<line x1="{x1:.1f}" y1="{y1:.1f}" x2="{x2:.1f}" y2="{y2:.1f}" stroke="{stroke}" stroke-width="{sw}"{d}/>')
    def t(self, x, y, s, size=12, anchor="start", fill=INK, weight="normal"):
        self.el.append(f'<text x="{x:.1f}" y="{y:.1f}" font-size="{size}" text-anchor="{anchor}" fill="{fill}" font-weight="{weight}">{s}</text>')
    def svg(self): return f'<svg width="{self.w}" height="{self.h}" xmlns="http://www.w3.org/2000/svg" font-family="Segoe UI, sans-serif">' + "".join(self.el) + "</svg>"

def bars(s, x, y, n, k, acc):
    """Tier stencil: n short bars, inlaid, top-left of the face."""
    for i in range(n): s.r(x + 0.06 * k + i * 0.09 * k, y + 0.06 * k, 0.06 * k, 0.14 * k, fill=acc, stroke="none")

# ---- faces: each draws the face in the rect (x, y, w, h) in pixels; k = pixels per metre
def f_core(s, x, y, w, h, k, a):
    s.r(x, y, w, h, fill=DEEP)
    for cx, cy in ((0, 0), (1, 0), (0, 1), (1, 1)): s.r(x + cx * (w - 0.16 * k), y + cy * (h - 0.16 * k), 0.16 * k, 0.16 * k, fill=DARK)
    s.c(x + w / 2, y + h / 2, 0.22 * k, fill=DARK); s.c(x + w / 2, y + h / 2, 0.13 * k, fill=a, stroke="none")
    s.r(x + 0.15 * k, y + h - 0.16 * k, w - 0.3 * k, 0.08 * k, fill=a, stroke="none")
def f_generator(s, x, y, w, h, k, a):
    s.r(x, y, w, h)
    n = max(3, int(h / k * 3))
    for i in range(n): s.r(x + 0.08 * k, y + (i + 0.5) * h / (n + 1), w - 0.16 * k, 0.07 * k, fill=DEEP, stroke="none")   # inlaid fin bands
    s.r(x, y, w, 0.12 * k, fill=a, stroke="none")
    s.c(x + w * 0.82, y + h * 0.5, min(w, h) * 0.12, fill=a, stroke=DEEP)
def f_capacitor(s, x, y, w, h, k, a):
    s.r(x, y, w, h)
    cols, rows = max(2, int(w / k * 2)), max(1, int(h / k * 2))
    for i in range(cols):
        for j in range(rows):
            cx, cy = x + (i + 0.5) * w / cols, y + (j + 0.5) * h / rows
            s.c(cx, cy, min(w / cols, h / rows) * 0.32, fill=DARK); s.c(cx, cy, min(w / cols, h / rows) * 0.12, fill=a, stroke="none")
def f_container(s, x, y, w, h, k, a):
    s.r(x, y, w, h, fill="#b7a98f")
    n = max(4, int(w / k * 5))
    for i in range(1, n): s.l(x + i * w / n, y + 0.12 * k, x + i * w / n, y + h - 0.12 * k, stroke="#7f735e", sw=2)    # inlaid corrugation
    for cx in (x, x + w - 0.14 * k):
        for cy in (y, y + h - 0.14 * k): s.r(cx, cy, 0.14 * k, 0.14 * k, fill=DEEP, stroke="none")
    s.r(x + w * 0.1, y + h * 0.42, w * 0.8, 0.12 * k, fill=a, stroke="none")
def f_lifesupport(s, x, y, w, h, k, a):
    s.r(x, y, w, h, fill="#b9c3bd")
    for i in range(int(h / k * 4)): s.r(x + 0.12 * k, y + 0.15 * k + i * 0.25 * k, w - 0.24 * k, 0.1 * k, fill=DARK, stroke="none")   # grille rows
    s.c(x + w / 2, y + 0.3 * k, 0.12 * k, fill=a, stroke=DEEP)
def f_gyro(s, x, y, w, h, k, a):
    s.r(x, y, w, h, fill=DEEP)
    rr = min(w, h) * 0.4
    s.c(x + w / 2, y + h / 2, rr, fill=DARK); s.c(x + w / 2, y + h / 2, rr * 0.72, fill=DEEP)
    s.c(x + w / 2, y + h / 2, rr * 0.22, fill=a, stroke="none")
    for ang in range(0, 360, 45):
        r0, r1 = rr * 0.72, rr; c, sn = math.cos(math.radians(ang)), math.sin(math.radians(ang))
        s.l(x + w / 2 + c * r0, y + h / 2 + sn * r0, x + w / 2 + c * r1, y + h / 2 + sn * r1, stroke=a, sw=1.5)
def f_fabricator(s, x, y, w, h, k, a):
    s.r(x, y, w, h, fill="#c8a43a")
    s.r(x + w * 0.12, y + h * 0.28, w * 0.55, h * 0.5, fill=HOLLOW)                        # the bay: a hollow
    s.l(x + w * 0.14, y + h * 0.34, x + w * 0.65, y + h * 0.34, stroke=DARK, sw=3)          # rail fixed to the bay's wall
    s.r(x + w * 0.36, y + h * 0.34, 0.12 * k, 0.2 * k, fill=a, stroke="none")
    s.r(x + w * 0.74, y + h * 0.3, w * 0.18, h * 0.22, fill=DEEP); s.r(x + w * 0.76, y + h * 0.32, w * 0.14, h * 0.18, fill="#7fd0ff", stroke="none")  # display inlaid
    s.r(x, y + h - 0.1 * k, w, 0.1 * k, fill=DEEP, stroke="none")
def f_decon(s, x, y, w, h, k, a):
    s.r(x, y, w, h, fill="#b08f4a")
    s.r(x + w * 0.12, y + h * 0.3, w * 0.76, h * 0.42, fill=HOLLOW)
    for i in range(3): s.c(x + w * (0.27 + 0.23 * i), y + h * 0.51, h * 0.13, fill=DARK)  # crusher rollers in the hollow
    s.r(x + w * 0.12, y + h * 0.16, w * 0.76, 0.08 * k, fill=a, stroke="none")
def f_warp(s, x, y, w, h, k, a):
    s.r(x, y, w, h, fill="#9aa6bd")
    s.r(x + w * 0.1, y + h * 0.3, w * 0.8, h * 0.4, fill=HOLLOW)                           # the coil channel: a hollow
    for i in range(6): s.r(x + w * (0.14 + 0.13 * i), y + h * 0.3, w * 0.05, h * 0.4, fill=a, stroke="none")
    s.r(x, y + h * 0.08, w, 0.08 * k, fill=DEEP, stroke="none")
def f_fold(s, x, y, w, h, k, a):
    s.r(x, y, w, h, fill="#8d86a8")
    s.c(x + w / 2, y + h / 2, min(w, h) * 0.34, fill=HOLLOW)                                 # the lens: a hollow
    s.c(x + w / 2, y + h / 2, min(w, h) * 0.2, fill=a, stroke="none")
    for cx in (x + 0.14 * k, x + w - 0.14 * k):
        s.l(cx, y + 0.1 * k, cx, y + h - 0.1 * k, stroke=DEEP, sw=4)
def f_shield(s, x, y, w, h, k, a):
    s.r(x, y, w, h, fill="#9fb3b8")
    s.r(x + w * 0.15, y + h * 0.2, w * 0.7, h * 0.6, fill=HOLLOW)                          # emitter well: a hollow
    r = min(w * 0.28, h * 0.55); cx, cy = x + w / 2, y + h * 0.8                          # dome standing on the well's floor
    s.el.append(f'<path d="M{cx - r:.1f},{cy:.1f} A{r:.1f},{r:.1f} 0 0 1 {cx + r:.1f},{cy:.1f} Z" fill="{a}" stroke="{INK}" stroke-width="1"/>')
def f_thruster(s, x, y, w, h, k, a):
    s.r(x, y, w * 0.6, h, fill="#7d8697")                                                      # body (side view)
    s.r(x + w * 0.6, y + h * 0.15, w * 0.04, h * 0.7, fill=DEEP)
    s.p([(x + w * 0.64, y + h * 0.3), (x + w, y + h * 0.05), (x + w, y + h * 0.95), (x + w * 0.64, y + h * 0.7)], fill="#b8bfca")
    for i in range(4): s.l(x + w * (0.7 + 0.08 * i), y + h * (0.27 - 0.06 * i), x + w * (0.7 + 0.08 * i), y + h * (0.73 + 0.06 * i), stroke=DARK, sw=2)
    s.r(x + w - 0.05 * k, y + h * 0.08, 0.05 * k, h * 0.84, fill=a, stroke="none")
def f_hover(s, x, y, w, h, k, a):
    s.r(x, y, w, h * 0.55, fill="#8b93a3")                                                    # slab (side view)
    for i in range(max(1, int(w / k))):
        cx = x + (i + 0.5) * w / max(1, int(w / k)); s.p([(cx - 0.3 * k, y + h * 0.55), (cx + 0.3 * k, y + h * 0.55), (cx + 0.2 * k, y + h * 0.85), (cx - 0.2 * k, y + h * 0.85)], fill=DARK)
        s.r(cx - 0.2 * k, y + h * 0.85, 0.4 * k, 0.04 * k, fill=a, stroke="none")
def f_gear(s, x, y, w, h, k, a):
    s.r(x + w * 0.1, y, w * 0.8, h * 0.18, fill=DEEP)                                          # mount plate (top, the mount face)
    s.r(x + w * 0.42, y + h * 0.18, w * 0.16, h * 0.62, fill="#8b93a3")
    s.r(x + w * 0.35, y + h * 0.35, w * 0.3, h * 0.1, fill=a, stroke="none")
    s.p([(x + w * 0.15, y + h), (x + w * 0.85, y + h), (x + w * 0.7, y + h * 0.8), (x + w * 0.3, y + h * 0.8)], fill=DARK)
def f_solar(s, x, y, w, h, k, a):
    s.r(x, y, w, h, fill="#20314f")
    n = int(w / k * 3); m = int(h / k * 3)
    for i in range(1, n): s.l(x + i * w / n, y, x + i * w / n, y + h, stroke="#5677a8", sw=1)
    for j in range(1, m): s.l(x, y + j * h / m, x + w, y + j * h / m, stroke="#5677a8", sw=1)
    s.r(x, y, w, 0.06 * k, fill=a, stroke="none")
def f_scanner(s, x, y, w, h, k, a):
    s.r(x + w * 0.4, y + h * 0.55, w * 0.2, h * 0.45, fill=DARK)                               # mast
    s.p([(x + w * 0.08, y + h * 0.15), (x + w * 0.92, y + h * 0.15), (x + w * 0.7, y + h * 0.55), (x + w * 0.3, y + h * 0.55)], fill="#c3cad5")  # dish
    s.c(x + w / 2, y + h * 0.12, 0.06 * k, fill=a, stroke="none")
def f_comms(s, x, y, w, h, k, a):
    s.r(x + w * 0.44, y + h * 0.1, w * 0.12, h * 0.9, fill=DARK)
    for i in range(4): s.l(x + w * 0.2, y + h * (0.2 + 0.15 * i), x + w * 0.8, y + h * (0.2 + 0.15 * i), stroke=DARK, sw=3)
    s.c(x + w / 2, y + h * 0.08, 0.07 * k, fill=a, stroke="none")
def f_drill(s, x, y, w, h, k, a):
    s.r(x, y, 1 * k, h, fill="#8b8f99")                                                         # housing, one block deep (side view)
    s.p([(x + 1 * k, y + h * 0.05), (x + w, y + h * 0.5), (x + 1 * k, y + h * 0.95)], fill="#c8b89a")   # the bit, three blocks long
    for i in range(4):
        bx = x + 1 * k + (w - 1 * k) * (0.12 + 0.22 * i); t = (bx - x - 1 * k) / (w - 1 * k)
        s.l(bx, y + h * (0.05 + 0.45 * t), bx, y + h * (0.95 - 0.45 * t), stroke=DARK, sw=2)
    s.r(x, y, 1 * k, 0.08 * k, fill=a, stroke="none")
def f_chair(s, x, y, w, h, k, a):
    s.r(x + w * 0.15, y + h * 0.15, w * 0.18, h * 0.55, fill=DARK)                              # back (side view)
    s.r(x + w * 0.15, y + h * 0.6, w * 0.6, h * 0.1, fill=DARK)                                  # seat
    s.r(x + w * 0.35, y + h * 0.7, w * 0.1, h * 0.3, fill=DEEP)                                  # pedestal
    s.r(x + w * 0.62, y + h * 0.42, w * 0.28, h * 0.06, fill=DEEP); s.r(x + w * 0.62, y + h * 0.36, w * 0.28, h * 0.06, fill=a, stroke="none")  # console arm
def f_door(s, x, y, w, h, k, a):
    s.r(x, y, w, h, fill=DEEP)
    s.r(x + 0.1 * k, y + 0.1 * k, w - 0.2 * k, h - 0.1 * k, fill="#8b93a3")
    s.l(x + w / 2, y + 0.1 * k, x + w / 2, y + h, stroke=DEEP, sw=2)
    s.r(x + 0.1 * k, y + h * 0.45, w - 0.2 * k, 0.06 * k, fill=a, stroke="none")
def f_light(s, x, y, w, h, k, a):
    s.r(x + w * 0.2, y + h * 0.2, w * 0.6, h * 0.6, fill=DEEP); s.r(x + w * 0.28, y + h * 0.28, w * 0.44, h * 0.44, fill="#fff3c2", stroke="none")
def f_ladder(s, x, y, w, h, k, a):
    for cx in (x + w * 0.2, x + w * 0.8): s.l(cx, y, cx, y + h, stroke=DARK, sw=4)
    for i in range(4): s.l(x + w * 0.2, y + h * (0.12 + 0.25 * i), x + w * 0.8, y + h * (0.12 + 0.25 * i), stroke=DARK, sw=3)
def f_emitter(s, x, y, w, h, k, a):
    s.r(x + w * 0.33, y + h * 0.33, w * 0.34, h * 0.34, fill=DEEP); s.c(x + w / 2, y + h / 2, w * 0.1, fill=a, stroke="none")

# kind: (face fn, system, seal class, face drawn (w, h, label), size ladder text)
KINDS = [
    ("Core", f_core, "control", "full", (1, 1, "kept as built"), "1×1×1"),
    ("Command chair", f_chair, "control", "none", (3, 2, "kept as built"), "1×2×3"),
    ("Generator", f_generator, "power", "full", (3, 2, "T2, side"), "1×1×2 · 2×2×3 · 3×3×4 · 4×4×5"),
    ("Capacitor", f_capacitor, "power", "full", (3, 3, "T2, front"), "2×2×1 · 3×3×2 · 3×4×4 · 4×5×5"),
    ("Cargo container", f_container, "logistics", "full", (3, 2, "T2, side"), "1×1×2 · 2×2×3 · 3×3×4 · 4×4×5"),
    ("Fabricator", f_fabricator, "logistics", "front open", (3, 3, "T2, front"), "2×2×2 · 3×3×3 · 4×4×4"),
    ("Deconstructor", f_decon, "logistics", "front open", (2, 2, "front"), "2×2×2"),
    ("Life Support", f_lifesupport, "life", "full", (2, 3, "T2, front"), "1×2×1 · 2×3×2 · 3×4×3"),
    ("Gyro", f_gyro, "drive", "full", (2, 2, "T2, any face"), "1×1×1 · 2×2×2 · 3×3×3"),
    ("Thruster", f_thruster, "drive", "body full, nozzle none", (3, 2, "T2, side"), "1×1×2 · 2×2×3 · 3×3×5 · 4×4×7 · 5×5×9"),
    ("Hover plate", f_hover, "drive", "mount face", (2, 1, "T2, side"), "1×1×1 · 2×1×2 · 3×1×3"),
    ("Landing gear", f_gear, "drive", "mount face", (1, 2, "gear, side"), "gear 1×1×2 · heavy 2×1×2 · long 2×1×4"),
    ("Warp drive", f_warp, "travel", "front open", (5, 2, "T1, side"), "3×2×5 · 3×3×6"),
    ("Fold drive", f_fold, "travel", "front open", (3, 3, "T1, front"), "3×3×3 · 6×6×6"),
    ("Shield generator", f_shield, "defence", "front open", (3, 2, "T2, front"), "2×1×2 · 3×2×3 · 4×3×4"),
    ("Solar panel", f_solar, "power", "none", (3, 2, "T1, top"), "2×1×3 · 4×1×3 · 4×1×6"),
    ("Scanner", f_scanner, "sensors", "mount face", (1, 1, "T1, side"), "1×1×1 · 3×2×1 · 3×3×1"),
    ("Comms array", f_comms, "sensors", "mount face", (1, 3, "T1, side"), "1×3×1 · 1×5×1 · 3×6×3"),
    ("Drill", f_drill, "utility", "mount face", (4, 3, "T1, side"), "3×3×4 · 2×2×4 · 3×3×5"),
    ("Door", f_door, "control", "full (closed)", (2, 2, "2×2×1"), "1×2×1 · 2×2×1 · 3×3×1 · 4×4×1 · 5×5×1"),
    ("Light", f_light, "utility", "none", (1, 1, "front"), "1×1×1"),
    ("Ladder", f_ladder, "utility", "none", (1, 1, "front"), "1×1×1"),
    ("Field emitter", f_emitter, "defence", "none", (1, 1, "front"), "a third of a block"),
]

def card(name, fn, system, seal, face, ladder):
    fw, fh, flabel = face
    k = 46
    W = max(fw * k + 150, 300); H = max(fh, 1.8) * k + 118
    s = Svg(W, H)
    s.t(10, 20, f"<tspan font-weight='bold'>{name}</tspan>", 14)
    s.t(10, 37, ladder, 10, fill="#6b7280")
    gy = H - 40                       # ground line
    x0 = 14
    for i in range(fw + 1): s.l(x0 + i * k, gy - fh * k, x0 + i * k, gy, stroke=GRID)
    for j in range(fh + 1): s.l(x0, gy - j * k, x0 + fw * k, gy - j * k, stroke=GRID)
    fn(s, x0, gy - fh * k, fw * k, fh * k, k, ACC[system])
    if flabel.startswith("T") and flabel[1].isdigit() and seal != "none": bars(s, x0, gy - fh * k + 0.12 * k, int(flabel[1]), k, "#f4f4f4")
    # figure
    fx = x0 + fw * k + 30
    s.c(fx, gy - 1.62 * k, 0.12 * k, fill="#9aa1ad"); s.r(fx - 0.18 * k, gy - 1.48 * k, 0.36 * k, 0.65 * k, fill="#9aa1ad")
    s.r(fx - 0.15 * k, gy - 0.85 * k, 0.12 * k, 0.85 * k, fill="#9aa1ad"); s.r(fx + 0.03 * k, gy - 0.85 * k, 0.12 * k, 0.85 * k, fill="#9aa1ad")
    # at about 30 m: the same face at 1/10 scale
    sx = fx + 34
    kk = 5
    s.t(sx, gy - 2.0 * k + 4, "30 m", 9, fill="#6b7280")
    fn(s, sx, gy - 1.6 * k, fw * kk, fh * kk, kk, ACC[system])
    s.t(10, H - 22, flabel, 10, fill="#6b7280")
    s.r(10, H - 14, 12, 8, fill=ACC[system], stroke=INK, sw=0.6); s.t(26, H - 7, system, 10)
    s.r(110, H - 14, 12, 8, fill=SEALC.get(seal.split(",")[0].replace(" (closed)", "").replace("body full", "full"), "#888"), stroke=INK, sw=0.6)
    s.t(126, H - 7, "seals: " + seal, 10)
    return s.svg()

def page():
    out = ['<html><head><meta charset="utf-8"><title>Device looks, outline sheet (slice 2c)</title><style>'
           'body{background:#f6f7f9;color:#2f343d;font-family:Segoe UI,sans-serif;margin:22px}'
           '.row{display:flex;flex-wrap:wrap;gap:14px;align-items:flex-start}.card{background:#fff;border:1px solid #dde1e7}'
           'h1{font-size:21px;margin:0 0 6px}.leg span{display:inline-block;margin:0 14px 6px 0;font-size:12px}.sw{display:inline-block;width:14px;height:10px;margin-right:5px;vertical-align:middle;border:1px solid #2f343d}</style></head><body>']
    out.append('<h1>Device looks · outline sheet · 1 m grid · beside a 1.8 m figure</h1><div style="font-size:13px;margin-bottom:8px">Sealed devices are whole boxes: they read by inlaid face pattern and accent. Open devices read by outline. White bars = tier. Small drawing = the same face at about 30 m.</div><div class="leg">')
    for k_, v in ACC.items(): out.append(f'<span><i class="sw" style="background:{v}"></i>{k_}</span>')
    out.append(f'<span style="margin-left:20px"><i class="sw" style="background:{HOLLOW}"></i>hollow, never seals</span>')
    out.append('</div><div class="row">')
    for kind in KINDS: out.append(f'<div class="card">{card(*kind)}</div>')
    out.append('</div></body></html>')
    return "".join(out)

if __name__ == "__main__":
    open(sys.argv[1], "w", encoding="utf-8").write(page())
