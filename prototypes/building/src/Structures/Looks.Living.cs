using System;
using System.Collections.Generic;
using System.Numerics;

namespace GalHack.Structures;

/// <summary>
/// The living fittings' first styles (T7.40; the greyed sheet the owner approved, docs-staging weapons-sheet-src/living_sheet.py,
/// followed closely): each drawn at its real size inside its cells, x across the front, y up, z out of the front, the sheet's front
/// (+z) on the type's. A wall piece stands against the back of its cells (the sheet's put(wall=True): its drawing moved back
/// until its back touches z = 0). A piece that joins like neighbours (<see cref="Joins"/>) draws the form it is in: a run's
/// sides only at its ends, a bed's level in a stack, a counter's or desk's corner unit. No text: screens show pictograms and graphs.
/// </summary>
public static partial class Looks
{
    // The sheet's greys: the first style is the form alone.
    const uint TOP = 0xd3d7dc, FRAME = 0x7e848d, DARK = 0x585e67, SOFT = 0xc3c8ce, SOIL = 0x6a645c, BODY = ST;

    static readonly Dictionary<string, Look> Living = new()
    {
        ["bed-a"] = Own(Bed), ["double-bed-a"] = Own(DoubleBed), ["table-a"] = Own(Table), ["desk-a"] = Own(Desk),
        ["counter-a"] = Own(Counter), ["sink-a"] = Own((s, W, H, D) => Wall(s, 0.4f, () => CounterUnit(s, W, 1, sink: true))),
        ["hob-a"] = Own((s, W, H, D) => Wall(s, 0.4f, () => CounterUnit(s, W, 1, hob: true))),
        ["toilet-a"] = Own(Toilet), ["basin-a"] = Own(Basin), ["shower-a"] = Own(Shower), ["bath-a"] = Own(Bath),
        ["locker-a"] = Own(Locker), ["cabinet-a"] = Own(Cabinet), ["chest-a"] = Own(Chest), ["shelf-a"] = Own(Shelf),
        ["seat-a"] = Own(Seat), ["bench-a"] = Own(Bench), ["console-a"] = Own(Console), ["screen-a"] = Own(Screen),
        ["medical-bed-a"] = Own(MedBed), ["medical-stand-a"] = Own(MedStand), ["curtain-a"] = Own(Curtain),
        ["rug-a"] = Own(Rug), ["planter-a"] = Own(Planter), ["bin-a"] = Own(Bin), ["holo-table-a"] = Own(HoloPedestal),
        ["replicator-a"] = Own(Replicator), ["refrigeration-a"] = Own(Refrigeration), ["fridge-a"] = Own(Fridge),
    };

    /// <summary>A run's form (<see cref="Joins"/>): a like neighbour at the sheet's -x, at its +x.</summary>
    static (bool Minus, bool Plus) Run(Sheet s) => ((s.Form & 1) != 0, (s.Form & 2) != 0);

    /// <summary>A wall piece: drawn by <paramref name="draw"/> as the sheet draws it, moved back by <paramref name="dz"/> so its back is the cells' back.</summary>
    static void Wall(Sheet s, float dz, Action draw)
    {
        s.Frame(z: -dz);
        draw();
        s.Frame();
    }

    // ==================================================================== SLEEPING
    static void BedLevel(Sheet s, float mt, float x0 = 0.05f, float x1 = 0.95f)
    {
        s.Box(x0, mt - 0.14f, 0.05f, x1, mt - 0.08f, 1.95f, FRAME);
        s.Box(x0 + 0.02f, mt - 0.08f, 0.05f, x1 - 0.02f, mt, 1.95f, SOFT);
    }

    static void Posts(Sheet s, float top, float x0 = 0.05f, float x1 = 0.95f)
    {
        foreach (float x in new[] { x0, x1 - 0.05f })
            foreach (float z in new[] { 0f, 1.95f }) s.Box(x, 0, z, x + 0.05f, top, z + 0.05f, FRAME);
    }

    /// <summary>The bed's mattress tops in a stack (owner, 13 Dec: 0.45, 1.6 and 2.75, 1.0 m clear above each).</summary>
    static readonly float[] Tops = { 0.45f, 1.6f, 2.75f };

    /// <summary>
    /// A bed, or one level of a stack (<see cref="Joins"/>: form 0 alone, then 1 the bottom, 2 a middle level, 3 the top of two,
    /// 4 the top of three): the sheet's bunk cut cell by cell, each level's posts, frame and mattress, the guard rail on the top
    /// one, and the ladder up the foot end (owner, 13 Dec: "move the bunk ladder to the foot of the bed"): rungs across the end
    /// face, post to post, the foot posts its rails, so the top level stays open to climb onto over its foot.
    /// </summary>
    static void Bed(Sheet s, float W, float H, float D)
    {
        if (s.Form == 0) { Posts(s, 0.5f); BedLevel(s, 0.5f); return; }
        int level = s.Form switch { 1 => 0, 2 or 3 => 1, _ => 2 };
        bool top = s.Form >= 3;
        float mt = Tops[level] - level, ptop = top ? mt + 0.15f : 1f;
        Posts(s, ptop);
        BedLevel(s, mt);
        if (top) s.Box(0.05f, mt + 0.05f, 0.05f, 0.09f, mt + 0.12f, 1.95f, FRAME); // guard rail, post to post
        for (float y = 0.28f; y < level + 1 && y < Tops[top ? level : 2] - 0.1f; y += 0.3f)
            if (y >= level) s.Box(0.1f, y - level, 1.955f, 0.9f, y - level + 0.03f, 1.995f, DARK); // a rung, foot post to foot post
    }

