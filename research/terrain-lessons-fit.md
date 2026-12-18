# Can the terrain lessons be used by the world generator? (18 Dec 2026)

Asked by the owner: "no good if these lessons can't be used in the procgen"; then "weather ties into terrain, so that should be accounted for too" and "moisture, temperature, has big impacts in terrain and climate".
**Read** = seen in code (origin/main 8f3aa345a) or docs. **My reading** = judgement. Nothing was built or run, so every time cost is an estimate. File names without a path are in prototypes/planet-generator/src/Gen/.

**Still to do:** nothing; every lesson is answered.

## 1. Short answer

Yes, most can, but not as the job rows describe them. Banks and wetlands worked because each became a number stored per map cell, or a distance from a traced line. The same two tools carry valleys, bends, falls, fans, deltas, bowls and glaciers. Pure position rules, which the generator already has, carry ice plains, dunes and bars off the coast. Simulations (water drops, grains, growing bends) are not needed.

## 2. What the generator is, which decides most answers

1. **Land is a pure function** of place, seed and spacing (`TerrainModel.Elevation`). At every scale it is read through one funnel, `SurfaceSampler.Sample`; nothing outside the generator calls the bare function except tests (read).
2. **Rivers come after the land** (PlanetGenerator.cs:104) and change it only within 70 m of their channel (SurfaceSampler.cs:31, 237), with one shape of side. The map itself only drops 1 m under them (Hydrology.cs:129). So no valley was made by its river; rivers only find low ground that noise made.
3. **Two ways to add shape that depends on something worked out later** (both in use): a value per 32 m cell, blended between cells (`WaterTable`); a traced line looked up by distance (`River`, 128 m buckets). My reading: broad shapes (over about 60 m) belong on the grid, the channel on the line. Widening the line's 70 m reach to 400 m instead would make every nearby ground sample scan many more line pieces.
4. **Cost room** (read): a 16 x 8 km map must build in under 2 s (GenTest.cs:584); nearly all of a world's minute is places, roads and streaming. A 64 km map has 2 million cells, a 16 km one 125,000. So work per cell or per river point is cheap. Work per ground sample is not, as chunks, siting and roads all ask for samples.
5. **Same on every machine:** a simulation that feeds on itself for many rounds can turn a last-digit difference in sine or power into another river. A closed formula can't. This counts against simulated bends (my reading).
6. **Saves:** any change of shape must raise the version in `GeneratorId` (shared/Terrain/PlanetTerrainSource.cs), which refuses edits made on other ground. The archetype row says no player saves exist yet, so nothing is lost now.
7. **Orbit pictures of far worlds** run the generator at 512 cells round (BodySurfaces.cs:131), so on 64 km worlds (125 m cells) they trace other rivers than the ground has. True today; bigger valleys make it easier to see. Small risk.

## 3. Weather and terrain

### 3.1 Is warmth and moisture known before the land is shaped?

**Roughly, yes; finally, no** (read). Order today:

| Step | Warmth | Moisture and rain | Wind |
|---|---|---|---|
| `TerrainModel` made, before any height | The whole sea-level field exists: it comes from the world's record alone (TerrainModel.cs:131; ClimateField.cs) | World's damp, from its water share and warmth (Liquids.cs, `Damp`) | One angle per world, within about 35 degrees of east-west (LandformLayer.cs:85-89), **for dunes only** |
| `LandformLayer`, 256 m grid | Rough warmth at rough height, ranges included (LandformLayer.cs:157-158); **thrown away after** | Rough dryness: dry belts, inland, shadow behind ranges (:161-186); kept as `_dry`, only relative to the world's mean | The shadow uses **another** wind: from the east near the equator, from the west in mid latitudes (:173) |
| Final heights (PlanetGenerator.cs:91) | | Rain for rivers = plain noise x the world's rain x the landform's figure (:97). **The rain shadow isn't in it** | |
| After heights | Final warmth (:102, Climate.cs:21) | Rivers (:104), then final humidity (:106, Climate.cs:39), then ground wetness (:107, Wetness.cs) | |
| In play | Weather reads the final field | Weather reads the final humidity | **A third wind:** a random heading, drifting at random (WeatherSim.cs:251, 399), and dust storms bring their own |

So warmth and moisture choose **which landform stands where** (`Suit`, LandformLayer.cs:753; fjords by warmth, :945), and nothing else about shape. Every bowl, valley, dune and delta is the same shape hot or cold, wet or dry; the rest of climate reaches only ground looks, plants, river numbers and wetlands.

### 3.2 The fix: one rough climate plan, made first (my reading)

Keep what `LandformLayer` already works out, as four fields on its 256 m grid, before any height: **prevailing wind, warmth before the fall, moisture, yearly rain.** Most of it is there; the new parts are keeping the warmth, one wind for all, and rain that rises on the windward side and falls in the lee (the loop at :163-179 already walks 6 km upwind from each node).

