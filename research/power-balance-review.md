# Power balance: independent review (16 Dec 2026)

*Superseded 16 Dec by power-balance-review-2.md, whose figures the owner adopted. Kept for its method and checks.*

This is a review and changes nothing. It tests root-fix-tasks.md T4.11, "Generators refill the bank gradually", against a small Python model. **The model is not the game and nothing here has been measured in play.** "Read" means taken from the code, data or docs; "worked out" means calculated or simulated from them; "judged" is my opinion.

## Verdict

- **Today the gauge means nothing.** It reads 100% in nearly every stretch of every simulated journey, for every kind of player, because the bank can't give power out faster than a generator fills it.
- **T4.11 has the right idea.** Weaker generators, a faster bank, a jump's whole charge stored and the shield cooldown gone are all needed, and I keep them.
- **Its figures put the weight in the wrong places.** Jumps stay nearly free: the starter Skiff's bank already holds a warp T1's charge. Flight and big shields cost too much: a big ship's bank is empty 12 to 19 s into a fight, and a stock Barge's generator can't hold its weight at 1 g. The best build is simply a bigger generator, for half the ore.
- **The most useful change is a rule, not a figure: the power that holds a ship up is paid before anything else shares the bank.** Without it, a ship hovering on an empty bank while its shield rebuilds falls. With it, no ship whose generators cover its hover fell in any fight, and my figures held up to every 25% change I tried except the shield's.
- **One weakness no figure fixes.** With a ten-second refill, weight spent on generators beats the same weight in capacitors in any fight longer than about ten seconds. I can make that build dearer, but not worse. It is decision 4 below.

## Recommended figures

T1 / T2 / T3 / T4 unless said. "Proposal" is T4.11 as it stood on 16 Dec.

