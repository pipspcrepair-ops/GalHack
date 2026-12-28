"""The game's block shapes as convex solids, read from this tree's own shapes.json: which sides of its cell a shape reaches, how much of the cell it
fills, and whether a point is in it. For the rooms' shapes that form.py's eight corners can't hold (halves, pipes, beams, trusses).

Points are about the cell's middle, in the block's own frame. A turned shape is `piece @ R.T` for the turn's matrix R (export.TURNS).
"""
import itertools, math
import numpy as np
from scipy.spatial import ConvexHull

SIDE = {'+x': (1, 0, 0), '-x': (-1, 0, 0), '+y': (0, 1, 0), '-y': (0, -1, 0), '+z': (0, 0, 1), '-z': (0, 0, -1)}


def outline(P):
    """A profile's points: its corners, arcs, eased lines and rectangles (ShapeData.cs)."""
    o = []
    for e in P:
        if isinstance(e, list): o.append(e)
        elif 'arc' in e:
            a = e['arc']; o += [[a[0] + a[2] * math.cos(math.radians(a[4] + (a[5] - a[4]) * i / a[6])), a[1] + a[3] * math.sin(math.radians(a[4] + (a[5] - a[4]) * i / a[6]))] for i in range(a[6] + 1)]
        elif 'line' in e: a = e['line']; o += [[a[0] + (a[2] - a[0]) * i / a[4], a[1] + (a[3] - a[1]) * i / a[4]] for i in range(a[4] + 1)]
        elif 'rect' in e: a = e['rect']; o += [[a[0], a[1]], [a[2], a[1]], [a[2], a[3]], [a[0], a[3]]]
        else: raise SystemExit(f'shapes.json: a profile piece this file does not know: {e}')
    return o


def rounded(P):
    """A profile that is bulged in: not convex."""
    n = len(P); s = sum(P[i][0] * P[(i + 1) % n][1] - P[(i + 1) % n][0] * P[i][1] for i in range(n)); Q = P if s > 0 else P[::-1]
    return any((Q[(i + 1) % n][0] - Q[i][0]) * (Q[(i + 2) % n][1] - Q[(i + 1) % n][1]) - (Q[(i + 1) % n][1] - Q[i][1]) * (Q[(i + 2) % n][0] - Q[(i + 1) % n][0]) < -1e-9 for i in range(n))


def pieces(part):
    """One part of a shape as the corner points of convex pieces."""
    if 'box' in part: a = part['box']; return [np.array([[a[i], a[j], a[k]] for i in (0, 3) for j in (1, 4) for k in (2, 5)], float)]
    if 'prism' in part:
        p = part['prism']; a, b = p.get('from', -.5), p.get('to', .5); P = outline(p['profile']); E = outline(p['end']) if 'end' in p else P
        m = {'x': lambda u, v, t: [t, v, u], 'y': lambda u, v, t: [u, t, v], 'z': lambda u, v, t: [u, v, t]}[p['along']]
        if 'end' not in p and rounded(P): return [np.array([m(*q, t) for q in (P[0], P[i], P[i + 1]) for t in (a, b)]) for i in range(1, len(P) - 1)]      # a cove: a fan about its corner
        return [np.array([m(*q, a) for q in P] + [m(*q, b) for q in E])]
    if 'hull' in part:
        h = part['hull']; o = [list(q) for q in h.get('points', [])]
        for a in h.get('arcs', []):
            for i in range(a['n'] + 1): t = math.radians(a['deg'][0] + (a['deg'][1] - a['deg'][0]) * i / a['n']); o.append([a['c'][k] + a['u'][k] * math.cos(t) + a['v'][k] * math.sin(t) for k in range(3)])
        for e in h.get('ellipsoids', []):                                     # a ball's skin, by its rings and meridians
            for i, j in itertools.product(range(e['n'][0] + 1), range(e['n'][1] + 1)):
                la = math.radians(e['lat'][0] + (e['lat'][1] - e['lat'][0]) * i / e['n'][0]); lo = math.radians(e['lon'][0] + (e['lon'][1] - e['lon'][0]) * j / e['n'][1])
                o.append([e['c'][0] + e['r'][0] * math.cos(la) * math.cos(lo), e['c'][1] + e['r'][1] * math.sin(la), e['c'][2] + e['r'][2] * math.cos(la) * math.sin(lo)])
        return [np.array(o, float)]
    if 'sweep' in part:                                                       # a bent pipe: a straight piece a step
        h = part['sweep']; c = np.array(h['c'], float); ax = np.eye(3)['xyz'.index(h['axis'])]; a0 = np.array(h['start'], float); b0 = np.cross(ax, a0)
        def ring(i):
            t = math.radians(h['deg'][0] + (h['deg'][1] - h['deg'][0]) * i / h['steps']); u = a0 * math.cos(t) + b0 * math.sin(t)
            return [c + u * (h['R'] + h['r'] * math.cos(2 * math.pi * j / h['n'])) + ax * h['r'] * math.sin(2 * math.pi * j / h['n']) for j in range(h['n'])]
        return [np.array(ring(i) + ring(i + 1)) for i in range(h['steps'])]
    raise SystemExit(f'shapes.json: a part this file does not know: {sorted(part)}')


