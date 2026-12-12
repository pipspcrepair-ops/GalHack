"""Isometric option sheet: three looks each for the generator, Life Support and capacitor, plus the solar panel lying flat.
Box W (x) × H (y, up) × D (z, towards the viewer's left). Detail lies on the three visible faces: top (y=H), front (z=D), side (x=W)."""
import math, sys

K = 52
C30, S30 = math.cos(math.radians(30)), math.sin(math.radians(30))
INK = "#2a2e36"; HOLLOW = "#15181d"
SHADE = {"top": 1.0, "front": 0.82, "side": 0.64}

def mix(hexc, f):
    r, g, b = int(hexc[1:3], 16), int(hexc[3:5], 16), int(hexc[5:7], 16)
    return "#%02x%02x%02x" % (min(255, int(r * f)), min(255, int(g * f)), min(255, int(b * f)))

class Iso:
    def __init__(self, W, H, D, ox, oy):
        self.W, self.H, self.D, self.ox, self.oy, self.el = W, H, D, ox, oy, []
    def P(self, x, y, z):
        return (self.ox + (x - z) * C30 * K, self.oy - y * K + (x + z) * S30 * K)
    def pt(self, face, u, v, lift=0.0):
        """Face-local (u, v) in metres: front u along x, v up; side u along -z (from front edge back), v up; top u along x, v along -z."""
        W, H, D = self.W, self.H, self.D
        if face == "front": return self.P(u, v, D + lift)
        if face == "side": return self.P(W + lift, v, D - u)
        return self.P(u, H + lift, D - v)
    def poly(self, face, pts, col, stroke=INK, sw=0.9, lift=0.0, shade=True):
        q = [self.pt(face, u, v, lift) for u, v in pts]
        fill = mix(col, SHADE[face]) if shade else col
        self.el.append('<polygon points="' + " ".join(f"{a:.1f},{b:.1f}" for a, b in q) + f'" fill="{fill}" stroke="{stroke}" stroke-width="{sw}" stroke-linejoin="round"/>')
    def rect(self, face, u0, v0, u1, v1, col, **kw):
        self.poly(face, [(u0, v0), (u1, v0), (u1, v1), (u0, v1)], col, **kw)
    def disc(self, face, cu, cv, r, col, n=28, **kw):
        self.poly(face, [(cu + r * math.cos(2 * math.pi * i / n), cv + r * math.sin(2 * math.pi * i / n)) for i in range(n)], col, **kw)
    def body(self, col):
        W, H, D = self.W, self.H, self.D
        self.rect("top", 0, 0, W, D, col); self.rect("front", 0, 0, W, H, col); self.rect("side", 0, 0, D, H, col)
    def svg_parts(self): return "".join(self.el)

def figure(ox, oy):
    """A 1.8 m figure standing on the ground plane at the box's front-left corner line."""
    k = K
    return (f'<circle cx="{ox:.1f}" cy="{oy - 1.62 * k:.1f}" r="{0.12 * k:.1f}" fill="#9aa1ad" stroke="{INK}"/>'
            f'<rect x="{ox - 0.18 * k:.1f}" y="{oy - 1.48 * k:.1f}" width="{0.36 * k:.1f}" height="{0.64 * k:.1f}" fill="#9aa1ad" stroke="{INK}"/>'
            f'<rect x="{ox - 0.15 * k:.1f}" y="{oy - 0.85 * k:.1f}" width="{0.12 * k:.1f}" height="{0.85 * k:.1f}" fill="#9aa1ad" stroke="{INK}"/>'
            f'<rect x="{ox + 0.03 * k:.1f}" y="{oy - 0.85 * k:.1f}" width="{0.12 * k:.1f}" height="{0.85 * k:.1f}" fill="#9aa1ad" stroke="{INK}"/>')

AMBER, GREEN, STEEL, DARK = "#f0a020", "#3cbf6a", "#9aa3b1", "#4b525e"

