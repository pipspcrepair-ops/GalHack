# Resource directory

Where to look before discussing, briefing or making anything (owner, 14 Dec 2026: "we need a proper directory that points agents to resources they need when discussing it"; "I guess it's part of a broader design guide, that include our symbols"; "we should have some lessons for ships, bases, hover craft and dungeon from Empyrion, and everything else from the other games that were looked at. This should include lessons taken from SpaceEngine").

How it is used:
- `python tools/maker.py <topic or what is being made>` prints the entries that match, with each section's live line number, plus "Shared by everything" below.
- A hook gives that packet to every GalHack agent whose brief makes a place or structure, as it starts. The docfind hook names the matching entries on every owner message.
- `python tools/maker.py --check` lists any entry that no longer points at a real file or section. Run it after moving or renaming a section.

Paths: a bare name is in the docs branch (G:/GalHack-wt/docs-staging); `floorplan-refs/`, `reference-photos/`, `research/`, `empyrion-refs/`, `mockups/`, `ship-forms/` and `signs/` are under G:/GalHack-docs. `file > heading` points at a section; read it in full. decisions.md wins over everything here. Reference games are reference only: follow designs, numbers and mechanics closely, never copy files, art, text or code.

Format of an entry (maker.py reads it): a `### ` title, a `words:` line naming it, then `- rules:`, `- lessons:`, `- references:` and `- tools:` lines, items split by `;`.

## Shared by everything

### Signs, symbols and sigils
words: sign, signs, symbol, symbols, sigil, sigils, emblem, flag, flags, banner, stencil, mark, marks, icon, icons, pictogram, warning, hazard, wayfinding, deck marker, zone marker
- rules: signs/README.md > Colour system; signs/README.md > Level pips; signs/README.md > Frame; signs/README.md > The geometric language; signs/README.md > Shared motifs; signs/README.md > Stencils; signs/README.md > Traveller marks; signs/README.md > Faction sigils; signs/README.md > Deck and zone markers; signs/README.md > Husks and Hollows; signs/README.md > Originality check; root-fix-tasks.md > F18 Cloth flags, and every symbol a texture; root-fix-tasks.md > F53 The sign set in the world
- lessons: floorplan-refs/21-wayfinding-lessons.md > Route signs; floorplan-refs/21-wayfinding-lessons.md > Mounting height and stand-off; floorplan-refs/21-wayfinding-lessons.md > Department and wing marking; floorplan-refs/21-wayfinding-lessons.md > Level markers; floorplan-refs/21-wayfinding-lessons.md > Facility identity, shops and warnings; floorplan-refs/21-wayfinding-lessons.md > Ships and stations; floorplan-refs/21-wayfinding-lessons.md > Medium by tech level and culture; floorplan-refs/21-wayfinding-lessons.md > Ruin and age; floorplan-refs/21-wayfinding-lessons.md > Ideal places for signs; floorplan-refs/21-wayfinding-lessons.md > Where a sign must never go; floorplan-refs/21-wayfinding-lessons.md > Conflicts; floorplan-refs/21-wayfinding-lessons.md > Checks; floorplan-refs/21-wayfinding-lessons.md > Symbol gaps (additions to the existing set in signs/); floorplan-refs/21-wayfinding-stats.csv
- references: signs/png; signs/svg-stencil; signs/marks; signs/sigils; signs/restyle

### Looks, palette and era
words: look, looks, palette, colour, color, style, styles, livery, era, eras, 70s, foss, greyed, detail
- rules: DESIGN.md > 1. Overview; decisions.md > Styles change the form; craft-design-rules.md > 1. Intent and looks; place-patterns.md > 3. Tech level
- references: reference-photos/palette-70s-scifi; reference-photos/eras; reference-photos/places-look; reference-photos/shaping; reference-photos/shadows; floorplan-refs/05-photos-and-concepts.md > 1970s concept art; floorplan-refs/05-photos-and-concepts.md > Pre-modern reference photos; floorplan-refs/08-chrome-pass.md (photos only, no numbers)

