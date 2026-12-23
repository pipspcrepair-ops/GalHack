"""What dresses the frigate's rooms (T7.39): every piece, where it stands and why, added to the drawn ship by export.py.

Style "A with D's warmth" (docs-staging/research/starship-interiors.md, section 8, the owner's pick): one focus a room, furniture that grows
from the walls, ribs and frames, pipes that run from machine to machine, warm light where people live. Only pieces the game has. Nothing here
is plated: bare base block. The approved colours, floor lines, signs and cabin numbers stay, and place() refuses a piece that covers one.

Cells are the model's: x port- starboard+, y up, z from the stern to the bow. A piece's place is its box's low corner.
  F  a living fitting or device, by the way it faces      S  a thin structural shape, by the space it fills      D  a decoration piece
"""
import itertools
import numpy as np

W = {'x+': (1, 0, 0), 'x-': (-1, 0, 0), 'y+': (0, 1, 0), 'y-': (0, -1, 0), 'z+': (0, 0, 1), 'z-': (0, 0, -1)}
WARM = 'ffcf8f'                                                             # the mess's and the cabins' lamps: warmer than the lamp's own ffe2b0
K = 12
VOL = {'half-wall': .5, 'quarter-post': .25, 'slope-2-low': .25, 'slope-narrow': .25, 'pipe': .1913, 'pipe-elbow': .149, 'pipe-flange': .2924}      # how much of a block each fills, which is how the game weighs it
AT = (np.array(list(itertools.product(range(K), repeat=3))) + .5) / K - .5   # points through a block


class Room:
    def __init__(self, name): self.name, self.fit, self.shape, self.deco, self.light, self.gone, self.view = name, [], [], [], [], [], []

    # ---- pieces
    def F(self, id_, x, y, z, face=None, coat=None, style=''): self.fit.append(dict(id=id_, at=(x, y, z), face=face, coat=coat, style=style))
    def D(self, id_, x, y, z, on='y+', front='z+', coat=None): self.deco.append(dict(id=id_, at=(x, y, z), on=on, front=front, coat=coat))
    def S(self, shape, c, coat, fills=None, ends=None): self.shape.append(dict(form=shape, c=tuple(c), coat=coat, fills=fills, ends=ends))
    def lamp(self, c, glow=None, level=None, new=False, on=None): self.light.append(dict(c=tuple(c), glow=glow, level=level, new=new, on=on))      # on: a small caged one on a wall, by the way it faces

    def swap(self, old, x, y, z): self.gone.append((old, (x, y, z)))        # a drawn piece another takes the place of

    def see(self, x, y, z, at): self.view.append(((x, y, z), at))             # its picture: the cell a sleeper stands in at its door, and the point looked at

    # ---- structure
    def post(self, x, y0, y1, z, sx, sz, coat):
        """A post half a metre square in a wall's cell: against the wall on side sx, on the sz half."""
        for y in range(y0, y1): self.S('quarter-post', (x, y, z), coat, lambda p: (sx * p[:, 0] > 0) & (sz * p[:, 2] > 0))

    def beam(self, a, lo, hi, u, y, s, coat):
        """A beam half a metre square under a ceiling: along x at z=u, or along z at x=u, on the s half."""
        o = 2 if a == 'x' else 0
        for k in range(lo, hi): self.S('quarter-post', (k, y, u) if a == 'x' else (u, y, k), coat, lambda p: (p[:, 1] > 0) & (s * p[:, o] > 0))

    def rail(self, x, y, lo, hi, sx, coat, ribs):
        """A rail half a metre square along a side wall, at the foot of cell y; where a rib or post meets it, a plate half a metre thick over the whole cell."""
        for z in range(lo, hi):
            if z in ribs: self.S('half-wall', (x, y, z), coat, lambda p: sx * p[:, 0] > 0)
            else: self.S('quarter-post', (x, y, z), coat, lambda p: (p[:, 1] < 0) & (sx * p[:, 0] > 0))

    def knee(self, x, y, z, sx, sz, coat):
        """The slanted corner where a post meets its beam."""
        self.S('slope-narrow', (x, y, z), coat, lambda p: (p[:, 1] + sx * p[:, 0] > 0) & (sz * p[:, 2] > 0))

    def frame(self, x0, x1, y0, y1, z, coat, sz=1, legs=(-1, 1)):
        """A frame across a room: a post on each side in legs, two slanted corners, a beam. x1 and y1 are past the last cell."""
        for s, x in ((-1, x0), (1, x1 - 1)):
            if s in legs: self.post(x, y0, y1 - 1, z, s, sz, coat)
        self.knee(x0, y1 - 1, z, -1, sz, coat); self.knee(x1 - 1, y1 - 1, z, 1, sz, coat); self.beam('x', x0 + 1, x1 - 1, z, y1 - 1, sz, coat)

    def eave(self, cells, way, coat):
        """A low slope along a ceiling's edge: half a metre down at the wall (the way named), nothing a metre out."""
        w = np.array(W[way])
        for c in cells: self.S('slope-2-low', c, coat, lambda p: p[:, 1] > .25 - .5 * (p @ w))

    def pipe(self, path, coat, joint, start, end, bracket=()):
        """A pipe through the cells of a path; start and end are the ways its two ends go on, into a wall or a machine. Its straight ends and its brackets are flanges."""
        path = [tuple(p) for p in path]; n = len(path)
        for i, c in enumerate(path):
            a = W[start] if i == 0 else tuple(np.array(path[i - 1]) - c); b = W[end] if i == n - 1 else tuple(np.array(path[i + 1]) - c)
            if tuple(-v for v in a) != b: self.S('pipe-elbow', c, coat, ends=('open', frozenset((a, b))))
            elif i in (0, n - 1) or c in bracket: self.S('pipe-flange', c, joint, ends=('plate', a if i == 0 else b))
            else: self.S('pipe', c, coat, ends=('open', frozenset((a, b))))


