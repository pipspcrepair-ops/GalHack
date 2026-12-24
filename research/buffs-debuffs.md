# Buffs and debuffs: ideas for later (24 Dec 2026)

## 1. What this is

A list of ideas to pick from later. **None of it is ruled, designed or ordered.** The job row is F71 in root-fix-tasks.md.

The owner's words (24 Dec 2026), which are all that is settled:

- "I was thinking at some point, we could have buffs from using things like medibay, cryopods, showers, different foods, a bunch of things."
- "And debuffs from certain weapons."

A **buff** is a helpful change that lasts a while and then ends. A **debuff** is a harmful one. Every length, percentage and distance in sections 4 to 6 is **a suggestion**, made up here so an idea can be pictured. A game day is 24 minutes.

Rulings the ideas are held to:

- Food's nourishment stays flat until it rots (owner, 23 Dec; DESIGN.md:715). A buff may come on top.
- No ailments. A weapon's effect on a player lasts seconds and always ends (DESIGN.md:694).
- No farming, no cyber modules, no ship balance. Tools aren't weapons.
- A death never makes the next life worse (DESIGN.md:722).

## 2. What the game has now

Read in the code on main at 7e379d0bb, not played.

**Buffs: none.** These are the numbers one could act on.

| What | State today | Where |
| --- | --- | --- |
| Air use, hunger, stamina use, cold and heat protection, radiation shielding, armour, fall damage, tank size | Work now. The worn suit sets them, and a buff could add to the same sums | `Modifiers`, prototypes/survival-vitals/src/Model/Armor.cs; used in Vitals.cs |
| Walking speed and jetpack time | Numbers exist in the same list, but I found nothing in the played game that reads them. They need wiring first | same file; no use found in prototypes/slice/src |
| Health 500, food 500, stamina 100, held breath 12 s | Work now | prototypes/survival-vitals/data/vitals.json |
| How far creatures see, hear and smell you | Works now, by species; no way yet for one sleeper to be smellier or quieter | shared/Bestiary/Sim/Senses.cs:66 |
| Weapon spread, kick and reload time | Work now, per weapon, not per person | shared/Arms/data/weapons.json |
| Boosters | Listed in data and shown on the You tab. Getting them is still to build (F36) | prototypes/survival-vitals/data/armor.json |

**Things a sleeper can use**

- The healing booth gives full health at once, and refuses someone who isn't hurt. The cryopod heals while you stand in it (prototypes/slice/src/Game/Game.Items.cs, `BoothHeal` and `PodHeal`).
- Using a shower is ruled to clear radiation at once (decisions.md:140). I found no shower use in the played game's code yet. That it does nothing else is Planning's reading, not the owner's words.
- Foods give only nourishment. Kits give only health.
- Beds, baths, basins, toilets and seats are furniture (living-fittings-list.md). I found no way for a sleeper to use them yet; only the command chair can be sat in.

**Debuffs**

- **Burning:** a flame's harm ticks on after the hit (shared/Arms/Core/Afflictions.cs). It only ever starts on **creatures**. People and sleepers take the flame's hit and nothing after.
- **The 4-second cap on players** is in the data (`playerEffectSeconds`), but nothing reads it yet. Any effect that reaches players has to switch it on.
- **Clinging worm:** the Wormspitter's worm sticks to a creature and harms it for up to 6 s. It doesn't stick to people or sleepers.
- **Stun:** the Sleeper tool's bolt holds a person for 1.1 s, then can't again for 1.5 s (prototypes/slice/data/slice.json, "lightning"). That gap already prevents a stunlock.
- **Fear:** a flame makes creatures run for 6 s.
- **Planned, not built:** stun, slow, freeze and blinding on players (DESIGN.md:694), personal shields (DESIGN.md:696), and about 25 effect words shared by the weapon list (weapon-ideas.md:45).

## 3. What other games teach

"Read" means I opened the page or the installed game's data. "Search summary" means I saw only a summary of the page. "Memory" means neither.