- **Shaping reads the plan** (ice, dunes, fan steepness, coast waves, rain for rivers).
- **Final fields correct it, once:** final warmth as now, from true height; final humidity = the plan's moisture + nearness to real water, in place of today's separate `baseDamp`, noise and `dry` terms.
- **No loop:** rain comes from rough ranges, rivers from rain, humidity from rivers. Nothing goes back.
- **Cost (estimate):** 31,000 nodes on a 64 km world, two dozen steps each: a few hundredths of a second.
- **What changes on existing worlds:** rivers move wherever there are ranges (more on wet sides, fewer in lees); dunes on part of each world turn round; some regions swap landform; sea level and total land don't.

### 3.3 Terrain to weather: what the coarse grid needs

| Needed | Stored? | Where |
|---|---|---|
| Height, slope | Yes | `WorldMap.Elevation`, `Slope`; already handed over in SurfaceWeather.cs:591-598 |
| Ranges that block wind | Partly: a yes/no by landform name. The smooth 0 to 1 range strength exists in `LandformLayer` and is dropped | weather.json "mountains"; LandformLayer.cs:143 |
| Sea, lakes | Yes, but the weather isn't told which is a lake (`CellFlags.Lake` exists) | Biome.cs; SurfaceWeather.cs:597 |
| Wet ground | Yes, not handed over: `WorldMap.Wetness` is made and the weather reads only humidity | Wetness.cs |
| Loose ground | Yes, a figure per biome | weather.json "loose" |
| Lasting snow and ice | Can be told from the biome; not handed over, so a grid can't cool over ice | BiomeRules.cs:86 |
| Plant cover | Yes, per biome | weather.json "forest" |

All of it is per 32 m cell, or 256 m node. A grid of a few hundred metres can average it once at load. **The 256 m plan is already the size the simulation row asks for.** Nothing in terrain blocks the weather job.

### 3.4 Weather to terrain: the long-run averages

| Lesson | Needs | Today |
|---|---|---|
| Dune direction and steep side | Prevailing wind | Own angle, one for the whole world |
| Wet and dry side of a range | Wind, range | In landform choice and humidity, not in rivers |
| Where ice gathers | Warmth, moisture | Fjords by warmth only |
| River flow | Yearly rain | World figure x noise |
| Shores that take the waves | Wind over open water | None |
| Wind-blown soil | Wind, dry loose ground | None |

**One source:** the live weather's winds must drift round the plan's prevailing wind, and its rain, summed over a year, round the plan's rain. The plan is what the simulation starts from and is pulled back to; never a second sum done from play. Bending round mountains, breezes, passes and cold air in valleys need true heights, so they are worked out after the land, on top of the plan's wind, for weather only.
**Dunes:** a dune wave must have a whole number of crests round the map (TerrainModel.cs:143-148), so its line can't follow a bending wind. Keep the one axis per world and make the plan's belts blow either way along it; dunes then flip their steep side by belt and flatten where the belts meet. A locked world's wind runs toward its star's point: there the wave runs in rings round that point.

### 3.5 Order between jobs

1. **Climate plan** (the first half of weather part 1). Before rivers, ice, dunes and coasts, all of which read it.
2. The core split and faults move ranges. The plan is worked out per world from whatever ranges there are, so nothing is redone.
3. Rivers, falls, fans, ice.
4. **Terrain-bent wind** (the second half of part 1) reads final land. It can be built early, but its proof shots are retaken after rivers and ice.
5. Weather part 2 last, as placed.

As written, part 1 makes its wind "from terrain", after heights. Dunes, rain and rivers then can't read it, and the river job would have to open it again.

### 3.6 What play shows if they disagree, and the check

Dunes with their steep side facing into every gale; a dry valley under constant rain; a river rising in a desert lee; surf on the calm shore; snow falling where no ice lies. **Today the dunes and the weather do disagree:** one has a fixed axis, the other a random heading (read).
**Check, over 20 fresh worlds with air:** run the weather for 60 days at each of 40 places. (1) Its mean wind lies within 30 degrees of the plan's at 80% of them. (2) Dunes' steep sides face down that mean wind on 90% of dune ground. (3) Places ranked by rain fallen against the plan's rain agree (rank correlation over 0.7). (4) Over ranges that cross the wind, the windward side has more river length per km2 than the lee on 80%. With today's random heading planted back, (1) and (2) fail.

### 3.7 Does the climate before the fall tell how far old ice reached?

**No, but it is the right place to measure from** (my reading). Land is already shaped under the climate before the fall (TerrainModel.cs:41), and that is right: the fall was a century or two ago, far too short to carve valleys. So:
- **Carved by ice** = where the climate before the fall, made colder by one rolled figure, has lasting ice.
- **Ice standing now** = today's climate.
- A fall that warmed a world then leaves bare, fresh valleys; one that froze it leaves snow on uncarved land. Both come free.
- The old figure can't be the fall's own shift: that is nothing on most worlds, can be cooling, and is far too recent.
- The rolled figure: 0 to about 8 degrees C colder. Earth's last ice age was about 6 degrees colder on average (from memory; the job cites it). At our 27 degrees per km, 6 degrees lowers the snowline about 220 m, which on 500 m ranges matters a great deal.

