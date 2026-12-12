"""Generates the greyed ship-weapons sheet (T7.43 step 1) as one HTML page of SVG drawings.
Units are metres; S pixels per metre. Side views: x along the gun, y up."""
import math, sys

S = 40
INK = "#3a3f4a"; BODY = "#b9c0cc"; DARK = "#7d8594"; GLOW = "#e8c44a"; SEAL = "#2e9e5b"; OPEN = "#c0392b"
FRONT = "#e07b1a"; GRID = "#e3e6eb"; BOXC = "#5577aa"; SWEEP = "#c0392b"

class Svg:
    def __init__(self, wm, hm, ox=1.0, oy=None):
        self.wm, self.hm = wm, hm
        self.ox, self.oy = ox, (hm - 0.8 if oy is None else oy)
        self.el = []
    def X(self, x): return (self.ox + x) * S
    def Y(self, y): return (self.oy - y) * S
    def grid(self, x0, x1, y0, y1):
        for i in range(math.floor(x0), math.ceil(x1) + 1):
            self.el.append(f'<line x1="{self.X(i)}" y1="{self.Y(y0)}" x2="{self.X(i)}" y2="{self.Y(y1)}" stroke="{GRID}" stroke-width="1"/>')
        for j in range(math.floor(y0), math.ceil(y1) + 1):
            self.el.append(f'<line x1="{self.X(x0)}" y1="{self.Y(j)}" x2="{self.X(x1)}" y2="{self.Y(j)}" stroke="{GRID}" stroke-width="1"/>')
    def rect(self, x, y, w, h, fill=BODY, stroke=INK, sw=1.2, extra=""):
        self.el.append(f'<rect x="{self.X(x)}" y="{self.Y(y + h)}" width="{w * S}" height="{h * S}" fill="{fill}" stroke="{stroke}" stroke-width="{sw}" {extra}/>')
    def poly(self, pts, fill=BODY, stroke=INK, sw=1.2):
        p = " ".join(f"{self.X(x)},{self.Y(y)}" for x, y in pts)
        self.el.append(f'<polygon points="{p}" fill="{fill}" stroke="{stroke}" stroke-width="{sw}"/>')
    def circle(self, x, y, r, fill=BODY, stroke=INK, sw=1.2, dash=None):
        d = f'stroke-dasharray="{dash}"' if dash else ""
        self.el.append(f'<circle cx="{self.X(x)}" cy="{self.Y(y)}" r="{r * S}" fill="{fill}" stroke="{stroke}" stroke-width="{sw}" {d}/>')
    def line(self, x1, y1, x2, y2, stroke=INK, sw=1.2, dash=None):
        d = f'stroke-dasharray="{dash}"' if dash else ""
        self.el.append(f'<line x1="{self.X(x1)}" y1="{self.Y(y1)}" x2="{self.X(x2)}" y2="{self.Y(y2)}" stroke="{stroke}" stroke-width="{sw}" {d}/>')
    def arc(self, cx, cy, r, a0, a1, stroke=SWEEP, sw=1.2, dash="5 4"):
        x0, y0 = cx + r * math.cos(math.radians(a0)), cy + r * math.sin(math.radians(a0))
        x1, y1 = cx + r * math.cos(math.radians(a1)), cy + r * math.sin(math.radians(a1))
        large = 1 if abs(a1 - a0) > 180 else 0
        self.el.append(f'<path d="M{self.X(x0)},{self.Y(y0)} A{r * S},{r * S} 0 {large} 0 {self.X(x1)},{self.Y(y1)}" fill="none" stroke="{stroke}" stroke-width="{sw}" stroke-dasharray="{dash}"/>')
    def text(self, x, y, s, size=12, anchor="start", fill=INK, weight="normal"):
        self.el.append(f'<text x="{self.X(x)}" y="{self.Y(y)}" font-size="{size}" text-anchor="{anchor}" fill="{fill}" font-weight="{weight}">{s}</text>')
    def box(self, x, y, w, h):
        """The block box: the cells the weapon owns."""
        self.rect(x, y, w, h, fill="none", stroke=BOXC, sw=1.6, extra='stroke-dasharray="6 4"')
    def seal(self, x0, x1, y):
        self.line(x0, y, x1, y, stroke=SEAL, sw=5)
    def front(self, x, y, d=1):
        self.poly([(x + 0.15 * d, y), (x + 0.55 * d, y + 0.2), (x + 0.55 * d, y - 0.2)], fill=FRONT, stroke=FRONT, sw=1) if d < 0 else \
        self.poly([(x + 0.15, y), (x + 0.55, y + 0.2), (x + 0.55, y - 0.2)], fill=FRONT, stroke=FRONT, sw=1)
    def figure(self, x):
        """A 1.8 m person standing at x."""
        self.circle(x, 1.62, 0.12, fill="#9aa1ad", stroke=INK, sw=1)
        self.poly([(x - 0.2, 1.48), (x + 0.2, 1.48), (x + 0.16, 0.85), (x - 0.16, 0.85)], fill="#9aa1ad", stroke=INK, sw=1)
        self.poly([(x - 0.16, 0.85), (x - 0.02, 0.85), (x - 0.04, 0), (x - 0.14, 0)], fill="#9aa1ad", stroke=INK, sw=1)
        self.poly([(x + 0.02, 0.85), (x + 0.16, 0.85), (x + 0.14, 0), (x + 0.04, 0)], fill="#9aa1ad", stroke=INK, sw=1)
        self.line(x + 0.35, 0, x + 0.35, 1.8, stroke=INK, sw=0.8)
        self.text(x + 0.42, 0.9, "1.8 m", 10)
    def svg(self):
        return f'<svg width="{self.wm * S}" height="{self.hm * S}" xmlns="http://www.w3.org/2000/svg" font-family="Segoe UI, sans-serif">' + "".join(self.el) + "</svg>"

