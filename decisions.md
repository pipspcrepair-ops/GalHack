# Owner decisions

Every ruling the owner has given, one line each, dated, with the owner's key words and where it now lives. **Before asking the owner anything, grep this file first.** Any answer the owner gives is added here the same day, and written into the doc it points to. Full answers word for word: decisions-verbatim.md. Detail: follow the pointer (§ is a DESIGN.md section unless another doc is named). A line marked "(from Planning's notes)" quotes a planning record, not the owner's own words.

Topics: [Start and journey](#start-and-journey) · [Sleepers, death and respawn](#sleepers-death-and-respawn) · [Tools, gathering and crafting](#tools-gathering-and-crafting) · [Cores, modes and vessels](#cores-modes-and-vessels) · [Devices, tiers and unlocks](#devices-tiers-and-unlocks) · [Travel, warp, fold and maps](#travel-warp-fold-and-maps) · [Worlds, air and types](#worlds-air-and-types) · [Husks](#husks) · [Factions, trade and people](#factions-trade-and-people) · [Places and doors](#places-and-doors) · [UI and HUD](#ui-and-hud) · [Art, assets and performance](#art-assets-and-performance) · [Tone and content rules](#tone-and-content-rules) · [Open](#open) · [Later](#later)

## Rulings

### Start and journey

- **Start world**: players always begin on an outer-rim world that is a non-hostile world: breathable air and a climate a person survives outside in, so not a vacuum, lava, frozen or barren world; the search picks it, nothing makes it so. "the only thing I'd ask is that on start, the bunker is placed on non-hostile world" (9 Dec); no other start requirement. Its low danger comes from depth, as for every rim world: depth is the barometer of danger, the rim quieter and safe from big threats. "Rim depth is still the barometer of danger. Rim is quieter and safe from big threats then close to the core, we discussed difficulty bands before" (9 Dec); picking a world is for testing. "the player always begins from an outer rim world" (4 Dec) → §19, §4 "Starting on the border"
- **Start size**: a start world is a 16 km world (1 g); 8, 32 and 64 km worlds aren't starts. Asked whether a start can be a dangerous high-gravity world after 32 km starts at 2.2 g left the Skiff unable to climb: "16 km, please" (12 Dec) → §19, F66
- **Custom starts**: setting depth and world size is a test feature only. "this feature is for testing only" (4 Dec). The rim is the default; the test build may pick any depth band toward the core, and the planet type, size and the like, all allowed exceptions to the ordinary start, each only a requirement into the one generator, never a second path. "Yes, add them. We should never have a second path" (10 Dec). "Test also allows us to select which planet type and such, but those are also exceptions". "Yes, the rim exception will be the default, but for the current test build, we can select any band relative to the core" (9 Dec) → §19, root-fix-tasks.md F66
- **No tutorial, no glossary**: "There is no tutorial at all... And there is no glossary, either" (4 Dec) → §1 Scope
- **Early path**: ship, moon, starsilver and warp drive, explore the system, warp to the high-gravity world, fold crystal and fold drive, neighbouring stars; wrecks carry starsilver or fold crystal as a stranded player's safety net (1 Dec) → §7, root-fix-tasks.md T6.1
- **Session shape**: the journey from rim to core and the early path, with no hour figures; the small-vessel and capital-ship times went with size classes. The same day, DESIGN.md's other size-class leftovers (structure class, stage names, accuracy rows) and found-only items were brought in line with the earlier rulings. "Your propose replacement is suitable" (9 Dec) → §1 table
- **Journey to the core**: rim (quiet), faction space, war zone, Vharn space, core, accretion disc. "there is a rythm on the players journey to the core" (15 Nov) → §1 "The journey to the core"
- **Vharn early**: their scouts and outposts may appear on rim and start worlds, once their ships, POIs and AI exist. "it's for later" (4 Dec) → §1, §7

### Sleepers, death and respawn

- **Corpse where you die**: the corpse and bag stay in whatever world the sleeper is in, a cabin world included; any bag goes once emptied. "any world they're currently in, including cabin world" (6 Dec) → root-fix-tasks.md T2.3, T2.7; DESIGN 705
- **Sleepers, never castaways**: the player is a sleeper, the faction the Sleepers (13 Nov) → §1
- **Death drop**: the bag holds everything not on the Belt. "Everything that isn't in the players belt is dropped" (4 Dec) → §8, §19
- **The Belt**: the personal toolbar is called the Belt; "bag" means only the death drop (4 Dec) → §8, §13
- **One Home flag**: Home is the structure holding your home cryopod; auto-transmit sends there (4 Dec, agreed) → §18 "Home and auto-transmit"
- **Crash suit**: the orange crash suit is Light armour, the default with nothing else on (4 Dec) → §9
- **Unlocks per sleeper**: an unlock is the sleeper's own; teammates may use the device, only that sleeper can order it made. "only the teammate who used the cyber module can order a fabrication of it" (4 Dec) → §7 "Per player"
- **Finds reveal branches, no cyber modules**: the first time a sleeper holds a found thing (anything: weapons, armour, devices, tools, blocks such as precursor plating), its branch is revealed for them; nodes still cost skill points; per sleeper, and things can be passed round. "I reveals the branch", "Everything. If we want to unlock precursor plating, we need to recover precursor plating", "Still per player. Players can pass it around." (7 Dec) → §7 "Tech tree", root-fix-tasks.md F39
- **Skill points, not level bands**: points buy tree nodes with prerequisites; spare points are tradeable; finds reveal branches. "reward players skill points" (4 Dec) → §7 "Tech tree"
- **Gravity by size**: 0.2 g on 8 km worlds and moons, 1 g at 16 km, 2.2 g at 32 km, 5 g at 64 km (22 Nov; the 0.2 and 2.2 g figures are Planning's reading, from Planning's notes) → §8, solar-systems.md §8

### Tools, gathering and crafting

- **Damaged blocks taken back** (Planning's option A, as the owner chose it): a damaged block of ours comes back as its components scaled by its health; only a whole block comes back as itself, into the pack. "Go with A" (6 Dec) → root-fix-tasks.md T7.31, DESIGN "Sleeper tool"
- **Sleeper tool**: renamed from Survival tool; its function stays as is. "should not be changed" (4 Dec) → §9
- **Who yields materials**: Sleeper tool now; chainsaw and harvester blades later extract from trees, animals and NPCs; drills mine ore and can kill but extract nothing from what they kill. Multi-tool retired (4 Dec) → §9
- **Coreless blocks**: a block not attached to our core comes back as its construction components (4 Dec) → §9, §10, §16
- **Constructors**: Survival constructor is the old name for the Portable constructor; Fabricator T1 builds T1 blocks, including T1 warp and fold drives (4 Dec) → §7, §10
- **Scanner**: one object, made in the suit fabricator; core structures have their own scanner block (4 Dec) → §9
- **No O2 or water generators**: "The 02 and water generators are out of the game" (4 Dec) → §13
- **Fuels are refined**: warp and fold materials are refined into fuel before use (4 Dec) → §13

### Cores, modes and vessels

- **Hover can't lift from depth**: a hull in Hover keyed in deeper than its plates' ride height is trapped: in Hover nothing is cut, it reads 0 m/s, and the console says so; it is dug out by hand or lifted in Flight. Within its ride height it lifts off as before. "It's trapped, hover is a soft force." (7 Dec) → root-fix-tasks.md T1.16, DESIGN "Clean liftoff"
- **Lift-off cuts only with lift**: switching to ship or Hover mode (owner, 7 Dec: "same applied if it was set to Hover mode") leaves a buried hull keyed in and the ground whole; the ground crumbles only when the hull has lift (Planning reads it as upward thrust past its weight), and a hull with no thrust never shows movement. "Like, the ground above shouldn't disintegrate automatical when switched to ship mode, it should disintegrate when there's lift!" (7 Dec) → root-fix-tasks.md T1.16, DESIGN "Clean liftoff"
- **Lift-off destroys the decos over it**: decos and props in the cut, or resting on ground it removes, are destroyed with it; nothing hovers or blocks the climb. "In this instance the decos should get destroyed too" (7 Dec) → root-fix-tasks.md T1.16, DESIGN "Clean liftoff"
- **Decos on dug ground are destroyed**: any dig (the tool, a crater) that takes the ground from under a deco destroys it, as lift-off does. "Destroyed too" (7 Dec) → root-fix-tasks.md T4.5 "Nothing rests on ground that is gone"
- **One 1 m block, one core**: one block size for everything, one core with Base, Hover and Flight; no size classes. "we use one brick size for everything, now" (12 and 22 Nov) → §11, one-metre-grid.md
- **Mode switch any time**: a ship switched to base falls under gravity, or is pinned in place in space (4 Dec) → §12 "Ship to base"
- **Flight vs Hover**: Flight holds altitude near the ground; Hover hovers, costs less power and is the steadier weapons platform (4 Dec) → §12, §14
- **Unpowered ships stop**: a ship that loses its last pilot's chair powers off and, in space, gradually comes to a stop so nothing drifts forever (4 Dec) → §12
- **Two crew roles**: Pilot and Gunner; no navigation role (4 Dec) → §12, root-fix-tasks.md
- **Core a coreless place**: a core put on any coreless POI makes it yours to build onto. "It's a fundamental feature" (6 Dec) → root-fix-tasks.md F34, DESIGN "Welding"
- **No chairs on others' cores**: replace the core with ours or hack it to the Sleepers (17 Nov, 4 Dec) → §16
- **No CPU**: power draw is the limit; capacitors leak and explode (12 Nov) → §13
- **No fuel tanks**: all fuel sits in core storage; the panel shows minutes of fuel left, no gauges or fill buttons (15 Nov, 4 Dec) → §13, §20
- **Everything draws from capacitors**: generators and solar charge them; Life Support uses power only (15 Nov) → §13
- **Capacitor tiers, meagre core**: capacitors T1 to T3 (T1 to T4 since 12 Dec); the core's own holds only enough for lights, never for flight; generators top up gradually, burning fuel, and pause at 100%; thrusters, shields, weapons, lights, Life Support, gravity and a manufacturing fabricator drain them; every component but plain blocks draws from capacitors, never straight from a generator (7 Dec) → §13, root-fix-tasks.md T4.11
- **Life Support**: the name in every instance; it gives air inside enclosed core structures; the core gives no air (23 Nov, 4 Dec) → §12
- **Survival climate pod**: independent of any core, burns fuel put in its storage. "The pod needs fuel put inside it's storage" (4 Dec) → §9
- **Everything is destructible** (18 and 22 Nov) → §11
- **Nothing floats on a world**: severed pieces fall on a planet or in a cabin space; in space loose pieces may drift (12 Nov) → §11
- **Generated vessels**: every vessel and structure the player meets is generated in its faction's style and flies only by its build (15 Nov) → §5
- **A sea-ship form is allowed, never the default**: a decked hull with its bridge high on it is one form a ship or wreck may have, not what every ship or wreck looks like. "look, it's fine, ships can have that, it just isn't supposed to be the default for every ship wreck out there" (11 Dec), on Empyrion's capital ships → ship-forms.md rules 2 and 3, §5 "A spaceship, not a sea ship"

### Devices, tiers and unlocks

- **Starter blueprints are hand-made**: the stock blueprint library is designed by hand through the Designer, not rolled by the ship generator. "Hand-made" (12 Dec) → T7.39
- **Tiers grow by one block each way**: each tier is one block bigger in width, height and length than the one below, heavier, draws more power, and is 2.5 times as powerful; Fabricator T1 2×2×2, cargo container T1 1×1×2; the fold drive's reach (30, 75 LY) and the scanner block's range (2.5, 6.25, 15.6 km) follow it too: "Actually, yeah 2.5 to keep in consistent". "they increase size with tiers by one block in width, height and length with each tier" (7 Dec) → §11, root-fix-tasks.md T7.34
- **Tech tiers, not size classes**: higher tiers are heavier, more efficient and cover a wider area. "They become heavier, but more energy efficient and cover a wider area" (4 Dec) → §12, §15
- **Scanner blocks**: "Tier 1, 2, 3 scanners. They cover a wider area" (4 Dec) → §12
- **Shield bubbles**: several per ship if bubbles don't touch; touching bubbles fry every generator involved (12 Nov) → §15
- **Shield recharge**: shields draw power from the capacitors like every device, more while recharging, and also burn dribbles of fold crystal from core storage while recharging, never while off (15 Nov) → §13 "Fold crystal", §15
- **Flat parts stay flat**: hover plates, like solar panels, stay one block thick and grow only in width and length at each tier. "Stay flat" (11 Dec) → T7.34
- **Bigger tiers win on space too**: a higher tier gives at least as much output per block as lower tiers, as well as more per tonne and per unit of power (asked, after the +1-each-way rule made big tiers lose per block). "B, big wins on space" (11 Dec) → T7.34
- **Thrusters: square end, round ribbed nozzle, longer jets; output follows volume**: thruster tiers 1×1×2, 2×2×3, 3×3×5, 4×4×7, 5×5×9 (2 to 225 blocks), the block's end face always square, holding a round, ribbed nozzle bell at one end, the rest a rectangular block; today's short stepped bell kept with ribs added, not Empyrion's box-wide nozzle ; the nozzle fills whole blocks, the body the rest, so a hull seals cleanly against the body's full faces while the nozzle's blocks stand open (owner, 12 Dec: "It's important that the nozzle is whole blocks since it's important for sealing hulls"; "Keep in mind those, the nozzle should be whole blocks."), about 30% of the length rounded: T1 1 of 2, T2 1 of 3, T3 2 of 5, T4 2 of 7, T5 3 of 9 (Planning's figures, shown and approved: "Yeah that's good") (owner, 12 Dec, shown both: "Keep ours plus ribs"; in the designer's session: "So the nozzle is at one end of the thruster, the rest if composed if a rectangular block"; "The thruster nozzles are round and ribbed, like real life thrusters"), after Empyrion's jets but not its sizes; output follows volume, so a bigger part always beats the same space of small ones (each tier 25% more per block, Planning's figure). "use that, since we want to be able to have really fucking big thrusters for big ships. Output follows volume, the output should always make sense economically, so when scaling up, it makes more sense to use bigger thrusters than a lot of little ones." (12 Dec) → T7.34
- **Every device's sizes set** (12 Dec): generator and cargo 1×1×2, 2×2×3, 3×3×4, 4×4×5; capacitor 2×2×1, 3×3×2, 3×4×4, 4×5×5 (four tiers); fabricator 2×2×2, 3×3×3, 4×4×4; warp drive 3×2×5, 3×3×6; fold drive 3×3×3, 6×6×6; shield 2×1×2, 3×2×3, 4×3×4; hover plate 1×1×1, 2×1×2, 3×1×3; gyro 1×1×1, 2×2×2, 3×3×3; scanner 1×1×1, 3×2×1, 3×3×1; solar as drafted; grav lift 2×2×2; portable fabricator 1×2×1. Ranges keep ×2.5 a tier (Planning's reading). → T7.34
- **Landing gear, seats and benches come in styles, not tiers** (12 Dec): one tier, many styles, picked like a construction block's shape; seats and benches are one block. "I think these should come as a single tier with multiple styles we can choose, like a construction block" → T7.34
- **Weapons are shaped per weapon** (12 Dec; refines 11 Dec's one size per mount): "Weapons, no. They're shaped per weapon. They aren't like the other components." → T7.34
- **No cockpits** (12 Dec): "Cockpits, let's scrap them entirely." A structure is flown from its command chair. → T7.34
- **Drills, harvesters, comms** (12 Dec): drill T1 a 3×3×4 conical mechanical drill (several per structure, several voxels at a time), T2 a 2×2×4 mining laser, T3 a 3×3×5 mining laser taking voxel clusters, each faster and hungrier; harvesters tiered T1 3×1×1, T2 5×2×2, T3 7×3×3, all mechanical cylindrical grinders, faster and hungrier each tier; comms array Empyrion's antennas. Replaces 12 Nov's 1×6×1 drill. → T7.34
- **Tall structures keep real height; dead machines are places** (12 Dec, on F10's two questions, drawn): wind turbines, cooling towers, stacks and masts keep real height up to about 200 m, read as landmarks from far off; colossal dead machines are places with rooms inside (decks, a cockpit, an engine room) and their own encounters. "1A, 2B" → F10
- **Shape list and living set approved** (12 Dec): shape-list.md's shapes in ten families (101 listed, 100 after `notched` was dropped) and living-fittings-list.md at the owner's sizes. "I approve it" → T7.38, T7.40
- **Nothing outside a part's box** (12 Dec, in the designer's session, on a fabricator arm drawn outside its face): every part and detail of every grid component lies inside its own blocks (free-placed survival devices excepted, owner, 12 Dec); nothing stands proud of a face; face detail is recessed (cut in, never laid coplanar on the face, so no z-fighting). Detail is wanted (arms, nozzles, screens, vents), inside the box: "If you want details like that, have them contained in the defined block area". "No man, no extraneous details outside the defined block, it's shit design to do that" → T7.34, §12
- **Displays and bays on the front only** (12 Dec, in the designer's session): each grid component's data names one front, its working face meant to face into a room, set by the builder when placing and marked in the preview; displays and hollowed bays go on it only; faces meant against a wall or outside stay plain and solid. "And don't put displays on sides that are intended to be against a wall or on the outside" → T7.34, T7.41
- **Nothing floats in a hollow** (12 Dec, in the designer's session): every display, arm or detail in a hollow is fixed to the hollow's solid walls or back; nothing sits free in the void (the nothing-floats rule, inside blocks). "if you have a hollow out part, then for the love of god don't hover a display in mid air where the part is hollowed out" → T7.34, T7.41
- **Hollows never seal** (12 Dec, in the designer's session): a block may have hollows cut in for detail (warp and fold drives, fabricators, shields and the like), but a face with any hollow doesn't seal; only a face solid across its whole area seals (a glazed bay counts as a hollow, Planning's reading). "We can have hollowed out portions of blocks for decorating, like the warp, fold, fabricators, shields, etc, but we should be away that any hollowed out parts cannot form a seal" → T7.34, §12
- **Which components seal is shown** (12 Dec, in the designer's session): every component's seal set per block by one rule (closed housing seals, open machinery doesn't; hover, gear and weapons seal only their mount face; thruster nozzles don't seal), and shown to the player: a seal pictogram on each tile, the held part's preview marking its sealing faces, and the visor's airtight overlay (one view, not a second) marking open faces and leaks. "It's important that we identify which components form a seal, and which one's don't" → T7.34, §12
- **Device looks in the blocks branch, styles from the tile table** (12 Dec, in the designer's session, on its proposal): one outline per device kind readable at about 30 m; a small accent colour per system on caps, glow and trim (the body keeps paint and livery); tier read from size and detail (fins, rings, stencil bars, no text); cheap working states; every device kind a style family picked from the tile table, its first style today's look; maker styles come with F13. "1, and picked from the tiles table" → T7.34 (slice 2c), §12
- **Parts with no behaviour yet: hidden from the player only** (12 Dec, in the designer's session): a catalogue part flagged "no behaviour yet" (capacitor T1–T4, comms, drill T1, mining lasers, harvesters) stays off the player's tile table and crafting lists until its task lands (T4.11, F33), but NPC structure blueprints and generators (bases, ships, POIs) may use it as a fitting. The tile table includes them in Creative, marked as having no behaviour yet, so we can build blueprints with them ("Hey, we should include hidden items as we'll need them for our blueprints!"); survival's tile table and crafting lists still leave them out. "Those things can still be used on NPC's structures if we being designing them, however" → T7.34 (2c)
- **Device set approved** (12 Dec, device-looks-3d-full2.png, in the designer's session): every style as drawn, A the default; harvester B's wheels and C's discs packed about twice as close ("With the harvest blades, B and C should be more dense with wheels"). "Alright, lets go with that" → T7.34 (2c)
- **Full device set, owner's notes** (12 Dec, on Fable's full sheet): the mining laser look is withdrawn ("Okay, I take back the mining laser look, the fable one looks shit."); harvesters have no hooded style, and their drum is held by shaped arms or brackets, not by block walls on its sides, and every drum, wheel or disc carries blades round its rim ("The harvester blades will have blades on their wheels, too"; "The harvesters should not have a hooded option, and the sides shouldn't be the walls the block the sides, they should be shapes that hold the drum."); any device with an exposed window has an animated interior ("Keep in mind, if there are exposed windows, interiors are going to have to animated."); the designer touches up the set from here, not Fable ("Okay, that's it. Give it back to the POI designer to touch up, fable it too expensive and kind of shit in its own right"). → T7.34 (2c)
- **Mining lasers work like the Sleeper tool** (12 Dec): the T2 and T3 mining lasers mine and salvage (disassemble blocks and wrecks) in one mode and repair in their alt mode, as the Sleeper tool's Gather and Repair; the salvage laser and the mining and salvage turret are the same laser on other mounts, with the same two modes (owner: "Yes, together. And I would like to use the salvage laser's look."), with the look withdrawn (owner: "Okay, I take back the mining laser look, the fable one looks shit."; the designer redraws the mining lasers); the T1 conical drill only mines. "Another thing of note. The mining lasers would have the same capability as our sleeper too. As in, it serves as mining and salvager, and alt mode repairs." → T7.43, §9, §12
- **Fabricators need not look like printers** (12 Dec): its styles may take other looks; each reads as a self-contained sci-fi factory assembling high-tech equipment, its inputs and outputs only through the core structure's cargo containers, so no intake, hopper or output hatch is drawn ("Any inputs and outputs are through the cargo containers on the core structure"; "These are like, science fiction self-contained factories that assemble extremely high tech equipment"). "The fabricator need not resemble a 3d printer, either. It may have other looks." → T7.34 (2c)
- **Landing gear is 1 block tall** (12 Dec, rejecting the Fable review's 4-tall long gear): gear 1×1×2, heavy 2×1×2 and long 2×1×4 are all 1 tall and long on the ground. "I reject fable's tall gear idea, too, fucking pointless" → T7.34
- **Dead-end hollows seal** (12 Dec, asked with the Fable review): a hollow closed at the back (a bay or vent with solid walls) leaves its face sealing; a face leaks only where empty space inside the block runs through to another face. Replaces "hollowed out parts cannot form a seal". "Yes, dead-ends seal." → T7.34
- **No top-bay fabricator** (12 Dec, in the designer's session): fabricator style B dropped; A and C stay. "Also the top bay fabricator doesn't make much sense" → T7.34 (2c)
- **A face seals only where the part covers it whole** (12 Dec, on the scanner and comms styles): a mount face seals only if the part is solid across all of it; a pedestal or post seals nothing. "Of note, why would any of these seal it's mount face? It looks like the base doesn't cover the whole facee" → T7.34
- **Device looks: A by default, B and C as styles** (12 Dec, on the 3D set with alternatives): each device kind's option A is its default; the others are alternative styles in its tile-table family, each sealing by its own shape. "Okay, use A for each as default  while keeping the other styles as style alts." → T7.34 (2c)
- **Device-looks notes** (12 Dec, in the designer's session, on the outline sheet): the core and command chair stay as built; the T1 drill's housing is 1 block deep, its conical bit 3 blocks long. "The command chair doesn't need redoing, neither does the core. Reduce the base of the drill to 1 tile deep to make the drill bit longer." → T7.34 (2c)
- **Turrets: everything inside the box** (12 Dec, the weapons sheet drawn with A, B and C; the owner first said "C, retractable" to Planning, then confirmed A in the designer's session): each turret's blocks contain its whole sweep (point defence 2×2×3; minigun, flak, rocket and mining/salvage 3×3×3; plasma 4×4×4; artillery 5×5×5), barrels reaching at most half the footprint; the air round the head is part of the block; nothing rises, retracts or swings past it. Fixed guns: gatling 1×1×4, cannon (railgun) 1×1×6, rocket launcher 1×1×3, laser and salvage laser 1×1×4; every weapon seals only its mount face. "A, inside the box" → T7.43, §15
- **Flights turn on a landing; face detail inlaid** (12 Dec, Planning's calls at the build): a stair flight turns on a landing (a block or half block at tread height), not a winder, so stairs-inner and valley-45 are roof and seating corners, not ways up; face detail on a sealing face is inlaid (its outer face on the block face, cut into it by the mesher), a true hollow doesn't seal, and nothing is laid on top → T7.38, T7.34
- **Shape list at 100** (12 Dec): `notched` dropped as a duplicate of stairs-inner upside down (Planning's call at the build) → T7.38
- **Shapes picked from a table of tiles** (12 Dec): no scrolling ribbon along the bottom; every shape shows as a tile on a table, split into pages (one page per family, Planning's reading) turned with a hotkey (the shape key opens it, a page key turns it; keys rebindable, Planning's default); the living set and device styles are picked the same way. "I approve it. We'll need to improve the shape selector though. Possibly instead of having a ribbon we scroll through with shapes along the bottom of the screen we need all the shapes to appear as tiles on a table, seperated into pages with can go through using a hotkey" → T7.38, §12
- **Drives and generators give off radiation** (12 Dec): thrusters, generators, warp drives and fold drives emit radiation while they're on, its strength and reach growing with the unit's size (after Empyrion); generated places and ships keep emitters out of foot-traffic areas. "One thing that Empyrion has that we don't, is that thrusters, generators, warp and hyperspace drives generate radiation, the intensity and area of effect depending on the size of the units"; "When we have radiation coming for those components, the POI should be aware so it knows that the procgen musn't place radiation emitting components in foot traffic areas. Also those components only emit radiation while they're on" → T7.42, §12
- **Screens are set into a face** (12 Dec, in the designer's session): a machine's screen is a display inside one of its faces, never hung off, on a mast or floating over the block; the core has none. Building blocks on the grid only: free-placed survival devices keep their mast screen ("It's fine for the survival components since they aren't part of building blocks"). "This extends to the core, the core had a retarded fucking screen that hovered above the block."; "it's really shit when you are trying to build around these things" → T7.41, §20
- **No screen on the core** (12 Dec): the in-world screen hung on a base's core goes; the core's settings stay in the Tab menu; machines and consoles keep theirs. "We need to remove the display from the Core blocks." → T7.41, §20
- **Life Support short of the volume: shared thin air** (12 Dec, three options drawn): the air level is cover ÷ sealed volume (at most 100%), the same in every sealed room; the suit tops up the gap, draining faster the thinner the air. "C, shared thin air" → T7.34, §12
- **Doors come in styles** (12 Dec): one tier, picked like a shape, each style in the door sizes 1×2×1 up to 5×5×1. "SAme with doors, which should also come as styles" → T7.34, §12
- **A style's cost follows its size** (12 Dec): styles of one part (doors, landing gear, seats, living fittings and the like) cost materials by their own size, so a bigger style costs more; Planning's reading: in proportion to the cells it fills, as shapes do. "Styles on things like doors and landing gear can also change the amount of materials needed, since some styles are bigger than others" → T7.34, §12
- **Blocks before POIs** (12 Dec): the procgen designer builds the blocks first (T7.34 step 2, T7.38 step 2, T7.40 step 2 and T7.39, one merge), then places from them. "Doesn't it need to finish the other blocks first? We just went over this stuff" → T7.34
- **Colossal machines vary, up to landscape scale** (12 Dec): many types and sizes, including ones so big they define the landscape, built as part of the terrain (a ridge or valley that is a machine), with rooms inside where reachable (2B); the 200 m tall-structure rule doesn't cap them, only the 1,060 m world cap. "Also, the colossal machines should come in varying types and sizes, including ones that are so big they define the landscape, as they are part of the terrain." → F10
- **Life Support tiered** (12 Dec): T1 1×2×1, T2 2×3×2, T3 3×4×3; the need is the structure's interior volume, met by all its units together wherever they stand. "A. The amount of life support needed depends on the interior volume of the ship. It doesn't care where life support blocks are place." → T7.34
- **Replicators** (12 Dec): T1 1×1×1, T2 1×2×1 standing in a counter run, T3 2×2×1. "Counter friendly replications are good" → T7.34
- **Living fittings' sizes** (12 Dec, on the designer's list): tables in sizes 1×1×1 up to 3×1×3; counters 1×1×1 up to 2×1×3; the shower 2×3×2; the medical console 1×2×1; the planter purely for looks, plant decos sticking out of it. → T7.40
- **Living fittings anyone can build** (12 Dec): tables, beds (bunks included), toilets, wash basins, lockers and the like, as building blocks that also furnish NPC structures. "There are also interior living blocks we should be able to build, like tables, beds, toilets, wash basins, lockers etc. These would be used as flavor blocks for NPC structures, kind of important." Then: "Beds include bunks, too." → T7.40
- **Sizes from Empyrion, halfway**: an Empyrion block (0.5 m small grid, 2 m capital grid) counts as one 1 m block, so capital parts scale down to 1 m blocks and small-ship parts up. "Remember how we were compromising between 0.5m to 2m? Scaling capital ship components to 1m blocks." (12 Dec, confirming one-metre-grid.md 10) → T7.34
- **Each tier doubles the volume of the one below** (replaces 7 Dec's "one block in width, height and length"; the 2.5x output stays): one dimension doubles per tier, width, height and length in turn; flat parts double their area. So each tier gives 25% more per block. "Yes, double it" (11 Dec) → T7.34
- **Weapons are fixed, one size per mount**: placed guns, turrets and capital heavies each have one size; a stronger weapon is a different weapon, not a tier. "Fixed, one size per mount" (11 Dec) → T7.34

### Travel, warp, fold and maps

- **Map targets**: pick a target on the map, including marked POIs, then warp (in system) or fold (out of system), within drive range and with fuel. "We select a target from the map" (4 Dec) → §14 "Aiming a warp or fold"
- **Calling off a jump**: the pilot calls it off with J or by leaving the seat; passengers can't (4 Dec) → §14
- **Galaxy map**: every star visible and pickable from the start; a system's worlds show once visited or probed (4 Dec) → §4
- **High orbit is its own place**: not on the world map; the world map is not shown in high orbit (4 Dec) → §4 "Maps"
- **Speed caps**: 200 m/s in space, 70 m/s below the 1,060 m crossing, Hover 50 m/s; travel times redone at 200 m/s (15 and 16 Nov, 4 Dec) → §14, solar-systems.md
- **Moons 50 m/s**: no moon moves faster than 50 m/s against its planet. "otherwise it's a huge pain" (15 Nov, 4 Dec) → §4
- **Suns 3x**: "scale up TRUE suns to 3x size to fit the upscale" (4 Dec) → §4 "Sun size"
- **1,060 m crossing**: a hard cap on every world; limit the terrain, never raise it. "I specifically said a 1060m cap" (7 Nov) → §22 "Saving across zones"
- **No curvature drop, no shroud**: flat ground, a detailed globe from space, a visible cut between. "a visible cut is fine" (17 Nov); "There is no shroud" (22 Nov) → §4 "Seams", §22
- **Celestial bodies are real**: same direction, size and phase from ground and space; the starscape is the real catalogue. "Celestial bodies aren't a decoratioN!!" (7 Nov) → §4
- **Fold and warp arrivals**: a fold arrives in orbit of the star, a warp at a world's highest orbit (22 Nov) → solar-systems.md §8

### Worlds, air and types

- **Poles cross like a globe** (Planning's option A, as the owner chose it): off the north or south edge you come back in at the same edge half the map round, heading the other way; the sky is true everywhere, night included. "The sky map should reflect the players position on the globe, rather than their position has if on a flat surface. This is especially important when moving across the north and south of the map", then "Go with A" (6 Dec) → root-fix-tasks.md T2.10, DESIGN "Wrapping like a globe"
- **Types and themes**: a world is one base type plus any number of physical themes (4 Dec, agreed) → §4, solar-systems.md
- **Barren worlds**: a 32 or 64 km world can be barren, with air that need not be breathable (4 Dec) → §4
- **Old air**: a world's body record keeps its old air and today's, so open-air towns stand on worlds now unbreathable (4 Dec) → §4, root-fix-tasks.md T2.9
- **Fold crystal sources**: high-gravity worlds, dead stars, deep oceans, traders; survivor traders carry much less than station traders, by world layer (4 Dec) → §4, §18
- **No weather telegraphs**: lightning, debris and any weather hit land with no warning. "get rid of telegraphed hits for weather effects in every situation" (24 Nov) → §4
- **Four looks**: earthy, today's look, vivid 70s and mixes on one world; ore colours never change. "we want to accomodate both" (23 Nov) → §4, §5, solar-systems.md §8 item 14
- **Patches of other biomes**: a world may carry patches of another world type's or kind's biome; Hollow blooms are one kind of the rule. "Yes, generalise it" (11 Dec) → §4 "Patches of other biomes", F11, F15
- **Patches follow climate; locked worlds by face**: a patch leans to the climate that suits it (desert toward the equator on an ice world); a tidally locked world is desert on its day face, ice on its night face, with a narrow lush jungle ring in the twilight band (11 Dec) → §4 "Patches of other biomes", F11
- **Insects are decoration**: "Don't refill insects", "they're decorative" (24 Nov) → §4 "Life where it belongs"

### Husks

- **Husks are the threat**: worm-hijacked people behind the collapse; Hollows are a lesser fungal infection (8 Nov) → §1 "Husks."
- **Husks take animals too**: "might as well have husks antagonistic to all life" (17 Nov) → §1
- **Takeover bands**: five bands rim to core, 1-5%, 1-10%, 1-20%, 1-40%, 1-80% (4 Dec) → §1 "Husk worlds", root-fix-tasks.md
- **Weighted low**: "possible to have 80% worlds, they're just uncommon" (4 Dec) → §1
- **Consumed world**: its own world type and POI types; "the infection is now overt" (4 Dec) → §1
- **Names**: Husks and Hollows stay for now; no rename without the owner (8 Nov) → §1

### Factions, trade and people

- **No missions or jobs**: trade, fight, hijack bases, raids if angered or tithe unpaid. "There's no scripted missions" (30 Nov, 4 Dec) → §17
- **Demands**: one rule for tolls, tribute and tithes; the giver chooses what to pay (30 Nov) → §17 "Demands"
- **Seven signals, no interaction key**: Wave, Yes, No, Trade, Hands up, Threaten, Thumbs up (30 Nov) → §17 "Signals"
- **Trade token**: precursor fragments, a physical item nothing can make; traders have limited purses; barter by value (13 Nov) → §18 "The trade token"
- **Leaders trade**: every group has a leader you trade with; POIs with people have traders (13 Nov) → §18
- **Trading is Band 2**: the "built last" lines are gone (4 Dec) → root-fix-tasks.md "Band 2: trading and people"
- **Sleepers are visitors**: never free or reform anyone. "We never 'free' people, we're simply visitors" (15 Nov) → §1 "Culture"
- **Children can be armed**: by world and culture. "Children aren't treated as sacred universally" (15 Nov) → §1 "Culture"
- **People caps, not animals**: size and door caps are for people only. "DON'T APPLY HEIGHT RESTRICTIONS TO ANIMALS!!" (8 Nov) → §11 "One door height"
- **Real collision shapes**: nothing passes through a shape; a critter fits between chair legs; vehicle collisions stay on in creative (from Planning's notes, 9 Nov) → §4 "Personal space"

### Places and doors

- **Who lives on a world whose air went bad**: any of three, by the world's roll: sealed settlements, survivors masked in the open ruins, or nobody. "All of those options are equally valid." (12 Dec) → §5, F2
- **Bunker locker door**: using a locker opens its contents only; the door stays shut. "it should remain closed when we use it" (6 Dec) → root-fix-tasks.md T7.23
- **No locks**: every door opens by hand; no key cards; guards and depth protect a core (9 and 13 Nov) → §16 "No locks"
- **Lockdown**: the one exception. "Lockdown is an exception" (4 Dec) → §16
- **Barred settlements**: a settlement that won't have you may bar its doors; the player can break in by other means (3 Dec) → §16
- **False walls hide caches**: never scripted ambushes. Ambushes are "something we wouldn't be replicating" (3 Dec) → §5, §16, place-patterns.md 2.8
- **Only real enemies**: no triggered ambush rooms or held-back spawns; every enemy is there from the start; what is out is the 7 Days/Empyrion kind, scripted to burst from a fake wall, closet or ceiling. Real enemies lying in wait is fine. "Remove them, only real enemies"; "Ambushing behavior itself is acceptable" (9 Dec) → §5, place-patterns.md Rule E8
- **Hidden rooms stay** (13 Nov) → §5, place-patterns.md
- **POIs redone, not repurposed**: rules per type, real proportions scaled down. "a 500m runway is fine" (14 Nov) → §5 "Rules, not templates"
- **Space POIs**: the space-POI line covers POI pods only, since built pods wake (4 Dec) → §4 "Space POIs"
- **Wires anchored**: sag between two points or hang from one; power lines only where sensible. "Be sensible where you place them!" (6 Nov) → §4 "Infrastructure"
- **Every town on a once-inhabited world has an underground**, on any world, never tied to the start: "every town on a once-inhabited world has one", "yes, this stays!", "Because the underground - sewers and such are tied to a town!" (9 Dec) → root-fix-tasks.md F66. "So, underground should be able to appear on any world like any other" (9 Dec). "Yes, add it"; it runs straight after T2.6: "Yes, right after"; and the start world stops being special: "we're trying to *remove* starter worlds as being special worlds" (9 Dec)
- **A ruin collapse may cut a town's underground in two**: the town's underground is planned as one joined network, and only a collapse (rubble) may cut it into pieces. Asked whether a collapse may cut a town's tunnels in two: "honestly that sounds ok" (11 Dec) → DESIGN.md "Infrastructure", F66
- **Every system can build its way out**: flying structures, a warp drive and a fold drive can be built from any system, by mining or salvage (a trader is extra, never the guarantee). "The one rule for every system and every planet in the game, is that it should be possible to be able to develop and build flying structures, warp capability and fold capability, from any system in the game, being through salvage or mining" (9 Dec) → DESIGN.md §10 stage table, §14 "Build your way out"; root-fix-tasks.md T2.11
- **A start world is an ordinary world**: "no special treatment for starter worlds! A starter worlds is ONLY a world we start from!" (9 Dec). The only difference is the bunker placed on it: "There's shouldn't be any one thing that should appear on a start planet only, besides a bunker". F66 is done only when a whole-codebase search finds no start-only path but the bunker, the search for a non-hostile world and its place in the outer rim ('as well as it being in the rim') ("Yes, add it", 9 Dec). The start system's guarantees go too: no required star kind or world kind (size: 16 km since 12 Dec, "Start size"), near vacuum moon, fold-crystal world or difficulty; the way off is whatever the galaxy rolled (moons, wrecks, traders). Every start exception is repealed: crashed ships, drive-bearing derelicts in orbit, radiation, faction ground and hostiles at the door can all come with its roll, and the 1 Dec no-wrecks rule (with "Yes, orbit too") and F51's friendly locals go. "We can have crashed ships, radiation, and hostiles at the door, the only difference between are starter world and any other world is the bunker being placed on it"; "We need to break out of this special start philosophy"; "The only difference between a starter world an any other worse is that we start on it, and a bunker is placed on it" (9 Dec) → root-fix-tasks.md T2.9 ("found, not flagged"), F66 → §4 "Infrastructure", root-fix-tasks.md F66

### UI and HUD

- **One Tab menu**: diegetic means styled like world tech; one full-screen Tab menu is primary. "the primary method is through tab key" (5 Nov) → §20
- **Words on screen**: labels, values and icons; no summary lines. "They read as AI slop" (8 Nov) → §20
- **Radar**: HUD markers move to the radar once it exists (4 Dec); a marked thing is on it because it is on the map, and the compass keeps its markers on a world (6 Dec) → §5, §20
- **Radar**: shows what the map shows, nothing of its own. "For the radar, once we get there, just put the things the regular map detects on the radar, simple" (6 Dec); on a world it is the close part of the map: "the radar planetside just shows us a portion of the close range map, really" (6 Dec) → root-fix-tasks.md T7.10, DESIGN "Visor HUD"
- **Compass**: stays on a world, beside the radar; gone off a world. "We'll keep the compass, planet side, too. No need to remove" (6 Dec) → root-fix-tasks.md T7.10
- **Weather notifications**: stay where they are (4 Dec) → §5 "Where alerts sit"
- **No fall alert on foot**: the rule that warned of every hazard is dropped. "it was a bad idea to begin with" (4 Dec) → §15, root-fix-tasks.md T7.4

### Art, assets and performance

- **Open-licence assets, never Kenney**: "except anything by Kenney, because I don't like any of his stuff" (4 Dec; Kenney ban since Nov) → §22
- **Influence is not copying**: follow designs closely; never copy files, art, text or code. "Influence is not the same as copying" (14 Nov) → §22
- **Memory**: 10 GB minimum, 16 GB absolute max. "to mitigate bloat" (4 Dec) → §22
- **Flat 60 fps**: "It's fine if the game runs at a flat 60hz regardless of screen" (16 Nov) → §22
- **Frame budget**: 16.7 ms on walk, bike and fly routes (9 Nov); warp and fold judged by leaks. "Warp and folds are fine as long as there are no memory leaks" (23 Nov) → §22
- **Far moons are warp-only**: a moon within about 58 km stays in its planet's orbit world and is flown to; any farther moon is reached by warp, and flight holds at the orbit world's edge; the flown crossing between orbit worlds goes. The start world's near vacuum moon, also ruled here, was repealed on 9 Dec with every other start guarantee ("A start world is an ordinary world" above). "Maybe we should drop far moons. I seems like an extra needless complexity", "Yeah, 1" (7 Dec) → DESIGN §4 travel table, ARCHITECTURE decision 10, root-fix-tasks.md T2.10, T2.9
- **The bunker stair-wall snag is the test's** (8 Dec): the harness's walk getting stuck on the wall beside the bunker stairs is not a game bug; the walk is fixed, not the collision or stairs → root-fix-tasks.md U1
- **Volumetrics on Forward+** (8 Dec): fog, clouds, dust storms, underwater and similar get volumetrics, now that the renderer is Forward+ → root-fix-tasks.md F65
- **Sky traffic is an early experiment** (8 Dec): today's lone trader and scout are placeholders for later, more complex and varied sky traffic AI routines; fix their faults, don't build on them → root-fix-tasks.md T2.6, F6, F49
- **Night is the world's own shadow** (8 Dec): a sun's light is the share of its disc no body hides, the world underfoot included, as in an eclipse; night is lit only by what is in the sky and by lamps; per spot, from its place on the globe and its height at the globe's true size ("True size") → DESIGN.md "Celestial bodies are real"; root-fix-tasks.md T7.35
- **Draw distance per world** (8 Dec): each world draws to half its north-south size, a quarter of the way round its globe, up to 7.6 km, so no ground is seen twice; seamless (dither fade, the air's own scattering, never a fog wall); the rim on airless worlds from height is accepted ("Accept the rim on airless worlds"); screenshots and gifs of arrivals and departures to the owner before committing → DESIGN.md "Keeping it fast"; root-fix-tasks.md T7.36
- **Thread plan waits for T2.7**: each world's simulation on its own core is built in T2.7, beside its full-peak gate; T2.4 builds several points on one world and each world's share of the process-wide budgets; work inside a world keeps its worker threads. "Wait until T2.7" (7 Dec) → root-fix-tasks.md T2.4, T2.7, "The journey and the split"
- **Weaker machines**: limits hold on the 4-core, GTX 1050 minimum spec. "We should account for weaker machines here, too" (15 Nov) → §22
- **No z-fighting**: nothing flush of another look; one coplanar rule (26 Nov) → root-fix-tasks.md T1.7
- **Styles change the form**: each style is its own body plan, never one base with bits glued on (16 Nov) → §5, ship-forms.md
- **Hulks wait**: hulk and wreck forms wait on the NPC ship redesign (1 Dec) → root-fix-tasks.md F13

### Tone and content rules

- **Grim and unsentimental**: no hero or liberation story, no softening or moralising (15 Nov) → §2 Anti-goals, §1 "Culture"
- **No written logs, no dialogue** (for now): "NO WRITTEN LOGS, NO DIALOG" (7 Nov, restated 26 Nov); signs, labels and wordless radio murmur are fine → §5, §17
- **Nothing bespoke**: everything emerges from generated parts. "nothing should be bespoke" (7 Nov) → §4, §5
- **Discovery card**: a brief, non-blocking card on first meeting a species (Nov) → §6

### Docs

- **The Claude Doc carries everything**: it gets a full catch-up from DESIGN.md, not a shorter version; DESIGN.md stays the working copy and changes are copied into the Doc. "Everything" (9 Dec)

## Open

- None.

## Later

- **Places onto the player's shapes**: generated places keep their own block set for now; moving them onto the player's shape list is explored as a final task. "The current generated places can keep their own separate block set for now. We'll explore updating them to the new player shapes as a final task." (12 Dec) → T7.38
- **Faster dives**: gravity speeds a ship's fall past the 70 m/s cap, up to a limit the air sets. "One thing that would be considering moving forward, is the acceleration aspect of gravity ... why restrict speed when going downwards?" (6 Dec). First a measure on the minimum-spec stand-in, after T1.11 and T4.10: dives at 100, 150 and 200 m/s on several world types, for ground collision ready in time, pop-in and frame time; fast falls also need continuous collision (2.5 m a tick at 150 m/s) → §14 "Top speed", root-fix-tasks.md T1.11
- **More world kinds**: steppe, archipelago, highland and oasis (in the layer list, no generator variant) and the 25 layer types with no terrain yet (ocean, toxic, tundra, ice moon, cratered moon and others) join the test rotation when built; later. "later list. The priority now is the original intent of the fix list" (6 Dec) → root-fix-tasks.md T1.15
- **Water scooping** (4 Dec, answer 28): a ship component scoops water for unrefined fuel → §13
- **Speciality armour** (4 Dec, answer 41): unlocks for high gravity, acid and similar, revealed by finding a piece (7 Dec) → §9
- **Laser drills** (4 Dec, answer 1): highly effective drills after the analog ones → §9
- **Chainsaw and harvester blades** (4 Dec, answer 1): extract materials from trees, animals and NPCs once introduced → §9
- **Vharn scouts and outposts on rim worlds** (4 Dec, answer 7): once their ships, POIs and faction AI exist → §1, §7
- **Consumed world type** (1 and 4 Dec): its own type and POI types, deep toward the core → §1
- **Dialogue** (7 Nov): may come later; none for now → §5
- **Husk and Hollow names** (8 Nov): the owner may rename them → §1
- **Skill tree detail** (4 Dec, answer 22): "We can discuss this further if you wish" → §7
