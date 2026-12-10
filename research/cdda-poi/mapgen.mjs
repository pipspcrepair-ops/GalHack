// Runs a place's JSON mapgen into a grid of tiles per level, the way the game would for one roll of the dice.
// Not the game's own code: builtin (C++) generators, vehicles' shapes and post-process damage are not run.
import { OMT } from './data.mjs';
import { grow } from './mutable.mjs';
import { placeVehicle } from './vehicles.mjs';

const SPECIAL_KINDS = [
  'items', 'item', 'monster', 'monsters', 'vehicles', 'toilets', 'vendingmachines', 'gaspumps',
  'computers', 'signs', 'traps', 'liquids', 'sealed_item', 'nested', 'npcs', 'fields', 'rubble', 'graffiti', 'remove_all',
  'graffiti', 'corpses',
];

export function makeRng(seed) {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

const segmenter = new Intl.Segmenter();
const graphemes = (s) => [...segmenter.segment(s)].map((g) => g.segment);

function weighted(rng, entries) {
  const total = entries.reduce((n, e) => n + e[1], 0);
  if (total <= 0) return entries[0]?.[0];
  let r = rng() * total;
  for (const [v, w] of entries) {
    r -= w;
    if (r < 0) return v;
  }
  return entries.at(-1)[0];
}

const asPair = (e) => (Array.isArray(e) && typeof e[1] === 'number' ? e : [e, 1]);

/** A "mapgen value": id, weighted list, distribution, parameter or switch. */
function value(v, ctx) {
  if (v === undefined || v === null || typeof v === 'string') return v ?? undefined;
  if (Array.isArray(v)) return value(weighted(ctx.rng, v.map(asPair)), ctx);
  if (v.distribution) return value(weighted(ctx.rng, v.distribution.map(asPair)), ctx);
  if (v.switch) {
    const key = value(v.switch, ctx);
    return value(v.cases?.[key] ?? v.fallback, ctx);
  }
  if (v.param) return param(v.param, ctx) ?? value(v.fallback, ctx);
  // Bright Nights: a terrain or furniture with a colour palette, which a plan has no use for.
  if (v.ter ?? v.furn) return value(v.ter ?? v.furn, ctx);
  return undefined;
}

function param(name, ctx) {
  const def = ctx.defs.get(name);
  if (!def) return undefined;
  const cache = def.scope === 'omt' ? ctx.omt : def.scope === 'nest' ? ctx.nest : ctx.special;
  if (!cache.has(name)) cache.set(name, value(def.default, ctx));
  return cache.get(name);
}

/** Symbol meanings of a mapgen object: its palettes in order, then its own entries on top. */
function symbols(object, ctx) {
  const out = { terrain: new Map(), furniture: new Map(), extra: new Map() };
  const addExtra = (sym, kind, data) => {
    const list = out.extra.get(sym) ?? out.extra.set(sym, []).get(sym);
    for (const d of Array.isArray(data) ? data : [data]) list.push({ kind, data: d });
  };
  const addFrom = (src) => {
    for (const [sym, v] of Object.entries(src.terrain ?? {})) out.terrain.set(sym, v);
    for (const [sym, v] of Object.entries(src.furniture ?? {})) out.furniture.set(sym, v);
    for (const kind of SPECIAL_KINDS) {
      for (const [sym, v] of Object.entries(src[kind] ?? {})) addExtra(sym, kind, v);
    }
    for (const [sym, m] of Object.entries(src.mapping ?? {})) {
      if (m.terrain !== undefined) out.terrain.set(sym, m.terrain);
      if (m.furniture !== undefined) out.furniture.set(sym, m.furniture);
      for (const kind of SPECIAL_KINDS) if (m[kind] !== undefined) addExtra(sym, kind, m[kind]);
    }
  };
  const declare = (src) => {
    for (const [name, def] of Object.entries(src.parameters ?? {})) ctx.defs.set(name, def);
  };
  const include = (ref, depth) => {
    // A palette chosen at random is chosen once for the whole special.
    let id = ref;
    if (typeof ref !== 'string') {
      const key = `palette:${JSON.stringify(ref)}`;
      if (!ctx.special.has(key)) ctx.special.set(key, value(ref, ctx));
      id = ctx.special.get(key);
    }
    const palette = ctx.game.palettes.get(id);
    if (!palette) {
      if (id) ctx.problems.add(`unknown palette ${id}`);
      return;
    }
    declare(palette);
    if (depth < 8) for (const p of palette.palettes ?? []) include(p, depth + 1);
    addFrom(palette);
  };

  declare(object);
  for (const p of object.palettes ?? []) include(p, 0);
  addFrom(object);
  return out;
}

const range = (v, rng) => {
  if (!Array.isArray(v)) return v ?? 0;
  const [a, b = a] = v;
  return a + Math.floor(rng() * (b - a + 1));
};
const lowest = (v) => (Array.isArray(v) ? v[0] : (v ?? 0));

/** A short id for whatever a spawn entry names (a group, an item, a monster, a vehicle). */
function spawnName(data, ctx) {
  for (const key of ['item', 'items', 'group', 'monster', 'vehicle', 'class', 'field', 'trap', 'liquid']) {
    const v = data?.[key];
    if (v === undefined) continue;
    if (typeof v === 'string') return v;
    if (Array.isArray(v) || v.param || v.distribution || v.switch) return value(v, ctx) ?? '?';
    return '(inline group)';
  }
  return typeof data === 'string' ? data : '?';
}

/**
 * Generates one chunk (an overmap tile or a nest) as a list of operations in its own coordinates:
 * { x, y, z, t?, f?, spawn?, veh?, clear? }. blockX/blockY pick this tile out of a multi-tile "rows".
 * Rolls that only add detail (vehicles, traps, writing) use ctx.side, so they do not disturb the layout.
 */
function chunk(object, ctx, { w, h, blockX = 0, blockY = 0, isNest = false, depth = 0 }) {
  const ops = [];
  const { rng } = ctx;
  const ox = blockX * w;
  const oy = blockY * h;
  const inside = (x, y) => x >= 0 && y >= 0 && x < w && y < h;
  const put = (x, y, z, what) => {
    if (inside(x, y)) ops.push({ x, y, z, ...what });
  };
  const flags = new Set(object.flags ?? []);
  const erase = flags.has('ERASE_ALL_BEFORE_PLACING_TERRAIN') || flags.has('ERASE_FURNITURE_BEFORE_PLACING_TERRAIN');
  const syms = symbols(object, ctx);
  const ter = (v) => {
    const id = value(v, ctx);
    return id && id !== 't_null' ? id : undefined;
  };
  const furn = (v) => {
    const id = value(v, ctx);
    return id && id !== 'f_null' ? id : undefined;
  };

  const predecessor = object.predecessor_mapgen ?? object.fallback_predecessor_mapgen;
  if (!isNest) {
    if (predecessor && depth < 4) {
      const list = ctx.game.omMapgen.get(predecessor);
      if (list) {
        const e = weighted(rng, list.map((v) => [v, v.weight]));
        ops.push(...chunk(e.object, childCtx(ctx), { w, h, blockX: e.bx, blockY: e.by, depth: depth + 1 }));
      } else {
        for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) put(x, y, 0, { t: 't_region_groundcover' });
      }
    } else {
      // One fill per tile when it is a parameter, one per square when it is a plain distribution.
      const fill = object.fill_ter ?? 't_region_groundcover';
      for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) put(x, y, 0, { t: ter(fill) });
    }
  }

  /** Will a vehicle spawn here this roll, and which way does it face? */
  const vehicle = (data, group, x, y, z) => {
    const chance = data?.chance === undefined ? ctx.game.vehicleChance : range(data.chance, ctx.side);
    if (ctx.side() * 100 >= chance) return;
    const turns = [].concat(data?.rotation ?? 0);
    put(x, y, z, { veh: { group, angle: turns[Math.floor(ctx.side() * turns.length)] } });
  };
  const graffiti = (data, x, y, z) => put(x, y, z, { spawn: { kind: 'graffiti', id: data?.text ?? data?.snippet ?? 'writing' } });

  const placeSpecial = (kind, data, x, y, z) => {
    const spawn = (what, extra = {}) => {
      const id = spawnName(data, ctx);
      put(x, y, z, { spawn: { kind: what, id, chance: data?.chance, ...extra } });
      return id;
    };
    switch (kind) {
      case 'nested': ops.push(...nest(data, x, y, z, ctx, depth)); break;
      case 'items': spawn('items'); break;
      case 'item': spawn('item'); break;
      case 'monster': case 'monsters': spawn('monster'); break;
      case 'corpses': spawn('corpse'); break;
      case 'npcs': spawn('npc'); break;
      case 'vehicles': vehicle(data, spawn('vehicle'), x, y, z); break;
      case 'graffiti': graffiti(data, x, y, z); break;
      case 'fields': spawn('field'); break;
      case 'traps': spawn('trap', { id: typeof data === 'string' ? data : spawnName(data, ctx) }); break;
      case 'liquids': spawn('liquid'); break;
      case 'toilets': put(x, y, z, { fSoft: 'f_toilet' }); break;
      case 'vendingmachines':
        put(x, y, z, { fSoft: data?.reinforced ? 'f_vending_reinforced' : 'f_vending_c' });
        spawn('items', { id: typeof data?.item_group === 'string' ? data.item_group : 'vending' });
        break;
      case 'gaspumps': put(x, y, z, { tSoft: 't_gas_pump' }); break;
      case 'computers': put(x, y, z, { tSoft: 't_console' }); break;
      case 'signs': put(x, y, z, { fSoft: 'f_sign' }); break;
      case 'rubble': put(x, y, z, { fSoft: 'f_rubble' }); break;
      case 'sealed_item': {
        if (data?.furniture) put(x, y, z, { f: furn(data.furniture) });
        spawn('planted', { id: spawnName(data.item ?? data.items, ctx) }); // seeds in the ground, not loot
        break;
      }
    }
  };

  // The drawn map.
  const rows = object.rows ?? [];
  const nestedSquares = [];
  // "remove_all" clears what was there before this chunk draws over it.
  for (let y = 0; y < h; y++) {
    const row = graphemes(rows[oy + y] ?? '');
    for (let x = 0; x < w; x++) {
      if (syms.extra.get(row[ox + x] ?? ' ')?.some((e) => e.kind === 'remove_all')) put(x, y, 0, { clear: true });
    }
  }
  for (let y = 0; y < h; y++) {
    const row = graphemes(rows[oy + y] ?? '');
    for (let x = 0; x < w; x++) {
      const sym = row[ox + x] ?? ' ';
      const t = syms.terrain.has(sym) ? ter(syms.terrain.get(sym)) : undefined;
      const f = syms.furniture.has(sym) ? furn(syms.furniture.get(sym)) : undefined;
      if (t || f) put(x, y, 0, { t, f, erase: erase && !!t });
      for (const e of syms.extra.get(sym) ?? []) {
        if (e.kind === 'nested') nestedSquares.push([e, x, y]);
        else if (e.kind !== 'remove_all') placeSpecial(e.kind, e.data, x, y, 0);
      }
    }
  }

  // Things placed by coordinate. Only those that start in this tile's block of a multi-tile map.
  const placements = (list, fn, dice = rng) => {
    for (const p of list ?? []) {
      const bx = lowest(p.x) - ox;
      const by = lowest(p.y) - oy;
      if (bx < 0 || by < 0 || bx >= w || by >= h) continue;
      const times = p.repeat === undefined ? 1 : range(p.repeat, dice);
      for (let i = 0; i < times; i++) fn(p, range(p.x, dice) - ox, range(p.y, dice) - oy, p.z ?? 0);
    }
  };
  placements(object.place_terrain, (p, x, y, z) => put(x, y, z, { t: ter(p.ter), erase }));
  placements(object.place_furniture, (p, x, y, z) => put(x, y, z, { f: furn(p.furn) }));

  for (const s of object.set ?? []) {
    const shape = s.point ? 'point' : s.line ? 'line' : s.square ? 'square' : null;
    const what = shape && s[shape];
    const key = what === 'terrain' ? 't' : what === 'furniture' ? 'f' : null;
    const mark = { trap: 'trap', radiation: 'radiation', bash: 'damage' }[what];
    const dice = mark ? ctx.side : rng;
    if ((!key && !mark) || lowest(s.x) - ox < 0 || lowest(s.x) - ox >= w || lowest(s.y) - oy < 0 || lowest(s.y) - oy >= h) continue;
    const times = s.repeat === undefined ? 1 : range(s.repeat, dice);
    for (let i = 0; i < times; i++) {
      if (s.chance > 1 && dice() * s.chance >= 1) continue; // "chance" here is one in N
      const id = mark ? (typeof s.id === 'string' ? s.id : what) : value(s.id, ctx);
      const x = range(s.x, dice) - ox;
      const y = range(s.y, dice) - oy;
      const set = (px, py) => put(px, py, s.z ?? 0, mark ? { spawn: { kind: mark, id } } : { [key]: id });
      if (shape === 'point') set(x, y);
      else {
        const x2 = range(s.x2, dice) - ox;
        const y2 = range(s.y2, dice) - oy;
        if (shape === 'square') {
          for (let py = Math.min(y, y2); py <= Math.max(y, y2); py++) for (let px = Math.min(x, x2); px <= Math.max(x, x2); px++) set(px, py);
        } else {
          const n = Math.max(Math.abs(x2 - x), Math.abs(y2 - y));
          for (let k = 0; k <= n; k++) set(Math.round(x + ((x2 - x) * k) / (n || 1)), Math.round(y + ((y2 - y) * k) / (n || 1)));
        }
      }
    }
  }

  const spawnList = (list, kind) => placements(list, (p, x, y, z) => put(x, y, z, { spawn: { kind, id: spawnName(p, ctx), chance: p.chance } }));
  spawnList(object.place_items, 'items');
  spawnList(object.place_loot, 'items');
  spawnList(object.place_item, 'item');
  spawnList(object.add, 'item');
  spawnList(object.place_monster, 'monster');
  spawnList(object.place_monsters, 'monster');
  placements(object.place_vehicles, (p, x, y, z) => {
    const id = spawnName(p, ctx);
    put(x, y, z, { spawn: { kind: 'vehicle', id, chance: p.chance } });
    vehicle(p, id, x, y, z);
  });
  spawnList(object.place_npcs, 'npc');
  spawnList(object.place_fields, 'field');
  spawnList(object.place_traps, 'trap');
  spawnList(object.place_liquids, 'liquid');
  spawnList(object.place_corpses, 'corpse');
  placements(object.place_toilets, (p, x, y, z) => placeSpecial('toilets', p, x, y, z));
  placements(object.place_vendingmachines, (p, x, y, z) => placeSpecial('vendingmachines', p, x, y, z));
  placements(object.place_computers, (p, x, y, z) => placeSpecial('computers', p, x, y, z));
  placements(object.place_signs, (p, x, y, z) => placeSpecial('signs', p, x, y, z));
  placements(object.place_rubble, (p, x, y, z) => placeSpecial('rubble', p, x, y, z));
  placements(object.place_gaspumps, (p, x, y, z) => placeSpecial('gaspumps', p, x, y, z), ctx.side);
  placements(object.place_graffiti, (p, x, y, z) => graffiti(p, x, y, z), ctx.side);

  // Nests last, so they land on the finished walls and floor.
  for (const [e, x, y] of nestedSquares) ops.push(...nest(e.data, x, y, 0, ctx, depth));
  placements(object.place_nested, (p, x, y, z) => ops.push(...nest(p, x, y, z, ctx, depth)));

  return ops;
}

