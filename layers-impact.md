# Making layers and themes felt: a study (19 Dec)

A study by an agent (19 Dec, main 8f3aa345a), asked for by the owner: "actually think about how we can actually implement these in a way that is impactful, and actually plausible in code". **Only levers 1 and 2 are approved** (owner, 19 Dec: "Yes, add it"; decisions.md "One thing leads each world"), and they are F10's first step in root-fix-tasks.md. Everything else here is a suggestion: levers 3 to 6, the merges and drops, and section 6's other questions.

Planning checked in the code: the order of the roll and the plain sum, the few draws from the place table (also at Regions.cs:427 and 1030, not only `Fill`), faction-held places using the raiders roster, `kit` never read, and the rows for a world's own people. **Not checked:** the measured overlaps, which come from a small copy of the roller on one kind of world; the game was not run.

**In one line:** worlds feel alike because about twenty layers each add a small weight to the same few sums, only two to six places are drawn from them, and most values end as a lean, a prop or a colour. Filling in more values won't fix that. Letting one or two values lead will.

**How sure this is.** "Read" means read in origin/main's code. "Measured" means counted with a small copy of the roller in Python, over 1,500 to 2,500 rolls of one fixed case: a settled meadow, mid tech, industrial, few survivors. It leaves out the soft-rule breaks, depth and the family tech filter, and the game was not run. "Guess" is marked.

## 1. One roll traced to the screen

Paths are under `prototypes/`; `Gen/` is `poi-generator/src/Gen/`.

**The order hides the theme.** The planet gives its type, air and temperature (`planet-surface/src/Poi/PoiSiting.cs:341-354`). A separate, older roll (`Gen/WorldProfile.cs`, `Roll`) gives population, tech, port and one of six trades. Only then does `WorldRoll.Roll` draw trade, ruler, fall and, late, the theme (`Gen/WorldLayers.cs:482-493`). A theme is picked because it suits what is already there, so it can't change the trade or the fall. `Combine` (`:525`) then adds every layer's table together, with no layer leading.

| Layer | What it really changes today | Where the difference is lost |
|---|---|---|
| Type, air, climate | Ground, water, sky, plants. The strongest layer by far | 23 of 40 types have `arch new`: no planet links to them, so they never roll |
| `land` (32) | Nothing I could find reads it. It is drawn after the ground's kind is fixed | It can name hills on a plain |
| `trade`, `port`, tech | The town's works, plants, depot and needs (`Gen/Regions.cs:783-840`) | Same trade and tech means the same serving places, whatever the fall or theme |
| `fall` | Places, occupants, craters (war falls), damage and wear, world's own people | Best working layer, but a fall swaps two to six places among the same standard ones |
| `theme` | Occupant weights, leans, street props, odds of later layers | No theme that is on names a place; only The Long Queue adds regions (camps, pads) |
| `presence` | Occupants, some places | Rolls 0 to 2; one voice among many |
| `build` (27) | Nothing: all off, and the `kit` word is parsed (`WorldLayers.cs:117`) but never read | Everyone builds alike at one tech level |
| `hazard` (15 on) | Leans and a few props. Mines give signposts and tape (`data/world-dressing.txt:288`); I found no mine in the code | The value itself hurts nothing; only war craters do |
| `sky` | All 2,500 settled test rolls gave "plain sky" | 23 of 25 off |
| `weather` (20 on) | Dials on the type's weather, for the 12 named in `weather/data/weather.json:136` | `ash_fall`, `acid_rain`, `spore_haze`, `fire_storms`, `soot_snow`, `oil_rain`, `glass_sleet` move no dial |
| `flora`, `fauna` | Plant mood (`planet-surface/src/World/PlanetWorld.cs:204`); numbers and odd kinds of animal | Same body forms everywhere (F12) |
| `palette`, `marks`, `creed`, `moment` | Paint, street props, music | Real, but this is the "colours and props" F10 says isn't enough |

**Measured.** The overlap of two worlds' tables (1 = identical odds):

| Pair, both meadow | Fall and theme's place table | Who is in old places |
|---|---|---|
| Same theme, same fall | 0.46 | 0.81 |
| Different theme, same fall | **0.45** | 0.76 |
| Same theme, different fall | 0.15 | 0.75 |
| Both different | 0.15 | **0.71** |

