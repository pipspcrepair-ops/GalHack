// Grows a "mutable" special (ant hills, microlabs, camps, mines) from its pieces, following the rules in the
// game's source: place the root, then work through the phases, filling open joins with pieces that fit. As in the
// game, a later piece may build over an earlier one whose terrain is among its "locations" (farms reserve plots
// that way). Covers both games: Bright Nights adds optional and reject joins, scaled counts and level limits.
// There is no world around the special, so empty ground is not checked.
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

/** How many times a rule may be used: a number, a uniform range, or a Poisson, chance or binomial draw. */
function draw(max, rng, scale = 1) {
  if (typeof max === 'number') return max * scale;
  if (Array.isArray(max)) return max[0] * scale + Math.floor(rng() * ((max[1] - max[0]) * scale + 1));
  let n = 0;
  if (max.chance !== undefined) {
    n = max.chance * scale >= rng() ? 1 : 0;
  } else if (max.poisson !== undefined) {
    // In steps, as exp(-mean) loses all precision for a large mean.
    for (let mean = max.poisson * scale; mean > 0; mean -= 30) {
      const limit = Math.exp(-Math.min(mean, 30));
      for (let product = rng(); product > limit; product *= rng()) n++;
    }
  } else if (max.binomial) {
    const [trials, p] = max.binomial;
    for (let i = 0; i < trials; i++) if (rng() < p) n++;
  }
  const [low, high] = max.bounds ?? [-1, -1];
  if (low >= 0) n = Math.max(n, low);
  if (high >= 0) n = Math.min(n, high);
  return n;
}

/** A rule's "z": may it fill a spot on level z, when the place so far runs from low to high? */
function levelAllows(wanted, z, low, high) {
  if (wanted === undefined) return true;
  if (typeof wanted === 'number') return z === wanted;
  if (Array.isArray(wanted)) return z >= wanted[0] && z <= wanted[1];
  if (wanted === 'top') return z >= high;
  if (wanted === 'bottom') return z <= low;
  return z === high + wanted.top || z === low + wanted.bottom;
}

/**
 * `origin` is where the root goes; `outside` lists tiles already taken by the place this one is nested in.
 * Returns only the tiles this special adds.
 */