### 3.8 Warmth and moisture, lesson by lesson

| Lesson | Warmth does | Moisture does | Shape reads it today? |
|---|---|---|---|
| River number and size | Frozen: ice, not water | More rain, more and wider rivers | World-wide damp only (PlanetGenerator.cs:79, Hydrology.cs:104, 138); no frozen rivers; local rain shadow no |
| Bends against braids | Frost rubble feeds braids | Plants hold banks, so wet land bends | No |
| Valley sides | Frost: rubble, straight steep sides | Wet: soil, rounder and gentler; dry: bare steps | No |
| Fans | Frost supplies stone | Dry: steeper, bare | No |
| Deltas | Cold: thaw ponds, braids | Wet: swamp; dry: flats and salt | Barred where cold (LandformLayer.cs:978); otherwise no |
| Ice, bowls, troughs | Snowline | No ice without it | Fjords, by warmth only |
| Dunes | Little | Plants pin and round them | Region chosen by dryness **relative to the world** (:187), so a wet world can have a full-height dune sea under forest |
| Coasts | Sea ice stops waves | Rivers bring sand | No (one beach; ground look only, BiomeRules.cs:77) |
| Reefs | Over about 22 degrees C | Muddy river mouths kill them | No reefs |
| Salt flats | Hot dries faster | Only dry closed basins | Look only, on worlds whose liquid doesn't fall (BiomeRules.cs:63) |
| Rubble and soil | Frost breaks | Wet and warm rots to deep soil | No: soil depth by type (PlanetTerrainSource.cs:203) and slope; rubble blocks by cliff height (FarBuilder.cs, "Talus") |

## 4. Lesson by lesson

Each: **1** has, lacks, smallest addition · **2** place in the build, scale, cost (all estimates) · **3** what it could break · **4** numbers · **5** check on fresh worlds · **6** seen by a player · **7** verdict.
"Trace" = the point in `Hydrology.Run` after rivers are lines and before moisture, wetness and biomes.

### 4.1 River valleys (simulations file 3, "flow decides carving"; owner's stream-valley page)
1. Has: how much land drains through each cell (Hydrology.cs:70-98); one steep trench, 70 m each side (SurfaceSampler.cs:223-238). Lacks: valley floors, sides by slope or climate, any valley wider than the trench. Smallest: **a valley-height grid**: for each river point, a flat floor as wide as its bend belt, then sides at a set slope; each cell keeps the lowest; ground = the lower of land and valley. Headwaters get no floor, so a V. The same value lowers the map and the fine ground.
2. At Trace, after `RiverFit`. One value per 32 m cell, blended, so it works at every scale. Under 1 s on 64 km; one more grid read per ground sample (a few percent).
3. Siting reads map heights, so it follows. Sides come out too smooth unless the sampler's ragged term is kept. Warmth must be corrected for the depth cut (27 degrees per km). Two carvers clash: `RiverValleys` and `Canyonlands` cut their own valleys along noise lines (Landforms.cs), so the first drops its canyon term. Range height checks (GenTest.Heights) may move a little.
4. Floor = belt width (4.2). Side slope is not in any lesson: loose stone rests at about 30 to 37 degrees, from memory, to be cited.
5. Over 20 worlds, floor width grows with flow (rank correlation over 0.6); every river still falls all the way; median valley is wider on gentle stretches than steep.
6. Yes: the largest change of all, on every world with rivers, from the air most.
7. **Use, simpler form:** profile from the line. Drop particle erosion, and drop slumping as a separate step (the side slope is it).

### 4.2 Bends and belts (Fluvial p35; simulations file 4)
1. Has: a sideways noise of about 380 m wavelength and up to some tens of metres for every river alike (TerrainModel.cs:104, 985-990). Right length for a 35 m river, far too long for a 7 m one, and never wide enough. Smallest: **move the line itself** on a wave of 11 widths, swinging to the belt width, its size fading to nothing as slope rises, at joins, near another river, at source and mouth. `Distributaries` already draws such swings (TerrainModel.cs:174). The noise then goes, which gives time back on every ground sample.
2. At Trace, before the valley grid, which is laid from the bent line. Line work: well under 1 s.
3. **Cells must be re-marked:** a 40 m river swings up to 190 m, six cells off the cells marked `River`, and siting, banks, wetness, strikes and animals read those cells. Rivers must not cross (GenTest.cs:383). Roads may meet the same river twice.
4. Full S 10.9 widths, radius about 2.3, belt about 9.5 (p35, off a poor scan: check). Widths here run 4 to 40 m (Hydrology.cs:138), so belts 40 to 380 m. **Missing:** the slope where bending starts. Our rivers fall many times more steeply than Earth's (500 m ranges a few km from the sea; the steepest allowed is 1 in 7, RiverFit.cs:25), so a real threshold would leave almost none bending. It needs scaling, as the lapse was, and tuning on proof maps.
5. On gentle stretches, bend length over width has a median of 9 to 13; path over straight line above 1.3 gentle and under 1.15 steep; no crossings.
6. Yes, on most living worlds.
7. **Use, simpler form:** a formula, not grown bends. Growing them needs up to thousands of rounds and is sensitive to last digits (2.5).

