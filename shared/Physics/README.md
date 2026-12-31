# Shared physics module

`shared/Physics` (namespace `GalHack.Physics`) is the one physics module every GalHack system builds on. It unifies what the ship-handling, weather, terrain-digging, building and walkable-ship prototypes each invented: one set of units, one collision-layer table, one force path, one damage formula, one set of contact events, craters that really edit the terrain, structures as bodies, riding moving hulls, and stuck-safety for everything.

`prototypes/physics-sandbox` proves it all together; read its tests for worked examples of every rule here.

## Layout

| Folder | What | Depends on |
| --- | --- | --- |
| `Core/` | The rules: bodies, forces, contacts, damage, craters, severing, riding, stuck-safety, hover engines and landing gear | Plain C# and `System.Numerics` only. No Godot types. |
| `Engine/` | Thin Godot adapters: the node that steps the world, bindings from bodies to nodes, each world's queries (`WorldQuery`), per-chunk structure shapes, worlds of their own and cabin worlds | Godot 4.7 |
| `physics.json` | Every number the module uses, with a comment per section | |

Core never calls into a game system. What a game knows (its flight model, its terrain, its weather, its health) reaches the module through small interfaces; the integration prototype's `src/Bridges` shows one of each.

## Adopting it

1. Compile it in (never copy it). In the prototype's `.csproj`:
   ```xml
   <ItemGroup>
     <Compile Include="..\..\shared\Physics\**\*.cs" />
   </ItemGroup>
   ```
2. Make the world and its host node, at physics priority -10 (before anything reads a transform):
   ```csharp
   var rules = PhysicsRules.FromJson(File.ReadAllText(".../shared/Physics/physics.json"));
   var world = new PhysicsWorld(rules);
   world.Zone.Strength = 9.8f;            // this zone's gravity
   world.Zone.Ceiling = 600f;             // no weight above the atmosphere (the handling model's switch)
   world.Terrain = myTerrainEditor;       // ITerrainEditor: craters go through the terrain's own edit API
   world.StuckFields.Add(myTerrainField); // IStuckField: what bodies must be kept out of
   world.ForceProviders.Add(myWeather);   // IForceProvider: wind, tornadoes, anything that pushes
   AddChild(new PhysicsHost(world));
   ```
3. Register each body once, with its mass and drag area, and bind it to its node:
   ```csharp
   Body crate = world.Register(new BodySpec { Kind = BodyKind.Crate, Motion = Motion.Free,
       Mass = 60f, DragArea = 0.75f, Shape = StuckShape.Box(0.8f), Position = at });
   host.Bind(crate, new FreeBinding(rigidBody, crate));
   ```
   Vessels get a `VesselController` (with your `IFlightRules`) on a `HullBinding`; players and creatures a `WalkController` on a `CharacterBinding`; crates and wrecks a `FreeBinding`.
4. Push things only with `world.AddForce(body, force, kind)` and `AddImpulse`/`AddImpulseAt`. Listen to `Impact`, `Landed`, `LiftedOff`, `Cratered`, `Severed`, `Rescued`.

## Conventions

