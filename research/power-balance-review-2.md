# Second independent review: power, capacitors and the cost of the early journey (16 Dec 2026)

Source read: `proto/blocks-f8` at 08ab291b, docs-staging as of 16 Dec. Nothing was run in the game and no repository was changed.
Marks: **[code]** read from code, data or logs; **[calc]** worked out by a script beside this file; **[assumed]** my judgement.

## 1. Verdict

- **Neither early step is a slog of ore.** First flyer: about 1,070 ore all told (foothold 385, Skiff 686), roughly half an hour of hands-on work, an hour if gathering is three times slower than I think [calc].
- **What makes the wait is levels and luck, not power.** Thrusters open at level 5 (1.3 h at the pace the data states), warp and fold T1 both at level 10 (3.8 h). The work for a first warp is about 1.5 h, so the player stands about for two hours or grinds experience [calc].
- **The trap is the first starsilver, smaller than I first wrote.** The way out is a moon (about a quarter of starts; 0 to 31% across nine logged runs), an intact warp drive in a wreck, starsilver in wreck holds, or a vault on the start world. Counting moon, orbit and ground wrecks, **about 1 start in 7 has none of the first three** (14%; 19% with no moons at all; 7% at 4 bars a hold) [calc, `starts.py`]. Clearing five places on the start world finds a drive's worth 78% of the time, eight places 91% [calc, `lootshare.py`]. See section 4b.
- **Stripping a wreck's plating is about ten times as fast as mining.** It comes off a block a blast, 9 ore each, one blast every 0.3 s [code]: some 900 ore a minute at a block every 0.6 s [assumed], against 89 to 121 dug by hand. A warship's plate carries 12 gravium a block. Unless T4.3 slows this, ore bills stop mattering after the first wreck, whatever tables A and B say.
- **T4.11 is slightly worse for the journey and much better for the gauge.** It adds about 170 ore to a first warp ship and about 350 to a first fold ship, a few minutes each. But its gate leaks, and its shields make well-powered equal fights endless.
- **Mining tools don't grow as their speed figures say.** Raw speed goes 1 to 39; ore brought home goes 1 to about 6 or 7 [calc].

## 2. Gathering rate, worked out