class Solids:
    def __init__(self, data):
        """data: shapes.json as loaded."""
        self.parts = {s['id']: s['parts'] for f in data['families'] for s in f['shapes']}; self.kept = {}

    def of(self, shape):
        """[(points, planes n.x <= d)] of a shape's convex pieces."""
        if shape not in self.kept:
            o = []
            for part in self.parts[shape or 'cube']:
                for P in pieces(part): P = np.unique(np.round(P, 6), axis=0); o.append((P, np.unique(np.round(ConvexHull(P).equations, 6), axis=0)))
            self.kept[shape] = o
        return self.kept[shape]

    def turned(self, shape, R):
        """The same, turned by R, as planes (a, b, c, d): inside is a x + b y + c z + d <= 0."""
        return [np.c_[e[:, :3] @ R.T, e[:, 3]] for _, e in self.of(shape)]

    def holds(self, shape, p):
        """Whether points (n, 3) are in the shape."""
        ok = np.zeros(len(p), bool)
        for _, e in self.of(shape): ok |= (p @ e[:, :3].T + e[:, 3] <= 1e-9).all(1)
        return ok

    def sides(self, shape):
        """The sides of its cell the shape has any area on (Shapes.cs: Partial or Full)."""
        out = set()
        for P, _ in self.of(shape):
            for n, v in SIDE.items():
                q = P[np.abs(P @ np.array(v) - .5) < 1e-4]
                if len(q) >= 3 and np.linalg.matrix_rank(q[1:] - q[0], tol=1e-4) >= 2: out.add(n)
        return out

    def wears(self, shape, R):
        """The sides a turned shape's faces take their paint and their covering by (Shapes.cs, HasSide), each with the ways those faces look: {side: [(normal, on that side of its cell)]}. A face lying on a side of
        the cell is that side's; any other is the side it looks to most, up or down first, then along z (Dirs.Closest)."""
        out = {}
        for i, (P, E) in enumerate(self.of(shape)):
            for *n, d in E:
                q = P[np.abs(P @ np.array(n) + d) < 1e-4].mean(0)
                if any((e[:, :3] @ (q + np.array(n) * .01) + e[:, 3] < 1e-6).all() for j, (_, e) in enumerate(self.of(shape)) if j != i): continue        # (inside another of its parts)
                m = R @ np.array(n); edge = abs(d + .5) < 1e-4 and max(abs(m)) > 1 - 1e-4; x, y, z = abs(m)
                k = 1 if y >= x - 1e-3 and y >= z - 1e-3 else 2 if z >= x - 1e-3 else 0
                out.setdefault(('-' if m[k] < 0 else '+') + 'xyz'[k], []).append((m, edge))
        return out

    def volume(self, shape, n=1 << 17):
        """How much of its cell it fills, which is how the game weighs it: by n points spread evenly (its pieces may lie in each other)."""
        if (shape, n) not in self.kept: i = np.arange(n)[:, None] + .5; self.kept[shape, n] = round(float(self.holds(shape, i * np.array([.8191725134, .6710436067, .5497004779]) % 1 - .5).mean()), 4)
        return self.kept[shape, n]
