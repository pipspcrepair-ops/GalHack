# High-tech infrastructure and high-tech cities (research, proposed)

**Everything here is a PROPOSAL.** Nothing is ruled. Every list is examples, never a fixed set (owner, 21 Dec, decisions.md:212: "THESE SHOULD NOT BE CONSIDERED AS FIXED RULES"). Planning reviews; the owner picks.

The ask (22 Dec): "have an agent brainstorm high tech infrastructure first. High tech cities don't necessarily have to be a repaint of mid-tech ones we have today." Earlier: "What about pre-collapse high tech infrastructure? ... Grav lifts, floating highways, a whole bunch of stuff!"

Read for this: `tools/maker.py town` and `tools/maker.py planet` packets; DESIGN.md 4 (338, 344, 368-376); world-layers.md 4.2 infra rows (346-367); world-themes.md (453, 1345-1355); sci-fi-inspirations.md (4, 5, 10, group 2, group 3); space-pois.md (71, 113, 290, 758-778, 2748-2833); research/poi-encounters.md 6; place-patterns.md 1.8 and 3; floorplan-refs/24-cyberpunk-cyborgs-lessons.md rules 7-9; 12-layout-digest.md city/colony; decisions.md (cited per line); `tools/components.py` (44 rows, read 22 Dec); code on origin/main.

**Ground rule kept throughout** (decisions.md:367, DESIGN.md:372, poi-encounters 6): high tech is the player's own tech, built from the same blocks, devices and cores. Every piece below names devices from the component directory. Where an idea needs a device or system that does not exist, it says **new device** or **not built**, and that is an owner call.

---

## 0. The make flow, at city scale (CLAUDE.md steps 1 to 6)

1. **What is it?** Infrastructure (not a POI, DESIGN.md:374) and city forms (places). Rule sets: poi-kinds-spec.md, place-patterns.md; sealed-places-spec.md where the air is bad; craft-design-rules.md for any piece that is a core structure.
2. **What was it for?** Moving people and goods without roads; carrying power; holding air, weather and gravity; reaching orbit.
3. **Lessons.** place-patterns.md 3 (Rules T1, T2: high tech is chamfered, 6 m storeys, 2-4 m corridors, rooms median 88 m², shutters on every window, a core in 70-90% of held places). place-patterns.md 1.8 S6 (sealed city: arcology 60-200 m, atrium, bridges every third floor, lifts every ~40 m). 24-cyberpunk rules 7-9 (arcology is a megastructure; 0.2 g spans 2.5x; 2.2 g / 5 g: 4-6 / 3-5 storeys coreless; core-built places exempt). 12-layout-digest city/colony (Empyrion colonies 20-200 m, cover 30-40%, no stairs shown). cdda-mapgen 3 (networks first, places hang off them).
4. **Who and where.** Pre-collapse high band (DESIGN.md:370-372). Abandoned (intact and powered to collapsed) or in use by factions (decisions.md:367). Gravity sets the form (decisions.md:231-233). Air sets sealing (place-patterns 1.8).
5. **How big.** Under the 1,060 m crossing (decisions.md:331). Megastructures exempt from the gravity height cap (decisions.md:232). Coreless 30 storeys at 1 g (decisions.md:233). Colossal things are land (decisions.md:210, 283).
6. **What it contains.** Per item in section 3, walked against `components.py`.

---

## 1. What we have today

### Built (code on origin/main)

| What | Where | What it is |
|---|---|---|
| Maglev guideway | prototypes/planet-surface/src/Infra/InfraLayer.cs:863-885; src/World/Infra/InfraNetwork.cs:45-46, 1636 | A rail route on a high-tech world (`Profile.Before == High`) becomes a maglev. A 2.6 m composite beam, 7 m up on bridge spans, 0.8 m on ground; a pier every sixth segment. No cars, stations or power. |
| Maglev allowed long airborne runs | InfraNetwork.cs:635, 863-872 | The "mostly in the air" check skips maglevs. |
| Composite bridges and portals | InfraNetwork.cs:91; InfraLayer.cs:516 | High tech changes the material only. |
| High-tech highways | InfraNetwork.cs:231 | Concrete surface, same as mid. A repaint. |
| Pylon grid | src/World/Infra/PowerLines.cs:25, 100 | 30-50 m steel pylons on mid and high worlds alike. |
| Core devices | components.py | Grav lift (2×2×2, decisions.md:132), teleporter (booth, decisions.md:181), force field emitter (seals while up, decisions.md:220), shield generators T1-T3, hover plates T1-T3, thrusters, generators, capacitors, solar T1-T3, life support, replicators, healing booth, comms array, scanners, Weather Forecast block, cargo, fabricators, turrets, doors, ladders, lights. |

So: **one high-tech network is built (the maglev beam), and high-tech cities are mid-tech cities in another material.**

### Named, not built

