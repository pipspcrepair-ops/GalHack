# High-tech infrastructure and high-tech cities (research, proposed)

**Everything here is a PROPOSAL.** Nothing is ruled. Every list is examples, never a fixed set (owner, 21 Dec, decisions.md:212: "THESE SHOULD NOT BE CONSIDERED AS FIXED RULES"). Planning reviews; the owner picks.

**Reworked 22 Dec.** The owner, on the first pass: "Those are cool poi ideas, and can be largely decorative. Yes, rework based around the technology sleepers and factions have at their disposal. Keep the old ideas in a seperate list so we don't lose them". Then: "Cities *don't* have to be blueprints, but also can? With the ease of construction comes the ability to make bespoke structures with east [ease]". The main body (sections 0 to 12) now reasons from how sleepers and factions actually build. The first pass is kept, whole, at the end: **"Earlier ideas, kept: POI and decorative ideas"**.

Read for this pass, besides the first pass's reading: `tools/maker.py base` and `tools/maker.py ship` packets; DESIGN.md 11 and 12 (888-1106), 13 (1107-1136), 8 food (700-711), 17 faction sites (505, 531, 566); craft-design-rules.md 6, 7, 9; decisions.md Cores, modes and vessels and Devices sections (cited per line); `tools/components.py` (44 rows).

---

## 0. The make flow (CLAUDE.md steps 1 to 6)

1. **What is it?** The infrastructure and settlement forms of a people who build with core structures. Rule set: craft-design-rules.md for every structure in it (each is a core structure); poi-kinds-spec.md and place-patterns.md for how the places sit; sealed-places-spec.md where the air is bad.
2. **What was it for?** Living, making, landing, holding air and power, defending, and leaving.
3. **Lessons.** craft-design-rules.md 6 (systems sheet: power, cargo, gyros, lift, drives, air, crew needs, repair access), 7 (landing gear is the docking pad; grav lifts with ladders; force fields plug big openings), 9 (each craft carries only what its role needs). 12-layout-digest.md city/colony (Empyrion colonies: 20-200 m sites, 30-40% cover, plaza and pads). place-patterns.md 3 (high-tech places: a core in 70-90% of held places, turrets, shutters).
4. **Who and where.** The pre-collapse high band, or a faction now (decisions.md:367). Same tech the sleepers use (DESIGN.md:39). Core-built places are exempt from the heavy-world height rule (decisions.md:231).
5. **How big.** About 250 blocks per axis per structure (DESIGN.md:898). A settlement is many structures. Under the 1,060 m crossing (decisions.md:331).
6. **What it contains.** Each structure's spec sheet walked against the component directory (craft-design-rules.md 9). Sections 3 and 4 name only devices that exist.

---

## 1. The tech, as the rules give it

What a sleeper or a faction actually has. Everything below reasons from this list.

| Fact | Source |
|---|---|
| Every structure is blocks on one core. The core gives gravity while it has power. | DESIGN.md:908; decisions.md:214 |
| One core, three modes: Base (fixed), Hover (a few metres up, planet only, 2D), Flight (air and space). Switch any time from the menu; nothing is rebuilt. | DESIGN.md:973-979, 983 |
| Flight is a floating base that burns fuel to stay up. Hover lifts only near the ground. | DESIGN.md:979, 991 |
| Landing a capital ship, running it as a base and lifting off clean is "the heart of building". | DESIGN.md:1004 |
| A base settles on what holds it, standing on stilts over a slope. A keyed-in hull cuts its ground only when it lifts. | DESIGN.md:984, 986; decisions.md:55 |
| About 250 blocks per axis per structure. | DESIGN.md:898 |
| Two cored structures can't weld; a coreless piece welds onto a cored one. | DESIGN.md:1010 |
| A craft's landing gear parks it on any structure; parking nests to any depth. | DESIGN.md:1014-1015 |
| Building by hand, block by block, is the game. Blueprints are a nice-to-have. | DESIGN.md:961 |
| Blueprint gun: point, pick storage, build. Pays in refined materials, not ore; short of plates, it builds bare blocks to plate later. | DESIGN.md:962 |
| Every stock blueprint is open from the start. | decisions.md:125 |
| What the player meets is generated in its faction's style, never a stock blueprint, from the same blocks and devices, sized by the same rules. | DESIGN.md:566 |
| NPC craft meet the same rules as a player blueprint. | decisions.md:170 |
| A repair template; the plating gun and repair mode restore it. No repair bays. | DESIGN.md:960, 1101-1104 |
| No stress simulation. A section cut off from the core becomes an unowned wreck; on a world it falls. | DESIGN.md:955; decisions.md:88 |
| A device breaks at a quarter health, stays in place dark, and is repaired with the components it lost. Wreck devices start broken. Cores, doors, containers, ladders, chairs and lights never break. | DESIGN.md:952 |
| A coreless wreck is claimed by placing a core; any base can be hijacked. | DESIGN.md:1008, 488 |
| Generators burn refined fuel kept in core storage; everything draws from capacitors; an empty bank browns out. | DESIGN.md:1113-1116; decisions.md:68, 74 |
| Life Support airs a set volume per tier: T1 500, T2 3,750, T3 about 14,060 m³; one shared air level per structure; 10 minutes' grace when power fails. | decisions.md:285; DESIGN.md:1072-1073 |
| No water devices. No farming: replicators turn organics and power into food. | DESIGN.md:1087, 700 |
| Fabricators take and give through cargo containers. | decisions.md:246 |
| Shields: T1 12 m, T2 30 m, T3 75 m reach; touching bubbles burst; recharge burns fold crystal. | craft-design-rules.md 6; decisions.md:135, 136 |
| Force fields plug hangar mouths and big openings; fail without power. | craft-design-rules.md 7; decisions.md:220 |
| Teleporters link owned structures with no range limit; only sending needs power. | DESIGN.md:1226, 1586 |
| Grav lifts: zero-g volumes, off without power; ladders beside every one. Cheap. | decisions.md:132, 83 |
| Faction sites are mostly working places; every one has defenders and a core. | DESIGN.md:531 |
| Civilisation is built on self-contained faction bases. | DESIGN.md:39 |

**Two corrections to the brief, from the docs.** The blueprint gun builds from refined materials, not ore (DESIGN.md:962). Faction and old-civilisation structures are generated in their own style, never from the stock library (DESIGN.md:566). So "a blueprint" in a faction or old town means that maker's own design used again, and only sleeper-built places reuse stock blueprints.

---

## 2. What a civilisation that builds like this makes

Reasoned from section 1. Proposed.