# ---------------------------------------------------------------- fixed guns (side view + muzzle view)

def fixed(name, size, emp, draw, front_view, length):
    s = Svg(max(length + 6.2, 9.5), 3.6, oy=2.6)
    s.grid(-0.5, length + 0.5, 0, 2.5)
    s.figure(-0.0 + length + 3.7)
    draw(s)
    s.box(0, 0, length, 1)
    s.front(length, 0.5)
    # muzzle view, to the right of the gun
    mx = length + 1.4
    s.grid(mx, mx + 1, 0, 1)
    front_view(s, mx)
    s.box(mx, 0, 1, 1)
    s.text(mx + 0.5, -0.45, "muzzle end", 10, "middle")
    s.text(0, 2.25, f"<tspan font-weight='bold'>{name}</tspan>  {size}", 14)
    s.text(0, 1.75, emp, 10, fill="#6b7280")
    return s.svg()

def gatling(s):
    s.rect(0, 0, 2, 1)                                   # receiver, a whole closed block pair
    s.rect(0.25, 0.3, 1.1, 0.4, fill=DARK)               # inlaid feed hatch
    s.rect(2, 0.1, 0.15, 0.8, fill=DARK)                 # collar
    s.rect(2.15, 0.2, 1.7, 0.6)                          # barrel cluster
    for y in (0.3, 0.42, 0.58, 0.7): s.line(2.15, y, 3.85, y, stroke=DARK, sw=1)
    s.rect(3.85, 0.15, 0.15, 0.7, fill=DARK)             # muzzle ring
    s.seal(0, 2, 0)
def gatling_f(s, mx):
    s.circle(mx + 0.5, 0.5, 0.35, fill=DARK)
    for i in range(6):
        a = math.radians(60 * i); s.circle(mx + 0.5 + 0.2 * math.cos(a), 0.5 + 0.2 * math.sin(a), 0.07, fill="#2b2f36")

def cannon(s):
    s.rect(0, 0, 3, 1)
    for x in (0.6, 1.2, 1.8, 2.4): s.rect(x, 0.05, 0.12, 0.9, fill=DARK)   # coil rings, inlaid
    s.rect(3, 0.33, 2.6, 0.34)
    s.rect(4.4, 0.25, 0.18, 0.5, fill=DARK)              # mid support
    s.rect(5.6, 0.22, 0.4, 0.56, fill=DARK)              # muzzle brake
    s.seal(0, 3, 0)
def cannon_f(s, mx):
    s.rect(mx + 0.22, 0.22, 0.56, 0.56, fill=DARK); s.circle(mx + 0.5, 0.5, 0.12, fill="#2b2f36")

