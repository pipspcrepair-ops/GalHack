"""The agreed rooms, as plain data in rooms/*.txt, put into the drawn ship before its paint, signs and covering are worked out (T7.39).

One file a room. Its lines are the blueprint's own, with one word before what is taken away; cells are the ship file's (x starboard, y up, z to the stern):

  in "Mess"                              the drawn room its new faces take their paint from; a crawlway has none and stays bare
  box "Bridge" 3..14 13..16 -37..-26     that room's inside is now this
  gone "Bridge landing" "Bridge"         that room is now part of the other
  name "Suit room" "Utility"             that room is called this now; every line of every file uses the new name
  joined "Air plant" "Main hold"         these two keep their names and are one open space, on purpose
  out 6 10 -4 iron-plated                what stands there goes: the block, or the device, lamp, door or decoration whose own cell it is (out x y z deco rug)
  block 6 9 -4 base-block half rot=...   what comes, as the blueprint writes it: a block, a device or a lamp
  face -21 7 -11..-7 -x paint=64493a lined=-x:s02      one side of the blocks there (or `all`): its paint, by name or as rrggbb, and its covering as the blueprint writes it. No paint=: it keeps
                                         its own. No lined=: that side is bare. Carpet, on a floor alone, is lined=+y:k00. A side with a sign or a line on it takes no paint
  face -20..6 6 -6 +y base=5b6068 lined=+y:c10          a side with a floor line on it: the paint under the line; the line, its way and its colour stay
  door -17 7 -4 -16 7 -4                a drawn door moves along its wall: the one whose low corner stands at the first cell to the second, and the wall it comes into to the cells it leaves
  view "Mess" 6 7 -5 6.5 8.1 0           where its picture is taken from, and the point looked at

Everything is checked before anything is changed: a thing taken out has to stand there, a thing put in needs its cells free, and two rooms that name one
cell have to say the same of it. Any of these stops the export.
"""
import glob, os, shlex
import numpy as np
import solids, wayfinding

HERE = os.path.dirname(os.path.abspath(__file__))
FRAME, PIPE, JOINT = ('beam', 'truss', 'quarter-post'), ('pipe', 'pipe-elbow', 'pipe-tee', 'pipe-cross', 'pipe-bend-3d'), ('pipe-flange',)


def span(s): a, _, b = s.partition('..'); return range(int(a), int(b or a) + 1)


class Plan:
    """One room's file."""

    def __init__(self, path):
        self.id = os.path.splitext(os.path.basename(path))[0]; self.room = None; self.box, self.gone, self.names, self.joined, self.view, self.out, self.put, self.face, self.move = {}, {}, {}, [], [], [], [], [], []
        for n, line in enumerate(open(path, encoding='utf-8'), 1):
            t = shlex.split(line, comments=True)
            if not t: continue
            try:
                if t[0] == 'in': self.room = t[1]
                elif t[0] == 'box': self.box[t[1]] = tuple(v for s in t[2:5] for v in (span(s)[0], span(s)[-1] + 1))
                elif t[0] == 'gone': self.gone[t[1]] = t[2]
                elif t[0] == 'name': self.names[t[1]] = t[2]
                elif t[0] == 'joined': self.joined.append((t[1], t[2]))
                elif t[0] == 'door':
                    if len(t) != 7: raise ValueError('two cells')
                    self.move.append((tuple(int(v) for v in t[1:4]), tuple(int(v) for v in t[4:7])))
                elif t[0] == 'view': self.view.append((t[1], tuple(int(v) if float(v) % 1 == 0 else float(v) for v in t[2:5]), tuple(float(v) for v in t[5:8])))
                elif t[0] == 'face':
                    kv = dict(k.split('=', 1) for k in t[5:]); sides = ['+x', '-x', '+y', '-y', '+z', '-z']
                    if set(kv) - {'paint', 'lined', 'base'} or not kv or 'base' in kv and 'paint' in kv or t[4] not in (*sides, 'all') or 'lined' in kv and kv['lined'][:3] != t[4] + ':': raise ValueError('a word this file does not take')
                    self.face += [dict(at=(x, y, z), side=f, paint=kv.get('paint'), base=kv.get('base'), lined=kv.get('lined'), line=n) for z in span(t[3]) for y in span(t[2]) for x in span(t[1]) for f in (sides if t[4] == 'all' else [t[4]])]
                elif t[0] in ('out', 'block'):
                    kv = dict(k.split('=', 1) for k in t[5:] if '=' in k); form = next((k for k in t[5:] if '=' not in k), '')
                    if set(kv) - {'rot', 'light'}: raise ValueError('a word this file does not take')
                    for c in ((x, y, z) for z in span(t[3]) for y in span(t[2]) for x in span(t[1])): (self.out if t[0] == 'out' else self.put).append(dict(c=c, type=t[4], form=form, rot=kv.get('rot', '+y-z'), light=kv.get('light')))
                else: raise ValueError('no such line')
            except (ValueError, IndexError) as e: raise SystemExit(f'{path}:{n}: {line.strip()}: {e}')


