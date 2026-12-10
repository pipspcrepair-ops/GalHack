// The local viewer: serves viewer.html and builds places on request. Listens on this machine only.
import http from 'node:http';
import fs from 'node:fs';
import zlib from 'node:zlib';
import { fileURLToPath } from 'node:url';
import { listPois, categoryOf, isPieced, OMT } from './data.mjs';
import { openPlace } from './mapgen.mjs';
import { analyse, classify, furnitureId, furnitureUse } from './analyse.mjs';
import { COLOURS, USE_COLOURS, SPAWN_COLOURS, LOOT_COLOUR, VEHICLE_COLOURS, lookOf, hasLoot } from './render.mjs';

const PAGE = fileURLToPath(new URL('./viewer.html', import.meta.url));
const nameOf = (def, id) => def?.name?.str ?? def?.name?.str_sp ?? (typeof def?.name === 'string' ? def.name : id);

/** The squares of a built place as indexes into one list of the distinct kinds of square. */
function encode(game, place) {
  const kinds = [{ cls: 'none' }];
  const index = new Map();
  const levels = new Map();
  for (const [z, squares] of place.levels) {
    if (!squares.some((s) => s && s.t !== 't_open_air')) continue;
    const cells = new Uint32Array(squares.length);
    squares.forEach((s, i) => {
      if (!s) return;
      const spawns = s.spawns ? [...new Set(s.spawns.map((sp) => `${sp.kind}: ${sp.id}`))].sort() : [];
      const key = `${s.t}|${s.f}|${spawns.join(';')}|${hasLoot(s)}`;
      let n = index.get(key);
      if (n === undefined) {
        n = kinds.length;
        const f = furnitureId(s);
        const cls = classify(game, s);
        kinds.push({
          cls,
          ...lookOf(game, s, cls),
          loot: hasLoot(s),
          t: s.t,
          tName: s.t && nameOf(game.terrain.get(s.t), s.t),
          f,
          fName: f && nameOf(game.furniture.get(f), f),
          use: f && furnitureUse(game, f),
          spawns,
          mark: s.spawns?.find((sp) => SPAWN_COLOURS[sp.kind])?.kind,
        });
        index.set(key, n);
      }
      cells[i] = n;
    });
    levels.set(z, cells);
  }
  return { kinds, levels };
}

/** Does this place come out differently from one roll to the next? Only asked of places not pieced at random. */
function varies(game, id) {
  const print = (seed) => {
    const p = openPlace(game, id, { seed });
    const parked = p.vehicles.map((v) => `${v.id}@${v.cells[0].x},${v.cells[0].y}`).join();
    return [...p.levels].map(([z, sq]) => `${z}:${sq.map((s) => (s ? `${s.t},${s.f}` : '')).join()}`).join() + parked;
  };
  const first = print(1);
  return [2, 3, 4].some((seed) => print(seed) !== first);
}

