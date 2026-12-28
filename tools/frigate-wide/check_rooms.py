"""check.py's rows for the agreed rooms (rooms/*.txt): each file read again here, by itself, and the ship held against it; which way the backs face; and
whether a body gets to everything. The body walks the ship's own solids, a tenth of a metre at a time, with every door open.
"""
import glob, os, shlex
from collections import Counter
import numpy as np
from scipy import ndimage
import export as X, solids

FREE = {'seat': 'at its table or desk', 'office-chair': 'at its desk', 'command-chair': 'faces the bow by rule, stands free'}
NONE = {'core', 'planter', 'bin', 'rug', 'holo-table', 'ladder', 'grav-lift', 'light'}                          # alike from all sides, or worked from all of them (a table too)
# Backs that aren't on a wall or another back, and taken as they are (the coordinator, 24 Dec), by their low corner in the ship's cells. Anything else fails.
TAKEN = {('container-t3', (-27, 2, -13)): 'the hold\'s container pair, both facing the bow as the page has them', ('capacitor-t2', (10, 2, 5)): 'the drive room\'s small capacitor, beside the gyro',
         **{('bed', (26, 7, z)): f'cabin {n}\'s bed, its head against the foot of the sloped wall' for n, z in ((1, -6), (2, -11), (3, -16), (4, -22))}}
SHUT = {('container-t3', (-27, 2, -9)): 'the hold\'s container pair: its front is shut by the one before it'}       # the same ruling, seen from the front
READ = 'display-'        # read, never worked: what counts is somebody standing before it with a clear look at it, not against it
OFF = .05                                                                   # how far a piece may stand off the wall its back is on, m (PLANNING, 25 Dec)
LOOK = {'toilet': 'its bowl and tank', 'gas-cylinders': '', 'valve-assembly': ''}     # looks known to stand further off: said by name each run, until the ship furniture job mends them
BENCH = {(10, 13, -24), (11, 13, -24), (6, 13, -16), (6, 13, -15)}            # the ready room's four, which stand half a metre off their wall: named, not touched
DECO = {'gas-cylinders': .28, 'valve-assembly': .28}      # decorations stand in the middle of their cells: measured from their drawings, 24 Dec
N, HALF, TALL, STEP = 10, 3, 18, 5                                          # voxels a metre; half the body's width beside its own voxel (0.7 m), its height, the step it takes
DECKS = {1: (1, 11, 'Open bay'), 2: (6, 11, 'Bay gallery'), 3: (12, 17, 'Corridor')}                             # what each walk takes in, and where it starts


def hit(a, b): return all(a[2 * k] < b[2 * k + 1] and b[2 * k] < a[2 * k + 1] for k in range(3))
def span(s): a, _, b = s.partition('..'); return range(int(a), int(b or a) + 1)


def asked():
    """{file: dict(room, out, put, box, gone)}, every cell in the ship file's frame."""
    o = {}
    for p in sorted(glob.glob(os.path.join(X.HERE, 'rooms', '*.txt'))):
        q = o[os.path.splitext(os.path.basename(p))[0]] = dict(room=None, out=[], put=[], box=[], gone=[], joined=[], face=[], door=[])
        for line in open(p, encoding='utf-8'):
            t = shlex.split(line, comments=True)
            if not t: continue
            if t[0] == 'in': q['room'] = t[1]
            elif t[0] in ('box', 'gone'): q[t[0]].append(t[1])
            elif t[0] == 'joined': q['joined'].append({t[1], t[2]})
            elif t[0] == 'door': q['door'].append((tuple(int(v) for v in t[1:4]), tuple(int(v) for v in t[4:7])))
            elif t[0] == 'face':
                kv = dict(v.split('=', 1) for v in t[5:])
                for c in ((x, y, z) for x in span(t[1]) for y in span(t[2]) for z in span(t[3])): q['face'] += [(c, f, kv.get('paint'), kv.get('lined'), kv.get('base')) for f in (X.FACES if t[4] == 'all' else [t[4]])]
            elif t[0] in ('out', 'block'):
                kv = dict(v.split('=', 1) for v in t[5:] if '=' in v); w = [v for v in t[5:] if '=' not in v]
                for y in span(t[2]):
                    for z in span(t[3]):
                        for x in span(t[1]): q['out' if t[0] == 'out' else 'put'].append(dict(at=(x, y, z), type=t[4], form=w[0] if w else '', rot=kv.get('rot', '+y-z'), light=kv.get('light')))
    return o