[code] `GroundWork.Wear` and `SleeperTool.Dig`: a pulse every 0.18 s does 3 x tool speed x 0.18 to the centre cell, less to cells inside the dig radius. Ore durability 3, 3 ore a cell (`slice.json`, not the test data's 12). Bodies are squat lenses of radius 1.4 + 1.3 x amount; common ores one per 3 cells of 200 m, cobalt and neodymium one per 27, gold 48, gravium 75. The pack holds 1,500 SU and ore takes 1.
[calc] `gather.py` digs such bodies cell by cell; `tools.py` adds finding, walking or driving, and haulage.

| Tool | Level | Raw speed | Digging, ore/min | Common ore brought home, ore/min | x Sleeper tool | Neodymium, cobalt x | Gravium x |
|---|---|---|---|---|---|---|---|
| Sleeper tool | 1 | 1 | 139 to 225 | 89 to 121 | 1.0 | 1.0 | 1.0 |
| Mining drill | 7 | 2.5 | 196 to 380 | 107 to 159 | 1.3 | 1.0 | 1.0 |
| Plasma drill | 12 | 5 | 396 to 815 | 152 to 208 | 1.7 | 1.2 | 1.1 |
| Vehicle drill T1 | 7 | 6.25 | 375 to 765 | 234 to 350 | 2.9 | 2.9 | 3.3 |
| Laser T2 | 17 | 15.6 | 423 to 851 | 276 to 453 | 3.5 | 3.3 | 4.1 |
| Laser T3 | 20 | 39 | 2,060 to 4,150 | 580 to 840 | 5.8 to 7.3 | 5.0 | 5.4 |

A common body holds about 690 ore, gravium about 240. Aiming 0.3 to 0.8 s a cell, 30 s to find each body, 6.5 m/s on foot and 35 to 45 m/s by vehicle are [assumed]. The first review assumed 40 to 250 ore a minute by level; the test rig's 45 is well under.

**Experience.** 3 x 0.05 for an ore cell is 0.15, so each ore mined and crafted is worth about 0.08. Foothold plus Skiff alone reaches level 5; a first warp ship reaches level 8; a first fold ship level 10 [calc]. The stated 0.95 a minute is therefore likely too slow for anyone who is building. It dates from 14 Nov, after ore went to 3 a cell.

## 3. The journey

Where the docs stand: decisions.md 16 approves the stage shape "with no hour figures". DESIGN 7 gives 79 minutes to level 5 and 3.8 hours to 10. DESIGN 326 gives the route: flyer, moon, warp, high-gravity world, fold. **Docs disagree or are silent on:** which Fabricator makes drives (owner, 4 Dec: T1; data: warp coils need Fabricator T2, 216 ore and 3 points); DESIGN 326's "usual" moon, which three starts in four lack; any target hours for the moon, warp or fold; what a war-zone or core ship should be.

Hands-on hours are mining + half the crafting + trips (25 min for a first warp, 30 min for a first fold), times 1.5 for food, fights and getting lost [assumed]. A ship is grown, not rebuilt, as our own blocks come back whole [code]. My journey ships are the Skiff plus 60 plated cubes, Life Support, bigger cargo and the drives. They are designs on paper.

| Step | Level now / mine | Level clock h now / mine | Hands-on h, running total | Ore added: now / T4.11 / mine | What the player owns | What causes the grind | Could come from loot and salvage |
|---|---|---|---|---|---|---|---|
| Foothold | 3 | 0.6 | 0.2 | 385 / 385 / 385 | Core, T1 generator and capacitor, Fabricator T1, Life Support | None | 0 to 10%: caches on foot |
| First flyer, Skiff | 5 | 1.3 | 0.5 | 686 / 686 / 686 | 31 t, 2 T1 capacitors, 1 T1 generator | Level 5 | 0 to 10%; up to 85% beside a crashed freighter (1 settled start in 3) |
| Fabricator T2 | 5 | 1.3 | 0.6 | 216 / 216 / 216 | Cobalt, first rare trip | | 0 to 10% |
| Moon, wreck and first warp | 10 / **8** | 3.8 / **2.6** | 1.5 | 793 / 961 / 961 | 67 t, warp T1, one T2 capacitor | Level 10; 24 starsilver ore; a T3 thruster node it never uses | Up to 95%: one capital wreck gives the drive's parts and the plating |
| First fold, landing at 2.2 g | 10 | 3.8 | 2.4 | 389 / 738 / 626 | About 100 t, fold T1, two T2 capacitors, 9 MW | Trips, 48 starsilver ore, 16 raw fold crystal | Up to 80%. **Too thin:** a hold has 1 fold crystal and 8 are needed |
| 5 g world | 10 | 3.8 | 2.4 | 223 / 466 / 358 | Same ship, about 145 t | Lift, then generators | Up to 80% |
| Faction space and war zone | 12 | 5.2 | 2.9 | 3,168 / 3,729 / 3,509 | Shielded fighter, 111 t | Hull, half the ore | Up to 90% |
| Core run | 20 | 14.5 | 4.1 | 9,686 / 11,362 / 10,540 | Hauler with T2 drives and shield | Hull 60%, level 20 | Up to 90%; emitters from labs |

- **Loot column** [calc, `lootshare.py`]: plating is 22 to 74% of a step's ore and the parts a wreck's machines break into another 19 to 63%. Foothold, Skiff and Fabricator T2 are set low by judgement, as few players have a wreck in reach that early. It is a ceiling for a player with a wreck in reach, not an average.
- T4.11's ore is the cheapest ship that meets its rules, which uses stacked T1s. Built its intended way, each T2 capacitor costs 114 ore more than mine.
- **Distances** [calc from the galaxy generator]: nearest star to a rim start about 6 LY (2 to 16), so a first fold burns 6 to 16 crystals (12 to 32 raw). Planet trips are 2 to 5 AU, so warp T2's 37.5 AU has no use inside a system. Rim to core is about 16 fold T1 jumps or 7 fold T2, 465 crystals either way.
- **Gravity.** Every system has a 2.2 g world and the first fold crystal lies there. Of twelve stock flyers and hovercraft only the Bastion, Tender and Rover have comfortable lift for it today; the Skiff, Hauler and Tank barely hover and the rest can't. One more T2 thruster (62 ore) fixes it, so it is knowledge, not grind.
- **Empyrion** [its config]: first small-ship thruster level 5, warp 10, shields 7, CPU extenders 7 / 12 / 20. My capacitor levels 1 / 7 / 12 / 20 land on its CPU ladder.

## 4. Figures table A: power (can be accepted alone)

`*` marks a change from T4.11.

| What | T1 / T2 / T3 / T4 | Against T4.11 |
|---|---|---|
| Capacitor charge, MJ | 30 / 168.75 / 562.5 / 1,464.84 | same |
| Capacitor weight, t | 3 / 12.2 / 29.2 / 54.6 | same |
| Generator output, MW | 3 / 22.5 / 84.4 / 234 | same |
| Generator weight, t | 3.5 / 19.1 / 51.6 / 103 | same |
| Ore, capacitor and the generator of its tier | 56 / **168*** / **462*** / **1,178*** | 56 / 282 / 816 / 1,900 |
| T2 bill* | 30 iron plate, 2 power unit, 10 winding, 4 magnet, 4 circuit board | 4 neodymium ore, not 12 |
| T3 bill* | 60 iron plate, 7 power unit, 2 warp coil, **1 field emitter** | no gravium; 24 starsilver ore, not 54; 16 raw fold crystal |
| T4 bill* | 100 iron plate, 19 power unit, 6 warp coil, **3 field emitter**; Fabricator T3 | no gravium, not 360; 72 starsilver ore, not 135; 48 raw fold crystal |
| Levels | 1 / 7 / **12*** / 20 | T3 at 15 |
| Points | 0 / 1 / 1 / 3 | same |
| Capacitor gives its charge in | 8 s; core 1.8 MJ over 240 s | same |
| Thrusters, hover plates, gyros | x15 | same |
| Warp T1 / T2 | **160* / 540*** MJ over 10 s | 150 / 480 |
| Fold T1 / T2 | **320* / 1,080*** MJ over 20 s | 300 / 960 |
| Shield rebuilding T1 / T2 / T3 | 6.5 / 35 / 80 MW | same |
| Shield points a second | **400* / 2,250* / 7,500*** | 750 / 4,200 / 14,000 |
| Shield holding; crystal a point | 1% of draw; 0.00002 | same |
| Guns, MJ a shot | gatling 0.16, cannon 2.78, rocket 3.8, laser 1.2, minigun and point defence 0.42, flak 0.9, rocket turret 10.8, plasma 86.4, artillery 31.5 | same |
| Drill, lasers, harvesters | x1.5 | same |
| Core gravity; fuel unit | 0.015 MW; 2.7 MJ | same |
| Life Support, fabricators, lights, comms, doors, solar, teleporter | as today | same |

**Rules**
1. **Payment as T4.11:** lift first, a shot paid whole off the bank or not fired, everything else shares. **My tenth-of-the-bank reserve is withdrawn.** It broke jumps: with no generator running a first warp stalled at 152 of its 160 MJ, fold T1 at 304 of 320, warp T2 at 506 of 540, fold T2 at 1,012 of 1,080 (`spool.py`). Without it all four finish on time.
   **Instead the owner's own 12 Nov rule does the work: a shield at 0 fries its generator until it is repaired.** The branch doesn't have it: `TickShield` rebuilds from nothing [code], T4.11 doesn't list it and F32 holds it. It must land with this job. Two readings for Planning: losing power drops the bubble without frying it, and gravity fails when the bank is empty, not at the first shortfall (`GravityHolds` wants supply of exactly 1).
2. A drive starts only with its whole charge stored. A shot is paid whole or not fired. Hover plates draw by lift used. No shield cooldown. All as T4.11.
3. **Build check***: generators at least 1.5 x steady hover at home gravity; bank output covers hover + the strongest one-way push + turning + shield + guns. T4.11's "everything running at once" adds thrusters that push against each other: the Skiff itself fails it (10.3 MW against 7.5).
4. **NPC fuel***: 10 minutes of the craft's own steady hover, never hours at full load. NPC flight burns no fuel (DESIGN 1508), so the hold is purely loot. Today's rule is 1.5 h at full load (`CraftNeeds.FuelHours`); with x15 draws a Shuttle-sized trader would carry about 1,100 burnstone packs. Mine gives about 25. `BlueprintTest`'s hour of full load in storage needs the same change (30 minutes of hover).

**Figures outside power that decide the first warp***
- Warp T1 opens at level 8 behind thruster T2, not level 10 behind thruster T3. Fold stays at 10. F67 makes the level moot, but the needless T3 thruster parent should still go. Under F67 the whole chain to a first fold costs about 21 points, reached at level 6 (1.7 h).
- Loot figures: section 4b.

## 4b. Rare parts and where they come from

**Owner, 16 Dec:** high tiers need "more ore, and rare ore or rare parts"; "exploring and raiding is where a lot of the fun lives"; "you can make the rare parts yourself, but they're costly and require rare ores to assemble"; "Look to empyrion for advice on this".

**Empyrion, checked in its Templates.ecf and Containers.ecf:** the planner read it right. Small-ship CPU extender T2 has 2 flux coils and no loot-grade part; T3 doubles the bulk and adds 8 coils and 2 small bridges; T4 keeps T3's bulk and adds 2 power coils and 1 small matrix. Bridge 600 s, matrix 900 s, Advanced Constructor only. Containers give them at 3 to 9%, one special one at 10 to 40%. Its small warp drive and shield use none. I did not recheck the raw-ore totals.

**Which of our parts are rare** [data]

| Part | Ore today | Rare today? | My use |
|---|---|---|---|
| Power unit, control unit | 24, 18 | No: common ore only | Bulk |
| Magnet, logic module, machine frame | 1, 11, 8 | Uncommon: neodymium, gold, cobalt | T2 |
| Warp coil | 16 (12 starsilver, 4 neodymium) | Rare | Mid-grade, like a flux coil: drives, and T3 and up |
| Field emitter | 23 (4 raw fold crystal, 3 gold) | Rare, but cheap: 8 s of Fabricator T2 | **The gate part, made dear** |
| Fusion core | 14 (4 emberite) | Rare, and loot-only in effect: no world has emberite | Not used |

**Price and finding**

| | Warp coil | Field emitter* |
|---|---|---|
| Made from | 4 starsilver bar, 4 magnet (as now) | 8 fold crystal, 4 logic module, 3 control unit, 6 winding, 4 magnet |
| Ore | 16 | **142**, not 23: 16 raw fold crystal, 12 gold, 4 neodymium, 110 common |
| Its own crafting step | 30 s (as now) | **5,000 s, not 14:** 10 min in Fabricator T2, 3.3 in T3 |
| Fabricator | T2 | T2 |
| Hands-on time to make one [assumed trips] | About 10 min with the trip to a vacuum world, 1 to 2 in a batch | About 15 min alone, 4 to 5 in a batch of four, plus the 10 min wait each |
| Found whole today | 2 in each intact wreck's warp drive, about 5 min each; 0.2 to 0.9 a place | Research base 1.4, biolab 1.9 a place, so 8 to 11 min each on a 15 min raid. Elsewhere 0.1 to 0.9 |

- At today's price no raid is worth it: one crystal body makes 170 emitters.
- **Where loot is too thin** [calc, `loot.py`; one vault, one hidden stash and four side caches a place is assumed]. **(Corrected 17 Dec: real places average 20 caches, a Meridian garrison 113, so every figure a place here is low; root-fix-tasks.md T4.3 "Raids pay" has the measured ones.)** A garrison with guards gives 0.28 emitters, the same as an empty factory: 54 min of raiding for one. Common places give 0.1 to 0.25, which is fine for what they are.
- **Loot figures to change*** (all in existing tables): places someone holds roll two tiers up, as infested ones roll one up now; `field-emitter` also tagged military, vault and reactor; `warp-coil` also industry and military; a drive wreck's hold 4 starsilver bars (1 to 2 now) and 3 fold crystals (1 now). A held garrison then gives 1.5 emitters, 1.5 coils and 6.7 bars; a military base 1.6 and 1.6.

**Two versions of the gate**

| | 1: field emitter, existing (recommended) | 2: lattice core and array |
|---|---|---|
| T3 capacitor or generator | 462 ore: bulk 288, 2 coils, 1 emitter | 462: bulk 324, 1 core |
| T4 | 1,178: bulk 656, 6 coils, 3 emitters | 1,170: bulk 620, 2 cores, 1 array |
| The part's price | 142 ore | Core 138 ore (12 starsilver, 12 gold, 10 neodymium); array 274 (a core, 4 of today's emitters, 4 logic module) |
| Work | One recipe; fold T1 and T2, shield T1 and T2 and scanner T3 take the emitter's old ingredients instead, same ore | Two new items, recipes, icons and loot lines |
| Against it | T4 has more of the same part, not a rarer one | **The owner dropped them, 12 and 22 Nov: "they can go, we don't need them"** (tech-tree-pacing.md line 5). DESIGN 809's "use to be decided" is out of date. They'd also have to stop being Unique |