1. **Make it last a whole trip.** No Man's Sky players call cooked-food buffs not worth it: too short, and buried in the inventory ([Steam thread](https://steamcommunity.com/app/275850/discussions/0/3165461775590625928), read). *For us:* a buff from home lasts at least one outing.
2. **A better place gives a longer buff, not a stronger one.** Valheim's Rested starts at 7 minutes and each point of comfort adds one; the strength never changes ([comfort guide](https://mobalytics.gg/gamebase/guides/valheim-comfort-rested-guide), search summary). *For us:* a good cabin is worth building, and a tent is still fine.
3. **Players split over the meal before every trip.** One Monster Hunter Wilds player calls it a chore, another says nothing about it was tedious, and a third hates the timer ending mid-hunt ([Steam thread](https://steamcommunity.com/app/2246340/discussions/0/596268134575404048), read). *For us:* never let the game be tuned as if everyone ate first.
4. **One food at a time keeps it simple.** In Underrail a new meal replaces the last, and food lasts about 20 minutes ([player FAQ](https://steamcommunity.com/sharedfiles/filedetails/?id=843557165), read). *For us:* one food buff, and choosing it is the fun.
5. **Too many illnesses becomes inventory work.** When Empyrion added staged illnesses, players complained of half a dozen cures and 6 to 10 slots of medicine ([forum thread](https://empyriononline.com/posts/249587/), read). Its developers later set out to have fewer effects on the same stat at once ([1.18 post](https://empyriononline.com/threads/v1-18-status-effects.103122/), read). *For us:* it supports "no ailments". No debuff should need its own item.
6. **Being slowed by everything is hated.** Helldivers 2 players call its slow "terrible" and "overused", above all when a dodged attack still slows them ([GGRecon](https://www.ggrecon.com/articles/helldivers-2-players-hate-terrible-overused-debuff), read). *For us:* few weapons slow, and a miss does nothing.
7. **Losing control feels unfair even when it is fair.** A designer compares a stun to a "time out" and suggests softer effects and ways to break free ([Game Developer](https://www.gamedeveloper.com/design/an-issue-of-feelings-and-not-mechanical-balance-fears-stuns-and-armor-lock), read). *For us:* on players, prefer slowed, shaken or half-blind to frozen.
8. **Repeats must weaken.** Diablo III gave monsters 10% more resistance for each second they were held, fading again afterwards ([developer journal](https://www.gosugamers.net/diablo/features/37048-developer-s-journal-crowd-control-in-patch-1-0-5), read). 7 Days to Die gives 3 s of raised resistance after a stun and 5 s after a knockdown (its installed buffs.xml, read). *For us:* one rule for every hold, on everyone.
9. **Treat players more gently than monsters.** Warframe's cold slows an enemy by up to 90% but a player by 40% at most ([wiki](https://wiki.warframe.com/w/Cold_Damage), read). *For us:* one effect, two strengths.
10. **Give each player a different thing to bring.** In Helldivers 2 no two teammates may pick the same booster, and many help everyone ([TechRadar](https://www.techradar.com/uk/gaming/helldivers-2-boosters), read). *For us:* a crew of four can cook four different meals and share.
11. **Buffs that do something odd are remembered.** Deep Rock Galactic's bar sells one special at a time, such as less fall damage or faster carrying, beside beers that only make you dance or burp ([wiki](https://deeprockgalactic.wiki.gg/wiki/Bar), read). *For us:* clear jobs, and a few that are only funny.
12. **A strong boost can carry a short price.** Empyrion's stim gives 180 s of speed, then 30 s of exhaustion (its installed StatusEffects.ecf, read). Even so, a Fallout 4 player describes hoarding boosts and forgetting to use them ([Steam thread](https://steamcommunity.com/app/377160/discussions/0/3044983510175381687), read). *For us:* most buffs should come from living aboard, not from pills saved forever.

Also useful: in Kingdom Come, dirty gear affects how people see you and can raise prices ([wiki](https://kingdomcomedeliverance.wiki.gg/wiki/Cleanliness), read). Valheim's food is optional, because nobody starves ([PC Gamer](https://www.pcgamer.com/valheim-is-nerfing-some-of-your-favorite-foods), read).

## 4. Buff ideas

**Marks.** All of them need F71's one shared timer first.

- **Easy:** after that, it changes a number the game already uses.
- **New:** it also needs something the game lacks, named in the row.
- **Ruling:** the owner would have to change a ruling.

### Medical devices

| # | Trigger | What it does | How long | Why bother | Value used or needed | Mark |
| --- | --- | --- | --- | --- | --- | --- |
| B1 | Healed by the booth | **Spared once:** the next hit that would kill you leaves you barely alive | Until used, or one day | A real reason to patch up before a dungeon | A check where health is lost | New |
| B2 | Healed by the booth | **Numbed:** stuns and slows on you end in half the time | 10 min | Good before a fight with cold or shock weapons | Length of effects on players | New |
| B3 | Stepping out of a cryopod after a while | **Cold to the core:** heat bothers you 10 degrees later | 10 min | The pod helps on a lava world, not only when hurt | Heat protection | Easy |
| B4 | Stepping out of a cryopod after a while | **Slow blood:** you use a third less air and food | 12 min | Longer spacewalks | Air use, hunger | Easy |
| B5 | A crewmate uses a medkit on you while you lie on a medical bed | The kit heals twice as much | At once | Gives a crew a medic and the sick bay a job | Lying on beds; kits used on others | New |
| B6 | The immunity shot (already in DESIGN.md:688) | Blocks over half of radiation | 10 min | A short raid on an irradiated wreck without changing boosters | Radiation shielding | Easy |
| B7 | A medkit used in a fight | **Painkiller:** hits don't shake your view or spoil your aim | 1 min | The kit does more than fill a bar | View shake, aim | New |

### Washing and rest

| # | Trigger | What it does | How long | Why bother | Value used or needed | Mark |
| --- | --- | --- | --- | --- | --- | --- |
| B8 | Shower | **Scrubbed:** animals that hunt by smell notice you only when much closer | 10 min, or until you butcher something | Clean means stealthy; a choice before a hunt | Smell range, per sleeper | New |
| B9 | Shower | **Warmed through:** body heat goes to normal at once, then drifts half as fast | 5 min | A shower by the airlock on an ice world earns its place | DESIGN.md:687 already lists showers for body temperature, not built, and not in the shower's own job; the drift rate needs a per-sleeper figure | New |
| B10 | Bath, a longer sit than a shower | **Loose limbs:** stamina returns twice as fast | 15 min | The slow choice beats the quick one | Stamina refill rate | New |
| B11 | Sleeping in a bed | **Rested:** running costs a third less stamina | 24 min in a room, 12 in a tent | The classic, and felt with every sprint | Stamina use; sleeping in beds | New |
| B12 | Sleeping in your own cabin (your locker is in the room) | Rested lasts half as long again | 36 min | Makes a cabin yours | Knowing whose locker is where | New |
| B13 | Basin or shower, then meeting people | **Presentable:** guards relax sooner and traders give a slightly better price | 20 min, or until bloodied | Washing before town, as people do | How people greet you; prices | New |
| B14 | Toilet | **Relieved:** your next sprint is free | One sprint | A joke that still works; never a need or a penalty | Stamina use; using a toilet | New |
| B15 | Sitting on any seat | **Breather:** stamina fills at once and being winded ends | At once | Benches along a long base mean something | Stamina is there; sitting on seats | New |

No sleep, tiredness or use of a bed is in the game or ruled. The owner asked of B11 (24 Dec): "I saw rested on the buff list. We don't rest though? How would that work?" So B11, B12, B27 and B43 each need a rest of some kind decided first.

### Food and drink

One food buff at a time; a new one replaces the old. Only food you carry and eat gives one. Feeding to full at a replicator gives none, so food stays worth making.

| # | Trigger | What it does | How long | Why bother | Value used or needed | Mark |
| --- | --- | --- | --- | --- | --- | --- |
| B16 | A hot meal | **Warm inside:** cold bothers you 8 degrees later | 10 min | Pack the right lunch for the planet | Cold protection | Easy |
| B17 | A cold drink | **Cooled:** heat bothers you 8 degrees later | 10 min | The desert pair to B16; drinks are already in DESIGN.md:687 | Heat protection; a drink item | Easy |
| B18 | Coffee | Sprinting costs half | 5 min | Good for a run home before a storm | Stamina use; a drink item | Easy |
| B19 | A meat meal | **Sure-footed:** blasts and heavy hits don't knock you off your aim | 10 min | Gives hunting a point beyond nourishment | Stagger on players | New |
| B20 | Long-haul ration | **Slow burner:** uses a quarter less air | 20 min | The voyager's food suits spacewalks and thin air | Air use | Easy |
| B21 | Fruit eaten fresh where it was picked | **Deep breath:** hold your breath twice as long | 5 min | A small reward for foraging near water | Held breath, per sleeper | New |
| B22 | The first taste of each world's own fruit | A little experience, once per fruit | At once | Collecting tastes; nothing to repeat | The record of discoveries | New |
| B23 | A crew eating together at one table | **Shared table:** everyone gets every different food buff on the table | As each food | The strongest reason to eat together | Sitting; the one-food rule makes an exception | New |
| B24 | Strong drink at a bar | **Dutch courage:** fear effects do nothing, but your view sways | 3 min | Mostly funny; real help against a fear horn | Fear on players; view sway | New |

### Places and company

| # | Trigger | What it does | How long | Why bother | Value used or needed | Mark |
| --- | --- | --- | --- | --- | --- | --- |
| B25 | Sitting by a fire | **Fireside:** cold bothers you 10 degrees later | 10 min | A camp on a snow world before there is a base | Cold protection; knowing you're by a fire | New |
| B26 | Being near your Home structure | **Home turf:** running costs no stamina | While there | Building goes faster and never needs renewing | Stamina use; the HUD already knows a core is near | Easy |
| B27 | Two or more crew resting in one room | **Good company:** Rested lasts half as long again | Added to B11 | A lounge gets used | B11 first | New |
| B28 | Standing close to a crewmate in a fight | **Back to back:** your personal shield starts refilling sooner | While close | Rewards staying together | Personal shields | New |
| B29 | An evening at a friendly town's fire | **Pointed the way:** someone points, and one nearby place goes on your map | Kept | A peaceful visit pays, with no words needed | Gatherings exist in the design; the pointing doesn't | New |
| B30 | Reaching a high peak or landmark | **Clear view:** your scanner reaches half as far again | 10 min | A reason to climb | Scanner range, per sleeper | New |
| B31 | First steps on a world new to you | **First steps:** running costs no stamina | 3 min | Every landing feels good, and it can't be farmed | Stamina use; the record of worlds visited | Easy |

### Ship and base devices

| # | Trigger | What it does | How long | Why bother | Value used or needed | Mark |
| --- | --- | --- | --- | --- | --- | --- |
| B32 | Topping up at Life Support | **Packed tank:** a quarter more air than the tank holds | Until breathed | A small thank-you for using the machine | Tank size | Easy |
| B33 | Suit serviced at a workbench | **Tuned jets:** longer jetpack bursts | 15 min | Prepares for one cliff or canyon | Jetpack time, once wired | New |
| B34 | Sitting in one gunner's seat for two minutes | **Settled in:** turrets you control group their shots tighter | Until you stand up | Rewards a crew where each keeps a post | Turret inaccuracy, by gunner | New |
| B35 | On foot near your own ship with a comms array | **Eyes above:** your radar shows more | While in range | Parking the ship well helps the ground team | Radar range | New |
| B36 | Reading the Weather Forecast block | **Forewarned:** the next storm's cold or heat bites 10 degrees later | That storm | The forecast helps your body, not only your plans | Cold and heat protection, tied to one storm | New |
| B37 | A ship docked and fully repaired | **Fresh from dock:** thrusters draw less power | First 10 min of flight | Repairs feel finished; the ship gets a buff too | Thruster draw, per ship | New |

### Finds, creatures and events

| # | Trigger | What it does | How long | Why bother | Value used or needed | Mark |
| --- | --- | --- | --- | --- | --- | --- |
| B38 | Standing in a precursor machine's light | **Attuned:** hidden caches nearby show through walls | 5 min | Strange places give strange help | The scanner's see-through marks | New |
| B39 | A found stim, or a crewmate's Pep Dart (weapon-ideas.md, SU4) | Faster moves and reloads, then slower for a few seconds | 20 s, then 4 s | The one real "now!" button; best fired at a friend | Walking speed once wired; reload by person | New |
| B40 | Musk taken from a grazing animal | **One of the herd:** that species doesn't run from you | 5 min | Walk among giants, or hunt more closely | How a species answers one sleeper | New |
| B41 | Freeing or saving someone from a town | **Grateful:** better prices there and no challenge from its guards | One day | Good deeds are felt | Prices; the town's greeting | New |
| B42 | Picking up your own dropped bag | **Out of here:** running costs no stamina | 1 min | Softens the worst moment; fits "no death spiral" | Stamina use | Easy |
| B43 | Rested and well fed, sitting at home | **Slow mend:** health creeps back by itself | While there | Quiet evenings heal | Health. Only kits, cryopods and booths restore it now (DESIGN.md:683, 696) | Ruling |

## 5. Debuff ideas

"Player time" is how long it lasts on a player. The data's cap is 4 seconds, so anything longer needs that figure raised. Creatures, people and robots can be held for longer. Ships have no such limit in the rulings I found. While a personal shield holds, most of these wait until it is down (weapon-ideas.md 5.11).

Codes such as CD2 are entries in weapon-ideas.md, which are proposals.

### Fire, lightning and pulses

| # | Weapon or cause | What it does | Lands on | Player time | How the victim sees it, and the way out | Value used or needed | Mark |
| --- | --- | --- | --- | --- | --- | --- | --- |
| D1 | Flame weapons | **Burning:** harm ticks on | Creatures now; add people and players | 3 s | Flames at the visor's edge. Water, foam or rolling puts it out | `Afflictions`, already there | Easy |
| D2 | Flame weapons | **Panic:** runs from the fire, maybe into its friends | Creatures now; add people | None | They scream and scatter. It passes in seconds | The scare rule, there for creatures | Easy |
| D3 | Stun darts and batons (LT2, ME6) | **Jolted:** people are held; a player only loses their aim and their sprint | People, creatures, players | 1 s | White crackle and buzzing hands. Can't land again for a while | The person stun is there; players need theirs | New |
| D4 | Lightning on a wet target | The arc jumps further and jolts longer | All living things, robots | Adds 1 s | Water beads on the visor warn you. Get out of the rain or the pool | Weather wetness is there; wet bodies aren't | New |
| D5 | Pulse weapons (GR8, PB4) | **Stopped:** the machine freezes and its lights go out | Robots, cyborgs, Husks, placed guns | None | Lights die, then blink as it restarts. Its friends guard it | A stop for machines | New |
| D6 | Pulse weapons | **Visor out:** gauges and radar flicker off | Players | 4 s | Static, then a restart. The view stays clear, so you can still fight | The visor's display | New |
| D7 | Plasma (PL2) | **Shield stalled:** it won't start refilling | Players, shielded people | 4 s | The shield bar is hatched. Take cover | Personal shields | New |

### Cold, acid and sticky things

| # | Weapon or cause | What it does | Lands on | Player time | How the victim sees it, and the way out | Value used or needed | Mark |
| --- | --- | --- | --- | --- | --- | --- | --- |
| D8 | Cold sprayers (CD2) | **Chilled:** moves and reloads slower | All living things, robots | 4 s, a third slower at most | Frost creeps in from the glass edge. Fire, a heater or leaving the spray clears it | Walking speed, reload | New |
| D9 | Freeze rays (CD4) | **Brittle:** frozen still, and the next heavy hit does double | Creatures, people, robots; never players | None | White and creaking. Thaws on its own | A frozen state | New |
| D10 | Acid (CH1, bile) | **Softened:** armour counts for less | Players, people, robots | 4 s | The suit hisses and the armour figure dips. Water rinses it off | The suit's armour is there | Easy |
| D11 | Rust cloud on a hull (CH2) | Plates in the cloud take more damage | Ships, bases, turrets | None | Orange streaks on the plates. Fly clear, or repair | Block resistance, for a time | New |
| D12 | Glue and nets (CH5, TE2) | **Stuck:** feet held, hands free | All on foot | 3 s | Strands at the feet. Struggle free, or a crewmate cuts you out at once | Holding a body still | New |
| D13 | Bola (TE3), caltrops (MN14) | **Hobbled:** no sprinting | All on foot | 4 s | A stumble and a cord round the legs. Stand still to pull it off sooner | Sprint | New |

### Light, sound and force

| # | Weapon or cause | What it does | Lands on | Player time | How the victim sees it, and the way out | Value used or needed | Mark |
| --- | --- | --- | --- | --- | --- | --- | --- |
| D14 | Flash (GR7), dazzler (LS4) | **Dazzled:** a bright smear that fades from the edges | Players, people, creatures with eyes | 3 s | Look away in time and it is weaker. A soft glare, never strobing | A screen effect; blind AI | New |
| D15 | Ink, mud or steam on the visor (FL16) | **Smeared:** part of the view is covered | Players | 4 s, or wiped | A splat on the glass. Wipe it with a key, or rain rinses it | A visor layer | New |
| D16 | Sound weapons (SN6), near blasts | **Ringing:** sounds go dull | Players; animals that hunt by ear lose you | 4 s | A high whine fading out. The radar still works | Hearing range; sound mix | New |
| D17 | Shotguns, mauls, sound cannon (SN1) | **Staggered:** a step back, and the aim is lost | All on foot | Under 1 s | The view rocks once. Crouching or a shield braces you | Creatures react to blasts now; the rest needs it | New |
| D18 | Big blasts | **Floored:** knocked flat | All on foot | 1 s | You see the sky. Press jump early to roll up | A fall and get-up move | New |
| D19 | Mauls and heavy melee | **Winded:** loses a quarter of stamina | Players | At once | The stamina bar drops and you hear a gasp. Rest a moment | Stamina is there | Easy |
| D20 | Machine-gun fire passing close (MG2) | **Pinned down:** aim shakes; people duck and shoot less | Players, people | 2 s after the last round | Cracks past the ear. Get behind cover | Spread by person; near misses | New |

### Living, gravity and mind weapons

| # | Weapon or cause | What it does | Lands on | Player time | How the victim sees it, and the way out | Value used or needed | Mark |
| --- | --- | --- | --- | --- | --- | --- | --- |
| D21 | Hornets (LV2) | **Swarmed:** can't aim steadily | Players, people, creatures | While they sting, 4 s | Insects cross the visor. Water, smoke or fire ends it | The swarm is there; spread by person | New |
| D22 | Spitting worms (LV6) | **Clinging:** harm ticks until it is pulled off | All living things | 4 s, or one key | A worm on the visor. Pull it off, or a friend does | The worm clings to creatures now; not to people or players | New |
| D23 | Spore cloud (LV9) | **Muddled:** creatures attack each other; a player's radar shows false dots | Creatures, people, players | 4 s after leaving the cloud | A yellow-green haze and dots that jump about. Walk out | Radar; who creatures attack | New |
| D24 | Gravity weight (GV6) | **Heavy:** no jumping, weak jetpack, small craft sink | All on foot, small craft | While inside | Dust falls straight down and the view dips. Walk out of the ring | Pull in one spot | New |
| D25 | Tag darts and marker lamps (SK2, EW1) | **Marked:** everyone on the other side knows where you are | All, ships too | 4 s | A coloured glow and a tick in the ear. Break the line of sight | A shared mark | New |
| D26 | Sleep dart (MI3), fear horn (MI1) | **Asleep** or **fleeing** | Creatures and people; never players | None | They slump or bolt. A hit or a loud noise wakes them | Animals already sleep and flee; the weapon doesn't exist | New |

### Ships and longer ideas

| # | Weapon or cause | What it does | Lands on | Player time | How the victim sees it, and the way out | Value used or needed | Mark |
| --- | --- | --- | --- | --- | --- | --- | --- |
| D27 | Ion gun (PB3) | **One system down:** one device group stops for 6 s, never all of them | Ships, bases | None | That group's icon goes dark and lamps dip near it. The crew turns the ship's other side to the gun | Switching a group off by force | New |
| D28 | Drag field (EW3) | **Dragged:** top speed halved while the beam holds | Ships | None | A visible beam and a groaning hull. Break the beam or shoot its source | Speed cap, for a time | New |
| D29 | Power leech (EW4) | **Drained:** capacitors empty faster | Ships, bases | None | The supply gauge falls. Switch things off, or get out of reach | Capacitors are there; the drain isn't | New |
| D30 | A leg wound, or concussion after a big blast | Limping or blurred until treated | Players | Minutes | Listed because other survival games have it. It would need treatment, which is what "no ailments" rules out. I'd leave it out | An injury system | Ruling |

## 6. Traps to avoid

| Trap | Simple rule |
| --- | --- |
| **The chore lap.** Shower, booth, meal and bed before every trip | At most two buffs from home at once: one from food, one from a place or device. A new one replaces the old in its slot, so nobody collects them all |
| **Feeling punished without one** | The game is tuned for a sleeper with no buffs. No debuff for being dirty, tired or eating plain food |
| **Refreshing out of habit** | A buff lasts a whole outing, and using the thing again only restarts its clock. It never adds time |
| **Stacking.** Many small bonuses add up to something silly | The strongest of a kind counts; the same kind never adds. Suit and buff together keep one ceiling, as armour already does (80%) |
| **Hidden numbers** | Every effect has one icon in the row above the gauges, with a ring that empties. Its figures are on the You tab. No sentences (DESIGN.md:1656) |
| **Buffs nobody notices** | If a player can't tell within a minute that it is on, drop it |
| **Hoarding** | Most buffs come from places and meals, few from rare items |
| **Stunlock** | After any hold ends, no hold of any kind lands on that body for a few seconds. One rule for players, creatures, people and robots |
| **Everything slows you** | Only cold, glue and leg snares slow. The strongest slow counts, and a dodged attack never does |
| **Taking the game away** | A player can always do something: look, move, shoot or call for help. No sleep, no full freeze |
| **Flashing screens** | No strobing. An option turns glare and sway down, and the icon still tells you |
| **Long debuffs through the back door** | Each effect on a player carries its own end, held to the cap. None needs an item to cure it |
| **Death making things worse** | Dying clears every debuff. Losing the buffs is the only cost |
| **Crew arguments** | A shared buff goes to everyone there and is never used up by the first in line |
| **One system per device** | Every buff and debuff is a row in one list with one timer, as F71 already says |

## 7. My ten favourites

These are my opinion, not a plan.

1. **Shared table (B23).** The best reason to sit down as a crew, and it makes different foods matter.
2. **Scrubbed (B8).** A shower that hides you from noses is surprising, easy to understand and changes a hunt.
3. **Spared once (B1).** Everyone understands it, and everyone will tell the story when it saves them.
4. **Rested, longer in your own cabin (B11, B12).** It rewards building a home without making it a duty.
5. **The right food for the planet (B16, B17).** Simple to make, and it ties cooking to where you are going.
6. **Cold to the core (B3).** An odd, logical use for a pod the game already has.
7. **First steps (B31).** It rewards exploring, needs no preparation and can't be farmed.
8. **Brittle (D9).** Freeze, then shatter: two players working together, and never done to a player.
9. **Stuck, and a friend cuts you free (D12).** A debuff that creates teamwork, and still ends by itself when alone.
10. **One system down (D27).** A ship fight gets a moment of trouble to solve without anyone losing the whole ship.

If only one thing is tried first, I would try B16, B17 and B3. They use numbers that already work, so they would test the timer, the icon and the two-buff rule cheaply.