export function grow(game, special, seed = 1, { origin = [0, 0, 0], outside = [] } = {}) {
  const rng = makeRng(seed ^ 0x5eed);
  const pick = (list) => list[Math.floor(rng() * list.length)];
  const joins = special.joins.map((j) => (typeof j === 'string' ? { id: j } : j));
  const priority = new Map(joins.map((j, i) => [j.id, i]));
  const opposite = (id) => joins[priority.get(id)]?.opposite ?? id;

  const into = (id) => joins[priority.get(id)]?.into_locations ?? special.locations ?? [];

  // A piece's joins, as { dir: { id, type, alternatives } }.
  const pieces = new Map(Object.entries(special.overmaps).map(([name, def]) => {
    const sides = {};
    for (const dir of Object.keys(STEP)) {
      const j = def[dir];
      if (j === undefined) continue;
      sides[dir] = typeof j === 'string'
        ? { id: j, type: 'mandatory', alternatives: [] }
        : { id: j.id, type: j.type ?? 'mandatory', alternatives: j.alternatives ?? [] };
    }
    return [name, { overmap: def.overmap, sides, locations: def.locations ?? special.locations ?? [] }];
  }));

  const placed = new Map(); // "x,y,z" -> { pos, overmap, sides }
  // "x,y,z" of an empty tile -> the joins pointing at it that ask to be filled (mandatory and optional).
  const open = new Map();
  const setAside = new Set(); // spots no rule of this phase fits; nothing may be built there for now
  const matches = (a, b) => [a.id, ...a.alternatives].some((id) => opposite(id) === b.id);

  /**
   * Can this side meet whatever is on the other side of it? Only a mandatory join insists on a match, and a
   * reject join refuses one with anything but a mandatory join.
   */
  const meets = (mine, theirs) => {
    const insists = mine?.type === 'mandatory' || theirs?.type === 'mandatory';
    if (!mine || !theirs || !(matches(mine, theirs) || matches(theirs, mine))) return !insists;
    return theirs.type === 'mandatory' || (theirs.type !== 'reject' && mine.type !== 'reject');
  };

  /** May a join on this side stay against a neighbour that has none facing back? */
  const against = (mine, other) => !!mine && !other.sides[BACK[mine.dir]] && game.amongst(other.type, into(mine.id));

  /**
   * Would these parts, moved by `shift`, fit? Returns the number of mandatory joins they satisfy, or -1.
   * `required` is a join the rule must connect through.
   */
  const fit = (layout, shift, required) => {
    const moved = key(shift);
    for (const part of layout.parts) {
      if (Math.abs(part.pos[2] + shift[2]) > 10) return -1;
      const under = placed.get(part.key + moved);
      if (under && !game.amongst(under.type, part.locations)) return -1;
      if (setAside.has(part.key + moved)) return -1;
    }
    if (required) {
      let joined = false;
      for (const part of layout.parts) {
        for (const [dir, j] of Object.entries(part.sides)) {
          if (j.id !== required || layout.keys.has(part.key + STEP_KEY[dir])) continue;
          const theirs = placed.get(part.key + moved + STEP_KEY[dir])?.sides[BACK[dir]];
          if (!theirs || !(matches(j, theirs) || matches(theirs, j))) return -1;
          joined = true;
        }
      }
      if (!joined) return -1;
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
        if (!meets(mine, theirs) && !against(mine, other)) return -1;
        if (part.sides[dir] && theirs?.type === 'mandatory') satisfied++;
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
        if (!other) setAside.delete(at); // a new join pointing there may make it fillable
        if ((j.type !== 'mandatory' && j.type !== 'optional') || (other && !against(j, other))) continue;
        // An optional join that something already faces is settled.
        if (other && j.type === 'optional') continue;
        if (!open.has(at)) open.set(at, { target, ids: [], must: [] });
        open.get(at).ids.push(j.id);
        if (j.type === 'mandatory') open.get(at).must.push(j.id);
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
    return { parts, keys: new Set(parts.map((p) => p.key)) };
  };

  const membersOf = (rule) => (rule.chunk
    ? rule.chunk.map((c) => ({ overmap: c.overmap, pos: c.pos ?? [0, 0, 0], rot: Math.max(0, SIDES.indexOf(c.rot ?? 'north')) }))
    : [{ overmap: rule.overmap, pos: [0, 0, 0], rot: 0 }]);

  // The enclosing place's tiles count as ground that is already built on.
  for (const e of outside) {
    const pos = [e.point[0], e.point[1], e.point[2] ?? 0];
    placed.set(key(pos), { pos, sides: {}, type: game.typeOf(e.overmap), outside: true });
  }
  // A nested special is left out when the spot for its root is taken by something it may not build over.
  const rootAt = placed.get(key(origin));
  if (rootAt && !game.amongst(rootAt.type, pieces.get(special.root).locations)) return { entries: [], open: 0, openIds: [] };
  commit(lay(membersOf({ overmap: special.root }), 0), origin);

  // Bright Nights: sizes shared by the rules that name them.
  const scales = Object.fromEntries(Object.entries(special.shared ?? {}).map(([name, d]) => [name, draw(d, rng)]));
  const levels = () => [...placed.values()].filter((p) => !p.outside).map((p) => p.pos[2]);
  let low = Math.min(...levels());
  let high = Math.max(...levels());

  for (const phase of special.phases) {
    const rules = (Array.isArray(phase) ? phase : (phase.rules ?? [])).map((rule) => {
      const members = membersOf(rule);
      const turns = (rule.rotate ?? special.rotate ?? true) ? [0, 1, 2, 3] : [0];
      return {
        turns: turns.map((r) => lay(members, r)),
        left: rule.max === undefined ? Infinity : draw(rule.max, rng, rule.scale ? scales[rule.scale] ?? 1 : 1),
        weight: rule.weight ?? Infinity,
        z: rule.z,
        join: rule.join,
      };
    });
    setAside.clear();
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
      const { target, must } = pick(wanted);
      const around = Object.keys(STEP).map((dir) => [dir, placed.get(key(add(target, STEP[dir])))]).filter(([, p]) => p);

      const choices = [];
      for (const rule of rules) {
        if (rule.left <= 0 || !levelAllows(rule.z, target[2], low, high)) continue;
        let found = [];
        let most = must.length ? 1 : 0;
        for (const layout of rule.turns) {
          for (const anchor of layout.parts) {
            // Cheap test first: the part landing on the target must meet its neighbours.
            const under = placed.get(key(target));
            if (under && !game.amongst(under.type, anchor.locations)) continue;
            if (!around.every(([dir, p]) => {
              const mine = anchor.sides[dir] ?? under?.sides[dir];
              return layout.keys.has(anchor.key + STEP_KEY[dir]) || meets(mine, p.sides[BACK[dir]]) || against(mine, p);
            })) continue;
            const shift = [0, 1, 2].map((i) => target[i] - anchor.pos[i]);
            const satisfied = fit(layout, shift, rule.join);
            if (satisfied < most) continue;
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
      // A rule with neither "max" nor "weight" outweighs all that have one.
      const unlimited = choices.filter((c) => c.weight === Infinity);
      let roll = rng() * choices.reduce((n, c) => n + c.weight, 0);
      const chosen = unlimited.length ? pick(unlimited) : choices.find((c) => (roll -= c.weight) < 0) ?? choices.at(-1);
      const { layout, shift } = pick(chosen.found);
      commit(layout, shift);
      for (const part of layout.parts) {
        low = Math.min(low, part.pos[2] + shift[2]);
        high = Math.max(high, part.pos[2] + shift[2]);
      }
      chosen.rule.left--;
    }
  }

  const entries = [...placed.values()].filter((p) => !p.outside).map((p) => ({
    point: p.pos,
    overmap: p.overmap,
    // The joins actually used, for mapgen that puts walls where nothing was joined.
    joins: Object.fromEntries(Object.entries(p.sides)
      .filter(([dir]) => placed.has(key(add(p.pos, STEP[dir]))))
      .map(([dir, j]) => [dir, j.id])),
  }));
  const left = [...open.values()].flatMap((j) => j.must);
  return { entries, open: left.length, openIds: [...new Set(left)] };
}
