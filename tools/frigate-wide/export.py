"""Writes the open bay frigate's blueprint from its drawn model (T7.39, queue item 8).

    python tools/frigate-wide/export.py --model "F:/Galhack test/frigate/scripts-10m" [--out file.gbp] [--signs] [--levels]

The model is the designer's own scripts: the hull form (wideform, form), the plan (frigates), the plating (plating), the paint
(livery, livery_in) and the lamps (lights). Nothing of the ship is typed in here: no height, count, cell or colour. A change to the
model is picked up by a rerun, and check.py compares the file it writes with the model again, by other maths.

What the drawings leave open is chosen by a rule below, each one said in its own words in CHOICES and printed with the file.

Cells: the model has x port- starboard+, y up, z from the stern to the bow; the game has x right, y up, -z forward. So z turns over
(game z = the core's z - z, the core on z 0) and x and y stay: port stays port.
"""
import argparse, contextlib, io, itertools, json, os, re, sys
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
NAME = 'Frigate, open bay'
FIELD_TIER = 'force-field-t3'   # the drawings name no tier: the ship's shield, generators and holds are T3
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


def closest(n):
    """The face a slanted side takes its paint from (Dirs.Closest)."""
    a = np.abs(n)
    if a[1] >= a[0] - 1e-3 and a[1] >= a[2] - 1e-3: return '+y' if n[1] >= 0 else '-y'
    if a[2] >= a[0] - 1e-3: return '+z' if n[2] >= 0 else '-z'
    return '+x' if n[0] >= 0 else '-x'