| What | Now | Proposal | Recommended | Why |
|---|---|---|---|---|
| Capacitor charge, MJ | 30 / 169 / 563 / 1,465 | same | **same** | The other figures can fit round it |
| Generator output, MW | 5.6 / 42 / 157.5 / 437.5 | 3 / 22.5 / 84.4 / 234 | **as the proposal** | Fills its own tier's capacitor in 10 / 7.5 / 6.7 / 6.3 s: the owner's "ten seconds" |
| Seconds a full capacitor takes to give its charge | 60 | 3 | **8** | This is the gate. A capacitor then decides how much can run at once: 3.75 / 21 / 70 / 183 MW. At 3 s a tiny bank passes every check with 3 s of charge in it |
| Core: charge, output | 1.8 MJ, 0.03 MW | same | **1.8 MJ, 0.0075 MW** | Runs about 15 lights, never gravity or flight |
| Capacitor weight, t | 1 / 4.05 / 9.7 / 18.2 | 4.7 / 19.1 / 45.9 / 86 | **3 / 12.2 / 29.2 / 54.6** | Three times today's. Jumps now need far bigger banks; at the proposal's weights power would be most of a fold ship |
| Generator weight, t | 2.4 / 12.7 / 34.4 / 68.8 | same | **3.5 / 19.1 / 51.6 / 103** | Half as much again, so overbuilding generators costs lift |
| Capacitor bill, ore | 56 / 94 / 144 / 356 | 56 / 188 / 544 / 1,266 | **56 / 282 / 816 / 1,900** | Bigger tiers still win per MJ: 1.87 / 1.67 / 1.45 / 1.30 ore |
| Generator bill, ore | 56 / 94 / 144 / 356 | same | **the same as its capacitor's** | Otherwise a 94-ore generator replaces the whole gate |
| Unlock level, capacitors | 1 / 3 / 10 / 15 | 1 / 7 / 15 / 20 | **1 / 7 / 10 / 20** | Fold T1 opens at level 10 and needs two T3s |
| Unlock level, generators | 1 / 3 / 10 / 15 | same | **1 / 7 / 10 / 20** | Level with the capacitors |
| Thrusters, hover plates, gyros | x1 | x18.75 | **x15** | Stock Barge hovers at 103% of its generator instead of 136%; other stock craft at 10 to 57% |
| Warp T1 / T2 | 0.6 / 1 MJ over 6 s | 36 / 240 MJ over 6 s | **300 / 525 MJ over 10 s** | Two T2s; one T3 |
| Fold T1 / T2 | 0.17 / 1.2 MJ over 15 s | 67.5 / 465 MJ over 15 s | **1,050 / 2,700 MJ over 20 s** | Two T3s; two T4s |
| Shield rebuilding T1 / T2 / T3, MW | 0.004 / 0.015 / 0.035 | 5 / 37.5 / 140 | **6.5 / 35 / 80** | Energy a hit point must fall each tier (DESIGN.md 15: "draws less power for what it holds"). Proposal rises: 5 / 6.7 / 7.5 kJ. Mine falls: 8.7 / 8.3 / 5.7 |
| Shield full, only holding | a tenth | a tenth | **a hundredth** | At a tenth, a T3 shield left up burns over 1,000 biofuel an hour at the fuel figure below; at a hundredth, 107 |
| Shield rebuild, points a second | 1,000 / 5,625 / 18,750 | same | **750 / 4,200 / 14,000** | Full in 11 s, not 8. At 8 s, equal fights rarely end |
| Fold crystal a shield point | 0.0002 | same | **0.00002** | Rebuilding under fire, today's rate burns about 4 / 49 / 270 crystals a fight (fighter / gunship / big ship) |
| Guns, MJ a shot | trickle | gatling 0.16, cannon 2.78, laser 1.2, plasma 86.4... | **as the proposal** | My own were a quarter to a third lower; the test shows that gap hardly matters |
| Drill, mining lasers, harvesters | 1 / 2.5 / 6.25 MW | same | **x1.5** | Keeps the fuel an ore costs where it is now, with the fuel figure below |
| Gravity, MW | 0.05 | same | **0.015** | Today it is the biggest draw on a parked ship, eight times a small Life Support |
| Fuel unit, MJ | 1.8 | 33.75 | **2.7** (owner's choice) | One biofuel, 27 MJ, about fills one T1 capacitor |
| Life Support, fabricators, comms, lights, chairs, doors, solar, deconstructor, factory, teleporter | | same | **as today** | Noise, and should stay noise |

**Rules that go with them**

1. **Lift is paid first.** When the bank is short, what holds the ship up is taken off the top and everything else shares the rest. The proposal only does this inside the thrusters' own share, which isn't enough (see "At empty").
2. From the proposal, kept: a shot is paid at once or doesn't fire; hover plates draw by the lift they use; `Throttle` follows what the pilot asks for; a drive starts only with its whole charge stored; no shield cooldown.
3. **Build check for every stock and NPC craft:** generators cover at least 1.5 times steady hover at home gravity, and the bank's output covers everything running at once. This replaces 1.2 times full load in BlueprintTest and 1.25 times in SmallCraft, which are what pin the gauge today.

## Ship by ship

Worked out from the stock blueprints at 1 g, with full banks. "All out" is climbing, pushing, sliding, turning and firing together. The share is of the ship's generators.

| Ship | Today: hover / all out | Proposal: hover / all out / no fuel | Recommended: hover / all out / no fuel |
|---|---|---|---|
| Skiff (starter) | 3% / for ever | 57% / 12 s / 36 s | **42% / 17 s / 49 s** |
| Prospector | 3% / for ever | 75% / 12 s / 27 s | 57% / 17 s / 36 s |
| Dart | 2% / for ever | 55% / 11 s / 28 s | 42% / bank 2% too small / 37 s |
| Lancer | 2% / for ever | 63% / 11 s / 24 s | 48% / 17 s / 32 s |
| Barge | 5% / for ever | **136%** / 9 s / 23 s | **103%** / 13 s / 30 s |
| Shuttle | 3% / for ever | 74% / 11 s / 21 s | 57% / bank 2% too small / 27 s |
| Rover | 4% / for ever | 25% / 16 s / 83 s | 18% / 25 s / 115 s |
| Tank | 1% / for ever | 13% / 21 s / 51 s | 10% / bank 21% too small / 65 s |
| Tender | 2% / for ever | 69% / 7 s / 55 s | 51% / bank 5% too small / 73 s |
| Hauler | 1% / for ever | 37% / 13 s / 88 s | 28% / 18 s / 115 s |
| Bastion | 1% / for ever | 39% / 10 s / 48 s | 30% / 14 s / 63 s |
| Frigate | 1% / for ever | 47% / 21 s / 70 s | 36% / 32 s / 90 s |

- **Other gravities, with mine.** At 0.2 g hovering takes 2 to 22%. At 2.2 g the Rover (37%) and Bastion (65%) hold, and the Tender needs 112%; the rest lack thrust, not power. At 5 g no stock craft holds. The Skiff can't hold at 2.2 g with either set.
- **Refits needed with mine:** a second generator for the Barge, and more capacitors for the Dart, Shuttle, Tender and Tank.
- **Climbing flat out** never drains a Skiff (82% of its generator) or a Hauler (58%).
- **Drilling in hover** drains a Prospector in about 5 minutes; landed, it never does.

## The fight

**Lengths chosen: 75 s for a fighter, 100 s for a gunship, 180 s for a big ship.** The docs give none. At 600 to 900 m and about 70 m/s a pass lasts roughly 6 to 12 s, so this is about five exchanges (judged). Light fire is about one equal attacker, heavy about three. All at 1 g, 60 runs each.

**How does the charge move?** Time until the bank is empty, under light fire:

| Ship | Today | Proposal: held / bursts / careful | Recommended: held / bursts / careful |
|---|---|---|---|
| Fighter | never | 16 / 22 / 32 s | 17 / 22 / 28 s |
| Gunship | never | 16 / 23 / 46 s | 24 / 35 / 75 s (4 fights in 10 never) |
| Big ship | never | 12 / 14 / 19 s | 25 / 46 s / **never** (lowest 18%) |

- "Held" keeps the trigger down and pushes all the time. "Careful" fires in the pass and rests under about a third.
- **Heavy fire is decided by shield size, not power.** The shield is gone in about 4 / 9 / 15 s, then the gauge recovers. Three attackers strip a fighter's 8,000 points in 4 s under any of these figures. That belongs to F32.
- **In space it is gentler.** A careful gunship or big ship stays above a third; the fighter runs dry in about a quarter of fights.

**What choices does the player have, and do they show in time?** Time for each to make five points of difference on the gauge:

| | Fighter | Gunship | Big ship |
|---|---|---|---|
| Hold fire | 2.5 s | 4.6 s | 2.1 s |
| Drop the shield | 0.9 s | 1.2 s | 0.9 s |
| Stop pushing | 2.4 s | 1.4 s | 2.5 s |
| Break off (all three) | 0.5 s, then it refills | 0.6 s, then it refills | 0.5 s, then it refills |
| Everything on, full to empty | 14 s | 18 s | 18 s |

Yes, they are quick enough to act on. The shield is the big lever, as it should be.

**What happens at empty?** It is a fair loss only with lift paid first.

- With the proposal's rule, a fighter that stops pushing and just hovers gets 66% of its weight and falls at 3.3 m/s², because the rebuilding shield takes an equal share. A careful big ship fell for most of its fight. That is the sudden death spiral.
- With lift paid first, all three hold 100% of their weight. Shields rebuild at 35 to 58% speed and the guns go silent until something is switched off.
- Nothing grows as the bank empties, and dropping the shield brings most things back at once.

**Does one pause reset everything?** No. Ten seconds hovering gives back 26% (fighter), 35% (gunship) or 45% (big ship). Landed or in space it is about half. The ten-second refill only applies to one generator per capacitor with nothing drawing, and fighting ships carry more capacitors than that.

**With today's 15 s cooldown left in,** the fight disappears from the gauge. Careful ships never go under 79%, and managing charge wins only 50 to 57% of fights, which is chance. The cooldown has to go with this job.

**Do NPC ships stay dangerous?** Only with one habit. Between identical ships at 1 g, 40 fights each:

| Careful player against... | Proposal | Recommended |
|---|---|---|
| NPC that never lets go: fighter / gunship / big ship | player wins 10 / 0 / 2%; small ships mostly reach no result, the big ship loses | player wins **100 / 100 / 85%** |
| NPC that stops pushing under a third | player wins 0 / 0 / 68% | player wins 10 / 0 / 12% |
| Another careful player: fights with no result after 300 s | 100 / 100 / 0% | 0 / 60 / 0% |

- An NPC that holds everything on is empty for most of the fight and is a free win.
- One that stops pushing under a third but keeps firing in the pass beats an over-cautious player. Spending early and easing off late is the best play, which is good.
- **Multiplayer** (judged, not modelled): the rules don't care who flies. With a crew, one gunner holding the trigger drains everybody's bank.
- **Still weak:** in space, two careful fighters or gunships rarely finish each other within 300 s with my figures either (88% and 98% no result).

## Whole journeys

Each run is a first ship, moon trip, three warps, a heavy world, a fight, a mining run, a first fold and a loaded haul. There are 80 runs for each player, with home gravity 0.75 to 1.3 g, moon 0.15 to 0.4 g, heavy world 1.8 to 2.6 g, and random hulls, loads and habits.

Lowest charge in each stretch (the middle run):

| Player, figures | First hops | Moon | Warps | Heavy world | Fight | Mining | Fold | Haul |
|---|---|---|---|---|---|---|---|---|
| Everyone, today | 100% | 81 to 100% | 93 to 100% | 100% | 100% | 100% | 100% | 100% |
| Plans well, proposal | 99% | 99% | **98%** | 27% | 45% | 97% | **89%** | 93% |
| Plans well, mine | 92% | 95% | **42%** | 26% | 0% | 100% | **43%** | 93% |
| Minimum, proposal | 55% | 67% | 45% | 0% | 0% | 10% | 26% | 21% |
| Minimum, mine | 90% | 93% | 22% | 5% | 0% | 10% | 17% | 74% |
| Big generators, proposal | 100% | 100% | 100% | 100% | 100% | 100% | 100% | 100% |
| Big generators, mine | 100% | 100% | 55% | 86% | 100% | 100% | 100% | 100% |

What each journey costs. "Eased off" is how often the gauge changed what the pilot did; "refused" counts a bank too small or not yet full enough:

| Player, figures | Eased off | Wait on charge | Ore on power and lift | Power's share of ship weight | Refused | Sank | Crashed | Stuck |
|---|---|---|---|---|---|---|---|---|
| Plans well, today | 0 | 187 s (6%) | 1,455 | 7% | 0 | 0 | 0 | 0 |
| Plans well, proposal | 2.6 | 303 s (7%) | 4,691 | 32% | 0 | 0 | 0 | 0 |
| Plans well, mine | 2.6 | 401 s (8%) | 5,362 | 25% | 0.9 | 0 | 0 | 0 |
| Minimum, proposal | 36 | 951 s (24%) | 1,704 | 14% | 0.9 | 3.6 | **3.1** | **1.0** |
| Minimum, mine | 6.3 | 671 s (15%) | 3,651 | 19% | 5.0 | 0 | 0 | 0 |
| Stacks T1s, proposal | 2.6 | 280 s (5%) | 7,033 | 41% | 0 | 0 | 0 | 0 |
| Stacks T1s, mine | 2.9 | 376 s (7%) | 5,956 | 31% | 1.1 | 0 | 0 | 0 |
| Big generators, proposal | 0 | 26 s (1%) | **2,383** | 22% | 0 | 0 | 0 | 0 |
| Big generators, mine | 0 | 76 s (2%) | 5,415 | 28% | 0 | 0 | 0 | 0 |
| Forgets fuel, proposal | 2.5 | 304 s (7%) | 4,676 | 33% | 0 | 0 | 0 | 0 |
| Forgets fuel, mine | 4.4 | 478 s (9%) | 5,336 | 25% | 0.9 | 0.7 | 0.7 | 0 |

- **The proposal punishes the minimum builder with crashes** (and one stretch per journey he never finishes), because a 3 s bank passes the checks with almost no reserve. Mine refuses him jumps instead, which is the gate working.
- **Under the proposal the big-generator player pays half the ore and never looks at the gauge.** Under mine he pays about the same as a planner and carries more weight.
- My planner waits about 100 s longer than the proposal's over a whole journey, spread across the early trips, the jumps and the heavy world.

**Changing one figure by 25%,** with the planner's ship refitted each time (20 journeys and 20 duels a row):

| Figure moved 25% down / up | What moved |
|---|---|
| Capacitor charge | Ore 6,622 / 4,629; waiting 6.5 / 8.5%; fighter's all-on time 11 / 18 s |
| Generator output | Minimum player waits 17 / 12%; even fighter duels settled 90 / 80% |
| 8 seconds to empty | Almost nothing; refusals for the minimum player 5.3 / 4.3 |
| Thrust, hover, gyros | Heavy-world low 18 / 28%; ore 4,465 / 6,428 |
| **Shield draw** | **Even fighter duels settled 40% / 100%** |
| **Shield rebuild** | **Even fighter duels settled 100% / 70%** |
| Gun draw | Nothing worth noting |
| Jump charge | Charge left after a fold 72 / 29% |
| Spool seconds | Charge left after a fold 29 / 60% |
| Capacitor weight | Power's share of weight 21 / 29% |
| Capacitor bill | Ore 4,384 / 6,697 |

In every row a careful fighter and gunship beat the same ship holding everything on, 100% of the time. The shield pair is the one to tune in the game. The proposal's figures were less steady: its careful fighter's win rate swings between 0 and 100% with the same changes.

## Stage by stage

| Stage | What power should do | With my figures |
|---|---|---|
| First ship | Teach the gauge, never strand anyone | Skiff's generator and capacitor bills don't change, so it stays at 722 ore. 31 t, from 25.7 |
| Moon trip | Easy; low gravity feels free | Lowest charge 95% |
| Warp round the system | The first real gate | Two T2 capacitors: 24 t, 564 ore |
| Heavy world | The gauge is a hazard | Lowest 26%, usually with a landing or two to recharge |
| Fold | The second gate | Two T3s: 58 t, 1,632 ore |
| Combat ship | Choose between guns, shield and push | 14 to 18 s with everything on |
| Hauler | Steady; watch the climb-out | Lowest 93% |
| Large base | Upkeep, not drama | T3 Life Support, gravity and lights: about 15 biofuel an hour. Solar can carry it |

## Meaningful, and noise

- **Meaningful:** holding up in heavy gravity, pushing, rebuilding a shield, drives, and plasma or artillery shots.
- **A little:** drilling in hover, a held laser, gyros on a big ship, a T3 shield left up all day.
- **Noise that should stay noise:** Life Support, fabricators, deconstructor, factory, comms, lights, doors, chairs, the 10% an hour leak, and solar on a ship. Making these matter adds chores, not choices.
- **Needed rebalancing:** drives, shields and their crystal, generator bills, gravity, and fuel.

## Exploits and dead ends

- **Bigger generators instead of capacitors.** The strongest exploit in both sets: under the proposal, a ship one generator up won every duel. Under mine, against the same weight in extra capacitors, extra generators won every fighter and gunship duel and 93% of the big ships'. Mine only removes the discount. He still needs a full-size bank, because 8 s sets what can run at once.
- **Stacking T1s.** Not worth it: a fold T1 would take 35 T1s, 105 t against 58 t.
- **The bare minimum.** Crashes under the proposal; refused jumps and more waiting under mine.
- **Solar only.** Ten T1 panels fill a warp T1's charge in 93 minutes of full sun. Slow and free, which is fair.
- **Swapping parts.** Charge belongs to the structure and is capped at what it holds (read), so a swapped-in capacitor brings none. I didn't check whether a docked craft can be used as a spare battery.
- **Dead end in the proposal:** fold T1 opens at level 10 but T3 capacitors at 15. With real jump charges that needs seven T2s, about 85 t at my weights, so T3 has to open at 10.
- **Dead end in both:** a ship whose generators can't cover its hover. The 1.5 times check stops stock craft shipping that way.
- **Tedium:** waiting on the pad before a jump, 13 s with one T2 generator and 50 s with two T1s. Acceptable. Over a minute would not be.
- **The start:** 20 biofuel runs the bunker for about 22 hours (15 today), or hovers the Skiff 7 minutes (38 today). After it runs dry the Skiff has 49 s to land.

## Spin-up and draw limits

- **The owner is right that spin-up and the bank's speed limit are tied, but only with today's 60 s limit.** A bank sized exactly for a jump would then need a 60 s spool. At 8 s any spool of 8 s or more works, so the two can be set freely.
- **A slower spool makes the jump gentler, not heavier.** The generators pay for more of it as it runs. One T2 generator covers three quarters of a warp T1 over 10 s and all of it over 14 s. The gate is the charge that must be stored, not the seconds.
- **My view: 10 s for warp, 20 s for fold.** Slower than now, so it feels like a build-up and can be interrupted, and short enough that the gauge still falls.
- **Keep one limit, on giving out.** The owner already chose weaker generators over a limit on taking in.

## T4.11, line by line

| T4.11 says | View |
|---|---|
| Generators 3 / 22.5 / 84.4 / 234 MW | Agree |
| Capacitor charge unchanged | Agree |
| 3 s to empty, set on each block | Agree with "on each block". Disagree with 3: use 8 |
| Capacitor weights 4.7 / 19.1 / 45.9 / 86 t | Too heavy once jumps are real: 3 / 12.2 / 29.2 / 54.6 |
| T1 bill unchanged; T2 to T4 188 / 544 / 1,266 ore | T1 agree. Others half as much again |
| Generators' bills and levels unchanged | Disagree. This is the hole in the gate |
| T2 at level 7, T4 at 20 | Agree |
| T3 at level 15, needing gravium and starsilver | Parts agree: the heavy world comes before the stars on the early path. Level 10 |
| Unlock points 0 / 1 / 1 / 3 | Agree |
| Thrust x18.75 | Slightly high: x15 |
| Hover plates by lift used | Agree |
| Warp 36 / 240 MJ, fold 67.5 / 465 MJ | Far too small to gate: 300 / 525, 1,050 / 2,700 |
| A drive takes a large share of its tier's bank | Agree, but 36 MJ is absorbed by a planner's generators: his gauge dips 2% |
| Spool 6 s and 15 s | 10 s and 20 s |
| NO CHARGE when the whole charge isn't stored | Agree |
| Shields 5 / 37.5 / 140 MW, a tenth to hold | T1 and T2 close. T3 far too heavy: 80. Hold at a hundredth |
| Cooldown goes | Agree strongly |
| Gun energy a shot, paid at once or no shot | Agree |
| Slows before it falls | Agree with the aim. The rule must cover the whole bank, not only the thrusters |
| `Throttle` follows what is asked | Agree; the flicker is real in the code |
| Mining draws left alone | x1.5, only because of the fuel figure |
| Fuel unit 33.75 | Disagree: fuel and base upkeep stop mattering. Owner's choice |
| The 1.2 times full load check goes | Agree. Add a floor: 1.5 times hover |
| NPC craft take the same rule | Agree, and they need the easing-off habit |

## Where rulings pull against each other

- **Feeling the fight, against craft-design-rules.md section 6, rule 1:** "generators and capacitors cover full thrust, shields recharging, Life Support and weapons firing, all together". Read as generators covering it, the gauge can never fall. Suggested wording: the bank's output covers all of it together; the generators cover steady flight with room to spare.
- **A ten-second refill, against capacitors as the gate.** A quick refill favours generators in any long fight. Both can stand only if the gate is what can run at once (8 s) and what a jump needs stored.
- **"Maybe make it slower", against jumps needing big chunks.** Slower softens the dip, as above.

## Decisions only the owner can make

1. **Should a jump be a real gate, needing about two capacitors of the tier that opens with it?** Recommended: yes. The cost is about 24 t for a first warp and 58 t for a first fold.
2. **Spin-up of 10 s for warp and 20 s for fold?** Recommended: yes.
3. **How much should flying cost in fuel?** Recommended: 2.7 MJ a unit. A minute's hover in a Skiff then costs about 3 biofuel, five times today's, and bases cost about half today's. The other end, 33.75, keeps flight at or a little under today's cost and makes base fuel nearly free.
4. **May a ship avoid watching its gauge by carrying far more generator?** Recommended: yes, at full price in ore and weight, and never on stock or NPC craft. Stopping it needs a slower refill than ten seconds, or the fill limit already turned down.
5. **Reword craft rule 1 as above?** Recommended: yes.

Everything else in the table can be settled by testing.

## What to test in the game first

1. **Skiff, full bank, 1 g, everything on.** Predicted: empty in about 17 s (12 s with the proposal, never today). Hovering uses about 42% of its generator.
2. **Fighter under steady fire, guns held, pushing.** Predicted: empty in 14 to 17 s. Holding fire shows five points in 2.5 s, dropping the shield in under 1 s.
3. **The same fighter at empty, only hovering while its shield rebuilds.** Predicted: keeps its height with lift paid first; falls at about 3.5 m/s² without it.
4. **Two equal fighters, both careful.** Predicted: settled in about 150 s. If fights drag, raise shield draw or slow the rebuild, before touching anything else.

## The model

- **Checked against the code:** 11 cases worked by hand from `StructurePower.cs`, its shield part and PowerTest match, including fill time, sharing when short, the leak, fuel burnt and shield recharge.
- **Order of work:** my figures were worked out and saved before I opened T4.11. A docs search had already shown me its headings, but no figures. Afterwards I put mine on the same scale and changed several: lighter or cheaper parts, harder shields after the duels, T3's gravium and T4's level from the proposal, and its rules for shots and thrusters.
- **The guns in the runs were mine,** a quarter to a third under the proposal's except the laser. The 25% test covers most of that gap.
- **Assumed (judged):** 30 / 45 / 65% of shots hit for fighter / gunship / big ship in duels; ore gathered at 40 to 250 a minute by level; fuel dug at 12 to 80 MJ a second at today's unit; each stretch starts with an empty bank, so waiting includes the first fill; an NPC is a fixed habit.
- **Left out:** terrain, real aiming and AI, hits on single blocks, capacitor explosions, crew, weather, solar in flight, multiplayer timing, boost, and several ships at once except as "heavy fire".

## My suggestions, not asked for

- Show the bank's time to empty when draw is above what the generators make. The fuel gauge reads hours at that moment.
- Boost gives half as much thrust again and draws nothing extra (read). It could draw its share.
- A teleporter's send costs 0.75 MJ. At 20 to 30 MJ it would be felt.