    static void DoubleBed(Sheet s, float W, float H, float D) { Posts(s, 0.5f, 0.25f, 1.75f); BedLevel(s, 0.5f, 0.25f, 1.75f); }

    // ==================================================================== EATING
    static void Table(Sheet s, float W, float H, float D)
    {
        s.Box(0, 0.71f, 0, W, 0.75f, D, TOP);
        foreach (float x in new[] { 0.04f, W - 0.1f })
            foreach (float z in new[] { 0.04f, D - 0.1f }) s.Box(x, 0, z, x + 0.06f, 0.71f, z + 0.06f, FRAME);
        if (W < 3) return;
        s.Frustum(1, W / 2, D / 2, 0.07f, 0.07f, 0.03f, 0.71f, FRAME, 12);
        s.Frustum(1, W / 2, D / 2, 0.3f, 0.3f, 0, 0.03f, FRAME, 20);
    }

    /// <summary>A counter: a wall unit (one deep, against the back) or an island (two 0.6 m runs back to back, used from both sides), or the corner unit.</summary>
    static void Counter(Sheet s, float W, float H, float D)
    {
        if (D > 1)
        {
            // The island: two runs along z, back to back at x = 1, facing -x and +x.
            s.Frame(1, D, 0.6f, 0.4f, 0);
            CounterUnit(s, D, 0.6f);
            s.Frame(3, D, 0.6f, 1.0f, 0);
            CounterUnit(s, D, 0.6f);
            s.Frame();
            return;
        }
        if (s.Form >= 4) { s.Frame(mirror: s.Form == 5); CounterCorner(s); s.Frame(); return; }
        Wall(s, 0.4f, () => CounterUnit(s, W, 1));
    }

    /// <summary>
    /// The sheet's counter(W, D): plinth, carcass, top, a door each half metre; a sink's bowl let into the top, or a hob and oven.
    /// Joined in a run (counters, sinks and hobs alike), the plinth runs on through each joint: it returns only at the run's ends.
    /// </summary>
    static void CounterUnit(Sheet s, float W, float D, bool sink = false, bool hob = false)
    {
        float z0 = D - 0.6f, body = sink ? 0.7f : 0.86f;
        var (minus, plus) = Run(s);
        s.Box(minus ? 0 : 0.03f, 0, z0, plus ? W : W - 0.03f, 0.1f, D - 0.09f, DARK);
        s.Box(0, 0.1f, z0, W, body, D - 0.03f, BODY);
        if (!sink) s.Box(0, 0.86f, z0, W, 0.9f, D, TOP);
        else
        {
            // a bowl let into the top: a ring round it, its floor, and the top's ring
            s.Box(0.2f, 0.7f, D - 0.5f, 0.8f, 0.72f, D - 0.12f, DARK);
            foreach (var (y0, y1, col) in new[] { (0.7f, 0.86f, BODY), (0.86f, 0.9f, TOP) })
            {
                s.Box(0, y0, z0, W, y1, D - 0.5f, col); s.Box(0, y0, D - 0.12f, W, y1, col == TOP ? D : D - 0.03f, col);
                s.Box(0, y0, D - 0.5f, 0.2f, y1, D - 0.12f, col); s.Box(0.8f, y0, D - 0.5f, W, y1, D - 0.12f, col);
            }
            s.Frustum(1, 0.5f, D - 0.55f, 0.02f, 0.02f, 0.9f, 0.95f, DARK, 8);
            s.Box(0.48f, 0.95f, D - 0.57f, 0.52f, 0.99f, D - 0.38f, DARK);
        }
        int n = (int)MathF.Round(W * 2);
        for (int i = 0; i < n; i++) // doors: one per half metre, a gap line and a pull each
        {
            float x = i * W / n;
            s.Plane(0, 0.1f, z0, W, body, D - 0.03f);
            if (i > 0) s.Rect("+z", x - 0.006f, 0.03f, x + 0.006f, body - 0.13f, DARK);
            if (hob) break;
            float hx = x + (i % 2 == 0 ? W / n - 0.12f : 0.08f), hy = sink ? 0.5f : 0.62f;
            s.Box(hx, hy, D - 0.03f, hx + 0.04f, hy + 0.1f, D - 0.01f, DARK);
        }
        if (!hob) return;
        s.Plane(0, 0.1f, z0, W, 0.86f, D - 0.03f); // the oven door, its window and its bar; four rings on the top
        s.Rect("+z", 0.12f, 0.08f, 0.88f, 0.62f, FRAME);
        s.Rect("+z", 0.22f, 0.18f, 0.78f, 0.45f, DARK);
        s.Box(0.15f, 0.66f, D - 0.03f, 0.85f, 0.69f, D - 0.01f, DARK);
        foreach (float cx in new[] { 0.3f, 0.7f })
            foreach (float cz in new[] { D - 0.43f, D - 0.17f }) s.Frustum(1, cx, cz, 0.1f, 0.1f, 0.9f, 0.912f, DARK, 16);
    }

    /// <summary>The joined unit where like neighbours sit at -x and in front: top and carcass turn an L along the back and +x walls.</summary>
    static void CounterCorner(Sheet s)
    {
        s.Box(0, 0, 0, 1, 0.1f, 0.51f, DARK); s.Box(0.49f, 0, 0.51f, 1, 0.1f, 1.0f, DARK);
        s.Box(0, 0.1f, 0, 1, 0.86f, 0.57f, BODY); s.Box(0.43f, 0.1f, 0.57f, 1, 0.86f, 1.0f, BODY);
        s.Box(0, 0.86f, 0, 1, 0.9f, 0.6f, TOP); s.Box(0.4f, 0.86f, 0.6f, 1, 0.9f, 1.0f, TOP);
        s.Box(0.2f, 0.62f, 0.57f, 0.24f, 0.72f, 0.59f, DARK); s.Box(0.41f, 0.62f, 0.8f, 0.43f, 0.72f, 0.84f, DARK);
    }

