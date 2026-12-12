# Shape list (draft for T7.38, step 1)

*Draft, 11 Dec 2026, for the owner's approval. It changes no data. Choices marked "Planning's default" were set by Planning (11 Dec); the owner answered its one question on 12 Dec.*

T7.38's first step: the families of shapes the base block can take, with what each member is for. DESIGN.md 12 asks for "slopes, corners, wedges, rounds, cylinders, connectors, stairs and thin plates (100+ shapes)". Today `prototypes/building/data/shapes.json` has 8 shapes. This list has **100 shapes in 10 families** (101 listed, `notched` dropped at the build); the 8 we have today are kept under their current ids.

## The rules this follows

- **One base block, many shapes** (owner, 12 Nov). A shape keeps its plating's armour and resistances. Hit points and mass scale with its volume (DESIGN.md 12).
- **Plate cost by volume.** A full cube takes 4 plates (`iron-plated` in blocks.json). A shape takes 4 × its volume, rounded to the nearest whole plate, with at least 1. The stairs come out at 3, the same as their bill today. Every shape also takes the base block's 1 polymer.
- **A way up** (DESIGN.md 12). A half-block step (0.5 m) or a slope of 45° or less can be walked. "Yes" in the tables means the shape is a normal way up; "yes, a step" means a 0.5 m rise.
- **Floors are never thin blocks** (owner, 11 and 12 Nov). The thin parts family is for walls, linings, fins, frames, and flat as roof skins, shelves and awnings (Planning's default 1). A walkable floor is always the solid block's face, with a finish on it.
- **Nothing passes through shapes** (owner, 9 Nov; DESIGN.md 4, "Personal space"). Collision is the shape itself. Each shape is a list of convex parts (proto/blocks aa67743d; it was one convex hull). Shapes that aren't convex (stairs, valleys, notched blocks, elbows, tees, frames, rails) need several convex parts, as the stairs component already has (`collide: parts`).
- **Rotation and mirroring make the rest.** The picker rotates on every axis and mirrors (DESIGN.md 12, "Placing and shaping"), so a shape that is another one turned or mirrored is not listed twice. Left and right versions are one entry.
- **Stairs** were the `stairs` component, now the `stairs` shape (proto/blocks aa67743d; the old block maps once through `was`), moved into the picker with its riser and tread kept and its old id mapped across (owner, 11 Dec: "There's a stairs block we can build, it just isn't in the shapes list"). They aren't redrawn. one-metre-grid.md's "Stairs: built from blocks, no stairs shape" is out of date.
- **Reference: Empyrion's shape menu** (`BlockShapesWindow.ecf`, read only, nothing copied). It has 249 shapes in tabs for cubes and ramps (65), rounds and pipes (67), corners and connectors (64), thin walls (37), corridor pieces (22) and organic walls. Our families cover the same needs with our own names and geometry. Corridor pieces and organic walls are left out (Planning's defaults 4 and 5).

**Units:** a cell is 1 m. Volume is a share of a full cube, worked out from each shape's geometry. Pitches are rise:run.

## Families

### Blocks and fractions (8)

| Shape | id | Purpose | A way up | Volume | Plates |
|---|---|---|---|---|---|
| Cube | `cube` | the full block; walls, floors (painted), solid hull | no | 1.00 | 4 |
| Half block | `half` | a 0.5 m step; low walls, kerbs, plinths | yes, a step | 0.50 | 2 |
| Half-thick wall | `half-wall` | a 0.5 m thick wall or partition | no | 0.50 | 2 |
| Quarter post | `quarter-post` | a 0.5 × 0.5 m column; posts, piers, mullions | no | 0.25 | 1 |
| Quarter kerb | `quarter-kerb` | a 0.5 × 0.5 m bar along the ground; kerbs, sills, steps edges | yes, a step | 0.25 | 1 |
| Eighth | `eighth` | a 0.5 m cube; trim and infill | yes, a step | 0.12 | 1 |
| Three-quarter wall | `three-quarter` | a cube less a quarter post; wall ends and door reveals | no | 0.75 | 3 |

