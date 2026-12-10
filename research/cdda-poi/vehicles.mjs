// Vehicle shapes: which squares a spawned vehicle covers, and roughly what is on each.

// What a square of a vehicle shows, from the ids of the parts mounted on it. First match wins.
const KINDS = [
  ['wheel', /wheel|track_/],
  ['engine', /engine|^motor|_motor/],
  ['weapon', /turret|mounted_/],
  ['door', /door|hatch/],
  ['glass', /windshield|window/],
  ['seat', /seat|^bed|_bed$|bench|chair/],
  ['cargo', /trunk|cargo|box|basket|rack|locker|fridge|freezer|storage|bin$|tank/],
];
const kindOf = (parts) => KINDS.find(([, re]) => parts.some((p) => re.test(p)))?.[0] ?? 'body';

const nameOf = (def, id) => def?.name?.str ?? def?.name?.str_sp ?? (typeof def?.name === 'string' ? def.name : id);

/** A prototype's squares as { name, cells: [{ x, y, kind, parts }] }; x is forward, y to the right. */
function shape(game, id, seen = new Set()) {
  const def = game.vehicles.get(id);
  if (!def) return null;
  const mounts = new Map();
  const add = (x, y, part) => {
    const key = `${x},${y}`;
    if (!mounts.has(key)) mounts.set(key, { x, y, parts: [] });
    mounts.get(key).parts.push(typeof part === 'string' ? part : part.part);
  };
  // "copy-from" adds this prototype's parts to the parent's.
  const parent = def['copy-from'];
  let base = null;
  if (parent && !seen.has(parent)) {
    seen.add(id);
    base = shape(game, parent, seen);
    for (const c of base?.cells ?? []) for (const p of c.parts) add(c.x, c.y, p);
  }
  // Bright Nights: a drawn blueprint with a palette of parts.
  if (def.palette && def.blueprint) {
    const origin = def.blueprint_origin ?? {};
    def.blueprint.forEach((row, y) => [...[row].flat().join('')].forEach((ch, x) => {
      for (const part of def.palette[ch] ?? []) add(x - (origin.x ?? 0), y - (origin.y ?? 0), part);
    }));
  }
  for (const entry of def.parts ?? []) {
    for (const part of entry.parts ?? [entry.part]) if (part) add(entry.x ?? 0, entry.y ?? 0, part);
  }
  const cells = [...mounts.values()].map((c) => ({ ...c, kind: kindOf(c.parts) }));
  return { name: def.name ? nameOf(def, id) : base?.name ?? id, cells };
}

/** One vehicle from a spawn group, set down at (x, y) facing `angle` degrees (0 east, 90 south). */
export function placeVehicle(game, group, x, y, angle, rng) {
  const choices = game.vehicleGroups.get(group) ?? [[group, 1]];
  let roll = rng() * choices.reduce((n, [, w]) => n + w, 0);
  const [id] = choices.find(([, w]) => (roll -= w) < 0) ?? choices.at(-1);
  const found = shape(game, id);
  if (!found?.cells.length) return null;
  const a = (angle * Math.PI) / 180;
  const cos = Math.cos(a);
  const sin = Math.sin(a);
  return {
    id,
    name: found.name,
    cells: found.cells.map((c) => ({
      x: x + Math.round(c.x * cos - c.y * sin),
      y: y + Math.round(c.x * sin + c.y * cos),
      kind: c.kind,
      parts: c.parts,
    })),
  };
}
