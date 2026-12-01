# Test audit: what the GalHack tests prove

**Frozen 1 Dec 2026 (owner: one home for each thing).** Every entry still open on 1 Dec now points at a GitHub issue (several entries may share one), its number beside its status tag. The status tags below are as they stood on 1 Dec; status lives on the issues from now on, and new bugs and features go straight to issues. This list is history.

**1 Dec status pass.** Every entry now ends with a `[1 Dec status: ...]` tag (FIXED, PARTLY, OPEN, SUPERSEDED or UNSURE, the task that owns what's left, and the evidence), checked against test-build's code and history; entries older than a week were only kept OPEN on code evidence. Older check tags and any "still current" claim above or below are out of date where they disagree.

**26 Nov check, against test-build 5b4ded38: still current.** No game code has changed since this audit's base, f20ac912: the 48 commits since then on test-build touch only docs, the readme images and a few doc tools. So every finding stands as written, line numbers included. Its findings are the input to `root-fix-tasks.md`; that list, not this doc, tracks the fixes.

> Read-only audit of proto/batch2 at f20ac912 (25 Nov 2026), by an audit agent. The director spot-checked MoonTest.cs:101-103 (calms weather and freezes wildlife before leaving) and SleeperToolTest.cs:286-297 (asserts the coreless-block exploit). The rule it proposes is in [ARCHITECTURE.md](ARCHITECTURE.md) section 9.

- **Branch:** proto/batch2 at f20ac912 (G:\GalHack-wt\batch). Read only, nothing run.
- **Paths:** relative to `prototypes/slice/tests` unless they say otherwise.
- **Sure:** C = confirmed by reading, L = likely (header or part read), U = unsure.
- **Context correction:** it isn't only MoonTest that leaves the starter. MoonTest, RoundTripTest, WarpTest, FoldTest, OrbitTest, OrbitReliefTest and GalaxyTest all fly off it. But each one gets there by flying the Skiff from the starter, and checks travel and presentation, not the game's systems (see 3 and 4).

---

## 1. Coverage map

**Key for bodies:**
- S = the starter (whatever type was rolled)
- S* = the starter forced to a type, size or roll (still `Game.Surface`)
- O = home orbit
- M = a moon
- W = another world in the home system
- X = another star
- V = a vacuum body reached by travel

**Key for Real:**
- Game = a `new Game.Game`, the real game
- Model = pure code, or a world built without a Game

### Off-world and travel (the only tests that leave the starter)
| Test | System checked | Bodies | Real | Sure |
|---|---|---|---|---|
| MoonTest | Skiff build, climb, frame hand-over to the moon, crossing mapping, landing, moon gravity/air/sky/clock, a stride, visor marks on the moon (`MarkedHere` :646-655), a second moon | S, O, M (V if airless) | Game; wildlife frozen and weather calmed (:101-103) | C |
| RoundTripTest | 3 loops S→O→M→O→S: clouds, parking, one sky/light/sound per zone, camera far, suit `Beyond`, one clock, keys released, globes, frame-time and level drift (:458-560, :707-708) | S, O, M | Game; weather calmed (:276) | C |
| WarpTest | warp drive and fuel, warps to another world, a moon, a giant and the star, landing on worlds with no zone yet, `Leftovers` (sky/light/sound/globe/camera/gravity, :557-599), levels after 2 loops (:203-213) | S, O, W, M | Game; wildlife frozen, weather calmed (:124-126) | C |
| FoldTest | fold home→A→B→home→A: catalogue system rebuilt, sky/sun, crystal spent, ledger holds a crate at A (:232-233, :255-258), home unchanged (:240-249), a landing on a world of A (`AbroadWorld` :275-334: gravity, air vs suit `Beyond`, flora differs, creature count), freed or parked zones, levels | S, O, X, a world at X | Game; weather calmed (:149) | C |
| OrbitTest (+Sky) | to orbit, derelict, float across, forces its door by the orbit path, hold loot, orbit salvage, claim with a core, back down at a chosen point; one zone per tick; sky one system | S, O | Game | C |
| OrbitReliefTest | globe relief vs band sheet in low orbit | S, O | Game | C |
| GalaxyTest | galaxy from seed, sky directions, parallax, ground-to-space sky | S, O; galaxy model | Game + Model | C |
| SystemsTest (+Barren, +Drives) | system rules: gravity table, vacuum, moons, fuels, barren look | every body, as model only | Model | C (header) |
| ClimateTest.Airless | starting *on* an airless world reads as vacuum | S* (airless start) | Game, **only with `--airless`, which the gate never passes** (see 4) | C |
| GravityTest | g from size: jump, fall, jetpack, bag, Skiff lift | S* forced 8 km and 64 km | Game (a stand-in for a moon) | C (header :21-27) |
| ZoneTest | zone ledger crash at each commit point, reload | none (ledger) | Model (saves' fault injector) | C (header) |

### Starter-only, real game
Every one of these plays on S or S* only.

| Test | System |
|---|---|
| SliceTest, PlayerTest, StartTest, WildStartTest, MatrixTest | the loop, the start, the bunker, start options across depth and eras |
| AftermathTest | death, bag, respawn (:267-271) |
| CombatTest, WeaponTest, ShotFeelTest, GunFeelTest | arms |
| HazardTest | place hazard blasts |
| DamageTest | block damage, lightning |
| SleeperToolTest | the tool: gather, salvage, repair |
| PlatingTest | plating |
| BuildTest, BlueprintTest, BarTest | build and items |
| CoreTest | core modes |
| PowerTest | power |
| ForceFieldTest | fields |
| ClimateTest (+Rooms) | swim, lava, rooms' air, doors |
| CrouchTest, ClimbTest, FallTest | movement |
| VehicleGroundTest | bike and vessels against the ground |
| WindTest, LooseTest, SoundTest, FogLayerTest, HorizonTest, DarkTest | weather and look |
| ForecastTest | warnings |
| CoreScanTest, PlaceScanTest | scanners |
| PlaceTest | places, doors at :1262-1287 |
| HulkTest | hulks |
| InsideTest, IncidentalTest, ScavTest, StartleTest, CrowdTest, StrideTest, WoodsTest, BonesTest, WildlifeTest | life and people |
| SkyshipTest | NPC ship |
| EscapeMenuTest | menu, SAVE/LOAD inert |
| SeatedTest, PilotCamTest, ShakeTest | camera |
| PopTest, PopRoute, Pacing, PlacePerf, MarkerSweep | perf and pop-in; the last three are windowed only |
| OwnSweep | a print-only sweep, not run by the gate |

All C, from the headers and the `new Game.Game` lines.

### Starter-free models (no Game)
| Tests | System | Sure |
|---|---|---|
| ArmTest, TownWalkTest, FurnitureTest, OccupantTest, LayersTest, DressTest, DressSweep | sims and generators on built worlds | L |
| RegionTest, DustStormTest | weather model alone | C |
| VortexTest | weather, on an arid start (it does build a Game) | C |
| ChartTest, CacheTest, GlobeTest, SeatTest, ThrusterSoundTest, MusicTest, HeldMergeTest | pure logic | C |

### Libraries
| Library | What its tests cover |
|---|---|
| planet-generator (GenTest.*, incl. Barren, Sizes) | generator over random specs |
| planet-surface (SurfaceTest.*, FloraTest, SeaTest, SkyTest, PaletteTest) | `Main` scene on one planet |
| poi-generator (PoiTest.*) | generator only |
| survival-vitals (VitalsTest) | its own scene |
| wildlife (BestiaryTest etc.) | pure sims |
| weather (WeatherTest) | model and scene |
| building, physics-sandbox, ship-handling, terrain-digging, deco, manufacturing | their own sandboxes |
| **saves** (`prototypes/saves/tests/CoreTests.cs`, SaveTest, ZoneTests) | real save/reload and the zone manager, but in the saves prototype, not the slice Game |
| **coop** (`prototypes/coop/tests/NetTest.cs`, TestAgent.cs) | multi-process host/client with "change zone, leave and rejoin" commands, in the coop prototype only |

`shared/Testing` holds only AllocMeter, Backstop and CoplanarScene. There's no shared check harness (see 3).

---

## 2. Audit findings and the test that would catch them

### Off-world audit (docs/offworld-audit.md)
| # | Catching test | Sure |
|---|---|---|
| 1 Respawn wrong world | **none**. AftermathTest:267-271 checks a respawn on the starter only. | C **[1 Dec status: OPEN · T2.3 · No off-world respawn check; Harness.AddSleeper is a stub until T2.3]** [#164](https://github.com/pipspcrepair-ops/GalHack/issues/164) |
| 2a Suit reads the starter on an air world | **none**. FoldTest:325, RoundTripTest:536 and MoonTest:578 check only `Suit.Beyond`/vacuum. On an air world `Beyond == null` is the expected value, so the bug passes. | C **[1 Dec status: OPEN · T2.5 · No check of the suit's air source on an air world; T1.4 found the suit still reads the start world's air]** [#204](https://github.com/pipspcrepair-ops/GalHack/issues/204) |
| 2b Starter storm hurts off-world | **none, and masked.** Every travel test calms and clears the starter's weather first: MoonTest:101-102, WarpTest:124-125, FoldTest:149, RoundTripTest:276, OrbitTest:182. | C **[1 Dec status: PARTLY · T2.5 · Masking gone: travel tests leave live (T0.3 f082fe63); no check that the start world's storm spares you off-world]** [#204](https://github.com/pipspcrepair-ops/GalHack/issues/204) |
| 3 No places off-world | **none**. MoonTest:654 prints `Planet.Pois.Count` in the message but checks no place stands. | C **[1 Dec status: OPEN · T2.6 · No check that a place stands off-world; MoonTest:613 still prints the count only]** [#189](https://github.com/pipspcrepair-ops/GalHack/issues/189) |
| 4 Doors off-world | **none**. BlockDoors is checked on the starter only (PlaceTest:1262-1287, ClimateTest.Rooms:133-142, ForceFieldTest:235-246). OrbitTest:448ff forces a derelict door through the *orbit* "force the door" path, the second door system. | C **[1 Dec status: OPEN · T2.5 · No off-world door check; T2.5 not started]** [#195](https://github.com/pipspcrepair-ops/GalHack/issues/195) |
| 5 Bikes off-world | **none**. VehicleGroundTest is on the starter. | C **[1 Dec status: OPEN · T2.5 · No off-world bike check]** [#205](https://github.com/pipspcrepair-ops/GalHack/issues/205) |
| 6 Wildlife not wired | **none, and masked.** The starter's wildlife is frozen (MoonTest:103, WarpTest:126). FoldTest:327-330 only counts creatures. | C **[1 Dec status: PARTLY · T2.4 · Wildlife no longer frozen before travel (T0.3 f082fe63); no wiring check]** [#170](https://github.com/pipspcrepair-ops/GalHack/issues/170) |
| 7 State at another star lost | **partial**: FoldTest:232-233 and 255-258 cover a *container* only. Digs, felled trees, deposits, corpses and place memory: none. | C **[1 Dec status: OPEN · T3.2 · No check for digs, trees, deposits, corpses at another star]** [#238](https://github.com/pipspcrepair-ops/GalHack/issues/238) |
| 8 Devices never return; wrecks duplicate | **none**. FoldTest leaves only a crate. | C **[1 Dec status: OPEN · T3.3b · No device-return check]** [#353](https://github.com/pipspcrepair-ops/GalHack/issues/353) |
| 9 Weather/wind follow the starter | **none**. WarpTest `Leftovers` :580-585 and RoundTripTest:529 ("nothing plays from a zone you left") might catch the starter's WindHowl if it plays. | U **[1 Dec status: UNSURE · T2.4, T2.5 · Leftovers checks may catch the wind howl; not traced]** [#171](https://github.com/pipspcrepair-ops/GalHack/issues/171) |
| 10 Streaming and settings only on the starter | **none**. WarpTest:211 checks the shape count level only. | C **[1 Dec status: OPEN · T2.4 · No streaming-off-world check]** [#182](https://github.com/pipspcrepair-ops/GalHack/issues/182) |
| 11 Map shows the starter | **none**. ChartTest is pure, one map. | C **[1 Dec status: OPEN · T2.5 · ChartTest still pure, one map]** [#206](https://github.com/pipspcrepair-ops/GalHack/issues/206) |
| 12 Dust, chips, gibs in the starter | **none** | C **[1 Dec status: OPEN · T2.5 · No dust or gibs check off-world]** [#199](https://github.com/pipspcrepair-ops/GalHack/issues/199) |
| 13 Hulls keep their first zone | **weak partial**: Moon/Warp/Fold land a starter-built Skiff elsewhere, which fails only if the landing itself fails. | L **[1 Dec status: PARTLY · T2.5 · AttachTest checks a ship flown to the moon joins its lists (T1.2); hull rays not checked]** [#207](https://github.com/pipspcrepair-ops/GalHack/issues/207) |
| 14 Death bag size off-world | **none** | C **[1 Dec status: OPEN · T2.5 · No bag-size check off-world]** [#208](https://github.com/pipspcrepair-ops/GalHack/issues/208) |
| 15 Ledger zone names | **none**. FoldTest:232 builds on `ZoneLedger.StarZoneOf`, so it follows whatever scheme is there. | C **[1 Dec status: OPEN · T3.1a · No zone-name check]** [#213](https://github.com/pipspcrepair-ops/GalHack/issues/213) |
| 16 Bunker marker / home checks | **partial**: MoonTest:646-654 fails if a "bunker" marker shows on the moon (visor side only). | C **[1 Dec status: PARTLY · T2.5, T4.6 · MoonTest:613 checks visor marks on the moon; home checks not covered]** [#209](https://github.com/pipspcrepair-ops/GalHack/issues/209) |
| 17 Music reads the starter | **none**. MusicTest is starter and pure. | C **[1 Dec status: OPEN · T2.5 · MusicTest starter and pure]** [#210](https://github.com/pipspcrepair-ops/GalHack/issues/210) |
| 18 Lights near places | **none** | C **[1 Dec status: OPEN · T2.6 · No check]** [#190](https://github.com/pipspcrepair-ops/GalHack/issues/190) |
| 19 Replicator markers | **none** (no test mentions replicators) | C **[1 Dec status: OPEN · T2.5 · No replicator test]** [#211](https://github.com/pipspcrepair-ops/GalHack/issues/211) |
| 20 Cave/bunker rules | **none** | C **[1 Dec status: OPEN · T2.6 · No check]** [#191](https://github.com/pipspcrepair-ops/GalHack/issues/191) |
| 21 Deposit discovery IDs | **none** | C **[1 Dec status: OPEN · T3.1a · No check]** [#214](https://github.com/pipspcrepair-ops/GalHack/issues/214) |
| 22 One "moon" discovery for every body | **none** (discoveries only in PlayerTest, ChartTest) | L **[1 Dec status: OPEN · T3.1a · No check]** [#215](https://github.com/pipspcrepair-ops/GalHack/issues/215) |
| 23 Wreck charting by bare ID | **none** | L **[1 Dec status: OPEN · T3.1a · No check]** [#216](https://github.com/pipspcrepair-ops/GalHack/issues/216) |
| 24 Species IDs | **none** | L **[1 Dec status: OPEN · T3.1a · No check]** [#217](https://github.com/pipspcrepair-ops/GalHack/issues/217) |
| 25 Compass in orbit | **none** (compass only in BuildTest, starter) | L **[1 Dec status: OPEN · T2.5 · No compass-in-orbit check]** [#196](https://github.com/pipspcrepair-ops/GalHack/issues/196) |
| 26 Two salvage systems | **none, and both locked in**: OrbitTest salvages by the orbit hands, SleeperToolTest by the tool. Nothing compares them. | C **[1 Dec status: OPEN · T4.3 · Both salvage paths still tested apart (T0.3 left the asserted bugs for T4.3)]** [#267](https://github.com/pipspcrepair-ops/GalHack/issues/267) |
| Wider 6: unwire on leave | **coarse**: levels in WarpTest:203-213, RoundTripTest:707 and FoldTest `Level` (nodes, objects, bodies, memory with 15 % + 40 MB slack) catch big leaks only. | C **[1 Dec status: FIXED · T1.2 · AttachTest:99 checks no start-world list holds the ship flown away (T1.2 DONE 2bcc0aac)]** |

### Structure audit (docs/structure-audit.md)
**Wrong in play today**

| Finding | Catching test | Sure |
|---|---|---|
| C-A1 StartWorld static | **none, and worked around**: LayersTest.Load:26-27 and LayersTest.Strikes:63-64, 186-187 set `PoiSiting.StartWorld = false` by hand. DressSweep:177 sets it true. | C **[1 Dec status: FIXED · T1.1 · WorldBuildTest:102-109 checks contexts; LayersTest no longer sets StartWorld by hand (T1.1 DONE c503bf4e)]** |
| C-A2 Forced roll on every world | **none** (MatrixTest checks the start only) | L **[1 Dec status: FIXED · T1.1 · WorldBuildTest:106-107 a plain world rolls its own profile, force empty]** |
| C-B1 Vessel weather leak | **none** | L **[1 Dec status: FIXED · T1.2 · AttachTest:92 lightning on the moon reaches the ship there]** |
| C-B2 Shots and frame shifts | **none**. CombatTest.World:65 only compensates for starter shifts. | C **[1 Dec status: FIXED · T1.2 · AttachTest:112-117 a round over the moon follows its frame shift]** |
| B-B1 Three blasts | **none** (HazardTest and WeaponTest each test their own) | L **[1 Dec status: OPEN · T4.1 · No blast comparison test]** [#247](https://github.com/pipspcrepair-ops/GalHack/issues/247) |
| B-B5 Two people sims | **none** | L **[1 Dec status: OPEN · T4.1 · No check]** [#249](https://github.com/pipspcrepair-ops/GalHack/issues/249) |
| B-B8 Coreless hulk taken whole | **the test asserts the bug**: SleeperToolTest:286-297 ("no core" → back in the bag whole) | C **[1 Dec status: OPEN · T4.3 · SleeperToolTest:276 still asserts "no core" comes back whole (left to T4.3)]** [#268](https://github.com/pipspcrepair-ops/GalHack/issues/268) |
| B-B14 Shelter nine ways | **none** (no hole or POI-doorway case) | L **[1 Dec status: OPEN · T4.4 · No hole or doorway shelter case]** [#279](https://github.com/pipspcrepair-ops/GalHack/issues/279) |
| B-B25 Tornado felling bypass | **passes with the bug**: ClimateTest:466 checks only that the tree is in `Planet.Felled`. | C **[1 Dec status: OPEN · T4.7 · ClimateTest:456 still checks only Planet.Felled]** [#299](https://github.com/pipspcrepair-ops/GalHack/issues/299) |
| B-B26 Overflow lost or mislabelled | **none** | L **[1 Dec status: OPEN · T4.7 · No check]** [#300](https://github.com/pipspcrepair-ops/GalHack/issues/300) |
| A-5.1 Loot seeded by cell | **none** | L **[1 Dec status: OPEN · T3.1a · No check]** [#227](https://github.com/pipspcrepair-ops/GalHack/issues/227) |
| A-4.4 Creature ID across a patch move | **none** | L **[1 Dec status: OPEN · T3.1a · No check]** [#222](https://github.com/pipspcrepair-ops/GalHack/issues/222) |
| B-B10 Wreck-site progress resets | **none** | L **[1 Dec status: OPEN · T3.2 · No check]** [#239](https://github.com/pipspcrepair-ops/GalHack/issues/239) |
| B-B16 Gravity constants | **partial**: GravityTest:21-27 covers the sleeper, bag and Skiff, but not the bike, creature hops, spit, the tornado throw or particles. | C **[1 Dec status: OPEN · T4.5 · GravityTest unchanged for the bike and hops]** [#287](https://github.com/pipspcrepair-ops/GalHack/issues/287) |
| B-B3 POI vs structure damage | **none** comparing them | L **[1 Dec status: OPEN · T4.2 · No comparison]** [#263](https://github.com/pipspcrepair-ops/GalHack/issues/263) |
| C-D3 Guards two ways | **none** found | U **[1 Dec status: OPEN · T5.1 · No guard test]** [#340](https://github.com/pipspcrepair-ops/GalHack/issues/340) |
| C-D2 Storm harm by label | **none** | L **[1 Dec status: OPEN · T5.1 · No check]** [#341](https://github.com/pipspcrepair-ops/GalHack/issues/341) |
| B-B2 Two health units | **none** | L **[1 Dec status: OPEN · T4.1 · No check]** [#248](https://github.com/pipspcrepair-ops/GalHack/issues/248) |
| B-B24 Three marker lists | **partial**: MoonTest:646-654 (visor only) | C **[1 Dec status: PARTLY · T4.6 · MoonTest visor marks only]** [#292](https://github.com/pipspcrepair-ops/GalHack/issues/292) |
| C-C1/C2 Creative copies | **none** | L **[1 Dec status: FIXED · T1.3 · RulesTest:115-140 checks mode switched while away reaches every world's machine (T1.3 DONE 73f41f8a)]** |

**The rest**

| Group | Catching test | Sure |
|---|---|---|
| Co-op (A-R1, A-R2, A-2.7, A-R3, A-6.3) | **none**: the slice can't make a second sleeper (see 3) | C **[1 Dec status: OPEN · T2.3 · Harness.AddSleeper a stub until T2.3]** [#153](https://github.com/pipspcrepair-ops/GalHack/issues/153) |
| A-6.4 (several clocks) | **partial**: MoonTest:584 and RoundTripTest:539 check that every sky in the home system tells one day | C **[1 Dec status: PARTLY · T2.4 · One-day checks remain; galaxy clock T2.4 not started]** [#173](https://github.com/pipspcrepair-ops/GalHack/issues/173) |
| Saves (A-R4, A-R5) | **none** for PoiSite IDs, place memory or seeds. ZoneTest reloads the ledger only. | C **[1 Dec status: OPEN · T3.1a, T3.3b · SaveAndReload a stub; no ID checks]** [#229](https://github.com/pipspcrepair-ops/GalHack/issues/229) |
| A-6.1/6.2 (galaxy from the start world) | **partial**: FoldTest:533 checks that other stars rebuild the same from their seed, and GalaxyTest gives "same seed, same galaxy". Neither compares the home system with what the galaxy would make. | C **[1 Dec status: PARTLY · T2.9 · FoldTest and GalaxyTest partial; SameWorldTest (T1.5) checks same seed same worlds; home vs galaxy not compared]** [#141](https://github.com/pipspcrepair-ops/GalHack/issues/141) |
| Content growth (C-D1, D4, D5, G1, G2, G3, H1) | **none** | L **[1 Dec status: PARTLY · T5.1, F5 · G1, G2 now checked by the T1.4 probe (RulesTest:157); D1, D4, D5, G3, H1 none]** [#349](https://github.com/pipspcrepair-ops/GalHack/issues/349) |

### Uncaught, grouped by system
| System | Uncaught findings |
|---|---|
| **Player systems off-world** | #1, #2a, #2b, #5, #9, #10, #11, #12, #14, #17, #25, C-B2, B-B16 (bike) **[1 Dec status: PARTLY · T2.5 · C-B2 caught (AttachTest); the rest uncaught]** [#212](https://github.com/pipspcrepair-ops/GalHack/issues/212) |
| **World-owned content off-world** | #3, #4, #6, #18, #20, C-A1, C-A2, C-G1 **[1 Dec status: PARTLY · T2.6 · C-A1, C-A2, C-G1 caught (WorldBuildTest, RulesTest probe); #3, #4, #6, #18, #20 not]** [#212](https://github.com/pipspcrepair-ops/GalHack/issues/212) |
| **Persistence and identity** | #7 (except containers), #8, #15, #19, #21, #22, #23, #24, A-R4, A-R5, A-4.4, A-5.1, B-B10 **[1 Dec status: OPEN · T3.1a, T3.2 · None caught yet]** [#229](https://github.com/pipspcrepair-ops/GalHack/issues/229) |
| **Co-op** | all of S1, S2 and S7 **[1 Dec status: OPEN · T2.3 · AddSleeper stub]** [#153](https://github.com/pipspcrepair-ops/GalHack/issues/153) |
| **Unification bugs** | B-B1, B-B2, B-B3, B-B5, B-B14, B-B26, #26/B-B8 (asserted), B-B25 (asserted), C-D2, C-D3, C-C1/C2 **[1 Dec status: PARTLY · T4.1, T4.2, T4.3, T4.4, T4.7, T5.1 · C-C1/C2 caught (RulesTest); the rest uncaught or asserted]** [#253](https://github.com/pipspcrepair-ops/GalHack/issues/253) |

---

## 3. Harness gaps

**Start on any body or another star: not possible.**
- `Game.Begin` always makes one zone, "Surface", from `World.Spec()` (src/Game/Game.cs:237). C **[1 Dec status: PARTLY · T2.9, T3.4 · WorldChoice.Start and Harness travel to a start (T0.1a 9de2a009); the game still begins on one Surface]** [#140](https://github.com/pipspcrepair-ops/GalHack/issues/140)
- `WorldChoice` holds only seed, archetype, variant, width and force (src/Game/WorldChoice.cs:17), with no star or body. C **[1 Dec status: FIXED · T0.1a · WorldChoice takes a start WorldKey (T0.1a DONE 917c3613)]**
- The sleeper spawns at the starter bunker (src/Game/Game.Start.cs:63). C **[1 Dec status: OPEN · T2.3 · Sleeper still wakes at the start bunker (Game.Start.cs)]** [#140](https://github.com/pipspcrepair-ops/GalHack/issues/140)
- `--type barren` (WorldChoice.cs:78-82) and `--size` give an airless or small *starter*. That is still `Game.Surface`, so every "home" special case takes its home path and the audit's off-world bugs can't show. C **[1 Dec status: PARTLY · T3.4 · --start reaches other bodies; forced types still a start world]** [#244](https://github.com/pipspcrepair-ops/GalHack/issues/244)
- Other bodies are reached only by flying (Pilot.cs:53-238). **[1 Dec status: PARTLY · T0.1a · Shared Harness steps (42964e79) but bodies still reached by flying]** [#674](https://github.com/pipspcrepair-ops/GalHack/issues/674)
  - MoonTest has a 26-minute watchdog (MoonTest.cs:44). **[1 Dec status: FIXED · T0.3 · One watchdog, Backstop.Limit (171cb9e2, e656e12d); private timers deleted]**
  - Each test hand-rolls its own "skip the cruise" teleport: MoonTest.cs:713-718, Staging.Moon.cs:226. C **[1 Dec status: FIXED · T0.1a · Trip steps live once on the Harness (42964e79)]**

**Two players: not possible.**
- `Game.Survivor` is one property with a private setter (src/Game/Game.cs:70), and no test makes a second one. C **[1 Dec status: OPEN · T2.3 · Game.Survivor still one; AddSleeper fails loudly until T2.3]** [#153](https://github.com/pipspcrepair-ops/GalHack/issues/153)
- Only `prototypes/coop/tests/TestAgent.cs` runs host plus client, and it does so outside the slice. C **[1 Dec status: OPEN · F4 · Only coop TestAgent runs host plus client]** [#363](https://github.com/pipspcrepair-ops/GalHack/issues/363)

**Save and reload: not possible in the slice.**
- The escape menu draws "NO SAVES YET" (src/Ui/EscapeMenu.cs:317), and EscapeMenuTest:317 asserts that SAVE and LOAD do nothing. C **[1 Dec status: OPEN · T3.3b · EscapeMenu.cs:317 NO SAVES YET; EscapeMenuTest:298 asserts SAVE does nothing]** [#240](https://github.com/pipspcrepair-ops/GalHack/issues/240)
- The nearest things are ZoneTest (a ledger reload under fault injection) and FoldTest's ledger restore of a crate at another star. C **[1 Dec status: OPEN · T3.3b · Unchanged]** [#352](https://github.com/pipspcrepair-ops/GalHack/issues/352)
- Full save tests exist only in `prototypes/saves/tests`. C **[1 Dec status: OPEN · T3.3b · Unchanged]** [#352](https://github.com/pipspcrepair-ops/GalHack/issues/352)

**Move between worlds and check that systems follow: presentation only.**
- Three hand-written copies check that nothing of a zone you left still shows:
  - WarpTest `Leftovers` :557-599 **[1 Dec status: PARTLY · T1.4 · World probe now asks every system present and attached (T0.1a, T1.4); copies remain]** [#124](https://github.com/pipspcrepair-ops/GalHack/issues/124)
  - RoundTripTest `Settle` :458-560 **[1 Dec status: PARTLY · T1.4 · As above]** [#124](https://github.com/pipspcrepair-ops/GalHack/issues/124)
  - FoldTest `OnlySky`/`OnlyHere` :696-703 **[1 Dec status: PARTLY · T1.4 · As above]** [#124](https://github.com/pipspcrepair-ops/GalHack/issues/124)
- Together they cover sky, lights, sounds, globes, gravity, the camera and suit `Beyond`. C **[1 Dec status: PARTLY · T1.4 · As above]** [#124](https://github.com/pipspcrepair-ops/GalHack/issues/124)
- None asks a behavioural system which world it acts in: suit climate source, wildlife target and events, weather observer, places stack, doors, bike, debris, map, music, discoveries. C **[1 Dec status: PARTLY · T2.5 · Probe covers presence; which world each player system acts in is T2.5]** [#212](https://github.com/pipspcrepair-ops/GalHack/issues/212)

**No shared test base.**
- `Check`/`Fail` and the pass/fail tally are copied into 81 files in slice/tests, and Driver.cs:18 only drives input. C **[1 Dec status: FIXED · T0.1b · One shared Check (66763e68, T0.1b DONE 33fc912c)]**
- The library tests each have their own as well: deco/tests/TestBase.cs, manufacturing/tests/TestBase.cs, saves/tests/TestLog.cs. C **[1 Dec status: OPEN · deco and manufacturing TestBase.cs still separate]** [#695](https://github.com/pipspcrepair-ops/GalHack/issues/695)

**Where the ability should go (one feature, not per-test hacks):**
1. **Game side (it falls out of S6/R6):**
   - `WorldChoice` carries a start world key (star, body), and `Game.Begin` (Game.cs:237) makes the start zone from it. **[1 Dec status: FIXED · T0.1a · WorldChoice start key (T0.1a)]**
   - The galaxy comes from a game seed, and the starter is just the body picked in it. **[1 Dec status: OPEN · T2.9 · PlanetWorld.Galaxy.cs:26 Galaxy.Make(spec.Seed)]** [#141](https://github.com/pipspcrepair-ops/GalHack/issues/141)
   - Tests need nothing more than `--on=moon|airless|world|abroad` for a random body of that kind (never a pinned one). **[1 Dec status: FIXED · T0.1a · --start picks the body (9de2a009)]**
2. **Test side: one `Harness` beside Driver.cs**, owning the tally and a few calls: **[1 Dec status: PARTLY · T2.3, T3.3b · Harness built; AddSleeper and SaveAndReload stubs]** [#153](https://github.com/pipspcrepair-ops/GalHack/issues/153)
   - `Arrive(body)`: through the real crossing or `Handover`, not a node teleport. **[1 Dec status: FIXED · T0.1a · Harness travel built (9de2a009, 42964e79)]**
   - `AddSleeper()`: once S1 gives a Sleeper list. **[1 Dec status: OPEN · T2.3 · Stub]** [#153](https://github.com/pipspcrepair-ops/GalHack/issues/153)
   - `SaveAndReload()`: through the saves core the ledger already uses. **[1 Dec status: OPEN · T3.3b · Stub]** [#352](https://github.com/pipspcrepair-ops/GalHack/issues/352)
   - `WorldProbe(sleeper)`: after every arrival, asserts that each player-owned system reads that sleeper's world and each world-owned system belongs to it. The audit's ownership list becomes a checklist. **[1 Dec status: FIXED · T0.1a, T1.4 · World probe runs on start, orbit, moon, another star (T1.4 slice 1)]**
3. **test-all:**
   - Read `--on` from a second `.args` variant per scene, so a share of each suite runs off the starter on every gate. **[1 Dec status: UNSURE · Gate runs .passes variants; per-scene --start variant not checked]** [#718](https://github.com/pipspcrepair-ops/GalHack/issues/718)
   - Fix the existing hole: ClimateTest.args is only `--fixed-fps 60`, so `--airless` (ClimateTest.cs:74) never runs. **[1 Dec status: FIXED · T0.3 · ClimateTest.passes runs --airless and --lava]**

---

## 4. Weak checks

**Always pass**
- WarpTest:681 `Check(true, "... had no zone of its own ...")` adds a pass for nothing. C **[1 Dec status: FIXED · T0.3 · No Check(true in slice tests]**
- PopTest:116 and PopTest.Reach:114 log a skip as a pass. C **[1 Dec status: FIXED · T0.3 · 735bdbe1 changed PopTest skips to fails]**
- BuildTest:190 and :325, and GalaxyTest:171, are `Check(true, …)` summary lines. Their inner failures are probably counted before them. L **[1 Dec status: FIXED · T0.3 · No Check(true in BuildTest or GalaxyTest]**

**Silent skip: the branch is left with a print and no failure.** No test fails when every branch skipped; none counts that anything ran. C
| File | Lines |
|---|---|
| AftermathTest | 126 **[1 Dec status: FIXED · T0.3 · 735bdbe1 changed it (Wanted)]** |
| BonesTest | 189, 216 **[1 Dec status: FIXED · T0.3 · 735bdbe1 changed it (Wanted)]** |
| ClimbTest | 121 **[1 Dec status: FIXED · T0.3 · 735bdbe1 changed it (Wanted)]** |
| CombatTest | 228, 251, 312 **[1 Dec status: PARTLY · T0.7 · 735bdbe1 touched it; test-audit (30 Nov) still finds a print exit]** [#83](https://github.com/pipspcrepair-ops/GalHack/issues/83) |
| CrowdTest | 175, 191, 343, 367 **[1 Dec status: PARTLY · T0.7 · 735bdbe1 touched it; test-audit (30 Nov) still finds 5 print exits]** [#95](https://github.com/pipspcrepair-ops/GalHack/issues/95) |
| FallTest | 143, 464, 511, 518, 607 **[1 Dec status: PARTLY · T0.7 · 735bdbe1 touched it; FallTest still has 5 "not tried here" exits]** [#98](https://github.com/pipspcrepair-ops/GalHack/issues/98) |
| ClimateTest | 275, 300, 448, 488 **[1 Dec status: PARTLY · T0.7 · 735bdbe1 touched it; test-audit (30 Nov) still finds a print exit]** [#90](https://github.com/pipspcrepair-ops/GalHack/issues/90) |
| FogLayerTest | 121 **[1 Dec status: FIXED · T0.3 · 735bdbe1 changed it (Wanted)]** |
| MoonTest | 703-706 (the second moon) **[1 Dec status: PARTLY · T0.7 · 735bdbe1 touched it; test-audit (30 Nov) still finds a print exit]** [#138](https://github.com/pipspcrepair-ops/GalHack/issues/138) |
| PlaceTest | 824 **[1 Dec status: FIXED · T0.3 · 735bdbe1 changed it (Wanted)]** |
| ScavTest | 151 **[1 Dec status: PARTLY · T0.7 · 735bdbe1 touched it; test-audit (30 Nov) still finds 6 print exits]** [#107](https://github.com/pipspcrepair-ops/GalHack/issues/107) |
| SliceTest | 437 **[1 Dec status: FIXED · T0.3 · 735bdbe1 changed it (Wanted)]** |
| StartleTest | 142, 358 **[1 Dec status: PARTLY · T0.7 · 735bdbe1 touched it; test-audit (30 Nov) still finds a print exit]** [#107](https://github.com/pipspcrepair-ops/GalHack/issues/107) |
| StrideTest | 425 **[1 Dec status: FIXED · T0.3 · 735bdbe1 changed it]** |
| VehicleGroundTest | 482 **[1 Dec status: PARTLY · T0.7 · 735bdbe1 touched it; test-audit (30 Nov) still finds 3 print exits]** [#88](https://github.com/pipspcrepair-ops/GalHack/issues/88) |
| WarpTest | 349 **[1 Dec status: FIXED · T0.3 · 735bdbe1 changed it (Wanted)]** |

**Vacuous ORs:** IncidentalTest:77 (`_withTown == 0 ||`), :79 (`|| worlds.Count == 0`), :141 (`|| air.Count == 0`) and :208 (`|| made == 0`). C **[1 Dec status: FIXED · T0.3 · 735bdbe1 rewrote IncidentalTest; the OR forms are gone]**

**Masking setup:** every travel test freezes wildlife and calms the starter's weather before leaving (lines in 2). These are the two systems the audit says follow you wrongly. C **[1 Dec status: FIXED · T0.3 · f082fe63: travel tests no longer calm weather or freeze wildlife]**

**Counts instead of behaviour**
- FoldTest:327-330: number of creatures on the foreign world. **[1 Dec status: OPEN · T0.7 · FoldTest:297 still checks creatures == 0 by count]** [#139](https://github.com/pipspcrepair-ops/GalHack/issues/139)
- WildlifeTest:122 and :146: kinds and animals in view. **[1 Dec status: OPEN · T0.7 · WildlifeTest:117, 141 still count kinds and animals]** [#84](https://github.com/pipspcrepair-ops/GalHack/issues/84)
- MoonTest:654: places only printed. **[1 Dec status: PARTLY · T2.6 · MoonTest:613 now a visor check; places still only printed]** [#189](https://github.com/pipspcrepair-ops/GalHack/issues/189)
- WarpTest:203-213 and RoundTripTest:707: node and object levels. **[1 Dec status: UNSURE · T0.7 · Level checks reworked in T0.3 (cb7b5157); not re-read]** [#92](https://github.com/pipspcrepair-ops/GalHack/issues/92)
- `Leftovers`/`Settle`: whether a zone's nodes show, not whether systems act in the right world. **[1 Dec status: PARTLY · T1.4 · Probe adds system checks; Leftovers unchanged]** [#212](https://github.com/pipspcrepair-ops/GalHack/issues/212)

All C.

**Loose tolerances**
- MoonTest:555: the crossing lands within 80 m of the globe point. **[1 Dec status: UNSURE · Not re-read]** [#719](https://github.com/pipspcrepair-ops/GalHack/issues/719)
- MoonTest:606: a stride on the moon may slide 2× the world's, or 1 m. **[1 Dec status: UNSURE · Not re-read]** [#719](https://github.com/pipspcrepair-ops/GalHack/issues/719)
- RoundTripTest:708: p99 up to 1.3× plus 3 ms. **[1 Dec status: OPEN · RoundTripTest:667 p99 <= 1.3x + 3 ms]** [#720](https://github.com/pipspcrepair-ops/GalHack/issues/720)
- WarpTest:203: nodes +2 % or 40, objects +2 % or 200. **[1 Dec status: UNSURE · Moved to WarpLevelTest (T0.3); not re-read]** [#721](https://github.com/pipspcrepair-ops/GalHack/issues/721)
- WarpTest:207: managed memory +15 % plus 40 MB. **[1 Dec status: UNSURE · Moved to WarpLevelTest (T0.3); not re-read]** [#721](https://github.com/pipspcrepair-ops/GalHack/issues/721)

All C.

**Tests that assert the bug**
- SleeperToolTest:286-297 (B-B8). **[1 Dec status: OPEN · T4.3 · SleeperToolTest:276 "no core" case still there]** [#268](https://github.com/pipspcrepair-ops/GalHack/issues/268)
- ClimateTest:466 (B-B25 outcome). **[1 Dec status: OPEN · T4.7 · ClimateTest:456 Felled check]** [#299](https://github.com/pipspcrepair-ops/GalHack/issues/299)
- OrbitTest plus SleeperToolTest together lock in the two salvage paths (#26). **[1 Dec status: OPEN · T4.3 · Both salvage paths still tested apart]** [#267](https://github.com/pipspcrepair-ops/GalHack/issues/267)

All C.

**Gate gap:** ClimateTest.Airless runs only with `--airless`. ClimateTest.args doesn't pass it, and tools/test-all.ps1:47-50 reads only that file. C **[1 Dec status: FIXED · T0.3 · ClimateTest.passes has --airless]**

**Pinned RNGs (owner rule: never pin a seed)**
- `new Random(11)` ChartTest:64; `Random(7)` DamageTest:306 and GlobeChecks:39; `Random(11)`/`Random(3)` ThrusterSoundTest:284 and :293. **[1 Dec status: OPEN · ChartTest:65 Random(11), DamageTest:295 and GlobeChecks:39 Random(7), ThrusterSoundTest:276, 285]** [#722](https://github.com/pipspcrepair-ops/GalHack/issues/722)
- boarding/tests/SoakTest.cs:34 seeds `7000 + run`. **[1 Dec status: OPEN · boarding SoakTest.cs:34 seed = 7000 + run]** [#722](https://github.com/pipspcrepair-ops/GalHack/issues/722)
- PlaceTest:1363 `FindTown` walks seeds 1..60 to pick one to pin. **[1 Dec status: OPEN · T0.7 · PlaceTest.cs:1355 FindTown still there]** [#733](https://github.com/pipspcrepair-ops/GalHack/issues/733)

All C. These are test-input RNGs, not worlds, except the last two.
