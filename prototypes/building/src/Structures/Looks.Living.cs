using System;
using System.Collections.Generic;
using System.Linq;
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
    // The first style's materials (F8b): the old civilisation's everyday, mid-tech things (living-fittings-list.md, "Styles: whose look"):
    // satin steel tube, oak, cream laminate, ceramic, plain cloth. What a block's paint covers is drawn in the sheet's Coat.
    const uint FRAME = 0x8d96a3, DARK = 0x4b515b, SOFT = 0xc3c8ce, SOIL = 0x4a3a2c, BODY = ST, RUBBER = 0x24262b, CHROME = 0xc9d0d9,
        OAK = 0x7d5430, CREAM = 0xe9dfc4, CREAMD = 0x9c8c69, SLATE = 0x454b57, CERAMIC = 0xeeece4, GROUT = 0xc3c9cc, WATER = 0x6db9c8,
        TICK = 0xd6cbb0, SHEET = 0xdcd8cb, PILLOW = 0xf6f2e8, CLOTH = 0x2a7f86, BAND = 0xe0a63a, HIDE = 0xb4552d, HIDED = 0x7f3a1e,
        OLIVE = 0x5f6d4c, CLAY = 0xb5623c, CLAYD = 0x8a4527, LEAF = 0x4c8b3f, LEAFL = 0x74b04e, PANE = 0x0b1320, TEAL = 0x3c9aa0;

    static readonly Dictionary<string, Look> Living = new()
    {
        ["bed-a"] = Own(Bed), ["double-bed-a"] = Own(DoubleBed), ["table-a"] = Own(Table), ["desk-a"] = Own(Desk),
        ["counter-b"] = Own(ShipCounter), ["sink-b"] = Own((s, W, H, D) => Wall(s, 0.4f, () => GalleyUnit(s, W, 1, sink: true))),
        ["counter-a"] = Own(Counter), ["sink-a"] = Own((s, W, H, D) => Wall(s, 0.4f, () => CounterUnit(s, W, 1, sink: true))),
        ["hob-a"] = Own((s, W, H, D) => Wall(s, 0.4f, () => CounterUnit(s, W, 1, hob: true))),
        ["toilet-a"] = Own(Toilet), ["basin-a"] = Own(Basin), ["shower-a"] = Own(Shower), ["bath-a"] = Own(Bath),
        ["locker-a"] = Own(Locker), ["cabinet-a"] = Own(Cabinet), ["chest-a"] = Own(Chest), ["shelf-a"] = Own(Shelf),
        ["seat-a"] = Own(Seat), ["bench-a"] = Own(Bench), ["console-a"] = Own(Console), ["console-b"] = Own((s, W, H, D) => ShipConsole(s, true)), ["console-c"] = Own((s, W, H, D) => ShipConsole(s, false)), ["screen-a"] = Own(Screen), ["mirror-a"] = Own(Mirror),
        ["medical-bed-a"] = Own(MedBed), ["medical-stand-a"] = Own(MedStand), ["curtain-a"] = Own(Curtain),
        ["rug-a"] = Own(Rug), ["planter-a"] = Own(Planter), ["bin-a"] = Own(Bin), ["holo-table-a"] = Own(HoloPedestal),
        ["table-b"] = Own(ShipTable), ["table-c"] = Own(KeelTable), ["desk-b"] = Own(ShipDesk), ["desk-c"] = Own(KeelDesk),
        ["seat-b"] = Own(ShipSeat), ["seat-c"] = Own(KeelSeat), ["bed-b"] = Own(ShipBed), ["bed-c"] = Own(KeelBed),
        ["shelf-b"] = Own(StowWall), ["shelf-c"] = Own((s, W, H, D) => ShipBoard(s, Display.Air)), ["shelf-d"] = Own(SuitBay), ["shelf-e"] = Own((s, W, H, D) => ShipBoard(s, Display.Craft)),
        ["bench-b"] = Own((s, W, H, D) => ShipBench(s, true)), ["bench-c"] = Own((s, W, H, D) => ShipSofa(s, true)), ["cabinet-b"] = Own((s, W, H, D) => ShipCabinet(s, true)),
        ["cabinet-c"] = Own((s, W, H, D) => SofaTable(s, true)), ["table-d"] = Own((s, W, H, D) => LowTable(s, W, D, true)), ["locker-b"] = Own((s, W, H, D) => ShipLocker(s, true)),
        ["chest-b"] = Own((s, W, H, D) => ShipChest(s, true)), ["screen-b"] = Own((s, W, H, D) => ShipScreen(s, W, H, H < 2 ? null : Display.Air)), ["toilet-b"] = Own((s, W, H, D) => ShipToilet(s, true)),
        ["basin-b"] = Own((s, W, H, D) => ShipBasin(s, true)), ["shower-b"] = Own((s, W, H, D) => ShipShower(s)),
        ["replicator-a"] = Own(Replicator), ["refrigeration-a"] = Own(Refrigeration), ["fridge-a"] = Own(Fridge),
        ["display-flight-a"] = Own((s, W, H, D) => ShipScreen(s, W, H, Display.Flight)), ["display-air-a"] = Own((s, W, H, D) => ShipScreen(s, W, H, Display.Air)),
        ["display-power-a"] = Own((s, W, H, D) => ShipScreen(s, W, H, Display.Power)), ["display-bay-a"] = Own((s, W, H, D) => ShipScreen(s, W, H, Display.Bay)),
        ["display-ship-a"] = Own((s, W, H, D) => ShipScreen(s, W, H, Display.Ship)),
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

    /// <summary>A round steel tube along an axis (0 x, 1 y, 2 z) centred at (c0, c1) on the other two. Its steps put a corner, never a flat, towards a face beside it.</summary>
    static Part Pipe(Sheet s, int axis, float c0, float c1, float r, float t0, float t1, uint col = FRAME, int n = 8) => s.Frustum(axis, c0, c1, r, r, t0, t1, col, n);

    /// <summary>What <paramref name="draw"/> draws is fine detail on the piece: it is no body to stand on, sit against or walk into.</summary>
    static void Trim(Sheet s, Action draw) { s.Fine = true; draw(); s.Fine = false; }

    /// <summary>What <paramref name="draw"/> draws is body in its own colour: it takes the block's paint.</summary>
    static void Painted(Sheet s, Action draw) { s.Coat = true; draw(); s.Coat = false; }

    /// <summary>Takes out a piece's face on one side of the sheet ("-y", "+x"): it lies wholly against another solid (a book's foot on its board), so it is never seen.</summary>
    static void Against(Part piece, Sheet s, string side)
    {
        Vector3 to = s.Axis(side[1] - 'x') * (side[0] == '-' ? -1 : 1);
        piece.Polygons.RemoveAll(q => Vector3.Dot(q.Normal, to) > 0.999f);
    }

    /// <summary>A panel let into the last box's face, in its own paint: a cupboard's door, a drawer's front.</summary>
    static void LetIn(Sheet s, string face, float u0, float v0, float u1, float v1, uint col, uint edge, float depth = 0.012f) =>
        Painted(s, () => s.Recess(new Sheet.Hollow(face, R(u0, v0, u1, v1), depth, edge, col)));

    // ==================================================================== SLEEPING
    /// <summary>
    /// A bed's lying part, its mattress top at <paramref name="mt"/>: side rails from post to post, slats under the mattress, the sheet, a
    /// blanket over the edges with its top turned down, and a pillow a head: pressed flat where the head lies, so a body lies on the mattress.
    /// </summary>
    static void BedLevel(Sheet s, float mt, float x0 = 0.05f, float x1 = 0.95f, uint cloth = CLOTH, uint band = BAND)
    {
        foreach (float x in new[] { x0, x1 - 0.04f }) s.Box(x, mt - 0.14f, 0.025f, x + 0.04f, mt - 0.08f, 1.975f, FRAME);
        foreach (float z in new[] { 0.025f, 1.975f }) Pipe(s, 0, mt - 0.11f, z, 0.015f, x0 + 0.03f, x1 - 0.03f);
        Trim(s, () => { for (int i = 0; i < 9; i++) Against(s.Box(x0 + 0.04f, mt - 0.1f, 0.1f + i * 0.21f, x1 - 0.04f, mt - 0.08f, 0.2f + i * 0.21f, WOOD), s, "+y"); });
        Bedding(s, mt, x0, x1, cloth, band);
    }

    /// <summary>What lies on a bed's frame, 8 cm of it: the mattress, its sheet, a blanket over the edges with its top turned down, and a pillow a head.</summary>
    static void Bedding(Sheet s, float mt, float x0, float x1, uint cloth, uint band)
    {
        const float z0 = 0.05f, z1 = 1.95f, fold = 0.57f, turned = 0.45f; // the mattress's ends; the blanket's and its turned-down sheet's tops
        s.Box(x0 + 0.02f, mt - 0.08f, z0, x1 - 0.02f, mt, z1, TICK);
        float w = x1 - x0 - 0.04f;
        int heads = w > 1.2f ? 2 : 1;
        s.Rect("+y", 0, z1 - turned, w, z1 - z0, SHEET);
        s.Rect("+y", 0, z1 - fold, w, z1 - turned, PILLOW);
        s.Rect("+y", 0, 0, w, z1 - fold, cloth);
        s.Rect("+z", 0, 0.008f, w, 0.08f, cloth); // (short of the whole face: laid on one its own size, either could be drawn)
        foreach (float v in new[] { 0.18f, 0.27f }) s.Rect("+y", 0, v, w, v + 0.045f, band);
        for (int i = 0; i < heads; i++) s.Rect("+y", w * (i + 0.5f) / heads - 0.3f, z1 - 0.36f, w * (i + 0.5f) / heads + 0.3f, z1 - 0.09f, PILLOW);
        Trim(s, () =>
        {
            foreach (bool left in new[] { true, false }) // the blanket's sides, down to the rails
            {
                float x = left ? x0 : x1 - 0.02f;
                Against(s.Box(x, mt - 0.08f, turned, x + 0.02f, mt, fold, PILLOW), s, left ? "+x" : "-x");
                Against(s.Box(x, mt - 0.08f, fold, x + 0.02f, mt, z1, cloth), s, left ? "+x" : "-x");
                foreach (float v in new[] { 0.18f, 0.27f })
                {
                    s.Rect("+y", 0, v, 0.02f, v + 0.045f, band);
                    float u = left ? z1 - fold - v - 0.045f : v;
                    s.Rect(left ? "-x" : "+x", u, 0, u + 0.045f, 0.08f, band);
                }
            }
            for (int i = 0; i < heads; i++) // the pillow, plump either side of the head
                foreach (int k in new[] { -1, 1 })
                {
                    float m = x0 + 0.02f + w * (i + 0.5f) / heads;
                    Vector3 P(float x, float y, float z) => new(m + k * x, mt + y, z);
                    s.Hull(PILLOW, P(0.13f, 0, 0.1f), P(0.13f, 0, 0.35f), P(0.3f, 0, 0.09f), P(0.3f, 0, 0.36f), P(0.2f, 0.05f, 0.13f), P(0.2f, 0.05f, 0.32f), P(0.265f, 0.055f, 0.12f), P(0.265f, 0.055f, 0.33f));
                }
        });
    }

    /// <summary>A bed's four posts of steel tube up to <paramref name="top"/>, its head's to <paramref name="head"/>: rubber feet on the floor, collars where they stand on the level below, caps where they end.</summary>
    static void Posts(Sheet s, float top, float x0 = 0.05f, float x1 = 0.95f, float? head = null, bool foot = true, bool cap = true)
    {
        foreach (float x in new[] { x0 + 0.025f, x1 - 0.025f })
            foreach (float z in new[] { 0.025f, 1.975f })
            {
                float end = z < 1 ? head ?? top : top;
                Pipe(s, 1, x, z, 0.025f, 0, 0.04f, foot ? RUBBER : CHROME, 12);
                Pipe(s, 1, x, z, 0.022f, 0.04f, cap ? end - 0.015f : end, FRAME, 12);
                if (cap) s.Frustum(1, x, z, 0.025f, 0.018f, end - 0.015f, end, CHROME, 12);
            }
    }

    /// <summary>A bed's headboard over its mattress, post to post: oak, a panel let into each face.</summary>
    static void Headboard(Sheet s, float mt, float x0, float x1)
    {
        Painted(s, () => s.Box(x0 + 0.04f, mt, 0.008f, x1 - 0.04f, 0.82f, 0.042f, WOOD));
        foreach (string face in new[] { "+z", "-z" }) LetIn(s, face, 0.05f, 0.05f, x1 - x0 - 0.13f, 0.82f - mt - 0.05f, WOOD, OAK, 0.01f);
        s.Box(x0 + 0.04f, 0.82f, 0.002f, x1 - 0.04f, 0.84f, 0.048f, OAK);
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
        if (s.Form == 0) { Posts(s, 0.5f, head: 0.88f); BedLevel(s, 0.5f); Headboard(s, 0.5f, 0.05f, 0.95f); return; }
        int level = s.Form switch { 1 => 0, 2 or 3 => 1, _ => 2 };
        bool top = s.Form >= 3;
        float mt = Tops[level] - level;
        Posts(s, top ? mt + 0.15f : 1f, foot: level == 0, cap: top);
        BedLevel(s, mt);
        foreach (float y in new[] { mt + 0.05f, mt + 0.11f })
        {
            Pipe(s, 0, y, 0.025f, 0.01f, 0.07f, 0.93f);            // the head's rails
            if (top) Pipe(s, 2, 0.075f, y, 0.01f, 0.025f, 1.975f); // and the top level's guard rails, post to post
        }
        for (float y = 0.28f; y < level + 1 && y < Tops[top ? level : 2] - 0.1f; y += 0.3f)
            if (y >= level) Pipe(s, 0, y - level + 0.015f, 1.975f, 0.015f, 0.09f, 0.91f, CHROME); // a rung, foot post to foot post
    }

    /// <summary>A double bed: the bed's frame, wide enough for two, a middle rail on two legs under it.</summary>
    static void DoubleBed(Sheet s, float W, float H, float D)
    {
        Posts(s, 0.5f, 0.25f, 1.75f, 0.88f);
        BedLevel(s, 0.5f, 0.25f, 1.75f, HIDE, CREAM);
        Headboard(s, 0.5f, 0.25f, 1.75f);
        s.Box(0.98f, 0.36f, 0.025f, 1.02f, 0.4f, 1.975f, FRAME);
        foreach (float z in new[] { 0.6f, 1.4f }) Pipe(s, 1, 1f, z, 0.018f, 0, 0.36f);
    }

    // ==================================================================== EATING
    /// <summary>A table: a laminate top in an oak edge, on four tapered steel legs, stouter on a long one, and a flat bar under the top. All solid parts: whoever sits at it is fitted to them.</summary>
    static void Table(Sheet s, float W, float H, float D)
    {
        s.Box(0, 0.71f, 0, W, 0.75f, D, WOOD);
        s.Rect("+y", 0.025f, 0.025f, W - 0.025f, D - 0.025f, CREAM);
        float stout = W < 3 ? 0.016f : 0.026f; // (a long one's legs carry it alone)
        foreach (float x in new[] { 0.07f, W - 0.07f })
            foreach (float z in new[] { 0.07f, D - 0.07f })
            {
                Pipe(s, 1, x, z, stout + 0.004f, 0, 0.03f, RUBBER);
                s.Frustum(1, x, z, stout, stout + 0.012f, 0.03f, 0.71f, FRAME, 8);
            }
        foreach (float z in new[] { 0.06f, D - 0.08f }) s.Box(0.08f, 0.69f, z, W - 0.08f, 0.71f, z + 0.02f, FRAME);
        foreach (float x in new[] { 0.06f, W - 0.08f }) s.Box(x, 0.69f, 0.08f, x + 0.02f, 0.71f, D - 0.08f, FRAME);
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
    /// The sheet's counter(W, D): plinth, cream carcass, slate top; each half metre a drawer over a door, or three drawers, let into its
    /// front with a steel pull each; a sink's steel bowl let into the top, or a range: its oven behind a window, its knobs and its rings.
    /// Joined in a run (counters, sinks and hobs alike), the plinth runs on through each joint: it returns only at the run's ends.
    /// </summary>
    static void CounterUnit(Sheet s, float W, float D, bool sink = false, bool hob = false)
    {
        float z0 = D - 0.6f, zf = D - 0.03f, body = sink ? 0.7f : 0.86f;
        var (minus, plus) = Run(s);
        s.Box(minus ? 0 : 0.03f, 0, z0, plus ? W : W - 0.03f, 0.1f, D - 0.09f, RUBBER);
        Painted(s, () => s.Box(0, 0.1f, z0, W, body, zf, CREAM));
        void Pull(float x, float y, bool across) =>
            Trim(s, () => s.Box(x - (across ? 0.08f : 0.011f), y - (across ? 0.011f : 0.08f), zf - 0.012f, x + (across ? 0.08f : 0.011f), y + (across ? 0.011f : 0.08f), zf + 0.018f, CHROME));
        int n = hob ? 0 : (int)MathF.Round(W * 2);
        for (int i = 0; i < n; i++)
        {
            float x = i * W / n, wide = W / n, mid = x + wide / 2;
            bool drawers = i % 2 == 1 && !sink;
            foreach (var (v0, v1) in drawers ? new[] { (0.03f, 0.27f), (0.31f, 0.55f), (0.59f, 0.73f) } : sink ? new[] { (0.03f, 0.57f) } : new[] { (0.03f, 0.55f), (0.59f, 0.73f) })
            {
                bool door = v1 - v0 > 0.3f;
                s.Plane(0, 0.1f, z0, W, body, zf);
                LetIn(s, "+z", x + 0.03f, v0, x + wide - 0.03f, v1, CREAM, CREAMD);
                Pull(door ? i % 2 == 0 ? x + wide - 0.07f : x + 0.07f : mid, 0.1f + (door ? v1 - 0.13f : (v0 + v1) / 2), !door);
            }
        }
        if (!sink) s.Box(0, 0.86f, z0, W, 0.9f, D, SLATE);
        else
        {
            // a steel bowl let into the top: the carcass's and the top's rings round it, its floor and its walls
            const float a = 0.16f, b = 0.84f, t = 0.025f;
            float back = D - 0.5f, front = D - 0.1f;
            foreach (var (y0, y1, top) in new[] { (0.7f, 0.86f, false), (0.86f, 0.9f, true) })
            {
                s.Coat = !top;
                uint col = top ? SLATE : CREAM;
                s.Box(0, y0, z0, W, y1, back, col); s.Box(0, y0, back, a, y1, front, col); s.Box(b, y0, back, W, y1, front, col);
                s.Box(0, y0, front, W, y1, top ? D : zf, col);
                s.Coat = false;
                if (!top) LetIn(s, "+z", 0.03f, 0.01f, W - 0.03f, 0.13f, CREAM, CREAMD);
            }
            s.Box(a, 0.7f, back, b, 0.725f, front, CHROME);
            s.Box(a, 0.725f, back, b, 0.9f, back + t, CHROME); s.Box(a, 0.725f, front - t, b, 0.9f, front, CHROME);
            s.Box(a, 0.725f, back + t, a + t, 0.9f, front - t, CHROME); s.Box(b - t, 0.725f, back + t, b, 0.9f, front - t, CHROME);
            Trim(s, () => { Pipe(s, 1, 0.5f, D - 0.3f, 0.035f, 0.725f, 0.731f, DARK, 12); Pipe(s, 1, 0.5f, D - 0.3f, 0.02f, 0.725f, 0.737f, RUBBER); });
            Tap(s, 0.5f, 0.9f, D - 0.55f, 0.17f);
        }
        if (!hob) return;
        s.Plane(0, 0.1f, z0, W, 0.86f, zf); // the oven: a dark cavity with two racks behind its window, in a door; its bar; the knobs
        foreach (var (u0, v0, u1, v1) in new[] { (0.06f, 0.05f, 0.94f, 0.058f), (0.06f, 0.592f, 0.94f, 0.6f), (0.06f, 0.058f, 0.068f, 0.592f), (0.932f, 0.058f, 0.94f, 0.592f) }) s.Rect("+z", u0, v0, u1, v1, DARK);
        s.Recess(new Sheet.Hollow("+z", R(0.18f, 0.12f, 0.82f, 0.42f), 0.14f, RUBBER, BOREHOLE)).Rod(true, 0.2f, 0.06f, 0.008f, 0.18f, 0.82f, CHROME).Rod(true, 0.31f, 0.06f, 0.008f, 0.18f, 0.82f, CHROME);
        s.Plane(0, 0.1f, z0, W, 0.86f, zf);
        s.Pane("+z", R(0.18f, 0.12f, 0.82f, 0.42f));
        Trim(s, () =>
        {
            foreach (float x in new[] { 0.16f, 0.82f }) s.Box(x, 0.62f, zf, x + 0.02f, 0.64f, zf + 0.018f, CHROME);
            Pipe(s, 0, 0.63f, zf + 0.017f, 0.011f, 0.12f, 0.88f, CHROME);
            for (int i = 0; i < 5; i++) s.Frustum(2, 0.2f + i * 0.15f, 0.78f, 0.026f, 0.021f, zf, zf + 0.027f, RUBBER, 12);
        });
        s.Plane(0, 0.86f, z0, W, 0.9f, D);
        s.Rect("+y", 0.06f, 0.04f, 0.94f, 0.56f, RUBBER);
        Trim(s, () =>
        {
            foreach (var (cx, cz, r) in new[] { (0.29f, D - 0.43f, 0.085f), (0.71f, D - 0.43f, 0.105f), (0.29f, D - 0.17f, 0.105f), (0.71f, D - 0.17f, 0.085f) })
            {
                Pipe(s, 1, cx, cz, r, 0.9f, 0.906f, DARK, 16); // a hotplate, its raised middle
                Pipe(s, 1, cx, cz, r * 0.5f, 0.9f, 0.912f, SLATE, 12);
            }
        });
    }

    /// <summary>A mixer tap standing at (x, y, z), its spout <paramref name="reach"/> out over the bowl, a lever either side.</summary>
    static void Tap(Sheet s, float x, float y, float z, float reach)
    {
        Pipe(s, 1, x, z, 0.014f, y, y + 0.075f, CHROME);
        Pipe(s, 2, x, y + 0.075f, 0.012f, z - 0.012f, z + reach, CHROME);
        Trim(s, () =>
        {
            Pipe(s, 1, x, z + reach - 0.013f, 0.011f, y + 0.045f, y + 0.075f, CHROME);
            foreach (int k in new[] { -1, 1 })
            {
                Pipe(s, 1, x + k * 0.09f, z, 0.017f, y, y + 0.03f, CHROME);
                s.Box(x + k * 0.09f - 0.03f, y + 0.03f, z - 0.007f, x + k * 0.09f + 0.03f, y + 0.042f, z + 0.007f, CHROME);
            }
        });
    }

    /// <summary>The joined unit where like neighbours sit at -x and in front: top and carcass turn an L along the back and +x walls, a door in each of its two fronts.</summary>
    static void CounterCorner(Sheet s)
    {
        s.Box(0, 0, 0, 1, 0.1f, 0.51f, RUBBER); s.Box(0.49f, 0, 0.51f, 1, 0.1f, 1.0f, RUBBER);
        Painted(s, () => s.Box(0, 0.1f, 0, 1, 0.86f, 0.57f, CREAM));
        LetIn(s, "+z", 0.03f, 0.03f, 0.4f, 0.73f, CREAM, CREAMD);
        Painted(s, () => s.Box(0.43f, 0.1f, 0.57f, 1, 0.86f, 1.0f, CREAM));
        LetIn(s, "-x", 0.03f, 0.03f, 0.4f, 0.73f, CREAM, CREAMD);
        s.Box(0, 0.86f, 0, 1, 0.9f, 0.6f, SLATE); s.Box(0.4f, 0.86f, 0.6f, 1, 0.9f, 1.0f, SLATE);
        Trim(s, () => { s.Box(0.059f, 0.62f, 0.558f, 0.081f, 0.78f, 0.588f, CHROME); s.Box(0.412f, 0.62f, 0.919f, 0.442f, 0.78f, 0.941f, CHROME); });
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

    /// <summary>A console: a steel cabinet, its louvred hatch and a band of buttons let into its front, under a sloped panel of keys, switches and dials; no text, and nothing on it lit.</summary>
    static void Console(Sheet s, float W, float H, float D) => Wall(s, 0.5f, () =>
    {
        s.Box(0.13f, 0, 0.5f, 0.87f, 0.08f, 0.93f, RUBBER);
        s.Box(0.1f, 0.08f, 0.5f, 0.9f, 0.8f, 0.98f, BODY);
        s.Recess(new Sheet.Hollow("+z", R(0.06f, 0.06f, 0.74f, 0.44f), 0.04f, HW, DP)).Louvre(true, 0.06f, 0.08f, 0.74f, 0.42f, 7, DARK);
        var band = s.Recess(new Sheet.Hollow("+z", R(0.06f, 0.5f, 0.74f, 0.66f), 0.025f, HW, DP));
        for (int i = 0; i < 6; i++) band.Disc(0.12f + i * 0.112f, 0.58f, 0.03f, 0.013f, i switch { 0 => RED, 3 => BAND, _ => CREAM });
        s.Prism(new[] { (0.8f, 0.5f), (0.8f, 1.0f), (0.85f, 1.0f), (0.965f, 0.5f) }, 0.1f, 0.9f, BODY);
        s.Prism(new[] { (0.85f, 1.0f), (0.88f, 1.0f), (0.995f, 0.5f), (0.965f, 0.5f) }, 0.1f, 0.9f, DP);
        Vector2 n = Vector2.Normalize(new Vector2(0.5f, 0.115f));
        (float Y, float Z) P(float t, float up) => (0.88f + 0.115f * t + n.X * up, 1.0f - 0.5f * t + n.Y * up);
        void On(float x0, float x1, float t0, float t1, float high, uint col) => s.Prism(new[] { P(t0, 0), P(t1, 0), P(t1, high), P(t0, high) }, x0, x1, col);
        Trim(s, () =>
        {
            for (int row = 0; row < 3; row++)
                for (int i = 0; i < 8; i++)
                    On(0.175f + i * 0.05f, 0.205f + i * 0.05f, 0.14f + row * 0.1f, 0.19f + row * 0.1f, 0.007f, (row * 3 + i) % 7 == 0 ? BAND : CREAM); // the keys
            for (int i = 0; i < 4; i++) // sliders, each in its slot
            {
                float x = 0.64f + i * 0.055f, t = 0.2f + (i * 7 % 4) * 0.04f;
                On(x - 0.004f, x + 0.004f, 0.14f, 0.4f, 0.006f, CHROME);
                On(x - 0.014f, x + 0.014f, t, t + 0.04f, 0.014f, TEAL);
            }
            for (int i = 0; i < 3; i++) // dials, each needle its own way
            {
                float x = 0.19f + i * 0.17f;
                On(x, x + 0.13f, 0.5f, 0.76f, 0.006f, CHROME);
                On(x + 0.012f, x + 0.118f, 0.525f, 0.735f, 0.012f, CREAM);
                On(x + 0.04f + i * 0.02f, x + 0.046f + i * 0.02f, 0.55f, 0.71f, 0.018f, RED);
            }
            for (int i = 0; i < 4; i++) On(0.72f + i % 2 * 0.06f, 0.75f + i % 2 * 0.06f, 0.52f + i / 2 * 0.13f, 0.59f + i / 2 * 0.13f, 0.008f, i == 1 ? RED : CHROME);
        });
    });

    /// <summary>
    /// A wall screen, 0.045 proud of its wall, centre 1.4: joined side by side into one bank, one panel with a frame only round the
    /// outside. Pictograms and graphs, no text.
    /// </summary>
    static void Screen(Sheet s, float W, float H, float D)
    {
        var (minus, plus) = Run(s);
        float y0 = H < 2 ? 0.02f : 0.92f, y1 = y0 + 0.96f; // (the low one is the same screen, a metre further down)
        s.Box(minus ? 0 : 0.02f, y0, 0, plus ? 1 : 0.98f, y1, 0.035f, PANE);
        s.Plane(0.02f, y0, 0, 0.98f, y1, 0.035f); // the sheet's panel face: its pictures measured from it
        if (plus) s.Rect("+z", 0.956f, 0.02f, 0.98f, y1 - y0 - 0.02f, HB); // the joint with the next screen, its half on each
        if (minus) s.Rect("+z", -0.02f, 0.02f, -0.016f, y1 - y0 - 0.02f, HB);
        const float u = 0.04f;
        float[] bars = { 0.18f, 0.32f, 0.24f, 0.42f, 0.3f };
        for (int k = 0; k < bars.Length; k++) s.Rect("+z", u + 0.06f + k * 0.08f, 0.1f, u + 0.11f + k * 0.08f, 0.1f + bars[k], CYN, true);
        s.Decal("+z", new[] { (u + 0.5f, 0.12f), (u + 0.62f, 0.3f), (u + 0.72f, 0.22f), (u + 0.86f, 0.5f), (u + 0.86f, 0.54f), (u + 0.72f, 0.27f), (u + 0.62f, 0.35f), (u + 0.5f, 0.17f) }, BAND, true);
        s.Decal("+z", s.Disc("+z", u + 0.25f, 0.72f, 0.11f), GRN, true);
        s.Decal("+z", s.Disc("+z", u + 0.25f, 0.72f, 0.05f), PANE);
        s.Rect("+z", u + 0.5f, 0.66f, u + 0.82f, 0.7f, SOFT, true);
        s.Rect("+z", u + 0.5f, 0.75f, u + 0.72f, 0.79f, SOFT, true);
        s.Box(0, y0 - 0.02f, 0, 1, y0, 0.045f, HB);
        s.Box(0, y1, 0, 1, y1 + 0.02f, 0.045f, HB);
        if (!minus) s.Box(0, y0, 0, 0.02f, y1, 0.045f, HB);
        if (!plus) s.Box(0.98f, y0, 0, 1, y1, 0.045f, HB);
    }

    // ==================================================================== WASHING
    /// <summary>A toilet: a ceramic pan and cistern, its seat down and its lid up, its cistern's back on the wall it hangs on.</summary>
    static void Toilet(Sheet s, float W, float H, float D) => Wall(s, 0.285f, () =>
    {
        // A round-fronted outline (x, z) out to rx either side and to the front, its back straight.
        static (float X, float Z)[] Round(float rx, float back, float front)
        {
            var at = new List<(float, float)> { (0.5f + rx, back), (0.5f - rx, back) };
            float mid = front - rx * 1.25f;
            for (int i = 0; i <= 12; i++) at.Add((0.5f - rx * MathF.Cos(MathF.PI * i / 12), mid + (front - mid) * MathF.Sin(MathF.PI * i / 12)));
            return at.ToArray();
        }
        static Vector3[] Between((float X, float Z)[] low, float y0, (float X, float Z)[] high, float y1) =>
            low.Select(p => new Vector3(p.X, y0, p.Z)).Concat(high.Select(p => new Vector3(p.X, y1, p.Z))).ToArray();
        Painted(s, () =>
        {
            s.Box(0.38f, 0, 0.3f, 0.62f, 0.4f, 0.48f, CERAMIC);
            s.Box(0.3f, 0.4f, 0.3f, 0.7f, 0.72f, 0.48f, CERAMIC);
            s.Hull(CERAMIC, Between(Round(0.13f, 0.48f, 0.86f), 0, Round(0.105f, 0.48f, 0.82f), 0.14f));
            s.Hull(CERAMIC, Between(Round(0.105f, 0.48f, 0.82f), 0.14f, Round(0.175f, 0.48f, 0.96f), 0.25f));
            s.Hull(CERAMIC, Between(Round(0.175f, 0.48f, 0.96f), 0.25f, Round(0.19f, 0.48f, 0.985f), 0.37f));
            s.Box(0.285f, 0.72f, 0.285f, 0.715f, 0.75f, 0.485f, CERAMIC);
        });
        Trim(s, () => Pipe(s, 1, 0.5f, 0.385f, 0.03f, 0.75f, 0.757f, CHROME, 12));
        s.Plane(0.3f, 0.2f, 0.48f, 0.7f, 0.37f, 1.0f);
        (float U, float V)[] Up((float X, float Z)[] at) => at.Select(p => (p.X - 0.3f, 1.0f - p.Z)).ToArray();
        s.Rim("+y", Up(Round(0.13f, 0.58f, 0.925f)), Up(Round(0.2f, 0.51f, 1.0f)), 0.03f, WOOD);
        s.Recess(new Sheet.Hollow("+y", Up(Round(0.13f, 0.58f, 0.925f)), 0.11f, CERAMIC, WATER));
        s.Hull(WOOD, new[] { 0.48f, 0.5f }.SelectMany(z => Round(0.19f, 0.4f, 0.715f).Select(p => new Vector3(p.X, p.Z, z))).ToArray()); // the lid, up
    });

    /// <summary>A ceramic basin hung on its wall, its trap under it; like neighbours join into one trough, its side walls only at the ends, a tap and a drain a unit.</summary>
    static void Basin(Sheet s, float W, float H, float D) => Wall(s, 0.55f, () =>
    {
        var (minus, plus) = Run(s);
        float x0 = minus ? 0 : 0.225f, x1 = plus ? 1 : 0.775f;
        Painted(s, () =>
        {
            s.Box(x0, 0.66f, 0.55f, x1, 0.7f, 1.0f, CERAMIC);
            s.Box(x0, 0.7f, 0.55f, x1, 0.85f, 0.64f, CERAMIC); s.Box(x0, 0.7f, 0.96f, x1, 0.85f, 1.0f, CERAMIC);
            if (!minus) s.Box(0.225f, 0.7f, 0.64f, 0.265f, 0.85f, 0.96f, CERAMIC);
            if (!plus) s.Box(0.735f, 0.7f, 0.64f, 0.775f, 0.85f, 0.96f, CERAMIC);
            // its belly, drawn in under it
            s.Hull(CERAMIC, new Vector3(x0, 0.66f, 0.55f), new(x1, 0.66f, 0.55f), new(x0, 0.66f, 0.98f), new(x1, 0.66f, 0.98f),
                new(minus ? 0 : 0.33f, 0.58f, 0.55f), new(plus ? 1 : 0.67f, 0.58f, 0.55f), new(minus ? 0 : 0.33f, 0.58f, 0.88f), new(plus ? 1 : 0.67f, 0.58f, 0.88f));
        });
        Pipe(s, 1, 0.5f, 0.78f, 0.02f, 0.42f, 0.58f, CHROME);
        Pipe(s, 2, 0.5f, 0.44f, 0.018f, 0.55f, 0.8f, CHROME);
        Trim(s, () => { Pipe(s, 1, 0.5f, 0.8f, 0.03f, 0.7f, 0.706f, CHROME, 12); Pipe(s, 1, 0.5f, 0.8f, 0.017f, 0.7f, 0.712f, RUBBER); Pipe(s, 1, 0.5f, 0.78f, 0.03f, 0.49f, 0.52f, CHROME); });
        Tap(s, 0.5f, 0.85f, 0.595f, 0.16f);
    });

    /// <summary>
    /// Where a shower's water comes from and lands, sheet metres: the middle of its rose's face (across from the left, up, out from the back wall), how
    /// far round it the water starts, and its tray's floor. The look is drawn from these, so its water comes from its head whatever the look.
    /// </summary>
    public const float ShowerRoseX = 1.0f, ShowerRoseY = 2.115f, ShowerRoseZ = 0.45f, ShowerRoseWide = 0.085f, ShowerTray = 0.06f;

    /// <summary>
    /// A shower stall, 2 by 2: tray and its drain, tiled back and side walls, top rails and a corner post; glass in front and at the side, the
    /// front's half by the post a door leaf (stepped through, so drawn on the frame's face, not solid), its hinge line; mixer, pipe, arm and rose.
    /// </summary>
    static void Shower(Sheet s, float W, float H, float D)
    {
        void Tiles(string face, float wide)
        {
            foreach (var (from, v) in new[] { (0.2f, 1.2f), (0.4f, 1.4f) }) // a chequered band, waist to shoulder
                for (float u = from; u < wide - 0.05f; u += 0.4f) s.Rect(face, u, v, MathF.Min(u + 0.2f, wide), v + 0.2f, TEAL);
            for (float v = 0.4f; v < 2.2f; v += 0.4f) s.Rect(face, 0, v - 0.004f, wide, v + 0.004f, GROUT);
            for (float u = 0.4f; u < wide - 0.05f; u += 0.4f) s.Rect(face, u - 0.004f, 0, u + 0.004f, 2.24f, GROUT);
        }
        Painted(s, () => s.Box(0, 0, 0, 2, ShowerTray, 2, CERAMIC));
        s.Recess(new Sheet.Hollow("+y", s.Disc("+y", 1.0f, 1.0f, 0.09f), 0.03f, CHROME, BOREHOLE)).Pad(0.91f, 0.99f, 1.09f, 1.01f, 0.018f, CHROME).Pad(0.99f, 1.01f, 1.01f, 1.08f, 0.018f, CHROME).Pad(0.99f, 0.92f, 1.01f, 0.99f, 0.018f, CHROME);
        Painted(s, () => s.Box(0, 0.06f, 0, 2, 2.3f, 0.04f, CERAMIC)); Tiles("+z", 2);
        Painted(s, () => s.Box(0, 0.06f, 0.04f, 0.04f, 2.3f, 1.995f, CERAMIC)); Tiles("+x", 1.955f);
        s.Box(0.04f, 2.26f, 1.955f, 1.955f, 2.3f, 1.995f, FRAME); s.Box(1.955f, 2.26f, 0.04f, 1.995f, 2.3f, 1.955f, FRAME);
        s.Box(1.955f, 0.06f, 1.955f, 1.995f, 2.3f, 1.995f, FRAME);
        s.Box(1.955f, 0.06f, 0.04f, 1.995f, 0.1f, 1.955f, FRAME);
        s.Box(1.975f, 0.1f, 0.04f, 1.995f, 2.22f, 1.955f, LidGlass);                                // the side's glass
        s.Box(0.04f, 0.06f, 1.955f, 1.955f, 0.1f, 1.995f, FRAME);
        s.Box(0.04f, 0.1f, 1.975f, 0.99f, 2.22f, 1.995f, LidGlass);                                 // the front's fixed glass
        s.Plane(0.04f, 0.06f, 1.955f, 1.955f, 0.1f, 1.995f);
        s.Rect("+z", 0.97f, 0.04f, 1.915f, 2.16f, LidGlass);                                         // the door leaf
        s.Rect("+z", 0.95f, 0.04f, 0.97f, 2.16f, FRAME);
        s.Box(0.88f, 1.02f, 0.04f, 1.12f, 1.1f, 0.1f, CHROME);                                      // the mixer, a knob at each end
        Pipe(s, 1, 1.0f, 0.07f, 0.016f, 1.1f, 2.2f, CHROME); s.Box(0.98f, 2.2f, 0.04f, 1.02f, 2.24f, 0.5f, CHROME);
        s.Frustum(1, ShowerRoseX, ShowerRoseZ, 0.1f, 0.03f, ShowerRoseY + 0.005f, 2.2f, CHROME, 12);
        Trim(s, () =>
        {
            foreach (var (x0, x1) in new[] { (0.83f, 0.88f), (1.12f, 1.17f) }) Pipe(s, 0, 1.06f, 0.07f, 0.025f, x0, x1, RUBBER, 8);
            foreach (float y in new[] { 1.45f, 1.85f }) s.Box(0.975f, y, 0.04f, 1.025f, y + 0.02f, 0.09f, CHROME); // the pipe's clips
            Pipe(s, 1, ShowerRoseX, ShowerRoseZ, ShowerRoseWide, ShowerRoseY, ShowerRoseY + 0.005f, RUBBER, 12);
        });
    }

    /// <summary>A bath: an enamel tub with a rolled rim, its back sloped to lie against, panels let into its sides; its tap, drain and overflow at the foot.</summary>
    static void Bath(Sheet s, float W, float H, float D)
    {
        const float a = 0.125f, b = 0.875f, z0 = 0.3f, z1 = 1.99f, rim = 0.51f;
        Painted(s, () =>
        {
            s.Box(a, 0, z0, b, 0.08f, z1, CERAMIC);
            s.Box(a, 0.08f, z0, b, rim, 0.38f, CERAMIC); s.Box(a, 0.08f, 1.91f, b, rim, z1, CERAMIC);
            s.Box(a, 0.08f, 0.38f, 0.185f, rim, 1.91f, CERAMIC);
        });
        LetIn(s, "-x", 0.06f, 0.05f, 0.74f, 0.36f, TEAL, GROUT); LetIn(s, "-x", 0.8f, 0.05f, 1.48f, 0.36f, TEAL, GROUT);
        Painted(s, () => s.Box(0.815f, 0.08f, 0.38f, b, rim, 1.91f, CERAMIC));
        LetIn(s, "+x", 0.05f, 0.05f, 0.73f, 0.36f, TEAL, GROUT); LetIn(s, "+x", 0.79f, 0.05f, 1.47f, 0.36f, TEAL, GROUT);
        Painted(s, () =>
        {
            s.Box(0.11f, rim, 0.285f, 0.89f, 0.55f, 0.38f, CERAMIC); s.Box(0.11f, rim, 1.91f, 0.89f, 0.55f, 2.0f, CERAMIC);
            s.Box(0.11f, rim, 0.38f, 0.185f, 0.55f, 1.91f, CERAMIC); s.Box(0.815f, rim, 0.38f, 0.89f, 0.55f, 1.91f, CERAMIC);
            s.Prism(new[] { (0.08f, 0.38f), (0.5f, 0.38f), (0.08f, 0.66f) }, 0.185f, 0.815f, CERAMIC);
        });
        Trim(s, () => { Pipe(s, 1, 0.5f, 1.7f, 0.032f, 0.08f, 0.086f, CHROME, 12); Pipe(s, 1, 0.5f, 1.7f, 0.018f, 0.08f, 0.092f, RUBBER); Pipe(s, 2, 0.5f, 0.42f, 0.03f, 1.9f, 1.91f, CHROME, 12); });
        Pipe(s, 1, 0.5f, 1.955f, 0.016f, 0.55f, 0.65f, CHROME); Pipe(s, 2, 0.5f, 0.65f, 0.014f, 1.78f, 1.97f, CHROME);
        Trim(s, () =>
        {
            Pipe(s, 1, 0.5f, 1.794f, 0.012f, 0.62f, 0.65f, CHROME);
            foreach (float x in new[] { 0.37f, 0.63f }) { Pipe(s, 1, x, 1.955f, 0.02f, 0.55f, 0.585f, CHROME); s.Box(x - 0.035f, 0.585f, 1.947f, x + 0.035f, 0.599f, 1.963f, CHROME); }
        });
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
        var (minus, plus) = Run(s);
        float x0 = minus ? 0 : 0.05f;
        s.Box(x0, 0, 0.45f, plus ? 1 : 0.95f, 1.9f, 0.45f + LockerFace, BODY);
        if (plus) s.Rect("+z", 0.992f - x0, 0, 1 - x0, 1.9f, DARK);
        if (minus) s.Rect("+z", 0, 0, 0.008f, 1.9f, DARK);
        for (int k = 0; k < 3; k++) s.Recess(new Sheet.Hollow("+z", R(0.15f - x0, 1.55f + k * 0.08f, 0.6f - x0, 1.58f + k * 0.08f), 0.015f, DARK, DARK));
        var cup = s.Recess(new Sheet.Hollow("+z", R(0.705f - x0, 0.92f, 0.795f - x0, 1.18f), 0.03f, DARK, DARK));
        cup.Stand(R(0.735f - x0, 0.95f, 0.765f - x0, 1.15f), FRAME);
        foreach (var (u, v, w, h) in new[] { (LockerLampU, LockerLampV, 0.04f, 0.025f), (LockerMarksU, LockerMarksV, 0.1f, 0.04f) })
        {
            // At the same place on every door, joined or not: the game draws on them there (LockerFace).
            s.Display(u - w, v - h, u + w, v + h);
        }
    });

    /// <summary>A cabinet: an oak bedside chest on four short legs, two drawers standing proud of its front, a knob on each.</summary>
    static void Cabinet(Sheet s, float W, float H, float D) => Wall(s, 0.5f, () =>
    {
        foreach (float x in new[] { 0.3f, 0.7f })
            foreach (float z in new[] { 0.53f, 0.925f }) s.Frustum(1, x, z, 0.013f, 0.022f, 0, 0.1f, OAK, 8);
        Painted(s, () => s.Box(0.27f, 0.1f, 0.5f, 0.73f, 0.51f, 0.955f, OAK));
        s.Box(0.25f, 0.51f, 0.5f, 0.75f, 0.55f, 1.0f, WOOD);
        foreach (float y in new[] { 0.12f, 0.312f })
        {
            Trim(s, () => Painted(s, () => s.Box(0.295f, y, 0.955f, 0.705f, y + 0.17f, 0.975f, WOOD)));
            Trim(s, () => { s.Frustum(2, 0.5f, y + 0.085f, 0.011f, 0.018f, 0.975f, 0.998f, CHROME, 12); });
        }
    });

    /// <summary>A footlocker: a painted steel trunk, panels pressed into its sides, its lid's edge lapping over, two latches, a hasp with no lock, corners and a handle at each end.</summary>
    static void Chest(Sheet s, float W, float H, float D) => Wall(s, 0.55f, () =>
    {
        Painted(s, () => s.Box(0.1f, 0, 0.56f, 0.9f, 0.37f, 0.97f, OLIVE));
        foreach (string face in new[] { "+z", "-z" })
            for (int i = 0; i < 2; i++) LetIn(s, face, 0.07f + i * 0.35f, 0.05f, 0.38f + i * 0.35f, 0.27f, OLIVE, DARK);
        Painted(s, () => s.Box(0.09f, 0.37f, 0.55f, 0.91f, 0.45f, 0.98f, OLIVE));
        for (int i = 0; i < 3; i++) LetIn(s, "+y", 0.05f + i * 0.25f, 0.06f, 0.27f + i * 0.25f, 0.37f, OLIVE, DARK, 0.008f);
        Trim(s, () =>
        {
            foreach (float x in new[] { 0.25f, 0.69f }) { s.Box(x, 0.395f, 0.98f, x + 0.06f, 0.435f, 0.995f, CHROME); s.Box(x + 0.01f, 0.3f, 0.97f, x + 0.05f, 0.395f, 0.99f, CHROME); }
            s.Box(0.47f, 0.3f, 0.97f, 0.53f, 0.43f, 0.998f, BAND);
            foreach (float x in new[] { 0.1f, 0.86f }) foreach (float z in new[] { 0.97f, 0.55f }) s.Box(x, 0, z, x + 0.04f, 0.06f, z + 0.01f, CHROME); // corner plates
        });
        foreach (int k in new[] { 0, 1 })
        {
            float x0 = k == 0 ? 0.06f : 0.9f;
            s.Box(x0, 0.27f, 0.66f, x0 + 0.04f, 0.3f, 0.69f, DARK); s.Box(x0, 0.27f, 0.84f, x0 + 0.04f, 0.3f, 0.87f, DARK);
            Pipe(s, 2, k == 0 ? 0.072f : 0.928f, 0.262f, 0.01f, 0.65f, 0.88f, CHROME);
        }
    });

    /// <summary>A shelf, oak boards on steel ends, top board within reach; like neighbours join into one range, ends only at its ends. Books with blank spines, and a box or two.</summary>
    static void Shelf(Sheet s, float W, float H, float D) => Wall(s, 0.6f, () =>
    {
        var (minus, plus) = Run(s);
        if (!minus) { s.Box(0.05f, 0, 0.6f, 0.08f, 1.9f, 1.0f, FRAME); LetIn(s, "-x", 0.04f, 0.1f, 0.36f, 1.8f, SOFT, DARK, 0.008f); }
        if (!plus) { s.Box(0.92f, 0, 0.6f, 0.95f, 1.9f, 1.0f, FRAME); LetIn(s, "+x", 0.04f, 0.1f, 0.36f, 1.8f, SOFT, DARK, 0.008f); }
        float x0 = minus ? 0 : 0.08f, x1 = plus ? 1 : 0.92f;
        Painted(s, () => s.Box(x0, 0, 0.6f, x1, 1.9f, 0.62f, CREAM));
        foreach (var (y0, y1) in new[] { (0f, 0.06f), (0.45f, 0.48f), (0.9f, 0.93f), (1.35f, 1.38f), (1.78f, 1.82f) }) { s.Box(x0, y0, 0.62f, x1, y1, 0.98f, WOOD); s.Rect("+z", 0, 0, x1 - x0, 0.008f, OAK); }
        var rnd = new Random(7 + s.Form);
        float[] widths = { 0.03f, 0.04f, 0.05f, 0.06f }, heights = { 0.2f, 0.24f, 0.27f, 0.3f }, fronts = { 0.95f, 0.94f };
        uint[] cols = { HIDE, CLOTH, CREAM, 0x2b3a67, OLIVE, 0x6b2737 };
        s.Fine = true; // books are fine detail on their boards
        foreach (float yb in new[] { 0.06f, 0.48f, 0.93f, 1.38f })
        {
            float from = yb < 1 ? 0.1f : 0.6f;
            if (yb is > 0.9f and < 1f or < 0.1f) // a box at one end of the row
            {
                Against(s.Box(0.1f, yb, 0.68f, 0.38f, yb + 0.22f, 0.95f, yb < 0.1f ? OLIVE : CLAY), s, "-y");
                s.Box(0.19f, yb + 0.13f, 0.95f, 0.29f, yb + 0.16f, 0.965f, CHROME);
                from = 0.46f;
            }
            for (float x = from; x < 0.8f;)
            {
                float w = widths[rnd.Next(4)], h = heights[rnd.Next(4)], zf = fronts[rnd.Next(2)];
                uint col = cols[rnd.Next(cols.Length)];
                if (x + w > 0.9f) break;
                Against(s.Box(x, yb, zf - 0.24f, x + w, yb + h, zf, col), s, "-y");
                foreach (float v in new[] { 0.12f, 0.8f }) s.Rect("+z", 0, h * v, w, h * v + 0.012f, col == CREAM ? HIDE : BAND); // bands on a blank spine
                x += w + (rnd.NextDouble() < 0.15 ? 0.08f : 0);
            }
        }
        s.Fine = false;
    });

    // ==================================================================== SITTING
    /// <summary>A dining chair: steel tube legs, a padded seat and back, each on an oak shell. Every standing piece is a solid part: a sitter is fitted to them, one box each.</summary>
    static void Seat(Sheet s, float W, float H, float D)
    {
        foreach (float x in new[] { 0.297f, 0.703f })
        {
            Pipe(s, 1, x, 0.52f, 0.02f, 0, 0.9f); Pipe(s, 1, x, 0.95f, 0.018f, 0, 0.41f);
            s.Box(x - 0.01f, 0.36f, 0.53f, x + 0.01f, 0.38f, 0.94f, FRAME);
        }
        s.Box(0.275f, 0.41f, 0.54f, 0.725f, 0.45f, 0.97f, HIDE);
        foreach (string face in new[] { "+z", "-z", "+x", "-x" }) s.Rect(face, 0, 0, face[1] == 'z' ? 0.45f : 0.43f, 0.014f, WOOD);
        foreach (float u in new[] { 0.14f, 0.3f }) s.Rect("+y", u, 0.03f, u + 0.008f, 0.4f, HIDED);
        s.Box(0.315f, 0.55f, 0.505f, 0.685f, 0.88f, 0.535f, HIDE);
        foreach (float u in new[] { 0.1f, 0.26f }) s.Rect("+z", u, 0.02f, u + 0.008f, 0.31f, HIDED);
        s.Rect("-z", 0.012f, 0.012f, 0.358f, 0.318f, WOOD);
    }

    /// <summary>
    /// A bench, seat 0.45, 0.5 deep, of oak slats; like neighbours join into one seat, its arms only at the run's ends (a steel end and an
    /// oak rest) and a leg at each joint. Its ends are solid parts, as a chair's.
    /// </summary>
    static void Bench(Sheet s, float W, float H, float D)
    {
        var (minus, plus) = Run(s);
        float x0 = minus ? 0 : 0.10f, x1 = plus ? 1 : 0.90f;
        s.Box(x0, 0.40f, 0.5f, x1, 0.45f, 1.0f, WOOD);
        for (int i = 1; i < 5; i++) s.Rect("+y", 0, i * 0.1f - 0.005f, x1 - x0, i * 0.1f + 0.005f, OAK);
        s.Rect("+z", 0, 0, x1 - x0, 0.012f, OAK);
        foreach (var (end, x) in new[] { (!minus, 0.04f), (!plus, 0.90f) })
        {
            if (!end) continue;
            s.Box(x, 0, 0.5f, x + 0.06f, 0.62f, 1.0f, FRAME);
            s.Box(x, 0.62f, 0.5f, x + 0.06f, 0.65f, 1.0f, WOOD);
        }
        if (minus) s.Box(0, 0, 0.55f, 0.02f, 0.40f, 0.95f, FRAME);
        if (plus) s.Box(0.98f, 0, 0.55f, 1, 0.40f, 0.95f, FRAME);
    }

    // ==================================================================== GALLEY DEVICES (galley_sheet.py: high tech)
    const uint SHELL = 0xc3c9d1, SEAM = 0x8f97a3, LIT = 0xe6f3ff;

    /// <summary>The sheet's pictograms on the last box's front: a bowl, a drop. No text.</summary>
    static void Pictos(Sheet s, float u0, float v0)
    {
        s.Decal("+z", new[] { (u0, v0 + 0.08f), (u0 + 0.14f, v0 + 0.08f), (u0 + 0.11f, v0 + 0.01f), (u0 + 0.03f, v0 + 0.01f) }, DARK);
        s.Decal("+z", s.Disc("+z", u0 + 0.22f, v0 + 0.045f, 0.03f, 12), DARK);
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
        s.Recess(new Sheet.Hollow("+z", R(0.1f, 0.05f, W - 0.1f, 0.13f), 0.04f, SEAM, HB)).Louvre(false, 0.1f, 0.05f, W - 0.1f, 0.13f, (int)W * 12, SEAM); // its air, at the foot
        for (int i = 0; i < W; i++) LetIn(s, "+z", i + 0.1f, 0.19f, i + 0.9f, 0.9f, SHELL, SEAM);
        if (W > 1) s.Rect("+z", 0.995f, 0.16f, 1.005f, b0 - 0.04f, SEAM);
        s.Box(0, b1, 0, W, 2.0f, deep, SHELL);                                 // upper body
        LitEdges(s, W, 2.0f - b1 - 0.02f);
        s.Rect("+z", 0.02f, 2.0f - b1 - 0.05f, W - 0.02f, 2.0f - b1 - 0.02f, LIT, true);
        Pictos(s, 0.2f, 0.1f);
        s.Recess(new Sheet.Hollow("+z", R(0.1f, 0.27f, W - 0.1f, 0.62f), 0.04f, SEAM, HB)).Louvre(true, 0.1f, 0.27f, W - 0.1f, 0.62f, 8, SEAM); // and over the bay
        s.Box(0, b0, 0, x0, b1, deep, SHELL); s.Box(x1, b0, 0, W, b1, deep, SHELL); // bay cheeks
        s.Box(x0, b0, 0, x1, b1, deep - bd, DARK);                              // bay back: a closed-back recess
        s.Moving = PartMotion.Pulse(0.8f);
        s.Box(x0 + 0.05f, b1 - 0.025f, deep - bd + 0.04f, x1 - 0.05f, b1, deep - 0.06f, VIO, glow: true); // bay light, in its roof
        s.Moving = PartMotion.Slide(s.Vector(0, 0.02f, 0), 0.9f, 0);
        s.Box(x0, b1 - 0.07f, deep - 0.03f, x1, b1 - 0.025f, deep - 0.01f, VIO); // bay door's lip, sliding up into the roof
        s.Moving = null;
        for (int k = 0; k < W; k++)                                            // food delivered, on the bay floor
            s.Frustum(1, W == 1 ? 0.5f : 0.55f + k * 0.9f, deep - 0.16f, 0.08f, 0.1f, b0, b0 + 0.05f, CREAM, 14);
    }

    /// <summary>Refrigeration, 1×2×1: a sealed tall unit 0.6 deep, flush with the counters' fronts; its door (the leaf: gone while open) opened by hand.</summary>
    static void Refrigeration(Sheet s, float W, float H, float D)
    {
        s.Box(0, 0, 0, 1, 2.0f, 0.57f, SHELL);
        Larder(s, 0.1f, 1.92f, 4);
        s.Leaf = true;
        s.Box(0, 0, 0.57f, 1, 2.0f, 0.6f, SHELL);                              // the door, the unit's whole front
        LitEdges(s, 1, 2.0f);
        s.Rect("+z", 0.08f, 0.06f, 0.92f, 0.1f, DARK);
        s.Rect("+z", 0.08f, 1.2f, 0.92f, 1.21f, SEAM);
        LetIn(s, "+z", 0.1f, 0.16f, 0.74f, 1.14f, SHELL, SEAM); LetIn(s, "+z", 0.1f, 1.27f, 0.74f, 1.64f, SHELL, SEAM);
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
        Larder(s, 0.05f, 0.7f, 2);
        s.Leaf = true;
        s.Box(0, 0.1f, 0.54f, 1, 0.86f, 0.57f, SHELL);                         // the door
        LitEdges(s, 1, 0.76f);
        Pictos(s, 0.2f, 0.62f);
        s.Rect("+z", 0.12f, 0.5f, 0.88f, 0.55f, VIO);
        LetIn(s, "+z", 0.1f, 0.07f, 0.9f, 0.45f, SHELL, SEAM);
        s.Leaf = false;
        s.Box(0, 0.86f, 0, 1, 0.9f, 0.6f, SLATE);
    }

    /// <summary>What an open cold store's door shows, let into the last box's front from <paramref name="v0"/> to <paramref name="v1"/>: lit from its top, its shelves and the food on them.</summary>
    static void Larder(Sheet s, float v0, float v1, int shelves)
    {
        const float a = 0.08f, b = 0.92f, deep = 0.42f;
        var cold = s.Recess(new Sheet.Hollow("+z", R(a, v0, b, v1), deep, WHT, WHT));
        cold.Inlay(R(0.3f, v1 - 0.05f, 0.7f, v1 - 0.025f), LIT, true);
        float step = (v1 - v0) / shelves;
        uint[] food = { LEAFL, HIDE, BAND, CREAM, RED, TEAL };
        for (int i = 0; i < shelves; i++)
        {
            float v = v0 + i * step;
            if (i > 0) cold.Pad(a, v, b, v + 0.015f, deep - 0.04f, GLASS);
            for (int k = 0; k < 4; k++)
            {
                float u = a + 0.03f + k * 0.2f, foot = i > 0 ? v + 0.015f : v;
                if ((i * 3 + k) % 4 != 3) cold.Pad(u, foot, u + 0.1f + (i + k) % 3 * 0.03f, foot + step * (0.35f + (i + 2 * k) % 3 * 0.12f), 0.2f + (i + k) % 3 * 0.06f, food[(i * 2 + k) % food.Length]);
            }
        }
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
        Trim(s, () =>
        {
            for (int i = 0; i < 8; i++) // ribs up the column, foot to flare
            {
                float a = MathF.Tau * (i + 0.5f) / 8;
                Vector3 outward = new(MathF.Cos(a), 0, MathF.Sin(a)), along = new(-outward.Z, 0, outward.X), mid = new(cx, 0, cz);
                var rib = new List<Vector3>();
                foreach (var (r, y) in new[] { (0.85f, 0.08f), (0.91f, 0.08f), (0.66f, 0.78f), (0.715f, 0.78f) })
                    foreach (int k in new[] { -1, 1 }) rib.Add(mid + outward * r + along * (k * 0.035f) + Vector3.UnitY * y);
                s.Hull(glass, rib.ToArray());
            }
        });
    }

    // ==================================================================== MEDICAL
    /// <summary>A hospital bed on castors: the bed's frame raised, boards at its head and foot against the mattress, a guard rail along one side.</summary>
    static void MedBed(Sheet s, float W, float H, float D)
    {
        foreach (float x in new[] { 0.075f, 0.925f })
            foreach (var (z, wheel, top) in new[] { (0.025f, 0.05f, 0.95f), (1.975f, 1.95f, 0.8f) })
            {
                Pipe(s, 0, 0.05f, wheel, 0.05f, x - 0.015f, x + 0.015f, RUBBER, 12);
                Pipe(s, 1, x, z, 0.022f, 0.08f, top, FRAME, 12);
            }
        Trim(s, () => { foreach (float x in new[] { 0.055f, 0.94f }) foreach (float z in new[] { 0.05f, 1.95f }) Pipe(s, 0, 0.05f, z, 0.018f, x, x + 0.005f, CHROME); });
        BedLevel(s, 0.7f, cloth: 0x9cc4c8, band: CREAM);
        foreach (var (z0, z1, top, face) in new[] { (0.01f, 0.05f, 0.93f, "-z"), (1.95f, 1.99f, 0.78f, "+z") })
        {
            Painted(s, () => s.Box(0.09f, 0.48f, z0, 0.91f, top, z1, CREAM));
            LetIn(s, face, 0.06f, 0.06f, 0.76f, top - 0.54f, TEAL, CREAMD);
        }
        foreach (float z in new[] { 0.5f, 1.0f, 1.5f }) Pipe(s, 1, 0.06f, z, 0.01f, 0.6f, 0.88f, CHROME);
        foreach (float y in new[] { 0.8f, 0.88f }) Pipe(s, 2, 0.06f, y, 0.01f, 0.45f, 1.55f, CHROME);
    }

    /// <summary>A drip stand: five feet on castors, a steel pole, two bags on its crossbar and their lines down to a pump clamped to the pole.</summary>
    static void MedStand(Sheet s, float W, float H, float D) => Wall(s, 0.46f, () =>
    {
        const float cx = 0.5f, cz = 0.7f;
        for (int i = 0; i < 5; i++)
        {
            float a = MathF.PI / 2 + MathF.Tau * i / 5;
            Vector3 outward = new(MathF.Cos(a), 0, MathF.Sin(a)), along = new(-outward.Z, 0, outward.X), mid = new(cx, 0, cz);
            var leg = new List<Vector3>();
            foreach (var (r, y0, y1, w) in new[] { (0.02f, 0.05f, 0.1f, 0.018f), (0.26f, 0.035f, 0.055f, 0.012f) })
                foreach (int k in new[] { -1, 1 }) foreach (float y in new[] { y0, y1 }) leg.Add(mid + outward * r + along * (k * w) + Vector3.UnitY * y);
            s.Hull(FRAME, leg.ToArray());
            Pipe(s, 1, cx + outward.X * 0.245f, cz + outward.Z * 0.245f, 0.02f, 0, 0.04f, RUBBER);
        }
        s.Frustum(1, cx, cz, 0.045f, 0.03f, 0.05f, 0.13f, FRAME, 12);
        Pipe(s, 1, cx, cz, 0.015f, 0.13f, 1.86f, CHROME);
        s.Box(0.35f, 1.86f, 0.685f, 0.65f, 1.89f, 0.715f, CHROME);
        Painted(s, () => s.Box(0.42f, 0.98f, 0.7f, 0.58f, 1.2f, 0.79f, CREAM)); // the pump
        s.Recess(new Sheet.Hollow("+z", R(0.02f, 0.02f, 0.14f, 0.2f), 0.02f, CREAMD, DP)).Disc(0.05f, 0.06f, 0.014f, 0.01f, BAND).Disc(0.11f, 0.06f, 0.014f, 0.01f, CREAM).Ring(0.08f, 0.14f, 0.022f, 0.035f, 0.01f, CHROME);
        foreach (float x in new[] { 0.36f, 0.54f })
        {
            s.Box(x + 0.04f, 1.83f, 0.69f, x + 0.06f, 1.86f, 0.71f, CHROME);
            Vector3[] Bag(float y0, float w0, float y1, float w1) => new[] { (y0, w0), (y1, w1) }.SelectMany(q => new[] { -1, 1 }.SelectMany(k => new[] { 0.675f, 0.725f }.Select(z => new Vector3(x + 0.05f + k * q.Item2, q.Item1, z)))).ToArray();
            s.Hull(PILLOW, Bag(1.7f, 0.05f, 1.83f, 0.035f));
            s.Hull(WATER, Bag(1.56f, 0.025f, 1.7f, 0.05f));
            float line = x < 0.5f ? 0.445f : 0.555f;
            Trim(s, () => { Pipe(s, 1, x + 0.05f, 0.7f, 0.008f, 1.5f, 1.57f, CHROME); s.Hull(SOFT, new[] { -1, 1 }.SelectMany(k => new[] { -1, 1 }.SelectMany(q => new Vector3[] { new(x + 0.05f + k * 0.004f, 1.505f, 0.7f + q * 0.004f), new(line + k * 0.004f, 1.195f, 0.74f + q * 0.004f) })).ToArray()); });
        }
    });

    // ==================================================================== ANY ROOM
    /// <summary>
    /// A curtain hung from the ceiling on drop rods, its rail at 1.95, its hem 0.1 off the floor, in folds from its rings; like neighbours join
    /// along one rail, their folds running on.
    /// </summary>
    static void Curtain(Sheet s, float W, float H, float D)
    {
        var (minus, plus) = Run(s);
        foreach (float x in new[] { 0.09f, 0.91f }) Pipe(s, 1, x, 0.95f, 0.01f, 1.965f, 2.0f, DARK);
        Pipe(s, 0, 1.955f, 0.95f, 0.014f, minus ? 0 : 0.02f, plus ? 1 : 0.98f, CHROME);
        float f0 = minus ? 0 : 0.04f, f1 = plus ? 1 : 0.96f;
        const int n = 32, folds = 8;
        float X(int i) => f0 + (f1 - f0) * i / n;
        float Z(int i) => 0.95f + 0.028f * MathF.Sin(MathF.Tau * folds * i / n);
        Trim(s, () => // cloth: it stops nobody
        {
            for (int i = 0; i < n; i++)
                foreach (var (y0, y1, col) in new[] { (0.1f, 0.15f, TEAL), (0.15f, 1.935f, CLOTH) })
                    s.Hull(col, new[] { y0, y1 }.SelectMany(y => new Vector3[] { new(X(i), y, Z(i) - 0.004f), new(X(i), y, Z(i) + 0.004f), new(X(i + 1), y, Z(i + 1) - 0.004f), new(X(i + 1), y, Z(i + 1) + 0.004f) }).ToArray());
            for (int i = 0; i < folds; i++) Pipe(s, 0, 1.955f, 0.95f, 0.026f, X(i * 4 + 2) - 0.004f, X(i * 4 + 2) + 0.004f, DARK, 8);
        });
    }

    /// <summary>A woven rug: borders round a field of diamonds, a fringe at each end.</summary>
    static void Rug(Sheet s, float W, float H, float D)
    {
        s.Box(0.03f, 0, 0.05f, 0.97f, 0.02f, 0.95f, HIDE);
        s.Rect("+y", 0.05f, 0.05f, 0.89f, 0.85f, CREAM); s.Rect("+y", 0.075f, 0.075f, 0.865f, 0.825f, CLOTH); s.Rect("+y", 0.15f, 0.15f, 0.79f, 0.75f, HIDE);
        for (int i = 0; i < 3; i++)
            for (int k = 0; k < 2; k++)
            {
                float u = 0.15f + 0.64f * (i + 0.5f) / 3, v = 0.15f + 0.6f * (k + 0.5f) / 2;
                foreach (var (r, col) in new[] { (1f, BAND), (0.66f, CREAM), (0.36f, CLOTH) }) s.Decal("+y", new[] { (u - 0.09f * r, v), (u, v - 0.13f * r), (u + 0.09f * r, v), (u, v + 0.13f * r) }, col);
            }
        Trim(s, () => { for (int i = 0; i < 24; i++) foreach (var (z0, z1) in new[] { (0.01f, 0.05f), (0.95f, 0.99f) }) s.Box(0.04f + i * 0.0388f, 0, z0, 0.054f + i * 0.0388f, 0.006f, z1, CREAM); });
    }

    /// <summary>A clay pot and its plant: broad leaves on their stems out of the soil, blades round its edge.</summary>
    static void Planter(Sheet s, float W, float H, float D)
    {
        const float cx0 = 0.5f, cz0 = 0.72f, soil = 0.47f;
        s.Frustum(1, cx0, cz0, 0.19f, 0.2f, 0, 0.03f, CLAYD, 20);
        Painted(s, () => { s.Frustum(1, cx0, cz0, 0.18f, 0.24f, 0.03f, 0.43f, CLAY, 20); s.Frustum(1, cx0, cz0, 0.265f, 0.27f, 0.43f, 0.5f, CLAY, 20); });
        s.Plane(cx0 - 0.27f, 0.43f, cz0 - 0.27f, cx0 + 0.27f, 0.5f, cz0 + 0.27f);
        s.Recess(new Sheet.Hollow("+y", s.Disc("+y", 0.27f, 0.27f, 0.235f, 20), 0.03f, CLAYD, SOIL));
        void Frond(Vector3 at, Vector3 out1, float length, float wide, uint col)
        {
            Vector3 along = Vector3.Normalize(out1), side = Vector3.Normalize(Vector3.Cross(along, Vector3.UnitY)), up = Vector3.Cross(side, along);
            Vector3 broad = at + along * (length * 0.45f);
            s.Hull(col, at, broad + side * wide, broad - side * wide, broad - up * 0.006f, at + along * length - Vector3.UnitY * (length * 0.18f));
        }
        Trim(s, () =>
        {
            foreach (var (dx, dz, h) in new[] { (0f, 0f, 0.96f), (0.1f, 0.08f, 0.86f), (-0.12f, 0.05f, 0.8f), (0.06f, -0.12f, 0.91f), (-0.08f, -0.1f, 0.75f) })
            {
                float cx = cx0 + dx, cz = cz0 + dz;
                s.Frustum(1, cx, cz, 0.012f, 0.006f, soil - 0.005f, h, OLIVE, 6);
                for (int j = 0; j < 3; j++)
                    for (int k = 0; k < 3; k++)
                    {
                        float a = 2.1f * k + j * 1.3f + dx * 9, y = h - 0.03f - j * 0.11f;
                        Frond(new Vector3(cx, y, cz), new Vector3(MathF.Cos(a), 0.35f, MathF.Sin(a)), 0.13f, 0.035f, (j + k) % 2 == 0 ? LEAF : LEAFL);
                    }
            }
            for (int k = 0; k < 9; k++) // blades from the soil
            {
                float a = MathF.Tau * k / 9, r = 0.17f;
                s.Spike(new Vector3(cx0 + r * MathF.Cos(a), soil - 0.004f, cz0 + r * MathF.Sin(a)), new Vector3(0.22f * MathF.Cos(a), 1, 0.22f * MathF.Sin(a)), 0.012f, 0.22f + 0.05f * (k % 3), k % 2 == 0 ? LEAF : LEAFL);
            }
        });
    }

    /// <summary>A pedal bin: a steel drum on a rubber foot, its domed lid and the pedal that lifts it.</summary>
    static void Bin(Sheet s, float W, float H, float D)
    {
        const float x = 0.5f, z = 0.76f;
        s.Frustum(1, x, z, 0.185f, 0.185f, 0, 0.03f, RUBBER, 20);
        Painted(s, () => s.Frustum(1, x, z, 0.18f, 0.195f, 0.03f, 0.42f, TEAL, 20));
        s.Frustum(1, x, z, 0.205f, 0.205f, 0.42f, 0.445f, CHROME, 20);
        s.Frustum(1, x, z, 0.2f, 0.12f, 0.445f, 0.485f, CHROME, 20);
        Pipe(s, 1, x, z, 0.022f, 0.485f, 0.5f, RUBBER, 12);
        s.Box(0.46f, 0.008f, 0.94f, 0.54f, 0.022f, 0.995f, CHROME);
    }
}
