# Test scene audit (30 Nov 2026)

**Frozen 1 Dec 2026 (owner: one home for each thing).** Every entry still open on 1 Dec now points at a GitHub issue (several entries may share one), its number beside its status tag. The status tags below are as they stood on 1 Dec; status lives on the issues from now on, and new bugs and features go straight to issues. This list is history.

**1 Dec status pass.** Every entry now ends with a `[1 Dec status: ...]` tag (FIXED, PARTLY, OPEN, SUPERSEDED or UNSURE, the task that owns what's left, and the evidence), checked against test-build's code and history; entries older than a week were only kept OPEN on code evidence. Older check tags and any "still current" claim above or below are out of date where they disagree.

Read-only audit of test-build's tree at G:\GalHack-wt\batch: all 179 scenes under prototypes/*/tests, tools/known-failures.tsv (261 rows), the gate logs of 29 and 30 Nov (about 60 runs, 293 scene results, mostly the scenes each branch touched; there is no full-suite run in those two days), the earlier coverage audit and the playtest list. Nothing was run or built. Bar: root-fix-tasks.md "A test counts only if" (one player-visible thing; direct set-up; fails for the owner's reason; passes on 5 fresh seeds; no check that can't fail, no print in place of a check).

How sure: scenes with gate results or rows were read in their structure (sections, set-up, check list). The ~60 model and library scenes with no rows and no failures were judged from their header, check count and set-up calls, not line by line. Row estimates are estimates.

## The worst offenders and the patterns behind them

1. **PlaceTest** (slice): 0 passes in 10 gate runs, 21 rows. It walks from the bunker to a place (645 m and 329 s in one log), then chains a door walk, a cache, a hidden room, salvage, a hunter, people and the walk out. When the walk stops short, every later check fails in a different way each run. It guards places, the core of the game.
2. **PlayerTest** (slice): 12 rows. A 10-stage playthrough from the pod to flying a vessel. Physics timing drifts from the ore walk on, so the same seed fails in a different base-building check each run.
3. **Poi\* sweeps** (PoiLooksTest 0/7, PoiCostsTest 0/6, PoiThousandsTest 0/3, PoiShapesTest 0/2): each run rolls hundreds of fresh places with zero tolerance, so a different rare room or shape fails each run. **31 rows for these Interiors checks are filed under "slice CrowdTest"**, which never prints them. They are dead rows, and PoiLooksTest's Interiors failures are reported as new on every gate.
4. **VehicleGroundTest**: 0/4. The lake run needs water within 750 m of the start, and the crash checks change from run to run on one seed (3 rows say so). It guards the owner's "vehicle sank into the ground and can't be driven".
5. **StartTest**: 1/9. The wake is timed in wall-clock seconds under gate load. The load-count checks are real bugs but share a scene with the walk.
6. **SurfaceTest**: 17 rows. 5,234 lines and 154 checks in one scene, 943 s under load, past the 900 s cap.
7. **WarpLevelTest / WarpTest / WorldBuildTest**: 5 of 11, 5 of 6, and 14 of 16 for WorldBuildTest's travel passes. "Rests metres up instead of on its gear" fails now and then, at the end of a build, climb, warp and descent chain.
8. **ClimateTest** (2/6; --lava 2/4), **CombatTest** (0/3), **OccupantTest** (0/2), **MoonTest** (0/3): they search the rolled world for their situation (a shut room behind a door, a lava shore within 8 km, someone who fires, a second light moon), and frame-budget checks run under 4-wide load.
9. **Stale fixtures**: building PlayTest, deco ArrangeTest and manufacturing WorkshopProbe fail on every run for a fixture reason, not a player-visible one (15 rows).

Patterns:
- **Chains:** the test reaches its situation by playing there, so one drift cascades. Some rows say so outright ("Follows the walk to the cache stopping short").
- **"Find it on this world":** Wanted turned quiet skips into failures, which shows the dependence but doesn't remove it.
- **Zero-tolerance sweeps over random rolls:** these are good generator reports but bad gate checks unless each failure replays from a printed seed.
- **Frame budgets inside functional scenes** run under gate load.
- **Prints standing in for checks:** print-and-leave skips are still in FallTest (13), ScavTest (6), CrowdTest (5), VehicleGroundTest (3), WindTest (2) and seven more.
- **The list hides broken tests:** about 40 rows are owned by "on some worlds" or "differs run to run", which the bar says must be fixed or deleted, never listed.

## Verdicts, one row per scene

Key: D = sets up its own situation directly; C = reaches it through a chain (stages); chk = number of Check calls in its files; gate = passes/runs in the 29-30 Nov logs; rows = known-failure rows now; go = rows that would go when the verdict's fix lands.

### slice (the game itself)

| Scene | Verdict | Why | Rows / go |
|---|---|---|---|
| PlaceTest | SPLIT | C: about 8 stages from the pod, 89 chk, 68 prints, 25 early exits. Gate 0/10, fails differently on each seed and run (playtest list). Into: PlaceWalkInTest (stood at a random place's way in: walks to a cache through doors, stairs and ladders), PlaceLootTest (stood at an open cache and a hidden panel: E, TAKE ALL, the crack, salvage into the bag), PlacePeopleTest (stood among a held place's people: capsules block, two pass in a doorway, a braced guard, running for cover), CreatureShotTest (a flyer set 10 m off in clear air: the shot lands, blood shows), PlaceBuildCostTest (quiet: a place stands up inside the frame budget, a merged cube splits back) | 21 / 17 **[1 Dec status: FIXED · T0.7 · split, test-build b582d8f0: PlaceWalkInTest, PlaceLootTest, PlacePeopleTest, CreatureShotTest, PlaceBuildCostTest; its 21 rows gone, 11 exact rows for real bugs, each owned]** |
| PlayerTest | SPLIT | C10 by design, 80 chk. Physics drift makes the same seed fail differently (6 rows), and the gather loop finds nothing on some worlds (6 rows). Keep a thin LoopTest whose point is the chain (about 8 milestone checks: woke, out, a core, a base, a vessel, flew, landed, died and got the bag back). Move the detail to GatherTest (stood beside a deposit or plant of each kind), InventoryHandsTest (a body's loot given directly: drag, shift-click, split, take all), BaseBuildTest (a core set on flat ground beside the sleeper: containers, generator, constructor, steel), TabMenuTest, JetpackAlertTest | 12 / 12 **[1 Dec status: FIXED · T0.7 · split, test-build eca286a7: LoopTest and five focused scenes; PlayerTest and its 12 rows gone]** |
| SliceTest | MERGE | Into LoopTest and focused scenes. An older copy of PlayerTest's chain (pod, locker, deposits, Skiff, fly 2 km), 72 chk, 13 early exits. Its bike checks duplicate VehicleGroundTest (2 rows). Unique: the Creative rebuild pays nothing and the Survival warnings come before harm | 2 / 2 **[1 Dec status: OPEN · T0.7 · not merged; covered nowhere else yet (the split's survey, 1 Dec): weather opens calm; fauna and blueprint numbers the same twice; the third-person figure turns with the view and walks; the bike set down, F on and off, an empty bike stops, E picks it up; chipping and sustained work; the plasma drill gathers faster; a trunk's collider goes the frame it is cut; the body weighs its blocks and shows the blueprint's four numbers; the pilot unhurt; the same hop flown twice; the run ends healthy. Deleting it needs the owner's OK]** [#87](https://github.com/pipspcrepair-ops/GalHack/issues/87) |
| StartTest | SPLIT | 1/9. Into WakeTest (wake, pod, locker, stairs, 50 m and back, timed in game ticks, not seconds) and LoadQuietTest (worlds built with no player: no typed place laid out or built unasked; a real bug, keep it failing). The wake row goes; the two load rows stay as real failures | 3 / 1 **[1 Dec status: OPEN · T0.7, T1.5 · SPLIT not done; scene unchanged in shape; 3 known-failure rows (3 outside the root fixes)]** [#93](https://github.com/pipspcrepair-ops/GalHack/issues/93) |
| VehicleGroundTest | SPLIT | 0/4, 1,414 lines, 23 chk, 3 print-and-leave exits. Into BikeCrashTest (a flat pad the test levels itself: crash, steep hit, drop, flip; fixed ticks, no shared physics state between cases), BikeWaterTest (sleeper and bike put on a shore found by a whole-map search, so no 750 m limit), VesselOverlapTest (Skiff set 0.4 m into a place's blocks; the 7.25 m row is a real bug). The tornado heading row stays | 6 / 4 **[1 Dec status: OPEN · T0.7 · SPLIT not done; scene unchanged in shape; 6 known-failure rows (6 outside the root fixes)]** [#88](https://github.com/pipspcrepair-ops/GalHack/issues/88) |
| ClimateTest | SPLIT | 2/6 plain; --airless 6/6; --lava 2/4 ("no lava shore within 8 km on 1 roll"). Into SwimTest (an animal and the sleeper put in deep water the test finds or digs), ShutRoomTest (a room the test builds and shuts, not "the nearest place with a shut room", which failed 3 times), StormHarmTest (the T4.4 exposure rows stay), LavaTest (a lava world with a shore found by map scan). The howl check moves to SoundTest | 7 / 5 **[1 Dec status: OPEN · T0.7, T4.4 · SPLIT not done; scene unchanged in shape; 8 known-failure rows (5 outside the root fixes)]** [#90](https://github.com/pipspcrepair-ops/GalHack/issues/90) |
| CombatTest | FIX | 0/3, .quiet, 50 chk. "No one fires" on some worlds, because it waits for the world's gang to notice. Set a raider with a rifle 30 m off in line of sight and a town guard with a raider in range. Move both firefight frame budgets to a quiet frame scene | 7 / 6 **[1 Dec status: OPEN · T0.7 · FIX not done; scene unchanged in shape; 7 known-failure rows (7 outside the root fixes)]** [#83](https://github.com/pipspcrepair-ops/GalHack/issues/83) |
| OccupantTest | FIX | 0/2, 2,362 lines, 77 chk, statistical checks over random places ("places roll no occupant from the world's mix on some seeds"). Make the mix checks a fixed number of rolls with a tolerance worked out from the weights; print the place and seed of each miss for replay; keep "what a place holds" per occupant with direct set-up | 6 / 3 **[1 Dec status: PARTLY · T0.7 · 2ed3454d made the crawler check exact; rest not done; 6 known-failure rows (6 outside the root fixes)]** [#94](https://github.com/pipspcrepair-ops/GalHack/issues/94) |
| CrowdTest | FIX | Its own 15 chk are sound (D, a settlement on a fresh world, 226 s). Its 31 rows are misfiled PoiTest Interiors texts that can never match. Turn its 5 print-and-leave exits into Wanted or a failure | 31 / 31 (refiled under the Poi scenes, or deleted by their fix) **[1 Dec status: OPEN · T0.7 · FIX not done; scene unchanged in shape; 3 known-failure rows (3 outside the root fixes)]** [#95](https://github.com/pipspcrepair-ops/GalHack/issues/95) |
| MoonTest | FIX | 0/3, C: builds the Skiff by hand, then climbs and crosses (26 min watchdog). Keep it as the one chain whose point is the flight up and down. The second-moon leg can't roll again, so give it its own scene through Harness.Travel. Move the moon's far-look brightness and the flight frame budget to quiet scenes | 3 / 1 **[1 Dec status: OPEN · T0.7 · FIX not done; scene unchanged in shape; 3 known-failure rows (3 outside the root fixes)]** [#138](https://github.com/pipspcrepair-ops/GalHack/issues/138) |
| OrbitTest | SPLIT | C: Skiff build, climb, derelict, float, door, loot, salvage, claim, back down; 64 chk, .quiet. Into DerelictTest (sleeper set beside a derelict in orbit: float, force the door, loot, salvage, claim) and OrbitLandingTest (a ship let go over a chosen globe point). Body directions stay with T2.4 | 6 / 3 **[1 Dec status: OPEN · T0.7, T2.3, T2.4, T2.8c · SPLIT not done; scene unchanged in shape; 6 known-failure rows (0 outside the root fixes)]** [#169](https://github.com/pipspcrepair-ops/GalHack/issues/169) |
| RoundTripTest | FIX | C3 loops by design, 45 min watchdog, weather calmed (masks off-world bugs). Use Harness.Travel for the legs, stop calming the weather, and check the systems follow you, not only node counts. Sky rows stay (T2.4) | 3 / 0 **[1 Dec status: OPEN · T0.7, T2.4 · FIX not done; scene unchanged in shape; 3 known-failure rows (0 outside the root fixes)]** [#96](https://github.com/pipspcrepair-ops/GalHack/issues/96) |
| WarpTest | FIX | 5/6, 234-541 s. Every leg flown, 7 shots. Landings move to LandingTest (below). Check the planet the warp target is (a rolled world's body). The Check(true) in the earlier audit is gone | 1 / 1 **[1 Dec status: OPEN · T0.7 · FIX not done; scene unchanged in shape; 1 known-failure rows (1 outside the root fixes)]** [#97](https://github.com/pipspcrepair-ops/GalHack/issues/97) |
| WarpLevelTest | FIX | 5/11, 522-649 s. Its point (levels hold across loops) is a chain; keep that. Landing rows move to LandingTest; "world state grows on every loop" with live weather is real | 4 / 2 **[1 Dec status: OPEN · T0.7 · FIX not done; scene unchanged in shape; 4 known-failure rows (3 outside the root fixes)]** [#97](https://github.com/pipspcrepair-ops/GalHack/issues/97) |
| WarpLevelFarTest | KEEP | 1/1, 469 s. Same script as WarpTest. Shares WarpTest's landing dependency | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| FoldTest | FIX | 3/5, 473-530 s. The sun-size cap (0.1 rad) is wrong for close worlds; derive it from star radius and distance. 22 early exits; counts creatures instead of checking behaviour (earlier audit) | 1 / 1 **[1 Dec status: OPEN · T0.7, T1.8 · FIX not done; scene unchanged in shape; 1 known-failure rows (1 outside the root fixes)]** [#139](https://github.com/pipspcrepair-ops/GalHack/issues/139) |
| WorldBuildTest | KEEP | 8/8 plain; --to=moon 7/8 and --to=star 7/8 throw in the harness's landing or fold, not in the check. Direct (plain pass) and a short Harness travel | 1 / 1 (via LandingTest) **[1 Dec status: OPEN · KEEP verdict; 1 known-failure rows remain (1 outside the root fixes)]** [#713](https://github.com/pipspcrepair-ops/GalHack/issues/713) |
| AttachTest | KEEP | 4/5, D through Harness.Travel. The one failure was a harness throw ("never reached the ship's controls") | 0 / 0 **[1 Dec status: OPEN · KEEP verdict; 1 known-failure rows remain (1 outside the root fixes)]** [#714](https://github.com/pipspcrepair-ops/GalHack/issues/714) |
| RulesTest | KEEP | Plain 3/5; --start=star 0/5, all world-probe lines. Fails for the right reason until T1.4/T2.6 land | 2 / 0 **[1 Dec status: OPEN · T2.6 · KEEP verdict; 1 known-failure rows remain (0 outside the root fixes)]** [#193](https://github.com/pipspcrepair-ops/GalHack/issues/193) |
| SameWorldTest | KEEP | 1/1 and --km=64 1/1, D, compares builds | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| FallTest | FIX | 5/5 but 13 print-and-leave exits ("not tried here") and 39 prints; 562-570 s. Put the person over a hole the test cuts, in a settlement the test seats; drop the water legs unless set up directly. The asleep-in-bed timing row is a test premise | 1 / 1 **[1 Dec status: OPEN · T0.7 · FIX not done; scene unchanged in shape; 1 known-failure rows (1 outside the root fixes)]** [#98](https://github.com/pipspcrepair-ops/GalHack/issues/98) |
| AftermathTest | FIX | 3/4, 243-356 s, 29 chk. The gunpoint trader wanders off before tossing its bag; hold its brain still during the set-up. The bag and body checks are fine | 2 / 2 **[1 Dec status: OPEN · T0.7 · FIX not done; scene unchanged in shape; 2 known-failure rows (2 outside the root fixes)]** [#99](https://github.com/pipspcrepair-ops/GalHack/issues/99) |
| BuildTest | KEEP | 2,690 lines, 248 chk, a declared systems test with teleports. Rows owned by T2.7. Big but not chained across sections | 5 / 0 **[1 Dec status: OPEN · T2.7 · KEEP verdict; 5 known-failure rows remain (0 outside the root fixes)]** [#234](https://github.com/pipspcrepair-ops/GalHack/issues/234) |
| ClimbTest | FIX | 10 chk over many places. Its built ladder is reached through a base build; build the ladder directly. Rows look like a real climb bug | 4 / 0 **[1 Dec status: OPEN · T0.7 · FIX not done; scene unchanged in shape; 4 known-failure rows (4 outside the root fixes)]** [#100](https://github.com/pipspcrepair-ops/GalHack/issues/100) |
| CoreTest | KEEP | 74 chk, D. Rows owned by T4.5 | 2 / 0 **[1 Dec status: OPEN · T4.5 · KEEP verdict; 2 known-failure rows remain (0 outside the root fixes)]** [#290](https://github.com/pipspcrepair-ops/GalHack/issues/290) |
| ArmTest | FIX | 6 chk, 12 prints, real owner bug (arms flip). Rows are real; print each flip's person, pose and tick so a fix can be proved | 9 / 0 **[1 Dec status: OPEN · T0.7 · FIX not done; scene unchanged in shape; 9 known-failure rows (9 outside the root fixes)]** [#101](https://github.com/pipspcrepair-ops/GalHack/issues/101) |
| StrideTest | KEEP | 9 chk, D (a pen in the sim), real owner bug | 5 / 0 **[1 Dec status: OPEN · KEEP verdict; 5 known-failure rows remain (5 outside the root fixes)]** [#715](https://github.com/pipspcrepair-ops/GalHack/issues/715) |
| ShotFeelTest | FIX | 31 chk. "First shot later than a second" depends on gate load; time it in ticks | 5 / 2 **[1 Dec status: OPEN · T0.7 · FIX not done; scene unchanged in shape; 5 known-failure rows (5 outside the root fixes)]** [#102](https://github.com/pipspcrepair-ops/GalHack/issues/102) |
| DressTest | KEEP | D (generator only), real interiors defects | 5 / 0 **[1 Dec status: OPEN · T1.7, T1.7b · KEEP verdict; 7 known-failure rows remain (5 outside the root fixes)]** [#677](https://github.com/pipspcrepair-ops/GalHack/issues/677) |
| FurnitureTest | KEEP | D, real walker jams | 3 / 0 **[1 Dec status: OPEN · KEEP verdict; 3 known-failure rows remain (3 outside the root fixes)]** [#716](https://github.com/pipspcrepair-ops/GalHack/issues/716) |
| EscapeMenuTest | KEEP | 51 chk, rows owned by T1.1/T1.2. The premise "SAVE and LOAD do nothing" must change when saves land | 3 / 0 **[1 Dec status: OPEN · T1.1, T1.2 · KEEP verdict; 3 known-failure rows remain (0 outside the root fixes)]** [#676](https://github.com/pipspcrepair-ops/GalHack/issues/676) |
| WindTest | FIX | 0/1, 30 chk, 2 print-and-leave exits. Four rows say a tornado doesn't carry a landed vehicle "as the impact rule says"; check that premise against the rule before calling it a bug | 5 / 1 **[1 Dec status: OPEN · T0.7 · FIX not done; scene unchanged in shape; 5 known-failure rows (5 outside the root fixes)]** [#103](https://github.com/pipspcrepair-ops/GalHack/issues/103) |
| LayersTest | KEEP | 2/2, 172-247 s, 67 chk over hundreds of rolls. Rows unowned (T0.5) | 2 / 0 **[1 Dec status: OPEN · KEEP verdict; 2 known-failure rows remain (2 outside the root fixes)]** [#584](https://github.com/pipspcrepair-ops/GalHack/issues/584) |
| LooseTest | FIX | 6 chk, 11 prints, 1 print-and-leave exit. Props cut off by hand on the tested ground | 2 / 0 **[1 Dec status: OPEN · T0.7 · FIX not done; scene unchanged in shape; 2 known-failure rows (2 outside the root fixes)]** [#104](https://github.com/pipspcrepair-ops/GalHack/issues/104) |
| BodyTest | KEEP | D, real Lava-world ray bug | 2 / 0 **[1 Dec status: OPEN · KEEP verdict; 2 known-failure rows remain (2 outside the root fixes)]** [#570](https://github.com/pipspcrepair-ops/GalHack/issues/570) |
| PowerTest | KEEP | 1/1, 82 chk. Its one row is a T1.1 race | 1 / 0 **[1 Dec status: OPEN · T1.1 · KEEP verdict; 1 known-failure rows remain (0 outside the root fixes)]** [#115](https://github.com/pipspcrepair-ops/GalHack/issues/115) |
| SkyshipTest | KEEP | 0/1, real spawn bug, 40 min watchdog | 1 / 0 **[1 Dec status: OPEN · T1.2 · KEEP verdict; 1 known-failure rows remain (1 outside the root fixes)]** [#185](https://github.com/pipspcrepair-ops/GalHack/issues/185) |
| HulkTest | KEEP | D (hulls built away from the world) | 1 / 0 **[1 Dec status: OPEN · KEEP verdict; 1 known-failure rows remain (1 outside the root fixes)]** [#571](https://github.com/pipspcrepair-ops/GalHack/issues/571) |
| IncidentalTest | FIX | Four vacuous ORs (`_withTown == 0 ||` and three more) can pass with nothing tested | 1 / 0 **[1 Dec status: OPEN · T0.7 · FIX not done; scene unchanged in shape; 1 known-failure rows (1 outside the root fixes)]** [#105](https://github.com/pipspcrepair-ops/GalHack/issues/105) |
| MatrixTest | KEEP | Row owned by T1.4 | 1 / 0 **[1 Dec status: OPEN · T1.4 · KEEP verdict; 1 known-failure rows remain (0 outside the root fixes)]** [#125](https://github.com/pipspcrepair-ops/GalHack/issues/125) |
| OrbitReliefTest | FIX | C: climbs and flies to the highest ground. Put the Skiff in the band over it through the harness | 1 / 1 **[1 Dec status: OPEN · T0.7 · FIX not done; scene unchanged in shape; 1 known-failure rows (1 outside the root fixes)]** [#106](https://github.com/pipspcrepair-ops/GalHack/issues/106) |
| SoundTest | KEEP | 39 chk, measured levels; gains the howl check | 1 / 0 **[1 Dec status: OPEN · KEEP verdict; 1 known-failure rows remain (1 outside the root fixes)]** [#644](https://github.com/pipspcrepair-ops/GalHack/issues/644) |
| StartleTest | FIX | 1 print-and-leave exit, 10 prints | 1 / 0 **[1 Dec status: OPEN · T0.7 · FIX not done; scene unchanged in shape; 1 known-failure rows (1 outside the root fixes)]** [#107](https://github.com/pipspcrepair-ops/GalHack/issues/107) |
| ThrusterSoundTest | KEEP | Pure synth, fixed test-input RNG (allowed) | 1 / 0 **[1 Dec status: OPEN · KEEP verdict; 1 known-failure rows remain (1 outside the root fixes)]** [#645](https://github.com/pipspcrepair-ops/GalHack/issues/645) |
| TownWalkTest | KEEP | D, real stuck wanderer | 1 / 0 **[1 Dec status: OPEN · KEEP verdict; 2 known-failure rows remain (2 outside the root fixes)]** [#717](https://github.com/pipspcrepair-ops/GalHack/issues/717) |
| WeaponTest | FIX | 68 chk. "The burnt one is frightened: 1 in 102": a check that rarely fails isn't a guard. Make the burn deterministic | 1 / 1 **[1 Dec status: OPEN · T0.7 · FIX not done; scene unchanged in shape; 1 known-failure rows (1 outside the root fixes)]** [#82](https://github.com/pipspcrepair-ops/GalHack/issues/82) |
| WildStartTest | KEEP | D split from StartTest, a real Ice-seed defect | 1 / 0 **[1 Dec status: OPEN · KEEP verdict; 1 known-failure rows remain (1 outside the root fixes)]** [#546](https://github.com/pipspcrepair-ops/GalHack/issues/546) |
| WildlifeTest | FIX | 5 chk, 16 prints; "few animals met" is a count on one world. Base the minimum on the world's rolled density | 1 / 1 **[1 Dec status: OPEN · T0.7 · FIX not done; scene unchanged in shape; 1 known-failure rows (1 outside the root fixes)]** [#84](https://github.com/pipspcrepair-ops/GalHack/issues/84) |
| HeldMergeTest | FIX | 1 chk, windowed; its watchdog row is machine load. Give it a .quiet or a longer limit | 1 / 1 **[1 Dec status: OPEN · T0.7 · FIX not done; scene unchanged in shape; 1 known-failure rows (1 outside the root fixes)]** [#85](https://github.com/pipspcrepair-ops/GalHack/issues/85) |
| CacheTest | KEEP | D, pure, 3 chk, 6/7; one miss is real | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| ChartTest | KEEP | Pure, 31 chk, 5/5 | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| GlobeTest | KEEP | Pure plus engine, 5/5 | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| ZoneTest | KEEP | Pure ledger with fault injection | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| BackstopTest | KEEP | Harness self-test, 5/5 | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| MusicTest | KEEP | 52 chk, 3/3 | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| SystemsTest | KEEP | Model, 60 chk, 318 s | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| GalaxyTest | KEEP | 74 chk, 2/2. Two pinned seeds compare "same seed, same galaxy" (allowed) | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| ForceFieldTest | KEEP | 2/2, D | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| ForecastTest | KEEP | 2/2, D | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| DustStormTest | KEEP | Weather model, 1/1 | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| FogLayerTest | KEEP | 1/1, D | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| ShakeTest | KEEP | 2/2, 105-150 s | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| DamageTest | KEEP | 3/3, 30-41 s, D | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| BonesTest | KEEP | 1/1, 155 s | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| GravityTest | KEEP | Forced 8 and 64 km worlds, D | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| RegionTest | KEEP | Weather model only | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| VortexTest | FIX | 1 print-and-leave exit; "thresholds off" control run is fine | 0 / 0 **[1 Dec status: OPEN · T0.7 · FIX not done; scene unchanged in shape; 0 known-failure rows (0 outside the root fixes)]** [#107](https://github.com/pipspcrepair-ops/GalHack/issues/107) |
| SeatTest | KEEP | Pure handling | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| SeatedTest | KEEP | D, every chair | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| PilotCamTest | KEEP | D, owner's camera bug | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| BarTest | KEEP | D, 31 chk | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| BlueprintTest | KEEP | Pure blueprint standards | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| CoreScanTest | KEEP | D | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| PlaceScanTest | KEEP | D | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| PlatingTest | KEEP | D | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| CrouchTest | KEEP | D | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| DarkTest | KEEP | D, .quiet | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| HazardTest | KEEP | D (nearest two hazards stood round you) | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| HorizonTest | KEEP | D, 3 chk | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| InsideTest | KEEP | D (place seated at the start, sleeper put at its way in): the model PlaceTest should follow | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| GunFeelTest | KEEP | D | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| SleeperToolTest | FIX | Asserts the coreless-hulk exploit as correct (earlier audit, B-B8); flip that check when the rule is fixed | 0 / 0 **[1 Dec status: OPEN · T0.7 · FIX not done; scene unchanged in shape; 1 known-failure rows (1 outside the root fixes)]** [#108](https://github.com/pipspcrepair-ops/GalHack/issues/108) |
| ScavTest | FIX | 6 print-and-leave exits ("no scavenger went"); seat a settlement with runners directly | 0 / 0 **[1 Dec status: OPEN · T0.7 · FIX not done; scene unchanged in shape; 0 known-failure rows (0 outside the root fixes)]** [#107](https://github.com/pipspcrepair-ops/GalHack/issues/107) |
| WoodsTest | KEEP | D (thickest wood near the start) | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| PopTest | KEEP | .manual, windowed pop-in | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| ZFightTest | n/a | Not on test-build (branch only); failed 1/1 on its branch | - **[1 Dec status: FIXED · T1.7, T1.7b · ZFightTest merged with T1.7 (faf5aaa9); T1.7b slices 1-3 done (e0772b72); 7 rows owned by T1.7b slices 4-6]** |

### planet-surface, planet-generator, poi-generator

| Scene | Verdict | Why | Rows / go |
|---|---|---|---|
| SurfaceTest | SPLIT | 5,234 lines, 154 chk, 193 awaits, over the 900 s cap. Into one scene per partial file (Infra, Shores, Tracks, City and Airport, Ground and Teeth, Plans and Eras, Shade and Lazy). Each "on random worlds" check prints a replayable seed and spot. Most rows are real infrastructure bugs that stay | 17 / 5 **[1 Dec status: OPEN · T0.7 · SPLIT not done; scene unchanged in shape; 17 known-failure rows (17 outside the root fixes)]** [#89](https://github.com/pipspcrepair-ops/GalHack/issues/89) |
| FaceTest | KEEP | 0/2, 4 chk, rays at what is drawn: it fails for the right reason (real mesher gaps) | 3 / 0 **[1 Dec status: OPEN · KEEP verdict; 3 known-failure rows remain (3 outside the root fixes)]** [#710](https://github.com/pipspcrepair-ops/GalHack/issues/710) |
| FloraTest | FIX | Canopy shots flaky since 14 Nov (682 of 692 stopped): a screenshot leg in a functional scene; move it out | 1 / 1 **[1 Dec status: OPEN · T0.7 · FIX not done; scene unchanged in shape; 1 known-failure rows (1 outside the root fixes)]** [#109](https://github.com/pipspcrepair-ops/GalHack/issues/109) |
| SeaTest | KEEP | 5/5, 9-11 s, D | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| SkyTest | KEEP | Windowed sky render, 23 chk | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| SteepGroundTest | FIX | 5 chk, 10 prints | 0 / 0 **[1 Dec status: OPEN · T0.7 · FIX not done; scene unchanged in shape; 0 known-failure rows (0 outside the root fixes)]** [#107](https://github.com/pipspcrepair-ops/GalHack/issues/107) |
| PaletteTest | KEEP | 11 chk, statistics with stated bounds | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| GenTest | FIX | Pins seed 7 for "plains are flat" (against the random-seed rule) and fails on every run; roll plains worlds fresh | 1 / 1 **[1 Dec status: OPEN · T0.7 · FIX not done; scene unchanged in shape; 1 known-failure rows (1 outside the root fixes)]** [#110](https://github.com/pipspcrepair-ops/GalHack/issues/110) |
| ViewTest | FIX | 6 chk, 3 are Check(true) timing lines ("settled in N s") that can't fail; give them limits | 0 / 0 **[1 Dec status: OPEN · T0.7 · FIX not done; scene unchanged in shape; 0 known-failure rows (0 outside the root fixes)]** [#105](https://github.com/pipspcrepair-ops/GalHack/issues/105) |
| SkySeamTest (planet-generator) | KEEP | The ground sky with a real galaxy; the closest to what the slice draws | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| PoiLooksTest | FIX | 0/7, a different set of Interiors and shape lines each run. Fixed rolls per family; each miss printed with family, seed, state and room; --replay; tolerance stated per check, not zero. Gets its 31 rows back from CrowdTest | 8 / 4 **[1 Dec status: OPEN · T0.7 · FIX not done; scene unchanged in shape; 8 known-failure rows (8 outside the root fixes)]** [#94](https://github.com/pipspcrepair-ops/GalHack/issues/94) |
| PoiFamiliesTest | KEEP | Rows name families (old_farm, sewage_works, works_complex) and fail the same way: real | 8 / 0 **[1 Dec status: OPEN · KEEP verdict; 8 known-failure rows remain (8 outside the root fixes)]** [#711](https://github.com/pipspcrepair-ops/GalHack/issues/711) |
| PoiShapesTest | FIX | 0/2, different lines each run (weed on nothing, rails); same treatment as PoiLooksTest | 4 / 2 **[1 Dec status: OPEN · T0.7 · FIX not done; scene unchanged in shape; 5 known-failure rows (5 outside the root fixes)]** [#94](https://github.com/pipspcrepair-ops/GalHack/issues/94) |
| PoiThousandsTest | FIX | 0/3, "zero failures among those placed" over thousands; print the failing layouts' seeds | 1 / 0 **[1 Dec status: OPEN · T0.7 · FIX not done; scene unchanged in shape; 1 known-failure rows (1 outside the root fixes)]** [#94](https://github.com/pipspcrepair-ops/GalHack/issues/94) |
| PoiArchTest | KEEP | 0/1, validation of named layouts, real | 1 / 0 **[1 Dec status: OPEN · KEEP verdict; 1 known-failure rows remain (1 outside the root fixes)]** [#712](https://github.com/pipspcrepair-ops/GalHack/issues/712) |
| PoiCostsTest | FIX | 0/6. The "averages under 250 ms" budget fails on load and runs in every gate; move it to a quiet frame check. The rare out-of-range sketches are real | 3 / 1 **[1 Dec status: OPEN · T0.7 · FIX not done; scene unchanged in shape; 3 known-failure rows (3 outside the root fixes)]** [#111](https://github.com/pipspcrepair-ops/GalHack/issues/111) |
| PoiInsideTest | KEEP | No gate data. Owns Interiors checks along with PoiLooksTest | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| PoiLootTest | KEEP | No gate data | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| PoiWalksTest | FIX | 2/2, but PoiTest.cs:2180 is a Check(true) per walk; a failed walk must fail | 0 / 0 **[1 Dec status: OPEN · T0.7 · FIX not done; scene unchanged in shape; 0 known-failure rows (0 outside the root fixes)]** [#105](https://github.com/pipspcrepair-ops/GalHack/issues/105) |

### Other prototypes

| Scene | Verdict | Why | Rows / go |
|---|---|---|---|
| building PlayTest | FIX | 0/4, stale large-grid Lancer fixture (nacelle too thin to cut); rebuild it on 1 m cells | 2 / 2 **[1 Dec status: OPEN · T0.7 · FIX not done; scene unchanged in shape; 2 known-failure rows (2 outside the root fixes)]** [#110](https://github.com/pipspcrepair-ops/GalHack/issues/110) |
| building BuildTest | KEEP | Pure core and mesher, 177 chk | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| building DamageTest | FIX | 3/3; one Check(true) ("an empty structure takes a crash without complaint") | 0 / 0 **[1 Dec status: OPEN · T0.7 · FIX not done; scene unchanged in shape; 0 known-failure rows (0 outside the root fixes)]** [#105](https://github.com/pipspcrepair-ops/GalHack/issues/105) |
| building OcclusionTest | KEEP | 1/1, .quiet | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| building SkySeamTest | DELETE | The building yard's own sky, which no player sees | 0 / 0 **[1 Dec status: FIXED · Deleted with owner OK (455898ed, 99dd173f)]** |
| deco ArrangeTest | FIX | 1/5 (one quiet rerun passed), pinned-seed templates expected to arrange a set way since the interiors passes. Check the arrangement rules on fresh seeds instead | 4 / 4 **[1 Dec status: OPEN · T0.7 · FIX not done; scene unchanged in shape; 4 known-failure rows (4 outside the root fixes)]** [#110](https://github.com/pipspcrepair-ops/GalHack/issues/110) |
| deco CatalogueTest | KEEP | 6/6, every entry | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| manufacturing WorkshopProbe | DELETE | 1/5, the prototype workshop's screens with stale 1 m-grid ids and redraw budget. The slice's BuildTest, PlayerTest and the new BaseBuildTest drive the real constructor, storage and salvage. Fix it instead if that scene ships | 9 / 9 **[1 Dec status: FIXED · Deleted with owner OK (455898ed, 99dd173f)]** |
| manufacturing ItemsTest | KEEP | 5/5, catalogue and recipes | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| manufacturing ProductionTest | KEEP | 164 chk, pure machines | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| physics-sandbox PhysicsTest | KEEP | 94 chk. Its row is a real tick-cost overrun, in quiet | 1 / 0 **[1 Dec status: OPEN · T2.2 · KEEP verdict; 1 known-failure rows remain (1 outside the root fixes)]** [#148](https://github.com/pipspcrepair-ops/GalHack/issues/148) |
| physics-sandbox SkySeamTest | DELETE | Sandbox-only sky | 0 / 0 **[1 Dec status: FIXED · Deleted with owner OK (455898ed, 99dd173f)]** |
| ship-handling HandlingTest | KEEP | 5/5 | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| saves SaveTest | KEEP | 3/3 recent; delegates to CoreTests. The room-clearance row is about saved places' heights (real) | 2 / 0 **[1 Dec status: OPEN · KEEP verdict; 2 known-failure rows remain (2 outside the root fixes)]** [#667](https://github.com/pipspcrepair-ops/GalHack/issues/667) |
| coop NetTest | KEEP | 7/7. Own failure counter (no Check), exits 1 on failure | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| coop SteamSmokeTest | KEEP | .manual; three Check(true) milestones after awaited calls | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| capital-base CapitalTest | KEEP | 52 chk, a declared loop on one world | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| boarding BoardingTest | KEEP | 76 chk, fresh worlds per group | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| boarding SoakTest | FIX | 0 chk: it prints the worst stuck time and fails by exit code only. Name the check | 0 / 0 **[1 Dec status: OPEN · T0.7 · FIX not done; scene unchanged in shape; 0 known-failure rows (0 outside the root fixes)]** [#105](https://github.com/pipspcrepair-ops/GalHack/issues/105) |
| diegetic-ui UiTest | KEEP | 5/5 | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| encounters DirectorTest | KEEP | 2/2, pure clock | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| encounters SkySeamTest | DELETE | Prototype space backdrop | 0 / 0 **[1 Dec status: FIXED · Deleted with owner OK (455898ed, 99dd173f)]** |
| invasions InvasionTest | KEEP | 87 chk, reduced soak | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| invasions InvasionSoakTest | KEEP | .manual soak | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| survival-vitals VitalsTest | KEEP | 63 chk, model then keys | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| terrain-digging DigTest | KEEP | 68 chk, pure core then scene | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| weather WeatherTest | KEEP | 60 chk | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| weather SkySeamTest | KEEP | The weather sky with clouds | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| wildlife BestiaryTest | SPLIT | 4,147 lines, 291 chk, 0/1. Into BestiaryRulesTest (pure rolls), BodiesTest (bones, masses, limbs through bodies) and a quiet PoseCostTest (the "twenty people pose in N ms" budget fails under load) | 5 / 1 **[1 Dec status: OPEN · T0.7 · SPLIT not done; scene unchanged in shape; 20 known-failure rows (20 outside the root fixes)]** [#112](https://github.com/pipspcrepair-ops/GalHack/issues/112) |
| wildlife CreaturesTest | KEEP | 2/3, a real tall-walker stair bug | 1 / 0 **[1 Dec status: OPEN · KEEP verdict; 1 known-failure rows remain (1 outside the root fixes)]** [#318](https://github.com/pipspcrepair-ops/GalHack/issues/318) |
| wildlife WildlifeTest | KEEP | 72 chk, a real planted-feet bug | 3 / 0 **[1 Dec status: OPEN · KEEP verdict; 3 known-failure rows remain (3 outside the root fixes)]** [#547](https://github.com/pipspcrepair-ops/GalHack/issues/547) |
| wildlife FlightTest | KEEP | Seeds printed for replay (the model to copy) | 1 / 0 **[1 Dec status: OPEN · KEEP verdict; 1 known-failure rows remain (1 outside the root fixes)]** [#317](https://github.com/pipspcrepair-ops/GalHack/issues/317) |
| wildlife GibsTest | KEEP | D, 6 chk, real | 1 / 0 **[1 Dec status: OPEN · KEEP verdict; 1 known-failure rows remain (1 outside the root fixes)]** [#548](https://github.com/pipspcrepair-ops/GalHack/issues/548) |
| wildlife LandformFaunaTest | KEEP | 8 chk | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| wildlife QuitProbe | KEEP | Exit code is the check | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| wildlife ShowroomProbe | KEEP | 4 chk | 0 / 0 **[1 Dec status: FIXED · KEEP verdict; no known-failure rows]** |
| wildlife SkySeamTest | DELETE | Prototype space backdrop (the same shader as encounters') | 0 / 0 **[1 Dec status: FIXED · Deleted with owner OK (455898ed, 99dd173f)]** |

### Tools, not tests (not run by the gate)

| Scene | Verdict | Why |
|---|---|---|
| Screenshot (one in each of 20 projects) | KEEP | Proof-shot stagers. The bar's "before shot that shows the bug, framed on it" belongs in their briefs **[1 Dec status: FIXED · Tool, KEEP; nothing to do]** |
| PaintSheet, CraftSheet, Atlas, LandformAtlas, SirenPreview | KEEP | Contact sheets and renders for the owner's eye **[1 Dec status: FIXED · Tool, KEEP; nothing to do]** |
| FlightShots, GunFeelShots, JetShots, JumpShots, LightShots, PopShots, WeaponShots | KEEP | Frame grabs **[1 Dec status: FIXED · Tool, KEEP; nothing to do]** |
| PlacePerf, Pacing, PopRoute | KEEP | Windowed measurement tools. PopRoute has 3 chk and 60 prints: treat as a report **[1 Dec status: FIXED · Tool, KEEP; nothing to do]** |
| MarkerSweep | KEEP | .manual windowed; 7 chk **[1 Dec status: FIXED · Tool, KEEP; nothing to do]** |
| DressSweep | FIX | 12 chk but never gated (not *Test); rename DressSweepTest or drop the checks **[1 Dec status: OPEN · T0.7 · DressSweep not renamed or trimmed]** [#113](https://github.com/pipspcrepair-ops/GalHack/issues/113) |
| OwnSweep | DELETE | 75 min of prints with 5 chk, never gated; OccupantTest and LayersTest cover what you meet **[1 Dec status: FIXED · OwnSweep.tscn deleted (test-build 455898ed)]** |

Totals over the 141 gated-name scenes (138 *Test, 3 *Probe) plus DressSweep and OwnSweep: **KEEP 90, FIX 38, SPLIT 8, MERGE 1, DELETE 6** (143 scenes; the seven SkySeamTests are counted one by one). The 20 Screenshot scenes and the 16 other tools stay as tools. ZFightTest is not counted.

## Ranking, worst first (how much each misleads)

| # | Scene | Why it ranks here |
|---|---|---|
| 1 | PlaceTest | Guards places, doors, caches and people; red every run; 21 rows; one walk stopping short fails about 10 checks |
| 2 | PlayerTest | Guards the whole loop; drifts on one seed; its failures land in whatever stage the drift reaches |
| 3 | PoiLooksTest (and the 31 misfiled CrowdTest rows) | Red every run with a different set; the list can't see it |
| 4 | VehicleGroundTest | The owner's sinking-vehicle bug; red every run, from geography and drift |
| 5 | StartTest | The first minute of play; the wake fails under load |
| 6 | SurfaceTest | Can't finish inside the cap, so a merge can't prove it whole |
| 7 | WarpLevelTest / WarpTest | Intermittent landings at the end of a long chain |
| 8 | ClimateTest | Situations searched for, not made; the --lava pass often has nothing to test |
| 9 | CombatTest | "No one fires" depends on the world; frame checks under load |
| 10 | OccupantTest | Statistical checks with no stated tolerance |
| 11 | SliceTest | A second loop chain beside PlayerTest |
| 12 | MoonTest | Chained flight; a second-moon leg that can't reroll; brightness and frame checks bundled in |
| 13 | OrbitTest | 9-stage chain for derelict checks |
| 14 | WorkshopProbe, ArrangeTest, building PlayTest | Red for a fixture reason on every run (15 rows) |
| 15 | FallTest | Green, but 13 legs can leave with a print, so green doesn't mean they ran |

## Rows that go (estimate)

The go column adds up to **130 of the 261 rows** (half):
- 31 misfiled CrowdTest rows (refiled, then fixed or deleted with the Poi sweeps);
- 29 from the two big splits (PlaceTest 17, PlayerTest 12);
- 15 stale-fixture rows (WorkshopProbe 9, ArrangeTest 4, PlayTest 2);
- about 55 spread over the rest: rows whose cause reads "on some worlds", "now and then" or "differs run to run" (40 such rows in all), landings, and frame budgets moved out of the gate pool.

About 131 rows stay. 25 are owned by root-fix tasks (T1.1, T1.2, T1.4, T2.4, T2.6, T2.7, T4.4, T4.5). The rest are real bugs (generator, mesher, interiors, arms, strides, pathing), and a focused test should keep failing on them, the same way each time, until they are fixed. Under the bar, those that fail on only some seeds must also print a replayable seed.

## Rewrites in recommended order

1. **Refile the 31 CrowdTest rows** (an hour, no code). Move them to poi-generator PoiLooksTest or PoiInsideTest, whichever prints each text, so the gate stops calling PoiLooksTest's known Interiors failures new. 31 rows leave CrowdTest. **[1 Dec status: FIXED · Done 30 Nov (test-build 1ee7ac67, 794d16b2): 28 Interiors rows off CrowdTest]**
2. **Split PlaceTest** (the biggest gain). Each new scene seats a random place of a random family near a fresh start and puts the sleeper where its check begins, as InsideTest already does: **[1 Dec status: FIXED · T0.7 · test-build b582d8f0: the five scenes; PlaceTest and its 21 rows gone (see Done)]**
   - PlaceWalkInTest: from the way in to a cache, through doors, stairs and ladders, on 5 places;
   - PlaceLootTest: E and TAKE ALL at a cache; the cracked panel and the hidden stash; salvage puts the piece in the bag;
   - PlacePeopleTest: you can't walk through a standing person; two pass in a doorway; a braced guard holds; the unarmed run for cover;
   - CreatureShotTest: a shot at a flyer in clear air lands, and blood shows;
   - PlaceBuildCostTest (quiet): built inside the frame budget; a merged cube splits back.
   The 645 m walk goes, and with it about 17 rows.
3. **Split PlayerTest**. Keep LoopTest as the one declared chain with milestone checks only; it is allowed to be slow and runs once a batch. GatherTest stands the sleeper beside each deposit kind, a plant and burnstone, and checks the tool's yield. InventoryHandsTest, BaseBuildTest, TabMenuTest and JetpackAlertTest each set up their own bag, core or menu. Fold SliceTest's unique checks (the Creative rebuild is free, Survival warns before harm) into these, then delete SliceTest. About 14 rows go. **[1 Dec status: FIXED · T0.7 · test-build eca286a7; SliceTest not yet folded in (its row below)]**
4. **One LandingTest for every flight scene**. A Skiff let go 30 m over a random body (a world, a moon, a high-g world, a new zone) must rest on its gear. It replaces the landing legs in WarpTest, WarpLevelTest, WorldBuildTest, OrbitTest and MoonTest. Those scenes then reach their bodies by Harness.Travel or a direct placement, except MoonTest, whose point is the flight. About 6 rows go. **[1 Dec status: OPEN · T0.7 · No LandingTest scene on test-build]** [#97](https://github.com/pipspcrepair-ops/GalHack/issues/97)
5. **Split VehicleGroundTest**: BikeCrashTest (on a pad it levels, fixed ticks), BikeWaterTest (a shore from a whole-map search), VesselOverlapTest. 4 rows go. **[1 Dec status: OPEN · T0.7 · VehicleGroundTest not split; 6 rows remain]** [#88](https://github.com/pipspcrepair-ops/GalHack/issues/88)
6. **Split StartTest** into WakeTest (timed in ticks) and LoadQuietTest (no player; two real rows stay). Split ClimateTest into SwimTest, ShutRoomTest, StormHarmTest and LavaTest, each making or map-finding its water, room or shore. About 6 rows go. **[1 Dec status: OPEN · T0.7 · StartTest and ClimateTest not split; 3 and 8 rows remain]** [#90](https://github.com/pipspcrepair-ops/GalHack/issues/90)
7. **Fix the zero-tolerance sweeps** (PoiLooksTest, PoiShapesTest, PoiThousandsTest, OccupantTest, SurfaceTest's random-world checks). Each check runs a fixed number of rolls with a stated tolerance and prints family, seed and spot for every miss, with a --replay that rebuilds just that one. Split SurfaceTest by its partial files so each fits the cap. A failure then reads as "this place on this seed", the same every time. About 15 rows go; the real ones stay, and become replayable. **[1 Dec status: PARTLY · T0.7 · OccupantTest crawler check made exact (2ed3454d); Poi sweeps unchanged (PoiLooksTest 8, PoiShapesTest 5 rows)]** [#94](https://github.com/pipspcrepair-ops/GalHack/issues/94)
8. **Take frame budgets out of the pool**: CombatTest's firefights, PlaceTest's build cost, MoonTest's flight, BestiaryTest's pose cost and PoiCostsTest's average go to .quiet scenes or the frame check. Set CombatTest's shooter in line of sight directly. About 9 rows go. **[1 Dec status: OPEN · T0.7 · CombatTest 7, PoiCostsTest 3 rows; budgets still in shared runs]** [#111](https://github.com/pipspcrepair-ops/GalHack/issues/111)
9. **Stale fixtures and pins**: rebuild building PlayTest's Lancer on 1 m cells; ArrangeTest checks rules on fresh seeds; delete WorkshopProbe (or refresh its ids); unpin GenTest's seed 7. 16 rows go. **[1 Dec status: PARTLY · T0.7 · WorkshopProbe deleted (455898ed); PlayTest 2, ArrangeTest 4 rows; GenTest seed 7 row remains]** [#110](https://github.com/pipspcrepair-ops/GalHack/issues/110)
10. **Prints and vacuous checks**: replace print-and-leave exits with direct set-up or Wanted (FallTest 13, ScavTest 6, CrowdTest 5, VehicleGroundTest 3, WindTest 2, and one each in ClimateTest, CombatTest, LooseTest, MoonTest, OrbitTest, StartleTest and VortexTest). Remove Check(true) in ViewTest (3), PoiTest's walks and building DamageTest, and IncidentalTest's four ORs. Flip SleeperToolTest's coreless-hulk check when B-B8 is fixed. No rows, but green starts to mean the checks ran. **[1 Dec status: OPEN · T0.7 · FallTest still has 5 "not tried here" exits]** [#107](https://github.com/pipspcrepair-ops/GalHack/issues/107)
11. **Skies**: delete the four sandbox SkySeamTests (building, physics-sandbox, encounters, wildlife). Add one in the slice for the sky the player sees from the ground and in orbit; none of the seven checks the slice's own sky today. **[1 Dec status: PARTLY · T0.7 · Four sandbox SkySeamTests deleted (99dd173f); no slice sky test added]** [#114](https://github.com/pipspcrepair-ops/GalHack/issues/114)

## Done
- 30 Nov: rewrite 1 (the 28 dead Interiors rows under CrowdTest, test-build 1ee7ac67). Deleted with the owner's OK: the building, encounters, physics-sandbox and wildlife SkySeamTests, WorkshopProbe and its 9 rows, OwnSweep (test-build 455898ed). SliceTest goes in rewrite 3, once its unique checks have moved.
- 1 Dec: rewrite 2, the PlaceTest split (test-build b582d8f0). Five scenes, each seating a place and putting the sleeper where its check begins: PlaceWalkInTest (22 checks), PlaceLootTest (9), PlacePeopleTest (36), CreatureShotTest (14), PlaceBuildCostTest (7), every check shown red by a planted break. Not carried over: the 645 m walk, the bunker exit and locker and Overland (the chain, by design); the busy-minute overlap (CrowdTest covers it); guards taking aim before they fire (vacuous with 0 shots; CombatTest covers it); the --survey, --dump and --find-town dev modes.