/** One game's places, built on request. */
function library(game) {
  let places;
  const built = new Map(); // "id|seed|variant" -> result, the last few only
  const random = new Map(); // id -> whether Randomise does anything

  const open = (id, seed, variant) => {
    const key = `${id}|${seed}|${variant ?? ''}`;
    if (built.has(key)) return built.get(key);
    const place = openPlace(game, id, { seed, variant });
    if (!place) throw new Error(`No place called ${id}`);
    const { kinds, levels } = encode(game, place);
    const a = analyse(game, place);
    const special = game.specials.get(id);
    if (!random.has(id)) random.set(id, (!!special && isPieced(game, special)) || varies(game, id));
    const named = (map) => [...map].sort((x, y) => y[1] - x[1]).slice(0, 15);
    const result = {
      levels,
      meta: {
        id,
        seed,
        category: categoryOf(game, id),
        grown: special?.subtype === 'mutable',
        random: random.get(id),
        width: place.width,
        height: place.height,
        tileSize: OMT,
        origin: place.origin ?? [0, 0],
        zs: [...levels.keys()].sort((x, y) => x - y),
        kinds,
        tiles: place.tiles.map((t) => ({ x: t.x, y: t.y, z: t.z, oter: t.oter, variant: t.variant, variants: t.variants })),
        sources: [...new Set(place.tiles.map((t) => t.file).filter(Boolean))],
        problems: place.problems,
        vehicles: place.vehicles.map((v) => ({
          id: v.id, name: v.name, z: v.z, cells: v.cells.map((c) => [c.x, c.y, c.kind, c.parts.join(', ')]),
        })),
        connections: place.connections.map((c) => ({ x: c.point[0], y: c.point[1], z: c.point[2], id: c.id })),
        around: place.around,
        nests: named(place.nestsUsed),
        stats: {
          'Built (squares)': `${a.footprintW} x ${a.footprintH}`,
          Levels: `${a.levels} (z ${a.zMin} to ${a.zMax})`,
          'Floor area': a.floorArea,
          'Below ground': `${Math.round(a.belowShare * 100)}%`,
          Rooms: a.rooms,
          'Room area p10 / median / p90': `${a.roomP10} / ${a.roomMedian} / ${a.roomP90}`,
          'Corridor share': `${Math.round(a.corridorShare * 100)}%`,
          'Doors / ways in': `${a.doors} / ${a.entrances}`,
          Windows: a.windows,
          'Stairs up': a.stairs,
          'Loot spots': a.lootSpots,
          'Monster spots': a.monsterSpots,
        },
        roomKinds: named(a.kinds),
        loot: named(new Map([...(a.spawns.get('items') ?? []), ...(a.spawns.get('item') ?? [])])),
        monsters: named(a.spawns.get('monster') ?? new Map()),
      },
    };
    built.set(key, result);
    if (built.size > 4) built.delete(built.keys().next().value);
    return result;
  };

  const list = () => (places ??= listPois(game).map(({ id, kind, category, w, h, pieced }) => ({ id, kind, category, w, h, pieced })));
  return { open, list };
}

/** `sources` is [{ key, title, load }]; `current` is the one loaded at the start. */
export function serve(sources, { port = 8765, current = sources[0].key, onReady } = {}) {
  const loaded = new Map();
  const use = (wanted) => {
    const source = sources.find((x) => x.key === wanted) ?? sources.find((x) => x.key === current);
    if (!loaded.has(source.key)) loaded.set(source.key, library(source.load()));
    return { key: source.key, ...loaded.get(source.key) };
  };
  use(current); // so a missing or broken data folder shows at once

  const server = http.createServer((req, res) => {
    const send = (status, type, body) => {
      const zipped = zlib.gzipSync(body, { level: 1 });
      res.writeHead(status, { 'content-type': type, 'content-encoding': 'gzip', 'cache-control': 'no-store' });
      res.end(zipped);
    };
    const json = (value, status = 200) => send(status, 'application/json; charset=utf-8', JSON.stringify(value));
    try {
      // Refuse other host names, so no web page can reach this through a name that points here.
      if (!/^(localhost|127\.0\.0\.1)(:\d+)?$/.test(req.headers.host ?? '')) return json({ error: 'wrong host' }, 403);
      const url = new URL(req.url, 'http://localhost');
      const q = url.searchParams;
      const args = () => [q.get('id'), Number(q.get('seed') ?? 1), q.has('variant') ? Number(q.get('variant')) : undefined];
      if (url.pathname === '/') return send(200, 'text/html; charset=utf-8', fs.readFileSync(PAGE));
      if (url.pathname === '/api/places') {
        const { key, list } = use(q.get('game'));
        const games = sources.map(({ key: k, title }) => ({ key: k, title }));
        return json({
          places: list(), games, game: key, colours: COLOURS, useColours: USE_COLOURS, spawnColours: SPAWN_COLOURS,
          lootColour: LOOT_COLOUR, vehicleColours: VEHICLE_COLOURS,
        });
      }
      if (url.pathname === '/api/place') return json(use(q.get('game')).open(...args()).meta);
      if (url.pathname === '/api/level') {
        const cells = use(q.get('game')).open(...args()).levels.get(Number(q.get('z')));
        if (!cells) return json({ error: 'no such level' }, 404);
        return send(200, 'application/octet-stream', Buffer.from(cells.buffer));
      }
      return json({ error: 'not found' }, 404);
    } catch (err) {
      if (process.env.CDDA_DEBUG) console.error(err.stack);
      return json({ error: err.message }, 400);
    }
  });
  server.on('error', (err) => {
    console.error(err.code === 'EADDRINUSE'
      ? `Port ${port} is in use. If the viewer is already running, open http://localhost:${port} (or pass --port).`
      : err.message);
    process.exitCode = 1;
  });
  server.listen(port, '127.0.0.1', () => onReady?.(`http://localhost:${port}`));
  return server;
}