| Name | Where named | State |
|---|---|---|
| Skyways and ring roads | world-layers.md:355 (`net skyway`); DESIGN.md:338, 344 | No network code. |
| One great maglev line | world-layers.md:354 (`net maglev`, maglev_depot, monorail_station) | Beam only. |
| Sealed tubes and rover routes | world-layers.md:366 (`net tube`) | Not built. |
| Trains on empty loops | world-layers.md:515 (`running transit_loops`) | Not built. |
| Fallen space elevator | world-layers.md:661 ("off nothing reads it"); space-pois.md:758-778, 2833 (`elevator_node`, `climber_car`) | Not built. |
| Gravity pockets | world-layers.md:451 (hazard unbuilt) | Not built. |
| Arcology | world-layers.md build row (off list, layer-coverage.md:19); place-patterns.md:268; 24-cyberpunk rule 7 | Not built. |
| Terraformed / half terraformed | world-layers.md:212-213 | Modifier only. |
| Weather engine | world-themes.md:453, 1352 | POI name only. |
| Launch ramp / mass driver | sci-fi-inspirations.md 5; space-pois.md:113 | Idea. |
| Orbital mirror, orbital ring, sunshade | sci-fi-inspirations.md 10, group 2 | Sky ideas. |
| Aerostat town | space-pois.md:2776 | Family spec. |
| Local fields (gravity, air, heat) | sci-fi-inspirations.md group 3 | Not built; the base many ideas below need. |
| High-tech places | research/poi-encounters.md 6 | Spaceport, arcology, skyway towers, maglev depot, elevator base, fusion plant, clone farm, teleporter hub, grav depot, shield-dome town, fabricator hall, drive stand, comms hub, respawn hall. **Not repeated below; built on.** |

---

## 2. How a high-tech city differs from a mid-tech one

### The organising ideas (Proposed)

- **Power is the spine, not the road.** A mid-tech city hangs off its streets. A high-tech city hangs off its power: generators, capacitor banks and solar. Every device draws from capacitors (decisions.md:68). Where the power ran is where the city was. Read the city by its power, and its ruin by where power is left.
- **Movement is three-dimensional.** Grav lifts, hover craft and teleporters do the work of streets. The ground carries little traffic. Streets shrink to service lanes and plazas.
- **Levels, not blocks.** The city is stacked: a ground deck (service, freight, the undercity), a walking deck, sky bridges, roof docks. A mid city spreads out; a high city piles up and leaves land between.
- **Fewer, bigger buildings.** Rooms three to four times larger (place-patterns.md 3). One arcology is a district.
- **Sealed by default where air is bad, sealed by choice elsewhere.** Force fields roof plazas. Pressure doors in series. Shutters on every window (Rule T2).
- **Gravity is local.** Core structures make their own gravity (decisions.md:214) and are exempt from the gravity height cap (decisions.md:231). On heavy worlds this is the only way to build tall. On light worlds everything is tall.
- **Land is edited, not followed.** Terraced pads, cut mountains, held weather, kept sea levels. Mid roads follow the land; high tech flattens it or floats over it.
- **No cars, so no car infrastructure.** No car parks, petrol stations, traffic lights or highway sprawl. Instead: pads on tower sides, hover bays, teleporter halls.
- **Every building has a core.** So a district can be hijacked like a base (DESIGN.md:488). Taking a city is taking its cores.
- **Ladders are the emergency way** (decisions.md:132). Every grav shaft has a ladder well beside it. In ruins the ladders are the routes.
- **Lights are in the walls.** Strips and panels (place-patterns.md 3). From far off a working city glows in lines, not points.

### What it looks like

- **From orbit, working:** lit lines (maglev spines) joining bright knots (arcologies); shield bubbles as pale discs; a tether rising; a green ring of terraformed land round a dead plain.
- **From orbit, fallen:** the lines go dark in stretches; a long dark scar where a floating highway or sky dock came down; a cable lying round the equator (space-pois.md:758); brownout flicker on the night side.
- **Ground level, working:** shade under decks; quiet; few people on the ground; guideways and bridges overhead; plazas under force-field roofs; pads at every height.
- **Ground level, fallen:** the ground deck is buried in what fell from above. Rubble ground cover (decisions.md:209). Hover cars stacked under the docks. A city that rots from the top down.

### How gravity and air change it (Proposed, from the rulings)

| World | Form |
|---|---|
| 0.2 g, open air | Spire forests. Coreless towers past 30 storeys (decisions.md:233). Bridges 2.5x the 1 g span (24 rule 8). Long sky bridges, thin needles, few grav lifts (you can leap). |
| 0.2 g, airless | Domes and spires on the surface, most volume buried (place-patterns.md S5). Tubes between. |
| 1 g, open | Arcology clusters, deck cities, linear cities. Coreless to 30 storeys; megastructures past it. |
| 1 g, foul or thin air | Force-field plazas, shield-dome districts, sealed tubes. |
| 2.2 g and 5 g | No skyscrapers coreless (decisions.md:231). Tall only as core structures with their own gravity. Otherwise pit cities, dug-in districts, wide low halls. Squat-landers climb by ramps and lift platforms, never stairs or ladders (24 rule 8). |
| Thick air | Aerostat towns (space-pois.md:2776). Sky docks low. |
| Sea worlds | Platform cities on hover plates or pylons; tide locks. |

