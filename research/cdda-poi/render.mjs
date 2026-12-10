// Text maps and PNG floor plans of a built place.
import fs from 'node:fs';
import zlib from 'node:zlib';
import { classify, furnitureId, furnitureUse } from './analyse.mjs';

const CHARS = {
  none: ' ', air: ' ', wall: '#', rock: '%', door: '+', window: '"', floor: '.', ground: ',', paved: ':',
  roof: '_', fence: '=', plant: '*', water: '~', 'stairs-up': '<', 'stairs-down': '>', 'stairs-both': 'X',
};
const LETTERS = 'abcdefghijklmnopqrstuvwyzABCDEFGHIJKLMNOPQRSTUVWYZ0123456789?!$&@';

/** Text map of each wanted level, with one letter per kind of furniture and a legend. */
export function textMap(game, place, wanted) {
  const zs = [...place.levels.keys()].sort((a, b) => b - a).filter((z) => !wanted || wanted.includes(z));
  const letters = new Map();
  const letter = (id) => {
    if (!letters.has(id)) letters.set(id, LETTERS[letters.size] ?? '&');
    return letters.get(id);
  };
  const out = [];
  for (const z of zs) {
    const squares = place.levels.get(z);
    const driven = new Set((place.vehicles ?? []).filter((v) => v.z === z).flatMap((v) => v.cells.map((c) => `${c.x},${c.y}`)));
    const lines = [];
    for (let y = 0; y < place.height; y++) {
      let line = '';
      for (let x = 0; x < place.width; x++) {
        const s = squares[y * place.width + x];
        line += driven.has(`${x},${y}`) ? '¤' : furnitureId(s) ? letter(s.f) : CHARS[classify(game, s)];
      }
      lines.push(line.trimEnd());
    }
    while (lines.length && !lines.at(-1)) lines.pop();
    // A level with only open sky says nothing.
    if (lines.some((l) => l)) out.push(`--- level z=${z} ---`, ...lines, '');
  }
  out.push('# wall  + door  " window  . indoor floor  , ground  : paved  _ roof  = fence  * plant  ~ water');
  out.push('% rock  < up  > down  X stairs both ways  ¤ vehicle');
  for (const [id, ch] of letters) out.push(`${ch}  ${game.furniture.get(id)?.name?.str ?? game.furniture.get(id)?.name ?? id}  (${id})`);
  return out.join('\n');
}

export const COLOURS = {
  none: [16, 16, 20], air: [16, 16, 20], wall: [225, 225, 225], rock: [64, 54, 48], door: [40, 200, 80],
  window: [80, 200, 235], floor: [110, 110, 130], ground: [52, 84, 48], paved: [78, 78, 78], roof: [96, 66, 56],
  fence: [150, 130, 90], plant: [34, 62, 30], water: [40, 70, 160], 'stairs-up': [255, 150, 0],
  'stairs-down': [200, 90, 0], 'stairs-both': [255, 190, 60],
};
export const USE_COLOURS = {
  bathroom: [150, 220, 255], bedroom: [70, 90, 220], kitchen: [240, 240, 170], living: [170, 90, 170],
  office: [200, 140, 90], storage: [230, 200, 30], workshop: [190, 100, 60], dining: [225, 70, 60], other: [150, 150, 160],
};
export const SPAWN_COLOURS = {
  monster: [255, 0, 0], vehicle: [255, 0, 255], npc: [255, 255, 255], trap: [255, 120, 0],
  radiation: [180, 255, 0], damage: [120, 85, 60], graffiti: [90, 255, 200],
};
export const LOOT_COLOUR = [255, 205, 0];
export const VEHICLE_COLOURS = {
  body: [176, 70, 150], wheel: [30, 30, 36], door: [235, 160, 215], glass: [150, 215, 240], seat: [115, 50, 110],
  engine: [225, 90, 60], cargo: [200, 165, 85], weapon: [255, 40, 40],
};
/**
 * Does a square get a loot dot? Yes for loot in or on furniture, and for a likely pile on the floor. Litter, and
 * the small chance many rooms give every floor square, would cover the plan in dots and hide the rest.
 */
