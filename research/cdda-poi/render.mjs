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
    const lines = [];
    for (let y = 0; y < place.height; y++) {
      let line = '';
      for (let x = 0; x < place.width; x++) {
        const s = squares[y * place.width + x];
        line += furnitureId(s) ? letter(s.f) : CHARS[classify(game, s)];
      }
      lines.push(line.trimEnd());
    }
    while (lines.length && !lines.at(-1)) lines.pop();
    // A level with only open sky says nothing.
    if (lines.some((l) => l)) out.push(`--- level z=${z} ---`, ...lines, '');
  }
  out.push('# wall  + door  " window  . indoor floor  , ground  : paved  _ roof  = fence  * plant  ~ water');
  out.push('% rock  < up  > down  X stairs both ways');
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
export const SPAWN_COLOURS = { monster: [255, 0, 0], vehicle: [255, 0, 255], npc: [255, 255, 255], trap: [255, 120, 0] };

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

/** One PNG plan of a level. Furniture is an inset square coloured by use; spawns are dots. */
export function pngPlan(game, place, z, file, { scale = 8, spawns = false } = {}) {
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
      fill(x * scale, y * scale, scale, COLOURS[classify(game, s)]);
      if (furnitureId(s)) fill(x * scale, y * scale, scale, USE_COLOURS[furnitureUse(game, s.f)], Math.floor(scale / 5));
      if (spawns) {
        const mark = s?.spawns?.find((sp) => SPAWN_COLOURS[sp.kind]);
        if (mark) fill(x * scale, y * scale, scale, SPAWN_COLOURS[mark.kind], Math.floor(scale / 3));
      }
    }
  }
  writePng(file, w, h, rgb);
}
