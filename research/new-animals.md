# New animal archetypes and parts (19 Dec 2026, second round)

The owner, 19 Dec: "If there's nay other new animal archetypes and pieces that could be dreamed up, that would be great to add to the pile. We lack pseudopods, crustaceans, and tentacled critters", then "We need huge varieties of flora and fauna parts and types."

**Ruled:** those three families, more archetypes, and a huge variety of parts and types. **Everything else is proposal.** Feeds F12 in root-fix-tasks.md. Nothing is built. Costs are estimates.
**Read** = seen in code (origin/main 8f3aa345a, shared/Bestiary). **Counted** = my own re-creation of the roll from data/wildlife.json, 3,000 worlds, not the game. The natural history is mostly textbook, from memory; section 14 says what was looked up.

## 1. Short answer

1. **The main limit isn't only the number of forms. Bodies share shapes, and parts are locked to them.** There are plenty of parts, but most never change the outline you see from 100 m.
2. **Most variety for least work:** let body shape be data, tag parts by what a body is made of, and add big back pieces any body can wear. Counted, that adds more distinct outlines than 40 new forms would.
3. **Then new bodies**, or every world still draws from the same 20. Section 4 has 37 kinds in the owner's three families, section 5 has 34 more.
4. **Much of the water is already built.** A jelly, a ray and a sea serpent exist for space. Nothing puts them in a lake.
5. **Animals of one world should look related.** One or two shared traits make a world hang together, and make two worlds differ.

## 2. What the first list got wrong

| First list | Correct |
|---|---|
| "No round-symmetric animal" | Three are nearly round: the walking bloom (a ball on four to six roots), the tripod, the gas bag. Space has a true jelly (SwimRig, Pulse). What's missing is a round body that has no front when it *moves* |
| "No animal that stays rooted" | The walking bloom roots by day (`rooted`). Missing: one that never walks |
| Crabs: splayed legs, claws, wide shell, M | Right cost, but two blocks were missed. Width is held to 0.8 of length (`FaunaQuality.Clamp`), so a crab can't be wider than long. Bodies always turn to face where they walk (`Locomotion`), so nothing walks sideways. Without both it draws as today's skitterer |
| Pill-bugs, new | The roll exists: living boulders tumble. Needs a way to open and shut, not a rig |
| Stars and urchins after the tentacle limb | Urchins and stiff stars don't need it; legged feet already splay from any hip |
| Pseudopods: one new rig for all | Every vertex follows one bone (MeshBuilder), so no skin stretches over two. That skin is the new work. Three or four of the twelve kinds don't need it, so the family can start cheaply |
| Look-alikes, new | Half exists: walking bloom and rockling. The new part is *copying this world's own plants* |
| Colony animals that break into pieces | The swarm rig already draws many bodies as one creature and thins when shot. Holding a shape is the new part, not splitting |
| Knuckle-walkers on the legged rig | One leg length serves all legs today. Needs front and back lengths. M stands |
| Squid, shrimp and anemones as ordinary work | Nothing in the planet's creature sim lives in water. Fish (Schools) are a drawn batch nothing can hunt. A water home comes first |
| Mouth tentacles and crowns of mouths as plain parts | Allowed, with care: worms out of a face's openings is the **Husk** look (DESIGN.md:24). See rule 8 |
| The owner's photo list (playtest-list.md:392) barely used | Stalked eyes with raptorial arms, star noses, see-through skin, finned ears, feathery gills, overlapping scales, frilled necks, huge forward eyes. The owner's, so they come first. Frill and scythes exist |

**Planned already, so not repeated:** upright hunters, clinging ambushers, tentacled horrors (places only), dinosaurs, arachnids, mega-animals, flocks, sentries, great herds, gravity's creatures. **World-layer values that gain a body:** `reef_stalkers`, `sea_life`, `waders`, `blind_crawlers`, `wreck_hermits`, `hive_castes`, `light_floaters`, `cliff_fliers`.

## 3. What the parts system allows today

**Six slots, in this order** (`FaunaTables.Slots`, a fixed list in code): head, horns, back, tail, limbs, tendrils. Choices a body can really get, besides "none":

