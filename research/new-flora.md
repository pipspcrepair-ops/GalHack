# New flora: parts, types and dangerous plants (19 Dec 2026)

The owner, 19 Dec: "And, another agent to dream up flora. We are very limited in flora right now, including carnivorous flora. We need huge varieties of flora and fauna parts and types." Feeds F24 in root-fix-tasks.md. Nothing is built; nothing was run.

**Marks.** *Read* = seen in code (origin/main) or docs. *Mine* = this study's idea or estimate, not a ruling. *To be cited* = a real-world fact from memory. Costs: **S** data only, **M** new mesh part or form, **L** new system. Code paths: `Herbarium.cs`, `PlantTypes.cs`, `PlantForms.cs`, `Sculptor.cs` are in shared/Flora/Core; `PlanetFlora.cs`, `FarBuilder.cs`, `CoverBuilder.cs`, `TerrainStreamer*.cs` in prototypes/planet-surface/src/Terrain; `BiomeLook.cs` in prototypes/planet-generator/src/Look.

## 1. Short answer

1. **We are limited in three places, and the count of forms is only one.** There are 38 plant shapes, but all grass on every world is one shape, so are all wildflowers, reeds, moss and twigs. No tree ever flowers or fruits. And which kinds stand in a forest, and how thickly, is one hand-written table shared by every world.
2. **Most variety for least work:** give each world its own rolled mix per biome (that table), give ground cover more shapes, then add a parts pass that dresses today's shapes with bark, roots, hangers, flowers and fruit. Those three touch every world with life. New tree shapes come after.
3. **Build low and wide shapes first.** About 72% of planets with air pull 2.2 or 5 g (research/gravity-and-worlds.md, section 1), where plants are to be squat. Tall wonders will be the rare sight.
4. **Variety needn't cost frames** if a world has more species but any one place holds no more than today. Draw cost follows how many species share a patch of ground, not how many exist.
5. **59 types, 24 dangerous kinds and 10 small insect-eaters** are below, plus 4 that hold or swallow, kept apart for the owner.
6. **Nothing poisons you afterwards.** DESIGN.md "No ailments": harm stops when its cause stops. Every sting, sap and spore here follows that.

## 2. What exists today (read)

| Fact | Where |
|---|---|
| 19 families, 38 shapes, 3 of them farm crops. 16 of the rest are tree shapes | PlantTypes.cs:38-61 |
| Grass, flowers, twigs, reeds, moss and pin fungus have **exactly one shape each** | Herbarium.cs `Forms` |
| Every shrub is one of 4 shapes; every crystal or ice growth one | same |
| A world keeps about half of a family's shapes, then 2 to 5 species a family; the tables add up to 56 species at the very most | Herbarium.cs `PoolSize`, `Roll` |
| A biome holds up to 3 species a family, one or two at any spot; regions are about 2.6 km wide | Herbarium.cs `Settle`, `RegionWidth`; PlanetFlora.cs `RegionWave` |
| **Fixed on every world:** which families grow in each biome and how densely | BiomeLook.cs `BuildFlora`; PlanetFlora.cs `CoverOf` |
| A genome is about 25 numbers: height, trunk, lean, bend, flare, crown, droop, layers, forks, fronds and so on. Plus leaf, bark and flower colour | PlantTypes.cs `Genome`; Herbarium.cs `RollGenome`, `Make` |
| A genome has **no** bark kind, leaf shape, fruit, thorn, climber, pattern, glow or motion. Each shape is one hand-written function that draws the whole plant | PlantForms.cs `Build` |
| Flowers appear on 4 shapes: barrel cactus, bush, rosette, flower patch. Never a tree | PlantForms.cs:676, 790, 848, 895 |
| Climbing vines are one farm crop, plus vines on ruined furniture. None on wild trees | PlantForms.cs `VineCrop`; shared/Deco/Core/DecoForge.cs |
| **Nothing grows under water or in caves.** Scatter needs ground 0.6 m over the sea, with a wade-depth exception in wetlands; cover much the same | FarBuilder.cs `Scatter`; CoverBuilder.cs `Build` |
| Strangeness: alien worlds 0.62 to 1, lava 0.32 to 0.66, arid and ice up to about 0.3, the rest up to 0.16. A world's layers push it | PlanetFlora.cs `StrangenessOf` |
| Glow: mushrooms and crystals in three biomes, the whole plant at once, day and night alike | FarBuilder.cs `Scatter` |
| Sizes allowed: 400 triangles near, 160 far, 75 for cover, 2 near meshes a species | prototypes/planet-surface/tests/FloraTest.cs:29 |
| Drawn in batches: one per species per mesh per ground chunk; cover one per species | TerrainStreamer.cs `BuildFarNode`; TerrainStreamer.Cover.cs |
| Trunks, limbs and crowns are solid; shrubs, small mushrooms and cover are not. Plants have hit points, fall, shred and stay gone | FloraSolids.cs; slice `SurfaceZone.Felling.cs` |
| Cutting gives biomass, or wood from a harvester. Biomass makes rations, patch kits and air cells. The item list has **no fruit and no fibre**, though DESIGN.md names both | slice `SleeperTool.cs`, `StructureWork.cs`, data/items.json |
| Nothing a plant does can hurt, feed or react to anyone. I found no plant sounds | searched |
| 28 named flora values; code reads only their bias numbers, never their names. So "fanged vines and pitcher traps", "walls of thorn", "gas bladders on long stalks", "plants that grow only over ore" and "everything bending one way" can be rolled and never show. Kelp forest and mangrove are switched off | world-layers.md:789-816; layer-coverage.md:22; root-fix-tasks.md T2.4 |

**In plain numbers:** walk through a wood on any world and you see about one or two trees, a shrub, the one grass shape, the one flower shape and some moss.

## 3. The parts library

**How it works (mine).** Keep today's shapes as *frames*. Each frame reports its sockets: foot, trunk line, limb ends, crown rim, crown underside, top. A dressing pass then adds parts at sockets. The sculptor already numbers parts, welds loose ones and cuts hidden faces, so parts suit it.