### City forms (Proposed; examples, not a fixed set)

Each: plan, why, where, how it reads, how it falls.

**A. Arcology cluster.**
- Plan: 3 to 7 megabuildings, each a district (place-patterns.md:268 gives 60-200 m on sealed worlds; megastructures may stand taller on open ones, under 1,060 m). Joined by skyways at 2 to 4 heights. A maglev station in each base. Open land between: parks gone to forest, farm belts, wild.
- Why: concentrate people, free land. The opposite of sprawl.
- Where: 1 g and light worlds; sealed versions on bad air.
- Reads: a few giant shapes on an empty plain. Skyline of 5, not 500.
- Falls: skyways drop between them; one arcology dark, one flickering. Fits "a few enterable, the rest shells" (decisions.md:212) without rows of filler towers.

**B. Deck city (stacked).**
- Plan: a walking deck 20 to 40 m up on pylons over the whole old ground; towers rise through it; the ground below is service, freight and the undercity. Grav lift towers join the levels.
- Why: separate people from freight; make new flat ground over rough land.
- Where: 1 g, rough or flood-prone ground; over old mid-tech ruins (a high-tech city built on a mid one).
- Reads: from the ground, a ceiling; from above, a second landscape.
- Falls: deck sections fall in on the undercity. Holes of daylight. The undercity becomes a canyon maze.

**C. Linear city.**
- Plan: one maglev spine 10 to 60 km long. City 1 to 3 blocks wide on each side. A station every 1 to 2 km, each with a small centre. Land beyond is wild or farmed to the edge.
- Why: everyone is minutes from the line. No roads needed.
- Where: any gravity; along valleys, coasts, a ridge line, round a world's twilight band on a tidally locked world (DESIGN.md:334).
- Reads: from orbit, one lit thread. From the ground, a wall of buildings ending in open land.
- Falls: the spine breaks into stretches; each stretch becomes its own village. Reuses the built guideway (InfraLayer.cs:863).

**D. Teleporter archipelago (no roads at all).**
- Plan: buildings and small clusters scattered over a region, each with a teleporter hall. No roads, no rail between them. Freight by hover craft only.
- Why: when teleporting is cheap, distance stops mattering. People live where the view is.
- Where: any world; strongest on rough land (mountains, islands, canyons).
- Reads: a villa on a peak, a tower on an island, a hall in a gorge, nothing joining them. Eerie: nothing leads anywhere.
- Falls: you can see the next site but must cross wild land to reach it. A powered hall may send you to a dark one (section 4).
- Cheap: the network planner skips roads between these places.

**E. Shield-bubble district grid.**
- Plan: districts each under a shield bubble. Bubbles must not touch or both burst (decisions.md:129, 135). So the city is a pattern of spheres with gaps. The gaps are where weather, creatures and raiders reach: the streets of this city are the spaces between bubbles.
- Why: storm, meteor or war worlds.
- Where: stormy, hostile, bombarded worlds.
- Reads: domes of pale light, linked by roofed walks across the gaps.
- Falls: one bubble down, its district open to the sky; a neighbour still up. Raiders camp at the edge of a live bubble, waiting.

**F. Elevator foot city (tether town).**
- Plan: radial round a space elevator base. Cargo yards in rings, a maglev out to the region. Anchor blocks on the outer ring.
- Why: the way to orbit pays for everything.
- Where: equatorial, 1 g and light worlds (heavy worlds use rockets, space-pois.md:113).
- Reads: a cable rising from the middle to out of sight.
- Falls: the cable down across the land (world-layers.md:661); the city cut in two by it.

**G. Sky city on hover plates.**
- Plan: a core structure in Hover mode holding over a sea, swamp or canyon. Moored by anchors at the shore. Decks, pads, a hanging undercity.
- Why: no ground to build on; or ground that floods.
- Where: sea, swamp, lava-sea and canyon worlds.
- Reads: a slab city over water, its shadow on the waves.
- Falls: it sits down when its capacitors empty (Hover drops, decisions.md:88). Half drowned, tilted on a reef, or broken over a canyon's walls.
- Variant: **a wandering city** that crept over the land to stay in a season or ahead of the dawn on a slow-turning world. Its tracks are a scar. It stopped where its power ran out. (Needs day length, DESIGN.md:348 "later".)

**H. Pit city (heavy worlds).**
- Plan: shafts and terraced pits dug down 100 to 300 m. Grav lifts in the shafts; ramps for squat-landers. On the surface, only domes, radiators and pads.
- Why: on 2.2 g and 5 g, depth is cheaper than height (decisions.md:231).
- Reads: from above, round holes with light in them.
- Falls: shafts become pits when the lifts die; water or dust fills the bottoms.

