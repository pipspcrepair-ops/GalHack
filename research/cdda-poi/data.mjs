// Loads a Cataclysm source tree's JSON (Dark Days Ahead or Bright Nights) into the indexes the inspector needs.
// Read only.
import fs from 'node:fs';
import path from 'node:path';

export const OMT = 24; // tiles per overmap terrain, each way
const DIRS = ['north', 'east', 'south', 'west'];

// Road-like terrain: suffix by connected sides (bit 1 north, 2 east, 4 south, 8 west), with the shape of map the
// game uses and its table rotation. Copied from the facts in src/overmap.cpp (om_lines).
const LINES = [
  ['isolated', 'four_way', 0], ['end_south', 'end', 2], ['end_west', 'end', 1], ['ne', 'curved', 1],
  ['end_north', 'end', 0], ['ns', 'straight', 0], ['es', 'curved', 0], ['nes', 'tee', 1],
  ['end_east', 'end', 3], ['wn', 'curved', 2], ['ew', 'straight', 1], ['new', 'tee', 2],
  ['sw', 'curved', 3], ['nsw', 'tee', 3], ['esw', 'tee', 0], ['nesw', 'four_way', 0],
];

/** "ants_nes" -> { stem: "ants", line: 7 } when "ants" is road-like terrain, else null. */
function linear(oter, full) {
  for (let line = 0; line < LINES.length; line++) {
    const suffix = `_${LINES[line][0]}`;
    const stem = full.slice(0, -suffix.length);
    if (full.endsWith(suffix) && oter.get(stem)?.flags.includes('LINEAR')) return { stem, line };
  }
  return null;
}

/** An overmap terrain id turned r quarter turns clockwise. */
export function rotateOter(game, full, r) {
  if (!r) return full;
  const road = linear(game.oter, full);
  if (road) return `${road.stem}_${LINES[((road.line << r) | (road.line >> (4 - r))) & 15][0]}`;
  const { id, turns } = game.splitRotation(full);
  if (game.oter.get(id)?.flags.includes('NO_ROTATE')) return full;
  return `${id}_${DIRS[(turns + r) % 4]}`;
}

function walk(dir, out = []) {
  for (const e of fs.readdirSync(dir, { withFileTypes: true }).sort((a, b) => (a.name < b.name ? -1 : 1))) {
    const p = path.join(dir, e.name);
    if (e.isDirectory()) walk(p, out);
    else if (p.endsWith('.json')) out.push(p);
  }
  return out;
}

/** A table of one JSON type with copy-from / extend / delete applied on lookup. */
class Table {
  raw = new Map();
  cache = new Map();
  aliases = new Map(); // Bright Nights: old id -> the terrain or furniture that now answers to it

  add(o) {
    const ids = [].concat(o.id ?? o.abstract ?? []);
    for (const alias of [].concat(o.alias ?? [])) this.aliases.set(alias, ids[0]);
    for (const id of ids) {
      const prev = this.raw.get(id);
      // A mod that copies an id from itself builds on the definition loaded before it.
      this.raw.set(id, prev && o['copy-from'] === id ? { ...o, base: prev } : o);
    }
  }

  get(id, seen = new Set()) {
    if (this.cache.has(id)) return this.cache.get(id);
    const own = this.raw.get(id);
    if (!own) {
      const target = this.aliases.get(id);
      return target && this.raw.has(target) ? this.get(target, seen) : undefined;
    }
    const out = this.resolve(own, id, seen);
    this.cache.set(id, out);
    return out;
  }

  resolve(own, id, seen) {
    const parentId = own['copy-from'];
    let base = {};
    if (own.base) base = this.resolve(own.base, id, seen);
    else if (parentId && parentId !== id && !seen.has(parentId)) {
      seen.add(id);
      base = this.get(parentId, seen) ?? {};
    }
    const out = { ...base, ...own, id };
    delete out.base;
    let flags = own.flags ?? base.flags ?? [];
    flags = flags.concat(own.extend?.flags ?? []);
    const gone = new Set(own.delete?.flags ?? []);
    out.flags = flags.filter((f) => !gone.has(f));
    return out;
  }