    // ==================================================================== WORKING
    // Industrial desks (owner, 13 Dec, from a reference photo: "No drawers"; "See how there is minimal blockage of the legs under
    // the desk?"): a thick square-edged wooden top on a black square-tube frame, an apron under the top round its outside, legs only
    // at its free ends and the back of a turn, a low stretcher along the back and across the ends, nothing else beneath. A run is one desk.
    const uint WOOD = 0xa8743f, STEEL = HB; // a warm oak, the first wood tone in the palette
    // Deep: a sitter's knees go 0.1 m under (owner, 13 Dec); Under and Bar: the top 4 cm thick on a flat 2 cm apron, so the tallest
    // sitter's knees clear it (PLANNING, 13 Dec: at least 1 cm over the tallest knee, SeatedTest).
    const float Deep = 0.8f, Lip = 0.02f, Tube = 0.04f, Bar = 0.02f, Under = 0.71f, Low = 0.10f;

    /// <summary>
    /// A desk, top 0.75 and 0.8 deep against the back: at a free end a front and back leg, an end apron and an end stretcher; along
    /// the run the front and back aprons and the back stretcher run on through its joints; a braced unit (forms 6 and 7) a back leg
    /// at its -x joint. The corner unit (forms 4 and 5) is <see cref="DeskCorner"/>.
    /// </summary>
    static void Desk(Sheet s, float W, float H, float D)
    {
        if (s.Form is 4 or 5) { s.Frame(mirror: s.Form == 4); DeskCorner(s); s.Frame(); return; }
        bool braced = s.Form >= 6, minus = s.Form is 1 or 3 or 6 or 7, plus = s.Form is 2 or 3 or 7;
        s.Box(0, Under, 0, W, 0.75f, Deep, WOOD);
        const float f0 = Deep - Lip - Tube, b0 = 0; // the front tubes' inner z, the back ones' (against the wall: the top's back is flush)
        float lo = minus ? braced ? Tube : 0 : Lip + Tube, hi = plus ? W : W - Lip - Tube;
        if (braced) Steel(s, 0, 0, b0, Tube, Under, b0 + Tube);
        foreach (float x in new[] { minus ? -1 : Lip, plus ? -1 : W - Lip - Tube })
        {
            if (x < 0) continue;
            Steel(s, x, 0, b0, x + Tube, Under, b0 + Tube); Steel(s, x, 0, f0, x + Tube, Under, f0 + Tube); // its legs
            Steel(s, x, Under - Bar, b0 + Tube, x + Tube, Under, f0); Steel(s, x, Low, b0 + Tube, x + Tube, Low + Tube, f0); // end apron, end stretcher
        }
        Steel(s, lo, Under - Bar, b0, hi, Under, b0 + Tube); Steel(s, minus ? 0 : lo, Under - Bar, f0, hi, Under, f0 + Tube); // back and front aprons
        Steel(s, lo, Low, b0, hi, Low + Tube, b0 + Tube); // the back stretcher
    }

    /// <summary>A length of the frame's black square tube.</summary>
    static void Steel(Sheet s, float x0, float y0, float z0, float x1, float y1, float z1) => s.Box(x0, y0, z0, x1, y1, z1, STEEL);

    /// <summary>
    /// The corner unit where desks meet at +x and in front: the top turns square on one leg at the back corner (owner, 13 Dec: no leg
    /// at the inner front corner), the apron round the outside and unbroken round the inner corner carrying the top, the stretchers
    /// meeting along the two back walls; the front open.
    /// </summary>
    static void DeskCorner(Sheet s)
    {
        const float f0 = Deep - Lip - Tube, b0 = 0;
        s.Box(0, Under, 0, 1, 0.75f, Deep, WOOD); s.Box(0, Under, Deep, Deep, 0.75f, 1, WOOD);
        Steel(s, b0, 0, b0, b0 + Tube, Under, b0 + Tube);                 // the back corner leg
        Steel(s, b0 + Tube, Under - Bar, b0, 1, Under, b0 + Tube);        // apron along the back
        Steel(s, b0, Under - Bar, b0 + Tube, b0 + Tube, Under, 1);        // and along the side wall
        Steel(s, f0, Under - Bar, f0, 1, Under, f0 + Tube);               // the inner fronts, round the corner
        Steel(s, f0, Under - Bar, f0 + Tube, f0 + Tube, Under, 1);
        Steel(s, b0 + Tube, Low, b0, 1, Low + Tube, b0 + Tube);           // the stretchers, meeting along the back walls
        Steel(s, b0, Low, b0 + Tube, b0 + Tube, Low + Tube, 1);
    }

    /// <summary>A console: a cabinet with a sloped panel at 1.0 and a row of keys; no text.</summary>
    static void Console(Sheet s, float W, float H, float D) => Wall(s, 0.5f, () =>
    {
        s.Box(0.1f, 0, 0.5f, 0.9f, 0.8f, 0.98f, BODY);
        s.Prism(new[] { (0.8f, 0.5f), (0.8f, 1.0f), (0.88f, 1.0f), (0.995f, 0.5f) }, 0.1f, 0.9f, BODY);
        (float Y, float Z) P(float t) => (0.88f + 0.115f * t, 1.0f - 0.5f * t);
        Vector2 n = Vector2.Normalize(new Vector2(0.5f, 0.115f));
        var (a, b) = (P(0.15f), P(0.85f));
        s.Prism(new[] { a, b, (b.Y + n.X * 0.008f, b.Z + n.Y * 0.008f), (a.Y + n.X * 0.008f, a.Z + n.Y * 0.008f) }, 0.2f, 0.8f, DARK);
        for (int i = 0; i < 4; i++) s.Box(0.2f + i * 0.17f, 0.6f, 0.98f, 0.3f + i * 0.17f, 0.66f, 1.0f, DARK);
    });