def rooms(LV, box):
    """Every room's dressing. LV holds the approved colours; box(name) a room's inside."""
    plain = lambda c: (tuple(c), tuple(LV.BLACK), LV.NONE)
    RIB, STEEL, AIR, WATER = plain(LV.SLATE), plain(LV.GREY), plain(LV.BONE), plain(LV.TEAL)
    out = []

    # The corridor to the bridge, deck 3. Focus: the bridge's door at its end, framed on the way. The port side works; the starboard side is for walking and the signs.
    r = Room('Corridor'); out.append(r)
    r.frame(6, 9, 13, 16, 31, RIB, legs=(-1,)); r.frame(6, 9, 13, 16, 37, RIB)                                                         # (the starboard floor line runs where the first one's leg would stand)
    r.eave([(6, 15, z) for z in (*range(26, 31), 32, 33, 35, 36, 38)], 'x-', plain(LV.WHITE)); r.eave([(8, 15, z) for z in (*range(32, 37), 38)], 'x+', plain(LV.WHITE))
    r.F('bench', 6, 13, 28, 'x+'); r.F('bench', 6, 13, 29, 'x+'); r.F('planter', 6, 13, 27)                                            # a seat facing the way signs
    r.F('screen', 6, 14, 34, 'x+'); r.F('cabinet', 6, 13, 33, 'x+'); r.F('cabinet', 6, 13, 35, 'x+')                                    # the ship's state, across from the ready room's door
    r.D('junction-box', 6, 14, 32, 'x+'); r.F('bin', 6, 13, 38); r.see(7, 13, 26, (7.5, 14.2, 39))

    # The bridge. Focus: the pilot's chair under its own warm lamp, before the long window. One crew: a gunner at each shoulder, the chart at their backs.
    r = Room('Bridge'); out.append(r)
    r.beam('x', 3, 15, 50, 15, -1, RIB)                                                                                              # from pier to pier beside the front window: the side walls are glass up to there
    r.beam('z', 44, 50, 4, 15, -1, RIB); r.beam('z', 44, 50, 13, 15, 1, RIB)                                                          # and two from the back wall to it, so no beam ends before a side window
    r.D('junction-box', 3, 14, 50, 'x+'); r.D('junction-box', 14, 14, 50, 'z-')                                                        # a breaker panel on each pier beside the front window: nothing over the glass, from the door or the pilot's seat
    for old, x in ((6, 7), (10, 9)): r.swap('seat', old, 13, 48); r.F('command-chair', x, 13, 46, style='b')                        # the gunners at the pilot's shoulders: they aim the turrets from command chairs (DESIGN.md 12); floor behind each
    for x in (11, 12): r.F('console', x, 13, 49, 'z-')                                                                                 # the ship's own controls to starboard; each chair has its console, and one walks round before them
    r.swap('desk-2x1x1', 4, 13, 45); r.F('holo-table', 4, 13, 44)                                              # the chart table, clear of the way in from the door
    for x in range(9, 13): r.F('screen', x, 14, 44, 'z+')                                                                              # a bank across the door from the chart, the fourth seat and its desk a step forward to leave it room
    r.swap('desk-2x1x1', 12, 13, 45); r.swap('seat', 11, 13, 45); r.F('desk-2x1x1', 12, 13, 46, 'x-'); r.F('seat', 11, 13, 47)
    r.F('cabinet', 9, 13, 44, 'z+')
    r.F('planter', 4, 13, 49)
    r.lamp((8, 15, 47), WARM, 'HIGH', new=True); r.see(8, 13, 44, (9, 14, 51))

    # The mess. Focus: the table under the warmest light aboard. The galley's water main runs over it to the washroom.
    r = Room('Mess'); out.append(r)
    r.pipe([(-1, 8, 13), (-1, 9, 13), *[(x, 9, 13) for x in range(0, 11)]], WATER, STEEL, 'y-', 'x+', bracket=((4, 9, 13), (8, 9, 13)))
    r.beam('x', 3, 10, 17, 9, -1, RIB)                                                                                               # a lintel across the opening to the gallery, jamb to jamb: both beams end on it
    for x in (4, 8): r.beam('z', 14, 17, x, 9, 1, RIB)
    r.F('counter-1x1x1', 2, 7, 13, 'z+'); r.F('planter', 4, 7, 13)                                                                     # a sideboard by the galley, green at the table's end
    r.D('notice-board', 7, 7, 13)                                                                                                     # the back wall, seen from the door: papers with no writing
    for x, z in itertools.product((8, 9), (14, 15)): r.F('rug', x, 7, z)
    for c in ((6, 9, 14), (6, 9, 15)): r.lamp(c, WARM, 'HIGH')
    r.see(6, 7, 18, (6.5, 8.1, 13)); r.see(1, 7, 14, (9, 8, 14.6))

    # The washroom. From its door: the shower's open front on one hand, the toilets on the other, the basins ahead under the water main.
    r = Room('Washroom'); out.append(r)
    for id_, x, z in (('shower', 15, 15), ('toilet', 12, 16), ('toilet', 14, 16), ('sink', 13, 13), ('sink', 14, 13), ('cabinet', 12, 13), ('cabinet', 15, 13), ('cabinet', 16, 13)): r.swap(id_, x, 7, z)
    r.F('shower', 15, 7, 15, 'x-'); r.F('toilet', 12, 7, 15, 'x+'); r.F('toilet', 12, 7, 16, 'x+')
    for x in (13, 14, 15): r.F('basin', x, 7, 13, 'z+')
    for x in (12, 16): r.F('locker', x, 7, 13, 'z+')                                                                                   # towels; and nobody stands where the lift thruster reaches
    r.pipe([(x, 9, 13) for x in range(12, 17)], WATER, STEEL, 'x-', 'x+', bracket=((14, 9, 13),)); r.see(13, 7, 16, (14.0, 7.9, 13))

    # The four cabins: one kit, four people. Focus: the bed under its accent slope and its own warm lamp. Each has its colour, and something over the desk on its long wall.
    for i, (colour, own, over) in enumerate(((LV.BLUE, 'planter', 'shelf'), (LV.ORANGE, 'chest', 'screen'), (LV.YELLOW, 'armchair', 'shelf'), (LV.RED, 'shelf', 'screen'))):
        r = Room(f'Cabin {i + 1}'); out.append(r); z = box(r.name)[4]; mine = plain(colour); desk, head = (z, z + 2) if i == 1 else (z + 3, z)
        if i == 1:                                                                                                                    # cabin 2 sleeps at the other end
            r.swap('bed', 26, 7, z); r.swap('seat', 26, 7, z + 2); r.swap('desk-1x1x1', 26, 7, z + 3); r.F('desk-1x1x1', 26, 7, z); r.F('seat', 26, 7, z + 1); r.F('bed', 26, 7, z + 2)
        r.F(over, 26, 8, desk, 'z-' if i == 3 else 'x-', mine if over == 'shelf' else None)                                               # (cabin 4's long wall is its window: its screen hangs on the bow wall)
        r.lamp((25, 8, desk), WARM, 'LOW', new=True, on='z+' if i == 1 else 'z-'); r.lamp((26, 9, head), WARM, 'LOW', new=True, on='x-')      # the desk's, and the bed's over its pillow
        r.eave([(26, 9, z + k) for k in range(4) if z + k != head and (i == 3 or z + k != desk)][:3 if i != 3 else 2], 'x+', mine); r.eave([(24, 9, z + k) for k in range(4)], 'x-', plain(LV.BONE))
        r.D('floor-rug', 24, 7, z + 1, front='x-', coat=mine)
        r.swap('table-1x1x1', 25, 7, z); r.swap('shelf', 24, 7, z + 3)                                                                  # the loose table by the bed makes way for the sleeper's own piece; the tall shelf hid the desk from the door
        if own == 'armchair': r.D(own, 25, 7, z, coat=mine)
        else: r.F(own, 25, 7, z + 3 if i == 1 else z, 'z+' if own == 'shelf' else None, mine)
        for k in (1, 2): r.lamp((25, 9, z + k), WARM, 'LOW')
        r.see(24, 7, z + 1, (27, 7.8, z + 2.2))

    # The observation lounge. Focus: the window, and the bench before it. Two armchairs are for looks (nobody can sit in a decoration); the bench's five places are the seats.
    r = Room('Observation lounge'); out.append(r); teal = plain(LV.TEAL)
    for z in range(21, 26): r.swap('bench', -23, 7, z); r.F('bench', -22, 7, z, 'x-')                                                 # the five places back against the inner wall, where the drawn step was
    for z in (22, 24): r.swap('seat', -25, 7, z); r.D('armchair', -25, 7, z, front='x-', coat=teal)
    r.D('floor-rug', -27, 7, 22, front='x-', coat=teal)
    for x in (-26, -23): r.lamp((x, 9, 22), WARM)
    r.see(-22, 7, 19, (-26, 8.0, 23.5))

    # The open bay. Focus: the craft on its outline, before the lit gallery. Work stands in one strip a metre deep along the back wall; the floor and every line stay clear.
    r = Room('Open bay'); out.append(r)
    for z in (26, 30, 34, 38, 42, 46):                                                                                               # the side walls' ribs: on a rail where the parked craft's tops are, or on the workshop door's frame
        for x, s in ((-20, -1), (19, 1)): r.post(x, 7 if (x, z) in ((-20, 30), (-20, 34)) else 6, 11, z, s, 1, RIB); r.knee(x, 11, z, s, 1, RIB)
    r.rail(-20, 5, 22, 30, -1, RIB, (22, 26)); r.rail(-20, 5, 35, 47, -1, RIB, (38, 42, 46)); r.rail(19, 5, 22, 47, 1, RIB, (26, 30, 34, 38, 42, 46))
    r.post(-20, 2, 5, 29, -1, 1, RIB); r.post(19, 2, 5, 26, 1, 1, RIB)                                                               # down to the deck between each wall's two doors, where no craft stands
    r.D('valve-assembly', -20, 2, 23, front='x+'); r.D('gas-cylinders', -20, 2, 24, front='x+')                                       # the fuel point
    for z in (24, 25): r.D('suit-rack', 19, 2, z, front='x-')                                                                        # suits, by the suit room's door
    r.beam('x', -19, 19, 30, 11, 1, RIB)                                                                                             # across the ceiling behind the parked craft only: one over them left the Shuttle a metre (PLANNING, 23 Dec)
    r.post(-20, 2, 5, 22, -1, -1, RIB); r.post(-20, 6, 7, 22, -1, -1, RIB)                                                           # (the port rail's end stands in this one)
    for x in (-15, -10): r.post(x, 2, 7, 22, -1, -1, RIB)                                                                          # the back wall's stretches, up to the gallery's sill
    r.pipe([(x, 6, 22) for x in range(-19, -15)], AIR, STEEL, 'z-', 'z-'); r.pipe([(x, 6, 22) for x in range(-14, -10)], AIR, STEEL, 'z-', 'z-')                    # the air plant's supply and return, from behind the wall
    r.F('counter-2x1x1', -19, 2, 22, 'z+'); r.F('counter-2x1x1', -17, 2, 22, 'z+'); r.D('tool-rack', -19, 3, 22, 'z+'); r.D('tool-rack', -17, 3, 22, 'z+')          # tools
    r.D('cargo-crate', -14, 2, 22, coat=plain(LV.YELLOW)); r.D('cargo-crate', -13, 2, 22); r.D('netted-cargo', -12, 2, 22)                                        # spares
    r.D('control-desk', -2, 2, 22)                                                                                                    # the bay's control desk, under the way sign
    r.D('cable-winch', 10, 2, 22); r.D('canister-cart', 11, 2, 22); r.D('canister-cart', 12, 2, 22)                                    # hauling and charging
    r.F('chest', 17, 2, 22); r.F('bin', 13, 2, 22); r.see(3, 2, 23, (-5, 5, 47)); r.see(2, 2, 44, (-6, 4.5, 22))
    return out


