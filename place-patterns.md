# Place patterns: rules and ranges for generated places

GalHack's own rules for its place generator (`prototypes/poi-generator`). Sections 1 to 7 were drawn from measurements of two reference games' hand-made places, Empyrion (blueprints, playfield placement rules) and 7 Days to Die (prefabs, sleeper volumes, world placement), with a Cataclysm cross-check. Sections 8 to 11 extend them from all 19 lessons files in the floor-plan reference folder: the real plans (01 to 07), the Empyrion ship and 7 Days to Die prefab passes (09, 10), the layout digest (12), and the maps studies of Kingdom Come, Project Zomboid, SpaceEngine, Underrail, Dwarf Fortress and RimWorld (13 to 19), plus the Cataclysm mapgen notes. Owner rulings in decisions.md win over any lesson (section 10). We took their **numbers and habits**, never their layouts. Nothing from any source is copied here: no files, names of their content, tables or plans. File names are cited so a reader can check a figure.

**Who this is for**
- The places agent (`proto/places`), for generator ranges and checks.
- The spawns agent, for encounter placement (section 2).
- Later agents building low-tech, high-tech and space places.

**Units.** GalHack is one 1 m cell; a storey is 4 m (slab plus 3 m headroom); the standard door is 2 x 2 m. 7 Days to Die is 1 block = 1 m (checked in the floor-plan notes). Empyrion's large blocks are 2 m and small blocks 0.5 m; every Empyrion figure below is already in metres. **Their sizes are the floor, never the cap:** ours may be bigger.

