# POI kinds: the redo and the new kinds (F10)

*Draft, 12 Dec 2026, for Planning to place and the owner to review. Design only: it changes no code or data. Second pass, against the reference folders and online sources (owner, 12 Dec: "Please refer to the ref and references folder for guidance or styles, too"). The owner's answers on tall structures and colossal machines are folded in. No questions are open.*

F10 (owner, 26 Nov): "a large round of new place kinds and more variety within each", built by rule from parts that exist, each switching its world-layer values back on. The 1 Dec sweep widened it to redoing today's place types, airport first.

**Where the references are** (all on the docs branch, reference only; nothing is copied; CC sources are credited where used):
- `floorplan-refs/`: digests 01 (civic), 02 (housing and commerce), 03 (industry and transport), 04 (sealed, ships, other eras), 06 (fuel), 07 (ports), and 12 (the layout digest: 33 building types read from 7 Days to Die and Empyrion blocks).
- `reference-photos/`: by prefix (industry, military, rail, settle, ruins, wreck, house, bridge, city, streets, highway, interior), the airports and spaceports folders, palette-70s-scifi, and art-stalenhag-01 to 33 (mood only).
- `research/`: cdda-mapgen.md and culture.md.
- `place-patterns.md`: 1.2 and 1.3 (7 Days to Die and Empyrion), 1.7 (Cataclysm), 4.1 and 4.2 (placement).
- `ship-forms/`, `signs/`, `empyrion-refs/`.

## Rules every kind follows

All are settled; none is decided here.

- **A type, not a plan** (owner, 14 Nov: "making procgenned POIs based on the POI type"). Each kind is one `type` record in `data/place-types.txt`. It says what the kind has, each part's real size range and how the parts relate, never positions. The one site planner lays it out fresh from each spawn's seed: buildings first, then roads door to door, then yard things on free ground (DESIGN.md 5, "Roads inside a site"). An old plan in `sites.txt` is deleted once its type passes place-patterns.md 7 (R1 to R7).
- **One scale rule** (owner, 14 Nov: "a 500m runway is fine"; DESIGN.md 5, "Rules, not templates"). Distances between a site's parts keep their real proportions, scaled to our worlds.
  - A site under about 300 m real keeps real size. A bigger one shrinks its spread to fit 300 to 600 m, as the airport went from 2 km to 500 m.
  - What a body or a craft uses stays true size: rooms, doors, stairs, ceilings, runways, pads and hall doors.
  - **Tall structures keep real height, up to about 200 m** (owner, 12 Dec, "1A"). This covers turbines, cooling towers, stacks, masts and headframes.
