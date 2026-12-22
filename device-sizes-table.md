# Device sizes: every device, tier by tier (draft for T7.34)

*Draft, 11 Dec 2026, revised to the owner's rulings of 11 and 12 Dec. On 12 Dec the owner set every ladder's sizes themself; the figures are worked from them. Nothing here changes data until it is approved. The rest are marked "Planning's default".*

Fills the **(check)** marks in one-metre-grid.md's device table ("Starting points per device") and gives every tiered device its full ladder by T7.34's rule.

## Component directory

Every component in DESIGN.md 12's catalogue, one row each, with its ids in the device data. This is the list every core structure spec sheet (craft-design-rules.md 9) walks, so nothing is left out by memory. `python tools/components.py` checks it against the data on proto/blocks and test-build: an id that is gone, or a data component missing here, fails. Change DESIGN.md 12's catalogue and this table the same day.

| Catalogue row | Component | Data ids | Not built, or left to do |
| --- | --- | --- | --- |
| Control | Core | `core` | — |
| Control | Command chair | `command-chair` | — |
| Control | Seats and benches | `seat` `bench` | — |
| Control | Remote-control console | — | not built |
| Power | Generators T1–T4 | `generator-t1` `generator-t2` `generator-t3` `generator-t4` | — |
| Power | Capacitors T1–T4 | `capacitor-t1` `capacitor-t2` `capacitor-t3` `capacitor-t4` | — |
| Power | Solar panels T1–T3 | `solar-t1` `solar-t2` `solar-t3` | — |
| Life support | Life Support T1–T3 | `life-support-t1` `life-support-t2` `life-support-t3` | — |
| Life support | Healing booth (instant, on use; unlocked by picking one up) | `healing-booth` | F8 (proto/blocks-f8; redrawn as a front-use unit, owner 15 Dec; arm station, with the dispenser and open frame as styles, owner 17 Dec; the capsule, alcove and gantry go) |
| Life support | Cryopod (buildable; respawns, and heals gradually while stood in, owner, 15 Dec) | `cryopod` | F8: the one block, the bunker's pod made 1×3×1 with its lid sliding round and its slot in counted bar-and-block marks, not numerals (owner, 15 Dec); the bunker's four pods and built pods use it; POI cryo rooms keep the deco `cryo-pod` until places can hold structure blocks |
| Food | Replicators T1–T3 | `survival-replicator` `replicator-galley` `replicator-advanced` | — |
| Food | Fridge, refrigeration | `fridge` `refrigeration` | — |
| Propulsion | Thrusters T1–T5 | `thruster-t1` `thruster-t2` `thruster-t3` `thruster-t4` `thruster-t5` | — |
| Propulsion | RCS gyros T1–T3 | `gyro-t1` `gyro-t2` `gyro-t3` | — |
| Propulsion | Hover plates T1–T3 | `hover-t1` `hover-t2` `hover-t3` | — |
| Propulsion | Landing gear (the docking pad) | `gear-standard` `gear-heavy` `gear-long` | F70 for the docking HUD and sound |
| Travel | Warp drive T1–T2 | `warp-drive-t1` `warp-drive-t2` | — |
| Travel | Fold drive T1–T2 | `fold-drive-t1` `fold-drive-t2` | — |
| Production | Portable constructor, Fabricator T1–T3 | `portable-fabricator` `fabricator-t1` `fabricator-t2` `fabricator-t3` | — |
| Production | Deconstructor | `decon` | — |
| Production | Factory | `factory` | — |
| Storage | Cargo containers T1–T4 | `container-t1` `container-t2` `container-t3` `container-t4` | — |
| Storage | Personal locker (per player; the bunker's four are blocks) | `locker` | — |
| Defense | Shield generators T1–T3 | `shield-t1` `shield-t2` `shield-t3` | F32 for the bubbles |
| Defense | Shield extenders | — | not built |
| Defense | Turrets | `turret-minigun` `turret-flak` `turret-pd` `turret-rocket` `turret-plasma` `turret-artillery` | F58 for aiming |
| Defense | Fixed weapons | `gun-gatling` `gun-cannon` `gun-rocket` `gun-laser` | F58 for aiming |
| Defense | Spotlights | `spotlight` | — |
| Sensors | Scanner blocks T1–T3 | `scanner-t1` `scanner-t2` `scanner-t3` | — |
| Sensors | Weather Forecast block | `weather-forecast` | — |
| Force fields | Force field emitter | `forcefield-emitter` `forcefield-emitter-iron` `forcefield-emitter-hardened` `forcefield-emitter-combat` | — |
| Utility | Teleporter | `teleporter` | — |
| Utility | Grav lifts | `grav-lift` | — |
| Utility | Comms array T1–T3 | `comms-t1` `comms-t2` `comms-t3` | — |
| Utility | Auto-miner | — | F33 |
| Utility | Switches | — | not built |
| Utility | Displays | — | not built as a device |
| Utility | Doors | `door-plain-1x2x1` `door-plain-2x2x1` `door-plain-3x3x1` `door-plain-4x4x1` `door-plain-5x5x1` | — |
| Utility | Shutters | — | not built |
| Utility | Ladders | `ladder` | — |
| Utility | Lights | `light` | — |
| Harvesting | Drill T1 | `drill-t1` | — |
| Harvesting | Mining lasers T2–T3 (also salvage) | `gun-salvage` `turret-salvage` | tiers not in data yet |
| Harvesting | Harvesters T1–T3 | `harvester-t1` `harvester-t2` `harvester-t3` | — |

## The rules this follows

- **Sizes are the owner's, device by device** (12 Dec), replacing 11 Dec's doubling: most ladders grow one block each way a tier, from a first size the owner set. Thrusters keep a square end face, holding a round, ribbed nozzle that fills whole blocks, so a hull seals against the body's full faces (owner, 12 Dec, "It's important that the nozzle is whole blocks since it's important for sealing hulls"; approved as drawn; T1 1 of 2, T2 1 of 3, T3 2 of 5, T4 2 of 7, T5 3 of 9, Planning's figures), and lengthen (1×1×2 to 5×5×9).
- **Flat parts stay flat** (owner, 11 Dec: "Stay flat"). Hover plates and solar panels stay one block thick and grow only in area.
- **Output follows volume** (owner, 12 Dec: "Output follows volume, the output should always make sense economically, so when scaling up, it makes more sense to use bigger thrusters than a lot of little ones"): output per cell rises 25% a tier, so a bigger part always beats the same space of smaller ones. **Ranges keep ×2.5 a tier** (owner, 7 Dec): fold drive reach (T1 30 LY, T2 75 LY), warp reach and scanner range, since two scanners don't see twice as far; a range isn't a sum, so filling space with small ones never competes (Planning's reading of the two rulings).
- **Fixed first sizes** (owner, 7 Dec): Fabricator T1 is 2×2×2 and cargo container T1 is 1×1×2.
- **Mass and draw follow volume, falling a tenth per cell each tier** (DESIGN.md 12, "Tiered and fixed devices", 12 Nov): a bigger tier beats lower tiers on output per mass and per unit of power.
- **No size labels** (one-metre-grid.md 3): no "small", "large" or size family. Any device fits on any structure that has room for it.
- **Sizes from Empyrion** (one-metre-grid.md 10): read Empyrion's block counts as 1 m cells on both of its grids. Small-ship parts come out twice their Empyrion size and capital parts half. Empyrion's proportions are guidance, never its units.
- **No fuel tanks** (owner, 15 Nov and 4 Dec): all fuel sits in core storage. That settles one-metre-grid.md's "warp tank" and "fold tank" (check) marks: neither part exists.

## Method

- **First size (T1):** Empyrion's smallest part of that kind, its block count read as 1 m cells. Where the owner set it (fabricator, cargo container) or the test build already matches Empyrion (fold drive, shield), that size is kept.
- **Higher tiers:** the owner's sizes (12 Dec), listed under each device.
- **T1 figures** are today's T1 from the test build (`shared/Items/data/building-parts.json`, `prototypes/building/data/components.json`, `prototypes/physics-sandbox/data/vessel-parts.json`, `power.json`, `machines.json`, `slice.json`). That keeps flight and power tuned where they are now. A T1 that grows in size takes Empyrion's mass.
- **Output** is T1's output per cell × cells × 1.25 per tier above T1; ranges ×2.5 per tier.
- **Mass and draw** are T1's per cell × cells × 0.9 per tier above T1, so a bigger tier is lighter and thriftier for its size (Planning's figure, 12 Dec; it replaces 11 Dec's ×1.8 per tier, which assumed doubling). Since 17 Dec (test-build 0dad9bbf) the power balance, root-fix-tasks.md T4.11, sets generators, capacitors and every draw in the tables below in its place, from the data.
- **Units:** mass in tonnes; draw and power out in components.json's power unit (power.json: Empyrion's 1 kW is 0.0005 of it); thrust and lift in kN; storage in SU.
- **Source, read only, nothing copied:** Empyrion's `Content/Configuration/BlocksConfig.ecf` (`SizeInBlocks`, `Mass`, `EnergyIn`, `EnergyOut`, `ThrusterForce`, `HVEngineForce`, `Torque`, `RangeAU`, `RangeLY`, `Range`, `ShieldCapacity`, `VolumeCapacity`). Each table quotes the Empyrion figures it draws on.

