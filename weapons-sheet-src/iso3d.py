"""A tiny isometric renderer for greyed device sheets: convex pieces (boxes, frustums) with face decals,
back-face culled, pieces painted back to front, shaded by normal. Units are metres; y is up; the eye looks along -(1,1,1)."""
import math

K = 46
C30, S30 = math.cos(math.radians(30)), math.sin(math.radians(30))
INK = "#262a31"
L = (0.25, 1.0, 0.55); _ln = math.sqrt(sum(c * c for c in L)); L = tuple(c / _ln for c in L)

def mix(hexc, f):
    r, g, b = int(hexc[1:3], 16), int(hexc[3:5], 16), int(hexc[5:7], 16)
    return "#%02x%02x%02x" % tuple(max(0, min(255, int(c * f))) for c in (r, g, b))

def sub(a, b): return (a[0] - b[0], a[1] - b[1], a[2] - b[2])
def cross(a, b): return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])
def norm(a):
    n = math.sqrt(sum(c * c for c in a)) or 1; return (a[0] / n, a[1] / n, a[2] / n)

class Piece:
    def __init__(self): self.faces, self.decals = [], []
    def centroid(self):
        pts = [p for f in self.faces for p in f[0]]
        return tuple(sum(p[i] for p in pts) / len(pts) for i in range(3))

class Scene:
    def __init__(self): self.pieces = []
    # -- primitives
    def box(self, x0, y0, z0, x1, y1, z1, col, decals=None, glow=False):
        pc = Piece()
        v = lambda x, y, z: (x, y, z)
        F = {"+x": [v(x1, y0, z0), v(x1, y1, z0), v(x1, y1, z1), v(x1, y0, z1)],
             "-x": [v(x0, y0, z1), v(x0, y1, z1), v(x0, y1, z0), v(x0, y0, z0)],
             "+y": [v(x0, y1, z0), v(x0, y1, z1), v(x1, y1, z1), v(x1, y1, z0)],
             "-y": [v(x0, y0, z0), v(x1, y0, z0), v(x1, y0, z1), v(x0, y0, z1)],
             "+z": [v(x0, y0, z1), v(x1, y0, z1), v(x1, y1, z1), v(x0, y1, z1)],
             "-z": [v(x1, y0, z0), v(x0, y0, z0), v(x0, y1, z0), v(x1, y1, z0)]}
        for name, pts in F.items(): pc.faces.append((pts, col, glow))
        self.pieces.append(pc)
        self._box = (x0, y0, z0, x1, y1, z1)
        self._last = pc
        for d in decals or []: self.decal(*d)
        return pc
    def decal(self, face, shape, coords, col, glow=False):
        """Draw on the last box's face. face-local (u, v) in metres from the face's lower-left as seen from outside.
        shape: 'rect' (u0, v0, u1, v1) or 'disc' (cu, cv, r) or 'poly' [(u, v), ...]."""
        x0, y0, z0, x1, y1, z1 = self._box; e = 0.004
        M = {"+z": lambda u, v: (x0 + u, y0 + v, z1 + e), "+x": lambda u, v: (x1 + e, y0 + v, z1 - u),
             "+y": lambda u, v: (x0 + u, y1 + e, z1 - v), "-z": lambda u, v: (x1 - u, y0 + v, z0 - e),
             "-x": lambda u, v: (x0 - e, y0 + v, z0 + u), "-y": lambda u, v: (x0 + u, y0 - e, z0 + v)}[face]
        if shape == "rect":
            u0, v0, u1, v1 = coords; pts = [M(u0, v0), M(u1, v0), M(u1, v1), M(u0, v1)]
        elif shape == "disc":
            cu, cv, r = coords; pts = [M(cu + r * math.cos(t * math.pi / 14), cv + r * math.sin(t * math.pi / 14)) for t in range(28)]
        else:
            pts = [M(u, v) for u, v in coords]
        self._last.decals.append((pts, col, glow))
    def frustum(self, axis, c, r0, r1, t0, t1, col, n=24, glow_cap=None, open_end=False, caps=True):
        """A round piece along axis ('x', 'y' or 'z') centred at c (the other two coords), radius r0 at t0 to r1 at t1."""
        pc = Piece()
        def P(t, a, b):
            if axis == "x": return (t, c[0] + a, c[1] + b)
            if axis == "y": return (c[0] + a, t, c[1] + b)
            return (c[0] + a, c[1] + b, t)
        ring = lambda t, r: [P(t, r * math.cos(2 * math.pi * i / n), r * math.sin(2 * math.pi * i / n)) for i in range(n)]
        A, B = ring(t0, r0), ring(t1, r1)
        for i in range(n):
            j = (i + 1) % n; pc.faces.append(([A[i], A[j], B[j], B[i]], col, False))
        if caps:
            pc.faces.append((A[::-1], col, False))
            pc.faces.append((B, glow_cap or col, bool(glow_cap)))
        # fix winding: make every face's normal point away from the piece centre
        cen = pc.centroid()
        fixed = []
        for pts, cl, gl in pc.faces:
            nrm = cross(sub(pts[1], pts[0]), sub(pts[2], pts[0]))
            mid = tuple(sum(p[i] for p in pts) / len(pts) for i in range(3))
            if sum(nrm[i] * (mid[i] - cen[i]) for i in range(3)) < 0: pts = pts[::-1]
            fixed.append((pts, cl, gl))
        pc.faces = fixed
        self.pieces.append(pc); self._last = pc
        return pc
    # -- output
    def svg(self, ox, oy):
        P = lambda p: (ox + (p[0] - p[2]) * C30 * K, oy - p[1] * K + (p[0] + p[2]) * S30 * K)
        out = []
        for pc in sorted(self.pieces, key=lambda q: sum(q.centroid())):
            polys = []
            for pts, col, glow in pc.faces:
                nrm = norm(cross(sub(pts[1], pts[0]), sub(pts[2], pts[0])))
                if nrm[0] + nrm[1] + nrm[2] <= 1e-6: continue
                depth = sum(sum(p) for p in pts) / len(pts)
                f = 1.0 if glow else 0.58 + 0.5 * max(0.0, sum(nrm[i] * L[i] for i in range(3)))
                polys.append((depth, pts, mix(col, f)))
            polys.sort(key=lambda q: q[0])
            for _, pts, fill in polys:
                out.append('<polygon points="' + " ".join("%.1f,%.1f" % P(p) for p in pts) + f'" fill="{fill}" stroke="{INK}" stroke-width="0.7" stroke-linejoin="round"/>')
            for pts, col, glow in pc.decals:
                nrm = norm(cross(sub(pts[1], pts[0]), sub(pts[2], pts[0])))
                if nrm[0] + nrm[1] + nrm[2] <= 1e-6: continue
                f = 1.0 if glow else 0.58 + 0.5 * max(0.0, sum(nrm[i] * L[i] for i in range(3)))
                out.append('<polygon points="' + " ".join("%.1f,%.1f" % P(p) for p in pts) + f'" fill="{mix(col, f)}" stroke="{INK}" stroke-width="0.5" stroke-linejoin="round"/>')
        return "".join(out), P

