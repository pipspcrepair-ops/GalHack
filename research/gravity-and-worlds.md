# How high and low gravity affect a world's land and climate (18 Dec 2026)

Asked by the owner: "how high vs low grav will effect world formation and climate"; "it would stand to reason that in low-grav worlds, there's higher chance of 900m mountains"; "but what of moon like planets than?"; "what's different between the moon and our planet? No tectonics?"
**Read** = seen in code (origin/main 8f3aa345a) or docs. **Worked out** = a sum on paper from the code's own formulas. **My reading** = judgement. **To be cited** = textbook physics from memory. Nothing was built or run. Files without a path are in prototypes/planet-generator/src/Gen/.

**Still to do:** nothing; every point is answered.

## 1. Short answer

1. **Gravity shapes no land today, and no weather.** It should feed five things a player can see: how low clouds hang, how tall the rare great peaks are, how wet and dry sides of ranges differ, how tall plants grow, and how moons' craters look.
2. **Heavy worlds are the normal case, not the rare one.** By the size and air odds, about 72% of planets with air are 2.2 or 5 g, and only about 1 in 250 is 0.2 g. So work on clouds, rain and plants for heavy worlds is seen often. The same work for light worlds with air is almost never seen.
3. **Light worlds are moons.** 95% of 8 km worlds have no air. The owner's point (tall peaks on light worlds) only shows in play if airless moons get high ground of their own kind.
4. **Moon against Earth: "no tectonics" is most of it.** A moon has no young folded ranges, and no rain or ice to carve what it has. Impacts and old lava made its high ground, so it is broad and rounded.

## 2. What is settled, and not repeated here

0.2, 1, 2.2 and 5 g by size alone; sea-level air by size; air thinning with height scales with gravity (ruled, **not built**: one 2,206 m figure on every world, WorldRules.cs:67); cloud and dust height go inversely with gravity (ruled, not built); thin air needs stronger wind for dust, low gravity lets it hang higher and longer (dust storm row); lapse 25 to 30 degrees per km on every world; no cities of towers on heavy worlds, taller buildings on light ones; plants lean squat on heavy worlds (DESIGN.md:362); 900 m land ceiling, 1,060 m orbit line.

## 3. Which gravities worlds really have (read)

| Width | Gravity | Share of planets | No air | Air thickness | Share of planets **with air** |
|---|---|---|---|---|---|
| 8 km | 0.2 g | 5% | 95% | 0.4 to 0.7 | 0.4% |
| 16 km | 1 g | 40% | 60% | 0.75 to 1.2 | 27% |
| 32 km | 2.2 g | 50% | 25% | 1.1 to 1.7 | 64% |
| 64 km | 5 g | 5% | none | 1.6 to 2.4 | 9% |

From PlanetSpec.cs:143-153 and 335; the last column is worked out, not counted on rolled systems. Moons roll the same odds among sizes smaller than their parent, so 8 km bodies are met more often as moons.

## 4. Where gravity is read today

| Reads it | Where |
|---|---|
| Falls, jumps, thrust, creatures, falling wreckage | SurfaceZone.cs:355 sets the pull; everything physical follows |
| Fold crystal on heavy worlds, warp materials on airless ones | Deposits.cs:110 |
| Airless heavy worlds may take the metal look | Archetypes.cs:190 |
| Ground of airless heavy worlds is ironstone, not regolith | BiomeRules.cs:147 |
| Swamp trees stand on bare stilts under half a g | shared/Flora/Core/Herbarium.cs:564-565 |
| **Land shape, climate plan, rivers, ice, dunes, clouds, rain, dust, plant height** | **nothing** |

Two stand-ins set by look, not by gravity: the metal look's craters are 0.55 as deep, "shallow under the pull" (Archetypes.cs:420), and an updraft carries 9.8 m/s2 of your weight on every world (prototypes/weather/src/Forces/ForceModule.cs:82, 241), so storms lift less on heavy worlds only by accident.

## 5. One table carries it

Beside `PlanetSpec.Gravities`, the two factors the alien-structures study already set for buildings (floorplan-refs/20, rule 21). No new job.

| | 0.2 g | 1 g | 2.2 g | 5 g | For |
|---|---|---|---|---|---|
| **Broad** (1/g, held between 0.35 and 2.5) | 2.5 | 1 | 0.45 | 0.35 | crater form, cone size, cloud height, dust height, ice thickness |
| **Thin** (g to the power -1/3) | 1.7 | 1 | 0.77 | 0.58 | spires, rock towers, plants |