## Tiered devices


#### Thruster

The owner's own ladder (12 Dec): the end face is always square (width × height), holding a round nozzle bell ribbed like a real engine's at one end, the rest of the part a rectangular block (owner, 12 Dec: "So the nozzle is at one end of the thruster, the rest if composed if a rectangular block"; "The thruster nozzles are round and ribbed, like real life thrusters"), and the jet lengthens faster than it widens, after Empyrion's jets but not its sizes. Output follows volume: thrust per cell rises 25% a tier, mass and draw per cell fall a tenth a tier, so one big thruster beats the same space of small ones on thrust per cell, per tonne and per unit of power. Empyrion: round thruster 1×2×1 (small grid 282 kg, 32 kW, 170 kN); jets 1×3×1, 2×5×2, 3×7×3, 3×13×3; large grid 1×2×1, 2×4×2, 3×6×3.

| Tier | Size (cells) | Cells | Mass (t) | Draw | kN thrust | Per cell | kN per t | Today |
|---|---|---|---|---|---|---|---|---|
| T1 | 1×1×2 | 2 | 1.47 | 1.2 | 300 | 150 | 204 | 1×1×1, 1.47 t, 0.08, 300 |
| T2 | 2×2×3 | 12 | 7.94 | 6.48 | 2,250 | 188 | 283 | 1×1×2, 2.26 t, 0.128, 680 |
| T3 | 3×3×5 | 45 | 26.8 | 21.9 | 10,500 | 234 | 393 | 1×1×2, 0.551 t, 0.0498, 1,045 |
| T4 | 4×4×7 | 112 | 60.0 | 49 | 32,800 | 293 | 547 | 2×2×4, 2.82 t, 0.279, 13,100 |
| T5 | 5×5×9 | 225 | 109 | 88.6 | 82,400 | 366 | 759 | 3×3×6, 7.86 t, 0.78, 57,500 |