**I. Cliff city.**
- Plan: built into an escarpment or canyon wall. Grav lifts up the face; pads on ledges; skyways across the canyon.
- Why: shelter, defence, a view; land below left wild.
- Reads: lights in a cliff.
- Falls: the skyways across the canyon go first; ledges cut off.

**J. Spire forest (light worlds).**
- Plan: needle towers 200 to 900 m, close together, linked by bridges at many heights. Almost no ground plan.
- Why: 0.2 g lets coreless towers stand taller (decisions.md:233).
- Falls: towers lean on each other; bridges hang from one end (must rest on something: nothing floats).

**K. Dome cluster (airless and foul worlds).**
- Already in place-patterns.md 1.8 S6. High-tech version: force-field domes, not glass. Up, they seal; down, the dome frame stands empty to the sky (decisions.md:220).

**L. Terraform camp city.**
- Plan: a work city at the hub of a terraforming grid (world-layers.md:212-213). Belts of green radiate along the pylon lines.
- Falls: the green shrinks back to the pylons; the camp sits in a ring of dead ground.

**M. Platform sea city.**
- Plan: decks on deep pylons or hover plates across a shallow sea, joined by floating highways.
- Falls: the floating links drop; the platforms on pylons stand as islands.

---

## 3. Infrastructure kinds

Format per item: **what** · **built from** (components.py) · **working** · **abandoned, still powered** · **fallen** · **pays** · **plays** · **scale**. All Proposed. "New device" means none exists.

### 3.1 Movement

**Maglev spine** (built today as a bare beam; build on it)
- What: an elevated guideway with stations, cars and depots.
- Built from: the beam (InfraLayer.cs:863); cars as core structures in Hover mode on hover plates, generators, capacitors, doors, seats (poi-encounters 6); stations with grav lifts and ladders.
- Working: cars glide silent; strip lights along the beam.
- Powered, abandoned: an empty car still runs its loop (world-layers.md:515 transit_loops). It will hit you on the beam.
- Fallen: cars sat down where they stopped, on the beam or the ground under a fallen span.
- Pays: hover plates, capacitors, a car to claim by its core.
- Plays: a raised road you walk along the top of; a moving hazard; stations as shelters every 1-2 km.
- Scale: lines 10-60 km; stations 150-200 m long (poi-kinds-spec.md:159).

**Floating highway** (new; "floating highway" 0 hits)
- What: a road deck held in the air by hover plates in its underside, over water, marsh, canyon or a city.
- Built from: blocks, hover plates T2-T3, capacitors, solar T2-T3 on its parapets, lights. Anchored at each end to ground pylons, so it rests on something.
- Working: deck hangs level; lane strips lit; hover craft run along it.
- Powered, abandoned: it sags. Stretches whose capacitors emptied have dropped; stretches still fed by their own solar hang on. A stair of deck pieces, some up, some down.
- Fallen: a line of deck slabs lying in the marsh or wedged in the canyon.
- Pays: many hover plates and solar panels.
- Plays: a bridge that can drop under you at night when its solar stops (section 4); shoot a stretch's plates to drop it on what is below; a landmark seen from far off.
- Scale: segments 20-40 m, 8-16 m wide, 5-40 m up.
- Conflict to settle: hover plates ride low (DESIGN.md:986, decisions.md:54). A deck high up needs either a ride height we don't have or thrusters. Owner call: low decks only, or a high ride height for structures.

**Grav lift tower** (new; "grav tower" 0 hits)
- What: an open lattice tower of stacked grav lift blocks with a landing deck every 6-12 m. A city's stairs and lifts in one.
- Built from: grav lifts (2×2×2, cheap: decisions.md:83), blocks, lights, ladders in a well beside it (decisions.md:132), capacitors, a generator house at its foot.
- Working: LED struts lit (decisions.md:132); people drifting up and across.
- Powered, abandoned: some blocks lit, some dark. A dark block in a lit column is a gap you fall through.
- Fallen: lattice stands; the ladder is the only way.
- Pays: capacitors and generators (the lifts are cheap, so they pay little).
- Plays: a fast way up a ruin if powered; a fall hazard if half-powered; a landmark lit at night.
- Scale: 30-300 m.
- Note: "Yes, grav lifts in high-tech places" (decisions.md:303).

**Grav lane** (new)
- What: a horizontal tube of grav lifts between towers. A zero-g corridor you push along.
- Built from: grav lifts end to end, glazed blocks, lights, force field emitters at the ends.
- Working: people float across in a line.
- Powered, abandoned: works in stretches; where dark you drop to the tube floor and walk.
- Fallen: the tube hangs from one tower or lies across the street.
- Plays: crossing a gap between towers without a bridge to walk; fighting in zero g.
- Scale: 20-200 m long, 2-4 m bore.

