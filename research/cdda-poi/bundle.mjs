// Refreshes game/ from a Cataclysm source tree: only the JSON object types the inspector reads, each file at its
// own path, with the game's licence. Usage: node research/cdda-poi/bundle.mjs "<Cataclysm folder>"
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const TYPES = new Set([
  'terrain', 'furniture', 'overmap_terrain', 'overmap_location', 'overmap_special', 'city_building', 'palette',
  'mapgen', 'region_settings', 'region_settings_city',
]);
const source = process.argv[2];
if (!source || !fs.existsSync(path.join(source, 'data', 'json'))) {
  console.error('Give the Cataclysm folder (the one holding data/json).');
  process.exit(1);
}
const target = fileURLToPath(new URL('./game', import.meta.url));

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
console.log(`${objects} objects in ${files} files -> ${target}`);
