# Creature and people AI: where the work goes

Code review only, 19 Dec 2026, origin/main 8f3aa345. Nothing was built, run or timed for it. Input to step 1 of "Animals cost less without vanishing" (T4.10, root-fix-tasks.md).

Every statement is marked: **[read]** proven by reading the code; **[measured]** someone timed it, source given; **[estimate]** my arithmetic or judgement, to be timed first. `Sim/`, `Rigs/`, `View/` and `Core/` are under `shared/Bestiary/`. `Surface/` and `Places/` are under `prototypes/slice/src/`.

**Not weighed here** (Planning, 19 Dec): the owner's ruling that motion which can be a played clip is a clip (decisions.md "Procedural animation only where it's needed", 13 Dec). The reviewer wasn't given it. T4.10 weighs it first.

## Verdict

**The thinking is mostly fine. The waste is in moving and posing bodies.** A calm creature thinks about twice a second, staggered, and the costly sight checks come last. But its body is moved and posed up to 60 times a second, whether or not it is moving, in view or alive. **[read]**

- **Places and towers:** every step asks the walls the same small question thousands of times (finding 1).
- **Outdoors:** bodies that are asleep, still or behind the camera are redrawn as if you were watching them (findings 2 to 4).
- **Towns:** the people already have most of the right rules. Animals never got them.