const childCtx = (ctx) => ({ ...ctx, defs: new Map(ctx.defs), nest: new Map() });

/** A nested chunk at (x, y, z), chosen from "chunks" (or "else_chunks" when the condition fails). */
function nest(spec, x, y, z, ctx, depth) {
  if (depth >= 8) return [];
  const list = ctx.env.matches(spec) ? spec.chunks : spec.else_chunks;
  if (!list?.length) return [];
  const id = value(weighted(ctx.rng, list.map(asPair)), ctx);
  if (!id || id === 'null') return [];
  const variants = ctx.game.nests.get(id);
  if (!variants) {
    ctx.problems.add(`unknown nest ${id}`);
    return [];
  }
  const e = weighted(ctx.rng, variants.map((v) => [v, v.weight]));
  const sub = childCtx(ctx);
  let ops = chunk(e.object, sub, { w: e.w, h: e.h, isNest: true, depth: depth + 1 });
  ops = rotate(ops, range(e.object.rotation, ctx.rng), e.w, e.h);
  ctx.nestsUsed.set(id, (ctx.nestsUsed.get(id) ?? 0) + 1);
  return ops.map((o) => ({ ...o, x: o.x + x, y: o.y + y, z: o.z + z }));
}

/** Quarter turns clockwise within a w by h area. */
function rotate(ops, turns, w, h) {
  const t = ((turns % 4) + 4) % 4;
  if (!t) return ops;
  return ops.map((op) => {
    // A vehicle turns with the map it was placed by.
    const o = op.veh ? { ...op, veh: { ...op.veh, angle: op.veh.angle + 90 * t } } : op;
    const { x, y } = o;
    if (t === 1) return { ...o, x: h - 1 - y, y: x };
    if (t === 2) return { ...o, x: w - 1 - x, y: h - 1 - y };
    return { ...o, x: y, y: w - 1 - x };
  });
}