| Body | Head | Horns | Back | Tail | Limbs | Tendrils |
|---|---|---|---|---|---|---|
| Legged | 10 | 9 | 8 | 7 | 3 | 4 |
| Chain (crawlers, snakes) | 7 | 6 | 7 | 5 | 2 | 2 |
| Hopper | 7 | 7 | 6 | 2 | 0 | 3 |
| Winged | 4 | 2 | 2 | 5 | 0 | 1 |
| Gas bag | 3 | 0 | 3 | 0 | 0 | 3 |

**How a part is chosen:** it must fit the rig, suit the job, be on the form's list if it has one, and not clash with parts already picked (`excludes`, `requires`). Weirdness near the world's alienness is favoured. Limbs and tendrils are kept rare on purpose: 76% and 49% come up empty (counted).

**What blocks mixing**
1. **Body shape is picked by form name in code** (`LeggedRig.BodyProfile`). Seven shapes serve every walker, and two of them, the barrel and the tucked hunter, are more than half of all walkers. This is the main reason things look alike.
2. **Insect parts are fenced by hand-written form lists.** Every new form must be added to each list or gets none. One pairing is dead: moth fliers are listed for antennae, which need a head no flier can have.
3. **Parts are drawn rig by rig.** Limbs exist only on walkers and crawlers, always as two short two-piece arms at the front.
4. **Feet aren't a choice.** They follow leg style and job. Eyes and mouths are baked into each head.
5. **Only heads, stomping feet, tails and fists hit** (`Strikes`). A claw or an arm is for show until it is added.
6. **Twelve hit spheres** to a body at most (`Rig.Hits`): enough if arms count only near the body.
7. **Nothing limits the total.** Each slot rolls alone, so one animal can be loud in all six.
8. **Six to ten species a world**, the first five of different plans. Forty more forms don't mean more kinds on one world; they mean less repetition between worlds.

**What widens it, counted.** A "look" is body shape, leg count and style, long neck or not, and any large back piece: what reads at 100 m. It counts combinations, not what an eye would say.

| | Distinct looks (effective number) | A world's animals whose form is also on another world | Same, for look |
|---|---|---|---|
| Today | 66 | 45% | 18% |
| + 10 body shapes | 99 | 45% | 16% |
| + 8 big back pieces for any body | 190 | 45% | 6% |
| + 40 new forms, nothing else | 88 | 16% | 11% |
| **All three** | **588** | **15%** | **2%** |

Forms cure "I've met this before". Shapes and big parts cure "these all look the same". Do both, parts first.

## 4. The owner's three families

**Bold** = build first. Every first attack keeps today's tell and is sidestepped at a walk. Costs of later kinds assume their family's first build is done.
**Shared keys:** *claw*, a jointed claw arm that hits; *arm*, the tentacle limb, many joints, that walks and reaches; *round*, no front; *water*, a home in lakes, rivers and seas; *flow*, a stretching skin.

### 4.1 Pseudopods: bodies that flow

| Kind | Size, where | From 100 m | From 5 m, and what it does | Needs, cost |
|---|---|---|---|---|
| **Ooze pack** | fist-sized, 20 to 40; swamp, cave | a wet patch that moves | glossy drops rolling together, parting round your feet; they heap, then splash at you as one | swarm rig with blob members. S |
| **Lobe-walker** | 0.5 to 2 m; anywhere wet | a soft lump walking | five to seven fat boneless legs, no joints to see; leans, then slaps | legged, round, thick soft legs. S to M |
| Glass flow | 1 to 3 m; swamp, cave | a glint, hard to see | clear body, dark organs, its last meal whole inside. A lobe swells, draws back, slaps | flow. L, the skin's first build |
| Gravel-coat | 1 to 2 m; anywhere | a heap of stones, not where it was | wears gravel, bones or scrap; sheds some when hit, showing wet flesh | flow. S |
| Vase-dweller | 0.5 to 1.5 m; shore, lake bed | a pot | a jar it built of grains, only lobes showing; pulls in and shuts | flow or arm. S |
| Wall sheet | 2 to 5 m; caves | a shine on the rock | a thin film grazing moss, drawing away from your lamp | flow over a surface. M |
| Dripper | 0.4 to 1 m; caves | a hanging drop | drips land first as its tell, then it drops beside you | flow, today's ceiling drop. S |
| Vein net | 4 to 8 m; forest floor, caves | a fan of threads | pulses, creeps a hand's width while you watch; cut, it shrinks to a lump. Must not look like the Husks' veins | drawn the way Veins.cs draws. M |
| Gatherers | 0.1 m each, then 2 m; damp ground | nothing, then a pillar | crawling drops stream in, pile into a slug and walk off as one | swarm that takes a shape. M |
| Splitter | 3 to 4 m; swamp | a slow hill | badly hurt, it parts into two, each with half the health; four at most | flow. M |
| Ray-ball | 0.3 to 1 m; water, wet shore | a ball of light lines | hundreds of stiff hair-thin rays; tips itself along on them | many-point legs, or drifting in water. S |
| Lake-bed giant | 8 to 12 m; deep water | a pale shape below | passes under, unhurried, organs lit. Never attacks | flow and water. M |