### 4.3 Bed, pools, riffles and bars (river row; Structures p45)
1. Has: one round bed (SurfaceSampler.cs:224-226). Smallest: shift the deepest point toward the outside by the line's curve, and vary depth along it.
2. In the sampler, from two figures stored per line point. Fine scale only. Tiny.
3. Wading depths, bridges' footings; the bank job's slice 3 reads the same edges.
4. Pool to pool is not in the lessons (5 to 7 widths from memory; to cite).
5. Outside deeper than inside on 80% of sharp bends.
6. On foot and wading only, but at every river.
7. **Use as is.** Small once 4.2 stands.

### 4.4 Crescent lakes, course jumps, belt standing proud, raised banks (p35, 40-41, Lecture09)
1. Has: a 0.3 m lip (SurfaceSampler.cs:32) and wetlands with their own level. A crescent = a short closed line with one level and tapered ends.
2. At Trace. 3. Needs water held off the river (4.16). 4. Jumps when a belt stands its own depth above the plain.
5. No crescent touches its river; its water is level. 6. Crescents: yes from the air. A belt 1 to 3 m high over hundreds of metres: no.
7. **Crescents: use, placed by rule** beside some bends. **Belt ridge and course jumps: drop**, nobody would see them. Raised banks: keep only on deltas.

### 4.5 Braided rivers (p21; Glacial p339-351)
1. Has nothing. Smallest: a bed several times wider and shallow, with long bars raised by noise stretched along the flow, so water parts round them; **no branching lines**.
2. Sampler, per line point. Cheap. 3. More bridge length; wading.
4. Where: steep, stony (frost or bare dry land upstream), little plant cover. Relief 1 to 2 m. **Missing:** slope threshold, bed width against a single channel.
5. A cut across a braided stretch crosses three or more wet channels on most; none where plants are thick and slopes gentle.
6. Yes, on cold and dry worlds. 7. **Use, simpler form,** with ice and gravel deltas.

### 4.6 Fans where a valley opens (p30, 34)
1. Has nothing. Smallest: find where a steep line reaches flat land; raise a low cone there on the same grid as valleys, its top at the river's level.
2. At Trace, after valleys. Under 0.1 s. 3. The river must run on the cone, not under it: the cone is set from the river's level, so it holds. Good town ground.
4. Steepest at the point; wet gentler than dry. **Missing:** angles (about 1 to 10 degrees from memory) and size for a catchment.
5. Cone slope falls outward; dry ones steeper than wet; none on flat rivers.
6. From the air, along range fronts; best on dry worlds. On foot it is a slope.
7. **Use, and share it:** the steep gravel delta and the head of an outwash plain are the same shape meeting water or ice. One builder, three uses.

### 4.7 River mouths and deltas (deltas.md)
1. Has one kind (deltas.md 6). **Found now:** a delta is placed from a rough 256 m drainage (LandformLayer.cs:191, 967) that is not the world's real rivers; the test passes with 40% of deltas having **no river** (GenTest.Landforms.cs:186). Its channels are flat troughs full of sea, not rivers (TerrainModel.cs:639-641). Smallest: place it at Trace on a real mouth; grow branches as ordinary river lines that split at bars.
2. At Trace. Branches as river lines give flow, banks, reeds and water colour for nothing. Well under 1 s.
3. Sea level is set by how much land deltas and lakes add (PlanetGenerator.cs:60-73); a delta placed later adds land uncounted. At today's radius, 1.3 to 3 km, that is about 4% of a 16 km world's land; sized to its river, far less. A branching tree breaks "each river's line has one way down", so branches need their own lines from the split.
4. Front 10 to 25 degrees for gravel (p114); a bar mid-channel splits it (p124). **Missing:** size for a river, split spacing, branch widths.
5. Every delta has a real river into its point; the shares of water at each split add up; branch widths shrink; none without a river.
6. Yes: 1 to 12 a world today, landmarks from the air.
7. **Use three kinds, not seven:** (a) fan with branches, flat river, sheltered or lake; (b) gravel fan, steep or cold; (c) smooth beach front with a lagoon, where the plan's wind brings waves. **Drop** the bird's foot (needs deep water at the shore, and reads as a thin (a) from the air) and dead lobes beyond one.