const OFFSETS = {
  north: [0, -1], east: [1, 0], south: [0, 1], west: [-1, 0],
  north_east: [1, -1], south_east: [1, 1], south_west: [-1, 1], north_west: [-1, -1],
};

/** Answers a place_nested's conditions from the tiles around this one. */
function surroundings(game, tiles, tile, surround) {
  const at = (dir, z) => {
    if (dir === 'above' || dir === 'below') {
      const dz = dir === 'above' ? 1 : -1;
      return tiles.get(`${tile.x},${tile.y},${z + dz}`) ?? (dz > 0 ? 'open_air' : z + dz < 0 ? 'empty_rock' : surround);
    }
    let [dx, dy] = OFFSETS[dir] ?? [0, 0];
    for (let i = 0; i < tile.turns; i++) [dx, dy] = [-dy, dx];
    return tiles.get(`${tile.x + dx},${tile.y + dy},${z}`) ?? surround;
  };
  const nameMatches = (oterId, want) => {
    const text = typeof want === 'string' ? want : want.om_terrain;
    const type = typeof want === 'string' ? 'CONTAINS' : (want.om_terrain_match_type ?? 'CONTAINS');
    if (type === 'EXACT') return oterId === text;
    if (type === 'TYPE') return game.splitRotation(oterId).id === text;
    if (type === 'PREFIX') return oterId.startsWith(text);
    return oterId.includes(text);
  };
  const hasFlag = (oterId, wanted) => {
    const flags = game.oter.get(game.splitRotation(oterId).id)?.flags ?? [];
    return [].concat(wanted).some((f) => flags.includes(f));
  };
  const worldDir = (dir) => {
    const sides = ['north', 'east', 'south', 'west'];
    return sides.includes(dir) ? sides[(sides.indexOf(dir) + tile.turns) % 4] : dir;
  };
  return {
    matches(spec) {
      if (spec.predecessors) return false; // predecessors are not modelled
      for (const [dir, wanted] of Object.entries(spec.joins ?? {})) {
        if (![].concat(wanted).includes(tile.joins?.[worldDir(dir)])) return false;
      }
      const { check_z: checkZ, ...neighbors } = spec.neighbors ?? {};
      if (checkZ && !checkZ.includes(tile.z)) return false;
      for (const [dir, wanted] of Object.entries(neighbors)) {
        if (![].concat(wanted).some((w) => nameMatches(at(dir, tile.z), w))) return false;
      }
      for (const [dir, wanted] of Object.entries(spec.flags ?? {})) {
        if (!hasFlag(at(dir, tile.z), wanted)) return false;
      }
      const any = Object.entries(spec.flags_any ?? {});
      return !any.length || any.some(([dir, wanted]) => hasFlag(at(dir, tile.z), wanted));
    },
  };
}