#### Generator

Sizes: owner, 12 Dec. Output follows volume, 25% more per cell each tier. Empyrion: small generator 1×1×1 (148 kg, 700 W); 1×2×1 (262 kg, 1.5 kW); large grid 2×1×1, 3×1×1, 6×2×2.

| Tier | Size (cells) | Cells | Mass (t) | Draw | power out | Per cell | Today |
|---|---|---|---|---|---|---|---|
| T1 | 1×1×2 | 2 | 3.5 | — | 3 | 1.5 | 1×1×1, 1.18 t, 2.8 |
| T2 | 2×2×3 | 12 | 19.1 | — | 22.5 | 1.88 | 1×2×1, 2.1 t, 6.15 |
| T3 | 3×3×4 | 36 | 51.6 | — | 84.4 | 2.34 | 3×1×1, 1.67 t, 10.15 |
| T4 | 4×4×5 | 80 | 103 | — | 234 | 2.92 | 6×2×2, 4.67 t, 89.5 |

#### Capacitor

Sizes: owner, 12 Dec. Output follows volume, 25% more per cell each tier. Empyrion: capacitor 2×1×1 on both grids (200 kg, 500 kg).

| Tier | Size (cells) | Cells | Mass (t) | Draw | charge | Per cell | Today |
|---|---|---|---|---|---|---|---|
| T1 | 2×2×1 | 4 | 3 | — | 30 MJ | 7.5 | none |
| T2 | 3×3×2 | 18 | 12.2 | — | 168.75 MJ | 9.38 | — |
| T3 | 3×4×4 | 48 | 29.2 | — | 562.5 MJ | 11.7 | — |
| T4 | 4×5×5 | 100 | 54.6 | — | 1,464.84 MJ | 14.6 | — |