def rockets(s):
    s.rect(0, 0.05, 3, 0.9)
    for x in (0.3, 0.7): s.rect(x, 0.2, 0.2, 0.6, fill=DARK)               # rear vents
    s.line(1.2, 0.05, 1.2, 0.95, stroke=DARK); s.line(2.2, 0.05, 2.2, 0.95, stroke=DARK)
    s.seal(0, 3, 0.05)
def rockets_f(s, mx):
    s.rect(mx + 0.05, 0.05, 0.9, 0.9)
    for cx in (0.3, 0.7):
        for cy in (0.3, 0.7): s.circle(mx + cx, cy, 0.16, fill="#2b2f36")

def laser(s):
    s.rect(0, 0, 2.2, 1)
    s.rect(0.3, 0.6, 1.4, 0.25, fill=DARK)
    s.rect(2.2, 0.15, 0.7, 0.7); s.rect(2.9, 0.22, 0.5, 0.56); s.rect(3.4, 0.28, 0.35, 0.44)
    for x in (2.35, 2.55, 2.75): s.rect(x, 0.12, 0.06, 0.76, fill=DARK)    # cooling ribs, within the section
    s.rect(3.75, 0.3, 0.25, 0.4, fill=GLOW)
    s.seal(0, 2.2, 0)
def laser_f(s, mx):
    s.circle(mx + 0.5, 0.5, 0.35); s.circle(mx + 0.5, 0.5, 0.2, fill=GLOW)

def salvage(s):
    s.rect(0, 0, 2, 1)
    s.rect(0.3, 0.3, 1.2, 0.4, fill=DARK)
    s.poly([(2, 0.62), (4, 0.82), (4, 0.95), (2, 0.95)])                  # upper prong
    s.poly([(2, 0.38), (4, 0.18), (4, 0.05), (2, 0.05)])                  # lower prong
    s.rect(2, 0.4, 0.45, 0.2, fill=DARK); s.rect(2.45, 0.43, 0.12, 0.14, fill=GLOW)
    s.line(2.57, 0.5, 4, 0.5, stroke=GLOW, sw=2, dash="4 3")
    s.seal(0, 2, 0)
def salvage_f(s, mx):
    s.rect(mx + 0.05, 0.05, 0.9, 0.13); s.rect(mx + 0.05, 0.82, 0.9, 0.13); s.circle(mx + 0.5, 0.5, 0.1, fill=GLOW)

# ---------------------------------------------------------------- turrets (side view, option A in box / option B past box)

def turret(name, w, opt, spec):
    """spec: base_h, head (x0,x1,y0,y1 relative to centre), pivot_y, barrels [(dy, thickness)], length per option, box height per option."""
    L = spec["L"][opt]; H = spec["H"][opt]
    reach = max(0, L - w / 2)
    wm = max(w + 2 * reach + 4.2, 10.5)
    s = Svg(wm, max(H, spec["pivot"] + L * 0.9) + 2.4, ox=1.0 + reach, oy=max(H, spec["pivot"] + L * 0.9) + 1.0)
    s.grid(-reach - 0.4, w + reach + 0.4, 0, max(H, spec["pivot"] + L) + 0.2)
    c = w / 2
    bh = spec["base"]
    s.rect(0, 0, w, bh * 0.45, fill=DARK)                                   # mount plate, the full footprint
    s.rect(c - spec["ring"] / 2, bh * 0.45, spec["ring"], bh * 0.55)         # turning ring
    hx0, hx1, hy0, hy1 = spec["head"]
    s.rect(c + hx0, hy0, hx1 - hx0, hy1 - hy0)                              # head
    py = spec["pivot"]
    for dy, t in spec["barrels"]:
        s.rect(c + hx1 - 0.05, py + dy - t / 2, L - hx1 + 0.05, t)
        s.rect(c + L - 0.18, py + dy - t / 2 - 0.04, 0.18, t + 0.08, fill=DARK)
    if spec.get("dome"):
        dx, dy0, r = spec["dome"]; s.circle(c + dx, dy0, r)
    # the sweep: where the barrel tips can reach
    s.arc(c, py, L, -10, 90); s.arc(c, py, L, 90, 190)
    s.box(0, 0, w, H)
    s.seal(0, w, 0)
    s.front(c + L, py)
    s.figure(w + reach + 1.8)
    label = {"A": "A · all inside the box", "B": "B · barrels sweep past the box", "C": "C · retracts into the box"}[opt]
    s.text(-reach, max(H, py + L * 0.9) + 0.6, f"<tspan font-weight='bold'>{name}</tspan>  {w}×{w}×{H} · {label}", 13)
    return s.svg()

