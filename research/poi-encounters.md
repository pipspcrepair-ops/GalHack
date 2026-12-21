# Encounters in places: every POI, building and structure kind (research, proposed)

*Research draft, 22 Dec 2026, for Planning to review. Docs only: it changes no code or data. Section 1 reports what the docs say. **Everything in sections 2, 3, 4 and 6 is Proposed: ideas, never rules.** Every list of encounters is examples, never a fixed or complete list (owner, 21 Dec, decisions.md:212: what a place holds "can be anything at all. NOT JUST LIMITED TO THOSE").*

Asked by the owner (22 Dec): find the example encounters in the docs and expand them for every known POI kind, current or otherwise; then, widened the same day, every building and structure, parks, car parks, the shopping centre, harbours and city spaceports, space stations and derelict ships, and the factions on a world as a wild card over all of it.

**Rules every idea here keeps** (decisions.md wins over everything):
- **Only real enemies.** No triggered rooms, no held-back or hidden spawns, no proximity sensors; real enemies may lie in wait and spring (decisions.md:421; place-patterns.md:385 E8; place-patterns.md:790-805). Every encounter below is a resident, a visitor or a passer-by who is really there.
- **No locks** except Lockdown; a settlement that won't have you may bar its doors (decisions.md:417-419). Guards and depth protect a core.
- **No written logs, no dialogue.** People speak with bodies, the seven signals and the trade screen (decisions.md:471; DESIGN.md:1441, 1500). Places show, never tell.
- **False walls hide caches, never ambushes** (decisions.md:420).
- **Most rooms hold nothing, dwellings least of all** (decisions.md:121); at least one room in five is quiet in dungeons (E3).
- **Husks hide.** An overrun place looks ordinary outside; Husks sit deeper in, behind doors, below ground; silent carriers pass as people (DESIGN.md:28, 32).
- **Sleepers are visitors**, never liberators: "We never 'free' people" (decisions.md:374). Captive and hostage ideas below are standoffs, trades and choices, never rescues by design.
- **Masses are allowed** as encounters, never staged events (decisions.md:381). **Cultists** are an NPC role of their own (decisions.md:382).
- **The one alarm** is a structure's screens and lights going red (decisions.md:292; place-patterns.md:794).
- **Weather is never telegraphed** (decisions.md:345).
- **Colossal remains are land; only the parts you enter are places** (decisions.md:210; root-fix-tasks.md F10, "Landforms that carry places"). Rubble cuts half or more of a ruined city's towers (decisions.md:211); only a few towers are worth entering, for any purpose (decisions.md:212).
- **Creatures only where they could get** (DESIGN.md:447); no animal grabs the sleeper, only Husks (decisions.md:378). Executions are found, never played live (root-fix-tasks.md F10, "Signs of execution").

**Tags** on each idea: **[C]** combat · **[S]** stealth · **[So]** social (trade, standoff, demand, truce, signals) · **[H]** hazard or puzzle (air, heat, collapse, power, reaching it) · **[D]** discovery (what the place shows, caches, codex).

**Today** column: "plan" = built today as a fixed site plan (lessons-check.md lists them); "type" = redone as a type; "exists" = in the code per space-pois.md section 6; "spec" = specced, not built; "idea" = named only in a theme, layer or idea list; "asked" = the owner asked for it, not yet specced.