**One loud, two quiet.** Each species gets **one signature part** that reads at 100 m and up to **two quiet parts** seen at 2 m. Without this rule everything looks like everything else.

"Have" = already in some form. Triangles are my estimates for a whole plant.

| Slot | Options | At 100 m | At 2 m | Cost, triangles |
|---|---|---|---|---|
| **Roots and bases** | flared foot (have), stilts (have), knees (have), **buttress fins**, root plate spread over rock, **arch you can walk under**, root mound, buried bulb showing its shoulders, creeping feet that root again, skirt of dead leaves, holdfast claw (water), raft of roots (floating), cushion of own litter | buttresses, arches, skirt | all | M. 12 to 60 |
| **Stems** | straight, bent, bottle, ribbed, clump (all have), **twin or braided trunks**, corkscrew, zigzag, jointed like cane, hollow with holes, flat ribbon, **lattice you see through**, fused ring, kneeling trunk that touches down and rises again | all | joints, holes | M. 0 to 80 |
| **Bark** | plain with dark foot (have), **rings**, hanging strips, plates, corky lumps, smooth with eye-scars, scaled, waxy bloom, **trunk green or painted in streaks**, charred, salt crust, peeling to a second colour | colour bands only | all | S for colour by ring; M for strips and plates, 20 to 40 |
| **Branching** | even fork (have), tiers (have), candelabra (have), **one-sided flag**, corkscrew, tangled cage, drooping then rising, forks only once, all from the top, branches that join neighbours | all | - | M. Replaces limbs, about 0 |
| **Leaves** | lump crown, blade, fan, frond, pads (have); **round coins, hearts, split like a hand, needles in tufts, ribbons, straps, feathers, scales, curled scrolls, funnels holding water, shields on a central stalk, holes like a swiss cheese leaf, window leaves, inflated bags, leafless with green stems** | crown texture | all | M once for about 8 leaf cards; S after |
| **Leaf layout** | spiral, opposite pairs, whorls, two flat ranks, one huge leaf, only at tips, only on the trunk, all facing the sun | tips-only, huge leaf | all | S |
| **Flowers** | five-sided cup (have); **bells, spikes, plates of tiny flowers, balls, trumpets, long tassels, butterfly shapes, stars, one giant bloom, flowers straight from the trunk**, flowers of coloured leaves | a tree in full bloom is the loudest change of all | all | M for 5 shapes; 20 to 80 |
| **Fruit and seeds** | pods on arching stems (have); **hanging clusters, trunk fruit, gourds, cones, winged keys, fluff, long beans, burrs, papery lanterns, split pods showing seeds, strings of beads, one enormous nut** | gourds, beans, fluff | all | M for 6 shapes; 15 to 60 |
| **Spore bodies** | 5 cap outlines, trumpet, pipes (have); **shelves up a trunk, balls, stars that open, cages, coral fingers, cups with eggs, inky caps that drip, veils like lace skirts, jelly folds** | shelves, cages, veils | all | M. 10 to 60 |
| **Thorns and defences** | bare twigs (have), **trunk spikes, hooked canes, spine fur, leaf-edge saws, bristle collars, glassy hairs, mimic eggs, ant galls, false eyes** | spiked trunk | all | S to M. 12 to 50 |
| **Sap and surfaces** | **beads of resin, weeping streaks, foam, frost-like wax, dew glue, mirrored sheen, velvet, wet slime** | mirror, wax | all | S, colour or shine |
| **Patterns** | world tint with light tops (have); **spots, stripes, rings, veins, pale edges, two-tone undersides, target marks, gradient to the tips** | two-tone, gradient | all | M once: one pattern number per batch in the shader, then S |
| **Glow** | whole plant (have); **tips, veins, spots, gills, fruit, only at night, slow breathing, ripple when you pass** | night only | night | M once, with the part mark below |
| **Climbers and hangers-on** | **wrapping vine, curtain vine, hanging beard, moss on the shaded side, perched rosettes, perched fern baskets, strangler net, parasite tuft of another colour, garlands between trees** | curtains, beards, net | all | M. 20 to 80 |
| **Motion** | sway (have; T7.50 makes it visible). **Stiff, bobbing heads, rolling ripple, quiver, twirl, nodding, slow turning to the sun, folding shut near you, opening at dusk** | ripple | all | S for stiffness per species; M for folding |

That is 15 slots and about 160 options, some 35 of which we have in some form.

**What it adds up to.** The slots multiply into millions on paper, which means little. Honestly counted as "you would call it a different plant": about 60 frames, times roughly 8 signature parts that suit each, is **near 500 clearly different plants**, before size, colour and quiet parts.

**Rules that stop silly ones (mine)**

| Rule | Why |
|---|---|
| A part must fit the frame's sockets: no hanging fruit on a cushion, no buttress on a reed | shape |
| Total weight of crown and fruit fits the trunk and the pull. Over 2 g: short hangers, thick stalks, more props; under 0.5 g the reverse | gravity lean |
| Cold and windy: no big leaves, no long hangers, no standing water funnels. Dry: small, waxy, few leaves or none, stored water. Wet and dark: big leaves, drip tips, climbers | climate |
| No air: nothing that needs wind, fluff or scent | air |
| One pollination story per species: wind plants get tassels and no big flower; showy ones have matching fruit | sense |
| Fungi take spore parts, never leaves. Mineral growths take neither | family |
| Never near-black with bright pink glow: that is the Hollow's look (F15) | keeps a tell clear |
| Thorny and sappy parts never go on a harmless species that looks like one of this world's dangerous ones, except rarely on purpose | fair tells |
| Triangles stay inside 400 / 160 / 75. A part is paid for by a plainer crown, as swamp roots already are | frames |

**Two small shared pieces make most of this cheap**