### 4.8 Waterfalls and rapids (Glacial p330; owner's pages)
1. Has: cliffs rivers must cross already (plateau steps of 55 to 85 m, canyons, sea cliffs). **But three rules remove every fall on purpose:** rivers never fall faster than 1 in 7, a joining stream eases down to its main river, and touching channels are levelled (RiverFit.cs:22-25, 111-139, 165). Smallest: where the land itself drops steeply under the line, keep the step and let the rest ease.
2. In `RiverFit`. Costs nothing. Spray is drawn near only.
3. SurfaceTest.Shores fails water standing over the land; a fall must be named in the data and checked as one. Swimming, boats, bridges near a lip.
4. None given; none needed, as the land sets the height.
5. Every fall stands on land that drops as much without the river; none on gentle ground; water below each is lower than above.
6. Yes, strongly. Common on worlds with plateaus, canyons and cliffs; today never.
7. **Use. Best value for cost in the list.** The hard-and-soft-rock field isn't needed for falls. Keep it, read only along river lines (free), for valley width and ledges.

### 4.9 Dunes (Aeolian p258-263; simulations file 6)
1. Has long ridges to one wind (TerrainModel.cs:527). Lacks bare ground between, and the flip by wind. Smallest: subtract a little height and stop at zero, more toward the field's edge and where sand is thin, so ridges break into separate mounds on a flat; plants (the plan's moisture) lower and round them.
2. In `Shape`, a pure rule at every scale. One line; no cost.
3. Little: places get flats to stand on. Seam, if the wind isn't handled as in 3.4.
4. Height to 100 m, length to 600 m; ours are 34 m by 160 to 230 m, inside that. Share of bare ground: missing.
5. Bare flat share rises from the field's middle to its edge; steep sides as 3.6 (2).
6. Yes on dune worlds. 7. **Use the gaps, the flip and the plants. Drop** star, dome, blowout and reversing dunes and grain simulation. Real crescents need their own grid of features; only if the owner wants them.

### 4.10 Ice in mountains (Glacial p324-333)
1. Has fjords, cut along noise lines that are not rivers (TerrainModel.cs:420-431), and sharp ridges everywhere. Smallest: 4.1's valley grid with a **U profile** where old ice reached (3.7); level laid in steps; side valleys keep their own higher floor, so falls come from 4.8; a bowl stamped at each valley head above the snowline, on the shaded, lee side.
2. At Trace, same pass. 3. Fjords must become this, or coasts are cut twice. Needs 4.16 for lakes. Roads like the floors.
4. Bowl length twice its depth; drumlins and moraines below. **Missing:** trough width and side angle (fjord code uses its own), bowl spacing.
5. In once-icy land, cross-sections are flatter-floored than in never-icy land on the same world; none changed where ice never was.
6. Yes: half the ranges on mild worlds, most on cold (my reading from 500 m ranges, 27 degrees per km and -10 degrees C for lasting snow).
7. **Use.** Drop arêtes and horns as things to build: the ridged noise already gives sharp crests, and bowls bite into it. Drop rock humps and grooves.

### 4.11 Land left by ice on plains (p339-351)
1. Has an ice plain: flat with a 4 m swell (Landforms.cs), the emptiest landform. All of this can be **pure position rules before rivers:** drumlins as a feature grid like cones, each turned to the ice's flow; winding ridges from the code for wrinkle ridges (TerrainModel.cs:842) with other numbers; the end ridge where old warmth crosses the ice line, its distance from the field's own slope; hummocks from noise.
2. In `Shape`. Works at every scale with nothing stored. Adds noise reads on icy ground only (some 5 to 10% there). **Being before rivers, its hollows fill by themselves** as bogs and ponds through Hydrology and Wetness.
3. Open building ground: keep it under about 20 m high, gentle. The drumlins' heading must be smooth (the old field's downhill), or they swirl.
4. Drumlins 1 to 2 km by 400 to 600 m by 5 to 50 m, 2 to 3.5 long to wide; take about a fifth to a third of length, keep proportions. Ridges to 50 m high: use 5 to 15.
5. Length over width 2 to 3.5; heading within 20 degrees of flow; order rolling, hills, end ridge, gravel from inside out; no change on worlds never icy.
6. Yes: from the air at once, and driving. 7. **Use: drumlins, end ridge, winding ridges, hollows. Drop** ribbed ridges, flutes and kames. Gravel plain = 4.5 and 4.6.

### 4.12 Glaciers today (decisions.md "Ice shapes the land")
1. Has only snow and ice looks; no biome rule makes the `Glacier` biome (BiomeRules.cs). Smallest: where the valley line lies under lasting snow, fill the valley to a gently domed top, steep at the snout, its own ice ground.
2. Same grid, raised not lowered. Cheap. 3. Must not also be a frozen river: **lasting snow = glacier; merely freezing = river ice you can walk on.** No river cells under it, so the stream starts at the snout by itself.
4. Thickness: missing. 5. Every snout has a stream or frozen river below it; none on dry cold worlds.
6. Yes on cold worlds. 7. **Use,** last of the ice parts. Cracks and rubble lines as ground look only.

