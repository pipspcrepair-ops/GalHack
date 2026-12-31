# Ship, hovercraft and base design rules

Every rule for designing a ship, hovercraft or base is in this file: the stock blueprints (T7.39), the small NPC craft, and the generators that build craft and stations (F13). Each rule gives the owner ruling it comes from. The build task is T7.39 in root-fix-tasks.md. If a rule changes, change it here and in T7.39 on the same day. What went wrong on earlier designs, and what to check because of it, is in section 11. How a ship's rooms are designed, step by step, and how a faction's ship is made without the owner's guidance, is in section 12.

## 0. When design starts

- **Not before every component is ready** (owner, 14 Dec: "Look, we can't start making ship designs until all the components for them are ready."). No craft is designed until every device it carries is built and working.
  - **The frigate's design has started** (owner, 22 Dec: "I don't see why any of this would block designing a blueprint frigate."): the work below runs beside it and holds nothing up.
  - **Still to build (31 Dec):** the inward-curving force field emitter, in place of the outward-curving one (T7.34), the designer's. **Merged 22 Dec, main de41c4ed7:** the three window frame styles, daylight cast into rooms, and the wedge emitter. **Merged 21 Dec:** shield bubbles (F32), the gunner's seat for one sleeper (F40), turrets that aim and fire (F58 slice 3), the galley and advanced replicators feeding you (F36), the docking sign and sound (F70), refrigeration that keeps food (F33, F36), a live creature in a carcass being hit (T4.1), and the bubbles as the owner settled them (F32). **Merged 22 Dec:** the warp drives told apart by their wind-up, with no in-system reach (T7.34), each ship weapon's rhythm and spread and spent rounds (F58), and Life Support at a sixth (T7.34). All of it but the inward-curving emitter was to come before the wide frigate was finished (merged 30 Dec, main a435c01d8), while its design ran beside it (owner, 20 and 22 Dec; 20 Dec: "Before we can build a frigate, all the components that going into one should be complete and functional. That's the road we've been going down.").
  - **Who builds them:** the procgen designer (owner, 14 Dec: "Get designer working on them, since they're needed for it to do its fucking job.").
- **One design at a time, the hardest first** (owner, 20 Dec: "This will be reviews on a case by case base. The first blueprint design should be the most complex - an armed and loaded frigate/carrier."). Each craft goes through the owner's three gates on its own before the next one starts.
- **Hand-made** (owner, 12 Dec). The stock set is designed by hand in the Designer, not rolled by a generator. Each craft is still built from shared rules and parts.
- **All open to the player** (owner, 14 Dec: "Just have all the blueprints available to the player, dude. If they can build them, they'd have the things required to do so."). There is no tech-stage gate; the only gate is having the devices and materials.

## 1. Intent and looks

- **Design as a human builder would** (owner, 14 Dec: "please please please try and see things from the perspective of a human wanting to make a cool functional ship, base or hovercraft with an eye for intent and aesthetics").
  - **Intent first:** before any block, write a few lines on what the craft is for, who uses it, and how it should feel to approach, board and use.
  - **Walk-through:** every sheet comes with one, from a person's eye: approach it on the pad, board, walk to the chair, look out, use each device, fire, land, leave.
  - **Judged against the references:** a design that passes the data checks but wouldn't make a player proud goes back. The checks are the floor, not the finish.
- **Learned from Empyrion's ships** (owner, 14 Dec: "It's why I had Empyrion ship lessons and assets inspectable, so we can learn how to layout ships in a way that's please to the eye while being utilitarian.").
  - **Sources:** floorplan-refs/09-empyrion-ship-plans.md, the asset viewer, empyrion-refs and ship-forms.md.
  - **Style:** DESIGN's chunky, asymmetric Foss-style hulls, heavy industrial detail, oversized engines and bold livery.
  - **Form first:** shaped blocks, never a plain box.
