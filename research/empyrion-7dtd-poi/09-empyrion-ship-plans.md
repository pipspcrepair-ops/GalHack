# 09 Empyrion ship plans (reference only, nothing copied)

Source: Empyrion Content/Prefabs/*.epb and Content/Configuration/BlocksConfig.ecf, read-only. Reader: epb.py, driver run.py.

## .epb layout learned (version 28/29 files)
- Header (little endian): magic 45 52 94 78, u32 version (28/29 seen), u8 class (2=Base, 4=SV, 8=CV, 16=HV), u32 width, height, depth (blocks). Rest of header (about 560-1280 bytes: creator, counts, block-type table, device groups) not decoded. Community spec for older v15-18: https://empyriononline.com/goto/post?id=137776 (also EmpyrionStuff wiki on GitHub, ApanLoon).
- Body is a zip whose first entry "0" is found by scanning for 03 04 (PK sometimes missing, so try d[i-2:] and d[i:]).
- Grid data: u32 bitfield length (= ceil(w*h*d/8)), bitfield (bit set = occupied; cell index = x + w*(y + h*z)), then one u32 per set bit: low 11 bits = block Id (matches BlocksConfig `Block Id:`), upper bits rotation/variant (not decoded). Further bitfields (damage, colour, texture, symbols) and key/value maps follow, unread.
- Multi-block devices occupy only their origin cell bit.

## Blueprint counts (non-air cells; seats = Cockpit/PassengerSeat; doors = Door*/TrapDoor; containers by name)
| File | Class | Dims (blocks) | Blocks | Seats | Doors | Containers |
|---|---|---|---|---|---|---|
| SV_Moray | SV | 33x9x31 | 721 | 1 | 0 | 8 |
| SV_Talon | SV | 23x5x14 | 199 | 1 | 0 | 3 |
| SV_Player | SV | 3x1x3 | 9 | 0 | 0 | 0 |
| CV_Attenborough | CV | 31x18x69 | 10408 | 0* | 13 | 67 |
| CV_BlueBird | CV | 11x5x12 | 138 | 2 | 0 | 0 |
| CV_ArcExplorer | CV | 23x10x25 | 2070 | 2 | 8 | 7 |
| HV_Player | HV | 3x1x3 | 9 | 0 | 0 | 0 |
| HV_HKTRacer1 | HV | 3x3x7 | 43 | 1 | 0 | 2 |
| BA_ARCHabitat | Base | 47x13x47 | 3982 | 0 | 22 | 5 |
| BA_ARCFarm | Base | 47x9x21 | 3114 | 0 | 16 | 8 |
| BAJ_EmergencyShelter | POI | 11x8x14 | 243 | 0 | 0 | 0 |
| BAJ_AncientShelter01 | POI | 15x8x13 | 654 | 0 | 0 | 0 |

*Attenborough probably seats via another block name not in my name filter; counts are name-heuristic. HV_Player/SV_Player are 3x3 stubs.