#### Cargo container

Sizes: owner, 12 Dec. Output follows volume, 25% more per cell each tier. Empyrion: cargo box 1×1×1 (125 L small grid; 8,000 L large grid); 2×1×1 (16,000 L).

| Tier | Size (cells) | Cells | Mass (t) | Draw | SU | Per cell | Today |
|---|---|---|---|---|---|---|---|
| T1 | 1×1×2 | 2 | 0.88 | — | 2,000 | 1,000 | 1×1×1, 0.44 t, 1,000 SU |
| T2 | 2×2×3 | 12 | 4.75 | — | 15,000 | 1,250 | 1×1×1, 0.36 t, 1,100 |
| T3 | 3×3×4 | 36 | 12.8 | — | 56,250 | 1,562 | 1×1×1, 0.075 t, 1,210 |
| T4 | 4×4×5 | 80 | 25.7 | — | 156,250 | 1,953 | 2×1×1, 0.125 t, 2,660 |

#### Fabricator

Sizes: owner, 12 Dec. Output follows volume, 25% more per cell each tier. Empyrion: constructor T1 2×2×2 (4,114 kg, 500 W); T2 2×2×2 (13,800 kg, 1.5 kW); small-ship constructor 1×1×3.

| Tier | Size (cells) | Cells | Mass (t) | Draw | speed (recipe tier = its tier) | Per cell | Today |
|---|---|---|---|---|---|---|---|
| T1 | 2×2×2 | 8 | 4.1 | 0.006 | 2 | 0.25 | 1×1×1, 0.208 t, 0.006, speed 2 |
| T2 | 3×3×3 | 27 | 12.5 | 0.0182 | 8.44 | 0.312 | 2×2×2, 0.514 t, 0.0066, speed 4 |
| T3 | 4×4×4 | 64 | 26.6 | 0.0389 | 25 | 0.391 | 2×2×2, 1.72 t, 0.012, speed 6 |

#### Warp drive (in system)

Sizes: owner, 12 Dec. Reach is a range, not a sum, so it keeps the owner's ×2.5 a tier (7 Dec); mass and draw follow volume. Empyrion: small-ship warp drive 3×2×5 (1,490 kg, 15 AU); capital 3×2×5 (24 AU, then 48 AU at T2). Both our reaches are to be shortened, the ×2.5 kept (owner, 21 Dec; T7.34).

| Tier | Size (cells) | Cells | Mass (t) | Draw | AU reach | Per cell | Today |
|---|---|---|---|---|---|---|---|
| T1 | 3×2×5 | 30 | 11.9 | 16 | 15 | 0.5 | 3×2×5, 11.9 t, 0.1, no reach |
| T2 | 3×3×6 | 54 | 19.3 | 54 | 37.5 | 0.694 | — |

#### Fold drive

Sizes: owner, 12 Dec. Reach is a range, not a sum, so it keeps the owner's ×2.5 a tier (7 Dec); mass and draw follow volume. Empyrion: capital warp drive 3×2×5 (82,200 kg, 30 LY; T2 60 LY).

| Tier | Size (cells) | Cells | Mass (t) | Draw | LY reach | Per cell | Today |
|---|---|---|---|---|---|---|---|
| T1 | 3×3×3 | 27 | 9.27 | 16 | 30 | 1.11 | 3×2×5, 10.3 t, 0.0125, 30 LY |
| T2 | 6×6×6 | 216 | 66.7 | 54 | 75 | 0.347 | 3×2×5, 10.3 t, 0.0125, 60 LY |

#### Shield generator

