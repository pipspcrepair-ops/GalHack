"""Compares a written frigate-wide.gbp with its drawn model, block by block, by its own reading of the file.

    python tools/frigate-wide/check.py [--model folder] [--file file.gbp]

Nothing here uses the exporter's own maths for a block: the file is read again, each shape's points are turned by the turn written in
the file and carried back into the drawing's frame, and what stands there is held against the drawing. Exit 1 if anything differs that
export.py doesn't list as a choice.
"""
import argparse, os, re, sys
from collections import Counter, deque
import numpy as np
import export as X, rooms, check_rooms, solids

SIDES = [(1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)]
bad, said = [], []


def row(what, ok, note=''): said.append((what, ok, note)); bad.extend([] if ok else [what])


def read(path):
    paints, blocks, fields, head = {}, [], [], {}
    for line in open(path, encoding='utf-8'):
        t = line.split('#')[0].split()
        if not t: continue
        rng = lambda s: (lambda a, b=None: range(int(a), int(b or a) + 1))(*s.split('..'))
        if t[0] == 'paint': paints[t[1]] = dict(k.split('=') for k in t[2:])
        elif t[0] == 'field': fields.append(([rng(v) for v in t[1:4]], t[4]))
        elif t[0] == 'block':
            kv = dict(k.split('=', 1) for k in t[5:] if '=' in k); form = next((k for k in t[5:] if '=' not in k), '')
            p = kv.get('paint', '-').split(','); p = p * 6 if len(p) == 1 else p
            for z in rng(t[3]):
                for y in rng(t[2]):
                    for x in rng(t[1]): blocks.append(dict(at=(x, y, z), type=t[4], form=form, rot=kv.get('rot', '+y-z'), paint=p, light=kv.get('light'), lined=dict((q[:2], q[3:]) for q in kv['lined'].split(',')) if 'lined' in kv else {}))
        else: head[t[0]] = line.split(None, 1)[1].strip()
    return head, paints, blocks, fields


def touches(m, q, R):
    """The sides of its block a thin shape reaches, as its turn in the file leaves it."""
    import dress as DR
    if not q['fills']:                                                        # (a pipe's open ends, a flange's plate and the pipe behind it)
        own = {'pipe': ('+y', '-y'), 'pipe-elbow': ('-y', '+z'), 'pipe-flange': ('+z', '-z')}[q['form']]
        return {tuple(int(v) for v in R @ np.array(X.VEC[e]) * X.FLIP) for e in own}
    at = DR.AT[m.dress.solid[q['form']]((DR.AT * X.FLIP) @ R)]; edge = .5 - 1 / DR.K
    return {w for w in SIDES if ((at @ np.array(w)) > edge).sum() > 1}


