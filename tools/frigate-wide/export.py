"""Writes the open bay frigate's blueprint from its drawn model (T7.39, queue item 8).

    python tools/frigate-wide/export.py --model "F:/Galhack test/frigate/scripts-hullA" [--out file.gbp] [--signs] [--levels]

The model is the designer's own scripts: the hull form (wideform, form), the plan (frigates), the plating (plating), the paint
(livery, livery_in) and the lamps (lights). Nothing of the ship is typed in here: no height, count, cell or colour. A change to the
model is picked up by a rerun, and check.py compares the file it writes with the model again, by other maths. The rooms agreed on paper
since are data beside it, rooms/*.txt (rooms.py): they go into the drawn ship before its paint, its signs and its covering are worked out.

What the drawings leave open is chosen by a rule below, each one said in its own words in CHOICES and printed with the file.

Cells: the model has x port- starboard+, y up, z from the stern to the bow; the game has x right, y up, -z forward. So z turns over
(game z = the core's z - z, the core on z 0) and x and y stay: port stays port.
"""
import argparse, contextlib, io, itertools, json, os, re, sys
from collections import Counter
import numpy as np
import covering, dress, rooms, solids

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
NAME = 'Frigate, open bay'
FIELD_TIER = 'force-field-t3'   # the drawings name no tier: the ship's shield, generators and holds are T3
# The bar it starts with: nine slots, and the ship brings fifteen functions. As the game would fill them, but the mining laser in the point defence turrets' place, which aim for themselves (PLANNING, 23 Dec)
BAR = 'spotlights guns.gun-cannon guns.gun-rocket guns.gun-laser turrets gunner.turret-minigun gunner.turret-flak lasers gunner.turret-plasma'.split()
PLATING = {1: 'base-block', 2: 'iron-plated', 3: 'hardened-plated', 4: 'combat-plated', 5: 'glass-plated'}
OUTER = 3                       # the hull's own outside plating, what the ramp and a filled frame corner get
WAYS = {'x+': (1, 0, 0), 'x-': (-1, 0, 0), 'y+': (0, 1, 0), 'y-': (0, -1, 0), 'z+': (0, 0, 1), 'z-': (0, 0, -1)}
FACES = ['+x', '-x', '+y', '-y', '+z', '-z']                        # the game's own order of a block's six paints
VEC = dict(zip(FACES, [(1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)]))
CHOICES, NOTES = [], []


def load(path):
    t = open(os.path.join(REPO, path), encoding='utf-8-sig', errors='replace').read()
    t = re.sub(r'^\s*//.*$', '', t, flags=re.M)
    t = re.sub(r'(?<!:)//[^"\n]*$', '', t, flags=re.M)
    return json.loads(re.sub(r',(\s*[}\]])', r'\1', t))


PARTS = ('prototypes/building/data/components.json', 'shared/Items/data/building-parts.json',
         'prototypes/physics-sandbox/data/vessel-parts.json', 'prototypes/building/data/living.json')


def styles(id_):
    """The looks this tree's game has for a device, by their letters: its own row, or its kind's (the doors have one for all sizes)."""
    kind = catalogue().get(id_, {}).get('function')
    return [q['id'] for v in load('prototypes/building/data/styles.json').values() if isinstance(v, dict) for q in v.get(id_) or v.get(kind) or [] if isinstance(q, dict)]


def levels():
    """A lamp's brightness steps in this tree's game, by their names, lowest first; none where it has no such setting yet."""
    src = open(os.path.join(REPO, 'prototypes/building/src/Structures/LightSettings.cs'), encoding='utf-8-sig').read()
    have = re.search(r'LevelNames = \{(.*?)\}', src); return re.findall(r'"(\w+)"', have.group(1)) if have else []


def catalogue():
    """Every device of this tree's own data by its id."""
    d = {}
    for p in PARTS:
        for v in load(p).values():
            if isinstance(v, list):
                for c in v:
                    if isinstance(c, dict) and 'id' in c and ('function' in c or 'base' in c): d.setdefault(c['id'], c)
    return d


# ---- the game's 24 turns (Orientation.cs) ----------------------------------------------------------------------------------------
def turns():
    out = []
    for up in ('+y', '-y', '+x', '-x', '+z', '-z'):
        for fw in ('-z', '+z', '+x', '-x', '+y', '-y'):
            if up[1] == fw[1]: continue
            y, z = np.array(VEC[up]), -np.array(VEC[fw])
            out.append((up + fw, np.stack([np.cross(y, z), y, z], 1)))
    return out


TURNS = turns()
FLIP = np.array([1, 1, -1])      # a way in the model to the same way in the game
BOARD = ((0xef, 0xea, 0xdb), (0x14, 0x17, 0x1a))      # a framed board's field and its signs' ink (Staging.Lined's Board)


def closest(n):
    """The face a slanted side takes its paint from (Dirs.Closest)."""
    a = np.abs(n)
    if a[1] >= a[0] - 1e-3 and a[1] >= a[2] - 1e-3: return '+y' if n[1] >= 0 else '-y'
    if a[2] >= a[0] - 1e-3: return '+z' if n[2] >= 0 else '-z'
    return '+x' if n[0] >= 0 else '-x'


class Model:
    """The drawn ship, read once from its scripts."""

    def __init__(self, folder, dressed=True, roomed=True):
        self.folder = os.path.abspath(folder)
        sys.path.insert(0, self.folder)
        sys.dont_write_bytecode = True
        os.chdir(self.folder)
        argv, sys.argv = sys.argv, [sys.argv[0]]
        import plan
        drawn = {k: tuple(v.get('size', (1, 1, 1))) for k, v in plan.DEV.items()}
        plan.D = REPO.replace('\\', '/') + '/'            # sizes and figures from this tree, not from the one it was drawn on
        plan.DEV.clear()
        for k, v in catalogue().items(): plan.DEV[k] = v
        self.resized = {k: (drawn[k], tuple(v.get('size', (1, 1, 1)))) for k, v in plan.DEV.items() if k in drawn and drawn[k] != tuple(v.get('size', (1, 1, 1)))}
        with contextlib.redirect_stdout(io.StringIO()):
            import form, plating, livery, livery_in, cutaway, lines, fits
            self.FM, self.PL, self.LV, self.LI, self.LN = form, plating, livery, livery_in, lines
            self.s, self.best, self.tag, self.body, self.P = plating.plate()
            self.sig, self.nozzle = cutaway.S, fits.J
        self.O = form.LO
        self.lamps = self._lamps()
        self.crawl = sys.modules.get('crawl')             # the crawlways to the thrusters: plating.py cuts them last, their lamps come after the rooms'
        if self.crawl: self.lamps += self.crawl.lamps(self.best, self.body)
        if 'roofdoor' in sys.modules: self.lamps += [dict(l) for l in sys.modules['roofdoor'].LAMPS]        # and the roof airlock's, inside it and beside its outer door
        self.dress = dress.Dress(self, sys.modules[__name__]) if dressed else None
        self.trims, self.changed, self.hollow, self.plans = [], {}, {}, []
        if roomed: self.put_rooms()
        sys.argv = argv

    def put_rooms(self, only=None):
        """The agreed rooms (rooms/*.txt) into the drawn ship, and the paint worked out on what then stands."""
        X = sys.modules[__name__]; rooms.apply(self, X, rooms.plans(only)); self.scene, self.decks = self._paint()
        for k, D in self.decks.items(): rooms.tint(self, X, k, D)

    def _lamps(self):
        """lights.py's own sums, without the pictures it goes on to draw over the approved ones."""
        src = open(os.path.join(self.folder, 'lights.py'), encoding='utf-8').read()
        k = src.index('\ndef night(')
        g = {'__name__': 'lights'}
        with contextlib.redirect_stdout(io.StringIO()): exec(compile(src[:k], 'lights.py', 'exec'), g)
        if g['E']: NOTES.append(f"lights.py says: {g['E']}")
        return g['lamps']

    def _paint(self):
        """The two painted drawings as their own scripts make them, each triangle with the block it is a side of."""
        FM, real, seen = self.FM, self.FM.mesh, []

        def spy(best, tag, col):
            at = []
            T, K = real(best, tag, lambda t, c: (at.append(tuple(int(v) for v in c)), col(t, c))[1])
            seen.append(at)
            return T, K
        FM.mesh = spy
        try:
            with contextlib.redirect_stdout(io.StringIO()):
                T, K, A, P = self.LV.scene(self.LV.SCHEMES['B'])
                scene = dict(T=T, K=K, A=A, P=P, at=seen[0])
                decks = {}
                for k in sorted({r['deck'] for r in self.s.rooms}):
                    seen.clear()
                    T, K, A, P, _ = self.LI.deck(self.best, k)
                    decks[k] = dict(T=T, K=K, A=A, P=P, at=seen[0])
        finally:
            FM.mesh = real
        return scene, decks

    def idx(self, c): return tuple(int(v) for v in np.array(c) - self.O)
    def has(self, g, c): i = self.idx(c); return all(0 <= i[k] < g.shape[k] for k in range(3)) and bool(g[i])


