# Lessons from Nick McDonald's simulations (18 Dec 2026)

Owner, 18 Dec: "Take lessons from these, using code that's helpful". Read by Planning on 18 Dec: the source of proceduralweather, SoilMachine (water, wind, layers), SimpleHydrology (water, world) and TinyEngine's 3D wind example; the posts as text. Nothing here was run. "Ours" marks Planning's own reading or proposal, not the author's.

**Using the code.** SoilMachine, SimpleHydrology and TinyEngine say MIT in their READMEs: their code may be used, with his copyright line and the MIT text kept in our credits. proceduralweather states no licence: take its method and numbers and write it fresh in C#, as below. It would need that anyway: C++, 100 by 100, no wrap.

## 1. Weather (for T7.6 "The weather is simulated, coarsely")

Source: https://github.com/weigert/proceduralweather (worldgen.h), https://nickmcd.me/2018/07/10/procedural-weather-patterns/

One step, in his order: wind, warmth, moisture, then cloud and rain. Warmth and moisture run 0 to 1.

1. **Wind:** one direction for the whole map, drifting by slow noise. Speed = 5 x (1 - (ground here - ground 10 cells along) / 1000).
2. **Carry:** each cell takes the value from 2 x speed cells along the wind, then is averaged with its neighbours.
3. **Warmth:** + 0.8 x (1 - T) x sun, where sun = 0.008 x (1 - height / 2000), only with no cloud overhead; + 0.6 x T x (rising air 0.5 x (speed - 5), and -0.01 in rain).
4. **Moisture:** only with no cloud overhead, + (1 - H) x 0.05 x T over water or 0.01 over land; in rain, - 0.8 x H x H.
5. **Rain** where H >= 0.35 + 0.5 x T; otherwise **cloud** where H >= 0.3 + 0.3 x T; otherwise clear.

**Take:**
- The loop feeds back on itself: sun dries and warms, cloud stops the sun, rain empties the air, so clear skies come back without being placed.
- Warm air holds more before it clouds (the two thresholds). Air pushed uphill cools, so it clouds and rains there, and the far side is dry.
- Run the sim for a year at the start and keep the averages: his world's climate and biomes come from them. Ours: a check that the weather's averages agree with climate's own field, not a second climate.

**Change:**
- Wind must be a field with pressure and the world's turning, or there are no lows, fronts or hurricanes.
- Cloud and rain are yes or no in his; ours are amounts, or edges flicker cell by cell.
- His averaging writes into the map it is reading, so results lean toward one corner; use two buffers.
- Edges wrap on both axes. His step is a day; ours is seconds, so every rate is retuned (he says so himself).
- `WindDirection` has 2 entries and he writes entries 1 and 2: past its end. Don't copy it.

## 2. Wind round hills

Source: https://nickmcd.me/2022/10/01/procedural-wind-and-clouds-using-gpu-accelerated-lattice-boltzmann-method/ ; TinyEngine examples/19.3_LBM3D (lbm.cs, collide.cs, stream.cs, init.cs), MIT.

Lattice Boltzmann: each cell holds 19 flows (9 in 2D). Each step they relax toward balance, then move one cell. Ground cells are set to still air; the outer faces are held at the wanted wind. 64 x 64 x 64, graphics card, relaxation 0.56 (0.5 is the least that stays stable). No heat, moisture or cloud: he couldn't get those good enough to show.

**Take:** the four short shaders are usable if a job needs air flowing round terrain or a structure. The 9-flow flat version is a candidate for the weather grid's wind, run on the processor so co-op machines agree; the weather job compares it with a plain pressure-driven wind and picks one. **Not as it is:** no pressure from heat, no turning of the world, a fixed wind at the edges.

## 3. Erosion

Sources: https://nickmcd.me/2020/04/10/simple-particle-based-hydraulic-erosion/ ; https://nickmcd.me/2020/04/15/procedural-hydrology/ ; https://nickmcd.me/2022/04/15/soilmachine/ ; SimpleHydrology water.h and world.h, MIT.

A drop starts anywhere and runs downhill a cell at a time. It can carry more the steeper the drop and the more water already runs there: carry = (1 + 10 x discharge) x fall. It takes or leaves a tenth of the difference each cell, loses 0.1% of its water a step, and ends after 500 steps. Wherever neighbours differ in height by more than a set slope, 40% of the excess slides down. Simple version: good after about 200,000 drops, 10 to 20 s on his processor.