**How tall can land stand?** Rock crushes under its own weight at a height that goes as 1/g: about 9 to 10 km on Earth, 22 km on Mars at 0.38 g (to be cited). Our 1 km stands for 4 to 5 km (the lapse ruling). So the limit in our metres is about 2,260 / g: **over 900 m at 2.2 g (1,030 m), and 450 m at 5 g.** My reading: the fixed ceiling already does gravity's job everywhere but on 5 g worlds.

## 6. Mountains: three facts together

**Is high ground pushed up?** Activity (faults or none; the faults job). **How tall can it stand?** Gravity. **Carved sharp or left round?** Air and liquid. The record holds all three (`Activity`, PlanetSpec.cs:210; `GravityScale`; `Airless` and `Sea`). Activity is rolled evenly from 0 to 1 today and read only for molten ground, so "quiet" does not exist until the faults job makes it.

| | Air and liquid | No air |
|---|---|---|
| **Has faults** | Earth: carved ranges, sharp crests. Great peaks by gravity (6.1) | Hot or squeezed moon (Io): volcanoes and raised blocks, broad, uncarved. The one airless kind that may near 900 m |
| **Quiet** | Old land (the Appalachians, Australia): worn ranges, low and rounded; gravity hardly matters, wear sets the height | The Moon: crater and basin rims, old highland, flat lava plains. No ranges (6.2) |

