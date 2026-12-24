# Ship forms: big ships, stations and crashes

This is the lead's spec, written after the owner rejected the first faction styles on 16 Nov 2026. The owner said: "these ship styles in the screenshots are fucking awful! They're the SAME FUCKING SHIP WITH BITS GLUED ON". Also: "THE CRASHES ALL LOOK THE SAME", "THEY DON'T LOOK LIKE A SPACE SHIP, THEY LOOK LIKE A SEA SHIP" and "the laziest fucking styling possible".

DESIGN.md section 5 had already set the direction. The first try ignored it:
- 1970s sci-fi paperback art, after Chris Foss;
- huge, chunky, asymmetric hulls with heavy industrial detail and oversized engines;
- bold livery;
- the more alien the builder, the weirder the ship.

**Read with** craft-design-rules.md (every ship, hovercraft and base design rule, and section 9's core structure spec sheet). No stock design starts until every component it carries is built (decisions.md "Ship designs wait for their components", 14 Dec).

## What went wrong

- **One shape for everyone.** Every faction was the same long box: a flat bottom, a chamfered bow and a little tower on top at the back. That is a sea ship: a hull on a waterline with a bridge on its deck.
- **The hull came from the rooms.** It was built as a box round its rooms, and a "style" only added parts and paint. Laying rooms along a faction's own arrangement is what keeps rule 1 from doing this again.
- **Crashes were the same too.** Every crash was the same hull lying the same way.

## Rules for every big ship

1. **Arrangement, then rooms, then hull** (owner, 24 Dec: "It reduces wasted space"; in place of this spec's first rule, which made the outer form before any room). Each faction has its own body plans, and a body plan is an arrangement: where the drives, spine, pods, holds, bridge and guns go, with two or three big shapes chosen for looks and a rough sketch of the silhouette. Looks come before saved space (owner, 24 Dec: "Interesting ships are more important than wasted space"). Rooms, corridors, engines and cargo are laid along it, each at the size it needs. The hull is then built close round them and shaped, by the rules below. Outline and rooms are adjusted together: a dull outline moves the rooms, the big shapes stay, and space left over gets a use, or is trimmed where that costs nothing in looks. How, step by step: craft-design-rules.md section 12.
2. **A spaceship, not a sea ship:**
   - Ships are built round a thrust axis, with the drives at the stern and mass all round the axis: above, below and to the sides.
   - By default there is no flat keel, no deck with a tower on it, and no waterline. A decked hull is allowed as one form among many, never the default for every ship or wreck (owner, 11 Dec: "look, it's fine, ships can have that, it just isn't supposed to be the default for every ship wreck out there").
   - A ship rolled 90 degrees still reads as a ship: there is no obvious "up".
3. **The bridge is not a tower on a deck by default.** It sits in the nose, in a blister above or below, in a sponson, or buried deep inside; a high bridge on a decked hull goes with that form only (rule 2).
4. **The machinery shows.** Oversized drive clusters, propellant tanks (spheres and cylinders), radiator panels, open trusses, masts and dishes, docking collars, hangar mouths, cargo racks, armour slabs, and turrets on several faces. All of it is made from our own blocks and components in the right amounts, and it flies by the same rules as the player's ships.
5. **Asymmetry, Foss style,** for every faction except the Kessari, who are perfectly symmetric.
6. **Variety everywhere, inside and out.** The owner (16 Nov): "ideally, we'd have a lot of procgen variety in ALL ships regardless of size or faction, inside and out." So:
   - each faction has several body plans per size, not one;
   - each roll varies its length, module count, layout and which traits appear;
   - interiors vary too: deck count and layout, how the corridors run, which rooms appear and how they're furnished. Rooms themselves are made by hand, a set for each faction, and the generator picks, places and dresses them (owner, 24 Dec; craft-design-rules.md 12).
   - No two rolls may look like copies, from outside or inside. This holds for the smallest craft and the biggest capital ship alike.
7. **Livery comes last.** With livery greyed out, every faction must still read by its form alone, at long range, from any side.

## Body plans by faction

| Faction | Body plan | Reads at range as |
| --- | --- | --- |
| Freeholders | A long open truss spine with mismatched modules clamped on at odd angles and in odd sizes: habitat cans, containers and tanks. A cluster of mismatched salvaged drives of different sizes at the stern, and a small command pod on the spine's nose. Lumpy and lopsided | A thin spine carrying irregular lumps |
| Meridian Combine | Clean, massive slabs. A long, thick spine (square or hex section), an armoured prow block like a hammerhead, and a huge engine block at the stern with 4 to 8 big bells. Sponsons or short wings amidships carry hangars. Few greebles, big flat faces | A hammer or dumbbell: a heavy prow, a long spine and a heavier engine block |
| Ledger Exchange | A short, fat round core inside a cradle frame. Rings of container pods all round it (above, below and on the sides), a bulbous forward hab sphere and round tanks. Wide and round | A fat seed pod bristling with blocks |
| Carrion Reavers | Short, stubby and heavy-nosed. A huge ram prow made of wedges of overlapping armour plates. Often two halves of different ships welded together, so the parts are mismatched in size and colour. Trophy hull pieces from other factions hang on it, spikes stick out, and oversized drives are bolted on unevenly | A wedge-nosed brute with a jagged outline |
| Kessari Clans | Machine builders. Perfect 4-fold or 6-fold radial symmetry round the thrust axis. An open lattice frame of repeated identical modules with bare machinery, rings, and rows of glowing status lights | A see-through symmetric lattice |
| Vharn Dominion | Alien. A chain of 3 to 6 bulbous segments that taper like a thorax and abdomen, joined by narrow waists. Long curved blades and fins sweep back asymmetrically, and the prow is a needle or mandible-like forks. Dark carapace with glowing markings | A wasp or insect |
| Husks | Any faction's ship, hijacked. The drive section is torn open and the prow is crumpled from ramming. Flesh masses bulge out through hull breaches outside as well as inside, and its own lights flicker wrong. Worms stick out of the meat, and once the ship sets a heading to ram, they reach out toward the ship it's going for (owner, 16 Nov: "The Husk ships should have warms sticking out of the meat, which reach out to the ship they're going to ram once they set a heading") | That faction's form, wounded and overgrown, writhing |

Stations follow the same body plans scaled up: a Meridian slab arcology, an Exchange pod-ring market, a Kessari lattice spire, a Vharn hive of segments, a Freeholder raft of clamped modules, a Reaver haven welded into a hollowed asteroid.


**Samples (26 Nov):** the first forms sheet, five rolls per faction plus Husk hulls: [capital-forms-sheet.jpg](ship-forms/capital-forms-sheet.jpg), and the same rolls greyed: [capital-forms-grey.png](ship-forms/capital-forms-grey.png). The small craft likewise: [small-craft-sheet.png](ship-forms/small-craft-sheet.png) and [small-craft-grey.png](ship-forms/small-craft-grey.png). The capital generator is `ShipForm*.cs` in poi-generator on branch `proto/shipforms` (pushed 26 Nov, 35 commits past test-build, its tip a WIP on interiors).
## Small craft

The lone Freeholder trader or scout in the start sky (`SmallCraft` in building, merged 16 Nov in batch2 c9e3a8be) is still the old box on stilts. It flies, lands, runs and burns fuel correctly, but its form doesn't follow these rules yet. The owner accepted it as it is (16 Nov): "It's fine for the starter planet trader ship, in this case it's acceptable." So it stays. **Superseded (owner, 1 Dec):** the start sky's trader and scout are redesigned to these rules too, as working ships with a real NPC pilot (root-fix-tasks.md F49; DESIGN.md, "NPC ships work"). Each faction's fighters and gunships still come later from that faction's own body plan, through the same body-plan code at small scale.

## Crashes

The faction comes from the region: the world's place on the journey to the core and the factions present there (see the "journey to the core" section of DESIGN.md). Every crash rolls each of these:

- **How it came down:**
  - a belly slide, with a long gouged trench and spoil banks;
  - nose first, with the stern up in the air;
  - broken into two or three sections strung along its path;
  - on its side;
  - upside down;
  - half sunk in water, sand, snow or marsh;
  - buried with only the stern showing.
- **What broke:** a crumpled prow; torn sections showing their decks; drives and pods thrown clear into a debris field; scorch on the ground. The terrain itself is cut to match: a crater, a trench or a burn.
- **Age:** fresh (smoke, small fires, bright metal) or old (rust, sand drifts, plants growing through, collapsed sections).

## Interiors that work

**How the rooms are designed** is craft-design-rules.md section 12: each faction has its own interior look, unlike the player blueprints', and its ships are made without the owner guiding each step (owner, 24 Dec).

Owner, 26 Nov: every ship, of every size and faction, is laid out as a working vessel, with crew and passenger living quarters, operational areas, and storage and drive spaces, arranged the way a real crew would need them. The reference is the Traveller deck plans at https://www.ace-dog.com/Traveller/DeckPlans/DECKPLAN.HTM (free traders, scouts, liners, escorts, mercenary cruisers and troop carriers, deck by deck): for layout ideas only, with GalHack's own names and figures, as DESIGN.md asks of Traveller ideas.

- **Space by role and size, before rooms.** A ship's volume is budgeted by her role first, then laid along the body plan (rule 1): a freighter is mostly cargo hold, a liner mostly staterooms and lounges, a warship mostly weapons, armour, magazines and crew, a carrier mostly hangar and launch bays, a miner mostly ore holds and processing. Small craft get the same rule scaled down: a cockpit, a bunk or two, a galley corner, a hold and the drive.
- **Crew from the ship.** Crew size follows hull size and role (pilots, engineers, gunners, hangar and mining crews, stewards on a liner). Every crew member and passenger has a berth, so berths are at least crew plus passengers.
- **Living quarters:** staterooms (officers apart from crew on bigger ships), washrooms, a galley and mess or common room, a medbay, and low berths (cryopods, F8's block) where the role carries cold passengers. Passenger staterooms cluster round their own lounge.
- **Operational areas:** the bridge (where rule 3 puts it), sensors, comms and the ship's computer; engineering with the power plant and drives; fire control and turrets on warships; hangars and launch bays on carriers; processing bays on miners; life support.
- **Emitters away from people** (owner, 12 Dec, T7.42: "the procgen musn't place radiation emitting components in foot traffic areas"): thrusters, generators and drives give off radiation while on, so they sit in engineering, engine bays and on outer faces, with each one's reach kept clear of corridors, rooms crew use, stairs and doors. The layout check counts 0 foot-traffic cells inside a running emitter's reach.
- **Storage and drive spaces:** cargo holds by the big doors and ramps, ship's stores, lockers and an armoury; fuel in core storage (DESIGN.md: no fuel tanks); the drives where the body plan puts its drive section (a Freeholder's stern cluster, a Kessari's thrust axis, a Vharn's rear segment).
- **Faction ways of carrying cargo.** The Ledger Exchange keeps its cargo outside the hull, in the containers racked all round its core (the coloured blocks on the forms sheet; owner, 26 Nov). So an Exchange freighter's inside has little or no hold: its storage is the container racks, worked from a handling room or control station with an airlock or crawlway out to the racks, and its interior budget goes to crew, the container handling gear and a small secure hold for valuables. A container is its own thing on the rack: it can be shot off, dropped or cut free and looted. The Freeholders do the same (owner, 26 Nov): the containers and tanks clamped along their spine are their cargo and fuel, outside the hull, so a Freeholder freighter's inside is its habitat cans, command pod and drive cluster, joined by a passage along the spine, with the clamped containers reached from that passage or by suit. Being salvaged and mismatched, theirs come in odd sizes and can be lost the same way.
- **The same parts as a player ship** (owner, 26 Nov). Every ship is built from the player's own blocks and devices, placed where they work, so a ship that is boarded, claimed or salvaged runs as it is: a core and command chair or cockpit at the bridge; generators, fuel in core storage enough for what it draws (power draw is the only limit: DESIGN.md, no CPU); thrusters on every axis it needs, with enough thrust for its mass, plus landing gear on ships that land; life support and air; constructors and stores by role; turrets and fixed weapons with clear firing arcs that don't fire through the ship or each other; and shield generators (shared/Items/data/blocks.json `shield-generator`) whose bubbles, sphere or oval as set on each (owner, 21 Dec), cover the hull between them without touching: bubbles that touch fry every generator involved (owner, 12 Nov; DESIGN.md, shields), so a big ship's generators are spaced along it, any part left outside the bubbles is unprotected, and a ship's bubbles are kept clear of what it docks or parks beside. Device figures are the player's (blocks.json, power.json), never special NPC values.
- **Getting about:** corridors link every space; airlocks at every hatch; ladders or lifts between decks; and a crew can reach every drive, tank and plant room for repair (one of the reference plans, as first published, had no access hatch to its drives).
- **Starting point:** the hull builder's room fitting today (`HullVessel.Rooms.cs`, `HullVessel.Fit.cs`: bays, corridors, purposes such as `engine-room`), which already fits rooms inside a hull. Rule 1 now turns that order round: the rooms are laid out first and the hull is built round them, so this is a source of parts, not the way of working.

## What Empyrion's ship blueprints show

Source: the Empyrion inspector (local, `floorplan-refs/tools-09/inspector`), its ship figures over every ship blueprint: the game's own ships in `Content/Prefabs` (56 small vessels, 18 hover vessels, 460 capital vessels) and the stock player designs in `Content/PrefabsStock` (26 small, 26 hover, 16 capital). Sizes are in blocks, which the 1 m grid's count rule reads as metres (grid-figures.md section 6). Thrusters are counted as devices, one per thruster, by the way they push; ship axes are +z forward, +y up. Numbers and habits only: nothing is copied, and where Empyrion differs from the rules above, the rules above win.

| | Small vessel (stock / game) | Hover vessel (stock / game) | Capital vessel (stock / game) |
|---|---|---|---|
| Length x width x height (median, cells) | 20 x 21 x 6 / 26 x 18 x 8 | 13 x 9 x 6 / 14 x 9 x 5 | 35 x 21 x 9 / 48 x 25 x 13 |
| Length range (p10 to p90) | 12 to 35 / 12 to 47 | 8 to 20 / 8 to 20 | 17 to 59 / 14 to 87 |
| Blocks (median) | 422 / 362 | 209 / 167 | 1,950 / 3,260 |
| Fill of the bounding box | 23% / 15% | 33% / 31% | 26% / 20% |
| Thrusters per 100 blocks | 4.4 / 2.4 | 5.3 / 5.0 | 1.7 / 1.1 |
| Thrust by direction (share of thrusters) | forward 25, up 23, down 16, back 14, sides 11 each | up 51, forward 15, back and sides 10 each | up 28, down 19, forward 17, back 14, sides 11 each |
| Cockpit along the length (0 stern, 1 bow) and height | 0.73, 0.46 / 0.71, 0.38 | 0.67, 0.43 / 0.58, 0.50 | 0.91, 0.64 / 0.53, 0.62 |
| Block centre along the length | 0.45 / 0.45 | 0.47 / 0.47 | 0.45 / 0.46 |
| Per ship: generators, weapons, doors, containers | 4.5, 4, 0, 1 / 1, 0, 0, 2 | 3, 0, 0, 1 / 1, 0, 0, 1.5 | 12.5, 8, 11.5, 6 / 4, 6, 8.5, 10 |

**What they teach.**
- **Thrust on all six faces.** Every class carries thrusters pushing every way, and no ship is a stern drive alone: a capital ship has about as many thrusters pushing forward as back, plus a share of lift. Our generated ships fly by the same rules as the player's (rule 4), so they carry manoeuvring thrust on every face, sized to their mass (grid-figures.md section 5). Rule 2's "drives at the stern" is the main drive; the small ones sit all round.
- **Lift outweighs its opposite.** Up-pushing thrust is the largest share on hover and capital vessels (51% and 22 to 28%), above down-pushing (1% and 19 to 20%): ships are built to hold themselves against gravity. A hover vessel is half lift.
- **Small craft are wide and flat; hover craft compact.** A small vessel is nearly as wide as it is long (1.1 to 1.3 to 1) and two to three times wider than tall: wings and side pods. A hover vessel is about 1.6 to 1.8 long per wide and short. Capital vessels are about 1.7 long per wide and twice as wide as tall.
- **Mostly empty boxes.** Only 15 to 33% of a ship's bounding box is block: hulls are shells with wings, pods and gaps, not solid bricks. A generated hull that fills its box reads as a brick.
- **The pilot sits forward; the weight sits aft of centre.** Cockpits sit at 0.7 of the length on small craft and 0.9 on the stock capital ships, while the block centre sits just behind the middle (0.45), where the drives and tanks are.
- **Player designs carry more of everything.** Stock player ships carry 3 to 4 times the generators of the game's own (4.5 against 1 on small craft, 12.5 against 4 on capital ships), more weapons, and twice the thrusters per block on small craft. The game's own ships include wrecks and dressing, so the stock designs are the better guide to a working, flown ship.
- **Gimballed thrusters are common.** Directional (gimballed) thrusters are the most used kind on small vessels and a large share on capital and hover vessels. Their counted direction is their mounting only.

**Where Empyrion differs from these rules.** Empyrion's capital ships put the bridge high (0.6 of the height) and many read as decked hulls with a superstructure. That form is allowed as one among many, never the default for every ship or wreck (rules 2 and 3; owner, 11 Dec).

## Gates

1. **Forms.** Before any finished room, livery or test work, build only the six outer forms plus a Husk one, each round a rough layout of plain volumes for its rooms, engines and cargo (rule 1), five rolls each, greyed out, at a 3/4 view from a little above. Put them on one contact sheet. The lead checks it, then the owner sees it.
2. **Crashes.** One contact sheet of 12 crash sites from fresh seeds. No two may share pose, faction and breakup.
3. **Checks.** The silhouette check counts as proof only alongside the sheets, never instead of them. It weighs outlines without the hull under test and with livery off, and needs 30 of 30 on two fresh runs.
4. **Interiors.** A deck-plan sheet for one roll of each faction and role, top-down per deck with rooms labelled, and a check over 50 fresh rolls: every space the role needs is present, every space is reachable from an airlock, berths cover crew and passengers, and every drive, tank and plant room has crew access. The same check also flies each roll on its own thrusters under the player's flight model, balances its power (generators cover full draw), and finds no turret arc blocked by its own hull and no two shields' coverage overlapping.
5. **Figures** (from "What Empyrion's ship blueprints show"). A check over 50 fresh rolls per class and faction measures each hull as that section does: thrusters push on all six faces; lift is at least the thrust opposite it; 15 to 35% of the bounding box is block; thrusters per 100 blocks fall near the class's (small craft 2 to 5, hover craft about 5, capital ships 1 to 2); a working ship carries generators and weapons near the stock player designs, while a wreck may carry fewer. Proportions are not gated: each body plan sets its own (rule 1).