/**
 * Builds a place from a list of { point: [x, y, z], overmap } entries.
 * Returns { width, height, levels: Map z -> squares[], tiles, problems, nestsUsed }.
 */
export function build(game, entries, { seed = 1, variant, surround = 'field' } = {}) {
  const placed = entries.filter((e) => e.point && e.overmap);
  if (!placed.length) throw new Error('Nothing to build: no overmap tiles.');
  const minX = Math.min(...placed.map((e) => e.point[0]));
  const minY = Math.min(...placed.map((e) => e.point[1]));
  const width = (Math.max(...placed.map((e) => e.point[0])) - minX + 1) * OMT;
  const height = (Math.max(...placed.map((e) => e.point[1])) - minY + 1) * OMT;
  const oterAt = new Map(placed.map((e) => [`${e.point[0]},${e.point[1]},${e.point[2] ?? 0}`, e.overmap]));

  const rng = makeRng(seed);
  const special = new Map();
  const problems = new Set();
  const nestsUsed = new Map();
  const levels = new Map();
  const tiles = [];
  const overlays = [];
  const side = makeRng(seed ^ 0xc0ffee);
  let vehicles = [];

  const level = (z) => {
    if (!levels.has(z)) levels.set(z, new Array(width * height).fill(null));
    return levels.get(z);
  };
  const apply = (op, baseX, baseY, z) => {
    const squares = level(z);
    const i = (baseY + op.y) * width + baseX + op.x;
    const s = (squares[i] ??= { t: undefined, f: undefined, spawns: null });
    if (op.clear) {
      s.f = undefined;
      s.spawns = uncleared(s.spawns);
      const px = baseX + op.x;
      const py = baseY + op.y;
      vehicles = vehicles.filter((v) => v.z !== z || !v.cells.some((c) => c.x === px && c.y === py));
    }
    if (op.veh) addVehicle(vehicles, game, op, baseX + op.x, baseY + op.y, z, side);
    if (op.t) {
      s.t = op.t;
      if (op.erase || game.terrain.get(op.t)?.flags.includes('WALL')) s.f = undefined;
    }
    if (op.f) s.f = op.f;
    if (op.tSoft) s.t = op.tSoft;
    if (op.fSoft && !s.f) s.f = op.fSoft;
    if (op.spawn) (s.spawns ??= []).push(op.spawn);
  };

  for (const entry of placed) {
    const [x, y, z = 0] = entry.point;
    const { id, turns } = game.splitRotation(entry.overmap);
    const variants = (game.omMapgen.get(id) ?? []).filter((v) => v.weight > 0 || variant !== undefined);
    const baseX = (x - minX) * OMT;
    const baseY = (y - minY) * OMT;
    const tile = { x, y, z, turns, joins: entry.joins };
    const ctx = {
      game, rng, side, special, problems, nestsUsed,
      defs: new Map(), omt: new Map(), nest: new Map(),
      env: surroundings(game, oterAt, tile, surround),
    };

    let ops;
    let chosen = -1;
    if (variants.length) {
      chosen = variant === undefined ? variants.indexOf(weighted(rng, variants.map((v) => [v, v.weight]))) : Math.min(variant, variants.length - 1);
      const e = variants[chosen];
      ops = chunk(e.object, ctx, { w: OMT, h: OMT, blockX: e.bx, blockY: e.by });
      ops = rotate(ops, turns + range(e.object.rotation, rng), OMT, OMT);
    } else {
      // No JSON mapgen: the game makes these in code. Fill with what the level would be.
      const t = z > 0 ? 't_open_air' : z < 0 ? 't_rock' : 't_region_groundcover';
      if (game.scripted.has(id)) problems.add(`${id} is made by a Lua script, so it is not drawn`);
      else if (!/^(open_air|empty_rock|solid_earth|field|forest.*)$/.test(id)) problems.add(`no JSON mapgen for ${id}`);
      ops = [];
      for (let py = 0; py < OMT; py++) for (let px = 0; px < OMT; px++) ops.push({ x: px, y: py, z: 0, t });
    }
    tiles.push({ x, y, z, oter: entry.overmap, variant: chosen, variants: variants.length, file: variants[chosen]?.file });

    for (const op of ops) {
      if (op.z === 0) apply(op, baseX, baseY, z);
      else overlays.push([op, baseX, baseY, z + op.z]);
    }
  }
  // Anything a tile put on another level goes on top of that level's own tile.
  for (const [op, baseX, baseY, z] of overlays) apply(op, baseX, baseY, z);

  return { width, height, origin: [minX, minY], levels, tiles, vehicles, problems: [...problems], nestsUsed, seed };
}

