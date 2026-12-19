# How high and low gravity affect a world's life (18 Dec 2026)

Asked by the owner: does high gravity affect life? Then: "Have a high effort agent think about it". The land half is gravity-and-worlds.md.
**Part two (19 Dec), sections 11 to 17, is about creatures and overrules part one where they differ.** People are settled.
**Read** = seen in code (origin/main 8f3aa345a) or docs. **Worked out** = sums from the code's own formulas and data. **My reading** = judgement. **To be cited** = textbook, from memory. Nothing was built or run. Paths are under shared/Bestiary/ unless given.

## 1. Short answer

1. **Yes, and the body half was ruled on 13 Nov and never built.** Animals and people should be shorter and heavier-built on heavy worlds, taller and lighter on light ones. Nothing in the bestiary reads gravity for a body today. It has an open issue (#536) and no job row.
2. **One thing is unfair today.** Heavy gravity slows the player to 67% at 2.2 g and 45% at 5 g. No creature slows. The share of ground hunters that outrun a sprint goes from about 2% at 1 g to 43% at 2.2 g and 96% at 5 g (worked out), and the jetpack can't lift you clear.
3. **The thin factor from the land study (1.7, 1, 0.77, 0.58) fits life** and can drive all of it: legs, necks, width, leg thickness and speed. The broad factor (1/g) fits only leaping.
4. **Kinds should shift, and dense air doesn't do what people expect.** Big winged fliers are worse off on our heavy worlds despite the thicker air. Gas bags are better off: gravity cancels out for them, and on heavy worlds they can outgrow anything on legs, so they should be bigger (section 11).
5. **Stretching bodies isn't enough** (owner, 19 Dec). Eleven kinds that belong to heavy or light worlds are in section 13.
6. **Light-world life is nearly all sealed creatures on airless moons**, and they skip the step that fits a body to its world. Built the obvious way, the job would leave them out.

## 2. What is ruled

| Ruling | Where |
|---|---|
| "People and animals are shorter and heavier-built on high-gravity worlds and taller and lighter on low-gravity ones. Giants stay giant, and people's height caps never apply to animals" (marked owner, 13 Nov) | DESIGN.md:422; playtest-list.md:394, OPEN, #536 |
| "The people are fine. I think we might have to do more than that for low-grav, high-grav creatures. The floaters would probably have to bigger." | decisions-verbatim.md, owner, 19 Dec |
| High-gravity people are squat-landers, "all short and stocky" | decisions.md:23; decisions-verbatim.md:354, 356 |
| Seats, desks and counters fit the makers' body; no stairs or ladders outside core structures | decisions.md:336. Non-human sizes wait on #536 (living-fittings-list.md:10) |
| No people too tall for a door | DESIGN.md:45; 1.95 m in code |
| Plants squat on heavy worlds, tall on light ones; giants stay giant | F24 row, root-fix-tasks.md:2387. Nothing more needed here |
| Creatures fall under the world's gravity and land by the sleeper's rule | DESIGN.md "Nobody stands on air"; built |
| Heavy gravity slows you on foot | DESIGN.md:1170; built |
| A first attack can always be dodged; big fliers never hover | DESIGN.md:451, 1306 and "Flocks" |

The 13 Nov line is the design doc's record. decisions-verbatim.md starts on 4 Dec, so I found no word-for-word copy. **Not ruled:** creature speed, health, which kinds a world gets, leg counts, leaping, how big floaters are.

## 3. What the code does today (read)

| Fact | Where |
|---|---|
| The world facts given to life hold heat, oxygen, **air thickness** and radiation, but **not gravity** | Core/Conditions.cs:17-92; filled at prototypes/slice/src/Surface/WildlifePatch.cs:165 |
| Climate already reshapes bodies: width, height, legs, neck, tail, leg thickness, health. This is the place for gravity | Core/Fit.cs `Apply`; data/wildlife.json "fit" (frozen: bulk 1.2, limbs 0.82) |
| Rigs pose from the body's numbers with jointed legs, so short thick legs need no new animation | Rigs/LeggedRig.cs `Animate`, `StepLegs` |
| Shot and bump shapes follow the rig's drawn spheres and leg thickness | prototypes/slice/src/Surface/CreatureBodies.cs `Shape` |
| `Stats.Radius`, reach and speed are set **before** the climate fit and never redone | Core/FaunaGenerator.cs `RollStats` |
| A walker's speed is 1.5 x its leg length as rolled; run is 2.5 x that, at most 8.5 m/s, times its behaviour | same |
| **Airless worlds return early, before the fit.** 12% of them keep one legged, sealed creature | Core/Bestiary.cs:69-91; Core/Fit.cs `Harden` |
| Livestock, pets, and cave and place creatures never get a climate fit either | `RollDomestic`; Core/DeepFauna.cs |
| Folk have height, leg, neck, shoulder and build numbers; climate sets build | People/Peoples.cs `Roll`; People/PeopleGenerator.cs `Settle` |
| People run 3.6 m/s and walk 1.3 on every world | People/PeopleGenerator.cs:482-483 |
| A walking adult's weight is (18 + 15 x build) x height squared, and health follows weight | People/Figure.cs `Measure` |
| The world's pull reaches plain falls, cave falls, dead fliers and limp bodies | WildlifePatch.cs:1116; Sim/Locomotion.cs:147, 455; Sim/Crawl.cs:377; Town.Bodies.cs:23 |
| **Fixed pulls:** hops 18; a creature flung by a blow or blast 10.8; ceiling drops 12; spit 9 | Sim/Locomotion.cs:14, 74; Core/DeepData.cs:167; Sim/Spitting.cs:29 |
| Flight reads neither gravity nor air | Sim/Heft.cs, Sim/Flight.cs |
| Rooms already refuse or shrink a creature that doesn't fit | Core/DeepFauna.cs:272 `Fitted` |

**So your reading is right:** nothing makes size or build follow gravity. Two corrections: 12 is for a ceiling **drop** only (a crawler's ordinary fall uses the world's pull), and flung bodies have a fixed pull of their own.

**The player by gravity** (shared/Physics/Core/WalkController.cs:81-101, 246-279; GravityTest checks it):

| | 0.2 g | 1 g | 2.2 g | 5 g |
|---|---|---|---|---|
| Walk / sprint, m/s | 2.5 / 3.5 | 5.5 / 7.9 | 3.7 / 5.3 | 2.5 / 3.5 |
| Hop height, m | 5.9 | 1.2 | 0.53 | 0.24 |
| Jetpack's push against the pull, m/s2 | 18 - 2 | 18 - 9.8 | 18 - 21.6: no lift | 18 - 49: no lift |
| Drop that starts to hurt, m | 61 | 12 | 5.6 | 2.5 |

## 4. What drives it

Sources are numbered; the list is in section 10. Our sea-level air, middle of each range: 0.55, 1, 1.4, 2.0.

| Fact | Sum at 0.2 / 1 / 2.2 / 5 g | What follows |
|---|---|---|
| **Weight outgrows strength.** Weight goes as length cubed times g, bone area as length squared. At one shape the largest body goes as 1/g in length, 1/g cubed in mass. Earth's limit from bone is about 140 t [1] | Largest land animal: no useful limit / 140 / 13 / 1.1 t (worked out) | An 8 m colossus is about 51 t by our own weight sum. It can't stand at 2.2 g. **The ruling keeps it anyway**, rightly: it is the best sight in the game |
| **Thicker legs.** Same stress needs leg width up with the root of weight | x0.45 / 1 / 1.48 / 2.24 | Thick legs are the truest sign of a heavy world |
| **Bodies do respond.** Rats kept at 2.76 g for life were smaller (19 to 29% lighter, thigh bone 7 to 9% shorter) with as much muscle [2] | | Short and muscular is real even in one lifetime; generations would go further |
| **Blood to the head.** About 77 mmHg for each metre of rise at 1 g; a giraffe's heart runs at 200 to 250 for about 2 m of neck [3] | The same heart lifts blood 10 / 2 / 0.9 / 0.4 m | Short necks. At 5 g even our longneck's would need to hang low |
| **Leaping.** Same work for each kilo, so height and distance go as 1/g, whatever the size (spring-legged jumpers; muscle jumpers lose some when small [4]) | x5 / 1 / 0.45 / 0.2 | Leapers are poor on heavy worlds |
| **Walking.** Change from walk to run comes at the same v squared / (g x leg) [5] | Same stride speed x0.45 / 1 / 1.5 / 2.2 | Light worlds are slow to walk. Heavy worlds do **not** slow a walk by this rule; tiredness does |
| **Running flat out** is limited by how hard legs can push against weight [6] | falls as g rises | Heavy worlds slow a sprint, natives too, but less |
| **People's limit:** about 4 g, with hard training [7] | | Our 5 g worlds are past it. One more reason squat-landers there must look built for it |
| **Falls.** A small body is braked by air and lands softly; a big one isn't [8]. Top falling speed goes as the root of g / air | x0.6 / 1 / 1.25 / 1.6 | True, but see "drop" below |
| **Wings.** Slowest flying speed: root of g / air. Power: g^1.5 / root of air [9] | Speed x0.6 / 1 / 1.25 / 1.6. Power x0.1 / 1 / 2.8 / 7.9. Largest flier, length: about x4 / 1 / 0.5 / 0.25 (worked out) | If 2 m is the most at 1 g, then 1 m at 2.2 g and 0.5 m at 5 g |
| **Gas bags.** Lift and weight both carry g, so it cancels. Lift goes as air thickness (to be cited) | Bag width for the same animal, with skin and body built for the weight: x1.3 / 1 / 0.95 / 0.95 (corrected 19 Dec, section 11) | Thick air carries more animal; small bags pay nowhere |
| **Swimming.** Water holds the body up at any g (to be cited) | none | Sea life stays as it is, large included |
| **Small things.** Fruit flies bred for ten generations under hypergravity and recovered from a day at 13 g [10] | none | Swarms and bugs stay as they are |

**Common beliefs that are wrong**
- *"Thick air makes flying easy on heavy worlds."* Ours gain 2.2 and 5 times the pull for only 1.4 and 2 times the air. Titan is easy because it has thick air **and** a seventh of our gravity.
- *"Gas bags would be dragged down."* Gravity cancels for the lift. It still makes skin and body heavier, which rules out small bags and favours big ones (section 11).
- *"Everything must be small."* One to two and a half metres is well inside the limit at 2.2 g. Wide and low beats small.
- *"Low gravity makes animals fast."* Less grip and longer air time make them slow on foot and good at leaps.

**Evolved there, or brought there**

| Who | Changes? |
|---|---|
| Wild animals, cave and place creatures, sealed moon creatures | Yes |
| Hollow, mutants, worm-taken beasts, block-breakers | Yes, through the body they started as |
| Livestock, pets, working beasts | Yes: bred there for centuries, and the ruling says animals. My reading |
| A world's own people, and Husks made from them | Yes |
| Outsiders in a town (3 to 12%; 25 to 45% at crossroads) | **No.** alien-peoples.md 5 already says visitors keep their own body. It is also how a player sees that squat-landers are squat |
| Vharn | No: the code already says their bodies keep their own world's climate (Peoples.cs `RollVharn`) |
| Machines | Not their bodies. Their speed, yes, if the owner picks that |
| The sleeper | No |

## 5. The one table

It sits beside `PlanetSpec.Gravities`; the two base rows are the land study's. t = the thin factor.

| Number | Rule | 0.2 g | 1 g | 2.2 g | 5 g |
|---|---|---|---|---|---|
| **Thin, t** | g to the -1/3 | 1.7 | 1 | 0.77 | 0.58 |
| **Broad** | 1/g, held | 2.5 | 1 | 0.45 | 0.35 |
| Animal legs, neck | x t, held at 1.3 so nothing turns spindly | 1.3 | 1 | 0.77 | 0.58 |
| Animal width | / root of t | 0.88 | 1 | 1.14 | 1.31 |
| Animal leg thickness | / t^1.5, held at 1.8 | 0.67 | 1 | 1.48 | 1.8 |
| Giants: leg thickness only | half the change | 1 | 1 | 1.25 | 1.4 |
| People's height | x root of t, never under 0.8 | see 6.2 | 1 | 0.88 | 0.8 |
| People's build (0 to 1) | added | -0.2 | 0 | +0.18 | +0.3 |
| *Speed, not ruled* | x smaller of t and 1/t | 0.58 | 1 | 0.77 | 0.58 |

The full thin factor doesn't fit people: at 5 g it gives adults under a metre, and under 1.25 m an adult reads as a child (alien-peoples.md 4). Its root does.

A middling walker, 1.65 m long (worked out):

| | 0.2 g | 1 g | 2.2 g | 5 g |
|---|---|---|---|---|
| Back height, m | 2.1 | 1.8 | 1.6 | 1.35 |
| Width against leg length | 0.45 | 0.66 | 0.98 | 1.5 |

## 6. Effects one by one

### 6.1 Animals' bodies (ruled). **USE.** Cost S to M
- **What:** legs, neck, width and leg thickness from the table, after the climate fit, then held by the existing proportion limits (`FaunaQuality.Clamp`). Body length, head, tail and height of trunk stay, so fights, rooms and drops keep their scale. Radius and reach are worked out again from the new width.
- **Seen:** low, broad, thick-legged animals on heavy worlds; leggy, narrow ones on light. Clear from a distance: width against legs more than doubles between 1 and 5 g.
- **Must not miss:** sealed moon creatures (the early return), livestock and pets, cave and place creatures.
- **Risks:** climate and gravity stack (frozen, 5 g: legs x0.48), so the limits must run last. Wider bodies need more turning room, and `Fitted` then puts a smaller one in some rooms. Frame cost: none.

### 6.2 People (ruled; settled by the owner, 19 Dec). **USE.** Cost S to M
- **Heavy:** mean adult height 1.70 m becomes **1.5 m at 2.2 g and 1.36 m at 5 g**, adults never under 1.25 m. Shoulders x1.15 and x1.25, legs x0.95 and x0.9, neck x0.8 and x0.6, heads a little larger for their height so they read as adults.
- **Light: "taller" nearly can't happen.** The 1.95 m door limit, crown and all, leaves about 2% of growth, because the tallest human already stands just under it. So tall has to come from proportion: longer legs and arms (x1.08), longer neck (x1.3), narrow shoulders (x0.88), slim build.
- **A trap:** weight goes as height squared, so a squat-lander would come out **lighter and weaker than anyone else**: about 48 health against 56 at 2.2 g, and 42 at 5 g. Divide their weight by t (about 78 and 92 kg; health 62 and 73).
- **Seen:** a squat-lander town beside its few tall outsiders. Clothes, grip and the sitting pose follow the figure's numbers (read); the seats themselves follow in T7.40, and feet may hang meanwhile (decisions.md:272).
- **Risks:** a short body's eyes, aim and held weapon sit lower; the grip and seated tests cover only 1 g bodies today. Husks made from squat-landers can seize only prey up to 0.15 m over their own height (Seizing.cs:39).

### 6.3 Speed (not ruled). **USE, first choice for the owner.** Cost S
- **What:** run speed of everything on foot x0.58, 1, 0.77, 0.58; walking speed too for animals, whose legs changed. Swimmers, fliers and swarms are untouched.
- **Why less than the player's slowing:** natives are built for it, so heavy worlds stay more dangerous. Matching the player exactly (0.67, 0.45) would make a heavy world no more dangerous than home.

| Ground hunters that outrun a sprint (worked out) | 0.2 g | 1 g | 2.2 g | 5 g |
|---|---|---|---|---|
| Today | 96% | 2% | 43% | 96% |
| With t | 33% | 2% | 16% | 33% |
| Same as the player | 2% | 2% | 2% | 2% |

- **Dodging holds:** a hunter commits halfway through its tell, then lunges, about half a second in all. Walking covers 2.7, 1.9 and 1.2 m in that time at 1, 2.2 and 5 g, and you need about 1 m. Tight at 5 g, so leave the tells alone and check it in play.
- **Risk:** the factor is fixed when the body is made, so a raider indoors at a core's 1 g would still be slow.

### 6.4 Which kinds a world gets (not ruled). **USE, second choice.** Cost S
Forms keep their data weight times a gravity factor:

| | 0.2 g | 1 g | 2.2 g | 5 g |
|---|---|---|---|---|
| Big winged (glider, mothwing) | x2 | 1 | x0.4 | never |
| Small hoverers, swarms, crawlers, giants | 1 | 1 | 1 | 1 |
| Gas bags (by air) | x0.5 | 1 | x1.6 | x2.5 |
| Leapers | x2 | 1 | x0.5 | x0.25 |
| Stilt legs (longneck, tripod, titanstilt) | x1.5 | 1 | x0.5 | x0.2 |
| Legs, where a form allows a range | low end | as now | high end | high end |

- **Seen:** share of worlds with big winged animals 65%, 37%, 0% at 1, 2.2, 5 g; with gas bags 29%, 48%, 68% (worked out, climate left out). A 5 g sky is drifting bags and darting mites, the ground broad six-legged beasts. Giants stay near 62 to 66%.
- **Cost:** today forms can only be allowed or banned (`FaunaGenerator.Allow`), so it needs a weight beside it. Animals on existing heavy worlds change, and the met-species record could then name a different animal. 1 g worlds don't change.
- **Against:** there are only 20 surface forms, and F12 is widening them. Alone it narrows heavy worlds; section 13's new kinds and section 12's mixing are the cure.

### 6.5 Leaps, flung bodies, ceiling drops (not ruled). **USE, low.** Cost S
- **What:** hops take the world's pull x 18/9.8, with height and distance x the broad factor. Flung bodies take the world's pull. Ceiling drops take it too, inside today's 0.3 to 0.9 s limits, so a drop at 5 g is never quicker than it can be now.
- **Seen:** short quick hops on heavy worlds (air time 0.27 and 0.16 s against 0.6). On moons, a beast thrown by a blast sails as the player does, where today it drops as if on Earth.
- **Risk:** leapers cover little ground at 5 g; 6.4 makes them rare there.

### 6.6 Health of heavy-built animals (not ruled). **USE with 6.1 if the owner likes it.** Cost S
Health follows width: x0.88, 1, 1.14, 1.31. Climate does the same today. Against: 31% more shots at 5 g on top of a slowed player.

### 6.7 Plants. Nothing new
Height is in F24; stilt roots on light worlds are built.

### 6.8 Dropped

| Effect | Why |
|---|---|
| Animals shorter in length on heavy worlds | Not ruled, not needed under 2.5 m, and everything in a fight is keyed to length |
| Fewer or smaller giants | Biology says none on land at 5 g; the ruling says they stay. Part two puts new ones in the shallows and the sky |
| Fall damage by body size | True, but creatures rarely fall, and only when the ground is dug away |
| Fliers' speed and turns | About 25% at 2.2 g; nobody would notice, and swoops are tuned for dodging |
| Burrowing, swimmers, insects | Little or no real effect. Land animals *using* water to escape weight is another matter: section 13, idea 4 |
| Resting more, smaller herds, calmer tempers | Plausible, but unseen as numbers. Part two makes it visible: animals that lie flat, herds that lock |
| Spit range | It would fall to 3 m at 5 g; costs a tuned attack for nothing |
| No ceiling clingers at 5 g | Likely true over a metre long, but places need their ambushers |
| Longer tells on heavy worlds | Not needed if 6.3 goes in |

## 7. Clashes checked

- **Hitboxes:** drawn shapes follow. Only `Stats.Radius` and reach lag, a fault climate already causes.
- **Doors and dens:** shorter bodies fit better; wider ones are handled by the turning-room rule. People stay under 1.95 m.
- **Riding:** I found no riding code. Mounts are in F12.
- **Existing worlds:** animals are rolled again from the seed, so bodies on existing heavy worlds change shape but keep their ids.
- **Tests:** the bestiary's own use 1 g and should stand. Slice tests that need a given animal on a 32 or 64 km world may meet a different one if 6.4 goes in.

## 8. Ranking (part one; new kinds are ranked in section 13)

| Rank | Effect | Ruled? | Gain | Cost |
|---|---|---|---|---|
| 1 | Animals' bodies | Yes | High: about 7 in 10 worlds with air | S to M |
| 2 | Squat-landers and light-world people | Yes | High; unblocks fittings (T7.40) | S to M |
| 3 | Creatures slow too | No | High: fairness, mostly at 2.2 g | S |
| 4 | Kinds by gravity and air | No | Medium to high | S |
| 5 | Outsiders keep their own build | Planned in alien-peoples.md | Medium | S |
| 6 | Leaps and flung bodies | No | Low to medium | S |
| 7 | Health with width | No | Low | S |

## 9. Job row (the ruled part; now in root-fix-tasks.md, whose copy wins; additions in section 16)

**Bodies follow gravity** [#536](https://github.com/pipspcrepair-ops/GalHack/issues/536) (S to M; owner, 13 Nov, DESIGN.md 4; before T7.40's fittings for other folk)
- **Reads:** research/gravity-and-life.md 5 to 7; alien-peoples.md 4 and 5; `PlanetSpec.GravityScale`.
- **Makes:** gravity joins `WorldConditions`, from the world's own record. One step after the climate fit reshapes every animal: wild, sealed (airless worlds return before the fit), kept, and those of caves and places. Proportion limits run last; radius and reach are redone. Folk take height, build and frame from it.
- **Numbers** (0.2, 1, 2.2, 5 g): animal legs and neck x1.3, 1, 0.77, 0.58; width x0.88, 1, 1.14, 1.31; leg thickness x0.67, 1, 1.48, 1.8. Giants keep their size; legs thicken x1.25 and 1.4. Adults average 1.5 m at 2.2 g and 1.36 m at 5 g, never under 1.25 m, weight divided by the thin factor; on light worlds long-limbed and slim under the 1.95 m cap.
- **Leaves out:** outsiders, Vharn, machines, the sleeper, body length, speed, health, kinds, leaps, plants (F24).
- **Proof:** 20 fresh seeds, each rolled at all four gravities: walkers' width over leg length at least 1.3 times 1 g's at 2.2 g and 1.8 times at 5 g, under 0.8 at 0.2 g; giants' length and height unchanged; adults' height within 5% of the numbers; 1 g identical to before. Ignoring gravity fails it. One fresh real 32 km world and one airless 8 km world show it in play, with sheets side by side.

**Beyond the ruling, only if the owner says yes:** speed (6.3), kinds (6.4), leaps and flung bodies (6.5), health (6.6).

## 10. Owner choices, doubts, sources

1. **Should creatures and people slow down on heavy worlds too?** You slow to two thirds at 2.2 g and they don't slow at all. Pick: yes, but less than you (77% and 58%).
2. **Should gravity and air change which animals a world gets?** More gas bags, fewer big fliers, leapers and stilt-legged beasts on heavy worlds. Pick: yes, ideally with F12's new kinds.
3. **How short are squat-landers?** Settled, 19 Dec: "The people are fine" (about 1.5 m at 2.2 g, 1.36 m at 5 g).

**Least sure of**
1. The outrun and kinds shares: my own re-creation of the rolls from the data, not the game; climate bans left out, hunters taken at their rolled speed.
2. Whether legs at 0.58 look strong or comic. Look at sheets before settling 5 g.
3. Dodging at 5 g: sums only.
4. Whether the light end is ever noticed: only 0.4% of planets with air are 0.2 g, and 12% of airless worlds have one creature.
5. The largest-flier figures rest on simple power scaling.

**Sources**
1. Hokkanen 1985, "The Size of the Largest Land Animal", miketaylor.org.uk/dino/hokkanen (figure from a search summary; the gravity scaling is mine)
2. Rats at 2.76 g: link.springer.com/doi/10.1007/BF00315084 and BF00519970 (search summaries; which study gave which figure not checked)
3. Giraffes: Seymour and Snelling, repository.up.ac.za; Mitchell and Skinner, in J. Exp. Biol. 209:2515
4. Jump scaling: pmc.ncbi.nlm.nih.gov/articles/PMC6907395 and PMC3731318 (the 1/g step is mine)
5. Kram, Domingo and Ferris 1997, pubmed 9076966
6. Weyand and others 2000, pubmed 11053354 (says nothing on gravity; that step is mine)
7. Poljak, Klindzic and Kruljac 2018, arxiv.org/abs/1808.07417 (abstract read)
8. Haldane, "On Being the Right Size", 1926
9. Pennycuick's 7/6 power law, pmc.ncbi.nlm.nih.gov/articles/PMC3730693; Titan: smithsonianmag.com/air-space-magazine/titan-air-29502
10. Fruit flies at 4 to 13 g, UC Riverside 2026: cnas.ucr.edu/media/2026/05/01

---

# Part two: creatures that belong there (19 Dec 2026)

The owner, 19 Dec: "The people are fine. I think we might have to do more than that for low-grav, high-grav creatures. The floaters would probably have to bigger. The agent needs to think more broadly and creatively". **Ruled:** people are settled; creatures need more than stretching; floaters probably bigger. **Everything else here is proposal.** Main changes since part one: the gas-bag sums were wrong and are redone, and the question is now how an animal *lives* with the weight, not how its legs look.

## 11. Floaters: the owner is right

**What part one got wrong.** It kept the same small body and the same thin skin and let the bag shrink in thick air. Build the body and skin for the weight and that saving is gone. It also never asked what *else* could be big on a heavy world.

Assumed: hydrogen, 1.1 kg of lift for each cubic metre at our sea-level air; living skin 0.3 kg a square metre, a quarter thicker for each extra g; skin that safely carries 5 MPa; a body 15% heavier for each extra g. The lift is textbook; the skin and body figures are my guesses.

| Worked out | 0.2 g | 1 g | 2.2 g | 5 g |
|---|---|---|---|---|
| Bag for the same small animal (60 kg at 1 g), across | 7.0 m | 5.4 m | 5.1 m | 5.2 m |
| Smallest bag that keeps half its lift for the animal | 6 m | 3.4 m | 3.2 m | 3.6 m |
| Size that spends least on skin | 85 m | 28 m | 18 m | 13 m |
| Biggest before its own skin takes half the lift | over 600 m | 240 m | 107 m | 45 m |
| Animal a 10 m / 20 m bag holds up, tonnes | 0.2 / 2.1 | 0.5 / 4.0 | 0.6 / 5.4 | 0.8 / 6.6 |
| Heaviest animal that can walk, tonnes (section 4) | no limit | 140 | 13 | 1.1 |

1. **Small bags don't pay anywhere.** Skin eats them. Ours are 1 to 3.5 m across; nearly all sit under the smallest size that works.
2. **On a heavy world the sky holds more than the ground.** Floating doesn't care about gravity; legs do. A bag about **27 m across at 2.2 g, or 11 m at 5 g**, holds more animal than the heaviest thing that could walk there. This is the firmest result: doubling or halving the skin's weight and strength moves it only to 26 to 30 m and 10 to 13 m.
3. **The sky is empty.** Big winged animals are rare at 2.2 g and gone at 5 g (section 4).
4. **At 5 g one bag has a ceiling, so the biggest are rafts.** Many middling bags sharing the load escape it.

**Doubt:** physics *allows* great floaters and shows why they'd win. It doesn't force a size; 5 m ones work too. So keep both.

**Sizes to build**

| | 1 g | 2.2 g | 5 g |
|---|---|---|---|
| Ordinary floater, across | 2 to 5 m (today's x1.5) | 3 to 6 m | 3 to 6 m |
| **Great floater** | none | **one to three bags, 18 to 26 m across** | **a raft of 5 to 9 bags, 25 to 40 m across** |
| Belly above the ground | 6 to 11 m, as now | 25 to 45 m | 25 to 45 m |
| Trailing lines | as now | 15 to 25 m | 15 to 25 m |

- **Seen:** giants are drawn to about 550 m (read: Detail.cs, CreatureView.cs). There a 20 m bag spans about 2 degrees, four full moons across. Nearer, its shadow slides over you first. Kilometres off, on the true skyline, needs a cheap far picture: a later step.
- **Eats:** sunlight through the bag's top, and whatever its lines comb from the ground. It sinks, combs a strip, drops dung, drifts on. Grazed strips and droppings are its tracks.
- **Lives on it:** a crown of plants along the top (parts exist: fronds, crystals, spines), a cloud of small hoverers, and scavengers walking in its shade for what falls.
- **Hunts it:** nothing winged and large. Small darting packs at the bags, and long-arms (idea 5) that catch a feeding line and lie down as an anchor. First version: no hunter.
- **Left alone:** harmless. Walking under it is safe except among the lines.
- **Shot:** gas sits at the air's own pressure, so a hole **leaks, never bursts**. A lost bag tilts it and it sinks some metres; when the last goes it settles over about ten seconds, so you can walk clear (about 37 m at 2.2 g). The body lies like a collapsed tent: much meat, and scavengers come.
- **Fights back:** floaters carry **ballast stones**. Shot, it drops some and rises. From 30 m a stone falls in 1.7 s at 2.2 g and 1.1 s at 5 g, time for 6 m and 2.8 m of walking; you need about 1 m. The stones' spots must show. The weight does the work.
- **Fire:** hydrogen burns, and a 20 m bag would be a huge fire overhead. Leave it out of the first version.
- **Cost: M to L.** Bag, skin and lines scale from data (GasBagRig). New: bag layouts past three, longer lines in more pieces, a height set by size (fixed at 6 to 11 m today in Brain.cs and WildSim.cs, about 1.4 m at rest in Rests.cs), home range past 60 m (Locomotion.Drift), a weight that isn't flesh all through (Heft), slow settling, ballast, keeping clear of towns and tall buildings.

## 12. Two worlds at the same gravity shouldn't match

**Each heavy world leans on two of four answers to the weight, rolled from its seed:** *float* (sky), *lie low* (flat, many-legged), *take to water* (shallows), *stay put and reach* (long arms). Kinds with a world's answers come up about three times as often; the other two at half. A world without lakes can't roll water. That gives six mixes: drifting rafts over flatback herds on one world, wallowing giants and long-arms on the next. Cost S once kinds carry weights (6.4). Light worlds do the same with *height, leaps, sunlight*.

Across all heavy kinds, from data:

| | Heavy | Light |
|---|---|---|
| Senses | heads carried low, see a short way, feel footsteps far | high eyes, see very far; no sound at all on airless moons |
| Defence | drop flat, plate up | leap away, or be too tall to reach |
| Hunting | wait and reach, or fall on you | long leaps; nobody turns in the air |
| Herds | packed shoulder to shoulder | strung out over hundreds of metres |
| Young | walk under the parent | ride on it, or bound at its heels |
| Tracks | deep beaten lines: climbing costs, so all use the one easy way | prints many metres apart |

## 13. The eleven worth having, ranked

Every first attack keeps today's tell and can be sidestepped at a walk. No heavy kind needs a hop or jetpack to beat.

1. **Great floaters** (2.2 and 5 g). *M to L.* Section 11. The best sight a heavy world can offer, and the owner's own point.
2. **Moon striders** (0.2 g). *S to M.* Sealed walkers 15 to 24 m tall on thread-thin legs, crossing craters in near silence, one step every several seconds. From 100 m, a walking pylon; up close, only feet and a shadow. Harmless; attacked, it stamps slowly. You can jetpack onto its back only once standing on a creature works (research/mega-fauna.md 6: it stands still while you are on it). Today's titanstilt at two to three times the size (LeggedRig, data), with the sealed hide.
3. **Flatbacks** (heavy). *M.* A slab the size of a car, waist high, on six or eight legs set wide, grazing with a head that never lifts. From 100 m a herd is moving paving. Frightened, each drops flat and only plate shows, edges locked with its neighbours. Shoot it while it walks, or go round: it is slower than your walk. Stand too close and it heaves up one edge, then slams. Legged rig, new low form, new "drop flat" action.
4. **Shallows giants** (2.2 g, lakes and slow rivers). *M.* Too heavy for land, so it lives where water carries it: a 10 m back like an island, a head that rises to look at you. It stands and wades, never dives. Beaten paths lead out to its night grazing. It surges at boats and waders; stay off the shallows. Legged giant, new home rule and wading depth. This is also the honest reason heavy worlds still have giants.
5. **Long-arms** (heavy). *M.* A hunter that can't afford to chase. It squats like a boulder with two 5 to 6 m arms laid along the ground. The arms draw back, then sweep or snatch. Step out of the arc, or shoot from past its reach. New long jointed limb on the legged body. It also softens the "everything outruns me" fault (6.3).
6. **Long leapers** (0.2 g). *S to M.* Small packs that cross 35 to 60 m in a leap, three to eight seconds in the air. Once up they can't steer: shoot them as they come, or leave the spot where the shadow is growing. Leaper rig with the world's own pull (6.5), and leapers allowed on moons.
7. **Garden shells** (airless moons). *M.* Slow animals carrying a clear dome with their own plants and air inside, a green glow crossing grey ground. Crack the dome and the air puffs out as frost; the garden browns and the animal dies. Harmless. Legged rig, one new back part.
8. **Skimmers** (2.2 g, flats and water). *S to M.* Fliers with short broad wings that never leave the first two metres, riding the cushion of air under them. They come straight and fast at waist height; step aside. They fill the gap left by big winged kinds. Winged rig, new low cruise.
9. **Carpets** (heavy). *M.* A living mat 3 to 6 m across and ankle deep, creeping on hundreds of small feet, leaving a bare track. From 100 m, a patch of odd ground. The edges ripple, then fold over whatever stands on them: step off. Chain rig with wide flat segments; a true sheet would be a new rig, L.
10. **Sun herds** (airless moons). *M.* Grazers of light. All turn their back plates the same way through the day, close up like stones in the killing cold, and open in a wave at dawn. Legged rig, sail or plates (exist), new facing rule.
11. **Heat-comers** (airless moons). *M.* Your ship or base is the warmest thing for miles. At night small sealed crawlers gather on its warm side and scatter from your lamp. Harmless, and unsettling. Crawler rig, a rule for what counts as warm. Cap the count.

**Together:** floaters comb, scavengers follow the shade, long-arms wait on the beaten lines. On a moon, garden shells and sun herds make the food and long leapers hunt them.

**Overlaps.** F12's clinging ambushers and tentacled horrors are place creatures; long-arms are not. Heat-comers are cousins of the planned hull leeches (DESIGN.md:459). Great floaters and leapers give world-layers' `light_floaters` and `giants` a reader; beaten lines, `herd_giants`. Living boulders and `slowstones` are why there is no rock animal here.

## 14. Dropped, one line each

**Heavy**
- Wheels and rollers: living boulders tumble already, and a ball animal looks silly.
- Cliff droppers: heavy land has little to fall from; caves have ceiling drops.
- Pit-makers: F24's swallowing plants do it.
- Sand-swimmers, burrowers: planned in F12; gravity adds nothing you'd see.
- Colonies linked into bridges: L, seen once. Kept only as flatbacks locking.
- Water-filled cushion bodies on tube feet: folded into carpets.
- Great mounds and spires, low on heavy worlds and tall on light: a good landmark, but DESIGN.md:446 says "nothing builds nest structures". Written about underground and indoors; the owner's call if he wants it outside.
- Skull-crushing club tails, long armoured crawlers: parts and forms exist.

**Light**
- Sail and kite bodies, ballooners, gliders 8 m across: need air, and only 0.4% of worlds with air are 0.2 g. Let the size rule stretch today's gliders there, no new kind.
- Web and thread walkers: planned (arachnids, `web_liners`); tell F12 that threads span five times as far at 0.2 g.
- Vapour-jet hunters that steer mid-leap: breaks the fairness of idea 6.
- Rock and ice eaters: crystal-backs and living boulders cover the look.
- Tall coral-like colonies: that is a plant (F24).
- Wall-swingers, giant lace-bodied crawlers: today's crawlers read the same.

## 15. Reach: where a player would meet them

- **2.2 g:** about two thirds of worlds with air. Six of the eleven are made for it. This is where effort pays.
- **5 g:** 9%. The same kinds, with rafts for floaters and without skimmers (wings fail there).
- **0.2 g with air:** 0.4%. Build nothing only for it.
- **Airless moons:** where light-gravity life is really met. Most 0.2 g worlds have no air (95%), and the early path sends every player to a moon (decisions.md:14). Today 12% keep one sealed, earth-shaped walker.

**Should moons have more? For:** every player goes early; light gravity is otherwise never seen alive; four moons in, the chance of having met any life is 40% at 12% and 59% at 20%. **Against:** DESIGN.md:692 rules them barren moonscapes, and emptiness is what makes a moon feel like one; vacuum fauna for caves and places was put at "later" (25 Nov). **My pick:** most stay dead, one in five is alive, and a live one has two or three kinds that belong together instead of one stray. Moons with heat of their own may be likelier.

## 16. Rows

**Add to "Bodies follow gravity"** (S): *Ordinary floaters' bags are x1.5 today's width on every world, at least 2 m across at 1 g and 3 m on heavier ones; they cruise higher by the same growth. Proof adds: no bag is narrower at 2.2 or 5 g than at 1 g for the same seed.* Only the direction is the owner's.

**Add to F12** (for the owner's yes): flatbacks, shallows giants, long-arms, skimmers, carpets; a gravity weight on every form (6.4); each heavy world's two answers (section 12). Proof adds: of 20 fresh 2.2 g worlds at least 15 hold two or more of these kinds, no two answers fill more than a third of them, and the same seeds at 1 g hold none.

**Its own job: Great floaters** (M to L, my estimate; after "Bodies follow gravity")
- **Reads:** section 11; GasBagRig, Brain.cs, Rests.cs, Locomotion.Drift, Heft, Detail.
- **Makes:** a giant floater form for worlds over 1 g with air: one to three bags at 2.2 g, rafts of five to nine at 5 g. It drifts on the wind, sinks to comb the ground, keeps clear of towns and buildings, carries plants and hoverers. Bags leak one by one; the last lets it settle slowly into a carcass. Shot, it drops ballast stones under the world's own pull, each spot shown before it lands.
- **Numbers:** 18 to 26 m across at 2.2 g, 25 to 40 m at 5 g; belly 25 to 45 m up, lines 15 to 25 m; one to three about you, on about half of heavy worlds; drawn to 550 m; settles at about 3 m/s.
- **Leaves out:** fire, hunters of floaters, riding, landing on one, far pictures past 550 m, 1 g worlds.
- **Proof:** 20 fresh seeds rolled at all four gravities: none at 1 g or 0.2 g, about half at 2.2 and 5 g, sizes in range and 5 g's of five or more bags. In play on a fresh 32 km world: seen and drawn at 500 m; hit from below, a sleeper who walks aside is not touched by stone or body; frame time with three in view within the creature budget. Ignoring gravity fails the first line.

**Its own job: Moon life** (M, only if the owner picks more; takes the surface part of F2's "Vacuum fauna", caves stay there)
- **Reads:** sections 13 and 15; Bestiary.FitToWorld, Fit.Harden; DESIGN.md:692.
- **Makes:** sealed forms of their own for airless worlds in place of one hardened walker: striders, long leapers, garden shells first; sun herds and heat-comers second.
- **Numbers:** one airless world in five alive, two or three kinds each; striders and long leapers only at 0.2 g, the rest on airless worlds of any gravity; striders 15 to 24 m; leaps 35 to 60 m at 0.2 g.
- **Leaves out:** caves and places, space creatures, worlds with air, sounds through vacuum.
- **Proof:** 200 fresh airless seeds: 13 to 27% alive, each with two or three kinds, none winged, floating or swarming, striders and long leapers only at 0.2 g. One leaper's jump measured at 0.2 and 1 g differs about fivefold. A sleeper who sees the shadow and walks away is never landed on.

## 17. Owner choices, doubts, sources

1. **How big should the great floaters be?** Pick: 18 to 26 m across at 2.2 g, rafts of 25 to 40 m at 5 g, with ordinary 3 to 6 m ones beside them.
2. **Should more moons have life?** Pick: one in five instead of one in eight, two or three kinds each, the rest dead.
3. **Which new kinds first?** Pick: great floaters, flatbacks, long-arms, then moon striders.

**Least sure of**
1. Skin and body weights in section 11 are guesses. Where sky beats ground hardly moves with them; "biggest" and "smallest" do, by about double.
2. Whether slow giants drifting at 25 to 45 m sit well with towns, ruins and ships in flight. I found nothing that moves a floater round a building.
3. Frame cost: long lines in many pieces, big see-through bags filling the view. Not measured.
4. Whether carpets and flatbacks look like animals or furniture. See greyed forms first.
5. Skimmers low over rough ground may hit it; they may need flats only.

**Sources**
11. Sagan and Salpeter 1976 proposed floaters, sinkers and hunters in Jupiter's air: ntrs.nasa.gov/citations/19770038871 (abstract); kilometre sizes are from a retelling, centauri-dreams.org/2009/02/25
12. Portuguese man-of-war: a gas float about 30 cm long with lines of 10 m and more, pushed by the wind: en.wikipedia.org/wiki/Portuguese_man_o%27_war; floridamuseum.ufl.edu
13. Hippos walk on the bottom because water carries them, and their paths cut channels: math.wcupa.edu, 2009JM Hippo.pdf; pubmed 37095627 (search summaries)
14. Largest fliers were near their limit and leaned on wind: pmc.ncbi.nlm.nih.gov/articles/PMC2981443; nbcnews.com/news/amp/wbna19569768
15. Life on rock chemistry and radiation, without sun: en.wikipedia.org/wiki/Desulforudis_audaxviator (microbes only; animals on it are invention)
To be cited: hydrogen's lift, skin strength, the air cushion under low wings.
