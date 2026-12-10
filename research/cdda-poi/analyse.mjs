// Turns a built place into figures comparable with the 7 Days to Die and Empyrion ones (docs: place-patterns.md):
// rooms split by walls and doors, corridors 1 to 2 squares clear, ways in, levels, furniture and spawns.

const ROOM_MIN = 6; // squares; smaller pockets are closets
const HALL = 100;

/** A square's real furniture. Crops and the region's flowers and weeds are plants, though the game files them here. */
export const furnitureId = (square) => (/^f_(region|plant)_/.test(square?.f ?? '') ? undefined : square?.f);

/** Dark Days Ahead flags indoor floors; Bright Nights has no flag, and a floor that takes a roof is indoors. */
const isIndoors = (game, def) => !!def && (game.roofMeansIndoors ? !!def.roof : def.flags.includes('INDOORS'));

/** What a square is, from its terrain's flags and id. */
export function classify(game, square) {
  if (!square || (!square.t && !square.f)) return 'none';
  if (square.f && !furnitureId(square)) return 'plant';
  const id = square.t ?? '';
  const def = game.terrain.get(id);
  const flags = def?.flags ?? [];
  if (id === 't_open_air' || flags.includes('NO_FLOOR')) return 'air';
  if (flags.includes('WINDOW') || /window/.test(id)) return 'window';
  if (flags.includes('DOOR') || (/door|_gate|gate_|hatch|shutter/.test(id) && !/frame_empty|doormat/.test(id))) return 'door';
  if (flags.includes('GOES_UP') && flags.includes('GOES_DOWN')) return 'stairs-both';
  if (flags.includes('GOES_UP')) return 'stairs-up';
  if (flags.includes('GOES_DOWN')) return 'stairs-down';
  if (/fence|railing|railg|guardrail/.test(id)) return 'fence';
  if (flags.includes('TREE') || /tree|shrub|underbrush|hedge/.test(id)) return 'plant';
  if (flags.includes('LIQUID') || flags.includes('SWIMMABLE')) return 'water';
  if (flags.includes('WALL') || (def && def.move_cost === 0)) return /^t_rock$|soil|t_rock_(?!floor)/.test(id) ? 'rock' : 'wall';
  if (isIndoors(game, def)) return 'floor';
  if (/roof|shingle|gutter|skylight|chimney/.test(id)) return 'roof';
  if (flags.includes('ROAD') || /pavement|sidewalk|concrete|asphalt|gravel/.test(id)) return 'paved';
  return 'ground';
}

/** Rough use of a piece of furniture, for room kinds and plan colours. */
export function furnitureUse(game, id) {
  if (!id) return null;
  if (/toilet|bathtub|shower|urinal|washbasin/.test(id)) return 'bathroom';
  if (/(^f_|_)bed(_|$)|bunk|cot$|mattress|futon|hospital_bed|f_makeshift_bed/.test(id)) return 'bedroom';
  if (/oven|stove|fridge|freezer|kitchen|microwave|dishwasher|griddle|deep_fryer/.test(id)) return 'kitchen';
  if (/sofa|armchair|entertainment|f_beanbag|fireplace|piano|pool_table/.test(id)) return 'living';
  if (/desk|filing|cubicle|whiteboard|blackboard|server|mainframe|console/.test(id)) return 'office';
  if (/rack|shelf|shelves|crate|cupboard|locker|cabinet|dresser|wardrobe|safe|display|bookcase|bin$|barrel|vending|trunk|footlocker/.test(id)) return 'storage';
  if (/workbench|anvil|forge|drill|lathe|machine|boiler|reactor|generator|tank|pipe|kiln|autoclave|centrifuge|fume_hood/.test(id)) return 'workshop';
  if (/table|chair|bench|stool|counter|booth/.test(id)) return 'dining';
  return 'other';
}

// The order a room's kind is decided in: a room with a bed is a bedroom whatever else it holds.
const KIND_ORDER = ['bedroom', 'bathroom', 'kitchen', 'office', 'workshop', 'living', 'storage', 'dining'];