Sizes: owner, 12 Dec. Output follows volume, 25% more per cell each tier. Empyrion: small-ship shield 2×1×3 (1,630 kg, 3.6 kW, 4,000 hp, 500/s); capital T2 3×3×3 (36,000 hp). Bubble reach (designer's proposal, set by Planning 14 Dec, for T7.34 step 2 as `shieldReach` beside shield hp): centred on the generator, a sphere of radius R or an ovaloid R along its long axis and 0.6 R across, the builder's choice, the oval's long axis turned as set (owner, 21 Dec); T1 R 12 m (covers a 24 m craft, the 90th-percentile Empyrion small ship), T2 30 m (a 60 m craft), T3 75 m (a 150 m craft, about 80% of Empyrion's capital ships), 2.5× a tier; longer craft carry several with gaps (Empyrion has no per-generator reach; figures from 09-empyrion-stats.csv). A docked craft that is on runs its shield like any other (owner, 14 Dec), so its bubble follows the touch rule against the carrier's.

| Tier | Size (cells) | Cells | Mass (t) | Draw | shield hp (recharge follows too) | Per cell | Today |
|---|---|---|---|---|---|---|---|
| T1 | 2×1×2 | 4 | 3.26 | 6.5 | 8,000 | 2,000 | 1×1×2, 1.63 t, 0.0018, 4,000 hp |
| T2 | 3×2×3 | 18 | 13.2 | 35 | 45,000 | 2,500 | — |
| T3 | 4×3×4 | 48 | 31.7 | 80 | 150,000 | 3,125 | — |

#### Hover plate

Sizes: owner, 12 Dec. Output follows volume, 25% more per cell each tier. Empyrion: hover engine 1×1×1 (140 kg, 10 W, 200); 2×1×2 (340 kg, 40 W, 800).

| Tier | Size (cells) | Cells | Mass (t) | Draw | kN lift | Per cell | Today |
|---|---|---|---|---|---|---|---|
| T1 | 1×1×1 | 1 | 1.12 | 0.6 | 320 | 320 | 1×1×1, 1.12 t, 0.04, 320 kN, ride 1.5 m |
| T2 | 2×1×2 | 4 | 4.03 | 2.16 | 1,600 | 400 | 2×1×2, 2.72 t, 0.16, 1,408 kN, ride 3 m |
| T3 | 3×1×3 | 9 | 8.16 | 4.37 | 4,500 | 500 | — |

#### Gyro

Sizes: owner, 12 Dec. Output follows volume, 25% more per cell each tier. Empyrion: RCS 1×1×1 on every grid (small 50 to 100, large 10,000 and 150,000).

| Tier | Size (cells) | Cells | Mass (t) | Draw | torque | Per cell | Today |
|---|---|---|---|---|---|---|---|
| T1 | 1×1×1 | 1 | 2.05 | 0.6 | 4,800 | 4,800 | 1×1×1, 2.05 t, 0.04, 4,800 |
| T2 | 2×2×2 | 8 | 14.8 | 4.32 | 48,000 | 6,000 | 1×1×1, 2.0 t, 0.0016, 7,500 |
| T3 | 3×3×3 | 27 | 44.8 | 13.1 | 202,500 | 7,500 | 1×1×1, 2.4 t, 0.0031, 112,800 |

#### Weather Forecast block