**Skyways** (named, world-layers.md:355; poi-encounters 6 has the towers)
- Build on: a skyway net at 2-4 fixed heights across the city, so routes exist at height, not just bridges between two towers.
- Built from: blocks, force field emitters at bridge ends, lights, doors.
- Fallen: stubs at the same heights on every tower, all pointing the same way. You read the old net from the stubs.
- Plays: a high road over a ruined city; a sniper's lane.

**Teleporter network** (teleporter built; network idea new: "teleporter network" 0 hits)
- What: booths in halls, a booth per building or block. Every building's front door is its booth.
- Built from: teleporters (booth, decisions.md:181), generators, capacitors, doors, wayfinding signs to the teleporter room (decisions.md:115).
- Rule used: only sending needs power; the receiving end needs none (DESIGN.md:1586).
- Working: halls lit, people coming and going.
- Powered, abandoned: one hall still has power. It can send you to a dark hall, which can't send you back (section 4).
- Fallen: booths dark; the halls are rooms with a pad each.
- Pays: teleporters, generators, capacitors.
- Plays: one-way trips into the deep of a ruin; restoring power to a far hall to get home; a faction's working network (DESIGN.md:1267, 1474).
- Applying the player-network rule to ruins is Planning's reading; owner call.

**Hover craft docks** (new; builds on poi-encounters "grav-vehicle depot")
- What: landing gear pads on tower sides and roofs every 5-10 floors. Replaces car parks.
- Built from: landing gear (docking pads), lights, doors, cargo containers.
- Powered, abandoned: pads lit; a parked hovercraft or two on some.
- Fallen: hovercraft that fell from them piled at the tower's foot.
- Pays: hovercraft to claim, hover plates, landing gear.
- Plays: a way into a tower from the air; a treasure on the 40th floor.

**Sky tram** (new)
- What: small hover cars on a light guideway at roof height; a city loop.
- Built from: same as maglev at small scale.
- Plays: a loop round an arcology cluster; a car stuck between two towers.

**Vactrain tube** (new; "vactrain" 0 hits)
- What: a sealed, evacuated tube on pylons or buried, with capsules running inside.
- Built from: blocks, doors, life support at the stations, hover plates in the capsules.
- Working: capsules whisper past; no air inside.
- Powered, abandoned: the tube still holds vacuum. A sealed airless corridor across a breathable world.
- Fallen: breached; air inside; dust and creatures in it.
- Pays: capsules, hover plates.
- Plays: a vacuum hazard on a breathable world; a straight sealed route under a storm. Builds on world-layers.md:366 tube_links.
- Scale: 4-6 m bore, 10s of km.

**Freight glide line** (new)
- What: cargo containers on hover plates sliding along a low guideway between yards. Builds on world-layers.md conveyors row (360), high-tech version.
- Powered, abandoned: containers still arriving at a yard no one empties, piling up.
- Fallen: a line of containers along the route.
- Pays: cargo containers and what's in them.

**Pad fields** (new)
- What: fields of landing pads on terraced ground at a city edge, instead of airports.
- Fallen: wrecks sitting on pads; pads cracked.

**Hover lanes on the ground** (new; "hover lane" 0 hits)
- What: smooth composite strips with lane lights, no kerbs, no signs on poles, for hover craft only. Routes run straight across water and marsh (hover crosses them).
- Why: high-tech roads should not be repainted highways. Hover craft don't need grades or bridges over shallow water.
- Fallen: lane lights dead; strips cracked; routes plunge into lakes with no bridge (they never had one).
- Cheap: the planner lets hover lanes cross water with no bridge. A visible tell of a high-tech world.

### 3.2 Space links

**Space elevator** (named; poi-encounters 6 and space-pois.md 2833 have the base and node; build on)
- What: a cable from an equatorial base to orbit; climber cars on it.
- Built from: base: core, generators, capacitors, comms array, cargo; climber car: a core structure with seats, life support, doors. The cable: blocks near the ground, a far model above (space-pois.md:2833).
- Working: a climber rising, lit.
- Powered, abandoned: a climber parked part way up; reach it by grav lift tower or flight.
- Fallen: the cable across a continent (world-layers.md:661) as colossal land (decisions.md:210), minable for scrap, with places set into it (climber cabins, relay huts).
- Plays: a route to orbit if it stands; a wall across the land if it fell; whoever holds the base holds the way up.
- Scale: the ride crosses the 1,060 m crossing (decisions.md:331); the climb past it is a zone change, not a long build.

**Cable stumps under an orbital ring** (sky named in sci-fi-inspirations.md group 2)
- What: ground stations under a ring, each a tower 500-1,000 m tall that once met a cable down from the ring.
- Fallen: towers with nothing on top; the ring a line in the sky; pieces of it fallen as debris fields (decisions.md:209 rubble).
- Plays: a line of landmarks crossing the world, all the same height.

**Mass driver / launch ramp** (sci-fi-inspirations.md 5; space-pois.md:113; build on)
- Add: its capacitor halls. A driver needs huge capacitor banks, so the halls are the prize.
- Powered, abandoned: still firing ore pods on a timer at a catcher that broke (space-pois.md:906). Pods land kilometres away as small craters with ore in them.
- Plays: falling pods as a weather of their own downrange.

