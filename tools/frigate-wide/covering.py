"""The covering of the whole ship (T7.39): which sheets each room's walls, ceiling and floor wear, and where their joints lie. covering.txt says it; cells are the ship file's.

  room "Medbay" wall=s@-18,8,-3 over=s@-18,-3 floor=c@-17,-4     smooth walls (h: heavy), a level joint at y 8 and every 3 m from it; an upright one at x -18 and at z -3, and every 2 m for heavy
                                         overhead and underfoot: a sheet 2 m in x by 4 m in z (c: 4 by 2), a joint at that x and that z. A word left out: that side stays bare
  at "Open bay" -14..-11 2..11 -8 wall=h@-13,3,1                 the same for these blocks of that room alone
  crawlway "A armoury, forward" wall=h@0,3,0 over=s@21,-31 floor=s@21,-31      a crawlway, the same words: its walls up to the ceiling, past the runs over the lane; floor: its upper lane's

What is covered: each side of a whole plated block with open air before it, looked for from the rooms outward: past what stands or hangs there, up to a slope, a window or a door, whose own reveals
are the first of the two rooms' in the file; the doorway of a room with no covering stays bare with it. The posts, beams, slopes and halves a room sees wear the same sheets (export.py, shaped). Bare: glass, pipes, trusses, round shapes, a foot's slope, and a crawlway's lower floor, whose plates are smooth themselves (the game's own rule: Lining.cs, TakesLining).
"""
import os, shlex
from collections import deque

FILE = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'covering.txt')
WAYS = {'+x': (1, 0, 0), '-x': (-1, 0, 0), '+y': (0, 1, 0), '-y': (0, -1, 0), '+z': (0, 0, 1), '-z': (0, 0, -1)}


def span(s): a, _, b = s.partition('..'); return range(int(a), int(b or a) + 1)


class Sheets:
    """One word of a line: a kind and where its joints lie."""

    def __init__(self, word, wall):
        kind, _, at = word.partition('@'); v = [int(q) for q in at.split(',')]
        if kind not in (('s', 'h') if wall else ('s', 'c')) or len(v) != (3 if wall else 2): raise ValueError(word)
        self.kind, self.at = kind, v

    def code(self, face):
        """As the blueprint writes it (Lining.cs, SheetOf): the joints' places counted from the ship's own grid."""
        k = self.kind
        if face[1] != 'y': return f'{face}:{k}{0 if k == "s" else self.at[2 if face[1] == "x" else 0] % 2}{self.at[1] % 3}'
        a, b = self.at if k == 's' else self.at[::-1]; return f'{face}:{k}{a % 2}{-b % 4}'


class Cover:
    def __init__(self, path=FILE):
        self.rooms, self.at, self.lanes = {}, [], {}
        for n, line in enumerate(open(path, encoding='utf-8'), 1):
            t = shlex.split(line, comments=True)
            if not t: continue
            try:
                words = {k: Sheets(v, k == 'wall') for k, v in (q.split('=', 1) for q in t if '=' in q)}
                if set(words) - {'wall', 'over', 'floor'}: raise ValueError('a word this file does not take')
                if t[0] == 'room' and t[1] not in self.rooms: self.rooms[t[1]] = words
                elif t[0] == 'crawlway' and t[1] not in self.lanes: self.lanes[t[1]] = words
                elif t[0] == 'at': self.at.append((t[1], {(x, y, z) for x in span(t[2]) for y in span(t[3]) for z in span(t[4])}, words))
                else: raise ValueError('no such line')
            except (ValueError, IndexError) as e: raise SystemExit(f'{path}:{n}: {line.strip()}: {e}')

    def of(self, room, c, face):
        """The covering's word on that side of a block, or none."""
        k = 'floor' if face == '+y' else 'over' if face == '-y' else 'wall'; w = (self.rooms[room] if room in self.rooms else self.lanes[room]).get(k)
        for r, cells, words in self.at:
            if r == room and c in cells and k in words: w = words[k]
        return w and w.code(face)


def reach(boxes, stops, ends, open_, panes=frozenset(), far=3):
    """Each open cell's room: from every room's own box outward, a step at a time, the first room in the list first. A door's cells, a window's (one sees the sides of its opening through the pane), and a slope's or a half block's, are
    reached and not gone through (`ends`); the cells of `stops` are not reached. No room goes further than `far` metres past its box: one that would is open to somewhere it shouldn't be, and is said."""
    own = {}; q = deque(); room = {n: [f(c[i] for c in cells) + d for i in range(3) for f, d in ((min, -far), (max, far))] for n, cells in boxes.items()}; leaks = {}
    for n, cells in boxes.items():
        for c in cells:
            if open_(c) and c not in stops and c not in own: own[c] = n; q.append(c)
    while q:
        c = q.popleft()
        if c in ends and c not in panes: continue
        for w in WAYS.values():
            e = (c[0] + w[0], c[1] + w[1], c[2] + w[2])
            if e in own or e in stops or not open_(e) or c in panes and e not in panes: continue
            b = room[own[c]]
            if all(b[2 * i] <= e[i] <= b[2 * i + 1] for i in range(3)): own[e] = own[c]; q.append(e)
            else: leaks.setdefault(own[c], e)
    order = list(boxes); left = {c for c in own if c in panes}                  # a window is one room's from end to end, the first in the list of those it looks into
    while left:
        run = [left.pop()]
        for c in run:
            for w in WAYS.values():
                e = (c[0] + w[0], c[1] + w[1], c[2] + w[2])
                if e in left: left.remove(e); run.append(e)
        n = min((own[c] for c in run), key=order.index)
        for c in run: own[c] = n
    return own, leaks
