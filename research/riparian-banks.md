# Riparian banks: what grows beside water, and what the ground is (study, 16 Dec 2026)

Planning's settling of it (16 Dec), which wins over the study below: (1) "frozen" is the game's own frozen line (BiomeRules.cs `SnowC`, -10 °C, or the liquid's own freezing point), not a yearly mean under 0 °C, since the study's own willow banks [S3] stand where the mean is well below freezing; (2) a frozen bank is ice; (3) "reed" below stands for whatever waterside plant the world's own flora rolls, not always reeds (owner, 16 Dec), and a tall stand is 2 to 4 m; (4) cracked mud stands on dry worlds' slow banks, with no seasonal rivers; (5) every width and cut-off marked "est." is a starting value for the job to tune, not a fact. The job is root-fix-tasks.md "Living banks, glowing seas and the pine band".

Sources are marked [S] with a URL, or "est." where I could not source a figure. Web searches used generic ecology terms only.

## (a) Corrected bank table (rows are world facts, never a type)

Facts read per cell: life (none, native, alien), the year's mean temperature against the world's liquid's freezing point, humidity, water speed (channel drop per cell from `RiverLevel` and `Downstream`, with `RiverFlow` for size), bank slope, bank height above the water, river or lake.
Cut-offs are estimates unless marked: slow = channel drop under about 0.2% (est.), gentle bank = slope under about 0.15 (est.), low bank = under about 1 m above the water (est.).
Plants come from the world's own flora; the "strip" is each side of the water.

| # | Condition | What grows, from the water outward | Strip width, each side (metres, at our scale) | Reeds: height, density | Ground at the edge, then just behind | Wet band |
|---|---|---|---|---|---|---|
| 1 | No liquid anywhere (dead dry) | Nothing; dry bed only | 0 | none | The land's own rock or regolith; a dry bed is bare | 0 |
| 2 | Dead, with a liquid | Nothing | 0 | none | Fast or steep: gravel and cobble [S6]. Slow and gentle: silt or mud [S6]. Lava: chilled glassy rim (Obsidian today). Then the land's own ground | 1 to 3 m on a river, 5 to 20 m on a gentle lake or sea margin (est.) |
| 3 | Life, frozen (mean under the liquid's freezing point) | Nothing living at the edge. Alien or native, the ground is ice and frozen ground | 0 to 10 (est.) | none | Ice and frozen silt, shingle where steep; never mud | Frozen, so 0 |
| 4 | Native, cold but not frozen (tundra, boreal), any wetness | Sedge and low willow shrub on thawed floodplain, tall shrub on warmer reaches [S3]; spruce or pine behind | 5 to 30 (est.); wide floodplain terraces run 50 to 250 m [S3] | None on fast water. Lake shelters on the milder edge only, 1.5 to 2 m (est.) | Cold wet silt and peat at slow edges, gravel bars where fast. Permafrost keeps the ground wet and soft | 2 to 10 m (est.) |
| 5 | Native, mild, wet, slow water, low gentle bank (river or lake) | Reed bed in the shallows, then sedge and grass, then willow or alder carr [S2], then forest | Reed 3 to 15 (est.). Whole green strip 15 to 100: guideline buffers run 7 to 100 m, observed retained strips on small streams 4 to 15 m [S1] | Real: up to about 4 m, over 100 shoots/m² in pure stands [S2]. Water at most about 0.6 to 2 m deep [S2, S5] | Mud and wet silt at the water, fine soil behind [S6] | 5 to 20 m on lakes, 2 to 8 m on rivers (est.) |
| 6 | Native, mild, fast or steep bank | Shrubs and riparian trees; no reeds. Reeds are damaged by fast flow and floods [S2] | 5 to 30; scales with river width (0.5 to 2 widths, est.) | none | Gravel, cobble or rock at the edge; coarsest material by the channel, fines farther back [S6] | 1 to 3 m |
| 7 | Native, hot and wet | As row 5 but denser: reeds in slow water, then palms, thick shrub, jungle trees | Wider than row 5: 20 to 150 (est.) | As row 5, up to 6 m in the warm Danube delta [S2] | Mud and silt, dark with litter | 5 to 20 m |
| 8 | Native, hot and dry | Narrow green strip: grass, shrubs, palms or gallery trees; reeds only at slow or lake edges | 5 to 40, shrinking with river size and falling humidity (est.). Dry-land strips can be as wide as those on bigger perennial rivers where floods reach far [S4] | Short, sparse, only where slow | Pale silt, wet sand at the edge, gravel in washes, cracked dry mud behind where the water falls away (est.) | 1 to 5 m |
| 9 | Alien life | Glowing moss on slow, wet edges; spore marsh where it is also low and flat; moss and mushrooms elsewhere. The water glows | Same strip rules as rows 5, 6 and 8 by speed and wetness | None (no reeds) | Same ground rules as the native rows: mud where slow, gravel where fast, ice where frozen | As native |

A frozen bank is never a plant bank. The 32 m map cell is wider than most real strips, so a bank's metres must come from distance to the traced river line (`River.Width`) at the surface, not from whole cells.

## Evidence for the sourced figures
- [S1] Guideline buffers about 7 to 100 m; observed retained buffers about 15 m (Finland), 4 m (Sweden), 8.9 m (Canada); buffers widen with stream size and slope: https://www.epa.gov/sites/production/files/2019-02/documents/riparian-buffer-width-2005.pdf and https://www.epa.gov/system/files/documents/2021-11/bmp-riparian-forested-buffer.pdf. This is search-result text; I could not read the PDFs myself, so treat as secondhand.
- [S2] Common reed: negligible or slow flow, damaged by moderate current, depth 0 to 5 m (about 0.75 m in poor lakes, a third of the shoot above water), 4 m (UK), 6 m (Danube), over 100 shoots/m², tolerates shade but is suppressed by alder or willow carr, lives in lakes, ditches and sluggish lowland rivers: https://www.marlin.ac.uk/habitats/detail/304/phragmites_australis_swamp_and_reed_beds
- [S3] Arctic riparian is mostly willow shrub on gravel bars, floodplains and lower terraces; terrace sequence 50 to 250 m: https://www.geobotany.org/library/pubs/SchickhoffU2002_pcoe_32_145.pdf (search result text only).
- [S4] Ephemeral dryland streams can carry forests as wide as perennial rivers; cottonwood needs floods: https://pubs.usgs.gov/publication/1015245
- [S5] Reed depth limit about 60 cm in one experiment: https://www.ps.ueb.cas.cz/pdfs/phs/2021/02/02.pdf (search result text only).
- [S6] Silt stays suspended at about 0.1 cm/s but takes about 60 cm/s to lift; at 100 cm/s cobbles stay on the bed; coarse material settles at the channel edge, fines farther out: https://opentextbc.ca/physicalgeology2ed/chapter/13-3-stream-erosion-and-deposition/. Mudflats need cohesive sediment and low slope: https://www.vliz.be/imisdocs/publications/ocrd/53284.pdf (search result only).
- Not sourced: all strip widths marked est., the slope and speed cut-offs, bank-height limit, tropical widths, cracked-mud and frozen-bank widths. No measured width figure for any biome by river size turned up; the 1.0 line is estimated.

## (b) What the current table gets wrong
1. "Tall dense reeds only where water is slow": right in kind [S2], but "bank low and not frozen" omits depth and fast flood tolerance; speed is absent in code today (BiomeRules.cs:59, 73 read life only).
2. Frozen banks: today `!frozen` is tested only against the world's liquid snow line (BiomeRules.cs:68), so a cold living bank gets the same Riverbank as a warm one if it is above the snow line. Rows 3 and 4 need their own result (shrub or ice, not reeds) [S3].
3. Cold native banks: the table gives "plainer banks", but arctic banks are shrub-rich and the most productive ground [S3]; they are not plain.
4. Dry warm worlds: "grass, palms, shrubs, reeds" is too lush for fast or ephemeral water; reeds belong only to slow edges, and washes are gravel [S4, S6]. The old Oasis (3ac2f020 Archetypes.cs:275, 291) was also per-type: only two types had it, and its mix had reeds 0.25 everywhere (PlanetFlora.cs:275).
5. "Dead worlds: nothing" is right for plants but misses the ground: a dead world with a liquid still has wet edges, gravel and silt (row 2). Lava worlds already take Obsidian (BiomeRules.cs:59).
6. Alien life: GlowMoss is never a bank today (BiomeRules.cs:59 gives SporeMarsh only); GlowMoss exists only as a mild-band ground (BiomeRules.cs:103). The table is right that it should be a bank, but it also needs rule 9's speed and wetness reading.
7. Lakes: the table says "lakes as well as rivers" but lakes are Water cells whose edge gets the sea's Coast shore (Hydrology.cs:138-143, BiomeRules.cs:74). Nothing separates a lake from the sea in the map today.
8. "Tall" reeds: today 1.2 to 2.2 m (Herbarium.cs:542); real stands reach 4 m and more [S2]. They are not tall by real standards.

## (d) Our code: what exists, what lacks

Has:
- Bank flag: `MarkBanks` (Hydrology.cs:119-148) flags land within 1 cell (2 for rivers wider than 16 m) of any river cell as `Riparian`, only where the cell has no other flag. River width = clamp(3 + 4.5*sqrt(flow/0.25), 4, 40) m (Hydrology.cs:108-109); wider than 16 m means catchment over about 2.1 km².
- Bank biome: BiomeRules.cs:59 (native Riverbank, alien SporeMarsh, lava Obsidian, dead none) and :73 (slope under 0.6, not frozen).
- Cell size 32 m on every world (PlanetGenerator.cs:19, used at PlanetWorld.cs:248), so a bank is about 32 m (reach 1) or 64 m (reach 2) wide on 8, 16 and 64 km worlds alike. The orbit map is coarser: cell = width/512 (BodySurfaces.cs:131), so its banks are 16 m, 31 m and 125 m per cell on 8, 16 and 64 km worlds, which disagrees with the surface.
- Colours: ground Riverbank 4d6c33 and Oasis 55783a (BiomeLook.cs:38, 50); GlowMoss 3a8676, SporeMarsh 5e6a35 (:65, 67); Swamp 4f5a31 (:41); Beach c8b386 (:30); SaltFlat dcd4c2 (:45); Obsidian 201b24 (:60); IceTundra 888e96 (:53); Frost cdd1d6 (:74). Hand-table twins at :89-111. Glow 30ffc0*0.18 for GlowMoss (:120).
- Plants: Riverbank shrub 4 + broadleaf 1.6 (:142); Oasis palm 3, shrub 3 (:154); GlowMoss mushroom, crystal, jungle tree (:172); SporeMarsh mushroom, jungle tree, shrub (:174). Cover mix: Riverbank grass 0.68, reed 0.3; Oasis grass 0.7, reed 0.25; GlowMoss moss 0.65; SporeMarsh grass 0.3, reed 0.3, pins 0.35 (PlanetFlora.cs:266-283).
- Reeds: height 1.2 to 2.2 m, 6 to 8 fronds, 0.28 to 0.45 m spread (Herbarium.cs:542). Placement: 0.62 m grid, about 2.6 points/m²; reed chance = mix.Reed x field factor (0.2 to 1) x CoverDensity (0.2 to 1.2, PlanetFlora.cs:137), so at most about 0.3 x 1.2 x 2.6 = 0.9 tufts/m², usually 0.2 to 0.8 (CoverBuilder.cs:75-91). Skips river cells, under 0.1 m above water, over 1.6 m above water except in swamp, spore marsh, hot spring, oasis, riverbank biomes (:91). Tufts show only within 30 to 112 m (:35).
- Mud-like ground: `RiverBed` colour (dark fines, GroundPalette.cs:236-238, used FarBuilder.cs:254) and `Seabed` wet-sand colour. `Wet()` (GroundPalette.cs:359) darkens the ground to the seabed colour over the last 0.6 m above the sea's level, but only against the world's sea level, not a lake's or a river's own level.
- Per-cell values: `Temperature`, `Humidity` (an air-moisture field, not ground wetness), `Slope`, `Elevation`, `RiverFlow`, `RiverLevel`, `Downstream`, flags Water, River, Riparian, Coast (WorldMap.cs:61-83, Biome.cs:50-56).
- Previous version: 3ac2f020 chose bank biome per type (`RiverbankBiome`) and required warmth over 0.08 (BiomeRules.cs:43-44); ice types took IceTundra, lava Obsidian, alien types GlowMoss or SporeMarsh. Same flags and widths.

Lacks (worked out, not stored):
- Water speed: derive from `RiverLevel[c]-RiverLevel[down]` over the step, with `RiverFlow`; not stored.
- Bank height: `Elevation` of the bank cell minus the neighbouring river cell's `RiverLevel`; derivable.
- Lake against river against sea: no flag. Needs a connected-water pass (a Water component not touching the sea).
- Ground wetness as a value: none. `Humidity` is the nearest; bank ground would be read from distance to water.
- Mud, silt, gravel and shingle as ground kinds: none. Only the colours above can stand in.
- Reed taller than 2.2 m; reeds only on slow water; frozen-bank rule.
- Cost limit: cover density is capped by `CoverDensity` 0.2 to 1.2 and a 112 m reach; real budget lives in T4.10 (not read).

## (c) Measurable checks (fresh worlds, several types)
1. Reed tufts counted per bank cell: zero where channel drop is over the cut-off, the bank is frozen, life is dead or alien, or depth is over 1 m; positive on most slow, low, warm, wet native banks.
2. Every bank cell's biome is in the set its facts allow (native: shrub, reed, grass; alien: moss or marsh; dead: none; frozen: ice), on 40 worlds.
3. Bank width in metres from the traced river, per river width class: monotone with river size, and the same at 8, 16 and 64 km; lakes show bank on at least 80% of their wet-world perimeter.
4. Ground: sampled colour at the waterline is darker than at 30 m behind it; slow banks pick mud, fast banks gravel; the dry-world wet band under 5 m.
5. Walk frame time through the densest reed bed at the lowest preset: at most 16.7 ms.

## Empyrion and other games (lessons only)
Empyrion's water edges are bands of height above sea level in each planet's biome file, not river banks (it has no rivers; water is only at sea level): Temperate `Beach` is height under sea+4 with temperature over 0, and carries heavy reed (density 2.0) and rocks; `WaterSwamp` is under sea+4 with humidity over 0.63 and temperature over 20, reeds 0.30 and cattail 0.04; Arid `Marsh` is sea+1 to +3 with humidity over 0.26 and temperature 15 to 25, palms and bushes; `Oasis` is under sea+10 with temperature 15 to 35, `OasisEdge` under sea+14; Snow `Shore` is under sea+2 with temperature over -5, rocks only; Alien `Biofilm` is under sea+5 with no climate test, glowing alien growth.
Lesson: edge biomes read height over the water plus temperature and humidity, and cold shores carry rock, not reeds. Our docs' notes say little on banks: SpaceEngine has one beach width setting (floorplan-refs/15-spaceengine-params.csv:89, 0.0015 of radius), and rivers need a liquid (15-spaceengine-lessons.md:85); KCD and Zomboid notes are about siting by water, not planting (13-kcd-lessons.md:97-99).

## (e) Questions for the owner
1. Real reeds reach 2 to 4 m and thicken to over 100 shoots/m²; ours stand 1.2 to 2.2 m at under 1 tuft/m². Do "tall dense reeds" mean taller than today's form?
2. On dry worlds rivers are often seasonal; should a dry world's bank show a dry cracked bed behind the green strip?
3. Should a frozen bank be ice and frozen silt even where a world is wet enough for plants?

Could not verify: strip widths by river size (none found), reed shade and slope limits (only the search-result summary), the PDFs marked "search result only", the T4.10 budget numbers.