**Skyhook touchdown** (new; "skyhook" only in a source link)
- What: a mountaintop platform a rotating tether's tip once touched.
- Fallen: the platform and its grapple frame; the tether a moving point in the sky.
- Plays: a landmark and a story; no live mechanics needed.

**Beamed power receiver** (new; "rectenna" 0 hits)
- What: a field of receiver panels fed by a power satellite at sync height (space-pois.md:71 lists power satellites).
- Built from: solar panels T3 in rows, capacitors, generators as backup, a substation.
- Working: at night a faint column of light from the sky to the field.
- Powered, abandoned: the satellite still beams. The field and anything wired to it still runs. **The reason a ruin is still powered.**
- Fallen: the satellite drifted off; the field is glass and frames.
- Pays: solar T3, capacitors.
- Plays: stand in the beam and you heat (heat harms people only, decisions.md:173); cut the feed to kill a ruin's defences; restore it to wake a city.

**Orbital mirror ground station** (sci-fi-inspirations.md 10; build on)
- What: the station that steered the mirror. A Second Noon region.
- Plays: the mirror still lights a dead city; the station can turn it off or on.

**Class A port in the high band** (spaceport type exists)
- Add for high tech: force-field hangar doors (decisions.md:99 bay sealed by a force field), grav lift towers to the pads, no runways.

### 3.3 Power

**Fusion district** (fusion plant in poi-encounters 6; build on)
- What: the plant as a district's heart, its capacitor trunk running out to every core.
- Plays: kill the plant, kill the district; a town that buys its power.

**Capacitor trunk** (new)
- What: buried or raised ducts of capacitor banks along the main ways; each district's store.
- Built from: capacitors T3-T4, blocks.
- Powered, abandoned: banks half full; some districts still lit.
- Fallen: open ducts; banks to pull.
- Pays: capacitors T3-T4 (big).
- Plays: a district browns out when its banks hit 0 (decisions.md:74). A fight in a district drains it.

**Solar canopy** (new)
- What: streets and plazas roofed with solar panels on frames. Shade below, power above.
- Powered, abandoned: the canopy still feeds what is under it by day.
- Fallen: frames with broken panels; glass ground cover.
- Pays: solar panels.
- Plays: the cause of the day/night brownout cycle (section 4); shade from a hot star.

**Pylon grid, high tech** (pylons built, PowerLines.cs:100)
- Change: high-tech worlds carry no overhead wire. Power is buried or beamed. The pylon grid is a mid-tech tell. A high world with pylons is a mid world built over.

**Geothermal tap** (new for high band)
- What: a shaft down to heat, with a grav lift shaft for crews.
- Fallen: a hot pit; steam; a dead lift.

### 3.4 Climate, weather and terraforming

**Weather engine** (named, world-themes.md:453, 1352; build on)
- What: a field of tall masts round a control hall, holding the sky.
- Built from: generators T4, capacitors T4, comms arrays, Weather Forecast block. The weather control itself is a **new device**.
- Working: a calm circle in a stormy region, or rain on a desert.
- Powered, abandoned: still holding a calm circle in a permanent storm; a ruined town alive inside it.
- Fallen: the storm returned; the masts snapped.
- Plays: shelter from a storm world; turn it off to bring a storm on raiders.

**Shield bubble districts** (shields built; see city form E)
- Built from: shield generators T3, capacitors, generators.
- Plays: one-way shots (decisions.md:308): defenders inside fire out, you can't fire in. Waiting for a bubble to fall.

**Force-field roofs** (emitters built)
- What: emitters spanning plazas and streets, sealing and covering while up (decisions.md:220).
- Powered, abandoned: a plaza that holds air on a foul world; a room the size of a square.
- Fallen: the frame open to the sky.
- Plays: power down a roof and the room's air and creatures meet the outside.

**Climate towers** (new)
- What: life support T3 arrays in towers, making a district's air breathable on a foul world.
- Needs: local air fields (sci-fi-inspirations.md group 3, not built).
- Fallen: the air round the ruin goes bad, in a ring.

**Terraform pylons** (new)
- What: lines of tall pylons across a world, the soil and air engines of a terraform grid (world-layers.md:212-213 "grid by grid").
- Working: a green band along each line on a dead world.
- Fallen: the green shrinking back toward the pylons; dead trees in a widening ring.
- Pays: generators, life support.
- Plays: from orbit, a green grid on a brown world; walk the green line for air and water.

**Tide locks and sea walls** (seawall pieces exist, SeawallPieces.cs)
- High-tech version: force fields along the wall's top holding a sea above the city.
- Fallen: a drowned district below sea level; the wall standing in the water.

