# Geysers, volcanoes, plumes and other ground events (19 Dec 2026)

Asked by the owner, 19 Dec: "geysers. The sort we have on earth, and the sort we might find on europa"; "have an agent think about it, as well as any other geological phenomenon we may not have yet. We're lack active volcanoes, pretty sure"; "Aah plumes is something that intersects between terrain and weather".

**How to read this.** **Ruled** = the owner's decision, with its line. **Read** = seen in code (main 8f3aa345a) or docs. **Worked out** = a sum on paper. **Propose** = my suggestion, not a ruling. **To be cited** = from memory. Nothing was built or run. Code paths start at `prototypes/` unless they start with `shared/`. Doc line numbers were right on 19 Dec; other sessions edit those files.

## 1. Summary
**Short answer.**
1. The owner is right: nothing erupts. Volcanoes are still shapes, and geysers are only words in comments and data.
2. Geysers, icy jets and volcanoes are **one thing with different contents**: a vent in the ground that hands something to the air. Build the vent once.
3. **Geysers and icy jets can come before the simulated weather. The volcano's ash should wait for it.** That way nothing is built twice (section 3).
4. All of them need the Faults job first. Until then "activity" is a plain dice roll and every world has some.

| # | Phenomenon | Have it today? | Verdict | Size | Joins |
|---|---|---|---|---|---|
| 1 | Vents: one record per world of where, what and when | No | **Do first** | S to M | After "Faults" (root-fix-tasks.md:1036) |
| 2 | Geyser basins: pools, crust, steam vents, mud pots, a few geysers | Colours only; the biomes are never made | **Do** | M | F11's 16 biomes (:1953), sulphur springs and travertine (#420), F28 |
| 3 | Icy jets from cracks on warmed ice moons | No | **Do** | M | New row beside 2; ice moon type (decisions.md:447) |
| 4 | Airless lava moons' arching plumes (Io) | No | **Do with 3**: same code | S | As 3 |
| 5 | Active volcanoes: smoke, lava lake, fountains, flows | Still cones only | **Do** | L, 2 slices | "Faults", #606 |
| 6 | Ash cloud and ashfall | Grey flakes in fire storms only | **Do, after simulated weather** | M | #606, F52, #607, root-fix-tasks.md:1023 |
| 7 | Bad-gas hollows | No | **Do** | S | F28 (:1712), bad_air |
| 8 | Glowing fissures along a fault | No | Later, after 5 | S | "Faults" |
| 9 | Ice ridges and broken-ice plains | No | Ridges with 3, plains later | S, M | F11 |
| 10 | Lava tubes, crystal caves | No | Already listed | - | #184 |
| 11 | Burning coal seams, gas flares | Data words only | Later, after Fire | S | F3 (:2097) |
| 12 | Ice volcano domes | No | Already covered | - | root-fix-tasks.md:1037, part 6 |
| 13 | Quakes | No | Ruled out unless asked; see question 2 | - | F28, #470 |
| 14 | Section 7's list (ash avalanches, mudflows, landslides, others) | No | **Skip** | - | - |

**Questions for the owner**
1. **May an eruption change the ground, or harm a base?** Recommend: no. Lava runs only in channels made with the world. It harms people, creatures and a craft sitting in it, but never buries ground or destroys blocks. Ash is a look, and it dims solar panels.
2. **Small shakes near an erupting volcano?** Quakes are out "unless asked" (decisions.md:197). Recommend: yes, shake and sound only, near the volcano, no damage. No quakes elsewhere.
3. **How often should a volcano erupt?** Recommend: active ones always smoke, and erupt for 5 to 10 minutes about every 2 to 4 hours of play. A world has a few at most.
4. **May a start world have an active volcano?** Geysers, yes. Recommend: volcano yes, as a landmark on the skyline, never with the bunker inside reach of its lava or bombs.
5. **Should heat in the ground give power?** Recommend: later, as one generator that only works on a vent. It needs a new device, so it is not part of these jobs.