Version 1: it costs the same, needs nothing new, and doesn't reopen a ruling. If the owner wants a distinct T4 part, version 2 is ready.

**Where Empyrion's shape doesn't fit us.** (a) It puts optronics only in its CPU extenders. Asking one of every thruster or hover plate would be a slog, as a ship carries dozens; those take starsilver or coils. (b) No rarer part than the emitter can be made today; the fusion core is the natural T4 one once emberite is in the ground. (c) Our bulk has to grow more than its does, or stacking the tier below wins.

**A first warp drive within reach of the start** [calc, `starts.py`]

| Way there | Today's code | Under the 4 Dec ruling |
|---|---|---|
| A moon in the start's orbit | 27% taken, logged 0 to 31% | same |
| A capital wreck in orbit, drive intact | 69% | same |
| A crashed freighter on the start world | about 34% on a settled world, 30% with its drive; more on an empty one | same |
| What the drive gives | The whole drive, working at once, no unlock | 2 warp coils, 2 control units, 2 power units, 30 iron plate: a whole first drive's parts, still level-gated |
| No moon and no drive | 16% | 16% |
| ... and under 8 bars in orbit's holds | 14% | 14%; **7% at 4 bars a hold** |

- **The drive's survival is certain, not a share** [code]. `Damage` takes a rounded share of each kind of device and a hull has one warp drive: at 30% or 40% that rounds to none, at 55% to one. So abandoned, infested and live wrecks always keep it and ruined ones never do. No orbit wreck is ever ruined; a quarter of crashed freighters are.
- **Can't be known without running the generator:** how often a start has a moon, the start world's facts and so its freighters, how many pieces a hull breaks into, whether the drive can be walked to, how many caches a place has.
- **4 bars a hold is still worth it, as a loot figure,** not an owner question: it halves the stranded share. Then a few raids cover the rest, by luck and not by promise. The 12 Dec system check counts starsilver anywhere in the system, including where only a warp drive reaches.