**Gravity plates** (new; gravity pockets named at world-layers.md:451)
- What: districts given their own gravity. On heavy worlds, 1 g inside; on light ones, 1 g plazas.
- Needs: local gravity fields (sci-fi-inspirations.md group 3, stage two, not built). Core interiors already have gravity (decisions.md:214).
- Fallen: weight returns. See section 4 "weight returns".

**Sunshade ground station** (sci-fi group 2, Sunshade Dusk)
- What: the station that held a shade over a band of the world. A twilight belt city.

### 3.5 Water, air and food

**Atmospheric condensers** (new device)
- What: towers pulling water from air on dry worlds.
- Fallen: dry reservoirs; mineral crust.

**Vertical farm towers** (new)
- What: towers of replicators T3 and life support, lit green.
- Powered, abandoned: some floors still lit and growing; machines tending.
- Pays: replicators.
- Plays: food on a dead world; a lit floor in a dark tower seen from far off.

**Public replicator kiosks** (new)
- What: food dispensers on walkways, one per block.
- Pays: replicators T1.
- Plays: a small reward that still works if the district has power.

**Public healing booths** (new)
- What: healing booths along routes, like hydrants.
- Pays: the healing booth, unlocked by picking one up (components.py).
- Plays: a powered one heals you. A reason to restore a district's power.

**Air lock gates** (sealed-places-spec already)
- High-tech version: force-field gates, so a city's gate is a sheet of light.

### 3.6 Comms and sensing

**Comms spire** (comms hub in poi-encounters 6; build on)
- What: a needle mast with comms arrays T3 up its height, the city's link to orbit.
- Plays: climb it for a view; a broadcast still on air; a landmark.

**Scanner picket** (scanners built)
- What: scanner blocks on towers in a ring round the city, feeding its turrets.
- Powered, abandoned: the ring still watches; turrets on the old alarm (decisions.md:368). No motion or proximity sensors (decisions.md:130): only scanner blocks.
- Plays: cut the picket's power before you walk in.

**Light lines** (new)
- What: light strips set in walkways leading to the teleporter hall, the healing booths, the pads. Wayfinding by light and signs (decisions.md:115).
- Fallen: dead strips still point the way.

### 3.7 Defence

**Force-field fence** (emitters built)
- What: emitters every 10-20 m across a valley or round a city, a wall of light.
- Fallen: the brackets in a line, gaps where dead; animals using the gaps.

**Turret towers** (turrets built)
- What: towers on the city's edge with turrets and a shield.
- Powered, abandoned: still firing on the old alarm.

**District cores** (cores built)
- What: each building or district a core structure. The city is many claimable bases.
- Plays: hijack a district (DESIGN.md:488); hold it; power it.

### 3.8 Production and logistics

**Fabricator halls** (poi-encounters 6; build on): one per district, fed by the freight glide line.

**Deconstructor yards** (new): where the city broke down its own waste; a pit of parts.

**Auto-miner fields** (auto-miner not built): rows of miners on an ore field outside the city, some still running.

**Container towers** (new): cargo containers stacked as a warehouse tower, grav lifts up the middle.

### 3.9 Living

**Respawn and cryopod halls**, **clone farms** (poi-encounters 6). Build on: one per district, along the maglev.

**Ladder wells** (ladders built): beside every grav shaft (decisions.md:132). In a ruin these are the routes. Squat-lander districts use ramps and lift platforms instead (24 rule 8).

### 3.10 What's left on the land

**Anchor blocks** (new): huge ground anchors for floating things. After the fall, anchors with cables leading to nothing, or to a wreck a kilometre away.

**Crash scars** (new): where a sky city or floating highway came down. Colossal remains as land (decisions.md:210): a long ridge of wreck with rooms set into it.

**Hover graveyards** (new): piles of hover craft under docks and along lanes, where they dropped when power went.

**Held clearings** (new): a calm circle in a storm, a breathable ring in foul air, a green ring on a dead plain. What a working weather or climate device leaves.

---

## 4. Failure states: how high tech fails

Mid-tech ruins rot from the ground up: rust, cracks, weeds, floods. **High-tech ruins fail from the top down and from the inside out:** what was held up falls; what was sealed opens; what was light gets heavy. This is what makes them distinct.

**Falls.** Anything held by hover plates or thrusters drops when its capacitors empty (decisions.md:88 "Nothing floats on a world"). Floating highways, sky docks, sky cities, hover cars, sky trams. They drop in order of which store emptied first, so a floating highway falls as a staircase.

**Weight returns.** Gravity needs power (decisions.md:214). Grav lifts are off when power goes (decisions.md:132): shafts become pits, grav lanes become tubes to walk. On heavy worlds, a core-built tower's interior goes from 1 g to the world's 2.2 g or 5 g (Proposed reading of 214): the building is suddenly a hazard to climb.

**Seals open.** Force fields drop (decisions.md:220): plaza roofs, gates, sea walls, hangar doors. A field room on a foul world fills with outside air; a wall above the sea lets the sea in.