- **Rooms** follow place-patterns.md 1 (P1 to P8, G1 to G22) by tech level (T1, T2). Halls, concourses and lobbies get 5 to 6 m clear (owner, 12 Nov; #385). That needs a per-storey height in the architect, and comes first: `Building.Pitch` is fixed at 4 m today.
- **Furnished from T7.40's living list** by the room table below, at P7's density, in the maker's style.
- **Encounters** per room (E1 to E9).
  - No locks: guards and depth protect a core (owner, 9 and 13 Nov).
  - Only real enemies; ambushing behaviour is fine (owner, 9 Dec).
  - False walls and ceilings hide caches, one place in ten, never ambushes (owner, 3 Dec).
- **Emitters clear of foot traffic** (owner, 12 Dec; T7.42): thrusters, generators, warp drives and fold drives give off radiation while they are on, stronger and further with their size. "When we have radiation coming for those components, the POI should be aware so it knows that the procgen musn't place radiation emitting components in foot traffic areas." Every emitter sits in its own plant room, bay or on an outer face, and its reach is kept clear of foot-traffic cells: corridors, rooms people use, stairs and doors. A power station's turbine and generator halls, a base's generator house and a launch site's engines all keep that reach off the walkways; T7.42's layout check covers every kind.
- **No text anywhere:** signs come from the approved set, and boards and screens show pictograms (owner, 7 and 26 Nov).
- **Styles change the form** (owner, 16 Nov). A kind's look by tech, maker and culture is its own body plan. Greyed forms sheets go to the owner before any dressing.
- **Sealed form** follows sealed-places-spec.md: the same program, built from the sealed kit where the old air was unbreathable. Who lives on a world whose air went bad is rolled per world (owner, 12 Dec).
- **States and mixed occupancy** as DESIGN.md 5: active, abandoned, Husk-infested or ruined, and two groups linked by a relation.

## Lessons from Empyrion, 7 Days to Die and Cataclysm

Each is taken from the measurements and studies already on the docs branch. Each becomes a rule every kind below follows.

1. **The three games land on the same rooms.** Median room 23 to 24 m², range 8 to about 125 m², with one hall over 100 m² in shops, schools and offices. Rooms are near-square: the long side is 1.3 to 1.7 times the short. *(place-patterns.md 1.7)* This keeps P2 as it is.
2. **Every kind comes in two or three tiers, not one size.**
   - 7 Days to Die puts places on 25, 42, 60 and 100 m lots, with the building covering 15 to 60% of the lot.
   - Empyrion's tiers are outpost, works and compound.
   - *(layout digest 12, every type's Size block)* Each kind below rolls a tier first, then its sizes within the tier.
3. **The share below ground follows the kind:** houses 24%, military 45 to 63%, labs 73%, mines 85%. *(place-patterns.md 1.7)* Each kind's row says its share.
4. **One landmark vertical.** Five of six Empyrion mines and refineries carry one spire, shaft tower or silo of 24 to 32 m holding under 10% of the volume. An outpost's height is 0.4 to 0.6 times its long side. *(layout digest 12, mine/refinery and outpost)* Every industrial and utility kind gets one landmark vertical, real height under the 200 m rule.
5. **Program first.** Cataclysm's random mansions filled up with dining halls because nothing said which rooms a building needs. *(cdda-mapgen.md 8)* Every kind has a program: its required rooms, their counts, and which rooms must and must never touch. The adjacency lists come from floor-plan digest 01 (police: cells and evidence never touch the lobby).
6. **Complexes grow from typed sockets in phases, then cap every open end,** and a soak test grows each one thousands of times. *(cdda-mapgen.md 4, mutable specials)* This applies to mines, bunkers, labs, prisons and machine interiors.
7. **Fix the vertical cores for the whole stack, then lay out each storey on its own.** *(cdda-mapgen.md 4)*
8. **Roll a choice once per scope** (site, stack, room) so matching pieces agree: a fence type picks its gate. *(cdda-mapgen.md 5, parameters)*
9. **Decay is one state per site, not per storey.** It covers age, violence, fire, flood, overgrowth, looting and occupation. Collapse runs top-down, stairs survive, and every site is flood-filled after decay so it can still be walked. *(cdda-mapgen.md 6 and its pitfalls)*
10. **Rare things come from a deck, not independent rolls,** and not every family appears on every world: emptiness is part of the mood. *(cdda-mapgen.md 4 and 8)*
11. **Constraints are data.** Each kind lists:
    - the terrain it needs (a dock needs shore and water);
    - its distance bands to towns and roads;
    - a minimum and maximum per world.

    Empyrion's planets list place groups in priority order with count ranges. *(cdda-mapgen.md 4; place-patterns.md 4.2)*
12. **Spacing.** In 7 Days to Die the median nearest place is 53 to 61 m in towns and about 140 m in the wild. *(place-patterns.md 4.1)*
13. **Vehicles tell a story:** evacuation queues facing away from danger, pile-ups at bridges, strays out of fuel on rural roads. *(cdda-mapgen.md 6)* Each kind's yard and approach roads get the vehicles its fall implies.
14. **What players complain about is "the same dozen" places everywhere.** *(DESIGN.md 5, "Lessons from community-built content")* So R5 (Fresh) applies to every kind.
15. **Left out:** the references' scripted drop-through ambushes (owner, 3 Dec).

## 1. Where the redo stands (test-build 5b60a772)

- **Redone as types (5):** airport, airstrip and the three spaceport sizes (`PlaceTypes.Airport.cs`, `PlaceTypes.Ports.cs`; 668a6547, 68fc055a, 0c3d7206).
- **Still fixed plans:** 101 site plans in `sites.txt`, beside 80 families in five family files.
- **Too little variety per spawn**, owner-listed in playtest-list.md, "PLACE VARIETY AND OLD PARTS"; the abandoned mine is the worst. Two spawns of a family can come out alike (T7.6, #753).
- **About 300 layer values are off,** and 126 place families are named only in `later` fields (`world-layers.txt`).

## 2. The redo of existing kinds, in order

**Order:**
1. the airport's leftovers;
2. the commonest and worst kind, mines;
3. the owner's trade ask, pads at survivor towns;
4. the rest by how far undersized each kind is today (playtest-list.md 501's table).

Faction sites and wrecks come last: their forms wait on F13 (owner, 1 Dec, hulks wait on the ship redesign).

"Real" is the reference size; "ours" is after the scale rule. Heights are real, capped at 200 m.

| # | Kind (old plans it replaces) | Tiers: real → ours | Parts and program | Below | Sealed form |
|---|---|---|---|---|---|
| 1 | **Airport, airstrip, spaceports** (done) | runway 2.5 to 3.5 km → 400 to 600 m; airstrip 600 to 900 m real → 300 to 450 m | Still to do: wrecked aircraft on fallen worlds' aprons (#388); a 12 m check-in hall and a 25 to 35 m wide pier with gates on both sides; a tower cab at 30 to 90 m; terminal rooms from the room table | 6 m bag basement | No airport where there was no air (wings need it): its pads and terminal become a spaceport. Terminal sealed by S1 to S3 |
| 1b | **Launch site** (launch_site and its 4 variants) | pads 60 to 150 m across, real 0.3 to 2.6 km apart → at least 150 m apart on a 300 to 600 m site | One type, port class A to E as part counts. Pads with flame trenches 15 m wide, a tower of 100 m or more, a high bay up to 160 m (A only), propellant tanks, a control block. At least 150 m clear from any pad to any building (playtest-list.md 538) | control only | Pads open; control buried under a head-house (S5) |
| 2 | **Mine** (old_mine, abandoned_mine; faction_minehead after F13) | outpost 25 to 40 m, works 50 to 90 m, compound 80 to 170 m (Empyrion); real surface 200 to 500 m → up to 300 m | **Surface:** headframe 20 to 80 m over a 5 to 10 m shaft, or an adit into a slope; hoist house, ore bin, crusher, change house and lamp room, a fan house on the return shaft, spoil heaps, a tailings pond. **Below:** levels 30 to 60 m apart real → 12 to 20 m ours, 2 to 6 of them. Each level has a station by the shaft (10 × 8 × 6 m), a main drift (3.5 m rail or 5 m truck), crosscuts at about 30 m, stopes, an ore pass, and a sump with pumps on the lowest level. A coal seam is room and pillar: rooms 6 to 7 m wide, pillars 12 to 25 m square. Second way out: a raise or the old shaft 100 to 300 m away | 85% | Same below ground; the surface becomes a head-house and a sealed plant (S5) |
| 3 | **Survivor hamlet and town** (survivor_hamlet, survivor_town) | hamlet: Empyrion settlement 85 to 100 m, 7 to 14 buildings; town: 150 to 400 m (real 300 to 800 m) | A fence or wall ring with watchtowers; gates; a market square of 40 × 60 to 80 × 120 m with 3 × 3 m stalls in rows and 3 m aisles; shanties and workshops from salvage; a water source; gathering points (section 4). **A landing pad of 30 m or more by the market** so a trader can set down (owner, 10 Nov; #378). Buildings cover 30 to 40% of the ground | 20% (cellars) | Rolled per world (F2): a sealed cluster round a plaza dome, masked people in the open ruin, or nobody |
| 4 | **Military base** (military_base, frontier_base, warning_post, command_bunker, missile_silo, bunker_deep, below_command, below_silo) | outpost 800 to 1,100 m², bunker 1,800 to 2,500 m², base 10,000 m² or more and walled (Empyrion); real 1 to 3 km → 300 to 500 m | Gate and guardhouse, HQ inside the gate, barracks of 3 to 4 floors (2-person rooms 18 to 28 m²) round a 60 × 100 m parade ground, dining, gym and medical within 300 m. Motor pool and hangars on the service side; armoury fenced apart; ammunition at the far edge; fuel on the edge; range outside. **Bunker:** blast door, a dog-leg tunnel, decon 3 × 4 m, a gas lock 2 × 2 m, then the filtered zone, with an escape shaft as the second way out. **Silo:** the bunker program beside a 10 to 15 m shaft. Plans are symmetric across the entry axis | 45 to 63% | Above ground shrinks to blockhouses, hangars and a head-house; the rest buried |
| 4b | **Air defence** (sam_site, sky_railgun) | SAM 200 to 400 m real; the railgun is ours | Launchers ring the radar (radomes 10 to 20 m) round a command bunker. The railgun is a 100 to 300 m barrel on a turntable over its plant (the 200 m cap is on height, not barrel length) | bunker | As built: unmanned guns stand in the open |
| 5 | **Power** (coal_plant, nuclear_plant, fusion_plant, substation, wind_farm, solar_farm) | real 0.5 to 5 km → 250 to 600 m; substation real, 80 to 150 m | **Coal**, in parallel strips: coal yard, boiler house 60 to 100 m tall, stack to 200 m, turbine hall 30 to 45 m wide × 100 to 250 m long × 25 to 35 m tall, transformers, switchyard; cooling towers 100 to 170 m tall, 80 to 120 m at the base, set 1.5 bases apart. **Nuclear:** containment 40 to 45 m across × 60 to 75 m with a dome, its turbine hall's axis pointing away, 2 to 4 units in a row sharing one switchyard. **Fusion:** a ring hall 40 to 80 m. **Wind:** turbines at real size (hub about 100 m, rotor 120 to 135 m, tip under 200 m). 4 to 9 of them, 2.5 to 4 rotors apart (real 3.5 to 10), so a farm spans 0.6 to 1.5 km. It is the one kind past 600 m, because shrinking its spacing would make true-size rotors clash. **Solar:** rows 4 m wide, 8 to 10 m apart, with inverter huts | 5% | Solar, fusion and nuclear sealed by S1; wind only with air; coal only where it burned (old air) |
| 6 | **Water and sewage** (water_works, water_works_block, sewage_works, works_sewage_low/mid/high) | village, town, city tiers; 200 to 600 m real → real | **Water**, in order: intake, screen, mix, flocculation, round clarifiers 15 to 45 m, filter cells 5 × 10 m in two rows round a 3 m pipe gallery, clearwell, pumps, water tower. **Sewage**, in order: pump station, headworks, primary clarifiers 20 to 40 m, aeration lanes, secondary clarifiers 25 to 50 m, outfall. Its sludge goes to digesters 15 to 30 m across and 10 to 20 m tall, with a gas holder and flare. A 5 to 6 m ring road. Joined to its town's sewers (F66) and serving a town (#756) | galleries | Basins under domes or buried; the plant sealed |
| 7 | **Heavy industry** (refinery, steelworks, factory_low/mid/high, complex_mid/high, works_complex, grain_elevator) | workshop 400 m², works 5,000 to 20,000 m², heavy 50,000 m² or more; real 1 to 3 km → 300 to 600 m | **Factory:** gate and weighbridge, offices and canteen on the street, then receiving dock, bays 12 to 24 m wide and 8 to 12 m clear (crane bays 15 to 20 m), shipping dock, utility house; truck court 25 to 35 m. **Refinery:** columns 40 to 60 m, sphere tanks, a tank farm in bunds, pipe racks, a flare. **Steelworks:** blast furnace 60 to 90 m, casting sheds 150 to 300 m. **Grain elevator:** 4 to 12 bins 8 to 25 m across, 2.5 to 4 times as tall, a headhouse to 55 m, a rail spur along one side | 5% | Halls sealed by S1, tanks open; the heaviest walls (S1 poisonous) |
| 8 | **Farms** (farm_low/mid, farm_homestead, farm_hill, farm_bottom, estate_farm ×3, agri_complex, freeholder_farm, old_farm) | smallholding, family farm, model farm; plot 60 × 60 m, buildings 10 to 30% of it | **Loose courtyard** (the commonest), **regular U/L/E**, **linear** (house and byre in line) or **dispersed**. House faces the lane, yard behind. Barn 5 to 6 × 12 to 25 m, sheds 5 to 6 m deep round a 15 to 25 m yard. Modern: portal sheds 15 to 30 × 30 to 60 m and silos 5 to 8 m across, 15 to 30 m tall. Fields laid as surface like roads, in strips or blocks by tech. **Agri complex:** Empyrion hydroponics compounds 46 to 80 × 62 to 96 m, 3 to 6 structures | 10% | Greenhouse domes (section 3, family 7) and buried grow-rooms |
| 9 | **Rail yard and docks** (rail_yard, docks) | yard 1 to 2 km real → 400 to 700 m; quay 0.5 to 2 km real → 300 to 500 m | **Yard:** sidings at true 4.5 m centres fanning from a throat, an engine shed, a turntable, a signal box, wagons. **Docks:** general berth 150 to 250 m, sheds 100 × 40 m, cranes on a 30 m gauge, container stacks in blocks; a shipyard slipway 150 to 300 m with cranes 60 to 90 m tall | none | Rail buried as F66's transit; docks only with water |
| 10 | **City lots** (city_tower/midrise/terrace/works/civic/house/station/police/fire/school/university, hospital_block, market_hall, prison_site) | lots of 25, 42, 60 and 100 m (7 Days to Die) | One lot rule per program:<br>**Police:** small 250 to 400 m², medium 800 to 1,500 m², HQ 4,000 m²; lobby, desk, interview; offices, briefing, lockers, armoury; evidence; booking, cells 2.4 × 2.8 m, sally port and garage. Never cells or evidence by the lobby (playtest-list.md 478).<br>**Fire:** 2 to 6 bays 5 × 18 m (28 m drive-through), a 15 m apron, bunks, day room, kitchen, a 12 to 15 m hose tower.<br>**School:** rural 350 to 600 m², town 1,100 to 1,500 m², secondary 7,000 to 9,000 m² round a court; classrooms 55 to 62 m², hall, kitchen, playground; the range is the playtest ask.<br>**Hospital:** clinic 300 to 800 m², district 30 to 100 beds, city podium and ward tower; the emergency department touches imaging and theatres; the morgue at the back.<br>**Prison:** units of 48 to 64 cells in 2 tiers round a dayroom off a central spine; a wall round 75 to 95 m with an 8 to 15 m clear strip; corner towers.<br>**Tower:** follows floorplan-refs 12-layout-digest.md "skyscraper", rules 1 to 17, and 02-housing-commerce.md 1 (office tower): perimeter units and corner suites off a 2 to 3 m ring corridor round the core, open-plan floors every 3 to 6 storeys, a lobby with reception, the stair cut every 3 to 5 floors so the climb crosses the floor, a roof machine room, loot rising with height. Today's tower is level after level round a central stair with no distinct rooms (owner, 14 Dec) | house 24%, others 5% | Each block's lots become a sealed cluster (sealed-places-spec.md 3) |
| 11 | **Settlements and camps** (caravan_camp, road_camp, evacuation_camp, landing_clearing, scrap_fort, scrappy_port) | 50 to 200 m real → real | **Relief camp:** shelters 2 m apart, a firebreak every 300 m, a tap every 250 people, latrines 50 m from water, clinic and market central. **Evacuation hall:** cots in rows, a desk at the door. **Caravan stop:** a square court of 20 to 50 m with one gate, cells round it, water in the middle. **Scrap fort:** a ring of wrecks. **Scrappy port:** a pad field | none | Camps only with air; otherwise a crashed lander or a buried shelter |
| 12 | **Roadside** (fuel_stop, fuel_depot, fuel_waystone, inn_coach, inn_cart, fuel_truck, shop_corner/row/hall, shed_*, home_house) | lots 42 to 60 m | Forecourt 25 to 40 × 20 to 30 m, canopy 4.5 to 5.5 m clear, islands 1.1 × 4 to 5 m, tanks under the forecourt, a kiosk of 20 to 40 m² or a shop of 150 to 300 m² at least 6 m behind the canopy line. Inns round a yard; shops fold into commerce (section 3, family 2). Houses by era from floor-plan digest 02: cottage, terrace, villa, bungalow, suburban | house 24% | Sealed kiosks along buried roads (F66) |
| 13 | **Research and below** (research_site, biolab_site, ice_outpost, research_base, cryo_vault, deep_bunker, below_cryo, below_ice, below_hive, below_library) | Empyrion dark sites 26 m to 120 × 70 m | Lab modules 3.3 × 7 to 9 m along a 1.8 m corridor, a service corridor behind, a gowning lock and air shower before clean bays. Cataclysm-style tiers stacked down the levels: a surface security block, residential, cargo and research tiers, the core at the bottom. **Ice outpost:** a Halley-style line of 24 × 7 m modules on legs, or a Concordia-style twin tower | 73% | Already lock-built; buried (S5) |
| 14 | **Faction sites and wrecks** (vharn_*, kessari_*, meridian_*, exchange_*, faction_*, hulk_*, crashed_freighter) | DESIGN.md 5: bases 40 to 110 m, derelicts 60 to 150 m (some 270 m) | Each faction's ground places in its station body plan (ship-forms.md: Meridian slab, Exchange pod ring, Kessari lattice, Vharn segments, Freeholder clamped modules, Reaver scrap), with programs from DESIGN.md 5's "working sites, not forts" | by program | After F13's forms gate |
| 15 | **Alien and Precursor** (alien_hive_ruin, alien_library, alien_cathedral, precursor_vault) | Empyrion temples 30 to 46 m and 60 to 74 m, 0.4 to 0.75 times as tall as long | Compact and tall, few doors, hatches down; a porch or gate wing 8 to 14 m deep on the axis. Alien plans are radial round a void: chambers 3 to 6 m apart joined by 1.5 to 2 m tunnels, shafts every 20 to 30 m (floor-plan digest 02). The vault is a beacon trail's end where the seed puts one | 50% | Their own: Precursor works ignore air |

**References by row:**
1. Floor-plan digest 03 section 8 and its airfield rules; `reference-photos/airports`, airport-*, military-airbase-*, wreck-plane-*.
2. (1b) Floor-plan digest 03 section 8 (spaceport, LC-39); `reference-photos/spaceports`, military-launch-*.
3. (2) Floor-plan digest 03 section 9; layout digest 12, Empyrion mine/refinery; place-patterns.md 1.7 (Cataclysm mines); industry-mine-*, industry-quarry-*, industry-coal-*.
4. (3) Layout digest 12, Empyrion city/colony; floor-plan digest 01 addendum A (town square); settle-shanty-*, settle-market-*, settle-watchtower-*.
5. (4) Floor-plan digest 01 section 9; floor-plan digest 04 section 4 (bunkers); layout digest 12 (7 Days to Die military camp, Empyrion military); military-* (FOB, gate, radome, bunker, quonset).
6. (4b) military-radome-*, military-launch-pad-*.
7. (5) Floor-plan digest 03 section 4; DOE land-based wind data (energy.gov, "Wind turbines: bigger, better"); industry-cooling-towers-*, industry-power-station-derelict-shell.
8. (6) Floor-plan digest 03 sections 5, 6 and 6b; layout digest 12, utility works.
9. (7) Floor-plan digest 03 sections 1 to 3; layout digest 12, factory (both games); industry-refinery-*, industry-hall-*.
10. (8) Floor-plan digest 02 section 5; layout digest 12, farm and Empyrion hydroponics; settle-farm-indoor-*.
11. (9) Floor-plan digests 03 section 7 and 07; rail-yard-*, rail-depot-*, industry-port-*.
12. (10) Floor-plan digest 01 sections 1 to 6 (UFC, WBDG, DfE BB103, NHS HBN, NIC guides; public domain or OGL); layout digest 12 (police via 7 Days to Die fire/ranger, school, hospital, prison, skyscraper, office); place-patterns.md 1.7 (Cataclysm police has 78 rooms).
13. (11) Floor-plan digest 01 addendum B (Sphere and UNHCR camp standards); floor-plan digest 02, castles (caravanserai); settle-camp-*, settle-evac-*.
14. (12) Floor-plan digests 06 and 02 sections 3 and 12; layout digest 12, gas station and house; house-* sheets.
15. (13) Floor-plan digests 03 section 10 and 04 sections 1 and 2; layout digest 12, Empyrion dark site/lab; cdda-mapgen.md 4 (stacked labs).
16. (14) ship-forms/ and ship-forms.md; layout digest 12, Empyrion outpost and trade station.
17. (15) Layout digest 12, Empyrion temple/shrine and ruin; DESIGN.md 5, Precursor ruins.

### Rooms and what furnishes them (T7.40)

One table for every kind. A room recipe is its living pieces plus its place props (deco sets kept outside T7.40).

| Room (rooms.txt and new) | T7.40 pieces (at least) | Place props |
|---|---|---|
| quarters, dormitory, barracks | a bed or stacked beds per occupant (bunker bunks three high); a locker or chest per bed | |
| washroom | toilet, basin; shower in crew and barracks blocks | |
| galley, kitchen, farm-kitchen | counter run with sink and hob or replicator; refrigeration | |
| mess, dining, food court* | tables in sizes; seats or benches, a place each | trays, dispensers |
| office, archive, security, guardroom | desk-style table, swivel seat, cabinet (filing) | screens |
| control, command, monitor | consoles in a run; seats | map table |
| ward, nurses, theatre, quarantine | medical beds, medical stand, curtain | healing booth device |
| cell, cellblock, solitary | wall-hung bed, steel toilet, basin | bars (thin parts) |
| classroom*, reading room* | tables in rows, seats | boards with no text |
| sales floor*, shop, market-hall | shelf runs as aisles (2.1 m apart in a supermarket), counter (checkout) | crates, produce |
| bar*, café* | counter (bar style, 1.1 m high), bar stools, tables | back bar shelf |
| chapel, shrine* | benches (pew, rows 0.85 m apart), table (altar style) | candles |
| workshop, parts-store, storage | counter (workbench), shelf, locker | racks, crates |
| lobby, waiting* | benches, planters, bin | kiosk |
| bay* (fire, motor pool, workshop) | locker (gear), counter (workbench) | vehicles, hose racks |

*New room kinds this spec adds to `rooms.txt`.

## 3. New kinds, ranked by what they add to the journey

Each family is one rule that serves several of the 126 missing place families named in `world-layers.txt`'s `later` fields. "Turns on" counts the distinct layer values whose dead references the family brings back; a value named by two families counts in each. Stages: rim, faction space (FS), war zone (WZ), Vharn space (VS), core.

| Rank | Family (one rule) | Kinds it covers | Real sizes and program | Stage | Turns on | Sealed form |
|---|---|---|---|---|---|---|
| 1 | **Trade posts, gates and gathering points** (section 4). Owns the one gate-and-wall lot rule (layer-coverage.md 5) | caravan_stop, aid_station, toll_gate, front_checkpoint, sorting_gate, water_tower_keep | Gatehouse: twin towers with an 8 to 12 m passage and an offset inner gate. Checkpoint: barriers in a chicane, a hut, a search bay. Toll plaza: lanes 3.5 m with booth islands. Trade post: Empyrion trade station 46 to 86 × 54 to 68 m, 40 to 60% built, pads and plaza | rim to WZ | 13 values; F21 waits on its checkpoints and toll gates | locks with trade halls behind |
| 2 | **Everyday commerce** (playtest-list.md 486) | supermarket, shopping_mall (with car parks), restaurant, bar, café, diner, casino_resort, hotel_tower | **Supermarket:** convenience 200 to 400 m², mid 1,500 to 2,500 m², hyper 6,000 m² or more. Entrance, produce, fresh foods round the walls, aisles, checkouts at the front; dock at the back away from the car park. **Mall:** a dumbbell, anchors at both ends, a 9 to 12 m spine, a service corridor behind, a car park of 5 × 2.4 m bays with 6 m aisles. **Restaurant:** 60% front, 40% kitchen. **Bar:** central servery, cellar. **Café:** counter in the front third. **Hotel:** motel bar or L, mid-rise U, tower | rim, FS | 6 values; the owner's 10 Nov ask | yes (playtest-list.md 486: "in sealed form on hostile worlds") |
| 3 | **Stores and depots** | ration_depot, seed_vault, archive_vault, mask_depot, data_centre, motor_pool | Warehouse: docks 3.6 to 4 m apart, a 37 to 56 m truck court, racks with 3.5 m aisles, 9 to 12 m clear. Data centre: rack halls 20 × 40 m, generator yard. Vaults: a bunker program | rim to WZ | 16 | buried |
| 4 | **Colossal dead machines** (section 3a) | stalled walkers and crawlers, half-buried machines, towers and spheres over farms, sentry lines, harvesters, weather engines, drone hives, landscape machines | Four scales, from a 30 m walker to a machine that is the landscape | all; densest WZ and core | 7 (sentry_line, weather_engine, drone_hive, harvester_field) | ignore air |
| 5 | **High-ground landmarks** | observatory, volcano_observatory, radio_mast_site, lighthouse | Observatory: domes 20 to 40 m on a summit road (the largest real one, ESO's ELT, is 93 m across and 80 m tall), a control and lodging block. Mast: lattice up to 200 m, guyed, an equipment hut. Empyrion comms: 30 to 86 m bases, the tallest on the smallest | rim, FS | 14 | dome sealed; mast open |
| 6 | **Schools, care and learning** | school_campus, public_library, hospice_ward, mortuary_deep | Campus: a library on a 60 to 100 × 100 to 200 m quad, faculty bars 15 to 18 m deep and 3 to 4 floors, residences on the edge. Library: branch 300 to 800 m², desk sees the floors | rim, FS | 10 | yes |
| 7 | **Domes** | greenhouse_dome, habitat_dome, bloom_garden, vat_hall | Dome spans 30 to 100 m, 0.4 to 0.5 times as tall as wide, entered through two doors in series; a cluster of 3 to 7 joined by 4 m tunnels; Eden-style biomes about 100 × 55 × 50 m | FS, sealed worlds | 10 | they are the sealed form |
| 8 | **Faith and the dead** | shrine_hall, hollow_shrine, monastery, pilgrim_hostel, cemetery_vault; the owner's cemetery, mass_grave and toilet_block families (F10 widened) | Church: nave 8 to 12 m, tower 5 to 10 m square, spire 25 to 68 m. Monastery: a 20 to 30 m garth with ranges round it. Shrine hall 8 × 12 m, sanctuary raised. Cemetery: plots 1.2 × 2.4 m, 2,000 to 2,500 graves a hectare, a chapel at the gate, a 2 m wall | all; Hollow and Husk ones WZ to core | 13, plus the three owner families | crypts buried |
| 9 | **Transit** | metro_station, monorail_station, terminus_station, maglev_depot, highway_interchange, ferry_terminal, pier | Metro: a box 20 to 24 m wide × 150 to 200 m, with a ticket hall 6 m down and platforms 14 m down, 120 to 180 m long. Terminus: a concourse across the buffers, a 60 to 120 m shed span | FS | 12; on F66's underground | buried, by F66 |
| 10 | **Walls and holds**, on family 1's gate-and-wall rule | wall_city, hilltop_keep, estate_house | Keep: 20 to 30 m, 20 to 30 m tall. Concentric: inner ward 45 to 60 m. Towers every 30 to 50 m. Walled town circuit 0.5 to 1.5 km. Estate: a house with service wing, stable court and walled garden | rim (warlords), WZ | 4 | wall becomes the sealed perimeter |
| 11 | **Company and work towns** | company_town, barracks_town, the dark culture values (bonded, caste, slave_uprising, occupier; F10 widened) | Rows of identical barracks along a central road, a roll-call square inside the gate, kitchen and wash house to one side, overseers' housing outside the fence; caste districts per culture.md 3.8 | FS, WZ, VS | 5, plus those values | yes |
| 12 | **Utility landmarks** | dam_hydro, geothermal_plant, offshore_rig, pump_station | Gravity dam base 0.7 to 0.8 times its height, set across a river valley it needs; powerhouse at the toe; the spillway as a landmark. A tall dam is a terrain build (section 3a's method) | FS | 5 | plant sealed |
| 13 | **Ministry and civic halls** | ministry_hall, stage_hall, museum, fairground, stadium_camp, gang_arena | Town hall: a council chamber of 120 to 200 m², double height; small halls 300 to 600 m², city halls 3,000 m² or more; steps to the door. Stadium: a 105 × 68 m pitch | FS | 9 | yes |
| 14 | **Work by trade** | cannery, rendering_plant, salt_works, ice_cutters, ore_sorting_hall, breaker_yard, water_mill, felt_camp, treehouse_village | Factory and yard rules from row 7 at the workshop tier; a water mill 8 × 6 m on a leat | rim | 11 | where it fits |
| 15 | **Wrongness** | wrong_house (the house program with one room mirrored or misplaced), routine_loop_street, gate_ruin | As its host program | core | 5 | as its host |

**References by rank:**
1. Floor-plan digest 04 section 8 (gatehouses); digest 02, castles (caravanserai); layout digest 12, Empyrion trade station; military-gate-*, military-fob-hesco-compound.
2. Floor-plan digest 02 sections 4 and 6 to 11; layout digest 12 (shop, shopping strip, restaurant, apartments/hotel, parking garage); ruins-mall-*, streets-highway-car-park.
3. Floor-plan digest 03 sections 3 and 11.
4. See section 3a.
5. ESO ELT dome page (elt.eso.org); layout digest 12, Empyrion comms/radar; military-radome-*.
6. Floor-plan digest 01 sections 3, 4 and 8; layout digest 12, school and library.
7. Floor-plan digest 04 sections 2 and 3 (Biosphere 2, Eden Project, HI-SEAS); art-domed-city-*.
8. Floor-plan digest 01 section 7 and addendum A; layout digest 12, church and Empyrion temple.
9. Floor-plan digest 03 sections 7 and 12; rail-station-*, rail-platform-*, highway-interchange-aerial.
10. Floor-plan digests 04 sections 8 and 9, and 02 (castles, mansions); military-wall-concrete-tower.
11. Floor-plan digest 01 addendum C (detention compound layouts, factual); research/culture.md 3.8 and 3.9.
12. Floor-plan digest 03 drainage rules (dam base ratio).
13. Floor-plan digest 01 section 8 and addendum A.
14. Floor-plan digest 03 section 2; floor-plan digest 04 section 7 (mill).

### 3a. Colossal dead machines

The owner's rulings:
- **Places, not shells** (12 Dec, "2B"): rooms inside the chassis (decks, a cockpit, an engine room) with their own encounters.
- **Many types and sizes** (12 Dec: "including ones that are so big they define the landscape, as they are part of the terrain").

The 200 m tall-structure rule doesn't cap them; only the 1,060 m world cap does.

**Types** (body plans; each maker's style changes the form, so each gets a greyed blockout first):
- **walker:** two to six legs, a body slung between;
- **crawler:** tracked or wheeled, real analogues the Bagger 288 excavator and the NASA crawler-transporter;
- **digger:** a boom and bucket wheel;
- **sphere:** on legs or half sunk;
- **tower:** a spire or mast machine;
- **harvester:** a long comb or grinder train across fields (`harvester_field`);
- **sentry line:** a row of fixed guns along a front (`sentry_line`);
- **weather engine:** a tall vented stack (`weather_engine`);
- **drone hive:** a cratered mound of bays (`drone_hive`).

**Who made them:**
- old human makers on rim and faction worlds;
- war machines in the war zone;
- Precursor machines at the core (DESIGN.md: Precursor megastructures "survived where newer ruins crumbled").

**Scales:**

| Scale | Size | Built how | Rooms (2B) | Where |
|---|---|---|---|---|
| **S, stalled** | 20 to 60 m tall, 30 to 100 m long | A place set on the terrain like any site: legs and tracks rest on the ground, and nothing floats | Cockpit, 1 to 3 decks, an engine room as its guarded core; ways in through hatches and breaches | Stalled on highways, in fields, against overpasses |
| **M, half-buried** | 60 to 200 m (the Bagger 288 is 220 × 46 × 96 m) | A site plus a small stamp: the buried part is cut into the ground, and a berm and spoil are added round it | Decks reached through the exposed part; the buried decks are dark and partly flooded with soil | Over farms, at a valley head, beside towns that grew round them |
| **L, fallen giant** | 200 to 600 m long, up to about 300 m tall | A stamp and a site together: the stamp lays the hull's slope and fill into the terrain (combine "highest"), and the site builds the exposed plating, limbs and interior | Interior pockets: a cockpit high in the head, an engine hall, deck runs linked by shafts, each pocket a chain of rooms (place-patterns.md 2.1). Roads pass under its limbs | War zone fronts and core worlds; one per world at most, from a deck |
| **XL, landscape** | 1 to 5 km long, up to the 1,060 m world cap | **Built with the terrain, not set on it.** The machine is a landform: a ridge (its spine), a plateau (its back or deck), a valley (the trench where it lay down or the gap between two limbs). Soil, rock, biome, rivers, roads and towns lie round and over it | Reachable pockets only, where the hull breaks the surface: a cockpit chamber in a cliff face, an engine hall under the plateau through a breach, a limb tunnel. The rest stays solid ground | Rare: a few per galaxy outside the core, more inside it; on worlds big enough for it |

**How the terrain build carries the L and XL scales.** This uses the stamp rules DESIGN.md 4 already sets and F11 builds: stamps combine by add, subtract, highest or lowest, list the world sizes they may appear on, and carry overlap rules.
- **A `machine` stamp per body plan.** Its height field is the machine's silhouette as it lies. A spine ridge combines by "highest". The trench it dug when it fell combines by "lowest". The stamp is planned before the world's first chunk column is read, as T2.6 already requires for stamps.
- **Hull or ground by exposure.** The stamp carries a material mask. Steep faces, ridge crests and breaches show hull plating. Gentle slopes take the biome's soil and plants, so a machine's back can carry a forest or a town. Plating shows where erosion would cut: cliffs, river banks and the windward side.
- **Interiors are voids the stamp carries.** Each reachable pocket is a set of rooms the place generator lays out (the socket grammar, lesson 6). The stamp subtracts their volume from the solid ground, as the caves slice of T2.6 carves its voids, and the place stack owns them so caves and wildlife stay out. Ways in are breaches on the stamp's exposed faces.
- **Everything after reads it as terrain.** Rivers route round or through it, roads take it in their cost field (a pass over the spine, a tunnel through a limb), and towns sit on its back or in its shadow. The globe draws it from orbit from the same record (F17's large places).
- **Overlap rules:** a machine stamp takes none of its own kind. It may underlie towns and roads, and must not cut a town's centre.
- **Frame budget (R7):** an XL machine is terrain at range, so it uses the terrain's own level of detail. Only its pockets are built as places, and only when near.

**Mood, from the Stalenhag shots (`art-stalenhag-*`, mood only, never copied).** The machine is slumped against ordinary infrastructure (an overpass), with cables trailing, worn and stained. Its scale reads against everyday things: a car, a road, a pylon. The landscape has carried on round it.

**References:**
- Bagger 288, Wikipedia (220 m long, 46 m wide, 96 m tall).
- The F60 overburden conveyor bridge, about 500 m long (from memory; check before quoting).
- The NASA crawler-transporter.
- `art-stalenhag-01` to `33` and `art-giant-wreck-red-dust`, `art-horned-wreck-desert-storm` (mood).
- DESIGN.md 4 (terrain stamps) and 5 ("Landmarks pull"); root-fix-tasks.md F11 (stamps) and T2.6 (stamp planning, caves).

### Also from F10's widened list

- **trash_world:** a landfill and trash-mountain stamp.
- **meteor_impact:** reuses the war-crater stamp, unwarned.
- **weather_event:** a scar the weather left.
- **The 25 `build` values:** read through the `kit` field, choosing each world's house kit (layer-coverage.md 5).
- **The rest of the 126** (`bone_dig_site`, `alien_cellblock`, `debris_camp`, `bog_wreck_field`, `vault_gate` and so on) join the family their program matches when that family is built. None needs a rule of its own.

## 4. Gathering points (NPC GATHERING POINTS, #542)

Not a kind: a part every peopled place carries, by size. The kinds:
- a drum fire or campfire, a small climate source that lights and warms the spot;
- a well or water pump;
- a market square, with stalls 3 × 3 m in rows;
- a bar counter;
- a meeting hall;
- a shrine.

A hamlet has one or two, a town one per district, and a faction hub its square. The spot is a ring of free ground (4 to 8 m) with seats or benches from T7.40 round it. People drift to it by time of day and stand or sit facing in. Ring radius and who gathers where come from the culture's `space`, `sexes` and `caste` (research/culture.md 5.2, `Town.Placement.cs` `Gather`).

## 5. Greyed forms sheets, first to the owner

One sheet per family, fresh seeds, three world types, in the order of section 2 then section 3:

1. Mines: surface and a cut through the levels.
2. Survivor hamlets and towns, with pads and gathering points.
3. Military bases and air defence.
4. Power, water and heavy industry: one sheet of the big landmarks, at real height.
5. Farms and the domes family.
6. Rail yards and docks.
7. City lots and schools: police, fire, school, hospital, prison.
8. Everyday commerce: supermarket, mall and car park, diner.
9. Colossal dead machines, all four scales, with an XL as terrain from a distance and in a cut through one pocket.
10. High-ground landmarks; faith and the dead; walls and holds.
11. Sealed forms of all the above: F2's sheet.
12. Faction ground sites, after F13's forms gate.

The airport and spaceports already passed their own sheets; they get a furnished-interior pass, not a forms sheet.

## 6. Proof (F10's, made concrete)

- Every redone kind passes R1 to R7. Its old plan is deleted, and `sites.txt` shrinks to zero by the end.
- No two spawns of a kind are alike (PoiTest Fresh; T7.6's rule over every family).
- Every kind rolls each of its tiers over fresh seeds.
- Every site can still be walked after decay (lesson 9's flood fill).
- No foot-traffic cell lies inside a running emitter's reach (T7.42).
- Every complex closes all its sockets over a soak of fresh seeds (lesson 6).
- Each new family stands on fresh seeds on three world types, with its sealed form on a sealed world.
- An XL machine reads as land from orbit and from the ground, its pockets are reachable through breaches, and roads and rivers cross it.
- LayersTest's "values not built yet" shrinks by each family's "Turns on" count.

## Owner answers (12 Dec)

- "1A, 2B": tall structures keep real height, up to about 200 m; colossal dead machines are places with rooms inside their chassis (decks, a cockpit, an engine room) and their own encounters.
- "Also, the colossal machines should come in varying types and sizes, including ones that are so big they define the landscape, as they are part of the terrain." The largest are built with the terrain, not set on it, and the 200 m rule doesn't cap them (only the 1,060 m world cap does). Section 3a.
- Both defaults this spec set stand: no airport where there was no air; toll gates and checkpoints own the one gate-and-wall rule.

No questions are open. One default is new in this pass, for Planning: the wind farm is the one kind allowed past 600 m (0.6 to 1.5 km), because its spacing follows its true-size rotors.
