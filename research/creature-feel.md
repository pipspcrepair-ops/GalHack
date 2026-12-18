
# Creature and people feel: easy wins (research only, nothing edited)

Paths are under `G:\GalHack-wt\batch\prototypes\`. W = `wildlife/src`, T = `slice/src/Places/Town.cs`.

## What the code does today
- Surface wildlife: `WildSim.Step` (W/Sim/WildSim.cs:306-340) runs `Brain.Update`, `Attacks.Update` and `Locomotion.Move` for every creature every physics tick. There is no AI stagger. Only rig posing is thinned (`RigInterval`, WildSim.cs:333; set in CreatureView.cs:205 and DeepSite.cs:185).
- `Brain.Update` (W/Sim/Brain.cs:16-56) calls `w.NearestTarget` every tick per creature (WildSim.cs:441 loops all targets with a sqrt each). Alert is pure distance (`dist < Perception`, Brain.cs:49-53). No line of sight, no facing cone, no memory. This is the surface "through walls" bug.
- Deep/POI creatures (W/Sim/Brain.Deep.cs): noticing is throttled (`Think = 0.25`, :38-45) and uses a sight ray (`SpaceMath.Clear`, :92-99), with 1.6x radius once noticed and an 8 s forget (:47). But `Species.Blind` returns true with no ray (:96), so blind species hear through walls. `NearestIn3D` (:69-83) runs every tick, outside the throttle. `Alert` goes to 1 as soon as `Noticed` is set (:48). No facing cone, no awareness ramp. These are the likely causes of "all POI creatures act alerted".
- Locomotion (W/Sim/Locomotion.cs):
  - Ground accel is `RunSpeed*3+2` m/s^2 (:55), so a fast mover reaches top speed in about 0.3 s, and the same rate is used for braking. Crawl.cs:127,203 uses the same formula. This is the "no weight / suddenly fast" feel.
  - Yaw rate is `5/Size` rad/s clamped 0.5-6 (:273): a 1 m creature turns about 290 deg/s. Hop turns at 2x (:78). Position follows the velocity vector, not the heading, so it can slide sideways while yaw lags.
  - `Steer` (Brain.cs ~808) sets desired speed directly, with a slow-down only in the last 1.5 m. Walk to run is a step change.
  - Flier 6 m/s^2 (:161); gas bag 0.9 (:185, fine).
- Rig (W/Rigs/LeggedRig.cs, Rig.cs):
  - Gait phase advances with speed (`_gait += speed*dt/(legLen*0.9)`, LeggedRig.cs:166) and legs use IK, so animation already follows velocity. Done.
  - Slope: body pitch from front and back ground samples (:176). Roll from side slope is missing (roll is only yaw-rate banking, :177).
  - Head look-at: `c.LookAt` clamped to +-1.1 rad and smoothed (Rig.cs:98-105), idle glances by sinusoid (Rig.cs:104), neck pitch from Alert/graze (LeggedRig.cs:324-335). Breathing bob exists (:174). Mostly done.
- Idle: `WanderAndGraze` (Brain.cs:795-818) is wander to a random box point around Home, graze 3-8 s, repeat. Same for every species. `PenWander` (Brain.Town.cs:107-116) is similar. No sniff or look-around variants.
- Flee (Brain.cs:769-780): runs 12 m straight away, edge-bias only. No cover or line-of-sight breaking.
- ActivityCycles (W/Core/Activity.cs): day/night schedule with per-creature stagger (:77). Good already, not idle micro-behaviour.
- People, `Town.Tick` (T:242-286), driven by a `Ticker` in `_PhysicsProcess` (T:231-235):
  - Fixed speeds by gait (T:126, 269): instant start and stop.
  - Yaw is `LerpAngle(yaw, target, min(1, dt*8))` (T:304): snappy, corners pop. Waypoints are cell centres (T:92), so paths are sharp polylines.
  - `Pose` (T:485-497): bob is `|sin(t*Speed*5)|*0.05` on a time-of-day clock, so phase jumps when speed changes. No lean or sway. Body is a capsule plus head sphere.
  - `Idle` (T:361-370): only faces a chat partner or sits. No head look, no glance at the player, no fidgeting. Sit offset jumps 0.45 m (T:494).
  - Every person ticks every physics frame with no distance LOD (T:242). Guards turn to face you within 40 m through walls (T:268, :373). All flee at the same frame (T:258-262).
  - Domestic animals are wildlife creatures (Brain.Town.cs), so they inherit the wildlife points.

## Idea-by-idea status
| Idea | Status | Where |
|---|---|---|
| Wander steering (circle ahead) | Missing: random goal box, heading re-rolled each goal | Brain.cs:795-818 |
| Turning radius | Partial: turn cap exists but high, velocity not tied to heading | Locomotion.cs:55,273 |
| Easing to a stop | Partial: last 1.5 m only, braking = accel rate | Brain.cs Steer, Locomotion.cs:55 |
| Animation speed = velocity | Done for legged rigs | LeggedRig.cs:166 |
| Terrain slope alignment | Partial: pitch yes, roll no | LeggedRig.cs:176-177 |
| Head look-at | Mostly done; only set when "alert", which ignores LOS | Rig.cs:98-105, Brain.cs:49 |
| 70/30 idle rule | Partial: wander/graze loop only | Brain.cs:797-801 |
| Flee breaks LOS | Missing | Brain.cs:769 |
| Staggered AI 0.2-0.5 s | Missing on surface; partial in deep (noticing) | WildSim.cs:316-330, Brain.Deep.cs:38 |
| LOS detection | Missing on surface; done for sighted deep; Blind skips it | Brain.cs:49, Brain.Deep.cs:92-99 |

## Wildlife wins, ranked (value for effort). FIRST = do first
1. FIRST. Staggered brain tick with the target scan inside it. Run `Brain.Update` when `(Frame + c.Id) % N == 0` (N about 6-15 = 0.1-0.25 s; every tick when within about 15 m or chasing/fleeing/attacking). Accumulate dt like `RigPending`. Keep `Locomotion.Move` and `Attacks.Update` per tick (locomotion smoothing hides the decision rate and reads as reaction delay). Cache near/dist. WildSim.cs:316-330, Brain.cs:16-56, Brain.Deep.cs:69-83. Small to medium. Risk low-medium: `StateTime`/`Think` need accumulated dt. Performance: saves a lot, double in POIs.
2. FIRST. Weight: separate accel and decel (decel about half of accel), scale by Size so big things are heavy, ramp desired speed between walk and run over 0.4-1 s, scale turn rate down with speed (`lerp(full, 0.35, speed/RunSpeed)`), and steer velocity toward heading at speed (limit lateral accel). Locomotion.cs:52-64, 270-278; Crawl.cs:127,203. Small. Risk medium: retune arrival (slow-down radius about v^2/2*decel) so nothing overshoots goals. Performance neutral. This is the owner's top complaint.
3. FIRST. Line-of-sight and field of view for surface Alert, inside the staggered tick: distance gate, then facing cone (about 120-200 deg for prey, narrower for ambushers, full circle within about 6 m as smell/hearing), then `Nav.LineClear` (Core/NavGrid.cs:120, cheap, already used for steering). Add memory: hold last-seen position 3-5 s; flee/hunt aims at last-seen. Brain.cs:47-53 plus `ShouldFlee`/`Huntable` (:748, :765). Small to medium. Risk low. Performance: a few grid lines, net saving with stagger.
4. FIRST. POI detection: in `Notices` (Brain.Deep.cs:92-99) make Blind species earshot-only (about 40% of radius, grown by sprinting or firing via `ThreatScale`) and not through walls beyond a short range; add the facing cone for sighted ones; add an awareness meter (+dt while sensed, -dt/2 otherwise, notice at about 0.5-1 s) and treat Alert as 0.5 (head up, curious) before 1 (hunt). Move `NearestIn3D` into the throttled branch (:38). Small. Risk low-medium (balance; tells and telegraphs unchanged). Saves CPU.
5. FIRST. Idle variety (70/30): after arrival, 70% graze/stand, 30% pick sniff or look-around (set `LookAt` to a random point 60-120 deg to the side for 1.5-3 s, slight `WantCrouch`). Vary graze time 4-14 s by size. Head-up micro-pauses (dip `WantGraze` to 0 for 1 s; the neck code already animates it). Brain.cs:795-818, Brain.Town.cs:107-116. Small. Risk very low. Neutral to saving.
6. Heading-persistent wander: keep a wander angle that drifts +-0.4 rad per pick on a circle 2-4 m radius, 3-6 m ahead, with a gentle pull to Home outside the radius, still through `w.FreeSpot`. Removes 180-degree reversals. Brain.cs:795-818. Small. Risk low (keep the 25 s stuck timeout). Neutral.
7. Slope roll and weight shift: sample left/right ground for roll next to the existing front/back samples; smooth pitch/roll with `Geo.Smooth`; add a few degrees of pitch with accel and decel. LeggedRig.cs:176-177. Small. Risk low. Two extra samples for near creatures only (already LOD'd).
8. Flee smarter: evaluate 3-5 headings, prefer ones where `Nav.LineClear(threat, goal)` is false (behind rock or trunk); flee about 20 m for prey; stop and look back when far. Brain.cs:769-780. Small to medium. Risk low-medium. Few extra LineClear calls once per flee start.
9. Reaction delay: on first alert hold and look for 0.3-0.8 s with per-creature jitter before fleeing or hunting. Nearly free with items 1, 4. Small.
10. Rest transitions: crouch-settle 1-2 s before resting, slow rise, wake jitter 0-2 s (Brain.cs ~49-57). Small. Risk low.
11. Sim distance culling: beyond about 120 m brain at 1 Hz and coarse locomotion. Medium. Risk medium (herd drift). Saves CPU.

## People wins, ranked. FIRST = do first
1. FIRST. Ease start/stop: per-person `Vel`, `MoveToward(target, about 3 m/s^2)`, decelerate before the last waypoint only (corners keep speed); rate-limit yaw (4-6 rad/s) instead of `dt*8` lerp. Town.cs:288-307. Small. Risk very low. Neutral.
2. FIRST. Corner smoothing: advance when within about 0.4 m of a waypoint and aim a step early, or smooth the polyline once at path build (`PathFrom`, T:~330), only cutting when clear. Small. Risk low.
3. FIRST. Idle set (70/30) in `Idle` (T:361): stand, look around (yaw drift 40-70 deg), weight-shift sway, glance at the player under about 8 m, partner chat with alternating head nods. Procedural on existing nodes. Small. Risk very low.
4. FIRST. Head look: rotate the existing `Head` node toward the player within +-70 deg under about 10 m (smoothed, slower return), and toward gunshots (`Provoked`, T:~410). Small. Risk low.
5. Gait phase: accumulate `p.Gait += speed*dt/stride` rather than the time-of-day clock (T:492); add side sway and forward lean with speed (4-8 deg at hurry). Small. Risk low.
6. FIRST. Tick LOD: decisions at about 5 Hz, `Move` every frame only within about 40 m, skip `Pose` node writes beyond about 60 m or when unseen, with accumulated dt. T:242. Small. Risk low. Saves CPU.
7. Guard LOS and wary phase: ray check at 4 Hz, 0.5-1 s notice delay with a turn-head/raise-rifle state, lose-track memory 3 s (T:268, :373). Small to medium. Risk low-medium (hostile timing). Removes through-wall aggro.
8. Panic variance: 0.1-0.8 s reaction delay and +-15% speed per person (T:258-262). Small. Risk very low.
9. Smooth sit/stand (lerp the 0.45 m over about 0.4 s, T:494). Small. Risk very low.
10. Role micro-actions: wanderers stop to look at a random interest point every 20-40 s; vendors sway. Small. Risk low.

## Needs new art or a rewrite (not first)
- Skeletal people with limb swing, gestures, hand IK to props.
- Hand-authored per-species idle animations (sniff, scratch, tail flick) beyond procedural neck/head.
- A full steering-behaviour framework (separation, alignment, cohesion, feeler avoidance) replacing `Avoid`.
- Sound propagation through the room graph for deep creatures.
- Crowd local avoidance (RVO) among townsfolk.
- Footstep and breathing audio, dust particles (art/audio assets).

## Suggested first batch (all small to medium)
Wildlife 1 + 3 + 4 together (staggered tick, LOS and cone on the surface, POI blind and awareness fixes), then 2 (acceleration and turning), then 5 + 6 (idle and wander). People 1 + 2 + 3 + 4 + 6. This answers all five complaints and saves CPU.

## Caveat
I could not confirm "all POI creatures alerted" by reading alone. The code causes found: Blind species skip the sight ray (Brain.Deep.cs:96), un-throttled `NearestIn3D`, Alert = 1 on any Noticed with a 1.6x radius once noticed (:95). If the complaint covers place domestics or surface-style creatures in places, those use Brain.cs where Alert ignores LOS (:49-53). One in-game check with a blind prowler behind a wall would confirm.

## External references (light search, reference only)
- Wander as a circle ahead with a jittered target angle, turn smoothing, pauses: [Programming Game AI by Example](https://www.oreilly.com/library/view/programming-game-ai/9781556220784/chapter-52.html); [Nature of Code, wander](https://thecodingtrain.com/tracks/the-nature-of-code-2/noc/5-autonomous-agents/5-wander); [wander looking robotic](https://bugnet.io/blog/how-to-fix-pygame-ai-wander-looking-robotic).
- Foot sliding from speed/animation mismatch: [Animation-Driven Locomotion](https://api.sambuz.com/doc/animation-driven-locomotion-for-ppt-presentation-730626). Staggered ticks: search found nothing; this is standard time-slicing.
- Empyrion: no authoritative detection rules found. Forum posts say creature AI is hardcoded per type and players report detection through walls, so LOS is a place to beat it: [v1.5 AI dev blog](https://forum.empyrion-homeworld.net/t/version-1-5-dev-blog-new-ai-behaviors/28914), [delayed detection thread](https://empyriononline.com/goto/post?id=465083), [NPCs thread](https://empyriononline.com/goto/post?id=13774).
