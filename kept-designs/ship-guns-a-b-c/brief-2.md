# The fixed guns again: mounted any way round (29 Dec)

**The owner, on the page:** "With the fixed Minigun every design shown here assumes to will be mounted on one long side, which is a bad assumption since the played could potentially mount it any which way".
They have not picked yet. The turrets' three shapes stand as drawn: don't touch them.

**The ruling** (decisions.md, "A fixed gun may be mounted any way round"; the row is T7.34's "The ship guns' and turrets' base shapes look boxy"; read both whole): a fixed gun joins the hull by any of its four long
sides or its back, never its muzzle, and looks right each way. Its body has no top or bottom of its own. What holds it is drawn where it meets the hull. Guns already in blueprints and craft stay joined.
The gun being on a rail under its belly was never the owner's idea; the spec still says it.

## 1. The way it's held (work this out first; no game code)
Two ways to weigh:
- **Feet that follow the hull:** the body stands clear of every side; a foot (or saddle) is drawn on a side only where hull is there to hold it, at the back too. In a slot, one on each side that has hull. The mesher
  already knows a part that goes when its side is covered (Part.Mount, ChunkMesher.cs :875 on main); this is its opposite, a part that comes when something is there to join.
- **A body that needs none:** the same collars all round, reaching all four sides. Simplest in code, but four flats at the box's edge bring the square outline back, which is the complaint.
I lean to the first. Say which, why, and how big it is (files, new part state, cost in corners when the hull touches four sides and the back). Hull may touch only one of its four cells, or only the muzzle's cell: say what then.
Look also at: what the feet do on a slope or a half block; what is drawn in the hand and in the bag, where there is no hull; the build preview; a hull block taken away or shot off later (the foot must go with it).

**What seals:** today the rail's underside seals, alone. With feet the gun covers no face whole, so the plain answer is that a fixed gun seals nothing, and a room needs plating behind it, as the spec already asks of a gun
built into a hull. **Measure what that would open:** every stock blueprint, small craft and ready-made base (and G:\GalHack-wt\frigate's frigate-wide.gbp, read only), sealed rooms with the guns as today against guns that seal
nothing. A plain .NET count is enough, no engine. List any room that would leak.
**Joining:** the same list, that every gun in them stays joined when any long side or the back may join.
**Say which blocks the rule reaches:** gatling, cannon, rocket launcher, laser, salvage laser; then look at whether the drill and the mining lasers assume an underside too. Only report those; they aren't in this job.

## 2. The shapes, changed as much as they need
- A, B and C keep their ideas (the smooth pod; the bare gun with its rounds in a round drum; the sloped prow), on a body that reads the same from all four sides. B's drum on rails may not survive: a drum on the gun's own
  axis is one way. A light band or hatch that sat on "the top" goes round, or on every side, without turning into clutter.
- Turned a quarter about its axis the outline should hardly change. Print that: the biggest difference between the four turned outlines, per option.
- Still not a box: the flat black outline test, as before. Still inside 1 x 1 x 4. Six open bores. 5,000 corners at most with its feet. 64 parts at most in the game: plan for it now.
- Say in a line for each how the cannon and the rocket launcher follow.

## 3. The page (F:\Galhack test\ship-guns\page-fixed.jpg, 1400 px wide, under 8,000 tall, read on a phone)
- The first line says how it works in play: put it on any side or on its back; it fires the same.
- Each of A, B and C: on a floor, on a wall, on a ceiling, by its back, and in a slot with hull on more than one side. Real hull round it in the picture, so one sees what holds it. Same light and camera for all three.
- Then the black outlines (front, side) beside today's, and one row at 15 m.
- Two lines of plain words an option, and your pick with its reason in a line.
- Every caption checked against its picture, each picture looked at, before it comes to me.

## Report
SendMessage to "main", under 300 words: the way of holding and its size, what seals and what would leak, the page's path, your pick, what isn't shown. Everything in brief.md about how you work still holds. Nothing in the game's code changes yet.

## Added 29 Dec, from PLANNING (this wins over section 1 where they differ)
- **Feet that follow the hull: go on with it.** A foot goes when the hull behind it is shot away or picked up, and comes when hull is built against the gun, without a slow edit on a big craft. Say what an edit beside
  a gun redraws today and what it would redraw then (the frigate is the big craft to count on), read from the code, with a count of chunks.
- **Sealing isn't settled as "seals nothing".** The 12 Dec ruling (decisions.md, "Which components seal is shown") has every weapon seal its mount face, so dropping that is the owner's to decide. Count BOTH ways, over
  the same list of craft and bases:
  a) a fixed gun seals nothing;
  b) a side seals where a foot stands on it.
  For b say what it costs: how the seal is known (today it's fixed per block type; here it would follow the neighbour), what is worked out again when the hull beside a gun changes, and whether air or the airtight view reads
  the seal anywhere it couldn't follow. Look hard at the circle: the foot is there because hull is there, and where hull fills the cell the hull itself seals, so does the gun's own seal ever change a room? Give an example cell by cell
  where it does, or say there is none.
- **Would a foot look as if it seals?** To seal, it should cover the cell's whole face. Say it plainly if a foot of that size brings the box back, or if a small one doesn't look like a seal.
- Turrets keep sealing their mount face either way.

## The owner's answer on sealing (29 Dec, word for word): "Yea, but we should keep a sealed alt"
**PLANNING's reading:** fixed guns on feet seal nothing, and every fixed gun also has a sealed version: the same gun with a full plate where it's mounted, sealing that side as today's do, turned any way round like the other.
Turrets still seal their mount face.
**PLANNING's calls, the owner's to change:** picked where a part's styles are, not a separate item; same hit points, cost and damage; the preview and the airtight view show which one seals; guns in a player's saved
blueprints load as the sealed one, so nothing of theirs starts to leak; the game's own craft take the one on feet. The plate mustn't bring the box back: it's a base, not a housing.

**Read by me on main:** a style's row can already carry its own look, seal ("airtight") and joining sides ("attach"): Catalogue.Restyle, ~:930 to 975. So sealing can hang on a style. Two things to work out (on paper; no game code yet):
1. **The back.** Turning the gun about its axis puts one plate on any of the four long sides. By its back it needs the plate at the back, 1 x 1. Either a second sealed style (a plate along the side; a plate at the back), or one
   plate bent round both. I lean to the second style, since the bent one shows a square end with no hull behind it. The salvage laser already has three looks, so count what its picker would hold, and say if there's a tidier way.
2. **Old saves.** Today's guns are stored as style "a", which is also the default. They must load sealed while a newly placed gun stands on feet by default. Say how, by the root, for saved games and craft standing in
   the world as well as for blueprints.

**On the page:** the sealed version once for each of A, B and C, from an angle where the plate can be seen (and the back plate once, if it's its own style). Say in a line what it does in play: "Sealed: plugs the hole it stands on."

**PLANNING, on those two points (29 Dec), to keep it small:**
- **Old saves:** no world is written to disk yet, so there are no saved games or standing craft to carry over, only the blueprints a player has saved. Check that's still so on main (read it), then handle those and no more. If the
  simplest way is that the plain default stays the sealed gun in the file and a new gun is written with its feet, take that. Generated craft and the game's own files take the feet.
- **The back plate:** a second sealed style is fine if the list shows it plainly, such as "Sealed" and "Sealed, back". One Sealed entry whose plate follows the side turned to the hull is better still, but build no new machinery for it.

## Settled by PLANNING on the page (29 Dec), for the build after the owner's pick
- **Joining:** the four-tenths rule is for guns on feet. The sealed gun joins as today's gun does (its plate side, part-covered faces included). Old blueprints load as sealed, so no gun in a player's own build comes loose over a sliver.
- **The foot beside a slope** is trimmed to the slope.
- **The salvage laser** lists five: its three looks on feet, and the first look's "Sealed" and "Sealed, back".
- **Corners:** never over 5,000 in the game, feet and detail included. B's draft is 4,908 before any of that, so say first where it loses some.
- **Next after the pick:** the rocket turret and the cannon drawn in the picked shape, to PLANNING, before any game code. They take whichever slot frees first.