# ---------------------------------------------------------------- generator, T2 2×2×3 lying along z
def gen_turbine(s):
    s.body("#8f98a6")
    for i in range(5):                               # ring bands round the length
        z = 0.35 + i * 0.55
        s.rect("side", z, 0.05, z + 0.14, 1.95, DARK); s.rect("top", 0.05, z, 1.95, z + 0.14, DARK)
    s.disc("front", 1, 1, 0.78, DARK); s.disc("front", 1, 1, 0.62, "#30353d")
    for i in range(8):
        a = math.radians(45 * i); s.poly("front", [(1, 1), (1 + 0.6 * math.cos(a), 1 + 0.6 * math.sin(a)), (1 + 0.6 * math.cos(a + 0.35), 1 + 0.6 * math.sin(a + 0.35))], AMBER, sw=0.5)
    s.rect("front", 0, 0, 2, 0.12, AMBER)
def gen_block(s):
    s.body("#7e8796")
    for i in range(7):                               # fin slots: hollows in the flank (the flank stops sealing)
        v = 0.25 + i * 0.22; s.rect("side", 0.25, v, 2.75, v + 0.1, HOLLOW, shade=False)
    for x in (0.45, 1.25): s.disc("top", x + 0.15, 2.4, 0.22, DARK); s.disc("top", x + 0.15, 2.4, 0.12, AMBER)   # inlaid exhaust caps
    s.rect("front", 0.2, 0.2, 1.8, 1.8, DARK); s.rect("front", 0.35, 0.35, 1.65, 0.6, AMBER)
    s.rect("top", 0, 0, 2, 0.1, AMBER)
def gen_drum(s):
    s.body("#a3acb8")
    s.disc("front", 1, 1, 0.85, "#f2b53a"); s.disc("front", 1, 1, 0.7, DARK); s.disc("front", 1, 1, 0.3, AMBER)
    for i in range(12):
        a = math.radians(30 * i); s.disc("front", 1 + 0.78 * math.cos(a), 1 + 0.78 * math.sin(a), 0.04, "#30353d", n=8, sw=0.3)
    s.rect("side", 0.3, 0.9, 2.7, 1.1, AMBER)        # glowing window strip
    s.rect("side", 0.3, 0.2, 2.7, 0.35, DARK); s.rect("side", 0.3, 1.65, 2.7, 1.8, DARK)
    s.rect("top", 0.2, 0.3, 1.8, 2.7, "#8e97a3")

# ---------------------------------------------------------------- Life Support, T2 2×3×2 standing
def ls_scrubber(s):
    s.body("#b8c4bd")
    for i in range(4):                               # filter cartridges, inlaid columns
        u = 0.15 + i * 0.45
        s.rect("front", u, 0.35, u + 0.32, 2.55, "#7f8f86"); s.rect("front", u + 0.08, 2.35, u + 0.24, 2.45, GREEN)
    s.rect("front", 0, 0, 2, 0.2, "#59645d")
    s.rect("side", 0.2, 0.4, 1.8, 2.5, "#8f9d95"); s.rect("top", 0.3, 0.3, 1.7, 1.7, "#7f8f86"); s.disc("top", 1, 1, 0.35, GREEN)
def ls_fan(s):
    s.body("#a9b6af")
    s.disc("front", 1, 2.1, 0.72, "#59645d"); s.disc("front", 1, 2.1, 0.58, "#2f3732")
    for i in range(6):
        a = math.radians(60 * i); s.poly("front", [(1, 2.1), (1 + 0.55 * math.cos(a), 2.1 + 0.55 * math.sin(a)), (1 + 0.55 * math.cos(a + 0.5), 2.1 + 0.55 * math.sin(a + 0.5))], "#c9d3cd", sw=0.4)
    s.disc("front", 1, 2.1, 0.12, GREEN)
    for u in (0.25, 1.05): s.rect("front", u, 0.15, u + 0.7, 1.2, "#7f8f86"); s.rect("front", u + 0.1, 0.95, u + 0.6, 1.05, GREEN)   # tank bands
    s.rect("side", 0.15, 0.15, 1.85, 2.85, "#93a29a")