### 4.2 Crustaceans: jointed armour

| Kind | Size, where | From 100 m | From 5 m, and what it does | Needs, cost |
|---|---|---|---|---|
| **Wide crab** | 0.4 to 2 m; shore, wet, any | a low slab running sideways | one claw to crush, one to cut. Claws rise and spread, then a sideways rush. Armour in front, soft joints behind | wide shape, sideways walk, claw. M, the first build |
| **Signaller** | 0.2 to 0.5 m; mudflats, hundreds | a flat that twinkles | each lifts one huge pale claw in time with the rest; all drop into holes as you near | one-clawed crab, batch-drawn. S |
| **Pill-bug** | 0.3 to 2 m; dry, forest, caves | a herd of ribs | hit, each snaps shut into a ball. Wait, or turn it | chain, shut pose. S to M |
| **Shell wearer** | 0.5 to 3 m; shore, wrecks, ruins | scrap | stands up under a skull, drum or hull panel; swaps when it finds better. Its home is salvage | crab, borrowed shell. S |
| Long-claw | 1 to 3 m; rivers, caves | a long low body | two long thin claws; its fan tail snaps and it shoots backwards | chain, claws, fan tail. S |
| Puncher | 0.6 to 1.5 m; shore holes | a bright dot at a hole | stalked eyes lock on you, clubs cock, then a crack. Stand off its line | legged, club arms, stalk eyes. S |
| Dome-back | 0.5 to 1.5 m; beaches | a helmet | a plain smooth dome and a spike tail to right itself. Some nights, hundreds on one beach | dome shape, spike tail. S |
| Tall spider-crab | 3 to 6 m; shallows, light worlds | a walking frame | tiny body, thin legs, dead quiet | stilt legs, crab parts. S |
| Trunk-climber | 0.8 to 1.4 m; forests, cliffs | a dark knot on a trunk | backs down, claws clacking, and drags off a carcass you left | crab that climbs. S to M |
| Shovel-face | 0.4 to 1 m; sand, shallows | nothing | flat as a tray, broad plates for a face; bursts from the sand and settles further on. Harmless | flat shape, plate mouth. S |
| Barnacle bed | 0.05 to 0.6 m; rock, hulls in water | a crust | opens as a wave of feathery feet, rattles shut as you near | rooted field. S after the first field |
| Glow krill | finger-long; seas at night | a light moving under the water | parts round a swimmer | Schools with light. S |
| **Reef-back** (giant) | 6 to 10 m; shore | a rock with its own pools | a whole reef rides on it: fans, weed, small crabs. Walks at dusk; stamps slowly if hurt | giant crab, reef back, riders. M |

### 4.3 Tentacled critters