    /// <summary>
    /// A wall screen, 0.045 proud of its wall, centre 1.4: joined side by side into one bank, one panel with a frame only round the
    /// outside. Pictograms and graphs, no text.
    /// </summary>
    static void Screen(Sheet s, float W, float H, float D)
    {
        var (minus, plus) = Run(s);
        const float y0 = 0.92f, y1 = 1.88f;
        s.Box(minus ? 0 : 0.02f, y0, 0, plus ? 1 : 0.98f, y1, 0.035f, DARK);
        s.Plane(0.02f, y0, 0, 0.98f, y1, 0.035f); // the sheet's panel face: its pictures measured from it
        if (plus) s.Rect("+z", 0.956f, 0.02f, 0.98f, y1 - y0 - 0.02f, FRAME); // the joint with the next screen, its half on each
        if (minus) s.Rect("+z", -0.02f, 0.02f, -0.016f, y1 - y0 - 0.02f, FRAME);
        const float u = 0.04f;
        float[] bars = { 0.18f, 0.32f, 0.24f, 0.42f, 0.3f };
        for (int k = 0; k < bars.Length; k++) s.Rect("+z", u + 0.06f + k * 0.08f, 0.1f, u + 0.11f + k * 0.08f, 0.1f + bars[k], SOFT, true);
        s.Decal("+z", new[] { (u + 0.5f, 0.12f), (u + 0.62f, 0.3f), (u + 0.72f, 0.22f), (u + 0.86f, 0.5f), (u + 0.86f, 0.54f), (u + 0.72f, 0.27f), (u + 0.62f, 0.35f), (u + 0.5f, 0.17f) }, TOP, true);
        s.Decal("+z", s.Disc("+z", u + 0.25f, 0.72f, 0.11f), BODY, true);
        s.Decal("+z", s.Disc("+z", u + 0.25f, 0.72f, 0.05f), DARK);
        s.Rect("+z", u + 0.5f, 0.66f, u + 0.82f, 0.7f, SOFT, true);
        s.Rect("+z", u + 0.5f, 0.75f, u + 0.72f, 0.79f, SOFT, true);
        s.Box(0, y0 - 0.02f, 0, 1, y0, 0.045f, FRAME);
        s.Box(0, y1, 0, 1, y1 + 0.02f, 0.045f, FRAME);
        if (!minus) s.Box(0, y0, 0, 0.02f, y1, 0.045f, FRAME);
        if (!plus) s.Box(0.98f, y0, 0, 1, y1, 0.045f, FRAME);
    }

    // ==================================================================== WASHING
    static void Toilet(Sheet s, float W, float H, float D)
    {
        s.Box(0.3f, 0, 0.3f, 0.7f, 0.75f, 0.48f, BODY);                                         // cistern
        s.Box(0.38f, 0, 0.48f, 0.62f, 0.2f, 0.85f, BODY); s.Box(0.3f, 0.2f, 0.48f, 0.7f, 0.37f, 1.0f, BODY); // pedestal, bowl
        s.Box(0.31f, 0.37f, 0.5f, 0.69f, 0.4f, 0.99f, SOFT); s.Box(0.31f, 0.37f, 0.48f, 0.69f, 0.74f, 0.5f, SOFT); // seat, raised lid
    }

    /// <summary>A basin hung on its wall; like neighbours join into one trough, its side walls only at the ends.</summary>
    static void Basin(Sheet s, float W, float H, float D) => Wall(s, 0.55f, () =>
    {
        var (minus, plus) = Run(s);
        float x0 = minus ? 0 : 0.225f, x1 = plus ? 1 : 0.775f;
        s.Box(x0, 0.66f, 0.55f, x1, 0.7f, 1.0f, BODY);
        s.Box(x0, 0.7f, 0.55f, x1, 0.85f, 0.62f, BODY); s.Box(x0, 0.7f, 0.96f, x1, 0.85f, 1.0f, BODY);
        if (!minus) s.Box(0.225f, 0.7f, 0.62f, 0.265f, 0.85f, 0.96f, BODY);
        if (!plus) s.Box(0.735f, 0.7f, 0.62f, 0.775f, 0.85f, 0.96f, BODY);
        s.Frustum(1, 0.5f, 0.585f, 0.02f, 0.02f, 0.85f, 0.91f, DARK, 8); s.Box(0.48f, 0.91f, 0.565f, 0.52f, 0.95f, 0.72f, DARK);
    });

