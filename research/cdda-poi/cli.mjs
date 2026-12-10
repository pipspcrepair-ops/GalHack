// Inspector for Cataclysm: Dark Days Ahead places. See README.md beside this file.
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { parseArgs } from 'node:util';
import { loadGame, listPois, categoryOf, OMT } from './data.mjs';
import { openPlace } from './mapgen.mjs';
import { analyse } from './analyse.mjs';
import { textMap, pngPlan } from './render.mjs';
import { serve } from './server.mjs';
import { spawn } from 'node:child_process';

const HELP = `Cataclysm: DDA place inspector (read only)

  node research/cdda-poi/cli.mjs view [id]          the viewer in your browser, with a Randomise button
  node research/cdda-poi/cli.mjs list [text]        places: id, kind, category, size in map tiles, levels
  node research/cdda-poi/cli.mjs show <id>          text map per level, rooms, furniture, spawns
  node research/cdda-poi/cli.mjs render <id>        a PNG floor plan per level
  node research/cdda-poi/cli.mjs stats [text]       figures for every place (CSV) and medians per category

<id> is a place from "list", an overmap terrain id, or nest:<id> for one nested room piece.

  --game <dir>     Cataclysm source or install folder (or set CDDA_DIR)
  --mods a,b       also load these folders of data/mods
  --seed N         which roll of the random parts (default 1)
  --variant N      take the Nth layout wherever a tile has several
  --z 0,1,-1       only these levels
  --category c     list/stats: only this category
  --scale N        render: pixels per square (default 8)
  --spawns         render: mark monsters (red), vehicles (magenta), NPCs (white), traps (orange)
  --port N         view: port on this machine (default 8765)
  --open           view: open the browser too
  --out <dir>      render/stats: output folder (default .tools-local/cdda in the repo, which git ignores)`;

const repo = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
// The data committed beside the tool (see game/NOTICE.md).
const DEFAULT_GAME = fileURLToPath(new URL('./game', import.meta.url));

const { values: opt, positionals } = parseArgs({
  allowPositionals: true,
  // "--z -1" reads -1 as an option unless it is written --z=-1, so join them first.
  args: process.argv.slice(2).reduce((out, a) => {
    if (out.at(-1) === '--z') out[out.length - 1] = `--z=${a}`;
    else out.push(a);
    return out;
  }, []),
  options: {
    game: { type: 'string' }, mods: { type: 'string' }, seed: { type: 'string' }, variant: { type: 'string' },
    z: { type: 'string' }, category: { type: 'string' }, scale: { type: 'string' }, spawns: { type: 'boolean' },
    out: { type: 'string' }, help: { type: 'boolean', short: 'h' }, port: { type: 'string' }, open: { type: 'boolean' },
  },
});
const [command, target] = positionals;

const pct = (v) => `${Math.round(v * 100)}%`;
const top = (map, n = 12) => [...map].sort((a, b) => b[1] - a[1]).slice(0, n).map(([k, v]) => `${k} ${v}`).join(', ') || 'none';
const safeName = (s) => s.replace(/[^a-z0-9_-]+/gi, '_');

function main() {
  if (!command || opt.help) return console.log(HELP);
  const game = loadGame(opt.game ?? process.env.CDDA_DIR ?? DEFAULT_GAME, opt.mods?.split(',') ?? []);
  const outDir = path.resolve(opt.out ?? path.join(repo, '.tools-local', 'cdda'));
  const options = {
    seed: Number(opt.seed ?? 1),
    variant: opt.variant === undefined ? undefined : Number(opt.variant),
  };
  const matching = () => listPois(game).filter((p) =>
    (!target || p.id.toLowerCase().includes(target.toLowerCase())) && (!opt.category || p.category.startsWith(opt.category)));

  const open = (id) => {
    if (!id) throw new Error('Which place? Try "list".');
    const place = openPlace(game, id, options);
    if (place) return place;
    const near = listPois(game).filter((p) => p.id.toLowerCase().includes(id.toLowerCase())).map((p) => p.id);
    throw new Error(`No place or overmap terrain called ${id}.${near.length ? ` Close: ${near.slice(0, 15).join(', ')}` : ''}`);
  };
  const wantedLevels = () => opt.z?.split(',').map(Number);

  if (command === 'view') {
    serve(game, {
      port: Number(opt.port ?? 8765),
      onReady: (url) => {
        const page = target ? `${url}/#${encodeURIComponent(target)}/${options.seed}` : url;
        console.log(`Viewer at ${page}\nCtrl+C to stop.`);
        if (opt.open) {
          const [cmd, args] = process.platform === 'win32' ? ['explorer', [page]] : [process.platform === 'darwin' ? 'open' : 'xdg-open', [page]];
          spawn(cmd, args, { detached: true, stdio: 'ignore' }).unref();
        }
      },
    });
  } else if (command === 'list') {
    const pois = matching();
    for (const p of pois) {
      const size = p.kind === 'mutable' ? 'grown' : `${p.w}x${p.h}`;
      const levels = p.kind === 'mutable' ? '' : `z ${p.zMin}..${p.zMax}`;
      console.log(`${p.id.padEnd(44)} ${p.kind.padEnd(8)} ${p.category.padEnd(24)} ${size.padEnd(7)} ${levels}`);
    }
    console.log(`\n${pois.length} places. A map tile is ${OMT} x ${OMT} squares.`);
  } else if (command === 'show') {
    const place = open(target);
    const a = analyse(game, place);
    const variants = place.tiles.filter((t) => t.variants > 1).map((t) => `${t.oter} ${t.variant}/${t.variants - 1}`);
    console.log(`${target}  (${target.startsWith('nest:') ? 'nest' : categoryOf(game, target)}), seed ${place.seed}`);
    console.log(`source: ${[...new Set(place.tiles.map((t) => t.file).filter(Boolean))].join(', ') || 'no JSON mapgen'}`);
    if (variants.length) console.log(`layouts picked (--variant N to choose): ${variants.join(', ')}`);
    console.log('');
    console.log(textMap(game, place, wantedLevels()));
    console.log(`
built ${a.footprintW} x ${a.footprintH} squares, ${a.levels} levels (z ${a.zMin}..${a.zMax}), floor ${a.floorArea}, below ground ${pct(a.belowShare)}
rooms ${a.rooms}: area p10 ${a.roomP10} / median ${a.roomMedian} / p90 ${a.roomP90}, plan median ${a.roomLong} x ${a.roomShort}, halls over 100: ${a.halls}
corridor ${pct(a.corridorShare)} of floor, doors ${a.doors}, ways in ${a.entrances} (${a.groundEntrances} at ground), windows ${a.windows}, stairs up ${a.stairs}
room kinds: ${top(a.kinds)}
walls: ${top(a.walls)}
furniture: ${top(a.furniture, 20)}
loot (item groups): ${top(new Map([...(a.spawns.get('items') ?? []), ...(a.spawns.get('item') ?? [])]), 20)}
monsters: ${top(a.spawns.get('monster') ?? new Map())}
vehicles: ${top(a.spawns.get('vehicle') ?? new Map())}
nested pieces: ${top(place.nestsUsed, 20)}`);
    if (place.problems.length) console.log(`not modelled: ${place.problems.join('; ')}`);
  } else if (command === 'render') {
    const place = open(target);
    fs.mkdirSync(outDir, { recursive: true });
    const wanted = wantedLevels();
    for (const z of [...place.levels.keys()].sort((a, b) => a - b)) {
      if (wanted && !wanted.includes(z)) continue;
      if (!place.levels.get(z).some((s) => s && s.t !== 't_open_air')) continue;
      const file = path.join(outDir, `${safeName(target)}_z${z}.png`);
      pngPlan(game, place, z, file, { scale: Number(opt.scale ?? 8), spawns: opt.spawns });
      console.log(file);
    }
    if (place.problems.length) console.log(`not modelled: ${place.problems.join('; ')}`);
  } else if (command === 'stats') {
    stats(game, matching(), options, outDir);
  } else {
    console.log(HELP);
    process.exitCode = 1;
  }
}

