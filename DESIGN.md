# GalHack — Game Design Document

> This is a published copy of GalHack's living design document, last refreshed from revision 1064. The design doc is the authority on how the game should work; the code may lag behind it.

## 1. Overview

GalHack is an open-world space survival sandbox: the player wakes from cryosleep in a buried bunker on a hostile planet with almost nothing and climbs, through mining, crafting and block-building, to captaining a self-built capital ship that warps between star systems. Its main draw is discovery: a procedurally generated galaxy whose worlds, landscapes, structures and points of interest keep surprising the player. There is no win state; the arc is the player's own escalation in scale, safety and reach.

| Attribute | Design |
| --- | --- |
| Genre | Survival crafting + voxel/block construction + vehicle combat + exploration |
| Perspective | First and third person, switchable at any time; seated vehicle view |
| World | Seeded procedural galaxy of star systems; every planet, orbit and space sector is its own instanced zone (a "playfield") |
| Modes | Survival and Creative; single player and co-op over Steam for a group of friends; all players share one faction |
| Session shape | Open-ended: a journey from the quiet rim toward the galaxy's core. The usual first route, not a guarantee (owner, 9 Dec), is a moon for starsilver and a warp drive, then across the system to a high-gravity world for fold crystal and a fold drive, and on to the neighbouring stars (section 7); wrecks and traders are other ways off; exploring the galaxy never runs out |
| Player fantasy | "From sleeper to captain": find what's out there, survive it, and build the ship that takes you further |
| Primary platform | PC, mouse and keyboard |
| Visual style | 1970s sci-fi paperback art inspired by Chris Foss: huge, chunky, boldly painted ships; alien designs get stranger the more alien their builders (section 5) |

**Scope.** This document covers design pillars, gameplay loops, progression and every major mechanic. Story and lore are out of scope, apart from the generated facts the codex and discovery card show about what the player discovers (section 6). Faction names, exotic material names and named systems are GalHack originals. Numbers marked as reference values are starting points for tuning, not commitments.

**Setting.** The galaxy is recovering from a collapse on a galactic scale. It happened a century or two ago. Whatever it was, it was fast and devastating: places were abandoned mid-moment, with tables still set, rides frozen mid-motion, evacuations left half done. The old civilisation's spaceports, shipyards, cities, stations, colony ships and research sites lie abandoned everywhere. The factions, the Freeholders and the players are the ones picking up the pieces, salvaging and rebuilding in the ruins of what came before. The core conflict: civilisation is returning to the stars, but whatever caused the collapse is returning too, spreading outward from the galactic core. Players start on the quiet rim and push coreward, toward the factions and, beyond them, toward it. Its legacy is the Husks, but what it is stays a mystery: the game never explains it outright, and players only ever see its effects and its spread. The tone is Lovecraftian: something interdimensional shredding through space and time, never shown, only felt. The rim is merely ominous; the closer to the core, the more reality frays: stars that are slightly wrong in a world's sky, though the galaxy map and the shared timetable stay true (owner, 26 Nov), wormholes that shouldn't exist, gravity and time behaving strangely near infested sites, and, rarely and late, places folded in on themselves that are deliberately wrong.

**Husks.** The collapse's real face is the Husk: a person, human or alien, hijacked by worm-like parasites that mutate the body and stick out of every opening (mouth, nostrils, eyes, ears), so its silhouette reads slightly wrong. The host stays conscious inside a body that now moves awkwardly, like a puppet. A Husk attacks by seizing a victim's head and pressing face to face so the worms can find a way in; it also lashes out with its arms and vomits maggots. A player whose helmet is open in a Husk den can die quickly and horribly. In dens the worms gather into fleshy, writhing masses, and Husk ships packed with worms crash into settlements to spread the infection. Husks are the galactic threat, spreading outward from whatever caused the collapse, which itself stays unexplained. For now the worms carry no name of their own and go by Husk. The creatures the game has called Hollows keep the name Hollows for now but become a lesser, rarer thing: wildlife infected by a parasitic fungus, carried from world to world on travellers' boots. Hollow worlds remain as before, overrun by the growth, but they're rare. The feel draws on parasite horror such as The Many (System Shock 2), the Vang novels and the Flood (Halo); nothing is copied.

**The thing in the sky.** The galaxy is part of a vast, unfathomable beast, and the Husks' wrongness lets you see it. The black hole at the galaxy's heart, ringed by its glowing accretion disc, is its eye; it has no head. From the arms that heart never shows as a crisp black hole: it lies shrouded inside a vast accretion disc spanning many stars, a bright, banded bulge; a small black hole with its own disc in the sky is a neighbouring black hole system, not the core (owner, 9 Nov 2026). The rest of the galaxy is its body: a near-black, ribbed bulk seen only by the stars on its skin and rows of glowing spots, with a stalk running off behind. Every other galaxy's heart is another of its eyes, on its own implied stalk. Its anatomy is fractal: its smallest parts look like its larger ones, without end, so the worms in a Husk den share the ribbed, branching shape of its limbs (implied, never stated). Near an exceptionally large infestation its antennae reach down into a star system from a node beyond its edge; it is so vast that its parts move slowly and out of step; and stars near the core are being peeled, their outer layers trailing off toward it, as real in the sky from space as from the ground. It has no mass and no pull: a sight, never a force. It starts subtle, something you might be imagining, and ramps up from there: always there from Husk worlds, growing plainer the deeper and longer you go, and near the biggest infestations unmistakable for a moment before it fades. Inspired by the Visitor in Look Outside; nothing is copied (owner, 8 Nov 2026; mockups in docs/mockups).

**Husk signs and carriers.** The infection spreads by stealth, so a Husk den is never obvious from outside: the player walks into an ordinary-looking place and finds the Husks buried inside it, deeper in, behind closed doors and below ground. How plain it is depends on how far the infestation has gone. A light one shows almost nothing: a few Husks hidden in back rooms, silent carriers among the living, a faint vein in a corner, a sound that stops. A severe one is stuffed with worm masses and veins, room after room, and is obvious once you're inside. Around a severe infestation, veins of worm flesh spread across walls, floors and ceilings, and the worm masses show what they were made from: a hand, a foot or part of a face sticking out of the meat. Some Husks are silent carriers: they look, move, gesture and sound like ordinary people, and the worms only emerge when one is alone with someone to take. Once silent carriers pass a share of a settlement, they stop hiding and behave like ordinary Husks. Their routines stay simple. Husks can reach any world, whatever its tech level (owner, 26 Nov). On mid and high tech worlds, facilities have Husk screening scanners at entrances, and radio rooms, two-way sets, broadcast masts and dishes as dressing. After a Husk grab breaks, the player can't be grabbed again for a short time, so a ring of Husks can't chain grabs.

**Worm masses** (owner, 8 and 9 Nov). A mass waves gently when idle and reaches out as you come near. Within reach it latches on, slowing you and pulling you in for small, steady damage; shoot or cut it to break free. Veins underfoot are harmless. Any weapon or flame hurts a mass, and once hurt it burns until it's gone, leaving a scorch, so an infested place can be cleared.

**Husk worlds (to develop).** Where the infection won, in two stages. A late-stage Husk world can look almost normal from orbit and at first on the ground, with towns, lights and traffic, until the player sees that nobody acts quite right. Deeper in, cities are stuffed with worm masses, the psionic wrongness is everywhere and strong, and Husk ships launch from its ports. They're rare near the rim and more common coreward. **Husk takeover is a degree per world** (owner, 1 Dec), rolled with the world like its time since the fall in five bands by galactic depth, from the outer rim to the inner core (owner, 4 Dec): the degree is rolled within 1 to 5%, 1 to 10%, 1 to 20%, 1 to 40% or 1 to 80%. Each band is a fifth of depth (0 to 0.2 is the first, 0.8 to 1 the last). Within each band the roll is weighted toward the low end, so players don't tire of Husks late in the game; the top of a band, up to an 80% world in the core, is possible but uncommon (owner, 4 Dec). It is a state and never a takeover played out live. It sets two shares: how many of the world's POIs are overrun, and how many of the survivors met turn out to be Husks. The Husks are a stealth parasite, so an overrun POI keeps a low profile and looks ordinary from outside; what it is shows only inside, deeper in and below ("Husk signs and carriers" above). At 1% a rare POI is a den and a rare stranger is a carrier; higher up, survivors hold out among silent carriers; at 80%, the most the deep core rolls, most POIs are theirs and most people left are carriers. A completely Husked world comes later (owner, 1 Dec). It is a consumed world: its own world type with its own POI types, not a degree of takeover, and there the infection is overt (owner, 4 Dec). It is the end: nothing left pretends. The whole world has been taken, and it has become a meaty, wormy world: the ground itself turned to flesh, hills of worm mass, forests of writhing worm stalks where trees stood, veins running across the land like rivers, cities and ruins swallowed into it, its life all Husk, and the wrongness at full strength everywhere. These are the rarest, found deep toward the core.

**Galactic depth.** Every system has a depth, from 0 at the tip of a spiral arm on the rim to 1 at the core, taken from its real position in the galaxy. Depth is one of the things a world rolls from, alongside its type, themes, story, fall and eras, and it drives the push coreward: the rim has the faintest wrongness and no factions but the Vharn, whose scouts and outposts can appear on rim worlds (owner, 4 Dec), "for later", once their ships, POIs and faction AI are built; the other factions appear partway in; Husks, Husk worlds, the reality fraying, and glimpses of the incomprehensible grow more common toward the core, as do danger and rarer finds. **Start and test options.** A new game can start from a preset (the default is the rim, at an arm's tip) or from custom options: depth, world type, themes, story, fall, time since the fall, the old and current tech eras, the population before the fall and now (owner, 9 Nov), world size, Survival or Creative, and a seed or a random one. Custom starts, world type included, are for testing only (owner, 4 Dec): players always begin on an outer-rim world, rolled like any other and low in danger because the rim is (owner, 9 Dec: depth is the barometer of danger), since "the way we present things in test right now is not how the game will actually open for players". The same options exist for testing, on the command line and in a test suite that sweeps across depths, eras, types and falls, rolling fresh random worlds within each choice every run. New Game in the Esc menu goes back to the same new-game screen and options as at launch, after a confirm, without quitting (owner, 8 Nov).

**The journey to the core** (owner, 15 Nov). The story is the player's own, but the journey coreward has a rhythm, and depth sets it:

- **The rim** is backward and quiet. There's trade, in things the player can use, but not the high-tech goods found further in. It isn't as dangerous: the main dangers are survivors and wildlife, plus Vharn scouts and outposts later ("Galactic depth" above), and its pirates are factionless small fry looking for easy pickings. Husks can reach any world (owner, 26 Nov), but the outer rim rolls their takeover at only 1 to 5%, so it shows their faintest signs. The occasional small trader goes about its business, and a start world has a lone trader or scout in its sky.
- **Faction space.** Moving in, the player meets the friendlier factions and civilisation. Civilisation is built on self-contained faction bases and spreads into space on ships and stations, built on the same tech the sleepers use. The player can visit friendly or neutral factions and wander round their bases, which are hubs where people live. Pirates appear toward the rich faction worlds of the middle arm. Deeper, bases have Husk scanners, places carry Husk warning signs, and the occasional Husk turns up.
- **The war zone.** Deeper still, the player crosses a war zone between the friendly factions and the Vharn, with Husks and pirates taking advantage of the chaos. Worlds are more brutalised, dangerous and scarred: heavily armed marauders on the ground, Husks in the shadows, the occasional Hollow bloom gone unchecked.
- **Vharn space.** Then through the heart of Vharn space, where they struggle with Husks pouring in from the core.
- **The core.** Into the core itself: more unexplained phenomena and greater danger, the occasional friendly expedition force and researchers, but also deadly robots and weirdness, with lots of precursor robots and goodies. In the deep core: precursor ships, precursor robots, Husk worlds, and anomalies on the ground and in space.
- **The accretion disc.** Last, the worlds in the accretion disc of the supermassive black hole at the centre of the galaxy, the weirdest and most dangerous of all.

**Alien peoples.** The old civilisation was mixed-species, so its survivors include alien peoples as well as humans, often living side by side. Each keeps the human skeleton and proportions, so roles, gestures and silhouettes keep working, and differs by parts attached to it (snouts, beaks, mandibles, horns, crests, antennae, ears, tails, digitigrade legs) and by its covering (skin shades and patterns, scales, feathers, fur, chitin). A people is a combination of those parts rolled from a world's founders, never a hand-made model, and peoples cluster the way human groups do. Every people stays under a height cap, and every generated doorway fits that cap, so nobody is ever too big for a door. People of high-gravity worlds, short and stocky from their gravity, are called **squat-landers** (owner, 13 Dec). The plan and parts lists are in docs/alien-peoples.md.

**Faces** (owner, 8 Nov). Faces are built from spheres in flat colour, with a darker socket sphere round each eye, a dark box for the mouth slit and no textures. The creepy simplicity stays.

**Culture** (owner, 15 Nov; research first). Each world's peoples carry a culture layer, alongside its other layers. It sets things such as social distance, independence and individuality, gender norms and roles, class roles and castes, religious beliefs, clone labourers and political systems. Culture shows in how far apart people keep and who groups with whom (men and women mixed or apart; children with men, women or on their own), and in what each wears (the same outfit for all, or different). It also sets who carries weapons (both sexes, one or none, and whether children do: children can be armed, because children aren't treated as sacred in every culture, and whether they are depends on how desperate the world is and on its culture; owner, 15 Nov), whether one sex is aggressive and the other not, and who wanders. Places and flavour buildings reflect it. Culture can be dark: bonded labour is shown as harshly as the culture runs it. Sleepers never free anyone or change how a people lives: they are visitors who don't interfere with systems (owner, 15 Nov). They communicate through gestures and trade, and they can also threaten and kill, which is often what players end up doing. Their technology makes atrocity easy (owner, 15 Nov): the harvester mulches people as readily as trees, the Sleeper tool can carelessly zap a bystander, and late-game weapons can bomb a village. Peoples treat sleepers as what they can be. A people remembers what a sleeper has done to it, and word spreads, so its culture's response to sleepers (guest-right, wariness, flight, hiding, arming, attacking on sight) shifts with their deeds. Shooting a people's masters frees no one: their workers may run, or just stand there and look at the sleeper. This isn't a Hollywood film. The owner's decisions on the research (docs/research/culture.md, 15 Nov):

- Culture belongs to the community, not to each alien people. Each world rolls its own, its towns vary from it, and each faction keeps its own set wherever it lives.
- One-sided extremes are kept, the sexes swapped at random per world, with seclusion on at most 1 world in 30.
- Culture never reacts to the sleeper's own sex: sleepers always get the outsider rules.
- A forbidden quarter gets a wave-off, then a warning, then a small standing loss for lingering; it's never blocked or locked.
- Gestures are the same on every world (owner, 30 Nov): one set of forms and meanings, learned once. Culture changes only their accent: how big and how quick they are and how far apart people stand, plus each faction's manner (Meridian crisp, Reavers showy), never what a gesture looks like or means.
- Belief stays its own layer (creed); culture sets only how it's practised.
- About 3 in 10 settled worlds stay near today's behaviour, and about 1 in 8 gets an extreme. A research job first collects science-fiction culture tropes and works out how each could practically change places, how people treat each other and how they treat sleepers.

**Gestures** (owner, 15 Nov). People nod (yes), shake their heads (no) and laugh, each set off by what is happening around them.

**Children** (owner, 8 Nov). Children can be harmed like anyone else, with no special case, and follow the normal occupancy rules. They take child roles only, and a few hardened children act like adults out of necessity, where the world is hard or no adult is left. Most children run and play, while adults walk.

**Who's who after the collapse:**

| Who | Place in the post-collapse galaxy |
| --- | --- |
| The old civilisation | What collapsed. Their spaceports, shipyards, cities, stations and colony ships are the ruins everywhere |
| Precursors | Far older aliens, gone long before the collapse. Their megastructures, vaults and Arcs survived where newer ruins crumbled |
| The Husks | The face of the collapse: people hijacked by worm parasites. What caused it stays unexplained: something the old civilisation dug out of deep Precursor sites, which spread like a virus and is spreading again, outward from the core. It's why places were abandoned mid-meal, and it's thickest in the deepest, oldest places |
| The Hollows | A lesser fungal infection of wildlife, carried from world to world on travellers' boots. It shows as Hollow blooms: small fluoro pink and black patches on ordinary worlds, where every creature and place is Hollowed. Rare Hollow worlds are overrun by them |
| Vharn Dominion | An alien empire that rode out the collapse on its fortress worlds, now expanding into the vacuum and seizing ruins by force. The main enemy faction. The Vharn are an insect-like people: carapace, mandibles and antennae on the human shape, built from the same alien parts as every other species |
| Meridian Combine | The surviving corporate remnant of the old civilisation. Holds the inner stations and tries to restore order and recover old tech; friendly but self-interested, and pays for salvage and survey data |
| Ledger Exchange | The merchants who kept the trade lanes alive through the dark years. Neutral, rebuilding commerce |
| Kessari Clans | The old civilisation's machines: labour and war AIs left behind when their makers fell, who woke into independence, formed clans and resist the Vharn |
| Freeholders | Survivors rebuilding on the ground, with farms, mines and outposts built from the ruins. The recovery itself |
| Carrion Reavers | Scavengers turned pirates, picking the bones of the old world and raiding the haulers |
| Roving gangs (no faction) | Fallen-world survivors gone feral |
| The players | Sleepers who wake from cryo into the ruins and build up from salvage; part of the recovery |

## 2. Design pillars

Five pillars, led by discovery, carry one player fantasy, "from sleeper to captain," and stand on a foundation of a persistent, shared universe. Every feature should serve at least one pillar and break none; when two pillars conflict, discovery wins. One rule sits above all of them: smooth play first (guiding rules below).

&#91;embedded content: design pillars · 1 fantasy, 5 pillars, 1 foundation\]

| Pillar | What it means | Expressed through | Design test for any feature |
| --- | --- | --- | --- |
| 1. Discover the unknown (primary) | The galaxy is the main attraction; the next system should hold something the player has never seen | Procedural star systems and planet archetypes, varied landscapes and biomes, generated structures and points of interest, space anomalies, rare set pieces | Does it give the player something new to find, or a reason to go and look? |
| 2. Survive the frontier | The universe is indifferent and hostile; safety is earned and always local | Vitals, environmental hazards, scarce early resources, hostile factions, danger-graded planets | Does it create pressure the player must plan around? |
| 3. Build what you fly | Player-made structures are the main game objects, and a build's layout decides how it performs | Block building, functional devices, mass and thrust, power, block-level damage | Does the player's build choice change the outcome? |
| 4. Escalating scale | Each tier opens a bigger frame: on foot, base, Hover, Flight, warp, fold | Tech tree gating, core modes, material tiers, warp travel | Does it open a bigger space or hand over a bigger tool? |
| 5. Freedom of approach | No forced path; several valid routes to every resource and goal | Mine, salvage, loot, trade or raid; board and hijack enemy bases and ships; build by hand or from blueprints | Can the player solve it at least two ways? |
| Foundation: smooth, persistent and shared | Play is smooth and bug-free; worlds and builds persist; players share servers and blueprints | Saves, Steam co-op, one shared player faction, blueprint sharing | Is it reliable and annoyance-free, does it persist, and can everyone share in it? |

**Anti-goals.** What GalHack deliberately is not:

- Not a narrative game: no system is gated behind story beats.
- Not a flight simulator: flight is assisted (inertial dampening, and Flight mode holds altitude near the ground), and difficulty comes from the ship's build, not the controls.
- Not a pure creative builder: in Survival, every block costs material and every device costs power.
- Not a competitive shooter: gunplay should feel satisfying, but there's no PvP and no competitive balance to chase.
- Not a hero's or liberation story (owner, 15 Nov; Culture above): the setting is grim and unsentimental, sleepers are outsiders with tech that makes atrocity easy, and the game never softens a culture, moralises or adds rescue arcs. Consequences live in the world (fear, revenge, word spreading, standing).

**Guiding rules**

1. **Stable and smooth first.** Nothing a player builds, drops or stores ever disappears, and a bug-free, annoyance-free experience outranks every feature. If a feature can't be made reliable, it's simplified or cut.
2. **Depth where it's interesting.** Worlds, points of interest, ships and structures get the variety, detail and production effort.
3. **Simple where it's upkeep.** Survival, ship management, storage and logistics stay intuitive and quick. No chores, busywork or menus full of minutiae.

## 3. Core gameplay loop

The core loop is **explore → gather → craft → build → expand reach**, and every turn of it ends at a harder frontier with rarer resources, which starts the next turn. Survival pressure pushes the player through the loop; XP unlocks and better ores pull them forward; power and mass limits add friction that makes each build a decision.

&#91;embedded content: core loop · 5 steps, 3 forces, 1 loop back\]

| Loop | Timescale | Steps | Question the player asks | Reward |
| --- | --- | --- | --- | --- |
| Moment-to-moment | Seconds to minutes | Look, move, mine or fight, loot, check vitals | "Am I safe, and what is that?" | Ore, loot, small XP |
| Session (core) | 20–90 minutes | Set a goal, gather, process and craft, build or upgrade, try the new capability | "What do I need for the next device or ship?" | A new device, vessel or upgrade |
| Expansion | Under an hour per step early on, a few hours per step later | Reach a new playfield, land a foothold base, exploit its resources, unlock the next tier | "Where can I go now that I couldn't before?" | A new zone, ore or structure class |
| Endgame | Open-ended | Capital-ship fleets, faction standing, expeditions, large creative builds | "What do I want to build or take?" | Self-set goals, status, territory |

**Forces acting on the loop**

- **Push (survival):** food, air, temperature and radiation drain constantly; raiders, patrols and wildlife attack the player and their structures. Standing still costs resources.
- **Pull (progression and discovery):** XP grants skill points for the tech tree; harder planets and deep space hold the ores that higher tiers need, plus landscapes, structures and anomalies the player has never seen.
- **Friction (constraints):** every device draws power and adds mass. A bigger ship needs better thrusters and generators, which need rarer ores, which sit in more dangerous places.
- **Anchor (the base):** each expansion step repeats the arc in miniature: land, build a foothold, exploit, move on. Bases are the safe hub where loot turns into components.

**Fail states are soft.** Death drops the backpack at the corpse and respawns the player at a cryopod (their own start pod, or one built on a structure) or a fallback spawn point. The cost is time and a risky corpse run, never the save. Being stranded works the same way: there's always a way back (section 14).

## 4. World generation

**Nothing is bespoke.** Every creature, place, weapon, event and situation comes from a combination of generated parts shaped by its world and environment, never a hand-placed one-off. A blind stalker with big ears in a dark cave isn't a designed creature: it's what dark caves, senses and bodies produce together. Build the rules and let the results surprise us.

The galaxy is generated from a seed, one system at a time when it's first visited. Each level of the hierarchy decides what the next level can be: region picks star classes, a star picks its planets, a planet's type picks biomes, and biomes pick creatures, resources and points of interest. Where a place sits in the galaxy therefore predicts what kind of place it is, and players learn to read the map.

&#91;embedded content: world generation · 7 levels, galaxy to POI\]

**Galaxy**

- Reference scale: 20,000–35,000 stars in a disc about 500 light years in radius, plus nebulae, double stars and small satellite galaxies.
- Same seed, same galaxy. A system is generated only when someone first visits or probes it, then saved; stars nobody has visited or probed cost nothing.
- Faction territories are painted over the regions; the gaps between them are unclaimed space.

| Region | Character | What it's for |
| --- | --- | --- |
| The rim | The arms' quiet, backward tips: low-tech trade only, survivors and wildlife the main dangers, Vharn scouts and outposts later | Waking, surviving, the first ships |
| Faction space | Friendlier factions and civilisation: self-contained faction bases as hubs, ships and stations; pirates near the rich worlds of the middle arm; Husk signs further in | Trade, hubs, the mid-game |
| The war zone | The front between the friendly factions and the Vharn: brutalised, scarred worlds, marauders, Husks, pirates, unchecked Hollow blooms | The hard middle |
| Vharn space | The heart of the Dominion, holding back Husks pouring in from the core | Late game |
| The core | Dense old stars round the central black hole: unexplained phenomena, precursor robots and finds, expedition forces and researchers; in the deep core, precursor ships, Husk worlds, and anomalies on the ground and in space | Endgame expeditions |
| The accretion disc | Worlds in the disc of the supermassive black hole: the weirdest and most dangerous of all | The end of the road |
| Mid-galaxy voids | Few stars, long gaps between them | Tests fold drive range and fold crystal reserves |
| Periphery and satellite galaxies | Exotic, unclaimed, far from help | Late-game discovery |

**Zones**

Everything is zoned: each place below is its own self-contained zone with its own save records. Players feel one continuous galaxy because each destination is streamed in ahead, not because the world is one piece.

| Zone | What it covers | How you get there |
| --- | --- | --- |
| System space | The space around a star: the sun, its bodies, belts and stations, and the deep-space sites a scanner marks between them (owner, 1 Dec) | Warping in from another system, or warping from a planet's orbit to a target picked on the map (owner, 4 Dec) |
| Planet orbit | The space around one planet: its rings, nearby wrecks, stations and asteroid fields | In-system warp, or flying up from the surface |
| Moon orbit | The same for each moon, including every moon of a gas giant | Flying out from the parent's orbit to a near moon, one within about 58 km that stays in its parent's orbit world; in-system warp to any farther one, and flight holds at the orbit world's edge (owner, 7 Dec: "Maybe we should drop far moons. I seems like an extra needless complexity", then, of two ways, "Yeah, 1") |
| Gas giant orbit | A gas giant's rings, its storms seen from above and its moons; gas giants have no surface | In-system warp |
| Surface | A landable planet or moon: a flat map that wraps east-west and crosses the poles like a globe, with no edges or walls, up to 64 × 32 km | Descending from orbit |
| Deep-space site | A wormhole mouth, nebula pocket, derelict field or other anomaly away from the planets | Warping to it once it's been found |
| Cabin | Everything aboard a ship or base, in its own private world | Resting on it or being mostly enclosed by it |

- **Seams:** the destination starts loading as soon as a transition is likely (nearing the atmosphere edge, or a warp or fold spooling up). Surface to orbit is streamed in ahead and cut to visibly, with nothing covering the switch (owner, 22 Nov: "There is no shroud"; 17 Nov: "a visible cut is fine"). Only a warp or fold arrival sits behind its tunnel, which lasts until the destination is ready, so a slower PC gets a longer tunnel, never a freeze.
- **Landing:** you come down where you crossed into the atmosphere; to land somewhere specific, fly over it in orbit first.
- **Wrapping like a globe** (owner, 6 Dec, choosing Planning's option A after "The sky map should reflect the players position on the globe"): crossing east brings you in at the west, and crossing the north edge brings you back in at the north edge, half the map's width round, heading south (the same at the south edge), as going over a pole does. So you can travel forever in any direction with no walls, and the sky is true everywhere: polar day and night, and 12 hours round once over a pole. Both edges are polar, and the cold band runs on over each pole. Polar caps (owner, 13 Dec, after Empyrion's pole level): a band at each map edge where the ground blends to one level plateau at a height set per world, the same all along the edge, so the crossing meets matching ground with no seam; its surface the world's own polar ground; no places, roads or infrastructure planned in it, and no building there. Unlike Empyrion's bare caps, each is decorated a little: the world's own polar dressing (ice ridges and spires, wind-carved drifts, frost-split rock, the odd frozen wreck), placed by position on the globe so both sides of the crossing show the same pieces (owner, 13 Dec: "No building there. We can do one better than empyrion by being able to decorate it a bit, I think."). Crossing stays free, as in Empyrion since its Alpha 8. The land settles to the plateau gradually through the whole band, and a haze thickens toward the pole to bring the view in: snow, dust or mist on worlds with air, pitch black on airless barren ones (owner, 16 Dec). Until root-fix-tasks.md T2.10 lands, the map wraps north to south like a torus.
- **Seeing other zones:** from orbit you see the real surface below, and from the surface the real moons and planets overhead, drawn from the same generator.
- **What crosses:** players, every ship and everything aboard cross between zones, NPCs riding along included (owner, 1 Dec). An NPC ship crosses only between two zones that are both in play, or when it carries anything of ours (owner, 25 Nov; ARCHITECTURE.md 2c); otherwise it breaks off at the edge. Shots stop at the boundary.
- **Gameplay zones are data:** each zone carries tags (region, star class, danger grade) and a list of circles (NPC territory, POIs, player bases, no-spawn areas). The encounter director, the map and content gating all read the same data.

**Star classes** decide which planets, resources and dangers a system can hold. The mix is flattened from reality for variety: red dwarfs are about 28% of stars, not the real 76% (owner, 7 Nov). Within those classes, stars use the full stellar classification for variety (owner, 25 Nov): every subclass (G2, M4), luminosity classes (dwarfs, giants and supergiants), white dwarfs, and brightness varied about ×0.6 to ×1.6 within a class. Rarer kinds are placed by region or as a system's notable feature.

| Star | Typical bodies | Rare materials | Danger |
| --- | --- | --- | --- |
| Yellow and orange dwarfs | Temperate, arid and ice worlds | Few | Low |
| Red dwarf | Close, often tidally locked worlds under a big dull sun | Uncommon ores | Low to medium |
| Brown dwarf | Dim, cold, sparse; ice moons | Little; quiet systems | Low |
| Blue and white giants | Large hot worlds, barren metal worlds | Starsilver | High radiation |
| Protostar and young star | Lava and nascent worlds, molten moons | Emberite | High |
| Dying star (red giant) | Scorched and lava worlds | Emberite, gold | High |
| Dead star (white dwarf) | Dead worlds, irradiated ice | Fold crystal | Medium to high |
| Pulsar | Irradiated debris, crystal fields | Fold crystal | Very high |
| Black hole | Accretion debris, ancient derelicts, precursor sites | Unique materials | Extreme |
| Binary stars | A mix of both stars' bodies, double sunsets | Mixed | Mixed |

**Space geography and anomalies**

Real astronomy gives the galaxy its landmarks, and a few science-fiction anomalies add the strange. Each one changes how a place plays, not just how it looks.

| Feature | What it is | How it plays |
| --- | --- | --- |
| Emission nebula | Glowing gas where stars are born | Coloured skies and shorter sensor range; young stars and emberite inside |
| Dark nebula | Cold dust that blots out the stars | Near-blind navigation; pirate hideouts and Husk ships |
| Reflection nebula | Dust lit blue by nearby stars | Calm and beautiful; rich survey data |
| Supernova remnant | The expanding shell of an exploded star | High radiation, rare and exotic materials, shattered planets |
| Pulsar | A spinning neutron star sweeping beams of radiation | Pulses arrive on a steady beat; move between the sweeps |
| Magnetar | A neutron star with a crushing magnetic field | Magnetic storms knock out shields and scanners for a few seconds |
| Black hole | A gravity well inside a thick, swirling accretion cloud, with jets from its poles | The cloud is the destination: a fast-streaming debris field on the same field system as rings and belts, and you match its speed to work inside it (owner, 22 Nov). A slight pull toward the centre, dangerous if you aren't anchored; toward the inner radius, with a cockpit warning in the IMPACT warning's look, ticking damage to every block and everyone aboard, rising until it is deadly, unless a precursor shield module protects the ship and its cabin. The jets are very hazardous and radioactive. Inside the cloud, a deep space scanner only reaches nearby places (owner, 2 Dec) |
| Binary and trinary stars | Stars orbiting each other | Double shadows and sunsets, shifting temperatures, mixed planet types |
| Globular cluster | A dense ball of ancient stars near the core | Many short jumps, old civilisations, precursor sites |
| Rogue planet | A planet with no star | Pitch dark and frozen, lit only by its own geology; unique finds |
| Protoplanetary disc | A young star's ring of dust and debris | Asteroid-rich, meteor showers, emberite |
| Comets and asteroid belts | Ice and rock in orbit | Mining and salvage; debris tails to fly through |
| Ice and gas giants | Huge worlds with rings and many moons | Moon systems, ring mining, storms visible from orbit |
| Wormhole | A natural tunnel between two distant points | A shortcut across the galaxy: some stable, some shifting or collapsing, some one-way |
| Gravity anomaly | A pocket where gravity fades or points the wrong way | Floating rocks, debris you can walk up, impossible terrain |
| Fold scar | The wound left by an old warp accident | Warping is cheaper here, but strange things leak through |
| Ion storm | Space weather drifting through a system | Static on scanners, draining shields, a light show from orbit |

- **Starting on the border:** every game begins on a border world at the far tip of a spiral arm, out at the galaxy's rim. The arm funnels players inward along its length toward the galactic centre. The whole galaxy map is visible from the start: every star is on it and can be picked. A system shows only its star and region until it is visited or probed; its worlds, moons and belts appear then (owner, 4 Dec). POIs and wrecks stay undiscovered until found: they reveal in proximity and stay marked once discovered, on the shared map for everyone. Until something is found, the radar's place markers show only the player's bunker, and it shows what the map shows (owner, 6 Dec); markers that would be on the HUD "will now be marked on the radar instead" (owner, 4 Dec). A handheld scanner, free to make in the suit from the start, pings distant POIs and ore deposits: pings mark the radar for 30 seconds and then time out (owner, 15 Nov). Beyond the bunker on its own world, the radar's place markers show the player's structures, their bag, their own map marks and found places and deposits, plus a scan's results while they last (owner, 17 Nov). A place or deposit is marked on the radar and the map only once the player has actually been near it. A marker can also sit on the thing itself in the view, at its place in the world, with its distance (owner, 9 Nov 2026). Core structures have their own scanner block in tiers 1, 2 and 3, each covering a wider area (owner, 4 Dec: "Tier 1, 2, 3 scanners. They cover a wider area"); any tier fits any core structure. The rim has no factions but Vharn scouts and outposts (later); travelling coreward, players start encountering the rest.
- **Maps:** the Tab menu's Map section has four levels: a world map of the planet you're on, the high orbit map round it, a system map of its star's bodies, stations and known wrecks, and the star map of every star in the galaxy. High orbit is its own place: its objects don't appear on the world map, and the world map doesn't appear in high orbit; the high orbit map shows the central world and its moons as undetailed objects (owner, 4 Dec). Every star is visible and pickable there from the start (owner, 4 Dec). A fold still reaches only as far as the fold drive's range and the refined fold crystal aboard allow: "Both warp and fold materials need to be refined into fuel before they can be used". The world and system maps mark only the places that have been found, and everything marked is shared. M opens and closes the map, as well as the Tab menu's Map section (owner, 26 Nov).
- **Wormholes** sit somewhere in a system's space, unmarked until someone finds them, but they always leave clues. The stars visibly warp around a mouth, so a sharp-eyed pilot can spot one from far off. A system scan picks up the gravity disturbance as a bearing and rough distance. A survey probe fired from the galaxy map flags an unknown anomaly before anyone jumps. Signal leads, Kessari relay spires and traders selling rumours point the way too. Once found, it's marked on the shared map for everyone, and players warp to the mouth from the map. A stable wormhole links two systems both ways for free; an unstable one collapses after a set time or number of passes and can strand a crew on the far side (section 14).
- Anomalies are shown on the map once found, and their effects build up before they hurt.
- Real features follow real rules where that makes the game more interesting, and bend them where it would be dull or unfair (no instant spaghettification).

**Planet archetypes** (each with 2–4 variants; sizes vary in four classes as in Empyrion: 8 × 4 km, 16 × 8 km, 32 × 16 km and a rare 64 × 32 km, with a giant's moons in any class and other moons smaller than what they orbit (owner, 22 Nov); a start world rolls its size like any other (owner, 9 Dec); most ranges top out around 500 m, with the highest peaks reaching about 900 m through the cloud layer, still below orbit)

| Archetype | Signature landscape | Key hazard | Signature resources | Life |
| --- | --- | --- | --- | --- |
| Temperate (meadow, rainforest, plateau, dark-sky) | Rivers, forests, oceans, cliffs | Night predators | Common ores, wood | Grazers, big predators, insects |
| Arid (dunes, canyon, oasis) | Mesas, canyons, oasis lakes | Heat, thin air, sandstorms | Silicon, magnesium | Burrowing worms, nests |
| Ice (glacier, hot-spring, crystal desert) | Glaciers, steaming springs | Cold, no air | Ice, cobalt | Ice beasts |
| Swamp (mire, fungal forest) | Fog, giant fungi, bogs | Toxic air | Biomass, rare plants | Slimes, swarms |
| Alien | Strange-coloured flora, crystal growths | Toxic air, odd weather | Unusual plants and crystals | Bizarre fauna |
| Barren | Craters, dust plains | Vacuum on its smaller sizes, radiation | Iron, cobalt | None; Vharn outposts |
| Barren metal | Metallic plains, spires | Vacuum on its smaller sizes, heat; heavy gravity only on its larger sizes | Gravium, starsilver | Guarded deposits |
| Lava (volcanic, lava ocean) | Lava lakes, ash fields | Extreme heat, meteor showers, fire rain | Emberite, gold | Aggressive heat-adapted fauna |
| Nascent | Broken young crust | High gravity, up to 5 g on its largest sizes; hover vessels fail | Rich mixed ores | Few |
| Ocean | Island chains, deep trenches | Little dry land | Fold crystal in deep water on its high-gravity sizes | Sea life |
| Irradiated ice | Glowing ice sheets | Radiation | Fold crystal on its high-gravity sizes | Mutated fauna |
| Dead world | Ash plains, ruined cities | Radiation, cold | Salvage | Husks and mutants |
| Gas giant | Not landable; rings and many moons | Storms, radiation belts | Ring ice, moon ores | None |
| Moons (rock, ice, desert, lava, forest; these kinds need air or tidal heat, and an airless, unheated moon is barren, section 8) | Mostly small, with gravity from their size, often rich in one or two ores | Varies | One or two specialities | Few |

A base world type is what a world physically is: its temperature band, its air (none, thin, thick, toxic) and its surface (rock, ice, ocean, metal, gas). The archetypes above are their families, and solar-systems.md section 4 lists the types by position. Everything that is an event or an overlay is a theme any type can carry: storm, shattered, cryo-fire, petrified, autumn tilt, tidal lock, rings, meteor pelting, drowned, graveyard and terraced farm. A world is one type plus any number of themes (Planning's proposal, agreed by the owner, 4 Dec). Being a giant's moon comes from its orbit, and low and high gravity come from size alone (section 8).

**Variety rules** (what stops the world types from looking like six)

1. **Archetype + variant + themes.** Every planet rolls any number of physical themes that change both the look and the play: tidally locked, ringed sky, perpetual storm, giant flora, crystal fields, glowing nights, shattered moon overhead, ancient battlefield.
2. **Distinctness test.** Each archetype must differ from every other on at least three of: terrain shape, palette, sky, flora, fauna, hazard and resources.
3. **Terrain stamps.** Hand-sculpted features (canyons, arches, sinkholes, craters, cave mouths) are stamped into procedural voxel terrain, so landscapes have landmarks, not just noise. Biomes come from temperature and humidity; some archetypes have generated cave networks. Players can dig, but only within strict limits (section 10).
4. **Every system has something.** Each system rolls at least one notable feature: an unusual body, an anomaly or a set piece. Systems are full ones, with at least 8 worlds counting planets, gas giants and moons. Gas giants have many moons, and a starting world can be one of those moons, with the giant filling its sky.
5. **Quiet worlds on purpose.** About 10% of planets are deliberately empty and beautiful, so finds elsewhere feel earned.
6. **No start-system guarantee** (owner, 9 Dec: "no special treatment for starter worlds"). The start system is rolled like any other: besides its start world, which is non-hostile (section 19), it may have no other habitable world, ice neighbour, asteroid field, high-gravity world or trading station. Like every system, it still holds what a Flight vessel, a warp drive and a fold drive need, by mining or salvage (owner, 9 Dec: the one rule for every system; section 10).
7. **Orbits vary too.** Orbit types include empty space, asteroid fields, ice rings, debris fields, stations and nebula fog (about 1 orbit in 5), plus comets and broken moons.

**Continents, biomes and rivers**

- Planets form continents and oceans first, then biomes from temperature, humidity and altitude. Biomes meet and blend along their borders, so one continent can run from desert into forest into tundra.
- Rivers run from high ground to the sea, with riparian biomes along their banks: reeds, wetlands, denser life and easy water.
- Marshes, bogs and swamps form where flat ground, water draining in, moisture and warmth meet, never placed (owner, 16 Dec).
- Banks follow the world's life, warmth and wetness and the water's speed (owner, 16 Dec): mud where the water is slow, gravel or rock where it is fast, each world's own waterside plants where the water is slow and the bank low (tall, dense reeds on some, something else on others), a strip of grass and trees by the water on dry worlds with life, glowing moss or spore marsh on worlds with alien life. Water with alien life in it glows faintly.
- Single-biome worlds still vary their terrain with mesas, canyons, dunes, craters, plateaus, cliffs, sinkholes and ridges, so an ice world is never one flat sheet.

**Themed planets and exotic locales**

A few planets are exotic places. Storm, shattered, cryo-fire and petrified forest worlds are themes any type can carry, fungal deeps belong to fungal worlds, and glass deserts, bone fields and ruin worlds are features a suitable world can carry. A theme only biases odds and contents, so nothing overrides the terrain. They're rare enough to feel special and hold the exotic materials (section 10).

| Theme | What it looks like | Known for |
| --- | --- | --- |
| Glass desert | Plains fused to glass by some ancient weapon, cracked and gleaming | Voidglass |
| Storm world | Endless lightning storms over charged rock spires | Stormcore |
| Cryo-fire world | Methane lakes and ice that burns blue at the vents | Rimefire |
| Shattered world | A planet broken into floating continents and drifting debris | Low-gravity island hopping, rare salvage |
| Bone fields | Giant fossils of something that once lived here | Dig sites, unique finds |
| Fungal deep | Glowing fungus forests in collapsed cave systems | Rare organics, Husk sightings |
| Petrified forest | Stone trees a kilometre tall over a dead floor | Hidden ruins among the trunks |
| Ruin world | Endless city ruins under ash | Precursor vaults, unique materials |

**Weather**

Weather comes from each world's facts, never its type (owner, 15 Dec): what each kind needs in air, water, temperature and gravity; wind from a per-world field of belts, pressure, terrain and rain shadow; drifting high and low pressure systems carry it. The sharper hot and cold meet, the stronger the storms born there, so such a band is a world's stormiest; hurricanes are born over warm sea (owner, 17 Dec). The "Where" column below is its first draft, until that job lands.

| Weather | Where | What it does |
| --- | --- | --- |
| Clouds | Every world with air | Layered skies and shade; cloud cover is visible from orbit |
| Rain and monsoons | Temperate, swamp and ocean worlds | Cut visibility and solar output; monsoons bring days of downpour |
| Fog | Swamp, ocean and cold worlds | Hides the horizon; things appear close before they're seen |
| Snow and blizzards | Ice worlds | Faster cold drain, low visibility, slower movement |
| Dust storms | Arid worlds | Visibility near zero, strong wind, solar output cut |
| Lightning storms | Storm and temperate worlds | Strikes high points and exposed ships with no warning: no charge, glow or countdown, only the hit |
| Fire storms | Lava and scorched worlds | Burning debris rains down; heat drain |
| Hurricanes | Ocean and temperate worlds | Sustained winds that push players and vehicles |
| Tornadoes | Temperate, arid and storm worlds | A moving vortex that lifts players and vehicles into the sky and flings them |

**Precursor Arcs (very rare).** A Precursor Arc is a vast artificial band left by the Precursors, spun for gravity: players land on its inner surface, gravity pulls outward from the band's centre, and the sky shows the band arching overhead into the distance. Arcs need their own generator path (a band that wraps along its length) and hold unique Precursor technology and exotic materials. How the rims work, how rare they are and what guards them are still to settle.

**Fallen worlds.** A post-apocalyptic world theme: nuclear blast craters with glassy floors and warned radiation, ruined cityscapes, bunker networks, wreck-strewn highways, scrap forts and artifacts from before the fall. It comes in two strengths. Nuclear waste worlds were hit everywhere: glassed plains and crater fields, dead grey forests, ash skies and radioactive dust storms, cities flattened outward from ground zero, radiation zones that need protection, and wildlife changed by it. Other worlds only show evidence of a blast or a few: a single crater with a ring of flattened ruins around it, shadows burnt onto surviving walls, a dead zone fading back into normal land with distance, and a radiation warning at its edge. A nuclear crater is on the scale of a moon's craters, with ground zero in the city it hit: around it the city is flattened outward, from foundations and the stumps of towers near the rim to standing ruins farther out, and it stays dead and glassy. Orbital bombardments and other wars leave many more craters of every size, in lines and fields round their targets and fronts, and older ones fill with grass, shrubs and trees. Few war craters fall in open water, and a war never makes a world cratered or airless; natural crater fields belong only to airless or barren bodies (owner, 8 Nov). **Roving gangs** belong to no faction and are always hostile. They drive scrap vehicles (buggies, trucks, gun bikes), patrol the roads between POIs, chase the player, and hold camps and forts with loot but no core.

**Worlds that fell only lately** (owner, 8 Nov; reworked 1 Dec: no world is mid-collapse). Rare worlds, a few in every hundred, were hurt by the galactic collapse, held on, and fell only lately because of that damage: weeks to a few years before the sleeper arrives, against a century or two everywhere else. The cause can be as ordinary as a slide into barbarism or civil war; it needs no Husks or invasion. Every world has one **time since the fall**, and everything reads it: wear, overgrowth, power and lights, who holds places, and the dressing. A freshly fallen world is the aftermath, never the fall in progress: buildings close to intact with fresh damage, burnt-out blocks, barricades and sandbags still standing, bodies, luggage and vehicles abandoned mid-road, little moss or rot, and some places still lit. Survivors and gangs hold what's left. Live action on any world comes from its factions ("Factions and the people on the ground"), never from a world falling while the sleeper watches, since a world freezes when nobody is there.

**Rock formations.** Worlds have dramatic stand-alone formations that work as natural landmarks, and each world picks its own mix and colours. Buttes and mesas rise from skirts of scree, with bands of strata showing how they weathered. Others include jagged spires and volcanic necks, fluted columnar towers, hoodoos balancing cap stones, clusters of banded beehive domes, huge smooth lone rocks, cliff-top pulpits over water, natural arches and rock striped in vivid colours. Crystal worlds break the rule of natural curves, with sharp angles, faceted ridges and glass-like surfaces that catch the light. They're ideas drawn from real geology, not copies of real places.

**Gravity anomalies.** Nothing floats anywhere on a world except inside a gravity anomaly (in 0 g, in open space or aboard with the core's gravity off in space, loose things drift; that's not floating), and an anomaly must always be unmistakable, or it will read as a bug. It has a clear edge and a visible cause, its sound reaches the player first, everything inside moves (rocks slowly rising, turning and drifting, dust streaming upward), and the player's own body feels the pull change on stepping in. Anything that hangs still, or floats with no sign of why, counts as a bug.

**Celestial bodies are real.** The sun, moons, gas giants and rings are objects in one system, never sky decoration. At any moment each one stands in the same direction, at the same size and in the same phase, whether the player is on the ground, climbing, crossing or in space. Each is lit by the true sun, so it shows its real phase, a world's shadow falls on its moons and a moon's shadow falls on the ground, and its lighting is the same when it hands over from sky to real (owner, 15 Nov). Night on the ground is the world's own shadow, as a moon's shadow is an eclipse (owner, 8 Dec: "Shouldn't night time be treated as a shadow?"). Only the air changes how it looks. Nothing vanishes, jumps or gets re-placed at the crossing, and one source of truth gives their positions over time. No moon moves faster than 50 m/s against its planet (owner, 15 Nov), so a ship can always catch one. A moon close to its giant keeps its place and runs slower than its true period. Planets keep their own speeds round the star. The body whose reach a ship is in holds still as its frame, and everything else moves round it. The stars are the same: every celestial body is a place with a position relative to everything else. The starscape is drawn from the galaxy's real catalogue, seen from where the player is, so every star in the sky is one they can travel to, and it shifts correctly when they jump. Nebulae in the sky are real regions of the galaxy with systems inside them that the player can go to; from within one, it fills the sky around them. Solar systems are real too: a star's class and brightness set its habitable zone, and a planet's type and climate follow from its orbit, so temperate worlds sit in the zone, hot worlds closer in, ice worlds and giants further out, with rare exceptions a world's theme can explain. Every neighbouring world seen from a planet's sky is in its true position and can be flown to. Orbits are not one flat plane (owner, 22 Nov): most planets lie within about 7° of the system plane, about 1 in 10 outer worlds up to 20° and a rare wanderer up to 40°; moons within about 10 radii of their parent stay near its equator, in its ring plane, farther moons spread up to about 30°, and about 1 in 10 far moons are captured, steeply inclined or retrograde. Nothing is painted on.

**Sun size.** Suns are drawn about three times their true size at the distance ruler, about 1:12,400 in all (solar-systems.md 6), from one data value, the same from the ground, climbing and in orbit (owner, 8 Nov: "Simply make it bigger"). Since distance follows world type, a scorched world has a big angry sun and an ice world a small pale one.

**Stars through the air** (owner, 2 Dec). Each system has one star sky, the same from space and from every world in it. How much of it shows from a world depends on how thick its air is and how brightly the local sun lights that air: from an airless moon it looks just as it does from space.

**Names by place** (owner, 2 Dec). A world is named by its star and its place counting out from the star (Sol 3), and a moon by its star, its world and its own place (Sol 3, 1). The start world is named the same way; nothing calls it "your world", because the sleepers have no world. The sleeper can rename any star, world, moon or marker from a map: clicking its name puts a cursor at the end of it, and Enter keeps the new name for good.

**The world map is a globe** (owner, 2 Dec). There is never a flat map of a world, only the globe, and the globe shows only the world itself. Zoomed in close, the same globe is the map of where you stand. High orbit is its own map level (owner, 4 Dec: "High orbit is its own place"). It shows what circles the world (moons, wrecks, stations), with the world and its moons as undetailed objects. Nothing in high orbit appears on the world map, and the world map doesn't appear in high orbit.

**One hierarchy, both ways.** Everything nests: the galaxy star map contains every star and nebula, a star's system map contains everything in that system, then high orbit, then the world. It works in both directions. From the galaxy you can drill down to any world in a system that has been visited or probed, and from any spot on a world you can step back up through each level to see exactly where you are. Every level reads the same real data, so the map, the sky and the places you travel to always agree. The galaxy map is a rotatable 3D map. It keeps every star but stays uncluttered: labels are off except the selected star's, with toggles for nearby names and route names (owner, 8 Nov). Lanes link every pair of stars within fold drive range of each other, in true 3D distance, out to several jumps, so players can plan routes through the network. Picking a star shows what's known of it and highlights the shortest route, with jumps, distance and fold crystal needed.

**Time follows position.** The sky depends on where the player stands on the map, because the map wraps a globe: travelling east moves the sun, the far side of a world is in night, and the poles have polar day and night. So a player can fly into a sunset or round to the day side. The game clock and people's routines stay on one global time. Worlds keep rotating and moving along their orbits as time passes, each at its own rate, so the bodies in the sky and on the system map shift over time.

**Flying in a system.** A typical warp takes about 20 seconds, 80 at worst. A warp goes to a target picked on the map ("Aiming a warp or fold", section 14): a body (its highest orbit), any marked location such as a POI, or a deep-space site a **deep space scanner** has marked (owner, 1 Dec): a vessel device that scans the system and marks its sites between the orbits (derelicts, fields, stations, signals) as warp targets, by the scanner marker rule, and a site once visited stays on the map. Space between the marked places is never flown as one continuous stretch. Suns and gas giants are real places they can never enter or land on, and black holes count as stars. A black hole's disc is flown into instead (see the Black hole row and "Black holes vary"; owner, 2 Dec). High orbit is as close as anyone gets to a sun or gas giant, as in Empyrion: a warp stops there, the body fills the view huge and detailed with no surface zone, and flying further in, the star's heat or the giant's winds push the ship back out with a visor warning; there is no heat damage and no crushing (owner, 22 Nov). Heat damage and cloud skimming may be reviewed later, once this baseline is built (owner, 22 Nov). At a giant, the places to go are its moons, their moons and its ring. A world of any size can orbit a gas giant or a star, a world orbiting a gas giant can have moons of its own, and moons are always smaller than what they orbit (owner, 22 Nov). A fold jump arrives in orbit of the destination's star, and a warp to a world arrives in its highest orbit (owner, 22 Nov). Any world can have rings, not only giants, but moons never do (owner, 17 Nov). Rings are debris fields of rock and ice, flown through and mined, on the same field system as asteroid belts: smooth bands from afar, tumbling rocks up close (owner, 22 Nov). Past the frost line they are mostly bright ice; closer in, rock and dust, and dust rings are faint; a giant with several large moons keeps only small, faint rings. Worlds that can't be landed on yet stop at high orbit. Getting near them should be fun, but it can break the illusion, so the limits sit where a body still looks right up close, and they get tuned in play.

**Black holes vary.** A black hole is more than a hole that light bends round: each one is rolled from parts, so no two look alike (owner, 8 Nov 2026, with reference art kept locally). Its disc: a thin bright spiral, a thick churning vortex, or a dusty torus that hides the centre. Its jets: none, one or two, blue-white or green, straight or kinked, knotted along their length. Feeding: a companion star being stripped, its gas streaming into the disc, or a star torn apart in a swirl. Magnetic field loops arching over the inner disc. Never the familiar lensed look, a thin disc bent up over and under a black sphere: a black hole reads as a thick, dusty, churning accretion cloud round a glowing heart, with its jets, and that cloud is a place you can fly into and visit, with its gas, debris and derelicts (owner, 9 Nov 2026; reference art kept locally). They come in sizes: a small black hole has a small accretion cloud with planets orbiting outside it, and a supermassive one has whole star systems inside its accretion cloud. The heart at the galaxy's core is the largest, and the eye of the thing in the sky. Every black hole is its real size shrunk by the stars' factor, about 1:12,400 (solar-systems.md 6), so the core's is Sagittarius A* scaled to our setting. The core's black hole is a map of its own: you arrive at its disc and fold between the large objects in it. Every other black hole is a system like any star's (owner, 2 Dec).

**Temperature in space** (owner, 13 Dec). Out in space it depends on how far the star is and whether a spot is sunlit or shaded. At an Earth-like orbit, sunlit surfaces reach about 120 °C and shaded ones fall to −100 to −157 °C; further out both are colder, and closer in the sunlit side is hotter (falling, in kelvin, with the square root of the habitable distance h), all the way in to a star's high orbit by the game's own distances (owner, 19 Dec: "accurate but scaled to our world"): about 2,240 °C in full sun at a yellow star's. Shade gets no starlight, so it never warms closer in. The thinner the air, the slower the outside's heat or cold gets into a sleeper, one rule for planets, moons and space (owner, 19 Dec), so a spacewalk near home lasts many minutes and one beside a star seconds. Shade is anything between the spot and the star: a world, a moon or a structure. The same holds on an airless surface, and a world's air moderates it (owner, 13 Dec: "Atmospheric density effects the temperature"): every world has an air density, and the thinner it is, the nearer its sunlit and shaded ground come to the vacuum figures; thick air holds its climate's temperature steady through day and night.

**Space POIs.** As in Empyrion, POIs in orbit stay fixed in their orbit zone and don't circle the world, while worlds and moons move on rails. They read their parent world's type, themes, story, apocalypse and tech, so the ruins below and what hangs above agree. Cryo pods in POIs hold only corpses and never wake. The only pods that wake are the sleepers' own: their start pods and the cryopods they build (owner, 4 Dec). Rings and spinning hulls can turn as a look, but gravity is always core gravity, off when the power's dead. POIs don't replenish: what's looted or destroyed stays that way, except for a maintenance sweep of a planet or system long unvisited and far behind. Traders in a start system follow the same rule as traders anywhere (owner, 9 Dec).

**Deep-space sites** tell one of four kinds of story (owner, 8 Nov): part of this system's story, a story of its own, passing through from a real neighbouring star, or older than the collapse. A passing site's origin is a real star from the star catalogue, so its trail points at a star the player can find.

**The first step off the start world.** The usual route, not a guarantee (owner, 9 Dec): survive, build a vessel, fly to orbit, cross to a moon under thrusters, gather warp fuel and the materials for a warp drive (starsilver among them), then travel the system to a high-gravity world for fold crystal, a fold drive, fold fuel and capital ship components. That opens the stars. A start world has a moon, a vacuum moon in reach or a fuel deposit only if its system rolled one. Crashed ships (whose loot carries drive materials), derelicts and traders are other ways off. The start world is otherwise an ordinary world: it and its orbit can roll crashed ships and drive-bearing derelicts, radiation, faction ground and hostiles at the door, like any other, and the only difference is the bunker placed on it (owner, 9 Dec: "We can have crashed ships, radiation, and hostiles at the door, the only difference between are starter world and any other world is the bunker being placed on it"; the 1 Dec no-wrecks rule is repealed).

Every system has at least one dangerous high-gravity world, where fold crystal lies. High-gravity worlds have no cities as we know them, with skyscrapers (owner, 14 Dec: "I said it wouldn't have cities like we know it, wither skyscrapers"). Their cities take any combination of forms that suit the gravity, never one fixed style; places built from core structures, which have their own gravity, are exempt (owner, 14 Dec: "Literally any combination, why would you suggest limiting ourselves. As I've mention before POI's built from core structures that have their own gravity are exempt"). On light worlds (0.2 g) coreless buildings may stand taller than the 1 g maximum of 30 storeys (owner, 14 Dec: "Yes, taller"). High-gravity worlds may also have megastructures, which are exempt from the height cap with or without a core (owner, 14 Dec: "Exempt"), and massive crashed ships. Warp fuel is never marked on the map: it is found by going there. Living suns and gas giants are bigger than the largest world you can land on (a dead star keeps its true size on the 4 Dec ruler, so a pulsar is about 54 m across and a black hole smaller still), with bands, storms and spots but no surface (owner, 13 Nov).

**Mutagenic worlds.** Something got into these worlds' life (fallout, an escaped biolab agent, the Hollow fungus, or the touch of whatever caused the collapse) and twisted it. Plants grow swollen, tumorous and wrongly coloured, forests fuse into strange masses, and the wildlife carries growths, asymmetry and extra parts while still reading as real, dangerous animals. The mutagen is a warned environmental hazard, like radiation, that the suit protects against; it never gives the player ailments. Biolabs, quarantine zones and Hollow sites are the POIs that explain it, without ever saying it outright.

**Hollow blooms** (owner, 29 Nov). The Hollow shows as blooms: a small biome that appears on planets, a patch among the others. Anything that spawns inside one is Hollowed: the creatures and places the world would have there anyway, under the bloom. The Hollow is a coat of paint over everything in the patch, never blocks or props of its own, so the Hollow growth blocks (tendrils, pods, flesh masses) are removed. Ground, plants, rock, creatures and the places' surfaces turn near-black with fluoro pink glow, the look of the day-1 harvesting prototype's infested world: black-plum flesh, fluoro pink (#ff3cac) glowing tips, veins and pustules, and a pink tint to the fog and sky inside the patch. The patch has a hard edge, so it reads from a distance and from orbit. A rare Hollow world is the same biome at its widest, with blooms over most of the land.

**Patches of other biomes** (owner, 11 Dec). A Hollow bloom is one kind of a general rule: a world may carry patches of a biome from another world type or kind, such as a fungal stand on a temperate world or a desert band on an ice world. Inside a patch, its biome's ground, plants, rock and a local tint to fog and sky replace the world's own; each kind sets its own edge, and the bloom's is hard. What spawns inside takes the patch's biome. A patch sits where its climate would: sand on an ice world gathers toward the equator. On a tidally locked world the climate runs from the face to its sun instead of from latitude: desert on the day face, ice on the night face, and a narrow lush ring of jungle in the twilight band between (owner, 11 Dec).

**Swamp worlds.** A world type of their own, temperate or alien: mostly low, flat and waterlogged, with shallow pools the player wades through, deeper channels, mud, dead and drowned trees, and mist in the mornings. Solid ground is scarce, so bases go on the few rises or stand on stilts. Crashed ships sink nose-first into the bog and ruins stand half-drowned.

**Overgrown city worlds.** Some worlds were built over almost entirely, and flying across them feels like passing over an overgrown urban wasteland: ruined city to the horizon, reclaimed by nature. Streets are canyons choked with trees and rusted traffic, towers stand with forests on their roofs and their sides torn open, overpasses and skyways have collapsed across the blocks, and rivers run through flooded districts. Most of it is flavour; the POIs are the places inside it worth going into.

**The sameness world.** Very rarely, a world is the deliberate exception to variety: one identical white house, repeated on endless identical streets across the entire surface. It's eerie because everywhere else never repeats. It's the Husks' reality warping at its strongest, so like the other anomalies it's found only near the core, where the weirdest things happen (owner, 8 Nov 2026).

**The clone world** (owner, 26 Nov). A rare world type, beside the sameness world, where everyone is one person.

**World identity.** Every world has a character, not just a terrain type. One seeded identity ties together whether it was ever inhabited (most were; some never were), how advanced its old settlers were (not every place was high tech: frontier colonies of dirt roads, timber and diesel trains, up to high-tech worlds of maglevs and skyways), which factions hold ground there (many worlds have none), its terrain, its dominant POIs and their states, the traffic in its sky, its weather mood and a signature landmark, so each world is remembered for something: a sunken swamp world with a Reaver capital ship patrolling overhead, a glassed fallen world crossed by gang convoys, an ice moon where one observatory light still burns. Most worlds follow their type; a few break it, such as a world the wrong colour for its orbit, and these rule-breakers stay, with no fixed rate (owner, 26 Nov). A world is one type (owner, 4 Dec), and its regions differ by biome and landform: ice caps at the poles, a desert belt, swamp lowlands, a jungle equator, a volcanic region of lava fields, an alien crystal region where something landed, each region with its own places, wildlife and weather, blending at the borders. Regions sit where they make sense, never as a random patchwork: ice where it's cold (poles, high peaks), desert where it's dry (rain shadows, subtropical belts), swamp in wet lowlands and river deltas, and fire along the hot equator: lava fields and active volcanoes there and on rifts and hotspots elsewhere. Active volcanoes are landmarks you see from far off; they smoke, and they erupt with warning, sending out lava flows and ash fall.

**Where colour comes from** (owner, 8 Nov). Natural colours (sky, ground, water, rock and plants) come only from the world's star, air, soil, minerals and life, never from its theme. Made things (paint, roofs, signs, cloth, vehicles, lights and faction trim) take the world's rolled palette, which the story tilts but doesn't fix, and the fall and age fade and dirty it. At most a faint tint reaches the haze or grade.

**More of a world's story, later** (owner, 26 Nov). Every world will also roll who ran it, its building culture, the moment it fell, what's still running, terraforming, day length and seasons. This comes later and stays simple where possible: it is set dressing.

**Landforms.** A few worlds are one landform throughout (a planet of dune seas, an endless ice plain), but most combine two or more. Their land is divided into regions, each with its own landform, placed where it makes sense and blended at the borders: mountain ranges and alpine peaks along old uplifts, rolling hills and foothills below them, wide flat plains and open steppe in the interiors, sprawling deserts and dune seas in dry basins, mesas, plateaus and canyon country, badlands, river valleys opening into deltas and marshes at the coast, lake districts, waterfalls where rivers meet escarpments and cliffs, cliffs and beaches, fjords on cold coasts, and island chains. Flat and open ground is as common as rugged ground, so a world has room to build, drive and fly low, and the dramatic places stand out because not everything is dramatic. The landform also shapes the wildlife: each region's creatures are adapted to its ground, such as herds and their hunters on plains and steppe, climbers and cliff-nesters in the mountains, burrowers and sand-swimmers in dune seas, and waders and ambushers in deltas and marshes, so crossing into new country means meeting new creatures.

**Landscape mixing** (owner, 26 Nov). The shape of the land and the look of the world are separate choices, so any landform can stand on any world type: canyons and mesas on an ice world, rolling temperate hills on a fungal one. The archetype gives the look (palette, ground, flora and sky), and its landform odds are a lean, not a limit. Worlds with no liquid get dry forms of the water landforms: dry beds, salt flats and frozen deltas. Wildlife still follows the landform.

**What Empyrion's worlds teach** (owner's research and reference shots, 29 Nov, checked against the game's own files):
- **A type reads by its look, not its shape.** A world's landforms come from its physical facts (air, liquid, temperature, activity, gravity) through one table of what each landform needs, never from its type (owner, 15 Dec). Empyrion reuses a few terrain families across most types (temperate, snow, alien, ocean and dead worlds share the same hills, rivers and mesas; lava and hell worlds the same ground) and tells them apart by ground colour, one tint carried through sky, fog and ambient light, liquid colour, and flora. Some types are nearly a single colour grade. Clouds take the tint too, with a night colour of their own.
- **One sea per world:** its level, its share of land to sea and its liquid (water, lava, acid, methane) are one record. A lava sea is the same sea in another liquid, and hover, swimming, heat, glow and the view from orbit all read that one record.
- **Stamps combine by add, subtract, highest or lowest,** not only by blending, so a mesa lifts low ground to a level top without spiking the peaks inside it.
- **Each stamp lists the world sizes it may appear on,** its tries scale with the world's size and land share, and it has overlap rules (with its own kind, with others, with anything, or none). A biome can own stamps that only appear inside it.
- **Each world picks its humidity and temperature maps** from a shared set, rather than taking them from its type.
- **Climate bands from physics** (owner, 15 Dec): a world's climate comes from five causes, so variety comes out of physics, never paint: its orbit (distance and star) sets its base temperature within its type's range, so far worlds can be all ice and close ones all lava; its air sets how far temperature swings from equator to poles (thin or none: big swings; thick: evened out); its axial tilt sets where the warm and cold belts sit and how fixed they are, biomes using the yearly average (steep tilt flattens or reverses the bands) until seasons come (26 Nov, later); its water and life set whether the swing shows as biomes (a dry, dead world like Mars shows only frost or ice at the poles, its caps); and its size sets each band's minimum real width, so a small world crosses fewer biomes rather than thin stripes. A temperate world runs from jungle to tundra; a world at an extreme of its zone can rightly be one biome. On a wet world with native life, ground too hot for trees is a rotted forest of fungus and dead trunks, and ground too hot for fungus is bare, with coloured bacterial mats round its water (owner, 16 Dec).
- **Small passes that sell the ground:** scree skirts at cliff feet; ridges bare and hollows gathering soil and plants (by the ground's curvature); lakes held above sea level in closed basins (crater and caldera lakes, with their own level); layers of material underground that differ by biome (low priority).
- **Gravity leans plant height:** heavy worlds squat, light thick-air worlds tall. A lean only; giants stay giant.
- **More flora, some of it dangerous, some of it huge** (owner, 1 Dec). The flora module rolls far more kinds than today, and two new groups from the same module:
  - **Predatory and dangerous flora:** plants that snap shut on what steps in, grab and drag with vines, sting, burn with sap, puff toxic spores, or open pits that swallow. Each strikes through Harm like anything else, has its tell before it strikes (a twitch, a rattle of pods, a scent, a swelling), and can be cut down and harvested. Animals know them and walk round; their size and kind follow the world's climate and air, and they are commoner the more alien and hostile the world.
  - **Mega flora:** trees, fungi, stalks and growths hundreds of metres tall, standing alone or as giant forests, their trunks and caps landmarks seen from afar and from orbit. They stay under the 1,060 m cap, are solid and destructible like every tree, and fall in pieces when felled.

**Tech level comes first.** World generation starts with a world profile, taking ideas from the Traveller tabletop RPG's world profiles (ideas only, with GalHack's own names): whether the world was ever inhabited, how many people lived there, the size of its old starport, its main trade (agricultural, industrial, mining, research and so on), and two tech levels, in rough bands rather than fine steps.

- **The pre-collapse tech level** is how advanced the place was before the fall. It decides the old world: which POI families, ruins, infrastructure, vehicles and decorations appear.
- **The post-collapse tech level** is how advanced the people living there now are: survivors, settlements and any faction holding ground. It decides their settlements, gear, vehicles and defences. The two are independent: survivors often live several levels below the ruins around them, while a high-tech place can stand on ruins from a lower level, such as a faction's base built over a town from our own modern-day level.

The bands are low (pre-industrial and industrial: timber, stone, carts and animals, rail, diesel, mines and mills; frontier or regressed colonies), mid (modern: highways, airliners, computers, nuclear power) and high (the game's own level, the tech players build: hyperspace, teleporting, cloning, grav vehicles, fusion, spaceports, maglevs, skyways, arcologies, space elevators). Beyond those is the incomprehensible: dimension-hopping ships and impossible things, glimpsed only rarely and never understood. It's not a band, so no world's ruins or people are built from it, and it's seen more often nearer the core. Neighbouring worlds can differ widely, because colonies developed unevenly; the old starport's class sets what its spaceport ruins are, on tiers inspired by Traveller's starport classes (our own wording): class A, a great port with terminals, yards that built starships, refined fuel and orbital stations; class B, a large port with yards for smaller craft and refined fuel; class C, a working port with basic repairs and raw fuel; class D, a poor one with little beyond a fuel depot and a few pads; class E, a frontier field that's just a marked landing area and a beacon; and none at all on some worlds. A world has one primary starport of its class; it may have more, even many, but always one main one. On exodus worlds, where it looks like as many people as possible tried to leave at the end, one major port is surrounded by many scrappy improvised ones: makeshift pads and launch fields, half-loaded ships, evacuation camps, and roads jammed with abandoned vehicles all leading toward them. Many of these worlds are nearly empty now, with that evidence of a once-huge population and little else: scattered survivors, outposts and frontier bases at most, or a scrappy town whose small starport is simply a flattened clearing where trading vessels set down.

**Infrastructure.** Worlds that were once inhabited are crossed by what's left of their infrastructure: highways, roads and tracks, railways (lines, stations, sidings, depots, viaducts and rail tunnels), bridges, tunnels and underground roads, pipelines, power lines and landing strips, in varying states of decay (cracked and buckled, buried by sand or snow, overgrown, flooded, bridges with fallen spans). Infrastructure isn't a POI, but it serves them. It's laid out logically between the old places (highways between cities and spaceports, roads branching off to towns, mines and bunkers, tracks out to remote outposts), it follows the land the way engineers would build it (gentle grades, curves no tighter than the road's class allows, switchbacks only on dirt tracks up hills, bridges over rivers and ravines, tunnels through ridges; no sharp or right-angle bends anywhere, corners rounded even in town, and no power pole ever standing in a road (owner, 8 Nov)), it matches the world's tech level (dirt tracks, timber bridges and diesel railways on frontier worlds; highways, maglevs and skyways on advanced ones), and it leads players toward POIs. Faction bases have their own infrastructure, kept in good repair (patrolled roads, landing pads, defence lines, supply routes), often old roads patched up and put back into service, so a route's condition tells you who uses it: maintained near faction bases, crumbling where nobody has driven since the collapse, and roving gangs drive the old roads. Below ground, old towns and cities keep their own networks, laid out under the streets above: sewers and storm drains, drainage pipes running out to rivers and the sea, utility and service tunnels, and metro and subway lines with their stations, all walkable, dark and often occupied. A town's sewers come up at two or three entrances, never in a road. A town's underground is laid out as one joined network, and only a collapse may cut it into pieces (owner, 11 Dec). The old utilities are places too, matched to the world's old tech level: blown power plants (coal with its stacks and coal yards, nuclear with cooling towers and a breached reactor hall, fusion with its torus halls), dams and hydro stations, substations and switching yards, water treatment, sewage works and pumping stations, desalination plants, refineries and gas works, steelworks and cement works, quarries, landfills and incinerators, grain elevators, docks and ports, rail yards, telecom exchanges and data centres, radio masts, and wind and solar farms. Other old places that tell the collapse's story or stand out on the skyline come first among the rest: vast half-flooded cisterns, missile silos, evacuation camps abandoned mid-step, walled quarantine zones, stadiums used as camps, collapsed highway interchanges, open-pit mines, offshore drilling platforms, sprawling shopping centres with their car parks, and arcologies the size of towns. Colossal dead machines stand as landmarks (owner, 26 Nov; built later with the POI variety push): giant machines half-buried in fields, walkers stalled on highways, huge towers and spheres over farms, and rare landmark towers in high-tech cities. Power lines run only where they'd make sense (from power plants to towns, along main roads and railways, into sites that needed power), never strung everywhere. Wires and cables are always attached: power lines are strung between poles and pylons, sagging between two fixed points, and a line that's broken or attached at one end only hangs down from whatever still holds it, never floating in the air. How power travels depends on the world's tech. Low-tech worlds string wooden poles to the places that needed power, and modern worlds march steel pylons across the land. High-tech worlds add three more ways, mixed by age, so a high-tech world that grew out of a modern one keeps old pylons on its outskirts. Transmission dishes are relay towers on hilltops and ridges, each aimed at the next, carrying power in long straight hops to a receiver dish at each town or base. Receiver fields are wide fields of panels under a beam from a power station in orbit. Buried conduit runs as a line of access hatches and vent posts between substations, with no wires at all. On collapsed worlds some dishes are knocked out of line and point at nothing. Where a dish link or an orbital beam still runs, it shows as a faint shimmer in dust or rain, is deadly to fly through, and is always marked with a warning sign. Along with it come lots of abandoned houses, farmsteads, sheds, wayside stops and small ruins that aren't POIs at all, and abandoned vehicles (rusted cars, trucks and buses, often jammed nose to tail on highways where an evacuation stalled, rusted pile-ups on the highways, crashed flyers, airliners crashed in fields or abandoned on runways, trains standing derelict or derailed on their tracks), salvageable for scrap: flavour scattered along the roads and across the countryside, built in the culture of the region they stand in: weird and regular houses never mix, so a strange people's houses make their own towns and country (owner, 9 Nov 2026). They're also an early source of raw and primary materials: the Sleeper tool salvages scrap metal, wiring, glass, plastics and rubble from ruins and wrecked vehicles, a slow extra source beside mining, and each ruin runs out. Worlds that were never inhabited have none of this, and it's a big part of what makes a world feel abandoned and ruined. A world that had a million or more people before its fall has at least one city, and its layers decide what kind (covered, glass towers, overgrown, ash-dead, drowned, sinking) (owner, 9 Nov 2026).

**Sites and roads** (owner, 8 Nov). Towers and dense blocks stand only on firm ground (rock, clay or firm soil); sand, beaches and dunes stay open or get only light buildings on piles. A site has made ground between and around its buildings (yards, aprons, car parks, forecourts, service roads and paths) that wears with age into cracked slabs, broken asphalt with weeds in the seams, and rubble, never plain grass. A site's buildings are joined by internal roads and paths, and sites are joined to each other and to the road network. Roundabouts appear only where enough paved roads meet, a way keeps its class between junctions, ways meet near square, and a bridge stands whole from bank to bank or not at all.

**Region planning.** Before any POI is placed, the generator plans each region and what it was for: a town and the industry it lived on, farmland, wilderness. POIs, roads, rail, power and ruins are then placed to serve that plan, so a rail line ends at a depot, a plant feeds its town's power lines, and a sewage works serves somewhere, with empty land between places. The aim is a world that feels hand placed, with reasons behind what's where. Towns and places stand at any heading (owner, 15 Dec): a town's streets follow its ground, its water and the roads that reach it, never the map's axes, and its lots and places turn with them. Streets aren't always a grid (owner, 15 Dec): villages are laid along their roads, strip towns along their highway, and larger towns have a gridded core with curved loops and cul-de-sacs branching off it, by the town's kind and its world's tech.

**Who you meet shows the world.** The story, the fall and the era decide who lives there, and it should feel wildly different from world to world, in numbers you notice (owner, 8 Nov 2026). Each fall brings its own signature population: a lab agent let loose leaves the Changed, people twisted by it, roaming in packs, clumping around towns and inside places, with wary mutant settlements of their own and mutated beasts; a nuclear exchange leaves irradiated ghouls and mutant raiders; a machine uprising leaves patrolling robots; wars leave soldiers, militias and warlords; a contagion of rage leaves frenzied packs. These are their own kinds, not Husks, who stay the galaxy-wide threat. The story flavours them (a parade world's festival keepers in faded costume, a cult world's pilgrims), the era sets their gear and machines, and the animals follow suit: mutated on blighted worlds, feral stock on fallen farmland. Every combination should be something you haven't seen.

Robots appear on a world only if its old or current era was mid or high tech, and robots themselves are always mid or high tech: no clockwork robots and no clockwork style anywhere (owner, 10 Nov).

**Every world is dressed by its layers.** The story, the moment it fell, its marks, features and creeds leave visible dressing in streets, squares, houses and places: a parade world has bunting faded on every street, floats stalled on the highways, grandstands, dropped costumes and instruments; a plague world has marked doors and quarantine tape; a war world has two flags and sandbags. Built from parts and placed by rule, so a world tells its story before anyone is met. Flags, pennants and banners are cloth that moves in the world's wind, with their emblem painted into the cloth itself; signs and marks have their symbols painted into their surface the same way, while a symbol that is an object itself, like an emblem topping a pole, stays a model (owner, 30 Nov).

**World stories.** Most worlds roll a strong story from a large list (mass exodus, virus outbreak, nuclear war, raider wasteland, deadly flora and many more), which guides its region plan, its POIs and layouts, and what goes in them. This layer was once called the theme; it is now the story, so "theme" means only a physical theme. How a world fell is its own layer, the apocalypse (nuclear war, plague, famine, grey goo, invasion and many more), and even recovered high-tech worlds show spots of ruin waiting to be reclaimed. Mending worlds, partly rebuilt after the fall, show as dispersed high-tech places among the ruins, and hold both survivors scraping together an existence and mended high-tech places on the same planet (owner, 26 Nov). There are no spared worlds for now (owner, 26 Nov): ordinary lives at scale are too hard to show, so survivors scraping by is the norm; this may be revisited later. Who occupies a place is a separate layer: the same hospital can be overrun by bugs, full of zombies, a scavenger den, or silent and empty, with the story setting the odds. Occupancy is rolled once per place and kept with its seed, so an empty place stays empty on revisit; a place can carry a trace of an earlier group (a long-dead campfire) without a spawn, and deeper, more ominous places lean toward nests and mutants. A share of POIs break from the story, so nothing is certain. Memorable worlds come from combinations, not bespoke entries: a swamp world, plus a crash-site feature, plus a pirate presence overhead gives a swamp of crashed ships under a patrolling pirate capital ship, without anyone writing that world by hand.

**Where survivors settle follows the fall** (owner, 15 Dec). Survivors' settlements and faction bases are sited apart from the old world's towns, cities and places. Each fall decides where they settle: apart from the old sites (a nuclear war's bombed cities, a plague's infested towns), in them, or both. The old sites keep their own occupancy roll, so a bombed city stays a ruin worth raiding from the settlements outside it. This has a big part in how a world feels. Dungeons that come from the world's theme and layers stand where their kind makes sense (owner, 15 Dec): in the old world, out in the wild, or near settlements.

**Worlds remember their climate before the fall** (owner, 15 Dec). Like its air, a world keeps its temperature and water from before the fall beside today's. The old world was built for the old climate: a long winter's towns were built for mild weather and now have stove rooms improvised inside; a drought world has docks and bridges over dry riverbeds. Living things, weather and biomes follow today's climate. The change can go either way: where a toxic haze cleared once the old world's chimneys stopped, its sealed cities stand under breathable air, and people have partly moved out of them. A world terraformed before the fall keeps three states, its natural one, its terraformed one and today's (owner, 15 Dec): a roll decides whether it was terraformed, big worlds and worlds with native life resisting; after the fall the machines stopped and it drifts back toward natural, shown by dead atmosphere processors and weather towers, green grid strips beside dead ground, and sealed cities where the air has gone foul again.

About three settled worlds in ten have no story at all (owner, 8 Nov), and about one world in four rolls a second story for one region. Players never see a story's name, only its effects; names are for developers and the debug screen (owner, 8 Nov). Every inhabited world rolls one primary fall, and about one in three also rolls a smaller scar that struck one region, such as a blast crater on a plague world; never-settled worlds roll none.

**Keeping the cause a mystery.** Whatever caused the collapse should make players ask what happened here and what the story is, not announce itself. Most places it has touched look ordinary at first: the wrongness is small and easy to miss (a room that shouldn't fit, objects set out in a pattern, a meal left half eaten, every door opened from inside, a sound that stops when you listen). Nothing labels it and nothing explains it. Bright pink growth and neon creatures are a different, loud thing: they stay in the game as the rare Hollow worlds, overrun by fungal growth, rather than the way the cause shows itself in ordinary POIs. Growth on buildings appears only on Hollow worlds, or inside a patch of land the Hollow growth has taken: on a temperate world, for example, one rare splotch of ground and everything on it is overgrown, and the land around it is normal. These patches are rare, and on most worlds there are none. The wrongness comes from the Husks. They are mildly psionic, and the effect grows as they cluster and as an infestation deepens: faint near a few, strong in a deep den. Near them the radar's N drifts, shadows fall the wrong way, sound dies off, animals won't go near, and rooms don't fit the space they're in. These effects must read as deliberate, not as bugs: they build gradually as you approach, and several arrive together with a sound cue. The UI never labels them: at most it garbles subtly here and there.

**Decorations.** POIs are dressed with decorations that match their theme: tables and chairs, vending machines, desks and monitors, filing cabinets, beds and gurneys, weapon racks, bars and loungers, departure boards, ride cars, alien altars and much more, each set fitting its room (a canteen, a ward, an armoury, a resort bar, a terminal concourse). They're arranged as they were used (chairs round tables, desks facing screens, beds in rows): nothing tall stands in front of a window, a fireplace sits only at a real chimney stack, a focal wall is solid across its width, there's a 0.9 m walk from every door to each piece's use side, and furniture covers at most about half the floor (owner, 15 Nov), then left as the collapse left them: knocked over, broken, burnt, scattered or overgrown, by the POI's state. The collapse was a century or two ago, and time shows: forests have grown up through the ruins, timber buildings have fallen in unless sheltered while concrete, stone and steel stand as shells, vehicles are rusted hulks, and a few old machines still run on long-life power, eerily. Within that, things that rot fast (hay, food, crops, anything left out in the weather) are long gone or reduced to remnants, while sturdier things survive faded, dusty and worn (furniture, fabrics and paper kept indoors, treated wood). Metal left outside has rusted and plastics have turned brittle. Only sealed rooms, frozen worlds and airless places preserve things, and that's where the frozen moments are sharpest. As in Empyrion, decorations are deco blocks in the shared block catalogue, so players unlock and build with them too. Tables, toilets, bunks and the like are all built under one universal deco block rather than as separate build items: the player picks what it is from a gallery before placing it. The Portable constructor doesn't make it; Fabricators do once its node is unlocked. Broken and knocked-over versions appear only in POIs and Creative.

**Decoration is structure.** Decoration on a place is the building's own structure made visible (cornices, piers, buttresses, ribs, parapets), joined to the walls it grows from, never an object stuck on a face. Round things are built round: tanks, silos, stacks, cooling towers, domes and pad rings use diagonal and quarter-round blocks facing out, with real collision, so no outline is a stepped circle of cubes.

**POI themes.** POIs are a call to adventure: from a distance they make you want to go there, and up close they pull you deeper. They are usually themed by planet and place (archetype, biome, territory), with the occasional unusual outlier that doesn't belong there. The set is made of generated places, rare set pieces included, with lots of verticality above and below ground. Examples: old airfields, abandoned spaceports with derelict ships on their pads, abandoned research bases with sublevels, ominous multi-floor towers, city ruins, and deep basements that get stranger and more dangerous the deeper you go. Only places a faction owns have a core.

- **Wind is a simple force** (direction and strength) applied to players and vehicles: light craft drift, heavy ones barely notice.
- **Tornadoes are moving vortex volumes.** They wander at random and eventually wear out, and never seek the player: weather is an act of god, not an antagonist. Wind and tornadoes can't touch anything in shelter, and trees and wildlife are as vulnerable to them as players and vehicles are, so a tornado leaves a trail of destruction behind it. Inside, a lift force pulls players and vehicles up and around, then lets them go. What's lifted tips, rolls and tumbles rather than rising level, heavy craft tip only when the wind beats their mass, and a hover craft's levelling is limited, works only near the ground and loses to strong wind (owner, 8 Nov). Getting caught is dramatic and can kill: a fling and its landing hurt the player exactly as they hurt anything else, by mass and impact speed, with no special protection. The jetpack is the way out: it works while caught and flung, can fight free of a weak tornado's edge, and braking the fall with it cuts the landing damage.
- **Tornado limits** (owner, 8 Nov): a tornado crosses the ground at no more than 60 km/h; fast ones are short-lived and slow, meandering ones last longest. Heavy craft such as hover tanks and capital ships need hurricane force to move, and only the strongest tornado can lift one. A flung vehicle takes impact damage where it strikes, worse face-on than glancing.
- **Frost** (owner, 18 Nov). Below 0 °C the ground and the upward faces of grass, reeds, shrubs and tree tops whiten, more the colder it is and the longer it stays cold, and fade back as it warms, on every world.
- **Forecasts:** weather warnings need a Weather Forecast block, a researchable device placed on a core structure. They show on the visor only within the broadcast range of such a structure, or while seated in the command chair of one; attacks flash everywhere.
- **Weather hits are never telegraphed** (owner, 24 Nov). Lightning strikes and burning debris land with no lead-up: no charging glow or ring, no bolt before the strike, no countdown, no "incoming" message, no sound before the hit. The impact itself (flash, fireball, thunder) happens at the hit. The weather around it still shows (cloud, sky, storm sound, the forecast and the severe-weather warning), so you know a storm is on; you just never see a particular hit coming. To stay fair, the rates and damage are tuned to be survivable without a warning. Tornadoes are not hits: their funnel and roar stay. Creature attack wind-ups are a separate rule.
- Weather changes temperature, visibility, solar output and creature behaviour. The weather itself is simulated, on a coarse grid of each loaded world's air (owner, 18 Dec; decisions.md "The weather is simulated, coarsely"); clouds, rain and the rest are drawn from it, with simple forces, and there is no fine fluid simulation. Rain, lightning and tornadoes always come from visible clouds above them. Skies mix cloud types: happy puffy cumulus, streaky cirrus, flat grey stratus layers, and big angry dark storm towers. Weather is regional. Each world has its own weather settings (how stormy it is, how prone to tornadoes, how dry or wet), and within a world each region's land and climate decide what can happen there: tornadoes form and touch down only over broad open flat or rolling land in warm, humid, stormy conditions, never over high mountains and rarely over dense forest; water spouts form over open water; dust storms and dust devils over dry loose ground; blizzards on cold and high ground; fog pools in damp valleys. Storms and fronts move across the map, so weather is something you can see coming from one region into the next.

**Sky and sense of place**

- The sky shows the real system: neighbouring planets and moons hang overhead at their true positions and phases, gas giants fill horizons, rings cast shadows, and the star sets on schedule.
- **Shadows from several suns** (owner, 25 Nov): the brightest sun casts the main shadow, a second close sun casts a softer shadow of its own, and a third lights without a shadow unless the budget allows. Each graphics preset sets how many suns cast shadows; at the lowest, a second sun casts its shadow only if it fits the frame budget.
- **Night lights** (owner, 15 and 23 Nov). Lit places show at night from kilometres off as far points of light, lived-in places show from orbit as night lights on the globe and as light on the cloud base. There is no glowing dome over lived-in places (owner, 23 Nov).
- From space, planets show their real surfaces: continents, oceans, ice caps, deserts, cloud cover and Hollow blooms, drawn from the same generator that builds the ground. Large places and landmarks show on them too, in high detail (owner, 3 Dec; F63).
- **Clouds from orbit show the live weather** (owner, 26 Nov), for show: fronts, storm cells, dust storms and night lightning appear as they are below, so a player in orbit can tell what they're descending into. It matters most for gas giants (owner, 3 Jan 2027), where the weather is all there is to see.
- **Aurora:** at night, curtains and arcs of light with vertical rays fold slowly toward the map's poles, brightest low and fading upward. Their colours come from the world's air and its star's activity (green, red, pink, violet, blue, or stranger on alien air); they're more common on worlds with strong fields or active stars and never on airless ones.
- Natural palettes vary widely, with a physical basis (owner, 22 and 23 Nov). Sky, water, plants, soil and rock take their colours from the star's light, the air's type and thickness (from the world's size), the ground's minerals and the world's life, never from the theme, and nothing global greys or saturates every world. One model of the air serves the ground sky, the globe's air seen from space, sunsets, clouds and the water, so they always agree. The seed's elements decide how vivid a world is: some are wholly earthy, some keep today's default look, some are wholly vivid like 1970s paperback covers (red water, blue grass and a green sky can all happen), and many mix them part by part, such as earthy cliffs by a red sea. Candy worlds, vivid in every part, are fine as long as they aren't the norm. Airless moons keep a deep grey base with strongly tinted light and shadow, never sandy yellow (owner, 23 Nov). Each archetype still has its own soundscape (section 5).

**Wildlife**

One flora module is the source of every plant: each world rolls its own species, shaped by its climate and air, changing by region, and each tree kind rolls its own height range, every tree a height within it with trunk and canopy in proportion, young and old mixed (owner, 11 Nov). One bestiary module is the source of everything that moves: all critters, beings and robots come from it, so wildlife, people and machines share the same generation, bodies, behaviour and spawning rules. Every planet generates its own wildlife, so the variety never runs out. Generated creatures should come out as cool, menacing monsters and believable animals, never goofy or cute. Bodies fit their environment: no snakes or reptiles on ice worlds, where shaggy, woolly, fat-layered creatures are at home, with scales and thin skin on hot worlds. Senses come from the bestiary too: sight depends on how dark it is, so shadow and night hide the player and a torch gives them away. Some creatures and peoples see better in the dark, some hunt by echolocation, and some track by scent, carried on the wind. Mutation is a bestiary layer that applies to anything alive, people included: survivors on worlds with radiation or a mutagen come out changed, from mild growths or odd skin to monstrous, and occupancy decides whether they're friendly townsfolk, raiders or feral. Mutation can give people and creatures a vomit attack that shares the creature spit attack, coloured from the body's own chemistry (owner, 26 Nov). Not everyone in the galaxy is human: before the collapse it was a mixed-species galaxy, so the bestiary also generates alien peoples, varied in body plan, with the same roles, gestures, voices and outfits as humans. Their survivors live everywhere the old civilisation did, often side by side. Human appearance clusters by population rather than mixing evenly: a settlement mostly shares the look of its founders, with variation, outsiders and more mixing in trade hubs. Appearance is never tied to role, faction or behaviour: villains look like their own people, and no people looks evil, since a tusk or a beak shows where a people lives, not how it behaves. Raiders and other hostiles stand out only by decoration that changes the silhouette (shoulder spikes, a made crest, horn caps, tail blades), and by posture and gesture (owner, 8 Nov). People and animals vary in body too: heights, builds and ages, with differences between the sexes, and species can show their own dimorphism in size, colour or horns. Height and build follow gravity: people and animals are shorter and heavier-built on high-gravity worlds and taller and lighter on low-gravity ones. Giants stay giant, and people's height caps never apply to animals (owner, 13 Nov). Heavy and light worlds also have kinds of their own (owner, 19 Dec): great floaters, flatbacks, long-arms and shallows giants on heavy worlds, moon striders and long leapers on light moons; creatures slow on heavy worlds, less than the sleeper, and leaps follow the pull. People follow the same rule: survivors wear outfits that suit the hazards and the local temperature and humidity of the region where they live (owner, 8 Nov): humid heat, dry heat, wet cold and dry cold each dress differently, and rainy regions add rain gear, furs and layers on ice, wraps and shades in deserts, suits where the air is bad.

| Body plan | How it varies |
| --- | --- |
| Walkers | Two to eight legs, long necks, armoured backs, stilt legs |
| Crawlers and slitherers | Segmented bodies, many legs, burrowing |
| Hoppers | Spring legs, inflating throat sacs |
| Fliers and floaters | Leathery wings; gas-bag jellies drifting on the wind, 3 to 6 m across on heavy worlds, with great floaters up to 40 m above them |
| Swarms | Insect clouds, skittering packs |
| Giants | Slow and enormous, sometimes harmless, sometimes not |
| Oddities | Walking plants, living boulders, crystal-backed grazers |

- Each creature combines a body plan with swappable parts (heads, jaws, horns, shells, tails, extra limbs, tendrils), proportions, skin pattern, colours and glow, plus a behaviour: grazer, herd, pack hunter, ambusher, scavenger, swarm, territorial giant or harmless oddity. Combination rules keep the results looking like real, dangerous animals: strong silhouettes, believable anatomy, and natural palettes with warning colours only where they mean danger.
- The bestiary also builds dinosaur, arachnid and mega-animal types, as bodies from the same one module (owner, 13 Nov). Pseudopods, crustaceans and tentacled critters join them (owner, 19 Dec), with more families and parts in research/new-animals.md.
- Wildlife stays where it belongs: land animals never submerge and float at most, aquatic animals spawn and stay in water, and amphibious animals hang around riverbanks and shores, moving between the two. POI corridors and rooms suit the building's purpose, and their sizes vary (owner, 26 Nov). Corridor widths have minimums, so a corridor is never insanely narrow: 2 m in low-tech places and 2 to 4 m in high-tech ones; above that, sizes vary. A house can be snug, while plants, factories and other big facilities sit at the large end, with main corridors as big as about 8 m wide and 6 m high, some about 10 m by 7 m. Ordinary rooms are 3 to 4 m clear (owner, 12 Nov), with taller spaces sometimes: lobbies, concourses and halls, such as malls, airport concourses, and apartment and hotel lobbies at 5 to 6 m. Narrow passages are the exception. A POI's creatures fit its spaces: small things in narrow passages, large things only where rooms and corridors give them room, and bodies never clip through the player or each other: every person and animal keeps a personal space by kind (people about an arm's length, more between strangers; herds spread loosely as they graze, tighter only when alarmed) and never overlaps (owner, 21 Nov).
- **Nobody stands on air** (owner, 21 and 22 Nov). A person or creature whose floor is broken or blown away falls under the world's gravity to whatever is below, takes landing damage by the same rule as the sleeper (a long drop kills), and paths on from where it lands. Anyone landing in deep water swims to the nearest bank they can climb and climbs out; shallows are waded, and heavy non-swimmers drown.
- **Personal space:** every person and creature has real collision. People pass on one side and wait or step aside in doorways, and the player can push people aside, by weight and stance, to get through a blocked door (owner, 8 Nov). Nothing passes through a collision shape, and shapes are the real ones, not boxes round them, so a small critter fits between a chair's legs or under a table; vehicle collisions stay on in creative too (9 Nov).
- **Life where it belongs, and plenty of it.** The game must still be a game: something is always going on (owner, 8 Nov 2026). Creatures and people spawn by place, not evenly. Herds and grazers on open grass, small critters in scrub and long grass, birds in trees and on cliffs, lots of passive fish in lakes, rivers and seas (none where the water is tainted), vermin and harmless wall-crawling bugs in every POI and in abandoned places that aren't POIs (in rooms, under rubble, in dark corners), wherever the world's climate permits insects, their size set by the air: small only in thin or oxygen-poor air, a mix up to big ones in dense, rich air (owner, 24 Nov); on frozen, airless or sterile worlds, swarm insects live only inside sealed structures, never in the open (owner, 26 Nov). Harmless insects are decoration (owner, 24 Nov: "Don't refill insects", "they're decorative"): placed, they wander and flee, with no refill, colonies or in-wall travel. More of them, and more aggressive ones, the darker it is: unlit interiors, basements, caves, deep inside a place and at night, where ambushers wait. Dark and underground spaces hold the most dangerous monsters and enemies, concentrated, whatever the place, and now and then an armed group. People appear where people would be: settlements and shanty towns, travellers on the roads, hunting parties in the wilderness, and scavengers working ruins by day, on real runs: they walk out to a ruin or wreck nearby, search it and walk home before night carrying salvage, real bodies you can meet, follow, rob or shoot, and what happens to them out there stays (owner, 21 Nov). Every surface ruin, whether a named place or not, has scavengers of some kind, people or small pack animals. Something worth noticing should turn up every few minutes wherever the player goes.
- **Flocks:** flying creatures move in flocks: murmurations wheeling over water and cliffs, long migrating lines crossing the sky, birds settling to roost at dusk, the whole flock scattering when startled or when an aerial hunter dives into it. They make the sky feel alive. Flying animals never hold still in the air: they fly forward or glide, and attack in swooping passes; only small hoverers on rapid wings hold still (owner, 26 Nov). Most of this is flavour life, closer to a particle effect than a creature: butterfly-like insects over flowers, gnats over water and fireflies at dusk near the player, and bird flocks high overhead. It has no AI or collision and can't be hunted, it's set by biome, time of day, weather and how livable the world is, and each world rolls its own colours and shapes.
- Lush worlds, with many trees and high life, also have plenty of passive birds flying about as real creatures, not only the far flocks (owner, 10 Nov).
- **Schools:** lakes, rivers and seas have their own life: schools that swirl and part around a swimmer, bigger hunters cutting through them, and the occasional large shape passing below. Schools flash and scatter when something strikes, so the water is worth watching, and wading into it is a little uneasy.
- **Day and night:** each species has an activity cycle: diurnal, nocturnal, or active at dawn and dusk. Outside its hours it rests in dens, burrows, roosts or nests, so the same valley feels different after dark, with different hunters out.
- **Underground:** subterranean creatures live in caves, tunnels and mines. Many crawl on walls and ceilings, drop from above, but never slip into cracks or walls: small creatures flee in the open (owner, 18 and 24 Nov). Cave creatures and enemies never spawn beside or behind the player, and repeat spawns are capped (owner, 26 Nov).
- **Darkness:** caves and sealed interiors are pitch dark without a light and never lit by the outside; daylight falls off from real openings.
- **POI creatures:** every place has something, by its state (owner, 10 Nov): a lived-in place its people, an abandoned one scavengers, squatters, vermin and animals, an infested one its creatures, and dark interiors their monsters, with a floor for each family; a place standing in a Hollow bloom is Hollowed, and so is the life around it in the bloom. Life fills places only where the air allows it (owner, 26 Nov): on worlds with air every place has at least vermin and crawling things, and on vacuum worlds places are lifeless until vacuum fauna exists (later). POIs have their own creatures, with a look and behaviour that suit the place: lurkers in dark rooms, prowlers that roam corridors, ambushers waiting on ceilings and behind doors (never in vents or walls; owner, 24 Nov), and the most dangerous things in the deepest levels, worse with depth. The aggressors met underground and indoors stand between a child's height and a person's; insects can be plentiful but are passive by default, decoration that doesn't refill (owner, 24 Nov), crawling on walls, floors and ceilings and scattering, and nothing builds nest structures; the aggressive enemies are drawn from many body plans, never one insect kind (owner, 9 Nov 2026). Not everything there hunts the player: some creatures just subsist in the place, grazing on moss and fungus or picking at scraps, and the POI's predators hunt them, so each POI is a small ecosystem you can watch before you're noticed. Derelict ships, crashed on the ground or drifting in space, have their own lurkers: creatures that den in holds, ducts and engine rooms and defend them. Infested POIs are overrun. Every ambush is telegraphed (a sound, a shadow, scratching inside the walls), so it's frightening but fair. Human enemies fight with some sense, for the groups near the player: they take cover behind blocks and wrecks, one pins the player down while others flank, they fall back when hurt or their leader drops, call nearby allies, and shout and aim visibly before firing. They use buildings, too: a sniper on the top floor of a ruin, a lookout at a window, raiders lying in ambush in the ruins by the road (named places or not), people living in and moving through interiors, routing round the furniture.
- **Creatures are only where they could get** (owner, 30 Nov). Every kind has a way of moving: it walks (stairs and ramps), climbs (ladders and shafts too, having grip), clings (any wall or ceiling) or flies. Every way between a place's rooms says what it is: a stair, a ramp, a ladder, a hatch, a shaft or a drop. A creature is placed only in rooms its way of moving reaches from the place's ways in, as the place stands now; a collapsed stair cuts off the floors above it for walkers. A long-bodied hunter keeps to the ground floor and the rooms its stairs reach, and a loft behind a ladder holds a climber, a clinger or vermin. Shrinking a kind to fit a room is for size variety only, never the answer to a kind that doesn't belong there.
- **Kinds made for places** (owner, 30 Nov), each a body plan of its own with its own wide variety of parts, sizes and behaviours, never one creature: **upright hunters**, two-legged and long-armed, about a person's height, that move through cluttered rooms, climb ladders and open doors by hand, so they look like they could get anywhere a person could; **clinging ambushers**, person-sized, waiting on ceilings and over doors and dropping with their tell; and **tentacled horrors**, radial bodies with no clear head that pull themselves along on tentacles and can climb and cling. They follow the weirdness rule below like every kind: tentacled ones are common on alien worlds and rare but possible on familiar ones.
- **A wider pool for everything** (owner, 30 Nov: "the pool is actually quite small"). The bestiary's base forms (20 surface, 4 for places) are too few; the variety push widens the forms, parts and behaviours for all wildlife, not only places.
- Weirdness rises with how alien the world is. Temperate worlds get near-familiar animals; alien, swamp and themed worlds get bizarre ones; anything in a Hollow bloom is a Hollowed version of the local fauna.
- A creature's first attack is always a telegraphed lunge or charge that can be dodged (section 15).
- Creature strikes land only on contact, after a short, readable tell: jaws open on the lunge and snap shut when they reach you, megafauna with the right legs stomp (the ground shakes, with a deep, loud thud), horned ones charge, and heavy tails swipe (owner, 15 Nov).
- Bodies drop what they are (owner, 9 Nov): animals leave meat and hide, and sometimes rare parts that traders pay well for; machines leave iron bar, wire and circuit boards; people leave what they carried.
- **Discovery card:** the first time a player meets a species, a brief card shows its name, icon, form, size and planet without blocking play (section 6). The codex records it and who found it first, and scanning a creature (hold Q) shows its card at any time.
- The variety comes from parts and settings on a small set of reliable rigs, so animation stays smooth (guiding rule 1).

**No spawning near bases.** No creature spawns or respawns within a radius of any base (a structure whose core is in base mode), measured from the structure's edge so bigger bases get bigger zones. Creatures already outside may still wander in, and invasions still reach bases. The radius is a data value.

**Space creatures (rare).** Space has its own rare fauna, built the same way: drifting grazers in nebulae, hull-clinging leeches on derelicts, creatures in gas giants' upper atmospheres and, very rarely, a huge void leviathan. They reach the player as encounter-director events (arrivals near players, never spawned inside a place) and signal leads, and drop rare, exotic and sometimes unique materials. Creatures of open space are weirder than anything on a world (owner, 22 Dec): forms with no planet's logic; those met inside a contained hulk stay closer to ordinary life.

## 5. Points of interest, ships and visual style

Points of interest (POIs) are generated, never fixed templates: each type has rules that build a new layout for every spawn. Variety comes from three multipliers: rules over parts drawn from shared faction kits, several states per place, and a rarity ladder from common sites to rare set pieces. Rarity matches the resource ladder, so a rare POI is where rare materials come from.

**Tone of places**

Structures are ominous and mysterious. There are never any written logs or dialogue (owner, 26 Nov), because they can't be generated and would repeat endlessly across a galaxy this big. Places, objects and behaviour show everything, and nothing is told. Signs, labels and interface text are fine, and the codex and discovery card hold only generated facts (section 6). Most places hint at a dark history the player pieces together without being told: scorched barricades, abandoned meals, sealed doors with something behind them, whole cities in ruins under ash. The game never explains it all.

**Signs.** Signs and labels are mostly iconographic, in the spirit of the bold pictogram signage of 1970s and 80s sci-fi: plain symbols in the approved set (owner, 26 Nov): a red frame on every sign, the field colour as one of nine category codes, and 0 to 3 pips for severity, for pressure, airlocks, gravity, radiation, hazards, medical, storage, life support and so on. They carry meaning without language, which suits a galaxy with countless spoken dialects: a symbol reads the same on every world. Throughout the setting, ideas are carried by symbols wherever possible: official signs, survivors' traveller marks, faction sigils and deck markers. They're placed from real room data, so a warning means what it says, and the player learns to read them. They go wherever a warning would really go: stencilled on walls and hulls, and hung as plates on fences of chain link, brick, wire or barbed wire, always properly fixed. Old plates hang at a tilt, not square-on, and sometimes by one corner, so their angle shows their wear and age. The set may be expanded later. Signs wear with the time since a world's fall.

**Marks and sigils** (signs set, 7 and 8 Nov). The four survivors' marks for "something wrong here", left where Husks have warped a place and at other anomalies, stay unexplained in game: no label, no tooltip and no codex entry. Each living faction has its own sigil, on doors, hulls and territory, and a faction that takes a ruin stencils its sigil over the older signs. The Husks have no sigil of their own: they are not that sort of race. Their signs are survivors' marks and official signs: a "something wrong here" mark, regional "Husks here" marks, Hollow traveller marks, Husk and Hollow hazard signs, and screening signs (owner, 8 Nov). The final picks are in docs/signs.

**Lights.** Every light block and light deco has a colour and an animation the player can set: steady, slow pulse, flicker, strobe, or a slow fade between two colours. POIs use the same settings to set mood and tell their story: a red pulse over a sealed door, a fitful flicker in a dying corridor, a warm steady glow in a lived-in camp.

**Far lights.** After dark, lived-in places show from far off as points of light and a town's glow. No pillar of light stands over a POI at night, and no place throws a beam of light straight up into the sky (owner, 18 Nov: they read as pillars of light).

**Alerts use symbols, not sentences.** The HUD doesn't explain things. A weather warning is a silhouette of its sign with a timer to its left, and no description. Being attacked flashes a silhouette icon at the left of the screen: the animal icon for creatures, the people icon for people. There's no alert sound for an attack: the icon, the damage vignette and the attack's own sounds are enough. The game never pauses while a menu is open, so every menu, including the Tab menu and the Esc options menu, stays see-through and keeps showing attack and weather icons. Other alerts work the same way: a level-up is one quiet line in the suit's readout at the lower left, never a banner (owner, 8 and 9 Nov). There are no on-screen instructions or explainers, including at the cryo emergence: the player works things out from the world.

**Where alerts sit** (owner, 8 Nov: "Line up the warning along the toolbar row, to the far left of it"). Alerts line up along the toolbar row, at its far left, each with its own sign, in the same place on the HUD and over every menu. While a menu is open they move to its header strip, so they never cover menu content. They stay there when the radar comes (owner, 4 Dec: "Keep weather notifications where they are currently"); only the item notifications move below the radar. Only real hazards warn: clear skies, cloud and fog give no alert, and an alert with no sign of its own is skipped, never shown as a generic "!".

**Ruins fit their world's air.** What people built depends on what they could breathe. A world has two airs (owner, 26 Nov): the air its people built under and the air now. Buildings follow the old air, and life and people follow today's, so a world whose air went foul keeps its open streets, with people in masks or nobody. Who lives there now is rolled per world, each equally likely: sealed settlements, survivors masked in the open ruins, or nobody (owner, 12 Dec: "All of those options are equally valid."). Open neighbourhoods, gabled houses, street markets and farms belong on worlds with breathable air. On airless, poisonous, lava and frozen worlds, settlements are sealed (owner, 10 Nov): domes, sealed habitat modules, buried tunnels, airlocks and pressure doors, so a ruin there might be a half-sealed dome with a breached panel, and rooms that hold air only until something fails, and a breached place takes the outside air. Transport there runs mostly underground, through transit tunnels, underground stations, buried roads, service ducts and maintenance levels linking the sealed buildings, with its own ecosystem living down there (owner, 10 Nov). A world's atmosphere filters which POI families and building styles can appear, alongside its story and tech level. People obey the same rule: on any vacuum world, planet or moon, survivors live in safe sealed interiors and anyone outside wears a suit. Nothing that breathes roams the surface, though robots can work outside and super rare space animals are adapted to vacuum. What matters is the air, not the kind of body: a moon with breathable air can be fully inhabited, with open towns and wildlife.

**Rewards everywhere**

- Every dungeon, base, ruin and POI holds a reward worth the trip: a loot room or cache scaled to its rarity and guarded to match.
- **Hidden rooms and false walls are for treasure** (owner, 13 Nov and 3 Dec). Hidden rooms stay, and false walls and ceilings hide loot caches found by breaking in. They are never scripted ambush points where enemies drop through a wall or ceiling (owner, 3 Dec: "something we wouldn't be replicating"). No room springs a triggered ambush either: every enemy is really there from the start (owner, 9 Dec: "Remove them, only real enemies"). Ambushing itself is fine: real enemies lying in wait and springing on the player stay (owner, 9 Dec: "Ambushing behavior itself is acceptable").
- Weapons turn up in loot by place and rarity, matched to the world's era: a pistol in a house drawer, rifles in police and military places, launchers deep in bunkers. People who die carrying a gun drop it (owner, 9 Nov).
- Any base, NPC-held or abandoned, can be taken: hijack its core, or destroy the core and place your own (section 16).

**POI rarity ladder**

| Rarity | How often | Examples | What it's for |
| --- | --- | --- | --- |
| Common | Several per planet | Abandoned mines, crashed shuttles, supply caches, Vharn outposts (later), Freeholder farms, small wreck fields | Feeds the core loop; quick to clear |
| Uncommon | One or two per planet or orbit | Faction outposts, research stations, excavation digs, trading posts, Kessari villages, pirate hideouts in asteroids | Standing, trade, mid-tier loot |
| Rare | About one per few systems | Dungeons, fortresses, heavy capital ships, ghost ships, repairable derelict stations | Boss rooms, unique-material chances, capture targets |
| Unique | A handful per galaxy, placed by the seed | Expedition set pieces (below) | Long-range goals that a whole server can share |

**POI catalogue**

| Category | GalHack examples | Where | What players do there |
| --- | --- | --- | --- |
| Wrecks and derelicts | Crashed shuttles, broken freighters, silent hulks with no power, ghost ships with ultra-rare crates, derelict stations that can be repaired and claimed | Surface, orbit, deep space | Salvage, loot, claim |
| Abandoned sites | Mines, factories, farms, failed colonies, mines that turn into dungeons deeper down | Most planets | Early loot, shelter, salvage |
| Faction sites | Dominion garrisons, fortresses, relay towers and mining facilities; Meridian stations and refineries; Ledger trading stations; Carrion Reaver havens hollowed out of ice asteroids; Kessari machine villages and relay spires; Freeholder settlements | By territory | Trade, fights, raids, capture; no scripted missions (owner, 4 Dec) |
| Dungeons | Underground labs, buried temples, a pyramid still guarded by its old defenses, infested freighters, corrupted outposts | Hostile and alien worlds; orbits | Multi-room fights, old defences and hazards that need no trigger (turrets still on the place's alarm, live wiring, rotten floors, bad air; owner, 22 Dec), a boss room |
| Ruins and digs | Excavations over bombarded cities, half-buried capital ships, graveyards, precursor shrines | Dead, graveyard and alien worlds | Unique materials, codex entries |
| Space features | Resource asteroid fields, ice rings, comets with debris tails, broken moons, nebula orbits, mining convoys with tug ships, distress beacons | Orbits and deep space | Mining, salvage, signal leads |
| Anomalies and spectacles | Crystal forests, floating rock fields, megastructure fragments, giant fossils, pulsar storms | Rare systems and archetypes | Discovery XP, survey data, screenshots |

**Expeditions** (rare, multi-stage set pieces with goals visible from far away). Each is a rare kind rolled from parts and placed by the seed, and its name is generated ("Nothing is bespoke", section 4).

| Kind | Where | The draw | Gate |
| --- | --- | --- | --- |
| Beacon trail | A dead region of burnt-out stars | Precursor beacons that point to each other, then to a vault | Long fold drive range; radiation gear |
| War-hive | A Dominion-held cluster | A Dominion war-hive fortress whose core can be destroyed or hijacked | Capital-tier fleet |
| Sealed gate | The galaxy's edge | A one-way ancient gate to a sealed cluster with its own archetypes | Advanced drive and a full fold crystal tank; no way back except the long route |
| Core graveyard | The black hole at the core | A graveyard of ancient derelicts in the accretion disc | A precursor shield module to go deep |

**How POIs are authored and placed**

- **Faction kits:** each faction has a shared block palette and module set, so every generated place reads as that faction at a glance.
- **Rules, not templates:** each place type is a set of rules over parts, so no two spawns share a plan. Old fixed site plans are redone from real proportions, scaled to our worlds: places keep the proportions between their parts, while what a body or a craft uses (rooms, doors, ceilings, hangar doors, pads) stays true size. Every redone place meets the redo standard (owner, 26 Nov): furnished interiors with no bare shells, places that never pop in, and an old plan deleted only once its redone type passes. An airport has a runway of about 500 m (400 to 600 m by world size) and the rest in proportion. Runways can meet at a T or cross as one paved intersection, and an airport has a real terminal, hangars, a control tower, a fire station, fuel, a general-aviation apron and car parks (owner, 14 and 15 Nov). High-tech worlds get spaceports, from small to large; medium-tech worlds, in their past or present age, get rocket launch fields and airports instead.
- **Roads inside a site** (owner, 13 Nov) are planned after its buildings stand: they run from the site's way in, where the world's road meets it, to what vehicles use (vehicle doors, loading bays, pads, aprons, parking, forecourts), and never end against a wall. A footpath, not a road, leads to each door people use.
- **Sizes** (owner, 26 Nov): wrecks and bases follow the Empyrion-study sizes, sometimes bigger. Derelicts run 60 to 150 m, with some about 270 m, on 4 m decks with corridors about 60% of the floor; stations run 60 to 190 m and planet bases 40 to 110 m. A held place has three defence rings.
- **States:** one place can spawn active, abandoned, infested by Husks, or ruined, with different loot, enemies and damage.
- **Dressing pass:** loot tables, damage and enemy rosters vary per spawn.
- **Mixed occupancy:** a place can hold two groups at once, rolled as a pair plus a relation that lays out the spawns and dressing: split by floors, a front line, one hunting the other, a wary truce, or a newer group sitting in an older one's place. Groups that would never share a map aren't paired, loot sits on the dangerous side, and the relation is kept on revisit, though a front line shifts when the player kills one side.
- **No flooded rooms for now** (owner, 26 Nov): today's water can't do flooding properly, so generated places get damp and mould only. Water inside comes only from the water model filling a basin, room or hole.
- **Placement rules:** POIs spawn by biome and by faction territory, with near and avoid rules (Vharn outposts near rich deposits; Freeholder farms away from Dominion garrisons) and counts scaled to planet size.
- **Faction POIs are mostly working sites, not forts.** A faction holds a variety of places: mines and refineries, research stations, comms relays and listening posts, supply depots, farms, shipyards and spaceports, and defensible sites that matter, such as SAM sites and air-defence batteries, or massive railguns aimed at the sky, and plain civilian places: a mall or market, apartment blocks, offices, a town square, with citizens going about their day and guards keeping order. Civilian places aren't hostile by default; shooting there turns the guards and the faction against you, and citizens flee rather than fight. Fortifications (garrisons, fortresses) exist but are uncommon. Every faction-held place has defenders and a core.
- **Factionless settlements:** survivors live in villages and towns of their own, built from the ruins, in them or apart from them as the world's fall decides, with no faction behind them. Some are peaceful and let players walk in and trade; some are wary, keep their guns ready and want you gone; some are angry and hostile. Each settlement's mood is its own, and shooting in a peaceful one turns it against you. Townsfolk behaviour is deliberately simple, just enough to give the impression of people going about their day: some rush between places, some man stalls, some wander about, others work at a bench or a garden, sit, or chat in pairs, and at night they go indoors to a bed, seat or spot of their own, still real bodies: nobody is ever hidden away, despawns while fleeing or in sight, or appears from nowhere (owner, 20 Nov). Outside town they can be preyed on by wildlife. Wild creatures avoid towns, and any that wander in are quickly killed, but towns keep their own animals: the odd stock animal, working animal or pet. Working animals belong to low-tech places, and stock animals to low-tech places and to farms of any tech level; elsewhere high-tech places have machines for that work, and at most a pet. They can appear on any once-inhabited world, start worlds included, alongside gang camps.
- **Domestic animals and mounts** (owner, 13 Nov): domestic animals are always found on farms and in low-tech settlements, pets in homes, and pack beasts with travellers and traders. People can ride mounts, getting on and off, and riders dismount to rest, trade or fight. Riding isn't planned for the player.
- **Gathering points** (owner, 10 Nov). People gather at a fire in a 44-gallon drum, a campfire, a market square, a well or water pump, a bar counter, a meeting hall or a shrine. They drift there by time of day (evenings round the fire, mornings at the well), stand or sit in a loose ring facing in, talk, gesture and warm their hands, then break off to their routines. A drum fire lights and warms the spot as a small climate source.
- **Wandering bands** (owner, 26 Nov): people wandering the land move as bands with a leader, whose stance comes from temper. A friendly band walks past calmly, a wary one holds its ground and warns with clubs raised but not aimed, and a hostile one closes in.
- **No repeats nearby:** the same layout can't appear twice in a system. Layouts the player hasn't seen yet are weighted higher, so the 20th planet still shows new places.
- **Map reveal:** each POI sets how far away it shows on the map. Some are landmarks visible from orbit; others are hidden until the player stumbles on them.
- **Regrowth:** POIs don't regenerate (owner, 8 Nov): what's looted or destroyed stays that way, common, rare and unique alike. The only exception is a maintenance sweep of a planet or system long unvisited and far behind.

**Lessons from community-built content in the genre**

- What players praise: content tied to star class and region, so the map hints at what's out there; zones that get more dangerous and richer moving in toward or out from the star; multi-stage expeditions with goals visible from far off; salvage-first graveyard worlds; scanning and survey side loops; leaving the start system for the first time.
- What players complain about: meeting "the same dozen" POIs everywhere; many planet types that look alike; empty unclaimed space; a punishing early game with too few hints. The variety rules (section 4) and the rules above answer each of these.

**Visual style**

Ships and structures follow 1970s sci-fi paperback art, inspired by Chris Foss: huge, chunky, asymmetric hulls with heavy industrial detail and oversized engines, painted in bold livery (stripes, chevrons, checkerboards, hull numbers) in saturated reds, yellows, oranges and blues, and dwarfing the landscapes around them. Human and machine designs stay closest to that look; the more alien the builders, the weirder and wilder their ships and structures get. The style is evoked, never copied: no reproductions of specific paintings.

Worlds take the 1970s covers as one of their looks, not the only one: a world's natural colours come from its star, air and elements (section 4), so it can be earthy, keep today's look, be wholly vivid, or mix them part by part (owner, 23 Nov).

Weather is realistic first: what it is, its shape and how it moves come from the simulated weather (section 4). John Harris's paintings are the inspiration for its mood, such as scale, haze and light, and must never override a realistic weather effect (owner, 2 Jan 2027). Not their colours either, which come from the world's own facts as above, and no painting is copied.

**Ships and structures by faction** (from most familiar to most alien)

| Faction | How alien | Shapes | Colour and markings | Signature ships and structures |
| --- | --- | --- | --- | --- |
| Freeholders | Human | Patched, ramshackle industrial; bolted-on modules | Faded livery, hand-painted numbers | Converted haulers, prefab farms and mines |
| Meridian Combine | Human | Clean, massive blocks; long spines and huge engine banks | Corporate stripes and chevrons in bright primaries | Frigates, refinery stations, colony arcologies |
| Ledger Exchange | Human | Bulbous freighters stacked with cargo pods | Colour-coded cargo, merchant banners | Container freighters, trading stations |
| Carrion Reavers | Human | Scrap-welded, mismatched plates, ram spikes, trophies | Rust, warning stripes, kill marks | Raider gunships, hollowed-asteroid havens |
| Kessari Clans | Machine | Modular repeating lattices, exposed machinery, perfect symmetry | Bare metal, glowing status lights | Walking work-machines, crawler rigs, relay spires, machine villages |
| Vharn Dominion | Alien | Segmented, insect-like, sweeping asymmetric curves | Dark carapace, glowing markings | Crewed war-hulls, hive fortresses, heavy capital ships |
| Precursor ruins | Ancient alien | Vast monoliths, rings and shells; cold geometric perfection | Stone-like surfaces, faint inner light | Megastructure fragments, vaults, shrines |
| Husks | Utterly alien | No ships of their own (owner, 15 Nov): Husk ships are hijacked vessels of any faction, keeping that faction's hull, overrun with Husks and wormy Husk meat: worm flesh, veins and masses grown through the decks; they raid by ramming, crashing into another ship and staying embedded in it so the Husks pour across (owner, 13 Dec) | The original faction's livery, fouled; sickly colours and light that looks wrong inside | Hijacked ships, infested derelicts, overrun stations. They fight by taking out a ship's engines, then ramming it to get Husks aboard (owner, 15 Nov). Worms stick out of the meat on a Husk ship's hull, and once it sets a heading to ram, they reach out toward the ship it's going for (owner, 16 Nov). A Husk wreck is the same: Husks wait inside, and under cover of darkness they also move around outside it. A Husk wreck in space blasts SOS signals to bait rescuers |

- **Rosters:** each faction fields a set of ship roles (fighter, gunship, hauler, miner, frigate, heavy capital ship). Each role comes in several hull variants built from the faction kit, and each hull can spawn pristine, damaged, derelict or infested.
- **Cargo outside the hull** (owner, 26 Nov): the Ledger Exchange and the Freeholders carry their cargo (and the Freeholders their fuel) outside the hull, in containers racked round an Exchange core or clamped along a Freeholder spine, so their interiors have little or no hold. Each container is its own thing on the rack: it can be shot off, dropped or cut free and looted.
- **Everything you meet is generated** (owner, 15 Nov): pretty much every vessel and core structure the player meets that isn't theirs is generated by rules in its faction's style (shapes, proportions, colour and markings, as in the table), never a stock blueprint. Stock blueprints are only the player's starting library. Generated ships are made from the same blocks and components as the player's, with what flying needs in the correct amounts (core, command chair, thrusters on every axis, gyros, generator, fuel, capacitor), sized by the same rules, so they fly only because their build lets them, and lose what a player would lose when a part is shot off (owner, 15 Nov).
- **Variety in every ship, inside and out** (owner, 16 Nov): "ideally, we'd have a lot of procgen variety in ALL ships regardless of size or faction, inside and out." Each faction has several body plans per size, and every roll varies its outer form and its interior (decks, corridors, rooms, fittings), so no two ships of any size look like copies. The rules are in `docs/ship-forms.md`. Rooms themselves are made by hand, a set for each faction, and the generator picks, places and dresses them (owner, 24 Dec; craft-design-rules.md 12); since 1 Jan 2027 rooms made by the generator are tried first, and these are the way back (decisions.md, "Generated rooms are tried first").
- **Interiors that work** (owner, 26 Nov): every ship, of every size and faction, is laid out as a working vessel, along its body plan. A hull's space is budgeted by its role first (a freighter mostly hold, a liner mostly staterooms, a warship mostly weapons, armour and crew, a carrier mostly hangar), crew size follows hull and role, and there are berths for every crew member and passenger. A carrier's hangar is empty on NPC ships (section 16, "Kept simple"), with room for the player's own craft once captured. Each ship has living quarters, operational areas (bridge, engineering, life support, and fire control, hangars or processing by role) and storage and drive spaces. Corridors reach every space, every hatch has an airlock, and the crew can reach every drive, tank and plant room for repair. It carries the player's own working devices (weapons, shields, generators, thrusters and the rest), so a captured ship works as it is. Every room has a purpose (a cargo bay, an engineering bay, the cockpit or bridge), and corridors are given shape cheaply: low slope blocks in their corners and a light on the ceiling, set flush, so no corridor is a bare box, and rooms are dressed the same way by their purpose (owner, 14 Dec). Fixed guns are placed so their kick balances out, turrets where they block nothing and see widely, and a base's guns are turrets only (owner, 14 Dec). Every device a person uses directly faces its user and sits where its job belongs (owner, 14 Dec): (fabricators, life support, replicators, cryopods, healing booths, consoles and the like) has its front, the decorated working side, facing the space a person stands in to use it, with that space clear and reachable, and it sits where its job belongs (its plant room, workshop, med bay or bridge), never turned to a wall, backed into a corridor, stuck in a doorway or left in a space it has no reason to be. Traveller's deck plans are the layout reference, for ideas only, with GalHack's own names and figures.
- **Silhouette first:** every faction is recognisable by silhouette at long range, before colour or detail reads.
- **A spaceship, not a sea ship** (after the owner's 16 Nov rejection of the first styles; docs/ship-forms.md): a ship starts from her faction's own arrangement and a few big shapes chosen for looks, which come before saved space (owner, 24 Dec: "Interesting ships are more important than wasted space"); her rooms and machinery are laid along it, and the hull is built close round them (owner, 24 Dec: "It reduces wasted space"); never a box round rooms with a style stuck on. Ships are built round a thrust axis with the drives at the stern and mass all round it: by default no flat keel, no deck with a tower on it, no waterline, and no obvious "up" when rolled, and the bridge sits in the nose, in a blister, in a sponson or buried inside. A decked hull with a high bridge is allowed as one form among many, never the default for every ship or wreck (owner, 11 Dec). The machinery shows: drive clusters, tanks, radiators, trusses, dishes, hangar mouths and cargo racks.
- **Players can build the look too:** large engine and greeble blocks, plus a cheap paint sprayer for livery, decals and detailing (section 11).

**Sound and music**

- **Space ambience:** slow, spacious synth and orchestral pads in the spirit of 1970s and 1980s science fiction, sparse enough to leave room for the world.
- **Haunting where it fits:** dead worlds, ruins, Husk dens, the deep void and precursor vaults get eerie, unsettling scores.
- **Every archetype sounds different:** wind, wildlife, distant thunder, creaking ice, the hum of crystal fields.
- **Music** doesn't react: it follows the game's themes, with atmospheric tracks by world type, and it doesn't change for discoveries, danger or combat. Music is generated in code (drones by world type, a different version for each world) or taken from open-licence tracks (section 22). Settings have master, music, effects and ambience volume, with master defaulting to 50%. Sound effects are generated in code or taken from open-licence sources (section 22); generated ones give every generated creature, weapon, machine and person its own distinct voice from its own parameters. People make generated wordless speech, murmurs, calls and shouts with no real words: each person sounds distinct and stays consistent, their voice carrying their age, gender and mood (owner, 11 Nov), and each world has its own hint of dialect in its sounds and rhythm. Voices follow what a person is doing: attackers shout, people at ease murmur, and frightened people whisper or cry. Inside POIs, whatever lives there stays quiet so it can surprise the player, giving itself away only through small sounds from out of sight: something knocked over, the skitter of feet, footsteps, a murmur of voices.
- **Sirens, weather and ship sounds** are part of the soundscape, not just alerts.
- **Radiation is heard** (owner, 1 Dec): "Radiation should be signalled to the player through geiger counter sounds, that intensify with background radiation". The clicks follow the radiation where the sleeper stands. It is sound only, with no text.
- **Ambient sound follows exposure** (owner, 9 Nov). Wind follows the local wind and exposure: loud on ridges and in the open, quiet in the lee and among buildings, howling at openings, muffled indoors and gone in sealed rooms and underground. Rain is heard only under rain falling there, fading toward a shower's edge, muffled under a roof, quieter in a cockpit and gone in sealed rooms, caves and underground.

## 6. Discovery mechanics and pacing

Discovery needs three things: tools that reach further as the player climbs, a record of what's been found, and pacing that keeps the next surprise close. The target is something new within about 10 minutes of travel on any world, and a new kind of thing at every stage of the ladder.

**Scanning ladder**

| Tool | Range (reference) | Reveals |
| --- | --- | --- |
| Eyes and HUD | Line of sight | Landmarks, creatures, nearby deposits (auto-revealed within about 500 m) |
| Handheld scanner | About 1 km | Deposits, buried caches, hidden POIs, nearby cores |
| Scanner block T1–T3 | 2.5, 6.25 and about 15.6 km, 2.5 times each tier (owner, 7 Dec) | Deposits and POIs across a region |
| Orbital scan | Whole planet, from orbit | Biome map, deposit types, POI count by rarity (not their locations) |
| Survey probe | One system, fired from the galaxy map | Bodies, archetypes, danger grade and any anomaly before the player jumps |
| Galaxy map | The galaxy | Star class, region, faction territory, danger grade |
| System scan | A whole star system, from a vessel's deep space scanner (owner, 1 Dec) | Deep-space sites, wrecks, anomalies and signals marked as warp targets |

**Knowing what's been found**

- The galaxy map shows every star from the start. Places start unmarked: visited places, revealed POIs and the player's bookmarks fill in the world and system maps.
- An in-game **codex** unlocks an entry the first time the player finds a planet archetype, creature, POI family, faction or anomaly, with its hazard signs. Meeting a new alien species or creature also shows a brief on-screen discovery card. Both hold only generated facts: name, icon, form, size, planet, first finder and hazard signs, never written lore or explainers (no written logs, owner, 26 Nov; section 5).
- **First discovery:** on a server, the first player to reach a system or unique set piece is recorded on the map.

**Rewards for finding things**

- First-visit XP for each new system, planet, POI family, creature and anomaly, scaled by rarity.
- **Survey data:** scanning anomalies and new worlds produces data that the Ledger Exchange and Meridian Combine buy. Exploring alone is a viable career.
- Codex completion milestones unlock cosmetic rewards (paints, decals, suit colours).
- Unique materials and the best gear exist only out in the world (section 7).

**Signal leads**

Procedural breadcrumbs point players at content: distress beacons, buried-cache signals found by scanner, faction transmissions, and precursor beacons that point to each other. A lead names a direction and distance, not an exact spot, so following one is still exploration.

**Pacing by stage**

| Stage | New things to discover | Main discovery tool |
| --- | --- | --- |
| 1. Wake | The local biome, the cryo bunker, first deposits, first creatures | Eyes, auto-reveal |
| 2. Foothold | Nearby abandoned sites, caches, the first Vharn outpost (later) | Handheld scanner |
| 3. Wheels | The whole planet: faction outposts, villages, dungeons | Vehicle scanner block |
| 4. Wings | Orbits, moons, asteroid fields, wrecks, stations, comets | Orbital scan |
| 5. Capital | New stars, new archetypes, anomalies, trade lines | Galaxy map, survey probes |
| 6. Frontier | Expeditions, unique set pieces, precursor ruins | Probes, signal leads |

**Pacing rules**

- **Ten-minute rule:** by hover vessel, a player on any non-quiet world reaches a notable POI or feature within about 10 minutes; on foot from a start, within about 3.
- **Landmarks pull:** big things (megastructures, broken moons, gas giants overhead, smoke from a crash) are visible from far away and draw players toward them. Worlds are composed for striking vistas, by rule rather than by hand: the land is shaped and the big things are placed so that the bunker's exit, the roads, ridgetops and coasts open onto views (a valley falling away to a sea, a mesa or volcano on the skyline, a ruined city or crashed hulk across a plain, the world's signature landmark lined up at the end of a road), with lookouts where the ground opens out (owner, 9 Nov 2026).
- **Danger is shown before travel:** every planet and system shows a danger grade (easy, medium, hard, extreme) on the map, so risk is a choice, not an ambush.
- **Rare finds are guaranteed, not lucky:** each system rolls at least one notable feature, and each region holds rare POIs at a set density, so a player who keeps moving always finds something.
- **Unique set pieces are fixed by the seed,** so everyone on a server can talk about, race to and share the same legends.

## 7. Progression structure

Progression runs on three tracks. **Character level** buys recipes through the tech tree. **Core mode and drives** open new spaces. **Exploration finds** supply the parts and materials that no recipe can make. A player can't climb the ladder on any one track alone. Early stages are short in play, though levels come slowly.

&#91;embedded content: escalation ladder · 6 stages, crash to frontier\]

| Stage | Player goal | Key builds and unlocks | Main threats |
| --- | --- | --- | --- |
| 1. Wake | Stay alive | Sleeper tool (gather and repair modes), suit fabricator, Portable constructor, hoverbike, survival replicator, air bottles, medkits | Exposure, hunger, wildlife |
| 2. Foothold | A safe, powered shelter | Base core, generator, capacitor, Fabricator T1, galley replicator | Night predators, first Vharn scouts (later) |
| 3. Wheels | Cover the whole planet | A Hover structure, hand drill | Vharn patrols, guarded POIs |
| 4. Wings | Reach orbit, moons and asteroids | A Flight structure, landing gear | Space pirates, hostile fighters |
| 5. Capital | A mobile base that jumps between stars | A Flight structure with a fold drive, shields | Faction warships, higher-danger planets |
| 6. Frontier | Master the deep galaxy | combat steel, advanced constructor, Hijack Tool T3, charged armor | Heavy capital ships, alien ruins, Husk horrors |

**Character level**

- **XP sources:** exploring, discovering (first visits to planets, systems and POI types pay a bonus), looting, crafting, fighting, mining and harvesting. Automated turret kills give no XP, so the player must be present to grow. A turret a seated gunner aims is not automated, so its kills are that gunner's. Building gives no XP: placing blocks or parts earns nothing (owner, 26 Nov).
- **Level cap and pace:** 25, with about 25 hours of play to reach it. Each level takes about 1.1 times as long as the one before (about 17 minutes to level 2, 79 minutes to 5, 3.8 hours to 10), following Empyrion's level ladder. Each level rewards skill points (below).
- **Tech tree** (owner, 4 Dec: "Instead of level bands, reward players skill points"): tabs for Structures, Tools, Weapons, Deco and Misc. Structures is one tree from the core (free from the start): the base block and its shapes come with the core, each plate material is its own node, and each device is a chain of tiers, each tier under the one below, with bigger parts at higher tiers. Hover and flight are parallel branches, with hover plates a prerequisite for thrusters. Each node has a skill point cost and prerequisite nodes: a branch's earlier nodes are unlocked before its later ones, and no node sits behind a level band. Everything is unlocked this way, guns included. Skill points come from levelling up. The player starts with 3, and there is more on offer than they can afford at once, so each spend is a choice. From the start the player sees the basic tree. **Finds reveal their branches; there are no cyber modules** (owner, 7 Dec, replacing cyber modules: "I was thinking, instead of cyber modules, perhaps we could instead have things we scavenge unlock research branches? Like any of the weapons we have made for example. We'd unlock them as items on a research branch by first putting one in our inventory."; asked whether holding one reveals or unlocks: "I reveals the branch"; for which things: "Everything. If we want to unlock precursor plating, we need to recover precursor plating, for example."; in co-op: "Still per player. Players can pass it around."). The first time a sleeper puts a found thing in their inventory (a weapon, armour, a device, a tool, a block such as precursor plating: everything), its branch is revealed for that sleeper; its nodes are still bought with skill points. Exotic things sit in dangerous places and on dangerous people, so a bold or skilled player can reveal them early. Reveals are per sleeper, and a teammate who is handed the thing reveals it for themselves too. Excess skill points are a trade commodity, sold to traders and exchanged with them (section 18). Two things are still open for discussion: whether the points earned by level 25 cover the whole basic tree, and what each node costs.
- **Weapons tab size** (owner, 7 Nov): about 150 weapon nodes. Each node unlocks a weapon type the generator builds (section 9; owner, 26 Nov), and the weapons themselves are its rolls, ammo types, fittings and finds. The worked list has 145 weapon nodes, 11 personal shield nodes and the 6 existing ammo nodes, 162 in the tab (weapon-ideas.md section 9).
- **Reference gates:** nothing is gated by size class (owner, 4 Dec: "they're tech tiers"). The core is free from the start, and the Portable constructor is an early node. What a structure can do follows the tiers of its devices, and higher-tier devices sit deeper in each tab.
- **Co-op: what's per player and what's shared** (owner, 25 Nov):
  - **Per player:** level, XP, skill points and the tech tree. A device a sleeper has unlocked can be ordered fabricated only by that sleeper. Any teammate can use it (owner, 4 Dec: "The device can be used by other teammates, but only the teammate who used the cyber module can order a fabrication of it"; cyber modules were replaced by finds on 7 Dec). NPC factions have no tech tree.
  - **Owned by the Sleepers faction:** every player's structures and bags. A teammate's base or death bag is yours too.
  - **Shared by the faction:** star charts (visited stars, marks, wrecks seen) and town and faction standing.

**Exploration-gated items** (no recipe until a sleeper first finds or buys one; holding it reveals its branch, whose nodes then cost skill points)

- Precursor alloy, echo shards and epic-tier gear.
- Unique weapons and boosters from faction rewards and rare containers.
- This keeps pillar 1 driving progression: the best gear comes from where the player has been, not from grinding one deposit.

**Design rules**

- Each stage should open a new *space*, not just a bigger number. If an unlock doesn't change where the player can go or what they can do there, it belongs inside a stage, not as a stage.
- Captured structures must not let a player skip stages (section 16).

## 8. Player character and survival

The player is a fragile body in a hostile place. Six vitals and planet-specific hazards create the pressure, and each new planet type tests a different vital. Survival pressure is strongest in the first hours and shifts from the body to the ship as the player climbs.

**Character creation.** While a new game rolls its world, the player makes their character from the same people pieces the bestiary uses for survivors, human or alien: body plan, head, build, height, colouring and features, and names them. A randomiser button rolls the name and any or all of the pieces. Everyone wears the same orange crash suit whatever the body, its helmet taking the shape of the chosen head. Tails are left out of the player's pieces, since they would clip through command chairs and other seats. It follows once alien peoples are in the game (owner, 8 Nov 2026).

**Vitals** (reference values)

| Vital | Max | Drains from | Restored by | At zero or out of range |
| --- | --- | --- | --- | --- |
| Health | 500 | Damage, falls, starvation, exposure, radiation | Medkits in the field; a cryopod heals you gradually while you stand in it; a healing booth restores everything at once | Death |
| Food | 500 | Always; 1.5× running, 3× sprinting, faster while mining | Replicator feeding, replicator food, foraged fruit | Health damage over time; healing stops working |
| Stamina | 100 | Running, sprinting, melee, heat | Rest, fastest when standing still | Can't run; no damage |
| Suit air | 500 | Breathing with the helmet on in thin or no atmosphere | air bottles (one size, +250, from 1 iron ore and 3 biomass; owner, 22 Dec); refills by itself in any air it's safe to breathe, indoors or out, faster the better the air (owner, 22 Dec); a bottle or a Life Support unit is instant | Suffocation damage |
| Body temperature | Comfort band | Climate, day and night, weather, water | Armor insulation, heaters, coolers, drinks, showers | In the crash suit, the air is comfortable from about -10 °C to 60 °C, and better suits widen that. Beyond it there's a grace period before any harm, shorter the more extreme the temperature, then health drains faster the further it is from comfort, until back in range. Direct contact is different: an ice-cold lake, standing beside lava, and worst of all being in lava, which is like walking on burning hot slag, drain health fast. So does being caught exposed in a blizzard or fire storm. Anything solid overhead counts as a roof and keeps the storm's harm off, a cryopod's own top too, its lid open or shut and with or without power, though it doesn't warm (as built; Planning's call, 29 Dec). A hole dug deep enough counts as shelter, and the survival climate pod (section 9), built early and running on fuel put in its own storage, holds the temperature steady in a small radius around it. The HUD's temperature gauge shows the temperature of the area the player is in; body temperature is on the You tab |
| Radiation | 0 is safe | Irradiated worlds, stars, precursor alloy | Radiation booster, immunity shot; using a shower cleanses it at once (owner, 24 Dec) | Health drains above 5 RAD |

**Environmental hazards** vary per planet: how breathable the air is, temperature swing between day and night, background radiation, gravity, from the world's size alone: 0.2 g on the smallest worlds and moons (8 km), 1 g on 16 km worlds, 2.2 g at 32 km and 5 g on the largest (64 km), which trap heavy ships (owner, 22 Nov); air, also from size: the smallest worlds are almost all vacuum, and the largest always have a dense atmosphere (owner, 22 Nov). Barren and barren metal worlds of 32 km and up have air by the same rule, "not necessarily breathable" (owner, 4 Dec), weather such as acid rain and storms, and night predators. Choosing where to land is a survival decision.

**Airless worlds** (owner, 22 and 23 Nov). Every airless body is a barren moonscape of grey regolith, craters at every size, mare and highland, unless it has heat of its own: a giant's tidally heated moon keeps its lava or warmed ice without air (owner, 29 Nov). All of them share one vacuum rule: a black sky with stars at noon, hard shadows, no weather and no outside sound. Its exposure, by the body's own temperature, kills a sleeper left outside without shelter, by design.

**No ailments.** GalHack has no injury or illness system: no fractures, wounds, burns, poison or parasites, and neither Husks nor the Hollow fungus can infect players. Harm is health loss from damage or exposure (cold, heat, radiation, no air), and it stops as soon as the cause stops. Weapon effects on players, such as stun, slow, freeze or blinding, last seconds during a fight and always end, so they aren't ailments. A Husk can kill a player whose helmet is open by forcing its worms in, but that is a death, not an infection: nothing carries over. A healing booth takes care of every health need in one place, and medkits patch players up in the field; armor and boosters reduce damage and exposure.

**Personal shields.** The player has a personal shield alongside health, shown as a bar parallel to the health bar. It takes damage first and regenerates after a short break from taking hits; health doesn't. The crash suit (Light armour, section 9) gives a small shield from level 1, and modules upgrade it. Flame, gas and radiation go straight to health, so low-tech weapons and hazards stay dangerous late in the game.

**Weapons.** Weapons don't wear out or jam. Staple weapons open through the basic tree, but a lot of the arsenal sits in hidden branches: exotic and alien weapons open only once one is found and held, which reveals their branch (owner, 7 Dec), so they are things to hunt for. Weapons can hurt their user by default, through backblast, arcs in water or a burst fuel tank, and friendly fire is a server setting. Every explosion craters the ground, and the crater is kept like digging (owner, 17 Nov). Antimatter, nuclear and orbital weapons leave great permanent craters, which a server can turn off. Comic weapons are rare finds. A weapon can turn a creature or robot on its neighbours for 10 to 20 seconds (the Rider Grub and the Turncoat Dart; owner, 7 Nov), because nothing takes orders (a group's kept beasts stay by it, but nobody commands them; owner, 17 Nov). There are no companions: the player owns no creatures or machines that fight alongside them, so the Taming Dart, the ALLY upgrade, the Shoulder Minder, the Hunter Needle and the Wasp Bay are cut (owner, 7 Nov). Static placed defences stay, swarms fired as ammo stay because they're short-lived shots, and enemies keep the cut machines. The arsenal goes well beyond Empyrion's and its mods (the full list is in docs/weapon-ideas.md).

**Food and replicators**

There's no farming. Replicators turn biomass, and meat for the recipes that name it, plus energy into food. The two are never interchangeable: each food has its own recipe, like anything else that is made (owner, 23 Dec). Every replicator can feed the player straight to full on demand; its tier sets the nourishment and shelf life of the food items it makes for carrying.

| Tier | Device | Where | Food it makes | Nourishment | Shelf life |
| --- | --- | --- | --- | --- | --- |
| T1 | Survival replicator | A portable survival device, available from the start, that the player can build and set down anywhere except inside NPC faction territory | Ration paste | Low | Short |
| T2 | Galley replicator | Small vessels, bases and capital vessels | Meals | Medium | Long |
| T3 | Advanced replicator | Bases and capital vessels | Long-haul rations | High | Never spoils |

- Feeding to full costs energy and biomass in proportion to how hungry the player is. Higher tiers get more nourishment from each unit of biomass.
- The survival replicator runs on its own fuel and draws biomass from the player's inventory; installed replicators use the structure's power, its shared storage and its fridges' cold store (owner, 23 Dec). A meat meal is a recipe of its own, with meat on its bill, and feeds more than a food of biomass alone; feeding to full on the spot takes biomass only (Planning's reading). All the fridges of a structure make one cold store, as its cargo containers make one shared storage; food made to carry goes to the pack, else the cold store, else the shared storage.
- A tree gives biomass by its real size, height and trunk (owner, 22 Dec).
- The survival replicator has no key of its own (owner, 9 Nov): it's set down from a toolbar slot like any placeable, E feeds from it, and the tool's take-down mode packs it up.
- Each food stack shows its freshness, 100 when made and falling as it ages; at 0 each item becomes 1 biomass, which feeds a replicator but can't be eaten. A fridge slows the fall, and so does cold where the food is (owner, 21 Dec), stopping it at freezing (Planning's reading).
- Food feeds its full value however old it is, until it rots to biomass (owner, 23 Dec: "I think keep food nutrion values flat. The reason you'd keep something in the fridge is to reduce rot"). Players carry paste for short trips and higher-tier rations for long voyages because paste rots soonest. At 20 °C and over raw meat lasts 1 day of 24 minutes, paste 3, a trail ration 15 and a meal 30; a powered fridge makes each last 4 times as long; long-haul rations never rot (owner, 23 Dec).
- The cryo bunker holds a few ration packs, and foraged fruit can be eaten raw, to cover the minutes before the first survival replicator is built, and any time the player is inside faction territory where it can't be deployed.

**Death and respawn**

- On death the player drops a backpack at the corpse. It never despawns: it stays, marked on the map, until the player recovers it, and a bag or body, the player's or an NPC's, goes the moment its last item is taken, even with its menu open (owner, 17 Nov). Anything a player drops follows the same rule. What drops is a difficulty setting: the bag or nothing (owner, 4 Dec: "Everything that isn't in the players belt is dropped"). The bag holds everything in the inventory; the Sleeper tool and everything on the Belt are never dropped.
- Respawn options: the home base (a cryopod flagged as home), the nearest built cryopod, the sleeper's own start pod, the nearest survival tent, or a **fresh start** in a new cryo bunker on a start planet that keeps level, unlocks, structures and faction standing.
- The player respawns at full health; there is no death spiral. Worn armor loses durability on death.
- **After the sleeper dies** (owner, 16 Nov), whoever was fighting stops attacking. People go back to their routine or go through the motions of rummaging through the sleeper's things, motions only: nothing is taken (owner: "Just go through the motions"). Animals may eat the body. A Husk that kills a sleeper puts worms into its face, and the body rises as a new Husk that can be met near the dropped bag.
- **One generic bag** (owner, 16 Nov): a bag full of someone's stuff is the same thing everywhere. A threatened person may toss it on the ground in front of the sleeper. The sleeper drops it on death. A person or animal that dies and leaves a body keeps their things on the corpse (owner, 16 Nov); when the corpse is destroyed by any means, their things spill into this bag where the body was, and with no body at all the bag drops as they die. It is the backpack above and the bundles in docs/body-language-and-sound.md ("Drop the goods", "Offer something to make you leave"). Nothing can be put into a body; a bag takes more only up to 1,500 SU and a loot box up to 500, and what one is made with is never cut (owner, 27 Dec).
- **Bodies last** (owner, 8 Nov: "a lot a lot longer"): a body lies about an hour of play, eaten or not, with at most 150 at once, the oldest going first.
- At night single players can sleep in a tent to skip ahead; servers can't skip night.

## 9. Personal equipment

The player's kit is small and role-based: a few tools that change the world, weapons with distinct jobs rather than numbered tiers, and armor whose booster slots let the player tailor the suit to each planet's hazards.

**Tools**

| Tool | What it does | Runs on | Notes |
| --- | --- | --- | --- |
| Sleeper tool | (Owner, 15 Nov; the survival tool's new name, owner, 4 Dec: "The Sleeper Tool was a name change from Survival Tool".) Two modes only. **Gather** (blue light; owner, 16 Nov: called just GATHER), one unified mode for attacking, gathering and collecting or disassembling blocks. Each shot is a short-range blast of lightning with a crackle, a thunderclap and a flash, and the tool shakes in the hand the whole time fire is held, with a sharper jolt on every bolt (owner, 16 Nov). A person in front of it gets a short arc that chips a little damage and stuns them in their flinch for a moment. Each blast that damages a person, animal or Husk gives 1 biomass. Used on a dead body, it destroys the body for 1 biomass; the body's loot goes to the inventory, and whatever doesn't fit stays in a sack where the body lay (owner, 16 Nov). A block attached to a core we own goes straight back to the inventory, into the sleeper's pack; a damaged one comes back as its construction components scaled by its health, so only a whole block comes back as itself (owner, 6 Dec, choosing Planning's option A). Any other block comes back as its construction components, whichever tool takes it (owner, 4 Dec: "Any block that's not attached to our core block comes back as its construction components"), so a block on no core comes back that way as it's taken. Any block not on a core of ours, a wreck's, a ruin's, a building's or a stranger's ship's, is slowly consumed by one rule (owner, 23 Dec): it takes damage at about 5 HP a second whatever its armour, and its construction components come away as it's worn (that armour doesn't count, and that a stranger's block gives them all, are Planning's readings), with lightning arcing over it. Deco, doors and places' dressing take blasts and give up their share of materials the same way, and trees, plants and boulders have real HP the tool wears at the same rate (owner, 17 Nov). Only the Sleeper tool extracts materials for now (owner, 4 Dec: "I meant only the sleeper tool for now"). Once introduced, the chainsaw and harvester blades extract materials from trees, animals and people too. Hand and vehicle drills, analog at first and highly effective laser drills later, mine ore: they can kill people, animals and trees, but ineffectively, and extract nothing from them or from what they carry. The multi-tool is retired, since the Sleeper tool does its job. Mining ore works as before, with lightning arcing to the ground being worked. **Repair** (green light) repairs or restores, given the ingredients: a luminous green cone with a lighter sound, harmless to people and blocks. It repairs gradually, about 50 HP a second (1 every 20 ms), paying materials as it goes (owner, 16 Nov). Pointed at a block in either mode, it shows that block's HP and max above the reticle (owner, 16 Nov). The plating gun is its own item. | Nothing | Every player makes it free in the suit at the start; never dropped on death |
| Hand drill T1/T2 | Faster mining; digs terrain (remove only) | Biofuel (T1), drill charges (T2) | T1, the mining drill, works only by contact with the rock, much faster than the Sleeper tool; T2, the plasma drill, is as fast and works from a distance, by plasma and never lightning (owner, 29 Dec); T2 collects ore automatically |
| Chainsaw | Fells trees; once introduced, extracts materials from trees, animals and people | Biofuel | Not in the game yet |
| Scanner | One object for every handheld scan: pings ore deposits, POIs and buried caches out to about 1 km, and shows through walls where the cores nearby are (100 m to start), with distances | Battery | Free to make in the suit from the start; finds a core hidden in a base. Core structures have their own scanner block, T1 to T3, reaching 2.5, 6.25 or about 15.6 km by tier |
| Hijack Tool T1–T3 | Takes over enemy cores | Charges | Section 16 |
| Survival kit items | Survival tent, survival replicator, survival climate pod (set down anywhere, a unit independent of any core structure, keeps the climate safe in a small radius, burning a little generator fuel put in its own storage; owner, 23 Nov and 4 Dec: "The pod needs fuel put inside its storage"), work light | Fuel or battery | Early-game lifelines |
| Hoverbike | Fast personal ground transport, a small vehicle made in the suit fabricator, so getting around is quick from early on; it has no storage, since it can be picked up into the pack (owner, 8 Nov) | Fuel | Treats water as ground |
| Paint sprayer | Sprays a see-through coat of colour, patterns, stencils, decals, grime and glow over any block face, with the plating's own surface showing through (owner, 13 Nov) | None: unlimited use, no paint ammo (owner, 21 Dec) | Craftable from the start; the way to detail ships however players like |

**Weapons** (no tier numbers; each weapon has a job; at the start the Sleeper tool's GATHER mode is the only weapon)

In the long run weapons come from a generator that builds them from parts, the way Borderlands builds guns (owner, 26 Nov). The table below is the list of weapon types the generator must cover, not a separate hand-made roster.

| Weapon | Job | Ammo |
| --- | --- | --- |
| Projectile pistol | First crafted sidearm | Pistol rounds |
| Laser pistol | Efficient sidearm | Energy cells |
| SMG and laser SMG | Close-quarters spray, the boarding weapon | Rounds or cells |
| Auto shotgun | Close burst, clears corridors | Shells |
| Laser carbine and laser rifle | Mid-to-long range | Energy cells |
| Sniper rifle | Long range, picks off turrets and guards | Heavy rounds |
| Rocket launcher | Anti-armor; damages blocks and vehicles | Rockets |
| Flamethrower | Area denial, strong against wildlife | Fuel |
| Grenade launcher | Indirect fire, door breaching | Grenades |
| Melee (energy blade, combat knife) | Silent takedowns; costs stamina | None |
| Faction reward weapons | Unique effects, such as a crossbow that harms only living targets | Special; can't be crafted |

**Precursor mega-beams** (owner, 13 Dec). The deepest finds include capital beam weapons from precursor ships in the deep core: a sustained beam that bores straight through a craft, destroying every block along its line and out the far side. Recovering one reveals its branch; its nodes still cost skill points. Each is one fixed size on its own capital mount, in the precursors' look: cold geometry and faint inner light.

**The owner's own weapons** (owner, 7 Nov) are in the arsenal too: a pump shotgun, a lightning gun whose bolt forks to nearby targets, hornets and worms as living weapons, homing rounds that curve toward what you aim near, and hand railguns, alongside the flame family. Living weapons use biomass as plain ammo, with no feeding or upkeep. All of these are among the first 12 weapons to build (weapon-ideas.md section 8).

**Armor and boosters**

| Suit | Booster slots | Notes |
| --- | --- | --- |
| Interior wear | 0 | No protection; for ship and base interiors |
| Light | 2 | Mobile; the orange crash suit is Light; the minimum for helmet, suit air and jetpack |
| Medium | 3 | Balanced |
| Heavy | 4 | Most protection; slower |
| Epic heavy | 0 | Top stats with fixed bonuses; found only, never crafted; can't be repaired at a station |

- **Boosters:** armor (damage reduction), jetpack (thrust), air tank (capacity), insulation (temperature), radiation shielding, mobility (speed and stamina), transport (carry volume), EVA (vacuum work) and multi (several small bonuses, less hunger). Some boosters only fit some suits.
- **Loadout per planet:** an ice world calls for insulation, a dead moon for air and EVA, an irradiated world for radiation shielding. Booster choice is how planet variety reaches the player's body.
- **Jetpack:** toggled on and off; short bursts with fast recharge; the player can't sprint while it's active. It refills in the air too, after a short pause since it last fired, slower than it burns (owner, 2 Dec).
- **The crash suit** (owner, 4 Dec): the orange crash suit is Light armour, the default the sleeper always has when nothing else is on. Other Light suits, Medium and Heavy are made; Interior wear is for inside ships and bases. Speciality armour, revealed by finding a piece of it (owner, 7 Dec), "for things like ignoring high gravity, acid, whatever", is for later.
- Armor has durability. There's no armour locker: spare gear goes in regular storage (owner, 12 Nov).

## 10. Resources, mining and crafting

Resources climb a five-step rarity ladder (common, uncommon, rare, exotic, unique), and each step lives further out in more dangerous places. Names follow the ladder: plain words and real metals for common goods, crystal and star-metal names for rare ones, and names that hint at lost technology for unique finds that can't be mined at all. Whatever the player needs to advance is always obtainable: everything required to build a small vessel exists on every planet.

**Rarity ladder**

| Rarity | Material | Where it's found | Main uses |
| --- | --- | --- | --- |
| Common | Iron | Every planet | Steel, basic devices |
| Common | Copper | Every planet; richest on asteroids | Wiring, energy cells |
| Common | Silicon | Every planet; richest in deserts | Electronics, windows |
| Common | Stone and ice | Any terrain; ice worlds, moons, poles | Concrete; an ingredient in some fuels |
| Common | Wood, fibre, biomass | Vegetated worlds | Early building; biomass makes biofuel and food; wood is made into biomass, or scrapped by the player for carbon in a deconstructor (owner, 23 Dec) |
| Common | Burnstone | Every planet; rich in asteroid fields | Fuel packs |
| Uncommon | Cobalt | Every planet in small deposits; rich on moons and asteroids | Alloys, constructors |
| Uncommon | Magnesium | Every planet in small deposits; rich on arid worlds and asteroids | Ammo, explosives |
| Uncommon | Neodymium | Every planet in small deposits; rich on moons and asteroids | Magnets for thrusters and RCS |
| Uncommon | Gold | Scattered; richer on volcanic worlds | Advanced electronics, trade value |
| Uncommon | Gravium | Every planet, scarce and deep; most on heavy metal worlds | Hardened and combat steel |
| Uncommon | Pentaxite | Vacuum worlds only, with the warp drive's materials; plus loot in some space places and wrecks (owner, 13 and 22 Nov) | Warp fuel (warp cells) |
| Rare | Fold crystal | High-gravity worlds (32 km and up), with the fold drive's materials (owner, 13 and 22 Nov); also worlds and debris fields round dead stars and pulsars, and stocked by traders (owner, 4 Dec: "All those are good") | Fold fuel, shields |
| Rare | Emberite | Lava worlds around young and dying stars | Fusion cells, plasma weapons, high-output generators |
| Rare | Starsilver | Every vacuum world, as the warp drive's metal (owner, 22 Nov: solar-systems.md 8 item 7); and, as a design target not yet in the code, richest on barren metal worlds and dense asteroids near giant stars | Warp coils, top-tier devices, fold drive T2, advanced constructor |
| Exotic | Voidglass | Glass-desert worlds | Long-range scanners, sensor arrays, holographic displays |
| Exotic | Stormcore | Storm worlds | Capacitors, high-output shields |
| Exotic | Rimefire | Cryo-fire worlds | Fold drive range boosters |
| Unique | Precursor alloy | Alien ruins and ancient derelicts (salvage only) | Prize armor blocks; can't be crafted |
| Unique | Echo shards | Alien ruins | Charged combat armor, epic gear upgrades |

**High tiers cost more, and need something rare** (owner, 16 Dec). Each tier of a part takes about 2.5 times the ore of the tier below. From T3 up it also takes rare ore or a rare part, such as the field emitter in T3 capacitors and generators. A rare part is found whole by exploring or raiding, or made by the player at a high price from rare ore; none is loot-only. Base warp and fold drives need no field emitter. Figures: root-fix-tasks.md T4.11.

Rarity has one colour each in every inventory, map and loot pop-up: common grey, uncommon green, rare blue, exotic purple, unique gold.

**Where resources sit**

- Placement is driven by star and planet type: rare materials cluster around young, dying, giant and irradiated stars, so the galaxy map itself hints where to look.
- Surface deposits sit within about 10 m of the ground. Deposits within about 500 m reveal themselves; the handheld scanner shows them out to about 1 km, a scanner block out to 2.5, 6.25 or about 15.6 km by its tier.
- Each ore type's deposits keep one fixed colour on every world and every look, so the player can tell the ore at a glance: no palette roll, tint or ground blend touches them, only the light itself, and a world's ground colour moves away from a deposit's colour, never the reverse (owner, 23 Nov).
- Deposits are fewer and bigger (owner, 8 Nov): a third to half as many, each several times larger, with count and size as data per ore and world type. The first ores are still near the start.
- Rich deposits are often guarded by Vharn outposts or sit in faction territory, where mining costs standing.
- Asteroid fields, forests and plants regrow on a timer when no player is near. When a planet's deposits fall below about 10%, resource meteorites start to fall, a visible event players can race to.
- Server options set ore richness (rich, normal, poor) and deposit count (plenty, normal, few).
- Soil digs fast; ore digs slower, each by its own hardness (owner, 23 Dec).
- The Sleeper tool yields about 3 ore per cell. Better tools mine faster, never richer (owner, 8 Nov).

Deposit shapes (veins, layered beds, pockets and deep clusters) take ideas from the Vintage Story mod Interesting Ore Gen, as reference only and after checking its licence; no code or data is copied.

**Availability guarantees**

The generator checks every seed against these rules. If a guarantee fails, it adds the missing deposit or asteroid field instead of rerolling the galaxy.

| Progress stage | Materials it needs | Guarantee |
| --- | --- | --- |
| Wake to Wings (everything up to and including the first Flight vessel) | Iron, copper, silicon, stone, burnstone, cobalt, magnesium, neodymium | Every planet has deposits of all of them. Uncommon ores are smaller and fewer there, but never absent |
| Capital (first fold drive jump) | The above, plus gravium, gold and fold crystal | Every system has all of them to mine or salvage, start or not (owner, 9 Dec: the one rule for every system); traders are an extra source, never the guarantee |
| Warp (first warp drive) | Pentaxite, starsilver | Every system has both to mine or salvage (owner, 9 Dec). Every vacuum world has both (solar-systems.md 8 item 7). A crashed ship that would have had a warp drive carries starsilver in its loot, and one that would have had a fold drive carries fold crystal (owner, 1 Dec): a safety net for a sleeper stranded on a world with no vacuum moon |
| Frontier | Emberite | Found at systems rich in it; none is promised within one T1 jump of the start (owner, 9 Dec) |
| Unique items | Precursor alloy, echo shards | Many rare POIs hold them, none of which regenerate, and rare traders sell them at a premium, so a looted site never blocks anyone's progress on a shared server |
| Exotic upgrades | Voidglass, stormcore, rimefire | Optional upgrades only, never needed to advance; each lives on worlds carrying its theme or feature (section 4) |
| Getting home, from any system | Fold crystal and the small-vessel kit | Every system holds fold crystal to mine or salvage (owner, 9 Dec; a trader that stocks it is extra, not the guarantee), so no stranding is permanent (section 14) |

- Every material on the path to the next stage has at least two sources (mining, trade or salvage) somewhere in the systems reachable at that stage. The start world and its orbit carry whatever their system rolled, drive materials or none (owner, 9 Dec; the 1 Dec rule that they carry none is repealed).
- Depleted planets recover through resource meteorites, and asteroid fields regrow (above), so no world runs dry for good.

**Ways to gather**

| Method | Tool | Notes |
| --- | --- | --- |
| Hand mining | Sleeper tool, hand drill | Slow; also digs terrain |
| Vehicle mining | The T2 and T3 mining lasers work like the Sleeper tool (owner, 12 Dec): one mode mines and salvages, the alt mode repairs; the salvage laser and the mining and salvage turret are the same laser on other mounts. Drills T1–T3 on any vehicle, on the surface or on asteroids: T1 mechanical, T2 and T3 mining lasers, with no separate capital-ship drill turret (owner, 12 Nov): T1 a 3×3×4 conical mechanical drill, several to a structure, breaking several terrain voxels at a time; T2 a 2×2×4 mining laser, faster and hungrier; T3 a 3×3×5 mining laser, faster still, taking clusters of voxels at a time and hungrier again (owner, 12 Dec) | The main mid-game income |
| Auto-miners T1–T3 | Placed on a deposit; need auto-miner cores | About 100, 200 and 400 ore per hour (reference); passive income that's worth defending |
| Salvage | Sleeper tool, vessel salvagers | Each block from a coreless wreck returns as its construction components |
| Looting | Containers in points of interest | The only source of unique materials |
| Harvesting | Hands, chainsaw | Biomass, fibre, wood, biofuel |
| Trading | Traders (section 18) | Converts surplus into what a world lacks |
| Vehicle harvesting | Harvesters (cylindrical grinders, T1–T3) on the front of a hover vessel | Mow through alien forests and run down wildlife and people, mulching whatever they hit into a bloody mist (docs/one-metre-grid.md, harvester module); once introduced (owner, 4 Dec), wood, plant matter, meat and a person's gear pour straight into the vessel's storage |

**Digging terrain (kept simple on purpose)**

Players can dig into the ground to reach ore, but voxel terrain is the most bug-prone system in this kind of game. GalHack keeps digging small and predictable so it stays stable.

1. **Remove only.** Tools, drills and explosions only remove terrain, in fixed grid-aligned chunks (reference: 1 m). There's no fill, flatten or sculpt, so terrain never grows into players, vehicles or structures.
2. **Shallow.** Ground can be dug about 30 m down (reference); below that is undiggable bedrock. Deposits sit within about 10 m of the surface, so nothing worth having is deeper.
3. **Dig anywhere.** Terrain under and around structures and POIs can be dug like any other ground, so players can tunnel under an enemy base or into a POI to breach it, as in Empyrion. Bases and POIs are static: undermining one never makes it fall or disappear; it stays where it was built. Vessels, creatures and loose objects rest on whatever ground is left. Faction bases and POIs resist tunnelling with what they're built from (armoured floors and foundations) and with their defenders, not with protected ground. Only bedrock can't be dug.
4. **Building clears terrain.** Placing a block removes any terrain inside it, so bases sit on uneven ground without flattening.
5. **No terrain physics.** No cave-ins, falling sand or collapsing overhangs; leftover floating bits of terrain stay put.
6. **Tools dig only within reach** (owner, 15 Dec). A dig pulse never removes ground past the tool's own reach, so a pit always stays inside what dug it and anything in it can still be hit. One rule for the Sleeper tool, drills and mining lasers.
6. **Water finds its level.** Lakes, ponds, rivers and seas are bodies with one even, flat surface level, not a full fluid simulation, but water always settles at the lowest point it can reach. Digging a path below a body's surface lets water spill into the new space over a few seconds: a pond drops by the volume it lost, while rivers and seas are effectively endless and fill what's dug to their level. Water never hangs in the air or stands above the ground around it.
7. **Stuck-safe.** Any player, creature or vehicle found inside terrain is moved to the nearest open space.
8. **Edits stored as differences.** The server keeps terrain changes as small per-chunk edit lists on top of the seed and sends those to clients, so every player sees the same holes and saves stay small.
9. **Caves come from the generator.** Cave networks and underground POIs are generated, never carved by players.

Vehicle drills follow the same rules, and auto-miners extract ore without changing the terrain at all.

**Crafting**

- There's no separate smelter: constructors turn ore into ingots and parts as part of each recipe.
- **Constructor ladder:** Portable constructor (carried, no power, basics; the survival constructor is its old name, owner, 4 Dec) → Fabricator T1 → T2 → T3 (owner, 12 Nov: devices are named by tier). Each tier unlocks more recipes; vessel-mounted constructors carry a limited set. Warp cells and fold crystal refine in any constructor. Fabricator T1 builds a T1 warp drive and a T1 fold drive (owner, 4 Dec: "Fabricator T1 can build T1 blocks"). Which tier the advanced constructor in sections 7 and 10 is stays open.
- **Queues:** the player's orders sit in the top queue; missing sub-components are added to a second queue automatically. Each thing being built is a tile with its icon and a cooldown sweep, not a row with a gauge; clicking an order's tile cancels it (owner, 17 Dec).
- Constructors take their inputs from, and deliver their outputs to, the structure's shared storage (section 18). With no room for the output, a constructor holds its run, inputs kept, until there's room or it's cancelled (owner, 29 Nov).
- **Other stations:** replicators (food, section 8), deconstructor (turns items back into parts, and wood into carbon: a box in the core storage UI, there only while the structure has a deconstructor, that you drop things into; a prompt shows what you get back, yes or no, and the box is then occupied, under a cooldown sweep, until it's done or you click it to cancel; owner, 17 Dec), blueprint gun (builds whole structures, section 11).
- Some items have no recipe at all, such as unique materials and faction reward weapons. Those must be found, bought or captured.

Building costs are based on Empyrion's, whose costs are well balanced: what a block or component takes, relative to the others, follows Empyrion, using GalHack's own items. Manufacturing in full is being prototyped: the whole item catalogue as data (ores, refined materials, parts, components), a recipe tree from ore to every block and component tied to the rarity ladder, constructor tiers, the deconstructor and blueprint gun, and survival building with blocks crafted as items and placed from the toolbar.

**Auto-restock ammo.** Any structure with a constructor and guns has an auto-restock toggle with a threshold per ammo type. When stock falls below the threshold, the onboard constructor queues that ammo from shared storage until stock is back up, behind any jobs the player queued themselves. If materials run short it pauses and says what it needs.

## 11. Building system

Every structure the player owns is built block by block on a grid. Blocks carry hit points and mass, components are the functional parts, and a structure's function comes from which blocks are attached to its core: devices work whichever way they face and wherever they sit, except thrusters, which push along their facing. A vessel's heading is set by the seat of whoever holds the pilot role: forward is whichever way that seat faces. Roles can be reassigned to any player in a command chair, so handing the pilot role to someone in a seat facing another way turns the ship's forward with it. There is no separate ship editor: the player builds in the world, in either game mode, on every body and in orbit alike (owner, 25 Nov: "there's no reason to not be able to build in orbit"). In Survival, as in Empyrion, blocks are craftable items: constructors make them from materials, players carry them in stacks on the Belt and in their inventory, each placement uses one (from the player's own stack, or, when building on a structure, from that structure's shared storage: still one storage per core, kept separate from the player's own storage, and usable only while the player is within the structure's area (12 m plus its size share of half its longest side, one rule for every structure); the player selects which source they're taking from, as in Empyrion), a crafted block of a family can be placed in any of that family's shapes, and taking a block down with the tool returns it to the inventory. A new base or vessel starts with its crafted core block placed from the inventory; everything else is built onto that structure, and any block or device can be placed on it, whatever its mode (owner, 12 Nov); building happens under threat; in Creative placing is free and unlimited, with every block available.

**One grid**

Everything is built on one 1 m block (owner, 12 Nov 2026; docs/one-metre-grid.md). Structural blocks are uniform 1 m. Devices take up as many 1 m blocks as they need, set by what they are and their tier, as in Empyrion, where higher-tier thrusters span several blocks. Nothing is labelled small, large or by any other size class. **A tier is double the volume of the tier below** (owner, 11 Dec: "Yes, double it", replacing the 7 Dec rule of one block more each way so that a bigger tier also wins on space, "B, big wins on space"): one dimension doubles per tier, width, height and length in turn, and flat parts such as hover plates and solar panels stay one block thick and double their area ("Stay flat"); so each tier gives 25% more per block, and more per tonne and per unit of power. The rest of the 7 Dec ruling stands ("How it works in Empyrion, and how it should also work here, is that they increase size with tiers by one block in width, height and length with each tier. Also, a tier one fabricator should be a 2x2x2 cube, tier 1 cargo containers 1x1x2. Each tier takes up more weight and requires more energy, but are 2.5 times more powerful than previous tier."): heavier, drawing more power, and 2.5 times as powerful as the tier below. The Fabricator T1 is a 2×2×2 cube and the cargo container T1 is 1×1×2. The fold drive's reach and the scanner block's range follow it too (owner, 7 Dec: "Actually, yeah 2.5 to keep in consistent. sorry"): fold T1 about 30 LY, T2 75; scanner T1 2.5 km, T2 6.25, T3 about 15.6. Doors come in variable sizes; the standard ones are 1×2×1 and 2×2×1 (width × height × depth, in metres).

**One door item** (owner, 12 Nov). A door is one item, its size picked from the block's variant list the way a shape is, and its cost and hit points scale with the size. There's no 1×1 door. Wide vehicle openings use force fields instead of doors (section 12).

Reference cap: about 250 blocks per axis per structure, for performance.

**One door height.** Every doorway a person walks through is 2 m tall, everywhere: the player's door blocks (the standard doors are 1×2×1 and 2×2×1, owner, 12 Nov 2026), generated houses, shops, ruins and every other place, so bases and decks stay compact and doors fit any wall. Generated places may add grander openings where their style calls for them (double, barn and garage doors), but no person door is ever lower than 2 m. Nothing hangs lower than the door head over a doorway or just in front of it, and every people is capped under 2 m to pass through (owner, 8 Nov 2026; replaces a short-lived 3 m standard). This cap, and every size or door limit, is for people only, never animals: giants and longnecks stay giant (owner, 8 Nov: "DON'T APPLY HEIGHT RESTRICTIONS TO ANIMALS!!").

Hazard striping goes only on blast doors, bays and airlocks, never round a home's door (owner, 8 Nov).

**Ceilings** (owner, 12 Nov). Ships, bases, ruins and the stock blueprints have ceilings 3 to 4 m high, 4 m preferred, so their decks match the 4 m storeys of places, with command chairs at proper size and doors at the standard sizes. Stock blueprints are designed fresh on the 1 m grid, not converted from the old grids.

**Placing and shaping**

- Each structure starts from a **starter block** that contains its **core**. The starter block fixes the structure's owner and provides artificial gravity. Gravity works whenever the core has power and draws it from the structure's capacitors, failing when they're empty (owner, 12 Dec: "Gravity needs power, definitely"); it's on by default and can be toggled in the control panel. There is no separate gravity generator. The core has no tiers. You can place a core, build, then remove it; you can't place a core on a structure that already has one, and you can only build on a structure whose core is yours or your faction's (owner, 12 Nov). Someone else's core can't be removed, only destroyed or hijacked (section 16).
- Blocks snap to the grid with a ghost preview, mirror symmetry on up to three axes, and rotation on every axis.
- **No armour block per material** (owner, 12 Nov). Every structural block is one **base block**: a cheap, light, weak polymer made from rock, the most plentiful resource. Its material comes from **plates** (iron plates, glass plates and so on, crafted from ingots at a fabricator) sprayed on with the plating gun, and the plating sets the block's hit points, armour, resistances and mass. Paint stays a separate layer over the plating.
- A **shape picker** (B opens it and N turns its pages, both rebindable; the mouse wheel steps the toolbar; owner, 12 Dec: a table of tiles, not a ribbon: every shape shows as a tile, split into pages, one per family, turned with a hotkey; living fittings and device styles are picked the same way) turns the base block into slopes, corners, wedges, rounds, cylinders, connectors, stairs and thin plates (100+ shapes). A smaller shape costs fewer plates and has hit points in proportion to a full block; a half block is 0.5 m tall (owner, 12 Nov). A half block is a step and slopes up to 45° can be walked, so both are a normal way up. The stairs shape holds two 0.5 m steps in one 1 m block, keeping today's stair riser (the owner says the stairs work, 12 Nov).
- **Floors are never thin blocks** (owner, 11 and 12 Nov): a floor's look is a finish painted onto the face of the solid block below. This holds in player builds, blueprints and generated places.
- **Wall panels and floor plates are finishes on a block's own face** (T7.39): a smooth wall panel, a heavy one with a raised edge and bolts, and a floor of steel plates 2 m by 4 m with low grip bars. Players may put them on their own blocks (owner, 24 Dec). Free, like paint, and the plating stays behind them (Planning's calls).
- A **paint sprayer** (the paint gun) is a cheap handheld tool, craftable from the start, that sprays a see-through coat of colour, patterns, stencils, grime and glow onto any face, of blocks, devices and decos alike, and needs no paint: it has unlimited use (owner, 21 Dec); each plating owns its surface (seams, rivets, bevels by material) and the paint goes over it, so it never picks a texture (owner, 13 Nov), so players can detail ships however they like. It has a copy-colour picker, plus livery decals (stripes, chevrons, checkerboards, hull numbers) for the bold cover-art look. Greeble and oversized engine blocks help builders hit the same style.
- The **plating gun** (owner, 12 Nov) sprays plates onto any block, devices included, without losing its shape or paint. Spraying a different plating, or stripping it, gives back the old plating's worth in hit points, rounded down, so a damaged block returns less. Repair tops a block back up using plates in proportion to the damage; the Sleeper tool's repair mode also restores blocks, given the ingredients (section 9).
- POIs needn't be built from the player's blocks, but the plating gun sprays plates onto them and the player's structures join them on the same 1 m grid (owner, 13 Nov).

**Block stats**

Ships and structures are built from blocks and components: blocks form the hull and frame, and components (engines, generators, turrets, shields, command chairs and the other devices in section 12) do the work. Every block and component carries its own structural stats. A structure's toughness comes from how it's built: where the heavy plates sit, what shields the core, where the devices hide.

| Stat | What it does |
| --- | --- |
| Hit points | Damage the block or component absorbs before it breaks |
| Armor | Flat reduction per hit, so light guns barely scratch heavy plating |
| Resistances | Percentage reduction against kinetic, explosive and energy damage |
| Mass | Adds to the structure's mass, and so to how it handles (section 13) |

- Shapes keep their material's armor and resistances; hit points and mass scale with the shape's volume.
- Each material leans toward a damage type: hardened steel shrugs off kinetic fire, combat steel resists explosives, charged armor resists energy weapons.
- Components have the same stats plus their function, and stop working when broken or destroyed, so tucking a generator behind armor is a real defensive choice.
- **Weak points can be plated** (owner, 12 Nov): landing pads, lights, doors and force-field emitters all take plating, so the parts that were a ship's weakest in Empyrion can be hardened.
- There's no structural load or stress simulation, by design: it adds bug risk and serves no pillar. Only sections cut off from the core break away (below).

**Armor materials** (reference values per 1 m block, grid-figures.md)

| Material | Hit points | Mass | How it's obtained | Role |
| --- | --- | --- | --- | --- |
| Wood, plastic, concrete | Low (concrete higher) | Varies | Early recipes | Cheap shelters and bunkers |
| Steel | 158 | 89 kg | Starting recipe | Default hull |
| Hardened steel | 316 | 178 kg | Mid-tier unlock | Workhorse armor |
| Combat steel | 632 | 356 kg | High-tier unlock | Warship armor |
| Charged combat armor | 632 plus a shield bonus | 356 kg | Upgrade using echo shards from alien ruins | Endgame armor that strengthens shields |
| Precursor alloy | About 870 | Heavy | Salvage only, from alien structures; can't be crafted | Prize armor; mildly radioactive |
| Windows | T0 clear polymer, then transparent platings, glass first (owner, 12 Nov) | Light | T0 free; each plating is its own unlock | Visibility; weak points. One sheet of glass a window with no joins, in a modelled frame round its whole edge, in three styles: slim, splayed and rounded, rounded the default; glass placed or taken out redraws the frame, glass shot out leaves a bare hole (owner, 22 Dec) |

Precursor alloy and charged armor tie top-tier building to discovery: the best armor's branch opens only once a sleeper holds a find from an alien site.

Each material in the table is a plating (owner, 12 Nov): plates of it sprayed onto the base block, not a block of its own, and the bare base block is the cheapest and weakest of all. **Windows:** a T0 window is clear polymer, free, and breaks from one shot of any weapon. Glass plates are its first real plating, and only transparent plates go on windows, which replaces window tiers.

**Damage model**

- Every block and device has its own hit points. A block or device at 0 is destroyed and gone. A device breaks first, at a quarter of its health (owner, 16 Dec): it goes dark and stops working but stays in place, until it is repaired to full with the components it lost. Taken apart, it gives one rare component, picked at random if it is built from several kinds, and ordinary components by its health. The core, doors, containers, ladders, chairs and lights never break. The shower, a deco block, doesn't either (Planning's call, 24 Dec). Wrecks' devices start broken, each at a quarter of its health or less. A device's moving parts move only while it works (owner, 17 Dec): broken or without power they stand still, and a fabricator's also while it makes nothing.
- Everything is destructible (owner, 18 and 22 Nov). Every structure that isn't a POI (tunnels, sewers and drains, bridges, rail and road works, roadside buildings, wrecks) is built of 1 m blocks with hit points per block, like the player's. Power poles, pylons, lamp and sign posts keep their own shapes and act like trees: they take damage and topple when cut or shot through, and their wires drop and stay anchored.
- Weapons deal kinetic, explosive or energy damage, with extra multipliers against shields or devices, so weapon choice matters against each target.
- No stress simulation: blocks don't need support. A section cut off from the core breaks away. **GalHack design choice:** severed sections become a separate unowned wreck that can be salvaged or claimed, rather than vanishing with their contents. On a planet or in any cabin space a severed piece never floats: it falls or collapses; in space it may drift (owner, 12 Nov; Planning's call, 23 Dec, not built yet: it then slows gradually to a stop, root-fix-tasks.md T4.3). This removes a common frustration and adds wrecks to discover.
- Interior rooms are **airtight** when fully enclosed, and a working life support pod keeps them breathable (section 12). The core gives no air or climate (owner, 4 Dec: "The core no longer provides climate. The Life Support node fills that role."). A visor overlay shows any leaks. A device seals only where its shape closes the face: a thruster's open sides leak (owner, 29 Nov). Which components seal is shown (owner, 12 Dec): each part's tile carries a seal pictogram (seals, partly, none), the held part's preview marks its sealing faces, and the same airtight overlay marks open faces and leaks while building.

**Templates and blueprints**

- **Repair template:** the player saves a structure's current layout as its template; the plating gun and the Sleeper tool's repair mode restore it to that state (section 12).
- **A nice-to-have, not a core feature:** building by hand, block by block, is the game. Blueprints are reached from the menu (saving a structure, the library) and built with the blueprint gun, and are never forward-facing: nothing in the early game steers the player toward assembling one.
- **Blueprints:** any owned structure can be saved as a blueprint. The blueprint gun replaces the blueprint factory (owner, 12 Nov): point it where the blueprint goes, pick the storage near the core to draw from, and manage the build with the gun. It builds for a resource cost paid in refined materials, not ore; if you're short of plates, it builds bare base blocks for you to plate later. Blueprints containing devices the player hasn't unlocked can't be produced. **With its cargo or empty** (owner, 22 Dec: "Toggle for survival, too. If you save your own blueprint, it records what you had in the cargo at the time, so if you rebuild it, you have a toggle to manufacture it with the stuff it it's cargo or not"): saving a blueprint records what is in its holds, and a toggle builds it stocked or empty. In Survival the cargo is manufactured with the rest, at its own cost in materials (Planning's reading); the blueprints that come with the game are stocked with fuel, warp and fold fuel and ammo for their own devices.
- Blueprints can be shared through an in-game library on the same server and between players. This is content sharing, not modding.

Toggles (switches, device groups) are covered in section 18.

## 12. Structure classes and components

Every structure is one core in one of three modes, Base, Hover and Flight, and there are no structure classes (owner, 4 Dec: "no longer tied to size-classes ... they're tech tiers"). Each mode opens a new space to explore, so the modes are pillar 4 (scale) and pillar 1 (discovery) at once. Nothing is gated by size or level: what a structure can do follows the tech tiers of its devices (section 7). Player structures don't carry NPC crew for now (section 16, "Kept simple"): players fly and man them, and turret AI and autopilot cover any station nobody is manning.

| Mode | Where it operates | What it's for | Hard limits |
| --- | --- | --- | --- |
| Base | Fixed, on a planet or in space | Production hub, storage, defence, repair, respawn | Can't move until switched to Hover or Flight |
| Hover | Planet surface only, hovering a few metres up | Rovers, mining crawlers, ground combat, cargo haulers, mobile bases | No flight or space; moves in 2D, so needs forward, reverse and strafe thrust |
| Flight | Atmosphere and space; can land on planets | Fighters, shuttles, miners, warships, mobile bases, interstellar explorers | Needs thrusters, a command chair, and enough thrust to lift its mass; can carry a warp drive or a fold drive, as long as it fits the drive and can power it (owner, 22 Nov) |

**One structure in every mode**

Every block and component works in every mode; only the core's mode differs, and a core console switches it. Nothing ever needs rebuilding when a core changes mode. In Flight a structure is a floating base: it burns fuel to maintain lift and wind can buffet it. In Base Mode it anchors to the ground instead.

**One core.** Every structure is built on one unified 1 m core with three modes: Base, Hover and Flight (owner, 12 Nov 2026; docs/one-metre-grid.md). Older wording elsewhere in this document maps onto these: a capital or small vessel is a structure in Flight, a hover vessel one in Hover, and a base one in Base Mode. Hover works for every structure: hover plates give lift only close to the ground, thrusters push the craft along, and it can't reach orbit, which makes hover tanks, land carriers and mobile bases. In the tech tree hover tech is a branch in parallel with flight tech. Nothing is labelled small, large or by any other size class. Any Flight structure can carry a warp drive or a fold drive, as long as it fits the drive and can power it, the same as every other device on the 1 m grid (owner, 22 Nov). Mass, thrust, gyro torque, cost, power draw, fuel use and every other figure for blocks and devices follow Empyrion's own figures closely, under GalHack's own names. Sizes count Empyrion's blocks as 1 m blocks, so small-ship parts come out twice their Empyrion size and capital parts half; Empyrion's proportions are guidance, never its units (12 Nov). What a person must fit (seats, doors, ceilings) is sized in metres, never by count.

- **Ship to base:** allowed at any time. The structure anchors where it comes to rest: on the ground, or holding still in space (it becomes a station). Switched in the air or on the ground, it settles as below, then anchors and stops simulating physics.
- **Settling** (owner, 29 Nov). A structure switched to Base Mode doesn't stand where its landing legs put it. It settles on what holds it, the ground or a structure it stands on, under that place's gravity: turned so the pilot's command chair stands upright and keeps its heading (with nobody seated, by its core), then brought straight down until it rests on what's below, standing clear on stilts over a slope rather than sinking in, and on the floor in a cave or hangar; ground is never cut. The switch is never refused. Where it can't stand upright, under a low ceiling for example, how it rests is still to settle. Landing gear plays no part. In space nothing changes: it holds still where it is.
- **Base to ship:** allowed at any time, but it only flies with thrusters, a command chair, and enough thrust to lift its mass. Those blocks can sit on a base beforehand and do nothing until the core is switched.
- **Clean liftoff:** switching to ship mode, or to Hover mode (owner, 7 Dec: "same applied if it was set to Hover mode"), changes nothing on its own: the hull stays keyed into the ground, the ground whole, and it reads 0 m/s. The cut runs only when there's lift (owner, 7 Dec: "Like, the ground above shouldn't disintegrate automatical when switched to ship mode, it should disintegrate when there's lift!"), read as the pilot's upward thrust past the hull's weight (Planning's reading); a hull with too little thrust, or none, cuts nothing, never shows movement, and the console says why. Hover is a soft force: a hull in Hover keyed in deeper than its plates' ride height is trapped (owner, 7 Dec: "It's trapped, hover is a soft force."), so in Hover nothing is cut, it reads 0 m/s and the console says it's trapped; dig it out by hand or lift it in Flight. Within its ride height it lifts off as any hull does. Then terrain the hull is embedded in crumbles away in a burst of rock and dust as the structure rises, so a half-buried building pulls free and leaves its crater behind. The ground in the hull's lowest blocks goes with the cut, so the crater is up to a metre deeper than the hull lay; bedrock under a hull doesn't refuse the lift-off (main 099e67a81). Rock overhead is cut too: the cut is planned once along the hull's straight climb and runs during a few seconds of engine spool-up, with the ground shaking and crumbling as the hull strains to break free, before it moves (reference limits until that's built and tested: 100 m of climb, 20,000 cells, never bedrock). Past those limits the switch still happens but the hull doesn't lift off: the console says why, and the player digs the hull out by hand. Decos inside the cut, or resting on ground it removes, are destroyed with that ground, so nothing is left hovering or blocks the climb (owner, 7 Dec, watching T1.16's runs: "I saw in the latest test that the bunker is coming out no problem, but banner and table decos that were on the ground above the bunker remain hovering where they were on the ground, blocking the bunker from lifting out. In this instance the decos should get destroyed too," relayed by the Director). Any other dig (the tool, a crater) destroys a deco whose ground it takes the same way (owner, 7 Dec: "Destroyed too"). Props count as decos here (Planning's reading). Only blocks connected to the core lift off.
- Power draw is the one limit in both modes, though flying costs more, because active thrusters and drives draw power and fuel (section 13).

**Hover and Flight**

Hover plates give lift in Hover Mode and do nothing in Flight. In Hover Mode thrusters only push the craft along, and hover works only close to the ground, so a craft that goes over a cliff sinks until the ground is back in range, and it can't reach orbit.

**Switching modes.** The core's mode can be changed from the menu at any time, even in flight, and nothing refuses it (owner, 4 Dec: "It can be switched any time"). A ship switched to base under a world's gravity falls to the ground; switched in space, it is pinned to its spot. It's never a keyboard command: the switch is only in the menu, with warning stripes around it. Switch a flying ship to a mode it isn't fitted for and it loses lift and falls. That's the player's own doing, and they can switch back. The console warns about missing parts. While seated, a visual indicator always shows the craft's current mode.

**Ground builds and flight builds.** One tech tree covers both, with room to specialise, and no block is limited to a mode: the differences come from power, recoil and mass.

- **Power.** Thrusters use up a craft's spare power in flight. Hover plates cost less power than thrusters. Heavy weapons such as railguns charge from the generator's surplus, so they work best on a craft that isn't spending it on flight.
- **Recoil** (owner, 2 Dec). Each weapon has its own recoil. A flyer takes it as a shove at the gun, so it is pushed back and, when the guns sit off its centre, turned about its centre: heavy guns all on its roof firing forward pitch it hard, while the same guns placed evenly push it back with little turn. A hover craft is pushed flat along the ground, away from where its gun fires (sideways for a gun firing sideways), and never spun, so it is a stable platform for heavy guns planet-side. Hits and blasts push and turn a flown ship by the same rule. A gun's kick is its round's momentum times one global recoil strength, the same for every gun, set so one shot from the heaviest fixed gun, roof-mounted on a fighter-class ship with one gyro, pitches it about 3° and it recovers; hits push harder by the same factor (owner, 13 Dec). A base doesn't move. The camera shakes in proportion to the weapon's kick and the mass of the structure it's mounted on (owner, 13 Dec), so a heavy gun on a light craft shakes hard and the same gun on a heavy ship or a base barely. In a vessel an aiming cursor shows where its guns will hit, its own blocks included: a shot hits any block in its way, ours too, with no exception (owner, 22 Dec: "Shots should hit any blocks in the way, ours included no exception").
- **Mass.** Heavy armour makes a flyer cumbersome. Hover plates carry it with no slowdown, up to their lift limit.
- **Roles.** A hover craft suits ground assault, combining heavy armour, heavy weapons, strafing and speed. A flyer can still carry those, just badly, and the player can choose that.
- **The core, same logic.** A base has no thrusters drawing power and no flight to disturb its aim, so the heaviest guns and armour work best there. A capital ship can land and switch to Base Mode to bring heavy guns to full power.
- **Relocating.** A heavy base or hover tank isn't stuck: with enough thrusters and power it can switch mode and move, slowly.

**The capital-to-base loop is the heart of building.** Landing a capital ship on a planet, switching it to base mode, running it as a base and lifting off clean is the loop players should do most. When it lifts off, terrain it was built into breaks free so it never snags, and vessels parked on it ride along.

**Wrecks can be restored**

Any wreck with no core (shot down, crashed, severed in combat or found as a POI) can be claimed by placing a core in it. Repair it, then add whatever is missing to fly it in capital mode, or keep it as a base. A crashed capital ship reads as one: capital-vessel size and shape, several decks, engines at the stern, a bridge with forward windows, and real rooms (engine room, holds, quarters, hangar), all generated from one hull builder and laid out like Empyrion's POIs.

**Welding** (owner, 12 and 14 Nov; docs/one-metre-grid.md section 10). A coreless structure welds onto a cored one and becomes part of it; two cored structures can't be welded together. The side that can move snaps. A loose coreless piece snaps onto your structure's grid at the nearest aligned spot, rounding its position and rotation. A coreless structure fixed in the ground can't move, so your structure eases to its grid and the two become one under your core. If both are fixed there is no weld: put a core on the coreless one and build onto it. A welded building lifts off with the ship if there's enough lift, cutting the ground free. Pointing the welding tool shows a silhouette of what will move, snapped where it will weld. Your own structure flies itself there by remote control on its own thrusters and hover, spending its power and fuel, so a slow craft is slow and one that can't reach gets as far as it can. There is one weld instruction at a time; it can be cancelled, and putting the tool away cancels it. If a piece can't snap cleanly (tilted too far, too far off the grid, or the spot is blocked), the tool says why, and you dismantle and re-place the blocks instead.

**Docking**

- **Parking** (12 Nov): a craft whose landing gear attaches to any structure is parked on it and rides along, with no size or class limit. The parked craft becomes a passenger.
- Docking happens by landing gear contact (about 1 s); the landing gear is the docking pad (owner, 14 Dec: "The landing gear serve as docking pads."). Moving at all under its own power unparks a craft. Parking nests to any depth: a craft that carries another can itself park on a larger one, so a shuttle can sit inside a frigate inside a carrier (owner, 26 Nov: "A cabin can be inside a cabin can be inside a cabin"). Chains carry down: with A parked on B and B on C, when C moves all three come along on C's thrust; when B moves, it detaches from C and takes A with it. Parking is one way only: two craft can't be parked on each other.
- Docked craft add their mass to the carrier and aren't covered by the carrier's shield. While powered on, a docked craft can fire and run its shield like any other (owner, 14 Dec); turned off, it can do neither. A turret on a craft sealed completely inside a bigger ship can't see a target, so it doesn't fire; a docked craft's bubble follows the usual rule, so one that touches the carrier's fries.
- A capital vessel carrying a hover rover and a small shuttle is the signature explorer loadout: land the shuttle, deploy the rover, scout the surface.

**Seats and stations**

There are no cockpit parts (owner, 12 Dec: "Cockpits, let's scrap them entirely"); a structure is flown from a command chair, sized in whole 1 m blocks so the seated character visibly fits (1×2×3, following Empyrion's proportions, owner, 12 Nov). Players build whatever enclosure they like around a chair. Seats and benches for everyone else are one block each, in many styles, picked like a construction block's shape (owner, 12 Dec). The player in a command chair can reach all of the ship's systems. There are two roles, Pilot and Gunner (owner, 4 Dec: "There's no navigation role. There's a Pilot role and a Gunner role."). Only one player flies at a time, and anyone can rearrange the roles in seconds from the ship's systems console by dragging a role onto a player.

| Role | What the holder controls | When nobody holds it |
| --- | --- | --- |
| Pilot (one at a time) | Flight, fixed weapons, docking, landing, warp and fold targets | The ship carries on in the thruster mode its pilot left (section 14), or the autopilot follows the active route |
| Gunner | Turrets, by turret group: manual aim from a command chair, looking from the seat or out of the turret itself (owner, 22 Dec), or the AI on the closest hostile; a turning searchlight works the same way | Turret AI fires on hostiles |

- One player can hold several roles, and gunnery can be split by turret group so several players can man turrets at once.
- A role's controls work from any seat. If its holder stands up, the AI covers the role until they sit down again; the assignment stays.
- Every role works solo too: a lone player flies while the AI handles the rest.

**A destroyed seat drops its occupant clear** (owner, 26 Nov, replacing "Seats can kill"). A seat is a component with its own hit points, and if it's destroyed, whoever is sitting in it is dropped clear rather than killed. If it was the pilot's chair and no one else is left seated in a command chair of that structure, its core powers off, as the console's switch does (owner, 4 Dec): on a planet the ship falls, and in space it slows gradually to a stop, so no ship goes "drifting off into deep space forever". How fast it slows is still to tune. Another seated pilot keeps it powered and takes the pilot role. Power goes back on by hand at the core's console. Seats warn first: sparks, an alarm and a visor warning at half and at a quarter of the seat's hit points give the occupant time to get out. Armoring around the command chair keeps its occupant in the seat.

**Component catalogue**

| Category | Devices | Available on |
| --- | --- | --- |
| Control | Core (one, with no tiers), command chairs, seats and benches (1×1×1 styles), remote-control console | All |
| Power | Generators (tiered), capacitors (tiered) and solar panels (tiered by area; no fuel tanks: fuel sits in core storage) | All |
| Life support | Life Support (air and comfort for the structure's sealed rooms, suit air top-up, drawing from the capacitors; owner, 23 Nov), healing booth (use it and it heals you completely at once, using some energy each use; owner, 14 Dec; not in the tech tree: picking one up from a high-tech place unlocks it, owner, 15 Dec), cryopod (respawn, and gradual healing while you stand in it, owner, 15 Dec), cryopod (a respawn point, built on any structure: one block of 1 × 3 × 1 cells, the start bunker's own pod reused, running on the structure's power and able to be flagged as home; the bunker's four pods and POIs' cryo rooms are the same block; owner, 25 Nov); gravity is built into the core | All |
| Food | Replicators T1–T3 | Portable (T1); any structure |
| Propulsion | Thrusters, RCS gyros, hover plates and landing gear (which also serves as the docking pad) | All |
| Travel | Warp drive; fold drive T1/T2 (their fuels sit in core storage) | Any Flight structure that fits the drive and can power it (owner, 22 Nov) |
| Production | Portable constructor, Fabricator T1–T3, deconstructor; whole structures are built with the blueprint gun (section 11) | All |
| Storage | Cargo containers (tiered), all adding to one shared storage | All, with one volume cap |
| Defense | Shield generators and extenders, turrets, fixed weapons, spotlights | All (section 15) |
| Sensors | Scanner blocks T1–T3, Weather Forecast block (warnings within its forecast range, section 4; owner, 14 Dec: "Just add the weather forecast to the sensors") | All |
| Force fields | Force field component (one block makes a field of any size, with corner emitters) | All |
| Utility | Teleporter, grav lifts, comms array T1–T3, auto-miner, switches, displays, doors, shutters, ladders, lights | All |
| Harvesting | Drill T1 (a 3×3×4 conical mechanical drill, whose harm to blocks obeys their armour; owner, 23 Dec; the Sleeper tool is no weapon, its harm to blocks a slow side effect, owner, 23 Dec; Planning's reading: so are the drills and lasers), replaced at T2 and T3 by mining lasers (2×2×4 and 3×3×5) that also salvage (owner, 12 and 14 Dec); no separate capital-ship drill turret); harvesters T1–T3 (front-mounted cylindrical grinders, all mechanical, 8×1×1, 16×2×2 and 24×3×3, owner, 17 Dec, each tier faster and hungrier, owner, 12 Dec, that chip trees and plants and run down animals and people); salvagers | All |

Any device goes on any structure (owner, 12 Nov): the last column says only where a device needs something, never a size class. There are no repair bays (Repair, below) and no ramps for now.

**Tiered and fixed devices** (owner, 12 Nov). A tiered device is bigger, heavier and hungrier at each tier, but more efficient than lower tiers filling the same space: one 2×2×2 thruster beats eight 1×1×1 ones on output per mass and per unit of power. Output follows volume (owner, 12 Dec): each tier gives more per block than the one below, so scaling up always pays in bigger parts rather than more small ones. Thrusters keep a square nozzle end and lengthen as they grow: T1 1×1×2 to T5 5×5×9. Every ladder's sizes are the owner's (12 Dec; docs/device-sizes-table.md); ranges (drive reach, scanner range) keep 2.5 times a tier, since a range isn't a sum. Lower tiers keep three things: fit (they go where a big part can't), redundancy (losing one of eight costs an eighth of the output) and price (they cost less and unlock earlier).

- **Tiered:** thrusters, generators, storage containers, drills, harvesters, Life Support, warp drive, fold drive, fabricators, capacitors, shield generators, force fields, hover plates, gyros, solar panels (by area), drills, scanners and the comms array.
- **One tier, in styles** (owner, 12 Dec), picked like a construction block's shape: landing gear (also the docking pad), doors (each style in the sizes 1×2×1 up to 5×5×1; owner, 12 Dec), and seats and benches (1×1×1). Nothing on a part stands outside its own blocks (owner, 12 Dec: "no extraneous details outside the defined block"): every piece and detail lies inside the part's box, and face detail is inlaid flush in the face (or a true hollow, which doesn't seal), never a plate laid on top, so parts butt flush against each other and the hull. Each grid component has one front, its working face, which the builder turns into the room when placing; displays and bays go on the front only, and faces meant against a wall or outside stay plain and solid (owner, 12 Dec). Anything inside a hollow (a display, an arm, a fitting) is fixed to its solid walls or back, never floating in the opening (owner, 12 Dec). A block leaks only where empty space inside it runs from one face through to another (owner, 12 Dec: "Yes, dead-ends seal", replacing "hollowed out parts cannot form a seal"): a bay or vent with a closed back seals, and a face seals only where the part covers it whole. Every device kind is a style family picked from the same tile table, its first style today's look; each kind has its own outline readable at about 30 m, a small accent colour per system on caps, glow and trim, and its tier read from size and detail (fins, rings, stencil bars, never text) (owner, 12 Dec; maker styles come with the faction forms). A style's materials follow its own size (owner, 12 Dec): a bigger style of a door, landing gear or fitting costs more, in proportion to the cells it fills.
- **More than one tier, one look to a tier** (owner, 17 Dec): a device with tiers has no styles to pick; each tier has its own distinct look, so you can tell its tier from across a room. The T2 warp and fold drives each keep a second style.
- **Weapons are shaped per weapon** (owner, 12 Dec: "They're shaped per weapon. They aren't like the other components"): no tiers and no ladder; a stronger weapon is a different weapon.
- **Fixed, with no tiers:** the core, command chairs, cryopods, the healing booth, refrigeration, the teleporter, spotlights, doors, grav lifts, ladders and lights.
- **Spotlights come in styles by their aim** (owner, 18 Dec: "they need different stylings for angled lights, so can have a searchlight that illuminates forward-down, back-up, whichever"): each style sets the lamp at its own angle in the 1×1×1 box, so a searchlight lights forward and down, back and up, or any other way. Stock and NPC craft carry them aimed where their work needs light (owner, 18 Dec: "We'll need spotlights for NPC ships too"). There are four styles, and a beam starts on its lamp and ends at the edge of its light, faintly seen in the air (owner, 21 Dec). The ordinary lights are the ribbed panel and the caged dome, and reach 6.5 m (owner, 21 Dec: "Use both").
- **Between levels, a core structure uses grav lifts, with ladders as the emergency backup** (owner, 22 Dec: "Look, in core structures we use grav lifts for going between levels, and emergency ladders as a backup").
- **Grav lifts** (owner, 14 Dec, replacing 12 Nov's powered shaft: "Grav lifts are basically areas of zero g we can go up and down left and right freely inside without aid of a jetpack, we have a greybox for it already. We'll need these for big bases and ships with a long of verticality. Grav lifts work without power."): a volume of zero g, built from 2×2×2 blocks stacked as far as you need, in which a person moves up, down and sideways freely without the jetpack. It runs on power (owner, 14 Dec, reversing that day's "without power": "Actually, yeah disable grave lifts when the power go out. This means something like ladders have emergency importance"): when the power goes out the zero g stops and anyone inside falls, so a ladder that joins the same decks matters as the way out in an emergency. Each block is an open wireframe of struts, 2×2×2, with LED lights along its struts that are lit while it is active and go dark when it isn't (owner, 14 Dec: "Fine, the grav lift is a wireframe, 2x2x2 in size. It would have LED lights along its struts to shows its active."). Big bases and ships with a lot of verticality need them.
- **Names go by tier** (owner, 12 Nov): "Thruster T1", "Thruster T2" and so on. Model names are only for exotic or unique components found in the world.

**Air and life support**

Air comes from Life Support, a block placed in the structure (owner, 23 Nov, replacing "air is handled by the core"; called Life Support in every instance, owner, 4 Dec): "If we interact with the life support pod, it tops up our air", "it's needed to keep any enclosed spaces of a structure comfortable", "and it fills enclosed spaces of a structure with air, too". Gravity stays in the core. Life Support is separate from the survival climate pod, a fuelled unit independent of any core, which only holds a safe temperature in a small radius and gives no air. There are no ventilators, air tanks or refill stations to place, power or keep stocked.

- **Rooms are found automatically.** The game checks the block grid, and a room is sealed when every block on its boundary is airtight. Each block's tooltip says whether it's airtight; closed doors, hatches, glass doors and windows all are.
- **Only the boundary matters.** Ladders, lifts, furniture and components inside a room never break its seal, so a ladder up to a roof hatch is fine while the hatch is shut.
- **Drives and generators give off radiation** (owner, 12 Dec, after Empyrion): thrusters, generators, warp drives and fold drives emit radiation only while they're on, its strength and reach growing with the unit's tier. It reaches one metre a tier, the outermost metre giving a T1's dose and each metre nearer double the last (owner, 19 Dec). It is the same radiation as any other source, heard on the geiger counter and kept off by suits and shelter. Generated places, ships and stations never put an emitter where people walk: engines and generators go in their own rooms, bays and outer faces, away from corridors, rooms people use and stairs.
- **Life Support is tiered** (owner, 12 Dec): T1 1×2×1, T2 2×3×2, T3 3×4×3. What a structure needs depends on its interior volume, and every unit adds to what it has, wherever the units stand (owner: "It doesn't care where life support blocks are place"). Too little for the volume and every sealed room shares the shortfall (owner, 12 Dec, "C, shared thin air"): the air level is one number per structure, Life Support's cover divided by the sealed volume (at most 100%), the same in every room; your suit's air tops up the gap, draining faster the thinner the air, and the systems console shows the one air level.
- **Working Life Support keeps the structure's sealed rooms breathable** and comfortable (full air, 20 °C) whenever the structure has power and Life Support is switched on; a structure without it has sealed rooms that hold only what air they have. Using Life Support tops up your suit's air. If power fails, the air lasts a grace period (reference: 10 minutes) with a visor countdown before it thins.
- **Force fields hold the air at open doors.** A shimmering field spans any open bulkhead or outer hull door, so walking in and out never vents a room and it's plain to see why. Force field emitters can also span wide openings such as hangar bays: people, vessels and objects pass through, but the atmosphere stays in. Fields run on the structure's power: if the power goes out they fail, and any room relying on one decompresses at once, with the breach rules below.
- **Breaches:** a room opened to vacuum or toxic air vents over a few seconds with a visible rush and an alarm, then stays unbreathable until the gap is fixed. Air comes back within seconds of resealing; nothing needs refilling.
- **Alarms show on the structure** (owner, 13 Dec): each structure has one alarm, raised by a breach, a damaged seat or a base's alarm level. While it is on, every screen on the structure turns its status strip red together, and its interior lights turn red and strobe (owner, 13 Dec).
- **Finding leaks:** the visor's airtight overlay marks every leaking face in red, and the systems console lists each room as sealed, open or breached, with a marker to the problem.
- **Suits top themselves up** in any breathable air, indoors or out, faster the better the air (owner, 22 Dec); using a Life Support unit or an air bottle is instant. Air bottles cover time where the air can't be breathed.
- **Thin air is less breathable** (owner, 30 Nov): a world's usable breathable share is its air's figure times the air's thickness, never above the figure itself. Half-thick air of 21% gives 10.5%, below the suit's 16%, so you are short of breath, and the helmet seals itself only at 7% (owner, 30 Nov). Thick air doesn't make bad air breathable.
- **Air thins with height** (owner, 30 Nov: "the cut off should be variable based on atmosphere thickness"; 15 Dec: faster on heavier worlds): the air thins steadily with height, at a rate that scales with the world's gravity (the figures below are 1 g's; a 2.2 g world's free breathing ends about 370 to 800 m, a 5 g world's about 325 to 500 m), from its thickness at sea level, and fades to nothing over the last 100 m below the air's ceiling (1,060 m, where orbit starts), never a sudden cliff. The usable breathable share is the figure times that thickness, never above the figure. So how high you breathe freely depends on the air: a normal world (21%, full thickness) up to 600 m (owner, lowered from 800 m); a bit thin (0.9) to about 370 m and thinner (0.8) to about 110 m, fine on the ground but short of breath on low hills; 18% air to about 260 m; thick air (1.4 and up) nearly to the ceiling; half-thick air not even at sea level.
- **Thickness varies within each size class** (owner, 30 Nov): every world rolls its air thickness from its seed inside its size class's range: 8 km 0.4 to 0.7, 16 km 0.75 to 1.2, 32 km 1.1 to 1.7, 64 km 1.6 to 2.4 (thin on the smallest that keep any, dense on the largest). So a medium world can have air a bit thin but breathable from the ground. A start site is chosen where the air breathes freely wherever its world's air allows it; on a world whose air can't (toxic, ice, or rolled thin), the sleeper wakes with the helmet sealed or short of breath.
- **Toxic air is its own rule** (owner, 30 Nov): swamp and alien air is never breathable without the helmet, whatever its breathable share; every other air follows the breathable-share scale. **Ice air is below the 7% floor** (owner): the helmet seals itself there, as the world table's "no air" says.
- **Extreme heat and cold are hard to breathe** (owner, 30 Nov): outside the air temperature that leaves the body alone (-4 to 56 °C felt), shortness of breath grows with every degree past it, reaching "can't breathe" 40 °C beyond (about -44 and 96 °C), where the helmet seals itself. It adds to thin air's shortness (a cold thin peak is worse than either), up to that limit.
- **Thin air you can still breathe** (owner, 30 Nov: people survive on Everest; "Yes, gradual"): below the suit's 16% you are short of breath, more the thinner the air, down to 7%, where you can't breathe at all and the helmet seals itself as in vacuum. In between, stamina recovers slower and drains faster in step: halfway between 16% and 7% it comes back at half speed and drains half again as fast. Sealing the helmet yourself ends it, at the cost of the suit's own air. On a normal world you feel it on peaks above 600 m; half-thick air (10.5%) is survivable on the ground but always short of breath, and its helmet seals itself at about 900 m (about 550 m with 18% air).
- **People never run out** (owner, 29 Nov): an NPC in a rebreather or suit has air for as long as they wear it, with no tank to top up, so no NPC dies of empty air. Only sleepers count the suit's air. People without one, and animals, suffocate when their room is breached; they don't suit up.
- On breathable planets, open rooms are simply fine.
- **No water devices** (owner, 12 Nov): no water-to-air chain and no pump placed in water. Air comes from Life Support and sealed rooms, and ice keeps a place only as an ingredient in some fuels.

**Force fields** (owner, 15 Nov)

- **A different tech from shields, with its own colour:** force fields are blue, shields a translucent pinkish purple (owner, 14 Dec).
- **One block, any size.** The force field component is a single item, used up when a field of any size is placed.
- **Placing by dragging.** Click a block to begin and drag to size the field: a rectangle from where the mouse was pressed to where it is released. The point being drawn to is found from the player's own position and view. The far corner must touch a block attached to a core, or the placement is invalid and fails. While dragging, the field's silhouette is red when invalid and blue when valid. A field can't overlap another (owner, 22 Dec).
- **Emitters.** When placed, L-shaped emitters appear at the four corners. Emitters come in styles: today's L-shaped one is the default, with a wedge and an inward-curving one beside it, which gives an opening soft, rounded corners (owner, 21, 22 and 31 Dec; the outward-curving one built first is replaced, root-fix-tasks.md T7.34). Plating put on an emitter afterwards hardens it against damage. Emitters are thin (a third of a block), lit along their inner side, flush with the sheet, and don't obstruct movement: people, creatures and vehicles pass through them, though shots still hit them and can destroy them. Destroying any one emitter destroys all of that field's emitters and the field with them, for good: unlike a field knocked to zero, it doesn't regrow and must be placed again (owner, 15 and 16 Nov).
- **Power only.** A field draws from the capacitors like everything else, with no second fuel (unlike a shield's fold crystal); its regrowth costs power too. It draws a set amount of energy per 1 m tile, so the cost rises with its size; 4 tiles of field are cheap (owner, 15 Nov).
- **Doors.** Outer hull doors have a force field by default. It holds the air while the door is open and the structure is powered, and is very cheap to run.
- **Damage.** A field takes damage until it fizzles to nothing. Its tier sets how much it can take. At zero the emitters are not broken: after a timer the field quietly builds its strength back up. Tech level sets both the regrowth delay and the strength cap.

This keeps the good part of the genre's air systems (sealed rooms that matter in a breach) and drops the chores players complain about: hunting invisible leaks, tanks that silently run dry after a refit, ladder shafts that break seals, and power-hungry vents.

**Repair**

- **No repair bays** (owner, 12 Nov): blocks are repaired with the plating gun, using plates in proportion to the damage (section 11), or restored with the Sleeper tool's repair mode (section 9).
- Repairs consume materials from the structure's shared storage.
- A broken device takes the components it lost, rare ones included; a damaged one that still works takes only the common materials (owner, 16 Dec).

## 13. Power, fuel and mass

Two budgets (power and mass; there is no CPU, owner, 12 Nov) make every device a trade-off. Without them the best ship is simply "more of everything"; with them, a scout, a hauler and a gunship are different answers to the same limits.

**Power and fuel**

- **Generators charge capacitors, and everything draws from the capacitors** (owner, 15 Nov). Devices (thrusters, gyros, drives, shields, turrets, machines, lights and Life Support) take their power from the structure's capacitors. Life Support uses power only, never its own fuel or materials (owner, 15 Nov); only the survival climate pod, which stands apart from any core, burns fuel (owner, 4 Dec). Generators burn fuel to keep the capacitors charged, so the burn follows the load: idle devices cost nothing, and a structure at full thrust with shields charging burns fuel fast. What a device does sets what it drains (owner, 16 Dec): a warp or fold drive takes a large chunk over its whole spool, weapon fire comes in spikes, and holding a ship up in heavy gravity drains more than in light. Capacitors are the progression gate, as CPU is in Empyrion (owner, 16 Dec): expensive to build and heavy to install, so what a ship can run depends on the capacitors it can afford and carry. A warp or fold starts only with the whole jump's charge stored (owner, 16 Dec). Short of power, holding the ship up is paid before anything else (owner, 16 Dec). **Capacitors come in tiers T1 to T3, and the core's own capacitor is meagre** (owner, 7 Dec: "My intent with capacitors was that there would be T1, T2, T3 capacitors, with the Core capacitor holding only a meagre amount, not something you'd fly a ship with, but could hold power the lights."). So a core alone keeps the lights on, and anything that flies needs capacitor blocks. Generators top the capacitors up gradually, burning fuel as they do, and pause when the structure's capacitors are at 100% (owner, 7 Dec: "Generators create power that gradually tops up the capacitors, burning fuel in the process, pausing when core structure capacitor sits at 100%."). Thrusters, shields, weapons, lights, Life Support, gravity and every other device drain them: every component but plain building blocks draws from the capacitors, never straight from a generator, and a fabricator drains them while it is making something (owner, 7 Dec: "All ship components (besides basic bricks) draw from capacitors, never directly from generators. When a fabricator is manufacturing, it drains capacitors"). Solar panels also charge the capacitors and are used before fuel. Their output depends on day and night, latitude and weather, which gives the choice of landing site a real cost. A panel's output follows the real sun: how squarely the sun strikes it, and nothing when something shades it, so tilting panels and placing them clear of shade are real choices (owner's Empyrion review, 29 Nov).
- **Turrets** draw their power from the capacitors and their ammo from core storage (owner, 15 Nov).
- **No fuel tanks.** Generator fuel, warp fuel and fold fuel are all kept in **core storage**, the cargo containers (owner, 15 Nov). Anything that draws materials for use (generators, drives, constructors, turrets, replicators) draws from that one place, replicators from the fridges' cold store as well (section 8). The fuel's volume competes with cargo, so a long voyage is a cargo choice. Core storage is one store to the player and every machine, but each container keeps track of what is actually in it (owner, 29 Nov): a container that is destroyed or taken down drops exactly its own contents in a bag, and nothing if it was empty. One replaced or upgraded in place hands its contents to the new one, and a piece shot off keeps its containers as one store anyone can loot.
- **Tiered generator fuel.** The fuel made early is the least efficient: fewer units per item and per storage unit, so early fuel fills the hold fast. Better fuels come through the tech tree (the tiers follow Empyrion's biofuel, energy cells and fusion cells).

| Fuel item | Fuel units (reference) | Source |
| --- | --- | --- |
| Biofuel | 10 | Plant matter in a constructor |
| Energy cell | 15 | Early recipe |
| Burnstone pack | 30 | Refined burnstone ore |
| Large burnstone pack | 150 | Mid-tier recipe |
| Fusion cell | 300 | High-tier recipe |

**Fold crystal** (a rare crystal that folds space for jumps and feeds shields) is the fold fuel, and the drive that burns it is the **fold drive** (named by the owner, 22 Nov; once called the hyperdrive), kept in core storage like every fuel:

- **Three separate fuels** (owner, 15 Nov): generator fuel (above), warp fuel and fold fuel. Warp fuel and fold fuel are both gathered, not made from common materials.
- **No O2 or water generators** (owner, 4 Dec: "The 02 and water generators are out of the game"). Air comes from Life Support and breathable rooms, and air bottles cover time outside (section 12). Later, water may be scoopable with a ship component, as unrefined fuel (owner, 4 Dec; decisions.md, Later).
- A fold drive jump between star systems costs about 1 refined fold crystal per light year. The warp drive, used between planets inside a system, burns a different fuel: warp fuel, gathered as pentaxite ore and refined into warp cells, about 1 per AU. Warp fuel lies on vacuum worlds and moons; the start world has one in reach only if its system rolled one (owner, 9 Dec).
- Shields draw power from the capacitors like every device (more while recharging), and also consume dribbles of fold crystal from core storage while they recharge (owner, 15 Nov), never while off. Shields must be down to warp.
- Fold crystal lies on high-gravity worlds and round dead stars and pulsars, and traders stock it (section 10), so fuelling long voyages pulls players down onto dangerous heavy worlds or out to dead stars.

**Power draw is the limit**

There is no CPU (owner, 12 Nov): no CPU costs, CPU tiers or CPU extenders. Power draw is the limit on what a structure can run. Generators cost fuel, mass and space, with bigger tiers burning more; devices draw while working (thrusters firing, shields absorbing, fabricators running) and little or nothing idle; generators and solar panels fill one capacitor bank and every device draws from it. Capacitors leak, so a bank slowly loses charge, and they explode when destroyed, so stacking them doesn't pay (owner, 12 Nov). When draw outruns supply the bank drains, and once it is empty the craft browns out: everything cuts, thrusters, shield and gravity included, while generators and solar panels bank power up again, until the bank holds 5%, long enough not to flicker (owner, 17 Dec). No priority list. When the power goes out completely, everything goes with it: gravity, life support, thrusters, all of it. Performance stays capped by blocks per axis.

**Mass and volume**

- Every item has mass and volume. Volume is measured in storage units (SU): a T1 container holds 1,000 SU per 1 m cell it fills, and each tier holds a quarter more per cell than the one below (bigger tiers win on space, 11 Dec): 2,000 SU at T1 (1×1×2), 15,000 at T2 (2×2×3), 56,250 at T3 (3×3×4) and 156,250 at T4 (4×4×5).
- A **structure's storage** is the total of all its containers, capped at 320,000 SU (owner, 12 Nov).
- Structure mass is blocks, devices, cargo and docked craft. Cargo weighs what its items weigh, never by the space they fill (owner, 22 Dec: "I agree with your pick. Things have weight, it's like a truckload of bricks vs a truckload of feathers"). Acceleration is thrust over mass; on a planet, vertical thrust must beat mass times local gravity, so a ship that flies on a moon may not lift off a heavy world.

**Remote storage and the remote toolbar**

Inside a core's area, a player can use everything in that core's storage without taking it out. Only cores they're allowed to use are available.

**Comms array** (owner, 12 Nov). With one, a player gets a structure's panels from anywhere within its range: send items straight to its storage, manage the core's settings, set the fabrication queue. Without one, they're limited to the core's area. Range by tier: T1 a few kilometres, T2 the whole planet and its orbit, T3 the star system. It draws power, and it also sets the auto-transmit range to Home, so it matters most for what's left behind: harvesters, outposts, parked ships.

- **Two toolbars.** The personal toolbar holds what's on the player. The remote toolbar holds items left in core storage: blocks, food, guns or anything else. Dragging an item from a storage tab puts it there, and the toolbar switches to the remote one during the drag. A hotkey (Y) switches between the two, told apart by a label and a tint. An empty remote toolbar can't be opened (the key shows a short message), and it closes itself when its last item goes.
- **Slots point to the container.** A slot is a reference to an item in one core's storage. It shows the live count, falls to zero as anyone uses it, and refills if the storage does. The same item from two cores takes two slots, and nothing silently changes source.
- **Origin.** Each slot has a colour pip for its core, and the core's name shows on hover and while selected.
- **Out of range.** Outside the origin's area a slot greys out and can't be used until the player is back in range. A remote gun in the hands stays there, greyed out and unable to fire.
- **Ammo.** It comes from the player first, then the gun's origin, then the nearest container in range.
- **Death.** Remote items stay in their container and never go in the backpack.

**Moving items in the menu.** Storage tabs represent containers. Drag items onto a tab to send them there, or hover over it briefly to open it and place them. If a container fills, what fits moves, the rest stays, and a message says so. Selection works as in a productivity app and respects the text filter: Ctrl+click adds, Shift+click selects a range, Ctrl+A selects all. Double-click sends a stack across. Right-drag takes half a stack, Ctrl+right-drag takes one, and the mouse wheel changes the amount while holding it.

**Picking things up** (owner, 9 Nov). A picked-up item that isn't ore or a building component (a tool, weapon, food, med or device) goes to the leftmost empty slot on the Belt, or to the inventory when there is none; ore and components always go to the inventory.

**Block limits**

- There are no size classes. Per-category block limits (for example, maximum turrets per structure) are server settings, on by default.

## 14. Movement, flight and travel

Movement scales with the ladder: feet and jetpack, then hover, then flight, then in-system warp, then fold drive jumps between stars. Each step multiplies the space the player can explore.

| Mode | Where | Speed (reference) | Limits |
| --- | --- | --- | --- |
| On foot | Anywhere | Walk, sprint (stamina), crouch (hold Ctrl: lower, quieter, fits under overhangs), crawl under what is lower and through 1 m gaps (owner, 30 Dec, not built yet) | Fall damage; heavy gravity slows; swimming in water |
| Jetpack | Anywhere with light armor or better | Short bursts | Can't sprint while active; boosters extend it; EVA booster for vacuum |
| Hoverbike | Planet surface | Fast | Treats water as ground |
| Hover mode | Planet surface, over land and water | 50 m/s (owner, 16 Nov) | 2D movement; can't climb sheer cliffs or fly |
| Flight mode | Atmosphere and space | 70 m/s below the 1,060 m crossing, 200 m/s above it (owner, 15 and 16 Nov) | Thrust must beat mass × gravity to lift off; heavy structures turn slowly and need RCS |

**Flight model**

- Six degrees of freedom with assisted inertial dampening: release the controls and the ship stops while its thrusters are on. "Flight mode holds altitude near the ground" on its thrusters (owner, 4 Dec). Hover mode instead hovers over the ground on hover plates, which costs less power than thrusters and makes a steadier weapons platform.
- Each axis needs its own thrusters; RCS gyros set turn rate: enough of them turn a ship of any size well, and its weight shows in how it gathers into a turn (the Turning row below).
- A sizing rule of thumb: thrusters needed per axis = total mass ÷ thrust per thruster, scaled by local gravity. A ship that flies on a light moon may be grounded on a heavy world.

**Ship handling**

Ships handle like their build, but the rules are simple and the numbers readable. Every ship shows four numbers on its console and in build mode: acceleration per direction, turn rate, top speed and lift margin.

| Rule | How it works |
| --- | --- |
| Thrust | Each thruster pushes along its facing. Acceleration in a direction is that direction's total thrust divided by mass. Bigger thrusters give more thrust per tonne, so big engines are worth building, and they look the part |
| Turning | Gyros set the turn rate, so a big ship with gyros enough doesn't feel slow to turn, and a heavier ship takes longer to gather into a turn (owner, 23 Dec: "We can have a feeling of heft by accelerating into turns based on weight, but if it feels slow to turn despite have two t3 gyros, it's shit."); how long or wide it is doesn't count (29 Nov's rule, withdrawn 23 Dec). A floor keeps every ship turning at a usable rate. A ship's own thrust acts through its centre of mass, so thruster placement never adds torque and a lopsided build can't send a ship spinning. Pushes from outside at a point (recoil, hits and blasts) do turn it about its centre (owner, 29 Nov and 2 Dec) |
| Top speed | Every core structure is capped at 200 m/s above the 1,060 m crossing (owner, 15 Nov). Below the crossing, over any planet or moon, a lower speed holds whatever the atmosphere, so terrain streaming keeps up (owner, 16 Nov): one number for every structure in Flight mode, 70 m/s (owner, 16 Nov: "70 m/s for everyone", after the minimum-spec stand-in held only 50), and 50 m/s in Hover mode. Size and mass never change it (owner: "there's no distinction between small vessels and capital ships besides scale"). A ship coming down through the crossing is slowed to them smoothly, never stopped dead. Later, once streaming is much faster, the speed below the crossing goes back up (owner: "at some point in the future, and bumping speed back up"). Speed is measured against the body whose reach the ship is in. Mass changes acceleration and turning, never top speed |
| Lift margin | Upward thrust minus weight on the current planet. If it's negative the ship can't take off, and the console says so before anyone tries |
| Flight assist | On while thrusters are on, which is the default: let go of the controls and the ship slows to a smooth stop and holds its position and attitude, burning fuel the whole time, as far as its thrusters can support that attitude. Releasing a key fires the opposite thrusters to brake. A hotkey switches this holding off, shown by an on-screen indicator, and it stays off until switched back on. Thrusters then fire only when the pilot calls for them, including to adjust attitude, and nothing brakes or holds the ship: it falls on a planet, and in space it coasts on Newtonian physics, burning no fuel between inputs. Cruise holds a set speed. When the pilot stands up or dies, the ship keeps moving in the thruster mode they left it in for as long as a sleeper is inside its cabin space (owner, 22 Dec): with flight assist off it drifts on; Planning's readings: on, it slows to a stop and holds, as when the controls are let go, and cruise keeps its speed. With no living sleeper inside it slows to a stop and holds there on its power (owner, 22 Dec), whatever mode it was left in (Planning's reading) |
| Boost | A short burst of 1.5× thrust on a cooldown, for dodging and climbing; it never raises top speed |
| Bumps | Low-speed contacts slide and glance instead of stopping a ship dead; only real impacts deal damage (section 15) |

**Hover vessels**

- Hover engines hold a set ride height (reference: 1.5 m for the 1×1×1 plate, 3 m for the 2×1×2) and read the ground ahead of the vessel as well as beneath it, so they rise over rocks early instead of snagging. A hover vessel moves with the same thrusters as a ship, in every direction, except that thrust upward works as a jump, never as flight: only its hover engines hold it off the ground, so coming in at a sharp angle or dropping off a cliff can bump it into the ground before they catch. The engines push away along the command chair's down, so the repulsion follows how the chair is mounted (owner, 9 Nov 2026).
- They ride at full height over water and never sink.
- They ride on a damped spring, not a rigid height: it gives on landing and bobs once or twice over a bump or wave, then settles (owner, 24 Nov). The bounce is vertical only, so it never rolls or flips them; their attitude follows the ground within the slope limit, and they can't climb slopes steeper than a set angle.

**Landing gear** (owner, 12 Nov) comes in one tier with styles of different sizes (owner, 12 Dec), and is an attachment point, not a load-bearing part: it marks where a craft sets down and attaches, to the ground or to another structure to park on it, with no leg-count or mass check. It extends near the ground at low speed and retracts by itself, with no button or key. It's one item, with length versions picked from its variant list for gear nested in a gear bay, and an optional telescoping leg extends until it reaches the surface below. It's a weak point: low hit points, so it breaks first on a hard landing and can be shot off, and broken gear loses its attachment point until it's repaired or replaced. A landed ship settles and stops simulating physics. The look to embrace is a long, bent leg, each finding its own height, for "clinging to uneven surfaces without having to rest flat" (owner, 31 Dec, a direction, not yet a design; Planning reads it as a ship needing no flat spot), with gripping claws for feet, and a ship coming in to land stretches her legs out like a bird of prey (owner, 31 Dec); how far each size reaches is being worked out (T7.34).

These rules keep what works in the genre (thrust against mass, big engines, heavy ships feeling heavy) and drop what players complain about: torque bugs that spin lopsided ships, top speeds that creep, ships stopped dead by a pebble, and hovercraft that snag and sink.

**No auto-levelling in flight.** Flying vessels hold whatever attitude the pilot leaves them in, in air and in space: no horizon assist and no self-levelling. Hover vessels still keep themselves level over the ground they ride on.

**Who the wind moves.** Wind pushes players, crates, wrecks, hover vessels, small vessels and capital ships. (Reference for future weather on alien worlds, from real exoplanet atmospheres, kept by the owner on 9 Nov 2026, a local copy in reference-photos/weather; take ideas from it for variety, never a world so fogged in that it isn't fun to explore: [Helling et al., "Exoplanet weather and climate regimes with clouds and thermal ionospheres", A&A 671, A122 (2023)](https://www.aanda.org/articles/aa/full_html/2023/03/aa43956-22/aa43956-22.html).) Bases are never moved by wind. A vessel parked on a base or on a capital ship, whether landed on it or docked, is sheltered from the wind and moves with its host.

**Water you can go into.** Water is a volume, not a hard surface. Players, creatures, crates, wrecks and vessels can all go below the surface; water slows movement, and the view tints and fogs underwater. Players swim and dive on their suit's air. Water is never a grid of blocks: it is a light volume model, a level per basin, room or hole that fills and drains (owner, 9 Nov 2026). Water is a dense air (owner, 15 Dec: "Basically water is just really dense atmosphere, in a way"): a structure's sealed rooms keep it out as they keep out the outside air, so a sealed core structure is a submarine, dry inside with no underwater view or sound; a room that isn't sealed is open to it.

**Trees and boulders are solid.** Every tree has a simple collision shape that blocks players, creatures, crates and vessels, and navigation routes around trunks. Cutting a tree gives materials with each hit; once depleted it falls over, leaves a stump, and the trunk fades. The cut stays cut through streaming and saves. A tree breaks when the weight or blow on it is more than its trunk can take, so a heavy ship coming down on a wood fells the trees and lands on its gear, while a giant tree can still hold a light craft. Landing gear and hull always agree on what they stand on (owner, 14 Nov: "Yes, heavy ships should break trees"). Rocks and boulders above a size threshold are solid too; small pebbles stay decoration, and so does low floor clutter (trash piles, litter, flat rubble), which is walked over, though small critters may hide in it (owner, 11 Nov).

**Sight and shots through plants** (owner, 2 Dec, to the Director: "Let's go what would play out the most naturally" and "They shouldn't shoot through foliage"; the rest is the Director's rule under those). Trunks and boulders block both sight and shots. Leaves and tree crowns don't block sight, so you are seen under a tree, but they stop shots, so NPCs hold fire with foliage in the line (owner: "Because the player won't see who is shooting at them"). Crowns still collide with bodies and vehicles. Townsfolk, raiders and wildlife share one sight rule, and nothing fires without a clear line for its shot. An NPC that loses sight of you searches the spot where it last saw you: townsfolk for 8 s, wildlife for 5 s.

**Travel between places**

| Hop | How | Cost |
| --- | --- | --- |
| Surface to orbit | Fly straight up past the atmosphere ceiling; the game transitions to the orbit playfield | Fuel only |
| Within a playfield | Fly, or warp to a target picked on the map (below) | Warp fuel, as any warp |
| Planet to planet in a system | Any Flight structure with a warp drive (owner, 22 Nov); in-system warp | About 1 warp cell per AU |
| Star to star | Any Flight structure with a fold drive (owner, 22 Nov); T1 about 30 LY range, T2 75 LY (2.5 times, owner, 7 Dec) | About 1 refined fold crystal per LY |
| Multi-jump routes | Route planner plots up to 500 LY and previews the fold crystal cost before committing | Sum of jumps |
| Between owned structures | Networked teleporters and portals, with no range limit (owner, 12 Nov) | Power |
| Through a wormhole | Fly into its mouth (section 4) | Free; unstable ones can collapse behind you |

- Giant stars and the galaxy's outer edge need a better drive to reach, so distant, exotic systems are gated by gear, not by a wall.
- Shields must be down to warp, so jumping away from a fight costs time.
- **Aiming a warp or fold** (owner, 23 Nov and 4 Dec): open the map and pick one target: a world or other body, any marked location such as a POI ("We select a target from the map, including any marked locations such as POIs"), or a star on the star map. A target in the system is a warp, and one out of it is a fold. A fold drive must have the range, and either drive the fuel in storage. A warp drive has no range limit in a system, so no world is ever out of reach (owner, 21 Dec). Its tiers differ in the wind-up: a T1 must be absolutely still and pointed at its target throughout; a T2 may keep moving but stays pointed, and winds up in half the time (owner, 21 Dec); moving or turning off the target stops the wind-up, with no fuel burnt (Planning's reading). There is only ever one target, and picking another replaces it. The map's panel shows the route and its cost (distance, warp cells or fold crystal, time), or why it can't go. J starts the jump and J again during spool-up calls it off, with no fuel burnt; the panel's button shows the J key and does the same. Without a target J does nothing. A bridge's holo-table is the map's twin (owner, 13 Dec): picking a body there sets the same one target, and its own button starts or calls off the jump like J. Nothing else aims a jump, and the vessel never has to face its target.
- **Every vessel has its own jump** (owner, 25 Nov). Any number of ships can jump at once, to different destinations. The sleeper in the pilot seat chooses the target and starts the spool. Only the pilot can call it off, by pressing J or leaving the seat during the spool; passengers can't (owner, 25 Nov and 4 Dec), and once the jump commits nothing calls it off. Everyone aboard, seated or standing, inside or on the hull, sees the spool on their visor and hears it.
- **No rides for now** (owner, 8 Nov): there is no paid passage or hitching, and nothing moving carries a player between systems. It waits on fold drive travel and on other systems a player can arrive in, so route keepers and moving hulls are places to visit, not rides.
- **GalHack goal:** the galaxy feels continuous even though it's built from separate zones. Surface to orbit is streamed in ahead and cut visibly; only arrival after a warp or fold sits behind the jump bubble (section 4, "Seams"). **Warp and fold are a jump bubble, not a tunnel (owner, 13 Dec, after Traveller 5's jump bubble: the idea, never its text): the drive throws a slightly flattened sphere about five times the structure's width round it, centred on the drive. From outside it forms as a shimmering spherical distortion during spool-up and the structure is gone; from inside, the transit world is a featureless grey-black void with no stars, a slow swirl of luminous aurora-like light across it, and the structure still in the middle, so there is no heading and nothing to fly down. From inside, the bubble is the transit world's sky: it has no edge anyone can reach or leave by (owner, 13 Dec: "You can't leave it, the bubble is a sky box.").**

**Walking aboard moving ships** (GalHack signature feature)

Players can leave the pilot seat and walk around inside any vessel while it flies, warps or fights. Each structure carries its own frame of reference, anchored to its core, so the ship is a place to live in, not just a seat to sit in.

| Situation | Gravity inside | How the player moves |
| --- | --- | --- |
| Core gravity on and core powered (the default) | 1 g toward the core's "down" axis, whatever the ship's attitude | Moves with the ship; walking, jumping and dropped items behave as if the ship were standing still |
| Core gravity off or core unpowered, in space | Zero g | Floats and steers with the jetpack, still carried along with the ship |
| Core gravity off or core unpowered, on or near a planet | The planet's gravity, toward the planet | Floors tilt with the ship |
| Core gravity off or core unpowered, docked in a ship or base whose core gravity works | That structure's 1 g | Moves in the outer structure's frame |
| Inside a base with its core working (its inside-set: what its built shape encloses, walled courtyards and open decks included, up to its top; roof blown off or not) | 1 g, whatever the world's gravity | Air needs its sealed rooms, gravity doesn't: a holed room vents but stays at 1 g |
| Stepping outside the hull | World gravity | Leaves the ship's frame, keeping the ship's velocity at that moment |

- Inside the hull, players, guards, loose items and docked craft move in the ship's frame. They inherit its velocity and rotation, and its acceleration doesn't throw them around.
- Hard hits, collisions and emergency stops cause a short jolt (camera shake and a stagger) but never fling players across the room.
- When the pilot stands up, the ship carries on in the thruster mode they left it in while a sleeper is inside its cabin space (owner, 22 Dec; "Flight assist" above), or follows the active route. A jump that has committed completes without a pilot; leaving the pilot seat during the spool calls it off (owner, 25 Nov).
- Who is in the ship's frame follows "What's a child of what" (its inside-set: the enclosed hull and its open hangar bays). Stepping out through a door's force field in space leaves the player drifting alongside; jumping out in atmosphere means a fall, so bring a jetpack.
- **What's a child of what** (12 Nov). Every body (player, creature, crate, vessel) has exactly one parent: the ground's world or a structure. It becomes a child of a structure by resting on it, or by being mostly enclosed by it even while touching nothing (floating in a hangar in zero g, or a small ship flying inside a big ship's bay). When more than one structure qualifies, the innermost wins: you in a small ship inside a big ship are a child of the small ship, and it of the big one. A body leaves only when neither holds, and then moves up one level to the next parent out, keeping its position and velocity in the world.
- Boarding uses the same rules: once inside an enemy ship, the boarding party is in that ship's frame even while it's still flying.
- In multiplayer, positions inside a ship are sent relative to the ship, so everyone aboard moves smoothly even at full speed.
- **What goes on a jump** is settled when it commits (owner, 25 Nov). Only the jumping ship goes, with the ships clamped to its hull and the ships inside its cabin; every other ship stays, however near. Everyone aboard rides along, seated or standing, and so do sleepers on the outer hull. Anything that stepped off before commit stays behind, unless it is still inside the bubble. The bubble takes what's inside it (owner, 13 Dec: "Take what's inside of it, if that's not too much trouble"): at commit, every free body whose centre is inside the bubble goes into the transit world with the ship, whole (other ships, crates, debris, people and creatures adrift), and arrives with it in the ship's frame. Anything fixed (a base-mode structure, a POI, terrain) is never taken or cut. A ship taken mid-spool of its own loses that spool with no fuel burnt. A sleeper who steps out of the cabin mid-tunnel comes out floating beside the ship at the destination (owner: "arrive beside the ship"). Nobody is lost in a jump.

**Walking on the outer hull.** A player standing on a ship's outer hull belongs to that ship's cabin world just like one inside, so they can walk around the outside of a ship in flight or in space and step through an airlock without a seam. Jumping off, being knocked off or otherwise losing contact with the hull breaks the connection: the player drops back into the world with the ship's velocity plus their own, and in space they drift. Jumping inside the ship never breaks it. On the outer hull, down is whatever gravity the player is in: the ship's core gravity, or the planet's when core gravity is off, the same as inside, in space too (owner, 22 Dec: "Ship gravity, on top of the hull, too."); a ship needn't offer a way up to it. There are no mag boots, so the top of a hull can be walked on but its walls and underside can't. Low lips stay ordinary steps.

A jump off a ship keeps the ship's frame, its up and its motion, as you leave, so you don't snap to the planet's up mid-jump. Once clear you ease upright to the world's up over a moment, quickly enough to use the jetpack in mid-air, and fully on landing. A jump inside a sealed ship stays in the ship's frame the whole time (owner, 10 Nov).

**Stranded, never stuck**

Getting stranded is part of the fun: GalHack is a high-tech Robinson Crusoe. Players can strand themselves with a crashed ship, an empty fold crystal tank or a one-way gate, but there's always a way back: find the materials, build what's needed, recover, and return to the adventure.

- **Build your way out:** the one rule for every system and every planet (owner, 9 Dec: "The one rule for every system and every planet in the game, is that it should be possible to be able to develop and build flying structures, warp capability and fold capability, from any system in the game, being through salvage or mining"). Every planet holds the materials for a small vessel, and every system holds what a Flight vessel, a warp drive and a fold drive need, by mining or salvage, never only through a trader (section 10). So a stranded crew can always rebuild, refuel and fly on, from any system.
- **Borrow a way out:** faction teleporters link their bases across systems. A friendly faction lets players use its teleporters; at a hostile base, players can sneak or fight their way in to use one.
- **Salvage a way out:** wrecks can be restored into working ships (section 12).
- **Last resort:** respawning at home always works, but the ship and gear stay where they were, waiting to be recovered.

## 15. Combat

Combat happens on foot, between vehicles, and between structures, and it should feel satisfying in all three. In every case damage goes through layers: shields first, then devices and hull. Combat is usually optional (pillar 5), but the richest discoveries are guarded, so a player who avoids all fighting sees less of the galaxy.

**Combat feel**

Fights should feel punchy and readable: tight, responsive shooting with heavy feedback, where every hit visibly does something.

- **Responsive shooting:** low input latency, crisp aim-down-sights, learnable recoil patterns rather than random spread, and hits that register the moment they land (predicted on the client, confirmed by the server).
- **Heavy feedback:** a distinct, punchy sound per weapon, muzzle flash, impact sparks and debris that match the surface hit, hit markers, a clear kill confirmation and a brief camera kick.
- **A spent round slows and drops** (owner, 21 Dec): an unpropelled round holds near its full speed for most of its range, then slows sharply and drops in the last leg, doing less harm as it slows, and falls rather than vanishing; a rocket keeps its thrust until its burn ends, then explodes where it is (owner, 21 Dec: "Rockets explode once their burn ends."). Energy bolts and beams keep their reach.
- **Shots you can see and hear** (owner, 15 Nov): people's shots, energy bolts and rockets travel slowly enough to see, bright, and every gunshot is LOUD. A gun gives a muzzle flash and kicks; a bow or crossbow twangs, and the arrow thuds where it lands. Swings whoosh, and a strike that lands thuds. A projectile that hits makes a sound that confirms it, and whatever is hit cries out. When the player lands a hit, the thud is heard clearly at any distance and a confirmation ring shows round the reticle. A sleeper looking at someone who shoots at them must clearly see and hear it. Anyone whose shots can be seen or heard is drawn too, out to the range of their fire, and every shot leaves the muzzle at any range, never the feet (owner, 24 Nov). Vomiting is somewhat loud.
- **Enemies react:** guards flinch, stagger and take cover; damaged ships trail smoke and fire; creatures recoil.
- **Gib or vaporise** (owner, 13 Nov): a body killed by explosives breaks into pieces of itself, with sparks and smoke instead of blood for robots, and energy weapons leave ash and a scorch. Which one comes from the weapon. The pieces have real collision and settle on the ground, and loot always drops where the body was, except after disintegration. **Disintegration** (owner, 13 Dec): a disintegrator's hit, the epicentre of a nuclear blast and the whole area of an antimatter blast leave nothing: bodies are vaporised with everything they carry, and containers with everything in them.
- **Visible destruction:** blocks show scorching and cracks as they lose hit points, then break away in chunks; shields ripple where they're struck; hull breaches vent atmosphere; destroyed devices burst.
- **Wear isn't damage** (owner, 25 Nov): the age cracks on places are paint, laid on by age, and hit-point damage has its own look drawn on top. The two never mean the same thing, so nothing is drawn twice.
- **Every weapon feels different:** sound, kick, rate of fire and impact all match the weapon's job (section 9), so switching weapons changes the fight.
- **Shots damage everything** (owner, 17 Nov: "Any weapon from any source should be able to damage any block or ground"), and there is one rule for damage to blocks (owner, 23 Dec: "There should always have been one rule for outgoing damage to blocks"). Every shot and blast, anyone's, damages what it hits: blocks, place pieces, doors, dressing, wrecks, vehicles, props, trees, plants, boulders and the ground. Trees, plants and boulders have real hit points and fall at zero. Weapon damage yields no materials; which tools extract them is set in section 9 (Sleeper tool). **Everything is solid** (owner, 30 Nov): every place, piece and object stops ships, vehicles and shots, wherever it is and whoever is near; only flat floor clutter is walked over by people.
- **Ship weapons too:** turrets visibly track, heavy guns shake the command chair, and plasma bolts and rockets are easy to read in a busy fight.
- **Smooth under load:** debris and effects are capped and pooled so big fights keep a steady frame rate (guiding rule 1).

**Warned, never ambushed: inaccuracy and warning shots**

Hostile fire is deadly when it lands: a heavy turret will vaporise a player on foot. What keeps that fair is that it never lands without warning, and that big guns struggle to hit small targets. Damage is never scaled down.

- **Warning shots:** when any hostile opens fire on a player, its first shots are deliberately wild. They're guaranteed to miss, but land close enough to see and hear, so the player always gets a moment to react. Hostile turrets are the exception (owner, 21 Dec: "I think there should be an in accuracy value per current type, rather than a guaranteed miss from hostile turrets."): they fire no guaranteed misses; each turret type has its own inaccuracy value, and the accuracy ramp below still applies (Planning's reading). Those inaccuracy values apply to every ship-mounted weapon, the player's own turrets and fixed guns too (owner, 21 Dec: "This is important as it would be very, very easy for a ship mounted weapon to kill a human target at range with perfect precision. This is a natural counter to that.").
- **Accuracy ramps up:** after the warning shots, accuracy climbs quickly (reference: over about 2 seconds) to the baseline for that shooter against that target. Breaking line of sight resets it.
- **Scale sets the baseline:** every weapon has an accuracy stat for its class and type, and the size gap between shooter and target decides how well it hits.

| Shooter's weapon class | Target on foot | Small craft | Mid-size vessel | Large ship or base |
| --- | --- | --- | --- | --- |
| Infantry small arms | Good | Fair | Poor | Very poor |
| Fixed guns | Fair | Good | Good | Good |
| Turrets and heavy turrets | Very poor | Poor | Fair | Very good |

- **Weapon type adjusts it:** miniguns spray (lower accuracy, high rate of fire), rail guns and lasers are precise, rockets track slowly, and artillery only hits big, slow targets well.
- **Slower projectiles:** shots travel at a visible speed, and heavy guns are the slowest (reference: about 250–350 m/s, against about 600 m/s for small-craft guns), so a fast ship can jink and dodge heavy fire. Rockets and artillery are slower still, about 145–185 m/s (owner, 22 Dec: "keep current speed").
- **Creatures** follow the same idea: their first attack is a telegraphed lunge or charge that can be dodged.
- The IMPACT warning shows only while piloting, as a cockpit warning. On foot, falling, jetpacking or flung, there is none (owner, 8 Nov).
- All accuracy, ramp and projectile-speed values live in data, so the deadliness can be tuned.

**On foot**

- Weapons have distinct jobs (section 9); armor and boosters reduce damage.
- Damage is plain health loss; there are no wounds or ailments to treat after a fight.
- Stealth is viable: melee takedowns are silent, and alarms (section 16) punish noise.

**Vehicle and structure weapons**

| Weapon | Mount | Range (reference) | Use |
| --- | --- | --- | --- |
| Gatling and cannon | Fixed gun | Short | Dogfighting, ground attack |
| Rocket launcher | Fixed gun or turret | 735–900 m | Anti-armor, anti-device |
| Minigun turret | Turret | 600–850 m | Anti-fighter, anti-infantry |
| Flak and point defense | Turret | Medium | Shoots down rockets and small craft (any shot can hit a projectile, owner, 13 Dec; these are best at it) |
| Plasma turret | Heavy turret | 900 m | Shield-stripping main battery |
| Artillery turret | Heavy turret | 1,100 m | Long-range siege |
| Mining and salvage lasers | Fixed gun or turret | Short | Tools, not weapons: slow on blocks (owner, 23 Dec, of the Sleeper tool; Planning's reading for these) |

- **Mounts are sizes, not classes** (12 Nov): hand-held, placed (1 cell), fixed guns (what were the hover and small-vessel guns), turrets (mid-size) and heavy turrets (large). Any of them goes on any structure that fits and powers it. Ship weapons start with machine guns, rockets, lasers and railguns. Energy weapons draw from the capacitors.

* **Turrets sit wholly inside their blocks** (owner, 12 Dec): a turret's blocks contain its whole sweep, with barrels at most half its footprint and the air round its head part of the block; nothing rises, retracts or swings past it. Footprints and fixed-gun sizes are in ship-weapons-spec.md.
* **Fixed weapons** (fixed mounts) are fired by the pilot and fire where the vessel points, and are built first; **turrets**, later, aim on their own (AI) or under a gunner's control.
* **Ammo** is drawn from the structure's shared storage, by caliber. Running dry mid-fight is a real risk on long voyages.
* **Turret AI** holds its fire while any block of our faction is in its cone of fire (owner, 23 Dec), shows when it is holding (owner, 24 Dec), and aims at the closest hostile target (owner, 2 Dec; this replaces the old priority order of players, vehicles, then devices), retargets immediately after a kill, and can be set to aim at hull or at devices.
* **Detection:** scanner blocks show contacts on the radar and the map; their range depends on the block and the target's size. The visor's radar is always there, with no device (owner, 2 Dec).

**Shields**

Shield generators come in tech tiers, never by size class (owner, 4 Dec: "They become heavier, but more energy efficient and cover a wider area"). Each tier is heavier than the one below, draws less power for what it holds, and its bubble covers a wider area. The capacity of each tier is still to be set.

- **Shield bubbles** (owner, 12 Nov; one-metre-grid.md, Shields). A shield generator puts a bubble around itself, centred on it, set on the generator to a sphere or an oval whose orientation can be changed (owner, 21 Dec: "I think we should have options. To make it a bubble or an oval, and we can change the orientation of the oval"), and the bubble takes hits before the plating. Switched on, it builds up rapidly on power; a hit subtracts and it keeps rebuilding. Reaching 0 or below **fries the generator**, which must be repaired before it works again. It stops lasers, rockets and similar fast projectiles, but not shots fired inside the bubble or collisions with ships and structures.
- **A bubble grows from its generator** (owner, 14 Dec): switched on, it expands outward from the unit to its full size, fast at first and slowing as it nears it, on a curve (owner, 21 Dec). A bubble inside a bubble is safe, such as a docked craft's inside its carrier's; only bubbles that touch burst, both of them, breaking both shields (owner, 21 Dec: "A bubble inside a bubble is safe. It's only when the bubbles touch, both would burst a break the shields.").
- **A bubble shows its health** (owner, 21 Dec): its opacity follows its health, so a worn shield looks thinner. Frying is made obvious: at the moment a shield fries, by touching another bubble or by being shot down to zero, it flashes white, then breaks into shards and is gone (owner, 21 Dec: "It would be good if it broke into shards"), with a weird glass-shattering sound (owner, 21 Dec). A shield switched off isn't fried and fades as before.
- **Shots go one way through a shield** (owner, 21 Dec): outgoing shots pass, incoming ones don't. An incoming shot with a blast radius that explodes on the outside of the shield damages nothing inside it.
- **Several shields per ship, as long as their bubbles don't touch** (owner, 12 Nov). Big ships carry several to cover their length; parts outside every bubble are unprotected, and one fried generator exposes only its own area. **Bubbles that touch fry every shield generator involved**, wherever they meet: two on your own ship, or yours and another ship's.
- Recharging burns fold crystal (shared/Items/data/power.json). The 15 s cooldown after a shield breaks, and no recharge under fire, are replaced by the 12 Nov rule above: a shield keeps rebuilding under fire, and at 0 its generator is fried until repaired.
- Every weapon has a shield-damage multiplier: plasma strips shields, rockets punish hull and devices.
- With the generator fried, hits in its area land on blocks and devices. Shield extenders and charged armor raise capacity.
- Shields must be down to warp, so retreating is a commitment. Building inside a shield is allowed (owner, 21 Dec: "there's no reason to block building inside a shield").

**Disabling instead of destroying**

Targeted destruction sets up capture: kill thrusters to stop a ship and generators to drop its shields and turrets. A disabled ship is a boarding target (section 16); a ship whose core is destroyed goes derelict.

**Collisions and crashes**

- Impacts deal damage by speed and mass: when a ship hits another ship or the ground, blocks and components at the contact point take damage on both sides, a harvester rammed into blocks like anything else (owner, 23 Dec). A crash is spread over the blocks round it: their resistance counts, their flat armour doesn't (owner, 23 Dec). A gentle bump does nothing.
- High-speed impacts with the ground blast a crater in the terrain, scaled to the impact and capped.
- A ship shot out of the sky falls, crashes and leaves a crater and a wreck. The wreck keeps whatever survived and can be salvaged, claimed and restored (section 12).
- **No two crashes alike** (answering the owner, 16 Nov: "the crashes all look the same"; docs/ship-forms.md). A crash's faction comes from the region. Each crash rolls how it came down (a belly slide with a gouged trench, nose first, broken into sections along its path, on its side, upside down, half sunk, or buried with only the stern showing), what broke (a crumpled prow, torn decks, drives and pods thrown into a debris field) and its age (fresh and smoking, or old, rusted and overgrown). The terrain is cut to match.
- Ramming works, but it hurts the rammer too.
- Landing, docking and nudging at low speed never cause damage.
- The rules behind this live in a separate, simple physics module (section 22).

**Where each class fights:** every class fights wherever it can go. Ground combat stays relevant to the endgame because invasions land troops on foot and bases are taken room by room.

## 16. Boarding and core hijacking

Any enemy structure with a core (an outpost, a fortress, a small vessel or a capital ship) can be captured intact by fighting to its core and hijacking it. Shooting it apart stays an option, but capture is the high-risk, high-reward path, and it turns enemy assets into the player's next rung on the scale ladder.

&#91;embedded content: boarding assault · 6 steps, 1 decision, 1 failure branch\]

**Three ways to deal with an enemy structure**

| Path | How | What the player keeps | Cost |
| --- | --- | --- | --- |
| Hijack the core | Board, reach the core, run the Hijack Tool to completion | The whole structure: hull, devices, cargo, docked craft | A fight through the interior, then a long channel under fire |
| Destroy and claim | Destroy the core; the structure goes derelict; place your own core | Whatever survived the fight; intact components can also be pulled out whole and reused | The core room is usually wrecked; other players can claim it first |
| Destroy | Shoot it apart from outside | Loot, and salvage as construction components; claim the wreck with your own core to take its surviving components whole | Fastest and safest; lowest reward |

**Recovering components.** Once you have claimed a wreck with your own core, its surviving components (thrusters, generators, turrets, shields, seats and the rest) come off whole with the Sleeper tool, since they are then attached to our core, once they are repaired, and can be fitted to the player's own builds (owner, 4 Dec); a wreck's devices start broken (owner, 16 Dec), and a damaged one comes back as components by its health (owner, 6 Dec). Before that, any block taken off it comes back as its construction components. Unlocks are the gate (owner, 12 Nov): a recovered device stays dark, even on a claimed wreck, until it is unlocked; it can still be salvaged or stripped of its plating (progression guardrails below). A device a teammate has unlocked is never dark: any teammate can use it (section 7).

**Targets** (reference values for tuning)

| Target | Class | Core security | Typical defenders | Breach routes | Hijack channel |
| --- | --- | --- | --- | --- | --- |
| Outpost | Small base | Level 1 | 2–6 guards, 2–4 turrets | Doors, walls, roof | 30 s |
| Fortress | Large base | Level 2 | 10–20 guards, internal turrets | Blast doors, breaching charges, vents | 60 s |
| Small vessel | Fighter or shuttle | Level 1 | Pilot only | Force a landing, then the core | 15 s |
| Capital ship | Frigate, freighter or patrol ship | Level 2 | 4–12 guards, internal turrets | Dock at an outer door, cut the hull, boarding pod | 60 s |
| Heavy capital ship | Warship or flagship | Level 3 | 15–30 guards, internal turrets, a vaulted core | Cut the hull, boarding pod, sabotage the shields from inside | 120 s in 3 stages |

**Hijack rules**

- **Hijack Tool.** A handheld device in three tiers, unlocked in the tech tree. Its tier must equal or beat the core's security level.
- **Channel.** The player holds interact at the core. Taking damage pauses progress; progress decays slowly while nobody is channeling. Up to 3 players can channel together for a shorter time, with diminishing returns.
- **Staged cores.** Level 3 cores hijack in three stages; each stage completion triggers a defensive response (the guards already there converge, a bulkhead seals, a power surge), so the squad must hold the room.
- **No hijack while powered shields cover the core room.** The squad must cut power, destroy the shield generator, or sabotage it from inside.

**Interior defenses**

- **Guards** patrol, respond to noise and converge on the core when the alarm rises.
- **No locks. Every door opens by hand, doors in NPC places close again on a timer (owner, 9 Nov), and key cards don't exist, and blast doors only look heavy. A core sits deep in a vault room, protected by depth, guards and turrets, and sometimes behind transparent blocks the squad can break through, never behind opaque walls, so it stays visible; it sits low, away from the loot (owner, 13 Nov). Stealth, force or cunning is the choice of route, never of key (pillar 5)**. Hidden rooms stay, and false walls and ceilings hide loot caches, never scripted ambushes (owner, 3 Dec; section 5). Lockdown is the one exception (owner, 4 Dec: "Lockdown is an exception, as previously discussed"): bulkheads sealed at alarm level 2, or by a staged core's response, don't open by hand. A settlement that won't have you (barricaded, barred or hostile) may bar its doors against you, since the player can break in by other means (owner, 3 Dec).
- **No chairs on others' cores** (owner, 17 Nov). A command chair on a structure whose core isn't yours can't be sat in: take the core first, by replacing it with ours or hacking it to the Sleepers (owner, 4 Dec).
- **Internal turrets** wake at alarm level 2 and fire on anyone not of the owning faction.
- **Decompression.** Cutting the hull vents connected rooms to vacuum. Suited players survive; unsuited guards suffocate; robotic defenders are immune.

**Alarm escalation**

| Alarm level | Trigger | Response |
| --- | --- | --- |
| 0 — Unaware | Undetected boarding | Normal patrol routes |
| 1 — Alert | A guard sees a player, or a loud breach | Guards converge on the last known position |
| 2 — Lockdown | Combat inside for 30 s, or a hijack starts | Bulkheads seal and internal turrets wake |
| 3 — Last stand (heavy capital ships only) | Hijack stage 2 completes, or hull below 25% | Self-destruct countdown (reference 180 s); finishing the hijack cancels it |

**After capture**

- Ownership moves to the player faction. Interior turrets switch sides; any remaining guards fight on until cleared.
- The structure reboots: warp drive and weapons stay offline for a cooldown (reference 120 s) while the core resynchronises, so a captured ship can't jump out of a fight at once.
- Damage persists. Hull breaches, wrecked devices and spent ammo must be repaired and restocked.
- The owning faction's standing drops sharply.

**Progression guardrails** (so capture doesn't skip pillar 4)

- Hacked components (captured with a structure or recovered from one) stay dark until the player has unlocked them (owner, 12 Nov: unlocks are the gate); until then they can only be salvaged or stripped of their plating. The player can't craft new ones until the recipe is unlocked either.
- Heavy capital ships appear only in high-danger sectors. A squad realistically needs capital-tier gear just to survive the boarding.

**Multiplayer**

- There's no PvP: only NPC-owned structures can be hijacked, never player structures.

**Kept simple**

- NPC capital ships carry no small craft. Players can still dock their own small and hover vessels on a captured ship.
- There is no crew system for now. Player ships don't carry NPC crew, and a captured ship is flown by players. Defenders of a ship or base can surrender like anyone cornered (section 17, "Pressure works both ways"), but they never join the sleepers' crew. NPC crew on player ships is not ruled out: its feasibility is reviewed later, as the systems it would need mature (owner, 1 Dec). NPC ships already have working crews ("NPC ships work", section 17).

## 17. NPCs, factions and threats

Nobody ever talks to the player, and there are no written logs (owner, 26 Nov), so people speak with their bodies: an unarmed person with a gun pointed at them raises their hands or waves it off defensively, guards warn and aim, traders beckon, and the frightened cower. People should seem intelligent and communicative while being simple and reactive underneath: small rules that combine into moments that surprise the player and make someone look smart. A group never reacts as one: each person or animal startles at its own speed, children and the young more slowly, and the reaction ripples outward instead of every member switching at once. Robots are the exception: they act in sync, all turning at the same moment, with no fear or hesitation. People show who they are through routine, looks, gear and behaviour, with trading and everything else done through menus. The player speaks the same way, through a gesture wheel. Each settlement keeps its own standing with the player, which changes how its people treat them. Robbing people is possible, and it's a real, costly choice: they remember, and word spreads. Which way a sound came from can be shown as an option. Gestures are the same on every world (owner, 30 Nov; replacing the 26 Nov per-world gesture dialect): culture changes only their accent, how big and how quick they are and how far apart people stand. Examples are to be seen first, since procedural animation for this is a big call. As a rule, high-tech survivors and factions use vehicles and weapons the player could construct with the right unlocks; low and mid-tech peoples are the exception, using the gear of their own era, such as carts, diesel trucks and old guns. High-tech craft are built from the same blocks and blueprints as the player's, and their guns are the same weapons, with unique alien gear revealed by finding it (owner, 7 Dec). Seven factions give the galaxy its politics. One is the main enemy, one can never be reasoned with, and the rest can be traded with, helped or crossed. Standing with each is a number the player moves by what they do, and factions fight each other around the player, as bands, raiders and towns do among themselves by temper, with the same combat they use against the sleeper (owner, 16 Nov), so the galaxy has battles to stumble on.

**Masses** (owner, 19 Dec: "I think we should allow for NPC masses"). People, infected, machines and others can be met in masses as well as small groups, where their world calls for it: a horde of infected chasing people through ruins, refugees filling a road. A mass can be guided by a few: captives herded by gunmen, refugees led by guards (owner, 19 Dec). They are encounters, not staged events. Sizes are whatever the frame budget can carry.

A hostile group fights together (owner, 9 Nov): when one member is attacked or killed in sight or earshot, the whole group turns hostile, and what any of them sees or hears, all of them know; each still turns at its own speed. People out in the world react by their group's stance like anyone else (owner, 13 Nov): they greet, beckon, watch, wave the player off, warn, ignore or threaten, and run only when frightened, or when they're children or timid. Each person has a mood of their own (owner, 11 Nov): calm, uneasy, scared, angry, grieving, drunk or content. Events move it and it settles back over time, and it drives their pace, posture and gestures, and whether they flee or fight.

**Retreating aboard doesn't end a fight** (owner, 2 Dec, to the Director). If they're attacking you and you retreat into a core structure, they pursue you inside or shoot at it, by context. A structure in Base mode they try to follow you into, and failing that they attack the structure. A ship they follow you into if they can path through its door; if they can't (it took off, or the door is too high to reach), they shoot at it: at windows if they can see you through them, and at thrusters and any other exposed soft components they can hit. If there's no way into the structure, they try to make one (owner, 2 Dec). Windows let sight through but stop shots until they break, like foliage (the Director's rule, 2 Dec), so they shoot a window out to get at you. Exposed soft parts are the outside devices not under armour (thrusters, windows, lights, landing gear, doors, turrets, field emitters, scanners). Armed people do all of this; wildlife follows you in where it can, or searches. They breach with their own kit, keep at it while they know you're aboard, and open with wild warning shots (owner, 2 Dec).

**Grief** (owner, 26 Nov). People kneel at a body they find or a death they see, and call their group over.

**Pursuit, paths and who fights whom** (owner, 16 and 17 Nov). Every NPC moves on a path in every state, indoors and out. A chaser that can't reach its target waits at the nearest spot it can reach (a ranged one shoots if the line is clear), while climbers and leapers try their own way; after about 10 to 20 seconds, by temper, it gives up and goes back to its territory, home or routine, and comes back if the target is in reach again within about a minute. Only wall climbers go up and down cliffs and sharp slopes: people and ordinary animals keep to the slopes and drops they could walk. NPCs path round each other and never push through or overlap, and they treat other bodies as obstacles when they attack: a shot only with the line clear, and no blow or charge through an ally. Aggressive animals go for every person anywhere, people everywhere treat aggressive beasts and Husks as dangers, and predators hunt other animals. Some groups keep collared beasts that stay on their side, and hurting one turns its group on you. Every shot, blow and blast is heard by its loudness, structure turrets and mounted guns included, and everyone in range flinches and looks, then flees, takes cover or comes at the shooter by temper and nerve. People keep clear of dangers they've seen, armed adults stand and shoot by their own nerve, each person decides for themselves, and the badly hurt run.

**Aboard a ship** (owner, 1 Dec). An NPC can end up aboard a sleeper's ship, if only by following the sleeper in. It is a passenger, not crew; NPC crew on player ships waits on a later review (section 16, "Kept simple"). It generally stays aboard and rides with the ship through take-offs, warps, folds and landings like anything else aboard, and it doesn't walk out of a ship in flight or into vacuum unless it's panicked. The owner assumes a panicked one can get out somehow. It is then where the ship's rules put a body that leaves: drifting in open space, or, like a sleeper stepping out mid-jump, floating beside the ship at the destination.

**Factions**

| Faction | Role | Default stance | Where they are | What they offer | What they throw at you |
| --- | --- | --- | --- | --- | --- |
| Vharn Dominion | Expansionist empire; the main enemy | Unfriendly, quick to turn hostile | Fortress worlds, garrisons and outposts on most planets; scouts and outposts on rim worlds (later) | Little by trade; their best tech comes by capture | Infantry patrols, base invasions, fortresses, heavy capital ships |
| Kessari Clans | Self-aware robot clans resisting the Dominion | Neutral to friendly | Machine villages and relay spires on many worlds | Salvaged parts, repairs, reward weapons | Machine raiders if wronged |
| Meridian Combine | Human corporate fleet and colonies | Friendly | Stations and colonies in the inner arms | Ship parts, repair and healing services | Patrols, if crossed |
| Ledger Exchange | Neutral merchant guild | Neutral; can't be made hostile by accident | Trading stations at markets, hubs, exchanges and junctions on live trade lanes (owner, 13 Dec; trade-routes-proposal.md) | Trade, repairs, fold crystal and fuel | Station guard ships if attacked |
| Carrion Reavers | Pirate clans | Unfriendly | Hidden asteroid bases at system edges | Black-market goods if friendly; buried treasure caches | Ambushes, raids on haulers |
| Freeholders | A faction born from survivors, self-interested like any collective (owner, 30 Nov) | Neutral | Farms, mines and small outposts | Local trade, a safe place to respawn | Town militias, if crossed |
| The Husks | A legacy of the collapse that spreads like a virus: people of every race hijacked by worm parasites, hostile to all life, and animals a Husk takes rise as Husk animals with worms from their openings (owner, 17 Nov), mildly psionic and more so as they cluster, and the worm masses and ships they fill | Always hostile; can't change | Infested worlds, stations and derelicts; thickest near the core and in dead regions | Unique materials, taken by force | Husk swarms, Husked crews and ships, worm masses in infested POIs |

**Standing**

| Band | Range (reference) | Effect |
| --- | --- | --- |
| Hostile | Below 6,000 | Attacked on sight; no trade |
| Unfriendly | 6,000–11,999 | Attacked in their territory; no trade |
| Neutral | 12,000–17,999 | Trade allowed |
| Friendly | 18,000–23,999 | Discounts; their teleporters and healing booths open |
| Honored | 24,000 and up (cap about 30,000) | Best prices; minor offences forgiven |

- **Gain** standing by killing the faction's rivals and predators in its territory. Standing moves only by what you do.
- **Lose** standing by attacking members, destroying or hijacking their cores, or mining and building in their territory (about 1 km around their bases).
- **Rivalries:** helping one faction moves standing with its rivals. Kessari and Meridian both oppose the Dominion; Meridian hunts the Carrion Reavers.
- **Repair:** envoy consoles at neutral stations accept reparations to restore lost standing.
- **Unclaimed space** has no faction territory at all: no penalties, no protection.

**Factions and the people on the ground** (owner, 30 Nov)

- **Power decides.** Factions hold orbit, ships, fuel and medicine; survivors hold land, hands, water, food and ore. Every faction, the Freeholders included, takes from the people beneath it because it can.
- **One relation per faction and settlement,** rolled by rule like mixed occupancy, never one stance per faction: tribute or protection, a company town working a faction mine, dependency on its water or medicine, conscription, a client militia armed against a rival, neglect, clearance off wanted land, or extermination. The same faction protects one town and burns the next, by what each is worth to it.
- **Any faction can commit genocide, each by its own logic:** the Vharn by conquest; Meridian by policy (quarantine burns against the Husks, squatters cleared off old corporate land); the Ledger by embargo and by arming both sides of a feud; the Kessari by machine reasoning (culling possible Husk carriers); the Freeholders by feud and raid over water and land; the Reavers by slave raids. Fear of the Husks gives every faction a reason the player can't always judge.
- **How a faction treats sleepers and how it treats a settlement are separate.** Meridian can pay well for salvage while burning the town next door.
- **Unscripted, seen three ways:** a world's recent past is rolled when it is made, so a first visit finds aftermath (burned villages with quarantine marks, fenced labour camps beside a mine, tribute stacked at a pad, mass graves, hangings and other remains of executions (owner, 19 Dec)); while a sleeper is there it happens live (a clearance, a tribute shuttle landing, a raid over the ridge); and on return the one catch-up path rolls what happened while the world was frozen. Catch-up touches only unclaimed things, so a sleeper's base is never raided while nobody is there. What happens stays, since places don't regenerate.
- **The factions are a world layer:** who holds each stretch of planet and space, their sites, each relation and the events they make, rolled from the seed beside the other layers.

**Demands: tolls, tribute and tithes** (owner, 30 Nov). The same rule falls on sleepers and on survivors, so a tribute crate filled in a town you're visiting is the same act as one filled at your base.
- **When:** inside the faction's territory only; by standing (hostile attack without asking, unfriendly and neutral demand, friendly and honored wave you through); only when they outgun you, by one comparison of the two sides (guns and armour on foot, guns and hull mass for ships), so growing stronger buys you out of it; and only when you carry or store something worth taking.
- **Who asks:** by each faction's temper. The Vharn stop you anywhere in their territory, Meridian at checkpoints, Freeholders at their town gates and roads, Reavers ambush in the lanes and often don't ask, the Kessari rarely, and the Ledger never.
- **How:** on foot a patrol blocks the way, the leader raises a flat palm and the guards raise their weapons unaimed; in flight a ship matches speed alongside and fires a warning shot across the bow; at a base a delegation lands at its edge, plants the faction's flag and sets down an empty tribute crate, and a light on the flagpole counts down their patience (steady, slow blink, fast blink), then they leave. A base's first visit comes once it has power and has stood a while, then on the faction's own schedule by the galaxy clock. Paying readily brings visits sooner and asks for more; fighting them off moves standing and brings the raid.
- **Pressure works both ways.** A sleeper who pressures a person, a group, a ship or a base past its surrender point (body-language-and-sound.md 2: weapon, aim, distance, company and memory; for a vessel, weapons trained on it, relative strength, warning shots and damage taken) can demand from it the same way. A target that can still run flees and drops what it carries; one cornered or given up surrenders, and that is when a demand can be made. A sleeper can surrender too (owner, 30 Nov): Hands up in a fight makes a faction that would demand stop shooting and demand instead; a hostile one ignores it.
- **A demand on someone who has surrendered is a robbery** (owner, 30 Nov), seen and remembered as one, with robbery's full cost (body-language-and-sound.md 5.4: about 1,500 standing for a seen robbery, double for killing someone who surrendered): robbing pays now and costs later.
- **Settlements keep their own standing** (owner, 30 Nov), on the same bands as factions and apart from them. Envoy consoles can't mend it; amends are made in person.

**Signals** (owner, 30 Nov). The player's gesture wheel has seven signals (owner, 30 Nov): **Wave**, **Yes**, **No**, **Trade**, **Hands up**, **Threaten** and **Thumbs up**: thanks and approval (owner, 30 Nov). After a trade or a gift it thanks, earning the small goodwill Thanks gave; otherwise it's for fun, and people answer it by temper (a grin, a laugh or a thumbs up back from the friendly, a shrug from the wary, a taunt from raiders). Yes, No and Trade read by context: No keeps someone back, refuses a demand or offer, or turns down a greeting (Stop folds into it); Yes agrees (Thanks moves to Thumbs up). Beckon and Point leave the wheel (today's wheel: Game.Gestures.cs) but stay NPC body language, so people still beckon, point, warn and thank you (owner, 30 Nov: thanks stays a helpful gesture for NPCs). The wheel is how you deal with people; there is no interaction key.
- **The prompt names the signal**, with its icon: "Signal: Trade", "Signal: Demand tribute", "Signal: Pay tithe". The word follows the faction and the place (a toll on the road, tribute at a base, a tithe to a creed); it is one act underneath. **Trade is one signal, read by context** (owner, 30 Nov): to a willing leader or trader it trades, to someone who has surrendered it demands, and with a demand on you it pays. Its symbol is an open hand held out palm up (owner's reference, 30 Nov), drawn in the sign set like every pictogram. The wheel's layout never changes.
- **A signal is seen.** On foot your character makes the gesture; in a command chair its pictogram (from the sign set) shows over your vessel, within contact range. NPCs and co-op players read both like any body. Only the pilot's signal speaks for a vessel; a base's leader is whoever sits in its command chair.
- **Vessels' body language** is their behaviour first (matching speed, a warning shot, turrets swinging on, turning away to refuse, backing off to let you go), with the pictogram over the hull for the signal itself: halt, drop, go, refuse, threat, trade (the open palm), and distress (owner, 22 Dec, the SOS row in root-fix-tasks.md F49).
- **The trade screen opens when the other side answers** (they nod and step forward; their ship holds station). It is the one trade screen. A demand is a value in fragments, set by the demander's temper and the pressure on the other side; the giver always chooses what and how much to hand over (owner, 30 Nov), with the demanded total shown against what is chosen; the taker sees what is given and accepts or leaves. Giving less than the total is allowed, and the demander's temper answers it: Meridian may let you go, the Vharn take it and still attack, Reavers board you if they can. An NPC giver chooses by one rule (fragments first, then its most valuable goods, sized by its fear). No haggling. Goods go to your pack on foot (overflow as a bag) or to the vessel's storage by its fill order from a chair. Everyone aboard sees the screen; only the pilot confirms.
- **Markers:** a key places a marker where your cursor points, seen by the other sleepers (owner, 30 Nov), for "over there" and "come here" now that Point and Beckon have left the wheel.
- **The offer holds** until contact is broken (out of range or sight), the trade is made, or violence breaks it (more than a set amount of damage dealt by either side after it began).

**AI threats**

- **Drones are allowed.** The owner withdrew the old no-drones rule on 9 Nov 2026. Attack drones, Empyrion-style drone waves and working drones (crop, cleaning, factory) are all fine, and follow the same procgen rules as everything else.
- **Animals with implants** (owner, 14 Dec: "animals could have implants, too. Imagine, an animal with an implant that boosts intelligence so it behaves like a regular npc"). An animal may carry implants as any person may; one with an intelligence implant behaves as a regular NPC, with the person's brain on its own body, and stops being wildlife.
- **Robots are as varied as animals** (owner, 10 Nov). Their bodies come from combined parts (legs, treads, wheels, hover, many-legged walkers, arms and tool heads, chassis and sensor heads), from crawler to giant, by era and maker, in roles from workers, haulers and farm machines to guards, sentries and scavengers. Drones include quadcopter and fixed-wing scouts, spotters that call others in, armed drones, and suicide drones that dive at their target and explode, with a buzz you can hear coming. Wear shows as rust, missing panels and limping.
- **Crewed vehicles:** every NPC vehicle is built from blocks and components exactly like the player's, and NPCs man its stations: a pilot flies it and gunners work its turrets. Kill a gunner and that turret goes quiet; kill the pilot and the ship drifts while anyone living is still aboard, then slows to a stop and holds while it has power, as the Sleepers' own ships do (Planning's call, 28 Dec, from the owner's 22 Dec ruling on ours). Boarding (section 16) and picking off crews are real tactics.
- **NPC ships work** (owner, 1 Dec). Every NPC ship, the start sky's trader and scout included, is a working ship in its faction's style (ship-forms.md):
  - **Everything a ship needs to operate,** from the player's own parts, with working rooms: crew quarters, galleys, engine rooms, control rooms and the rest (ship-forms.md, "Interiors that work").
  - **A command chair a person can get into and out of,** and a cabin door they can leave by. The pilot is a real person who walks aboard through the door, takes the chair and gets out at stops. A small trader has only its pilot; bigger ships carry crew by role: gunners, engineers, passengers.
  - **Cargo from a loot table,** and some fuel in storage (fuel lives in storage; there are no fuel tanks).
  - **The player's rules, with one exception:** fuel doesn't run down while an NPC flies the ship (owner: "specifically to simplify AI routines, one less thing to track too"). Ammo, shield charge, power and everything else deplete as normal. Air comes from life support, never from cargo. Once a player takes the chair or claims the core, fuel burns as normal.
  - **Doors open by hand** like every other door, until lockdown seals the bulkheads (section 16). Boarding raises the crew's alarm ladder (F42).
  - **The AI rules** need expanding (an outline, to be written out and approved before it is built): what a ship is for (trade runs between towns, scouting circuits, patrols); flying under the same physics and the 1,060 m cap; landing at pads and places, and getting out and back in; reactions to the player; and combat (flee, fight back or call help). Traffic stays placed, not tracked (below).
- **Patrols:** foot patrols around garrisons, crewed patrol ships in faction space, and guard ships around trading stations.
- **Sky patrols:** as in Empyrion, crewed vessels fly circuits over planets: a faction's patrol ships over its territory, and Reaver gunships or a Reaver capital ship over worlds they raid. They're visible from far off, scan the ground as they pass, and answer what they find (a firefight, a landing party, a call for help) with warning, never out of nowhere.
- **Creatures:** every planet generates its own wildlife (section 4): grazers, herds, pack hunters, ambushers, scavengers, swarms and giants, getting weirder the more alien the world.
- Server options set enemy presence, invasion frequency and attack strength (section 19).

**Base invasions**

The Dominion invades player bases with troops sent from its nearby bases (outposts, garrisons and fortresses) or by ship from further away. So does every other faction the player is hostile with: the nearest hostile base of any faction sends the invasion, with that faction's own troops and tactics. The Ledger Exchange and Freeholders never invade, and in Husk-held space the Husks attack from their dens. Knocking out or hijacking a nearby enemy base stops the invasions it sends, so going on the offensive is the best defence. Invasions are announced well ahead, scaled to what the base is worth, and survivable.

**Invasions can be switched off.** The in-game options menu has an Invasions on/off toggle (the host's setting in co-op), changeable at any time. Switching it off cancels any warnings under way and sends an assault in progress home; switching it back on resumes normal scheduling, with the full 10, 5 and 1 minute warnings.

| Time | What happens |
| --- | --- |
| 10 minutes out | First warning on every player's visor and on the base's consoles, naming the attacker, the base it's coming from and its approach |
| 5 minutes out | Second warning; the enemy force appears on long-range scans |
| 1 minute out | Final warning; air-raid sirens start blaring across the base |
| Arrival | Troops land a few hundred metres out from ground vehicles, small vessels or capital ships and assault on foot, backed by their crewed vehicles |

- **Scaled to the base:** the force grows with the base's local resources (stored goods, size, defences) and the number of players present. A small outpost faces a squad; a fortress faces an army.
- **What invaders want:** they damage the base as they fight their way to the core, and try to destroy it. If the core falls, the base goes offline and the invaders withdraw; placing a new core brings it back with every block that survived.
  - **Loot is never at risk:** invaders never take items, and items are never destroyed. If containers are wrecked, each one's own contents spill into a bag that stays until collected.
- **Sirens** keep sounding until the last invader is down or gone.
- **Only when someone is there:** a base with no player in its playfield is never invaded, so nobody logs in to find their home wrecked.

**A living galaxy, without simulating it**

The galaxy feels alive through incidental encounters around the players, not a simulation of everything at once.

- An encounter director spawns small events near players from a weighted deck per region and faction: freighters passing through, a patrol clashing with Carrion Reavers, a distress call, traders arriving in orbit, a crash smoking on the horizon, a Husk outbreak at a station, Kessari miners at work, factions fighting where their territories meet.
- Events use the same crewed, block-built ships and soldiers as everything else, so players can join in, loot, rescue, board or ignore them.
- Nothing is simulated away from players except a few lasting facts: faction territories, POI states and what players changed. Events clean themselves up after players leave.
- **NPC traffic is placed, not tracked** (owner, 25 Nov: "we don't need to track every trader and raider"). NPC travel between worlds, systems and stars isn't simulated: traffic is placed by rule when a world is made. NPC ships can still move between two worlds that are both in play, such as pirates following you up. How much traffic a world has, and what kind, varies a lot (owner, 25 Nov): some worlds are busy, some have none, and some have hostile ships. It comes from the world: its place on the journey to the core, the factions present, its towns and starport, and its occupancy.
- Wrecks left by events can stay as new salvage, so the world remembers what players saw.

## 18. Economy, trading and logistics

The economy is a shortcut, not a second game: a rare trade token turns surplus into what a world lacks, and themed trade routes give explorers a reason to remember where things sell. Trading itself has no friction: one trade screen, no haggling. Logistics is kept simple: one shared storage per structure, plus simple toggles and triggers.

**The trade token**

- **A physical item.** Currency is a rare token, precursor fragments that nobody alive can make or replicate. It is carried and stored like any item and can be lost or stolen. Much of the galaxy is still recovering, so there is no money number.
- Fragments turn up in ruins, vaults and wrecks, and leaders and traders carry them. A trader's purse is limited and tops up over time like its stock.
- **Who trades:** each group has a leader the player can trade with, and traders stand at POIs.
- **Wealth shows** (owner, 13 Nov). A group's wealth is rolled once and sets both what you see (how many people and guards, pack animals and how laden they are, mounts, quality of gear) and what it can trade (purse, stock, the worth of its goods), so wealth can be read before you walk up. The leader is marked by their look and steps forward for a willing group.

**Traders**

- **Where:** trading stations, outposts and hubs, on planets and in orbit. Each trader has a themed stock and a list of what it buys. Its stock comes from an item table that its world's layers shape (owner, 4 Dec: "The world layer should affect their item table"), so survivor traders carry far less fold crystal than a trader on a space station.
- **One trade screen:** buy and sell straight from the player's inventory or the storage of any ship docked or landed nearby, all in one window. Once docked, players can trade from the ship's systems console; there's no walking to a counter.
- **No haggling:** a trader's purse of fragments is limited, and goods-for-goods barter covers the rest (owner, 13 Nov, replacing "no caps: traders buy any amount"). Traders buy what they list at a steady price and restock what they sell over time. Buying always costs more than selling pays, so trading can't print money.
- **Shortcuts:** a sell-all button for each item type the trader buys, and anything in storage the trader wants is highlighted.
- **Prices on the map:** once a trader is discovered, the map remembers what it buys and sells, so players can look up where to sell an item before flying there.
- **Galactic exchange** (owner, 13 Nov). Every trade good has a value in fragments, set by rule: one base value per item from its recipe cost and rarity, which each world scales by what it has and lacks (its deposits, biome, tech level, population and collapse), so scarce or needed goods are dear and plentiful ones cheap. The map remembers the values the player has seen.
- **Standing:** friendly and honored factions give discounts; hostile ones won't trade.
- **Skill points:** excess skill points can be sold to traders and exchanged with them (section 7). How they are priced is for later.
- **Trade lines:** themed traders along fixed routes buy what other traders sell. Finding a profitable line is a discovery reward, and the map shows it once found.
- **Services:** repairs, shield and fold crystal refills, healing and respawn points, bought from the same screen and priced by standing.
- **Shared stock:** fragments and goods are ordinary items, traded from your pack and the storage of any ship docked or landed nearby. There's no trading between players, since every bag and structure belongs to the Sleepers faction (section 7).

**Storage and logistics**

- **One storage per structure:** every container attached to a base or ship adds its capacity to a single shared storage. Fridges make a second shared store beside it, the cold store (owner, 23 Dec; section 8). Lockers (owner, 15 Dec) and furniture that holds things (owner, 27 Dec) are the exceptions. A locker is the bunker's locker made a buildable block, each holding its own contents, outside the shared storage. One a player places opens to everyone (owner, 25 Dec); the start bunker's are each their own sleeper's. A locker's light is green with something inside, red when empty (owner, 25 Dec). Each piece of furniture that holds things likewise has its own contents, open to everyone (Planning's reading). There's one inventory per structure, not one per box, and any container on it opens that same inventory (capacities in section 13).
- **Everything uses it:** constructors take their inputs from it and put finished items back into it; replicators, repair devices and turrets (for ammo) draw from it too, replicators from the fridges' cold store as well. There are no input or output assignments to set up.
- **Between structures:** when a craft is docked, its storage and the carrier's open side by side for drag-and-drop transfer.
- **Auto-miners** hold their ore until a player collects it (section 10).
- **Teleporters and portals** link the player's structures with no range limit: every teleporter the sleepers have built is a destination. Only sending needs power, and only at the moment of sending; nothing is drawn while idle and the receiving end needs none (owner, 12 Nov).

**Home and auto-transmit.** There is one Home flag (owner, 4 Dec): Home is the structure that holds your home cryopod (section 8), and auto-transmit sends there. No structure carries a Home flag of its own. Vessels carry an auto-transmit toggle (a vessel component): with it on, materials the vessel farms go straight into Home's storage while the vessel is within transmit range of Home and Home has space. Otherwise they stay in the vessel's own cargo and transfer automatically once it's back in range or Home frees space. When Home is part full, what fits transfers and the rest waits aboard; nothing is ever deleted. The vessel's console shows the link: in range, out of range, or Home full. A comms array sets the range (section 13; owner, 12 Nov), and a moving capital-ship Home works the same way.

**Toggles and triggers**

Builders control devices with simple toggles, not circuits: there are no logic gates, timers or wiring.

- **Device groups:** any set of devices (doors, lights, turrets, hangar doors, energy barriers) can be grouped and named. Guns too: weapon groups, for ships with many guns (owner, 23 Dec: "We:ll probably need to be able to set weapon groups, for ships with a lot of gun"; root-fix-tasks.md F40).
- **Switches and buttons** toggle a group on or off. Groups also appear on the ship's systems console and can be bound to hotkeys.
- **Built in:** doors open for the player faction on their own and their force fields hold the air, so the common cases need no setup.
- Traps in NPC points of interest come from the place generator's rules, never from per-place scripts (nothing bespoke), and every door opens by hand outside lockdown (no locks or key cards; section 16).

## 19. Multiplayer, game modes and difficulty

GalHack plays the same alone, or in co-op over Steam, and every player belongs to one shared faction that owns everything they build. Difficulty is a set of independent dials rather than one slider, so a group can make survival gentle and combat brutal, or the reverse. GalHack ships without modding support.

**Multiplayer**

- **Steam multiplayer:** co-op runs over Steam. Players join through Steam friend invites, and a group can run an always-on server of its own so the world is there whenever anyone logs in. There's no matchmaking or public server browser: GalHack is made for one group of friends.
- **Any distance apart:** co-op players can be anywhere, systems apart included, and each warps and folds on their own. It must not matter how far apart they are (owner, 25 Nov).
- **One player faction:** every player is permanently a member of the single player faction and can't leave it or start another.
- **Everything is shared:** every player structure belongs to the faction. Any player can enter, fly, build on, repair or deconstruct any of them; there are no locks, per-device permissions or ownership transfers. On ships, players split the work through station roles (section 12). The one exception is lockers (owner, 15 Dec: "the one exception to the whole faction rule. personal lockers per player."): the start bunker's lockers are each one sleeper's, their contents theirs alone; one a player places opens to everyone (owner, 25 Dec), its contents outside the shared storage. Furniture that holds things works like a placed locker (Planning's reading of the owner's rule of 27 Dec).
- **Shared standing:** standing with NPC factions belongs to the player faction, so one player's raid changes everyone's prices and welcome.
- **No PvP.** The only player-versus-player setting is optional friendly fire, off by default.
- **Server settings:** host and admin controls, structure count and block limits, and the mass and volume rules (on by default).

**Game modes**

| Mode | What it is | Who it's for |
| --- | --- | --- |
| Survival | The full game | Everyone |
| Creative | Unlimited resources, no enemies, optional empty world | Designing ships and bases |
| Creative workshop | A creative bubble inside a survival save; designs come out as blueprints that still cost resources to build | Builders who want to design without wasting materials |
| Relaxed survival | No hunger, no air limits, health regenerates | Explorers who want discovery without survival pressure |

**Starts**

- The player picks a seed and always begins on an outer-rim world (owner, 4 Dec: "the player always begins from an outer rim world"): an outer-rim world found by a search of the galaxy's rim stars, rolled like any other (owner, 9 Dec), and a non-hostile world: breathable air and a climate a person survives outside in, so not a vacuum, lava, frozen or barren world (owner, 9 Dec: "the only thing I'd ask is that on start, the bunker is placed on non-hostile world"); as built (F66 slice 5, test-build 9e4f91fa), the start is the first body in the system's list whose air is breathed freely at its middle temperature, with no kind list; a start world is a 16 km world (owner, 12 Dec: "16 km, please"), so the Skiff can climb to orbit from it; it is quiet and safe from big threats because the rim is, by depth, not by any start rule (owner, 9 Dec: "Rim depth is still the barometer of danger. Rim is quieter and safe from big threats then close to the core, we discussed difficulty bands before"). Choosing the world kind is a test option only (section 1, "Start and test options"). No other start rule: the bunker is placed there and the sleeper wakes in it. Same seed, same galaxy.
- **Every start is a cryo bunker.** Whatever the start planet, the player wakes in a cryopod chamber: a small buried shelter where they slept through the collapse. Inside, the climate stays stable and comfortable with breathable air, so even on a dangerous world the player has a chance and a place to shelter. The bunker is built entirely from components the player can build, and carries what it needs to run: a generator, a capacitor and generator fuel in a container (owner, 15 Dec). Those stand in a generator room of their own to one side, through a door, away from the pods; opposite it, through its own door, is a bunk room of the same size, and T1 solar panels stand on a pole above, joined to it through the earth (owner, 16 Dec). An ordinary door at the foot of its stairs seals the room, so its Life Support keeps the air for as long as the fuel lasts (owner, 16 Dec). The bunker has four cryopods: one works for each player, and the other sleepers are dead. In co-op (up to 4 players), a player who joins later wakes from one of those pods, which comes alive for them. They climb out through a hatch or a collapsed stairwell into the ruined world above. A start world is an ordinary outer-rim world (owner, 9 Dec): what is on it and in its system, people, factions, wrecks, radiation and hostiles, is whatever it rolled, and the bunker is the only difference. The bunker lies at the edge of a ruined town or city, away from any living settlement, so the first view outside shows the setting at once: overgrown ruins and abandoned houses, a broken road with rusted cars, and a POI on the horizon worth heading for. The player wakes empty-handed: the first thing they do is make the Sleeper tool, free of charge, in the suit's fabricator, then equip it. Each pod has its own locker on the wall holding the rest of that player's starting kit; a locker stays sealed until its player comes online. It's built from ordinary blocks, so players can pull it apart for materials or reuse it: build onto it, or make it part of their first base. There is no escape-pod start.

**Difficulty dials**

| Dial | Settings |
| --- | --- |
| Cryo bunker contents | Easy, medium, hard |
| Progression speed | Faster, normal, slower |
| Item degradation | Off, low, normal, high |
| Backpack drop on death | The bag (everything not on the Belt) or nothing |
| Food use | Off, low, normal, high |
| Air use | Off, low, normal, high |
| Radiation and temperature | Off, low, normal, high |
| Ore richness | Rich, normal, poor |
| Deposit count | Plenty, normal, few |
| Enemy attack strength | Easy, medium, hard |
| Enemy presence | Off, low, normal, high |
| Base invasion frequency | Off, low, normal, high |
| Crafting and blueprint build time | Faster, normal, slower |
| Mass, volume and block limits | On or off |

## 20. Diegetic UI

**Where everything lives**

GalHack's interface **looks like part of the world** without being built into it. Every panel is styled as the suit's or ship's own tech (screen glass, scanlines, bold paperback colours), but it's an ordinary on-screen interface, not a screen you walk up to. Everything the player manages lives in **one full-screen menu on Tab**. A minimal helmet-visor HUD covers what matters moment to moment, and the game never pauses for the menu. The HUD's layout follows Empyrion's (owner, 9 Nov 2026), in GalHack's own look. The gauges, icon row and temperature are laid out as in the Visor HUD layout below (owner, 15 Nov), which is later. On foot: the toolbar along the bottom with the empty hand last, and the radar at the top right, with the clock below it once there is one (owner, 2 Dec; the compass stays beside it on a world, owner, 6 Dec). In a vessel: a heading tape across the top, a pitch ladder and an altitude bar (in space the readout drops altitude for speed and the nearest body or target with its distance, altitude showing only near a surface, and the camera and controls orient to the ship; owner, 10 Nov), and speed against the vessel's maximum. Every flying vessel handles the same way to control, whatever its class: the same keys, mouse steering and response, mouse turning as it already feels (no settle curve added), and pitch, roll and yaw sensitivity on its control panel. How quick it is still comes from its thrusters, gyros and mass, but turning has a ceiling as well as a floor, so a light ship is nimble without being twitchy. The Tab menu follows Empyrion's too: a ribbon of icon tabs across the top with the screen's name at the top left and close at the top right, and each screen laid out as Empyrion lays it out, with GalHack's own content: the planet map (a gridded globe with a planet info panel and its deposits), the high orbit map (the world and its moons as undetailed objects, with stations and found wrecks), the system map (orbit lines, a sector info panel), the galaxy map (warp lines, names, map markers by distance), blueprints (library list, resources required, an info panel with size and counts), the vessel statistics for the vessel piloted or in range (power and fuel, air, defence, thrust in each direction drawn round the hull, cargo, thrusters), the vessel control panel (name, faction, mass and energy, switches for power, air, shield, lights, thrusters, auto brake and pilot mode, and how many minutes of fuel are left, with no tank gauges or fill buttons, since fuel sits in core storage (owner, 4 Dec: "We still show how many minutes of fuel is left"); device groups and signal logic come later), a constructor (one shared container, never separate input and output, with its queue and template grid, and recipe ingredients shown as item icons with counts in every fabricator and constructor list, amber when short and red when that machine can't make it, names on hover; owner, 8 Nov) and logistics (moving items between your inventory and a vessel's or base's containers, with mass and volume).

**Words on screen** (owner, 8 Nov: "have less summaries in the UIs please! They read as AI slop"). Labels, values, units and icons by default. A few plain words only where a label can't stand alone, never a sentence; no description line under each option, no intro or footer sentences, no tooltip that restates its label. Text that carries real state (a key clash, "NOT YET") stays.

| Need | Where | Notes |
| --- | --- | --- |
| Vitals, hazard warnings, ammo, radar, contacts, hotbar | Visor HUD, always on | Minimal and curved to the visor; fades when all is well; the compass shows on a world only (owner, 6 Dec: "We'll keep the compass, planet side, too. No need to remove"); a round radar sits in the upper right (owner, 2 Dec), with the item notifications below it. It is always there. It shows what the map shows and nothing more (owner, 6 Dec: "For the radar, once we get there, just put the things the regular map detects on the radar, simple"). On a world it is the close part of the map round you (owner, 6 Dec), top-down with N for that world's north, reaching further in a vehicle than on foot; off a world it has no N and works as a dogfight radar, a dot nearer the centre the closer it is to where the camera points; a vital flashes before it starts costing health |
| Inventory, equipment, your stats | Tab menu: **You** | Grid inventory with mass and volume; equipment slots arranged around a 3D paperdoll of your character model (armour, boosters, tools); your stats beside it; drag items onto the hotbar |
| Built-in manufacturing | Tab menu: **You** | The suit's own fabricator for the bare minimum: the Sleeper tool, the handheld scanner, the hoverbike, food, drink, heals, air bottles, a tent and a placeable Portable constructor (scanner: owner, 4 Dec: "It's already in the suit fabricator"; hoverbike: section 9). That Portable constructor, set down on the ground, makes your first core and early blocks |
| Containers, bodies and loot | Two-pane view from **You** (E on a container, body or creature opens it) | Your pack beside the container; take all and store all |
| Game stats | Tab menu: **Stats** | The game's stats |
| Any nearby core's systems | Tab menu: **Core** | The base or vessel you're in or next to: its manufacturing (constructors, replicators, factory, ammo restock), storage, core mode, gravity, auto-transmit, device toggles, power and mass, station roles |
| Tech tree, codex | Tab menu | Locked nodes show what they need; codex entries fill in on discovery |
| Map | Tab menu: Map, plus the visor radar | Every star shown; discovered places marked |
| Trade | Tab menu: Trade, when at a trader | Buy and sell lists beside your and nearby ship storage; sell-all buttons |
| Invasion and severe-weather warnings | Visor HUD and sirens | Countdowns at 10, 5 and 1 minutes. Weather hits themselves (a strike, burning debris) give no warning (owner, 24 Nov) |

**Visor HUD layout** (owner, 15 Nov)

- **Bottom left: the sleeper's gauges.** Bars with values for Health, Stamina, Food, Air (the suit's air supply, labelled Air, not O2) and Rads, in place of bars along the bottom of the screen.
- **Above the gauges: a row of icons.** Helmet open or closed, in vacuum, and near one of the player's core structures.
- **Upper right: the radar** (owner, 2 Dec). Below it the clock, once there is one, then the item notifications (gains and use; alerts stay at the toolbar's far left). The compass stays on a world (owner, 6 Dec) and carries its markers, a scan's ore pings and the Husks' drift; the radar shows what the map shows (owner, 6 Dec).
- **Our structures are marked by their cores** (owner, 16 Dec): every structure of ours with a core is marked at its core, under its name, wherever it is; the bunker is one of them, with no marker of its own.
- **Upper left: the surroundings.** The current temperature. Radiation shows only in the sleeper's Rads gauge (owner, 15 Nov: "We can remove rads from the top left corner").
- **Bottom middle: the toolbar.** The personal toolbar is called the **Belt** (owner, 4 Dec; it was "Bag", and before that "Yours"). "Bag" means only what a sleeper drops on death: everything in the inventory, not what's on the Belt.
- **Notifications** (owner, 16 Nov): every gain of items or blocks (picking up, gathering, the Sleeper tool taking a block back, salvage, loot, crafting output and trades) and every use (eating, drinking, medkits, ammo, fuel and materials spent) shows in the HUD's notification area, with icon, name and count (+ for gains, - for use), merged when the same item repeats quickly.
- **Bottom right, in a command chair: the structure's gauges,** mirroring the sleeper's.
  - The share of capacitor supply in use; over 100% means it draws more each tick than the capacitors can supply.
  - Operating time left on generator fuel, in minutes.
  - AU left in warp fuel.
  - Light years left in fold fuel.
- **In a command chair, the toolbar along the bottom is the structure's** (owner, 15 Nov). It lists the functions the pilot can toggle or trigger in flight: lights on and off, firing the guns, enabling and disabling shields, toggling gravity, and the like. Doors, landing gear and force fields stay off it (owner). Equipment sits at the left end (exterior spotlights, guns, turrets and ship scanners), and core systems at the right: gravity, shields, life support, and the fabricators (switching them off pauses manufacturing jobs that eat up the capacitors, keeping their progress). A craft with more than nine functions has a second page of the bar, flipped with a key, and the core's page lists every function, from which the player drags the nine they want onto the bar (owner, 23 Dec: "I'd settle on both your picks"; both were Planning's pick). As built (Planning's readings): Y, shown beside the bar and rebindable as "Switch toolbar", turns the page, on to a third where two aren't enough; nine functions or fewer show no second page. The core's list gives each function's page and slot, and what stood where one is dropped takes its old place. A gun picked on a page turned away from still fires, and that page's box keeps a frame, so nothing is armed out of sight.
  - Its slots fill from the devices the structure has, and the pilot can arrange them. The arrangement is saved with the structure.
  - The number keys toggle or select, and firing triggers the selected weapons.
  - As in Empyrion, where a seated pilot's toolbar holds the ship's weapons and device groups.
- **Above the structure's gauges: its icon row.** Power on or off, gravity on or off, active atmosphere, and passive thrusters (flight assist on: they hold the ship fixed) or active thrusters (assist off: they fire only when told).

**Scanner markers** (owner, 15 Nov). Scanning marks the POIs within the scanner's range. Each marker lasts 30 seconds and then times out, so a scan is a snapshot, not a standing map.

**Stats page** (owner, 10 Nov). A copy button beside the world seed puts it on the clipboard.

The Tab menu is the primary way to do everything. Machines and consoles in the world also keep their own screens, as flavour you can use, each grid block's a display set into one of its own faces, never hung off or floating over it, so building around them is clean (free-placed survival devices keep their mast screen) (the core carries none: its settings are in the Tab menu only; owner, 12 Dec): walk up to one and it works directly, with an on-screen cursor while you look at it, mounted at eye height, showing the same panel as the Tab menu.

**Style rules**

- No flat web-style menus, floating windows or dashboard pop-ups: every screen belongs to an object in the world.
- The look matches the ships: chunky type, bold colour blocks, scanlines and simple vector graphics, in each faction's palette.
- Readability comes first: large type, strong contrast and short labels, even on in-world screens.
- Using a screen brings the view in close to it; in multiplayer the world keeps running around the player.
- A cursor appears only while a screen is in use.

**Build-mode aids**

- Placing a block projects a ghost hologram, and the visor shows an airtight overlay of where rooms leak.
- Live power and mass readouts on the visor update with every block placed.
- Symmetry planes, shape picker and paint sprayer are one keypress away.

**Comfort**

- First and third person everywhere; seated view in vehicles.
- **Third-person camera** (owner, 9 and 14 Nov). One camera rig serves every third-person view: on foot, on the bike, seated, piloting or standing aboard. Holding the right mouse button frees the camera, and the mouse wheel zooms it, as in Empyrion (in first person the wheel scrolls the toolbar). In a vessel the camera orbits in the ship's frame and never goes inside the hull or the ground; while the right button is held it stays fixed in the world as the ship rolls under it, and on release it returns behind.
- Hotkeyed device groups for quick control of doors, lights and turrets.
- Players respawn in the seat they logged out from.

## 21. Design risks and what to prototype first

The biggest risk is the primary pillar itself: if worlds and POIs blur together, nothing else saves the game. The second is the two signature features (walkable moving ships and boarding), which are technically the hardest parts to build and should be proven early.

| Risk | Why it matters | Mitigation |
| --- | --- | --- |
| Procedural sameness | Discovery fails if planets look alike and POIs repeat | Distinctness test, themes, terrain stamps, seen-weighting of POIs (sections 4–5) |
| POI authoring cost | Hand-built places take dozens of hours each and a fixed library repeats | Places generated per type from rules, faction kits, four states, a procedural dressing pass |
| Walkable moving ships | Reference-frame physics and networking are hard; jitter breaks the fantasy | Ship-relative positions on the network; prototype in multiplayer from day one |
| Guards inside ships | NPC pathfinding on destructible block interiors is fragile | Every ship and base is a block grid, so guards path with plain A\* on the structure's own grid (section 22) |
| Punishing early game | Players quit before discovery pays off | Ten-minute rule, relaxed survival mode |
| Constraint overload | Power and mass confuse builders | Live readouts while building |
| Capture skips progression | Hijacking a heavy capital ship early could end the ladder | Progression guardrails (section 16) |
| Shared-everything griefing | Any player can deconstruct any structure | Friendly fire off by default; automatic blueprint snapshots so the host can restore a lost build |
| Performance | Large ships, many zones and many NPCs strain servers | Lazy system generation, per-zone entity caps, baked structure lighting |
| Terrain digging | Voxel editing is the genre's most bug-prone system: floating terrain, stuck players and vehicles, holes that differ between players | Remove-only shallow digging, no terrain physics, server-side edit lists (section 10) |
| Physics creep | Crashes, collisions, wind and liftoff could tangle physics into every system | One self-contained physics module with simple rules, talking to the rest through a few events (section 22) |
| Lost player data | The genre's worst failure: bases, ships and items quietly disappearing over time | Persistence rules (section 22): one writer, atomic saves, no cleanup of player-owned things, audits on load, rolling backups, save soak tests |

**Prototype order**

1. A capital ship two players can walk around in during flight, warp and combat.
2. A planet generator with five archetypes and modifiers, tested by asking players to tell planets apart blind.
3. One POI family in all four states, placed by the generator.
4. A full boarding of an NPC capital ship: suppress, breach, fight through, hijack.

**Status, 5 Nov 2026:** all four are built and on main, along with eleven more prototypes: terrain digging, encounters, block building, invasions, survival vitals, ship handling, diegetic UI, weather, Steam co-op, saves and zones, and wildlife. Each has headless tests that run before every merge. Next: the playable slice of the core loop (in progress), then enemy bases and complete POIs (real structures with cores, live defenders, assault and hijack), ahead of any further invasion work.

**Weapon engine work** (owner, 7 Nov): no weapon is dropped or watered down to fit today's engine. A weapon that needs new engine work is tagged with the shared upgrade it needs, and the upgrades come in this order: FIRE (burning and ground fire), ORDNANCE (missiles, torpedoes and mines as lasting, shootable things), SHIELD (personal and structure shields), DEVICE (devices that can be knocked out, jammed or drained), then BLAST (budgeted large blasts and craters). The other upgrades wait until a weapon that needs them is scheduled. The first 12 weapons to build need none of them (weapon-ideas.md sections 8 and 13).

**Open questions**

- [ ] How many POI families and planet archetypes are the launch target?
- [ ] Does the creative workshop ship at launch or later?
- [ ] Decided: a Steam co-op session has a cap of 4 players, which may rise later if performance allows.

## 22. Technology and production

GalHack is built in Godot 4 with C#, by a team of AI agents directed by a human lead. Every choice below favours work that is text-based, testable and automatable, because that's what agents do reliably, and it all serves guiding rule 1: stable and smooth first. GalHack is free, never sold, and made for one group of friends.

**Engine and stack**

| Area | Choice | Why |
| --- | --- | --- |
| Engine | Godot 4, .NET build, pinned to one version; C# for all game code | Scenes and resources are short text files that diff and merge cleanly; everything runs from the command line; open source; no licence activation; light on low-end PCs |
| Rendering | Forward+ renderer by default (since 30 Nov; 32-bit depth), Compatibility renderer as the fallback for very old GPUs; mostly baked or simple lighting; no heavy post-processing | The Foss style (bold flat colour, decals, chunky silhouettes) is cheap to draw |
| Multiplayer | Host co-op over Steam for one group of friends, plus an optional always-on server the group runs itself. No matchmaking, anti-cheat or public server browser. The host owns the world; each player's own movement and shots are trusted | It's a game for friends, not a public service, so trust keeps play smooth and the code simple |
| Large worlds | A pinned origin per zone for the simulation (ARCHITECTURE.md 2), the drawn world centred on the viewer (T2.7), and ship-local frames for interiors | Keeps standard-precision maths accurate across a 64 km planet, and shadows still, without a custom engine build |
| Engine changes | None so far. A custom engine build is allowed where it is the root fix (owner, 1 Dec), built from source by the repo's tools at a pinned version with our patches in the repo | Root fixes over band-aids, and no engine to maintain until one is needed |

**Performance targets** (suggested)

- Minimum spec: 4-core CPU, 10 GB RAM, GTX 1050-class or Iris Xe-class GPU.
- Memory: the game, a host running 4 occupied worlds included, aims to fit the 10 GB minimum and never uses more than 16 GB (owner, 4 Dec: "10 GB minimum, 16 GB absolute max is what we should aim for"). The spec is there to keep our code lean and stop bloat; root-fix-tasks.md T1.8.
- A steady 60 fps at 1080p on low settings in normal play, never below 30 fps in the biggest fights.
- **A flat 60 fps on every screen** (owner, 16 Nov: "It's fine if the game runs at a flat 60hz regardless of screen, if that helps"). Frames are paced evenly at 60 on any refresh rate, every 4 refreshes on a 240 Hz screen, so the target everywhere is an even 16.7 ms frame. On refresh rates that 60 doesn't divide, pacing uses the nearest even divisor.
- **Frame budget 16.7 ms on the walk, bike and fly routes** (9 Nov): a change that takes a route over it is not merged as is. Warp, fold and the home orbit are judged by leaks instead (owner, 23 Nov: "Warp and folds are fine as long as there are no memory leaks").
- A minimum-spec test machine runs the performance suite in batches, when the owner asks (owner, 29 Nov: every merge gets only a 10 to 15 minute quick gate); a frame-time regression found there is fixed before the next batch.

**Keeping it fast**

- Ship and base blocks merge into one mesh per chunk (reference: 16 × 16 × 16 blocks) with compound box colliders; greebles are instanced; distant ships use simplified meshes.
- Terrain is a heightfield in the distance and chunked voxels only near players; edits are stored as small change lists (section 10). The far ground is drawn by the GPU, real ground out to about 3 km with no level swaps.
- Draw distance is one radius round the eye, the same in every direction: half the world's north-south size, a quarter of the way round its globe (2 km on 8 × 4 km, 4 km on 16 × 8 km), up to 7.6 km of land, so no ground is seen twice (owner, 8 Dec; this replaces the 22 Nov acceptance of distant repeats). It is seamless: nothing pops, things fade in by dither near the edge, and with air the far land takes the colour of the sky behind it by the air's own scattering, never a fog wall. On airless worlds the edge is the horizon, and from height its rim is accepted (owner, 8 Dec).
  - **Worlds feel huge on foot** (owner, 10 Dec):
    - Terrain hides most of the world at any moment. With no curvature to make a horizon, ridges, valleys and forests do that job, so cresting a rise shows more land.
    - Places have real gaps between them, so after a long empty stretch the next town is an arrival.
    - The view is layered: detail close up, a feature in the middle distance, then a hazy giant on the skyline.
    - Things of known size give the eye a ruler: pylons, roads and railways shrinking into the distance.
    - Distance takes time: a storm visibly crosses a plain, cloud shadows slide over hills, and a far strike's thunder follows its flash.
- Trees are drawn out to the detail distance, and a tree distance slider sets it from 300 m up to that limit.
- Places and ruins are seen from 1,200 m on a planet and 3,000 m in space, Empyrion's defaults, and never less than 600 m and 1,500 m on the lowest preset; a draw-distance slider pushes flora, land, places and ruins toward the horizon (owner, 9 and 17 Nov).
- Spawning is a fixed game rule, never a player setting; only draw distances are on sliders (owner, 26 Nov).
- Creatures are simulated by importance: people in full, threats next, and harmless ambient fauna on a small fixed budget near the player only, with no physics queries, and culled when unseen.
- Each person is drawn as one skinned mesh, and 20 people in view cost 2 ms or less (owner, 8 Nov).
- Debris and effects are pooled and capped.
- The host owns the world state; each player's own movement and shots are trusted, so play feels instant.

**Physics as a separate module**

Crashes, collisions, wind and liftoff live in one self-contained module with a few simple rules, so physics never tangles with the rest of the simulation.

- One rigid body per structure, never per block; colliders reuse the chunk boxes built for rendering.
- Impact damage is one simple formula of relative speed and mass, applied to blocks and components near the contact point. No deformation, stress or per-block physics.
- Craters are a capped sphere of terrain removal using the normal remove-only terrain edit.
- Landed ships and base-mode structures are frozen and cost nothing. Ship and base interiors run in their own cabin's frame, but things inside a cabin still collide with things outside it: contacts across a cabin's line are solved once, by the inner world, so nothing passes through anything.
- Wind and tornadoes are force volumes applied by the same module.
- The rest of the game hears about physics through a handful of events (impact, structure split, landed, lifted off), so combat, storage and crafting never touch physics code.

**Grid-based navigation**

- Terrain sits on a regular grid (1 m cells) and every ship and base is a block grid, so enemies find their way with plain A\* pathfinding.
- Walkable cells come straight from the grid; doors, ladders and ramps link cells together.
- Paths inside a moving ship are worked out in the ship's own frame, so guards can walk a ship's corridors while it flies.
- Long paths use two levels (chunk to chunk, then cell to cell) to stay cheap, and grids update only where blocks or terrain change.

**Code structure**

- Small modules with clear boundaries (world generation, terrain, structures, combat, physics, AI, UI, networking) that talk through a few well-defined events.
- Data over special cases: a new feature adds data before it adds code.
- When complexity is unavoidable, it's contained in one module behind a simple interface, and nothing lands without tests.

**Zones under the hood**

- **One isolated world per live zone:** the host runs each zone with a player in it as its own Godot world (its own physics, scene and navigation). Only the zone the host is standing in is drawn; the others keep simulating. A small prototype must confirm that physics runs in worlds that aren't drawn.
- **Limits:** up to 4 occupied worlds on a player-hosted game, more on an always-on server. Cabins (ships' and bases') and destinations being prepared run on top of those 4 and don't count toward them. An empty zone is frozen at once (nothing in it ticks) but stays loaded for about 2 minutes, less when memory runs short (Planning, 31 Dec), so hopping between surface and orbit doesn't reload it every time; then it is freed to its record (owner, 25 Nov). What one zone shows of another comes from the galaxy clock and that world's records, never from keeping it loaded or ticking: from the ground, ships and stations in orbit show where they really are, as lights or silhouettes; from orbit, the live weather and the surface's changes show as they are below (owner, 15 Dec).
- **Catching up:** one galaxy clock runs for the whole game. When a frozen world is made again, what should have moved on while it was frozen is worked out from the time that passed: its sun's and moons' places, running timers, rooms' air, and regrowth and decay on things nobody has claimed. A reload gives the same result (owner, 25 Nov).
- **Precision:** the host pins each zone's physics origin, so no custom engine build is needed. An orbit zone's origin is at its centre, 64 km in radius, about 3.9 mm at its edge (accepted 2 Dec). A surface's frame starts at the map's corner, so the largest map's far edge is at about 3.9 mm. It stays there and isn't centred (owner, 22 Dec, on T2.7's far-corner results). Clients draw the world centred on their viewer (ARCHITECTURE.md 2, T2.7); the simulation never shifts. Each thing keeps its true place on the wrapped map, and a view draws it at the copy nearest the viewer (owner, 2 Dec).
- **Clients** load only their own zone, plus the destination during a transition. Every networked object carries a zone ID, so each player only receives what's in their zone.
- **Cabins:** each ship or base gets its own small private world for its cabin, made, frozen and released with the world around it, and who is in it follows "What's a child of what". Nothing passes through anything across a cabin's line. Bases are included because a core's mode can be switched at any time, even in flight (owner, 26 Nov): switching never moves anyone between worlds. This replaces the prototype's single ghost slot: no slot limits, no ghosts colliding, and passengers ride through zone changes untouched.
- **Saving across zones:** every saved record has exactly one zone ID, plus a ship ID if it's aboard. Orbit starts low, on Empyrion's scale rather than a realistic one: about 1,060 m up (a data value; it is a hard cap, the same on every world, and ground too tall for it is limited, never the crossing raised: owner, 7 Nov, "I specifically said a 1060m cap, citing Empyrion"), with most terrain under about 500 m, the cloud layer above that, and only the highest peaks (about 900 m) rising into it. From space a world is a true, highly detailed sphere; on the surface the ground is flat, and nothing bends the ground to fake a globe (no curvature drop, owner, 17 Nov). Crossing between the two is a scene transition when the ship is close enough, and a visible cut is fine (owner, 17 Nov). There is no shroud: nothing covers the switch (owner, 22 Nov). Clouds and air hug the globe at their true heights, never as a bigger sphere, and airless bodies have no shell; the globe keeps its present size (owner, 22 Nov). From space every world is highly detailed, by whatever trick works, and any number of round trips between worlds and space leaves no after-effects: cleanup is thorough, nothing leaks, and nothing of the zone left behind carries over (owner, 22 Nov). The atmosphere fades as the ship climbs (the sky darkens to space, the haze thins and the stars come out, and the reverse on the way down). The destination is streamed in ahead, and the ship's position, orientation and velocity carry straight across. Underneath, a crossing hands the object over to the new zone at once, and its record's change is saved as one atomic snapshot. A crash mid-crossing leaves it in the old zone or the new one, never both and never nowhere. The load audit moves a claimed record whose zone won't load to the structure holding the home pod, on a world that loads, most recently flagged by any sleeper of its claiming faction, else to the structure holding that faction's newest start pod on a world that loads, else keeps it as its own unchanged record until one exists, and leaves unclaimed records as their own unchanged records, so nothing disappears.

**Persistence: nothing ever disappears**

The world save is the most important system in the game. Structures, items and progress must never vanish, whether the game crashes, a zone unloads or the save is months old. This is the genre's worst known failure, and GalHack treats it as a release blocker.

- **One writer:** only the host writes the save; clients never do.
- **Atomic writes:** every save goes to a new file, is checked, then swapped in, so a crash mid-save can't corrupt anything.
- **Small, separate records:** each structure, container, player and zone's terrain edits is its own record with a stable ID and a checksum, so damage to one can't spread.
- **Find things as you left them** (owner): freeing a world and making it again undoes nothing. Found caves and the kills in them come back as they were left, like every other change. Only timed regrowth on things nobody has claimed moves anything on.
- **No silent cleanup, ever:** nothing player-owned is despawned, garbage-collected or tidied up. The maintenance sweep of long-unvisited places and event cleanup only touch things that were never player-owned.
- **Zones save before they unload,** and loading checks that everything recorded came back.
- **Rolling backups:** automatic snapshots (reference: every 15 minutes for the last day, plus daily ones for a month), restorable by the host from a console.
- **Audit on load:** counts of player-owned structures, blocks and items are compared with the last save. If anything is missing, the load stops and offers a backup instead of carrying on without it.
- **Versioned saves:** every format change ships with a tested migration, so old saves always load.
- **Tested hard:** automated tests save and reload thousands of times, kill the game mid-save and soak multi-hour sessions, and the build fails if a single item goes missing.

**Content as data**

- Blocks, components, materials, recipes, ships, POIs, faction kits, planet archetypes, factions and loot tables all live in text files with schemas.
- Ships and POIs are stored as block lists that agents can write and edit directly. The in-game builder saves to the same format, so a human or an agent can author either way.
- Validators check every data change: schema, power and mass budgets, a reachable core, all four states for every POI family, loot that respects rarity.
- Tuning values (damage, speeds, drain rates, prices) live in data too, so adjusting feel is a one-line change.

**Automated testing**

| Test | What it proves |
| --- | --- |
| Unit tests | Core rules: damage, storage, crafting, standing, trading |
| World-generation validators | Sampled seeds meet the availability guarantees and the distinctness test (sections 4 and 10) |
| Headless bots | They walk around a flying and warping ship, dig terrain, build a base, board and hijack a capital ship, die and recover their backpack |
| Multiplayer soak tests | Several bot clients play over Steam networking for hours with no desync or drift |
| Screenshot comparisons | Fixed scenes still look the same after a change |
| Performance suite | Frame-time budgets hold on the minimum-spec machine |

**Art pipeline**

- **Agents generate:** block and component meshes assembled from simple shapes in the Foss style, procedural planets and skies, and textures and livery decals made with AI image tools.
- **Open-licence:** models, animation, sound effects and music may come from open-licence sources, credited, and never from Kenney (owner, 4 Dec: "We can open ourselves up to using assets, sound effects and music that are open licence, except anything by Kenney"). Everything else is generated by code or made by our agents.
- **Style guide as data:** faction palettes, livery rules and a silhouette checklist (section 5), so every agent produces consistent work.
  - **No AI-generated look:** nothing ships with the tell-tale signs (muddy over-detail, mushy shapes, inconsistent lighting, garbled lettering). The human lead reviews every new asset against the style guide, and in-game text is written to read as human.

**Asset sources** (licences checked 4 Nov 2026). GalHack is free and never sold, so non-commercial licences are fine too, and everything is credited.

| Source | Use it for | Licence | Watch out for |
| --- | --- | --- | --- |
| [Sonniss GDC bundles](https://sonniss.com/gdc-bundle-license/) | Pro-grade weapons, explosions, machinery, weather, sirens | Royalty-free, no credit needed | No redistributing raw files; no use for AI training |
| [Freesound](https://freesound.org/help/faq/) | Long-tail sounds: thunder, rain, wind | Per sound: CC0, CC-BY or CC-BY-NC | Non-commercial sounds are fine because GalHack is never sold; skip Sampling+ |
| [Pixabay](https://pixabay.com/service/license-summary/) | Sound effects and some music | Pixabay Content License, no credit needed | No redistributing raw files |
| [Kevin MacLeod (incompetech)](https://incompetech.com/music/royalty-free/faq.html) | Ambient and dark-ambient cues | CC BY 4.0 | Credit each track in the game's credits |
| [Soundimage.org](https://soundimage.org/attribution-info/) | Large sci-fi and ambient catalogue | Free with credit inside the game, or paid per track | A store-page credit doesn't count |
| [HoliznaCC0](https://freemusicarchive.org/music/holiznacc0/only-in-the-milky-way-part-2) | Vintage sci-fi ambient electronic | CC0 (check each track) | Mellow rather than haunting |
| [Poly Haven](https://polyhaven.com/license) | PBR textures, night-sky HDRIs for planet surfaces | CC0 | No site scraping; no deep-space HDRIs |
| [ambientCG](https://docs.ambientcg.com/license/) | Hull plating, rust, painted metal, concrete | CC0 | None found |
| [space-3d](https://github.com/wwwtyro/space-3d) | Procedural nebula and star-field skyboxes | Unlicense | Export steps not yet verified |
| [KayKit Space Base Bits](https://kaylousberg.itch.io/space-base-bits) | Low-poly modular base parts, glTF included | CC0 | Don't resell unmodified copies |
| [Quaternius](https://quaternius.com/license.html) | Animated aliens, robots, monsters, mechs, characters; sci-fi kits | Quaternius Asset License v1.0: commercial use, no credit | No redistributing the assets; check the licence file in each pack |
| [Mixamo](https://community.adobe.com/t5/mixamo-discussions/mixamo-faq-licensing-royalties-ownership-eula-and-tos/td-p/13234775) | Humanoid rigging and animations | Free in commercial games, no credit | Raw files stay private; no AI training; confirm Adobe's current terms |
| [Google Fonts (SIL OFL 1.1)](https://openfontlicense.org/open-font-license-official-text/): Orbitron, Michroma, Zen Dots, Audiowide, Monoton, Bungee, Oxanium, Space Mono | 1970s sci-fi display type, hull markings, panel readouts | SIL Open Font License 1.1 | Ship the licence text; don't rename modified fonts that have a reserved name |
| [Terrain3D](https://github.com/TokisanGames/Terrain3D) | Planet-surface terrain in Godot 4 | MIT | None found |
| [godot\_voxel](https://github.com/Zylann/godot_voxel) | Voxel terrain with LOD | MIT | C# support and install route still unclear |

**Influence is not copying.** Designs, layouts, numbers and mechanics found elsewhere may be followed closely; files, art, text and code are never copied, and CC sources are credited. Credit: starport plans by Pearce Design Studio (CC BY-NC 4.0), used as reference for spaceports.

**No Kenney assets of any kind:** no graphics, models, sounds or fonts from Kenney, anywhere in GalHack.

- Credit everything: every asset, CC0 included, gets a line in the in-game credits (author, source, licence), kept in a credits data file that also logs the URL.
- Raw files from Sonniss, Mixamo, Pixabay and Quaternius never go in a public repository; share builds, not source assets.
- Licensed assets are never used to train or tune AI tools.
- Licensed assets still pass the human style review; nothing ships with the AI-generated look.

**Team and workflow**

- The human lead sets priorities, plays every build and judges feel: combat, flight, moving interiors.
- Agents work in parallel on separate branches; every change must pass the build, the tests and the validators before it merges.
- A weekly playtest on the minimum-spec machine; anything annoying goes on the fix list before new features.

**Where agents are weak, and the mitigation**

| Weak spot | Mitigation |
| --- | --- |
| Game feel | Human playtests; tuning values in data files |
| Animation | Open-licence animation sets; minimal custom animation |
| Multiplayer desync | One simulation path, server authority, soak tests |
| Mixing up engine versions | C# only, a pinned engine version, a project API reference for agents |