    /// <summary>
    /// A shower stall, 2 by 2: tray, back and side walls, top rails and a corner post; glass in front and at the side, the front's
    /// half by the post a door leaf (stepped through, so drawn on the frame's face, not solid), its hinge line; pipe, arm and rose.
    /// </summary>
    static void Shower(Sheet s, float W, float H, float D)
    {
        s.Box(0, 0, 0, 2, 0.06f, 2, BODY);
        s.Box(0, 0.06f, 0, 2, 2.3f, 0.04f, BODY); s.Box(0, 0.06f, 0.04f, 0.04f, 2.3f, 1.995f, BODY);
        s.Box(0.04f, 2.26f, 1.955f, 1.955f, 2.3f, 1.995f, FRAME); s.Box(1.955f, 2.26f, 0.04f, 1.995f, 2.3f, 1.955f, FRAME);
        s.Box(1.955f, 0.06f, 1.955f, 1.995f, 2.3f, 1.995f, FRAME);
        s.Box(1.955f, 0.06f, 0.04f, 1.995f, 0.1f, 1.955f, FRAME);
        s.Box(1.975f, 0.1f, 0.04f, 1.995f, 2.22f, 1.955f, Glazing);                                // the side's glass
        s.Box(0.04f, 0.06f, 1.955f, 1.955f, 0.1f, 1.995f, FRAME);
        s.Box(0.04f, 0.1f, 1.975f, 0.99f, 2.22f, 1.995f, Glazing);                                 // the front's fixed glass
        s.Plane(0.04f, 0.06f, 1.955f, 1.955f, 0.1f, 1.995f);
        s.Rect("+z", 0.97f, 0.04f, 1.915f, 2.16f, Glazing);                                         // the door leaf
        s.Rect("+z", 0.95f, 0.04f, 0.97f, 2.16f, FRAME);
        s.Frustum(1, 1.0f, 0.06f, 0.02f, 0.02f, 0.06f, 2.2f, DARK, 8); s.Box(0.98f, 2.2f, 0.04f, 1.02f, 2.24f, 0.5f, DARK);
        s.Frustum(1, 1.0f, 0.45f, 0.08f, 0.08f, 2.1f, 2.2f, DARK, 16);
    }

    static void Bath(Sheet s, float W, float H, float D)
    {
        s.Box(0.125f, 0, 0.3f, 0.875f, 0.08f, 2.0f, BODY);
        s.Box(0.125f, 0.08f, 0.3f, 0.875f, 0.55f, 0.38f, BODY); s.Box(0.125f, 0.08f, 1.92f, 0.875f, 0.55f, 2.0f, BODY);
        s.Box(0.125f, 0.08f, 0.38f, 0.185f, 0.55f, 1.92f, BODY); s.Box(0.815f, 0.08f, 0.38f, 0.875f, 0.55f, 1.92f, BODY);
        s.Frustum(1, 0.5f, 1.96f, 0.02f, 0.02f, 0.55f, 0.65f, DARK, 8); s.Box(0.48f, 0.65f, 1.81f, 0.52f, 0.69f, 1.98f, DARK);
    }

    // ==================================================================== STORING
    /// <summary>
    /// A personal locker's door (sheet metres: x across its front, y up, from its cells' back): its front's depth, and the middles of its
    /// two screens, its status lamp's over the handle and its marks' under the vents (the game draws on their panes: its owner's
    /// number in counted marks, and the lamp's readout, red sealed to you, green open to you).
    /// </summary>
    public const float LockerFace = 0.53f, LockerLampU = 0.75f, LockerLampV = 1.27f, LockerMarksU = 0.375f, LockerMarksV = 1.4f;

    /// <summary>
    /// A personal locker, 0.9 × 1.9 × 0.53, the start bunker's locker made a block: its steel body against the back of its cells, like
    /// neighbours joined into one row, a joint between doors. Its door never moves (owner, 6 Dec: "it should remain closed when we use
    /// it"), opened by hand with no lock: the vents let into it near the top, the pull handle a bar standing in its cup, and two screens
    /// set into it, each a pane in a shallow bezel (the cryopod's), the status lamp's over the handle and the marks' under the vents.
    /// </summary>
    static void Locker(Sheet s, float W, float H, float D) => Wall(s, 0.45f, () =>
    {
        const uint Bezel = 0x3d405b, Pane = 0x0b1320;
        var (minus, plus) = Run(s);
        float x0 = minus ? 0 : 0.05f;
        s.Box(x0, 0, 0.45f, plus ? 1 : 0.95f, 1.9f, 0.45f + LockerFace, BODY);
        if (plus) s.Rect("+z", 0.992f - x0, 0, 1 - x0, 1.9f, DARK);
        if (minus) s.Rect("+z", 0, 0, 0.008f, 1.9f, DARK);
        for (int k = 0; k < 3; k++) s.Recess(new Sheet.Hollow("+z", R(0.15f - x0, 1.55f + k * 0.08f, 0.6f - x0, 1.58f + k * 0.08f), 0.015f, DARK, DARK));
        var cup = s.Recess(new Sheet.Hollow("+z", R(0.705f - x0, 0.92f, 0.795f - x0, 1.18f), 0.03f, DARK, DARK));
        s.Stand(cup, R(0.735f - x0, 0.95f, 0.765f - x0, 1.15f), FRAME);
        foreach (var (u, v, w, h) in new[] { (LockerLampU, LockerLampV, 0.04f, 0.025f), (LockerMarksU, LockerMarksV, 0.1f, 0.04f) })
        {
            // At the same place on every door, joined or not: the game draws on them there (LockerFace).
            s.Rect("+z", u - w - 0.015f, v - h - 0.015f, u + w + 0.015f, v + h + 0.015f, Bezel);
            s.Recess(new Sheet.Hollow("+z", R(u - w, v - h, u + w, v + h), DeviceDetail.PaneDepth, Bezel, Pane));
        }
    });

    static void Cabinet(Sheet s, float W, float H, float D) => Wall(s, 0.5f, () =>
    {
        s.Box(0.27f, 0, 0.52f, 0.73f, 0.04f, 0.98f, DARK); s.Box(0.27f, 0.04f, 0.5f, 0.73f, 0.51f, 0.98f, BODY); s.Box(0.25f, 0.51f, 0.5f, 0.75f, 0.55f, 1.0f, TOP);
        s.Plane(0.27f, 0.04f, 0.5f, 0.73f, 0.51f, 0.98f);
        foreach (float v in new[] { 0.23f, 0.45f }) s.Rect("+z", 0.02f, v - 0.006f, 0.44f, v + 0.006f, DARK);
        foreach (float y in new[] { 0.14f, 0.34f }) s.Box(0.47f, y, 0.98f, 0.53f, y + 0.03f, 1.0f, DARK);
    });