## Sizes
- Block edge: large (CV, Base) vs small (SV, HV). BlocksConfig.ecf comments: BlockSizeScale 2 for SV/HV, 8 for CV/BA (ratio 4). Metres not stated there; the Empyrion wiki Blocks page (https://empyrion.fandom.com/wiki/Blocks) only says large/small. Values 2 m large and 0.5 m small are what GalHack's own design doc states (docs/DESIGN.md "Grids"), so treat as unconfirmed for Empyrion itself.
- Command seat: CockpitSV 3x3x3 small blocks, CockpitSV01 3x3x5; CockpitMS01 (CV/Base) 1x1x1 large; PassengerSeatSV 2x3x2 (or 2x2x2).
- Door: DoorInterior01SV 1x1x1 (small), DoorInterior01 1x1x1 (large).
- Typical SV interior height: not measured in budget (Moray is 9 layers tall in total); resume by reading a cross-section of SV_Moray.

## Images (local only: floorplan-refs/images/09-empyrion/, 8+ px per block, red seat, green door, yellow container, other colours by block id)
SV_Moray_y3, CV_Attenborough_y6/y9, HV_Player_y0, BA_ARCHabitat_y0/y6. Checked SV_Moray_y3 and CV_Attenborough_y9: symmetric, plausible hulls (orientation of axes not verified).

## GalHack comparison
- docs/DESIGN.md Grids: Large 2 m (bases, CV), Small 0.5 m (HV, SV).
- prototypes/boarding/src/Ship/ShipLayout.cs: Cell = 2 m, DeckHeight = 3.4 m.
- prototypes/boarding/src/Data/Tunables.cs: StandHeight 1.8 m; ScreenMount EyeHeight 1.62 m.

## Second pass (stats, footprints, scale)
Full table: data/09-empyrion-stats.csv (2,489 .epb read, 9 failed to parse and were skipped). Scripts: stats.py, interior.py. Counts are name-heuristic (doors incl. hatches/shutters in the CSV).

### Block edge and player height
- Small blocks (SV, HV) 0.5 m, large blocks (CV, Base) 2 m: BlocksConfig.ecf line 8 ("0.5m block" for SS vs "2m block" for MS/Base) and the wiki https://empyrion.fandom.com/wiki/Blocks . Confirmed.
- Player height: no value in any config (only jump/step height 0.2-0.5 m in EClassConfig.ecf). Fan threads give conflicting guesses (Steam discussions 355043117510657893, 133255603283470940). Estimate only: about 1.8 m.

### Hull dimensions per class, blocks (median, min-max); metres = blocks x edge
| Class | n | X | Y | Z | Blocks median |
|---|---|---|---|---|---|
| SV | 58 | 16.5 (3-97) = 8 m | 8 (1-43) = 4 m | 23 (3-97) = 11.5 m | 356 |
| HV | 20 | 8.5 (3-31) = 4 m | 5 (1-14) = 2.5 m | 12 (3-44) = 6 m | 138 |
| CV | 461 | 25 (3-137) = 50 m | 13 (1-63) = 26 m | 48 (3-178) = 96 m | 3,238 |
| Base | 1,785 | 26 (1-227) = 52 m | 14 (1-154) = 28 m | 25 (1-221) = 50 m | 1,969 |
| POI | 108 | 8 (1-82) | 4 (1-47) | 11 (1-96) | 96 |
Doors per ship (median / max): SV 0 / 17, HV 0 / 5, CV 8 / 94, Base 2 / 134, POI 0 / 14. Most small vessels have no door blocks at all; the cockpit is the only entry.

### Interior spans (5 SVs: BA_TOPWreckageSV, Derelict_SV-Tier3, ModelCheck-SV, SVJ_AureliaMK2Wreck, SVJ_KrielWraith)
Open runs between solid blocks, most common first: width 1 (windows, slots), then 3 (about 1.5 m corridor/room), 2, and 5-6 (cabins/holds). Height: 1, 3 (1.5 m), 2, 6 (3 m, hold). So a walkable SV passage is about 3 blocks wide and 3 tall (1.5 m x 1.5 m), cramped against a 1.8 m player; estimate, name-independent, includes small gaps.

### Device footprints (SizeInBlocks x,y,z, BlocksConfig.ecf; small = SV/HV 0.5 m, large = CV/Base 2 m)
| Block | x,y,z | Size class |
|---|---|---|
| CockpitSV / SV01-04 | 3,3,3 / 3,3,5 | small |
| CockpitSV_fighter | 4,3,5 | small |
| CockpitSV07 | 2,2,9 | small |
| CockpitOpenSV | 1,3,3 | small |
| PassengerSeatSV / SS_Cube | 2,3,2 / 2,2,2 | small |
| CockpitMS01 / MS02 | 1,1,1 / 2,1,1 | large |
| PassengerSeatMS | 1,1,1 | large |
| DoorSS01 / Slim | 3,3,1 / 2,3,1 | small |
| DoorInterior01SlimSV | 2,3,1 | small |
| DoorMS01, DoorInterior01, DoorBlocks | 1,1,1 | large |
| ShutterDoor2x2..5x5 | n,n,1 | both |
| HangarDoor5x3..14x7 | 5-14, 3-7, 1 | large |
| ContainerMS01 / ContainerPersonal | 1,1,1 | large |
| ScifiContainer1Small / Large | 2,1,1 | small / large |
| GeneratorSV / SVSmall | 1,2,1 / 1,1,1 | small |
| GeneratorMS / BA | 3,1,1 / 2,1,1 | large |
| ThrusterSVRoundNormal / Large | 1,2,1 / 1,3,1 | small |
| ThrusterMSRoundNormal 2x2 / 3x3 | 2,4,2 / 3,6,3 | large |
| ThrusterJetRound3x13x3 | 3,13,3 | small |
| RCSBlockSV / MS | 1,1,1 | small / large |
| ConstructorSV_Old | 1,1,3 | small |
| ConstructorMS / T1 | 1,1,2 / 2,2,2 | large |
| BunkBed, TribalBed | 1,1,1 | large |
| ConsoleMS01 / ConsoleLargeMS01 | 1,1,1 / 2,2,1 | large |
| LightMS01 | 1,1,1 | large |
| LandinggearSV / Short | 1,1,2 | small |
| LandingGearSVRetLargeDouble | 2,5,4 | small |
| LandinggearMSHeavy | 2,1,2 | large |
| TrapDoorAnim | 1,1,1 | large |
No ladder or cryo block carried SizeInBlocks (single cell). Note an SV cockpit is 1.5 m cube-ish; a CV seat is one 2 m cell.

### Extra deck plans (local only: floorplan-refs/images/09-empyrion/, red seat, green door, yellow container)
Derelict_HV-Tier4_y2, HV_Attack_SkaarOutrider_y3, OPV_TraderMedium_y12, OPV_GhostRider_y13, OPV_SM12YadenVessel_y12, OPV_ZiraxDreadnoughtA_y12 (capital); BA_PolarisHeadquarter_y0, BA_PolarisHeadquater_y0, BA_SerduHighCommand_y0, BA_AbyssalCommand_y0 (base).

### Largest POIs (class POI, 108 in CSV; blocks of 2 m for large-grid POIs, estimate)
By footprint (x*z):
| Name | Dims | Blocks |
|---|---|---|
| BAJ_CityDMG_A | 74x33x96 | 44319 |
| BAJ_CityDMG_B | 82x47x82 | 53149 |
| BAJ_DestroyedMiningTower | 27x29x38 | 2461 |
| BA_FarrColonyShelter | 27x6x29 | 1778 |
| BAJ_PharosRuinedRef | 27x15x26 | 4814 |
| BAJ_TemperateStarterTribalTowerRuin | 23x39x25 | 2431 |
| BAJ_TowerOfAkrura_Ruined | 23x39x25 | 2435 |
| BAJ_BaseASnow | 25x9x22 | 1366 |
| BAJ_OldOreStorageSnow | 25x13x19 | 2004 |
| BAJ_Junkyard | 22x5x21 | 707 |
| BAJ_OldOreMineSnow | 20x18x22 | 6386 |
| BAJ_UECFactoryBaseSnow | 17x15x25 | 1294 |
| BAJ_TalonTempleSnow | 16x13x25 | 892 |
| BAJ_Dropbase10Snow | 18x7x22 | 683 |
| BAJ_BrokenTanks | 17x8x22 | 854 |

By block count:
| Name | Dims | Blocks |
|---|---|---|
| BAJ_CityDMG_B | 82x47x82 | 53149 |
| BAJ_CityDMG_A | 74x33x96 | 44319 |
| BAJ_OldOreMineSnow | 20x18x22 | 6386 |
| BAJ_PharosRuinedRef | 27x15x26 | 4814 |
| BAJ_DestroyedMiningTower | 27x29x38 | 2461 |
| BAJ_TowerOfAkrura_Ruined | 23x39x25 | 2435 |
| BAJ_TemperateStarterTribalTowerRuin | 23x39x25 | 2431 |
| BAJ_TankStationSnow | 15x15x15 | 2289 |
| BAJ_OldOreStorageSnow | 25x13x19 | 2004 |
| BA_FarrColonyShelter | 27x6x29 | 1778 |
| BAJ_BaseASnow | 25x9x22 | 1366 |
| BAJ_UECFactoryBaseSnow | 17x15x25 | 1294 |
| BAJ_RuinedMineralDrill | 11x15x10 | 1118 |
| BAJ_TalonTempleSnow | 16x13x25 | 892 |
| BAJ_TemperateStarterTechRuins3 | 17x8x22 | 862 |

## Shapes and rotation (inspector, shapes.py + page.html)

Block word (u32): bits 0-10 block id; bits 11-15 rotation code (only 0..23 occur); bits 25-29 variant. Bits 16-24 and 30-31 are rarely set (unknown; colour and texture live elsewhere). The community layout comment `xxvvvvvu uuuuuuuu rrrrrbbb bbbbbbbb` was confirmed by histograms over the 60 biggest ships: variants are 0..10 on HullFull in SV_Moray, 0..31 on thin/extended hulls in CV_Attenborough.

Variant = index into the block's `ChildShapes` list in BlocksConfig.ecf (inherited through `Ref:`); a block without a list uses its `Model`. Shape names are only names: geometry is not in the configs (Unity bundles), so the page builds approximate parametric shapes from the names.

Rotation (verified on RampC, CubeHalf and Wall neighbour statistics over 1M blocks): code = 4*g + k. Group g sets where the model's up axis (+y) points: g0 +y, g1 -y, g2 +z, g3 -x, g4 -z, g5 +x. k (0..3) is the roll about that axis; the model's +z axis ends up at: g0 +z,+x,-z,-x; g1 +z,-x,-z,+x; g2 +y,-x,-y,+x; g3 +z,+y,-z,-y; g4 +y,+x,-y,-x; g5 +z,-y,-z,+y. The x image is the cross product y x z. Code 0 is identity. Not verified: handedness of x on mirror-asymmetric shapes (L walls, left/right variants).

Model frame used: ramps rise toward -z and open toward +z/+y; slabs fill y 0..0.5; thin walls sit on the +z face.

Shape names seen (share of 1M blocks in the 60 biggest ships): Cube 48%, RampA 5.4%, RampCMedium 4%, RampC 3.5%, CubeHalf 3.5%, RampADouble 2.6%, RampD 1.9%, CutCornerC 1.4%, CornerSmallC, CornerHalfB, SlicedCornerD, Wall, CornerHalfA3Medium, SlicedCornerA1, CutCornerB, RampBMedium, EdgeRound, CornerC, CutCornerE, Corridor*, Cylinder*, Wall*Sloped*, Stairs*. Families decoded by name rule: Cube/Half/Quarter, Ramp (+Double/Medium/Low/Half/Quarter), Corner A/B/C (+Half/Small/Medium/Low), CutCorner/SlicedCorner, EdgeRound, CornerRound/RoundCorner, Cylinder (thin/L/T), Cone, SphereHalf, PyramidA, Beam, Plate/Walkway, Wall (low/double/L/sloped), Stairs, Corridor*. Exact-ish: Cube, CubeHalf, RampA/C(+Medium/Low), Wall, WallLow, Cylinder, Cone, SphereHalf, PyramidA, Plate. Everything else is a guess of the right family. Device prefab models (@models/...) are drawn as cubes; unlisted names (Corridor pillars, Elevator, RoundedA...) are magenta cubes.

Result: SV_Moray 624 of 721 blocks decoded (6 unknown); CV_Attenborough 9838 of 10408 (49 unknown); about a third of the decoded ones are family approximations. 7 Days to Die shapes: not done (.tts rotation bits and the blocks.nim shape names remain to be decoded).


## Third pass: interiors per craft class and deck-slice plans (12 Nov 2026)

Scripts: interior2.py (metrics) and render_decks.py (renders). Results are summed up in grid-figures.md section 6; the numbers below are the source.

Method: per column, an air run with a block directly below and above is an interior cell, its height is the run length in blocks. Walkable = a run long enough for a 1.8 m person (3 blocks on the 0.5 m small grid, 1 on the 2 m large grid). Walkable runs are grouped per deck into components by flood fill (components of 8 blocks or more); width = largest square that fits. Samples: SV 40 (every blueprint with a door or seat and 150-40,000 blocks), HV 9, CV 70 and Base 70 chosen at random under the same filter (seed 7). Heights weighted by component area.

### Floor to ceiling (share of walkable area by headroom in blocks)
| Class | 1 | 2 | 3 | 4 | 5 | 6 | 7+ | Mode |
|---|---|---|---|---|---|---|---|---|
| SV (0.5 m) | - | - | 48% | 35% | 7% | 6% | 4% | 3 blocks = 1.5 m |
| HV (0.5 m) | - | - | 65% | - | 35% | - | - | 3 blocks = 1.5 m |
| CV (2 m) | 27% | 30% | 17% | 12% | 6% | 5% | 4% | 2 blocks = 4 m |
| Base (2 m) | 23% | 26% | 18% | 9% | 9% | 1% | 14% | 2 blocks = 4 m |

Capital vessels: 73% of walkable area has two or more large blocks (4 m or more) of headroom, 27% has one (2 m). Bases: 77% and 23%. Small vessels: 1.5 m in about half the area and 2 m in a third, so cramped for a 1.8 m person as built.

### Rooms and corridors (components of 8+ blocks)
| Class | Components | Corridor-like share | Corridor width median | Room width median | Area p10 / median / p90 (blocks) |
|---|---|---|---|---|---|
| SV | 55 | 96% (width up to 3 blocks) | 2 blocks (1 m) | 4.5 blocks (2.3 m) | 8 / 13 / 28 |
| HV | 5 | 100% | 2 blocks (1 m) | none | 12 / 17 / 35 |
| CV | 1,141 | 65% (width up to 2 blocks) | 2 blocks (4 m) | 3 blocks (6 m) | 8 / 14 / 50 |
| Base | 1,039 | 77% | 2 blocks (4 m) | 3 blocks (6 m) | 8 / 14 / 44 |

Under the 1 m count rule (blocks as 1 m cells) Empyrion small-vessel interiors become 3-4 cells high and capital ones 1-2 cells high, so capital interiors must be authored in metres, not converted by count.

### Deck-slice plans (local only: floorplan-refs/images/09-empyrion/, 34 files, `<blueprint>_deck_y<level>.png`)
One deck per blueprint: the floor level with the most walkable cells. Colour by block id, red seat/cockpit, green door, yellow container, dim blue-grey interior air, bar = 10 m.
- SV (10): SVJ_SavoirWreck_deck_y19, SVJ_M-Calibur_deck_y2, SVJ_RevolutionFrontWreck_deck_y19, UCH Diplomat_deck_y3, SVJ_RevolutionBackWreck_deck_y7, SV_DestroyedTransport_deck_y3, SVJ_KrielWraith_deck_y2, SVJ_WreckedScythe_deck_y10, BA_TOPWreckageSV_deck_y2, SV_DestroyedSV-C_deck_y1
- HV (4): Santas Express_deck_y3, HV_ContainerTest_deck_y3, UCH Raider Technical_deck_y1, HVsm_NomadTransport_deck_y2
- CV (10): OPV_RAVSuperfreighter_deck_y11, CV_Talos-Cruiser-MKII_deck_y8, OPV_SM12YadenVessel_deck_y10, OPV_RAVLupusProelium_deck_y2, OPV_Ragnarok_deck_y8, OPV_ARCKuiXing_deck_y2, CVJ_Soul-Crusher_deck_y4, OPV_Zeus_deck_y4, OPV_UCHLightCarrier_deck_y5, OPV_RAVSkollDestroyer_deck_y4
- Base (10): BAO_DerpacsStation_deck_y13, BAO_UCHFactory_deck_y44, BA_AbyssalDronebase_deck_y1, BAO_UCHGasRefinery_deck_y50, BA_TribalBurialChamberV3_deck_y7, BA_PolarisMiningStation_deck_y1, BAO_WarlordEagleClaw_deck_y8, BA_TransportationStationPlayer_deck_y2, BAO_GhystOrbitalPrison_deck_y23, Pyramid-Instance_deck_y2

Checked visually: OPV_Zeus_deck_y4 and SV_DestroyedTransport_deck_y3 show plausible symmetric decks (corridors, bays, doors, seats at the bow). Axis orientation (which end is the bow) is still not verified.

### Device footprints added to the table above (BlocksConfig.ecf, blocks as 1 m cells under the grid plan)
CockpitOpen2SV 1x2x3 (open chair and console, the smallest that seats a person), PassengerSeat2SV 1x3x2, CockpitSV05 3x2x4, CockpitSV01 3x3x5, CockpitMS01 1x1x1 (2 m block, 1 m cube after the count rule: too small), ShutterDoor1x2 / 2x2 / 5x5 and HangarDoor5x3 to 14x7 (capital), ForcefieldEmitter1x1 to 7x12 (field size, one block), WarpDrive 3x2x5 (all three), ThrusterMSRoundNormal2x2 2x4x2 and 3x3 3x6x3, ShieldGenerator 3x3x3 (capital) and 2x1x3 (small), AutoMiningDevice 3x6x3, TurretGVDrill / TurretMSDrill 3x1x3, SolarPanelBlocks 5x1x3 and SolarPanelSmallBlocks 3x1x2, GeneratorMST2 6x2x2.