const percentile = (sorted, p) => (sorted.length ? sorted[Math.min(sorted.length - 1, Math.floor(p * sorted.length))] : 0);
const median = (list) => percentile([...list].sort((a, b) => a - b), 0.5);
const count = (map, key, n = 1) => map.set(key, (map.get(key) ?? 0) + n);

/** 4-way connected groups of the squares where `open[i]` is true. */
function groups(open, width, height) {
  const seen = new Uint8Array(open.length);
  const out = [];
  for (let start = 0; start < open.length; start++) {
    if (!open[start] || seen[start]) continue;
    const squares = [start];
    seen[start] = 1;
    for (let n = 0; n < squares.length; n++) {
      const i = squares[n];
      const x = i % width;
      const next = [x > 0 ? i - 1 : -1, x < width - 1 ? i + 1 : -1, i - width, i + width];
      for (const j of next) {
        if (j >= 0 && j < width * height && open[j] && !seen[j]) {
          seen[j] = 1;
          squares.push(j);
        }
      }
    }
    out.push(squares);
  }
  return out;
}

function bounds(squares, width) {
  let x0 = Infinity, x1 = -1, y0 = Infinity, y1 = -1;
  for (const i of squares) {
    const x = i % width;
    const y = (i - x) / width;
    x0 = Math.min(x0, x); x1 = Math.max(x1, x); y0 = Math.min(y0, y); y1 = Math.max(y1, y);
  }
  return { w: x1 - x0 + 1, h: y1 - y0 + 1, x0, y0, x1, y1 };
}

/** Squares of `floor` that no 3 by 3 block of floor covers: the places 1 or 2 squares wide. */
function narrow(floor, width, height) {
  const wide = new Uint8Array(floor.length);
  for (let y = 0; y + 2 < height; y++) {
    for (let x = 0; x + 2 < width; x++) {
      let all = true;
      for (let dy = 0; dy < 3 && all; dy++) for (let dx = 0; dx < 3 && all; dx++) all = floor[(y + dy) * width + x + dx] === 1;
      if (all) for (let dy = 0; dy < 3; dy++) for (let dx = 0; dx < 3; dx++) wide[(y + dy) * width + x + dx] = 1;
    }
  }
  return floor.map((v, i) => (v && !wide[i] ? 1 : 0));
}