## 2. What the game has today
**Volcanoes** (read)
- Big cones with calderas: `planet-generator/src/Gen/TerrainModel.cs:650`. Only the two lava looks have them: `VolcanoSpacing` 3,200 and 2,300 m, heights 470 and 400 m before a x0.45 to 1.15 roll (`Archetypes.cs:338`, `:352`). `Landforms.cs:109` switches them off everywhere else.
- Small cinder cones: `TerrainModel.cs:549`, wherever the volcanic-field landform stands. That includes the hot-spring ice look (`Archetypes.cs:327`), so an ice world can have dead cones.
- **The volcano code already works out a heat amount** round each cone (`TerrainModel.cs:650`), but its one caller throws it away (`:260`). It is a ready start for "hot ground here".
- `LavaField`, `Ash`, `Sulfur`, `HotSpring` and `Sinter` have names, colours and glow (`BiomeLook.cs:58`, `planet-surface/src/Terrain/GroundPalette.cs:229`), but `BiomeRules.cs` makes none. Root-fix-tasks.md:1953 says so too.
- Lava harms by nearness (`slice/src/Player/Suit.cs:116`), but **only on a world whose sea is lava** (`:119`). A lava lake on a green world would be harmless.
- Fire storms on lava worlds already drop grey flakes (`planet-surface/src/WeatherView/WeatherRig.cs:220`). They come from the weather, not from any volcano.

**Geysers** (read): none. The words are a comment (`planet-surface/src/Sky/StarSystem.cs:1115`), a hazard text (`Archetypes.cs:326`), and `feature geyser_basin` and `hazard scalding`, both "nothing reads it" (world-layers.md:641, :752).

**Causes that exist** (read)
- Activity, 0 to 1. It is an even roll (`PlanetSpec.cs:227`), except that a giant's moon within 6 radii gets 1, and one at 6 to 12 gets 0.9 (`StarSystem.cs:1125`). It is read only to decide molten ground and lava runs.
- Liquid and its boiling point under the world's air: `Liquids.cs:23`, `:71`. Humidity, temperature, slope and gravity are on the map or record.
- Missing: fault lines, quiet worlds, and the activity number's causes. All are the Faults job's.

**Air that exists** (read)
- Wind at any spot: `weather/src/Model/WeatherSim.cs:1223`. The world's weather at any time is worked out from the seed and the galaxy clock, never stepped (`:301`, `:343`).
- Storm cells and dust storms are also pure results of seed and clock. The dust storm draws as one see-through body (`planet-surface/src/Fx/Volume.cs`), whose note says fog and clouds come later.
- The orbit view fills a cover map from that same weather, one point per 125 m (`slice/src/Orbit/GlobeWeather.cs:27`).
- With no air the weather is still and empty (`WeatherSim.cs:328`).

**Ruled already, so not asked again**
- Faults, not plates. Not every world has volcanoes, and zero activity means none (decisions.md:195, :197).
- Heated moons get huge broad volcanoes; icy ones stay low (decisions.md:198; root-fix-tasks.md:1037).
- "Active volcanoes are landmarks you see from far off; they smoke, and they erupt with warning, sending out lava flows and ash fall" (DESIGN.md:344).
- No single hit is telegraphed (decisions.md:310; DESIGN.md:407). The weather around it still shows, so you know a storm is on. **My reading:** smoke, glow and rumble are the storm, so they stay. A flying rock gets no marker, ring or countdown.
- Hazards are mild over most of a world, with harder pockets placed by their own cause, whose edge can be read before it hurts (root-fix-tasks.md:1714).
- Acid rain does no harm for now (decisions.md:357).

## 3. Plumes: where the ground meets the air
**Propose: one record, two halves.** The ground owns the vent. The air owns everything after it leaves.