- **Every building is a core structure.** A town is a cluster of cores, each under about 250 m on a side. Not one city, but many bases standing near each other.
- **Every building is self-contained.** Each carries its own generators, capacitors, Life Support, replicator and storage (craft-design-rules.md 6 asks this of every design). No rule shares power or air between cores. So: **no power grid, no water mains, no sewers, no pipes, no district plant.** The utilities a mid-tech city lays under its streets live inside each building.
- **Much of it can move.** Any structure with thrusters, gyros and a chair can switch to Flight; with hover plates, to Hover (DESIGN.md:983). A town is where ships sat down. Some buildings are ships; some ships became buildings. Districts can arrive and leave.
- **Building is easy, so it is both repeated and bespoke** (owner, 22 Dec: "Cities *don't* have to be blueprints, but also can?"). A blueprint gun prints a saved design quickly from refined materials (DESIGN.md:962), so the same design can stand many times. But building by hand is just as easy, and it is the game (DESIGN.md:961), so one-off buildings cost little more. A town is a mix: see "What decides the mix" below.
- **Grows by adding, not by planning.** Print another copy, park another craft, or weld a coreless annex onto a core (DESIGN.md:1010). Towns grow lumpy, one structure at a time.
- **Replace or restore, not patch.** A damaged building is restored to its repair template (DESIGN.md:960), or rebuilt. A working high-tech place looks new or looks wrecked; it doesn't look patched. Patching with scrap is what low-tech squatters do.
- **Little need for roads.** Goods move in cargo holds of hover craft and flyers. People move by craft, grav lift and teleporter. The ground between buildings is pads, not streets.
- **Little heavy industry and short supply lines.** A fabricator makes devices from refined materials in the same building (decisions.md:246). A replicator makes food from organics (DESIGN.md:700). What a town needs from outside is short: **fuel, ore or refined materials, organics, fold crystal for shields.** That is its whole supply chain.
- **The real infrastructure is power, landing and air.** Fuel and sun for power. Pads for landing. Sealed volume against Life Support for air. Plus the places the four inputs come from.
- **Ground is not levelled.** A base settles on stilts over a slope (DESIGN.md:984). A high-tech town on rough ground stands on legs at every height, not on terraces.
- **Gravity is the core's, not the world's.** Inside, a powered core sets its own gravity (decisions.md:214). On a heavy world a powered core building can stand tall (decisions.md:231). Dark, it is a hard climb.
- **Shields set the spacing.** Bubbles must not touch (decisions.md:135). A T3 bubble reaches 75 m, so two buildings shielded by T3 generators stand more than 150 m apart, generator to generator, or use smaller bubbles closer. A shielded town is a loose lattice with gaps.
- **Air sets the size.** One T3 Life Support airs about 14,060 m³ (decisions.md:285). A 100 × 100 × 20 m sealed hall is 200,000 m³: about 15 T3 units. On bad-air worlds sealed volume is dear: halls stay small, many rooms stay unsealed (suits on), and big open spaces are yards under the sky.
- **Leaving is easy.** A people who can fly their homes away do so when things go bad. The collapse leaves behind **what couldn't fly**: the coreless, the broken, the too-heavy, the out-of-fuel, and the dead.

### What decides the mix of repeated and bespoke (examples only)

| What | Leans to repeated designs | Leans to bespoke |
|---|---|---|
| Who built it | A company, a military, a hurried colony charter, sleepers printing stock blueprints | A rich family, a cult, a guild, a faction's seat, a lone builder |
| Wealth | Poor or rationed: one design that works, many times | Rich: every building its own |
| Era | Founding years, a rush, a rebuild after war | Settled centuries; old money; decline (one-offs added to a repeated core) |
| Purpose | Housing, barracks, work camps, depots, refugee towns | Landmarks, halls, temples, homes, faction seats, a shipyard's showpiece |
| Speed or cost mattered | Yes | No, or someone cared |

What it looks like: a few repeated designs making up most of a town's housing and work, with bespoke pieces among them where someone cared: a hall, a tower, a home on a cliff. Some towns are all one design (a company town). Some are all bespoke (a rich enclave, a builders' colony). Neither is the rule.

---

## 3. City forms (Proposed; examples, not a fixed set)

Each: plan, why, devices (from components.py), how it reads. Any form can be repeated designs, bespoke, or a mix.

**A. Landed-fleet town.**
- Plan: capital ships and freighters set down in Base mode, each a building. Coreless annexes welded on: halls, walls, yards. Smaller craft parked on the big ones.
- Why: the capital-to-base loop is how this people build (DESIGN.md:1004). The town arrived.
- Devices: whatever each ship carries; thrusters, gyros, drives idle.
- Reads: hulls as buildings, engines still at the stern, landing gear on stilts, welded sheds between.

**B. Printed town.**
- Plan: one or a few designs printed many times on pads. Each copy self-contained. Copies extended with welded annexes; some unfinished in bare blocks. Bespoke buildings among them where someone cared.
- Why: speed, low cost, a company or a charter.
- Devices: each copy the same sheet: core, generator, capacitor, solar, Life Support, galley replicator, cargo, doors, lights, ladders.
- Reads: the same building many times, in different states, broken by a few one-offs.

**C. Bespoke enclave.**
- Plan: every structure its own design, sited for the view or the rock: on spurs, over water, into cliffs, on stilts over slopes.
- Why: wealth, time, pride; builders who build because it's easy.
- Devices: as each owner chose; often more Life Support, healing booths, teleporters.
- Reads: no two alike; strange shapes; few on the ground, many perched.

**D. Pad tower.**
- Plan: one tall base whose decks are landing pads. Smaller structures park on it at every level (parking nests, DESIGN.md:1014). Grav lifts with ladders up the middle; force fields at the deck mouths.
- Why: a town in one stack. Parked homes and shops come and go.
- Devices: core, landing gear (pads), grav lifts, ladders, force field emitters, generators T3-T4, capacitors, Life Support, lights.
- Reads: a tower with craft stuck to its sides.

**E. Hover camp.**
- Plan: Hover-mode structures that move across plains, ice or marsh and set down in a ring in Base mode. Their pads and settle marks stay behind.
- Why: following ore, organics or weather. Hover crosses water and marsh with no roads.
- Devices: hover plates, thrusters, gyros, command chair, generators, solar, Life Support, replicator.
- Reads: a ring of low hulls; tracks of flattened ground.

**F. Teleporter homesteads.**
- Plan: small cores spread over a region, each with a teleporter. No roads between them.
- Why: teleporters link owned structures with no range limit (DESIGN.md:1226).
- Devices: core, teleporter, generator, capacitor, solar, Life Support, replicator.
- Reads: one dwelling on a peak, one on an island, one in a gorge, nothing joining them.