### 4.13 Coasts: kinds, spits, bars, lagoons (Lecture19; Coasts p214-228)
1. Has one beach on all low shores (BiomeRules.cs:63, 77) and a signed distance to the rough coast. Smallest: per coast cell, waves = open water along the plan's wind; with the land's slope and the nearest river mouth this picks sand, shingle, rock or mud.
2. After biomes' inputs; coast cells only; under 0.2 s. 3. Nothing. 4. Sand in bays, stone on headlands; numbers missing, a rank will do.
5. Wave-beaten steep shores are stone, sheltered ones by rivers sand or mud, on 80%.
6. Kinds: yes, on foot. A sand bar with a lagoon: yes from the air.
7. **Kinds: use, in F54. Bar with lagoon:** simpler form, a ridge raised where the sea is 2 to 4 m deep on gentle, wave-beaten, sandy shores, broken by noise gaps; it needs the final coast, so on the grid. **Spits: drop**, they need sand walked along a traced shoreline.

### 4.14 Reefs (p70-75, 89)
Has nothing; could be a bump rule in warm, clear, shallow sea. No ruling asks for it, and bare bumps without coral are nothing to see. **Drop.** Keep the lesson for the day a job builds sea floors.

### 4.15 Salt flats (p305-307)
1. Has the `SaltFlat` ground, only as a shore where the liquid doesn't fall, and the depth of every hollow (Hydrology.cs:122). Smallest: a hollow's floor that is hot and dry turns to salt, levelled, with a pale rim.
2. After moisture; a few ms. 3. Needs hollows that no river drains: today every river cuts out of every hollow (Hydrology.cs:124), so few are left until 4.16.
4. Rings: salt, gypsum, lime. "Dry" = humidity cut, missing. 5. Every salt flat lies lowest in its basin, none on wet worlds.
6. Yes on dry worlds, and flat ground to land on. 7. **Use, simpler form, inside F11's dry forms** (already there). One ring of colour, not three.

### 4.16 Lakes above the sea (DESIGN.md 4, F11; needed by 4.4, 4.10, 4.11, 4.15)
1. Has one water level per cell and wetlands that keep a deep hollow's middle open. Lacks steep or cold lakes, and any hollow a river reaches: the river cuts a gorge through its rim (read; also noted in F11). Smallest: a hollow over a set size and depth keeps its water, marked `Lake` with its level; its river flows in and starts again at the rim. Dry basins instead lose it all: salt.
2. In Hydrology. No cost. 3. Reverses "every pit drains", so catchments stay the same but gorges go; the sea's own sheet must not draw there; frozen = ice.
5. Lake water level across; outflow at the lowest rim; no lake drains to nothing in wet land.
6. Yes, on most worlds. 7. **Use, and first among the water jobs.** It sits in Band 3 today.

### 4.17 Rubble and soil by slope and climate (Weathering p18-25; Glacial p329)
1. Has rock blocks under faces over 14 m (FarBuilder.cs, "Talus", since 8 Nov) and soil that thins with slope, its depth by type (PlanetTerrainSource.cs:203, 633). A stone apron as real ground needs to know the cliff above each point, which a point rule doesn't. Smallest: scale the blocks by frost (yearly warmth near freezing, some moisture), and soil depth by warmth and moisture.
2. No shape change. No cost. 4. Frost works best at -4 to -15 degrees C. 5. Blocks per metre of cliff higher on cold damp worlds; soil deeper on hot wet than cold or dry.
6. Rubble yes; soil only when digging. 7. **Use the two figures:** soil in the archetype job, which must replace that table anyway; rubble in F11's scree line. **Drop** aprons as ground, onion rock and rounded blocks.

### 4.18 Wind-blown soil, dust (Aeolian p258-260; SedimentTransport p131)
A smooth blanket a few metres thick round a desert changes nothing a player can see. **Drop as land.** The dust storm line keeps two uses: lifting speed above carrying speed, and dust falling on ground beside deserts as a faint tint only.

### 4.19 Ripples, cracked mud, polygons (Structures)
Centimetres high; the ground is 1 m. **Drop as land**; they belong to F54's textures.

## 5. Order problems in the job rows