| Kind | Size, where | From 100 m | From 5 m, and what it does | Needs, cost |
|---|---|---|---|---|
| **Arm-walker** | 1 to 3 m; shore, forest, wet | a dark thing pouring over rocks | walks on curled arm tips, no two steps alike; skin shifts to match the ground. One arm coils back, then whips | arm, round body. M to L, the first build |
| **Beard-face** | any walker | an ordinary beast | a face of thick feelers that mow grass into a beak | head part for today's bodies. S |
| **Crown-mouth** | 1 to 4 m; damp ground | a fat worm with a mop | soft tube, a crown of feeding arms sweeping the soil, pulled in when touched | chain, new head. S |
| Bell-walker | 1 to 2 m; forest, night | a moving tent | skin between its arms; flares it to show false eyes, then hurries off | arm, skirt. S |
| Many-necks | 2 to 4 m; swamp | a bush of necks | three to five necks, each with a mouth, squabbling over food. One draws back while the rest watch | legged, more necks. M |
| Lace-arms | 1 to 4 m; cliffs, reefs | a ball by day, a wide bowl at dusk | arms fork and fork again, combing small fliers from the wind. Harmless | round, branching arms. M |
| Stilt-arms | 3 to 5 m tall; wet plains | three poles and a bag | stands on three stiff arms, picks with the others | tripod with arms. S |
| Pot-dweller | 0.3 to 1 m; ruins, wrecks, reefs | nothing | arms feeling round the rim of a pipe or skull; gone when you look in | arm, fixed place. S |
| Canopy clinger | 0.2 to 0.5 m; trees | a fruit | hangs by two arms; startled, spreads its skin and drifts down | arm, small. S |
| Squid pack | 0.5 to 2 m; seas | flickers of light | skin flashes pattern to pattern; jets backwards | water, swim rig with arms. M |
| Coil-shell | 0.4 to 2 m; lakes, seas | a pale disc hanging | up by night, down by day, arms half out | water, swim rig, coiled shell. S |
| Deep arms (giant) | 10 to 20 m; deep lakes, seas | one arm breaking the surface, once | never leaves deep water: the "large shape passing below" DESIGN.md:442 already asks for | water, arm. M to L |

## 5. Thirty-four more

### Other symmetries and limb orders
| Kind | What you see, and what it does | Needs, cost |
|---|---|---|
| **Stars**, 5 to 20 arms, hand-sized to 3 m | never turn, just go another way; brittle thin kinds row fast | round, stiff arms. S to M |
| **Urchins**, fist-sized to 1.5 m | a ball walking on spine tips; spines swing to point at you | round, many points. S |
| Three-whorl, 0.5 to 2 m | a disc with three curled ridges and three feet, turning slowly as it walks. Nothing alive on Earth is built so | round of three, new shape. S |
| Walking lily, 1 to 3 m | a cup of feather arms on a stalk; when food runs out it bends, pulls up its foot and walks on its arms | arm, stalk. M |
| **Two-ended crawler**, 1 to 4 m | a head at each end; it never turns round and can't be flanked. Step off its line | chain, second head. S |
| **Blade body**, 1 to 6 m | a tall thin upright fan on legs: huge from the side, a line from the front. Turns broadside to warn, edge-on to vanish | body shape. S |
| **Arch-back** (giant), 5 to 8 m | an arch you can walk under, legs down both sides; small animals shelter beneath | body shape, giant. S to M |
| Tower-walker, 2 to 5 m | an upright column with rings of legs at three heights; walks on the lowest, climbs trunks and pillars with all | stacked hips. M |
| Crutch-walker, 0.4 to 2 m, shores | swings itself on two thick front limbs, tail dragging a groove | two legs and a tail prop. M |
| Flat-sided walker, 0.4 to 1.5 m | lies on one side for life: both eyes on top, mouth askew, rippling along on a fringe of rays | body shape, fringe. M |

### Soft bodies
| Kind | What you see, and what it does | Needs, cost |
|---|---|---|
| **Snails**, fist-sized to house-sized | coiled, cone, flat or spiked shells; a wet trail shows where it went. Pulls in when hit | chain, flat foot, shell backs. M |
| Frill-slugs, 0.2 to 2 m | bare, gaudy, waving plumes; nothing hunts it | flat foot, plumes. S after snails |
| Loopers, 0.3 to 3 m | arch and stretch; at rest, one stands stiff as a twig | chain, arching gait. S |
| Mud herds, 0.3 to 1 m | pale bags on tube feet, dozens all facing one way, ploughing mud | many short soft legs. S |
| Velvet crawlers, 0.5 to 2 m | soft, beaded skin, many stub legs, two long feelers | chain, skin, soft legs. S |

### Rooted animals (drawn as fields, like fish)
| Kind | What you see, and what it does | Needs, cost |
|---|---|---|
| **Feather fans and tube worms**, 0.1 to 2 m | a bright field that vanishes in a wave as you walk in, then creeps back out | the first rooted field. M |
| Anemones, 0.1 to 3 m | sway and fold; big ones sting what brushes them. Walk round | same. S |
| Great clams, 0.5 to 3 m | patterned lips, slow shutting, a squirt of water. Never shut on you (section 11) | same. S |