- **A part mark on each vertex** (glows, petal, flap, hanger, stiff), about 4 bytes a vertex on top of 20. Glow, opening, folding and stiffness then happen in the shader, for every instance, with no extra draws. M.
- **One look record per batch** (pattern, night glow, stiffness). A batch is one species already, and it already carries per-batch values (`flora_layer`, `flora_swap`). S to M.

## 4. New types

Strangeness: **F** fits familiar worlds, **M** middling, **A** alien. Every type is a family that varies through parts. Anything not marked draws in today's batches inside today's triangle limits.

### Trees and great stems

| # | Type | At 100 m, then at 2 m | Real root | Where | Cost |
|---|---|---|---|---|---|
| 1 | **Walking arch** F-M | A grove of hoops: branches come down, root and rise again. You walk through a colonnade | banyan props (to be cited) | warm, wet, and best of all heavy worlds | M |
| 2 | **Flag tree** F | Every crown streams one way, bare on the other side | wind-cut trees on coasts | coasts, ridges, passes; gives `bent_coreward` a body | S |
| 3 | **Bloom tree** F | A whole wood in one flower colour, leafless; petals on the ground round each trunk | cherry, jacaranda | mild and dry worlds; one region at a time | M |
| 4 | **Trunk-fruit tree** F | Plain crown; at 2 m gourds and flowers sit straight on the bark | cacao, jabuticaba | hot, wet | S after parts |
| 5 | **Dragon crown** M | A tight umbrella of forks ending in a flat green disc | dragon's blood tree | dry, hot, thin soil | M |
| 6 | **Strangler** F-M | A trunk made of a net, hollow inside where its host rotted; you can stand in it | strangler figs | jungle, ruins | M |
| 7 | **Lattice tree** A | You see the sky through its trunk; a tower of struts | glass sponge skeletons | light or thick-air alien worlds | M |
| 8 | **Scroll tree** A | Giant leaves rolled up like paper by day, flat by night | resurrection plants, prayer plants | alien, dry | M, needs part mark |
| 9 | **Kneeler** F-M | Trunk lies along the ground and lifts only its end; whole woods lie one way | wind-thrown, creeping willow | 2.2 and 5 g, ice edges | M |
| 10 | **Pleated tower** M | A fat ribbed green column with a tuft on top, swollen or thin by region | pachypodium, baobab | dry | S, new numbers on bottle and cactus |
| 11 | **Needle drum** F | Short conifer, thick as a barrel, needles to the ground | cushion conifers | cold heavy worlds | S |

### Shrubs, ground cover, vines

| # | Type | At 100 m, then at 2 m | Real root | Where | Cost |
|---|---|---|---|---|---|
| 12 | **Giant cushion** F | Green boulders the size of cars; at 2 m a hard skin of tiny rosettes | yareta, cushion plants | cold, high, windy, **5 g** | M. Must be solid |
| 13 | **New grass shapes**: bunch on a stalk, nodding plume, curly mat, broad strap, seed-head meadow | Different texture and colour to the same hills | pampas, buffalo, feather grass | every living world | M each, small; 75 limit |
| 14 | **New wildflower shapes**: spike, bell, plate, star, ball | Colour drifts | lupin, foxglove, yarrow | same | S after flower parts |
| 15 | **Sea of coins** F-M | Ankle-deep round leaves that shed rain and tip as you pass | lotus, nasturtium leaves | wet woods, banks | M |
| 16 | **Wire tangle** M | Grey knee-high mesh with red beads; opens up in wet regions | divaricating shrubs | windy scrub | S, thorn bush numbers |
| 17 | **Hedge wall** F | Walls of thorn with gaps; you go round or cut | bramble, hawthorn | `thorn_lanes`, field edges | M. Laid in lines, not scattered |
| 18 | **Blanket vine** F | Whole trees and slopes turned into green drapery | kudzu | warm, wet, ruins | M |
| 19 | **Curtain vine** F | Straight cords hanging from crown to ground, in lines | aerial roots | jungle, cliffs, arch grove | M |
| 20 | **Rail climber** M | Climbs in one perfect spiral, leaves on the outside edge | twiners | any tree | S after climber part |

### On other plants, succulents, dry

| # | Type | At 100 m, then at 2 m | Real root | Where | Cost |
|---|---|---|---|---|---|
| 21 | **Perched gardens** F | Crowns look lumpy; at 2 m red rosettes holding water and tiny swimmers | bromeliads | wet, warm | S after hanger part |
| 22 | **Beard** F | Grey-green veils blowing from every limb | old man's beard, Spanish moss | swamp, cloud forest | S after hanger part |
| 23 | **Ball nest** M | Leafy balls the size of a person clamped on branches, another colour from the tree | mistletoe, ant plants | any wood | S after hanger part |
| 24 | **Window stones** M | Nothing at 100 m; at 2 m pebbles with lit, patterned tops that split in flower | lithops | stony desert | S. Cover |
| 25 | **Creeping cactus** F-M | Spiny logs lying on sand, dead behind and growing in front, all facing one way | creeping devil | desert, 2.2 g | M |
| 26 | **Two-leaf giant** M | Two ribbon leaves 4 m long, torn and tangled round a woody cup | welwitschia (to be cited) | fog deserts, dry coasts | M |
| 27 | **Resurrection ball** F-M | Brown fists all over a plain; after rain, green plates | resurrection plant | dry with rain spells | M, folding; reads ground wetness |

### Water, shore, salt