Fixed, no tiers, Utility (designer's proposal, set by Planning 14 Dec, for T7.34 step 2; Empyrion has no weather device): 1×2×1, a mast of instruments; its top face open to the sky, or it reads nothing; 0.25 t, draw 0.002; `forecastRange` 5 km in data beside the comms array's ranges, its own figure, so a structure without a comms array still warns those near it (DESIGN.md 4's "broadcast range of such a structure" is this range). Researchable (DESIGN.md 4).

#### Scanner block

Sizes: owner, 12 Dec. Reach is a range, not a sum, so it keeps the owner's ×2.5 a tier (7 Dec); mass and draw follow volume. Empyrion: detector 1×1×1 on every grid (2.5 to 3.5 km small, 6 km large).

| Tier | Size (cells) | Cells | Mass (t) | Draw | km range | Per cell | Today |
|---|---|---|---|---|---|---|---|
| T1 | 1×1×1 | 1 | 0.08 | — | 2.5 | 2.5 | 1 cell, 0.08 t, 2.5 km |
| T2 | 3×2×1 | 6 | 0.432 | — | 6.25 | 1.04 | 1 cell, 0.12 t, 5 km |
| T3 | 3×3×1 | 9 | 0.583 | — | 15.6 | 1.73 | 1 cell, 0.16 t, 10 km |

#### Landing gear and pads

One tier with styles, picked like a construction block's shape (owner, 12 Dec: "I think these should come as a single tier with multiple styles we can choose, like a construction block"). Each style is sized for its job; mass and hold strength go by cells, with no tier gain. Empyrion: gear 1×1×2 (small, 171 kg); heavy 2×1×2; long 1×2×4.

| Style | Size (cells) | Cells | Mass (t) | hp | Today |
|---|---|---|---|---|---|
| Gear | 1×1×2 | 2 | 1.37 | 158 | 1×1×2, 1.37 t, 158 hp |
| Heavy | 2×1×2 | 4 | 2.74 | 316 | 2×1×2, 1.86 t, 253 hp |
| Long | 2×1×4 | 8 | 5.48 | 632 | 1×1×2, 0.212 t, 111 hp |

#### Life Support

Sizes: owner, 12 Dec ("A"): T1 1×2×1, T2 2×3×2, T3 3×4×3. Output is the interior volume it keeps aired, following volume, 25% more per cell each tier. The structure's Life Support adds up across every unit and is measured against its whole interior volume, wherever the units are placed (owner, 12 Dec: "The amount of life support needed depends on the interior volume of the ship. It doesn't care where life support blocks are place"). T1's figure is Planning's, set in T7.34 step 2. Empyrion: none (its oxygen is a tank and a generator).

| Tier | Size (cells) | Cells | Serves (m³ of interior) |
|---|---|---|---|
| T1 | 1×2×1 | 2 | set in step 2 (×1 per cell) |
| T2 | 2×3×2 | 12 | 12 cells × 1.25 |
| T3 | 3×4×3 | 36 | 36 cells × 1.5625 |

#### Tiered devices the rule doesn't fit as written

| Device | Proposed | Empyrion | Today | Status |
|---|---|---|---|---|
| Force field | Tier sets the strength cap and regrowth (×2.5 per tier). Field and emitters keep no size ladder: a field is dragged to any size and its emitters are a third of a block (DESIGN.md "Force fields") | control field generator 1×1×1 | emitter, no size; no tiers | Planning's default (Q4) |
| Solar panel | Flat: T1 2×1×3, T2 4×1×3, T3 4×1×6, one cell thick (owner, 12 Dec: "Solar panel is fine"). Output follows area, from today's 0.0009 a cell: 0.0054, 0.0135, 0.0338 | small panel 3×1×2, large 5×1×3 | 1 cell, 0.09 t, 0.0009 | Owner, 11 Dec: "Stay flat" |
| Drill | T1 3×3×4, a conical mechanical drill; several fit one structure, each breaking several terrain voxels at a time. T2 2×2×4, a mining laser, faster but hungrier. T3 3×3×5, a bigger mining laser, faster still, taking clusters of voxels at a time, hungrier again (owner, 12 Dec). The one ladder that doesn't follow volume (T2 is smaller than T1): mining rate ×2.5 and draw ×2.5 a tier (Planning's figures) | drill attachment 1×6×1 on every grid (650 kg, 250 W); large drill attachment 3×8×3; drill turrets 3×1×3, 3×2×3 with the housing that retracts it | not built | Owner, 12 Dec |
| Comms array | Empyrion's antennas (owner, 12 Dec: "lets go with Empyrions"): T1 1×3×1, T2 1×5×1, T3 3×6×3 (Planning's pick of its sizes for three tiers; its 1×4×1 and 1×8×1 masts become styles of T1 and T2). Ranges stay as set on 12 Nov: a few km, the planet and orbit, the star system | antennas 1×3×1, 1×4×1, 1×5×1, 1×8×1, 3×6×3 (6,290 kg) | not built | Owner, 12 Dec |

#### Weapons: shaped per weapon

Owner, 12 Dec: "Weapons, no. They're shaped per weapon. They aren't like the other components." Each weapon has its own shape and size, set with the weapon, not here; there are no tiers and no ladder (owner, 11 Dec: "Fixed, one size per mount", refined). A stronger weapon is a different weapon.

