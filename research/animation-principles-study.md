# Animation principles study (paper only)

21 Dec 2026. Asked by the owner (decisions.md 296: "it's be more natural. I think a lot of our animations, even this could benefit from animation principles"; "yeah, do the animation study after resume"). Nothing in the game changes until the owner picks from this. Code read from origin/main only. 

Kept to two rulings:
- **decisions.md 153, "Procedural animation only where it's needed" (13 Dec).** Every proposal below is a curve on a motion that already exists (one line where a 0-to-1 value becomes a position), or keys inside a clip that is going to be authored anyway. No new per-frame systems. Aim, foot placement and hit reactions stay procedural, as ruled.
- **DESIGN.md 18 and 547, the Chris Foss look.** Huge, chunky, heavy industrial craft. So heavy things move with weight: a slow start, a firm stop, at most a small settle. No rubbery squash and stretch on hulls, doors or machines.

## The principles, as they apply here

1. **Slow in, slow out (easing).** Real things speed up and slow down. A door that starts and stops at full speed looks like a slide in a menu.
2. **Timing by weight.** Heavy things take longer to start and stop than light ones. A T3 turret should not swing like a T1.
3. **Anticipation.** A short wind-up before the move: a door's latch clunks before it slides, a creature rears before it lunges.
4. **Follow-through and settle.** A heavy thing stops, then gives a little: a 2 to 5% overshoot that dies in 0.1 to 0.2 s. Use it rarely and keep it small.
5. **Fast then slow (ease-out).** Things that burst out, like a shield, a blast flash or a shockwave, start fast and slow down. Things that are pulled, like a falling tree, start slow and speed up (ease-in).
6. **Secondary action.** Steam, dust, sparks, a clank sound on the stop. Most of these already exist; the gain is in timing them to the curve.
7. **Squash and stretch.** Only on soft or energy things: flames, shield ripples, creatures' bodies. Never on hulls or machines.

All the curves cost a few multiplies a frame. That is nothing, even on a GTX 1050.

## Already done well (keep as they are)

These are the house examples to copy:
- **Felled tree** (prototypes/slice/src/Player/TreeFx.cs:262-266): slow at first, faster as it falls (`fall * fall`), then a small damped wobble at the end. This is ease-in plus settle, exactly right.
- **Hover cushion** (shared/Physics/Core/HoverController.cs:230-247): a damped spring (damping ratio 0.4) bobs once or twice after a landing. That is follow-through, and it comes from the physics for free.
- **Cryopod lid** (prototypes/building/src/Presentation/BlockMaterials.cs:196-205): the swing and the slide are each smoothstepped, over 1.4 s (CryoPod.cs:312), with the steam (CryoPod.Steam.cs) as secondary action.
- **Sleeper's walk in and out of the pod, and their turns** (prototypes/slice/src/Player/Survivor.cs:236-250, 584): smoothstep, and the legs step at the curve's own speed.
- **Camera swing to and from the pod** (prototypes/slice/src/Game/Game.View.Pod.cs:43, 98): smoothstep, 0.8 s in and 1.8 s out.
- **Camera zoom and the eye height** (Game.View.cs:106, Survivor.cs:324): an exponential approach, which is a natural ease-out.
- **Player's gun kick** (prototypes/slice/src/Player/Hands.cs:179, 215): snaps back, then eases home over 0.15 s (squared).
- **Gesture blend** (prototypes/slice/src/Player/CharacterModel.cs:195): eased in over 0.25 s and out over 0.35 s.
- **Creature attack telegraph** (shared/Bestiary/data/wildlife.json:395, e.g. "telegraph": 0.45): anticipation is already in the rules.
- **Lamp pulse and fade** (prototypes/building/src/Structures/LightSettings.cs:61, 76): sine waves, so they ease by nature.
- **Paperdoll turntable** (prototypes/slice/src/Ui/Paperdoll.cs:49): a constant spin, which is right for a turntable.

## Inventory

Cost: **S** is one or two lines on an existing value; **M** is a small change in one file or a shader, plus its test; **L** needs new clips or new data. Runtime cost is negligible for every row unless noted.