## 5. Figures table B: one cost rule for the whole tree (separate, can be refused alone)

**Candidate tested: the Director's "cost grows at the rate of mining speed".** Its speeds and ore figures are right [code]. Its reason isn't: real take grows about x1.2 to x2 a tier, not x2.5. So costs at x2.5 a tier would outrun mining, which is what makes a new tier feel dearer. If costs only matched real take, every tier would cost the same minutes and no tier would feel like anything.

**Rule I'd use: x2.5 ore a tier in all, the rare ore inside it two to three times at most (table C), capacitors and generators on table A's steeper steps (x3.1, x2.7, x2.6).** x2.5 is also the most that never makes a higher tier dearer per unit of output (thruster T5 gives 2.51 x a T4). Rare ores should grow slower because hand tools bring home gravium no faster at any level.

| Part | Today | x2.5 rule | Seconds of mining with the tool that level has, today | With the rule |
|---|---|---|---|---|
| Thruster T1 to T5 | 35 / 62 / 54 / 180 / 516 | 35 / 88 / 219 / 547 / 1,367 | 20 / 13 / 11 / 36 / 41 | 20 / 18 / 44 / 110 / 109 |
| Hover plate | 36 / 78 / 170 | 36 / 90 / 225 | 21 / 16 / 34 | 21 / 18 / 45 |
| Gyro | 40 / 54 / 130 | 40 / 100 / 250 | 23 / 11 / 26 | 23 / 20 / 51 |
| Container T1 to T4 | 16 / 18 / 26 / 52 | 16 / 40 / 100 / 250 | 9 / 10 / 15 / 11 | 9 / 23 / 58 / 51 |
| Shield | 124 / 287 / 474 | 124 / 310 / 775 | 25 / 58 / 38 | 25 / 63 / 62 |
| Warp | 176 / 298 | 176 / 440 | 36 / 60 | 36 / 89 |
| Fold | 284 / 528 | 284 / 710 | 57 / 42 | 57 / 56 |
| Fabricator | 47 / 216 / 272 | 47 / 118 / 294 | 27 / 126 / 55 | 27 / 68 / 59 |
| Life Support | 18 / 61 / 158 | leave | 10 / 12 / 32 | |
| Drill T1, laser T2, T3 | 82 / 229 / 552 | leave (x2.8, x2.4) | 17 / 38 / 44 | |
| Harvester, solar | 18 / 59 / 141; 8 / 22 / 58 | leave | | |
| Comms | 43 / 278 / 670 | 43 / 108 / 269 | 25 / 56 / 113 | 25 / 22 / 45 |

