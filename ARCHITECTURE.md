# GalHack architecture: the rules the code follows

**Status: APPROVED, 26 Nov 2026** (the owner left the approval to Claude: "I'm trusting you on the approvals"), after seven independent reviews. Nothing here is built yet. Work starts on the owner's go.
- **v2:** revised after an adversarial review that checked v1 against the code, DESIGN.md and the owner's rules. It found 19 problems; all are folded in here, and the largest are rules 2 and 12, section 2b, section 4c and the new order of work.
- **Where it comes from:** the root fixes in [offworld-audit.md](offworld-audit.md) and [structure-audit.md](structure-audit.md), the rules from [silent-failure-audit.md](silent-failure-audit.md) and [test-coverage-audit.md](test-coverage-audit.md), and the owner's decisions of 25 Nov.
- **Once approved:** every brief cites it, and every merge review checks against it (section 10).
- **Names:** class names are proposals. Where a current class keeps its job, its name is given.

**Why it exists.** Every audit found one habit: a feature solved one case beside the old code and never became the rule every case answers. The results:
- systems tied to the starter planet;
- one player baked in;
- the same job done two to nine ways;
- data with no lasting identity;
- failures that make no noise;
- tests that only prove the starter.

These rules are the general case. No band-aids: a fix that patches one case breaks a rule here, and is not merged.

---

## 1. The rules
1. **Everything physical is held by one world, and reads it from itself.**
   - Each world-held thing (a sleeper's body, a vessel, a creature, a bag, a shot, an effect) has exactly one `World` field, set only by `Attach`, `Detach` and `Move` (rule 5).
   - A system acting for a thing reads `thing.World` on each call and keeps no copy. No system stores a world, planet, weather, wildlife, places or sound reference in a field.
   - There is no game-wide "current world".
   - A worker job (world building, place building, sky baking) carries the world key plus that world's generation number. It drops its result if the world was freed or rebuilt meanwhile.
     - Today's jobs with no such check: `Place.RebuildStale` (broken chunks meshed on a worker and put in a piece at a time), the `DepositFinder` recount, `TerrainStreamer`'s voxel and height jobs, `WildlifePatch.RollAhead`, and `MakeOrbit`'s wreck shapes built on a worker (`StructureShapes.Hold`/`Return`). Step 1 sweeps them.
2. **Each world in play has its own Godot world** (DESIGN.md 1720): its own World3D, physics space, navigation and scene root.
   - Rays and shape queries go only through that world's `WorldQuery` (section 6), never through `GetWorld3D()` of whatever node is at hand.
   - Parking a world pauses its space. It never shelves bodies by clearing collision layers, as `Spaceflight.Park` does today.
   - A body is in exactly one world, and no world reaches into another's space. What crosses a cabin's line (rays, shots, sight, sound, AI targets) goes through the one cross-chain rule in `WorldQuery` (section 6), never through another world's physics space directly.
3. **There is no special starter.** The start world is the first world, and the start system is just where you begin (owner: "it's unlikely we'd ever return to it once we leave").
   - Code never asks "is this the starter", "is this home" or "is this the first orbit".
   - The start system parks, frees and restores by the same rules as any other. Nothing keeps it in memory.
4. **There are many players** (up to four, one per cryopod). A sleeper is one of a list. Simulation code takes the sleeper it acts for. Only the view (camera, visor, menus, audio listener) reads "the local sleeper".
5. **Joining a world is one step.**
   - `Attach(world)` makes every registration (physics, weather, tracking, lists, events) and returns a handle holding them.
   - `Detach` disposes that handle. It never undoes by looking the world up again.
   - `Move(from, to)` is the only way across (section 4c). Spawning, crossing and removal call only these.
6. **Who claims a thing and where it is held are two separate facts** (section 3). Every physical thing is held by the world it is in and carries a `Source` and a `Claim` (sleeper faction, NPC faction, or none; a structure's is its core's, section 6). Only non-physical state is held by a sleeper or by the game.
   - **`Source` is any thing's ID:** a sleeper, a person, a device such as a turret, a loose item such as a chain-exploding drum, or the world (weather).
   - **A source's claim is its own:** a device's is its structure's core claim, a loose item's is its own claim if it has one, and the world's is none.
   - **Harm compares the source's claim with the target's once,** in the shared path, under the friendly-fire setting (off by default, DESIGN.md 1514), with self-harm as DESIGN.md 659 states.
   - **XP goes only when the source is a sleeper.** A gunner's or pilot's shot has that sleeper as `Source`; turret AI kills give none (DESIGN.md 613).
7. **Everything that lasts has a stable identity** (section 4).
   - IDs of things that last are opaque, from a generation key or a persistent counter, and carry no location. Nothing reads "where it is" out of an ID; that comes only from the record of what holds it.
   - Stored positions are the holder's key (a `WorldKey`, or a structure's ID aboard) plus coordinates in its fixed frame.
   - Seeds come from one helper.
   - Never list order, object references, session counters, or a key parsed from a string.
8. **One job, one path.** Damage, salvage, digging, shelter, ground and gravity, queries, events and markers each have one shared path (section 6).
   - A second implementation is not merged. A missing case is added to the shared path.
   - A replacement merges only together with deleting what it replaces.