  ids() {
    return [...this.raw.keys()].filter((id) => !this.raw.get(id).abstract);
  }
}

export function loadGame(gameDir, mods = []) {
  const roots = [path.join(gameDir, 'data', 'json')];
  for (const m of mods) {
    const dir = path.join(gameDir, 'data', 'mods', m);
    if (!fs.existsSync(dir)) throw new Error(`No mod folder: ${dir}`);
    roots.push(dir);
  }
  if (!fs.existsSync(roots[0])) {
    throw new Error(`No Cataclysm data at ${roots[0]}. Pass --game <folder> or set CDDA_DIR.`);
  }

  const terrain = new Table();
  const furniture = new Table();
  const oter = new Table();
  const specials = new Table();
  const palettes = new Map();
  const locations = new Map(); // overmap_location id -> { terrains, flags }
  const omMapgen = new Map(); // overmap terrain id -> [{ object, bx, by, grid, weight, file }]
  const nests = new Map(); // nested_mapgen_id -> [{ object, w, h, weight, file }]
  const cityLists = new Map(); // city building / special id -> 'houses' | 'shops' | 'parks' | ...
  const scripted = new Set(); // overmap terrain ids whose map a Lua script makes (Bright Nights)
  const vehicles = new Map(); // vehicle prototype (or abstract) id -> definition
  const vehicleGroups = new Map(); // vehicle_group id -> [[vehicle id, weight]]
  const push = (map, key, value) => (map.get(key) ?? map.set(key, []).get(key)).push(value);

  for (const root of roots) {
    for (const file of walk(root)) {
      let data;
      try {
        data = JSON.parse(fs.readFileSync(file, 'utf8'));
      } catch (err) {
        console.error(`skipped ${file}: ${err.message}`);
        continue;
      }
      const rel = path.relative(gameDir, file).replaceAll('\\', '/');
      for (const o of Array.isArray(data) ? data : [data]) {
        switch (o.type) {
          case 'terrain': terrain.add(o); break;
          case 'furniture': furniture.add(o); break;
          case 'overmap_terrain': oter.add(o); break;
          case 'overmap_location':
            locations.set(o.id, { terrains: new Set(o.terrains ?? []), flags: o.flags ?? [] });
            break;
          case 'overmap_special':
          case 'city_building':
            specials.add({ ...o, file: rel });
            break;
          case 'palette': {
            const prev = palettes.get(o.id);
            palettes.set(o.id, prev && o.extending ? mergeRaw(prev, o) : o);
            break;
          }
          case 'mapgen': addMapgen(o, rel); break;
          case 'vehicle': vehicles.set(o.id ?? o.abstract, o); break;
          case 'vehicle_group': {
            const list = (o.vehicles ?? []).map((v) => (Array.isArray(v) ? v : [v, 1]));
            vehicleGroups.set(o.id, [...(vehicleGroups.get(o.id) ?? []), ...list]);
            break;
          }
          case 'region_settings':
          case 'region_settings_city': {
            const city = o.city ?? o;
            for (const list of ['houses', 'shops', 'parks', 'finales']) {
              for (const id of weightedIds(city[list])) cityLists.set(id, list);
            }
            break;
          }
        }
      }
    }
  }

  function addMapgen(o, file) {
    if (o.method === 'lua') for (const id of [o.om_terrain].flat(2)) scripted.add(id);
    const object = o.object;
    if (!object) return;
    const weight = typeof o.weight === 'number' ? o.weight : 1000;
    if (o.nested_mapgen_id) {
      const [w, h] = object.mapgensize ?? [OMT, OMT];
      push(nests, o.nested_mapgen_id, { object, w, h, weight, file });
    } else if (o.om_terrain) {
      const om = o.om_terrain;
      if (Array.isArray(om) && Array.isArray(om[0])) {
        om.forEach((row, by) => row.forEach((id, bx) => push(omMapgen, id, { object, bx, by, grid: om, weight, file })));
      } else {
        for (const id of [].concat(om)) push(omMapgen, id, { object, bx: 0, by: 0, grid: null, weight, file });
      }
    }
  }

  /** "house_01_north" -> { id: "house_01", turns: 0 }; _east is a quarter turn clockwise, and so on. */
  function splitRotation(full) {
    const road = linear(oter, full);
    if (road) {
      const [, shape, rotation] = LINES[road.line];
      // The game turns road-like maps the other way round from everything else.
      return { id: `${road.stem}_${shape}`, turns: (4 - rotation) % 4 };
    }
    const m = /^(.*)_(north|east|south|west)$/.exec(full);
    if (m && (omMapgen.has(m[1]) || oter.raw.has(m[1]))) return { id: m[1], turns: DIRS.indexOf(m[2]) };
    return { id: full, turns: 0 };
  }

  /** The terrain type behind an id, without its direction: what overmap locations list. */
  const typeOf = (full) => linear(oter, full)?.stem ?? splitRotation(full).id;
  /** Is this terrain type one of the ground these overmap locations allow? */
  const amongst = (type, wanted) => wanted.some((name) => {
    const loc = locations.get(name);
    return !!loc && (loc.terrains.has(type) || loc.flags.some((f) => oter.get(type)?.flags.includes(f)));
  });

  // The level each nested special is most often put on, relative to the one that holds it.
  const nestLevels = new Map();
  for (const id of specials.ids()) {
    for (const n of specials.get(id).place_nested ?? []) push(nestLevels, n.special, n.point?.[2] ?? 0);
  }
  const nestedAt = new Map([...nestLevels].map(([id, zs]) => {
    const often = (z) => zs.filter((v) => v === z).length;
    return [id, specials.get(id)?.subtype === 'mutable' ? zs.reduce((a, b) => (often(b) > often(a) ? b : a)) : 0];
  }));

  const roofMeansIndoors = !terrain.ids().some((id) => terrain.get(id)?.flags.includes('INDOORS'));

  // A vehicle spawn that states no chance: always in Dark Days Ahead, one time in a hundred in Bright Nights
  // (told apart the same way as their indoor floors).
  const vehicleChance = roofMeansIndoors ? 1 : 100;

  return {
    vehicles, vehicleGroups, vehicleChance, roofMeansIndoors, gameDir, terrain, furniture, oter, specials, palettes, omMapgen, nests, cityLists, scripted, nestedAt,
    splitRotation, typeOf, amongst,
  };
}