| # | Type | At 100 m, then at 2 m | Real root | Where | Cost |
|---|---|---|---|---|---|
| 28 | **Kelp forest** F-M | Dark patches and floating tops on the sea; below, columns with gas beads you swim between | giant kelp passes 45 m and grows up to about 60 cm a day [S1] | seas 4 to 40 m deep | **L**: the first underwater scatter. Short reach, water hides it |
| 29 | **Sea lawn and sea fans** F-A | Seen from boats as colour in shallows | seagrass, red algae | 0 to 8 m deep | S after 28 |
| 30 | **Platter pads** F | Rimmed green discs up to 3 m across, with one flower | giant water lily | still lakes, marsh pools | M. Needs "floats on water" placement. Not a floor unless made solid |
| 31 | **Raft meadow** F-M | Islands of low plants drifting or moored, on still water | floating fen, water hyacinth | lakes, dead rivers | M after 30; moored only |
| 32 | **Mangrove** F | Woods standing in the sea on arching stilts, with pencil roots through the mud | mangroves | warm, low, sheltered shores | S to M. Roots exist; needs sea-edge placement. Turns on `mangrove_reed` |
| 33 | **Pipe reeds** M | Tall jointed canes in clumps, knocking together | giant cane, horsetail | slow banks | S. 2 to 4 m, as riparian-banks.md asks. Never along every bank (owner, 16 Dec) |
| 34 | **Salt beads** F-M | Red and purple flats round salt lakes | glasswort | salt flats, shores | S. Gives salt ground its first plant |
| 35 | **Dune binder** F | Rows of tufts on dune crests, joined by runners | marram grass | dunes, blowout rims (geology-lectures.md) | S. Placed by dune height |

### Cold, hot, toxic, thin air, dark, glasshouse

| # | Type | At 100 m, then at 2 m | Real root | Where | Cost |
|---|---|---|---|---|---|
| 36 | **Wool candles** F | Pale furry posts 2 to 4 m tall, in crowds on high ground | giant lobelia and groundsel | high mountains, thin air | M |
| 37 | **Ice lanterns** M-A | Clear domes on snow with something green lit inside | none; greenhouse effect | snowfield, alien ice | M. Opaque pale shell with glow, not real glass, for frame cost |
| 38 | **Fire cones** F | Blackened trunks, bright new tufts, cones split open after a burn | fire-opened cones | dry, storm worlds, `burnt` moods | S as a look; burning itself is separate |
| 39 | **Vent mats** F-A | Bands of orange, yellow and blue round hot water, dead level | hot spring microbes | Sinter, hot springs. Ruled: coloured bacterial mats (owner, 16 Dec) | M. Ground colour and low plates, not a plant mesh |
| 40 | **Chimney moss** A | Black fur on the lee side of vents and fumaroles | sulphur life | sulphur, ash | S |
| 41 | **Cave curtains and cave shelves** M | Pale threads, shelf fungi and blind white sprouts in the torch beam | cave fungi, sprouts without light | caves, tunnels | **L**: the first cave scatter, walls and roofs included. Then cheap |
| 42 | **Root ceiling** F | Roots hang through cave and cellar roofs under forests | any forest cave | under woods | S after 41 |
| 43 | **Glasshouse gone wild** F-A | Broken domes spilling another world's plants, dying at the crack line | - | ruined glasshouses, airless worlds | M. Uses another seed's species; inside sealed places only |
| 44 | **Sun plates** A | Flat black slabs all tilted at the star, sealed, no leaves | lichen survives vacuum (to be cited) | the one airless world in five that lives ("Moon life") | M. The code gives airless worlds no plants today |

### Fungi, colonies, balloons, pairs, ruins

| # | Type | At 100 m, then at 2 m | Real root | Where | Cost |
|---|---|---|---|---|---|
| 45 | **Shelf tree** F-M | Dead trunks with great steps up them | bracket fungi | drowned and dead woods | S after spore parts. Solid shelves are climbable |
| 46 | **Cage and lace fungi** F-M | Red baskets, white net skirts; gone in a day or two | stinkhorns | wet woods | M |
| 47 | **Ring colony** F | One perfect ring 20 to 80 m wide, greener inside | fairy rings, clonal groves | meadow, woods, desert | S. A placement rule |
| 48 | **Sheet lichen** F-A | Rock faces in map-like patches of orange, grey, lime | map lichen | any rock with air | M. Ground shader patches, no instances. Helps `bare_rock_lichen` |
| 49 | **Coral bush** A | Branching, hard, pastel; whole slopes of it | corals | alien shores, `coral_land` | S, antler numbers, small |
| 50 | **Tethered balloons** M-A | Gas bags on lines over a plain, all leaning downwind | kelp floats | thick air; lift doesn't weaken on heavy worlds, so **the tall thing for 2.2 and 5 g**. Gives `tethered_drifters` a body | M. Shot, it leaks and sinks |
| 51 | **Sail tree** A | One great leaf that turns edge-on to strong wind | - | steady-wind worlds | M, turns in the shader |
| 52 | **Guest and host** F-A | Two species always together: thorn tree and its moss, stump and its flower ring, vine whose flowers sit in the host's crown | mycorrhiza, ant plants | any | S. A pairing rule |
| 53 | **Ruin eaters**: crack fern, gutter garden, roof meadow, wall net, cable vine | Green lines along every ledge and joint of old places and wrecks | wall plants | ruins and wrecks | M. Places already pick spots for trees (`RuinGrowth`); needs edges and walls |
| 54 | **Rust bloom** M | Orange frills on old hull metal, thick at the seams | iron bacteria | wrecks | S after 53 |
| 55 | **Ore tells** M | A patch of odd blue or white plants over one kind of ore, nowhere else | metal-loving plants, copper flower (to be cited) | over shallow ore. Gives `tell_plants` a body | M. Ore tells exist as rocks (`OreTells.cs`) |

### Mega flora (under the 1,060 m cap, as F24 says)

| # | Type | What you see | Cost |
|---|---|---|---|
| 56 | **Titan tree** F-A, 150 to 500 m | A trunk you mistake for a hill; a shadow town-wide; its own hangers and a lit rim at dusk | L |
| 57 | **Cap country** M-A | Fungi 100 to 300 m tall whose caps overlap into a roof; rain falls at the edges | L, shares 56 |
| 58 | **The mat hill** M, for heavy worlds | One plant 400 m across and only 15 to 30 m tall: domes, hollows and tunnels | L, shares 56 |
| 59 | **World root** A | A root 10 to 20 m thick running for kilometres, diving and rising, bridging valleys | L, shares 56; laid along a line like a river |