def dressing(m, a, trim, turn, cat, full, RM):
    """The rooms' dressing as dress.py lists it, the ship still walked, and nobody in an emitter's reach."""
    import plan, dress as DR
    s, D = m.s, m.dress
    want = {q['c']: q for r in D.rooms for q in r.shape}; K = next(d['b'][4] for d in s.dev if d['id'] == 'core')

    def fills(q, R):
        if q['fills']: return (D.solid[q['form']]((DR.AT * X.FLIP) @ R) == q['fills'](DR.AT)).mean() > .95
        got = touches(m, q, R); return X.WAYS[next(k for k, v in X.WAYS.items() if v == tuple(q['ends'][1]))] in got and tuple(int(v) for v in R @ np.array([0, 0, 1]) * X.FLIP) == tuple(q['ends'][1]) if q['ends'][0] == 'plate' else got == set(q['ends'][1])

    def stands(t):
        """The cells a decoration's line gives it, by the game's own rule (Vessel.PlanDeco), in the drawing's frame."""
        kv = dict(v.split('=') for v in t[5:]); n = X.VEC[kv.get('on', '+y')]; w, h, d = (-(-v // 2) for v in D.pieces[t[1]]['size']); p = np.array([int(v) for v in t[2:5]]); turns = int(kv.get('turn', 0)) // 90
        if n[1] == 0: cs = [p + np.array((-n[2], 0, n[0])) * i + np.array((0, j, 0)) + np.array(n) * k for i in range(w) for j in range(h) for k in range(d)]
        else: w, d = (w, d) if turns % 2 == 0 else (d, w); cs = [p + np.array((i, j if n[1] > 0 else -j, k)) for i in range(w) for j in range(h) for k in range(d)]
        return {(int(c[0]), int(c[1]), int(K - c[2])) for c in cs}, turns
    off = [c for c, q in want.items() if c not in trim or trim[c]['form'] != q['form'] or not fills(q, turn[trim[c]['rot']]) or len({n for f, n in zip(X.FACES, trim[c]['paint']) if (trim[c]['at'], f) not in FACED}) > 1]
    row('every rib, beam, slope and pipe of the dressing, base block in one coat but for the sides its room\'s file paints', not off and len(trim) == len(want), f'{len(trim)} of {len(want)} {off[:3]}')
    # a pipe's every end meets the next piece's end, a wall or a machine
    open_ = []
    for c, q in want.items():
        if q['fills'] or c not in trim: continue
        for w in touches(m, q, turn[trim[c]['rot']]):
            n = tuple(np.array(c) + w); o = want.get(n)
            if o is not None and not o['fills'] and tuple(-v for v in w) in touches(m, o, turn[trim[n]['rot']]) or o is None and n in full: continue
            open_.append((c, w))
    row('every pipe runs from a wall or a machine to another', not open_, str(open_[:3]))
    said_ = [l.split() for l in open(a.file, encoding='utf-8') if l.startswith('deco ') and not l.startswith(('deco sign-plate', 'deco sign-board'))]
    decos = [d for r in D.rooms for d in r.deco]; got = [(t[1], frozenset(stands(t)[0]), stands(t)[1]) for t in said_]; lost = [d['id'] for d in decos if (d['id'], frozenset(X.cells(d['b'])), d['turns']) not in got]
    row('every decoration in its drawn cells, turned as drawn, none in a block', not lost and len(got) == len(decos) and not any(c in full for _, cs, _ in got for c in cs), f'{len(got)} pieces {lost[:3]}')
    # on foot: with every piece in, each room is still reached, nothing is cut off, and each piece can be stood at
    keep, err = list(s.dev), s.err; s.err = []
    sat = {(c[0], c[2]) for d in keep + decos if d['id'] in ('seat', 'command-chair', 'office-chair') for c in X.cells(d['b'])}
    used = {(d['id'], tuple(d['b'])) for d in keep if d['id'].startswith(('console', 'screen', 'shelf', 'desk')) and d['face'] and any((c[0] + X.WAYS[d['face']][0], c[2] + X.WAYS[d['face']][2]) in sat for c in X.cells(d['b']))}      # a console or desk, or a screen over one, before a seat: used sitting down
    used |= {(d['id'], tuple(d['b'])) for d in keep if d['id'].startswith(check_rooms.READ)}      # only read: check_rooms asks for somebody standing before it
    s.dev = keep + [dict(id='rug' if D.pieces[d['id']].get('walk') else 'table-1x1x1', b=d['b'], face=None, label=d['id']) for d in decos if d['on'] == 'y+'] + [dict(id='ladder', b=tuple(v for k in c for v in (k, k + 1)), face=None, label='') for c in want]
    corner = [c for c, q in want.items() if q['form'] == 'quarter-post' and any((c[0] + i, c[1], c[2]) in full for i in (-1, 1)) and any((c[0], c[1], c[2] + i) in full for i in (-1, 1))]      # a post in a corner: no floor to stand on
    banks = s.solid; s.solid = banks + [(r['name'], (c[0], c[0] + 1, c[1], c[1] + 1, c[2], c[2] + 1)) for c in corner + [q['c'] for q in m.trims] for r in s.rooms if X.inside(r['b'], c)]
    plan.PASS = set(plan.PASS) | {'rug'}; foot = [e for e in plan.check(s) if e and not any(e.startswith(f'{i} at {b} ') for i, b in used) and not RM.knows(e)]; s.dev, s.err, s.solid = keep, err, banks
    # taken as it is, by name: the bay's aft port corner behind the valve set and the counter, one floor cell; a second cell cut off changes the line, and the row fails
    lone = 'Open bay: 1 floor cells cut off, e.g. (-20, 2, 22)'; print(f"  taken as it is, by name (PLANNING, 25 Dec): the bay's floor cell (-20, 2, {K - 22}), {'cut off behind the valve set and the counter' if lone in foot else 'no longer cut off alone, take it out of the list'}"); foot = [e for e in foot if e != lone]
    row('with the dressing in, every room is reached on foot and every piece can be stood at', not foot, str(foot[:4]))
    for r in D.rooms:
        q = next(k for k in s.rooms if k['name'] == r.name); b = q['b']; bank = [v for k, v in s.solid if k == r.name]
        floor = [(x, b[2], z) for x in range(b[0], b[1]) for z in range(b[4], b[5]) if not any(X.inside(v, (x, b[2], z)) for v in bank)]
        stood = {(c[0], c[2]) for d in s.dev if d['id'] != 'rug' and d['b'][2] < b[2] + 2 and d['b'][3] > b[2] for c in X.cells(d['b'])} | {(c[0], c[2]) for d in decos if d['b'][2] < b[2] + 2 and not D.pieces[d['id']].get('walk') for c in X.cells(d['b'])} | {(c[0], c[2]) for c in want if c[1] < b[2] + 2}
        print(f"  {r.name}: {len(floor)} m2 of floor, {100 * sum((c[0], c[2]) not in stood for c in floor) / len(floor):.0f}% bare; {len(r.fit)} fittings, {len(r.shape)} thin shapes, {len(r.deco)} decorations, {len(r.light)} lamps set")
    # emitters clear of people (root-fix-tasks.md, "Emitters clear of foot traffic"): not only walked floor, every cell somebody sits, lies, washes or stands in
    BODY = {'chair', 'seat', 'bench', 'bed', 'toilet', 'shower', 'bath', 'cryopod', 'healing-booth', 'medical-bed'}
    kind = lambda i: cat[i].get('function') or ''
    body = lambda i: kind(i) in BODY or any(k in i for k in ('chair', 'seat', 'bench', 'bed', 'toilet', 'shower', 'bath', 'cryopod', 'booth', 'sofa')) and 'cabinet' not in i
    blocked = {c for d in s.dev if not body(d['id']) and d['id'] not in plan.PASS for c in X.cells(d['b'])}
    # taken as it is, by name: this shower's stern row lies 2.2 m from this thruster (reach 3 m); no other piece, no other emitter
    K = next(d['b'][4] for d in s.dev if d['id'] == 'core'); low = lambda b: (int(b[0]), int(b[2]), int(K - b[5] + 1)); LET = {('thruster-t3', (14, 1, 3)): ('shower', (15, 7, -1))}
    near, least, inroom, let = [], {}, Counter(), []
    for d in s.dev:
        if kind(d['id']) not in plan.EMIT: continue
        reach = plan.tier(d['id']); d_ = (99, '')
        for r in s.rooms:
            b = r['b']
            for x in range(b[0], b[1]):
                for z in range(b[4], b[5]):
                    if (x, b[2], z) in blocked: continue
                    g = plan.gap(d['b'], (x, x + 1, b[2], b[2] + 2, z, z + 1))
                    if r['kind'] == 'plant': inroom[d['id']] += g < reach; continue
                    if g < reach and any(LET.get((d['id'], low(d['b']))) == (q['id'], low(q['b'])) and X.inside(q['b'], (x, b[2], z)) for q in s.dev): let.append((x, int(K - z), round(g, 1))); continue
                    d_ = min(d_, (g, r['name']))
                    if g < reach: near.append((d['id'], tuple(int(v) for v in d['b']), r['name'], (x, z), round(g, 1)))
        for x0, x1, z0, z1, _ in s.ramps:
            for z in range(z0, z1): y = s.fields[0]['b'][2] - (z - z0) // 2; d_ = min(d_, (plan.gap(d['b'], (x0, x1, y - 1, y + 2, z, z + 1)), 'the ramp'))
        if d_[0] < reach and d_[1] == 'the ramp': near.append((d['id'], d['b'], 'the ramp', round(d_[0], 1)))
        least.setdefault(d['id'], []).append(d_)
    for (e, a), (q, c) in LET.items(): print(f"  taken as it is, by name (PLANNING, 25 Dec): the washroom's {q} {c} in the reach of {e} {a}: {'; '.join(f'cell x {x}, z {z}, {g} m' for x, z, g in let) or 'no longer, take it out of the list'}; whoever stands in its middle is 3.2 m off, reach {plan.tier(e)}")
    row('no floor, seat, bed, toilet or place to stand at a device in an emitter\'s reach, the plant rooms\' own aside', not near, '; '.join(f'{k}: nearest {min(v)[0]:.1f} m ({min(v)[1]}), reach {plan.tier(k)}' for k, v in least.items()) + f' {near[:5]}')


# What each room wears (decisions.md: 23 Dec, the walls and overhead; 24 Dec, the floors). Written out again here, so that covering.txt is held against it.
SMOOTH = {'Medbay', 'Observation lounge', 'Bridge', 'Bay gallery', 'Mess', 'Galley', 'Washroom', 'Cabin passage', 'Cabin 1', 'Cabin 2', 'Cabin 3', 'Cabin 4', 'Corridor', 'Boarding hall'}
CARPET = {'Mess', 'Observation lounge', 'Cabin 1', 'Cabin 2', 'Cabin 3', 'Cabin 4', 'Cabin passage'}      # (on their floors, from wall to wall)
ASBUILT = {'Ready room'}                                                    # the owner: its walls, floor and ceiling stay exactly as they are (its furniture alone is in rooms/ready-room.txt)


def sheets(m, blocks, back, S):
    """The covering: only where the game takes it, and in every room on every plate one sees, of the room's own kind."""
    at = {b['at']: b for b in blocks}; plate = {v for k, v in X.PLATING.items() if k in (2, 3, 4)}; whole = lambda b: b is not None and b['type'] in X.PLATING.values() and not b['form']
    lined = [(b, f, w) for b in blocks for f, w in b['lined'].items()]
    if not lined: return
    turn = dict(X.TURNS); any_ = {v for k, v in X.PLATING.items() if k != 5}
    takes = lambda b, f, w: whole(b) and b['type'] in any_ or b['type'] == 'light' and b['form'] == 'c' and f != '-y' or b['type'] in any_ and b['form'] and w[0] != 'k' and f in S.wears(b['form'], turn[b['rot']])      # (Lining.cs, TakesLining: a shape by the sides its faces take their paint by)
    odd = [(b['at'], f) for b, f, w in lined if not takes(b, f, w) or w[0] not in ('sck' if f == '+y' else 'sc' if f == '-y' else 'sh')]
    row('every covering on a side that takes one', not odd, f'{len(lined)} sides {odd[:4]}')
    hatch = {back(m.crawl.T(c)) for n in m.crawl.WAYS for c in m.crawl.WAYS[n]['door']} if m.crawl else set(); bare, other, still, n_, soft = [], [], [], Counter(), []
    mine = set()
    for r in sorted(m.s.rooms, key=lambda r: r['kind'] == 'bay'):              # (the lift stands in the bay's box: its own cells first)
        low = r['b'][2]
        for c in X.cells(r['b']):
            p = back(c); q = at.get(p)
            if p in mine or whole(q) or q and q['type'] == 'light' and q['form'] == 'c': continue      # (a lamp set in fills its cell)
            mine.add(p)
            for f, w in X.VEC.items():
                q = tuple(p[k] - w[k] for k in range(3)); b = at.get(q)
                if not whole(b): continue
                w = b['lined'].get(f); k = 'floor' if f == '+y' else 'over' if f == '-y' else 'wall'
                if k == 'floor' and q[1] < low and not (p in at and at[p]['type'] in X.PLATING.values()):      # (a floor one sees: no slope or bench of blocks stands on it)
                    if (w == 'k00') != (r['name'] in CARPET): soft.append((r['name'], q, w))
                    if r['name'] in CARPET: n_['carpet'] += 1; continue
                want = None if r['name'] in ASBUILT or k == 'floor' and (r['name'] in CARPET or r['kind'] == 'bay' or q[1] >= low) else 'sc' if k != 'wall' else 's' if r['name'] in SMOOTH else 'h'
                if (q, f) in FACED: continue
                if want is None: still += [(r['name'], q, f)] if w and not (k == 'floor' and q[1] == low) else []
                elif not w: bare += [(r['name'], q, f)] if b['type'] in plate and p not in hatch else []
                else: n_[k] += 1; other += [(r['name'], q, f, w)] if w[0] not in want else []
    row('every plate seen in a room covered, the ready room and the bay\'s floor aside', not bare, f"{', '.join(f'{v} {k}' for k, v in n_.items())}; bare {len(bare)} {bare[:5]}")
    row('smooth sheets where people live, on the corridors and the bridge, heavy ones on the working rooms\' walls', not other, str(other[:5]))
    asbuilt = {back(c) for r in m.s.rooms if r['name'] in ASBUILT for c in X.cells(r['b'])}
    still += [('its frame', b['at'], f) for b, f, w in lined if b['form'] and b['at'] in asbuilt]
    row('nothing covered in the ready room or on the bay\'s floor', not still, str(still[:5]))
    miss, wrong, lanes = [], [], Counter()                                      # the crawlways: every plate one sees there, up past the runs over the lane, but the lower floor
    for n in m.crawl.WAYS if m.crawl else ():
        own = [back(c) for c in m.crawl.void[n] if back(c) not in hatch]; got = set(own); low = min((c[1] for c in own), default=0)
        for c in own:
            for f, w in X.VEC.items():
                e = tuple(c[k] + w[k] for k in range(3)); b = at.get(e)
                if e not in got and e not in hatch and b and (b['type'] in ('light', 'ladder') or b['form'] and b['type'] in X.PLATING.values()): got.add(e); own.append(e)
                q = tuple(c[k] - w[k] for k in range(3)); b = at.get(q)
                if not whole(b) or b['type'] == X.PLATING[5]: continue
                l = b['lined'].get(f); want = None if f == '+y' and q[1] <= low else 's' if f[1] == 'y' else 'h'
                lanes[{'+y': 'floor', '-y': 'overhead'}.get(f, 'wall') if l else 'lower floor'] += 1
                if (l and l[0]) != want: (wrong if l else miss).append((n, q, f, l))
    row('every plate seen in the six crawlways covered, heavy on the walls, smooth overhead and on the upper lane\'s floor; the lower floor bare', not miss and not wrong, f"{', '.join(f'{v} {k}' for k, v in lanes.items())}; bare {len(miss)} {miss[:4]}; otherwise {len(wrong)} {wrong[:4]}")
    row('carpet on every floor of the mess, the lounge, the four cabins and their passage, and on no other', not soft, f"{n_['carpet']} blocks {soft[:5]}")


def unclad(m, blocks, back, S, fields):
    """Any flat plate still bare that a standing sleeper sees from a covered room, by lines from their eyes: past slopes, posts and pieces, and through panes. The hull's own outside is not it."""
    at = {b['at']: b for b in blocks}; plate = {v for k, v in X.PLATING.items() if k in (2, 3, 4)}; any_ = set(X.PLATING.values()); turn = dict(X.TURNS)
    whole = lambda b: b is not None and b['type'] in any_ and not b['form']; glass = lambda b: b is not None and b['type'] == X.PLATING[5]
    shut = {back(c) for d in m.s.doors if d['shut'] for c in X.cells(d.get('leaf', d['b']))}; held = {(x, y, z) for (xs, ys, zs), _ in fields for x in xs for y in ys for z in zs}
    full_ = lambda c: c in shut or whole(at.get(c)) and not glass(at[c]) or c in at and at[c]['type'] == 'light' and at[c]['form'] == 'c'      # (a lamp set in fills its cell)
    lo, hi = [f(b['at'][k] for b in blocks) + d for f, d in ((min, -2), (max, 2)) for k in range(3)][:3], [f(b['at'][k] for b in blocks) + d for f, d in ((min, -2), (max, 2)) for k in range(3)][3:]
    out = {tuple(lo)}; q = [tuple(lo)]
    while q:                                                                    # the open air round the ship
        c = q.pop()
        for w in X.VEC.values():
            e = (c[0] + w[0], c[1] + w[1], c[2] + w[2])
            if e not in out and all(lo[k] <= e[k] <= hi[k] for k in range(3)) and not full_(e) and not glass(at.get(e)) and e not in held: out.add(e); q.append(e)
    ends = [(x0, x1, z0, z1) for x0, x1, z0, z1, _ in m.s.ramps]; crawl = {back(c) for n in m.crawl.WAYS for c in list(m.crawl.void[n]) + [m.crawl.T(c) for c in m.crawl.WAYS[n]['door']]} if m.crawl else set()
    room, eyes, carpet = {}, [], set()
    for r in sorted(m.s.rooms, key=lambda r: r['kind'] == 'bay'):
        low = r['b'][2]
        for c in X.cells(r['b']):
            p = back(c); room.setdefault(p, r)
            if c[1] == low and r['name'] not in ASBUILT and not full_(p) and not full_((p[0], p[1] + 1, p[2])) and full_((p[0], p[1] - 1, p[2])) and (r['kind'] != 'bay' or (p[0] + p[2]) % 3 == 0): eyes.append((p[0], p[1] + 1.1, p[2]))       # (eyes 1.6 m over the floor)
    eyes = np.array(eyes, float); bare = {}
    kept_ = {back(c) for r in m.s.rooms if r['name'] in ASBUILT for c in X.cells(r['b'])}; kept_ |= {tuple(np.add(c, w)) for c in kept_ for w in X.VEC.values()} & shut; run = list(kept_)      # the room that stays as built, its door and its windows
    for c in run:
        for w in X.VEC.values():
            e = tuple(int(v) for v in np.add(c, w))
            if e not in kept_ and glass(at.get(e)): kept_.add(e); run.append(e)
    turned = {}
    def inside_(b, p):
        k = (b['form'], b['rot'])
        if k not in turned: turned[k] = S.turned(b['form'], turn[b['rot']])
        return any(bool((e[:, :3] @ p + e[:, 3] <= -1e-6).all()) for e in turned[k])
    for a, b in at.items():
        if b['type'] not in plate or b['form']: continue
        for f, w in X.VEC.items():
            p = tuple(a[k] + w[k] for k in range(3))
            if f in b['lined'] or (a, f) in FACED or full_(p) or p in out or p in crawl or p in kept_ or p in held: continue
            r = room.get(p) or next((room[e] for v in X.VEC.values() for e in [tuple(p[k] + v[k] for k in range(3))] if e in room), None)
            if f == '+y' and (r is None or r['kind'] == 'bay' or a[1] >= r['b'][2] and not glass(at.get(p))): continue      # (the bay's floor, the top of a bank)
            n = np.array(w, float); u = np.array([n[1], n[2], n[0]]); v = np.cross(n, u); spots = [np.array(a) + n * .53 + u * i + v * j for i, j in ((0, 0), (.35, .35), (-.35, .35), (.35, -.35), (-.35, -.35))]
            c_ = at.get(p); spots = [t for t in spots if not (c_ is not None and c_['form'] and c_['type'] in any_ and inside_(c_, t - p))]
            near = eyes[(np.abs(eyes - a) <= 14).all(1) & ((eyes - np.array(a)) @ n > .5)]
            for e in near[np.argsort(((near - a) ** 2).sum(1))][:60]:
                hit = False
                for t in spots:
                    k = int(np.linalg.norm(t - e) / .08) + 1; line = e + (t - e) * np.linspace(0, 1, k)[:, None]; cs = np.round(line).astype(int); prev = None; stop = False
                    for i in range(k):
                        c = (int(cs[i][0]), int(cs[i][1]), int(cs[i][2]))
                        if c != prev and full_(c): stop = True; break
                        prev = c; o = at.get(c)
                        if o is not None and o['form'] and o['type'] in any_ and inside_(o, line[i] - cs[i]): stop = True; break
                    if not stop: hit = True; break
                if hit: bare[(a, f)] = (r['name'] if r else '?', tuple(float(v) for v in e)); break
    row('no flat plate left bare that one sees from inside a covered room', not bare, f'{len(eyes)} places to stand; {len(bare)} bare {[(k, v) for k, v in list(bare.items())[:6]]}')
    if len(bare) > 6: print('    ' + ' '.join(f'{k[0]}{k[1]}/{v[0]}' for k, v in bare.items()))


def leftover(m, blocks, back, S, paints):
    """Any side anyone can see that no room's file names and that isn't in the colour of the rest of its own surface: a side nobody named keeps the paint it had before its room was drawn. A flat side's surface is
    the sides level with it and joined to it in the one room; a shape's is its own other sides and the same side of the like shapes along it. Eyes stand and crouch in every room and crawlway, with the doors open."""
    at = {b['at']: b for b in blocks}; any_ = set(X.PLATING.values()); turn = dict(X.TURNS); add = lambda c, w: tuple(int(c[k] + w[k]) for k in range(3))
    whole = lambda b: b is not None and b['type'] in any_ and not b['form']; glass = lambda b: b['type'] == X.PLATING[5]; full_ = lambda c: whole(at.get(c)) and not glass(at[c]) or c in at and at[c]['type'] == 'light' and at[c]['form'] == 'c'
    paint = lambda c, f: paints.get(at[c]['paint'][X.FACES.index(f)], {}); colour = lambda c, f: (paint(c, f).get('base'), paint(c, f).get('pattern'))
    named = {(tuple(q[0]), q[1]) for p in check_rooms.asked().values() for q in p['face']} | {(c, f) for c, b in at.items() if b['type'] in any_ for f in X.FACES if 'stencil' in paint(c, f)}      # (a line with no paint in it keeps the side's own on purpose: rooms.py)
    room = {}
    for r in sorted(m.s.rooms, key=lambda r: r['kind'] == 'bay'):
        for c in X.cells(r['b']): room.setdefault(back(c), r['name'])
    for n in m.crawl.WAYS if m.crawl else ():
        for c in m.crawl.void[n]: room.setdefault(back(c), n)
    ways = {back(c): i for i, d in enumerate(m.s.doors) for c in X.cells(d.get('leaf', d['b']))}; room.update(ways)      # (a doorway is a room of its own)
    eyes = np.array([(c[0], c[1] + h, c[2]) for c in {*room, *ways} for up in [add(c, (0, 1, 0))] if not full_(c) and not full_(up) and full_(add(c, (0, -1, 0))) for h in (1.1, .4)], float)
    shape = {}
    def solid(b):
        k = (b['form'], b['rot'])
        if k not in shape: shape[k] = S.turned(b['form'], turn[b['rot']])
        return shape[k]
    def within(p):                                                              # whether something stands at that point
        c = tuple(int(v) for v in np.round(p)); b = at.get(c)
        return full_(c) or b is not None and b['form'] and b['type'] in any_ and any(bool((e[:, :3] @ (p - c) + e[:, 3] <= -1e-6).all()) for e in solid(b))
    def spots(c, f):                                                            # places on that side, each 3 mm before it, with the way it looks (none within 10 cm of a flat side's edge or 2 cm of a shape's, where the next one runs out to nothing)
        b = at[c]; o = []
        for n, d in [(np.array(X.VEC[f], float), .5)] if not b['form'] else [(e[:3], -e[3]) for q in solid(b) for e in q if X.closest(e[:3]) == f]:
            u = np.cross(n, (0, 1, 0) if abs(n[1]) < .9 else (1, 0, 0)); u /= np.linalg.norm(u); v = np.cross(n, u)
            for i in range(-4, 5):
                for j in range(-4, 5):
                    p = n * d + (u * i + v * j) * (.12 if b['form'] else .1)
                    if b['form'] and not any((e[:, :3] @ (p - n * .02) + e[:, 3] <= -.019).all() for e in solid(b)): continue
                    p = np.array(c) + p + n * .003
                    if not within(p): o.append((p, n))
        return o
    def seen(c, f):
        for p, n in spots(c, f)[::2]:
            near = eyes[(np.abs(eyes - p) <= 12).all(1) & ((eyes - p) @ n > .1)]
            for e in near[np.argsort(((near - p) ** 2).sum(1))][:150]:
                k = int(np.linalg.norm(p - e) / .05) + 1
                if not any(within(p + (e - p) * i / k) for i in range(k + 1)): return tuple(float(v) for v in e)
    odd, done = [], set()
    for c, b in at.items():
        if b['type'] not in any_ or glass(b): continue
        for f, w in X.VEC.items():
            flat = [X.VEC[g] for g in X.FACES if g[1] != f[1]]
            if b['form']:
                if (c, f) in named: continue
                rest = Counter(colour(c, g) for g in X.FACES if (c, g) in named); run = [add(c, v) for v in flat]
                rest.update(colour(e, f) for e in run if e in at and (at[e]['form'], at[e]['rot'], at[e]['type']) == (b['form'], b['rot'], b['type']) and (e, f) in named)
                if rest and colour(c, f) != rest.most_common(1)[0][0]: odd.append((c, f, rest))
                continue
            here = room.get(add(c, w))
            if (c, f) in done or here is None or full_(add(c, w)): continue
            lot = [c]; done.add((c, f))
            for q in lot:
                for v in flat:
                    e = add(q, v)
                    if (e, f) not in done and whole(at.get(e)) and not glass(at[e]) and not full_(add(e, w)) and room.get(add(e, w)) == here: done.add((e, f)); lot.append(e)
            rest = Counter(colour(e, f) for e in lot if (e, f) in named)
            if rest: odd += [(e, f, rest) for e in lot if (e, f) not in named and colour(e, f) not in rest]
    bad_ = [(c, f, at[c]['form'] or at[c]['type'], colour(c, f), dict(rest), e) for c, f, rest in odd for e in [seen(c, f)] if e]
    row('no side one sees keeps a paint nobody named, or none, unlike the rest of its own surface', not bad_, f'{len(eyes)} places to stand or crouch; {len(odd)} unlike and not named, {len(bad_)} of them seen {[(b[0], b[1]) for b in bad_[:6]]}')
    for b in bad_: print('    left over' if b[3][0] else '    never painted', *b[:3], b[3][0], 'by', {k[0]: v for k, v in b[4].items()}, 'seen from', b[5])


FACED = set()                                                               # sides a room's file says for itself (check_rooms.py holds them)


def main():
    a = argparse.ArgumentParser(); a.add_argument('--model', default='F:/Galhack test/frigate/scripts-hullA')
    a.add_argument('--file', default=os.path.join(X.REPO, 'prototypes/slice/data/blueprints/frigate-wide.gbp')); a = a.parse_args()
    a.file = os.path.abspath(a.file)
    head, paints, blocks, fields = read(a.file)
    m = X.Model(a.model, roomed=False); before = {c: v for c, v in rooms.standing(m, X).items()}; mask0 = {c: m.best[m.idx(c)] for c, v in before.items() if v[0] == 'hull'}; m.put_rooms()     # the ship as the scripts draw it, then the agreed rooms into it
    s, O = m.s, m.O; cat = X.catalogue(); pts = X.shapes(); turn = dict(X.TURNS)
    core = [b for b in blocks if b['type'] == 'core']
    row('one core, on 0 along the ship', len(core) == 1 and core[0]['at'][2] == 0)
    K = next(d['b'][4] for d in s.dev if d['id'] == 'core')
    back = lambda p: (p[0], p[1], K - p[2])                                    # the game's cell to the drawing's
    armour = {v: k for k, v in X.PLATING.items()}
    # every cell the file fills, in the drawing's frame
    full, hull, dev, over, trim, slim = {}, {}, [], 0, {}, {}                   # (slim: the agreed rooms' thin shapes, what eight corners can't hold)
    lean = {back(q['at']) for f_ in check_rooms.asked().values() for q in f_['put'] if q['type'] in armour and q['form'] and (q['form'] not in pts or X.corners(pts[q['form']]) is None)}
    drawn = {q['c']: q for r in m.dress.rooms for q in r.shape}                # the dressing's thin shapes (dress.py)
    for b in blocks:
        R = turn[b['rot']]
        if b['type'] == X.PLATING[1] and back(b['at']) in drawn: c = back(b['at']); trim[c] = b; cs = [c]
        elif b['type'] in armour and b['form'] and back(b['at']) in lean: c = back(b['at']); slim[c] = b; cs = [c]
        elif b['type'] in armour:
            c = back(b['at']); q = pts[b['form'] or 'cube'] @ R.T * X.FLIP
            b['pts'] = q; hull[c] = b; cs = [c]; b['mask'] = X.corners(q)
        else:
            z = X.size_of(cat[b['type']]); cs = [back(tuple(np.array(b['at']) + R @ np.array(k))) for k in np.ndindex(*z)]
            b['box'] = tuple(v for k in range(3) for v in (min(c[k] for c in cs), max(c[k] for c in cs) + 1)); dev.append(b)
            b['front'], b['up'] = tuple(int(v) for v in -R[:, 2] * X.FLIP), tuple(int(v) for v in R[:, 1] * X.FLIP)
        b['cells'] = cs
        for c in cs: over += c in full; full[c] = b
    row('no two blocks in one cell', over == 0, f'{len(blocks)} blocks, {len(full)} cells')

    RM = check_rooms.Rooms(m, before, blocks, full, turn, pts, cat, back, row); RM.file, RM.mask, RM.lamps = a.file, mask0, {tuple(l['c']) for l in m.lamps} | {tuple(v[1]['c']) for v in before.values() if v[0] == 'lamp'}
    RM.stood = {c for r in m.dress.rooms for d in r.deco if d['on'] == 'y+' and not m.dress.pieces[d['id']].get('walk') for c in X.cells(d['b'])}
    RM.built(); FACED.update(RM.sides(paints))

    # 1. the hull: shape, turn and plating of every block
    body = {tuple(int(v) for v in i + O): i for i in np.argwhere(m.body)}
    wrong = [c for c, i in body.items() if c not in hull or hull[c]['mask'] != int(m.best[tuple(i)])]
    row('every hull block there, in its drawn shape and turn', not wrong, f'{len(body) - len(wrong)} of {len(body)} {wrong[:4]}')
    wrong = [c for c, i in body.items() if c in hull and armour[hull[c]['type']] != int(m.P[tuple(i)])]
    n = Counter(hull[c]['type'] for c in body if c in hull); row('every hull block in its drawn plating', not wrong, ', '.join(f'{k} {v}' for k, v in sorted(n.items())))
    win = {c for w in m.PL.WINDOWS for c in X.cells(w) if c in body}
    if 'deck3glass' in sys.modules: DG = sys.modules['deck3glass']; win = win - DG.solid() | {c for w in DG.panes() for c in X.cells(w)}   # deck 3's, the cabins' and the lounge's own
    win = {c for c in win if c not in m.changed} | {back(q['at']) for f in RM.files.values() for q in f['put'] if q['type'] == X.PLATING[5]}      # and the agreed rooms'
    row('glass on the windows of plating.py, deck3glass.py and the agreed rooms and nowhere else', {c for c in hull if hull[c]['type'] == X.PLATING[5]} == win, f'{len(win)} blocks')
    frame = {tuple(d['b'][::2]) for d in s.dev if d['id'].startswith('forcefield')}
    ramp = {c for x0, x1, z0, z1, _ in s.ramps for c in X.cells((x0, x1, s.fields[0]['b'][2] - (z1 - z0) // 2, s.fields[0]['b'][2], z0, z1))}
    extra = [c for c in hull if c not in body]; stray = [c for c in extra if c not in frame and c not in ramp]
    row('no block that isn\'t drawn', not stray, f'{sum(c in ramp for c in extra)} of the ramp and {sum(c in frame for c in extra)} frame corners besides {stray[:4]}')
    # the ramp's top is the drawn slope
    off = 0
    for x0, x1, z0, z1, _ in s.ramps:
        h = s.fields[0]['b'][2]; foot = h - (z1 - z0) // 2      # one down in two, whatever its length
        for x in range(x0, x1):
            for z in range(z0, z1):
                col = [(c, hull[c]) for y in range(foot, h) for c in [(x, y, z)] if c in hull]
                top = lambda e: max(c[1] + .5 + q[1] for c, b in col for q in b['pts'] if abs(q[2] - (e - .5)) < 1e-6)
                off += abs(top(0) - (h - (z - z0) / 2)) > 1e-6 or abs(top(1) - (h - (z + 1 - z0) / 2)) > 1e-6
    row('the ramp\'s top is the drawn slope, floor to foot', off == 0)

    # 2. every device: where, and which way
    left = list(dev); miss, turned = [], []
    f = s.fields[0]['b']; J = X.WAYS; beam = {tuple(c): (st, n, u) for c, _, st, n, u in s.beams}
    AIM = {'': (0, 0, -1), 'b': (0, -1, -1), 'c': (0, -1, 0), 'd': (-1, -1, -.5)}       # GreySheetTest.Lights: each style's way in its own block
    def take(id_, box):
        for b in left:
            if b['type'] == id_ and b['box'] == tuple(box): left.remove(b); return b
    for d in s.dev:
        c = tuple(d['b'][::2]); box = tuple(d['b'])
        if c in frame: q = [min(max(c[k], f[2 * k]), f[2 * k + 1] - 1) for k in range(3)]; box = tuple(v for k in q for v in (k, k + 1))
        b = take(d['id'], box)
        if not b: miss.append((d['id'], box)); continue
        if d['id'].startswith('thruster'):                                     # by what plating.py says each drawn face does
            does = {'z+': 'z+', 'z-': 'z-', 'y-': 'y+', 'y+': 'y-', 'x-': 'x-', 'x+': 'x+'}[d['face']]     # forward, braking, lift, down, to port, to starboard
            if b['front'] != J[does]: turned.append((d['id'], box))
        elif d['face'] and b['front'] != J[d['face']]: turned.append((d['id'], box))
        if d['id'] == 'spotlight':
            st, n, u = beam[c]; R = turn[b['rot']]; got = R @ np.array(AIM[b['form']], float) * X.FLIP; got /= np.linalg.norm(got)
            n, u = np.array(n, float), np.array(u, float); want = {'A': n, 'B': n + u, 'C': u, 'D': u + n / 2}[st]; want /= np.linalg.norm(want)
            if got @ want < .9999 or b['form'] != {'A': '', 'B': 'b', 'C': 'c', 'D': 'd'}[st]: turned.append((d['id'], c, got.round(2).tolist(), want.round(2).tolist()))
    row('every device in its drawn cells (the field\'s emitters one in)', not miss, f'{len(s.dev) - len(miss)} of {len(s.dev)} {miss[:4]}')
    row('every device with a drawn front looks that way, every searchlight aims as drawn', not turned, f"{sum(bool(d['face']) for d in s.dev)} fronts, {len(beam)} searchlights {turned[:4]}")
    lamps = [l for l in m.lamps if not take('light', tuple(v for k in l['c'] for v in (k, k + 1)))]
    row('every ceiling lamp', not lamps, f'{len(m.lamps) - len(lamps)} of {len(m.lamps)}')
    nav = {tuple(b['box'][::2]): b['light'] for b in dev if b['light'] and tuple(b['box'][::2]) not in {tuple(l['c']) for l in m.lamps}}; row('the navigation lamps\' colours', nav == {tuple(c): f"{h[1:]}:steady:0.5:0" for c, h in s.nav}, str(len(nav)))
    shut = [take(b['type'], b['box']) for b in list(left) if b['type'].startswith('door-')]
    way = {tuple(d['b']) for d in s.doors}
    want = {tuple(d.get('leaf', d['b'])) for d in s.doors if d['shut']}; row('a door in every doorway drawn as one, none in an open way', {b['box'] for b in shut} == want and len(shut) == len(want), f'{len(shut)} doors, {len(way) - len(want)} open ways'); row('no device that isn\'t drawn', not left, str([(b['type'], b['box']) for b in left[:4]]))

    # 3. it holds together: a face with area on both sides, a device only by the sides it takes hold with (Building.Refusals)
    def grips(b, c, w):
        """Block b, at its cell c, has something of a flat side to the way w."""
        if id(b) in thin: return w in thin[id(b)]
        if 'pts' in b:
            a_ = next(i for i in range(3) if w[i]); return sum(abs(q[a_] - w[a_] * .5) < 1e-6 for q in {tuple(np.round(p, 4)) for p in b['pts']}) >= 3
        t = cat[b['type']]; at = t.get('attach', 'all')
        if at == 'all': return True
        R = turn[b['rot']]; return any(tuple(int(v) for v in R @ np.array(X.VEC[k]) * X.FLIP) == w for k in at)
    thin = {id(b): touches(m, drawn[c], turn[b['rot']]) for c, b in trim.items()} | {id(b): RM.side(b, turn[b['rot']]) for b in slim.values()}
    seen, todo = {id(core[0])}, deque([core[0]])
    while todo:
        b = todo.popleft()
        for c in b['cells']:
            for w in SIDES:
                o = full.get(tuple(np.array(c) + w))
                if o is None or id(o) in seen or o is b: continue
                if grips(b, c, w) and grips(o, None, tuple(-v for v in w)): seen.add(id(o)); todo.append(o)
    loose = [(b['type'], b['cells'][0]) for b in blocks if id(b) not in seen]
    row('every block joined to the core by sides that grip', not loose, f'{len(loose)} loose {loose[:6]}')
    beds = [b['box'] for b in dev if (cat[b['type']].get('living') or {}).get('headroom') and any((c[0], c[1] + 1, c[2]) in full for c in b['cells'])]
    steps = re.search(r'LevelNames = \{([^}]*)\}', open(os.path.join(X.REPO, 'prototypes/building/src/Structures/LightSettings.cs'), encoding='utf-8').read()).group(1); names = re.findall(r'"(\w+)"', steps); mid = names.index('NORMAL')
    odd = [b['light'] for b in blocks if b['light'] and not -mid <= int((b['light'].split(':') + ['0'] * 5)[4]) < len(names) - mid]
    row('every lamp at a brightness this tree\'s game has', not odd, f"{', '.join(names)} {len(odd)} not")
    RM.backs(); RM.gaps(); RM.ways(); dressing(m, a, trim, turn, cat, full, RM)
    row('headroom over every bed', not beds, str(beds[:3]))
    jets = []
    for b in dev:
        if not b['type'].startswith('thruster'): continue
        w = tuple(-v for v in b['front']); a_ = next(i for i in range(3) if w[i])
        for c in b['cells']:
            q = np.array(c) + w
            if tuple(q) in full and full[tuple(q)] is b: continue
            for k in range(5):
                if tuple(q + np.array(w) * k) in full: jets.append((b['type'], b['box'])); break
    row('every nozzle open for 5 m', not jets, str([(i, tuple(int(v) for v in b)) for i, b in jets[:3]]))
    for (xs, ys, zs), tier in fields:
        rect = [back((x, y, z)) for x in xs for y in ys for z in zs]; em = [c for c in rect if c in full and full[c]['type'].startswith('forcefield')]
        ends = {(x, y) for x in (min(c[0] for c in rect), max(c[0] for c in rect)) for y in (min(c[1] for c in rect), max(c[1] for c in rect))}
        want = set(X.cells((*f[:4], f[4], f[4] + 1)))
        row('the field is the drawn opening, clear but for an emitter in each corner', set(rect) == want and {c[:2] for c in em} == ends and sum(c in full for c in rect) == 4, f'{len(xs)} by {len(ys)}, {tier}')
        edge = [tuple(np.array(c) + w) for c in rect for w in SIDES[:4] if tuple(np.array(c) + w) not in want]
        weak = [c for c in edge if c not in hull or armour[hull[c]['type']] < X.OUTER or armour[hull[c]['type']] == 5]
        row('every block round the field hardened', not weak, f'{len(edge) - len(weak)} of {len(edge)}')

    # 4. air: what each room reaches with its doors shut, the field on and off
    def shutside(c, w):
        b = full.get(c)
        if b is None: return False
        if 'pts' in b:
            a_ = next(i for i in range(3) if w[i])
            return sum(abs(q[a_] - w[a_] * .5) < 1e-6 and all(abs(abs(v) - .5) < 1e-6 for v in q) for q in {tuple(np.round(p, 4)) for p in b['pts']}) == 4
        return b['type'].startswith('door-')
    box = [(min(c[k] for c in full) - 1, max(c[k] for c in full) + 1) for k in range(3)]
    def air(field, reach=False):
        rect = {back((x, y, z)) for (xs, ys, zs), _ in fields for x in xs for y in ys for z in zs} if field else set(); leaks = []
        out = {tuple(b[0] for b in box)}; q = deque(out)
        while q:
            c = q.popleft()
            for w in SIDES:
                n_ = tuple(c[k] + w[k] for k in range(3))
                if n_ in out or n_ in rect or not all(box[k][0] <= n_[k] <= box[k][1] for k in range(3)): continue
                if shutside(c, w) or shutside(n_, tuple(-v for v in w)): continue
                out.add(n_); q.append(n_)
        return out if reach else [r['name'] for r in s.rooms if any(c in out for c in X.cells(r['b']))]
    on, off_ = air(True), air(False); bay = {r['name'] for r in s.rooms if r['kind'] == 'bay'}
    row('every room holds its air with the field on', not on, f'{len(s.rooms)} rooms {on}'); row('with the field off only the bay loses its air', set(off_) == bay, str(off_))

    # the rooms joined on purpose are one space each, and nothing else is in it; and the life support against everything sealed
    def space(c):
        seen_ = {c}; q = deque(seen_)
        while q:
            c = q.popleft()
            for w in SIDES:
                n_ = tuple(c[k] + w[k] for k in range(3))
                if n_ not in seen_ and all(box[k][0] <= n_[k] <= box[k][1] for k in range(3)) and not shutside(c, w) and not shutside(n_, tuple(-v for v in w)): seen_.add(n_); q.append(n_)
        return seen_
    byname = {r['name']: r for r in s.rooms}; shafts = [q['b'] for q in s.rooms if q['kind'] == 'shaft'] + [d['b'] for d in s.doors]; openc = lambda r: [c for c in X.cells(r['b']) if c not in full and (r['kind'] == 'shaft' or not any(X.inside(b, c) for b in shafts))]; one = []; apart = []
    for pair in [sorted(p) for f_ in RM.files.values() for p in f_['joined']] + [[n_] for n_ in sorted({n_ for f_ in RM.files.values() for n_ in (f_['room'], *f_['box']) if n_ in byname})]:
        cs = space(openc(byname[pair[0]])[0]); lost_ = [(n_, len(k_), back(min(k_))) for n_ in pair for k_ in [set(openc(byname[n_])) - cs] if k_]; more = [r['name'] for r in s.rooms if r['name'] not in pair and any(c in cs for c in openc(r))]
        if len(pair) > 1: one.append(f"{' and '.join(pair)}: {len(cs)} m3" + (f', with {more}' if more else ''))
        if lost_: apart.append((pair, lost_))
    row('each changed room is one airtight space, and so are the rooms joined on purpose', not apart, f"{'; '.join(one)} {apart}")
    out_ = air(True, True); held = [c for c in np.ndindex(*(box[k][1] - box[k][0] + 1 for k in range(3)))]; held = sum(1 for c in held for c_ in [tuple(int(c[k]) + box[k][0] for k in range(3))] if c_ not in out_ and (c_ not in full or full[c_]['form'] and full[c_]['type'] in armour))
    gives = [(b['type'], cat[b['type']]['air']) for b in dev if b['type'].startswith('life-support')]; sum_ = sum(v for _, v in gives)
    row('life support for every sealed metre', sum_ >= held, f"{sum_} m3 for {held} m3 with every partly filled cell counted ({', '.join(f'{k} {v}' for k, v in gives)}); with one out: " + ', '.join(f'without the {k} {100 * min(1, (sum_ - v) / held):.0f}%' for k, v in gives))

    # 5. paint: every side of both drawings, looked up in the file
    pat = {None: m.LV.NONE, 'stripes': m.LV.STRIPE, 'chevrons': m.LV.CHEV, 'checker': m.LV.CHECK, 'hazard': m.LV.HAZ}; rgb = lambda h: tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))
    def coat(c, face):
        n = hull[c]['paint'][X.FACES.index(face)]
        if n == '-': return None
        p = paints[n]; k = pat[p.get('pattern')] if 'stencil' not in p else m.LV.NONE; return rgb(p['base']), (rgb(p.get('accent', '2b2d42')) if k else None), k
    skip = {m.LI.CA.WALL, m.LI.CA.CUT, m.LI.CA.FLOOR, (150, 156, 163)}
    def sides(D, deck):
        for i, c in enumerate(D['at']):
            col = tuple(int(v) for v in D['K'][i])
            if deck and col in skip or c not in hull or hull[c]['type'] == X.PLATING[5]: continue
            T = np.array(D['T'][i], float); n = np.cross(T[1] - T[0], T[2] - T[0]); ar = np.linalg.norm(n) / 2; n /= 2 * ar
            if n @ (T.mean(0) - (np.array(c) + .5 + hull[c]['pts'].mean(0))) < 0: n = -n
            k = int(D['P'][i]); fc = X.closest(n * X.FLIP)
            if (back(c), fc) in FACED: continue                                # (its room's file has the say, held in check_rooms.sides)
            yield c, fc, (col, tuple(D['A'][i]) if k else None, k), ar
    inn = {}; tot = Counter(); wrong = Counter(); ex = []
    for k, D in m.decks.items():
        for c, fc, want, ar in sides(D, True):
            inn[(c, fc)] = 1; tot['inside'] += 1
            if coat(c, fc) != want: wrong['inside'] += 1; ex.append((c, fc, want, coat(c, fc)))
    for c, fc, want, ar in sides(m.scene, False):
        if (c, fc) in inn: continue
        tot['outside'] += 1
        if coat(c, fc) != want: wrong['outside'] += 1; ex.append((c, fc, want, coat(c, fc)))
    # the metre of wall in the force field's own plane wears the bay's colours, not the outside's (PLANNING, 23 Dec): the one place the outside differs from the approved drawing
    field_ = {((x, y, f['b'][4]), fc): (x, y, f['b'][4] - 1) for f in s.fields for x, fc in ((f['b'][0] - 1, '+x'), (f['b'][1], '-x')) for y in range(f['b'][2], f['b'][3])}
    other = {(e[0], e[1]) for e in ex if (e[0], e[1]) not in inn}; at_field = {k for k in other if k in field_}; beyond = {k for k in other if k not in field_ and int(m.best[m.idx(k[0])]) == 255}
    row("the outside is the approved one but for the metre of the bay's wall in the force field's plane, which runs on in the bay's colours", at_field and not beyond and all(coat(c, fc) == coat(field_[(c, fc)], fc) for c, fc in at_field), f'{len(at_field)} sides {sorted(at_field)}; others {sorted(beyond)}')
    known = {(e[0], e[1]) for e in ex} - at_field
    lone = [k for k in known if k[0] not in {(p[-1][0], next(r['b'][2] for r in s.rooms if r['deck'] == d) - 1, p[-1][1]) for d, _, w, p in m.LN.R if w.startswith('main hold')}]
    split = [k for k in lone if m.scene and int(m.best[m.idx(k[0])]) != 255]
    row("every painted side of both drawings has its colour and pattern, but the bay's wall at its field", len(lone) == len(split) and len(split) <= 8, f"outside {tot['outside'] - wrong['outside']} of {tot['outside']} triangles, inside {tot['inside'] - wrong['inside']} of {tot['inside']}; the arrow's block, and {len(split)} bevels two drawn colours meet on: {sorted(split)}; else {[(k, coat(*k), next(e[2] for e in ex if e[:2] == k)) for k in sorted(set(lone) - set(split))[:4]]}")
    # the bay's floor: a white outline a block wide round each parked craft's place (the owner, 22 Dec: "leave the hangs parking space markers as is"; a repaint of the room once covered them)
    lay = {(x, 1, z) for q in (k['b'] for k in s.craft) for x in range(q[0] - 1, q[1] + 1) for z in range(q[4] - 1, q[5] + 1) if x in (q[0] - 1, q[1]) or z in (q[4] - 1, q[5])}
    gone = sorted(back(c) for c in lay if c not in hull or (coat(c, '+y') or (0,))[0] != tuple(m.LV.WHITE))
    row("the bay's floor has the white outline of each craft's place", len(s.craft) == 3 and not gone, f"{', '.join(k['name'] for k in s.craft)}: {len(lay) - len(gone)} of {len(lay)} blocks white; not: {gone[:6]}")
    # the hold's big bay door stands between two ribs, which are its frame, a whole block each side from the floor to the lintel (the owner, 31 Dec)
    q = next(d['b'] for d in s.doors if d['b'][1] - d['b'][0] == 4 and d['b'][3] - d['b'][2] == 4); rib = [(x, y, q[5]) for x in (q[0] - 1, q[1]) for y in range(q[2], q[3] + 1)] + [(x, q[3], q[5]) for x in range(q[0], q[1])]
    odd = [back(c) for c in rib if c not in hull or hull[c]['type'] != 'base-block' or hull[c]['form']]; row("the main hold's bay door has a whole block for its frame on each side and over it", not odd, f"door {q}; not whole: {odd}")
    # signs and floor lines: every stencil in the file against the drawing, by what the game's own mask of it looks like where it lies
    marks = {(c, X.FACES[i]): paints[n]['stencil'] for c, b in hull.items() for i, n in enumerate(b['paint']) if n != '-' and 'stencil' in paints[n]}
    if marks:
        from PIL import Image
        src = open(os.path.join(X.REPO, 'prototypes/building/src/Structures/Stencils.cs'), encoding='utf-8-sig').read()
        known = re.search(r'Signs = @"(.*?)"', src, re.S).group(1).split(); known += [f'count_{i}' for i in range(1, 15)] + re.search(r'Joins = "(.*?)"', src).group(1).split()
        for w in re.search(r'Wings = "(.*?)"', src).group(1).split(): known += [f'{w}_main'] + [f'{w}_{v}{i}' for v in ('up', 'down') for i in range(1, 15)]
        sheet = np.array(Image.open(os.path.join(X.REPO, 'shared/Signs/stencils.png')).convert('L')); px = sheet.shape[1] // 16
        def mask(s): n, q = (s.split(':') + ['0'])[:2]; i = known.index(n); return np.rot90(sheet[i // 16 * px:i // 16 * px + px, i % 16 * px:i % 16 * px + px] > 127, -int(q) // 90)       # clockwise
        poor, none, near, drawn, under = [], [], [], set(), []
        for k, fy in m.sig.fy.items():
            for org, du, dv, tex, _ in m.LN.joined(k):                         # du: which way the picture's right lies; the floor's own picture has its right to starboard, its top to the bow
                mid = org + du / 2 + dv / 2; c = (int(np.floor(mid[0])), fy - 1, int(np.floor(mid[2]))); drawn.add((c, '+y'))
                if tuple(np.array(c) + (0, 1, 0)) in full and tuple(np.array(c) + (0, 1, 0)) in m.changed and full[tuple(np.array(c) + (0, 1, 0))]['type'] in armour: under.append(c); continue      # (an agreed room has put a block on that floor)
                got = marks.get((c, '+y')); q = coat(c, '+y')
                if got is None: (none if q[2] == m.LV.HAZ else poor).append((c, 'no mark')); continue
                a_ = tex[..., 3] > 127; a_ = np.rot90(a_, {(1, 0): 0, (0, -1): -1, (-1, 0): 2, (0, 1): 1}[(int(round(du[0])), int(round(du[2])))]); b_ = mask(got)
                a_ = np.array(Image.fromarray(a_).resize((px, px))); miss_ = (a_ & ~b_).sum() / a_.sum(); more = (b_ & ~a_).sum() / a_.sum()
                n = paints[hull[c]['paint'][2]]
                if miss_ > .08 or more > .08 and not (more < 1 and got.startswith('cobalt_main')) or rgb(n.get('accent', '2b2d42')) != tuple(int(v) for v in tex[0, 0, :3]): poor.append((c, got, round(float(miss_), 2), round(float(more), 2)))
                near += [c] if more > .08 else []
        floor_ = [k for k in marks if k[1] == '+y']
        row('every floor mark where the joined lines are drawn, its picture, way and colour', not poor and set(floor_) <= drawn, f'{len(floor_)} of {len(drawn)}; {len(under)} under the agreed rooms\' blocks; {len(near)} loose ends run on to the edge; on hazard paint, none: {[c for c, _ in none]} {poor[:4]}')
        # the walls: read each row from the left, as whoever stands before it does
        wall = {k: v for k, v in marks.items() if k[1] != '+y'}; left_ = dict(wall); seen_, lost = 0, []
        def at(w, i, y): n = w['n']; return (w['c'][0] - n[1] * i, y, w['c'][1] + n[0] * i), X.closest(np.array((n[0], 0, n[1])) * X.FLIP)
        def find(w, want, rows, on=True):
            for y in rows:
                for i in range(-len(want), len(want)):
                    ks = [at(w, i + j, y) for j in range(len(want))]
                    if all(left_.get(k) == v for k, v in zip(ks, want)) and (not on or any(k[0][::2] == tuple(w['c']) for k in ks)): return ks
        for t in m.sig.tiles:
            fy = m.sig.fy[t['deck']]
            if 'row' in t:                                                     # wayfinding.txt says which block has which symbol: that one, and nothing else will do
                ks = [k for i, v in enumerate(t['sym']) for k in [at(t, i, fy + t['row'])] if left_.get(k) == v]; [left_.pop(k) for k in ks]
                seen_ += len(ks) == len(t['sym']); lost += [] if len(ks) == len(t['sym']) else [(t['of'], t['deck'], len(t['sym']) - len(ks))]; continue
            want = t['sym'] or [f"count_{t['num']}"] if t['sym'] or t['num'] else [{1: 'cobalt', 2: 'yellow', 3: 'white'}[t['deck']] + (f"_up{t['mark']}" if t['mark'] else '_main')]
            ks = find(t, want, range(fy + 1, fy + 4)) or [k for j in range(3) for k in (find(t, [v], [fy + j + 1]) for v in want) if k for k in k]
            for k in ks: left_.pop(k, None)
            seen_ += len(ks) == len(want); lost += [] if len(ks) == len(want) else [(t['of'], t['deck'], len(want) - len(ks))]
        WAY_ = {0: 'arrow:270', 90: 'arrow', -90: 'arrow:180', 180: 'arrow:90'}; shown = []
        for w in m.sig.shows:
            if 'cells' in w:
                side_ = X.closest(np.array((w['n'][0], 0, w['n'][1])) * X.FLIP); ks = [(c, side_) for c, (v, q) in w['cells'] if left_.get((c, side_)) == v + (f':{q * 90}' if q else '')]
                if len(ks) == len(w['cells']): shown.append(w['key']); [left_.pop(k) for k in ks]
                continue
            fy = m.sig.fy[w['deck']]; got = [find(w, [WAY_.get(int(a), '?')] + [k + (f":{w['turn'][k] * 90}" if k in w.get('turn', {}) else '') for k in q], range(fy + 1, fy + 6), False) for a, q in w['groups']]          # (its rows start one under another, or one block in, and one of them crosses the wall's own block)
            if all(got) and max(np.ptp(np.array([g[0][0][::2] for g in got]), axis=0)) <= 1 and any(k[0][::2] == tuple(w['c']) for g in got for k in g) and all(a[0][0][1] > b[0][0][1] for a, b in zip(got, got[1:])): shown.append(w['key']); [left_.pop(k, None) for g in got for k in g]
        hung = {}
        for t in (l.split() for l in open(a.file, encoding='utf-8') if l.startswith('deco sign-plate')):                                  # (on a covered wall it is a small plate of its own: its cell is the one before the wall)
            on = next(v[3:] for v in t if v.startswith('on=')); w = back(tuple(int(t[2 + k]) - X.VEC[on][k] for k in range(3)))
            name = paints[next(v[6:] for v in t if v.startswith('paint='))].get('stencil'); sound = hull.get(w, {'form': 1})['form'] == '' and hull[w]['type'] != X.PLATING[5] and back(tuple(int(v) for v in t[2:5])) not in full and (w, on) not in left_
            if sound and name == 'radiation': left_[(w, on)] = name
            else: hung[(w, on)] = name if sound else f'{name}: nothing behind it, or something before it'
        ask = {(t['c'], X.closest(np.array((t['n'][0], 0, t['n'][1])) * X.FLIP)): t for t in m.sig.plates}; ways_ = {c for d in s.doors for c in X.cells(d['b'])}; high = []
        for (c, on), t in ask.items():                                          # at eye height, or straight over its door; one a door
            low_ = max(y for y in m.sig.fy.values() if y <= c[1])
            if c[1] != low_ + 1 and not ((c[0], c[1] - 1, c[2]) in ways_ and c[1] <= low_ + 6): high.append(t['of'])
            if any(o != (c, on) and o[1] == on and o[0][1] // 5 == c[1] // 5 and sum(abs(o[0][k] - c[k]) for k in range(3)) == 1 for o in ask): high.append(t['of'] + ', two side by side')
        row('every door sign a small plate of its own, where wayfinding.txt has it, at eye height beside the door or straight over it', hung == {k: t['sym'] for k, t in ask.items()} and not high, f'{len(hung)} plates; missing {[t["of"] for k, t in ask.items() if hung.get(k) != t["sym"]][:4]}, not asked for {[k for k in hung if k not in ask][:4]}; placed otherwise {high[:4]}')
        # the framed boards: each the one asked for, on a whole wall at eye height, nothing before it, and every stripe on it the colour of a floor line in reach on the side its arrow points to
        got_ = {}; floor_ = {}
        for c, b in hull.items():
            n = b['paint'][2]
            if n != '-' and 'stencil' in paints[n] and 'accent' in paints[n]: floor_.setdefault(paints[n]['accent'], []).append(c)
        for t in (l.split() for l in open(a.file, encoding='utf-8') if l.startswith('deco sign-board')):
            on = next(v[3:] for v in t if v.startswith('on=')); p = tuple(int(v) for v in t[2:5]); w = back(tuple(p[k] - X.VEC[on][k] for k in range(3)))
            sound = hull.get(w, {'form': 1})['form'] == '' and hull[w]['type'] != X.PLATING[5] and back(p) not in full and (w, on) not in left_ and (w, on) not in hung
            got_[(w, on)] = (t[1] if sound else f'{t[1]}: nothing behind it, or something before it', [None if n == '-' else (paints[n].get('stencil'), paints[n]['base'], paints[n].get('accent')) for n in next(v[6:] for v in t if v.startswith('paint=')).split(',')])
        want_, off_ = {}, []; hx = lambda c: '%02x%02x%02x' % tuple(c)
        for w in m.sig.hung:
            on = X.closest(np.array((w['n'][0], 0, w['n'][1])) * X.FLIP); c = w['c']; low_ = max(y for y in m.sig.fy.values() if y <= c[1])
            want_[(c, on)] = (w['piece'], ([None if s_ is None and h is None else (s_ + (f':{q * 90}' if q else '') if s_ else None, hx(h or X.BOARD[0]), hx(X.BOARD[1])) for s_, q, h in w['places']] + [None] * 6)[:6])
            if c[1] != low_ + 1: off_.append(f"{w['key']} not at eye height")
            wide = 2 if w['piece'] == 'sign-board-short' else 3
            for i, (s_, q, h) in enumerate(w['places']):
                if h is None: continue
                r = i // wide * wide; side = -1 if w['places'][r][0] == 'arrow' else 1                                                  # (the way its row points)
                if not any(f_[1] == low_ - 1 and np.hypot(f_[0] - c[0], f_[2] - c[2]) < 9 and (f_[0] - c[0]) * w['n'][0] + (f_[2] - c[2]) * w['n'][1] > 0 and side * ((f_[0] - c[0]) * -w['n'][1] + (f_[2] - c[2]) * w['n'][0]) > 0 for f_ in floor_.get(hx(h), ())): off_.append(f"{w['key']}: no {hx(h)} line that way")
        row('every direction sign the framed board wayfinding.txt has, at eye height on a whole wall, each stripe the colour of a floor line that goes the way its arrow points', got_ == want_ and not off_, f"{''.join(w['key'] for w in m.sig.hung)} {off_} {[k for k in {**got_, **want_} if got_.get(k) != want_.get(k)][:3]}")
        hatch = []                                                                                                                        # each crawlway's hatch has the radiation sign over it, beside it, or over the lamp that hangs over it
        for n in (m.crawl.WAYS if m.crawl else ()):
            top = max(m.crawl.T(c) for c in m.crawl.WAYS[n]['door']); ks = [k for k, v in left_.items() if v == 'radiation' and max(abs(a - b) for a, b in zip(k[0], top)) == 1] or [k for k, v in left_.items() if v == 'radiation' and (k[0][0], k[0][2]) == (top[0], top[2]) and k[0][1] == top[1] + 2]
            if ks: left_.pop(ks[0])
            else: hatch.append(n)
        row('the radiation sign at every crawlway\'s hatch', not hatch, str(hatch))
        blind = [k for k in wall if tuple(np.array(k[0]) + np.array(X.VEC[k[1]]) * X.FLIP) in full]
        bar_ = next((l.split()[1:] for l in open(a.file, encoding='utf-8') if l.startswith('bar ')), []); has_ = {l.split()[4] for l in open(a.file, encoding='utf-8') if l.startswith('block ')}
        row('the bar it starts with has nine slots, the mining laser on one, and a block aboard for every gun and turret on it', len(bar_) == 9 and 'lasers' in bar_ and all('.' not in k or k.split('.')[1] in has_ for k in bar_), ' '.join(bar_))
        row('every wall sign one of the drawing\'s or of wayfinding.txt, on its wall, none missing, none behind a door or a device', not left_ and not blind and not lost and len(shown) == len(m.sig.shows), f'{seen_} of {len(m.sig.tiles)} whole, direction signs {shown}; not whole: {lost} {list(left_.items())[:4]} {blind[:4]}')
        stores = {t['of'] for t in [*m.sig.tiles, *m.sig.plates]} & {r['name'] for r in s.rooms if r['kind'] == 'store'}; row('a sign at each store, the ready room\'s own', stores == {r['name'] for r in s.rooms if r['kind'] == 'store'} and 'ready_room' in [*wall.values(), *(t['sym'] for t in m.sig.plates)], str(sorted(stores)))
    # the ramp's top: each drawn mark on the blocks under it, the plain grey on the rest
    n0 = len(m.scene['at']); marks, plain = {}, set()
    for x0, x1, z0, z1, _ in s.ramps:
        for i in range(n0, len(m.scene['T'])):
            q = np.array(m.scene['T'][i], float)
            if q[:, 0].min() < x0 - .01 or q[:, 0].max() > x1 + .01 or q[:, 2].min() < z0 - .01 or q[:, 2].max() > z1 + .01 or q[:, 1].max() > f[2] + .1: continue
            nr = np.cross(q[1] - q[0], q[2] - q[0])
            if abs(nr[1]) < .5 * np.linalg.norm(nr): continue
            k = int(m.scene['P'][i]); want = (tuple(int(v) for v in m.scene['K'][i]), tuple(m.scene['A'][i]) if k else None, k)
            for a_ in np.linspace(.03, .94, 30):
                for b_ in np.linspace(.03, .97 - a_, 30):
                    v = q[0] + (q[1] - q[0]) * a_ + (q[2] - q[0]) * b_; g = (int(np.floor(v[0])), int(np.floor(v[2])))
                    if q[:, 1].max() > f[2] - (q[:, 2].min() - z0) / 2 + .01: marks.setdefault(g, set()).add(want)      # (a mark lies a hair over the slope)
                    else: plain.add(want)
    wrong = [c for c, b in hull.items() if c in ramp and b['form'] and {coat(c, '+y')} != marks.get((c[0], c[2]), plain)]
    row('the ramp\'s hazard strips, white bars and grey as drawn', not wrong and len(marks) > 0, f'{len(marks)} marked blocks {wrong[:4]}')
    sheets(m, blocks, back, RM.S); unclad(m, blocks, back, RM.S, fields) if any(b['lined'] for b in blocks) else None; leftover(m, blocks, back, RM.S, paints)
    row('no glass painted', all(set(b['paint']) == {'-'} for b in hull.values() if b['type'] == X.PLATING[5]))

    # sides one can see with no paint on them, and what they look into: said, not failed (the drawings leave some bare)
    bare = Counter(); eg = {}; out = air(True, True)
    spaces = [(r['b'], r['name'] if r['kind'] in ('bay', 'shaft') else 'rooms') for r in s.rooms] + [(d['b'], 'doorways') for d in s.doors]
    for c, b in hull.items():
        if b['type'] == X.PLATING[5]: continue
        for w in SIDES:
            q = tuple(c[k] + w[k] for k in range(3))
            if q in full or not grips(b, c, w) or b['paint'][X.FACES.index(X.closest(np.array(w) * X.FLIP))] != '-': continue
            k = next((n_ for v, n_ in spaces if X.inside(v, q)), 'outside' if q in out else 'shut hollows, never seen'); bare[k] += 1; eg.setdefault(k, (c, w))

    # 6. what it weighs, from the file, beside plating.py's sums
    W = {k: v for k, v in zip(X.PLATING.values(), m.PL.W[1:])}; vol = {}
    for n_, p in pts.items():
        from scipy.spatial import ConvexHull
        vol[n_] = ConvexHull(p).volume
    part = Counter()
    for c, b in hull.items(): part['hull' if c in body else 'ramp' if c in ramp else 'frame corners'] += W[b['type']] * vol[b['form'] or 'cube']
    for b in dev: part['doors' if b['type'].startswith('door-') else 'ceiling lamps' if b['type'] == 'light' and not b['light'] else 'devices'] += cat[b['type']].get('mass', 0)
    import dress as DR
    for c, b in trim.items(): part['the rooms\' ribs, slopes and pipes'] += W[b['type']] * DR.VOL[b['form']]
    for b in slim.values(): part['the agreed rooms\' thin shapes'] += W[b['type']] * RM.S.volume(b['form'])
    drawn = sum(W[X.PLATING[int(m.P[tuple(i)])]] * m.PL.vol(int(m.best[tuple(i)])) for i in body.values()) + sum(cat[d['id']].get('mass', 0) for d in s.dev)
    same = part['hull'] + part['devices']; row('hull and devices weigh what the drawing\'s sums say', abs(same - drawn) < .5, f'{same:.1f} t of {drawn:.1f} t')
    print(f"{a.file}\n{head.get('name')}, against {m.folder}")
    for w, ok, n_ in said: print(f"  {'ok ' if ok else 'NOT'} {w}" + (f': {n_}' if n_ else ''))
    print('  weight, t: ' + ', '.join(f'{k} {v:.1f}' for k, v in part.items()) + f'; all {sum(part.values()):.1f}')
    print('  sides left bare: ' + (', '.join(f'{k} {v} (e.g. {eg[k]})' for k, v in bare.items()) or 'none'))
    print('the file is the drawing' if not bad else f'{len(bad)} differ'); sys.exit(bool(bad))


if __name__ == '__main__': main()