export const hasLoot = (square) => !!square?.spawns?.some((sp) => (sp.kind === 'items' || sp.kind === 'item')
  && !/trash|clutter|shard|debris|litter|rubble/i.test(sp.id)
  && (!!furnitureId(square) || [sp.chance ?? 100].flat().at(-1) >= 30));

// The colour names the games give their terrain and furniture.
const NAMED = {
  black: [55, 55, 60], white: [232, 232, 232], light_gray: [172, 172, 175], dark_gray: [105, 105, 112],
  red: [172, 62, 52], green: [62, 135, 58], blue: [62, 84, 182], cyan: [50, 148, 160], magenta: [158, 62, 158],
  brown: [152, 106, 62], light_red: [236, 104, 92], light_green: [112, 208, 100], light_blue: [112, 142, 240],
  light_cyan: [132, 218, 228], light_magenta: [218, 122, 218], pink: [238, 130, 180], yellow: [228, 204, 72],
};

/** "light_gray_red" -> { ink, back }; "i_blue" is reversed, so blue is the background. */
function colourOf(name) {
  let text = String([name].flat()[0] ?? 'light_gray').replace(/^(c_|h_)/, '').replace(/\blt(?=[a-z])/g, 'light_').replace(/\bdk(?=[a-z])/g, 'dark_');
  const reversed = text.startsWith('i_');
  if (reversed) text = text.slice(2);
  const found = text.match(/(?:light_|dark_)?[a-z]+/g)?.map((n) => NAMED[n]).filter(Boolean) ?? [];
  if (reversed) return { ink: NAMED.black, back: found[0] ?? NAMED.light_gray };
  return { ink: found[0] ?? NAMED.light_gray, back: found[1] };
}

const mix = (a, b, share) => a.map((v, i) => Math.round(v * (1 - share) + b[i] * share));
const light = (c) => c[0] * 0.3 + c[1] * 0.6 + c[2] * 0.1;
const DARK = [16, 16, 20];
const symbolOf = (def) => {
  const s = String([def?.symbol].flat()[0] ?? '');
  return s.startsWith('LINE_') ? '' : s;
};

/**
 * How one square looks in the detailed view: `base` fill from the terrain's material, and for furniture or an
 * unusual piece of terrain a `glyph` in `ink` (on `back` when the game gives it a background).
 */
export function lookOf(game, square, cls) {
  const ter = square?.t ? game.terrain.get(square.t) : undefined;
  const own = colourOf(ter?.color);
  const material = own.back ?? own.ink;
  let base = COLOURS[cls];
  if (cls === 'wall' || cls === 'fence') base = mix(material, [255, 255, 255], 0.15);
  else if (cls === 'floor' || cls === 'rock') base = mix(material, DARK, 0.52);
  else if (['ground', 'paved', 'roof', 'plant', 'water'].includes(cls)) base = mix(material, DARK, 0.62);
  const out = { base, glyph: '', ink: undefined, back: undefined };
  const f = furnitureId(square);
  if (f) {
    const def = game.furniture.get(f);
    const colour = colourOf(def?.color ?? def?.bgcolor);
    out.glyph = symbolOf(def) || '?';
    out.back = def?.color ? colour.back : colour.ink;
    out.ink = def?.color ? colour.ink : NAMED.black;
    if (!out.back && light(out.ink) < 120) out.ink = mix(out.ink, [255, 255, 255], 0.45);
  } else if (!['air', 'none', 'ground', 'paved', 'roof', 'plant', 'water', 'rock'].includes(cls)) {
    // Doors, windows and stairs keep the layout colours; their symbol and odd terrain (pumps, consoles) show too.
    const symbol = symbolOf(ter);
    if (!['', '#', '|', '-', '.', ',', ' ', '_'].includes(symbol)) {
      out.glyph = symbol;
      out.ink = light(base) > 140 ? DARK : [240, 240, 240];
    }
  }
  return out;
}