    static void Chest(Sheet s, float W, float H, float D)
    {
        s.Box(0.1f, 0, 0.55f, 0.9f, 0.41f, 1.0f, BODY);
        s.Rect("+z", 0.12f, 0, 0.18f, 0.41f, FRAME); s.Rect("+z", 0.62f, 0, 0.68f, 0.41f, FRAME); s.Rect("+z", 0.36f, 0.28f, 0.44f, 0.38f, DARK);
        s.Box(0.1f, 0.41f, 0.55f, 0.9f, 0.45f, 1.0f, TOP);
        foreach (float x in new[] { 0.06f, 0.9f }) s.Box(x, 0.28f, 0.7f, x + 0.04f, 0.32f, 0.85f, DARK);
    }

    /// <summary>A shelf, top board within reach; like neighbours join into one range, sides only at its ends. Books with blank spines.</summary>
    static void Shelf(Sheet s, float W, float H, float D) => Wall(s, 0.6f, () =>
    {
        var (minus, plus) = Run(s);
        if (!minus) s.Box(0.05f, 0, 0.6f, 0.08f, 1.9f, 1.0f, FRAME);
        if (!plus) s.Box(0.92f, 0, 0.6f, 0.95f, 1.9f, 1.0f, FRAME);
        float x0 = minus ? 0 : 0.08f, x1 = plus ? 1 : 0.92f;
        s.Box(x0, 0, 0.6f, x1, 1.9f, 0.62f, BODY);
        foreach (var (y0, y1) in new[] { (0f, 0.06f), (0.45f, 0.48f), (0.9f, 0.93f), (1.35f, 1.38f), (1.78f, 1.82f) }) s.Box(x0, y0, 0.62f, x1, y1, 0.98f, TOP);
        var rnd = new Random(7);
        float[] widths = { 0.03f, 0.04f, 0.05f, 0.06f }, heights = { 0.2f, 0.24f, 0.27f, 0.3f }, fronts = { 0.95f, 0.94f };
        uint[] cols = { BODY, FRAME, SOFT, DARK };
        s.Fine = true; // books are fine detail on their boards
        foreach (float yb in new[] { 0.06f, 0.48f, 0.93f, 1.38f })
            for (float x = yb < 1 ? 0.1f : 0.6f; x < 0.8f;)
            {
                float w = widths[rnd.Next(4)], h = heights[rnd.Next(4)], zf = fronts[rnd.Next(2)];
                if (x + w > 0.9f) break;
                s.Box(x, yb, zf - 0.24f, x + w, yb + h, zf, cols[rnd.Next(4)]);
                x += w + (rnd.NextDouble() < 0.15 ? 0.08f : 0);
            }
        s.Fine = false;
    });

    // ==================================================================== SITTING
    static void Seat(Sheet s, float W, float H, float D)
    {
        foreach (float x in new[] { 0.275f, 0.685f }) { s.Box(x, 0, 0.5f, x + 0.04f, 0.9f, 0.54f, FRAME); s.Box(x, 0, 0.93f, x + 0.04f, 0.41f, 0.97f, FRAME); }
        s.Box(0.275f, 0.41f, 0.54f, 0.725f, 0.45f, 0.97f, SOFT); s.Box(0.315f, 0.55f, 0.505f, 0.685f, 0.88f, 0.535f, BODY);
    }

    /// <summary>A bench, seat 0.45, 0.5 deep; like neighbours join into one seat, its arms only at the run's ends and a leg at each joint.</summary>
    static void Bench(Sheet s, float W, float H, float D)
    {
        var (minus, plus) = Run(s);
        s.Box(minus ? 0 : 0.10f, 0.40f, 0.5f, plus ? 1 : 0.90f, 0.45f, 1.0f, SOFT);
        if (!minus) s.Box(0.04f, 0, 0.5f, 0.10f, 0.65f, 1.0f, FRAME);
        if (!plus) s.Box(0.90f, 0, 0.5f, 0.96f, 0.65f, 1.0f, FRAME);
        if (minus) s.Box(0, 0, 0.55f, 0.02f, 0.40f, 0.95f, FRAME);
        if (plus) s.Box(0.98f, 0, 0.55f, 1, 0.40f, 0.95f, FRAME);
    }

    // ==================================================================== GALLEY DEVICES (galley_sheet.py: high tech)
    const uint SHELL = 0xc3c9d1, SEAM = 0x8f97a3, LIT = 0xe6f3ff;

    /// <summary>The sheet's pictograms on the last box's front: a bowl, a level bar, a drop. No text.</summary>
    static void Pictos(Sheet s, float u0, float v0)
    {
        s.Decal("+z", new[] { (u0, v0 + 0.08f), (u0 + 0.14f, v0 + 0.08f), (u0 + 0.11f, v0 + 0.01f), (u0 + 0.03f, v0 + 0.01f) }, DARK);
        s.Rect("+z", u0 + 0.2f, v0 + 0.03f, u0 + 0.42f, v0 + 0.06f, DARK);
        s.Rect("+z", u0 + 0.2f, v0 + 0.03f, u0 + 0.33f, v0 + 0.06f, LIT, true);
        s.Decal("+z", s.Disc("+z", u0 + 0.5f, v0 + 0.045f, 0.03f, 12), DARK);
    }