- **A theme does nothing to which places stand.** 0.45 against 0.46 is noise. Falls supply 58% of that table's weight, features 29%, themes none.
- **A fall does change the table**, but a world's table holds about seven kinds and `Fill` draws only as many as it has towns and hamlets, at least two (`Regions.cs:998-1003`). The median roll asks for two before world size scales it. Counting the town's serving places too, worlds with nothing in common still overlap 0.56. Military bases are in 48% of tables and evacuation camps in 44%.
- **Who you meet barely changes.** "Empty" averages 39%, scavengers 19%, squatters 13% on this case. The commonest real occupant holds only 22% of a world. Themes give 7.5% of the weight.

**Three places where a working difference is dropped:**

1. **The world's own people** (`shared/Bestiary/Core/Signature.cs:202-204`) is a good rule system: soldiers on roads, pilgrims, ghouls. But only 5 of the 30 themes that are on have a row in `wildlife.json`, and 6 of the 29 falls fall back on their group's.
2. **A faction holding a place is played by raiders.** `Held` serves both gang and faction, and takes the `raiders` roster (`Gen/Occupancy.cs:547-550`). An invaded world looks gang-run.
3. **Falls that foul the air** set `air=foul`, but only the roll's own filters use it. What you breathe comes from the planet. A fall's temperature and water do reach the world (`PoiSiting.cs:367-369`).

## 2. The levers

All of these rearrange or restyle parts we have: they can't hide a small stock of rooms, creatures and buildings. The stock is 79 families, and 58 are named by values that roll. F10's redo and F12's creatures still carry the long run. Sizes are guesses.