def plans(only=None):
    """Every room's file, by name; `only` those named, for a look at one room."""
    return [Plan(p) for p in sorted(glob.glob(os.path.join(HERE, 'rooms', '*.txt'))) if only is None or os.path.splitext(os.path.basename(p))[0] in only]


def standing(m, X):
    """What stands in every cell of the drawn ship, in the drawing's cells: (kind, what)."""
    at = {}
    def put(c, k, v):
        if c in at and not (k == 'deco' or at[c][0] == 'deco'): raise SystemExit(f'{c}: {v} where {at[c]} stands')
        at[c] = (k, v)
    for i in np.argwhere(m.body): at[tuple(int(v) for v in i + m.O)] = ('hull', X.PLATING[int(m.P[tuple(i)])])
    for r in m.dress.rooms if m.dress else ():
        for q in r.shape: put(q['c'], 'shape', q)
        for d in r.deco:
            for c in X.cells(d['b']): put(c, 'deco', d)
    for q in m.trims: put(q['c'], 'trim', q)
    for d in m.s.dev:
        if d['id'].startswith('forcefield-emitter'): continue                 # (they stand in the frame as drawn; field() moves them)
        for c in X.cells(d['b']): put(c, 'device', d)
    for l in m.lamps: put(tuple(l['c']), 'lamp', l)
    for d in m.s.doors:
        if d['shut']:
            for c in X.cells(d.get('leaf', d['b'])): put(c, 'door', d)
    return at