### Stairs (4)

| Shape | id | Purpose | A way up | Volume | Plates |
|---|---|---|---|---|---|
| Stairs | `stairs` | two 0.5 m steps in one block, today's riser and tread (was the stairs component) | yes | 0.75 | 3 |
| Stairs, outer corner | `stairs-outer` | turns a flight round an outside corner | yes | 0.62 | 3 |
| Stairs, inner corner | `stairs-inner` | a roof and seating corner; flights turn on a landing instead (12 Dec: its quarter tread is 0.5 m against a 0.7 m body) | no | 0.88 | 4 |
| Stairs, half width | `stairs-narrow` | a 0.5 m wide flight: ladders-and-stairs gaps, service steps | yes | 0.38 | 2 |

### Slopes (15)

| Shape | id | Purpose | A way up | Volume | Plates |
|---|---|---|---|---|---|
| Slope 45° (today's `slope`) | `slope` | ramps, roofs, sloped armour | yes | 0.50 | 2 |
| Slope 1:2, low (today's `wedge`) | `slope-2-low` | the low half of a 26.6° run over two blocks | yes | 0.25 | 1 |
| Slope 1:2, high | `slope-2-high` | the high half of the same run | yes | 0.75 | 3 |
| Slope 1:3, low | `slope-3-low` | an 18.4° run over three blocks: ramps vehicles drive | yes | 0.17 | 1 |
| Slope 1:3, middle | `slope-3-mid` | the middle third | yes | 0.50 | 2 |
| Slope 1:3, high | `slope-3-high` | the top third | yes | 0.83 | 3 |
| Steep slope 2:1, lower | `steep-low` | a 63.4° face two blocks tall: noses, prows, steep armour | no | 0.75 | 3 |
| Steep slope 2:1, upper | `steep-high` | its upper block | no | 0.25 | 1 |
| Ridge | `ridge` | a 45° roof ridge, 0.5 m high | yes | 0.25 | 1 |
| Steep ridge | `ridge-steep` | a 63.4° ridge, a full block high: spines and keels | no | 0.50 | 2 |
| Slope 45°, half width | `slope-narrow` | narrow ramps and trims beside a wall | yes | 0.25 | 1 |
| Slope 1:2 low, half width | `slope-2-low-narrow` | narrow trims | yes | 0.12 | 1 |
| Slope 1:2 high, half width | `slope-2-high-narrow` | narrow trims | yes | 0.38 | 2 |
| Slope 45° to 1:2 | `slope-to-gentle` | a slope easing from 45° to 26.6° along its length | yes | 0.37 | 1 |
| Slope 45° to 2:1 | `slope-to-steep` | a slope steepening along its length: noses that sharpen | no | 0.65 | 3 |

### Slope corners (18)

| Shape | id | Purpose | A way up | Volume | Plates |
|---|---|---|---|---|---|
| Outer corner (today's `corner`) | `corner` | the tip where three slopes meet: noses, pyramid tips | no | 0.17 | 1 |
| Inner corner (today's `invcorner`) | `invcorner` | the cube less an outer corner: hull shoulders | no | 0.83 | 3 |
| Hip 45° | `hip-45` | the outside corner of a pitched roof or sloped hull at this pitch | yes | 0.34 | 1 |
| Valley 45° | `valley-45` | the inside corner of the same pitch (not a way up: too narrow a tread at the turn, 12 Dec) | no | 0.67 | 3 |
| Hip 1:2 low | `hip-1-2-low` | the outside corner of a pitched roof or sloped hull at this pitch | yes | 0.17 | 1 |
| Valley 1:2 low | `valley-1-2-low` | the inside corner of the same pitch | yes | 0.33 | 1 |
| Hip 1:2 high | `hip-1-2-high` | the outside corner of a pitched roof or sloped hull at this pitch | yes | 0.67 | 3 |
| Valley 1:2 high | `valley-1-2-high` | the inside corner of the same pitch | yes | 0.83 | 3 |
| Hip 1:3 low | `hip-1-3-low` | the outside corner of a pitched roof or sloped hull at this pitch | yes | 0.11 | 1 |
| Valley 1:3 low | `valley-1-3-low` | the inside corner of the same pitch | yes | 0.22 | 1 |
| Hip 1:3 middle | `hip-1-3-middle` | the outside corner of a pitched roof or sloped hull at this pitch | yes | 0.44 | 2 |
| Valley 1:3 middle | `valley-1-3-middle` | the inside corner of the same pitch | yes | 0.56 | 2 |
| Hip 1:3 high | `hip-1-3-high` | the outside corner of a pitched roof or sloped hull at this pitch | yes | 0.78 | 3 |
| Valley 1:3 high | `valley-1-3-high` | the inside corner of the same pitch | yes | 0.89 | 4 |
| Pyramid | `pyramid` | a block-high pyramid: caps, spire tips, finials | no | 0.33 | 1 |
| Low pyramid | `pyramid-low` | a 0.5 m pyramid at 45°: roof caps | yes | 0.17 | 1 |
| Outer corner 1:2 | `corner-2` | the slope tip at the 1:2 pitch | no | 0.08 | 1 |
| Inner corner 1:2 | `invcorner-2` | the inside of the 1:2 tip | no | 0.58 | 2 |

### Chamfers and cut corners (6)

| Shape | id | Purpose | A way up | Volume | Plates |
|---|---|---|---|---|---|
| Small edge chamfer | `chamfer-small` | a cube with one edge cut 0.25 m back: softened hull edges | no | 0.97 | 4 |
| Edge chamfer | `chamfer` | a cube with one edge cut 0.5 m back: Foss-style chunky edges | no | 0.88 | 4 |
| Double chamfer | `chamfer-double` | two opposite edges cut 0.5 m back: octagonal spines in section | no | 0.75 | 3 |
| Octagon prism | `octagon` | all four edges along one axis cut: octagonal columns and tubes | no | 0.82 | 3 |
| Cut corner | `corner-cut` | a cube with one corner clipped 0.5 m back | no | 0.98 | 4 |
| Chamfered half block | `chamfer-half` | a half block with its front edge cut: kerbs, sills | yes, a step | 0.47 | 2 |

### Rounds (12)

| Shape | id | Purpose | A way up | Volume | Plates |
|---|---|---|---|---|---|
| Round edge | `round-edge` | a quarter-round 1 m radius: rounded hull edges | no | 0.79 | 3 |
| Rounded block | `round-edge-small` | a cube with one edge rounded 0.5 m | no | 0.95 | 4 |
| Low round edge | `round-edge-low` | a half-height quarter-round: rounded sills, low bulges | no | 0.39 | 2 |
| Rounded half block | `rounded-half` | a half block with its front edge rounded | yes, a step | 0.45 | 2 |
| Cove | `cove` | the concave quarter: fillets in inside corners, smooth joins to a wall | no | 0.21 | 1 |
| Round corner | `round-corner` | a sphere octant, 1 m radius: rounded hull corners | no | 0.52 | 2 |
| Low round corner | `round-corner-low` | a half-height octant | no | 0.26 | 1 |
| Inner round corner | `round-corner-inner` | a cube less a sphere octant: concave corners | no | 0.48 | 2 |
| Round hip | `round-hip` | where two round edges meet outside | no | 0.67 | 3 |
| Round valley | `round-valley` | where two round edges meet inside | no | 0.90 | 4 |
| Half cylinder | `half-cylinder` | a half cylinder 0.5 m radius on a face: bulges, fairings | no | 0.39 | 2 |
| Dome cap | `dome` | a hemisphere 0.5 m radius: caps, sensor domes | no | 0.26 | 1 |

### Cylinders and pipes (15)

| Shape | id | Purpose | A way up | Volume | Plates |
|---|---|---|---|---|---|
| Cylinder (today's `cylinder`) | `cylinder` | tanks, columns, drums | no | 0.79 | 3 |
| Short cylinder | `cylinder-short` | a half-height cylinder: pads, caps, drum ends | yes, a step | 0.39 | 2 |
| Cylinder elbow | `cylinder-elbow` | a 90° bend of a 1 m tube | no | 0.62 | 2 |
| Cylinder tee | `cylinder-tee` | a 1 m tube with a branch | no | 0.84 | 3 |
| Cylinder cross | `cylinder-cross` | a six-way node of 1 m tubes | no | 0.94 | 4 |
| Pipe | `pipe` | a 0.5 m pipe: conduits, rails, struts | no | 0.20 | 1 |
| Pipe elbow | `pipe-elbow` | a 90° pipe bend | no | 0.15 | 1 |
| Pipe tee | `pipe-tee` | a pipe branch | no | 0.25 | 1 |
| Pipe cross | `pipe-cross` | a flat four-way pipe node | no | 0.31 | 1 |
| Pipe node | `pipe-node` | a six-way pipe node: truss joints | no | 0.41 | 2 |
| Pipe end | `pipe-end` | a pipe ending in a rounded cap | no | 0.13 | 1 |
| Pipe corner | `pipe-bend-3d` | a pipe turning to three faces (a frame corner) | no | 0.27 | 1 |
| Cone | `cone` | a block-high cone: nozzles, spires | no | 0.26 | 1 |
| Truncated cone | `cone-cut` | a cone narrowing to half: nozzles, stacks, reducers | no | 0.46 | 2 |
| Tube | `tube` | a hollow 1 m tube, 0.125 m wall: ducts, exhaust stacks, intakes | no | 0.34 | 1 |

### Connectors and transitions (7)

| Shape | id | Purpose | A way up | Volume | Plates |
|---|---|---|---|---|---|
| Square to round | `square-round` | a block that lofts from a square face to a circle: where a box hull becomes a tube | no | 0.88 | 4 |
| Cylinder to block | `cylinder-cube` | half block, half cylinder: a tube meeting a wall | no | 0.89 | 4 |
| Pipe flange | `pipe-flange` | a pipe ending in a square plate on a face | no | 0.30 | 1 |
| Slope taper | `slope-taper` | a 45° slope narrowing to nothing: ends a slope run without a step | no | 0.34 | 1 |
| Round edge to block | `round-to-block` | a round edge straightening to a square edge along its length | no | 0.97 | 4 |
| Round edge to slope | `round-to-slope` | a round edge flattening into a 45° slope along its length | no | 0.64 | 3 |
| Hip to round corner | `slope-to-round-corner` | a 45° hip blending into a round corner | no | 0.49 | 2 |

### Thin parts (never floors) (10)

| Shape | id | Purpose | A way up | Volume | Plates |
|---|---|---|---|---|---|
| Thin plate (today's `plate`) | `plate` | a 0.125 m panel: wall linings, fins, hull skins over frames | no | 0.12 | 1 |
| Wall panel | `panel` | a 0.25 m panel: partitions, bulkheads | no | 0.25 | 1 |
| Plate corner | `plate-l` | two thin plates meeting at a corner | no | 0.23 | 1 |
| Triangular plate | `plate-tri` | a thin plate cut on the diagonal: gable ends, fins | no | 0.06 | 1 |
| Rounded plate | `plate-round` | a thin plate with a rounded end: fins, vanes | no | 0.12 | 1 |
| Beam | `beam` | a 0.25 × 0.25 m beam: frames, trusses, posts | no | 0.06 | 1 |
| Beam corner | `beam-l` | two beams meeting at a corner | no | 0.11 | 1 |
| Beam tee | `beam-t` | three beams meeting | no | 0.11 | 1 |
| Beam cross | `beam-cross` | four beams meeting | no | 0.11 | 1 |
| Sloped plate | `plate-slope` | a thin plate laid at 45°: sloped skins and fins over frames | no | 0.17 | 1 |

### Frames and lattices (6)

| Shape | id | Purpose | A way up | Volume | Plates |
|---|---|---|---|---|---|
| Frame cube | `frame` | the 12 edges of a block: Kessari lattices, open structure | no | 0.16 | 1 |
| Frame face | `frame-face` | the four edges of one face: window and hatch surrounds | no | 0.05 | 1 |
| Truss bay | `truss` | a frame cube braced across its four sides: Freeholder spines, masts, gantries | no | 0.22 | 1 |
| Truss panel | `truss-panel` | one braced face: railings, girders, tower sides | no | 0.07 | 1 |
| Rail | `rail` | a waist-high rail on a post: balconies, walkway edges | no | 0.02 | 1 |
| Rail corner | `rail-corner` | a rail turning a corner | no | 0.02 | 1 |

## What the families are for

- **Pitches come in sets.** Each pitch (45°, 1:2, 1:3, steep 2:1) has its runs, hips and valleys, so a roof or a sloped hull closes at every corner with no step. 1:3 is the vehicle ramp.
- **Rounds, cylinders and pipes** give tanks, stacks, domes and drums (place-patterns.md 1.5, "Round things read round"), and rounded hulls.
- **Connectors** join one family to another without a step: square to round, round to slope, slope to nothing.
- **Frames, trusses and rails** give the open structure ship-forms.md asks for: Freeholder truss spines, Kessari lattices, gantries, masts.
- **Chamfers** give Foss-style chunky edges, so a hull isn't a box with its corners left square.

## Checks (T7.38's proof, from this list)

1. Every shape's plate cost is 4 × its volume, rounded, at least 1. Its hit points and mass are its volume times the plated cube's.
2. Every shape marked as a way up is walked up by a sleeper and routed over by an NPC.
3. Every shape collides as drawn: a body fits wherever the shape leaves room (a critter between a frame's beams) and nowhere it doesn't.
4. No shape in the list is another one rotated or mirrored.
5. The stairs shape keeps today's 0.5 m riser and 0.5 m tread, and `stairs` still loads.
6. A contact sheet of every family, placed and plated, goes to the owner.

## Planning's defaults

Planning set these (11 Dec); they aren't put to the owner.

1. **Thin plates laid flat:** allowed as roof skins, shelves and awnings. A walkable floor is always the solid block's face, and generators never lay a floor with plates.
2. **Windows:** the window block takes every shape. Its plating makes it glass, so sloped and round canopies come with no extra parts.
3. **Shapes on devices:** shapes are for the base and window blocks only; devices keep their own forms. Landing gear, seats and living fittings come in styles picked the same way (owner, 12 Dec), but a style is the piece's own form, not a shape from this list.
4. **Corridor pieces:** none. Corridors are built from these families ("Nothing bespoke").
5. **Organic surfaces:** none for now.
6. **Pitches:** 45°, 1:2 (26.6°), 1:3 (18.4°) and steep 2:1 (63.4°).
7. **Pipes:** the one 0.5 m pipe, plus the 1 m cylinder family.

## Settled by the owner

1. **POI blocks** (owner, 12 Dec): "The current generated places can keep their own separate block set for now. We'll explore updating them to the new player shapes as a final task." The POI generator keeps its own `BlockType.Stair` and shapes (Gen/Blocks.cs). Moving generated places onto this list is a last task, after the list is in.

**Changes at the build (12 Dec, proto/blocks aa67743d):** `notched` is dropped, a true duplicate of stairs-inner turned upside down, so the set is 100 shapes (Planning's call). Measured from the built parts: slope-to-gentle costs 2 plates, not 1; faceted rounds are 0.02 to 0.04 smaller than listed; beam-l is 0.06 and beam-t 0.09 (listed 0.11); truss is 0.27 (listed 0.22). The data is the record.