| # | Row asks | Problem (read unless marked) | Fix |
|---|---|---|---|
| 1 | Falls over hard steps; hanging side valleys | `RiverFit` removes every fall by three rules | Allow a step where the land itself drops; the river job leaves this door open |
| 2 | Strings of lakes, round lakes, lake deltas, crescents | No lake stands above the sea where a river enters it; held lakes sit in F11, Band 3, long after | Move that one part of F11 ahead of valleys and ice |
| 3 | Deltas from the river's slope and stone | Deltas are placed before any real river is known | Place them after rivers are traced |
| 4 | Rivers rise in windward rain | Rain shadow never reaches river flow; weather part 1 as written feeds only humidity, after rivers | Climate plan first (3.2) |
| 5 | Wind field made "from terrain" | Dunes, rain and shores need it before terrain exists | Split: plan wind before the land, bent wind after |
| 6 | Fjords "the same valleys, not a second path" | Fjords, `RiverValleys` and `Canyonlands` each cut along noise lines of their own | The valley grid replaces the first two; canyon country keeps its look, as dry land's own |
| 7 | "Frozen rivers you can walk on" and glaciers | Two jobs would fill the same cold channel | Lasting snow = glacier; only freezing = river ice |
| 8 | Big bends | Siting, banks, wetness, strikes and animals read river **cells** | Re-mark cells from the bent line in the same job |
| 9 | Gravel fans (delta row), braided plain (ice row), braids (river row) | The same builder asked for three times | Build it once in the delta and falls job; ice reuses it |
| 10 | F11 "scree at cliff feet" | Rock blocks there were built 8 Nov | F11 keeps only the amount by frost |
| 11 | Nothing | Dunes have lessons and a fault (wrong wind) but no row | Owner's choice (part 8) |
| 12 | Living banks slice 3, "streams begin and end" | It shapes stream heads; the river job's headwaters do too | Slice 3 first; river job keeps its heads |
| 13 | Ice lakes in stepped valleys | Those valleys are cut after the flood that finds lakes, so it can't find them (my reading) | The ice step lays each lake itself, with its own level, as a held lake |

## 6. Ranking: gain against cost and risk (my reading)

| Rank | Part | Gain | Cost | Risk | Verdict |
|---|---|---|---|---|---|
| 1 | Climate plan before the land | Low alone; everything below reads it | S to M | Low | Use |
| 2 | Waterfalls and rapids | High | S land, M water and spray | Low | Use |
| 3 | River valleys, bends, bed | Highest | M to L | Medium: cells, joins | Use, simpler |
| 4 | Held lakes | High | M | Medium | Use, bring forward |
| 5 | Ice on plains | High on cold worlds | S to M | Low | Use |
| 6 | Ice in mountains | High on cold worlds | M after 3 and 4 | Medium | Use |
| 7 | Dunes: gaps, flip, plants | Medium | S | Low | Use, if wanted |
| 8 | Deltas at real mouths, three kinds | Medium to high | M | Medium: sea level, branching | Use, simpler |
| 9 | Fans and braids | Medium | S after 3 | Low | Use, one builder |
| 10 | Coast kinds | Medium | S | Low | Use, in F54 |
| 11 | Glaciers today | Medium, cold worlds | S after 6 | Low | Use |
| 12 | Salt flats | Medium, dry worlds | S after 4 | Low | Use, in F11 |
| 13 | Soil and rubble by climate | Low | S | Low | Use, in jobs already there |
| 14 | Sand bars with lagoons | Medium | M | Medium | Only as the smooth delta front |
| - | Spits, reefs, belt ridge, course jumps, dust blanket, ripples, grown bends, erosion drops, plates, grain dunes | | | | Drop |

**Build order:** climate plan, (core split, faults), held lakes, rivers and valleys, falls and deltas, ice, then terrain-bent wind's last proof. Dunes any time after the plan.

## 7. Replacement job text

Each replaces only the row's "Builds" and its notes on today. **The owner's quotes, pictures and the row's proof paragraph stay in the row, word for word,** except the cuts listed under each.

**Climate plan before the land** (new; the first half of weather part 1)
- **Reads:** the world's record, rough coast and ranges (`LandformLayer`).
- **Makes:** four fields on the 256 m grid before any height: prevailing wind, warmth before the fall, moisture, yearly rain, wet on the windward side and dry in the lee. Dunes, landform choice and river flow read them. Final humidity is the plan's moisture plus nearness to real water. The live weather drifts round the plan.
- **Numbers:** lapse 27 degrees per km; wind belts as the weather row has them.
- **Check:** on fresh worlds, dune steep faces point down the plan's wind on 90% of dune ground; 80% of ranges across the wind have more river length to windward.
- **Leaves out:** wind bent by mountains, breezes, valley air: these come after the land, in part 1's second half.