| # | What moves | Where (origin/main) | How it moves now | Principles that help | Concrete suggestion | Cost | Gain seen |
|---|---|---|---|---|---|---|---|
| 1 | Shield bubble growing | shared/Items/Bridge/StructurePower.Shield.cs:107; grow 3 s in shared/Items/data/power.json:89 | Linear: `Grown += dt / 3` | Ease-out (fast then slow). **Already ruled** in decisions.md 135 ("start fast and end slow, on a curve") but not yet in code | Keep a linear progress `p`, and set `Grown = 1 - (1-p)^3` over the same 3 s. `Half` and the touch test read `Grown`, so the look and the bursting stay in step | S | High: the owner's own example. Being built with 7e on proto/bubbles (Planning, 21 Dec) |
| 2 | Shield bubble fade in and out | prototypes/slice/src/Vessels/ShieldShell.cs:104 (Fade 0.35 s) | Linear alpha | Ease-out on the way up, ease-in on the way down | Feed `shown` through smoothstep in the shader (line 41), same 0.35 s | S | Low to medium |
| 3 | Shield hit ripple | ShieldShell.cs:32-36 (Life 0.9 s) | The ring travels at a constant speed (`t * 9`) | Ease-out, like a shockwave; light stretch of the ring as it slows | Ring radius `9 * (1 - (1-t)^2)`, the same 0.9 s; ring width grows by about 30% as it slows | S (shader) | Medium: seen in every fight |
| 4 | Ship doors (block doors) | prototypes/slice/src/Vessels/BlockDoors.cs:194 (2.5/s, so 0.4 s); drawn in BlockMaterials.cs:187-188 (`reach * spool_clock`) | Linear; starts and stops at full speed | Slow in and out; timing by weight; anticipation; settle | In the shader only, draw the leaf at `ease(spool_clock)`: hold at 0 for the first 10% (the unlatch, which with the existing Clank at BlockDoors.cs:146 is 0.04 s), smoothstep through the rest, and on shutting a 3 mm, 0.08 s rebound as the leaves meet. The game logic (`InWay`, "the leaves have met") keeps the linear value, so nothing about who can pass changes | S to M (shader) | High: doors are opened constantly |
| 5 | Doors in places (towns, POIs) | prototypes/slice/src/Places/DoorWays.cs:195 (Speed 1.6/s, so 0.63 s); drawn at Place.Fixtures.cs:186 | Linear | Same as row 4 | Same curve on `d.Open` in Place.Fixtures.cs:186 only; slower for big or jammed doors | S | High |
| 6 | Cryopod lid | CryoPod.cs:356 (1.4 s); shader BlockMaterials.cs:202-205 | Already smoothstepped, swing then slide | Anticipation (the seal breaks first) | A 0.15 s pause before the swing, timed with the first steam jet, so the seal "pops" then the lid moves. Optional: a 1° rebound at the end of the swing | S (shader) | Medium: the first thing a player sees |
| 7 | Lift cars (in places) | prototypes/slice/src/Places/Place.Fixtures.cs:328 | Linear at 2.5 m/s to the nearest stop; when ridden it follows the rider's feet exactly | Slow in and out; settle | When not ridden: ease into the stop over the last 0.5 m and stop with a 1 cm, 0.12 s settle. Ridden motion stays as it is (it must follow the rider live) | S | Medium |
| 8 | Turrets and ship weapon slew | prototypes/slice/src/Vessels/Turrets.cs:231 (Ease 8, rate from the weapon's Turn) | Jumps straight to full turn rate, then eases out exponentially on the mark | Slow in (ease-in missing); timing by weight | Keep a turn speed per turret and let it rise by at most `rate / 0.25 s` (heavier tiers 0.4 s). Aim is a live, allowed procedural motion (decisions.md 153), so this is a limit on it, not a new system. Watch: it slows the first shot slightly, which is a balance point | S | Medium to high on big turrets |
| 9 | Spinning parts: drills, harvester drums, gatling barrels, fans | prototypes/building/src/Structures/Looks.cs:1284 (Spooling.Tick) | Speed ramps linearly up and linearly down | Timing by weight: motors pull hard at first, then level off; heavy drums coast down slowly | Spin-up: `speed = 1 - (1-p)^2` on the linear progress. Spin-down: `speed = (1-p)^2`, i.e. a long coast. The shader turns by the clock, which integrates speed, so nothing jumps | S | Medium; whirr pitch follows it (StructureMesh.cs:333) |
| 10 | Device slide motions (e.g. the replicator's bay door lip, pistons) | Looks.cs:1251 (`sin(rate * t + phase)`) | Sine loop | Already eased | Nothing | none | none |
| 11 | Landing gear extend and retract | shared/Physics/Core/LandingGear.cs:118 (ExtendTime 0.8 s, PhysicsRules.cs:154); drawn in prototypes/slice/src/Vessels/VesselFx.cs:140-146 | Linear | Slow in and out; settle as it locks | Draw the strut at smoothstep of `Extension`, and at full reach a 2 cm, 0.1 s lock-bounce. Draw-only, so the physics legs are unchanged | S | Medium on landings |
| 12 | Thruster flames | VesselFx.cs:121-128 | Length snaps to the thrust each frame | Attack and release; a little stretch | Rise toward the new length in about 0.08 s, fall in about 0.2 s (a one-pole filter per flame). On a sudden burn, overshoot length by 10% for 0.1 s | S | Medium |
| 13 | Takeoff and landing dust ring | VesselFx.cs:99-110 | Puffs every 0.09 s at a lift share | Fine as it is | Nothing | none | none |
| 14 | Ship and vehicle flight, start and stop | prototypes/ship-handling (FlightModel.cs:164, spinUpTime 0.25); HoverBike.cs:26 | Physics forces | It is physics, not animation | Leave the physics alone. Rows 12 and 15 carry the feel | none | n/a |
| 15 | Hover bike lean and pitch | prototypes/slice/src/Vehicles/HoverBike.cs:367-368 | Exponential approach | Already an ease-out | Optional: a slightly slower return than lean-in, so it feels like it rolls back under weight | S | Low |
| 16 | Hover craft riding height | HoverController.cs:230-247 | Damped spring | Already follow-through | Nothing | none | none |
| 17 | Lamps switching on and off | LightSettings.cs:55-71; ChunkMesher.cs:962 (state from the block) | On and off snap | Ease-out on switch-on | A 0.15 s ease-out on switch-on, 0.3 s ease-in on switch-off (a filament or tube cooling). Small lamps could stay a snap | S to M (where the state is set) | Low to medium |
| 18 | Damaged lamp flicker | BlockMaterials.cs:757; LightSettings.cs:63 | Random hash steps | Fine; flicker should be harsh | Nothing | none | none |
| 19 | Blast flash | prototypes/slice/src/Game/Game.Places.cs:94-95 | Tween, linear, 10 to 0 over 0.45 s | Fast then slow | Add `.SetTrans(Tween.TransitionType.Expo).SetEase(Tween.EaseType.Out)` to the existing tween | S (one line) | Medium: explosions read as punchier |
| 20 | Held gun reload dip | prototypes/slice/src/Arms/GunModel.cs:65 | Linear, 0.2 s down and up | Slow in and out | Smoothstep the `Dip` value where it is applied (line 66-67) | S | Low to medium |
| 21 | Others' gun kick | GunModel.cs Kick (line 79 on) | Jump back, then settle "over a few frames" | Already follow-through | Nothing | none | none |
| 22 | Held item swap (tool, gun, block in hand) | prototypes/slice/src/Player/Hands.cs:192-198 | Snap: the old model hides, the new one shows | Anticipation and follow-through on a swap | See the open questions: a 0.12 s lower, swap, 0.15 s raise. It is a change to an existing transition, but it is new visible motion | S to M | Medium |
| 23 | Sitting down and standing up | CharacterModel.cs:194 (`Seat`, 4/s) | Linear over 0.25 s | Slow in and out | Smoothstep `Seat` where the pose reads it | S | Low to medium |
| 24 | Human bodies: walk, run, idles, body acts | shared/Bestiary/Rigs/HumanRig*.cs; Town.cs:1566 (ActHold 1.4, ActEase 3.5) | Procedural rig today; to become clips (decisions.md 153, T7.45) | Anticipation, follow-through, overlapping action (arms and head lag the hips) | Do not touch the rig. When the clips are authored (Pose Bench keys, open-licence motion), write the principles into the clip brief: a crouch before a jump, arms trailing a stop by 2 to 3 frames, a head that leads a turn | L (part of clip work already planned) | High, but later |
| 25 | Creature bodies (legged, crawling, hopping, gas bags) | shared/Bestiary/Rigs/*.cs | Procedural rigs; generated body plans no clip fits stay procedural (decisions.md 153) | Anticipation (telegraph already there); squash on landing for soft bodies | Leave the procedural rigs. For creatures that get clips, the same brief as row 24. A hop's landing squash (5%, 0.1 s) only on soft-bodied kinds | L | Medium |
| 26 | Squat in a gesture | prototypes/slice/src/Game/Game.Gestures.cs:159 | Lerp on a weight | Fine | Nothing | none | none |
| 27 | Items picked up and dropped | Game.Items.cs:327 (Drop), loot | Appear and vanish at once (a pop sound) | Could take arcs | See the open questions. Dropped stacks already land by physics; nothing is needed unless the owner wants a pick-up pull | n/a | Low |
| 28 | Camera, first and third person switch, hold turn | Game.View.cs:106-110 | Exponential approach and slerp | Already eased | Nothing | none | none |
| 29 | Respawn | Game.cs:538 | A cut | A cut reads as a cut | Nothing | none | none |
| 30 | HUD notices | prototypes/slice/src/Ui/Notices.cs:31, 171 (In 0.25 s, Fade 0.75 s) | Linear slide in and linear fade | Ease-out on arrival | `slide = 1 - (1-s)^3`, same 0.25 s | S | Low to medium |
| 31 | Visor vitals, harm, frost, jet gauge fades | prototypes/slice/src/Ui/Visor.cs:141-143, 292 | Linear | Ease-in and ease-out | Smoothstep the alpha where it is drawn. Harm could get a fast rise and slow fall (ease-out) | S | Low |
| 32 | Menus and inventory opening | prototypes/slice/src/Ui/Gui.cs (immediate mode) | Snap open and shut | Ease-out on open | See the open questions: a 0.12 s ease-out fade and 2% scale on open, a snap on close | M | Low to medium |
| 33 | Galaxy map zoom to a star | prototypes/slice/src/Ui/MapLevels.cs:850 | Jumps 35% of the way per wheel notch | Slow in and out | Ease the focus over 0.25 s per notch instead of jumping | S to M | Low to medium |
| 34 | Weather, wind, schools of fish, wildlife sim | Surface/SurfaceWeather.cs, Schools.cs | Natural and procedural | Out of scope: already live and natural | Nothing | none | none |

## Ranked shortlist (gain over cost)

1. **Shield growth curve** (row 1). Already ruled, one line, the owner's own example.
2. **Ship and place doors: ease, unlatch, settle** (rows 4, 5). Seen every minute. Shader or draw-only, so who-can-pass logic is untouched.
3. **Blast flash fast-then-slow** (row 19). One line on an existing tween.
4. **Shield ripple as a slowing shockwave** (row 3). One line of shader, seen in every fight.
5. **Spin-up and coast-down curves** (row 9). Gives drills, drums and gatlings weight; one line in Spooling.Tick.
6. **Turret ease-in by tier** (row 8). Big turrets feel heavy. Small, but it touches the first shot's timing, so it needs a combat check.
7. **Thruster flame attack and release** (row 12). Stops flames flickering with small input changes.
8. **Landing gear smoothstep and lock-bounce** (row 11). Draw-only.
9. **Lift car ease into the stop** (row 7).
10. **Cryopod seal pop before the lid** (row 6). The opening moment of the game.
11. Small UI polish, if wanted: notices ease-out (row 30), reload dip and sit-down smoothstep (rows 20, 23).
12. **Clip brief for bodies** (rows 24, 25). The largest gain, but it belongs to the clip work already planned (T7.45), not to a quick pass.

Rows 1 to 5 and 19 together are under a day's work and need no new tests beyond the existing door, shield and occlusion gates. Rows 4, 5, 6 and 11 change how a device's parts are drawn, so they take the device gates (OcclusionTest, BuildTest, ZFightTest, PicturesTest).

## Open questions for the owner

1. **How much settle on heavy things?** A door, a lift and landing gear could stop dead (eased only), or stop and give a small rebound (about 3 mm or 1 cm, for 0.1 s). A rebound reads as heavy and mechanical; too much reads as cartoon. Pick: none, small, or small only on big tiers?
2. **Door unlatch pause.** Should doors hold for a beat (about 0.04 to 0.1 s) with the clank before they slide? It makes them feel heavy but adds that delay before you can pass.
3. **Turret ease-in.** Heavier turrets would take 0.25 to 0.4 s to reach full turn speed. That costs a little reaction time in fights. Want it, and by tier?
4. **Held item swap.** Today the item in hand snaps. Want a quick lower-and-raise (about 0.25 s in all)? It is new visible motion, so it is your call.
5. **Menus.** Keep the snap open, or a 0.12 s fade-in? Some players prefer an instant menu.
6. **Lamps switching on.** Keep the snap, or a short warm-up (0.15 s)? A fluorescent-style stutter on start would be a new effect, so it is not proposed unless you want it.
