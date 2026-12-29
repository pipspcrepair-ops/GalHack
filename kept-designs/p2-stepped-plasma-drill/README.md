# P2, the stepped plasma drill: kept for a later, higher tech hand drill

The owner, 29 Dec 2026: "I'd save the p2 hand drill for a later, higher tech drill." Keep the whole design. Don't delete this folder, and use the design on nothing else.
Row: T7.34 in root-fix-tasks.md (parked).

- The design: a thick stepped cone held in a fork, plasma glowing in its grooves; the cone turns. 2,238 triangles, 2.5% of the holder's view.
- The model is code: mini/DrillDrawings.cs, `Draw("step", near, spin)`, with the drawing files it needs (GunMesher, GunFinish, GunHands, GunHolds, ToolDrawings) as they were on 29 Dec.
- To draw it again: mini/ is a small Godot project of its own (go.sh). It isn't built here; built last in F:\Galhack test\sleeper-tool\mini.
- Pictures: pictures/. The page it was chosen from: pictures/drills.jpg.
- **This copy, in docs,** leaves out the two big page pictures (drills.jpg, drills-2-plasma.jpg) and hasn't been built. go.sh works in F:\Galhack test\sleeper-tool\mini and calls sheet.py, which isn't here: point it at this mini/ and drop that line. notes.md is the family's make flow, not a guide to drawing. The whole folder: F:\Galhack test\kept\p2-stepped-plasma-drill.