### Lever 1. One thing leads (S to M)
**Rule:** each settled world has one or two leads, its fall and its theme. Each lead names the place kinds that make it itself. A set share of the free picks (try 60%) comes from the leads' lists; the rest is today's mix. A lead also guarantees at least one of its kinds, if its tech and ground allow. "Plain" worlds are led by the fall, unsettled ones by features and wild kinds.
- **Hooks:** `Combine`; `Choose`, `Fill`, `Countryside` and `Wild` in `Regions.cs`. Families already fall back to their age's form (`WorldProfile.ForAge`).
- **Missing:** a `lead` field in world-layers.md; lists for 30 themes from kinds that exist.
- **Cost:** no frame or memory cost. Same number of places, but if leads favour big sites (military bases are about 40% of layout time, per T1.13's row) loading slows. Cap large kinds per lead.
- **Risk:** monotony within a world, and low-tech fallbacks may collapse two leads into the same kind. The proof must include low tech.
- **Brings on:** `economic_collapse`, `hush_suburbs` and other values that lack only some of their places.

### Lever 2. Someone holds it (S, then M with T2.15 and F21)
**Rule:** one occupant leads too, drawn from the world's own mix, at about 60% of eligible places. It can be "empty" where the fall says so. Measured on the copy: overlap between worlds falls from 0.72 to **0.40**. The same holder is on the roads, through the world's own people. Later each settlement zone can have its own holder, which gives borders.
- **Hooks:** `Occupancy` after `Combine`; `OccupancyLayer.Roll`; `wildlife.json` rows; T2.15 step 1's single spawn path for real faction defenders; T2.14 slice E for where they settle.
- **Limits from rulings:** Husks and warping never lead by this rule: F48's degree owns them, and a den stays hidden from outside. Slice E, not the theme, says whether people live in the old places.
- **Cost:** none by itself. Armed leads mean more active fighters near you; use T2.15's caps.
- **Risk:** a hostile lead makes a world a slog. Needs quiet rooms and empty places (T2.15 step 4).
- **Brings on:** `drone_wars`, `sleep_sickness`, `enclave_wars`; and some `ran` values (`syndicate`, `alien_regime`, `occupier`, `machines`), if a ruler weights the holder.

### Lever 3. People build their own way (M)
**Rule:** a `build` value is a data overlay on the tech level's look: materials, roofing, window share, gables, edges, colours, and weights on the house families. One old-world style per world, one for the living.
- **Hooks:** `data/eras.txt` already has these very words; `EraPass.Apply` (`Gen/Poi.cs:185`) applies them to each kit-built place and `Plot.cs:22` to the large ones; `homes.txt` weights house parts; `HomeCulture` picks families per town.
- **Missing:** the overlay record, the style passed in `LayoutHints` and in the culture and layout cache keys.
- **Cost:** no extra pass, so near nothing at load. Frame cost only if a style adds materials or more roof pieces: check the draw count. Memory about the same.
- **Risk:** recolouring. Each style must move at least materials, roof and openings, or it stays off. It must sit in the shared era step so F10's rebuilt kinds inherit it.
- **Brings on:** about ten by overlay (guess): `gabled_timber`, `stone_keep`, `ribbed_adobe`, `brick_terrace`, `concrete_slab`, `glass_tower`, `white_clinical`, `scrap_weld`, `tiled_courtyard`, `corporate_block`. Those needing a new form wait: domes and sealed modules for F2; `arcology`, `buried_warren`, `stilt_timber`, `ship_hull_town`, `undersea_domes` for F10.

### Lever 4. Hazards that act (M; L with real mines)
**Rule:** a hazard value makes areas: where (round works, along roads, in a kind of ground, or everywhere), what (radiation, bad air, heat, cold), how strong, how it shows. One reader feeds the suit. This is F28, widened from "bad air, heat and cold" to areas.
- **Hooks:** `SurfaceZone.Outside` already sums radiation from the planet, craters and storms (`slice/src/Surface/SurfaceZone.Outside.cs:51-55`) and takes temperature and toxic air. Crater rings already do exactly this for one case.
- **Missing:** the area list, its ground look, NPCs and wildlife reading the same figure (F55), path avoidance.
- **Cost:** a lookup per reader; small if areas are kept in a coarse grid. Memory small.
- **Risk:** areas that cover roads or the only way in. Keep the route to a place passable with ordinary gear.
- **Brings on:** `bad_air`, `thin_air`, `heat`, `cold`, `corrosion`, `scalding`; then `chemical_war`, `poison_air`, `runaway_heat`, `long_winter`. Makes `radiation`, `toxic_runoff`, `spores` and `mutagen`, already on, true.

### Lever 5. Ground and sky tell the truth (S, then L in F11, F7)
**S:** fill `land`, gravity, rings, moons and sun values from the body, as type and air are now, so later layers react to the real world. Give the seven weather values above their dials, and let a fall or weather value tint haze: `SkySystem` already has a haze colour by air kind (`:62-79`). **L:** crossings, ravines and great landforms as ground that changes your route. That is F11, not F10.
- **Cost:** the S part none; new landforms cost load time and far view.
- **Risk:** the S part alone shows little.

### Lever 6. What is worth having here (S to M, **suggestion, not asked for**)
**Rule:** leads say what is plentiful and what is short. Caches and traders lean with it. Today a cache reads the place's kind, tier and tech only (`slice/src/Places/PoiPlaces.cs:667-675`). On a dry world water is worth trading; after a blockade, fuel.
- **Risk:** economy balance. Amounts lean; nothing essential to leaving a system may go missing (T2.11).

**Why these and not more themes:** levers 1 to 3 decide what stands, who is in it and how it looks from 300 m. Players meet those first.

## 3. Five worked worlds

Each comes from rules, not a written scene. Values marked * are off today.

**A. Meadow, drone wars\*, plain.** You come over a rise to a military base and a substation in grey concrete slab. Nothing human moves. Sentries walk the road between them, so you take the ditch. The second place is the same holder: machines, swept floors, lit. Survivors live apart, a hamlet well out, if slice E's value says so. To do: choose which machine-held place is worth the fight. *Needs levers 1 to 3.*

**B. Meadow, sleep sickness\*, The Mercy Hospitals.** Same grass and sky. First sight is a white clinic beside a brick terrace street, and people walking slowly who ignore you. Inside are rows of sleepers and a few carers; nobody attacks. To do: talk, trade, take nothing from a ward with its keepers watching. *Needs levers 1 to 3.*

**A against B.** Same type and tech. Different first place, walls, people and danger. Today they would share most of their serving places, the same buildings, and a mix of empty rooms and scavengers.

**C. Canyon, drought\*, The Water Tax.** Adobe and scrap. The dry river is already real. The water works is the strongpoint, held by a gang; hamlets stand near it but not in it. Water sells high. To do: pay, sneak or fight for the one full tank. Another canyon with a blockade instead has a busy wrecked port, smugglers and fuel shortage, and its water works stands empty. *Needs levers 1, 2, 3 and 6.*

**D. Glacier, vanishing\*, Hush\*.** Pitched roofs, whole houses, doors shut, tables set. "Empty" leads, so the first four places have nobody. Then one has something wrong in a back room, never shown from outside. The cold is the clock. To do: move house to house for warmth and supplies. The quiet only works if other worlds aren't 39% empty too, which is why lever 2 matters here most. Lamps left on (`long_life_lamps`) still have to be built before Hush is whole.

**E. Volcanic, poison air\*, Foundry Belt.** Brick works and stacks on the skyline, brown haze. Near the works the air needs a mask; upwind it doesn't. Scavengers hold the yards because they have filters. To do: time trips into the bad ground, where the best salvage is. Another volcanic world led by The Old Ground has no works, no haze, guardians and stone that isn't ours, in clear air. *Needs levers 1 to 4.*

**What would still feel alike:** creature bodies (F12), room plans inside one kind (F10), and the land itself on two worlds of one type (F11).

## 4. Merge, stay off, or drop

Suggestions for the owner. Merging keeps each idea as a variant; nothing liked is deleted.

**Test:** a value is on only if it changes at least two of: what stands, how it is built, who is met, what hurts, what is worth having.

**Merge (same holder, same signs):**
- The Good Kilometre into The Last Keepers: both are keepers doing a handed-down duty.
- The Second Wind into False Spring: both are survivors rebuilding.
- Empty Ark\* into The Waiting World: both are ready and unlived-in.
- Falls: `long_sleep` with `sleep_sickness`; `meteor_swarm` with `meteor_impact`; `ai_silence` with `grid_cascade`; and `slow_fade`, `emigration`, `neglect`, `ageing_colony` into one slow emptying.

**Stay off until their task:** Titans' Meadows, Teeth in the Trees (F12, F24); Glass Garden, Grand Scenery (F11); Pit Worlds (underground towns); The Last Days (F46); Wrong Stars (needs sky bodies). Wall Cities and Road Warrens need new kinds, and are worth building early in F10: each brings a holder, a building form and a thing to do.

**Drop, or keep only as dressing:** The Sale and Souvenir World as themes, since they are tags and signs. `magnetic_flip` and `mirror_burn`, because I can't name what a player would notice (guess). `folding`, `time_stutter`, `dimensional_tear`, `wormhole_tides` can't be shown by any part we have.

**A dead lean:** Overgrown Metropolis multiplies `city_covered` by 20, a type no planet can be.

## 5. Order and first slice

**Slice 1, "the lead" (S to M). Mostly data, no new art.**
1. The `lead` field and the 60% share for places (lever 1) and occupants (lever 2).
2. Lists for the 30 themes and 29 falls that are on, from families that exist.
3. Rows in `wildlife.json` for the 25 themes and 6 falls without their own people, from kinds already there.
4. A pair table: the F10 proof as a printed count. Same type and size; same pair against different theme, different fall, both. Judge on places, holders and people met that really stood, not on odds.

It would be felt because the first places and first people both change. It will not fix how buildings look. If the owner still says "alike" after slice 2, the stock is the problem, and F10's new kinds should jump ahead of switching values on.

**Then:**

| Step | Job it belongs to | Notes |
|---|---|---|
| 2. Build styles, first five | F10, before kinds are redone | So redone kinds inherit it |
| 3. Real faction holders; holder per zone | T2.15 step 1, then F21 | Slice E says where they settle |
| 4. Hazard areas: radiation, bad air, cold, heat | F28 with F55 | Then air and climate falls turn on |
| 5. Truthful land and sky, weather dials | Small; with T2.9's facts and F7 | Cheap, quiet |
| 6. Partly built values, one by one | F10's first step | Only through the test in section 4 |
| 7. Scarce and plentiful | New row, if wanted | After traders settle |
| 8. New kinds, ground, creatures | F10, F11, F12 | The long run |

**A change to F10's first step (suggestion):** do slice 1 before finishing the 4 themes and their falls. Switched on today, they would be averaged away like the rest.

**Clashes:** slice E and T2.15 touch `Regions.cs` and `Occupancy.cs`. Slice 1 should stay in `Combine` and `Choose` and follow whichever merges first. World layouts will change for old seeds, so any test pinned to a seed needs a look. F46 rewrites `age`, so leave age out of slice 1.

## 6. What the owner must decide

1. **May one thing dominate a world?** About 60% of the free places and of who holds old places, instead of an even mix. Recommended. Higher is stronger and more repetitive.
2. **May a hostile holder lead near the rim,** or should early worlds lean to empty, survivors and keepers?
3. **Do slice 1 before finishing the partly built themes?** Recommended.
4. **The merges and drops in section 4.**
5. **Hazard strength:** a nuisance ordinary gear handles, or ground you can't enter until you have better gear? (Answered by the owner, 19 Dec: both, mild over most of a world with pockets that need better gear; F28.) And are real mines wanted? They are the costly part.
6. **Is "what is plentiful or scarce here" wanted?** It is my addition.
