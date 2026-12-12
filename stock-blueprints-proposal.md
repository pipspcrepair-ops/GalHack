# Stock blueprint library: proposed task (draft)

*Draft, 11 Dec 2026, for Planning to place. Design only: nothing is built until T7.34's final sizes (owner, 12 Dec) and T7.38's shapes are applied. The owner answered its one question on 12 Dec, and Planning settled the rest (placed as T7.39).*

## What the docs set

- **The starter set** (owner, 8 Nov; playtest-list.md, "Blueprints tab"): the Skiff, a hover rover, a light fighter and a shuttle; a starter base, a hover tank, a hauler and a small capital ship. All are built from blocks that exist, as data files. They live in the menu, never on the toolbar, and nothing in the early game steers toward them (DESIGN.md 11, "A nice-to-have, not a core feature").
- **Replace, don't convert** (owner, 12 Nov; one-metre-grid.md 6): designed fresh on the 1 m grid. Ceilings 3 to 4 m, 4 m preferred (DESIGN.md 12, "Ceilings"); command chairs at proper size; standard doors. There are no cockpits: a craft is flown from its command chair (owner, 12 Dec: "Cockpits, let's scrap them entirely").
- **Every opening a body passes has full head height** (owner, 14 Nov: "The floor opening to the bridge up the stairs is so narrow that I have to duck to get through").
- **Shapes close the corners** (owner, 14 Nov: "Wouldn't it make sense to have corner pieces that fit in these places???"; "shouldn't this be a ramp??? Those steps are far too high to serve as stairs").
- **Floors are never thin blocks**, in blueprints too (DESIGN.md 12).
- **Nothing bespoke** (owner, 7 Nov): build the rules, not the one-off.
- **Emitters clear of foot traffic** (owner, 12 Dec; T7.42): thrusters, generators, warp drives and fold drives give off radiation while they are on, stronger and further with their size. "When we have radiation coming for those components, the POI should be aware so it knows that the procgen musn't place radiation emitting components in foot traffic areas." Every emitter sits in its own plant room, bay or on an outer face, and its reach is kept clear of foot-traffic cells: corridors, rooms people use, stairs and doors. On a craft that means an engine bay or the hull's outer faces, never beside the command chair, a bunk or a corridor.
- **Orientation** (owner, 10 Nov: "the generators keep on messing up orientation"): one facing rule for every directional block, checked over generated places and the stock blueprints (#259).
- **Form figures**: ship-forms.md, "What Empyrion's ship blueprints show". Empyrion's stock player ships fill 23 to 33% of their bounding box, push on all six faces, put lift above its opposite, and seat the pilot at about 0.7 of the length.

## What is wrong today (test-build fa482a92)

- **17 files in five prototypes:**
  - slice has 9: the starter set of 8, plus `pod`;
  - physics-sandbox has 3: `barge`, `tender`, `pad`;
  - capital-base has 2: `bastion`, `prospector`;
  - manufacturing has 2: `workshop`, `wreck`;
  - building has 1: `lancer`.
  
  Only the starter 8 are the library. The rest are older prototype craft and test props.
- **The library is written by a test.** Each design is a hand-placed C# function in `slice/tests/BlueprintSet*.cs`, written through `Designer`, and `BlueprintTest --write` regenerates the files. Game data has its home in a test, and each craft is a one-off, which goes against "Nothing bespoke".
- **The look pass never ran.** The 13 Nov list left it open ("the Outpost and Frigate are plain painted boxes ... far from the design's chunky, asymmetric, boldly painted hulls"). 3e0378de fixed the head room only. Lancer, Bastion, Workshop and Pad use no shaped blocks at all, and only 8 shapes exist.
- **Several read as bricks.** Bounding-box fill, measured from the files, against Empyrion's stock band of 23 to 33%:

  | Blueprint | Fill |
  |---|---|
  | Hauler | 46% |
  | Rover | 46% |
  | Tank | 45% |
  | Lancer | 41% |
  | Skiff | 38% |
  | Prospector | 38% |
  | Dart | 16% |
  | Frigate | 28% |
  | Shuttle | 23% |
  
- **No orientation check** covers the stock blueprints (#259, OPEN).
- **Listed 13 Nov, not re-checked since:**
  - grass pokes through the Outpost's floor;
  - the Workshop's hall is dark;
  - `pod.gbp` is loaded by no code;
  - the Lancer has no gyro or pads.
- **Sizes and shapes are about to change.** T7.34 step 2 already says "every stock blueprint is refitted so it still builds and flies", and T7.38 adds about 100 shapes and moves the stairs. A refit now and a redo after would do the work twice.

## Proposed task: the stock blueprint library, from rules

**Runs after** T7.34 step 2 and T7.38 step 2 (Planning, as T7.39). It doesn't wait on F13: the designs are hand-made (owner, 12 Dec).

**Builds:**
1. **One home.** The library's files sit in one shared data folder that `BlueprintLibrary` loads. The nine non-starter craft leave the library: test props move to the tests that use them, and any that nothing loads are deleted (Planning; owner, 2 Dec). No test writes game data.
2. **Hand-made, by role rules** (owner, 12 Dec: "Hand-made"). Each stock craft is a role (Skiff, rover, light fighter, shuttle, starter base, hover tank, hauler, small capital ship), designed by hand through `Designer`. The roles share one set of rules (rooms, openings, the command chair's place, thrust faces, fill band) that every design is built to and checked against, not one function per craft.
3. **T7.34's refit folds into this task.** The library is redone once, at the final sizes and with the approved shapes, instead of being refitted now and redone later. From T7.34's table (12 Dec):
   - thrusters 1×1×2, 2×2×3, 3×3×5, 4×4×7, 5×5×9, nozzle end square; each face takes the largest that fits, since output follows volume ("it makes more sense to use bigger thrusters than a lot of little ones");
   - one command chair (1×2×3) and no cockpit parts;
   - landing gear and seats in styles, one tier;
   - weapons in their own shapes, per weapon.
4. **Rooms furnished from T7.40's living list.** Quarters, washroom, galley and the rest meet its "What each room needs", in styles picked by hand per craft.
5. **The 13 Nov leftovers**, each checked against the code first, and closed if still open.

**Proof:**
- **Forms first** ("Styles change the form"): a greyed sheet of the eight roles, each from three views, to the owner before any paint.
- **Standards over every stock design:**
  - rooms 3 to 4 m clear;
  - full head height at every opening a body passes;
  - doors at the standard sizes;
  - chairs a body visibly fits;
  - floors are solid blocks;
  - no foot-traffic cell inside a running emitter's reach (T7.42's check, once it exists; the layouts follow the rule now).
- **Form figures inside Empyrion's stock bands:**
  - fill 15 to 35%;
  - thrust on all six faces;
  - lift at least its opposite;
  - the command chair at 0.6 to 0.9 of the length.
- **Closed corners:** no open notch where a listed shape fits, and no stair of whole 1 m cubes. The count must be 0.
- **Orientation:** 0 wrong-facing blocks by kind (#259's check, run over the library).
- **Flies its route:** every craft takes off, hovers, brakes and lands (BlueprintTest's route), on fresh seeds and different world kinds. The Frigate's hangar still takes the Skiff.
- **Costs rise with role:** the Skiff stays the cheapest flyer.

## Settled

1. **Hand-designed or generated** (owner, 12 Dec): "Hand-made". The starter set is designed by hand through `Designer`, held to the role rules and the checks above. It is not rolled by F13's generator, so the task doesn't wait on F13.
2. **The refit** (Planning): T7.34 step 2's blueprint refit folds into this task, so the library is redone once.
3. **The nine non-starter craft** (Planning): they leave the library. Test props move to their tests, and anything nothing loads is deleted (owner, 2 Dec).
4. **Order** (Planning): T7.39, straight after T7.34 step 2 and T7.38 step 2.