### House rules for anything made
words: overlap, float, floats, z-fighting, door, doors, scale
- rules: working-rules.md > Working rules; poi-kinds-spec.md > Rules every kind follows; place-patterns.md > 7. The standard a redone place must pass; craft-design-rules.md > 2. What a human builder would never accept; one-metre-grid.md
- tools: python G:/GalHack-wt/docs-staging/tools/docfind.py <terms>

### World layers: who made it and where it stands
words: world layer, world layers, layer, layers, people, fall, present, surface, theme, themes, tech level, era, gravity, air, danger, faction, factions, culture
- rules: world-layers.md > 2. The stack at a glance; world-layers.md > 3. Rules kept; world-layers.md > 4.1 The body: what the world is; world-layers.md > 4.2 The people: who lived here and how; world-layers.md > 4.3 The fall: what happened; world-layers.md > 4.4 The present: who and what is here now; world-layers.md > 4.5 The surface: what you meet; world-layers.md > 4.6 Room dressing sets; world-layers.md > 5. Themes: what's left; world-layers.md > 7. Compatibility rules; world-layers.md > 11. Owner's decisions; world-themes.md > A. Exodus and abandonment; world-themes.md > Apocalypses: how this world fell; world-themes.md > How apocalypse, theme and tech level combine; world-themes.md > Occupancy; world-themes.md > How the generator uses a theme as data; world-themes.md > New POI families, by number of entries that want them; world-themes.md > World types; DESIGN.md > 4. World generation
- references: layer-coverage.md > 5. The 15 missing references with the most weight; layer-coverage.md > 2. Themes; layers-impact.md
- tools: G:/GalHack-wt/docs-staging/world-layers-tools/roll_worlds.py

### The owner's words and where things stand
words: owner, decision, decisions, ruling, rulings, playtest, bug, bugs, built, state
- rules: decisions.md; decisions-verbatim.md; DESIGN.md > 2. Design pillars; root-fix-tasks.md
- references: playtest-list.md; decided-vs-built.md; lessons-check.md; README.md; computer-notes.md; reference-photos/playtest-1108; reference-photos/playtest-1114

## Core structures (lessons from Empyrion)

