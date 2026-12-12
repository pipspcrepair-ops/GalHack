# POI kinds: the redo and the new kinds (F10)

*Draft, 12 Dec 2026, for Planning to place and the owner to review. Design only: it changes no code or data. Two questions for the owner are at the end; everything else is settled in the docs or set here as a default for Planning.*

F10 (owner, 26 Nov): "a large round of new place kinds and more variety within each", built by rule from parts that exist, each switching its world-layer values back on. The 1 Dec sweep widened it to redoing today's place types, airport first.

## Rules every kind follows

All are settled; none is decided here.

- **A type, not a plan** (owner, 14 Nov: "making procgenned POIs based on the POI type"). Each kind is one `type` record in `data/place-types.txt` (what it has, each part's real size range, how the parts relate; never positions), laid out fresh from each spawn's seed by the one site planner: buildings, then roads door to door, then yard things on free ground (DESIGN.md 5, "Roads inside a site"). An old plan in `sites.txt` is deleted when its type passes place-patterns.md 7 (R1 to R7).
- **One scale rule** (owner, 14 Nov: "a 500m runway is fine"; DESIGN.md 5, "Rules, not templates"). Distances between a site's parts keep their real proportions, scaled to our worlds. A site under about 300 m real keeps real size. A bigger one shrinks its spread to fit 300 to 600 m (the airport's 2 km to 500 m). What a body or a craft uses stays true size: rooms, doors, stairs, ceilings, runways, pads and hall doors. Places the owner flagged as too small grow to this (owner: "houses 2x, facilities 4x, some 5x").
- **Rooms** follow place-patterns.md 1 (P1 to P8, G1 to G22) by tech level (T1, T2). Halls, concourses and lobbies get 5 to 6 m clear (owner, 12 Nov; #385). That needs a per-storey height in the architect (`Building.Pitch` is fixed at 4 m today), which comes first.
- **Furnished from T7.40's living list** by the room table below, at P7's density, in the maker's style.
- **Encounters** per room (E1 to E9). No locks; guards and depth protect a core (owner, 9 and 13 Nov). Only real enemies; ambushing behaviour is fine (owner, 9 Dec). False walls and ceilings hide caches, one place in ten, never ambushes (owner, 3 Dec).
- **No text anywhere:** signs from the approved set; boards and screens show pictograms (owner, 7 and 26 Nov).
- **Styles change the form** (owner, 16 Nov). A kind's look by tech, maker and culture is its own body plan. Greyed forms sheets go to the owner before any dressing.
- **Sealed form** by sealed-places-spec.md: the same program, built from the sealed kit where the old air was unbreathable. Who lives on a world whose air went bad is rolled per world (owner, 12 Dec).
- **States and mixed occupancy** as DESIGN.md 5: active, abandoned, Husk-infested or ruined, and two groups by a relation.

## 1. Where the redo stands (test-build 5b60a772)

- **Redone as types (5):** airport, airstrip and the three spaceport sizes (`PlaceTypes.Airport.cs`, `PlaceTypes.Ports.cs`; 668a6547, 68fc055a, 0c3d7206).
- **Still fixed plans:** 101 site plans in `sites.txt`, beside 80 families in five family files.
- **Too little variety per spawn**, owner-listed: playtest-list.md, "PLACE VARIETY AND OLD PARTS", with the abandoned mine the worst. Two spawns of a family can come out alike (T7.6, #753).
- **About 300 layer values are off,** and 126 place families are named only in `later` fields (`world-layers.txt`).

## 2. The redo of existing kinds, in order

Order: the airport's leftovers first, then the commonest and worst (mines), then the owner's trade ask (pads at survivor towns), then by how far undersized a kind is today (playtest-list.md 501's table). Faction sites and wrecks come last: their forms wait on F13 (owner, 1 Dec, hulks wait on the ship redesign).

Sizes are ours after the scale rule; "real" is the reference it keeps proportion to.

| # | Kind (old plans it replaces) | Real → ours | Parts | Sealed form |
|---|---|---|---|---|
| 1 | **Airport, airstrip, spaceports** (done) | runway 2 to 3 km → 400 to 600 m | Left: wrecked aircraft on aprons on fallen worlds (#388); a 5 to 6 m concourse; terminal rooms from the room table | No airport where there was no air (wings need it): its pads and terminal become a spaceport. Terminal sealed by S1 to S3 |
| 1b | **Launch site** (launch_site and its 4 variants) | real pads 0.5 to 2 km apart → 300 to 500 m site | One type with port class A to E as part counts: rockets on pads, a blast clearance of at least 150 m to any building (playtest-list.md 538), a tower, terminal, hall, stores and slipways at A | Pads open; terminal and control buried under a head-house (S5) |
| 2 | **Mine** (old_mine, abandoned_mine; faction_minehead after F13) | surface 200 to 500 m, levels 20 to 50 m apart → 150 to 300 m surface, levels 12 to 20 m apart | Headframe 25 to 50 m over a shaft or an adit into a slope; a processing plant, ore bins and spoil heaps; 2 to 6 levels below, each a rolled network of drifts (2.5 to 4 m), stopes, a refuge chamber, a pump room and an ore pass; the mine's own lift and ladderway as its second way out | The same below ground; the surface becomes a head-house and a sealed plant (S5) |
| 3 | **Survivor hamlet and town** (survivor_hamlet, survivor_town) | 300 to 800 m → hamlet 80 to 150 m, town 150 to 400 m | A wall or fence ring, gates, a market square, shacks and workshops from salvage, a water source, gathering points (section 4), and **a landing pad of 30 m or more by the market** for a trader to set down (owner, 10 Nov; #378) | Who lives there is rolled per world (F2): a sealed cluster round a plaza dome, masks in the open ruin, or empty |
| 4 | **Military base** (military_base, frontier_base, warning_post, command_bunker, missile_silo, bunker_deep, below_command, below_silo) | 1 to 3 km → 300 to 500 m | HQ, barracks (2 to 3 storeys), mess, armoury, motor pool and hangars, a parade ground, a fuel point, a perimeter with towers; half the floor below ground (G16); a silo is a bunker program over a 10 to 15 m shaft | Above ground shrinks to blockhouses, hangars and a head-house; the rest buried |
| 4b | **Air defence** (sam_site, sky_railgun) | SAM 200 to 400 m; railgun invented | Launchers in a ring round radar and a command bunker; the railgun a barrel 100 to 300 m on a turntable over its plant | as built: unmanned guns stand in the open |
| 5 | **Power** (coal_plant, nuclear_plant, fusion_plant, substation, wind_farm, solar_farm) | 0.5 to 5 km → 250 to 600 m (substation real, 80 to 150 m) | Coal: boiler house 50 to 80 m, stacks, cooling towers, coal yard, conveyors. Nuclear: containment domes 40 to 50 m, turbine hall, cooling towers. Fusion: a ring hall 40 to 80 m. Wind: 6 to 15 turbines, at least 2.5 rotors apart. Solar: panel rows 4 m wide, 8 to 10 m apart, with inverter huts | Solar, fusion and nuclear sealed by S1; wind only with air; coal only where it burned (old air) |
| 6 | **Water and sewage** (water_works, water_works_block, sewage_works, works_sewage_low/mid/high) | 200 to 600 m → real | Intake, round clarifiers and basins 25 to 40 m (round builder), filter hall, egg digesters 15 to 25 m, pump hall, offices; joined to its town's underground (F66) and serving a town (#756) | Basins under domes or buried; the plant sealed |
| 7 | **Heavy industry** (refinery, steelworks, factory_low/mid/high, complex_mid/high, works_complex, grain_elevator) | 1 to 3 km → 300 to 600 m; a factory 80 to 250 m real | Refinery: columns 40 to 60 m, tank farm, flare, pipe racks. Steelworks: blast furnace 60 to 90 m, casting sheds 150 to 300 m. Factory: one hall 8 m+ clear, stores, office mezzanine, loading bays. Grain elevator: concrete silos 30 to 40 m in a row | Halls sealed by S1, tanks open; the heaviest walls (S1 poisonous) |
| 8 | **Farms** (farm_low/mid, farm_homestead, farm_hill, farm_bottom, estate_farm ×3, agri_complex, freeholder_farm, old_farm) | farmyard 50 to 100 m, fields 100 to 400 m → real | Farmhouse, barns, sheds, silos, a yard; fields as surface laid like roads; an orchard or paddocks by trade. Agri complex: vertical farms and greenhouses | Greenhouse domes (section 3, family 7) and buried grow-rooms |
| 9 | **Rail yard and docks** (rail_yard, docks) | yard 1 to 2 km long → 400 to 700 m; quay 0.5 to 2 km → 300 to 500 m | Yard: fan of sidings at true track spacing, engine shed, turntable, signal box, wagons (deco). Docks: quay, cranes 40 to 60 m, sheds, container stacks, a ship alongside | Rail buried as F66's transit; docks only with water |
| 10 | **City lots** (city_tower/midrise/terrace/works/civic/house/station/police/fire/school/university, hospital_block, market_hall, prison_site) | real | One lot rule per program, on the planner's blocks. Police: front desk, offices, cells, armoury, garage (playtest-list.md 478). School: one building or a 2 to 6 building campus (same item). Prison: a walled 150 to 300 m compound of 3-storey cell blocks | Each block's lots become a sealed cluster (sealed-places-spec.md 3) |
| 11 | **Settlements and camps** (caravan_camp, road_camp, evacuation_camp, landing_clearing, scrap_fort, scrappy_port) | 50 to 200 m → real | Rolled camps of tents, vehicles, a gathering point, a lookout; the scrap fort a ring of wrecks; the scrappy port a pad field | Camps only with air; else a crashed lander or a buried shelter |
| 12 | **Roadside** (fuel_stop, fuel_depot, fuel_waystone, inn_coach, inn_cart, fuel_truck, shop_corner/row/hall, shed_*, home_house) | real | Forecourt, canopy, kiosk and shop; inns round a yard; the shops fold into the commerce family (section 3, family 2) | Sealed kiosks along buried roads (F66) |
| 13 | **Research and below** (research_site, biolab_site, ice_outpost, research_base, cryo_vault, deep_bunker, below_cryo, below_ice, below_hive, below_library) | Empyrion labs 50 to 140 m | Lab rows on a clean corridor, a containment chamber, offices, sublevels through locks (P5); about 75% of the floor below ground | Already lock-built; buried (S5) |
| 14 | **Faction sites and wrecks** (vharn_*, kessari_*, meridian_*, exchange_*, faction_*, hulk_*, crashed_freighter) | DESIGN.md 5: bases 40 to 110 m, derelicts 60 to 150 m (some 270 m) | Each faction's ground places in its station body plan (ship-forms.md: Meridian slab, Exchange pod ring, Kessari lattice, Vharn segments, Freeholder clamped modules, Reaver scrap), programs as DESIGN.md 5's "working sites, not forts" | After F13's forms gate |
| 15 | **Alien and Precursor** (alien_hive_ruin, alien_library, alien_cathedral, precursor_vault) | Empyrion alien sites 30 m across, 36 m tall | Compact and tall, few doors, hatches down (1.3); the vault a beacon trail's end where the seed puts one | Their own: Precursor works ignore air |

### Rooms and what furnishes them (T7.40)

One table for every kind. A room recipe is its living pieces plus its place props (deco sets kept outside T7.40).

| Room (rooms.txt and new) | T7.40 pieces (at least) | Place props |
|---|---|---|
| quarters, dormitory, barracks | bed or stacked beds per occupant; locker or chest per bed | |
| washroom | toilet, basin; shower in crew and barracks blocks | |
| galley, kitchen, farm-kitchen | counter run with sink and hob or replicator; refrigeration | |
| mess, dining, food court* | tables in sizes; seats or benches, a place each | trays, dispensers |
| office, archive, security, guardroom | desk-style table, swivel seat, cabinet (filing) | screens |
| control, command, monitor | consoles in a run; seats | map table |
| ward, nurses, theatre, quarantine | medical beds, medical stand, curtain | healing booth device |
| cell, cellblock, solitary | wall-hung bed, steel toilet, basin | bars (thin parts) |
| classroom*, reading room* | tables in rows, seats | boards with no text |
| sales floor*, shop, market-hall | shelf runs as aisles, counter (checkout) | crates, produce |
| bar*, café* | counter (bar style), bar stools, tables | back bar shelf |
| chapel, shrine* | benches (pew), table (altar style) | candles |
| workshop, parts-store, storage | counter (workbench), shelf, locker | racks, crates |
| lobby, waiting* | benches, planters, bin | kiosk |

*New room kinds this spec adds to `rooms.txt`.

## 3. New kinds, ranked by what they add to the journey

Each family is one rule that serves several of the 126 missing place families named in `world-layers.txt`'s `later` fields. "Turns on" counts the distinct layer values whose dead references the family brings back; a value named by two families counts in each. Stages: rim, faction space (FS), war zone (WZ), Vharn space (VS), core.

| Rank | Family (one rule) | Kinds it covers | Stage | Turns on | Sealed form |
|---|---|---|---|---|---|
| 1 | **Trade posts, gates and gathering points** (section 4). Owns the one gate-and-wall lot rule (layer-coverage.md 5) | caravan_stop, aid_station, toll_gate, front_checkpoint, sorting_gate, water_tower_keep | rim to WZ | 13 values; F21 waits on its checkpoints and toll gates | locks with trade halls behind |
| 2 | **Everyday commerce** (playtest-list.md 486) | supermarket, shopping_mall (with car parks), restaurant, bar, café, diner, casino_resort, hotel_tower | rim, FS | 6 values; the owner's 10 Nov ask | yes (playtest-list.md 486: "in sealed form on hostile worlds") |
| 3 | **Stores and depots** | ration_depot, seed_vault, archive_vault, mask_depot, data_centre, motor_pool | rim to WZ | 16 | buried |
| 4 | **Colossal dead machines** (F10, owner, 26 Nov) | walkers stalled on highways, machines half-buried in fields, towers and spheres over farms, landmark towers in high-tech cities | all; densest WZ and core | 7 (sentry_line, weather_engine, drone_hive, harvester_field) | ignore air |
| 5 | **High-ground landmarks** | observatory, volcano_observatory, radio_mast_site, lighthouse | rim, FS | 14 | dome sealed; mast open |
| 6 | **Schools, care and learning** | school_campus, public_library, hospice_ward, mortuary_deep | rim, FS | 10 | yes |
| 7 | **Domes** | greenhouse_dome, habitat_dome, bloom_garden, vat_hall | FS, sealed worlds | 10 | they are the sealed form |
| 8 | **Faith and the dead** | shrine_hall, hollow_shrine, monastery, pilgrim_hostel, cemetery_vault; the owner's cemetery, mass_grave and toilet_block families (F10 widened) | all; Hollow and Husk ones WZ to core | 13, plus the three owner families | crypts buried |
| 9 | **Transit** | metro_station, monorail_station, terminus_station, maglev_depot, highway_interchange, ferry_terminal, pier | FS | 12; on F66's underground | buried, by F66 |
| 10 | **Walls and holds**, on family 1's gate-and-wall rule | wall_city, hilltop_keep, estate_house | rim (warlords), WZ | 4 | wall becomes the sealed perimeter |
| 11 | **Company and work towns** | company_town, barracks_town, the dark culture values (bonded, caste, slave_uprising, occupier; F10 widened) | FS, WZ, VS | 5, plus those values | yes |
| 12 | **Utility landmarks** | dam_hydro, geothermal_plant, offshore_rig, pump_station | FS | 5 | plant sealed |
| 13 | **Ministry and civic halls** | ministry_hall, stage_hall, museum, fairground, stadium_camp, gang_arena | FS | 9 | yes |
| 14 | **Work by trade** | cannery, rendering_plant, salt_works, ice_cutters, ore_sorting_hall, breaker_yard, water_mill, felt_camp, treehouse_village | rim | 11 | where it fits |
| 15 | **Wrongness** | wrong_house (the house program with one room mirrored or misplaced), routine_loop_street, gate_ruin | core | 5 | as its host |

The rest of the 126 (`bone_dig_site`, `alien_cellblock`, `debris_camp`, `bog_wreck_field`, `vault_gate` and so on) join the family their program matches when that family is built. None needs a rule of its own.

**Also from F10's widened list:**
- **trash_world:** a landfill and trash-mountain stamp.
- **meteor_impact:** reuses the war-crater stamp, unwarned.
- **weather_event:** a scar the weather left.
- **The 25 `build` values:** read through the `kit` field, choosing each world's house kit (layer-coverage.md 5).

## 4. Gathering points (NPC GATHERING POINTS, #542)

Not a kind: a part every peopled place carries, by size. Its kinds:
- a drum fire or campfire (a small climate source that lights and warms the spot);
- a well or water pump;
- a market square;
- a bar counter;
- a meeting hall;
- a shrine.

A hamlet has one or two, a town one per district, and a faction hub its square. The spot is a ring of free ground (4 to 8 m) with seats or benches from T7.40 round it. People drift to it by time of day and stand or sit facing in.

## 5. Greyed forms sheets, first to the owner

One sheet per family, fresh seeds, three world types, in the order of section 2 then section 3:

1. Mines: surface and a cut through the levels.
2. Survivor hamlets and towns, with pads and gathering points.
3. Military bases and air defence.
4. Power, water and heavy industry: one sheet, the big landmarks.
5. Farms and the domes family.
6. Rail yards and docks.
7. City lots and schools: police, school, hospital, prison.
8. Everyday commerce: supermarket, mall and car park, diner.
9. Colossal dead machines and high-ground landmarks.
10. Faith and the dead; walls and holds.
11. Sealed forms of all the above: F2's sheet.
12. Faction ground sites, after F13's forms gate.

The airport and spaceports already passed their own sheets; they get a furnished-interior pass, not a forms sheet.

## 6. Proof (F10's, made concrete)

- Every redone kind passes R1 to R7. Its old plan is deleted, and `sites.txt` shrinks to zero by the end.
- No two spawns of a kind are alike (PoiTest Fresh; T7.6's rule over every family).
- Each new family stands on fresh seeds on three world types, with its sealed form on a sealed world.
- LayersTest's "values not built yet" shrinks by each family's "Turns on" count.

## Questions for the owner

**Answered 12 Dec (owner: "1A, 2B"):** tall structures keep real height, up to about 200 m; colossal dead machines are places with rooms inside their chassis (decks, a cockpit, an engine room) and their own encounters. Then (owner, 12 Dec): "Also, the colossal machines should come in varying types and sizes, including ones that are so big they define the landscape, as they are part of the terrain." The largest are built with the terrain, not set on it, and the 200 m rule doesn't cap them (only the 1,060 m world cap).

1. **Tall structures: real height or scaled?** The scale rule shrinks the spread of big sites to fit (as the airport did), and keeps true size for what bodies and craft use. It doesn't settle the tall things nobody walks in: wind turbines (100 to 150 m real), cooling towers (120 to 200 m), stacks and radio masts (100 to 300 m). Should they keep real height and read as landmarks from far off, or scale with their site? This is a recommendation, not a ruling: real height up to about 200 m, since landmarks are meant to pull (DESIGN.md, "Landmarks pull").
2. **Colossal dead machines: shells or places?** Should a stalled walker or half-buried machine be a landmark shell you climb on and salvage, or a place with rooms inside its chassis (decks, a cockpit, an engine room) with its own encounters?