**What the vent hands over:** place and height; kind (steam, ash, ice, sulphur); heat; amount of water, and of ash or ice; speed out; rate; start and end on the galaxy clock. All come from the seed and the clock, so a frozen world needs no ticking and every player sees the same eruption.

**What the air does with it**

| Cause | Effect | Figure |
|---|---|---|
| Wind | Bends and carries it | Steam rising 8 m/s in a 5 m/s wind leans about 32 degrees (worked out) |
| Cold, damp air | Steam shows for longer | Air at half humidity can take up 1.2 g of water per m³ at -10 °C, 4.7 at 10 °C, 15 at 30 °C (worked out, standard formula). So steam lingers about 13 times better at -10 than at 30 |
| Thin air | Less to mix with, so a smaller, fainter cloud; faster fall of grains | Use `AirAt`'s thickness |
| Gravity | Arcs shorter, ash falls faster | Fall speed x0.6, 1, 1.25, 1.6 at 0.2, 1, 2.2, 5 g (gravity-and-worlds.md 7) |
| No air | No wind, no billows, no hanging cloud | Plain arcs, below |

**The airless case** (worked out; height = v²/2g). Grains leave at one speed, curve over, and fall in a ring of frost.

| Speed out | 0.2 g | 1 g | 2.2 g |
|---|---|---|---|
| 52 m/s, straight up | 690 m | 138 m | 63 m |
| Same, leaning 20 degrees: lands at | 890 m | 180 m | 80 m |
| Time in flight | 53 s | 11 s | 5 s |

Enceladus's true 400 m/s would throw grains 41 km up here, round the whole moon. So the speed is ours: **about 50 m/s**, which keeps the top under the 1,060 m orbit line on flat ground. A vent on a 900 m volcano would cross that line. Place jets low, or cap them by the room above.

**What comes back from the air**