**Where one rule is wrong**
- **Weapons** aren't a ladder of one thing. Price by damage a second. The plasma turret is the outlier: 84 ore at level 20 for 14,400 a shot, against 431 for flak.
- **Hull** has no tier and is 64 to 91% of every ship from the Shuttle up. It already grows the total: Skiff 686, Dart 2,139, Hauler 8,246, Frigate 22,199. Don't put a multiplier on it.

**Effect on each step:** first flyer 0; Fabricator T2 98 less; first warp 22 more; first fold 26 more; 5 g 76 more; fighter 0; core ship 1,756 more (17%, about 14 minutes). The Frigate rises from 22,200 to 24,600 (11%, with table A): 1.2 h to 1.4 h with a vehicle drill, 0.5 h with laser T3. No big ship becomes a slog through this rule.

**Table C: the rare item in each high tier.** Totals stay table B's; these are inside them. `rare_rec.py`.

**High tier is T3 and up, plus shields, laser T2 and the T2 drives, which open at level 12 or later.** T1 is common ore. T2 takes an uncommon ore found on every planet. T3 and up take starsilver, as bars or coils; what a ship carries one or two of takes the field emitter. Today only warp, fold, shield, Fabricator T3 and scanner T3 ask for anything rare; `rare.py` is right.

| Part | T2 | T3 | T4 | T5 |
|---|---|---|---|---|
| Capacitor, generator | 4 magnet | 2 coil, **1 emitter** | 6 coil, **3 emitter** | |
| Thruster | 2 magnet | 4 magnet, 2 bar | 8 magnet, 2 coil | 16 magnet, 4 coil, **1 emitter** |
| Hover plate / gyro | 2 / 4 magnet | 4 / 8 magnet, 2 bar | | |
| Container | common | 1 machine frame | 2 machine frame, 2 bar | |
| Life Support | 2 machine frame | 3 machine frame, 2 bar | | |
| Fabricator | 2 machine frame | 4 machine frame, **1 emitter** | | |
| Laser | 5 hardened plate, 2 bar | 8 hardened plate, **1 emitter** | | |
| Harvester / comms | 3 / 4 hardened plate | 4 / 6 hardened plate, 1 / 2 bar | | |
| Solar / scanner | 1 logic module | 1 logic module, 1 bar; scanner also 2 fold crystal | | |
| Shield (T1: 2 fold crystal, 1 logic module) | 4 fold crystal, 2 logic module, 1 coil | 2 coil, **2 emitter** | | |
| Warp (T1: 2 coil) | 4 coil | | | |
| Fold (T1: 4 coil, 8 fold crystal, 4 logic module) | 8 coil, 16 fold crystal, 8 logic module | | | |

