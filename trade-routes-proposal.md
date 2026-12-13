# Trade routes: a proposal

Draft, 13 Dec. Not approved. Asked by the owner: "Should we figure out major trades routes, so we can identify pockets of concentrated wealth, points of resource gathering, flyover systems, ship traffic and whatever". Nothing here is a ruling until the owner says so; open questions are in section 5.

## 0. The idea in short

A **lane layer** is rolled once from the game seed, straight after the star list and faction territories and before any system or world exists. It is a fixed network of fold hops between stars, each hop carrying a flow of named cargo, run by a faction, in one of four states. Systems, worlds, region plans, traders and the traffic placer read it; nothing writes back to it. There is no live economy: the layer is the reason behind what is where, the way the region planner is the reason behind a world's towns.

It answers the owner's list with one number and two labels per star: how much flows through it, what kind, and in what state. Wealth pockets, resource worlds, flyover systems, traffic density, piracy, patrols and wrecks all read those.

It keeps the standing rules:

- **NPC traffic is placed, not tracked** (owner, 25 Nov). The layer is static. Ships are still placed by rule when a world is made; the layer only tells the placer what kind and how many.
- **Simplest rule.** One rule builds every lane: each star sends its cargo to the nearest star of the next rank up. Fixed orders, ties broken by star index.
- **Nothing bespoke.** No hand-placed hub, no named trade route. Every pocket of wealth is where flows happen to meet.

## 1. What a lane is and how it is rolled

### 1.1 Parts

- **Hop.** A fold from one star to another, no longer than the hop limit (open question 2). Lanes are chains of hops.
- **Ends.** A **source** (where cargo starts) and a **market** (where it is wanted).
- **Waypoints.** Every star a lane passes through. A star on a lane that is neither an end nor a junction is a **flyover**.
- **Junction.** A star where three or more live hops meet.
- **Cargo.** One kind per source, from a short list: ore, ice and water, food, warp fuel, fold crystal, salvage, finished goods. These map to items that already exist or are planned; no new item is needed for the layer itself.
- **Flow.** A number per hop: the sum of the cargo routed along it. Shown everywhere as a band from 0 (none) to 4 (trunk).
- **Runner.** The faction whose territory the hop lies in. In unclaimed space the runner is the Ledger Exchange if either end is a Ledger market, else factionless small traders.
- **State.** Live, raided, contested or dead (1.4).

### 1.2 Ranks

Every star gets a rank from facts the galaxy already has before any system is rolled: position, star class, depth and territory.

| Rank | What it is | Picked by |
| --- | --- | --- |
| 0, source | A system that sends cargo | Star class: dead stars and pulsars send fold crystal, protoplanetary discs and asteroid-rich classes send ore, sunlike stars in settled bands send food, and so on, one table. Spaced out by a minimum distance per kind |
| 1, market | A settled system with a working port | Within each faction territory, spaced by a minimum distance, favouring classes that hold settled worlds. On the rim, a thin scatter of factionless markets |
| 2, hub | A faction's main system in a territory | One per territory region, the market nearest its middle |
| 3, exchange | A Ledger Exchange hub | Ledger hubs, spaced across faction space |

Everything else is rank none: it can be a waypoint, nothing more.

### 1.3 The one rule

1. Link every pair of stars within the hop limit (a spatial grid keeps this cheap).
2. Run one shortest-path pass from all stars of rank 1 and up at once. Every source now knows its nearest market and the path to it.
3. Repeat the same pass one rank up: markets find their nearest hub, hubs their nearest exchange.
4. Join the exchanges to each other with the shortest set of paths that connects them all (a minimum spanning tree). These are the trunk lanes, "the merchants who kept the trade lanes alive through the dark years" (DESIGN section 1).
5. Walk each path and add the sender's cargo to every hop on it. That sum is the flow.

That is the whole roll. Every source ends at a market; no lane goes nowhere; the same seed gives the same lanes.

### 1.4 State: the collapse, the front and the core

State is one lookup per hop, by depth band (the five fifths already used for Husk takeover) and territory:

- **Live.** Default in faction space.
- **Raided.** A live hop next to a rich faction market (flow 3 or 4) in the middle arm, or any chokepoint (1.5). Reavers work it. This matches "pirates appear toward the rich faction worlds of the middle arm" (DESIGN section 1).
- **Contested.** Any hop crossing the front between the friendly factions and the Vharn. Convoys run with escorts; battles and wrecks are common.
- **Dead.** The lane existed before the fall and nothing runs it now. The share of dead hops is high on the rim (backward, cut off), low in faction space, rising again through Vharn space to nearly all of the core. A hop is dead whole or live whole; a lane with a dead hop is cut there, and everything past the cut on the rim side loses that flow.

Dead lanes keep their cargo label: they say what used to move there, which is what their ruins and wrecks are made of.