**G. Faction compound.**
- Plan: a central core structure, defended in rings; pads; landing and parked craft; civilian blocks round it (DESIGN.md:531). Working parts often repeated; the seat bespoke.
- Devices: core, turrets, shield generators, scanners, comms array, fabricators, cargo, landing gear, healing booths, teleporters.
- Reads: busy, lit, shielded.

**H. Dug-in base.**
- Plan: a base keyed into the ground or a cliff (airless, foul or heavy worlds). Mostly buried; pads and turrets on top.
- Why: rock is free cover; less hull to build.
- Reads: a hatch, a pad, a turret, little else.

**I. Space-first settlement.**
- Plan: the people live on stations; the ground holds only pads, mines and harvest grounds they drop to.
- Why: a spacefaring civilisation round its compounds (decisions.md:367).
- Reads: a world with almost no towns and many work sites.

---

## 4. The infrastructure that's real under this tech

Format: **what** · **devices** · **working** · **abandoned** · **pays** · **plays**. Only devices that exist.

**Landing fields and pads.**
- What: cleared ground or decks for landing gear (the docking pad, craft-design-rules.md 7).
- Devices: landing gear, spotlights (craft-design-rules.md 9), lights, force field emitters on hangar mouths.
- Working: craft coming and going. Abandoned: empty pads; a craft left on one with broken devices.
- Pays: a claimable craft; landing gear.
- Plays: the way in from the air; what's parked tells you who's home.

**Fuel depots.**
- What: cargo containers holding refined fuel (no fuel tanks, DESIGN.md:1115).
- Devices: cargo containers T2-T4, fabricators for refining.
- Abandoned: containers that may blow when broken (decisions.md:369).
- Pays: fuel. Plays: a fuel stop for the player's craft; a target that blows.

**Refinery yards.**
- What: fabricators and a deconstructor turning ore and scrap into refined materials for the blueprint gun and for hand building.
- Devices: fabricators T1-T3, deconstructor, cargo containers, generators.
- Abandoned: broken fabricators, half-filled containers.
- Pays: fabricators to repair; refined materials.

**Mines and ore fields.**
- What: drill and mining-laser craft working an ore field; pads beside it.
- Devices: drill T1, mining lasers T2-T3, cargo, hover plates or thrusters. (Auto-miner is not built.)
- Abandoned: a mining craft parked with full holds and no fuel.
- Pays: ore; a mining craft.

**Harvest grounds.**
- What: where organics are gathered for replicators: forests, kelp, fungus, herds.
- Devices: harvesters T1-T3 on harvest craft.
- Abandoned: overgrown; harvest craft left parked.
- Pays: organics; a harvester craft.
- Plays: high-tech towns sit near living land, because food comes from organics.

**Solar fields.**
- What: solar panels round a base that sits still in light (craft-design-rules.md 9).
- Abandoned: still charging. **The reason a dead town still has some power.**
- Pays: solar panels T1-T3.