Sections: [1 What the docs already say](#1-what-the-docs-already-say) · [2 Every known kind](#2-every-known-kind-proposed-encounters) · [3 New kinds to consider](#3-new-kinds-to-consider-proposed) · [4 Factions as a wild card](#4-factions-as-a-wild-card-proposed) · [5 Doc conflicts found](#5-doc-conflicts-found) · [6 High-tech places](#6-high-tech-places-proposed)

---

## 1. What the docs already say

| Where | What it says |
|---|---|
| DESIGN.md:446 | **The main statement.** Every place has something by its state: people if lived in; scavengers, squatters, vermin and animals if abandoned; its creatures if infested; monsters in dark interiors. Lurkers in dark rooms, prowlers in corridors, ambushers on ceilings and behind doors (never vents or walls), worse with depth. Some creatures just graze moss and scraps while predators hunt them, "a small ecosystem you can watch before you're noticed". Derelicts have lurkers in holds, ducts and engine rooms. Ambushes are telegraphed (a sound, a shadow, scratching). People take cover, pin and flank, fall back, call allies; a sniper on a ruin's top floor, a lookout at a window, raiders lying in wait in roadside ruins. |
| DESIGN.md:447-448 | Creatures placed only where their way of moving reaches; kinds made for places: upright hunters, clinging ambushers, tentacled horrors. |
| DESIGN.md:24-32 | Husks: the face-grab, latching worm masses, silent carriers, veins, dens hidden in ordinary places; a world's takeover degree sets how many places are dens and how many survivors are carriers. |
| DESIGN.md:486 | A reward worth the trip everywhere; hidden rooms and false walls for treasure; only real enemies; ambushing behaviour fine. |
| DESIGN.md:492-518 | Rarity ladder, catalogue (what players do per category: salvage, claim, trade, raids, capture, "multi-room fights, traps, a boss room", codex entries) and expeditions (beacon trail, war-hive, sealed gate, core graveyard). |
| DESIGN.md:526-528 | States (active, abandoned, Husk-infested, ruined) and **mixed occupancy**: two groups and a relation (split by floors, a front line, one hunting the other, a wary truce, a newer group in an older one's place); loot on the dangerous side; a front shifts when you kill one side. |
| DESIGN.md:531-535 | Faction places are mostly working sites with civilians, guards and a core; factionless settlements are peaceful, wary or hostile; gathering points; wandering bands by temper. |
| DESIGN.md:1443 | Masses: a horde of infected chasing people through ruins, refugees filling a road, captives herded by gunmen. |
| DESIGN.md:1486-1497 | One relation per faction and settlement (tribute, company town, conscription, clearance, extermination); aftermath, live and catch-up; demands (tolls, tribute, tithes); surrender and robbery. |
| DESIGN.md:1549-1553 | The encounter director's deck near players: freighters, patrol clashes, distress calls, traders in orbit, crashes, Husk outbreaks at stations, Kessari miners, border fights; wrecks stay as salvage. |
| DESIGN.md:459 | Space creatures: nebula grazers, hull-clinging leeches on derelicts, gas-giant fliers, a rare void leviathan. |
| place-patterns.md:276-407 | Rules E1 to E9: encounters per room; group size by room volume; quiet stretches; residents by room purpose and pose; three defence rings in held places; patrols only in held places; tougher with depth or height; no triggers; one reward cache one room past the hardest fight. |
| place-patterns.md:731-740 | L55 to L62: best loot deepest; depth or height per site; guards hold the way in; quiet rooms; real enemies may rest in the next room and wake by sight, noise or harm. |
| place-patterns.md:787-805 | Dropped by owner rulings: locks, triggered wake-ups, proximity wake, written warnings, raider-calling terminals, closet ambushes, fuel tanks that blow. |
| poi-kinds-spec.md:25-28, 186 | Every kind: encounters per room, no locks, only real enemies, caches one place in ten; colossal machines have their own encounters inside. |
| root-fix-tasks.md:358-372 (T2.15) | Places hold whoever holds them: roles from the programme (a faction port's staff unlike a settlement's folk), reach per way of moving, encounters planned along the route, about 7 homes or offices in 10 empty, guard posts at gates and stair heads. |
| root-fix-tasks.md F10 | Landforms carry places; a few enterable towers, any purpose; parks, car parks and the shopping centre to build (line 1975); signs of execution as found dressing. |
| decisions.md:107, 121-122, 365-366, 379-380, 412 | Placement audit; most rooms empty; everything placed by a plan; Vharn and Reavers met through raids, patrols, contested salvage and the war zone; what enemies want in space (Reavers profit, Vharn control, Husks spread); masses; cultists; executions. |
| world-layers.md:507-620 | Who holds ground now: what's still running (timers, sentries, clerks, carers, broadcast, automata), presences (garrisons, gangs, warlords, water lords, smugglers, pilgrims, sects, refugees, Husks abroad after dark, duplicates, silent guardians, occupiers, bonded labour) and occupancy codes (EMP, NST, HSK, SCV, SQT, GNG, FAC, MCH, CYB, BOT, WRP, CLT, MUT, KPR, SLP, GRD, MIM). |
| world-layers.md:1071, 1114 | Dressing that implies encounters: field hospitals; trophy halls with a hostage cell. |
| space-pois.md sections 4, 5 and G1-G25 ("Inside:" lines) | Each theme names what is inside, e.g. reaver_roost (line 708): trophy walls, a hostage cage, a black-market hold, a fighting pit. |
| sci-fi-inspirations.md:205, 240, 358, 379-393 | Late Arrivals (a pristine crew who don't know), Sealed Believers (trade through a hatch), Wreck Hermits, Pack Wit, Lamp-Shy Hunters. |
| floorplan-refs/19-rimworld-lessons.md:193-226 | Threats rolled per room from a weighted list; GalHack keeps sleeping groups as real creatures, a threat resting in the next room, loot spread with the best piece sealed. |
| floorplan-refs/20-alien-structures-lessons.md:211, 283, 341 | Vharn garrison asleep in honeycomb walls, prisoners in a cell segment; Kessari machines in cradles, sentries on post "never in waves"; Precursor guardians dormant in niches, Husks and wanderers in the deepest layers. |
| floorplan-refs/16-underrail-lessons.md:91-148 | A checkpoint room by the lock's inner door; metro zones hold guard posts, maintenance rooms and squats; deeper is bigger, emptier and more abandoned. |
| sealed-places-spec.md:103-109 | Breached parts take the outside air; nothing that breathes roams them; people there are suited, machines work anywhere; doors in series hold the seal (open, shut, shut with people behind, welded). |

---
## 2. Every known kind (Proposed encounters)

Every kind named anywhere in the docs, grouped by family. Close kinds share a row. Each row's ideas are examples, picked by the place's state (active, abandoned, infested, ruined), its holder (section 4) and the world's layers; many rooms stay empty. "Named" gives one place it is named; poi-kinds-spec.md is shortened to pks, place-patterns.md to pp, space-pois.md to sp, world-themes.md to wt, world-layers.md to wl, sci-fi-inspirations.md to sfi.

### 2.1 Ports, transport hubs and harbours

| Kind | Named | Today | Encounters (Proposed) |
|---|---|---|---|
| airport, airstrip | pks:84 | type | [C] scavengers holding the tower cab as a sniper perch over the apron · [So] a survivor trader living in a stranded airliner, pack beasts tethered under the wing · [S] creatures denning in the baggage hall's belt tunnels, slip past along the carousel · [H] an evacuation queue of vehicles facing away from danger, a pile-up to climb over · [D] a crashed airliner on the apron with its cabin a dark dungeon · [C] a faction refuelling a craft on the runway, guards ringed round it |
| port_small, port_medium, port_large (city spaceports) | pks:84; lessons-check | type | [So] a working port's staff at their stations, a pad fee asked at the gate · [C] Reavers stripping a grounded freighter on its pad · [H] a launch tower half fallen across the pad, climbable to a cache · [S] customs hall with a Husk screening arch still lit; carriers wait in the queue lines · [D] a landing cradle still holding a ship nobody can fly out · [So] refugees camped in the terminal hoping for a craft · [C] a faction's impound pad, guarded, holding ships it seized |
| abandoned_spaceport | wl later lists | idea | [H] ruined concourse with a collapsed roof span and live power arcing from a pad feed · [S] scavenger crews working rival halves of the terminal; slip between them · [D] a departures board frozen on its last pictogram row · [C] nesters in the fuel farm's empty tanks · [So] a keeper still sweeping one gate, by routine · [D] a sealed VIP lounge behind a false panel, a cache |
| scrappy_port, scrappy_pad, landing_clearing | pks:96; wl:238 | plan | [So] one trader's lander and a handful of camp followers; trade at the ramp · [C] gang-held pad charging a landing toll, warning shots across the field · [H] pad of loose plates over a sinkhole · [So] a crew waiting on a part they can't make, a deal if you have it · [D] a lander that never took off, its crew's last camp beside it |
| launch_site (and _grand, _field, _depot, _marker) | pks:85 | plan | [H] climb the 100 m service tower to a cache in the cab; wind and sway · [C] a machine-held control block with sentries still on post · [S] flame trenches as dry covered routes under guards' sight lines · [D] a stack still on the pad, fuelled; its upper stage holds a capsule · [C] Reavers using the high bay as a hangar · [So] diggers selling stage metal by the trench |
| Harbour of a coastal city; docks (quays, berths, sheds, cranes, ships tied up or sunk) | pks:94; owner 22 Dec | plan (docks) / asked | [C] a gang holding the crane cabs, gunners over the quay · [S] sunk ships' superstructures as a stepping route across the basin · [So] fisher folk mending nets on the quay, a fish market at dawn · [H] container stacks fallen into a maze; a stack shifts when climbed · [D] a liner tied up and dark, its decks a dungeon of cabins · [C] creatures nesting in the dry dock's flooded pit · [So] smugglers loading by night from a shed, they want no witnesses · [H] tide or water rising over the low quay at its own time |
| shipyard slipway (in docks); old_shipyard ground echo | pks:94 | plan | [D] a hull half-built on the slip, its decks open to walk · [C] scavengers cutting plate, angry at being interrupted · [H] a crane's hook load hanging over the slip, one cut cable from falling · [So] a yard master's crew who will build you something for fragments |
| rail_yard, terminus_station, signal_box_keep, rail_wreck, maglev_depot, monorail_station | pks:94, 159; wt | plan / spec / idea | [C] raiders using a derailed train as a fort · [So] a train still running a loop for no one (wl transit_loops); ride it · [S] cross the yard under wagons out of a sniper's sight · [H] a turntable or switch to throw to reach a shed · [D] an engine shed with a working engine under tarps · [C] nesters in the signal box · [So] a caravan camped in the terminus shed |
| metro_station | pks:159 | spec | [S] guard posts at the ticket hall (16-underrail r12); slip down the platform's far stair · [So] pale folk running a shop street on the platform (wl pale_folk) · [C] prowlers in the running tunnels · [H] water in the low end of the line · [D] a stopped train full of belongings, doors forced |
| ferry_terminal, pier | pks:159 | spec | [So] a ferry still running, fare at the gangway · [C] a gang camp at the pier head · [H] rotten boards over deep water · [D] luggage left on the boarding ramp, a cache in a lost-property room |
| highway_interchange | pks:159 | spec | [C] raiders lying in wait on the upper deck over a stalled evacuation column · [H] a collapsed span; cross on a fallen girder · [S] travel under the deck in its shadow · [So] a toll at the ramp by the local warlord · [D] the column's cars, each a small cache |

### 2.2 City lots and town buildings (7 Days to Die and real plans)

| Kind | Named | Today | Encounters (Proposed) |
|---|---|---|---|
| house, home_house, city_house, city_terrace, flavour_house, cottage, villa, bungalow, suburban | pks:97, 12-layout-digest "house" | plan | Mostly empty (decisions.md:121). [D] a table still set; a child's room; a cellar cache · [S] a single squatter asleep upstairs, gun by the bed · [C] a nest in the cellar, signs leading to it · [So] a family who never left, wary at the door, will trade water · [H] a sagging floor over the cellar · [D] a false panel behind a picture (one place in ten) |
| apartments, hotel, motel, meridian_apartments (tower_block), hotel_tower | 12-digest; pks:152 | plan / spec | [C] a gang holding two floors, the rest empty · [S] corridor of identical doors; one is occupied · [So] a squatter tenement with a landlord who wants rent in water · [H] lift shaft as a climb route · [D] the penthouse cache past the hardest fight (L56 height) · [C] Husks behind the laundry room door, light den |
| city_tower, city_midrise, ominous_tower (the few enterable; F10) | pks:95; decisions.md:212 | plan | Purpose can be anything; examples: [C] a sniper perch on the 20th floor over the square · [D] a loot vault in the sub-basement · [So] a faction hideout with a radio room · [C] a Husk nest in the plant floors · [S] a lookout with a bell to warn the street · [So] a trading floor where survivors meet under truce · [H] a broken stair every 3 to 5 floors (L21), cross the floor plate · [D] a rooftop garden someone tends |
| ruined tower shells and rubble piles | decisions.md:211-212 | ruled | [S] rubble heaps as cover and hiding · [C] creatures denning in the heap at a tower's foot · [H] climb the fallen slab to a cache on a stump · [So] debris diggers working the pile for scrap |
| office, bank, post office | 12-digest | plan | [D] bank vault opened by digging, not a lock · [C] scavengers fighting over the vault · [S] cubicle farms as hiding · [So] a clerk machine still stamping forms (wl clerks) · [H] a dark core stair, no light |
| shop, shop_corner, shop_row, shop_hall, market_hall | pks:97, 136 | plan | [So] a shopkeeper still trading from behind a barred counter · [C] looters inside when you arrive · [D] the stockroom's back shelf · [H] glass underfoot (noise) · [So] two gangs claim the same shop, a standoff |
| restaurant, diner, bar, café | pks:152 | spec | [So] a bar still serving; a gathering point at the counter · [C] a brawl in progress · [D] the cellar and its stores · [S] raiders eating, guns on the table · [So] a cook who trades meals |
| supermarket | pks:152 | spec | [C] creatures grazing the rotted produce aisle, predators after them · [So] a fortified store run by a family, entry by trade · [D] the loading dock's sealed reefer · [H] collapsed roof over the aisles · [S] checkouts as a low wall to creep behind |
| shopping centre (shopping_mall) with its car parks | pks:152; root-fix-tasks.md:1975 | asked | [So] a whole market town inside the mall, stalls in the spine, anchors as housing · [C] two anchors held by rival gangs, the spine a no-man's land · [H] the atrium's collapsed skylight; cross on the escalators' steel · [S] service corridors behind the shops · [D] a sealed cinema or ice rink, never opened state · [C] a Husk den in the anchor store's stockroom · [So] a mass of refugees sheltering under the dome |
| car parks: open single-level lots | root-fix-tasks.md:1975 | asked | [C] raiders in a ring of cars, firing from under them · [So] a car-boot market on market day · [S] crossing between car rows · [D] a car with its keys and fuel · [H] a sinkhole lot · [C] a pack resting in the shade of a bus |
| car parks: multi-storey garages | root-fix-tasks.md:1975; 12-digest "parking garage" | asked | [C] gangs using the ramps as a vehicle loop and the top deck as a perch · [H] a deck collapsed onto the one below, climb the slab · [S] spiral ramps and pillars break sight lines · [D] a car on the top deck with someone's last camp · [C] nesters in the stair cores · [So] a fuel seller on level 2 |
| parks | root-fix-tasks.md:1975 | asked | [So] a gathering point at a bandstand or fountain · [C] wildlife grazing the overgrown lawns, a predator in the hedges · [D] a statue square with a memorial · [S] the park's tree cover across open ground · [So] a hermit living in the boathouse · [H] a pond gone toxic · [So] a market or allotments run by locals |
| police (city_police) | pks:95 | plan | [C] a gang holding the armoury · [D] the evidence room · [So] cells holding prisoners of the current holders, a demand to buy one out · [S] sally port into the back · [H] riot shutters jammed half down |
| fire (city_fire), ranger, radio station | pks:95; 12-digest | plan | [So] a crew who still answer the bell (keepers) · [D] the hose tower as a lookout · [C] vehicles in the bays as cover in a firefight · [H] a burnt-out wing |
| school (city_school), school_campus, university (city_university) | pks:95, 156 | plan / spec | [So] a survivor school still running (children, armed by culture: decisions.md:375) · [C] a gang's base in the gym · [D] the library desk sees every floor · [S] classrooms in a row; one occupied · [H] lab chemicals spilled |
| hospital, hospital_block, clinic, medical | pks:95; 12-digest | plan | [So] a clinic still treating, payment in goods · [C] Husks in the isolation ward · [D] the pharmacy, best loot · [H] the morgue's cold room, power failing · [S] care machines tending empty beds (wl carers) · [C] a ward full of SLP sleepers on their feet |
| prison_site, prison_block | pks:95 | plan | [C] inmates who took the prison, a warlord in the warden's office · [So] a dayroom truce between two wings · [S] the wall's clear strip under tower sight lines · [D] solitary block cache · [So] bonded workers still marched out daily (wl bonded_labour) |
| city_civic, ministry_hall, stage_hall, museum, fairground, stadium_camp, gang_arena | pks:95, 163 | plan / spec | [So] a council in session in the chamber, hands up at the door · [C] fights in the arena for a crowd; enter or bet · [D] museum stores, a relic sold to traders · [So] refugees camped on the stadium pitch (mass) · [H] fairground ride frozen mid-motion, climb it to a cache · [C] a warlord's court in the ministry |
| church_chapel, shrine_hall, monastery, pilgrim_hostel | pks:158 | spec | [So] keepers ringing bells; a tithe asked · [S] cultists at an altar, wary · [D] crypt under the nave (L55 basement) · [C] Husks in the crypt · [So] pilgrims resting, will share a road |
| library (public_library) | pks:156 | spec | [D] archive stacks · [S] a lone reader who flees · [C] nesters in the stacks · [So] a keeper who swaps old maps (atlas pages, sfi 59) |
| utility works, city_works, water_works, sewage_works, pump_station | pks:91, 162 | plan | [H] digesters full of gas; a flare stack · [C] machines still running the plant, guarding it · [So] a water lord holding the works, water for tribute · [D] the pipe gallery under the filter cells · [S] clarifier walkways over open tanks |
| substation, switching yard, telecom_exchange, telecom_site, data_centre | pks:90, 153 | plan / spec | [H] live yard, arcing in the rain · [D] racks of drives worth fragments · [C] Kessari salvage crew stripping copper · [So] a broadcast still on air, a keeper at the desk (wl broadcast) · [S] cable tunnels |
| sheds (shed_tool, shed_machine, shed_lean), toilet_block | pks:97, 158 | plan / spec | Mostly empty. [D] a tool cache · [S] a hiding place · [C] a single animal denning · [So] a hermit sleeping rough |

### 2.3 Settlements, camps and survivors

| Kind | Named | Today | Encounters (Proposed) |
|---|---|---|---|
| survivor_hamlet, survivor_town | pks:87 | plan | [So] traders at the market, a leader to trade with, a pad by the market · [C] a raid by a gang at dusk; defend or leave · [S] silent carriers among the folk (Husk degree) · [So] a tribute shuttle lands while you're there (DESIGN.md:1489) · [D] the well, the shrine, the drum fire · [So] the town's mood: peaceful, wary or hostile |
| evacuation_camp, aid_station, refugee camps | pks:96, 151 | plan / spec | [So] a mass of refugees; a desk at the door hands out nothing · [C] a gang preying on the camp · [S] Husks hidden among the cots · [D] the camp abandoned mid-step, belongings everywhere · [H] latrines too near water, sickness |
| caravan_camp, caravan_stop, road_camp | pks:96, 151 | plan / spec | [So] caravaners trading at the court, pack beasts at water · [C] riders strike the camp at night · [So] a guard hire: walk with them · [D] the caravanserai's strongroom |
| scrap_fort | pks:96 | plan | [C] gang ring of wrecks, gunners in cabs · [So] demand at the gap · [S] under the wrecks · [D] trophy wall, a hostage cage (world-layers.md:1114) |
| frontier_base, freeholder_farm, company_town, barracks_town | pks:88, 161 | plan / spec | [So] a company town working a faction mine, roll-call at dawn · [C] overseers vs a work gang rising (wl freed_bonded) · [S] the overseers' houses outside the fence · [So] Freeholder militia asks your business at the gate |
| wall_city, hilltop_keep, estate_house, water_tower_keep, fuel_fort | pks:160; wt | spec / idea | [C] warlord's keep with a toll at the gate · [So] water lords ration by tally rods · [S] the curtain wall's postern · [D] the keep's treasury past the hardest fight · [So] a feast in the trophy hall, guests armed |
| hermit_cabin, yurt_camp, felt_camp, treehouse_village, stilt_village, barge_town | wt | idea | [So] a hermit who trades in silence · [C] hunters' dogs · [S] treehouse lookouts · [So] a barge town that moves on a schedule · [H] stilt walkways over a bog |
| artist_colony, theme_park, zoo_menagerie, spa_springs, ski_lodge, aero_club, casino_resort | wt | idea / spec | [C] escaped zoo animals living wild in the enclosures · [So] a casino still running for fragments · [H] ski lift cars to cross a gorge · [D] spa with healing hot pools · [So] artists who trade a carved sign for food |

### 2.4 Industry, power and utilities

| Kind | Named | Today | Encounters (Proposed) |
|---|---|---|---|
| mine: old_mine, abandoned_mine (faction_minehead) | pks:86 | plan | [C] creatures in the lowest level's sump · [H] the cage hoist, a dead shaft, bad air pooling · [S] the second shaft's raise as a back way in · [So] a bonded work gang still digging for a faction · [D] the stope where the vein still shows · [C] a Husk den down level 4 |
| coal_plant, nuclear_plant, fusion_plant | pks:90 | plan | [H] climb a 170 m cooling tower; radiation in the breached reactor hall · [C] machines still guarding the switchyard · [S] coal yard conveyors as covered routes · [D] the control room's map board · [So] a cult living in the containment dome |
| wind_farm, solar_farm | pks:90 | plan | [H] a nacelle at 100 m, wind · [C] a sniper in a turbine · [So] a crew repairing one turbine for a town |
| refinery, steelworks, factory_low/mid/high, abandoned_factory, works_complex, complex_mid/high, kessari_works | pks:92 | plan | [C] factory lines still making stock, guarded by machines (wl factory_lines) · [H] furnaces still hot, flare live · [S] crane rails overhead · [D] the shipping dock's last pallets · [So] Kessari offer repairs for parts |
| grain_elevator, cannery, rendering_plant, salt_works, ice_cutters, ore_sorting_hall, breaker_yard, water_mill, dust_mill, acid_pool_works, processing_hall | pks:92, 164; wt | plan / spec / idea | [H] grain dust and a long climb up the headhouse · [C] nesters in the bins · [So] salt sold by the sack · [H] acid pools, a catwalk over them · [D] the mill still turning |
| dam_hydro, geothermal_plant, offshore_rig, stilt_oil_city | pks:162; sp G14 | spec / idea | [H] the spillway as a crossing · [C] a gang holding the rig, boats only · [So] engineers who keep the dam for a town · [D] the turbine gallery deep in the dam |
| farms: farm_low/mid, farm_homestead, farm_hill, farm_bottom, estate_farm, agri_complex, old_farm, orchard, walled_orchard | pks:93 | plan | [So] farmers and stock animals; trade food · [C] predators at the pens at night · [S] the hedge lines · [D] the cellar · [C] farm machines still sowing, and they don't like you in the rows (wl farm_machines) |
| greenhouse_dome, habitat_dome, bloom_garden, vat_hall, fruiting_hall, clone_farm, seed_vault | pks:157, 153; wl | spec / idea | [H] a breached panel, outside air in · [So] growers in a sealed dome trading through a lock · [C] vat shapes grown wrong · [D] seed vault's cold rows · [C] a grower's crop that grabs (plants keep their vines, decisions.md:378) |

### 2.5 Military and defence

| Kind | Named | Today | Encounters (Proposed) |
|---|---|---|---|
| military_base, meridian_garrison, warning_post | pks:88 | plan | [C] three rings: patrols, roof turrets, guards inside (E5) · [S] the motor pool's vehicles · [So] a gate demand by standing · [D] the armoury by the guard post (D13) |
| command_bunker, bunker_deep / deep_bunker, missile_silo, below_command, below_silo, fallout_shelter, sleeper_bunker | pks:88 | plan | [H] decon and gas locks, the escape shaft · [So] sealed believers trading at a hatch (sfi 28) · [C] machine sentries still on duty · [D] the silo's empty tube, a climb · [S] a sleeping garrison in bunks three high |
| sam_site, vharn_sam_site, sky_railgun, meridian_railgun | pks:89 | plan | [C] guns that fire at your ship as you fly over; disable from the ground · [S] radomes as cover · [So] a crew that lets you pass for a price |
| front_checkpoint, border_checkpoint, toll_gate, sorting_gate, quarantine_wall | pks:151; wt | spec / idea | [So] the demand: a palm raised, weapons unaimed (DESIGN.md:1495) · [S] a smuggler's way round · [C] a gate under attack · [So] a screening arch; carriers held in a pen |
| trench_line, sentry_line, battlefield_memorial, ammunition_hall, breech_hall, motor_pool | pks:154; wt | spec / idea | [H] trench maze, mud, old wire · [C] a sentry line still firing down its arcs · [D] the dead in rows · [So] scavengers sorting shells |
| blast_crater, meteor_impact, burn_town, burial_pits, mass_grave | pks:236; wt | plan / idea | [H] the crater's glassy floor, radiation · [D] what the bomb left at the rim · [So] diggers picking the rim · [C] scavenger animals |

### 2.6 Research, vaults and below ground

| Kind | Named | Today | Encounters (Proposed) |
|---|---|---|---|
| research_site / research_base, research_lab, meridian_research, biolab | pks:98 | plan | [S] a gowning lock and an air shower before the clean bays; staff at benches · [C] the specimen wing's escaped subjects · [D] the core lab at the bottom tier · [So] Meridian researchers buy creature parts · [H] a sterile bay holding bad air |
| ice_outpost, below_ice, dark_crater_station, under_ice_city | pks:98; sp G23-G24 | plan / idea | [H] cold soak; legs over a crevasse; the ice closing the huts · [C] something in the ice pit · [So] a lone crew who won't leave · [D] the long tunnel to the sunlit rim |
| cryo_vault, below_cryo, sleeper_ward, sleeper_barracks, long-sleep halls | pks:98; wt | plan / idea | [D] rows of pods, some empty, some holding sleepers who wake by noise (SLP) · [C] guards shut in with the caskets (19-rimworld r36) · [So] a waking sleeper who doesn't know the date · [H] power failing row by row |
| archive_vault, ration_depot, mask_depot, seed_vault, supply_depot, exchange_depot | pks:153 | plan / spec | [C] a depot held by the faction that stocks it · [So] rations sold at the door · [S] warehouse racks · [D] the vault's deep room by digging · [So] masks sold on a bad-air world |
| sewers, storm drains, service tunnels, undercity_district, buried streets (F66) | DESIGN.md:374; wl | parked (F66) | [S] slip under a town · [C] prowlers and nesters in the junctions · [So] pale folk's shop street · [H] gas pooling low · [D] a smuggler's cellar off the drain |
| caves and depths (below_hive, below_library) | DESIGN.md:444 | plan | [C] wall crawlers that drop, never spawn behind you · [H] the dark, a light needed · [S] creatures grazing fungus, predators after them (watch first) · [D] a lost camp |
| drowned_cistern, stepwell, salt_chapel | wt; sp G15, G25 | idea | [H] water floor and a long stair · [C] swimmers in the cistern · [D] carved chapels in salt · [So] water sold at the stepwell's head |

### 2.7 Faith, the dead and the wrong

| Kind | Named | Today | Encounters (Proposed) |
|---|---|---|---|
| cemetery, cemetery_vault, mortuary_deep, tomb_mound, bone_chapel, burial_pits | pks:158; sp G20 | spec / idea | [C] Husks abroad after dark among the graves (wl husk_nights) · [So] mourners at a fresh grave, grief (DESIGN.md:1449) · [D] the vault's family crypt · [S] grave robbers at work |
| hollow_shrine, megalith_ring, sound_garden, mirror_hall, shadow_wall, crystal_garden | pks:158; wt | spec / idea | [So] cultists at worship; leave, or be watched · [H] a sound that carries from the stones · [D] the "something wrong here" marks · [C] Hollowed wildlife at the shrine's edge |
| wrong_house, routine_loop_street, gate_ruin, time_pocket, maze_manor, clock_tower_town, puppet_theatre | pks:165; wt | spec / idea | [H] a house with one room mirrored; the way out moves · [So] sleepers walking their old routines (wl routine_walkers) · [D] the clock that strikes for no one · [C] mimics, people who are all the same person (wl duplicates) · [S] automata keeping shop (wl automata) |

### 2.8 Colossal remains, wrecks on the ground and landforms

Colossal remains are voxel land; only the parts you enter are places (decisions.md:210).

| Kind | Named | Today | Encounters (Proposed) |
|---|---|---|---|
| colossal dead machines: walker, crawler, digger, sphere, tower, harvester (harvester_field), sentry line (sentry_line), weather engine (weather_engine), drone hive (drone_hive); scales S, M, L, XL | pks:183-222 | spec | [C] a cockpit still guarded by its own sentry guns · [H] climb a leg or a limb tunnel to the cockpit pocket · [D] the engine room as the guarded core · [So] a town living on its back, trading · [C] a drone hive still launching its drones at whatever flies close · [H] a harvester's comb still turning in the field · [S] buried decks dark and half full of soil |
| colony ship frame, crashed star ships, colony_ship_wreck, orbital_wreck_site | decisions.md:210; wl | ruled / idea | [D] a bridge pocket in a cliff face · [So] a ship-hull town (wl ship_hull_town) with crew decks as homes · [H] a breach into a hold that has its own air · [C] Husks in the cryo halls · [S] reactor decks still radiating, keep moving |
| crashed_freighter, hulk_* (CapitalHull), crashed shuttles | pks:99; DESIGN.md:503 | plan | [C] Reaver salvagers on it when you arrive · [So] the crew camped by it, wanting a part · [S] lurkers in the holds and ducts · [D] the flight recorder (sfi 58) |
| flyer_boneyard, fallen_hangar, beached_liner, wreck_beach, bog_wreck_field, luggage_field, rail_wreck | sp G17-G18; wt | idea | [H] climb into an airliner tail · [C] a gang in the hangar under the girders · [D] a nearly whole orbiter as a walkable dungeon · [H] bog that swallows · [So] diggers sorting suitcases |
| rubble land, geometric land (pyramids, steps, cones, rings) | decisions.md:209 | ruled | [S] rubble as cover across a ruined district · [H] climb a stepped pyramid to its summit landmark · [C] nesters in rubble hollows · [D] what broke here |
| trash_world landfill, weather_event scar, bloom_scar | pks:235-237; wt | spec / idea | [So] pickers on the trash mountain · [H] gas pockets, slides · [C] Hollowed growth at a bloom scar · [D] the old weather's wreckage |

### 2.9 Faction sites

Faction places are mostly working sites with civilians; every held place has defenders and a core (DESIGN.md:531). Body plans from ship-forms.md.

| Kind | Named | Today | Encounters (Proposed) |
|---|---|---|---|
| Vharn: vharn_outpost, vharn_yards, vharn_sam_site, garrisons, fortresses, war-hive (expedition) | pks:99; DESIGN.md:505, 516 | plan / idea | [C] garrison asleep in the honeycomb walls, waking by noise (20-alien r35) · [So] a toll demand anywhere in their land (DESIGN.md:1494) · [D] prisoners in the cell segment, for trade or left · [S] the growth front at the chain tips, thin walls · [C] the core deep and low, guarded · [H] a war-hive whose core can be hijacked |
| Kessari: kessari_works, kessari_spire, kessari_foundry (orbit), machine villages, relay spires | pks:99; sp:2781 | plan / exists | [So] machine villagers trading parts and repairs · [C] sentries on every spoke mouth if wronged · [D] identical modules in rotation; the best at the axis foot · [So] Kessari culling suspected carriers (DESIGN.md:1487), seen from the edge |
| Meridian: meridian_garrison, meridian_relay, meridian_research, meridian_railgun, stations, refineries | pks:99 | plan | [So] corporate staff, healing and repair for pay · [C] a quarantine burn in progress at the town next door · [S] checkpoint lines · [D] a relay's dish room |
| Ledger Exchange: exchange_depot, exchange_market, ledger_waystation | wl; sp:2781 | plan / exists | [So] traders, fold crystal and fuel, never hostile by accident · [C] guard ships if attacked · [So] an envoy console to mend standing · [D] goods from both sides of a feud |
| Freeholders: freeholder_farm, frontier_base, settlements | wl | plan | [So] militia at the gate; a safe place to respawn · [C] a water feud with the next valley · [So] tribute to a stronger faction being stacked at the pad |
| Carrion Reavers: reaver havens in ice asteroids, scrap forts, reaver_roost, ice_haven, reaver_cache | DESIGN.md:505; sp | idea | [C] they don't ask, they take · [So] black-market trade if friendly · [D] buried treasure caches · [So] a hostage cage, a ransom · [C] a fighting pit |
| Husks: dens in ordinary places, infested freighters, Husk ships crashed into settlements, consumed-world places | DESIGN.md:28-32, 1465 | plan (dens) | [S] a light den: one Husk in a back room, a faint vein · [C] a severe den: masses room after room; burn them out · [So] silent carriers in a town's queue · [H] open helmet in a den kills fast · [D] masses showing the world's own people (decisions.md:355) · [C] a Husk ship crashed into a square, worms spilling out |
| Hollows: bloom-site places, hollow_basin, hollow_shore | DESIGN.md:24; wl | idea | [C] Hollowed wildlife · [So] shore towns at the edge of the growth trading masks · [H] spores carried on boots |
| occupiers, bonded labour, caste quarters, alien_cellblock, company_island | wl:66-70; sp G8 | idea | [So] a foreign force's checkpoint · [C] a resistance cell hitting the occupiers while you're there · [So] bonded aliens held as slaves; their keepers demand you move on · [D] cells and tally marks after a rising |

### 2.10 Alien, Precursor and native-built places

| Kind | Named | Today | Encounters (Proposed) |
|---|---|---|---|
| alien_hive_ruin, below_hive, alien_library, below_library, alien_cathedral | pks:100 | plan | [H] rooms for other bodies: tall steps, no landings (sfi 29) · [C] something living in the radial chambers · [D] the void at the centre · [S] shafts every 20 to 30 m as ways round |
| precursor_vault, vault_gate, gate_ruin, beacon trail end | pks:100; DESIGN.md:515 | plan / idea | [C] silent guardians dormant in niches, waking by their own senses (20-alien r57) · [H] one approach of 10 to 34 m (L52) · [D] the best item at the foot of the void · [C] Husks in the deepest layers · [So] a visitor centre built round it by the old tourists (sfi 26) |
| monolith, megalith_ring, ring_lock, alien_slipway, mound_city | sp:2842; wt | idea | [D] a shape that is never explained · [H] climbing the slipway · [So] natives living in the mounds |
| native creature-built: mound fields, lung mounds, galleries, cell clusters, lodges, hives, reefs, webs, bowers, shell wearers | 20-alien:353-431 | lesson | [C] the colony's soldiers at the many mouths · [S] crawl the galleries, sized for the builder · [D] a bower of sorted ruin litter (sfi 46) · [H] web lines between towers · [C] a wreck hermit wearing a hulk as a shell (sfi 44) |

### 2.11 Families named only as ideas (themes, layers, space-pois G1-G25, sci-fi-inspirations)

| Kind | Named | Today | Encounters (Proposed) |
|---|---|---|---|
| observatory, volcano_observatory, radio_mast_site, lighthouse, lone_beacon | pks:155; wt | spec / idea | [H] climb the 200 m mast · [So] a lighthouse keeper still lighting it (wl beacons) · [D] the dome's star charts · [C] a sniper on the mast |
| launch_rail, space_elevator_base, elevator_stump, fan_tower, drone_factory, ark_dome | wt; wl | idea | [H] the fallen cable across the land · [C] the drone factory still building, its drones on patrol · [So] an ark dome's sealed folk · [D] the elevator's base station |
| sunk_town, sand_filled_town (G11), dam_never_built (G12) | wt; sp | idea | [H] rooms full of sand to the door tops · [D] tag marks on doors · [C] nesters in drifted rooms · [So] one family who stayed |
| debris_camp, bone_dig_site, salt_works | pks:239 | idea | [So] diggers and their finds · [C] a claim fight · [D] bones of something huge |
| stage_drop_zone (G1), disposal_ground (G2) | sp:3271-3281 | idea | [So] a village living off spent stages · [H] a stage falls on schedule · [D] burnt hulks in rows |
| warning_field (G3), warning_stone (G4) | sp:3283-3293 | idea | [H] the descending ramp to a sealed hall · [D] pictograms growing plainer |
| sound_mirror (G5), radar_wall (G6), closed_city (G7) | sp:3295-3311 | idea | [D] far sounds at the mirror's focus · [S] the closed city's fence and towers · [So] its well-stocked stores, for those let in |
| fenced_quarter (G9), transplanted_town (G10) | sp:3319-3329 | idea | [D] showrooms with new stock · [C] guard posts still manned by machines |
| sea_fort (G13) | sp:3343 | idea | [C] pirates on catwalks · [H] rusted walkways |
| rendering_shore (G16), isolation_island (G19), lived_on_bridge (G21) | sp | idea | [So] the bridge town's toll · [D] a one-way ferry stage · [C] beasts at the bone bay |
| first_landing_site (G22) | sp:3397 | idea | [D] tracks that never fade · [So] heritage keepers |
| Simulated Voyage, Late Arrivals, The One Before You, Dummy Town, Perpetual Care, Sealed Believers (sfi 22-28), timber_fleet (sfi 37) | sfi:198-247, 307 | idea | [D] screens showing stars over a buried hull · [So] a pristine crew asking, by gesture, where the port is · [D] a failed base in your own blocks · [H] mannequins at every table · [So] trade through a hatch · [So] builders of wooden starships |

### 2.12 Infrastructure and flavour (not POIs, but met)

| Kind | Named | Encounters (Proposed) |
|---|---|---|
| roads, highways, rail lines, viaducts, bridges with fallen spans, tunnels | DESIGN.md:374 | [C] raiders lying in wait at a bridge pile-up · [So] a toll on a patched road · [H] a fallen span · [S] tunnel dark |
| power lines, pylons, transmission dishes, receiver fields, pipelines, buried conduit | DESIGN.md:374 | [H] a live dish beam, deadly to fly through · [So] a line crew · [C] nesters on a pylon |
| cisterns, open-pit mines, landfills, incinerators, desalination, cement works, quarries, arcologies | DESIGN.md:374 | [H] pit walls and haul roads · [So] pickers · [C] an arcology the size of a town, held floor by floor |
| abandoned vehicles, pile-ups, crashed flyers, derailed trains | DESIGN.md:374 | [D] small caches · [C] a pack under a bus · [S] cover |
| wayside stops, fuel_stop, fuel_depot, fuel_waystone, fuel_truck, inn_coach, inn_cart | pks:97 | [So] a fuel seller · [C] raiders at the forecourt · [D] tanks under the forecourt |

Rows above with fewer than four ideas take the rest from their nearest family (a sea fort from military, a sand-filled town from houses and shops).

### 2.13 Space stations, derelict ships and structures (space-pois.md section 6)

Space and derelict places run at about half the planet density (E2). Breached parts follow sealed-places-spec.md:103-109: nothing that breathes roams them; people are suited, machines work anywhere. Most space fights aim to disable and board (decisions.md:366).

| Family | Named | Today | Encounters (Proposed) |
|---|---|---|---|
| truss_station, broken_station | sp:2771, 2780 | spec / exists | [H] a torn module venting; doors in series hold the rest · [C] Reavers docked at one node, stripping it · [So] a keeper crew of three on life support, barely (wl life_support) · [S] crawl the tube between modules past a guard · [D] the hub's control room · [C] hull leeches on the solar wing |
| spin_ring, spin_drum | sp:2772-2773 | spec | [So] a ring that is a hotel, a nursery or a prison by role · [C] a front line across the ring, two groups (mixed occupancy) · [H] a spoke lift jammed · [D] the drum's tiny inner town |
| can_station | sp:2774 | spec | [S] cramped cans, one way through · [So] a lone hermit · [H] foil wrap failing, cold |
| bubble_garden, green_dome | sp:2775 | spec | [So] a gardener who trades fruit · [C] what the garden grew · [H] the dome cracking |
| aerostat, cloud_town | sp:2776 | spec | [H] a deck over nothing · [So] a town in the clouds trading gas · [C] gas-giant fliers round the envelope (DESIGN.md:459) |
| hollow_rock, comet_base | sp:2777-2778 | spec | [C] a Reaver haven hollowed out of an ice asteroid · [S] drilled halls · [D] the dock mouth's hoard · [H] comet's path brings it near a sun |
| orbital_highport | sp:2779 | exists | [So] traders and pads by the dozen · [C] a Husk outbreak on one arm (DESIGN.md:1549) · [S] baggage tunnels · [D] the gate's impound |
| meridian_relay, ledger_waystation, vharn_picket, kessari_foundry | sp:2781 | exists | [So] faction trade or a demand by standing · [C] picket guns · [D] relay logs as screens, no text |
| derelict_freighter, drifting_hulk, military_wreck | sp:2787-2789 | exists | [S] lurkers denning in holds, ducts and engine rooms (DESIGN.md:446) · [C] a rival salvage crew already aboard · [H] no gravity without power (decisions.md "Gravity needs power") · [D] cargo from a loot table · [C] a military wreck's turrets still live |
| generation_hulk | sp:2790 | exists | [D] cryo halls, lit rows and dark rows · [So] descendants who don't know it's a ship (D72) · [C] Husks in the deck sections |
| capsule_craft, escape_pods, Escape Pod Cluster | sp:2791, 2797; decisions.md:391 | spec / exists | [D] one occupant, long dead · [So] one alive, frightened · [H] tumbling pods to catch |
| scrap_raft, tug_train, lander_carrier, cycler_hull, drive_pack | sp:2792-2796 | spec | [So] a nomad raft town (D79) · [C] a broken tow's cargo claimed by two crews · [H] cables between pods |
| old_shipyard, orbital_yards, breaker_frame, box_works, mirror_works, tank_farm | sp:2803-2807 | exists / spec | [C] machines still building or cutting · [D] a hull in a bay, claimable · [H] cutting gantry live · [So] a yard crew for hire |
| mass_driver, mass_catcher, scoop_rig, tether_node, mining_outpost | sp:2808-2812 | spec / exists | [H] the catcher still catching · [So] miners at work (Kessari miners, DESIGN.md:1549) · [C] claim jumpers |
| relay_sat, sat_string, nav_buoy, beacon_mast, dish_array | sp:2818-2823 | spec | [D] a sat still counting for no one (number_sat) · [H] a mine buoy among the buoys · [So] a buoy with a box of spares |
| mirror_array, film_sheet, sail_rig, power_sat | sp:2824-2827 | spec | [H] a beam still sending power · [D] kilometres of silver rags |
| gun_platform, rod_rack, mine_buoy | sp:2828-2830 | spec | [C] a platform that fires on approach (real guns, crewed or machine) · [H] mine lanes · [D] claimable rods |
| vault_capsule, gate_frame, elevator_node, climber_car | sp:2831-2834 | spec | [D] a keystone room · [H] a climber car on its route · [C] guardians |
| ring_arc, swarm_panel, monolith, precursor_shell, bone_wreck | sp:2840-2844 | spec | [D] a real doorway section into rooms for other bodies · [C] guardians · [H] scale itself |
| wreck_field, debris_shell, flotsam_field | sp:2845-2847 | exists / spec | [C] salvagers contest the field (decisions.md:365) · [H] debris on fixed tracks · [D] pickups |

**DESIGN.md 5's space catalogue and expeditions** (DESIGN.md:503-518): ghost ships with ultra-rare crates ([S] lurkers, [D] the crates, [C] whoever came first) · repairable derelict stations ([H] restore power and air, [So] squatters who say it's theirs) · heavy capital ships ([C] crewed decks, kill a gunner and a turret goes quiet) · mining convoys with tug ships ([So] trade, [C] Reaver raid on them) · distress beacons ([So] someone really there; or [C] a lure by real raiders, D50) · beacon trail, war-hive, sealed gate, core graveyard ([H] radiation, [C] hive core, [D] ancient derelicts in the disc).

### 2.14 Space themes (space-pois.md sections 4 and 5): one hook each

Each theme rolls a role onto a structure family above and takes that family's encounters; the hook here is its own signature encounter (Proposed).

**Exodus (A):** last_boarding: a queue of skeletons at a gate, one keeper still checking tickets · holding_pattern: ships circling with no ground slot; one answers your lamp · lifeboat_raft: cabins tied together; squatters in a few · rush_ark: bow wrecked, survivors live in the stern · lottery_ring: two doors from one hall; who went where · caretakers: keepers who kept the light on · decreed_orbit: tidy ruin, machine cleaners still on rounds · second_wave: they came back, armed and wary · empty_cradles: berths of a fleet, scavengers nesting · slow_drain: a shrunk station, the last few in one module · timetable_ferry: a ferry docks on time; board it · jettison_trail: a line of dropped goods; pickers race you.
**Plague (B):** waiting_berths: quarantine berths, someone still waiting · cordon_line: guns facing down, still crewed by machines · plague_hulks: Husks in the sick bays · clean_orbit: six airlocks to pass · shroud_field: the dead given to the sky · zero_g_vats: vat shapes · dead_man_lab: rigged to leave on its own clock · nursery_ring: kept warm for no one · mercy_ship: open, staffed by carers · solitary_crew: doors welded from inside · soft_station: kept its air, and something lives in it.
**War (C):** alert_fleet: sealed warships, sentries awake · frozen_battle: two fleets mid-charge, salvage between them · strike_line: bombardment platforms · siege_ring: they starved up here · mine_shell: marked lanes only · one_shot_target: a hole right through · prison_hulk: doors stayed shut, prisoners still inside · residency: a governor's orbit · treaty_station: two of everything, two crews · decoy_fleet: mostly paint, one real gun · slow_war: two machines still fighting · red_deck: the crew rose; the mutineers hold the bridge · reaver_roost: hostage cage, fighting pit · launch_watch: one job, still watching · divided_station: a wall down the middle, two sides · refit_for_none: machines took out the stairs.
**Orbit failed (D):** cascade_shell: debris shell to fly through · cut_cable / live_cable: the climber still runs · ring_arc · falling_star: comes down on a date · graveyard_shell: retired hulls in rows · power_sat: still sends · arrivals_hall: only the luggage came through · drive_scar: a ball of nothing · evening_train · thrown_station · flash_shadows · reactor_parking: parked hot · eaten_smooth · the_undertaker: a tidying machine, fuel gone.
**Work (E):** unfinished_keel · breakers_orbit: cutters at work · catcher · scoop_rig · fuel_stop: a light on top, a seller · ring_camp: ice cutters · sky_refinery · overflow_plant · company_orbit: doors one way, bonded crews · cold_vault · rotovator · quarried_moon · picket_line: strikers who never stopped, they block you.
**Commerce (F):** sky_hotel · sky_sign · free_port: open for business · customs_house: it still wants your token · sky_circuit · pilgrim_orbit · pirate_sat: music from a dead relay · museum_orbit · school_station · orbital_zoo: escaped animals in sealed worlds · sky_sculpture · impound_orbit: clamped ships to claim.
**Low-tech skies (G):** founder_carrier · small_god: a relay worshipped from below · national_capsule · second_space_age · iron_shell · watcher_post: they never went down · sky_landlord · frontier_buoy · trader_anchorage · cargo_sky · sky_lords: tribute to the gods upstairs · patch_town.
**Gardens and climate (H):** stuck_mirror · sun_shade · ice_tow · weather_platform · terraform_tender · green_dome · cold_seed · great_eye · untouched_sky · survey_globe · rock_catchers · air_thief · sky_granary: grain over a starving world, guarded.
**Strange and quiet wrong (I):** longer_inside · set_table: warm, lit, no one · the_walkers · twin_station · repeating_dock · dead_air · bloom_hulk · sorted_field · long_sleep_vault · wrack_line · mute_mind · clone_stack: one face, many bunks.
**Added (J):** relabelled_station · number_sat · sky_micronation: a border and a stamp at the dock · first_passenger · chop_shop: thieves' workshop · ice_filled · dead_hand · blackout_station · cloud_town · sunk_in_cloud.
**Deep space, this system (Part 1):** feud_line · company_rock · trojan_warehouse · lost_property · stalled_train · relay_chain · comet_rider · sun_tap · shade_station · arrival_gate · outward_line · muster_point · cycler · shatter_wake · black_yard · claim_rush: claim jumpers · hermit_rock: one lit window · continuity_vault · sail_graveyard · ice_haven: Reavers at home · vharn_beachhead: they've arrived · relay_spire: Kessari · reclaim_fleet: Meridian · priced_wrecks: a dealer · rock_homestead: a family · old_lane · system_quarantine · fold_scar_port · empty_orbit_memorial · mouth_tollhouse: a toll · hazard_light · pushed_rock · sun_burial · listening_post · star_bridge · keep_out_rock · plugged_mouth · world_bridge.
**Deep space, own story (Part 2):** lost_yacht · two_pilots · survey_dig · reaver_cache · second_victim: the salvage crew didn't leave either · nest_hulk: holds full of eggs · maroon_rock · night_market · rock_arena · drift_monastery · patient_builder · time_capsule · gravity_lab · test_range · false_distress: a lure by real raiders · last_call: someone really out there · dead_money · archive_barge · circus_ship · open_cells · rock_eater · leviathan_fall: what eats the giant · whaler_ship · ring_grazers · rock_crash · blind_harbour · nebula_garden · magnet_wreck · bloom_nest_ship · nose_in_circle · storm_chaser · film_lot · carved_rock · slow_fire · funeral_fleet · ice_carrier · farthest_hut · long_clock · dead_ground.
**Passing through (Part 3):** misjump_liner · neighbour_refugees: a mass on one hull · yellow_ghost: don't let it dock (Husk ship) · generation_passing · sleeper_coast · rogue_station · foreign_comet · transit_fleet · convoy_stop: traders · pilgrim_fleet · nomad_raft · station_on_the_run · broken_tow · old_probe · flotsam_spill · route_keeper · spill_from_afar · half_arrived · ash_ship · envoy_barge · seed_fleet · wandering_dock: repairs while you wait · bottle_buoys · still_on_approach.
**Older than the collapse (Part 4):** ring_fragment · pointing_beacon · shell_monolith · swarm_remnant · star_nudge · first_voyage · titan_hull · sealed_rock · fossil_reef · orrery · tally_stone · dead_gate · drift_cathedral · elder_battlefield · sentinel_ring: guards of nothing · lost_founders · great_work · first_door · passing_glimpse · nested_shell · accretion_tomb · pulsar_clock · pole_lantern · lattice_of_stones · big_visitor: it doesn't care that you're here.

Themes listed bare take their family's encounters and their own "Inside:" line in space-pois.md as written.

---

## 3. New kinds to consider (Proposed)

Each was searched with `tools/docfind.py` on 22 Dec and found in no doc (0 hits for the term given). Each is built from programmes and parts that exist (F10's rule).

| New kind (term searched) | Why it adds to play | Encounters (Proposed) |
|---|---|---|
| **Envoy compound** ("embassy") | A faction's foothold in a town that isn't theirs; makes faction relations visible on the ground | [So] mend standing in person at a faction's door · [C] a mob at the gate wants the envoys out · [S] the compound's archive by the back wall · [So] two factions' compounds facing across one square |
| **Tribunal hall** ("courthouse", "tribunal") | Who judges on a world shows who rules it; robbery and its memory (DESIGN.md:1497) get a place | [So] a trial in session, the crowd silent · [D] the dock and the gallows yard behind (found dressing, never played live) · [C] a prisoner's friends break in while you watch · [So] a judge-leader to trade with |
| **Cook house** ("drug lab") | Cyberpunk and gang worlds get a working den with its own hazards | [H] fumes in a sealed room · [C] gang guards who shoot first · [S] the runners' back door · [So] buy the product, or not |
| **Distillery or brewery** ("distillery", "brewery") | Low and mid tech worlds' everyday industry; drunk mood exists (DESIGN.md:1445) | [So] a drunk crowd at the tap room · [C] raiders after the barrels · [H] stills that run hot · [D] the cellar's old casks |
| **Film backlot** ("film studio"; space has film_lot D67) | Fake streets beside real ruins; a strong creep with an ordinary reason | [H] false fronts hiding nothing · [S] the sound stages' dark · [C] a gang using a fake town as a range · [D] props mistaken for weapons |
| **Courier relay post** ("relay post") | A chain of posts along old roads ties towns together without simulating traffic | [So] couriers swapping mounts and news by gesture · [C] riders who rob couriers · [D] the sealed mailbag (sfi 42's Last Round) · [So] buy passage with the next courier |
| **Claims office and salvage camp** ("claims office", "salvage camp") | Contested salvage (decisions.md:365) gets a ground home beside a big wreck | [So] stake a claim by paying the camp boss · [C] claim jumpers at dusk · [H] the wreck's live reactor deck · [S] cutters working where you want to be |
| **Cliff dwellings** ("cliff dwelling") | Vertical homes in a canyon wall; climbers and ladders matter (DESIGN.md:447) | [H] ladders and ledges, a broken rung · [C] fliers nesting in empty rooms · [So] a hamlet that pulls its ladders up · [D] the top room's store |
| **Labour market** ("labour market", "slave market") | Bonded labour and slave raids already exist (wl:67-68, DESIGN.md:1487); the grim trade gets a place, shown without comment | [So] work gangs bought and sold; the sleeper is a visitor and may only watch, trade or leave · [C] a rising among the bonded · [S] the pens' guards' rounds · [D] tally marks on the walls |
| **Husk screening station** ("screening station") | Scanners exist as dressing (DESIGN.md:28); a standalone post makes carriers a road encounter | [So] queue at the arch; a carrier is pulled aside · [C] the carrier breaks and the queue scatters · [S] the smugglers' way round the arch · [H] the arch fails and nobody can tell |
| **Prisoner exchange point** ("exchange point") | Two holders meet on neutral ground; a tense standoff with a real chance of violence | [So] two sides, captives between, the trade by signal · [C] one side breaks the truce · [S] a third party watching from the ridge · [So] the sleeper as the go-between |
| **Conscription office** ("conscription office", "recruiting") | Conscription is one faction relation (DESIGN.md:1486); shows it in a town | [So] lines of the town's young, guards at the door · [C] families resisting · [D] the roll on screens, pictograms only |
| **Tithe barn** ("tithe barn") | Tribute crates exist (DESIGN.md:1495); a barn where a town's tribute waits for the shuttle | [So] tribute stacked for collection · [C] the collectors land while you're there · [S] rob it and the town pays for it · [D] what the town gave up |
| **Fire lookout** ("fire lookout") | A small high point on wooded worlds; a keeper and a view | [So] a lookout keeper sharing the view · [H] the cab in high wind · [C] fliers at the cab · [D] the map board with marks |
| **Weather station** ("weather station") | Weather is simulated (decisions.md:405); a small post whose instruments still turn | [H] a storm arrives untelegraphed while you're on the mast · [So] a keeper reading dials for a town · [D] the instrument hut |
| **Fence's den** ("fence shop") | Stolen goods need a buyer; robbery's cost meets a quiet market | [So] sells what you robbed, no questions · [C] the owners come looking · [S] the back room |
| **Chain ferry crossing** ("chain ferry", "ferry crossing") | Rivers and roads meet; a slow crossing is a choke | [So] a ferryman's fee · [C] raiders waiting mid-river · [H] the chain parts |
| **Seaplane base** ("seaplane") | Ocean and lake worlds' small air port | [H] floats half sunk · [So] a pilot for hire · [C] a gang's moorings |

---

## 4. Factions as a wild card (Proposed)

The owner (22 Dec): factions on the planet "can act as a wild card to things we might encounter". Proposed: a world's present factions and presences (world-layers.md:528-570) are a **modifier rolled over each place's own encounters**, not a second set. The same place reads differently by who is on the world and their relation to it (DESIGN.md:1486: one relation per faction and settlement).

**How it rolls (Proposed).** After a place picks its holder and state, each faction or presence on the world may touch it once, by distance from its territory and its temper:

| Touch | What it adds at the place | By whom, mostly |
|---|---|---|
| **Holds it** | The holder's roster and roles; three rings if a faction (E5) | Any faction; gangs, warlords, water lords |
| **Raiding it** | A fight under way when you arrive; loot on the raiders' side | Reavers, gangs, Vharn, Husks |
| **Salvaging it** | A crew stripping it; contested salvage (decisions.md:365) | Reavers, Kessari, debris diggers, Meridian reclaimers |
| **Hiding in it** | Someone keeping out of sight: smugglers, a resistance cell, deserters, refugees | Smugglers, resistance, refugees |
| **Arriving mid-visit** | A patrol, tribute shuttle, sky patrol or clearance lands while you're there (DESIGN.md:1489, 1522) | Vharn, Meridian, Reavers |
| **Demand at the door** | A toll, tribute or tithe by standing and strength (DESIGN.md:1493) | Vharn anywhere, Meridian at checkpoints, Freeholders at gates, Reavers without asking |
| **Aftermath** | What they did before you came: quarantine marks, a burned village, hangings, mass graves (DESIGN.md:1489) | Any, by its logic (DESIGN.md:1487) |
| **Trading there** | A trader or leader to deal with | Ledger, Freeholders, Kessari |
| **Wanting it** | A delegation surveying it, a claim flag, a clearance on the way | Meridian, Vharn |

**Rules it keeps (Proposed).** It never adds anyone from nowhere: a touch is a group placed with the place, or an arrival on the world's own clock, as the encounter director already does (DESIGN.md:1549). The rim has no factions but Vharn scouts later (DESIGN.md:34); there the wild card is gangs, survivors and creatures. Husks never lead (F10 "one kind of holder"), but their degree sets carriers anywhere. Most visits get no touch at all.

**Worked examples (Proposed):**
1. **An abandoned mine, Kessari on the world.** Its own: creatures in the sump. Wild card, salvaging: a Kessari crew cutting the headframe for parts. Neutral to friendly, they trade; harm one and the crew turns. Below, the creatures don't care who's who.
2. **A survivor town, Vharn and Meridian on the world.** Its own: market, leader, drum fire. Wild card, arriving mid-visit: a Vharn tribute shuttle lands at the pad and the town stacks crates. Pay, watch or fight; the town remembers whichever. If Meridian holds the next valley, their checkpoint stands on the road out.
3. **A ruined tower, gangs and resistance.** Its own: a sniper perch on the 20th floor. Wild card, hiding: a resistance cell lives two floors below the perch; both shoot at occupiers, and either may take the sleeper for one.
4. **A crashed freighter, Reavers overhead.** Its own: lurkers in the holds. Wild card, salvaging and arriving: a Reaver crew working the hold when you land; their gunship's sky patrol circles back if they call.
5. **A hospital, a Meridian quarantine.** Its own: a clinic, Husks in isolation. Wild card, aftermath: quarantine marks on the doors and a burn pit in the car park; Meridian's patrol watches the road.
6. **A derelict station, Ledger and Husks.** Its own: a keeper crew on life support. Wild card, trading: a Ledger trader docked at one node. Husk degree: one of the keepers is a carrier.
7. **A shopping centre, warlords.** Its own: a market inside, stalls in the spine. Wild card, demand at the door: the warlord's men take a toll at the car park entrance; a rival gang holds the far anchor.

Alien peoples (alien-peoples.md) change how a touch looks, never what it is: squat-landers' patrols on ramps, not ladders; a Vharn garrison in carapace segments.

---

## 5. Doc conflicts found

**Settled by the owner, 22 Dec** (decisions.md "Six doc conflicts settled"): 1, 3, 4 and 5 fixed in the docs as proposed; 2 replaced by fuel containers that blow; 6 left as it is, with an SOS encounter added to F49.

1. **"Traps" in dungeons** (DESIGN.md:506: "Multi-room fights, traps, a boss room") against no proximity sensors and no triggers (place-patterns.md:791-792; decisions.md:421). Nothing defines a trap that fires without a trigger. Likewise space-pois.md D39 reaver_cache "Hidden, and trapped". Planning to rule: drop "traps", or define them as hazards that act on harm only.
2. **Fuel tanks that blow.** 19-rimworld-lessons.md:224 keeps "a volatile fuel tank in a room, which blows on damage"; place-patterns.md:797 drops it ("not an owner-asked feature").
3. **Late Arrivals has "a few lines"** (sci-fi-inspirations.md:209) against no dialogue (decisions.md:471).
4. **Sealed Believers uses "door locks"** (sci-fi-inspirations.md:244) against no locks (decisions.md:417); it fits only as a barred settlement (decisions.md:419).
5. **Space creatures "reach the player as encounter-director spawns"** (DESIGN.md:459) sits uneasily with "every enemy is there from the start" (decisions.md:421); the director's events are arrivals near players, not spawns inside places, so it may stand, but the word "spawns" invites the wrong reading.
6. **"Rescue"** in DESIGN.md:1550 ("loot, rescue, board or ignore") and space-pois D51 last_call against "Sleepers are visitors, never free anyone" (decisions.md:374). Helping is fine; any framing as liberation is not.

---

## 6. High-tech places (Proposed)

The owner (22 Dec): "What counts as high tech? Things with core-structure tech?" **Proposed answer: yes.** The high band is "the game's own level, the tech players build: hyperspace, teleporting, cloning, grav vehicles, fusion, spaceports, maglevs, skyways, arcologies, space elevators" (DESIGN.md:372). So a high-tech place is one built from the player's own blocks, devices and a core: everything in it is something the player can take, break, repair or hijack. Devices come from the component directory (`tools/components.py`, read 22 Dec), never from memory.

**What the code allows today.** Generated places keep their own block set and can't yet hold structure blocks: "POI cryo rooms keep the deco `cryo-pod` until places can hold structure blocks" (components.py, cryopod row); moving places onto the player's shapes is a final task (decisions.md:488). Updated 22 Dec (root-fix-tasks.md F10, "Each tech band pays in its own goods"): new high-tech kinds are built from the player's blocks and devices from the start, once the blocks are done (decisions.md "Blocks before POIs"); only converting today's old places waits for the final task. Faction stations and NPC ships already are core structures (DESIGN.md:1514).

**What high tech pays** (Proposed, from rulings): devices that break at a quarter health and need components to repair (decisions.md:84), so a high-tech place yields broken devices and the parts to fix them; any base can be taken by hijacking its core (DESIGN.md:488); unique gear is revealed by finding it, and the healing booth is unlocked by picking one up (DESIGN.md:1441; components.py).

**Why low and mid tech still matter** (the owner asked: "If high tech is where all the good stuff is at, then why bother looking through low-tech and mid-tech buildings?"). Proposed reasons, from rulings:
- **Every system must be able to build its way out by salvage or mining** (decisions.md:432), and the Sleeper tool salvages scrap metal, wiring, glass, plastics and rubble from any ruin (DESIGN.md:374). Low and mid tech places are where those raw materials, food, medicine, fuel and guns of the world's era come from (DESIGN.md:487).
- **Rarity matches the resource ladder** (DESIGN.md:463): high-tech places are rarer and better guarded (E5's three rings, cores, turrets), so they are a goal, not the first stop.
- **Many worlds have no high-tech ruins at all**: the pre-collapse band is rolled per world (DESIGN.md:370). On a low-tech world the best place is a mill or a keep.
- **People live in low and mid places**: trade, standing, a respawn point with Freeholders (DESIGN.md:1464), work and news are there, not in sealed labs.
- Proposed lever if that still falls short: give each low and mid kind one thing only it has (a seed vault's seeds, a library's atlas pages, a hospital's medicine, a mill's flour, a police armoury's guns), so a run through them has a reason beyond scrap.

**Pre- and post-collapse tech are independent** (DESIGN.md:370-371). Each kind below says how it plays when low-tech survivors live in a high-tech ruin.

| Kind | Docs | Status | Core devices it holds (components.py) | Pays | Encounters (Proposed) | Low-tech survivors living in it |
|---|---|---|---|---|---|---|
| **Spaceport, class A or B** (terminals, yards, refined fuel) | DESIGN.md:372; pks:84 | existing (type) | Core, command chairs, landing gear pads, generators, capacitors, fabricators, factory, cargo containers, comms array, turrets, shields, scanners | Pads, a claimable ship in a cradle, cargo, fuel in storage | [C] port guards and turrets in three rings · [So] pad fees and traders · [H] restore power to open the yard · [D] a ship in a cradle to claim by its core · [S] baggage tunnels · [C] Reavers stripping a hull | They camp in the terminal, use pads as fields, pray to the dead tower; they trade scrap they can't use |
| **Arcology** (a town in one building) | DESIGN.md:374; wl build arcology | named, unbuilt | Core per section, life support, generators, replicators, grav lifts, teleporters, doors, lights, healing booths | Replicators, life support, healing booths, a teleporter pair | [C] held floor by floor by rival groups · [So] a market floor under truce · [H] grav lifts dead, climb shafts · [D] a sealed sky garden · [S] service decks · [C] machine cleaners guarding the spotless zones | A village on three floors, cooking on fires beside dead replicators; the upper floors are taboo |
| **Skyway towers** (towers linked by bridges) | DESIGN.md:338 | named | Doors, grav lifts, lights, force field emitters on bridge ends | Routes over a ruined city; caches in the bridge lobbies | [H] a fallen skyway, cross on its stub · [C] a sniper holding a bridge · [So] a toll at a lobby · [S] a bridge's underside | Rope bridges strung where a skyway fell |
| **Maglev depot and line** | pks:159; wt | spec | Generators, capacitors, hover plates under the cars, doors | A car that still runs a loop; power parts | [So] a car still running empty (wl transit_loops) · [C] a gang living in a stopped train · [H] a live rail · [D] the depot's spares | Cars as houses; hand-pushed along the dead guideway |
| **Space elevator base** (and the fallen cable) | wl:661 | idea | Core, climber car, generators, comms array, cargo containers | A route to orbit if the cable stands; cable scrap if fallen | [H] ride a climber car · [C] whoever holds the base holds the way up · [D] the cable across a continent · [So] a toll for the ride | The fallen cable is a road and a wall; villages along it mine it for wire |
| **Fusion plant** | pks:90 | plan | Generators T3 to T4, capacitors, shields | Big generators, capacitors (emitters stay out of foot traffic, pks:29) | [H] radiation in the torus hall when running · [C] machines guarding the plant · [So] a town that buys power | A shrine to the dead ring; they live in the turbine hall and never go near the torus |
| **Clone farm** (and the clone world's places) | wl clone_farm; DESIGN.md:342 | idea | Cryopods (not built), life support, healing booths, replicators | Cryopods and healing booths | [C] many of one face (wl duplicates) · [H] vats on failing power · [D] rows lit and dark · [So] the clones' own leader | They bury the vats' dead and fear the lit rows |
| **Teleporter hub** (new, "teleporter hub" 0 hits) | none | new | Teleporters (built), generators, capacitors, doors | A linked teleporter pair to another site | [H] restore power; one end still works · [C] something came through and stayed · [So] Friendly standing opens faction teleporters (DESIGN.md:1474) · [D] where the far end lands | A pilgrimage to the hall where people vanished |
| **Grav-vehicle depot** (new, "grav depot", "hover yard" 0 hits) | DESIGN.md:372 names grav vehicles only | new | Hover plates, thrusters, RCS gyros, command chairs, landing gear, generators | A claimable hovercraft or two, parts to fix them | [C] a gang wants the same hovercraft · [H] power to lift the bay door (doors open by hand; the bay's need is power for the craft) · [D] a craft on blocks, broken, needing components · [S] the bays' gantries | Hulls as huts, hover plates as roofing |
| **Shield-dome town** (new, "shield dome" 0 hits) | none | new | Shield generators, force field emitters, generators, capacitors, life support | Shield generators and emitters | [So] a town alive under a failing field · [C] raiders waiting for the field to drop · [H] the field flickers in a storm, untelegraphed · [D] the generator house | The field long dead; its frame their wall |
| **Fabricator hall** (new, "fabricator hall" 0 hits) | none | new | Fabricators T1 to T3, factory, deconstructor, cargo containers | Fabricators and factory blocks, broken, to repair | [C] machines still printing, guarding their line · [So] a crew that prints for a fee · [D] half-printed things on the beds · [H] a deconstructor still running | Making nothing; pulling parts for knives |
| **Drive test stand** (new, "drive test" 0 hits) | none | new | Warp and fold drives T1 to T2, generators, capacitors, shields | A warp or fold drive, broken | [H] radiation from a drive left on (decisions: drives give off radiation) · [C] a faction guarding the stand · [D] the bunker log screens, pictograms only | They avoid it; the sick ones went too close |
| **Comms hub** (new, "comms hub" 0 hits) | wl telecom_exchange is mid | new | Comms arrays T1 to T3, scanners, generators | Comms arrays and scanners | [So] a broadcast still on air (wl broadcast) · [C] the faction that listens here · [D] what it hears | A wordless radio murmur they think is the dead |
| **Respawn hall** (new, "respawn hall" 0 hits) | cryopod row | new | Cryopods, life support, healing booths, core | Cryopods (a home point), healing booths | [D] pods with sleepers who never woke · [So] keepers tending pods for no one · [C] whoever claims the core claims the hall | A sleeping-place they guard and never use |
| **Faction core sites** already high tech: meridian_garrison, kessari_works, vharn_outpost, ledger stations, orbital_highport | pks:99; sp:2779-2781 | plan / exists | Cores, turrets, shields, scanners by role | A core to hijack (DESIGN.md:488) | See 2.9 and 2.13 | — |

Mid-tech places with one high-tech piece (Proposed, a cheap way to mix): a mid-tech town with one faction-built device house (a generator shed or a teleporter booth) shows the post-collapse band above the ruins, as DESIGN.md:371 allows.