### Many as one, two together
| Kind | What you see, and what it does | Needs, cost |
|---|---|---|
| **Heaping swarm** | skitterers pour into a pile, a ridge, a leaning tower; the tower leans, then falls where you stood | swarm that takes a shape. M |
| **Marching column** | small carriers in line with leaves or crumbs, hundreds of metres; it leads somewhere | swarm along a line. S to M |
| String colony, 5 to 30 m, seas | hundreds of bells in a chain, lit in order down its length | water, swim rig in links. S to M |
| **Riders and hosts** | cleaners, perchers and sucker-fish on any giant. Shoot the giant and they scatter, or come for you | pairs two kinds already rolled. M |
| Tethered pair, 1.5 to 3 m each | two hunters walk abreast with a web of skin between them, sweeping the grass. Go round, not between | two legged bodies, one sheet. M |

### Odd hunters and workers on legs
| Kind | What you see, and what it does | Needs, cost |
|---|---|---|
| **Tongue-hunter**, 0.3 to 3 m | squat, huge mouth, still. Throat swells, tongue goes straight. Mostly eats small things in front of you | hopper, new strike. S to M |
| **Knuckle-walker**, 1 to 3 m | fists and short back legs; stands to threaten, throws rocks in a high slow arc | front and back leg lengths. M |
| Spade-digger, 0.4 to 1.5 m | star nose, shovel hands, a moving ridge, fresh earth heaps | new parts. S |
| Water-skater, 0.3 to 1.5 m | stands on the water on long legs, darts, leaves rings | legged on water. M |
| **Copycats** | one of this world's own bushes, reeds or fungi gets up and leaves. Harmless, shy | legged, back taken from the flora module. M |