# ---- into the ship ----------------------------------------------------------------------------------------------------------------
class Dress:
    def __init__(self, m, X):
        self.m, self.X = m, X; s = m.s; cat = X.catalogue()
        self.rooms = rooms(m.LV, lambda n: next(q['b'] for q in s.rooms if q['name'] == n))
        self.pieces = {p['id']: p for p in X.load('shared/Items/data/deco.json')['pieces']}
        shapes = {q['id']: q for fam in X.load('prototypes/building/data/shapes.json')['families'] for q in fam['shapes']}
        self.solid = {n: self.inside(shapes[n]['parts']) for n in ('quarter-post', 'half-wall', 'slope-2-low', 'slope-narrow')}
        for r in self.rooms:
            for id_, at in r.gone:
                d = [d for d in s.dev if d['id'] == id_ and (d['b'][0], d['b'][2], d['b'][4]) == at]
                if len(d) != 1: raise SystemExit(f'{r.name}: no {id_} at {at}')
                s.dev.remove(d[0])
        for r in self.rooms:                                                  # the fittings stand in the plan with the rest: turned, weighed and checked as it is
            for f in r.fit:
                w, h, d = cat[f['id']].get('size', (1, 1, 1)); (w, d) = (d, w) if f['face'] and f['face'][0] == 'x' else (w, d); x, y, z = f['at']
                f['b'] = (x, x + w, y, y + h, z, z + d); s.dev.append(dict(id=f['id'], b=f['b'], face=f['face'], label=None, dress=r.name, coat=f['coat'], style=f['style']))
            for d in r.deco:                                                  # a decoration takes its size in whole blocks: its box, and its quarter turns from the bow
                p = self.pieces[d['id']]; w, h, k = (-(-v // 2) for v in p['size']); mount = p.get('mount', 'floor'); x, y, z = d['at']; side = d['on'][0] != 'y'
                if (mount == 'wall') != side or (mount == 'ceiling') != (d['on'] == 'y-'): raise SystemExit(f"{r.name}: {d['id']} is a {mount} piece")
                d['turns'] = 0 if side else {'z+': 0, 'x-': 1, 'z-': 2, 'x+': 3}[d['front']]
                a, c = (w, k) if (d['on'][0] == 'z' if side else d['turns'] % 2 == 0) else (k, w); d['b'] = (x, x + a, y, y + h, z, z + c)
            for l in r.light:
                old = next((q for q in m.lamps if tuple(q['c']) == l['c']), None)
                if (old is None) != l['new']: raise SystemExit(f"{r.name}: lamp {l['c']} is {'already there' if old else 'not there'}")
                if old is None: old = dict(c=l['c'], deck=next(q['deck'] for q in s.rooms if q['name'] == r.name), level='NORMAL', room=r.name); m.lamps.append(old)
                old['level'] = l['level'] or old['level']; old['glow'] = l['glow']; old['on'] = l['on']

    @staticmethod
    def inside(parts):
        """Whether points are in a shape made of boxes and prisms along x."""
        def f(p):
            ok = np.zeros(len(p), bool)
            for q in parts:
                if 'box' in q: ok |= ((p > q['box'][:3]) & (p < q['box'][3:])).all(1); continue
                r = q['prism']; u, v = p[:, 2], p[:, 1]; poly = np.array(r['profile'], float); c = (p[:, 0] > r.get('from', -.5)) & (p[:, 0] < r.get('to', .5))
                if r['along'] != 'x': raise SystemExit('a prism not along x')
                for a, b in zip(poly, np.roll(poly, -1, 0)): c &= (b[0] - a[0]) * (v - a[1]) - (b[1] - a[1]) * (u - a[0]) >= -1e-9
                ok |= c
            return ok
        return f

    OPEN = {'pipe': ('+y', '-y'), 'pipe-elbow': ('-y', '+z')}                # the shapes' own open ends (shapes.json)

    def turn(self, q):
        """The game's turn that makes the shape fill what the piece says it fills, or opens its ends the ways it says."""
        X = self.X; g = lambda w: tuple(int(v) for v in np.array(w) * X.FLIP); to = lambda R, f: tuple(int(v) for v in R @ np.array(X.VEC[f]))
        for n, R in X.TURNS:
            if q['fills']: good = (self.solid[q['form']]((AT * X.FLIP) @ R) == q['fills'](AT)).mean() > .95      # (less a slope's points right on its edge)
            elif q['ends'][0] == 'plate': good = to(R, '+z') == g(q['ends'][1])
            else: good = {to(R, e) for e in self.OPEN[q['form']]} == {g(w) for w in q['ends'][1]}
            if good: return n
        raise SystemExit(f"{q['form']} at {q['c']}: no turn does it")

    def place(self, ship):
        """The shapes and decorations, once the hull, its signs and its lines are there. Nothing covers a sign, a floor line, a lamp, a device or a doorway."""
        X, m = self.X, self.m; g = ship.game; told = []; self.taken = {}
        whole = lambda c: m.has(m.body, c); stood = {c for d in m.s.dev for c in X.cells(d['b'])} | {tuple(l['c']) for l in m.lamps}
        door = {c for d in m.s.doors for c in X.cells(d['b'])}; shut = {c for d in m.s.doors if d['shut'] for c in X.cells(d.get('leaf', d['b']))}
        signs = {tuple(int(v) for v in np.array(c) + np.array(X.VEC[f]) * X.FLIP) for c, f in getattr(ship, 'signed', {})}; lines = {(c[0], c[1] + 1, c[2]) for c in getattr(ship, 'laid', {})}

        def bad(c, fit=False):
            for why, t in (('in the hull', whole(c)), ('in a doorway', c in (door if fit else shut)), ('before a sign', c in signs), ('on a floor line', c in lines),
                           ('where a device or lamp is', not fit and c in stood), ('where another piece is', c in self.taken)):
                if t: return f'{c} {why}'
        shaped = {q['c']: q for r in self.rooms for q in r.shape}
        for r in self.rooms:
            for f in r.fit:
                told += [f"{r.name}: {f['id']}: {w}" for w in [next((q for c in X.cells(f['b']) for q in [bad(c, True)] if q), None)] if w]
            for q in r.shape:
                w = bad(q['c'])
                if w: told.append(f"{r.name}: {q['form']}: {w}"); continue
                self.taken[q['c']] = q['form']; q['rot'] = self.turn(q); q['g'] = g(q['c'])
                ship.put(q['g'], X.PLATING[1], q['form'], q['rot'], 'dress', cell=q['c']); ship.blocks[q['g']]['paint'] = {f: q['coat'] for f in X.FACES}
            for d in r.deco:
                b, on, side = d['b'], W[d['on']], d['on'][0] != 'y'
                why = next((q for c in X.cells(b) for q in [bad(c)] if q), None)
                if why: told.append(f"{r.name}: {d['id']}: {why}"); continue
                for c in X.cells(b): self.taken[c] = d['id']
                lo, hi = g((b[0], b[2], b[5] - 1)), g((b[1] - 1, b[3] - 1, b[4])); n = tuple(int(v) for v in np.array(on) * X.FLIP); t = (-n[2], 0, n[0])
                d['g'] = (lo[0], hi[1] if d['on'] == 'y-' else lo[1], lo[2]) if not side else (lo[0] if t[0] + n[0] > 0 else hi[0], lo[1], lo[2] if t[2] + n[2] > 0 else hi[2])   # its anchor: a wall piece runs along the wall and out from it (Vessel.PlanDeco)
                d['side'] = next(f for f in X.FACES if X.VEC[f] == n)
                back = tuple(int(v) for v in np.array((b[0], b[3] - 1 if d['on'] == 'y-' else b[2], b[4])) - on); q = shaped.get(back)
                if not whole(back) and not (q and q['fills'] and (q['fills'](AT) & (AT @ np.array(on) > .5 - 1 / K)).any()): told.append(f"{r.name}: {d['id']} at {d['at']}: nothing behind it")      # (hull, or a beam whose side comes to it)
        if told: raise SystemExit('the dressing can\'t go in as drawn:\n  ' + '\n  '.join(told))
        self.decos = sorted((d for r in self.rooms for d in r.deco), key=lambda d: (d['g'][1], d['g'][2], d['g'][0]))

    def lines(self, ship):
        """The decorations' lines, as the game writes them."""
        return [f"deco {d['id']} {d['g'][0]} {d['g'][1]} {d['g'][2]}" + ('' if d['side'] == '+y' else f" on={d['side']}") + (f" turn={d['turns'] * 90}" if d['turns'] else '')
                + (f" paint={ship.paint_name(d['coat'])}" if d['coat'] else '') for d in self.decos]