| Feedback | Worth it? | Why |
|---|---|---|
| Ash cloud, flat-topped, downwind | **Yes** | The sight everyone knows; seen from orbit |
| Ash falling and settling | **Yes** | Already asked for (#606). Flakes are F52's, settling is #607's |
| Dimmed sun under it | **Yes** | Solar panels already read `Solar` and cloud (`slice/src/Vessels/Vessel.Power.cs:66`) |
| Lightning in it | **Yes, cheap** | Strikes exist; unwarned, as ruled |
| Frost rings | **Yes** | Marks the vent from orbit on airless moons |
| Loose ash feeding dust storms | Free | The lift table already gives ash 0.95 (`weather/data/weather.json:107`) |
| Steam making cloud or rain | No | Too small. Steam fades near its vent |
| Acid rain | Look only, with rain's own job | Its harm is left out by ruling |
| Cooling a whole world | No | That is the "ash year" fall, long past |

**From orbit.** A world's radius is its width over 2π: 1.27 km for an 8 km moon, 2.5 km for 16 km. So a 600 m jet stands half a small moon's radius above its edge. No exaggeration is needed. (Enceladus and Io look like this too: Io's Pele plume is about a fifth of its radius.) Ash goes into the same cover map as the clouds, so DESIGN.md:416 holds. Jets are a thin fan on the edge, drawn from the vent record.

**Can plumes start on today's wind? Yes for two, no for one.**
- **Steam** needs only the wind at its vent. It never travels far. Build it now; when the weather is simulated, the same call gives a better wind.
- **Icy and sulphur arcs** need no air at all.
- **Ash** travels for kilometres: from 900 m up, at 2.2 m/s fall and 8 m/s wind, 3.3 km (worked out). It could be traced back along today's wind history. But simulated weather replaces that wind, and the dust row (root-fix-tasks.md:1024) already makes dust "one more thing the weather grid carries". Ash should be the next thing. A first version would be thrown away.
- So the order is: Faults, vents, geysers and jets. Then simulated weather (already ahead in the list), then ash. The smoke standing over a vent, the lava and the fountains don't wait for ash.

**Must hold:** the grid starts from seed and clock with a short hidden warm-up (root-fix-tasks.md:1023). An eruption under way on arrival must already have its cloud. The warm-up must therefore cover the ash's age, or lay it down in one step.

## 4. Geysers and geyser basins
**What they are.** Hot rock heats deep ground water. Weight of water above keeps it from boiling, and a narrow throat traps it until it bursts. Yellowstone has over 10,000 hot features but only about 500 geysers [1]. Open pools are hot springs. Too little water makes steam vents. Acid and clay make mud pots.
- Old Faithful: 32 to 56 m high, 1.5 to 5 minutes, 14,000 to 32,000 litres [1]; about every 102 minutes in January 2025 [2]. Steamboat: 90 to 120 m [1].
- Water boils at 93 °C there. Steam vents reach 138 °C [1].
- Grand Prismatic is 60 to 110 m across, clear blue in the middle and ringed orange and red by microbes [3].

**Where they come from** (propose). Heat in the ground near a fault or cone field, plus ground water, plus air. One table, no world types:

| Ground heat | Water | Air | Gives |
|---|---|---|---|
| High | Plenty | Yes | Pools, a few geysers (about 1 in 20), terraces |
| High | Little | Yes | Steam vents, mud pots, yellow sulphur crust |
| High | Ice | None | Icy jets (section 5) |
| Very high | Any | Any | Volcano (section 6) |
| None (quiet world) | Any | Any | Nothing |

- A basin sits low, by a river, lake or slope's foot, where water gathers. Real ones cluster, so ours do: one to four basins on a world, each 200 to 500 m across, with 10 to 30 features.
- Any liquid works: ammonia geysers on cold worlds, at that liquid's own boiling point.

**Height by gravity** (worked out, 28 m/s): 200 m at 0.2 g, 40 m at 1 g, 18 m at 2.2 g, 8 m at 5 g. Most worlds with air are 2.2 or 5 g (gravity-and-worlds.md 1), so **at true speed most geysers would be small**. Propose a speed roll of 25 to 45 m/s, so a 2.2 g world's best still reaches about 46 m.

**Timing.** A game day is 18 to 32 real minutes (`StarSystem.cs:702`), so Old Faithful's wait shrinks to about 1 to 2 minutes. Propose 2 to 15 minutes between bursts, rolled per geyser, lasting 20 to 90 seconds.

**What the player meets**
- *Orbit:* a pale orange and blue stain. *Afar:* white steam, best on cold mornings. *Near:* blue pools, coloured rings, crunchy pale crust, hiss and smell.
- *Harm:* pools and bursts scald through the one Harm path. The crust, bare ground and dead plants show the edge, as F28 asks. A geyser lifts a light craft a little; leave that out at first.
- *Gives:* **a warm refuge on a cold world**, with green ground in the snow. That is the best part for survival. Also sulphur and minerals, and a landmark.

**Cheap build.** Pools and terraces are small stamps made with the world. The warm ground is one term added where temperature is read (`slice/src/Surface/SurfaceZone.Outside.cs:34`). Each burst is one particle spray, with one `Volume` for steam, for the nearest few only.

**Depends on:** Faults; F11's biomes; T4.1 Harm. **Size** M. **Risk:** low. The main one is stamps near roads and places: siting must see the basin first.

## 5. Icy jets, and Io's
**What is real**
- **Enceladus: certain.** Ice and vapour leave at about 400 m/s from four cracks about 135 km long, over an ocean under 30 to 40 km of ice [4]. About 200 kg of water a second [5]. The cracks are near 190 K, with ground as cold as 52 K nearby [6]. Some falls back on the ground, some makes a ring of Saturn.
- They never stop, but they brighten and fade with the orbit: strongest when the moon is farthest from Saturn and the cracks are pulled open [7].
- **Europa: not confirmed.** A May 2026 study of 14 years of Hubble data cut the first claim from 99.9% to under 90% sure [8]. A Galileo flyby hint from 1997 still stands [9]. What is certain is the cracked ground: paired ridges up to 300 m high and 2.6 km wide, some hundreds of km long [10].
- **Io: certain.** Pele's plume about 350 km high, Prometheus's about 80 km [11]. They leave red and white rings.

**Where they come from** (propose). Activity high, from tides; ice ground; no air or very thin. Our facts already say it: a giant's moon at 6 to 12 radii is warmed ice, and inside 6 is lava. So jets rise on the first kind, and sulphur arcs on the second. With thicker air the same place gets hot springs instead.

**Timing: the best part.** Jet strength follows the moon's place in its orbit, which the game clock already holds. The real cause is an oval orbit; ours are round (no eccentricity in `StarSystem.cs`), so use the same curve once per orbit. No dice.

**What the player meets**
- *Orbit:* a bright fan of ice on the moon's edge, lit by the sun behind it, and pale stripes on the ground. The finest view in this document.
- *Afar:* a silver curtain along a crack. *Near:* paired ridges, a blue glowing cleft, snow falling from a black sky.
- *Scale* (worked out, at our 1 km for 4 to 5 km): ridges 60 to 75 m high, 500 to 650 m wide, one to four cracks, each 1 to 4 km long.
- *Harm:* standing in a jet pushes and chills you. Ships flying through get a light push and frost.
- *Gives:* clean water ice and frozen gases, and a landmark that says "water below".

**A way down?** A crack you can climb into is a cave and fits #184 later. A sea under the ice is a much bigger job (water under solid ground, dark swimming). **Later,** and only if the owner wants it.

**Cheap build.** Arcs are exact sums, so they need no simulation. One particle fan per crack stretch, and one flat fan for orbit. The frost ring is painted at generation. Ridges follow the fault line with the code that makes ranges.

**Depends on:** Faults. Not on weather. **Size** M for ice, S more for Io. **Risk:** low to medium. The jets are tall, so they need a far stand-in that matches the near one.

## 6. Active volcanoes
**What is real**
- Kīlauea, 2025: fountains to about 380 m, for 6 to 9 hours at a time, roughly a week apart [12]. The gap is my reading of two dates, not a quoted average.
- Runny lava fronts usually creep at under 1 km/h on gentle ground, and reach 10 on steep. In a channel or tube it passes 30 km/h [13].
- Thrown rocks mostly land within 5 km [14]. Small steady bursts reach tens to hundreds of metres [15].
- A cone field: over 600 volcanoes in 4,700 km² near Flagstaff [16]. That is one per 8 km², for the Faults job to check.

**Where they come from.** The Faults job places them. This adds one fact per volcano, rolled by activity: **dead, sleeping or active.** Propose active on at most 1 to 3 per world, none on quiet worlds. Once land shape is split from type (root-fix-tasks.md:1034), a green or frozen world can have one.

**What an active one does**
1. **Always:** smoke from the crater, red glow on it at night, warm ground and sulphur near the top.
2. **Lava lake** in the caldera on the most active (DESIGN.md:233 already names lava lakes).
3. **Eruption:** rumble and thicker smoke, then fountains, thrown rocks near the top, lava down the channels, and ash with the wind.

**Timing** (worked out). Six to nine hours is about 30% of a day, so 5 to 10 real minutes. A week of days is 2 to 4 real hours. Both come from seed and clock, so someone arriving late finds it half done, and someone returning finds cooling lava.

**Sizes by gravity** (worked out, 40 m/s): fountains 410 m at 0.2 g, 82 m at 1 g, 37 m at 2.2 g, 16 m at 5 g. Rocks land within 520, 105, 48 and 21 m, so danger stays near the top. Faster rocks for drama: 60 m/s reaches 2.25 times as far.

**The smoke column has little room.** Real big columns pass 10 km (to be cited), over 2 km in our scale, but our sky ends at 1,060 m and cloud tops stand near 1,000. So the column rises from the peak to cloud-top height and spreads flat. A 500 m cone leaves a 500 m column: good. A 900 m one leaves 100: poor. **Active volcanoes with air should stay under about 600 m.** Airless ones may be taller: they have no column.

**Lava without moving the ground** (propose). Work out each flow's path once, when the world is made, downhill from the vent, and cut it as a shallow black channel. An eruption then only lights it: a glowing front moves along at 0.3 to 8 m/s, and behind it the lava dims to black over an hour or so. No voxels change and nothing is saved. Two runs match, and a sleeper can see from the black channel where lava will go.

**What must not change without the player's say** (question 1): the ground, and their blocks. A base built across a channel is the hard case. Propose that lava passes it by look only, and still burns whoever stands in it.

**Lava that hurts away from lava seas:** `Suit.cs:119` must ask "is this liquid lava?" of the spot, not of the world. That matches the lakes job, where each lake keeps its own level (root-fix-tasks.md:1012). It needs each lake to keep its own liquid too. DESIGN.md:356 says one sea per world, so a lava lake is a lake, never a second sea.

**Creatures** flee the heat and noise; use the fright they already have. **Ships** over the crater get heat and ash, no engine failure. **Gives:** gold and obsidian near the top (gold is already "richer on volcanic worlds", DESIGN.md:798), and later warmth and power.

**Slices:** (a) smoke, glow, lava lake, channels, fountains, rocks, M to L; (b) ash cloud, ashfall and settling, M, after simulated weather and #607.
**Depends on:** Faults, F11's core split, held lakes, T4.1 Harm; (b) also part 2 of the weather and F65's cloud drawing. **Risk:** medium. Glowing lava must look right from 10 km and from 1 m, and the column must match at every distance.

## 7. The rest of the survey
**Do**
- **Bad-gas hollows (S, with F28).** Carbon dioxide seeps up and pools in low ground. At Mammoth Mountain, soil gas was 20 to 95% CO2 and about 170 acres of trees died [17]. Near vents with air, still hollows hold bad air, worse in calm, cleared by wind. Dead trees and bones mark the edge. It is a quiet danger that rewards looking, and the air-figure rule F28 plans already fits it. Ridges stay safe.

**Later**
- **Glowing fissures:** a line of fire along a parting fault, instead of a cone. Same vents in a row. After volcanoes.
- **Broken-ice plains:** tilted rafts of ice frozen in place (Europa, to be cited). Good ground to explore, and stamps can do it.
- **Burning seams and gas flares:** the data has both (world-layers.md:691, :648). They are small smoke vents, so cheap once vents and Fire exist.
- **Sun-driven frost jets:** Neptune's moon Triton has plumes 8 km high, driven by under 4 °C of warming [18]. They would give very cold, quiet worlds something. Reuse the arcs, with daylight as the cause.

**Already have or listed, so nothing new:** craters; rifts and cone fields (Faults); sinkholes (DESIGN.md:247; a `Pit` stamp exists, `shared/Terrain/TerrainStamp.cs:22`); karst towers; salt flats, travertine and slot canyons (#420); lava tubes and crystal caves (#184); arches and columns (#419); glaciers; low broad ice volcanoes (root-fix-tasks.md:1037).

**Skip**
- **Ash avalanches** (pyroclastic flows): 200 to 700 °C and tens of metres a second [19]. The player dies with nothing to do about it, against F28's "mild, with pockets".
- **Mudflows, landslides, rockfall:** need moving ground. They cost a lot, break bases and differ between players.
- **World quakes:** ruled out unless asked. A shake without damage soon bores; with damage it wrecks bases.
- **Mud volcanoes:** mostly 1 to 2 m tall. The mud pots in a basin do the same job.
- **Super-eruptions:** already the "ash year" fall, as history.
- **Frost polygons and small ice hills:** too slight at 1 m ground, or ice's own job.

## 8. Order and proof
1. Faults (as placed). Ask it to keep the volcano heat field and to leave room for "dead, sleeping, active".
2. **Vents, basins and steam** (M), then **icy and sulphur jets** (M). Neither waits for weather.
3. **Volcano slice (a)**, after held lakes.
4. Simulated weather and F65, already placed.
5. **Volcano slice (b)**, with snow settling. Bad-gas hollows go with F28.

**Proof for each, on fresh seeds of several types and sizes:** quiet worlds have no vents; every vent lies on heat with the liquid or ice its kind needs; the same seed and clock give the same burst on two machines; leaving for an hour and returning matches having stayed; burst height follows gravity; no vent inside a place, road or the bunker's ground; orbit, 5 km and 5 m shots agree; frame time holds at the lowest preset and build time stays inside the 60 s rule (decisions.md:154).

## 9. Not sure of
- Frame cost of any of this. Nothing was measured.
- How many worlds will be quiet. The Faults job decides.
- Whether the orbit view can show a jet above the edge without new drawing.
- Whether old wind can always be read back. Weather stretches are kept once made, but I did not trace what happens after a debug jump.
- The vent, basin and timing numbers marked "propose" are first guesses for the owner to see and change.

## Sources

"Search summary" means the figure came from a search result's text for that page, not from opening it.

- [1] https://www.nps.gov/yell/learn/nature/hydrothermal-features.htm  [2] https://www.nps.gov/yell/planyourvisit/exploreoldfaithful.htm (search summary)  [3] https://www.nps.gov/places/000/grand-prismatic-spring.htm (search summary; pages disagree on width)
- [4] https://science.nasa.gov/mission/cassini/science/enceladus/  [5] https://www.esa.int/Our_Activities/Space_Science/Cassini-Huygens/Cassini_samples_the_icy_spray_of_Enceladus_water_plumes (search summary)  [6] https://www.jpl.nasa.gov/images/pia13620-hot-and-narrow-tiger-stripe/ and https://science.nasa.gov/photojournal/jet-spots-in-tiger-stripes/ (search summary; which page gives which figure not checked)
- [7] https://www.jpl.nasa.gov/news/nasas-cassini-sees-forces-controlling-enceladus-jets/ (search summary)  [8] https://www.eurekalert.org/news-releases/1128508  [9] https://www.jpl.nasa.gov/news/old-data-reveal-new-evidence-of-europa-plumes (search summary)
- [10] https://www.jpl.nasa.gov/images/pia01664-three-dimensional-view-of-double-ridges-on-europa (search summary)  [11] https://www.jpl.nasa.gov/images/pia02546-sulfur-gas-in-peles-plume/ and https://www.jpl.nasa.gov/news/wandering-plumes-seeing-red-and-slip-sliding-away-on-io/ (search summary)  [12] https://www.usgs.gov/observatories/hvo/news/photo-video-chronology-june-18-20-2025-and-during-episode-26-kilauea-summit and the same site's episode 23 to 25 pages (search summary)
- [13] https://www.usgs.gov/programs/VHP/lava-flows-destroy-everything-their-path  [14] https://www.usgs.gov/volcanoes/mount-st.-helens/science/ash-and-tephra-fall-hazards-mount-st-helens (search summary)  [15] https://www.nps.gov/articles/000/strombolian-eruptions.htm (search summary)
- [16] https://www.usgs.gov/volcanoes/san-francisco-volcanic-field (search summary; 600 over six million years, not all at once)  [17] https://pubs.usgs.gov/fs/fs172-96 (search summary)  [18] https://pubs.usgs.gov/publication/70015940 (search summary)
- [19] https://www.usgs.gov/programs/vhp/pyroclastic-flows-move-fast-and-destroy-everything-their-path (search summary; a USGS FAQ says over 800 °C)
