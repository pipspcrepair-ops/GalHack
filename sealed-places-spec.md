# Sealed places generate: spec (draft for F2)

*Draft, 11 Dec 2026, for the owner's go. It changes no code or data. Choices marked "Planning's default" were set by Planning (11 Dec); the owner answered its one question on 12 Dec.*

F2's "Sealed places generate" (owner, 11 Dec: "We'll need to start making procgen sealed places soon, to put on the checklist and actually have them generate. probably a big job, though"). This spec turns place-patterns.md 1.8 (rules S1 to S6) and playtest-list.md's ENVIRONMENT VARIANTS OF PLACES (#357) into a kit, a way onto the town planner, and a forms sheet with its checks.

## What is settled (quoted, not decided here)

- **Ruins fit their world's air** (DESIGN.md 5, owner, 10 and 26 Nov): on airless, poisonous, lava and frozen worlds, settlements are sealed: "domes, sealed habitat modules, buried tunnels, airlocks and pressure doors". A breached place takes the outside air. Transport there runs mostly underground.
- **Two airs** (owner, 26 Nov): a world keeps the air its people built under (`air0`) and the air now (`air`). "Buildings follow the old air, and life and people follow today's, so a world whose air went foul keeps its open streets, with people in masks or nobody."
- **No locks** (owner, 9 and 13 Nov): every door opens by hand. Lockdown is the one exception (4 Dec).
- **Styles change the form** (owner, 16 Nov): a style is its own body plan, gated on greyed blockouts before any dressing.
- **Every town on a once-inhabited world has an underground** (owner, 9 Dec, F66). A ruin collapse may cut it in two (11 Dec).
- **No written logs, no dialogue** (owner, 7 and 26 Nov): sealed places carry only the approved sign set (pressure, airlock, hazard pictograms), never text.
- **Nothing bespoke** (owner, 7 Nov): every sealed place is rolled from parts by rule.
- **Emitters clear of foot traffic** (owner, 12 Dec; T7.42): thrusters, generators, warp drives and fold drives give off radiation while they are on, stronger and further with their size. "When we have radiation coming for those components, the POI should be aware so it knows that the procgen musn't place radiation emitting components in foot traffic areas." Every emitter sits in its own plant room, bay or on an outer face, and its reach is kept clear of foot-traffic cells: corridors, rooms people use, stairs and doors. In a sealed place the generators sit in the plant module, never on the plaza or a link tunnel.

## What already exists to build on

- **World layers already hold the sealed building cultures**, all switched off today (world-layers.md 4.2, "Building culture"; poi-generator `data/world-layers.txt`):
  - `build pressure_dome`: pressure domes and tubes, kit `colonydome`, `is sealed mid`, places `habitat_dome` and `greenhouse_dome`.
  - `build sealed_module`: sealed modules and airlocks, kit `colonydome`, `is sealed mid`, tag `airlock_rooms`.
  - `build buried_warren`: buried tunnels and shop streets, kit `mine`, `is sealed`, places `undercity_district` and `fan_tower`.
  - `infra tube_links`: sealed tubes and rover routes, `net tube`, `is sealed mid`.
  
  The layer model says "`is open` means built under open sky, so it needs breathable original air; `is sealed` is the pressurised family". **F2 switches these values on.** It adds no new layer.
- **The `colonydome` kit** (`data/kits/colonydome.kit`), a palette the architect re-skins programs with, used today by the vertical farm and agri-complex.
- **Low tech needs breathable original air**: `pre L` requires `air0=open,thin`. So a sealed settlement is always mid or high tech, or a buried warren. That needs no new rule.
- **The one town planner** (test-build 7fdfce59):
  - `RegionPlan` (poi-generator Gen/Regions.cs) plans a world's towns and hamlets from its roll.
  - `InfraNetwork.TownGrid` lays each one's `StreetGrid`: a main street of 110 m blocks, 3 a side in a town and 1 in a hamlet, with side streets and a back street.
  - `CityPlan` lays a city on an 84 m grid.
  - F66 gives every grid its `UnderTown`, which `Underworld` serves.
- **Air volumes** come from T4.4, so F2's air proof waits on it. The forms sheet doesn't.

## 1. Where a place is sealed

One rule, read from the world's two airs through the one breathing rule that T2.13 gives the world build, never a second definition:

- **A place is built sealed when the air it was built under can't be breathed outside**: `air0` is `foul` or `none`, or the world's heat or cold is past what a body breathes in (DESIGN.md 12, "Extreme heat and cold"). That covers airless, poisonous, lava and frozen worlds without naming them.
- **Its state follows today's air.** A sealed place standing on a world whose air is still bad keeps its seal or is breached by its ruin roll. An open town on a world whose air went bad stays open.
- **Who lives on a world whose air went bad is rolled per world**, each of three equally likely (owner, 12 Dec: "All of those options are equally valid"):
  - survivors built new sealed settlements from the kit, beside the open ruins;
  - survivors live masked in the open ruins;
  - nobody lives there.

  The roll is the world's, so every town on it has the same answer.