def ls_vent(s):
    s.body("#9fafa7")
    s.rect("front", 0.2, 0.3, 1.8, 2.6, HOLLOW, shade=False)    # hollow with louvres fixed to its walls (the front stops sealing)
    for i in range(9):
        v = 0.42 + i * 0.24; s.rect("front", 0.2, v, 1.8, v + 0.08, "#6f7d75", lift=-0.15)
    s.rect("front", 0.2, 0.3, 1.8, 0.38, GREEN, lift=-0.3)
    s.rect("side", 0.3, 2.7, 1.7, 2.85, GREEN); s.rect("top", 0.2, 0.2, 1.8, 1.8, "#86958d")

# ---------------------------------------------------------------- capacitor, T2 3×3×2
def cap_rack(s):
    s.body("#8e97a5")
    for i in range(5):                               # cell columns, each with a charge bar
        u = 0.18 + i * 0.55
        s.rect("front", u, 0.2, u + 0.42, 2.75, DARK); s.rect("front", u + 0.12, 0.3, u + 0.3, 1.9, AMBER); s.rect("front", u + 0.12, 1.9, u + 0.3, 2.6, "#30353d")
    s.rect("side", 0.15, 0.2, 1.85, 2.8, "#7a8391"); s.rect("top", 0.2, 0.2, 2.8, 1.8, "#7a8391")
def cap_coils(s):
    s.body("#9aa3b0")
    for cu in (0.8, 2.2):
        for cv in (0.8, 2.2):
            s.disc("front", cu, cv, 0.62, "#b8742e"); s.disc("front", cu, cv, 0.5, DARK); s.disc("front", cu, cv, 0.38, "#b8742e"); s.disc("front", cu, cv, 0.16, AMBER)
    s.disc("side", 1, 1.5, 0.6, "#b8742e"); s.disc("side", 1, 1.5, 0.45, DARK)
    s.rect("top", 0, 0, 3, 0.12, AMBER)
def cap_plates(s):
    s.body("#a2abb8")
    for i in range(12):
        v = 0.15 + i * 0.22; s.rect("front", 0.1, v, 2.4, v + 0.06, DARK); s.rect("side", 0.1, v, 1.9, v + 0.06, DARK)
    s.rect("front", 2.55, 0.2, 2.85, 2.8, "#30353d"); s.rect("front", 2.6, 0.25, 2.8, 2.0, AMBER)   # charge gauge column
    s.rect("top", 0.2, 0.2, 2.8, 1.8, "#8b94a1")

# ---------------------------------------------------------------- solar, T1 2×1×3, lying flat
def solar_flat(s):
    """The panel lies flat at the floor of its cell: a 0.15 m slab; the rest of the cell is open."""
    t = 0.15
    s.rect("front", 0, 0, s.W, t, "#3d4450"); s.rect("side", 0, 0, s.D, t, "#3d4450")
    q = lambda u, v: s.P(u, t, s.D - v)
    pts = [q(0, 0), q(s.W, 0), q(s.W, s.D), q(0, s.D)]
    s.el.append('<polygon points="' + " ".join(f"{a:.1f},{b:.1f}" for a, b in pts) + '" fill="#1d2e4d" stroke="#2a2e36"/>')
    for i in range(1, 6):
        a, b = q(i * s.W / 6, 0.05), q(i * s.W / 6, s.D - 0.05); s.el.append(f'<line x1="{a[0]:.1f}" y1="{a[1]:.1f}" x2="{b[0]:.1f}" y2="{b[1]:.1f}" stroke="#4e6fa3" stroke-width="1.2"/>')
    for j in range(1, 9):
        a, b = q(0.05, j * s.D / 9), q(s.W - 0.05, j * s.D / 9); s.el.append(f'<line x1="{a[0]:.1f}" y1="{a[1]:.1f}" x2="{b[0]:.1f}" y2="{b[1]:.1f}" stroke="#4e6fa3" stroke-width="1.2"/>')
    # the cell's box, dashed: the space above the panel is open
    for a, b in [((0, 1, s.D), (s.W, 1, s.D)), ((s.W, 1, s.D), (s.W, 1, 0)), ((0, 1, s.D), (0, 1, 0)), ((0, 1, 0), (s.W, 1, 0)), ((0, t, s.D), (0, 1, s.D)), ((s.W, t, s.D), (s.W, 1, s.D)), ((s.W, t, 0), (s.W, 1, 0))]:
        A, B = s.P(*a), s.P(*b); s.el.append(f'<line x1="{A[0]:.1f}" y1="{A[1]:.1f}" x2="{B[0]:.1f}" y2="{B[1]:.1f}" stroke="#5577aa" stroke-width="1.2" stroke-dasharray="5 4"/>')