All mega flora share one job: placed one by one as landmarks, never by the 4 m scatter; its own far drawing past the plants' 1,280 m default reach; built of pieces so it blocks a ship and falls apart.

### Dropped

- Walking or creeping plants that move overnight: nobody sees them do it.
- Coil-spring and corkscrew trunks as types: a part does it.
- Plants that change colour with your mood or noise: reads as a bug.
- Talking or singing trees as a type: it is a sound, in section 6.
- Separate "poison ivy": no ailments, so it would be a nettle patch (D7).
- Real clear glass leaves in numbers: see-through drawing is dear and doesn't sort well.
- Seasonal colour change per plant: seasons are not built. Turned trees exist as species (russet broadleaves).

## 5. Carnivorous and dangerous

**What is already said.** DESIGN.md and F24 list "snap shut, grab and drag with vines, sting, burn with sap, puff toxic spores, or open pits that swallow", each with a tell, through Harm, avoided by animals, harvestable, commoner on alien and hostile worlds.

**Shared rules (mine, from those)**

1. **Fair by sums, not by feel.** Tell time is at least 0.6 s to notice plus reach divided by walking speed at that world's pull: 5.5 m/s at 1 g, 3.7 at 2.2 g, 2.5 at 5 g (gravity-and-life.md 3). So reach 1.5 m needs 0.9 s at 1 g and 1.2 s at 5 g; reach 3 m needs 1.2 s and 1.8 s; reach 8 m needs 2.1 s and 3.8 s. Wading is slower: longer again.
2. **The dodge is always the same:** walk out of its reach. The table gives only what is special.
3. **Two warnings:** a look you can learn from 20 m (bare ground, bones, a bright rim) and a tell when it wakes. Both have a sound.
4. **Never a dud look-alike at first meeting.** The first of a kind on a walk stands in the open.
5. **It eats animals in front of you.** Creatures walk round it, and now and then a small one doesn't. That teaches better than any sign.
6. **It can be worn out.** After a strike it lies open and slow for several seconds: the time to cut it.
7. **Only plants near a sleeper think.** The nearest dozen leave their batch and become live; the rest are ordinary instances. Nothing is simulated further off.

| # | Kind, size | Lure | Trap and tell | Strike | Special dodge | Eats, and what feeds it | Yields | Remains | Cost |
|---|---|---|---|---|---|---|---|---|---|
| D1 | **Slamjaw**, 1.5 to 3 m pair of lobes flat on the ground | Wet, bright inside, like fruit | Teeth tick upright round the rim, hinge creaks | Snaps once, a heavy bite, springs open again. Never holds | Throw or push anything in: it shuts on that | Grazers; bones lie round it | Biomass, much | Ribbed husk like an open clam | M + live |
| D2 | **Ladle**, 2 to 4 m pitcher on a bent neck | Sweet smell: small flyers circling | Lid lifts, gurgle, the whole jug leans your way | Pours a splash of digestive juice, harm while in the puddle, which dries in seconds | Get behind its neck | Birds; tree shrews feed and foul real ones [S2] | Biomass, "fluid" = biomass | Split jug full of small bones | M |
| D3 | **Catapult dew**, a ring of 2 m stalks tipped with red beads | Glitter like dew | Outer arms cock back, beads shake | One ring slaps inward. Real snap-tentacles take about 0.075 s [S3], so the tell is all you get | Each arm strikes once, then hangs limp | Swarms | Biomass | Wilted star | M |
| D4 | **Rattle-burst tree**, 8 to 15 m, spiked trunk | None; not a hunter | Ripe pods darken and rattle faster | Pods burst in a ring of seeds. Real ones reach about 70 m/s [S4]; ours thin out by 8 m | Stand behind any trunk | - | Biomass, wood | Split woody stars on the ground round it: the warning | M |
| D5 | **Puff field**, knee-high balls | None | The nearest swell and pale, skin squeaks | Cloud, harm only while in it, drifts with the wind | Go upwind; pop them by shot from afar | Rot | Biomass | Empty leather cups | M, uses cloud |
| D6 | **Quill mortar**, barrel cactus 1 to 2 m | Water: the only green for a way | Turns its bald side, spines lift in a wave | A flat fan of quills, one direction | Step round to the side | - | Biomass | Bald barrel, quills stuck in things | S + live |
| D7 | **Sting curtain**, hanging threads to 4 m | Blue shimmer | No strike: it glistens and sways toward you in still air | Harm while touching | Don't walk in; cut a gap | Flyers | Biomass | Grey strings | S |
| D8 | **Blister tree**, 6 to 12 m, orange weeping sores | None | Sores swell under a cut | Cut or shot, it spurts burning sap on that side | Cut from the clean side, or from range | - | Biomass, wood | Black drip marks, bare ring | S |
| D9 | **Spark bulb**, 1 to 2 m bulb with a wire crown | Blinks at night | Hum rises, blinks quicken | Arc to the nearest body within 3 m, then dark for ten seconds | Shoot it dark first; wet ground reaches further | Insects | Biomass | Smoked glass-like bulb | M |
| D10 | **Lamp hook**, 3 to 5 m hooded stalk, dark | A warm light hung at head height | **The light goes out** | The hood chops down on that spot | Look up in dark places | Night animals | Biomass | Folded hood, dead lamp | M |
| D11 | **Spear bed**, a patch 3 to 5 m of flat leaves | A clear, soft-looking spot | Soil lifts and cracks in a ring, leaves stand on edge | Spikes up through the middle | Walk its edge; the bed is always round | Grazers | Biomass | A crown of dry spears | M |
| D12 | **Flail vine**, on a trunk | Fruit on the vine | Coils back, creaking, against the trunk | One flat whip across the path, harm only. The grabbing one is H1 | Duck out of its half circle; cut the trunk | Anything | Biomass, wood | Slack rope round the tree | M |
| D13 | **Hammer cap**, 4 to 7 m fungus | None | Stalk arches back, gills flare, its shadow moves | Slams its cap where you stood | Step sideways, never back | Crushed things feed its threads | Biomass | Snapped stalk and a cap like an upturned boat | M. The drama of the list |
| D14 | **Dripper**, tree 8 to 15 m | Shade | Beads swell under the leaves and patter; ground beneath is pale and bare | Harm only under the crown, in drips | Walk round the bare ring | - | Biomass, wood | Pitted trunk | S |
| D15 | **Low breath**, fungus groves in hollows | None | Still mist to the knee, dead small animals | Harm only while in the mist; wind clears it, night deepens it | Stay on the rim; a sealed suit should pass, by the game's air rules | Rot | Biomass | Bare grey hollow | M, needs a gas patch |
| D16 | **Knife reeds**, 2 to 3 m, silver edges | None | They ring in the wind | Cuts only if you **run or ride fast** through them; walking is safe | Walk, or cut a path | - | Biomass | Bent grey stalks | S |
| D17 | **Shriek pod**, waist-high | None | Bristles lift, ticking | No harm: a wail that brings the local hunters | Creep round, or burst it quietly from far off | Whatever the hunters leave | Biomass | Torn bag | M, feeds animal hearing |
| D18 | **Burr roller**, 1 to 2 m hooked ball | None | Seen coming from far; hops and hisses | Rolls with the wind, knocks and scratches once | Sidestep; it can't steer | - | Biomass | Piled against walls and wrecks | M, up to 6 live |
| D19 | **Ant tree**, 5 to 10 m with swollen hollow thorns | Nectar | Tapping inside the trunk, then beads pouring down | Its guests, a ground swarm, chase a short way | Don't lean on it or cut it bare-handed | It feeds its guests | Biomass, wood | Trunk full of holes, swarm gone | S to M, uses swarms |
| D20 | **Burning glass**, a 3 to 5 m dish of silver leaves | Beauty | A bright spot creeps over the ground toward you | Harm in the spot, only in sun. Cloud or night: nothing | Walk; it turns slower than you. Put a rock between | Small scorched things | Biomass | A dull, cracked dish | M. Suits thin-air and living airless worlds |
| D21 | **Carrion crown**, 2 to 3 m flower, dark red and warm | Stink: flies in a column you see at 100 m | None needed; it doesn't hurt you | Scavengers and hunters come to it, and so do you | Look who is already there | Flies | Biomass, much | A brown collapsed skirt | M. Fighting near it is the danger |
| D22 | **Bog lid**, a plate 2 to 3 m flush with the mud | Looks like firm ground, a little too round | Bubbles ring its rim, then it trembles | Flips and slaps you off it into shallow mud, harm once | Bubbles in a circle: go round | Waders | Biomass | A round clean hole in the reeds | M |
| D23 | **Squirt gourd**, trailing, fist to barrel size | Ripe fruit look | Gourds twitch and go glossy | Fires one jet along its length, stinging while it lands | It can only fire the way it points | - | Biomass | Wrinkled skins | S to M |
| D24 | **Razor kelp gate**, 5 to 10 m | Fish crowd it | Blades all turn edge-on | Harm only when swimming fast through | Swim slowly or over | Fish | Biomass | Cut ribbons on beaches | S after kelp |

