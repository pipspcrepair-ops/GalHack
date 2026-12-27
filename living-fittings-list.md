# Living fittings: the list

*Draft, 12 Dec 2026, T7.40 step 1, for the owner's review. It changes no data. Choices marked "default" are the designer's; Planning confirmed all six (12 Dec). The owner set the replicators' sizes (T7.34: 1×1×1, 1×2×1, 2×2×1) and the table, counter, shower, medical console and planter rows (12 Dec); the joining, room and proof text follows them.*

The ask (owner, 12 Dec): "There are also interior living blocks we should be able to build, like tables, beds, toilets, wash basins, lockers etc. These would be used as flavor blocks for NPC structures, kind of important." Then: "Beds include bunks, too."

## Rules

- **One deco block, a gallery of pieces** (DESIGN.md, "Decorations"): tables, toilets, bunks and the rest are built under the one universal deco block, picking the piece from a gallery. Each piece then takes a **style**, picked like a construction block's shape (owner, 12 Dec). A style keeps its piece's cells, so a placed piece can be restyled where it stands.
- **Sized to the makers' body** (owner's squat-lander question and "Yes, send it", 13 Dec): seat height from lower-leg length, seat width and armrest gap from hip width plus dress room, desk top from seated elbow height, counter from standing elbow height, frame stoutness from gravity. The human figures in this list are that rule for a human; other folk wait on #536.
- **Real size, against a 1.8 m body.** Anything a person sits, lies or stands in is sized so a 1.8 m body visibly uses it (owner, 12 Nov; T7.34's fixed devices). Most of Empyrion's living pieces fill one 2 m cell (its bed, bunk, toilet and locker are 1×1×1). The 12 Dec halfway rule (one Empyrion block = one 1 m block) would make a bed 1 m long, so living pieces go by real size, with Empyrion as reference only.
- **Drawn at real size, never stretched.** A piece is modelled at the size in the table, set at the bottom of its cells: a wall piece (counter, sink, hob, locker, shelf, cabinet, console, basin) against the back of its cells with its use side at the front, a free-standing piece (table, bed, bath, chest, bin, planter, medical stand) at the front as before (designer, 13 Dec: front-set wall pieces stood 0.4 to 0.6 m off the wall). Today's deco mesh is scaled to fill its rounded-up cells (one-metre-grid.md 8), which would make a 0.5 m nightstand 1 m tall. For living pieces, that scaling gives way (default).
- **Pieces combine** ("Nothing bespoke", 7 Nov). Benches, lockers, shelves, basins and curtains join with a like neighbour of the same style: one seat, trough or rail, sides only at the outer edges, ends finished where a run stops. A bed placed on a bed becomes a bunk. Tables and counters don't join: they come in sizes, picked like a door's size (owner, 12 Dec), and a longer run is sized units set end to end, meeting flush.
- **Mostly flavour, not machines** (default). A piece that looks like it can hold things holds things, each with its own contents (owner, 27 Dec; figures in root-fix-tasks.md T7.40), and display decos show real readings (owner, 27 Dec). No other living piece adds storage, power use or a job. The working pieces stay the devices T7.34 sizes: the cryopod, the healing booth, refrigeration, the replicators and lights. In places, P8's loot may sit in a storing piece.
- **Doors open by hand.** Locker, wardrobe and cabinet doors have no locks. Using a locker opens its contents and the door stays shut (owner, 6 Dec, the bunker locker).
- **No text.** Screens show pictograms and graphs, books have blank spines, and there are no notice papers. Signs come from the approved set only (owner, 7 and 26 Nov).
- **A use cell.** Each piece names its use side: one clear cell there, plus DESIGN.md's 0.9 m walk from every door to each use side (owner, 15 Nov).

Sizes are cells **wide × high × deep** (width across the front, depth front to back), then the real size in metres.

- **Settled with the greyed sheet** (designer, 13 Dec, living-fittings-sheet-1 to -4.png, from the list's own rules):
  - A counter corner is a join, not a piece: a counter unit with like neighbours on two perpendicular sides becomes the corner unit, its top an L, so both runs meet it flush.
  - Stacked beds keep 1.0 m clear above each lower mattress (a seated 1.8 m body needs about 0.94 m): tops at 0.45, 1.6 and 2.75 m, in 1×2×2 and 1×3×2.
  - The planter's pot is 1×1×1; its plants are separate plant pieces set into it, which may rise above it.
  - The curtain's rail sits at 1.95 m, inside 1×2×1.
  - The counter's 2×1×3 is an island 3 cells long, two 0.6 m runs back to back worked from both sides; the sheet approved (owner, 13 Dec: "Yes, looks good. Desk shaped tables should exist, too. As well as things like wall mounted screens that can be placed on walls.").
  - Desk (owner, 13 Dec, on the bedd7265 desks: "Still quite bad. Use this as reference. No drawers.", with a photo of an industrial L corner desk; final at proto/blocks 2fc0dfe1): top 0.8 deep, flush to the wall, surface at 0.75, 0.05 thick, overhanging 0.02 at the front and free ends; black 0.04 square-tube frame, legs 0.70; an apron 0.66–0.70 directly under the top; a stretcher 0.10–0.14 along the back and ends, never the front; front legs only at a run's free ends, no leg at an L's inner front corner (owner: "This front leg here should be removed, too"), the corner standing on its back leg; no drawers or panels. A staged or generated L runs 2 m on each arm, corner included (owner: "reduce it to two meters each length"). A seated body's knees go under the top and its feet clear the stretcher and legs. A run of desks is one desk. Updated at T7.2 (proto/blocks 7d224c8c): top 0.71–0.75 (0.04 thick), apron a 0.02 flat bar at 0.69–0.71, so the tallest body the people code rolls (1.89 m) clears it by 3.0 cm.
  - Wall screen: a thin panel hung on a wall face like a light, no cell of its own, centre about 1.4 m; like screens side by side join into one bank; pictograms and graphs only, never text.

## The pieces, by what a room is for

### Sleeping (bedroom, quarters, barracks, cell block)

| Piece | Cells | Real size (m) | Against a 1.8 m body | Styles |
|---|---|---|---|---|
| Bed | 1×1×2 | 0.9 × 0.5 × 2.0 (mattress top 0.45 to 0.5) | Lies at full length with 0.1 to spare. Use side: one long side | home, field cot, floor mattress (top 0.2), wall-hung, capsule berth (lidded), salvage, scrap pallet |
| Bed, stacked (bunk) | 1×2×2 or 1×3×2 | upper mattress tops 1.45 and 2.45 | ≥ 0.8 m clear above every mattress to sit up. Two high under 3 m ceilings, three high under 4 m ones. A ladder or end steps comes with the stack | the bed's style |
| Double bed | 2×1×2 | 1.5 × 0.5 × 2.0 | Two bodies side by side. Use sides: both long sides | home, high-tech, salvage, scrap |

### Eating (kitchen, galley, dining, canteen, bar)

| Piece | Cells | Real size (m) | Against a 1.8 m body | Styles |
|---|---|---|---|---|
| Table | sizes 1×1×1 up to 3×1×3, picked like a door's size (owner, 12 Dec) | top 0.75 high. Low style 0.45, standing style 1.05 | Knees fit under (0.65 m clear); a seated body reaches the middle of a 1 m top | dining, canteen, bolted steel, café (round top on the 1×1×1), low, standing, desk (drawers at one end), map (lit top), drum, door on trestles |
| Counter unit | sizes 1×1×1 up to 2×1×3, picked like a door's size (owner, 12 Dec); set end to end into runs, which turn corners flush | 0.6 deep, top 0.9. Bar style 1.1 with a foot rail | Works standing at wrist height. Use side: front | kitchen, serving, bar, galley, lab, workbench, reception |
| Sink unit | 1×1×1, in a run or alone | bowl in a counter top 0.9 | as counter | the counter's styles |
| Hob unit | 1×1×1, in a run or alone | hob at 0.9, oven under | as counter | the counter's styles, plus a fire-pit hearth (low tech) |

The refrigeration device (1×2×1) and the galley replicator (T2, 1×2×1; owner, 12 Dec: "Counter friendly replications are good") stand in a counter run at the same depth, rising above its top.

### Washing (bathroom, washroom, ship's head)

| Piece | Cells | Real size (m) | Against a 1.8 m body | Styles |
|---|---|---|---|---|
| Toilet | 1×1×1 | 0.4 × 0.75 × 0.7, seat 0.4 | Sits facing out with feet flat. Use cell in front | ceramic, wall-hung steel, squat, long-drop, high-tech |
| Basin | 1×1×1, wall, joins into a trough | 0.55 wide, rim 0.85 | Washes standing. Use cell in front | ceramic, steel trough, high-tech, salvage bowl |
| Shower | 2×3×2 (owner, 12 Dec), set side by side into a row | stall 2 × 2 m, head 2.1 | Stands and turns under it, room to wash. Stood in, like the cryopod. Used, it runs for a moment and cleanses radiation at once (owner, 24 Dec) | cubicle (glass door), ship stall, open row (no sides), drum and rose (low tech) |
| Bath | 1×1×2 | 0.75 × 0.55 × 1.7 | Lies back, knees up | tub, sunk, steel |

Stalls and cubicles are built from shape-list.md's thin parts and a 1×2×1 door, never as a piece.

### Storing (any room; locker rooms, armouries, stores)

| Piece | Cells | Real size (m) | Against a 1.8 m body | Styles |
|---|---|---|---|---|
| Locker | 1×2×1, joins in rows | 0.9 × 1.9 × 0.55 | Hangs a suit at full length. Use cell in front for the door. A working device, not flavour (owner, 15 Dec): the bunker's locker made a block, its own contents, open to everyone when a player places it (owner, 25 Dec; the start bunker's stay each their sleeper's), outside the shared storage (F8) | crew, steel, gun rack, suit rack (open), wardrobe, cargo-pod drawers, scrap |
| Cabinet | 1×1×1, joins | 0.55 to 0.9 high, 0.5 deep. Wall style hung at 1.45 | Reached without stooping | nightstand, drawers, filing, sideboard, wall cupboard, medicine |
| Chest | 1×1×1 | 0.8 × 0.45 × 0.45 | Opens kneeling, sits at a bed's foot | footlocker, trunk, ammo box, scrap box |
| Shelf | 1×2×1, joins, back to back | 0.9 × 1.9 × 0.4 | Top shelf within reach (1.8) | books, pantry, back bar, junk, lattice |

A wall shelf is a thin plate laid flat (shape-list.md, default 1), not a piece.

### Sitting (T7.34: one block each, many styles)

| Piece | Cells | Real size (m) | Against a 1.8 m body | Styles |
|---|---|---|---|---|
| Seat | 1×1×1 | seat 0.45. Stool 0.65, bar stool 0.75 | Thighs level, feet flat (a bar stool on a rail) | dining, canteen, swivel, stool, bar stool, armchair, harness seat (ships), airline seat, scrap throne |
| Bench | 1×1×1, joins | seat 0.45, 0.5 deep | One body a cell | bench, pew, waiting row, sofa (arms at the run's ends), stone |

The command chair (1×2×3) stays the one working seat.

### Working (office, control room, workshop, lab)

| Piece | Cells | Real size (m) | Against a 1.8 m body | Styles |
|---|---|---|---|---|
| Console | 1×1×1, joins | sloped panel at 1.0, or a wall screen at 1.2 to 1.6 | Worked standing, or seated at a desk-style table | helm, control panel, screen bank, lab |

Desks, workbenches and map tables are table and counter styles.

### Medical (clinic, ward, sick bay)

| Piece | Cells | Real size (m) | Against a 1.8 m body | Styles |
|---|---|---|---|---|
| Bed, medical styles | 1×1×2 | top 0.6 to 0.9 | as bed | ward (rails), gurney (wheels), operating table (pedestal), examination couch |
| Medical stand (console) | 1×2×1 (owner, 12 Dec: "Medical console is 1x2x1") | 0.6 base, 1.5 to 2.0 tall | Stands at the bed's head | drip stand, vitals monitor |

The healing booth (1×3×1) is the working piece. The medicine cabinet is a cabinet style.

### Any room

| Piece | Cells | Real size (m) | Styles |
|---|---|---|---|
| Curtain | 1×2×1, joins along its rail | rail at 2.1, dropped from the ceiling; hangs to 0.1 off the floor; drawn by hand | ward, shower, cloth door, hide |
| Rug | no cell: lies on a floor face, a cell's square at a time, joins, walk-over | 0.02 thick | woven, mat, hide |
| Planter | 1×1×1 | pot 0.5, plants to 1.5 | purely for looks, with plant decos of many kinds sticking out of it (owner, 12 Dec); pot, trough, hydro |
| Bin | 1×1×1 | 0.5 high | bin, barrel |

Lamps are the light device's styles at its 1×1×1 (ceiling panel, strip, pendant, bulkhead, oil lamp). Standing lamps stay place props (default).

## What each room needs

The least that makes a room read as its purpose. Generators add from the room's group up to P7's density (place-patterns.md 1.6).

| Room | Must have |
|---|---|
| Quarters, bedroom | a bed per occupant; a locker or chest per bed |
| Washroom, head | a toilet and a basin. A shower, for a ship's or station's crew |
| Galley, kitchen | a counter run with a sink and a hob or replicator; refrigeration |
| Mess, dining | tables sized for the occupants, at most one seat per metre of table edge; a seat or bench place for each occupant |
| Sick bay, clinic | a medical bed; a medicine cabinet; a healing booth where the maker has one |
| Locker room | lockers along a wall; a bench |

## Styles: whose look

A style is its maker's own form, never today's piece recoloured (owner, 16 Nov, "Styles change the form"). The looks come from DESIGN.md 5's faction table. Each style carries its maker or tech era in data, and whatever furnishes a place (stock blueprints, generated ships, POI dressing) picks only styles matching the place's maker; players can build every style. So the coil hob over a front oven is the mid-tech (modern era) style only; high-tech makers' galleys use their own hob or the galley replicator (owner, 13 Dec: "We wouldn't see ovens like that in high tech btw, it would only appear in modern era places.").

| Maker | Living pieces | Form |
|---|---|---|
| Old civilisation, low tech | all | timber, cloth, ceramic, iron |
| Old civilisation, mid tech | all | steel tube, laminate, ceramic, plastic. Bolted steel where it was institutional: prisons, barracks, wards |
| Old civilisation, high tech | all | moulded and built in, lit edges, capsule berths |
| Freeholders | all | old pieces patched and lashed: mismatched legs, a door on trestles, a drum shower |
| Meridian Combine | all | clean, heavy blocks; corporate primaries |
| Ledger Exchange | all | rounded, built from cargo pods, colour-coded drawers |
| Carrion Reavers | all | scrap-welded, drums and pallets, trophies, rust |
| Vharn Dominion | all | segmented plates, sweeping asymmetric curves, dark carapace, glowing marks (a human-shaped body, so the same cells) |
| Kessari Clans | storing and working only (default) | lattice frames, bare metal, status lights. Machines don't sleep, eat or wash |
| Precursors | none (default) | their places keep their own props |
| Husks | none | they foul whatever they took. A "fouled" state of worm flesh joins knocked, broken, burnt and overgrown (default) |

**Culture** (DESIGN.md 1, "Culture"): a world's culture picks within its maker's forms. It sets the seat-and-table height pair (low tables and floor seats in some cultures), beds on legs or on the floor, materials, colours and ornament. It never adds a piece or a cell.

**Players** get every style with the piece, as with shapes (default).

## The catalogue (deco.json, 246 pieces)

Every piece goes from 0.5 m footprints to the 1 m cells above.

| Today | Becomes |
|---|---|
| single-bed, home-bed, army-cot, floor-mattress, pallet-bunk, cryo-bed | bed or double bed, as styles: home, field cot, floor mattress, scrap pallet, capsule berth |
| bunk-bed, prison-bunk | **replaced**: stacked beds; the cell bunk becomes the wall-hung style |
| hospital-bed, gurney, operating-table | medical bed styles |
| dining-table, canteen-table, cafe-table, coffee-table, cocktail-table, steel-table, drum-table, office-desk, guard-desk, map-table, nav-table | table styles, in the table's sizes |
| kitchen-unit, serving-counter, bar-counter, galley-unit, lab-bench, workbench, checkin-desk | counter styles, in the counter's sizes |
| kitchen-sink, cooker | sink unit, hob unit |
| wc, cell-toilet | toilet styles |
| washbasin | basin (today 2 m tall: it becomes 1×1×1) |
| bathtub | bath |
| ship-locker, gun-locker, wardrobe, suit-rack, weapon-rack | locker styles |
| nightstand, sideboard, filing-cabinet, med-cabinet | cabinet styles |
| footlocker, ammo-crate | chest styles (ammo crate stays a military prop too) |
| bookshelf, back-bar, junk-shelf | shelf styles |
| office-chair, canteen-chair, dining-chair, lab-stool, bar-stool, armchair, crash-couch, airline-seats, scrap-throne | seat styles (T7.34) |
| canteen-bench, pew, park-bench, seat-row, stone-bench, sofa | bench styles; a sofa is a joined upholstered run |
| ship-console, control-panel, control-desk, cctv-bank, cryo-console, media-screen | console styles |
| iv-stand, vitals-monitor | medical stand styles |
| privacy-curtain | curtain |
| floor-rug, potted-plant, waste-bin, park-bin | rug, planter, bin |
| ceiling-light, strip-light, pendant-lamp, hanging-lamp, bulkhead-lamp, surgical-lamp | **replaced**: light device styles |
| sample-fridge | **replaced**: the refrigeration device |
| office-partition, cell-bars | **replaced**: shape-list.md's thin parts and frames |
| everything else (vehicles, rail, aviation, farm, industrial machines, theme park, alien, Precursor, vending, signs) | kept as place props, outside this list. Notice and departure boards lose any text |

**Gaps:**
- **New pieces:** the shower, the chest as a piece of its own, and the medical stand.
- **New ways to combine:** stacking beds into bunks, and joining benches, lockers, shelves, basins and curtains. Tables and counters gain their size ranges. Today every piece is one fixed size.
- **New looks:** faction and culture forms. Today's sets are room themes; only Reaver, alien and Precursor have a maker's look.

## Proof (T7.40's, made concrete)

1. A greyed sheet: every piece in its first style beside a 1.8 m figure lying, sitting, standing and reaching, as the table says, for the owner first.
2. In a built cabin, each piece is placed, used from its use cell and walked round. A three-high stack under 4 m and a two-high under 3 m keep 0.8 m above every mattress. A three-high stack is refused under 3 m.
3. Sizes and runs: every table and counter size from 1×1×1 up stands on its own legs or plinth; counters set end to end meet flush and turn a corner flush; the T2 replicator and refrigeration stand flush in a counter run; a bench run of four has arms only at its ends.
4. A restyle in place keeps every cell, and no style overlaps a neighbour or a wall (T1.7).
5. A generated ship's quarters, washroom and galley meet "What each room needs", in two makers' styles, on fresh seeds.
6. No piece shows text.