def cells(b): return [(x, y, z) for x in range(b[0], b[1]) for y in range(b[2], b[3]) for z in range(b[4], b[5])]
def inside(b, c): return all(b[2 * k] <= c[k] < b[2 * k + 1] for k in range(3))


# ---- the hull's shapes ------------------------------------------------------------------------------------------------------------
def shapes(names=None):
    """This tree's shapes made only of the cube's own corners, and the two halves of the 1:2 slope, by their points."""
    out = {}
    for fam in load('prototypes/building/data/shapes.json')['families']:
        for s in fam['shapes']:
            if len(s['parts']) != 1: continue
            p = s['parts'][0]
            if 'box' in p and p['box'] == [-.5, -.5, -.5, .5, .5, .5]: pts = list(itertools.product((-.5, .5), repeat=3))
            elif 'prism' in p and p['prism'].get('along') == 'x' and set(p['prism']) == {'along', 'profile'} and all(isinstance(q, list) for q in p['prism']['profile']):
                pts = [(x, v, u) for x in (-.5, .5) for u, v in p['prism']['profile']]
            elif 'hull' in p and set(p['hull']) == {'points'}: pts = [tuple(q) for q in p['hull']['points']]
            else: continue
            out[s['id']] = np.array(pts, float)
    return out


def corners(pts):
    """The cube corners a set of points stands on, as form.py's mask (bit x*4 + y*2 + z), or None if any stands elsewhere."""
    q = np.round(np.array(pts) + .5, 6)
    if not np.isin(q, (0, 1)).all(): return None
    return sum(1 << b for b in {int(x * 4 + y * 2 + z) for x, y, z in q})


class Hull:
    def __init__(self):
        self.form = {}
        for n, pts in shapes().items():
            for turn, m in TURNS:                                         # the lowest turn that does it, the upright one first
                k = corners(pts @ m.T)
                if k is not None: self.form.setdefault(k, (n, turn))

    def of(self, mask):
        """A model mask to a shape and its turn in the game: its z corners change places."""
        k = sum(1 << (i ^ 1) for i in range(8) if mask >> i & 1)
        return self.form.get(k)


# ---- one device's turn ------------------------------------------------------------------------------------------------------------
def size_of(t): return np.array(t.get('size', (1, 1, 1)))


class Turner:
    """Which way round each device stands: as drawn where the plan says, by the rules in CHOICES where it doesn't."""

    def __init__(self, m, cat):
        self.m, self.cat, self.s = m, cat, m.s
        self.taken = {}
        for d in self.s.dev:
            for c in cells(d['b']): self.taken[c] = d
        self.beam = {tuple(c): (st, n, u) for c, _, st, n, u in self.s.beams}

    def fits(self, d, up=None, front=None, ways=None):
        """The turns that lay its size on its drawn box; up and front are ways in the game's frame."""
        b, z = d['b'], size_of(self.cat[d['id']])
        want = (b[1] - b[0], b[3] - b[2], b[5] - b[4])
        out = []
        for n, m in TURNS:
            if tuple(np.abs(m @ z)) != want: continue
            if up is not None and tuple(m[:, 1]) != tuple(up): continue
            if front is not None and tuple(-m[:, 2]) != tuple(front): continue
            out.append(n)
        return out

    def room(self, d):
        c = tuple(d['b'][::2])
        return next((r for r in sorted(self.s.rooms, key=lambda r: r['kind'] == 'bay') if inside(r['b'], c)), None)      # (the lift's shaft stands in the bay)

    def before(self, d, way):
        """The cells right in front of a device's drawn box, a way in the model."""
        b = list(d['b']); a = next(i for i in range(3) if way[i])
        b[2 * a:2 * a + 2] = (b[2 * a + 1], b[2 * a + 1] + 1) if way[a] > 0 else (b[2 * a] - 1, b[2 * a])
        return cells(b)

    def solid(self, c, way):
        """The hull's block at a cell shows a whole flat side to `way`."""
        if not self.m.has(self.m.body, c): return False
        a = next(i for i in range(3) if way[i]); sd = 1 if way[a] > 0 else 0
        f = sum(1 << (q[0] * 4 + q[1] * 2 + q[2]) for q in self.m.FM.C if q[a] == sd)
        return int(self.m.best[self.m.idx(c)]) & f == f

    def clear(self, d, way):
        """How many of the cells before it, at the floor, one can stand in."""
        r = self.room(d); n = 0
        for c in self.before(d, way):
            if r and inside(r['b'], c) and c[1] == r['b'][2] and c not in self.taken: n += 1
        return n

    def turn(self, d):
        i, t = d['id'], self.cat[d['id']]
        if d.get('rot'): return d['rot']                                      # (a room's own piece, or one settled before the rooms went in)
        f = t.get('function', '')
        g = lambda w: tuple(int(v) for v in np.array(w) * FLIP)
        c = tuple(d['b'][::2])
        say = lambda why: CHOICES.append((why, i, c))
        UP = (0, 1, 0)
        if i == 'spotlight':
            st, n, u = self.beam[c]
            for nm, m in TURNS:                                           # it stands on its +z, its tilt to -y (D: to -x and -y)
                if tuple(-m[:, 2]) != g(n): continue
                tip = {'A': None, 'B': -m[:, 1], 'C': -m[:, 1], 'D': -m[:, 0] - m[:, 1]}[st]
                if tip is None or tuple(tip) == g(u): return nm
            raise SystemExit(f'spotlight {c}: no turn aims {st} that way')
        if i == 'light':
            for w in ((1, 0, 0), (-1, 0, 0), (0, 0, -1), (0, 0, 1), (0, 1, 0)):      # plating.py's own order: the first side with hull behind it
                if self.m.has(self.m.body, tuple(np.array(c) - w)): return self.hung(g(w))
            raise SystemExit(f'light {c}: nothing to hang on')
        if f == 'thruster':                                               # its front is its push, away from its open end (fits.py's table of drawn faces)
            a, sd = self.m.nozzle[d['face']]; w = g(tuple((-1 if sd else 1) if k == a else 0 for k in range(3)))
            return self.fits(d, (0, 0, 1) if w[1] else UP, w)[0]
        if 'turret' in i:                                                 # on whichever whole flat side of the hull carries all of it
            w = next((w for w in ((0, 1, 0), (1, 0, 0), (-1, 0, 0)) if all(self.solid(k, w) for k in self.before(d, tuple(-v for v in w)))), None)
            if not w: raise SystemExit(f"{i} {d['b']}: no flat side of the hull carries it")
            return self.fits(d, g(w), (0, 0, -1))[0]
        if d['face']:
            got = self.fits(d, UP, g(WAYS[d['face']]))
            if not got: raise SystemExit(f"{i} {d['b']}: can't stand in its drawn box looking {d['face']}")
            return got[0]
        if f == 'ladder':
            # one wall for the whole ladder: flat behind every rung of it, before it the free floor, or else the lift beside it
            r = self.room(d); rungs = [tuple(k['b'][::2]) for k in self.s.dev if k['id'] == i and k['b'][0] == c[0] and k['b'][4] == c[2]]
            for lift in (False, True):
                for w in ((0, 0, 1), (0, 0, -1), (1, 0, 0), (-1, 0, 0)):
                    off = tuple(np.array(c) + w); by = self.taken.get(off)
                    if not all(self.solid(tuple(np.array(k) - w), w) for k in rungs) or not inside((*r['b'][:2], -99, 99, *r['b'][4:]), off): continue
                    if by is None or lift and by['id'] == 'grav-lift':
                        say('a ladder hangs on the one shaft wall that is flat all the way up' + (', beside the lift' if by else '')); return self.hung(g(w))
            raise SystemExit(f'ladder {c}: no wall')
        bow = [n for n in self.fits(d, UP, (0, 0, -1))]
        r = self.room(d)
        if r is None or f in ('grav-lift', 'core', 'field-emitter') or not self.fits(d, UP):
            got = bow or self.fits(d, UP) or self.fits(d)
            if f not in ('gun', 'turret', 'gear', 'core', 'grav-lift'): say('what stands outside looks to the bow')
            return got[0]
        if f == 'chair' or r['kind'] == 'bridge' and f in ('seat', 'bench'): say('the bridge looks to the bow'); return bow[0]
        # what is used from one side: a bed from its long side, the rest from the front
        use = (t.get('living') or {}).get('use') or ['-z']
        cand = [n for n in self.fits(d, UP)]
        mats = dict(TURNS)
        def ways(n): return [tuple(int(v) for v in (mats[n] @ VEC[u]) * FLIP) for u in use]
        if f in ('seat', 'bench', 'desk'):
            mate = ('desk', 'table') if f != 'desk' else ('seat', 'bench')
            for n in cand:                                                # a seat looks at the desk or table beside it, a desk at its seat
                q = [self.taken.get(k) for w in ways(n) for k in self.before(d, w)]
                if any(k and self.cat[k['id']]['function'] in mate for k in q): say('a seat looks at the desk or table it stands beside, a desk at its seat'); return n
            if f != 'desk':                                               # one on its own looks at the nearest wall of lockers or the open floor
                near = sorted((k for k in self.s.dev if k['id'] == 'locker' and inside(r['b'], tuple(k['b'][::2]))), key=lambda k: abs(k['b'][0] - c[0]) + abs(k['b'][4] - c[2]))
                if near:
                    v = np.array(near[0]['b'][::2]) - c; a = 0 if abs(v[0]) >= abs(v[2]) else 2
                    w = tuple(int(np.sign(v[a])) if k == a else 0 for k in range(3))
                    for n in cand:
                        if w in ways(n): say('a bench on its own looks at the lockers'); return n
        if len(use) == 4: say('a table lies as drawn, either way round alike'); return cand[0]
        say('a machine, hold or bed drawn with no front looks at the most open floor before it, to the bow if two are alike')
        return max(cand, key=lambda n: (max(self.clear(d, w) for w in ways(n)), n in bow))

    def hung(self, out):
        """A lamp or a ladder on a face, its front out from it (Designer.Mount: upright, or its top to the stern off a floor or ceiling)."""
        up = (0, 0, 1) if out[1] else (0, 1, 0)
        return next(n for n, m in TURNS if tuple(m[:, 1]) == up and tuple(-m[:, 2]) == tuple(out))


