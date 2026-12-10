// Grows a "mutable" special (ant hills, microlabs, camps) from its pieces, following the rules in the game's
// doc/JSON/OVERMAP.md: place the root, then work through the phases, filling open joins with pieces that fit.
// As in the game, a later piece may build over an earlier one whose terrain is among its "locations" (farms
// reserve plots that way). There is no world around the special, so empty ground is not checked.
import { makeRng } from './mapgen.mjs';
import { rotateOter } from './data.mjs';

const SIDES = ['north', 'east', 'south', 'west'];
const STEP = {
  north: [0, -1, 0], east: [1, 0, 0], south: [0, 1, 0], west: [-1, 0, 0], above: [0, 0, 1], below: [0, 0, -1],
};
const BACK = { north: 'south', south: 'north', east: 'west', west: 'east', above: 'below', below: 'above' };
const MAX_TILES = 4000; // a stop for a special that would grow for ever

const turn = (dir, r) => (SIDES.includes(dir) ? SIDES[(SIDES.indexOf(dir) + r) % 4] : dir);
// Unique while |y| < 1000 and |z| < 16, and key(a + b) is key(a) + key(b).
const key = (p) => p[0] * 65536 + p[1] * 32 + p[2];
const add = (p, d) => [p[0] + d[0], p[1] + d[1], p[2] + d[2]];
const DIRECTIONS = Object.keys(STEP);
const STEP_KEY = Object.fromEntries(DIRECTIONS.map((d) => [d, key(STEP[d])]));

/** How many times a rule may be used: a number, a uniform range, or a Poisson or binomial draw. */
function draw(max, rng) {
  if (typeof max === 'number') return max;
  if (Array.isArray(max)) return max[0] + Math.floor(rng() * (max[1] - max[0] + 1));
  let n = 0;
  if (max.poisson !== undefined) {
    const limit = Math.exp(-max.poisson);
    for (let product = rng(); product > limit; product *= rng()) n++;
  } else if (max.binomial) {
    const [trials, p] = max.binomial;
    for (let i = 0; i < trials; i++) if (rng() < p) n++;
  }
  const [low, high] = max.bounds ?? [-1, -1];
  if (low >= 0) n = Math.max(n, low);
  if (high >= 0) n = Math.min(n, high);
  return n;
}