**Take:**
- **Flow decides carving:** carrying power grows with the water already passing, which is what turns scratches into valleys. Ours already knows it: `Hydrology`'s catchment. So cut valley depth and width from catchment and slope, with no drops (ours; far cheaper).
- **Slumping** (`World::cascade`): after cutting, sides steeper than loose ground can stand slide down, which gives V valleys and scree. Few lines, usable.
- **Hardness per layer** (SoilMachine): each soil or rock has its own wear, slump slope and settling. Ours: hard bands make steps (falls, rapids) and narrow valleys, soft rock wide ones.
- **Roots hold soil** (SimpleHydrology): planted ground erodes less.

**Not for us:** drops over the whole map are one after another and random, and our largest maps have many times his cells. Underground water and layer lists are more than any ruling asks for.

## 4. Meanders (for T7.6 "A river changes from its head to its mouth")

Source: https://nickmcd.me/2023/12/12/meandering-rivers-in-particle-based-hydraulic-erosion-simulations/ ; the code is in SimpleHydrology water.h, MIT.

Each cell also remembers which way its water was going (blended in 10% a round). New drops are pushed along it, so water overshoots a bend, runs hard on the outside and slow on the inside: the outside wears, the inside fills. Bends grow, move downstream, pinch off and leave crescent lakes and scars. 960 by 960, about 2,000 rounds. He gives no bend size against river width.

**Take:** a bend needs momentum; steepest descent alone never makes one, so our routing won't. **Ours, to try first:** do it on the river's line, not the grid, as our map cells (32 m) are as wide as most rivers. Move each point outward by the bend just upstream of it, more on flat ground and with more flow, not at all on steep ground; where the line touches itself, cut the loop off and keep it as a crescent lake. Fixed number of rounds, from the seed. Bend size against width needs a real-world source.

## 5. Plates (for T7.6 "Faults")

Source: https://nickmcd.me/2020/12/03/clustered-convection-for-simulating-plate-tectonics/ (its last fifth read as a summary only).

Heat under the crust pushes rigid plates of small pieces; where they meet the heavier goes under and the other piles up, where they part new crust opens.

**The ruling stands: "Fault lines, not plates" (decisions.md).** The one idea that fits it: a line where land is squeezed raises mountains, and a line where it pulls apart opens a rift. Our fault lines get such a kind (owner, 18 Dec: "Yes, add it").

## 6. Wind-blown sand

Sources: https://nickmcd.me/2020/11/23/particle-based-wind-erosion/ (owner, 18 Dec); SoilMachine wind.h, MIT.

Grains start on the upwind edge, fly with the wind, fall, scrape the ground where they hit and drop what they carry in the sheltered air behind a rise. Loose sand lies in its own layer over rock; sand steeper than it can stand slides; bare rock struck by grains wears slowly into sand. Dunes build and creep downwind by themselves, and sand gathers behind rocks. 256 by 256: about 62 ms for 250 grains (33 at 128, 130 at 512); his words for the code: "very raw and not optimized".

Ours (`TerrainModel.Dunes`): long ridges square to the world's wind, with a gentle windward side and a steep lee, worked out at any point without a simulation. **Take as looks to check against, no job placed:** sand drifts in the lee of rocks, walls and buildings; bare rock showing where the wind scours; dunes that shrink and break up where sand runs thin. A live grain simulation is not for us at world size.

## 7. Buildings (for F2 and the place generator)

Source: https://nickmcd.me/2019/10/30/markov-chains-for-procedural-buildings/ (owner, 18 Dec: "for procgen buildings"); code in https://github.com/weigert/territory, not read; no licence stated in the post.

Three to five room boxes start in a heap. Each step moves one box a unit, picked at random but leaning toward a better score, and leaning harder as it goes on ("cooling", from 250 down to 0.1, 1% a step, about 460 steps). The score: overlap +2, gaps inside the outline +4, below the floor +5; a shared wall, a room sitting on another, or touching the ground -5 each; lowest wins. It gives boxes only: no doors, stairs, furniture or way through, and he admits detached rooms and rooms on "giant stilts".

**Verdict:** weaker than what our rules ask for (rooms from a programme and real plans, every room reached, DESIGN.md 5 "Rules, not templates"), so it doesn't replace anything. **Take the scoring idea only:** where rooms can be packed several ways, try many small moves and keep the arrangement that scores best on our own lessons' numbers (shared walls, short corridors, few gaps). It must use the place's seed and a fixed number of steps, with the hard rules (reached, supported, sealed, inside its plot) refused outright, never just scored. No job placed.