**Method, in one paragraph.** Scripts (kept outside the repo, in the floor-plan reference folder's tools and a scratch folder) read every 7 Days to Die POI prefab's settings (`Data/Prefabs/POIs/*.xml`, 1,105 POIs, 887 with sleeper volumes) and block grid (`*.tts`, `*.blocks.nim`), every Empyrion blueprint that is a place, not a player ship (`Content/Prefabs/*.epb`, 2,091 read: 1,097 planet bases, 358 space bases, 103 ruins and junk, 55 wrecks, 406 capital vessels), and every Empyrion playfield's placement rules (`Content/Playfields/*/playfield_static.yaml`, `space_dynamic.yaml`; 108 planets and moons parsed). Pockets of air were found by flood fill, so a "closet" is a sealed air pocket of 12 m³ or less and a "ceiling cavity" is a pocket at most 2 m tall with a room directly under its floor.

Sections: [1 Per place category](#1-per-place-category) · [2 Encounters](#2-encounters) · [3 Tech level](#3-tech-level) · [4 Map layout](#4-map-layout) · [5 Space](#5-space) · [6 Generator checklist](#6-generator-checklist) · [7 Redo standard](#7-the-standard-a-redone-place-must-pass) · [8 Rules from all the lessons](#8-rules-from-all-the-lessons) · [9 Disagreements](#9-disagreements-side-by-side) · [10 Dropped by owner rulings](#10-dropped-by-owner-rulings) · [11 For the owner](#11-for-the-owner)

---

## 1. Per place category

**How rooms were measured.** A walkable cell is open space with at least 2 m of headroom over a structural floor, and a roof somewhere within 10 m above it. Each storey's walkable cells are split into rooms by walls and closed doors. Closets (4 m² or less), ceiling cavities (2 m or less tall with a room under them) and every encounter pocket from section 2.8 are **left out** of these figures. A room counts from 6 m² (7 Days to Die) or 8 m² (Empyrion, 2 m cells). A corridor is a space whose clear width is one cell (1 to 2 m in 7 Days to Die; one 2 m large block in Empyrion) and at least 4 m long. 7 Days to Die figures come from 1,105 POIs (`Data/Prefabs/POIs`) and Empyrion figures from 1,837 place blueprints on the large grid (`Content/Prefabs`). A room's kind was guessed from its furniture, so the room-kind shares are rough. Lot size in 7 Days to Die is the whole plot (yard, drive, street edge), not the building.

### 1.1 What every category shares

| Measure | 7 Days to Die (low tech) | Empyrion (high tech) | GalHack now |
|---|---|---|---|
| Room floor area | p10 12, median 23, p90 110 to 410 m² | p10 36, median 88, p90 320 to 440 m² | rooms by recursive splits |
| Room plan | median 7 x 5 m (p90 about 20 x 13) | narrowest span median 6 m (p90 10 m) | |
| Clear headroom | median 3 to 4 m (p10 2, p90 5 to 8) | median 4 m, from 2 m in wrecks and huts to 8 m in halls | 3 m |
| Floor to floor | **5 m in most buildings** (45 to 69% of columns), 6 m in offices, industry and military (25 to 33%), 4 m in 10 to 20% | 6 m (2 m slab plus 4 m) | 4 m |
| Corridor clear width | 1 to 2 m | 2 to 4 m (one or two large blocks; ship and base interiors median 4 m) | 2 m |
| Corridor run between turns | median 6 m (p90 10 to 16 m) | | |
| Corridor share of floor | 10% (hospital) to 28% (settlement); 21% in houses | 23 to 33% in buildings, 55 to 71% in satellites and asteroid bases | |
| Rooms per place | house 14, shop 13, office 39, hospital 42, police 78 (all levels) | 2 to 7 large rooms per blueprint | |

**Rule P1 (headroom and storeys).** Their sizes are the floor, so GalHack's 4 m storey is the **minimum**, not the default. Use 4 m for houses, huts, cabins, wrecks and service decks; 5 m (4 m headroom) for shops, offices, schools, clinics and stations; 6 m or more for industry, hangars, military and high-tech halls; double height (8 to 10 m) for lobbies, workshops and atriums, about one room in eight in civic and high-tech places.

**Rule P2 (rooms).** Low-tech rooms: 9 to 40 m² (median about 24 m², about 5 x 5 to 5 x 8 m), with one hall over 100 m² per place in shops, schools, offices and military sites. High-tech rooms are about three to four times larger: 36 to 150 m² (median about 90 m²), at least 6 m across, with 300 m²+ halls. Bathrooms and closets 4 to 15 m². No room under 6 m² except closets and stores.

**Rule P3 (corridors).** Low tech: 2 m clear (never below our 2 m minimum), turning or opening into a room about every 6 m, taking 10 to 25% of the floor (less in open-plan shops and hospitals with wide wards; more in apartments and settlements). High tech: 2 to 4 m clear, 25 to 35% of the floor; tight service places (satellites, asteroid bases, wrecks) up to 60%.

### 1.2 Low-tech categories (7 Days to Die)

Lot = plot area; floor = summed room floor over all levels; levels = distinct floor heights with rooms (split levels and mezzanines included); below = share of floor under ground.

| Category | n | Lot (median) | Floor (p10 / median / p90 m²) | Levels | Below | Halls >100 m² | Main materials |
|---|---|---|---|---|---|---|---|
| House | 164 | 42 x 42 m | 141 / 386 / 837 | 2 to 9, median 5 | 24% | 1 | wood 59%, concrete 26%, brick 7% |
| Shop, gas station, diner, bar | 65 | 56 x 50 m | 133 / 562 / 2,024 | median 3 | 10% | 1.6 | concrete 53%, metal sheet 17%, wood 15%, brick 13% |
| Office, apartments, tower | 40 | 42 x 42 m (up to 60 x 108 m tall) | 87 / 1,196 / 5,547 | 3 to 28, median 7 | 9% | 4 | concrete 67%, wood 12%, metal sheet 11% |
| Industry, warehouse, utility | 166 | 42 x 42 m (up to 100) | 0 / 129 / 1,191 | median 2 | 15% | 0.8 | metal sheet 39%, concrete 38%, brick 12% |
| Police, jail | 4 | | 103 / 3,344 / 3,988 | median 11 | 6% | 3 | concrete 75%, metal sheet 16% |
| Fire station | 4 | | 332 / 544 / 552 | 5 | 7% | 1.5 | concrete 53%, brick 16% |
| School | 8 | 51 x 51 m | 0 / 1,046 / 3,304 | median 5 | 1% | 2 | concrete 48%, brick 20%, wood 19% |
| Hospital | 4 | 80 x 80 m | 247 / 1,522 / 6,123 | median 9 | 17% | 3.8 | concrete 78%, metal sheet 10% |
| Military, bunker | 13 | up to 100 x 100 m | 279 / 488 / 3,710 | median 7 | **63%** | 3.1 | concrete 69%, metal sheet 21% |
| Mine, cave | 20 | up to 100 x 100 m | 238 / 605 / 1,983 | median 14 | **91%** | 1.1 | concrete 40%, metal sheet 33%, wood 24% |
| Settlement, farm, cabin, camp | 81 | 60 x 60 m (farms) | 10 / 373 / 863 | median 5 | 16% | 0.7 | wood 55%, concrete 21%, metal sheet 15% |

**Room programs (shares of rooms of 6 m² and up, by furniture; "bare" is about 40 to 60% everywhere: halls, stairs, empty or stripped rooms).**
- **House**: living and dining together about 20%, storage 12%, bathroom 7%, bedroom 5%, kitchen and office the rest; a basement in a quarter of the floor. Program to use: entry or hall, living, kitchen with dining, 1 to 4 bedrooms, 1 to 2 bathrooms, a utility or garage, an optional cellar and attic. Bedrooms on the upper storey; the kitchen at the back.
- **Shop**: one sales floor (the biggest room, 100 to 300 m²), storage behind it (12%), a back office, a staff toilet; storage and toilets reached from the sales floor through a staff door.
- **Office and tower**: office cells and open-plan floors round a core of stairs, lift and toilets (9% bathrooms, 9% offices); the ground floor a lobby; stacked identical floors (we vary them: the architect's plan-signature rule already does).
- **Industry**: one big work hall (often the whole building), with storage (18%), a small office (6%) and a toilet; 60% of rooms read bare because machine halls are open floor.
- **Police**: offices (10%), a holding block (bed-and-bar cells read as bedrooms here, 23%), storage, a lobby and locker room.
- **School**: classrooms (22% office-like: desks), a hall or gym over 100 m², toilets (9%), lockers lining the corridors.
- **Hospital**: wards (beds, 14% read as living), treatment and offices, waiting areas (13% dining-like seating), toilets 9%; the widest rooms of any category (median 34 m²) and the least corridor (10%).
- **Military and bunker**: two thirds below ground; barracks, armoury (7%), storage, mess, offices.
- **Mine and cave**: 91% below ground, 81% bare (tunnels and chambers), storage niches, a tool room near the top.
- **Settlement**: shacks, stores (18%), a mess, sleeping rooms; the most corridor-like space (28%) because outdoor walkways between shacks are roofed.

**Entrances.** Doors that open onto open sky, per POI (median, p90): house 2 (5), shop 3 (11), office 4 (13), industry 1 (7), school 3 (15), fire station 10, hospital 11 (12), police 13 (28), military 2 (7), settlement 1 (8), mine and cave 0 (1). About half are on the ground floor; the rest open onto balconies, roofs and fire escapes. Kinds: a one-wide house or office door, glass shop doors (single and double), roll-up and garage doors 3 to 5 m wide in shops, fire stations and industry, chain-link gates in yards. Mines and caves are entered through an opening in the ground, not a door. Fake cabinet doors that hide passages (523 counted on outer walls alone) and trap doors are encounter and secret features (section 2.8).

**Rule P4 (ways in).** Low-tech places have 2 to 4 ways in for houses and small shops, 3 to 6 for offices and schools, 8 to 12 for hospitals, fire stations and police (staff, public, vehicle, emergency). At least one is at ground level on the street side and one at the back. Upper-storey ways in (fire escape, balcony, roof hatch) are one in two. Vehicle doors 3 to 5 m wide go on industry, fire stations, garages and shops' loading bays. Mines and bunkers get one main way in plus an optional hidden or collapsed second.

### 1.3 High-tech categories (Empyrion, planet places)

Sizes in metres (large blocks x 2); counts per blueprint, median (p90).

| Category | n | Plan (median x by z, p90) | Height (median, p90) | Spawners | Interior guns | Turrets | Containers | Core held |
|---|---|---|---|---|---|---|---|---|
| Outpost, base, military, bunker | 192 | 46 x 44 m (108 x 102) | 24 m (64) | 3 (41) | 3 (25) | 4 (10) | 5 (86) | 84% |
| Lab, research | 26 | 54 x 58 m (142 x 138) | 42 m (72) | 9 (22) | 1 (17) | 0 (8) | 20 (65) | 83% |
| Factory, refinery | 40 | 60 x 52 m (90 x 90) | 32 m (50) | 5 (30) | 4 (17) | 1 (8) | 17 (57) | 90% |
| Mine, drilling site | 70 | 58 x 54 m (116 x 110) | 38 m (90) | 3 (18) | 0 (7) | 0 | 10 (48) | 74% |
| Trade post, port, depot | 134 | 48 x 46 m (100 x 104) | 26 m (54) | 8 (37) | 4 (15) | 2 (7) | 21 (57) | 80% |
| Settlement, colony, village | 184 | 56 x 62 m (146 x 140) | 18 m (46) | 4 (38) | 0 (2) | 0 (4) | 7 (40) | 75% |
| Alien site, temple, tomb | 117 | 30 x 32 m (112 x 138) | 36 m (82) | 5 (36) | 0 (7) | 0 (8) | 4 (29) | 84% |
| Cave, nest, lair | 9 | 64 x 60 m | 52 m | 4 (122) | 5 (58) | 0 (10) | 13 (160) | 50% |
| Ruins and junk | 103 | 16 x 20 m (36 x 44) | 8 m (30) | 0 (5) | 0 | 0 | 1 (3) | 0% |

Room figures across these: room median 84 to 96 m² (p90 320 to 416 m²), narrowest span 6 m, corridors 23 to 31% of floor, headroom 4 m (2 m in settlements' huts and alien crawlways, up to 8 m in halls), 2 to 7 large rooms per blueprint, levels median 2 to 6 (factories 6, p90 22).

**Programs (from Empyrion's device mixes and our own design; Empyrion names no rooms).**
- **Outpost** (small, 20 to 40 m): a guard post, a store, a power room, a landing pad; 1 to 3 rooms.
- **Base and garrison** (40 to 110 m): command, barracks, armoury, workshop and fabrication, power and fuel, a hangar or vehicle bay, a medical bay; the core room deep inside; turrets on roofs and corners.
- **Lab** (50 to 140 m, the tallest after mines): labs in a row on a clean corridor, a containment or test chamber, offices, a store, sublevels through airlocks. The most containers per place (20).
- **Factory and refinery**: one production hall 300 m²+ and 8 m+ tall, stores, a control room above the hall, loading bays; lots of round shapes (tanks, pipes: 7% round against 2 to 4% elsewhere).
- **Mine**: a headframe or drill rig over a shaft, a few storeys of plant, ore stores; the tallest places (38 m median, 90 m p90).
- **Trade post and port**: a hall with counters, stores, a landing pad, living quarters; the most containers with labs.
- **Alien site**: compact (30 m) but tall (36 m), few doors (median 0), trap doors and hatches into the levels below, 44% alien materials.

**Entrances (high tech).** Doors per blueprint median 6 (bases), 13 (labs), 19 to 20 (trade, factories); 0 to 2 in ruins and alien sites. Kinds, by count: one-block (2 m) interior doors, armoured vertical doors, shutter doors 2 x 2 to 5 x 5 blocks (4 to 10 m) for vehicles and hangars, trap doors over ladders. Windows carry armoured shutters (by far the commonest "door" block in every category): a high-tech place closes its eyes when attacked.

**Rule P5 (high-tech ways in).** One main way in (an airlock or armoured door pair), one vehicle or hangar door 4 to 10 m wide, one or two service ways (roof hatch, ladder shaft, pad lift). Alien sites: one way in at ground level, then hatches down. Every high-tech window can close.

### 1.4 Space categories (Empyrion, space places)

| Category | n | Longest side (p10 / median / p90) | Height (median) | Room median | Corridor share | Headroom | Spawners | Turrets | Containers | Doors |
|---|---|---|---|---|---|---|---|---|---|---|
| Station, trade, repair, supply | 79 | 62 / 122 / 186 m | 86 m | 88 m² | 33% | 4 m | 8 (37) | 6 (19) | 29 (91) | 24 (145) |
| Space base, production, yard | 201 | 48 / 108 / 202 m | 84 m | 80 m² | 38% | 4 m | 6 (30) | 2 (16) | 18 (65) | 22 (80) |
| Asteroid base, mining | 18 | 86 / 134 / 242 m | 118 m | 68 m² | 55% | 4 m | 4 (22) | 0 (6) | 21 (67) | 15 (91) |
| Defence platform, satellite, beacon | 80 | 18 / 50 / 78 m | 24 m | 36 m² | 71% | 2 m | 0 | 0 (8) | 0 (4) | 0 (6) |
| Space wreck, derelict | 11 | 26 / 138 / 276 m | 50 m | 88 m² | 59% | 2 m | 0 (97) | 0 (1) | 4 (54) | 6 (104) |

Capital-ship wrecks used as places (406 capital vessels): 50 x 26 x 102 m median (p90 98 x 48 x 174 m), 17 containers, 19 doors, 8 turrets.

**Programs.** Station: docking bays and hangars, a trade hall, stores, quarters, a command deck, power; the most doors and containers of any place. Asteroid base: rooms cut into rock (rock is the commonest block by far in a sample of 50 Empyrion base blueprints), joined by long tunnels (55% corridor), with ore stores and a refinery. Satellite and defence platform: no rooms worth the name, only crawlways (71% corridor, 2 m headroom) and guns. Derelict: a ship's own plan, damaged; corridors dominate (59%), headroom low (2 m) where decks crushed.

### 1.5 Block shapes by category

Share of shaped structural blocks (devices, terrain and rock left out).

7 Days to Die (`*.blocks.nim` shape names):

| Category | Full cube | Part cube (half, quarter) | Plate (thin wall, floor) | Slope (ramp, wedge, gable) | Corner | Pole, beam | Stair | Trim | Rail, fence | Window |
|---|---|---|---|---|---|---|---|---|---|---|
| House | 49% | 8% | 6% | **18%** | 2% | 4% | 1% | 3% | 2% | 4% |
| Settlement | 37% | 10% | 9% | **19%** | 3% | 8% | 1% | 3% | 4% | 4% |
| Shop | 47% | 21% | 9% | 6% | 2% | 5% | 1% | 3% | 1% | 2% |
| Office | 53% | 15% | 7% | 4% | 3% | 5% | 1% | 3% | 1% | 6% |
| Industry | 39% | 15% | 11% | 8% | 4% | 8% | 1% | 2% | 3% | 4% |
| Hospital | 54% | 14% | 8% | 5% | 3% | 3% | 1% | 3% | 1% | 5% |
| Police | 53% | 20% | 5% | 5% | 3% | 2% | 1% | 3% | 2% | 4% |
| School | 55% | 16% | 8% | 5% | 3% | 3% | 1% | 3% | 1% | 4% |
| Military | 55% | 11% | 7% | 9% | 3% | 5% | 1% | 2% | 2% | 2% |
| Mine, cave | 34% | 12% | 12% | 6% | 5% | **17%** | 1% | 3% | 6% | 1% |

Empyrion (`BlocksConfig.ecf` shape lists, read through each block's variant):

| Category | Full cube | Half, part | Slope (ramp, wedge) | Corner | Round (cylinder, edge) | Thin wall | Beam, truss |
|---|---|---|---|---|---|---|---|
| Base, military | 63% | 7% | 19% | 5% | 3% | 3% | 1% |
| Trade, station | 54% | 9% | 22% | 5% | 4% | 4% | 1% |
| Settlement | 51% | 9% | 22% | 4% | 3% | 7% | 2% |
| Factory | 54% | 7% | 23% | 5% | **7%** | 2% | 0% |
| Lab | 65% | 6% | 17% | 5% | 3% | 4% | 1% |
| Mine | 67% | 6% | 15% | 4% | 3% | 3% | 0% |
| Alien | 64% | 4% | 20% | 6% | 2% | 3% | 1% |
| Wreck | 65% | 5% | 19% | 4% | 2% | 2% | 0% |
| Capital vessel | 48% | 4% | 20% | **10%** (cut and sliced corners) | n/a | 1% | 0% |

**Rule P6 (shapes).** About half of every place is plain cube. Low tech: slopes 15 to 20% where roofs are pitched (houses, settlements, farms) and 4 to 8% where they are flat (shops, offices, civic, industry); part cubes and plates 20 to 30% (counters, shelves, thin partitions, kerbs); poles and beams 3 to 8%, up to 17% in mines (props and timbering); windows 2 to 6%. High tech: slopes 15 to 23% everywhere (chamfered edges, sloped armour, roofs), corners 4 to 7%, round 2 to 4% (7% in industry), almost no plates or poles. A check: a generated place's shape shares should fall within these bands for its tech, give or take 5 points.

**An object's shape comes from the object alone.** A building with all its wings, one tank, one container, one vehicle is each one object; shaping reads another object's blocks and rooms beside or above it as open air outside, and what it stands on as ground, so a tank against a shed keeps its cap all round and the shed's wall behind it is panelled as if the tank weren't there. Only what keeps things safe (what is stood on, what the place later sets against a wall) reads the grid as it is. Stacked containers each keep their own caps, as real ones show every box's edges.

**Round things read round.** Tanks, stacks, cooling towers, silos, drums, domes and basins' rims are laid course by course by one builder: each course's circle drawn on the grid as an outline through half-metre points on the grid lines, never stepping, within a quarter metre of the circle, and every cell it crosses cut that way (a wedge across the diagonal, a slant at one in two, a half, a quarter round on a small circle), as a player rounds a tank with corner blocks. A round that runs in or out as it rises (a dome, a cone, a cooling tower's waist and flare, a tapering stack) is round in section too: each course's rim is cut by the round's own profile, its radius every half metre up, so it slopes from one course's radius to the next and stays within a quarter metre of the true curve. Shaping and the ornament leave a round's rim as it is; its rails run along the outline, its posts stand on the rail at its ends, its sharp turns and evenly between, its ladder up a flat on it.

**Ornament.** Decoration is the building's own structure made visible, never a thing stuck on a face. After shaping, each builder (world, tech level, faction or culture) rolls its own small set, spacing and proportions from: beams across a hall under the ceiling, wall to wall at the bay spacing; corbels under an overhang (an eave, a jutting slab or storey), from the wall up into it; a chimney up the middle of an end wall that is whole from the ground, on through the roof; a spire from the middle of a tower's top on a stepped base wider than its shaft; and bars out of every torn concrete edge along the line of the slab or wall, bent down, never lying on a face. Every element starts from something and ends in something, is cut from the material, finish and colour of what it grows from, is at least a beam's thickness where it joins and joins flush. An element that can't be laid whole is left out, and nothing goes where a body walks or by or over a door, window, stair or ladder. (Fins and spike finials on the piers, masts at the roof's corners, hoods over the doors, pipes hung along walls and pilasters stopping at head height were taken out on 14 Nov: they read as stuck on, not built.)

### 1.6 Dressing density and where it sits, per room kind

7 Days to Die, per m² of room floor (median for dressing, mean for containers and lights). Dressing = furniture and clutter cells standing on the floor. Wall share = the share of floor dressing touching a wall.

| Room kind | n | Area (median) | Dressing per m² (median, p90) | Containers per m² | Lights per m² | Against a wall |
|---|---|---|---|---|---|---|
| Bathroom | 417 | 13 m² | 0.38 (0.64) | 0.25 | 0.08 | **64%** |
| Office | 823 | 24 m² | 0.32 (0.59) | 0.17 | 0.09 | 45% |
| Cell block | 10 | 79 m² | 0.32 (0.60) | 0.07 | 0.02 | 53% |
| Dining, bar | 1,251 | 30 m² | 0.26 (0.50) | 0.11 | 0.08 | 49% |
| Living | 423 | 40 m² | 0.26 (0.47) | 0.09 | 0.07 | 52% |
| Bedroom | 292 | 18 m² | 0.26 (0.51) | 0.10 | 0.07 | 44% |
| Storage | 1,201 | 36 m² | 0.25 (0.53) | 0.09 | 0.04 | 42% |
| Kitchen | 183 | 24 m² | 0.24 (0.46) | **0.28** | 0.07 | 49% |
| Locker room | 80 | 25 m² | 0.22 (0.60) | **0.28** | 0.07 | 58% |
| Study, library | 139 | 29 m² | 0.21 (0.40) | 0.27 | 0.07 | 40% |
| Workshop | 97 | 25 m² | 0.18 (0.56) | 0.11 | 0.04 | 52% |
| Armoury | 53 | 20 m² | 0.17 (0.58) | 0.14 | 0.04 | 26% |
| Shop floor | 379 | 36 m² | 0.16 (0.42) | **0.33** | 0.06 | 39% |
| Clinic | 16 | 20 m² | 0.14 (0.57) | 0.21 | 0.04 | 46% |
| Bare (halls, stairs, stripped) | 1,918 | 15 m² | 0.06 (0.40) | 0.03 | 0.03 | 39% |

Empyrion places are sparser on the floor: about 0.05 dressing blocks per m² of room floor (2 m cells, devices counted once at their origin), containers about 2.4 per 100 m² of roofed floor on planets and 1.8 in space (section 2.9), lights 6 to 26 per place (more in trade and factories, fewest in wrecks and caves).

**Rule P7 (dressing).** Per m² of room floor: wet rooms 0.3 to 0.6, offices, bedrooms, living and dining 0.2 to 0.5, stores and shop floors 0.15 to 0.4 but mostly containers, workshops and halls 0.1 to 0.3, corridors and stairs under 0.1. About half the dressing stands against walls (60% in bathrooms and locker rooms, under 30% in armouries, where racks stand free in rows); the rest in islands (tables, beds, counters, shelving rows). One light per 11 to 15 m² in lived rooms, one per 25 m² in stores and workshops. High-tech rooms: about a fifth of that floor dressing per m² but bigger machines, so judge by covered floor (15 to 30%) rather than count.

**Rule P8 (loot by room).** Containers per m²: shop floors, kitchens, lockers and studies 0.25 to 0.33; bathrooms 0.25 (medicine and small caches); offices, clinics and armouries 0.14 to 0.2; bedrooms, living, dining, storage, workshops 0.09 to 0.11; halls 0.03. So a place's loot follows its room program: shops, clinics and offices are rich, industry and caves poor. The reward cache rule is in 2.9.

### 1.7 Cataclysm cross-check (low tech)

Source: the Cataclysm place inspector (local, `floorplan-refs/cdda-poi`), its `stats` run over every overmap special and city building, seed 1: 705 places in Dark Days Ahead (DDA), 654 in Bright Nights (BN). One square is about 1 m. Cataclysm is CC BY-SA 3.0: these are our own measurements, and no layout is taken. Its room kinds and categories are guesses from furniture and ids, as in 1.2. Loot, monster and vehicle figures count squares that *can* spawn something.

| Category (DDA) | n | Built | Floor m² | Levels | Below | Rooms | Room m² (p10 / median / p90) | Corridor | Ways in (at ground) | Windows per 100 m² |
|---|---|---|---|---|---|---|---|---|---|---|
| House | 186 | 22 x 20 | 324 | 2 | 24% | 7 | 8 / 24 / 125 | 7% | 3 (2) | 4.7 |
| Shop | 157 | 22 x 20 | 253 | 1 | 1% | 3 | 8 / 32 / 169 | 7% | 2 (2) | 1.7 |
| Office, tower | 20 | 22 x 23 | 408 | 3 | 3% | 6 | 7 / 36 / 136 | 10% | 2 (2) | 0.3 |
| Industry, utility | 44 | 24 x 20 | 233 | 1 | 3% | 6 | 12 / 28 / 122 | 9% | 2 (2) | 1.0 |
| Hospital | 9 | 22 x 21 | 287 | 2 | 5% | 14 | 6 / 15 / 83 | 16% | 3 (2) | 2.4 |
| Police | 7 | 48 x 53 | 1,564 | 2 | 4% | 78 | 6 / 12 / 46 | 26% | 7 (7) | 3.8 |
| School | 10 | 24 x 48 | 2,310 | 3 | 0% | 8 | 10 / 49 / 354 | 2% | 2 (2) | 1.1 |
| Military | 17 | 23 x 22 | 323 | 2 | 45% | 11 | 7 / 21 / 91 | 12% | 3 (2) | 0 |
| Lab | 34 | 66 x 48 | 2,350 | 2 | 73% | 37 | 8 / 21 / 80 | 18% | 2 (0) | 0 |
| Mine, cave | 9 | 120 x 24 | 2,049 | 3 | 85% | 19 | 8 / 158 / about 160, tunnels and chambers | 41% | 0 (0) | 0 |
| Settlement, farm, camp | 74 | 17 x 17 | 219 | 1 | 19% | 5 | 9 / 16 / 92 | 9% | 2 (2) | 3.2 |

BN gives the same picture within a few percent; where it differs it is noted below.

**What it confirms.**
- **Room sizes (rule P2).** The median room is 24 m² in a house, against 23 m² in 7 Days to Die; rooms run 8 to about 125 m², with one hall over 100 m² in shops, schools and offices. Three games built by different people land on the same rooms.
- **Basements.** A quarter of a house's floor is below ground in both (24% and 24%); military sites are half to two thirds below (45% here, 63% in 7 Days), labs three quarters, mines almost all.
- **Ways in (rule P4).** Houses and shops have 2 or 3, all but one at ground level; police have 7. A lab's ways in are all below ground or behind its own stairs (0 at ground in DDA, 1 in BN).
- **Room shape.** A room's long side is 1.3 to 1.7 times its short side; fire stations' halls reach 2 to 1. Rooms are near-square boxes, never long strips.

**What it adds.**
- **Small houses, few corridors.** A Cataclysm house has 7 rooms on about 320 m², against 14 rooms on about 390 m² in 7 Days to Die, and only 7% of its floor is corridor, against 21%. Rooms open into each other: 1.4 to 2 doors per room, so a house is walked room to room. Corridors carry real weight only in hospitals (16%), labs (18%), police (26%) and mines (41%). Low-tech homes and shops may skip the hall and join rooms directly; P3's 10 to 25% applies to the bigger institutions.
- **Windows mark who lived there.** Homes have about 5 windows per 100 m² of floor, police 4, settlements 3, shops and hospitals 2, offices and industry 1, and military sites, labs and mines none. The window rate is a cheap tell of a place's purpose from outside.
- **Residents come from the world, not the building.** Houses, shops, industry and settlements carry no monster spots of their own; only labs (1.1 per 100 m²), mines (4.7; 49 in BN), parks (2.4), hospitals, police, offices and military sites do. Ordinary buildings get their occupants from the city's own spawns. This matches GalHack's occupancy, rolled once per place from the world's mix (world-layers.md, "Occupancy"): a plain house plan holds no creatures of its own; a special site may.
- **Loot by room purpose, dense in homes and armouries.** Loot-capable squares per 100 m² of floor: military 100, house 86 (50 in BN), police 82, industry 68, settlement 57, shop 32, office 31, hospital 28, lab 26, school 9. Schools and offices are picked-over boxes; homes and armouries are where things sit.
- **Vehicles where the work was.** Fire stations have about 2 vehicle spots, hospitals up to 6 (ambulance bays), a house 1 (the driveway); nowhere else has any. A vehicle spot belongs to the place's job.
- **Randomised by parts, not by whole layouts** (research/cdda-mapgen.md). A place keeps one or a few plans and varies its materials, furniture, nested rooms and damage per roll, which is how 7 rooms on a 22 x 20 lot stay fresh. That is F10's variety push for GalHack's own generator, not a template to copy.

### 1.8 Sealed places (airless, poisonous, lava and frozen worlds)

DESIGN.md's "Ruins fit their world's air" sets the rule: on airless, poisonous, lava and frozen worlds, settlements are sealed (domes, habitat modules, buried tunnels, airlocks and pressure doors), and a breached place takes the outside air. Sealed settlements aren't built yet (owner, 11 Dec). This section gathers what we have for when they are: real habitats (floor-plan notes 04, local), Empyrion's futuristic places (the layout digest, local), and a measurement of Empyrion's places on airless worlds (the inspector, 11 Dec). Numbers and habits only; nothing is copied.

**Real sealed habitats (floor-plan notes 04).**
- **A kit, not a plan.** Every family is a small catalogue of parts with fixed footprints, a rule for how they join, a spine to move along, and size variants made by repeating parts. This is the same rule-built model as the rest of this document.
- **Modules in a line or a cluster.** Antarctic stations set 6 to 8 modules (about 24 x 7 m, 2 floors of 2.7 m) in a line, with a bigger social hub in the middle, plant at one end and labs at the other, and sleeping between. Undersea and orbital habitats are cylinders end to end on one axis (4 to 8 m across, decks 2.2 to 2.5 m). Twin-tower stations join two round towers (about 17 m across, rooms round a core stair) by a covered bridge.
- **Two doors in series, and a second way out.** Every habitat has one lock (about 2 x 2 m, two hatches in series) and a second exit; stations put a cold lobby (about 2 x 2 m) at every outside door and two exits per module. A dome's vestibule is two doors in series (about 3 x 3 m).
- **Domes.** A dome spans 30 to 100 m and stands 0.4 to 0.5 of its width high, with a service tunnel ring below. Clusters of 3 to 7 domes join by tunnels about 4 m wide; paths run out from the airlock to a central plaza and a ring road. Biospheres set biome pods (10 to 30 m high) round a 3-floor habitat block, with an empty lung dome.
- **Bunkers.** Blast door, a dogleg tunnel (3 m wide, a turn every 20 m or so), a decontamination lobby with showers (about 3 x 4 m), a gas lock (2 x 2 m), then the filtered zone; the plant room is kept away from the sleeping rooms, and there is an escape shaft.
- **Small rooms.** Cabins about 3 x 3.5 m; a dome's cabins as 2 x 2 m slices round its rim (about 40% of its floor), with the kitchen and lab shared in the middle.

**Empyrion's futuristic places (layout digest).**
- Colonies come in three scales: an outpost (20 to 65 m a side, one walled block), a settlement (85 to 100 m, 7 to 14 detached buildings round one plaza) and a compound (150 to 200 m, 8 to 10 large halls). Buildings cover 30 to 40% of the site.
- Habitation pods are round or octagonal, 14 to 24 m across, 3 to 6 per site; a dome hall is 30 to 35 m across. Floor to floor is 4 to 6 m in pods and 8 to 10 m in cores and big halls.
- Bunker-first sites put a small hut or dome (4 x 4 to 5 x 4 m) over a shaft, with most of the volume underground: the first buried level 5 to 10 m down, levels 5 to 7 m apart, about 3 m ceilings below ground.

**Empyrion's places on airless and poisonous worlds (measured).** Of Empyrion's place groups on planets and moons, 186 appear on both breathable and airless or poisonous worlds, 283 only on breathable ones, and 68 only on airless or poisonous ones: 22 only on airless worlds, 40 only on poisonous ones (unbreathable air, lava worlds among them) and 6 on both. So Empyrion mostly reuses one set of places everywhere. The lived-in places among them compare with 150 civil places that appear on any world:

| | Airless only | Poisonous only | Civil places (any world) |
|---|---|---|---|
| Places measured | 18: moon outposts and shipyards, settlements on ice, a research camp, military bases, miners | 24: mining hubs, drill sites and mines, pirate bases, a prison, a lava shelter, a trading post | 150 |
| Footprint (median, blocks read as 1 m cells) | 49 x 43 m | 32 x 35 m | 35 x 33 m |
| Blocks (median) | 7,300 | 6,900 | 2,800 |
| Fill of the bounding box | 20% | 34% | 20% |
| Windows per 1,000 blocks | 22 | 12 | 38 |
| Doors per 1,000 blocks | 3.1 | 3.3 | 4.5 |
| Lights per 1,000 blocks | 1.9 | 2.9 | 4.0 |
| Places with no windows | 4 of 18 | 1 of 24 | 10 of 150 |

One outpost appears in both columns: it is placed by an airless group and a poisonous one. Some poisonous-world places come as their own variants, named for having no oxygen (two mines and a mining outpost).

Both kinds are bigger in blocks than an open place and more closed: fewer windows and doors per block. They differ in how: airless places are larger in footprint at the same fill, with about 60% of an open place's windows; poisonous places are the same footprint, much heavier (34% fill) and keep only a third of the windows. The poisonous set leans to mines and drill sites, which are heavy anyway, so part of that weight is their kind, not their air.

**Rules for sealed places, when they are built.**
- **S1, same kit, closed.** A sealed settlement uses the same place kinds and sizes as an open one on its tech level, built from sealed parts: modules, pods, domes and buried halls joined by tubes and tunnels, never open streets. Fewer windows (about 60% of an open place's on airless worlds, a third on poisonous ones) and fewer doors; on poisonous worlds walls about one and a half times as heavy.
- **S2, locks at every way in.** Every way in from outside is two doors in series with a small lobby (about 2 x 2 to 3 x 3 m); every module or pod has a second way out. Doors open by hand (no locks, DESIGN.md section 16).
- **S3, a spine.** Modules join along a line, round a hub, or as a cluster round a plaza dome, by tubes or tunnels about 2 to 4 m wide; never a scatter of separate buildings with open air between.
- **S4, a breach takes the outside air** (DESIGN.md). A breached module is open to the world's air, and its doors in series are what keep the rest sealed; space-pois.md's states for pressure doors (open, shut, shut with people behind, welded) and its vacuum rule (nothing that breathes roams in vacuum) apply on the ground too.
- **S5, what is above shows what is below.** On airless worlds most of a place may be buried: a hut, dome or lock over a shaft or ramp, with levels 5 to 7 m apart below it.
- **S6, scales, the same as open settlements (M1, M2).** The table above measures single places, one blueprint each (35 to 50 m across); Empyrion has no sealed towns or cities, and its largest sealed-world places are 70 to 90 m across. A sealed settlement is laid on the same 150 m street tiles as an open one, by one plan (no second path), with each tile built sealed:
  - **a tile** is a cluster of 3 to 7 pods, modules or domes (14 to 100 m across) round a plaza dome, joined by tubes and tunnels about 2 to 4 m wide where an open tile has its streets;
  - **tiles join** by buried streets and tunnels along the open plan's roads, part of the town's underground (F66), with a lock wherever one comes up at the surface;
  - **an outpost** is one walled block or a line of modules, 20 to 65 m (Empyrion's colonies; the Antarctic stations);
  - **a hamlet** (2 to 6 tiles) is a few clusters; **a town** (7 to 15 tiles, 0.5 to 0.8 km) many clusters round one larger plaza dome;
  - **a city** (15 to 40 tiles, up to 1.2 km) adds city pieces: an arcology (60 to 200 m tall, a central atrium, bridges every third floor, lifts every 40 m or so), a biosphere (a habitat block with biome pods round it, up to about 1.3 ha under cover), or a ring of districts most of whose volume is buried, under huts and domes.

---

## 2. Encounters

How the two games put creatures and people in a place, measured, then turned into GalHack rules. The spawns agent should read 2.1 for the model, 2.2 to 2.8 for the rules, and 2.9 for the checks.

### 2.1 The model both games share: a place is a chain of rooms, each with its own small encounter

7 Days to Die hangs its whole encounter on **sleeper volumes**: boxes drawn over the plan, each with a group, a min and max count, and flags (`SleeperVolumeSize`, `SleeperVolumeStart`, `SleeperVolumeGroup`, `SleeperVolumeFlags`, `SleeperVolumeTriggeredBy`, `SleeperIsLootVolume`, `SleeperIsBossVolume` in each POI's `.xml`). Inside a volume, marker blocks set the exact spot and pose (standing, sitting, lying on the back, front or side, crawler-only, animal). Empyrion uses **spawner blocks** set into the build (`EntitySpawner*` in `BlocksConfig.ecf`, default two NPCs each), fixed **sentry guns** inside and **turrets** outside, and a **core** that marks who owns the place.

Measured volume sizes (7 Days to Die, 8,377 volumes):

| | p10 | median | p90 |
|---|---|---|---|
| Volume floor area | 6 m² | 42 to 99 m² by category | 140 to 390 m² |
| Volume height | 2 m | 3 to 4 m | 6 to 10 m |

So **one volume is one room** (or one hall, or one stretch of corridor), almost never a whole storey. 99.8% of the 39,710 markers sit inside a volume.

**Rule E1.** Encounters are planned per room, not per place. Each room the architect makes gets an encounter slot: empty, or a group with a min and max. The place's total comes from summing rooms, not from a place-wide count scattered at random.

### 2.2 How many, and how big a group

Group size per volume (largest count the volume can roll), 8,377 volumes:

| Max in volume | 0 | 1 | 2 | 3 | 4 | 5 | 6 to 9 | 10 |
|---|---|---|---|---|---|---|---|---|
| Share | 18% | 42% | 23% | 10% | 2% | 3% | 1% | 0.5% |

Most volumes are a fixed count (min = max: 1 and 1, 2 and 2, 3 and 3 are the three commonest). Group size follows room volume: under 150 m³ the median is 1; 150 to 3,000 m³ it is 2; over 3,000 m³ (a hall) it is 3.

By difficulty tier (7 Days to Die `DifficultyTier`, 0 to 5):

| Tier | POIs | Volumes per POI (median) | Creatures per POI (median of mid-counts) | Lot area (median) | Empty volumes | Tough groups |
|---|---|---|---|---|---|---|
| 0 | 409 | 2 | 3 | 625 m² | 9% | 2% |
| 1 | 146 | 6 | 7 | 1,764 m² | 10% | 0% |
| 2 | 136 | 10 | 15 | 1,764 m² | 13% | 3% |
| 3 | 106 | 15 | 22 | 1,764 m² | 16% | 8% |
| 4 | 65 | 24 | 40 | 3,600 m² | 18% | 20% |
| 5 | 25 | 57 | 106 | 10,000 m² | 38% | 22% |

Two things grow with tier: the count per area (about 0.2 creatures per 100 m² of lot at tier 0, 1 to 1.3 at tiers 1 to 3, 2.3 at tier 4, 3 at tier 5) and the toughness mix. **The share of empty rooms grows too**: big hard places have more quiet rooms, not fewer.

Empyrion, per place blueprint (median, p90), counting the large-grid floor area that is roofed:

| Kind | Spawners | Interior sentries | Outside turrets | Spawners per 100 m² floor | Spawner to nearest spawner |
|---|---|---|---|---|---|
| Planet base | 5 (35) | 0 (15) | 1 (8) | 1.2 (p10 0.2, p90 4.2) | |
| Space base | 4 (27) | 0 (18) | 1 (14) | 0.5 (p90 2.2) | |
| Ruins and junk | 0 (5) | 0 | 0 | | |
| Wrecks | 0 (13) | 0 (5) | 0 (2) | 0 (p90 2.0) | |
| All of the above | | | | | 8 m (p10 4 m, p90 16 m) |

**Rule E2.** Roll each room's group from its volume: 0 to 1 below 150 m³, 1 to 2 up to 3,000 m³, 2 to 4 above that, rare 5 to 10 only in the biggest halls. Then scale the place by its danger tier with these targets, per 100 m² of walkable floor: about 0.3 for the easiest places, 1 to 1.5 for middling, 2 to 3 for the hardest. Space and derelict places run at about half the planet density. Keep spawn points at least 4 m apart and usually about 8 m.

### 2.3 Quiet stretches

Both games leave a lot of a place empty on purpose.
- 18% of 7 Days to Die volumes roll zero (rising from 9% at tier 0 to 38% at tier 5), and many rooms have no volume at all (median volume floor area is a few tens of m² on lots of 600 to 10,000 m²).
- Empyrion ruins and wrecks have a median of **no** spawners; their danger is outside (creature spawn zones round wrecks and abandoned places in the playfield files, radius 500 m, densest at the centre).

**Rule E3.** At least one room in five holds nothing, and never three occupied rooms in a row along the route without a quiet one, except in a garrison's guard zone. Big, hard places get more empty rooms, not fewer: up to a third. A corridor run is quiet by default; corridors get passers (a patrol, 2.6), not residents.

### 2.4 Residents by room purpose

Who is waiting matches what the room was for. In 7 Days to Die about 60% of volumes use the generic group, and the rest use the place's own occupation: workers in industry and utilities, office staff in offices, soldiers on military sites, patients and staff in hospitals, inmates in police stations and jails, bar crowds in bars, lab staff in labs, janitors in schools and service rooms. Poses follow the furniture: standing (41% of markers), sitting (23%, at desks, counters, toilets, pews), lying on back, front or side (30%, in beds, on floors, in wrecked cars), crawlers (1%, in low gaps), animals (5%: dogs, carrion birds, snakes).

**Rule E4.** Every room purpose in `rooms.txt` names who it holds when occupied, as a share: about 60% the place's general roster and 40% the room's own (ward: patients; cells: inmates; workshop: workers; barracks: off-duty guards lying down; mess: seated). The pose follows the room's props: seated at a desk, bench or console; lying on a bed, bunk or the floor; standing at a machine or window. A resident starts *in* the room doing its thing, asleep or idle, and wakes on noise, light or sight. Wildlife in an abandoned place keeps to its own kind of spot: flyers high (roof, atrium galleries), runners low (ground floor, yards), crawlers in low gaps.

### 2.5 Guards, cores and turrets (faction-held places)

Empyrion, over 1,600 place blueprints:
- **Outside turrets**: 98% face open air. They sit toward the edge (median 0.32 of the way from edge to centre) and high (median at 48% of the place's height, p90 88%): roofs, corners, towers.
- **Interior sentries**: 43% in rooms, 44% in spaces open to the outside (hangars, entry halls), the rest tucked into pockets. They cover entrances and halls.
- **Spawners**: spread evenly (median depth 0.54, centred) and low (median at 27% of height, so mostly on the lower decks), 8 m apart.
- **The core**: deep and low. Median 0.67 of the way to the centre, 17% up the height, and 72% of cores are walled in by solid blocks, so the player has to dig or find the way. Containers sit a median 31 m from the core (p10 11 m, p90 66 m), as do spawners (27 m): the core is not where the loot is.
- Outside the walls, the playfield sends drones: a median **DroneProb** of 1.0 per faction place (p10 0.2), **1 to 2 drones** (p90 3 to 5), and half the faction places can call a troop transport when attacked (`TroopTransport`, 401 of 795). Patrol troops spawn in zones round faction bases: dense within 150 m, thinner out to 500 m, a wide ring to 1,200 m (`SpawnZones` in `Arid/playfield_static.yaml`).

**Rule E5.** A held place has three rings:
1. **Outside** (out to 150 m, thinning to 500 m): patrols on foot and 1 to 2 hovering drones circling at 20 to 60 m.
2. **The shell**: turrets on roofs, corners and over the way in, in the upper half of the building's height and within the outer third of its plan; interior guns covering the entry hall, the hangar and any long corridor end.
3. **The inside**: guards spread through rooms at the E2 density, slightly heavier on the lower storeys.

The core goes deep (in the inner third of the plan, in the lower half of the height), sealed behind a locked door or solid wall, at least 10 m from the nearest loot cache. The existing `Dressing.cs` guards-at-the-entrance, turret-on-top and hover-at-the-door spawns fit rings 1 and 2. Add the spread through rooms and the core rule. *Owner override, 13 Nov: no locked doors and no key cards in any place; the core is protected by depth, guards and turrets, never by a lock, and every door opens by hand.*

### 2.6 Patrols

7 Days to Die has no patrol routes inside places: everyone is a sleeper, and "patrols" are wandering hordes outside. Empyrion's are outside too (patrol groups in spawn zones, drones on circles round a base). **Rule E6 (GalHack's own).** Patrols belong to held places only: one walker per 2 to 3 guard rooms, on a loop through corridors (the architect's loop, ring and ward-loop circulation patterns make ready routes), never through a quiet room's interior. Abandoned and infested places have no patrols, only residents and wanderers.

### 2.7 Pacing with depth and height

Measured on 7 Days to Die volumes by height against the ground:

| Where | Volumes | Creatures per volume | Woken by a trigger | Tough groups |
|---|---|---|---|---|
| Below 3 m under ground | 1,199 | 1.58 | 22% | 16% |
| Ground (-3 to +3 m) | 4,143 | 1.41 | 11% | 7% |
| Upper (4 to 12 m) | 2,266 | 1.38 | 12% | 10% |
| High (13 m and up) | 769 | 1.87 | 20% | 24% |

By distance from the place's reward chest (quarters of each POI's volumes, nearest first): 1.61, 1.31, 1.42, 1.36 creatures per volume, and groups of four or more in 7% of the nearest quarter against 4% elsewhere. The reward chest itself sits in the inner half of the plan (median 0.57 of the way from edge to centre) and at about ground or first-floor level (median +2 m), but the hardest fights are at the extremes: the basement and the roof.

**Rule E7.** Danger rises with distance from the way in, either down or up: roughly double the share of tough or alert groups in the deepest or highest third of a place, and a modest bump (about 20% more per room) in the rooms next to the vault. This matches the generator's `Decay` wrongness, which already rises with depth and height. Tie the encounter tier to the same `TierAt(cell)`.

### 2.8 Ambushes, triggers, and hidden spawns (encounter features, not architecture)

These are tricks, not rooms. They are **excluded from every room-size figure in section 1**.

**Triggered rooms.** 1,132 of 8,377 volumes (14%) in 222 of 887 POIs (25%) stay asleep until the player crosses a separate trigger box (`TriggerVolume*`, `SleeperVolumeTriggeredBy`; volume flag value 3 goes with a trigger in 1,132 of 1,133 cases). Each triggered volume answers exactly one trigger. Triggers sit where the player's attention is held elsewhere: picking up loot, opening a door, stepping off a ladder, dropping through a floor.

**Closets.** 3.1% of 7 Days to Die markers stand in a sealed pocket of 12 m³ or less behind a door (a wardrobe, a cupboard, a storeroom), nearly all standing or sitting. **Ceiling cavities.** 1.7% lie or crouch in a 1 to 2 m void above a room's ceiling and drop through it. Small pockets (13 to 60 m³, 1.3%) and slots inside walls (rare) make up the rest: about **6% hidden in all**. Empyrion does the same at a larger share: 6.4% of spawner blocks sit in a pocket of one to three large blocks and 6.8% in a closet-sized pocket, about **13%**, plus 5.5% buried with no air next to them (they spawn into the room through the wall).

**Secret caches.** 7 Days to Die puts 94 safes behind paintings across its 887 encounter POIs, and 4,717 of 73,000 containers (6.5%) have no air next to them: buried in walls, floors or rubble, found by breaking in. Empyrion walls in 11% of containers and 72% of cores.

**Rule E8 (owner, 9 Dec: "Remove them, only real enemies").** GalHack takes none of the triggers or hidden spawns above. Every enemy is really there from the start; nothing wakes, spawns or drops in on a trigger. Someone standing in a closet or storeroom is a person really there, never a spawn held back. Ambushing itself stays (owner, 9 Dec: "Ambushing behavior itself is acceptable"): real enemies may hide, lie in wait behind doors, on ceilings or in the ruins, and spring on the player; what is out is the scripted kind that bursts from a fake wall, closet or ceiling on a trigger. Only the caches are taken:
- **Secret caches**: 1 in 10 places gets one, behind a breakable panel, a picture or a loose wall, using the existing hidden-room rule.

**Owner override, 3 Dec.** False walls and ceilings are for hiding loot caches; their use for scripted ambushes, where enemies drop through a wall or ceiling, is "something we wouldn't be replicating". So ceiling-void and wall-slot spawns are out, and the secret caches stay. Triggered ambush rooms went too (owner, 9 Dec: "Remove them, only real enemies"); E8 is written to it.

### 2.9 Loot placement (encounter-side; the per-category figures are in section 1)

- 7 Days to Die: containers per 100 m² of lot, p10 1.0, median 3.2, p90 8.3. Hospitals (median 7.8), offices (5.6), shops and fire stations (4 to 4.7) are richest; industry, caves, settlements (2.1) poorest. 47% of POIs have one big reward chest, and only 19% of those chests sit inside a volume flagged for loot: the reward is near the hardest fights, not inside them.
- Empyrion: containers per 100 m² of floor, median 2.4 on planet bases, 1.8 on space bases, 2.7 in wrecks. Most are in rooms or open halls; 11% walled in.

**Rule E9.** One reward cache per place of middling danger and up: in the inner half of the plan, one room past the hardest encounter on the route (so the fight guards it, but the cache is not in the fight's room). Ordinary containers at 2 to 4 per 100 m² of floor, 5 to 8 in stores, clinics and offices, 1 to 2 in industry and caves.

### 2.10 Checks for the spawns agent

A place passes when:
1. Every spawn is inside a room or corridor cell that the player can reach on foot.
2. The quiet share is at least 20% of rooms (E3), and no run of three occupied rooms has no quiet one between, outside a guard zone.
3. Density per 100 m² of floor falls in the band for the place's danger tier (E2).
4. Spawns are at least 4 m apart.
5. In a held place: every turret is outdoors in the upper half and outer third; the core is in the inner third, lower half, sealed, and 10 m or more from the reward cache (E5).
6. The tough share in the deepest or highest third is at least 1.5 times that of the ground floor near the way in (E7).
7. No room is triggered and no spawn is held back: every enemy is in the place from the start (E8).
8. Each occupied room's group and pose come from its purpose (E4).

---

## 3. Tech level

What separates a high-tech place (Empyrion) from a low-tech one (7 Days to Die), measured.

**Brick is fine for buildings, but not for high-tech things** (owner, 23 Dec, on walls that look like bricks: "Unless it's for a building"; "Wouldn't use bricks for high tech stuff"). Planning's readings: that takes in high-tech buildings, by the building's own tech, not the world's; and in those, iron or combat plate left bare on an inside wall counts as brick, since it reads so close up.

| | Low tech | High tech |
|---|---|---|
| **Materials** | Wood 55 to 59% in houses and settlements; concrete 50 to 78% in civic, office, hospital, police and military; corrugated metal sheet 33 to 39% in industry and mines; brick 7 to 20% in towns and schools; steel 0 to 4%; armoured glass 1 to 2% only in police, offices and hospitals | Steel hull 22 to 41%, armoured 13 to 38%, combat steel 4 to 32% (military 32%), concrete 6 to 30% (settlements 30%); alien materials 44% of alien sites, 15 to 17% of labs and wrecks; wood under 5% |
| **Shapes** | Pitched roofs (slopes 15 to 20%) on homes, flat roofs (4 to 8%) on everything else; many thin parts: plates, half and quarter cubes, trims, poles (30 to 45% together) | Chamfered everything: slopes 15 to 23% and corners 4 to 10% in every category; round 2 to 7%; hardly any plates, trims or poles |
| **Room size** | Median 23 m², 5 to 7 m spans | Median 88 m², 6 m+ spans: three to four times larger |
| **Storey** | 5 m floor to floor (4 m headroom), 4 m in small homes | 6 m (4 m headroom on a 2 m slab), halls 8 m+ |
| **Corridors** | 1 to 2 m, 10 to 28% of floor | 2 to 4 m, 23 to 38% of floor, up to 70% in small stations |
| **Room kinds** | Domestic and civic: kitchens, bathrooms, bedrooms, shop floors, classrooms, wards, cells, offices | Functional: hangars and bays, command, power, fabrication, labs and test chambers, armoury, containment, docking; living is a barracks block |
| **Lighting** | One light per 11 to 15 m² in lived rooms (0.07 to 0.09 per m²), 0.04 per m² in stores and workshops; ceiling lights, lamps, porch lights, fluorescent tubes in civic places, torches and lanterns in mines | 6 to 26 lights per place, set into walls and ceilings as strips and panels; most in trade posts and factories (26), fewest in wrecks and caves (6) |
| **Doors** | One-wide house doors, glass shop doors, roll-up and garage doors (3 to 5 m), chain-link gates; keys (*owner override, 13 Nov: no locked doors and no key cards; every door opens by hand*) and breakable doors | 2 m interior doors, armoured vertical doors, shutter doors 4 to 10 m wide for vehicles, trap doors over ladders; **every window has an armoured shutter** (the commonest door-like block in every high-tech category) |
| **Defences** | None built in: bars, boarded windows, chain-link fences, a few bulletproof panes; the danger is the residents (section 2) | A core (70 to 90% of held places), turrets outside (median 1 to 4, p90 8 to 19), interior guns (median 0 to 4, p90 15 to 25), spawners (median 3 to 9), drones (1 to 2), troop transports (half of held places) |
| **Loot** | Everywhere in small amounts: 1 to 8 containers per 100 m² of lot, richest in clinics, shops and offices | Fewer places hold more: median 5 to 29 containers per place, richest in stations, trade posts and labs |

**Rule T1.** The tech level chooses, in order: the material palette (table above), the shape mix (Rule P6), the storey and corridor sizes (P1, P3), the room library (domestic and civic below mid tech; functional above), the light fittings, the door set, and whether defences exist at all. A mid-tech place takes concrete and steel in equal parts, 5 m storeys, 2 to 3 m corridors, mixed room kinds, and shutters on the outer windows only.

**Rule T2.** High-tech places close up: shuttered windows, armoured doors at zone edges (the existing airlock and blast-vestibule parts), and a core. Low-tech places are open and porous: many ways in (P4), many windows, and holes from decay. Ruins of a high-tech place keep their shutters, half of them jammed open.

---

## 4. Map layout

### 4.1 7 Days to Die: how places sit across a world

Measured on the hand-made world and four generated worlds (`Data/Worlds/<world>/prefabs.xml`, `map_info.xml`, `biomes.png`), counting POIs with a lot of 200 m² or more; parts, signs and street tiles left out.

| | Hand-made world (6.1 km) | Generated 6.1 km worlds (2) | Generated 8.2 km worlds (2) |
|---|---|---|---|
| POIs | 710 | 1,531 to 1,590 | 2,356 to 2,421 |
| POIs per km² | 19 | 41 to 42 | 35 to 36 |
| Nearest POI centre (p10 / median / p90) | 29 / 53 / 192 m | 34 / 61 / 140 m | 33 / 61 / 155 m |
| Nearest, wilderness POIs only (median) | 134 m | 137 to 141 m | 146 to 153 m |
| Share of POIs in towns | 53% | 79 to 80% | 77 to 78% |
| Towns (5+ POIs, each within 110 m of another) | 20 | 12 | 19 to 20 |
| POIs per town (p10 / median / p90) | 5 / 13 / 44 | 44 / 79 to 93 / 170 | 43 / 80 / 180 |
| Town extent (median, p90) | 244 m, 425 m | 750 to 820 m, 1.1 km | 640 to 680 m, 1.2 km |
| Town to nearest town (median) | 711 m | 1.2 to 1.3 km | 1.1 to 1.2 km |
| Lots (p10 / median / p90) | 625 / 1,764 / 3,600 m² | same | same |
| Tier mix (0 to 5) | 49 / 17 / 14 / 10 / 6 / 3% | 41 / 15 / 18 / 16 / 7 / 2% | 41 / 16 / 19 / 16 / 6 / 2% |

**Density by biome** (POIs per km² in generated worlds): the hardest biome (wasteland) 44 to 63; forest 33 to 42; burnt forest 32 to 34; desert 29 to 38; snow 32 to 43. Mean tier rises only a little in the hardest biomes (1.4 to 1.5 against 1.1 to 1.4): a biome's difficulty comes from the biome itself, not from harder places.

**How the generator builds towns** (`Config/rwgmixer.xml`, `Prefabs/RWGTiles/*.xml`):
- A town is a grid of **150 x 150 m street tiles**, each a road shape: dead end, straight, corner, T and crossroads. Each tile carries its own lots and is themed by its district: downtown, commercial, industrial, residential, country town, country residential, rural, an old-west style, and a gateway (the tile where a road enters; each gateway variant at most once per world).
- Township kinds are tied to biomes: country towns in forest, burnt forest, desert and snow; towns and cities elsewhere; the big city only in the hardest biome. Each kind has an outskirts share of rural district: 35 to 65% of its edge tiles.
- Districts have spawn weights (residential slightly favoured, 1.1 against 1) and neighbour rules: downtown never borders rural.
- Counts for the largest world preset: one to three big cities of 28 to 40 tiles; two to four cities of 7 to 14 in the hardest biome; one to four cities of 10 to 15; two to five towns of 7 to 8; three to six country towns of 5 to 6 (plus forest and burnt-forest ones of 4 to 6); one to three old-west hamlets of 2 to 3; 9 to 19 roadside stops; and 75 to 300 wilderness places of each of three wilderness kinds. Smaller presets scale these down (the smallest: 8 to 48 wilderness places of each kind).
- Choosing a POI for a lot scores it: a base of 1, plus a bias and its tier over 5, **divided by how many copies the world already has**, times a weight. Repeats are pushed down and harder places nudged up. A few kinds have a minimum count per world (fuel stations: 5).
- Some filler kinds are allowed only in one biome (rubble and craters only in the hardest biome).

**Rules for GalHack (M1 to M6).**
- **M1, towns are tiles of streets.** Our `Regions` town plan should lay a town on a grid of street tiles of about 150 m (a block of lots on each side of a road), each tile a road shape (end, straight, corner, T, cross) and a district. Districts: centre, commerce, industry, housing, edge (rural), and one gateway tile where each main road enters.
- **M2, sizes.** A hamlet 2 to 6 tiles, a town 7 to 15, a city 15 to 40 (0.3 to 1.2 km across). The commonest settlement holds 40 to 90 places; a hamlet 5 to 15.
- **M3, spacing.** Places in a town sit 30 to 60 m apart, centre to centre (lots 25 x 25 to 60 x 60 m); wilderness places 130 to 150 m from their nearest neighbour at the median, 220 to 250 m at p90. Towns stand 0.7 to 1.3 km from the nearest town. About 75 to 80% of places are in towns on a lived-in world, about 50% on an emptier one.
- **M4, density.** 20 to 40 places per km² across a whole lived-in map is the reference floor. Our worlds are planet-sized, so measure it per inhabited region, not per planet. The hardest biome gets about 1.3 to 1.5 times the average.
- **M5, variety pressure.** When choosing a family for a lot, divide its weight by (1 + copies already on this world) and add a small bias for higher-tier families. Give must-have kinds a minimum per world (a fuel stop, a clinic, a depot).
- **M6, districts by biome.** Tie settlement kinds to the world layer's climate and theme, and keep heavy districts (centre, industry) off the rural edge.

### 4.2 Empyrion: placement rules per planet

From 108 planets and moons (`Content/Playfields/*/playfield_static.yaml`, the `POIs` section; `+ExamplePlanet/playfield_static_template.yaml` documents the keys). Each planet lists place groups in priority order. Each entry has a count range, a faction, an optional terrain (land, water surface, under water), allowed or excluded biomes, near and avoid rules, drones and a respawn timer.

| Planet kind | Planets | Places per planet (p10 / median / p90) | Faction-held share |
|---|---|---|---|
| Starter planets | 6 | 94 / 104 / 131 | 64% |
| Temperate | 10 | 44 / 137 / 226 | 74% |
| Arid and desert | 7 | 23 / 104 / 225 | 73% |
| Snow and ice | 6 | 17 / 33 / 187 | 54% |
| Barren | 7 | 13 / 56 / 176 | 61% |
| Lava | 8 | 9 / 85 / 122 | 66% |
| Ocean | 2 | 267 (both) | 77% |
| Alien | 2 | 18 to 104 | 71% |
| Faction homeworlds | 20 | 10 / 22 / 76 | 93% |
| Moons | 25 | 1 / 44 / 98 | 37% |
| Homeworld moons | 11 | 7 / 10 / 95 | 52% |

- **Order of placement**: drone bases first, then places in list order (the most important first; a third carry an explicit "important" flag), then resources. Big places go first so they find room.
- **Control markers**: invisible marker places (lawless, infested, settled) are placed first and set the character of a region; other places then spawn near or avoid them. 247 entries anchor on the lawless marker alone.
- **Clusters**: a main place and its satellites. Auxiliary and defence places spawn 100 to 500 m from their main (median 200 to 350 m, p90 1.8 km).
- **Start**: places anchored to the player's start lie 0 to 3 km away (median 1 km) at the near edge of their band and 0.4 to 16 km (median 2.5 km) at the far edge.
- **Avoidance**: a place keeps 200 m to 6 km (median 1 km) from named others; control markers keep whole regions apart (up to 45 km).
- **Counts**: most entries are one place (median 1, p90 4). 16% of entries scale with planet size; 4% are command centres that launch base attacks.
- **Biome and terrain**: a third of entries restrict biome (mountains for some, flats, shores or craters for others); a tenth restrict terrain (on or under water).
- **Respawn**: 89% of places regenerate after 720 minutes, the rest after 360.
- **Creatures**: spawn zones cluster round wrecks, abandoned places and resource deposits (radius 400 to 500 m, full rate at the centre, half at the edge); safe zones round trading stations (rate 0 at the centre rising to 0.7 at 1 km). Drones and patrols: section 2.5.

**Rules for GalHack (M7 to M10).**
- **M7, clusters.** A faction's main place comes with 2 to 6 satellites (defence posts, depots, pads) at 100 to 500 m. Our `Regions` plan already links a town to its works; do the same for faction bases.
- **M8, markers before places.** Roll region markers (lawless, held, infested, settled) before places, then let families spawn near or avoid them. It is the same idea as our world layers, applied per region, and gives regions character instead of an even scatter.
- **M9, counts per planet.** The reference floor is about 50 to 140 places on a lived planet (moons about 40, homeworlds about 20 big ones), with 60 to 75% held by a faction on contested worlds and under 40% on moons. Our theme maximum and outlier share sit on top of this.
- **M10, near the start.** (Repealed, owner, 9 Dec: places near the bunker follow the same pattern rules as anywhere.)

---

## 5. Space

### 5.1 What Empyrion puts in space

From 96 space playfields (`Content/Playfields/*/space_dynamic.yaml`; 45 orbits, 51 deep-space sectors). An entry has a count range and a probability, so these are expected counts.

| | Orbit | Deep space |
|---|---|---|
| Places per playfield (p10 / median / p90) | 2 / 12 / 20 | 1 / 8 / 17 |
| Of which markers and pickets | about 4 corner beacons and one or two small defence posts | the same |

**Mix over all playfields (expected count):** faction space bases and pickets about 460; stations and trade posts 160; wreck groups (small craft, capital ships, broken bases) about 110; asteroid fields 78 (usually one per playfield); asteroid mining bases 38; capital vessels 47 (probability about 0.3 each); 185 one-block boundary beacons at the corners of a deep-space sector (plus and minus 10 km, so a sector is a 20 km box).

**Sizes (longest side, p10 / median / p90).** Satellites and defence platforms 18 / 50 / 78 m. Stations 62 / 122 / 186 m. Production bases and yards 48 / 108 / 202 m. Asteroid bases 86 / 134 / 242 m. Derelicts 26 / 138 / 276 m. Capital-ship wrecks about 100 m (p90 174 m). The largest single space place is about 450 m.

**Spacing.** Deep-space places sit on rings round the sector centre (radius 6 to 10 km in the documented example) or in boxes 1 to 2.5 km out. Orbit places use small ring radii (1.5 to 3.5, apparently in units of the planet's size; not confirmed). Probabilities: stations 0.9 to 1, vessels 0.3, most bases 1.

### 5.2 Compared with GalHack's space places

GalHack's list is in `docs/space-pois.md` (on `proto/batch2`) and `prototypes/poi-generator/data/orbit.txt`.

| | Empyrion (floor) | GalHack plan | Gap |
|---|---|---|---|
| Places per orbit | median 12 (about 8 real destinations) | 0 to 6 per orbit by tech and port; 6 to 12 per system | Our high-tech orbits (port A and B: 3 to 6) are **below** Empyrion's floor. Raise high-tech orbits to 6 to 10 destinations and add pickets, beacons and junk as minor objects that don't count. Low-tech orbits stay near empty (our tech rule). |
| Places per deep-space sector | median 8 | 15 to 30 sites per whole system | Fine, if a system holds several sectors' worth of space |
| Station size | 122 m median | M (60 to 150 m) to XL | Matches; keep stations M and up |
| Satellites, pickets | 50 m | XS (under 20 m) | Ours are smaller; make armed pickets S (20 to 60 m) |
| Asteroid bases | 134 m, long tunnels | `mining_outpost` | Build them M to L, corridor-heavy (50%+), cut into rock |
| Wrecks | about 100 m (capital ships), up to 276 m | `Derelicts.cs` about 30 m hulls (class S) | **Below the floor**: capital wrecks should be M (60 to 150 m) to L |
| Wreck share | about 1 in 8 of all space places | 35% | Ours is richer in wrecks, which suits salvage play; keep |
| Faction share | most bases and stations held | faction stations and pickets in `orbit.txt` | Matches |

**Rule S1.** Space places follow the high-tech room and corridor rules (P1 to P3, P5) with tighter service spaces: corridors 33 to 40% of floor in stations, 55% in asteroid bases, 60 to 70% in pickets and derelicts; headroom 4 m in stations, 2 m only in crawlways. For stations, section 9 (D8) now takes Underrail's share instead: median 20%, 10 to 35% (L68). **Rule S2.** Every held space place has turrets (median 2 to 6, p90 16 to 19 on stations) and spawners (median 6 to 8); derelicts have none inside but may carry a nest (section 2). **Rule S3.** Count markers and minor objects (beacons, buoys, junk) separately from destinations; in a busy orbit a real destination lies within 2 to 3 km of another.

---

## 6. Generator checklist

Ranges for the places agent to turn into generator settings and `LayoutCheck`-style checks. Each is a floor to meet or a band to fall in; ours may be bigger.

| # | Check | Low tech | High tech | Space |
|---|---|---|---|---|
| G1 | Headroom | 3 m minimum; 4 m in civic, shops, offices | 4 m minimum; halls 8 m+ | 4 m; crawlways 2 m (never on the main way) |
| G2 | Floor to floor | 4 m homes; 5 m civic and commercial; 6 m industry | 6 m | 6 m |
| G3 | Room area (median, band) | about 24 m²; 9 to 110 m² | about 90 m²; 36 to 400 m² | about 80 m²; 30 to 400 m² |
| G4 | Room narrowest span | 3 m minimum (bathrooms 2 m) | 6 m (closets and stores less) | 4 m |
| G5 | Corridor clear width | 2 m | 2 to 4 m | 2 to 4 m |
| G6 | Corridor share of floor | homes and shops 7 to 21%, rooms may open into each other (1.7); institutions 10 to 28% | 23 to 38% | stations 10 to 35%, median 20 (L68, D8); asteroid bases 55%; pickets and derelicts 60 to 70% |
| G7 | Big halls (over 100 m²) | 1 to 4 per civic place | 1+ per place | 1+ per station |
| G8 | Ways in | 2 to 4 homes, 3 to 6 offices and schools, 8 to 12 hospitals and police | 1 main, 1 vehicle, 1 to 2 service | 1 to 3 docks plus airlocks |
| G9 | Shape shares | cube 35 to 55%; slopes 15 to 20% with pitched roofs, 4 to 8% flat; thin parts 20 to 30% | cube 50 to 67%; slopes 15 to 23%; corners 4 to 10% | as high tech |
| G10 | Dressing per m² of room floor | 0.15 to 0.6 by room kind (P7) | about a fifth of that by count; 15 to 30% of floor covered | as high tech |
| G11 | Containers | 1 to 8 per 100 m² of lot; by room kind per P8 | 2 to 3 per 100 m² of floor; 5 to 30 per place | 2 per 100 m² of floor; up to 90 in stations |
| G12 | Lights | one per 11 to 15 m² lived, per 25 m² stores | strips and panels, 6 to 26 per place | as high tech |
| G13 | Encounters | section 2.10 | section 2.10 | section 2.10 at half density |
| G14 | Spacing on the map | town places 30 to 60 m apart; wilderness 130 to 150 m median | satellites 100 to 500 m from their main | real destinations within 2 to 3 km of each other in a busy orbit |
| G15 | Hidden features | excluded from G3 and G4; no hidden spawns or triggered rooms; 1 place in 10 with a secret cache | same | same |
| G16 | Below ground (share of floor, 1.7) | homes about a quarter; military 45 to 63%; labs about 75%; mines 85% and over | | |
| G17 | Windows per 100 m² of floor (1.7) | homes about 5; police 4; settlements 3; shops and hospitals 2; offices and industry 1; military, labs and mines none | | |
| G18 | Doors per room (1.7) | 1.4 to 2 | | |
| G19 | Room shape (1.7) | long side 1.3 to 1.7 times the short; halls up to 2 | | |
| G20 | Creatures in the plan (1.7) | none in plain homes, shops, industry and settlements (occupants come from the world's mix); special sites (labs, mines, military, hospitals, police) may carry their own | | |
| G21 | Loot by purpose (1.7) | richest in armouries and homes, then police, industry and settlements; offices, hospitals and labs about a third of a home's; schools the least | | |
| G22 | Vehicle spots (1.7) | only where the place's job had vehicles: about 2 at a fire station, up to 6 at a hospital, 1 at a house; none elsewhere | | |
| G23 | Room role (L1) | the role read from each room's contents equals the plan's role in 100% of rooms | same | same |
| G24 | Room size by kind (L6, L7) | inside the L6 pick band; nothing under 9 m² but closets, washrooms, cells and cabins | L6 bands grown by T1 | L6; cabins 10 to 15 m² |
| G25 | Tree and loops (L8) | 45 to 65% of rooms have one door; about 1 link in 10 closes a loop; at most 1 loop a level under 1,000 m² | same | same |
| G26 | Walk distances (L10) | every room within 25 m walk of a stair or way out; dead ends 20 m at most; no run over 50 m without a junction | same | same; corridor segments 9 to 15 m |
| G27 | Second way out (L12) | when any room is over 25 m from the first; at least half the plan's length away | same | a lock at each end of the spine |
| G28 | Depth in doors from the entry (L14) | guards and public rooms 0 to 1; quarters 1 or more; best cache 3 or more | same | quarters 2 or more |
| G29 | Adjacency (L15) | kitchen touches dining and a service door; mess within 20 m of quarters; store beside its workshop; armoury never beside cells | same, plus plant and emitters never beside quarters, corridors, stairs or doors | as high tech |
| G30 | Public share (L3) | 55 to 80% of depth where the public is served; 1 to 2 openings in the counter line | same | same |
| G31 | Vertical cores (L16, L18) | stairs at the same x and y on every floor, lowest to roof; core 15 to 30% of tall plates | one 2 x 2 m central shaft, plus one per wing or tower | short lifts between levels |
| G32 | Reach (L19, L20) | every level reached without a jump or building; squat-lander places by ramp or lift only | same | same |
| G33 | Furniture and paths (L22 to L24) | 0.12 to 0.4 pieces per m² in lived rooms; 1 m clear door to door; nothing within 1 m of a door; containers on walls in groups of 2 to 4 | same | same |
| G34 | Lights (L26) | lived rooms one each, or one per 10 to 15 m²; halls and stores one per 25 to 50 m²; corridors one every 6 to 12 m | same | same |
| G35 | Settlement layout (L28 to L34) | form by kind; plaza 20 to 40 m (hamlets), 40 to 80 m (towns); lanes 6 to 10 m, main streets 10 to 16 m; 90% of buildings or more within 20 m of a road, 6 to 12 m apart; cover 15 to 28%; wall towers 25 to 50 m apart | colonies as low tech | |
| G36 | Siting (L37 to L43) | settlement ground 3.5 to 15% slope, water in reach; neighbours at least 0.75 footprints apart, usually 1 to 2; 2 to 10 satellites within 1.5 to 2 footprints; road grade 12% at most | same | |
| G37 | Complex integrity (L45 to L50) | every open port capped; every room reached after damage (flood fill); dead ends end in rooms; in hub plans every route reaches the hub within 2 turns | same | same |
| G38 | Loot by depth (L55 to L58) | 60 to 80% of loot value in the farthest third by walk (markets and trade stations: no zone over 40%); about 1 container per 10 to 15 m²; lobbies, corridors, stairs and yards 2 at most | same; density by G11 | same |
| G39 | Encounters by depth (L59 to L61) | per m², the deepest third holds 60 to 100% of the first third's count; its tough share is twice the place's; 1 room in 5 quiet | same | same |
| G40 | Space modules (L65 to L68) | | | one node per 2 to 4 modules; levels about 650 m² with 6 to 9 rooms of one programme; lock rooms 4 to 9 m²; corridors 10 to 35% |

## 7. The standard a redone place must pass

A place type is redone from `data/place-types.txt` (what it has, its size ranges, relations; never positions) and passes all of these before its old plan is deleted:

| # | Standard | Proved by |
|---|---|---|
| R1 | Real proportions between the parts, scaled to our worlds; what a body or a craft uses stays true size (rooms, doors, ceilings and stairs for people; runway and taxiway widths, aprons, pads and hall doors for the biggest craft that uses the place); every part inside its type's range (P1, P2) | PoiTest Scale |
| R2 | The study's rooms and flows, a guarded core vault and hidden rooms (section 2), no locks or key cards | PoiTest Standard, Hidden, NoLocks |
| R3 | Everything agrees with its neighbours: nothing in or against a wall, no yard object on a building or laid ground, every door and bay reachable | PoiTest Yards, Roads, Coherent |
| R4 | Furnished interiors, no bare shells | PoiTest Patterns |
| R5 | Nothing bespoke: every spawn its own arrangement, counts, sizes and room plans; no fixed coordinates, no text | PoiTest Fresh |
| R6 | Takes plating and welds on the 1 m grid | BuildTest on the place |
| R7 | Holds the frame budget (16.7 ms) and doesn't pop in: its layout's share of new-world load is zero (a sketch only), its buildings stand up off the main thread | PoiTest TypeSizes (sketch cost), StartTest load line, PlacePerf |
| R8 | Rooms read as their purpose: a programme first, the role read from contents, sizes in band (L1 to L7) | G23, G24, G30, measured in the redo's proof (lessons-check.md) |
| R9 | Circulation a person would build: a tree with few loops, short walks, two ways out, depth by role, stacked cores, every level on foot (L8 to L21) | G25 to G29, G31, G32 |
| R10 | Dressed and lit by purpose, with clear paths (L22 to L27), and laid out by the lessons from rooms we built (L70 to L83; their checks are written with the redo). Ceiling lights symmetrical about each room's centre and evenly spaced (owner, 16 Dec: "yes, same rule for lights everywhere"; craft-design-rules.md section 4) | G33, G34; the symmetry check of F10 "One rule lights every room" |
| R11 | Settlements laid out and sited by kind (settlement kinds only; L28 to L44) | G35, G36 |
| R12 | Depth pays: loot and toughness rise with depth, nothing cut off (L45 to L62) | G37 to G39 |
| R13 | Section 9's picks followed, nothing section 10 drops, space places by L65 to L69 | G40 and a read of the place against sections 9 and 10 |

---

## 8. Rules from all the lessons

Added 14 Dec 2026 on the owner's word ("Yes, start it"; decisions.md, "Build rules come from every lesson"). Each rule gives the range its sources share, cites each source, and says whether it has several sources, one, or rests on an owner ruling. Sections 1 to 7 still stand; a rule here that refines one of them says so. Owner rulings win over any lesson (section 10). Where sources differ, section 9 gives both figures and Planning's pick.

**How sources are cited.** Lessons files by number, all in the floor-plan reference folder: 01 civic, 02 housing and commerce, 03 industry and transport, 04 sealed places, ships and eras, 06 fuel stations, 07 ports, 09 Empyrion ship plans, 10 7 Days to Die prefabs, 12 layout digest (by place type and its generator rule, as "12 school r5"), 13 Kingdom Come, 14 Project Zomboid, 15 and 18 SpaceEngine, 16 Underrail, 17 Dwarf Fortress, 19 RimWorld (by rule, as "19 r11"). § is a section of a real-plan file. "cdda" is `research/cdda-mapgen.md` with `floorplan-refs/cdda-poi/README.md`. "lc" is lessons-check.md. 05, 08 and 11 hold pictures, image lists and data pointers and give no rules; 15 gives world classes only and bears on places through slope and water.

### 8.1 Room programmes and room roles

- **L1. A room is what stands in it.** Its role is read from its fittings, never from a label. The highest-ranked fitting decides; a bed decides outright. Proof: the role computed from the contents equals the role the plan meant, in every room. Several sources: 19 r1–3; 1.7 and cdda (rooms named by their furniture); owner (decisions.md, "Rooms have a purpose").
- **L2. A programme comes before a plan.** Every place type lists the rooms it needs, how many, and which must touch, before any room is placed. Rooms are drawn by weight with caps. Several sources: cdda (no programmes is its gap); 19 r24; 16 r8; the room table of every type in 12; owner (decisions.md, "Layouts guide the room recipes").
- **L3. Public in front, service behind.** Where a place serves the public, the public part takes 55 to 80% of the depth from the front door. A counter line divides it from the staff side, with 1 or 2 openings. Several sources: 02 §6 (sales 75–80%), 02 §8 (front of house 60%), 12 shop r5 (55–75%), 12 restaurant r2 (55–65%), 12 gas station r5 (60–75%), 12 office r6 (one pass-through).
- **L4. Three zones.** Public, staff and secure. Public never touches secure. The way into secure runs through staff space, by 1 or 2 doorways. Several sources: 01 shared rules; 12 prison r3 (at most 2 doorways, each past a control station); 12 office r6–r11; lc city_police (cells never off the lobby).
- **L5. Crews sleep together, leaders alone.** Bunk rooms or cell rows for crews and workers; single rooms for leaders. About 3 m² of quarters per 1 m² of mess, and one shared washroom per quarters block, never one per cell. Several sources: 19 r7–8; 16 r8; 01 §6 and 12 prison r5–6 (cells round a dayroom).

### 8.2 Room sizes

**L6. Room sizes by kind.** Each kind falls in the shared band. Sizes are floors, never caps; high-tech rooms grow by T1. Rows marked * have one source or no agreement; section 9 settles those.

| Room | What the sources say | Shared band | Pick |
|---|---|---|---|
| Bedroom, quarters | 14 m² (14 r15); 16–30 (12 house); 15–36 (16 r7); 25 target, 16–30 by rank (19 r7, r10) | 14–30 m² | 14–20 homes; 16–30 leaders (D5) |
| Two-bunk cabin | 10.5 (04 §1); 7.5–12 (04 §5); 15 residential cell (16 r7) | 8–15 m² | 10–15 m² |
| Bathroom, private | 6 (14 r15); 6–12 (12 house) | 6–12 m² | 6–9 m² |
| Washroom, shared | 21–32 (16 r7); 24 (12 prison) | 21–32 m² | 21–32 m² |
| Kitchen, home | 18 (14 r15); 20–42 (12 house) | 18–42 m² | 18–30 m² |
| Living room | 31 (14 r15); 30–49 (12 house) | 30–49 m² | 30–42 m² |
| Office | 30 (14 r15); 18–48 (16 r7); 9–36 (12 office) | 12–48 m² | 16–30 m² |
| Mess, dining hall | 24–81 (16 r7); 24–80 (19 r7); 100–144 (12 prison) | 24–81 m²; institutions to 144 | 24–81 m² |
| Classroom | 55–62 (01 §3); 36–70, usually 64 (12 school); 97 (14 r15) | 55–97 m² | 56–64 m² (D3) |
| Prison cell | 7 (01 §6); 12 (12 prison); 15 (14 r15) | 7–15 m² | 9–12 m² (D4) |
| Clinic, ward | 30 per bed bay (19 r10); 30–63 (16 r7); ward 30, exam 20 (12 hospital) | 20–63 m² | 20–36 m² |
| Store | 15–76 (16 r7); 12–24 (12 military); 20–120 stockroom (12 shop) | 12–76 m² | 12–64 m² |
| Workshop | 28–83 (16 r7); 30–128 annex (12 utility); 25 or more (19 r22) | 28–83 m² | 28–83 m² |
| Plant, power* | 17–27 (16 r7); 100 (19 r22); 36 (12 military) | none | by emitter (D17) |
| Lab* | 32 module (03 §10); 81 (19 r22) | none | 32 m² modules, joined (D17) |

- **L7. Nothing under 9 m² but closets, washrooms, cells and cabins.** Under 9 m² a room reads cramped. No lived room has a side under 3 m. Several sources: 19 r5 (cramped under 9, ordinary from about 21, spacious from about 40); P2 (low-tech median 24); 12 house r8; G4.

### 8.3 Adjacency and circulation

- **L8. A tree with few loops.** Most rooms are leaves off a spine. 45 to 65% of rooms have one door; the mean stays 1.4 to 2 doors a room (G18). About 1 link in 10 closes a loop; a place under 1,000 m² has at most 1 loop a level. A corridor over 30 m gets a cross link. Several sources: 16 r4 (53% one door; one loop a level at most); cdda (1 edge in 10); 12 house r6 (one door each, no loops); 12 hospital r6; 12 school r4 (loop past 30 m); 12 military (buried plans are dead-end trees); 1.7.
- **L9. Corridor widths.** Walked corridors are 2 m clear at least (our door; G5). Public buildings' halls 3 m. Station and high-tech spines 3 to 4 m. Several sources: 01 (1.8–2.4; hospitals 2.4–3.0); 12 school r3 (3 m, 2–4); 12 hospital r3 (3 m); 16 r5 (2.4, 3.2, 4.1); 12 futuristic types (2–4; spines 4). Narrower real figures fall under our door (D1).
- **L10. Short walks.** Every room lies within 25 m walk of a stair or way out. Dead-end corridors run 20 m at most. No corridor runs over 50 m without a junction. Station corridor segments run 9 to 15 m between junctions. Several sources: 12 school r4, r7 (25 m; 50 m); 12 hospital r7 (a stair every 25–30 m); 02 §2 (dead end 20 m); 16 r5.
- **L11. Circulation share.** Corridors take about 20% of floor in homes, shops and stations, in a band of 10 to 35%. High-tech planet places keep 23 to 38% (G6). Several sources: P3; 16 r5 (0–50%, median 20); 1.7 (7–28%).
- **L12. Two ways out, far apart.** A place with any room over 25 m from its first way out has a second, at least half the plan's length from the first. A sealed place has a lock at each end. Several sources: 16 r10; 04 §1 (2 exits a module), §2, §5 (two stair towers on opposite sides); 01 §9 (far-end escape shaft); 02 §1 (2 stairs far apart); 12 school r7; 12 military r11 (escape hatch 15 m off or more).
- **L13. Ways in by kind.** Homes have 2 to 3 outside doors. A public building has one public door and at least one service door; an institution adds a staff door. Several sources: 14 r19 (2); 12 house r10 (2–3); 01 shared rules (public, staff, service); 12 shop r7, r13 and 12 restaurant r7 (main plus rear service). Agrees with P4 and G8.
- **L14. Depth by role, counted in doors from the entry.** Several sources: 16 r9, r12; 19 r11; 12 office r11 (3 doors to the vault); 12 prison r3; 01 §1.
  - Guards, checkpoint, armoury: 0 to 1.
  - Public rooms: 0 to 1.
  - Quarters: 1 or more; 2 or more in stations.
  - Clinic and cells: central, in the middle third.
  - Best cache: 3 or more, in the farthest third (L55).
- **L15. Rooms that touch, and rooms that never do.** Several sources on each line.
  - The kitchen touches the dining room and a service door (12 house r8, 12 restaurant r4–5, 02 §8, 12 prison r10).
  - The mess lies within 20 m of quarters (19 r11; 16 r8).
  - A store sits beside the workshop or process it serves (19 r11; 03 process line; 12 utility r11).
  - Service routes never cross living or clean rooms; the galley stays off through-traffic (19 r11; 01 §2, §5).
  - Plant and emitters never sit beside quarters (04 §4; decisions.md, "Drives and generators give off radiation").
  - The armoury sits far from cells (19 r11; 12 prison r10).

### 8.4 Storeys and vertical links

- **L16. Vertical cores first, stacked.** Stairs and shafts are placed before rooms, at the same x and y on every floor, each running lowest floor to roof. On tall plates the core takes 15 to 30% of the floor. Several sources: cdda; 12 house r7; 12 office r8; 12 hospital r7; 02 §1 (core 20–30%); 12 skyscraper r4 (10–14 m core on 30–40 m plates).
- **L17. Ground floors that serve the public stand taller.** 5 to 6 m there; 4 m above. Our 4 m storey covers every source's homes. Several sources: 02 (shops 3.3–3.6, offices 3.9–4.2, homes 2.7–3.0); 12 shop r3 (4–6); 12 precinct r5 (4–5); 12 restaurant r2 (4). Agrees with G2.
- **L18. High-tech places climb by shafts.** One central 2 × 2 m shaft with a ladder or lift, plus one per wing or tower. Station levels join by short lifts. Several sources: 12 comms, dark site, factory, military and shipyard; 16 r1, r15.
- **L19. Every level is reached on foot.** By stair, ladder, ramp or lift; never by a jump or a gap the player must build across. Several sources: 12 mine and 12 farm (both flag references that fail this); 12 ruin (one reference needs a jump). **Summit caches (owner, 14 Dec: "Both. Variety! secrets! Reward exploration!"):** every level is still reached on foot, but a few ruins (about 1 in 5 of those with a roof or summit) put their best cache where only building or a jump reaches it.
- **L20. Gravity sets the climb and the height.** Squat-lander places use ramps, single levels and lift platforms, never stairs or ladders; inside their core structures the culture decides. Height follows gravity: no skyscraper cities on high-gravity worlds, taller buildings on light worlds, megastructures exempt. Owner rulings (decisions.md: "Fittings are sized to the makers' body", "High-gravity worlds have no cities as we know them", "Megastructures are exempt", "Low gravity lets buildings stand taller").
- **L21. Tall towers change floor by floor.** Partitioned floors carry 8 to 16 units of 5–7 × 4–8 m round a 2 to 3 m ring corridor, with 7 to 8 m corner suites. Every 3 to 6 storeys an open-plan floor replaces them. The best loot is at the top. One source (12 skyscraper r5, r7, r12; lc city_tower). **Stairs: both (owner, 14 Dec: "Can't we have both?"):** each tower rolls its stair, unbroken top to bottom (02 §1) or broken every 3 to 5 floors so the climb crosses the floor (12 skyscraper r9); a ruin's damage can cut either.

### 8.5 Dressing density

- **L22. Furniture density.** Lived rooms carry 0.12 to 0.4 pieces per m² of floor, one piece per 2.5 to 8 m². Several sources: P7 (0.2–0.5 lived); 19 r33 (a sixth to two-fifths of cells); 12 precinct r19 and 12 military r16 (1 per 8 m²).
- **L23. Clear paths.** A path at least 1 m clear runs from every door to every other door in a room. Nothing stands within 1 m of a door. Corridors stay clear at full width. Several sources: 12 precinct r19; 12 house r15; 12 hospital r17; 12 gas station r23.
- **L24. Containers stand against walls.** In groups of 2 to 4, at room ends and corners. Never mid-room, in corridors or on open floor. Several sources: 12 house r15; 12 utility r14; 12 military r15; 12 outpost, trade station and shipyard.
- **L25. Corridors get cheap dressing.** Under 0.1 pieces per m² (P7): low slopes along the four corners, a light flush with the ceiling, full clear width kept. P7 and an owner ruling (decisions.md, "Rooms have a purpose; corridors get cheap dressing"; craft-design-rules.md §4).
- **L26. Lights.** Lived rooms: one a room, or one per 10 to 15 m². Halls, works and stores: one per 25 to 50 m². Corridors: one every 6 to 12 m. Several sources: P7 and G12; 12 house r13; 12 skyscraper r13 (1 per 10–12 m²); 12 school r16 (corridors every 8 m, big rooms 1 per 40 m²); 12 factory (25 and 40 m²); 12 utility r17 (20–50 m²); 12 military r17 (6–8 m underground); 12 mine (12 m on spines).
- **L27. Wall pieces and floor pieces.** Pieces against walls come as a count per 10 m of wall; free-standing pieces as a count per 100 m². A place is made of rooms first; each room then picks its pieces. One source (19 r32–35).

### 8.6 Settlement layout

- **L28. The form follows the kind.** Several sources; 19's own comparison agrees (D7).
  - Hamlets, colonies and market towns: plaza first, buildings round it (01 Addendum A; 13 r11–16; lc survivor_hamlet; 12 city/colony).
  - Villages: one street, buildings along it (13 r11).
  - Modern towns: a street grid (14 r1–4; 4.1).
  - Faction bases and camps: blocks first (19 r12–14).
- **L29. Plazas.** Hamlets and outposts 20 to 40 m on the short side; towns 40 to 80 m; cities up to 80 × 120 m. Market stalls 3 × 3 m on 3 m aisles. Several sources: 01 Addendum A (40 × 60 to 80 × 120; stalls); 03 city forms (market squares 40–80 m, colonial plazas 100–130 m); 02 Castles (caravanserai courts 20–50 m).
- **L30. Streets.** Town lanes 6 to 10 m; main streets 10 to 16 m; roads between places 4 to 6 m; paths 2 m. Several sources: 14 r1–4 (6, 8, 10–16); 12 city/colony and lc survivor_hamlet (6–10, paths 2); 13 r7–10 (4.5); 19 r46 (1.6–6); 03 city forms (6–12).
- **L31. Blocks and lots.** Town blocks run 70 to 115 m by 35 to 115 m. Dense lots are about 16 × 26 m; outskirts and rural lots about 42 × 42 m (D6). Buildings cover 15 to 28% of a lot or village. Front setbacks run 4 to 12 m. Several sources: 14 r1–8 (blocks 113 × 68; lots 16 × 26; 20% cover; 9 m setback); 03 city forms (blocks 70–113 m); 10 (42 m lots); 12 house r1 (15–25%; 8–12 m); 12 school r1 (4–6 m); 13 (17–28% cover).
- **L32. Buildings face the street.** 90% or more stand within 20 m of a road, 6 to 12 m apart. Several sources: 13 r11–16 (95% within 20 m; 9–12 m apart); 12 city/colony (lanes 6–10 m); 14 r5–8.
- **L33. Settlement sizes.** A hamlet has 7 to 14 buildings; a village about 47 over about 240 m; a market town 106 to 153 over 440 to 550 m. One source for villages and towns (13 settlement ladder); lc survivor_hamlet for hamlets.
- **L34. Walls and gates.** Where a settlement or compound is walled, its towers stand 25 to 50 m apart. One main gate faces the road, 2 to 6 m wide; an inner gate sits offset from the outer. About 1 hamlet in 3 is walled; market towns are. Several sources: 02 Castles (30–50 m); 12 prison r13 (25–35 m); 04 §8 (offset gate); 12 military r3 (4–6 m); 12 utility r2; 13 r11–16; lc survivor_hamlet.
- **L35. Faction bases build in blocks.** About half the blocks are buildings, a third farms and a sixth power. Defences stand on the edge; one open path is kept through. Outposts are about 30 × 30 m. One source (19 r12–20); it agrees with Empyrion's turret rings (S2, 1.3) in putting the defence outside.
- **L36. Towns have an underground.** Sewer mains run under the streets with an access every 30 to 50 m. Under bigger towns, metro tunnels have a junction about 1 segment in 3 and a dead end about 1 in 7. Several sources: owner (decisions.md, "Every town on a once-inhabited world has an underground"); 03 §6b, §12 and drainage (inlets every 30–50 m); 16 r13–14.

### 8.7 Siting and spacing on the map

- **L37. Gentle ground near water.** Settlements sit on slopes of 3.5 to 15%, within reach of water. Several sources: 13 r1–6; 17 r2, r4; 15 (water and slope by world class).
- **L38. Clusters with real wilderness between.** Settlement zones take 25 to 30% of the land and clump (Clark-Evans R about 0.6). 75 to 80% of minor places sit in or by a settlement. Several sources: 17 r6; 4.1; 13 (dense inside a cluster; D15).
- **L39. Spacing scales with size.** Neighbouring settlements stand at least 0.75 footprints apart, usually 1 to 2. On our worlds that puts villages 0.4 to 1 km apart and towns 0.7 to 1.3 km. Several sources: 17 r5; 13 r6 (357–956 m, median 672); 4.1 M3.
- **L40. A seat and its satellites.** Each major place has 2 to 10 satellites within 1.5 to 2 footprints, or 100 to 500 m. Several sources: 17 r7 (1:4 to 1:10; 1.5–2 footprints); 4.2 M7 (2–6 at 100–500 m).
- **L41. Hostile ground keeps settlements away.** Ground held by enemies or dangerous wildlife blocks civil sites above a set level. Several sources: 17 r3; 4.2 M8.
- **L42. Big things first.** The biggest and most important places go first, then satellites, then roads, then scatter. A place that fails its checks is thrown away and rolled again. Several sources: 19 r44; cdda (pass order); 13 (largest first); 4.2; 17 r12–13.
- **L43. Roads.** A tree plus a few loops. Grade median 6%, never over 12%. Every settlement is a junction. Several sources: 13 r7–10; 17 r9–11; cdda.
- **L44. Landing clearings.** 9 to 25 m across, paved at bases. One source (19 r40); pads in 12 shipyard and 12 city/colony agree.

### 8.8 Dungeons and complexes

- **L45. One of four plans, picked by the plot.** Spine, ring, hub, or a compound of detached blocks; a cross only on large plots. Several sources: 12 factory (spine 3 in 6, ring, compound, cross); 12 military (spine, hub, ring, hall); 12 outpost (radial or linear, 3 and 3); 12 shipyard (loop or spine); lc complex plan pattern.
- **L46. Built from a kit at typed ports.** A complex is a kit of room modules in a few sizes, joined at typed ports along a spine. Every open port is capped. Several sources: 04 common pattern; cdda (typed sockets; shells with nested chunks); 16 r3 (one repeated module shell); 19 r23–24 (rooms split by weight, 10% pruned, neighbours merged into halls).
- **L47. Complex rooms are 5 × 5 m clear at least.** One source for the figure (19 r22); G4's 6 m high-tech span agrees.
- **L48. Routes funnel to the centre.** In a hub plan every route reaches the hub within 2 turns. Several sources: lc vharn_outpost; 12 military (every route through one centre); 12 dark site (movement funnels inward).
- **L49. Dead ends end in a room.** Never in a blank wall. Several sources: 12 dark site; 12 military r14; 12 office r10; cdda (every open end capped).
- **L50. Nothing is cut off.** After ruin damage every room is still reached: flood-fill every site, and damage never removes the last route. The one allowed cut is a collapse splitting a town's underground (decisions.md). Several sources: cdda (decay never on circulation; flood fill); 19 r25; 12 office r17 (stair kept whole); 12 parking r16 (re-roll a hole that breaks a route).
- **L51. A sealed entry is a chain.** Entry, dogleg, a lock or decontamination room of 6 to 9 m² between two doors, then the spine; an escape shaft at the far end. Several sources: 01 §9; 04 §4; 12 military r11; lc bunker.
- **L52. A sanctum ends one approach.** One 2 m route of 10 to 34 m with at most 2 bends, dead-end branches off it. One source (12 temple; lc precursor_vault).
- **L53. Alien warrens are radial.** Chambers round a central void, 3 to 6 m apart, on tunnels widened to 2 m for our door; shafts every 20 to 30 m. One source (02 alien and analogue; lc alien).
- **L54. Mines.** Levels every 30 to 60 m. Drifts 3.5 to 5 m wide. Crosscuts every 30 to 60 m. A second shaft 100 to 300 m off. One source (03 §9; lc abandoned_mine).

### 8.9 Encounters and loot by depth

- **L55. The best loot is deepest.** 60 to 80% of a place's loot value lies in its farthest third by walk from the entry. The best cache is a dead-end room one past the hardest fight (E9). Markets and trade stations may spread it instead, with no zone over 40% (D9). Several sources: 12 church (basement 50–90%), farm (cellar), factory (farthest from the gate), military r14–15 (60–70% in the farthest 2 rooms), office r11, outpost (70–80% deep), dark site (value rises inward), temple; lc vharn_outpost; E9.
- **L56. Depth or height, one per site.** The farthest point is either the deepest room below ground or the top of the highest climb. Each site picks one. Several sources: 12 utility r15; 12 ruin (summit cache in 4 of 6); 12 gas station r18; 12 skyscraper r12; E7.
- **L57. Where loot never goes.** Lobbies, plaza floors, corridors, stairs, open yards and planting beds hold 2 containers at most. Stores are densest, one container per 3 to 4 m². Several sources: 12 office, hospital, medical, trade station, farm and school; 12 shop (1 per 3 m²); 12 precinct and military (1 per 4 m²).
- **L58. Low-tech loot density.** About one container per 10 to 15 m² of floor. Several sources: 12 school, hospital, precinct and restaurant; 12 military (surface 1 per 15). Within G11.
- **L59. Deeper means tougher, not busier.** Encounters per m² stay level or fall by up to 40% with depth; the tough share doubles in the deepest third (E7). Several sources: 16 r16; E7; 12 military r18 (D12).
- **L60. Guards hold the way in.** Guard posts sit 0 to 1 doors from the entry, at counter gaps, stair heads, wing entrances and hubs. A turret post of 3 to 4 m holds 1 guard. Several sources: 16 r9, r12; 19 r11, r21; 12 prison r9; 12 office r18.
- **L61. Quiet rooms.** At least 1 room in 5 holds no threat (E3); threats are set per room. Several sources: E3; 19 r27.
- **L62. Real enemies may lie in wait.** A threat may rest in the next room, there from the start; it wakes by sight, noise or harm, never by a trigger. 19 r28, r31 and an owner ruling (decisions.md, "Only real enemies").

### 8.10 Tech level and era

- **L63. Era picks the kinds and the materials; the programme rules hold.** The same zones, depth and adjacency rules serve a farmstead and a hydroponics block. Room sizes grow with tech (T1; D11). Several sources: 19 r17; 02 §3 (houses by era); 04 §7 (medieval village); 13; T1.
- **L64. High-tech halls are ribbed.** Big halls take columns, ribs or pillars every 4 to 8 m in place of walls. Several sources: 12 city/colony (column grids), outpost (ribs 4–6 m), medical (pillars 6–8 m), temple (4–6 m), parking garage (4–7 m).

### 8.11 Space places

- **L65. Stations are trees of modules.** Nodes are 5 to 7 m with up to 6 ports; one node per 2 to 4 modules. Each level or ring holds one programme round one lift: about 650 m² and 6 to 9 rooms. Several sources: 04 §6 (one node per about 3 modules); 16 r1–3; lc space row.
- **L66. A lock between outside and spine.** Every sealed place enters through a lock room of 4 to 9 m², between the arrival hall and the spine, with a second lock at the far end (L12). Locks open by hand. Several sources: 16 r10–11; 04 §1 (cold lobby), §2; 01 §9 (decontamination 6–9 m²); 1.8.
- **L67. Station sizes.** An outpost 1,400 to 3,600 m²; a town 4,900 to 8,200 m²; a city 15,000 to 22,000 m². One source (16 r2).
- **L68. Station circulation.** Corridors take about 20% of floor (10 to 35%); the central passage is 2 m at least. Several sources: 16 r5; 04 §6 (1 m passage, under our door) (D8).
- **L69. Where space places sit.** Deep-space sites lie in the outer disc and among clumps of small bodies; rogue bodies are rare. One source (18 r28, r31); applies within S3.

### 8.12 Ship and station interiors

Craft follow craft-design-rules.md: rooms, corridors and devices in its section 4; moving about, docking and decks in its section 7. These are the figures the place lessons add, for that file to weigh. They are not craft rules here.
- Bulkheads every 10 to 25 m; two stair towers on opposite sides; engine rooms 8 to 12 m high (04 §5).
- Capital-vessel interiors run corridor-like, with 4 m corridors and 6 m wide rooms; small craft are cramped at 1.5 m (09). Our 2 m door is the floor.
- Crew cabins 2.5 × 3 to 3 × 4 m (04 §5); two-bunk cabins 3 × 3.5 m (04 §1); quarters 15 to 36 m² (16 r7). Bunk rooms for crews, single rooms for leaders (19 r8). The mess within 20 m of the bunks (19 r11).
- Engines and generators stay out of foot traffic (decisions.md, "Drives and generators give off radiation"; craft-design-rules.md §5).

### 8.13 Layout lessons from rooms we built

Added 28 Dec 2026 on the owner's word (decisions.md, "How today's places look isn't worth much effort"): what mending today's places and building the wide frigate's rooms taught goes into the generator. L79 to L83 were added 1 Jan 2027, from the frigate's bay. The frigate's rulings were given on a ship; that they hold for places too is Planning's reading.

- **L70. Each piece says which of its sides stand to a wall.** The side is stored with the piece, and one placing rule turns and sets every piece by it, whichever step places it. Glass, a railing or a door isn't a wall; a window behind something low is fine. The decoration library's own pieces carry their sides too, not only the blocks. Seen: showers and lockers the wrong way round; the library's shelves, cabinets and desks have no sides stored yet (28 Dec).
- **L71. Furnish round the room's main piece, then add what every room of the kind needs.** The main piece goes first and never gives way. A console or the like takes a free spot by a wall, else a lesser piece's (shelf, cabinet, locker, crate, bin, plant). If it finds no spot, or would block the way to another piece, the room is furnished again round it. Seen: a console put where a control desk stood; furnishing again brought consoles with no spot from about 1 in 10 to about 1 in 900 in the designer's trial, on different sets of places.
- **L72. The furniture set follows the room's purpose** (refines L1). A theatre gets its tables, a locker hall its lockers, in numbers that suit the room. Seen: a hall planned with rows of lockers, furnished with tables and cots.
- **L73. Beds in the open lie two rows together, heads touching, with an aisle between pairs.** Rows all facing one way leave every head bare and fit fewer.
- **L74. Seats, tables, windows and lamps share one centre line.** No column stands in the middle of a view, and no seat faces a column. Owner, on the frigate's lounge (decisions.md, "The wide frigate's dressed rooms are turned down, all of them").
- **L75. A room is sized from what stands in it, with its paths** (L23). If it comes out bigger, shape it with blocks or shrink it, never fill it with clutter. Owner, on the frigate (decisions.md, "The wide frigate's outside is good; its inside is too big and empty"; "An empty room gets its interest from blocks, not from more furniture").
- **L76. No room for a trope.** A room that has nothing to do in it isn't made; what it held joins a room that has. Owner, on the frigate's comms room (decisions.md, "No room is given to a trope that serves no purpose").
- **L77. One step furnishes a room, and what goes with a piece is set after it.** Furniture is placed once; then the sleeper in the bed, the loot in the locker and the person at the desk, from where the piece ended up. Seen: the plan's beds moved or taken out after their sleepers were placed, 400 of 3,541 lying out of bed; a gang's locker set on somebody's spot.
- **L78. Every piece is still reached with everything in place** (refines L23). A person walks from the door to the side each piece is used from, measured once the last piece is in, whichever step put it there. Seen: a cabinet shut off by a console in about 30 of 869 rooms (the designer's trial).
- **L79. Posts first, then what goes between them.** A wall's pillars are set out before its doors, windows, cabinets and containers, and the gap between two pillars is a width those fit. A pillar never comes down on a door or a window. Seen, 31 Dec and 1 Jan 2027: pillars made thicker after the frigate's bay was furnished came down over a small door and shut two containers' doors.
- **L80. A big door has a whole block of frame on each side, alike left and right,** and a pillar may be that frame. Owner, on the frigate's bay (31 Dec: "Can this door be moved one block to the right so we can have a single block outline on both sides?"); that it holds for other big doors is Planning's reading.
- **L81. Pillars and the beams they carry are whole blocks of one width,** straight up to the ceiling; the slope between wall and ceiling lies between them. Owner, on the frigate's bay (decisions.md, "The frigate's bay has pillars and rafters of whole blocks"); that it holds for other halls is Planning's reading.
- **L82. When two things clash, move one; don't build round it.** Seen: a block arch built to carry a pillar over a small door stood a metre out and hid a lamp; moving the door one block cured it. What goes with a piece (its floor line, arrow, sign and lamp) moves with it.
- **L83. A later step leaves an earlier step's work whole.** After walls, pillars or paint change, every door is opened, every container used and every sign and lamp looked for again (with L78). Seen: the bay's colours painted out its parking outlines; its new pillars shut the containers, which the checker caught and the picture page didn't show.

## 9. Disagreements side by side

Planning's picks lean on the source closest to that kind of place: real plans for real building types, Underrail for stations, Kingdom Come for villages, Zomboid for modern towns. None of these goes to the owner.

| # | Topic | Figures | Pick | Reason |
|---|---|---|---|---|
| D1 | Corridor floor | 1.2–1.5 m (02 §2); 1.8 m (01, 04 §1); 1.2–2 m (04 §5); 1 m (04 §6); 2.4–4.1 m (16 r5) | 2 m (G5, L9) | Our door is 2 m wide; one width rule |
| D2 | Hospital corridors | 2.4–3.0 m (01 §5); 3 m (12 hospital) | 3 m | The real plan's top, on our 1 m grid |
| D3 | Classroom | 55–62 m² (01 §3); 64 (12 school); 97 (14 r15) | 56–64 m² | Real plans |
| D4 | Prison cell | 7 m² (01 §6); 12 (12 prison); 15 (14 r15) | 9–12 m² | Real plan, raised to our 3 m span |
| D5 | Bedroom | 14 m² (14 r15); 16–30 (12 house); 25 (19 r10) | 14–20 homes; 16–30 leaders | Zomboid's town is real-scaled; RimWorld's figure is a rank target |
| D6 | Lots | 16 × 26 m (14 r5); 42 × 42 m (10) | 14 in town cores; 10 at the edges and in the country | Zomboid matches real towns; 42 m suits open ground |
| D7 | Settlement form | plaza first (01, 13 towns, lc, 12 city/colony); street (13 r11); grid (14); blocks (19 r12) | by kind (L28) | Each source is closest to its own kind |
| D8 | Station circulation | 33–40% (S1, Empyrion); median 20% (16 r5) | 16 for stations; S1 for asteroid bases, pickets and derelicts | Underrail is the station source |
| D9 | Loot spread | one deep cache (E9; most 12 types; lc); spread with the best item walled in (19 r26); spread or hoard (12 trade station) | deep by default; spread for markets and trade stations; a walled-in best item is a hidden room | Most sources agree with E9; hidden rooms stay (decisions.md) |
| D10 | High-tech loot | 2–3 per 100 m² of floor (G11); 0.3–1.7 (12 dark site, mine, outpost, medical, military) | G11 on enclosed floor | G11 counts floor in 1,097 bases; the digest counts whole sites with pads and yards |
| D11 | Tech and plan | tech changes room sizes (T1, P2); materials only (19 r17) | T1 for sizes; 19 r17 for programme and adjacency | Each holds for what it measured |
| D12 | Encounters with depth | fewer per m² (16 r16); denser (12 military r18) | level to 40% fewer, tough share doubled (L59) | Keeps E7; Underrail is the only measured source |
| D13 | Armoury | by the entrance (19 r11); deep in the core (12 prison r10) | by the guard post on the way in, never beside cells | Both keep it from cells; guards and depth protect |
| D14 | Tower stairs | one corner stair tower (12 skyscraper, one reference); a central stacked core (the others; 02 §1) | central core plus a second stair far off | Real plans; two ways out (L12) |
| D15 | Settlement density | dense country, all land near a village (13); clusters with wilderness (17 r6) | clusters (17), Kingdom Come's spacing inside them | Dwarf Fortress models whole worlds; Kingdom Come one county |
| D16 | Doors per area | 1 per 15–25 m² (12 house, 14 r19, 12 utility); 1 per 70 m² (16 r6) | homes 1 per 15–25 m²; stations 1 per 70 m² | Each is its own kind |
| D17 | Plant and lab rooms | plant 17–27 m² (16 r7), 100 (19 r22); lab 32 m² module (03 §10), 81 (19 r22) | plant room sized by its emitters' keep-out; labs as 32 m² modules joined | Emitter reach sets plant rooms (T7.42); real lab plans |

## 10. Dropped by owner rulings

What a lesson suggests, and the ruling that drops it.
- **Locked doors** (16: 18% of station doors; one 12 skyscraper reference): dropped. No locks; Lockdown is the one exception; a settlement that won't have you may bar its doors.
- **Triggered wake-ups, spawns from nowhere and delayed threats** (19 r27–29: ambushes, infestations, orbital drops, 25% of threats held back; 7 Days to Die trigger volumes): dropped. Only real enemies (E8).
- **Proximity wake, including a 12.9 m sensor** (19 r31, r41): dropped. No motion or proximity sensors.
- **Written warnings before danger** (19 r31): dropped. No written logs, no dialogue; the place must look dangerous. Signs and labels stay.
- **A terminal that calls in raiders** (19 r27, r31): dropped as a trigger. The structure's one alarm, its screens and lights going red, is the only alarm.
- **Ambushes from false walls or closets** (12 several types): dropped. False walls hide caches (2.8).
- **Plant rooms off the arrival hall** (16 r9): dropped. Emitters stay out of foot traffic (T7.42).
- **Fuel tanks that blow on damage** (19 r27–28; r31 would keep them): replaced (owner, 22 Dec): there are no fuel tanks; a cargo container holding fuel may blow when it breaks, burning the fuel inside, and obvious mid-tech fuel containers (red barrels, drums, jerrycans) blow as the drums already do.
- **A doorless sealed hall** (19 r36): given an ordinary door. Doors open by hand; hidden rooms stay.
- **Stairs and ladders in squat-lander places** (any lesson): replaced by ramps, single levels and lifts.
- **Skyscraper cities on high-gravity worlds** (12 skyscraper, lc city_tower): not rolled there.
- **Size and door caps on barns, pens and stables** (12 farm, 13): none. People caps never apply to animals.
- **Fixed layouts and copied plans** (any lesson): dropped. Nothing bespoke; layouts guide room recipes only.
- **Kinds, fittings and systems a lesson names that the owner hasn't asked for**: not added. Only owner-asked features.
- **Free-hanging floor fragments and props** (12 ruin, spiral of fragments): kept only where each rests on a support. Nothing floats, nothing passes through shapes, no z-fighting.
- **Warnings of weather or hits** (any lesson): none. Weather is never telegraphed.

## 11. For the owner

True conflicts of intent, which only the owner can settle. Planning's pick holds until the owner answers.
1. ~~Tall towers' stair~~ **Answered 14 Dec: both, rolled per tower** (L21).
2. ~~Summit caches~~ **Answered 14 Dec: both; a few ruins hide their best cache past a climb or a build** (L19).

**Sources (all read-only, nothing copied):** 7 Days to Die `Data/Prefabs/POIs/*.xml`, `*.tts`, `*.blocks.nim`, `Data/Prefabs/RWGTiles/*.xml`, `Data/Config/rwgmixer.xml`, `Data/Config/biomes.xml`, `Data/Worlds/*/prefabs.xml`, `map_info.xml`, `biomes.png`. Empyrion `Content/Prefabs/*.epb`, `Content/Configuration/BlocksConfig.ecf`, `Content/Playfields/*/playfield_static.yaml`, `space_dynamic.yaml`, and the `+ExamplePlanet` and `+ExampleSpace` templates. The readers and scripts behind these figures live in the floor-plan reference folder (`docs/floorplan-refs/tools-09`, outside git) and a scratch folder. Sections 8 to 11 cite our own lessons files in the floor-plan reference folder (01 to 19, `cdda-poi/README.md`), `research/cdda-mapgen.md`, lessons-check.md and decisions.md; the sources behind each lessons file are listed in that file.