const CRC = new Int32Array(256).map((_, n) => {
  let c = n;
  for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1;
  return c;
});
function crc32(buf) {
  let c = -1;
  for (const b of buf) c = CRC[(c ^ b) & 0xff] ^ (c >>> 8);
  return (c ^ -1) >>> 0;
}
function pngChunk(type, data) {
  const body = Buffer.concat([Buffer.from(type), data]);
  const head = Buffer.alloc(4);
  head.writeUInt32BE(data.length);
  const tail = Buffer.alloc(4);
  tail.writeUInt32BE(crc32(body));
  return Buffer.concat([head, body, tail]);
}
function writePng(file, w, h, rgb) {
  const header = Buffer.alloc(13);
  header.writeUInt32BE(w, 0);
  header.writeUInt32BE(h, 4);
  header[8] = 8; // bits per channel
  header[9] = 2; // RGB
  const raw = Buffer.alloc((w * 3 + 1) * h);
  for (let y = 0; y < h; y++) rgb.copy(raw, y * (w * 3 + 1) + 1, y * w * 3, (y + 1) * w * 3);
  fs.writeFileSync(file, Buffer.concat([
    Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]),
    pngChunk('IHDR', header),
    pngChunk('IDAT', zlib.deflateSync(raw)),
    pngChunk('IEND', Buffer.alloc(0)),
  ]));
}

/**
 * One PNG plan of a level. Walls and floors take their material's colour, furniture is an inset square in its own
 * colour, loot a small dot and vehicles are drawn square by square. `plain` colours by kind of square and by what
 * furniture is for instead. Spawns are dots.
 */
export function pngPlan(game, place, z, file, { scale = 8, spawns = false, plain = false } = {}) {
  const squares = place.levels.get(z);
  const w = place.width * scale;
  const h = place.height * scale;
  const rgb = Buffer.alloc(w * h * 3);
  const fill = (x, y, size, colour, inset = 0) => {
    for (let py = inset; py < size - inset; py++) {
      for (let px = inset; px < size - inset; px++) {
        const i = ((y + py) * w + x + px) * 3;
        rgb[i] = colour[0]; rgb[i + 1] = colour[1]; rgb[i + 2] = colour[2];
      }
    }
  };
  for (let y = 0; y < place.height; y++) {
    for (let x = 0; x < place.width; x++) {
      const s = squares[y * place.width + x];
      const cls = classify(game, s);
      if (plain) {
        fill(x * scale, y * scale, scale, COLOURS[cls]);
        if (furnitureId(s)) fill(x * scale, y * scale, scale, USE_COLOURS[furnitureUse(game, s.f)], Math.floor(scale / 5));
      } else {
        const look = lookOf(game, s, cls);
        fill(x * scale, y * scale, scale, look.base);
        if (furnitureId(s)) fill(x * scale, y * scale, scale, look.back ?? look.ink, Math.floor(scale / 5));
        if (scale >= 6 && hasLoot(s)) fill(x * scale, y * scale, scale, LOOT_COLOUR, Math.floor(scale * 0.38));
      }
      if (spawns) {
        const mark = s?.spawns?.find((sp) => SPAWN_COLOURS[sp.kind]);
        if (mark) fill(x * scale, y * scale, scale, SPAWN_COLOURS[mark.kind], Math.floor(scale / 3));
      }
    }
  }
  for (const v of place.vehicles ?? []) {
    if (v.z !== z) continue;
    for (const c of v.cells) {
      if (c.x >= 0 && c.y >= 0 && c.x < place.width && c.y < place.height) fill(c.x * scale, c.y * scale, scale, VEHICLE_COLOURS[c.kind], scale > 4 ? 1 : 0);
    }
  }
  writePng(file, w, h, rgb);
}