/** What "remove_all" leaves behind: creatures and radiation stay; items, traps, fields and writing go. */
function uncleared(spawns) {
  const kept = spawns?.filter((s) => ['monster', 'npc', 'radiation'].includes(s.kind));
  return kept?.length ? kept : null;
}

/** Sets down the vehicle an op asks for, unless it would stand on one already there. */
function addVehicle(vehicles, game, op, x, y, z, rng) {
  const found = placeVehicle(game, op.veh.group, x, y, op.veh.angle, rng);
  if (!found) return;
  const taken = new Set(vehicles.filter((v) => v.z === z).flatMap((v) => v.cells.map((c) => `${c.x},${c.y}`)));
  if (!found.cells.some((c) => taken.has(`${c.x},${c.y}`))) vehicles.push({ ...found, z });
}

/**
 * A special's tiles, with those of any special nested inside it (Bright Nights "place_nested"), put at `at`.
 * A nested special may build over tiles its "locations" allow (the parent marks its spot with plain rock);
 * otherwise it is left out. `taken` is what the enclosing specials have built.
 */
function specialEntries(game, special, seed, at = [0, 0, 0], taken = []) {
  const shift = (p) => [p[0] + at[0], p[1] + at[1], (p[2] ?? 0) + at[2]];
  let entries;
  let open = 0;
  const openIds = [];
  if (special.subtype === 'mutable') {
    const grown = grow(game, special, seed, { origin: at, outside: taken });
    ({ entries, open } = grown);
    openIds.push(...grown.openIds);
  } else {
    entries = (special.overmaps ?? []).filter((e) => e.point).map((e) => ({ ...e, point: shift(e.point) }));
    const used = new Map(taken.map((e) => [e.point.join(), game.typeOf(e.overmap)]));
    const blocked = (e) => used.has(e.point.join()) && !game.amongst(used.get(e.point.join()), e.locations ?? special.locations ?? []);
    if (entries.some(blocked)) entries = [];
  }
  const inside = [];
  (special.place_nested ?? []).forEach((n, i) => {
    const inner = game.specials.get(n.special);
    if (!inner || !n.point) return;
    const found = specialEntries(game, inner, seed + 7919 * (i + 1), shift(n.point), [...taken, ...entries]);
    if (found.entries.length) inside.push(found);
    const replaced = new Set(found.entries.map((e) => e.point.join()));
    entries = entries.filter((e) => !replaced.has(e.point.join())).concat(found.entries);
    open += found.open;
    openIds.push(...found.openIds);
  });
  const connections = (special.connections ?? []).filter((c) => c.point)
    .map((c) => ({ point: shift(c.point), id: c.connection ?? c.terrain ?? 'road' }));
  const spawns = special.spawns?.group ? [special.spawns] : [];
  return { entries, open, openIds: [...new Set(openIds)], connections: connections.concat(inside.flatMap((f) => f.connections)), spawns: spawns.concat(inside.flatMap((f) => f.spawns)) };
}