### 1.5 Chokepoints

A hop is a **chokepoint** when removing it would split the network (a bridge in the graph) and its flow is 2 or more. Mid-galaxy voids make these naturally: few stars, long gaps, every lane bunched through the same hops (DESIGN section 4, "Mid-galaxy voids"). No hand-picked choke ever exists.

### 1.6 What a system gets

Each star stores: rank, flow band (the largest flow through it), cargo kinds passing, its runner, its hop states, whether it is a junction, a chokepoint end or a cut end. A few bytes per star. Nothing else is stored.

## 2. What reads it

The layer gives each system a role, and the system roll treats that role as a requirement into the one generator, never a second path, the way every system already gets "a deposit where one is missing" (owner, 9 Dec). The role adds weights; the world's own layers still decide everything else.

### 2.1 Resource worlds at sources

A source system makes at least one world whose `trade` layer fits its cargo: mining for ore, fuel for warp fuel, fold crystal deposits on its high-gravity world or round its dead star, farming for food. In world-layers data this is a `like` weight (`like route.ore*4`), the same format the layers use now. A source with a live lane has a working mine, a company town, a pad with haulers on it. A source on a dead lane has the same mine abandoned, its ore piled at the pad, a hauler that never left.

### 2.2 Wealth at junctions and ends

Flow band weights a world's wealth, which is "rolled once and sets both what you see ... and what it can trade" (owner, 13 Nov). So a group on a flow 4 junction has more guards, laden pack animals, better gear and a fatter purse; on a flow 0 world it scrapes by. Starport class reads it too: markets and hubs favour class A and B ports, flyovers class D or E, sources C. Hubs and exchanges are where faction bases are biggest and the Ledger's trading stations sit.

Wealth pockets are therefore never placed; they are wherever flows meet: a junction where two trunks cross, a hub at the mouth of a void crossing.

### 2.3 Flyover systems

A flyover is on a lane but neither end nor junction. Fold arrivals land in orbit of the star (solar-systems section 8, item 8), so flyover traffic is placed in the star's orbit only: ships arrive in their jump bubble, turn toward their next star, spool and go. The worlds of a flyover system get no lane traffic in their skies. A flyover is a place you see the galaxy moving past you. Since NPC fuel never runs down (owner, 1 Dec), nobody needs to stop.

### 2.4 Ship traffic, per world and in space

The traffic placer already takes "its place on the journey to the core, the factions present, its towns and starport, and its occupancy" (DESIGN section 17). The layer adds the two inputs it lacks: how much and what kind.

| Where | Kind | How many |
| --- | --- | --- |
| Star orbit | Haulers of the lane's cargo, in the runner's style, arriving and folding out | By the system's flow band |
| A market or hub world's orbit and sky | Haulers landing at its port, faction patrols, the Ledger's guard ships at its station | By flow band |
| A source world's sky | Haulers between the mine and its pad, tugs, mining convoys (DESIGN section 5, "Space features") | By its lane's flow |
| Raided hops' ends | Reaver gunships, ambushes near the star's arrival point; havens in the system's asteroid edges | By flow band, since they follow the money |
| Contested hops' ends | Escorted convoys, Vharn patrols, battles to stumble on | By flow band |
| Dead hops | None, or a lone scavenger | None |

This is the "more complex and varied sky traffic" the owner put off on 8 Dec, when today's lone trader and scout became placeholders. Each ship is still a working, crewed, generated ship (owner, 1 Dec). The layer only sets the counts and kinds the placer rolls from.

### 2.5 Piracy, patrols and demands

- **Piracy at chokepoints.** Reaver havens, "hidden asteroid bases at system edges" (DESIGN section 17), go in systems at chokepoint ends and on raided hops. The Reavers "ambush in the lanes and often don't ask".
- **Patrols** follow their faction's live lanes: Meridian patrol ships on Meridian hops, guard ships round Ledger stations.
- **Tolls at checkpoints.** The demand rule already has "Meridian at checkpoints" (DESIGN section 17). A checkpoint is placed at the arrival point of a chokepoint system in that faction's territory. The one demand rule then does the rest; nothing new.

### 2.6 Wrecks along dangerous stretches

Wreck counts in a system's space and on its worlds weight by its hops' states: raided and contested hops leave haulers shot open with their lane's cargo in the hold; dead hops leave derelict haulers from the fall, lights out. Since cargo is the lane's, a fold crystal lane leaves wrecks holding fold crystal along it. That feeds the existing stranded safety net, "wrecks carry starsilver or fold crystal" (owner, 1 Dec), with a reason for where they lie. It never replaces the rule that every system can build its way out.

### 2.7 Dying towns at cut lanes