export function analyse(game, place) {
  const { width, height, levels } = place;
  const zs = [...levels.keys()].sort((a, b) => a - b);
  const rooms = [];
  const furniture = new Map();
  const spawns = new Map(); // kind -> Map id -> count
  const walls = new Map();
  const box = { x0: Infinity, y0: Infinity, x1: -1, y1: -1 };
  let floorArea = 0, below = 0, corridor = 0, windows = 0;
  let doors = 0, entrances = 0, groundEntrances = 0, stairs = 0;
  const builtLevels = [];

  for (const z of zs) {
    const squares = levels.get(z);
    const kind = squares.map((s) => classify(game, s));
    const floor = new Uint8Array(squares.length);
    let built = false;

    squares.forEach((s, i) => {
      if (!s) return;
      const k = kind[i];
      if (k === 'floor' || k.startsWith('stairs')) {
        // Outdoor stairs are not room floor.
        if (k === 'floor' || isIndoors(game, game.terrain.get(s.t))) floor[i] = 1;
      }
      if (k === 'window') windows++;
      if (k === 'wall') count(walls, material(s.t));
      if (floor[i] || k === 'wall' || k === 'door' || k === 'window') {
        const x = i % width;
        const y = (i - x) / width;
        box.x0 = Math.min(box.x0, x); box.x1 = Math.max(box.x1, x);
        box.y0 = Math.min(box.y0, y); box.y1 = Math.max(box.y1, y);
      }
      if (floor[i]) built = true;
      if (furnitureId(s)) count(furniture, s.f);
      for (const sp of s.spawns ?? []) {
        if (!spawns.has(sp.kind)) spawns.set(sp.kind, new Map());
        count(spawns.get(sp.kind), sp.id);
      }
    });
    stairs += groups(kind.map((k) => k === 'stairs-up' || k === 'stairs-both'), width, height).length;
    if (!built) continue;
    builtLevels.push(z);

    const area = floor.reduce((n, v) => n + v, 0);
    floorArea += area;
    if (z < 0) below += area;

    // A double door or a garage door counts once.
    for (const door of groups(kind.map((k) => k === 'door'), width, height)) {
      doors++;
      const outward = door.some((i) => {
        const x = i % width;
        const pairs = [[x > 0 ? i - 1 : -1, x < width - 1 ? i + 1 : -1], [i - width, i + width]];
        const outside = (j) => j < 0 || j >= squares.length || ['ground', 'paved', 'none', 'roof', 'plant'].includes(kind[j]);
        return pairs.some(([a, b]) => (floor[a] && outside(b)) || (floor[b] && outside(a)));
      });
      if (outward) {
        entrances++;
        if (z === 0) groundEntrances++;
      }
    }

    const narrowSquares = narrow(floor, width, height);
    for (const g of groups(narrowSquares, width, height)) {
      const b = bounds(g, width);
      if (Math.max(b.w, b.h) >= 4) corridor += g.length;
    }

    for (const g of groups(floor, width, height)) {
      if (g.length < ROOM_MIN) continue;
      const b = bounds(g, width);
      const uses = new Set(g.map((i) => furnitureUse(game, furnitureId(squares[i]))).filter(Boolean));
      rooms.push({
        z,
        area: g.length,
        long: Math.max(b.w, b.h),
        short: Math.min(b.w, b.h),
        x: b.x0,
        y: b.y0,
        kind: KIND_ORDER.find((k) => uses.has(k)) ?? 'bare',
      });
    }
  }

  const areas = rooms.map((r) => r.area).sort((a, b) => a - b);
  const kinds = new Map();
  for (const r of rooms) count(kinds, r.kind);
  const total = (kind) => [...(spawns.get(kind)?.values() ?? [])].reduce((a, b) => a + b, 0);

  return {
    footprintW: box.x1 < 0 ? 0 : box.x1 - box.x0 + 1,
    footprintH: box.x1 < 0 ? 0 : box.y1 - box.y0 + 1,
    levels: builtLevels.length,
    zMin: builtLevels[0] ?? 0,
    zMax: builtLevels.at(-1) ?? 0,
    floorArea,
    belowShare: floorArea ? below / floorArea : 0,
    rooms: rooms.length,
    roomP10: percentile(areas, 0.1),
    roomMedian: percentile(areas, 0.5),
    roomP90: percentile(areas, 0.9),
    roomLong: median(rooms.map((r) => r.long)),
    roomShort: median(rooms.map((r) => r.short)),
    halls: rooms.filter((r) => r.area > HALL).length,
    corridorShare: floorArea ? corridor / floorArea : 0,
    doors,
    entrances,
    groundEntrances,
    windows,
    stairs,
    lootSpots: total('items') + total('item'),
    monsterSpots: total('monster'),
    vehicleSpots: total('vehicle'),
    roomList: rooms,
    kinds,
    furniture,
    spawns,
    walls,
  };
}

function material(id) {
  if (/glass/.test(id)) return 'glass';
  if (/^t_wall(_[a-z])?$/.test(id)) return 'painted';
  if (/siding|vinyl/.test(id)) return 'siding';
  if (/brick/.test(id)) return 'brick';
  if (/concrete|conc_|thconc|reinforced/.test(id)) return 'concrete';
  if (/metal|steel|iron|corrugated/.test(id)) return 'metal';
  if (/log|wood|_w$|plank|palisade|adobe/.test(id)) return /adobe/.test(id) ? 'earth' : 'wood';
  if (/rock|stone|marble/.test(id)) return 'stone';
  return 'other';
}