Weapons by strength: plasma turret, artillery and laser gun 1 emitter each; the rest as today. Vehicle drill T1: 2 machine frames for its 2 hardened plates.

| Item | Found | Dug |
|---|---|---|
| Starsilver bar (3 ore) | Vaults 1 to 13 a place, drive wrecks' holds | Any vacuum world |
| Warp coil | Wrecks' warp drives; ship and tech rooms | As above, plus neodymium |
| Fold crystal (2 ore) | Labs, drive wrecks' holds | Any world of 2.2 g and up, at least one a system |
| Field emitter | Labs, biolabs; garrisons and vaults with the loot change | Fold crystal, gold, neodymium |

- **First warp and first fold hold no emitter,** and their ore is unchanged. First warp: 24 starsilver, 12 neodymium. First fold: 48 starsilver, 16 raw fold crystal, 22 neodymium, 12 gold, all in the player's own system.
- **No circle,** if warp T1 stops requiring thruster T3. Emitters need a 2.2 g landing, which a first warp ship with one T2 thruster makes.
- **Container T4 opens at level 7 today**; with starsilver in it, it should open at 10.
- **No slog later:** the core ship asks for 2 emitters, 240 starsilver ore (less than one body), 72 raw fold crystal.

**The tools are the weaker half of "hand in hand".** The laser T2 costs 229 ore and brings home only 1.2 x the vehicle drill, as its dig radius is 1.42 m against the drill's 2. A radius of 2.5 m gives about 614 ore a minute against 360 [calc] and makes it a real step.

## 6. Simulation

Fights (`fight.py`, `tune2.py`): two craft in passes of 10 s on and 8 s turning, 35 / 45 / 65% hits by size, 25,000 effective hull on a fighter [assumed].

Minutes matter less than whether the fight ends. "Ease" lets go of push under a third of charge; "hold" never does. 35 to 65% hits (`fry.py`).

| Equal craft, both easing | T4.11, rebuilds from 0 | T4.11 + fries at 0 | **Mine + fries at 0** |
|---|---|---|---|
| Fighter, 3 T1 capacitors + 2 T1 generators | 136 s | 114 s | 112 s |
| Fighter, 1 T2 + 1 T2 | **never ends** | **never ends** | 59 s |
| Fold fighter, 2 T2 + 2 T1 | 148 s | 151 s | 62 s |
| Gunship, 3 T2 + 2 T2 | **never ends** | 115 s | 41 s |
| Gunship, 1 T3 + 1 T3 | **never ends** | 147 s | 41 s |
| Big ship, 2 T3 + 2 T3 | 64 s | 39 s | 38 s |

**Corrected 17 Dec** (designer, the same script run 200 times; four fights a row were too few): the T1 fighter's 112 s is a median of 59 s, with a third of fights near 115 s; the T2 fighter's 59 s is 60 s, none over 100 s.

- **So the simpler rule works, but only with the lower rebuild.** Frying alone leaves T2-power fighters at T4.11's 750 a second deadlocked, because the shield never reaches 0. At 500 / 2,800 / 9,300 they also end (63 s), so there is room to tune upward.
- **Easing beats holding every time on T1 power** (100% of runs), clearer than with the reserve (50 to 75%). That is the cap management the owner asked for.
- **What is left:** two T1-power pilots who both never ease drain to empty and stall, as their engines take the trickle the guns need. One letting go wins. NPC pilots ease already under T4.11.
- A fighter with everything on empties a full bank in about 11 s (T1 power), 27 s with a fold fighter's two T2s.
- **Sensitivity.** Hit rate and shield rebuild move results most. At 20% hits T2-power fights stall again under any set here; at 25% my fighters take about 130 s and gunships 344 s, with one gunship fight in four not ending. Tune rebuild first in play.

