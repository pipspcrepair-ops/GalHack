"""The built ship's own lines, traced on the file the game saved it to (FrigateTest --part=built --save=file) and set beside the plan's.

    python tools/frigate-wide/built.py --file as-built.gbp [--model folder]

Every block and device comes from the file, none from the drawing: the drawing only names what is looked for. Turret cover, every gun's line with
its spread, the lines of fire to the core, shield, generators and drives, the medbay's and the core room's doors as a pair, the lounge's view, the
searchlights and what each turret stands on. check.py --file holds the same file against the drawing block by block.
"""
import argparse, contextlib, io, os, sys
import numpy as np
import export as X, check as CK


def main():
    a = argparse.ArgumentParser(); a.add_argument('--model', default='F:/Galhack test/frigate/scripts-hullA'); a.add_argument('--file', required=True); a = a.parse_args()
    path = os.path.abspath(a.file); _, _, blocks, fields = CK.read(path)
    m = X.Model(a.model); s, O = m.s, np.array(m.O); cat = X.catalogue(); pts = X.shapes(); turn = dict(X.TURNS); K = next(d['b'][4] for d in s.dev if d['id'] == 'core')
    back = lambda p: (p[0], p[1], K - p[2]); armour = {v: k for k, v in X.PLATING.items()}; NAME = {1: 'bare', 2: 'iron', 3: 'hardened', 4: 'combat', 5: 'glass'}
    P = np.zeros(m.P.shape, int); solid = np.zeros(m.best.shape, m.best.dtype); dev = []; half = []
    thin = {q['c'] for r in m.dress.rooms for q in r.shape}                   # the rooms' ribs, posts and pipes, bare and part of a block each: nothing here counts on them to stop a line
    for b in blocks:
        if b['type'] in armour:
            if back(b['at']) in thin or armour[b['type']] == 1 and ((b['form'] or 'cube') not in pts or X.corners(pts[b['form'] or 'cube']) is None and not b['form'].startswith('slope-2')): continue
            i = tuple(np.array(back(b['at'])) - O); half += [i] if b['form'].startswith('slope-2') and any(x0 <= i[0] + O[0] < x1 and z0 <= i[2] + O[2] < z1 for x0, x1, z0, z1, _ in s.ramps) else []; P[i] = armour[b['type']]; solid[i] = X.corners(pts[b['form'] or 'cube'] @ turn[b['rot']].T * X.FLIP) or 1; continue   # (the ramp's half slopes stand on no corners)
        cs = [back(tuple(np.array(b['at']) + turn[b['rot']] @ np.array(k))) for k in np.ndindex(*X.size_of(cat[b['type']]))]
        box = tuple(int(v) for k in range(3) for v in (min(c[k] for c in cs), max(c[k] for c in cs) + 1))
        front = tuple(int(v) for v in -turn[b['rot']][:, 2] * X.FLIP)
        if not b['type'].startswith('door-'): dev.append(dict(id=b['type'], b=box, face='', front=front, label=None))
    # the doorways the traces hold open: the plan's as the agreed rooms leave them, each with a door in it a door of the file (a wall stands where one was moved from)
    doors = m.s.doors; stand = {back(tuple(np.array(b['at']) + turn[b['rot']] @ np.array(k))) for b in blocks if b['type'].startswith('door-') for k in np.ndindex(*X.size_of(cat[b['type']]))}
    lost = [tuple(int(v) for v in d['b']) for d in doors if d['shut'] and not set(X.cells(d.get('leaf', d['b']))) <= stand]
    if lost: raise SystemExit(f'no door of the file stands in the doorways {lost}')
    # the plan's own traces, run on these blocks: its hull, plating and devices put aside for the file's
    os.chdir(a.model)
    with contextlib.redirect_stdout(io.StringIO()):
        import plating, frigates, form
        drawn = plating.plate()
        for d in dev:                                                                                  # which way a thruster pushes, for its jet
            old = next((e for e in s.dev if e['id'] == d['id'] and tuple(e['b']) == d['b']), None); d['face'] = old['face'] if old and old['face'] else ''
        mine = [d for d in dev if d['id'] != 'light']; lamps = {tuple(c) for c, _ in s.nav}; mine += [d for d in dev if d['id'] == 'light' and d['b'][::2] in lamps]
        ship, _ = frigates.wide(); ship.dev, ship.doors = mine, doors
        plating.plate = lambda: (ship, solid, drawn[2], P > 0, P)
        import trace, arcs, beams
        beams.solid = solid > 0; beams.solid[-20 - O[0]:20 - O[0], 2 - O[1]:12 - O[1], 22 - O[2]:48 - O[2]] = False; beams.best = solid; beams.solid[tuple(np.array(half).T)] = False      # (a ramp's sloped top is ground to light, not a wall)
        NOW = list(beams.NOW)
        import checks
    print(f'{path}: {len(blocks)} blocks, {len(dev)} devices, field {[(f[1], [len(r) for r in f[0]]) for f in fields]}')
    assert checks.TR.P is P and checks.best is solid, 'the traces are not on the file\'s blocks'
    beams.NOW = NOW; sys.argv = ['checks', 'x']; exec(compile(open('checks.py', encoding='utf-8').read(), 'checks.py', 'exec'), dict(__name__='checks'))
    exec(compile(open('pair.py', encoding='utf-8').read(), 'pair.py', 'exec'), dict(__name__='pair'))
    # the pilot's eye, over the command chair, through every pane of the bridge: what of the ship's own stands in the way outside it
    c = next(d['b'] for d in mine if d['id'] == 'command-chair'); eye = np.array([(c[0] + c[1]) / 2, c[2] + 1.35, c[5] - .5]); g = P.copy(); seen = 0; what = {}
    for ya in np.radians(np.arange(-70, 71, 1.)):
        for pi in np.radians(np.arange(-35, 31, 1.)):
            v = np.array([np.sin(ya) * np.cos(pi), np.sin(pi), np.cos(ya) * np.cos(pi)]); q = np.floor(eye + v * np.arange(.6, 60, .1)[:, None]).astype(int); i = q - O; w = ((i >= 0) & (i < g.shape)).all(1); k = g[tuple(i[w].T)]
            if not (k == 5).any() or (k[:int(np.argmax(k == 5))] > 0).any(): continue                 # (not through glass, or a wall first)
            seen += 1; q = q[w][int(np.argmax(k == 5)):]; k = k[int(np.argmax(k == 5)):]; hits = {d['id'] for d in mine if ((q >= d['b'][::2]) & (q < d['b'][1::2])).all(1).any()} | ({'our own hull'} if ((k > 0) & (k < 5)).any() else set())
            for h in hits: what[h] = what.get(h, 0) + 1
    print(f'  the pilot sees out along {seen} lines;', {h: f'{100 * n / seen:.1f}%' for h, n in what.items()} or 'nothing of ours in the way')
    print('turret, clear by the game\'s centre line -> with its whole spread off the ship and 1 m off other guns; then the same near level')
    for r in arcs.study(ship, solid):
        n = arcs.name(r['d'])
        if 'V' not in r: print(f"  {n:24} within its reach: {r['hits'] or 'no gun'}; other fittings: {r['touch'] or 'none'}"); continue
        print(f'  {n:24} %4.0f%% -> %4.0f%%   level %4.0f%% -> %4.0f%%' % arcs.sums(r))


if __name__ == '__main__': main()