## Fixed devices

One size each, no tiers (DESIGN.md 12). Anything a person sits, lies or stands in is sized so a 1.8 m body visibly fits (owner, 12 Nov, on chairs; the cryopod's 1×3×1, 25 Nov).

| Device | Proposed size | Empyrion | Today | Note |
|---|---|---|---|---|
| Core | 1×1×1 | core 1×1×1 | 1×1×1 | One core, no tiers |
| Command chair | 1×2×3 | open cockpit 1×2×3; captain chair 1×1×1 on the large grid | 1×2×3 | The chair a structure is flown and run from. Empyrion's large-grid chair read as 1 m cells is the "far too small" chair the owner rejected, so the open cockpit's proportions are used |
| Seats and benches | 1×1×1, many styles, picked like a construction block's shape | chairs, benches and passenger seats 1×1×1 | not built | Owner, 12 Dec: "We should have other chairs, like benches and seats that are one block with multiple styles" |
| Cryopod | 1×3×1, owning the 1×3×1 in front (1×3×2 in all) | — | 1×3×1 | Owner, 25 Nov; the front column kept clear as its own, owner, 18 Dec |
| Healing booth | 1×3×1 | medic station 2×2×1 | not built; built in F8 with the buildable cryopod | Used, not stood in (owner, 15 Dec: it "instantly replenishes all health when we interact with it"); off the tech tree, picking one up unlocks it; heals completely, some energy each use (owner, 14 Dec: "We need the healing booth. It completely heals us when we use it, using some energy each use.") |
| Refrigeration | 1×2×1 | fridge 1×1×1 | not built | |
| Harvester | Tiered: T1 8×1×1, T2 16×2×2, T3 24×3×3 (owner, 17 Dec; were 3, 5 and 7 wide); all mechanical, front-mounted cylindrical grinders, each tier faster and hungrier (owner, 12 Dec). Output follows volume like the other tiered devices | none: Empyrion has no grinder block; its nearest is the harvest box 2×1×1 a harvest controller fills | not built | Owner, 12 Dec |
| Teleporter | 2×3×2 | teleporter 1×1×1 (2 m) | not built | A pad a person stands on with headroom |
| Grav lift | 2×2×2 per block, stacked; a zero-g volume, off when the power goes out (owner, 14 Dec); an open 2×2×2 wireframe of struts with LED lights along them, lit while active (owner, 14 Dec); 0.08 t and 1 kW a block, as Empyrion's 2 m ElevatorMS of the same volume (designer, 14 Dec) | elevator 1×1×1 | greyboxed | Owner, 12 Dec: "Grav lift blocks would be 2x2x2" |
| Doors | one tier, in styles (owner, 12 Dec: "SAme with doors, which should also come as styles"), each style in the sizes 1×2×1, 2×2×1, 3×3×1, 4×4×1, 5×5×1; cost follows the cells filled | — | the same | Owner, 12 Nov; "looks fine" and styles (12 Dec) |
| Ladder | 1×1×1 | ladder 1×1×1 | 1×1×1 | |
| Light, spotlight | 1×1×1 | spotlight 1×1×1 | 1 cell | |
| Replicator | T1 1×1×1 (survival, set down anywhere), T2 1×2×1 (galley, stands in a counter run at full height), T3 2×2×1 (advanced) | — | not built | Owner, 12 Dec: "Counter friendly replications are good" |
| Portable fabricator | 1×2×1 | survival constructor 1×1×1 | 1 cell, speed 1.5 | Owner, 12 Dec: "Portable fab should be 2 blocks tall". Below the fabricator ladder, not a rung |
| Deconstructor | 2×2×2 | deconstructor 2×2×2 | 2×2×2 | Fixed: Planning's default (Q10) |

## Checks (T7.34's proof, as data checks)

1. Every tiered device's sizes are this table's (the owner's, 12 Dec), and every tier holds more cells than the one below.
2. Every tier's output per cell is 1.25 times the one below, except ranges (fold and warp reach, scanner range), which are 2.5 times the tier below.
3. Every tier's mass and draw per cell are 0.9 times the one below.
4. Fabricator T1 is 2×2×2 and cargo container T1 is 1×1×2.
5. Weapons have no tiers and no ladder; each is its own shape. Landing gear has one tier and its styles.
6. Every fixed device that holds a person is at least 1×3×1, or the command chair's 1×2×3; seats and benches are 1×1×1 styles.
7. Every stock blueprint still builds and flies its route after the refit (T7.39).

## What changes from today

- **Thrusters:** T1 grows from 1×1×1 to 1×1×2, and the top tiers grow well past today's: T5 is 5×5×9 at 82.4 MN, against 3×3×6 at 57.5 MN (owner, 12 Dec: "really fucking big thrusters for big ships").
- **Generators:** T4 is 4×4×5 giving 438, against 6×2×2 giving 89.5.
- **Capacitors:** a fourth tier, 4×5×5 (T4.11 builds T1 to T4).
- **Gyros:** T3 is 3×3×3 with torque 202,500, against 1 cell at 112,800.
- **Cargo containers:** every tier grows. T1 holds 2,000 SU at 1×1×2; T4 holds 156,250 SU at 4×4×5.
- **Fabricator:** T1 goes from 1 cell to 2×2×2, T2 is 3×3×3 and T3 4×4×4.
- **Fold drive:** T1 shrinks to 3×3×3 and T2 is 6×6×6, its reach rising from 60 to 75 LY.
- **Warp drive:** gets a reach (15 AU) and a T2 (3×3×6, 37.5 AU); no in-system range limit; the tiers differ by wind-up, a T1 still and pointed, a T2 moving but pointed, in half the time (owner, 21 Dec, after first: "No, I disagree with this as it effects system generation. I think the difference should be in the wind-up timer on a warp"; T7.34).
- **Scanners:** take sizes 1×1×1, 3×2×1 and 3×3×1, and their ranges become 2.5, 6.25 and 15.6 km.
- **Shield generators:** T1 grows from 1×1×2 to 2×1×2 at 8,000 hp; T3 is 4×3×4 at 150,000.
- **Hover plates:** T2 stays 2×1×2 at 1,600 kN; T3 is 3×1×3 at 4,500 kN.
- **Landing gear:** one tier with styles instead of four tiers.
- **Cockpits go** (owner, 12 Dec: "Cockpits, let's scrap them entirely"): `cockpit-t1` and `cockpit-t2` are removed and every blueprint that carries one takes a command chair.
- **Seats and benches** arrive as 1×1×1 styles; the grav lift is 2×2×2; the portable fabricator 1×2×1.

## Planning's defaults

Planning set these from the first draft's proposals (11 Dec); Q numbers are that draft's questions. They aren't put to the owner.

1. **Mass and draw:** per cell ×0.9 per tier (replacing ×1.8 per tier, which assumed doubling).
2. **Force fields:** tier sets only strength and regrowth; no size ladder.
3. **Drills:** the owner's (12 Dec); mining rate and draw ×2.5 a tier, Planning's figures.
4. **Comms array:** Empyrion's antennas (owner); T2 at 1×5×1 is Planning's pick; ranges stay as set on 12 Nov.
5. **Cockpits:** withdrawn; the owner scrapped them (12 Dec).
6. **Harvester:** the owner's tiers (12 Dec).
7. **Deconstructor:** fixed at 2×2×2.
8. **Tier counts:** thrusters 5, generators 4, cargo containers 4, capacitors 4, fabricators 3, shields 3, hover plates 3, gyros 3, scanners 3, solar 3, drills 3, harvesters 3, comms 3, warp drive 2, fold drive 2; landing gear one tier with styles.
9. **Warp drive reach:** T1 15 AU, from Empyrion's small-ship warp drive; T2 37.5 AU. No range limit in a system; a T2 differs by its wind-up, a T1 still and pointed, a T2 moving but pointed and in half the time (owner, 21 Dec, after first: "No, I disagree with this as it effects system generation. I think the difference should be in the wind-up timer on a warp"; figures open, T7.34).

The owner's rulings of 11 and 12 Dec settled the rest: flat parts stay flat (Q3), and on 12 Dec every ladder's sizes, output following volume, weapons shaped per weapon, landing gear as one tier of styles, seats and benches, and no cockpits.