Hover, journey ships (share of generators; seconds of bank with no fuel; minutes on 20 biofuel):

| Ship | 0.2 g | 1 g | 2.2 g | 5 g |
|---|---|---|---|---|
| Skiff | 8%, 248 s, 30 min | 40%, 50 s, **7 min** | no lift | no lift |
| First fold ship | 7%, 506 s, 13 min | 35%, 101 s, 3 min | 77%, 46 s, 1 min | no lift |
| Same, for 5 g | 3%, 381 s | 13%, 76 s | 29%, 35 s | 66%, 15 s |

**Fuel isn't a grind, but it is a trap.** An hour in the air at 1 g takes a Skiff about 110 energy cells, 220 ore, two minutes' digging. But 20 biofuel lasts 7 minutes and then the bank 50 s. The core panel already shows minutes of fuel left; nothing else is needed. Raising the fuel unit would also make bases nearly free to run.

Gathering at half and at 0.3 x my rate: first flyer 0.8 and 1.1 h, first warp 2.0 and 2.7 h, first fold 3.0 and 3.8 h. The level-10 clock is as long or longer in every case.

## 7. Dodges

- **Stacking a lower tier.** Under T4.11 a Skiff reaches a first warp with three more T1 capacitors (168 ore, level 1) and never needs a T2 (282 ore, level 7, neodymium). Fold T1 goes to eight T1s. Fold T2 goes to six T2s (1,692 ore) instead of two T3s (1,632 ore and 360 gravium). With mine each is beaten: four T1s cost 224 ore against a T2's 168; four T2s 672 against a T3's 462; seven T2s 1,176 and 85 t against two T3s 924 and 58 t. No figure makes a tier strictly necessary; the gate is total charge, in ore and tonnes.
- **Overbuilding generators.** One T2 generator (168 ore, 19 t) keeps a T1-class fighter's bank near full for ever, under either set. A generator's output only leaves through capacitors (a T2 capacitor passes 21 MW of a T2 generator's 22.5), so it can't skip capacitors, but it can skip watching them. See section 9.
- **Stripping wrecks for parts is not a dodge.** The owner ruled it 4 Dec: a coreless block comes back as its components, and a device off a wreck you claimed stays dark until unlocked. The code I read gives whole working blocks; that is the old behaviour T4.3 replaces. T4.11 should not go to play before T4.3, or its T3 and T4 power gear comes free from freighters.
- **Stripping wrecks for ore is one, under the ruling too.** See section 1. It needs a figure in T4.3, not a ruling: about 2 s a plated block gives 270 ore a minute, 2 to 3 times the Sleeper tool. Worth the trip, and mining keeps its place.

## 8. What would quietly break

1. Gravity needs supply of exactly 1 (`GravityHolds`), so any overdraw drops cabin gravity. Rule 1's reading fixes it.
2. An empty bank with no fuel sets the shield to 0 at once (`TickShield`). Once a shield fries at 0, this must drop the bubble and not fry it.
3. NPC and blueprint fuel sized by full load becomes absurd at x15 (section 4, rule 4).
4. `HullVessel.Power` and `Lift` size hulks by full load, so wreck loot jumps in value.
5. `bankSeconds` is also read by the hulk builder; moving it to blocks must follow there.
6. Stock Barge hovers at 101% of its generator under T4.11's and my draws; it needs a second one.

## 9. The owner's aims

| Aim | Met? |
|---|---|
| No slog off the ground or to the stars | Yes for ore. Levels and starsilver are the fix, not power |
| Base fold mustn't need extreme gear | Yes: two T2 capacitors, 336 ore |
| Capacitors useful and a gate, like CPU | Yes for jumps, with stacking priced out. Levels match Empyrion's CPU extenders |
| Feel the cap in a fight | Yes on same-tier power. **Not** once a generator is a tier ahead of the guns |
| Chunks for drives, spikes for guns, gravity drains more | Yes: Skiff hover 0.24 / 1.21 MW at 0.2 / 1 g |
| Empty to full in ten seconds | T1 10 s, T2 7.5, T3 6.7, T4 6.3 for one generator to one capacitor; about 20 to 55 s on real ships |
| Whole charge stored; no limit on filling | Yes |
| High tiers take more ore, and something rare | Yes: tables B and C. Every part from T3 up but container T3 |
| Rare parts made at a price, or found | Yes: the field emitter at 142 ore and 10 min, or about 10 min of raiding a lab |
| Exploring and raiding | Yes with section 4b's loot figures. Today a guarded base pays no more than an empty factory |
| Ore and tools grow hand in hand | Costs yes with table B; tools only if the laser T2's radius grows |

**Can't be met together:** a ten-second refill and a gauge that always matters. A quick refill makes generators worth more than capacitors in any long fight. I keep the ten seconds and accept that buying a tier ahead buys calm, at 19 t.

## 10. What the earlier work got wrong

**T4.11**
- "A first warp takes one T2 capacitor, a first fold two" isn't true for a player who shops around at its own prices: T1s are cheaper and open at level 1. Cutting the jump charges reopened the stacking dodge the first review had closed.
- Costs jump x5 at the T2 step, the early one, and 180 gravium a T3, the ore hand tools never speed up.
- It keeps warp T1 behind thruster T3 and T3 power behind starsilver, without checking the first starsilver can be had.
- The shield rate survives an equal attacker for ever on T2 power.
- At an empty bank the shield starves the guns; lift first doesn't cover it.
- The "everything at once" build check, and no change to NPC fuel.

**This review's first version**
- Its tenth-of-the-bank reserve stalled every jump with no generator running, and the owner's 12 Nov shield rule makes it needless.
- It asked the owner about stripping wrecks, already ruled, and missed the intact drive in them.
- It capped rare ore's growth without giving high tiers a rare part worth raiding for.

**First review**
- It never priced the journey: no hull, level, starsilver or hours, so it called 2,200 ore of capacitors early gates acceptable.
- It put the first fold on T3, which the owner rejected.
- It saw guns fall silent at empty and called it fair. At the game's tick it means fights between ships holding everything on don't end.
- It saw that generators win, and I agree with it there. Its rest, I confirm: 8 s output, x15 draws, weights, gun energy, lift first.

**Older docs and data**
- README's 1,149 ore and 26 minutes of gathering, and `machines.json`'s 45 ore a minute and 12 a cell, are stale.
- A T3 thruster (54 ore) is cheaper than a T2 (62).

## 11. Decisions for the owner

1. **Every tiered part x2.5 dearer a tier (table B), with a rare item from T3 up (table C)?** Yes. Cost: nothing before the first warp, 10 to 20% more ore on a big ship.
2. **Field emitter as the gate part, or bring back lattice cores and arrays?** Field emitter. Cost: T4 has no rarer part of its own. Lattice would reverse "they can go, we don't need them".
3. **Is it fine that a generator one tier ahead frees a fighter from watching its charge?** Yes. Cost: cap management is mostly felt between equals. The other way is a refill slower than ten seconds.

Settled without the owner: the loot figures, warp T1's level and parent, how fast plating strips.

Fabricator T1 or T2 for drives needs no new ruling: the owner said T1 on 4 Dec. Either warp coils and field emitters drop to tier 1 recipes, or the docs are put right. Planning should place it.

## 12. What to trust

- **Measured in the game:** nothing by me. The vacuum-moon shares are from logged SystemsTest runs of 11 and 12 Dec; "a moon in orbit" is any moon, and about 95% of the smallest are airless.
- **Read:** bills, weights, powers, levels, dig rules, wreck loot, orbit placement, shield code. My ship totals match `ships.py` (mass and ore) on every stock craft.
- **Calculated:** gathering rates, ship costs, hover, star distances, wreck odds, fights. Capital wrecks' piece counts are a 1-to-3 guess.
- **Assumed:** aiming time, finding time, trip minutes, the x1.5 overhead, hull points, hit rates, pass length, my paper journey ships.
- **Trusted least, in order:** fight lengths (hit rate and hull points are guesses); raid minutes and caches a place, so finds per hour; trip minutes; the freighter share on start worlds, from an assumed mix of worlds; gathering on hard terrain.

## 13. Would need a new mechanic (not proposed)

- A limit that makes a tier strictly necessary, not just cheaper.
- A refill slower in combat than at rest.
- Boost costing charge.
- Emberite in the ground (DESIGN 10 has it on lava worlds, the code on none). It would let the fusion core be T4's rarer part. New content, not a new system.

## Files

`gather.py` (dig), `tools.py` and `radius.py` (door-to-door rates), `stars.py`, `wrecks.py`, `data.py`, `ship.py` (own parser), `figs.py` (my bills), `journey.py`, `sens.py`, `rules.py` (hover and cost rules), `rare_now.py` and `rare_rec.py` (rare ore today and in table C), `starts.py` (ways to a first drive), `loot.py`, `lootshare.py`, `rareparts.py` (finds and prices), `fight.py`, `fry.py` (the shield rule), `spool.py` (jumps against the reserve), `tune.py` and `tune2.py` (superseded by `fry.py`); outputs in `out_*.txt`.