def apply(m, X, todo):
    """The rooms into the drawn ship m. Sets m.trims, m.changed (cell: room file), m.hollow (cells opened outside every room's box: its room)."""
    s, cat, K = m.s, X.catalogue(), next(d['b'][4] for d in m.s.dev if d['id'] == 'core'); rename(m, {a: b for p in todo for a, b in p.names.items()})
    back = lambda c: (c[0], c[1], K - c[2]); turn = dict(X.TURNS); form = X.shapes(); bad = []
    t = X.Turner(m, cat)
    for d in s.dev:                                                           # which way each drawn device stands is settled on the ship as drawn, not by what the rooms put beside it
        if not d['id'].startswith('forcefield-emitter'): d.setdefault('rot', t.turn(d))
    moved = {c: p.id for p in todo for a, b in p.move for c in shift(m, X, back(a), back(b), f'{p.id}: door {a} {b}')}
    was = standing(m, X); m.changed, m.hollow, m.plans = moved, {}, todo

    # what each file says of each cell, and whether two agree
    says = {}
    for p in todo:
        mine = {}
        for q in p.out:
            c = back(q['c']); w = was.get(c)
            if w is None: bad.append(f"{p.id}: out {q['c']} {q['type']}: nothing stands there"); continue
            kind, v = w; name = v if kind == 'hull' else X.PLATING[1] if kind == 'shape' else 'light' if kind == 'lamp' else door_id(v, X, cat) if kind == 'door' else 'deco' if kind == 'deco' else v['type'] if kind == 'trim' else v['id']
            if name != q['type'] or kind == 'deco' and v['id'] != q['form']: bad.append(f"{p.id}: out {q['c']} {q['type']} {q['form']}: {name} stands there"); continue
            q['is'] = w; q['cells'] = [c] if kind in ('hull', 'shape', 'trim', 'lamp') else X.cells(v['leaf'] if kind == 'door' and 'leaf' in v else v['b'])
            for k in q['cells']: mine.setdefault(k, [None, None])[0] = (q['type'], q['form'])
        for q in p.put:
            if q['type'] in X.PLATING.values():
                if (q['form'] or 'cube') not in SOLID(X).parts: bad.append(f"{p.id}: block {q['c']}: no shape {q['form']}"); continue
                q['cells'] = [back(q['c'])]
            elif q['type'] in cat:
                if q['form'] and q['form'] not in X.styles(q['type']): bad.append(f"{p.id}: block {q['c']}: {q['type']} has no style {q['form']}"); continue
                R = turn[q['rot']]; q['cells'] = [back(tuple(int(v) for v in np.array(q['c']) + R @ np.array(k))) for k in np.ndindex(*X.size_of(cat[q['type']]))]
            else: bad.append(f"{p.id}: block {q['c']}: no {q['type']}"); continue
            for k in q['cells']:
                e = mine.setdefault(k, [None, None])
                if e[1]: bad.append(f"{p.id}: block {q['c']} {q['type']}: {e[1][0]} of the same file is there")
                e[1] = (q['type'], q['form'], q['rot'], q['light'], q['c'])
        for c, e in mine.items():
            if c in says and says[c][1] != e: bad.append(f"{back(c)}: {says[c][0]} says {says[c][1]}, {p.id} says {e}")
            says.setdefault(c, (p.id, e))
    for c, (n, e) in says.items():
        if e[1] and c in was and not e[0]: bad.append(f'{n}: block {back(c)} {e[1][0]}: {was[c][0]} stands there and nobody takes it out')
    if bad: raise SystemExit('the rooms can\'t go in:\n  ' + '\n  '.join(bad))

    # out
    done = set()
    for p in todo:
        for q in p.out:
            kind, v = q['is']; c = q['cells'][0]
            for k in q['cells']: m.changed.setdefault(k, p.id)
            if (kind, id(v) if kind != 'hull' else c) in done: continue
            done.add((kind, id(v) if kind != 'hull' else c))
            if kind == 'hull': i = m.idx(c); m.best[i] = 0; m.body[i] = False; m.P[i] = 0
            elif kind == 'shape': drop(next(r.shape for r in m.dress.rooms if has(r.shape, v)), v)
            elif kind == 'deco': drop(next(r.deco for r in m.dress.rooms if has(r.deco, v)), v)
            elif kind == 'lamp': drop(m.lamps, v)
            elif kind == 'door': v['shut'], v['why'] = False, 'taken out with the agreed rooms'
            else:
                drop(s.dev, v)
                for r in m.dress.rooms if m.dress else ():
                    r.fit[:] = [f for f in r.fit if not (f['id'] == v['id'] and f['b'] == v['b'])]
    # in
    put = set()
    for p in todo:
        for q in p.put:
            c = back(q['c'])
            for k in q['cells']: m.changed.setdefault(k, p.id)
            if (c, q['type']) in put: continue
            put.add((c, q['type'])); R = turn[q['rot']]
            if q['type'] in X.PLATING.values():
                mask = X.corners(form[q['form'] or 'cube'] @ R.T * X.FLIP) if (q['form'] or 'cube') in form else None
                if mask is None: m.trims.append(dict(c=c, type=q['type'], form=q['form'], rot=q['rot'], room=p.room, file=p.id)); continue
                i = m.idx(c); m.best[i], m.body[i], m.P[i] = mask, True, next(k for k, v in X.PLATING.items() if v == q['type'])
            else:
                front, up = (tuple(int(v) for v in w * X.FLIP) for w in (-R[:, 2], R[:, 1]))
                if q['type'] == 'light':
                    v = (q['light'] or '').split(':'); step = int(v[4]) if len(v) > 4 else 0; glow = v[0] if v[0] and v[0] != cat['light']['glow'] else None
                    m.lamps.append(dict(c=c, deck=deck_of(s, c), level=X.levels()[X.levels().index('NORMAL') + step], room=p.room or p.id, glow=glow, style=q['form'], rot=q['rot'], on=next(k for k, w in X.WAYS.items() if w == front)))
                    if m.lamps[-1]['on'] == 'y-': m.lamps[-1]['on'] = None      # (overhead: the rule for a lamp that names no wall)
                else:
                    b = tuple(int(v) for k in range(3) for v in (min(n[k] for n in q['cells']), max(n[k] for n in q['cells']) + 1))
                    s.dev.append(dict(id=q['type'], b=b, face=next((k for k, w in X.WAYS.items() if w == front), None) if up == (0, 1, 0) else None, rot=q['rot'], style=q['form'], label=None, deck=None, file=p.id))
    into = {a: b for p in todo for a, b in p.gone.items()}; S = m.sig
    gone = {tuple(v['b']) for kind, v in (q['is'] for p in todo for q in p.out) if kind == 'door'}
    for plan in (s, S.s): replan(m, X, plan, K, todo, into, gone)              # the ship's plan, and the drawings' own copy of it (without the crawlways' hatches and the way to the roof)
    byname = {r['name']: r for r in s.rooms}
    for p in todo:
        for q in p.out:
            for c in q['cells']:
                if p.room and not m.has(m.body, c) and not any(X.inside(r['b'], c) for r in s.rooms) and not any(X.inside(d['b'], c) for d in s.doors): m.hollow[c] = byname[p.room]
    lost = [q for q in S.tiles if q['of'] in into]; S.tiles[:] = [q for q in S.tiles if q['of'] not in into]
    if lost: X.CHOICES.append(('the signs of a room that is now part of another go', 'sign', [q['of'] for q in lost]))
    for p in todo:
        for n, c, look in p.view:
            r = next((r for r in m.dress.rooms if r.name == n), None)
            if r is None: r = type(m.dress.rooms[0])(n); m.dress.rooms.append(r)
            if not getattr(r, 'seen', None): r.view, r.seen = [], True
            r.view.append((back(c), (look[0], look[1], K + 1 - look[2])))
    wayfinding.apply(m, K)


