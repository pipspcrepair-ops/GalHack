# Cataclysm place inspector

Reads the JSON of **Cataclysm: Dark Days Ahead** and **Cataclysm: Bright Nights** (the part it needs is in
`game/dda/` and `game/bn/`) and shows their places (overmap specials and city buildings): floor plans, text maps and
figures comparable with the 7 Days to Die and Empyrion ones. It needs Node 22 and nothing else.

**Cataclysm's content is CC BY-SA 3.0: reference only.** Take rules and numbers into GalHack, never layouts. The
data in `game/` stays under that licence (see the `NOTICE.md` in each folder) and never goes into a code branch.
Output goes to `.tools-local/cdda/` or `cdda-bn/`, which git ignores; don't commit it.

## The viewer

Double-click `view.cmd`, or:

```
node research/cdda-poi/cli.mjs view --open
```

- Pick the game at the top left; switching stays on the same place if the other game has one with that name.
- Pick a place on the left. "Pieced at random" ones are marked with a die.
- **Randomise** (or `R`) rolls it again; **Back** returns to the last roll. The note beside it says how many squares changed.
- The same place and roll number always give the same result. The address (`?game=dda#anthill/1234`) holds the game, place and roll.
- Drag to move, wheel to zoom, point at a square to see what it is. "Show map tiles" draws the 24 x 24 pieces and names them.
- **Materials and furniture** (the default) colours walls and floors by what they are made of and, zoomed in, draws
  each piece of furniture with the game's own symbol and colour; the panel lists them by name. **Room uses** colours
  furniture by what it is for.
- **Vehicles** draws the ones this roll spawned, square by square; point at one for its parts.
- **Loot** dots the furniture that can hold loot, and likely piles on the floor. Litter and the small chances spread
  over whole floors are left off; pointing at a square lists everything it can spawn.
- "Show spawns" dots monsters, vehicle spots, NPCs, traps, radiation, damage and writing.
- Dashed blue tiles are where a road or tunnel joins on. The panel also lists monster groups tied to the whole place.

It listens on this machine only. Very large places (the farms, kelp forest, stream) take several seconds to build.

## Commands

```
node research/cdda-poi/cli.mjs list police          places matching "police"
node research/cdda-poi/cli.mjs show house_01        text map, rooms, furniture, loot, monsters
node research/cdda-poi/cli.mjs show nest:<id>       one nested room piece
node research/cdda-poi/cli.mjs render police_dept   a PNG floor plan per level (--plain: room-use colours)
node research/cdda-poi/cli.mjs stats                CSV of every place and medians per category
```

`--game bn` switches to Bright Nights (the default is `dda`), `--seed N` picks the roll, `--variant N` a layout.
`--game <folder>` (or `CDDA_DIR`) points at another install. `--help` lists the rest.

`game/` holds only the base games. `--mods Aftershock,Magiclysm` therefore reads a source tree beside the repo
(`Cataclysm-DDA-0.I-1` or `Cataclysm-BN-main`).

To refresh the data from a newer Cataclysm:

```
node research/cdda-poi/bundle.mjs dda "<Dark Days Ahead folder>"
node research/cdda-poi/bundle.mjs bn "<Bright Nights folder>"
```

## What is randomised

- Several layouts for one map tile, picked by weight.
- Nested pieces: rooms, sheds, damage, graffiti.
- Parameters and palettes: wall and floor materials, which furniture a symbol stands for.
- Vehicles: whether each spot gets one, which one, and sometimes which way it faces.
- "Mutable" specials (ant hills, mines, microlabs, some farms and camps), grown piece by piece. In Bright Nights
  these include the lab basements and mine tunnels nested inside other places.

## How the figures are measured

- Dark Days Ahead flags its indoor floors. Bright Nights does not, so there a floor that takes a roof is indoors.
- A square is about 1 m. A room is connected indoor floor split by walls, doors and windows, of 6 squares or more.
- A corridor is indoor floor 1 or 2 squares wide, 4 or more long.
- A way in is a door with indoor floor on one side and outdoors on the other. A double or garage door counts once.
- Room kinds and place categories are guesses, from furniture and from ids.
- Loot, monster and vehicle-spot figures count the squares that *can* spawn something, not what will. The vehicles
  drawn are one roll's.

## What is not modelled

This is a reading of the JSON, not the game's own code.

- Terrain the game generates in code (forests, some water and roads) is filled with plain ground.
- Vehicles are drawn undamaged, and what each square of one is (wheel, door, seat) is guessed from part ids.
- Damage, burning and the game's terrain transforms are not run: squares set to take damage are only marked.
- Anything outside the place counts as open field.
- Grown places ignore what the surrounding ground would allow.
- **Bright Nights makes some maps in code, which is not run**, so those tiles show as solid rock or bare ground and
  the figures cover only the other parts. About 20 of its places are affected: 11 with Lua-made lab or slime tiles
  (the Lab, Central Lab, Ice Lab, Slime Pit and places holding a lab basement or hidden lab), the mine tunnels under
  its mines, the office tower, the Bee Hive, the Strangle Temple's lower levels and the Crater.
- Some rolls of the big farms leave a path unfinished (about one in four for Bright Nights' farm), because the
  data runs out of end pieces. The viewer says so.

## Files

| File | What it does |
|---|---|
| `data.mjs` | loads the game's JSON |
| `mapgen.mjs` | runs a place's mapgen into squares |
| `mutable.mjs` | grows the mutable specials |
| `vehicles.mjs` | vehicle shapes |
| `analyse.mjs` | rooms, corridors, ways in, spawns |
| `render.mjs` | text maps and PNG plans |
| `server.mjs`, `viewer.html` | the viewer |
| `cli.mjs` | the commands |
| `bundle.mjs`, `game/` | copies the data the tool reads; the copies |

The 7 Days to Die and Empyrion readers are not in git: the docs record them in `floorplan-refs/tools-09`, outside
the repo.