### Air and water
| Kind | What you see, and what it does | Needs, cost |
|---|---|---|
| **Many-wings**, 1 to 4 m | a long body rowing through the air on eight to twelve pairs of small wings. Passes over, never hovers | chain body, wing pairs. M |
| Roosters, 0.3 to 1 m | hundreds hang folded like leaves; at dusk they all let go | winged, hanging rest. S to M |
| **Jellies, rays, serpents**, 0.2 to 15 m | pulse, flap, ripple | water; built for space (SwimRig). S each |
| Big-jaw and lure fish, 1 to 6 m | the hunter that splits a school; in dark water, one small light that shouldn't be there | water, fish shape, today's heads. S to M |
| Sieve giant, 8 to 15 m | swims with its mouth open like a tunnel | water, comb mouth. S |
| Paddle-backs, 0.5 to 4 m | shelled, four paddles; drag up a beach to lay; hatchlings run for the sea (the owner's photo list) | legged, paddles, shell. M |

## 6. Parts library

*Italic* = on the owner's photo list. **Bold** = changes the outline, so do those first.

**Body shape** (new, replaces the form-name list). Barrel and tucked hunter exist. Add **wide plate, dome, blade, arch, hump, pear, hourglass, long tube, flat tray, saddle, keel, fan**.

| Slot | Has | Add |
|---|---|---|
| Head outline | snout, jaws, beak, skull, mandibles, hammer, lantern, maw, dome, twin | **spoon bill, sucking snout, trunk, crescent, shield face, bulb, flat plate, cleft, tiny head on a great body** |
| Mouth (new, split from head) | baked in | side-closing jaws; sifting comb; mouth underneath; rasp disc; beak in soft flesh; *star nose*; lips of feelers; pouch; saw edge; needle |
| Eyes (new, split from head) | baked in | *stalked*; *huge and forward*; a row; a cluster; a ring round the body; one wide slit; on the shell rim; none, with pits; false eyes on back or wing |
| Crest (today's horns) | pair, tusks, ram, brow, antlers, spike, antennae, frill, crown | **fan that opens, comb, plume, hollow tube, single blade, soft branching antlers, casque**; *finned ears*; feather antennae |
| Throat and gills (new) | none | **blow-up sac**; *feathery gills*; glowing gill slits; dewlap; ruff |
| Back | ridge, plates, shell, spines, sail, crystals, bubbles, vents | **coiled shell, cone shell, crab shell, borrowed scrap, reef, fan plates, double sail, banner fins, tall chimneys, honeycomb, trailing plumes, moss and shrubs**; hinged plates; *overlapping scales* |
| Front limbs (today's limbs) | arms, feelers, scythes | **claws: matched, uneven, long and thin; clubs; spades; paddles**; *raptorial arms, folded*; grasping hands; rakes; hooks; a long pair of feeding arms |
| Legs | upright, splayed, stilt, roots | **long in front, long behind, knees above the back**; soft and jointless; fringed for swimming; a fringe of many; suckered |
| Feet (new) | follow legs | webbed; snow pads; splayed toes; suckers; tube feet; *furred*; hooks; single hoof |
| Tail | whip, spiked, quills, club, fin, stinger, twin | **fan, paddle, pincers, banner, long spike, coil, plume, ball of spines**; rattle; lure; one that drops off |
| Wings | two or four, skin | feathered; four unequal; scalloped; see-through; leaf-shaped; rows |
| Tendrils | whiskers, chin, back, hanging | **mane, skirt, knee streamers, mop**; mouth feelers |
| Skin | hide, fur, wool, blubber, scale, thin skin, chitin, shell | *see-through with organs*; slime; feathers; bristles; warts; velvet; pebbled; cracked mud; frost; moss; loose folds; metal dust |
| Markings | 8 patterns | false eyes; warning bands; edge glow; spots that travel; colour by mood; matched to its ground |
| Hangers-on (new) | none | egg rows; young on the back; barnacles; cleaners; weed; last season's shed skin half off |

**Cost.** A new slot is a name in the fixed list, a "none", and drawing in each rig that takes it: S on walkers, more if every rig wants it. Splitting eyes and mouths means taking the ten heads apart: M, once. Skins, hangers-on and markings go on after the body is built (Coats.cs), so they fit any rig: S each.

### Rules that keep it an animal
1. **Say what the body is made of:** bony, armoured, soft or round. Parts name the stuff they suit. One tag replaces the hand-written form lists, and new forms get their parts free.
2. **Two loud things at most.** One big feature, one supporting, the rest quiet. Today nothing stops six.
3. **Parts serve the job.** Grazers sift, crop, reach. Hunters grab, pierce, outrun. The job is rolled first already; keep that.
4. **Weight needs holding up.** Big shells and reefs need four legs or a foot; big claws need a wide front; stilts carry little.
5. **Wet things stay wet.** Gills, slime, clear skin and soft crowns only in water, swamp, cave or damp forest. No fur on swimmers.
6. **Lost senses are replaced.** No eyes means big ears, feelers, pits or clicks.
7. **Round bodies** take no head, crest or tail. They get a crown, rays, a mouth below, eyes in a ring.
8. **Keep off two looks.** Worms out of mouth, eyes or ears is the Husks. Near-black with hot pink light is the Hollow. Face feelers grow from the skin, take its colour and stay outside the mouth.
9. **Nothing cute, nothing funny.** Small eyes unless the part is eyes, small heads, no smiles, no wobble for its own sake.
10. **Bright means something:** foul, stinging or courting, and the same on every animal of that world.

### A world's family resemblance
Each world rolls **one or two shared traits** that most of its animals carry: six limbs, stalked eyes, hinged plates, feathers, a fan crest, glowing edges, a way of calling. About three in four get them; the rest are strays. Animals then look as if they grew up together, and the next world looks different. One roll that leans part weights: **S.** I found nothing like it in the docs.

### How many kinds a world holds
Land stays at 6 to 10, so hunters and herds keep their room. Add two small lists: **water, 2 to 4** where water is clean; **small and rooted, 2 to 4**, harmless, batch-drawn. New bodies also need plans of their own, or the "first five differ" rule puts every newcomer in competition under Crawler or Oddity.

## 7. How they act

**First strikes.** Tell 0.4 to 0.8 s, then a commit, as now.

| Strike | The tell | Get clear by |
|---|---|---|
| Claw crush | claws spread, body rises | stepping back |
| Sideways rush | legs bunch on one side | stepping off its line |
| Punch | clubs cock, eyes lock | leaving its line |
| Arm whip | one arm coils behind | stepping right in or well out |
| Tongue | throat swells, head levels | one step sideways |
| Lobe slap | a lobe swells and draws back | one step sideways |
| Tower fall | the heap leans | walking out from under |
| Thrown rock | stands, arm back | moving; the arc is slow |
| Spray (acid, steam) | rear lifts, hiss | leaving the cone; today's spit, spread out |
| Spine throw | all spines swing to you | cover or distance |
| Back-flick | fan tail cocks | not standing behind it |
| Net sweep (pair) | both turn the same way | going round the end |

**Escapes:** snap shut; roll off; shoot backwards; drop an arm or tail that keeps twitching; burst from sand and settle elsewhere; pull in as a wave; turn edge-on; puff up; scatter; play dead; leave the shell behind; let go and drift.

**Gaits:** sideways scuttle; tip-toe on arms; pour; arch and stretch; ripple of many feet; one-foot glide; three-foot turn; crutch swing; fist walk; row with arms; skate; climb with rings of legs; march in line.

**Sounds:** claw clack answered by claw clack; shell knock; air through tubes, low and far; throat boom; rasp of plates; rattle; bubbling; a wing hum whose pitch is its size; drumming on the ground, passed herd to herd.

**Displays, harmless and worth watching:** hundreds waving one claw in time; skin patterns answering each other; fans opening at dawn; light running down a chain at night; two males standing tall to compare; a beach of egg-layers; a shed skin left standing where something big grew, which tells you what is about.

**Ambush stays a minority:** of 71 kinds, only the dripper, puncher, tongue-hunter and lure fish wait for you. Copycats, pots and buried kinds are harmless.

## 8. Frame cost

- A body is a few skinned meshes however many pieces it has; pieces cost posing. By the layout code a walker has roughly 25 to 50. Eight arms of six joints is about 50: no worse.
- Twenty-armed stars and lace-arms: fewer joints an arm, no shadows on arms, held still past 60 m.
- Rooted fields, signallers, krill and columns are drawn in one batch like fish: cheap in hundreds, but none can be hunted alone.
- **Flowing skin: unmeasured.** Likely cheapest as one closed skin pushed out by 12 to 20 moving lobes, not balls blended each frame. See one greyed, and time six in view, before building the family.
- Splitters, colonies and riders count against the creature budget. Cap them.

## 9. Dropped

| Idea | Why |
|---|---|
| Wheel and ring bodies | look silly; living boulders tumble already |
| Tube worm that lunges from a hole | reads as today's burrower |
| Living quilts and carpets | carpets were left out on 19 Dec |
| Harvestmen, web-weavers, trapdoor hunters | arachnids are planned |
| Round land hunters all arms | that is the place horror |
| Small air jellies | read as small gas bags |
| Seven legs, one leg | the code's own note: reads as broken |
| Steam breathers | chimney backs exist |
| Parasites in or on the sleeper; poison, sickness | DESIGN.md:694, no ailments. A sting is damage |
| Mound and nest builders | DESIGN.md:446, "nothing builds nest structures" |
| Small animals stacked on each other | funny |
| Running terror birds, giant insects, shaggy ice beasts | today's bodies with feathers, size or fur once the parts are in |

## 10. Where each belongs

Shores and water gain most, where there is least today. **Swamps:** oozes, tongue-hunters, many-necks, mud herds. **Caves:** sheets, drippers, pill-bugs, pale long-claws, fans at warm vents. **Forests:** arm-walkers, trunk-climbers, snails, columns, copycats. **Dry:** pill-bugs, blade bodies, diggers. **Cold:** urchins, pill-bugs, knuckle-walkers with fur. Heavy worlds favour crabs, snails, stars and oozes; light ones spider-crabs, stilt-arms and tower-walkers, through F12's gravity weights. Crabs, snails and stars turn up anywhere; oozes, arms and odd symmetry grow commoner with alienness. Water animals stay in water and shore ones by the bank, as the owner ruled.

## 11. Set apart for the owner

These take control away from the player, so none is in the kinds above. Only Husks seize the sleeper today.
- **Holds:** claws that grip, coils, a tongue that pulls you in, clams that shut on a foot.
- **Swallows:** a pseudopod that flows over you; a giant that gulps.
- **Slows:** glue spit, webs, sticky threads.
- **Blinds or stuns:** ink or dust across your screen, shocks.
- **Takes:** climbers that snatch something you carry.

## 12. Order

| Step | What | Cost | Opens |
|---|---|---|---|
| 1 | Body shapes as data; body-stuff tag; width limit by form; two-loud-parts limit; a world's shared traits | S each, M together | every later part and form |
| 2 | **Twelve big backs, then crests, tails and skins** on today's bodies | S each | today's 20 forms stop looking alike |
| 3 | **Claw and sideways walk** | M | 11 of the 13 crustaceans |
| 4 | One-change bodies: blade, arch, two-ended, loopers, urchins, stiff stars, mud herds, lobe-walkers, ooze packs | S to M each | nine new outlines; the first pseudopods |
| 5 | **Water home**, then jellies, rays, serpents, jaws, sieve giant | M, then S each | about ten water kinds |
| 6 | Rooted fields; snails | M each | shores, caves, vents |
| 7 | **Tentacle arm**, shared with the place horrors | M to L | eight tentacled kinds, lilies |
| 8 | Eyes, mouths and feet as slots | M | every head and leg |
| 9 | Swarms that take shape, columns, riders, copycats, knuckle-walkers, many-wings | M each | |
| 10 | Flowing skin, after one is seen and timed | L | seven pseudopods |

Steps 1 and 2 change which animals existing worlds roll, so land them together, once.

## 13. Text for F12

- **New archetypes and parts** (owner, 19 Dec: "We lack pseudopods, crustaceans, and tentacled critters"; "We need huge varieties of flora and fauna parts and types"; kinds, parts, rules, order: research/new-animals.md; all but the three families is proposal). **First, what makes every body vary:** body shape as data, not a list by form name; parts tagged for the body stuff they suit (bony, armoured, soft, round); two loud parts at most; one or two traits shared by a world's animals. **Then:** big backs, crests, tails and skins for today's forms; crustaceans, with a claw that strikes and a sideways walk; one-change bodies; a water home, opening the jelly, ray and serpent built for space; rooted fields and snails; the tentacle arm, shared with the place horrors; swarms that take shape, riders, copycats; the flowing skin last, after one greyed moving one is seen and timed. Water kinds and small harmless kinds get short lists beside the 6 to 10. Nothing holds, swallows, slows or blinds the sleeper. **Proof:** on 40 fresh worlds with air, compare grey outlines at 100 m: between random pairs of worlds at most 5% of one's animals have a near-twin on the other (outlines overlapping over 80%) and at most 20% share a form. Today's build is measured first and must fail. Every built family turns up, none on over half the worlds; ambushers stay under a fifth; each first attack misses a sleeper who walks aside.

## 14. Owner choices, doubts, sources

1. **May any animal hold, slow or blind you?** Answered for grabbing and swallowing (owner, 19 Dec): "No, only Husks". Pick for the rest: no. Being seized stays the Husks' own horror. Ink or dust may hang in the world and hide the animal, never cover your screen.
2. **Should one world's animals look related?** Pick: yes, one or two shared traits on about three in four.
3. **More kinds per world?** Pick: keep 6 to 10 on land; add 2 to 4 in clean water and 2 to 4 small harmless ones.

**Unverified**
- The variety counts are my re-creation of the roll and my own idea of a "look". The order of the gains should hold; the exact figures may not.
- The frame cost of a flowing skin, and of many arms in view.
- Fighting in water: nothing on a planet lives there in the creature sim, and I didn't check the sleeper's weapons under water.
- Sideways walking, stacked leg rings, and front and back leg lengths: they look possible in LeggedRig; not tried.
- 80% overlap as "near-twin" is a guess. Set it from a sheet the owner has seen.

**Looked up** (search summaries, not full papers): kinds of pseudopod, en.wikipedia.org/wiki/Pseudopodia; crab, lobster and shrimp as three plans, and 3.8 m spider-crabs, en.wikipedia.org/wiki/Crustacea; octopuses walking on two arms, en.wikipedia.org/wiki/Amphioctopus_marginatus; rolling mantis shrimp, Wikipedia "Animal locomotion"; flatfish walking on fin rays, nationalgeographic.com, October 2018; threefold fossils, Wikipedia "Ediacaran biota"; chain colonies tens of metres long, livescience.com/weirdest-sea-creature-discovered.
