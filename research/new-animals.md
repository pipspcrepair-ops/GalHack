# New animal archetypes and parts (19 Dec 2026)

The owner: "If there's nay other new animal archetypes and pieces that could be dreamed up, that would be great to add to the pile. We lack pseudopods, crustaceans, and tentacled critters". Families 1 to 3 are the owner's; 4 to 12 and the parts are Planning's ideas for that pile. Feeds F12 in root-fix-tasks.md. Nothing is built; costs are Planning's estimates.

**Read in code** (origin/main, shared/Bestiary): 20 surface forms and 4 place crawlers (data/wildlife.json); rigs Legged, Chain, Hopper, Winged, GasBag, Swarm, Finned, Clinger, Crawler, Humanoid. Part slots: head, horns, back, tail, limbs, tendrils. The only front limbs are `arms`, `feelers` and `scythes`; tendrils are dressing, no body moves on them. So there are no pincers, no body that flows, no body carried on tentacles, no round-symmetric animal, and no animal that stays rooted.

## 1. Archetypes

Each is a family with wide variety, never one creature. "Rig" says what carries it.

| # | Family | What varies | What you see, and how it fights | Rig, cost |
|---|---|---|---|---|
| 1 | **Pseudopods** (owner) | Clear, with dark organs and its last meal inside; crusted in gravel, bones or scrap; thin sheets on cave walls; tall ones that rear a column; fist-sized to car-sized | Flows: a lobe reaches out, sticks, and the rest pours after it. The tell is a lobe drawing back and swelling before it slaps. Big ones split into two smaller when badly hurt, with a cap on the count | New soft-body rig: lobes as moving spheres under one skin. L |
| 2 | **Crustaceans** (owner) | Crabs, wide and walking sideways; long lobster bodies with a fan tail; pill-bugs that roll shut; tall spider-crabs; horseshoe domes; shrimp swarms in water | Big uneven claws, one to crush and one to cut. Claws rise and spread as the tell. Lobster kinds flick backwards to escape. Front armour is thick, joints and belly soft, so you flank it | Legged (splayed), new claws and wide shell. M |
| 3 | **Tentacled critters** (owner) | Land octopus kinds, 4 to 10 arms; squid kinds in water; many-necked ones where each arm ends in a mouth; small ones in trees and tide pools | Walk on curled arm tips, reach, climb, squeeze low, change colour to match the ground. One arm coils back before it whips. Shares its limb with the ruled "tentacled horrors" for places | New tentacle limb on a round body. M to L |
| 4 | **Stars and urchins** | Five to twenty arms; brittle thin arms that row; balls of long spines that walk on their points | No front or back: it never turns, it just goes the other way. Mostly harmless; spines hurt if touched, and drop off | Round body from 3. S to M after it |
| 5 | **Rooted animals** | Anemones, tube worms, barnacle beds, giant clams, feather fans | Fields of them on shores, wet rock, vents and caves. They snap shut or pull in as you come near, in a wave. A few large ones strike from where they stand. F24's plants swallow; these are animals and flinch | New, no walking: base, stalk and crown. M |
| 6 | **Snails and slugs** | Coiled, cone and flat shells; bare slugs with frills; house-sized ones | One wide foot with ripples running along it, and a wet trail that shows where it went. Pulls into its shell when hit; you wait, or turn it | Chain body with a flat foot. M |
| 7 | **Shell wearers** | Wears what its world has: a skull, a barrel, a hull panel, a drum | Looks like scrap until it stands up. Changes to a bigger home when it finds one. Gives `wreck_hermits` in world-layers a body. The scrap can be salvaged afterwards | Crustacean (2) with a borrowed shell. S after 2 |
| 8 | **Squat tongue-hunters** | Toad kinds, chameleon kinds, warty, smooth or leaf-edged | Sits still with a huge mouth; throat swells, then a tongue shoots in a straight line. Step sideways. Mostly eats small things in front of you | Hopper, new tongue. S to M |
| 9 | **Knuckle-walkers** | Long front arms and short back legs; some heavy, some rangy tree-swingers on the ground | Moves like nothing we have: walks on its fists, stands to threaten, throws rocks and branches | Legged with front and back legs of different length. M |
| 10 | **Colony animals** | Ribbons, rings and rafts of many small bodies joined as one | Moves as one animal, breaks into pieces when shot, and the pieces try to join up again | Chain or Swarm with links. M |
| 11 | **Passengers** | Riders, cleaners and sucker-fish on bigger animals; a big one with its own guard | Two kinds that live together. Shoot the giant and its riders scatter or defend it. Makes every existing giant more interesting | Pairing rule between species already rolled. S to M |
| 12 | **Look-alikes** | Animals shaped as this world's own bushes, reeds, rocks or fungi | One bush in the patch walks off. Takes shape and colour from what the flora module rolled. Mostly harmless and shy, so it isn't one more ambusher | Legged with a plant or rock back. S to M |