### Ships and stations
words: ship, ships, vessel, craft, frigate, carrier, fighter, freighter, corvette, cruiser, shuttle, lander, capital, station, hulk, blueprint, cockpit, deck, decks
- rules: craft-design-rules.md; craft-design-rules.md > 12. How a ship's rooms are designed, with or without the owner; ship-room-judge.md; ship-forms.md; stock-blueprints-proposal.md; root-fix-tasks.md > T7.39 The stock blueprint library, rebuilt; ship-weapons-spec.md; DESIGN.md > 12. Structure classes and components; DESIGN.md > 13. Power, fuel and mass; DESIGN.md > 14. Movement, flight and travel; DESIGN.md > 16. Boarding and core hijacking; craft-design-rules.md > 9. Every catalogue row, by role; craft-design-rules.md > 6. Systems: enough of each; device-sizes-table.md > Component directory; ship-forms.md > Rules for every big ship; ship-forms.md > Body plans by faction; ship-forms.md > Small craft; ship-forms.md > Crashes; ship-forms.md > Interiors that work; ship-forms.md > Gates; ship-weapons-spec.md > Fixed guns; ship-weapons-spec.md > Turrets and heavy turrets; ship-weapons-spec.md > Faces, seals and arcs; space-pois.md > 6. Structure families; place-patterns.md > 8.12 Ship and station interiors; place-patterns.md > 8.11 Space places
- lessons: floorplan-refs/25-empyrion-interiors-lessons.md > All rooms together (M); floorplan-refs/25-empyrion-interiors-lessons.md > Room by room; floorplan-refs/25-empyrion-interiors-lessons.md > What to copy; research/starship-interiors.md > 5. Principles that can be checked; research/starship-interiors.md > 6. Room by room for the frigate; floorplan-refs/09-empyrion-ship-plans.md > Hull dimensions per class, blocks; floorplan-refs/09-empyrion-ship-plans.md > Interior spans; floorplan-refs/09-empyrion-ship-plans.md > Third pass: interiors per craft class and deck-slice plans; floorplan-refs/09-empyrion-ship-plans.md > Rooms and corridors; floorplan-refs/09-empyrion-ship-plans.md > Stock blueprints and ship figures; ship-forms.md > What Empyrion's ship blueprints show; ship-forms.md > Rules for every big ship; ship-forms.md > Interiors that work; floorplan-refs/04-sealed-ships-eras.md > 5. Ships (general arrangement); floorplan-refs/04-sealed-ships-eras.md > 6. Space station modules; floorplan-refs/12-layout-digest.md > shipyard / spaceport (6 Empyrion references); grid-figures.md > 6. Interiors per craft class; floorplan-refs/19-rimworld-lessons.md > Kinds we had no lesson for; ; floorplan-refs/21-wayfinding-lessons.md > Ideal places for signs
- references: ship-forms; F:/Galhack test/interior-refs (fictional ship interiors by room, Empyrion's under empyrion/, never in the repository); reference-photos/ships; floorplan-refs/images/09-empyrion; research/Book_2_Starships.pdf; Empyrion configs at Z:/Steam/steamapps/common/Empyrion - Galactic Survival (read only)
- tools: python G:/GalHack-wt/docs-staging/tools/components.py

### Hovercraft
words: hovercraft, hover, hv, bike, hoverbike
- rules: craft-design-rules.md; decisions.md > Design ships, bases and hovercraft as a human builder would; DESIGN.md > 12. Structure classes and components; DESIGN.md > 14. Movement, flight and travel; craft-design-rules.md > 9. Every catalogue row, by role; craft-design-rules.md > 6. Systems: enough of each; device-sizes-table.md > Component directory
- lessons: floorplan-refs/09-empyrion-ship-plans.md > Hull dimensions per class, blocks; floorplan-refs/09-empyrion-ship-plans.md > Third pass: interiors per craft class and deck-slice plans; floorplan-refs/09-empyrion-ship-plans.md > Extra deck plans; ship-forms.md > Small craft
- references: floorplan-refs/images/09-empyrion; reference-photos/ships
- tools: python G:/GalHack-wt/docs-staging/tools/components.py

### Bases (player and NPC)
words: base, bases, npc base, enemy base, player base, flying base, outpost, compound, headquarters, command
- rules: craft-design-rules.md; poi-kinds-spec.md; place-patterns.md > 1. Per place category; root-fix-tasks.md > F13; DESIGN.md > 11. Building system; DESIGN.md > 12. Structure classes and components; DESIGN.md > 17. NPCs, factions and threats; craft-design-rules.md > 9. Every catalogue row, by role; craft-design-rules.md > 6. Systems: enough of each; device-sizes-table.md > Component directory; ship-weapons-spec.md > Turrets and heavy turrets; place-patterns.md > 8.6 Settlement layout; place-patterns.md > 8.9 Encounters and loot by depth
- lessons: floorplan-refs/09-empyrion-ship-plans.md > Hull dimensions per class, blocks; floorplan-refs/09-empyrion-ship-plans.md > Third pass: interiors per craft class and deck-slice plans; floorplan-refs/09-empyrion-ship-plans.md > Extra deck plans; floorplan-refs/12-layout-digest.md > military / command (6 Empyrion references); floorplan-refs/12-layout-digest.md > outpost (6 Empyrion references); floorplan-refs/12-layout-digest.md > city / colony (6 Empyrion references); floorplan-refs/01-civic-institutional.md > 9. Bunker and military base; floorplan-refs/19-rimworld-lessons.md > Faction bases; floorplan-refs/19-rimworld-lessons.md > Camps, outposts and work sites; floorplan-refs/19-rimworld-lessons.md > Rooms judged by their contents
- references: floorplan-refs/images/09-empyrion; reference-photos/bunker
- tools: python G:/GalHack-wt/docs-staging/tools/components.py

### Dungeons and large POIs
words: dungeon, dungeons, poi, pois, dark site, lab, laboratory, temple, shrine, ruin, ruins, vault, precursor, derelict, wreck, crash site, prison, mine, refinery
- rules: poi-kinds-spec.md; place-patterns.md > 2. Encounters; place-patterns.md > 6. Generator checklist; space-pois.md > Ground POI families to add; space-pois.md > 6. Structure families; sealed-places-spec.md > 1. Where a place is sealed; sealed-places-spec.md > 2. The sealed kit; sealed-places-spec.md > 4. Ruin and breach; decisions.md > False walls hide caches; place-patterns.md > 8.8 Dungeons and complexes; place-patterns.md > 8.9 Encounters and loot by depth; place-patterns.md > 8.3 Adjacency and circulation; place-patterns.md > 7. The standard a redone place must pass; place-patterns.md > 9. Disagreements side by side; place-patterns.md > 10. Dropped by owner rulings; place-patterns.md > 11. For the owner
- lessons: floorplan-refs/09-empyrion-ship-plans.md > Largest POIs; floorplan-refs/12-layout-digest.md > dark site / lab (6 Empyrion references); floorplan-refs/12-layout-digest.md > ruin / abandoned (6 Empyrion references); floorplan-refs/12-layout-digest.md > temple / shrine (6 Empyrion references); floorplan-refs/12-layout-digest.md > prison (3 Empyrion references); floorplan-refs/12-layout-digest.md > mine / refinery (6 Empyrion references); floorplan-refs/12-layout-digest.md > medical (4 Empyrion references); floorplan-refs/12-layout-digest.md > comms / radar (6 Empyrion references); floorplan-refs/12-layout-digest.md > factory / production (6 Empyrion references); floorplan-refs/12-layout-digest.md > farm / hydroponics (6 Empyrion references); floorplan-refs/12-layout-digest.md > trade station / market (6 Empyrion references); floorplan-refs/16-underrail-lessons.md > Entrances, locks and choke points; floorplan-refs/19-rimworld-lessons.md > Ancient complexes (dungeons); floorplan-refs/19-rimworld-lessons.md > Threats in complexes; floorplan-refs/19-rimworld-lessons.md > Kinds we had no lesson for; floorplan-refs/19-rimworld-lessons.md > Prefabs: composing rooms; floorplan-refs/20-alien-structures-lessons.md > Ancient Precursor places; floorplan-refs/20-alien-structures-lessons.md > Generator checks; floorplan-refs/23-placement-audit.md; floorplan-refs/23-placement-stats.csv
- references: floorplan-refs/images/09-empyrion; empyrion-refs; sci-fi-inspirations.md > POI families and ruins; layer-coverage.md > 5. The 15 missing references with the most weight

### Alien places: grown, machine, Precursor and native
words: alien, aliens, vharn, kessari, precursor, hive, nest, nests, mound, mounds, reef, grown, carapace, lattice, temple, shrine, cathedral, library
- rules: poi-kinds-spec.md > 2. The redo of existing kinds, in order; decisions.md > Truly alien structures get their own study; world-layers.md > 4.5 The surface: what you meet; ship-forms.md > Body plans by faction
- lessons: floorplan-refs/20-alien-structures-lessons.md > What every alien kind shares; floorplan-refs/20-alien-structures-lessons.md > Builders' bodies and societies; floorplan-refs/20-alien-structures-lessons.md > World physics; floorplan-refs/20-alien-structures-lessons.md > Grown faction places (Vharn carapace); floorplan-refs/20-alien-structures-lessons.md > Machine-built places (Kessari lattice); floorplan-refs/20-alien-structures-lessons.md > Ancient Precursor places; floorplan-refs/20-alien-structures-lessons.md > Native creature-built places; floorplan-refs/20-alien-structures-lessons.md > Generator checks; floorplan-refs/20-alien-structures-stats.csv; place-patterns.md > 1.3 High-tech categories (Empyrion, planet places)
- references: alien-peoples.md; lessons-check.md

## Places on the ground (lessons from 7 Days to Die, Project Zomboid, Kingdom Come, Dwarf Fortress, Cataclysm, Underrail, RimWorld, wayfinding standards, measured studies of non-human builders and real plans)

### Buildings
words: building, buildings, tower, towers, skyscraper, office, apartment, hotel, motel, house, houses, church, factory, warehouse, farm, hospital, clinic, school, library, shop, store, market, mall, restaurant, bar, police, fire station, garage, gas station, fuel station, parking, utility works, power plant, steelworks, water works, sewage, airport, spaceport, launch site, port, dock, shipyard, rail
- rules: poi-kinds-spec.md; place-patterns.md > 1. Per place category; place-patterns.md > 7. The standard a redone place must pass; place-patterns.md > 8.1 Room programmes and room roles; place-patterns.md > 8.2 Room sizes; place-patterns.md > 8.3 Adjacency and circulation; place-patterns.md > 8.4 Storeys and vertical links; place-patterns.md > 8.5 Dressing density; place-patterns.md > 8.13 Layout lessons from rooms we built; place-patterns.md > 6. Generator checklist; place-patterns.md > 9. Disagreements side by side; place-patterns.md > 10. Dropped by owner rulings; place-patterns.md > 11. For the owner
- lessons: floorplan-refs/12-layout-digest.md > Modern; floorplan-refs/10-7dtd-prefabs.md > Size by category (POIs; name/tag/theme match), median [min-max] x,y,z m; floorplan-refs/14-zomboid-lessons.md > Footprints and storeys by kind; floorplan-refs/14-zomboid-lessons.md > Room programmes and sizes; floorplan-refs/14-zomboid-lessons.md > Doors and windows; floorplan-refs/01-civic-institutional.md; floorplan-refs/02-housing-commerce.md; floorplan-refs/03-industry-transport.md; floorplan-refs/06-fuel-stations.md; floorplan-refs/07-ports-docks-shipyards.md; floorplan-refs/19-rimworld-lessons.md > Rooms judged by their contents; floorplan-refs/19-rimworld-lessons.md > Room sizes and adjacency; floorplan-refs/19-rimworld-lessons.md > Prefabs: composing rooms; floorplan-refs/21-wayfinding-lessons.md > Ideal places for signs
- references: reference-photos/places-look; research/nickmcd-simulations.md > 7. Buildings (for F2 and the place generator); reference-photos/places-yard; reference-photos/airports; reference-photos/spaceports; floorplan-refs/images; sci-fi-inspirations.md; layer-coverage.md > 5. The 15 missing references with the most weight

### Towns, cities and villages
words: town, towns, city, cities, village, villages, settlement, settlements, street, streets, lot, lots, district, districts, block, colony
- rules: poi-kinds-spec.md > 2. The redo of existing kinds, in order; place-patterns.md > 4. Map layout; world-layers.md; decisions.md > High-gravity worlds have no cities as we know them; place-patterns.md > 8.6 Settlement layout; place-patterns.md > 8.7 Siting and spacing on the map; place-patterns.md > 6. Generator checklist; place-patterns.md > 7. The standard a redone place must pass; place-patterns.md > 9. Disagreements side by side; place-patterns.md > 10. Dropped by owner rulings; place-patterns.md > 11. For the owner
- lessons: floorplan-refs/14-zomboid-lessons.md > Streets and blocks; floorplan-refs/14-zomboid-lessons.md > Lots and setbacks; floorplan-refs/14-zomboid-lessons.md > Building mix and districts; floorplan-refs/13-kcd-lessons.md > Settlement ladder; floorplan-refs/13-kcd-lessons.md > Village plan; floorplan-refs/13-kcd-lessons.md > Land belts round villages and towns; floorplan-refs/13-kcd-lessons.md > Fields, pasture and woods; floorplan-refs/12-layout-digest.md > city / colony (6 Empyrion references); floorplan-refs/04-sealed-ships-eras.md > 7. Medieval village; research/cdda-mapgen.md; floorplan-refs/24-cyberpunk-cyborgs-lessons.md; floorplan-refs/24-cyberpunk-cyborgs-lessons.csv
- references: reference-photos/places-viewer; reference-photos/places-yard

### The world map: siting, spacing, roads and territory
words: map, siting, site, spacing, road, roads, territory, territories, overmap, placement, region, regions
- rules: world-layers.md; place-patterns.md > 4. Map layout; place-patterns.md > 8.7 Siting and spacing on the map
- lessons: floorplan-refs/17-df-lessons.md > Siting; floorplan-refs/17-df-lessons.md > Spacing; floorplan-refs/17-df-lessons.md > Territory; floorplan-refs/17-df-lessons.md > Roads; floorplan-refs/17-df-lessons.md > World parameters and rejection; floorplan-refs/13-kcd-lessons.md > Siting; floorplan-refs/13-kcd-lessons.md > Roads against slope; research/cdda-mapgen.md; floorplan-refs/19-rimworld-lessons.md > Map generation order, roads and siting; floorplan-refs/22-siting-audit.md; floorplan-refs/22-siting-stats.csv
- references: floorplan-refs/11-map-data-pointers.md

### Underground, stations and sealed places
words: underground, sealed, bunker, bunkers, metro, tunnel, tunnels, sewer, habitat, habitats, dome, domes, arcology, airlock, level, levels
- rules: sealed-places-spec.md > What is settled (quoted, not decided here); sealed-places-spec.md > 1. Where a place is sealed; sealed-places-spec.md > 2. The sealed kit; sealed-places-spec.md > 3. How a settlement is laid out: the one planner (S6); sealed-places-spec.md > 4. Ruin and breach; sealed-places-spec.md > 5. The forms sheet ("Styles change the form"); sealed-places-spec.md > Planning's defaults; sealed-places-spec.md > Settled by the owner; root-fix-tasks.md > F66 The start world is an ordinary world, and every once-inhabited town has its underground; place-patterns.md > 8.11 Space places; place-patterns.md > 8.12 Ship and station interiors; place-patterns.md > 8.4 Storeys and vertical links
- lessons: floorplan-refs/16-underrail-lessons.md > Stations and levels; floorplan-refs/16-underrail-lessons.md > Circulation; floorplan-refs/16-underrail-lessons.md > Room programme; floorplan-refs/16-underrail-lessons.md > Metro and tunnels; floorplan-refs/16-underrail-lessons.md > Depth layers; floorplan-refs/04-sealed-ships-eras.md > 1. Antarctic research stations; floorplan-refs/04-sealed-ships-eras.md > 2. Undersea and space habitats, Mars analogues; floorplan-refs/04-sealed-ships-eras.md > 3. Domes, arcologies, biospheres; floorplan-refs/03-industry-transport.md > 12. Metro and utility tunnels; floorplan-refs/19-rimworld-lessons.md > Kinds we had no lesson for; floorplan-refs/21-wayfinding-lessons.md > Ideal places for signs
- references: reference-photos/bunker

## Worlds and space (lessons from SpaceEngine)

### Planets, terrain, water and weather
words: planet, planets, world, worlds, moon, moons, terrain, landform, landforms, water, ocean, wetland, wetlands, swamp, marsh, bog, river, rivers, riparian, banks, ice, lava, gravity, atmosphere, air, weather, biome, biomes, climate
- rules: world-layers.md; DESIGN.md > 4. World generation; decisions.md > No weather telegraphs; world-themes.md; offworld-audit.md
- lessons: research/riparian-banks.md; research/terrain-lessons-fit.md (which terrain lessons the generator can use, where and how; read first); research/new-animals.md (new animal families and parts); research/gravity-and-life.md (what gravity does to animals and people; what was adopted is in decisions.md "Life is built for its world's gravity"); research/gravity-and-worlds.md (what high and low gravity do to land, air and climate; the adopted parts are in decisions.md "Mountains follow activity, gravity and air"); research/terrain-job-notes.md (the river, delta and ice jobs' pictures and background); research/deltas.md (kinds of river delta, parts, figures); research/geology-lectures.md (river bend sizes, fans, deserts and dunes, land shaped by ice, how rock breaks, coasts made by waves, reefs, salt flats); research/nickmcd-simulations.md (weather, wind, erosion, meanders, plates, dunes; with links and which code may be used); floorplan-refs/15-spaceengine-lessons.md > Classing: the world's facts first; floorplan-refs/15-spaceengine-lessons.md > Water, ice and lava; floorplan-refs/15-spaceengine-lessons.md > Landforms; floorplan-refs/15-spaceengine-lessons.md > Looks; floorplan-refs/15-spaceengine-lessons.md > The parameter list in short; floorplan-refs/20-alien-structures-lessons.md > World physics
- references: reference-photos/wetlands; reference-photos/riparian; reference-photos/streams; stream valleys, a geography course page (causes, no numbers): https://sites.class.unt.edu/~williams/geog_3350/examreviews/stream_valleys.htm; empyrion-refs; reference-photos/terrain; reference-photos/landforms; reference-photos/weather; the exoplanet weather paper (A&A 2023); unprocessed-empyrion-methods.md (raw notes, unchecked); John Harris's paintings (inspiration only, for the mood of weather and skies, never over realistic weather, never his colours, never copied, no pictures kept here)

### Plants and fungi
words: plant, plants, flora, tree, trees, forest, forests, fungi, fungus, mushroom, mushrooms, flower, flowers, vine, vines, carnivorous, grass, moss, lichen
- rules: DESIGN.md > 4. World generation; world-layers.md; layer-coverage.md; root-fix-tasks.md F24
- lessons: research/new-flora.md (new types, parts, dangerous and insect-eating plants, how a world picks); research/riparian-banks.md (plants on banks); research/gravity-and-worlds.md (plant height by gravity)
- references: reference-photos/wetlands; reference-photos/riparian

### Stars, systems and space
words: star, stars, sun, suns, system, systems, galaxy, nebula, nebulae, black hole, cluster, asteroid, asteroids, ring, rings, comet, orbit, space
- rules: solar-systems.md; space-pois.md > 2. The layers; space-pois.md > 3. How rolls chain; space-pois.md > 4. Orbital themes; space-pois.md > 5. Deep space themes; space-pois.md > 6. Structure families; space-pois.md > 7. Flavour tables; space-pois.md > 9. Reward and progression fit; space-pois.md > 12. Owner's decisions; decisions.md > Celestial bodies are real; offworld-audit.md; DESIGN.md > 14. Movement, flight and travel; place-patterns.md > 8.11 Space places
- lessons: floorplan-refs/18-spaceengine-space-lessons.md > Stars; floorplan-refs/18-spaceengine-space-lessons.md > Black holes; floorplan-refs/18-spaceengine-space-lessons.md > Nebulae; floorplan-refs/18-spaceengine-space-lessons.md > Star clusters; floorplan-refs/18-spaceengine-space-lessons.md > Galaxy structure; floorplan-refs/18-spaceengine-space-lessons.md > Small bodies and rings
- references: reference-photos/blackhole; mockups (galaxy-*, sky-*)

## Things inside

### Devices, parts and blocks
words: device, devices, part, parts, block, blocks, component, components, generator, thruster, turret, weapon, weapons, door, chair, container, constructor, shield, furniture, fitting, fittings
- rules: device-sizes-table.md > Component directory; one-metre-grid.md; shape-list.md; living-fittings-list.md; ship-weapons-spec.md; craft-design-rules.md > 4. Rooms, corridors and devices; grid-figures.md; DESIGN.md > 11. Building system; DESIGN.md > 12. Structure classes and components; DESIGN.md > 15. Combat; ship-weapons-spec.md > Fixed guns; ship-weapons-spec.md > Turrets and heavy turrets; ship-weapons-spec.md > Faces, seals and arcs
- lessons: floorplan-refs/09-empyrion-ship-plans.md > Device footprints; floorplan-refs/09-empyrion-ship-plans.md > Shapes and rotation
- references: G:/GalHack/asset-notes (the owner's notes from the asset viewer, branch proto/asset-viewer, not on test-build; each note's `seed` and `options` rebuild what they saw); Empyrion configs at Z:/Steam/steamapps/common/Empyrion - Galactic Survival (read only); G:/GalHack-docs/weapons-sheet-src
- tools: python G:/GalHack-wt/docs-staging/tools/components.py

### People, creatures and peoples
words: people, person, sleeper, sleepers, npc, npcs, creature, creatures, animal, animals, husk, husks, hollow, hollows, alien, aliens, species, faction, factions, culture, pose, poses, body, bodies
- rules: alien-peoples.md; research/new-animals.md; research/mega-fauna.md; research/gravity-and-life.md; body-language-and-sound.md; DESIGN.md > 17. NPCs, factions and threats; DESIGN.md > 16. Boarding and core hijacking
- lessons: research/culture.md; floorplan-refs/20-alien-structures-lessons.md > Builders' bodies and societies; floorplan-refs/24-cyberpunk-cyborgs-lessons.md; floorplan-refs/24-cyberpunk-cyborgs-lessons.csv; floorplan-refs/23-placement-audit.md; floorplan-refs/23-placement-stats.csv; research/creature-feel.md; research/creature-ai-review.md
- references: reference-photos/people-poses; mockups (beast-*); G:/GalHack-docs/pose-bench; the Pose Bench artifact https://claude.ai/artifact/AzRoFqLX7DqhYgDpXG4fAo (the owner's saved poses, `keyframes` collection)

### Weapons and combat
words: weapon, weapons, gun, guns, turret, turrets, ammo, armour, armor, shield, shields, damage, combat, grenade, explosive, melee
- rules: DESIGN.md > 15. Combat; weapon-ideas.md > 2. The parts; weapon-ideas.md > 3. Families; weapon-ideas.md > 5. How weapons interact with each other and the world; weapon-ideas.md > 6. Ammo, economy and modification; weapon-ideas.md > 7. Enemy use by faction, and what the player sees coming; weapon-ideas.md > 9. Tree fit; weapon-ideas.md > 11. Owner's decisions; ship-weapons-spec.md > Fixed guns; ship-weapons-spec.md > Turrets and heavy turrets; ship-weapons-spec.md > Faces, seals and arcs; decisions.md > Turrets: everything inside the box; decisions.md > Guns have bores, lasers don't
- references: weapon-ideas.md > 4. The weapons; weapon-ideas.md > 12. Research; G:/GalHack-docs/weapons-sheet-src; research/buffs-debuffs.md (ideas for buffs and debuffs, none ruled, F71)
- tools: python G:/GalHack-wt/docs-staging/tools/components.py

### Screens and UI
words: ui, hud, menu, menus, screen, screens, tab menu, toolbar, alert, alerts
- rules: DESIGN.md > 20. Diegetic UI; decisions.md > Words on screen
- references: reference-photos/ui; reference-photos/ui-empyrion; G:/GalHack-docs/font

### Costs, stats and pacing
words: cost, costs, price, mass, thrust, power, fuel, stats, balance, tier, tiers, unlock, unlocks, tech tree, trade, token
- rules: tech-tree-pacing.md; DESIGN.md > 22. Technology and production; trade-routes-proposal.md; DESIGN.md > 10. Resources, mining and crafting; DESIGN.md > 18. Economy, trading and logistics; DESIGN.md > 13. Power, fuel and mass
- lessons: floorplan-refs/09-empyrion-ship-plans.md > Blueprint counts
- references: Empyrion configs at Z:/Steam/steamapps/common/Empyrion - Galactic Survival (read only); Empyrion wiki and forums

## Code and structure

### How the code is built
words: code, generator, architecture, test, tests, prototype, refactor, merge
- rules: ARCHITECTURE.md; working-rules.md > Code standards; DESIGN.md > 21. Design risks and what to prototype first
- references: code-audit.md; structure-audit.md; silent-failure-audit.md; test-audit.md; test-coverage-audit.md; offworld-audit.md; decided-vs-built.md

## Every doc

Every file and folder below must be named somewhere in this directory; `tools/maker.py --check` fails on any doc, lessons file or reference folder that is not. When a doc is added, place it under its topics above and here.
- docs: DESIGN.md; ARCHITECTURE.md; README.md; decisions.md; decisions-verbatim.md; working-rules.md; root-fix-tasks.md; root-fix-history.md; playtest-list.md; docs-map.md; resource-directory.md; computer-notes.md
- generated: docs-map.md (tools/docfind.py --map)
- sound: G:/GalHack-docs/music-samples (reference-music shortlist: music-shortlist.html)