**What a quiet world should have** (the "placed as today" line is not a ruling). Keep it to one switch, "has at least one fault line":
- **Quiet with air:** range regions stay where the generator puts them, but worn: `MountainHeight` x 0.5, `SummitHeight` 0, no knife crests (6.2's rounding). Roughly 250 to 350 m tops.
- **Quiet, no air:** no range landform at all; its share goes to cratered highland, plus the ring in 6.2.
- **Changes today:** none until the faults job gives worlds zero. Then each quiet world with ranges gets lower, rounder ones. Most regolith moons (about two in three by their landform odds, worked out) lose a 190 m range they have now. **Missing number:** how many worlds are quiet. Small bodies cool first (to be cited), so small worlds should lean quiet, unless a giant's tides heat them.

### 6.1 Great peaks by gravity (worlds with faults and air)

**Today** (read): height over a range = massif (0.3 x `MountainHeight`) + `MountainHeight` x ridge squared + `SummitHeight` x ridge cubed, the last only where the range is at 90% or more of full strength (`core`, TerrainModel.cs:358) and a 2.6 km swell is over 0.2 to 0.55 (`_summits`, :360). Land over 720 m is bent toward 900 m and never reaches it: it takes 950 m of sum to show 850 m (worked out).

| Number | Rule | 0.2 g | 1 g | 2.2 g | 5 g |
|---|---|---|---|---|---|
| Swell gate start, full | 0.2 and 0.55, plus 0.1 x log2(g) | -0.03, 0.32 | **as today** | 0.31, 0.66 | 0.43, 0.78 |
| Share of range core over the gate start (rough; from an assumed spread of the noise) | | 54% | 26% | 16% | 8% |
| `SummitHeight` | x g to the power -1/4 | x1.5 | x1 | x0.82 | x0.67 x 0.5 |
| `MountainHeight` | x smaller of 1 and 2.5/g | x1 | x1 | x1 | x0.5 |

- **The chance is carried by the gate, not by height.** Adding more height only squashes tops against the ceiling (a sum of 1,110 m shows 879 m, 1,285 m shows 892 m), which makes flat tops. So on light worlds cap the sum at about 1,050 m: on the meadow look that allows x1.15, not x1.5; on lower looks the full x1.5.
- **2.2 g is half of all planets.** Ordinary ranges there must stay at 500 m; only great peaks get rarer and a little lower. This also keeps the owner's "our mountains don't seem to get very tall" from getting worse.

**Can small worlds fit them?** (worked out) The full-strength strip is there but thin, about 110 m each side of the spine on an 8 km world, against 190 m at 16 km and 530 m at 32 km. Range half-width is held at 550 m on 8 km worlds (LandformLayer.cs:534). A 900 m peak on 150 m ground rises 750 m:

| | Half-width | Mean slope of the peak's side |
|---|---|---|
| 8 km as today | 550 m | 54 degrees: a wall |
| 16 km | 727 m | 46 |
| 32 km | 1,454 m | 27 |
| 8 km, half-width 800 m | 800 m | 43: steep but mountain-like |

So on 0.2 g worlds raise the half-width from 550 to 800 m and cut the foothill band from 2 to 1.5 widths. One range is then 2.4 km wide on a map 4 km north to south. That is all there is room for: **one great massif, not a chain.**

**The test** (GenTest.Heights). It doesn't judge each world: it pools all worlds, 16 km and 32 km only (four to one), so 0.2 and 5 g are never checked (read). Split it by gravity, 20 worlds with air and ranges each:

| | 0.2 g | 1 g | 2.2 g | 5 g |
|---|---|---|---|---|
| Mountain land over 600 m | more than 1 g's, at most 15% | at most 4%, as today | no more than 1 g's | under 0.5% |
| Usual range tops | 380 to 700 m | 380 to 620 m, as today | 380 to 620 m | 200 to 400 m |
| Worlds with a peak over 850 m | most of the four | rare | rarer | none |

Plus: nothing over 900 m; no summit with a flat top over 60 m across. It fails if gravity is ignored, as all four columns then match. The 15% and the 5 g tops are first guesses to set on proof maps.

### 6.2 Moon-like worlds (no air)

**Why they are low today** (Archetypes.cs:384-389): nothing ever wore them down, their swells are "broad and few", and their relief under a few hundred metres is meant to be craters, as billowed hills "read as dunes". DESIGN.md:692: every airless body is a moonscape of craters, mare and highland unless it has its own heat. Both fit the real Moon. Keep them.

**What makes high ground there:** rims of great basins (the Moon's Apennines, about 5 km, are one), old highland, central peaks, sometimes a volcano. Five real km is over 1 km of ours, so a moon's mountain may truly near 900 m. Its sides are 15 to 30 degrees and rounded (to be cited).

**What the crater code makes today** (worked out from TerrainModel.cs:689-752, fresh craters):

| | Biggest radius | Depth | Rim | Central peak | Most rim to floor, any size |
|---|---|---|---|---|---|
| Regolith | 1,020 m | 184 m | 46 m | 101 m | 229 m |
| Icy | 600 m | 70 m | 18 m | 39 m | 88 m |
| Metal (heavy) | 720 m | 71 m | 18 m | 39 m | 89 m |

**Should the low-gravity peak rule apply? No.** It raises knife ridges, which need rain and ice. Keep `SummitHeight` 0. Central peaks are no answer either, and here the common guess is backwards: low gravity gives deeper, plain bowls with **fewer** central peaks; high gravity gives shallow craters with flat floors and peaks. The change-over size goes as 1/g: about 2 to 4 km wide on Earth, 15 to 20 km on the Moon (to be cited).

**Change these:**
1. `ComplexFrom` and `ComplexBy` (TerrainModel.cs:689) x the broad factor. At 0.2 g the biggest crater becomes 254 m deep with a 57 m rim; the deepest rim to floor goes from 229 to 332 m. At 1 g nothing changes. Then the metal look's own 0.55 goes: gravity does it.
2. **One basin ring per airless world:** the spine of its ranges follows an arc of the biggest crater's rim, instead of a belt line. Height from `MountainHeight`: 190 m at 1 g, x2 at 0.2 g (380, about 500 with the massif). Over an 800 m half-width that is 32 degrees: steep enough, not a wall.
3. **Round its crests:** where there is no air, ease the ridge's crease (one smoothing term in the range's ridged noise), no summit term.
- **How tall it reads:** 500 m over the plain, 700 to 750 m over the basin floor. Airless ground is also lifted by the deepest crater (PlanetGenerator.cs:59), so tops may read 750 to 900 m on the map. The lift grows with deeper bowls, so the ceiling is checked again.

**A moon with air** (1 in 20): an ordinary light world; 6.1 applies. **A moon with its own heat** (lava or ice look without air): `VolcanoHeight` (470 m) x1.5 at 0.2 g, base widened as much. Mars's Olympus Mons is the model: low gravity grows a broad, huge volcano. This is the true road to 900 m without air. An icy one stays low: warm ice sags.

**Check, 20 fresh airless worlds at 0.2, 1 and 2.2 g:** deepest rim-to-floor falls from light to heavy; the highest point of quiet ones lies on the ring or a rim, 400 m or more above the plain at 0.2 g; mean slope of the ring 20 to 35 degrees; no central peak in bowls under the change-over size; quiet ones have no belt ranges.

## 7. Every effect

Light = 0.2 g, heavy = 2.2 / 5 g, against 1 g. Sure: A = well-known physics, B = fair, C = guess. Formulas are to be cited unless a source is named.

### Land

| Effect | Way and size | Sure | Verdict, and the check that fails if wrong |
|---|---|---|---|
| Great peaks, ranges | 1/g limit; part 6 | A | **Use:** 6.1 |
| Cliffs, plateau and canyon walls | Limit 1/g: about 320, 145, 65 m of ours at 1, 2.2, 5 g | B | **Simpler:** only 5 g is near it (steps are 55 to 85 m, canyons to 190 m); falls out of halving 5 g relief |
| Spires, rock towers | Thin factor | B | **Use:** median spire height falls with gravity |
| **Loose rock's rest angle** | **Does not change:** gravity pulls it down and holds it on alike. Low-gravity tests differ by a few degrees both ways | A | **Drop.** Scree, dune faces, fans and gravel deltas keep their angles |
| Rubble | Same angle; amount follows frost and cliffs | B | Drop |
| Craters | 6.2. Width for the same hit goes as g to the -0.2: x1.4, x0.85, x0.7 | A | **Use** the form; drop width |
| Volcanoes, cones | Height 1/g; thrown cinders land in a ring 1/g as wide | B | **Use:** cone width and height x broad factor. Check: median cone by gravity |
| Lava flows | Thickness 1/g | B | Drop: we have no flow shapes |
| Dunes | Size follows air and grain, not gravity; same steep face | B | **Drop.** Sand needs wind x0.6, 1.25, 1.6 to move (below) |
| River speed | About g to the 1/3 to 1/2: x1.3 to 1.5, x1.7 to 2.2 | A | Drop: no current in play that I found |
| River width, bends | Width g to the -1/5: x0.85, x0.7. Bend length in widths: no change | B | Drop: too small to see |
| What a river can move | **Does not change** for a given depth and slope | A | Drop |
| Waterfalls | Same height; water falls root-g faster | A | **Use:** falls and spray take the world's pull, not a fixed 9. Check: fall time of a 40 m fall |
| Deltas, fans | Angles the same | A | Drop |
| Glaciers | Thickness = 100,000 Pa / (917 x g x sine of slope): 111 m on a 1 in 10 slope on Earth, so **about 27 m of ours** | A | **Use, in the ice job:** its missing number. x broad factor: 12 m at 2.2 g |
| Caves, arches | Spans wider on light worlds | B | Drop for now: one cave width everywhere, no cave job, and places stand over caves |
| Waves | Height wind squared / g | A | Drop: the sea has ripples only, no swell |

### Air and climate

| Effect | Way and size | Sure | Verdict and check |
|---|---|---|---|
| Air kept, pressure, liquid water | By size, ruled; boiling follows thickness (Liquids.cs:23) | A | Done |
| Air thinning with height | Halves every 1,530 / g m: 695 m at 2.2, 306 m at 5 g | A | Ruled; not built |
| **Cooling with height** | Dry air cools as g: 2.2 and 5 times faster | A | **Drop.** The ruling is one figure, and at 5 g our peaks would be 60 degrees colder |
| **Cloud height and depth** | 1/g. Today base 600 to 650 m, top about 1,000 m everywhere (Atmosphere.cs:77-83) | A | **Use:** x broad factor: base about 290 m at 2.2 g, 230 m at 5 g, depth 90 to 160 m. Light worlds keep today's (the orbit line is in the way) |
| Rain shadow | Damp air lies low, so ranges block more: share blocked = 1 - exp(-range height x g / 480 m). A 500 m range: 65%, 90%, 99%; 19% at 0.2 g | B | **Use in the climate plan:** lee against windward moisture differs more at 2.2 than at 1 g |
| Raindrops | Smaller on heavy worlds, so top speed hardly changes | A | Drop |
| Snow, ash, dust falling | Root of g / air: x1.25, x1.6; x0.6 light | A | **Use:** one factor on particle speed, if cheap |
| **Wind speed** | **Little change:** air is pulled harder but lies in a thinner layer. Heat contrast, spin and air thickness set wind | B | **Drop "heavy means windy".** Storm strength too |
| Cold air draining down valleys at night | Root-g: x1.5, x2.2 | B | Use in part 1's second half |
| What wind can lift or push over | Push by air thickness (ruled), weight by g | A | Physics does it, but see part 4 on the updraft |
| Wind needed to raise dust | Root of g / thickness: x0.6, 1.25, 1.6 | A | **Use in the dust row.** It has thin air; heavy worlds are missing. Check: same wind, same dust, fewer storms at 5 g |
| Dust height, time aloft | 1/g | A | Ruled; row has it |

## 8. What a player notices

- **On heavy worlds (most worlds with air):** a low lid of cloud with mountain tops standing out of it; sharp green and brown sides to ranges; squat trees; falls that drop hard; thin air near the tops. On 5 g, lower land, and air that gives out by 325 to 500 m.
- **On light moons:** deep clean bowls, one broad ring of mountains, tall spires if they have any, leaps and slow falls (already built).
- **Landing and building:** more craters too steep to land in on light moons; their plains are unchanged. Low cloud hides ground on heavy worlds, so a base of 290 m needs about 100 m clear over high plains, or it lies on them as fog. Half-height land on 5 g helps ships that can hardly climb.
- **Roads:** slopes don't change, except fewer steep climbs on 5 g.
- **Places already ruled by gravity** (towers, stairs, squat-landers, fold crystal): unchanged.

## 9. Ranking, sentences, choices

| Rank | Effect | Gain | Cost | Risk |
|---|---|---|---|---|
| 1 | Cloud height by gravity | High, 7 in 10 worlds with air | S, in a ruled row | Low cloud over high ground |
| 2 | Plant height by gravity | High, same worlds | S | Low |
| 3 | Moons: crater form, basin ring, rounded crests | High, nearly every light world | S to M | Ceiling, landing room |
| 4 | Great peaks by gravity; worn ranges on quiet worlds | Medium: rare sights, but landmarks | S to M | Flat tops, one-massif fit |
| 5 | Rain shadow by gravity | Medium | S | Low |
| 6 | Spires and cones by gravity | Medium, some worlds | S | Low |
| 7 | Ice thickness formula | Fills a missing number | none | Low |
| 8 | Dust lift, snow speed, fall spray | Low to medium | S | Low |

**Sentences to add**

1. **F11's core split:** "Beside `PlanetSpec.Gravities`, one table of two factors: broad 2.5, 1, 0.45, 0.35 and thin 1.7, 1, 0.77, 0.58. Spires and rock towers read the thin one, craters' change-over size the broad one; the metal look's `CraterRelief` goes."
2. **Faults, mountain belts:** "Great peaks by gravity: the swell gate moves by 0.1 x log2(g), `SummitHeight` x g^-0.25 held under 1,050 m on light worlds; 5 g ranges halved. Cone size reads the broad factor. GenTest.Heights is split by gravity."
3. **Faults, quiet worlds:** "A world with no fault line and air has worn, round ranges at half height and no great peaks; with no air it has none, and its high ground is craters and one rounded ring on its biggest basin."
4. **One climate plan:** "A range blocks 1 - exp(-height x gravity / 480 m) of the damp air crossing it, so heavy worlds have drier lees."
5. **Weather from a world's facts, part 2:** "Cloud base and depth take the broad factor, never above today's figures: base about 290 m at 2.2 g and 230 m at 5 g, kept at least 100 m over the ground below."
6. **Dust storms:** "Lifting wind goes as the root of gravity over air thickness: 0.6, 1, 1.25 and 1.6 times by size."
7. **Ice:** "Ice thickness is about 27 m at 1 g on a 1 in 10 slope, thicker as the slope eases, times the broad factor."
8. **Waterfalls:** "Falling water and spray take the world's own pull."
9. **Whichever row builds DESIGN.md's plant height lean** (I found none): "Plant height takes the thin factor; giants stay giant."

**For the owner to choose**

1. **Quiet worlds:** worn old ranges where there is air, none on moons? (I'd say yes.)
2. **One ring of broad mountains on cratered moons?** (I'd say yes: nearly all light worlds are moons, so this is where "taller on low gravity" would be seen.)
3. **5 g worlds with land about half as high?** One planet in twenty. (I'd say yes; leave 2.2 g alone.)

**Least sure of**

1. How often great peaks clear the gate: the noise's spread is assumed. Count peaks over 850 m on 20 worlds of each size first.
2. Whether a 43 degree massif on an 8 km world looks right, or leaves enough open ground.
3. The crater ring on so small a map: how it meets the crater's own rim.
4. Cloud at 290 m over high plains.
5. How many worlds should be quiet: no source yet.
6. Figures marked to be cited, above all the Moon's slopes and the damp air's 480 m (2 km scaled).