export function grow(game, special, seed = 1) {
  const rng = makeRng(seed ^ 0x5eed);
  const pick = (list) => list[Math.floor(rng() * list.length)];
  const joins = special.joins.map((j) => (typeof j === 'string' ? { id: j } : j));
  const priority = new Map(joins.map((j, i) => [j.id, i]));
  const opposite = (id) => joins[priority.get(id)]?.opposite ?? id;

  const into = (id) => joins[priority.get(id)]?.into_locations ?? special.locations ?? [];

  // A piece's joins, as { dir: { id, mandatory, alternatives } }.
  const pieces = new Map(Object.entries(special.overmaps).map(([name, def]) => {
    const sides = {};
    for (const dir of Object.keys(STEP)) {
      const j = def[dir];
      if (j === undefined) continue;
      sides[dir] = typeof j === 'string'
        ? { id: j, mandatory: true, alternatives: [] }
        : { id: j.id, mandatory: j.type !== 'available', alternatives: j.alternatives ?? [] };
    }
    return [name, { overmap: def.overmap, sides, locations: def.locations ?? special.locations ?? [] }];
  }));

  const placed = new Map(); // "x,y,z" -> { pos, overmap, sides }
  const open = new Map(); // "x,y,z" of an empty tile -> the mandatory joins pointing at it
  const matches = (a, b) => [a.id, ...a.alternatives].some((id) => opposite(id) === b.id);

  /** Can this side meet whatever is on the other side of it? Two optional joins need not match. */
  const meets = (mine, theirs) => !(mine?.mandatory || theirs?.mandatory)
    || !!(mine && theirs && (matches(mine, theirs) || matches(theirs, mine)));

  /** May a join on this side stay against a neighbour that has none facing back? */
  const against = (mine, other) => !!mine && !other.sides[BACK[mine.dir]] && game.amongst(other.type, into(mine.id));

  /** Would these parts, moved by `shift`, fit? Returns the number of open joins they satisfy, or 0. */
  const fit = (layout, shift) => {
    const moved = key(shift);
    for (const part of layout.parts) {
      if (Math.abs(part.pos[2] + shift[2]) > 10) return 0;
      const under = placed.get(part.key + moved);
      if (under && !game.amongst(under.type, part.locations)) return 0;
    }
    let satisfied = 0;
    for (const part of layout.parts) {
      const under = placed.get(part.key + moved);
      for (const dir of DIRECTIONS) {
        const at = part.key + moved + STEP_KEY[dir];
        const other = placed.get(at);
        if (!other || layout.keys.has(at - moved)) continue;
        const mine = part.sides[dir] ?? under?.sides[dir];
        const theirs = other.sides[BACK[dir]];
        if (!meets(mine, theirs) && !against(mine, other)) return 0;
        if (part.sides[dir] && theirs?.mandatory) satisfied++;
      }
    }
    return satisfied;
  };

  const commit = (layout, shift) => {
    const parts = layout.parts.map((p) => ({ ...p, pos: add(p.pos, shift) }));
    for (const p of parts) {
      const at = key(p.pos);
      placed.set(at, { ...p, sides: { ...placed.get(at)?.sides, ...p.sides } });
      open.delete(at);
    }
    for (const p of parts) {
      for (const [dir, j] of Object.entries(p.sides)) {
        const target = add(p.pos, STEP[dir]);
        const at = key(target);
        const other = placed.get(at);
        if (!j.mandatory || (other && !against(j, other))) continue;
        if (!open.has(at)) open.set(at, { target, ids: [] });
        open.get(at).ids.push(j.id);
      }
    }
  };

  /** A rule's parts turned r quarter turns, positions still relative to the rule. */
  const lay = (members, r) => {
    const parts = members.map((m) => {
      let [x, y, z] = m.pos;
      for (let i = 0; i < r; i++) [x, y] = [-y, x];
      const piece = pieces.get(m.overmap);
      const spin = (r + m.rot) % 4;
      const sides = Object.fromEntries(Object.entries(piece.sides).map(([d, j]) => [turn(d, spin), { ...j, dir: turn(d, spin) }]));
      return {
        pos: [x, y, z], key: key([x, y, z]), overmap: rotateOter(game, piece.overmap, spin), sides,
        type: game.typeOf(piece.overmap), locations: piece.locations,
      };
    });
    // The parts that can be the one filling an open join: those with a join at all.
    const anchors = parts.filter((p) => Object.keys(p.sides).length);
    return { parts, anchors, keys: new Set(parts.map((p) => p.key)) };
  };

  const membersOf = (rule) => (rule.chunk
    ? rule.chunk.map((c) => ({ overmap: c.overmap, pos: c.pos ?? [0, 0, 0], rot: Math.max(0, SIDES.indexOf(c.rot ?? 'north')) }))
    : [{ overmap: rule.overmap, pos: [0, 0, 0], rot: 0 }]);

  commit(lay(membersOf({ overmap: special.root }), 0), [0, 0, 0]);

  for (const phase of special.phases) {
    const rules = (Array.isArray(phase) ? phase : (phase.rules ?? [])).map((rule) => {
      const members = membersOf(rule);
      return {
        turns: [0, 1, 2, 3].map((r) => lay(members, r)),
        left: rule.max === undefined ? Infinity : draw(rule.max, rng),
        weight: rule.weight ?? Infinity,
      };
    });
    const setAside = new Set();
    while (placed.size < MAX_TILES) {
      let best = Infinity;
      let wanted = [];
      for (const [at, j] of open) {
        if (setAside.has(at)) continue;
        const rank = Math.min(...j.ids.map((id) => priority.get(id) ?? 999));
        if (rank < best) [best, wanted] = [rank, []];
        if (rank === best) wanted.push(j);
      }
      if (!wanted.length) break;
      const { target } = pick(wanted);
      const around = Object.keys(STEP).map((dir) => [dir, placed.get(key(add(target, STEP[dir])))]).filter(([, p]) => p);

      const choices = [];
      for (const rule of rules) {
        if (rule.left <= 0) continue;
        let found = [];
        let most = 1;
        for (const layout of rule.turns) {
          for (const anchor of layout.anchors) {
            // Cheap test first: the part landing on the target must meet its neighbours.
            const under = placed.get(key(target));
            if (under && !game.amongst(under.type, anchor.locations)) continue;
            if (!around.every(([dir, p]) => {
              const mine = anchor.sides[dir] ?? under?.sides[dir];
              return layout.keys.has(anchor.key + STEP_KEY[dir]) || meets(mine, p.sides[BACK[dir]]) || against(mine, p);
            })) continue;
            const shift = [0, 1, 2].map((i) => target[i] - anchor.pos[i]);
            const satisfied = fit(layout, shift);
            if (!satisfied || satisfied < most) continue;
            if (satisfied > most) found = [];
            most = satisfied;
            found.push({ layout, shift });
          }
        }
        if (found.length) choices.push({ rule, found, weight: Math.min(rule.left, rule.weight) });
      }
      if (!choices.length) {
        setAside.add(key(target));
        continue;
      }
      let roll = rng() * choices.reduce((n, c) => n + c.weight, 0);
      const chosen = choices.find((c) => (roll -= c.weight) < 0) ?? choices.at(-1);
      const { layout, shift } = pick(chosen.found);
      commit(layout, shift);
      chosen.rule.left--;
    }
  }

  const entries = [...placed.values()].map((p) => ({
    point: p.pos,
    overmap: p.overmap,
    // The joins actually used, for mapgen that puts walls where nothing was joined.
    joins: Object.fromEntries(Object.entries(p.sides)
      .filter(([dir]) => placed.has(key(add(p.pos, STEP[dir]))))
      .map(([dir, j]) => [dir, j.id])),
  }));
  const left = [...open.values()].flatMap((j) => j.ids);
  return { entries, open: left.length, openIds: [...new Set(left)] };
}