- **Units:** metres, kilograms, seconds, newtons, always. Radians in code, degrees only in data and on screens. Cores that keep tonnes and kN (the handling model, the building catalogue) convert at the bridge with `Units`; the ratio is the same, so thrust / mass reads as m/s² in both.
- **Axes:** +Y up, −Z forward, +X right (Godot's). A body's angular velocity is in the same frame as its velocity. Quaternion products are Hamilton products: `MathX.ThenWorld` turns about world axes, `MathX.ThenLocal` about the body's own.
- **Collision layers** (`Layers`), reconciled from the prototypes:

  | Bit | Layer | Was |
  | --- | --- | --- |
  | 1 | `World`: terrain, rocks, POIs | World / Terrain = 1 everywhere |
  | 2 | `Hull`: one body per structure (vessels, bases, wrecks) | ShipHull / Structure = 2 everywhere |
  | 4 | `Interior`: only ever inside a cabin world (its own physics space) | walkable-ship's Interior = 4 |
  | 8 | `Water`: water surfaces, seen only by hover probes (the water itself is a volume, below) | ship-handling's Water was 4 |
  | 16 | `Player` | terrain-digging's Player was 4 |
  | 32 | `Props`: crates, creatures, loose cargo | terrain-digging's Props was 8 |
  | 64 | `Flora`: a planet's trunks and boulders (apart from `World`, so ground probes see only the ground) | new |
  | 128 | `Canopy`: tree crowns, a body of their own (owner, 2 Dec): met by whatever meets flora, stopping shots, seen through | new |
  | 512, 1024 | `Screens` (in-world screens' glass), `Scenery` (a place's aim-only pieces) | the diegetic UI's and the slice's own |

  Look-target layers (bits 24 to 27: `Usable`, `Creatures`, `People`, `Plants`) are no body's: things met along a look with no collider, answered by each world's own systems through its `WorldQuery`.

  Masks: `VesselMask` (World, Hull, Flora, Canopy: players and props get out of a hull's way, so a crate on the deck never stops a lift-off), `WreckMask`, `PlayerMask`, `PropMask`, `ProbeMask` (World, Hull, Water: hover engines ride water), `GearMask` (World, Hull, Flora, Canopy: legs stand on solid things only, and on a tree only if it takes the craft's weight), `CabinMask`.
- **Queries** (`Engine/WorldQuery.cs`): every ray and shape query of a world goes through its one `WorldQuery`, held by its `OwnWorld` (`WorldQuery.Of(node)`), on a named `Mask` (Sight, ShotStop, Cover, Use, Solid, Work, Hulls, Bodies, Plants, Screens, Cabin, Ground, Rest, Trees, Site, or a body's own); no caller builds a bitmask. Its look takes the nearest thing along a line, a collider or a look target; from aboard, the structure's cabin answers for it; an aimed mask passes the world's ignore list. The core's `IWorldQuery` is answered through it (`GodotQuery`).
- **Gravity:** one `ZoneGravity` per zone (uniform, nothing above the atmosphere ceiling) and one `CoreGravity` per structure core: on by default, toggleable, costs no power, and pulls toward the structure's own floor on bodies in its cabin world. With the core off, the zone's gravity reaches into the cabin, turned into the structure's frame (none in space). Riders out on the hull feel exactly the same gravity as inside (see riding).

## One tick

`PhysicsHost.Step` runs the world in a fixed order, bodies always in registration order, so the same inputs give bit-identical trajectories:

1. `BeginTick`; free bodies sync from the engine (and report impacts: velocity changes their forces don't explain, along the contact normal).
2. `ApplyForces`: each body's own drive (thrust, walking), then gravity from its zone or core and the water's buoyancy and drag (each body's `Water` state is updated here, before anything reacts to it), then the force providers (weather), then reactors (legs gripping against the wind, swimmers' strokes, a landed ship knocked loose by a tornado).
3. `Integrate`: kinematic bodies get `v += ΣF/m·dt + ΣJ/m`.
4. Kinematic bodies move with collisions: hulls first, then creatures, then characters (what holds a body has already moved). Contacts go to `ResolveContacts`. Each one that moved is then asked whose it is (`Belongs`, "Nesting" below).
5. `EndTick`: controllers react (landing), queued craters are cut, the stuck guard checks every body.
6. Free bodies get their summed force and impulse handed to the engine, which integrates them in its own step right after (its gravity and damping are off, so acceleration is still exactly force / mass). `FinishTick` clears the sums; anything added between ticks lands in the next one.

## The rules

**Bodies.** `BodyKind` is Vessel, Wreck, Crate, Player or Creature; the rules are the same for all of them. `Motion.Kinematic` bodies are integrated by the core and swept by a mover (vessels fly by the handling model; characters walk); `Motion.Free` bodies are rigid bodies the engine tumbles and stacks, fed by the same force sums; `Motion.Fixed` bodies are never moved by anything: no gravity, wind or rescue. A base is a vessel that is fixed: in the world a hit on it is a hit on the planet (infinite mass), in another structure a hit on that one.

**Wind and shelter.** Wind pushes players, creatures, crates, wrecks and hover, small and capital vessels alike, by ½ρ·CdA·|w|·w, so acceleration goes as 1/mass: a 200 t capital ship is pushed like any vessel, just less. Who is sheltered from weather is one rule, `PhysicsWorld.IsSheltered`, in the one force path: `AddForce` and `AddImpulse` drop any `ForceKind.Weather` push on a sheltered body, whichever provider sends it, and providers may ask first to skip the work. Sheltered are a base (structures in base mode never move in wind), a vessel clamped to another structure (landed, or held by its gear or its docking clamps with nobody flying it), and whatever has a structure's roof over it.

**Nesting: whose child a body is.** One test for every body (`PhysicsWorld.Belongs`), each time it has moved: held up by something, it is that structure's child, or the child of whatever holds what it stands on; held up by nothing (jumping, flying, adrift), it is the child of the innermost structure its middle is in (`IStuckField.Holds`), or nobody's. A loose piece that nothing bears up is never a tumbling wreck's, though: among that one's blocks it falls its own way, and only the blocks themselves stop it. (A piece of no more than `HullCopies.Few` shapes isn't asked what bears it up near a structure that doesn't hold it, so a small one lies in a tumbling wreck, or on it, by the engine alone.) So a craft lands on a base, a carrier or another craft and is its child, and a craft that hovers in a carrier's bay is too. Any structure holds any body, to any depth, but never one it is in itself, and one the engine tumbles holds no structure as heavy as itself (`CanHold`). `Riding.Move` is the one that carries it out: world place, turn, velocity and spin are kept to the bit, and the binding takes the body into the space inside its new holder. A child's place (`InParent...`) is in its holder's axes, so it rides exactly, turning included, with nothing done for it each tick; its place in the world (`World...`) walks up the chain. A holder carries the mass of everything in it, chains included (`Body.Carried`), which the handling model counts toward its thrust. `Body.DockedTo` is the holder of a craft that is clamped to it. Landing on a moving deck counts its speed against the deck's, not the ground's.

**A structure in more than one space.** A child lives in its holder's space and never in the one outside, so what is in the one meets what is in the other by a second body with the same shapes (`HullCopies`): one in the cabin of a structure close beside it, and one outside, and in each space further out, for a child that is about to leave, has somebody at its controls, or has something loose lying by it or anything fixed out there (its holder's bounds are no wall: the ground comes up inside them, and under a piece that lies on a piece that lies on a third), and, where what two structures side by side hold comes to each other, one of the younger's child in the older's cabin. A structure's move is swept by those that go past something as it moves, so what stands out over a carrier's edge stops the carrier. A copy is made 256 shapes a tick when the craft will reach the other structure within a second or somebody sits down at its controls, and goes after 5 s with no need of it; crossing over only takes it up, so no shape changes space on that tick. An edit, a door and the weight reach all of a structure's bodies by the one list (`StructureShapes`).

**Damage.** One formula, `Impacts.Damage`: mass (t) × (closing speed − safe speed)² × 0.001, zero at or below the safe speed, never capped and never scaled down. The safe speed is 8 m/s for everything but players, who land on their legs: `contacts.playerSafeSpeed`, 15.5 m/s, so small hops, jetpack landings and drops up to about 12 m never hurt. Ramming uses the reduced mass and both sides take it (each with its own safe speed). Bodies differ only in that and in toughness, `Integrity` per tonne (hull 4, crate 4, player 0.6). For a 100 kg player, in free fall: 20 m costs 3% of their health, 30 m 13%, 50 m 42%, and about 80 m kills; air drag makes real falls a little gentler (a 30 m fall lands at about 22 m/s and costs 6%). A `DamageSink` can route damage into a game's own health; the only floor anywhere is the tornado fling's 15%, which the weather code passes to the player's health.

**Contacts.** Kinematic hulls slide and glance (restitution 0.2), lose 30% of their sliding speed on contacts that did damage, and count touching several terrain collision blocks in one move as one impact. Characters count a new contact's full closing speed, but a surface they were already touching only as far as the move stopped them (leaning on a steep slope is not a hit). Free bodies don't bounce, so their unexplained velocity change along the normal is their closing speed. Events below 2 m/s are dropped.

**What a loose body touches.** The engine tells a small one, each contact with how hard it pushed (four a step): crates, broken pieces, a craft's wreck whose box has no face over 100 m² (`contacts.toldUnder`). A bigger one is told only while some part of it goes faster than `contacts.safeSpeed`, or in the tick after a blow it was told of, *and* something other than the bare ground is in its way (`FreeBinding.Tell`): who it struck, and how hard, is then the engine's word, as for a small one. In its way is whatever stands in its box, grown by as far as it and the fastest other body go in a tick, of all it collides with but the `World` layer: hulls, bases and wrecks, its own broken pieces, crates, trunks and crowns, and whoever walks. What stands fixed on `World`, a place's blocks too, is the ground for a blow, and names nobody. The rest of the time it asks (`HullTouch`): what bears it up, whether a crash goes on, and where the ground struck it. The engine joins the contacts of one flat face into a few only where neither body is told of them, so a hulk of 45,000 blocks on its belly, told, had over 8,000 worked out one by one (24 ms a tick on a quiet machine, past the engine's room for them). Never set `MaxContactsReported` on a big body that lies. The asking goes down the hull's parts, those on the side it was pushed from first, to the face of each thing that pushes it that way the most squarely. All that stands fixed is one thing, the ground; after a blow a second face of it counts where it lies across from the first, the other side of a notch. A wall scraped on the way down has no part in the floor's blow (for a body that is told, `FreeBodyImpact` adds it up with the floor).

**What keeps a loose body awake.** Each force handed to the engine's body wakes it and starts the half second it must lie still over again. So one slower than 0.5 m/s isn't handed a push, or a change of its weight, that wouldn't wake a sleeper (under 0.01 m/s²): a breath of wind, a hair less weight higher up. Where nothing pulls on it, everything is handed on, the last of a weight that fades out too.

**Trees.** A tree is a mass, worked out from its own stem and height (`flora.density` × `flora.form` × cross-section × height), never a number per kind (`PhysicsWorld.ResolveContacts`, through the game's `IFloraField`). A craft of mass m (with all it carries) meeting one of mass M at v breaks it when the energy the two have going on as one, ½m(v·m/(m+M))², is `flora.breakEnergy` (100 J/kg) × M or more, less what is worn off it; pushing from rest counts as work over `flora.give`. It is felled for good at once, as harvesting fells it, and the craft goes on with what is left. One that stands is hit like the ground and keeps the wear. Both ways the hull takes `Impacts.Damage`, with the one safe speed: of the reduced mass of the two for one it breaks, of its own for one that stands. Each tree is met once a move, nearest first, whatever part of it is touched. Weight resting on a trunk breaks it over `flora.strength` (200 kPa) × its cross-section: a 227 t frigate anything thinner than 1.9 m, while a 20 t skiff rests on a 0.6 m one. The gear looks through a tree that the craft's weight or the way it is coming down breaks (`PhysicsWorld.Footing`), so gear and hull always agree; a craft woken off its landing by the world changing under it (a tree it stood on broken, the ground dug out) comes down again, its lift idle until a pilot asks for thrust, and one let go against what its hull came down on lands there; a hover craft with no gear can't stand on a crown, so its weight on one breaks it. Creatures and players never break trees; rock never gives way.

**Craters.** A ground hit faster than 25 m/s queues a crater of 2 × ∛(kinetic energy in MJ), capped at 6 m (terrain-digging's own crater cap, which also caps it at 900 cells) and skipped under 1 m. Craters are cut at the end of the tick, in order, through `ITerrainEditor.Crater`, which removes cells under the terrain's rules (only bedrock holds, right up to and under structures) and logs them; then everything nearby is woken and checked for being stuck.

**Structures as bodies.** A structure is one body, never one per block. Its mass and centre of mass come from its blocks. `PhysicsWorld.Sever` gives a cut-off section its own free body with exactly the parent's rigid motion (same origin, velocity and spin), so total mass and momentum are unchanged at the moment of severing; the parent's mass and centre of mass follow its remaining blocks. A vessel out of hull points loses power and becomes a free wreck (`MakeWreck`).

**Collider strategy: one body per structure, one compound shape, built per chunk.** `StructureCollision` merges each 16³ chunk's solid cells into as few boxes as a greedy sweep finds, plus one convex hull per straight run of sloped blocks. Each chunk's colliders carry a hash; an edit rebuilds only the dirty chunks, and only chunks whose hash changed swap their shapes (`StructureShapes`: one list put straight on the body in the engine, with no node for a shape; tests ask what a structure collides with by `HullSolids`). Unchanged chunks keep their shape resources, so the engine reuses their built shapes and only re-links the body's compound. One body keeps a ship one sweep and one transform and makes a wreck one rigid body; per-chunk rebuilds keep a one-block edit on a big ship from rebuilding thousands of boxes, which building's prototype does. The same chunk colliders furnish the structure's cabin world.

**Riding moving structures: one mechanism, the cabin world.** A child of a structure lives in that structure's cabin world, inside it or out on its hull alike: a never-drawn `SubViewport` with its own physics space and a motionless copy of all the structure's colliders, outer hull and interior. Position, velocity and walk frame are structure-local (`Body.Frame`), and the world pose is always structure × local, so however the ship flies, rolls or orbits, the character controller only ever sees a still ship. You can walk round the outside of a ship in flight or in space, and in and out of its door, without ever leaving its cabin world.
- *Joining.* A sleeper who steps or lands on a hull, or whose middle comes inside one, is its child from that tick by the one test above: world position, velocity (with the structure's spin at that point) and orientation are kept, so landing on a moving ship has no jolt. Leaning on a landed ship from the ground doesn't join it.
- *Inside* (an interior cell: covered, floored and walled on three sides; a doorway counts), down is the core's, or the zone's when the core is off. Jumping never lets go.
- *On the outer hull*, jumping changes nothing by itself: they are the hull's child while they stand on it, and in the air the child of whatever their middle is in, so a jump off the roof is a jump into the world outside, with the ship's velocity at that point plus their own; in space they drift away on it. Two edges keep a doorway from flickering: out is a little further than in (`riding.edge`, `riding.step`).
- *Down on the outer hull* is the gravity the rider is in, as inside: the ship's core gravity, or the zone's (the planet's) when the core is off, and none in space, where they float. So a ship's walls and underside can't be walked on: walking into a wall taller than a step (`walking.stepHeight`, 0.6 m) stops you, walking off an edge drops you off it, and a lip up to a step tall is stepped over like anywhere else. A rider on the roof stays put whatever the ship does, held by its core gravity. Walking out of an airlock onto the hull changes nothing.
- *Which way up* (`CharacterBinding.Move`): gravity's up; weightless, the decks' of the structure it is in, or of the one it last touched. On its feet a body turns about them, at once. Off them it rights itself about its middle, `righting` °/s at most, moved off what its head or feet meet, and stays as it lies where there is no room to turn; upside down in a narrow hall it turns along it.
- *Mag boots* (`riding.magBoots`) are switched off. The code is kept behind the switch: on, down would be the face under the feet (followed at `upFollow`, pulling at `magBootGravity`), sharp outside edges would be walked round by a probe `edgeProbe` below the face, and with `insideCorners` walls taller than a step would be climbed. The camera eases its roll on any change of up (`viewEase`).
- *Weather* reaches riders on the outer hull, bridged into the cabin world: the wind acts against their velocity relative to the hull, not the ship's airspeed, and its push is turned into the ship's frame before it joins the force path. A storm pushes them and a tornado can tear them off; flying through still air does nothing. Riders inside feel no weather, and above the atmosphere nobody does.

Why one mechanism, and not the engine's moving-platform velocity for the outside: a platform lags a tick, doesn't turn the rider with the ship, loses floor contact when a ship accelerates downward faster than gravity, can't hold anyone to a ship in space, and would be a second mechanism beside the cabin. The cabin world is exact at any speed, deterministic, and the same inside and out. What is outside and close (the ground, other craft, trees) stands in the cabin world as twins (`Twins`), so a rider on the hull walks into it as anyone does; it is left out while the ship goes faster than 2 m/s past it. The stuck guard checks hull riders against the terrain, so a ship flown through a hill can't bury anyone; it lets them go to open ground.

**Steps.** Every walking body, on terrain, a cabin floor or an outer hull and whichever way up is, steps up onto anything up to `walking.stepHeight` (0.6 m) tall. Blocked by a wall while walking, the controller tries the move again lifted by the step height (or what headroom there is), on by this tick's walk, and back down; if all three are clear and it comes down on a floor, it is up the step, still walking at the same speed. Anything taller stays a wall. The floor snap reaches a step deep; under gravity, walking off a square-edged step is a short drop (about 0.3 s), as off any step. The step itself is one helper, `Steps.Up` (`Engine/Steps.cs`), which any character controller can use: the planet surface's walker does.

**Stuck-safety everywhere.** `StuckGuard` checks every registered body every tick against every `IStuckField` (terrain's density field, each structure's blocks), and straight away after `NotifyChanged` (terrain and structure edits) and `NotifyZoneLoaded`. Inside for two ticks in a row means moved to the nearest open space, preferring up and preferring somewhere to stand: each field's own suggestion first, then a shared 1 m grid search up to 14 m away, then the top of the column. Structure bodies are checked at their centre of mass against terrain and lifted straight up until all of them, as they are turned, is over it (a wreck lies on its head as often as not). Riders are checked along their own up (in mag boots it may point sideways or down) against their own ship's blocks, and out on the hull against the terrain too; one found inside its own ship is moved within it and stays aboard, one found inside anything else lets go of the ship. A field decides what "inside" means: the sandbox's terrain field also counts falling off the edge of the world (below the top of the atmosphere; nothing falls in space) and is stricter for rigid boxes (centre below the surface), whose engine can't push them back out of a thin mesh shell.

**Vessels.** `VesselController` is ship-handling's vessel rules, ported: the flight rules (`IFlightRules`, e.g. the handling model) say what velocity and orientation the controls ask for, and the controller turns the difference into a thrust force on the force path, so wind and gravity add up the same way. **A flying vessel never orients itself:** in air and in space it keeps whatever attitude the pilot leaves it in. There is no horizon assist and no self-levelling anywhere in the flight path; assist only brakes (to a stop, or holding course on the autopilot and in cruise). Two things still tilt by themselves: hover vessels, which aren't flying vessels, follow the ground they ride on, and a landing ship settles onto its gear. Landing gear (`LandingGear`) is an attachment point, not a load-bearing part: it comes out by itself below the deploy height and speed and goes in again past them, with no button; each telescoping leg reaches down to its own ground; a foot on a surface attaches the craft there (to the ground, or parked on another structure). It carries no load and nothing counts legs or mass: what holds a craft up is its hull's collision, and once attached and settled, being landed. A craft attached by its gear or resting on its hull, slow and with hands off, settles and stops simulating.

**Hover vessels follow the ground.** `HoverController` is ship-handling's velocity servo with look-ahead, holding the engines at ride height, with two changes so a hover vessel never gets stuck in a hole:
- *Attitude.* It pitches and rolls to the ground's attitude, the plane through what its engine probes and look-ahead probes see (least squares), at `levelRate`, never past `maxSlope`. Its nose comes up as a rise arrives and goes down into a dip, so it drives down into and back out of dips, dug pits and craters. The look-ahead points keep a short gap from tipping it: a trench narrower than its footprint is still a dip its engines average over.
- *Slopes as grades.* Ground ahead is judged by the grade across the vessel's own length (the rise from the ground under it over the run to the ground ahead), not by the face at one point. Steeper than `maxSlope` (45°) is refused and it slides off ground that steep; anything gentler is climbed. A crater's lip or a dug pit's edge, short and steep, rises little over that run and is climbed; a cliff is not. The look-ahead's early lift for rocks and steps is capped at `maxLift` × ride height, so it never hops a cliff.
In the physics sandbox the rover drives at a crawl into a 3.2 m tool-dug pit and into the biggest crater a crash cuts (4.1 m deep), stops at the bottom and drives out over the far rim, nose about 25° down going in and up to 38° up coming out, and still stops at the foot of the 11 m bank. A landed ship stops simulating until thrust, a ram or a strong enough tornado wakes it; a parked ship knocked loose brakes back to a stop instead of holding course away.

**Water: a volume you go into.** A zone's `IWaterField` (`world.Water`) says where water is: a surface height over each column that holds it (the planet generator's sea level and rivers, the sandbox's lake), decided by the natural ground alone, so digging never moves water. Everything below the surface and above the ground is water, and every body in the zone's world goes into it; only hover probes see the surface itself (the `Water` layer). Each tick a body's `WaterState` is the share of its height (feet to top, upright) under the surface, and the water adds, through the one force path as `ForceKind.Water`:
- buoyancy, the displaced water's weight: water density / the body's density × its weight × that share, against gravity. Densities are data (`water.bodies` in physics.json, or a body's own `BodySpec.Density`): a crate lighter than water floats with that share under, a heavier one sinks to the bed;
- drag, ½ρ·(CdA × `dragScale`)·|v|·v plus `damping`, times the share, applied implicitly (the velocity goes to v / (1 + k·dt)), so a body can hit the water at any speed and is only ever slowed.

Vessels: one that holds itself up (it can lift off) holds its weight less its buoyancy, so it flies underwater exactly as in air, only crawling through the drag; one that can't (no power, too heavy) has its engines flat out already, and sinks or floats by its density (vessels 1600 kg/m³: they sink) until its legs, which see only solid things, settle it on the bed. Hover vessels ride the surface while their hover is powered, as they ride the ground. Walkers (`WalkController`) wade until `swimDepth` of them is under, then swim: Move strokes along the heading and Vertical goes up or down (Space and Ctrl), the strokes holding against weight, buoyancy and drag up to `swimGrip`; left alone, a swimmer drifts and floats up (players are 800 kg/m³, so they float with their head out). `WaterState.Underwater` (wholly under) is the vitals hook: the suit breathes its own oxygen. Being in water is never being stuck: the stuck guard asks only about solid matter.

Swimming's feel follows Empyrion's (used as a reference only): you float unless you dive, two keys take you down and up, and you swim at about 2 m/s, 3 sprinting ([Empyrion wiki: Movement and Navigation](https://empyrion.fandom.com/wiki/Guide/Movement_and_Navigation)).

## API in a few lines

```csharp
PhysicsWorld world = new(rules);                    // Zone, Terrain, Query, StuckFields, ForceProviders
Body b = world.Register(new BodySpec { Kind, Motion, Mass, DragArea, CenterOfMass, Shape, Position });
world.AddForce(b, force, ForceKind.Weather);        // the only way anything pushes a body
world.AddImpulse(b, impulse, ForceKind.Contact);    // AddImpulseAt also spins free bodies
float dmg = Impacts.Damage(massKg, closingSpeed, rules.Contacts);   // the one formula
world.Impact += i => ...;  world.Landed += ...;  world.LiftedOff += ...;
world.Cratered += c => ...; world.Severed += s => ...; world.Rescued += r => ...;
Body wreck = world.Sever(parent, parentMass, parentCom, wreckSpec);  // keeps mass and momentum
Riding.Move(body, structure); world.Placed(body);                   // put a body somewhere: whose space, then say so (null: the world's)
Riding.SetUp(walker, faceNormal);                                    // mag boots: a new down
world.NotifyChanged(region);  world.NotifyZoneLoaded();              // wake and stuck-check
world.IsSheltered(b);                                                // does weather reach it at all?
body.Frame; body.Holders; body.DockedTo; world.CanHold(host, body);  // what holds it, all the way out; clamped to what; may it
vesselController.Dock(world, vessel, host);                          // docking clamps: held where it is
world.Water = myWaterField;                                          // IWaterField: seas, rivers, lakes
b.Water.Fraction; b.Water.Underwater;                                // how it sits in water (the vitals hook)
WaterForces.Buoyancy(...); WaterForces.Drag(...);                    // the formulas, for a game's own controller
```

## Known limits

- Kinematic hulls don't spin from hits (deliberate, as in ship-handling); free wrecks and crates do.
- Players and props don't block a hull's sweep, so a ship flown into a standing player pushes them aside without damage.
- Free bodies are integrated by Jolt; determinism is proven same-build, same-machine (two worlds side by side match bit for bit), not across machines.
- Creatures, bags and cargo aren't held by a structure yet (they follow in their own pieces of T2.7): what lies loose beside a held craft rests against the body it has in the space outside.
- The weather force module's tornado lift carries the weight of its own 9.8 m/s² constant, not the zone's gravity; they agree on every planet so far.
- Pushed against a cliff, a hover vessel hangs a couple of metres up its foot (the look-ahead's lift) and wobbles a little as its look-ahead swings along the face.
- A vessel lifting off a moving deck keeps the deck's velocity, but its assist then brakes against the ground, not the deck.
- Water is still: no currents, waves or flow into dug holes. Buoyancy acts at the centre of mass and the submerged share is taken from a body's upright height, so a floating wreck doesn't right itself and a tumbling crate's share is approximate. Riders in a cabin world don't feel the water outside their ship.