function mergeRaw(a, b) {
  const out = { ...a };
  for (const [k, v] of Object.entries(b)) {
    if (v && typeof v === 'object' && !Array.isArray(v) && a[k] && !Array.isArray(a[k])) out[k] = { ...a[k], ...v };
    else if (Array.isArray(v) && Array.isArray(a[k])) out[k] = [...a[k], ...v];
    else out[k] = v;
  }
  return out;
}

function weightedIds(list) {
  if (!list) return [];
  if (Array.isArray(list)) return list.map((e) => (Array.isArray(e) ? e[0] : e));
  return Object.keys(list);
}

/** Our own coarse category, in the same bins as the 7 Days to Die figures. Guessed from the id. */
export function categoryOf(game, id) {
  const name = id.toLowerCase();
  const rules = [
    ['lab', /lab(?!o)|science|research|microlab|tcl/],
    ['military', /military|mil_|bunker|silo|outpost|fort(?!ified)|barracks|army|missile|checkpoint|lmoe|helipad|aircraft_carrier/],
    ['police', /police|jail|prison|swat/],
    ['fire station', /fire_?station|firestation/],
    ['school', /school|college|university|campus|dorm|library/],
    ['hospital', /hospital|clinic|doctor|dentist|pharmacy|nursing|morgue|office_vet|veterin/],
    ['mine, cave', /mine(?!r)|mine_|_mine$|cave|quarry|sinkhole/],
    ['settlement, farm, camp', /farm|cabin|camp|ranch|barn|orchard|vineyard|dairy|stable|village|trailer|shelter|retreat|commune/],
    ['industry, utility', /factory|warehouse|mill|plant|sewage|power|steel|lumber|foundry|industrial|depot|waterworks|dump|junkyard|recycl|construction|substation|radio|storage|garage|works|forge|metal|wood/],
    ['office, tower', /office|apartment|tower|bank|post_office|city_hall|courthouse|museum/],
    ['shop', /shop|store|market|mart|gas_?station|s_gas|diner|restaurant|bar(?![a-z])|pub|mall|bakery|salon|laundr|arcade|theater|theatre|cinema|hotel|motel|dealer|pawn|butcher|gym|church|cathedral|club/],
    ['house', /house|home|bungalow|duplex|mansion|multi_unit|2story|[0-9]story|cottage/],
  ];
  const listed = game.cityLists.get(id);
  if (listed === 'houses') return 'house';
  if (listed === 'parks' || /(^|_)park(_|$)|plaza|cemetery|playground/.test(name)) return 'park, open ground';
  for (const [cat, re] of rules) if (re.test(name)) return cat;
  return listed === 'shops' ? 'shop' : 'other';
}