def shift(m, X, a, b, say):
    """One drawn door along its wall, in both copies of the plan: the wall it comes into goes, as it is, to the cells it leaves. Gives the cells changed."""
    step = tuple(b[k] - a[k] for k in range(3)); low = lambda d: (lambda q: (q[0], q[2], q[5] - 1))(d.get('leaf', d['b'])); put = lambda q: tuple(q[i] + step[i // 2] for i in range(6))
    ds = [next((d for d in s.doors if d['shut'] and low(d) == a), None) for s in ((m.s,) if m.sig.s is m.s else (m.s, m.sig.s))]
    if None in ds: raise SystemExit(f'{say}: no door stands there')
    old = X.cells(ds[0].get('leaf', ds[0]['b'])); new = [tuple(c[k] + step[k] for k in range(3)) for c in old]; into, left = sorted(set(new) - set(old)), sorted(set(old) - set(new)); bare = [c for c in into if not m.has(m.body, c)]
    if bare or step[1] or min(old)[0] != max(old)[0] and step[2] or min(old)[2] != max(old)[2] and step[0]: raise SystemExit(f'{say}: a door moves along its wall, into wall: {bare}')
    held = [tuple(v[m.idx(c)] for v in (m.best, m.body, m.P)) for c in into]
    for c in into: i = m.idx(c); m.best[i], m.body[i], m.P[i] = 0, False, 0
    for c, (q, w, p) in zip(left, held): i = m.idx(c); m.best[i], m.body[i], m.P[i] = q, w, p
    for d in ds:
        for k in ('b', 'leaf'):
            if k in d: d[k] = put(d[k])
    return into + left


def rename(m, names):
    """A room's new name, wherever the drawn ship says its old one."""
    new = lambda n: names.get(n, n); lost = [a for a in names if not any(r['name'] == a for r in m.s.rooms)]
    if lost: raise SystemExit(f'name: no room {lost}')
    for s in (m.s, m.sig.s):
        for r in s.rooms: r['name'] = new(r['name'])
        for d in s.doors: d['joins'] = tuple(new(n) for n in d['joins'])
        s.solid[:] = [(new(n), q) for n, q in s.solid]
    for q in m.sig.tiles: q['of'] = new(q['of'])
    for l in m.lamps:
        if 'room' in l: l['room'] = new(l['room'])
    for r in m.dress.rooms if m.dress else (): r.name = new(r.name)


def replan(m, X, s, K, todo, into, gone):
    """The changed rooms in one copy of the plan: their boxes, their doorways, and what stands on their floors."""
    for d in s.doors:
        if tuple(d['b']) in gone: d['shut'], d['why'] = False, 'taken out with the agreed rooms'
    for p in todo:
        for n, b in p.box.items(): r = next(r for r in s.rooms if r['name'] == n); r['b'] = (*b[:4], K - b[5] + 1, K - b[4] + 1)
    s.rooms[:] = [r for r in s.rooms if r['name'] not in into]
    s.doors[:] = [d for d in s.doors if d['shut'] or not any(all(r['b'][2 * k] <= d['b'][2 * k] and d['b'][2 * k + 1] <= r['b'][2 * k + 1] for k in range(3)) for r in s.rooms if r['kind'] != 'bay')]
    for d in s.doors:
        d['joins'] = tuple(into.get(n, n) for n in d['joins'])
        if d['shut'] or not any(c in m.changed for c in X.cells(d['b'])): continue
        way = [c for c in X.cells(d['b']) if not m.has(m.body, c)]             # an open way whose wall has moved: what is open of it now, sideways as far as that goes
        for c in way:
            way += [n for w in ((1, 0, 0), (-1, 0, 0), (0, 0, 1), (0, 0, -1)) for n in [tuple(c[k] + w[k] for k in range(3))] if n not in way and n in m.changed and not m.has(m.body, n) and not any(X.inside(r['b'], n) for r in s.rooms)]
        d['b'] = tuple(v for k in range(3) for v in (min(c[k] for c in way), max(c[k] for c in way) + 1))
    s.solid[:] = [(into.get(n, n), q) for n, q in s.solid if any(m.has(m.body, c) for c in X.cells(q))]
    touched = {p.room for p in todo} | {n for p in todo for n in p.box}
    for r in s.rooms:                                                         # a block standing in a room is a bank of it: the drawings and the walk go round it
        if r['name'] not in touched: continue
        held = {c for n, q in s.solid if n == r['name'] for c in X.cells(q)}
        s.solid += [(r['name'], tuple(v for k in c for v in (k, k + 1))) for c in X.cells(r['b']) if m.has(m.body, c) and c not in held]


_solid = []
def SOLID(X):
    if not _solid: _solid.append(solids.Solids(X.load('prototypes/building/data/shapes.json')))
    return _solid[0]


def has(l, v): return any(q is v for q in l)
def drop(l, v): l[:] = [q for q in l if q is not v]
def deck_of(s, c): return next((r['deck'] for r in s.rooms if r['b'][0] <= c[0] < r['b'][1] and r['b'][2] <= c[1] < r['b'][3] and r['b'][4] <= c[2] < r['b'][5]), 1 if c[1] < 7 else 2 if c[1] < 12 else 3)


def door_id(d, X, cat):
    b = d.get('leaf', d['b']); return next((i for i, t in cat.items() if t.get('function') == 'door' and i.startswith('door-plain') and tuple(t['size'][:2]) == (max(b[1] - b[0], b[5] - b[4]), b[3] - b[2])), None)


def tint(m, X, k, D):
    """What the deck drawing leaves out of a changed room: a hollow outside every room's box is painted as its room, and the underside of a hanging block as its walls."""
    if not m.changed: return
    LI, fy = m.LI, m.sig.fy[k]; new = {c for c in m.changed if m.has(m.body, c)}; hollow = {c for c in m.hollow}
    for i, c in enumerate(D['at']):
        T = np.array(D['T'][i], float); n = np.cross(T[1] - T[0], T[2] - T[0]); a = np.linalg.norm(n)
        if a < 1e-9: continue
        n /= a; q = int(m.best[m.idx(c)]); mid = np.array(c) + np.mean([v for v in m.FM.C if q >> (v[0] * 4 + v[1] * 2 + v[2]) & 1], 0)
        if n @ (T.mean(0) - mid) < 0: n = -n
        front = tuple(int(v) for v in np.floor(T.mean(0) + .3 * n)); r = m.hollow.get(front) if front in hollow else None
        if r is None and c in new and n[1] < -.5: r = next((r for r in m.s.rooms if X.inside(r['b'], front)), None)
        if r is None or r['deck'] != k: continue
        w, b, f = LI.MED if r['name'] == 'Medbay' else LI.KIND[r['kind']]
        D['K'][i], D['A'][i], D['P'][i] = f if n[1] > .5 else w if n[1] < -.5 or front[1] >= fy + 1 else b, m.LV.BLACK, m.LV.NONE


def coat(m, q):
    """A thin shape's six coats: a room's own colours by the way each face looks, as the drawing gives its blocks; frames, pipes and joints in the colours dress.py gives them. A crawlway's stay bare."""
    LV, LI = m.LV, m.LI; plain = lambda c: (tuple(c), tuple(LV.BLACK), LV.NONE)
    if q['room'] is None: return {}
    F = ('+x', '-x', '+y', '-y', '+z', '-z')
    one = LV.SLATE if q['form'] in FRAME else LV.BONE if q['form'] in PIPE else LV.GREY if q['form'] in JOINT else None
    if one: return {f: plain(one) for f in F}
    r = next(r for r in m.s.rooms if r['name'] == q['room']); w, b, f = LI.MED if r['name'] == 'Medbay' else LI.KIND[r['kind']]; low = q['c'][1] < m.sig.fy[r['deck']] + 1
    return {k: plain(f if k == '+y' else w if k == '-y' or not low else b) for k in F}