**Best for a first build:** D1, D2, D6, D10, D13 and D5. They cover ground, jug, desert, dark, fungus and gas, and none looks like another.

### Small ones that only eat insects

Harmless, common, found on familiar worlds too. Cover or small-shrub size, all in normal batches. The opening and closing is in the shader and needs the part mark.

| Kind | What you see at 2 m | Cost |
|---|---|---|
| **Dew stars** | Red rosettes with a sun-lit bead on every hair | S |
| **Thimble jaws** | Little fringed mouths; a few close in a slow wave as you pass | M |
| **Fairy pitchers** | Speckled jugs the size of a thumb hanging from branches, rain drops plinking in | S |
| **Cobra hoods** | Upright hoods with window spots and a forked tongue, in crowds | S |
| **Butter leaves** | Glossy yellow stars flat on wet rock, peppered with flies | S |
| **Pond poppers** | Feathery floats with one yellow flower; tiny pops under water | M, water placement |
| **Thread lamps** | Cave roof of blue points, each with a beaded line | M, cave placement |
| **Silk nets** | A web spun between grass stems, heavy with dew at dawn | S |
| **Flick arms** | A ring of hairs that tosses gnats inward, over and over | M |
| **Lantern cups** | Cups lit from inside at night, moths going round | S after glow |

### Apart: kinds that hold or swallow (owner choice 1)

F24 and DESIGN.md already name grabbing vines and swallowing pits. Yet research/new-animals.md leaves holding out because "that takes away control and is the owner's call". So both are here, not in the table above.

| Kind | If it holds | The same plant without holding |
|---|---|---|
| **H1 Grab vine** | Coils a leg and drags; any shot or pull breaks it, as with a Husk's seize | D12, one whip |
| **H2 Swallowing pit** | Ground opens, you drop in, walls close slowly, juice harms | A steep open pit you can walk or jetpack out of; harm only while in the juice; the lid never shuts. On 2.2 and 5 g the jetpack gives no lift, so it needs a climbable side |
| **H3 Glue meadow** | Feet stick | Glitters plainly; slows you while on it. Slowing effects that end are allowed (DESIGN.md "No ailments") |
| **H4 Gulper** | Underwater bag sucks you in | Sucks in fish only; you feel a tug of water with no loss of steering |

## 6. Life around them

Only what a player would notice.

