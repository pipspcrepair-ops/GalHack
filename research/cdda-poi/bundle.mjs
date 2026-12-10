// Refreshes game/dda or game/bn from a Cataclysm source tree: only the JSON object types the inspector reads, each
// file at its own path, with the game's licence and a notice.
// Usage: node research/cdda-poi/bundle.mjs <dda|bn> "<Cataclysm folder>"
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const TYPES = new Set([
  'terrain', 'furniture', 'overmap_terrain', 'overmap_location', 'overmap_special', 'city_building', 'palette',
  'mapgen', 'region_settings', 'region_settings_city', 'vehicle', 'vehicle_group',
]);
const GAMES = {
  dda: ['Cataclysm: Dark Days Ahead', 'https://github.com/CleverRaven/Cataclysm-DDA'],
  bn: ['Cataclysm: Bright Nights', 'https://github.com/cataclysmbn/Cataclysm-BN'],
};
const [name, source] = process.argv.slice(2);
if (!Object.hasOwn(GAMES, name ?? '') || !source || !fs.existsSync(path.join(source, 'data', 'json'))) {
  console.error('Give the game (dda or bn) and its folder (the one holding data/json).');
  process.exit(1);
}
const target = fileURLToPath(new URL(`./game/${name}`, import.meta.url));

function walk(dir, out = []) {
  for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
    const p = path.join(dir, e.name);
    if (e.isDirectory()) walk(p, out);
    else if (p.endsWith('.json')) out.push(p);
  }
  return out;
}

fs.rmSync(path.join(target, 'data'), { recursive: true, force: true });
let files = 0;
let objects = 0;
for (const file of walk(path.join(source, 'data', 'json'))) {
  const kept = [].concat(JSON.parse(fs.readFileSync(file, 'utf8'))).filter((o) => TYPES.has(o.type));
  if (!kept.length) continue;
  const out = path.join(target, path.relative(source, file));
  fs.mkdirSync(path.dirname(out), { recursive: true });
  fs.writeFileSync(out, `${JSON.stringify(kept, null, 1)}\n`);
  files++;
  objects += kept.length;
}
fs.copyFileSync(path.join(source, 'LICENSE.txt'), path.join(target, 'LICENSE.txt'));

const [title, url] = GAMES[name];
fs.writeFileSync(path.join(target, 'NOTICE.md'), `# ${title} data

The files under \`data/\` come from ${title}, by its contributors:
${url}

Licence: Creative Commons Attribution-ShareAlike 3.0 Unported,
https://creativecommons.org/licenses/by-sa/3.0/ (the game's own \`LICENSE.txt\` is beside this file).

Changes: each file keeps only the object types the inspector reads (terrain, furniture, overmap, palette, mapgen,
region settings and vehicles), rewritten with new indentation. Made by \`../../bundle.mjs\`.

Reference only: GalHack takes rules and numbers from it, never its content.
`);
console.log(`${objects} objects in ${files} files -> ${target}`);