/**
 * The tiles for an id: a special or city building, or one overmap terrain's mapgen.
 * A grown special is a different set for each seed; "open" counts the joins the growth could not close.
 */
export function entriesFor(game, id, { seed = 1 } = {}) {
  const special = game.specials.get(id);
  // A mutable special that Bright Nights only ever nests starts on the level it is usually nested at.
  if (special) return specialEntries(game, special, seed, [0, 0, game.nestedAt.get(id) ?? 0]);
  const { id: oterId, turns } = game.splitRotation(id);
  const variants = game.omMapgen.get(oterId);
  if (!variants) return null;
  const grid = variants[0].grid;
  const dir = ['north', 'east', 'south', 'west'][turns];
  if (!grid) return { entries: [{ point: [0, 0, 0], overmap: turns ? `${oterId}_${dir}` : oterId }], open: 0 };
  return { entries: grid.flatMap((row, y) => row.map((oter, x) => ({ point: [x, y, 0], overmap: oter }))), open: 0 };
}

/** Builds whatever an id names, or returns null when it names nothing. */
export function openPlace(game, id, options = {}) {
  if (id.startsWith('nest:')) return buildNest(game, id.slice(5), options);
  const found = entriesFor(game, id, options);
  if (!found) return null;
  const place = build(game, found.entries, options);
  place.connections = found.connections ?? [];
  place.around = monstersAround(game, found.spawns ?? [], place.tiles);
  if (found.open) place.problems.push(`${found.open} joins left open by the growth (${found.openIds.join(', ')})`);
  return place;
}