- **Thin air (`air0=thin`) builds open**, since people breathe it, short of breath. The breathing rule decides, not the word "thin".

## 2. The sealed kit

Every part is a 1 m block build from the place grid, sized to place-patterns.md's floors (P1 storeys, P3 corridors, G1 to G5). Real habitats and Empyrion give the proportions (1.8). What a body uses stays true size: doors 2×2 m, headroom 4 m minimum in high tech (G1). Rooms are furnished from T7.40's living list, meeting its "What each room needs" in the builders' style; showers (2×3×2) and bunks stacked three high fit the 4 m headroom.

| Part | Footprint | Height and levels | What it is | From |
|---|---|---|---|---|
| **Pod** | round or octagonal, 14 to 24 m across | 1 to 3 storeys, 4 to 6 m floor to floor | quarters, a clinic, a store, a workshop: one program's rooms round a core stair | Empyrion's habitation pods |
| **Module** | 8 × 20 to 30 m, rectangular or a cylinder 8 m across laid on its side | 1 to 2 storeys of 4 m (a cylinder: one 4 m deck with services under it) | a line of rooms off one corridor, joined end to end | Antarctic station modules (24 × 7 m), undersea and orbital hulls |
| **Dome** | 30 to 100 m across | 0.4 to 0.5 of its span high | a plaza (the cluster's middle), a greenhouse, a hall, a hangar | real domes and Empyrion's dome halls (30 to 35 m) |
| **Tube** | 2 to 4 m clear width, 4 m clear height | one level | joins pods, modules and domes within a cluster (S3) | real link tubes (about 4 m) |
| **Lock** | a lobby of 3 × 3 m clear (people) or one vehicle long (rovers) | one storey | two doors in series at every way in from outside (S2): 2×2 m people doors, 4 to 10 m shutters for vehicles | real locks (2 × 2 to 3 × 3 m) |
| **Head-house** | 5 × 5 to 8 × 8 m | one storey over a shaft or ramp | the lock on the surface over a buried place (S5): a stair, a lift or a 1:3 vehicle ramp down | Empyrion's bunker huts (4 × 4 to 5 × 4 m) |
| **Buried hall** | as an open building of its program | levels 5 to 7 m apart | the rooms of a place laid below ground (S5) | Empyrion's buried levels |
| **Arcology, biosphere** (cities only) | arcology 60 to 200 m tall; biosphere: a habitat block with biome pods 10 to 30 m high round it, up to about 1.3 ha under cover | as S6 | city pieces (S6) | 1.8 |

**Closing it up (S1):** about 60% of an open place's windows on airless worlds and a third on poisonous ones, fewer doors, and walls 1.5 times as heavy on poisonous worlds. Windows are panes in the hull. Every window can shut (T2, high tech).

**Ways in and out (S2):**
- every way in from outside is a lock;
- every pod and module has a second way out: a second lock, or a tube to a neighbour with its own lock;
- every lock's outer door carries a force field like any outer hull door (DESIGN.md 12), which holds the air while it stands open. The second door is the backup when power fails or the field is ruined (Planning's default 2);
- every door, lock doors included, opens by hand.

**Rooms inside** come from the program the place already has (programs.txt, rooms.txt). The kit changes the shell and the joins, never the room library. A sealed clinic is a clinic program laid in pods and modules.

## 3. How a settlement is laid out: the one planner (S6)

No second planner. The sealed form is the same plan, built sealed:

1. `RegionPlan` plans the world's towns and hamlets from its roll, as on any world. A sealed world's towns are the same in number, size and place as an open world's with the same roll.
2. `InfraNetwork.TownGrid` (or `CityPlan`) lays the same street grid. On a sealed world the streets aren't open roads:
   - **between clusters**, the town's main, side and back streets are buried streets in the town's `UnderTown`, the network F66 already plans under every grid (S6: "tiles join by buried streets and tunnels along the open plan's roads");
   - **on the surface**, where an open town has a road, a sealed town has `tube_links`' tube or rover track (its `net tube`).
3. Each block's lots hold a **cluster** where an open town holds buildings: 3 to 7 pods, modules or domes, round a plaza dome or along a spine module, joined by tubes (S3). A lot's place kinds and sizes are the ones the open plan rolled (S1: "the same place kinds and sizes as an open one on its tech level").
4. Where a buried street comes up to the surface, a **lock** stands there, in a head-house or in the cluster's plaza dome.
5. **Pressure domes or sealed modules?** That's the building culture the world rolled (`pressure_dome`, `sealed_module`, `buried_warren`). Each is its own body plan, the domes-and-tubes look and the modules-and-locks look, never one base with parts swapped:
   - `pressure_dome`: clusters round a plaza dome;
   - `sealed_module`: modules in lines off a spine, with locks at every end;
   - `buried_warren`: most of it below ground (S5), head-houses and fan towers on the surface, shop streets in the buried levels.

