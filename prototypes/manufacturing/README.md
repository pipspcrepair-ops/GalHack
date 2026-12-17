# Prototype: materials and manufacturing

Proves GalHack's manufacturing loop on top of [`shared/Items`](../../shared/Items/README.md): ore turns into refined materials, parts and components through constructor tiers whose queues plan their own sub-parts; a deconstructor breaks things back down at a stated rate; a blueprint factory builds whole ships from a bill of materials; guns keep their ammo stocked; and building costs materials in survival and nothing in creative. Everything works from one shared storage per structure, and nothing is ever lost: what storage can't take goes into a crate that never despawns.

## What it proves

- **The whole catalogue is data**, 81 items on the five-step rarity ladder, and a recipe tree runs from ore to every block in building's catalogue (and the sandbox's vessel parts), checked for paths, cycles and rarity.
- **Constructor tiers** from the carried survival constructor (half speed, basics) to the advanced one (3x, exotics), each built from what the tier below makes. Order something you lack the parts for and the constructor queues every missing part itself, in build order, one line per part, each saying which order it feeds; raw ore it can't make shows as missing, in red, with exact counts.
- **Ammo restock.** With the toggle on, the constructor keeps each gun's ammo at its threshold, in its own lowest-priority lane, from materials nobody reserved, and pauses saying exactly what it needs.
- **The deconstructor** returns 50%, carrying fractions so nothing rounds away; wreck blocks come back as whole components.
- **The blueprint factory** prices a blueprint in refined materials, refuses with the missing list, and builds it in a stated time; the Gadfly, the Sand Flea II and the Corsair 9 are on its list.
- **Survival and creative building.** Blocks are items: the multi-tool uses one block item from the base's storage per placement and gives it back when it takes the block down; with storage full it spills to a crate. A few are in stock to start; the constructor makes more. In creative everything is free: unlimited, every block, machines with no material checks, blueprints at once.

## Test it

```powershell
.\tools\test.ps1 -Project prototypes/manufacturing -Scene res://tests/ItemsTest.tscn
.\tools\test.ps1 -Project prototypes/manufacturing -Scene res://tests/ProductionTest.tscn
```

- `ItemsTest` (415 checks): blocks as items (every family a recipe, stack, mass, volume, unlock and classes; constructor tiers making the right blocks; deco pieces joining; the two drives); the catalogue keeps every design rule; no cycles (and a cycle slipped into the data is refused and named); rarity never drops along a recipe; every building block has a path from mined ore or is unique-only; unique finds are never mined; names are GalHack's own; breaking anything down returns exactly 50% of its ore value, never more; the constructor ladder builds itself; the starter vessel's price and time; the four deposit shapes (volume, depth band, determinism, richness, shape metrics); deposit rules; performance on the best of three windows.
- `ProductionTest` (195 checks): craft a block, place it in any shape, take it down; an empty source; classes; auto sub-parts through block items; sub-parts in build order; orders first come, first served; exact missing lists and resuming; tiers and CPU slow-down; cancelling refunds; replanning when storage is drained; ammo restock up to the threshold and never above, the toggle, player jobs keeping their order, never touching reserved materials, pausing with "Ammo restock paused: need 24 iron ore" and resuming, conservation; the deconstructor's rate, carry, refusals and full-storage tray; build then deconstruct never creating material; the blueprint factory's exact bill (worked out by hand), refusal with the missing list, time and leftovers; the same placement sequence in survival (consumes and refunds exactly) and creative (consumes nothing, never refuses); spilling to a crate that only goes when emptied; upgrades conserving; creative machines; planning and ticking costs.

Output from the vessel check:

```
Gadfly: 249 small blocks, 4384 kg, thrust/weight 3.5 g, flies: True
  ore:   250 Carbon ore, 44 Copper ore, 4 Ice, 338 Iron ore, 69 Silicon ore, 12 Stone  = 717 ore
  craft: 527 constructor runs, 18.9 min on a small constructor
Foothold base: 156 Carbon ore, 46 Copper ore, 1 Ice, 186 Iron ore, 3 Silicon ore = 392 ore, 21.0 min on the survival constructor
Fuel (20 energy cells): 40 ore
TOTAL first vessel from the crash: 1149 ore; gather 26 min at 45/min, craft 41 min, place 5 min
  => 46 to 72 minutes for an experienced player (the design asks for 1 to 2 hours)
```

## How it's put together

- The prototype is the tests' host now: `shared/Items` is compiled in where it lives, and so is building's `src/Structures` (the structure model). Building's data is read from `prototypes/building/data`, with the machines, guns and precursor armour from `shared/Items/data` appended, and the gyro, hover pad and landing leg from the physics sandbox's `vessel-parts.json` (`src/Game/DataPaths.cs`). Nothing is copied or changed.
- `data/blueprints` holds the workshop and the wreck, which the slice's `tests/BlueprintTest` writes and checks.