def bounds(scene):
    pts = [p for pc in scene.pieces for f in pc.faces for p in f[0]]
    xs = [(p[0] - p[2]) * C30 * K for p in pts]; ys = [-p[1] * K + (p[0] + p[2]) * S30 * K for p in pts]
    return min(xs), max(xs), min(ys), max(ys)

def figure_svg(P, at):
    gx, gy = P(at)
    k = K
    return (f'<circle cx="{gx:.1f}" cy="{gy - 1.62 * k:.1f}" r="{0.12 * k:.1f}" fill="#9aa1ad" stroke="{INK}"/>'
            f'<rect x="{gx - 0.18 * k:.1f}" y="{gy - 1.48 * k:.1f}" width="{0.36 * k:.1f}" height="{0.64 * k:.1f}" fill="#9aa1ad" stroke="{INK}"/>'
            f'<rect x="{gx - 0.15 * k:.1f}" y="{gy - 0.85 * k:.1f}" width="{0.12 * k:.1f}" height="{0.85 * k:.1f}" fill="#9aa1ad" stroke="{INK}"/>'
            f'<rect x="{gx + 0.03 * k:.1f}" y="{gy - 0.85 * k:.1f}" width="{0.12 * k:.1f}" height="{0.85 * k:.1f}" fill="#9aa1ad" stroke="{INK}"/>')

def box_outline(P, W, H, D):
    edges = [((0, H, 0), (W, H, 0)), ((W, H, 0), (W, H, D)), ((W, H, D), (0, H, D)), ((0, H, D), (0, H, 0)),
             ((W, 0, D), (W, H, D)), ((0, 0, D), (0, H, D)), ((W, 0, 0), (W, H, 0)), ((W, 0, D), (0, 0, D)), ((W, 0, 0), (W, 0, D))]
    s = ""
    for a, b in edges:
        A, B = P(a), P(b); s += f'<line x1="{A[0]:.1f}" y1="{A[1]:.1f}" x2="{B[0]:.1f}" y2="{B[1]:.1f}" stroke="#5577aa" stroke-width="1" stroke-dasharray="5 4"/>'
    return s

def card(title, note, dims, build, size_label=""):
    W, H, D = dims
    sc = Scene(); build(sc, W, H, D)
    # frame the device's whole box plus the figure
    corner = Scene(); corner.box(0, 0, 0, W, max(H, 1.9), D, "#000000"); corner.box(W + 0.6, 0, 0, W + 1.4, 1.9, 0.4, "#000000")
    x0, x1, y0, y1 = bounds(corner)
    wpx, hpx = x1 - x0 + 40, y1 - y0 + 74
    body, P = sc.svg(20 - x0, 56 - y0)
    s = f'<svg width="{wpx:.0f}" height="{hpx:.0f}" xmlns="http://www.w3.org/2000/svg" font-family="Segoe UI, sans-serif">'
    s += f'<text x="10" y="19" font-size="13" font-weight="bold" fill="{INK}">{title}</text>'
    s += f'<text x="10" y="35" font-size="11" fill="#6b7280">{note}</text>'
    s += box_outline(P, W, H, D) + body + figure_svg(P, (W + 1.0, 0, 0.2)) + "</svg>"
    return s