def anchor(cat_t, turn, low):
    far = dict(TURNS)[turn] @ (size_of(cat_t) - 1)
    return tuple(int(v) for v in np.array(low) - np.minimum(far, 0))


# ---- the ship ---------------------------------------------------------------------------------------------------------------------
class Ship:
    def __init__(self, m, signs=False, levels=False, lined=False):
        self.m, self.cat, self.hull = m, catalogue(), Hull()
        self.core = next(d for d in m.s.dev if d['id'] == 'core')['b']
        self.blocks, self.fields, self.paints = {}, [], {}
        self.levels, self.lined, self.plates, self.boards = levels, lined, [], []
        self.hulls(); self.ramps(); self.field(); self.devices(); self.doors(); self.lamps(); self.thin(); self.coats()
        if signs: self.lines(); self.signs()
        else: CHOICES.append(('signs, direction signs and floor lines are off (--signs)', 'off', len(m.sig.tiles) + len(m.sig.shows)))
        if m.dress: m.dress.place(self)
        if lined: self.linings()
        else: CHOICES.append(('the walls\' covering is off until it merges (--lined)', 'off', 1))
        self.faces(); self.to_field()
        if not levels: CHOICES.append(('lamp brightness is off until its setting merges (proto/daylit); every lamp is at today\'s one level', 'off', len(m.lamps)))

    def game(self, c): return int(c[0]), int(c[1]), int(self.core[4] - c[2])
    def low(self, b): return b[0], b[2], int(self.core[4] - (b[5] - 1))

    def put(self, at, type_, form='', turn='+y-z', src=None, tail='', cell=None):
        if at in self.blocks: raise SystemExit(f'{type_} at {at} over {self.blocks[at]["type"]}')
        self.blocks[at] = dict(type=type_, form=form, turn=turn, paint={}, src=src, tail=tail, cell=cell)

    def hulls(self):
        m = self.m
        for i in np.argwhere(m.body):
            c = tuple(int(v) for v in i + m.O); mask = int(m.best[tuple(i)]); got = self.hull.of(mask)
            if not got: raise SystemExit(f'block {c}: no shape keeps the corners {mask:08b}')
            shape, turn = got
            self.put(self.game(c), PLATING[int(m.P[tuple(i)])], '' if shape == 'cube' else shape, turn, 'hull', cell=c)

    def ramps(self):
        """The drawn ramp, a solid wedge from the bay's floor to its foot (under y 0 where the landing gear holds the ship up): slopes along its top, whole blocks under them."""
        m = self.m
        bay = m.s.fields[0]['b']
        for x0, x1, z0, z1, way in m.s.ramps:
            top, run = bay[2], z1 - z0
            low = top - run // 2
            if way != 'z+' or run % 2: raise SystemExit(f'ramp {x0, x1, z0, z1, way}: {top} m over {run} m isn\'t the 1:2 slope the shapes have')
            turn = next(n for n, q in TURNS if tuple(q[:, 1]) == (0, 1, 0) and tuple(q[:, 2]) == (0, 0, 1))   # it falls to the bow, so its high side is at the stern
            for x in range(x0, x1):
                for k in range(run):
                    y = top - 1 - k // 2
                    for j in range(low, y): self.put(self.game((x, j, z0 + k)), PLATING[OUTER], src='ramp', cell=(x, j, z0 + k))
                    self.put(self.game((x, y, z0 + k)), PLATING[OUTER], 'slope-2-high' if k % 2 == 0 else 'slope-2-low', turn, 'ramp', cell=(x, y, z0 + k))
            CHOICES.append(('the ramp is solid and hardened, as the outer hull; the plating figures never counted it', 'ramp', (x1 - x0) * sum(top - low - k // 2 for k in range(run))))

    def field(self):
        """The bay's field and its four emitters: in the game an emitter stands in the field's own corner cell, not in the frame outside it."""
        m = self.m; self.moved = {}
        em = [d for d in m.s.dev if d['id'].startswith('forcefield-emitter')]
        for f in m.s.fields:
            b = f['b']; z = b[4]
            for d in em:
                c = tuple(d['b'][::2])
                to = tuple(min(max(c[k], b[2 * k]), b[2 * k + 1] - 1) for k in range(3))
                if to == c: continue
                self.moved[c] = to
                mask = int(m.best[m.idx(c)]) or 255
                shape, turn = self.hull.of(mask)
                self.put(self.game(c), PLATING[OUTER], '' if shape == 'cube' else shape, turn, 'frame corner', cell=c)
            a, e = self.game((b[0], b[2], z)), self.game((b[1] - 1, b[3] - 1, z))
            self.fields.append((a, e, FIELD_TIER))
        CHOICES.append((f'the drawings name no tier for the field: {FIELD_TIER}', 'field', len(self.fields)))
        if self.moved: CHOICES.append(('an emitter stands in the field\'s own corner, one block in from where it is drawn; the frame\'s corner behind it is a hardened block', 'forcefield-emitter', self.moved))

    def devices(self):
        t = Turner(self.m, self.cat); self.turner = t
        nav = {tuple(c): col for c, col in self.m.s.nav}
        for d in self.m.s.dev:
            i, c = d['id'], tuple(d['b'][::2]); form = tail = ''
            if i.startswith('forcefield-emitter'):
                to = self.moved.get(c, c); f = self.m.s.fields[0]['b']
                x = 1 if to[0] == f[0] else -1; y = 1 if to[1] == f[2] else -1       # its arms run in along the field's two edges (ForceField.CornerRot)
                mx = np.stack([(x, 0, 0), (0, y, 0), (0, 0, x * y)], 1)
                turn = next(n for n, q in TURNS if (q == mx).all())
                self.put(self.game(to), i, turn=turn, src='device', cell=to); continue
            turn = t.turn(d)
            if i == 'spotlight': form = {'A': '', 'B': 'b', 'C': 'c', 'D': 'd'}[t.beam[c][0]]
            if i.startswith('gun-') and 'bare' in styles(i): form = 'bare'           # a fixed gun stands on feet; the plating behind it seals
            if c in nav and i == 'light': tail = f"light={nav[c].lstrip('#')}:steady:0.5:0"
            if d.get('style'):                                               # a look the game may not have yet: its first one till then
                if d['style'] in styles(i): form = d['style']
                else: CHOICES.append((f"{i} in style {d['style'].upper()}: this tree's game has only one look for it", 'device', [c]))
            at = anchor(self.cat[i], turn, self.low(d['b'])); self.put(at, i, form, turn, 'device', tail, cell=c)
            if d.get('coat'): self.blocks[at]['paint'] = {f: d['coat'] for f in FACES}

    def doors(self):
        """A door block in every doorway drawn as a door, and none in one drawn as an open way."""
        have = {}
        for i, t in self.cat.items():
            if t.get('function') == 'door' and i.startswith('door-plain'): have[tuple(t['size'][:2])] = i
        self.open = []
        for d in self.m.s.doors:
            b = d.get('leaf', d['b']); along = 0 if self.through(d['b']) else 2   # (the door block's own part of the doorway)
            w, h = (b[5] - b[4], b[3] - b[2]) if along == 0 else (b[1] - b[0], b[3] - b[2])
            deep = b[1] - b[0] if along == 0 else b[5] - b[4]
            if not d['shut']: self.open.append((d['deck'], b, d['why'])); continue
            i = have.get((w, h))
            if not i or deep != 1: raise SystemExit(f"doorway {b} is drawn as a door ({d['why']}), and no door is {w} by {h} and a block deep")
            turn = next(n for n, q in TURNS if tuple(q[:, 1]) == (0, 1, 0) and abs(q[along, 2]) == 1)
            if (form := d.get('style', '')) and form not in styles(i): raise SystemExit(f"doorway {b} asks for style {form.upper()}, and {i} hasn't got it")
            self.put(anchor(self.cat[i], turn, self.low(b)), i, form, turn, src='door', cell=(b[0], b[2], b[4]))
        for w in sorted({o[2] for o in self.open}): CHOICES.append((f'an open way, no door: {w}', 'door', [o[:2] for o in self.open if o[2] == w]))
        CHOICES.append(('every doorway drawn as a door has one, shut', 'door', len(self.m.s.doors) - len(self.open)))

    def through(self, b):
        """The doorway is walked through along x."""
        m = self.m
        free = lambda c: not m.has(m.body, c)
        x = free((b[0] - 1, b[2], b[4])) and free((b[1], b[2], b[4])); z = free((b[0], b[2], b[4] - 1)) and free((b[0], b[2], b[5]))
        if x == z: raise SystemExit(f'doorway {b}: can\'t tell which way it is walked through')
        return x

    def lamps(self):
        have = levels()
        if self.levels and not have: raise SystemExit('lamp levels: not on this tree yet (proto/daylit)')
        top = [l['c'] for l in self.m.lamps if l['level'] == 'MAX']               # the step over BRIGHT, on proto/ship-lights: a tree without it refuses its number, so there they are written at BRIGHT
        if self.levels and 'MAX' not in have: NOTES.append(f'WAITING: {len(top)} lamps drawn at the MAX step, which this tree has not got: written at BRIGHT; export again once proto/ship-lights is on main')
        for l in self.m.lamps:
            tail = ''; level = l['level']
            level = level if level != 'MAX' or 'MAX' in have else 'BRIGHT'
            step = have.index(level) - have.index('NORMAL') if self.levels else 0
            if step or l.get('glow'): tail = f"light={l.get('glow') or self.cat['light']['glow']}:steady:0.5:0" + (f":{step}" if step else '')
            out = tuple(int(v) for v in np.array(WAYS[l['on']]) * FLIP) if l.get('on') else (0, -1, 0)
            self.put(self.game(l['c']), 'light', l.get('style', 'b' if l.get('on') else ''), turn=l.get('rot') or self.turner.hung(out), src='lamp', tail=tail, cell=tuple(l['c']))

    def thin(self):
        """The agreed rooms' thin shapes: what the drawing's eight corners can't hold."""
        for q in self.m.trims: self.put(self.game(q['c']), q['type'], q['form'], q['rot'], 'room', cell=q['c'])

    # ---- paint
    def coats(self):
        m, LV = self.m, self.m.LV
        self.names = {}
        for n in ('WHITE', 'BONE', 'GREY', 'SLATE', 'BLACK', 'RED', 'ORANGE', 'YELLOW', 'TEAL', 'BLUE'): self.names.setdefault(tuple(getattr(LV, n)), n.lower())
        self.by = {b['cell']: b for b in self.blocks.values() if b['src'] in ('hull', 'ramp', 'frame corner')}
        want = {}                                                             # (block, face) -> {coat: the area that asks for it}
        def ask(src, i, c, coat):
            T = np.array(src['T'][i], float); n = np.cross(T[1] - T[0], T[2] - T[0]); a = np.linalg.norm(n) / 2
            if a < 1e-9: return
            n = n / (2 * a); k = int(m.best[m.idx(c)]); mid = np.array(c) + np.mean([q for q in m.FM.C if k >> (q[0] * 4 + q[1] * 2 + q[2]) & 1], 0)
            if n @ (T.mean(0) - mid) < 0: n = -n
            w = want.setdefault((c, closest(n * FLIP)), {}); w[coat] = w.get(coat, 0) + a
        def usable(c): b = self.by.get(c); return b is not None and b['type'] != PLATING[5]
        S = m.scene
        for i, c in enumerate(S['at']):
            if usable(c): ask(S, i, c, (tuple(S['K'][i]), tuple(S['A'][i]), S['P'][i]))
        out = {k: self.most(v) for k, v in want.items()}; self.split = [k for k, v in want.items() if len(v) > 1]
        # inside: the deck drawings win over the outside one where both show a side (the bay)
        drawn = set(); self.over = 0; self.cut = {}
        for k, D in m.decks.items():
            want.clear()
            for i, c in enumerate(D['at']):
                col = tuple(D['K'][i])
                if col in (m.LI.CA.WALL, m.LI.CA.CUT, m.LI.CA.FLOOR, (150, 156, 163)) or not usable(c): continue
                ask(D, i, c, (col, tuple(D['A'][i]), D['P'][i]))
            for q, v in want.items():
                self.over += q in out and out[q] != self.most(v); out[q] = self.most(v); drawn.add(q)
            self.split += [k for k, v in want.items() if len(v) > 1]
            self.cut[k] = max(c[1] for c in D['at'])                          # the last row of blocks under the drawing's cut
        self.above(out, drawn, usable)
        self.arrow(out)
        self.mouth(out)
        self.ramp_coat(out)
        for (c, f), coat in out.items(): self.by[c]['paint'][f] = coat
        for q in m.trims: self.blocks[self.game(q['c'])]['paint'] = rooms.coat(m, q)
        # turrets, the scanner and the comms mast wear the hull's own colour, as the outside drawing gives them
        field = (tuple(LV.SCHEMES['B']['field']), tuple(LV.BLACK), LV.NONE)
        for b in self.blocks.values():
            if b['src'] == 'device' and ('turret' in b['type'] or b['type'].startswith(('scanner', 'comms'))): b['paint'] = {f: field for f in FACES}

    @staticmethod
    def most(v): return max(v.items(), key=lambda e: (e[1], e[0]))[0]

    def above(self, out, drawn, usable):
        """The deck drawings are cut 3 m over the floor: over that a wall goes on in the colour it has at the cut, and the ceiling, never drawn, takes the walls' colour."""
        from collections import Counter
        n = Counter()
        for q in self.m.s.rooms + self.m.s.doors:
            b, top = q['b'], self.cut[q['deck']]
            for c in cells(b):
                if self.m.has(self.m.body, c): continue                                          # (a tower or a bank standing in the room)
                for f, v in VEC.items():
                    v = tuple(np.array(v) * FLIP); w = tuple(np.array(c) + v)                  # the block on that side, painted on the face looking back
                    if inside(b, w) and not self.m.has(self.m.body, w) or not usable(w): continue
                    face = FACES[FACES.index(f) ^ 1]
                    if (w, face) in out or f == '-y': continue
                    below = out.get(((w[0], top, w[2]), face)) if f != '+y' and w[1] > top else None
                    walls = Counter(out[k] for q in cells((b[0] - 1, b[1] + 1, top, top + 1, b[4] - 1, b[5] + 1)) if not inside(b, q) for g in ('+x', '-x', '+z', '-z')
                                    for k in [(q, g)] if k in drawn and inside(b, tuple(np.array(q) + np.array(VEC[g]) * FLIP))) if below is None else None
                    coat = below or (walls.most_common(1)[0][0] if walls else None)
                    if coat is None: continue
                    out[(w, face)] = coat; n['ceiling' if f == '+y' else 'wall'] += 1
        CHOICES.append(('walls over the drawings\' 3 m cut go on in the colour they have at the cut', 'paint', n['wall']))
        CHOICES.append(('ceilings, never drawn, take their room\'s wall colour (the bay\'s is drawn: dark)', 'paint', n['ceiling']))

    def arrow(self, out):
        """No hazard paint under the yellow arrow at the main hold's bay door (the brief's one block)."""
        LN, LV = self.m.LN, self.m.LV
        for k, col, what, path in LN.R:
            if not what.startswith('main hold'): continue
            x, z = path[-1]; c = (x, next(r['b'][2] for r in self.m.s.rooms if r['deck'] == k) - 1, z)
            if (c, '+y') in out and out[(c, '+y')][2] == LV.HAZ:
                out[(c, '+y')] = (tuple(LV.SLATE), tuple(LV.BLACK), LV.NONE); CHOICES.append(('no hazard paint under the yellow arrow at the main hold\'s bay door: the plain doorway floor', 'paint', c))
        for k, col, what, path in LN.R:
            x, z = path[-1]; c = (x, next(r['b'][2] for r in self.m.s.rooms if r['deck'] == k) - 1, z)
            if col == LN.YELLOW and out.get((c, '+y'), (0, 0, 0))[2] == LV.HAZ: NOTES.append(f"the line to the {what} also ends in a yellow arrow on hazard paint, at {c}: left as drawn")

    def mouth(self, out):
        """The bay's walls run up to its force field in their own colours: the metre in the field's plane takes them, the metre outside keeps the outside's (PLANNING, 23 Dec)."""
        self.at_field = {}
        for f in self.m.s.fields:
            b = f['b']
            for x, face, wall in ((b[0] - 1, '+x', b[0]), (b[1], '-x', b[1] - 1)):
                for y in range(b[2], b[3]):
                    c, inner = (x, y, b[4]), (x, y, b[4] - 1)
                    if (c, face) in out and (inner, face) in out and out[(c, face)] != out[(inner, face)]: self.at_field[(c, face)] = out[(c, face)]; out[(c, face)] = out[(inner, face)]

    def ramp_coat(self, out):
        """The ramp's top as the outside drawing lays it: its grey, hazard strips down both edges, the white bars."""
        S, m = self.m.scene, self.m; n0 = len(S['at'])
        T = np.array(S['T'][n0:], float); nr = np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]); L = np.linalg.norm(nr, axis=1)
        up = (L > 1e-9) & (np.abs(nr[:, 1]) > .5 * np.maximum(L, 1e-9))
        ramp = [b for b in self.blocks.values() if b['src'] == 'ramp']
        if not ramp: return
        for x0, x1, z0, z1, _ in m.s.ramps:
            box = (T[:, :, 0].min(1) >= x0 - .01) & (T[:, :, 0].max(1) <= x1 + .01) & (T[:, :, 2].min(1) >= z0 - .01) & (T[:, :, 2].max(1) <= z1 + .01) & (T[:, :, 1].max(1) <= m.s.fields[0]['b'][2] + .1)    # (not the lamps that hang over it)
            keep = np.nonzero(box & up)[0]
            plain = None
            for b in ramp:
                x, y, z = b['cell']
                hit = []
                for i in keep:
                    t = T[i]; p = np.array([x + .4, z + .55]); q = t[:, [0, 2]]
                    s = [(q[(j + 1) % 3] - q[j]) @ np.array([[0, 1], [-1, 0]]) @ (p - q[j]) for j in range(3)]
                    if min(s) >= 0 or max(s) <= 0:
                        h = t[0, 1] - (nr[i, 0] * (p[0] - t[0, 0]) + nr[i, 2] * (p[1] - t[0, 2])) / nr[i, 1]; hit.append((h, i))
                if not hit: raise SystemExit(f'ramp {b["cell"]}: no drawn top over it')
                i = max(hit)[1] + n0; coat = (tuple(S['K'][i]), tuple(S['A'][i]), S['P'][i])
                i = min(hit)[1] + n0; plain = (tuple(S['K'][i]), tuple(S['A'][i]), S['P'][i])
                if b['form']: out[(b['cell'], '+y')] = coat
                for f, w in (('+x', (1, 0, 0)), ('-x', (-1, 0, 0))):
                    if tuple(np.array(b['cell']) + w) not in self.by: out[(b['cell'], f)] = plain

    # ---- signs and floor lines: a stencil on a block's face, a metre across and one flat colour, over the coat that face has
    def stencil(self, c, face, name, colour, turn=0):
        b = self.by[c]; base, ac, pat = b['paint'][face][:3]
        if pat != self.m.LV.NONE: raise SystemExit(f'{name} at {c}: a face has one second colour, and its pattern has it')
        b['paint'][face] = (base, tuple(colour), pat, name, turn % 4)

    def lines(self):
        """The joined floor lines. On a floor the picture's right is starboard and its top is the bow, so a quarter turn clockwise runs starboard, stern, port, bow."""
        m, LN = self.m, self.m.LN; ROUND = [(1, 0), (0, -1), (-1, 0), (0, 1)]
        SHAPE = {frozenset((0, 2)): ('cobalt_main', 0), frozenset((1, 3)): ('cobalt_main', 1), frozenset(range(4)): ('line_cross', 0)}
        for k in range(4):
            SHAPE[frozenset((k, (k + 1) % 4))] = ('line_corner', k); SHAPE[frozenset((k, (k + 1) % 4, (k + 2) % 4))] = ('line_t', k); SHAPE[frozenset((k,))] = ('cobalt_main', k % 2)
        self.laid = {}; hazard = []; ends = 0; under = []; thin = {q['c'] for q in m.trims}
        for deck in sorted(m.sig.fy):
            for (x, z), (col, e) in LN.ways(deck).items():
                c = (x, m.sig.fy[deck] - 1, z); arrow = isinstance(e, tuple); on = (x, c[1] + 1, z)
                if c not in self.by or on in thin or m.has(m.body, on): under.append(self.game(on)); continue
                name, turn = ('arrow', ROUND.index(e)) if arrow else SHAPE[frozenset(ROUND.index(w) for w in e)]
                if self.by[c]['paint']['+y'][2] != m.LV.NONE: hazard.append((c, 'arrow' if arrow else 'line', '%02x%02x%02x' % tuple(col))); continue
                ends += not arrow and len(e) == 1; self.stencil(c, '+y', name, col, turn); self.laid[c] = name
        CHOICES.append(('floor lines, each block\'s mark a stencil in its department\'s colour', 'line', len(self.laid)))
        if ends: CHOICES.append(('a line\'s loose end runs to its block\'s edge (drawn to its middle)', 'line', ends))
        if under: CHOICES.append(('a floor mark goes where an agreed room has put a block on its floor', 'line', under))
        if hazard: CHOICES.append(('NOT BUILT, a floor mark on hazard paint: a face has one second colour, so it keeps the drawn hazard paint and the line stops a block short', 'line', hazard))

    def free(self, c, n):
        """A wall's face a sign can go on: whole, painted and unpatterned, not glass, with open air before it."""
        b = self.by.get(c); face = closest(np.array((n[0], 0, n[1])) * FLIP); front = (c[0] + n[0], c[1], c[2] + n[1])
        full = b and not b['form'] and b['type'] != PLATING[5] and (c, face) not in self.signed
        if not full or self.m.has(self.m.body, front) or front in self.stood: return None
        q = b['paint'].get(face); return face if q and q[2] == self.m.LV.NONE else None

    def signs(self):
        """Each sign on the wall and the spot signs.py gives it, a face a symbol, side by side as drawn or one over another where the wall is too narrow."""
        m, S, LV = self.m, self.m.sig, self.m.LV; self.signed = {}; self.stood = {c for d in m.s.dev for c in cells(d['b'])} | {c for d in m.s.doors if d['b'] not in [o[1] for o in self.open] or min(d['b'][1] - d['b'][0], d['b'][5] - d['b'][4]) < 2 for c in cells(d.get('leaf', d['b']))} | {q['c'] for q in m.trims} | {q['c'] for r in (m.dress.rooms if m.dress else ()) for q in r.shape} | {tuple(l['c']) for l in m.lamps if 'style' in l}; gone = []; up = []; WING = {1: 'cobalt', 2: 'yellow', 3: 'white'}
        along = lambda n: (-n[1], n[0])                                       # to the right of whoever reads it
        def spot(w, i, row): a = along(w['n']); return (w['c'][0] + a[0] * i, S.fy[w['deck']] + row, w['c'][1] + a[1] * i)
        def mark(c, face, name, turn=0):
            self.stencil(c, face, name, LV.BLACK if np.dot(self.by[c]['paint'][face][0], (.3, .59, .11)) > 90 else LV.WHITE, turn); self.signed[(c, face)] = name
        def put(w, i, row, name, turn=0):
            c = spot(w, i, row); mark(c, self.free(c, w['n']), name, turn)
        for t in S.tiles:
            sym = t['sym'] or ([f"count_{t['num']}"] if t['num'] else [f"{WING[t['deck']]}_" + (f"up{t['mark']}" if t['mark'] else 'main')]); n = len(sym)
            if 'row' in t:                                                      # wayfinding.txt says where: there, or it is said
                bad = [spot(t, i, t['row']) for i in range(n) if not self.free(spot(t, i, t['row']), t['n'])]
                if bad: gone.append(f"{t['of']}, {'+'.join(sym)}: {[self.game(c) for c in bad]} can't take it")
                else: [put(t, i, t['row'], q) for i, q in enumerate(sym)]
                continue
            rows = (2, 3) if t['over'] else (1, 2); say = f"{t['of']}, deck {t['deck']}, {'+'.join(sym)} at {t['c']}"
            runs = sorted((abs(2 * s + n - 1), -s, r, s) for r in rows for s in range(1 - n, 1) if all(self.free(spot(t, s + i, r), t['n']) for i in range(n)))
            runs.sort(key=lambda q: (q[2], q[:2]))
            if runs: _, _, r, s = runs[0]; [put(t, s + i, r, q) for i, q in enumerate(sym)]; continue
            high = next((k for k in range(n, 0, -1) if all(self.free(spot(t, 0, 1 + i), t['n']) for i in range(k))), 0) if not t['over'] else 0
            for i, q in enumerate(sym[:high]): put(t, 0, high - i, q)
            if high: up.append(say)
            if high < n: gone.append(say + (f": no room for {'+'.join(sym[high:])}" if high else ': ' + ('nothing over the doorway to paint' if t['over'] else 'a door stands against that face')))
        for t in S.plates + S.hung:                                                # a door's sign, a small plate hung before its wall, or a junction's framed board
            c, n = t['c'], t['n']; b = self.by.get(c); front = (c[0] + n[0], c[1], c[2] + n[1]); face = closest(np.array((n[0], 0, n[1])) * FLIP)
            why = 'no whole wall there' if not b or b['form'] or b['type'] == PLATING[5] else 'something stands or hangs there' if m.has(m.body, front) or front in self.stood else 'a sign is on that wall' if (c, face) in self.signed else None
            if why: gone.append(f"{t['where']}: {why}"); continue
            if 'piece' in t: self.boards.append((self.game(front), face, t['piece'], t['places'])); self.signed[(c, face)] = t['piece']
            elif self.lined: self.plates.append((self.game(front), face, t['sym'])); self.signed[(c, face)] = t['sym']
            else: mark(c, face, t['sym'])
        for w in S.shows:
            if 'cells' in w:                                                    # wayfinding.txt has its every block
                bad = [self.game(c) for c, _ in w['cells'] if not self.free(c, w['n'])]
                if bad: gone.append(f"direction sign {w['key']}: {bad} can't take it"); continue
                for c, (name, turn) in w['cells']: mark(c, self.free(c, w['n']), name, turn)
                continue
            if any(a % 90 for a, _ in w['groups']): gone.append(f"direction sign {w['key']}, {w['txt'].lower()}, deck {w['deck']}: the paint gun's arrow turns only by quarters: " + '; '.join(f"{a:+.0f} degrees to {', '.join(q)}" for a, q in w['groups'])); continue
            wide, n = max(1 + len(q) for _, q in w['groups']), len(w['groups'])
            def rows(low, s):                                                      # where each row starts: in line, or as far in as a tile already on the wall pushes a shorter one
                out = [next((o for o in range(wide - len(q)) if all(self.free(spot(w, s + o + i, low + n - 1 - g), w['n']) for i in range(1 + len(q)))), None) for g, (_, q) in enumerate(w['groups'])]
                return None if None in out else out
            at = [(sum(o > 0 for o in rows(low, s)), low, abs(2 * s + wide - 1), s) for low in (1, 2, 3) for s in range(1 - wide, 1) if rows(low, s)]
            if not at: gone.append(f"direction sign {w['key']}: no clear wall {wide} by {n} m"); continue
            _, low, _, s = min(at); inn = rows(low, s)
            for g, (a, q) in enumerate(w['groups']):
                put(w, s + inn[g], low + n - 1 - g, 'arrow', int(a // 90) - 1)          # (the set's arrow points right; 0 is straight on, up)
                for i, k in enumerate(q): put(w, s + inn[g] + 1 + i, low + n - 1 - g, k, w.get('turn', {}).get(k, 0))      # (a symbol with an arrow of its own turns to point the sign's way)
        CHOICES.append(('signs and symbols painted on the walls the drawing gives them, in black (white on a dark wall): a stencil has one colour and is a metre across; drawn in their own colours, 0.6 to 0.8 m', 'sign', len(self.signed)))
        if m.crawl:                                                            # the radiation sign beside each crawlway's hatch, on the room's side: the one side of its door that isn't the crawlway
            for n in m.crawl.WAYS:
                d = np.array(sorted(m.crawl.T(c) for c in m.crawl.WAYS[n]['door'])); c = tuple(int(v) for v in d[-1] + (0, 1, 0)); void = m.crawl.void[n]
                way = next(w for w in ((1, 0), (-1, 0), (0, 1), (0, -1)) if (d[0][0] + w[0], d[0][1], d[0][2] + w[1]) not in void and not m.has(m.body, (d[0][0] + w[0], d[0][1], d[0][2] + w[1])) and not any(inside(q['b'], (d[0][0] + w[0], d[0][1], d[0][2] + w[1])) for q in m.s.dev))
                side = (way[1], way[0]); spots = [(c[0] + i * side[0], c[1] - 1, c[2] + i * side[1]) for i in (1, -1)] + [c, (c[0], c[1] + 1, c[2])]      # beside it at a standing sleeper's eyes, or over it where something hangs there, or over the lamp that hangs over it
                c, face = next(((q, self.free(q, way)) for q in spots if q not in void and self.free(q, way)), (c, None))
                if face and self.lined: self.plates.append((self.game((c[0] + way[0], c[1], c[2] + way[1])), face, 'radiation')); self.signed[(c, face)] = 'radiation'      # a small plate of its own, so no sheet's edge cuts it
                elif face: self.stencil(c, face, 'radiation', LV.BLACK if np.dot(self.by[c]['paint'][face][0], (.3, .59, .11)) > 90 else LV.WHITE); self.signed[(c, face)] = 'radiation'
                else: gone.append(f'the radiation sign at the hatch of crawlway {n}: that wall is taken')
        if up: CHOICES.append(('one over another, as the wall is a block wide', 'sign', up))
        for g in gone: NOTES.append('NOT BUILT, sign: ' + g)

    # ---- the covering
    def linings(self):
        """The covering as covering.txt has it, each side by the room or the crawlway that sees it."""
        m, C = self.m, covering.Cover(); n_ = Counter()
        void = {n: {self.game(c) for c in m.crawl.void[n]} for n in m.crawl.WAYS} if m.crawl else {}
        hatch = {self.game(m.crawl.T(c)) for n in m.crawl.WAYS for c in m.crawl.WAYS[n]['door']} if m.crawl else set()
        whole = lambda c: c in self.blocks and self.blocks[c]['type'] in PLATING.values() and not self.blocks[c]['form']
        glass = lambda c: c in self.blocks and self.blocks[c]['type'] == PLATING[5]
        set_in = {self.game(tuple(l['c'])) for l in m.lamps if l.get('style') == 'c'}                    # a lamp set into a ceiling fills its cell
        leaf = {self.game(c) for d in m.s.doors if d['shut'] for c in cells(d.get('leaf', d['b']))}
        field = {(x, y, z) for a, e, _ in self.fields for x in range(min(a[0], e[0]), max(a[0], e[0]) + 1) for y in range(min(a[1], e[1]), max(a[1], e[1]) + 1) for z in range(min(a[2], e[2]), max(a[2], e[2]) + 1)}
        thin = rooms.FRAME + rooms.PIPE + rooms.JOINT                        # (one sees past these)
        names = [r['name'] for r in m.s.rooms]; lost = [n for n in C.rooms if n not in names] + [n for n, _, _ in C.at if n not in C.rooms]
        if lost: raise SystemExit(f'covering.txt: no room {lost}')
        boxes = {n: [self.game(c) for r in m.s.rooms if r['name'] == n for c in cells(r['b'])] for n in [*C.rooms, *(n for n in names if n not in C.rooms)]}
        self.sees, self.leaks = covering.reach(boxes, set_in | hatch | field | {c for v in void.values() for c in v}, leaf | {c for c, b in self.blocks.items() if b['type'] == PLATING[5] or b['type'] in PLATING.values() and b['form'] and b['form'] not in thin}, lambda c: not whole(c) or glass(c), {c for c in self.blocks if glass(c)})
        if self.leaks: raise SystemExit(f'covering: open to somewhere outside its box: {self.leaks}')
        for c in leaf:                                                          # the doorway of a room with no covering stays as it is too, so its neighbour's sheets end at their own side's corner
            for w in VEC.values():
                n = self.sees.get(tuple(int(v) for v in np.add(c, w)))
                if n and n not in C.rooms and c in self.sees: self.sees[c] = n
        def cover(p, face, word):
            b = self.blocks.get(p)
            if not b or not word: return
            if not (whole(p) and b['type'] != PLATING[5] or p in set_in and face != '-y'): return
            b.setdefault('lined', {})[face] = word; n_[('floor' if face == '+y' else 'overhead' if face == '-y' else 'heavy' if ':h' in word else 'smooth')] += 1
        odd = {n for n, v in void.items() if v - hatch} ^ set(C.lanes)
        if odd: raise SystemExit(f'covering.txt: these crawlways are there or in the file, not both: {sorted(odd)}')
        for n in C.lanes:
            low = min(c[1] for c in void[n]); own = sorted(void[n] - hatch); got = set(own)
            for c in own:                                                       # up past the pipes, the beams and the lamps over the lane, to the plates behind them
                for w in VEC.values():
                    e = tuple(int(v) for v in np.add(c, w)); b = self.blocks.get(e)
                    if e not in got and e not in hatch and b and (b['type'] in ('light', 'ladder') or b['form'] and b['type'] in PLATING.values()): got.add(e); own.append(e)
            for c in own:
                for face, w in VEC.items():
                    p = tuple(int(v) for v in np.subtract(c, w))
                    if face != '+y' or p[1] > low: cover(p, face, C.of(n, p, face))
        low = {n: min(c[1] for c in v) for n, v in boxes.items()}
        for c, n in sorted(self.sees.items()):
            if n not in C.rooms: continue
            for face, w in VEC.items():
                p = tuple(int(v) for v in np.subtract(c, w))
                if face != '+y' or p[1] <= low[n]: cover(p, face, C.of(n, p, face))                    # (a floor is what one walks on, a raised deck too; the top of a chest-high wall isn't)
        self.shaped(C, thin, n_)
        CHOICES.append(('sides covered: ' + ', '.join(f'{v} {k}' for k, v in n_.items()), 'covering', sum(n_.values())))
        CHOICES.append(('rooms with no covering, on purpose', 'bare', [n for n in names if n not in C.rooms]))

    def shaped(self, C, thin, n_):
        """The posts, beams, slopes and halves a room sees wear its sheets too, on every side of theirs that looks into it, their joints in line with the wall's. A foot's slope and the tops of things stay bare, as a floor's
        slopes do (its page, paper.md 33), and so do pipes, trusses, round things and stairs."""
        S = solids.Solids(load('prototypes/building/data/shapes.json')); bare = tuple(f for f in thin if f not in ('beam', 'quarter-post')) + ('cylinder', 'stairs', 'rail', 'cove', 'pipe'); mats = dict(TURNS)
        for p, b in sorted(self.blocks.items()):
            if b['type'] not in PLATING.values() or b['type'] == PLATING[5] or not b['form'] or b['form'].startswith(bare): continue
            for face, faces in S.wears(b['form'], mats[b['turn']]).items():
                room = None
                for n, edge in faces:
                    if n[1] > 1e-3: break                                    # (looks up: a foot, or a top)
                    ways = [tuple(int(v) for v in np.add(p, np.eye(3, dtype=int)[k] * (1 if n[k] > 0 else -1))) for k in range(3) if abs(n[k]) > 1e-3]
                    room = room or next((self.sees[c] for c in ways if c in self.sees), None) or (self.sees.get(p) if b['form'] in thin and not edge else None)
                else:
                    word = room in C.rooms and C.of(room, p, face)
                    if word: b.setdefault('lined', {})[face] = word; n_['on posts, beams and slopes'] += 1

    def to_field(self):
        """The metre of the bay's wall in the force field's plane takes what the wall beside it has in the end, its room's file read (mouth() did it for the drawn paint)."""
        for f in self.m.s.fields:
            b = f['b']
            for x, face in ((b[0] - 1, '+x'), (b[1], '-x')):
                for y in range(b[2], b[3]):
                    c, q = self.by.get((x, y, b[4])), self.by.get((x, y, b[4] - 1))
                    if c and q and q['paint'].get(face): c['paint'][face] = tuple(q['paint'][face][:3])

    def faces(self):
        """What the rooms' files say of single sides (their `face` lines): paint, and the covering on or off. Last, over the drawn paint and covering.txt."""
        named = {n: c for c, n in self.names.items()}; bad, done = [], {}; NONE = self.m.LV.NONE
        for p in getattr(self.m, 'plans', ()):
            for q in p.face:
                b = self.blocks.get(q['at']); f = q['side']; who = f"{p.id}.txt:{q['line']}: {q['at']} {f}"
                if b is None: bad.append(f'{who}: nothing stands there'); continue
                if (q['at'], f) in done: bad.append(f"{who}: said already, {done[q['at'], f]}"); continue
                done[q['at'], f] = who; plain = b['type'] in PLATING.values() and b['type'] != PLATING[5]
                if q['lined'] and not (plain and not b['form'] and re.fullmatch(r'..:[shc][01][0-3]|\+y:k00', q['lined'])): bad.append(f'{who}: {q["lined"]} on a {b["type"]} {b["form"]}'); continue
                if q['base']:
                    old = b['paint'].get(f)
                    if not (old and len(old) > 3) or not re.fullmatch('[0-9a-f]{6}', q['base']): bad.append(f"{who}: base={q['base']}: no line or sign is on it"); continue
                    b['paint'][f] = (tuple(int(q['base'][i:i + 2], 16) for i in (0, 2, 4)), *old[1:])
                if q['paint']:
                    if b['type'] == PLATING[5] or not (q['paint'] in named or re.fullmatch('[0-9a-f]{6}', q['paint'])): bad.append(f"{who}: no paint {q['paint']} there"); continue
                    old = b['paint'].get(f)
                    if old and len(old) > 3: bad.append(f'{who}: a {old[3]} is on it'); continue
                    c = named[q['paint']] if q['paint'] in named else tuple(int(q['paint'][i:i + 2], 16) for i in (0, 2, 4)); b['paint'][f] = (tuple(c), tuple(self.m.LV.BLACK), NONE)
                if self.lined:
                    if q['lined']: b.setdefault('lined', {})[f] = q['lined']
                    elif b.get('lined') and not b['form'] and b['type'] != PLATING[1]: b['lined'].pop(f, None)       # (a frame painted by its room keeps its sheets)
        if bad: raise SystemExit('a room\'s sides can\'t be as its file says:\n  ' + '\n  '.join(bad))
        if done: CHOICES.append(('sides painted or covered as their room\'s file says', 'side', len(done)))

    # ---- the text
    def paint_name(self, coat):
        base, accent, pat, sign, turn = (*coat, None, 0)[:5] if len(coat) == 3 else coat; LV = self.m.LV
        kinds = {LV.NONE: '', LV.STRIPE: 'stripes', LV.CHEV: 'chevrons', LV.CHECK: 'checker', LV.HAZ: 'hazard'}
        hx = lambda c: '%02x%02x%02x' % tuple(int(v) for v in c)
        nm = lambda c: self.names.get(tuple(c), hx(c))
        key = nm(base) if not kinds[pat] else f'{nm(base)}-{nm(accent)}-{kinds[pat]}'
        if sign:                                                              # (its colour is the second one: a face with a sign has no pattern)
            key += f'-{sign}' + (f'-{turn}' if turn else '') + f'-{nm(accent)}'
            if key not in self.paints: self.paints[key] = f'paint {key} base={hx(base)}' + ('' if hx(accent) == '2b2d42' else f' accent={hx(accent)}') + f' stencil={sign}' + (f':{turn * 90}' if turn else '')
        if key not in self.paints: self.paints[key] = f'paint {key} base={hx(base)}' + ('' if not kinds[pat] or hx(accent) == '2b2d42' else f' accent={hx(accent)}') + (f' pattern={kinds[pat]}' if kinds[pat] else '')
        return key

    def text(self):
        order = sorted(self.blocks, key=lambda p: (p[1], p[2], p[0]))
        tails = []
        for p in order:
            b = self.blocks[p]; t = b['type'] + (f" {b['form']}" if b['form'] else '') + (f" rot={b['turn']}" if b['turn'] != '+y-z' else '')
            n = [self.paint_name(b['paint'][f]) if f in b['paint'] else '-' for f in FACES]
            if len(set(n)) > 1: t += ' paint=' + ','.join(n)
            elif n[0] != '-': t += ' paint=' + n[0]
            tails.append(t + (f" {b['tail']}" if b['tail'] else '') + (' lined=' + ','.join(b['lined'][f] for f in FACES if f in b['lined']) if b.get('lined') else ''))
        src = open(os.path.join(REPO, 'prototypes/building/src/Structures/Blueprint.cs'), encoding='utf-8-sig').read()
        head = re.findall(r'Line\("(# .*?)"\);', src)                         # the game's own first lines, so its save of this file is this file
        out = list(head)
        out += ['schema galhack.blueprint', 'version 1', f'name "{NAME}"', 'grid 1m', 'mode flight', 'gravity on', 'bar ' + ' '.join(BAR), '']
        if self.m.dress: self.m.dress.lines(self)                               # (their paints are named with the rest)
        LV = self.m.LV; ink = {n: self.paint_name(((0xd8, 0xd3, 0xc6), LV.BLACK, LV.NONE, n, 0)) for n in sorted({q[2] for q in self.plates})}
        coat = lambda q: '-' if q[0] is None and q[2] is None else self.paint_name((q[2] or BOARD[0], BOARD[1], LV.NONE, q[0], q[1])); hung = [(c, face, piece, ','.join((*map(coat, places), *'------')[:6])) for c, face, piece, places in self.boards]
        out += [self.paints[k] for k in self.paints] + ['']
        i = 0
        while i < len(order):
            j = i + 1; x, y, z = order[i]
            while j < len(order) and order[j] == (x + j - i, y, z) and tails[j] == tails[i]: j += 1
            out.append(f"block {x if j - i == 1 else f'{x}..{x + j - i - 1}'} {y} {z} {tails[i]}"); i = j
        for a, e, tier in self.fields:
            r = [f'{min(a[k], e[k])}' if a[k] == e[k] else f'{min(a[k], e[k])}..{max(a[k], e[k])}' for k in range(3)]
            out.append(f"field {' '.join(r)} {tier}")
        if self.m.dress: out += self.m.dress.lines(self)
        out += [f'deco sign-plate {c[0]} {c[1]} {c[2]} on={face} paint={ink[n]}' for c, face, n in sorted(self.plates, key=lambda q: (q[0][1], q[0][2], q[0][0]))]
        out += [f'deco {piece} {c[0]} {c[1]} {c[2]} on={face} paint={coats}' for c, face, piece, coats in sorted(hung, key=lambda q: (q[0][1], q[0][2], q[0][0]))]
        return '\n'.join(out) + '\n'


def told(s):
    """What the game's own test holds the built ship against (FrigateTest.json): the drawn rooms in the blueprint's cells, and the drawing's sums."""
    import json, plan
    m, cat = s.m, s.cat; PL = m.PL; V = np.zeros(m.best.shape)
    for k in set(m.best[m.body].tolist()): V[m.best == k] = PL.vol(k)
    blocks = float((np.array(PL.W)[m.P] * V * m.body).sum()); dev = sum(cat[d['id']].get('mass', 0) for d in m.s.dev)
    # the ramp and the doors, which its sums leave out: half a block for each column's slope pair
    more = sum(cat[b['type']].get('mass', 0) for b in s.blocks.values() if b['src'] == 'door') + sum(np.array(PL.W)[OUTER] * {'slope-2-high': .75, 'slope-2-low': .25}.get(b['form'], 1) for b in s.blocks.values() if b['src'] == 'ramp')
    if m.dress: more += sum(np.array(PL.W)[1] * dress.VOL[q['form']] for r in m.dress.rooms for q in r.shape)
    more += sum(np.array(PL.W)[next(k for k, v in PLATING.items() if v == q['type'])] * rooms.SOLID(sys.modules[__name__]).volume(q['form']) for q in m.trims)
    empty = blocks + dev + more; hold = sum(cat[d['id']].get('storage', 0) for d in m.s.dev if d['id'].startswith('container')); craft = 45
    up = sum(cat[d['id']]['thrust'] for d in m.s.dev if d['id'].startswith('thruster') and d['face'] == 'y-'); q = plan.sheet(m.s, 0); full = empty + craft + hold * .001
    fig = dict(empty=round(empty, 1), craft=craft, full=round(full, 1), liftEmpty=round(up / empty / 9.81, 3), liftFull=round(up / full / 9.81, 3), cargo=hold, powerMW=round(q['genMW'], 2), bankMW=round(q['bank'], 2))
    box = lambda b: [b[0], b[1] - 1, b[2], b[3] - 1, s.core[4] - b[5] + 1, s.core[4] - b[4]]
    spaces = ',\n'.join('    ' + json.dumps(dict(name=r['name'], deck=r['deck'], box=[int(v) for v in box(r['b'])])) for r in m.s.rooms)
    views = ',\n'.join('    ' + json.dumps(dict(name=r.name, stand=[c[0], c[1], s.core[4] - c[2]], look=[round(float(v), 2) for v in (p[0] - .5, p[1] - .5, s.core[4] + .5 - p[2])])) for r in (m.dress.rooms if m.dress else []) for c, p in r.view)   # where each room's picture is taken from
    joined = [list(q) for p in m.plans for q in p.joined]                       # rooms that are one open space on purpose: each is lit by both rooms' lamps
    parked = ',\n'.join('    ' + json.dumps(dict(name=c['name'], box=[int(v) for v in box(c['b'])])) for c in m.s.craft)
    return '{\n  "figures": ' + json.dumps(fig) + ',\n  "craft": [\n' + parked + '\n  ],\n  "rooms": [\n' + spaces + '\n  ],\n' + f'  "decos": {(len(m.dress.decos) if m.dress else 0) + len(s.plates) + len(s.boards)},\n  "joined": ' + json.dumps(joined) + ',\n  "views": [\n' + views + '\n  ]\n}\n'


ABOUT = '''# Frigate, open bay: the wide frigate and carrier, one bay for three small ships behind a force field.
# Written by tools/frigate-wide/export.py from the designer's drawn model; run it again rather than edit this. check.py proves it.
'''


def main():
    a = argparse.ArgumentParser()
    a.add_argument('--model', default='F:/Galhack test/frigate/scripts-hullA')
    a.add_argument('--out', default=os.path.join(REPO, 'prototypes/slice/data/blueprints/frigate-wide.gbp'))
    a.add_argument('--signs', action='store_true', help='the signs and floor lines')
    a.add_argument('--levels', action='store_true', help='each lamp at its drawn brightness')
    a.add_argument('--lined', action='store_true', help='the walls\' covering and the small sign plates')
    a.add_argument('--test', help='where to write what the game\'s test holds it against (prototypes/slice/tests/FrigateTest.json)')
    a = a.parse_args()
    if a.test: a.test = os.path.abspath(a.test)
    out = os.path.abspath(a.out)
    m = Model(a.model); s = Ship(m, a.signs, a.levels, a.lined); t = ABOUT + s.text()
    with open(out, 'w', encoding='utf-8', newline='\n') as f: f.write(t)
    if a.test:
        with open(os.path.abspath(a.test), 'w', encoding='utf-8', newline='\n') as f: f.write(told(s))
    from collections import Counter
    n = Counter(b['src'] for b in s.blocks.values())
    print(f'{out}\n{len(s.blocks)} blocks: ' + ', '.join(f'{v} {k}' for k, v in n.items()) + f'; {len(s.paints)} paints, {len(t.splitlines())} lines')
    if m.resized: print('sizes other than the ones it was drawn with:', m.resized)
    print(f'sides both drawings show in two colours, the deck\'s taken: {s.over}; sides with two colours in one drawing: {len(s.split)} {s.split[:6]}')
    print('chosen where the drawings leave it open:')
    seen = {}
    for why, i, c in CHOICES: seen.setdefault(why, []).append((i, c))
    for why, v in seen.items(): print(f'  - {why}: ' + (f'{v[0][1]}' if len(v) == 1 else f'{len(v)}, ' + ', '.join(f'{k} {n}' for k, n in Counter(i for i, _ in v).items())))
    for x in NOTES: print('  !', x)


if __name__ == '__main__': main()
