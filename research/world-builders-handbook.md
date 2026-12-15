# World Builder's Handbook: what it gives system and world generation

Source: the Digest Group Publications World Builder's Handbook (DGP 875, a MegaTraveller supplement, 1989), 100-page scan at F:\Downloads. The scan has no text layer, so I read the pages as images (printed page numbers below are PDF page minus 2). I read the survey opening (pages 3 to 7 of the PDF), the orbit-zone, size, atmosphere, hydrosphere, population (first three pages), law (first page) and tech (two pages) steps, the whole mapping chapter's text pages, and the Using World Data chapter. I did not read the equipment sheets and ship plans (PDF pages 8 to 57), the government and social-outlook steps (PDF pages 77 to 81), or the remaining law and tech pages (83, 85, 87 to 88 of the detailing chapter); I judged them from the sheet on page 2 and their headings.

Everything below is paraphrased. Findings are suggestions for the owner to rule on, not tasks. Nothing here edits another doc.

## 1. Summary

The book is a Traveller toolkit with five parts. Survey and Exploration shows how the Imperial Scouts survey a system in five classes of effort, with a sensor checklist for each range. Survey Equipment and a survey-ship deckplan are gear, not generation. Detailing a World turns a world's short code (size, air, water, population, government, law, tech) into about 65 sheet entries. It does this by dice steps: planet size, density, mass, gravity, orbit, spin, tilt, eccentricity, seismic stress, air, a temperature worksheet, water, continents, volcanoes, resources, terraforming, population, cities, social outlook, law and 14 tech levels. Mapping a World turns those numbers into a hex map by placing tectonic plates, then continents and oceans, then freezing line, glaciers, mountains, volcanoes, rivers, deserts and jungles. Using World Data explains what the numbers mean in play (tech leakage from starports, zero-population worlds, local temperature, weather, quakes). Its method is "roll one thing, let the next step read it", which is the same shape as our layer chain. Its numbers are tuned for Earth-like worlds and a hex map of a sphere, so some of it does not fit a flat 8 to 64 km torus.

## 2. Findings, most useful first

### 1. Surface temperature as a product of four factors

- **What the book does.** Base mean temperature in kelvin is the multiple of four numbers: the star's brightness factor, an orbit factor, an absorption factor and a greenhouse factor (pages 64 to 65, steps 3a to 3e). The book's brightness factor is roughly the fourth root of luminosity, and the orbit factor falls as 1 over the square root of distance, so those two together are our h scaling. The absorption factor runs from about 0.5 to 0.9. It is lower for wet worlds, for thick air, and for worlds in the habitable zone. The greenhouse factor is 1.00 for no or thin air, about 1.10 for standard air, and 1.15 for dense. Exotic, corrosive and insidious air rolls 1.2 to 2.2.
- **What we do today.** solar-systems.md:72 and :161 take an airless temperature of about 278 K over the square root of h, then say "air adds 30 °C or more". That is one flat number. DESIGN.md:356 (15 Dec) says a world's orbit sets its base temperature, its air sets the swing, and its water and life set what shows, but it gives no numbers for water or air.
- **What it would change.** One continuous temperature per world from star, orbit, water share and air type, replacing the flat plus-30 fudge. A wet thick-air world would come out cooler or hotter than a dry one at the same h. The book's own numbers run about 15 °C warm for an Earth-like case, so we would keep its structure and re-fit the constants to 15 °C at h = 1. Size: one small function, medium effect on variety. It also gives the "world is the wrong colour for its orbit" rule (solar-systems.md:249) a number to break.

### 2. Day length, and how far the day and night swing