**Teleporter halls.**
- Devices: teleporter, generator, capacitor, doors, wayfinding signs (decisions.md:115).
- Abandoned: a dark hall can still receive (DESIGN.md:1586, Planning's reading for ruins).
- Pays: teleporters. Plays: one-way trips in; find power to get out.

**Shield lattice.**
- What: shield generators placed so bubbles cover the town without touching.
- Devices: shield generators T1-T3, capacitors, generators; fold crystal in storage.
- Abandoned: bubbles down; generators fried at zero (craft-design-rules.md 6).
- Pays: shield generators to repair; fold crystal.
- Plays: the gaps between bubbles are the way in.

**Scanner and comms masts.**
- Devices: scanners T1-T3 (2.5, 6.25, 15.6 km), comms array, Weather Forecast block. No motion sensors (decisions.md:130).
- Abandoned: still scanning on solar; turrets on the old alarm (decisions.md:369).

**Air volume.**
- What: Life Support units against the sealed volume.
- Abandoned: sealed rooms hold only the air they had (DESIGN.md:1073). On a foul world a dark sealed building may still hold breathable old air, until a breach.
- Pays: Life Support T1-T3.

**Grav lift spines and ladders.**
- In every tall structure; ladders beside each (craft-design-rules.md 7).
- Abandoned: shafts with no zero g; climb the ladder.

---

## 5. What's left when it collapsed

High-tech ruins under this tech differ from mid ruins because **the buildings could leave, and their cores never break.**

- **Empty pads and settle marks.** Where structures flew off: flat pads, stilt marks, cleared ground. A printed town with half its copies gone.
- **Lift-off holes.** A keyed-in base that lifted cut its ground (DESIGN.md:986): a hollow in the hillside the shape of a hull.
- **What couldn't fly, stayed.** Coreless annexes left when their core flew (welded sheds, yard walls, open frames). Buildings with no thrusters. Ships too damaged or out of fuel. The bespoke landmark too big to move.
- **Cored ruins.** Cores never break (DESIGN.md:952). Every standing building still has its core: hijack or claim it, power it, and it is yours (DESIGN.md:488).
- **Coreless wrecks.** Severed sections and crashed craft: place a core and claim (DESIGN.md:1008).
- **Dead and half-powered copies.** One design many times: one lit on solar, one browning out at night (decisions.md:74), most dark.
- **Unfinished builds.** Structures standing in bare base blocks, never plated (DESIGN.md:962): a town stopped mid-build.
- **Crashed flyers.** Structures held in Flight that ran out of fuel came down (DESIGN.md:979). Hover structures that lost power sat down where they were, often mid-journey.
- **Devices broken, not gone.** Each at a quarter health or less (DESIGN.md:952), repairable with components.
- **Weight inside.** A dark core gives no gravity (decisions.md:214); on a heavy world its insides are at 2.2 g or 5 g.
- **Fields down.** Hangar mouths open to weather and creatures.
- **No grid to follow.** Nothing joins the buildings: no roads, no wires, no pipes. You cross open ground or use a craft.

Squatters (decisions.md:367): they live in a claimed-but-dark hull, cook on fires beside a dead replicator, and can't fly what they live in.

---

## 6. Faction compounds against abandoned places

| | Faction compound (in use) | Abandoned high tech |
|---|---|---|
| Core | Held, defended (DESIGN.md:531) | Unowned or dead owner; hijack or claim |
| Power | Full; generators fuelled | Solar only, browning out, or none |
| Shields | Up; spaced lattice | Down or fried |
| Devices | Working | Broken at a quarter (DESIGN.md:952) |
| Damage | Restored to template or rebuilt | Stays |
| Traffic | Craft landing and parked; teleporters open at Friendly (DESIGN.md:1474) | Empty pads; a craft or two left |
| People | Guards, citizens, crews | Squatters, creatures, Husks, or nobody |
| Way to get its goods | Trade, standing, service, or war at full cost (decisions.md:367) | Raid, repair, claim |
| Look | Complete, lit, new; repeated work blocks and a bespoke seat | Gaps where structures left, bare blocks, dark |

---

## 7. What it pays and how it plays

**Pays** (core devices and rare parts, decisions.md:367):
- **Whole structures.** Claim or hijack a building and it's yours; fit thrusters and fly it away (DESIGN.md:983).
- **Designs.** Any owned structure can be saved as a blueprint (DESIGN.md:962). Claim an old-civilisation or faction building and you have its design to print, with the devices you've unlocked. A bespoke landmark is a one-of-a-kind design to take.
- **Broken devices** to repair, or take apart for one rare component and ordinary ones (DESIGN.md:952).
- **Stores:** refined materials, fuel, fold crystal, organics in cargo.

**Plays:**
- Power a ruin to wake it: gravity, Life Support, grav lifts, force fields. Its old turrets may wake too.
- Steal a building: claim a landed hull and lift it out.
- Arrive by teleporter, then find power to leave.
- Read a town by its gaps: empty pads show what left.
- Cross open ground between self-contained buildings: no streets for cover.
- On foul worlds, a dark sealed building still holding old air is a refuge until something breaches it.

---

## 8. What to build first (ranked, only devices that exist)

1. **High-tech settlements as clusters of generated core structures in Base mode.** Each on pads, each self-contained (core, generator, capacitor, solar, Life Support, galley replicator, cargo, doors, lights, ladders, grav lifts where tall). A town rolls its mix of repeated designs and bespoke ones from who built it, wealth, era and purpose (section 2). Uses the faction generator rules already set (DESIGN.md:566, 1514) and craft-design-rules.md. It replaces "mid city in another material" at the root.
2. **Empty pads, settle marks and lift-off holes.** Terrain stamps and flat pads. Cheap, and they show the leaving at a glance.
3. **The abandoned-state roll for a core structure:** owner gone, devices broken at a quarter, fuel left (none, some), power (none, solar-only browning out). All existing rules.
4. **Landed-fleet towns.** Generated ships set down in Base mode with welded coreless annexes. Reuses the ship generator.
5. **Unfinished builds.** Structures left in bare base blocks. Cheap: a finish state.
6. **Shield-spaced faction compounds.** Layout from bubble reach and the no-touch rule.
7. **Teleporter halls and no roads between high-tech sites.** The network planner skips roads where both ends are high-tech core places.

**Today's built pieces under this reading.** The maglev beam (InfraLayer.cs:863) and the pylon grid (PowerLines.cs:100) are networks this tech doesn't need. They belong to the pre-core era (section 10, owner 22 Dec).

---

## 9. Owner calls found in this pass

- **Power between structures: settled** (owner, 22 Dec: "Each stands alone."). No grids between cores. Grids belong to the pre-core era only (section 10).
- **Whose designs repeat.** Sleepers print stock blueprints; factions and the old civilisation reuse their own generated designs (DESIGN.md:566).
- **Restoring damage in a faction compound** between visits is proposed; nothing spawns or appears on a trigger.
- **Heavy-world insides at full pull** when a core goes dark is Planning's reading of decisions.md:214 and 231.
- **The teleporter's receive-without-power rule in ruins** is Planning's reading (DESIGN.md:1586).

---

## 10. Pre-core high tech (a second era)

The owner (22 Dec): "Since we want variety, perhaps there exists pre-core high technology?", then "Yes, I think it's worthwhile". Everything in this section is Proposed; examples only.

### 10.1 What it is

- A high-tech people **before core tech**. They had grav, fusion, maglevs and orbit, but no core: buildings could not carry their own power, air and gravity, and could not fly away.
- So they built **networked**: power from district plants over grids and pylons; air and water piped from central plant rooms; gravity from a networked grav grid; transit on shared lines. Everything depends on something else.
- **Today's built pieces are this layer.** The maglev beam (InfraLayer.cs:863) and the pylon grid (PowerLines.cs:100) fit here, not in the core era.
- Its places are coreless. Nothing in them is a claimable core structure until someone puts a core in it (DESIGN.md:1008: claim by placing a core).

### 10.2 What it built (examples only)

| Kind | Working | Abandoned (some power) | Fallen |
|---|---|---|---|
| **District power plants** (fusion halls, pylons, buried trunks) | One plant lights a district; pylon lines stride between | One plant still runs; its district lit, the rest dark | Plant halls gutted; pylons down with wires anchored (DESIGN.md:953) |
| **Plumbed arcologies** (one plant room feeds air, water and heat to every floor) | Atrium, floors stacked, ducts and risers everywhere | Plant room half-working: some floors aired, others not | Shell with ducts open to the sky; risers as climbing routes |
| **Maglevs and transit lines** | Cars on the beam between stations | A loop car still running (world-layers.md:515) | Beam spans down, cars on the ground |
| **Grav highways on a grav grid** | Decks held by grav nodes on the grid; craft and people ride them | Stretches hold where their node is fed | Decks fallen in a line; nodes as dead masts |
| **Space elevators** | Climbers on the cable from an equatorial base | Base dark, a climber parked high | Cable across a continent (world-layers.md:661) |
| **Pipelines and duct roads** | Air, water, coolant between districts | Pressure in some runs | Broken runs, leaks, dry |
| **Weather and terraform engines** | Held weather, green bands | A calm circle in a storm | The storm returned |
| **Mass drivers, ring stumps, deck cities, linear cities** | see the kept ideas (10.6) | | |

Pre-core machinery that is not a player device (plants, grav nodes, ducts, maglev cars, climbers, engines) is **decorative or salvage**, never a working device. Anything that *works* in a pre-core ruin is a device that exists: generators, capacitors, solar, Life Support, lights, doors, grav lifts, ladders, force field emitters, turrets, scanners, cargo containers. Planning's reading: such devices stand in the ruin as the old fittings (a generator room in the plant hall, Life Support in the plant room, turrets on the old alarm, decisions.md:369).

### 10.3 How it fails: a district at a time

| | Pre-core (networked) | Core era (self-contained) |
|---|---|---|
| What fails together | A whole district: one dead plant blacks it out | One building: its own core and bank |
| What falls | Everything the grid held: grav highway decks, lit lines, aired floors | Only what that structure held |
| Restoring | Get the district's plant running and the section wakes: lights, grav lifts, doors' fields, aired floors, its turrets too | Power one building's core |
| What leaves | Nothing: it couldn't fly | Whatever could fly left |
| Claiming | Place a core in a coreless piece (DESIGN.md:1008) | Hijack or claim the existing core (DESIGN.md:488) |
| Reads as | Dark districts beside lit ones; one lit line across a dark city | A lit building beside a dark one; empty pads |

Restoring a section (Proposed): the plant's working devices are real ones (generators, capacitors). Repair them with components (DESIGN.md:952), fuel them, and the district's devices draw from them. How a coreless network carries power to many devices is an open build question; Planning's reading is that a section is one generated structure, so "the district" is one coreless place whose devices share its plant.

### 10.4 Core-era towns over pre-core shells

- Core-era people land and settle on pre-core ruins: they don't need its grid, so they ignore it.
- Landed hulls parked on an old arcology's roof; a printed block in a dead plant's yard; a core placed in a pre-core tower to claim it, then welded on to (DESIGN.md:1010).
- The pre-core grid stays dead under them, or one squatter faction runs a single old plant to light its district.
- Reads: two eras at a glance, networked shells below, self-contained cores on top.

### 10.5 Pays and plays

- **Pays:** bulk salvage (pipe, cable, plating, composite: scrap metal, wiring, glass from the Sleeper tool, DESIGN.md:374); the old fittings as working devices to repair (generators, capacitors, Life Support, grav lifts, turrets); refined materials and fuel left in stores; a coreless tower to claim with a core of your own. Less than a core-era ruin in whole craft; more in bulk and in big generators and capacitors.
- **Plays:**
  - Restore a plant to wake a district, at the cost of waking its defences too.
  - Read the city by which districts are lit.
  - Climb dead risers and grav highway stubs.
  - Factions fight over the one working plant.
  - Claim a pre-core tower by placing a core in it.

### 10.6 Which of the kept ideas are really pre-core

Cross-reference only; the kept section stays intact.

- **Pre-core:** arcology cluster (A), deck city (B), linear city (C), elevator foot city (F), spire forest (J), terraform camp (L), sea platform city (M); maglev spine, floating highway (as a grav highway on the grid), grav lane, skyways, sky tram, vactrain, freight glide line, space elevator, ring stumps, mass driver, skyhook, beamed power, orbital mirror station, fusion district, capacitor trunk, solar canopy, pylon grid, geothermal tap, weather engine, force-field roofs (district-fed), climate towers, terraform pylons, tide locks, gravity plates, sunshade station, condensers, vertical farms, light lines; and most of "Failure states" (falls, weight returns, seals open, brownout cycle, space links part).
- **Core era:** teleporter archipelago (D), shield-bubble grid (E), sky city on hover plates (G), hover docks, hover lanes, pad fields, teleporter network, shield bubble districts, scanner picket, turret towers, district cores.
- **Either:** pit city (H), cliff city (I), dome cluster (K), grav lift tower, comms spire, force-field fence, fabricator halls, public healing booths and replicator kiosks.

### 10.7 What a world profile needs

- Today the profile has a pre-collapse tech band (DESIGN.md:369). Proposed: a high band also says its **era**: `pre-core`, `core`, or `both` (core over pre-core, 10.4).
- `pre-core` worlds get networks (grids, lines, pipelines, plants) and district failure; `core` worlds get pads, cores and gaps where structures left; `both` gets a core town laid on a pre-core city.
- The post-collapse band stays separate (DESIGN.md:370): today's factions are core era wherever they are.
- Order: the era is rolled with the band, before infrastructure is planned, because it decides whether networks are laid at all.

---

**On vacuum worlds** (owner, 22 Dec, decisions.md:368): "I suppose inhabited vacc settlements will be core tech. Uninhabited vacc settlements can be either core tech or pre". A pre-core vacuum colony that lost its plant died with it.

---

## 11. Vacuum worlds

The owner (22 Dec): "Yes, add a vacuum world section". Everything here is Proposed; examples only. Read for it: sealed-places-spec.md 1-4, place-patterns.md 1.8, DESIGN.md 222-240 (archetypes), 481 (ruins fit their world's air), 692 (airless worlds), 782-830 (resources); decisions.md air wording (117), heat (173), radiation (271-273), gravity (214); root-fix-tasks.md "Moon life" (2235) and "Vacuum fauna" (1959).

### 11.1 What the world gives

- **The vacuum rule** (DESIGN.md:692): grey regolith, craters, black sky with stars at noon, hard shadows, no weather, no outside sound. Exposure by the body's own temperature kills a sleeper left outside without shelter.
- **Heat and cold by the star**: heat in space is accurate, scaled to the game's distances (decisions.md:173), harming people only. Close to a star, the day side bakes; far out, everything is deep cold. Shade matters: a crater's shadow or a hull's lee.
- **Radiation**: barren worlds carry it (DESIGN.md:231). Generators, thrusters and drives add their own, T1 1 m, T2 2 m, T3 3 m (decisions.md:271-273), kept off foot traffic (sealed-places-spec.md "Emitters clear of foot traffic").
- **Gravity**: mostly 0.2 g on small airless bodies (decisions.md:31). Long leaps, long falls. Inside a powered core, its own gravity (decisions.md:214).
- **Ores** (DESIGN.md:782-830): iron everywhere; cobalt and neodymium rich on moons; starsilver on every vacuum world; gravium and starsilver on barren metal worlds; ice at poles and in shaded craters.
- **Life**: about one airless world in five is alive, with moon striders and long leapers on the surface ("Moon life", root-fix-tasks.md:2235); airless caves get vacuum fauna later (root-fix-tasks.md:1959). Most stay dead.
- **Who's there**: Vharn outposts on barren worlds (DESIGN.md:231); the Vharn expand into the vacuum and seize ruins (DESIGN.md:71).
- **Wording**: air is said by how breathable it is, never "oxygen" (decisions.md:117).

### 11.2 Living settlements (core era)

Inhabited vacuum settlements are core tech (owner, 22 Dec).

- **Every building a sealed core structure.** Rooms airtight; Life Support T1 500, T2 3,750, T3 about 14,060 m³ (decisions.md:285); one air level per structure. Sealed volume is dear, so halls stay small and work yards stay open to vacuum, suits on.
- **Ways in:** two doors in series at every way in, the outer one with a force field (sealed-places-spec.md 2, S2); hangar mouths plugged by force fields (craft-design-rules.md 7). Every door opens by hand.
- **Buried volume.** Rock is free shielding from radiation and heat. Most of a settlement under the regolith, keyed-in bases with head-houses, pads and turrets on top (sealed-places-spec.md S5; place-patterns.md 1.8).
- **Pads and dust.** Landing fields on flattened regolith; spotlights on every pad (craft-design-rules.md 9). No weather, so dust kicked up by craft is the only "weather" (Proposed: dressing only).
- **Power.** Generators on refined fuel; solar panels where the sun is strong and the night short. No rule found that scales solar by star distance or day length: owner call. Long-night worlds lean on generators.
- **Getting around.** Every part of a settlement is joined by sealed tubes or buried streets, never by open ground alone (sealed-places-spec.md:128, S3); suited walks across regolith only out to outlying works such as masts, pads and mine heads; between settlements, craft or teleporters. Each building stands alone (owner, 22 Dec, decisions.md:368, which covers power; no shared air between cores is Planning's reading there), so: a tube between two cores is a sealed coreless piece welded to one of them (DESIGN.md:1010).
- **Food**: replicators on organics brought in or grown under a dome (Proposed: a dome garden is a sealed room of plants as dressing; no farming, DESIGN.md:700).
- **Reads**: from orbit, a few lit domes and pad lights on a grey plain; on the ground, hatches, masts, solar fields, parked craft, footprints and tracks.

### 11.3 Dead settlements (either era)

Uninhabited vacuum settlements can be either core or pre-core (owner, 22 Dec).

- **Pre-core colony that died with its plant.** One central plant fed air, heat and power to every pod by pipe and grid (section 10). It failed and the whole colony died at once. Reads: a ring of pods round one gutted plant hall; frozen or sun-baked inside; every door shut where people sealed themselves in.
- **Core-era outpost left dark.** Each building on its own core; some flew off (empty pads, lift-off holes, section 5), the rest dark. One may still run on solar.
- **Breached, insides kept.** A place that lost its air in a breach: no air, no weather, no rot, so everything inside stays as it was, dust-free and still (Proposed: dressing reads "preserved", not decayed). Hard vacuum keeps what an open-air ruin would lose.
- **Still sealed.** A dark sealed building keeps the air it had (DESIGN.md:1073). Behind a shut door may be old, breathable air, or none.
- **Frozen or baked.** Far from the star: frost on everything, ice in the low rooms (Proposed dressing). Close in: bleached, heat-cracked paint, warped panels (dressing; hulls take no heat damage, decisions.md:173).

### 11.4 Infrastructure (both eras; examples only)

| Kind | Era | Built from (working parts are real devices) | Abandoned / fallen | Pays |
|---|---|---|---|---|
| **Landing fields** | both | landing gear pads, spotlights, lights | empty pads, a stranded craft | a claimable craft; landing gear |
| **Mass driver / ore line** | pre-core (core era rarely needs one) | decorative rail; a core structure at each end with generators, capacitors T3-T4, cargo | rail broken; ore pods scattered downrange; capacitor halls | capacitors, cargo of ore |
| **Sealed tube network** (world-layers.md:366 `net tube`) | pre-core between clusters; core era only inside one | blocks, doors, lights | sheared tubes, breaches; preserved stretches | doors, lights, salvage |
| **Beacon lines** across regolith | both | lights on posts, signs (decisions.md:115) | dead posts still mark the safe route round crevasses and craters | lights |
| **Comms masts** | both | comms arrays T1-T3, scanners | still on solar; turrets on the old alarm | comms arrays, scanners |
| **Mining works** | both | drill T1, mining lasers T2-T3, cargo, fabricators | a mining craft parked full with no fuel; spoil heaps | ore (starsilver, cobalt, neodymium), fabricators |
| **Ice works** in shaded craters | both | drills, cargo, fabricators | dark pits in permanent shade | ice for fuels (DESIGN.md:782-830) |
| **Rover tracks** (world-layers.md:366 "rover routes") | both | none: compacted regolith | tracks stay for ever with no weather (Proposed) | nothing; they lead somewhere |

### 11.5 POIs (Proposed; each with example encounters)

Only real enemies, present from the start (decisions.md:422). No traps, no triggers, no motion sensors. Vacuum: nothing that breathes roams outside except the airless world's own life (sealed-places-spec.md 4).

**Dome colony (core era, inhabited)**
- What: clusters of sealed cores under a central plaza dome, pads round it.
- Encounters: traders under faction truce · guards at the airlocks · a suited work crew in the open yards · a breach drill: a room vented, crew sealing it · long leapers hunting the pad edge on a live world · Husk-held craft trying to dock.
- Pays: trade; healing booths and teleporters at Friendly standing.

**Plant-death colony (pre-core, dead)**
- What: pods round one dead plant hall; tubes between.
- Encounters: suited scavengers stripping the plant · a sealed pod still holding old air, with a squatter inside · turrets on the old alarm at the plant · Husks nesting in a pod with air · Vharn surveying it for seizure · nothing at all, just the sealed doors.
- Pays: generators and capacitors in the plant (repairable), Life Support, bulk salvage.

**Breached station, insides kept (either era)**
- What: one cluster opened by a breach; everything in place.
- Encounters: preserved rooms in full vacuum · a sealed back section with air · scavengers in suits · a turret still powered on solar · a crashed craft that caused the breach.
- Pays: devices broken at a quarter (DESIGN.md:952), stores untouched.

**Vharn outpost (in use)**
- What: a Vharn core compound on a barren world (DESIGN.md:231), dug in, shielded.
- Encounters: Vharn guards and patrols in the open · turrets and a shield lattice · a seized human ruin beside it being stripped · Vharn landing craft on the pads · prisoners' work crews (grim, never freed by rule: Sleepers are visitors) · a Husk attack on its edge.
- Pays: Vharn devices and stores at war cost.

**Starsilver mine (either era)**
- What: pits, a head-house over a shaft, ore cargo, a pad.
- Encounters: a rival crew in suits working it · a mining craft parked full · Vharn claim markers · vacuum fauna in the deep tunnels (when built) · a cave-in that cut the shaft in two.
- Pays: starsilver, cobalt, mining lasers, cargo.

**Mass-driver yard (pre-core)**
- What: a long decorative rail with a capacitor hall at its foot; ore pods downrange.
- Encounters: scavengers pulling capacitors · pods' craters with ore in them · turrets guarding the hall · a faction relighting it to sell ore off-world · nothing moving for kilometres.
- Pays: capacitors T3-T4, ore.

**Ice crater works (either era)**
- What: works in a crater floor in permanent shade.
- Encounters: deep cold in the shade · a crew camped in a hull on the rim · a breach in the processing hall · long leapers hunting along the rim's sunlit edge (live worlds) · Husks in the dark.
- Pays: ice, fuels in cargo.

**Beacon line and wayhouse (either era)**
- What: a line of posts across a plain to a small sealed shelter with Life Support.
- Encounters: a stranded scavenger in the shelter · a dead shelter, its air long gone · bandits watching the line · moon striders walking across it (harmless) · a crashed rover with its crew in suits.
- Pays: Life Support T1, lights, a refuge.

**Crashed landing field (either era)**
- What: a pad field with wrecks on and round it.
- Encounters: claimable coreless wrecks (DESIGN.md:1008) · scavengers cutting them · a turret on a wreck still powered · Husk-held hull · Vharn salvage team.
- Pays: whole craft, devices.

**Comms mast hill (either era)**
- What: a mast on a crater rim with a small sealed hut.
- Encounters: a broadcast still on air (pictograms and sound, no text) · a faction listening post · turrets on the old alarm · nobody.
- Pays: comms arrays, scanners.

### 11.6 How vacuum ruins read differently

- **No weather, no rot.** Nothing overgrows, nothing rusts in air. Ruins stay as they fell: sharp, dusty, still. Tracks and footprints last.
- **Breaches, not collapse.** The ruin is told by which rooms hold air and which don't.
- **Heat and cold do the ageing** (dressing): frost far out, bleaching close in.
- **Pre-core dies whole; core-era dies by building.** A pre-core colony is all dead at once; a core-era settlement has a lit building beside dark ones and empty pads.

### 11.7 Owner calls found

- **Solar by star distance and day length**: no rule found. Owner call.
- **Dust from craft as the only vacuum "weather"**: Proposed dressing.
- **Preserved insides after a breach**: Proposed dressing rule (decay roll softer in vacuum).
- **Space-pois.md's "welded" pressure-door state** clashes with "No locks" (decisions.md:418); this section doesn't use it.

---

## 12. What we have today (from the first pass)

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

## Earlier ideas, kept: POI and decorative ideas

**Kept whole from the first pass (22 Dec).** The owner: "Those are cool poi ideas, and can be largely decorative." Everything below is POI and decorative material: city forms, infrastructure kinds, failure states, the first build-first list and its conflicts. It does not reason from the tech sleepers and factions have; the main body above does. Headings are one level down; the text is unchanged, except the four invented devices, now marked decorative.

### The four invented devices as places to visit

The owner (22 Dec): "weather control, condensers, vactrain capsules and beam receivers. <-- these can be decorative and are good ideas for interesting places to visit". So none is a device. Each is a place, dressed with deco for the invented machine, and it pays in real devices and materials (components.py) from the core structures that ran it. Encounters are examples only.

- **Weather station** (the weather engine). Decorative mast field and control hall; a calm circle or a stuck storm round it is set dressing of the world's weather. You find: a control hall core structure, mast stumps, a camp sheltering in the calm. Pays: generators T3-T4, capacitors T3-T4, comms arrays, the Weather Forecast block, scanners. Encounters: survivors living in the calm who guard the hall; turrets on the old alarm; creatures sheltering from the storm in the mast yard.
- **Condenser farm** (condensers). Decorative towers with dry or crusted reservoirs on a desert world. No water device exists (DESIGN.md:1087), so it never makes water. You find: rows of tower shells, a pump-house core structure, a dry basin. Pays: solar panels, capacitors, generators, cargo containers holding refined materials. Encounters: a gang holding the pump house as a fort; burrowers in the dry basin; a caravan's hover camp in the towers' shade.
- **Vactrain line** (vactrain capsules). Decorative tube on pylons or buried; stations are core structures; capsules are decorative wrecks or small claimable hover craft. You find: a sealed tube with breaches, stations at 10-20 km, a capsule stuck mid-tube. Pays: hover plates, doors, Life Support at the stations, lights, cargo in stalled freight capsules. Encounters: creatures nesting in a breached stretch; squatters living in a station; a sealed stretch still holding old air on a foul world.
- **Receiver field** (beam receivers). Decorative receiver frames over a field, a substation core structure at the edge; the beam itself is sky dressing. You find: glassy frames, a control house, a faint light column at night. Pays: solar panels T2-T3 (the frames' real panels), capacitors, generators. Encounters: a faction outpost holding the only power in the region; turrets on the old alarm; scavengers stripping panels at night.

### 2. How a high-tech city differs from a mid-tech one

#### The organising ideas (Proposed)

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

#### What it looks like

- **From orbit, working:** lit lines (maglev spines) joining bright knots (arcologies); shield bubbles as pale discs; a tether rising; a green ring of terraformed land round a dead plain.
- **From orbit, fallen:** the lines go dark in stretches; a long dark scar where a floating highway or sky dock came down; a cable lying round the equator (space-pois.md:758); brownout flicker on the night side.
- **Ground level, working:** shade under decks; quiet; few people on the ground; guideways and bridges overhead; plazas under force-field roofs; pads at every height.
- **Ground level, fallen:** the ground deck is buried in what fell from above. Rubble ground cover (decisions.md:209). Hover cars stacked under the docks. A city that rots from the top down.

#### How gravity and air change it (Proposed, from the rulings)

| World | Form |
|---|---|
| 0.2 g, open air | Spire forests. Coreless towers past 30 storeys (decisions.md:233). Bridges 2.5x the 1 g span (24 rule 8). Long sky bridges, thin needles, few grav lifts (you can leap). |
| 0.2 g, airless | Domes and spires on the surface, most volume buried (place-patterns.md S5). Tubes between. |
| 1 g, open | Arcology clusters, deck cities, linear cities. Coreless to 30 storeys; megastructures past it. |
| 1 g, foul or thin air | Force-field plazas, shield-dome districts, sealed tubes. |
| 2.2 g and 5 g | No skyscrapers coreless (decisions.md:231). Tall only as core structures with their own gravity. Otherwise pit cities, dug-in districts, wide low halls. Squat-landers climb by ramps and lift platforms, never stairs or ladders (24 rule 8). |
| Thick air | Aerostat towns (space-pois.md:2776). Sky docks low. |
| Sea worlds | Platform cities on hover plates or pylons; tide locks. |

#### City forms (Proposed; examples, not a fixed set)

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

### 3. Infrastructure kinds

Format per item: **what** · **built from** (components.py) · **working** · **abandoned, still powered** · **fallen** · **pays** · **plays** · **scale**. All Proposed. "New device" means none exists.

#### 3.1 Movement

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

**Vactrain tube** (new; "vactrain" 0 hits) **[Decorative; good ideas for places to visit (owner, 22 Dec). Not a device we have.]**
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

#### 3.2 Space links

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

**Beamed power receiver** (new; "rectenna" 0 hits) **[Decorative; good ideas for places to visit (owner, 22 Dec). Not a device we have.]**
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

#### 3.3 Power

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

#### 3.4 Climate, weather and terraforming

**Weather engine** (named, world-themes.md:453, 1352; build on)
- What: a field of tall masts round a control hall, holding the sky.
- Built from: generators T4, capacitors T4, comms arrays, Weather Forecast block. The weather control itself is a **new device**. **[Decorative; good ideas for places to visit (owner, 22 Dec). Not a device we have.]**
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

#### 3.5 Water, air and food

**Atmospheric condensers** (new device) **[Decorative; good ideas for places to visit (owner, 22 Dec). Not a device we have.]**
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

#### 3.6 Comms and sensing

**Comms spire** (comms hub in poi-encounters 6; build on)
- What: a needle mast with comms arrays T3 up its height, the city's link to orbit.
- Plays: climb it for a view; a broadcast still on air; a landmark.

**Scanner picket** (scanners built)
- What: scanner blocks on towers in a ring round the city, feeding its turrets.
- Powered, abandoned: the ring still watches; turrets on the old alarm (decisions.md:369). No motion or proximity sensors (decisions.md:130): only scanner blocks.
- Plays: cut the picket's power before you walk in.

**Light lines** (new)
- What: light strips set in walkways leading to the teleporter hall, the healing booths, the pads. Wayfinding by light and signs (decisions.md:115).
- Fallen: dead strips still point the way.

#### 3.7 Defence

**Force-field fence** (emitters built)
- What: emitters every 10-20 m across a valley or round a city, a wall of light.
- Fallen: the brackets in a line, gaps where dead; animals using the gaps.

**Turret towers** (turrets built)
- What: towers on the city's edge with turrets and a shield.
- Powered, abandoned: still firing on the old alarm.

**District cores** (cores built)
- What: each building or district a core structure. The city is many claimable bases.
- Plays: hijack a district (DESIGN.md:488); hold it; power it.

#### 3.8 Production and logistics

**Fabricator halls** (poi-encounters 6; build on): one per district, fed by the freight glide line.

**Deconstructor yards** (new): where the city broke down its own waste; a pit of parts.

**Auto-miner fields** (auto-miner not built): rows of miners on an ore field outside the city, some still running.

**Container towers** (new): cargo containers stacked as a warehouse tower, grav lifts up the middle.

#### 3.9 Living

**Respawn and cryopod halls**, **clone farms** (poi-encounters 6). Build on: one per district, along the maglev.

**Ladder wells** (ladders built): beside every grav shaft (decisions.md:132). In a ruin these are the routes. Squat-lander districts use ramps and lift platforms instead (24 rule 8).

#### 3.10 What's left on the land

**Anchor blocks** (new): huge ground anchors for floating things. After the fall, anchors with cables leading to nothing, or to a wreck a kilometre away.

**Crash scars** (new): where a sky city or floating highway came down. Colossal remains as land (decisions.md:210): a long ridge of wreck with rooms set into it.

**Hover graveyards** (new): piles of hover craft under docks and along lanes, where they dropped when power went.

**Held clearings** (new): a calm circle in a storm, a breathable ring in foul air, a green ring on a dead plain. What a working weather or climate device leaves.

---

### 4. Failure states: how high tech fails

Mid-tech ruins rot from the ground up: rust, cracks, weeds, floods. **High-tech ruins fail from the top down and from the inside out:** what was held up falls; what was sealed opens; what was light gets heavy. This is what makes them distinct.

**Falls.** Anything held by hover plates or thrusters drops when its capacitors empty (decisions.md:88 "Nothing floats on a world"). Floating highways, sky docks, sky cities, hover cars, sky trams. They drop in order of which store emptied first, so a floating highway falls as a staircase.

**Weight returns.** Gravity needs power (decisions.md:214). Grav lifts are off when power goes (decisions.md:132): shafts become pits, grav lanes become tubes to walk. On heavy worlds, a core-built tower's interior goes from 1 g to the world's 2.2 g or 5 g (Proposed reading of 214): the building is suddenly a hazard to climb.

**Seals open.** Force fields drop (decisions.md:220): plaza roofs, gates, sea walls, hangar doors. A field room on a foul world fills with outside air; a wall above the sea lets the sea in.

**Seals hold.** Pressure doors stay shut; vactrain tubes hold vacuum on a breathable world. Doors open by hand (decisions.md:418); behind them may be no air.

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

### 5. What to build first (ranked, Proposed)

1. **Brownout cycle for infrastructure.** Each high-tech network and district carries a power state: full, solar-fed, dark. Solar-fed runs on the day cycle. Reuses capacitors and the brownout rule (decisions.md:74). It drives every failure state in section 4, so everything after this reads it. Biggest change to play: ruins that change with the time of day.
2. **Maglev, finished.** Stations, cars (hover-plate core structures), one powered loop car, fallen spans. The beam is built (InfraLayer.cs:863); this turns a repaint into a network. Linear cities (form C) follow from it.
3. **Teleporter archipelago and hover lanes.** On high-tech worlds, the planner skips roads between some places and lays hover lanes that cross water with no bridge. Cheap (it removes work), and it is the clearest "not a repaint" tell on the map.
4. **Grav lift towers with ladder wells.** Grav lifts are built and ruled for high-tech places (decisions.md:303). A half-lit tower is a new hazard and a new route.
5. **Fallen floating highways and crash scars.** Mostly static: deck slabs in the marsh, anchors, a stretch still hanging. Cheap to place, a skyline nothing else gives, and it shows the "falls from the top down" rule at a glance. The live floating stretch waits on the ride-height call.
6. **Force-field plazas and shield districts.** Devices built (decisions.md:220, 129, 135). Gives sealed and bubble cities.
7. **Space elevator foot and fallen cable as land.** Fits decisions.md:210; big from orbit; one per world at most.

---

### 6. Conflicts and owner calls found

- **Floating things vs "Nothing floats on a world"** (decisions.md:88). Kept: only powered hover-plate or thruster structures float, and they fall when power dies. Floating highways high up need a ride height Hover doesn't give (decisions.md:54; DESIGN.md:986). Owner call.
- **Local gravity and air fields are not built** (sci-fi-inspirations.md group 3). Gravity plates, climate towers and gravity pockets wait on them.
- **New devices** with no row in components.py: weather control, condensers, vactrain capsules, beam receivers (solar may stand in). "Nothing the owner did not ask for": each is a pick for the owner.
- **Squat-landers never use ladders** (24 rule 8) vs ladders as the emergency way (decisions.md:132). On heavy worlds the emergency way is a ramp.
- **Teleporters receiving without power** is a player-network line (DESIGN.md:1586); using it for ruins is Planning's reading.
- **Arcology height:** read as a megastructure (24 rule 7; decisions.md:232), under 1,060 m. Owner may want a figure.
- **Space elevator past the 1,060 m crossing** (decisions.md:331): the ride ends in a zone change; the cable above is a far model (space-pois.md:2833).
- **Grav lifts are cheap** (decisions.md:83), so grav lift towers pay little; the pay is in capacitors and generators.
- **Lockdown** stays the only exception to open doors (decisions.md:419): "seals hold" in section 4 means shut doors that open by hand, with bad air or vacuum behind.
- No ruling broken: no triggered spawns, no motion sensors, no locks, no written logs; turrets act on the old alarm only (decisions.md:368).