**Held lakes** (from F11, brought forward)
- **Reads:** the hollows `Hydrology` already finds, and the plan's moisture.
- **Makes:** a hollow over a set size and depth keeps its water at its lowest rim, stored with its level; the river enters, and starts again at the rim, instead of cutting through. A hot, dry basin holds none: its floor is a flat pan (salt ground is F11's). Frozen where climate says so.
- **Numbers:** smallest size and depth: the job measures the hollows on 20 worlds and sets them.
- **Check:** every lake level right across; outflow at the lowest rim; no lake on airless or bone-dry worlds; every river still reaches sea, lake or pan; build time before and after.
- **Leaves out:** crater and caldera lakes' look, lake plants beyond the banks job's.

**Rivers from head to mouth**
- **Reads:** catchment, the plan's rain, river lines, held lakes, the fall of each stretch.
- **Makes:** (1) bends in the line itself, by formula, sized by width, fading where steep, at joins, ends and near other rivers; the noise sway goes; river cells re-marked. (2) Levels fitted, then one valley grid: V at the head, a flat floor as wide as the bends lower down, wider in soft rock. (3) Bed: deep outside, bar inside, riffles, pools. (4) Crescent lakes beside some bends. (5) Frozen from the climate field; none crosses a polar cap.
- **Numbers:** full S 11 widths, radius 2.3, belt 9.5 (Fluvial p35; check). Find: bend and side slopes, pool spacing.
- **Check:** the row's, and: floor width grows with flow; gentle S 9 to 13 widths.
- **Leaves out:** erosion simulation, grown bends, raised belts, falls, braids.

*Cut:* "bends grown on the river's line by its momentum" (it can differ between machines; the formula gives the same look); "sides that slump" as a separate step (the side slope does it).

**Falls, rapids, fans and deltas**
- **Reads:** fitted levels, valley grid, real mouths, sea and lake depth, the plan's wind.
- **Makes:** (1) falls where the land itself drops under the line, named in the data; rapids on steep ledges; spray drawn near. (2) One cone builder: fans where steep valleys open, gravel deltas with braids on steep or cold coasts. (3) Deltas placed on traced mouths, branches as river lines that split at bars and rejoin round islands: wide fan; gravel fan; smooth beach front with lagoon. Thaw lakes where cold.
- **Numbers:** gravel front 10 to 25 degrees (deltas p114). Find: delta size, split spacing, braid slope, fan angles.
- **Check:** the row's, and: every delta has a river into its point (60% pass today); flow shares add up; every fall stands on land as steep.
- **Leaves out:** tides; the rest of #423.

*Cut:* bird's foot and the ridged straight beach (rare, and from the air they read as the other kinds); dead lobes beyond one; raised banks except on wide fans.

**Ice shapes the land**
- **Reads:** warmth before the fall, moisture, `SnowC`, `SnowH`, valley grid, held lakes, the cone builder.
- **Makes:** one rolled figure, how much colder the old ice age was. (1) Plains, before rivers: spoon hills along the flow, end ridge, winding ridges, hollows that fill themselves. (2) Mountains, in the valley grid: U for V, stepped floors with lakes, hanging side valleys, bowls at heads on the shaded side; fjords are these at the sea. (3) Today's lasting snow: a domed glacier fills the valley; its river starts at the snout. Only freezing = river ice.
- **Numbers:** hills 2 to 3.5 times as long as wide; bowls twice as long as deep (Glacial p325-351). Find: trough width, side slope, ice thickness, the old cooling.
- **Check:** the row's, and: cold dry worlds have none.
- **Leaves out:** moving ice, ribbed ridges, kames, rock humps.

*Cut:* knife ridges and peaks as things to build: the ranges' noise is ridged already and bowls bite into it. The proof still shows them.

**Weather part 1: amend, don't replace.** Change "a wind field per world at generation (... terrain bending, gaps and lee ...)" to: "reads the climate plan's wind; adds bending, gaps, breezes and cold valley air after the land is final". Change "rain shadow into climate's moisture field" to "is in the climate plan". Add to part 2: "the simulation is pulled toward the plan's wind and rain; over 60 days its mean wind is within 30 degrees of the plan's at 80% of places". All quotes and proofs stay.

## 8. For the owner to decide

1. **Dunes** have no job. A small one gives gaps between dunes, steep sides that face the world's real wind, and plants that soften them. Add it? (I'd say yes.)
2. **Lakes above the sea** come long after the jobs that need them. Bring that part forward, before rivers? (I'd say yes; without it mountain valleys have no lakes.)
3. **The cuts** above: bird's foot and ridged-beach deltas. The rest of the cuts are method, not looks.

## 9. Numbers still missing

Bend and braid slope thresholds at our steepness · valley side slope by rock and climate · pool spacing · fan angle and size · delta size, split spacing, branch widths · trough width and side slope · ice thickness · cooling of the old ice age · bare share of a dune field · smallest lake worth keeping.

## 10. What I'm least sure of

1. **How steep our rivers really are.** Not measured. If nearly all stretches are steep, few rivers will bend until the threshold is scaled, and the whole "low ground" stretch may be short on small worlds. Measure this first: the slope of every river stretch on 20 worlds.
2. **How valleys look on a 32 m grid.** Narrow headwater V's are only two or three cells wide and may show the grid; those may have to stay on the line.
3. **Cost per ground sample**, since siting and roads take very many. I reasoned it, not timed it.
4. **How many of today's rivers cross a real step.** My reading from the landforms is "common"; not counted.
5. Figures marked from memory: rest slope, pool spacing, fan angles, ice-age cooling.