def turret_plan(name, w, L, opt):
    reach = max(0, L - w / 2)
    s = Svg(w + 2 * reach + 2, w + 2 * reach + 1.8, ox=1.0 + reach, oy=w + reach + 0.6)
    s.grid(-reach, w + reach, -reach, w + reach)
    c = w / 2
    s.rect(0, 0, w, w, fill=DARK)
    s.circle(c, c, w * 0.42)
    s.rect(c + 0.1, c - 0.18, L - 0.1, 0.36)
    s.circle(c, c, L, fill="none", stroke=SWEEP, sw=1.4, dash="5 4")
    s.box(0, 0, w, w)
    s.text(-reach, w + reach + 0.25, f"plan · {name} {opt}", 11)
    return s.svg()

TURRETS = {
    # name: footprint, spec
    "Minigun turret": (3, dict(base=0.5, ring=2.4, head=(-0.7, 0.6, 0.5, 1.45), pivot=1.0, barrels=[(0.15, 0.16), (-0.15, 0.16)],
                               L={"A": 1.45, "B": 2.3}, H={"A": 3, "B": 2})),
    "Flak turret": (3, dict(base=0.5, ring=2.4, head=(-0.9, 0.7, 0.5, 1.6), pivot=1.05, barrels=[(0.2, 0.22), (-0.2, 0.22)],
                            L={"A": 1.45, "B": 2.6}, H={"A": 3, "B": 2})),
    "Point defence": (2, dict(base=0.4, ring=1.6, head=(-0.45, 0.45, 0.4, 1.5), pivot=0.75, barrels=[(0, 0.3)], dome=(0, 1.85, 0.45),
                              L={"A": 0.95, "B": 1.4}, H={"A": 3, "B": 3})),
    "Rocket turret": (3, dict(base=0.5, ring=2.4, head=(-0.75, 0.75, 0.5, 1.8), pivot=1.15, barrels=[(0.25, 0.4), (-0.25, 0.4)],
                              L={"A": 1.1, "B": 1.1}, H={"A": 3, "B": 2})),
    "Mining and salvage turret": (3, dict(base=0.5, ring=2.4, head=(-0.7, 0.6, 0.5, 1.5), pivot=1.0, barrels=[(0, 0.34)],
                                          L={"A": 1.45, "B": 1.9}, H={"A": 3, "B": 2})),
    "Plasma heavy turret": (4, dict(base=0.6, ring=3.4, head=(-1.2, 0.9, 0.6, 2.0), pivot=1.3, barrels=[(0, 0.45)],
                                    L={"A": 1.95, "B": 3.6}, H={"A": 4, "B": 2})),
    "Artillery heavy turret": (5, dict(base=0.7, ring=4.2, head=(-1.6, 1.2, 0.7, 2.4), pivot=1.55, barrels=[(0.3, 0.38), (-0.3, 0.38)],
                                       L={"A": 2.45, "B": 5.5}, H={"A": 5, "B": 3})),
}

def arcs_diagram():
    s = Svg(16, 6.4, oy=5.0)
    s.grid(-0.5, 14.5, -1, 4.5)
    s.rect(-0.5, -1, 15, 1, fill=BODY)                                      # hull deck
    s.rect(9, 0, 3, 3, fill=BODY)                                           # a superstructure block behind
    c, py, L = 4.5, 1.0, 2.3
    s.rect(3, 0, 3, 0.25, fill=DARK); s.rect(3.3, 0.25, 2.4, 0.3); s.rect(3.8, 0.5, 1.3, 0.95)
    s.poly([(c, py), (9, 3), (9, 0)], fill="#f2c4bd", stroke="none", sw=0)
    s.line(c, py, 9, 3, stroke=OPEN, sw=1.4, dash="6 4"); s.line(c, py, 9, 0, stroke=OPEN, sw=1.4, dash="6 4")
    s.rect(9, 0, 3, 3, fill=BODY)
    s.rect(-0.5, -1, 15, 1, fill=BODY)
    a_hi = math.degrees(math.atan2(3 - py, 9 - c))
    s.arc(c, py, 2.6, a_hi, 180, stroke=SEAL, sw=1.6, dash="6 4")
    s.text(0.2, 3.3, "clear arc: tracks and fires", 11, fill=SEAL)
    s.text(8.4, 3.75, "blocked by its own hull: never tracks or fires into it", 11, fill=OPEN)
    s.text(-0.3, 4.6, "<tspan font-weight='bold'>Arcs of fire</tspan>  side view, turret on a deck with a superstructure behind", 13)
    return s.svg()

