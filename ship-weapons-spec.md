# Ship guns and turrets: forms, sizes and mounts (T7.43 step 1)

Draft by the procgen designer, 12 Dec, for the owner's review. The greyed sheet is [weapons-sheet.png](weapons-sheet.png) ([weapons-sheet.html](weapons-sheet.html); generator in weapons-sheet-src/).

**What it follows**
- Owner, 12 Dec: "Ah! we'll need to figure out turrets for and guns for ships too"; "Weapons, no. They're shaped per weapon. They aren't like the other components."
- DESIGN.md 15's roster and mounts (placed, fixed gun, turret, heavy turret); fixed guns first, turrets later; power from capacitors, ammo from core storage by calibre.
- Sizes from Empyrion by the halfway rule (decisions.md 106: one Empyrion block counts as one 1 m block), reference only, from the local BlocksConfig.ecf; mass, draw and damage follow Empyrion closely in step 2 (owner, 9 Nov).
- T7.34's block rules: inside the box, inlaid face detail, hollows never seal, nothing floats in a hollow, displays and bays on the front only (weapons carry none), seal data per block.

## Fixed guns

Fired by the pilot, along the vessel's heading. Each is a closed receiver at the back and its barrel or emitter forward, all inside a 1×1 section.

| Weapon | Size | Form | Empyrion reference |
| --- | --- | --- | --- |
| Gatling | 1×1×4 | receiver 2 blocks (inlaid feed hatch), six-barrel cluster and muzzle ring 2 blocks | SV gatling 1×4×1, 365 kg |
| Cannon | 1×1×6 | receiver 3 blocks with inlaid coil rings, single barrel, support collar, muzzle brake | SV rail gun 1×6×1, 1,896 kg |
| Rocket launcher | 1×1×3 | box launcher, 2×2 tubes open at the front face, rear vents | SV rocket launcher 1×3×1, 521 kg |
| Laser | 1×1×4 | housing 2.2 blocks, stepped emitter with ribs, lens at the end face | SV pulse laser 1×4×1, 1,645 kg |
| Salvage laser | 1×1×4 | housing 2 blocks, twin prongs with the beam between, in three styles: blades (default), rails, jaws (owner, 28 Dec) | Empyrion's multi-tool, as a fixed gun |

- "Cannon" is drawn as the railgun (DESIGN 15 names "cannon" in the roster and "railguns" in the starting set); the laser comes from that starting set.
- The **mining laser** is not redrawn: it is the drill's T2 (2×2×4) and T3 (3×3×5) in device-sizes-table.md (owner, 12 Dec).

## Turrets and heavy turrets

A mount plate filling the footprint, a turning ring, a head, and barrels or launchers. Fired by turret AI or a gunner.

| Weapon | Mount | Footprint | Barrel reach from pivot (A / B) | Empyrion reference |
| --- | --- | --- | --- | --- |
| Minigun turret | turret | 3×3 | 1.45 / 2.3 m | Minigun turret 3×1×3 |
| Flak turret | turret | 3×3 | 1.45 / 2.6 m | Flak turret 3×1×3 |
| Point defence | turret | 2×2 | 0.95 / 1.4 m | none (a compact radar-dome gatling) |
| Rocket turret | turret | 3×3 | 1.1 m either way | Rocket turret 3×1×3 |
| Mining and salvage turret | turret | 3×3 | 1.45 / 1.9 m | Drill and multi turrets 3×1×3 |
| Plasma | heavy turret | 4×4 | 1.95 / 3.6 m | Plasma turret 3×1×3 (heavy in DESIGN, so a size up) |
| Artillery | heavy turret | 5×5 | 2.45 / 5.5 m | Artillery turret 5×2×5 |

## The owner's choice: a turning turret against the inside-the-box rule (settled: A)

**Settled 12 Dec: A, everything inside the box** (decisions.md "Turrets: everything inside the box"; the owner first said C to Planning, then confirmed A in the designer's session). B and C below are the options as drawn, kept for the record; nothing rises, retracts or swings past the box. Projectile weapons have a true open bore at the muzzle, beams none (decisions.md "Guns have bores, lasers don't", 13 Dec).

A turret's barrels sweep a dome round the pivot. The rule says nothing goes outside a block's box. Drawn for each turret:

- **A, all inside the box:** the box is the sweep's bounding box. Turrets are 3×3×3 (heavies 4×4×4 and 5×5×5), barrels reach at most half the footprint, and the space round the head is part of the block, so nothing can be built into it. Short barrels and tall boxes.
- **B, barrels sweep past the box:** the block is the plate, ring and head (3×3×2; heavies 4×4×2 and 5×5×3), and the barrels swing out over the neighbouring cells (artillery 3 m past its footprint). The sweep ring shows in the build preview, and blocks inside it cut the arc. Proper long barrels, but it breaks the rule the owner set.
- **C, retracts into its box** (Empyrion's answer, written only): stowed like A, it rises and swings long barrels like B when firing, and deploys only while its sweep is clear.

Fixed guns don't raise this: they're straight and fit inside their boxes.

## Faces, seals and arcs

- **Mount face, the only face that seals:** a turret's base-plate underside, and a sealed fixed gun's plate. **A fixed gun mounts any way round** (owner, 29 Dec), by any long side or its back, never its muzzle: on small feet, drawn wherever hull is there to hold it, it seals nothing; its sealed form has a full plate on the side it is mounted by, or at its back, and seals that (T7.34's "The ship guns' and turrets' base shapes look boxy"). A turret or a sealed fixed gun can stand on a hull opening and close it; a fixed gun on feet needs plating between it and any room.
- **Front:** the muzzle end, or the turret's zero bearing. No display or bay on any weapon.
- **Arcs:** a turret never tracks or fires into its own structure. Its clear arc is worked out from the pivot against the structure's blocks and shaded in the build preview. A fixed gun's line of fire ahead is checked clear of its own blocks when placed.

## Tile table

Three pages, FIXED GUNS, TURRETS and HEAVY TURRETS. One tile per weapon (no tiers); its first style is the drawn look, and maker styles (F13) are added later as data rows.

## Step 2, once approved (slice 2d)

The approved forms in the data; today's turret, gatling and rocket pod (1×1×1 each) mapped once through `was`; mass, draw, rate and damage from Empyrion's figures by role; the data checks (inside the box or the approved sweep, mount face the only seal, and none for a fixed gun on feet, arcs) extended to weapons.