- **What the book does.** Rotation period in hours is 5 plus four times a roll of 0 to 10, plus the star's mass divided by distance in AU. That gives roughly 5 to 45 hours. Past 40 hours a second table gives much longer days (tens to hundreds), retrograde spins, or tidal lock (steps 9 and 10, pages 62 to 63). About 4 in 9 of those long rolls lock. Then the swing: daytime heating per hour and night cooling per hour both scale with the day length and fall as the air thickens, and each is capped at a share of the base kelvin (page 66 to 67, steps 7a to 7d). Night cooling runs from about 20 °C an hour with no air to under 1 °C an hour in very dense air. The cap falls from 80% of base kelvin with no air to 5% in very dense air. The book's daytime cap column looks misprinted (it rises with air thickness); I would mirror the night column.
- **What we do today.** DESIGN.md:344 says day length and seasons "come later". world-layers.md:210 to 211 has only two weight-1 modifiers, short days and long days. decisions.md:147 gives a vacuum swing that fades with air density (Planning's model). Tidal lock chances are in solar-systems.md step 9. The game clock stays one global time (DESIGN.md:310).
- **What it would change.** Each world gets a spin and the swing follows from it, so a 30-hour day on thin air gives a harsher night than a 12-hour day on thick air. Open question for the owner: DESIGN.md:310 keeps one global clock, so a world's day length would change only the sun's cycle, not people's routines. Size: small formula, but it touches the sun and sky code.

### 3. Latitude and tilt temperature numbers

- **What the book does.** A table gives the temperature offset by latitude row, and the spread grows with world size: about 30 °C from equator to pole on the smallest worlds, about 70 on size 8 to 9, about 80 on the largest (page 66, step 5). Tilt adds a summer bonus of 0.6 °C per degree of tilt and a winter penalty of 1.0 °C per degree. How far toward the equator that reaches depends on tilt: a small tilt touches only the rows nearest the pole, and a tilt of 85 degrees or more gives the full effect on every row (step 6). It also shows the freezing line: the latitude where the lowest temperature stays under 0 °C all year. Ice caps and tundra start there (pages 89 to 90).
- **What we do today.** DESIGN.md:356 names the same five causes but gives no latitude or tilt numbers. DESIGN.md:172 and decisions.md:160 fix the polar band widths for places and the plateau. Axial tilt of 5° to 30°, rarely 60° to 98°, is in solar-systems.md:226.
- **What it would change.** A ready temperature curve per latitude and season to drop into the climate-band generator (T2.14). Note that our world's real latitude span is the full pole to pole of a globe wrapped on a torus (DESIGN.md:172), so the table maps cleanly to our latitude. The freezing line gives a physical rule for where ice caps and tundra start, instead of a fixed band. Size: small data table, medium effect on every biome map.

### 4. A seismic stress number built from the system

- **What the book does.** Seismic stress factor F is the sum of four terms (page 63, step 12): a random 1D-3; a core term (heavy core 1D-2, molten core 1D-3, rocky or icy body 0); a tide term from each moon (moon diameter divided by its orbit in planet diameters times 64, summed over moons); and a star term (the star's mass plus the world's distance from it). Volcanoes per land mass are 2D-7 plus F plus 2 (page 70, step 7). A world also rolls quakes: major if a roll is at or under F, magnitude 2D-2, with a count of aftershocks equal to the magnitude over 2D hours; minor quakes are 1D-1 and have none (page 96). Worlds with high F are the place to set quakes.
- **What we do today.** decisions.md:162 (15 Dec, "Fault lines, not plates") gives each world a few fault lines that cone fields, volcanoes, rifts and mountain belts follow. playtest-list.md:738 asks for earthquakes (shaking, dust, rockfall) and has them missing. DESIGN.md:340 says active volcanoes erupt with warning. Nothing ties a world's activity to its moons or star.
- **What it would change.** A single "how active is this world" number that comes from the system generator we already have (our moons from solar-systems.md step 6, zone from step 2). It would set how many fault lines, how many cones and volcanoes, and how often quakes and rockfall hit. It makes a world with a big close moon visibly more violent, which supports "a combination of parts" (DESIGN.md:133). Size: small. I take only the number, not the plates: the book's plate-per-continent placement conflicts with decisions.md:162 ("No plate model"). If quakes are treated as weather, check them against the 24 Nov "hits are never telegraphed" rule (DESIGN.md:403); the book's quakes are not telegraphed either, except at its tech level 8 and up.

### 5. "Was it changed in the past?" rolls for air, water and ground

- **What the book does.** For each of five channels (air composition, greenhouse, albedo, water, ground) a 2D roll at or under a sum of modifiers says whether wide-scale terraforming happened once (pages 68 to 69, steps 4 and 5). The sum adds modifiers for size, air, water share, population, tech level and native life. Tech 12 and up adds several points. Native life makes an air change much less likely (minus 4, against plus 2 without life) and has no effect on water (0, against plus 3 without life). If it happened, the current value is set within a narrow band of the old one: greenhouse within 10%, water share within 5%, and the world's code keeps the old value. A terraformed hex type on the map shifts one step along desert, prairie, clear, wooded, forest, rainforest. The same chapter has a weather-control roll: tech 8 or more, 2D under both the tech level and the population digit (page 71, step 9).
- **What we do today.** DESIGN.md:344 lists terraforming as a later layer. DESIGN.md:386 says a world keeps its pre-fall climate and water beside today's. world-layers.md:212 and :213 hold `terraformed` and `half_terraformed` at weight 2 each, gated only by "high settled". solar-systems.md:249 lets history overrule climate with no rule for how often.
- **What it would change.** It would give those two weight-2 modifiers a physical gate: big worlds and worlds with native life are harder to change, a high-tech past makes it likely. It would also give an exact size for how far the old air and water sat from today's. That feeds the "old air and today's air" pair (DESIGN.md:477) and the pre-fall water share. Weather control becomes one more pre-fall POI hint (a dead weather tower). Size: small to medium. Check the wording against decisions.md:97: the book's air channel is a gas mix, so use only our "kind, breathable share, thickness" fields, not its chemistry.

### 6. A hidden core type that comes from orbit zone

- **What the book does.** A world's density comes from a core type rolled first: heavy core, molten core, rocky body or icy body (page 60, step 2b). Worlds in the outer zone get +6 on that roll, so they come up icy; small worlds lean heavy-cored; big ones lean rocky. The core type then feeds seismic stress (finding 4) and the resource odds (finding 7).
- **What we do today.** solar-systems.md:373 has "metal core" as a belt field. Gravity is size alone (solar-systems.md:588, owner 22 Nov). A world's ore comes from its archetype and zone (DESIGN.md:777).
- **What it would change.** One hidden roll per world, from zone and size, with no effect on gravity, that quietly drives volcanism and metal richness. Conflicts with the ruling "Gravity comes from size alone" if used for gravity, so I would not use the book's density-to-gravity formula. Size: small.

### 7. Resource odds as additive modifiers

- **What the book does.** Each resource family (agricultural, ores, radioactives, crystals, compounds; then processed and manufactured goods; then information) has a row of modifiers keyed on core type, air, population, tech and native life (pages 71 to 72, step 8). Add the matching modifiers; if a 2D roll is at or under the sum, the family is "present in quantity". Ores love heavy and molten cores, agriculture needs native life and air, crystals like heavy cores, radioactives like heavy cores and thin air.
- **What we do today.** DESIGN.md:777 to 800 fixes each material by archetype, zone and star. solar-systems.md:217 says guarantees add and never reroll.
- **What it would change.** Not a replacement. It is a way to make "rich in" a continuous odds roll from facts we already generate, so two worlds of one archetype differ in what they hold. Size: small, optional. The book's list is too short for our ladder.

### 8. Land and water counts from the water share

- **What the book does.** Roll the actual water share as a 2D-7 offset on top of the world's 10% step (page 69, step 1). Then look up counts keyed on that share (page 70, step 6): for 50% to 99% water it gives continents (major and minor), for 1% to 49% it gives oceans instead. Each table also gives archipelagos, major islands and scattered lakes. A "major" body is 15% or more of its kind (land or water); a "minor" is under 15%, and most minors are under 10%. Land hexes equal 500 minus 5 times the water percent. Isthmus and strait links come on a roll of 9 or more when two bodies are one hex apart (page 88).
- **What we do today.** DESIGN.md:255 says continents and oceans first, then biomes; DESIGN.md:352 says one sea per world with a land share; no counts or thresholds.
- **What it would change.** A named count and size rule for landmasses and seas on our torus, which also names the "ocean world" and "archipelago world" cases by number. For an 8 km world the counts would need scaling down. The book's one-continent-per-plate placement is not usable (see finding 4). Size: small.

### 9. A staged reveal: what each sensor range tells you

- **What the book does.** The planetographer's checklist (page 4) lists what each range gives. From one parsec out: the number of stars, gas giants and star types. At the system's edge: the mass of each body, belts, and each world's size. In planetary orbit: surface map, plate boundaries, near-surface ore, climate belts, magnetosphere, albedo, rough greenhouse, and an estimate of air and water. In the upper air: precise air and water, minor faults and volcanism. On the surface: life, samples. Survey effort has five classes, from about 2 hours to years.
- **What we do today.** DESIGN.md:216 says a system shows only its star and region until visited or probed. DESIGN.md:586 to 592 lists the survey probe (bodies, archetypes, danger grade, anomalies) and the orbital scan (biome map, deposit types). There is no per-field ladder.
- **What it would change.** A reveal order for one world's data: size and mass first, then air kind and water share, then temperature and deposits, then life and POIs. It would give the probe, the system scan and the orbital scan each a definite slice of the record. Size: small, design only, no new generation.

### 10. Four tech levels, and the starport floor

- **What the book does.** A world's tech has a "high common" level (the best for sale near the starport), a "low common" level (what most people have), an "achievement" set that can go higher (the research frontier) and a "novelty" level (rare, imported, a local prototype, or left by an older culture; pages 58 and 86). A starport class has a minimum tech level, so a port stays above its surroundings (class A at least 10, B 9, C 8, D 7, E 6; page 92). Tech "leaks" a little from the port into the land around it.
- **What we do today.** DESIGN.md:363 to 368 and world-layers.md `pre` and `post` use two bands, old world and now. The starport classes A to E are used already (DESIGN.md:368).
- **What it would change.** The `post` band has no way to say "most survivors are low, but the port town is higher" or "this high-tech piece is a relic". A third value, "relic level", would give loot and POI gating a clear rule. The starport floor is a cheap rule that keeps a ruined class-A port from being low tech. Size: small, a field and one clamp.

### 11. Altitude and water effects on local temperature

- **What the book does.** Temperature drops 1 °C for every 200 m of height (page 93). Near a large body of water (within about 5 km) the nearby land is 1 to 6 °C cooler in summer and warmer in winter. Random local variation is the referee's choice.
- **What we do today.** DESIGN.md:255 gives biomes from temperature, humidity and altitude, with no lapse figure. The hard cap is 1,060 m (DESIGN.md:1072).
- **What it would change.** A number for "how much colder is a 900 m peak": 4.5 °C by the book (real air is about 6.5 °C per km). The water effect gives coasts a milder climate, which a flat torus map can do per cell. Size: tiny.

### 12. A city ladder from one population number

- **What the book does.** One population digit sets a ladder of city tiers (pages 72 to 73). Tier 1 is rare and has the world's full digit. Each lower tier covers one digit less, takes its share of the remaining population, and has about ten times as many cities. The count for each tier is a simple expression of the leftover population and a die; the top few tiers are rolled one by one and the rest use the shortcut count. Cities in the top tier get a primary role; each remaining primary city rolls for another starport, and the orbit holds at most a tech-limited share of the population.
- **What we do today.** world-layers.md:245 to 248 gives how many people are alive now in four words (none, survivors, outposts, settled). DESIGN.md:370 says a world with a million or more people has at least one city. Region planning is in DESIGN.md:374.
- **What it would change.** If the owner wants a pre-fall population number, this gives a tier ladder that the region planner can read for how many towns of each size to lay out. It does not help the post-collapse people. Size: medium, only if we want pre-fall numbers on the record.

### 13. A field checklist for the world record

- **What the book does.** The Detailed World Data sheet (inside front cover, PDF page 2) is one page of about 65 entries in seven groups. It names what a complete world record should hold.
- **What we do today.** DESIGN.md:340 and world-layers.md hold the identity. The physical record is scattered across solar-systems.md, DESIGN.md section 4 and the code.
- **What it would change.** A checklist to find gaps. By my read, we have no rule for: spin period, eccentricity, seismic stress, volcano count, landmass and sea counts, lapse rate and per-world resource presence. Size: reading only.

### 14. Orbit eccentricity as a graded roll

- **What the book does.** A table gives eccentricity: mostly 0 to 0.02, a few at 0.05 to 0.25 (page 63, step 11). Its effect on temperature is tiny (plus or minus 30 times the eccentricity, in °C). That is too small to be real, since sunlight scales with the inverse square of distance.
- **What we do today.** solar-systems.md:328 says near-circles on rails, with only the wanderer and comets stretched.
- **What it would change.** Nothing needed. If the owner wants a mild eccentric spread on ordinary worlds, use real physics (sunlight at the near and far points, as 1 over distance squared), not the book's numbers. It would give gentle seasons on untilted worlds. Size: small, low value.

## 3. Things in the book that do not fit us

- **Icosahedron hex map, 500 hexes, hex size equals circumference over 35 (pages 87 to 91).** Our worlds are flat tori on a 1 m grid. The ordering of its terrain steps matches our own pass order, so there is nothing new.
- **Tectonic plates (sizes in hexes, converging, transversing, diverging boundaries; page 87).** Conflicts with decisions.md:162, "Fault lines, not plates". The mountain share formula tied to plate boundaries goes with it.
- **Planet density to gravity, and mass formulas (page 60).** Conflicts with "Gravity comes from size alone" (solar-systems.md:588).
- **Gas giant size, density and solid core (page 60).** Giants cannot be landed on, so the core type does nothing.
- **Orbit-number zone tables and the orbit AU list (pages 59, 62).** Our h scaling (solar-systems.md:13, step 2) does the same work and scales with brightness; the book's zones are set per star class by hand.
- **Binary and trinary luminosity at near, far and mean separation (page 67).** We already treat a close pair as L1 plus L2 and a wide pair as a bright far star on rails (solar-systems.md:246 to 247). A companion orbiting among the planets is outside our two kinds.
- **Asteroid belt profile (pages 61 to 62).** Its inner metal, middle mixed and outer carbon zoning is the same idea as solar-systems.md:368 to 376. Its body-size mix (about 30% near one predominant size, a few percent far larger) is the only extra; our fields are placed by hand (solar-systems.md:361).
- **Atmosphere composition sub-tables (taints: disease, gas mix, pollutants, sulfur, high or low oxygen; radiation, temperature, pressure for insidious air; page 64).** Conflicts with decisions.md:97, "no gas-mix job", air is described by how breathable it is.
- **Atmospheric pressure bands up to 750 atmospheres.** Our air thickness is a scalar by size class, 0.4 to 2.4 (DESIGN.md:1073).
- **Government, law level, legal profile and punishment tables (pages 82 to 95).** Tabletop social flavour. We have no dialog or written logs, and factions use one demand rule, so a law-level digit has nothing to read it. Social outlook (progressive, aggressive, extensive) is covered by the `creed` and `presence` layers.
- **Zero-population explanations, planetary defence guns, quake saving throws, vehicle and weapon range modifiers.** Referee advice for a tabletop game, not generation.
- **Survey ship, equipment sheets, Scout service history.** Gear and lore, not generation.