def page():
    parts = ['<html><head><meta charset="utf-8"><title>Ship guns and turrets, greyed sheet (T7.43)</title>'
             '<style>body{background:#f6f7f9;color:#3a3f4a;font-family:Segoe UI,sans-serif;margin:24px}'
             'h2{margin:28px 0 6px;font-size:18px}.row{display:flex;flex-wrap:wrap;gap:18px;align-items:flex-end}'
             '.card{background:#fff;border:1px solid #dde1e7;padding:8px}.legend span{display:inline-block;margin-right:18px;font-size:13px}'
             '.sw{display:inline-block;width:26px;height:6px;vertical-align:middle;margin-right:6px}</style></head><body>']
    parts.append('<h1 style="font-size:22px">Ship guns and turrets · greyed sheet · 1 m grid</h1>')
    parts.append(f'<div class="legend"><span><i class="sw" style="background:{SEAL}"></i>mount face, the only face that seals</span>'
                 f'<span><i class="sw" style="border-top:2px dashed {BOXC};height:0"></i>block box</span>'
                 f'<span><i class="sw" style="background:{FRONT}"></i>front</span>'
                 f'<span><i class="sw" style="border-top:2px dashed {SWEEP};height:0"></i>barrel sweep</span></div>')
    parts.append('<h2>Fixed guns · fired by the pilot, fire where the vessel points</h2><div class="row">')
    for args in [("Gatling", "1×1×4", "Empyrion SV gatling 1×4×1 small blocks, 365 kg", gatling, gatling_f, 4),
                 ("Cannon", "1×1×6", "Empyrion SV rail gun 1×6×1, 1,896 kg", cannon, cannon_f, 6),
                 ("Rocket launcher", "1×1×3", "Empyrion SV rocket launcher 1×3×1, 521 kg", rockets, rockets_f, 3),
                 ("Laser", "1×1×4", "Empyrion SV pulse laser 1×4×1, 1,645 kg", laser, laser_f, 4),
                 ("Salvage laser", "1×1×4", "Empyrion multi-tool, as a fixed gun", salvage, salvage_f, 4)]:
        parts.append(f'<div class="card">{fixed(*args)}</div>')
    parts.append('</div>')
    parts.append('<h2>Turrets and heavy turrets · the owner\'s choice: A (all inside the box) or B (barrels sweep past it)</h2>')
    for name, (w, spec) in TURRETS.items():
        parts.append('<div class="row">')
        for opt in ("A", "B"):
            parts.append(f'<div class="card">{turret(name, w, opt, spec)}</div>')
        parts.append(f'<div class="card">{turret_plan(name, w, spec["L"]["B"], "B")}</div>')
        parts.append('</div>')
    parts.append(f'<h2>Arcs of fire</h2><div class="row"><div class="card">{arcs_diagram()}</div></div>')
    parts.append("""<h2>Option C · Empyrion's own answer</h2><div class="card" style="max-width:900px;font-size:13px">
Retracts into its box: stowed, the turret sits inside a box like A (Empyrion's retractable turrets fold into 3×2×3 and 5×4×5);
deployed, it rises and swings long barrels like B, and only deploys while the sweep above it is clear.</div>""")
    parts.append("""<h2>Faces, seals, styles</h2><div class="card" style="max-width:900px;font-size:13px;line-height:1.6">
Mount face: fixed guns, the underside of the receiver; turrets, the underside of the base plate. It is the only face that seals.<br>
Front: the muzzle end or the turret's zero bearing. No display on any weapon face.<br>
Arcs: a turret never tracks or fires into its own structure; the build preview shades its clear arc. A fixed gun's line of fire ahead is checked clear of its own blocks.<br>
Tile table: three pages, FIXED GUNS · TURRETS · HEAVY TURRETS; one tile per weapon, its first style today's look, maker styles later as data rows.</div>""")
    parts.append('</body></html>')
    return "".join(parts)

if __name__ == "__main__":
    open(sys.argv[1], "w", encoding="utf-8").write(page())