A world at a cut end (the last live star before a dead hop, or the first star past it) shows the cut through layers that already exist: its port idle, more shanty towns (the planner's count already rises where "the fall left many with nothing"), a lower wealth roll, traders with thin stock. The region plan reads it as a poorer roll, not a new path.

### 2.8 What traders sell and want

"Themed trade routes give explorers a reason to remember where things sell" (DESIGN section 18). The layer makes that literal:

- A trader at a **source** sells its lane's cargo cheap and buys what the lane's market sends back.
- A trader at a **market** buys the cargo of every lane ending there and sells finished goods.
- **Price** follows the galactic exchange rule already set (owner, 13 Nov): base value scaled by what the world has and lacks. The layer only supplies "has" and "lacks", from its lanes. A cargo is cheap at its source and dearer at each step toward its market.
- A **trade line** (DESIGN section 18) is a live lane the player has found both ends of. Buying at one end and selling at the other pays; finding it is the discovery reward. Buying still always costs more than selling pays at any one trader, so trading can't print money.

### 2.9 Where precursor fragments gather

The currency is precursor fragments: a physical item nobody alive can make or replicate, found in ruins, vaults and wrecks and carried by leaders and traders, whose purses are limited and top up over time (DESIGN section 18, "The trade token"). Fragments are never a lane cargo and are never made; the layer only decides where the existing ones sit. They move against the cargo: a market pays fragments for what reaches it, so they pool where lanes end and meet.

- **Purses.** A trader's or leader's purse size and its top-up rate weight by its system's rank and flow band: largest at exchanges and hubs, then junctions and markets, smaller at sources, smallest on flyover and dead-lane worlds. One table, read where the purse is rolled.
- **Haulers.** A laden hauler carries cargo and a small purse; one going back toward its source carries fragments and little cargo. Robbing it (with robbery's full cost) or finding its wreck pays accordingly.
- **Raided hops and havens.** Wrecks on raided and contested hops hold the purse their hauler carried. Reaver havens at chokepoints hold the most loose fragments outside a hub, which gives their "buried treasure caches" (DESIGN section 17) a reason to be rich.
- **Dead lanes.** A ruined port on a dead lane keeps the fragments it held at the fall, in vaults and strongrooms, since nothing has moved them since. Old wealth lies where old trade ended.
- **Wealth shows.** Because purse and group wealth read the same band, a rich group's look (guards, laden animals, gear) tells the player its purse before they walk up (owner, 13 Nov).

### 2.10 Other consequences worth having

- **Old roads point at old ports.** A world on a dead lane still has highways and rail running to its ruined spaceport, because the region plan already lays them between ports and cities. The ruins say there used to be trade here.
- **Husk ships come down the lanes.** "Husk ships packed with worms crash into settlements" (DESIGN section 1). On live hops in the deeper bands, the placer can roll a Husk ship among the haulers, by the world's takeover degree. Whether busy lanes also raise that degree is open question 5.
- **Vharn scouts on the rim** (owner, 4 Dec, for later) arrive along rim lanes when they come, not at random.
- **Faction relations.** A market world's relation to its faction (company town, tribute, dependency) can weight by its role: sources lean to company towns and tribute, markets to protection.
- **No rides.** Lane ships are places to visit, rob or board, never passage (owner, 8 Nov).

## 3. How the player sees it, without text

No logs, no dialogue, no labels beyond icons and values (owner rules). Everything below is behaviour, light or a pictogram from the sign set.

- **Traffic itself.** A busy junction's sky has haulers landing every few minutes, nav lights at night, contrails. A flyover's star orbit has jump bubbles forming and collapsing. A dead world's sky is empty.
- **Heading before a fold.** A ship turns to face its next star before it spools, so watching traffic leave points the way down the lane.
- **Laden or empty.** Haulers carry cargo outside the hull (Ledger and Freeholders, owner 26 Nov), so a full rack leaving a source and an empty one going back read at a glance. The rack's colour coding (Ledger livery, DESIGN section 5) follows the cargo kind.
- **Lane beacons.** A beacon buoy at a lane system's star arrival point, lit in the runner's colour, blinking faster with more flow; dark and drifting on a dead lane. A space POI from parts, placed by rule.
- **Wreck strings.** Debris and dead haulers gather near the arrival point of raided and dead hops.
- **Scanner.** The deep space scanner already marks sites; on a lane system it also marks the arrival point and the beacon.
- **Star map overlay.** Known lanes drawn as lines between stars: thickness for flow band, the cargo's pictogram on the line, the runner's emblem at hubs, broken lines for dead hops, a warning pictogram on raided and contested hops. Prices on the map already exist (DESIGN section 18); a trade line once found shows as a highlighted lane. When a lane becomes known is open question 1.

## 4. Where it slots in, and what it costs

### 4.1 The pipeline

1. Game seed → star list, regions, faction territories (exists).
2. **Lane layer (new).** Ranks, the one rule, states, chokepoints. Rolled once per game, kept in memory, rebuilt from the seed on load. Not saved: only what the player has discovered of it is saved, as map knowledge.
3. System roll, on first visit (exists) → reads its star's role as a requirement (2.1, 2.2).
4. World roll (exists) → its layers read role, flow band and cut state as `like` weights (2.1, 2.2, 2.7).
5. Region plan (exists, Regions.cs) → no change of logic. It already places a port, industry and shanty towns from the world's roll; the roll is what changed.
6. Traffic placer, POI placer, trader tables (exist or planned) → read flow band, cargo, runner and state (2.3 to 2.9).
7. Star map → draws the known lanes (3).

Arrows only point down. Nothing below step 2 writes to the layer.

### 4.2 Cost

- **Runtime.** Up to 35,000 stars. A spatial grid for hops, then a handful of multi-source shortest-path passes and one spanning tree over a few hundred exchanges. It should run in well under a second on the 4-core minimum spec, once per new game or load, and can run on a worker thread beside the star list. Memory: a few bytes per star plus the hop list.
- **Code.** One new galaxy step (the layer), a role table, and small reads in existing places: the system roll, world-layer data weights, the traffic placer's tables, trader stock tables and the star map. The readers are mostly data.
- **Order.** It doesn't touch any core task. Trading is Band 2 and sky traffic waits on T2.6, F6 and F49; the layer would land when those are reached, and PLANNING places it on the fix list. The layer itself can be built and tested alone, with the readers following their own tasks.

## 5. Open questions for the owner

**Answered** (owner, 13 Dec: "I agree with the proposals answers"): each question below is settled as its Proposal says.

1. **When does a lane show on the star map?** Proposal: a system's own lanes show as stubs once the player has been in it, and a hop shows whole once both its ends are visited. Or should some be known from the start, as if charted?
2. **How long can a hop be?** Proposal: no longer than the first fold drive's reach, so a player with a T1 fold drive can follow any lane, and void crossings become chokepoints only by bunching. Or allow longer hops across voids that only higher tiers can follow?
3. **Can the player change a lane?** Proposal: no. The layer is static; destroying a haven or a Ledger station stays destroyed as a POI state, but flows and traffic elsewhere don't change. Or should cutting a lane (or clearing a choke) change traffic on the worlds along it?
4. **Ledger stations: most systems, or lane systems?** DESIGN section 17 has their trading stations "in most systems". Proposal: Ledger stations sit at markets, hubs, exchanges and junctions on live lanes, so their presence says a lane is near. Or keep them in most systems regardless?
5. **Do Husks spread along lanes?** Takeover degree is rolled in five bands by depth (owner, 4 Dec). Should busy lanes also raise it (Husk carriers travel with trade), or does the layer only add Husk ships to deep-band traffic and leave the degree alone?

## 6. Proof checks

Each check rolls fresh galaxies with random seeds every run, never a pinned seed, and world-level checks span different world types.

1. **Deterministic.** The same seed builds the same lane layer twice (one hash). A system rolled first gives the same role as the same system rolled after twenty others.
2. **No dangling lanes.** Every source's lane ends at a market; every live lane joins the network; no hop exceeds the hop limit.
3. **Depth gives the journey.** Over 20 galaxies, mean flow per star is lowest on the rim, highest in faction space, and the dead-hop share rises from faction space to the core.
4. **Wealth follows flow.** Over 200 settled worlds, a group's wealth roll and starport class rise with flow band (rank correlation above zero, by a set margin).
5. **Traffic follows flow.** Over 200 worlds, placed lane ships per world rise with flow band; worlds on dead lanes and flyover worlds get none in their skies; flyover star orbits get some.
6. **Pirates at chokes.** Every Reaver haven placed by the layer sits in a chokepoint or raided system; none on the rim's factionless dead lanes.
7. **Sources make their cargo.** Every source system holds a world whose trade layer or deposits match its cargo.
8. **Trade lines pay.** On every live lane with traders at both ends, buying its cargo at the source and selling at the market makes a profit; at every single trader, buying costs more than selling pays.
9. **Wrecks carry their lane.** Wrecks on raided and dead hops hold their lane's cargo kind at the rate set.
9b. **Fragments pool at the ends.** Over 200 settled worlds, mean trader purse in precursor fragments rises with rank and flow band; havens at chokepoints hold more loose fragments than other POIs outside hubs; no system creates fragments, only places them.
10. **Seen, not read.** Shots from a flow 4 junction, a flyover star orbit and a dead-lane world, on three seeds and three world types, plus the star map overlay: the three read as busy, passing and empty with no text on screen.
11. **Cost.** The layer builds for a 35,000-star galaxy within its time budget on the 4-core stand-in, at the lowest preset.