/** Does a roll of the dice change how this place is put together (not just its furnishings' contents)? */
export function isPieced(game, special) {
  if (special.subtype === 'mutable') return true;
  if ((special.place_nested ?? []).some((n) => game.specials.get(n.special) && isPieced(game, game.specials.get(n.special)))) return true;
  const hasNests = (object, depth = 0) => !!(object.place_nested || object.nested)
    || (depth < 6 && (object.palettes ?? []).some((p) => typeof p !== 'string' || hasNests(game.palettes.get(p) ?? {}, depth + 1)));
  return (special.overmaps ?? []).some((e) => {
    if (!e.overmap) return false;
    const variants = (game.omMapgen.get(game.splitRotation(e.overmap).id) ?? []).filter((v) => v.weight > 0);
    return variants.length > 1 || variants.some((v) => hasNests(v.object));
  });
}

/** Every place the game can put down: overmap specials and city buildings. */
export function listPois(game) {
  // Specials with no tiles are stubs the game keeps for old saves.
  const real = (id) => game.specials.get(id).subtype === 'mutable' || game.specials.get(id).overmaps?.length;
  // A fixed special's own tiles and those of the fixed specials nested in it.
  const pointsOf = (s, at = [0, 0, 0], depth = 0) => {
    if (!s || s.subtype === 'mutable' || depth > 4) return [];
    const move = (p) => [p[0] + at[0], p[1] + at[1], (p[2] ?? 0) + at[2]];
    return [
      ...(s.overmaps ?? []).filter((e) => e.point).map((e) => move(e.point)),
      ...(s.place_nested ?? []).flatMap((n) => pointsOf(game.specials.get(n.special), move(n.point), depth + 1)),
    ];
  };
  return game.specials.ids().filter(real).sort().map((id) => {
    const s = game.specials.get(id);
    const mutable = s.subtype === 'mutable';
    const points = pointsOf(s);
    const xs = points.map((p) => p[0]);
    const ys = points.map((p) => p[1]);
    const zs = points.map((p) => p[2]);
    const span = (v) => (v.length ? Math.max(...v) - Math.min(...v) + 1 : 0);
    return {
      id,
      kind: mutable ? 'mutable' : s.type === 'city_building' ? 'city' : 'special',
      category: categoryOf(game, id),
      pieced: isPieced(game, s),
      w: span(xs),
      h: span(ys),
      zMin: zs.length ? Math.min(...zs) : 0,
      zMax: zs.length ? Math.max(...zs) : 0,
      flags: s.flags ?? [],
      file: s.file,
    };
  });
}