| Thing | What you notice | Cost |
|---|---|---|
| **Day and night** | Flowers shut or open at dusk; night glow breathes; scroll trees unroll; lamp hooks are only lit in the dark | S to M after the part mark; the sun's height is one shared value |
| **After rain** | Resurrection plains go green, funnels hold water, puffballs are up, colours deepen. Wetness is already in the shader | S |
| **Snow, dust, ash** | Dusting exists for snow. Add grey caps under ashfall and dust | S |
| **Wind** | Waves in grass, beards streaming, petals and fluff blown downwind in bloom regions | T7.50, then S for a few particle drifts near the player |
| **Seasons** | Not built ("until seasons come", later). Until then a world sits in one season by seed: in bloom, in fruit, bare. **Good and cheap** | S |
| **Fire** | I found no burning plants in the search I ran. Burnt looks only until the planned FIRE weapon work exists | L, not here |
| **Growth stages** | Young and old sizes exist. Add a different *shape*: sapling whips, and ancient ones with hollow trunks and hangers | M: the two near meshes become "grown" and "old" |
| **Dead and fallen** | Standing dead exists. Add fallen logs with shelf fungi and moss, stumps, and each dangerous kind's remains | M. A log is a solid |
| **Animals** | Small flyers at flowers; grazers' paths round dangerous plants; birds up from a shaken tree; clean ground under D8 and D14. Look-alike animals copy what the world rolled (new-animals.md 12) | S to M. Walking round trunks exists (`WildlifePatch.Woods.cs`) |
| **Sounds** | By kind, few and placed near you: cane knocking, dry pods rattling, leaf hiss, dripping, a creak from big trunks, hum of glow fungi. Plus each danger's tell. Silence on airless worlds | M once, then S |

Weather hits have no warning (owner, 24 Nov); plant strikes always do. The two must not sound alike.

## 7. How a world picks (mine)

1. **House style first.** Each world rolls what its plants have in common: 3 to 5 leaf kinds, 2 bark kinds, 1 fruit story, 1 way of climbing, 1 pattern, 1 habit (leaning, propping, hanging). This is why its plants look related and the next world's don't. Today only colour and build are shared (`FloraStyle`).
2. **Each biome rolls a cast, not a table.** Parts to fill: *roof, middle, floor, climber, oddity, danger*. Which families fill them, and how thick each grows, come from warmth, wetness, light, ground and the world's dice. So one world's forest is open with a deep fern floor, the next is tight poles over bare litter, a third has no trees and stands of giant cushions. Today's table becomes the average it varies round, so the look and density the owner liked stays the middle.
3. **A world picks few and leans hard.** One or two types lead it (a world of arches, a world of cushions) and appear in most of its biomes; five to ten more are met in places; two or three are rare finds.
4. **Regions.** Each family rolls up to 6 species a biome, but each covers a narrower stretch, so any spot still holds one or two. That keeps draw cost where it is. Some parts change by region as well: in bloom here, in fruit there.
5. **Strangeness decides how many odd guests.**

| Strangeness | Odd (M, A) types | Dangerous kinds on the world | Where danger stands |
|---|---|---|---|
| 0 to 0.16, familiar | 0 or 1, rare | 0 to 2, plus insect-eaters | one biome |
| 0.16 to 0.4 | 1 to 3 | 1 to 3 | one or two biomes |
| 0.4 to 0.7 | about a third | 3 to 5 | most biomes |
| over 0.7 | more than half, house style strange too | 4 to 8 | everywhere, animals' paths show the way |

6. **Named layers force a type.** `carnivorous`: at least 4 dangerous kinds at once. `thorn_lanes`: 17. `tethered_drifters`: 50. `tell_plants`: 55. `bent_coreward`: 2, all one way. `pollen_heavy`: 3 with drifting yellow. `orchard_rows`: 4 in rows. `giant_flora`: one of 56 to 59. `stone_trees`: petrified snags. `kelp_forest` and `mangrove_reed` come back on.
7. **Gravity.** Height takes F24's ruled factor (1.7, 1, 0.77, 0.58). Beyond that (mine), types are weighted: heavy worlds favour 1, 9, 11, 12, 18, 25, 47, 50, 58; light ones 7, 19, 51, 56.
8. **Two worlds of a type must differ.** If a new world's leading types match those of another world in its own system, it rolls again.
9. **Danger keeps its distance:** none within 150 m of a start bunker, on a road, or in a settlement's yard; more in wild country, ruins and wetlands.

## 8. Uses

Only where something already takes it.

| Yield | From | Taken by today |
|---|---|---|
| **Biomass** | Every plant; more from D1, D13, D21, cushions and gourds | Rations, patch kits, air cells, living weapons, replicator organics |
| **Wood** | Every woody type by trunk, as now (harvester); mega trees far more | Existing item |
| **Fruit eaten raw** | Types 4, 21, 30, gourds | DESIGN.md already wants "foraged fruit"; no item exists. S to M |
| **Fibre** | Vines, beards, cane, kelp | DESIGN.md lists it as a material; no item exists |
| **Shelter and cover** | Cushions, hollow trunks, root arches | Solid shapes |
| **Finding ore** | Type 55 | Ore tells |

**New gameplay, for a later list, not in this job:** medicine plants of their own, dyes for the paint sprayer, live seeds to plant at a base, dangerous plants as base defence, gas from balloons, glow fungi as lamps, luring enemies into slamjaws with meat, sap as a weapon coating.

## 9. Cost and frames

| Worry | Rule |
|---|---|
| **Draw count.** Each species and mesh in each chunk is one batch | Keep one or two species a family at any spot. More species per world, not per place. Measure batches in view before and after |
| **Triangles** | Limits stay. Hangers and climbers are part of the host's mesh, never extra instances |
| **Memory** | A tree species is about 24 KB a near mesh at the limit, so about 60 KB with its far mesh. 120 species is about 7 MB. Fine (worked out) |
| **World loading** | Every species builds its meshes and crown shapes at the start. Doubling species may double that time. **Measure first** |
| **See-through parts** | None in numbers. Holes are real gaps; veils are strips; "glass" is pale and lit |
| **Ground cover** | Thousands of tufts: 75 triangles is a ceiling, and most new cover should aim for 30 to 50. Opening and ripple in the shader only |
| **Live plants** | At most 12 dangerous, 6 rollers. The rest are still |
| **Solid** | Cushions, props, shelves, logs and hedges must be solid (T4.8). Today shrubs never are, so big ones need a "solid shrub" flag |
| **Old forked system** | A new family must also exist in the older `Flora` list, which decides solidity, size class and slope (code-audit.md 8). **Merge first**, or pay for that in every type |