    /// <summary>Lit edges up both sides of the last box's front, <paramref name="h"/> tall.</summary>
    static void LitEdges(Sheet s, float W, float h)
    {
        s.Rect("+z", 0.02f, 0, 0.05f, h, LIT, true);
        s.Rect("+z", W - 0.05f, 0, W - 0.02f, h, LIT, true);
    }

    /// <summary>
    /// A replicator (T2 1×2×1 in a counter run, T3 2×2×1): a sealed built-in unit 2 m tall against the back of its cells (0.6 m deep
    /// in a run, flush with the counters' fronts; T3 0.8), a closed-back delivery bay at 1.0 to 1.25 m, lit edges, pictograms.
    /// What moves: the bay light pulses, the bay door's lip slides in its roof slot.
    /// </summary>
    static void Replicator(Sheet s, float W, float H, float D)
    {
        float deep = W > 1 ? 0.8f : 0.6f, b0 = 1.0f, b1 = 1.25f, x0 = 0.2f, x1 = W - 0.2f, bd = 0.3f;
        s.Box(0, 0, 0, W, b0, deep, SHELL);                                    // lower body: the bay's floor is its top
        LitEdges(s, W, b0);
        s.Rect("+z", 0.08f, 0.06f, W - 0.08f, 0.1f, DARK);                     // plinth seam
        for (int i = 1; i < W; i++) s.Rect("+z", i - 0.005f, 0.1f, i + 0.005f, b0 - 0.04f, SEAM);
        s.Box(0, b1, 0, W, 2.0f, deep, SHELL);                                 // upper body
        LitEdges(s, W, 2.0f - b1 - 0.02f);
        s.Rect("+z", 0.02f, 2.0f - b1 - 0.05f, W - 0.02f, 2.0f - b1 - 0.02f, LIT, true);
        Pictos(s, 0.2f, 0.1f);
        s.Box(0, b0, 0, x0, b1, deep, SHELL); s.Box(x1, b0, 0, W, b1, deep, SHELL); // bay cheeks
        s.Box(x0, b0, 0, x1, b1, deep - bd, DARK);                              // bay back: a closed-back recess
        s.Moving = PartMotion.Pulse(0.8f);
        s.Box(x0 + 0.05f, b1 - 0.025f, deep - bd + 0.04f, x1 - 0.05f, b1, deep - 0.06f, VIO, glow: true); // bay light, in its roof
        s.Moving = PartMotion.Slide(s.Vector(0, 0.02f, 0), 0.9f, 0);
        s.Box(x0, b1 - 0.07f, deep - 0.03f, x1, b1 - 0.025f, deep - 0.01f, VIO); // bay door's lip, sliding up into the roof
        s.Moving = null;
        for (int k = 0; k < W; k++)                                            // food delivered, on the bay floor
            s.Frustum(1, W == 1 ? 0.5f : 0.55f + k * 0.9f, deep - 0.16f, 0.08f, 0.1f, b0, b0 + 0.05f, TOP, 14);
    }

    /// <summary>Refrigeration, 1×2×1: a sealed tall unit 0.6 deep, flush with the counters' fronts; its door (the leaf: gone while open) opened by hand.</summary>
    static void Refrigeration(Sheet s, float W, float H, float D)
    {
        s.Box(0, 0, 0, 1, 2.0f, 0.57f, SHELL);
        s.Leaf = true;
        s.Box(0, 0, 0.57f, 1, 2.0f, 0.6f, SHELL);                              // the door, the unit's whole front
        LitEdges(s, 1, 2.0f);
        s.Rect("+z", 0.08f, 0.06f, 0.92f, 0.1f, DARK);
        s.Rect("+z", 0.08f, 1.2f, 0.92f, 1.21f, SEAM);
        Pictos(s, 0.2f, 1.7f);
        s.Rect("+z", 0.8f, 0.45f, 0.86f, 1.15f, VIO); s.Rect("+z", 0.8f, 1.27f, 0.86f, 1.6f, VIO); // door pulls, inlaid
        s.Leaf = false;
    }

    /// <summary>The fridge, 1×1×1: under the counter, its plinth, body and top flush with a counter's and running on through a run.</summary>
    static void Fridge(Sheet s, float W, float H, float D)
    {
        var (minus, plus) = Run(s);
        s.Box(minus ? 0 : 0.03f, 0, 0, plus ? 1 : 0.97f, 0.1f, 0.51f, DARK);
        s.Box(0, 0.1f, 0, 1, 0.86f, 0.54f, SHELL);
        s.Leaf = true;
        s.Box(0, 0.1f, 0.54f, 1, 0.86f, 0.57f, SHELL);                         // the door
        LitEdges(s, 1, 0.76f);
        Pictos(s, 0.2f, 0.62f);
        s.Rect("+z", 0.12f, 0.5f, 0.88f, 0.55f, VIO);
        s.Leaf = false;
        s.Box(0, 0.86f, 0, 1, 0.9f, 0.6f, TOP);
    }

    /// <summary>
    /// The holo-table's pedestal (shared/Orrery/HoloTable.cs's, its radii and heights): the solid part, drawn and colliding as a block.
    /// The table's light (emitter rings, column, projection) is the node the game hangs over it.
    /// </summary>
    static void HoloPedestal(Sheet s, float W, float H, float D)
    {
        const uint cream = 0xe9dfc4, orange = 0xe85d04, glass = 0x23252e;
        float cx = W / 2, cz = D / 2;
        s.Frustum(1, cx, cz, 0.92f, 0.92f, 0, 0.08f, glass, 40);
        s.Frustum(1, cx, cz, 0.9f, 0.6875f, 0, 0.81f, cream, 40);       // the column, into the flare
        s.Frustum(1, cx, cz, 0.8f, 1.05f, 0.8f, 0.96f, cream, 40);
        s.Frustum(1, cx, cz, 1.09f, 1.09f, 0.955f, 1.025f, orange, 40);
        s.Frustum(1, cx, cz, 0.92f, 0.92f, 1.015f, 1.035f, glass, 40);
    }