**Scales (S6, place-patterns.md M2):**

| Scale | Grid (the planner's) | Sealed form |
|---|---|---|
| Outpost | none (one place) | one walled block, a line of modules, or one cluster: 20 to 65 m |
| Hamlet | 1 block a side | 2 to 6 clusters on one buried main street |
| Town | 3 blocks a side, 0.5 to 0.8 km | 7 to 15 clusters round one larger plaza dome |
| City | `CityPlan`'s grid, up to 1.2 km | clusters on every block, plus city pieces: an arcology, a biosphere, or districts mostly buried under head-houses and domes |

Sealed towns follow the planner's blocks, 110 m in towns and 84 m in cities, so there is one plan. S6's "150 m street tiles" gives way (Planning's default 1).

**Single places** (a depot, a lab, a mine on a sealed world) are one cluster or a buried place under a head-house, by the same rule.

## 4. Ruin and breach

- A sealed place takes the same states as any place (active, abandoned, infested, ruined; DESIGN.md 5).
- Ruin shows on the seal: a breached panel, a cracked or fallen dome, a blown lock, a tube sheared through. A breached part is open to the world's air. Its locks and doors in series are what keep the rest sealed (S4; space-pois.md's pressure-door states: open, shut, shut with people behind, welded).
- Vacuum rule (space-pois.md): nothing that breathes roams a breached part or the airless surface. People there are suited, machines work anywhere.
- A collapse can cut a town's buried streets in two, as on any world (owner, 11 Dec).

## 5. The forms sheet ("Styles change the form")

To the owner before any dressing:
- **What it shows:** greyed blockouts (one grey material, no livery, no props, no people) of:
  - every scale: outpost, hamlet, town, city;
  - each of the three sealed building cultures;
  - two single places (a depot and a lab).
- **Rolls:** five rolls of each, over fresh seeds.
- **Views:** three for each roll:
  - a plan from above, the buried streets drawn in a second grey;
  - a three-quarter view from outside, framed on the place;
  - a cut through one cluster, showing the buried levels and a lock.
- **Worlds:** each row is on a different world kind whose old air is unbreathable, taken from those the test rotation can roll. No row repeats a seed or a world kind (owner, 6 Dec).

**Checks over the sheet's rolls, fresh seeds each run:**
1. Every place built under unbreathable old air is built from the sealed kit. No open building stands among them.
2. Every way in from outside is a lock: two doors in series with a lobby. Every door opens by hand.
3. Every pod and module reaches a second way out.
4. Every part of a settlement is joined to the rest by tubes or buried streets. No two parts have open ground between them as the only way across (S3).
5. Clear widths and heights meet G1, G4 and G5: tubes 2 to 4 m wide, 4 m clear height, doors 2×2 m.
6. Windows per block fall in the band: about 60% of the same seed's open form on airless worlds, about a third on poisonous ones.
7. The same roll on an open world and a sealed one plans the same towns, grids and place kinds, with only the build different (one planner).
8. No two rolls of a kind are alike (PoiTest Fresh).
9. No text in any place: signs from the approved set only.
10. The redo standard's R7: no pop-in, layout cost on new-world load as the open form's.
11. On worlds whose air went bad, all three outcomes come up, each about a third of the rolls, and every town on one world has the same one.
12. No foot-traffic cell lies inside a running emitter's reach (T7.42's layout check).

**Air checks, once T4.4's air volumes exist** (F2's own proof):
- every room of a sealed place is a closed volume holding air, with the outside at vacuum;
- a breached module loses its air and its neighbours keep theirs;
- a quiet town on a fresh vacuum world runs 15 minutes with no air deaths.

## Planning's defaults

Planning set these (11 Dec); they aren't put to the owner.

1. **Block size:** sealed settlements follow the planner's blocks (110 m for towns, 84 m for cities), one plan. S6's 150 m figure gives way.
2. **Lock doors:** a lock's outer door carries a force field like any outer hull door. The second door is the backup when power fails.
3. **Sea-floor domes:** `build undersea_domes` stays out of F2 until ocean worlds are in the test rotation (decisions.md, "Later: More world kinds").

## Settled by the owner

1. **Survivors on worlds whose air went bad** (owner, 12 Dec): "All of those options are equally valid." Section 1 rolls it per world: sealed settlements beside the ruins, masked survivors in the open ruins, or nobody, each equally likely.