class Model:
    """The drawn ship, read once from its scripts."""

    def __init__(self, folder):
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
        self.scene, self.decks = self._paint()
        sys.argv = argv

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
        return next((r for r in self.s.rooms if inside(r['b'], c)), None)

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
            r = self.room(d)
            for w in ((0, 0, 1), (0, 0, -1), (1, 0, 0), (-1, 0, 0)):
                on, off = tuple(np.array(c) - w), tuple(np.array(c) + w)
                if self.solid(on, w) and inside((*r['b'][:2], -99, 99, *r['b'][4:]), off) and off not in self.taken:
                    say('a ladder hangs on the shaft wall that leaves the free floor before it'); return self.hung(g(w))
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
    def __init__(self, m, signs=False, levels=False):
        self.m, self.cat, self.hull = m, catalogue(), Hull()
        self.core = next(d for d in m.s.dev if d['id'] == 'core')['b']
        self.blocks, self.fields, self.paints = {}, [], {}
        self.levels = levels
        self.hulls(); self.ramps(); self.field(); self.devices(); self.doors(); self.lamps(); self.coats()
        if signs: raise SystemExit('signs and floor lines: the named stencils are not on this tree yet (proto/painted-signs)')
        CHOICES.append(('signs, direction signs and floor lines are off until the named stencils merge (proto/painted-signs)', 'off', len(m.sig.tiles) + len(m.sig.shows)))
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
            if c in nav and i == 'light': tail = f"light={nav[c].lstrip('#')}:steady:0.5:0"
            self.put(anchor(self.cat[i], turn, self.low(d['b'])), i, form, turn, 'device', tail, cell=c)

    def doors(self):
        """A door block in every doorway one fits; the grav shaft's own mouths stay open, and so does a doorway no door is made for."""
        have = {}
        for i, t in self.cat.items():
            if t.get('function') == 'door' and i.startswith('door-plain'): have[tuple(t['size'][:2])] = i
        self.open = []
        shaft = [r['b'] for r in self.m.s.rooms if r['kind'] == 'shaft']
        for d in self.m.s.doors:
            b = d['b']; along = 0 if self.through(b) else 2
            w, h = (b[5] - b[4], b[3] - b[2]) if along == 0 else (b[1] - b[0], b[3] - b[2])
            deep = b[1] - b[0] if along == 0 else b[5] - b[4]
            grown = (b[0] - 1, b[1] + 1, b[2], b[3], b[4] - 1, b[5] + 1)
            mouth = any(all(grown[2 * k] < q[2 * k + 1] and q[2 * k] < grown[2 * k + 1] for k in range(3)) and self.touch(b, q) for q in shaft)
            i = have.get((w, h))
            if mouth or not i or deep != 1: self.open.append((d['deck'], b, 'the shaft\'s mouth' if mouth else f'no {w} by {h} door')); continue
            turn = next(n for n, q in TURNS if tuple(q[:, 1]) == (0, 1, 0) and abs(q[along, 2]) == 1)
            self.put(anchor(self.cat[i], turn, self.low(b)), i, turn=turn, src='door', cell=(b[0], b[2], b[4]))
        for w in sorted({o[2] for o in self.open}): CHOICES.append((f'an open doorway, no door: {w}', 'door', [o[:2] for o in self.open if o[2] == w]))
        CHOICES.append(('every other drawn doorway has a door, shut', 'door', len(self.m.s.doors) - len(self.open)))

    @staticmethod
    def touch(b, q):
        """Two boxes share a side (not only an edge)."""
        gap = [max(b[2 * k], q[2 * k]) - min(b[2 * k + 1], q[2 * k + 1]) for k in range(3)]
        return sum(g == 0 for g in gap) == 1 and all(g <= 0 for g in gap)

    def through(self, b):
        """The doorway is walked through along x."""
        m = self.m
        free = lambda c: not m.has(m.body, c)
        x = free((b[0] - 1, b[2], b[4])) and free((b[1], b[2], b[4])); z = free((b[0], b[2], b[4] - 1)) and free((b[0], b[2], b[5]))
        if x == z: raise SystemExit(f'doorway {b}: can\'t tell which way it is walked through')
        return x

    def lamps(self):
        src = open(os.path.join(REPO, 'prototypes/building/src/Structures/LightSettings.cs'), encoding='utf-8-sig').read()
        have = re.search(r'LevelNames = \{(.*?)\}', src); have = re.findall(r'"(\w+)"', have.group(1)) if have else []
        if self.levels and not have: raise SystemExit('lamp levels: not on this tree yet (proto/daylit)')
        flood = [l['c'] for l in self.m.lamps if l['level'] == 'FLOOD']
        if flood: CHOICES.append(('lamps drawn at FLOOD, a step the game hasn\'t got (asked of PLANNING), are BRIGHT' + ('' if self.levels else ' once levels are on'), 'light', len(flood)))
        for l in self.m.lamps:
            tail = ''; level = 'BRIGHT' if l['level'] == 'FLOOD' and 'FLOOD' not in have else l['level']
            step = have.index(level) - have.index('NORMAL') if self.levels else 0
            if step: tail = f"light={self.cat['light']['glow']}:steady:0.5:0:{step}"
            self.put(self.game(l['c']), 'light', turn=self.turner.hung((0, -1, 0)), src='lamp', tail=tail, cell=tuple(l['c']))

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
        self.ramp_coat(out)
        for (c, f), coat in out.items(): self.by[c]['paint'][f] = coat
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
                for f, v in VEC.items():
                    v = tuple(np.array(v) * FLIP); w = tuple(np.array(c) + v)                  # the block on that side, painted on the face looking back
                    if inside(b, w) or not usable(w): continue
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

    # ---- the text
    def paint_name(self, coat):
        base, accent, pat = coat; LV = self.m.LV
        kinds = {LV.NONE: '', LV.STRIPE: 'stripes', LV.CHEV: 'chevrons', LV.CHECK: 'checker', LV.HAZ: 'hazard'}
        hx = lambda c: '%02x%02x%02x' % tuple(int(v) for v in c)
        nm = lambda c: self.names.get(tuple(c), hx(c))
        key = nm(base) if not kinds[pat] else f'{nm(base)}-{nm(accent)}-{kinds[pat]}'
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
            tails.append(t + (f" {b['tail']}" if b['tail'] else ''))
        src = open(os.path.join(REPO, 'prototypes/building/src/Structures/Blueprint.cs'), encoding='utf-8-sig').read()
        head = re.findall(r'Line\("(# .*?)"\);', src)                         # the game's own first lines, so its save of this file is this file
        out = list(head)
        out += ['schema galhack.blueprint', 'version 1', f'name "{NAME}"', 'grid 1m', 'mode flight', 'gravity on', '']
        out += [self.paints[k] for k in self.paints] + ['']
        i = 0
        while i < len(order):
            j = i + 1; x, y, z = order[i]
            while j < len(order) and order[j] == (x + j - i, y, z) and tails[j] == tails[i]: j += 1
            out.append(f"block {x if j - i == 1 else f'{x}..{x + j - i - 1}'} {y} {z} {tails[i]}"); i = j
        for a, e, tier in self.fields:
            r = [f'{min(a[k], e[k])}' if a[k] == e[k] else f'{min(a[k], e[k])}..{max(a[k], e[k])}' for k in range(3)]
            out.append(f"field {' '.join(r)} {tier}")
        return '\n'.join(out) + '\n'


ABOUT = '''# Frigate, open bay: the wide frigate and carrier, one bay for three small ships behind a force field.
# Written by tools/frigate-wide/export.py from the designer's drawn model; run it again rather than edit this. check.py proves it.
'''


def main():
    a = argparse.ArgumentParser()
    a.add_argument('--model', default='F:/Galhack test/frigate/scripts-10m')
    a.add_argument('--out', default=os.path.join(REPO, 'prototypes/slice/data/blueprints/frigate-wide.gbp'))
    a.add_argument('--signs', action='store_true', help='the signs and floor lines (proto/painted-signs)')
    a.add_argument('--levels', action='store_true', help='each lamp at its drawn brightness (proto/daylit)')
    a = a.parse_args()
    out = os.path.abspath(a.out)
    m = Model(a.model); s = Ship(m, a.signs, a.levels); t = ABOUT + s.text()
    with open(out, 'w', encoding='utf-8', newline='\n') as f: f.write(t)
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