- **Three owner gates** (player blueprints; a faction's ships go by section 12, Planning's reading of the owner's 24 Dec ruling there):
  - 2D floor plans, every deck and a side cut, before anything in 3D (owner, 22 Dec);
  - greyed silhouettes, before any detail;
  - a detail and livery sheet, before the merge.
- **Complete as it stands** (owner, 14 Dec: "agreed, but the ships should still look complete." "look and feel complete"). There is room to add a device, a bigger thruster or another turret without tearing the craft apart. Every craft still looks and feels finished.

## 2. What a human builder would never accept

Any one of these fails the craft, whatever the checks say (owner, 14 Dec).

- The pilot can't see where they're going.
- Exhaust hits the doors, ramp or gear.
- It doesn't land level on its gear, or its way in can't be reached from the ground.
- It has sealed dead space (space closed off inside a big shape kept for looks is allowed: section 12, step 4), or a corridor to nowhere.
- A room is unlit.
- Its collision doesn't match what is seen.

## 3. What a builder does without thinking

(Planning's list, owner: "Agreed.")

1. **Silhouette:** role and front read at a glance from a distance, with cues of size: windows, doors, ladders, the ramp.
2. **Windows match the rooms behind them.** Cockpit and quarters get them; the hold and engineering get few or none. There's never a window onto a wall, cupboard or void.
3. **Vitals protected:** the core, generators and cargo containers sit inside, behind armour.
   - Cargo containers count as vitals because they hold the fuel; there are no fuel tanks (owner, 14 Dec: "fyi, fuel is contained in the cargo containers").
   - What's outside is outside by choice: thrusters, gear, turrets.
4. **Lights and markings:**
   - navigation lights: red port, green starboard, white tail;
   - landing lights under the hull and a light over the door;
   - hazard stripes round thrusters, the ramp and hatches (the corner line-up, T7.49, was dropped by the owner on 14 Dec: "This looks worse, forget I asked.");
   - hull numbers.
5. **Room to grow,** while looking complete (section 1).
6. **Hovercraft and bases:**
   - Hovercraft sit low and wide on hover engines at the corners, with a way in at the side or back.
   - Bases sit properly on uneven ground (foundations or stilts on slopes, never floating or buried). The entrance is at ground level (a blueprint set down on a slope sits half way, so a downhill door may be higher; owner, 25 Dec), turrets cover the approaches, and the core is deep inside.

## 4. Rooms, corridors and devices

- **Rooms have a purpose** (owner, 14 Dec: "Rooms have a purpose. We can have a cargo bay, engineering bay, cockpit."). Every space is a room laid out by its job, never a leftover cell.
- **Corridors are dressed cheaply** (owner, 14 Dec, with sketches ship-forms/corridor-bare.png and corridor-dressed.png):
  - low slope blocks along the four corners;
  - a light on the ceiling, flush with it;
  - full head height and clear floor width kept.
  - **A gate, not a wish** (owner, 23 Dec, on the wide frigate's corridor: "You didn't even have my recommendation for corridors either!"): the picture shown had slopes along the ceiling only and its lamp hung below it. A corridor isn't pictured for the owner until all four corners have their slopes and the lamp sits in the ceiling, checked against ship-forms/corridor-dressed.png.
- **Rooms are dressed too** (owner, 14 Dec: "Rooms can have dressing too."): slopes, lights and trim by purpose.
- **The interior gets the same care as the exterior** (owner, 22 Dec, on the wide frigate: "But yeah, the interior definitely needs the same amount of care as the exterior to make it aesthetically pleasing and like a real place"). How, and that it holds for every craft (Planning's readings): it goes through the same three steps to the owner (a faction's ship to the fresh judge instead, section 12), flat plans, then the form of its rooms, then their detail and livery, and no room is built from the plan alone. Each room is judged from where a person stands in its doorway: what it is for is plain at a glance, something in it draws the eye, and it shows that people work or live there.
- **Avoid bare square corners, outside and in** (owner, 31 Dec, on the corner under the wide frigate's ramp: "Yes. In general we want to avoid sharp corners like these on shop exteriors and interiors.", "shop" read as "ship"): where two faces meet at an inner corner, a slope, a cove or a corner piece softens the join. In general, so not where it would block a door, a device's face, a window, a way through or a craft's landing, and a faction's own sheet may differ (Planning's readings). It widens what the owner had said for parts of it: the corridor's four corners (14 Dec, above), and places' round structures (14 Nov, playtest-list.md: "corner blocks could be used to make them appear rounded. This is such a cheap win").
- **The frigate's live screens hang only on the bridge, in the hangar and in the engineering spaces** (owner, 28 Dec: "I think in a lot of places shown, the screens not look good. I suggest limiting them to bridge, hangar and engineering paces. Don't forget the principlea of Feng Shui and aesthetics."). Planning's reading, for any ship: a screen is there because the people working in that room read it, and it is composed with its wall like any other piece. The cabins' ship cupboard is the one exception (29 Dec, Planning's reading of "This with a correct ship display").
- **A room is composed, not filled** (owner, 23 Dec, turning down the wide frigate's rooms: "no consideration for tasteful aesthetics or Feng Shui", "poorly aligned furniture", "The furniture doesn't look very suitable, either", "very poorly detailed", "very little coordination and synergy"). How to meet it is Planning's reading:
  - **A centre line first.** The room's window, main piece and lamp share one line, and seats and tables stand evenly about it. No column in the middle of a view; an unavoidable post goes between groups, never before a seat.
  - **No windows on corners** (owner, 24 Dec, of the frigate's sensor and comms room and ready room: "Window blocks on corners are no good."). Planning's reading since the owner's later words on the bridge, the cabins and the ready room (24 Dec: "Extend the windows to the pillars, too! Visibility is important"; "Pic 1 is ideal for the rooms", of a window from wall to wall; "make it a window that wraps all the way around where it meets outside"): what they turned down is a lone pane stuck in a corner. A window fills its wall from end to end, or wraps round; it doesn't stop short, and it isn't a small one pushed into a corner. It never runs across the end of a wall between two rooms. The first reading, one solid block from any corner, no longer holds; the frigate's lounge keeps the wall it was agreed with.
  - **Every seat faces something:** a view, a table, a screen or another seat. Never a post, a wall or the side of a cabinet.
  - **Space round each piece:** command chairs stand apart, with room to walk between them.
  - **Only what the room's job calls for.** Nothing is placed to fill floor: no canteen table on a bridge, no plant or junction box without a reason to be there.
  - **Furniture made for a ship:** built into walls and between ribs, fixed to the deck, with detail to match our best devices.
  - **Colours chosen as one set** for the whole ship, a few of them, each with a job; furniture, walls, floor and trim are picked together and judged in one picture under a plain daylight sky.
  - **No wall that looks like bricks inside a ship** (owner, 23 Dec: "I'd avoid ship interior walls that look like bricks", "Unless it's for a building", "Wouldn't use bricks for high tech stuff"): a building may look like brick. Planning's readings: a high-tech building may not (place-patterns.md section 3); iron plate and combat plate look like brick from inside, so keep the plating where it's needed and cover the side people see with the thin wall panel (T7.39).
  - **Shape an empty room with blocks before adding things to it** (owner, 23 Dec, of the frigate's lounge: "If it's empty, I suggest using blocks to make interesting rooms rather than putting in shit like more furniture or pot plants or any of that crap"). Planning's reading: it holds for all the frigate's rooms (decisions.md); a good start for any other ship's. What the room is for stays, filler doesn't come in.
  - **Signs are small and few on a wall** (owner, 23 Dec: "And that massive symbols all clustered up on walls look awful"): no block-high symbols painted in clusters. How, for the redraw to settle (Planning's reading): one symbol beside or over the door it names; at a junction one small framed board, its rows evenly spaced, at eye height; the floor lines do the rest.
  - **Judged before it is sent:** a fresh agent who built none of it holds each picture to these lines and to research/starship-interiors.md section 5, and Planning looks at it beside the study's own promise.
- **No big unused hull spaces** (owner, 23 Dec, on the wide frigate: "If we're going to have these big unused hull spaces, we should probably find something to do with them", "If nothing can go there, those areas can be streamlined to save mass", "We want to keep things aesthetic, all the same, but practical"): a big empty part of the hull gets a use, or is slimmed to save weight, as long as the ship still looks good (space closed off inside a big shape kept for looks is allowed: section 12, step 4). For every craft: Planning's reading. Count the hull that no room, wall or device uses while the design is still flat plans.
- **Ceiling lights are placed properly, in every room** (owner, 16 Dec: "properly position ceiling lights", "yes, same rule for lights everywhere", "yes, this is for the design principles list"); how, from the designer:
  - symmetrical about the room's centre and evenly spaced;
  - a pair side by side where the room is an even number of cells wide;
  - an L-shaped room is lit straight part by straight part, and a blocked pair moves together.
- **Used devices face their user and sit where their job is** (owner, 14 Dec: "It's important that these AREN'T placed in any fucking retarded places facing retarded directions." "Like, a fabricator would have it's decorative side face AWAY from a wall").
  - **Which devices:** fabricators, Life Support, replicators, cryopods, healing booths, consoles and the like.
  - **Facing:** the decorated front faces a clear, reachable space where a person stands to use it.
  - **Placement:** each sits in the room of its job, never turned to a wall, backed into a corridor or stuck in a doorway.
  - **A device moved nearer to where it's needed can leave its old room with no reason** (the designer's lesson, 25 Dec, from the frigate's air plant once the multipurpose room had a life support unit): open that room to its neighbour before drawing it.
  - **When a wall comes out, the room needs one thing that ties its two halves together** (the designer's lesson, 25 Dec; the owner agreed to the frigate's joined air plant and main hold, where one round air main runs over both).
  - **A room full of big machines gets its shape from what feeds them** (the designer's lesson, 25 Dec, from the same room): one pipe thick enough to read as the subject, from the machine to the hull, and walls that step forward to hold the containers, do more than any extra furniture.
  - **Backs go to a wall** (owner, 24 Dec, of the shower in the frigate's multipurpose room: "One thing though, make sure the back end of the shower is facing a wall!!", then "Having the back facing out is against our design principles"): a piece's back never faces out into the room. Planning's reading: this holds for furniture and fittings as for devices, and a piece worked from all sides (a table, an island counter, the star chart) has no back. In the wide frigate Planning let two stay (24 Dec): the workshop's two big containers, as a turn would cut the way beside them from 3 m to 2 m, and the drive room's small capacitor, its back hard against the gyro's side, where no one sees it. The cabins' beds keep to the rule: each head stands against the foot of the hull's wall, half a metre high there before it slopes back. It came back wrong on a furniture sheet on 27 Dec ("again for the millionth time"), so it is held by a check (T7.40), test rooms included.
- **Every device can be walked up to for repair.**

## 5. Emitters and weapons

- **Emitters clear of foot traffic** (owner, 14 Dec: "will the designer know not to place a thruster or warp drive that's going to emit a radioactive field around it to close to a foot traffic area?").
  - **Where they go:** thrusters, generators, warp drives and fold drives sit in their own plant room or engine bay, or on an outer face.
  - **Where they never go:** beside the command chair, a bunk, a corridor, stairs or a door.
  - **Reach:** each emitter's reach is set once in the device data, as T7.42's starting values.
- **Fixed guns balance their kick** (owner, 14 Dec: "Weapons placed on the ship should be placed where it makes sense - balancing out kick on ships."). Firing them together doesn't spin the ship.
- **Turrets have a clear view** (owner, 14 Dec: "Turrets placed where they don't obstruct and have good field of view."). They block no way, door, window or other gun, and their wide arc of fire misses the craft's own hull.
- **Fixed guns have a clear line** (from the owner's ruling, 22 Dec: "Shots should hit any blocks in the way, ours included no exception"). A gun behind its own hull shoots its own hull, so no block of the craft stands in or within 1 m of a fixed gun's line of fire (the 1 m is the designer's figure, checked by script on the frigates).
- **Bases carry turrets only** (owner, 14 Dec: "Guns on base blueprints should be turrets only, since they can turn in different directions to shoot things.").
- **Turrets turn smoothly** (owner, 14 Dec: "Turrets lerp when they turn to face something to shoot, no instant transforms.").
- **Docked craft fight** (owner, 14 Dec). A docked craft that is switched on can fire and run its shield like any other; switched off, it can do neither. Turrets on a craft sealed completely inside a bigger ship can't see a target, so they don't fire.

## 6. Systems: enough of each

Each craft has a systems sheet. It lists each system, what the craft carries and whether that's enough, and a missing or short line fails the craft (owner, 14 Dec: "Yes, add all nine.").

1. **Power:** the capacitors' output covers hovering, the strongest push one way, turning, shields recharging, Life Support and weapons firing, all together; the generators cover at least 1.5 times a steady hover at home gravity (16 Dec, root-fix-tasks.md T4.11). A craft with a drive carries the charge of a whole jump. A craft with a shield can fill it from nothing in one go while parked, on a full bank and its generators (17 Dec; for craft we design, never a limit on what a player builds).
2. **Cargo containers** for fuel and cargo, sized to the role.
3. **Gyros** enough for the craft's mass, so it doesn't feel slow to turn (owner, 23 Dec); its length doesn't count.
4. **Lift:** upward thrust to hover and take off on the heaviest worlds its role should reach. Hovercraft get enough hover plates for their mass.
5. **Drives by role:** a warp drive where the role travels between planets; a fold drive, with shields, on a capital. All are powered and fuelled.
6. **Air that holds:** every room meant to hold air is airtight. Every hatch, hangar and cargo opening has an airlock or a force field.
7. **Crew needs by role:**
   - a large sleeper ship, such as the frigate/carrier, is laid out for a crew of 4 at most, the player cap (owner, 20 Dec: "Assume a large sleeper ship such as a frigate can have max crew of 4, since that's our player cap."): 4 seats, the pilot's chair among them, and 4 berths. NPC ships keep their own crews;
   - a seat for every crew member;
   - a berth for every crew member and passenger;
   - a replicator and refrigeration (the 1×2×1 unit or the counter fridge) wherever people live;
   - a washroom;
   - a healing booth and a cryopod on bases and larger ships, once F8 builds them.
8. **Repair access** to every device.
9. **The systems sheet itself.**

**Life Support covers the sealed volume** (owner, 14 Dec: "it knows about each individual life support unit covering a certain amount of sealed volume, right?"). Each unit airs a set volume by tier, and the units add up against the whole sealed volume. Cover must be at least that volume, so every room reads 100% air.

**Sensors** (owner, 14 Dec: "Have we got sensors and weather sensors included to?" then "Just add the weather forecast to the sensors"):
- **Scanners:** T1–T3, ranges 2.5, 6.25 and 15.6 km, fitted to the role; scouts and capitals get the higher tiers.
- **Weather Forecast block:** on bases and on ships people live on. It's a 1×2×1 mast open to the sky with a 5 km range.
- **Nothing else:** there are no motion or proximity sensors (owner, 14 Dec: "I NEVER FUCKING ASKED FOR THEM!"), and switches aren't built.

**Shields** (owner, 12 Nov and 14 Dec; DESIGN.md 15):
- **The bubble:** centred on its generator, a sphere or an oval turned as set on the generator (owner, 21 Dec: "To make it a bubble or an oval, and we can change the orientation of the oval"); the sphere's radius the tier's reach, the oval the reach along its long axis and 0.6 of it across (Planning's reading). A craft design picks each generator's shape and turn to cover its vitals without bubbles touching. Parts outside every bubble are unprotected.
- **Reach by tier** (the sphere's radius, the oval's long half-length): T1 12 m, T2 30 m, T3 75 m.
- **Switching on:** the bubble grows outward from the generator. If it meets another bubble on the way, that generator fries.
- **Touching:** bubbles fry when their edges meet, on one craft or two. A bubble wholly inside another, such as a docked craft's inside its carrier's, lives (owner, 14 Dec: "Only when edges meet.").
- **At zero:** a bubble at 0 fries its generator until it's repaired.
- **Colour:** translucent pinkish purple.
- **Placement:** on a shielded craft, the bubbles cover the vitals and the crew spaces, and no two of its own bubbles' edges meet. A long craft carries several along its length, with gaps.

## 7. Moving about, docking and decks

- **Landing gear is the docking pad** (owner, 14 Dec: "The landing gear serve as docking pads."). Every craft that lands has enough gear for its mass. Carriers and bases give parked craft a surface to set their gear on.
- **Grav lifts** (owner, 14 Dec).
  - **What they are:** zero-g volumes, in which a person moves up, down and sideways freely without the jetpack. They're for big bases and ships with a lot of verticality. The frigate has one (owner, 22 Dec, on plans drawn with stairs only: "I looked. Now grav shaft???").
  - **Look:** each block is an open 2×2×2 wireframe with LED lights along its struts, lit while active. Blocks are 0.08 t and 1 kW each.
  - **Power:** when the power goes out, the zero g stops and anyone inside falls ("Actually, yeah disable grave lifts when the power go out. This means something like ladders have emergency importance").
  - **Ladders:** every grav lift has a ladder that joins the same decks as the way out; it needn't stand beside the lift (owner, 23 Dec, on the wide frigate: "The emergency ladder doesn't have to be beside the grav lift."; for every craft, Planning's reading).
- **A way between every deck** a person uses: a grav lift, with a ladder as the emergency backup, in every core structure, ship, hovercraft or base (owner, 22 Dec: "Look, in core structures we use grav lifts for going between levels, and emergency ladders as a backup"). No stairs in their place (Planning's reading; squat-landers' own core structures may keep stairs or ladders, as their culture has it, owner, 13 Dec). A craft with one level needs neither, so a small scout still carries none (14 Dec); a small craft with two levels gets both (Planning's reading).
- **A walkable way in from outside to every command chair.** You can't sit in a chair through a window or any other barrier (owner, 13 Dec).
- **Force fields plug big openings** (owner, 14 Dec: "Another thing for core structure designs - force fields. We can use them for plugging big openings into a hangar and similar."): a hangar mouth, a cargo bay or any opening too big for a door gets a force field. People, vessels and objects pass through and the air stays in (DESIGN.md "Force fields hold the air at open doors"). Like every field, it fails when the power goes out.
- **Docking shows and sounds** (owner, 14 Dec; F70): a HUD indicator while docked, a clunk on docking and a release sound on undocking.

## 8. Small NPC craft and one placement check

- **Small NPC craft** meet every rule here, the same as player blueprints (owner, 13 Dec: "They must meet the same requirements as a player blueprint, or any other NPC craft.").
- **One placement check.** Blueprints, generated craft and hand building all pass the same check, so a design that breaks a build rule can't load or be saved. Nothing may float (owner, 13 Dec, the thruster fixed where it couldn't be).

## 9. Every catalogue row, by role

Approved by the owner on 14 Dec: "1. Yes please. Keep in mind that not every ship needs everything! Small scouts don't need shit like teleporters or grave lifts!"

**Not every craft needs everything.** Each craft carries only what its role needs. A small scout has no teleporter or grav lift, and "not needed for this role" is the usual entry on a small craft's sheet.

**The core structure spec sheet** (owner, 14 Dec: "We should have a ship spec sheet", "core structure spec sheet, rather"). Every ship, hovercraft and base design has one, and it is the systems sheet. It has one line for every component in device-sizes-table.md's component directory, in catalogue order (Control, Power, Life support, Food, Propulsion, Travel, Production, Storage, Defense, Sensors, Force fields, Utility, Harvesting), so no component is left out by memory. A component added to the directory adds a line to every sheet.

| Catalogue row | Component | Role needs | Carries (id, count, tier) | Enough? |
| --- | --- | --- | --- | --- |
| Control | Command chair | 1, at the forward view | command-chair ×1 | yes |
| Utility | Grav lifts | not needed for this role | — | yes |

"Not needed for this role" is an entry; a blank line, or a needed line short of what the role needs, fails the craft. The sheet also gives the figures section 6 checks: power drawn against generated and stored, thrust against mass per axis on the heaviest world the role reaches, Life Support cover against sealed volume, and storage against the role's needs.

By role, on top of section 6:
- **Command chair:** every craft that moves has one, at the forward view. On the wide frigate all of them, gunners' too, face the bow (owner, 23 Dec: "Bridge, the chairs must face forward, as the direction of the chairs change the orientation of ship movement."); that it holds for every ship and hovercraft is Planning's reading (decisions.md). On a base, the core's panel is reachable.
- **Production:** a fabricator on bases, capitals and long-range craft; a deconstructor on bases.
- **Comms array:** on bases and capitals.
- **Harvesting:**
  - mining lasers T2–T3 (which also salvage) or the T1 drill, on miners and salvage craft;
  - harvesters T1–T3 on harvesting craft.
- **Lights:** in every room (an unlit one fails, section 2), placed by section 4's ceiling light rule.
- **Spotlights:** on craft that land or work on surfaces at night, stock and NPC alike (owner, 18 Dec: "We'll need spotlights for NPC ships too, when we get around to those"). Aimed where it makes sense, using the angled styles: the ground under the landing feet, a work face, a hold or ramp door, the way ahead (owner, 18 Dec: "spotlights should be included, and angled in directions that that make sense").
- **Solar panels:** where the role sits still in light, such as bases and outposts.
- **Optional:** teleporters, displays, shutters and the remote-control console go where a builder would want them on craft big enough to use them; none is ever required.

## 10. How the work merges

(owner, 14 Dec: "2. Agreed, break down into logical merges.")

proto/blocks merges to test-build in logical pieces, each through the Director with the quick gate, in this order:
1. **Slices 1–4:** the sleeper's one body (T7.2), and the elbows fix, plus the seating work (T7.49 dropped by the owner, 14 Dec).
2. **One placement check:** with RecoilTest's legal decks, and T7.34 step 2's leftovers (grav lift, Weather Forecast block, shield reach).
3. **F8:** buildable cryopod and healing booth.
4. **F32:** shields.
5. **F58:** aiming.
6. **Slice 5 (T7.39):** the stock blueprints and the small NPC craft.

## 11. Issues found while designing

(owner, 22 Dec: "We should document any discovered issues in the core structure design stock for future reference", read as this doc.)

Every issue a core structure's design turns up is added here the day it's found, with what to do next time. Read the list before starting a design, and go through it again before a picture goes to the owner (Planning's reading). "Owner" marks what they asked for on that craft; the rest is what the designer or Planning found. An entry is a thing to check, not a new rule for every craft, unless a rule elsewhere in this file says so.

**The wide frigate and its four-stall sister, 22 Dec** (details and figures: root-fix-tasks.md T7.39)

| Issue | Next time |
| --- | --- |
| **Layout** | |
| Both plans had stairs only, no grav lift (owner) | A grav shaft with a ladder to every deck, from the first plan (section 7) |
| The core stood in the bridge's back corner, near the bow | Place the core first, deep inside, then the rooms round it |
| A shot through the open bay could reach the core through only a window and a door (Planning, on the frigate's plans) | Trace lines from every large opening to the core and the shield. Turn the core room's door away from the opening and put armour where the line ran |
| The side hulls, about 50 m long, held only guns and thrusters; the mess and boarding hall were bare | Give every long stretch of hull a room with a job, or make it thinner (space closed off inside a big shape kept for looks is allowed: section 12, step 4) |
| Built, the rooms looked "big and empty" (owner): a 12×11 m bridge for four seats and two desks, an 8×11 m ready room for one table, no slopes or trim. The flat plans showed the same bare floor and nobody measured it | Size each room from what stands in it and the way round it, give the share of floor each room leaves open on the plans, and draw its slopes, trim and dressing there too |
| The Console's first ship look had fronts with a panel line and a grip, which read as drawers though it holds nothing (the designer's lesson, from the judge, 27 Dec) | A piece that holds nothing gets vents or plain plate; a front that opens is kept for what stores things |
| The shuttle's stall left about 1 m round it, and only one stall of four had a ramp | Check each parked craft's clearance and its own way in and out |
| Cargo came to more than the 320,000 SU a structure can hold | Check totals against the game's limits, not only against the role's needs, and count containers only: lockers and fridges aren't counted against that limit, though what is in them weighs (T7.39) |
| The bay was 8 m high, 3 m over the tallest craft parked in it, and the owner found it tight | Leave a parked craft about its own height again overhead (10 m for a 5 m fighter), and say the headroom on the plans |
| A 10 m bay was reckoned to leave 3 m over the 7 m Shuttle; standing on its legs, and with a trim rib across the ceiling, it had 1.04 m, and a pilot's first lift put it into the rib (designer, 23 Dec) | Count a parked craft's height on its landing legs, and to the lowest thing over it, trim and lamps included; no trim crosses a bay's ceiling over a craft's way out |
| The bay's roof went up past what the brightest ceiling lamp reaches | Check the lamps' reach before raising a ceiling |
| **Weight and flight** | |
| Weight was guessed three times (1,730 t, 2,933 t, then 2,990 to 3,530 t) before each block was given its real plating, which came to over 3,600 t empty | Settle the plating early, and weigh block by block before judging lift |
| Lift passed empty but fell short with full holds, so it couldn't hover on a 2.2 g world; two lift thrusters added (owner) | Check lift, power and hover empty, with craft aboard, and with every hold full |
| Braking was about an eighth of forward thrust: nearly 4 km to stop in space on its thrusters alone, 2.5 km with flight assist's floor. Left as it is, since the outline was settled and no bigger thruster fitted | Leave room in the bow for braking thrusters before the outline is shown |
| The ship's lift was measured against its centre of mass and reported as a fault, though thrust acts through the centre of mass wherever the thrusters sit (DESIGN.md "Turning"; owner, 23 Dec: "The ship DOESN'T have balance, why do you keep referencing a mechanic we don't use") | Never check or report a ship's balance; weigh it only for lift, power, braking and turn rate |
| Thrusters stood exposed (owner, on the four-stall ship) | At least 1 m of blocks round each, only the nozzle open |
| **Guns and turrets** | |
| Fixed guns set back in the hull could be blocked by it | A clear line, with spread and 1 m round it (section 5) |
| Turrets were checked with the middle of their aim only; a stray shot could still pass through another gun, which will do harm once T7.55 makes our own blocks stop shots (owner asked for no gun in another's line of fire from any angle) | Sweep every turret through its whole turn and tilt, spread included, against every gun and turret. The game holds fire for spread once T7.55 is built |
| Three turrets lost too much of their view to the ship's own shape | Map each turret's cover while the outline can still change |
| Two searchlights moved to within 1 m of the fixed guns' line of fire, as the gun check had been run before the lamps moved | Run every check again after any device moves, not only the one the move was for |
| **Plating** | |
| Decoration was going to be plated like the hull (owner) | Leave what only decorates as bare base block |
| Raised parts holding turrets were counted as decoration and left bare (owner) | Before leaving a part bare, ask what it holds up or guards. Plated blocks go under each turret, joined to the plated hull |
| Bare blocks framed the bay's force field (owner); a frame that passed its check still showed bare blocks above the opening | Plate every block round a force field, and look at the picture from below too |
| The mining laser's slimmer look showed the pocket round it, whose 16 inner blocks were iron; the rule named guns and thrusters only (designer, 23 Dec) | Harden every pocket of the hull that holds a device, whatever the device, and check again when a device's look changes |
| **To test it** | Take every bare block away in the script: each turret and device is still joined to the hull, and every force field still seals |
| **Searchlights** | |
| The front corners' lamps overlapped while the ground beside the bow and the stern stayed dark (owner) | Place them by script for the most ground lit and the least lit twice, and picture it from all four corners |
| The ramp's back met the hull's underside in a bare square corner, seen only from below (owner, 31 Dec) | Look at every ship from underneath too; a slope goes in the inner corner where a ramp meets the hull |
| None was placed high or aimed up for nearing hulks (owner) | Some high at the front, ahead and up, for nearing hulks |
| Placed for cover alone, the lamps looked chaotic (owner) | Start from mirrored rows, then tune them by script |
| Overlap was counted only near the hull and above a set brightness, so the figure passed while the eye saw plenty | Count any light that can be seen, on all the ground |
| Spreading the lamps lit a hulk 40 m ahead less well | Check a hulk at 40 m as well as close up |
| Ramp lamps "failed" a rule that no light may fall on our own hull | The rule is about wasted light; lighting our own ramp and door is their job |
| **The pilot's view** | |
| The pilot's eye was level with the bridge window's sill, so the window now starts 1 m lower | Check the view from the seat before the outline is shown |
| Lamps on the chin stood in the pilot's view | Keep the space before the bridge glass clear of lamps, as well as keeping their light off it |
| **Pictures** | |
| The plating picture was passed with turrets plainly standing on bare parts | Look at the picture against this list, not only at the figures |
| **Rooms and signs** (the wide frigate's, turned down by the owner, 23 Dec) | |
| The rooms were furnished in flat-walled boxes, and no plain grey form went to the owner first | Shape the room's shell and show it in grey before any furniture or colour (T7.39) |
| A hull pier stood in the middle of the lounge's window, a chair faced it, and seats stood off the centre line | Section 4, "A room is composed, not filled": the centre line and the view come first |
| Command chairs stood side by side with no gap | Leave 1 m between them |
| The corridor had slopes along the ceiling only and a lamp hung below it | Section 4's corridor gate, checked on the picture itself |
| Signs were painted a whole block high, in clusters, as paint on a block fills its face | Few signs, and small ones on a plate of their own |
| The pictures went to the owner without being held against the study or the corridor sketch | Someone who drew none of it judges them against both first |
| **Drawing the rooms again** (23 and 24 Dec; most were caught by the fresh judge, before the owner saw them) | |
| Beams, slopes and frames ended in mid-air, or a metre short of a wall, in the mess, the bay and the medbay | Follow every line to both its ends: it meets a wall, a post or another line, or it isn't there |
| Panel lines stopped where the next room began, or ran on some faces and not their neighbours (the galley) | Carry the lines through an opening, and across every face of one wall |
| The two sides of a room differed and nothing said why (the lounge, asked about by the owner; the medbay's beam) | Make them alike, or let the reason be seen |
| A planter, an armchair and a tall shelf came back in the cabins, because they were on the ship already | What the ship has today is no reason to keep it: each piece answers for its job again |
| Pages were drawn from a ship file older than her last changes, so a beam already taken out came back | Draw from the ship as she stands, and say on the page which file that is |
| Headroom and sizes in the words didn't match the drawing | Take every figure on a page from the model, by script |
| Someone in the shower was in plain view from the door: 3 tenths of them from its middle, 9 from one edge | Look into a washroom from both edges of its open door and from the corridor |
| Hiding the toilets put the shower in view: a cure for one thing opened another | After any move, check again everything that was right before |
| A page said the shower could be turned no other way, which was true of that corner only; the judge found another place for it | Write "nothing else fits" only after a script has tried every place in the room |
| The shower can be turned but not mirrored, and the toilet stands 0.3 m off its wall | Look up each fixed piece's sides, door and gaps before placing it |
| Left and right differ in the cabins and the washroom because the door isn't in the middle of its wall | Set each door on the line its room is built along while the plans are flat |
| The mess was briefed as having a deck above it; there is only the hull and open sky, so no lamp could be cut into its ceiling | Note what is above, below and behind each room before drawing it |
| A picture of the bay showed the old corridor through its windows, and sky through inner doorways | Draw every room and its neighbours from one shared model of the ship |
| The mess changed the corridor, which was already agreed, and its page didn't say so | A page says when it changes a room already settled |
| Panel joints broken into dashes, and the pods' small lights, were the drawing's faults and not the room's | Check the drawing against the game's own piece before changing the room |
| The wall covering went through four pages, and the floor came later still, with rooms already drawn, so pages were drawn again | Settle the ship's own set of parts before her first room (section 12, step 5) |
| The bare plates of the floor looked like paving beside the new wall panels | Choose wall, floor and ceiling together |
| Thrusters could be repaired only from outside until the owner asked for crawlways and hatches | Show the way to every thruster on the first plans |
| No way out onto the roof, and no view of the hangar from the lift or the deck above it (owner) | On the first plans: a way out to the roof for repairs, and glass onto the ship's best view from where people pass |

## 12. How a ship's rooms are designed, with or without the owner

**Faction ships are made without the owner guiding each step** (owner, 24 Dec: "Faction ships should be attempted without handholding, once we get to them. I was hoping lessons could be taken from working on this frigate blueprint that can be applied in future ships without my direct supervision. Each faction would each have their own interior look, different from the player blueprints."). The frigate is where the way of working was learned: its first rooms were turned down, all of them, and those since went ahead one after another. This section is that way of working, so the next ship starts from it. The steps and readings are Planning's, from the frigate's work; the rulings they rest on are in sections 4 and 11.

**What made the difference:** the first rooms were built whole, with furniture, signs and colour at once, in plain boxes, and nobody held them to anything before the owner saw them. The later ones were shaped first, one room at a time, in grey, and judged by someone who drew none of it.

1. **The ship's sheet.** Whose ship it is, her role, crew, where she flies, and what it should feel like to live aboard, in a few lines. For a faction's ship, that faction's interior sheet beside it (below).
2. **Pictures to aim at.** Two or three for each kind of room, from different fictional ships, with what each one teaches in a line; and what Empyrion's interiors measure (floorplan-refs/25-empyrion-interiors-lessons.md). Layout and feeling only, never copied.
3. **The rough arrangement and the big shapes** (owner, 24 Dec: "Interesting ships are more important than wasted space"): two or three big shapes chosen for looks, a heavy nose, one oversized side, a hump (examples, not a list), with a rough sketch of the silhouette; and her faction's body plan (ship-forms.md) as a plan of where things go, a Freeholder's pods along a spine, a Ledger ship's round core ringed with cargo. It is what keeps factions, and ships of one faction, from looking alike.
4. **Flat plans of every deck, then the hull round them** (owner, 24 Dec: "It reduces wasted space"), in this order:
   - Walk section 11's layout rows.
   - **No room for a trope that serves no purpose** (owner, 24 Dec: "I guess a lesson here is don't dedicate a room to tropes when they don't serve a purpose"). Planning's reading: the frigate's suit room and comms room were there because ships in films have them, and gave a player little or nothing to do. So before a room goes on the plan, write what a player does there and with which working device. Where the answer is thin, its device goes into a neighbour and the wall comes out, as the owner did with the suit room and armoury, and with the comms room and bridge. A room whose whole point is its view, like the lounge, has a purpose. A faction's room may serve that faction's people instead, if its sheet says how.
   - Size each room from what stands in it and the way round it. Figures to aim at, proposals and not rulings: 45 to 70% of the floor bare in crew rooms and 35 to 60% in holds and plant rooms, a rib, frame or slope at least every 4 m (research/starship-interiors.md section 5), and 2.5 m of headroom over any floor one walks on (Planning's call).
   - **A hangar is an empty room, where a ship has one** (owner, 24 Dec: "We do want hangars to be empty rooms, where they exist."). Planning's readings: it is sized for the craft it takes, the bare-floor figures don't apply, no furniture stands on its floor, cargo may stand there while the craft are away (the frigate's bay, owner, 20 Dec), and its walls and ceiling are still shaped, as the frigate's are with ribs.
   - Draw the plans: rooms, engines, guns and cargo along the arrangement, each at the size it needs, each door on its room's line, and what is above, below and behind each room noted.
   - Build the hull close round them and shape it for looks, armour, engines, tanks and machinery giving it its bulk. It may move to fit the rooms, but the big shapes stay.
   - Show the outline in grey before any room is detailed. A player's blueprint goes to the owner; a faction's to a fresh judge and then Planning, its forms sheet to the owner. If it is dull, she is arranged again.
   - Space left over gets a use, or is trimmed where trimming costs her nothing in looks; otherwise it stays, closed off, never as a big empty room.
5. **The ship's own set of parts,** before her first room: wall covering, floor, the lamp set into the ceiling, the section of her frames and beams, the small sign. For a faction this set is most of its look.
   - **Conduits and pipes** (owner, 24 Dec, for the frigate's core room and engine room, and for its maintenance crawlways "where they can fit that doesn't interfere with movement"): Planning's reading for later ships: machine rooms and maintenance ways may have them, clear of every lane, ladder and hatch.
   - **Rooms where people sit round something** (designer's lesson, 24 Dec, from the frigate's ready room; not a ruling): open the ceiling right over it and leave the rest plain; give one wall's metre to the storage, so the main piece stands in the middle; put the window on the line of table and lamp, not where the hull happens to be thin.
   - **Machine rooms: the machines first, then the shape** (designer's lesson, 24 Dec, from the frigate's reactor room; not a ruling): turn every front to the way one walks, so each can be reached and mended; put the biggest at the end of the way, and let one line of the ceiling lead to it. Another way, from its drive room: the main machine on the middle line, a way along each side, and the overhead lines along those ways, so that two machine rooms aren't one picture.
   - **Tunnels** (designer's lesson, 24 Dec, from the frigate's crawlways; not a ruling): hang the runs in the hull over one's head, a thick one and a thin one side by side, and light the places where one stops.
   - **Three families of rooms** (owner, 24 Dec: "Mechanical and industrial rooms should look like it"; "Medial looks clean and white, living feels warm.ans homely"): machine rooms look like places where machines work, medical rooms clean and white, living rooms warm and homely. It guides the shapes of working rooms (step 6), then the furniture and the colours (steps 10 and 11). Planning's reading for a faction: the same split, under its own shapes and colours, where its people have such rooms.
6. **One room at a time, its shape first, in grey.** Walls, ceiling, floor levels, hollows and beams make the room; the devices stand as plain shapes of their real size, and where they stand is part of the shape: a piece may move within its room, and the page lists every move. Try several rough shapes and take the best one further. With the furniture out it must still not be a box.
7. **The page.** Views from where people stand and sit, at the game's own field of view, a plan, and what changes. Every figure comes from the model. The frigate's scripts are there to reuse (F:\Galhack test\frigate\rooms-2\shells\scripts: ship.py stops on an out-of-date ship file, through.py finds sky showing through and rooms not settled). It says first, in one line, what one does in the room (designer's lesson, 27 Dec). Never show a piece in a test room when the ship has that room (designer's lesson, 27 Dec): the owner judged a 7 m test washroom as the frigate's, "way too big and empty for what's inside it" (27 Dec).
8. **The fresh judge,** by ship-room-judge.md. A page goes round again until nothing is left that the owner would turn down; most of the frigate's took two to four rounds. Then Planning looks at it too.
9. **The rooms side by side,** once all are shaped: the same joints, panels and beam heights through the ship, and each room still told from the next.
10. **Furniture and fittings,** by section 4: built for this ship, lined up with the room, only what its job calls for; none on a hangar's floor (step 4). Judged again.
11. **Colour and light last,** as one set for the whole ship. Judged again, in the game.
   - Light isn't overly bright and leaves some shadow, except in the medical area, which stays bright; maintenance tunnels are the darkest; living areas have carpet (owner, 24 Dec: "Maintenance tunnels would be the most dark"; "Lighting should not be overly bright, needs to be a level that gives some shadow"; "Except in the medical area"; "Carpet texture on floors in living areas"). Planning's reading: for every ship; a faction's sheet may differ on carpet and light with a reason.
   - **Telling rooms apart by colour** (designer's lesson, 27 Dec, from the frigate's first four rooms in colour; not a ruling; the owner on the four rooms, 27 Dec: "Yes, they look good aside from the furniture"): give each family of rooms one wall colour, one lamp colour and one floor, so they tell themselves apart without bands or stripes; light working rooms in pools, and the medbay evenly.
12. **Walk her in the game,** from the ramp to every room and every device, and add what went wrong to section 11.

**Not proved yet (24 Dec):** steps 9 to 12, and everything below on generating ships. The frigate has the shapes of most of her rooms only. When her furniture and colours are done, what they teach is added here. A faction's sheet, parts and room shapes may be worked on before that; none of its rooms is furnished or coloured.

**Each faction has its own interior look, unlike the player blueprints'** (owner, 24 Dec, above).
- **An interior sheet for each faction, before its first ship:** its room shapes, set of parts (step 5), ceiling line, doors, light, colours, furniture and what its people leave lying about, with pictures to aim at. "Styles change the form" (decisions.md) holds inside too: a faction differs by its shapes first, not only its paint. Planning passes each sheet, after a fresh judge.
- **Six sheets:** Freeholders, Meridian Combine, Ledger Exchange, Carrion Reavers, Kessari Clans, Vharn Dominion. Husks have none: they foul the ship they took. The Kessari are machines that don't sleep, eat or wash (living-fittings-list.md, a default), so their berths are docking cradles, and they have no galley or washroom (Planning's reading).
- **Where to start:** DESIGN.md 5's faction table for shapes and colours, living-fittings-list.md's table of each maker's furniture, and research/starship-interiors.md section 9 for ideas a faction's inside could follow. Those ideas are suggestions; nothing in them is ruled.
- **Told apart, before any whole ship is made:** the same kind of room (the bridge) from each faction and from the player's frigate, in grey, side by side. A fresh judge who hasn't read the sheets sorts them by whose they are. If two get mixed up, their sheets change.
- **What the owner turned down holds for a faction too** (furniture out of line, seats facing posts, filler, clusters of signs, plain boxes, ship walls like brick). A sheet may set aside one of Planning's readings on purpose, saying why; setting aside the owner's own words needs the owner.

**Rooms made by the generator are tried first** (owner, 1 Jan 2027: "I'd prefer if we tried with generated rooms first."). The order they expect (their list, in short): the kind of core structure; its components; its rooms; the rooms laid out in 3D, near what they belong with (mess by dorms by toiletry), joined by corridors, with crawlways to the back ends of the thrusters; the outside shaped round them, with thrusters, guns, landing gear and lights where they make sense; furniture and inside components; then the style, with blocks that shape the rooms, colours, signs and decoration.
- **Planning's proposal for how** (told to the owner, not ruled): a kit of parts for each faction (step 5), the owner's rulings as checks, many rolled while the game is built and only the best kept, a fresh judge on pictures of them. The first trial is the shapes that come out of the rooms' layout (owner, 1 Jan 2027: "Yes, definitely worth trialling shapes the procgen pushed out, first"), in grey, beside the same lists with big shapes picked first; for it, the layout goes before step 3's big shapes. Then one kind of room, beside the frigate's.
- What follows, rooms made by hand, is the way back if the trial falls short.

**Faction ships are generated from rooms made by hand** (generated: owner, 15 Nov, DESIGN.md 5 "Everything you meet is generated"; the rooms by hand: owner, 24 Dec, "I'm with your pick"):
- **By hand:** a set of good rooms for each faction, several of each kind, through the fresh judge. Steps 2, 5 to 8, 10 and 11 apply to a set of rooms. Each room is drawn to limits written on its page: its size, the line its door stands on, what may lie above, below and behind it, and which walls may be hull. Steps 1, 3, 4, 9 and 12 are done on the first generated ships that use the set.
- **By the generator:** which rooms a ship has and where they go along her body plan's arrangement, the corridors between them, the hull close round them (steps 3 and 4), and the wear, colours, cargo and clutter. A room may be mirrored, or stretched where it was built for it (Planning's proposal, as shown to the owner); mirrored only if every piece in it allows it (the shower can't be), and the mirrored room goes to the judge too.
- **Checked on every roll,** and rolled again if it fails: every room and device can be reached, no line ends in mid-air, no seat faces a post, headroom, what is seen from a washroom's door, and that she flies.
- **Known cost:** with few rooms to a faction, players will know them again, soonest on the biggest ships; more rooms are the cure.
- **No two alike** (owner, 16 Nov, ship-forms.md "Variety everywhere, inside and out"): several rooms of each kind, several body plans a size, and the judge lays rolls beside each other for sameness as well as faults. ship-forms.md's fourth gate, 50 fresh rolls by role, is run as well.
- Fresh rolls, several a faction, go to the fresh judge as pictures. A fault in one roll is mended in the rule or in the room it came from, never in that ship alone.

**What the owner sees** (Planning's reading of "without handholding"): not each room, nor a question at each step. The outsides' forms sheet still goes to them once (ship-forms.md, first gate). The rolls that passed go to them once, as a finished set they can turn down. A question goes to them only when their rulings pull two ways.
