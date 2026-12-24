"""Where the signs and the floor lines go otherwise than the drawings' own scripts have them, once the agreed rooms are in: wayfinding.txt, put into the drawn ship before either is painted.

Cells are the ship file's (x starboard, y up, z to the stern); a side is the way whoever reads the sign looks from: +x, -x, +z or -z of its wall.

  nosign "Main hold" -2 2 1               the drawing's sign of that name on that wall block goes (y is its deck's floor); its side too, where the block has two
  sign "Main hold" 1 3 1 -z storage       a sign: the block its leftmost symbol is on, the side, the symbols from left to right
  nosigns                                 none of the drawing's own door signs and deck marks is painted
  plate "Medbay" -15 8 -4 -z medical       a door's sign: a small plate of its own, 0.4 m, hung before that wall block on that side (with --lined; painted on the block without it)
  board C -4 5 -8 +z "< hangar workshop" "lift command >"      direction sign C: its top left block, the side, its rows from the top; an arrow (< > or ^ for straight on)
                                          stands on the side it points to
  noboard G                               that direction sign goes
  noline 2 "cabin 4"                      the drawing's floor line of that name goes (deck, name)
  line 2 teal "cabin 4" 8 -9 8 -6 23 -6   that line runs along these corners (x z, from its start to its door), whether the drawing has one of that name or not

A line that names no sign, wall or line the drawings have stops the export.
"""
import os, shlex

FILE = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'wayfinding.txt')
SIDE = {'+x': (1, 0), '-x': (-1, 0), '+z': (0, -1), '-z': (0, 1)}                                # the ship's z runs astern, the drawing's to the bow
ARROW = {'<': ('arrow', 2), '>': ('arrow', 0), '^': ('arrow', 3)}                                  # the set's arrow points right; quarter turns clockwise


def read(path=FILE):
    for n, line in enumerate(open(path, encoding='utf-8'), 1) if os.path.exists(path) else ():
        t = shlex.split(line, comments=True)
        if t: yield f'{path}:{n}: {line.strip()}', t


def apply(m, K, path=FILE):
    """The file into the drawings' own lists (signs.py's tiles and shows, lines.py's R). K: the drawing's z of the ship's 0."""
    S, LN = m.sig, m.LN; deck = {y: k for k, y in S.fy.items()}; S.plates = []
    for where, t in read(path):
        try:
            if t[0] == 'nosign':
                c = (int(t[2]), K - int(t[4])); old = [q for q in S.tiles if q['of'] == t[1] and tuple(q['c']) == c and S.fy[q['deck']] == int(t[3]) and (len(t) < 6 or tuple(q['n']) == SIDE[t[5]])]
                if len(old) != 1: raise ValueError(f'{len(old)} such signs')
                S.tiles[:] = [q for q in S.tiles if not any(q is o for o in old)]
            elif t[0] == 'sign':
                y = int(t[3]); k = deck[max(v for v in deck if v <= y)]
                S.tiles.append(dict(deck=k, c=(int(t[2]), K - int(t[4])), n=SIDE[t[5]], sym=t[6:], over=False, num=0, of=t[1], row=y - S.fy[k]))
            elif t[0] == 'nosigns': S.tiles.clear()
            elif t[0] == 'plate':
                if len(t) != 7: raise ValueError('one symbol a plate')
                S.plates.append(dict(of=t[1], c=(int(t[2]), int(t[3]), K - int(t[4])), n=SIDE[t[5]], sym=t[6], where=where))
            elif t[0] == 'noboard': S.shows.remove(next(q for q in S.shows if q['key'] == t[1]))
            elif t[0] == 'board':
                w = next(q for q in S.shows if q['key'] == t[1]); y, n = int(t[3]), SIDE[t[5]]; k = deck[max(v for v in deck if v <= y)]; x, z = int(t[2]), K - int(t[4])
                w.update(deck=k, c=(x, z), n=n, cells=[((x - n[1] * i, y - g, z + n[0] * i), ARROW.get(q, (q, 0))) for g, row in enumerate(t[6:]) for i, q in enumerate(row.split()) if q != '.'])
            elif t[0] in ('line', 'noline'):
                k, name = int(t[1]), t[2] if t[0] == 'noline' else t[3]; at = next((i for i, q in enumerate(LN.R) if q[0] == k and q[2] == name), None)
                if t[0] == 'noline': del LN.R[at]; continue
                v = [int(q) for q in t[4:]]; path_ = [(x, K - z) for x, z in zip(v[::2], v[1::2])]; new = (k, getattr(LN, t[2].upper()), name, path_)
                if at is None: LN.R.append(new)
                else: LN.R[at] = new
                LN.ENDS.add((k, path_[-1]))
            else: raise ValueError('no such line')
        except (ValueError, IndexError, KeyError, StopIteration, TypeError, AttributeError) as e: raise SystemExit(f'{where}: {e!r}')