/** Monster groups tied to the whole place or to its map tiles rather than to a square: [group, where]. */
function monstersAround(game, whole, tiles) {
  const span = (v) => (Array.isArray(v) ? v.join('-') : v ?? '?');
  const out = whole.map((s) => [s.group, `pop. ${span(s.population)}`]);
  const perTile = new Map();
  for (const t of tiles) {
    const group = game.oter.get(game.typeOf(t.oter))?.spawns?.group;
    if (group) perTile.set(group, (perTile.get(group) ?? 0) + 1);
  }
  return out.concat([...perTile].map(([group, n]) => [group, `${n} tile${n > 1 ? 's' : ''}`]));
}

/** One nested chunk on its own, for looking at a room piece. */
export function buildNest(game, id, { seed = 1, variant } = {}) {
  const variants = game.nests.get(id);
  if (!variants) throw new Error(`No nested mapgen called ${id}`);
  const rng = makeRng(seed);
  const chosen = variant === undefined ? variants.indexOf(weighted(rng, variants.map((v) => [v, v.weight]))) : Math.min(variant, variants.length - 1);
  const e = variants[chosen];
  const problems = new Set();
  const nestsUsed = new Map();
  const ctx = {
    game, rng, side: makeRng(seed ^ 0xc0ffee), problems, nestsUsed, special: new Map(), defs: new Map(), omt: new Map(), nest: new Map(),
    env: { matches: () => true },
  };
  const ops = chunk(e.object, ctx, { w: e.w, h: e.h, isNest: true });
  const levels = new Map();
  let vehicles = [];
  for (const op of ops) {
    if (op.veh) addVehicle(vehicles, game, op, op.x, op.y, op.z, ctx.side);
    if (op.x < 0 || op.y < 0 || op.x >= e.w || op.y >= e.h) continue;
    if (!levels.has(op.z)) levels.set(op.z, new Array(e.w * e.h).fill(null));
    const s = (levels.get(op.z)[op.y * e.w + op.x] ??= { t: undefined, f: undefined, spawns: null });
    if (op.clear) Object.assign(s, { f: undefined, spawns: uncleared(s.spawns) });
    if (op.t) s.t = op.t;
    if (op.f ?? op.fSoft) s.f = op.f ?? op.fSoft;
    if (op.tSoft) s.t = op.tSoft;
    if (op.spawn) (s.spawns ??= []).push(op.spawn);
  }
  const tiles = [{ x: 0, y: 0, z: 0, oter: `nest:${id}`, variant: chosen, variants: variants.length, file: e.file }];
  return { width: e.w, height: e.h, levels, tiles, vehicles, connections: [], around: [], problems: [...problems], nestsUsed, seed };
}