**Seals hold.** Pressure doors stay shut; vactrain tubes hold vacuum on a breathable world. Doors open by hand (decisions.md:417); behind them may be no air.

**Bubbles burst.** Shield districts go one by one. A live bubble beside a dead one.

**Goes dark.** Light strips, LED struts, lane lights. A dark city reads differently from a dark mid town: no windows lit, only lines.

**Browns out on a cycle.** Where solar still feeds a ruin, its capacitors fill by day and empty at night (decisions.md:74 brownout). Grav lifts work by day; floating stretches hold by day; shields up by day. **A city that is open and walkable in daylight and falls apart at night.** Strong, and built from rules we have.

**Keeps running.** What a beam, solar or a live plant still feeds: transit loops, turrets on the old alarm, a weather engine, a mass driver on its timer, a mirror lighting a dead city.

**One-way.** Teleporters receive without power (DESIGN.md:1586). A live hall sends you to a dead one; you must find power there to leave. (Planning's reading for ruins.)

**Climate rebounds.** Weather engines fail: the storm comes back. Terraforming fails: the green shrinks to the pylons. Condensers fail: reservoirs dry. Tide locks fail: districts drown.

**Space links part.** An elevator cable parts and wraps the equator (space-pois.md:758). A ring's cables snap and the stumps stand empty. A power satellite drifts and a ruin goes dark.

**States ladder (Proposed)**, for any high-tech piece or district:

| State | Power | What you see |
|---|---|---|
| Intact, powered | full | works; guarded by its old defences or whoever moved in |
| Browning | solar or beam only | works by day, fails by night |
| Dark, standing | none | everything held up has fallen; everything standing is dark |
| Fallen | none | wreckage; rubble ground cover (decisions.md:209) |
| Colossal remains | none | the wreck is land with places inside (decisions.md:210) |

Squatters in a high-tech ruin (decisions.md:367): they live on the ground deck under what fell, use dead booths as rooms, string rope where skyways were (poi-encounters 6), and avoid what still runs.

---

## 5. What to build first (ranked, Proposed)

1. **Brownout cycle for infrastructure.** Each high-tech network and district carries a power state: full, solar-fed, dark. Solar-fed runs on the day cycle. Reuses capacitors and the brownout rule (decisions.md:74). It drives every failure state in section 4, so everything after this reads it. Biggest change to play: ruins that change with the time of day.
2. **Maglev, finished.** Stations, cars (hover-plate core structures), one powered loop car, fallen spans. The beam is built (InfraLayer.cs:863); this turns a repaint into a network. Linear cities (form C) follow from it.
3. **Teleporter archipelago and hover lanes.** On high-tech worlds, the planner skips roads between some places and lays hover lanes that cross water with no bridge. Cheap (it removes work), and it is the clearest "not a repaint" tell on the map.
4. **Grav lift towers with ladder wells.** Grav lifts are built and ruled for high-tech places (decisions.md:303). A half-lit tower is a new hazard and a new route.
5. **Fallen floating highways and crash scars.** Mostly static: deck slabs in the marsh, anchors, a stretch still hanging. Cheap to place, a skyline nothing else gives, and it shows the "falls from the top down" rule at a glance. The live floating stretch waits on the ride-height call.
6. **Force-field plazas and shield districts.** Devices built (decisions.md:220, 129, 135). Gives sealed and bubble cities.
7. **Space elevator foot and fallen cable as land.** Fits decisions.md:210; big from orbit; one per world at most.

---

## 6. Conflicts and owner calls found

- **Floating things vs "Nothing floats on a world"** (decisions.md:88). Kept: only powered hover-plate or thruster structures float, and they fall when power dies. Floating highways high up need a ride height Hover doesn't give (decisions.md:54; DESIGN.md:986). Owner call.
- **Local gravity and air fields are not built** (sci-fi-inspirations.md group 3). Gravity plates, climate towers and gravity pockets wait on them.
- **New devices** with no row in components.py: weather control, condensers, vactrain capsules, beam receivers (solar may stand in). "Nothing the owner did not ask for": each is a pick for the owner.
- **Squat-landers never use ladders** (24 rule 8) vs ladders as the emergency way (decisions.md:132). On heavy worlds the emergency way is a ramp.
- **Teleporters receiving without power** is a player-network line (DESIGN.md:1586); using it for ruins is Planning's reading.
- **Arcology height:** read as a megastructure (24 rule 7; decisions.md:232), under 1,060 m. Owner may want a figure.
- **Space elevator past the 1,060 m crossing** (decisions.md:331): the ride ends in a zone change; the cable above is a far model (space-pois.md:2833).
- **Grav lifts are cheap** (decisions.md:83), so grav lift towers pay little; the pay is in capacitors and generators.
- **Lockdown** stays the only exception to open doors (decisions.md:418): "seals hold" in section 4 means shut doors that open by hand, with bad air or vacuum behind.
- No ruling broken: no triggered spawns, no motion sensors, no locks, no written logs; turrets act on the old alarm only (decisions.md:368).