    // ==================================================================== MEDICAL
    static void MedBed(Sheet s, float W, float H, float D)
    {
        foreach (float x in new[] { 0.05f, 0.9f }) { s.Box(x, 0, 0, x + 0.05f, 0.95f, 0.05f, FRAME); s.Box(x, 0, 1.95f, x + 0.05f, 0.62f, 2.0f, FRAME); }
        s.Box(0.1f, 0.5f, 0, 0.9f, 0.95f, 0.04f, BODY); // head board, post to post
        BedLevel(s, 0.7f);
        foreach (float z in new[] { 0.5f, 1.5f }) s.Box(0.05f, 0.62f, z, 0.07f, 0.85f, z + 0.03f, DARK);
        s.Box(0.05f, 0.85f, 0.45f, 0.07f, 0.89f, 1.58f, DARK);
    }

    static void MedStand(Sheet s, float W, float H, float D)
    {
        s.Frustum(1, 0.5f, 0.7f, 0.29f, 0.29f, 0, 0.04f, FRAME, 20); s.Frustum(1, 0.5f, 0.7f, 0.015f, 0.015f, 0.04f, 1.86f, DARK, 8);
        s.Box(0.35f, 1.86f, 0.685f, 0.65f, 1.89f, 0.715f, DARK);
        foreach (float x in new[] { 0.36f, 0.54f }) { s.Box(x + 0.04f, 1.83f, 0.69f, x + 0.06f, 1.86f, 0.71f, DARK); s.Box(x, 1.55f, 0.67f, x + 0.1f, 1.83f, 0.73f, SOFT); }
    }

    // ==================================================================== ANY ROOM
    /// <summary>A curtain hung from the ceiling on drop rods, its rail at 1.95, its hem 0.1 off the floor; like neighbours join along one rail.</summary>
    static void Curtain(Sheet s, float W, float H, float D)
    {
        var (minus, plus) = Run(s);
        foreach (float x in new[] { 0.08f, 0.9f }) s.Box(x, 1.97f, 0.94f, x + 0.02f, 2.0f, 0.96f, DARK);
        float r0 = minus ? 0 : 0.02f, r1 = plus ? 1 : 0.98f, f0 = minus ? 0 : 0.04f, f1 = plus ? 1 : 0.96f;
        s.Box(r0, 1.94f, 0.93f, r1, 1.97f, 0.97f, DARK);
        for (int i = 0; i < 8; i++)
        {
            float x = f0 + i * (f1 - f0) / 8, z0 = i % 2 == 0 ? 0.935f : 0.95f;
            s.Box(x, 0.1f, z0, x + (f1 - f0) / 8, 1.94f, z0 + 0.015f, SOFT);
        }
    }

    static void Rug(Sheet s, float W, float H, float D)
    {
        s.Box(0.03f, 0, 0.03f, 0.97f, 0.02f, 0.97f, SOFT); s.Rect("+y", 0.06f, 0.06f, 0.88f, 0.88f, BODY); s.Rect("+y", 0.14f, 0.14f, 0.80f, 0.80f, SOFT);
    }

    static void Planter(Sheet s, float W, float H, float D)
    {
        const float cx0 = 0.5f, cz0 = 0.72f;
        s.Frustum(1, cx0, cz0, 0.2f, 0.25f, 0, 0.46f, BODY, 20); s.Frustum(1, cx0, cz0, 0.27f, 0.27f, 0.46f, 0.5f, BODY, 20); s.Frustum(1, cx0, cz0, 0.24f, 0.24f, 0.5f, 0.51f, SOIL, 20);
        foreach (var (dx, dz, h) in new[] { (0f, 0f, 0.98f), (0.1f, 0.08f, 0.86f), (-0.12f, 0.05f, 0.8f), (0.06f, -0.12f, 0.92f), (-0.08f, -0.1f, 0.76f) })
        {
            float cx = cx0 + dx, cz = cz0 + dz;
            s.Frustum(1, cx, cz, 0.014f, 0.008f, 0.51f, h, FRAME, 6);
            float[] ys = { h - 0.06f, h - 0.2f, h - 0.32f };
            for (int j = 0; j < 3; j++)
                for (int k = 0; k < 3; k++)
                {
                    float a = 2.1f * k + j + dx * 9;
                    s.Spike(new Vector3(cx, ys[j], cz), new Vector3(MathF.Cos(a), 0.6f, MathF.Sin(a)), 0.025f, 0.15f, SOFT);
                }
        }
        for (int k = 0; k < 7; k++) // blades from the soil
        {
            float a = MathF.Tau * k / 7, r = 0.16f;
            s.Spike(new Vector3(cx0 + r * MathF.Cos(a), 0.505f, cz0 + r * MathF.Sin(a)), new Vector3(0.25f * MathF.Cos(a), 1, 0.25f * MathF.Sin(a)), 0.02f, 0.36f, BODY);
        }
    }

    static void Bin(Sheet s, float W, float H, float D)
    {
        s.Frustum(1, 0.5f, 0.78f, 0.18f, 0.2f, 0, 0.46f, BODY, 18); s.Frustum(1, 0.5f, 0.78f, 0.21f, 0.21f, 0.46f, 0.5f, FRAME, 18);
    }
}