## 2. Parts, to swap onto any body that suits

| Slot | New parts |
|---|---|
| Front limbs | Pincers: matched, uneven, long and thin; punching clubs; paddles; digging spades; grasping hands; a pair of long feeding tentacles |
| Mouth and head | Beard of tentacles round the mouth; trunk; shooting tongue; long sucking snout; comb of bristles for filtering; sideways jaws; a mouth underneath; a beak inside soft flesh; a crown of small mouths |
| Eyes | Stalk eyes (the owner's photo list has these); a row or cluster; one ring all round a body with no front; no eyes, with big ears or pits |
| Back | Wide crab shell; hinged plates that roll shut; coiled shell; borrowed scrap; barnacle crust; egg clusters; young riding; moss and small plants |
| Tail | Fan tail that flicks backwards; pincer tail; flat paddle; rattle; a lure that looks like food; a tail that comes off |
| Feet | Webbed; broad snow pads; splayed toes; suckers; points; one wide foot |
| Skin and extras | See-through with organs; wet slime; colour that shifts with mood; bristles; feathers in crests and ruffs; inflating sacs; beads of glue |

**Ways to fight and escape, so new bodies don't all pounce:** pinch, punch, tail flick, sideways rush, whip, slap, spray, squirt and blind (ink in water, dust on land), drop a limb and run, roll shut, split, puff up. Each has its own tell, and a first attack can always be sidestepped. Holding the sleeper in a claw or coil is **not** included: that takes away control and is the owner's call.

## 3. Where they fit

- Water and shores gain most: crabs, anemones, stars, squid, shell wearers.
- Caves: pseudopod sheets, rooted tube worms, snails. Swamps: pseudopods, tongue-hunters, snails.
- Dry and cold worlds: pill-bugs, horseshoe domes, knuckle-walkers.
- Heavy worlds (gravity-and-life.md): pseudopods, crabs and snails suit the weight. Tall spider-crabs suit light ones.
- The weirdness rule holds: crabs and snails anywhere; pseudopods and tentacles common on alien worlds, rare on familiar ones.

## 4. Order

1. **Crustaceans**, with claws, stalk eyes and wide shells: most new looks for least work, and shell wearers follow almost free.
2. **The tentacle limb**: opens tentacled critters, stars, rooted animals and the place horrors.
3. **Parts** from section 2 that fit today's bodies: they widen all 20 forms at once.
4. **Pseudopods**: the only one needing a wholly new kind of rig. Test the moving skin for frame cost first, with several in view.
5. The rest, cheapest first.

## 5. Doubts

- A flowing skin may be costly or look like a bag of balls. One greyed, moving pseudopod should be seen before its family is built.
- Colony animals that rejoin and big ones that split need a cap on bodies.
- Colour change and look-alikes must not make every walk a guessing game: ambushers stay a minority (F12).