const COLUMNS = [
  'id', 'kind', 'category', 'footprintW', 'footprintH', 'levels', 'zMin', 'zMax', 'floorArea', 'belowShare', 'rooms',
  'roomP10', 'roomMedian', 'roomP90', 'roomLong', 'roomShort', 'halls', 'corridorShare', 'doors', 'entrances',
  'groundEntrances', 'windows', 'stairs', 'lootSpots', 'monsterSpots', 'vehicleSpots',
];

function stats(game, pois, options, outDir) {
  const rows = [];
  const failed = [];
  const kinds = new Map();
  for (const p of pois) {
    try {
      const a = analyse(game, openPlace(game, p.id, options));
      rows.push({ ...a, id: p.id, kind: p.kind, category: p.category });
      const shares = kinds.get(p.category) ?? kinds.set(p.category, new Map()).get(p.category);
      for (const [k, n] of a.kinds) shares.set(k, (shares.get(k) ?? 0) + n);
    } catch (err) {
      failed.push(`${p.id}: ${err.message}`);
    }
  }
  fs.mkdirSync(outDir, { recursive: true });
  const file = path.join(outDir, 'cdda-stats.csv');
  const cell = (v) => (typeof v === 'number' && !Number.isInteger(v) ? v.toFixed(3) : v);
  fs.writeFileSync(file, [COLUMNS.join(','), ...rows.map((r) => COLUMNS.map((c) => cell(r[c])).join(','))].join('\n') + '\n');

  // Medians per category, over places that have at least one room.
  const median = (list) => [...list].sort((a, b) => a - b)[Math.floor(list.length / 2)];
  const table = ['| Category | n | Built (squares) | Floor | Levels | Below | Rooms | Room median | Corridor | Ways in | Room kinds |',
    '|---|---|---|---|---|---|---|---|---|---|---|'];
  for (const category of [...new Set(rows.map((r) => r.category))].sort()) {
    const set = rows.filter((r) => r.category === category && r.rooms);
    if (!set.length) continue;
    const m = (key) => median(set.map((r) => r[key]));
    const mean = (key) => set.reduce((n, r) => n + r[key], 0) / set.length;
    const shares = kinds.get(category);
    const all = [...shares.values()].reduce((a, b) => a + b, 0);
    const mix = [...shares].sort((a, b) => b[1] - a[1]).slice(0, 5).map(([k, n]) => `${k} ${pct(n / all)}`).join(', ');
    table.push(`| ${category} | ${set.length} | ${m('footprintW')} x ${m('footprintH')} | ${m('floorArea')} | ${m('levels')} | ${pct(mean('belowShare'))} | ${m('rooms')} | ${m('roomMedian')} | ${pct(mean('corridorShare'))} | ${m('entrances')} | ${mix} |`);
  }
  const summary = path.join(outDir, 'cdda-summary.md');
  fs.writeFileSync(summary, `Cataclysm: DDA places, medians per category (seed ${options.seed}).\n\n${table.join('\n')}\n`);
  console.log(table.join('\n'));
  console.log(`\n${rows.length} places -> ${file}\nsummary -> ${summary}`);
  if (failed.length) console.log(`\n${failed.length} failed:\n${failed.slice(0, 20).join('\n')}`);
}

try {
  main();
} catch (err) {
  console.error(err.message);
  if (process.env.CDDA_DEBUG) console.error(err.stack);
  process.exitCode = 1;
}