9. **Facts, not names.** What a thing is comes from a data field or tag, never from comparing an ID, name or label string. "Space" means facts about the place (no air, no ground under you), never "the zone is an orbit".
10. **Every world has every system, and missing ones fail loudly** (section 8). A system with nothing to hold is the same class holding empty data, never a stub class and never a null. A cabin isn't a world in this sense: it reads its systems up the chain (section 2). A world attaches only once all its systems are `Ready`, so no caller checks or waits. `?.` on a system is not allowed.
11. **Game-wide settings and game data live in one place.** Mode and the owner's options sit in one game-level object, read when acting, never copied into worlds or machines. Items and blueprints are game-wide. Planet and climate rules come from each world's spec, read through `thing.World`. Simulation size is never set by a client's display settings.
12. **Simulation and view are separate.** A world not drawn on this machine runs simulation only: physics, AI, weather and survival, no drawing, sky field, foliage, sound or effects. Whether a world is drawn is a view question only and never changes its simulation (its rate is section 2b's). View systems exist only for the drawn world and are made in its view attach. The drawn world is the outermost world of the local sleeper's chain (the first world out from their cabins that isn't a cabin); cabins are never drawn, and everything in them is drawn at structure × local. Engine-wide state (global shader values, environment, `AudioServer` buses) is written only by the drawn world's view (section 2b).

---

## 2. The world model
```
Game (one per host: the seed, the clock, the faction record, the list of sleepers)
 └─ Galaxy (made from the game seed)
     └─ System (stable key from its seed, not its catalogue index)
         └─ Anchor tree: system → barycentre → star or body → … → site, each anchor with its own orbital path
             (stars, barycentres of close binaries and circumbinary planets, worlds, moons, rock fields and rings,
              gap sites between orbits, rogue bodies with no star, a black hole's inner systems)
             └─ World = anchor + layer (a fact of its anchor: surface, orbit, rock field, …)
                 Also: each structure's cabin (key: the structure's ID; a physics space whose systems are its world's)
                 and each jump's transit world (key: the jump's ID)
                 Each is its own Godot world (rule 2), in play or a record on disk
                 ├─ its systems: ground and diggable bodies, weather, wildlife, places, loot, devices, query, events
                 └─ things held in it: each with one World field (rule 1)
```
- **The galaxy comes from the game seed.** The start world is generated like any other body: one path, no `SkySystem.For(spec)` beside `StarProfile.Of`. *(Structure A-6.1 and A-6.2.)*
- **Guarantees are requirements, not a start flag.** Any system can carry a set of requirements into the one generator, for a test. The start has none of its own (owner, 9 Dec: "no special treatment for starter worlds! A starter worlds is ONLY a world we start from!"): it is an outer-rim world found by searching the galaxy's rim, rolled like any other, with the bunker placed on it. No G or K star, world kind, size, vacuum moon, high-gravity world or drive materials are required of it, and no generation step asks whether a system is the start.
- **One star model.** Each star carries its class's temperature, radius, mass and brightness, and everything it lights comes from those: colour, light, its size in the sky, the zones and its worlds' temperatures. There is no second star class (today's `StarClass` and the 12-to-5 `SkyRig.ClassOf` go).
- **What keeps a world in play (interest points), and nothing else:**
  - a connected sleeper on it;
  - a connected sleeper in any cabin on it (a cabin's chain runs out to its world);
  - the destination of each tracked crossing holding a destination slot, from "transition likely" until arrival or a stated cancel, and from commit its transit world (section 2c rule 1);

  An NPC vessel is never itself an interest point; a jump's interest points come from what it carries (section 2c rule 1), never from whose vessel it is. Bases, turrets, machines and parked ships never hold a world. A world with no points is frozen at once (owner: "there is literally no reason to have them active in memory"). It stays loaded but frozen for about 2 minutes (owner, 25 Nov), so hopping between surface and orbit doesn't regenerate it. Nothing in it ticks during that time. Then it is freed to its record. The 2 minutes are the longest it stays: when memory runs short, the world left longest ago is freed first (Planning, 31 Dec; root-fix-tasks.md T3.4).
- **Offline sleepers are held records, never bodies.** Only connected sleepers are interest points.
  - An offline sleeper is stored as a held record inside its holder's record (the structure they were in, or the world they left), like any thing in `things/`, at its local position. It is never a body in a world.
  - The held record keeps its local position and its support, if any (the structure and cell of the seat or block it was on, or the world's ground). Any change to its holder or that support (a split, a merge, the cell destroyed, the ground dug away under it) re-runs the one child test on the stored position, support first, then enclosure, exactly as for a live body; freeing and jumps carry it with its holder. So a logged-off friend holds none of the 4 world slots, and their seat follows the ship.
  - `sleepers/<id>` keeps only non-physical state: vitals, pack, progress, tech, respawn pod IDs and the home flag.
  - Logging in spawns the body by `Move` from wherever that held record now is, at the spot the placement query gives (section 6): the stored position if clear, else the nearest clear spot.
- **Several points on one world:** streaming, wildlife, weather hazards and places run around each point, not one `Focus`. *(A-R2.)*
  - Collision streams around every interest point, and around any fight the host simulates.
  - Today `Streamer.CollisionRadius` is set from one sleeper's vehicle (Game.cs:925), and rounds past it fall back to the height map.
  - Collision streaming is separate from drawing. An undrawn world streams collision only (rule 12).
- **Frames:** the host simulates each world in one fixed frame (DESIGN.md, "Precision"). Simulation positions never shift. A surface's frame has its origin at the map's corner today, so the largest map's far edge is at about 3.9 mm. It stays there and isn't centred (owner, 22 Dec, on T2.7's far-corner results). A surface wraps per body (owner, 2 Dec): each thing keeps its true position on the map, and a view draws it at the copy of the map nearest the viewer (T2.7). Only clients offset what they draw. An orbit zone's frame is centred on it, and its size is limited so precision holds: a 64 km radius, about 3.9 mm at its edge (decision 10). *(A-2.2, A-4.6.)*
- **Cabins (owner, 26 Nov: one model for every structure).** A structure's cabin is its own physics world (DESIGN.md 1725) in which everything that is the structure's child moves in the structure's frame. Bases, hover and flight vessels alike: the core's mode never decides anything about worlds, since it can be switched at any time, even in flight (DESIGN.md, switching modes).
  - **A cabin is a physics space, not a full world.** Its systems (weather, wildlife, places, air, sky) are its `Outside`'s, read up the chain (rule 10 holds for the world at the chain's end). It owns only its space, its children and the structure's still collider copy.
  - **Every structure has a cabin from the moment it exists,** keyed by the structure's ID with no location fields (where it is comes only from the structure's record in its outer world): made with the structure (at world make, at spawn, when built, when severed), its space taken from a pool, inside the world's budget. It has no rate of its own: it steps in lockstep with its outermost world, running or paused. It runs where that world's per-point sims run and wakes whenever anything moving enters its extent; it is paused otherwise, and freed only with its world or its structure, inner cabins before outer ones. When a structure moves to another world, its cabin's budget and freeing move with it in that `Move`. Freeing commits everything aboard (cargo, bags, creatures, crews, craft) into the structure's record, through the ledger. No cabin is made or freed because something boarded or left. T0.4 measures the cost per cabin and the real count per world, and section 2b states the cap. Today every vessel, wrecks and bases included, already builds a `CabinWorld` in `Furnish` (StructureShapes.cs:153); what goes is everything that bypasses it.
  - **The inside-set, defined once per structure:** a flood fill from its built shape (the cells it encloses, walled courtyards and decks' columns included, capped at the structure's top). It is recomputed when the structure is built onto or taken apart, never when damage removes blocks, so a blown-off roof leaves the set, and the 1 g, as they were (owner, 25 Nov). Membership and gravity both read it.
  - **Who is a child: one test** (DESIGN.md, "What's a child of what"). **Support decides first:** a body with a support (the dominant support under its centre of mass, carried through stacked bodies) is the child of whatever holds that support, the innermost structure, or the world when it is the world's ground. **Enclosure decides only for unsupported bodies** (falling, floating, flying): one whose centre of mass is in a structure's inside-set is that structure's child; an unsupported structure (a craft flying in) becomes one only as most of its blocks are in the set, so a craft flown close past a parked one is never held by it (the Director's mend, agreed by Planning, 31 Dec, T2.7). This is DESIGN's "mostly enclosed by it even while touching nothing", not a ground exception: ground is simply the world's support. The innermost structure wins; when neither holds, it moves up one level, keeping its position and velocity. It runs every physics tick for bodies near a structure, with hysteresis both ways: a distance past the set's edge, and on losing support a hold (a short time, or until the body is a set height clear of where it stood) during which it keeps its last support's parent, so a hop, a stumble or bumpy ground never flips it; the hold also ends once the body is the hysteresis distance sideways, so it never leaves the mirrored zone, and `Move` runs only when the answer changes. There is no other definition of "aboard": no bounds box, no door rule, no lookup by position, no kind check but the one above (a structure by most of its blocks, anything else by its middle).
  - **Nothing moves a crowd between worlds except a change to the structure itself.** Boarding, a mode switch and liftoff move nobody: things join and leave one at a time. A split, merge or destruction re-runs the test on every child of the cabins affected, and the moves commit as one batch through the ledger (a severed half's crew go to the new wreck's cabin; a destroyed structure's children move up a level).
  - **The seam is one-sided: nothing passes through anything across the line, and each contact has one owner, the inner world.** The cabin mirrors every body of every world up its chain within its extent plus the hysteresis distance plus v·dt, as a Jolt dynamic body with the real body's mass, re-posed from it each tick; the velocity change the cabin's step gives a mirror goes back to the real body as one impulse, and `Ram` applies only the damage. A kinematic mover's one move sweeps its own world and each cabin it overlaps (through `WorldQuery`, in the structure's frame), so a creature at a door is stopped by the crate inside it. Mirrors collide only with cabin children and carry no gravity: mirror-against-mirror, mirror-against-ground and mirror-against-the-structure's-copy contacts all belong to the outer world, which already solves them. The outer world holds cabin children only as targets for rays and hits, never as colliders. Ground enters a cabin as the terrain streamer's own shapes (shared, rebound on each chunk rebuild, never copied), only while the structure is fixed or landed; each running cabin's extent is a collision interest point for the streamer. Once the structure moves, a dirt-stander's support is the world, so they move up and are left behind.
  - **Impacts on the structure's own copy act on the structure,** exactly as contacts across the seam act on the real body: a shuttle crash-landing in a bay or a crate thrown at a bulkhead pushes and hurts the ship. Only closing-speed impacts transmit; resting load is carried by the mass sum below, so core gravity is never a reactionless push. A structure's mass is its own plus its cabin's children's, summed up the chain each tick, so a carrier with three frigates aboard accelerates as one that heavy.
  - **Rays and events (section 6):** wherever a ray's segment overlaps a structure's extent, `WorldQuery` also tests that span in its cabin, in the structure's frame, both ways and to any depth; the nearest hit wins, and an area query (`Harm`, blasts) counts each body once across the chain, by its identity. Sound and events spread the same way. AI holds a target anywhere under the same outermost world (sibling cabins included).
  - **Gravity, one rule:** a body's gravity comes from the innermost structure that either holds it as a child or holds its centre of mass in its inside-set, while that core works, else the next one out, then the world. A bare point (a loot spawn, a query) uses the inside-set alone. So a sleeper walking a powered ship's top is at its 1 g (DESIGN.md 1199), someone on a base's dirt floor or in a walled courtyard is at the base's 1 g, and a jetpacker high above a deck is under the world's gravity. Air comes from the innermost sealed volume.
  - **A thing's parent is its world's structure.** A thing aboard has `World = cabin` and reads the structure first (sealed rooms' air, the core's 1 g), then the structure's own world, and so on outward, for weather, and for air and gravity where a structure gives none (owner, 25 Nov). A ship with its core off inside a powered carrier gets the carrier's 1 g. There is no second parent: `ParkedOn` and the `BodyKind.Base` checks go (PhysicsWorld.cs:275), and `CarryParked`'s carried mass becomes the chain sum above.
  - When a structure moves, only the structure goes through the ledger. Things aboard stay in the cabin and re-read `Outside`, in one call from the ship's `Move`.
  - **Cabins nest to any depth** (owner, 26 Nov: "A cabin can be inside a cabin can be inside a cabin"). A shuttle can sit in a frigate's cabin, which sits in a carrier's cabin, and so on. Nothing assumes one level:
    - `Outside = ship.World`, and that world may itself be a cabin. Every lookup (air, gravity, weather, exposure, "what am I inside") walks the chain outward until it reaches a world that isn't a cabin. Nothing caches a resolved chain past a `Move`.
    - A connected sleeper in a cabin keeps every world up its chain in play, since each structure is a body in the cabin around it. Every running cabin counts against section 2b's budget.
    - Freeing works from the inside out, with the world: an inner cabin is freed before the one around it, and freeing a cabin commits the ships in it into its ship's record, each with its own record inside, to any depth (section 4c).
    - Jumps, climbs and docking carry the whole nest: ships inside a cabin ride along with their own cabins and everything in them.
- **Diggable bodies:** a world's ground and each asteroid in a field are each a diggable body, with their own terrain, ore, change record and gravity. Digging acts on the body the ray hits, never on "the zone's planet".
- **The world manager** (today mixed into `Spaceflight`) makes, parks, frees and restores worlds and runs the commit queue (section 4c). Travel (a vessel's climb, warp or fold) belongs to the vessel.
  - Any vessel may `Move` between worlds by the same path.
  - **NPC vessels cross by section 2c rule 1's one rule** (refining owner decision 2, 25 Nov, a refinement the owner accepted on 29 Nov; DESIGN.md 1456): an ordinary `Move` between two running worlds for a climb or descent, otherwise untracked unless the vessel is itself ours or carries anything of ours, and never themselves an interest point.
  - **Jumps** (warp and fold) are described in section 2c.
  - NPC travel between stars is not simulated. NPC traffic is placed on a world, by rule, when the world is made (owner: "we don't need to track every trader and raider").
- **References across worlds** (an AI's target, a marker, an open container, the ledger's `_ids` map) are IDs resolved through the world manager. A world out of play gives back "not here", never a stale object.
- **The start system** is freed like any other (rule 3). Today `ParkHome` keeps it loaded and `FreeAbroad` frees every other star's (Spaceflight.Fold.cs:288-289). No design calls for that. It survives because about 20 systems hold the starter zone. `ParkHome` goes only after section 4's change record exists, or the start system's digging, places and deaths would be lost on the first fold.

## 2b. Running several worlds
Co-op players may be any distance apart, systems apart included (owner). The host runs every world with an interest point, up to:
- one per connected sleeper (4); an offline sleeper is a held record (section 2) and holds no world;
- plus the cabins of the structures in those worlds (each in lockstep with its outermost world: running where the per-point sims run, paused elsewhere, memory only; a pause stops only the bodies' physics in the cabin; every structure-held state in a chain, power, fuel, timers and room air, ticks with the chain's outermost world, so linked volumes always step together), up to the cap T0.4 sets;
- plus the destinations being prepared and the committed jumps' transit worlds.

The frame budget has to hold that peak.
- **Simulation only, off the view:** the worlds not drawn run simulation only (rule 12).
- **Every occupied world runs at the full rate:** a world is occupied when a connected sleeper is in it or in a cabin in it. The budget is split by the number of occupied worlds. A cabin has no rate of its own: it steps in lockstep with its outermost world, running or paused. A lower rate applies only to a whole outermost world that nobody occupies, or a destination being prepared. *Its numbers come from the step 2a prototype.*
- **Process-wide budgets are split or shared by a stated rule:**
  - `FramePacer` paces at 60, and `TerrainStreamer.UploadBudgetMs = Pacer.Room` (Game.cs:924) is one room per frame. It paces drawing only: collision comes in on ticks, never on this budget (T1.11).
  - `GcPacer` collects every 16 MB, and the garbage from every world shares it. Damage work doubled the allocations.

  Each gets a per-world share, or is split per world.
  - Freeing a world must also give its memory back. `GcPacer` only collects young objects, so a parked or freed world's native memory waits for a full collection (warp work's memory trace). A freed world triggers one, spread so it doesn't cost a frame. That only helps once nothing still holds the world: T1.8 found a freed world's place-builder thread (`PoiBuilds`) never stopped, reaching the whole planet through `builds.Hold` (PoiPlaces.cs:207), so freeing two planets returned about 110 MB of managed memory out of 1.0 to 1.8 GB (30 Nov).
- **Threads:** heavy world work (generation, place building, AI batches, record writing) runs on workers across the cores (owner: "use all the cores"). The plan, from T0.4 (29 Nov: the game used at most 2 of the stand-in's 4 cores, and the main thread limits the frame): each world's simulation (wildlife thinking and moving, our own `PhysicsWorld` step, town ticks, weather) is one job per world per tick on the worker cores, joined before the tick ends. The main thread keeps engine calls and the drawn world's view. Generation, baking and place meshing share the same pool at lower priority. Jolt needs no thread of its own: its whole step was 0.1 to 0.2 ms a tick for 4 worlds and about 30 cabins.
- **The budget split (T0.4, 16.7 ms):**
  - the drawn world: 9 ms (the walk measured 5.8);
  - each other occupied world at the full rate: 1.5 ms of main-thread time, simulation only;
  - game-wide work: 1 ms;
  - headroom: 2.2 ms;
  - a whole outermost world nobody occupies runs at a quarter rate. A destination being prepared gets no tick until it arrives, and each piece of its arrival fits 2 ms (today up to 79 ms, and a first place standing up takes one frame of 0.7 to 0.9 s);
  - shares: one `FramePacer`, paced from the drawn picture; `UploadBudgetMs` gives the drawn world half its room and the other running worlds split the rest, for meshes only (collision lands on each world's ticks, and a wait for it stalls only that world's tick job; T1.11); one `GcPacer` (one heap), its thresholds unchanged, and a freed world starts a background full collection, never a blocking one (blocking took 392 to 609 ms); `PoiPlaces.BudgetMs` becomes one place-standing job across all worlds.
- **Memory (owner, 4 Dec: "10 GB minimum, 16 GB absolute max is what we should aim for"):** the whole process, at the stated peak, aims to fit the 10 GB minimum spec and never goes over 16 GB. The spec is there to keep our code lean and stop bloat. T0.4 measured 4.9 to 9.3 GB for one world, so T1.8 measures and cuts first.
- **No whole-world writes on the main thread:** records are dirty-tracked and written in small pieces off the main thread. *(The ledger's own note, Fold.cs:487-490: one wreck's blueprint at every commit "was 140 ms a fold".)*
- **The gate:** the full stated peak: 4 occupied worlds, each at the full rate with all its per-world sims, each sleeper inside a three-deep cabin chain, plus every structure's cabin within the per-point sims' range at the count T0.4 measures, with their seam mirrors, plus the frozen worlds those four sleepers have just left (three each, or as many as memory allows), plus four destinations being prepared at once and their transit worlds (the destination slots: one pool for every climb, warp and fold, NPC or not; a crossing waits for a free one), on the 4-core GTX 1050 stand-in at the lowest preset, holding 16.7 ms with headroom.
  - It runs as a multi-world PopRoute route.
  - There is no headroom to assume. Today's single world on the owner's settings already fails bike and fly frame checks (13 fails on 18 Nov), so step 2a starts from a measured baseline.
  - It's measured on the Forward+ renderer (every prototype since 30 Nov, test-build 9cdd57cb; the far blobs were NaN pixels, fixed at their cause). Same-seed A/B against Mobile on the owner's settings: CPU about level, GPU p50 lower (fly 5.09 to 4.87 ms); bike and fly p99 fail 21/25 on both renderers.
- **View-side jobs follow rule 12:** far tree models (proto/forests) and voxel ground to the horizon (`TerrainStreamer`). They exist only for the drawn world.
- **Engine options, decided by the owner (30 Nov, "Yes to both")** on T0.4's findings (29 Nov). Engine work stays on the table, but none is planned now:
  - **physics threads: no engine work.** Jolt's step is tiny (0.1 to 0.2 ms), and our own C# physics moves to workers;
  - **undrawn worlds: game-side simulation-only mode.** An undrawn World3D still costs about 0.75 ms of renderer time and 120 to 230 MB of video memory. Giving an undrawn world no view nodes removed the renderer cost with no engine work. The engine option comes back only if video memory won't come down;
  - **orbit zones: a 64 km radius** from the zone's fixed centre (owner, 2 Dec, "64 km, warp beyond"; was 32 km on 30 Nov). A float's step is 3.9 mm out to 65.5 km, twice the 2 mm of a surface frame centred on its map. (Today a surface's frame has its origin at the map's corner, positions 0 to W, so a 64 km map's far edge is at 3.9 mm too; it isn't centred, section 2, Frames.) A moon that never gets more than about 58 km from its planet (the radius less the moon's own reach, about 6 km) stays in the planet's orbit world. A moon past that, out to about 120 km, where its orbit world touches the planet's, is its own orbit world (anchor plus layer) and is still flown to: flying out of the parent's orbit towards it crosses into its orbit world through the one crossing path (DESIGN.md 163), with the moon in view the whole way. So every one of the start world's moons (30 to 102 km) is flown to, the nearer ones within the planet's orbit world. A farther moon (a gas giant's outer moons, out to 840 km, solar-systems.md) is reached by warp; flight holds at the orbit world's edge as the cap holds it. No double precision (that would need a custom engine build and doubles throughout our physics).

## 2c. Jumps with several players
Players warp and fold independently and may each be in any system (owner, 25 Nov). Several sleepers may be aboard one ship that another sleeper jumps, seated or standing.

**What exists today:**
- One jump, one target and one fold hook for the whole game: `Spaceflight.Jumping`, `Target`, `FoldTo` (Spaceflight.Jump.cs:22, 80, 83).
- The tunnel isn't a place. The ship stays frozen in the world it left (`Hold`, Spaceflight.Jump.cs:169), and the tunnel is only drawn over the screen. A sleeper who opened a door mid-tunnel would step into the old world and be left behind.

**The rules:**
1. **Every vessel has its own jump.** Spool, tunnel and arrival are the vessel's state. Any number of ships can jump at once, to different destinations. **Which path a crossing takes: one rule.** A vessel that is itself ours (its claim is the Sleepers faction's or a sleeper's, section 3), or whose cabin chain holds anything of ours (a sleeper, connected or a held record, or anything with such a claim; a label never counts), makes a *tracked* crossing: the ordinary path (a climb or descent is one `Move`; a warp or fold is two `Move`s through a transit world). No core task builds NPC jumps (today's `SkyTraffic` flies only between surface places); when F6 adds them, its traffic rule gives their targets and this rule decides whether each is tracked. An NPC vessel carrying nothing of ours moves by an ordinary `Move` only for a climb or descent between two worlds both running (pirates following you up; a world frozen in its grace doesn't count); any other crossing of it, every NPC jump included, leaves as untracked traffic, which is its holder reporting it removed (4c, "gone only when destroyed": an event cleans itself up, DESIGN.md 1453), and arrivals are placed by the destination's traffic rule (DESIGN.md 1456). Whether a crossing is tracked is re-checked through the spool or approach by the same child test that decides what rides, and is final at commit. An NPC vessel is never itself an interest point, and untracked or NPC-only crossings take no slot. **Destination slots:** every tracked crossing takes one of four slots (section 2b's gate) at "transition likely" (nearing the crossing, or a warp or fold spooling, DESIGN.md 169) and holds it until arrival or a stated cancel (the spool called off, the ship leaving the approach band, the re-check finding it untracked, or its source world freezing: before commit a crossing lives only while its source world runs; after commit its transit world, itself an interest point, carries it), whatever state its destination is in. While it holds its slot, its destination is an interest point, and from commit so is its transit world. With no free slot, a jump waits in its spool and a climb or descent holds short of the crossing (a longer spool or approach, never a freeze). Arrival waits until the host's world is ready and every connected sleeper whose outermost world is the transit world (anyone who stepped out mid-tunnel included) has reported their client ready, so each ship's tunnel lasts until then, up to a stated limit. Each client's own tunnel lasts until its own destination is loaded (DESIGN.md 169: a slower PC gets a longer tunnel, never a freeze); after that limit, the host's arrival commits for everything held in the transit world in one batch, and a lagging client keeps drawing its tunnel until its destination has loaded. Lag is a view question only: until its client loads, the host holds the body as it holds any client whose input has stalled (section 9b: no input, so the body keeps to its support, or drifts in 0 g, under the ordinary rules).
2. **The pilot jumps the ship.**
   - The sleeper in the pilot seat chooses the target and starts the spool.
   - Once committed at the end of the spool, the jump finishes without a pilot.
   - **Calling it off:** only the pilot can call it off, by pressing J or leaving the seat during the spool; passengers can't (owner, 25 Nov and 4 Dec). Once the jump commits it can't be called off: J does nothing in the tunnel.
3. **Everyone aboard is warned.** The spool shows on every aboard sleeper's visor and its sound is heard, seated or standing, on the hull or inside.
4. **A jump is two ordinary `Move`s.** At commit the ship moves from its source into its own transit world, with the tunnel as its sky; at arrival it moves from the transit world to the destination. The transit world's key is the jump's ID, and it keeps records like any world, so nothing exists twice. Its record carries its jump: the target anchor and the time left. Everything always has a world (rule 1). Two ships' tunnels never meet. A committed tracked jump (rule 1) is an interest point for its transit world and its destination until arrival commits.
5. **What goes is decided at commit:**
   - **Only the jumping ship enters the transit world, with its cabin** (owner, 25 Nov). Everything that is the ship's child at commit (section 2's test) is in its cabin and rides along: sleepers seated, standing or on the outer hull, cargo, crews, and ships clamped to it or parked inside, each with its own cabin. There is no second list of hull riders or clamped ships.
   - Every other ship is unaffected, however near. Anything that stepped off before commit stays behind.
6. **At arrival, everything the transit world holds moves to the destination** in the ship's frame, as one ledger batch. It is decided by "held in the transit world", never by being a sleeper. That covers the ship, a sleeper who stepped out, their death bag, a crate thrown out and a shuttle that undocked mid-tunnel. Stepping out of the cabin mid-tunnel, from a hatch or off the outer hull, is the ordinary move up one level into the transit world, so that sleeper comes out floating beside the ship (owner, 25 Nov: "arrive beside the ship"). Nothing is lost in a jump.
7. **Saves:** the transit world's dirty records are flushed by section 4c's queue like any world's. After a crash, the transit world loads like any world: it is rebuilt from its record, its tunnel resumes as an interest point, and the ship arrives by the normal arrival `Move`. Passengers ride inside the ship's record.
8. **Disconnects:** a sleeper who drops out mid-tunnel becomes a held record inside the record of what holds them (the structure they were aboard, or the transit world), like any offline sleeper (section 2). It is carried with its holder: with the ship, or in the arrival batch. They log in from wherever that held record is at the destination.

## 3. Who claims what, and where it is held
Owner decisions, 25 Nov.

| Thing | Claim (owner) | Held by (where it lives) |
|---|---|---|
| A connected sleeper's living body and suit | that sleeper | the world they're in (the cabin when aboard) |
| An offline sleeper's body | that sleeper | a held record inside its holder's record, at its local position (section 2) |
| A dead sleeper's corpse | none; labelled with the sleeper's ID, like a bag | the world it's in, an ordinary world thing |
| Vitals, pack contents, level, XP, unlock points, tech tree, destination, chosen star, respawn choices (pod IDs: start pod, home, others), the home flag | that sleeper | the sleeper's record (not physical) |
| Shots in flight, effects, debris, gibs, blood | none; `Source` = the ID of what made it | the world they're in |
| Structures, vessels, bags a sleeper drops | Sleepers faction (a structure's claim is its core's) | the world they're in; the Sleepers faction record keeps only an index of them by ID (T3.1b) |
| Lockers in the four cryopods | Sleepers faction, labelled with the pod's sleeper | the world it's in |
| Star charts (visited stars, marks, wrecks seen), standing | Sleepers faction | the faction record |
| Towns, raiders, NPC ships, owned wrecks | that NPC faction | the world they're in |
| Terrain edits, felled plants, deposits, wildlife, places' memory, unowned loot | none | the world's change record |
| Seed, galaxy, clock, mode, settings, list of sleepers | the game | the game record |
| Camera, visor, menus, map pan and zoom, audio listener, hands' viewmodel, torch light | the local client | the local view only (rule 12) |

- **A bag's label** is the ID of whoever's things they were, of any kind (sleeper, person or creature), so there is one generic bag (DESIGN.md 683) and the corpse check matches people and animals. "Ours" reads only the claim, so a teammate's bag is ours by its claim, never by its label.
- **Death makes a corpse.** The body becomes an ordinary world thing: a corpse held by its world, with no claim, labelled with the sleeper's ID like a bag; it can rise as a Husk (DESIGN.md 682). The sleeper gets a new body at respawn.
- **Respawn choices are pod IDs** in each sleeper's record: the start pod, home and others. The home flag is per sleeper, in their record, never on the shared block, and records when it was set. It is the only Home flag (owner, 4 Dec): Home for auto-transmit is the structure that holds the sleeper's home pod. A fresh start (DESIGN.md 680) just adds a new start pod ID. "Nearest" is searched over the faction's index of pods by the anchor of the outermost world first (a cabin counts as the world around it; a transit world as its jump's target anchor; a pod in a transit world isn't offered until arrival), by distance, then the same system from the anchor tree, then by galaxy route distance. A pod takes one waking sleeper at a time.
- `Lootables.Spill` and every spill take a claim, so a stranger's cargo is never "ours".
- NPC factions have no tech tree.

## 4. Identity and the change record
- **`WorldKey`** is a typed value: game seed, an anchor in the system tree, and a layer.
  - **The tree** runs system → barycentre → star or body → … → site. A star, a barycentre (close binaries, circumbinary planets), a gap site (a deep-space site between orbits), a rogue body (no star) and a black hole's inner systems are each an anchor with its own orbital path. Which asteroid field or ring is part of an orbit world, and which is its own world, is settled in the same tree. A fold arrives in orbit of a star, which is an anchor.
  - **The layer is a fact of its anchor** (surface, orbit, rock field, and so on).
  - **A cabin's key is its structure's ID,** with no location fields: where it is comes only from the structure's record in its outer world. **A transit world's key is its jump's ID.**
  - Code reads its fields. It is never parsed from a string. Today's `StartsWith` checks on zone names go (ZoneLedger.cs:284, Fold.cs:440), as do the `"b"+index`, `moon<index>` and `star<n>` names. It is stable across generator changes that don't move an anchor, and adding suns to a system (F1) changes no keys.
- **The ID of anything that lasts is opaque and carries no location.** It is made from a generation key (site seed, cell, species and spawn slot, through the seed helper) or a counter kept in the world record. Nothing reads "where it is" out of an ID; that comes only from the record of what holds it. This covers places, caches, creatures worth remembering, structures, containers, devices, marks and discoveries. Maps that persist are keyed by ID. Runtime caches keyed by reference are rebuilt from IDs.
- **One seed helper:** `Seed(worldKey, siteId, purpose, …)`. Every persistent roll goes through it. *(Fixes structure A-5.1, the same loot in every copy of a layout.)*
- **The same seed always builds the same world,** on every run and every machine. Storage keeps only the seed and the changes, so a world that rebuilds differently puts its changes on the wrong things. No generation step may depend on run order, time or threads. The fingerprint check (build twice, compare) runs in the full gate, in batches when the owner asks. *(Today city planning differs between runs on some seeds: root-fix task T1.5.)*
- **Change record per world:**
  - Terrain edits per chunk; for a rock field, one record keyed by rock ID, written only for rocks that were touched.
  - Felled plants, mined deposits, deaths, untracked departures (so a rebuilt world doesn't place a departed ship again), place memory (doors, damage, loot taken), salvage progress, standing changes, things set down.
  - It's what a save writes (DESIGN.md 747: edit lists on top of the seed).
- **Time passing: one catch-up path.** One game-owned galaxy clock. A frozen world doesn't tick (owner). Every simulated thing stamps its last tick on the galaxy clock. Whenever it ticks again (thawed inside the grace, rebuilt from its record, a slow tick), it catches up over the elapsed time once its state is complete, meaning after its folder is applied (section 4b). Catch-up advances in segments ordered by events (fuel running out, a field going down, sunrise and sunset), outermost first, where each step catches up a linked set together: every volume joined to another by an opening (air equalises both ways) steps as one, so an inner volume venting into its parent changes the parent's air too (a world's own air is a reservoir no room changes: its make-up and pressure are its spec, and its temperature is a function of its spec, the position (biome, altitude, depth) and the galaxy clock, with the large-scale weather (itself a function of seed and clock) feeding it, read at the volume's own location by the live tick and the catch-up alike); a volume with no open link steps against its parent's path over the gap. Frozen, grace and rebuilt are then one path (a paused cabin's state never stops, section 2b), on every record, claimed or not (root-fix-tasks.md T3.2):
  - the sun's and moons' places and running timers;
  - **a room's air, held by its structure, not the suit,** advanced together with that structure's power and fuel timers, segment by segment, so a generator that ran dry while away is accounted for. Today Suit.cs:69-71 and 255 keep rooms' air and an air clock per suit;
  - large-scale weather (fronts, storm cells) is never caught up: it is a pure function of seed and galaxy clock (section 8), so it is simply read at the new time.

  Regrowth, decay and resource meteorites below about 10% deposits (DESIGN.md 706) are feature F9 on that path, and touch only records with no claim (DESIGN.md 1592). Rolls use `Seed(worldKey, …, elapsed bucket)`, so a reload gives the same result.

## 4b. Storage
The foundation is designed and proven already. GalHack builds on it and does not invent a new one:
- **The design:** DESIGN.md "Persistence: nothing ever disappears".
- **The proof:** `prototypes/saves`. It keeps one small record per thing, each with a checksum, and commits with shadow paging (one atomic rename). A crash leaves the old save or the new one, never a mix. Every load is audited against a manifest of counts, backups roll, and versions migrate.
- **Already in the slice:** `ZoneLedger` uses this core today for crossings.
- **Not a database:** the owner considered one and kept this record store.

**What is stored, and what isn't.**
- **Stored:** the seed and the differences from it: what play changed, and everything claimed.
- **Not stored:** anything the generator makes again from the seed, runtime caches, physics IDs.

So an untouched world costs nothing on disk.

**Layout (proposed)**
```
saves/<game>/
  manifest              last commit, counts of records, items, blocks and claimed structures
  game                  seed, galaxy clock, mode and settings, list of sleepers
  faction               star charts, standing, an index of claimed things by ID
  sleepers/<id>         vitals, pack, progress and tech, respawn choices (pod IDs) and home flag
                        (with when it was set); non-physical state only
  worlds/<world key>/
    world               last visited (galaxy-clock time), world-level facts
    terrain/<chunk>     edit lists for that chunk
    rocks               a field's touched rocks, by rock ID
    places/<site id>    place memory
    life                felled plants, mined deposits, remembered creatures, deaths
    things/<id>         structures, containers, bags, devices, bikes, replicators, respawn points,
                        offline sleepers' bodies; each held record sits inside its holder's record
```
- **Writing:**
  - The host is the only writer, and clients are sent the differences (section 9b).
  - A world writes its dirty records in pieces while it runs, and its last ones before it is freed.
  - Timed autosave and rolling backups run as in the saves prototype.
- **Loading a world:** generate it from the seed, apply its folder, and check that every recorded thing came back. Only then does each thing's first tick catch it up over the elapsed time (section 4).
- **One choice is left until it's built:** a file per chunk, or chunks packed per region. The record format is the same either way.

## 4c. Crossings, parking and freeing never lose a thing
These are the paths the new model adds. Item loss is a release blocker (DESIGN.md 1587), and today's ledger isn't safe for them:
- `Refresh` deletes every record not in `Holders()` unless its zone counts as out of play, and only star zones count (ZoneLedger.cs:127-137, Fold.cs:446).
- It handles one crossing at a time (ZoneLedger.cs:194-196).

The rules:
- **A `Move` happens at once; saving it is separate.** `Move(from, to)` changes the holder in memory at once:
  1. audit it for loss or duplication, in memory, before the holder changes;
  2. `Detach(from)`;
  3. `Attach(to)`;
  4. mark the thing's record dirty, with its new holder.

  If `Attach` fails, the thing is put back in `from` and the failure is reported loudly. A sleeper stepping through a hatch is never kept waiting behind another world's record write.
- **One commit queue, for durability only.** Dirty records are flushed by one queue on a worker as shadow-paged snapshots, one at a time; parks, frees and every sleeper's crossings feed it, and no two snapshots overlap. "One atomic write per crossing" (DESIGN.md 1726) applies to the snapshot, not to the timing of each handover: a snapshot holds whole moves, so a crash leaves a thing on one side or the other, never both and never nowhere.
- **Gone only when destroyed.** A record is removed only when its holder reports it destroyed or departed as untracked traffic (section 2c rule 1): a body emptied, a block taken apart, or a death bag that vanishes when its last item is taken (`Lootables.Tick`, owner 17 Nov). A holder that is merely missing, because its world is parked, freed or loading, is never "gone".
- **Every sleeper is a holder, by ID.** Today `Holders()` yields one constant sleeper record (Spaceflight.cs:684-687).
- **The conservation audit is inside `Move`.** It runs in memory, before the holder changes. A move that would lose or duplicate an item is refused, so it never happens; nothing is rolled back later, and it is never only printed (today `Ledger.Audit` prints, Spaceflight.cs:677, Jump.cs:251).
- **A failed restore stays as its own unchanged record** inside the snapshot, and never blocks the commit queue.
- **A claimed record whose world won't load** goes to the structure holding the home pod, on a world that loads, most recently flagged by any sleeper of its claiming faction (each flag records when it was set). With no home pod, it goes to the structure holding that faction's newest start pod on a world that loads. Every physical thing (a body, a bike, a bag, a corpse, a vessel) is placed whole beside that structure, in its world, by the placement query, so nothing overlaps; only item stacks go into its storage, with any overflow spilled into a bag beside it. A thing claimed by a sleeper resolves to that sleeper's faction. Candidate worlds are tried in that order through the world manager's ordinary load, as background work within T0.4's world-make budget, never on the commit queue, and a world that fails is skipped. With neither, it stays as its own unchanged record until one exists. Unclaimed records stay as their own unchanged records. Nothing disappears, and nothing is keyed on core mode (DESIGN.md 1726).
- **The test:** crash at every step of a park, a free, and two crossings at once; reload; every count matches.

## 5. Joining and leaving a world
```
handle = Attach(world)   every registration with the world's physics, weather, tracking, lists and events
Detach(handle)           disposes exactly those
Move(from, to)           audits, then changes the holder in memory at once (section 4c); the commit queue saves it later
```
- `Town.Open`/`Close` (Town.cs:428-452) is the nearest existing model. It isn't exact: `Close` finds what to unsubscribe from by reading `_places.Zone.Wildlife` again, rather than through a handle.
- Player-claimed systems that act in a world (suit, tools, arms, the doors' animator) attach to their sleeper's world, through the sleeper's `Move`.
- **No other `+=` on a world is allowed.** This fixes the vessel weather leak (structure C-B1) and the shots' frame shift (C-B2).

## 6. One path per job
| Job | The one path (proposed) | It replaces |
|---|---|---|
| Queries | `WorldQuery` per world, on that world's own physics space (rule 2), with named masks (Sight, ShotStop, Cover, Use); the look, the cabin and the ignore list handled once. **Across a cabin's line:** wherever a ray's segment overlaps a structure's extent, the span is also tested in its cabin in the structure's frame, both ways, to any depth; the nearest hit wins. Events and AI targets follow the same chain (section 2) | About 29 direct `GetWorld3D().DirectSpaceState` calls, ArmsHost's own `RayCast3D` node (ArmsHost.cs:50, 68), separate AI sight masks, along-the-look tests, the E-prompt order (B-R7) |
| Harm | `Harm` event (amount, type, point, direction, radius, `Source`, tags) plus one spatial query; each target kind has an adapter with its own armour, resistance and HP; one falloff, one health unit. `Source` is any thing's ID (a sleeper, a person, a device such as a turret, a loose item such as a chain-exploding drum, or the world); a source's claim is its own (a device's is its structure's core claim, a loose item's its own claim if any, the world's none), and is compared with the target's once, here, under the friendly-fire setting (off by default, DESIGN.md 1514), with self-harm as DESIGN.md 659 states; XP only when the source is a sleeper: a gunner's or pilot's shot has that sleeper as `Source`, and turret AI kills give none (DESIGN.md 613). Weather hits and exposure (suffocation, cold, heat, radiation) are Harm sources, replacing `Suit.Hit`'s own damage kind; the adapter carries a "doesn't breathe" flag | Three blast copies, two ram copies, two people sims' damage, two health units (B-R1); the per-target damage copies in `ArmsHost.World.cs`, `PoiPlaces.Damage.cs` and `SurfaceZone.Felling.cs` (`WearPlant`) |
| Take-apart | Salvage is harm by the tool class on a thing with HP and a bill; one yield formula, with the claim check and the yield rule by tool class (below) inside it | Seven yield formulas, `SleeperTool.CutPlant`, and orbit's hand salvage (B-R2, offworld #26) |
| Built things | One block-world interface for `Structure` and `Place`: cells, HP, doors, rooms, collapse, damage look; doors, caches and collapse written once against it. It carries a read-only surface query that runs on a worker. Wear stays paint, apart from the HP damage look | Three forms of built thing, three door systems, two collapse rules (B-R3) |
| Shelter and air | `Exposure(point)` on the world: sky open, roof, depth, and the innermost air volume at the point. Air volumes work like cabin worlds: each sealed room owns its air, held by its structure or place; volumes nest, each reading its parent and then the world; an opening is any boundary face that isn't airtight now, read from the block world's seal report (a breach, an open door with no holding field, a failed field), and links a volume to its parent; door and bay force fields hold the air (DESIGN.md 1026). Powered Life Support (the existing block, drawing from the capacitors) eases a sealed room to full oxygen and 20 °C; unpowered, the room holds a while, then drifts to its parent's air. Area sources such as the climate pod warm a radius and aren't volumes. One "what am I inside" lookup (innermost volume and structure, then the parent) serves air and gravity | Nine shelter tests, the bunker special case (B-R4, C-E) |
| Ground and gravity | A `Ground` service per diggable body (`Top`, `Natural`). Gravity follows cabin-world logic: the innermost working core gives a fixed 1 g, else its parent structure, else the world (its own: standard g × its scale; orbit 0 g), read through the same "what am I inside" lookup | Five ground lookups; `ArmsHost.SolidHit` (ArmsHost.cs around 559-638), whose height-map fallback is `Streamer.CollidesAt` plus `TerrainStore.Raycast`; gravity constants per system (B-R5) |
| Vehicles and seats | The bike is a small hover body in the shared physics; riding is one seated state | The bike's own integrator, the `Seated`/`OnBike` split (B-R6) |
| Events | `WorldEvent` (kind, point, loudness, material, `Source`); audio, AI hearing, visor cues and effects subscribe | Four hand-made calls per event, four voice pools (B-R8); `WildlifePatch.Noise` and `Town.Gunfire` from the NPC reactions work, turret gunfire included |
| Placement | One placement query, used by every spawn, login, restore and fallback. It takes a holder, a point to be near and optionally a support, and returns the nearest spot in the holder's frame clear of every shape, on that support if free, else the nearest free spot under the same holder. It reads the diggable body's `Ground` service (`Top` and voxels) and structure shapes directly, not streamed collision, so it works in a world with no interest point (T2.3) | Ad hoc spawn offsets and drop spots per caller |
| Markers | `Markers(world, viewer)`, built from faction records (marks, discoveries, claimed things, respawn points) plus the viewer's own live scan pings; only transient scan results are filtered per viewer (DESIGN.md 621, 215). Places not yet discovered show only through a live scan, within its range and for its time (owner, 8 and 17 Nov). The visor and maps only filter and draw | Three marker lists (B-R9), `Visor.Markers`' `Game.Bunker` and `Zone == Surface` checks (Visor.cs:415) |
| Entry points | The shared path is the only way in (`Planet.Felled` private to `Fell`; one inventory `Receive(bill, at, from)`) | Callers going round `Fell`, `Add`, `Spill` (B-R10) |
| Wreck | No state of its own: a structure's claim is its core's claim, so with no core there is no claim, and "wreck" is just "no core" (DESIGN.md 964, 911, 1321). Placing a core claims; destroying or removing it unclaims; a severed piece has no core, so no claim. No field is set by hand | Four definitions (C-F); the unsubscribed `CoreDestroyed` (PoiPlaces.Interact.cs:327-335) |

**The owner's damage rules (17 Nov) that Harm and Take-apart must keep** (playtest list, Combat, "SHOTS DAMAGE EVERYTHING"):
- Any weapon, from any source, damages any block, place piece, door, piece of dressing, the ground and trees.
- Only the Sleeper tool gives materials, for now. Once introduced, the chainsaw and harvester blades give materials from trees, animals and people. Drills give ore only, and nothing from people, animals or trees they kill or from what those carry (owner, 4 Dec). In GATHER mode the Sleeper tool wears blocks at 5 HP/s.
- Each tool blast that hurts a person, animal or Husk gives +1 biomass.
- Gathering a corpse gives 1 bio. Its loot goes to the inventory, and the overflow to a sack.
- A destroyed corpse spills one bag. Loot stays on corpses.
- Trees, plants and boulders have HP, worn by the same path.

## 7. Facts, not names
- **Item use:** an item's use and hand kind come from its data, not from its ID (`"hover-bike"`, `"scanner"`, `"meat"`).
- **Harm type:** a weather harm type is a field, not a display label.
- **Role:** a person's role is one field (the `Role` string and `Job` enum become one).
- **Sites:** place families, world layers and space-site kinds carry tags, and code reads the tags.
- **Space:** "in space" questions become questions about the place: air here, ground or a diggable body in reach, gravity, life present.

## 8. Every world has every system
From [silent-failure-audit.md](silent-failure-audit.md).

**What that audit found:**
- About 224 null-conditional calls on systems: about 95 legitimately optional, about 105 hiding a system that should exist, about 25 unsure.
- 14 early returns on missing state, 17 catches and 13 events never subscribed.
- Worst: `Zone?.Planet == null` returns silence everything in orbit, because an orbit zone never has a `Planet`. That covers ArmsHost.cs:110 (no shots), BlockDoors:166, ForceFields:62, SkyLight:91, PoiPlaces:127/144, RuinLoot:36, Underworld:57, PlaceFauna:599 and Hulks:61.

**The rule:**
- **Every world has the same set of systems, made in one place.** "Nothing here" is the same class holding empty data from the generator, plus a named fact (`HasAir`, `HasLife`, `HasWater`). A world's weather comes from its facts (air, star activity, fields), never its layer, so orbit holds what its facts give, which is none today; its wildlife holds whatever lives there. Never a stub class: that is how the empty stand-in wildlife in orbit (structure C-G1) went silent.
- **Large-scale weather is a function, not a sim.** Fronts and storm cells are a pure function of seed and galaxy clock, like the timetable, so a viewer in orbit and a world's catch-up read the same storms. Only hazards near an interest point are simulated. Space weather (ion storms, magnetar storms) is feature F14.
- **"Not ready" is never seen.** A world attaches only once every system is `Ready` (rule 10), so no caller checks or waits.
- **A missing system throws** (tests and debug), so broken wiring shows the first time it runs. In release, the host stops and offers a backup, as it does on a failed load audit (DESIGN.md 1595). There is no half-working mode.
- **No swallowed errors.** A failure that would drop a thing keeps it as its own unchanged record and reports loudly; it never blocks the commit queue (section 4c). Fold.cs:473 drops a structure that won't restore, with only a console line.
- **Every event has a subscriber or is deleted.** The XP line, `Progress.Earned` to `Visor.Xp`, is never joined.

## 9. Tests
From [test-coverage-audit.md](test-coverage-audit.md).

**What that audit found:** the tests prove travel, not that systems work after it.
- Of the 26 off-world findings, three are partly covered.
- Travel tests calm the starter's weather and freeze its wildlife first (MoonTest.cs:101-103).
- Two tests assert bugs (SleeperToolTest.cs:286-297, ClimateTest.cs:466).
- About 30 checks pass silently, `Check` is copied into 81 files, and the gate never passes `--airless`.

**The rule:**
- **One shared harness, `Harness`, beside Driver.cs.**
  - `WorldChoice` takes a start `WorldKey`, so a test can start on the starter, a moon, a vacuum world, orbit or another star.
  - It gives `Arrive(body)`, `AddSleeper(world)`, `SaveAndReload()`, and a probe that checks every system of a world is present, `Ready` and attached (section 8).
- **Each rule in section 1 has a check that fails when it's broken,** run off the starter. Every audit finding gets its check before its fix lands.
- **Tests that span several worlds:**
  - two sleepers on two worlds at once;
  - a crossing while another world parks;
  - section 4c's crash points;
  - a 4-world soak against section 2b's budget.
- **Tests don't quiet the world to pass.** Calming weather or freezing wildlife is only for a check about something else, and never across a crossing.
  - The one allowed quieting is frame measurement. PopRoute `--check=1` freezes wildlife for a stable baseline.
  - Every test-build frame check also runs once `--live`, and off the starter.
- **No silent pass.** A check that finds nothing to test rolls again, up to a set number of tries, then fails and prints the seeds. Tests always quit themselves.
- **One `Check`** in the shared testing code. Tests that assert a bug are rewritten to assert the rule.
- **Seeds stay random every run.** At most 4 Godot runs machine-wide, through the queue scripts. Each multi-world test counts as one run.

## 9b. Host and clients
Co-op is host-authoritative (DESIGN.md 1532, 1550, 1581). `prototypes/coop` is deleted (owner, 2 Dec: "Delete coop too"). It can still be read in the archive tag archive/prototypes-2026-11 if needed.

| What | Simulated where | Sent how |
|---|---|---|
| Worlds: physics, AI, weather, wildlife, places, survival | The host, every world in play | A client gets and loads everything under its sleeper's outermost world (every cabin in it, its own and others'), plus every destination that world holds as an interest point. Every networked object carries its `WorldKey`, and the per-key send filter checks it against that set, not against one world. |
| A sleeper's own movement and the shots they fire | The client, trusted (inputs named in one list) | To the host, which checks and applies them |
| A sleeper whose client's input has stalled (lag, a long tunnel, a dropped packet) | The host: no input, so the body keeps to its support, or drifts in 0 g, under the ordinary rules, until input resumes | Its state, as any body's |
| Positions aboard a ship | The host | Relative to the ship (DESIGN.md 1088) |
| Structures: ships, bases, wrecks (owner, 23 Dec: "I know dude, but this has to run over multiplayer! This sort of bloat is unacceptable"; the way is Planning's reading) | The host | Once, in the same compact form saves use (T3.3b; about 1 byte a block), then only each change. One a client can make from the seed is sent as its changes alone, if T3.3b's check of that holds. Never as blueprint text |
| Saves | The host only | Never sent |
| View (rule 12) | Each client, for its drawn world | Not sent |

## 10. Merge review checklist
Reject a change that:
- adds a second `World` field, or stores a world or world system anywhere but the thing's one `World` field;
- uses `Game.Surface`, "home" or "first orbit" outside the world manager;
- reads `Game.Zone` in simulation code (it is the local view's world only);
- reads `Game.Survivor` in simulation code (use the sleeper acted for);
- adds a `+=` on a world outside `Attach`;
- adds a static holding per-world state;
- writes engine-wide state (global shader values, environment, `AudioServer`) outside the drawn world's view;
- casts a ray or query outside that world's `WorldQuery`;
- holds a reference to a thing in another world rather than its ID;
- starts a worker job without a world generation check;
- writes a second implementation of a job in section 6, or merges a replacement without deleting the old;
- compares an ID or name string to decide behaviour, or parses a world key or ID from a string;
- makes a seed or stored position without its holder's key, or reads where a thing is out of its ID;
- makes world generation depend on run order, time or threads (the fingerprint check fails);
- uses `?.` on a system;
- removes a ledger record without its holder reporting it destroyed or departed;
- patches one case of a rule instead of fixing the rule;
- swallows an exception, or drops a record with only a log;
- moves vertices from `CAMERA_POSITION_WORLD` in a shadow-casting shader;
- lands a fix without its failing check, written first, off the starter;
- sets simulation size (such as the spawn distance) from a client's display settings;
- is frame-sensitive and hasn't passed the frame check both quiet and live.

## 11. Owner decisions, 25 Nov
1. **Worlds with no one on them stay frozen.** Nothing ticks in the background. What should have moved on is worked out from the clock when anything in it ticks again (section 4).
2. **NPC travel is light, and later.** NPC traffic isn't tracked between worlds, systems or stars. It is placed by rule when a world is made. NPC ships cross by section 2c rule 1's one rule: a climb or descent between two worlds both in play is an ordinary move, and anything else leaves as untracked traffic unless they carry anything of ours (a refinement for boarding, accepted by the owner on 29 Nov). An NPC vessel is never itself an interest point.
3. **Co-op players can be any distance apart,** systems apart included, and it must not matter. The world model has no shared frame, focus or "system you are in". The host's cost is set by how many worlds are occupied (section 2b), not by distance.
4. **Each sleeper has their own numbered cryopod and locker,** four in all, so co-op is up to four sleepers. Each pod is its sleeper's wake point, and its ID is the start pod among the respawn choices in that sleeper's record (section 3). Each locker is a Sleepers-faction container labelled with its sleeper. Today only one pod is alive and only `Pods[0]` is a locker (structure A-6.3).

5. **A frozen world stays loaded for about 2 minutes at the longest before it is freed, sooner when memory runs short,** so hopping between surface and orbit doesn't regenerate it. It is frozen the whole time and nothing ticks. DESIGN.md "Zones under the hood" is reworded to match.

6. **Air and gravity follow cabin-world logic.** Inside a functioning ship or base you breathe its rooms' air and stand at its core's 1 g, whatever the world outside. Bases have cabins like ships, and who is in one follows DESIGN.md's child rule, never the core's mode (owner, 26 Nov). Gravity covers the structure's inside-set (section 2: its enclosed cells, walled courtyards and decks' columns, capped at its top), so someone on a base's dirt floor or open deck stands at its 1 g. Gravity follows the structure, air follows its sealed rooms: blow a base's roof off and its air vents, but you stay at 1 g while the core runs. Life support regulates oxygen and temperature in every enclosed space. Sealed volumes nest and are linked by openings; a core that's off hands gravity to its parent. Orbit is 0 g, and loose things drift there.

7. **Respawn points are cryopods we build on our structures:** one block, the start bunker's pod reused (1 × 3 × 1 cells); standing in it also heals you gradually (owner, 15 Dec). The healing booth is its own block, healing at once on use (root-fix-tasks.md F8).
8. **Up to 4 occupied worlds on a player host;** cabins (ships' and bases') and destinations being prepared run on top of those 4.
9. **No engine work for several worlds (30 Nov):** our own C# physics moves to workers, and undrawn worlds get no view nodes (section 2b).
10. **Orbit zones are 64 km in radius (owner, 2 Dec; 32 km on 30 Nov):** a moon within about 58 km stays in its planet's orbit world and is flown to; any farther moon is its own orbit world, reached only by warp, and flight holds at the orbit world's edge (owner, 7 Dec: far moons warp-only; the flown crossing between orbit worlds is dropped) (section 2b).

## 12. Order of work
The jobs, in build order, with what each closes, its proof and its size, are in [root-fix-tasks.md](root-fix-tasks.md) (approved 26 Nov). That list is the order of record; this is its outline. Every task sits below everything it needs, so where this outline and the list differ, the list wins.

Each step is a root fix, merged green with its checks. A replacement merges only with the deletion of what it replaces. No step leaves the game broken.
0. **The proof first (Tier 0):** repo tools (the test queue, the quiet frame check, the owner's settings file), then one scripted merge gate with its known-failure list and a frame check against the baseline, then the harness (`WorldChoice`, `Harness` with `Arrive`, `AddSleeper` and `SaveAndReload`, the world probe) beside the multi-world prototype (T0.4, the decision gate for step 2's world model). Each later task writes its own findings' failing checks first.
1. **Small root fixes (Tier 1):** a per-world build context in place of the statics (S3); `Attach`/`Detach` with handles (S4); one settings object and rules per world (S5), with the core's 1 g a constant and a world's gravity from its own scale; every world has every system, with one oxygen figure; the same seed builds the same world; the Skiff's stalled climb; z-fighting kept out by one rule at every mesh builder, with a failing check.
2. **The world model (Tier 2),** in slices:
   - the galaxy from the game seed, with one star model;
   - each world its own Godot world and `WorldQuery` (rule 2), after the prototype;
   - the sleeper list, the four cryopods, claims as a field, and world things and room air out of the suit;
   - the world manager, interest points, freezing, one galaxy clock and the multi-world budget;
   - the places stack per world, then player systems reading `thing.World`;
   - `WorldKey` everywhere and the ledger for many crossings (section 4c's commit queue), both listed here because the jumps' proofs cross two sleepers at once;
   - simulation and view apart, and cabins (a freed cabin's things kept in the ship's record);
   - jumps per vessel and the transit world.
3. **References and records (Tier 3):** references across worlds as IDs and the change record per world with the clock catch-up. Then `ParkHome` goes and the start system is freed like any other, to its record in memory.
4. **One path per job (Tier 4, beside Tier 3):** harm, then the block world and salvage, then shelter and air (air volumes and the one "what am I inside" lookup), then ground, gravity and vehicles (which reads that lookup), then events, sound and markers, then shared entry points.
5. **Facts, not names (Tier 5).**
6. **Saving (owner, 1 Dec, on the loop's path):** crash safety and the saved game (the game, faction and sleeper records, and loading).
7. **The journey, end to end (Tier 6).**
8. **After the core (owner, 26 Nov):** the climb and descent between surface and orbit.

New behaviour found in the reviews is listed apart in root-fix-tasks.md as features (F1 to F49), built on the core in five bands by what each adds to the game loop (owner, 1 Dec).