class Rooms:
    def __init__(self, m, before, blocks, full, turn, pts, cat, back, row):
        """before: what stood in each drawn cell before the rooms went in (rooms.standing); full: the file's own cells, in the drawing's frame."""
        self.m, self.before, self.blocks, self.full, self.turn, self.pts, self.cat, self.back, self.row = m, before, blocks, full, turn, pts, cat, back, row
        self.S = solids.Solids(X.load('prototypes/building/data/shapes.json')); self.files = asked(); self.said = []
        q = m.s.rooms; names = {f['room'] for f in self.files.values()} | {b for f in self.files.values() for b in f['box']}
        self.rooms = [r for r in q if r['name'] in names]; self.kept = {}

    def side(self, b, R):
        """The sides of its cell a thin shape reaches, in the drawing's frame."""
        return {tuple(int(v) for v in R @ np.array(solids.SIDE[k]) * X.FLIP) for k in self.S.sides(b['form'])}

    def whole(self, c, w):
        """How much of its cell's side w the block at c covers."""
        b = self.full.get(c)
        if b is None or b['type'] not in X.PLATING.values(): return 0
        if not b['form']: return 1
        a = next(i for i in range(3) if w[i]); u = (np.arange(8) + .5) / 8 - .5; g = np.array(np.meshgrid(u, u)).reshape(2, -1).T; p = np.insert(g, a, w[a] * .499, axis=1)
        return self.S.holds(b['form'], (p * X.FLIP) @ self.turn[b['rot']]).mean()

    def low(self, b): x = b['box']; return tuple(int(v) for v in self.back((x[0], x[2], x[5] - 1)))    # a device's low corner, in the ship's cells

    def sides(self, paints):
        """The sides a room's file says for itself (its `face` lines), and the row that holds them."""
        at = {b['at']: b for b in self.blocks}; own = {}; bad = []; any_ = any(b['lined'] for b in self.blocks)
        for n, f in self.files.items():
            for c, side, paint, lined, base in f['face']:
                b = at.get(c); own[c, side] = n
                if b is None: bad.append((n, c, 'nothing there')); continue
                has = paints.get(b['paint'][X.FACES.index(side)], {})
                if paint and (has.get('base') != (paints[paint]['base'] if paint in paints else paint) or 'stencil' in has or 'pattern' in has): bad.append((n, c, side, paint, has))
                if base and (has.get('base') != base or 'stencil' not in has): bad.append((n, c, side, 'base', base, has))
                frame = b['type'] in X.PLATING.values() and (b['form'] or b['type'] == X.PLATING[1])                 # (a frame its room only paints wears the room's sheets under that paint: export.py, shaped)
                if any_ and b['lined'].get(side) != (lined[3:] if lined else None) and (lined or not frame): bad.append((n, c, side, lined, b['lined'].get(side)))
        if own: self.row('every side a room\'s file paints or covers is as it says', not bad, f"{', '.join(f'{k} {v}' for k, v in Counter(own.values()).items())} {bad[:4]}")
        return own

    # ---- the files
    def built(self):
        """A row a room: what its page takes out is gone, what it puts in stands there, turned and lit as it says."""
        at = {b['at']: b for b in self.blocks}; deco = {(t[1], tuple(int(v) for v in t[2:5])) for t in (l.split() for l in open(self.file, encoding='utf-8') if l.startswith('deco '))}; named = set()
        plate = set(X.PLATING.values())
        for n, f in self.files.items():
            poor, new = [], set()
            for q in f['put']:
                b = at.get(q['at']); lit = lambda v: None if not v or v == f"{self.cat['light']['glow']}:steady:0.5:0" else v; R = self.turn[q['rot']]; new |= {self.back(q['at'])} if q['type'] in plate else {self.back(tuple(np.array(q['at']) + R @ np.array(k))) for k in np.ndindex(*X.size_of(self.cat[q['type']]))}
                if b is None or b['type'] != q['type']: poor.append((q['at'], q['type'], 'not there')); continue
                same = (b['form'] or 'a') == (q['form'] or 'a') and b['rot'] == q['rot']   # (a piece's first look, a, stands in the game's own file by name)
                if q['type'] in plate and (q['form'] or 'cube') in self.pts: same = X.corners(self.pts[q['form'] or 'cube'] @ R.T * X.FLIP) == X.corners(self.pts[b['form'] or 'cube'] @ self.turn[b['rot']].T * X.FLIP)
                if not same or lit(b['light']) != lit(q['light']): poor.append((q['at'], q['type'], 'stands or shines otherwise', b['form'], b['rot'], b['light']))
            for q in f['out']:
                c = self.back(q['at'])
                if q['type'] == 'deco': poor += [(q['at'], q['form'], 'still there')] if (q['form'], q['at']) in deco else []
                elif c in self.full and c not in new and not any(q['at'] == p['at'] for g in self.files.values() for p in g['put']): poor.append((q['at'], q['type'], 'still there'))
                k = self.before.get(c); named |= set(X.cells(k[1].get('leaf', k[1]['b']))) if k and isinstance(k[1], dict) and 'b' in k[1] else {c}
            for a, b in f['door']:                                              # a door moved along its wall: it stands at the second cell, as wide and as turned, and the wall it came into where it stood
                k = self.before.get(self.back(a)); d = at.get(b); gone = {c for c, v in self.before.items() if k and k[0] == 'door' and v[1] is k[1]}; now = {tuple(c[i] + self.back(b)[i] - self.back(a)[i] for i in range(3)) for c in gone}
                if not gone or d is None or not d['type'].startswith('door-') or set(X.cells(d['box'])) != now: poor.append((b, 'no such door there', d and d['type']))
                kinds = lambda cs, of: sorted(of(c) for c in cs)
                if kinds(gone - now, lambda c: self.full[c]['type'] if c in self.full else '') != kinds(now - gone, lambda c: self.before[c][1] if c in self.before and self.before[c][0] == 'hull' else '-'): poor.append((a, 'the wall it came into is not where it stood'))
                named |= gone | now
            named |= new; self.row(f"{f['room'] or n}: as its file says ({n}.txt)", not poor, f"{len(f['out'])} out, {len(f['put'])} in{', its door moved' if f['door'] else ''} {poor[:4]}")
        # and nothing anywhere else
        def was(c):
            k, v = self.before[c]
            if k == 'hull': return v, int(self.mask[c])
            if k == 'shape': return X.PLATING[1], v['form']
            return ('light', '') if k == 'lamp' else ('door', '') if k == 'door' else (v['id'], tuple(v['b']))
        def now(c):
            b = self.full[c]
            if b['type'] in plate: return (b['type'], b['mask']) if 'pts' in b else (b['type'], b['form'])
            return ('light', '') if b['type'] == 'light' and tuple(b['box'][::2]) in self.lamps else ('door', '') if b['type'].startswith('door-') else (b['type'], tuple(b['box']))
        before = {c for c, k in self.before.items() if k[0] != 'deco'}; s = self.m.s; skip = {c for x0, x1, z0, z1, _ in s.ramps for c in X.cells((x0, x1, s.fields[0]['b'][2] - (z1 - z0) // 2, s.fields[0]['b'][2], z0, z1))}
        mouth = s.fields[0]['b']; other = [c for c in before | set(self.full) if c not in skip and not X.inside((mouth[0] - 1, mouth[1] + 1, mouth[2] - 1, mouth[3] + 1, mouth[4] - 1, mouth[5] + 1), c) and (c in before) + (c in self.full) and not (c in before and c in self.full and was(c) == now(c))]
        self.row('every block that isn\'t as the scripts draw it is in a room\'s file', set(other) <= named, f'{len(other)} cells changed, {len(named)} named {[self.back(c) for c in set(other) - named][:4]}')

    # ---- backs
    def pieces(self):
        """Every piece standing in a changed room."""
        put = {(q['type'], q['at']) for f in self.files.values() for q in f['put']}
        return [b for b in self.blocks if 'box' in b and b['type'] not in ('light', 'ladder', 'grav-lift') and not b['type'].startswith(('door-', 'forcefield')) and ((b['type'], b['at']) in put or any(X.inside(r['b'], c) for r in self.rooms for c in b['cells'][:1]))]

    def faces(self, b):
        """(the ways its backs look, the ways it is used from): a type's front is its -z unless its living data names the side it is used from."""
        R = self.turn[b['rot']]; g = lambda k: tuple(int(v) for v in R @ np.array(X.VEC[k]) * X.FLIP); t = self.cat[b['type']]; use = [g(k) for k in (t.get('living') or {}).get('use') or ['-z']]
        sofa = b['type'] == 'bench' and b['form'] == 'c'                         # the one bench with a backrest
        if b['type'] in NONE or b['type'] == 'bench' and not sofa or 'table' in b['type']: return [], [g(k) for k in ('+x', '-x', '+z', '-z')]
        if not sofa and t.get('function') in ('seat', 'bench', 'command-chair') or 'chair' in b['type']: use = [g(k) for k in ('+x', '-x', '+z', '-z')]
        return [('back', g('+z'))] + ([('long side', tuple(-v for v in use[0]))] if b['type'] == 'bed' else [('tiled side', g('+x'))] if b['type'] == 'shower' else []), use

    def backs(self):
        poor, taken, free, n = [], [], Counter(), 0
        for b in self.pieces():
            bs, _ = self.faces(b); me = set(b['cells']); n += bool(bs)
            if b['type'] in FREE: free[b['type']] += 1; continue
            for name, w in bs:
                for c in sorted({tuple(np.array(c) + w) for c in me} - me):
                    c = tuple(int(v) for v in c)
                    if self.whole(c, tuple(-v for v in w)) >= .99: continue
                    o = self.full.get(c)
                    if o is not None and 'box' in o and any(q == tuple(-v for v in w) for _, q in self.faces(o)[0]): continue
                    k = (b['type'], self.low(b)); (taken if k in TAKEN else poor).append((*k, name) if k not in TAKEN else k); break
        gone = [k for k in TAKEN if k not in taken]
        self.row('Backs: every piece\'s back in the changed rooms on a wall, on glass or against another back', not poor, f'{n} pieces with a back {poor[:6]}')
        print('  taken as they are, by name: ' + '; '.join(f'{k[0]} {k[1]}, {TAKEN[k]}' for k in dict.fromkeys(taken)) + ('' if not gone else f' (no longer needed: {gone})')); print('  chairs, their backs to the room: ' + ', '.join(f'{k} {v}, {FREE[k]}' for k, v in free.items()))

    def gaps(self):
        """How far each piece aboard stands from the wall its back is on, the drawn look against the back of its own cells (gaps.txt)."""
        far = {}; poor, known, bench, n = [], {}, [], 0
        for l in open(os.path.join(X.HERE, 'gaps.txt'), encoding='utf-8'):
            if l[0] != '#': i, s, g = l.split(); far.update({(i, k): float(g) for k in s})
        def put(i, at, room, g):
            if g > OFF + 1e-9: (known.setdefault(i, []) if i in LOOK else poor).append((i, at, room, g) if i not in LOOK else (at, room, g))
        for r in self.m.s.rooms:
            for b in self.blocks:
                if 'box' not in b or b['type'] in ('light', 'ladder', 'grav-lift') or b['type'] in FREE or b['type'].startswith(('door-', 'forcefield', 'thruster')) or not X.inside(r['b'], b['cells'][0]): continue
                if b['type'] == 'bench' and b['form'] != 'c':                 # no backrest, so no back: it stands flat on its wall either way round, its seat the front half of its cell
                    c = b['cells'][0]; f = b['front']; flat = self.whole(tuple(int(v) for v in np.array(c) + f), tuple(-v for v in f)) >= .99; near = self.whole(tuple(int(v) for v in np.array(c) - f), f) > 0; n += 1
                    if near and not flat: (bench if self.low(b) in BENCH else poor).append((b['type'], self.low(b), r['name'], far['bench', 'a']))
                    continue
                w = next((q for k, q in self.faces(b)[0] if k == 'back'), None)
                if w is None or not any(self.whole(tuple(int(v) for v in np.array(c) + w), tuple(-v for v in w)) > 0 for c in b['cells']): continue
                n += 1; k = (b['type'], b['form'] or 'a')
                if k not in far: poor.append((*k, self.low(b), r['name'], 'not measured')); continue
                put(b['type'], self.low(b), r['name'], far[k])
            for q in self.m.dress.rooms:
                for d in q.deco:
                    if q.name == r['name'] and d['id'] in DECO: n += 1; x = d['b']; put(d['id'], tuple(int(v) for v in self.back((x[0], x[2], x[5] - 1))), r['name'], DECO[d['id']])
        self.row('Backs: no piece more than 5 cm off the wall its back is on, but for the looks known to', not poor, f'{n} pieces aboard {poor[:6]}')
        if bench: print('  known, not touched: bench 0.50 m off: ' + '; '.join(f'{r} {a}' for _, a, r, _ in bench))
        for i, v in known.items(): print(f'  known, until its look is mended: {i} {v[0][2]:.2f} m off' + (f' ({LOOK[i]})' if LOOK[i] else '') + ': ' + '; '.join(f'{r} {a}' for a, r, _ in v))

    # ---- ways
    def walk(self, deck):
        """The places a body's middle gets to on a deck, from its corridor or the bay: (a grid of feet, a tenth of a metre a step; the cell its corner is)."""
        if deck in self.kept: return self.kept[deck]
        y0, y1, start = DECKS[deck]; a = [min(c[k] for c in self.full) for k in (0, 2)]; e = [max(c[k] for c in self.full) + 1 for k in (0, 2)]
        V = np.zeros(((e[0] - a[0]) * N, (y1 - y0) * N, (e[1] - a[1]) * N), np.uint8); u = (np.arange(N) + .5) / N - .5; p = np.stack(np.meshgrid(u, u, u, indexing='ij'), -1).reshape(-1, 3); shape = {}
        for c, b in self.full.items():
            if not y0 <= c[1] < y1 or b['type'].startswith(('door-', 'forcefield')) or b['type'] in ('light', 'ladder', 'grav-lift', 'rug'): continue
            i = tuple(slice((c[k] - o) * N, (c[k] - o + 1) * N) for k, o in ((0, a[0]), (1, y0), (2, a[1])))
            if b['type'] in X.PLATING.values() and b['form']:
                k = (b['form'], b['rot'])
                if k not in shape: shape[k] = self.S.holds(b['form'], (p * X.FLIP) @ self.turn[b['rot']]).reshape(N, N, N)
                V[i] = shape[k]
            else: V[i] = 1
        for c in self.stood:
            if y0 <= c[1] < y1: V[tuple(slice((c[k] - o) * N, (c[k] - o + 1) * N) for k, o in ((0, a[0]), (1, y0), (2, a[1])))] = 1
        self.__dict__.setdefault('fills', {})[deck] = V
        W = 2 * HALF + 1; F = ndimage.maximum_filter1d(ndimage.maximum_filter1d(V, W, 0, mode='constant', cval=1), W, 2, mode='constant', cval=1)      # something in the body's own width at this height
        up = np.concatenate([np.zeros_like(F[:, :1], np.int16), np.cumsum(F, 1, dtype=np.int16)], 1); H = F.shape[1]; at = np.arange(H); over = lambda lo, hi: up[:, np.clip(at + hi, 0, H)] - up[:, np.clip(at + lo, 0, H)]
        ok = (over(0, TALL) == 0) & (over(-STEP - 1, 0) > 0); L, _ = ndimage.label(ok); r = next(r for r in self.m.s.rooms if r['name'] == start)['b']
        q = L[(r[0] - a[0]) * N:(r[1] - a[0]) * N, (r[2] - y0) * N, (r[4] - a[1]) * N:(r[5] - a[1]) * N]; best = Counter(q[q > 0].tolist()).most_common(1)[0][0]
        self.kept[deck] = (L == best, (a[0], y0, a[1])); return self.kept[deck]

    def deck(self, y): return 1 if y < 7 else 2 if y < 12 else 3

    def stands(self, deck, box, up=0):
        """Somebody's middle gets into this box (metres, drawing's frame), feet no higher than its top and their hands no lower than its foot."""
        G, o = self.walk(deck); i = []
        for k, (lo, hi) in enumerate(((box[0], box[1]), (box[2] - 1.8 - up, box[3]), (box[4], box[5]))): i.append(slice(max(0, int(round((lo - o[k]) * N))), max(0, int(round((hi - o[k]) * N)))))
        return bool(G[tuple(i)].any())

    def reads(self, deck, x, w):
        """Somebody stands within 4 m straight in front of a display that is only read, and nothing solid is between their eyes and its middle and both its ends."""
        G, o = self.walk(deck); V = self.fills[deck].copy(); i = 0 if w[0] else 4;
        for c, b in self.full.items():      # a chart table is solid to its top; over that is only its light
            if b['type'] == 'holo-table' and c[1] > min(q[1] for q in b['cells']) and 0 <= (c[1] - o[1]) * N < V.shape[1]: V[tuple(slice((c[k] - o[k]) * N, (c[k] - o[k] + 1) * N) for k in range(3))] = 0
        ahead = w[i // 2] > 0; far = list(x); far[i], far[i + 1] = (x[i + 1], x[i + 1] + 4) if ahead else (x[i] - 4, x[i])
        a = [max(0, int(round((far[k] - o[k // 2]) * N))) for k in (0, 2, 4)]; b = [int(round((far[k] - o[k // 2]) * N)) for k in (1, 3, 5)]; a[1] = max(0, a[1] - int(1.4 * N))
        spots = np.argwhere(G[a[0]:b[0], a[1]:b[1], a[2]:b[2]]) + a
        if not len(spots): return False
        eyes = spots / N + np.array(o) + (.5 / N, 1.6, .5 / N); seen = np.ones(len(eyes), bool); side = 4 - i; mid = (x[2] + x[3]) / 2
        for t in (x[side] + .1, (x[side] + x[side + 1]) / 2, x[side + 1] - .1):
            at = np.empty(3); at[i // 2] = (x[i + 1] if ahead else x[i]) + (.02 if ahead else -.02); at[side // 2] = t; at[1] = mid
            for k in np.linspace(0, 1, 100):
                q = np.floor((eyes + (at - eyes) * k - np.array(o)) * N + 1e-9).astype(int); seen &= V[q[:, 0], np.clip(q[:, 1], 0, V.shape[1] - 1), q[:, 2]] == 0
        return bool(seen.any())

    def ways(self):
        poor, shut, n = [], [], 0; self.got = set(); SIT = ('seat', 'office-chair', 'command-chair')
        for b in self.pieces():
            x = b['box']; d = self.deck(x[2]); n += 1
            strip = lambda w: (x[1], x[1] + 1, *x[2:]) if w == (1, 0, 0) else (x[0] - 1, x[0], *x[2:]) if w == (-1, 0, 0) else (*x[:4], x[5], x[5] + 1) if w == (0, 0, 1) else (*x[:4], x[4] - 1, x[4])
            at = {w: self.stands(d, strip(w), .4) for w in ((1, 0, 0), (-1, 0, 0), (0, 0, 1), (0, 0, -1))}; use = self.faces(b)[1]; k = (b['type'], self.low(b))
            near = lambda c: self.stands(d, (c[0] - 1, c[0] + 2, c[1], c[1] + 1, c[2] - 1, c[2] + 2), .4)      # within two metres of that cell's middle
            face = lambda w: [(q, self.full.get(q)) for q in sorted({tuple(int(v) for v in np.array(c) + w) for c in b['cells']} - set(b['cells']))]
            sat = [q for w in use for q, o in face(w) + [((q[0], q[1] - 1, q[2]), self.full.get((q[0], q[1] - 1, q[2]))) for q, _ in face(w)] if o is not None and o['type'] in SIT]      # used sitting down: what counts is getting to the chair
            front = any(at.get(w) for w in use) or any(near(q) for q in sat) or b['type'].startswith(READ) and any(self.reads(d, x, w) for w in use); mend = any(at.values()) or any(near(q) for w in at for q, o in face(w) if o is None or o['type'] in SIT)
            if not front: (shut if k in SHUT else poor).append((*k, 'nobody gets to its front'))
            if not mend: poor.append((*k, 'nobody gets to any side of it'))
            if front and mend: self.got.add((b['type'], tuple(int(v) for v in x)))
        self.row('Ways: a body 0.7 m wide and 1.8 m tall walks from the corridor to the front of every piece in the changed rooms, and to a side to mend it from', not poor, f'{n} pieces {poor[:6]}')
        if shut: print('  taken as they are, by name: ' + '; '.join(f'{k[0]} {k[1]}, {SHUT[k[:2]]}' for k in shut))
        doors = [q for q in self.m.s.doors if any(hit(q['b'], (r['b'][0] - 1, r['b'][1] + 1, *r['b'][2:4], r['b'][4] - 1, r['b'][5] + 1)) for r in self.rooms)]; void = [n_ for n_ in (self.m.crawl.WAYS if self.m.crawl else ())]
        crawl = {c for n_ in void for c in self.m.crawl.void[n_]}; T = self.m.crawl.T if self.m.crawl else None
        bad = [(tuple(int(v) for v in q['b']), q['why']) for q in doors if not any(c in crawl for c in X.cells(q['b'])) and not self.stands(self.deck(q['b'][2]), (*q['b'][:2], q['b'][2], q['b'][2] + 1, *q['b'][4:]))]
        self.row('every doorway of the changed rooms is walked through', not bad, f'{len(doors)} doorways {bad[:4]}')
        lane, stop = 0, []
        for n_ in void:
            w = self.m.crawl.WAYS[n_]
            for c in sorted(T(c) for k in ('door', 'lane', 'ladder', 'look') for c in w[k]):
                lane += 1; b = self.full.get(c)
                if b is not None and not (b['type'] in ('light', 'ladder') or b['type'].startswith('door-')): stop.append((n_, self.back(c), b['type'], b['form']))
            for c in w.get('stand', []):
                c = T(c)
                if not self.stands(self.deck(c[1]), (c[0], c[0] + 1, c[1], c[1] + 1, c[2], c[2] + 1)): stop.append((n_, self.back(c), 'nobody can stand at its hatch'))
        self.row('the crawlways\' hatches, ladders, lanes and reaches open to their whole metre', not stop, f'{len(void)} ways, {lane} cells {stop[:4]}')

    def knows(self, e):
        """Whether one of plan.py's own findings, made for flat floors and shut boxes, is answered here: two rooms that are one on purpose or have a wall between them after all, and a piece the body above gets to."""
        names = {r['name']: r for r in self.m.s.rooms}
        if e.startswith('no wall between '):
            a, b = next((a, b) for a in names for b in names if e == f'no wall between {a} and {b}')
            if any({a, b} == q for f in self.files.values() for q in f['joined']): return True
            clear = lambda r: {c for c in X.cells(r['b']) if c not in self.full}; other = clear(names[b]); return not any(tuple(int(v) for v in np.array(c) + w) in other for c in clear(names[a]) for w in ((1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)))
        return any(e.startswith(f'{i} at {b} ') for i, b in self.got)