## 10. Build order

| Step | What | Size | New variety it gives |
|---|---|---|---|
| 1 | One plant list: the old `Flora` kinds folded into species (code-audit.md 8) | M | none, but every later step gets cheaper |
| 2 | **Each world rolls its own cast** per biome, within bounds round today's table; more species spread by region | M | every living world, at once, with shapes we have |
| 3 | **Ground cover shapes** (13, 14, 15, 24, 34, dew stars, cobra hoods) | M | the most seen plants in the game stop being one shape |
| 4 | **Parts pass, first set:** tree flowers, fruit, hangers, climbers, buttress, bark rings; then patterns and part mark | M | multiplies all 35 wild shapes |
| 5 | **Low and wide frames:** 12, 9, 1, 25, 11, 18 | M | heavy worlds, the common case |
| 6 | Named layers force types (section 7, point 6): 2, 17, 50, 55 | S to M | world stories show |
| 7 | **Danger, first six** (D1, D2, D5, D6, D10, D13), live-plant system, tells and sounds. After T4.1 | L | the owner's carnivores |
| 8 | Water: pads, mangrove, kelp | L | seas stop being empty |
| 9 | Rest of section 4; more dangers, mostly M each | M | steady |
| 10 | Ruin edges and wrecks; caves | L | places |
| 11 | Mega flora | L | landmarks |

Steps 1 to 6 need no Harm work, so they needn't wait for T4.1. Step 2 touches the same biome data as F11. Placement is Planning's.

## 11. Job text for F24

> - **Huge variety of plants, parts and kinds** (owner, 19 Dec: "We are very limited in flora right now, including carnivorous flora. We need huge varieties of flora and fauna parts and types."; research/new-flora.md). Planning's proposal:
>   - **Today:** 38 shapes; each ground-cover family has one; no tree flowers; every world uses one table of what grows in each biome.
>   - **Makes, in order:** one plant list; each world rolls its own cast per biome and a house style; new ground-cover shapes; a parts pass (flowers, fruit, climbers, roots, bark, glow) with one loud part a species; low, wide kinds for heavy worlds; named flora layers that show what they name; dangerous plants (first six: section 5) beside harmless insect-eaters; water plants; mega flora last.
>   - **Rules:** tells last long enough to walk clear at that world's pull; harm stops on leaving; nothing holds the sleeper unless the owner says so; one or two species a family at any spot.
>   - **Proof:** 20 fresh living worlds, at least five of one type. A kind is its shape, leaf and loud part; colour and size don't count. Any two of one type share at most a quarter of their kinds, and no ground-cover shape is on more than half the worlds. Blind sheets at eye level: the owner sorts them by world. It fails on today's build. Each dangerous kind, at each gravity: a sleeper who walks at the tell is never hit, one who stays is. Frame time stays within budget.

## 12. Owner choices

1. **May a plant hold or swallow you?** Answered (owner, 19 Dec): "No, keep plants", so H1 and H2 stand. F24 names both; the animal study leaves holding out. *My pick:* no holding. Keep the pit, but open, with a way to walk out, and harm only in the juice.
2. **How different must two worlds of one type be?** F24 says "a set share" with no figure. *My pick:* at most one kind in four shared.
3. **How strange may an ordinary green world get?** *My pick:* one odd type and up to two dangerous kinds, always rare, so every world has something to remember and alien worlds still feel alien.

## 13. Doubts

- **Sameness at a distance.** Small flat-shaded parts may vanish past 30 m. The loud-part rule is the guard; a greyed sheet of ten frames with parts, at 2 m and 100 m, should come before any bulk work.
- **Triangles are tight.** Swamp trees already gave up crown for roots. If dressed trees look bald, the near limit needs raising, with a measurement.
- **Rolled casts can give ugly or bare biomes.** Bounds and 20-world sheets are needed. The owner likes today's flora (playtest-list.md:146).
- **Live plants out of a batch:** a felled plant can leave its batch today, but a standing plant swapping for a moving twin, unseen, is untested.
- **D15 and gas in general** need a cloud that sits and drifts. I did not check what exists for weapons.
- **Underwater and cave scatter** are guesses at L; I read that they're absent, not what they'd take.
- **The airless plant (44)** clashes with the code's rule that no air means no life. "Moon life" rules animals on one airless world in five; plants there are my addition.
- **DESIGN.md's F24 lines are marked owner, 1 Dec,** but decisions-verbatim.md starts 4 Dec, so I found no word-for-word copy of the grab and swallow wording.
- `tools/maker.py plants` matches no topic: resource-directory.md has no flora entry.

**Sources.** [S1] giant kelp size and growth: https://en.wikipedia.org/wiki/Giant_kelp, https://en.wikipedia.org/wiki/Macrocystis. [S2] giant pitchers (about 3.5 litres at the largest) and tree shrews: https://en.wikipedia.org/wiki/Nepenthes_rajah, https://research-repository.griffith.edu.au/items/28496ac9-8490-528a-95f7-b4a7e4781afd. [S3] catapult sundew: https://pmc.ncbi.nlm.nih.gov/articles/PMC3458893. [S4] exploding fruit, about 70 m/s and 30 m or more: https://en.wikipedia.org/wiki/Hura_crepitans, https://ora.ox.ac.uk/objects/uuid:7e63fb49-7fda-4295-8a6b-71fa7c69efd4/files/r5m60qt23d. All four read as search summaries, not in full. Every other real-world root named is from memory, to be cited.