So a simpler brain for calm animals (Planning's idea) would probably save little on its own. A simpler *body* for calm animals is the better bet. **[estimate]** The one timed split points the same way: in the tower, posing was 5 to 7 of 12.4 ms **[measured, 05c4afbb, 18 Nov; playtest-list.md:922]**.

Findings 1, 5 and 6 can be fixed with no change you could see.

## What one tick costs, by kind

How often is **[read]**. "Cell" is one look at one block; the cell counts are **[estimate]**, worked out from the code for a typical body.

| Kind | Deciding | Moving | Posing | Drawing |
|---|---|---|---|---|
| Animal outdoors | every 0.44 s calm (2 to 3 times slower far off), 0.2 s busy | every tick, even standing still | every tick under 60 m, then every 2, 4, 12 | every bone, every drawn frame under 60 m |
| Walker in a place (animals, Husks) | same | about 500 cells standing still | about 2,100 cells with four legs, every tick under 40 m if in sight | only if in sight |
| Insect in a place | same | about 200 cells still, more crawling | about 2,000 cells at least, with six legs | nearest 8 in sight |
| Town person | routine each step; looks round every 0.4 s | every 1, 2, 4 or 6 ticks by distance | once a drawn frame, only if in view; every 2 to 30 frames further off | with the pose |
| Dead creature | none | every tick | as if alive | as if alive |
| Dead town person | none | none once at rest | none once at rest | none new |

## Findings, ranked

The order is **[estimate]**. Sizes: S is a day or less, M a few days, L a week or more (rough).

| # | Finding | Grows with | Size | Behaviour change | Confidence |
|---|---|---|---|---|---|
| 1 | Places: walls re-read cell by cell | bodies awake x legs and segments | S to M | none | high on the work, medium-high that it matters most indoors |
| 2 | Unseen or unchanged bodies redrawn every frame | bodies near x bones x frame rate | S to M | none if shadows are kept | high on the work, medium on the gain |
| 3 | Dead creatures stepped and posed for up to an hour | bodies lying about, up to 150 a sim | S | none if they wake when pushed or dug under | high |
| 4 | Still creatures moved and posed in full | calm creatures near | M | small: breathing and glances update less often | high on the work, medium on the gain |
| 5 | "Is anything built here?" asked cell by cell in open country | walkers x distance x places and bases | M | none | high on the work, medium on the gain |
| 6 | Keeping bodies apart: six index rebuilds a tick, sleepers included | all walkers in a sim, awake or not | S to M | none | high on the work, low to medium on the gain |
| 7 | Collision shapes rewritten every tick | creatures near you | S | none | high on the work, low on the gain |
| 8 | Outdoor path searches can bunch up | fleeing or chasing creatures | S | some wait a tick or two longer | medium |
| 9 | Small repeated sweeps | creatures x people | S each | none | high that they are small |

### 1. Places: the walls are re-read cell by cell
- **What:** every "how far is the wall?" question reads up to 27 cells (`Sim/SolidSpace.cs:167`). A distance with a direction needs seven of those, so 189 cells (`:269`, `:284`). Pressing one insect segment or foot onto a wall takes one to five distances (`:296`; `Rigs/CrawlRig.cs:135`, `:240`). Each animal foot looks for the floor, about 350 cells (`:314`; `Rigs/LeggedRig.cs:181`, `:263`).
- **Tried to disprove:** each cell's answer is already remembered (`Places/PlaceFauna.cs:289`, whose comment notes the 27 reads). The 27 reads, and two layers of calls for each, are not.
- **Root fix:** remember, for each cell, which of its 27 neighbours are solid or sloped, as one value. A broken block clears its neighbours'. Same maths, same answers. It serves moving, posing and straight-line checks together.
- **Not covered:** caves use the planet's own ground (`PlaceFauna.cs:743`), so they gain only from finding 4.

### 2. Unseen or unchanged bodies are redrawn every frame
- **What:** `View/CreatureView.cs:617-619` sends every bone to the engine one call at a time (`:353-354`) for any shown body under 60 m, every drawn frame. There is no check that the pose changed or the body is in view. A sleeping animal behind you is resent every frame; on a 120 Hz screen each pose is sent twice.
- **Tried to disprove:** the resend is needed while a body is easing between steps, and the pose itself must go on near you, because shots and bites are judged on it. Neither needs bones sent for a resting body, or one you can't see. In places, bodies out of sight are already skipped.
- **Root fix:** use the town people's rule for every body: only if in view (or its shadow is), less often by distance, caught up on return (`Places/Town.cs:1755-1791`). Add "only if the pose changed or is easing".

### 3. Dead creatures are never put to rest
- **What:** only the living can sleep (`Sim/WildSim.cs:859`), and bodies last an hour, up to 150 (`:987`, `:990`). Each is still moved every tick and posed as if alive (`:925`).
- **Tried to disprove:** far bodies are posed only every 12th tick, and in an ordinary walk there are few. It bites after long fights.
- **Root fix:** once settled, a body rests until something touches it or the ground under it changes. Town people already do this (`Town.cs:823-834`), and the signal for changed ground exists outdoors (`Sim/Locomotion.cs:121`).

### 4. Still creatures do the full moving and posing
- **What:** standing still, `Sim/Locomotion.cs:218-257` still checks footing, trees, other bodies and buildings, some twice. Indoors, `Sim/Crawl.cs:185` does the same against walls and furniture.
- **Root fix:** a body at rest on ground that hasn't changed, with nobody pressing on it, keeps its place and footing. It breathes and looks about at a lower rate.
- **Cost to the owner:** up close this could show, so near bodies should keep full posing unless timing says otherwise.

### 5. Open country is searched for buildings cell by cell
- **What:** each time a walker thinks about a goal, it walks the straight line in 1 m cells asking each whether anything is built there (`Sim/Brain.Paths.cs:45`, `:227-243`). Each question goes through every standing place and every base (`Surface/WildlifePatch.cs:606`, `:1024`). The window forgets its answers on every call (`Core/NavGrid.cs:120-129`).
- **Root fix:** one early answer, "nothing built anywhere near this line", then keep the cells until something built changes. **Do it inside T4.9**, which replaces this grid and the base box.

### 6. Keeping bodies apart
- **What:** `Sim/PersonalSpace.cs:68-186` rebuilds its index six times a tick and always runs four passes, even when nobody touches. The last pass only measures the worst overlap. Sleeping animals are included (`WildSim.cs:741`). Towns use the same code.
- **Root fix:** start only from awake bodies, stop when a pass moves nobody, and take the worst overlap from the last pass.

### 7 to 9. Smaller
- **7:** `Surface/CreatureBodies.cs:140-184` rewrites every collision shape's place and layer each tick, changed or not. Write only changes.
- **8:** outdoors a tick may run six searches (`WildSim.cs:142`) with no limit on their total size. Indoors has one (`:151`). Share it.
- **9:** a sleeper's position is asked of the engine on every read (`Surface/DeepSite.cs:540`); every creature is checked against every person each tick (`DeepSite.cs:69`, `Locomotion.cs:481`); every town scans every creature for holds (`Town.cs:788`); everything is checked for being inside walls in one tick each second (`WildSim.cs:956`).

## Two things to know before anyone optimises

- **The "insects cost 10 ms" figure overstates the game.** That test (`prototypes/slice/tests/OccupantTest.Dark.cs:120`) steps every insect and skips the game's remembered cells. The game steps only the nearest 8 a place. **[read]** Re-time it in the real game.
- **The hiding T7.45 must remove is today's main saving [estimate].** 8 insects a place and 24 harmless animals outdoors are stepped; the rest in view are hidden (`DeepSite.cs:82`, `WildlifePatch.cs:279`) **[read]**. Findings 1, 2 and 4 should land before or with T7.45, or its cost comes back.

## Already good, leave alone [read]

Staggered thinking; cheap checks before sight lines; collision rays only near; light remembered; far and unseen creatures stepped less; one mesh a body, with cheaper far versions; path searches reuse their memory; town routes found on a worker; fleeing herds already share a goal. Moving rigs to worker threads was tried and saved under 0.3 ms **[measured, playtest-list.md:919]**.

**Other AI:** by their code, fish and the one trading ship look negligible, and space creatures are only in tests. I found no self-aiming turret in the code.

**Duplicated code:** three separate "who gets posed this frame" rules (`CreatureView.cs:617`, `DeepSite.cs:422-460`, `Town.cs:1757`). Finding 2 should leave one.

## What the job should time first

The split timers exist (`WildSim.Profile`: thinking, moving, rigs; also `ViewMs`, `LastApartMs`, `Town.LastPoseMs`). Use one seed, before and after, on the owner's settings and min spec.

1. **Full place and tall tower** (`PlacePerf`): count cell reads a tick, split by moving and posing. *Finding 1 drops down the list if posing plus moving is under a third of the step.*
2. **Herd outdoors, standing still** (`PopRoute` split): time `ViewMs` facing the herd, then facing away. *Finding 2 drops if facing away already costs almost nothing.*
3. **The same herd grazing, then walking.** *Finding 4 drops if grazing is already much cheaper.*
4. **A place after 50 kills, against before.** This settles finding 3.
5. **Open country, then beside a town and a base:** thinking time for the same animals. This settles finding 5.
6. **Town crowd** (`CrowdTest`): posing a person was about 78 microseconds **[measured, playtest-list.md:923, about 13 Nov]**, before people out of view were skipped. Re-time it; it may still be the largest town cost, and T7.45's played clips are its fix.
7. **Every timing again with the hiding switched off**, since T7.45 removes it.

## Not read

Human body posing in detail, flying and swimming, attacks, worm masses, Husk and folk decisions in full, most of town fighting, flora. Drawing cost on the graphics card was not assessed; an older entry says the card was mostly idle (playtest-list.md:532).