ROWS = [
    ("Generator · T2 · 2×2×3", (2, 2, 3), [("A · turbine", gen_turbine, "seals fully"), ("B · engine block", gen_block, "flanks hollow: don't seal"), ("C · reactor drum", gen_drum, "seals fully")]),
    ("Life Support · T2 · 2×3×2", (2, 3, 2), [("A · scrubber stack", ls_scrubber, "seals fully"), ("B · fan and tanks", ls_fan, "seals fully"), ("C · louvred vent", ls_vent, "front hollow: doesn't seal")]),
    ("Capacitor · T2 · 3×3×2", (3, 3, 2), [("A · cell rack", cap_rack, "seals fully"), ("B · coil bank", cap_coils, "seals fully"), ("C · plate stack", cap_plates, "seals fully")]),
    ("Solar panel · T1 · 2×1×3 · lies flat", (2, 1, 3), [("a 15 cm panel on the floor of its cell", solar_flat, "seals nothing")]),
]

def card(title, dims, fn, note):
    W, H, D = dims
    w = (W + D) * C30 * K + 190; h = (max(H, 1.9) + (W + D) * S30) * K + 80
    ox = D * C30 * K + 30; oy = max(H, 1.9) * K + 50
    s = Iso(W, H, D, ox, oy)
    fn(s)
    gx, gy = s.P(W + 1.3, 0, 0.2)
    svg = f'<svg width="{w:.0f}" height="{h:.0f}" xmlns="http://www.w3.org/2000/svg" font-family="Segoe UI, sans-serif">'
    svg += f'<text x="10" y="20" font-size="13" font-weight="bold" fill="{INK}">{title}</text>'
    svg += f'<text x="10" y="36" font-size="11" fill="#6b7280">{note}</text>'
    svg += s.svg_parts() + figure(gx, gy) + "</svg>"
    return svg

def page():
    out = ['<html><head><meta charset="utf-8"><title>Device looks options</title><style>body{background:#f6f7f9;font-family:Segoe UI,sans-serif;margin:22px;color:#2a2e36}'
           'h2{font-size:17px;margin:20px 0 6px}.row{display:flex;gap:14px;flex-wrap:wrap}.card{background:#fff;border:1px solid #dde1e7}</style></head><body>'
           '<h1 style="font-size:21px;margin:0">Device looks · options · 1 m blocks · beside a 1.8 m figure</h1>']
    for title, dims, opts in ROWS:
        out.append(f'<h2>{title}</h2><div class="row">')
        for name, fn, note in opts: out.append(f'<div class="card">{card(name, dims, fn, note)}</div>')
        out.append('</div>')
    out.append('</body></html>')
    return "".join(out)

if __name__ == "__main__":
    open(sys.argv[1], "w", encoding="utf-8").write(page())
